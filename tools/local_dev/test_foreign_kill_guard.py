"""ARC-DEV-2280: no tool can end a process it did not start (the owner's running game, another thread's viewer).

The packaged game opened with `open` belongs to launchd, never to a queue process group. The queue, the smoke runner and
the other tools may signal only a process group that a child they started leads (`start_new_session`), and never kill by name.
"""
from __future__ import annotations

import ast
import os
from pathlib import Path
import re
import signal
import subprocess
import sys
import unittest
from unittest.mock import patch

from tools.local_dev import daily, linux_start, run_queue
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

REPO = Path(__file__).resolve().parents[2]
TOOLS = REPO / "tools"
SUFFIXES = {".py", ".sh", ".yml", ".yaml", ".cs"}
SCANNED_ROOTS = (TOOLS, REPO / "src")
# What may never appear in a tool or in the game code: killing or quitting a process by name, by a fixed pid or through an Apple
# event (a shell `kill` with a flag, a `["kill", ...]` argument list, os.system, a C# Process.Kill, an NSRunningApplication).
FORBIDDEN = re.compile(r"\b(pkill|killall|taskkill)\b|\bkill\s+-\w|\[\s*[\"']kill[\"']\s*,|osascript|tell application|psutil|NSRunningApplication"
                       r"|os\.system\(|pthread_kill|Process\.Kill|Process\.GetProcess")
SIGNAL_CALL = re.compile(r"os\.(killpg|kill)\(|\.send_signal\(|\.terminate\(\)|\.kill\(\)")
THIS = Path(__file__).resolve()
# ARC-DEV-3769: the launchd agents' zsh script (daily and main-smoke, daily.agent_script) passes a stop on to the one child it started: `$child` is only ever
# that child's `$!`. Exactly these commands, with nothing between them and their `2>/dev/null` and the end of the command,
# are taken out of a line before the scan; any other kill, or another argument of one of these, is still found.
OWN_CHILD_SHELL = {"tools/local_dev/daily.py": ('kill -TERM "$child"', "kill -TERM $child", "kill -0 $child"),
                   # Signal 0 ends nothing: the update's helper asks whether the launcher that started it still runs. (ARC-DEV-7040)
                   "src/Arcanum.Session/Launcher/LauncherUpdateScripts.cs": ('kill -0 "$parent"',),
                   "tools/local_dev/linux_start.py": ('kill -TERM "$child"',)}  # ARC-DEV-7039: the game it started itself, in its own container


def scanned(path: Path, line: str) -> str:
    for command in OWN_CHILD_SHELL.get(path.relative_to(REPO).as_posix(), ()):
        line = re.sub(re.escape(command) + r"(?= 2>/dev/null[;\\])", "", line)
    return line


def has_shebang(path: Path) -> bool:
    with path.open("rb") as handle:
        return handle.read(2) == b"#!"


def sources() -> list[Path]:
    """Every script and C# file of the tools and the game, the extensionless launchers included; tests are left out (they may
    start and stop their own children)."""
    skipped = {"node_modules", "__pycache__", ".venv", "obj", "bin", ".godot"}
    found = [path for root in SCANNED_ROOTS for path in root.rglob("*") if path.is_file()
             and (path.suffix in SUFFIXES or (not path.suffix and path.stat().st_size < 1_000_000 and has_shebang(path)))
             and not any(part in skipped for part in path.parts)]
    found += [REPO / "arcanum"]
    return [path for path in sorted(found) if path.resolve() != THIS and not path.name.startswith("test_") and "Tests" not in path.parts]


class SourceScanTests(unittest.TestCase):
    def test_no_tool_kills_by_name_or_quits_an_app(self) -> None:
        hits = [f"{path.relative_to(REPO)}:{number}: {line.strip()}" for path in sources()
                for number, line in enumerate(path.read_text(encoding="utf-8", errors="replace").splitlines(), 1)
                if FORBIDDEN.search(scanned(path, line)) and not line.lstrip().startswith("#")]
        self.assertEqual([], hits)

    def test_the_agent_shell_signals_only_the_child_it_started(self) -> None:
        script = daily.agent_script(Path("/repo"), "daily")
        self.assertEqual(["", "$!", ""], re.findall(r"\bchild=([^;]*)", script))
        path = REPO / "tools/local_dev/daily.py"
        self.assertFalse(FORBIDDEN.search(scanned(path, "kill -TERM $child 2>/dev/null; ")))
        for line in ('kill -TERM "$child" 2>/dev/null; kill -9 1', "kill -TERM $childish 2>/dev/null;",
                     "kill -TERM $child -1 2>/dev/null;", 'kill -TERM "$child" 1 2>/dev/null;',
                     "kill -0 $child $PPID 2>/dev/null;", "kill -TERM $child$x 2>/dev/null;",
                     "kill -TERM $child 2>/dev/null 1;"):
            self.assertTrue(FORBIDDEN.search(scanned(path, line)), line)

    def test_the_linux_start_signals_only_the_game_it_started(self) -> None:  # ARC-DEV-7039
        self.assertEqual(["$!"], re.findall(r"\bchild=([^;]*)", linux_start.START))
        self.assertIn("{arguments} & child=$!;", linux_start.START)

    def test_only_known_sites_send_a_signal_and_each_is_a_started_group_or_a_liveness_check(self) -> None:
        # The allowed sites (Python only): the queue's _signal_group and its _signal_started_group (ARC-DEV-3767: the group of a
        # command the queue started, also after that leader ended), the world validator's own child group, the HD pack's liveness
        # check and the Steamwoven bake lock's (os.kill with signal 0 signals nothing), the queue's lock holder, a single process it started itself, and the Codex batch runner's
        # time-out (ARC-DEV-3001), which kills the group of the `codex exec` child it started with start_new_session, and the daily's
        # step stop (ARC-DEV-2243, also main-smoke), which signals the group of the step it started with start_new_session, and a two-step
        # smoke's stop (ARC-DEV-5512), which passes the signal to the worker it started, by its Popen handle (test below),
        # and the load scenario's time-out (ARC-DEV-5905), which kills the one game process it started, by its Popen handle (test below). That game stays in
        # the queue's group, so that a stop of the queue's run still reaches it. The check of the Windows window (ARC-DEV-6656, only on GitHub's machine)
        # ends the game and the other program it started, by their Popen handles (test below).
        allowed = {
            "tools/local_dev/run_queue.py": {"os.killpg(pid, number)", "os.kill(pid, 0)", "holder.kill()"},
            "tools/terrain-viewer/Godot/tools/world_validate.py": {"os.killpg(child.pid, signal.SIGTERM)", "os.killpg(child.pid, signal.SIGKILL)"},
            "tools/hd_pack/hd_pack.py": {"os.kill(pid, 0)"},
            "tools/steamwoven_ui/kit/bake.py": {"os.kill(pid, 0)"},
            "tools/steamwoven_ui/codex/codex_batch.py": {"os.killpg(process.pid, signal.SIGKILL)"},
            "tools/local_dev/daily.py": {"os.killpg(child.pid, number)"},
            # The stop of the HD encoder (ARC-DEV-7069): the group of the child it started with start_new_session, only while that child is not reaped.
            "tools/hd_pack/small_form.py": {"os.killpg(process.pid, signal.SIGKILL)"},
            "tools/local_dev/temp_folders.py": {"os.kill(pid, 0)"},  # whether the maker of a temporary folder lives (ARC-DEV-6400)
            "tools/local_dev/smoke_pair.py": {"child.send_signal(number)"},
            "tools/load_scenario/scenario.py": {"game.kill()"},
            "tools/local_dev/windows_window.py": {"self.process.kill()", "other.kill()"},
        }
        seen: dict[str, set[str]] = {}
        for path in sources():
            if path.suffix == ".cs":
                continue
            relative = path.relative_to(REPO).as_posix()
            for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
                code = line.split("#", 1)[0]
                if SIGNAL_CALL.search(code):
                    seen.setdefault(relative, set()).add(code.strip())
        for relative, lines in seen.items():
            self.assertIn(relative, allowed, f"{relative} sends a signal: {sorted(lines)}")
            for line in lines:
                self.assertTrue(any(permitted in line for permitted in allowed[relative]), f"{relative}: {line}")

    def test_a_two_step_smoke_signals_only_the_workers_it_started(self) -> None:  # ARC-DEV-5512
        tree = ast.parse((REPO / "tools/local_dev/smoke_pair.py").read_text(encoding="utf-8"))
        calls = [node for node in ast.walk(tree) if isinstance(node, ast.Call)]
        starts = [node for node in calls if ast.unparse(node.func) == "subprocess.Popen"]
        self.assertEqual(1, len(starts))
        self.assertTrue(ast.unparse(starts[0].args[0]).startswith("[*self.worker"))
        kept = [ast.unparse(node.value) for node in ast.walk(tree) if isinstance(node, ast.Assign)
                and ast.unparse(node.targets[0]).startswith("self._children[")]
        self.assertEqual(["child"], kept)  # the table a stop goes through holds only that worker
        self.assertEqual(1, sum(ast.unparse(node.func).endswith(".send_signal") for node in calls))

    def test_the_load_scenario_kills_only_the_game_it_started(self) -> None:  # ARC-DEV-5905
        tree = ast.parse((REPO / "tools/load_scenario/scenario.py").read_text(encoding="utf-8"))
        given = [ast.unparse(node.value) for node in ast.walk(tree) if isinstance(node, ast.Assign) and ast.unparse(node.targets[0]) == "game"]
        self.assertEqual(1, len(given))
        self.assertTrue(given[0].startswith("subprocess.Popen([str(app), "), given[0])

    def test_the_windows_window_check_ends_only_what_it_started(self) -> None:  # ARC-DEV-6656
        tree = ast.parse((REPO / "tools/local_dev/windows_window.py").read_text(encoding="utf-8"))
        given = [(ast.unparse(target), ast.unparse(node.value)) for node in ast.walk(tree) if isinstance(node, (ast.Assign, ast.AnnAssign)) and node.value
                 for target in (node.targets if isinstance(node, ast.Assign) else [node.target]) if ast.unparse(target) in ("self.process", "other")]
        started = [value for _, value in given if value != "None"]
        self.assertEqual(2, len(started), given)
        self.assertTrue(started[0].startswith("subprocess.Popen([str(GAME), ") or started[1].startswith("subprocess.Popen([str(GAME), "), given)
        self.assertIn(("other", "subprocess.Popen(['notepad'])"), given)

    def test_every_command_the_queue_signals_leads_its_own_session(self) -> None:
        # The gamepad export gates signal their command's group through the queue's helper (ARC-DEV-4051).
        for name in ("run_queue.py", "gamepad_export_gates.py"):
            tree = ast.parse((REPO / "tools/local_dev" / name).read_text(encoding="utf-8"))
            popens = [node for node in ast.walk(tree) if isinstance(node, ast.Call) and ast.unparse(node.func) == "subprocess.Popen"]
            self.assertTrue(popens, name)
            for call in popens:
                options = {keyword.arg: ast.unparse(keyword.value) for keyword in call.keywords}
                self.assertEqual("True", options.get("start_new_session"), f"{name} line {call.lineno}")


class SignalGroupGuardTests(unittest.TestCase):
    def test_a_started_child_group_is_signalled(self) -> None:
        child = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(30)"], start_new_session=True)
        try:
            run_queue._signal_group(child.pid, signal.SIGTERM)
            self.assertEqual(-signal.SIGTERM, child.wait(HANG_GUARD_SECONDS))
        finally:
            if child.poll() is None:
                child.kill()
                child.wait()

    def test_a_process_that_does_not_lead_its_group_is_never_signalled(self) -> None:
        # A sibling started without a new session (like any app launched from the owner's login session) shares our group.
        sibling = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(30)"])
        try:
            self.assertNotEqual(sibling.pid, os.getpgid(sibling.pid))
            run_queue._signal_group(sibling.pid, signal.SIGKILL)
            self.assertIsNone(sibling.poll())
        finally:
            sibling.kill()
            sibling.wait()

    def test_init_and_bad_pids_are_refused(self) -> None:
        with patch.object(run_queue.os, "killpg") as killpg:
            for pid in (1, 0, -5, None, "7"):
                run_queue._signal_group(pid, signal.SIGKILL)  # type: ignore[arg-type]
            killpg.assert_not_called()

    def test_the_queues_own_group_is_refused_even_when_its_pid_leads_it(self) -> None:
        own = os.getpgrp()
        with patch.object(run_queue.os, "getpgid", return_value=own), patch.object(run_queue.os, "killpg") as killpg:
            run_queue._signal_group(own, signal.SIGKILL)
            killpg.assert_not_called()

    def test_a_started_groups_signal_refuses_init_bad_pids_and_the_queues_own_group(self) -> None:  # ARC-DEV-3767
        with patch.object(run_queue.os, "killpg") as killpg:
            for pid in (1, 0, -5, None, "7", os.getpgrp()):
                self.assertFalse(run_queue._signal_started_group(pid, signal.SIGKILL), pid)  # type: ignore[arg-type]
            killpg.assert_not_called()


if __name__ == "__main__":
    unittest.main()
