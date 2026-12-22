"""ARC-DEV-4430: local-audit lists sizes, growth and classes and changes nothing (synthetic folders only)."""
from __future__ import annotations

import json
import os
from pathlib import Path
import runpy
import tempfile
import unittest
from unittest import mock

from tools.local_dev import local_audit
from tools.local_dev.local_audit import Rule, Rules

NOW = 1_800_000_000.0
DAY = 86400
RULES = Rules(
    (Rule("used", "in use", "a"), Rule("old-*", "legacy", "b"), Rule("steamwoven-ui", "in use", "c"),
     Rule("steamwoven-ui/masters", "keep", "d"), Rule("linked", "in use", "e")),
    (Rule("~/Data/Game", "keep", "f"),),
    ("~/Data/Game*", "~/Data/missing"))


def put(path: Path, size: int, age_days: float) -> int:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(b"x" * size)
    os.utime(path, (NOW - age_days * DAY,) * 2)
    return path.stat().st_blocks * 512


def snapshot(root: Path) -> dict[str, tuple]:
    result = {}
    for base, dirs, files in os.walk(root):
        for name in [".", *dirs, *files]:
            info = os.lstat(os.path.join(base, name))
            result[os.path.join(base, name)] = (info.st_mode, info.st_size, info.st_mtime_ns, info.st_ctime_ns, info.st_ino)
    return result


class LocalAuditTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name).resolve()
        self.main, self.home = self.base / "main", self.base / "home"
        self.old = put(self.main / "local/used/deep/old.bin", 50_000, 40)
        self.new = put(self.main / "local/used/new.bin", 20_000, 3)
        put(self.main / "local/old-task/a", 10, 90)
        put(self.main / "local/mystery/a", 10, 1)
        put(self.main / "local/note.md", 10, 1)
        put(self.main / "local/.DS_Store", 10, 1)
        put(self.main / "local/steamwoven-ui/masters/a.png", 10, 1)
        put(self.main / "local/steamwoven-ui/odd/a.png", 10, 1)
        put(self.home / "Data/Game/a", 10, 1)
        put(self.home / "Data/Game Two/a", 10, 1)

    def rows(self):
        return [None if rows is None else {row.name: row for row in rows} for rows in local_audit.audit(self.main, self.home, RULES, NOW)]

    def test_every_top_level_entry_has_size_growth_and_last_write(self):
        local, split, outside = self.rows()
        self.assertEqual({"used", "old-task", "mystery", "note.md", "steamwoven-ui"}, set(local))
        self.assertEqual({"masters", "odd"}, set(split))
        self.assertEqual({"~/Data/Game", "~/Data/Game Two"}, set(outside))  # the missing place is skipped
        used = local["used"].usage
        self.assertEqual((self.old + self.new, self.new, NOW - 3 * DAY, 0),
                         (used.size, used.recent, used.last_write, used.unreadable))

    def test_growth_window_is_thirty_days(self):
        inside = put(self.main / "local/edge/in", 5000, 30)
        put(self.main / "local/edge/out", 5000, 30.01)
        self.assertEqual(inside, self.rows()[0]["edge"].usage.recent)

    def test_class_comes_from_the_rules_and_an_unknown_folder_is_unclassified(self):
        local, split, outside = self.rows()
        self.assertEqual(["in use", "legacy", "unclassified"], [local[n].kind for n in ("used", "old-task", "mystery")])
        self.assertEqual(["keep", "unclassified"], [split[n].kind for n in ("masters", "odd")])
        self.assertEqual(["keep", "unclassified"], [outside[n].kind for n in ("~/Data/Game", "~/Data/Game Two")])
        text = "\n".join(local_audit.report(self.main, self.home, RULES, NOW))
        self.assertIn("unclassified: 4 (mystery, note.md, steamwoven-ui/odd, ~/Data/Game Two)", text)
        self.assertNotIn(str(self.base), text)  # no personal path in the report

    def test_first_matching_rule_wins(self):
        rules = (Rule("a-b", "keep", "x"), Rule("a-*", "legacy", "y"))
        self.assertEqual(("keep", "x"), local_audit.classify("a-b", rules))
        self.assertEqual(("legacy", "y"), local_audit.classify("a-c", rules))

    def test_a_top_level_link_is_measured_and_a_link_below_is_not_followed(self):
        target = put(self.base / "cloud/pack.bin", 30_000, 2)
        (self.main / "local/linked").symlink_to(self.base / "cloud")
        (self.main / "local/old-task/loop").symlink_to(self.main / "local")
        local = self.rows()[0]
        self.assertEqual(target, local["linked (link)"].usage.size)
        self.assertLess(local["old-task"].usage.size, self.old)

    def test_a_dangling_link_is_reported_as_unreadable(self):
        (self.main / "local/linked").symlink_to(self.base / "gone")
        self.assertEqual(1, self.rows()[0]["linked (link)"].usage.unreadable)

    def test_a_hard_link_counts_once(self):
        os.link(self.main / "local/used/new.bin", self.main / "local/used/again.bin")
        self.assertEqual(self.old + self.new, self.rows()[0]["used"].usage.size)

    @unittest.skipIf(os.geteuid() == 0, "root reads every folder")
    def test_an_unreadable_folder_is_named_in_its_row(self):
        closed = self.main / "local/used/deep"
        closed.chmod(0)
        self.addCleanup(closed.chmod, 0o755)
        self.assertEqual(1, self.rows()[0]["used"].usage.unreadable)
        self.assertIn("1 unreadable, size incomplete", "\n".join(local_audit.report(self.main, self.home, RULES, NOW)))

    @unittest.skipIf(os.geteuid() == 0, "root reads every folder")
    def test_an_unreadable_split_folder_keeps_the_other_rows(self):
        closed = self.main / "local/steamwoven-ui"
        closed.chmod(0)
        self.addCleanup(closed.chmod, 0o755)
        local, split, outside = self.rows()
        self.assertEqual(self.old + self.new, local["used"].usage.size)
        self.assertEqual(1, local["steamwoven-ui"].usage.unreadable)
        self.assertIsNone(split)
        self.assertEqual(2, len(outside))
        text = "\n".join(local_audit.report(self.main, self.home, RULES, NOW))
        self.assertIn("WARNING: this folder cannot be listed", text)
        self.assertIn("unclassified: 3 (mystery, note.md, ~/Data/Game Two)", text)

    def test_a_date_in_the_future_is_no_growth(self):
        during = put(self.main / "local/edge/during", 5000, -0.01)
        put(self.main / "local/edge/future", 5000, -400)
        put(self.main / "local/future.bin", 5000, -400)
        local = self.rows()[0]
        self.assertEqual((during, 0), (local["edge"].usage.recent, local["future.bin"].usage.recent))

    def test_missing_folders_are_a_normal_state(self):
        empty = self.base / "empty"
        empty.mkdir()
        self.assertEqual(([], [], []), local_audit.audit(empty, empty, RULES, NOW))
        self.assertIn("unclassified: 0", local_audit.report(empty, empty, RULES, NOW))

    def test_the_outside_report_has_only_the_outside_places(self):
        text = "\n".join(local_audit.outside_report(self.home, RULES, NOW))
        self.assertIn("| `~/Data/Game` | 0.00 | 0.00 |", text)
        self.assertIn("APFS clones count in full in every copy", text)
        for absent in ("missing", "mystery", "steamwoven-ui", str(self.base)):
            self.assertNotIn(absent, text)

    @unittest.skipIf(os.geteuid() == 0, "root reads every folder")
    def test_a_closed_place_is_unreadable_and_not_zero(self):
        closed = self.home / "Data/Game"
        closed.chmod(0)
        self.addCleanup(closed.chmod, 0o755)
        text = "\n".join(local_audit.outside_report(self.home, RULES, NOW))
        self.assertIn("| `~/Data/Game` | unreadable | unreadable |", text)

    @unittest.skipIf(os.geteuid() == 0, "root reads every folder")
    def test_a_place_below_a_closed_folder_is_unreadable_and_not_missing(self):
        closed = self.home / "Data"
        closed.chmod(0)
        self.addCleanup(closed.chmod, 0o755)
        outside = self.rows()[2]
        self.assertEqual({"~/Data/Game*", "~/Data/missing"}, set(outside))
        self.assertEqual([(0, 1)] * 2, [(row.usage.size, row.usage.unreadable) for row in outside.values()])

    def test_the_report_changes_nothing(self):
        before = snapshot(self.base)
        local_audit.outside_report(self.home, RULES, NOW)
        local_audit.report(self.main, self.home, RULES, NOW)
        self.assertEqual(before, snapshot(self.base))


class RulesFileTests(unittest.TestCase):
    def load(self, **change):
        data = {"local": [], "outside": [], "outside_places": [], **change}
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "rules.json"
            path.write_text(json.dumps(data))
            return local_audit.load_rules(path)

    def test_the_tracked_rules_are_valid(self):
        rules = local_audit.load_rules()
        self.assertTrue(rules.local and rules.outside and rules.outside_places)
        self.assertEqual("keep", local_audit.classify("steamwoven-ui/backup-pre-ARC-UI-1", rules.local)[0])
        self.assertEqual("unclassified", local_audit.classify("arc-ui-1", rules.local)[0])

    def test_a_bad_rule_or_place_is_refused(self):
        for change in ({"local": [{"pattern": "a", "class": "delete", "why": "x"}]}, {"local": [{"pattern": "a"}]},
                       {"outside_places": ["/absolute"]}, {"outside_places": ["~/../other"]}):
            with self.subTest(change), self.assertRaises(local_audit.AuditError):
                self.load(**change)


class LauncherTests(unittest.TestCase):
    def test_the_launcher_runs_the_report_on_the_main_checkout(self):
        project = runpy.run_path(str(Path(__file__).resolve().parents[2] / "arcanum"), run_name="arcanum")
        arguments = project["parser"]().parse_args(["local-audit"])
        with mock.patch.object(local_audit, "report", return_value=["row"]) as report, mock.patch("builtins.print"):
            self.assertEqual(0, arguments.func(arguments))
        self.assertEqual(project["main_checkout"](), report.call_args.args[0])
        arguments = project["parser"]().parse_args(["local-audit", "--outside"])
        with mock.patch.object(local_audit, "outside_report", return_value=["row"]) as outside, \
                mock.patch.object(local_audit, "report") as report, mock.patch("builtins.print"):
            self.assertEqual(0, arguments.func(arguments))
        outside.assert_called_once()
        report.assert_not_called()


if __name__ == "__main__":
    unittest.main()
