#!/usr/bin/env python3
"""ARC-UI-4716: the follower barter's brass plate round the merchant's picture and the ring of its two cycle-button sockets, cut from the player's own HD frame of art 825.

    python3 -B tools/steamwoven_ui/follower_plate.py build --pack HD_PACK_DIR --original FRAME825.png [--out DIR]
    python3 -B tools/steamwoven_ui/follower_plate.py self-test

Rule P (pack first): the HD frame of art 825 gives the plate's grain and the ring. Two parts, in original units:

  - `fixture.follower_plate` (box at 145, 26, 140 x 80): the plate (a flat brass frame round the black picture box and a round lobe with the socket on each side), its outline an analytic union at the original's edges. The pack's plate
    lacks the original's bright edge lines and carries its old ring's groove, so the brass is drawn from the original's own cross-sections (one colour per unit of depth from each edge, smoothed along it) with the pack's fine grain;
    its shadow is a soft offset of the outline. **No ring is baked into it** (owner rule 2026-12-11): the disc under the cycle button is dark, the brass round it flat.
  - `hardware.cycle_ring` (30 x 30, the opening's centre in the middle): the one brass ring of a socket, the pack's ring re-toned by radius to the original's radial profile (as `ring_retone.py` does for the strips' rings), laid twice
    by the viewer, centred on each cycle button.

No original or derived pixel is in git: this file holds the rule and the places. `--original` is the player's own art frame (cross-sections and tone measured from it). Standard library only, on `pngio`. Same input gives the same bytes.
"""
from __future__ import annotations

import argparse
import math
import sys
from pathlib import Path

try:
    from . import fixtures, pngio
except ImportError:  # run as a script
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import fixtures  # type: ignore
    import pngio  # type: ignore

PLATE, RING = "fixture.follower_plate", "hardware.cycle_ring"
BY_ID = {PLATE: (PLATE, RING)}  # build_kit.fixture_tool asks which module cuts a fixture
PACK_PER_UNIT = 4  # the HD pack's pixels per original unit
PACK_FRAME = "barter-loot/gauges/barter_follower-f000.png"  # under the pack's `interface`
PER_UNIT = 3.6
PLATE_BOX = (145, 26, 140, 80)  # x, y, width, height, units
RING_UNITS = 30
# The sockets' centres in units: measured on the original (the dome's centre, ring_kit.ORIGINAL_DOME on the button's table position (155, 55) and (253, 55)) and on the pack frame.
SOCKETS = ((166.42, 66.17), (264.42, 66.17))
PACK_SOCKETS = ((166.15, 66.15), (264.2, 66.1))
# The original's edges (units, its own pixel rows): the frame and the black picture box, the round lobes.
FRAME_OUTER = (179.0, 29.0, 251.0, 100.0)  # left, top, right, bottom
OPENING = (183.0, 33.0, 247.0, 97.0)
LOBE_Y, LOBE_RADIUS = 65.5, 17.5  # the round lobes: centre line and radius; each reaches from its socket to the frame
CORNER = 0.8  # units: the frame's corner radius
# The brass is drawn from the original's own cross-sections (a measurement, like the ring's radial profile): one colour per unit of depth from an edge, per side, smoothed along the edge; the pack gives the fine grain only.
FRAME_WINDOW = 3  # units: median along a frame side
BAND_WINDOW = 7  # the same beside a socket, where the original's ring comes near the frame
ROW_BLEND = 0.3  # units: the soft step between two rows of a cross-section
LOBE_LEVELS = (0.5, 1.5, 2.5, 3.2)  # depth below a lobe's edge; deeper is the last level (flat brass)
LOBE_TURN = 8.0  # units past the socket's centre over which the flat brass turns from the straight bar's colour to the disc's
BAR_X = ((174.5, 178.5), (251.5, 255.5))  # the flat brass of each straight bar clear of the ring, and its two rows
BAR_ROWS = ((51.0, 55.0), (76.0, 80.0))
GRAIN_BOX = (188.0, 29.6, 242.0, 32.0)  # the pack's clean top bar (pack units)
GRAIN_LIMIT, GRAIN_STRENGTH = 0.08, 0.5
UNDER_DOME = 11.0  # units: inside this the plate is the dark of the socket (the button covers it)
DARK = (26.0, 23.0, 5.0)
RING_IN, RING_OUT, FEATHER = 10.8, 13.4, 0.25  # units: the ring's brass, from inside the button's edge to outside
RING_SHADE_OUT, RING_SHADE = 14.4, 0.28  # the ring's own dark line round it
SHADOW_OFFSET, SHADOW_SIGMA = (1.0, 3.1), 0.9  # units: the plate's cast shadow (down and a little right)
SHADOW_ALPHA = 0.7
SUPER = 2  # samples a master pixel per axis
PROFILE_ANGLES = 120


class PlateError(Exception):
    pass


def sample(image: pngio.Image, x: float, y: float) -> tuple[float, float, float]:
    """Bilinear colour at (x, y) px (pixel middles at +0.5), clamped to the picture."""
    x -= 0.5
    y -= 0.5
    x0, y0 = math.floor(x), math.floor(y)
    fx, fy = x - x0, y - y0

    def at(i: int, j: int) -> tuple[int, int, int, int]:
        return image.pixel(min(max(i, 0), image.w - 1), min(max(j, 0), image.h - 1))

    a, b, c, d = at(x0, y0), at(x0 + 1, y0), at(x0, y0 + 1), at(x0 + 1, y0 + 1)
    return tuple((a[k] * (1 - fx) + b[k] * fx) * (1 - fy) + (c[k] * (1 - fx) + d[k] * fx) * fy for k in range(3))  # type: ignore[return-value]


def rounded_box(u: float, v: float, box: tuple[float, float, float, float], radius: float) -> float:
    """Signed distance to the rounded rectangle (negative inside)."""
    left, top, right, bottom = box
    qx = abs(u - (left + right) / 2) - (right - left) / 2 + radius
    qy = abs(v - (top + bottom) / 2) - (bottom - top) / 2 + radius
    return math.hypot(max(qx, 0.0), max(qy, 0.0)) + min(max(qx, qy), 0.0) - radius


def outline(u: float, v: float) -> float:
    """Signed distance to the plate's outline (negative inside): the frame and the two lobes, each a disc round its socket's centre line joined to the frame."""
    distance = rounded_box(u, v, FRAME_OUTER, CORNER)
    for side, (sx, _) in enumerate(SOCKETS):
        disc = math.hypot(u - sx, v - LOBE_Y) - LOBE_RADIUS
        inner = FRAME_OUTER[0] + CORNER if side == 0 else FRAME_OUTER[2] - CORNER
        bar = rounded_box(u, v, (min(sx, inner), LOBE_Y - LOBE_RADIUS, max(sx, inner), LOBE_Y + LOBE_RADIUS), 0.0)
        distance = min(distance, disc, bar)
    return distance


def cover(distance: float, pixel: float) -> float:
    return max(0.0, min(1.0, 0.5 - distance / pixel))


def _socket(u: float, v: float) -> tuple[int, float]:
    side = min((0, 1), key=lambda k: math.hypot(u - SOCKETS[k][0], v - SOCKETS[k][1]))
    return side, math.hypot(u - SOCKETS[side][0], v - SOCKETS[side][1])


Colour = tuple[float, float, float]


def _median(colours: list[tuple]) -> Colour:
    """The middle value of each channel."""
    out = []
    for k in range(3):
        values = sorted(c[k] for c in colours)
        mid = len(values) // 2
        out.append(values[mid] if len(values) % 2 else (values[mid - 1] + values[mid]) / 2)
    return tuple(out)  # type: ignore[return-value]


def _mix(a: Colour, b: Colour, t: float) -> Colour:
    return tuple(a[k] * (1 - t) + b[k] * t for k in range(3))  # type: ignore[return-value]


class Profiles:
    """The original's cross-sections: four frame sides and two lobes."""

    def __init__(self, original: pngio.Image) -> None:
        left, top, right, bottom = (int(v) for v in FRAME_OUTER)
        ol, ot, orr, ob = (int(v) for v in OPENING)
        self.spans = {"top": (ol, orr - 1), "bottom": (ol, orr - 1), "left": (ot, ob - 1), "right": (ot, ob - 1)}
        places = {"top": (ot - top, lambda t, k: (t, top + k)), "bottom": (bottom - ob, lambda t, k: (t, bottom - 1 - k)),
                  "left": (ol - left, lambda t, k: (left + k, t)), "right": (right - orr, lambda t, k: (right - 1 - k, t))}
        self.sides: dict[str, list[list[Colour]]] = {}
        for side, (depth, place) in places.items():
            first, last = self.spans[side]
            table = []
            for t in range(first, last + 1):
                window = BAND_WINDOW if side in ("left", "right") and abs(t - LOBE_Y) < LOBE_RADIUS else FRAME_WINDOW
                near = range(max(first, t - window), min(last, t + window) + 1)
                table.append([_median([original.pixel(*place(n, k))[:3] for n in near]) for k in range(depth)])
            self.sides[side] = table
        self.lobes = [[self._lobe(original, side, degrees) for degrees in range(90, 271, 3)] for side in (0, 1)]
        self.bars = [[_median([sample(original, x0 + i + 0.5, y0 + j + 0.5) for i in range(int(x1 - x0)) for j in range(int(y1 - y0))]) for y0, y1 in BAR_ROWS] for x0, x1 in BAR_X]

    @staticmethod
    def _lobe(original: pngio.Image, side: int, degrees: int) -> list[Colour]:
        """The cross-section of a lobe at `degrees` (90 the bottom, 180 the outer end, 270 the top, mirrored on the right)."""
        sx = SOCKETS[side][0]
        mirror = 1 if side == 0 else -1
        levels = []
        for index, depth in enumerate(LOBE_LEVELS):
            r = LOBE_RADIUS - depth
            spread = 24 if index == len(LOBE_LEVELS) - 1 else 9
            points = []
            for d in range(degrees - spread, degrees + spread + 1, 3):
                over = max(0, 90 - d) + max(0, d - 270)  # past the disc's half: the straight bar towards the frame
                a = math.radians(min(max(d, 90), 270))
                along = over / 3 * 0.6
                points.append(sample(original, sx + mirror * (r * math.cos(a) + along), LOBE_Y + r * math.sin(a)))
            levels.append(_median(points))
        return levels

    def side(self, name: str, t: float, depth: float, floor: int = 0) -> Colour:
        first, last = self.spans[name]
        table = self.sides[name]
        place = min(max(t - 0.5 - first, 0.0), last - first - 0.0001)
        i = int(place)

        def row(k: int) -> Colour:
            k = min(max(k, floor), len(table[i]) - 1)
            return _mix(table[i][k], table[i + 1][k], place - i)

        k = int(max(depth, 0.0))
        f = max(depth, 0.0) - k
        if f > 1 - ROW_BLEND / 2:
            return _mix(row(k), row(k + 1), (f - 1 + ROW_BLEND / 2) / ROW_BLEND)
        if f < ROW_BLEND / 2 and k > 0:
            return _mix(row(k - 1), row(k), 0.5 + f / ROW_BLEND)
        return row(k)

    def lobe(self, side: int, u: float, v: float) -> Colour:
        sx = SOCKETS[side][0]
        dx = min(0.0, (u - sx) if side == 0 else (sx - u))
        dy = v - LOBE_Y
        depth = LOBE_RADIUS - math.hypot(dx, dy)

        degrees = math.degrees(math.atan2(dy, dx)) % 360
        place = min(max((degrees - 90) / 3, 0.0), len(self.lobes[side]) - 1.0001)
        i = int(place)

        def level(k: int) -> Colour:
            colour = _mix(self.lobes[side][i][k], self.lobes[side][i + 1][k], place - i)
            if k < len(LOBE_LEVELS) - 1:
                return colour
            # the flat brass: the bar's own colour at the frame (top to bottom), the disc's past the socket, so neither step nor ring shadow
            top, bottom = self.bars[side]
            bar = _mix(top, bottom, min(max((dy + 10) / 20, 0.0), 1.0))
            return _mix(bar, colour, min(-dx / LOBE_TURN, 1.0))

        for k in range(len(LOBE_LEVELS) - 1):
            if depth < LOBE_LEVELS[k + 1]:
                return _mix(level(k), level(k + 1), min(max((depth - LOBE_LEVELS[k]) / (LOBE_LEVELS[k + 1] - LOBE_LEVELS[k]), 0.0), 1.0))
        return level(len(LOBE_LEVELS) - 1)


class Grain:
    """The pack's fine brass texture: its clean top bar's luma over the mean of its own row, mirrored over the plate."""

    def __init__(self, frame: pngio.Image) -> None:
        x0, y0, x1, y1 = (int(round(v * PACK_PER_UNIT)) for v in GRAIN_BOX)
        self.rows = []
        for y in range(y0, y1):
            luma = [0.299 * p[0] + 0.587 * p[1] + 0.114 * p[2] for p in (frame.pixel(x, y) for x in range(x0, x1))]
            mean = max(sum(luma) / len(luma), 1.0)
            self.rows.append([1 + GRAIN_STRENGTH * max(-GRAIN_LIMIT, min(GRAIN_LIMIT, value / mean - 1)) for value in luma])

    def at(self, x: int, y: int) -> float:
        def mirror(n: int, size: int) -> int:
            n %= 2 * size
            return n if n < size else 2 * size - 1 - n

        row = self.rows[mirror(y, len(self.rows))]
        return row[mirror(x, len(row))]


def _plate_colour(profiles: Profiles, u: float, v: float) -> Colour:
    """The plate's brass at (u, v) original units."""
    side, d = _socket(u, v)
    if d < UNDER_DOME:
        return DARK
    left, top, right, bottom = FRAME_OUTER
    if not left <= u <= right or not top <= v <= bottom:
        return profiles.lobe(side, u, v)
    depths = {"left": u - left, "right": right - u, "top": v - top, "bottom": bottom - v}
    name = min(depths, key=depths.get)  # type: ignore[arg-type]
    if depths[name] > OPENING[0] - FRAME_OUTER[0]:
        return profiles.lobe(side, u, v)
    band = name in ("left", "right") and abs(v - LOBE_Y) < LOBE_RADIUS - 1
    colour = profiles.side(name, v if name in ("left", "right") else u, depths[name], 1 if band else 0)
    if band and depths[name] < 1.5:  # the lobe runs into the frame: no line at the old outer edge
        colour = _mix(profiles.lobe(side, u, v), colour, depths[name] / 1.5)
    return colour


def build_plate(frame: pngio.Image, original: pngio.Image) -> pngio.Image:
    profiles, grain = Profiles(original), Grain(frame)
    x0, y0, width, height = PLATE_BOX
    w, h = fixtures.snap(width), fixtures.snap(height)
    out = pngio.Image.blank(w, h)
    pixel = 1.0 / PER_UNIT
    for y in range(h):
        for x in range(w):
            u = x0 + (x + 0.5) / PER_UNIT
            v = y0 + (y + 0.5) / PER_UNIT
            alpha = cover(outline(u, v), pixel)
            colour = [0.0, 0.0, 0.0]
            if alpha > 0:
                if rounded_box(u, v, OPENING, 0.0) >= 0:
                    for j in range(SUPER):
                        for i in range(SUPER):
                            c = _plate_colour(profiles, x0 + (x + (i + 0.5) / SUPER) / PER_UNIT, y0 + (y + (j + 0.5) / SUPER) / PER_UNIT)
                            for k in range(3):
                                colour[k] += c[k] / SUPER ** 2
                    colour = [min(255.0, c * grain.at(x, y)) for c in colour]
                if _socket(u, v)[1] < UNDER_DOME:
                    colour = list(DARK)
            shade = 0.0
            if alpha < 1:
                d = outline(u - SHADOW_OFFSET[0], v - SHADOW_OFFSET[1])
                shade = SHADOW_ALPHA / (1.0 + math.exp(1.702 * d / SHADOW_SIGMA))
            total = alpha + shade * (1 - alpha)
            if total <= 0:
                continue
            i = (y * w + x) * 4
            out.data[i:i + 4] = bytes([min(255, int(colour[k] * alpha / total + 0.5)) for k in range(3)] + [int(total * 255 + 0.5)])
    return out


def radial(image: pngio.Image, per_unit: float, centre: tuple[float, float], radius: float) -> tuple[float, float, float]:
    """The mean colour on the circle of `radius` units round `centre`."""
    total = [0.0] * 3
    for k in range(PROFILE_ANGLES):
        a = 2 * math.pi * k / PROFILE_ANGLES
        c = sample(image, (centre[0] + radius * math.cos(a)) * per_unit, (centre[1] + radius * math.sin(a)) * per_unit)
        for i in range(3):
            total[i] += c[i] / PROFILE_ANGLES
    return tuple(total)  # type: ignore[return-value]


def build_ring(frame: pngio.Image, original: pngio.Image) -> pngio.Image:
    radii = [RING_IN - 0.4 + 0.2 * k for k in range(int((RING_OUT - RING_IN + 0.8) / 0.2) + 1)]
    theirs = [[sum(radial(original, 1, s, r)[i] for s in SOCKETS) / 2 for i in range(3)] for r in radii]
    ours = [radial(frame, PACK_PER_UNIT, PACK_SOCKETS[0], r) for r in radii]
    gains = [[max(0.4, min(2.5, theirs[k][i] / max(ours[k][i], 1.0))) for i in range(3)] for k in range(len(radii))]

    def gain_at(r: float) -> list[float]:
        t = max(0.0, min((r - radii[0]) / 0.2, len(radii) - 1.001))
        k = int(t)
        return [gains[k][i] * (1 - (t - k)) + gains[k + 1][i] * (t - k) for i in range(3)]

    side = fixtures.snap(RING_UNITS)
    out = pngio.Image.blank(side, side)
    pixel = 1.0 / PER_UNIT
    for y in range(side):
        for x in range(side):
            colour, alpha = [0.0] * 3, 0.0
            for j in range(SUPER * 2):
                for i in range(SUPER * 2):
                    dx = (x + (i + 0.5) / (SUPER * 2)) / PER_UNIT - RING_UNITS / 2
                    dy = (y + (j + 0.5) / (SUPER * 2)) / PER_UNIT - RING_UNITS / 2
                    r = math.hypot(dx, dy)
                    brass = cover(RING_IN - r, FEATHER) * cover(r - RING_OUT, FEATHER)
                    shade = RING_SHADE * cover(r - RING_SHADE_OUT, 0.8) * cover(RING_OUT - r, FEATHER) if r >= RING_OUT - FEATHER else 0.0
                    a = brass + shade * (1 - brass)
                    if a <= 0:
                        continue
                    if brass > 0:
                        c = sample(frame, (PACK_SOCKETS[0][0] + dx) * PACK_PER_UNIT, (PACK_SOCKETS[0][1] + dy) * PACK_PER_UNIT)
                        g = gain_at(r)
                        for k in range(3):
                            colour[k] += min(255.0, c[k] * g[k]) * brass
                    alpha += a
            n = (SUPER * 2) ** 2
            if alpha <= 0:
                continue
            i4 = (y * side + x) * 4
            out.data[i4:i4 + 4] = bytes([min(255, int(colour[k] / alpha + 0.5)) for k in range(3)] + [int(alpha / n * 255 + 0.5)])
    return out


def build(pack: Path, original: Path, out: Path) -> list[str]:
    frame = pngio.read(pack / "interface" / PACK_FRAME)
    if (frame.w, frame.h) != (358 * PACK_PER_UNIT, 400 * PACK_PER_UNIT):
        raise PlateError(f"the HD frame of art 825 must be {358 * PACK_PER_UNIT} x {400 * PACK_PER_UNIT}, got {frame.w} x {frame.h}")
    art = pngio.read(original)
    if (art.w, art.h) != (358, 400):
        raise PlateError(f"the original frame of art 825 must be 358 x 400, got {art.w} x {art.h}")
    out.mkdir(parents=True, exist_ok=True)
    pngio.write(out / f"{PLATE}.png", build_plate(frame, art))
    pngio.write(out / f"{RING}.png", build_ring(frame, art))
    return [PLATE, RING]


def self_test() -> int:
    """Synthetic pictures only (no game pixel): a brass-coloured pack frame and a darker original, the parts' places and alphas."""
    frame = pngio.Image.blank(358 * PACK_PER_UNIT, 400 * PACK_PER_UNIT, (120, 90, 50, 255))
    art = pngio.Image.blank(358, 400, (60, 45, 25, 255))
    plate, ring = build_plate(frame, art), build_ring(frame, art)
    problems = []

    def at(image: pngio.Image, origin: tuple[float, float], u: float, v: float) -> tuple[int, int, int, int]:
        return image.pixel(int((u - origin[0]) * PER_UNIT), int((v - origin[1]) * PER_UNIT))

    origin = (PLATE_BOX[0], PLATE_BOX[1])
    if (plate.w, plate.h) != (fixtures.snap(PLATE_BOX[2]), fixtures.snap(PLATE_BOX[3])) or (ring.w, ring.h) != (108, 108):
        problems.append("a part has the wrong size")
    if at(plate, origin, 215, 65) != (0, 0, 0, 255):
        problems.append("the picture box is not black")
    if at(plate, origin, *SOCKETS[0])[:3] != tuple(int(v) for v in DARK):
        problems.append("the socket under the button is not dark")
    if at(plate, origin, 215, 31)[:3] != (60, 45, 25):
        problems.append("the brass is not toned to the original")
    if at(plate, origin, 146, 30)[3] != 0:
        problems.append("the wood outside the plate is not see-through")
    if not 0 < at(plate, origin, 215, 101.6)[3] < 255:
        problems.append("there is no shadow under the frame")
    centre = (RING_UNITS / 2 - RING_UNITS / 2, 0.0)
    if at(ring, centre, 15, 15)[3] != 0:
        problems.append("the ring's opening is not see-through")
    if at(ring, centre, 15 + 12.0, 15)[3] != 255:
        problems.append("the ring's brass is not opaque")
    if at(ring, centre, 15 + 12.0, 15)[:3] != (60, 45, 25):
        problems.append("the ring is not re-toned to the original")
    if build_plate(frame, art).data != plate.data:
        problems.append("the cut is not deterministic")
    for problem in problems:
        print("FOLLOWER PLATE FAIL:", problem)
    if problems:
        return 1
    print("FOLLOWER PLATE PASS: sizes, black picture box, dark socket, brass tone, outline, shadow, ring opening and tone, deterministic")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    b.add_argument("--pack", type=Path, required=True)
    b.add_argument("--original", type=Path, required=True)
    b.add_argument("--out", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    if args.out is None:
        parser.error("--out is required")
    try:
        written = build(args.pack, args.original, args.out)
    except (PlateError, OSError) as error:
        print("FOLLOWER PLATE FAIL:", error)
        return 1
    print("FOLLOWER PLATE BUILD PASS:", ", ".join(written))
    return 0


if __name__ == "__main__":
    sys.exit(main())
