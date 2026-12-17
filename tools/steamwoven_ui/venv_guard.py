"""ARC-DEV-4808: the lock, folder naming and atomic install shared by the private tool venvs (schematic, font_pilot; hd_font's folder).

A venv lives in the main checkout's ignored `local/`, one folder per lock hash, and is immutable once complete (a changed lock is another
folder), so nothing ever removes a venv another caller is using. It is installed into a temporary sibling folder under the lock file
`<venv>.lock` and renamed into place when complete, so an interrupted install leaves only a temp folder, removed by the next installer.
"""
from __future__ import annotations

import contextlib
import fcntl
import hashlib
import os
import shutil
import subprocess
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


def ensure_venv(environment: Path, data: bytes, label: str, *, override: bool, install_pip: bool = True) -> Path:
    """The interpreter of `environment`, installed from the lock bytes `data` when absent. A complete venv is never touched; an override path
    whose stamp does not match is refused (never reinstalled), a default (hashed) folder that is incomplete is replaced under the lock."""
    python = environment / "bin" / "python3"
    if is_complete(environment, data):
        return python
    with venv_lock(environment):
        if is_complete(environment, data):  # another caller finished while this one waited
            return python
        if environment.exists() or environment.is_symlink():
            if override:
                raise SystemExit(f"{label}: {environment} exists but does not match the current lock (stamp); it is never replaced, "
                                 "remove it or point the override elsewhere")
            shutil.rmtree(environment)  # a hashed folder only appears by an atomic rename, so an incomplete one is foreign debris
        for leftover in environment.parent.glob(environment.name + ".tmp-*"):
            shutil.rmtree(leftover, ignore_errors=True)
        temp = environment.with_name(f"{environment.name}.tmp-{os.getpid()}")
        print(f"{label}: installing the locked dependencies into {environment}", flush=True)
        try:
            venv.EnvBuilder(clear=False, with_pip=install_pip).create(temp)
            requirements = temp.with_name(temp.name + ".requirements")
            requirements.write_bytes(data)  # the install reads the same bytes the hash came from
            try:
                code = subprocess.call([str(temp / "bin" / "python3"), "-m", "pip", "install", "--quiet", "--disable-pip-version-check",
                                        "--no-input", "--require-hashes", "--only-binary=:all:", "--no-deps", "-r", str(requirements)])
            finally:
                requirements.unlink(missing_ok=True)
            if code != 0:
                raise SystemExit(f"{label}: installing the locked dependencies failed (network or an unsupported platform)")
            (temp / STAMP).write_text(hashlib.sha256(data).hexdigest() + "\n")
            os.rename(temp, environment)
        finally:
            shutil.rmtree(temp, ignore_errors=True)
    return python
