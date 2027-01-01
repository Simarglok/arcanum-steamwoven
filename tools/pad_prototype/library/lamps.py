"""The lamps in `proposed/`: lights in the colours of the original's lamps in the housings of our own kit (round 5 of the prototype, owner 2027-01-01).

A part lies in `proposed/` while the prototype tries it; when the kit (assets/pad-kit) has taken it over, it goes from here. For each theme:
  tube.off, tube, tube.halo                     the experience, colours of arts 773 to 782
  bead.off, bead.left (+ .halo), bead.plan, bead.short (+ .halo)   the points of a turn, round glass in a brass socket: spent or not there, left (colour of art 295), what the plan takes (296), what it lacks (315)
  rod, rod.joint, rod.cross, rod.end            the brass rod the beads sit on, what joins two of them, what parts two groups of five, and its left end (the right one is its mirror)
  lamp                                          a lamp that is on, in the accent of the theme
The tubes and the lamp are drawn from the kit's own `long.off` and `lamp`, the beads and the rod from numbers alone; no pixel of the original is used, only its colours. Needs Pillow, NumPy and SciPy.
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
GLASS = {("wood", "long"): (27, 14, 141, 33, 0), ("glass", "long"): (14, 14, 153, 33, 6), ("wood", "lamp"): (13, 16, 34, 54, 0)}
# Colours across a tube: place, colour.
RED = [(0, "#8c1611"), (.12, "#c81c13"), (.22, "#ff1010"), (.31, "#ff5151"), (.37, "#ffb4a8"), (.47, "#ffb4a8"), (.54, "#ff5151"), (.64, "#ff0f0f"), (.78, "#e00000"), (.90, "#a80000"), (1, "#6b0800")]
DARK = [(0, "#1c0c0a"), (.25, "#3a1715"), (.38, "#6e4040"), (.48, "#4a201e"), (.75, "#2c0f0e"), (1, "#120706")]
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


BEAD, FINE = 48, 6  # pixels of a bead's picture, and how much finer it is drawn
RADIUS = 23.  # of the socket, in pixels of the picture
# Glass by its state: the deep colour at the rim, the body, the light inside, and how strong the shine at the upper left is.
GLASS_OF = {"off": ("#061008", "#123420", "#2f6b42", .50), "left": ("#008a00", "#00de00", "#2ff51e", .55), "plan": ("#4a1d06", "#a24712", "#b85a20", .24), "short": ("#8e0505", "#f01414", "#ff4030", .50)}
# Brass: deep, middle, light; the share of the radius that is glass, unlit and lit (a lit lamp fills its socket).
BRASS = {"wood": (("#2a1607", "#a06f34", "#f0cb86"), .70, .90), "glass": (("#15100a", "#8a6a3a", "#dcc08a"), .80, .92)}


def brass(theme: str, light: np.ndarray, grain: np.ndarray) -> np.ndarray:
    """Turned brass: `light` from 0 to 1, with fine scratches of the lathe."""
    return ramp([(0, BRASS[theme][0][0]), (.52, BRASS[theme][0][1]), (1, BRASS[theme][0][2])], (light + grain).clip(0, 1))


def smaller(values: np.ndarray, alpha: np.ndarray) -> Image.Image:
    """From the fine drawing to the picture, without dark seams at the edge."""
    high, wide = alpha.shape
    box = lambda a: a.reshape(high // FINE, FINE, wide // FINE, FINE, -1).mean((1, 3))
    share = box(alpha[..., None])
    return picture(np.concatenate([box(values * alpha[..., None]) / share.clip(1e-6), share * 255], -1))


def bead(theme: str, state: str) -> Image.Image:
    size = BEAD * FINE
    rows, columns = (np.mgrid[0:size, 0:size] + .5) / FINE - BEAD / 2
    far, turn = np.hypot(columns, rows), np.arctan2(rows, columns)
    deep, body, inside, shine = GLASS_OF[state]
    lens = RADIUS * BRASS[theme][1 if state == "off" else 2]
    # the socket: a round bar bent to a ring, lit from the upper left
    wide = RADIUS - lens
    across = ((far - lens) / wide).clip(0, 1) * 2 - 1
    facing = -(np.cos(turn) + np.sin(turn)) / np.sqrt(2)
    grain = .05 * np.sin(far * 5.5) + .035 * np.sin(turn * 47 + far)
    metal = brass(theme, .44 + .46 * across * facing + .20 * np.sqrt(1 - across ** 2), grain)
    metal *= (1 - .75 * (1 - (far - lens) / 1.3).clip(0, 1))[..., None]  # the dark seam where the glass is set in
    # the glass: a shallow lens; its rim is thick and deep in colour, the light gathers at the side away from the lamp of the room
    near = (far / lens).clip(0, 1)
    x, y = columns / lens, rows / lens
    pool = np.exp(-(((x - .26) ** 2 + (y - .30) ** 2) / .20))
    glass = ramp([(0, body), (.62, body), (.86, deep), (1, deep)], near)
    glass = glass + (colour(inside) - glass) * (pool * (.85 if state == "off" else .75))[..., None]
    # the shine: a short bent stroke along the upper left, and a fine one opposite
    bow = np.exp(-((near - .66) / .085) ** 2) * np.exp(-(((turn + 2.36) + np.pi) % (2 * np.pi) - np.pi) ** 2 / .22)
    low = np.exp(-((near - .84) / .05) ** 2) * np.exp(-((turn - .80) / .42) ** 2)
    light = (shine * bow + .30 * shine * low).clip(0, 1)[..., None]
    glass = glass + (colour("#f4fff0") - glass) * light
    share = ((lens - far) * 1.6 + .5).clip(0, 1)[..., None]
    return smaller(metal * (1 - share) + glass * share, (far <= RADIUS).astype(float))


def glow(light: str) -> Image.Image:
    """The light around a bead, twice as wide as the bead; drawn added to what lies under it."""
    size = BEAD * 2
    rows, columns = np.mgrid[0:size, 0:size] + .5 - size / 2
    far = np.hypot(rows, columns)
    out = np.zeros((size, size, 4))
    out[..., :3], out[..., 3] = colour(light), 255 * (.85 * np.exp(-((far - RADIUS * .7).clip(0, None) / 9.5) ** 1.3) * ((size / 2 - far) / 8).clip(0, 1))
    return picture(out)


def turned(theme: str, wide: int, high: int, profile: list[tuple[float, float]], ball: tuple[float, float, float] | None = None) -> Image.Image:
    """A piece turned on a lathe, lying along the rod. profile: place along it, half its height, in pixels; ball: x, y from the middle and radius of a stud above and below."""
    rows, columns = (np.mgrid[0:high * FINE, 0:wide * FINE] + .5) / FINE
    rows -= high / 2
    half = np.interp(columns, [a for a, _ in profile], [b for _, b in profile])
    slope = np.gradient(half, 1 / FINE, axis=1).clip(-1.2, 1.2)
    at = (rows / half.clip(.01)).clip(-1, 1)
    light = .46 - .34 * at + .34 * np.exp(-((at + .38) / .24) ** 2) + .16 * slope
    values, alpha = brass(theme, light, .05 * np.sin(columns * 4.1)), (np.abs(rows) <= half).astype(float)
    if ball:
        for side in (-1, 1):
            x, y = (columns - ball[0]) / ball[2], (rows - side * ball[1]) / ball[2]
            inside = x ** 2 + y ** 2 <= 1
            lit = .42 - .36 * (x + y) / np.sqrt(2) + .55 * np.exp(-((x + .35) ** 2 + (y + .35) ** 2) / .08)
            values, alpha = np.where(inside[..., None], brass(theme, lit, 0 * lit), values), np.maximum(alpha, inside)
    return smaller(values, alpha)


def rod(theme: str) -> dict[str, Image.Image]:
    thin = 3.2 if theme == "wood" else 2.2
    k = 1. if theme == "wood" else .8
    return {
        "rod": turned(theme, 12, 48, [(0, thin), (12, thin)]),
        "rod.joint": turned(theme, 12, 48, [(0, thin), (2, thin), (3, 6.5 * k), (9, 6.5 * k), (10, thin), (12, thin)]),
        "rod.cross": turned(theme, 24, 48, [(0, thin), (3, thin), (4, 7 * k), (8, 7 * k), (8.6, 18 * k), (15.4, 18 * k), (16, 7 * k), (20, 7 * k), (21, thin), (24, thin)]),
        "rod.end": turned(theme, 48, 48, [(0, 1.5), (3, 3.5 * k), (10, 3.5 * k), (13, 8 * k), (17, 10 * k), (34, 10 * k), (38, 8 * k), (41, thin), (48, thin)], (25.5, 18.5, 4.4 * k)),
    }


def lamps() -> dict[str, Image.Image]:
    made = {"wood.lamp": toned("wood", "#8a5a1c", "#f2d28a", "#fff6d8", 0, 1, True), "glass.lamp": toned("glass", "#1c5480", "#70bae8", "#e8f7ff", .10, .66, False)}
    for theme in ("wood", "glass"):
        tube = Housing(theme, "long")
        made |= {f"{theme}.tube.off": tube.lit(DARK, .8, 1., .5), f"{theme}.tube": tube.lit(RED), f"{theme}.tube.halo": halo(tube.glass * 1., "long", "#ff1408", [(1.8, .60), (4.0, 1.1)], 1.1)}
        made |= {f"{theme}.bead.{state}": bead(theme, state) for state in GLASS_OF}
        made |= {f"{theme}.bead.left.halo": glow("#18e010"), f"{theme}.bead.short.halo": glow("#ff1408")}
        made |= {f"{theme}.{name}": image for name, image in rod(theme).items()}
    return made


if __name__ == "__main__":
    folder = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "proposed"
    folder.mkdir(parents=True, exist_ok=True)
    for name, image in lamps().items():
        image.save(folder / f"{name}.png")
