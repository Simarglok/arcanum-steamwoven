"""ARC-DEV-7088: what one worktree still has to run, told by its own code. task_runs.py starts this file with the worktree as the working
directory, so the zones, the stages and the rules are those `smoke verify-pr` and `smoke pr --auto` of that worktree use. It prints one JSON
line and starts no Godot and no dotnet run.

    task_runs_probe.py                   the runs of the Mac, from git and the journal of finished steps (about a second)
    task_runs_probe.py github [CHECK...] GitHub's checks of HEAD without the named ones, which are known to have passed (job logs, up to 10 s)

Each run has one state: `passed`, `again` (it passed on files that have changed since), `failed` (its last run on these files) or `todo`.
What the queue does now is added by task_runs.py.
"""
from __future__ import annotations

from concurrent.futures import ThreadPoolExecutor
import functools
import json
from pathlib import Path
import sys

if __name__ == "__main__":
    sys.path[0] = str(Path.cwd())  # the modules of the worktree, not those beside this file

from tools.local_dev import data_checks, github_compare, github_tests, merge_turn, root_tests, smoke, smoke_history, smoke_verify, smoke_zones  # noqa: E402

BASE = "origin/main"
STOPPED = 124  # from this exit code on a run was cut off and says nothing of the files


def read_diff() -> tuple:
    if hasattr(smoke_verify, "read_diff"):
        return smoke_verify.read_diff(BASE)
    mark, files = smoke_zones.changed_files(BASE)  # a worktree from before ARC-DEV-7090
    return mark, files, smoke_zones.select_zones(files, lambda path: smoke_zones.changed_lines(mark, path),
                                                 lambda path: smoke_zones.source_text(path, mark))


def worst(states: list[str]) -> str:
    """The state of a run from those of its units."""
    return next((state for state in ("failed", "again", "todo") if state in states), "passed")


def other_names(name: str, configuration: str) -> list[str]:
    """The names a run of `--missing` gives this step: without the configuration when its stages all need this one, and without `-alone`
    when none of the stages they run apart from is left (smoke.map_runs)."""
    short = name.replace(f"stages-{configuration}", "stages", 1)
    return list(dict.fromkeys(other for other in (short, name.removesuffix("-alone"), short.removesuffix("-alone")) if other != name))


def finished(entries: list, checkout: str) -> list[dict]:
    """The checkout's runs that came to an end, each as if it had passed: a unit that only these satisfy was run here and failed."""
    return [{**entry, "exit": 0} for entry in entries if entry.get("checkout") == checkout and isinstance(entry.get("exit"), int)
            and 0 <= entry["exit"] < STOPPED]


def state_of(result, ended) -> str:
    """One unit: its result, and its result when every ended run counts as a pass."""
    if result.status == "ok":
        return "passed"
    if ended.status == "ok":
        return "failed"
    return "again" if result.status == "stale" else "todo"


def data_state(entries: list, checkout: str, tree: str | None, files: tuple) -> str:
    """data-checks: a pass holds until a file of the diff changes (the skill arc-checks)."""
    passed_before = False
    for entry in reversed(entries):
        if entry.get("checkout") != checkout or entry.get("step") != data_checks.STEP or entry.get("exit") not in (0, 1):
            continue
        seen = entry.get("tree")
        moved = set() if seen == tree else smoke_verify.tree_differences(seen, tree) if seen and tree else None
        if moved is not None and not moved & set(files):
            return "passed" if entry["exit"] == 0 else "failed"
        passed_before = passed_before or entry["exit"] == 0
    return "again" if passed_before else "todo"


def github(known: list[str]) -> dict[str, str]:
    """check -> passed, failed or todo. The checks are asked side by side, and two checks of one job read its log once."""
    _, files, _ = read_diff()
    asked = github_tests.Github(smoke_history.work_tree(), BASE, functools.cache(github_compare.call))
    checks = [check for check in github_tests.JOBS if check not in known
              and (check != github_tests.VIEWER_TESTS or smoke_verify.viewer_needs(files))]
    if asked.dirty:
        return dict.fromkeys(checks, "todo")
    if asked.runs:  # the two checks of one job wait for one download
        jobs = {github_tests.JOBS[check]: check for check in checks}
        with ThreadPoolExecutor(5) as pool:
            list(pool.map(asked.answer, jobs.values()))
    states = {github_tests.OK: "passed", github_tests.RED: "failed"}
    return {check: states.get(asked.answer(check).state, "todo") for check in checks}


def probe() -> dict:
    _, files, selection = read_diff()
    if not files or merge_turn.docs_only(files):
        return {"files": len(files), "docsOnly": bool(files), "runs": [], "checks": {}}
    checkout, tree = smoke.ROOT.name, smoke_history.work_tree()
    entries = smoke_history.recent(smoke_history.FILE_KEEP)
    ended = finished(entries, checkout)
    differing = functools.cache(smoke_verify.tree_differences)

    def both(read) -> dict:
        """(kind, name) -> state."""
        return {(one.need.kind, one.need.name): state_of(one, other) for one, other in zip(read(entries), read(ended))}

    def smokes(some):
        return smoke_verify.verify(selection, smoke.map_stages(), some, checkout, tree, differing, files).results

    def commit(some):  # GitHub is asked apart, and the documentation check is left to it: here it would cost seconds
        return smoke_verify.commit_results(some, checkout, tree, lambda _: github_tests.Answer(github_tests.NONE, ""), lambda: False)

    units, ours = both(smokes), both(commit)
    # what GitHub checks: a pass on the Mac stands in while GitHub has no answer
    checks = {kind: "passed" if state == "passed" else "todo" for (kind, _), state in {**ours, **units}.items() if kind in github_tests.JOBS}

    stages = [name for kind, name in units if kind == smoke_verify.STAGE]
    runs = []
    if (crash := (smoke_verify.CRASH_SITE_STEP,) * 2) in units:
        runs.append({"name": crash[1], "state": units[crash], "seconds": smoke.CRASH_SITE_SECONDS})
    for run in smoke.map_runs("stages", stages, smoke.Pins(), None, lambda _: None) if stages else ():
        runs.append({"name": run.name, "others": other_names(run.name, run.config.label()), "stages": list(run.stages), "state": worst([units[smoke_verify.STAGE, stage] for stage in run.stages]),
                     "seconds": smoke.estimate(run.stages)})
    if (own := (smoke_verify.SELF_TEST,) * 2) in units:
        runs.append({"name": own[1], "state": units[own], "seconds": smoke.SELF_TEST_SECONDS["window"]})
    mac = ours[root_tests.MAC_TESTS, root_tests.MAC_TESTS]
    older = any(entry.get("step") == root_tests.MAC_TESTS and entry.get("exit") == 0 and entry.get("checkout") == checkout for entry in entries)
    runs.append({"name": root_tests.MAC_TESTS, "state": "again" if mac == "todo" and older else mac, "seconds": 60.0})
    needed = getattr(data_checks, "needed", None)  # a worktree from before ARC-DEV-7088 has no such rule
    if needed and needed(files):
        runs.append({"name": data_checks.STEP, "state": data_state(entries, checkout, tree, files), "seconds": 480.0})
    return {"files": len(files), "docsOnly": False, "runs": runs, "checks": checks}


if __name__ == "__main__":
    print(json.dumps(github(sys.argv[2:]) if sys.argv[1:2] == ["github"] else probe()))
