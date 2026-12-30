#!/usr/bin/env python3
"""ARC-UI-5995: the brass plate of the follower's barter window (`fixture.follower_plate`), made from the original's own picture.

    PY -B tools/steamwoven_ui/inventory/follower_plate_build.py build --out DIR [--local-root DIR]     # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/inventory/follower_plate_build.py compare PICTURE [--local-root DIR]     # the light of each side and the face, original and picture, a pixel a unit
    PY -B tools/steamwoven_ui/inventory/follower_plate_build.py self-test

A frame round the picture box and a round lobe with a socket on each side (`follower_plate.py` holds the places). The original's light lies on narrow chamfers with sharp borders: near-white yellow at the top and upper left, a dimmer
line at the left, dark at the lower right (light from the upper left, SWI-KIT-8), and the inner edge of the frame lit at the bottom and right. The frame's chamfers are the original's own pixel rows with the half-covered outer row left
out; a lobe's chamfer is solved along its true outline (`rim_light`), so no pixel step stays in it. The face has the original's broad colour only. The common brass (SWI-KIT-9) lies over all of it. No ring is painted in (owner rule
2026-12-11). Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.optimize import lsq_linear

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.kit import fixtures  # noqa: E402
from tools.steamwoven_ui.inventory import follower_plate as places  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

PART, ART = places.PLATE, "825-Barter_Follower"
LUMA = np.array([0.299, 0.587, 0.114])
PER_UNIT, FINE = places.PER_UNIT, 4                          # px a unit; samples a px and axis
RIM, SOFT = 1.35, 0.12                                       # units: a lobe's chamfer (the original's pixels fit 1.2 best; the borders of the drawn line take a little of it) and the soft half of its border
ROW_SOFT, ALONG = 0.12, 1.6                                  # units: the soft half of the border of two rows of the frame; how far a row's colour is evened along it
LINE_ROWS = {"top": {2: 0.1}, "bottom": {1: -0.1, 2: 0.1}}   # units: the border after the so-many-th row moves by this, for the same reason
GLINT, ARC, BY_FRAME = 0.15, 24.0, 4.0                       # units: the glint on a lobe's arc is this much wider, round this place along the outline; the length read pixel by pixel at the frame
STEP, SMOOTH, SOLVED = 2.5, 0.12, 1.2                              # units along the outline between two solved places; the pull to an even run
FACE, FACE_FROM, RING_TO = 2.2, 1.9, 14.4                    # units: the evening of the face's colour; what is read for it: this far in from the outline, this far from a socket's middle
WEAR, WEAR_AT = 1.0, (0, 0)                                  # the common wear; the place on the wear tile, px
LINE_WEAR, LINE_LIGHT = 0.4, (110.0, 200.0)                  # a bright chamfer takes this share of the wear (its colour is at the top of the scale, so wear could only darken it); luma where that begins and is full
SHADOW, SHADOW_OFFSET, SHADOW_SIGMA = 0.75, (1.3, 2.9), 0.7  # the cast shadow: strength, units, units


def box_distance(u: np.ndarray, v: np.ndarray, box: tuple[float, float, float, float], radius: float = 0.0) -> np.ndarray:
    left, top, right, bottom = box
    qx = np.abs(u - (left + right) / 2) - (right - left) / 2 + radius
    qy = np.abs(v - (top + bottom) / 2) - (bottom - top) / 2 + radius
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - radius


def lobe_place(u: np.ndarray, v: np.ndarray, side: int) -> tuple[np.ndarray, np.ndarray]:
    """Depth below a lobe's outline and the way along it, units: the upper bar from the frame, the arc, the lower bar."""
    x, y = places.LOBES[side]
    inner = abs((places.FRAME_OUTER[0] if side == 0 else places.FRAME_OUTER[2]) - x)
    dx, dy = (u - x) * (1 if side == 0 else -1), v - y
    depth = places.LOBE_RADIUS - np.hypot(np.minimum(dx, 0), dy)
    arc = np.arctan2(-np.minimum(dx, 0), -dy) * places.LOBE_RADIUS
    along = np.where(dx < 0, inner + arc, np.where(dy < 0, inner - dx, inner + np.pi * places.LOBE_RADIUS + dx))
    return depth, along


def outline(u: np.ndarray, v: np.ndarray) -> np.ndarray:
    """Signed distance to the plate's outline, units, negative inside."""
    out = box_distance(u, v, places.FRAME_OUTER, places.CORNER)
    for side, (x, y) in enumerate(places.LOBES):
        edge = places.FRAME_OUTER[0] + 1 if side == 0 else places.FRAME_OUTER[2] - 1
        r = places.LOBE_RADIUS
        out = np.minimum(out, np.minimum(np.hypot(u - x, v - y) - r, box_distance(u, v, (min(x, edge), y - r, max(x, edge), y + r))))
    return out


def rim_light(art: np.ndarray, side: int) -> np.ndarray:
    """The luma of a lobe's chamfer every `STEP` units along the outline: the run of light whose means over the original's pixels are those pixels (the ground, the chamfer and the face under it are solved together)."""
    fine = 6
    x, y = places.LOBES[side]
    r = places.LOBE_RADIUS
    x0, x1 = (int(x - r) - 3, int(places.FRAME_OUTER[0])) if side == 0 else (int(places.FRAME_OUTER[2]) + 1, int(x + r) + 4)
    y0, y1 = int(y - r) - 3, int(y + r) + 4
    v, u = (np.mgrid[y0 * fine:y1 * fine, x0 * fine:x1 * fine] + 0.5) / fine
    depth, along = lobe_place(u, v, side)
    count = int(np.ceil(along.max() / STEP)) + 2
    level = np.digitize(depth, (-1.0, 0.0, SOLVED, 2 * SOLVED, 3.2)) - 1
    seen = (level >= 0) & (level < 4)
    pixel = (v.astype(int) - y0) * (x1 - x0) + u.astype(int) - x0
    at = np.clip(along / STEP, 0, count - 1.001)
    first, share = at.astype(int), at - at.astype(int)
    matrix = np.zeros(((y1 - y0) * (x1 - x0), 4 * count))
    for shift, weight in ((0, 1 - share), (1, share)):
        np.add.at(matrix, (pixel[seen], level[seen] * count + first[seen] + shift), weight[seen] / fine ** 2)
    row, column = np.mgrid[y0:y1, x0:x1] + 0.5
    socket = places.SOCKETS[side]
    use = (matrix.sum(1) > 0.999) & (np.hypot(column - socket[0], row - socket[1]).ravel() > RING_TO - 0.2)
    even = []
    for first_of in range(0, 4 * count, count):
        for k in range(1, count - 1):
            line = np.zeros(4 * count)
            line[first_of + k - 1:first_of + k + 2] = -SMOOTH, 2 * SMOOTH, -SMOOTH
            even.append(line)
    target = (art @ LUMA)[y0:y1, x0:x1].ravel()[use]
    top = art[29:32, 185:245] @ LUMA                          # never brighter than the frame's own line
    solved = lsq_linear(np.vstack([matrix[use], even]), np.concatenate([target, np.zeros(len(even))]), (0, max(float(top.max()), 1.0))).x.reshape(4, count)[1]
    solved[:2], solved[-3:] = solved[2], solved[-4]           # at the frame too few whole pixels are left to read
    return ndi.gaussian_filter1d(solved, 0.8, mode="nearest")


def metal_pixels(art: np.ndarray) -> np.ndarray:
    """The original's pixels that lie whole in the plate's face: no chamfer, no ring, no opening."""
    row, column = np.mgrid[:art.shape[0], :art.shape[1]] + 0.5
    face = outline(column, row) < -FACE_FROM
    left, top, right, bottom = places.OPENING
    face &= box_distance(column, row, (left, top, right + 2, bottom + 2)) > 0.4      # the lit inner edge at the right and bottom is no face
    for x, y in places.SOCKETS:
        face &= np.hypot(column - x, row - y) > RING_TO
    return face


def hues(art: np.ndarray) -> np.ndarray:
    """The brass's colour for each luma 0..255, from the original's plate."""
    row, column = np.mgrid[:art.shape[0], :art.shape[1]] + 0.5
    metal = (outline(column, row) < -0.6) & (box_distance(column, row, places.OPENING) > 0.4)
    for x, y in places.SOCKETS:
        metal &= np.hypot(column - x, row - y) > RING_TO
    colours = art[metal]
    colours = colours[colours[:, 2] < 0.62 * colours[:, 0]]    # a grey or purple pixel is ground or glint, not the brass's own colour
    luma = colours @ LUMA
    marks = np.arange(256.0)
    weight = np.exp(-0.5 * ((marks[:, None] - luma[None]) / 9) ** 2) + 1e-9
    table = weight @ colours / weight.sum(1)[:, None]
    return table * (marks / np.maximum(table @ LUMA, 1))[:, None]


def face_colour(art: np.ndarray, u: np.ndarray, v: np.ndarray) -> np.ndarray:
    use = metal_pixels(art).astype(float)
    weight = ndi.gaussian_filter(use, FACE) + 1e-4 * ndi.gaussian_filter(use, 4 * FACE) + 1e-12
    out = []
    for c in range(3):
        even = (ndi.gaussian_filter(art[..., c] * use, FACE) + 1e-4 * ndi.gaussian_filter(art[..., c] * use, 4 * FACE)) / weight
        out.append(ndi.map_coordinates(even, [v - 0.5, u - 0.5], order=1, mode="nearest"))
    return brassy(np.dstack(out), hues(art))


def brassy(colour: np.ndarray, table: np.ndarray) -> np.ndarray:
    """The same luma in the brass's own colour."""
    luma = np.clip(colour @ LUMA, 0, 255)
    return np.stack([np.interp(luma, np.arange(256), table[:, c]) for c in range(3)], -1)


def frame_rows(art: np.ndarray, name: str) -> np.ndarray:
    """A frame side's pixel rows, the outer one first, evened along the side: [row, place, RGB]. The outer row, half brass and half ground in the original, is the next one again."""
    left, top, right, bottom = (int(value) for value in places.OPENING)
    if name in ("top", "bottom"):
        rows = art[29:top, left:right] if name == "top" else art[bottom:100, left:right][::-1]
    else:
        rows = (art[top:bottom, 179:left] if name == "left" else art[top:bottom, right:251][:, ::-1]).transpose(1, 0, 2)
    rows = ndi.gaussian_filter1d(ndi.median_filter(rows, (1, 5, 1), mode="nearest"), ALONG, axis=1, mode="nearest")
    if name != "bottom":
        rows[0] = rows[1]
    return brassy(rows, hues(art))


def frame_colour(art: np.ndarray, u: np.ndarray, v: np.ndarray, face: np.ndarray) -> np.ndarray:
    left, top, right, bottom = places.OPENING
    depths = np.stack([v - 29.0, 100.0 - v, u - 179.0, 251.0 - u])       # whole pixel rows of the original
    side = depths.argmin(0)
    out = face.copy()
    beside = (np.abs(v - places.LOBES[0][1]) < places.LOBE_RADIUS)
    for k, name in enumerate(("top", "bottom", "left", "right")):
        here = side == k
        rows = frame_rows(art, name)
        depth, place = depths[k][here], (u if k < 2 else v)[here] - (left if k < 2 else top) - 0.5
        level = np.zeros_like(depth)
        for border in range(1, len(rows)):
            level += np.clip((depth - border - LINE_ROWS.get(name, {}).get(border, 0.0)) / (2 * ROW_SOFT) + 0.5, 0, 1)
        colour = np.stack([ndi.map_coordinates(rows[..., c], [level, place], order=1, mode="nearest") for c in range(3)], -1)
        if k >= 2:                                            # a lobe runs into the frame: only the lit inner edge at the right goes on there
            keep = ~beside[here] if k == 2 else ~beside[here] | (depth > 2.0)
            colour = np.where(keep[:, None], colour, face[here])
        out[here] = colour
    return out


def paint(art: np.ndarray) -> np.ndarray:
    """The part, RGBA 0..255."""
    x0, y0, width, height = places.PLATE_BOX
    w, h = fixtures.snap(width), fixtures.snap(height)
    v, u = (np.mgrid[:h * FINE, :w * FINE] + 0.5) / FINE / PER_UNIT
    u, v = u + x0, v + y0
    face, table = face_colour(art, u, v), hues(art)
    left, _, right, _ = places.FRAME_OUTER
    colour = np.where(((u >= left) & (u <= right))[..., None], frame_colour(art, u, v, face), face)
    for side in (0, 1):
        depth, along = lobe_place(u, v, side)
        light = rim_light(art, side)
        luma = np.interp(along / STEP, np.arange(len(light)), light)
        near = (v < places.LOBES[side][1]) & (along < BY_FRAME)  # beside the frame the upper line dies away in the original's own pixels
        row = art[int(places.LOBES[side][1] - places.LOBE_RADIUS) + 1] @ LUMA
        luma = np.where(near, np.interp(u, np.arange(len(row)) + 0.5, row), luma)
        rim = brassy(luma[..., None] * np.ones(3), table)
        beyond = u < left if side == 0 else u > right
        share = np.clip((RIM + GLINT * np.clip((luma - 150) / 80, 0, 1) * (np.abs(along - ARC) < ARC / 2) + SOFT - depth) / (2 * SOFT), 0, 1) * beyond
        colour += (rim - colour) * share[..., None]
    inside = (outline(u, v) < 0).astype(float)
    opening = (box_distance(u, v, places.OPENING) < 0).astype(float)
    socket = np.maximum(*(np.hypot(u - x, v - y) < places.UNDER_DOME for x, y in places.SOCKETS)).astype(float)
    shade = SHADOW / (1 + np.exp(np.clip(1.702 * outline(u - SHADOW_OFFSET[0], v - SHADOW_OFFSET[1]) / SHADOW_SIGMA, -50, 50)))

    def down(field: np.ndarray) -> np.ndarray:
        return field.reshape(h, FINE, w, FINE, *field.shape[2:]).mean((1, 3))

    cover, metal = down(inside), down(inside * (1 - opening) * (1 - socket))
    body = down(colour * (inside * (1 - opening) * (1 - socket))[..., None]) / np.maximum(metal, 1e-6)[..., None]
    worn = brass.worn(body, metal, WEAR_AT, strength=WEAR, edge=0.0)
    share = LINE_WEAR + (1 - LINE_WEAR) * np.clip((LINE_LIGHT[1] - body @ LUMA) / (LINE_LIGHT[1] - LINE_LIGHT[0]), 0, 1)
    body += (worn - body) * share[..., None]
    dark = down(inside * socket)[..., None] * np.array(places.DARK)
    alpha = cover + down(shade) * (1 - cover)
    rgb = (body * metal[..., None] + dark) / np.maximum(alpha, 1e-6)[..., None]
    return np.dstack([np.where(alpha[..., None] > 0, np.clip(rgb, 0, 255), 0), alpha * 255])


def original(local_root: Path) -> np.ndarray:
    art = Image.open(local_root / "census" / "frames" / ART / "f0.png").convert("RGB")
    if art.size != (358, 400):
        raise ValueError(f"the original frame of art 825 must be 358 x 400, got {art.size}")
    return np.asarray(art, float)


def build(local_root: Path, out: Path) -> Path:
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(np.clip(np.rint(paint(original(local_root))), 0, 255).astype(np.uint8), "RGBA").save(path)
    return path


def as_seen(part: np.ndarray, art: np.ndarray) -> np.ndarray:
    """The part brought down to the original's pixels on the original's own surroundings (its box only)."""
    x0, y0, width, height = places.PLATE_BOX
    share = part[..., 3:] / 255
    flat = np.dstack([part[..., :3] * share, part[..., 3]])
    fine = 10
    v, u = (np.mgrid[:height * fine, :width * fine] + 0.5) / fine * PER_UNIT - 0.5
    small = np.dstack([ndi.map_coordinates(flat[..., c], [v, u], order=1, mode="nearest") for c in range(4)]).reshape(height, fine, width, fine, 4).mean((1, 3))
    return small[..., :3] + art[y0:y0 + height, x0:x0 + width] * (1 - small[..., 3:] / 255)


def measures(part: np.ndarray, art: np.ndarray) -> list[tuple[str, np.ndarray, np.ndarray]]:
    """Name, the original's mean colour, the picture's: the bright line of each side (pixel rows of the original) and the face."""
    x0, y0, width, height = places.PLATE_BOX
    ours, theirs = as_seen(part, art), art[y0:y0 + height, x0:x0 + width]
    row, column = np.mgrid[:height, :width]
    row, column = row + y0, column + x0
    zones = {"top line": (row == 30) & (column > 183) & (column < 247), "left line": (column == 180) & ((row > 33) & (row < 46) | (row > 86) & (row < 96)),
             "bottom line": (row == 98) & (column > 184) & (column < 246), "right line": (column == 248) & (row > 34) & (row < 95),
             "left lobe, top line": (row == 49) & (column > 164) & (column < 178), "right lobe, top line": (row == 49) & (column > 253) & (column < 266),
             "face": metal_pixels(art)[y0:y0 + height, x0:x0 + width]}
    for side, name in enumerate(("left lobe", "right lobe")):
        depth, along = lobe_place(column + 0.5, row + 0.5, side)
        beyond = column < 179 if side == 0 else column > 250
        inner = abs(places.FRAME_OUTER[0 if side == 0 else 2] - places.LOBES[side][0])
        turn = (along - inner) / places.LOBE_RADIUS / np.pi * 180
        for part_name, low, high in (("upper arc", 0, 60), ("end", 60, 120), ("lower arc", 120, 180)):
            zones[f"{name}, {part_name}"] = beyond & (depth > 0.2) & (depth < 1.2) & (turn >= low) & (turn < high)
    return [(name, theirs[zone].mean(0), ours[zone].mean(0)) for name, zone in zones.items()]


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.inventory import test_follower_plate_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_follower_plate_build)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, check = sub.add_parser("build"), sub.add_parser("compare")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    check.add_argument("picture", type=Path)
    for command in (make, check):
        command.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    if args.command == "build":
        if root.resolve() not in args.out.resolve().parents:
            print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
            return 2
        print(build(root, args.out))
        return 0
    for name, before, after in measures(np.asarray(Image.open(args.picture).convert("RGBA"), float), original(root)):
        print(f"{name:24s} luma {before @ LUMA:5.1f} -> {after @ LUMA:5.1f}   RGB " + " ".join(f"{a:.0f}->{b:.0f}" for a, b in zip(before, after)))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
