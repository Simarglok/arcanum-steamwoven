"""ARC-DEV-4303: `./arcanum smoke viewer-tests`, the unit tests of the code the game client compiles against, as a merge gate.

A change to `AreaScriptFloat` (Arcanum.World) once broke five viewer tests on main unnoticed (#4301), when those tests were outside the
root solution. ARC-DEV-4426 moved most of them into `tests/Arcanum.World.Tests` and `tests/Arcanum.Presentation.Tests` (root solution) and
left the tool code's tests in `tests/Arcanum.TerrainViewer.Tests`. This step runs the three projects' synthetic tests
(`TestCategory!=RealData`) through the launch queue and writes one line into the same journal the smoke steps
use (`smoke-stages.jsonl`, step `viewer-tests`, with the working-tree hash it started on). `./arcanum smoke verify-pr`
(smoke_verify.py) then requires a passing line on these files for any diff that touches GATED, the same way it requires the
smoke stages. The rule is docs/workflow/tasks.md#delivery-checks; the paths that trigger it come from the projects' references (ARC-DEV-4306).

    ./arcanum smoke viewer-tests
"""
from __future__ import annotations

import argparse
import os
import re
from pathlib import Path
from typing import Callable, Iterable, Sequence

from . import run_queue, sdk, smoke_history

STEP = "viewer-tests"
PROJECTS = ("tests/Arcanum.World.Tests", "tests/Arcanum.Presentation.Tests", "tests/Arcanum.TerrainViewer.Tests")
FILTER = "TestCategory!=RealData"
# ARC-DEV-4306: what a diff must touch for the gate to apply is derived, not listed: the folder of every project the three test
# projects reference, transitively (the ProjectReference items of the .csproj files), the test projects' own folders, and EXTRA, the
# client and the tool project, which the tests do not reference but which the gate has always covered.
# Shared build inputs (SDK pin, package versions, build settings) change what every project compiles to, so they trigger too; the lock
# files of the referenced projects sit in their folders.
EXTRA = ("src/Arcanum.Godot/", "tools/terrain-viewer/", "global.json", "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props")
REPO = Path(__file__).resolve().parents[2]
_REFERENCE = re.compile(r'<ProjectReference\s+[^>]*?Include\s*=\s*"([^"]+)"', re.IGNORECASE)


def project_folders(projects: Iterable[str], root: Path = REPO, unresolved: list[str] | None = None) -> tuple[str, ...]:
    """The repo-relative folders (with a trailing slash) of `projects` and of every project they reference, transitively.
    A project is a folder holding one .csproj; a reference that does not resolve to a project file inside `root` is appended to
    `unresolved` (the gate then fails closed, see gated_files)."""
    root = root.resolve()
    seen: dict[Path, None] = {}
    todo = [(root / project).resolve() for project in projects]
    while todo:
        folder = todo.pop()
        if folder in seen or not folder.is_relative_to(root):
            continue
        seen[folder] = None
        for csproj in sorted(folder.glob("*.csproj")):
            for reference in _REFERENCE.findall(csproj.read_text(encoding="utf-8-sig")):
                target = (folder / reference.replace("\\", "/")).resolve()
                if target.suffix.lower() == ".csproj" and target.is_file() and target.is_relative_to(root):
                    todo.append(target.parent)
                elif unresolved is not None:
                    unresolved.append(f"{csproj.relative_to(root).as_posix()} -> {reference}")
    return tuple(sorted(folder.relative_to(root).as_posix() + "/" for folder in seen if folder != root))


def gated_prefixes(root: Path = REPO, unresolved: list[str] | None = None) -> tuple[str, ...]:
    return tuple(sorted({*project_folders(PROJECTS, root, unresolved), *EXTRA}))


UNRESOLVED: list[str] = []
GATED = gated_prefixes(REPO, UNRESOLVED)


def gated_files(paths: Iterable[str], gated: Sequence[str] | None = None, unresolved: Sequence[str] | None = None) -> tuple[str, ...]:
    """The changed files that make a passing viewer test run mandatory. A project reference that does not resolve fails closed:
    any diff then requires the run, and the first reason names the broken reference."""
    prefixes = tuple(GATED if gated is None else gated)
    broken = tuple(UNRESOLVED if unresolved is None else unresolved)
    files = [p for p in (path.strip().replace("\\", "/") for path in paths) if p]
    hit = sorted(p for p in files if p.startswith(prefixes))
    if broken and files:
        return (f"unresolved ProjectReference {broken[0]}", *hit)
    return tuple(hit)


def dotnet() -> str:
    return os.environ.get("DOTNET") or str(sdk.folder() / "dotnet")


def own_command() -> list[str]:
    script = f'for p in "$@"; do "$0" test "$p" --filter "{FILTER}" -v q --nologo --logger "console;verbosity=minimal" || exit $?; done'
    return ["/bin/sh", "-c", script, dotnet(), *PROJECTS]


def execute(runner: Callable[..., int] = run_queue.run, say: Callable[[str], None] = lambda line: print(line, flush=True),
            tree: Callable[[], str | None] = smoke_history.work_tree, step: str = STEP, command: Sequence[str] | None = None,
            judge: Callable[[Path | None], str | None] = lambda log: None) -> int:
    """Runs the tests through the dotnet queue and records the run; the exit code is the tests', or 1 when `judge` finds a passing run's log
    incomplete. ARC-DEV-5855: root_tests.py runs its own `step` and `command` through it."""
    before = tree()  # the files the run starts on (an edit while it waits or runs is not covered)
    logs: list[Path] = []
    code = runner("dotnet", list(command or own_command()), label=step, quiet=True, log_sink=logs.append)
    wrong = judge(logs[-1] if logs else None) if code == 0 else None
    if wrong:
        say(f"  the run passed, but {wrong}")
        code = 1
    try:  # a record must never change the result
        record = smoke_history.entry_of(step, "dotnet", (), code, logs[-1] if logs else None, tree=lambda: before)
        if record is not None:
            record["custom"] = False
            smoke_history.append(record)
        else:
            say("  note: the run was not recorded (not a queue log), so verify-pr cannot see it")
    except Exception as error:  # noqa: BLE001
        say(f"  note: the run was not recorded: {error}")
    say(f"{step.upper()} {'PASS' if code == 0 else 'FAIL'} exit={code}")
    return code


def run(_: argparse.Namespace) -> int:
    return execute()
