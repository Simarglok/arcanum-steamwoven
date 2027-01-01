"""The parts the launcher adds to the kit: python launcher_parts.py OUT, after python parts.py OUT. Writes them beside the others and the whole manifest anew.

A part is added here only where no part of the kit fits (docs/ui/console-interface/launcher-look.md says why for each). Everything is drawn from
numbers, as the rest of the kit: the letters of the name are built from stems, wedges and bows below, the picture from polygons and curves. No
font, no picture and nothing of the original game was read.
"""
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage
from scipy.interpolate import CubicSpline

import launcher_picture  # noqa: F401  (draws the picture of the first page)
import parts
from parts import bevel, box, brass, chamfer, colour, cover, disc, draws, ember, empty, glass, grid, groove, inside, metal, noise, over, pane, ramp, segment, shadow, stroke, wire, wood
from surface import FINE

PICTURE = (launcher_picture.WIDTH, launcher_picture.HEIGHT)
TITLE = (648, 66)
parts.PARTS.update({
    "mark": ("fixed", 0, 3, 30, 30), "mark.on": ("fixed", 0, 3, 30, 30), "rule": ("three", 24, 0, 96, 6),
    "title": ("fixed", 0, 0) + TITLE, "picture": ("fixed", 0, 0) + PICTURE,
})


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


# ---- The name: letters of our own, with thick and thin strokes, wedges for feet and a spur at half height -------------------------

THICK, THIN = .205, .062


class Pen:
    """Draws letters into a mask; lengths are parts of the height of a capital, y runs down from its top."""

    def __init__(self, width, height, unit, over_by=3):
        self.by = over_by
        self.image = Image.new("L", (round(width * FINE * over_by), round(height * FINE * over_by)))
        self.draw, self.unit, self.x, self.y = ImageDraw.Draw(self.image), unit, 0, 0

    def at(self, x, y):
        scale = FINE * self.by
        return (self.x + x * self.unit) * scale, (self.y + y * self.unit) * scale

    def shape(self, *points, fill=255):
        self.draw.polygon([self.at(*point) for point in points], fill=fill)

    def stem(self, x, width, top=0.0, bottom=1.0, head=True, foot=True, spur=True):
        """An upright stroke that widens into a wedge at its ends and carries a small spur on both sides at its middle."""
        self.shape((x, top), (x + width, top), (x + width, bottom), (x, bottom))
        reach, rise = .085, .13
        if head:
            self.shape((x - reach, top), (x + width + reach, top), (x + width, top + rise), (x, top + rise))
        if foot:
            self.shape((x - reach, bottom), (x + width + reach, bottom), (x + width, bottom - rise), (x, bottom - rise))
        if spur:
            middle = (top + bottom) / 2
            self.shape((x - .05, middle), (x, middle - .065), (x, middle + .065))
            self.shape((x + width + .05, middle), (x + width, middle - .065), (x + width, middle + .065))

    def slant(self, x0, y0, x1, y1, width):
        """A slanting stroke whose ends are cut level; width is measured along the line."""
        self.shape((x0, y0), (x0 + width, y0), (x1 + width, y1), (x1, y1))

    def wedge(self, x, width, y, up):
        """The foot (or head) of a slanting stroke."""
        rise = -.10 if up else .10
        self.shape((x - .085, y), (x + width + .085, y), (x + width * .8, y + rise), (x + width * .2, y + rise))

    def bow(self, x, width, top, bottom, thick_left, thick_right, start=0, end=360, fill=255):
        """A ring that is thick at its sides and thin above and below, between two angles (0 is the right, clockwise)."""
        cx, cy, rx, ry = x + width / 2, (top + bottom) / 2, width / 2, (bottom - top) / 2
        angles = np.radians(np.linspace(start, end, 160))
        outer = [(cx + rx * np.cos(a), cy + ry * np.sin(a)) for a in angles]
        left, right = x + thick_left, x + width - thick_right
        ix, iw, ih = (left + right) / 2, (right - left) / 2, ry - THIN * .85
        inner = [(ix + iw * np.cos(a), cy + ih * np.sin(a)) for a in angles]
        self.shape(*outer, *reversed(inner), fill=fill)


def a(pen):
    pen.slant(.43, 0, .07, 1, THIN * 1.15)
    pen.slant(.37, 0, .69, 1, THICK * 1.05)
    pen.wedge(.07, THIN * 1.15, 1, True)
    pen.wedge(.69, THICK * 1.05, 1, True)
    pen.shape((.24, .63), (.66, .63), (.68, .69), (.22, .69))
    pen.shape((.40, .66), (.455, .575), (.51, .66), (.455, .745))
    return 1.0


def c(pen):
    pen.bow(0, .92, -.012, 1.012, THICK * 1.08, THICK, 42, 318)
    # The two ends: a beak above and a thin one below.
    pen.shape((.80, .02), (.855, .02), (.855, .37), (.80, .37), (.70, .14))
    pen.shape((.86, .70), (.80, .66), (.72, .86), (.80, .86))
    pen.shape((-.05, .5), (0.01, .435), (0.01, .565))
    return .90


def e(pen):
    pen.stem(.085, THICK)
    pen.shape((.08, 0), (.70, 0), (.72, .30), (.675, .30), (.60, THIN), (.08, THIN))
    pen.shape((.08, 1), (.72, 1), (.76, .68), (.715, .68), (.62, 1 - THIN), (.08, 1 - THIN))
    pen.shape((.2, .5 - THIN / 2), (.52, .5 - THIN / 2), (.55, .36), (.59, .36), (.59, .64), (.55, .64), (.52, .5 + THIN / 2), (.2, .5 + THIN / 2))
    return .80


def m(pen):
    pen.stem(.10, THIN * 1.15, spur=False)
    pen.slant(.06, 0, .47, .97, THICK * 1.05)
    pen.slant(.94, 0, .56, .97, THIN * 1.1)
    pen.stem(.94, THICK)
    return 1.24


def n(pen):
    pen.stem(.10, THIN * 1.15, spur=False)
    pen.slant(.05, 0, .71, 1, THICK * 1.05)
    pen.stem(.82, THIN * 1.15, foot=False, spur=False)
    return .98


def o(pen):
    pen.bow(0, .98, -.012, 1.012, THICK * 1.08, THICK * 1.08)
    for x, way in ((0.01, -1), (.97, 1)):
        pen.shape((x + .06 * way, .5), (x, .435), (x, .565))
    return .98


def r(pen):
    pen.stem(.085, THICK)
    pen.bow(.0, .76, 0, .55, THICK, THICK, -90, 90)
    pen.shape((.2, 0), (.40, 0), (.40, THIN * .9), (.2, THIN * .9))
    pen.shape((.2, .55), (.40, .55), (.40, .55 - THIN * .9), (.2, .55 - THIN * .9))
    pen.slant(.36, .53, .66, 1, THICK * 1.05)
    pen.shape((.60, 1), (.95, 1), (.95, .955), (.84, .90))
    return .94


def s(pen):
    # The spine, from the upper end to the lower one: points and half the width across it.
    path = [(.665, .20), (.56, .065), (.37, .035), (.20, .09), (.125, .235), (.185, .375), (.36, .475), (.53, .575), (.615, .735), (.545, .90), (.36, .965), (.165, .93), (.06, .79)]
    wide = [.030, .032, .034, .062, .092, .108, .112, .108, .092, .062, .034, .032, .030]
    t, fine = np.arange(len(path)), np.linspace(0, len(path) - 1, 400)
    xs, ys, ws = (CubicSpline(t, values)(fine) for values in ([p[0] for p in path], [p[1] for p in path], wide))
    for x, y, w in zip(xs, ys, ws):
        (left, top), (right, bottom) = pen.at(x - w, y - w), pen.at(x + w, y + w)
        pen.draw.ellipse((left, top, right, bottom), fill=255)
    pen.shape((.625, .03), (.68, .03), (.70, .34), (.655, .34), (.57, .10))
    pen.shape((.045, .66), (.09, .66), (.175, .90), (.10, .97), (.04, .97))
    return .74


def t(pen):
    pen.stem(.29, THICK, head=False)
    pen.shape((0, 0), (.785, 0), (.81, .30), (.765, .30), (.68, THIN), (.105, THIN), (.02, .30), (-.025, .30))
    return .785


def u(pen):
    pen.stem(.085, THICK, bottom=.66, foot=False, spur=False)
    pen.stem(.74, THIN * 1.15, bottom=.66, foot=False, spur=False)
    pen.bow(.085, .74 + THIN * 1.15 - .085, .31, 1.012, THICK, THIN * 1.15, 0, 180)
    pen.shape((.035, .42), (.085, .355), (.085, .485))
    return .92


def v(pen):
    pen.slant(.06, 0, .40, 1, THICK * 1.05)
    pen.slant(.80, 0, .47, 1, THIN * 1.1)
    pen.wedge(.06, THICK * 1.05, 0, False)
    pen.wedge(.80, THIN * 1.1, 0, False)
    return .92


def w(pen):
    pen.slant(.06, 0, .36, 1, THICK * 1.05)
    pen.slant(.66, .0, .43, 1, THIN * 1.1)
    pen.slant(.58, 0, .88, 1, THICK * 1.05)
    pen.slant(1.25, 0, .95, 1, THIN * 1.1)
    pen.wedge(.06, THICK * 1.05, 0, False)
    pen.wedge(.58, THICK * 1.05, 0, False)
    pen.wedge(1.25, THIN * 1.1, 0, False)
    return 1.37


LETTERS = {"A": a, "C": c, "E": e, "M": m, "N": n, "O": o, "R": r, "S": s, "T": t, "U": u, "V": v, "W": w}
# What stands nearer than the usual gap, in parts of the height of a capital.
NEARER = {"RC": -.02, "CA": -.07, "TE": -.02, "EA": -.05, "AM": -.03, "MW": -.02, "WO": -.02, "OV": -.035, "VE": .0, "EN": -.05, "ST": -.02, "AN": -.03}


def written(width, height, words, capital, small, left, base, gap=.115, space=.62):
    """The mask of the words, each with a tall first letter, and where the writing ends."""
    pen = Pen(width, height, small)
    at = left
    for word in words:
        for place, letter in enumerate(word):
            pen.unit = capital if place == 0 else small
            pen.x, pen.y = at, base - pen.unit
            wide = LETTERS[letter](pen)
            at += wide * pen.unit + (gap + NEARER.get(word[place:place + 2], 0)) * small
        at += space * small
    mask = np.asarray(pen.image, float) / 255
    by = pen.by
    return mask, by, at - (space + gap) * small


def distance(mask, by):
    """The distance to the edge of a mask in units, below 0 inside, at FINE pixels a unit."""
    whole = mask > .5
    far = ndimage.distance_transform_edt(~whole) - ndimage.distance_transform_edt(whole)
    rows, columns = far.shape[0] // by, far.shape[1] // by
    return far[:rows * by, :columns * by].reshape(rows, by, columns, by).mean((1, 3)) / (by * FINE)


def braid(x, y, left, right, middle, high, wave):
    """Two threads that cross over and under each other, and where the first lies above."""
    fade = np.clip(np.minimum(x - left, right - x) / 40, 0, 1)
    phase = (x - left) / wave * np.pi
    one, other = (np.abs(y - middle - way * high * np.sin(phase)) * np.cos(np.arctan(high * np.pi / wave * np.cos(phase))) for way in (1, -1))
    upper = np.sin(phase + np.pi / 2) * 1.0
    return one, other, (np.floor((x - left) / wave + .5) % 2) == 0, fade * ((x > left) & (x < right)), upper


def title(theme):
    width, height = TITLE
    mask, by, end = written(width, height, ("ARCANUM", "STEAMWOVEN"), 43, 33, 5, 47)
    if end > width - 4:
        raise ValueError(f"the name ends at {end:.0f} of {width}")
    shape = distance(mask, by)
    x, y = grid(width, height)
    picture = empty(width, height)
    alpha = inside(shape)
    picture = over(picture, colour("#000000"), shadow(alpha, 1.3, (1.2, 1.7), .8) * (1 - alpha))
    if theme == "wood":
        picture = metal(picture, bevel(shape, 1.9, 1.5), alpha, seed=611, tone=.13, cloud=.5)
    else:
        picture = metal(picture, bevel(shape, 1.1, .7), alpha, seed=613, tone=-.03, cloud=.5)
    # Two threads woven into each other under the name.
    one, other, first, fade, _ = braid(x, y, 5, end, 58, 2.7, 17)
    half = .95 if theme == "wood" else .7
    for over_it in (False, True):
        for thread, mine in ((one, first), (other, ~first)):
            d = thread - half
            here = inside(d) * fade * (mine if over_it else 1)
            if over_it:
                picture[..., 3] *= 1 - np.clip(inside(d - 1.0) * mine * (y > 50) * (1 - inside(d)), 0, 1)
            picture = metal(picture, half * np.sqrt(np.clip(1 - (thread / half) ** 2, 0, 1)), here, seed=615, tone=.02 if theme == "wood" else -.10, period=48)
    return picture


draws("wood", "title")(lambda: title("wood"))
draws("glass", "title")(lambda: title("glass"))


if __name__ == "__main__":
    new = sys.argv[2:] or ["mark", "mark.on", "rule", "title", "picture"]
    parts.write(sys.argv[1], new)
