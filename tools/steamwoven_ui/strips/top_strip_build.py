"""ARC-UI-3189: the board of the play screen's top strip rebuilt from the original's own picture (art 185 with 188 to 192 and 628 to 632), by rule, nothing generated.

    python3 -B tools/steamwoven_ui/strips/top_strip_build.py --out DIR [--local-root DIR] [--masters DIR]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). Owner 2026-12-25: the measure is the original. Writes `board.inttop`, the two iron ends
`hardware.hud_plate_left` and `hud_plate_right`, the five open slots `hardware.splslt1..5` and the five plugs `hardware.sp_plugged1..5`. They are cuts of
ONE plane, so no edge between them can show:

- wood: the figure of the original's plank. The five plugs lie on the strip without an edge, so art 185 with them is the whole plank, clean of slots; it is
  enlarged, and between its pixels stands the fibre of a drawn wood as strong as the original's own grain there (the rule of `map_backdrop.py`, #2932);
- slots: the original's shadow lines, soft inner shadow and brass lips, as the light of the open slot over the same wood under the plug, read along each side;
- the two curves: a line fitted to the original's stairs; its black line, its steel bevel and its shadow on the wood are read along that line and drawn along it;
- iron: the original's figure with a clear, slightly uneven edge to each speck and a grain finer than its pixel, taken from the iron plate of before (a kept copy, pinned by
  hash) and weaker than there; brought down to the original's size it is the original's iron. Where a part of the strip lies (rivets, rings, hourglass, counter, clock, slot
  frames: other masters, #5835) the iron goes on under it;
- where a curve ends (the shadow beside the left end, the start of the right bevel) the original's slow light is read from its own pixels;
- the rust at the right end (the original's last two columns, #6005): one straight edge, and patches of rust drawn at the master's size in the original's own colours; its pixel rows are no shape;
- foot: the original's last two rows, black under the iron and dark brown under the wood, with a sharp edge.

The openings (alpha) are those of the board and plates there are, but for the five slots, where the board is whole: today's masters on purpose, for the openings are these parts' own and a rebuild keeps them (ARC-UI-6101). Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes, also when the masters read are its own.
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
from scipy.optimize import least_squares

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

UNITS = (800, 41)
SIZE = (2880, 150)
KX, KY = SIZE[0] / UNITS[0], SIZE[1] / UNITS[1]
LUMA = np.array([0.299, 0.587, 0.114])
LIP = 1.5                                             # a lip is one unit wide, so the drawing at a screen's size dims it: its light over the plank is raised by this
SLOT_X, SLOT_Y, SLOT_STEP, SLOT = 281, 3, 50, 32      # units: AreaMaintainBarLayout
RIM = 3                                               # units round a slot that belong to its shadow lines and lip
FOOT = 39                                             # the first of the two dark rows
WOOD = "outbox/BD-F/bd-schematic-wood.png"            # the drawn wood that gives the fibre alone (reading_backdrop.py)
WOOD_SHA = "b6a8fc53eb926252af8546316cb89ed29041bd34040ef4c1fee86b0d431d5562"
IRON = "archive/ARC-UI-3189/master/iron-grain-source.png"   # the right plate of before this rule, kept for its grain: the rule never reads its own iron
IRON_SHA = "fbb2ae2b3b190296de6540b37b8923c1788b23b2816ced1336959115b8611416"
STRETCH = 2.0
IRON_REACH, IRON_ROUNDS, IRON_GRAIN, IRON_ROUGH = 1.7, 4, 3.4, 0.08     # width in units of the window that holds both sides of a speck's edge; passes; levels of grain at a luma of 45; its share in the edges
FOOT_RIGHT = 1.05                                     # units: under the right curve the black foot starts below the middle of the bevel
PLATE_W = 948
PLATE_KY = 3.6                                        # the viewer lays a hardware layer at 3.6 px a unit, the board's 150 px over 41 units (3.66)
PLATE_X = {"left": 0, "right": 1938}
OPENINGS = 740                                        # px from a plate's outer end that hold its openings
# The iron's edge on the original's pixels (units): the first black pixel right of the left iron (its row's middle), the last one left of the right iron.
LEFT_EDGE = ((38.5, 228.2), (33.5, 228.2), (28.5, 229.2), (24.5, 230.6), (21.5, 232.0), (18.5, 234.0), (15.5, 236.4), (12.5, 239.3), (10.5, 241.7), (8.5, 244.7), (6.5, 248.2), (5.5, 251.0), (4.5, 255.5))
RIGHT_EDGE = ((38.5, 566.0), (33.5, 565.8), (29.5, 565.0), (25.5, 563.6), (22.5, 562.2), (19.5, 560.4), (16.5, 558.2), (13.5, 555.6), (11.5, 553.4), (9.5, 551.6), (7.5, 547.8), (6.5, 544.8), (5.5, 540.0))
TIPS = {"left": (264.0, 3.4), "right": (531.0, 3.2)}  # the corner under the iron's end, units
BAND = (-3.4, 4.6)                                    # units across a curve that are read along it (iron side, wood side)
# Parts that lie on the iron (units: x0, y0, x1, y1): other masters draw them, the iron goes on under them.
PARTS = ((0, 0, 151, 39), (154, 5, 183, 35), (186, 1, 219, 34), (235, 0, 244, 9), (217, 29, 227, 38.5), (552, 0, 562, 9), (569, 29, 579, 38.5), (576, 0, 600, 38.5), (601, 5, 630, 35), (643, 2, 780, 38))
SLOW = ((265.4, 0, 276, 11, 0.7), (254, 5.4, 270, 12, 0.8), (553, 12, 566, 23, 0.9))   # units: x0, y0, x1, y1 and the softness of the light read there

RUST = 798                                            # the first of the original's two rust columns at the right end
RUST_FROM = 2867                                      # master px: from here to the end the strip is drawn by `rusty_end`, nothing before it
RUST_SOFT = 1.3                                       # units down the strip: a row of the original is lost in this, its slow light and dark stay
RUST_PATCH = ((4.2, 3.4, 1.0), (1.4, 1.0, 0.60), (0.6, 0.6, 0.35))     # master px down and across, and the strength of three sizes of rust patches
RUST_GRAIN = 0.16                                     # share of a pixel's light: the crisp grain on the patches

BUTTONS, BUTTONS_DARK = (2.0, 0.0, 151.0, 38.0), (4.0, 3.0, 3.0)   # the black bed round the four window buttons' frames


class StripError(Exception):
    pass


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def resized(image: np.ndarray, size: tuple[int, int] = SIZE, how=Image.BICUBIC) -> np.ndarray:
    planes = image[..., None] if image.ndim == 2 else image
    out = np.dstack([np.asarray(Image.fromarray(planes[..., c].astype(np.float32), "F").resize(size, how), float) for c in range(planes.shape[2])])
    return out[..., 0] if image.ndim == 2 else out


def spread(image: np.ndarray, known: np.ndarray, soft) -> np.ndarray:
    """A Gaussian over the known pixels only; far from them the nearest known value."""
    weight = ndi.gaussian_filter(known.astype(float), soft)
    out = np.dstack([ndi.gaussian_filter(image[..., c] * known, soft) for c in range(3)]) / np.maximum(weight, 1e-9)[..., None]
    far = weight < 0.02
    if far.any():
        rows, columns = ndi.distance_transform_edt(far, return_distances=False, return_indices=True)
        out = out[rows, columns]
    return out


def enlarge(bare: np.ndarray, known: np.ndarray, fine: np.ndarray, figure_soft, own: float) -> np.ndarray:
    """The original's figure at the master's size with a fine texture (mean 0, any scale) as strong as the original's own grain, and `own` of that grain itself."""
    figure = spread(bare, known, figure_soft)
    grain = np.where(known[..., None], bare - figure, 0)
    power = ndi.gaussian_filter((grain @ LUMA) ** 2, 5) / np.maximum(ndi.gaussian_filter(known.astype(float), 5), 0.05)
    strength = resized(np.sqrt(power))
    fine = fine / np.maximum(np.sqrt(ndi.gaussian_filter(fine ** 2, 22)), 0.5) * strength
    base = resized(figure)
    return base * (1 + fine / np.maximum(base @ LUMA, 6))[..., None] + own * resized(grain)


def sharp_iron(bare: np.ndarray, known: np.ndarray, fine: np.ndarray, size: tuple[int, int] = SIZE) -> np.ndarray:
    """The original's iron at the master's size: each speck with a clear edge and a grain finer than the original's pixel. Brought down to the original's size it is close to the original again (about half a level apart)."""
    units = (bare.shape[1], bare.shape[0])
    whole = np.where(known[..., None], bare, spread(bare, known, 0.3))
    grain = fine - resized(resized(fine, units, Image.BOX), size)        # nothing of it is left at the original's size
    grain = np.clip(grain / max(float(grain.std()), 1e-6), -2.5, 2.5)
    reach = (round(IRON_REACH * size[1] / units[1]) | 1, round(IRON_REACH * size[0] / units[0]) | 1)
    aim = whole
    for _ in range(IRON_ROUNDS):
        smooth = resized(aim, size)
        light = smooth @ LUMA
        low, high = ndi.minimum_filter(light, reach), ndi.maximum_filter(light, reach)
        low, high = ndi.gaussian_filter(low, 2), ndi.gaussian_filter(high, 2)
        span = np.maximum(high - low, 1e-6)
        at = (light - low) / span
        steep = np.clip((at + grain * IRON_ROUGH - 0.5) * 2.4 + 0.5, 0, 1)     # the grain makes a speck's edge uneven, as rust and wear do
        share = np.clip((span - 4) / 8, 0, 1)                      # only a speck has an edge; the even iron keeps its slow tone
        new = light + (low + steep * span - light) * share
        out = smooth * (np.maximum(new, 0) / np.maximum(light, 2))[..., None]
        aim = aim + 0.7 * (whole - resized(out, units, Image.BOX))  # what the edges took from the original's pixels goes back in before the edges are drawn
    base = np.maximum(ndi.gaussian_filter(out @ LUMA, 3), 6)
    return np.maximum(out * (1 + grain * IRON_GRAIN * np.sqrt(base / 45) / base)[..., None], 0)


def rusty_end(opened: np.ndarray, iron: np.ndarray) -> np.ndarray:
    """The strip's last columns (from RUST_FROM): `iron` carried up to one straight edge at RUST, then the original's rust. The slow light and the change of colour across come from the original's
    two columns; the patches are drawn (always the same) and take the original's own colours in the order of their light, so dark and bright rust keep their share."""
    own = opened[:, RUST:, :3]
    rows, width = own.shape[0], SIZE[0] - RUST_FROM
    dice = np.random.default_rng(6005)
    field = np.zeros((SIZE[1], width))
    for down, across, strength in RUST_PATCH:
        wave = ndi.gaussian_filter(dice.normal(size=(SIZE[1] + 40, width + 40)), (down, across))[20:-20, 20:-20]
        field += strength * (wave - wave.mean()) / wave.std()
    field -= ndi.gaussian_filter1d(field.mean(1), RUST_SOFT * KY)[:, None]      # no slow light of its own down the strip
    field /= field.std()
    light = own @ LUMA
    slow = ndi.gaussian_filter1d(light.mean(1)[:FOOT], RUST_SOFT, mode="nearest")
    lift = (slow - slow.mean()) / max(float(light[:FOOT].std()), 1e-6)
    y = (np.arange(SIZE[1]) + 0.5) / KY
    x = (np.arange(RUST_FROM, SIZE[0]) + 0.5) / KX
    out = np.empty((SIZE[1], width, 3))
    # Each column's own colours, sorted by light; the place of a pixel in the drawn field picks the colour.
    drawn = field + 1.1 * np.interp(y, np.arange(FOOT) + 0.5, lift)[:, None]
    shown = (y < FOOT)[:, None] & (x >= RUST)[None]
    order = np.searchsorted(np.sort(drawn[shown]), drawn) / max(int(shown.sum()), 1)
    share = np.clip(x - RUST - 0.5, 0, 1)
    for c in range(3):
        ramps = [np.interp(order, (np.arange(FOOT) + 0.5) / FOOT, ndi.gaussian_filter1d(own[np.argsort(light[:FOOT, k], kind="stable"), k, c], 1.0, mode="nearest")) for k in (0, 1)]
        out[..., c] = ramps[0] * (1 - share) + ramps[1] * share
    # The slow light and colour down the strip (redder in one place, olive in another) are the original's, each at its own height.
    face, soft = y < FOOT, RUST_SOFT * KY
    aim = np.column_stack([np.interp(y, np.arange(FOOT) + 0.5, ndi.gaussian_filter1d(own[:FOOT, :, c].mean(1), RUST_SOFT, mode="nearest")) for c in range(3)])
    drawn_slow = ndi.gaussian_filter1d(out[face][:, x >= RUST].mean(1), soft, axis=0, mode="nearest")
    out[face] *= (aim[face] / np.maximum(drawn_slow, 1.0))[:, None]
    out *= 1 + RUST_GRAIN * np.clip(dice.normal(size=(SIZE[1], width)), -2, 2)[..., None]
    # The rust runs down through the foot, where the original dims it.
    dim = own[FOOT:].mean((1, 2)) / max(float(own[:FOOT].mean()), 1e-6)
    out *= np.where(y < FOOT, 1.0, dim[np.clip(y.astype(int) - FOOT, 0, rows - FOOT - 1)])[:, None, None]
    edge = np.clip((x - RUST) * KX + 0.5, 0, 1)[None, :, None]
    # At the original's size the last iron column and the two rust columns keep the original's mean colour; in the foot only the rust does, the iron's foot stays black.
    first, end = RUST - 1, iron * (1 - edge) + out * edge
    wanted = opened[:, first:, :3]
    whole = np.zeros((SIZE[1], round(10 * KX), 3))                # ten units are a whole number of master px
    column = np.clip(np.floor(x).astype(int) - first, 0, None)
    inside = (x >= first)[None, :, None]
    for _ in range(4):
        whole[:, -width:] = end
        small = resized(whole, (10, UNITS[1]), Image.BOX)[:, first - UNITS[0]:]
        for part, lines in ((slice(0, FOOT), y < FOOT), (slice(FOOT, None), y >= FOOT)):
            gain = wanted[part].mean(0) / np.maximum(small[part].mean(0), 1.0)
            gain[0] = gain[0] if part.start == 0 else 1.0           # under the iron the foot is black and stays so
            end = np.where(lines[:, None, None] & inside, end * gain[column][None], end)
    return end


# ---- the curves

def edge_line(points, tip: tuple[float, float], left: bool) -> np.ndarray:
    """The iron's edge as a polyline, units: a quarter of an ellipse through the read points, then straight up from the tip."""
    y, x = np.array([p[0] for p in points]), np.array([p[1] for p in points])
    sign = -1 if left else 1

    def at(p, t):
        cx, cy, a, b, n = p
        return cx + sign * a * np.abs(np.cos(t)) ** (2 / n), cy - b * np.abs(np.sin(t)) ** (2 / n)

    t = np.linspace(0, np.pi / 2, 400)

    def miss(p):
        px, py = at(p, t)
        return np.min(np.hypot(x[:, None] - px, y[:, None] - py), axis=1)

    fit = least_squares(miss, (tip[0], 41.0, abs(tip[0] - x[0]), 41 - tip[1], 2.0), bounds=((tip[0] - 6, 36, 20, 25, 1.6), (tip[0] + 6, 50, 60, 60, 2.8)))
    if np.max(miss(fit.x)) > 0.9:
        raise StripError(f"the curve misses the original's edge by {np.max(miss(fit.x)):.2f} units")
    px, py = at(fit.x, t)
    keep = (px < tip[0] - 0.8) if left else (px > tip[0] + 0.8)
    # The ellipse gives the shape; what the read points stand off it, softly along the curve, is added.
    order = np.argsort([np.hypot(x[i] - px, y[i] - py).argmin() for i in range(len(x))])
    where = np.array([np.hypot(x[i] - px, y[i] - py).argmin() for i in order])
    off = np.array([(x[i] - px[k], y[i] - py[k]) for i, k in zip(order, where)])
    k = np.arange(len(t))
    w = np.exp(-0.5 * ((k[:, None] - where) / 22.0) ** 2) + 1e-9
    shift = (w @ off) / w.sum(1, keepdims=True)
    line = np.column_stack((px, py))[keep] + shift[keep]
    line = np.vstack(([line[0, 0], 60.0], line, tip, (tip[0], -8.0)))
    steps = np.concatenate(([0], np.cumsum(np.hypot(*np.diff(line, axis=0).T))))
    s = np.arange(0, steps[-1], 0.1)
    return np.column_stack((np.interp(s, steps, line[:, 0]), np.interp(s, steps, line[:, 1])))


def along(line: np.ndarray, x: np.ndarray, y: np.ndarray, left: bool) -> tuple[np.ndarray, np.ndarray]:
    """(place along the line, signed distance from it: wood positive), units."""
    s, d = np.empty(x.shape), np.empty(x.shape)
    flat_x, flat_y = x.ravel(), y.ravel()
    for i in range(0, flat_x.size, 4000):
        gap = np.hypot(flat_x[i:i + 4000, None] - line[:, 0], flat_y[i:i + 4000, None] - line[:, 1])
        s.ravel()[i:i + 4000], d.ravel()[i:i + 4000] = gap.argmin(1) * 0.1, gap.min(1)
    edge = np.interp(y, line[::-1, 1], line[::-1, 0])     # the line runs upward without turning back
    return s, np.where((x > edge) if left else (x < edge), d, -d)


def curve_colours(original: np.ndarray, usable: np.ndarray, line: np.ndarray, left: bool, x: np.ndarray, y: np.ndarray, soft=(1.5, 0.30)) -> tuple[np.ndarray, np.ndarray]:
    """The original's colours read along the line at the given master points, and those points' distance from the line."""
    x0, x1 = int(line[:, 0].min()) - 8, int(line[:, 0].max()) + 9
    gy, gx = np.mgrid[0:FOOT, x0:x1]
    s0, d0 = along(line, gx + 0.5, gy + 0.5, left)
    near = usable[:FOOT, x0:x1] & (np.abs(d0) < 8)
    s0, d0, colour = s0[near], d0[near], original[:FOOT, x0:x1][near]
    s, d = along(line, x, y, left)
    out = np.zeros((*x.shape, 3))
    flat = out.reshape(-1, 3)
    for i in range(0, s.size, 2000):
        w = np.exp(-0.5 * ((s.ravel()[i:i + 2000, None] - s0) / soft[0]) ** 2 - 0.5 * ((d.ravel()[i:i + 2000, None] - d0) / soft[1]) ** 2) + 1e-30
        flat[i:i + 2000] = (w @ colour) / w.sum(1, keepdims=True)
    return out, d


# ---- the slots

def crisp(profile: np.ndarray, scale: float, count: int, start: float) -> np.ndarray:
    """A profile of the original's pixels at master pixels: each keeps its width, with a step of about one master pixel between two."""
    at = (np.arange(count) + 0.5) / scale + start - 0.5
    low = np.clip(np.floor(at).astype(int), 0, len(profile) - 1)
    high = np.clip(low + 1, 0, len(profile) - 1)
    share = np.clip((at - np.floor(at) - 0.5) * scale / 1.6 + 0.5, 0, 1)[:, None]
    return profile[low] * (1 - share) + profile[high] * share


def slot_light(opened: np.ndarray, plugged: np.ndarray, slot: int) -> tuple[np.ndarray, tuple[int, int]]:
    """The light of an open slot and its rim over the plank under it (a gain per channel), at the master's size, and its corner there."""
    x0, y0, n = SLOT_X + SLOT_STEP * slot - RIM, SLOT_Y - RIM, SLOT + 2 * RIM
    a = opened[y0:y0 + n, x0:x0 + n]
    b = spread(plugged, np.ones(plugged.shape[:2], bool), 1.2)[y0:y0 + n, x0:x0 + n]
    middle = slice(RIM + 7, n - RIM - 7)
    face = np.median((a[middle, middle].sum((0, 1)) / b[middle, middle].sum((0, 1))))
    side = a[middle].mean(0) / b[middle].mean(0) / face                         # across: a value per column
    down = a[:, middle].mean(1) / b[:, middle].mean(1) / face                   # and per row
    own = a / b / face
    for k in (*range(RIM - 1), *range(RIM + SLOT + 2, n)):                      # beyond the shadow line and the lip the plank is untouched
        side[k] = down[k] = own[k] = own[:, k] = 1
    k = np.arange(n)
    deep = np.clip((np.minimum(k - RIM, RIM + SLOT - 1 - k) - 3) / 3, 0, 1)[:, None]    # away from the sides only the slow shadow: a column's own grain would stand as a line down the slot
    for profile in (side, down):
        face_ = profile[RIM:RIM + SLOT]
        slow = profile.copy()
        slow[RIM:RIM + SLOT] = ndi.gaussian_filter1d(face_, 3.5, axis=0, mode="nearest")
        profile[:] = profile * (1 - deep) + slow * deep
    for lip in (side, down):
        edge = lip[RIM + SLOT + 1:RIM + SLOT + 2]
        edge[:] = np.where(edge > 1, 1 + (edge - 1) * LIP, edge)
    left, top = round(x0 * KX), round(y0 * KY)
    w, h = round((x0 + n) * KX) - left, round((y0 + n) * KY) - top
    side_m, down_m = crisp(side, KX, w, left / KX - x0), crisp(down, KY, h, top / KY - y0)
    ys, xs = (np.arange(h) + 0.5 + top) / KY - y0, (np.arange(w) + 0.5 + left) / KX - x0
    # Each profile holds beside its own side only; where two sides meet the original's own pixels are read, not the product of two lines.
    def lit(v, a0, a1):
        return np.clip((v - a0) * 3.6 + 0.5, 0, 1) * np.clip((a1 - v) * 3.6 + 0.5, 0, 1)

    near, far = RIM + 3, n - RIM - 3
    gain = (1 + (side_m[None] - 1) * lit(ys, near, far)[:, None, None]) * (1 + (down_m[:, None] - 1) * lit(xs, near, far)[None, :, None])
    pixels = crisp(crisp(own.reshape(n, -1), KY, h, top / KY - y0).reshape(h, n, 3).transpose(1, 0, 2).reshape(n, -1), KX, w, left / KX - x0).reshape(w, h, 3).transpose(1, 0, 2)
    corner = ((1 - lit(ys, near, far))[:, None] * (1 - lit(xs, near, far))[None])[..., None]
    gain = gain * (1 - corner) + pixels * corner
    end = n - 1.05                                                              # the plug covers all but the last unit: no light of the lip stands beside it
    rim = (lit(ys, 0.6, end)[:, None] * lit(xs, 0.6, end)[None])[..., None]
    gain = 1 + (gain - 1) * rim
    inside = (lit(ys, RIM, n - RIM)[:, None] * lit(xs, RIM, n - RIM)[None])[..., None]
    return gain * (1 + (face - 1) * inside), (left, top)


# ---- the strip

def original_strip(frames: Path) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """(art 185 RGBA, with the open slots, with the plugs), units."""
    def art(number: int) -> Image.Image:
        found = sorted(frames.glob(f"{number}-*/f0.png"))
        if not found:
            raise StripError(f"no frame of art {number} in {frames}")
        return Image.open(found[0]).convert("RGBA")

    strip = art(185)
    if strip.size != UNITS:
        raise StripError(f"art 185 is {strip.size}, not {UNITS}")
    opened = Image.new("RGBA", UNITS, (0, 0, 0, 255))
    opened.alpha_composite(strip)
    for i in range(5):
        opened.alpha_composite(art(188 + i), (SLOT_X + SLOT_STEP * i, SLOT_Y))
    plugged = opened.copy()
    for i in range(5):
        plugged.alpha_composite(art(628 + i), (SLOT_X + SLOT_STEP * i - 1, SLOT_Y - 1))
    return tuple(np.asarray(v).astype(float) for v in (strip, opened, plugged))


def fine_wood(path: Path) -> np.ndarray:
    """The drawn wood's fibre alone, drawn out along the strip: the original's plank runs straighter."""
    image = Image.open(path).convert("RGB")
    drawn = np.asarray(image.resize((round(SIZE[0] * STRETCH), 1440), Image.LANCZOS), float)[600:600 + SIZE[1], :SIZE[0]] @ LUMA
    return drawn - ndi.gaussian_filter(drawn, (5.0, 10.0))


def fine_iron(plate: np.ndarray) -> np.ndarray:
    """The grain of the iron there is, from a piece of it without a part or an opening, laid over the strip in mirrored tiles; what a part lies under is `even_grain` of it."""
    light = plate[..., :3] @ LUMA
    solid = ndi.minimum_filter((plate[..., 3] > 250).astype(int), 5) > 0
    grain = np.where(solid, light - ndi.gaussian_filter(light, 2.2), 0)
    columns = np.flatnonzero(solid[20:130].all(0))
    runs = np.split(columns, np.flatnonzero(np.diff(columns) > 1) + 1)
    run = max(runs, key=len)
    if len(run) < 24:
        raise StripError("the iron plate has no whole piece to take the grain from")
    tile = grain[20:130, run[0]:run[-1] + 1]
    tile = np.clip(tile, -3 * tile.std(), 3 * tile.std())
    tile = np.hstack((tile, tile[:, ::-1]))
    tile = np.vstack((tile, tile[::-1]))
    return np.tile(tile, (SIZE[1] // tile.shape[0] + 1, SIZE[0] // tile.shape[1] + 1))[:SIZE[1], :SIZE[0]]


def even_grain(fine: np.ndarray, shape: tuple[int, int]) -> np.ndarray:
    """A grain with the look of `fine` and no repeat: `fine` is laid in mirrored tiles, which show as rosettes on a calm plate, so only the strength of its waves is kept and their places are drawn anew (always the same)."""
    whole = np.tile(fine, (-(-shape[0] // fine.shape[0]), -(-shape[1] // fine.shape[1])))[:shape[0], :shape[1]]
    strength = ndi.gaussian_filter(np.abs(np.fft.fft2(whole)) ** 2, 6, mode="wrap") ** 0.5      # without the peaks of the tiles' period
    grain = np.fft.ifft2(np.fft.fft2(np.random.default_rng(5980).normal(size=shape)) * strength).real
    return grain / grain.std() * whole.std()


def under_parts(image: np.ndarray, known: np.ndarray, wanted: np.ndarray, reach: int = 3) -> np.ndarray:
    """The original with the iron carried on under the parts: each unknown pixel, from the edge inward, takes the known one whose surround fits best (Efros and Leung)."""
    dice = np.random.default_rng(3189)
    out, done = np.where(known[..., None], image, 0), known.copy()
    side = 2 * reach + 1
    whole = ndi.minimum_filter(known.astype(int), side, mode="constant") > 0
    ys, xs = np.nonzero(whole)
    if len(ys) < 50:
        raise StripError("too little clean iron to carry on")
    window = np.lib.stride_tricks.sliding_window_view(out, (side, side), axis=(0, 1))[ys - reach, xs - reach].transpose(0, 2, 3, 1)
    near = np.exp(-0.5 * (np.hypot(*np.mgrid[-reach:reach + 1, -reach:reach + 1]) / 1.6) ** 2)
    full = np.pad(out, ((reach, reach), (reach, reach), (0, 0)))
    mark = np.pad(done, reach)
    todo = wanted & ~known
    while todo.any():
        count = ndi.uniform_filter(done.astype(float), side, mode="constant")
        front = np.argwhere(todo & (ndi.maximum_filter(done.astype(int), 3) > 0))
        if not len(front):
            raise StripError("the iron under a part touches no clean iron")
        for y, x in front[np.argsort(-count[tuple(front.T)], kind="stable")]:
            there = mark[y:y + side, x:x + side] * near
            miss = (((window - full[y:y + side, x:x + side]) ** 2).sum(-1) * there).sum((1, 2)) / there.sum()
            miss += 6.0 * np.abs(ys - y) / 10                          # the light falls from the top: rows near this one first
            best = np.flatnonzero(miss <= miss.min() * 1.15 + 1.0)       # any of the near-best ones, so that no flat patch grows
            k = best[dice.integers(len(best))]
            out[y, x] = full[y + reach, x + reach] = image[ys[k], xs[k]]
            done[y, x] = mark[y + reach, x + reach] = True
            todo[y, x] = False
    return out


def strip_plane(strip: np.ndarray, opened: np.ndarray, plugged: np.ndarray, wood_fine: np.ndarray, iron_fine: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray, dict]:
    """(the strip with open slots, the same with the plugs, the iron's cover 0..1, numbers) at the master's size."""
    lines = {"left": edge_line(LEFT_EDGE, TIPS["left"], True), "right": edge_line(RIGHT_EDGE, TIPS["right"], False)}
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]]
    my, mx = np.mgrid[0:SIZE[1], 0:SIZE[0]]
    ux, uy = (mx + 0.5) / KX, (my + 0.5) / KY

    def sides(x, y):
        cut = {"left": np.interp(y, lines["left"][::-1, 1], lines["left"][::-1, 0]), "right": np.interp(y, lines["right"][::-1, 1], lines["right"][::-1, 0])}
        return x - cut["left"], cut["right"] - x

    a, b = sides(gx + 0.5, gy + 0.5)
    inner = np.minimum(a, b)                                       # units into the wood
    rows = gy < FOOT
    wood_known, iron_known = rows & (inner > 5.5), rows & (inner < -2.6)
    corner = (gy < 9) & ((np.abs(gx - 266) < 9) | (np.abs(gx - 530) < 9))
    wood_known &= ~corner
    for x0, y0, x1, y1 in PARTS:
        iron_known &= ~((gx + 0.5 > x0) & (gx + 0.5 < x1) & (gy + 0.5 > y0) & (gy + 0.5 < y1))
    iron_known |= rows & (gx >= 152) & (gx < 154) & (gy > 5)

    wood = enlarge(plugged[..., :3], wood_known, wood_fine, (0.72, 1.08), 0.55)
    metal = np.zeros_like(opened[..., :3])
    for half in (gx < 400, gx >= 400):
        part = under_parts(opened[..., :3], iron_known & half, rows & (inner < -1.2) & half)
        metal[half] = part[half]
    iron = sharp_iron(metal, rows & (inner < -1.2), iron_fine)
    unrusted = metal.copy()
    unrusted[:, RUST:] = metal[:, RUST - 1:2 * RUST - UNITS[0] - 1:-1]      # the iron before the rust, mirrored under it: no speck's edge is drawn against the rust
    end = sharp_iron(unrusted, rows & (inner < -1.2), iron_fine)[:, RUST_FROM:]

    x0, y0, x1, y1 = BUTTONS
    dark = np.clip((ux - x0) * KX + 0.5, 0, 1) * np.clip((x1 - ux) * KX + 0.5, 0, 1) * np.clip((uy - y0) * KY + 0.5, 0, 1) * np.clip((y1 - uy) * KY + 0.5, 0, 1)
    iron = iron * (1 - dark[..., None]) + np.array(BUTTONS_DARK) * dark[..., None]

    a, b = sides(ux, uy)
    cover = np.clip(0.5 - np.minimum(a, b) * KX, 0, 1)             # the iron, one master pixel soft
    plane = wood * (1 - cover[..., None]) + iron * cover[..., None]
    usable = np.ones(UNITS[::-1], bool)
    for x0, y0, x1, y1 in ((235, 0, 244, 9), (217, 29, 227, 39), (552, 0, 562, 9), (569, 29, 579, 39)):
        usable[max(0, int(y0)):int(y1), int(x0):int(x1)] = False
    fits = {}
    for name, line in lines.items():
        x0, x1 = round((line[:, 0].min() - 7) * KX), round((line[:, 0].max() + 7) * KX)
        colours, d = curve_colours(plugged[..., :3], usable, line, name == "left", ux[:, x0:x1], uy[:, x0:x1])
        share = np.clip((d - BAND[0]) / 1.4, 0, 1) * np.clip((BAND[1] - d) / 2.4, 0, 1)
        part = plane[:, x0:x1]
        grain = part / np.maximum(np.dstack([ndi.gaussian_filter(part[..., c], 4) for c in range(3)]), 4)
        part[:] = part * (1 - share[..., None]) + colours * (1 + (grain - 1) * 0.8) * share[..., None]
        # The iron's end stands square to the strip in the original: its own pixels, each kept whole, not the line's rounded corner.
        cx, cy = TIPS[name]
        u0, u1, v1 = int(cx) - 4, int(cx) + 6, int(cy) + 4
        left, right, low = round(u0 * KX), round(u1 * KX), round(v1 * KY)
        own = plugged[:v1, u0:u1, :3]
        whole = crisp(crisp(own.reshape(v1, -1), KY, low, 0).reshape(low, u1 - u0, 3).transpose(1, 0, 2).reshape(u1 - u0, -1), KX, right - left, left / KX - u0).reshape(right - left, low, 3).transpose(1, 0, 2)
        # Only the iron and its black: the wood beside the end stays the enlarged plank.
        px, py = ux[:low, left:right], uy[:low, left:right]
        out, into = (cx + 2 - px, px - u0) if name == "left" else (px - cx, u1 - px)
        near = np.clip(out * KX + 0.5, 0, 1) * np.clip((into - 0.6) / 1.6, 0, 1) * np.clip((cy + 1.4 - py) * 1.6, 0, 1)
        plane[:low, left:right] = plane[:low, left:right] * (1 - near[..., None]) + whole * near[..., None]
        fits[name] = [round(float(v), 2) for v in (line[:, 0].min(), line[:, 0].max())]

    # What the lines and the plank leave out where a curve ends (the shadow beside the left end, the slow start of the right bevel): the original's own slow light.
    for x0, y0, x1, y1, soft in SLOW:
        ratio = np.dstack([ndi.gaussian_filter(plugged[:FOOT, :, c], soft) / np.maximum(ndi.gaussian_filter(resized(plane, UNITS, Image.BOX)[:FOOT, :, c], soft), 2) for c in range(3)]).clip(0.4, 1.5)
        ratio = resized(np.vstack((ratio, np.repeat(ratio[-1:], UNITS[1] - FOOT, axis=0))))
        share = np.clip((ux - x0) / 1.2, 0, 1) * np.clip((x1 - ux) / 2.5, 0, 1) * np.clip((uy - y0) / 1.5 + (y0 <= 0), 0, 1) * np.clip((y1 - uy) / 2.5, 0, 1)
        plane *= 1 + (ratio - 1) * share[..., None]

    # The foot: its own two rows, sharp above, black under the iron and the dark brown of the original under the wood.
    dark = [np.median(opened[y, 330:500, :3], axis=0) for y in (FOOT, FOOT + 1)]
    foot = np.array(dark)[np.clip(uy.astype(int) - FOOT, 0, 1)] * (1 - np.clip(0.5 - np.minimum(a, b + FOOT_RIGHT) * KX, 0, 1))[..., None]
    foot *= np.clip((a - 0.5) / 4.0, 0, 1)[..., None]             # the left curve's black line runs down through the foot
    fibre = wood_fine / max(float(wood_fine.std()), 1e-6) * 1.5
    foot = foot * (1 + fibre / 25)[..., None]
    below = np.clip((uy - FOOT) * KY / 1.6 + 0.5, 0, 1)[..., None]
    shut = plane * (1 - below) + foot * below
    end = rusty_end(opened, end * (1 - below[:, RUST_FROM:]) + foot[:, RUST_FROM:] * below[:, RUST_FROM:])
    shut[:, RUST_FROM:] = end
    open_ = plane.copy()
    for slot in range(5):
        light, (left, top) = slot_light(opened[..., :3], plugged[..., :3], slot)
        h = min(light.shape[0], SIZE[1] - top)
        open_[top:top + h, left:left + light.shape[1]] *= light[:h]
    open_ = open_ * (1 - below) + foot * below
    open_[:, RUST_FROM:] = end
    return np.clip(open_, 0, 255), np.clip(shut, 0, 255), cover, fits


def rgba(path: Path, size: tuple[int, int]) -> np.ndarray:
    if not path.is_file():
        raise StripError(f"no {path}")
    image = Image.open(path).convert("RGBA")
    if image.size != size:
        raise StripError(f"{path.name} is {image.size}, {size} is needed")
    return np.asarray(image).astype(float)


def at_layer_scale(picture: np.ndarray) -> np.ndarray:
    """A cut of the strip at a hardware layer's vertical scale, so that it falls on the board under it; its last channel (the cover) ends with the strip."""
    y = (np.arange(SIZE[1]) + 0.5) / PLATE_KY
    at = np.clip(y * KY - 0.5, 0, SIZE[1] - 1)
    low = np.floor(at).astype(int)
    share = (at - low)[:, None, None]
    out = picture[low] * (1 - share) + picture[np.minimum(low + 1, SIZE[1] - 1)] * share
    out[..., -1] *= np.clip((UNITS[1] - y) * PLATE_KY + 0.5, 0, 1)[:, None]
    return out


def build(local_root: Path, masters: Path, out: Path) -> dict:
    drawn = local_root / WOOD
    iron = local_root / IRON
    for source, digest in ((drawn, WOOD_SHA), (iron, IRON_SHA)):
        if not source.is_file() or sha256(source) != digest:
            raise StripError(f"{source} is not the picture this rule was measured on")
    strip, opened, plugged = original_strip(local_root / "census" / "frames")
    board = rgba(masters / "board.inttop.png", SIZE)
    plates = {side: rgba(masters / f"hardware.hud_plate_{side}.png", (PLATE_W, SIZE[1])) for side in ("left", "right")}
    open_, shut, cover, fits = strip_plane(strip, opened, plugged, fine_wood(drawn), even_grain(fine_iron(rgba(iron, (PLATE_W, SIZE[1]))), SIZE[::-1]))
    out.mkdir(parents=True, exist_ok=True)
    files = {}

    def save(name: str, colour: np.ndarray, alpha: np.ndarray) -> None:
        picture = np.dstack((np.rint(colour), np.rint(alpha))).clip(0, 255).astype(np.uint8)
        picture[picture[..., 3] == 0] = 0
        Image.fromarray(picture, "RGBA").save(out / f"{name}.png")
        files[name] = sha256(out / f"{name}.png")

    alpha = board[..., 3].copy()
    alpha[:, round((SLOT_X - RIM) * KX):round((SLOT_X + 4 * SLOT_STEP + SLOT + RIM) * KX)] = 255      # the plank runs on under the five slots, so no gap shows round a slot's picture
    save("board.inttop", open_, alpha)
    for side, x in PLATE_X.items():
        hole = plates[side][..., 3]
        columns = np.clip(np.arange(x, x + PLATE_W), 0, SIZE[0] - 1)        # the right plate's box reaches a few px beyond the strip
        # The plate's own openings, and the new curve in place of its old outer edge.
        own = np.arange(PLATE_W) < OPENINGS if side == "left" else np.arange(PLATE_W) >= PLATE_W - OPENINGS
        iron_ = at_layer_scale(np.dstack((open_[:, columns], cover[:, columns])))
        save(f"hardware.hud_plate_{side}", iron_[..., :3], np.minimum(np.where(own[None], hole, 255), 255 * iron_[..., 3]))
    for i in range(5):
        for name, plane, corner, size in (("splslt", open_, (SLOT_X + SLOT_STEP * i, SLOT_Y), 114), ("sp_plugged", shut, (SLOT_X + SLOT_STEP * i - 1, SLOT_Y - 1), 126)):
            units = 32 if name == "splslt" else 35
            x0, y0 = corner[0] * KX, corner[1] * KY
            cut = Image.fromarray(plane.clip(0, 255).astype(np.uint8)).resize((size, size), Image.BICUBIC, box=(x0, y0, x0 + units * KX, y0 + units * KY))
            save(f"hardware.{name}{i + 1}", np.asarray(cut, float), np.full((size, size), 255.0))
    record = {"tool": "top_strip_build.py", "curves": fits, "files": files}
    (out / "top_strip.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    return record


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--masters", type=Path, default=None, help="the board and plates whose openings are kept (default <local root>/masters)")
    args = parser.parse_args(argv)
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    record = build(args.local_root, args.masters or args.local_root / "masters", args.out)
    print(f"TOP STRIP {len(record['files'])} parts in {args.out}, curves {record['curves']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
