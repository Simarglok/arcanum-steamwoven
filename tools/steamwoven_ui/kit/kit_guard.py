"""ARC-DEV-6405: no tool writes the shared Steamwoven kit but `kit_install.py`, which copies what it replaces first.
ARC-DEV-6951: no tool makes a working folder there whose name holds no task code (`folder_names.py`).

Many kit tools write their masters and records to the shared kit when they get no `--out`. This guard, set by the package before any tool
of it loads, refuses that at the moment a file of `masters/`, `baked/`, `provenance/rule/` or `provenance/fit/` of the main checkout's
`local/steamwoven-ui` is opened for writing, replaced or removed. The other folders of `provenance/` hold what image generation notes about its own runs, and stay open to it.
"""
from __future__ import annotations

from collections.abc import Iterator
import contextlib
import functools
import os
import re
from pathlib import Path
import sys

from tools.local_dev import folder_names

SHARED = re.compile(r"(.*)/local/steamwoven-ui/(?:masters|baked|provenance/(?:rule|fit))(?:/.*)?", re.DOTALL)
WORKING = re.compile(rf"((.*)/local/(?:steamwoven-ui/(?:{'|'.join(folder_names.WORKING)})|(?:.*/)?{folder_names.PACK_OUT})/([^/]+))(?:/.*)?", re.DOTALL)
WRITING = os.O_WRONLY | os.O_RDWR | os.O_CREAT | os.O_TRUNC | os.O_APPEND
STATE: dict[str, int] = sys.__dict__.setdefault("_steamwoven_kit_guard", {"allowed": 0, "hooks": 0})  # one for the whole process
REPLACED: set[str] = set()  # working folders this process took away: it may make them again


class SharedKitError(OSError):
    """A tool was about to write the shared kit."""


class FolderNameError(OSError):
    """A tool was about to make a working folder that names no task."""


@functools.cache
def _main_checkout() -> str:
    from tools.steamwoven_ui.codex import prompt_library
    return os.path.realpath(prompt_library.main_checkout())


def is_shared(path: object) -> bool:
    """Whether the path lies in the guarded folders of the shared kit."""
    if isinstance(path, int) or not isinstance(path, (str, bytes, os.PathLike)):
        return False
    whole = os.path.abspath(os.fsdecode(path))
    whole = os.path.join(os.path.realpath(os.path.dirname(whole)), os.path.basename(whole))
    match = SHARED.fullmatch(whole)
    return match is not None and os.path.realpath(match[1]) == _main_checkout()


def working_folder(path: object) -> Path | None:
    """The folder directly below inbox/, outbox/, codex-work/, work/ or pack-out/ of the main checkout that the path is or lies in."""
    if isinstance(path, int) or not isinstance(path, (str, bytes, os.PathLike)):
        return None
    match = WORKING.fullmatch(os.path.realpath(os.fsdecode(path)))
    return Path(match[1]) if match and match[2] == _main_checkout() else None


def _check_new(path: object) -> None:
    folder = working_folder(path)
    if folder is None or folder.name.startswith("."):  # a hidden name is a folder in the making: its last name is judged at the rename
        return
    here = folder.parent
    beside = [here.parent / name / folder.name for name in folder_names.BATCHES] if here.name in folder_names.WORKING else []  # an old batch goes on, in work/ too
    known = str(folder) in REPLACED or any(place.exists() for place in (folder, *beside))
    if why := folder_names.refusal(folder, known):
        raise FolderNameError(why)


@contextlib.contextmanager
def writing() -> Iterator[None]:
    """`kit_install.py` holds the kit's lock."""
    STATE["allowed"] += 1
    try:
        yield
    finally:
        STATE["allowed"] -= 1


def _hook(event: str, args: tuple) -> None:
    if event == "os.mkdir":
        return _check_new(args[0])
    if event == "os.rename" and os.path.isdir(args[0]):
        _check_new(args[1])
    if event in ("os.rename", "shutil.rmtree") and (gone := working_folder(args[0])) and gone.is_dir() \
            and os.path.realpath(os.fsdecode(args[0])) == str(gone):
        REPLACED.add(str(gone))
    if event == "open":
        paths = args[:1] if isinstance(args[2], int) and args[2] & WRITING else ()
    elif event == "os.rename":
        paths = args[:2]
    elif event in ("os.remove", "os.truncate", "shutil.rmtree"):
        paths = args[:1]
    elif event in ("os.link", "os.symlink"):
        paths = args[1:2]
    else:
        return
    if not STATE["allowed"] and any(is_shared(path) for path in paths):
        raise SharedKitError(f"{os.fsdecode(paths[-1])} is in the shared kit, which only tools/steamwoven_ui/kit/kit_install.py writes: build into the task's folder "
                             "(--out, --masters, or --local-root with a copy of the kit) and install with `kit_install.py parts`")


def install() -> None:
    if not STATE["hooks"]:
        STATE["hooks"] = 1
        sys.addaudithook(_hook)
