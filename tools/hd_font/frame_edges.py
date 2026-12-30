#!/usr/bin/env python3
"""ARC-UI-6527: finds HD font frames that were cut from their sheet at the wrong place.

    python3 -B tools/hd_font/frame_edges.py [--game /Applications/Arcanum] [--pack PACK] [--art morph30font ...]

Compares every frame of every font of the pack's interface/fonts with the original's frame, side by side:
  cut    the HD ink touches a side of the frame although the original leaves that side empty (a letter cut off, or a piece of a neighbour)
  lost   the original's ink reaches a side at full strength and the HD frame has nothing there (an accent that was left out)
Reads the player's own files, writes nothing and prints numbers and names only. Exit code 1 when a frame is `cut`. Standard library only.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "research"), str(HERE.parents[1])]
import artfont  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402

PACK = Path.home() / "Library/Application Support/Arcanum Steamwoven Game/hd-packs/interface-redraw-4x"
FOLDER = "interface/fonts/"
SIDES = ("top", "bottom", "left", "right")
INK = 96     # HD cover (of 255) on the outermost texels that counts as ink running into the side
FAINT = 24   # the original's cover on that side up to which it is empty (its softest edge steps are 16)
FULL = 200   # the original's cover that says a stroke really reaches the side


def sides(cover: bytes, width: int, height: int, depth: int = 1) -> dict[str, int]:
    """The strongest cover within `depth` pixels of each side."""
    rows = [cover[y * width:(y + 1) * width] for y in range(height)]
    return {"top": max(map(max, rows[:depth])), "bottom": max(map(max, rows[-depth:])),
            "left": max(max(r[:depth]) for r in rows), "right": max(max(r[-depth:]) for r in rows)}


def findings(original: bytes, width: int, height: int, hd: bytes, scale: int) -> list[tuple[str, str]]:
    """(cut or lost, side) for one frame; `hd` is the cover at `scale` times the size."""
    if len(original) != width * height or len(hd) != width * height * scale * scale:
        raise ValueError("a cover does not have the size of its frame")
    own, outer, near = sides(original, width, height), sides(hd, width * scale, height * scale), sides(hd, width * scale, height * scale, scale)
    return [("cut", s) for s in SIDES if outer[s] >= INK and own[s] <= FAINT] + [("lost", s) for s in SIDES if own[s] >= FULL and near[s] <= FAINT]


def pack_fonts(pack: Path) -> dict[str, tuple[str, dict[int, dict]]]:
    """font folder -> (SHA-256 of its ART, frame -> manifest entry)."""
    fonts: dict[str, tuple[str, dict[int, dict]]] = {}
    for entry in json.loads((pack / "manifest.json").read_text(encoding="utf-8"))["entries"]:
        if entry.get("kind") == "sprite" and entry["file"].startswith(FOLDER):
            fonts.setdefault(entry["file"].split("/")[-2], (entry["art"]["sha256"], {}))[1][entry["frame"]] = entry
    return fonts


def original_art(content: "artfont.Content", name: str, digest: str) -> tuple:
    for path in (artfont.INTERFACE_FOLDER + name + ".art", "art/" + name.removeprefix("tig-") + ".art"):
        found = content.find(path)
        if found is not None and hashlib.sha256(found[0]).hexdigest() == digest:
            return artfont.decode_font_art(found[0], name)
    raise artfont.FontError(f"{name}: no installed ART has the SHA-256 the pack was made from")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--game", type=Path, default=Path("/Applications/Arcanum"))
    parser.add_argument("--pack", type=Path, default=PACK)
    parser.add_argument("--art", nargs="*", help="only these font folders (default: all)")
    args = parser.parse_args(argv)
    content, fonts = artfont.Content(artfont.discover_sources(args.game)), pack_fonts(args.pack)
    unknown = sorted(set(args.art or ()) - set(fonts))
    if unknown or not fonts:
        print(f"FAIL the pack has no font {', '.join(unknown) or 'at all'}")
        return 2
    total = {"cut": 0, "lost": 0}
    checked = absent = 0
    for name in sorted(args.art or fonts):
        digest, entries = fonts[name]
        frames = original_art(content, name, digest)
        found: dict[str, list[str]] = {"cut": [], "lost": []}
        for index, entry in sorted(entries.items()):
            frame, image = frames[index], pngio.read(args.pack / entry["file"])
            scale = image.w // frame.width
            for kind, side in findings(frame.red, frame.width, frame.height, bytes(image.data[0::4]), scale):
                found[kind].append(f"0x{index + 31:02X} {side}")
        checked += len(entries)
        absent += len(frames) - len(entries)
        for kind, rows in found.items():
            total[kind] += len(rows)
            if rows:
                print(f"{name} {kind}: {', '.join(rows)}")
    print(f"{'FAIL' if total['cut'] else 'PASS'} frame edges: {checked} frames of {len(args.art or fonts)} fonts, {total['cut']} cut, {total['lost']} lost; {absent} frames are not in the pack (the original's are drawn)")
    return 1 if total["cut"] else 0


if __name__ == "__main__":
    sys.exit(main())
