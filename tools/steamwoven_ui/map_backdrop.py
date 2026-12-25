"""ARC-UI-2932 (batch BD-E, with ARC-UI-3112): the world map window's frame `backdrop.mapmain` (art 138), no new generated picture in it.

    python3 -B tools/steamwoven_ui/map_backdrop.py build [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/map_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, `backdrop.mapmain.png` (2880 x 1440 px, 3.6 px a unit) and `map.json`:

- the wood of art 138 itself (owner 2026-12-25: the figure, the rough grain and both colours of the original, not another window's wood): the same plank lies, pixel for pixel, under arts 264 and 489, so it is put together
  clean of every part from those two; its figure and its burgundy and olive are the original's, enlarged, and the fine fibre between two of its pixels is that of a drawn wood (`FIBRE`), as strong as the original's own grain at each place;
- the map view's hole (150, 11, 501 x 365 units) as a black well, and round it and round the two readout wells the original's gilt lines, 2 units wide, drawn by rule in the original's own colours along them;
- the compass rose, the route legend, the Travel button's ring and the bracket at the lower edge, cut from the HD pack's frame (pack first, #3206) and laid on the original's places;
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
DOME = "plate.maptravelbut"
DOME_AT = (698, 312)                             # AreaWorldMapArtLayout.Button(Travel)
BRACKET = (292, 338, 506, 398)                   # the lower edge's bracket, where the pack's frame already lies on the original's place (the live cover 217 is its upper half)
BRACKET_CAPS = ((298.9, 360.1, 365.2, 391.1), (430.5, 360.1, 496.2, 391.1))   # the two capsules, units
BRACKET_PLATE = (330.0, 366.0, 465.0, 391.0)
BRACKET_RING = (397.1, 369.0, 25.7)
BRACKET_HOLE = (397.55, 369.45, 21.2)            # clear: the gilt line and the wood pass behind it, seen in the continent view, which has no compass button
BRACKET_ENDS = ((293.0, 373.0, 300.0, 380.5), (494.5, 373.0, 502.0, 380.5))
GRAIN = 0.03                                     # a bare badge's grain, the share of its light
SHADOWS = {"rose": (2.2, 2.4, 1.5, 0.65), "legend": (0.4, 0.6, 1.8, 0.85), "ring": (3.0, 3.4, 2.2, 0.8), "bracket": (0.6, 3.0, 1.8, 0.6), "line": (0.6, 0.8, 0.8, 0.45)}   # dx, dy, softness (units), strength


SIDE_ART, SHEET_ART = ("264-LogBooks_Side", (165, 400)), ("489-NoteBackground", (668, 400))
SHEET_X = 132                                    # units: art 489 lies this far right on the plank; its paper lies under the map view
LENS_BOX = (14, 14, 126, 124)                    # units: the lens in art 264; the live round view covers it, the wood of a repeat below stands in
REPEAT = 189                                     # units: the plank's figure comes again this much lower
TOP_SHADE = ((0, 0.62), (13, 0.62), (14, 0.70), (15, 0.88), (16, 0.97), (17, 1.0))   # art 138's light over art 489's by row, units: the shade under the upper strip, which art 264 has of its own
FIBRE, FIBRE_SHA = rb.WOOD, rb.WOOD_SHA          # the drawn wood that gives the fibre alone
FIGURE_SOFT = (0.72, 1.08)                       # units (down, along): what is finer than this is grain, not figure
FIBRE_REACH = (5.0, 10.0)                        # master px: the fibre is what of the drawn wood is finer than this
OWN_GRAIN = 0.55                                 # the share of the original's own pixels' grain left in, enlarged


class MapError(Exception):
    """An input that cannot be used."""


def resized(image: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    planes = image[..., None] if image.ndim == 2 else image
    out = np.dstack([np.asarray(Image.fromarray(planes[..., c].astype(np.float32), "F").resize(size, Image.BICUBIC), float) for c in range(planes.shape[2])])
    return out[..., 0] if image.ndim == 2 else out


def plank(side: np.ndarray, sheet: np.ndarray) -> np.ndarray:
    """The bare wood of the window, 800 x 400 units, from the left part of art 264 and the desk of art 489."""
    out = np.zeros((UNITS[1], UNITS[0], 3))
    out[:, SHEET_X:] = sheet * np.interp(np.arange(UNITS[1]), *zip(*TOP_SHADE))[:, None, None]
    out[:, :side.shape[1]] = side
    x0, y0, x1, y1 = LENS_BOX
    out[y0:y1, x0:x1] = out[y0 + REPEAT:y1 + REPEAT, x0:x1]
    return out


def wood_plane(bare: np.ndarray, drawn: np.ndarray) -> np.ndarray:
    """The plank at the master's size: its own figure and colours, the drawn wood's fibre at the strength of the plank's own grain."""
    figure = np.dstack([ndi.gaussian_filter(bare[..., c], FIGURE_SOFT) for c in range(3)])
    grain = bare - figure
    strength = resized(np.sqrt(ndi.gaussian_filter((grain @ LUMA) ** 2, 6)), ss.ZONE)
    light = drawn @ LUMA
    fibre = light - ndi.gaussian_filter(light, FIBRE_REACH)
    fibre = fibre / np.maximum(np.sqrt(ndi.gaussian_filter(fibre ** 2, 22)), 1) * strength
    base = resized(figure, ss.ZONE)
    return np.clip(base * (1 + fibre / np.maximum(base @ LUMA, 4))[..., None] + OWN_GRAIN * resized(grain, ss.ZONE), 0, 255)


def two_colours(image: np.ndarray, bare: np.ndarray, boxes=((2, 130, 146, 160), (2, 226, 146, 262), (2, 328, 146, 398), (656, 222, 798, 262))) -> dict:
    """The mean colour of the dark figure and of the light ground, told apart on the original plank's own light, and the strength of the fine grain; at the original's pixels."""
    small = image if image.shape[:2] == bare.shape[:2] else np.dstack([np.asarray(Image.fromarray(image[..., c].astype(np.float32), "F").resize(UNITS, Image.BOX), float) for c in range(3)])
    key, light = ndi.gaussian_filter(bare @ LUMA, 1.5), small @ LUMA
    def of(array):
        return np.concatenate([array[y0:y1, x0:x1].reshape(-1, *array.shape[2:]) for x0, y0, x1, y1 in boxes])
    low, high = np.percentile(of(key), (35, 65))
    colours = of(small)
    return {"dark": [round(float(v), 1) for v in colours[of(key) < low].mean(0)], "light": [round(float(v), 1) for v in colours[of(key) > high].mean(0)],
            "grain": round(float(of(light - ndi.gaussian_filter(light, 1.5)).std()), 2)}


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


def bracket_cover(shape: tuple[int, int], x0: int, y0: int, brass: np.ndarray) -> np.ndarray:
    """The bracket below the view by its geometry: two capsules, the plate between them, the ring, the two small ends; the ring's opening is clear."""
    def box(x_0, y_0, x_1, y_1, corner):
        return rb.box_cover((x_0 - x0 / PACK_K, y_0 - y0 / PACK_K, x_1 - x0 / PACK_K, y_1 - y0 / PACK_K), corner, PACK_K, shape)

    def round_(x, y, r):
        return disc(shape, x * PACK_K - x0, y * PACK_K - y0, r * PACK_K)
    ends = np.maximum(box(*BRACKET_ENDS[0], 0), box(*BRACKET_ENDS[1], 0)) * brass
    cover = np.maximum.reduce([box(*BRACKET_CAPS[0], 15.5), box(*BRACKET_CAPS[1], 15.5), box(*BRACKET_PLATE, 0), round_(*BRACKET_RING), ends])
    return cover * (1 - round_(*BRACKET_HOLE)) * box(0, VIEW[3] - 0.5, UNITS[0], UNITS[1], 0)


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


def put(plane: np.ndarray, part: np.ndarray, shadow: tuple[float, float, float, float], clip: np.ndarray | None = None) -> np.ndarray:
    """The part over the plane with its shadow on the plane alone; `clip` bounds where the shadow may fall."""
    dx, dy, soft, strength = shadow
    cast = ndi.gaussian_filter(np.roll(part[..., 3], (round(dy * K), round(dx * K)), (0, 1)), soft * K, truncate=3) * strength
    if clip is not None:
        cast = cast * clip
    return plane * (1 - cast)[..., None] * (1 - part[..., 3:]) + part[..., :3]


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


def compose(plane: np.ndarray, frame: np.ndarray, original: np.ndarray, plate: np.ndarray) -> tuple[np.ndarray, dict]:
    """The frame on the wood. `frame` the pack's 3200 x 1600 RGBA, `original` art 138's 800 x 400 RGB, `plate` the Travel dome's RGBA master."""
    colour, alpha = frame[..., :3], frame[..., 3] / 255
    record: dict = {}
    for box in READOUTS:
        plane = put(well(plane, box), line_layer(original, box), SHADOWS["line"])

    part, x0, y0 = crop(colour, ROSE.box)
    rounds = {n: (x * PACK_K - x0, y * PACK_K - y0, r * PACK_K) for n, (x, y, r) in BADGES.items()}
    cover = brass_cover(part, 42, 74, np.maximum.reduce([disc(part.shape[:2], *place) for place in (*rounds.values(), (HUB[0] * PACK_K - x0, HUB[1] * PACK_K - y0, HUB[2] * PACK_K))]
                                                       + [rb.polygon_cover([(x - x0 / PACK_K, y - y0 / PACK_K) for x, y in arm], PACK_K, part.shape[:2]) for arm in ARMS]))
    for x, y, r in rounds.values():
        part = bare_badge(part, x, y, r * BADGE_FACE)
    plane = put(plane, lay(edge_colour(part, cover), cover, x0, y0, ROSE), SHADOWS["rose"])
    record["badges"] = {n: [round(ROSE.at[i] + (b[i] - ROSE.centre[i]) * ROSE.scale[i], 2) for i in (0, 1)] for n, b in BADGES.items()}

    part, x0, y0 = crop(colour, LEGEND.box)
    cover = red_cover(part)
    lx0, ly0, lx1, ly1 = (int(v) for v in LEGEND.box)
    ground = original[ly0:ly1, lx0 - 2:lx1 - 2]
    red = (ground[..., 0] > 100) & (ground[..., 1] < ground[..., 0] * 0.3)
    tinted, record["legend_gain"] = gain_to(edge_colour(part, cover), cover, ground, red)
    plane = put(plane, lay(tinted, cover, x0, y0, LEGEND), SHADOWS["legend"])

    centre = dome_centre(plate)
    ring_box = (RING[0] - 38, RING[1] - 38, RING[0] + 38, RING[1] + 38)
    place = Place(ring_box, RING[:2], centre, (RING_SCALE, RING_SCALE))
    part, x0, y0 = crop(colour, ring_box)
    cover = disc(part.shape[:2], RING[0] * PACK_K - x0, RING[1] * PACK_K - y0, RING[2] * PACK_K - 1)
    plane = put(plane, lay(part, cover, x0, y0, place), SHADOWS["ring"])
    well_r = 28.7 * K                            # the original's gap between ring and dome: black under the plate's edge
    hole = disc(plane.shape[:2], centre[0] * K, centre[1] * K, well_r)[..., None]
    plane = plane * (1 - hole)
    dome = np.zeros((*plane.shape[:2], 4))
    dx, dy = round(DOME_AT[0] * K), round(DOME_AT[1] * K)
    share = plate[..., 3:] / 255
    dome[dy:dy + plate.shape[0], dx:dx + plate.shape[1]] = np.dstack([plate[..., :3] * share, share])
    plane = plane * (1 - dome[..., 3:]) + dome[..., :3]
    record["travel_centre"] = [round(v, 2) for v in centre]

    plane = put(well(plane, VIEW), line_layer(original, VIEW, (292, 506)), SHADOWS["line"])
    plane = well(plane, VIEW)
    part, x0, y0 = crop(colour, BRACKET)
    clear, _, _ = crop(alpha, BRACKET)
    cover = bracket_cover(part.shape[:2], x0, y0, brass_cover(part, 60, 90))
    painted = edge_colour(part, np.minimum(cover, clear))
    here = Place(BRACKET, BRACKET[:2], BRACKET[:2], (1.0, 1.0))
    floor = np.zeros(plane.shape[:2])
    floor[round((VIEW[3] + LINE) * K):] = 1
    plane = put(plane, lay(painted, cover, x0, y0, here), SHADOWS["bracket"], floor)
    return np.clip(np.rint(plane), 0, 255), record


def rgba(path: Path, size: tuple[int, int]) -> np.ndarray:
    if not path.is_file():
        raise MapError(f"{path} not found")
    image = Image.open(path).convert("RGBA")
    if image.size != size:
        raise MapError(f"{path}: {image.size}, not {size}")
    return np.asarray(image, float)


def build(local_root: Path, pack_dir: Path, out: Path) -> dict:
    drawn = local_root / FIBRE
    if not drawn.is_file():
        raise MapError(f"{drawn} not found")
    if ss.sha256(drawn) != FIBRE_SHA:
        raise MapError(f"{drawn} is not the picture this rule was measured on (sha256 {FIBRE_SHA[:12]}...)")
    frames = local_root / "census" / "frames"
    bare = plank(*(rgba(frames / name / "f0.png", size)[..., :3] for name, size in (SIDE_ART, SHEET_ART)))
    strips = ss.kit_screen(local_root)
    plane = wood_plane(bare, np.asarray(Image.open(drawn).convert("RGB").resize(ss.ZONE, Image.LANCZOS), float))
    numbers = {"wood": {"original": two_colours(bare, bare), "master": two_colours(plane, bare)}}
    plane = fb.ramp_edges(plane, strips)
    original = rgba(frames / ART / "f0.png", UNITS)[..., :3]
    frame = rgba(pack_dir / PACK_FRAME, (UNITS[0] * PACK_K, UNITS[1] * PACK_K))
    plate = rgba(local_root / "masters" / f"{DOME}.png", (204, 204))
    image, record = compose(plane, frame, original, plate)
    seams = ss.seams_in(strips, image)
    out.mkdir(parents=True, exist_ok=True)
    fb.save_rgba(image, out / f"{IDENT}.png")
    record = {"schema": "steamwoven-map-backdrop/1", "fibre_sha256": FIBRE_SHA, **numbers, "seams": seams, "seams_pass": max(seams.values()) <= fb.SEAM_TARGET, **record,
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
    except (MapError, rb.ReadingError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"map_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("wood", "seams", "seams_pass", "badges", "travel_centre", "legend_gain")}, indent=1))
    return 0 if record["seams_pass"] else 1


if __name__ == "__main__":
    sys.exit(main())
