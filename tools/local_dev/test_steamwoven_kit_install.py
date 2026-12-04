"""ARC-DEV-3475: the kit install tool's tests (tools/steamwoven_ui/test_kit_install.py) run in the batched `run_tests.py` set,
which only reads this folder."""
from tools.steamwoven_ui.test_kit_install import *  # noqa: F401,F403
