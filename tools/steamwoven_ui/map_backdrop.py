"""ARC-UI-2932 (batch BD-E, with ARC-UI-3112): the world map window's frame `backdrop.mapmain` (art 138), no new generated picture in it.

    python3 -B tools/steamwoven_ui/map_backdrop.py build [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/map_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, `backdrop.mapmain.png` (2880 x 1440 px, 3.6 px a unit) and `map.json`:

- the original's one plank (`plank.py`, ARC-UI-5833, owner 2026-12-25: one wood under all these windows), under the upper strip's shade;
- the map view's hole (150, 11, 501 x 365 units) as a black well, and round it and round the two readout wells the original's gilt lines, 2 units wide, drawn by rule in the original's own colours along them;
- the compass rose, the route legend, the Travel button's ring and the bracket at the lower edge, cut from the HD pack's frame (pack first, #3206), laid on the original's places; the brass of the rose and the ring takes the original's
  spread of light, and every shadow is fitted to the original's;
- the rose's four badges bare: the pack's letters are filled in from the brass round them, the window writes N E S W by font;
- the Travel button's dome, painted in as in the original (owner 2026-12-24, #5491): the live button's own plate at its own place.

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

sys.path.insert(0, str(Path(__file__).resolve().parent))
import family_backdrop as fb  # noqa: E402
import plank as pk  # noqa: E402
import reading_backdrop as rb  # noqa: E402
import schematic_surface as ss  # noqa: E402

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


# Fitted on circles: the rose's four badges and hub lie within 0.13 unit of the original's after it, the pack's own frame is 1.9 units off.
ROSE = Place((666, 8, 794, 153), (729.4, 73.21), (727.5, 74.08), (0.995, 0.9914))
BADGES = {"N": (729.5, 35.53, 10.33), "W": (695.32, 73.19, 8.2), "E": (763.09, 73.29, 8.29), "S": (729.5, 107.84, 8.3)}   # pack: centre and radius, units
HUB = (729.36, 73.21, 20.2)                      # pack: the toothed disc behind the hub, dull enough in its shaded part to pass for wood
ARMS = (((726.6, 44.5), (732.4, 44.5), (733.0, 49.0), (726.0, 49.0)), ((729.95, 12.0), (731.9, 26.5), (728.2, 26.5)), ((727.4, 115.5), (732.9, 115.5), (730.2, 148.6)), ((669.5, 73.75), (688.0, 71.3), (688.0, 75.9)), ((789.8, 73.75), (771.5, 71.3), (771.5, 75.9)),
        ((702.5, 70.2), (719.0, 68.8), (719.0, 79.0), (702.5, 75.6)), ((740.5, 68.8), (755.8, 70.2), (755.8, 75.6), (740.5, 79.0)))   # pack: the upright arm's end, the four needles and the two level arms, whose shaded lower halves pass for wood
BADGE_FACE = 0.80                                # the share of a badge's radius that is face: all of the letter, none of the rim
LEGEND = Place((672, 266, 788, 312), (678.0, 271.75), (676.0, 272.0), (0.9952, 1.014))
RING = (728.08, 340.76, 35.98)                   # pack: the Travel button's ring
RING_SCALE = 0.975                               # to the original's outer radius, 35.1
RING_AT = (726.1, 340.99)                        # the original's ring, a little lower than the dome in it: the gap is wider below
RING_HOLE = 28.6                                 # units: black inside the ring's metal
DOME = "plate.maptravelbut"
DOME_AT = (698, 312)                             # AreaWorldMapArtLayout.Button(Travel)
BRACKET = (290, 338, 508, 398)                   # the lower edge's bracket (the live cover 217 is its upper half)
BRACKET_MOVE = (-1.06, 0.45)                     # units: from the pack's place to the original's, fitted on both capsules
ROSE_HOLES = ((729.3, 84.9, 3.3), (729.6, 94.6, 2.4))   # pack: two small holes in the lower arm that the original has not
BRACKET_CAPS = ((298.9, 360.1, 365.2, 391.1), (430.5, 360.1, 496.2, 391.1))   # the two capsules, units
BRACKET_PLATE = (330.0, 366.0, 465.0, 391.0)
BRACKET_RING = (397.1, 369.0, 25.7)
BRACKET_HOLE = (398.56, 369.2, 20.25)            # clear: the wood passes behind it, seen in the continent view, which has no compass button
BRACKET_RIM = 1.0                                # units: the bright edge round the opening, in the original's colours along it
BRACKET_ENDS = ((293.0, 373.0, 300.0, 380.5), (494.5, 373.0, 502.0, 380.5))
GRAIN = 0.03                                     # a bare badge's grain, the share of its light
# Each shadow as layers (dx, dy, softness in units, strength), fitted to art 138 over the bare plank; the original's gilt lines cast none.
SHADOWS = {"rose": ((3.3, 3.9, 1.6, 0.64),), "legend": ((0.0, -0.6, 4.9, 2.05),), "ring": ((5.8, 6.1, 1.7, 0.67),), "bracket": ((6.2, 4.2, 1.1, 0.42), (1.2, 2.4, 0.3, 0.95))}
LEGEND_TINT = (0.75, 1.08, 1.5)                  # the legend's halo is a warm brown
RING_SOFT, BRACKET_SOFT = 1.6, 1.2               # units: how closely their light follows the original's from place to place
TONE_STEPS = (5, 15, 30, 50, 70, 85, 95)         # percentiles of its light that part a metal into the bands it takes the original's colour by
POINT = (734.0, 23.0, 742.0, 34.0)               # pack: the N badge's upper right point; the left one, lost in the pack's wood, is its mirror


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


def red_cover(part: np.ndarray) -> np.ndarray:
    """The legend: its red over the wood's grey-brown."""
    red = part[..., 0] - np.maximum(part[..., 1], part[..., 2])
    return np.clip((red - 26) / 44, 0, 1)


def edge_colour(part: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """The colour of a part's soft rim taken from its nearest whole pixel, so no wood of the pack stays in it."""
    rows, columns = ndi.distance_transform_edt(cover < 0.98, return_distances=False, return_indices=True)
    return part[rows, columns]


def bare_badge(part: np.ndarray, x: float, y: float, r: float) -> np.ndarray:
    """A badge's face without its letter: the light of the brass just inside the rim carried smoothly over it, with a fine grain of the same strength."""
    yy, xx = np.mgrid[0:part.shape[0], 0:part.shape[1]] + 0.5
    away = np.hypot(xx - x, yy - y)
    known = (away <= r) & (away > r * 0.88) & (part[..., 0] - part[..., 1] < 60)
    reach = r * 0.45
    weight = np.maximum(ndi.gaussian_filter(known.astype(float), reach, truncate=5), 1e-9)
    smooth = np.dstack([ndi.gaussian_filter(part[..., c] * known, reach, truncate=5) for c in range(3)]) / weight[..., None]
    noise = ndi.gaussian_filter(np.random.default_rng(2932).normal(size=part.shape[:2]), (0.7, 1.6))
    fill = np.clip(smooth * (1 + GRAIN * noise / noise.std())[..., None], 0, 255)
    mix = np.clip((r - away) / (r * 0.12), 0, 1)[..., None]
    stain = np.clip((part[..., 0] - 1.75 * part[..., 1] - 4) / 12, 0, 1) * (away <= r * 1.25)     # a letter's red on the rim takes the brass's hue at its own light
    hue = smooth / np.maximum(smooth @ LUMA, 1e-6)[..., None]
    part = part * (1 - stain[..., None]) + hue * np.maximum(part @ LUMA, 0.6 * (smooth @ LUMA))[..., None] * stain[..., None]
    return part * (1 - mix) + fill * mix


def with_left_point(part: np.ndarray, x0: int, y0: int) -> np.ndarray:
    """The rose with the N badge's upper left point, the right one's mirror, outside the badge itself."""
    x, y, r = BADGES["N"]
    a, b, c, d = (round(v * PACK_K) for v in POINT)
    left = round(2 * x * PACK_K) - c
    out = part.copy()
    rows, columns = np.mgrid[b:d, left:left + c - a] + 0.5
    free = np.hypot(columns - x * PACK_K, rows - y * PACK_K) > (r + 0.3) * PACK_K
    target = np.s_[b - y0:d - y0, left - x0:left - x0 + c - a]
    out[target] = np.where(free[..., None], part[b - y0:d - y0, a - x0:c - x0][:, ::-1], out[target])
    return out


def bracket_cover(shape: tuple[int, int], x0: int, y0: int, brass: np.ndarray) -> np.ndarray:
    """The bracket by its geometry: two capsules, the plate between them, the ring, the two small ends; the ring's opening is clear."""
    def box(x_0, y_0, x_1, y_1, corner):
        return rb.box_cover((x_0 - x0 / PACK_K, y_0 - y0 / PACK_K, x_1 - x0 / PACK_K, y_1 - y0 / PACK_K), corner, PACK_K, shape)

    def round_(x, y, r):
        return disc(shape, x * PACK_K - x0, y * PACK_K - y0, r * PACK_K)
    ends = np.maximum(box(*BRACKET_ENDS[0], 0), box(*BRACKET_ENDS[1], 0)) * brass
    cover = np.maximum.reduce([box(*BRACKET_CAPS[0], 15.5), box(*BRACKET_CAPS[1], 15.5), box(*BRACKET_PLATE, 0), round_(*BRACKET_RING), ends])
    return cover * (1 - round_(*BRACKET_HOLE))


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


def ramp(pixels: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The mean light and colour of a metal's pixels in the bands of its light between TONE_STEPS, darkest first."""
    light = pixels @ LUMA
    edges = np.percentile(light, (0, *TONE_STEPS, 100))
    bands = [pixels[(light >= low) & (light <= high)].mean(0) for low, high in zip(edges, edges[1:])]
    return np.array([band @ LUMA for band in bands]), np.array(bands)


def toned(part: np.ndarray, original: np.ndarray, where: np.ndarray) -> np.ndarray:
    """A laid part (premultiplied) with the original's light and colour, band by band of its light; `where` marks, at the original's pixels, the metal that both are read on."""
    small = np.dstack([np.asarray(Image.fromarray(part[..., c].astype(np.float32), "F").resize(UNITS, Image.BOX), float) for c in range(4)])
    where = where & (small[..., 3] > 0.98)
    light, have = ramp(small[..., :3][where])
    _, want = ramp(original[where])
    value = part[..., :3] / np.maximum(part[..., 3:], 1e-6)
    gain = np.dstack([np.interp(value @ LUMA, light, want[:, c] / np.maximum(have[:, c], 1)) for c in range(3)])
    return np.dstack([np.clip(value * gain, 0, 255) * part[..., 3:], part[..., 3]])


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
        gain = np.clip(near[2 * c] / np.maximum(near[2 * c + 1], 1e-3), 0.4, 2.5)[rows, columns]
        big = np.asarray(Image.fromarray(gain.astype(np.float32), "F").resize((ss.ZONE[0], ss.ZONE[1]), Image.BICUBIC), float)
        out[..., c] = np.clip(part[..., c] * big, 0, 255 * part[..., 3])
    return out


def toned_faces(part: np.ndarray, original: np.ndarray, places: dict) -> tuple[np.ndarray, dict]:
    """The badges' faces with the original's mean colour of each, read beside its red letter."""
    out, gains = part.copy(), {}
    for name, (x, y, r) in places.items():
        face = (disc((UNITS[1], UNITS[0]), x, y, r * 0.72) > 0.98) & (original[..., 1] > original[..., 0] * 0.5)
        here = disc(part.shape[:2], x * K, y * K, r * 0.72 * K) > 0.98
        if not face.any():
            raise MapError(f"the original's badge {name} shows no brass")
        gain = original[face].mean(0) / np.maximum(out[here][:, :3].mean(0), 1)
        share = ndi.gaussian_filter(disc(part.shape[:2], x * K, y * K, r * BADGE_FACE * K), 0.4 * K)[..., None]
        out[..., :3] = np.minimum(out[..., :3] * (1 + (gain - 1) * share), 255 * out[..., 3:])
        gains[name] = [round(float(v), 3) for v in gain]
    return out, gains


def gain_to(colour: np.ndarray, cover: np.ndarray, original: np.ndarray, mask: np.ndarray) -> tuple[np.ndarray, list[float]]:
    """The part's mean colour made the original's."""
    whole = cover > 0.9
    gain = original[mask].mean(0) / np.maximum(colour[whole].mean(0), 1e-6)
    return np.clip(colour * gain, 0, 255), [round(float(v), 3) for v in gain]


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


def rim_layer(original: np.ndarray, x: float, y: float, r: float) -> np.ndarray:
    """The bright edge round the bracket's opening below the view, premultiplied RGBA: the original's colour by angle."""
    yy, xx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    away, angle = np.hypot(xx - x, yy - y) - r, np.degrees(np.arctan2(yy - y, xx - x))
    seen = (away > -0.3) & (away < BRACKET_RIM) & (yy > VIEW[3] + 1) & (original.max(-1) > 40)
    steps = np.arange(10, 171, 5)
    share = np.exp(-0.5 * ((angle[seen][None] - steps[:, None]) / 7) ** 2)
    colours = share @ original[seen] / np.maximum(share.sum(1, keepdims=True), 1e-9)
    yy, xx = (np.mgrid[0:ss.ZONE[1], 0:ss.ZONE[0]] + 0.5) / K
    cover = disc(ss.ZONE[::-1], x * K, y * K, (r + BRACKET_RIM) * K) * (1 - disc(ss.ZONE[::-1], x * K, y * K, r * K)) * (yy > VIEW[3])
    turn = np.degrees(np.arctan2(yy - y, xx - x))
    return np.dstack([np.interp(turn, steps, colours[:, c]) * cover for c in range(3)] + [cover])


def compose(plane: np.ndarray, frame: np.ndarray, original: np.ndarray, plate: np.ndarray) -> tuple[np.ndarray, dict]:
    """The frame on the wood. `frame` the pack's 3200 x 1600 RGBA, `original` art 138's 800 x 400 RGB, `plate` the Travel dome's RGBA master."""
    colour, alpha = frame[..., :3], frame[..., 3] / 255
    record: dict = {}
    for box in READOUTS:
        plane = put(well(plane, box), line_layer(original, box))

    part, x0, y0 = crop(colour, ROSE.box)
    part = with_left_point(part, x0, y0)
    rounds = {n: (x * PACK_K - x0, y * PACK_K - y0, r * PACK_K) for n, (x, y, r) in BADGES.items()}
    cover = brass_cover(part, 42, 74, np.maximum.reduce([disc(part.shape[:2], *place) for place in (*rounds.values(), (HUB[0] * PACK_K - x0, HUB[1] * PACK_K - y0, HUB[2] * PACK_K))]
                                                       + [rb.polygon_cover([(x - x0 / PACK_K, y - y0 / PACK_K) for x, y in arm], PACK_K, part.shape[:2]) for arm in ARMS]))
    for x, y, r in rounds.values():
        part = bare_badge(part, x, y, r * BADGE_FACE)
    for x, y, r in ROSE_HOLES:
        part = bare_badge(part, x * PACK_K - x0, y * PACK_K - y0, r * PACK_K)
    places = {n: (*(ROSE.at[i] + (b[i] - ROSE.centre[i]) * ROSE.scale[i] for i in (0, 1)), b[2]) for n, b in BADGES.items()}
    faces = np.maximum.reduce([disc((UNITS[1], UNITS[0]), *place) for place in places.values()])
    rose = toned(lay(edge_colour(part, cover), cover, x0, y0, ROSE), original, faces == 0)
    rose, record["face_gain"] = toned_faces(rose, original, places)
    plane = put(plane, rose, SHADOWS["rose"])
    record["badges"] = {n: [round(x, 2), round(y, 2)] for n, (x, y, _) in places.items()}

    part, x0, y0 = crop(colour, LEGEND.box)
    cover = red_cover(part)
    lx0, ly0, lx1, ly1 = (int(v) for v in LEGEND.box)
    ground = original[ly0:ly1, lx0 - 2:lx1 - 2]
    red = (ground[..., 0] > 100) & (ground[..., 1] < ground[..., 0] * 0.3)
    tinted, record["legend_gain"] = gain_to(edge_colour(part, cover), cover, ground, red)
    plane = put(plane, lay(tinted, cover, x0, y0, LEGEND), SHADOWS["legend"], tint=LEGEND_TINT)

    centre = dome_centre(plate)
    ring_box = (RING[0] - 38, RING[1] - 38, RING[0] + 38, RING[1] + 38)
    place = Place(ring_box, RING[:2], RING_AT, (RING_SCALE, RING_SCALE))
    part, x0, y0 = crop(colour, ring_box)
    cover = disc(part.shape[:2], RING[0] * PACK_K - x0, RING[1] * PACK_K - y0, RING[2] * PACK_K - 1)
    band = disc((UNITS[1], UNITS[0]), *RING_AT, 34.8) * (1 - disc((UNITS[1], UNITS[0]), *RING_AT, 29)) > 0.98
    plane = put(plane, followed(lay(part, cover, x0, y0, place), original, band, RING_SOFT), SHADOWS["ring"])
    plane = plane * (1 - disc(plane.shape[:2], RING_AT[0] * K, RING_AT[1] * K, RING_HOLE * K))[..., None]
    dome = np.zeros((*plane.shape[:2], 4))
    dx, dy = round(DOME_AT[0] * K), round(DOME_AT[1] * K)
    share = plate[..., 3:] / 255
    dome[dy:dy + plate.shape[0], dx:dx + plate.shape[1]] = np.dstack([plate[..., :3] * share, share])
    plane = plane * (1 - dome[..., 3:]) + dome[..., :3]
    record["travel_centre"] = [round(v, 2) for v in centre]

    line = line_layer(original, VIEW, (292, 506))
    line[round(VIEW[3] * K):, round((BRACKET_HOLE[0] - BRACKET_HOLE[2] - 2) * K):round((BRACKET_HOLE[0] + BRACKET_HOLE[2] + 2) * K)] = 0     # none is seen through the bracket's ring
    plane = put(well(plane, VIEW), line)
    plane = well(plane, VIEW)
    part, x0, y0 = crop(colour, BRACKET)
    clear, _, _ = crop(alpha, BRACKET)
    cover = bracket_cover(part.shape[:2], x0, y0, brass_cover(part, 60, 90))
    painted = edge_colour(part, np.minimum(cover, clear))
    below = cover.copy()
    below[:round((VIEW[3] - 0.5 - BRACKET_MOVE[1]) * PACK_K) - y0] = 0             # its upper half is the live cover's (art 217), but casts its shadow here
    here = Place(BRACKET, BRACKET[:2], (BRACKET[0] + BRACKET_MOVE[0], BRACKET[1] + BRACKET_MOVE[1]), (1.0, 1.0))
    floor = np.zeros(plane.shape[:2])
    floor[round((VIEW[3] + LINE) * K):] = 1
    plane = put(plane, followed(lay(painted, below, x0, y0, here), original, np.ones((UNITS[1], UNITS[0]), bool), BRACKET_SOFT), SHADOWS["bracket"], floor, lay(painted, cover, x0, y0, here)[..., 3])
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
    plane = fb.ramp_edges(pk.shaded(wood), strips)
    original = rgba(frames / ART / "f0.png", UNITS)[..., :3]
    frame = rgba(pack_dir / PACK_FRAME, (UNITS[0] * PACK_K, UNITS[1] * PACK_K))
    plate = rgba(local_root / "masters" / f"{DOME}.png", (204, 204))
    image, record = compose(plane, frame, original, plate)
    seams = ss.seams_in(strips, image)
    out.mkdir(parents=True, exist_ok=True)
    fb.save_rgba(image, out / f"{IDENT}.png")
    record = {"schema": "steamwoven-map-backdrop/1", **numbers, "seams": seams, "seams_pass": max(seams.values()) <= fb.SEAM_TARGET, **record,
              "outputs": {IDENT: hashlib.sha256((out / f"{IDENT}.png").read_bytes()).hexdigest()}}
    (out / "map.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    import test_map_backdrop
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
    print(json.dumps({k: record[k] for k in ("likeness", "seams", "seams_pass", "badges", "travel_centre", "legend_gain")}, indent=1))
    return 0 if record["seams_pass"] else 1


if __name__ == "__main__":
    sys.exit(main())
