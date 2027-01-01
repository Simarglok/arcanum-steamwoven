"""ARC-DEV-5855: the run of `.github/workflows/tests.yml` for one commit, as a check that counts for a merge.

    ./arcanum smoke github-tests      wait for the run of HEAD (one blocking command) and print its result

`./arcanum smoke verify-pr` (smoke_verify.py) reads the same run through `Github`. A run counts for a check when it ran for exactly this commit
(the hash is compared, never the branch or the newest run), its workflow file is main's (or the PR says why it differs), the check's job
ended with success, and the job's log holds a result line with passed and without failed tests for every test project of the job, or (ARC-DEV-5856)
the `ok` line of every module tooling_places.py puts there and the last line of its self-tests. The projects are read from
the folders under `tests/`, not from the solution, so one taken out of the solution, or a filter that matches no test, is refused
although the job is green. The rule is docs/workflow/toolchain.md#tests-on-github-arc-dev-5855.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass, field
from datetime import datetime
import json
from pathlib import Path
import re
import time
from typing import Any, Callable, Iterable, Iterator, Mapping, Sequence

from . import github_compare, merge_turn, tooling_places

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW, DAILY = ".github/workflows/tests.yml", ".github/workflows/daily.yml"
ROOT_TESTS, VIEWER_TESTS, DOCS, SELF_TEST = "root-tests", "viewer-tests", "docs", "headless-self-test"
JOBS = {ROOT_TESTS: "dotnet", VIEWER_TESTS: "dotnet-viewer", DOCS: "tooling", **{place: place for place in tooling_places.GITHUB}, SELF_TEST: "dotnet-viewer"}  # check -> job of the workflow
WINDOW = "windows-window"  # ARC-DEV-6656: the check and its job
LINUX = "linux-start"  # ARC-DEV-7039: the same for the Linux package
DAILY_JOBS = {tooling_places.DAILY_MACOS: "tooling-macos", WINDOW: WINDOW, LINUX: LINUX}  # only in DAILY; its .NET jobs have the names of JOBS
STEPS = frozenset(("Restore", "Build", "Test", "Documentation check", "Probe self-test", "Oracle self-test", "Tooling tests",
                   "Restore the viewer", "Build the viewer", "Import", "Self-test", "Export the game", "Check the window", "Build the package", "Start the package"))  # the steps whose failure says something about the commit
# The lines a self-test ends with when it passed (ARC-DEV-5856); a green job without them did not run it.
PROBE, ORACLE, VIEWER_END = "self-test: PASS", "oracle self-test: PASS", "ARC-WORLD-001 self-test PASS combined scene/control/lifecycle"
ENDS = {DOCS: ("docs_check: 0 problem(s)",), tooling_places.TOOLING: (PROBE, ORACLE), SELF_TEST: (VIEWER_END,), WINDOW: ("windows_window: PASS",), LINUX: ("linux_start: PASS",)}
PUSHED = "is it pushed, on a branch whose name begins with ARC- or arc-?"
OK, RED, NONE = "ok", "red", "none"  # none: GitHub has no answer (no run, running, cancelled, unreachable), so a run on the Mac may stand in
PR_LINE = re.compile(r"^Workflow-Change: *\S", re.MULTILINE)  # the line of a PR body that says why its workflow file differs from main's
FAILURE = re.compile(r"^\s*Failed \S|\berror [A-Z]+\d+|Test host process crashed|inactivity time|^\S+\.md:\d+: |^[\w.]+\.Tests\.[\w.]+$|^\s+at Arcanum\.\w+\.Tests\."
                     r"|^FAIL tools\.|^(?:FAIL|ERROR): test_|self-test FAIL|^ERROR: |Unhandled exception")
CUT_OFF_SECONDS = 19 * 60.0  # the jobs' timeout-minutes is 20, and GitHub calls a job that passed it cancelled; an ordinary run ends within 5 minutes
POLL_SECONDS, NO_RUN_SECONDS, LIMIT_SECONDS = 20.0, 180.0, 45 * 60.0
DAILY_HOURS = 30.0  # a day, and the hours GitHub may start a scheduled run late
Call = Callable[..., str]


@dataclass(frozen=True)
class Answer:
    state: str
    detail: str


@dataclass(frozen=True)
class Run:
    number: int
    sha: str
    status: str
    attempt: int
    jobs: Mapping[str, Mapping[str, Any]] = field(default_factory=dict)


def projects(check: str, root: Path = ROOT) -> tuple[str, ...]:
    """The test projects whose results the check's job must hold, from the folders under tests/."""
    names = sorted(path.stem for path in (root / "tests").glob("*/*.csproj") if path.stem.endswith(".Tests"))
    if check not in (ROOT_TESTS, VIEWER_TESTS):
        return ()
    return tuple(name for name in names if (name == github_compare.VIEWER) == (check == VIEWER_TESTS))


def missing_results(found: github_compare.Counts, wanted: Sequence[str]) -> list[str]:
    """What is wrong with the results of the wanted projects: no result line, no passed test, a failed one."""
    wrong = []
    for name in wanted:
        failed, passed, _ = found.get(name, [0, 0, 0])
        if failed or not passed:
            wrong.append(f"{name}: " + (f"{failed} failed" if failed else "no test ran"))
    return wrong


def wanted_results(check: str, root: Path = ROOT) -> tuple[str, ...]:
    """What the log of the check's job must show as passed: test projects, modules of run_tests.py, or the last lines of the self-tests."""
    if check == tooling_places.DAILY_MACOS:
        return tuple(tooling_places.ALSO_DAILY)
    return projects(check, root) + tooling_places.PLACES.get(check, ()) + ENDS.get(check, ())


def wanted_at(sha: str, check: str, call: Call = github_compare.call) -> tuple[str, ...]:
    """ARC-DEV-6266: `wanted_results` of another commit than this checkout's, whose run knew only its own modules and test projects."""
    if check == tooling_places.DAILY_MACOS:
        places: dict[str, Any] = {"__name__": "tooling_places_of_the_run"}
        exec(call("git", "show", f"{sha}:tools/local_dev/tooling_places.py"), places)  # a file of main's own history
        wanted = tuple(places["ALSO_DAILY"])
    elif check in (ROOT_TESTS, VIEWER_TESTS):
        files = map(Path, call("git", "ls-tree", "-r", "--name-only", sha, "tests/").splitlines())
        names = sorted(path.stem for path in files if len(path.parts) == 3 and path.suffix == ".csproj" and path.stem.endswith(".Tests"))
        wanted = tuple(name for name in names if (name == github_compare.VIEWER) == (check == VIEWER_TESTS))
    else:
        return wanted_results(check)
    if not wanted:
        raise ValueError(f"commit {sha[:9]} names nothing for {check}")
    return wanted


def missing_modules(text: str, wanted: Sequence[str]) -> list[str]:
    """The modules and self-test ends a log does not show as passed (run_tests.py prints one `ok` or `FAIL` line per module or part)."""
    lines = re.findall(r"^(ok  |FAIL) (tools\.[\w.-]+)", text, re.MULTILINE)
    passed, failed = ({name for state, name in lines if state == one} for one in ("ok  ", "FAIL"))
    return [f"{name}: {'failed' if name in failed else 'did not run'}" if name.startswith("tools.") else f"no line `{name}`" for name in wanted
            if name in failed or name not in passed and (name.startswith("tools.") or not re.search(rf"^{re.escape(name)}", text, re.MULTILINE))]


def job_of(check: str) -> str:
    return JOBS.get(check) or DAILY_JOBS[check]


def log_text(run: Run, check: str, call: Call = github_compare.call) -> str:
    text = call("gh", "api", "--allow-escape-sequences", f"repos/{{owner}}/{{repo}}/actions/jobs/{run.jobs[job_of(check)]['id']}/logs")
    return "\n".join(line.partition(" ")[2] for line in text.splitlines())  # each line starts with its time


def attempts(sha: str, call: Call = github_compare.call, workflow: str = WORKFLOW) -> Iterator[Run]:
    """Every attempt of every run of the workflow for exactly this commit, the newest first, each read when it is asked for. ValueError: gh failed."""
    try:
        listed = json.loads(call("gh", "api", f"repos/{{owner}}/{{repo}}/actions/workflows/{Path(workflow).name}/runs?head_sha={sha}&per_page=50"))
        runs = [run for run in listed["workflow_runs"] if run["head_sha"] == sha and run["path"].partition("@")[0] == workflow]
        for run in sorted(runs, key=lambda one: (one["run_started_at"], one["id"]), reverse=True):
            for number in range(run["run_attempt"], 0, -1):
                path = f"repos/{{owner}}/{{repo}}/actions/runs/{run['id']}/attempts/{number}/jobs?per_page=100"
                jobs = {job["name"]: job for job in json.loads(call("gh", "api", path))["jobs"] if job["head_sha"] == sha}
                yield Run(run["id"], sha, run["status"] if number == run["run_attempt"] else "completed", number, jobs)
    except (KeyError, TypeError) as error:
        raise ValueError(f"GitHub's answer has another form than expected: {error!r}") from None


def read(sha: str, call: Call = github_compare.call) -> Run | None:
    """The last attempt of the newest run of this commit; None when there is none."""
    return next(attempts(sha, call), None)


def judge(run: Run | None, check: str, wanted: Sequence[str], call: Call = github_compare.call) -> Answer:
    """What the run says about one check."""
    if run is None:
        return Answer(NONE, f"GitHub has no run of this commit ({PUSHED})")
    name = f"GitHub run {run.number}, " + (f"attempt {run.attempt}, " if run.attempt > 1 else "") + f"job {job_of(check)}"
    job = run.jobs.get(job_of(check))
    if job is None:
        return Answer(NONE, f"{name}: " + ("the run has no such job" if run.status == "completed" else "not started"))
    if job["status"] != "completed":
        return Answer(NONE, f"{name}: {job['status']} (./arcanum smoke github-tests waits for it)")
    if job["conclusion"] != "success":
        ours = [step["name"] for step in job.get("steps") or () if step["conclusion"] == "failure" and step["name"] in STEPS]
        if job["conclusion"] in ("failure", "timed_out") and ours:
            return Answer(RED, f"{name}: failed at {ours[0]}")
        if job["conclusion"] == "cancelled" and job.get("started_at") and github_compare.seconds(job["started_at"], job["completed_at"]) >= CUT_OFF_SECONDS:
            return Answer(RED, f"{name}: cut off at its time limit")
        return Answer(NONE, f"{name}: {job['conclusion']}, no result about this commit")
    if not wanted:
        return Answer(OK, name)
    text = log_text(run, check, call)
    found = github_compare.counts(text)
    dotnet = check in (ROOT_TESTS, VIEWER_TESTS)
    wrong = missing_results(found, wanted) if dotnet else missing_modules(text, wanted)
    if wrong:
        return Answer(RED, f"{name} is green, but {'; '.join(wrong)}")
    if not dotnet:
        return Answer(OK, f"{name}: {len(wanted)} result" + "s" * (len(wanted) > 1))
    return Answer(OK, f"{name}: {sum(found[project][1] for project in wanted)} tests passed in {len(wanted)} project" + "s" * (len(wanted) > 1))


def judge_all(runs: Iterable[Run], check: str, wanted: Sequence[str], call: Call = github_compare.call) -> Answer:
    """The newest attempt decides when it has a result. When it has none (running, cancelled), an older red one still stands: starting a run
    again takes no failure away. A green one after a red one counts and names it."""
    answers = (judge(run, check, wanted, call) for run in runs)
    newest = next(answers, None) or judge(None, check, wanted, call)
    red = next((answer for answer in answers if answer.state == RED), None) if newest.state != RED else None
    if red is None:
        return newest
    if newest.state == OK:
        return Answer(OK, f"{newest.detail}; name the earlier failure in the PR ({red.detail})")
    return Answer(RED, f"{red.detail}; after it {newest.detail}")


def workflow_refusal(base: str, call: Call = github_compare.call) -> str | None:
    """Why the runs of HEAD may not count: its workflow file is not main's and no line of the PR says so. None: they may."""
    def blob(ref: str) -> str:
        return call("git", "rev-parse", "--verify", f"{ref}:{WORKFLOW}").strip()

    try:
        if blob("HEAD") == blob(base):
            return None
    except ValueError:
        pass  # one of them has no such file
    try:
        body = json.loads(call("gh", "pr", "view", "--json", "body"))["body"]
    except ValueError:
        body = ""  # no PR yet
    if PR_LINE.search(body.replace("\r", "")):
        return None
    return f"{WORKFLOW} differs from {base}'s and no PR of this branch has a line `Workflow-Change: <why>` (or merge a fresh origin/main)"


class Github:
    """The answers for the checkout's HEAD: `tree` is the hash of the working files, which must be the commit's, since the commit is what merges
    (a run on the Mac tested the files). A red run is red whatever else is wrong; another workflow file only takes a green one its worth."""

    def __init__(self, tree: str | None, base: str = "origin/main", call: Call = github_compare.call, root: Path = ROOT) -> None:
        self.call, self.root, self.runs, self.why, self.dirty = call, root, [], None, False
        try:
            sha, committed = (call("git", "rev-parse", "--verify", name).strip() for name in ("HEAD", "HEAD^{tree}"))
            self.dirty = tree != committed
            self.runs = list(attempts(sha, call))
            self.why = workflow_refusal(base, call)
        except ValueError as error:
            self.why = f"GitHub did not answer: {error}"

    def answer(self, check: str) -> Answer:
        if self.dirty:
            return Answer(RED, "the files differ from HEAD, the commit that would merge: commit the change, or remove what does not belong to it (git status)")
        try:
            answer = judge_all(self.runs, check, wanted_results(check, self.root), self.call)
        except ValueError as error:
            return Answer(NONE, f"GitHub did not answer: {error}")
        return answer if self.why is None or answer.state == RED else Answer(NONE, self.why)


def wait(sha: str, call: Call = github_compare.call, say: Callable[[str], None] = lambda line: print(line, flush=True), sleep: Callable[[float], None] = time.sleep,
         clock: Callable[[], float] = time.monotonic, keep_turn: Callable[[], object] = merge_turn.keep, limit: float = LIMIT_SECONDS) -> int:
    """Block until every job of the commit's run ended, or one failed: 0 when all checks are good. Each look keeps the merge turn of a
    checkout that holds it (AC5), so the wait has an end of its own."""
    start, run, trouble = clock(), None, ""
    say(f"github-tests: waiting for the run of {sha[:9]}")
    while True:
        keep_turn()
        spent = clock() - start
        try:
            run, trouble = read(sha, call), ""
        except ValueError as error:  # one failed question is no answer; the next look asks again
            trouble = str(error)
        jobs = [run.jobs.get(name) for name in JOBS.values()] if run else []
        if run and not trouble and (run.status == "completed" or any(job and job["conclusion"] == "failure" for job in jobs)):
            break
        if spent >= limit or run is None and spent >= NO_RUN_SECONDS:
            say(f"GITHUB-TESTS FAIL {sha[:9]}: " + (f"GitHub did not answer: {trouble}" if trouble else f"no run of this commit ({PUSHED})" if run is None
                                                    else f"run {run.number} has no end after {int(spent // 60)} minutes")
                + "; on a GitHub outage run ./arcanum smoke root-tests, viewer-tests, tooling-tests and self-test --headless on the Mac")
            return 1
        sleep(POLL_SECONDS)
    good = True
    for check in JOBS:
        try:
            answer = judge_all(attempts(sha, call), check, wanted_results(check), call)
            lines = [line.strip()[:200] for line in log_text(run, check, call).splitlines() if FAILURE.search(line)] if judge(run, check, wanted_results(check), call).state == RED else []
        except ValueError as error:
            answer, lines = Answer(NONE, f"GitHub did not answer: {error}"), []
        good = good and answer.state == OK
        say(f"  {answer.state:<4} {check:<12} {answer.detail}")
        for line in list(dict.fromkeys(lines))[:12]:
            say(f"         {line}")
    say(f"GITHUB-TESTS {'PASS' if good else 'FAIL'} {sha[:9]}: https://github.com/{call('gh', 'repo', 'view', '--json', 'nameWithOwner', '--jq', '.nameWithOwner').strip()}"
        f"/actions/runs/{run.number}")
    return 0 if good else 1


def daily_lines(call: Call = github_compare.call, now: Callable[[], float] = time.time) -> list[str]:
    """ARC-DEV-5856: the last scheduled run for main, for the report of `./arcanum daily`: the .NET tests on Windows, the
    window of the exported Windows game, the start of the Linux package and the tooling tests on macOS, against what that commit had to run. It decides nothing."""
    parts = {"windows-tests": (ROOT_TESTS, VIEWER_TESTS), "windows-window": (WINDOW,), "linux-start": (LINUX,), "macos-tooling-tests": (tooling_places.DAILY_MACOS,)}
    try:
        listed = json.loads(call("gh", "api", f"repos/{{owner}}/{{repo}}/actions/workflows/{Path(DAILY).name}/runs?branch=main&event=schedule&per_page=1"))
        if not listed["workflow_runs"]:
            return [f"{name} NONE: no scheduled run yet" for name in parts]
        last = listed["workflow_runs"][0]
        run = next(one for one in attempts(last["head_sha"], call, DAILY) if one.number == last["id"])  # not a later one started by hand
        hours = (now() - datetime.fromisoformat(last["run_started_at"]).timestamp()) / 3600
        late = f", {hours:.0f} hours ago: the daily run on GitHub is LATE" if hours > DAILY_HOURS else ""
        lines = []
        for name, checks in parts.items():
            answers = [judge(run, check, wanted_at(last["head_sha"], check, call), call) for check in checks]
            states = {answer.state for answer in answers}
            state = "FAIL" if RED in states else "PASS" if states == {OK} else "NONE"
            lines.append(f"{name} {state} commit {last['head_sha'][:10]} {last['run_started_at']}{late}: " + "; ".join(answer.detail for answer in answers))
        return lines
    except Exception as error:  # noqa: BLE001  lines of the report, which must never stop a day
        return [f"{name} NONE: GitHub did not answer: {error!r}" for name in parts]


def run(_: argparse.Namespace) -> int:
    try:
        return wait(github_compare.call("git", "rev-parse", "--verify", "HEAD").strip())
    except ValueError as error:
        print(f"GITHUB-TESTS FAIL: {error}", flush=True)
        return 1
    except KeyboardInterrupt:
        return 130
