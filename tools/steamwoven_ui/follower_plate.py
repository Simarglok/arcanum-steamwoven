#!/usr/bin/env python3
"""ARC-UI-4716: the follower barter's brass plate round the merchant's picture and the ring of its two cycle-button sockets, cut from the player's own HD frame of art 825.

    python3 -B tools/steamwoven_ui/follower_plate.py build --pack HD_PACK_DIR --original FRAME825.png [--out DIR]
    python3 -B tools/steamwoven_ui/follower_plate.py self-test

Rule P (pack first): the HD frame of art 825 holds a good plate with two round lobes. Two parts come from it, in original units:

  - `fixture.follower_plate` (box at 145, 26, 140 x 80): the plate (a flat brass frame round the black picture box and a round lobe with the socket on each side), its edges moved piecewise to the places measured on the original's
    art, its outline by an analytic union, its colour brought to the original's by one gain per channel, its shadow a soft offset of the outline. **No ring is baked into it** (owner rule 2026-12-11): the sockets' rings and domes
    are removed, the brass under a ring is filled from the lobe around it and the disc under the cycle button is dark.
  - `hardware.cycle_ring` (30 x 30, the opening's centre in the middle): the one brass ring of a socket, the pack's ring re-toned by radius to the original's radial profile (as `ring_retone.py` does for the strips' rings), laid twice
    by the viewer, centred on each cycle button.

No original or derived pixel is in git: this file holds the rule and the places. `--original` is the player's own art frame (a measurement only). Standard library only, on `pngio`. Same input gives the same bytes.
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
# The plate's edges, pack place -> original place (units), piecewise linear: left lobe, socket, frame outer and inner; then the right.
MAP_X = ((140.0, 140.0), (148.88, 148.95), (PACK_SOCKETS[0][0], SOCKETS[0][0]), (179.62, 178.62), (183.62, 183.12), (246.62, 246.88), (250.88, 250.88), (PACK_SOCKETS[1][0], SOCKETS[1][0]), (281.12, 281.62), (290.0, 290.0))
MAP_Y = ((20.0, 20.0), (28.62, 29.38), (32.88, 33.12), (47.9, 48.55), (66.15, 66.0), (83.75, 83.25), (96.88, 96.88), (101.12, 100.38), (110.0, 110.0))
FRAME_OUTER = (178.62, 29.38, 250.88, 100.38)  # the original's frame: left, top, right, bottom
OPENING = (183.12, 33.12, 246.88, 96.88)  # the black picture box
LOBE_Y, LOBE_RADIUS = 65.9, 17.35  # the round lobes: centre line and radius; each reaches from its socket to the frame
CORNER = 0.8  # units: the frame's corner radius
FILL_OUT = 13.8  # units from a socket's centre: inside this the pack's ring and dome are gone from the plate
UNDER_DOME = 11.0  # units: inside this the plate is the dark of the socket (the button covers it)
DARK = (26.0, 23.0, 5.0)
RING_IN, RING_OUT, FEATHER = 10.8, 13.4, 0.25  # units: the ring's brass, from inside the button's edge to outside
RING_SHADE_OUT, RING_SHADE = 14.4, 0.28  # the ring's own dark line round it
SHADOW_OFFSET, SHADOW_SIGMA = (0.6, 1.4), 1.1  # units: the plate's cast shadow (down and a little right)
SHADOW_ALPHA = 0.55
SUPER = 2  # samples a master pixel per axis
PROFILE_ANGLES = 120


class PlateError(Exception):
    pass


def piecewise(value: float, pairs: tuple[tuple[float, float], ...]) -> float:
    """`value` on the second scale mapped back to the first: the pairs are (first, second)."""
    for (a0, b0), (a1, b1) in zip(pairs, pairs[1:]):
        if b0 <= value <= b1:
            return a0 + (a1 - a0) * (value - b0) / (b1 - b0)
    return value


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


def _plate_colour(frame: pngio.Image, u: float, v: float) -> tuple[float, float, float]:
    """The plate's colour at (u, v) original units before the tone: the pack's, with the socket's ring and dome replaced."""
    side, d = _socket(u, v)
    sx, sy = SOCKETS[side]
    lobe = u < FRAME_OUTER[0] if side == 0 else u > FRAME_OUTER[2]
    if d < FILL_OUT and (lobe or d < UNDER_DOME):
        if d < UNDER_DOME:
            return DARK
        # the brass just outside the ring, reflected about FILL_OUT, kept off the frame's edge
        out = 2 * FILL_OUT - d
        u, v = sx + (u - sx) / d * out, sy + (v - sy) / d * out
        u = min(u, FRAME_OUTER[0] - 0.4) if side == 0 else max(u, FRAME_OUTER[2] + 0.4)
    return sample(frame, piecewise(u, MAP_X) * PACK_PER_UNIT, piecewise(v, MAP_Y) * PACK_PER_UNIT)


def _brass_points() -> list[tuple[float, float]]:
    """The places (units) the tone is read at: the frame's four bars and the lobes' flat brass outside the rings."""
    points = [(u, v) for u in (190.0, 200.0, 215.0, 230.0, 240.0) for v in (30.3, 31.3, 32.3, 97.9, 98.9)]
    points += [(u, v) for v in (45.0, 55.0, 66.0, 75.0, 90.0) for u in (179.8, 180.8, 181.8, 248.0, 249.0, 250.0)]
    for side, (sx, sy) in enumerate(SOCKETS):
        for radius in (14.6, 15.6, 16.4):
            for angle in range(100, 261, 16):
                a = math.radians(angle + 180 * side)
                points.append((sx + radius * math.cos(a), sy + radius * math.sin(a)))
    return points


def tone_gain(frame: pngio.Image, original: pngio.Image) -> tuple[float, float, float]:
    """The gain per channel that brings the plate's mean brass colour to the original's mean at the same places."""
    ours, theirs = [0.0] * 3, [0.0] * 3
    for u, v in _brass_points():
        a, b = _plate_colour(frame, u, v), sample(original, u, v)
        for k in range(3):
            ours[k] += a[k]
            theirs[k] += b[k]
    return tuple(theirs[k] / max(ours[k], 1.0) for k in range(3))  # type: ignore[return-value]


def build_plate(frame: pngio.Image, original: pngio.Image) -> pngio.Image:
    gain = tone_gain(frame, original)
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
                            c = _plate_colour(frame, x0 + (x + (i + 0.5) / SUPER) / PER_UNIT, y0 + (y + (j + 0.5) / SUPER) / PER_UNIT)
                            for k in range(3):
                                colour[k] += c[k] * gain[k] / SUPER ** 2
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
        problems.append("the brass is not toned to the original's mean")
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
