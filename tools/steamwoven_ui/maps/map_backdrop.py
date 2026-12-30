"""ARC-UI-2932 (batch BD-E, with ARC-UI-3112): the world map window's frame `backdrop.mapmain` (art 138), no new generated picture in it.

    python3 -B tools/steamwoven_ui/maps/map_backdrop.py build [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/maps/map_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, `backdrop.mapmain.png` (2880 x 1440 px, 3.6 px a unit) and `map.json`:

- the original's one plank (`plank.py`, ARC-UI-5833, owner 2026-12-25: one wood under all these windows), under the upper strip's shade;
- the map view's hole (150, 11, 501 x 365 units) as a black well, and round it and round the two readout wells the original's gilt lines, 2 units wide, drawn by rule in the original's own colours along them;
- the compass rose and the Travel button's ring are the original's own, enlarged by Real-ESRGAN without its letters (a pinned picture, `SIGNS_PICTURE`) and corrected to the art's pixels, on the bare wood;
- the letters N E S W are sunk into the badges as in the original: the art's own strokes (`LETTERS`), red paint on the floor, a dark wall at the left and the top, a light lip at the right and the bottom;
- the route legend is paint soaked into the same plank: its shapes fitted to the art, the paint's light the plank's own furrows and ridges with the art's stripes, a scorched halo round it (`painted_legend`);
- the bracket at the lower edge is cut from the HD pack's frame (pack first, #3206) and takes the original's place and light; every shadow is fitted to the original's;
- the Travel button's dome, painted in as in the original (owner 2026-12-24, #5491): the live button's own plate at its own place. It is today's master on purpose: the button lies over it, so after a new dome the frame is built again and shown to the owner (ARC-UI-6101).

No lens ring, zoom button or view button is in it: those are live parts. No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.interpolate import make_interp_spline

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402
from tools.steamwoven_ui.materials.cast_shadow import polygon_cover  # noqa: E402
from tools.steamwoven_ui.materials import plank as pk  # noqa: E402
from tools.steamwoven_ui.books import reading_backdrop as rb  # noqa: E402
from tools.steamwoven_ui.schematics import schematic_surface as ss  # noqa: E402

IDENT = "backdrop.mapmain"
K = ss.K                                         # master px per unit
PACK_K = rb.PACK_K
UNITS = (800, 400)
ART = "138-mapmain"
PACK_FRAME = "interface/world-map/panels/mapmain-f000.png"
VIEW = (150, 11, 651, 376)                       # units (x0, y0, x1, y1): AreaWorldMapArtLayout.View
READOUTS = ((682, 159, 772, 177), (682, 191, 772, 209))   # the black wells; the window writes its 60 x 18 boxes (ReadoutWest, ReadoutSouth) inside them
LINE = 2                                         # units: the gilt line round the view and the readouts
LINE_SOFT = 6.0                                  # units: how softly the line's colour follows the original's along it
BEVEL = (0.62, 1.12, 1.22, 1.08, 0.80)           # light across the line, outside to inside
LUMA = np.array([0.299, 0.587, 0.114])


@dataclass(frozen=True)
class Place:
    """Where a part of the pack's frame goes: out = at + (pack - centre) * scale, units."""
    box: tuple[float, float, float, float]       # the part and its surround in the pack's frame, units
    centre: tuple[float, float]
    at: tuple[float, float]
    scale: tuple[float, float]


# The rose and the Travel button's ring are art 138's own, enlarged four times (`upscale_input`, Real-ESRGAN, pinned) and corrected to the art's pixels: places are the original's.
SIGNS = (656, 0, 800, 400)                       # units: the crop of the pinned picture
SIGNS_PICTURE = ("outbox/ARC-UI-2932-signs/realesrgan-x4plus.png", "b0e30c85a32bc2ae75a932a21986801bdcf209b89edbf10c10cb9d7079fbee22")
SIGNS_ROUNDS = 3                                 # corrections of the enlarged crop toward the original
ROSE = (664, 8, 794, 154)
BADGES = {"N": (727.46, 36.72, 10.3), "W": (693.69, 74.24, 8.2), "E": (761.12, 74.21, 8.2), "S": (727.5, 108.41, 8.3)}   # centre and radius, circles fitted to art 138
HUB = (727.5, 74.2, 19.8)
ARMS = (((723.3, 46.0), (732.0, 46.0), (732.0, 62.0), (723.3, 62.0)), ((723.0, 84.0), (732.0, 84.0), (732.0, 101.0), (723.0, 101.0)), ((727.4, 13.0), (729.1, 27.0), (725.7, 27.0)),
        ((725.0, 116.0), (730.0, 116.0), (727.5, 150.8)), ((667.8, 74.5), (686.5, 72.7), (686.5, 76.2)), ((789.0, 74.5), (768.5, 72.7), (768.5, 76.2)),
        ((700.5, 70.2), (716.0, 70.2), (716.0, 79.0), (700.5, 79.0)), ((738.5, 70.2), (754.0, 70.2), (754.0, 79.0), (738.5, 79.0)),   # the level arms with their black lower side
        ((717.3, 27.6), (726.0, 30.2), (719.6, 36.4)), ((737.8, 27.3), (736.4, 36.8), (728.4, 29.8)), ((717.7, 47.0), (719.6, 37.6), (726.0, 43.8)), ((737.4, 47.0), (728.9, 43.8), (735.3, 37.6)))   # the four corners of the plate behind N
# The letters' strokes, units, along the middle of the one-pixel lines painted in art 138: straight pieces, and S as a smooth curve through its points.
LETTERS = {
    "N": (((724.5, 32.0), (724.5, 41.0)), ((724.7, 32.2), (730.3, 40.8)), ((730.5, 32.0), (730.5, 41.0))),
    "W": (((689.2, 70.0), (691.4, 78.8), (693.6, 71.0), (695.7, 78.8), (698.4, 70.0)),),
    "E": (((759.5, 70.0), (759.5, 79.0)), ((759.0, 70.5), (763.2, 70.5)), ((759.0, 74.5), (763.2, 74.5)), ((759.0, 78.5), (763.2, 78.5))),
    "S": (((730.0, 105.5), (728.4, 105.45), (727.0, 105.8), (726.5, 107.0), (726.9, 108.4), (728.2, 109.4), (729.3, 110.4), (729.5, 111.8), (728.9, 113.0), (727.5, 113.5), (726.0, 113.0)),),
}
LETTER_STROKE = 1.05                             # units
LETTER_RED = (105, 0, 0)                         # the art's
LETTER_WALL = ((0.85, 0.28), (0.40, 0.33, 0.26)) # the shaded wall: how far it reaches left and up of the paint, units, and its share of the metal's light (the art's pixels left of a stroke are 49, 33, 12 on metal of 115, 82, 33)
LETTER_LIP = ((0.36, 0.30), 1.28)                # the lit slope at the right and the bottom, and its light
LETTER_DEPTH = (0.22, 0.60, 1.03)                # the wall's shadow on the paint: how far it reaches in, units; the paint's light at the wall and at the lit side (the mean stays the art's)
LETTER_EDGE = 0.05                               # units: how soft the cut's outer edge is
BADGE_FACE = 0.78                                # the share of a badge's radius that is face: all of the letter, none of the rim
# The route legend's shapes, units, fitted to the red of art 138: the cross (centre, reach, half width inside and at the ends, how late it widens), the dots, the arrows (left, head, tip, middle row, half
# height of the body and of the head) and the lines (two ends, width).
LEGEND_CROSS = (683.99, 279.92, 7.7, 1.0, 4.5, 6.0)
LEGEND_DOTS = ((710.27, 296.06, 3.5), (745.67, 277.99, 3.7), (776.06, 303.21, 3.6))
LEGEND_ARROWS = ((706.41, 713.43, 719.75, 279.76, 2.8, 6.51), (765.48, 772.48, 779.38, 282.48, 2.88, 6.61), (737.67, 744.7, 751.13, 295.64, 2.95, 6.41))
LEGEND_LINES = ((690.6, 284.45, 706.4, 293.5, 1.7), (714.4, 293.9, 741.4, 280.0, 1.7), (748.5, 280.2, 773.2, 300.8, 1.7))
RING_AT, RING_RADIUS = (726.1, 340.99), 35.0       # the original's ring, a little lower than the dome in it: the gap is wider below
RING_HOLE = 28.6                                 # units: black inside the ring's metal
DOME = "plate.maptravelbut"
DOME_AT = (698, 312)                             # AreaWorldMapArtLayout.Button(Travel)
BRACKET = (290, 338, 508, 398)                   # the lower edge's bracket (the live cover 217 is its upper half)
BRACKET_MOVE = (-1.06, 0.45)                     # units: from the pack's place to the original's, fitted on both capsules
BRACKET_CAPS = ((298.9, 360.1, 365.2, 391.1), (430.5, 360.1, 496.2, 391.1))   # the two capsules, units
BRACKET_PLATE = (330.0, 366.0, 465.0, 391.0)
BRACKET_RING = (397.1, 369.0, 25.7)
BRACKET_HOLE = (398.56, 369.2, 20.25)            # clear: the wood passes behind it, seen in the continent view, which has no compass button
BRACKET_RIM = 1.0                                # units: the bright edge round the opening, in the original's colours along it
BRACKET_PINS = ((294.1, 373.5, 298.8, 377.7, 1.7), (492.9, 374.0, 500.8, 377.1, 1.1))   # the small bright pins at its two ends, on the gilt line (window units, with the corner's radius)
SCRATCHED = (446.0, 372.0, 488.0, 382.0, 1.6)    # the pack's units, and how softly it ends: a level row of scratches across the right capsule, which the art does not have
CAP_STEP = 526                                   # pack px from a place of the left capsule to the same place of the right one
RAGGED_RING = (0.9, 2.2)                         # units: how far from the opening the pack's ring is ragged, at its right and at its left
RUN_SOFT = 0.8                                   # units: how far brass run out over a ragged edge is softened
RIM_JOIN = 6.0                                   # units above row 376 over which the cover's rim takes the lower half's colours
PIN_SOFT = 0.42                                  # units: how softly a pin's light runs between the art's pixels
FACE_SOFT = 0.7                                  # units: how far a badge's bare metal is softened from the art's pixels
GRAIN = 0.03                                     # a bare badge's grain, the share of its light
# Each shadow as layers (dx, dy, softness in units, strength), fitted to art 138 over the bare plank; the original's gilt lines cast none.
SHADOWS = {"rose": ((3.3, 3.9, 1.6, 0.64),), "legend": ((0.0, -0.6, 4.9, 1.95), (0.0, 0.2, 0.6, 0.6)), "ring": ((5.8, 6.1, 1.7, 0.67),), "bracket": ((6.2, 4.2, 1.1, 0.42), (1.2, 2.4, 0.3, 0.95))}
LEGEND_TINT = (0.75, 1.08, 1.5)                  # the legend's halo is a warm brown
LEGEND_CHAR = ((0.0, -0.3, 1.9, 2.1), (0.5, 1.0, 1.1))   # the darker, nearly black red scorch close round the cross, half as strong round the dots, and the share each channel takes of it
LEGEND_RELIEF = 2.2                              # units: the plank's furrows and ridges are its light against the mean of this surround
LEGEND_PAINT = (0.55, 0.9)                       # how strongly the paint and the scorched wood follow that relief
LEGEND_CORE = 0.35                               # units: from this depth inside its outline a sign is whole
LEGEND_LINE_GRAIN = 1.7                          # the thin route lines cross the grain: how much more strongly they follow the relief
LEGEND_SOAK = ((0.3, 0.13), 0.2, 3.2, 0.12)         # the paint's edge: softened along and across the grain, units; moved by the relief; how sharp it is then; how far it runs out, which keeps the tips
BRACKET_SOFT = 1.2                               # units: how closely its light follows the original's from place to place



class MapError(Exception):
    """An input that cannot be used."""


def largest(mask: np.ndarray) -> np.ndarray:
    labels, count = ndi.label(mask)
    if not count:
        raise MapError("no part found in the pack's frame")
    return labels == 1 + int(np.argmax(ndi.sum_labels(mask, labels, range(1, count + 1))))


def disc(shape: tuple[int, int], x: float, y: float, r: float) -> np.ndarray:
    """An anti-aliased disc's coverage; x, y, r in pixels."""
    yy, xx = np.mgrid[0:shape[0], 0:shape[1]] + 0.5
    return np.clip(r + 0.5 - np.hypot(xx - x, yy - y), 0, 1)


def crop(frame: np.ndarray, box) -> tuple[np.ndarray, int, int]:
    x0, y0, x1, y1 = (round(v * PACK_K) for v in box)
    return frame[y0:y1, x0:x1], x0, y0


def brass_cover(part: np.ndarray, low: float, high: float, known: np.ndarray | None = None) -> np.ndarray:
    """Brass on the pack's dull wood: by how yellow and light it is at the edge, whole inside, the largest piece alone."""
    warm = part[..., 0] - part[..., 2]
    soft = np.clip((np.minimum(part @ LUMA, warm * 1.6) - low) / (high - low), 0, 1)
    if known is not None:
        soft = np.maximum(soft, known)           # shapes known to be the part join its pieces
    body = ndi.binary_fill_holes(largest(ndi.binary_closing(soft > 0.5, iterations=2)))
    core = ndi.binary_erosion(body, iterations=2)
    return np.where(core, 1.0, soft * ndi.binary_dilation(body, iterations=1))


def line_shape(line: tuple, width: float) -> list:
    """A route line's rectangle, units."""
    ax, ay, bx, by, _ = line
    nx, ny = np.array([ay - by, bx - ax]) / np.hypot(bx - ax, by - ay) * width / 2
    return [(ax + nx, ay + ny), (bx + nx, by + ny), (bx - nx, by - ny), (ax - nx, ay - ny)]


def legend_cover() -> np.ndarray:
    """The route legend at the master's size, by its shapes."""
    x, y, reach, inner, outer, late = LEGEND_CROSS
    side = [(-inner - (outer - inner) * t ** late, -inner - (reach - inner) * t) for t in np.linspace(0, 1, 12)]
    arm, cross = side + [(-u, v) for u, v in side[::-1]], []
    for _ in range(4):
        cross += [(x + u, y + v) for u, v in arm]
        arm = [(-v, u) for u, v in arm]
    shapes = [cross]
    for x0, head, tip, row, body, wing in LEGEND_ARROWS:
        shapes.append([(x0, row - body), (head, row - body), (head, row - wing), (tip, row), (head, row + wing), (head, row + body), (x0, row + body)])
    shapes += [line_shape(line, line[4]) for line in LEGEND_LINES]
    size = ss.ZONE[::-1]
    return np.maximum.reduce([rb.polygon_cover(shape, K, size) for shape in shapes] + [disc(size, x * K, y * K, r * K) for x, y, r in LEGEND_DOTS])


def relief(plane: np.ndarray) -> np.ndarray:
    """The plank's furrows (below 1) and ridges (above 1): its light against its own surround."""
    light = plane @ LUMA + 1
    return np.clip(light / ndi.gaussian_filter(light, LEGEND_RELIEF * K), 0.25, 2.2)


def painted_legend(plane: np.ndarray, original: np.ndarray) -> tuple[np.ndarray, list]:
    """The route legend as paint that soaked into the wood under it: the wood's own relief shows through the red, the red runs along the grain at its edges, and the wood round it is scorched dark."""
    cover, grain = legend_cover(), relief(plane)
    whole = np.asarray(Image.fromarray(cover.astype(np.float32), "F").resize(UNITS, Image.BOX), float)
    red = (original[..., 0] > 100) & (original[..., 1:].max(-1) < original[..., 0] * 0.3) & (whole > 0.4)
    ramp = original[red][np.argsort(original[red][:, 0])]
    levels = np.linspace(ramp[0, 0], ramp[-1, 0], 8)
    colours = np.stack([np.interp(levels, ramp[:, 0], ndi.gaussian_filter1d(ramp[:, c], len(ramp) / 20)) for c in (1, 2)], 1)
    lines = np.maximum.reduce([rb.polygon_cover(line_shape(line, line[4] + 1), K, cover.shape) for line in LEGEND_LINES])
    more = 1 + (LEGEND_LINE_GRAIN - 1) * ndi.gaussian_filter(lines, 0.3 * K)
    # The stripes of the art's own paint, a unit fine, where it has paint; the plank's relief gives everything finer.
    weight = ndi.gaussian_filter(red.astype(float), (0.35, 0.5))
    rows, columns = ndi.distance_transform_edt(weight < 0.05, return_distances=False, return_indices=True)
    stripes = (ndi.gaussian_filter(original[..., 0] * red, (0.35, 0.5)) / np.maximum(weight, 1e-6))[rows, columns]
    tone = np.asarray(Image.fromarray(stripes.astype(np.float32), "F").resize(ss.ZONE, Image.BICUBIC), float) * grain ** (LEGEND_PAINT[0] * more)
    tone = np.clip(tone, 0.8 * levels[0], levels[-1])
    paint = np.dstack([tone] + [np.interp(tone, levels, colours[:, c]) for c in range(2)])
    (along, across), push, sharp, run = LEGEND_SOAK
    soaked = ndi.gaussian_filter(cover, (across * K, along * K)) - 0.5 + run + push * more * (ndi.gaussian_filter(grain, (0.1 * K, 0.5 * K)) - 1)
    soaked = np.clip(soaked * sharp + 0.5, 0, 1) * (ndi.gaussian_filter(cover, 0.6 * K) > 0.12)
    soaked = np.maximum(soaked, np.clip((ndi.distance_transform_edt(cover > 0.5) / K - LEGEND_CORE) * K, 0, 1))      # no furrow breaks a sign
    x, y, reach = LEGEND_CROSS[:3]
    near = np.zeros(cover.shape)
    for cx, cy, r, share in ((x, y, reach + 3, 1), *((a, b, c + 2.5, 0.5) for a, b, c in LEGEND_DOTS)):
        near = np.maximum(near, share * disc(cover.shape, cx * K, cy * K, r * K))
    wood = put(plane, np.zeros((*cover.shape, 4)), SHADOWS["legend"], caster=cover, tint=LEGEND_TINT)
    wood = put(wood, np.zeros((*cover.shape, 4)), LEGEND_CHAR[:1], caster=cover * near, tint=LEGEND_CHAR[1])
    scorched = np.clip(1 - (wood @ LUMA + 1) / (plane @ LUMA + 1), 0, 1)
    wood = wood * (np.minimum(grain, 1) ** (2 * LEGEND_PAINT[1] * scorched))[..., None]
    out = wood * (1 - soaked[..., None]) + paint * soaked[..., None]
    return out, [[round(float(v), 1) for v in ramp[len(ramp) // 10]], [round(float(v), 1) for v in ramp[-len(ramp) // 10]]]


def edge_colour(part: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """The colour of a part's soft rim taken from its nearest whole pixel, so no wood of the pack stays in it."""
    rows, columns = ndi.distance_transform_edt(cover < 0.98, return_distances=False, return_indices=True)
    return part[rows, columns]


def letters(original: np.ndarray) -> np.ndarray:
    """The original's pixels that its painted letters N E S W colour red."""
    yy, xx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    face = np.zeros((UNITS[1], UNITS[0]), bool)
    for x, y, r in BADGES.values():
        face |= np.hypot(xx - x, yy - y) < r * 0.85
    red = (original[..., 0] > 60) & (original[..., 1:].max(-1) < original[..., 0] * 0.42)
    return ndi.binary_dilation(red & face) & face


def upscale_input(original: np.ndarray) -> np.ndarray:
    """Art 138's right part without its letters: each letter pixel takes the brass round it. This is what the pinned picture was made from."""
    out, stain = original.copy(), letters(original)
    free = (~stain).astype(float)
    weight = np.maximum(ndi.gaussian_filter(free, 1.6), 1e-6)
    for c in range(3):
        out[..., c][stain] = (ndi.gaussian_filter(original[..., c] * free, 1.6) / weight)[stain]
    x0, y0, x1, y1 = SIGNS
    return np.rint(out[y0:y1, x0:x1])


def signs(big: np.ndarray, small: np.ndarray) -> np.ndarray:
    """The enlarged crop corrected to the original's pixels, on a frame of the pack's size."""
    size = (small.shape[1], small.shape[0])
    def to(image: np.ndarray, new: tuple[int, int], how) -> np.ndarray:
        return np.dstack([np.asarray(Image.fromarray(image[..., c].astype(np.float32), "F").resize(new, how), float) for c in range(3)])
    out = big
    for _ in range(SIGNS_ROUNDS):
        miss = to(small - to(out, size, Image.BOX), (big.shape[1], big.shape[0]), Image.BICUBIC)
        out = np.clip(out + np.dstack([ndi.gaussian_filter(miss[..., c], 1.6) for c in range(3)]), 0, 255)
    frame = np.zeros((UNITS[1] * PACK_K, UNITS[0] * PACK_K, 3))
    x0, y0, x1, y1 = (v * PACK_K for v in SIGNS)
    frame[y0:y1, x0:x1] = out
    return frame


def smooth_face(part: np.ndarray, x: float, y: float, r: float, original: np.ndarray, x0: float, y0: float) -> np.ndarray:
    """A badge's face without its letter: the light and the colour of the art's own metal pixels there (none of the letter's or its dark wall's), with a fine grain. `x`, `y`, `r` in the part's pixels, `x0`, `y0` the part's corner in units."""
    yy, xx = np.mgrid[0:part.shape[0], 0:part.shape[1]] + 0.5
    mix = np.clip((r - np.hypot(xx - x, yy - y)) / (r * 0.15), 0, 1)[..., None]
    a, b = int(round(x0)), int(round(y0))
    small = original[b:b + part.shape[0] // PACK_K, a:a + part.shape[1] // PACK_K]
    metal = (~letters(original))[b:b + small.shape[0], a:a + small.shape[1]].astype(float)
    weight = np.maximum(ndi.gaussian_filter(metal, FACE_SOFT), 1e-6)
    soft = np.dstack([np.asarray(Image.fromarray((ndi.gaussian_filter(small[..., c] * metal, FACE_SOFT) / weight).astype(np.float32), "F").resize((part.shape[1], part.shape[0]), Image.BICUBIC), float) for c in range(3)])
    noise = ndi.gaussian_filter(np.random.default_rng(2932).normal(size=part.shape[:2]), (0.7, 1.6))
    return part * (1 - mix) + soft * (1 + GRAIN * noise / noise.std())[..., None] * mix


def stroke_cover(lines, x0: float, y0: float, scale: float, shape: tuple[int, int], width: float, move: tuple[float, float] = (0.0, 0.0)) -> np.ndarray:
    """The coverage of a letter's strokes, with straight ends and sharp joins; a line of many points is a smooth curve."""
    pieces = []
    for line in lines:
        points = np.array(line)
        if len(points) > 5:
            points = make_interp_spline(np.arange(len(points)), points, k=3)(np.linspace(0, len(points) - 1, 80))
        step = np.gradient(points, axis=0) if len(points) > 5 else None
        if step is not None:
            normal = np.stack([-step[:, 1], step[:, 0]], 1) / np.hypot(*step.T)[:, None] * width / 2
            pieces.append(np.concatenate([points + normal, (points - normal)[::-1]]))
            continue
        for a, b in zip(points[:-1], points[1:]):
            along = (b - a) / np.hypot(*(b - a)); across = np.array([-along[1], along[0]]) * width / 2
            if abs(along[0]) > 1e-9 and abs(along[1]) > 1e-9:                                  # a slanting stroke ends level, as the art's do
                across = np.array([width / 2 / abs(along[1]), 0.0])
            pieces.append(np.array([a + across, b + across, b - across, a - across]))
    return np.maximum.reduce([polygon_cover([((x + move[0] - x0) * scale, (y + move[1] - y0) * scale) for x, y in piece], 1, shape) for piece in pieces])


def sunk_letters(plane: np.ndarray) -> np.ndarray:
    """N E S W cut into the badges: the light comes from the upper left, so the cut's left and upper walls are dark, its right and lower edges lit, and the red paint lies on its floor."""
    out, fine = plane.copy(), 4
    for name, lines in LETTERS.items():
        x, y, _ = BADGES[name]
        x0, y0 = int((x - 8) * K), int((y - 8) * K)
        size = int(16 * K)
        shape, scale, corner = (size * fine, size * fine), K * fine, (x0 / K, y0 / K)

        def cover(dx=0.0, dy=0.0, width=LETTER_STROKE):
            return stroke_cover(lines, *corner, scale, shape, width, (dx, dy))

        def opened(dx, dy):                                                                    # the stroke widened by a box of that reach, so the cut keeps the letter's square ends
            return np.maximum.reduce([cover(dx * s, dy * t) for s in np.linspace(0, 1, 7) for t in (0, 0.5, 1)])
        paint = cover()
        (reach_x, reach_y), wall_light = LETTER_WALL
        (lip_x, lip_y), lip_light = LETTER_LIP
        soft = LETTER_EDGE * scale
        cut = ndi.gaussian_filter(opened(-reach_x, -reach_y), soft)
        lip = np.clip(ndi.gaussian_filter(opened(lip_x, lip_y), soft) - cut, 0, 1)
        face = np.repeat(np.repeat(out[y0:y0 + size, x0:x0 + size], fine, 0), fine, 1)
        face = face * (1 + (lip_light - 1) * lip[..., None])
        face = face * (1 - cut[..., None] * (1 - np.array(wall_light)))
        reach, low, high = LETTER_DEPTH
        lit = np.mean([cover(reach * t, reach * t * 0.6) for t in np.linspace(0.1, 1, 10)], 0)   # 0 close under the left and upper walls, 1 clear of their shadow
        red = np.array(LETTER_RED, float) * (low + (high - low) * lit)[..., None]
        edge = ndi.gaussian_filter(paint, soft)[..., None]
        face = np.clip(face * (1 - edge) + red * edge, 0, 255)
        out[y0:y0 + size, x0:x0 + size] = face.reshape(size, fine, size, fine, 3).mean((1, 3))
    return out


def bracket_cover(shape: tuple[int, int], x0: int, y0: int) -> np.ndarray:
    """The bracket by its geometry: two capsules, the plate between them, the ring; the ring's opening is clear. Its pins are `pin_layer`'s."""
    def box(x_0, y_0, x_1, y_1, corner):
        return rb.box_cover((x_0 - x0 / PACK_K, y_0 - y0 / PACK_K, x_1 - x0 / PACK_K, y_1 - y0 / PACK_K), corner, PACK_K, shape)

    def round_(x, y, r):
        return disc(shape, x * PACK_K - x0, y * PACK_K - y0, r * PACK_K)
    cover = np.maximum.reduce([box(*BRACKET_CAPS[0], 15.5), box(*BRACKET_CAPS[1], 15.5), box(*BRACKET_PLATE, 0), round_(*BRACKET_RING)])
    return cover * (1 - round_(*BRACKET_HOLE))


def own(box) -> Place:
    """A part that already lies at its place."""
    return Place(box, box[:2], box[:2], (1.0, 1.0))


def lay(colour: np.ndarray, cover: np.ndarray, x0: int, y0: int, place: Place) -> np.ndarray:
    """The part on the master, RGBA with the colour premultiplied: each master pixel averages 3 x 3 samples of the pack's."""
    size, step = 3, 1 / 3
    height, width = ss.ZONE[1], ss.ZONE[0]
    lo = [max(0, int((place.at[i] + (place.box[i] - place.centre[i]) * place.scale[i]) * K) - 2) for i in (0, 1)]
    hi = [min((width, height)[i], int((place.at[i] + (place.box[i + 2] - place.centre[i]) * place.scale[i]) * K) + 3) for i in (0, 1)]
    axes = [((np.arange((hi[i] - lo[i]) * size) + 0.5) * step + lo[i]) / K for i in (0, 1)]
    xs = ((axes[0] - place.at[0]) / place.scale[0] + place.centre[0]) * PACK_K - x0 - 0.5
    ys = ((axes[1] - place.at[1]) / place.scale[1] + place.centre[1]) * PACK_K - y0 - 0.5
    grid = np.meshgrid(ys, xs, indexing="ij")
    planes = [colour[..., c] * cover for c in range(3)] + [cover]
    out = np.zeros((height, width, 4))
    fine = np.dstack([ndi.map_coordinates(plane, grid, order=1, mode="constant") for plane in planes])
    out[lo[1]:hi[1], lo[0]:hi[0]] = fine.reshape(hi[1] - lo[1], size, hi[0] - lo[0], size, 4).mean((1, 3))
    return out


def put(plane: np.ndarray, part: np.ndarray, layers=(), clip: np.ndarray | None = None, caster: np.ndarray | None = None, tint=(1.0, 1.0, 1.0)) -> np.ndarray:
    """The part over the plane with its shadow on the plane alone; `clip` bounds where the shadow may fall, `caster` is the shape that casts it when that is more than the part; `tint` how much of the shadow each channel takes."""
    shape = part[..., 3] if caster is None else caster
    for dx, dy, soft, strength in layers:
        moved = ndi.shift(shape, (dy * K, dx * K), order=1)
        cast = np.clip(ndi.gaussian_filter(moved, soft * K, truncate=3) * strength, 0, 1)
        plane = plane * (1 - np.minimum((cast if clip is None else cast * clip)[..., None] * np.asarray(tint), 1))
    return plane * (1 - part[..., 3:]) + part[..., :3]


def followed(part: np.ndarray, original: np.ndarray, where: np.ndarray, soft: float) -> np.ndarray:
    """A laid part (premultiplied) whose light and colour follow the original's from place to place, softened over `soft` units; its own finer detail stays."""
    small = np.dstack([np.asarray(Image.fromarray(part[..., c].astype(np.float32), "F").resize(UNITS, Image.BOX), float) for c in range(4)])
    where = where & (small[..., 3] > 0.98)
    near = [ndi.gaussian_filter(np.where(where, plane, 0), soft) for c in range(3) for plane in (original[..., c], small[..., c])]
    share = ndi.gaussian_filter(where.astype(float), soft)
    known = share > 0.02
    rows, columns = ndi.distance_transform_edt(~known, return_distances=False, return_indices=True)
    out = part.copy()
    for c in range(3):
        gain = np.clip(near[2 * c] / np.maximum(near[2 * c + 1], 1e-3), 0.3, 4.0)[rows, columns]
        big = np.asarray(Image.fromarray(gain.astype(np.float32), "F").resize((ss.ZONE[0], ss.ZONE[1]), Image.BICUBIC), float)
        out[..., c] = np.clip(part[..., c] * big, 0, 255 * part[..., 3])
    return out


def line_layer(original: np.ndarray, inner: tuple[int, int, int, int], skip: tuple[int, int] | None = None) -> np.ndarray:
    """The gilt line round a well: its colour the original's along it (softened), its light a small bevel across it. Premultiplied RGBA; `skip` bridges the original's columns a bracket hides."""
    x0, y0, x1, y1 = inner
    out = np.zeros((ss.ZONE[1], ss.ZONE[0], 4))
    yy, xx = (np.arange(ss.ZONE[1]) + 0.5) / K, (np.arange(ss.ZONE[0]) + 0.5) / K
    gx, gy = np.meshgrid(xx, yy)
    beyond = np.maximum(np.maximum(x0 - gx, gx - x1), np.maximum(y0 - gy, gy - y1))     # 0 at the well's edge, LINE at the outer one
    # exact area coverage of the straight edges
    def span(centre: np.ndarray, low: float, high: float) -> np.ndarray:
        return np.clip(np.minimum(centre + 0.5 / K, high) - np.maximum(centre - 0.5 / K, low), 0, 1 / K) * K
    outer = np.outer(span(yy, y0 - LINE, y1 + LINE), span(xx, x0 - LINE, x1 + LINE))
    cover = outer - np.outer(span(yy, y0, y1), span(xx, x0, x1))
    sides = {}
    for name, strip in (("top", original[y0 - LINE:y0, x0 - LINE:x1 + LINE].mean(0)), ("bottom", original[y1:y1 + LINE, x0 - LINE:x1 + LINE].mean(0)),
                        ("left", original[y0 - LINE:y1 + LINE, x0 - LINE:x0].mean(1)), ("right", original[y0 - LINE:y1 + LINE, x1:x1 + LINE].mean(1))):
        strip = strip.copy()
        if name == "bottom" and skip:
            a, b = skip[0] - x0 + LINE, skip[1] - x0 + LINE
            for c in range(3):
                strip[a:b, c] = np.interp(np.arange(a, b), [a - 1, b], [strip[a - 1, c], strip[b, c]])
        sides[name] = ndi.gaussian_filter1d(strip, LINE_SOFT, axis=0, mode="nearest")
    across = np.interp(np.clip(LINE - beyond, 0, LINE), np.linspace(0, LINE, len(BEVEL)), BEVEL)
    reach = {"top": y0 - gy, "bottom": gy - y1, "left": x0 - gx, "right": gx - x1}
    names = list(reach)
    nearest = np.argmax(np.stack([reach[n] for n in names]), 0)
    where = cover > 0
    for i, name in enumerate(names):
        mask = where & (nearest == i)
        along = (gx - x0 + LINE if name in ("top", "bottom") else gy - y0 + LINE)[mask] - 0.5
        for c in range(3):
            out[..., c][mask] = np.interp(along, np.arange(len(sides[name])), sides[name][:, c])
    out[..., :3] = np.clip(out[..., :3] * across[..., None], 0, 255) * cover[..., None]
    out[..., 3] = cover
    return out


def well(plane: np.ndarray, box: tuple[int, int, int, int]) -> np.ndarray:
    """The box black, its fractional edge pixels too: a line lies round it."""
    x0, y0, x1, y1 = box
    out = plane.copy()
    out[int(y0 * K):int(np.ceil(y1 * K)), int(x0 * K):int(np.ceil(x1 * K))] = 0
    return out


def dome_centre(plate: np.ndarray) -> tuple[float, float]:
    """The live dome's centre in window units, from its coverage."""
    rows, columns = np.nonzero(plate[..., 3] > 127)
    return DOME_AT[0] + (columns.min() + columns.max() + 1) / 2 / K, DOME_AT[1] + (rows.min() + rows.max() + 1) / 2 / K


def rim_colours(original: np.ndarray, x: float, y: float, r: float, above: bool) -> tuple[np.ndarray, np.ndarray]:
    """The original's colour by angle on the bright edge round the bracket's opening: angles in degrees and their colours, from the rows below the view or (`above`) from all."""
    yy, xx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    away, angle = np.hypot(xx - x, yy - y) - r, np.degrees(np.arctan2(yy - y, xx - x))
    seen = (away > -0.3) & (away < BRACKET_RIM) & (above | (yy > VIEW[3] + 1)) & (original.max(-1) > 40)
    steps = np.arange(-180, 181, 5) if above else np.arange(10, 171, 5)
    apart = angle[seen][None] - steps[:, None]
    share = np.exp(-0.5 * (((apart + 180) % 360 - 180 if above else apart) / 7) ** 2)
    return steps, share @ original[seen] / np.maximum(share.sum(1, keepdims=True), 1e-9)


def rim_layer(original: np.ndarray, x: float, y: float, r: float, above: bool = False) -> np.ndarray:
    """The bright edge round the bracket's opening below the view, premultiplied RGBA. `above`: the part in the view, for the live cover (art 217), which goes over into the lower one's colours at row 376."""
    yy, xx = (np.mgrid[0:ss.ZONE[1], 0:ss.ZONE[0]] + 0.5) / K
    cover = disc(ss.ZONE[::-1], x * K, y * K, (r + BRACKET_RIM) * K) * (1 - disc(ss.ZONE[::-1], x * K, y * K, r * K)) * (yy < VIEW[3] + 1 if above else yy > VIEW[3])
    turn = np.degrees(np.arctan2(yy - y, xx - x))

    def painted(half: bool, angle: np.ndarray) -> np.ndarray:
        steps, colours = rim_colours(original, x, y, r, half)
        return np.dstack([np.interp(angle, steps, colours[:, c]) for c in range(3)])
    colour = painted(False, np.where(turn < -90, 180, turn))
    if above:
        near = np.clip(1 - (VIEW[3] - yy) / RIM_JOIN, 0, 1)[..., None]
        colour = painted(True, turn) * (1 - near) + colour * near
    return np.dstack([colour * cover[..., None], cover])


def edge_paint(original: np.ndarray, known: np.ndarray, depth_small: np.ndarray, depth: np.ndarray, where: np.ndarray, across: float, along: float) -> np.ndarray:
    """The original's own colours along a part's edge: each master pixel in `where` averages the known pixels at its own depth inside the outline (`across`, units), softened only along the edge (`along`, units)."""
    out = np.zeros((*depth.shape, 3))
    sy, sx = np.nonzero(known)
    ty, tx = np.nonzero(where)
    for a in range(0, len(ty), 4000):
        y, x = ty[a:a + 4000], tx[a:a + 4000]
        far = ((x + 0.5)[:, None] / K - sx - 0.5) ** 2 + ((y + 0.5)[:, None] / K - sy - 0.5) ** 2
        off = (depth[y, x][:, None] - depth_small[sy, sx][None]) ** 2
        share = np.exp(-0.5 * (far / along ** 2 + off / across ** 2)) + 1e-12 * np.exp(-0.5 * far / 9)
        out[y, x] = share @ original[sy, sx] / share.sum(1, keepdims=True)
    return out


def healed(frame: np.ndarray) -> np.ndarray:
    """The pack's bracket (`crop` of BRACKET) with the scratched stretch of the right capsule in the fine grain of the left one's same place; its light from place to place stays."""
    x0, y0, x1, y1, soft = SCRATCHED
    left, top = BRACKET[0], BRACKET[1]
    yy, xx = (np.mgrid[0:frame.shape[0], 0:frame.shape[1]] + 0.5) / PACK_K
    away = np.hypot(np.maximum(np.maximum(x0 - left - xx, xx - x1 + left), 0), np.maximum(np.maximum(y0 - top - yy, yy - y1 + top), 0))
    mix = np.clip(1 - away / (2 * soft), 0, 1)
    mix = (mix * mix * (3 - 2 * mix))[..., None]
    low = np.dstack([ndi.gaussian_filter(frame[..., c], (1.2 * PACK_K, 2 * PACK_K)) for c in range(3)])
    level = np.dstack([ndi.gaussian_filter(frame[..., c], (3 * PACK_K, 2 * PACK_K)) for c in range(3)])
    grain = np.roll(frame / np.maximum(low, 1), CAP_STEP, axis=1)
    return frame * (1 - mix) + np.clip(level * grain, 0, 255) * mix


def run_out(part: np.ndarray, known: np.ndarray) -> np.ndarray:
    """The clean brass run out over the ragged pixels round it, softened there so it leaves no streaks."""
    out, share = edge_colour(part, known), (known >= 0.98).astype(float)
    soft = np.dstack([ndi.gaussian_filter(out[..., c], RUN_SOFT * PACK_K) for c in range(3)])
    mix = ndi.gaussian_filter(share, 1.0)[..., None] * share[..., None]
    return out * mix + soft * (1 - mix)


def ring_whole(shape: tuple[int, int], x0: int, y0: int) -> np.ndarray:
    """Where the pack's ring is clean brass: clear of the ragged inner edge its frame has round the opening."""
    x, y, r = BRACKET_HOLE
    yy, xx = (np.mgrid[0:shape[0], 0:shape[1]] + 0.5) / PACK_K
    xx, yy = xx + x0 / PACK_K - x, yy + y0 / PACK_K - y
    away = np.hypot(xx, yy)
    left = np.clip(0.5 - xx / np.maximum(away, 1e-6) * 1.2, 0, 1)
    return away > r + RAGGED_RING[0] + (RAGGED_RING[1] - RAGGED_RING[0]) * left * left * (3 - 2 * left)


def floor_from(row: float) -> np.ndarray:
    """1 from this row (units) down, 0 above."""
    out = np.zeros((ss.ZONE[1], ss.ZONE[0]))
    out[int(row * K):] = 1
    return out


def pin_layer(original: np.ndarray) -> np.ndarray:
    """The bracket's two pins, premultiplied RGBA: the art's own light on a clean outline. The pack's are half lost in the gilt line."""
    out = np.zeros((ss.ZONE[1], ss.ZONE[0], 4))
    yy, xx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    for x0, y0, x1, y1, corner in BRACKET_PINS:
        cover = rb.box_cover((x0, y0, x1, y1), corner, K, out.shape[:2])
        known = (xx > x0) & (xx < x1) & (yy > y0) & (yy < y1)
        flat = np.zeros(out.shape[:2])
        out += np.dstack([edge_paint(original, known, np.zeros(known.shape), flat, cover > 0, 1.0, PIN_SOFT) * cover[..., None], cover])
    return out


def compose(plane: np.ndarray, frame: np.ndarray, drawn: np.ndarray, original: np.ndarray, plate: np.ndarray) -> tuple[np.ndarray, dict]:
    """The frame on the wood. `frame` the pack's 3200 x 1600 RGBA, `drawn` the rose and the ring at the same size (`signs`), `original` art 138's 800 x 400 RGB, `plate` the Travel dome's RGBA master."""
    colour, alpha = frame[..., :3], frame[..., 3] / 255
    record: dict = {}
    for box in READOUTS:
        plane = put(well(plane, box), line_layer(original, box))

    part, x0, y0 = crop(drawn, ROSE)
    rounds = {n: (x * PACK_K - x0, y * PACK_K - y0, r * PACK_K) for n, (x, y, r) in BADGES.items()}
    cover = brass_cover(part, 62, 96, np.maximum.reduce([disc(part.shape[:2], *place) for place in (*rounds.values(), (HUB[0] * PACK_K - x0, HUB[1] * PACK_K - y0, HUB[2] * PACK_K))]
                                                       + [rb.polygon_cover([(x - x0 / PACK_K, y - y0 / PACK_K) for x, y in arm], PACK_K, part.shape[:2]) for arm in ARMS]))
    for x, y, r in rounds.values():
        part = smooth_face(part, x, y, r * BADGE_FACE, original, x0 / PACK_K, y0 / PACK_K)
    plane = put(plane, lay(edge_colour(part, cover), cover, x0, y0, own(ROSE)), SHADOWS["rose"])
    plane = sunk_letters(plane)
    record["badges"] = {n: [x, y] for n, (x, y, _) in BADGES.items()}

    plane, record["legend_red"] = painted_legend(plane, original)

    centre = dome_centre(plate)
    ring_box = tuple(round(RING_AT[i % 2] + side * 38) for i, side in enumerate((-1, -1, 1, 1)))
    part, x0, y0 = crop(drawn, ring_box)
    cover = disc(part.shape[:2], RING_AT[0] * PACK_K - x0, RING_AT[1] * PACK_K - y0, RING_RADIUS * PACK_K)
    plane = put(plane, lay(edge_colour(part, cover), cover, x0, y0, own(ring_box)), SHADOWS["ring"])
    plane = plane * (1 - disc(plane.shape[:2], RING_AT[0] * K, RING_AT[1] * K, RING_HOLE * K))[..., None]
    dome = np.zeros((*plane.shape[:2], 4))
    dx, dy = round(DOME_AT[0] * K), round(DOME_AT[1] * K)
    share = plate[..., 3:] / 255
    dome[dy:dy + plate.shape[0], dx:dx + plate.shape[1]] = np.dstack([plate[..., :3] * share, share])
    plane = plane * (1 - dome[..., 3:]) + dome[..., :3]
    record["travel_centre"] = [round(v, 2) for v in centre]

    line = line_layer(original, VIEW, (292, 506))
    line[round(VIEW[3] * K):, round((BRACKET_HOLE[0] - BRACKET_HOLE[2] - 2) * K):round((BRACKET_HOLE[0] + BRACKET_HOLE[2] + 2) * K)] = 0     # none is seen through the bracket's ring,
    for pin in BRACKET_PINS:
        line[round(VIEW[3] * K):, round(pin[0] * K):round(pin[2] * K)] = 0          # nor under its pins
    plane = put(well(plane, VIEW), line)
    plane = well(plane, VIEW)
    part, x0, y0 = crop(colour, BRACKET)
    part = healed(part)
    clear, _, _ = crop(alpha, BRACKET)
    cover = bracket_cover(part.shape[:2], x0, y0)
    painted = run_out(part, np.minimum(cover, clear) * ring_whole(part.shape[:2], x0, y0))
    below = cover.copy()
    below[:round((VIEW[3] - 0.5 - BRACKET_MOVE[1]) * PACK_K) - y0] = 0             # its upper half is the live cover's (art 217), but casts its shadow here
    here = Place(BRACKET, BRACKET[:2], (BRACKET[0] + BRACKET_MOVE[0], BRACKET[1] + BRACKET_MOVE[1]), (1.0, 1.0))
    floor, pins = floor_from(VIEW[3] + LINE), pin_layer(original)
    plane = put(plane, followed(lay(painted, below, x0, y0, here), original, np.ones((UNITS[1], UNITS[0]), bool), BRACKET_SOFT), SHADOWS["bracket"], floor, np.maximum(lay(painted, cover, x0, y0, here)[..., 3], pins[..., 3]))
    plane = put(plane, pins * (floor_from(VIEW[3])[..., None]))
    plane = put(plane, rim_layer(original, BRACKET_HOLE[0] + BRACKET_MOVE[0], BRACKET_HOLE[1] + BRACKET_MOVE[1], BRACKET_HOLE[2]))
    return np.clip(np.rint(plane), 0, 255), record


def rgba(path: Path, size: tuple[int, int]) -> np.ndarray:
    if not path.is_file():
        raise MapError(f"{path} not found")
    image = Image.open(path).convert("RGBA")
    if image.size != size:
        raise MapError(f"{path}: {image.size}, not {size}")
    return np.asarray(image, float)


def build(local_root: Path, pack_dir: Path, out: Path) -> dict:
    frames = local_root / "census" / "frames"
    bare = pk.bare_plank(local_root)
    wood = pk.load(local_root, bare)
    strips = ss.kit_screen(local_root)
    numbers = {"likeness": {"original": pk.likeness(bare, bare), "plank": pk.likeness(wood, bare)}}
    plane = pk.shaded(wood)
    original = rgba(frames / ART / "f0.png", UNITS)[..., :3]
    frame = rgba(pack_dir / PACK_FRAME, (UNITS[0] * PACK_K, UNITS[1] * PACK_K))
    plate = rgba(local_root / "masters" / f"{DOME}.png", (204, 204))
    enlarged = local_root / SIGNS_PICTURE[0]
    if not enlarged.is_file():
        raise MapError(f"{enlarged} not found")
    if ss.sha256(enlarged) != SIGNS_PICTURE[1]:
        raise MapError(f"{enlarged} is not the picture this rule was measured on (sha256 {SIGNS_PICTURE[1][:12]}...)")
    size = tuple((SIGNS[i + 2] - SIGNS[i]) * PACK_K for i in (0, 1))
    drawn = signs(rgba(enlarged, size)[..., :3], upscale_input(original))
    image, record = compose(plane, frame, drawn, original, plate)
    seams = ss.seams_in(strips, image)
    out.mkdir(parents=True, exist_ok=True)
    fb.save_rgba(image, out / f"{IDENT}.png")
    record = {"schema": "steamwoven-map-backdrop/1", **numbers, "seams": seams, **record,
              "outputs": {IDENT: hashlib.sha256((out / f"{IDENT}.png").read_bytes()).hexdigest()}}
    (out / "map.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.maps import test_map_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_map_backdrop))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    for name in ("--out", "--local-root", "--pack"):
        b.add_argument(name, type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-2932" / "candidate"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    pack = args.pack or Path.home() / "Library" / "Application Support" / "Arcanum Steamwoven Game" / "hd-packs" / "interface-redraw-4x"
    try:
        record = build(root, pack, out)
    except (MapError, rb.ReadingError, pk.PlankError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"map_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("likeness", "seams", "badges", "travel_centre", "legend_red")}, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
