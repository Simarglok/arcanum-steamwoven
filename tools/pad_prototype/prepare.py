"""ARC-DEV-7081: `./arcanum pad-prototype` makes the page for the gamepad's look and handling ready and prints its path.

The page (index.html) is tracked and opens by a double click, also without this. What git may not hold are the frames and figures with the original
game's art: `sources.json` names them for each scene, and they are copied from the image archive of the main checkout into the ignored
`local/pad-prototype/art/<scene>/` of this checkout. Without the archive the page shows a simple scene of our own and says so.
How to work with the page: docs/ui/console-interface/pad-prototype.md.
"""
from __future__ import annotations

import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path("tools/pad_prototype")
LOCAL = Path("local/pad-prototype")
MARKER = "made-by-pad_prototype.txt"  # ./arcanum tidy removes the folder only with this file in it
PNG = b"\x89PNG\r\n\x1a\n"


def sources(root: Path = ROOT) -> dict[str, dict]:
    return json.loads((root / HERE / "sources.json").read_text("utf-8"))


def bring(archive: Path, root: Path = ROOT) -> dict[str, list[str]]:
    """Copy every picture the archive has; the scenes with the names that are missing (an empty list: the scene is whole)."""
    missing: dict[str, list[str]] = {}
    for scene, source in sources(root).items():
        folder = root / LOCAL / "art" / scene
        folder.mkdir(parents=True, exist_ok=True)
        (root / LOCAL / MARKER).write_text("Copies of pictures with the original game's art, made by ./arcanum pad-prototype. Never into git.\n", "utf-8")
        missing[scene] = []
        for name in source["names"]:
            picture, mine = archive / source["from"] / f"{name}.png", folder / f"{name}.png"
            try:
                with picture.open("rb") as file:
                    whole = file.read(len(PNG)) == PNG
            except OSError:
                whole = False
            if whole:
                spare = mine.with_suffix(".part")
                shutil.copyfile(picture, spare)
                os.replace(spare, mine)
            elif not mine.is_file():
                missing[scene].append(name)
    return missing


def run(archive: Path, root: Path = ROOT, check: bool = False) -> int:
    for scene, names in bring(archive, root).items():
        if names:
            print(f"{scene}: {len(names)} of {len(sources(root)[scene]['names'])} pictures are neither here nor in {archive / sources(root)[scene]['from']}: a simple scene of our own stands in")
    print(root / HERE / "index.html", flush=True)
    if not check:
        return 0
    node = shutil.which("node")
    if node is None:
        print("the checks need Node 22 or later", file=sys.stderr)
        return 1
    return subprocess.call([node, str(root / HERE / "check.mjs")])
