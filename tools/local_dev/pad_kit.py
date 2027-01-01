"""The kit of the gamepad interface an exported viewer carries (ARC-GPAD-7027), for every export of it, as text_fonts.py does it for the fonts.

res:// cannot reach assets/, so the files of assets/pad-kit are copied into the exported project's pad-kit/ with the same names and ".bin" behind
them: Godot then imports none, and the preset's include_filter exports the folder. Runs on the system's Python 3.9, which validate-macos.sh uses.
"""
from __future__ import annotations

from pathlib import Path
import re
import shutil

ROOT = Path("assets/pad-kit")
TARGET = "pad-kit"
PACKED = ".bin"  # the viewer's PadKitFiles names the folder and the ending too; a unit test compares them
README = Path("README.md")
NAMES = re.compile(r"parts\.json|style/[a-z]+\.json|themes/[a-z]+/(?:theme\.json|[a-z]+(?:\.[a-z]+)*\.png)")


class PadKitError(Exception):
    pass


def files(source: Path) -> tuple[Path, ...]:
    """Every file of the kit by its name there; the page about it stays at home. A file of another kind fails: what lies here goes to every player."""
    found = sorted(path.relative_to(source / ROOT) for path in (source / ROOT).rglob("*") if path.is_file() and path.name != ".DS_Store")
    strange = [path.as_posix() for path in found if path != README and not NAMES.fullmatch(path.as_posix())]
    if strange:
        raise PadKitError(f"{ROOT / strange[0]} is no file of the gamepad's kit")
    return tuple(path for path in found if path != README)


def place(source: Path, project: Path) -> None:
    """The kit of the checkout `source`, copied into its Godot project `project`. A commit without one is older than it: its interface is drawn plainly."""
    if not (source / ROOT).is_dir():
        return
    for path in files(source):
        target = source / project / TARGET / path.parent / (path.name + PACKED)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source / ROOT / path, target)
