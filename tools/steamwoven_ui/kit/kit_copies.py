"""ARC-DEV-6405: the copies of the shared Steamwoven kit that are made before anything writes into it.

Owner decision 2026-12-27 (docs/workflow/local-data.md#copies-of-the-shared-kit-arc-dev-6405):

- `backup-pre-NAME/` (`-2`, `-3`): the files one run replaces, with `copy.json` (what is replaced and what is added), `kit-before.sha` and
  `kit-after.sha` (the hashes of the whole kit). `kit_install.py restore backup-pre-NAME` puts the kit back.
- `backup-full-YYYY-MM-DD/`: the whole kit, made once a day before the first write of that day, compared by hashes, with `kit.sha`.

Both are made under the kit's lock by `kit_install.py`; `./arcanum tidy --kit-copies` (tools/local_dev/kit_copies_tidy.py) removes old ones.
"""
from __future__ import annotations

from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time

from tools.steamwoven_ui.kit import bake

KIT_FOLDERS = ("masters", "baked", "provenance")  # what an install may write, and what is compared before and after
FULL_NAME = re.compile(r"backup-full-(\d{4}-\d{2}-\d{2})")
PARTIAL_PREFIX = "backup-pre-"
FULL_HASHES, BEFORE_HASHES, AFTER_HASHES, RECORD = "kit.sha", "kit-before.sha", "kit-after.sha", "copy.json"


class InstallError(Exception):
    """The install did not happen, or it did and something is wrong; the text says which."""


def file_hash(path: Path) -> str | None:
    return bake.sha256(path.read_bytes()) if path.is_file() else None


def hash_files(paths: list[Path]) -> list[str | None]:
    with ThreadPoolExecutor(8) as pool:
        return list(pool.map(file_hash, paths))


def tree(root: Path) -> dict[str, str]:
    """Path -> content hash of every file of the kit's folders, but for the bake's lock."""
    paths = [path for folder in KIT_FOLDERS for path in sorted((root / folder).rglob("*")) if path.is_file() and path.name != bake.LOCK_NAME]
    return dict(zip((path.relative_to(root).as_posix() for path in paths), hash_files(paths)))


def write_hashes(path: Path, hashes: dict[str, str]) -> None:
    path.write_text("".join(f"{digest}  {name}\n" for name, digest in hashes.items()), encoding="utf-8")


def read_hashes(path: Path) -> dict[str, str] | None:
    """What `write_hashes` wrote; None when there is no such file."""
    try:
        lines = path.read_text(encoding="utf-8").splitlines()
    except OSError:
        return None
    found = {}
    for line in lines:
        digest, gap, name = line.partition("  ")
        if not gap or not re.fullmatch(r"[0-9a-f]{64}", digest) or name.startswith("/") or ".." in Path(name).parts or Path(name).parts[0] not in KIT_FOLDERS:
            raise InstallError(f"{path} is no list of the kit's hashes: {line[:100]!r}")
        found[name] = digest
    return found


def _copy_folder(source: Path, target: Path) -> None:
    """Copy a folder with its times. On APFS as clones: they take no space until the kit's own file is replaced (`cp -c` copies in full elsewhere)."""
    if sys.platform == "darwin":
        done = subprocess.run(["/bin/cp", "-c", "-R", "-p", str(source), str(target)], capture_output=True, text=True)
        if done.returncode != 0:
            raise OSError((done.stderr.strip().splitlines() or [f"cp ended with {done.returncode}"])[-1])
    else:
        shutil.copytree(source, target)


def daily_full_copy(root: Path, before: dict[str, str], today: str | None = None) -> str | None:
    """Make today's full copy when there is none and return its name; None when it is there. `before` is `tree(root)`, read under the lock the
    caller holds. InstallError, with nothing left behind, when the copy cannot be made or differs from the kit."""
    target = root / f"backup-full-{today or time.strftime('%Y-%m-%d')}"
    if (target / FULL_HASHES).is_file():
        return None
    if target.exists():
        raise InstallError(f"{target} is there and is no finished full copy (no {FULL_HASHES}); nothing written: look at it and move it away")
    part = root / f".{target.name}.part"  # only a killed run leaves one: the lock is held
    try:
        for left in root.glob(".backup-full-*.part"):
            shutil.rmtree(left, ignore_errors=True)
        part.mkdir()
        for folder in KIT_FOLDERS:
            if (root / folder).is_dir():
                _copy_folder(root / folder, part / folder)
        (part / "baked" / bake.LOCK_NAME).unlink(missing_ok=True)
        copied = tree(part)
        if copied != before:
            wrong = sorted(name for name in copied.keys() | before.keys() if copied.get(name) != before.get(name))
            raise InstallError(f"it differs from the kit in {len(wrong)} files, the first: {wrong[0]}")
        write_hashes(part / FULL_HASHES, before)
        part.rename(target)
    except BaseException as error:
        shutil.rmtree(part, ignore_errors=True)
        if isinstance(error, (OSError, InstallError)):
            raise InstallError(f"the full copy of the day cannot be made, nothing written: {error}") from error
        raise
    return target.name


def partial_copy(root: Path, name: str, before: dict[str, str], touched: list[str]) -> Path:
    """Copy the files of `touched` that the kit holds to a new `backup-pre-NAME[-N]/` and record the others as added; the folder."""
    number, folder = 1, root / f"{PARTIAL_PREFIX}{name}"
    while folder.exists():
        number += 1
        folder = root / f"{PARTIAL_PREFIX}{name}-{number}"
    replaced = sorted(path for path in touched if path in before)
    folder.mkdir()
    try:
        for path in replaced:
            (folder / path).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(root / path, folder / path)
            if file_hash(folder / path) != before[path]:
                raise InstallError(f"the backup of {path} differs from the kit; nothing written, the kit is as it was")
        write_hashes(folder / BEFORE_HASHES, before)
        (folder / RECORD).write_text(json.dumps({"made": time.strftime("%Y-%m-%dT%H:%M:%S%z"), "replaced": replaced,
                                                 "added": sorted(path for path in touched if path not in before)}, indent=1) + "\n", encoding="utf-8")
    except BaseException as error:
        shutil.rmtree(folder, ignore_errors=True)
        if isinstance(error, OSError):
            raise InstallError(f"the backup cannot be made, nothing written: {error}") from error
        raise
    return folder
