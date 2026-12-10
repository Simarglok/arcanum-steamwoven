"""ARC-DEV-4427: tidy removes only ignored bin/ and obj/ of a task worktree."""
from __future__ import annotations

from pathlib import Path
import subprocess
import tempfile
import unittest

from tools.local_dev import tidy


def git(cwd, *args):
    subprocess.run(["git", "-C", str(cwd), "-c", "user.name=t", "-c", "user.email=t@t", *args], check=True, capture_output=True)


def put(path: Path, text="x"):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text)


class TidyTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        base = Path(self.temp.name).resolve()
        self.main = base / "main"
        self.main.mkdir()
        git(self.main, "init", "-q", "-b", "main")
        put(self.main / ".gitignore", "bin/\nobj/\nartifacts/\nlocal/\ntoolkit/\n")
        put(self.main / "src/A/A.cs")
        put(self.main / "src/A/binary/keep.txt")
        git(self.main, "add", "-A")
        git(self.main, "commit", "-q", "-m", "init")
        self.wt = base / "wt"
        git(self.main, "worktree", "add", "-q", "-b", "task", str(self.wt))
        for rel in ["src/A/bin/x.dll", "src/A/obj/y.o", "bin/z", "artifacts/bin/keep", "local/obj/keep",
                    "toolkit/bin/keep", "src/B/bin/only.dll", "untracked-keep.txt"]:
            put(self.wt / rel)
        put(self.wt / "src/A/new.cs")
        put(self.wt / "src/B/B.csproj")

    def tearDown(self):
        self.temp.cleanup()

    def test_dry_run_lists_without_removing(self):
        code, lines = tidy.tidy(self.wt, False)
        self.assertEqual(code, 0)
        text = "\n".join(lines)
        for rel in ["src/A/bin/", "src/A/obj/", "bin/", "src/B/bin/"]:
            self.assertIn(rel, text)
        self.assertIn("dry run", text)
        self.assertTrue((self.wt / "src/A/bin/x.dll").exists())

    def test_apply_removes_only_build_outputs(self):
        code, _ = tidy.tidy(self.wt, True)
        self.assertEqual(code, 0)
        for rel in ["src/A/bin", "src/A/obj", "bin", "src/B/bin"]:
            self.assertFalse((self.wt / rel).exists(), rel)
        for rel in ["artifacts/bin/keep", "local/obj/keep", "toolkit/bin/keep", "untracked-keep.txt", "src/A/new.cs",
                    "src/A/A.cs", "src/A/binary/keep.txt"]:
            self.assertTrue((self.wt / rel).exists(), rel)
        status = subprocess.run(["git", "-C", str(self.wt), "status", "--ignored", "--porcelain"], capture_output=True, text=True).stdout
        self.assertNotRegex(status, r"(^|/)(bin|obj)/")

    def test_tracked_files_inside_bin_survive(self):
        put(self.wt / "src/A/bin/tracked.txt")
        git(self.wt, "add", "-f", "src/A/bin/tracked.txt")
        tidy.tidy(self.wt, True)
        self.assertTrue((self.wt / "src/A/bin/tracked.txt").exists())

    def test_refuses_in_main_checkout(self):
        put(self.main / "bin/z")
        code, lines = tidy.tidy(self.main, True)
        self.assertEqual(code, 2)
        self.assertIn("REFUSED", lines[0])
        self.assertTrue((self.main / "bin/z").exists())

    def test_collapsed_ignored_parents_are_not_searched_blindly(self):
        ignore = self.wt / ".gitignore"
        ignore.write_text(ignore.read_text() + ".venv/\n.claude/worktrees/\nresearch-private/\n.worktrees/\nbuilds/\n")
        for rel in [".venv/bin/python", ".claude/worktrees/o/bin/x", "sub/.venv/bin/python", "research-private/bin/k",
                    ".worktrees/w/bin/k", "builds/P/P.csproj", "builds/P/bin/ok.dll", "builds/other/bin/keep"]:
            put(self.wt / rel)
        tidy.tidy(self.wt, True)
        for rel in [".venv/bin/python", ".claude/worktrees/o/bin/x", "sub/.venv/bin/python", "research-private/bin/k",
                    ".worktrees/w/bin/k", "builds/other/bin/keep"]:
            self.assertTrue((self.wt / rel).exists(), rel)
        self.assertFalse((self.wt / "builds/P/bin").exists())

    def test_symlink_not_followed(self):
        outside = Path(self.temp.name) / "outside"
        put(outside / "keep")
        (self.wt / "src/C").mkdir()
        (self.wt / "src/C/obj").symlink_to(outside)
        (self.wt / ".gitignore").write_text((self.wt / ".gitignore").read_text() + "src/C/obj\n")
        tidy.tidy(self.wt, True)
        self.assertTrue((outside / "keep").exists())


if __name__ == "__main__":
    unittest.main()
