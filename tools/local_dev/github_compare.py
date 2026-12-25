#!/usr/bin/env python3
"""ARC-DEV-5845: the .NET tests on GitHub beside the runs on the owner's Mac, for the last N tested commits.

    python3 -B tools/local_dev/github_compare.py [N]    (default 10)

GitHub: the runs of `.github/workflows/tests.yml` (through `gh`), with the passed and skipped tests per project read from the job logs.
Mac: the finished dotnet runs of the launch queue (`history.jsonl`) and their logs. The queue keeps the logs of about 200 runs only, so
every call copies the results it finds into `github-tests.jsonl` in the queue folder; a run whose log was gone before the first call is not
seen. A Mac run belongs to the files (the git tree) that HEAD of its checkout had when it started, so a merge commit on main finds the run
of the same files on its branch; a `viewer-tests` run carries its own tree. Edits not committed at a root run's start are not seen.

It only shows; what counts for a merge is read by github_tests.py (docs/workflow/toolchain.md#tests-on-github-arc-dev-5855).
"""
from __future__ import annotations

import argparse
from datetime import datetime
import json
from pathlib import Path
import re
import subprocess
import sys
from typing import Any, Callable, Iterable, Sequence

ROOT = Path(__file__).resolve().parents[2]
if __package__ in (None, ""):
    sys.path.insert(0, str(ROOT))

from tools.local_dev import run_log, run_queue, viewer_tests  # noqa: E402

WORKFLOW, FILE = "tests.yml", "github-tests.jsonl"
VIEWER = "Arcanum.TerrainViewer.Tests"
CALL_SECONDS = 60
RESULT = re.compile(r"(?:Passed|Failed|Skipped)!\s+- Failed:\s*(\d+), Passed:\s*(\d+), Skipped:\s*(\d+), Total:\s*\d+, Duration: .*? - ([\w.]+)\.dll")
LOG_NAME = re.compile(r"^run-(\d+)-dotnet\.log$")
Counts = dict[str, list[int]]  # project -> [failed, passed, skipped]
Call = Callable[..., str]


def call(*command: str) -> str:
    try:
        done = subprocess.run(command, capture_output=True, text=True, errors="replace", check=False, cwd=ROOT, timeout=CALL_SECONDS)
    except subprocess.TimeoutExpired:
        raise ValueError(f"{' '.join(command[:4])}: no answer in {CALL_SECONDS} s") from None
    except OSError as error:  # the program is missing
        raise ValueError(f"{command[0]}: {error}") from None
    if done.returncode != 0:
        raise ValueError(f"{' '.join(command[:4])}: {done.stderr.strip()[:200]}")
    return done.stdout


def solution_projects(root: Path = ROOT) -> tuple[str, ...]:
    text = (root / "Arcanum.Steamwoven.sln").read_text(encoding="utf-8-sig")
    return tuple(sorted(set(re.findall(r'= "([\w.]+\.Tests)"', text))))


def counts(text: str) -> Counts:
    """Per test project the result line with the most tests (a batch may also run some of them with a filter); a failure in any line stays."""
    found: Counts = {}
    for failed, passed, skipped, project in RESULT.findall(text):
        line, old = [int(failed), int(passed), int(skipped)], found.get(project, [0, 0, 0])
        found[project] = [max(line[0], old[0]), *(line if sum(line) > sum(old) else old)[1:]]
    return found


def head_tree(checkout: str, when: float, git: Call = call) -> str | None:
    """The git tree of the commit HEAD of `checkout` named at `when`, from its reflog; None when it cannot say."""
    try:
        for line in git("git", "-C", checkout, "reflog", "show", "HEAD", "--date=unix", "--format=%T %gd").splitlines():
            tree, _, name = line.partition(" ")
            moved = re.search(r"@\{(\d+)\}", name)
            if moved and int(moved[1]) <= when:
                return tree
    except ValueError:
        pass
    return None


def json_lines(path: Path) -> list[dict[str, Any]]:
    result = []
    try:
        lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
    except FileNotFoundError:
        return []
    for line in lines:
        try:
            entry = json.loads(line)
        except ValueError:
            continue
        if isinstance(entry, dict):
            result.append(entry)
    return result


def mac_runs(history: Iterable[dict[str, Any]], logs: Path, stages: Iterable[dict[str, Any]], projects: Sequence[str], known: set[int],
             tree_of: Callable[[str, float], str | None] = head_tree) -> list[dict[str, Any]]:
    """The finished root and viewer-tests runs whose log is still there and that `known` does not hold."""
    paths = {int(match[1]): path for path in logs.glob("run-*-dotnet.log") if (match := LOG_NAME.match(path.name))}
    own_tree = {entry.get("seq"): entry.get("tree") for entry in stages if entry.get("step") in (viewer_tests.STEP, "root-tests")}
    found = []
    for run in history:
        seq = run.get("seq")
        if seq in known or seq not in paths or not run.get("startedAt") or run.get("label") == "data-checks":
            continue
        try:
            result = counts(paths[seq].read_text(encoding="utf-8", errors="replace"))
        except FileNotFoundError:  # another run's start removed it
            continue
        viewer = run.get("label") == viewer_tests.STEP
        if not viewer and sum(project in result for project in projects) * 2 <= len(projects):
            continue  # a build, or a test run of a few projects
        tree = own_tree.get(seq) or None if viewer or seq in own_tree else tree_of(run["cwd"], run["startedAt"])
        if tree:
            found.append({"seq": seq, "what": "viewer" if viewer else "root", "tree": tree, "counts": result, "exit": run.get("exit"),
                          "waited": run["startedAt"] - run["enqueuedAt"], "ran": run["endedAt"] - run["startedAt"]})
    return found


def seconds(earlier: str, later: str) -> float:
    return (datetime.fromisoformat(later) - datetime.fromisoformat(earlier)).total_seconds()


def github_run(run: dict[str, Any], gh: Call = call) -> dict[str, Any]:
    """One finished run: its conclusion, waiting time, duration and the counts of its test jobs."""
    jobs = [job for job in json.loads(gh("gh", "run", "view", str(run["databaseId"]), "--json", "jobs"))["jobs"] if job["conclusion"] != "skipped"]
    result: Counts = {}
    for job in jobs:
        if job["conclusion"] in ("success", "failure") and job["name"].startswith("dotnet"):
            log = gh("gh", "api", "--allow-escape-sequences", f"repos/{{owner}}/{{repo}}/actions/jobs/{job['databaseId']}/logs")
            for project, numbers in counts(log).items():
                result.setdefault(project, numbers)
    start = min((job["startedAt"] for job in jobs), default=run["startedAt"])
    end = max((job["completedAt"] for job in jobs), default=start)
    return {"run": run["databaseId"], "attempt": run["attempt"], "conclusion": run["conclusion"], "counts": result,
            "waited": max(0.0, seconds(run["startedAt"], start)), "ran": seconds(start, end)}


def differences(github: Counts, mac: Counts, projects: Iterable[str]) -> list[str]:
    def text(numbers: list[int] | None) -> str:
        return "no result" if numbers is None else "{1} passed, {2} skipped, {0} failed".format(*numbers)

    return [f"{project}: GitHub {text(github.get(project))}; Mac {text(mac.get(project))}"
            for project in projects if project not in github or project not in mac or github[project] != mac[project]]


def span(value: float) -> str:
    return f"{int(value) // 60}m{int(value) % 60:02d}s"


def mac_of(runs: Iterable[dict[str, Any]], tree: str | None, what: str) -> dict[str, Any] | None:
    """The run of these files with the most tests (a filtered run of the whole solution has fewer), the newest of equals."""
    return max((run for run in runs if run["tree"] == tree and run["what"] == what),
               key=lambda run: (sum(map(sum, run["counts"].values())), run["seq"]), default=None)


def block(run: dict[str, Any], github: dict[str, Any] | None, mac: Sequence[dict[str, Any]], tree: str | None, projects: Sequence[str]) -> list[str]:
    lines = [f"{run['headSha'][:9]} {run['headBranch']} {run['startedAt']}"]
    if github is None:
        lines.append(f"  GitHub  {run['conclusion'] or run['status']}")
    else:
        lines.append(f"  GitHub  {github['conclusion']}, ran {span(github['ran'])}, waited {span(github['waited'])}")
    for what, wanted in (("root", projects), ("viewer", tuple(sorted(Path(path).name for path in viewer_tests.PROJECTS)))):
        found = mac_of(mac, tree, what)
        if found is None:
            lines.append(f"  Mac {what}: no run of these files found")
            continue
        good = all(found["counts"].get(project, [1])[0] == 0 for project in wanted)
        note = f", exit {found['exit']} of the whole run" if found.get("exit") else ""
        lines.append(f"  Mac {what}: {'success' if good else 'failure'}, ran {span(found['ran'])}, waited {span(found['waited'])} (#{found['seq']}{note})")
        if github is not None:
            differ = differences(github["counts"], found["counts"], wanted)
            lines += [f"    differs: {line}" for line in differ] or ["    the same numbers in every project"]
    return lines


def tree_of_commit(sha: str, run: Call = call) -> str | None:
    for command in (("git", "rev-parse", "--verify", "-q", f"{sha}^{{tree}}"),
                    ("gh", "api", f"repos/{{owner}}/{{repo}}/commits/{sha}", "--jq", ".commit.tree.sha")):
        try:
            return run(*command).strip() or None
        except ValueError:
            continue
    return None


def main(argv: Sequence[str]) -> int:
    parser = argparse.ArgumentParser(description="The .NET tests on GitHub beside the Mac's (ARC-DEV-5845).")
    parser.add_argument("count", nargs="?", type=int, default=10, help="how many tested commits (default 10)")
    count = max(1, parser.parse_args(argv).count)
    queue, projects = run_queue.folder(), solution_projects()
    journal = queue / FILE
    kept = json_lines(journal)
    mac = [entry for entry in kept if "tree" in entry]
    done = {(entry["run"], entry["attempt"]): entry for entry in kept if "run" in entry}
    new = mac_runs(json_lines(queue / "history.jsonl"), run_log.folder(), json_lines(queue / "smoke-stages.jsonl"), projects, {entry["seq"] for entry in mac})
    mac += new
    fields = "attempt,conclusion,databaseId,headBranch,headSha,startedAt,status"
    runs = json.loads(call("gh", "run", "list", "--workflow", WORKFLOW, "--limit", str(count * 3), "--json", fields))
    newest: dict[str, dict[str, Any]] = {}
    for run in runs:  # newest first; a commit pushed to two branches has two runs
        newest.setdefault(run["headSha"], run)
    lines = []
    for run in list(newest.values())[:count]:
        key = (run["databaseId"], run["attempt"])
        if run["status"] == "completed" and key not in done and run["conclusion"] != "cancelled":
            done[key] = github_run(run)
            new.append(done[key])
        lines += block(run, done.get(key), mac, tree_of_commit(run["headSha"]), projects)
    if new and queue.is_dir():
        with journal.open("a", encoding="utf-8") as stream:
            stream.writelines(json.dumps(entry, sort_keys=True) + "\n" for entry in new)
    print("\n".join(lines) or "no run of the workflow yet")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except ValueError as error:
        sys.exit(f"github_compare: {error}")
