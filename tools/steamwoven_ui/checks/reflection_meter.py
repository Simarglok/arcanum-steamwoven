#!/usr/bin/env python3
"""The reflection meter of the barter cycle arrows (`plate.mpcycle*`, arts 757 and 758): how bright the dome's pale arc is on the screen, kit against original (ARC-UI-4953; the meter ARC-UI-4905 measured with).

**Frames.** The smoke stage `bar` with `ARC_STEAMWOVEN_CYCLE_STATES=1` and `ARC_STEAMWOVEN_VARIANTS=legacy,kit` writes `PREFIX-hud-steamwoven-TAG-WxH-cycle-SIDE-STATE.png` (TAG `legacy` = the original art, `kit` = the kit's plates; SIDE left or
right, STATE idle, hover or pressed) of the follower's barter window; `--frames DIR --prefix PREFIX` names them (the smoke's `ARC_AREA_BAR_CAPTURE` prefix, `c` by default).

**Metric.** Brightness is the Rec. 601 luma (0.299 R + 0.587 G + 0.114 B, 0 to 255) of the pixels of one frame. The reading of a frame is the *brightest n x n pixel square of the arc*, n = round(s) (at least 1), s = the
window's pixels per original unit (2.4, 1.8 and 1.28 at 2560x1440, 1920x1080 and 1024x768: the 800 x 600 window fills the height), the same for the original's frame and the kit's. The arc is the pale line along the dome's upper left rim: a square counts when its
top left is up and left of the dome's centre (`ring_kit.ORIGINAL_DOME`, 11.42 / 11.17 in the 23 x 23 art whose corners are `CORNER`, within 14 units) and its middle lies 6 to 10.5 units from that centre. The mean luma of
the square is its value; the frame's value is the largest. Neither window need stand at the viewport's top (the game puts it 41 units down, between the strips), so each idle frame's brass ring is found by its shape and
colour first (`ring_place`: a brass band darker inside and beyond on most rays; wood, flat ground and a one-sided brass edge are none), and the kit's offset from the original is read by matching the ring's outer part of the two idle frames there
(`window_shift`; not the dome's own pixels, so a dome that is off its ring shows).
Result per (size, side, state): `delta = kit - original`, limit `LIMIT` = 8 luma (of 255, the bound ARC-UI-4801 set): a larger delta of either sign fails. This is a *brightest-spot* reading, not an average: a gain that
only brightens the rest of the arc does not move it, and one pixel decides on a thin arc. Numbers of ARC-UI-4801 (a local script, now lost) are not comparable with these.
"""
from __future__ import annotations

import argparse
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.controls import ring_kit  # noqa: E402

LIMIT = 8.0                                   # luma: |kit - original| of the brightest spot
SIZES = ("2560x1440", "1920x1080", "1024x768")
SIDES = ("left", "right")
RING_IN, RING_OUT = 13.0, 17.5                 # units from the dome's centre: the outer part of the ring, its groove and rim, which `window_shift` matches (a dome 11 units wide does not reach it, so a dome off its ring does not drag the match along)
MATCH_LIMIT = 30.0                            # luma: the mean difference of that part at the best place; a worse match is no match (real kit and original frames: 11 to 15)
RING_BAND, RING_INSIDE, RING_BEYOND = 12.3, 9.5, 19.0   # units from the dome's centre: the middle of the brass band, the dark dome inside it, the ground beyond the ring's outer rim
RING_RAYS = 48
RING_STEP = 12.0                              # red less blue: how much more brass a ray's band is than what lies inside and beyond it
RING_CONTRAST = 25.0                          # red less blue: least mean of that difference that is a ring
RING_SHARE = 0.6                              # least part of the rays with that step
FINE = 2.0                                    # units: how far from the kit's found ring the match looks
SHIFT_X = 3                                   # px: how far sideways a window may stand
LIT = 40                                      # luma: the band's pixels in a match are above this in both frames: the near-black outline is left out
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


def ring_contrast(image: pngio.Image, side: str, cx: float, cy: float) -> tuple[float, float]:
    """(contrast, share) of a brass ring round (cx, cy) px. On `RING_RAYS` rays that leave out the side where the ring joins the window's brass, the brass colour (red less blue, 0 to 255) at `RING_BAND` units is compared with the colour inside
    (`RING_INSIDE`) and beyond the ring (`RING_BEYOND`). `contrast` is the lesser of the two mean differences, `share` the part of the rays that stand `RING_STEP` above both. Flat ground reads 0, wood has no band; (0, 0) when a ray leaves the frame."""
    s = geom(image.w, image.h)[0]
    w, h, data = image.w, image.h, image.data
    outward = -1 if side == "left" else 1
    inside = beyond = 0.0
    count = clear = 0
    for k in range(RING_RAYS):
        cos, sin = math.cos(k * math.tau / RING_RAYS), math.sin(k * math.tau / RING_RAYS)
        if cos * outward < -0.3:
            continue
        colour = []
        for r in (RING_BAND, RING_INSIDE, RING_BEYOND):
            x, y = math.floor(cx + r * s * cos), math.floor(cy + r * s * sin)
            if not (0 <= x < w and 0 <= y < h):
                return 0.0, 0.0
            i = (y * w + x) * 4
            colour.append(data[i] - data[i + 2])
        p, q = colour[0] - colour[1], colour[0] - colour[2]
        inside, beyond, count, clear = inside + p, beyond + q, count + 1, clear + (min(p, q) >= RING_STEP)
    return min(inside, beyond) / count, clear / count


def dome_home(w: int, h: int, side: str) -> tuple[float, float]:
    """The dome's centre in px when the 800 x 600 window stands at the viewport's place of `geom`."""
    s, ox, oy = geom(w, h)
    return ox + (CORNER[side][0] + DOME[0]) * s, oy + (CORNER[side][1] + DOME[1]) * s


def ring_place(image: pngio.Image, side: str) -> tuple[int, int]:
    """(x, y) px: how far right and down of `dome_home` the frame's own brass ring stands. Found by the ring's shape and colour alone (`ring_contrast`), up to 120 units down; the place is the middle of the contrast's whole peak, not its best
    pixel, which the uneven light moves by a pixel. MeterError when nothing there is a ring, or the ring stands more than `SHIFT_X` px sideways."""
    s = geom(image.w, image.h)[0]
    cx, cy = dome_home(image.w, image.h, side)
    step, fine = max(1, int(s)), math.ceil(FINE * s)

    def contrast(dx: int, dy: int) -> float:
        value, share = ring_contrast(image, side, cx + dx, cy + dy)
        return value if share >= RING_SHARE else 0.0

    best, bx, by = max((contrast(dx, dy), dx, dy) for dy in range(0, int(120 * s), step) for dx in range(-SHIFT_X - step, SHIFT_X + step + 1, step))
    around = [(contrast(bx + x, by + y), bx + x, by + y) for y in range(-fine, fine + 1) for x in range(-fine, fine + 1)] if best else []
    top = max(around)[0] if around else 0.0
    if top < RING_CONTRAST:
        raise MeterError(f"no brass ring in the frame ({side} arrow; contrast {top:.1f} at best, at least {RING_CONTRAST:g} is a ring)")
    peak_part = [(c - top / 2, x, y) for c, x, y in around if c > top / 2]
    weight = sum(c for c, _, _ in peak_part)
    x, y = (round(sum(p[0] * p[axis] for p in peak_part) / weight) for axis in (1, 2))
    if abs(x) > SHIFT_X or y < 0:
        raise MeterError(f"the {side} arrow's ring stands {x}, {y} px from its place (at most {SHIFT_X} px sideways, and not higher)")
    return x, y


def window_shift(original: pngio.Image, kit: pngio.Image, side: str, place: tuple[int, int] | None = None) -> tuple[int, int]:
    """(dx, dy) px: how far the kit frame's window stands right and down of the original's. The ring is found in each frame by itself (`ring_place`; `place` is the original's when the caller has it), then the ring's outer part (`RING_IN` to
    `RING_OUT` units out) of the two idle frames is matched within `FINE` units of the kit's ring only. So a piece of wood that happens to be as bright is never a match (ARC-DEV-5595)."""
    w, h = original.w, original.h
    if (kit.w, kit.h) != (w, h):
        raise MeterError("the two frames are not of one size")
    s = geom(w, h)[0]
    px, py = place or ring_place(original, side)
    kx, ky = ring_place(kit, side)
    a, b = luma_plane(original), luma_plane(kit)
    home = dome_home(w, h, side)
    cx, cy = round(home[0]), round(home[1])
    r, fine = math.ceil(RING_OUT * s), math.ceil(FINE * s)
    ring = [(x, y) for y in range(-r, r) for x in range(-r, r) if RING_IN * s <= math.hypot(x + 0.5, y + 0.5) <= RING_OUT * s and (x + y) % 2 == 0]
    ref = [a[cy + py + y][cx + px + x] for x, y in ring]
    best = None
    for y0 in range(ky - fine, ky + fine + 1):
        if cy + y0 - r < 0 or cy + y0 + r > h:
            continue
        for x0 in range(max(kx - fine, px - SHIFT_X), min(kx + fine, px + SHIFT_X) + 1):
            diffs = [abs(p - q) for p, q in ((p, b[cy + y0 + y][cx + x0 + x]) for p, (x, y) in zip(ref, ring)) if p >= LIT and q >= LIT]
            if len(diffs) < len(ring) / 2:
                continue
            score = sum(diffs) / len(diffs)
            if best is None or score < best[0]:
                best = score, x0 - px, y0 - py
    if best is None or best[0] > MATCH_LIMIT:
        raise MeterError(f"the two frames' brass rings do not match (mean luma difference {'none' if best is None else f'{best[0]:.1f}'} at best, limit {MATCH_LIMIT:g}): not the same window")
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
            place = ring_place(idle[0], side)
            _, dy = window_shift(idle[0], idle[1], side, place)
            for state in STATES:
                original = luma_plane(read_frame(frame_path(folder, prefix, "legacy", size, side, state)))
                kit = luma_plane(read_frame(frame_path(folder, prefix, "kit", size, side, state)))
                o, k = peak(original, w, h, side, place[1]), peak(kit, w, h, side, place[1] + dy)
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
