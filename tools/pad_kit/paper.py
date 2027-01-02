"""The paper of the gamepad kit: the pages, the stack of their edges and the cover of a journal, and a loose sheet, old paper and a plaque of stone.

What is drawn by rule in the other scripts cannot give the grain of a rag paper, so four surfaces are read from sources/: a sheet of paper, the
edges of pages, book cloth and dark stone, each a grey picture without a form of its own. They were made for this project by an image generator from words
alone (sources/README.md). Everything else, form, light, tone and edges, comes from the numbers here. Light from the upper left.
"""
import pathlib

import numpy as np
from PIL import Image
from scipy import ndimage

from surface import FINE, MASTER, SHIFT, colour, rng

SOURCES = pathlib.Path(__file__).resolve().parent / "sources"

# name: (stretch, cut, out, width, height), as in parts.py
PARTS = {
    "paper": ("tile", 0, 0, 600, 600), "paper.cut": ("nine", 30, 14, 118, 118),
    "book.cloth": ("tile", 0, 0, 200, 200), "book.rim": ("nine", 20, 16, 112, 112), "book.band": ("fixed", 0, 0, 96, 12),
    "book.stack.left": ("tile", 0, 0, 46, 900), "book.stack.right": ("tile", 0, 0, 46, 900),
    "book.light.left": ("fit", 0, 0, 400, 4), "book.light.right": ("fit", 0, 0, 400, 4),
    "paper.old": ("fit", 0, 0, 520, 282), "stone": ("tile", 0, 0, 500, 500), "stone.rim": ("nine", 24, 16, 128, 128), "stone.band": ("fit", 0, 0, 64, 720),
}
# The paper, the cloth, the dark between two pages, and how strong the grain is. Warm for brass and wood; cooler and darker for dark glass, so that a page does not glare at night.
TONES = {
    "wood": {"paper": "#d8cdb7", "light": "#fffaee", "cloth": "#3d3324", "gap": "#4a3a24", "shade": "#2a1a08", "grain": .034, "band": ("#7a5a2c", "#d8c79c"), "stone": "#2b2a29", "tea": "#8a5a24"},
    "glass": {"paper": "#bdc3c0", "light": "#e6eeec", "cloth": "#232d31", "gap": "#2b3437", "shade": "#0a1418", "grain": .030, "band": ("#4c5a60", "#aab6b8"), "stone": "#22282b", "tea": "#6a5a3c"},
}


def source(name, size=None):
    """One grey source, mean 0: what is slow in it is taken out, so that no cloud repeats, and it is measured by its own deviation."""
    picture = Image.open(SOURCES / (name + ".png")).convert("L")
    return np.asarray(picture.resize(size, Image.LANCZOS) if size else picture, float) / 255


def even(field, slow):
    field = field - ndimage.gaussian_filter(field, slow, mode="reflect")
    return field / field.std()


def joined(field, rows, columns, seam):
    """A piece of the field that goes on over its own sides, laid like the bricks of a tile: two pieces that are not alike pass into each other over `seam` pixels and keep their strength."""
    into = np.linspace(0, 1, seam)
    mix = lambda new, old, q: new * np.sqrt(q) + old * np.sqrt(1 - q)
    field = field[:rows + seam, :columns + seam]
    field = np.concatenate([mix(field[:, :seam], field[:, columns:], into), field[:, seam:columns]], 1)
    by = round(columns * SHIFT)
    return np.concatenate([mix(field[:seam], np.roll(field[rows:], by, 1), into[:, None]), field[seam:rows]])


def fine(picture):
    """From the pixels of the kit to those the other parts are drawn in."""
    by = FINE // MASTER
    return np.repeat(np.repeat(picture, by, 0), by, 1)


def opaque(colours):
    return fine(np.concatenate([np.clip(colours, 0, 1), np.ones(colours.shape[:2] + (1,))], 2))


def lit(alpha, tone):
    """Light and shade to lay over a surface: above 0 it is the light of the theme, below it its dark."""
    alpha = np.asarray(alpha, float)
    ink = np.where(alpha[..., None] > 0, colour(tone["light"]), colour(tone["shade"]))
    return np.concatenate([ink, np.clip(np.abs(alpha), 0, 1)[..., None]], 2)


def over(under, upper):
    """Two layers with their own alpha, one over the other."""
    a, b = upper[..., 3:], under[..., 3:]
    alpha = a + b * (1 - a)
    return np.concatenate([(upper[..., :3] * a + under[..., :3] * b * (1 - a)) / np.maximum(alpha, 1e-6), alpha], 2)


def paper(tone):
    size = 600 * MASTER
    field = np.clip(joined(even(source("sheet", (size + 54, size + 54)), 40), size, size, 50), -3.6, 2.6)
    return opaque(colour(tone["paper"]) * (1 + tone["grain"] * field[..., None] * np.array([.94, 1, 1.12])))


def cloth(tone):
    size = 200 * MASTER
    # Brought to 88 threads across and 110 down, so that the weave goes on over the sides of the tile and over a row that is moved along.
    field = np.clip(joined(even(source("cloth", (667, 665)), 30), size, size, 16), -2.4, 3)
    return opaque(colour(tone["cloth"]) * (1 + .26 * field[..., None]))


def stack(tone, side):
    """The edges of the pages: many thin upright lines. At the left they look to the light, at the right they lie in their own shade."""
    wide, high = 46 * MASTER, 900 * MASTER
    field = source("edges", (wide * 3, high))
    field = np.clip(even(field, (1e-6, 24)), -2.6, 2.2)[:, wide:2 * wide]
    light = np.clip(.58 + .25 * field, 0, 1)[..., None]
    return opaque((colour(tone["gap"]) * (1 - light) + colour(tone["paper"]) * light) * (.94 if side == "left" else .74))


def light(tone, side):
    """How the light lies on an open page. u goes from the spine (0) to the open side (1). A page climbs steeply out of the spine, has its crest at a sixth of its width and sinks gently to the side."""
    u = (np.arange(400 * MASTER) + .5) / (400 * MASTER)
    slope = .90 * np.exp(-u / .035) + .62 * np.exp(-(u / .24) ** 1.3) - .24 * np.exp(-((u - .55) / .22) ** 2)
    slope = slope if side == "right" else -slope[::-1]
    u = u if side == "right" else u[::-1]
    force = (.46 * slope + .89) / np.sqrt(1 + slope ** 2) / .89 - 1
    alpha = np.where(force > 0, force * 4.2, force * .42 - .15 * np.exp(-u / .035))
    alpha = .60 * np.tanh(alpha / .60) * (1 - np.exp(-u / .008)) - .62 * np.exp(-u / .009)
    return fine(lit(np.broadcast_to(alpha, (4 * MASTER, alpha.size)), tone))


def box(width, out, cut):
    """Of a part of nine pieces: how far each pixel lies inside from the left, the top, the right and the bottom, in units."""
    size = (width + 2 * out) * MASTER
    a = (np.arange(size) + .5) / MASTER - out
    x, y = np.meshgrid(a, a)
    return x, y, width - x, width - y


def cast(x, y, r, b, blur, by, force):
    inside = ((np.minimum(x, r) > 0) & (np.minimum(y, b) > 0)).astype(float)
    dark = ndimage.gaussian_filter(np.pad(inside, 40), blur * MASTER)[40:-40, 40:-40]
    return np.roll(dark, (round(by[1] * MASTER), round(by[0] * MASTER)), (0, 1)) * (1 - inside) * force, inside


def cut(tone):
    """A loose sheet: its cut edges catch the light above and at the left and are dark below and at the right, it lies a little hollow, and throws a shadow."""
    x, y, r, b = box(90, 14, 30)
    dark, inside = cast(x, y, r, b, 4, (2, 4), .62)
    near = np.minimum(np.minimum(x, y), np.minimum(r, b))
    line = lambda d, wide: np.clip(1.2 - np.abs(d - wide / 2) / (wide / 2), 0, 1)
    alpha = -.13 * np.clip(1 - near / 26, 0, 1) ** 2 + .42 * np.maximum(line(x, 1.6), line(y, 1.6)) - .50 * np.maximum(line(r, 1.8), line(b, 1.8))
    return fine(lit(np.where(inside > 0, alpha, -dark), tone))


def rim(tone):
    """The cover as it shows round the pages: a round edge of cloth over board, and the shade the pages throw on it."""
    x, y, r, b = box(80, 16, 20)
    dark, inside = cast(x, y, r, b, 5, (3, 5), .72)
    edge = lambda d, far: np.clip(1 - d / far, 0, 1) ** 1.5
    alpha = .26 * np.maximum(edge(x, 5), edge(y, 5)) - .55 * np.maximum(edge(r, 6), edge(b, 6)) - .30 * edge(np.abs(np.minimum(np.minimum(x, y), np.minimum(r, b)) - 14), 7)
    return fine(lit(np.where(inside > 0, alpha, -dark), tone))


def band(tone):
    """The head band at the ends of the spine: thread wound over a cord, in two colours."""
    x, y = np.meshgrid((np.arange(96 * MASTER) + .5) / MASTER, (np.arange(12 * MASTER) + .5) / MASTER)
    turn = (x + y * .25) % 8 / 8
    one, two = (colour(c) for c in tone["band"])
    round_ = np.sqrt(np.clip(1 - ((y - 6) / 5.6) ** 2, 0, 1)) * (.45 + .55 * np.sqrt(np.clip(1 - (2 * (turn * 2 % 1) - 1) ** 2, 0, 1)))
    thread = 1 + .06 * ndimage.gaussian_filter(rng(7118).standard_normal(x.shape), (.5, 1.2))
    colours = np.where(turn[..., None] < .5, one, two) * (round_ * thread * (1.05 - .05 * y))[..., None]
    alpha = np.clip((5.9 - np.abs(y - 6)) * 2, 0, 1) * np.clip(np.minimum(x, 96 - x) / 3, 0, 1)
    return fine(np.concatenate([np.clip(colours, 0, 1), alpha[..., None]], 2))


def old(tone):
    """What the years did to the older newspaper: a brown tide line at the lower right, soft brown clouds, darker sides. Light enough for the ink to keep its contrast."""
    wide, high = 520 * MASTER, 282 * MASTER
    x, y = np.meshgrid((np.arange(wide) + .5) / wide, (np.arange(high) + .5) / high)
    slow = lambda seed, by: (lambda f: f / f.std())(ndimage.gaussian_filter(rng(seed).standard_normal(x.shape), by * MASTER, mode="reflect"))
    wave = .11 * slow(1, 22) + .05 * slow(2, 8) + .02 * slow(3, 2.5)
    spill = .30 - np.hypot((x - 1.0) * 1.25, (y - .74) * .95) + wave * .8
    tide = np.clip(spill * 16, 0, 1) * (.10 + .17 * np.exp(-np.maximum(spill, 0) / .035))
    side = np.minimum(np.minimum(x * 1.9, (1 - x) * 1.9), np.minimum(y, 1 - y))
    alpha = np.clip(tide + .055 * np.clip(slow(4, 16) + .3 * slow(5, 3), 0, 2) + .16 * np.exp(-side / .035), 0, .30)
    return fine(np.concatenate([np.broadcast_to(colour(tone["tea"]), x.shape + (3,)), alpha[..., None]], 2))


def stone(tone):
    size = 500 * MASTER
    field = source("stone", (size + 90, size + 90))
    field = field - ndimage.gaussian_filter(field, 160, mode="reflect")
    field = np.clip(joined(field / field.std(), size, size, 84), -2.4, 2.8)
    return opaque(colour(tone["stone"]) * (1 + .20 * field[..., None]))


def stone_rim(tone):
    """The edge of a plaque: a bevel, and a groove a little further in."""
    x, y, r, b = box(128 - 32, 16, 24)
    dark, inside = cast(x, y, r, b, 6, (4, 6), .8)
    near = lambda at, wide: np.exp(-((within - at) / wide) ** 2)
    light_side, dark_side = np.minimum(x, y), np.minimum(r, b)
    within, looks = np.minimum(light_side, dark_side), np.where(light_side < dark_side, 1, -1)
    alpha = .20 * np.clip(1 - light_side / 7, 0, 1) - .55 * np.clip(1 - dark_side / 8, 0, 1)
    edge = looks * (near(16.4, 1.1) - near(14, 1.2))
    alpha = alpha + np.where(edge > 0, .16, .50) * edge
    return fine(lit(np.where(inside > 0, alpha, -dark), {**tone, "shade": "#050607"}))


def stone_band(tone):
    """The carved border of a plaque: two cords that go over and under each other, with a bead in each eye. Cut into the stone, so the side to the light is dark."""
    by = MASTER
    x, y = np.meshgrid((np.arange(64 * by) + .5) / by - 32, (np.arange(720 * by) + .5) / by)
    turn, height = 2 * np.pi * y / 90, np.zeros_like(x)
    far = lambda way: np.abs(x - way * 18 * np.sin(turn)) / np.sqrt(1 + (18 * 2 * np.pi / 90 * np.cos(turn)) ** 2)
    cord = lambda d: np.sqrt(np.clip(1 - (d / 6.2) ** 2, 0, 1))
    one, two = far(1), far(-1)
    first = np.cos(turn) > 0
    upper, lower = np.where(first, one, two), np.where(first, two, one)
    height = np.where(upper < 6.2, cord(upper), np.where(upper < 8.2, 0, cord(lower)))
    eye = np.hypot(x, y % 45 - 22.5)
    height = np.maximum(height, np.sqrt(np.clip(1 - (eye / 4.6) ** 2, 0, 1)))
    ends = np.clip(np.minimum(y, 720 - y) / 6, 0, 1)
    height = ndimage.gaussian_filter(height * ends, .7 * by)
    down, along = np.gradient(height * by)
    alpha = (along + down * 1.1) * .85 - .42 * (1 - height) * np.clip((28 - np.abs(x)) / 4, 0, 1) * ends
    return fine(lit(np.clip(alpha, -.80, .42), {**tone, "shade": "#050607"}))


DRAWN = {"paper": paper, "paper.old": old, "stone": stone, "stone.rim": stone_rim, "stone.band": stone_band, "paper.cut": cut, "book.cloth": cloth, "book.rim": rim, "book.band": band,
         "book.stack.left": lambda tone: stack(tone, "left"), "book.stack.right": lambda tone: stack(tone, "right"),
         "book.light.left": lambda tone: light(tone, "left"), "book.light.right": lambda tone: light(tone, "right")}
