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
        put(self.main / ".gitignore", "bin/\nobj/\nartifacts/\nlocal/\ntoolkit/\n__pycache__/\n.pytest_cache/\n.godot/\n/.claude/settings.json\n.venv/\nscratch/\n")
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

    def _caches(self):
        for rel in ["src/G/project.godot", "src/G/.godot/imported/x", "src/H/.godot/y", "tools/p/__pycache__/m.pyc", ".pytest_cache/v",
                    "local/original-oracle/venv/pyvenv.cfg", "local/original-oracle/venv/bin/python3", "local/hd-font/venv/pyvenv.cfg",
                    "local/original-oracle/other/keep.txt", "local/hd-font/venv-not/keep"]:
            put(self.wt / rel)
        (self.wt / ".claude").mkdir(exist_ok=True)

    def test_caches_removed_and_unrelated_kept(self):
        self._caches()
        code, _ = tidy.tidy(self.wt, True)
        self.assertEqual(code, 0)
        for rel in ["src/G/.godot", "tools/p/__pycache__", ".pytest_cache", "local/original-oracle/venv", "local/hd-font/venv"]:
            self.assertFalse((self.wt / rel).exists(), rel)
        for rel in ["src/H/.godot/y", "local/original-oracle/other/keep.txt", "local/hd-font/venv-not/keep", "src/G/project.godot"]:
            self.assertTrue((self.wt / rel).exists(), rel)

    def test_dry_run_keeps_caches(self):
        self._caches()
        tidy.tidy(self.wt, False)
        self.assertTrue((self.wt / "src/G/.godot/imported/x").exists())
        self.assertTrue((self.wt / "local/original-oracle/venv/pyvenv.cfg").exists())

    def test_settings_removed_only_when_identical(self):
        put(self.main / ".claude/settings.json", "{}")
        put(self.wt / ".claude/settings.json", "{}")
        tidy.tidy(self.wt, True)
        self.assertFalse((self.wt / ".claude/settings.json").exists())
        self.assertTrue((self.main / ".claude/settings.json").exists())
        put(self.wt / ".claude/settings.json", '{"a": 1}')
        _, lines = tidy.tidy(self.wt, True)
        self.assertTrue((self.wt / ".claude/settings.json").exists())
        self.assertIn("differs", "\n".join(lines))

    def test_leftovers_reported_and_strict_fails(self):
        put(self.wt / "scratch/big.bin", "x" * 2000)
        put(self.wt / "src/G/project.godot")
        put(self.wt / "src/G/.godot/z")
        code, lines = tidy.tidy(self.wt, True)
        self.assertEqual(code, 0)
        text = "\n".join(lines)
        self.assertIn("blocks Orca cleanup: scratch/", text)
        self.assertNotIn("blocks Orca cleanup: src/G", text)
        code, _ = tidy.tidy(self.wt, True, strict=True)
        self.assertEqual(code, 1)
        shutil_rm = __import__("shutil").rmtree
        shutil_rm(self.wt / "scratch")
        _, lines = tidy.tidy(self.wt, True, strict=True)
        self.assertNotIn("scratch", "\n".join(lines))
        self.assertIn("blocks Orca cleanup: artifacts/", "\n".join(lines))  # protected folders are reported, not removed

    def test_dry_run_leftovers_exclude_planned(self):
        put(self.wt / "src/G/project.godot")
        put(self.wt / "src/G/.godot/z")
        _, lines = tidy.tidy(self.wt, False, strict=True)
        self.assertNotIn("src/G", "\n".join(l for l in lines if l.startswith("blocks")))

    def test_venv_and_symlinked_cache_untouched(self):
        put(self.wt / ".venv/lib/__pycache__/m.pyc")
        put(self.wt / "node_modules/x/__pycache__/m.pyc")
        outside = Path(self.temp.name) / "outside"
        put(outside / "keep")
        (self.wt / "tools").mkdir(exist_ok=True)
        (self.wt / "tools/__pycache__").symlink_to(outside)
        tidy.tidy(self.wt, True)
        for rel in [".venv/lib/__pycache__/m.pyc", "node_modules/x/__pycache__/m.pyc"]:
            self.assertTrue((self.wt / rel).exists(), rel)
        self.assertTrue((outside / "keep").exists())

    def test_runs_from_subdirectory_and_without_main_settings(self):
        put(self.wt / "src/A/__pycache__/m.pyc")
        put(self.wt / ".claude/settings.json", "{}")
        code, lines = tidy.tidy(self.wt / "src/A", True)
        self.assertEqual(code, 0)
        self.assertFalse((self.wt / "src/A/__pycache__").exists())
        self.assertTrue((self.wt / ".claude/settings.json").exists())  # main has none


if __name__ == "__main__":
    unittest.main()
