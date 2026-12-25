"""ARC-UI-3189: the lower brass lip of the top strip's five centre slots (`board.inttop`), repaired from the neighbouring slots.

    python3 -B tools/steamwoven_ui/slot_lip_repair.py IN.png OUT.png

The wood generated for the strip left pieces of the original's pixels in the lip under three of the five openings: under the first and the fifth a lighter
band stands in the dark gap above the line for most of its length, with a step where it starts and ends, and under the third small light specks sit in
that gap. The openings stand PITCH master px apart to the pixel, so the lip of the fourth slot, a clean one, is laid over the bad ones, shifted by whole
pitches: no generation and no resampling. The painted side bars stand a pixel or two off that pitch (`left`, `right` of a piece), so the copy shifts by
that much toward its ends and meets the slot's own bars. Its tone follows the slot it is laid on, by gains per colour channel read from the slot's own
picture against the source's: one for the brass line, one for each side bar (from the bar above the piece), and for the wood and the dark foot below the
line a gain per row that runs from the wood just left of the piece to the wood just right of it. The piece fades into the slot's own picture over FEATHER px on every side but the strip's foot. The alpha and every pixel outside the pieces are
unchanged. Reads and writes local files only; no art in git.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import pngio  # noqa: E402

SIZE = (2880, 150)
FIRST, PITCH, OPENING_W = 1012, 180, 115    # the first opening's left column, the step to the next one, its width (master px)
OPENING_FOOT = 127                          # the first row below the opening
TOP = 118                                   # the piece fades in down the side bars and is whole at the opening's foot
LINE = (133, 136)                           # rows of the brass line, for the gain
BAR_ROWS = (106, 118)                       # rows of the side bars above the piece, for their gain
WOOD = 10                                   # px beside the piece the wood's gain is read over
LEFT, RIGHT = 12, 18                        # px of the piece beyond the opening's columns
FEATHER = 8


@dataclass(frozen=True)
class Piece:
    slot: int      # 0..4, the slot repaired
    source: int    # the good slot it is taken from
    foot: int      # the piece's last row + 1; it fades out over the FEATHER rows above it, except at the strip's own foot
    left: int = 0  # px the slot's own left bar stands off the source's, and its right bar
    right: int = 0


# Slots 1 and 5 carry the stray band down to the strip's foot; slot 3 has only the specks above the line.
PIECES = (Piece(0, 3, 150, left=-2), Piece(2, 3, 143), Piece(4, 3, 150, right=1))


class LipError(Exception):
    pass


def opening_x(slot: int) -> int:
    return FIRST + PITCH * slot


def _mean(image: pngio.Image, slot: int, channel: int, columns: tuple[int, int], rows: tuple[int, int]) -> float:
    """The mean of a channel over columns (from the opening's left) and rows, the transparent pixels left out."""
    x0, total, count = opening_x(slot), 0, 0
    for y in range(max(0, rows[0]), min(image.h, rows[1])):
        for x in range(x0 + columns[0], x0 + columns[1]):
            i = (y * image.w + x) * 4
            if image.data[i + 3]:
                total, count = total + image.data[i + channel], count + 1
    return total / count if count else 1.0


class Tone:
    """The gains of one piece."""

    def __init__(self, image: pngio.Image, piece: Piece):
        def ratio(channel: int, columns: tuple[int, int], rows: tuple[int, int], shift: int = 0) -> float:
            moved = (columns[0] - shift, columns[1] - shift)
            return _mean(image, piece.slot, channel, columns, rows) / max(1.0, _mean(image, piece.source, channel, moved, rows))

        self.line = [ratio(c, (16, OPENING_W - 8), LINE) for c in range(3)]
        self.bars = ([ratio(c, (-7, 0), BAR_ROWS, piece.left) for c in range(3)], [ratio(c, (OPENING_W, OPENING_W + 7), BAR_ROWS, piece.right) for c in range(3)])
        self.wood = {y: ([ratio(c, (-LEFT - WOOD, -LEFT), (y - 1, y + 2)) for c in range(3)],
                         [ratio(c, (OPENING_W + RIGHT, OPENING_W + RIGHT + WOOD), (y - 1, y + 2)) for c in range(3)]) for y in range(LINE[1], piece.foot)}

    def gain(self, x: int, y: int, channel: int) -> float:
        line = self.line[channel]
        if y >= LINE[1]:
            left, right = self.wood[y]
            across = min(1.0, max(0.0, (x + LEFT) / (OPENING_W + LEFT + RIGHT)))
            share, other = min(1.0, (y - LINE[1] + 1) / 3), left[channel] * (1 - across) + right[channel] * across
        elif 0 <= x < OPENING_W:
            return line
        else:
            share, other = min(1.0, max(0, LINE[0] - y) / 6), self.bars[x >= OPENING_W][channel]
        return line * (1 - share) + other * share


def weight(piece: Piece, x: int, y: int) -> float:
    """The share of the source at column `x` (from the opening's left) and row `y`."""
    side = min(x + LEFT, OPENING_W + RIGHT - 1 - x) + 1
    share = min(1.0, side / (FEATHER + 1)) * min(1.0, (y - TOP + 1) / (FEATHER + 1))
    if piece.foot < SIZE[1]:
        share *= min(1.0, (piece.foot - y) / (FEATHER + 1))
    return max(0.0, share)


def offset(piece: Piece, x: int) -> int:
    """How far the source is shifted at column `x`: `left` at the left bar, `right` at the right one, stepping down to 0 by one px along the line."""
    half = OPENING_W // 2
    whole, reach = (piece.left, half - x) if x < half else (piece.right, x - half)
    return round(whole * min(1.0, reach / (half - 8)))


def repair(image: pngio.Image, pieces=PIECES) -> pngio.Image:
    if (image.w, image.h) != SIZE:
        raise LipError(f"the strip is {image.w} x {image.h}, {SIZE[0]} x {SIZE[1]} is needed")
    out = pngio.Image(image.w, image.h, bytearray(image.data), image.source_alpha)
    for piece in pieces:
        tone = Tone(image, piece)
        x0, shift = opening_x(piece.slot), PITCH * (piece.source - piece.slot)
        for y in range(TOP, piece.foot):
            for x in range(-LEFT, OPENING_W + RIGHT):
                t = (y * image.w + x0 + x) * 4
                if image.data[t + 3] != image.data[t + shift * 4 + 3]:
                    raise LipError(f"slot {piece.slot + 1} and slot {piece.source + 1} differ in shape at x {x0 + x}, y {y}: the strip is not the one this tool knows")
                s = t + (shift - offset(piece, x)) * 4
                if not image.data[t + 3] or not image.data[s + 3]:
                    continue
                w = weight(piece, x, y)
                for c in range(3):
                    out.data[t + c] = max(0, min(255, round(image.data[t + c] * (1 - w) + image.data[s + c] * tone.gain(x, y, c) * w)))
    return out


def gap_light(image: pngio.Image, slot: int) -> int:
    """The brightest luma in the dark gap between the opening and the brass line (rows OPENING_FOOT + 1 to + 3): what a stray piece shows as."""
    x0 = opening_x(slot)
    best = 0
    for y in range(OPENING_FOOT + 1, OPENING_FOOT + 4):
        for x in range(x0 + 8, x0 + OPENING_W - 6):
            i = (y * image.w + x) * 4
            best = max(best, (299 * image.data[i] + 587 * image.data[i + 1] + 114 * image.data[i + 2]) // 1000)
    return best


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("source", type=Path)
    parser.add_argument("out", type=Path)
    args = parser.parse_args(argv)
    image = pngio.read(args.source)
    fixed = repair(image)
    pngio.write(args.out, fixed)
    print("light in the gap under slots 1 to 5, before:", [gap_light(image, s) for s in range(5)], "after:", [gap_light(fixed, s) for s in range(5)])
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
