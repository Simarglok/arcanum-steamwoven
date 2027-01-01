"""ARC-DEV-2223: `./arcanum smoke verify-pr` (tools/local_dev/smoke_verify.py): the stages `--auto` selects are a floor a merge
cannot go below, read from the queue journal."""
from __future__ import annotations

import argparse
from contextlib import redirect_stdout
import io
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock

from tools.local_dev import github_tests, launch, merge_turn, smoke, smoke_history, smoke_verify, smoke_zones, structure_check

KNOWN = ("map", "resources", "cast", "ai", "walk", "container-click", "census")
CHECKOUT = "mine"


def entry(seq: int, *asked: str, step: str = "stages-main", exit: int = 0, tree: str | None = "T1", checkout: str = CHECKOUT) -> dict:
    return {"seq": seq, "step": step, "checkout": checkout, "asked": list(asked), "exit": exit, "tree": tree}


def verify(files: list[str], entries: list[dict], tree: str | None = "T1", moved: dict | None = None, known=KNOWN):
    selection = smoke_zones.select_zones(files)
    moved = moved or {}
    return smoke_verify.verify(selection, known, entries, CHECKOUT, tree, lambda a, b: moved.get((a, b)))


def statuses(report: smoke_verify.Report) -> dict[str, str]:
    return {result.need.label(): result.status for result in report.results}


class NeedsTests(unittest.TestCase):
    def test_a_zone_requires_its_stages_and_core_is_every_cheap_stage(self) -> None:
        selection = smoke_zones.select_zones(["src/Arcanum.Simulation/X.cs"])
        self.assertEqual([need.name for need in smoke_verify.needs(selection, KNOWN)], ["map", "resources", "cast", "ai"])
        walk = smoke_zones.select_zones(["src/Arcanum.Simulation/Movement/X.cs"])
        self.assertIn(("stage", "walk"), {(need.kind, need.name) for need in smoke_verify.needs(walk, KNOWN)})

    def test_a_diff_no_smoke_covers_requires_nothing(self) -> None:
        self.assertEqual(smoke_verify.needs(smoke_zones.select_zones(["NOTES.md", "tests/X.cs"]), KNOWN), [])

    def test_complete_is_core_and_the_crash_site_smoke_at_a_pr(self) -> None:
        selection = smoke_zones.select_zones(["src/Arcanum.Data/X.cs"])
        found = {(need.kind, need.name) for need in smoke_verify.needs(selection, KNOWN)}
        self.assertEqual(found, {("stage", "map"), ("stage", "resources"), ("stage", "cast"), ("stage", "ai"),
                                 ("crash-site", "crash-site")})  # not walk, container-click or census: the rolling smoke's

    def test_click_or_walk_handling_adds_the_map_stage_and_the_self_test(self) -> None:
        selection = smoke_zones.select_zones(["src/Arcanum.World/Interface/AreaCellPicking.cs"])  # container-click zone only
        found = {(need.kind, need.name) for need in smoke_verify.needs(selection, KNOWN)}
        self.assertEqual(found, {("stage", name) for name in ("map", "resources", "cast", "ai", "container-click")}
                         | {("self-test", "self-test")})  # the file is also `core` code


class VerifyTests(unittest.TestCase):
    FILES = ["src/Arcanum.Simulation/X.cs"]
    ALL = [entry(1, "map", "resources", "cast", "ai")]

    def test_every_stage_run_on_these_files_passes(self) -> None:
        report = verify(self.FILES, self.ALL)
        self.assertTrue(report.ok)
        self.assertTrue(all(result.status == "ok" for result in report.results))

    def test_a_stage_with_no_run_is_missing(self) -> None:
        report = verify(self.FILES, [entry(1, "map", "resources", "cast")])
        self.assertFalse(report.ok)
        self.assertEqual(statuses(report), {"map": "ok", "resources": "ok", "cast": "ok", "ai": "missing"})

    def test_a_failed_run_or_another_checkout_does_not_count(self) -> None:
        report = verify(self.FILES, [entry(1, "map", "resources", "cast", "ai", exit=1),
                                     entry(2, "map", "resources", "cast", "ai", checkout="other")])
        self.assertEqual(set(statuses(report).values()), {"missing"})

    def test_a_stage_run_on_files_older_than_a_change_of_the_diff_is_stale(self) -> None:
        old = [entry(1, "map", "resources", "cast", "ai", tree="T0")]
        report = verify(self.FILES, old, moved={("T0", "T1"): {"src/Arcanum.Simulation/X.cs"}})
        self.assertFalse(report.ok)
        self.assertEqual(set(statuses(report).values()), {"stale"})
        self.assertIn("ran before a change to src/Arcanum.Simulation/X.cs", report.results[0].detail)

    def test_a_run_on_older_files_counts_when_no_file_of_the_diff_changed_since(self) -> None:
        old = [entry(1, "map", "resources", "cast", "ai", tree="T0")]
        report = verify(self.FILES, old, moved={("T0", "T1"): {"OTHER.md", "src/Arcanum.World/FromMain.cs"}})
        self.assertTrue(report.ok)  # main merged in, a document edited: the diff's files are as the run saw them

    def test_an_edited_document_or_test_of_the_diff_does_not_void_a_run(self) -> None:
        files = [*self.FILES, "NOTES.md", "tests/X.cs"]
        old = [entry(1, "map", "resources", "cast", "ai", tree="T0")]
        moved = {("T0", "T1"): {"NOTES.md", "tests/X.cs"}}
        self.assertTrue(verify(files, old, moved=moved).ok)  # a review-fix commit to a document: the smoke still stands
        moved[("T0", "T1")].add("src/Arcanum.Simulation/X.cs")
        self.assertFalse(verify(files, old, moved=moved).ok)

    def test_a_step_that_failed_only_with_known_failures_counts_with_a_note_and_a_pinned_run_never_does(self) -> None:
        known = dict(entry(1, "map", "resources", "cast", "ai", exit=1), knownOnly=True)
        report = verify(self.FILES, [known])
        self.assertTrue(report.ok)
        self.assertIn("known failure on main", report.results[0].detail)
        self.assertFalse(verify(self.FILES, [dict(entry(1, "map", "resources", "cast", "ai", exit=1), knownOnly=False)]).ok)
        self.assertFalse(verify(self.FILES, [dict(self.ALL[0], custom=True)]).ok)  # --map, --hero, --env, ... run another configuration
        self.assertTrue(verify(self.FILES, [dict(self.ALL[0], custom=False)]).ok)

    def test_a_stage_a_failed_process_passed_before_it_stopped_counts_and_the_failing_one_and_later_ones_do_not(self) -> None:
        group = dict(entry(1, "map", "resources", "cast", "ai", exit=1), passed=["map", "resources"])
        report = verify(self.FILES, [group])
        self.assertEqual(statuses(report), {"map": "ok", "resources": "ok", "cast": "missing", "ai": "missing"})
        self.assertEqual(report.results[0].detail.count("known failure"), 0)
        alone = [entry(2, "cast", step="stages-main-retry-cast"), entry(3, "ai", step="stages-main-retry-ai")]
        self.assertTrue(verify(self.FILES, [group, *alone]).ok)  # the unfinished stages run one to a process

    def test_the_newest_passing_run_on_the_right_files_wins_over_an_older_stale_one(self) -> None:
        entries = [entry(1, "map", "resources", "cast", "ai", tree="T0"), entry(2, "map", "resources", "cast", "ai", tree="T1")]
        self.assertTrue(verify(self.FILES, entries, moved={("T0", "T1"): set(self.FILES)}).ok)

    def test_a_run_without_recorded_files_or_with_a_lost_tree_is_not_counted(self) -> None:
        report = verify(self.FILES, [entry(1, "map", "resources", "cast", "ai", tree=None)])
        self.assertEqual(set(statuses(report).values()), {"stale"})
        report = verify(self.FILES, [entry(1, "map", "resources", "cast", "ai", tree="T0")])  # git cannot compare: refused
        self.assertEqual(set(statuses(report).values()), {"stale"})
        self.assertFalse(verify(self.FILES, self.ALL, tree=None).ok)

    def test_a_path_no_row_names_requires_the_complete_floor(self) -> None:
        files = ["something/new.bin"]
        report = verify(files, [entry(1, "map", "resources", "cast", "ai")])
        self.assertFalse(report.ok)  # the Crash Site smoke is required for `complete` and has no run
        self.assertEqual(statuses(report)["crash-site smoke"], "missing")
        done = [entry(1, "map", "resources", "cast", "ai"), entry(2, step="crash-site")]
        self.assertTrue(verify(files, done).ok)
        self.assertTrue(smoke_zones.select_zones(files).unmapped)

    def test_complete_at_a_pr_needs_core_and_the_crash_site_but_not_the_heavy_stages(self) -> None:
        files = ["src/Arcanum.Data/X.cs"]
        entries = [entry(1, "map", "resources", "cast", "ai"), entry(2, step="crash-site")]
        report = verify(files, entries)
        self.assertTrue(report.ok)
        self.assertNotIn("walk", statuses(report))
        self.assertNotIn("census", statuses(report))
        self.assertFalse(verify(files, entries[:1]).ok)

    def test_a_click_or_walk_change_needs_the_self_test_and_the_map_stage_whatever_else_ran(self) -> None:
        files = ["src/Arcanum.World/Interface/AreaCellPicking.cs"]
        entries = [entry(1, "container-click", "resources", "cast", "ai", step="stages-town")]
        report = verify(files, entries)
        self.assertEqual({name: status for name, status in statuses(report).items() if status != "ok"},
                         {"map": "missing", "self-test": "missing"})
        full = entries + [entry(2, "map"), entry(3, step="self-test")]
        self.assertTrue(verify(files, full).ok)
        self.assertFalse(verify(files, full[:2] + [entry(3, step="self-test", exit=1)]).ok)

    def test_a_retried_stage_that_passed_alone_counts_beside_its_failed_group(self) -> None:
        entries = [entry(1, "map", "resources", "cast", exit=1), entry(2, "map"), entry(3, "resources"), entry(4, "cast"),
                   entry(5, "ai", step="stages-main-retry-ai")]
        self.assertTrue(verify(self.FILES, entries).ok)


class RunTests(unittest.TestCase):
    def setUp(self) -> None:  # ARC-DEV-5841: verify-pr reads the merge turn, never the real one of this Mac in a test
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        env = mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        env.start()
        self.addCleanup(env.stop)
        os.environ.pop("ARCANUM_QUEUE_TICKET", None)  # the root checks run the tests inside a queued run

    def test_another_checkouts_merge_turn_fails_a_covered_diff_and_is_named(self) -> None:
        covered = (["tools/local_dev/smoke_zones.py"], [entry(1, "map", "resources", "cast", "ai")])
        other = Path(self.temp.name) / "other-lane"
        other.mkdir()
        with redirect_stdout(io.StringIO()):
            merge_turn.take(other)
        code, text = self.go(*covered)
        self.assertEqual(code, 1)
        self.assertIn("SMOKE verify-pr FAIL: the merge turn is held by other-lane", text)
        self.assertNotIn("verify-pr PASS", text)
        code, text = self.go(["tests/X.cs"], [])  # no smoke is required, the turn still is
        self.assertEqual(code, 1)
        code, text = self.go(["NOTES.md"], [])
        self.assertEqual(code, 0)
        self.assertIn("not needed (docs-only)", text)
        with redirect_stdout(io.StringIO()):
            merge_turn.give_back(other)
            merge_turn.take()
        code, text = self.go(*covered)
        self.assertEqual(code, 0)
        self.assertIn("held by this checkout", text)

    github = {check: github_tests.Answer("ok", "GitHub run 7") for check in github_tests.JOBS}

    def go(self, files: list[str], entries: list[dict], tree: str = "T1", half: bool = True, faults: tuple[str, ...] = ()) -> tuple[int, str]:
        entries = [*entries, entry(99, step="mac-tests", tree=tree)] if half else entries  # the Mac's own half (ARC-DEV-5856)
        output = io.StringIO()
        with mock.patch.object(smoke_zones, "changed_files", return_value=("abcdef0123", tuple(files))), \
                mock.patch.object(smoke_zones, "changed_lines", return_value=[]), \
                mock.patch.object(smoke, "map_stages", return_value=KNOWN), \
                mock.patch.object(smoke_history, "recent", return_value=entries), \
                mock.patch.object(smoke_history, "work_tree", return_value=tree), \
                mock.patch.object(github_tests, "Github", return_value=mock.Mock(answer=lambda check: self.github.get(check, github_tests.Answer("none", "no run")))), \
                mock.patch.object(smoke_verify, "docs_check", return_value=True), \
                mock.patch.object(structure_check, "faults", return_value=list(faults)), \
                mock.patch.object(smoke, "ROOT", Path("/x") / CHECKOUT), redirect_stdout(output):
            code = smoke.run(argparse.Namespace(target="verify-pr", base=None))
        return code, output.getvalue()

    def test_a_fault_against_the_code_structure_fails_a_diff_whose_runs_are_all_there(self) -> None:  # ARC-DEV-5912
        covered = (["tools/local_dev/smoke_zones.py"], [entry(1, "map", "resources", "cast", "ai")])
        self.assertEqual(self.go(*covered)[0], 0)
        code, text = self.go(*covered, faults=("src/A.cs:3: the comment begins with ARC-UI-1",))
        self.assertEqual(code, 1)
        self.assertIn("STRUCTURE src/A.cs:3", text)
        self.assertNotIn("verify-pr PASS", text)

    def test_the_root_tests_and_docs_come_from_github_else_from_the_mac(self) -> None:  # ARC-DEV-5855
        files, root = ["tests/X.cs"], entry(4, step="root-tests")
        others = [entry(2, step="tooling-tests"), entry(3, step="self-test")]
        code, text = self.go(files, [])
        self.assertEqual(code, 0, text)
        self.assertIn("root-tests             GitHub run 7", text)
        red = {**self.github, "root-tests": github_tests.Answer("red", "failed at Test")}
        with mock.patch.object(self, "github", red):
            code, text = self.go(files, [root])
            self.assertEqual(code, 1, "a green run on the Mac does not outweigh a red one on GitHub")
            self.assertIn("MISSING root-tests             failed at Test", text)
        with mock.patch.object(self, "github", {}):  # GitHub gives no answer
            self.assertEqual(self.go(files, [*others, root])[0], 0)
            for other in ([], [dict(root, exit=1)], [dict(root, tree="T0")], [dict(root, checkout="other")], [entry(4, step="viewer-tests")]):
                code, text = self.go(files, [*others, *other])
                self.assertEqual(code, 1, other)
                self.assertIn("./arcanum smoke github-tests", text)

    def test_both_halves_of_the_tooling_tests_are_asked_for(self) -> None:  # ARC-DEV-5856
        files, mac = ["tests/X.cs"], entry(5, step="mac-tests")
        self.assertEqual(self.go(files, [mac], half=False)[0], 0)
        self.assertEqual(self.go(files, [entry(5, step="tooling-tests")], half=False)[0], 0, "the whole set holds the Mac's half")
        for bad in ([], [dict(mac, tree="T0")], [dict(mac, exit=1)], [dict(mac, checkout="other")], [dict(mac, custom=True)]):
            code, text = self.go(files, bad, half=False)
            self.assertEqual(code, 1, bad)
            self.assertIn("./arcanum smoke mac-tests", text)
        for check, step, hint in (("tooling-ui", "tooling-tests", "tooling-tests"), ("tooling", "tooling-tests", "tooling-tests"), ("headless-self-test", "self-test", "self-test --headless")):
            with mock.patch.object(self, "github", {**self.github, check: github_tests.Answer("red", "failed at Tooling tests")}):
                self.assertEqual(self.go(files, [entry(6, step=step)])[0], 1, "a run on the Mac does not outweigh a red one")
            with mock.patch.object(self, "github", {name: answer for name, answer in self.github.items() if name != check}):
                code, text = self.go(files, [])
                self.assertEqual(code, 1, check)
                self.assertIn(f"`./arcanum smoke {hint}`", text)
                self.assertEqual(self.go(files, [entry(6, step=step)])[0], 0, check)

    def test_a_missing_stage_fails_with_exit_1_and_says_what_to_run(self) -> None:
        code, text = self.go(["tools/local_dev/smoke_zones.py"], [entry(1, "map")])
        self.assertEqual(code, 1)
        self.assertIn("MISSING resources", text)
        self.assertIn("SMOKE verify-pr FAIL: 3 of 10 required units", text)
        self.assertIn("`./arcanum smoke pr --auto --missing`", text)
        code, text = self.go(["tests/X.cs"], [], half=False)
        self.assertNotIn("--missing", text, "no smoke unit is missing")

    def test_a_covered_diff_passes_and_a_document_diff_requires_nothing(self) -> None:
        code, text = self.go(["tools/local_dev/smoke_zones.py"], [entry(1, "map", "resources", "cast", "ai")])
        self.assertEqual(code, 0)
        self.assertIn("SMOKE verify-pr PASS: 10 required units", text)
        code, text = self.go(["NOTES.md"], [])
        self.assertEqual(code, 0)
        self.assertIn("nothing is required", text)

    def test_markdown_that_a_test_reads_needs_the_runs_and_is_named(self) -> None:
        page = "docs/world/rule-modes.md"
        code, text = self.go(["NOTES.md", page], [])
        self.assertEqual(code, 0, text)
        self.assertIn(f"not docs-only: {page} is read by tests/Arcanum.Session.Tests/Verification/FunctionRegistryTests.cs", text)
        self.assertNotIn("NOTES.md is read", text)
        with mock.patch.dict(self.github, {github_tests.ROOT_TESTS: github_tests.Answer("red", "GitHub run 8")}):
            code, text = self.go([page], [])
        self.assertEqual(code, 1)
        self.assertIn("MISSING root-tests", text)

    def test_the_unmapped_paths_and_the_complete_floor_are_named(self) -> None:
        code, text = self.go(["new/thing.bin"], [])
        self.assertEqual(code, 1)
        self.assertIn("no zone row names, so `complete` is selected (fail closed): new/thing.bin", text)
        self.assertIn("a PR runs core + crash-site for `complete`", text)

    def test_the_command_is_in_the_launcher_help(self) -> None:
        parser = argparse.ArgumentParser()
        smoke.configure(parser)
        self.assertEqual(parser.parse_args(["verify-pr", "--base", "origin/dev"]).base, "origin/dev")


class MissingTests(unittest.TestCase):
    """`smoke pr --auto --missing` runs the units verify-pr names, no more and no fewer."""
    CORE = ["src/Arcanum.Simulation/X.cs"]
    WIDE = ["src/Arcanum.Data/X.cs"]  # core and the Crash Site smoke
    CLICK = ["src/Arcanum.World/Interface/AreaCellPicking.cs"]  # core, container-click and the self-test
    DONE = entry(1, "map", "resources", "cast", "ai")
    OLD = entry(1, "map", "resources", "cast", "ai", tree="T0")

    def go(self, files: list[str], entries: list[dict], *argv: str, moved: dict | None = None, **broken: object) -> tuple[list[str], str]:
        """The units the plan runs (stages, then the steps that are no stage), after checking them against verify-pr's own report."""
        parser, said, moved = argparse.ArgumentParser(), [], moved or {}
        smoke.configure(parser)
        args = parser.parse_args(["pr", "--auto", "--missing", *argv])
        fakes = {(smoke_zones, "changed_files"): mock.Mock(return_value=("abcdef0123", tuple(files))),
                 (smoke_zones, "changed_lines"): mock.Mock(return_value=[]),
                 (smoke, "map_stages"): mock.Mock(return_value=KNOWN),
                 (smoke_history, "recent"): mock.Mock(return_value=entries),
                 (smoke_history, "work_tree"): mock.Mock(return_value="T1"),
                 (smoke_verify, "tree_differences"): lambda a, b: moved.get((a, b)),
                 (smoke, "crash_site_step"): mock.Mock(return_value=smoke.Step("crash-site", "window", ())),
                 (launch, "map_arguments"): mock.Mock(return_value=[]),
                 (smoke, "ROOT"): Path("/x") / CHECKOUT}
        for (owner, name), fake in fakes.items():
            patch = mock.patch.object(owner, name, mock.Mock(side_effect=broken[name]) if name in broken else fake)
            patch.start()
            self.addCleanup(patch.stop)
        with tempfile.TemporaryDirectory() as prefs:
            steps = smoke.plan(args, {"inputs": {}}, Path(prefs), {"GODOT": "/godot"}, True, say=said.append)
        self.assertFalse(any(step.custom for step in steps), "a pinned run would not count for verify-pr")
        ran = [unit for step in steps if not step.gate for unit in (step.requires or (step.name,))]
        if not broken:
            selection = smoke_zones.select_zones(files)
            report = smoke_verify.verify(selection, KNOWN, entries, CHECKOUT, "T1", lambda a, b: moved.get((a, b)), files)
            self.assertEqual(sorted(ran), sorted(one.need.name for one in report.results if one.status != "ok" and one.need.kind != "viewer-tests"))
        self.steps = steps
        return sorted(ran), "\n".join(said)

    def test_nothing_missing_starts_no_step_not_even_the_build(self) -> None:
        ran, text = self.go(self.CORE, [self.DONE])
        self.assertEqual(self.steps, [])
        self.assertIn("4 of 4 required units have a passing run", text)
        self.assertEqual(self.go(["NOTES.md"], [])[0], [])
        self.assertEqual(self.steps, [])

    def test_nothing_missing_says_so_and_starts_no_process(self) -> None:
        output, parser = io.StringIO(), argparse.ArgumentParser()
        smoke.configure(parser)
        env = {name: value for name, value in os.environ.items() if name != "ARCANUM_QUEUE_TICKET"}
        with mock.patch.object(smoke_verify, "units_to_run", return_value=()), mock.patch.object(smoke, "execute") as execute, \
                mock.patch.object(smoke, "focus_guard_library") as guard, mock.patch.object(smoke, "red_on_main_note", return_value=None), \
                mock.patch.dict(os.environ, env, clear=True), redirect_stdout(output):
            self.assertEqual(smoke.run(parser.parse_args(["pr", "--auto", "--missing"])), 0)
        execute.assert_not_called()
        guard.assert_not_called()
        self.assertIn("SMOKE PASS nothing to run: no smoke unit of this diff is missing or stale", output.getvalue())

    def test_only_the_stage_without_a_run_is_taken_and_the_build_comes_first(self) -> None:
        self.assertEqual(self.go(self.CORE, [entry(1, "map", "resources", "cast")])[0], ["ai"])
        self.assertTrue(self.steps[0].gate)

    def test_one_stale_stage_is_taken_alone(self) -> None:
        entries = [self.OLD, entry(2, "map", "resources", "cast")]
        self.assertEqual(self.go(self.CORE, entries, moved={("T0", "T1"): set(self.CORE)})[0], ["ai"])

    def test_a_merge_of_main_voids_the_runs_only_when_it_changes_a_zone_file_of_the_diff(self) -> None:
        self.assertEqual(self.go(self.CORE, [self.OLD], moved={("T0", "T1"): {"src/Arcanum.World/FromMain.cs", "NOTES.md"}})[0], [])
        self.assertEqual(self.go(self.CORE, [self.OLD], moved={("T0", "T1"): {*self.CORE, "src/Arcanum.World/FromMain.cs"}})[0],
                         ["ai", "cast", "map", "resources"])

    def test_the_crash_site_smoke_is_taken_when_it_is_what_is_missing(self) -> None:
        self.assertEqual(self.go(self.WIDE, [self.DONE])[0], ["crash-site"])
        self.assertEqual(self.go(self.WIDE, [self.DONE, entry(2, step="crash-site")])[0], [])

    def test_the_self_test_is_taken_with_a_window(self) -> None:
        stages = entry(1, "map", "resources", "cast", "ai", "container-click")
        self.assertEqual(self.go(self.CLICK, [stages])[0], ["self-test"])
        self.assertEqual(self.steps[-1].kind, "window")
        self.assertEqual(self.go(self.CLICK, [stages, entry(2, step="self-test")])[0], [])

    def test_an_error_runs_the_whole_set(self) -> None:
        whole = ["ai", "cast", "container-click", "map", "resources", "self-test"]
        ran, text = self.go(self.CLICK, [], recent=TypeError("odd line"))
        self.assertEqual(ran, whole)
        self.assertIn("cannot tell which runs still count (odd line): the whole set runs", text)
        ran, text = self.go(self.CLICK, [], changed_files=ValueError("no such ref"))  # no diff: every zone
        self.assertEqual(ran, sorted([*KNOWN, "crash-site", "self-test"]))
        self.assertIn("every zone runs", text)

    def test_it_goes_with_auto_alone(self) -> None:
        for argv in (["--stages", "map"], ["--zones", "core"], ["--crash-site"], ["--all"], ["--hero", "elf-male"], ["--env", "A=1"]):
            with self.subTest(argv), self.assertRaisesRegex(ValueError, "--missing goes with --auto"):
                self.go(self.CORE, [], *argv)
        parser = argparse.ArgumentParser()
        smoke.configure(parser)
        with self.assertRaisesRegex(ValueError, "--missing goes with --auto"):
            smoke.plan(parser.parse_args(["pr", "--missing"]), {}, Path("/x"), {}, True, say=lambda line: None)


class WorkTreeTests(unittest.TestCase):
    """The recorded working-tree hash, in a real temporary repository."""

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.git("init", "-q")
        self.git("config", "user.email", "t@example.com")
        self.git("config", "user.name", "t")
        (self.root / "a.txt").write_text("a\n")
        (self.root / "b.txt").write_text("b\n")
        self.git("add", ".")
        self.git("commit", "-qm", "one")

    def tearDown(self) -> None:
        self.temp.cleanup()

    def git(self, *args: str) -> str:
        return subprocess.run(("git", "-C", str(self.root), *args), capture_output=True, text=True, check=True).stdout

    def tree(self) -> str | None:
        return smoke_history.work_tree(self.root)

    def test_the_hash_follows_the_working_files_and_ignores_how_they_are_committed(self) -> None:
        clean = self.tree()
        self.assertEqual(clean, self.git("rev-parse", "HEAD^{tree}").strip())
        (self.root / "a.txt").write_text("changed\n")
        (self.root / "new.txt").write_text("n\n")
        (self.root / "b.txt").unlink()
        dirty = self.tree()
        self.assertNotEqual(dirty, clean)
        self.assertEqual(self.git("status", "--porcelain").count("\n"), 3)  # the real index and files are untouched
        self.git("add", "-A")
        self.git("commit", "-qm", "two")
        self.assertEqual(self.tree(), dirty)  # committing the same files keeps the hash: a run before the commit still counts

    def test_the_differing_files_between_two_trees(self) -> None:
        clean = self.tree()
        (self.root / "a.txt").write_text("changed\n")
        self.assertEqual(smoke_verify.tree_differences(clean, self.tree() or "", self.root), {"a.txt"})
        self.assertIsNone(smoke_verify.tree_differences("0" * 40, clean, self.root))  # an object git does not have

    def test_a_shared_core_worktree_never_gives_a_linked_checkout_a_foreign_tree(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            mine, foreign = Path(folder) / "mine", Path(folder) / "foreign"
            self.git("worktree", "add", "-q", str(mine), "-b", "mine")
            self.git("worktree", "add", "-q", str(foreign), "-b", "foreign")
            (mine / "a.txt").write_text("mine\n")
            (foreign / "a.txt").write_text("foreign\n")
            (foreign / "extra.txt").write_text("e\n")
            own, other = smoke_history.work_tree(mine), smoke_history.work_tree(foreign)
            self.assertIsNotNone(own)
            self.assertNotEqual(own, other)
            self.git("config", "extensions.worktreeConfig", "true")
            for named in (foreign, Path(folder) / "gone"):  # ARC-DEV-3831: what a leaked repository variable once wrote
                self.git("config", "core.worktree", str(named))
                with self.subTest(named.name):
                    self.assertEqual(smoke_history.work_tree(mine), own)
                    with mock.patch.object(smoke_zones, "ROOT", mine):
                        self.assertEqual(smoke_zones.changed_files("HEAD")[1], ("a.txt",))

    def test_a_folder_inside_a_checkout_gives_none(self) -> None:
        (self.root / "sub").mkdir()
        self.assertIsNone(smoke_history.work_tree(self.root / "sub"))

    def test_a_folder_that_is_not_a_repository_gives_none(self) -> None:
        with tempfile.TemporaryDirectory() as other:
            self.assertIsNone(smoke_history.work_tree(Path(other)))


if __name__ == "__main__":
    unittest.main()
