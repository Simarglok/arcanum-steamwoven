"""ARC-DEV-5365: `./arcanum smoke data-checks` (tools/local_dev/data_checks.py): the selection, the verdict and the missing data."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from tools.local_dev import data_checks, launch, run_queue, smoke

TRX = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
RED = data_checks.Known("DeadEndsRealDataTests.M", re.compile("two cells"), "ARC-WORLD-5416", "2026-12-23")


def trx(results: list[tuple[str, str, str]], error: str = "", ran: int = 10) -> str:
    """A result file of (class, outcome, message); each class has the one test M."""
    tests = "".join(f'<UnitTest id="{i}"><TestMethod className="{data_checks.NAMESPACE}{name}" name="M" /></UnitTest>'
                    for i, (name, *_) in enumerate(results))
    rows = "".join(f'<UnitTestResult testId="{i}" testName="M" outcome="{outcome}" duration="00:00:06.5000000"><Output><ErrorInfo><Message>{message}</Message>'
                   f'</ErrorInfo></Output></UnitTestResult>' for i, (_, outcome, message) in enumerate(results))
    info = f'<RunInfos><RunInfo outcome="Error"><Text>{error}</Text></RunInfo></RunInfos>' if error else ""
    info = f'<ResultSummary outcome="Completed">{info}</ResultSummary>'
    times = f'<Times start="2026-12-25T12:00:00.1234567+03:00" finish="2026-12-25T12:{ran // 60:02}:{ran % 60:02}.1234567+03:00" />'
    return f'<TestRun xmlns="{TRX}">{times}<Results>{rows}</Results><TestDefinitions>{tests}</TestDefinitions>{info}</TestRun>'


class HostErrorTests(unittest.TestCase):
    def test_the_errors_the_session_caught_are_listed_by_place_from_the_tests_output(self) -> None:
        def line(item: int, hook: str = "DropScript") -> str:
            return f"ARC-DEV-5903 host-error hook={hook} in=Ask error=InvalidOperationException at=Host.Drop message=no row of {item}"
        text = trx([("A", "Passed", ""), ("B", "Passed", "")])
        for output in (f"x\n{line(1)}\n{line(2)}", line(3, "DyingScript")):
            text = text.replace("<Output><ErrorInfo>", f"<Output><StdOut>{output}</StdOut><ErrorInfo >", 1)
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "part1.trx"
            path.write_text(text)
            self.assertEqual(data_checks.host_errors([path, Path(folder) / "part2.trx"]), [
                "HOST-ERROR x2 in 1 tests (M): hook=DropScript in=Ask error=InvalidOperationException at=Host.Drop message=no row of 1",
                "HOST-ERROR x1 in 1 tests (M): hook=DyingScript in=Ask error=InvalidOperationException at=Host.Drop message=no row of 3"])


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
        command = data_checks.command(Path("/game"), Path("/out"), [[data_checks.Job("P", ("A",), "F")]], {"ARC_PINS_WRITE": "1", "HOME": "/h"})
        self.assertEqual(command[:4], ["/usr/bin/env", "-u", "ARC_PINS_WRITE", "DAT_ROOT=/game"])
        self.assertNotIn("HOME", command)
        self.assertIn("ARC_AREA_RESOURCE2=/game/arcanum2.dat", command)
        self.assertEqual(command[-1], "1 P F")

    def test_the_target_is_in_the_parser(self) -> None:
        parser = argparse.ArgumentParser()
        smoke.configure(parser)
        self.assertEqual(parser.parse_args(["data-checks"]).target, "data-checks")


class AreaTests(unittest.TestCase):
    """ARC-DEV-5620: the tests of the ARC_AREA_* inputs."""
    def test_the_inputs_are_the_launchers_roles(self) -> None:
        self.assertEqual(set(data_checks.AREA_INPUTS), set(launch.GAME_ROLES), "a new launcher input gets its variable")
        values, _ = data_checks.area_environment(Path("/game"))
        self.assertEqual((values["ARC_AREA_RESOURCE1"], values["ARC_AREA_RESOURCE2"]), ("/game/arcanum1.dat", "/game/arcanum2.dat"))

    def test_every_area_input_a_test_reads_is_set_or_named_as_missing(self) -> None:
        # The stage list is the smoke's own variable, no input.
        known = {*data_checks.AREA_INPUTS.values(), data_checks.AREA_SWITCH, smoke.STAGES_ENV}
        for path in (data_checks.REPO / "tests").glob("Arcanum.*.Tests/**/*.cs"):
            if "obj" in path.parts:
                continue
            for name in set(re.findall(r'"(ARC_(?:AREA|CAVE)_\w+)"', path.read_text(encoding="utf-8-sig"))) - known:
                self.assertTrue(any(name in reason for reason in data_checks.NO_INPUT.values()), f"{path.name} reads {name}, which no run sets")

    def test_the_classes_join_by_the_variable_they_read(self) -> None:
        jobs = {job.project: job for job in data_checks.area_jobs()}
        self.assertEqual(set(jobs), {f"tests/Arcanum.{name}.Tests" for name in ("Data", "Presentation", "Session", "World")})
        self.assertIn("VirgilFollowOriginalTests", jobs["tests/Arcanum.World.Tests"].classes)
        for job in jobs.values():
            self.assertNotRegex(job.filter, r"\s", "the script splits a line at its spaces")
        for test in data_checks.NO_INPUT:
            name, method = test.split(".")
            source = next((data_checks.REPO / "tests").glob(f"Arcanum.*.Tests/**/{name}.cs")).read_text(encoding="utf-8-sig")
            self.assertRegex(source, rf"\b{method}\(")

    def test_the_command_can_run_them_alone(self) -> None:
        with patch.object(data_checks, "execute", return_value=0) as execute:
            data_checks.main(["--area"])
        execute.assert_called_once_with(area_only=True)


class ScriptTests(unittest.TestCase):
    def test_each_part_leaves_its_exit_and_a_failed_part_fails_the_run(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            fake = Path(folder) / "dotnet"
            fake.write_text('#!/bin/sh\ncase "$*" in *Broken*) echo red; exit 1;; esac\necho "$1"\n')
            fake.chmod(0o755)
            done = subprocess.run(["/bin/sh", "-c", data_checks.RUN, "x", str(fake), folder, "1 P Good\n2 P Broken", "3 Q Good"], capture_output=True, text=True)
            self.assertEqual(done.returncode, 1)
            self.assertIn("red", done.stdout)
            self.assertEqual([data_checks.part_exit(Path(folder) / f"part{n}.exit") for n in (1, 2, 3, 4)], ["0", "1", "0", "none"])

    def test_a_killed_build_or_test_process_ends_the_script_with_its_signal_after_every_part(self) -> None:
        for killed, wanted in (("build", 137), ("Broken", 137)):
            with self.subTest(killed), tempfile.TemporaryDirectory() as folder:
                fake = Path(folder) / "dotnet"
                fake.write_text(f'#!/bin/sh\ncase "$*" in *{killed}*) kill -9 $$;; *Red*) sleep 0.2; exit 1;; esac\n')
                fake.chmod(0o755)
                done = subprocess.run(["/bin/sh", "-c", data_checks.RUN, "x", str(fake), folder, "1 P Broken", "2 P Red"], capture_output=True, text=True)
                self.assertEqual(done.returncode, wanted)
                if killed == "Broken":
                    self.assertEqual([data_checks.part_exit(Path(folder) / f"part{n}.exit") for n in (1, 2)], ["137", "1"])


class VerdictTests(unittest.TestCase):
    def go(self, change: dict[str, tuple[str, str]] | None = None, *, known=(), is_open=lambda number: True, drop: str = "",
           error: str = "", code: int | None = None, ends: str | None = None, game: bool = True,
           area: bool = False, lacks: str = "", ran: tuple[int, ...] = ()) -> tuple[int, str]:
        """Runs `execute` over fake result files: every class passes but the ones `change` names."""
        change = change or {}
        said: list[str] = []

        def runner(kind, command, **_):
            self.assertEqual(kind, "dotnet")
            at = command.index(data_checks.STEP)
            out = Path(command[at + 2])
            for line in "\n".join(command[at + 3:]).split("\n"):
                number, _, text = line.split(" ")
                names = [name for name in re.findall(r"FullyQualifiedName~[\w.]*?\.?(\w+)\.(?=[|)]|$)", text) if name != drop]
                rows = [(name, *change.get(name, ("Passed", ""))) for name in names]
                (out / f"part{number}.trx").write_text(trx(rows, error if number == "1" else "", dict(enumerate(ran, 1)).get(int(number), 10)))
                red = any(outcome == "Failed" for _, outcome, _ in rows)
                if ends != "":
                    (out / f"part{number}.exit").write_text(ends or str(code if code is not None else int(red)))
            return code if code is not None else int(any(outcome == "Failed" for outcome, _ in change.values()))

        with tempfile.TemporaryDirectory() as folder:
            if game:
                for role, (relative, *_) in launch.GAME_ROLES.items():
                    if role != lacks:
                        path = Path(folder) / relative
                        path.parent.mkdir(parents=True, exist_ok=True)
                        path.mkdir(exist_ok=True) if role in ("prototypes", "gameRoot") else path.write_text("")
            result = data_checks.execute(runner, said.append, {"DAT_ROOT": folder}, is_open, known, area)
        return result, "\n".join(said)

    def test_green_classes_pass(self) -> None:
        code, text = self.go()
        self.assertEqual(code, data_checks.PASS, text)
        self.assertIn("0 known, 0 skipped, 0 findings", text)

    def test_the_run_prints_the_seconds_of_its_parts_and_asks_for_new_rows_only_when_they_are_unbalanced(self) -> None:
        code, text = self.go(ran=(100, 110, 150, 900))
        self.assertEqual(code, data_checks.PASS, text)
        self.assertIn("the parts took 100, 110, 150 s", text)
        self.assertNotIn("UNBALANCED", text)
        code, text = self.go(ran=(74, 168, 153))
        self.assertEqual(code, data_checks.PASS, "the balance is no verdict: " + text)
        self.assertRegex(text, r"UNBALANCED: .*update SECONDS in data_checks.py.*DialogWalkRealDataTests 6")
        self.assertNotIn("the parts took", self.go(area=True)[1])
        self.assertNotIn("the parts took", self.go(ran=(5, 168, 153), error="aborted")[1], "a cut-off part gives no rows")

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

    def test_a_test_without_an_input_is_counted_and_named(self) -> None:
        with patch.object(data_checks, "NO_INPUT", {"AreaOriginalTests.M": "a private manifest"}):
            code, text = self.go({"AreaOriginalTests": ("NotExecuted", "required")}, area=True)
        self.assertEqual(code, data_checks.PASS, text)
        self.assertIn("SKIPPED AreaOriginalTests.M: needs a private manifest", text)
        self.assertIn("1 skipped, 0 findings", text)
        code, text = self.go({"VirgilFollowOriginalTests": ("NotExecuted", "ARC_AREA_ORIGINAL")}, area=True)
        self.assertEqual(code, data_checks.FAIL)
        self.assertIn("FINDING VirgilFollowOriginalTests.M: not checked (NotExecuted): ARC_AREA_ORIGINAL", text)

    def test_an_input_the_installation_lacks_is_a_finding(self) -> None:
        code, text = self.go(area=True, lacks="caveMobile")
        self.assertEqual(code, data_checks.FAIL)
        self.assertIn("FINDING the installed game has no ARC_CAVE_MOBILE", text)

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
