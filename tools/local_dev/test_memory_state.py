"""ARC-DEV-3681: the memory reading of a solo run, on synthetic macOS output, and what a solo run does with it."""
from __future__ import annotations

import contextlib
import io
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from tools.local_dev import memory_state, run_queue, start_check

NORMAL_OUTPUT = ("The system has 25769803776 (1572864 pages with a page size of 16384).\n"
                 "System-wide memory free percentage: 72%\n")
LOW_OUTPUT = NORMAL_OUTPUT.replace("72%", "35%")
NORMAL_STATE = memory_state.MemoryState(72, "normal")
LOW_STATE = memory_state.MemoryState(35, "warning")
UNREADABLE = memory_state.MemoryState(None, None)


class ParseTests(unittest.TestCase):
    def test_normal(self) -> None:
        state = memory_state.parse(NORMAL_OUTPUT, "1\n")
        self.assertEqual(state, NORMAL_STATE)
        self.assertFalse(state.low)
        self.assertIsNone(state.warning())
        self.assertEqual(state.describe(), "memory free=72% pressure=normal")

    def test_low(self) -> None:
        state = memory_state.parse(LOW_OUTPUT, "2\n")
        self.assertEqual(state, LOW_STATE)
        self.assertEqual(state.describe(), "memory free=35% pressure=warning (low)")
        warning = state.warning()
        for text in ("pressure level warning (35% free)", "Agent hibernation", "idle agent sessions", "orca diagnostics memory"):
            self.assertIn(text, warning)

    def test_the_level_decides_whatever_the_free_percentage(self) -> None:
        for free in (0, 5, 35, 72, None):
            self.assertFalse(memory_state.MemoryState(free, "normal").low, free)
            self.assertIsNone(memory_state.MemoryState(free, "normal").warning(), free)
            for level in ("warning", "critical"):
                self.assertTrue(memory_state.MemoryState(free, level).low, (free, level))
        self.assertEqual(memory_state.parse(NORMAL_OUTPUT, "4").pressure, "critical")
        self.assertIn("pressure level critical (unreadable free)", memory_state.MemoryState(None, "critical").warning())

    def test_the_free_percentage_decides_only_without_a_level(self) -> None:
        limit = memory_state.FALLBACK_LOW_FREE_PERCENT
        self.assertFalse(memory_state.MemoryState(limit, None).low)
        state = memory_state.MemoryState(limit - 1, None)
        self.assertTrue(state.low)
        self.assertEqual(state.describe(), f"memory free={limit - 1}% pressure=unreadable (low)")
        self.assertIn(f"{limit - 1}% free, below {limit}% (pressure level unreadable)", state.warning())

    def test_unreadable(self) -> None:
        for output, level in (("", ""), ("something else\n", "7"), ("System-wide memory free percentage: 900%\n", "x"),
                              ("System-wide memory free percentage: n/a\n", "")):
            state = memory_state.parse(output, level)
            self.assertEqual(state, UNREADABLE, output)
            self.assertFalse(state.low)
            self.assertEqual(state.describe(), "memory free=unreadable pressure=unreadable")

    def test_read_never_raises(self) -> None:
        def missing(*_: object, **__: object) -> None:
            raise FileNotFoundError("no such tool")

        def hung(command: list[str], **_: object) -> None:
            raise subprocess.TimeoutExpired(command, 1)

        def failed(command: list[str], **_: object) -> subprocess.CompletedProcess:
            return subprocess.CompletedProcess(command, 1, NORMAL_OUTPUT, "")

        for call in (missing, hung, failed):
            self.assertEqual(memory_state.read(call), UNREADABLE)

    def test_the_lines_are_neither_a_start_line_nor_an_error(self) -> None:
        from tools.local_dev import run_log

        check = start_check.for_run("solo", None, None)
        for strict in (False, True):
            _, lines, _ = run_queue.memory_note(strict, lambda: LOW_STATE)
            lines = [f"ARCANUM_QUEUE ticket=1 {line}" for line in lines]
            self.assertIsNone(start_check.scan(check, lines))
            self.assertFalse([line for line in lines if run_log.is_error(line)])


class SoloRunTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.root / "home"), run_queue.SHUTDOWN_ENV: "0",
                                           run_queue.SLEEP_WATCH_ENV: "0"})  # ARC-DEV-3945: not this Mac's power state
        self.env.start()
        os.environ.pop(run_queue.TICKET_ENV, None)
        self.menubar = patch.object(run_queue.menubar, "ensure_running")
        self.menubar.start()
        self.playing = patch.object(run_queue, "playing_state", return_value=None)
        self.playing.start()
        self.game = patch.object(run_queue, "game_ticket", return_value=None)
        self.game.start()
        self.ran = self.root / "ran"

    def tearDown(self) -> None:
        self.game.stop()
        self.playing.stop()
        self.menubar.stop()
        self.env.stop()
        self.temp.cleanup()

    def solo(self, state: memory_state.MemoryState, *, strict: bool = False, quiet: bool = True,
             kind: str = "solo") -> tuple[int, str, str, str]:
        """(exit, stdout, stderr, the log) of one run whose command touches self.ran."""
        out, err, logs = io.StringIO(), io.StringIO(), []
        command = [sys.executable, "-c", f"open({str(self.ran)!r}, 'w').write('x'); print('measured')"]
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            code = run_queue.run(kind, command, quiet=quiet, strict_memory=strict, read_memory=lambda: state,
                                 log_sink=logs.append)
        return code, out.getvalue(), err.getvalue(), logs[0].read_text() if logs else ""

    def entry(self) -> dict:
        return json.loads((run_queue.folder() / "history.jsonl").read_text().splitlines()[-1])

    def test_the_log_and_the_pass_line_say_the_memory_state(self) -> None:
        code, out, _, log = self.solo(NORMAL_STATE)
        self.assertEqual(code, 0)
        first = log.splitlines()[0]
        self.assertTrue(first.startswith("ARCANUM_QUEUE ticket="), first)
        self.assertTrue(first.endswith("memory free=72% pressure=normal"), first)
        self.assertIn("measured", log)
        self.assertNotIn("warning:", log)
        self.assertTrue(out.splitlines()[0].startswith("PASS "), out)
        self.assertTrue(out.splitlines()[0].endswith("memory free=72% pressure=normal"), out)
        waited = io.StringIO()
        with contextlib.redirect_stdout(waited):
            self.assertEqual(run_queue.wait(self.entry()["seq"]), 0)
        self.assertIn("memory free=72% pressure=normal", waited.getvalue().splitlines()[0])

    def test_low_memory_warns_and_the_run_still_starts(self) -> None:
        code, out, err, log = self.solo(LOW_STATE)
        self.assertEqual(code, 0)
        self.assertTrue(self.ran.exists())
        for text in (err, log):
            self.assertIn("warning: memory is low: pressure level warning (35% free)", text)
            self.assertIn("Agent hibernation", text)
        self.assertIn("(low)", out.splitlines()[0])

    def test_strict_memory_refuses_a_low_run_with_its_own_exit(self) -> None:
        code, out, _, log = self.solo(LOW_STATE, strict=True)
        self.assertEqual(code, run_queue.LOW_MEMORY_EXIT)
        self.assertNotIn(code, (0, run_queue.TIMEOUT_EXIT, run_queue.WAIT_TIMEOUT_EXIT, run_queue.WAIT_UNKNOWN_EXIT,
                                start_check.FAILED_START_EXIT))
        self.assertFalse(self.ran.exists())
        self.assertIn("refused: --strict-memory", log)
        self.assertTrue(out.splitlines()[0].startswith(f"FAIL exit={run_queue.LOW_MEMORY_EXIT} "), out)
        self.assertIn("memory free=35% pressure=warning (low)", out.splitlines()[0])
        self.assertIsNone(self.entry()["startedAt"])  # not counted as a red Godot run
        self.assertEqual([item for item in run_queue.tickets() if item], [])

    def test_strict_memory_lets_a_normal_or_unreadable_run_start(self) -> None:
        for state in (NORMAL_STATE, UNREADABLE, memory_state.MemoryState(5, "normal"),
                      memory_state.MemoryState(memory_state.FALLBACK_LOW_FREE_PERCENT, None)):
            self.ran.unlink(missing_ok=True)
            self.assertEqual(self.solo(state, strict=True)[0], 0, state)
            self.assertTrue(self.ran.exists())

    def test_strict_memory_refuses_on_the_fallback_too(self) -> None:
        state = memory_state.MemoryState(memory_state.FALLBACK_LOW_FREE_PERCENT - 1, None)
        self.assertEqual(self.solo(state, strict=True)[0], run_queue.LOW_MEMORY_EXIT)
        self.assertFalse(self.ran.exists())

    def test_a_run_stopped_during_the_memory_read_is_recorded_as_never_started(self) -> None:
        def stopped() -> memory_state.MemoryState:
            signal.raise_signal(signal.SIGTERM)
            return NORMAL_STATE

        command = [sys.executable, "-c", f"open({str(self.ran)!r}, 'w').write('x')"]
        for quiet in (True, False):
            with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
                code = run_queue.run("solo", command, quiet=quiet, read_memory=stopped)
            self.assertEqual(code, 128 + signal.SIGTERM)
            self.assertFalse(self.ran.exists())
            entry = self.entry()
            self.assertEqual((entry["kind"], entry["exit"], entry["startedAt"]), ("solo", code, None))
            self.assertNotIn("lane", entry)
            self.assertEqual([item for item in run_queue.tickets() if item], [])

    def test_a_verbose_or_nested_solo_run_says_it_on_stderr(self) -> None:
        code, _, err, _ = self.solo(LOW_STATE, quiet=False)
        self.assertEqual(code, 0)
        self.assertIn("memory free=35%", err)
        self.ran.unlink()
        with patch.dict(os.environ, {run_queue.TICKET_ENV: "1", run_queue.KIND_ENV: "solo"}):
            code, _, err, _ = self.solo(LOW_STATE, strict=True)
        self.assertEqual(code, run_queue.LOW_MEMORY_EXIT)
        self.assertIn("memory free=35%", err)
        self.assertFalse(self.ran.exists())

    def test_other_kinds_read_nothing_and_refuse_the_flag(self) -> None:
        def never() -> memory_state.MemoryState:
            raise AssertionError("read")

        with contextlib.redirect_stdout(io.StringIO()) as out, contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(run_queue.run("quick", [sys.executable, "-c", "pass"], quiet=True, read_memory=never), 0)
        self.assertNotIn("memory", out.getvalue().splitlines()[0].split("log=")[0])
        with self.assertRaisesRegex(ValueError, "--strict-memory goes with --kind solo"):
            run_queue.run("window", ["true"], strict_memory=True)


if __name__ == "__main__":
    unittest.main()
