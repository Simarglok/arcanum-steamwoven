"""ARC-DEV-6405: no tool writes the shared Steamwoven kit but `kit_install.py`, which copies what it replaces first.

Many kit tools write their masters and records to the shared kit when they get no `--out`. This guard, set by the package, and by `pngio.py` and
`prompt_library.py` for a tool run as a script beside them, refuses that at the moment a file of `masters/`, `baked/`, `provenance/rule/` or `provenance/fit/` of the main checkout's
`local/steamwoven-ui` is opened for writing, replaced or removed. The other folders of `provenance/` hold what image generation notes about its own runs, and stay open to it.
"""
from __future__ import annotations

from collections.abc import Iterator
import contextlib
import functools
import os
import re
import sys

SHARED = re.compile(r"(.*)/local/steamwoven-ui/(?:masters|baked|provenance/(?:rule|fit))(?:/.*)?", re.DOTALL)
WRITING = os.O_WRONLY | os.O_RDWR | os.O_CREAT | os.O_TRUNC | os.O_APPEND
STATE: dict[str, int] = sys.__dict__.setdefault("_steamwoven_kit_guard", {"allowed": 0, "hooks": 0})  # one, whether this file is loaded as a module of the package or beside a script


class SharedKitError(OSError):
    """A tool was about to write the shared kit."""


@functools.cache
def _main_checkout() -> str:
    try:
        from tools.steamwoven_ui import prompt_library
    except ImportError:  # run as a script
        import prompt_library  # type: ignore
    return os.path.realpath(prompt_library.main_checkout())


def is_shared(path: object) -> bool:
    """Whether the path lies in the guarded folders of the shared kit."""
    if isinstance(path, int) or not isinstance(path, (str, bytes, os.PathLike)):
        return False
    whole = os.path.abspath(os.fsdecode(path))
    whole = os.path.join(os.path.realpath(os.path.dirname(whole)), os.path.basename(whole))
    match = SHARED.fullmatch(whole)
    return match is not None and os.path.realpath(match[1]) == _main_checkout()


@contextlib.contextmanager
def writing() -> Iterator[None]:
    """`kit_install.py` holds the kit's lock."""
    STATE["allowed"] += 1
    try:
        yield
    finally:
        STATE["allowed"] -= 1


def _hook(event: str, args: tuple) -> None:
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
        raise SharedKitError(f"{os.fsdecode(paths[-1])} is in the shared kit, which only tools/steamwoven_ui/kit_install.py writes: build into the task's folder "
                             "(--out, --masters, or --local-root with a copy of the kit) and install with `kit_install.py parts`")


def install() -> None:
    if not STATE["hooks"]:
        STATE["hooks"] = 1
        sys.addaudithook(_hook)
