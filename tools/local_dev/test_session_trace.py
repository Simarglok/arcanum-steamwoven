"""ARC-DEV-5901: `./arcanum session-trace` (tools/local_dev/session_trace.py): which commits, what counts as a difference, what is no comparison."""
from __future__ import annotations

import argparse
from pathlib import Path
import subprocess
import tempfile
import unittest

from tools.local_dev import session_trace

A, B = "a" * 64, "b" * 64


def line(test: str, start: str = "created", revision: int = 1, draws: int = 0, state: str = A) -> str:
    return f"session\t{test}\t{start}\t{revision}\t{draws}\t{state}"


def trx(results: dict[str, str], outcome: str = "Completed") -> str:
    """A result file of `dotnet test`: one case of each method "T.A" with its result."""
    tests = "".join(f'<UnitTest name="{n}" id="{n}"><TestMethod className="{n.rsplit(".", 1)[0]}" name="{n.rsplit(".", 1)[1]}"/></UnitTest>' for n in results)
    cases = "".join(f'<UnitTestResult testId="{n}" testName="{n}" outcome="{r}"/>' for n, r in results.items())
    return (f'<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>{cases}</Results>'
            f'<TestDefinitions>{tests}</TestDefinitions><ResultSummary outcome="{outcome}"/></TestRun>')


class SessionTraceTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.git("init", "-q", "-b", "main")
        self.old = self.commit({"global.json": '{"sdk": {"version": "10.0.405"}}', "a.txt": "old"})
        self.main = self.commit({session_trace.RECORDER: "recorder", "a.txt": "main"})
        self.git("update-ref", "refs/remotes/origin/main", self.main)
        self.said: list[str] = []
        self.commands: list[list[str]] = []
        self.sources: dict[str, str] = {}

    def git(self, *arguments: str) -> str:
        identity = ("-c", "user.name=test", "-c", "user.email=test@example.invalid")
        return subprocess.run(["git", "-C", str(self.root), *identity, *arguments], check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, files: dict[str, str]) -> str:
        for name, text in files.items():
            (self.root / name).parent.mkdir(parents=True, exist_ok=True)
            (self.root / name).write_text(text)
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "change")
        return self.git("rev-parse", "HEAD")

    def compare(self, base: list[str], head: list[str], *arguments: str, end: str | None = None, without: str = "", code: int = 0,
                ran: tuple[dict[str, str], dict[str, str]] = ({}, {}), run: str = "Completed", no_results: str = "", empty: str = "", unlisted: str = "") -> int:
        """Compares with the given lines in the trace of the first project; the other projects have one session each. `ran` holds results of
        the first project's tests on each side; every test with a session passes unless it says otherwise."""
        parser = argparse.ArgumentParser()
        session_trace.configure(parser)

        def runner(kind: str, command: list[str], **options) -> int:
            self.assertEqual("dotnet", kind)
            self.commands.append(command)
            work = Path(command[3])
            for side, lines, told in zip(("base", "head"), (base, head), ran):
                self.sources[side] = (work / side / "a.txt").read_text()
                tracked = subprocess.run(["git", "-C", str(work / side), "ls-files", "global.json"], check=True, capture_output=True, text=True).stdout
                self.assertEqual("global.json\n", tracked, "the tests that read the tracked files find them")
                (work / f"trace-{side}").mkdir()
                (work / f"results-{side}").mkdir()
                for number, project in enumerate(session_trace.PROJECTS):
                    written = lines if number == 0 else [line("T.Same")]
                    last = end if end and side == "head" and number == 0 else f"end\t{len(written)}\t{len(written)}"
                    if not (side == "head" and project == without):
                        (work / f"trace-{side}" / f"{project}-1-x.tsv").write_text("\n".join([*written, last]) + "\n")
                    passed = {entry.split("\t")[1].split(" ")[0]: "Passed" for entry in written if "outside" not in entry}
                    if not (side == "head" and project == no_results):
                        listed = {**passed, **(told if number == 0 else {})}
                        if side == "base" and project == empty:
                            listed = {}
                        if side == "base":
                            listed.pop(unlisted, None)
                        text = trx(listed, run if side == "head" and number == 0 else "Completed")
                        (work / f"results-{side}" / f"{project}.trx").write_text(text)
            options["log_sink"](Path("/logs/run-1.log"))
            return code

        self.said.clear()
        return session_trace.compare(parser.parse_args(arguments or ("--base", "HEAD")), self.root, runner, self.said.append)

    def test_a_branch_is_compared_with_its_merge_base_from_git_alone(self) -> None:
        self.git("checkout", "-q", "-b", "task")
        self.commit({"a.txt": "task"})
        (self.root / "a.txt").write_text("an edit without a commit")
        self.assertEqual(0, self.compare([line("T.A")], [line("T.A")], "--head", "HEAD"))
        self.assertEqual({"base": "main", "head": "task"}, self.sources)
        self.assertIn("uncommitted", self.said[0])
        self.assertEqual("session-trace PASS: no difference; 3 sessions of 3 tests on the base, 3 of 3 on the head; the log of the tests: /logs/run-1.log", self.said[-1])
        self.assertFalse(Path(self.commands[0][3]).exists(), "the work folder is removed")

    def test_the_order_of_the_sessions_is_no_difference(self) -> None:
        self.assertEqual(0, self.compare([line("T.A"), line("T.A", state=B)], [line("T.A", state=B), line("T.A")]))

    def test_each_part_of_an_outcome_names_its_test(self) -> None:
        for other in (line("T.A", revision=2), line("T.A", draws=1), line("T.A", state=B), line("T.A", start="restored"), line("T.A") + "\n" + line("T.A")):
            with self.subTest(other=other):
                self.assertEqual(1, self.compare([line("T.A"), line("T.B")], [*other.split("\n"), line("T.B")]))
                text = "\n".join(self.said)
                self.assertIn("changed: Arcanum.Session.Tests: T.A\n", text)
                self.assertNotIn("T.B", text)
                self.assertIn("session-trace FAIL: 1 differences", self.said[-1])

    def test_a_test_that_is_gone_differs_and_a_new_one_is_a_note(self) -> None:
        self.assertEqual(1, self.compare([line("T.A"), line("T.B")], [line("T.A")]))
        self.assertIn("  changed: Arcanum.Session.Tests: T.B", self.said)
        self.assertIn("  result: Arcanum.Session.Tests: T.B", self.said)
        self.assertEqual(0, self.compare([line("T.A")], [line("T.A"), line("T.B")]))
        self.assertIn("note: 1 tests are new in the head: Arcanum.Session.Tests: T.B", self.said)

    def test_a_new_test_without_a_session_is_a_note_too(self) -> None:
        self.assertEqual(0, self.compare([line("T.A")], [line("T.A")], ran=({}, {"T.B": "Passed"})))
        self.assertIn("note: 1 tests are new in the head: Arcanum.Session.Tests: T.B", self.said)

    def test_result_files_that_do_not_tell_what_ran_are_no_comparison(self) -> None:
        self.assertEqual(session_trace.NOT_COMPARED, self.compare([line("T.A")], [line("T.A"), line("T.B")], empty="Arcanum.Session.Tests"))
        self.assertIn("the test results of Arcanum.Session.Tests name no test", self.said[-1])
        self.assertEqual(session_trace.NOT_COMPARED, self.compare([line("T.A"), line("T.C")], [line("T.A"), line("T.C")], unlisted="T.C"))
        self.assertIn("Arcanum.Session.Tests: T.C has a session but no test result", self.said[-1])

    def test_a_test_that_ran_on_the_base_without_a_session_is_not_new(self) -> None:
        for result in ("Failed", "NotExecuted", "Passed"):
            with self.subTest(result=result):
                self.assertEqual(1, self.compare([line("T.A")], [line("T.A"), line("T.B (1)")], ran=({"T.B": result}, {})))
                self.assertIn("  changed: Arcanum.Session.Tests: T.B (1)", self.said)
        self.assertEqual(1, self.compare([line("T.A")], [line("T.A"), line("(outside a test)")]))
        self.assertIn("  changed: Arcanum.Session.Tests: (outside a test)", self.said)

    def test_a_result_that_differs_is_a_difference_without_any_session(self) -> None:
        same = [line("T.A")]
        self.assertEqual(1, self.compare(same, same, ran=({"T.B": "Passed"}, {"T.B": "Failed"})))
        self.assertIn("  result: Arcanum.Session.Tests: T.B", self.said)
        self.assertIn("note: 1 tests failed on the head: Arcanum.Session.Tests: T.B", self.said)
        self.assertEqual(1, self.compare(same, same, ran=({"T.B": "Passed"}, {})))

    def test_a_long_report_is_cut_and_still_names_every_test(self) -> None:
        tests = [f"T.M{n:03}" for n in range(session_trace.SHOWN_LINES)]
        self.assertEqual(1, self.compare([line(t) for t in tests], [line(t, state=B) for t in tests]))
        self.assertLess(len(self.said), session_trace.SHOWN_LINES + 5)
        for test in tests:
            self.assertIn(test, "\n".join(self.said))

    def test_a_missing_or_incomplete_trace_is_no_comparison(self) -> None:
        same = [line("T.A")]
        for options in ({"without": "Arcanum.World.Tests"}, {"end": "end\t2\t1"}, {"end": line("T.A")},
                        {"no_results": "Arcanum.World.Tests"}, {"run": "Aborted"}):
            with self.subTest(**options):
                self.assertEqual(session_trace.NOT_COMPARED, self.compare(same, same, code=1, **options))
                self.assertIn("NOT COMPARED", self.said[-1])

    def test_a_project_without_sessions_on_both_sides_is_no_comparison(self) -> None:
        self.assertEqual(session_trace.NOT_COMPARED, self.compare([], []))
        self.assertIn("no session was recorded", self.said[-1])

    def test_a_session_without_an_outcome_is_no_comparison_even_when_both_sides_have_it(self) -> None:
        for state in ("capture failed: ObjectDisposedException", "encode failed: ArgumentException", "collected"):
            with self.subTest(state=state):
                lines = [line("T.A", state=state)]
                self.assertEqual(session_trace.NOT_COMPARED, self.compare(lines, lines))
                self.assertIn(f"T.A has no outcome to compare: {state}", self.said[-1])

    def test_the_one_session_the_recorder_does_not_hold_is_known_by_name(self) -> None:
        project, name = session_trace.NOT_HELD.split(": ")
        self.assertIn(f'"{name}"', (session_trace.ROOT / session_trace.RECORDER).read_text(encoding="utf-8"))
        folder = self.root / "trace"
        folder.mkdir()
        for each in session_trace.PROJECTS:
            text = line(name if each == project else "T.A", state="collected" if each == project else A)
            (folder / f"{each}-1-x.tsv").write_text(f"{text}\nend\t1\t1\n")
        self.assertEqual(3, session_trace.read(folder)[1])

    def test_tests_that_fail_on_both_sides_are_named(self) -> None:
        self.assertEqual(0, self.compare([line("T.A")], [line("T.A")], ran=({"T.B": "Failed"}, {"T.B": "Failed"})))
        self.assertIn("note: 1 tests failed on the base: Arcanum.Session.Tests: T.B", self.said)

    def test_a_commit_without_the_recorder_and_a_branch_without_commits_are_refused(self) -> None:
        with self.assertRaisesRegex(ValueError, "older than the session trace"):
            self.compare([], [], "--base", self.old)
        with self.assertRaisesRegex(ValueError, "no commit of its own"):
            self.compare([], [], "--head", "HEAD")

    def test_the_projects_and_the_variable_are_those_of_the_tests(self) -> None:
        source = (session_trace.ROOT / session_trace.RECORDER).read_text(encoding="utf-8")
        self.assertIn(f'Variable = "{session_trace.VARIABLE}"', source)
        self.assertIn(f'OutsideTests = "{session_trace.OUTSIDE}"', source)
        for project in session_trace.PROJECTS:
            self.assertTrue((session_trace.ROOT / "tests" / project / f"{project}.csproj").is_file())


if __name__ == "__main__":
    unittest.main()
