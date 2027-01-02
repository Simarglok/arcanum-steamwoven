"""Coloured glass on the page Character (ARC-GPAD-7117, in the kit since ARC-GPAD-7034): our own drawings after the kinds of the original's window, in the metal of the kit.
  mark.heart, mark.cross                        health and fatigue
  glass, glass.red, glass.plan                  the value of a skill: an empty glass tube, a full one, and one with what is planned
Drawn from numbers alone, no pixel of the original. parts.py makes the files.
"""
from __future__ import annotations

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

from surface import FINE as KIT_FINE, MASTER

PARTS = {**{name: ("fit", 0, 0, 40, 40) for name in ("mark.heart", "mark.cross")}, **{name: ("three", 8, 0, 60, 20) for name in ("glass", "glass.red", "glass.plan")}}
FINE = 4
BRASS = {"wood": ("#2a1607", "#a06f34", "#f0cb86"), "glass": ("#15100a", "#8a6a3a", "#dcc08a")}  # dark, middle, light
ENAMEL = {"wood": ("#120a05", "#3a2415"), "glass": ("#070e11", "#1f3138")}
HEART, CROSS = ("#4a0606", "#c81818", "#ff6a58"), ("#0a0a4e", "#2a2ad8", "#8c96ff")
RED, PLAN = ("#5c0705", "#e01510", "#ffa294"), ("#5a2405", "#e0661a", "#ffc08a")


def colour(text: str) -> np.ndarray:
    return np.array([int(text[i:i + 2], 16) for i in (1, 3, 5)], float)


def ramp(stops: list, at: np.ndarray) -> np.ndarray:
    places, colours = [place for place, _ in stops], np.array([colour(text) for _, text in stops])
    return np.stack([np.interp(at, places, colours[:, i]) for i in range(3)], -1)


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
        dark, middle, light = BRASS[theme]
        self.shade(mask, bevel)
        self.lay(mask, ramp([(0, dark), (.52, middle), (1, light)], (self.relief(mask, bevel) + base + .09 * self.grain).clip(0, 1)))

    def shade(self, mask: np.ndarray, deep: float) -> None:
        """What a raised shape throws to the lower right, on what lies there already."""
        moved = ndimage.shift(mask.astype(float), deep * FINE * .5, order=0)
        soft = ndimage.gaussian_filter(moved, deep * FINE * .35) * (self.alpha > .5) * .7
        self.values *= 1 - soft[..., None]

    def done(self) -> np.ndarray:
        box = lambda a: a.reshape(self.high // FINE, FINE, self.wide // FINE, FINE, -1).mean((1, 3))
        share = box(self.alpha[..., None])
        made = np.concatenate([box(self.values * self.alpha[..., None]) / share.clip(1e-6), share * 255], -1).clip(0, 255).astype("uint8") / 255
        # As fine as the other drawings of the kit are before they are brought to their size, which leaves each pixel as it is.
        return made.repeat(KIT_FINE // MASTER, 0).repeat(KIT_FINE // MASTER, 1)


def jewel(theme: str, shape, glass: tuple[str, str, str]) -> np.ndarray:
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


def tube(theme: str, fill: tuple[str, str, str] | None) -> np.ndarray:
    """120 x 40 pixels, of which 16 at each end keep their shape: a cap of metal, and glass between them."""
    s = Sheet(120, 40)
    v = ((s.rows - 7) / 26).clip(0, 1)
    glass = (s.columns > 9) & (s.columns < 111) & (s.rows > 7) & (s.rows < 33)
    dark = ENAMEL[theme]
    stops = [(0, fill[0]), (.18, fill[1]), (.30, fill[2]), (.40, fill[1]), (.78, fill[1]), (1, fill[0])] if fill else [(0, "#000000"), (.16, dark[0]), (.27, "#8b867a"), (.36, dark[1]), (.72, dark[0]), (.90, dark[1]), (1, "#000000")]
    s.lay(s.mask(lambda pen, at: pen.rounded_rectangle([*at((6, 5))[0], *at((114, 35))[0]], 3 * FINE, fill=255)), colour(BRASS[theme][1]) * .8)
    s.lay(glass, ramp(stops, v))
    for left in (1, 109):
        cap = s.mask(lambda pen, at: pen.rounded_rectangle([*at((left, 1))[0], *at((left + 10, 39))[0]], 2.5 * FINE, fill=255))
        s.metal(theme, cap, 4)
    return s.done()


def draw(theme: str, name: str) -> np.ndarray:
    return {"mark.heart": lambda: jewel(theme, heart, HEART), "mark.cross": lambda: jewel(theme, cross, CROSS),
            "glass": lambda: tube(theme, None), "glass.red": lambda: tube(theme, RED), "glass.plan": lambda: tube(theme, PLAN)}[name]()
