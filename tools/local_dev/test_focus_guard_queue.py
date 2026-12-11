"""ARC-DEV-4491: every automated `window` and `solo` run of the queue loads the focus guard on macOS, says so in its history
line, and `./arcanum queue --unguarded` lists the ones that did not."""
from __future__ import annotations

from datetime import datetime
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

from tools.local_dev import focus_guard, run_queue

LIB = Path("/tmp/arcanum-queue/focus-guard") / focus_guard.LIBRARY


def fake_library() -> tuple[Path | None, str]:
    return LIB, ""


def no_library() -> tuple[Path | None, str]:
    return None, "no clang"


class ApplyFocusGuardTests(unittest.TestCase):
    def apply(self, kind: str, command=("godot", "--path", "x"), priority: int = run_queue.NORMAL, environment=None,
              platform: str = "darwin", library=fake_library):
        environment = {} if environment is None else environment
        return run_queue.apply_focus_guard(kind, command, priority, environment, platform=platform, library=library), environment

    def test_every_automated_window_and_solo_run_gets_the_guard_on_macos(self) -> None:
        for kind in ("window", "solo"):
            for priority in (run_queue.NORMAL, run_queue.LOW):
                (state, note), environment = self.apply(kind, priority=priority)
                self.assertEqual((state, note), ("queue", ""), kind)
                self.assertEqual(environment[focus_guard.INSERT], str(LIB))

    def test_a_command_that_carries_the_guard_is_left_alone(self) -> None:
        command = ("env", f"{focus_guard.INSERT}={LIB}", "godot")
        (state, _), environment = self.apply("window", command)
        self.assertEqual(state, "smoke")
        self.assertNotIn(focus_guard.INSERT, environment)

    def test_the_queue_adds_its_library_before_one_already_in_the_environment(self) -> None:
        _, environment = self.apply("window", environment={focus_guard.INSERT: "/x/other.dylib"})
        self.assertEqual(environment[focus_guard.INSERT], f"{LIB}:/x/other.dylib")

    def test_a_replaced_or_unbuilt_guard_is_unguarded_and_says_why(self) -> None:
        (state, note), _ = self.apply("window", ("env", f"{focus_guard.INSERT}=/x/other.dylib", "godot"))
        self.assertEqual(state, "replaced")
        self.assertIn("not loaded", note)
        (state, note), environment = self.apply("solo", library=no_library)
        self.assertEqual((state, note), ("none", "no clang"))
        self.assertNotIn(focus_guard.INSERT, environment)

    def test_a_system_program_as_the_command_drops_the_guard_and_is_listed_unguarded(self) -> None:
        for program in ("/bin/sh", "/usr/bin/env", "/usr/bin/python3"):
            (state, note), _ = self.apply("window", (program, "-c", "godot"))
            self.assertEqual(state, "sip", program)
            self.assertIn("system program", note)
        self.assertIn("sip", run_queue.UNGUARDED_STATES)

    def test_a_script_with_a_system_interpreter_line_counts_as_a_system_program(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            script, plain = Path(temp) / "run.sh", Path(temp) / "tool"
            script.write_text("#!/bin/bash\necho\n")
            plain.write_text("#!/Users/me/venv/bin/python\n")
            self.assertEqual(self.apply("window", (str(script),))[0][0], "sip")
            self.assertEqual(self.apply("window", (str(plain),))[0][0], "queue")

    def test_runs_that_are_not_automated_windows_get_none(self) -> None:
        for kind in ("headless", "dotnet", "quick", "export"):
            (state, _), environment = self.apply(kind)
            self.assertIsNone(state)
            self.assertEqual(environment, {})
        (state, _), environment = self.apply("window", priority=run_queue.FRONT)  # the owner's own launch
        self.assertEqual(state, "owner")
        self.assertEqual(environment, {})
        (state, _), environment = self.apply("window", environment={run_queue.TAKE_FOCUS_ENV: "1"})
        self.assertEqual(state, "take-focus")
        (state, _), environment = self.apply("window", platform="linux")
        self.assertEqual(state, "other-os")
        self.assertNotIn(focus_guard.INSERT, environment)


class GuardLibraryTests(unittest.TestCase):
    def test_it_builds_once_into_the_queue_folder_and_reuses_the_file(self) -> None:
        with tempfile.TemporaryDirectory() as temp, mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": temp}):
            calls: list[Path] = []

            def build(target: Path):
                calls.append(target)
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(b"x")
                return target, ""

            first, why = run_queue.guard_library(build=build)
            second, _ = run_queue.guard_library(build=build)
            self.assertEqual((why, first, len(calls)), ("", second, 1))
            self.assertEqual(first.parent, run_queue.folder() / "focus-guard")
            self.assertEqual([item.name for item in first.parent.iterdir()], [first.name])  # no private file left
            self.assertEqual(run_queue.guard_library(build=lambda target: (None, "no clang"))[0], first)  # cached: no build

    def test_a_failed_build_is_reported_and_leaves_nothing(self) -> None:
        with tempfile.TemporaryDirectory() as temp, mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": temp}):
            self.assertEqual(run_queue.guard_library(build=lambda target: (None, "no clang")), (None, "no clang"))


class QueuedRunTests(unittest.TestCase):
    """The real wrapper: the command sees the guard in its environment and the history line records it."""

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.env = mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        self.env.start()
        for name in (run_queue.TICKET_ENV, run_queue.KIND_ENV, run_queue.TAKE_FOCUS_ENV, focus_guard.INSERT):
            os.environ.pop(name, None)
        patcher = mock.patch.object(run_queue.menubar, "ensure_running")
        patcher.start()
        self.addCleanup(patcher.stop)

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def run_command(self, kind: str) -> tuple[str, dict]:
        """(the DYLD_INSERT_LIBRARIES the child was started with, its history line). The child itself runs without it:
        dyld would refuse the fake library."""
        seen: list[str] = []
        real = run_queue.subprocess.Popen

        def popen(command, *args, env=None, **options):
            if list(command)[1:] != ["-c", "pass"]:  # the queue's own helpers (sleep watch) are not the command
                return real(command, *args, env=env, **options)
            seen.append((env or {}).get(focus_guard.INSERT, ""))
            clean = {key: value for key, value in (env or {}).items() if key != focus_guard.INSERT}
            return real(command, *args, env=clean, **options)

        with mock.patch.object(focus_guard, "supported", return_value=True), \
                mock.patch.object(run_queue, "guard_library", fake_library), \
                mock.patch.object(run_queue.subprocess, "Popen", popen):
            self.assertEqual(run_queue.run(kind, [sys.executable, "-c", "pass"], timeout=2, estimate=1), 0)
        lines = (run_queue.folder() / "history.jsonl").read_text().splitlines()
        return seen[0], json.loads(lines[-1])

    def test_window_and_solo_runs_load_the_guard_and_record_it(self) -> None:
        for kind in ("window", "solo"):
            seen, entry = self.run_command(kind)
            self.assertEqual(seen, str(LIB), kind)
            self.assertEqual(entry["focusGuard"], "queue", kind)

    def test_other_kinds_record_no_guard(self) -> None:
        seen, entry = self.run_command("dotnet")
        self.assertEqual(seen, "")
        self.assertNotIn("focusGuard", entry)


class UnguardedReportTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.env = mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        self.env.start()

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def write(self, *entries: dict) -> None:
        folder = run_queue._open_folder()
        (folder / "history.jsonl").write_text("".join(json.dumps(item) + "\n" for item in entries))

    def test_it_counts_states_and_lists_the_unguarded_by_checkout_and_command(self) -> None:
        now = datetime(2026, 12, 11, 12, 0).timestamp()
        base = {"startedAt": now, "kind": "window", "label": "", "cwd": "/w/arc-x", "command": "godot --path x"}
        self.write({**base, "focusGuard": "queue"},
                   {**base, "command": f"env {focus_guard.INSERT}=/t/{focus_guard.LIBRARY} godot"},  # before the field: by its command
                   {**base}, {**base},  # unrecorded and unguarded
                   {**base, "focusGuard": "none", "cwd": "/w/arc-y", "command": "godot --y"},
                   {**base, "kind": "dotnet"}, {**base, "startedAt": now - 3 * 86400, "focusGuard": "none"})
        lines = run_queue.unguarded_report("2026-12-11")
        self.assertIn("5 window/solo runs", lines[0])
        self.assertIn("queue 1", lines[0])
        self.assertIn("smoke 1", lines[0])
        self.assertEqual(lines[1], "unguarded: 3")
        self.assertIn("2x arc-x [unrecorded] godot --path x", lines[2])
        self.assertIn("1x arc-y [none] godot --y", lines[3])
        self.assertEqual(run_queue.unguarded_report("2026-01-01"), ["2026-01-01: no window or solo run"])


if __name__ == "__main__":
    unittest.main()
