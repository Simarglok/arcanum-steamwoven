"""Surfaces and shapes of the gamepad kit, made by rule: no picture is read, so every pixel is our own (MIT, as the repository).

Lengths are units of the 1920 x 1080 layout. Parts are drawn at FINE pixels a unit and brought down to MASTER pixels a unit in
linear light. The light falls from the upper left everywhere. Every noise repeats after PERIOD units, so the middle of a part can
be laid side by side without a seam.
"""
import numpy as np
from scipy import ndimage

MASTER, FINE = 2, 4
PERIOD = 144
LIGHT = np.array([-.52, -.62, .59])


def rng(seed):
    return np.random.default_rng(seed)


# How far each row of a tile is moved along, as a part of its width, so that what stands in one does not stand under itself (PadPartPieces.Shift in the game).
SHIFT = .375


def bricks(field, more):
    """A field with so many rows more above and below, as its neighbours lie there when each row of tiles is moved along."""
    by = round(field.shape[1] * SHIFT)
    return np.concatenate([np.roll(field[-more:], by, 1), field, np.roll(field[:more], -by, 1)])


def noise(seed, sx, sy, width=PERIOD, height=PERIOD, moved=False):
    """Soft noise that repeats, mean 0 and deviation 1; sx and sy are how far it is drawn out along each side, in units. Moved: it goes on over the rows of a tile that lies like bricks."""
    rows, columns = round(height * FINE), round(width * FINE)
    # Slow noise is made small and drawn out, which looks the same and takes a part of the time.
    down, along = (next((by for by in (16, 8, 4, 2) if far * FINE >= 6 * by and not size % by), 1) for far, size in ((sy, rows), (sx, columns)))
    field = rng(seed).standard_normal((rows // down, columns // along))
    more = min(field.shape[0], int(4 * sy * FINE / down) + 3) if moved else 0
    field = bricks(field, more) if moved else field
    field = ndimage.gaussian_filter(field, (sy * FINE / down, sx * FINE / along), mode="wrap")
    if down * along > 1:
        field = ndimage.zoom(field, (down, along), order=1, mode="grid-wrap", grid_mode=True)
    field = field[more * down:-more * down] if moved else field
    # What is too slow for so short a repeat would stand there as stripes, so it fades out.
    room = min(1, width / (5 * sx), height / (5 * sy))
    return (field - field.mean()) / (field.std() + 1e-9) * room


def cover(tile, shape):
    """The repeating field over a part of this shape."""
    rows, columns = (-(-shape[0] // tile.shape[0]), -(-shape[1] // tile.shape[1]))
    return np.tile(tile, (rows, columns))[:shape[0], :shape[1]]


def grid(width, height):
    """The middle of each pixel in units."""
    x = (np.arange(round(width * FINE)) + .5) / FINE
    y = (np.arange(round(height * FINE)) + .5) / FINE
    return np.meshgrid(x, y)


# Distances to a shape: below 0 inside, in units.
def box(x, y, left, top, right, bottom, radius=0.0):
    dx = np.abs(x - (left + right) / 2) - (right - left) / 2 + radius
    dy = np.abs(y - (top + bottom) / 2) - (bottom - top) / 2 + radius
    return np.hypot(np.maximum(dx, 0), np.maximum(dy, 0)) + np.minimum(np.maximum(dx, dy), 0) - radius


def disc(x, y, cx, cy, radius):
    return np.hypot(x - cx, y - cy) - radius


def notched(x, y, left, top, right, bottom, bite):
    """A box whose corners are bitten out by a quarter of a circle, as on a printed ticket."""
    shape = box(x, y, left, top, right, bottom)
    for cx in (left, right):
        for cy in (top, bottom):
            shape = np.maximum(shape, -disc(x, y, cx, cy, bite))
    return shape


def segment(x, y, ax, ay, bx, by, half):
    px, py, dx, dy = x - ax, y - ay, bx - ax, by - ay
    t = np.clip((px * dx + py * dy) / (dx * dx + dy * dy + 1e-9), 0, 1)
    return np.hypot(px - t * dx, py - t * dy) - half


def stroke(x, y, points):
    """A line through (x, y, half width) points, as a pen draws it."""
    shape = np.full(x.shape, 1e3)
    for (ax, ay, aw), (bx, by, bw) in zip(points, points[1:]):
        px, py, dx, dy = x - ax, y - ay, bx - ax, by - ay
        t = np.clip((px * dx + py * dy) / (dx * dx + dy * dy + 1e-9), 0, 1)
        shape = np.minimum(shape, np.hypot(px - t * dx, py - t * dy) - (aw + (bw - aw) * t))
    return shape


def scroll(cx, cy, start, turns, r0, r1, w0, w1, steps=64):
    """The points of a volute for stroke(): from radius r0 to r1 over so many turns."""
    t = np.linspace(0, 1, steps)
    a, r, w = start + 2 * np.pi * turns * t, r0 * (r1 / r0) ** t, w0 + (w1 - w0) * t
    return list(zip(cx + r * np.cos(a), cy + r * np.sin(a), w))


def inside(shape):
    """How much of each fine pixel the shape fills."""
    return np.clip(.5 - shape * FINE, 0, 1)


def bevel(shape, width, height=1.0):
    """A height that rises from the edge of the shape over so many units, round at its top."""
    t = np.clip(-shape / width, 0, 1)
    return height * np.sqrt(1 - (1 - t) ** 2)


def groove(shape, half, depth=1.0):
    return -depth * np.exp(-(shape / half) ** 2)


def ramp(value, stops):
    """Colours (0 to 1) by a value, through stops of (value, hex)."""
    at = [stop for stop, _ in stops]
    colours = np.array([[int(text[i:i + 2], 16) / 255 for i in (1, 3, 5)] for _, text in stops])
    return np.stack([np.interp(value, at, colours[:, i]) for i in range(3)], -1)


def colour(text):
    return np.array([int(text[i:i + 2], 16) / 255 for i in (1, 3, 5)])


def normal(height):
    gy, gx = np.gradient(height, 1 / FINE)
    length = np.sqrt(gx ** 2 + gy ** 2 + 1)
    return -gx / length, -gy / length, 1 / length


def scratches(seed, count, longest=26.0, period=PERIOD):
    """Fine straight scratches, most of them short, that repeat with the noise."""
    r, size = rng(seed), period * FINE
    field = np.zeros((size, size))
    for _ in range(count):
        x, y, a, n, force = r.uniform(0, size), r.uniform(0, size), r.normal(-.5, .5), r.exponential(longest / 3) + 2, r.uniform(.3, 1)
        t = np.arange(0, min(n, longest) * FINE, .5)
        np.add.at(field, ((y + t * np.sin(a)).astype(int) % size, (x + t * np.cos(a)).astype(int) % size), force * .5)
    return np.clip(ndimage.gaussian_filter(field, .55, mode="wrap") * 1.6, 0, 1)


BRASS = [(0, "#0b0502"), (.16, "#2d1909"), (.34, "#69441b"), (.5, "#986d32"), (.64, "#bb904c"), (.78, "#ddb977"), (.9, "#f4dba6"), (1, "#fff5dc")]


def brass(height, seed=1, tone=0.0, wear=1.0, period=PERIOD, cloud=1.0):
    """One brass for the whole kit: lit from the upper left, with a soft unevenness, fine scratches, dull spots, dirt where it is deep and a bright worn edge."""
    nx, ny, nz = normal(height)
    lit = nx * LIGHT[0] + ny * LIGHT[1] + nz * LIGHT[2]
    half = LIGHT + np.array([0, 0, 1])
    half = half / np.linalg.norm(half)
    shine = np.clip(nx * half[0] + ny * half[1] + nz * half[2], 0, 1) ** 26
    flat = (half[2]) ** 26
    uneven = cover(noise(seed, 9, 7, period, period), height.shape) * .022 * cloud + cover(noise(seed + 1, 1.6, 1.3, period, period), height.shape) * .018 + cover(noise(seed + 2, .22, .22, period, period), height.shape) * .020
    brushed = cover(noise(seed + 3, 7, .22, period, period), height.shape) * .016
    spots = np.clip(cover(noise(seed + 4, 1.1, 1.1, period, period), height.shape) - 1.9, 0, 1) * .09
    marks = cover(scratches(seed + 5, 150 * period ** 2 // PERIOD ** 2, 26, period), height.shape)
    curve = ndimage.gaussian_laplace(height, .5 * FINE) * FINE * FINE
    deep, edge = np.clip(curve, 0, 1.2), np.clip(-curve, 0, 1.2)
    rub = .6 + .4 * np.clip(cover(noise(seed + 6, 3, 3, period, period), height.shape), -1, 1)
    value = .52 + tone + .62 * (lit - LIGHT[2]) + .30 * (shine - flat) + wear * (uneven + brushed - spots + marks * np.where(lit > .5, .09, .05)) - .16 * deep + .16 * edge * rub
    return ramp(np.clip(value, 0, 1), BRASS)


def wood(seed, width, height, plank=0.0, dark=0.0, figure=1.0):
    """Walnut: fibres, pores and the slow figure of a sawn board; the grain runs across. Planks of this height, each another board."""
    rows, columns = round(height * FINE), round(width * FINE)
    boards = max(1, round(height / plank)) if plank else 1
    out = np.zeros((rows, columns))
    each = rows // boards
    for board in range(boards):
        s = seed + 31 * board
        r = rng(s)
        wave = noise(s, 42, 9, width, height / boards)
        bend = noise(s + 1, 90, 20, width, height / boards)
        y = (np.arange(each) + .5)[:, None] / FINE
        x = np.linspace(0, 2 * np.pi, columns, endpoint=False)[None, :]
        # The figure: rings cut lengthwise, so long pointed arches around a middle that wanders.
        middle = height / boards * r.uniform(.3, .7)
        way = np.sqrt((y - middle + 5 * bend) ** 2 + (26 * np.sin(x / 2 + r.uniform(0, 3)) ** 2) ** 2 + 4) + 2.2 * wave
        ring = (way / r.uniform(5.5, 7.5)) % 1
        ring = np.where(ring < .82, ring / .82, (1 - ring) / .18) - .5
        ring = ndimage.gaussian_filter(ring, (.35 * FINE, 2 * FINE), mode="wrap")
        fibre = noise(s + 2, 26, .30, width, height / boards)
        fine = noise(s + 3, 7, .14, width, height / boards)
        pore = np.clip(noise(s + 4, 2.6, .16, width, height / boards) - 1.5, 0, 1.2)
        tone = noise(s + 5, 60, 16, width, height / boards)
        out[board * each:(board + 1) * each] = .47 - dark + r.uniform(-.05, .05) + .15 * figure * ring * (1 + .35 * tone) + .045 * fibre + .035 * fine + .05 * tone - .20 * pore
    colours = ramp(np.clip(out, 0, 1), [(0, "#080402"), (.2, "#1c0f08"), (.4, "#331d10"), (.6, "#52301b"), (.8, "#74492a"), (1, "#97683f")])
    if plank:
        y = (np.arange(rows) + .5) / FINE % (height / boards)
        seam = np.minimum(y, height / boards - y)
        gap = np.exp(-(seam / .75) ** 2)[:, None, None]
        lip = (np.exp(-((y - 2.1) / .7) ** 2) * .10)[:, None, None]
        colours = np.clip(colours * (1 - .85 * gap) + lip * colour("#b98556"), 0, 1)
    return colours


def glass(seed, width, height, moved=False):
    """Smoked glass: nearly black, a little green, with the small seeds of old panes. Drawn by hand, so its face runs in long low waves,
    and the light from the upper left lies on the side of each wave that looks to it."""
    wave = noise(seed + 5, 62, 11, width, height, moved) + .45 * noise(seed + 6, 30, 5, width, height, moved)
    down, along = (np.roll(wave, 2, side) - np.roll(wave, -2, side) for side in (0, 1))
    if moved:
        beyond = bricks(wave, 2)
        down = beyond[:-4] - beyond[4:]
    light = np.clip((-down - along) / (np.abs(down).std() * 2.2 + 1e-9), -1.6, 2.4) * (wave.std() > .2)
    thick = noise(seed, 34, 26, width, height, moved)
    fine = noise(seed + 1, .3, .3, width, height, moved)
    bubble = np.clip(noise(seed + 3, .8, .4, width, height, moved) - 3.1, 0, .8)
    value = .33 + .022 * thick + .032 * light + .020 * fine + .45 * bubble
    return ramp(np.clip(value, 0, 1), [(0, "#05080a"), (.3, "#0e1416"), (.6, "#1b2526"), (1, "#4a5a58")])


def over(under, colours, alpha):
    """Lays colours on a picture of (r, g, b, a), straight alpha."""
    alpha = np.clip(alpha, 0, 1)
    below = under[..., 3] * (1 - alpha)
    total = alpha + below
    safe = np.where(total > 0, total, 1)
    out = np.empty_like(under)
    out[..., :3] = (np.broadcast_to(colours, under[..., :3].shape) * alpha[..., None] + under[..., :3] * below[..., None]) / safe[..., None]
    out[..., 3] = total
    return out


def empty(width, height):
    return np.zeros((round(height * FINE), round(width * FINE), 4))


def shadow(alpha, blur=2.2, by=(1.6, 2.2), force=.6):
    """A short soft shadow to the lower right."""
    moved = ndimage.shift(alpha, (by[1] * FINE, by[0] * FINE), order=1)
    return np.clip(ndimage.gaussian_filter(moved, blur * FINE), 0, 1) * force


def linear(c):
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def srgb(c):
    return np.where(c <= .0031308, c * 12.92, 1.055 * np.clip(c, 0, 1) ** (1 / 2.4) - .055)


def reduce(picture, by):
    """Smaller by a whole number, in linear light with the alpha taken in."""
    a = picture[..., 3:]
    light = np.concatenate([linear(picture[..., :3]) * a, a], -1)
    rows, columns = light.shape[0] // by, light.shape[1] // by
    light = light[:rows * by, :columns * by].reshape(rows, by, columns, by, 4).mean((1, 3))
    a = light[..., 3:]
    return np.concatenate([srgb(np.where(a > 0, light[..., :3] / np.where(a > 0, a, 1), 0)), a], -1)
