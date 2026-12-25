"""ARC-DEV-5845: the security points of the workflow files and the comparison of the GitHub pilot (tools/local_dev/github_tests.py).

The standard library has no YAML reader, so `findings` reads lines and accepts only the plain spelling the workflows use: a trigger,
permission or action written another way is a finding, never a pass."""
from __future__ import annotations

import json
from pathlib import Path
import re
import tempfile
import unittest

from tools.local_dev import github_tests

FOLDER = github_tests.ROOT / ".github" / "workflows"
RUNNERS = {"ubuntu-latest", "windows-latest", "macos-latest"}
PINNED = re.compile(r"(?:- )?uses: [\w.-]+/[\w./-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+")


def section(lines: list[str], name: str) -> list[str] | None:
    """The indented lines under the only top-level `name:`; None when it is missing, repeated or has a value on its own line."""
    starts = [index for index, line in enumerate(lines) if re.match(rf"['\"]?{name}['\"]?\s*:", line)]
    if len(starts) != 1 or lines[starts[0]] != f"{name}:":
        return None
    body = []
    for line in lines[starts[0] + 1:]:
        if not line.startswith(" "):
            break
        body.append(line)
    return body


def findings(text: str) -> list[str]:
    lines = [line.rstrip() for line in text.splitlines() if line.strip() and not line.lstrip().startswith("#")]
    found = []
    triggers = section(lines, "on")
    if triggers is None or [line.strip() for line in triggers if re.match(r"  \S", line)] != ["push:"]:
        found.append("the only trigger must be push")
    if section(lines, "permissions") != ["  contents: read"]:
        found.append("the top permissions must be contents: read alone")
    if sum("permissions" in line for line in lines) != 1:
        found.append("no job sets permissions of its own")
    if re.search(r"\bsecrets\b|github\s*\.\s*token|github\s*\[|toJSON|GITHUB_TOKEN|ACTIONS_STEP_DEBUG", text, re.IGNORECASE):
        found.append("no secret or token is used")
    if any(re.search(r"['\"]?uses['\"]?\s*:", line) and not PINNED.fullmatch(line.strip()) for line in lines):
        found.append("every action is pinned to a commit hash with its version behind it")
    checkouts = [index for index, line in enumerate(lines) if "actions/checkout@" in line]
    if any([line.strip() for line in lines[index + 1:index + 3]] != ["with:", "persist-credentials: false"] for index in checkouts):
        found.append("a checkout keeps no credentials")
    machines = [line.split(":", 1)[1].strip() for line in lines if re.match(r"\s*['\"]?runs-on['\"]?\s*:", line)]
    if not machines or not set(machines) <= RUNNERS or "self-hosted" in text:
        found.append("only GitHub's own standard runners")
    if re.search(r"continue-on-error|\|\|\s*true", text):
        found.append("no failure is hidden")
    inside = False
    for line in lines:  # an expression inside a script lets a branch name become shell code
        key = re.match(r"(\s*)(?:- )?run: ?(.*)", line)
        if key:
            inside, depth = True, len(key[1])
        elif inside and len(line) - len(line.lstrip()) <= depth + (2 if line.lstrip().startswith("- ") else 0):
            inside = False
        if inside and "${{" in line:
            found.append("no expression inside a script (pass it through env)")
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
        for old, new in (("\n  push:\n", "\n  pull_request_target:\n"), ("\n  push:\n", "\n  workflow_dispatch:\n  push:\n"),
                         ("\non:\n", "\non: [push, pull_request]\nx:\n"), ("contents: read", "contents: write"),
                         ("  contents: read\n", "  contents: read\n  actions: write\n"), ("permissions:\n  contents: read\n", ""),
                         ("    timeout-minutes:", "    permissions: write-all\n    timeout-minutes:"),
                         ("\nenv:\n", "\nenv:\n  A: ${{ secrets.KEY }}\n"), ("\nenv:\n", "\nenv:\n  A: ${{ github.token }}\n"),
                         (checkout, "      - uses: actions/checkout@v7"), ("persist-credentials: false", "persist-credentials: true"),
                         ("runs-on: ubuntu-latest", "runs-on: self-hosted"), ("runs-on: ubuntu-latest", "runs-on: [self-hosted, macOS]"),
                         ("run: python3 -B tools/docs_check.py", "run: python3 -B tools/docs_check.py || true"),
                         ("run: python3 -B tools/docs_check.py", "run: echo ${{ github.ref_name }}")):
            self.assertIn(old, good)
            self.assertNotEqual(findings(good.replace(old, new, 1)), [], new)


LINE = "2026-12-25T12:00:00.0000000Z {word}!  - Failed: {0:5}, Passed: {1:5}, Skipped: {2:5}, Total: 9, Duration: 1 m 3 s - {name}.dll (net10.0)"


def log(**projects: tuple[int, int, int]) -> str:
    return "\n".join(LINE.format(*numbers, word="Failed" if numbers[0] else "Passed", name=f"Arcanum.{name}.Tests") for name, numbers in projects.items())


class CompareTests(unittest.TestCase):
    def test_the_counts_come_from_the_first_line_of_each_project(self) -> None:
        text = log(World=(0, 30, 2), Data=(1, 7, 0)) + "\n" + log(World=(0, 3, 0))
        self.assertEqual(github_tests.counts(text), {"Arcanum.World.Tests": [0, 30, 2], "Arcanum.Data.Tests": [1, 7, 0]})

    def test_the_solution_names_its_test_projects(self) -> None:
        projects = github_tests.solution_projects()
        self.assertIn("Arcanum.World.Tests", projects)
        self.assertNotIn(github_tests.VIEWER, projects)

    def test_the_reflog_gives_the_files_at_the_start_of_a_run(self) -> None:
        def git(*_: str) -> str:
            return "c HEAD@{300}\nb HEAD@{200}\na HEAD@{100}\n"

        self.assertEqual([github_tests.head_tree("x", when, git) for when in (99, 100, 250, 300)], [None, "a", "b", "c"])

    def test_a_removed_checkout_has_no_tree(self) -> None:
        def git(*_: str) -> str:
            raise ValueError("no such folder")

        self.assertIsNone(github_tests.head_tree("x", 1, git))

    def test_the_mac_runs_are_root_and_viewer_runs_with_a_log(self) -> None:
        projects = ("Arcanum.Data.Tests", "Arcanum.Session.Tests", "Arcanum.World.Tests")
        full = log(Data=(0, 1, 0), Session=(0, 2, 0), World=(0, 3, 0))
        with tempfile.TemporaryDirectory() as folder:
            for seq, text in ((1, full), (2, log(World=(0, 3, 0))), (3, log(World=(0, 3, 0))), (4, full), (5, full)):
                (Path(folder) / f"run-{seq:012d}-dotnet.log").write_text(text)
            history = [{"seq": seq, "label": label, "cwd": "x", "enqueuedAt": 5.0, "startedAt": 10.0, "endedAt": 70.0}
                       for seq, label in ((1, "root"), (2, "viewer-tests"), (3, "narrow"), (4, "data-checks"), (5, "known"), (6, "no log"))]
            found = github_tests.mac_runs(history, Path(folder), [{"seq": 2, "step": "viewer-tests", "tree": "V"}], projects, {5}, lambda *_: "R")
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

        run = github_tests.github_run({"databaseId": 9, "attempt": 1, "conclusion": "failure", "startedAt": "2026-12-25T12:00:00Z"}, gh)
        self.assertEqual((run["waited"], run["ran"], run["counts"]), (10.0, 240.0, {"Arcanum.World.Tests": [0, 3, 0], "Arcanum.Data.Tests": [1, 2, 0]}))

    def test_the_block_names_every_difference(self) -> None:
        run = {"headSha": "a" * 40, "headBranch": "main", "startedAt": "T", "conclusion": "success", "status": "completed"}
        both = {"Arcanum.World.Tests": [0, 3, 0], "Arcanum.Data.Tests": [0, 2, 0]}
        github = {"conclusion": "success", "ran": 60.0, "waited": 1.0, "counts": {**both, "Arcanum.Data.Tests": [0, 1, 1]}}
        filtered = {"seq": 8, "what": "root", "tree": "T", "ran": 5.0, "waited": 0.0, "counts": {"Arcanum.World.Tests": [0, 1, 0]}}
        mac = [{**filtered, "seq": 7, "counts": both}, filtered]
        text = "\n".join(github_tests.block(run, github, mac, "T", tuple(both)))
        self.assertIn("Mac root: success, ran 0m05s, waited 0m00s (#7)", text)
        self.assertIn("differs: Arcanum.Data.Tests: GitHub 1 passed, 1 skipped, 0 failed; Mac 2 passed, 0 skipped, 0 failed", text)
        self.assertNotIn("differs: Arcanum.World.Tests", text)
        self.assertIn("Mac viewer: no run of these files found", text)
        self.assertIn("no run of these files", "\n".join(github_tests.block(run, None, mac, None, tuple(both))))


if __name__ == "__main__":
    unittest.main()
