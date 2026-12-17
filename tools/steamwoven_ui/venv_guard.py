"""ARC-DEV-4808: the lock, folder naming and atomic install shared by the private tool venvs (schematic, font_pilot; hd_font's folder).

A venv lives in the main checkout's ignored `local/`, one folder per lock hash, and is immutable once complete (a changed lock is another
folder), so nothing ever removes a venv another caller is using. It is installed into a temporary sibling folder under the lock file
`<venv>.lock` in a private staging folder and renamed into place when complete, so an interrupted install leaves only an ignored staging folder.
A venv pointed at by hand at another hash's default folder is not a supported setup.
"""
from __future__ import annotations

import contextlib
import fcntl
import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
import venv
from pathlib import Path

STAMP = "lock.sha256"


def lock_hash(data: bytes) -> str:
    """The short hash of a requirements lock (its bytes, read once by the caller): the name of its venv folder."""
    return hashlib.sha256(data).hexdigest()[:12]


def hashed_venv(root: Path, data: bytes) -> Path:
    """`<root>/<lock hash>`: the venv folder of this lock (another lock never touches it)."""
    return root / lock_hash(data)


@contextlib.contextmanager
def venv_lock(environment: Path):
    """One process at a time makes a venv: a lock file `<venv>.lock` beside it, keyed by the resolved path, appended to, never truncated."""
    resolved = environment.resolve()
    guard_path = resolved.with_name(resolved.name + ".lock")
    guard_path.parent.mkdir(parents=True, exist_ok=True)
    with open(guard_path, "a") as guard:
        fcntl.flock(guard, fcntl.LOCK_EX)
        yield


def is_complete(environment: Path, data: bytes) -> bool:
    stamp = environment / STAMP
    return (environment / "bin" / "python3").exists() and stamp.is_file() and stamp.read_text().strip() == hashlib.sha256(data).hexdigest()


def ensure_venv(environment: Path, data: bytes, label: str, *, override: bool) -> Path:
    """The interpreter of `environment`, installed from the lock bytes `data` when the folder is absent. A complete venv is never touched and
    nothing but this call's own private staging folder is ever deleted: an existing destination that is not a complete venv for this lock
    (a stale override, foreign content) is refused with a message. Progress goes to stderr (stdout may be a captured path)."""
    python = environment / "bin" / "python3"
    if is_complete(environment, data):
        return python
    with venv_lock(environment):
        if is_complete(environment, data):  # another caller finished while this one waited
            return python
        if environment.exists() or environment.is_symlink():
            raise SystemExit(f"{label}: {environment} exists but is not a complete venv for the current lock; it is never replaced"
                             + (" (an override path: remove it or point the override elsewhere)" if override else " (remove it by hand)"))
        environment.parent.mkdir(parents=True, exist_ok=True)
        stage = Path(tempfile.mkdtemp(prefix=environment.name + ".tmp-", dir=environment.parent))  # exclusive and private: only this is deleted
        print(f"{label}: installing the locked dependencies into {environment}", file=sys.stderr, flush=True)
        try:
            built = stage / "venv"
            venv.EnvBuilder(clear=False, with_pip=True).create(built)
            requirements = stage / "requirements.lock"
            requirements.write_bytes(data)  # the install reads the same bytes the hash came from
            if subprocess.call([str(built / "bin" / "python3"), "-m", "pip", "install", "--quiet", "--disable-pip-version-check", "--no-input",
                                "--require-hashes", "--only-binary=:all:", "--no-deps", "-r", str(requirements)],
                               stdout=sys.stderr) != 0:
                raise SystemExit(f"{label}: installing the locked dependencies failed (network or an unsupported platform)")
            (built / STAMP).write_text(hashlib.sha256(data).hexdigest() + "\n")
            os.rename(built, environment)
        finally:
            shutil.rmtree(stage, ignore_errors=True)
    return python
