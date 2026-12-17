"""ARC-DEV-4808: the lock and the folder naming shared by every private tool venv (schematic, hd_font, font_pilot).

A venv lives in the main checkout's ignored `local/`, one folder per lock hash, so a branch with another lock never replaces the venv a
different branch is using; one lock file `<venv>.lock` beside it serialises the install (and, for a runner, the use) of that folder.
"""
from __future__ import annotations

import contextlib
import fcntl
import hashlib
from pathlib import Path


def lock_hash(lock_file: Path) -> str:
    """The short hash of a requirements lock: the name of its venv folder."""
    return hashlib.sha256(lock_file.read_bytes()).hexdigest()[:12]


def hashed_venv(root: Path, lock_file: Path) -> Path:
    """`<root>/<lock hash>`: the venv folder of this lock (another lock never touches it)."""
    return root / lock_hash(lock_file)


@contextlib.contextmanager
def venv_lock(environment: Path):
    """One process at a time makes (and, when held longer, uses) a venv: a lock file `<venv>.lock` beside it, outside the folder a tool may
    replace, keyed by the resolved path so two worktrees sharing one path share the lock; appended to, never truncated."""
    resolved = environment.resolve()
    guard_path = resolved.with_name(resolved.name + ".lock")
    guard_path.parent.mkdir(parents=True, exist_ok=True)
    with open(guard_path, "a") as guard:
        fcntl.flock(guard, fcntl.LOCK_EX)
        yield
