"""ARC-UI-2935: the options window's full-screen plate (census BD-H, art 556, `backdrop.optionsmenuback`), the only plate of its batch that the game shows with HD on and that had no kit part.

    python3 -B tools/steamwoven_ui/options_backdrop.py build [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/options_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Everything is written only into an ignored `local/` folder.

The original is the measure. Every fitting stands at the original's own place, 3.6 px a unit:

- The light wood is the original's one plank (`plank.py`): art 556 shows the same figure at the same place, 41 units down, in a slightly paler palette, so the plank is brought to the art's tone.
  The shadows on it are the art's own, measured as the light the art leaves on the plank (`shade_of`).
- The eight sunk fields are one and the same in the original: the light it takes from the wood (`field_shade`) is the mean of all eight, a channel at a time, and their lit lower and right edge is a line of one unit in the art's own light.
- The iron plates, brass frames, message window, dark wood and the two lower knots come from the art enlarged by Real-ESRGAN (`realesrgan-ncnn-vulkan -s 4 -n realesrgan-x4plus`, pinned by hash),
  corrected toward the art's tone (`toned`); the frames' straight bars are smoothed along their length and four misread places of the message window are mended. The dark wood takes a fine grain from the plank, so it is not flat.
- The original gives form, places, light and colour, not the sharpness (owner 2026-12-25): the enlarged picture is made crisp again after the correction (`crisped`; not the message window, whose lines are hard already), and the iron takes the fine wear of
  the old HD pack's iron (`worn`).
- All brass has the kit's common surface (`brassed`): the spots and scratches of the accepted map frame's bracket and, by rule, a crisp light edge to the upper left and a dark one to the lower right; its form and tone are the art's.
- The upper knot is too small for the enlarger. It is the lower left knot, 1.2 times smaller (`KNOT_FIT`): its relief is taken from there and laid into the light wood, then toned to the art.
- The brass ring round the upper knot has no live part of its own; it is turned about its fitted middle, so it is round.

No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import family_backdrop as fb  # noqa: E402
import plank  # noqa: E402

PART, ART = "backdrop.optionsmenuback", "556-OptionsMenuBack"
K, LUMA = plank.K, plank.LUMA
UNITS, SIZE = (800, 600), (2880, 2160)
ENLARGED = ("outbox/ARC-UI-2935-options/556-photo.png", "5f102c859ed60b690ad8981350ebad834cb05a66b31fb08e63b5a2a8c3501b53")
BRASS = ("outbox/ARC-UI-2935-options/brass.png", "1c62fd632e0a664336a85f478d0c493dc54891aac78a183ccd31021d1b48ec69")     # the two capsule faces of the bracket in backdrop.mapmain: the kit's common brass
IRON_PICTURE = ("outbox/ARC-UI-2935-options/iron.png", "19970c5f19255c3fdae086d3a1c549263bde7c2f9e07fd533f565baeaf9316d8")     # the upper 140 px of the old HD pack's frame: the fine wear of its iron
TOP, BOTTOM = 41, 441                            # rows of the art that hold the light plank
FIELDS = tuple((x, y) for x in (261, 531) for y in (122, 197, 272, 347))     # corners of the sunk fields
FIELD = (213, 56)                                # units, the lit last row and column included
FRAMES = ((350, 48, 636, 116), (30, 190, 234, 410))      # x0, y0, x1, y1: the boxes of the title's and the menu's brass frame, their shadows included
KNOT, KNOT_R, KNOT_DEPTH, KNOT_RIM = (129.46, 110.63), 44.4, 0.85, 0.5     # the upper knot's middle, its reach, its depth against the lower one's, and the depth of its outer groove
KNOT_GRAIN = 0.45                                # share of the plank's grain that crosses the upper knot
IRON = ((0, 0, 262, 39), (538, 0, 800, 39))      # the iron plates' boxes
# places of the message window where the enlarger misreads a pixel: x0, y0, x1, y1 and the two columns whose run is carried across, all units
MENDS = ((211.2, 491.5, 216.3, 495.4, 210.9, 216.6), (602.6, 491.5, 604.9, 494.2, 602.3, 606.9), (604.9, 491.5, 606.6, 494.2, 606.9, 606.9), (592.6, 591.8, 597.4, 593.7, 592.3, 597.7))
KNOT_FIT = (94.5, 522.0, 1.2003)                 # the same point of the lower left knot, and its size against the upper one
RING = (128.0, 109.83, 47.13)                    # the ring's middle and the radius of its ridge, fitted on the art
RING_IN, RING_OUT = 45.8, 48.9
STRAIGHTS = ((41, 243, 49, 370), (214, 243, 222, 370), (68, 194, 194, 201), (52, 396, 208, 403), (379, 53, 608, 59), (376, 104, 608, 110))     # x0, y0, x1, y1: the frames' straight bars
STRAIGHT_SOFT = 22.0                             # px along a bar
RIVETS = ((239.85, 4.2, 3.0), (221.15, 33.25, 2.9), (556.55, 4.15, 3.0), (573.9, 35.0, 2.9))     # middle and radius
BRASS_DEPTH, BRASS_EDGE = 1.6, (0.30, 0.22)      # the strength of its spots and scratches; how much the edges to the light rise and those away from it fall
MESSAGE = (192, 488, 610, 600)                   # the message window's box
BRASS_BOXES = FRAMES + ((76, 58, 180, 162), MESSAGE) + tuple((x - r - 1, max(y - r - 1, 0), x + r + 1, y + r + 1) for x, y, r in RIVETS)     # where brass is looked for: the two frames, the ring, the message window, the rivets
CRISP = ((1.2, 0.6), (2.6, 0.4))                 # px and strength: how much of its own fine drawing the enlarged picture gains
IRON_DEPTH = 0.8                                 # strength of the iron's fine wear
GRAIN = 0.6                                      # share of the plank's fine grain the dark wood takes
ROUNDS = 3


class OptionsError(Exception):
    """An input that cannot be used."""


def sized(image: np.ndarray, size: tuple[int, int], how=Image.BICUBIC) -> np.ndarray:
    return plank.resized(image if image.ndim == 3 else image[..., None], size, how)


def soft(image: np.ndarray, sigma) -> np.ndarray:
    return np.dstack([ndi.gaussian_filter(image[..., c], sigma) for c in range(image.shape[2])])


def distance(x: float, y: float) -> np.ndarray:
    """How far each master pixel's middle lies from the unit point (x, y), in units."""
    yy, xx = np.ogrid[0:SIZE[1], 0:SIZE[0]]
    return np.hypot((xx + 0.5) / K - x, (yy + 0.5) / K - y)


def toned(image: np.ndarray, art: np.ndarray, sigma: float = 0.8) -> np.ndarray:
    """The picture corrected until, at the original's size, its tone is the original's; the correction is soft, so no pixel step or palette dither comes back."""
    for _ in range(ROUNDS):
        image = np.clip(image + sized(soft(art - sized(image, UNITS, Image.BOX), sigma), SIZE), 0, 255)
    return image


def fields_mask() -> np.ndarray:
    out = np.zeros(UNITS[::-1], bool)
    for x, y in FIELDS:
        out[y:y + FIELD[1], x:x + FIELD[0]] = True
    return out


def fittings(art: np.ndarray) -> np.ndarray:
    """1 where the light plank is hidden, units: the brass frames with what they enclose, and the upper ring's disc with its close shadow."""
    out = np.zeros(UNITS[::-1], bool)
    brass = (art[..., 0] - art[..., 2] > 0.42 * art[..., 0]) & (art[..., 0] > 70)
    for x0, y0, x1, y1 in FRAMES:
        box = np.pad(brass[y0:y1, x0:x1], 6)
        labels, _ = ndi.label(box, np.ones((3, 3)))
        sizes = np.bincount(labels.ravel())
        sizes[0] = 0
        box = sizes[labels] >= 12
        box = ndi.binary_fill_holes(ndi.binary_closing(box, np.ones((3, 3)), iterations=3))
        out[y0:y1, x0:x1] |= box[6:-6, 6:-6]
    yy, xx = np.mgrid[0:UNITS[1], 0:UNITS[0]]
    return out | (np.hypot(xx + 0.5 - RING[0], yy + 0.5 - RING[1]) < RING_OUT + 2.5)


def light_plank(art: np.ndarray, bare: np.ndarray, wood: np.ndarray, hidden: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The plank in the art's tone: at the original's size on the whole art, and at the master's size; both without shade."""
    open_wood = ~ndi.binary_dilation(hidden | fields_mask(), iterations=9)
    open_wood[:TOP + 19] = open_wood[BOTTOM - 1:] = False
    window = np.s_[TOP:BOTTOM]
    want, have, where = art[window], bare, open_wood[window]
    gain = want[where].std(0) / have[where].std(0)
    shift = want[where].mean(0) - have[where].mean(0) * gain
    small, large = np.zeros((UNITS[1], UNITS[0], 3)), np.zeros((SIZE[1], SIZE[0], 3))
    small[window] = np.clip(bare * gain + shift, 1, 255)
    first = TOP * K                              # 147.6 px: the plane is moved by the rest of a pixel
    row = int(first)
    moved = np.pad(wood, ((1, 2), (0, 0), (0, 0)), mode="edge")
    moved = np.dstack([ndi.shift(moved[..., c], (first - row, 0), order=3, mode="nearest") for c in range(3)])
    large[row - 1:row - 1 + moved.shape[0]] = np.clip(moved * gain + shift, 1, 255)
    return small, large


def shade_of(art: np.ndarray, small: np.ndarray, hidden: np.ndarray) -> np.ndarray:
    """The light the art leaves on the plank beside its fittings, one number a unit; under them and in the sunk fields it is carried on from beside them."""
    known = ~(ndi.binary_dilation(hidden, np.ones((3, 3))) | fields_mask())
    known[:TOP] = known[BOTTOM - 1:] = False
    out = np.ones(UNITS[::-1])
    for sigma in (15.0, 5.0, 2.0, 0.9):
        part, whole, weight = (ndi.gaussian_filter(v * known, sigma) for v in (art @ LUMA, small @ LUMA, np.ones(known.shape)))
        share = np.clip(weight / 0.25, 0, 1)
        out = np.where(weight > 1e-6, part / np.maximum(whole, 1e-6), out) * share + out * (1 - share)
    rows = np.median(np.where(known, out, np.nan)[TOP:TOP + 20, 640:], axis=1)       # the strip's shade: the same for every column
    out[TOP:TOP + 20] = np.minimum(out[TOP:TOP + 20], rows[:, None])
    return np.clip(out, 0, 1.0)


def field_shade(art: np.ndarray, small: np.ndarray) -> tuple[np.ndarray, list[np.ndarray], list[np.ndarray]]:
    """What a sunk field's shade takes from the wood (levels a unit, a channel at a time: the original subtracts, so its dark figure goes red and black) as the mean of the eight, and the colours of each field's lit lower and right line, smoothed along it."""
    width, height = FIELD
    cuts = [np.s_[y:y + height, x:x + width] for x, y in FIELDS]
    colours, ground = np.mean([art[c] for c in cuts], 0), np.mean([small[c] for c in cuts], 0)
    taken = (ground - colours)[:-1, :-1]
    along = np.dstack([ndi.gaussian_filter(taken[..., c], (0.4, 12), mode="nearest") for c in range(3)])
    down = np.dstack([ndi.gaussian_filter(taken[..., c], (8, 0.4), mode="nearest") for c in range(3)])
    wide = np.dstack([ndi.gaussian_filter(taken[..., c], (8, 12), mode="nearest") for c in range(3)])
    def line(run: np.ndarray) -> np.ndarray:     # without the palette's stray yellow pixels
        return ndi.gaussian_filter1d(ndi.median_filter(run, (7, 1), mode="nearest"), 2.5, axis=0, mode="nearest")
    return along + down - wide, [line(art[c][-1]) for c in cuts], [line(art[c][:, -1]) for c in cuts]


def lay_fields(plane: np.ndarray, wood: np.ndarray, taken: np.ndarray, below: list[np.ndarray], right: list[np.ndarray]) -> None:
    width, height = FIELD
    for (x, y), low, side in zip(FIELDS, below, right):
        x0, y0, x1, y1 = (round(v * K) for v in (x, y, x + width, y + height))
        yy, xx = np.meshgrid((np.arange(y0, y1) + 0.5) / K - y - 0.5, (np.arange(x0, x1) + 0.5) / K - x - 0.5, indexing="ij")
        for c in range(3):
            shade = ndi.map_coordinates(taken[..., c], [yy, xx], order=1, mode="nearest")
            plane[y0:y1, x0:x1, c] = np.maximum(wood[y0:y1, x0:x1, c] - shade, 0)
        line = round(K)
        plane[y1 - line:y1, x0:x1] = np.stack([np.interp(xx[0], np.arange(width), low[:, c]) for c in range(3)], 1)[None]
        plane[y0:y1, x1 - line:x1] = np.stack([np.interp(yy[:, 0], np.arange(height), side[:, c]) for c in range(3)], 1)[:, None]


def relief(picture: np.ndarray) -> np.ndarray:
    """The upper knot's relief at its own place and size, taken from the lower left knot: its light against the wood round it."""
    light = picture @ LUMA
    light = light / np.maximum(ndi.gaussian_filter(light, 40), 1)
    x, y, times = KNOT_FIT
    yy, xx = np.mgrid[0:SIZE[1], 0:SIZE[0]].astype(np.float32) + 0.5
    at = [((yy / K - KNOT[1]) * times + y) * K - 0.5, ((xx / K - KNOT[0]) * times + x) * K - 0.5]
    out = ndi.map_coordinates(ndi.gaussian_filter(light, 0.6), at, order=1, mode="nearest")
    share = np.interp(distance(*KNOT), (40.5, 42.0, KNOT_R - 0.8, KNOT_R), (KNOT_DEPTH, KNOT_RIM, KNOT_RIM, 0))      # the outer groove is fainter in the upper one
    return np.clip(1 + (out - 1) * share, 0.05, 2.6)


def rivets(picture: np.ndarray, art: np.ndarray) -> None:
    """The plates' four rivets as round domes: too small for the enlarger, each is a smooth light over the disc and one highlight at the upper left, fitted to the original's pixels."""
    side, px = 10, 36                            # 5 units are 18 px: a patch on that step has whole pixels at both sizes
    for x, y, radius in RIVETS:
        x0, y0 = (min(max(int((at - 3) // 5) * 5, 0), limit - side) for at, limit in ((x, UNITS[0]), (y, UNITS[1])))
        left, top = round(x0 * K), round(y0 * K)
        yy, xx = np.mgrid[0:px, 0:px]
        u, v = ((xx + left + 0.5) / K - x) / radius, ((yy + top + 0.5) / K - y) / radius
        disc = np.clip((1 - np.hypot(u, v)) * radius * K + 0.5, 0, 1)
        shine = np.exp(-((u + 0.38) ** 2 + (v + 0.42) ** 2) / (2 * 0.26 ** 2))
        basis = np.dstack([part * disc for part in (np.ones_like(u), u, v, shine)])
        patch = np.s_[top:top + px, left:left + px]
        beside = np.median(picture[patch][(np.hypot(u, v) > 1.15) & (np.hypot(u, v) < 1.7)], axis=0)
        cover = np.clip((1.15 - np.hypot(u, v)) * radius * K + 0.5, 0, 1)[..., None]
        ground = (picture[patch] * (1 - cover) + beside * cover) * (1 - disc[..., None])
        shapes = sized(basis, (side, side), Image.BOX).reshape(-1, 4)
        want = (art[y0:y0 + side, x0:x0 + side] - sized(ground, (side, side), Image.BOX)).reshape(-1, 3)
        near = shapes[:, 0] > 0.3
        weights = np.linalg.solve(shapes[near].T @ shapes[near] + np.eye(4) * 0.02, shapes[near].T @ want[near])
        picture[patch] = np.clip(ground + basis @ weights, 0, 255)


def turned_ring(picture: np.ndarray) -> np.ndarray:
    """The ring rolled about its middle: its section smoothed along the round, so it has no steps."""
    steps, turns = np.arange(RING_IN - 2, RING_OUT + 2, 0.1), np.arange(1440) * np.pi / 720
    at = [(RING[1] + steps[:, None] * np.sin(turns)) * K - 0.5, (RING[0] + steps[:, None] * np.cos(turns)) * K - 0.5]
    polar = np.dstack([ndi.gaussian_filter1d(ndi.map_coordinates(picture[..., c], at, order=1), 12, axis=1, mode="wrap") for c in range(3)])
    yy, xx = np.mgrid[0:SIZE[1], 0:SIZE[0]]
    turn = np.arctan2((yy + 0.5) / K - RING[1], (xx + 0.5) / K - RING[0]) % (2 * np.pi)
    where = [np.clip((distance(*RING[:2]) - steps[0]) / 0.1, 0, len(steps) - 1), turn / np.pi * 720]
    return np.dstack([ndi.map_coordinates(polar[..., c], where, order=1, mode="grid-wrap") for c in range(3)])


def fibre(wood: np.ndarray) -> np.ndarray:
    """The plank's grain finer than about one unit as a share of its light, laid over the whole plate."""
    light = wood @ LUMA
    fine = (light - ndi.gaussian_filter(light, (2.2, 5))) / np.maximum(ndi.gaussian_filter(light, 12), 1)
    return np.concatenate([fine[::-1][-148:], fine, fine[::-1][:SIZE[1] - 148 - fine.shape[0]]], 0)


def mend(picture: np.ndarray) -> None:
    for x0, y0, x1, y1, first, last in MENDS:
        left, top, right, bottom = (round(v * K) for v in (x0, y0, x1, y1))
        ends = [picture[top:bottom, round(x * K)].copy()[:, None] for x in (first, last)]
        share = ((np.arange(right - left) + 0.5) / (right - left))[None, :, None]
        picture[top:bottom, left:right] = ends[0] * (1 - share) + ends[1] * share


def straighten(picture: np.ndarray) -> None:
    """The frames' straight bars smoothed along their length: the enlarger leaves a slight wave on their edges."""
    for x0, y0, x1, y1 in STRAIGHTS:
        axis = 1 if x1 - x0 > y1 - y0 else 0
        place = np.s_[round(y0 * K):round(y1 * K), round(x0 * K):round(x1 * K)]
        length = picture[place].shape[axis]
        at = np.arange(length) + 0.5
        share = np.clip(np.minimum(at, length - at) / 30, 0, 1)
        share = share[None, :, None] if axis else share[:, None, None]
        picture[place] = picture[place] * (1 - share) + ndi.gaussian_filter1d(picture[place], STRAIGHT_SOFT, axis=axis, mode="nearest") * share


def crisped(image: np.ndarray) -> np.ndarray:
    """The picture with its own fine drawing made stronger, within about 5 % of the lightest and darkest of its own neighbourhood: crisp edges without a halo."""
    out = image.copy()
    for sigma, strength in CRISP:
        out += (image - soft(image, sigma)) * strength
    lowest, highest = ndi.minimum_filter(image, (5, 5, 1)), ndi.maximum_filter(image, (5, 5, 1))
    return np.clip(out, lowest * 0.94, highest * 1.05)


def worn(picture: np.ndarray, iron: np.ndarray) -> None:
    """The iron plates with the fine wear of the old HD pack's iron as a share of its light; not on their edges and rivets, which stand elsewhere there."""
    light = iron @ LUMA
    fine = np.clip((light - ndi.gaussian_filter(light, 2.5)) / np.maximum(ndi.gaussian_filter(light, 8), 8), -0.3, 0.3)
    rows, columns = light.shape
    here = picture[:rows]
    plain = lambda image: ndi.gaussian_filter(ndi.binary_erosion((np.ptp(image, axis=2) < 14) & (image @ LUMA > 24), iterations=8).astype(float), 2)
    share = plain(soft(here, 2)) * plain(soft(iron, 2))
    share[:, round(262 * K):round(538 * K)] = 0
    for x, y, radius in RIVETS:
        share *= np.clip(distance(x, y)[:rows, :columns] - radius - 1.5, 0, 1)
    here *= (1 + IRON_DEPTH * fine * share)[..., None]


def brass_surface(sample: np.ndarray) -> np.ndarray:
    """The sample's spots and scratches as a share of its light over the whole plate, without a repeat or a seam: soft round pieces from random places of its two faces, turned at random."""
    light = sample @ LUMA
    half = light.shape[0] // 2
    faces = [face / ndi.gaussian_filter(face, 14, mode="nearest") - 1 for face in (light[:half], light[half:])]
    side, step, rng = 32, 16, np.random.default_rng(2935)
    bow = np.sin((np.arange(side) + 0.5) / side * np.pi)
    window = np.outer(bow, bow)
    total, power = np.zeros((SIZE[1] + 2 * side, SIZE[0] + 2 * side)), np.zeros((SIZE[1] + 2 * side, SIZE[0] + 2 * side))
    for y in range(0, SIZE[1] + side, step):
        for x in range(0, SIZE[0] + side, step):
            face = faces[rng.integers(2)]
            v, u = rng.integers(face.shape[0] - side + 1), rng.integers(face.shape[1] - side + 1)
            piece = np.rot90(face[v:v + side, u:u + side], rng.integers(4))
            total[y:y + side, x:x + side] += piece * window
            power[y:y + side, x:x + side] += window ** 2
    return 1 + (total / np.sqrt(np.maximum(power, 1e-6)))[side:side + SIZE[1], side:side + SIZE[0]]


def brassed(image: np.ndarray, sample: np.ndarray) -> np.ndarray:
    """The brass with the kit's common surface (owner 2026-12-25: one style of brass, no smooth metal): the spots and scratches of `sample` as a share of its light, a crisp light edge at the
    upper left and a dark one at the lower right. Form, light and tone stay the original's."""
    surface = brass_surface(sample)
    where = np.zeros(SIZE[::-1])
    for x0, y0, x1, y1 in BRASS_BOXES:
        place = np.s_[round(y0 * K):round(y1 * K), round(x0 * K):round(x1 * K)]
        red, blue, luma = image[place][..., 0], image[place][..., 2], image[place] @ LUMA
        where[place] = np.clip((red - blue - 0.4 * red) / (0.1 * np.maximum(red, 1)), 0, 1) * np.clip((luma - 52) / 22, 0, 1)
    where = ndi.gaussian_filter(where, 0.6)
    beside = ndi.shift(where, (2.2, 2.2), order=1), ndi.shift(where, (-2.2, -2.2), order=1)
    rise, fall = (np.clip(where - other, 0, 1) for other in beside)
    share = 1 + (np.clip(surface, 0.78, 1.25) - 1) * BRASS_DEPTH * where + BRASS_EDGE[0] * rise - BRASS_EDGE[1] * fall
    return np.clip(image * share[..., None], 0, 255)


def plate(art: np.ndarray, bare: np.ndarray, wood: np.ndarray, enlarged: np.ndarray, brass: np.ndarray, iron: np.ndarray) -> np.ndarray:
    hidden = fittings(art)
    small, large = light_plank(art, bare, wood, hidden)
    ground = large * sized(shade_of(art, small, hidden), SIZE)
    lay_fields(ground, large, *field_shade(art, small))
    picture = toned(enlarged, art)
    light = picture @ LUMA
    for x0, y0, x1, y1 in IRON:                  # the enlarger makes sparks of the iron's dull wear: brought down to the art round it, before the fine wear is laid on
        place = np.s_[round(y0 * K):round(y1 * K), round(x0 * K):round(x1 * K)]
        most = sized(ndi.maximum_filter(art[y0:y1, x0:x1], (3, 3, 1)), (place[1].stop - place[1].start, place[0].stop - place[0].start))
        picture[place] = np.minimum(picture[place], most)
    mend(picture)
    straighten(picture)
    x0, y0, x1, y1 = (round(v * K) for v in MESSAGE)     # crisp as it is: the art itself has hard lines there
    message = picture[y0:y1, x0:x1].copy()
    picture = crisped(picture)
    picture[y0:y1, x0:x1] = message
    worn(picture, iron)
    rivets(picture, art)
    dark_wood = np.clip((60 - light) / 20, 0, 1) * np.clip((light - 8) / 10, 0, 1) * np.clip((picture[..., 0] - picture[..., 2] - 4) / 8, 0, 1)
    picture = np.clip(picture * (1 + GRAIN * fibre(wood) * dark_wood)[..., None], 0, 255)
    far = distance(*RING[:2])
    x0, y0, x1, y1 = (round(v * K) for v in (70, 50, 190, 170))
    ground_wood = large.copy()
    ground_wood[y0:y1, x0:x1] = large[y0:y1, x0:x1] * KNOT_GRAIN + soft(large[y0:y1, x0:x1], (4, 8)) * (1 - KNOT_GRAIN)
    knot = ground_wood * relief(picture)[..., None]
    knot = toned(np.where((far < RING_IN)[..., None], knot, picture), art, 1.1)
    ring = np.clip((far - RING_IN) * K + 0.5, 0, 1) * np.clip((RING_OUT - far) * K + 0.5, 0, 1)
    rolled = turned_ring(picture)
    cover = ndi.gaussian_filter(sized(ndi.binary_dilation(hidden, np.ones((3, 3))).astype(float), SIZE, Image.NEAREST)[..., 0], 1.6)
    out = ground * (1 - cover[..., None]) + picture * cover[..., None]
    rows = (np.arange(SIZE[1]) + 0.5) / K
    zone = np.clip((rows - TOP) * K + 0.5, 0, 1) * np.clip((BOTTOM - rows) * K + 0.5, 0, 1)
    out = out * zone[:, None, None] + picture * (1 - zone)[:, None, None]
    inside = np.clip((RING_IN + 0.3 - far) * K + 0.5, 0, 1)[..., None]
    out = out * (1 - inside) + knot * inside
    for _ in range(ROUNDS):                      # the ring's light brought to the art's, still round
        now = out * (1 - ring[..., None]) + rolled * ring[..., None]
        rolled = np.clip(rolled + turned_ring(sized(art - sized(now, UNITS, Image.BOX), SIZE)), 0, 255)
    return brassed(out * (1 - ring[..., None]) + rolled * ring[..., None], brass)


def inputs(local_root: Path) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    art, enlarged, brass, iron = local_root / "census" / "frames" / ART / "f0.png", local_root / ENLARGED[0], local_root / BRASS[0], local_root / IRON_PICTURE[0]
    for path in (art, enlarged, brass, iron):
        if not path.is_file():
            raise OptionsError(f"{path} not found")
    for path, (_, sha) in ((enlarged, ENLARGED), (brass, BRASS), (iron, IRON_PICTURE)):
        if hashlib.sha256(path.read_bytes()).hexdigest() != sha:
            raise OptionsError(f"{path} is not the picture this rule was measured on")
    picture = Image.open(art).convert("RGB")
    if picture.size != UNITS:
        raise OptionsError(f"{art} is {picture.width} x {picture.height}, not {UNITS[0]} x {UNITS[1]}")
    return np.asarray(picture, float), sized(np.asarray(Image.open(enlarged).convert("RGB"), float), SIZE, Image.LANCZOS), np.asarray(Image.open(brass).convert("RGB"), float), np.asarray(Image.open(iron).convert("RGB"), float)


def tones(image: np.ndarray, art: np.ndarray) -> dict:
    """The dark and the light colour and the figure's match by region, at the original's size."""
    small = sized(image, UNITS, Image.BOX)
    regions = {"iron plates": (0, 0, 220, 38), "dark wood, top": (260, 2, 540, 38), "light wood": (640, 60, 800, 118), "sunk fields": (262, 123, 472, 176), "title frame": (355, 52, 632, 112),
               "menu frame": (33, 194, 230, 406), "upper knot": (92, 74, 166, 147), "lower left knot": (43, 471, 145, 574), "lower right knot": (651, 467, 753, 570), "dark wood, bottom": (0, 575, 190, 600),
               "message frame": (194, 488, 608, 502)}
    out = {}
    for name, (x0, y0, x1, y1) in regions.items():
        mine, own = small[y0:y1, x0:x1], art[y0:y1, x0:x1]
        out[name] = {"original": plank.likeness(own, own), "result": plank.likeness(mine, own)}
    return out


def build(local_root: Path, out: Path) -> dict:
    art, enlarged, brass, iron = inputs(local_root)
    bare = plank.bare_plank(local_root)
    image = plate(art, bare, plank.load(local_root, bare), enlarged, brass, iron)
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(np.dstack([np.rint(image), np.full(image.shape[:2], 255.0)]).astype(np.uint8), "RGBA").save(path)
    record = {"schema": "steamwoven-options-backdrop/1", "outputs": {PART: hashlib.sha256(path.read_bytes()).hexdigest()}, "tones": tones(image, art)}
    (out / "options.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    import test_options_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_options_backdrop))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    command = sub.add_parser("build")
    command.add_argument("--out", type=Path)
    command.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-2935" / "masters-new"
    if root.resolve() not in out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    try:
        record = build(root, out)
    except (OptionsError, plank.PlankError, fb.FamilyError) as error:
        print(f"options_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps(record["tones"]))
    return 0


if __name__ == "__main__":
    sys.exit(main())
