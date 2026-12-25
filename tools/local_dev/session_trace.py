"""ARC-DEV-5901: `./arcanum session-trace` runs the Session, World and Presentation tests of two commits and names the tests whose sessions ended differently.

    ./arcanum session-trace                            HEAD with its merge base with origin/main
    ./arcanum session-trace --base REF --head REF      two commits; the same one twice checks that equal runs give equal traces

Both commits are taken from git (never from the working tree) into a temporary folder and tested one after the other in one run of the
launch queue. Every test process writes one line per session (tests/Shared/SessionTraceRecorder.cs): the test, the final revision, the
random draws and the hash of the snapshot. The result files of the tests say which tests ran, so that a session that was never opened
does not pass for an equal one. The rules: docs/workflow/session-trace.md.
"""
from __future__ import annotations

import argparse
from collections import Counter, defaultdict
from pathlib import Path
import shutil
import subprocess
import tempfile
from typing import Callable
import xml.etree.ElementTree as ElementTree

from . import package, run_queue, sdk, viewer_tests

ROOT = Path(__file__).resolve().parents[2]
PROJECTS = ("Arcanum.Session.Tests", "Arcanum.World.Tests", "Arcanum.Presentation.Tests")
RECORDER = "tests/Shared/SessionTraceRecorder.cs"
VARIABLE = "ARCANUM_SESSION_TRACE"
SIDES = ("base", "head")
SHOWN_LINES = 60
PASS, DIFFERENT, NOT_COMPARED = 0, 1, 2
# The test whose session the recorder does not hold (NotHeld there): it has no outcome to compare.
NOT_HELD = "Arcanum.World.Tests: Arcanum.World.Tests.AreaLedMapNpcBodiesTests.A_forgotten_set_holds_no_session"
OUTSIDE = "(outside a test)"  # OutsideTests there: a session opened by no test
# $0 the work folder, $1 the test filter, then dotnet of the base and of the head, then the projects. A failed test does not end the run: its
# result and its sessions are compared. A build that fails leaves no files, which the comparison reports.
SCRIPT = f"""work="$0"; filter="$1"; base="$2"; head="$3"; shift 3
for side in {' '.join(SIDES)}; do
  if [ "$side" = base ]; then dotnet="$base"; else dotnet="$head"; fi
  for project in "$@"; do
    cd "$work/$side" && {VARIABLE}="$work/trace-$side" "$dotnet" test "tests/$project" --filter "$filter" -v q --nologo --logger "console;verbosity=minimal" \\
      --logger "trx;LogFileName=$project.trx" --results-directory "$work/results-$side"
  done
done"""

Trace = dict[str, Counter]  # "project: test" -> how often each outcome (start, revision, draws, hash) occurs
Results = dict[str, Counter]  # "project: class.method" -> how often each result (Passed, Failed, NotExecuted) of its cases occurs


def configure(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--base", metavar="REF", help="the commit before the change (default: the merge base of the head and origin/main)")
    parser.add_argument("--head", metavar="REF", default="HEAD", help="the commit after it (default HEAD; uncommitted changes are never compared)")


def read(folder: Path) -> tuple[Trace, int]:
    """The outcomes of one side by test, and the number of its sessions. ValueError when a trace is missing, incomplete or empty, or a session has no outcome."""
    trace: Trace = defaultdict(Counter)
    sessions = 0
    for project in PROJECTS:
        lines: list[str] = []
        for file in sorted(folder.glob(f"{project}-*.tsv")):
            *written, end = file.read_text(encoding="utf-8").split("\n")[:-1] or [""]
            if end.split("\t") != ["end", str(len(written)), str(len(written))]:
                raise ValueError(f"the trace of {project} is incomplete: {len(written)} sessions written, last line {end!r}")
            lines += written
        if not lines:
            raise ValueError(f"no trace of {project}: its build or its test process did not finish, or no session was recorded")
        for line in lines:
            _, test, outcome = line.split("\t", 2)
            name, state = f"{project}: {test}", outcome.split("\t")[-1]
            if len(state) != 64 and (name, state) != (NOT_HELD, "collected"):
                raise ValueError(f"a session of {name} has no outcome to compare: {state}")
            trace[name][outcome] += 1
        sessions += len(lines)
    return dict(trace), sessions


def results(folder: Path) -> Results:
    """The results of one side by test method, from the result files of `dotnet test`. ValueError when a project has none or an aborted run."""
    found: Results = defaultdict(Counter)
    for project in PROJECTS:
        file = folder / f"{project}.trx"
        if not file.is_file():
            raise ValueError(f"no test results of {project}: its build or its test process did not finish")
        try:
            run = ElementTree.parse(file).getroot()
        except ElementTree.ParseError as error:
            raise ValueError(f"the test results of {project} do not read: {error}") from error
        summary = run.find("{*}ResultSummary")
        if summary is None or summary.get("outcome") not in ("Completed", "Failed"):
            raise ValueError(f"the test run of {project} did not complete: {summary.get('outcome') if summary is not None else 'no summary'}")
        methods = {test.get("id"): method for test in run.iterfind("{*}TestDefinitions/{*}UnitTest") if (method := test.find("{*}TestMethod")) is not None}
        for result in run.iterfind("{*}Results/{*}UnitTestResult"):
            method = methods[result.get("testId")]
            found[f"{project}: {method.get('className')}.{method.get('name')}"][result.get("outcome") or "none"] += 1
    return dict(found)


def method_of(test: str) -> str:
    """The test method ("project: class.method") of a test of the trace, whose name may go on with the values of its case."""
    project, name = test.split(": ", 1)
    return f"{project}: {name.split(' ', 1)[0]}"


def check_results(trace: Trace, found: Results) -> None:
    """ValueError when a side's result files lack a project or a test that has a session: they would not tell what ran."""
    for project in PROJECTS:
        if not any(method.startswith(f"{project}: ") for method in found):
            raise ValueError(f"the test results of {project} name no test")
    for test in sorted(trace):
        if not test.endswith(f": {OUTSIDE}") and method_of(test) not in found:
            raise ValueError(f"{test} has a session but no test result")


def describe(outcomes: Counter) -> str:
    """The first of the outcomes that one side has alone."""
    if not outcomes:
        return "no such session"
    start, revision, draws, state = min(outcomes).split("\t")
    more = f" and {outcomes.total() - 1} more" if outcomes.total() > 1 else ""
    return f"{start}, revision {revision}, draws {draws}, {state[:12]}{more}"


def differences(base: Trace, head: Trace, before: Results, after: Results) -> tuple[list[str], list[str]]:
    """The entries of the tests that differ, in sessions or in results, and the test methods that are new in the head. A test is new only when
    the base did not run its method: one that ran there without a session (it failed before, say) differs."""
    changed = {}
    added = sorted(after.keys() - before.keys())
    for test in sorted(base.keys() | head.keys()):
        old, new = base.get(test, Counter()), head.get(test, Counter())
        if old != new and method_of(test) not in added:
            changed[test] = f"  changed: {test}\n    base: {describe(old - new)}\n    head: {describe(new - old)}"
    for method in sorted(before):
        if before[method] != after.get(method):
            told = [", ".join(f"{count} {result}" for result, count in sorted(side.items())) or "not run" for side in (before[method], after.get(method, Counter()))]
            changed[f"{method} (result)"] = f"  result: {method}\n    base: {told[0]}\n    head: {told[1]}"
    return list(changed.values()), added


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
        try:
            ran, runs = (results(work / f"results-{side}") for side in SIDES)
            (old, before), (new, after) = (read(work / f"trace-{side}") for side in SIDES)
            check_results(old, ran)
            check_results(new, runs)
        except ValueError as error:
            say(f"session-trace NOT COMPARED: {error} (exit {code}){where}")
            return NOT_COMPARED
    finally:
        shutil.rmtree(work, ignore_errors=True)
    for side, found in zip(SIDES, (ran, runs)):
        if failed := sorted(method for method, outcomes in found.items() if outcomes["Failed"]):
            say(f"note: {len(failed)} tests failed on the {side}: {', '.join(failed[:SHOWN_LINES])}{' ...' if len(failed) > SHOWN_LINES else ''}")
    changed, added = differences(old, new, ran, runs)
    lines = [line for entry in changed for line in entry.split("\n")]
    for line in lines[:SHOWN_LINES]:
        say(line)
    if len(lines) > SHOWN_LINES:
        say(f"... {len(lines) - SHOWN_LINES} more lines; the tests: " + ", ".join(entry.split("\n")[0].split(": ", 2)[2] for entry in changed))
    if added:
        say(f"note: {len(added)} tests are new in the head: {', '.join(added[:5])}{' ...' if len(added) > 5 else ''}")
    counts = f"{before} sessions of {len(old)} tests on the base, {after} of {len(new)} on the head"
    say(f"session-trace {'FAIL: ' + str(len(changed)) + ' differences' if changed else 'PASS: no difference'}; {counts}{where}")
    return DIFFERENT if changed else PASS


def run(args: argparse.Namespace) -> int:
    try:
        return compare(args)
    except (package.PackageError, sdk.SdkError, OSError, subprocess.CalledProcessError) as error:
        raise ValueError(str(error)) from error
