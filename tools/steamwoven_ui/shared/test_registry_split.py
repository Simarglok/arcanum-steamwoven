"""ARC-DEV-6952: the image registry split into the rows of existing files and the history (synthetic images, temp folders)."""
from __future__ import annotations

import io
import json
import os
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest import mock

from tools.local_dev import local_sweep, tidy
from tools.steamwoven_ui import image_archive as ia
from tools.steamwoven_ui.shared import test_image_archive as whole

TASK = "ARC-UI-7"


class Stop(BaseException):
    """The process ends here."""


def rows_before_the_split(root: Path) -> list[dict] | None:
    """How `image_archive.py` read the registry before ARC-DEV-6952 (`Registry._read` of f396de2b8b)."""
    path = root / "registry.jsonl"
    if not path.is_file():
        return None
    rows = [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines() if line.strip()]
    return list({(row.get("location", "archive"), row["task"], row["file"]): row for row in rows}.values())


class SplitCase(unittest.TestCase):
    """Five archive files: `kept` exists, `gone` went to the quarantine, `closed` lost its bytes, `accepted` is final, `other` belongs to another task."""

    def setUp(self) -> None:
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.local = Path(tmp.name) / "local"
        self.ui = self.local / "steamwoven-ui"
        self.root = self.ui / "archive"
        patcher = mock.patch.object(ia, "archive_root", lambda *_: self.root)
        patcher.start()
        self.addCleanup(patcher.stop)
        with ia.writing(self.root) as reg:
            for tag, name in enumerate(("kept", "gone", "closed", "accepted")):
                ia.add_file(reg, TASK, self.image(name, tag), kind="composite", status="final" if name == "accepted" else "intermediate")
            ia.add_file(reg, "ARC-UI-8", self.image("other", 9), kind="master", status="rejected")
        self.trash = self.local / "trash/2027-01-01/gone.png"
        self.trash.parent.mkdir(parents=True)
        gone = self.root / TASK / "composite/gone.png"
        os.replace(gone, self.trash)
        (self.local / "trash/MANIFEST.tsv").write_text(
            ia.TRASH_HEADER + f"local/steamwoven-ui/archive/{TASK}/composite/gone.png\tlocal/trash/2027-01-01/gone.png\t1\tR4\t-\t2027-01-01\n")
        (self.root / TASK / "composite/closed.png").unlink()
        with ia.writing(self.root) as reg:
            self.assertEqual((1, 0), ia.note_quarantined(reg))
            ia.close(reg, TASK, "composite/closed.png", "overwritten")

    def image(self, name: str, tag: int) -> Path:
        path = self.local / "src" / f"{name}.png"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(whole.fake_png(40, 30, tag))
        return path

    def lines(self, name: str) -> list[str]:
        return sorted(Path(json.loads(line)["file"]).stem for line in (self.root / name).read_text(encoding="utf-8").splitlines())

    def rows(self) -> dict:
        return ia.Registry(self.root).rows

    def run_cli(self, *argv: str) -> tuple[int, str]:
        out = io.StringIO()
        with redirect_stdout(out), redirect_stderr(out):
            code = ia.main(list(argv))
        return code, out.getvalue()

    def state(self) -> dict[str, bytes]:
        return {p.relative_to(self.local).as_posix(): p.read_bytes() for p in self.local.rglob("*") if p.is_file() and p.name != "registry.lock"}


class SplitTests(SplitCase):
    def test_the_dry_run_counts_and_changes_nothing(self) -> None:
        before = self.state()
        code, out = self.run_cli("split")
        self.assertEqual(0, code)
        self.assertRegex(out, r"archive +intermediate +3 +1 +2 +3\n")
        self.assertRegex(out, r"all +6 +4 +2 +6\n")
        self.assertIn("tasks: 2 compared by status, 0 differ", out)
        self.assertIn("dry run, nothing is changed", out)
        self.assertEqual(before, self.state())

    def test_the_split_loses_no_row_and_keeps_the_old_registry(self) -> None:
        old, rows = (self.root / "registry.jsonl").read_bytes(), self.rows()
        (self.root / "registry.jsonl.bak-arc-dev-1").write_text("old\n")
        code, out = self.run_cli("split", "--apply")
        self.assertEqual(0, code)
        self.assertEqual(["accepted", "accepted", "kept", "other"], self.lines(ia.FILES_NAME))
        self.assertEqual(["closed", "gone"], self.lines(ia.HISTORY_NAME))
        self.assertEqual(list(rows.items()), list(self.rows().items()))
        self.assertEqual(old, (self.ui / "registry-backups/registry.before-split.jsonl").read_bytes())
        self.assertIn("registry.jsonl.bak-arc-dev-1  4 bytes", out)
        self.assertEqual("old\n", (self.root / "registry.jsonl.bak-arc-dev-1").read_text())
        after = self.state()
        code, out = self.run_cli("split", "--apply")
        self.assertEqual((0, True), (code, "was split before" in out))
        self.assertEqual(after, self.state())

    def test_index_and_verify_answer_as_before(self) -> None:
        before = [self.run_cli("index"), self.run_cli("index", TASK), self.run_cli("verify")]
        self.assertIn("1 quarantined, 1 closed", before[2][1])
        ia.split(self.root, apply=True)
        self.assertEqual(before, [self.run_cli("index"), self.run_cli("index", TASK), self.run_cli("verify")])

    def test_the_readers_of_the_clean_up_see_every_row(self) -> None:
        rows = local_sweep.load_registry(self.local)
        kept = tidy._Archive(self.local.parent, TASK).rows
        ia.split(self.root, apply=True)
        self.assertEqual(6, len(rows))
        self.assertEqual(rows, local_sweep.load_registry(self.local))
        self.assertEqual(kept, tidy._Archive(self.local.parent, TASK).rows)

    def test_a_file_that_is_back_takes_its_row_out_of_the_history(self) -> None:
        ia.split(self.root, apply=True)
        os.replace(self.trash, self.root / TASK / "composite/gone.png")
        self.assertIn("1 back in place", self.run_cli("quarantine")[1])
        self.assertEqual((["closed"], True), (self.lines(ia.HISTORY_NAME), "gone" in self.lines(ia.FILES_NAME)))
        self.assertEqual((0, True), (self.run_cli("verify")[0], self.run_cli("verify")[1].endswith("0 quarantined, 1 closed\n")))
        (self.root / TASK / "composite/gone.png").unlink()
        os.makedirs(self.trash.parent, exist_ok=True)
        self.trash.write_bytes(whole.fake_png(40, 30, 1))
        self.assertIn("1 rows noted", self.run_cli("quarantine")[1])
        self.assertEqual(["closed", "gone"], self.lines(ia.HISTORY_NAME))

    def test_adding_the_content_again_takes_its_row_out_of_the_history(self) -> None:
        ia.split(self.root, apply=True)
        for tag, name in ((1, "gone"), (2, "closed")):
            self.assertEqual(0, self.run_cli("add", TASK, str(self.image(name, tag)), "--kind", "composite")[0])
        self.assertEqual(([], 6), (self.lines(ia.HISTORY_NAME), len(self.rows())))
        self.assertTrue(self.run_cli("verify")[1].startswith("verify PASS: 6 rows, 0 problems, 0 quarantined"))

    def test_an_ordinary_write_leaves_the_history_file_alone(self) -> None:
        ia.split(self.root, apply=True)
        before = os.stat(self.root / ia.HISTORY_NAME)
        self.assertEqual(0, self.run_cli("add", TASK, str(self.image("new", 5)), "--kind", "composite")[0])
        self.assertEqual(0, self.run_cli("mark", TASK, "composite/new.png", "rejected")[0])
        after = os.stat(self.root / ia.HISTORY_NAME)
        self.assertEqual((before.st_ino, before.st_mtime_ns), (after.st_ino, after.st_mtime_ns))
        self.assertIn("new", self.lines(ia.FILES_NAME))
        files = os.stat(self.root / ia.FILES_NAME)
        self.assertEqual(0, self.run_cli("mark", TASK, "composite/gone.png", "rejected")[0])
        self.assertEqual(files.st_ino, os.stat(self.root / ia.FILES_NAME).st_ino)
        self.assertEqual("rejected", self.rows()[("archive", TASK, "composite/gone.png")]["status"])

    def test_a_duplicate_row_stops_the_split(self) -> None:
        path = self.root / "registry.jsonl"
        path.write_text(path.read_text() + path.read_text().splitlines()[0] + "\n")
        before = self.state()
        self.assertEqual(2, self.run_cli("split", "--apply")[0])
        self.assertEqual(before, self.state())

    @unittest.skipIf(os.name == "nt", "no flock")
    def test_the_lock_is_held_for_the_whole_split(self) -> None:
        import fcntl
        held = []
        real = ia._replace_file

        def replace(path: Path, body: str | bytes) -> None:
            with (self.root / "registry.lock").open("a") as peer:
                try:
                    fcntl.flock(peer, fcntl.LOCK_EX | fcntl.LOCK_NB)
                    held.append(False)
                except BlockingIOError:
                    held.append(True)
            real(path, body)
        with mock.patch.object(ia, "_replace_file", replace):
            ia.split(self.root, apply=True)
        self.assertEqual([True] * 4, held)  # the copy, the two files, the text


class StoppedTests(SplitCase):
    def stops(self, action) -> int:
        """Runs `action` once with a stop before each of its file replacements in turn; after each stop `self.after_stop()`. Returns the number of stops."""
        real, start = ia._replace_file, self.state()
        for n in range(20):
            self.restore(start)
            left = [n]

            def replace(path: Path, body: str | bytes) -> None:
                if left[0] == 0:
                    raise Stop
                left[0] -= 1
                real(path, body)
            try:
                with mock.patch.object(ia, "_replace_file", replace):
                    action()
                return n
            except Stop:
                with self.subTest(stop=n):
                    self.after_stop()
        raise AssertionError("never finished")

    def restore(self, state: dict[str, bytes]) -> None:
        for path in list(self.local.rglob("*")):
            if path.is_file() and path.name != "registry.lock":
                path.unlink()
        for rel, body in state.items():
            (self.local / rel).parent.mkdir(parents=True, exist_ok=True)
            (self.local / rel).write_bytes(body)

    def test_a_stopped_split_is_the_old_registry_until_it_is_run_again(self) -> None:
        rows, old = self.rows(), (self.root / "registry.jsonl").read_bytes()

        def after_stop() -> None:
            self.assertEqual(old, (self.root / "registry.jsonl").read_bytes())
            self.assertEqual(rows, self.rows())
            report = ia.split(self.root, apply=True)
            self.assertEqual((6, 4, 2, ()), (len(report.before), len(report.files), len(report.history), report.aside))
            self.assertEqual(rows, self.rows())
            self.assertEqual(["registry.before-split.jsonl"], [p.name for p in (self.ui / "registry-backups").iterdir()])
        self.after_stop = after_stop
        self.assertEqual(4, self.stops(lambda: ia.split(self.root, apply=True)))

    def test_a_row_written_between_a_stop_and_the_next_run_is_not_lost(self) -> None:
        real = ia._replace_file

        def replace(path: Path, body: str | bytes) -> None:
            if path.name == ia.REGISTRY_NAME:
                raise Stop
            real(path, body)
        with mock.patch.object(ia, "_replace_file", replace), self.assertRaises(Stop):
            ia.split(self.root, apply=True)
        self.run_cli("add", TASK, str(self.image("between", 6)), "--kind", "composite")
        self.assertEqual(0, self.run_cli("split", "--apply")[0])
        self.assertIn("between", self.lines(ia.FILES_NAME))
        self.assertEqual(2, len(list((self.ui / "registry-backups").iterdir())))

    def test_files_of_an_earlier_split_with_more_rows_are_set_aside(self) -> None:
        old = (self.root / "registry.jsonl").read_bytes()
        ia.split(self.root, apply=True)
        self.run_cli("add", TASK, str(self.image("later", 6)), "--kind", "composite")
        (self.root / "registry.jsonl").write_bytes(old)  # somebody put the copy back
        report = ia.split(self.root, apply=True)
        self.assertEqual(["registry-files.left.jsonl"], [p.name for p in report.aside])
        self.assertIn("later", self.lines("registry-files.left.jsonl"))
        self.assertEqual(6, len(self.rows()))

    def test_a_file_of_an_earlier_split_with_a_newer_status_is_set_aside(self) -> None:
        old = (self.root / "registry.jsonl").read_bytes()
        ia.split(self.root, apply=True)
        self.run_cli("mark", TASK, "composite/kept.png", "rejected", "--note", "newer")
        (self.root / "registry.jsonl").write_bytes(old)
        self.assertIn("registry-files.left.jsonl", self.run_cli("split", "--apply")[1])
        self.assertIn('"newer"', (self.root / "registry-files.left.jsonl").read_text())

    def test_a_file_that_was_not_written_as_it_should_be_stops_the_split(self) -> None:
        old, real = (self.root / "registry.jsonl").read_bytes(), ia._replace_file
        for name in (ia.FILES_NAME, ia.HISTORY_NAME):
            for change in (lambda text: text.partition("\n")[2], lambda text: text.replace('"intermediate"', '"rejected"', 1)):
                def replace(path: Path, body: str | bytes) -> None:
                    real(path, change(body) if path.name == name else body)
                with self.subTest(name=name), mock.patch.object(ia, "_replace_file", replace):
                    code, out = self.run_cli("split", "--apply")
                    self.assertEqual((2, True), (code, "do not hold the rows" in out))
                    self.assertEqual(old, (self.root / "registry.jsonl").read_bytes())

    def test_a_registry_that_a_tool_without_the_lock_changed_is_not_replaced(self) -> None:
        real, path = ia._replace_file, self.root / "registry.jsonl"
        changed = path.read_text().replace('"rejected"', '"final"')

        def replace(target: Path, body: str | bytes) -> None:
            real(target, body)
            if target.name == ia.HISTORY_NAME:
                path.write_text(changed)
        with mock.patch.object(ia, "_replace_file", replace):
            self.assertEqual(2, self.run_cli("split", "--apply")[0])
        self.assertEqual(changed, path.read_text())

    def test_a_stopped_write_of_both_files_is_all_there_or_not_at_all(self) -> None:
        ia.split(self.root, apply=True)
        before = self.rows()
        os.replace(self.trash, self.root / TASK / "composite/gone.png")

        def change() -> None:  # one row leaves the history, one goes into it, one of each file is dropped
            with ia.writing(self.root) as reg:
                ia.note_quarantined(reg)
                reg.rows[("archive", TASK, "composite/kept.png")][ia.CLOSED] = {"date": "2027-01-01", "reason": "r", "sha256": None}
                reg.drop(reg.rows[("archive", "ARC-UI-8", "master/other.png")])
                reg.drop(reg.rows[("archive", TASK, "composite/closed.png")])
        start = self.state()
        change()
        after = self.rows()
        self.assertEqual((4, ["kept"]), (len(after), self.lines(ia.HISTORY_NAME)))
        self.restore(start)
        seen = []

        def after_stop() -> None:
            self.assertIn(self.rows(), (before, after))
            seen.append(self.rows() == after)
            self.run_cli("add", TASK, str(self.image("next", 7)), "--kind", "composite")  # the next writer finishes the stopped write
            self.assertFalse((self.root / ia.PENDING_NAME).exists())
            self.assertEqual(seen[-1], ("archive", "ARC-UI-8", "master/other.png") not in self.rows())
            self.assertIn(("archive", TASK, "composite/next.png"), self.rows())
            self.assertEqual(len(self.rows()), len(self.lines(ia.FILES_NAME)) + len(self.lines(ia.HISTORY_NAME)))
        self.after_stop = after_stop
        self.assertEqual(3, self.stops(change))
        self.assertEqual([False, True, True], seen)

    def test_a_stop_while_a_stopped_write_is_finished_loses_nothing(self) -> None:
        ia.split(self.root, apply=True)
        os.replace(self.trash, self.root / TASK / "composite/gone.png")
        real, left = ia._replace_file, [2]

        def replace(path: Path, body: str | bytes) -> None:
            left[0] -= 1
            if left[0] == 0:
                raise Stop
            real(path, body)
        with mock.patch.object(ia, "_replace_file", replace), self.assertRaises(Stop), ia.writing(self.root) as reg:
            ia.note_quarantined(reg)
        wanted = self.rows()
        self.assertIsNone(wanted[("archive", TASK, "composite/gone.png")][ia.QUARANTINED])

        closed = ("archive", TASK, "composite/closed.png")

        def after_stop() -> None:
            now = self.rows()
            self.assertIn(now[closed][ia.CLOSED]["reason"], ("overwritten", "again"))
            self.assertEqual({key: row for key, row in wanted.items() if key != closed}, {key: now[key] for key in wanted if key != closed})
        self.after_stop = after_stop

        def again() -> None:
            with ia.writing(self.root) as reg:
                ia.add_file(reg, TASK, self.image("next", 7), kind="composite")
                ia.close(reg, TASK, "composite/closed.png", "again")
        self.assertEqual(5, self.stops(again))
        self.assertEqual(7, len(self.rows()))

    def test_a_reader_reads_again_when_a_write_came_between(self) -> None:
        ia.split(self.root, apply=True)
        os.replace(self.trash, self.root / TASK / "composite/gone.png")
        real, calls = ia._parse, []

        def parse(text: str) -> list[dict]:
            rows = real(text)
            calls.append(1)
            if len(calls) == 1:  # the first file is read, the history not yet
                with ia.writing(self.root) as reg:
                    ia.note_quarantined(reg)
            return rows
        with mock.patch.object(ia, "_parse", parse):
            rows = ia.read_rows(self.root)
        self.assertEqual(6, len(rows))
        self.assertEqual(self.rows(), {ia.Registry.key(row): row for row in rows})


class OldToolTests(SplitCase):
    def test_a_tool_older_than_the_split_stops_before_it_changes_anything(self) -> None:
        self.assertEqual(6, len(rows_before_the_split(self.root)))
        ia.split(self.root, apply=True)
        with self.assertRaises(ValueError):  # it prints ERROR and ends before its first change
            rows_before_the_split(self.root)
        text = (self.root / "registry.jsonl").read_text()
        self.assertIn("older than the split: merge a fresh origin/main", text)

    def test_the_new_tool_leaves_a_registry_whole_that_is_not_split(self) -> None:
        self.run_cli("add", TASK, str(self.image("new", 5)), "--kind", "composite")
        self.assertEqual(7, len(rows_before_the_split(self.root)))
        self.assertFalse((self.root / ia.FILES_NAME).exists() or (self.root / ia.HISTORY_NAME).exists())

    def test_two_rows_of_one_file_are_refused(self) -> None:
        ia.split(self.root, apply=True)
        with (self.root / ia.HISTORY_NAME).open("a") as history:
            history.write((self.root / ia.FILES_NAME).read_text().splitlines()[0] + "\n")
        code, out = self.run_cli("index")
        self.assertEqual((2, True), (code, "two rows of" in out))

    def test_a_split_registry_with_a_missing_or_broken_file_is_refused_not_empty(self) -> None:
        ia.split(self.root, apply=True)
        good = self.state()
        for name in (ia.REGISTRY_NAME, ia.FILES_NAME, ia.HISTORY_NAME):
            for broken in (False, True):
                with self.subTest(name=name, broken=broken):
                    (self.root / name).write_text("" if name == ia.REGISTRY_NAME else "{broken") if broken else (self.root / name).unlink()
                    before = self.state()
                    self.assertEqual(2, self.run_cli("add", TASK, str(self.image("kept", 0)), "--kind", "composite")[0])
                    self.assertEqual(2, self.run_cli("index")[0])
                    self.assertIsNone(local_sweep.load_registry(self.local))
                    self.assertEqual({}, tidy._Archive(self.local.parent, TASK).rows)
                    self.assertTrue(ia.has_registry(self.root))
                    self.assertEqual(before, self.state())
                    (self.root / name).write_bytes(good[f"steamwoven-ui/archive/{name}"])


class ReaderTests(unittest.TestCase):
    def test_no_other_tool_names_a_file_of_the_registry(self) -> None:
        tools = Path(ia.__file__).resolve().parents[1]
        named = [path.relative_to(tools).as_posix() for path in sorted(tools.rglob("*.py")) if not path.name.startswith("test_") and path != Path(ia.__file__).resolve()
                 and any(name in path.read_text(encoding="utf-8") for name in (ia.REGISTRY_NAME, ia.FILES_NAME, ia.HISTORY_NAME))]
        self.assertEqual([], named, "a reader calls image_archive.read_rows and image_archive.signature")


class OnASplitRegistry:
    """The archive's own tests once more, on a registry that is split from the start."""

    def setUp(self) -> None:
        super().setUp()
        root = self.reg.root
        with ia.writing(root):
            pass
        ia.split(root, apply=True)
        self.reg = ia.Registry(root)


class ArchiveOnSplit(OnASplitRegistry, whole.ArchiveTests):
    def test_a_save_without_a_registry_file_keeps_the_loaded_rows(self) -> None:
        self.stale_pair()
        (self.root / "registry.jsonl").unlink()
        with self.assertRaises(ValueError):  # the two files are no registry without the text
            self.reg._write()


class PipelineOnSplit(OnASplitRegistry, whole.PipelineTests):
    pass


class RepairOnSplit(OnASplitRegistry, whole.RepairTests):
    pass


if __name__ == "__main__":
    unittest.main()
