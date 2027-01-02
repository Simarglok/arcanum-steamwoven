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

Beside them runs one more process with the real-data tests that need the ARC_AREA_* and ARC_CAVE_* inputs (ARC-DEV-5620), which this command
sets from the launcher's roles. The second command runs only those (through the same queue).

    ./arcanum smoke data-checks
    python3 -B -m tools.local_dev.data_checks --area
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
from datetime import datetime
import itertools
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from typing import Callable, Mapping, Sequence
import xml.etree.ElementTree as ElementTree

from . import launch, log_watchdog, package, run_queue, smoke_history, viewer_tests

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
# Seconds of the slow classes (2026-12-25, ARC-DEV-5844), only to balance the parts; a class without a row counts DEFAULT_SECONDS. A run whose parts
# are out of balance prints the new rows.
SECONDS: dict[str, float] = {
    "QuestScenarioWindowWalkRealDataTests": 50,
    "QuestScenarioNeverHeardRealDataTests": 115,
    "QuestScenarioRefusedRaisesRealDataTests": 25,
    "QuestScenarioRaisedStoryNpcsRealDataTests": 20,
    "QuestScenarioVoidByKillRealDataTests": 85,
    "DeadEndsRealDataTests": 28,
    "QuestScenarioCompanionCarryRealDataTests": 23,
    "QuestScenarioAiCastPassRealDataTests": 20,
    "QuestScenarioShroudedHillsRealDataTests": 150,
    "QuestScenarioCompanionsAfterDeathRealDataTests": 150,
    "QuestScenarioTullaMasteryRealDataTests": 160,
    "QuestScenarioRobberyGuardsRealDataTests": 45,
    "QuestScenarioStorySpiritsRealDataTests": 45,
    "QuestScenarioHeroKnockdownRealDataTests": 16,
    "QuestScenarioDominatedLightRealDataTests": 10,
    "QuestScenarioFallenCompanionRealDataTests": 15,
    "QuestScenarioMapChangeRealDataTests": 14,
    "QuestScenarioAiFollowerRealDataTests": 14,
    "QuestScenarioTurnBasedRealDataTests": 13,
    "QuestScenarioAttackCornerRealDataTests": 10,
    "QuestScenarioInventoryRealDataTests": 12,
    "QuestScenarioItemAimRealDataTests": 12,
    "QuestScenarioCastRealDataTests": 11,
    "QuestScenarioAiCastRealDataTests": 11,
    "QuestScenarioSavedRunsRealDataTests": 11,
    "QuestScenarioHeroShotRealDataTests": 9,
    "QuestScenarioNpcShotRealDataTests": 8,
    "QuestScenarioHalflingRealDataTests": 7,
    "QuestScenarioFidgetRealDataTests": 7,
    "QuestScenarioNpcFastWalkRealDataTests": 7,
    "QuestScenarioWallsBlockRealDataTests": 6,
    "QuestScenarioWallBreaksRealDataTests": 6,
    "QuestScenarioDebugTravelRealDataTests": 6,
    "QuestScenarioHerbalistRealDataTests": 5,
    "QuestScenarioAiReactRealDataTests": 5,
    "QuestScenarioDefaultThrowRealDataTests": 5,
}
DEFAULT_SECONDS = 2.0
ROW_SECONDS = 5.0  # a class from here on gets a row
UNBALANCED = 1.5  # the longest quest part over the shortest, from which the run asks for new rows
# Classes that share a result inside one test process: apart, each would make it again.
TOGETHER = (("DialogWalkRealDataTests", "DeadEndsRealDataTests"),)  # the walk of every dialog file
DETAIL_CHARACTERS = 300
TASK = re.compile(r"^ARC-[A-Z]+-(\d+)$")
# ARC-DEV-5620: the real-data tests that need the pinned inputs of the Crash Site area by name, which the runs with DAT_ROOT alone skip. The variable of each
# launcher role (launch.GAME_ROLES holds its file inside the installation); arcanum1.dat is RESOURCE1, arcanum2.dat RESOURCE2.
AREA_INPUTS: dict[str, str] = {
    "module": "ARC_AREA_MODULE", "actorResource": "ARC_AREA_RESOURCE1", "terrainResource": "ARC_AREA_RESOURCE2", "areaEffects": "ARC_AREA_EFFECTS",
    "areaPatch": "ARC_AREA_PATCH", "areaMobile": "ARC_AREA_MOBILE", "caveMobile": "ARC_CAVE_MOBILE", "prototypes": "ARC_AREA_PROTOTYPES",
    "gameRoot": "ARC_AREA_CONVERSATION_GAME_ROOT",
}
AREA_SWITCH = "ARC_AREA_ORIGINAL"
# Tests whose input no installation holds: the skip is counted and named, and does not fail the run.
NO_INPUT: dict[str, str] = {
    "AreaOriginalTests.Complete_original_owner_matches_independent_full_area_oracle_and_repeats": "ARC_AREA_ORACLE, a private numeric manifest (docs/world/area-loader.md)",
}
# Each argument after the result folder is one process lane: lines of "NUMBER PROJECT FILTER", run one after another; the lanes run side by side.
RUN = f"""dotnet="$1"; out="$2"; shift 2
for project in $(printf '%s\\n' "$@" | cut -d ' ' -f 2 | sort -u); do
  "$dotnet" build "$project" -c {CONFIGURATION} -v q --nologo || exit $?
done
lane() {{
  code=0
  while read -r n project filter; do
    "$dotnet" test "$project" -c {CONFIGURATION} --no-build --filter "$filter" -v q --nologo --results-directory "$out" \\
      --logger "trx;LogFileName=part$n.trx" --logger "console;verbosity=minimal" > "$out/part$n.log" 2>&1 < /dev/null
    ended=$?; echo "$ended" > "$out/part$n.exit"; [ "$ended" -le "$code" ] || code=$ended
  done <<LANE
$1
LANE
  return "$code"
}}
pids=""; for text in "$@"; do lane "$text" & pids="$pids $!"; done
code=0; for pid in $pids; do wait "$pid"; ended=$?; [ "$ended" -le "$code" ] || code=$ended; done; cat "$out"/part*.log; exit $code"""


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
class Job:
    """One test process: a project and the test classes it runs."""
    project: str
    classes: tuple[str, ...]
    filter: str


@dataclass(frozen=True)
class Result:
    test: str  # Class.Method, with the data row's name when there is one
    outcome: str
    message: str
    seconds: float = 0.0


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


def area_jobs(root: Path = REPO) -> list[Job]:
    """The test classes whose file reads an area input, by project: a new one joins by the variable it names."""
    found: dict[str, list[str]] = {}
    names = "|".join(re.escape(name) for name in AREA_INPUTS.values())
    for path in sorted((root / "tests").glob("Arcanum.*.Tests/**/*Tests.cs")):
        text = path.read_text(encoding="utf-8-sig")
        if "obj" not in path.parts and 'TestCategory("RealData")' in text and re.search(f'"({names})"', text):
            found.setdefault(str(Path(*path.relative_to(root).parts[:2])), []).append(path.stem)
    return [Job(project, tuple(classes), "TestCategory=RealData&(" + "|".join(f"FullyQualifiedName~.{name}." for name in classes) + ")")
            for project, classes in found.items()]


def needed(files: Sequence[str], root: Path = REPO) -> bool:
    """ARC-DEV-7088: whether a diff changes one of the checks itself. That a changed rule is covered by a check no list of files says: who
    writes the change decides that (the skill arc-checks)."""
    changed = {Path(name).stem for name in files if name.startswith("tests/") and name.endswith("Tests.cs")}
    return KNOWN.name in {Path(name).name for name in files} or bool(changed) and bool(
        changed & {*classes(root), *(name for job in area_jobs(root) for name in job.classes)})


def area_environment(root: Path) -> tuple[dict[str, str], list[str]]:
    """The variables of the area inputs inside the installed game, and the inputs it lacks."""
    values, missing = {AREA_SWITCH: "1"}, []
    for role, variable in AREA_INPUTS.items():
        path = root / launch.GAME_ROLES[role][0]
        values[variable] = str(path)
        if not path.exists():
            missing.append(f"{variable} ({launch.GAME_ROLES[role][0]})")
    return values, missing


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


def command(root: Path, out: Path, lanes: Sequence[Sequence[Job]], environ: Mapping[str, str]) -> list[str]:
    """The queue's command. The caller's own ARC_* switches are dropped: ARC_PINS_WRITE would rewrite the pins instead of checking them."""
    dropped = [item for name in sorted(environ) if name.startswith("ARC_") for item in ("-u", name)]
    inputs = [f"{name}={value}" for name, value in area_environment(root)[0].items()]
    numbers = itertools.count(1)
    texts = ["\n".join(f"{next(numbers)} {job.project} {job.filter}" for job in lane) for lane in lanes]
    return ["/usr/bin/env", *dropped, f"DAT_ROOT={root}", *inputs, "/bin/sh", "-c", RUN, STEP, viewer_tests.dotnet(), str(out), *texts]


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
        results.append(Result(f"{owner.get(entry.get('testId'), '?')}.{entry.get('testName', '?')}", entry.get("outcome", "?"), message,
                              clock(entry.get("duration", ""))))
    # A failed assertion leaves no run error, so any (an abort, a crash, a lost adapter), in whatever language, means a cut-off part.
    for info in tree.iterfind(".//t:RunInfo", space):
        if info.get("outcome") == "Error":
            return results, "the test run reports an error: " + short(info.findtext("t:Text", "", space))
    summary = tree.find("t:ResultSummary", space)
    ended = summary.get("outcome", "none") if summary is not None else "none"
    return results, None if ended in ("Completed", "Failed") else f"the result file's summary is {ended}"


def clock(text: str) -> float:
    """The seconds of a result file's duration (HH:MM:SS.fffffff); 0 when it has none."""
    found = re.match(r"^(\d+):(\d+):(\d+(?:\.\d+)?)$", text)
    return int(found[1]) * 3600 + int(found[2]) * 60 + float(found[3]) if found else 0.0


def part_seconds(path: Path) -> float | None:
    """How long the part's test process ran, by its result file; None when that cannot be read."""
    try:
        times = ElementTree.parse(path).getroot().find("{*}Times")
        # Seven digits of a second, which datetime reads from Python 3.11 on only.
        start, finish = (datetime.fromisoformat(re.sub(r"(\.\d{6})\d+", r"\1", times.get(name, ""))) for name in ("start", "finish"))
        return (finish - start).total_seconds()
    except (OSError, ElementTree.ParseError, AttributeError, ValueError, TypeError):
        return None


def balance(quests: Sequence[float | None], results: Sequence[Result]) -> list[str]:
    """The measured seconds of the quest parts, and when they are out of balance the measured rows for SECONDS. Never a finding: the load of the Mac moves them."""
    if not quests or None in quests:
        return []
    lines = ["the parts took " + ", ".join(f"{value:.0f}" for value in quests) + " s"]
    if max(quests) > UNBALANCED * min(quests):
        spent: dict[str, float] = {}
        for result in results:
            name = result.test.split(".", 1)[0]
            spent[name] = spent.get(name, 0.0) + result.seconds
        rows = sorted(((name, value) for name, value in spent.items() if value >= ROW_SECONDS), key=lambda row: (-row[1], row[0]))
        lines.append(f"UNBALANCED: the longest part took more than {UNBALANCED} times the shortest; update SECONDS in {Path(__file__).name}, measured now: "
                     + ", ".join(f"{name} {value:.0f}" for name, value in rows))
    return lines


def host_errors(paths: Sequence[Path]) -> list[str]:
    """The host errors the session caught and went on from in the tests' output (tests/Shared/HostErrorOutput.cs prints them), one note
    per place and kind with its first message and test. Never a finding: a warning of the log watchdog's rule."""
    found: dict[str, tuple[int, str, set[str]]] = {}
    for path in paths:
        try:
            tree = ElementTree.parse(path).getroot()
        except (OSError, ElementTree.ParseError):
            continue  # read_results reports it
        for entry in tree.iterfind(".//{*}UnitTestResult"):
            for line in "\n".join(text.text or "" for text in entry.iterfind(".//{*}StdOut")).splitlines():
                if (match := log_watchdog.HOST_ERROR.search(line)):
                    key = "hook={} in={} error={} at={}".format(*match.groups())
                    count, message, tests = found.get(key, (0, short(line[match.end():]), set()))
                    found[key] = (count + 1, message, tests | {entry.get("testName", "?")})
    return [f"HOST-ERROR x{count} in {len(tests)} tests ({min(tests)}): {key} message={message}" for key, (count, message, tests) in sorted(found.items())]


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
        if result.outcome == "NotExecuted" and test in NO_INPUT:
            notes.append(f"SKIPPED {result.test}: needs {NO_INPUT[test]}")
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
            known: Sequence[Known] | None = None, area_only: bool = False) -> int:
    environ = os.environ if environ is None else environ
    root = data_root(environ)
    if root is None:
        named = environ.get("DAT_ROOT")
        say("NOT RUN: " + (f"DAT_ROOT={named} holds no installed game" if named else "no installed game found; set DAT_ROOT to its folder")
            + ". Nothing was checked; this is not a pass")
        return NOT_RUN_EXIT
    known = parse_known(json.loads(KNOWN.read_text(encoding="utf-8"))) if known is None else known
    quests = [] if area_only else [Job(PROJECT, tuple(group), test_filter(group)) for group in parts(classes())]
    lanes = [*([job] for job in quests), area_jobs()]
    jobs = [job for lane in lanes for job in lane]
    wanted = [name for job in jobs for name in job.classes]
    out = Path(tempfile.mkdtemp(prefix="arcanum-data-checks-"))
    try:
        code = runner("dotnet", command(root, out, lanes, environ), label=STEP, quiet=True)
        if code not in (0, 1):  # the script ends with its worst child's exit, 0 or 1; anything else is a stop, a timeout or the queue's own refusal
            code = 128 - code if code < 0 else code  # a shell killed by signal N comes back as -N
            say(f"FAIL the run was cut off (exit {code}); nothing is judged")
            return code
        results: list[Result] = []
        findings = [f"the installed game has no {name}" for name in area_environment(root)[1]]
        took = [part_seconds(out / f"part{number}.trx") for number in range(1, len(quests) + 1)]
        measured: list[Result] = []
        caught = host_errors([out / f"part{number}.trx" for number in range(1, len(jobs) + 1)])
        for number, job in enumerate(jobs, 1):
            found, broken = read_results(out / f"part{number}.trx")
            results += found
            measured += found if number <= len(quests) else []
            ended = part_exit(out / f"part{number}.exit")
            expected = "1" if any(result.outcome == "Failed" for result in found) else "0"  # `dotnet test`: 1 only for failed tests
            if not broken and ended != expected:
                broken = f"its test process ended with exit {ended}, its results say {expected}"
            if broken:
                findings.append(f"part {number} ({job.project}, {len(job.classes)} classes) is not complete: {broken}")
                if number <= len(quests):
                    took[number - 1] = None  # a cut-off part's seconds would give wrong rows
    finally:
        shutil.rmtree(out, ignore_errors=True)
    if not results:
        say("FAIL no test ran: " + "; ".join(findings))
        return FAIL
    judged, notes = judge(results, wanted, known, is_open)
    findings += judged
    for note in (*balance(took, measured), *caught, *notes):
        say(note)
    for finding in findings:
        say(f"FINDING {finding}")
    passed = sum(result.outcome == "Passed" for result in results)
    say(f"{'FAIL' if findings else 'PASS'} {passed} of {len(results)} tests passed in {len(wanted)} classes, "
        f"{sum(note.startswith('KNOWN') for note in notes)} known, "
        f"{sum(note.startswith('SKIPPED') for note in notes)} skipped, {len(findings)} findings")
    return FAIL if findings else PASS


def run(_: argparse.Namespace) -> int:
    """The whole run, written into the journal of finished steps with the files it started on, so the list of tasks knows it (ARC-DEV-7088)."""
    before, logs = smoke_history.work_tree(), []
    code = execute(lambda *arguments, **options: run_queue.run(*arguments, **options, log_sink=logs.append))
    try:  # a record must never change the result
        record = smoke_history.entry_of(STEP, "dotnet", (), code, logs[-1] if logs else None, tree=lambda: before)
        if record is not None:
            smoke_history.append({**record, "custom": False})
    except Exception as error:  # noqa: BLE001
        print(f"{PREFIX}note: the run was not recorded: {error}", flush=True)
    return code


def main(arguments: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="data_checks", description="The checks on the installed game's data (./arcanum smoke data-checks).")
    parser.add_argument("--area", action="store_true", help="only the real-data tests that need the ARC_AREA_* and ARC_CAVE_* inputs, which the command "
                        "sets from the launcher's roles (ARC-DEV-5620)")
    return execute(area_only=parser.parse_args(arguments).area)


if __name__ == "__main__":
    raise SystemExit(main())
