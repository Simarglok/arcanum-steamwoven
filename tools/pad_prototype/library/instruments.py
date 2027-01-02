"""The instruments of the character's sheet in `proposed/` (ARC-GPAD-7117): our own drawings after the kinds of the original's window, in the metal of the kit. For each theme:
  dial, dial.needle                             the alignment: a round face with its scale, and the needle that stands upright on it
  scale, scale.pointer, mark.magick, mark.gear  the aptitude: a lying scale, its pointer, and what stands at its two ends
  mark.heart, mark.cross                        health and fatigue
  glass, glass.red, glass.plan                  the value of a skill: an empty glass tube, a full one, and one with what is planned
  group.fight, group.thief, group.social, group.tech, sign.plain   a sign for each group of skills, and the stand-in until a line has its own (#7116)
Drawn from numbers alone, no pixel of the original. Needs Pillow, NumPy and SciPy.
Usage: python3 tools/pad_prototype/library/instruments.py [OUT FOLDER]
"""
from __future__ import annotations

from math import cos, pi, sin
from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

from lamps import BRASS, HERE, colour, picture, ramp

FINE = 4
FACE = {"wood": ("#b9a67c", "#e2d3ab", "#2a1a0c"), "glass": ("#0a1519", "#1b2c33", "#cfd8d6")}  # of a dial: its rim, its middle, its ink
ENAMEL = {"wood": ("#120a05", "#3a2415"), "glass": ("#070e11", "#1f3138")}
HEART, CROSS = ("#4a0606", "#c81818", "#ff6a58"), ("#0a0a4e", "#2a2ad8", "#8c96ff")
RED, PLAN = ("#5c0705", "#e01510", "#ffa294"), ("#5a2405", "#e0661a", "#ffc08a")


class Sheet:
    """A drawing `FINE` times as large as the picture; shapes are masks, laid one over the other with their colours."""

    def __init__(self, wide: int, high: int) -> None:
        self.wide, self.high = wide * FINE, high * FINE
        self.rows, self.columns = (np.mgrid[0:self.high, 0:self.wide] + .5) / FINE
        self.values, self.alpha = np.zeros((self.high, self.wide, 3)), np.zeros((self.high, self.wide))
        noise = np.random.default_rng(7117).normal(size=(self.high, self.wide))
        self.grain = ndimage.gaussian_filter(noise, (.5 * FINE, 2.2 * FINE)) * FINE * .28  # fine scratches along the metal

    def mask(self, draw) -> np.ndarray:
        image = Image.new("L", (self.wide, self.high))
        pen = ImageDraw.Draw(image)
        draw(pen, lambda *points: [(x * FINE, y * FINE) for x, y in points])
        return np.asarray(image) > 127

    def ring(self, x: float, y: float, outer: float, inner: float = 0) -> np.ndarray:
        far = np.hypot(self.columns - x, self.rows - y)
        return (far <= outer) & (far >= inner)

    def lay(self, mask: np.ndarray, values: np.ndarray, share: float = 1.) -> None:
        part = (mask * share)[..., None]
        whole = part + self.alpha[..., None] * (1 - part)
        self.values = np.where(whole > 0, (values * part + self.values * self.alpha[..., None] * (1 - part)) / whole.clip(1e-6), 0)
        self.alpha = whole[..., 0]

    def relief(self, mask: np.ndarray, bevel: float) -> np.ndarray:
        """0 to 1: how much light falls on a raised shape with a rounded edge, from the upper left."""
        high = np.sqrt((ndimage.distance_transform_edt(mask) / FINE / bevel).clip(0, 1)) * bevel
        down, across = np.gradient(ndimage.gaussian_filter(high, .5 * FINE), 1 / FINE)
        return (.5 + .32 * (down + across)).clip(0, 1)

    def metal(self, theme: str, mask: np.ndarray, bevel: float, base: float = 0.) -> None:
        dark, middle, light = BRASS[theme][0]
        self.shade(mask, bevel)
        self.lay(mask, ramp([(0, dark), (.52, middle), (1, light)], (self.relief(mask, bevel) + base + .09 * self.grain).clip(0, 1)))

    def shade(self, mask: np.ndarray, deep: float) -> None:
        """What a raised shape throws to the lower right, on what lies there already."""
        moved = ndimage.shift(mask.astype(float), deep * FINE * .5, order=0)
        soft = ndimage.gaussian_filter(moved, deep * FINE * .35) * (self.alpha > .5) * .7
        self.values *= 1 - soft[..., None]

    def done(self) -> Image.Image:
        box = lambda a: a.reshape(self.high // FINE, FINE, self.wide // FINE, FINE, -1).mean((1, 3))
        share = box(self.alpha[..., None])
        return picture(np.concatenate([box(self.values * self.alpha[..., None]) / share.clip(1e-6), share * 255], -1))


def face(sheet: Sheet, theme: str, mask: np.ndarray, far: np.ndarray) -> None:
    edge, middle, _ = FACE[theme]
    stain = ndimage.gaussian_filter(np.random.default_rng(3).normal(size=mask.shape), 7 * FINE)
    sheet.lay(mask, ramp([(0, middle), (.62, middle), (1, edge)], (far + .05 * stain / stain.std()).clip(0, 1)))


def dial(theme: str) -> Image.Image:
    """300 x 300 pixels. The scale goes from -100 at the left over 0 at the top to 100 at the right, 65 degrees to each side; dark deeds at the left end, bright ones at the right."""
    s, c = Sheet(300, 300), 150.
    far = np.hypot(s.columns - c, s.rows - c)
    s.metal(theme, s.ring(c, c, 148, 120), 13)
    face(s, theme, s.ring(c, c, 124), far / 124)
    s.lay(s.ring(c, c, 125, 118), np.zeros(3), .35)
    ink = colour(FACE[theme][2])

    def marks(pen, at):
        for v in range(-100, 101, 10):
            a = v / 100 * 65 * pi / 180
            long = 22 if v % 50 == 0 else 12
            pen.line(at((c + 104 * sin(a), 170 - 104 * cos(a)), (c + (104 - long) * sin(a), 170 - (104 - long) * cos(a))), fill=255, width=round((4 if v % 50 == 0 else 2.2) * FINE))
    s.lay(s.mask(marks), ink)
    arc = np.arctan2(s.columns - c, 170 - s.rows)
    reach = np.hypot(s.columns - c, s.rows - 170)
    s.lay((np.abs(arc) < 65 * pi / 180) & (np.abs(reach - 107) < 1.4), ink)
    for side, fill in ((-1, "#15100c"), (1, "#f7f0dc")):
        x, y = c + side * 74, 178.
        s.metal(theme, s.ring(x, y, 13), 4)
        s.lay(s.ring(x, y, 9), colour(fill))
    s.metal(theme, s.ring(c, 170, 14), 7)
    for edge, fill in ((6, None), (0, "#0b0806")):  # the window of the number
        window = s.mask(lambda pen, at: pen.rounded_rectangle([*at((108 - edge, 206 - edge))[0], *at((192 + edge, 244 + edge))[0]], 4 * FINE, fill=255))
        if fill:
            s.lay(window, colour(fill))
        else:
            s.metal(theme, window, 5)
    return s.done()


def needle(theme: str) -> Image.Image:
    """40 x 200 pixels, upright; it turns round the point 100 pixels from the top in the middle, its lower half is empty."""
    s = Sheet(40, 200)
    shape = s.mask(lambda pen, at: pen.polygon(at((20, 4), (25.5, 84), (23, 108), (17, 108), (14.5, 84)), fill=255))
    steel = ("#0e0d0c", "#3a3836", "#9a948a") if theme == "wood" else ("#5e6a6c", "#c8d2d0", "#ffffff")
    s.lay(shape, ramp([(0, steel[0]), (.5, steel[1]), (1, steel[2])], s.relief(shape, 5)))
    s.metal(theme, s.ring(20, 100, 11), 6)
    return s.done()


def scale(theme: str) -> Image.Image:
    """480 x 56 pixels: the face lies from 12 to 468, the strokes from 24 to 456, technology at the left."""
    s = Sheet(480, 56)
    outer = s.mask(lambda pen, at: pen.rounded_rectangle([*at((2, 4))[0], *at((478, 52))[0]], 9 * FINE, fill=255))
    inner = s.mask(lambda pen, at: pen.rounded_rectangle([*at((12, 14))[0], *at((468, 42))[0]], 3 * FINE, fill=255))
    s.metal(theme, outer, 6)
    face(s, theme, inner, np.abs(s.columns - 240) / 250)
    s.lay(inner & (s.rows < 17), np.zeros(3), .35)

    def marks(pen, at):
        for i in range(21):
            x, long = 24 + 21.6 * i, 22 if i % 5 == 0 else 12
            pen.line(at((x, 41), (x, 41 - long)), fill=255, width=round((3.4 if i % 5 == 0 else 2) * FINE))
    s.lay(s.mask(marks), colour(FACE[theme][2]))
    return s.done()


def pointer(theme: str) -> Image.Image:
    s = Sheet(36, 44)
    shape = s.mask(lambda pen, at: pen.polygon(at((4, 3), (32, 3), (32, 14), (18, 41), (4, 14)), fill=255))
    dark = ndimage.binary_dilation(shape, iterations=round(1.5 * FINE))
    s.lay(dark, np.zeros(3) + 8)
    s.metal(theme, shape, 6, .10)
    return s.done()


def gear(s: Sheet, x: float, y: float, r: float, teeth: int = 9) -> np.ndarray:
    turn, far = np.arctan2(s.rows - y, s.columns - x), np.hypot(s.columns - x, s.rows - y)
    return (far <= r * (.80 + .20 * (np.cos(turn * teeth) > -.1))) & (far >= r * .30) & ~((far > r * .44) & (far < r * .60) & (np.cos(turn * 5) < .55))


def star(s: Sheet, x: float, y: float, r: float) -> np.ndarray:
    """The mark of magick: a star of eight rays round an open ring."""
    turn, far = np.arctan2(s.rows - y, s.columns - x), np.hypot(s.columns - x, s.rows - y)
    long, short = np.abs(np.cos(2 * turn)) ** 9, np.abs(np.sin(2 * turn)) ** 12
    return ((far <= r * (.40 + .60 * np.maximum(long, .62 * short))) & (far >= r * .17)) & ~((far > r * .30) & (far < r * .385))


def plain_mark(theme: str, shape) -> Image.Image:
    s = Sheet(80, 80)
    mask = shape(s)
    s.lay(ndimage.binary_dilation(mask, iterations=2 * FINE), np.zeros(3) + 6, .8)
    s.metal(theme, mask, 5, .05)
    return s.done()


def jewel(theme: str, shape, glass: tuple[str, str, str]) -> Image.Image:
    """A piece of coloured glass in a rim of metal."""
    s = Sheet(80, 80)
    mask = shape(s)
    inner = ndimage.distance_transform_edt(mask) > 6 * FINE
    s.metal(theme, mask, 4)
    light = s.relief(inner, 11)
    s.lay(inner, ramp([(0, glass[0]), (.5, glass[1]), (.85, glass[1]), (1, glass[2])], light))
    s.lay(inner & ~ndimage.binary_erosion(inner, iterations=FINE), np.zeros(3), .5)
    return s.done()


def heart(s: Sheet) -> np.ndarray:
    x, y = (s.columns - 40) / 30, (43 - s.rows) / 30
    return (x ** 2 + (y * 1.02 - .10) ** 2 - .80) ** 3 - 1.15 * x ** 2 * (y * 1.02 - .10 + .12) ** 3 <= 0


def cross(s: Sheet) -> np.ndarray:
    x, y = np.abs(s.columns - 40), np.abs(s.rows - 40)
    return (x <= 13.5) & (y <= 36) | (y <= 13.5) & (x <= 36)


def tube(theme: str, fill: tuple[str, str, str] | None) -> Image.Image:
    """120 x 40 pixels, of which 16 at each end keep their shape: a cap of metal, and glass between them."""
    s = Sheet(120, 40)
    v = ((s.rows - 7) / 26).clip(0, 1)
    glass = (s.columns > 9) & (s.columns < 111) & (s.rows > 7) & (s.rows < 33)
    dark = ENAMEL[theme]
    stops = [(0, fill[0]), (.18, fill[1]), (.30, fill[2]), (.40, fill[1]), (.78, fill[1]), (1, fill[0])] if fill else [(0, "#000000"), (.16, dark[0]), (.27, "#8b867a"), (.36, dark[1]), (.72, dark[0]), (.90, dark[1]), (1, "#000000")]
    s.lay(s.mask(lambda pen, at: pen.rounded_rectangle([*at((6, 5))[0], *at((114, 35))[0]], 3 * FINE, fill=255)), colour(BRASS[theme][0][1]) * .8)
    s.lay(glass, ramp(stops, v))
    for left in (1, 109):
        cap = s.mask(lambda pen, at: pen.rounded_rectangle([*at((left, 1))[0], *at((left + 10, 39))[0]], 2.5 * FINE, fill=255))
        s.metal(theme, cap, 4)
    return s.done()


def medal(theme: str, shape=None) -> Image.Image:
    """88 x 88 pixels: a dark field in a ring of metal, and the sign raised on it."""
    s, c = Sheet(88, 88), 44.
    far = np.hypot(s.columns - c, s.rows - c)
    s.metal(theme, s.ring(c, c, 42, 33), 5)
    s.lay(s.ring(c, c, 34.5), ramp([(0, ENAMEL[theme][1]), (1, ENAMEL[theme][0])], (far / 34).clip(0, 1)))
    if shape:
        s.metal(theme, shape(s), 3.4, .12)
    return s.done()


def swords(s: Sheet) -> np.ndarray:
    def draw(pen, at):
        for k in (-1, 1):
            spot = lambda along, side: (44 + k * (along * .7071 - side * .7071), 44 + along * -.7071 - side * .7071)
            pen.polygon(at(spot(29, 0), spot(23, 3.2), spot(-11, 3.2), spot(-11, -3.2), spot(23, -3.2)), fill=255)
            pen.polygon(at(spot(-10, 9), spot(-14, 9), spot(-14, -9), spot(-10, -9)), fill=255)
            pen.polygon(at(spot(-14, 2.4), spot(-25, 2.4), spot(-25, -2.4), spot(-14, -2.4)), fill=255)
    return s.mask(draw)


def half_mask(s: Sheet) -> np.ndarray:
    def draw(pen, at):
        pen.polygon(at((16, 35), (30, 31), (44, 35), (58, 31), (72, 35), (69, 49), (58, 57), (49, 52), (44, 46), (39, 52), (30, 57), (19, 49)), fill=255)
        for x in (31, 57):
            pen.polygon(at((x - 8, 43), (x - 2, 39), (x + 7, 42), (x + 2, 47), (x - 5, 47)), fill=0)
    return s.mask(draw)


def speech(s: Sheet) -> np.ndarray:
    def draw(pen, at):
        pen.rounded_rectangle([*at((19, 24))[0], *at((69, 55))[0]], 9 * FINE, fill=255)
        pen.polygon(at((30, 52), (46, 52), (29, 68)), fill=255)
        for y, end in ((34, 60), (43, 52)):
            pen.line(at((28, y), (end, y)), fill=0, width=round(3.6 * FINE))
    return s.mask(draw)


def instruments() -> dict[str, Image.Image]:
    made = {}
    for theme in ("wood", "glass"):
        parts = {"dial": dial(theme), "dial.needle": needle(theme), "scale": scale(theme), "scale.pointer": pointer(theme),
                 "mark.magick": plain_mark(theme, lambda s: star(s, 40, 40, 37)), "mark.gear": plain_mark(theme, lambda s: gear(s, 40, 40, 36)),
                 "mark.heart": jewel(theme, heart, HEART), "mark.cross": jewel(theme, cross, CROSS),
                 "glass": tube(theme, None), "glass.red": tube(theme, RED), "glass.plan": tube(theme, PLAN),
                 "group.fight": medal(theme, swords), "group.thief": medal(theme, half_mask), "group.social": medal(theme, speech), "group.tech": medal(theme, lambda s: gear(s, 44, 44, 27)), "sign.plain": medal(theme)}
        made |= {f"{theme}.{name}": image for name, image in parts.items()}
    return made


if __name__ == "__main__":
    folder = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "proposed"
    folder.mkdir(parents=True, exist_ok=True)
    for name, image in instruments().items():
        image.save(folder / f"{name}.png")
