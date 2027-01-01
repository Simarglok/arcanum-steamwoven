"""ARC-DEV-5855: which GitHub run counts for a merge (tools/local_dev/github_tests.py), the command that waits for it and the run on the Mac."""
from __future__ import annotations

import argparse
import io
import json
import os
from contextlib import redirect_stdout
from datetime import datetime
from pathlib import Path
import re
import tempfile
import unittest
from unittest import mock

from tools.local_dev import github_compare, github_tests, merge_turn, own_home, root_tests, run_queue, smoke, smoke_history, tooling_places

own_home.use()  # the merge turn and the journal are the test's own
SHA, WANTED = "a" * 40, github_tests.projects("root-tests")


def line(project: str, failed: int = 0, passed: int = 5) -> str:
    return f"2026-12-25T12:00:00Z {'Failed' if failed else 'Passed'}!  - Failed: {failed}, Passed: {passed}, Skipped: 0, Total: 9, Duration: 1 s - {project}.dll (net10.0)"


def ends(check: str, *without: str) -> str:
    """The log of a green tooling or self-test job, without some of its lines."""
    lines = {name: f"ok   {name} 0.1s OK" if name.startswith("tools.") else name for name in github_tests.wanted_results(check)}
    return "\n".join(f"2026-12-25T12:00:00Z {text}" for name, text in lines.items() if name not in without)


NEW = {"docs": "3", "tooling": "3", "tooling-ui": "4", "headless-self-test": "2"}  # check -> its job's number


def job(name: str, number: int, conclusion: str | None = "success", step: str = "Test", sha: str = SHA) -> dict:
    return {"name": name, "id": number, "head_sha": sha, "started_at": "2026-12-25T12:00:00Z", "completed_at": "2026-12-25T12:05:00Z", "status": "completed" if conclusion else "in_progress", "conclusion": conclusion,
            "steps": [{"name": step, "conclusion": conclusion}]}


class Hub:
    """A `gh` and `git` of one commit: its runs, jobs and logs."""

    def __init__(self) -> None:
        self.runs = [self.a_run(7)]
        self.jobs = [job("dotnet", 1), job("dotnet-viewer", 2), job("tooling", 3), job("tooling-ui", 4)]
        self.logs = {"1": "\n".join(map(line, WANTED)), "2": line("Arcanum.TerrainViewer.Tests") + "\n" + ends("headless-self-test"), "3": ends("docs") + "\n" + ends("tooling"), "4": ends("tooling-ui")}
        self.blobs = {"HEAD": "W", "origin/main": "W"}
        self.other: dict[tuple[int, int], list[dict]] = {}  # (run, attempt) -> its jobs, where they are not self.jobs
        self.projects, self.places = WANTED, (github_tests.ROOT / "tools/local_dev/tooling_places.py").read_text()  # what the commit had
        self.body: str | None = None
        self.down = False

    def a_run(self, number: int, **changes) -> dict:
        return {"id": number, "head_sha": SHA, "path": github_tests.WORKFLOW, "status": "completed", "conclusion": "success", "run_attempt": 1,
                "run_started_at": f"2026-12-25T12:00:{number:02}Z", **changes}

    def __call__(self, *command: str) -> str:
        if command[:2] == ("git", "show"):
            return self.places
        if command[:2] == ("git", "ls-tree"):
            return "\n".join(f"tests/{name}/{name}.csproj" for name in (*self.projects, "Arcanum.TerrainViewer.Tests"))
        if command[0] == "git":
            name = command[-1]
            return self.blobs[name.partition(":")[0]] if ":" in name else {"HEAD": SHA, "HEAD^{tree}": "T1"}[name]
        if self.down:
            raise ValueError("no network")
        if command[1] == "pr":
            if self.body is None:
                raise ValueError("no pull request")
            return json.dumps({"body": self.body})
        if command[1] == "repo":
            return "o/r"
        path = command[-1]
        if "/runs?" in path:
            assert f"head_sha={SHA}" in path or "/daily.yml/runs?branch=main&event=schedule" in path
            return json.dumps({"workflow_runs": self.runs})
        if path.endswith("/logs"):
            return self.logs[path.split("/")[-2]]
        number, attempt = path.split("/runs/")[1].split("/")[0], path.split("/attempts/")[1].split("/")[0]
        return json.dumps({"jobs": self.other.get((int(number), int(attempt)), self.jobs)})


class AnswerTests(unittest.TestCase):
    def setUp(self) -> None:
        self.hub = Hub()

    def states(self, tree: str = "T1") -> dict[str, str]:
        github = github_tests.Github(tree, call=self.hub)
        return {check: github.answer(check).state for check in github_tests.JOBS}

    def detail(self, check: str = "root-tests") -> str:
        return github_tests.Github("T1", call=self.hub).answer(check).detail

    def test_the_names_are_the_workflows(self) -> None:
        text = (github_tests.ROOT / github_tests.WORKFLOW).read_text()
        self.assertEqual(set(github_tests.JOBS.values()), set(re.findall(r"^  ([\w-]+):\n    runs-on", text, re.MULTILINE)))
        text += (github_tests.ROOT / github_tests.DAILY).read_text()
        self.assertLessEqual(github_tests.STEPS, set(re.findall(r"- name: (.+)", text)))

    def test_the_daily_jobs_are_the_daily_workflows(self) -> None:  # ARC-DEV-5856
        text = (github_tests.ROOT / github_tests.DAILY).read_text()
        self.assertEqual({github_tests.job_of(check) for check in ("root-tests", "viewer-tests", "daily-macos", "windows-window", "linux-start")}, set(re.findall(r"^  ([\w-]+):\n    runs-on", text, re.MULTILINE)))
        self.assertIn("--on daily-macos\n", text)
        self.assertLessEqual(set(tooling_places.ALSO_DAILY), set(tooling_places.PLACES["mac"]))

    def test_a_finished_green_run_of_exactly_this_commit_counts(self) -> None:
        self.assertEqual(set(self.states().values()), {"ok"})
        self.assertIn(f"{5 * len(WANTED)} tests passed in {len(WANTED)} projects", self.detail())

    def test_no_run_another_commit_another_workflow_and_other_files_do_not_count(self) -> None:
        for runs in ([], [self.hub.a_run(7, head_sha="b" * 40)], [self.hub.a_run(7, path=".github/workflows/other.yml")]):
            self.hub.runs = runs
            self.assertEqual(set(self.states().values()), {"none"}, runs)
        self.hub.runs = [self.hub.a_run(7)]
        self.assertEqual(set(self.states(tree="T2").values()), {"red"}, "an edit that is not committed, whatever the Mac tested")
        self.hub.jobs[0]["head_sha"] = "b" * 40
        self.assertEqual(self.states()["root-tests"], "none")

    def test_running_cancelled_skipped_and_absent_jobs_are_no_answer_and_a_failed_step_of_ours_is_red(self) -> None:
        for conclusion, step, state in ((None, "Test", "none"), ("cancelled", "Test", "none"), ("skipped", "Test", "none"), ("failure", "Test", "red"),
                                        ("failure", "Build", "red"), ("failure", "Set up job", "none"), ("failure", "Install FFmpeg", "none")):
            self.hub.jobs[0] = job("dotnet", 1, conclusion, step)
            self.assertEqual(self.states(), {**dict.fromkeys(github_tests.JOBS, "ok"), "root-tests": state}, (conclusion, step))
        del self.hub.jobs[0]
        self.assertEqual(self.states()["root-tests"], "none")

    def test_a_green_job_without_the_results_of_every_project_is_red(self) -> None:
        for log in ("", "\n".join(map(line, WANTED[1:])), "\n".join([*map(line, WANTED[1:]), line(WANTED[0], passed=0)]),
                    "\n".join([*map(line, WANTED[1:]), line(WANTED[0], failed=1)])):
            self.hub.logs["1"] = log
            self.assertEqual(self.states()["root-tests"], "red")
            self.assertIn(WANTED[0], self.detail())

    def test_the_projects_are_the_folders_under_tests(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            for name in ("Arcanum.New.Tests", "Arcanum.TerrainViewer.Tests", "Shared"):
                (Path(folder) / "tests" / name).mkdir(parents=True)
                (Path(folder) / "tests" / name / f"{name}.csproj").touch()
            self.assertEqual([github_tests.projects(check, Path(folder)) for check in ("root-tests", "viewer-tests", "docs", "tooling")],
                             [("Arcanum.New.Tests",), ("Arcanum.TerrainViewer.Tests",), (), ()])

    def test_a_green_tooling_job_shows_every_module_and_self_test_it_must_run(self) -> None:  # ARC-DEV-5856
        self.assertEqual(sum(len(github_tests.wanted_results(check)) for check in tooling_places.GITHUB) - 2 + len(tooling_places.PLACES["mac"]),
                         sum(map(len, tooling_places.PLACES.values())))
        for check, number in NEW.items():
            for name in (github_tests.wanted_results(check)[0], github_tests.wanted_results(check)[-1]):
                with mock.patch.dict(self.hub.logs, {number: "\n".join([line("Arcanum.TerrainViewer.Tests"), *(ends(other, name) for other in NEW)])}):
                    self.assertEqual(self.states(), {**dict.fromkeys(github_tests.JOBS, "ok"), check: "red"})
                    self.assertIn(name, self.detail(check))
        name = tooling_places.PLACES["tooling"][0]
        self.assertEqual(github_tests.missing_modules(f"ok   {name}[1/2] 1s\nFAIL {name}[2/2] 1s", [name]), [f"{name}: failed"])
        self.assertEqual(github_tests.missing_modules(f"ok   {name}_more 1s", [name]), [f"{name}: did not run"])
        self.assertEqual(github_tests.missing_modules(f"{name}_x and\n{name} blah", [name]), [f"{name}: did not run"])

    def test_an_older_red_run_or_attempt_stands_until_a_newer_one_is_green(self) -> None:
        red = [job("dotnet", 1, "failure"), *self.hub.jobs[1:]]
        for runs, old in (([self.hub.a_run(7, run_attempt=2)], (7, 1)), ([self.hub.a_run(8), self.hub.a_run(7)], (7, 1))):
            self.hub.runs, self.hub.other = runs, {old: red}
            self.hub.jobs[0] = job("dotnet", 1)
            self.assertEqual(self.states()["root-tests"], "ok")
            self.assertIn("name the earlier failure in the PR (GitHub run 7, job dotnet: failed at Test)", self.detail())
            for conclusion in (None, "cancelled"):
                self.hub.jobs[0] = job("dotnet", 1, conclusion)
                self.assertEqual(self.states(), {**dict.fromkeys(github_tests.JOBS, "ok"), "root-tests": "red"}, conclusion)

    def test_a_job_cut_off_at_its_time_limit_is_red(self) -> None:
        self.hub.jobs[0] = {**job("dotnet", 1, "cancelled"), "completed_at": "2026-12-25T12:20:15Z"}
        self.assertEqual(self.states()["root-tests"], "red")

    def test_the_newest_run_decides(self) -> None:
        self.hub.runs = [self.hub.a_run(8, status="in_progress"), self.hub.a_run(7)]
        self.assertEqual(github_tests.read(SHA, self.hub).number, 8)

    def test_another_workflow_file_needs_a_line_in_the_pr(self) -> None:
        self.hub.blobs["origin/main"] = "V"
        for body, state in ((None, "none"), ("It changes the workflow", "none"), ("Workflow-Change:\r\nx", "none"), ("a\r\nWorkflow-Change: ffmpeg\r\n", "ok")):
            self.hub.body = body
            self.assertEqual(self.states()["root-tests"], state, body)
        self.hub.body, self.hub.jobs[0] = None, job("dotnet", 1, "failure")
        self.assertEqual(self.states()["root-tests"], "red", "a red run is red whatever its workflow file")

    def test_an_unreachable_github_is_no_answer(self) -> None:
        self.hub.down = True
        self.assertEqual(set(self.states().values()), {"none"})
        self.assertIn("did not answer", self.detail())
        self.hub.down, self.hub.runs = False, [{}]  # another form of the answer
        self.assertEqual(set(self.states().values()), {"none"})


class DailyTests(unittest.TestCase):  # ARC-DEV-5856
    without: tuple[str, ...] = ()

    def line(self, hub: Hub, hours: float = 1.0) -> str:
        start = datetime.fromisoformat("2026-12-25T12:00:07Z").timestamp()
        hub.jobs, hub.logs["9"] = [*hub.jobs[:2], job("tooling-macos", 9), job("windows-window", 10), job("linux-start", 11)], ends("daily-macos", *self.without)
        hub.logs["10"], hub.logs["11"] = ends("windows-window", *self.without), ends("linux-start")
        return "\n".join(github_tests.daily_lines(hub, lambda: start + hours * 3600))

    def test_the_run_is_held_to_what_its_own_commit_had(self) -> None:  # ARC-DEV-6266: a module that came or moved after the run
        hub, name = Hub(), next(iter(tooling_places.ALSO_DAILY))
        hub.runs = [hub.a_run(7, path=github_tests.DAILY)]
        hub.places = hub.places.replace(f'"{name}"', '"tools.local_dev.test_old_name"')
        hub.projects, hub.logs["1"] = WANTED[1:], "\n".join(map(line, WANTED[1:]))
        self.assertRegex(self.line(hub), rf"(?s)^windows-tests PASS .*macos-tooling-tests FAIL .*test_old_name: did not run$")
        with mock.patch.object(tooling_places, "ALSO_DAILY", {"tools.local_dev.test_old_name": "", **dict(list(tooling_places.ALSO_DAILY.items())[1:])}):  # the run's log
            self.assertRegex(self.line(hub), r"(?s)^windows-tests PASS .*macos-tooling-tests PASS ")
        hub.projects = WANTED
        self.assertRegex(self.line(hub), rf"^windows-tests FAIL .*{re.escape(WANTED[0])}: no test ran")
        hub.places = "ALSO_DAILY = {}"
        self.assertRegex(self.line(hub), r"^windows-tests NONE: .*names nothing for daily-macos")

    def test_the_last_scheduled_run_is_named_with_its_result_and_age(self) -> None:
        hub = Hub()
        hub.runs = [hub.a_run(7, path=github_tests.DAILY)]
        self.assertRegex(self.line(hub), r"^windows-tests PASS commit aaaaaaaaaa 2026-12-25T12:00:07Z: GitHub run 7, job dotnet: ")
        self.assertRegex(self.line(hub), rf"\nmacos-tooling-tests PASS commit aaaaaaaaaa .* job tooling-macos: {len(tooling_places.ALSO_DAILY)} results$")
        by_hand = hub.a_run(8, path=github_tests.DAILY)  # a later run of the same commit, started by hand, takes no result away
        with mock.patch.object(hub, "runs", [*hub.runs, by_hand]), mock.patch.object(hub, "other", {(8, 1): [job("windows-window", 10, "failure", "Check the window")]}):
            self.assertRegex(self.line(hub), r"windows-window PASS .*GitHub run 7, ")
        self.assertEqual(self.line(hub, 48).count("LATE"), 4)
        self.assertRegex(self.line(hub), r"\nwindows-window PASS commit aaaaaaaaaa .* job windows-window: 1 result\n")
        self.assertRegex(self.line(hub), r"\nlinux-start PASS commit aaaaaaaaaa .* job linux-start: 1 result\n")  # ARC-DEV-7039
        with mock.patch.object(self, "without", ("windows_window: PASS",)):
            self.assertIn("windows-window FAIL", self.line(hub))
        with mock.patch.object(self, "without", (next(iter(tooling_places.ALSO_DAILY)),)):
            self.assertRegex(self.line(hub), r"windows-tests PASS(.|\n)*macos-tooling-tests FAIL")
        hub.logs["2"] = ""
        self.assertIn("windows-tests FAIL", self.line(hub))
        hub.jobs[1] = job("dotnet-viewer", 2, None)
        self.assertIn("windows-tests NONE", self.line(hub))

    def test_no_run_and_no_answer_are_said_and_raise_nothing(self) -> None:
        hub = Hub()
        hub.runs = []
        self.assertIn("no scheduled run yet", self.line(hub))
        hub.down = True
        self.assertIn("did not answer", self.line(hub))
        hub.down, hub.runs = False, [hub.a_run(7, path=None)]
        self.assertIn("did not answer", self.line(hub))
        with mock.patch.dict(os.environ, {"PATH": "/nowhere"}):  # no gh
            self.assertIn("did not answer", "".join(github_tests.daily_lines()))


class CallTests(unittest.TestCase):
    def test_a_command_that_never_answers_is_an_error(self) -> None:
        with mock.patch.object(github_compare, "CALL_SECONDS", 0.05), self.assertRaisesRegex(ValueError, "no answer in"):
            github_compare.call("sleep", "5")


class WaitTests(unittest.TestCase):
    def go(self, hub: Hub, then=lambda hub, looks: None, sha: str = SHA) -> tuple[int, str, int]:
        said, self.now, kept = [], 0.0, []

        def sleep(seconds: float) -> None:
            self.now += seconds
            then(hub, len(kept))

        code = github_tests.wait(sha, hub, said.append, sleep, lambda: self.now, lambda: kept.append(1))
        return code, "\n".join(said), len(kept)

    def test_it_waits_for_the_end_and_keeps_the_turn_at_every_look(self) -> None:
        hub = Hub()
        hub.runs = []

        def then(hub: Hub, looks: int) -> None:
            hub.down = looks == 2  # one unanswered question ends nothing
            hub.runs = [hub.a_run(7, status="in_progress" if looks < 5 else "completed")]

        code, text, looks = self.go(hub, then)
        self.assertEqual((code, looks), (0, 6), text)
        self.assertIn("GITHUB-TESTS PASS aaaaaaaaa: https://github.com/o/r/actions/runs/7", text)

    def test_a_failed_job_ends_the_wait_and_shows_the_failing_test(self) -> None:
        hub = Hub()
        hub.runs = [hub.a_run(7, status="in_progress")]
        hub.jobs[0], hub.jobs[1] = job("dotnet", 1, "failure"), job("dotnet-viewer", 2, None)
        hub.logs["1"] = "2026-12-25T12:00:00Z   Failed A_rule [5 ms]\n2026-12-25T12:00:00Z noise"
        code, text, looks = self.go(hub)
        self.assertEqual((code, looks), (1, 1))
        self.assertIn("Failed A_rule [5 ms]", text)
        self.assertNotIn("noise", text)

    def test_a_red_answer_of_an_older_attempt_reads_no_log_of_the_newest(self) -> None:
        hub = Hub()
        hub.runs, hub.other = [hub.a_run(7, run_attempt=2)], {(7, 1): [job("dotnet", 1, "failure"), *hub.jobs[1:]]}
        for newest in ([], [job("dotnet", 1, "cancelled")]):
            hub.jobs[:] = [*newest, job("dotnet-viewer", 2), job("tooling", 3)]
            code, text, _ = self.go(hub)
            self.assertEqual(code, 1)
            self.assertIn("red  root-tests   GitHub run 7, job dotnet: failed at Test", text)

    def test_the_wait_has_an_end(self) -> None:
        hub = Hub()
        hub.runs = []
        code, text, _ = self.go(hub)
        self.assertEqual(code, 1)
        self.assertIn("is it pushed", text)
        self.assertLess(self.now, 300)
        hub.runs = [hub.a_run(7, status="queued")]
        code, text, _ = self.go(hub)
        self.assertEqual(code, 1)
        self.assertIn("smoke root-tests", text)
        hub.down = True
        self.assertIn("did not answer", self.go(hub)[1])


class TurnTests(unittest.TestCase):
    def test_the_wait_keeps_the_turn_of_its_holder_only(self) -> None:
        with tempfile.TemporaryDirectory() as folder, mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(folder) / "home")}):
            os.environ.pop(run_queue.TICKET_ENV, None)
            mine, other = Path(folder) / "mine", Path(folder) / "other"
            mine.mkdir(), other.mkdir()
            self.assertFalse(merge_turn.keep(mine))
            with redirect_stdout(io.StringIO()):
                merge_turn.take(mine)
            self.assertFalse(merge_turn.keep(other))
            state = merge_turn._load()
            state["holder"]["seen"] = state["holder"]["looked"] = 5.0
            merge_turn._save(state)
            self.assertTrue(merge_turn.keep(mine))
            self.assertGreater(merge_turn._load()["holder"]["seen"], 1e9)


class RootTests(unittest.TestCase):
    def test_a_run_is_recorded_and_one_without_a_project_fails(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            log = Path(folder) / "run-7-dotnet.log"
            for names, code, wanted in ((WANTED, 0, 0), (WANTED[1:], 0, 1), (WANTED, 3, 3)):
                log.write_text("\n".join(map(line, names)))
                seen: list[dict] = []

                def runner(kind: str, command: list[str], **kw) -> int:
                    self.assertEqual((kind, kw["label"]), ("dotnet", "root-tests"))
                    kw["log_sink"](log)
                    return code

                with mock.patch.object(smoke_history, "entry_of", side_effect=lambda *a, **k: {"step": a[0], "exit": a[3]}), \
                        mock.patch.object(smoke_history, "append", side_effect=seen.append), redirect_stdout(io.StringIO()):
                    self.assertEqual(root_tests.run(argparse.Namespace(), runner), wanted)
                self.assertEqual(seen, [{"step": "root-tests", "exit": wanted, "custom": False}])

    def test_the_macs_half_and_the_stand_in_must_show_their_modules(self) -> None:  # ARC-DEV-5856
        mac, everything = ends("mac"), "\n".join(map(ends, tooling_places.PLACES))
        strip = lambda text: re.sub(r"^\S+Z ", "", text, flags=re.MULTILINE)  # noqa: E731
        with tempfile.TemporaryDirectory() as folder:
            log = Path(folder) / "run-7-dotnet.log"
            for step, text, good in (("mac-tests", mac, True), ("mac-tests", "", False), ("tooling-tests", everything, True), ("tooling-tests", mac, False)):
                log.write_text(strip(text))
                self.assertEqual(root_tests.complete(log, step) is None, good, step)
        self.assertEqual(root_tests.command("mac-tests")[-2:], ["--on", "mac"])
        self.assertTrue(root_tests.command("tooling-tests")[2].endswith("run_tests.py --on all"), "the skips are judged there too")

    def test_the_targets_are_in_the_parser(self) -> None:
        parser = argparse.ArgumentParser()
        smoke.configure(parser)
        for target in ("github-tests", "root-tests", "mac-tests", "tooling-tests"):
            self.assertEqual(parser.parse_args([target]).target, target)


if __name__ == "__main__":
    unittest.main()
