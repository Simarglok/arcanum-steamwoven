"""ARC-DEV-2225: the parallel runner of the tools/local_dev unit tests."""
from __future__ import annotations

from contextlib import redirect_stdout
import io
import re
import unittest

from tools.local_dev import run_tests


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
                 if path.stem != "run_tests" and path.stem != "viewer_tests"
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
        import os
        from unittest import mock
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


if __name__ == "__main__":
    unittest.main()
