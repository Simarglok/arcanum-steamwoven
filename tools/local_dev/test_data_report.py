"""ARC-DEV-6953: the weekly report of the working data compares, estimates and warns, and writes only its own files (synthetic folders)."""
from __future__ import annotations

from datetime import date
import json
import os
from pathlib import Path
import runpy
import subprocess
import tempfile
import time
import unittest
from unittest import mock

from tools.local_dev import data_report, disk_blocks, local_sweep
from tools.local_dev.local_audit import Rule, Rules
from tools.local_dev.local_sweep import Issue, World
from tools.local_dev.test_local_audit import snapshot

GB = 10 ** 9
DAY = 86400
NOW = time.mktime((2027, 2, 15, 12, 0, 0, 0, 0, -1))
TODAY = date(2027, 2, 15)
RULES = Rules((Rule("arc-*", "legacy", "c"), Rule("*", "in use", "a")), (Rule("*", "keep", "b"),), ("~/Data", "~/.codex"))
UI = "local/steamwoven-ui"
OLD = NOW - 40 * DAY


class ReportTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.main, self.home = Path(temp.name).resolve() / "main", Path(temp.name).resolve() / "home"
        self.put(self.main / "local/used/a", 50_000)
        self.put(self.home / "Data/a", 20_000)
        self.put(self.home / ".codex/auth.json", 20_000)
        self.issues = {5001: Issue(False, OLD, "2026-12-01"), 5002: Issue(True, 0.0, "2026-12-01")}
        self.free = 200 * GB
        for target, value in (("snapshots", ["2027-02-10", "2027-02-14"]), ("git_numbers", {"branches": 9, "merged": 7, "loose": 3, "loose_bytes": 2 * GB})):
            patched = mock.patch.object(data_report, target, return_value=value)
            patched.start()
            self.addCleanup(patched.stop)
        patched = mock.patch.object(data_report.shutil, "disk_usage", side_effect=lambda _: mock.Mock(free=self.free))
        patched.start()
        self.addCleanup(patched.stop)
        # The same blocks on every system: each file is its own.
        for target, value in (("filesystem", "apfs"), ("first_block", None), ("clone_count", (0, 1))):
            patched = mock.patch.object(disk_blocks, target, return_value=value)
            patched.start()
            self.addCleanup(patched.stop)

    def put(self, path: Path, size: int, at: float = OLD) -> Path:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(os.urandom(size))
        os.utime(path, (at, at))
        return path

    def world(self, _main: Path, fetch: bool) -> World:
        self.assertFalse(fetch)
        return World(self.issues, {}, (), lambda _: "", lambda: set())

    def weekly(self, now: float = NOW, **options) -> str:
        options.setdefault("gather", self.world)
        return "\n".join(data_report.weekly(self.main, self.home, RULES, now, **options))

    def test_the_first_report_is_saved_and_nothing_else_changes(self) -> None:
        before = snapshot(self.main / "local/used") | snapshot(self.home)
        text = self.weekly()
        self.assertEqual(before, snapshot(self.main / "local/used") | snapshot(self.home))
        folder = self.main / "local/data-report"
        self.assertEqual(["2027-02-15.json", "2027-02-15.md"], sorted(path.name for path in folder.iterdir()))
        self.assertIn("no earlier report to compare with", text)
        self.assertIn("7 of 9 local branches are merged into origin/main; 3 loose objects, 2.00 GB", text)
        self.assertIn("snapshots: 2, the oldest of 2027-02-10", text)
        self.assertNotIn("WARNING", text)
        for path in folder.iterdir():
            self.assertNotIn(str(self.home.parent), path.read_text())  # no path of this machine
        saved = json.loads((folder / "2027-02-15.json").read_text())
        self.assertEqual({"local/used", "~/Data", "~/.codex"}, set(saved["rows"]))
        self.assertIsNone(saved["rows"]["~/.codex"][1])

    def test_a_dry_run_saves_nothing_on_any_day(self) -> None:
        before = snapshot(self.main)
        self.assertIn("dry run", self.weekly(dry_run=True))
        self.assertEqual(before, snapshot(self.main))

    def test_no_file_of_the_homes_is_opened(self) -> None:
        with mock.patch.object(disk_blocks, "first_block", return_value=None) as asked:
            self.weekly(dry_run=True)
        opened = {Path(call.args[0]).name for call in asked.call_args_list}
        self.assertIn("a", opened)
        self.assertNotIn("auth.json", opened)

    def test_it_is_made_once_a_week(self) -> None:
        self.weekly()
        self.assertIn("not due: the last one is of 2027-02-15", self.weekly(NOW + 6 * DAY))
        self.assertIn("since 2027-02-15", self.weekly(NOW + 7 * DAY))

    def test_a_broken_or_future_report_is_passed_over(self) -> None:
        self.weekly()
        folder = self.main / "local/data-report"
        (folder / "2027-02-20.json").write_text("{")
        (folder / "2027-02-21.json").write_text('{"version": 1, "rows": {"a": 3}}')
        (folder / "2028-01-01.json").write_text((folder / "2027-02-15.json").read_text())
        (folder / "notes.json").write_text("{}")
        self.assertEqual(TODAY, data_report.last_report(folder, date(2027, 2, 25))[0])

    def test_the_five_largest_changes_are_told(self) -> None:
        for number in range(7):
            self.put(self.main / f"local/folder{number}/a", 10_000_000)
        self.weekly()
        for number in range(7):
            self.put(self.main / f"local/folder{number}/b", 10_000_000 * (number + 1))
        lines = self.weekly(NOW + 7 * DAY).splitlines()
        start = next(number for number, line in enumerate(lines) if line.startswith("the largest changes"))
        self.assertEqual([f"local/folder{number}" for number in (6, 5, 4, 3, 2)], [line.split()[-1] for line in lines[start + 1:start + 6]])
        self.assertIn("+0.07 GB", lines[start + 1])
        self.assertIn("all folders together", lines[start + 6])

    def test_a_clone_is_no_growth_and_a_folder_counts_without_its_rows(self) -> None:
        before = {"local/kit": [3 * GB, 3 * GB], "local/ui": [9 * GB, 9 * GB], "local/ui/a": [5 * GB, 5 * GB], "gone": [GB, GB], "closed": [None, None], "sizes": [GB, None]}
        after = {"local/kit": [3 * GB, 0], "local/copy": [3 * GB, 0], "local/ui": [12 * GB, 12 * GB], "local/ui/a": [8 * GB, 8 * GB], "closed": [9 * GB, 9 * GB],
                 "sizes": [3 * GB, None]}
        self.assertEqual([(3 * GB, "local/ui/a"), (2 * GB, "sizes"), (-GB, "gone")], data_report.changes(before, after))

    def test_below_80_gb_it_warns_and_names_the_folders(self) -> None:
        self.put(self.main / UI / "outbox/ARC-UI-5001-a/x.txt", 30_000)
        self.put(self.main / UI / "outbox/ARC-UI-5002-a/x.txt", 30_000)
        self.put(self.main / UI / "work/ARC-UI-5001/x.log", 30_000)
        self.put(self.main / "local/arc-dev-5001/draft.txt", 30_000)
        self.free = 80 * GB
        enough = self.weekly(dry_run=True)
        self.assertNotIn("WARNING", enough)
        self.assertNotIn("ARC-UI-5001", enough)
        self.free -= 1
        before = snapshot(self.main)
        text = self.weekly(dry_run=True)
        self.assertEqual(before, snapshot(self.main))
        self.assertIn("WARNING: only 80.00 GB", text)
        sweep, _, tasks = text.partition("./arcanum tidy --task")
        self.assertIn("local/arc-dev-5001", sweep)
        self.assertIn(f"{UI}/outbox/ARC-UI-5001-a", tasks)
        self.assertIn(f"{UI}/work/ARC-UI-5001", tasks)
        self.assertNotIn("5002", text)  # its task is open

    def test_protected_data_and_a_folder_the_command_refuses_are_no_offer(self) -> None:
        self.put(self.main / UI / "outbox/ARC-UI-5001-a/other-service/x.txt", 30_000)
        self.put(self.main / UI / "work/ARC-UI-5001/backup-1/x.log", 30_000)
        offer = data_report._tasks_offer(self.main, self.world(self.main, False), NOW)
        self.assertEqual({}, offer.names)

    def test_the_estimate_reads_no_file(self) -> None:
        self.put(self.main / UI / "work/ARC-UI-5001/masters/x.png", 30_000)
        self.put(self.main / UI / "outbox/ARC-UI-5001-a/x.png", 30_000)
        with mock.patch.object(data_report.tidy, "_sha256", side_effect=AssertionError("read")):
            offer = data_report._tasks_offer(self.main, self.world(self.main, False), NOW)
        self.assertEqual({f"{UI}/work/ARC-UI-5001", f"{UI}/outbox/ARC-UI-5001-a"}, set(offer.names))

    def test_the_trash_counts_by_its_rows(self) -> None:
        trash = self.main / "local/trash"
        for name in ("old/a", "new/a", "no-row/a", "old/other-service/a"):
            self.put(trash / name, 10_000)
        rows = [f"local/{name}\tlocal/trash/{name}\t1\tR4\tx\t{day}\n" for name, day in (("old", "2027-01-20"), ("new", "2027-02-10"))]
        (trash / "MANIFEST.tsv").write_text(local_sweep.HEADER + "".join(rows))
        with mock.patch.object(data_report.trash_cleanup.Trash, "_came_later", return_value=False):  # the files are made by this test, today
            offer = data_report._trash_offer(self.main, NOW)
        self.assertEqual({"local/trash/old": [trash / "old/a"]}, offer.names)

    def test_a_source_that_does_not_answer_is_unknown_and_the_report_stands(self) -> None:
        def silent(_main: Path, _fetch: bool) -> World:
            raise local_sweep.SweepError("gh: TimeoutExpired")
        text = self.weekly(gather=silent)
        self.assertIn("./arcanum local-sweep: unknown, gh: TimeoutExpired", text)
        self.assertIn("without the unknown ones", text)
        self.assertTrue((self.main / "local/data-report/2027-02-15.json").is_file())

    def test_unknown_blocks_are_said_and_never_a_zero(self) -> None:
        with mock.patch.object(disk_blocks, "filesystem", return_value=""):
            facts = data_report.measure(self.main, self.home, RULES, NOW)
        text = "\n".join(data_report.real_report(facts))
        self.assertIn("| `used` | 0.00 | unknown |", text)
        self.assertIn("take unknown", text)

    def test_the_real_table_has_one_column_more(self) -> None:
        text = data_report.real_report(data_report.measure(self.main, self.home, RULES, NOW))
        for line in text:
            if line.startswith("|"):
                self.assertEqual(8, line.count("|"), line)
        self.assertIn("| `~/.codex` | 0.00 | not asked |", "\n".join(text))

    def test_a_row_that_is_a_link_frees_nothing(self) -> None:
        self.put(self.home / "pack/a", 20_000)
        (self.main / "local/pack").symlink_to(self.home / "pack")
        text = "\n".join(data_report.real_report(data_report.measure(self.main, self.home, RULES, NOW)))
        self.assertIn("| `pack (link)` | 0.00 | only a link |", text)

    def test_a_link_in_place_of_the_folder_is_refused(self) -> None:
        (self.main / "local/data-report").symlink_to(self.home)
        with self.assertRaises(data_report.ReportError):
            self.weekly()


class SourceTests(unittest.TestCase):
    def test_snapshots_are_counted_by_day_and_silence_is_unknown(self) -> None:
        text = "Snapshots for disk /:\ncom.apple.TimeMachine.2027-01-02-093043.local\ncom.apple.TimeMachine.2026-12-29-210014.local\ncom.apple.os.update-1\n"
        with mock.patch.object(data_report, "_answer", return_value=text):
            self.assertEqual(["2026-12-29", "2027-01-02"], data_report.snapshots())
        with mock.patch.object(data_report, "_answer", return_value=None):
            self.assertIsNone(data_report.snapshots())
            self.assertIsNone(data_report.git_numbers(Path(".")))

    def test_git_counts_merged_branches_and_loose_objects(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            def git(*arguments: str) -> None:
                subprocess.run(["git", "-C", temp, "-c", "user.name=t", "-c", "user.email=t@t", *arguments], check=True, capture_output=True)
            git("init", "-q", "-b", "main")
            git("commit", "-q", "--allow-empty", "-m", "one")
            git("update-ref", "refs/remotes/origin/main", "HEAD")
            git("branch", "merged")
            git("checkout", "-q", "-b", "open")
            git("commit", "-q", "--allow-empty", "-m", "two")
            counted = data_report.git_numbers(Path(temp))
        self.assertEqual((3, 2, 3), (counted["branches"], counted["merged"], counted["loose"]))
        self.assertGreater(counted["loose_bytes"], 0)


class LauncherTests(unittest.TestCase):
    def test_the_launcher_passes_the_mode_on(self) -> None:
        project = runpy.run_path(str(Path(__file__).resolve().parents[2] / "arcanum"), run_name="launcher")
        with mock.patch.object(data_report, "command", return_value=(0, ["x"])) as asked, mock.patch("sys.stdout"):
            for words, expected in ((["--real"], (False, False)), (["--weekly", "--dry-run"], (True, True))):
                args = project["parser"]().parse_args(["local-audit", *words])
                self.assertEqual(0, args.func(args))
                self.assertEqual(expected, asked.call_args.args[2:])
            args = project["parser"]().parse_args(["local-audit", "--dry-run"])
            self.assertEqual(2, args.func(args))


if __name__ == "__main__":
    unittest.main()
