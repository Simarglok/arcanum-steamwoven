"""The name and the inlaid town of the Steam pictures, drawn from the letters and the town of the launcher (docs/ui/console-interface/look).

Everything is made by rule; no font and no picture is read. Needs Python with Pillow, NumPy and SciPy.
"""
import pathlib
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[2] / "docs/ui/console-interface/look"))
import numpy as np
from PIL import Image
from scipy import ndimage

import launcher_parts as letters
import launcher_picture as launcher
from parts import metal
from surface import FINE, bevel, colour, grid, inside, over, ramp, reduce, shadow

DARK = "#080402"


def image(picture):
    return Image.fromarray((np.clip(picture, 0, 1) * 255 + .5).astype("uint8"), "RGBA")


def smooth(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


def name(k=1.85):
    """The name in two lines over its braid, with a soft dark ground of its own; 2 pixels a unit, k times the launcher's letters."""
    capital, small, up, pad = 43 * k, 33 * k, 1.22, 9 * k

    def end(word, by):
        return letters.written(900 * k, 10, (word,), capital * by, small * by, 0, 47 * k)[2]

    lower, upper = end("STEAMWOVEN", 1), end("ARCANUM", up)
    width, height, foot = lower + 2 * pad, 141 * k, 123 * k
    first, by, _ = letters.written(width, height, ("ARCANUM",), capital * up, small * up, pad + (lower - upper) / 2, 59 * k)
    second, by, _ = letters.written(width, height, ("STEAMWOVEN",), capital, small, pad, 112 * k)
    shape = letters.distance(np.maximum(first, second), by)
    x, y = grid(width, height)
    rows, columns = min(len(x), len(shape)), min(x.shape[1], shape.shape[1])
    shape, x, y = shape[:rows, :columns], x[:rows, :columns], y[:rows, :columns]
    face = inside(shape)
    ground = np.clip(ndimage.gaussian_filter(ndimage.grey_dilation(face[::4, ::4], size=(5, 5)), 2.2 * k) * 1.15, 0, 1)
    ground = ndimage.zoom(ground, (rows / ground.shape[0], columns / ground.shape[1]), order=1)[:rows, :columns]
    picture = over(np.zeros((rows, columns, 4)), colour(DARK), ground * .72)
    picture = over(picture, colour("#000000"), shadow(face, 1.3 * k, (1.2 * k, 1.7 * k), .85) * (1 - face))
    picture = metal(picture, bevel(shape, 1.9 * k, 1.5 * k), face, seed=611, tone=.13, cloud=.5)
    # The braid is drawn by itself, so that its ends fade evenly.
    one, other, above, _, _ = letters.braid(x, y, pad, width - pad, foot, 2.7 * k, 17 * k)
    half, braid = .95 * k, np.zeros_like(picture)
    for second_time in (False, True):
        for thread, under, mine in ((one, other, above), (other, one, ~above)):
            d = thread - half
            if second_time:
                gap = inside(d - k) * mine * (1 - inside(d)) * inside(under - half)
                braid = over(braid, colour(DARK), np.clip(gap, 0, 1) * .95)
            round_face = half * np.sqrt(np.clip(1 - (thread / half) ** 2, 0, 1))
            braid = metal(braid, round_face, inside(d) * (mine if second_time else 1), seed=615, tone=.02, period=48)
    ends = smooth(np.minimum(x - pad, width - pad - x) / (40 * k))
    picture = over(picture, colour(DARK), ndimage.gaussian_filter(braid[..., 3] * ends, 1.6 * k) * .8 * (1 - face))
    return image(reduce(over(picture, braid[..., :3], braid[..., 3] * ends), 2))


def more_houses(far, far_holes, near, near_holes, offset):
    """What stands at the left of the launcher's town on a wider board."""
    ground, r = launcher.GROUND, np.random.default_rng(23)
    x = -20
    while x < offset - 14:
        w = min(int(r.integers(36, 66)), int(offset - x) + 4)
        if w > 30:
            launcher.house(far, far_holes, x, w, ground - int(r.integers(60, 98)), int(r.integers(14, 30)), [(int(r.integers(5, w - 14)), int(r.integers(4, 12)))], rows=2, hip=bool(r.integers(0, 2)))
        x += w
    x = -14
    while x < offset - 16:
        w = min(int(r.integers(44, 76)), int(offset - x))
        if w > 34:
            launcher.house(near, near_holes, x, w, ground - int(r.integers(44, 74)), int(r.integers(18, 30)), [(int(r.integers(6, w - 16)), int(r.integers(6, 12)))], rows=2)
        x += w
    near.rect(-4, ground - 40, offset, ground + 4)


def town(width, offset, above, reach):
    """The masks of the launcher's town, moved right by offset on a board of this width, with more rows of threads above and longer rising ones."""
    plain, threads, risen = launcher.Layer, launcher.threads, launcher.risen
    kept = launcher.WIDTH, launcher.STACKS

    class Moved(plain):
        def __init__(self, size=1.0, about=(0, 0), to=(0, 0)):
            super().__init__(size, about, (to[0] + offset, to[1]))

    def more_threads():
        def line(x, row):
            x = np.asarray(x, float) - offset
            return 250 + row * 13 + 26 * np.sin(x / 150 + .5) * (1 - abs(row) * .03) - np.where(x > 0, x * .085, x * .02) + 9 * np.sin(x / 61 + row * .22)
        return [lambda x, row=row: line(x, row) for row in range(-above, 9)], threads()[1]

    try:
        launcher.WIDTH, launcher.Layer = width, Moved
        far, far_holes = launcher.far_town()
        near, near_holes = launcher.near_town()
        body, lines, car, lights = launcher.airship()
        hands = Moved()
        launcher.clock(hands)
        if offset:
            for layer in (far, far_holes, near, near_holes):
                layer.to = (0, 0)
            more_houses(far, far_holes, near, near_holes, offset)
        near_holes.to = (offset, 0)
        for at in range(6, 40):  # the viaduct goes on to the edge
            cx, ground = 778 + at * 46, launcher.GROUND
            near_holes.round(cx, ground - 32, 17, 19, fill=128)
            near_holes.rect(cx - 17, ground - 32, cx + 17, ground, fill=128)
        launcher.STACKS = [(cx + offset, top, half) for cx, top, half in kept[1]]
        launcher.threads = more_threads
        launcher.risen = lambda cx, top, side, number, s: risen(cx, top, side, number, s * reach)
        layers = dict(far=far, far_holes=far_holes, near=near, near_holes=near_holes, body=body, lines=lines, car=car, lights=lights, hands=hands)
        return {key: layer.mask() for key, layer in layers.items()} | {"cloth": launcher.woven()}
    finally:
        launcher.Layer, launcher.threads, launcher.risen = plain, threads, risen
        launcher.WIDTH, launcher.STACKS = kept


def inlaid(m, width, sun, fade):
    """The board with everything let into it. sun is (x, y, radius) of the light in the wood, fade(x, y) how strong the threads are."""
    kept, launcher.WIDTH = launcher.WIDTH, width
    try:
        veneer, inlay = launcher.veneer, launcher.inlay
        x, y = grid(width, launcher.HEIGHT)
        light = np.exp(-np.hypot((x - sun[0]) / sun[2], (y - sun[1]) / (sun[2] * .72)) ** 2)[..., None]
        sky = veneer(801, [(0, "#160a05"), (.45, "#3b1f10"), (.75, "#5a3319"), (1, "#7a4a26")], figure=.9)
        warm = veneer(801, [(0, "#4a2209"), (.45, "#a05a22"), (.75, "#d08a3c"), (1, "#eeb765")], figure=.9)
        picture = np.ones(sky.shape[:2] + (4,))
        picture[..., :3] = sky * (1 - light) + warm * light
        maple = veneer(701, [(0, "#7a5228"), (.4, "#c49655"), (.7, "#e6c07c"), (1, "#f6dca4")])
        cloth = m["cloth"] * fade(x, y)
        picture = over(picture, colour("#120703"), np.clip(ndimage.gaussian_filter(cloth, 1.2 * FINE) * 1.5, 0, 1) * .55)
        picture, _ = inlay(picture, cloth, maple, .97)
        picture = over(picture, colour("#000000"), np.clip(m["body"] + m["car"], 0, 1))
        picture, _ = inlay(picture, m["body"], veneer(711, [(0, "#3a0f06"), (.4, "#76250f"), (.7, "#a03c1c"), (1, "#c65c30")], figure=.9))
        picture = over(picture, colour("#0a0402"), m["lines"] * m["body"] * .85)
        picture, _ = inlay(picture, m["car"], veneer(715, launcher.EBONY))
        picture, _ = inlay(picture, m["lights"], maple)
        picture, _ = inlay(picture, m["far"], veneer(721, launcher.PEAR, upright=True, dark=.10), .96)
        picture = over(picture, colour("#0a0402"), m["far_holes"] * m["far"] * .55)
        picture, _ = inlay(picture, m["near"], veneer(731, launcher.EBONY, upright=True))
        holes = m["near_holes"]
        picture, _ = inlay(picture, np.where(holes > .75, holes, 0) * m["near"], maple)
        picture = over(picture, veneer(721, launcher.PEAR, upright=True, dark=.16), ((holes > .2) & (holes < .75)) * m["near"] * .95)
        return over(picture, colour("#0a0402"), m["hands"])
    finally:
        launcher.WIDTH = kept


def wide_town(width=1700, offset=600, bottom=678):
    """The town for the background, 3840 x 1240."""
    picture = inlaid(town(width, offset, 5, 1.5), width, (offset + 490, 520, 360),
                     lambda x, y: np.clip((y - 120) / 110, 0, 1) * np.clip((x + 150) / 500, 0, 1))
    top = bottom - width * 1240 / 3840
    return image(picture[round(top * FINE):bottom * FINE]).convert("RGB").resize((3840, 1240), Image.LANCZOS)


def tall_town(width=1010):
    """The town for the tall cover, at FINE pixels a unit, uncut."""
    return image(inlaid(town(width, 0, 12, 1.6), width, (500, 480, 300), lambda x, y: np.clip((y - 150) / 90, 0, 1))).convert("RGB")
