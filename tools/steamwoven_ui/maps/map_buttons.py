#!/usr/bin/env python3
"""ARC-UI-6769: the world map's Zoom and Whole map buttons (arts 811 `MapZoomBut`, 111 x 56 units, and 812 `MapWholeBut`, 106 x 56, two frames each), made by rule from the original's own pictures.

    PY -B tools/steamwoven_ui/maps/map_buttons.py build [--local-root DIR] --out DIR       # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/maps/map_buttons.py measure [--local-root DIR] --masters DIR  (centres, turning and colour of each part, original -> part)
    PY -B tools/steamwoven_ui/maps/map_buttons.py self-test

`plate.mapzoombut` and `plate.mapwholebut` are frame 0 (idle), `_pressed` frame 1 (the lamp burns). Each is the whole picture on the art's own frame: a brass-ringed dark dome with a green lamp, and beside it the map; the Zoom button
has a magnifying glass over its map. Nothing is generated:

- **The dome** is one button in both arts (the same light one unit aside), so its light is read by radius and angle from both at once (`unrolled`, as `menus/toggle_kit.py`): the ring, the groove and the dome are even circles and the
  steps of the original's pixels, which are no shape (playbook, L5), are gone. The brass has the kit's common wear (`materials/brass.py`, SWI-KIT-9). The lamp is the original's lattice of one-unit cells in its own colours (rule E).
- **The map** is the game's own continent picture, `Map_Zoomed`, which the original reduced to 53 x 56 pixels for these buttons: the HD picture of it that the map window shows, reduced to the same place, its colours set broadly to the art's.
- **The magnifying glass**: its rim and handle are read from the original along their own shapes (two ellipses, a turned handle), and the glass shows the same map as it lies under it, 2.4 times larger, under the original's own light.

Reads and writes local files only; no picture is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy import sparse
from scipy.sparse.linalg import splu

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.menus import toggle_kit as tk  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

LUMA = tk.LUMA
WORN = True                                      # False only while `measure` compares places
FINE = 4                                         # the drawing's own scale over the master
HEIGHT = 56                                      # units, both arts
# art: census folder, part, width in units, master px, the dome's middle, the map's left edge (units)
BUTTONS = {
    811: ("811-MapZoomBut", "plate.mapzoombut", 111, (402, 204), (20.52, 28.46), 52),
    812: ("812-MapWholeBut", "plate.mapwholebut", 106, (384, 204), (21.5, 28.45), 53),
}
STATES = ("", "_pressed")

# The dome (units from its middle).
RING_OUT, LAST = 20.5, 20.2                      # the brass ends here; the light is read up to here (farther out the art's pixels are its shadow)
GROOVE = 17.0                                    # the black groove inside the ring ends the brass here
LAMP = (6.8, 7.45)                               # the lamp's radius in frame 0 and 1: lit, it is larger
LAMP_AT = ((-0.05, 0.02), (-0.17, 1.0))          # its middle: lit, it lies one unit lower
SIDE = (21.5, (60.0, 46.0, 26.0), -14.0, 40.0)   # units, colour, degrees (y down): on the right alone the brass goes over the edge, so far to both sides of this direction
ROUND = 0.5                                       # how even the light is along the arc: the groove is no circle about the dome's middle, so less than on art 747
SHADOW = (0.85, np.radians(45.0), 22.4)          # the ring's contact shadow: strength on the side away from the light, its direction (y down), end in units
RIM_LIT = 0.75                                   # units: the lamp's countersunk wall
ROWS = int(round(LAST / tk.STEP)) + 2

# The map.
MAP_WIDTH = 53
MAP_FIT = (-0.495, -0.069, 6.7045, 6.4640)       # the original's reduction: corner in units, pixels of the 365 px picture a unit (least squares on art 812)
MAP_SHEET = (3.2, 3.0, 361.6, 361.7)              # the picture's paper in its 365 px; round it lie a black line and a bare brown margin, which the art's reduction does not show
MAP_BAND = (2.0, 0.45)                           # units: the art's quiet beige edge, over the map's dashed scale; how much of the dashes' contrast stays
MAP_TONE = 5.0                                   # units: how broadly the colours are set to the art's
MAP_CRISP = (1.1, 0.55)
PAPER = (70, 7)                                  # the bare ground's light: this percentile over so many units

# The magnifying glass, window units of art 811.
OUTER = (93.57, 19.16, 18.0, 14.6, 20.0)           # the rim's outline: middle, half axes, turn in degrees
INNER = (93.37, 18.66, 15.6, 10.0, 17.0)           # the glass
RIM_STEP, RIM_REACH = 0.05, (-0.12, 1.06)        # of the way from the glass to the outline
GLASS = "marks"                                  # what the glass shows: "marks" the art's own signs (coast, beast, no words), "map" the map with its words
WORDS = ((203.0, 95.5, 260.5, 104.8), (272.6, 104.0, 320.0, 112.3), (281.0, 112.6, 313.5, 120.9))      # px of the 365: the names under the glass
SHORE = (252.0, 48.0, 306.0, 83.5)               # the open sea and the north shore above the narrow water: bare paper, for their black lines would branch off it
COAST = ((258, 52), (260, 62), (262, 70), (263.5, 75), (267, 84), (268.7, 92), (270.8, 100), (270.2, 108), (271.5, 118), (273.5, 128), (278, 133), (285, 139))      # the narrow water between the two lands
COAST_INK = (2.5, 0.34)                          # px of the 365: half its width in the art, the light left in it
LENS = {"map": (262.6, 111.5, 2.8), "marks": (254.2, 90.3, 2.76)}                       # the picture's pixel under the glass's middle (94, 18) and its pixels a unit
AXIS = ((48.83, 50.9), (77.53, 30.0))              # the handle, from its round end to the collar
WIDTH = ((-3.45, 0.0), (-3.2, 1.65), (-2.55, 2.72), (-1.4, 3.55), (0.0, 4.0), (3.0, 4.05), (10.0, 3.45), (18.0, 2.95), (26.0, 2.95), (31.0, 3.15), (33.6, 3.1), (34.6, 2.6), (35.0, 1.9))   # units along the axis, half width
COLLAR = (33.8, 40.5, 1.75)                      # the iron collar between handle and rim: from, to along the axis, half width
CAST = ((1.6, 2.0), 1.1, 0.70)                   # the glass's shadow on the map: offset, softness (units), strength
GLASS_PEAK = (185.0, 216.0)                      # the glass's light bends from the first toward the second
GLINTS, GLINT_PEAK = 1.6, (105.0, 168.0)         # the rim's highlight bends from the first light toward the second;                                     how much stronger the wear is there
COAST_ART = ((9.0, 95.0), (13.0, 96.0), (17.0, 98.6), (21.0, 100.6), (25.0, 102.3), (29.0, 104.0))      # units: the row and the column of the same line in the art; the glass bends the map to it
LENS_SOFT = 1.6                                  # units: the glass's own light is read this broadly


class MapButtonError(Exception):
    """An input that cannot be used."""


def read(path: Path, size: tuple[int, int] | None = None) -> np.ndarray:
    if not path.is_file():
        raise MapButtonError(f"{path} not found")
    picture = Image.open(path).convert("RGBA")
    if size and picture.size != size:
        raise MapButtonError(f"{path} is {picture.size}, not {size}")
    return np.asarray(picture, float)


def frames(local_root: Path) -> dict[tuple[int, int], np.ndarray]:
    return {(art, n): read(local_root / "census" / "frames" / row[0] / f"f{n}.png", (row[2], HEIGHT)) for art, row in BUTTONS.items() for n in (0, 1)}


def grid(art: int, fine: int = FINE) -> tuple[np.ndarray, np.ndarray]:
    """The units of each fine pixel's middle; the master stretches the art's frame by a hair (the kit's 6 px grid), and so does this."""
    _, _, wide, (w, h), _, _ = BUTTONS[art]
    return np.meshgrid((np.arange(w * fine) + 0.5) * wide / (w * fine), (np.arange(h * fine) + 0.5) * HEIGHT / (h * fine))


def reduced(picture: np.ndarray) -> np.ndarray:
    h, w = picture.shape[0] // FINE, picture.shape[1] // FINE
    return picture.reshape(h, FINE, w, FINE, -1).mean((1, 3))


def sampled(picture: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The picture's colours at points in its own pixels (a pixel's middle at .5)."""
    return np.dstack([ndi.map_coordinates(picture[..., c], [y - 0.5, x - 0.5], order=1, mode="nearest") for c in range(picture.shape[2])])


def worn(picture: np.ndarray, cover: np.ndarray, at: tuple[int, int] = (0, 0), strength: float = 1.0, edge: float = 0.0) -> np.ndarray:
    """The kit's common wear; none while places are measured, which its light would move."""
    return brass.worn(picture, cover, at=at, strength=strength, edge=edge) if WORN else picture


def solve(weights: np.ndarray, colours: np.ndarray, evenness: sparse.csc_matrix) -> np.ndarray:
    lay = sparse.csr_matrix(weights)
    return np.clip(splu((lay.T @ lay + evenness).tocsc()).solve(lay.T @ colours), 0, 255)


def bends(rows: int, turns: int, across: float, along: float, closed: bool, calm: np.ndarray | None = None) -> sparse.csc_matrix:
    """What holds a net's light even from row to row and along each row; `calm` holds some rows stronger."""
    def second(count: int, ring: bool) -> sparse.csr_matrix:
        one = np.eye(count)
        out = np.roll(one, 1, 0) - 2 * one + np.roll(one, -1, 0)
        if not ring:
            out[[0, -1]] = 0
        return sparse.csr_matrix(out)
    calm = np.ones(rows) if calm is None else calm
    a = sparse.kron(sparse.diags(np.clip(calm, 1, 6) ** 1.5) @ second(rows, False), sparse.eye(turns))
    b = sparse.kron(sparse.diags(calm), second(turns, closed))
    return (across * a.T @ a + along * b.T @ b + 1e-6 * sparse.eye(rows * turns)).tocsc()


def laid(rows: int, turns: int, row: np.ndarray, turn: np.ndarray, closed: bool) -> np.ndarray:
    """One line a pixel (its sample points in the second axis): the share of each node of a `rows` x `turns` net."""
    out = np.zeros((row.shape[0], rows * turns))
    which = np.repeat(np.arange(row.shape[0])[:, None], row.shape[1], 1)
    r0 = np.clip(np.floor(row).astype(int), 0, rows - 2)
    t0 = np.floor(turn).astype(int) if closed else np.clip(np.floor(turn).astype(int), 0, turns - 2)
    fr, ft = np.clip(row - r0, 0, 1), np.clip(turn - t0, 0, 1)
    for a, b, weight in ((0, 0, (1 - fr) * (1 - ft)), (1, 0, fr * (1 - ft)), (0, 1, (1 - fr) * ft), (1, 1, fr * ft)):
        np.add.at(out, (which, (r0 + a) * turns + (t0 + b) % turns), weight / row.shape[1])
    return out


def points(ys: np.ndarray, xs: np.ndarray, side: int = 5) -> tuple[np.ndarray, np.ndarray]:
    part = (np.arange(side) + 0.5) / side
    sy, sx = (g.ravel() for g in np.meshgrid(part, part, indexing="ij"))
    return xs[:, None] + sx, ys[:, None] + sy


# ---- the dome

def lamp_cells(art: int, number: int, grow: float = 0.0) -> np.ndarray:
    cx, cy = BUTTONS[art][4]
    dx, dy = LAMP_AT[number]
    yy, xx = np.mgrid[:HEIGHT, :BUTTONS[art][2]] + 0.5
    return np.hypot(xx - cx - dx, yy - cy - dy) < LAMP[number] + grow


def unrolled(arts: dict[tuple[int, int], np.ndarray], number: int) -> np.ndarray:
    """The dome's light in one frame, RGB by radius and angle, from both arts at once; the lamp and its lit wall are left out."""
    lays, colours = [], []
    calm = np.clip(tk.QUIET / np.maximum(np.arange(ROWS) * tk.STEP, tk.STEP), 1, 12)      # toward the middle the angles crowd together, and the dome is flat
    for art, (_, _, wide, _, (cx, cy), _) in BUTTONS.items():
        picture = arts[art, number]
        yy, xx = np.mgrid[:HEIGHT, :wide] + 0.5
        ys, xs = np.nonzero((picture[..., 3] > 127) & (np.hypot(xx - cx, yy - cy) < LAST) & ~lamp_cells(art, number, 1.6))
        px, py = points(ys, xs)
        lays.append(laid(ROWS, tk.TURNS, np.hypot(px - cx, py - cy) / tk.STEP, np.arctan2(py - cy, px - cx) % (2 * np.pi) / (2 * np.pi) * tk.TURNS, True))
        colours.append(picture[ys, xs][:, :3])
    return solve(np.vstack(lays), np.vstack(colours), bends(ROWS, tk.TURNS, tk.FLAT, ROUND, True, calm)).reshape(ROWS, tk.TURNS, 3)


def lamp_colours(arts: dict[tuple[int, int], np.ndarray], number: int) -> np.ndarray:
    """The lattice, 17 x 17 cells about the lamp's middle, the mean of both arts' cells of the same colour and distance: dark and light cells take turns."""
    kinds: dict[tuple[int, int], list[np.ndarray]] = {}
    cells = [(art, y, x) for art in BUTTONS for y, x in zip(*np.nonzero(lamp_cells(art, number, -0.9)))]
    shades = {art: np.median([arts[art, number][y, x, 1] for a, y, x in cells if a == art and (x + y) % 2 == 0]) > np.median([arts[art, number][y, x, 1] for a, y, x in cells if a == art and (x + y) % 2]) for art in BUTTONS}
    middle = 8
    for art, y, x in cells:
        cx, cy = BUTTONS[art][4]
        far = np.hypot(x + 0.5 - cx - LAMP_AT[number][0], y + 0.5 - cy - LAMP_AT[number][1])
        kinds.setdefault((int(round(far)), int(((x + y) % 2 == 0) == shades[art])), []).append(arts[art, number][y, x, :3])
    out = np.zeros((17, 17, 3))
    for y in range(17):
        for x in range(17):
            light = (x + y) % 2                                              # the middle cell is a dark one in both arts and frames
            far = np.hypot(x - middle, y - middle)
            out[y, x] = np.mean(kinds[min((k for k in kinds if k[1] == light), key=lambda k: abs(k[0] - far))], axis=0)
    return out


def dome(arts: dict[tuple[int, int], np.ndarray], art: int, number: int) -> np.ndarray:
    """The round button alone, RGBA 0..255 on the master."""
    cx, cy = BUTTONS[art][4]
    light = unrolled(arts, number)
    xx, yy = grid(art)
    scale = 1 / (xx[0, 1] - xx[0, 0])                                          # fine px a unit
    far, turn = np.hypot(xx - cx, yy - cy), np.arctan2(yy - cy, xx - cx) % (2 * np.pi)
    wide = np.concatenate([light, light[:, :4]], axis=1)
    colour = sampled(wide, turn / (2 * np.pi) * tk.TURNS + 0.5, np.minimum(far, LAST) / tk.STEP + 0.5)
    cover = np.clip((RING_OUT - far) * scale + 0.5, 0, 1)
    small, face = tk.crisp(reduced(colour)), reduced(cover)[..., 0]
    ring = reduced(np.clip((far - GROOVE) * scale + 0.5, 0, 1) * cover)[..., 0]
    small = worn(small, ring, strength=1.5, edge=0.0)
    small = worn(small, face * (1 - ring), at=(500, 260), strength=0.8, edge=0.0)       # the dome's own quiet unevenness, as the Travel button's

    # the lamp, sunk into the dome: a wall in shade toward the light and lit away from it, then the lattice
    lx, ly = xx - cx - LAMP_AT[number][0], yy - cy - LAMP_AT[number][1]
    lamp = LAMP[number]
    near, away = np.hypot(lx, ly), np.cos(np.arctan2(ly, lx) - np.radians(42.0))
    cells = lamp_colours(arts, number)
    lattice = cells[np.clip(np.floor(ly + 8.5).astype(int), 0, 16), np.clip(np.floor(lx + 8.5).astype(int), 0, 16)]
    dark = 1 - 0.55 * np.clip((near - lamp + 1.1) / 1.1, 0, 1) * np.clip(-away + 0.25, 0, 1)                      # the wall's shade on the lamp
    lattice = reduced(lattice * dark[..., None])
    wall = reduced(np.clip((lamp + RIM_LIT - near) * scale + 0.5, 0, 1))[..., 0]
    lit = reduced(np.clip(away, 0, 1) ** 1.6)[..., 0]
    shade = reduced(np.clip(-away, 0, 1) ** 1.2)[..., 0]
    metal = np.array([92.0, 86.0, 58.0]) if number == 0 else np.array([84.0, 92.0, 48.0])
    walled = small * (1 - 0.75 * shade[..., None]) * (1 - lit[..., None]) + metal * lit[..., None]
    small = small * (1 - wall[..., None]) + walled * wall[..., None]
    held = reduced(np.clip((lamp - near) * scale + 0.5, 0, 1))[..., 0][..., None]
    small = small * (1 - held) + lattice * held

    side = reduced(np.clip((SIDE[0] - far) * scale + 0.5, 0, 1) * np.clip((SIDE[3] - np.abs((np.degrees(turn) - SIDE[2] + 180) % 360 - 180)) / 14, 0, 1))[..., 0] * (1 - face)      # the ring's own dark side
    whole = face + side
    small, face = (small * face[..., None] + np.array(SIDE[1]) * side[..., None]) / np.maximum(whole, 1e-6)[..., None], whole
    strength, direction, end = SHADOW
    fall = reduced(np.clip((end - far) / (end - RING_OUT), 0, 1) * (0.25 + 0.75 * np.clip(0.5 + 0.7 * np.cos(turn - direction), 0, 1)))[..., 0] * strength
    alpha = face + (1 - face) * fall
    return np.dstack([small * (face / np.maximum(alpha, 1e-6))[..., None], alpha * 255])


# ---- the map

def map_place(art: int, x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The point of the 365 px picture that lies at a point of the button (units)."""
    return (x - BUTTONS[art][5] - MAP_FIT[0]) * MAP_FIT[2], (y - MAP_FIT[1]) * MAP_FIT[3]


def bent(picture: np.ndarray, first: float, last: float) -> np.ndarray:
    """The light above `first` bent so that it never passes `last`."""
    light = (picture @ LUMA)[..., None]
    held = np.where(light > first, first + (last - first) * np.tanh((light - first) / (last - first)), light)
    return picture * held / np.maximum(light, 1)


def crisped(picture: np.ndarray, soft: float, share: float) -> np.ndarray:
    return np.clip(picture + share * (picture - np.dstack([ndi.gaussian_filter(picture[..., c], soft) for c in range(3)])), 0, 255)


def paper(arts: dict[tuple[int, int], np.ndarray], picture: np.ndarray, art: int) -> tuple[np.ndarray, np.ndarray]:
    """The map as the button shows it, RGB on the master, and its cover."""
    xx, yy = grid(art)
    left = BUTTONS[art][5]
    u, v = map_place(art, xx, yy)
    big = picture.shape[0] / 365
    side = big * 365 / MAP_WIDTH / (BUTTONS[art][3][0] / BUTTONS[art][2] * FINE)
    smooth = np.dstack([ndi.gaussian_filter(picture[..., c], side * 0.4) for c in range(3)])
    cover = reduced(((xx >= left) & (xx < left + MAP_WIDTH)).astype(float))[..., 0]
    x0, y0, x1, y1 = MAP_SHEET
    out = crisped(reduced(sampled(smooth, np.clip(u, x0, x1) * big, np.clip(v, y0, y1) * big)), *MAP_CRISP)
    # the art's colours, broadly: read from art 812, whose map nothing covers
    whole = (arts[812, 0] + arts[812, 1])[:, 53:, :3] / 2
    given = sampled(np.dstack([ndi.gaussian_filter(picture[..., c], big * 2.4) for c in range(3)]), *(p * big for p in map_place(812, *(np.mgrid[:HEIGHT, :MAP_WIDTH][::-1] + np.array([53.5, 0.5])[:, None, None]))))
    def ground(plane):                                                          # the paper and the land between the ink, not the mean with it: the art lost most of the fine ink
        return ndi.gaussian_filter(ndi.percentile_filter(plane, PAPER[0], size=PAPER[1], mode="nearest"), MAP_TONE, mode="nearest")
    gain = np.dstack([ground(whole[..., c]) / ground(given[..., c]) for c in range(3)])
    sx, sy = reduced(xx)[..., 0], reduced(yy)[..., 0]
    out = np.clip(out * sampled(gain, np.clip(sx - left, 0.5, MAP_WIDTH - 0.5), sy), 0, 255)
    # the edge: the art's beige at each depth, the mean of its four sides, with the dashes quietly in it
    sides = [whole[k, 4:-4].mean(0) + whole[-1 - k, 4:-4].mean(0) + whole[4:-4, k].mean(0) + whole[4:-4, -1 - k].mean(0) for k in range(3)]
    depth = np.minimum(np.minimum(sx - left, left + MAP_WIDTH - sx), np.minimum(sy, HEIGHT - sy))
    beige = np.dstack([np.interp(depth, (0.5, 1.5, 2.5), [side[c] / 4 for side in sides]) for c in range(3)])
    band = np.clip((MAP_BAND[0] + 0.3 - depth) / 0.6, 0, 1)
    light = out @ LUMA
    around = ndi.gaussian_filter(light * band, 4) / np.maximum(ndi.gaussian_filter(band, 4), 1e-6)
    edged = beige * (1 + MAP_BAND[1] * (light / np.maximum(around, 1) - 1))[..., None]
    return np.clip(out + (edged - out) * band[..., None], 0, 255), cover


# ---- the magnifying glass

def in_ellipse(shape: tuple[float, ...], x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Radius (1 on the line) and angle of a point in an ellipse's own measure."""
    cx, cy, a, b, turned = shape
    c, s = np.cos(np.radians(turned)), np.sin(np.radians(turned))
    u, v = ((x - cx) * c + (y - cy) * s) / a, (-(x - cx) * s + (y - cy) * c) / b
    return np.hypot(u, v), np.arctan2(v, u) % (2 * np.pi)


def rim_place(x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """0 on the glass's edge, 1 on the outline; the angle about the glass."""
    inner, _ = in_ellipse(INNER, x, y)
    outer, turn = in_ellipse(OUTER, x, y)
    inside, outside = (inner - 1) * INNER[3], (1 - outer) * OUTER[3]
    return inside / np.maximum(inside + outside, 0.35), turn


def handle_place(x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Along the handle's axis (units), across it (-1 on the upper edge, 1 on the lower), and the half width there."""
    (x0, y0), (x1, y1) = AXIS
    long = np.hypot(x1 - x0, y1 - y0)
    ux, uy = (x1 - x0) / long, (y1 - y0) / long
    s, w = (x - x0) * ux + (y - y0) * uy, -(x - x0) * uy + (y - y0) * ux
    half = np.interp(s, *zip(*WIDTH), left=0.0, right=0.0)
    return s, w, half


def rim(art: np.ndarray, xx: np.ndarray, yy: np.ndarray) -> np.ndarray:
    """The iron rim's colours at each point, read along its own ellipses."""
    turns, rows = 48, int(round((RIM_REACH[1] - RIM_REACH[0]) / RIM_STEP)) + 1
    cy, cx = np.mgrid[:HEIGHT, :111] + 0.5
    at, _ = rim_place(cx, cy)
    s, w, half = handle_place(cx, cy)
    ys, xs = np.nonzero((art[..., 3] > 127) & (at > -0.05) & (at < 0.97) & ~((s < COLLAR[1]) & (np.abs(w) < 2.6)))
    px, py = points(ys, xs)
    place, turn = rim_place(px, py)
    light = solve(laid(rows, turns, (place - RIM_REACH[0]) / RIM_STEP, turn / (2 * np.pi) * turns, True), art[ys, xs][:, :3], bends(rows, turns, 0.006, 0.6, True)).reshape(rows, turns, 3)
    place, turn = rim_place(xx, yy)
    wide = np.concatenate([light, light[:, :3]], axis=1)
    return sampled(wide, turn / (2 * np.pi) * turns + 0.5, np.clip((place - RIM_REACH[0]) / RIM_STEP, 0, rows - 1) + 0.5)


def handle(art: np.ndarray, xx: np.ndarray, yy: np.ndarray) -> np.ndarray:
    """The wooden handle's colours at each point, read along and across it."""
    rows, turns = 11, 28                                                       # across (-1 to 1), along
    cy, cx = np.mgrid[:HEIGHT, :111] + 0.5
    s, w, half = handle_place(cx, cy)
    ys, xs = np.nonzero((art[..., 3] > 127) & (np.abs(w) < half - 0.35) & (s < 33.2))
    px, py = points(ys, xs)
    s, w, half = handle_place(px, py)
    first, step = -3.6, 38.6 / (turns - 1)
    net = laid(rows, turns, (np.clip(w / np.maximum(half, 0.5), -1, 1) + 1) / 2 * (rows - 1), (s - first) / step, False)
    light = solve(net, art[ys, xs][:, :3], bends(rows, turns, 0.03, 0.12, False)).reshape(rows, turns, 3)
    s, w, half = handle_place(xx, yy)
    return sampled(light, np.clip((s - first) / step, 0, turns - 1) + 0.5, (np.clip(w / np.maximum(half, 0.5), -1, 1) + 1) / 2 * (rows - 1) + 0.5)


def grain(xx: np.ndarray, yy: np.ndarray) -> np.ndarray:
    """Dark pores and paler fibres along the handle, about 1."""
    s, w, half = handle_place(xx, yy)
    rng = np.random.default_rng(6769)
    noise = np.zeros((96, 320))
    for long, fine, share in ((14.0, 0.7, 1.0), (22.0, 1.8, 0.6), (8.0, 0.0, 0.8)):
        layer = ndi.gaussian_filter(rng.standard_normal(noise.shape), (fine, long))
        noise += share * layer / layer.std()
    noise /= noise.std()
    pores = -np.clip(-noise - 0.9, 0, 1.6)
    round_across = np.arcsin(np.clip(w / np.maximum(half, 0.5), -1, 1)) / np.pi + 0.5       # the fibres crowd at the edges of a round handle
    field = ndi.map_coordinates(0.07 * noise + 0.26 * pores, [round_across * 92 + 2, (s + 4) * 8], order=1, mode="nearest")
    return 1 + field


def marked(picture: np.ndarray) -> np.ndarray:
    """The map without the names under the glass, whose cut words the art does not show, and with the narrow water as heavy as the art's line."""
    big = picture.shape[0] / 365
    out = picture.copy()
    rng = np.random.default_rng(6769)
    for box in WORDS:
        x0, y0, x1, y1 = (int(round(v * big)) for v in box)
        edge = int(6 * big)
        part = out[y0 - edge:y1 + edge, x0 - edge:x1 + edge]
        light = part @ LUMA
        inside = np.zeros(light.shape)
        inside[edge:-edge, edge:-edge] = 1
        ink = ndi.binary_dilation(light < ndi.percentile_filter(light, 70, size=int(5 * big) | 1) - 9, iterations=max(int(big / 2), 1)) & (inside > 0)
        bare = np.dstack([ndi.gaussian_filter(part[..., c] * ~ink, 1.6 * big) for c in range(3)]) / np.maximum(ndi.gaussian_filter((~ink).astype(float), 1.6 * big), 1e-3)[..., None]
        soft = ndi.gaussian_filter(ink.astype(float), 0.3 * big)[..., None]
        out[y0 - edge:y1 + edge, x0 - edge:x1 + edge] = part * (1 - soft) + (bare + rng.normal(0, 6, light.shape)[..., None]) * soft
    x0, y0, x1, y1 = SHORE
    yy, xx = (np.mgrid[:out.shape[0], :out.shape[1]] + 0.5) / big
    bare = np.clip(np.minimum(np.minimum(xx - x0, x1 - xx), np.minimum(yy - y0, y1 - yy)) + 0.5, 0, 1)[..., None]
    land = np.percentile(out[int(84 * big):int(96 * big), int(276 * big):int(300 * big)], 65, axis=(0, 1))
    out = out * (1 - bare) + (land + rng.normal(0, 6, yy.shape)[..., None]) * bare
    x0, y0 = 245, 45                                                                # px of the 365: the piece of the map round the water
    yy, xx = (np.mgrid[:int(105 * big), :int(55 * big)] + 0.5) / big
    far = np.full(yy.shape, np.inf)
    for (ax, ay), (bx, by) in zip(COAST, COAST[1:]):
        along = np.clip(((xx + x0 - ax) * (bx - ax) + (yy + y0 - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
        far = np.minimum(far, np.hypot(xx + x0 - ax - along * (bx - ax), yy + y0 - ay - along * (by - ay)))
    def uneven(soft):
        field = ndi.gaussian_filter(rng.standard_normal(yy.shape), soft * big)
        return field / field.std()
    ink = np.clip((COAST_INK[0] + 0.45 * uneven(1.6) + 0.25 * uneven(0.5) - far) / 2.4 + 0.5, 0, 1)[..., None]      # a pen's line soaked into the paper: its width and depth change
    place = np.s_[int(y0 * big):int(y0 * big) + yy.shape[0], int(x0 * big):int(x0 * big) + yy.shape[1]]
    depth = COAST_INK[1] * (1 + 0.14 * uneven(2.2) + 0.10 * uneven(0.4))[..., None]
    drawn = (0.75 * np.median(out[place], axis=(0, 1)) + 0.25 * out[place]) * depth
    out[place] = out[place] * (1 - ink) + drawn * ink
    return out


def glass(art: np.ndarray, picture: np.ndarray, xx: np.ndarray, yy: np.ndarray) -> np.ndarray:
    """What the glass shows: the map under it, enlarged, in the original's own light."""
    big = picture.shape[0] / 365
    mx, my, zoom = LENS[GLASS]
    if GLASS == "marks":
        picture = marked(picture)
    x0, y0 = int((mx - 22 * zoom) * big), int((my - 18 * zoom) * big)
    near = picture[y0:y0 + int(38 * zoom * big), x0:x0 + int(44 * zoom * big)]                 # only the part the glass can show
    def view(x, y, soft):
        if GLASS == "marks":
            rows = np.linspace(4, 34, 61)
            shore = 94 + (np.interp(my + (rows - 18) * zoom, *zip(*((b, a) for a, b in COAST))) - mx) / zoom
            x = x - np.interp(y, rows, ndi.gaussian_filter1d(np.interp(rows, *zip(*COAST_ART)) - shore, 4))
        return sampled(np.dstack([ndi.gaussian_filter(near[..., c], soft) for c in range(3)]), (mx + (x - 94) * zoom) * big - x0, (my + (y - 18) * zoom) * big - y0)
    cy, cx = np.mgrid[:HEIGHT, :111] + 0.5
    inside = (in_ellipse(INNER, cx, cy)[0] < 1.02).astype(float)
    ink = view(cx, cy, big * zoom * 0.45) @ LUMA
    def broad(plane):
        return ndi.gaussian_filter(plane * inside, LENS_SOFT) / np.maximum(ndi.gaussian_filter(inside, LENS_SOFT), 1e-6)
    tone = np.dstack([broad(art[..., c]) for c in range(3)])
    base = broad(ink)
    shown = view(xx, yy, big * zoom / 3.6 / FINE)
    ratio = (shown @ LUMA) / np.maximum(sampled(base[..., None], xx, yy)[..., 0], 20)
    light = sampled(tone, xx, yy)
    tint = shown / np.maximum(shown @ LUMA, 1)[..., None]                       # a breath of the map's own colour, as in the art
    out = light * (1 + 0.85 * (ratio - 1))[..., None] * (0.7 + 0.3 * tint / tint.mean((0, 1)))
    return np.clip(bent(out, *GLASS_PEAK), 0, 255)                                 # the glint no brighter than the art's


def over(ground: np.ndarray, colour: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """Straight-alpha colours (RGBA, 0..1 alpha) with a layer laid on."""
    alpha = cover + ground[..., 3] * (1 - cover)
    rgb = (colour * cover[..., None] + ground[..., :3] * (ground[..., 3] * (1 - cover))[..., None]) / np.maximum(alpha, 1e-6)[..., None]
    return np.dstack([rgb, alpha])


def magnifier(arts: dict[tuple[int, int], np.ndarray], picture: np.ndarray, ground: np.ndarray) -> np.ndarray:
    """The glass with its shadow over the map (RGBA, 0..1 alpha)."""
    art = (arts[811, 0] + arts[811, 1]) / 2
    xx, yy = grid(811)
    scale = 1 / (xx[0, 1] - xx[0, 0])
    outer, _ = in_ellipse(OUTER, xx, yy)
    inner, _ = in_ellipse(INNER, xx, yy)
    disc = np.clip((1 - outer) * OUTER[3] * scale + 0.5, 0, 1)
    hole = np.clip((1 - inner) * INNER[3] * scale + 0.5, 0, 1)
    s, w, half = handle_place(xx, yy)
    wood = np.clip((half - np.abs(w)) * scale + 0.5, 0, 1) * (half > 0)
    neck = np.clip((COLLAR[2] - np.abs(w)) * scale + 0.5, 0, 1) * (s > COLLAR[0]) * (s < COLLAR[1])

    solid = np.maximum(np.maximum(disc, wood), neck)
    (dx, dy), soft, strength = CAST
    cast = ndi.gaussian_filter(ndi.shift(solid, (dy * scale, dx * scale), order=1), soft * scale)
    out = ground.copy()
    out[..., :3] *= 1 - strength * reduced(cast)[..., 0][..., None]

    round_neck = np.sqrt(np.clip(1 - (w / COLLAR[2]) ** 2, 0, 1))
    ends = 0.3 + 0.7 * np.clip((s - COLLAR[0] - 0.8) / 1.6, 0, 1) * np.clip((COLLAR[1] - 0.6 - s) / 1.6, 0, 1)                # black where it leaves the handle and where it meets the rim
    iron = np.array([44.0, 46.0, 47.0]) * ((0.2 + 0.8 * round_neck) * ends * np.clip(1.1 - 0.8 * w / COLLAR[2], 0.25, 1.9))[..., None]
    out = over(out, worn(reduced(iron * neck[..., None]) / np.maximum(reduced(neck), 1e-6), reduced(neck)[..., 0], at=(90, 820), strength=2.6, edge=0.0), reduced(neck)[..., 0])

    metal = tk.crisp(reduced(rim(art, xx, yy)))
    metal = worn(metal, reduced(disc)[..., 0], at=(300, 700), strength=1.5, edge=0.0)
    glint = np.clip((metal @ LUMA - 62) / 40, 0, 1)                                 # the rim's highlight is broken, as rough iron's; its mean stays
    if WORN:
        metal = metal * (1 + GLINTS * glint * (brass.field(glint.shape, (820, 240)) - 1))[..., None]
    metal = bent(metal, *GLINT_PEAK)
    seen = tk.crisp(reduced(glass(art, picture, xx, yy)))
    out = over(out, metal, reduced(disc)[..., 0])
    out = over(out, seen, reduced(hole)[..., 0])

    timber = tk.crisp(reduced(handle(art, xx, yy))) * (reduced(grain(xx, yy)) if WORN else 1)
    return over(out, np.clip(timber, 0, 255), reduced(wood)[..., 0])


def beside(arts: dict[tuple[int, int], np.ndarray], picture: np.ndarray, art: int) -> np.ndarray:
    """What stands beside the dome, the same in both frames (RGBA, 0..1 alpha)."""
    ground = np.dstack(paper(arts, picture, art))
    return magnifier(arts, picture, ground) if art == 811 else ground


def button(arts: dict[tuple[int, int], np.ndarray], ground: np.ndarray, art: int, number: int) -> np.ndarray:
    round_part = dome(arts, art, number)
    out = over(ground, round_part[..., :3], round_part[..., 3] / 255)
    return np.dstack([out[..., :3], out[..., 3] * 255])


def continent(local_root: Path) -> np.ndarray:
    return read(local_root.parent / "hd-maps" / "ARC-RENDER-3065" / "pictures" / "map_zoomed.png", (1460, 1460))[..., :3]


def built(local_root: Path, art: int) -> list[np.ndarray]:
    arts, picture = frames(local_root), continent(local_root)
    ground = beside(arts, picture, art)
    return [np.clip(np.rint(button(arts, ground, art, number)), 0, 255).astype(np.uint8) for number in (0, 1)]


def build(local_root: Path, out: Path) -> dict[str, str]:
    out.mkdir(parents=True, exist_ok=True)
    made = {}
    with ProcessPoolExecutor(len(BUTTONS)) as workers:
        for art, pictures in zip(BUTTONS, workers.map(built, [local_root] * len(BUTTONS), BUTTONS)):
            for state, picture in zip(STATES, pictures):
                path = out / f"{BUTTONS[art][1]}{state}.png"
                Image.fromarray(picture, "RGBA").save(path)
                made[path.stem] = hashlib.sha256(path.read_bytes()).hexdigest()
    return made


# ---- measuring

def at_original_size(part: np.ndarray, art: int) -> np.ndarray:
    """The part over black, RGB, averaged over the original's pixels."""
    flat = (part[..., :3] * part[..., 3:] / 255).astype(np.float32)
    return np.dstack([np.asarray(Image.fromarray(flat[..., c], "F").resize((BUTTONS[art][2], HEIGHT), Image.BOX), float) for c in range(3)])


def moved(before: np.ndarray, after: np.ndarray, where: np.ndarray) -> tuple[float, float]:
    """How far `after` lies from `before` (units, right and down) inside a place, from their light, least squares."""
    before, after = ndi.gaussian_filter(before, 0.8), ndi.gaussian_filter(after, 0.8)
    total = np.zeros(2)
    for _ in range(12):
        now = ndi.shift(after, (-total[1], -total[0]), order=1, mode="nearest")
        gy, gx = np.gradient(now)
        lay = np.column_stack([gx[where], gy[where], now[where], np.ones(where.sum())])
        step = np.linalg.lstsq(lay, before[where], rcond=None)[0]
        total += step[:2]
        if np.abs(step[:2]).max() < 1e-3:
            break
    return float(total[0]), float(total[1])


def places(art: int) -> dict[str, np.ndarray]:
    yy, xx = np.mgrid[:HEIGHT, :BUTTONS[art][2]] + 0.5
    cx, cy = BUTTONS[art][4]
    far = np.hypot(xx - cx, yy - cy)
    out = {"round": far < 11, "ring": (far > 15.5) & (far < 20), "dome": (far > 9) & (far < 15.5), "lamp": far < 9}
    if art == 812:
        return out | {"map": (xx > BUTTONS[art][5] + 4) & (xx < 102) & (yy > 4) & (yy < 52)}
    at, _ = rim_place(xx, yy)
    s, w, half = handle_place(xx, yy)
    glassy, wooden = at < 1.15, np.abs(w) < half + 1.2
    return out | {"map": (xx > BUTTONS[art][5] + 4) & (at > 1.5) & ~((w > -half - 2) & (w < half + 7) & (half > 0)) & (xx < 101) & (yy > 4) & (yy < 52), "rim": (at > 0.0) & glassy & (xx < 110) & (s > 41), "glass": in_ellipse(INNER, xx, yy)[0] < 0.92, "handle": wooden & (s < 33)}


def circle(picture: np.ndarray, art: int) -> tuple[float, float, float]:
    """The ring's inner edge, where the black groove turns to brass, in 72 directions: the middle (units from the dome's) and radius of the circle through it, by its median."""
    light, (cx, cy) = picture @ LUMA, BUTTONS[art][4]
    radii, x, y = np.arange(14.0, 19.6, 0.05), 0.0, 0.0
    turns = (np.arange(72) + 0.5) * np.pi / 36
    lay = np.column_stack([np.cos(turns), np.sin(turns), np.ones(72)])
    for _ in range(4):
        rays = ndi.map_coordinates(light, [cy + y + np.outer(np.sin(turns), radii) - 0.5, cx + x + np.outer(np.cos(turns), radii) - 0.5], order=1, mode="nearest")
        low, high = rays[:, :60].argmin(1), rays[:, 50:].max(1)
        edge = np.array([radii[k + int(np.argmax(ray[k:] > (ray[k] + top) / 2))] for ray, k, top in zip(rays, low, high)])
        held = np.ones(72, bool)
        for _ in range(6):
            fit = np.linalg.lstsq(lay[held], edge[held], rcond=None)[0]
            off = np.abs(lay @ fit - edge)
            held = off <= max(2.5 * np.median(off), 0.1)
        x, y = x + fit[0], y + fit[1]
    return float(x), float(y), float(fit[2])


def measure(local_root: Path, masters: Path) -> float:
    """Prints where each piece lies against the original's (the light of the part without its wear and grain) and both mean colours; returns the farthest offset of the ring's circle."""
    global WORN
    arts, worst = frames(local_root), 0.0
    WORN = False
    picture = continent(local_root)
    plain = {}
    for art in BUTTONS:
        ground = beside(arts, picture, art)
        plain |= {(art, n): at_original_size(button(arts, ground, art, n), art) for n in (0, 1)}
    WORN = True
    for art, row in BUTTONS.items():
        for number, state in enumerate(STATES):
            part = at_original_size(read(masters / f"{row[1]}{state}.png", row[3]), art)
            before = arts[art, number][..., :3] * (arts[art, number][..., 3:] / 255)
            print(f"{row[1]}{state}")
            a, b = circle(before, art), circle(part, art)
            print(f"  circle  original {a[0]:+.2f} {a[1]:+.2f} r {a[2]:.2f}, part {b[0]:+.2f} {b[1]:+.2f} r {b[2]:.2f}, difference {b[0] - a[0]:+.2f} {b[1] - a[1]:+.2f}")
            sizes = [np.sqrt(((picture[..., 1] - picture[..., 0] > 22) & places(art)["round"]).sum() / np.pi) for picture in (before, part)]
            print(f"  green   radius of the lamp's cells {sizes[0]:.2f} -> {sizes[1]:.2f}")
            worst = max(worst, abs(b[0] - a[0]), abs(b[1] - a[1]))
            for name, where in places(art).items():
                place = " " * 14                                                 # the glass shows finer ink than the art: its light tells no place
                if name == "round":
                    continue
                if name != "glass":
                    dx, dy = moved(before @ LUMA, plain[art, number] @ LUMA, where)
                    place = f" {dx:+.2f} {dy:+.2f} "
                print(f"  {name:7} offset{place:14} mean RGB {' '.join(f'{v:.0f}' for v in before[where].mean(0))} -> {' '.join(f'{v:.0f}' for v in part[where].mean(0))}")
    return worst


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("self-test")
    for name, folder in (("build", "--out"), ("measure", "--masters")):
        command = sub.add_parser(name)
        command.add_argument(folder, type=Path, required=True)
        command.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        import unittest
        from tools.steamwoven_ui.maps import test_map_buttons
        return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_map_buttons)).wasSuccessful() else 1
    root = args.local_root or prompt_library.default_local_root()
    try:
        if args.command == "measure":
            print(f"farthest offset of the ring's circle {measure(root, args.masters):.2f} units")
        elif root.resolve() not in args.out.resolve().parents:
            print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
            return 2
        else:
            print(json.dumps(build(root, args.out), indent=1))
    except (MapButtonError, OSError) as error:
        print(f"map_buttons: {error}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
