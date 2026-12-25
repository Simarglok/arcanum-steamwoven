"""ARC-DEV-5901: `./arcanum session-trace` runs the Session, World and Presentation tests of two commits and names the tests whose sessions ended differently.

    ./arcanum session-trace                            HEAD with its merge base with origin/main
    ./arcanum session-trace --base REF --head REF      two commits; the same one twice checks that equal runs give equal traces

Both commits are taken from git (never from the working tree) into a temporary folder and tested one after the other in one run of the
launch queue. Every test process writes one line per session (tests/Shared/SessionTraceRecorder.cs): the test, the final revision, the
random draws and the hash of the snapshot. The rules: docs/workflow/session-trace.md.
"""
from __future__ import annotations

import argparse
from collections import Counter, defaultdict
from pathlib import Path
import shutil
import subprocess
import tempfile
from typing import Callable

from . import package, run_queue, sdk, viewer_tests

ROOT = Path(__file__).resolve().parents[2]
PROJECTS = ("Arcanum.Session.Tests", "Arcanum.World.Tests", "Arcanum.Presentation.Tests")
RECORDER = "tests/Shared/SessionTraceRecorder.cs"
VARIABLE = "ARCANUM_SESSION_TRACE"
SIDES = ("base", "head")
SHOWN_LINES = 60
PASS, DIFFERENT, NOT_COMPARED = 0, 1, 2
# $0 the work folder, $1 the test filter, then dotnet of the base and of the head, then the projects. A failed test does not end the run: its
# sessions are in the trace. A build that fails leaves no trace, which the comparison reports.
SCRIPT = f"""work="$0"; filter="$1"; base="$2"; head="$3"; shift 3
for side in {' '.join(SIDES)}; do
  if [ "$side" = base ]; then dotnet="$base"; else dotnet="$head"; fi
  for project in "$@"; do
    cd "$work/$side" && {VARIABLE}="$work/trace-$side" "$dotnet" test "tests/$project" --filter "$filter" -v q --nologo --logger "console;verbosity=minimal" \\
      || echo "$project" >> "$work/failed-$side"
  done
done"""

Trace = dict[str, Counter]  # "project: test" -> how often each outcome (start, revision, draws, hash) occurs


def configure(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--base", metavar="REF", help="the commit before the change (default: the merge base of the head and origin/main)")
    parser.add_argument("--head", metavar="REF", default="HEAD", help="the commit after it (default HEAD; uncommitted changes are never compared)")


def read(folder: Path) -> tuple[Trace, int]:
    """The outcomes of one side by test, and the number of its sessions. ValueError when a project's trace is missing or incomplete."""
    trace: Trace = defaultdict(Counter)
    sessions = 0
    for project in PROJECTS:
        files = sorted(folder.glob(f"{project}-*.tsv"))
        if not files:
            raise ValueError(f"no trace of {project}: its build or its test process did not finish")
        for file in files:
            *lines, end = file.read_text(encoding="utf-8").split("\n")[:-1] or [""]
            if end.split("\t") != ["end", str(len(lines)), str(len(lines))]:
                raise ValueError(f"the trace of {project} is incomplete: {len(lines)} sessions written, last line {end!r}")
            for line in lines:
                _, test, outcome = line.split("\t", 2)
                trace[f"{project}: {test}"][outcome] += 1
            sessions += len(lines)
    if not sessions:
        raise ValueError("the traces hold no session")
    return dict(trace), sessions


def describe(outcomes: Counter) -> str:
    """The first of the outcomes that one side has alone."""
    if not outcomes:
        return "no such session"
    start, revision, draws, state = min(outcomes).split("\t")
    more = f" and {outcomes.total() - 1} more" if outcomes.total() > 1 else ""
    return f"{start}, revision {revision}, draws {draws}, {state[:12] if len(state) == 64 else state}{more}"


def differences(base: Trace, head: Trace) -> tuple[list[str], list[str]]:
    """The lines about tests that differ (one the head lost is one), and the tests only the head has."""
    changed = []
    for test in sorted(base):
        if test not in head:
            changed.append(f"  gone: {test} ({base[test].total()} sessions)")
        elif base[test] != head[test]:
            changed.append(f"  changed: {test}\n    base: {describe(base[test] - head[test])}\n    head: {describe(head[test] - base[test])}")
    return changed, sorted(head.keys() - base.keys())


def compare(args: argparse.Namespace, root: Path = ROOT, runner: Callable[..., int] = run_queue.run,
            say: Callable[[str], None] = lambda line: print(line, flush=True)) -> int:
    head, _ = package.resolve(root, args.head)
    base, _ = package.resolve(root, args.base or package.git(root, "merge-base", "origin/main", head))
    if base == head and not args.base:
        raise ValueError("the branch has no commit of its own; name two commits with --base and --head")
    if args.head == "HEAD" and package.git(root, "status", "--porcelain", "--untracked-files=no"):
        say("note: this checkout has uncommitted changes; they are not compared")
    for commit in (base, head):
        if not package.git(root, "ls-tree", "--name-only", commit, "--", RECORDER):
            raise ValueError(f"{commit[:10]} is older than the session trace: it has no {RECORDER}")
    dotnets = [str(sdk.folder(version=sdk.parse_version(package.git(root, "show", f"{commit}:global.json"), f"global.json of {commit[:10]}")) / "dotnet")
               for commit in (base, head)]
    say(f"session-trace base {base[:10]} head {head[:10]}")
    work = Path(tempfile.mkdtemp(prefix="arcanum-session-trace-")).resolve()
    logs: list[Path] = []
    try:
        for side, commit in zip(SIDES, (base, head)):
            package.extract(root, commit, work / side)
            # Some tests ask git which files are tracked: an index of its own, so that they do not fail for want of a repository.
            package.git(work / side, "init", "-q")
            package.git(work / side, "add", "-A", "-f")
        code = runner("dotnet", ["/bin/sh", "-c", SCRIPT, str(work), viewer_tests.FILTER, *dotnets, *PROJECTS],
                      label="session-trace", quiet=True, log_sink=logs.append)
        where = f"; the log of the tests: {logs[-1]}" if logs else ""
        for side in SIDES:
            failed = work / f"failed-{side}"
            if failed.is_file():
                say(f"note: tests failed or did not build on the {side}: {', '.join(failed.read_text(encoding='utf-8').split())}")
        try:
            (old, before), (new, after) = (read(work / f"trace-{side}") for side in SIDES)
        except ValueError as error:
            say(f"session-trace NOT COMPARED: {error} (exit {code}){where}")
            return NOT_COMPARED
    finally:
        shutil.rmtree(work, ignore_errors=True)
    changed, added = differences(old, new)
    lines = [line for entry in changed for line in entry.split("\n")]
    for line in lines[:SHOWN_LINES]:
        say(line)
    if len(lines) > SHOWN_LINES:
        say(f"... {len(lines) - SHOWN_LINES} more lines; the tests: " + ", ".join(entry.split("\n")[0].split(": ", 2)[2] for entry in changed))
    if added:
        say(f"note: {len(added)} tests with sessions are only in the head: {', '.join(added[:5])}{' ...' if len(added) > 5 else ''}")
    counts = f"{before} sessions of {len(old)} tests on the base, {after} of {len(new)} on the head"
    say(f"session-trace {'FAIL: ' + str(len(changed)) + ' tests differ' if changed else 'PASS: no test differs'}; {counts}{where}")
    return DIFFERENT if changed else PASS


def run(args: argparse.Namespace) -> int:
    try:
        return compare(args)
    except (package.PackageError, sdk.SdkError, OSError, subprocess.CalledProcessError) as error:
        raise ValueError(str(error)) from error
