"""ARC-DEV-2223: `./arcanum smoke verify-pr`, the pre-merge check that the smoke set `--auto` selects is a floor.

Class A of the smoke audit (docs/workflow/smoke-stability.md): a PR ran a hand-picked `--stages` list narrower than what its
diff affects, or skipped the self-test or the map stage, and a deterministic regression landed on main. This check reads the
diff against the merge base with `origin/main` (the same selection as `smoke pr --auto`, smoke_zones.py), and the queue
journal of finished smoke steps (`smoke-stages.jsonl`, smoke_history.py), and fails when a unit the selection requires has no
passing run of this checkout on the files as they are now:

- each stage of each selected zone (`core` is every cheap stage; `complete` is taken as `core` + the Crash Site smoke at a
  PR, the heavy zones and the map batteries being the daily build's and `core` on main the rolling main smoke's);
- the Crash Site smoke when `crash-site` is selected;
- for a change of click or walk handling (the `walk` and `container-click` rows), also the `map` stage and `smoke
  self-test` (owner decision 2026-11-07, ARC-DEV-239).

A path no zone row names selects `complete` (fail closed) and is named in the output. A run counts when its recorded
working-tree hash (taken when the step started) equals the current one, or when no file that chose a zone differs between the two (a later merge of main, a
rebase, or an edit of a document does not void a smoke; a change to a file of the diff does). It never starts a smoke and
needs no Godot: it reads git, the journal, GitHub and the merge turn.

`smoke_report` is the smoke part of it (stages, Crash Site smoke, windowed self-test) for other callers: `smoke pr --auto --missing`
runs exactly its units that have no passing run (`unpassed`), so the merge turn repeats no smoke that still counts.

ARC-DEV-5855: for a diff that is not docs-only it also requires the root .NET tests and docs_check, and takes these two and the viewer tests
from the finished green run of exactly HEAD on GitHub (github_tests.py). Where GitHub gives no answer a run on the Mac counts
(`smoke root-tests` on these very files, `smoke viewer-tests`, docs_check run here); it never outweighs a red run on GitHub.
ARC-DEV-5856: the same for the tooling tests and the headless self-test (`smoke tooling-tests`, `smoke self-test --headless`), and always the
Mac's own half, `smoke mac-tests` on these very files.

ARC-DEV-5861: Markdown that a test reads is not docs-only (markdown_reads.py); the output names the file and the test.

ARC-DEV-5841: it names the holder of the merge turn (merge_turn.py) and does not pass while another checkout holds it, nor
after this checkout lost it, until it takes it again; a docs-only diff needs no turn.

It also fails on a new comment that begins with a task code and on a raised line of the code structure's baseline
(structure_check.py, docs/architecture/code-structure.md).

    ./arcanum smoke verify-pr [--base REF]

The rule is docs/workflow/tasks.md#smoke-scope and docs/workflow/toolchain.md#smoke-runner-arc-dev-061.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
from pathlib import Path
import subprocess
import sys
from typing import Callable, Mapping, Sequence

from . import github_tests, markdown_reads, merge_turn, root_tests, smoke_history, smoke_zones, structure_check, tooling_places, viewer_tests

STAGE, CRASH_SITE_STEP, SELF_TEST = "stage", "crash-site", "self-test"
SMOKE_KINDS = frozenset((STAGE, CRASH_SITE_STEP, SELF_TEST))  # what `smoke pr --auto --missing` can run
VIEWER_TESTS = viewer_tests.STEP  # ARC-DEV-4303
MAP_STAGE = "map"
# ARC-DEV-5856: the step whose run on the Mac stands in for a check of GitHub that has no answer
STAND_IN = {github_tests.ROOT_TESTS: root_tests.STEP, github_tests.SELF_TEST: SELF_TEST, **dict.fromkeys(tooling_places.GITHUB, root_tests.TOOLING_TESTS)}


@dataclass(frozen=True)
class Need:
    """One unit the diff requires: a map smoke stage, the Crash Site smoke or the self-test, and why."""
    kind: str
    name: str
    why: str

    def label(self) -> str:
        return self.name if self.kind == STAGE else f"{self.name} smoke" if self.kind == CRASH_SITE_STEP else self.name


def viewer_needs(files: Sequence[str]) -> list[Need]:
    """ARC-DEV-4303: the terrain viewer tests, required when the diff touches code the viewer compiles against (viewer_tests.GATED)."""
    hit = viewer_tests.gated_files(files)
    return [Need(VIEWER_TESTS, VIEWER_TESTS, f"{hit[0]}" + (f" and {len(hit) - 1} more" if len(hit) > 1 else "")
                 + " (ARC-DEV-4303; run `./arcanum smoke viewer-tests`)")] if hit else []


def needs(selection: smoke_zones.Selection, known: Sequence[str]) -> list[Need]:
    """The units a PR with this selection must have run (the floor): the stages of each zone of `selection.pr_zones`, the
    Crash Site smoke, and for click or walk handling the `map` stage and the self-test."""
    found: dict[tuple[str, str], Need] = {}
    for zone in selection.pr_zones:
        if zone == smoke_zones.CRASH_SITE:
            found.setdefault((CRASH_SITE_STEP, CRASH_SITE_STEP), Need(CRASH_SITE_STEP, CRASH_SITE_STEP, f"zone {zone}"))
            continue
        for stage in smoke_zones.zone_stages(zone, known):
            found.setdefault((STAGE, stage), Need(STAGE, stage, f"zone {zone}"))
    if selection.click_walk:
        why = "click or walk handling (ARC-DEV-239)"
        found.setdefault((STAGE, MAP_STAGE), Need(STAGE, MAP_STAGE, why))
        found.setdefault((SELF_TEST, SELF_TEST), Need(SELF_TEST, SELF_TEST, why))
    return list(found.values())


def ran(need: Need, entry: Mapping[str, object]) -> bool:
    """Whether a journal entry is a passing run of the unit: the step's exit 0 means every stage it asked for printed its PASS; a
    step that failed only with failures listed in smoke_known_failures.json (`knownOnly`, named in the PR as not its failure)
    counts too, and so does a stage a failed process still passed before it stopped (`passed`); a pinned run (`custom`) never does. A battery step asks for `map` and `resources`."""
    if entry.get("custom"):
        return False  # a pinned run (--map, --hero, ...) is not the stage on its own configuration
    exit_code = entry.get("exit")
    if need.kind == STAGE:
        asked, passed = entry.get("asked"), entry.get("passed")
        if exit_code == 0:
            return isinstance(asked, list) and need.name in asked
        if isinstance(passed, list) and need.name in passed:
            return True  # a failed process still printed this stage's PASS before it stopped
        return entry.get("knownOnly") is True and isinstance(asked, list) and need.name in asked
    if need.kind == VIEWER_TESTS:  # no known-failure list: a failing viewer test is the PR's to fix
        return entry.get("step") == VIEWER_TESTS and exit_code == 0
    return entry.get("step") == need.name and (exit_code == 0 or entry.get("knownOnly") is True)


def known_note(entry: Mapping[str, object], need: Need) -> str:
    passed = entry.get("passed")
    if entry.get("exit") == 0 or (isinstance(passed, list) and need.name in passed):
        return ""
    return " (failed only with a known failure on main: name it in the PR)"


@dataclass(frozen=True)
class Result:
    need: Need
    status: str  # "ok", "missing" or "stale"
    detail: str


@dataclass(frozen=True)
class Report:
    results: tuple[Result, ...]

    @property
    def ok(self) -> bool:
        return all(result.status == "ok" for result in self.results)


def verify(selection: smoke_zones.Selection, known: Sequence[str], entries: Sequence[Mapping[str, object]],
           checkout: str, tree: str | None, differing: Callable[[str, str], set[str] | None],
           files: Sequence[str] = (), github: Callable[[str], github_tests.Answer] | None = None) -> Report:
    """Each required unit against the journal. `tree` is the working-tree hash now; `differing(a, b)` the files that differ
    between two recorded trees (None when git cannot tell: the run is then not counted), `github(check)` what GitHub says of the viewer tests. Only the files that chose a zone
    void a run when they change; a document or a test of the diff does not."""
    mine = [entry for entry in entries if entry.get("checkout") == checkout]
    touched = {path for paths in selection.because.values() for path in paths} | set(viewer_tests.gated_files(files))
    results = []
    for need in needs(selection, known) + viewer_needs(files):
        answer = github(github_tests.VIEWER_TESTS) if github and need.kind == VIEWER_TESTS else None
        if answer and answer.state != github_tests.NONE:
            results.append(Result(need, "ok" if answer.state == github_tests.OK else "missing", answer.detail))
            continue
        passed = [entry for entry in mine if ran(need, entry)]
        if not passed:
            results.append(Result(need, "missing", (f"{answer.detail}; " if answer else "") + f"no passing run in this checkout's journal ({need.why})"))
            continue
        why = ""
        for entry in reversed(passed):  # the newest run first
            seen = entry.get("tree")
            if not isinstance(seen, str) or tree is None:
                why = why or f"run #{entry.get('seq')} has no recorded files to compare"
            elif seen == tree:
                results.append(Result(need, "ok", f"run #{entry.get('seq')} on these files{known_note(entry, need)}"))
                break
            else:
                moved = differing(seen, tree)
                if moved is None:
                    why = why or f"run #{entry.get('seq')}: its files cannot be compared (git object gone)"
                elif not moved & touched:
                    results.append(Result(need, "ok", f"run #{entry.get('seq')}, no file of the diff changed since{known_note(entry, need)}"))
                    break
                else:
                    shown = sorted(moved & touched)
                    why = why or (f"run #{entry.get('seq')} ran before a change to "
                                  + ", ".join(shown[:3]) + (f" and {len(shown) - 3} more" if len(shown) > 3 else ""))
        else:
            results.append(Result(need, "stale", why))
    return Report(tuple(results))


def unpassed(report: Report) -> tuple[Need, ...]:
    """The smoke units of a report that have no passing run on these files, in its order; the tests of GitHub and of the Mac have
    commands of their own."""
    return tuple(result.need for result in report.results if result.status != "ok" and result.need.kind in SMOKE_KINDS)


def read_diff(base: str) -> tuple[str, tuple[str, ...], smoke_zones.Selection]:
    """The merge base with `base`, the changed files and the zones they select."""
    mark, files = smoke_zones.changed_files(base)
    return mark, files, smoke_zones.select_zones(files, lambda path: smoke_zones.changed_lines(mark, path),
                                                 lambda path: smoke_zones.source_text(path, mark))


def smoke_report(base: str = "origin/main") -> Report:
    """The smoke units this checkout's diff requires and whether each has a passing run, as verify-pr sees them. It reads git and the
    journal only: no run, no GitHub, no merge turn."""
    from . import smoke  # smoke imports this module only when it needs it, so the stage list is read late

    _, files, selection = read_diff(base)
    report = verify(selection, smoke.map_stages(), smoke_history.recent(smoke_history.FILE_KEEP), smoke.ROOT.name,
                    smoke_history.work_tree(), tree_differences, files)
    return Report(tuple(result for result in report.results if result.need.kind in SMOKE_KINDS))


def units_to_run(base: str, say: Callable[[str], None]) -> tuple[Need, ...]:
    """What `smoke pr --auto --missing` runs: the unpassed units. When they cannot be told it is every unit the diff requires, and
    when the diff cannot be read either, every unit a diff can require: an error never makes the run smaller."""
    from . import smoke

    try:
        report = smoke_report(base)
    except Exception as error:  # noqa: BLE001 - whatever a journal line or git held, the answer is the whole set
        say(f"SMOKE missing: cannot tell which runs still count ({error}): the whole set runs")
    else:
        for line in lines(report):
            say(line)
        return unpassed(report)
    known = smoke.map_stages()
    try:
        selection = read_diff(base)[2]
    except Exception as error:  # noqa: BLE001
        say(f"SMOKE missing: the diff against {base} cannot be read ({error}): every zone runs")
        zones = tuple(name for name in smoke_zones.ZONES if name not in smoke_zones.ON_REQUEST)
        selection = smoke_zones.Selection(zones, {}, (), 0, click_walk=("unknown",))
    return tuple(needs(selection, known))


def docs_check() -> bool:
    done = subprocess.run((sys.executable, "-B", "tools/docs_check.py"), cwd=smoke_history.ROOT, capture_output=True, check=False)
    return done.returncode == 0


def commit_results(entries: Sequence[Mapping[str, object]], checkout: str, tree: str | None, github: Callable[[str], github_tests.Answer],
                   docs: Callable[[], bool] | None = None) -> list[Result]:
    """ARC-DEV-5855: every check of GitHub but the viewer tests, from GitHub, else from the Mac: its STAND_IN step on exactly these files (a merge
    of main changes what the tests see, so no older run stands), and docs_check run now, which takes seconds. ARC-DEV-5856: then the tests that
    run on the Mac only."""
    def on_the_mac(*steps: str) -> Mapping[str, object] | None:
        return next((entry for entry in reversed(entries) if entry.get("step") in steps and entry.get("exit") == 0 and not entry.get("custom")
                     and entry.get("checkout") == checkout and tree is not None and entry.get("tree") == tree), None)

    results = []
    for check in github_tests.JOBS:
        if check == github_tests.VIEWER_TESTS:
            continue  # required for some diffs only (viewer_needs)
        need, answer = Need(check, check, "every diff that is not docs-only (ARC-DEV-5855)"), github(check)
        if answer.state != github_tests.NONE:
            results.append(Result(need, "ok" if answer.state == github_tests.OK else "missing", answer.detail))
        elif check == github_tests.DOCS:
            good = (docs or docs_check)()
            results.append(Result(need, "ok" if good else "missing", f"{answer.detail}; docs_check.py here: {'passed' if good else 'failed'}"))
        else:
            run = on_the_mac(STAND_IN[check])
            results.append(Result(need, "ok" if run else "missing", f"{answer.detail}; " + (
                f"run #{run.get('seq')} on the Mac on these files" if run else f"no passing {STAND_IN[check]} run of these files on the Mac")))
    run = on_the_mac(root_tests.MAC_TESTS, root_tests.TOOLING_TESTS)
    results.append(Result(Need(root_tests.MAC_TESTS, root_tests.MAC_TESTS, "every diff that is not docs-only (ARC-DEV-5856)"), "ok" if run else "missing",
                          f"run #{run.get('seq')} on these files" if run else "no passing run of these files on the Mac"))
    return results


def tree_differences(a: str, b: str, root: Path | None = None) -> set[str] | None:
    """The files that differ between two recorded working-tree hashes, None when git does not have one of them."""
    try:
        text = smoke_history.git_text("diff", "--name-only", "-z", "--no-renames", a, b, root=root or smoke_history.ROOT)
    except ValueError:
        return None
    return {name for name in text.split("\0") if name}


SHOWN = 12  # the units listed one by one; the rest of each status is counted


def lines(report: Report) -> list[str]:
    """The report: the count of units that have a run, then each missing or stale unit (the first SHOWN, then a count)."""
    good = sum(result.status == "ok" for result in report.results)
    out = [f"  ok      {good} of {len(report.results)} required units have a passing run on these files"]
    bad = [result for result in report.results if result.status != "ok"]
    for result in bad[:SHOWN]:
        out.append(f"  {'MISSING' if result.status == 'missing' else 'STALE  '} {result.need.label():<22} {result.detail}")
    if len(bad) > SHOWN:
        out.append(f"  ... and {len(bad) - SHOWN} more missing or stale units (the first reason above holds for most)")
    return out


def run(args: argparse.Namespace, say: Callable[[str], None] = lambda line: print(line, flush=True)) -> int:
    from . import smoke  # smoke imports this module only here, so the stage list is read late

    base = getattr(args, "base", None) or "origin/main"
    try:
        mark, files, selection = read_diff(base)
        known = smoke.map_stages()
    except ValueError as error:
        say(f"SMOKE verify-pr: {error}")
        return 2
    for line in smoke_zones.describe(selection, mark, base):
        say(line.replace("SMOKE auto:", "SMOKE verify-pr:", 1))
    refused, turn = merge_turn.refusal(files)
    say(f"SMOKE verify-pr: {turn}")
    if refused is not None:
        say(f"SMOKE verify-pr FAIL: {refused}; run `./arcanum merge-turn take`, merge a fresh origin/main, rerun what it touches "
            "and run this check again")
        return 1
    if merge_turn.docs_only(files):
        say("SMOKE verify-pr PASS: a docs-only diff, nothing is required but docs_check.py")
        return 0
    if all(name.endswith(".md") for name in files):
        for page, reader in sorted(markdown_reads.readers(files).items()):
            say(f"SMOKE verify-pr: not docs-only: {page} is read by {reader}")
    try:
        faults = structure_check.faults(mark)
    except (ValueError, OSError) as error:
        say(f"SMOKE verify-pr: {error}")
        return 2
    if faults:
        for fault in faults:
            say(f"  STRUCTURE {fault}")
        say(f"SMOKE verify-pr FAIL: {len(faults)} fault(s) against docs/architecture/code-structure.md; correct them and run this check again")
        return 1
    entries, tree = smoke_history.recent(smoke_history.FILE_KEEP), smoke_history.work_tree()
    github = github_tests.Github(tree, base).answer
    report = verify(selection, known, entries, smoke.ROOT.name, tree, tree_differences, files, github)
    ours = commit_results(entries, smoke.ROOT.name, tree, github)
    for result in [*ours, *(one for one in report.results if one.need.kind == VIEWER_TESTS)]:
        if result.status == "ok":
            say(f"  ok      {result.need.label():<22} {result.detail}")
    report = Report((*ours, *report.results))
    for line in lines(report):
        say(line)
    if report.ok:
        say(f"SMOKE verify-pr PASS: {len(report.results)} required units have a passing run on these files")
        return 0
    bad = [result.need.label() for result in report.results if result.status != "ok"]
    kinds = {result.need.kind for result in report.results if result.status != "ok"}
    say(f"SMOKE verify-pr FAIL: {len(bad)} of {len(report.results)} required units have no passing run on these files "
        f"({', '.join(bad[:6])}{', ...' if len(bad) > 6 else ''}); run "
        + (", ".join(filter(None, (
            "`./arcanum smoke github-tests` (waits for GitHub's run of HEAD)" if any(kind in github_tests.JOBS for kind in kinds) else "",
            f"`./arcanum smoke pr --auto --missing{'' if base == 'origin/main' else f' --base {base}'}` (only these smoke units)" if unpassed(report) else "",
            "without an answer of GitHub `./arcanum smoke root-tests`" if github_tests.ROOT_TESTS in kinds else "",
            "`./arcanum smoke tooling-tests`" if kinds & set(tooling_places.GITHUB) else "",
            "`./arcanum smoke self-test --headless`" if github_tests.SELF_TEST in kinds else "",
            "`./arcanum smoke mac-tests` (always the Mac's)" if root_tests.MAC_TESTS in kinds else "",
            "`./arcanum smoke viewer-tests`" if VIEWER_TESTS in kinds else ""))))
        + " and run this check again")
    return 1
