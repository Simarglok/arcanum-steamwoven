"""ARC-DEV-4303: `./arcanum smoke viewer-tests`, the unit tests of the code the game client compiles against, as a merge gate.

A change to `AreaScriptFloat` (Arcanum.World) once broke five viewer tests on main unnoticed (#4301), when those tests were outside the
root solution. ARC-DEV-4426 moved most of them into `tests/Arcanum.World.Tests` and `tests/Arcanum.Presentation.Tests` (root solution) and
left the tool code's tests in `tests/Arcanum.TerrainViewer.Tests`. This step runs the three projects' synthetic tests
(`TestCategory!=RealData`) through the launch queue and writes one line into the same journal the smoke steps
use (`smoke-stages.jsonl`, step `viewer-tests`, with the working-tree hash it started on). `./arcanum smoke verify-pr`
(smoke_verify.py) then requires a passing line on these files for any diff that touches GATED, the same way it requires the
smoke stages. The rule is docs/workflow/tasks.md#delivery-checks.

    ./arcanum smoke viewer-tests
"""
from __future__ import annotations

import argparse
import os
from pathlib import Path
from typing import Callable, Iterable, Sequence

from . import run_queue, smoke_history

STEP = "viewer-tests"
PROJECTS = ("tests/Arcanum.World.Tests", "tests/Arcanum.Presentation.Tests", "tests/Arcanum.TerrainViewer.Tests")
FILTER = "TestCategory!=RealData"
# What a diff must touch for the gate to apply: the code the viewer compiles against and the viewer with its tests.
GATED = ("src/Arcanum.World/", "src/Arcanum.Session/", "src/Arcanum.Presentation/", "src/Arcanum.Godot/", "tools/terrain-viewer/",
         *(project + "/" for project in PROJECTS))


def gated_files(paths: Iterable[str]) -> tuple[str, ...]:
    """The changed files that make a passing viewer test run mandatory."""
    return tuple(sorted(p for p in (path.strip().replace("\\", "/") for path in paths) if p.startswith(GATED)))


def dotnet() -> str:
    root = os.environ.get("DOTNET_ROOT") or str(Path.home() / ".local" / "share" / "dotnet")
    return os.environ.get("DOTNET") or str(Path(root) / "dotnet")


def command() -> list[str]:
    script = f'for p in "$@"; do "$0" test "$p" --filter "{FILTER}" -v q --nologo --logger "console;verbosity=minimal" || exit $?; done'
    return ["/bin/sh", "-c", script, dotnet(), *PROJECTS]


def execute(runner: Callable[..., int] = run_queue.run, say: Callable[[str], None] = lambda line: print(line, flush=True),
            tree: Callable[[], str | None] = smoke_history.work_tree) -> int:
    """Runs the tests through the dotnet queue and records the run; the exit code is the tests'."""
    before = tree()  # the files the run starts on (an edit while it waits or runs is not covered)
    logs: list[Path] = []
    code = runner("dotnet", command(), label=STEP, quiet=True, log_sink=logs.append)
    try:  # a record must never change the result
        record = smoke_history.entry_of(STEP, "dotnet", (), code, logs[-1] if logs else None, tree=lambda: before)
        if record is not None:
            record["custom"] = False
            smoke_history.append(record)
        else:
            say("  note: the run was not recorded (not a queue log), so verify-pr cannot see it")
    except Exception as error:  # noqa: BLE001
        say(f"  note: the run was not recorded: {error}")
    say(f"VIEWER-TESTS {'PASS' if code == 0 else 'FAIL'} exit={code}")
    return code


def run(_: argparse.Namespace) -> int:
    return execute()
