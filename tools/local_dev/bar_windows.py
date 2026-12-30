"""The chosen windows of the `bar` smoke stage: `./arcanum smoke pr --stages bar --windows inventory,loot,barter`.

A picture task needs a few frames of one window, not the whole stage. Such a run opens only the named windows, writes the
full stage's file names and ends with a line of its own. It is never the `bar` stage: the step asks for no stage, so its
journal entry names none, and it is marked `custom` like every pinned run (smoke_verify counts neither). (ARC-DEV-5929)
"""
from __future__ import annotations

from pathlib import Path
import re
from typing import Mapping, Sequence

ROOT = Path(__file__).resolve().parents[2]
SOURCE = Path("tools/terrain-viewer/Godot/TerrainViewerBarWindowCapture.cs")
STAGE = "bar"
ENV = "ARC_AREA_BAR_WINDOWS"
LOOK_ENV = "ARC_AREA_BAR_STEAMWOVEN"
CAPTURE_ENV = "ARC_AREA_BAR_CAPTURE"
PACK_ENV = "ARC_HD_PACK"
VARIANTS_ENV, SOURCES = "ARC_STEAMWOVEN_VARIANTS", "sources"  # the walk over every window (ARC-UI-6762) ends the same way
DONE = "ARC-DEV-5929 bar windows captured:"  # the viewer's line at the end of such a run


def known() -> tuple[str, ...]:
    """The names the viewer accepts (BarWindowNames), so a typo fails here before its run waits for the queue."""
    found = re.search(r"BarWindowNames\s*=\s*\[([^\]]*)\]", (ROOT / SOURCE).read_text(encoding="utf-8"))
    if found is None:
        raise ValueError(f"cannot read the window names from {SOURCE}")
    return tuple(re.findall(r'"([^"]+)"', found.group(1)))


def chosen(extra: Sequence[tuple[str, str]]) -> bool:
    given = dict(extra)
    return bool(given.get(ENV)) or given.get(VARIANTS_ENV) == SOURCES


def variables(windows: str | None, extra: Sequence[tuple[str, str]], stages: str | None, zones: bool,
              pack: Path | None) -> tuple[tuple[str, str], ...]:
    """The viewer's variables of the request, with those a capture run needs; `extra` as it is without chosen windows."""
    given: Mapping[str, str] = dict(extra)
    if windows is None:
        windows = given.get(ENV)
    if windows is None:
        if given.get(VARIANTS_ENV) == SOURCES and (stages != STAGE or zones):
            raise ValueError(f"{VARIANTS_ENV}={SOURCES} goes with `--stages {STAGE}` alone: the walk leaves the party and the menus as they are")
        return tuple(extra)
    names = tuple(dict.fromkeys(name.strip() for name in windows.split(",") if name.strip()))
    unknown = [name for name in names if name not in known()]
    if not names or unknown:
        raise ValueError(f"unknown window {', '.join(unknown) or repr(windows)} (known: {', '.join(known())})")
    if stages != STAGE or zones:
        raise ValueError(f"--windows goes with `--stages {STAGE}` alone: it captures windows and runs no stage")
    if not given.get(CAPTURE_ENV):
        raise ValueError(f"--windows needs --env {CAPTURE_ENV}=PREFIX, the start of the pictures' file names")
    if not given.get(PACK_ENV) and pack is None:
        raise ValueError(f"--windows needs an HD pack: none is installed, give --env {PACK_ENV}=FOLDER")
    added = {ENV: ",".join(names), LOOK_ENV: "1", **({} if given.get(PACK_ENV) else {PACK_ENV: str(pack)})}
    return (*((name, value) for name, value in extra if name not in added), *added.items())
