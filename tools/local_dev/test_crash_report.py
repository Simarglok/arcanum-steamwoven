"""ARC-DEV-2997: a crashed Godot run keeps its macOS crash report beside its log."""
from __future__ import annotations

from datetime import datetime, timezone
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import unittest
import unittest.mock

from tools.local_dev import crash_report, run_log, run_queue
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

REPO = Path(__file__).resolve().parents[2]
STARTED, ENDED = 1_800_000_000.0, 1_800_000_010.0


def report(pid: int, captured: float, parent: int = 1) -> str:
    moment = datetime.fromtimestamp(captured, timezone.utc).strftime("%Y-%m-%d %H:%M:%S")
    return json.dumps({"bug_type": "309"}) + "\n" + json.dumps(
        {"pid": pid, "parentPid": parent, "captureTime": f"{moment}.5000 +0000"}, indent=1)


class KeepTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.source = Path(temp.name) / "reports"
        self.source.mkdir()
        self.log = Path(temp.name) / "run-000000000007-window.log"
        self.now = 0.0

    def write(self, name: str, text: str, written: float = ENDED + 5) -> None:
        path = self.source / name
        path.write_text(text)
        os.utime(path, (written, written))

    def keep(self, exit_code: int = -signal.SIGABRT, on_sleep=lambda: None) -> str | None:
        def sleep(seconds: float) -> None:
            self.now += seconds
            on_sleep()
        return crash_report.keep(self.log, 50, exit_code, STARTED, ENDED, source=self.source, sleep=sleep,
                                 clock=lambda: self.now)

    def test_the_report_of_the_run_is_copied_and_another_lanes_is_not(self) -> None:
        self.write("Godot-a.ips", report(51, STARTED + 5))
        self.write("Godot-b.ips", report(50, STARTED + 5))
        self.assertIn("run-000000000007-window.ips", self.keep() or "")
        copy = self.log.with_suffix(".ips")
        self.assertEqual(copy.read_text(), report(50, STARTED + 5))
        self.assertEqual(copy.stat().st_mode & 0o777, 0o600)

    def test_a_child_of_the_commands_shell_is_the_runs_process(self) -> None:
        self.write("Godot-a.ips", report(99, STARTED + 5, parent=50))
        self.assertIn("crash report: ", self.keep(128 + signal.SIGSEGV) or "")

    def test_a_reused_process_number_is_not_the_run(self) -> None:
        self.write("Godot-a.ips", report(50, STARTED - 60))
        self.assertIn("no macOS crash report", self.keep() or "")
        self.assertFalse(self.log.with_suffix(".ips").exists())
        self.assertGreaterEqual(self.now, crash_report.WAIT_SECONDS)

    def test_a_report_that_comes_late_and_in_parts_is_waited_for(self) -> None:
        whole = report(50, ENDED)

        def arrive() -> None:
            if self.now == 1.0:
                self.write("Godot-a.ips", whole[:60])
            elif self.now == 2.0:
                self.write("Godot-a.ips", whole)
        self.assertIn("crash report: ", self.keep(on_sleep=arrive) or "")
        self.assertEqual(self.log.with_suffix(".ips").read_text(), whole)

    def test_only_a_crash_signal_waits_and_only_where_reports_are_kept(self) -> None:
        for code in (0, 1, -signal.SIGTERM, 128 + signal.SIGINT, -signal.SIGKILL):
            self.assertIsNone(self.keep(code))
        self.source = self.source / "none"
        self.assertIsNone(self.keep())
        self.assertEqual(self.now, 0.0)

    def test_the_copy_goes_with_its_log(self) -> None:
        with tempfile.TemporaryDirectory() as home, unittest.mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": home}), \
                unittest.mock.patch.object(run_log, "KEEP_LOGS", 2):
            for seq in (1, 2):
                log = run_log.open_log(seq, "window", [])
                log.write_text("x")
                log.with_suffix(".ips").write_text("r")
                os.utime(log, (seq, seq))
            run_log.open_log(3, "window", [])
            self.assertEqual(sorted(path.name for path in run_log.folder().iterdir()),
                             ["run-000000000002-window.ips", "run-000000000002-window.log"])


class WrapperTests(unittest.TestCase):
    # The commands end with 134 (128 + SIGABRT, as a shell passes a crash on) and not by the signal itself: for that macOS
    # writes a real report and shows a dialog over the owner's game. KeepTests holds the code of the signal itself, -6.
    def test_an_aborted_run_names_its_report(self) -> None:
        with tempfile.TemporaryDirectory() as home:
            reports = Path(home) / "Library" / "Logs" / "DiagnosticReports"
            reports.mkdir(parents=True)
            code = ("import datetime, json, os, pathlib\n"
                    "now = datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%d %H:%M:%S.%f +0000')\n"
                    f"pathlib.Path({str(reports)!r}, 'Godot-x.ips').write_text('{{}}\\n' + json.dumps("
                    "{'pid': os.getpid(), 'parentPid': 1, 'captureTime': now}))\n"
                    "os._exit(134)\n")
            environment = {**os.environ, "HOME": home, "ARCANUM_LOCAL_HOME": str(Path(home) / "local"),
                           run_queue.SLEEP_WATCH_ENV: "0", "ARCANUM_QUEUE_BUILD_SERVER_SHUTDOWN": "0"}
            environment.pop("ARCANUM_QUEUE_TICKET", None)
            result = subprocess.run([sys.executable, "-B", str(REPO / "arcanum"), "run", "--kind", "headless",
                                     "--start-within", "0", "--", sys.executable, "-c", code],
                                    capture_output=True, text=True, env=environment, timeout=HANG_GUARD_SECONDS)
            lines = result.stdout.splitlines()
            self.assertTrue(lines[0].startswith("FAIL exit=134 "), result.stdout + result.stderr)
            self.assertTrue(lines[-1].startswith("crash report: "), lines)
            self.assertTrue(Path(lines[-1].split("crash report: ")[1].split(" (local")[0]).is_file())

    def test_an_interrupt_in_the_wait_comes_after_the_result_and_stops_the_caller(self) -> None:
        with tempfile.TemporaryDirectory() as home:
            (Path(home) / "Library" / "Logs" / "DiagnosticReports").mkdir(parents=True)
            caller = (f"import sys; sys.path.insert(0, {str(REPO)!r})\n"
                      "from tools.local_dev import crash_report, run_queue\n"
                      "def interrupted(*_, **__): raise KeyboardInterrupt\n"
                      "crash_report.keep = interrupted\n"
                      "run_queue.run('headless', [sys.executable, '-c', 'import os; os._exit(134)'], quiet=True)\n"
                      "print('NEXT STEP')\n")
            environment = {**os.environ, "HOME": home, "ARCANUM_LOCAL_HOME": str(Path(home) / "local"),
                           run_queue.SLEEP_WATCH_ENV: "0"}
            environment.pop("ARCANUM_QUEUE_TICKET", None)
            result = subprocess.run([sys.executable, "-B", "-c", caller], capture_output=True, text=True,
                                    env=environment, timeout=HANG_GUARD_SECONDS)
            self.assertIn("FAIL exit=134 ", result.stdout, result.stderr)
            self.assertNotIn("NEXT STEP", result.stdout)
            self.assertIn("KeyboardInterrupt", result.stderr)


if __name__ == "__main__":
    unittest.main()
