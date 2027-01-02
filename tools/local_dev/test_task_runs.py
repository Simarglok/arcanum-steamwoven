"""ARC-DEV-7088: the list of the runs each task still needs (tools/local_dev/task_runs.py), with made-up worktrees of a real git repository."""
from __future__ import annotations

from dataclasses import replace
import json
import os
from pathlib import Path
import subprocess
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from tools.local_dev import data_checks, github_tests, root_tests, run_queue, smoke_history, smoke_verify, smoke_zones, task_runs, task_runs_probe

NOW = 1_000_000.0


def answer(*states: str, checks: dict | None = None) -> dict:
    return {"files": 3, "docsOnly": False, "runs": [{"name": f"stages-{index}", "state": state, "seconds": 60.0} for index, state in enumerate(states)],
            "checks": checks or {github_tests.ROOT_TESTS: "todo", github_tests.DOCS: "todo"}}


class ListTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(os.path.realpath(temp.name))
        env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.base / "home"), "GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_SYSTEM": os.devnull,
                                      **{f"GIT_{who}_{what}": "t@example.org" for who in ("AUTHOR", "COMMITTER") for what in ("NAME", "EMAIL")}})
        env.start()
        self.addCleanup(env.stop)
        self.root = self.base / "main"
        self.git(self.base, "init", "-q", "-b", "main", str(self.root))
        self.commit(self.root, "start")
        self.git(self.root, "update-ref", task_runs.MAIN, "HEAD")
        self.answers: dict[str, dict | Exception] = {}
        self.asked: list[tuple[str, ...]] = []
        self.issues: dict[str, dict] = {}
        self.tickets: list[dict] = []
        self.entries: list[dict] = []
        self.turn: dict = {"holder": None, "waiting": []}
        self.cards: dict[str, str] = {}
        self.sources = task_runs.Sources(
            root=self.root, ask=self.ask, issue=lambda code: self.issues.get(code) or {"title": f"{code}: title of {code}", "state": "OPEN", "labels": []},
            cards=lambda: self.cards, tickets=lambda: self.tickets, turn=lambda: self.turn, entries=lambda: self.entries)

    @staticmethod
    def git(where: Path, *arguments: str) -> str:
        return subprocess.run(("git", "-C", str(where), *arguments), check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, where: Path, name: str) -> None:
        (where / name).write_text(name)
        self.git(where, "add", name)
        self.git(where, "commit", "-qm", name)

    def lane(self, folder: str, branch: str, *states: str, base: str = "main", commit: bool = True) -> str:
        where = self.base / folder
        self.git(self.root, "worktree", "add", "-q", "-b", branch, str(where), base)
        if commit:
            self.commit(where, f"file-{folder}")
        self.answers[str(where)] = answer(*states)
        return str(where)

    def ask(self, tree: str, *arguments: str) -> dict:
        self.asked.append((Path(tree).name, *arguments))
        value = self.answers[tree]
        if isinstance(value, Exception):
            raise value
        if arguments:
            return {name: "passed" for name in value["checks"] if name not in arguments[1:]}
        return value

    def collect(self, before: dict | None = None, now: float = NOW) -> dict:
        return task_runs.collect(before or {}, self.sources, now)

    def texts(self, before: dict | None = None) -> list[str]:
        return [line["text"] for line in self.collect(before)["lines"]]

    def ticket(self, tree: str, label: str, started: float | None = None) -> dict:
        return {"checkout": tree, "cwd": tree, "label": label, "startedAt": started, "enqueuedAt": NOW - 5}

    def test_the_counts_the_time_and_the_sum(self) -> None:
        one = self.lane("one", "ARC-DEV-1-one", "passed", "passed", "again", "failed", "todo", "todo", "todo")
        self.lane("two", "arc-dev-2-two", "todo")
        self.tickets = [self.ticket(one, "smoke stages-4", NOW - 20), self.ticket(one, "smoke stages-5"), self.ticket(one, "smoke build", NOW)]
        self.answers[one]["runs"][6]["stages"] = list("abcde")
        self.entries = [{"step": "stages-6", "asked": list("abcdef"), "exit": 0, "ranSeconds": 200.0, "checkout": "other", "seq": 1},
                        {"step": "stages-6", "asked": ["a"], "exit": 0, "ranSeconds": 20.0, "checkout": "other", "seq": 2},  # a run of --missing
                        {"step": "stages-6", "asked": list("abcde"), "exit": 1, "ranSeconds": 900.0, "checkout": "other", "seq": 3}]
        value = self.collect()
        # again 60, failed 60, running 60-20, waiting 60, to come 200 as it last took
        self.assertEqual(value["lines"][0]["text"], "ARC-DEV-1  title of ARC-DEV-1  ·  writing  ·  2 of 7 passed, 1 running, 1 waiting, 1 failed, 1 to repeat, "
                                                    "1 to come  ·  7m left  ·  GitHub 2 of 2")
        self.assertIn("running: stages-4", value["lines"][0]["tip"])
        self.assertIn("0 of 1 passed, 1 to come  ·  1m left", value["lines"][1]["text"])
        self.assertEqual(value["header"], "Tasks: 2  ·  runs left for the Mac: 8m, one after another")

    def test_who_is_a_task(self) -> None:
        self.lane("none-asked", "ARC-DEV-3-x", "todo")
        self.lane("prefixed", "Simarglok/ARC-DEV-4-x", "todo")
        self.lane("reader", "Simarglok/arc-dev-3-astra", "todo")
        self.lane("arc-dev-3-review", "Simarglok/arc-dev-3-review", "todo")
        self.lane("other", "feature", "todo")
        untouched = self.lane("untouched", "ARC-DEV-5-x", commit=False)
        self.answers[untouched]["files"] = 0
        done, parked, closed = (self.lane(f"w{number}", f"ARC-DEV-{number}-x", "todo") for number in (6, 7, 8))
        self.cards[done] = "completed"
        self.issues["ARC-DEV-7"] = {"title": "t", "state": "OPEN", "labels": ["status:blocked"]}
        self.issues["ARC-DEV-8"] = {"title": "t", "state": "CLOSED", "labels": []}
        self.assertEqual([task["code"] for task in self.collect()["tasks"]], ["ARC-DEV-3", "ARC-DEV-4"])
        self.assertFalse({Path(parked).name, Path(closed).name, Path(done).name} & {name for name, *_ in self.asked})

    def test_the_stage(self) -> None:
        one, two, three, four = (self.lane(f"w{number}", f"ARC-DEV-{number}-x", "todo") for number in (1, 2, 3, 4))
        self.lane("arc-dev-1-review", "Simarglok/arc-dev-1-review", base="ARC-DEV-1-x", commit=False)
        self.cards[two] = "in-review"
        self.turn = {"holder": {"checkout": four}, "waiting": [{"checkout": "/gone"}, {"checkout": three}]}
        self.assertEqual([(task["code"][-1], task["stage"]) for task in self.collect()["tasks"]],
                         [("4", "final checks"), ("3", "waiting for the merge turn, place 2"), ("1", "review"), ("2", "review")])
        self.commit(Path(one), "more")  # the review read an older commit
        self.assertEqual(next(task["stage"] for task in self.collect()["tasks"] if task["code"] == "ARC-DEV-1"), "writing")

    def test_a_member_of_a_train_needs_no_runs_of_its_own(self) -> None:
        self.lane("member", "ARC-DEV-1-member", "todo", "todo")
        train = self.lane("train", "ARC-DEV-2-x-train", "todo")
        needs = self.lane("needs", "ARC-DEV-3-needs-it", "todo")  # merged the member because it needs it, and is still written
        for where in (train, needs):
            self.git(Path(where), "merge", "-q", "--no-ff", "-m", "join", "ARC-DEV-1-member")
        later = self.lane("later", "ARC-DEV-4-later", "todo", base="ARC-DEV-2-x-train")  # only starts from the train
        self.cards[later] = "in-review"
        value = self.collect()
        self.assertEqual({task["code"][-1]: task["with"] for task in value["tasks"]}, {"1": "ARC-DEV-2", "2": "", "3": "", "4": ""})
        self.assertEqual([line["text"].split("  ·  ")[0].split("  title")[0] for line in value["lines"]], ["ARC-DEV-4", "ARC-DEV-2", "        ARC-DEV-1", "ARC-DEV-3"])
        self.assertEqual(value["lines"][2]["text"], "        ARC-DEV-1  title of ARC-DEV-1  ·  ready, merges with it")
        self.assertIn("3m, one after another", value["header"])  # one run each of 2, 3 and 4: the two of the member are not added
        (self.base / "member" / "file-member").write_text("edited")
        self.assertTrue(self.collect()["lines"][2]["text"].endswith("writing, merges with it"))

    def test_the_total_counts_a_train_once(self) -> None:
        for number in (1, 2, 3):
            self.lane(f"w{number}", f"ARC-DEV-{number}-x", *["todo"] * 10)
        train = Path(self.lane("train", "ARC-DEV-4-x-train", *["todo"] * 5))
        last = Path(self.lane("last", "ARC-DEV-5-x-train", *["todo"] * 7))
        for where, names in ((train, (1, 2)), (last, (3,))):
            for number in names:
                self.git(where, "merge", "-q", "--no-ff", "-m", "join", f"ARC-DEV-{number}-x")
        value = self.collect()
        self.assertIn("12m, one after another", value["header"])
        self.assertEqual([task["code"][-1] for task in value["tasks"]], list("41253"))
        self.git(last, "merge", "-q", "--no-ff", "-m", "join", "ARC-DEV-4-x-train")  # a train that rides with another one
        value = self.collect()
        self.assertIn("7m, one after another", value["header"])
        self.assertEqual([(task["code"][-1], task["with"][-1:]) for task in value["tasks"]], [("5", ""), ("1", "5"), ("2", "5"), ("3", "5"), ("4", "5")])

    def test_who_stands_in_the_merge_line_is_no_member(self) -> None:
        first = self.lane("first", "ARC-DEV-1-x", "todo")
        second = Path(self.lane("second", "ARC-DEV-2-needs-it", "todo"))
        self.git(second, "merge", "-q", "--no-ff", "-m", "needs it", "ARC-DEV-1-x")
        self.cards[str(second)] = "in-review"
        self.turn["holder"] = {"checkout": first}
        value = self.collect()
        self.assertIn("final checks  ·  0 of 1 passed", value["lines"][0]["text"])
        self.assertIn("2m, one after another", value["header"])

    def test_two_that_have_merged_each_other_end_the_search(self) -> None:
        for number, other in ((1, 2), (2, 1)):
            self.lane(f"old{number}", f"ARC-DEV-{number}-old", "todo")
        for number, other in ((1, 2), (2, 1)):
            self.git(Path(self.lane(f"train{number}", f"ARC-DEV-{number}-x-train", "todo")), "merge", "-q", "--no-ff", "-m", "join", f"ARC-DEV-{other}-old")
        self.entries = [{"checkout": f"old{number}", "seq": number} for number in (1, 2)]  # the old worktrees are the ones that count
        self.assertEqual([(task["code"][-1], task["with"][-1:]) for task in self.collect()["tasks"]], [("1", ""), ("2", "1")])
        tasks = [{"code": code, "with": above, "path": code, "stage": ""} for code, above in (("c", "a"), ("a", "b"), ("b", "a"))]
        self.assertEqual([task["code"] for task in task_runs.below_joiners(tasks, {})], ["a", "c", "b"])

    def test_a_task_about_reviews_is_a_task(self) -> None:
        self.lane("ARC-DEV-9-review-model", "ARC-DEV-9-review-model", "todo")
        self.lane("ARC-DEV-9-review-model-review-round-2", "arc-dev-9-review-model-review-round-2", "todo")
        self.assertEqual([Path(task["path"]).name for task in self.collect()["tasks"]], ["ARC-DEV-9-review-model"])
        self.lane("preview", "ARC-DEV-8-item-preview", "todo")
        self.assertEqual(len(self.collect()["tasks"]), 2)

    def test_the_runs_of_the_mac_do_not_wait_for_github(self) -> None:
        self.lane("one", "ARC-DEV-1-x", "todo")
        value = self.collect()
        self.assertIn("GitHub 2 of 2", value["lines"][0]["text"])
        self.commit(self.base / "one", "more")  # GitHub's answer is of the older head
        self.answers[str(self.base / "one")] = answer("passed")
        self.entries = [{"checkout": "one", "seq": 5}]
        self.asked.clear()
        seen: list = []
        later = NOW + task_runs.ISSUE_SECONDS + 1
        self.sources = replace(self.sources, issue=lambda code: self.asked.append((code,)) or {"title": "new", "state": "OPEN", "labels": []})
        task_runs.collect(value, self.sources, later,
                          lambda early: seen.append((early["lines"][0]["text"], list(self.asked))))
        self.assertEqual(len(seen), 1)
        self.assertIn("1 of 1 passed", seen[0][0])
        self.assertIn("GitHub 0 of 2", seen[0][0])
        self.assertEqual(seen[0][1], [("one",)])  # neither the issue nor the checks were asked before
        self.assertEqual(set(self.asked), {("one",), ("ARC-DEV-1",), ("one", "github")})

    def test_a_run_of_one_configuration_leaves_its_name_out(self) -> None:
        runs = [{"name": "stages-main", "others": ["stages"], "state": "passed", "seconds": 9.0}, {"name": "stages-town", "others": ["stages"], "state": "todo", "seconds": 9.0},
                {"name": "stages-town-perf", "others": ["stages-perf"], "state": "again", "seconds": 9.0}]
        found = task_runs.with_queue(runs, [{"label": "smoke stages"}, {"label": "smoke stages-perf", "startedAt": NOW}, {"label": "smoke stages-other"}], NOW)
        self.assertEqual([run["state"] for run in found], ["passed", "waiting", "running"])

    def test_the_mark_of_a_group(self) -> None:
        one = self.lane("one", "ARC-DEV-1-x", "todo")
        task_runs.set_mark(True, one)
        self.assertEqual(self.texts()[0], "ARC-DEV-1  title of ARC-DEV-1  ·  writing, merges with its group")
        self.turn["waiting"] = [{"checkout": one}]  # who waits for the turn merges by itself
        self.assertIn("0 of 1 passed", self.texts()[0])
        self.turn["waiting"] = []
        task_runs.set_mark(False, one)
        self.assertIn("0 of 1 passed", self.texts()[0])

    def test_an_answer_is_kept_until_the_files_main_or_the_journal_change(self) -> None:
        one = Path(self.lane("one", "ARC-DEV-1-x", "todo"))
        value = self.collect()
        self.assertEqual(self.asked, [("one",), ("one", "github")])
        value = self.collect(value)
        self.assertEqual(len(self.asked), 2)
        changes = (lambda: (one / "file-one").write_text("edited"), lambda: (one / "file-one").write_text("edited again"), lambda: (one / "new").write_text("x"),
                   lambda: self.commit(one, "second"), lambda: self.entries.append({"checkout": "one", "seq": 9}))
        for number, change in enumerate(changes, 1):
            change()
            value = self.collect(value)
            self.assertEqual(self.asked.count(("one",)), 1 + number)
        self.commit(self.root, "main-moves")
        self.git(self.root, "update-ref", task_runs.MAIN, "HEAD")
        self.collect(value)
        self.assertEqual(self.asked.count(("one",)), 2 + len(changes))

    def test_github_is_asked_again_only_for_what_has_not_passed_and_after_a_while(self) -> None:
        one = self.lane("one", "ARC-DEV-1-x", "todo")
        replies = [{"root-tests": "failed", "docs": "passed"}, {"root-tests": "passed"}]

        def ask(tree: str, *arguments: str) -> dict:
            self.asked.append(arguments)
            return replies.pop(0) if arguments else self.answers[one]
        self.sources = replace(self.sources, ask=ask)
        value = self.collect()
        self.assertIn("GitHub 1 of 2, 1 failed", value["lines"][0]["text"])
        value = self.collect(value, NOW + 10)
        value = self.collect(value, NOW + task_runs.GITHUB_AGAIN_SECONDS + 1)
        self.assertEqual(self.asked, [(), ("github",), ("github", "docs")])
        self.assertIn("GitHub 2 of 2", value["lines"][0]["text"])

    def test_a_broken_worktree_is_a_short_word_in_its_line(self) -> None:
        self.answers[self.lane("one", "ARC-DEV-1-x", "todo")] = ValueError("AttributeError: no such thing")
        self.lane("two", "ARC-DEV-2-x", "todo")
        value = self.collect()
        self.assertTrue(value["lines"][0]["text"].endswith("writing  ·  cannot be read"))
        self.assertIn("no such thing", value["lines"][0]["tip"])
        self.assertIn("0 of 1 passed", value["lines"][1]["text"])
        self.asked.clear()
        value = self.collect(value, NOW + 10)
        self.assertNotIn(("one",), self.asked)  # not with every refresh
        self.collect(value, NOW + 2 * task_runs.RETRY_SECONDS)
        self.assertIn(("one",), self.asked)

    def test_of_two_worktrees_of_a_task_the_one_at_work_counts(self) -> None:
        self.lane("old", "ARC-DEV-1-old", "todo")
        new = self.lane("new", "ARC-DEV-1-new", "todo", "todo")
        self.tickets = [self.ticket(new, "smoke stages-1")]
        self.assertEqual([task["path"] for task in self.collect()["tasks"]], [new])

    def test_the_file_and_the_text_of_the_queue_command(self) -> None:
        one = self.lane("one", "ARC-DEV-1-x", "todo")
        self.assertEqual(task_runs.status(), [])  # a test's own home starts nothing and has no list
        self.assertTrue(task_runs.refresh(self.sources))
        self.assertEqual(json.loads(task_runs.path().read_text())["schema"], task_runs.SCHEMA)
        with patch.object(task_runs, "live_tickets", return_value=[self.ticket(one, "smoke stages-0")]):  # what runs now, not what ran then
            lines = task_runs.status()
        self.assertIn("1 waiting", lines[1])
        with patch.object(task_runs, "start_refresh", return_value=True) as start:
            self.assertIn("again now", task_runs.status(task_runs.load()["at"] + 600)[0])
        start.assert_called_once_with()
        task_runs.path().write_text(json.dumps({"schema": task_runs.SCHEMA, "at": NOW, "tasks": [{}], "kept": {one: 5}}))  # of another version
        with patch.object(task_runs, "start_refresh", return_value=False):
            self.assertTrue(task_runs.status()[0].startswith("Tasks: cannot be shown"))
        self.assertTrue(task_runs.refresh(self.sources))
        self.assertIn("Tasks: 1", task_runs.status()[0])


class ProbeTests(unittest.TestCase):
    """The states come from the rules of `smoke verify-pr`, here with a made-up journal."""
    FILE = "tools/local_dev/run_queue.py"  # it selects the core stages

    def probe(self, entries: list[dict], files: tuple[str, ...] = (FILE,), moved: dict[str, set[str]] | None = None) -> dict[str, str]:
        selection = smoke_zones.select_zones(files)
        with patch.object(task_runs_probe, "read_diff", return_value=("mark", files, selection)), \
                patch.object(smoke_history, "work_tree", return_value="now"), \
                patch.object(smoke_history, "recent", return_value=[{"checkout": task_runs_probe.smoke.ROOT.name, "seq": 1, **entry} for entry in entries]), \
                patch.object(smoke_verify, "tree_differences", side_effect=lambda a, b: (moved or {}).get(a)):
            self.value = task_runs_probe.probe()
        return {run["name"]: run["state"] for run in self.value["runs"]}

    def test_a_pass_a_failure_a_stopped_run_and_a_change_since(self) -> None:
        fresh = self.probe([])
        self.assertEqual(set(fresh.values()), {"todo"})
        self.assertIn(root_tests.MAC_TESTS, fresh)
        run = next(run for run in task_runs_probe.smoke.map_runs("stages", smoke_zones.zone_stages("core", task_runs_probe.smoke.map_stages()),
                                                                 task_runs_probe.smoke.Pins(), None, lambda _: None) if len(run.stages) > 1)
        entry = {"step": run.name, "asked": list(run.stages), "exit": 0, "tree": "now"}
        for expected, change in (("passed", {}), ("failed", {"exit": 1}), ("todo", {"exit": 143}), ("todo", {"custom": True}), ("todo", {"checkout": "other"}),
                                 ("again", {"tree": "changed"}), ("passed", {"tree": "merged"}), ("again", {"tree": "gone"})):
            with self.subTest(expected=expected, change=change):
                states = self.probe([{**entry, **change}], moved={"changed": {self.FILE}, "merged": {"docs/project/status.md"}})
                self.assertEqual(states[run.name], expected)
                self.assertEqual(sum(state == "todo" for state in states.values()), len(fresh) - (expected != "todo"))

    def test_the_short_name_is_the_one_a_run_of_these_stages_alone_has(self) -> None:
        self.probe([])
        smoke = task_runs_probe.smoke
        own = [run for run in self.value["runs"] if run.get("stages")]
        self.assertIn("stages-main-alone", [run["name"] for run in own])
        self.assertGreater(len(own), 5)
        for run in own:
            with self.subTest(run=run["name"]):
                for more in ((), ("options",), ("perf-menu",)):  # left alone, and beside a stage of another configuration
                    names = {one.name for one in smoke.map_runs("stages", [*run["stages"], *more], smoke.Pins(), None, lambda _: None)
                             if set(one.stages) & set(run["stages"])}
                    self.assertLessEqual(names, {run["name"], *run["others"]})

    def test_mac_tests_are_repeated_after_every_change_of_the_files(self) -> None:
        entry = {"step": root_tests.MAC_TESTS, "exit": 0, "tree": "now"}
        self.assertEqual(self.probe([entry])[root_tests.MAC_TESTS], "passed")
        self.assertEqual(self.probe([{**entry, "tree": "merged"}], moved={"merged": {"docs/project/status.md"}})[root_tests.MAC_TESTS], "again")
        self.assertEqual(self.probe([{**entry, "exit": 1}])[root_tests.MAC_TESTS], "failed")

    def test_a_run_on_the_mac_stands_in_for_github(self) -> None:
        self.probe([{"step": root_tests.STEP, "exit": 0, "tree": "now"}])
        self.assertEqual({name for name, state in self.value["checks"].items() if state == "passed"}, {github_tests.ROOT_TESTS})

    def test_data_checks_are_a_run_only_when_the_diff_changes_one(self) -> None:
        test = f"tests/Arcanum.Presentation.Tests/{data_checks.GENERATED[0]}.cs"
        self.assertNotIn(data_checks.STEP, self.probe([]))
        entry = {"step": data_checks.STEP, "exit": 0, "tree": "then"}
        for expected, entries, moved in (("todo", [], set()), ("passed", [entry], {"docs/project/status.md"}), ("again", [entry], {test}),
                                         ("failed", [entry, {**entry, "exit": 1, "tree": "now"}], set())):
            self.assertEqual(self.probe(entries, (self.FILE, test), {"then": moved})[data_checks.STEP], expected)

    def test_documents_need_no_run(self) -> None:
        with patch.object(task_runs_probe.merge_turn, "docs_only", return_value=True):
            self.assertEqual((self.probe([]), self.value["docsOnly"]), ({}, True))

    def test_github_reads_one_log_of_a_job_once_and_skips_what_passed(self) -> None:
        calls: list[str] = []

        class Fake:
            dirty, runs = False, [1]

            def __init__(self, tree, base, call) -> None:
                self.call = call

            def answer(self, check: str):
                self.call(github_tests.JOBS[check])
                return SimpleNamespace(state=github_tests.RED if check == github_tests.DOCS else github_tests.OK)
        with patch.object(task_runs_probe, "read_diff", return_value=("mark", (self.FILE,), None)), patch.object(smoke_history, "work_tree", return_value="now"), \
                patch.object(github_tests, "Github", Fake), patch.object(task_runs_probe.github_compare, "call", side_effect=lambda job: calls.append(job) or ""):
            states = task_runs_probe.github([github_tests.ROOT_TESTS])
        self.assertEqual((states[github_tests.DOCS], states[github_tests.SELF_TEST]), ("failed", "passed"))
        self.assertNotIn(github_tests.ROOT_TESTS, states)
        self.assertEqual(len(calls), len(set(calls)))


if __name__ == "__main__":
    unittest.main()
