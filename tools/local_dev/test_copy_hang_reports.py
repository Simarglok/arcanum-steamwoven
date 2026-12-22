"""ARC-DEV-3495: copy_hang_reports.py copies into a new folder, never overwrites or deletes; synthetic files only."""
from __future__ import annotations

from datetime import datetime
from pathlib import Path
import subprocess
import tempfile
import unittest

from tools.local_dev import copy_hang_reports as chr_

NOW = datetime(2026, 11, 28, 18, 30, 0)


def _runner(code=0, out="line\n"):
    def run(cmd, **kwargs):
        run.cmd = cmd
        return subprocess.CompletedProcess(cmd, code, out, "err")
    return run


class CopyHangReportsTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        root = Path(self._tmp.name)
        self.home, self.desktop, self.system = root / "home", root / "home" / "Desktop", root / "diag"
        for d in (self.desktop, self.system):
            d.mkdir(parents=True)
        for name in (".WindowServer-2026-11-28-175709.ips", "panic-full-2026-11-28-175832.0003.panic", "ResetCounter-2026-11-28-175832.diag", "other.ips"):
            (self.system / name).write_text(name)
        game = self.home / chr_.GAME_LOG_DIRS[0][1]
        game.mkdir(parents=True)
        (game / "godot.log").write_text("game")

    def tearDown(self):
        self._tmp.cleanup()

    def test_copies_reports_logs_and_slice(self):
        runner = _runner()
        target = chr_.run(self.home, self.desktop, 3, self.system, NOW, runner)
        self.assertEqual(target.name, "hang-reports-2026-11-28-183000")
        self.assertEqual(sorted(p.name for p in (target / "reports").iterdir()),
                         [".WindowServer-2026-11-28-175709.ips", "ResetCounter-2026-11-28-175832.diag", "panic-full-2026-11-28-175832.0003.panic"])
        self.assertEqual((target / "game-logs" / "godot.log").read_text(), "game")
        self.assertTrue((target / "unified-log-slice.txt").exists())
        self.assertIn("3h", runner.cmd)
        report = (target / "COPY-REPORT.txt").read_text()
        self.assertIn("system reports: 3", report)
        self.assertIn("no viewer logs", report)

    def test_sources_untouched_and_new_folder_each_time(self):
        before = sorted(p.name for p in self.system.iterdir())
        first = chr_.run(self.home, self.desktop, 1, self.system, NOW, _runner())
        second = chr_.run(self.home, self.desktop, 1, self.system, NOW, _runner())
        self.assertNotEqual(first, second)
        self.assertEqual(second.name, first.name + "-2")
        self.assertEqual(sorted(p.name for p in self.system.iterdir()), before)

    def test_copy_never_overwrites(self):
        target = self.desktop / "t"
        target.mkdir()
        (target / "a.txt").write_text("old")
        source = self.system / "a.txt"
        source.write_text("new")
        chr_.copy_files([source], target, [])
        self.assertEqual((target / "a.txt").read_text(), "old")
        self.assertEqual((target / "a.txt.2").read_text(), "new")

    def test_missing_sources_and_failed_log_are_noted(self):
        def broken(cmd, **kwargs):
            raise OSError("no log tool")
        target = chr_.run(self.home / "none", self.desktop, 3, self.system / "gone", NOW, broken)
        report = (target / "COPY-REPORT.txt").read_text()
        self.assertIn("no WindowServer", report)
        self.assertIn("NO LOG SLICE", report)


if __name__ == "__main__":
    unittest.main()
