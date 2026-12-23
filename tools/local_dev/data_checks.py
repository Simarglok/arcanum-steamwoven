"""ARC-DEV-5365: `./arcanum smoke data-checks`, the opt-in checks of quests and dialogs on the installed data as one regular run.

The three generated checks (quest states, the walk of every dialog response, dead ends; docs/workflow/completability-checks.md) and the
headless quest scenarios (`QuestScenario*RealDataTests`, docs/workflow/quest-scenarios.md) skip themselves without `DAT_ROOT`, so no root
check ran them and eight scenarios turned red on main unseen (#5416). `./arcanum daily` runs this command (the run time is too long for a
merge gate: docs/workflow/completability-checks.md#the-regular-run-arc-dev-5365).

One place in the dotnet queue: the test project is built once, then PARTS test processes run side by side, each with its own classes.
The verdict is read from the tests' result files, never from the exit code alone. It is a FAIL when a test fails, when a selected class or
part left no result, or when a test was skipped. A failure listed in data_checks_known.json (test, symptom, task) is reported as KNOWN
and does not fail the run, but only while GitHub says the issue of its task is open and the message shows the symptom. Without an installed game the
command prints NOT RUN and exits NOT_RUN_EXIT: never a pass.

    ./arcanum smoke data-checks
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from typing import Callable, Mapping, Sequence
import xml.etree.ElementTree as ElementTree

from . import package, run_queue, viewer_tests

STEP = "data-checks"
PREFIX = "DATA-CHECKS "
PROJECT = "tests/Arcanum.Presentation.Tests"
CONFIGURATION = "DataChecks"  # optimized code with the Debug.Assert checks of a Debug build (Directory.Build.props)
NAMESPACE = "Arcanum.Presentation.Tests."
GENERATED = ("QuestStateReachRealDataTests", "DialogWalkRealDataTests", "DeadEndsRealDataTests")
SCENARIOS = "QuestScenario*RealDataTests.cs"
REPO = Path(__file__).resolve().parents[2]
KNOWN = Path(__file__).with_name("data_checks_known.json")
PASS, FAIL, NOT_RUN_EXIT = 0, 1, 3
PARTS = 3  # test processes side by side; each held up to 2.2 GB on 2026-12-24
# Seconds of the slow classes (2026-12-24, ARC-DEV-5510), only to balance the parts; a class without a row counts DEFAULT_SECONDS.
SECONDS: dict[str, float] = {
    "QuestScenarioNpcThrowRealDataTests": 110,
    "QuestScenarioWindowWalkRealDataTests": 48,
    "QuestScenarioShroudedHillsRealDataTests": 22,
    "QuestScenarioMapChangeRealDataTests": 15,
    "QuestScenarioAiCastPassRealDataTests": 15,
    "QuestScenarioCompanionCarryRealDataTests": 15,
    "QuestScenarioInventoryRealDataTests": 12,
    "QuestScenarioItemAimRealDataTests": 11,
    "QuestScenarioHalflingRealDataTests": 10,
    "QuestScenarioCastRealDataTests": 8,
    "QuestScenarioHeroShotRealDataTests": 8,
    "QuestScenarioNpcShotRealDataTests": 7,
    "QuestScenarioHerbalistRealDataTests": 7,
    "QuestScenarioFidgetRealDataTests": 7,
    "QuestScenarioSavedRunsRealDataTests": 7,
    "QuestScenarioHeroKnockdownRealDataTests": 7,
    "QuestScenarioWallsBlockRealDataTests": 5,
    "QuestScenarioAiReactRealDataTests": 5,
    "QuestScenarioTalkRealDataTests": 5,
    "QuestScenarioNpcDoorRealDataTests": 5,
    "DialogWalkRealDataTests": 18,
    "DeadEndsRealDataTests": 2,
}
DEFAULT_SECONDS = 2.0
# Classes that share a result inside one test process: apart, each would make it again.
TOGETHER = (("DialogWalkRealDataTests", "DeadEndsRealDataTests"),)  # the walk of every dialog file
DETAIL_CHARACTERS = 300
TASK = re.compile(r"^ARC-[A-Z]+-(\d+)$")
RUN = ('dotnet="$1"; out="$2"; shift 2; '
       f'"$dotnet" build {PROJECT} -c {CONFIGURATION} -v q --nologo || exit $?; '
       'n=0; pids=""; for filter in "$@"; do n=$((n+1)); '
       f'( "$dotnet" test {PROJECT} -c {CONFIGURATION} --no-build --filter "$filter" -v q --nologo --results-directory "$out" '
       '--logger "trx;LogFileName=part$n.trx" --logger "console;verbosity=minimal" > "$out/part$n.log" 2>&1; '
       'code=$?; echo "$code" > "$out/part$n.exit"; exit "$code" ) & pids="$pids $!"; done; '
       'code=0; for pid in $pids; do wait "$pid"; ended=$?; [ "$ended" -le "$code" ] || code=$ended; done; cat "$out"/part*.log; exit $code')


@dataclass(frozen=True)
class Known:
    """A failure seen on clean main: the test (`Class.Method`), a regular expression its message shows, the task that repairs it, the day."""
    test: str
    symptom: re.Pattern[str]
    task: str
    since: str

    @property
    def issue(self) -> int:
        return int(self.task.rsplit("-", 1)[1])


@dataclass(frozen=True)
class Result:
    test: str  # Class.Method, with the data row's name when there is one
    outcome: str
    message: str


def parse_known(raw: object) -> tuple[Known, ...]:
    if not isinstance(raw, list):
        raise ValueError("the known failures file holds a list of entries")
    entries = []
    for item in raw:
        if not isinstance(item, dict) or set(item) != {"test", "symptom", "task", "since"} \
                or not all(isinstance(value, str) and value.strip() for value in item.values()):
            raise ValueError(f"a known failure has exactly the text fields test, symptom, task, since: {item!r}")
        if not TASK.match(item["task"]) or not re.match(r"^\d{4}-\d{2}-\d{2}$", item["since"]) or not re.match(r"^\w+\.\w+$", item["test"]):
            raise ValueError(f"a known failure names its test (Class.Method), its task (ARC-TYPE-NNN) and its day: {item!r}")
        try:
            symptom = re.compile(item["symptom"])
        except re.error as error:
            raise ValueError(f"a known failure's symptom is not a regular expression: {item['symptom']!r} ({error})") from error
        entries.append(Known(item["test"], symptom, item["task"], item["since"]))
    return tuple(entries)


def classes(root: Path = REPO) -> tuple[str, ...]:
    """The test classes of the run: the generated checks and every quest scenario file, so a new scenario joins by its name."""
    return (*GENERATED, *sorted(path.stem for path in (root / PROJECT).glob(SCENARIOS)))


def seconds(names: Sequence[str]) -> float:
    return sum(SECONDS.get(name, DEFAULT_SECONDS) for name in names)


def parts(names: Sequence[str], count: int = PARTS) -> list[list[str]]:
    """The classes over `count` processes, the slowest first, each to the part with the least work so far; the classes of a TOGETHER row go as one."""
    joined = [[name for name in row if name in names] for row in TOGETHER]
    alone = [[name] for name in names if not any(name in row for row in joined)]
    groups: list[list[str]] = [[] for _ in range(count)]
    for unit in sorted((unit for unit in (*joined, *alone) if unit), key=lambda unit: (-seconds(unit), unit)):
        min(groups, key=seconds).extend(unit)
    return [group for group in groups if group]


def test_filter(names: Sequence[str]) -> str:
    return "|".join(f"FullyQualifiedName~{NAMESPACE}{name}." for name in names)


def data_root(environ: Mapping[str, str]) -> Path | None:
    """The installed game: DAT_ROOT when it is set (a wrong one is not replaced by another folder), else the folder the package smoke finds."""
    named = environ.get("DAT_ROOT")
    if named:
        return Path(named) if (Path(named) / "modules" / "Arcanum.dat").is_file() else None
    return package.game_folder()


def command(root: Path, out: Path, groups: Sequence[Sequence[str]], environ: Mapping[str, str]) -> list[str]:
    """The queue's command. The caller's own ARC_* switches are dropped: ARC_PINS_WRITE would rewrite the pins instead of checking them."""
    dropped = [item for name in sorted(environ) if name.startswith("ARC_") for item in ("-u", name)]
    return ["/usr/bin/env", *dropped, f"DAT_ROOT={root}", "/bin/sh", "-c", RUN, STEP, viewer_tests.dotnet(), str(out), *map(test_filter, groups)]


def read_results(path: Path) -> tuple[list[Result], str | None]:
    """The results of one part's .trx file, and why the part is not complete (no file, an aborted run) or None."""
    try:
        tree = ElementTree.parse(path).getroot()
    except (OSError, ElementTree.ParseError):
        return [], "no result file (the build or the test process failed)"
    space = {"t": tree.tag[1:].split("}")[0]} if tree.tag.startswith("{") else {"t": ""}
    owner = {}
    for test in tree.iterfind(".//t:UnitTest", space):
        method = test.find("t:TestMethod", space)
        if method is not None:
            owner[test.get("id")] = method.get("className", "").split(",")[0].rsplit(".", 1)[-1]
    results = []
    for entry in tree.iterfind(".//t:UnitTestResult", space):
        message = entry.findtext(".//t:ErrorInfo/t:Message", "", space)
        results.append(Result(f"{owner.get(entry.get('testId'), '?')}.{entry.get('testName', '?')}", entry.get("outcome", "?"), message))
    # A failed assertion leaves no run error, so any (an abort, a crash, a lost adapter), in whatever language, means a cut-off part.
    for info in tree.iterfind(".//t:RunInfo", space):
        if info.get("outcome") == "Error":
            return results, "the test run reports an error: " + short(info.findtext("t:Text", "", space))
    summary = tree.find("t:ResultSummary", space)
    ended = summary.get("outcome", "none") if summary is not None else "none"
    return results, None if ended in ("Completed", "Failed") else f"the result file's summary is {ended}"


def part_exit(path: Path) -> str:
    """The exit the part's shell wrote, "none" when it was cut off before it could."""
    try:
        return path.read_text(encoding="utf-8").strip() or "none"
    except OSError:
        return "none"


def short(text: str) -> str:
    return " ".join(text.split())[:DETAIL_CHARACTERS]


def issue_open(number: int) -> bool | None:
    """Whether the GitHub issue is open; None when that cannot be read."""
    try:
        text = subprocess.run(["gh", "issue", "view", str(number), "--json", "state", "--jq", ".state"], cwd=REPO, capture_output=True,
                              text=True, check=True, timeout=60).stdout.strip()
    except (OSError, subprocess.SubprocessError):
        return None
    return {"OPEN": True, "CLOSED": False}.get(text)


def judge(results: Sequence[Result], wanted: Sequence[str], known: Sequence[Known],
          is_open: Callable[[int], bool | None] = issue_open) -> tuple[list[str], list[str]]:
    """The findings that fail the run, and the notes that do not (known failures, entries to drop)."""
    findings, notes, states = [], [], {}
    entries = {entry.test: entry for entry in known}
    failing = set()
    for result in results:
        test = re.split(r"[ (]", result.test, maxsplit=1)[0]
        if result.outcome == "Passed":
            continue
        if result.outcome != "Failed":
            findings.append(f"{result.test}: not checked ({result.outcome}): {short(result.message)}")
            continue
        entry = entries.get(test)
        failing.add(test)
        if entry is None:
            findings.append(f"{result.test}: {short(result.message)}")
        elif not entry.symptom.search(result.message):
            findings.append(f"{result.test}: another failure than the known one of {entry.task}: {short(result.message)}")
        else:
            if entry.issue not in states:
                states[entry.issue] = is_open(entry.issue)
            if states[entry.issue] is False:
                findings.append(f"{result.test}: #{entry.issue} is closed but the test still fails: {short(result.message)}")
            elif states[entry.issue] is None:
                findings.append(f"{result.test}: the state of #{entry.issue} could not be read, so the failure is not taken as known: "
                                + short(result.message))
            else:
                notes.append(f"KNOWN {result.test}: {entry.task} (since {entry.since})")
    seen = {result.test.split(".", 1)[0] for result in results}
    findings += [f"{name}: no result, the class did not run" for name in wanted if name not in seen]
    ran = {re.split(r"[ (]", result.test, maxsplit=1)[0] for result in results}
    notes += [f"STALE {entry.test} passes: drop its entry ({entry.task}) from {KNOWN.name}" for entry in known
              if entry.test in ran and entry.test not in failing]
    return findings, notes


def execute(runner: Callable[..., int] = run_queue.run, say: Callable[[str], None] = lambda line: print(PREFIX + line, flush=True),
            environ: Mapping[str, str] | None = None, is_open: Callable[[int], bool | None] = issue_open,
            known: Sequence[Known] | None = None) -> int:
    environ = os.environ if environ is None else environ
    root = data_root(environ)
    if root is None:
        named = environ.get("DAT_ROOT")
        say("NOT RUN: " + (f"DAT_ROOT={named} holds no installed game" if named else "no installed game found; set DAT_ROOT to its folder")
            + ". Nothing was checked; this is not a pass")
        return NOT_RUN_EXIT
    known = parse_known(json.loads(KNOWN.read_text(encoding="utf-8"))) if known is None else known
    wanted = classes()
    groups = parts(wanted)
    out = Path(tempfile.mkdtemp(prefix="arcanum-data-checks-"))
    try:
        code = runner("dotnet", command(root, out, groups, environ), label=STEP, quiet=True)
        if code not in (0, 1):  # the script ends with its worst child's exit, 0 or 1; anything else is a stop, a timeout or the queue's own refusal
            code = 128 - code if code < 0 else code  # a shell killed by signal N comes back as -N
            say(f"FAIL the run was cut off (exit {code}); nothing is judged")
            return code
        results, findings = [], []
        for number, group in enumerate(groups, 1):
            found, broken = read_results(out / f"part{number}.trx")
            results += found
            ended = part_exit(out / f"part{number}.exit")
            expected = "1" if any(result.outcome == "Failed" for result in found) else "0"  # `dotnet test`: 1 only for failed tests
            if not broken and ended != expected:
                broken = f"its test process ended with exit {ended}, its results say {expected}"
            if broken:
                findings.append(f"part {number} ({len(group)} classes) is not complete: {broken}")
    finally:
        shutil.rmtree(out, ignore_errors=True)
    if not results:
        say("FAIL no test ran: " + "; ".join(findings))
        return FAIL
    judged, notes = judge(results, wanted, known, is_open)
    findings += judged
    for note in notes:
        say(note)
    for finding in findings:
        say(f"FINDING {finding}")
    passed = sum(result.outcome == "Passed" for result in results)
    say(f"{'FAIL' if findings else 'PASS'} {passed} of {len(results)} tests passed in {len(wanted)} classes, "
        f"{sum(note.startswith('KNOWN') for note in notes)} known, {len(findings)} findings")
    return FAIL if findings else PASS


def run(_: argparse.Namespace) -> int:
    return execute()
