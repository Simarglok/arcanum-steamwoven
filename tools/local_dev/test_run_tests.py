"""ARC-DEV-2225: the parallel runner of the tools/local_dev unit tests."""
from __future__ import annotations

import ast
from contextlib import redirect_stderr, redirect_stdout
import io
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

from tools.local_dev import own_home, run_queue, run_tests, tooling_places


class RunTestsTests(unittest.TestCase):
    def run_main(self, *argv: str) -> tuple[int, str]:
        output = io.StringIO()
        with redirect_stdout(output):
            return run_tests.main(list(argv)), output.getvalue()

    def test_every_test_module_is_listed_and_the_runner_itself_too(self) -> None:
        names = run_tests.modules()
        self.assertIn("tools.local_dev.test_run_queue", names)
        self.assertIn("tools.local_dev.test_run_tests", names)
        self.assertEqual(names, sorted(set(names)))

    def test_every_test_file_of_the_covered_folders_has_a_runner(self) -> None:
        names = set(run_tests.modules())
        files = [path for folder in run_tests.TEST_FOLDERS for path in (run_tests.ROOT / folder).glob("*test*.py")
                 if path.stem not in ("run_tests", "viewer_tests", "github_tests", "root_tests")  # commands, not tests
                 and str(path.relative_to(run_tests.ROOT)) not in run_tests.MANUAL_TESTS]
        self.assertEqual([], sorted(str(p) for p in files if ".".join(p.relative_to(run_tests.ROOT).with_suffix("").parts) not in names))
        self.assertIn("tools.research.audio_resource_probe_tests", names)
        self.assertLessEqual(run_tests.VENV_MODULES | set(run_tests.SLOW_FIRST), names)

    def test_every_test_file_that_imports_the_venv_packages_runs_in_the_venv(self) -> None:
        imports = re.compile(r"^\s*(?:import|from)\s+(?:numpy|scipy|PIL)\b", re.MULTILINE)
        found = {name for name in run_tests.modules()
                 if imports.search((run_tests.ROOT / f"{name.replace('.', '/')}.py").read_text(encoding="utf-8"))}
        self.assertEqual(sorted(found - run_tests.VENV_MODULES - run_tests.OWN_VENV_MODULES), [])

    def test_every_tools_test_file_has_a_runner_or_a_manual_reason(self) -> None:
        names = set(run_tests.modules())
        found = [path for path in (run_tests.ROOT / "tools").rglob("test_*.py") if "node_modules" not in path.parts]
        unlisted = [str(p.relative_to(run_tests.ROOT)) for p in found
                    if ".".join(p.relative_to(run_tests.ROOT).with_suffix("").parts) not in names
                    and str(p.relative_to(run_tests.ROOT)) not in run_tests.MANUAL_TESTS]
        self.assertEqual(sorted(unlisted), [])
        self.assertTrue(all(reason.strip() for reason in run_tests.MANUAL_TESTS.values()))

    def test_a_relative_venv_override_is_anchored_to_the_repository(self) -> None:
        with mock.patch.dict(os.environ, {"ARCANUM_HD_FONT_VENV": "local/shared", "ARCANUM_FONT_PILOT_VENV": "local/fp"}):
            previous = os.getcwd()
            os.chdir(run_tests.ROOT / "tools")  # another caller folder gives the same lock and interpreter paths
            try:
                self.assertEqual(run_tests.venv_path(run_tests.HD_FONT_MODULE), run_tests.ROOT / "local" / "shared")
                self.assertEqual(run_tests.venv_path(run_tests.FONT_PILOT_MODULE), run_tests.ROOT / "local" / "fp")
            finally:
                os.chdir(previous)

    def test_a_short_name_finds_its_folder(self) -> None:
        self.assertEqual(run_tests.resolve("test_fit"), "tools.steamwoven_ui.test_fit")
        self.assertEqual(run_tests.resolve("test_menubar.py"), "tools.local_dev.test_menubar")

    def test_a_passing_module_gives_exit_0_and_a_summary_line(self) -> None:
        code, text = self.run_main("--jobs", "2", "test_world_clock_sync", "tools.local_dev.test_menubar")
        self.assertEqual(code, 0, text)
        self.assertIn("LOCAL_DEV TESTS PASS: 2/2", text)

    def test_a_module_that_does_not_load_fails_the_run_with_its_output(self) -> None:
        code, text = self.run_main("test_world_clock_sync", "test_no_such_module")
        self.assertEqual(code, 1)
        self.assertIn("FAIL tools.local_dev.test_no_such_module", text)
        self.assertIn("LOCAL_DEV TESTS FAIL: 1/2", text)

    # ARC-DEV-5511: a module that runs as several processes
    def test_every_test_of_a_split_module_is_in_exactly_one_part(self) -> None:
        names: set[str] = set()
        for name, parts in run_tests.SPLIT_MODULES.items():
            # counted in the source, not by the loader the runner uses: a test it does not find would be left out silently
            tree = ast.parse((run_tests.ROOT / f"{name.replace('.', '/')}.py").read_text(encoding="utf-8"))
            written = [f"{name}.{group.name}.{test.name}" for group in tree.body if isinstance(group, ast.ClassDef)
                       for test in group.body if isinstance(test, ast.FunctionDef) and test.name.startswith("test")]
            dealt = run_tests.parts_of(name)
            self.assertEqual(sorted(written), sorted(test for _, tests in dealt for test in tests), name)
            self.assertEqual(len(dealt), parts)
            names |= {test.rsplit(".", 1)[1] for test in written}
        self.assertEqual(set(run_tests.SLOW_TESTS) - names, set(), "SLOW_TESTS names tests that are gone")

    def test_a_split_module_shares_nothing_between_its_tests(self) -> None:
        for name in run_tests.SPLIT_MODULES:
            source = (run_tests.ROOT / f"{name.replace('.', '/')}.py").read_text(encoding="utf-8")
            self.assertNotRegex(source, r"def (?:setUpClass|setUpModule|load_tests)\b", name)

    def test_a_test_that_joins_later_is_dealt_without_being_named(self) -> None:
        tests = [f"m.C.test_{index}" for index in range(10)]
        slow = {"test_3": 5.0, "test_7": 4.0}
        with mock.patch.object(run_tests, "SLOW_TESTS", slow):
            groups = run_tests.split([*tests, "m.New.test_new"], 3)
        self.assertEqual(sorted([*tests, "m.New.test_new"]), sorted(test for group in groups for test in group))
        self.assertEqual(groups[0][0], "m.C.test_3")
        self.assertEqual(len(groups), 3)
        self.assertEqual(run_tests.split(tests[:2], 6), [[tests[0]], [tests[1]]])  # never an empty part, which would run nothing

    def test_a_split_module_that_does_not_load_runs_whole(self) -> None:
        with mock.patch.dict(run_tests.SPLIT_MODULES, {"tools.local_dev.test_no_such_module": 3}):
            self.assertEqual(run_tests.parts_of("tools.local_dev.test_no_such_module"), [("tools.local_dev.test_no_such_module", [])])
        for error in (NameError("x"), SyntaxError("x"), unittest.SkipTest("x")):  # the loader lets these through
            with self.subTest(error=error), mock.patch.object(unittest.TestLoader, "loadTestsFromName", side_effect=error):
                self.assertEqual(run_tests.parts_of("tools.local_dev.test_run_queue"), [("tools.local_dev.test_run_queue", [])])

    def test_the_parts_of_a_module_count_as_one_and_each_must_run_all_its_tests(self) -> None:
        with mock.patch.dict(run_tests.SPLIT_MODULES, {"tools.local_dev.test_menubar": 2}):
            code, text = self.run_main("test_menubar")
            self.assertEqual(code, 0, text)
            self.assertIn("test_menubar[2/2]", text)
            self.assertIn("LOCAL_DEV TESTS PASS: 1/1", text)
        test = run_tests.test_ids("tools.local_dev.test_menubar")[0]
        done = subprocess.CompletedProcess([], 0, "", "Ran 1 test in 0.1s\n\nOK\n")
        with mock.patch.object(subprocess, "run", return_value=done):
            self.assertEqual(run_tests.run_module("m", "python", [test])[0], 0)
            self.assertEqual(run_tests.run_module("m", "python", [test, test])[0], 1)

    def test_no_test_process_reads_the_callers_playing_mode_or_queue_settings(self) -> None:  # ARC-DEV-5658
        read = "from tools.local_dev import run_queue as q; print(q.playing_state(), q.lanes_setting(), q.folder())"
        by_hand = "from tools.local_dev import own_home; own_home.use(); " + read
        with tempfile.TemporaryDirectory() as home, mock.patch.dict(os.environ, {own_home.HOME_ENV: home, run_queue.LANES_ENV: "0"}):
            self.assertTrue(run_queue.set_playing(True, 5.0, "test"))
            try:
                def output(code: str) -> str:
                    return subprocess.run([sys.executable, "-B", "-c", code], cwd=run_tests.ROOT, check=True, capture_output=True, text=True).stdout
                self.assertIn("'playing': True", output(read))  # the state is there to be read
                with mock.patch.object(run_tests, "command_for", return_value=([sys.executable, "-B", "-c", read], run_tests.ROOT)):
                    code, _, batched = run_tests.run_module("m", sys.executable)
                self.assertEqual(code, 0, batched)
                for text in (batched, output(by_hand)):
                    self.assertTrue(text.startswith("None "), text)
                    self.assertNotIn(home, text)
                    self.assertIn("'default')", text)  # not the caller's 0 lanes
                    self.assertFalse(Path(text.split()[-1]).exists(), "the own home is removed")
            finally:
                run_queue.set_playing(False)

    # ARC-DEV-5856: a place for every module, on GitHub or on the Mac
    def test_every_module_has_exactly_one_place(self) -> None:
        names = run_tests.modules()
        self.assertEqual(tooling_places.problems(names), [])
        self.assertEqual(sorted(name for place in tooling_places.PLACES.values() for name in place), names)
        self.assertEqual(set(tooling_places.PLACES), {*tooling_places.GITHUB, tooling_places.MAC})
        self.assertIn("m.new has no place", tooling_places.problems([*names, "m.new"])[0])
        self.assertIn("is no test module", tooling_places.problems(names[1:])[0])
        with mock.patch.dict(tooling_places.PLACES, {tooling_places.MAC: (*tooling_places.PLACES[tooling_places.MAC], names[0])}):
            self.assertEqual(tooling_places.problems(names), [f"{names[0]} is in two places"])

    def test_the_skips_are_counted_whatever_the_callers_colours(self) -> None:
        with mock.patch.dict(os.environ, {"FORCE_COLOR": "1"}):
            output = self.skip_one()
        self.assertEqual(run_tests.skipped(output), 1)

    def skip_one(self) -> str:
        code = "import unittest\nclass T(unittest.TestCase):\n    @unittest.skip('x')\n    def test_a(self): pass\nunittest.main()"
        with mock.patch.object(run_tests, "command_for", return_value=([sys.executable, "-B", "-c", code], run_tests.ROOT)):
            return run_tests.run_module("m", sys.executable)[2]

    def test_no_place_runs_while_a_module_has_none(self) -> None:
        with mock.patch.object(run_tests, "modules", return_value=[*run_tests.modules(), "tools.local_dev.test_new"]), redirect_stderr(io.StringIO()) as said:
            with self.assertRaises(SystemExit) as stopped:
                self.run_main("--on", tooling_places.MAC)
        self.assertEqual(stopped.exception.code, 2)
        self.assertIn("test_new has no place", said.getvalue())

    def test_a_place_runs_its_modules_and_a_skip_without_a_reason_fails(self) -> None:
        output = "Ran 9 tests in 1s\n\nOK (skipped=2)\n"
        with mock.patch.dict(tooling_places.PLACES, {"mac": ("tools.local_dev.test_menubar",)}), mock.patch.object(tooling_places, "problems", return_value=[]), \
                mock.patch.object(run_tests, "run_module", return_value=(0, 0.1, output)):
            code, text = self.run_main("--on", "mac")
            self.assertEqual(code, 1)
            self.assertIn("FAIL tools.local_dev.test_menubar skipped 2 tests, 0 may", text)
            self.assertIn("LOCAL_DEV TESTS FAIL: 0/1", text)
            with mock.patch.dict(tooling_places.SKIPS, {"tools.local_dev.test_menubar": (2, "a reason")}):
                self.assertEqual(self.run_main("--on", "mac")[0], 0)
            with mock.patch.object(run_tests, "modules", return_value=["tools.local_dev.test_menubar"]):
                self.assertEqual(self.run_main("--on", "all")[0], 1)
            self.assertEqual(self.run_main("test_menubar")[0], 0, "a run by hand only shows the count")


if __name__ == "__main__":
    unittest.main()
