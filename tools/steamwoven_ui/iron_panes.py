"""ARC-UI-5980: two iron panes of the bottom strip's message window rebuilt from the original's own pictures, by rule, nothing generated.

    PY -B tools/steamwoven_ui/iron_panes.py --out DIR [--local-root DIR]          # PY: the private venv of schematic.py (numpy, scipy, Pillow)

Writes `hardware.privmes_window` (art 642, the private message window, 1476 x 384 px), `hardware.multimove_base` (art 298, the quantity pane, 1500 x 402 px) and `multimove_base-f000` (1664 x 448 px, the quantity pane for the HD
pack: the game draws that one). The measure is the original:

- the brass frame of 642 is the rule of `message_frame_build.py` (ARC-UI-5834) with this window's narrower field: the two arts share the frame, its light and its wear;
- the iron of both keeps the original's figure and its cold tone with clear specks and a fine grain (`top_strip_build.sharp_iron`), the bright worn place at the lower right too;
- lines (the plate's lit lip, the sunk window, the counter's brass) stand on the original's units, dark at the upper left and light at the lower right where they go into the iron;
- rings and domes are read as samples about the fitted centre, so they are round; the shadow they throw goes to the lower right (SWI-KIT-8);
- the plus and the minus of the counter belong to `olive_plate.py` (#5981): their two rectangles are carried over from the archived master of before, and the game lays their plates over them.

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import brass  # noqa: E402
import message_frame_build as mf  # noqa: E402
import top_strip_build as ts  # noqa: E402

PRIVATE, QUANTITY, PACK = "hardware.privmes_window", "hardware.multimove_base", "multimove_base-f000"
ARTS = {PRIVATE: ("642-*/f0.png", (410, 107)), QUANTITY: ("298-*/f0.png", (416, 112))}
SIZES = {PRIVATE: (1476, 384), QUANTITY: (1500, 402), PACK: (1664, 448)}
BEFORE = "archive/ARC-UI-3278/master/hardware.multimove_base-4bbc6ea5.png"     # the plus and the minus come from here
BLACK = np.array([4.0, 0.0, 8.0])

# art 642, units
OUTER, FIELD, END = (5.0, 3.0, 373.0, 104.0), (10.0, 8.0, 368.0, 99.0), 409.0
BLUE, BLUE_TONE = (95.0, 74.0, 363.0, 93.0), np.array([2.0, 0.0, 116.0])     # the typing line, an even fill in the original too

# art 298, units
PLATE = (3, 2, 411, 108)                                # the iron with its lip; round it the strip's black seam
LIP_TOP, LIP_LEFT, LIP_RIGHT, LIP_LOW = 3, 2, 2, 1      # units: the lit upper and left edge, the thin right one, the dark foot
WINDOW, SUNK = (71, 43, 155, 90), 2                     # the sunk window with its edge, and that edge's width
COUNTER, COUNTER_IN = (205, 54, 282, 78), (208, 56, 280, 76)
BUTTONS = (282, 54, 297, 78)                            # the plus and the minus with their thin brass
FACES = (((283, 55, 296, 65), (282.3, 55.1, 295.4, 64.9)), ((283, 66, 296, 77), (282.3, 66.4, 295.4, 76.6)))     # each plate's place in the original and in the master of before
DRUM, LIGHT_LINE, GAP = 12, 1, 1                        # units: one drum of the six, its light left line and the dark gap at its right


class Round:
    """A round button: its middle and the edges of dome and brass, units; `sign` is what its dome carries."""
    def __init__(self, x: float, y: float, dome: float, outer: float, sign: str = ""):
        self.x, self.y, self.dome, self.outer, self.sign = x, y, dome, outer, sign


ROUNDS = {PRIVATE: (Round(391.55, 28.35, 10.9, 12.9, "cross"),),
          QUANTITY: (Round(179.55, 67.4, 10.9, 12.9, "arrow"), Round(365.65, 31.2, 18.1, 20.4), Round(365.65, 82.2, 18.1, 20.4))}
ARROW = ((175.0, 65.0), (181.0, 65.0), (181.0, 63.0), (186.0, 67.5), (181.0, 72.0), (181.0, 71.0), (175.0, 71.0))      # units
SHADOW_AT, SHADOW_SOFT, SHADOW_DEEP, SHADOW_REACH = (1.5, 1.8), 1.1, 0.72, 5.0     # units, share: the shadow under a ring; the iron within its reach is carried over from outside
PEAK = 0.45                                             # the share given back to a dome's narrow highlight (top_round_build.py)
RING_WEAR = 1.0                                         # of the common wear on the rings and the counter
RING_PEAK = {True: 0.08, False: 0.27}                   # likewise to the ring's lit places; a small ring (with a sign) loses less
RING_GRAIN = 0.05                                       # a fine worked surface, else the smooth light looks like plastic
CALM, SPECK = 1.2, (5.0, 14.0)                          # units; levels: the original's dither goes, a speck stronger than the second stays whole
STEP = 0.32                                             # units: from one line of the original to the next
SS = 3


class PaneError(RuntimeError):
    pass


def original(local_root: Path, part: str) -> np.ndarray:
    pattern, units = ARTS[part]
    found = sorted((local_root / "census" / "frames").glob(pattern))
    if not found:
        raise PaneError(f"no frame {pattern} in {local_root / 'census' / 'frames'}")
    image = Image.open(found[0]).convert("RGBA")
    if image.size != units:
        raise PaneError(f"{found[0].parent.name} is {image.size}, not {units}")
    return np.asarray(image).astype(float)


def grid(size: tuple[int, int], units: tuple[int, int], fine: int = 1) -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.mgrid[:size[1] * fine, :size[0] * fine]
    return (xs + 0.5) * units[0] / (size[0] * fine), (ys + 0.5) * units[1] / (size[1] * fine)


def box(x: np.ndarray, y: np.ndarray, at: tuple, k: float) -> np.ndarray:
    """The cover of a rectangle, a pixel wide ramp at its edges."""
    return np.clip(np.minimum.reduce([x - at[0], at[2] - x, y - at[1], at[3] - y]) * k + 0.5, 0, 1)


def over(under: np.ndarray, colour: np.ndarray, cover: np.ndarray) -> np.ndarray:
    return under * (1 - cover[..., None]) + colour * cover[..., None]


def line(strip: np.ndarray, across: np.ndarray, along: np.ndarray, soft: float) -> np.ndarray:
    """Lines beside each other, (count, length, 3): each keeps its unit, its light changes slowly along it."""
    return mf.moulding(np.dstack([ndi.gaussian_filter1d(strip[..., c], soft, axis=1, mode="nearest") for c in range(3)]), across, along)


def samples(art: np.ndarray, at: Round, lo: float, hi: float, usable: np.ndarray, across: float, along: float, radius: np.ndarray, angle: np.ndarray) -> np.ndarray:
    """The colour at each (radius, angle) about the button's middle: the mean of the original's pixels near it, narrow along the radius and wide along the arc, so its pixel steps go and its light stays."""
    gy, gx = np.mgrid[:art.shape[0], :art.shape[1]] + 0.5
    r, a = np.hypot(gx - at.x, gy - at.y), np.arctan2(gy - at.y, gx - at.x)
    use = (r >= lo) & (r <= hi) & usable
    r, a, colour = r[use], a[use], art[use][:, :3]
    rows, columns = np.arange(lo, hi + 0.1, 0.1), np.arange(360) * np.pi / 180
    q, t = np.repeat(rows, 360)[:, None], np.tile(columns, len(rows))[:, None]
    turn = np.abs((t - a + np.pi) % (2 * np.pi) - np.pi) * np.sqrt(np.maximum(q * r, 0))
    weight = np.exp(-((q - r) / across) ** 2 / 2 - (turn / along) ** 2 / 2) + 1e-30
    table = (weight @ colour / weight.sum(1, keepdims=True)).reshape(len(rows), 360, 3)
    where = [(np.clip(radius, lo, hi) - lo) / 0.1, np.degrees(angle) % 360]
    table = np.concatenate((table, table[:, :1]), 1)
    return np.stack([ndi.map_coordinates(table[..., c], where, order=1, mode="nearest") for c in range(3)], -1)


def red(art: np.ndarray) -> np.ndarray:
    return (art[..., 0] > 60) & (art[..., 0] > 3 * art[..., 1]) & (art[..., 0] > 3 * art[..., 2])


def sign_cover(art: np.ndarray, at: Round, size: tuple[int, int], x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The red sign: the arrow is drawn on its corners, the cross follows the original's outline with its pixel steps smoothed off."""
    units = (art.shape[1], art.shape[0])
    if at.sign == "arrow":
        big = Image.new("L", (size[0] * SS, size[1] * SS))
        ImageDraw.Draw(big).polygon([(px * size[0] * SS / units[0], py * size[1] * SS / units[1]) for px, py in ARROW], fill=255)
        return np.asarray(big.resize(size, Image.BOX)).astype(float) / 255
    mask = (red(art) & (np.hypot(np.arange(units[0]) + 0.5 - at.x, np.arange(units[1])[:, None] + 0.5 - at.y) < at.dome)).astype(float)
    soft = ndi.map_coordinates(ndi.gaussian_filter(mask, 0.55), [y - 0.5, x - 0.5], order=3, mode="nearest")
    return np.clip((soft - 0.5) * 1.6 * size[0] / units[0] + 0.5, 0, 1)


def shadow(iron: np.ndarray, rounds: tuple[Round, ...], x: np.ndarray, y: np.ndarray, k: float) -> np.ndarray:
    """The soft short shadow of the rings on the iron, to the lower right."""
    for at in rounds:
        far = np.hypot(x - at.x - SHADOW_AT[0], y - at.y - SHADOW_AT[1])
        shade = SHADOW_DEEP * np.clip((at.outer - far) / (2 * SHADOW_SOFT) + 0.5, 0, 1)
        iron = over(iron, BLACK[None, None], ndi.gaussian_filter(shade, 0.4 * k))
    return iron


def button(picture: np.ndarray, art: np.ndarray, at: Round, x: np.ndarray, y: np.ndarray, size: tuple[int, int], grain: np.ndarray) -> np.ndarray:
    """Ring, dome and sign laid on the iron."""
    k = size[0] / art.shape[1]
    radius, angle = np.hypot(x - at.x, y - at.y), np.arctan2(y - at.y, x - at.x)
    near = radius < at.outer + 1
    rows, columns = np.flatnonzero(near.any(1)), np.flatnonzero(near.any(0))
    cut = np.s_[rows[0]:rows[-1] + 1, columns[0]:columns[-1] + 1]
    radius, angle, view = radius[cut], angle[cut], picture[cut]
    marks = red(art)
    ring = samples(art, at, at.dome - 0.4, at.outer - 0.35, ~marks, 0.26, 0.9, radius, angle)
    light = ring.max(2, keepdims=True)
    ring = np.minimum(ring * (1 + RING_PEAK[bool(at.sign)] * np.clip((light / light.max() - 0.55) / 0.45, 0, 1)), 255)
    cover = np.clip((at.outer - radius) * k + 0.5, 0, 1)
    ring = brass.worn(ring * (1 + RING_GRAIN * grain[cut])[..., None], cover * np.clip((radius - at.dome) * k + 0.5, 0, 1), strength=RING_WEAR, edge=0.0)
    face = samples(art, at, 0.0, at.dome - 0.3, ~ndi.binary_dilation(marks), 0.34, 0.55, radius, angle)
    light = face.max(2, keepdims=True)
    bright = np.clip((light / light.max() - 0.2) / 0.25, 0, 1)        # the highlight keeps its shape; the dark ball round it is one calm surface
    face = face * bright + samples(art, at, 0.0, at.dome - 0.3, ~ndi.binary_dilation(marks), 0.6, 2.0, radius, angle) * (1 - bright)
    face = face * (1 + PEAK * np.clip((light / light.max() - 0.35) / 0.5, 0, 1)) * (1 + 0.02 * grain[cut])[..., None]
    view = over(over(view, ring, cover), face, np.clip((at.dome - radius) * k + 0.5, 0, 1))
    if at.sign:
        tone = art[marks & (np.hypot(np.arange(art.shape[1]) + 0.5 - at.x, np.arange(art.shape[0])[:, None] + 0.5 - at.y) < at.dome)][:, :3]
        view = over(view, np.median(tone, 0) * (1 + 0.05 * grain[cut])[..., None], sign_cover(art, at, size, x, y)[cut])
    picture[cut] = view
    return picture


def known_iron(art: np.ndarray, rounds: tuple[Round, ...], solid: np.ndarray) -> np.ndarray:
    """The original's pixels that are bare iron: `solid` without the buttons and the shadows beside them."""
    gy, gx = np.mgrid[:art.shape[0], :art.shape[1]] + 0.5
    for at in rounds:
        solid = solid & (np.hypot(gx - at.x, gy - at.y) > at.outer + 0.4) & (np.hypot(gx - at.x - SHADOW_AT[0], gy - at.y - SHADOW_AT[1]) > at.outer + SHADOW_REACH - 3)
    return solid


def carried(art: np.ndarray, known: np.ndarray, wanted: np.ndarray, from_x: int, from_y: int) -> np.ndarray:
    """The art with `wanted` pixels taken from the bare iron `from_x`, `from_y` units away, at the tone of the iron round them: a hidden place keeps specks."""
    shifted, there = np.roll(art, (-from_y, -from_x), (0, 1)), np.roll(known, (-from_y, -from_x), (0, 1))
    slow, slow_there = ts.spread(art[..., :3], known, 4), ts.spread(shifted[..., :3], there, 4)
    figure = np.where(there[..., None], shifted[..., :3] - slow_there, 0)
    out = art.copy()
    out[..., :3][wanted] = np.clip(slow + 0.8 * figure, 0, 255)[wanted]
    return out


def calm(art: np.ndarray, iron: np.ndarray) -> np.ndarray:
    """The iron without the original's 256-colour dither: its hue changes slowly, and where the light differs only by the dither it is evened out. Specks keep their light."""
    rgb = art[..., :3]
    light = np.where(iron, rgb @ ts.LUMA, 0)
    slow = ts.spread(rgb, iron, CALM)
    even = ts.spread(np.repeat(light[..., None], 3, 2), iron, 0.8)[..., 0]
    span = ndi.maximum_filter(np.where(iron, light, -1), 3) - ndi.minimum_filter(np.where(iron, light, 999), 3)
    keep = np.clip((span - SPECK[0]) / (SPECK[1] - SPECK[0]), 0, 1)
    light = even + (light - even) * keep
    out = art.copy()
    out[..., :3][iron] = np.clip(slow + (light - slow @ ts.LUMA)[..., None], 0, 255)[iron]
    return out


def even_grain(fine: np.ndarray, shape: tuple[int, int]) -> np.ndarray:
    """A grain with the look of `fine` and no repeat: `fine` is laid in mirrored tiles, which show as rosettes on a calm plate, so only the strength of its waves is kept and their places are drawn anew (always the same)."""
    whole = np.tile(fine, (-(-shape[0] // fine.shape[0]), -(-shape[1] // fine.shape[1])))[:shape[0], :shape[1]]
    strength = ndi.gaussian_filter(np.abs(np.fft.fft2(whole)) ** 2, 6, mode="wrap") ** 0.5      # without the peaks of the tiles' period
    grain = np.fft.ifft2(np.fft.fft2(np.random.default_rng(5980).normal(size=shape)) * strength).real
    return grain / grain.std() * whole.std()


def same_frame():
    """The rule of the message window's frame with this window's measures: a copy of the module, so that the two never share a constant by accident."""
    spec = importlib.util.spec_from_file_location("message_frame_of_642", mf.__file__)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.UNITS, module.OUTER, module.FIELD, module.END = ARTS[PRIVATE][1], OUTER, FIELD, END
    return module


def private_window(art: np.ndarray, fine: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    rounds, units = ROUNDS[PRIVATE], ARTS[PRIVATE][1]
    x, y = grid(size, units)
    k = size[0] / units[0]
    gy, gx = np.mgrid[:units[1], :units[0]]
    right = (gx >= OUTER[2]) & (gx < 408) & (gy >= 3) & (gy < 105)
    known = known_iron(art, rounds, right)
    bare = calm(carried(art, known, right & ~known, 0, 38), right)
    picture = same_frame().frame(bare, fine, size)
    colour, alpha = picture[..., :3], picture[..., 3]
    foot = y[:, 0] > units[1] - 2                             # right of the frame the plate runs on to the last row, a little darker: the frame's rule ends it in shadow
    inner = (x[0] > OUTER[2] + 1.5) & (x[0] < END - 0.6)
    rows = 2 * np.flatnonzero(foot)[0] - 1 - np.flatnonzero(foot)
    tone = art[units[1] - 1, 376:406, :3].mean() / art[units[1] - 4:units[1] - 2, 376:406, :3].mean()
    colour[np.ix_(foot, inner)] = colour[np.ix_(rows, inner)] * np.where(y[foot, 0] > units[1] - 1, tone, 1)[:, None, None]
    plain = (x > OUTER[2] + 0.2)[..., None]
    colour = np.where(plain, shadow(colour, rounds, x, y, k), colour)
    colour = over(colour, BLUE_TONE[None, None], box(x, y, BLUE, k))
    grain = np.clip(fine[:size[1], :size[0]] / fine.std(), -2.5, 2.5)
    for at in rounds:
        colour = button(colour, art, at, x, y, size, grain)
    return np.dstack((colour, alpha))


def counter(picture: np.ndarray, art: np.ndarray, x: np.ndarray, y: np.ndarray, k: float, grain: np.ndarray) -> np.ndarray:
    """The six drums in their sunk brass: lines on the original's units, a drum's roundness as one smooth curve."""
    x0, y0, x1, y1 = COUNTER_IN
    a, b, c, d = COUNTER
    rgb = art[..., :3]
    steel = rgb[y0:y1, x0 + 2:x0 + 10].mean((1, 2))
    rows = np.interp(y, np.arange(y0, y1) + 0.5, ndi.gaussian_filter1d(steel, 0.6, mode="nearest"))
    turn = (x - x0) % DRUM
    middle = rgb[y0 + 2:y1 - 2]
    plain = middle[:, x0 + 4].mean()
    tones = middle[:, x0].mean() / plain, middle[:, x0 + DRUM - 1].mean() / plain
    left = np.clip((LIGHT_LINE - turn) / STEP + 0.5, 0, 1)
    gap = np.clip((turn - DRUM + GAP) / STEP + 0.5, 0, 1)
    brushed = ndi.gaussian_filter1d(grain, 2.5, axis=1)
    drums = rows * (1 + (tones[0] - 1) * left + (tones[1] - 1) * gap) * (1 + 0.007 * brushed / brushed.std())
    frame = np.zeros_like(picture)
    sides = {"top": (rgb[b:y0, a:c], y - b, x - a, y - b, y0 - b), "bottom": (rgb[y1:d, a:c][::-1], d - y, x - a, d - y, d - y1),
             "left": (rgb[b:d, a:x0].transpose(1, 0, 2), x - a, y - b, x - a, x0 - a), "right": (rgb[b:d, x1:c][:, ::-1].transpose(1, 0, 2), c - x, y - b, c - x, c - x1)}
    away = {name: np.maximum(s[3], 0) / s[4] for name, s in sides.items()}
    least = np.minimum.reduce(list(away.values()))
    total = np.zeros(x.shape)
    for name, (strip, across, along, _, _) in sides.items():
        strip = strip.copy()
        strip[:, :4], strip[:, -4:] = strip[:, 4:5], strip[:, -5:-4]
        share = np.clip(0.5 - (away[name] - least) * 4, 0, 1) + 1e-9
        frame += line(strip, across, along, 2.0) * share[..., None]
        total += share
    metal = box(x, y, COUNTER, k)
    picture = over(picture, brass.worn(frame / total[..., None], metal, strength=RING_WEAR, edge=0.0), metal)
    return over(picture, np.repeat(drums[..., None], 3, 2), box(x, y, COUNTER_IN, k))


def quantity_pane(art: np.ndarray, before: np.ndarray, fine: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    rounds, units, rgb = ROUNDS[QUANTITY], ARTS[QUANTITY][1], art[..., :3]
    x, y = grid(size, units)
    k = size[0] / units[0]
    grain = np.clip(fine[:size[1], :size[0]] / fine.std(), -2.5, 2.5)
    gy, gx = np.mgrid[:units[1], :units[0]]
    px0, py0, px1, py1 = PLATE
    solid = (gx >= px0 + LIP_LEFT) & (gx < px1 - LIP_RIGHT) & (gy >= py0 + LIP_TOP) & (gy < py1 - LIP_LOW)
    for a, b, c, d in (WINDOW, COUNTER, BUTTONS):
        solid &= ~((gx >= a) & (gx < c) & (gy >= b) & (gy < d))
    known = known_iron(art, rounds, solid)
    hidden = (gx >= px0) & (gx < px1) & (gy >= py0) & (gy < py1) & ~known
    bare = calm(carried(art, known, hidden, -48, 0), known | hidden)
    iron = ts.sharp_iron(bare[..., :3], known | hidden, fine[:size[1], :size[0]], size)
    iron = shadow(iron, rounds, x, y, k)

    # the plate's edges: lit at the top and the left, a thin line at the right, dark at the foot
    rough = (1 + 0.066 * grain)[..., None]
    edges = ((rgb[py1 - LIP_LOW - 1:py1][::-1], py1 - y, x, LIP_LOW), (rgb[:, px1 - LIP_RIGHT - 1:px1][:, ::-1].transpose(1, 0, 2), px1 - x, y, LIP_RIGHT),
             (rgb[:, px0:px0 + LIP_LEFT + 1].transpose(1, 0, 2), x - px0, y, LIP_LEFT), (rgb[py0:py0 + LIP_TOP + 1], y - py0, x, LIP_TOP))
    for strip, across, along, wide in edges:
        iron = over(iron, line(strip, across, along, 0.45) * rough, np.clip((wide - across) / 0.6 + 0.5, 0, 1))

    # the sunk window
    a, b, c, d = WINDOW
    ways = ((rgb[b:b + SUNK, :], y - b, x, "dark"), (rgb[:, a:a + SUNK].transpose(1, 0, 2), x - a, y, "dark"), (rgb[d - SUNK:d][::-1], d - y, x, "lit"), (rgb[:, c - SUNK:c][:, ::-1].transpose(1, 0, 2), c - x, y, "lit"))
    least = np.minimum.reduce([w[1] for w in ways])
    rim, total = np.zeros_like(iron), np.zeros(x.shape)
    for strip, across, along, _ in ways:
        share = np.clip(0.5 - (across - least) / 0.4, 0, 1) + 1e-9
        low, high = (a + 3, c - 3) if along is x else (b + 3, d - 3)
        rim += line(strip, across, np.clip(along, low, high), 0.5) * share[..., None]
        total += share
    iron = over(iron, rim / total[..., None] * rough, box(x, y, WINDOW, k))
    iron = over(iron, BLACK[None, None], box(x, y, (a + SUNK, b + SUNK, c - SUNK, d - SUNK), k))

    # the plus and the minus as they were, then the counter
    a, b, c, d = BUTTONS
    thin = np.zeros_like(iron)
    ways = ((rgb[b:b + 1], y, x, np.abs(y - b - 0.5)), (rgb[d - 1:d], y, x, np.abs(y - d + 0.5)), (rgb[FACES[0][0][3]:FACES[1][0][1]], y, x, np.abs(y - FACES[0][0][3] - 0.5)),
            (rgb[:, a:a + 1].transpose(1, 0, 2), x, y, np.abs(x - a - 0.5)), (rgb[:, c - 1:c].transpose(1, 0, 2), x, y, np.abs(x - c + 0.5)))
    nearest = np.argmin([w[3] for w in ways], 0)
    for n, (strip, _, along, _) in enumerate(ways):
        low, high = (a + 2, c - 2) if along is x else (b + 2, d - 2)
        tone = line(np.repeat(strip, 2, 0), np.zeros(x.shape), np.clip(along, low, high), 1.0)
        thin = np.where((nearest == n)[..., None], tone, thin)
    iron = over(iron, thin * rough, box(x, y, BUTTONS, k))
    source = Image.fromarray(before.astype(np.uint8), "RGBA").convert("RGB")
    ox, oy = source.width / units[0], source.height / units[1]
    for (x0, y0, x1, y1), was in FACES:
        columns, rows = np.flatnonzero((x[0] > x0) & (x[0] < x1)), np.flatnonzero((y[:, 0] > y0) & (y[:, 0] < y1))
        face = source.resize((len(columns), len(rows)), Image.LANCZOS, box=(was[0] * ox, was[1] * oy, was[2] * ox, was[3] * oy))
        iron[rows[0]:rows[-1] + 1, columns[0]:columns[-1] + 1] = np.asarray(face).astype(float)
    iron = counter(iron, art, x, y, k, grain)

    # round the plate the strip's black seam, and at the very edge the first pixels of its wood
    seam = np.ones(units, bool).T
    seam[py0:py1, px0:px1] = False
    seam[1, :] = seam[py1:py1 + 3, :] = False
    seam[:, 1:px0] = seam[:, px1:px1 + 3] = False
    wood = ts.resized(ts.spread(rgb, seam, 0.5), size)
    border = np.minimum.reduce([y - 1, x - 1, 415 - x, 111 - y])
    around = over(wood, BLACK[None, None], np.clip(border / 0.8 + 0.5, 0, 1))
    picture = over(around, iron, box(x, y, PLATE, k))
    for at in rounds:
        picture = button(picture, art, at, x, y, size, grain)
    return np.dstack((picture, np.full(x.shape, 255.0)))


def build(local_root: Path, out: Path) -> dict:
    source, before = local_root / ts.IRON, local_root / BEFORE
    if not source.is_file() or ts.sha256(source) != ts.IRON_SHA:
        raise PaneError(f"{source} is not the iron this rule was measured on")
    if not before.is_file():
        raise PaneError(f"{before} is missing: the plus and the minus are taken from it")
    fine = ts.fine_iron(ts.rgba(source, (ts.PLATE_W, ts.SIZE[1])))
    fine = even_grain(fine, (max(h for _, h in SIZES.values()), max(w for w, _ in SIZES.values())))
    old = np.asarray(Image.open(before).convert("RGBA")).astype(float)
    arts = {part: original(local_root, part) for part in ARTS}
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    for name, size in SIZES.items():
        picture = private_window(arts[PRIVATE], fine, size) if name == PRIVATE else quantity_pane(arts[QUANTITY], old, fine, size)
        picture = np.rint(picture).clip(0, 255).astype(np.uint8)
        picture[picture[..., 3] == 0] = 0
        path = out / f"{name}.png"
        Image.fromarray(picture, "RGBA").save(path)
        files[name] = hashlib.sha256(path.read_bytes()).hexdigest()
    return {"tool": "iron_panes.py", "files": files}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.local_root is None:
        import fit
        args.local_root = fit.default_local_root()
    record = build(args.local_root, args.out)
    (args.out / "iron_panes.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    print(f"IRON PANES in {args.out}: {', '.join(record['files'])}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
