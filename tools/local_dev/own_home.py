"""ARC-DEV-5658: a test process never reads the machine's own state: the owner's playing mode, launch queue, run settings, smoke history.

All of it lives in the local home or in the queue's variables. `run_tests.py` starts every test process with a fresh local home (so a new
test cannot forget it); a module whose tests reach that state without a home of their own also calls `use()`, for a run by hand:

    from tools.local_dev import own_home
    own_home.use()
"""
from __future__ import annotations

import atexit
from collections.abc import Mapping
import os
from pathlib import Path
import shutil

from tools.local_dev import menubar, run_queue, temp_folders

HOME_ENV = "ARCANUM_LOCAL_HOME"
# The caller's queue settings. Its ticket stays: a test inside `./arcanum run` clears that itself (docs/workflow/toolchain.md).
SETTINGS = (run_queue.LANES_ENV, run_queue.GAME_ROOTS_ENV, run_queue.AUTO_PLAYING_ENV, run_queue.SLEEP_WATCH_ENV,
            run_queue.TAKE_FOCUS_ENV, run_queue.WINDOWED_ENV, menubar.ENV)


def environment(home: Path, base: Mapping[str, str]) -> dict[str, str]:
    """`base` with `home` as the local home and without the caller's queue settings."""
    return {**{name: value for name, value in base.items() if name not in SETTINGS}, HOME_ENV: str(home)}


def use() -> Path:
    """Give this process a fresh local home until it ends: inside the home run_tests.py gave it, which goes also when this process is killed."""
    given = Path(os.environ.get(HOME_ENV) or os.devnull)
    ours = given.is_dir() and temp_folders.PATTERNS[temp_folders.TEST_HOME].fullmatch(given.name) is not None
    home = temp_folders.make(temp_folders.TEST_HOME, given if ours else None)
    atexit.register(shutil.rmtree, home, ignore_errors=True)
    for name in SETTINGS:
        os.environ.pop(name, None)
    os.environ[HOME_ENV] = str(home)
    return home
