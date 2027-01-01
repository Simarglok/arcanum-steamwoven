"""The lamps in `proposed/`: lights in the colours of the original's lamps in the housings of our own kit (round 5 of the prototype, owner 2027-01-01).

A part lies in `proposed/` while the prototype tries it; when the kit (assets/pad-kit) has taken it over, it goes from here. For each theme:
  tube.off, tube, tube.halo                     the experience, colours of arts 773 to 782
  lamp.left (+ .halo), lamp.plan, lamp.short (+ .halo)   the points of a turn: left (art 295), what the plan takes (296), what it lacks (315, hollow)
  lamp                                          the lamp of the one who acts, in the accent of the theme
Drawn from numbers and the kit's own `lamp`, `lamp.off`, `long.off`; no pixel of the original is used, only its colours. Needs Pillow, NumPy and SciPy.
Usage: python3 tools/pad_prototype/library/lamps.py [OUT FOLDER]
"""
from __future__ import annotations

from pathlib import Path
import sys

import numpy as np
from PIL import Image
from scipy import ndimage

HERE = Path(__file__).resolve().parent
KIT = HERE.parents[2] / "assets/pad-kit/themes"
SIZE = {"long": (113, 16), "lamp": (20, 30)}  # units on the screen
ROOM = 12  # units of room for a halo on each side
# The glass in a housing, in pixels: left, top, right, bottom, cut corner.
GLASS = {("wood", "long"): (27, 14, 141, 33, 0), ("glass", "long"): (14, 14, 153, 33, 6), ("wood", "lamp"): (13, 16, 34, 54, 0), ("glass", "lamp"): (10, 8, 37, 62, 6)}
# Colours across a tube: place, colour.
RED = [(0, "#8c1611"), (.12, "#c81c13"), (.22, "#ff1010"), (.31, "#ff5151"), (.37, "#ffb4a8"), (.47, "#ffb4a8"), (.54, "#ff5151"), (.64, "#ff0f0f"), (.78, "#e00000"), (.90, "#a80000"), (1, "#6b0800")]
DARK = [(0, "#1c0c0a"), (.25, "#3a1715"), (.38, "#6e4040"), (.48, "#4a201e"), (.75, "#2c0f0e"), (1, "#120706")]
GREEN = [(0, "#004b00"), (.10, "#009100"), (.30, "#00de00"), (.50, "#00f600"), (.68, "#00e000"), (.86, "#00a800"), (1, "#005c00")]
AMBER = [(0, "#2c1206"), (.15, "#5b280a"), (.35, "#8a3c0f"), (.50, "#ac4b13"), (.66, "#8a3c0f"), (.88, "#50250a"), (1, "#281005")]


def colour(text: str) -> np.ndarray:
    return np.array([int(text[i:i + 2], 16) for i in (1, 3, 5)], float)


def read(theme: str, name: str) -> np.ndarray:
    return np.asarray(Image.open(KIT / theme / f"{name}.png").convert("RGBA")).astype(float)


def picture(values: np.ndarray) -> Image.Image:
    return Image.fromarray(values.clip(0, 255).astype("uint8"), "RGBA")


def ramp(stops: list, at: np.ndarray) -> np.ndarray:
    places, colours = [place for place, _ in stops], np.array([colour(text) for _, text in stops])
    return np.stack([np.interp(at, places, colours[:, i]) for i in range(3)], -1)


def halo(mask: np.ndarray, kind: str, light: str, blurs: list, power: float) -> Image.Image:
    high, wide = mask.shape
    across, down = wide / SIZE[kind][0], high / SIZE[kind][1]
    x, y = round(ROOM * across), round(ROOM * down)
    wider = np.pad(mask, ((y, y), (x, x)))
    glow = sum(part * ndimage.gaussian_filter(wider, (sigma * down, sigma * across)) for sigma, part in blurs)
    rows, columns = np.mgrid[0:wider.shape[0], 0:wider.shape[1]]
    edge = np.minimum(np.minimum(columns, wider.shape[1] - 1 - columns) / (3 * across), np.minimum(rows, wider.shape[0] - 1 - rows) / (3 * down)).clip(0, 1)  # nothing is cut at the picture's own edge
    out = np.zeros(wider.shape + (4,))
    out[..., :3], out[..., 3] = colour(light), 255 * (glow * power).clip(0, 1) * edge
    return picture(out)


class Housing:
    """A lamp of the kit that is out, and a light put into its glass."""

    def __init__(self, theme: str, kind: str) -> None:
        self.off = read(theme, f"{kind}.off")
        high, wide = self.off.shape[:2]
        self.solid = self.off[..., 3] > 128
        left, top, right, bottom, cut = GLASS[theme, kind]
        rows, columns = np.mgrid[0:high, 0:wide]
        x, y = np.minimum(columns - left, right - columns), np.minimum(rows - top, bottom - rows)
        self.glass = (x >= 0) & (y >= 0) & (x + y >= cut)
        self.soft = ndimage.gaussian_filter(self.glass.astype(float), .6)[..., None]
        v, u = ((rows - top) / (bottom - top)).clip(0, 1), ((columns - left) / (right - left)).clip(0, 1)
        self.across, along = (v, u) if kind == "long" else (u, v)
        self.ends = np.minimum(along, 1 - along)
        self.ribs = 1 if theme == "wood" else 1 - .07 * (.5 + .5 * np.cos(along * np.pi * 2 * (19 if kind == "long" else 9)))
        grey = self.off[..., :3].mean(2)
        self.gleam = ndimage.gaussian_filter((grey - ndimage.median_filter(grey, 15)).clip(0, 60) * self.glass, .4)[..., None]  # the gleam on the glass stays

    def lit(self, stops: list, dim: float = .72, body: float = 1., gleam: float = .9) -> Image.Image:
        light = ramp(stops, self.across) * (dim + (1 - dim) * (self.ends / .10).clip(0, 1) * self.ribs)[..., None] + self.gleam * gleam
        out = self.off.copy()
        out[..., :3] = out[..., :3] * (1 - self.soft * body) + light * self.soft * body
        return picture(out)

    def hollow(self) -> tuple[Image.Image, np.ndarray]:
        """Only the outline of the lamp, in red."""
        depth = np.where(self.solid, ndimage.distance_transform_edt(np.pad(self.solid, 4))[4:-4, 4:-4], 0)
        line = depth.clip(0, 1) * ((6.2 - depth) / 1.2).clip(0, 1)
        out = np.zeros_like(self.off)
        out[..., :3] = np.where((depth < 4.4)[..., None], colour("#fa0000"), colour("#b60000"))
        out[..., :3] = np.where(((depth > 2.2) & (depth < 4.0))[..., None], colour("#ff4a40"), out[..., :3])
        out[..., 3] = 255 * line
        out[self.solid & (line < .5)] = [14, 4, 3, 150]
        return picture(out), line


def toned(theme: str, deep: str, middle: str, light: str, low: float, more: float, by_box: bool) -> Image.Image:
    """The kit's lit lamp with its light in other colours; the metal around it stays."""
    on, off = read(theme, "lamp"), read(theme, "lamp.off")
    bright = on[..., :3] @ np.array([.3, .59, .11]) / 255
    air = off[..., 3] < 128
    if by_box:
        left, top, right, bottom, _ = GLASS[theme, "lamp"]
        glass = np.zeros(bright.shape, bool)
        glass[top:bottom + 1, left:right + 1] = True
    else:
        glass = (off[..., :3].max(2) < 75) & (off[..., 3] > 128)
    a, b = np.percentile(bright[glass], [3, 97])
    at = low + more * ((bright - a) / (b - a)).clip(0, 1)[..., None]
    tone = np.where(at < .5, colour(deep) + (colour(middle) - colour(deep)) * at * 2, colour(middle) + (colour(light) - colour(middle)) * (at - .5) * 2)
    tone = np.where(air[..., None], colour(middle), tone)
    share = (glass | air).astype(float)[..., None]
    out = on.copy()
    out[..., :3] = on[..., :3] * (1 - share) + tone * share
    return picture(out)


def lamps() -> dict[str, Image.Image]:
    made = {"wood.lamp": toned("wood", "#8a5a1c", "#f2d28a", "#fff6d8", 0, 1, True), "glass.lamp": toned("glass", "#1c5480", "#70bae8", "#e8f7ff", .10, .66, False)}
    for theme in ("wood", "glass"):
        tube, lamp = Housing(theme, "long"), Housing(theme, "lamp")
        hollow, line = lamp.hollow()
        made |= {
            f"{theme}.tube.off": tube.lit(DARK, .8, 1., .5), f"{theme}.tube": tube.lit(RED), f"{theme}.tube.halo": halo(tube.glass * 1., "long", "#ff1408", [(1.8, .60), (4.0, 1.1)], 1.1),
            f"{theme}.lamp.left": lamp.lit(GREEN), f"{theme}.lamp.left.halo": halo(lamp.glass * 1., "lamp", "#18e010", [(1.4, .5), (3.2, .5)], .55),
            f"{theme}.lamp.plan": lamp.lit(AMBER, .7, .80, .5), f"{theme}.lamp.short": hollow, f"{theme}.lamp.short.halo": halo(line, "lamp", "#ff1408", [(1.5, .8)], .55),
        }
    return made


if __name__ == "__main__":
    folder = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "proposed"
    folder.mkdir(parents=True, exist_ok=True)
    for name, image in lamps().items():
        image.save(folder / f"{name}.png")
