"""ARC-DEV-4808: private tool venvs are one folder per lock hash and installed under a lock."""
from __future__ import annotations

import os
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
import schematic  # noqa: E402
import venv_guard  # noqa: E402


class VenvGuardTests(unittest.TestCase):
    def test_two_locks_get_two_folders_and_the_same_lock_the_same_one(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            a, b, c = (Path(tmp) / n for n in ("a.lock", "b.lock", "c.lock"))
            a.write_text("numpy==1\n"); b.write_text("numpy==2\n"); c.write_text("numpy==1\n")
            root = Path(tmp) / "venvs"
            self.assertNotEqual(venv_guard.hashed_venv(root, a), venv_guard.hashed_venv(root, b))
            self.assertEqual(venv_guard.hashed_venv(root, a), venv_guard.hashed_venv(root, c))

    def test_the_schematic_venv_folder_follows_its_lock_hash(self) -> None:
        with mock.patch.dict(os.environ, {}, clear=False):
            os.environ.pop("ARCANUM_SCHEMATIC_VENV", None)
            self.assertEqual(schematic.venv_path().name, venv_guard.lock_hash(schematic.LOCK))
        with tempfile.TemporaryDirectory() as tmp, mock.patch.dict(os.environ, {"ARCANUM_SCHEMATIC_VENV": tmp}):
            self.assertEqual(schematic.venv_path(), Path(tmp))

    def test_two_callers_with_different_lock_hashes_never_touch_each_others_venv(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            first, second = (root / "venvs" / h for h in ("aaa", "bbb"))
            first.mkdir(parents=True)
            (first / "keep").write_text("in use")
            with venv_guard.venv_lock(second):  # the second caller installs under its own lock
                second.mkdir()
            self.assertTrue((first / "keep").is_file())
            self.assertTrue(second.is_dir())

    def test_a_second_caller_of_one_venv_waits_for_the_install(self) -> None:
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
