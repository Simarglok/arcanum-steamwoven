#!/usr/bin/env python3
"""The reflection meter of the barter cycle arrows (`plate.mpcycle*`, arts 757 and 758): how bright the dome's pale arc is on the screen, kit against original (ARC-UI-4953; the meter ARC-UI-4905 measured with).

**Frames.** The smoke stage `bar` with `ARC_STEAMWOVEN_CYCLE_STATES=1` and `ARC_STEAMWOVEN_VARIANTS=legacy,kit` writes `PREFIX-hud-steamwoven-TAG-WxH-cycle-SIDE-STATE.png` (TAG `legacy` = the original art, `kit` = the kit's plates; SIDE left or
right, STATE idle, hover or pressed) of the follower's barter window; `--frames DIR --prefix PREFIX` names them (the smoke's `ARC_AREA_BAR_CAPTURE` prefix, `c` by default).

**Metric.** Brightness is the Rec. 601 luma (0.299 R + 0.587 G + 0.114 B, 0 to 255) of the pixels of one frame. The reading of a frame is the *brightest n x n pixel square of the arc*, n = round(s) (at least 1), s = the
window's pixels per original unit (2.4, 1.8 and 1.28 at 2560x1440, 1920x1080 and 1024x768: the 800 x 600 window fills the height), the same for the original's frame and the kit's. The arc is the pale line along the dome's upper left rim: a square counts when its
top left is up and left of the dome's centre (`ring_kit.ORIGINAL_DOME`, 11.42 / 11.17 in the 23 x 23 art whose corners are `CORNER`, within 14 units) and its middle lies 6 to 10.5 units from that centre. The mean luma of
the square is its value; the frame's value is the largest. The kit window stands lower than the original's (the follower's art is taller), so the kit frame is read `dy` px lower, the offset `window_shift` finds by matching
the brass band round the dome of the two idle frames (not the dome's own pixels, so a dome that is off its ring shows).
Result per (size, side, state): `delta = kit - original`, limit `LIMIT` = 8 luma (of 255, the bound ARC-UI-4801 set): a larger delta of either sign fails. This is a *brightest-spot* reading, not an average: a gain that
only brightens the rest of the arc does not move it, and one pixel decides on a thin arc. Numbers of ARC-UI-4801 (a local script, now lost) are not comparable with these.
"""
from __future__ import annotations

import argparse
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import pngio, ring_kit  # noqa: E402

LIMIT = 8.0                                   # luma: |kit - original| of the brightest spot
SIZES = ("2560x1440", "1920x1080", "1024x768")
SIDES = ("left", "right")
RING_IN, RING_OUT = 11.2, 13.5                 # units from the dome's centre: the brass band round the dome, which `window_shift` matches (no dome pixel: the dome's own offset must not hide in the match)
MATCH_LIMIT = 30.0                            # luma: the mean difference of the band at the best shift; a worse match is no match (real kit and original frames at the best shift: 20.1 to 21.3, the two windows' brass differs a little)
SHIFT_X = 3                                   # px: how far sideways the kit window may stand
LIT = 40                                      # luma: the band's pixels in a match are above this in both frames: the near-black dome and ring outline are left out, so a dome that stands off its ring does not drag the match along
STATES = ("idle", "hover", "pressed")
CORNER = {"left": (155.0, 55.0), "right": (253.0, 55.0)}   # the art's top left in the 800 x 600 window (`AreaBarterArtLayout.CycleLeft` and `CycleRight`)
DOME = ring_kit.ORIGINAL_DOME[757]
R_MIN, R_MAX = 6.0, 10.5                      # units from the dome's centre: the region of the arc


class MeterError(Exception):
    pass


def geom(w: int, h: int) -> tuple[float, float, float]:
    """(px per unit, x and y of the 800 x 600 window's top left) of a viewport."""
    s = min(w / 800, h / 600)
    return s, (w - 800 * s) / 2, (h - 600 * s) / 2


def luma_plane(image: pngio.Image) -> list[list[float]]:
    d, w = image.data, image.w
    return [[0.299 * d[i] + 0.587 * d[i + 1] + 0.114 * d[i + 2] for i in range(y * w * 4, (y + 1) * w * 4, 4)] for y in range(image.h)]


def square_side(w: int, h: int) -> int:
    """The square's side in px: one unit rounded to whole pixels (at least 1)."""
    return max(1, round(geom(w, h)[0]))


def peak(luma: list[list[float]], w: int, h: int, side: str, dy: float = 0.0) -> tuple[float, tuple[int, int]] | None:
    """(mean luma, top left px) of the brightest n x n pixel square of the arc, n = `square_side`. The square's middle lies between R_MIN and R_MAX units from the dome's centre, and the square's top left in the dome's upper
    left quarter (the arc is the pale line along the upper left rim). `dy` px: how far lower the frame's window stands than the original's (0 for an original frame)."""
    s, ox, oy = geom(w, h)
    n = square_side(w, h)
    cx = ox + (CORNER[side][0] + DOME[0]) * s
    cy = oy + dy + (CORNER[side][1] + DOME[1]) * s
    best = None
    for y in range(int(cy - 14 * s), int(cy)):
        for x in range(int(cx - 14 * s), int(cx)):
            if not (R_MIN <= math.hypot(x + n / 2 - cx, y + n / 2 - cy) / s <= R_MAX) or y < 0 or x < 0 or y + n > h or x + n > w:
                continue
            m = sum(sum(luma[yy][x:x + n]) for yy in range(y, y + n)) / (n * n)
            if best is None or m > best[0]:
                best = m, (x, y)
    return best


def window_shift(original: pngio.Image, kit: pngio.Image, side: str) -> tuple[int, int]:
    """(dx, dy) px: how far the kit frame's window stands right and down of the original's, found by matching the brass band round the dome (`RING_IN` to `RING_OUT` units out) of the two idle frames; ARC-UI-4905's script matched 8.5 to 12 units, which takes dome pixels in and read the left arrow 1 px high at 2560x1440."""
    w, h = original.w, original.h
    s, ox, oy = geom(w, h)
    a, b = luma_plane(original), luma_plane(kit)
    cx = round(ox + (CORNER[side][0] + DOME[0]) * s)
    cy = round(oy + (CORNER[side][1] + DOME[1]) * s)
    r = int(RING_OUT * s)
    ring = [(x, y) for y in range(-r, r) for x in range(-r, r) if RING_IN * s <= math.hypot(x + 0.5, y + 0.5) <= RING_OUT * s and (x + y) % 2 == 0]
    ref = [a[cy + y][cx + x] for x, y in ring]
    best = None
    for dy in range(0, int(120 * s)):
        if cy + dy + r > h:
            break
        for dx in range(-SHIFT_X, SHIFT_X + 1):
            diffs = [abs(p - q) for p, q in ((p, b[cy + dy + y][cx + dx + x]) for p, (x, y) in zip(ref, ring)) if p >= LIT and q >= LIT]
            if len(diffs) < len(ring) / 2:
                continue
            score = sum(diffs) / len(diffs)
            if best is None or score < best[0]:
                best = score, dx, dy
    if best is None:
        raise MeterError("the frame is too small to match the window")
    if best[0] > MATCH_LIMIT:
        raise MeterError(f"the two frames' brass band does not match (mean luma difference {best[0]:.1f} at best, limit {MATCH_LIMIT:g}): the kit window is higher than the original's, more than {SHIFT_X} px sideways, or not the same window")
    return best[1], best[2]


def frame_path(folder: Path, prefix: str, tag: str, size: str, side: str, state: str) -> Path:
    return folder / f"{prefix}-hud-steamwoven-{tag}-{size}-cycle-{side}-{state}.png"


def read_frame(path: Path) -> pngio.Image:
    try:
        return pngio.read(path)
    except (OSError, pngio.PngError) as error:
        raise MeterError(f"{path.name}: {error}") from error


def measure(folder: Path, prefix: str, sizes: tuple[str, ...] = SIZES) -> list[dict]:
    """One row per (size, side, state): the original's and the kit's brightest spot and their difference."""
    rows = []
    for size in sizes:
        w, h = map(int, size.split("x"))
        for side in SIDES:
            idle = read_frame(frame_path(folder, prefix, "legacy", size, side, "idle")), read_frame(frame_path(folder, prefix, "kit", size, side, "idle"))
            _, dy = window_shift(idle[0], idle[1], side)
            for state in STATES:
                original = luma_plane(read_frame(frame_path(folder, prefix, "legacy", size, side, state)))
                kit = luma_plane(read_frame(frame_path(folder, prefix, "kit", size, side, state)))
                o, k = peak(original, w, h, side), peak(kit, w, h, side, dy)
                if o is None or k is None:
                    raise MeterError(f"{size} {side} {state}: no pixel in the arc's region")
                rows.append({"size": size, "side": side, "state": state, "original": o[0], "kit": k[0], "delta": k[0] - o[0], "shift": dy, "pass": abs(k[0] - o[0]) <= LIMIT})
    return rows


def table(rows: list[dict]) -> str:
    lines = ["| size | side | state | original | kit | delta | result |", "|---|---|---|---|---|---|---|"]
    lines += [f"| {r['size']} | {r['side']} | {r['state']} | {r['original']:.1f} | {r['kit']:.1f} | {r['delta']:+.1f} | {'pass' if r['pass'] else 'FAIL'} |" for r in rows]
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--frames", type=Path, required=True, help="folder of the smoke's cycle frames")
    parser.add_argument("--prefix", default="c", help="the frames' prefix (ARC_AREA_BAR_CAPTURE's file name part)")
    parser.add_argument("--sizes", default=",".join(SIZES))
    args = parser.parse_args(argv)
    try:
        rows = measure(args.frames, args.prefix, tuple(args.sizes.split(",")))
    except MeterError as error:
        print(f"reflection_meter: {error}", file=sys.stderr)
        return 2
    print(table(rows))
    failed = [r for r in rows if not r["pass"]]
    print(f"\n{len(rows)} readings, {len(failed)} outside +-{LIMIT:g} luma")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
