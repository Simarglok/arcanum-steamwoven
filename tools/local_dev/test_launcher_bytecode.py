"""ARC-DEV-5019: the launcher writes no bytecode, so a command after `tidy --apply` leaves no __pycache__."""
from __future__ import annotations

from pathlib import Path
import unittest

LAUNCHER = Path(__file__).resolve().parents[2] / "arcanum"


class LauncherBytecodeTests(unittest.TestCase):
    def test_bytecode_off_before_local_dev_import(self):
        text = LAUNCHER.read_text()
        flag = text.index("sys.dont_write_bytecode = True")
        self.assertLess(flag, text.index("from tools.local_dev import"))


if __name__ == "__main__":
    unittest.main()
