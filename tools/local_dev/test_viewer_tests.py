"""ARC-DEV-4303: the terrain viewer tests as a `smoke verify-pr` requirement (tools/local_dev/viewer_tests.py)."""
from __future__ import annotations

import argparse
from contextlib import redirect_stdout
import io
from pathlib import Path
import unittest
from unittest import mock

from tools.local_dev import github_tests, own_home, smoke, smoke_history, smoke_verify, smoke_zones, structure_check, viewer_tests

own_home.use()  # ARC-DEV-5841: verify-pr reads the merge turn, never the machine's

CHECKOUT = "mine"
KNOWN = ("map", "resources", "cast", "ai")
SMOKE_RUN = {"seq": 1, "step": "stages-main", "checkout": CHECKOUT, "asked": list(KNOWN), "exit": 0, "tree": "T1"}


def viewer(seq: int = 2, exit: int = 0, tree: str | None = "T1", checkout: str = CHECKOUT) -> dict:
    return {"seq": seq, "step": "viewer-tests", "kind": "dotnet", "checkout": checkout, "asked": [], "exit": exit, "tree": tree}


class GateTests(unittest.TestCase):
    def test_the_named_paths_gate_and_others_do_not(self) -> None:
        for path in ("src/Arcanum.World/A.cs", "src/Arcanum.Session/B.cs", "tools/terrain-viewer/C.cs",
                     "tests/Arcanum.TerrainViewer.Tests/D.cs", "src/Arcanum.Presentation/E.cs", "tests/Arcanum.World.Tests/F.cs",
                     "tests/Arcanum.Presentation.Tests/G.cs"):
            self.assertEqual(viewer_tests.gated_files([path]), (path,), path)
        for path in ("NOTES-x.txt", "src/Arcanum.WorldX/A.cs", "tests/Arcanum.Data.Tests/A.cs", "tools/local_dev/a.py"):
            self.assertEqual(viewer_tests.gated_files([path]), (), path)

    def test_every_project_the_real_tests_reference_gates(self) -> None:
        for name in ("Data", "Simulation", "Scripting", "Session", "Input", "World", "Presentation"):  # ARC-DEV-4306
            self.assertEqual(len(viewer_tests.gated_files([f"src/Arcanum.{name}/A.cs"])), 1, name)

    def test_the_real_derived_set_and_the_shared_build_inputs(self) -> None:
        self.assertEqual(viewer_tests.UNRESOLVED, [])
        for path in ("tools/terrain-viewer/Core/A.cs", "global.json", "Directory.Packages.props", "Directory.Build.props",
                     "tests/Arcanum.World.Tests/packages.lock.json", "src/Arcanum.Data/packages.lock.json"):
            self.assertEqual(viewer_tests.gated_files([path]), (path,), path)

    def test_an_unresolved_reference_fails_closed(self) -> None:
        import tempfile
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "t").mkdir()
            (root / "t" / "X.csproj").write_text('<Project><ProjectReference Include="../gone/Y.csproj" /></Project>', encoding="utf-8")
            broken: list[str] = []
            folders = viewer_tests.project_folders(["t"], root, broken)
            self.assertEqual(broken, ["t/X.csproj -> ../gone/Y.csproj"])
            hit = viewer_tests.gated_files(["NOTES-x.txt"], folders, broken)
            self.assertIn("unresolved ProjectReference t/X.csproj", hit[0])
            self.assertEqual(viewer_tests.gated_files([], folders, broken), ())

    def test_the_trigger_follows_synthetic_project_references_transitively(self) -> None:
        import tempfile
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)

            def project(folder: str, *refs: str) -> None:
                (root / folder).mkdir(parents=True, exist_ok=True)
                items = "".join(f'<ProjectReference Include="{ref}" />' for ref in refs)
                (root / folder / "X.csproj").write_text(f"<Project>{items}</Project>", encoding="utf-8")

            project("t/Tests", "../../src/A/X.csproj")
            project("src/A", "..\\B/X.csproj", "../Missing/X.csproj")
            project("src/B", "../C/X.csproj")
            project("src/C")
            project("src/Unrelated")
            folders = viewer_tests.project_folders(["t/Tests"], root)
            self.assertEqual(folders, ("src/A/", "src/B/", "src/C/", "t/Tests/"))
            prefixes = folders
            self.assertEqual(viewer_tests.gated_files(["src/C/a.cs", "src/Unrelated/a.cs", "t/Tests/b.cs"], prefixes), ("src/C/a.cs", "t/Tests/b.cs"))

    def test_the_command_runs_the_projects_without_real_data(self) -> None:
        command = viewer_tests.own_command()
        for project in viewer_tests.PROJECTS:
            self.assertIn(project, command)
        self.assertIn('--filter "TestCategory!=RealData"', command[2])


class VerifyTests(unittest.TestCase):
    FILES = ["src/Arcanum.World/AreaScriptFloat.cs"]

    def verify(self, files, entries, tree="T1", moved=None):
        selection = smoke_zones.select_zones(files)
        moved = moved or {}
        return smoke_verify.verify(selection, KNOWN, entries, CHECKOUT, tree, lambda a, b: moved.get((a, b)), files)

    def status(self, report) -> str:
        return {r.need.name: r.status for r in report.results}["viewer-tests"]

    def test_a_touching_diff_without_a_run_fails(self) -> None:
        report = self.verify(self.FILES, [SMOKE_RUN])
        self.assertFalse(report.ok)
        self.assertEqual(self.status(report), "missing")

    def test_a_passing_run_on_these_files_passes(self) -> None:
        self.assertTrue(self.verify(self.FILES, [SMOKE_RUN, viewer()]).ok)

    def test_a_failed_run_or_another_checkout_does_not_count_and_a_known_failure_list_does_not_apply(self) -> None:
        for entries in ([viewer(exit=1)], [viewer(checkout="other")], [dict(viewer(exit=1), knownOnly=True)]):
            self.assertEqual(self.status(self.verify(self.FILES, [SMOKE_RUN, *entries])), "missing")

    def test_a_run_before_a_change_of_a_gated_file_is_stale(self) -> None:
        report = self.verify(self.FILES, [SMOKE_RUN, viewer(tree="T0")], moved={("T0", "T1"): {self.FILES[0]}})
        self.assertEqual(self.status(report), "stale")

    def test_a_run_before_a_change_of_a_document_still_counts(self) -> None:
        report = self.verify(self.FILES, [SMOKE_RUN, viewer(tree="T0")], moved={("T0", "T1"): {"NOTES.md"}})
        self.assertEqual(self.status(report), "ok")

    def test_a_diff_that_touches_no_gated_path_does_not_need_it(self) -> None:
        report = self.verify(["tools/local_dev/x.py"], [SMOKE_RUN])
        self.assertTrue(report.ok)
        self.assertNotIn("viewer-tests", {r.need.name for r in report.results})


class RunTests(unittest.TestCase):
    github = {check: github_tests.Answer("ok", "GitHub run 7") for check in github_tests.JOBS if check != "viewer-tests"}

    def go(self, files, entries):
        out = io.StringIO()
        with mock.patch.object(smoke_zones, "changed_files", return_value=("abcdef0123", tuple(files))), \
                mock.patch.object(smoke_zones, "changed_lines", return_value=[]), \
                mock.patch.object(smoke, "map_stages", return_value=KNOWN), \
                mock.patch.object(smoke_history, "recent", return_value=[*entries, {**viewer(9), "step": "mac-tests"}]), \
                mock.patch.object(smoke_history, "work_tree", return_value="T1"), \
                mock.patch.object(structure_check, "faults", return_value=[]), \
                mock.patch.object(github_tests, "Github", return_value=mock.Mock(answer=lambda check: self.github.get(check, github_tests.Answer("none", "no run")))), \
                mock.patch.object(smoke, "ROOT", Path("/x") / CHECKOUT), redirect_stdout(out):
            code = smoke.run(argparse.Namespace(target="verify-pr", base=None))
        return code, out.getvalue()

    def test_verify_pr_fails_naming_the_command_and_passes_after_the_run(self) -> None:
        code, text = self.go(["tools/terrain-viewer/Core/X.cs"], [SMOKE_RUN])
        self.assertEqual(code, 1)
        self.assertIn("./arcanum smoke viewer-tests", text)
        code, text = self.go(["tools/terrain-viewer/Core/X.cs"], [SMOKE_RUN, viewer()])
        self.assertEqual(code, 0, text)
        for state, wanted in (("ok", 0), ("red", 1)):  # ARC-DEV-5855: GitHub's answer comes first, a red one also over a run here
            with mock.patch.object(self, "github", {**self.github, "viewer-tests": github_tests.Answer(state, "GitHub")}):
                self.assertEqual(self.go(["tools/terrain-viewer/Core/X.cs"], [SMOKE_RUN] + [viewer()] * wanted)[0], wanted)

    def test_the_target_is_in_the_parser(self) -> None:
        parser = argparse.ArgumentParser()
        smoke.configure(parser)
        self.assertEqual(parser.parse_args(["viewer-tests"]).target, "viewer-tests")


class ExecuteTests(unittest.TestCase):
    def test_a_run_is_recorded_with_its_exit_and_the_start_tree(self) -> None:
        seen = []
        log = Path("/q/run-7-dotnet.log")

        def runner(kind, command, **kw):
            self.assertEqual(kind, "dotnet")
            kw["log_sink"](log)
            return 1

        with mock.patch.object(smoke_history, "entry_of", side_effect=lambda *a, **k: {"step": a[0], "exit": a[3], "tree": k["tree"]()}), \
                mock.patch.object(smoke_history, "append", side_effect=seen.append):
            out = []
            code = viewer_tests.execute(runner, out.append, tree=lambda: "T9")
        self.assertEqual(code, 1)
        self.assertEqual(seen, [{"step": "viewer-tests", "exit": 1, "tree": "T9", "custom": False}])
        self.assertIn("VIEWER-TESTS FAIL exit=1", out[-1])


if __name__ == "__main__":
    unittest.main()
