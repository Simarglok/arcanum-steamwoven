"""ARC-DEV-037: ./arcanum run writes the command's output to a log file and prints only PASS or FAIL with the first
error; --verbose streams it as before."""
from __future__ import annotations

from contextlib import redirect_stderr, redirect_stdout
import io
import os
import shutil
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

from tools.local_dev import run_log, run_queue
from tools.local_dev.hang_guard import GATED_LIMIT, HANG_GUARD_SECONDS, started

REPO = Path(__file__).resolve().parents[2]
ARCANUM = REPO / "arcanum"


class ErrorLineTests(unittest.TestCase):
    def test_godot_dotnet_python_and_smoke_errors_are_found(self) -> None:
        for line in ("ERROR: Cannot open file 'res://x.tscn'.", "SCRIPT ERROR: Invalid call.", "USER ERROR: bad",
                     "src/A.cs(3,5): error CS0103: The name 'x' does not exist", "  Failed SomeTest [12 ms]",
                     "Failed!  - Failed:     2, Passed:    10, Skipped: 0", "Traceback (most recent call last):",
                     "Unhandled exception. System.InvalidOperationException: nope",
                     "ARC-RENDER-003 self-test FAIL RenderFailure", "result=AREA_CAPTURE_FAILED map=x",
                     "ARC-RENDER-004 native-smoke failure mode=area stage=Arguments code=Usage", "[FAIL] probe",
                     "Failed: 0, Errors: 3", "    3 Error(s)", "ValueError: bad value", "fatal: not a git repository",
                     "error: pathspec 'x' did not match", "sh: godot: command not found", "Segmentation fault: 11"):
            self.assertTrue(run_log.is_error(line), line)

    def test_passing_summaries_and_ordinary_lines_are_not_errors(self) -> None:
        for line in ("Build succeeded.", "    0 Error(s)", "Passed!  - Failed:     0, Passed:    10, Skipped: 0",
                     "ARC-UI-004 native-smoke inventory PASS {}", "errors=0 warnings=0", "the error budget is fine",
                     "WALL_PASSWALL_UNOBSERVED is not a failure code", "Errors: 0, Failed: 0",
                     "    0 Warning(s)", "Time Elapsed 00:00:03.21"):
            self.assertFalse(run_log.is_error(line), line)

    def test_first_error_keeps_three_lines_before_and_forty_in_all(self) -> None:
        lines = [f"line {number}" for number in range(100)]
        lines[50] = "ERROR: first"
        lines[70] = "ERROR: second"
        index, context = run_log.first_error(lines)
        self.assertEqual(index, 50)
        self.assertEqual(len(context), run_log.CONTEXT_LINES)
        self.assertEqual(context[:4], ["line 47", "line 48", "line 49", "ERROR: first"])

    def test_long_lines_are_cut(self) -> None:
        _, context = run_log.first_error(["ERROR: " + "x" * 1000])
        self.assertEqual(len(context[0]), run_log.MAX_WIDTH + len(" ..."))


class SummaryTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.log = Path(self.temp.name) / "run.log"

    def tearDown(self) -> None:
        self.temp.cleanup()

    def summary(self, text: str, code: int) -> list[str]:
        self.log.write_text(text)
        return run_log.summary(self.log, code, 3.0)

    def test_a_clean_pass_is_one_line(self) -> None:
        self.assertEqual(self.summary("a\nb\n", 0), [f"PASS exit=0 ran=3s lines=2 log={self.log}"])

    def test_a_pass_with_logged_errors_names_the_first(self) -> None:
        lines = self.summary("ok\nSCRIPT ERROR: one\nERROR: two\n", 0)
        self.assertEqual(len(lines), 2)
        self.assertEqual(lines[1], "note: 2 error line(s) in the log; first (line 2): SCRIPT ERROR: one")

    def test_a_failure_shows_the_first_error_with_context(self) -> None:
        lines = self.summary("start\nstage 1\nERROR: boom\n   at: x.cs:3\n", 1)
        self.assertEqual(lines[0], f"FAIL exit=1 ran=3s lines=4 log={self.log}")
        self.assertEqual(lines[1], "first error at line 3 of 4 (1 error line(s)):")
        self.assertEqual(lines[2:], ["start", "stage 1", "ERROR: boom", "   at: x.cs:3"])

    def test_a_failure_also_names_a_last_error_beyond_the_context(self) -> None:
        text = "ERROR: harmless startup noise\n" + "".join(f"line {number}\n" for number in range(100)) + \
            "ARC-RENDER-004 native-smoke failure mode=area stage=Load code=X\n"
        lines = self.summary(text, 1)
        self.assertEqual(lines[1], "first error at line 1 of 102 (2 error line(s)):")
        self.assertEqual(lines[-1], "last error (line 102): ARC-RENDER-004 native-smoke failure mode=area stage=Load code=X")
        self.assertEqual(len(lines), 2 + run_log.CONTEXT_LINES + 1)
        near = self.summary("ERROR: one\nERROR: two\n", 1)
        self.assertEqual(near[2:], ["ERROR: one", "ERROR: two"])  # the last error is already shown

    def test_a_signal_after_pass_lines_and_shutdown_leaks_is_named_a_shutdown_crash(self) -> None:
        text = ("ARC-UI-006 self-test app PASS ok\nARC-WORLD-001 self-test PASS combined\n"
                "ERROR: Leaked unsafe reference to object: InputEventKey\n   at: finalize (csharp_script.cpp:179)\n"
                "WARNING: 4 ObjectDB instances were leaked at exit\n")
        lines = self.summary(text, -11)
        self.assertEqual(lines[0], f"FAIL exit=-11 ran=3s lines=5 log={self.log}")
        self.assertEqual(lines[1], "note: killed by SIGSEGV after the last PASS line (line 2) and Godot's shutdown leak "
                                   "lines, with no other error line between them: looks like a crash at engine shutdown "
                                   "(ARC-DEV-2360); retry once, a repeat is a real failure")
        self.assertEqual(lines[2], "first error at line 3 of 5 (1 error line(s)):")  # the usual failure lines still follow
        self.assertEqual(self.summary(text, 139)[1], lines[1])  # a wrapper's 128 + 11 is the same signal

    def test_a_finalizer_thread_crash_of_godot_dotnet_is_named_an_engine_crash(self) -> None:  # ARC-DEV-2412
        handler = ("ERROR: /root: The caller thread can't call the function `propagate_notification()` on this node.\n"
                   "   C# backtrace (most recent call first):\n       [1] void Godot.StringName.Dispose(bool) (StringName.cs:39)\n"
                   "       [2] void Godot.StringName.Finalize() (StringName.cs:24)\n"
                   "handle_crash: Program crashed with signal 11\n")
        text = "ARC-UI-006 smoke PASS ok\n" + handler
        lines = self.summary(text, -6)
        self.assertTrue(lines[1].startswith("note: killed by SIGABRT in a Godot type's Finalize on the .NET finalizer thread (ARC-DEV-2412"), lines[1])
        self.assertTrue(run_log.engine_finalizer_crash(text.splitlines()))
        # the .NET runtime's own fatal error, with the same backtrace
        dotnet = ("Fatal error. System.AccessViolationException: Attempted to read or write protected memory.\n"
                  "   at Godot.DisposablesTracker.UnregisterDisposable(System.WeakReference`1<System.IDisposable>)\n"
                  "   at Godot.StringName.Finalize()\n")
        self.assertTrue(run_log.engine_finalizer_crash(dotnet.splitlines()))
        # a crash without a Godot Finalize, and a Finalize without a crash, are not this crash
        self.assertFalse(run_log.engine_finalizer_crash("handle_crash: Program crashed with signal 11\n   at MyApp.Foo()\n".splitlines()))
        self.assertFalse(run_log.engine_finalizer_crash("   at Godot.StringName.Finalize()\nARC-UI-006 smoke PASS ok\n".splitlines()))
        # a failure the log printed before the crash is a real failure that crashed too
        for failure in ("ARC-RENDER-007 frontier=InvalidOperationException", "ARC-X native-smoke failure mode=area stage=Upload", "ARC-X smoke FAIL cast"):
            self.assertFalse(run_log.engine_finalizer_crash([failure] + text.splitlines()), failure)

    def test_a_signal_note_claims_no_more_than_the_log_shows(self) -> None:
        self.assertEqual(self.summary("start\nstage 1\n", -11)[1],
                         "note: killed by SIGSEGV and the log has no PASS line: a crash, not a shutdown crash")
        self.assertEqual(self.summary("stage PASS\nstage 2\n", -6)[1],
                         "note: killed by SIGABRT after the last PASS line (line 1) with no shutdown leak line: "
                         "read what follows it")
        # an error line after the last PASS, or a leak line before it, is not a shutdown crash alone
        self.assertEqual(self.summary("stage PASS\nERROR: boom\nERROR: Leaked unsafe reference to object: X\n", -11)[1],
                         "note: killed by SIGSEGV; an error line follows the last PASS line (line 1), so this is not a "
                         "shutdown crash alone: read it")
        self.assertIn("no shutdown leak line",
                      self.summary("ERROR: Leaked unsafe reference to object: X\nstage PASS\n", -11)[1])
        # SIGKILL and an unknown number are not crashes; a plain failure gets no note
        self.assertEqual(self.summary("stage PASS\n", -9)[1], "note: ended by SIGKILL, not a crash signal")
        self.assertEqual(self.summary("stage PASS\n", -200)[1], "note: ended by signal 200, not a crash signal")
        self.assertNotIn("note: killed", " ".join(self.summary("stage PASS\nERROR: boom\n", 1)))
        self.assertIsNone(run_log.signal_note([], 124))
        self.assertIsNone(run_log.signal_note([], 0))

    def test_a_failure_without_an_error_line_shows_the_tail(self) -> None:
        lines = self.summary("".join(f"line {number}\n" for number in range(60)), 124)
        self.assertEqual(lines[1], "no error line found; the last 40 lines:")
        self.assertEqual(lines[2], "line 20")
        self.assertEqual(len(lines), 42)
        self.assertEqual(self.summary("", 2)[1:], ["the command printed nothing"])


class LogFolderTests(unittest.TestCase):
    def test_only_the_newest_logs_are_kept(self) -> None:
        with tempfile.TemporaryDirectory() as temp, patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": temp}), \
                patch.object(run_log, "KEEP_LOGS", 3):
            for seq in range(1, 6):
                run_log.open_log(seq, "dotnet", ()).write_text("x")
            names = sorted(path.name for path in run_log.folder().iterdir())
            self.assertEqual(names, [f"run-{seq:012d}-dotnet.log" for seq in (3, 4, 5)])

    def test_a_live_ticket_keeps_its_log_and_an_ended_one_goes_by_its_last_write(self) -> None:  # ARC-DEV-3818
        with tempfile.TemporaryDirectory() as temp, patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": temp}), \
                patch.object(run_log, "KEEP_LOGS", 3):
            fd, ticket_path, ticket = run_queue._enqueue("dotnet", "long", ["true"], run_queue.NORMAL, 0, 0)
            try:
                running = run_queue.open_log(ticket["seq"], "dotnet")
                running.write_text("")
                os.utime(running, (1, 1))  # silent for longer than every newer run
                for seq in range(100, 110):
                    run_queue.open_log(seq, "dotnet").write_text("x")
                self.assertTrue(running.exists())
                self.assertEqual(len(list(run_log.folder().iterdir())), 4)  # the live one and the newest three
                run_log.touch_log(running)  # it ends
            finally:
                ticket_path.unlink()
                os.close(fd)
            run_queue.open_log(110, "dotnet").write_text("x")
            run_queue.open_log(111, "dotnet").write_text("x")
            self.assertTrue(running.exists())  # lowest ticket number, but ended after the others
            os.utime(running, (1, 1))
            run_queue.open_log(112, "dotnet")
            self.assertFalse(running.exists())  # no ticket protects it and it is the longest ended


class WrapperTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.env = {**os.environ, "ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home"),
                    "ARCANUM_QUEUE_BUILD_SERVER_SHUTDOWN": "0",
                    run_queue.SLEEP_WATCH_ENV: "0"}  # ARC-DEV-3945: not this Mac's power state
        self.env.pop("ARCANUM_QUEUE_TICKET", None)
        self.env.pop("PYTHONUNBUFFERED", None)  # a suite run inside the queue must still test that the queue sets it

    def tearDown(self) -> None:
        self.temp.cleanup()

    def run_wrapper(self, code: str, *extra: str, limit_gate: Path | None = None) -> subprocess.CompletedProcess:
        # The start check has its own tests (test_start_check); these commands print no start line.
        program = ["-c", GATED_LIMIT, str(REPO), str(limit_gate)] if limit_gate is not None else []
        return subprocess.run([sys.executable, "-B", *program, str(ARCANUM), "run", "--kind", "headless", "--start-within", "0",
                               *extra, "--",
                               sys.executable, "-c", code], capture_output=True, text=True, env=self.env, timeout=HANG_GUARD_SECONDS)

    def test_a_running_run_keeps_its_log_while_newer_runs_start(self) -> None:  # ARC-DEV-3818
        code = (f"import sys; sys.path.insert(0, {str(REPO)!r})\n"
                "from tools.local_dev import run_log, run_queue\n"
                "run_log.KEEP_LOGS = 3\n"
                "print('before the newer runs')\n"
                "for seq in range(1000, 1010): run_queue.open_log(seq, 'headless').write_text('x')\n")
        result = self.run_wrapper(code)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn(" lines=1 ", result.stdout)
        with patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": self.env["ARCANUM_LOCAL_HOME"]}), \
                patch.object(run_log, "KEEP_LOGS", 3):
            run_queue.open_log(1010, "headless")  # the next run after it ended: the long run's log is the latest ended
            names = [path.name for path in run_log.folder().iterdir()]
        self.assertEqual(len(names), 2, names)
        self.assertIn("run-000000000001-headless.log", names)

    def test_quiet_by_default_the_output_goes_to_the_log(self) -> None:
        code = ("import sys\nfor n in range(500): print('noise', n)\nsys.stdout.flush()\n"
                "print('ERROR: broken thing', file=sys.stderr)\nsys.exit(3)")
        result = self.run_wrapper(code)
        self.assertEqual(result.returncode, 3)
        self.assertNotIn("noise 1\n", result.stdout)
        self.assertIn("noise 499", result.stdout)  # the context before the error
        out = result.stdout.splitlines()
        self.assertTrue(out[0].startswith("FAIL exit=3 "), out)
        self.assertIn("ERROR: broken thing", out)
        self.assertLessEqual(len(out), 2 + run_log.CONTEXT_LINES)
        log = Path(out[0].split("log=", 1)[1])
        text = log.read_text()
        self.assertIn("noise 499", text)
        self.assertIn("ERROR: broken thing", text)
        self.assertIn(f"ARCANUM_QUEUE log ticket=", result.stderr)
        self.assertIn("ARCANUM_QUEUE start ticket=", result.stderr)
        self.assertIn("ARCANUM_QUEUE end ticket=", result.stderr)

    def test_a_quiet_run_tells_the_log_sink_its_log(self) -> None:
        # ARC-DEV-063: the smoke runner reads its stages' PASS lines from the log the sink names; a loud run has none.
        logs: list[Path] = []
        with patch.dict(os.environ, self.env, clear=True), redirect_stderr(io.StringIO()), redirect_stdout(io.StringIO()):
            code = run_queue.run("headless", [sys.executable, "-c", "print('ARC-X stage PASS')"], quiet=True,
                                 log_sink=logs.append)
            loud = run_queue.run("headless", [sys.executable, "-c", "pass"], log_sink=logs.append)
        self.assertEqual((code, loud, len(logs)), (0, 0, 1))
        self.assertIn("ARC-X stage PASS", logs[0].read_text())

    def test_a_pass_prints_one_line(self) -> None:
        result = self.run_wrapper("print('hello')")
        self.assertEqual(result.returncode, 0)
        self.assertEqual(len(result.stdout.splitlines()), 1)
        self.assertTrue(result.stdout.startswith("PASS exit=0 "))

    def test_a_run_out_of_time_fails_with_124(self) -> None:
        gate = Path(self.temp.name) / "started"  # the limit begins once the command has printed
        result = self.run_wrapper(f"import time; print('waiting', flush=True); {started(gate)}; time.sleep(60)", "--timeout", "0.01",
                                  limit_gate=gate)
        self.assertEqual(result.returncode, 124)
        out = result.stdout.splitlines()
        self.assertTrue(out[0].startswith("FAIL exit=124 "), out)
        self.assertIn("waiting", out)

    def test_a_nested_run_writes_into_its_parents_log_with_one_summary(self) -> None:
        inner = f"{sys.executable} -B {ARCANUM} run --kind headless -- {sys.executable} -c \"print('inner says hi')\""
        result = subprocess.run([sys.executable, "-B", str(ARCANUM), "run", "--kind", "headless", "--start-within", "0",
                                 "--", "sh", "-c", inner],
                                capture_output=True, text=True, env=self.env, timeout=HANG_GUARD_SECONDS)
        self.assertEqual(result.returncode, 0, result.stderr)
        out = result.stdout.splitlines()
        self.assertEqual(len(out), 1, out)
        self.assertIn("inner says hi", Path(out[0].split("log=", 1)[1]).read_text())

    def test_a_log_folder_that_cannot_be_used_leaves_no_ticket(self) -> None:
        home = Path(self.env["ARCANUM_LOCAL_HOME"])
        home.mkdir(parents=True)
        (home / "elsewhere").mkdir()
        (home / "run-logs").symlink_to(home / "elsewhere")
        result = self.run_wrapper("print('never')")
        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn("never", result.stdout)
        self.assertEqual(list((home / "run-queue").glob("t-*.json")), [])

    def test_the_log_fills_while_the_command_runs(self) -> None:
        # ARC-DEV-041: a Python command (the export endpoint) wrote nothing to the log until it ended; the queue now runs
        # it unbuffered, so the start check can read the log while the command still runs.
        release = Path(self.temp.name) / "release"
        code = (f"import os, time\nprint('first line')\ndeadline = time.time() + {2 * HANG_GUARD_SECONDS}\n"
                f"while not os.path.exists({str(release)!r}) and time.time() < deadline: time.sleep(0.05)\n"
                f"print('second line')")
        process = subprocess.Popen([sys.executable, "-B", str(ARCANUM), "run", "--kind", "headless", "--start-within",
                                    "0", "--", sys.executable, "-c", code], stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                   text=True, env=self.env)
        try:
            logs = Path(self.env["ARCANUM_LOCAL_HOME"]) / "run-logs"
            deadline = time.monotonic() + HANG_GUARD_SECONDS
            while not any("first line" in item.read_text() for item in logs.glob("run-*.log")):
                self.assertIsNone(process.poll(), "the command ended before its first line reached the log")
                self.assertLess(time.monotonic(), deadline, "the first line did not reach the log while the run went")
                time.sleep(0.05)
        finally:
            release.touch()
            out, err = process.communicate(timeout=HANG_GUARD_SECONDS)
        self.assertEqual(process.returncode, 0, err)
        self.assertIn("second line", Path(out.splitlines()[0].split("log=", 1)[1]).read_text())

    def dotnet_run(self, root: Path) -> tuple[subprocess.CompletedProcess, str]:
        other = Path(self.temp.name) / "homebrew"
        other.mkdir()
        (other / "dotnet").write_text("#!/bin/sh\necho homebrew-sdk\n")
        (other / "dotnet").chmod(0o755)
        env = {**self.env, "DOTNET_ROOT": str(root), "PATH": f"{other}:/usr/bin:/bin"}
        result = subprocess.run([sys.executable, "-B", str(ARCANUM), "run", "--kind", "dotnet", "--", "sh", "-c",
                                 'dotnet; echo "root=$DOTNET_ROOT"'], capture_output=True, text=True, env=env, timeout=HANG_GUARD_SECONDS)
        return result, Path(result.stdout.splitlines()[0].split("log=", 1)[1]).read_text()

    def test_dotnet_is_the_pinned_sdk_not_the_first_on_path(self) -> None:
        # ARC-DEV-041: `dotnet build-server shutdown` in the queue found Homebrew's 8.0.131 first on PATH.
        root = Path(self.temp.name) / "pinned"
        root.mkdir()
        (root / "dotnet").write_text("#!/bin/sh\necho pinned-sdk\n")
        (root / "dotnet").chmod(0o755)
        result, text = self.dotnet_run(root)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("pinned-sdk", text)
        self.assertNotIn("homebrew-sdk", text)
        self.assertIn(f"root={root}", text)

    def test_a_missing_pinned_sdk_refuses_the_run_with_the_install_line(self) -> None:  # ARC-DEV-3775: never another SDK from PATH
        env = {**self.env, "DOTNET_ROOT": str(Path(self.temp.name) / "no-sdk"), "PATH": "/usr/bin:/bin"}
        result = subprocess.run([sys.executable, "-B", str(ARCANUM), "run", "--kind", "dotnet", "--", "sh", "-c", "dotnet --version"],
                                capture_output=True, text=True, env=env, timeout=HANG_GUARD_SECONDS)
        self.assertEqual((result.returncode, result.stdout), (run_queue.MISSING_SDK_EXIT, ""))
        self.assertEqual(result.stderr.count("\n"), 1, result.stderr)
        self.assertIn("install it with: ", result.stderr)

    def test_verbose_streams_as_before(self) -> None:
        result = self.run_wrapper("print('hello')", "--verbose")
        self.assertEqual(result.returncode, 0)
        self.assertEqual(result.stdout, "hello\n")
        self.assertNotIn("ARCANUM_QUEUE log", result.stderr)


class ExportStepTests(unittest.TestCase):
    """ARC-DEV-041: the terrain export names each step in its own output (the queue's run log) and, when one fails,
    its exit code, evidence log and last lines, so the run log is not empty while the steps log elsewhere."""

    def test_steps_are_named_and_a_failure_shows_its_log_tail(self) -> None:
        source = (REPO / "tools/terrain-viewer/Godot/tools/validate-macos.sh").read_text()
        function = "run_log() {" + source.split("\nrun_log() {", 1)[1].split("\n}\n", 1)[0] + "\n}\n"
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "evidence").mkdir()
            script = root / "steps.sh"
            script.write_text("set -eu\n" + function + "run_log ok.log sh -c 'echo fine'\n"
                              "run_log bad.log sh -c 'echo first; echo why it broke; exit 7'\necho after\n")
            result = subprocess.run(["/bin/sh", str(script)], capture_output=True, text=True, timeout=HANG_GUARD_SECONDS,
                                    env={**os.environ, "task": "ARC-DEV-015", "area_task": "0", "build_root": str(root)})
            self.assertEqual(result.returncode, 7, result.stderr)
            evidence = root / "evidence"
            self.assertEqual(result.stdout.splitlines(), [
                "validate-macos: step ok.log", "validate-macos: step bad.log",
                f"validate-macos: step bad.log FAILED exit=7 log={evidence / 'bad.log'}", "first", "why it broke"])
            self.assertEqual((evidence / "ok.log").read_text(), "fine\n")
            self.assertTrue(run_log.is_error(result.stdout.splitlines()[2]))
            self.assertFalse(run_log.is_error(result.stdout.splitlines()[0]))


@unittest.skipUnless(os.access("/Applications/Godot_mono.app/Contents/MacOS/Godot", os.X_OK), "the pinned Godot is absent")
class ExportGatesRunTests(unittest.TestCase):
    """ARC-DEV-3648: the daily's gates-only export run of the real script in a synthetic repository with a failing SDK: no
    local configuration, the failed gate named, a non-zero exit."""

    def test_a_failing_gate_fails_the_gates_only_run_and_a_used_folder_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory).resolve()
            repo, sdk, gates = root / "repo", root / "sdk", root / "gates"
            tools = repo / "tools" / "terrain-viewer" / "Godot" / "tools"
            tools.mkdir(parents=True)
            sdk.mkdir()
            for project in ("src/One", "tools/terrain-viewer/Godot"):  # the lock files the script's cleanup restores
                (repo / project).mkdir(parents=True, exist_ok=True)
                (repo / project / "packages.lock.json").write_text("{}\n")
            shutil.copyfile(REPO / "tools/terrain-viewer/Godot/tools/validate-macos.sh", tools / "validate-macos.sh")
            (repo / "tools/local_dev").mkdir()
            for name in ("tools/local_dev/sdk.py", "global.json"):  # the script asks sdk.py for the folder and the version
                shutil.copyfile(REPO / name, repo / name)
            (sdk / "dotnet").write_text("#!/bin/sh\necho 'error NU1004: synthetic restore failure'\nexit 7\n")
            (sdk / "dotnet").chmod(0o755)
            environment = {"HOME": str(root), "PATH": "/usr/bin:/bin", "TMPDIR": str(root), "DOTNET_ROOT": str(sdk),
                           "ARCANUM_TERRAIN_GATES_DIR": str(gates), "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@t",
                           "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@t"}
            for arguments in (("init", "-q"), ("add", "tools", "src", "global.json"), ("commit", "-qm", "c")):
                subprocess.run(["git", *arguments], cwd=repo, check=True, capture_output=True, env=environment)
            command = ["/bin/sh", "tools/terrain-viewer/Godot/tools/validate-macos.sh"]
            result = subprocess.run(command, cwd=repo, capture_output=True, text=True, timeout=HANG_GUARD_SECONDS, env=environment)
            self.assertEqual(result.returncode, 7, result.stdout + result.stderr)
            self.assertIn("validate-macos: step locked-restore.log FAILED exit=7", result.stdout)
            self.assertIn("synthetic restore failure", result.stdout)
            self.assertFalse((repo / "artifacts").exists(), "nothing is written where a real export registers")
            again = subprocess.run(command, cwd=repo, capture_output=True, text=True, timeout=HANG_GUARD_SECONDS, env=environment)
            self.assertEqual(again.returncode, 2)
            self.assertIn("must not exist yet", again.stderr)


if __name__ == "__main__":
    unittest.main()
