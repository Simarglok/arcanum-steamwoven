"""ARC-DEV-4808: private tool venvs are one folder per lock hash, immutable once complete and installed atomically under a lock."""
from __future__ import annotations

import multiprocessing
import os
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.schematics import schematic  # noqa: E402
from tools.steamwoven_ui.shared import venv_guard  # noqa: E402


class FakeBuilder:
    """Stands in for venv.EnvBuilder: a folder with the interpreter file, and a pause a test can hold the install in."""
    pause = 0.0

    def __init__(self, **kwargs) -> None:
        pass

    def create(self, path) -> None:
        (Path(path) / "bin").mkdir(parents=True)
        (Path(path) / "bin" / "python3").write_text("fake")
        time.sleep(FakeBuilder.pause)


def install(environment: str, data: bytes, pause: float, queue) -> None:
    FakeBuilder.pause = pause
    with mock.patch.object(venv_guard.venv, "EnvBuilder", FakeBuilder), mock.patch.object(venv_guard.subprocess, "call", return_value=0):
        venv_guard.ensure_venv(Path(environment), data, "test", override=False)
    queue.put((environment, "done"))


class VenvGuardTests(unittest.TestCase):
    def ensure(self, environment: Path, data: bytes, override: bool = False, code: int = 0) -> Path:
        with mock.patch.object(venv_guard.venv, "EnvBuilder", FakeBuilder), mock.patch.object(venv_guard.subprocess, "call", return_value=code):
            return venv_guard.ensure_venv(environment, data, "test", override=override)

    def test_two_locks_get_two_folders_and_the_same_lock_the_same_one(self) -> None:
        root = Path("/x")
        self.assertNotEqual(venv_guard.hashed_venv(root, b"a"), venv_guard.hashed_venv(root, b"b"))
        self.assertEqual(venv_guard.hashed_venv(root, b"a"), venv_guard.hashed_venv(root, b"a"))

    def test_two_processes_with_different_lock_hashes_install_side_by_side(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            first, second = (venv_guard.hashed_venv(root, d) for d in (b"one", b"two"))
            queue = multiprocessing.Queue()
            procs = [multiprocessing.Process(target=install, args=(str(env), data, 0.3, queue)) for env, data in ((first, b"one"), (second, b"two"))]
            for p in procs:
                p.start()
            for p in procs:
                p.join(20)
            self.assertEqual([0, 0], [p.exitcode for p in procs])
            self.assertTrue(venv_guard.is_complete(first, b"one"))
            self.assertTrue(venv_guard.is_complete(second, b"two"))  # neither removed the other's folder

    def test_two_processes_with_one_lock_hash_install_once_and_both_succeed(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            environment = Path(tmp) / "v"
            queue = multiprocessing.Queue()
            procs = [multiprocessing.Process(target=install, args=(str(environment), b"x", 0.3, queue)) for _ in range(2)]
            for p in procs:
                p.start()
            for p in procs:
                p.join(20)
            self.assertEqual([0, 0], [p.exitcode for p in procs])
            self.assertTrue(venv_guard.is_complete(environment, b"x"))
            self.assertEqual([], [p.name for p in environment.parent.glob("v.tmp-*")])

    def test_a_second_caller_of_the_same_hash_does_not_reinstall(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            environment = Path(tmp) / "v"
            with mock.patch.object(venv_guard.venv, "EnvBuilder", FakeBuilder), mock.patch.object(venv_guard.subprocess, "call", return_value=0) as call:
                venv_guard.ensure_venv(environment, b"x", "test", override=False)
                venv_guard.ensure_venv(environment, b"x", "test", override=False)
            self.assertEqual(call.call_count, 1)

    def test_a_foreign_sibling_survives_and_a_foreign_destination_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            sibling = Path(tmp) / "v.tmp-production"
            sibling.mkdir()
            (sibling / "keep").write_text("foreign")
            environment = Path(tmp) / "v"
            self.ensure(environment, b"x")
            self.assertTrue((sibling / "keep").is_file())
            foreign = Path(tmp) / "w"
            foreign.mkdir()
            (foreign / "keep").write_text("foreign")
            for override in (False, True):
                with self.assertRaises(SystemExit):
                    self.ensure(foreign, b"x", override=override)
            self.assertTrue((foreign / "keep").is_file())

    def test_the_install_banner_goes_to_stderr_not_stdout(self) -> None:
        import contextlib
        import io
        with tempfile.TemporaryDirectory() as tmp:
            out, err = io.StringIO(), io.StringIO()
            with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
                self.ensure(Path(tmp) / "v", b"x")
            self.assertEqual(out.getvalue(), "")
            self.assertIn("installing", err.getvalue())

    def test_the_schematic_resolver_prints_exactly_the_interpreter_path(self) -> None:
        import contextlib
        import io
        with tempfile.TemporaryDirectory() as tmp, mock.patch.dict(os.environ, {"ARCANUM_SCHEMATIC_VENV": str(Path(tmp) / "v")}):
            out = io.StringIO()
            with mock.patch.object(venv_guard.venv, "EnvBuilder", FakeBuilder), mock.patch.object(venv_guard.subprocess, "call", return_value=0), \
                    contextlib.redirect_stdout(out), contextlib.redirect_stderr(io.StringIO()):
                path = schematic.venv_python()
                print(path)
            self.assertEqual(out.getvalue(), f"{Path(tmp) / 'v' / 'bin' / 'python3'}\n")

    def test_hd_font_lock_drift_gives_another_folder_not_a_replacement(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            first = self.ensure(venv_guard.hashed_venv(Path(tmp), b"lock A"), b"lock A")
            second = self.ensure(venv_guard.hashed_venv(Path(tmp), b"lock B"), b"lock B")  # the lock changed: a new folder
            self.assertNotEqual(first, second)
            self.assertTrue(first.exists() and second.exists())

    def test_an_interrupted_install_leaves_no_venv_and_the_next_one_installs(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            environment = Path(tmp) / "v"
            with self.assertRaises(SystemExit):
                self.ensure(environment, b"x", code=1)  # the pip step fails
            self.assertFalse(environment.exists())
            self.assertEqual([], list(Path(tmp).glob("v.tmp-*")))  # the failed install removed its own staging folder
            debris = Path(tmp) / "v.tmp-killed"
            (debris / "venv").mkdir(parents=True)  # as a killed process leaves it: ignored
            self.ensure(environment, b"x")
            self.assertTrue(venv_guard.is_complete(environment, b"x"))

    def test_a_complete_venv_is_never_touched_and_a_stale_override_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            environment = Path(tmp) / "v"
            self.ensure(environment, b"x")
            (environment / "marker").write_text("in use")
            self.ensure(environment, b"x", override=True)
            self.assertTrue((environment / "marker").is_file())
            with self.assertRaises(SystemExit):
                self.ensure(environment, b"changed", override=True)  # another lock on the same override path
            self.assertTrue((environment / "marker").is_file())

    def test_the_schematic_venv_folder_follows_its_lock_hash_and_a_relative_override_is_anchored(self) -> None:
        with mock.patch.dict(os.environ):
            os.environ.pop("ARCANUM_SCHEMATIC_VENV", None)
            self.assertEqual(schematic.venv_path().name, venv_guard.lock_hash(schematic.LOCK.read_bytes()))
            os.environ["ARCANUM_SCHEMATIC_VENV"] = "local/rel"
            previous = os.getcwd()
            os.chdir(schematic.REPO / "tools")  # another caller folder gives the same path
            try:
                self.assertEqual(schematic.venv_path(), schematic.REPO / "local" / "rel")
            finally:
                os.chdir(previous)
            os.environ["ARCANUM_SCHEMATIC_VENV"] = "/abs/v"
            self.assertEqual(schematic.venv_path(), Path("/abs/v"))

    def test_a_second_caller_of_one_venv_waits_for_the_lock(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            environment = Path(tmp) / "venv"
            events: list[str] = []

            def other() -> None:
                with venv_guard.venv_lock(environment):
                    events.append("other")

            with venv_guard.venv_lock(environment):
                thread = threading.Thread(target=other)
                thread.start()
                time.sleep(0.3)
                events.append("first-done")
            thread.join(5)
            self.assertEqual(events, ["first-done", "other"])


if __name__ == "__main__":
    unittest.main()
