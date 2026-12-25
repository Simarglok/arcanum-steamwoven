"""ARC-DEV-5855: the run of `.github/workflows/tests.yml` for one commit, as a check that counts for a merge.

    ./arcanum smoke github-tests      wait for the run of HEAD (one blocking command) and print its result

`./arcanum smoke verify-pr` (smoke_verify.py) reads the same run through `Github`. A run counts for a check when it ran for exactly this commit
(the hash is compared, never the branch or the newest run), its workflow file is main's (or the PR says why it differs), the check's job
ended with success, and the job's log holds a result line with passed and without failed tests for every test project of the job. The projects are read from
the folders under `tests/`, not from the solution, so one taken out of the solution, or a filter that matches no test, is refused
although the job is green. The rule is docs/workflow/toolchain.md#tests-on-github-arc-dev-5855.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass, field
import json
from pathlib import Path
import re
import time
from typing import Any, Callable, Iterable, Iterator, Mapping, Sequence

from . import github_compare, merge_turn

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = ".github/workflows/tests.yml"
ROOT_TESTS, VIEWER_TESTS, DOCS = "root-tests", "viewer-tests", "docs"
JOBS = {ROOT_TESTS: "dotnet", VIEWER_TESTS: "dotnet-viewer", DOCS: "docs"}  # check -> job of the workflow
STEPS = frozenset(("Restore", "Build", "Test", "Documentation check"))  # the steps whose failure says something about the commit
PUSHED = "is it pushed, on a branch whose name begins with ARC- or arc-?"
OK, RED, NONE = "ok", "red", "none"  # none: GitHub has no answer (no run, running, cancelled, unreachable), so a run on the Mac may stand in
PR_LINE = re.compile(r"^Workflow-Change: *\S", re.MULTILINE)  # the line of a PR body that says why its workflow file differs from main's
FAILURE = re.compile(r"^\s*Failed \S|\berror [A-Z]+\d+|Test host process crashed|inactivity time|^\S+\.md:\d+: |^[\w.]+\.Tests\.[\w.]+$|^\s+at Arcanum\.\w+\.Tests\.")
CUT_OFF_SECONDS = 19 * 60.0  # the jobs' timeout-minutes is 20, and GitHub calls a job that passed it cancelled; an ordinary run ends within 5 minutes
POLL_SECONDS, NO_RUN_SECONDS, LIMIT_SECONDS = 20.0, 180.0, 45 * 60.0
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
    if check == DOCS:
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


def log_text(run: Run, check: str, call: Call = github_compare.call) -> str:
    text = call("gh", "api", "--allow-escape-sequences", f"repos/{{owner}}/{{repo}}/actions/jobs/{run.jobs[JOBS[check]]['id']}/logs")
    return "\n".join(line.partition(" ")[2] for line in text.splitlines())  # each line starts with its time


def attempts(sha: str, call: Call = github_compare.call) -> Iterator[Run]:
    """Every attempt of every run of the workflow for exactly this commit, the newest first, each read when it is asked for. ValueError: gh failed."""
    try:
        listed = json.loads(call("gh", "api", f"repos/{{owner}}/{{repo}}/actions/workflows/{Path(WORKFLOW).name}/runs?head_sha={sha}&per_page=50"))
        runs = [run for run in listed["workflow_runs"] if run["head_sha"] == sha and run["path"].partition("@")[0] == WORKFLOW]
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
    name = f"GitHub run {run.number}, " + (f"attempt {run.attempt}, " if run.attempt > 1 else "") + f"job {JOBS[check]}"
    job = run.jobs.get(JOBS[check])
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
    found = github_compare.counts(log_text(run, check, call))
    wrong = missing_results(found, wanted)
    if wrong:
        return Answer(RED, f"{name} is green, but {'; '.join(wrong)}")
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
            answer = judge_all(self.runs, check, projects(check, self.root), self.call)
        except ValueError as error:
            return Answer(NONE, f"GitHub did not answer: {error}")
        return answer if self.why is None or answer.state == RED else Answer(NONE, self.why)


def wait(sha: str, call: Call = github_compare.call, say: Callable[[str], None] = lambda line: print(line, flush=True), sleep: Callable[[float], None] = time.sleep,
         clock: Callable[[], float] = time.monotonic, keep_turn: Callable[[], object] = merge_turn.keep, limit: float = LIMIT_SECONDS) -> int:
    """Block until every job of the commit's run ended, or one failed: 0 when all three checks are good. Each look keeps the merge turn of a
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
                + "; on a GitHub outage run ./arcanum smoke root-tests and ./arcanum smoke viewer-tests on the Mac")
            return 1
        sleep(POLL_SECONDS)
    good = True
    for check in JOBS:
        try:
            answer = judge_all(attempts(sha, call), check, projects(check), call)
            lines = [line.strip()[:200] for line in log_text(run, check, call).splitlines() if FAILURE.search(line)] if judge(run, check, projects(check), call).state == RED else []
        except ValueError as error:
            answer, lines = Answer(NONE, f"GitHub did not answer: {error}"), []
        good = good and answer.state == OK
        say(f"  {answer.state:<4} {check:<12} {answer.detail}")
        for line in list(dict.fromkeys(lines))[:12]:
            say(f"         {line}")
    say(f"GITHUB-TESTS {'PASS' if good else 'FAIL'} {sha[:9]}: https://github.com/{call('gh', 'repo', 'view', '--json', 'nameWithOwner', '--jq', '.nameWithOwner').strip()}"
        f"/actions/runs/{run.number}")
    return 0 if good else 1


def run(_: argparse.Namespace) -> int:
    try:
        return wait(github_compare.call("git", "rev-parse", "--verify", "HEAD").strip())
    except ValueError as error:
        print(f"GITHUB-TESTS FAIL: {error}", flush=True)
        return 1
    except KeyboardInterrupt:
        return 130
