#!/usr/bin/env python3
"""ARC-UI-5443: the brass rims, the shadow and the grid of the paper doll's three frames, measured on the original's art 223.

    python3 -B tools/steamwoven_ui/doll_rim.py list
    python3 -B tools/steamwoven_ui/doll_rim.py build --masters DIR --frames CENSUS_FRAMES_DIR [--out DIR] [--only ID,...]

`window_parts.py` cuts `fixture.doll_pit`, `fixture.weapon_frame` and `fixture.shield_frame` from the player's old HD frame, whose rims are about 3 units thick (grown inward on the right side), duller than the original's, and whose cast
shadow ends in hard black notches. Like `pit_rim.py` for the item grids, this tool re-rules the cut masters to what the original's own frame shows (`local/steamwoven-ui/census/frames/223-PDoll/f0.png`):

  - **rim**: a wire along the original's line, 2 units thick on the straight sides and as thick and as far to a side as the original's on the slanting ones (the left arches are up to 3 units) (`WIRES`: straight runs, the two arches and the corner frames' long curves as ellipse arcs, all fitted on the art; the left half is the mirror of the right), in the original's
    colour along its length, with the old HD rim's own grain; the original's dark brown lip on the side away from the light;
  - **curls**: the doll frame's two top corners stay the old HD frame's own pixels, brought to the original's mean colour, and pass into the wire over a few units;
  - **shadow**: one soft shadow of all the brass, cast right and down as the original's is; nothing of the old one is kept;
  - **grid**: the doll's lines one unit wide on the original's places, in the original's colour.

`fixture.doll_small` is the same three frames in one part as the original's copies at 0.66 show them (arts 337 and 349): there the rims are about one window unit thick and the shadow is as long in units as at full size, which the scaled
full-size parts cannot give.

Standard library only, on `pngio`. Same input gives the same bytes. No original or derived pixel is in git: this file holds the rule and the places.
"""
from __future__ import annotations

import argparse
import math
import sys
from dataclasses import dataclass
from pathlib import Path

try:
    from . import fixtures, image_archive, pngio
except ImportError:  # run as a script
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import fixtures  # type: ignore
    import image_archive  # type: ignore
    import pngio  # type: ignore

FRAME = "223-PDoll"  # the census folder of the original's art
HALF = 0.95  # units: half the wire's thickness on the straight sides (the original's is two pixels of its art, the outer one a little darker)
MIRROR = 365.0  # the left half of the art is the right half at 365 - x
SLOPE = 0.08  # the wire's side to the light is this much brighter than its middle, the other this much darker
GRAIN = 0.8  # how much of the old HD rim's grain stays
GRAIN_LIMITS = (0.65, 1.4)
GAIN_LIMITS = (0.6, 1.8)  # the curls' gain to the original's mean colour, per channel
HALF_ART = 1.0  # units: half the two pixels of the original's straight rims
COLOUR_REACH = 6.0  # units along the wire over which the original's colour and shape are averaged
LIP = (1.0, 0.6)  # units: how wide the dark brown underside shows on the side away from the light, at a straight side and at a slanting one
LIP_FADE = 0.4  # units: half the width over which it passes into the shadow
LIP_COLOUR = (52.0, 30.0, 8.0)
SHADOW_CAST = (4.95, 4.25)  # units: how far the shadow reaches right and down of the brass, as the half axes of an ellipse...
SHADOW_FAN = (20.0, 30.0, 40.0, 50.0, 65.0)  # ...along these angles (degrees down from the right): the original's is as deep under a slanting rim as beside an upright one
SHADOW_DARK = (0.86, 0.62)  # its alpha next to the brass and at the end of its reach
SHADOW_BLUR = 0.55  # units: the radius of the two box blurs that soften it
CURL_FADE = 5.0  # units over which a curl's old rim passes into the wire
GRID_COLOUR = (41.0, 49.0, 57.0)
# The art's lines, one unit wide, as (x0, y0, x1, y1) in its units, far edges exclusive: the columns, and the rows (the first one ends at the curls' hooks)...
GRID = tuple((x, 105, x + 1, 397) for x in range(54, 311, 32)) + ((32, 138, 333, 139),) + tuple((21, y, 344, y + 1) for y in range(170, 363, 32))
# ...and the two last ones, which touch the right rim and the foot and are half its colour.
GRID_EDGE_COLOUR = (66.0, 57.0, 49.0)
GRID_EDGE = ((342, 153, 343, 304), (130, 394, 235, 395))
SMALL_SCALE = 0.66  # the copies of arts 337 and 349
SMALL_ID = "fixture.doll_small"
SMALL_BOX = (60, 176, 240, 205)  # in window units: x, y, width, height
SMALL_CORNER = (62.6, 178.15)  # where the doll's box (8, 101 of art 223) stands in those copies, in window units
SMALL_GRID_LEFT = 23.5  # art units: the rows of the grid begin here in the small part; the slots' own lines begin a little higher there and the short piece beside the rim would show as a second line
SMALL_HALF = 0.88  # art units: the same there
SMALL_CAST = (5.3, 8.6)  # art units: the same for the shadow the original paints there (3.3 window units right, 5.2 down)

Point = tuple[float, float]


@dataclass(frozen=True)
class Doll:
    ident: str
    x: float  # the part's box in the art's units (window_parts.py)
    y: float
    width: float
    height: float


PARTS = (
    Doll("fixture.doll_pit", 8, 101, 350, 299),
    Doll("fixture.weapon_frame", 21, 311, 101, 89),
    Doll("fixture.shield_frame", 246, 311, 101, 89),
)
BY_ID = {part.ident: part for part in PARTS}
# The small part's box in the art's units.
SMALL = Doll(SMALL_ID, 8 + (SMALL_BOX[0] - SMALL_CORNER[0]) / SMALL_SCALE, 101 + (SMALL_BOX[1] - SMALL_CORNER[1]) / SMALL_SCALE, SMALL_BOX[2] / SMALL_SCALE, SMALL_BOX[3] / SMALL_SCALE)


def _arc(cx: float, cy: float, rx: float, ry: float, start: float, end: float, steps: int = 72) -> list[Point]:
    """Points of an ellipse from angle `start` to `end` (degrees; 270 is the top, 180 the left)."""
    return [(cx + rx * math.cos(math.radians(start + (end - start) * i / steps)), cy + ry * math.sin(math.radians(start + (end - start) * i / steps))) for i in range(steps + 1)]


def _curve(points: list[Point], steps: int = 6) -> list[Point]:
    """A smooth line through the points (Catmull-Rom), `steps` pieces between two of them."""
    out = []
    for i in range(len(points) - 1):
        a, b, c, d = points[max(i - 1, 0)], points[i], points[i + 1], points[min(i + 2, len(points) - 1)]
        for k in range(steps):
            t = k / steps
            out.append(tuple(0.5 * (2 * b[n] + (c[n] - a[n]) * t + (2 * a[n] - 5 * b[n] + 4 * c[n] - d[n]) * t * t + (3 * b[n] - a[n] - 3 * c[n] + d[n]) * t ** 3) for n in (0, 1)))
    return out + [points[-1]]  # type: ignore[return-value]


def _mirrored(points: list[Point]) -> list[Point]:
    return [(MIRROR - x, y) for x, y in points]


# The right arch of the doll's foot, from the shoulder (344, 304) to the foot; the corner frame's outline: its long curve up to the top right corner, down the right side, along the foot and round the bottom left corner.
ARCH = [(344.0, 304.0)] + _arc(343.5, 414.1, 110.05, 110.1, 270.0, 189.6)
CORNER = (_arc(348.4, 423.9, 107.0, 111.5, 206.5, 256.0)
          + _curve([(324.0, 315.4), (328.0, 315.0), (332.5, 315.2), (336.0, 316.6), (338.5, 319.2), (339.7, 322.8), (340.0, 327.0)])
          + _curve([(340.0, 380.0), (339.7, 383.8), (338.4, 387.4), (335.9, 390.4), (332.2, 392.3), (328.0, 393.0)])
          + _curve([(262.5, 393.0), (258.2, 392.5), (254.6, 391.1), (252.0, 389.1), (250.4, 386.9), (249.9, 384.2), (250.2, 381.2)]))
CORNER = [(x, y + 0.1) for x, y in CORNER]  # the best fit over the whole outline on arts 223 and 341
CORNER.append(CORNER[0])
FOOT_Y = 396.0
# The doll's wires: the top between the curls, then the sides from under the curls down the arches, and the foot.
DOLL_WIRES = (
    [(36.5, 105.0), (328.5, 105.0)],
    [(344.0, 153.0)] + ARCH + [(235.0, FOOT_Y)] + [(130.0, FOOT_Y)] + list(reversed(_mirrored(ARCH))) + [(21.0, 153.0)],
)
WIRES: dict[str, tuple[list[Point], ...]] = {"fixture.doll_pit": DOLL_WIRES, "fixture.shield_frame": (CORNER,), "fixture.weapon_frame": (_mirrored(CORNER),)}
# The boxes of the curls in the art's units (x0, y0, x1, y1): inside, the old master's brass; it fades over CURL_FADE at the side's lower end and at the top's inner end.
CURLS: dict[str, tuple[tuple[int, int, int, int], ...]] = {"fixture.doll_pit": ((8, 101, 41, 158), (324, 101, 358, 158))}


def luma(rgb) -> float:
    return 0.299 * rgb[0] + 0.587 * rgb[1] + 0.114 * rgb[2]


def _clamp(value: float, low: float = 0.0, high: float = 1.0) -> float:
    return low if value < low else high if value > high else value


def _smooth(t: float) -> float:
    t = _clamp(t)
    return t * t * (3.0 - 2.0 * t)


def sample(image: pngio.Image, x: float, y: float) -> tuple[float, float, float, float]:
    """Bilinear RGBA at a continuous position (pixel i covers i .. i + 1), edges clamped."""
    fx, fy = x - 0.5, y - 0.5
    ix, iy = math.floor(fx), math.floor(fy)
    tx, ty = fx - ix, fy - iy
    out = [0.0, 0.0, 0.0, 0.0]
    for dy, wy in ((0, 1 - ty), (1, ty)):
        for dx, wx in ((0, 1 - tx), (1, tx)):
            p = image.pixel(min(max(ix + dx, 0), image.w - 1), min(max(iy + dy, 0), image.h - 1))
            for c in range(4):
                out[c] += p[c] * wx * wy
    return out[0], out[1], out[2], out[3]


# ---------------------------------------------------------------- the wire
class Wire:
    """A line in units with its length measured along it."""

    def __init__(self, points: list[Point]) -> None:
        self.points = [p for i, p in enumerate(points) if i == 0 or math.dist(p, points[i - 1]) > 1e-6]
        self.starts = [0.0]
        for a, b in zip(self.points, self.points[1:]):
            self.starts.append(self.starts[-1] + math.dist(a, b))
        self.length = self.starts[-1]
        self.closed = math.dist(self.points[0], self.points[-1]) < 1e-6

    def at(self, s: float) -> tuple[float, float, float, float]:
        """The point at the length `s` and the unit direction there."""
        s = s % self.length if self.closed else _clamp(s, 0.0, self.length)
        i = 0
        lo, hi = 0, len(self.points) - 2
        while lo <= hi:
            mid = (lo + hi) // 2
            if self.starts[mid] <= s:
                i, lo = mid, mid + 1
            else:
                hi = mid - 1
        (ax, ay), (bx, by) = self.points[i], self.points[i + 1]
        size = self.starts[i + 1] - self.starts[i]
        dx, dy = (bx - ax) / size, (by - ay) / size
        t = s - self.starts[i]
        return ax + dx * t, ay + dy * t, dx, dy

    def near(self, x0: float, y0: float, kx: float, ky: float, width: int, height: int, reach: float) -> dict[int, tuple[float, float, float, float]]:
        """The pixels of a raster (corner x0, y0 in units, `kx` and `ky` px per unit) within `reach` units of the line: index -> (distance, length along, signed side, offset towards the shadow)."""
        found: dict[int, tuple[float, float, float, float]] = {}
        for i, (a, b) in enumerate(zip(self.points, self.points[1:])):
            size = self.starts[i + 1] - self.starts[i]
            dx, dy = (b[0] - a[0]) / size, (b[1] - a[1]) / size
            left = max(int((min(a[0], b[0]) - reach - x0) * kx), 0)
            right = min(int((max(a[0], b[0]) + reach - x0) * kx) + 2, width)
            top = max(int((min(a[1], b[1]) - reach - y0) * ky), 0)
            bottom = min(int((max(a[1], b[1]) + reach - y0) * ky) + 2, height)
            for y in range(top, bottom):
                v = (y + 0.5) / ky + y0 - a[1]
                for x in range(left, right):
                    u = (x + 0.5) / kx + x0 - a[0]
                    t = _clamp(u * dx + v * dy, 0.0, size)
                    ox, oy = u - t * dx, v - t * dy
                    d = math.hypot(ox, oy)
                    if d < reach and (y * width + x not in found or d < found[y * width + x][0]):
                        found[y * width + x] = (d, self.starts[i] + t, d if u * dy - v * dx > 0 else -d, (ox + oy) * 0.7071)
        return found


def original_shape(original: pngio.Image, wire: Wire) -> list[tuple[float, float]]:
    """The original's thickness against a straight side's two units, and how far its middle lies to a side of the wire, at each whole unit of its length: (1, 0) on the straight sides, counted from its brass pixels on the slanting ones."""
    count = int(wire.length) + (1 if wire.closed else 2)
    bins = [[0.0, 0.0] for _ in range(count)]
    for i, (_, s, side, _) in wire.near(0.0, 0.0, 1.0, 1.0, original.w, original.h, 3.0).items():
        p = original.data[i * 4:i * 4 + 3]
        if p[0] - p[2] > 38 and luma(p) > 50:
            bins[int(s)][0] += 1.0
            bins[int(s)][1] += side
    for i, cell in enumerate(bins):
        _, _, dx, dy = wire.at(i + 0.5)
        if min(abs(dx), abs(dy)) < 0.02:
            cell[0], cell[1] = 2.0 * HALF_ART, 0.0
        elif wire.closed and i == count - 1:  # the last unit is a part of one
            cell[0], cell[1] = bins[i - 1]
    out = []
    for cells in _along(bins, wire.closed):
        out.append((_clamp(cells[0] / (2.0 * HALF_ART), 0.8, 1.6), _clamp(cells[1] / max(cells[0], 1e-6), -0.8, 0.8)))
    return out


def _along(bins: list[list[float]], closed: bool) -> list[list[float]]:
    """The values of each unit averaged along the wire over COLOUR_REACH units."""
    span = int(COLOUR_REACH * 2)
    weights = [math.exp(-0.5 * (k / COLOUR_REACH) ** 2) for k in range(-span, span + 1)]
    count = len(bins)
    out = []
    for i in range(count):
        total = [0.0] * len(bins[0])
        sum_w = 0.0
        for k, weight in zip(range(-span, span + 1), weights):
            j = (i + k) % count if closed else i + k
            if 0 <= j < count:
                sum_w += weight
                for c, value in enumerate(bins[j]):
                    total[c] += value * weight
        out.append([v / sum_w for v in total])
    return out


def original_colours(original: pngio.Image, wire: Wire, shape: list[tuple[float, float]]) -> list[tuple[float, float, float]]:
    """The original's colour of the wire at each whole unit of its length: the mean of its pixels whose middle lies on the wire, weighted over COLOUR_REACH units."""
    on = [(s, original.data[i * 4], original.data[i * 4 + 1], original.data[i * 4 + 2]) for i, (_, s, side, _) in wire.near(0.0, 0.0, 1.0, 1.0, original.w, original.h, 2.0).items() if abs(side - shape[int(s)][1]) < 0.72]
    count = int(wire.length) + (1 if wire.closed else 2)
    bins = [[0.0] * 4 for _ in range(count)]
    for s, r, g, b in on:
        if r - b > 30 and luma((r, g, b)) > 55:  # the curves' half-covered pixels, wood or black, say nothing of the brass
            cell = bins[int(s)]
            for c, v in enumerate((r, g, b, 1.0)):
                cell[c] += v
    if sum(cell[3] for cell in bins) < wire.length:
        raise ValueError("the original shows no brass along the wire: the wire's table or the frame is wrong")
    out: list[tuple[float, float, float]] = []
    for total in _along(bins, wire.closed):
        out.append(tuple(total[c] / total[3] for c in range(3)) if total[3] > 1e-6 else out[-1])  # type: ignore[arg-type]
    return out


GRAIN_BANDS = 6  # the old rim's grain is read in this many bands across it


def old_grain(master: pngio.Image, part: Doll, wire: Wire, kx: float, ky: float) -> list[list[float]]:
    """The old rim's grain: per master pixel along the wire and band across it, its luma against the mean of that band over the 12 units round it. The old rim is found at each place as the bright run across the wire."""
    count = int(wire.length * kx) + 1
    edges = []
    for n in range(count):
        x, y, dx, dy = wire.at(n / kx)
        run = []
        for k in range(-11, 12):
            q = k * 0.25
            p = sample(master, (x + dy * q - part.x) * kx, (y - dx * q - part.y) * ky)
            if p[3] > 200 and luma(p) > 50:
                run.append(q)
        edges.append((run[0], run[-1]) if len(run) > 3 else None)
    known = [e for e in edges if e]
    if not known:
        return [[1.0] * GRAIN_BANDS for _ in range(count)]
    middle = sorted(known)[len(known) // 2]
    reach = int(6 * kx)
    rows = []
    for n in range(count):
        window = sorted(e for e in edges[max(n - reach, 0):n + reach + 1:4] if e) or [middle]
        low, high = sorted(e[0] for e in window)[len(window) // 2], sorted(e[1] for e in window)[len(window) // 2]
        x, y, dx, dy = wire.at(n / kx)
        row = []
        for band in range(GRAIN_BANDS):
            q = low + (high - low) * (0.12 + 0.76 * (band + 0.5) / GRAIN_BANDS)
            row.append(luma(sample(master, (x + dy * q - part.x) * kx, (y - dx * q - part.y) * ky)))
        rows.append(row)
    out = [[1.0] * GRAIN_BANDS for _ in range(count)]
    for band in range(GRAIN_BANDS):
        sums = [0.0]
        for row in rows:
            sums.append(sums[-1] + row[band])
        for n in range(count):
            a, b = max(n - reach, 0), min(n + reach + 1, count)
            mean = (sums[b] - sums[a]) / (b - a)
            out[n][band] = _clamp(1.0 + GRAIN * (rows[n][band] / max(mean, 1.0) - 1.0), *GRAIN_LIMITS)
    return out


# ---------------------------------------------------------------- the shadow
def cast_shadow(solid: list[int], width: int, height: int, reach: tuple[float, float], blur: int) -> list[float]:
    """The soft shadow (alpha per pixel) of a silhouette given as one integer per row (bit x = pixel x): the silhouette swept to the `reach` (px right and down) along SHADOW_FAN, paler with the distance, then box-blurred twice."""
    out = [0.0] * (width * height)
    steps = max(int(max(reach) + 0.5), 1)
    seen = [0] * height
    full = (1 << width) - 1
    for t, angle in ((t, math.radians(angle)) for t in range(steps + 1) for angle in SHADOW_FAN):
        sx, sy = int(reach[0] * math.cos(angle) * t / steps + 0.5), int(reach[1] * math.sin(angle) * t / steps + 0.5)
        alpha = SHADOW_DARK[0] + (SHADOW_DARK[1] - SHADOW_DARK[0]) * t / steps
        for y in range(sy, height):
            bits = (solid[y - sy] << sx) & full
            new = bits & ~seen[y]
            if not new:
                continue
            seen[y] |= new
            row = y * width
            while new:
                low = (new & -new).bit_length() - 1
                run = new >> low
                size = (~run & (run + 1)).bit_length() - 1  # the length of the run of ones from `low`
                out[row + low:row + low + size] = [alpha] * size
                new &= ~(((1 << size) - 1) << low)
    for _ in range(2):
        out = _box(out, width, height, blur)
    return out


def _box(values: list[float], width: int, height: int, radius: int) -> list[float]:
    """A box blur of 2 x radius + 1 pixels both ways; the edge pixel goes on outside."""
    size = 2 * radius + 1
    for lines, along, step, line in ((height, width, 1, width), (width, height, width, 1)):
        out = [0.0] * len(values)
        for n in range(lines):
            cells = values[n * line:n * line + along * step:step] if step > 1 else values[n * line:n * line + along]
            padded = [cells[0]] * radius + cells + [cells[-1]] * radius
            total = sum(padded[:size])
            result = [total]
            for i in range(size, len(padded)):
                total += padded[i] - padded[i - size]
                result.append(total)
            out[n * line:n * line + along * step:step] = [max(v / size, 0.0) for v in result]
        values = out
    return values


# ---------------------------------------------------------------- the masters
def _curl_weight(box: tuple[int, int, int, int], u: float, v: float) -> float:
    """How much of the old brass stays at (u, v): all of it in the curl, none past the box, and between them a fade towards the side's lower end and the top's inner end."""
    x0, y0, x1, y1 = box
    if not (x0 <= u < x1 and y0 <= v < y1):
        return 0.0
    inner = (x1 - u) if x0 < MIRROR / 2 else (u - x0)
    return _smooth((y1 - v) / CURL_FADE) * _smooth(inner / CURL_FADE)


def curl_gain(master: pngio.Image, part: Doll, original: pngio.Image, box: tuple[int, int, int, int], kx: float, ky: float) -> tuple[float, float, float]:
    """The gain that brings the mean colour of the old master's brass in a curl's box to the original's there."""
    ours, theirs = [0.0] * 4, [0.0] * 4
    for y in range(box[1], box[3]):
        for x in range(box[0], box[2]):
            p = original.pixel(x, y)
            if p[0] - p[2] > 38 and luma(p) > 62:
                for c in range(3):
                    theirs[c] += p[c]
                theirs[3] += 1
    for y in range(int((box[1] - part.y) * ky), min(int((box[3] - part.y) * ky), master.h)):
        for x in range(int((box[0] - part.x) * kx), min(int((box[2] - part.x) * kx), master.w)):
            p = master.pixel(x, y)
            if p[3] > 200 and p[0] - p[2] > 38 and luma(p) > 62:
                for c in range(3):
                    ours[c] += p[c]
                ours[3] += 1
    if not ours[3] or not theirs[3]:
        raise ValueError(f"{part.ident}: no brass in the curl's box {box}")
    return tuple(_clamp((theirs[c] / theirs[3]) / (ours[c] / ours[3]), *GAIN_LIMITS) for c in range(3))  # type: ignore[return-value]


def brass(view: Doll, w: int, h: int, masters: dict[str, pngio.Image], original: pngio.Image, half: float) -> tuple[list[float], list[tuple[float, float, float] | None], list[float]]:
    """The coverage and the colour of the brass of the parts of `masters` per pixel of a w x h raster of the box `view` (the wires and the curls), and the coverage of the wires' dark lip."""
    kx, ky = w / view.width, h / view.height
    cover, lip = [0.0] * (w * h), [0.0] * (w * h)
    colour: list[tuple[float, float, float] | None] = [None] * (w * h)
    for ident, master in masters.items():
        part = BY_ID[ident]
        mx = master.w / part.width
        for points in WIRES[ident]:
            wire = Wire(points)
            shape = original_shape(original, wire)
            tones = original_colours(original, wire, shape)
            grain = old_grain(master, part, wire, mx, master.h / part.height)
            for i, (_, s, side, away) in wire.near(view.x, view.y, kx, ky, w, h, 1.6 * half + 0.8 + LIP[0] + LIP_FADE).items():
                k = min(int(s), len(tones) - 1)
                n = (k + 1) % len(tones) if wire.closed else min(k + 1, len(tones) - 1)
                t = _clamp(s - k)
                own = half * (shape[k][0] * (1 - t) + shape[n][0] * t)
                off = side - (shape[k][1] * (1 - t) + shape[n][1] * t)
                if away > 0.0:
                    turned = away / max(abs(side), 1e-6)  # 0 along the light, 0.71 at a straight side, 1 across the light
                    reach = LIP[0] + (LIP[1] - LIP[0]) * _clamp((turned - 0.7071) / 0.2929)
                    lip[i] = max(lip[i], _smooth(turned / 0.6) * (1.0 - _smooth((abs(off) - own - reach + LIP_FADE) / (2.0 * LIP_FADE))))
                a = _clamp((own - abs(off)) * kx + 0.5)
                if a <= cover[i]:
                    continue
                row = grain[min(int(s * mx), len(grain) - 1)]
                factor = (1.0 - SLOPE * _clamp(away / own, -1.0, 1.0)) * row[min(max(int((off / own + 1.0) / 2.0 * GRAIN_BANDS), 0), GRAIN_BANDS - 1)]
                cover[i] = a
                colour[i] = tuple(_clamp((tones[k][c] * (1 - t) + tones[n][c] * t) * factor, 0.0, 255.0) for c in range(3))  # type: ignore[assignment]
    for ident, master in masters.items():
        part = BY_ID[ident]
        mx, my = master.w / part.width, master.h / part.height
        for box in CURLS.get(ident, ()):
            gain = curl_gain(master, part, original, box, mx, my)
            for y in range(max(int((box[1] - view.y) * ky), 0), min(int((box[3] - view.y) * ky) + 1, h)):
                for x in range(max(int((box[0] - view.x) * kx), 0), min(int((box[2] - view.x) * kx) + 1, w)):
                    u, v = (x + 0.5) / kx + view.x, (y + 0.5) / ky + view.y
                    weight = _curl_weight(box, u, v)
                    p = _shrunk(master, (u - part.x) * mx, (v - part.y) * my, mx / kx)
                    a = p[3] / 255.0 * _smooth((luma(p) - 14.0) / 30.0) * _smooth((p[0] - p[2] - 4.0) / 16.0) * weight  # the grid's grey-blue is no brass
                    if a <= 0.0:
                        continue
                    i = y * w + x
                    old = tuple(min(p[c] * gain[c], 255.0) for c in range(3))
                    if colour[i] is None:
                        cover[i], colour[i] = a, old  # type: ignore[assignment]
                    else:  # over the wire's own start the old pixel leads as far as its weight goes
                        now = colour[i]
                        colour[i] = tuple(old[c] * a + now[c] * (1 - a) for c in range(3))  # type: ignore[index,assignment]
                        cover[i] = max(cover[i], a)
    return cover, colour, lip


def _shrunk(image: pngio.Image, x: float, y: float, step: float) -> tuple[float, float, float, float]:
    """The colour at a place of a picture shrunk `step` times: the pixel itself at 1, else the mean of 3 x 3 samples over the step."""
    if abs(step - 1.0) < 1e-6:
        return sample(image, x, y)
    rows = [sample(image, x + i * step / 3, y + j * step / 3) for j in (-1, 0, 1) for i in (-1, 0, 1)]
    return tuple(sum(r[c] for r in rows) / 9 for c in range(4))  # type: ignore[return-value]


def rows_of(cover: list[float], width: int, height: int) -> list[int]:
    """The brass as one integer per row, bit x set where the coverage is at least a half."""
    out = []
    for y in range(height):
        out.append(int("".join("1" if v >= 0.5 else "0" for v in reversed(cover[y * width:(y + 1) * width])), 2))
    return out


def outside(cover: list[float], width: int, height: int) -> bytearray:
    """1 for the pixels the wood shows at: reached from the raster's edge without crossing brass. A brass pixel's own mark is that of the nearest marked neighbour, so an edge pixel knows what lies under it."""
    mark = bytearray(width * height)
    stack = [i for x in range(width) for i in (x, (height - 1) * width + x)] + [i for y in range(height) for i in (y * width, y * width + width - 1)]
    stack = [i for i in stack if cover[i] < 0.5]
    for i in stack:
        mark[i] = 1
    while stack:
        i = stack.pop()
        x = i % width
        for j in ((i - 1) if x else -1, (i + 1) if x < width - 1 else -1, i - width, i + width):
            if 0 <= j < width * height and not mark[j] and cover[j] < 0.5:
                mark[j] = 1
                stack.append(j)
    grown = bytearray(mark)
    for _ in range(3):
        edge = [i for i in range(width * height) if not mark[i] and cover[i] >= 0.5 and ((i % width and mark[i - 1]) or (i % width < width - 1 and mark[i + 1]) or (i >= width and mark[i - width]) or (i < width * (height - 1) and mark[i + width]))]
        for i in edge:
            grown[i] = 1
        mark = bytearray(grown)
    return grown


def in_corner(u: float, v: float) -> bool:
    """Whether a place of the art lies inside one of the two corner frames, which hold no grid."""
    inside = False
    u = max(u, MIRROR - u)  # the left one is the mirror of the right
    for (ax, ay), (bx, by) in zip(CORNER, CORNER[1:]):
        if (ay > v) != (by > v) and u < ax + (v - ay) / (by - ay) * (bx - ax):
            inside = not inside
    return inside


def grid_cover(x: int, y: int, part: Doll, kx: float, ky: float, lines: tuple[tuple[int, int, int, int], ...]) -> float:
    """How much of a master pixel the lines cover."""
    x0, x1, y0, y1 = x / kx + part.x, (x + 1) / kx + part.x, y / ky + part.y, (y + 1) / ky + part.y
    out = 0.0
    for a, b, c, d in lines:
        if x1 > a and x0 < c and y1 > b and y0 < d:
            out = max(out, (min(x1, c) - max(x0, a)) * kx * (min(y1, d) - max(y0, b)) * ky)
    return out


def build_part(master: pngio.Image, part: Doll, original: pngio.Image) -> pngio.Image:
    """The re-ruled master of a part from its cut master and the original's frame."""
    return draw(part, master.w, master.h, {part.ident: master}, original, HALF, SHADOW_CAST)


def build_small(masters: dict[str, pngio.Image], original: pngio.Image) -> pngio.Image:
    """The master of the three frames as the original's copies at 0.66 show them."""
    return draw(SMALL, fixtures.snap(SMALL_BOX[2]), fixtures.snap(SMALL_BOX[3]), masters, original, SMALL_HALF, SMALL_CAST)


def draw(part: Doll, w: int, h: int, masters: dict[str, pngio.Image], original: pngio.Image, half: float, cast: tuple[float, float]) -> pngio.Image:
    """The frames of the cut `masters` on a w x h raster of the box `part`: wires of `half` the thickness, a shadow that reaches `cast` units."""
    cover, colour, lip = brass(part, w, h, masters, original, half)
    kx, ky = w / part.width, h / part.height
    solid = rows_of(cover, w, h)
    wood = outside(cover, w, h)
    shadow = cast_shadow(solid, w, h, (cast[0] * kx, cast[1] * ky), max(int(SHADOW_BLUR * kx + 0.5), 1))
    curls = [box for ident in masters for box in CURLS.get(ident, ())]
    for box in curls:  # the curls' own HD pixels hold their dark edge
        for y in range(max(int((box[1] - part.y) * ky), 0), min(int((box[3] - part.y) * ky) + 1, h)):
            for x in range(max(int((box[0] - part.x) * kx), 0), min(int((box[2] - part.x) * kx) + 1, w)):
                lip[y * w + x] *= 1.0 - _curl_weight(box, (x + 0.5) / kx + part.x, (y + 0.5) / ky + part.y)
    data = bytearray(w * h * 4)
    for y in range(h):
        for x in range(w):
            i = y * w + x
            under = [0.0, 0.0, 0.0]  # premultiplied
            if wood[i]:
                alpha = shadow[i]
            else:
                alpha = 1.0
                if "fixture.doll_pit" in masters:
                    for lines, tone in ((GRID, GRID_COLOUR), (GRID_EDGE, GRID_EDGE_COLOUR)):
                        line = grid_cover(x, y, part, kx, ky, lines)
                        u, v = (x + 0.5) / kx + part.x, (y + 0.5) / ky + part.y
                        if line and (in_corner(u, v) or part is SMALL and u < SMALL_GRID_LEFT):
                            line = 0.0
                        under = [under[c] * (1.0 - line) + tone[c] * line for c in range(3)]
            for a, ink in ((lip[i], LIP_COLOUR), (cover[i], colour[i])):
                if a > 0.0 and ink is not None:
                    under = [under[c] * (1.0 - a) + ink[c] * a for c in range(3)]
                    alpha = alpha * (1.0 - a) + a
            if alpha <= 0.002:
                continue
            data[i * 4:i * 4 + 4] = bytes([int(_clamp(under[c] / alpha, 0.0, 255.0) + 0.5) for c in range(3)] + [int(_clamp(alpha) * 255 + 0.5)])
    return pngio.Image(w, h, data)


def read_original(frames: Path) -> pngio.Image:
    image = pngio.read(frames / FRAME / "f0.png")
    if (image.w, image.h) != (358, 400):
        raise ValueError(f"the original's frame of art 223 must be 358 x 400, got {image.w} x {image.h}")
    return image


def build(masters: Path, frames: Path, out: Path, only: set[str] | None = None) -> list[str]:
    if out.resolve() == masters.resolve():
        raise ValueError("--out is the folder of the cut masters: give another one, the cut masters are needed for every later run")
    if (masters / f"{SMALL_ID}.png").exists():
        raise ValueError(f"--masters holds {SMALL_ID}, so its frames are this tool's own output: a rim is re-ruled once; cut them again with window_parts.py into an empty folder")
    original = read_original(frames)
    out.mkdir(parents=True, exist_ok=True)
    done: dict[str, pngio.Image] = {}
    cut: dict[str, pngio.Image] = {}
    for part in PARTS:
        if only and part.ident not in only and SMALL_ID not in only:
            continue
        master = pngio.read(masters / f"{part.ident}.png")
        if (master.w, master.h) != fixtures.BY_ID[part.ident].master:
            raise ValueError(f"{part.ident}: the cut master is {master.w} x {master.h}, the fixture's size is {fixtures.BY_ID[part.ident].master}")
        cut[part.ident] = master
        if not only or part.ident in only:
            done[part.ident] = build_part(master, part, original)
    if not only or SMALL_ID in only:
        done[SMALL_ID] = build_small(cut, original)
    for ident, image in done.items():
        pngio.write(out / f"{ident}.png", image)
    return list(done)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("list")
    build_parser = sub.add_parser("build")
    build_parser.add_argument("--masters", type=Path, required=True, help="the folder of the masters window_parts.py cut (never this tool's own: a rim is re-ruled once)")
    build_parser.add_argument("--frames", type=Path, required=True, help="the original's frames (local/steamwoven-ui/census/frames)")
    build_parser.add_argument("--out", type=Path, default=None, help="default: local/steamwoven-ui/masters of the main checkout")
    build_parser.add_argument("--only", default="")
    args = parser.parse_args(argv)
    if args.command == "list":
        for part in PARTS:
            print(f"{part.ident}  art 223 at {part.x}, {part.y}  {part.width} x {part.height} units  wires {sum(Wire(points).length for points in WIRES[part.ident]):.0f} units  curls {len(CURLS.get(part.ident, ()))}")
        print(f"{SMALL_ID}  window {SMALL_BOX[0]}, {SMALL_BOX[1]}  {SMALL_BOX[2]} x {SMALL_BOX[3]} units  the three frames at {SMALL_SCALE}")
        return 0
    only = {item for item in args.only.split(",") if item}
    unknown = only - set(BY_ID) - {SMALL_ID}
    if unknown:
        print("unknown part:", ", ".join(sorted(unknown)), file=sys.stderr)
        return 2
    out = args.out or fixtures.default_out()
    image_archive.warn_if_ephemeral(out, "doll_rim.py build")
    try:
        done = build(args.masters, args.frames, out, only or None)
    except (ValueError, pngio.PngError, OSError) as error:
        print("DOLL RIM FAIL:", error, file=sys.stderr)
        return 2
    print("DOLL RIM wrote", ", ".join(done))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
