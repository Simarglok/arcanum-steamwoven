"""ARC-UI-4226: clears what is left of the original's socket arc around the round buttons of a strip board (`board.intbotom`).

    python3 -B tools/steamwoven_ui/socket_arc_clean.py IN.png OUT.png [--report]

The board's openings under the four round buttons were cut and the wood around them repainted, but a dark curve of the original's own socket
shadow stays at some of them, beyond the brass ring that the strip lays over the opening (at the lower right of Schematics, fainter at Combat),
and shows as a second ring beside the first. For each button this tool finds, in the ring of radii `INNER` to `OUTER` original units around the
button's centre, the pixels that are darker than their own row of wood by more than `DROP` (the wood's grain runs along the rows) and paints them with
that wood (the row's upper-quartile colour of the same neighbourhood), 3 master px wider than the dark mask so no edge stays. Nothing outside the ring of
radii is touched. `--report` prints the dark pixels per button before and after. Reads and writes local files only; no art in git.
"""
from __future__ import annotations

import argparse
import math
import sys
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import pngio  # noqa: E402

MASTER_PER_UNIT = 3.6
# Centres of the four round buttons of the bottom strip, in original units from the strip's corner (the 39-unit art's middle).
CENTRES = ((105.5, 35.5), (712.5, 34.5), (668.5, 72.5), (712.5, 117.5))
INNER = 24.0      # units: the brass ring's own edge lies at 25; what is darker from here out is the arc
OUTER = 31.5      # units: the repainted wood of the opening ends at about 29
DROP = 22.0       # luma below the row's wood (the natural grain reaches about 15; the arc is 35 to 70 below)
WINDOW = 10.0     # units: half the row stretch the wood is read over
GROW = 3          # master px
HOLE_ALPHA = 128  # alpha below this is the opening or outside the board: not wood


@dataclass(frozen=True)
class Result:
    image: pngio.Image
    dark_before: tuple[int, ...]   # dark pixels per button
    dark_after: tuple[int, ...]


def luma(p: tuple[int, int, int, int]) -> float:
    return (299 * p[0] + 587 * p[1] + 114 * p[2]) / 1000.0


def _zone(image: pngio.Image, cx: float, cy: float, inner: float, outer: float) -> list[tuple[int, int]]:
    out = []
    for y in range(max(0, int(cy - outer * MASTER_PER_UNIT) - 1), min(image.h, int(cy + outer * MASTER_PER_UNIT) + 2)):
        for x in range(max(0, int(cx - outer * MASTER_PER_UNIT) - 1), min(image.w, int(cx + outer * MASTER_PER_UNIT) + 2)):
            r = math.hypot(x + 0.5 - cx, y + 0.5 - cy) / MASTER_PER_UNIT
            if inner <= r <= outer and image.pixel(x, y)[3] >= HOLE_ALPHA:
                out.append((x, y))
    return out


def _row_wood(image: pngio.Image, x: int, y: int, half: int) -> tuple[float, tuple[int, int, int, int]] | None:
    """The upper-quartile luma of the row's wood around x, and a pixel of it."""
    row = [(luma(p), p) for p in (image.pixel(i, y) for i in range(max(0, x - half), min(image.w, x + half + 1))) if p[3] >= HOLE_ALPHA]
    if len(row) < 4:
        return None
    row.sort(key=lambda t: t[0])
    return row[(3 * len(row)) // 4]


def dark_pixels(image: pngio.Image, cx: float, cy: float, drop: float = DROP) -> set[tuple[int, int]]:
    half = int(WINDOW * MASTER_PER_UNIT)
    found = set()
    for x, y in _zone(image, cx, cy, INNER, OUTER):
        wood = _row_wood(image, x, y, half)
        if wood is not None and luma(image.pixel(x, y)) < wood[0] - drop:
            found.add((x, y))
    return found


def clean(image: pngio.Image, centres=CENTRES, drop: float = DROP) -> Result:
    out = pngio.Image(image.w, image.h, bytearray(image.data), image.source_alpha)
    half = int(WINDOW * MASTER_PER_UNIT)
    before, after = [], []
    for ux, uy in centres:
        cx, cy = ux * MASTER_PER_UNIT, uy * MASTER_PER_UNIT
        dark = dark_pixels(image, cx, cy, drop)
        before.append(len(dark))
        grown = set(dark)
        for x, y in dark:
            for dx in range(-GROW, GROW + 1):
                for dy in range(-GROW, GROW + 1):
                    grown.add((x + dx, y + dy))
        zone = set(_zone(image, cx, cy, INNER, OUTER))
        for x, y in sorted(grown & zone):
            wood = _row_wood(image, x, y, half)   # read from the untouched image: the dark pixels are below the quartile
            if wood is not None:
                i = (y * out.w + x) * 4
                out.data[i:i + 3] = bytes(wood[1][:3])
        after.append(len(dark_pixels(out, cx, cy, drop)))
    return Result(out, tuple(before), tuple(after))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("source")
    parser.add_argument("out")
    parser.add_argument("--report", action="store_true")
    args = parser.parse_args(argv)
    result = clean(pngio.read(args.source))
    pngio.write(args.out, result.image)
    if args.report:
        print("dark pixels per button before:", result.dark_before, "after:", result.dark_after)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
