"""ARC-DEV-6400: our folders in the temporary folder go with the run that made them, and the sweep takes only our stale ones."""
from __future__ import annotations

import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

from tools.local_dev import focus_guard, own_home, run_tests, smoke, temp_folders
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

REPO = Path(__file__).resolve().parents[2]
OLD = 3 * 86400


class TempCase(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.base = Path(temporary.name).resolve()

    def dead_pid(self) -> int:
        child = subprocess.Popen([sys.executable, "-c", ""])
        child.wait()
        return child.pid

    def folder(self, name: str, *files: str, age: float = OLD) -> Path:
        path = self.base / name
        path.mkdir()
        when = time.time() - age
        for file in files:
            (path / file).write_text("x")
            os.utime(path / file, (when, when))
        os.utime(path, (when, when))
        return path

    def left(self) -> list[str]:
        return sorted(os.listdir(self.base))


class SweepTests(TempCase):
    def sweep(self, apply: bool, held: set[str] | None = frozenset(), commands: str | None = "ps") -> tuple[int, str]:
        code, lines = temp_folders.sweep(self.base, apply, lambda: held, commands=lambda: commands)
        return code, "\n".join(lines)

    def test_it_takes_our_stale_folders_by_exact_names_and_nothing_else(self) -> None:
        dead = self.dead_pid()
        ours = ["arcanum_nofocus-0a1b2c", "arc-steamwoven-kit-WQ9qzA", "arc-steamwoven-kit-centring-gTFllM", "arc-steamwoven-kit-Inv.Slot_2-broken-aB3dE6",
                "arc-dev-408-KJSnUa", "arcanum-smoke-i8kk90o_", "arcanum-test-home-eqnmu41e", f"arcanum-smoke-{dead}-i8kk90o_", f"arcanum-run-{dead}-i8kk90o_",
                f"arcanum-viewer-automated-{dead}-{'0a' * 16}"]
        others = ["arcanum_nofocus-0a1b2c3", "arcanum_nofocus-XYZ123", "arc-dev-4080-KJSnUa", "arc-ui-6371-notes", "arcanum-smoke-kept-i8kk90o_", "arcanum-smoke-mine", "arc-steamwoven-kit-backup", "arcanum-smoke-captures",
                  "arcanum-steamwoven-movies-me", "tmp.pHoonqojzv", "TRSqau", "com.openai.codex.Dt7a6d", "claude-501"]
        for name in ours + others:
            self.folder(name)
        self.folder("arcanum_nofocus-0a1b2d", "arcanum_nofocus-arm64.o", "arcanum_nofocus-x86_64.out")
        ours.append("arcanum_nofocus-0a1b2d")
        code, text = self.sweep(False)
        self.assertEqual((code, self.left()), (0, sorted(ours + others)), "a dry run removes nothing")
        self.assertIn(f"would remove {len(ours)} of {len(ours + others)} entries", text)
        self.assertNotIn("KJSnUa", text, "it counts and prints no list")
        self.assertEqual(self.sweep(True)[0], 0)
        self.assertEqual(self.left(), sorted(others))

    def test_what_is_in_use_or_young_or_not_a_plain_folder_stays(self) -> None:
        self.folder("arcanum-smoke-young000", age=3600)
        fresh = self.folder("arcanum-smoke-inside00", "log.txt")
        os.utime(fresh / "log.txt")
        self.folder("arcanum-smoke-opened00")
        self.folder("arcanum-smoke-command0")
        self.folder(f"arcanum-smoke-{os.getpid()}-alive000")
        self.folder("arcanum_nofocus-aaaaaa", "arcanum_nofocus-arm64.o", "mine.txt")
        (self.base / "arcanum-smoke-link0000").symlink_to(self.base / "arcanum-smoke-opened00")
        (self.base / "arcanum-smoke-afile000").write_text("")
        before = self.left()
        code, text = self.sweep(True, {str(self.base / "arcanum-smoke-opened00" / "x" / "db")}, f"godot --path {self.base}/arcanum-smoke-command0/main")
        self.assertEqual((code, self.left()), (0, before), text)
        for reason in ("24 hours", "has it open", "command names it", "its process lives", "not clang's", "no plain folder"):
            self.assertIn(reason, text)

    def test_nothing_goes_when_nobody_can_say_what_is_in_use(self) -> None:
        self.folder("arcanum-smoke-i8kk90o_")
        self.assertEqual(self.sweep(True, None)[0], 1)
        self.assertEqual(self.sweep(True, set(), None)[0], 1)
        self.assertEqual(self.left(), ["arcanum-smoke-i8kk90o_"])

    def test_the_viewers_smokes_make_their_folders_only_in_the_isolated_one(self) -> None:
        found = subprocess.run(["git", "-C", str(REPO), "grep", "-lE", r"Directory\.CreateTempSubdirectory\(", "--", "tools/terrain-viewer"], capture_output=True, text=True)
        self.assertEqual(found.stdout, "", "use ViewerAutomatedStorage.TempFolder: a killed viewer runs no finally")
        self.assertIn(f'"{smoke.VIEWER_TEMP_ENV}"', (REPO / "src/Arcanum.Godot/Diagnostics/ViewerAutomatedStorage.cs").read_text(encoding="utf-8"))


class MakerTests(TempCase):
    def child(self, body: str, number: int) -> int:
        """Run Python code in the temporary folder, wait for its word, send the signal, return its exit code."""
        child = subprocess.Popen([sys.executable, "-B", "-c", body], cwd=REPO, stdout=subprocess.PIPE, text=True, env={**os.environ, "TMPDIR": str(self.base)})
        assert child.stdout is not None
        with child.stdout:
            self.assertEqual(child.stdout.readline(), "ready\n")
            child.send_signal(number)
            return child.wait(HANG_GUARD_SECONDS)

    def test_a_stopped_run_removes_its_folder_and_a_killed_ones_goes_with_the_next(self) -> None:
        body = ("import time\nfrom tools.local_dev import temp_folders as t\n"
                "with t.stoppable(), t.folder(t.SMOKE):\n print('ready', flush=True)\n time.sleep(120)\n")
        for number in temp_folders.STOP_SIGNALS:
            self.assertEqual(self.child(body, number), 128 + number)
            self.assertEqual(self.left(), [])
        self.child(body, signal.SIGKILL)
        self.assertEqual(len(self.left()), 1)
        kept = [self.folder("arcanum-smoke-i8kk90o_"), self.folder(f"arcanum-smoke-{os.getpid()}-i8kk90o_"), self.folder(f"arcanum-test-home-{self.dead_pid()}-i8kk90o_")]
        with temp_folders.folder(temp_folders.SMOKE, self.base) as made:
            self.assertEqual(self.left(), sorted([made.name, *(path.name for path in kept)]), "only the same kind's, with the id of a dead process")

    def test_a_smoke_stopped_in_a_step_leaves_nothing(self) -> None:
        body = ("import argparse, os, time\nfrom unittest import mock\nfrom tools.local_dev import run_queue, smoke\nos.environ.pop(run_queue.TICKET_ENV, None)\n"
                "def wait(*a, **k):\n print('ready', flush=True)\n time.sleep(120)\n"
                "step = smoke.Step('main', 'window', ('g',), settings='main')\n"
                "with mock.patch.object(smoke, 'plan', return_value=[step]), mock.patch.object(smoke, 'execute', wait), \\\n"
                "     mock.patch.object(smoke, 'focus_guard_library', return_value=None), mock.patch.object(smoke.os, 'access', return_value=True), \\\n"
                "     mock.patch('builtins.print', lambda *a, **k: os.write(1, b'ready\\n') if a == ('ready',) else None):\n"
                " smoke.run_smoke(argparse.Namespace(target='full', dry_run=False, keep_settings=False, one_at_a_time=True))\n")
        self.assertEqual(self.child(body, signal.SIGTERM), 128 + signal.SIGTERM)
        self.assertEqual(self.left(), [])

    def test_run_tests_stopped_ends_its_test_process_and_removes_the_homes(self) -> None:
        body = ("import os, sys, threading, time\nfrom pathlib import Path\nfrom unittest import mock\nfrom tools.local_dev import run_tests\n"
                "code = \"from tools.local_dev import own_home; import subprocess, sys, time; own_home.use(); subprocess.Popen([sys.executable, '-c', 'import signal, time; signal.signal(15, signal.SIG_IGN); time.sleep(120)']); open('started', 'w').close(); time.sleep(120)\"\n"
                "def tell():\n while not Path(os.environ['TMPDIR'], 'started').exists(): time.sleep(0.05)\n os.write(1, b'ready\\n')\n"
                "threading.Thread(target=tell, daemon=True).start()\n"
                "with mock.patch.object(run_tests, 'command_for', lambda *a: ([sys.executable, '-B', '-c', code.replace(\"'started'\", repr(os.environ['TMPDIR'] + '/started'))], run_tests.ROOT)):\n"
                " run_tests.main(['tools.local_dev.test_tidy'])\n")
        self.assertEqual(self.child(body, signal.SIGTERM), 128 + signal.SIGTERM)
        self.assertEqual(self.left(), ["started"])

    def test_a_home_made_inside_run_tests_lies_in_the_home_it_was_given(self) -> None:
        given = self.folder("arcanum-test-home-12-i8kk90o_")
        with mock.patch.dict(os.environ, {own_home.HOME_ENV: str(given)}), mock.patch.object(own_home.atexit, "register"):
            self.assertEqual(own_home.use().parent, given)
        with mock.patch.dict(os.environ, {own_home.HOME_ENV: "/Users/me/home", "TMPDIR": str(self.base)}), mock.patch.object(own_home.atexit, "register"), \
                mock.patch.object(tempfile, "tempdir", str(self.base)):
            self.assertEqual(own_home.use().parent, self.base, "a home of the machine is no place for a test's")

    def test_the_focus_guards_compiler_works_in_a_folder_that_goes(self) -> None:
        seen: list[str] = []

        def clang(command, **options):
            if "-dynamiclib" in command:
                seen.append(options["env"]["TMPDIR"])
                Path(options["env"]["TMPDIR"], "arcanum_nofocus-0a1b2c").mkdir()
            return subprocess.CompletedProcess(command, 0, "", "")

        with mock.patch.object(tempfile, "tempdir", str(self.base)):
            library, why = focus_guard.build(self.base / "out" / focus_guard.LIBRARY, run=clang, which=lambda name: name, platform="darwin")
        self.assertIsNotNone(library, why)
        self.assertEqual(Path(seen[0]).parent, self.base)
        self.assertEqual(self.left(), ["out"])


if __name__ == "__main__":
    unittest.main()
