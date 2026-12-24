"""ARC-DEV-5365: `./arcanum smoke data-checks` (tools/local_dev/data_checks.py): the selection, the verdict and the missing data."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import subprocess
import tempfile
import unittest

from tools.local_dev import data_checks, run_queue, smoke

TRX = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
RED = data_checks.Known("DeadEndsRealDataTests.M", re.compile("two cells"), "ARC-WORLD-5416", "2026-12-23")


def trx(results: list[tuple[str, str, str]], error: str = "") -> str:
    """A result file of (class, outcome, message); each class has the one test M."""
    tests = "".join(f'<UnitTest id="{i}"><TestMethod className="{data_checks.NAMESPACE}{name}" name="M" /></UnitTest>'
                    for i, (name, *_) in enumerate(results))
    rows = "".join(f'<UnitTestResult testId="{i}" testName="M" outcome="{outcome}"><Output><ErrorInfo><Message>{message}</Message>'
                   f'</ErrorInfo></Output></UnitTestResult>' for i, (_, outcome, message) in enumerate(results))
    info = f'<RunInfos><RunInfo outcome="Error"><Text>{error}</Text></RunInfo></RunInfos>' if error else ""
    info = f'<ResultSummary outcome="Completed">{info}</ResultSummary>'
    return f'<TestRun xmlns="{TRX}"><Results>{rows}</Results><TestDefinitions>{tests}</TestDefinitions>{info}</TestRun>'


class SelectionTests(unittest.TestCase):
    def test_every_generated_check_and_scenario_file_is_in_exactly_one_part(self) -> None:
        names = data_checks.classes()
        self.assertEqual(names[:3], data_checks.GENERATED)
        self.assertIn("QuestScenarioShroudedHillsRealDataTests", names)
        groups = data_checks.parts(names)
        self.assertEqual(len(groups), data_checks.PARTS)
        self.assertEqual(sorted(name for group in groups for name in group), sorted(names))
        folder = data_checks.REPO / data_checks.PROJECT
        for name in names:
            self.assertRegex((folder / f"{name}.cs").read_text(encoding="utf-8-sig"), rf"\bclass {name}\b")
        self.assertLessEqual(set(data_checks.SECONDS), set(names), "a renamed class leaves no row behind")

    def test_the_parts_are_balanced_by_the_measured_seconds(self) -> None:
        loads = [data_checks.seconds(group) for group in data_checks.parts(data_checks.classes())]
        longest = max(data_checks.SECONDS.values())
        self.assertLessEqual(max(loads), max(longest, 1.05 * sum(loads) / len(loads)), "no part is left to run alone for long")

    def test_the_classes_that_share_a_result_are_in_one_part(self) -> None:
        names = data_checks.classes()
        for row in data_checks.TOGETHER:
            self.assertLessEqual(set(row), set(names), "a renamed class leaves no row behind")
            self.assertEqual(sum(bool(set(row) & set(group)) for group in data_checks.parts(names)), 1)
        self.assertEqual(sorted(sum(data_checks.parts(["DeadEndsRealDataTests", "New"]), [])), ["DeadEndsRealDataTests", "New"],
                         "a row whose other class is not asked for still runs")

    def test_a_new_scenario_file_joins_by_itself(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            tests = Path(folder) / data_checks.PROJECT
            tests.mkdir(parents=True)
            (tests / "QuestScenarioBrandNewRealDataTests.cs").write_text("")
            names = data_checks.classes(Path(folder))
        self.assertEqual(names, (*data_checks.GENERATED, "QuestScenarioBrandNewRealDataTests"))
        self.assertEqual(sorted(sum(data_checks.parts(names), [])), sorted(names))

    def test_the_run_builds_optimized_code_that_keeps_the_debug_assertions(self) -> None:
        self.assertEqual(data_checks.RUN.count(f"-c {data_checks.CONFIGURATION} "), 2, "the build and the test runs use one configuration")
        props = (data_checks.REPO / "Directory.Build.props").read_text(encoding="utf-8")
        group = props.split(f"'$(Configuration)' == '{data_checks.CONFIGURATION}'")[1].split("</PropertyGroup>")[0]
        self.assertIn("<Optimize>true</Optimize>", group)
        self.assertIn(";DEBUG<", group)

    def test_a_filter_does_not_take_a_class_whose_name_starts_the_same(self) -> None:
        self.assertEqual(data_checks.test_filter(["A", "B"]),
                         "FullyQualifiedName~Arcanum.Presentation.Tests.A.|FullyQualifiedName~Arcanum.Presentation.Tests.B.")

    def test_the_callers_switches_are_dropped_and_the_data_is_named(self) -> None:
        command = data_checks.command(Path("/game"), Path("/out"), [["A"]], {"ARC_PINS_WRITE": "1", "HOME": "/h"})
        self.assertEqual(command[:4], ["/usr/bin/env", "-u", "ARC_PINS_WRITE", "DAT_ROOT=/game"])
        self.assertNotIn("HOME", command)

    def test_the_target_is_in_the_parser(self) -> None:
        parser = argparse.ArgumentParser()
        smoke.configure(parser)
        self.assertEqual(parser.parse_args(["data-checks"]).target, "data-checks")


class ScriptTests(unittest.TestCase):
    def test_each_part_leaves_its_exit_and_a_failed_part_fails_the_run(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            fake = Path(folder) / "dotnet"
            fake.write_text('#!/bin/sh\ncase "$*" in *Broken*) echo red; exit 1;; esac\necho "$1"\n')
            fake.chmod(0o755)
            done = subprocess.run(["/bin/sh", "-c", data_checks.RUN, "x", str(fake), folder, "Good", "Broken"], capture_output=True, text=True)
            self.assertEqual(done.returncode, 1)
            self.assertIn("red", done.stdout)
            self.assertEqual([data_checks.part_exit(Path(folder) / f"part{n}.exit") for n in (1, 2, 3)], ["0", "1", "none"])

    def test_a_killed_build_or_test_process_ends_the_script_with_its_signal_after_every_part(self) -> None:
        for killed, wanted in (("build", 137), ("Broken", 137)):
            with self.subTest(killed), tempfile.TemporaryDirectory() as folder:
                fake = Path(folder) / "dotnet"
                fake.write_text(f'#!/bin/sh\ncase "$*" in *{killed}*) kill -9 $$;; *Red*) sleep 0.2; exit 1;; esac\n')
                fake.chmod(0o755)
                done = subprocess.run(["/bin/sh", "-c", data_checks.RUN, "x", str(fake), folder, "Broken", "Red"], capture_output=True, text=True)
                self.assertEqual(done.returncode, wanted)
                if killed == "Broken":
                    self.assertEqual([data_checks.part_exit(Path(folder) / f"part{n}.exit") for n in (1, 2)], ["137", "1"])


class VerdictTests(unittest.TestCase):
    def go(self, change: dict[str, tuple[str, str]] | None = None, *, known=(), is_open=lambda number: True, drop: str = "",
           error: str = "", code: int | None = None, ends: str | None = None, game: bool = True) -> tuple[int, str]:
        """Runs `execute` over fake result files: every class passes but the ones `change` names."""
        change = change or {}
        said: list[str] = []

        def runner(kind, command, **_):
            self.assertEqual(kind, "dotnet")
            at = command.index(data_checks.STEP)
            out = Path(command[at + 2])
            for number, text in enumerate(command[at + 3:], 1):
                names = [name for name in re.findall(r"Tests\.(\w+)\.", text) if name != drop]
                rows = [(name, *change.get(name, ("Passed", ""))) for name in names]
                (out / f"part{number}.trx").write_text(trx(rows, error if number == 1 else ""))
                red = any(outcome == "Failed" for _, outcome, _ in rows)
                if ends != "":
                    (out / f"part{number}.exit").write_text(ends or str(code if code is not None else int(red)))
            return code if code is not None else int(any(outcome == "Failed" for outcome, _ in change.values()))

        with tempfile.TemporaryDirectory() as folder:
            if game:
                (Path(folder) / "modules").mkdir()
                (Path(folder) / "modules" / "Arcanum.dat").write_text("")
            result = data_checks.execute(runner, said.append, {"DAT_ROOT": folder}, is_open, known)
        return result, "\n".join(said)

    def test_green_classes_pass(self) -> None:
        code, text = self.go()
        self.assertEqual(code, data_checks.PASS, text)
        self.assertIn("0 known, 0 findings", text)

    def test_no_installed_game_is_not_a_pass_and_starts_nothing(self) -> None:
        code, text = self.go(game=False)
        self.assertEqual(code, data_checks.NOT_RUN_EXIT)
        self.assertIn("NOT RUN", text)
        self.assertNotIn("PASS", text)

    def test_a_failing_check_fails_the_run_and_names_the_finding(self) -> None:
        code, text = self.go({"DialogWalkRealDataTests": ("Failed", "added: response-blocked 7:3")})
        self.assertEqual(code, data_checks.FAIL)
        self.assertIn("FINDING DialogWalkRealDataTests.M: added: response-blocked 7:3", text)

    def test_a_known_failure_is_named_and_hides_no_other(self) -> None:
        red = {"DeadEndsRealDataTests": ("Failed", "stands two cells off")}
        code, text = self.go(red, known=[RED])
        self.assertEqual(code, data_checks.PASS, text)
        self.assertIn("KNOWN DeadEndsRealDataTests.M: ARC-WORLD-5416", text)
        code, text = self.go({**red, "DialogWalkRealDataTests": ("Failed", "new")}, known=[RED])
        self.assertEqual(code, data_checks.FAIL)
        self.assertIn("FINDING DialogWalkRealDataTests.M: new", text)
        self.assertNotIn("FINDING DeadEnds", text)

    def test_a_known_test_with_another_message_or_a_closed_issue_fails(self) -> None:
        code, text = self.go({"DeadEndsRealDataTests": ("Failed", "null reference")}, known=[RED])
        self.assertEqual(code, data_checks.FAIL)
        self.assertIn("another failure than the known one", text)
        code, text = self.go({"DeadEndsRealDataTests": ("Failed", "two cells")}, known=[RED], is_open=lambda number: False)
        self.assertEqual(code, data_checks.FAIL)
        self.assertIn("#5416 is closed", text)

    def test_an_unreadable_issue_state_is_not_a_known_failure(self) -> None:
        code, text = self.go({"DeadEndsRealDataTests": ("Failed", "two cells")}, known=[RED], is_open=lambda number: None)
        self.assertEqual(code, data_checks.FAIL)
        self.assertIn("the state of #5416 could not be read", text)

    def test_a_part_killed_after_its_results_is_not_hidden_by_a_known_failure(self) -> None:
        red = {name: ("Failed", "two cells") for name in ("DeadEndsRealDataTests",)}
        for ends in ("137", ""):
            code, text = self.go(red, known=[RED], ends=ends)
            self.assertEqual(code, data_checks.FAIL, text)
            self.assertIn(f"exit {ends or 'none'}, its results say 1", text)

    def test_a_known_test_that_passes_asks_for_its_entry_to_be_dropped(self) -> None:
        code, text = self.go(known=[RED])
        self.assertEqual(code, data_checks.PASS)
        self.assertIn("STALE DeadEndsRealDataTests.M passes", text)

    def test_skipped_missing_and_broken_runs_are_not_passes(self) -> None:
        for name, options, part in (("skipped", {"change": {"DeadEndsRealDataTests": ("NotExecuted", "DAT_ROOT")}}, "not checked (NotExecuted)"),
                                    ("missing", {"drop": "DeadEndsRealDataTests"}, "DeadEndsRealDataTests: no result"),
                                    ("aborted", {"error": "Der Testlauf wurde abgebrochen."}, "is not complete"),
                                    ("unexplained", {"code": 1}, "its results say 0")):
            with self.subTest(name):
                code, text = self.go(**options)
                self.assertEqual(code, data_checks.FAIL, text)
                self.assertIn(part, text)

    def test_a_cut_off_run_keeps_its_exit(self) -> None:
        for code, shown in ((run_queue.TIMEOUT_EXIT, run_queue.TIMEOUT_EXIT), (143, 143), (-9, 137), (125, 125)):
            self.assertEqual(self.go(code=code)[0], shown)


class KnownFileTests(unittest.TestCase):
    def test_the_file_is_well_formed_and_names_tests_of_the_run(self) -> None:
        for entry in data_checks.parse_known(json.loads(data_checks.KNOWN.read_text(encoding="utf-8"))):
            name, method = entry.test.split(".")
            self.assertIn(name, data_checks.classes())
            source = (data_checks.REPO / data_checks.PROJECT / f"{name}.cs").read_text(encoding="utf-8-sig")
            self.assertRegex(source, rf"\b{method}\(")

    def test_a_malformed_entry_is_refused(self) -> None:
        good = {"test": "A.B", "symptom": "x", "task": "ARC-DEV-1", "since": "2026-12-23"}
        self.assertEqual(data_checks.parse_known([good])[0].issue, 1)
        for bad in ({**good, "test": "A"}, {**good, "task": "unassigned"}, {**good, "symptom": "("}, {**good, "since": "today"}, {"test": "A.B"}):
            with self.assertRaises(ValueError):
                data_checks.parse_known([bad])


if __name__ == "__main__":
    unittest.main()
