"""ARC-DEV-5845: the security points of the workflow files and the comparison of the GitHub pilot (tools/local_dev/github_compare.py).

The standard library has no YAML reader, so `findings` accepts only the plain spelling and the keys the workflows use now: any other key,
quoted or flow spelling, value form or expression is a finding, never a pass. A new key or expression is added to the lists below on purpose."""
from __future__ import annotations

import json
from pathlib import Path
import re
import tempfile
import unittest

from tools.local_dev import github_compare

FOLDER = github_compare.ROOT / ".github" / "workflows"
KEYS = frozenset("""name on push branches permissions contents concurrency group cancel-in-progress env defaults run shell jobs runs-on
    timeout-minutes steps uses with persist-credentials global-json-file path retention-days if""".split())
SETTING = re.compile(r"DOTNET_[A-Z_]+")  # the only variables a workflow sets
LINE = re.compile(r"( *)(- )?([A-Za-z][\w-]*):(?: (.+))?")
VALUES = {  # what the keys that decide about security may say
    "contents": re.compile(r"read"), "runs-on": re.compile(r"(?:ubuntu|windows|macos)-latest"), "persist-credentials": re.compile(r"false"),
    "uses": re.compile(r"[\w.-]+/[\w./-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+"), "shell": re.compile(r"bash"), "if": re.compile(r"\$\{\{ !cancelled\(\) \}\}"),
}
EXPRESSIONS = frozenset(("if: ${{ !cancelled() }}", "group: tests-${{ github.ref == 'refs/heads/main' && github.run_id || github.ref }}"))
HIDDEN = re.compile(r"\|\||\bexit 0\b|\bset \+|;\s*(?:true|:)")  # a script that passes although its command failed
CLOSED = re.compile(r"'[^']*'|\[(?:[\w*-]+|'[^']*')(?:, (?:[\w*-]+|'[^']*'))*\]")  # a quoted value or list that ends on its line
BLOCK = re.compile(r"[|>][-+]?")


def findings(text: str) -> list[str]:
    found, entries, block = [], [], None  # entries: (indent of the key, key, value); block: the indent of the key whose text block is read
    for line in text.splitlines():
        if "${{" in line and line.strip() not in EXPRESSIONS:  # comments too: GitHub fills them in inside a script
            found.append(f"an expression not on the list: {line.strip()}")
        if not line.strip():
            continue
        indent = len(line) - len(line.lstrip(" "))
        if block is not None and indent > block:
            if HIDDEN.search(line):
                found.append(f"a failure may be hidden: {line.strip()}")
            continue
        block = None
        if line.lstrip(" ").startswith("#"):
            continue
        match = LINE.fullmatch(line)
        if not match:
            found.append(f"not a plain `key: value`: {line.strip()}")
            continue
        indent, key, value = len(match[1]) + len(match[2] or ""), match[3], match[4]
        job = indent == 2 and [entry[1] for entry in entries if entry[0] == 0][-1:] == ["jobs"]
        if not (job and value is None) and key not in KEYS and not SETTING.fullmatch(key):
            found.append(f"a key not on the list: {key}")
        if value is not None and BLOCK.fullmatch(value):
            block = indent
            if key != "run":
                found.append(f"a text block outside run: {key}")
        elif value is not None and (value[0] in "{&*!|>\"" or value[0] == "[" and key != "branches"
                                    or value[0] in "'[" and not CLOSED.fullmatch(value)):
            found.append(f"a value that is not plain: {line.strip()}")
        elif key in VALUES and not VALUES[key].fullmatch(value or "") and not (key == "contents" and value is None):
            found.append(f"{key} may not be {value}")
        elif key == "run" and HIDDEN.search(value or ""):
            found.append(f"a failure may be hidden: {value}")
        entries.append((indent, key, value))

    def under(name: str) -> list[tuple[int, str, str | None]]:
        starts = [index for index, entry in enumerate(entries) if entry[:2] == (0, name)]
        if len(starts) != 1 or entries[starts[0]][2] is not None:
            return []
        rest = entries[starts[0] + 1:]
        return rest[:next((index for index, entry in enumerate(rest) if entry[0] == 0), len(rest))]

    if [entry[1] for entry in under("on")] != ["push", "branches"]:
        found.append("the only trigger must be push, for named branches")
    if under("permissions") != [(2, "contents", "read")] or sum(entry[1] == "permissions" for entry in entries) != 1:
        found.append("the only permissions must be contents: read at the top")
    if not any(entry[1] == "runs-on" for entry in entries):
        found.append("no job names its runner")
    for index, (indent, key, value) in enumerate(entries):
        if key == "uses" and (value or "").lower().startswith("actions/checkout@") \
                and entries[index + 1:index + 3] != [(indent, "with", None), (indent + 2, "persist-credentials", "false")]:
            found.append("a checkout keeps no credentials")
    return found


class WorkflowTests(unittest.TestCase):
    def test_every_workflow_file_keeps_the_security_points(self) -> None:
        files = sorted(path for path in FOLDER.iterdir() if path.is_file())
        self.assertIn("tests.yml", [path.name for path in files])
        for path in files:
            self.assertEqual(findings(path.read_text(encoding="utf-8")), [], path.name)

    def test_each_broken_point_is_found(self) -> None:
        good = (FOLDER / "tests.yml").read_text(encoding="utf-8")
        checkout = next(line for line in good.splitlines() if "actions/checkout@" in line)
        docs = "run: python3 -B tools/docs_check.py"
        steps = [docs + " || true", docs + " || :", docs + "; exit 0", "run: echo ${{ github.ref_name }}", "run : ls", '"run": ls', "continue-on-error: true",
                 "run: |\n          # ${{ github.event.head_commit.message }}", "run: |\n          cat <<X\n          - ${{ github.event.head_commit.message }}\n          X",
                 "run: |\n          false || true", "env:\n          A: ${{ join(github.*, ',') }}", "script: x", '"\\x75ses": evil/x@main', "if: false", "shell: sh",
                 "name: 'x\n  run: |\n    y'\n        uses: evil/x@main", "name: 'x\n  run: |\n    y'\n        continue-on-error: true"]
        jobs = ["mac: {runs-on: my-mac, steps: [{run: ls}]}", "mac:\n    runs-on: my-mac", "mac:\n    runs-on:\n      group: g", "mac:\n    runs-on: [self-hosted, macOS]",
                "mac:\n    container: evil/image:latest", "mac:\n    permissions: write-all", "mac:\n    steps:\n      -  run: ls", "mac:\n    steps:\n      - {run: ls}",
                "mac:\n    steps:\n      - ? uses\n        : evil/x@main"]
        for old, new in (*((docs, step) for step in steps), *(("\n  docs:\n", f"\n  {job}\n  docs:\n") for job in jobs),
                         ("\n  push:\n", "\n  pull_request_target:\n"), ("\n  push:\n", "\n  workflow_dispatch:\n  push:\n"),
                         ("\non:\n", "\non: [push, pull_request]\nx:\n"), ("\non:\n", '\n"\\x6fn": [pull_request_target]\non:\n'),
                         ("contents: read", "contents: write"), ("  contents: read\n", "  contents: read\n  actions: write\n"), ("permissions:\n  contents: read\n", ""),
                         ("\nenv:\n", "\nenv:\n  A: ${{ secrets.KEY }}\n"), ("\nenv:\n", "\nenv:\n  DOTNET_A: ${{ github.token }}\n"),
                         (checkout, "      - uses: actions/checkout@v7"), ("persist-credentials: false", "persist-credentials: true"),
                         (checkout + "\n        with:\n          persist-credentials: false", checkout.replace("actions/", "Actions/")),
                         ("runs-on: ubuntu-latest", "runs-on: self-hosted")):
            self.assertIn(old, good)
            self.assertNotEqual(findings(good.replace(old, new, 1)), [], new)


RESULT = "2026-12-25T12:00:00.0000000Z {word}!  - Failed: {0:5}, Passed: {1:5}, Skipped: {2:5}, Total: 9, Duration: 1 m 3 s - {name}.dll (net10.0)"


def log(**projects: tuple[int, int, int]) -> str:
    return "\n".join(RESULT.format(*numbers, word="Failed" if numbers[0] else "Passed", name=f"Arcanum.{name}.Tests") for name, numbers in projects.items())


class CompareTests(unittest.TestCase):
    def test_the_counts_come_from_the_fullest_line_and_keep_a_failure(self) -> None:
        text = log(World=(0, 3, 0), Data=(1, 1, 0)) + "\n" + log(World=(0, 30, 2), Data=(0, 7, 0))
        self.assertEqual(github_compare.counts(text), {"Arcanum.World.Tests": [0, 30, 2], "Arcanum.Data.Tests": [1, 7, 0]})

    def test_the_solution_names_its_test_projects(self) -> None:
        projects = github_compare.solution_projects()
        self.assertIn("Arcanum.World.Tests", projects)
        self.assertNotIn(github_compare.VIEWER, projects)

    def test_the_reflog_gives_the_files_at_the_start_of_a_run(self) -> None:
        def git(*_: str) -> str:
            return "c HEAD@{300}\nb HEAD@{200}\na HEAD@{100}\n"

        self.assertEqual([github_compare.head_tree("x", when, git) for when in (99, 100, 250, 300)], [None, "a", "b", "c"])

    def test_a_removed_checkout_has_no_tree(self) -> None:
        def git(*_: str) -> str:
            raise ValueError("no such folder")

        self.assertIsNone(github_compare.head_tree("x", 1, git))

    def test_the_mac_runs_are_root_and_viewer_runs_with_a_log(self) -> None:
        projects = ("Arcanum.Data.Tests", "Arcanum.Session.Tests", "Arcanum.World.Tests")
        full = log(Data=(0, 1, 0), Session=(0, 2, 0), World=(0, 3, 0))
        with tempfile.TemporaryDirectory() as folder:
            for seq, text in ((1, full), (2, log(World=(0, 3, 0))), (3, log(World=(0, 3, 0))), (4, full), (5, full)):
                (Path(folder) / f"run-{seq:012d}-dotnet.log").write_text(text)
            history = [{"seq": seq, "label": label, "cwd": "x", "enqueuedAt": 5.0, "startedAt": 10.0, "endedAt": 70.0, "exit": 0}
                       for seq, label in ((1, "root"), (2, "viewer-tests"), (3, "narrow"), (4, "data-checks"), (5, "known"), (6, "no log"))]
            found = github_compare.mac_runs(history, Path(folder), [{"seq": 2, "step": "viewer-tests", "tree": "V"}], projects, {5}, lambda *_: "R")
        self.assertEqual([(run["seq"], run["what"], run["tree"], run["waited"], run["ran"]) for run in found],
                         [(1, "root", "R", 5.0, 60.0), (2, "viewer", "V", 5.0, 60.0)])

    def test_a_github_run_adds_its_jobs(self) -> None:
        jobs = [{"databaseId": 1, "name": "dotnet (world)", "conclusion": "success", "startedAt": "2026-12-25T12:00:10Z", "completedAt": "2026-12-25T12:03:10Z"},
                {"databaseId": 2, "name": "dotnet (rest)", "conclusion": "failure", "startedAt": "2026-12-25T12:00:20Z", "completedAt": "2026-12-25T12:04:10Z"},
                {"databaseId": 3, "name": "docs", "conclusion": "success", "startedAt": "2026-12-25T12:00:15Z", "completedAt": "2026-12-25T12:00:30Z"}]

        def gh(*command: str) -> str:
            if "view" in command:
                return json.dumps({"jobs": jobs})
            return log(World=(0, 3, 0)) if command[-1].endswith("/1/logs") else log(Data=(1, 2, 0))

        run = github_compare.github_run({"databaseId": 9, "attempt": 1, "conclusion": "failure", "startedAt": "2026-12-25T12:00:00Z"}, gh)
        self.assertEqual((run["waited"], run["ran"], run["counts"]), (10.0, 240.0, {"Arcanum.World.Tests": [0, 3, 0], "Arcanum.Data.Tests": [1, 2, 0]}))

    def test_the_block_names_every_difference(self) -> None:
        run = {"headSha": "a" * 40, "headBranch": "main", "startedAt": "T", "conclusion": "success", "status": "completed"}
        both = {"Arcanum.World.Tests": [0, 3, 0], "Arcanum.Data.Tests": [0, 2, 0]}
        github = {"conclusion": "success", "ran": 60.0, "waited": 1.0, "counts": {**both, "Arcanum.Data.Tests": [0, 1, 1]}}
        filtered = {"seq": 8, "what": "root", "tree": "T", "exit": 1, "ran": 5.0, "waited": 0.0, "counts": {"Arcanum.World.Tests": [0, 1, 0]}}
        mac = [{**filtered, "seq": 7, "counts": both}, filtered]
        text = "\n".join(github_compare.block(run, github, mac, "T", tuple(both)))
        self.assertIn("Mac root: success, ran 0m05s, waited 0m00s (#7, exit 1 of the whole run)", text)
        self.assertIn("differs: Arcanum.Data.Tests: GitHub 1 passed, 1 skipped, 0 failed; Mac 2 passed, 0 skipped, 0 failed", text)
        self.assertNotIn("differs: Arcanum.World.Tests", text)
        lost = "\n".join(github_compare.block(run, {**github, "counts": {}}, [{**filtered, "counts": {}}], "T", ("Arcanum.World.Tests",)))
        self.assertIn("Mac root: failure", lost)
        self.assertIn("differs: Arcanum.World.Tests: GitHub no result; Mac no result", lost)
        self.assertIn("Mac viewer: no run of these files found", text)
        self.assertIn("no run of these files", "\n".join(github_compare.block(run, None, mac, None, tuple(both))))


if __name__ == "__main__":
    unittest.main()
