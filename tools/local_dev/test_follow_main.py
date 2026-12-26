"""ARC-DEV-5937: workspaces that follow main (tools/local_dev/follow_main.py), in scratch repositories."""
from __future__ import annotations

import argparse
from contextlib import redirect_stdout
import io
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

from tools.local_dev import follow_main, merge_turn, run_queue

REPO = Path(__file__).resolve().parents[2]
GUARD_SECONDS = 60.0  # a wait for something that must happen, not a measure


def git(folder: Path, *arguments: str) -> str:
    return subprocess.run(["git", "-c", "user.name=a", "-c", "user.email=a@example.invalid", "-c", "commit.gpgsign=false", "-C", str(folder),
                           *arguments], check=True, capture_output=True, text=True).stdout.strip()


class FollowMainTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(os.path.realpath(temp.name))
        env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.base / "home")})
        env.start()
        self.addCleanup(env.stop)
        os.environ.pop(run_queue.TICKET_ENV, None)
        self.up = self.base / "up"
        self.up.mkdir()
        git(self.up, "init", "-q", "-b", "main")
        (self.up / ".gitignore").write_text("*.ignored\n")
        self.first = self.merge("code.txt", "1")
        self.main = self.base / "main"
        git(self.base, "clone", "-q", str(self.up), str(self.main))
        self.one, self.two = self.workspace("one"), self.workspace("two")
        follow_main.switch_on(self.one)

    def merge(self, name: str, text: str) -> str:
        """A new commit on the remote main."""
        (self.up / name).parent.mkdir(parents=True, exist_ok=True)
        (self.up / name).write_text(text)
        git(self.up, "add", "-f", ".")
        git(self.up, "commit", "-q", "-m", name)
        return git(self.up, "rev-parse", "HEAD")

    def workspace(self, name: str) -> Path:
        git(self.main, "worktree", "add", "-q", "--detach", str(self.base / name), "origin/main")
        return self.base / name

    def head(self, workspace: Path) -> str:
        return git(workspace, "rev-parse", "HEAD")

    def stays(self, why: str) -> None:
        """A sync leaves workspace one alone; it and the list say why."""
        before = self.head(self.one)
        self.assertIn(why, "\n".join(follow_main.sync(self.main)))
        self.assertEqual(self.head(self.one), before)
        self.assertRegex("\n".join(follow_main.status(self.two)), f"not moved at .*{why}")

    def test_only_a_marked_workspace_is_moved_and_the_list_says_how_far_it_is_behind(self) -> None:
        self.merge("code.txt", "2")
        new = self.merge("code.txt", "3")
        git(self.main, "fetch", "-q")
        self.assertIn("2 merges behind", follow_main.status(self.one)[0])
        self.assertEqual(follow_main.sync(self.main), [f"one: moved {self.first[:9]} -> {new[:9]}"])
        self.assertEqual((self.head(self.one), self.head(self.two), self.head(self.main)), (new, self.first, self.first))
        text = "\n".join(follow_main.status(self.one))
        self.assertIn("one [this workspace]: at", text)
        self.assertIn("not behind", text)
        self.assertRegex(text, f"last move: {self.first[:9]} -> {new[:9]} at 20")
        self.assertNotIn("two", text)
        self.assertEqual(follow_main.sync(self.main), ["one: up to date"])

    def test_off_and_a_gone_workspace_leave_the_list(self) -> None:
        follow_main.switch_on(self.two)
        self.assertEqual(len(list(follow_main.marked(self.main / ".git"))), 2)
        follow_main.switch_off(self.two)
        shutil.rmtree(self.one)
        self.assertEqual(follow_main.status(self.main), ["this workspace is not marked, nor is any other (./arcanum follow-main on)"])
        self.assertFalse((self.main / ".git/worktrees/one" / follow_main.NAME).exists())
        self.merge("code.txt", "2")
        self.assertEqual(follow_main.sync(self.main), ["follow-main: no marked workspace"])
        self.assertEqual(self.head(self.two), self.first)

    def test_the_main_checkout_and_a_branch_are_not_marked(self) -> None:
        with self.assertRaisesRegex(ValueError, "main checkout"):
            follow_main.switch_on(self.main)
        git(self.two, "switch", "-q", "-c", "work")
        with self.assertRaisesRegex(ValueError, "branch work"):
            follow_main.switch_on(self.two)

    def test_a_branch_stays(self) -> None:
        self.merge("code.txt", "2")
        git(self.one, "switch", "-q", "-c", "work")
        self.stays("on the branch work")

    def test_a_commit_that_is_not_in_main_stays(self) -> None:
        self.merge("code.txt", "2")
        git(self.one, "commit", "-q", "--allow-empty", "-m", "own")
        self.stays("is not in origin/main")

    def test_a_commit_made_during_the_sync_stays(self) -> None:
        self.merge("other.txt", "2")
        made: list[str] = []

        def look(workspace: Path) -> None:  # the last look before the queue lock
            git(workspace, "commit", "-q", "--allow-empty", "-m", "own")
            made.append(self.head(workspace))

        with patch.object(follow_main, "_runs_in", look):
            self.assertIn("its commit changed during the sync", follow_main.sync(self.main)[0])
        self.assertEqual([self.head(self.one)], made)

    def test_a_bisect_stays(self) -> None:
        self.merge("code.txt", "2")
        git(self.one, "bisect", "start")
        self.stays("a git bisect runs in it")

    def test_a_changed_tracked_file_stays_staged_or_not(self) -> None:
        self.merge("other.txt", "2")
        (self.one / "code.txt").write_text("mine")
        self.stays("changed tracked files: code.txt")
        git(self.one, "add", "code.txt")
        self.stays("changed tracked files: code.txt")
        self.assertEqual((self.one / "code.txt").read_text(), "mine")

    def test_a_run_in_the_launch_queue_stays(self) -> None:
        self.merge("code.txt", "2")
        ticket = {"checkout": str(self.one), "seq": 1}
        with patch.object(run_queue, "tickets", return_value=[(self.base, ticket)]):
            self.stays("in the launch queue")

    def test_a_launcher_command_without_a_ticket_stays_until_it_ended(self) -> None:
        """A smoke between two of its tickets: only its own process is there."""
        new = self.merge("code.txt", "2")
        script = self.base / "elsewhere" / "arcanum"
        script.parent.mkdir()
        script.write_text("import sys\nprint('up', flush=True)\nsys.stdin.read()\n")
        folder = self.one / "deep"
        folder.mkdir()
        child = subprocess.Popen([sys.executable, "-B", str(script), "smoke", "pr"], cwd=folder, stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        try:
            assert child.stdout is not None
            child.stdout.readline()
            self.stays("a command runs in it: arcanum smoke pr")
        finally:
            child.communicate()
        follow_main.sync(self.main)
        self.assertEqual(self.head(self.one), new)

    def test_which_processes_count(self) -> None:
        python = "/Library/Python.app/Contents/MacOS/Python"
        for program, arguments, command in (
                ("/sdk with space/dotnet", "/sdk with space/dotnet test --no-build", "dotnet"),
                ("/Applications/Godot_mono.app/Contents/MacOS/Godot", "Godot --path x", "Godot"),
                (python, f"{python} -B -X utf8 ./arcanum smoke pr --auto", "arcanum smoke pr"),
                ("python3", "/usr/bin/python3 -B tools/local_dev/run_tests.py", "run_tests.py"),
                (python, f"{python} -m tools.local_dev.smoke_pair {{}}", "tools.local_dev.smoke_pair {}"),
                (python, f"{python} -B -m unittest tools.local_dev.test_smoke", "unittest tools.local_dev.test_smoke"),
                (python, f"{python} unittest", None),
                (python, f"{python} -B /w/arcanum follow-main sync", None),
                (python, f"{python} -c import arcanum", None),
                (python, f"{python} server.py arcanum", None),
                ("/bin/claude", "/bin/claude run ./arcanum smoke, dotnet test and Godot", None),
                ("/bin/zsh", "/bin/zsh -c ./arcanum smoke pr", None)):
            with self.subTest(arguments):
                self.assertEqual(follow_main._command_of(program, arguments), command)

    def test_an_unreadable_process_list_stays(self) -> None:
        self.merge("code.txt", "2")
        with patch.object(follow_main, "_table", return_value={}):
            self.stays("ps gave no list")

    def test_untracked_files_are_kept_and_hinder_only_a_file_of_the_same_name(self) -> None:
        self.merge("code.txt", "2")
        (self.one / "note.uid").write_text("mine")
        (self.one / "local.ignored").write_text("mine")
        self.assertIn("moved", follow_main.sync(self.main)[0])
        for name in ("local.ignored", "note.uid"):
            self.merge(name, "theirs")
            self.stays("git refused")
            self.assertEqual((self.one / name).read_text(), "mine")
            (self.one / name).unlink()
            follow_main.sync(self.main)

    def test_a_failed_fetch_is_kept(self) -> None:
        self.merge("code.txt", "2")
        git(self.main, "fetch", "-q")
        self.up.rename(self.base / "away")
        with patch.object(follow_main, "FETCH_PAUSE_SECONDS", 0):
            self.stays("the fetch of main failed")

    def test_changed_rules_are_shown_until_the_workspace_itself_asked(self) -> None:
        self.merge("code.txt", "2")
        follow_main.sync(self.main)
        self.assertIn("rules: unchanged", "\n".join(follow_main.status(self.two)))
        rules = self.merge("docs/workflow/orca.md", "new")
        follow_main.sync(self.main)
        new = self.merge("code.txt", "3")
        follow_main.sync(self.main)
        span = f"rules CHANGED since its session last asked, read: git diff {self.first[:12]}..{new[:12]} -- AGENTS.md CLAUDE.md docs/workflow .claude"
        self.assertNotEqual(rules, new)
        self.assertIn(span, "\n".join(follow_main.status(self.two)))
        self.assertIn(span, "\n".join(follow_main.status(self.one)))  # another workspace's look marked nothing
        self.assertIn("rules: unchanged", "\n".join(follow_main.status(self.one)))

    def test_return_starts_one_sync_in_the_background_and_its_result_does_not_depend_on_it(self) -> None:
        def give_back() -> tuple[int, str]:
            output = io.StringIO()
            with redirect_stdout(output):
                return merge_turn.run(argparse.Namespace(action="return")), output.getvalue()

        start = follow_main.start_sync
        spawned: list[list[str]] = []
        with patch.object(follow_main, "start_sync", lambda: start(self.main, spawn=lambda command, **_: spawned.append(command))):
            plain = give_back()
        self.assertEqual([command[2:] for command in spawned], [[str(self.main / "arcanum"), "follow-main", "sync"]])
        self.assertEqual(plain[0], 0)

        def broken(*_: object, **__: object) -> None:
            raise OSError("no process")

        with patch.object(follow_main, "start_sync", lambda: start(self.main, spawn=broken)):
            self.assertEqual(give_back(), plain)
        follow_main.switch_off(self.one)
        self.assertFalse(start(self.main, spawn=broken))

    def test_the_background_sync_moves_the_workspace(self) -> None:
        new = self.merge("code.txt", "2")
        (self.main / "arcanum").write_text(f"import sys; sys.path.insert(0, {str(REPO)!r}); from pathlib import Path\n"
                                           f"from tools.local_dev import follow_main; follow_main.sync(Path({str(self.main)!r}))\n")
        self.assertTrue(follow_main.start_sync(self.main))
        deadline = time.monotonic() + GUARD_SECONDS
        while "last move: none yet" in "\n".join(follow_main.status(self.two)):
            self.assertLess(time.monotonic(), deadline, "it never moved")
            time.sleep(0.05)
        self.assertEqual(self.head(self.one), new)

    def test_the_launcher_has_the_command(self) -> None:
        done = subprocess.run([sys.executable, "-B", str(REPO / "arcanum"), "follow-main", "--help"], capture_output=True, text=True,
                              timeout=GUARD_SECONDS)
        self.assertEqual(done.returncode, 0, done.stderr)
        self.assertIn("{status,on,off,sync}", done.stdout)


if __name__ == "__main__":
    unittest.main()
