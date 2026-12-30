"""ARC-DEV-3829: a caller's GIT_DIR and the like never reach the git that launcher tests start. Only throwaway repositories."""
from __future__ import annotations

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from tools.local_dev import CALLER_REPOSITORY_VARIABLES

ROOT = Path(__file__).resolve().parents[2]
# One module per way in: the incident's own tests, and the tool tests outside this folder that make a repository.
MODULES = ("tools.local_dev.test_smoke_verify.WorkTreeTests",
           "tools.steamwoven_ui.codex.test_prompt_library.RefsAndCliTests.test_main_checkout_of_a_worktree")


class CallerRepositoryTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.caller = Path(temp.name) / "caller"
        self.caller.mkdir()
        self.git("init", "-q", "-b", "main")
        self.git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "base", "--allow-empty")

    def git(self, *arguments: str) -> str:
        return subprocess.run(("git", "-C", str(self.caller), *arguments), capture_output=True, text=True, check=True).stdout

    def state(self) -> tuple:
        directory = self.caller / ".git"
        index = directory / "index"
        return ((directory / "config").read_bytes(), self.git("for-each-ref"), self.git("symbolic-ref", "HEAD"),
                index.read_bytes() if index.exists() else None, sorted(path.name for path in directory.iterdir()))

    def test_the_list_covers_what_git_calls_repository_variables(self) -> None:
        local = subprocess.run(("git", "rev-parse", "--local-env-vars"), capture_output=True, text=True, check=True).stdout.split()
        self.assertEqual(set(local) - set(CALLER_REPOSITORY_VARIABLES) - {"GIT_CONFIG_COUNT", "GIT_CONFIG_PARAMETERS"}, set())

    def test_tests_that_make_repositories_leave_the_callers_one_unchanged(self) -> None:
        directory = self.caller / ".git"
        named = {"GIT_DIR": str(directory), "GIT_WORK_TREE": str(self.caller), "GIT_INDEX_FILE": str(directory / "index"),
                 "GIT_COMMON_DIR": str(directory), "GIT_OBJECT_DIRECTORY": str(directory / "objects"),
                 "GIT_CONFIG": str(directory / "config")}
        before = self.state()
        for name in MODULES:
            with self.subTest(name):
                done = subprocess.run((sys.executable, "-B", "-m", "unittest", name), cwd=ROOT, capture_output=True, text=True,
                                      env={**os.environ, **named})
                self.assertEqual(done.returncode, 0, done.stderr)
                self.assertEqual(self.state(), before)


if __name__ == "__main__":
    unittest.main()
