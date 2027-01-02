"""Makes the parts of the gamepad kit: python parts.py [OUT] [wood glass | part names]. Writes OUT/parts.json and OUT/themes/<theme>/<part>.png, 2 pixels a unit;
OUT is assets/pad-kit of this checkout when the first word is a theme, a part or nothing.

PARTS below is the manifest. It holds for every theme: a theme draws each part at this size and for this way of stretching, or nothing is
written. So a place on the screen serves every theme, and a new theme needs its pictures and its colours only.

"tile" is laid side by side, "nine" keeps its corners and repeats its edges and its middle, "three" keeps its ends, "fixed" is drawn as it is,
"fit" is drawn once for each cell and brought to its size, which differs by a unit at most.
"cut" is the size of a corner or an end (left, top, right, bottom where they differ), "out" is how far the part reaches over the place of its
element (its shadow, its frame). All lengths are units of the 1920 x 1080 layout, and every one is a multiple of 3, so it is whole at
1280 x 800, 1920 x 1080 and 3840 x 2160; only the sign of the D-pad is not.
"""
import json
import multiprocessing
import pathlib
import sys

import numpy as np
from PIL import Image

import instruments
import jewels
from surface import *
import paper

# name: (stretch, cut, out, width, height)
PARTS = {
    "page": ("tile", 0, 0, 1920, 675), "ground": ("tile", 0, 0, 960, 576), "cell": ("fit", 0, 0, 60, 60), "fill": ("tile", 0, 0, 48, 6), "fill.off": ("tile", 0, 0, 48, 6),
    "panel": ("nine", 48, 12, 264, 264), "plate": ("nine", 12, 6, 132, 132), "row": ("nine", 9, 0, 162, 162), "grey": ("nine", 9, 0, 162, 162), "hollow": ("nine", 12, 0, 120, 120),
    "held": ("nine", 12, 3, 174, 174), "focus": ("nine", 18, 9, 198, 198), "focus.thing": ("nine", 18, 9, 198, 198),
    "focus.off": ("nine", 18, 9, 198, 198), "focus.taken": ("nine", 18, 9, 198, 198),
    "thing": ("nine", 6, 0, 60, 60), "edge": ("nine", 12, 0, 72, 72),
    "scroll": ("nine", 3, 0, 18, 18), "thumb": ("nine", 3, 0, 18, 18), "divider": ("upright", [0, 9, 0, 9], 0, 9, 24),
    "sign": ("three", 21, 3, 72, 48), "sign.off": ("three", 21, 3, 72, 48),
    **{"sign.pad" + arm + off: ("fixed", 0, 0, 40, 40) for arm in ("", ".up", ".right", ".down", ".left") for off in ("", ".off")},
    "prompt": ("three", 24, 6, 108, 60), "prompt.held": ("three", 24, 6, 108, 60), "trough": ("three", 6, 0, 60, 9),
    **{"lamp" + state: ("fixed", 0, 0, 18, 18) for state in ("", ".off", ".cost", ".short")}, "lamp.light": ("fixed", 0, 9, 36, 36), "lamp.short.light": ("fixed", 0, 9, 36, 36), "lamp.rod": ("three", 15, 0, 129, 18),
    # The same for a row of the hero's own points: each piece by itself, so that the row can be brought to its panel.
    **{"lamp.large" + state: ("fit", 0, 0, 30, 30) for state in ("", ".off", ".cost", ".short")}, "lamp.large.light": ("fit", 0, 0, 60, 60), "lamp.large.short.light": ("fit", 0, 0, 60, 60),
    "lamp.large.rod": ("fit", 0, 0, 30, 30), "lamp.large.start": ("fit", 0, 0, 24, 30), "lamp.large.end": ("fit", 0, 0, 24, 30), "lamp.large.joint": ("fit", 0, 0, 8, 30), "lamp.large.cross": ("fit", 0, 0, 15, 30),
    "holder": ("three", 18, 6, 96, 42), "long": ("three", 12, 6, 84, 24), "long.off": ("three", 12, 6, 84, 24),
    "line": ("three", 6, 3, 66, 12), "line.off": ("three", 6, 3, 66, 12),
    "speech": ("nine", 48, 0, 144, 144), "band": ("nine", [0, 72, 0, 36], 0, 288, 252), "answer.focus": ("nine", [12, 12, 240, 12], 0, 300, 48), "answer.off": ("nine", [12, 12, 240, 12], 0, 300, 48),
    "answer.focus.off": ("nine", [12, 12, 240, 12], 0, 300, 48),
    "mark": ("fixed", 0, 3, 30, 30), "mark.on": ("fixed", 0, 3, 30, 30), "rule": ("three", 24, 0, 96, 6),
    **paper.PARTS,
    **instruments.PARTS, **jewels.PARTS,  # of the page Character
}
THEMES = ("wood", "glass")
KIT = pathlib.Path(__file__).resolve().parents[2] / "assets" / "pad-kit"
DRAWN = {}


def draws(theme, name):
    def keep(draw):
        DRAWN[theme, name] = draw
        return draw
    return keep


def nine(cut, middle, out):
    """Coordinates over a nine-piece part: (x, y) of the pixel, the size of the element, and (x, y) folded into the upper left corner."""
    size = 2 * cut + middle
    x, y = grid(size + 2 * out, size + 2 * out)
    x, y = x - out, y - out
    return x, y, size, np.minimum(x, size - x), np.minimum(y, size - y)


def metal(picture, height, alpha, **how):
    return over(picture, brass(height, **how), alpha)


def screw(x, y, cx, cy, radius, angle):
    """The height and the shape of a round screw head with its slot."""
    head = disc(x, y, cx, cy, radius)
    slot = segment(x, y, cx - radius * np.cos(angle), cy - radius * np.sin(angle), cx + radius * np.cos(angle), cy + radius * np.sin(angle), .42)
    return bevel(head, radius * .8, radius * .34) + np.where(head < 0, -1.5 * inside(slot), 0), head


# ---- Brass and dark wood -------------------------------------------------------------------------------------------------------

@draws("wood", "page")
def _():
    return opaque(wood(11, 1920, 675, plank=135, dark=.15))


@draws("wood", "ground")
def _():
    return opaque(wood(57, 960, 576, plank=96, dark=.235, figure=.7))


def opaque(colours):
    return np.concatenate([colours, np.ones(colours.shape[:2] + (1,))], -1)


@draws("wood", "panel")
def _():
    x, y, size, fx, fy = nine(48, 144, 12)
    rim = box(x, y, 0, 0, size, size, 4)
    d = -rim
    alpha = inside(rim) * inside(-box(x, y, 10.5, 10.5, size - 10.5, size - 10.5, 1))
    moulding = 2.3 * np.sqrt(np.clip(1 - ((d - 3.2) / 3.2) ** 2, 0, 1)) + 1.1 * np.sqrt(np.clip(1 - ((d - 8.3) / 2.2) ** 2, 0, 1))
    picture = over(empty(size + 24, size + 24), colour("#000000"), shadow(inside(rim), 3, (2.4, 3.2), .62) * (1 - inside(box(x, y, 3, 3, size - 3, size - 3))))
    # The frame stands over the board, so it throws its shadow on it from the left and from above.
    well = np.clip(1 - (x - 10) / 7, 0, 1) ** 1.6 * .62 + np.clip(1 - (y - 10) / 8, 0, 1) ** 1.6 * .66
    picture = over(picture, colour("#050201"), np.clip(well, 0, .8) * inside(box(x, y, 9, 9, size - 9, size - 9)))
    picture = metal(picture, moulding, alpha, seed=21)
    bracket = np.maximum(box(fx, fy, -1.5, -1.5, 31, 31, 3), -disc(fx, fy, 34, 34, 20.5))
    right, low = x > size / 2, y > size / 2
    cast = shadow(inside(bracket), 1.2, (1.2, 1.5), .55) * (1 - inside(bracket))
    picture = over(picture, colour("#060301"), cast * inside(box(x, y, 0, 0, size, size, 4)))
    height = bevel(bracket, 1.5, 1.3) + groove(bracket + 2.9, .5, .8)
    for cx, cy, angle in ((8, 8, .6), (size - 8, 8, 2.1), (8, size - 8, 1.2), (size - 8, size - 8, .2)):
        rise, head = screw(x, y, cx, cy, 3.6, angle)
        height = np.where(head < 0, 1.3 + rise, height) + np.where(head >= 0, -.9 * np.exp(-(head / .6) ** 2), 0)
    return metal(picture, height, inside(bracket), seed=29, tone=.02)


def slab(size, out, x, y, rim_width, radius, ground, alpha, period, seed, tone=0.0, cast=.5):
    rim = box(x, y, 0, 0, size, size, radius)
    picture = over(empty(size + 2 * out, size + 2 * out), colour("#000000"), shadow(inside(rim), 2, (1.5, 2), cast) * (1 - inside(rim)))
    if ground is not None:
        picture = over(picture, ground, inside(rim) * alpha)
        hole = inside(box(x, y, rim_width, rim_width, size - rim_width, size - rim_width, max(0, radius - 1)))
        well = np.clip(1 - (x - rim_width) / 3.5, 0, 1) * .5 + np.clip(1 - (y - rim_width) / 4, 0, 1) * .55
        picture = over(picture, colour("#040201"), np.clip(well, 0, .7) * hole)
    edge = inside(rim) * (1 - inside(box(x, y, rim_width, rim_width, size - rim_width, size - rim_width, max(0, radius - 1))))
    middle = np.abs(-rim - rim_width / 2) / (rim_width / 2)
    return metal(picture, rim_width * .42 * np.sqrt(np.clip(1 - middle ** 2, 0, 1)), edge, seed=seed, tone=tone, period=period)


@draws("wood", "plate")
def _():
    x, y, size, _, _ = nine(12, 96, 6)
    board = wood(83, 96, 96, dark=.24, figure=.12)
    return slab(size, 6, x, y, 2.6, 3, cover(board[..., 0], x.shape)[..., None] * 0 + np.stack([cover(board[..., i], x.shape) for i in range(3)], -1), .96, 96, 35)


@draws("wood", "row")
def _():
    x, y, size, _, _ = nine(9, 144, 0)
    edge = box(x, y, .9, .9, size - .9, size - .9, 2)
    picture = over(empty(size, size), colour("#0a0402"), inside(edge) * .34)
    picture = over(picture, colour("#c79a5c"), np.exp(-((edge + .2) / .5) ** 2) * np.where(x + y > size, .75, .45))
    return over(picture, colour("#050201"), np.exp(-((edge + 1.5) / .6) ** 2) * np.where(x + y > size, .30, .72))


@draws("wood", "grey")
def _():
    x, y, size, _, _ = nine(9, 144, 0)
    """A row that cannot be used now: the row with half the strength of its frame, and its ground a step darker."""
    edge = box(x, y, .9, .9, size - .9, size - .9, 2)
    picture = over(empty(size, size), colour("#0a0402"), inside(edge) * .52)
    picture = over(picture, colour("#a88a62"), np.exp(-((edge + .2) / .5) ** 2) * np.where(x + y > size, .40, .24))
    return over(picture, colour("#050201"), np.exp(-((edge + 1.5) / .6) ** 2) * np.where(x + y > size, .20, .45))


def sunk(ground, shade, edge, light, x, y, size, radius):
    """A hollow: an almost black ground, dark at the top and the left where the edge throws its shade, light on the edge below and at the right."""
    shape = box(x, y, 0, 0, size, size, radius)
    picture = over(empty(size, size), ground, inside(shape))
    deep = np.clip(1 - x / 11, 0, 1) ** 1.6 * .8 + np.clip(1 - y / 13, 0, 1) ** 1.6 * .9
    picture = over(picture, colour(shade), np.clip(deep, 0, .92) * inside(shape))
    rim = inside(shape) * (1 - inside(shape + 1.5))
    return over(picture, colour(edge), rim * np.where(x + y > size, light, light * .62))


@draws("wood", "hollow")
def _():
    x, y, size, _, _ = nine(12, 96, 0)
    return sunk(colour("#080808"), "#000000", "#b08a55", .78, x, y, size, 2)


@draws("wood", "held")
def _():
    x, y, size, _, _ = nine(12, 144, 3)
    return slab(size, 3, x, y, 3, 3, colour("#5c3a14"), .62, 144, 41, tone=.08, cast=.4)


def enamel(metal_picture, deep, red, bright):
    """Red enamel with the relief of the metal under it."""
    grey = metal_picture[..., :3].mean(-1)
    return np.concatenate([ramp(np.clip(grey, 0, 1), [(0, deep), (.5, red), (1, bright)]), metal_picture[..., 3:]], -1)


def taken(outer, ring, ground, red):
    """The thing in hand over cells that are taken: a red frame round a dark ground."""
    x, y, size, _, _ = nine(18, 144, 9)
    outer, ring = outer(x, y, size), ring(x, y, size)
    frame = metal(empty(size + 18, size + 18), 1.7 * np.sqrt(np.clip(1 - ((-outer - 2) / 2) ** 2, 0, 1)), ring, seed=61, tone=.10, cloud=0)
    frame = enamel(frame, *red)
    picture = over(empty(size + 18, size + 18), colour("#050201"), inside(outer) * .96)
    picture = over(picture, colour(ground), inside(box(x, y, 0, 0, size, size, 2)) * .96)
    return over(picture, frame[..., :3], frame[..., 3])


draws("wood", "focus")(lambda: brass_plate())
draws("wood", "focus.thing")(lambda: brass_plate())
draws("wood", "focus.off")(lambda: brass_plate(-.04, off=True))
draws("wood", "focus.taken")(lambda: taken(lambda x, y, size: box(x, y, -8, -8, size + 8, size + 8, 5),
                                          lambda x, y, size: inside(box(x, y, -8, -8, size + 8, size + 8, 5)) * (1 - inside(box(x, y, -4, -4, size + 4, size + 4, 3))),
                                          "#2b120b", ("#3a0c05", "#c9472e", "#ffb7a0")))


def brass_plate(tone=.20, off=False):
    """A plate of bright brass in a frame of its own, with a dark gap between them: two signs of the focus. off: the same frame, the plate old and without shine."""
    x, y, size, _, _ = nine(18, 144, 9)
    outer = box(x, y, -8, -8, size + 8, size + 8, 5)
    picture = over(empty(size + 18, size + 18), colour("#050201"), inside(outer) * .96)
    ring = inside(outer) * (1 - inside(box(x, y, -4, -4, size + 4, size + 4, 3)))
    picture = metal(picture, 1.7 * np.sqrt(np.clip(1 - ((-outer - 2) / 2) ** 2, 0, 1)), ring, seed=61, tone=.16)
    plate = box(x, y, 0, 0, size, size, 3)
    face = bevel(plate, 2.2, 1.5) + groove(plate + 5.2, .5, .5)
    if off:
        old = dull(metal(empty(size + 18, size + 18), face * .5, inside(plate), seed=67, tone=tone, cloud=.35))
        return over(picture, np.clip(old[..., :3] * (1.14, .99, .84), 0, 1), old[..., 3])
    return metal(picture, face, inside(plate), seed=67, tone=tone, cloud=.35)


@draws("wood", "cell")
def _():
    """One empty cell of the bag."""
    x, y = grid(60, 60)
    felt = .5 + .13 * noise(5, .35, .35, 60, 60) + .05 * noise(6, 4, 4, 60, 60)
    picture = opaque(ramp(felt, [(0, "#0a0705"), (.5, "#17100b"), (1, "#2a1e14")]))
    edge = np.minimum(x, y)
    picture = over(picture, colour("#020100"), np.exp(-((edge - 2.6) / 1.8) ** 2) * .65)
    return over(picture, colour("#8d6a38"), np.exp(-((np.minimum(np.minimum(x, 60 - x), np.minimum(y, 60 - y))) / .8) ** 2) * .9)


@draws("wood", "thing")
def _():
    x, y, size, _, _ = nine(6, 48, 0)
    edge = box(x, y, 0, 0, size, size, 1)
    cloth = ramp(.5 + .1 * cover(noise(7, .35, .35, 48, 48), x.shape), [(0, "#150d07"), (.5, "#2b1c11"), (1, "#4a3422")])
    picture = over(empty(size, size), cloth, inside(edge))
    return metal(picture, .8 * np.sqrt(np.clip(1 - ((-edge - 1) / 1) ** 2, 0, 1)), inside(edge) * (1 - inside(edge + 2)), seed=71, tone=-.06, period=48)


def stud(tone, cloud=1.0):
    """A brass button. A round one is its two ends without the middle; a wide one repeats it."""
    x, y = grid(42 + 24 + 6, 48)
    x, y = x - 3, y - 4
    face = box(x, y, 1, 1, 65, 39, 19)
    picture = over(empty(72, 48), colour("#000000"), shadow(inside(face), 1.3, (1, 1.5), .6))
    return metal(picture, bevel(face, 2.6, 1.9) + groove(face + 4.2, .5, .6), inside(face), seed=77, tone=tone, period=48, cloud=cloud)


draws("wood", "sign")(lambda: stud(.13))
draws("wood", "sign.off")(lambda: dull(stud(-.06)))


def dull(picture):
    """Brass nobody has polished: darker and with less colour."""
    grey = picture[..., :3].mean(-1, keepdims=True)
    return np.concatenate([(picture[..., :3] * .6 + grey * .4) * .56, picture[..., 3:]], -1)


@draws("wood", "divider")
def _():
    """A scored line with its light edge, between two tabs; its ends run out."""
    x, y = grid(9, 24)
    ends = np.clip(np.minimum(y, 24 - y) / 8, 0, 1)
    picture = over(empty(9, 24), colour("#050201"), np.exp(-((x - 3.6) / .7) ** 2) * ends * .7)
    return over(picture, colour("#a9803f"), inside(np.abs(x - 5) - .6) * ends * .9)


@draws("wood", "edge")
def _():
    """The frame alone around the cells of the bag."""
    x, y, size, _, _ = nine(12, 48, 0)
    edge = box(x, y, 0, 0, size, size, 1)
    return metal(empty(size, size), .8 * np.sqrt(np.clip(1 - (np.abs(edge + 1) / 1) ** 2, 0, 1)), inside(edge) * (1 - inside(edge + 2)), seed=73, tone=-.04, period=48)


# The points of a turn: round glass in brass sockets on a brass rod, as the original has them. The light has the colours of its lamps (arts 295, 296, 315) in both themes:
# the deep colour at the rim, the body, the light inside, and how strong the shine at the upper left is.
BEAD, LARGE, RADIUS = 18, 30, 23
GLASS_OF = {"off": ("#061008", "#123420", "#2f6b42", .50), "left": ("#008a00", "#00de00", "#2ff51e", .55), "cost": ("#4a1d06", "#a24712", "#b85a20", .24), "short": ("#8e0505", "#f01414", "#ff4030", .50)}
# Turned brass, deep, middle and light; the share of the socket that is glass, unlit and lit, for a lit lamp fills it; half the rod, and how large what is turned on it is.
TURNED = {"wood": (("#2a1607", "#a06f34", "#f0cb86"), .70, .90, 3.2, 1), "glass": (("#15100a", "#8a6a3a", "#dcc08a"), .80, .92, 2.2, .8)}
# A lamp of 18 is drawn in 48 steps, each of them finer than the kit's pixels: the scratches of the lathe are.
STEP, FINER = 48 / BEAD, 4


def fine(width, height, lamp=BEAD):
    """Coordinates of a piece in the steps of a lamp, finer than those of the other parts; `reduce` brings its picture to them."""
    step = 48 / lamp
    x = (np.arange(width * FINE * FINER) + .5) / (FINE * FINER) * step
    y = (np.arange(height * FINE * FINER) + .5) / (FINE * FINER) * step
    return np.meshgrid(x, y - height * step / 2)


def lathe(theme, light, grain):
    deep, middle, bright = TURNED[theme][0]
    return ramp(np.clip(light + grain, 0, 1), [(0, deep), (.52, middle), (1, bright)])


def with_alpha(colours, alpha):
    return reduce(np.concatenate([colours, np.clip(alpha, 0, 1)[..., None]], -1), FINER)


def bead(theme, state, lamp=BEAD):
    """A round lamp in its socket, a bar bent to a ring and lit from the upper left."""
    x, y = fine(lamp, lamp, lamp)
    x = x - 24
    far, turn = np.hypot(x, y), np.arctan2(y, x)
    deep, body, within, shine_of = GLASS_OF[state]
    lens = RADIUS * TURNED[theme][1 if state == "off" else 2]
    across = np.clip((far - lens) / (RADIUS - lens), 0, 1) * 2 - 1
    facing = -(np.cos(turn) + np.sin(turn)) / np.sqrt(2)
    ring = lathe(theme, .44 + .46 * across * facing + .20 * np.sqrt(1 - across ** 2), .05 * np.sin(far * 5.5) + .035 * np.sin(turn * 47 + far))
    ring = ring * (1 - .75 * np.clip(1 - (far - lens) / 1.3, 0, 1))[..., None]  # the dark seam where the glass is set in
    # A shallow lens: its rim is thick and deep in colour, and the light gathers at the side away from the lamp of the room.
    near = np.clip(far / lens, 0, 1)
    pool = np.exp(-((x / lens - .26) ** 2 + (y / lens - .30) ** 2) / .20) * (.85 if state == "off" else .75)
    face = ramp(near, [(0, body), (.62, body), (.86, deep), (1, deep)])
    face = face + (colour(within) - face) * pool[..., None]
    # The shine is a short bent stroke along the upper left, and a fine one opposite.
    bow = np.exp(-((near - .66) / .085) ** 2) * np.exp(-((turn + 2.36 + np.pi) % (2 * np.pi) - np.pi) ** 2 / .22)
    low = np.exp(-((near - .84) / .05) ** 2) * np.exp(-((turn - .80) / .42) ** 2)
    face = face + (colour("#f4fff0") - face) * np.clip(shine_of * bow + .30 * shine_of * low, 0, 1)[..., None]
    share = np.clip((lens - far) * 1.6 + .5, 0, 1)[..., None]
    return with_alpha(ring * (1 - share) + face * share, (far <= RADIUS) * 1.0)


def bead_light(text, strength, lamp=BEAD):
    """The light around a lamp that is on: it lies under the lamps, so each keeps its own colours."""
    x, y = grid(2 * lamp, 2 * lamp)
    far = np.hypot(x - lamp, y - lamp) * 48 / lamp
    return over(empty(2 * lamp, 2 * lamp), colour(text), .85 * strength * np.exp(-(np.maximum(far - RADIUS * .7, 0) / 9.5) ** 1.3) * np.clip((48 - far) / 8, 0, 1))


def bead_rod(theme):
    """What the lamps sit on: its two ends, and between them, for each five lamps, the four joints that hold them and the cross to the next five."""
    x, y = fine(129, BEAD)
    _, _, _, thin, k = TURNED[theme]
    end = [(0, 1.5), (3, 3.5 * k), (10, 3.5 * k), (13, 8 * k), (17, 10 * k), (34, 10 * k), (38, 8 * k), (40, thin)]
    places = list(end)
    for lamp in range(1, 5):
        at = (15 + 18 * lamp) * STEP
        places += [(at - 4, thin), (at - 3, 6.5 * k), (at + 3, 6.5 * k), (at + 4, thin)]
    at = (15 + 90 + 4.5) * STEP
    places += [(at - 9, thin), (at - 8, 7 * k), (at - 4, 7 * k), (at - 3.4, 18 * k), (at + 3.4, 18 * k), (at + 4, 7 * k), (at + 8, 7 * k), (at + 9, thin)]
    places += [(129 * STEP - place, half) for place, half in reversed(end)]
    half = np.interp(x, *zip(*places))
    slope = np.clip(np.gradient(half[0], x[0]), -1.2, 1.2)
    at = np.clip(y / half, -1, 1)
    picture, alpha = lathe(theme, .46 - .34 * at + .34 * np.exp(-((at + .38) / .24) ** 2) + .16 * slope, .05 * np.sin(x * 4.1)), np.abs(y) <= half
    for middle in (25.5, 129 * STEP - 25.5):
        for side in (-1, 1):  # a stud above and below each end
            u, v = (x - middle) / (4.4 * k), (y - side * 18.5 * k) / (4.4 * k)
            stud = u ** 2 + v ** 2 <= 1
            picture = np.where(stud[..., None], lathe(theme, .42 - .36 * (u + v) / np.sqrt(2) + .55 * np.exp(-((u + .35) ** 2 + (v + .35) ** 2) / .08), 0), picture)
            alpha = alpha | stud
    return with_alpha(picture, alpha * 1.0)


def bead_piece(theme, name):
    """A piece of the rod of the large lamps: the bare rod, one of its ends, a joint between two lamps and the cross between two groups."""
    width = PARTS["lamp.large." + name][3]
    x, y = fine(width, LARGE, LARGE)
    _, _, _, thin, k = TURNED[theme]
    long = width * 48 / LARGE
    half = {
        "rod": [(0, thin)],
        "start": [(0, 1.5), (3, 3.5 * k), (9, 3.5 * k), (12, 8 * k), (16, 10 * k), (long - 6, 10 * k), (long - 3, 8 * k), (long, thin)],
        "joint": [(0, thin), (long * .2, 6.5 * k), (long * .8, 6.5 * k), (long, thin)],
        "cross": [(0, thin), (3, 7 * k), (long / 2 - 4, 7 * k), (long / 2 - 3.4, 18 * k), (long / 2 + 3.4, 18 * k), (long / 2 + 4, 7 * k), (long - 3, 7 * k), (long, thin)],
    }["start" if name == "end" else name]
    if name == "end":
        half = [(long - place, size) for place, size in reversed(half)]
    half = np.interp(x, *zip(*half))
    slope = np.clip(np.gradient(half[0], x[0]), -1.2, 1.2)
    at = np.clip(y / half, -1, 1)
    grain = .05 * np.sin(x * 4.1) if name != "rod" else 0
    return with_alpha(lathe(theme, .46 - .34 * at + .34 * np.exp(-((at + .38) / .24) ** 2) + .16 * slope, grain), (np.abs(y) <= half) * 1.0)


for look in TURNED:
    for name, state in {"lamp": "left", "lamp.off": "off", "lamp.cost": "cost", "lamp.short": "short"}.items():
        draws(look, name)(lambda look=look, state=state: bead(look, state))
    draws(look, "lamp.light")(lambda: bead_light("#18e010", .42))
    draws(look, "lamp.short.light")(lambda: bead_light("#ff1408", .55))
    draws(look, "lamp.rod")(lambda look=look: bead_rod(look))
    for name, state in {"": "left", ".off": "off", ".cost": "cost", ".short": "short"}.items():
        draws(look, "lamp.large" + name)(lambda look=look, state=state: bead(look, state, LARGE))
    draws(look, "lamp.large.light")(lambda: bead_light("#18e010", .42, LARGE))
    draws(look, "lamp.large.short.light")(lambda: bead_light("#ff1408", .55, LARGE))
    for name in ("rod", "start", "end", "joint", "cross"):
        draws(look, "lamp.large." + name)(lambda look=look, name=name: bead_piece(look, name))


@draws("wood", "trough")
def _():
    """The bed of a bar, 9 high, around the 6 of its fill: a thin rim closed on every side, so the texts keep clear of it."""
    x, y = grid(60, 9)
    rim = box(x, y, 0, 0, 60, 9, 2)
    picture = metal(empty(60, 9), bevel(rim, 1.0, .7), inside(rim), seed=85, period=48, tone=.06)
    return over(picture, colour("#0b0503"), inside(box(x, y, 1.5, 1.5, 58.5, 7.5, .8)))


# The rows of a bar from above, as how much of the element's colour there is: .8 is the colour itself, over it the colour goes to white. They are those of the original's bars, the empty part is as dark as its.
BAR, BAR_OFF = (.856, .862, .842, .80, .71, .58, .48), (.21, .31, .10)


def bar(rows, grain):
    """The liquid of a bar or the empty part behind it, 6 high, grey: the element gives its colour. No ribs: at one pixel a unit they are a comb."""
    x, y = grid(48, 6)
    value = np.interp(y / 6, (np.arange(len(rows)) + .5) / len(rows), rows) + grain * noise(91, 5, .6, 48, 6)
    return opaque(np.repeat(np.clip(value, 0, 1)[..., None], 3, -1))


for look, grain in (("wood", .02), ("glass", 0)):
    draws(look, "fill")(lambda grain=grain: bar(BAR, grain))
    draws(look, "fill.off")(lambda: bar(BAR_OFF, 0))


# The arms of the D-pad, each as the side of a line that it lies beyond; without a name the whole cross is meant.
ARMS = {"": lambda x, y: -99 + 0 * x, ".up": lambda x, y: y - 13, ".right": lambda x, y: 27 - x, ".down": lambda x, y: 27 - y, ".left": lambda x, y: x - 13}


def crosses(theme, dark, edge, light, tint=lambda metal_picture: metal_picture):
    """The D-pad, 40 x 40: the arm that is meant is light as a whole, the others are dark with a thin edge. Off, it is only a little lighter than they are."""
    def sign(beyond, is_off):
        x, y = grid(40, 40)
        shape = np.minimum(box(x, y, 13, 2, 27, 38, 2.5), box(x, y, 2, 13, 38, 27, 2.5))
        picture = over(empty(40, 40), colour("#000000"), shadow(inside(shape), 1, (1, 1.4), .6))
        # A dark line round it parts it from the brass frame of a slot.
        picture = over(picture, colour("#050302"), inside(shape - 1.3) * .85)
        picture = over(picture, colour(dark), inside(shape))
        rim = metal(empty(40, 40), 0 * x, inside(shape) * (1 - inside(shape + 1.5)), seed=79, tone=edge, period=48)
        picture = over(picture, (rim * .72 if is_off else rim)[..., :3], rim[..., 3])
        arm = np.maximum(shape, beyond(x, y))
        lit = tint(metal(empty(40, 40), bevel(arm, 1.8, 1.0), inside(arm), seed=77, tone=light, period=48))
        return over(picture, (dull(lit) if is_off else lit)[..., :3], lit[..., 3])
    for arm, beyond in ARMS.items():
        draws(theme, "sign.pad" + arm)(lambda beyond=beyond: sign(beyond, False))
        draws(theme, "sign.pad" + arm + ".off")(lambda beyond=beyond: sign(beyond, True))


crosses("wood", "#1a0f08", -.03, .24)


@draws("wood", "prompt")
def _():
    x, y = grid(48 + 48 + 12, 48 + 12)
    x, y = x - 6, y - 6
    return pill(x, y, 96, 48, [cover(wood(83, 48, 48, dark=.24, figure=.12)[..., i], x.shape) for i in range(3)], .95, 1.9)


def pill(x, y, width, height, ground, alpha, rim_width, tone=0.0):
    edge = box(x, y, 0, 0, width, height, height / 2)
    picture = over(empty(width + 12, height + 12), colour("#000000"), shadow(inside(edge), 2, (1.5, 2), .5) * (1 - inside(edge)))
    picture = over(picture, np.stack(ground, -1), inside(edge) * alpha)
    middle = np.abs(-edge - rim_width / 2) / (rim_width / 2)
    return metal(picture, rim_width * .42 * np.sqrt(np.clip(1 - middle ** 2, 0, 1)), inside(edge) * (1 - inside(edge + rim_width)), seed=35, tone=tone, period=48)



@draws("wood", "prompt.held")
def _():
    """The pill while its button is held; it is uncovered from the left as far as the time goes."""
    x, y = grid(48 + 48 + 12, 48 + 12)
    x, y = x - 6, y - 6
    return pill(x, y, 96, 48, [np.full(x.shape, c) for c in colour("#6b4518")], .97, 1.9, .08)


@draws("wood", "scroll")
def _():
    x, y = grid(18, 18)
    return over(over(empty(18, 18), colour("#050201"), inside(box(x, y, 0, 0, 18, 18, 2)) * .85), colour("#8d6a38"), inside(np.abs(box(x, y, .5, .5, 17.5, 17.5, 2)) - .35) * .7)


@draws("wood", "thumb")
def _():
    x, y = grid(18, 18)
    shape = box(x, y, 0, 0, 18, 18, 2)
    return metal(empty(18, 18), bevel(shape, 2, 1.4), inside(shape), seed=89, tone=.08, period=48)



# ---- Thin brass on dark glass --------------------------------------------------------------------------------------------------

def pane(seed, period, shape):
    picture = glass(seed, period, period)
    return np.stack([cover(picture[..., i], shape) for i in range(3)], -1)


def chamfer(x, y, left, top, right, bottom, by):
    shape = box(x, y, left, top, right, bottom)
    fx, fy = np.minimum(x - left, right - x), np.minimum(y - top, bottom - y)
    return np.maximum(shape, (by - fx - fy) * .7071)


def wire(picture, shape, width, seed, tone=-.06, period=48, force=1.0, cloud=1.0):
    """A thin round wire of brass along the edge of a shape, inside it. Kept low: this is the theme for a dark room."""
    at = np.abs(shape + width / 2) / (width / 2)
    return metal(picture, width * .5 * np.sqrt(np.clip(1 - at ** 2, 0, 1)), inside(shape) * (1 - inside(shape + width)) * force, seed=seed, tone=tone, period=period, cloud=cloud)


def shine(picture, shape, x, y, size, width=1.1, force=.22):
    """The cut edge of the glass catches the light at the top and the left."""
    edge = np.exp(-((shape + width) / (width * .6)) ** 2)
    return over(picture, colour("#cfe6df"), edge * np.where(x + y < size, 1, .28) * force)


@draws("glass", "page")
def _():
    picture = opaque(glass(301, 1920, 675, moved=True))
    return picture


@draws("glass", "ground")
def _():
    picture = opaque(np.clip(glass(311, 960, 576, moved=True) * 1.12, 0, 1))
    picture[..., 3] = .90
    return picture


@draws("glass", "plate")
def _():
    x, y, size, _, _ = nine(12, 96, 6)
    edge = chamfer(x, y, 0, 0, size, size, 5)
    picture = over(empty(size + 12, size + 12), colour("#000000"), shadow(inside(edge), 2.2, (1, 1.6), .5) * (1 - inside(edge)))
    picture = over(picture, pane(313, 48, x.shape), inside(edge) * .88)
    return wire(shine(picture, edge + 1.5, x, y, size), edge, 1.5, 315)


def corner(x, y):
    """A small volute with its leaf for the corner of a frame, in a square of 36 units; the same over both sides of the diagonal."""
    def half(u, v):
        stem = stroke(u, v, [(7.5, 7.5, .9), (12, 9.5, 1.0), (17, 10.2, 1.0), (22, 9.6, .8)])
        curl = stroke(u, v, scroll(22.5, 14.2, -np.pi / 2, 1.35, 4.6, .9, .85, .45))
        leaf = stroke(u, v, [(20, 9.6, .7), (26, 8.2, 1.25), (31.5, 8.6, .15)])
        bud = disc(u, v, 22.3, 14.2, 1.05)
        return np.minimum(np.minimum(stem, curl), np.minimum(leaf, bud))
    return np.minimum(half(x, y), half(y, x))


@draws("glass", "panel")
def _():
    x, y, size, fx, fy = nine(48, 144, 12)
    edge = chamfer(x, y, 0, 0, size, size, 8)
    picture = over(empty(size + 24, size + 24), colour("#000000"), shadow(inside(edge), 3, (1.5, 2.4), .55) * (1 - inside(edge)))
    picture = wire(shine(picture, edge + 2.1, x, y, size), edge, 2.1, 317, period=48)
    inner = chamfer(x, y, 5, 5, size - 5, size - 5, 8)
    # The inner line leaves the corner to its ornament.
    inner = np.where((fx < 24) & (fy < 24), 9, np.abs(inner) - .42)
    picture = metal(picture, bevel(inner, .5, .4), inside(inner), seed=319, tone=-.12, period=48)
    # Small enough to end before the rows and the texts of the panel.
    ornament = .7 * corner((fx - 1) / .7, (fy - 1) / .7)
    picture = over(picture, colour("#000000"), shadow(inside(ornament), .5, (.6, .8), .7))
    return metal(picture, bevel(ornament, .9, .8), inside(ornament), seed=321, tone=-.08, period=48)


@draws("glass", "edge")
def _():
    """The frame alone, without glass: the group a finger holds, the cells of the bag."""
    x, y, size, _, _ = nine(12, 48, 0)
    return wire(empty(size, size), box(x, y, 0, 0, size, size, 1), 1.5, 323)


@draws("glass", "row")
def _():
    x, y, size, _, _ = nine(9, 144, 0)
    edge = box(x, y, .6, .6, size - .6, size - .6, 1)
    picture = over(empty(size, size), colour("#9fb8ae"), inside(edge) * .065)
    picture = shine(picture, edge, x, y, size, .8, .08)
    return over(picture, colour("#9a7740"), inside(np.abs(y - size + 1) - .55) * .85)


@draws("glass", "grey")
def _():
    x, y, size, _, _ = nine(9, 144, 0)
    """A row that cannot be used now: its line at half the strength, its ground a step darker than the page."""
    edge = box(x, y, .6, .6, size - .6, size - .6, 1)
    picture = over(empty(size, size), colour("#000000"), inside(edge) * .24)
    return over(picture, colour("#8d7c5c"), inside(np.abs(y - size + 1) - .55) * .45)


@draws("glass", "hollow")
def _():
    x, y, size, _, _ = nine(12, 96, 0)
    return sunk(colour("#080808"), "#000000", "#a5834e", .72, x, y, size, 1)


# The accent of the dark glass is a cool gas light, for the focus, what is chosen and the signs of the buttons. Its frames are brass, and its lamps have the colours of the game.
GAS = [(0, "#030b12"), (.4, "#12344c"), (.7, "#1f5a80"), (1, "#5fa6d2")]
FLAME = [(0, "#04121c"), (.4, "#1c5480"), (.7, "#4a90bf"), (1, "#a4d8f4")]
HALO = "#70bae8"


def gaslight(shape, base):
    """Ribbed blue glass with the light turned low. It has no slow clouds, so a piece of any length and height joins the next without a seam."""
    x, _ = grid(shape[1] / FINE, 1)
    rib = np.cos((x[0] % 3) / 3 * 2 * np.pi)[None, :]
    value = base + .035 * rib + .030 * cover(noise(333, .5, 1.2, 48, 48), shape) + .018 * cover(noise(334, .2, .2, 48, 48), shape)
    return ramp(np.clip(value, 0, 1), GAS)


@draws("glass", "held")
def _():
    x, y, size, _, _ = nine(12, 144, 3)
    edge = chamfer(x, y, 0, 0, size, size, 4)
    return wire(over(empty(size + 6, size + 6), gaslight(x.shape, .30), inside(edge) * .62), edge, 2.1, 327, tone=.0)


draws("glass", "focus.off")(lambda: lit_pane(lambda shape, fold: unlit(gaslight(shape, .50 - .10 * np.exp(-fold / 2.4)))))
draws("glass", "focus.taken")(lambda: taken(lambda x, y, size: chamfer(x, y, -8, -8, size + 8, size + 8, 6),
                                           lambda x, y, size: inside(chamfer(x, y, -8, -8, size + 8, size + 8, 6)) * (1 - inside(chamfer(x, y, -4.4, -4.4, size + 4.4, size + 4.4, 4))),
                                           "#1b0c0a", ("#260704", "#a23a27", "#d9806c")))
draws("glass", "focus")(lambda: lit_pane(lambda shape, fold: gaslight(shape, .56 - .16 * np.exp(-fold / 2.4))))
# Under a thing the glass stays dark and only its rim glows, or a dark dagger would be lost on it.
draws("glass", "focus.thing")(lambda: lit_pane(lambda shape, fold: gaslight(shape, .10 + .46 * np.exp(-(fold / 2.6) ** 2))))


def unlit(glass_picture):
    """The ribbed glass with its lamp out: grey, with a little of the blue."""
    grey = glass_picture[..., :3].mean(-1, keepdims=True)
    return np.concatenate([glass_picture[..., :3] * .30 + grey * .70, glass_picture[..., 3:]], -1)


def cool(metal_picture):
    """Metal in the light of the accent: the frame of the focus and the arm of the D-pad that is meant."""
    return enamel(metal_picture, "#0a1a26", "#5b9cc6", "#d9eefa")


def lit_pane(ground):
    """A pane with a low lamp behind it, in a bright frame of its own: dark enough for the night, so its text is light."""
    x, y, size, _, _ = nine(18, 144, 9)
    outer = chamfer(x, y, -8, -8, size + 8, size + 8, 6)
    picture = over(empty(size + 18, size + 18), colour("#030506"), inside(outer) * .96)
    frame = cool(wire(empty(size + 18, size + 18), outer, 3.6, 329, tone=.06, cloud=0))
    picture = over(picture, frame[..., :3], frame[..., 3])
    edge = box(x, y, 0, 0, size, size, 1)
    fold = np.minimum(np.minimum(x, size - x), np.minimum(y, size - y))
    picture = over(picture, ground(x.shape, fold), inside(edge))
    return shine(picture, edge, x, y, size, 1, .30)


@draws("glass", "cell")
def _():
    x, y = grid(60, 60)
    fold = np.minimum(np.minimum(x, 60 - x), np.minimum(y, 60 - y))
    picture = opaque(np.clip(glass(335, 60, 60) * .62, 0, 1))
    return over(picture, colour("#6a5430"), np.exp(-(fold / .75) ** 2) * .85)


@draws("glass", "thing")
def _():
    x, y, size, _, _ = nine(6, 48, 0)
    edge = box(x, y, 0, 0, size, size, 1)
    picture = over(empty(size, size), np.clip(pane(337, 48, x.shape) * 1.7, 0, 1), inside(edge))
    picture = shine(picture, edge + .8, x, y, size, .8, .20)
    return wire(picture, edge, 1.2, 339, tone=-.05)


def ringed(tone):
    x, y = grid(72, 48)
    x, y = x - 3, y - 4
    face = box(x, y, 1, 1, 65, 39, 19)
    picture = over(empty(72, 48), colour("#000000"), shadow(inside(face), 1.2, (1, 1.4), .6))
    picture = over(picture, pane(341, 24, x.shape), inside(face))
    picture = shine(picture, face + 3, x, y * 2, 70, 1, .18)
    return wire(picture, face, 2.7, 343, tone=tone)


draws("glass", "sign")(lambda: ringed(-.02))
draws("glass", "sign.off")(lambda: dull(ringed(-.10)))
crosses("glass", "#0a1214", -.09, .12, cool)


@draws("glass", "divider")
def _():
    x, y = grid(9, 24)
    return over(empty(9, 24), colour("#86683a"), inside(np.abs(x - 4.5) - .55) * np.clip(np.minimum(y, 24 - y) / 8, 0, 1) * .95)


@draws("glass", "thumb")
def _():
    x, y = grid(18, 18)
    edge = box(x, y, 0, 0, 18, 18, 1)
    return wire(over(empty(18, 18), gaslight(x.shape, .62), inside(edge)), edge, 1.5, 355)


@draws("glass", "prompt")
def _():
    x, y = grid(48 + 48 + 12, 60)
    x, y = x - 6, y - 6
    picture = pane(345, 48, x.shape)
    return pill(x, y, 96, 48, [picture[..., i] for i in range(3)], .88, 1.5, -.06)



@draws("glass", "prompt.held")
def _():
    x, y = grid(48 + 48 + 12, 60)
    lit = gaslight(x.shape, .38)
    return pill(x - 6, y - 6, 96, 48, [lit[..., i] for i in range(3)], .96, 1.5, .02)


@draws("glass", "trough")
def _():
    x, y = grid(60, 9)
    hole = box(x, y, 0, 0, 60, 9, 1.5)
    return wire(over(empty(60, 9), colour("#020405"), inside(hole) * .95), hole, 1.2, 347, tone=-.10)




@draws("glass", "scroll")
def _():
    x, y = grid(18, 18)
    return over(over(empty(18, 18), colour("#020405"), inside(box(x, y, 0, 0, 18, 18, 1)) * .8), colour("#8d6a38"), inside(np.abs(box(x, y, .5, .5, 17.5, 17.5, 1)) - .35) * .7)



# ---- The way to the next level: a holder and ten lamps ------------------------------------------------------------------

# The light of the strip has the original's colours in every theme (owner, 2027-01-01): a red tube with a light core and an orange line with a light middle. Our own drawing; only the metal around it is the theme's.
RED = [(0, "#8c1611"), (.12, "#c81c13"), (.22, "#ff1010"), (.31, "#ff5151"), (.37, "#ffb4a8"), (.47, "#ffb4a8"), (.54, "#ff5151"), (.64, "#ff0f0f"), (.78, "#e00000"), (.90, "#a80000"), (1, "#6b0800")]
DULL = [(0, "#1c0c0a"), (.25, "#3a1715"), (.38, "#6e4040"), (.48, "#4a201e"), (.75, "#2c0f0e"), (1, "#120706")]
LINE = [(0, "#ffc87a"), (.45, "#ffc87a"), (.8, "#ff6a06"), (1.2, "#ff6a06"), (1.5, "#db4e06")]


def red_tube(theme, lit):
    """A lamp of the experience, 12 high: the glass of the tube, red and dull while it is dark."""
    x, y = grid(84, 24)
    x, y, picture = x - 6, y - 6, empty(84, 24)
    wooden = theme == "wood"
    body = box(x, y, 3, 1, 69, 11, 5) if wooden else chamfer(x, y, 0, 0, 72, 12, 2.4)
    down = np.clip((y - 1) / 10 if wooden else y / 12, 0, 1)
    if lit:
        picture = over(picture, colour("#ff1408"), np.exp(-(np.maximum(body, 0) / 3.2) ** 2) * .7)
    ends = np.clip(np.minimum(x - 3, 69 - x) / 7, 0, 1)
    picture = over(picture, ramp(down, RED if lit else DULL) * (.76 + .24 * ends)[..., None], inside(body))
    if not wooden:
        return wire(picture, body, 1.2, 483, tone=-.02 if lit else -.12)
    caps = np.minimum(box(x, y, 0, 0, 7.5, 12, 1.6), box(x, y, 64.5, 0, 72, 12, 1.6))
    return metal(picture, bevel(caps, 1.5, 1.1) + groove(np.minimum(x, 72 - x) - 5.2, .45, .5), inside(caps), seed=475, tone=.06, period=48)


def thin_line(theme, lit):
    """The line under the lamps, 6 high: a dark groove, and the same with the light in it."""
    x, y = grid(66, 12)
    x, y, picture = x - 3, y - 3, empty(66, 12)
    rim, hole = box(x, y, 0, 0, 60, 6, 1.6), box(x, y, 1.5, 1.5, 58.5, 4.5, .6)
    if lit:
        picture = over(picture, colour("#ff8c26"), np.exp(-(np.maximum(rim, 0) / 1.4) ** 2) * .34)
    if theme == "wood":
        picture = over(metal(picture, bevel(rim, 1.0, .7), inside(rim), seed=497, period=48, tone=-.06), colour("#0b0503"), inside(hole))
    else:
        picture = wire(over(picture, colour("#020405"), inside(rim) * .95), rim, 1.1, 499, tone=-.12)
    return over(picture, ramp(np.abs(y - 3), LINE), inside(hole)) if lit else picture


for look in THEMES:
    for lit in (True, False):
        draws(look, "long" if lit else "long.off")(lambda look=look, lit=lit: red_tube(look, lit))
        draws(look, "line" if lit else "line.off")(lambda look=look, lit=lit: thin_line(look, lit))


def holder(draw):
    """What the lamps and the line under them lie in, 30 high, with its two ends of 18."""
    high = 30
    x, y = grid(36 + 48 + 12, high + 12)
    return draw(empty(96, high + 12), x - 6, y - 6, high)


@draws("wood", "holder")
def _():
    def draw(picture, x, y, high):
        shape = box(x, y, 0, 0, 84, high, 4)
        picture = over(picture, colour("#000000"), shadow(inside(shape), 2, (1.4, 2), .55) * (1 - inside(shape)))
        hole = box(x, y, 10.5, 2.4, 73.5, high - 2.4, 2)
        rise = np.where(hole < 0, 0, bevel(shape, 1.8, 1.3))
        for cx, angle in ((5.4, .5), (78.6, 2.0)):
            rise_of, head = screw(x, y, cx, high / 2, 3.3, angle)
            rise = np.where(head < 0, 1.3 + rise_of, rise) + np.where(head >= 0, -.9 * np.exp(-(head / .6) ** 2), 0)
        picture = metal(picture, rise, inside(shape) * (1 - inside(hole)), seed=491, period=48)
        picture = over(picture, colour("#0b0503"), inside(hole) * .94)
        return over(picture, colour("#000000"), inside(hole) * np.clip(1 - (y - 2.4) / 4, 0, 1) * .7)
    return holder(draw)


@draws("glass", "holder")
def _():
    def draw(picture, x, y, high):
        shape = chamfer(x, y, 0, 0, 84, high, 6)
        picture = over(picture, colour("#000000"), shadow(inside(shape), 2.2, (1, 1.6), .5) * (1 - inside(shape)))
        picture = over(picture, pane(345, 48, x.shape), inside(shape) * .88)
        picture = wire(shine(picture, shape + 1.2, x * .2, y, high, .9, .2), shape, 1.3, 493)
        fx = np.minimum(x, 84 - x)
        mark = (np.abs(fx - 6) + np.abs(y - high / 2) - 2.6) * .7
        return metal(picture, bevel(mark, 1.2, .8), inside(mark), seed=495, period=48)
    return holder(draw)


# ---- The talk: no frames, a soft ground under what is said and one band under the answers -------------------------------------------

def soft(width, height, fade, strength, ground):
    """A ground whose edge fades out over so many units."""
    x, y = grid(width, height)
    fold = np.minimum(np.minimum(x, width - x), np.minimum(y, height - y))
    near = np.hypot(np.maximum(fade - np.minimum(x, width - x), 0), np.maximum(fade - np.minimum(y, height - y), 0))
    edge = np.clip(1 - near / fade, 0, 1)
    edge = edge * edge * (3 - 2 * edge)
    picture = empty(width, height)
    return over(picture, ground(x.shape), np.where(fold > 0, edge, 0) * strength)


def band(strength, ground):
    """Dark from below; its upper edge, 72 high, fades out."""
    x, y = grid(288, 252)
    edge = np.clip(y / 72, 0, 1)
    edge = edge * edge * (3 - 2 * edge)
    picture = over(empty(288, 252), ground(x.shape), edge * strength)
    return picture


def told(tone, mark):
    """An answer: a thin mark at its left and, in focus, a light that runs out to the right. 300 wide, 48 high; the middle repeats for a taller one."""
    x, y = grid(300, 48)
    fall = np.clip((300 - x) / 240, 0, 1)
    picture = over(empty(300, 48), colour(tone[0]), tone[1] * fall * fall * (3 - 2 * fall))
    return mark(picture, x, y)


def dark_wood(shape):
    board = wood(501, 288, 252, dark=.30, figure=.25)
    return np.stack([cover(board[..., i], shape) for i in range(3)], -1)


draws("wood", "speech")(lambda: soft(144, 144, 48, .86, lambda shape: colour("#120905")))
draws("wood", "band")(lambda: band(.87, dark_wood))


def rod(tone, off=False):
    """A rod of brass; that of an answer that cannot be given is old and dull."""
    def mark(picture, x, y):
        shape = box(x, y, 0, 2, 5, 46, 1.5)
        if off:
            old = dull(metal(empty(300, 48), bevel(shape, 2, 1.5), inside(shape), seed=503, tone=tone, period=48))
            return over(picture, old[..., :3], old[..., 3])
        return metal(picture, bevel(shape, 2, 1.5), inside(shape), seed=503, tone=tone, period=48)
    return mark


draws("wood", "answer.focus")(lambda: told(("#c98f3c", .17), rod(.10)))
draws("wood", "answer.focus.off")(lambda: told(("#c98f3c", .08), rod(.10)))
draws("wood", "answer.off")(lambda: told(("#c98f3c", 0), rod(-.10, True)))
draws("glass", "speech")(lambda: soft(144, 144, 48, .90, lambda shape: colour("#070b0d")))
draws("glass", "band")(lambda: band(.92, lambda shape: sheet_of_glass(shape) * .8))


def sheet_of_glass(shape):
    return glass(505, 288, 252)


def lit_mark(low=1.0):
    def mark(picture, x, y):
        edge = box(x, y, 1, 3, 5, 45, 1)
        picture = over(picture, colour(HALO), np.exp(-(np.maximum(edge, 0) / 2.4) ** 2) * .3 * (x > .2) * low)
        return over(picture, ramp(np.clip(.78 + .1 * np.cos(y * 2 * np.pi / 3), 0, 1), FLAME), inside(edge) * low)
    return mark


draws("glass", "answer.focus")(lambda: told((HALO, .13), lit_mark()))
draws("glass", "answer.focus.off")(lambda: told((HALO, .06), lit_mark()))
draws("glass", "answer.off")(lambda: told((HALO, 0), lit_mark(.45)))


# ---- The mark before a choice: a bezel, empty or with a light in it --------------------------------------------------------------

def mark(theme, on):
    x, y = grid(30, 30)
    x, y = x - 15, y - 15
    rim = np.hypot(x, y) - 12
    hole = np.hypot(x, y) - 9
    picture = over(empty(30, 30), colour("#000000"), shadow(inside(rim), 1, (.8, 1.2), .5) * (1 - inside(rim)))
    picture = over(picture, colour("#0b0503" if theme == "wood" else "#020405"), inside(rim))
    if on:
        bead = np.hypot(x, y) - 6.2
        if theme == "wood":
            lit = [(0, "#5a1c04"), (.35, "#cf6412"), (.62, "#ffb043"), (.85, "#ffe09a"), (1, "#fff6d8")]
            picture = over(picture, colour("#ff9426"), np.exp(-(np.maximum(bead, 0) / 1.6) ** 2) * .55 * inside(hole))
        else:
            lit = [(0, "#2a1403"), (.4, "#9a5f1c"), (.7, "#dca049"), (1, "#f6d08c")]
            picture = over(picture, colour("#c47f28"), np.exp(-(np.maximum(bead, 0) / 1.6) ** 2) * .5 * inside(hole))
        value = .82 - .42 * (np.hypot(x + 1.4, y + 1.8) / 7) ** 2
        picture = over(picture, ramp(np.clip(value, 0, 1), lit), inside(bead))
    ring = inside(rim) * (1 - inside(hole))
    at = np.abs(rim + 1.5) / 1.5
    return metal(picture, 1.3 * np.sqrt(np.clip(1 - at ** 2, 0, 1)), ring, seed=601, tone=.06 if theme == "wood" else -.02, period=48)


for _theme in ("wood", "glass"):
    for _on in (True, False):
        draws(_theme, "mark.on" if _on else "mark")(lambda theme=_theme, on=_on: mark(theme, on))


# ---- The line under a fact: the divider of the tabs, lying -----------------------------------------------------------------------

@draws("wood", "rule")
def _():
    x, y = grid(96, 6)
    ends = np.clip(np.minimum(x, 96 - x) / 22, 0, 1)
    picture = over(empty(96, 6), colour("#050201"), np.exp(-((y - 2.2) / .7) ** 2) * ends * .7)
    return over(picture, colour("#a9803f"), inside(np.abs(y - 3.6) - .6) * ends * .8)


@draws("glass", "rule")
def _():
    x, y = grid(96, 6)
    return over(empty(96, 6), colour("#86683a"), inside(np.abs(y - 3) - .55) * np.clip(np.minimum(x, 96 - x) / 22, 0, 1) * .9)


for theme in THEMES:
    for name, draw in paper.DRAWN.items():
        draws(theme, name)(lambda draw=draw, tone=paper.TONES[theme]: draw(tone))
for _theme in THEMES:
    for _name in instruments.PARTS:
        draws(_theme, _name)(lambda theme=_theme, name=_name: instruments.draw(theme, name))
    for _name in jewels.PARTS:
        draws(_theme, _name)(lambda theme=_theme, name=_name: jewels.draw(theme, name))


def make(job):
    out, theme, name = job
    stretch, cut, beyond, width, height = PARTS[name]
    picture = reduce(DRAWN[theme, name](), FINE // MASTER)
    if picture.shape[:2] != (height * MASTER, width * MASTER):
        raise ValueError(f"{theme} {name}: {picture.shape[1] / MASTER} x {picture.shape[0] / MASTER}, the manifest says {width} x {height}")
    Image.fromarray((np.clip(picture, 0, 1) * 255 + .5).astype(np.uint8), "RGBA").save(out / "themes" / theme / (name + ".png"), optimize=True)


def write(out, only):
    missing = [(theme, name) for theme in THEMES for name in PARTS if (theme, name) not in DRAWN]
    strange = [key for key in DRAWN if key[0] not in THEMES or key[1] not in PARTS]
    if missing or strange:
        raise ValueError(f"parts without a picture {missing}, pictures without a part {strange}")
    out = pathlib.Path(out)
    for theme in THEMES:
        (out / "themes" / theme).mkdir(parents=True, exist_ok=True)
    jobs = [(out, theme, name) for theme, name in DRAWN if not only or theme in only or name in only]
    jobs.sort(key=lambda job: job[2] not in ("page", "ground"))
    with multiprocessing.Pool(6) as pool:
        for _ in pool.imap_unordered(make, jobs):
            pass
    rows = {name: {"stretch": stretch, "cut": cut, "out": beyond, "size": [width, height]} for name, (stretch, cut, beyond, width, height) in PARTS.items()}
    (out / "parts.json").write_text(json.dumps(rows, indent=1) + "\n")


if __name__ == "__main__":
    words = sys.argv[1:]
    elsewhere = words and words[0] not in THEMES and words[0] not in PARTS
    write(words[0] if elsewhere else KIT, words[1:] if elsewhere else words)
