"""The picture of the launcher's first page, drawn by rule: a town whose chimneys give up threads of steam, which weave themselves into cloth in
the sky, and an airship on its way through them. In wood it is laid in with pieces of other woods, in glass it is etched.

Every line is a number below; no picture was read or traced.
"""
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

from parts import bevel, colour, draws, empty, glass, grid, inside, metal, noise, over, ramp, shadow, wood
from surface import FINE

WIDTH, HEIGHT = 996, 690
GROUND = 676  # where the town stands


class Layer:
    """A mask at FINE pixels a unit, drawn with polygons, circles and lines."""

    def __init__(self, size=1.0, about=(0, 0), to=(0, 0)):
        """With a size everything is drawn that much larger about a point, which comes to stand at another."""
        self.size, self.about, self.to = size, about, to
        self.image = Image.new("L", (WIDTH * FINE, HEIGHT * FINE))
        self.draw = ImageDraw.Draw(self.image)

    def at(self, x, y):
        return tuple(((side - about) * self.size + to) * FINE for side, about, to in zip((x, y), self.about, self.to))

    def poly(self, *points, fill=255):
        self.draw.polygon([self.at(*point) for point in points], fill=fill)

    def rect(self, left, top, right, bottom, fill=255):
        (x0, y0), (x1, y1) = self.at(left, top), self.at(right, bottom)
        self.draw.rectangle((x0, y0, x1 - 1, y1 - 1), fill=fill)

    def round(self, cx, cy, rx, ry=None, fill=255):
        ry = ry or rx
        self.draw.ellipse(self.at(cx - rx, cy - ry) + self.at(cx + rx, cy + ry), fill=fill)

    def line(self, points, width, fill=255):
        self.draw.line([self.at(*point) for point in points], fill=fill, width=max(1, round(width * FINE)), joint="curve")

    def mask(self):
        return ndimage.gaussian_filter(np.asarray(self.image, float) / 255, .6)


def window(holes, x, y, w=5, h=8, arch=False):
    holes.rect(x, y, x + w, y + h)
    if arch:
        holes.round(x + w / 2, y, w / 2)


def house(layer, holes, left, width, top, roof, chimneys=(), rows=2, hip=False):
    """A house with its roof, its chimneys and lit windows."""
    right = left + width
    layer.rect(left, top, right, GROUND)
    slope = width * (.22 if hip else .5)
    layer.poly((left - 4, top), (left + slope, top - roof), (right - slope, top - roof), (right + 4, top))
    for at, high in chimneys:
        x = left + at
        layer.rect(x, top - roof - high, x + 9, top)
        layer.rect(x - 1.5, top - roof - high - 3, x + 10.5, top - roof - high + 1)
    count = max(1, int((width - 8) // 14))
    step = width / count
    for row in range(rows):
        for column in range(count):
            if (column * 7 + row * 5 + int(left)) % 4:
                window(holes, left + step * (column + .5) - 2.5, top + 10 + row * 19, arch=row == 0)


def far_town():
    """The row behind: roofs, a dome, a gasholder, factory chimneys."""
    layer, holes = Layer(), Layer()
    r = np.random.default_rng(7)
    x = -12
    while x < WIDTH + 10:
        w = int(r.integers(34, 62))
        house(layer, holes, x, w, GROUND - int(r.integers(66, 104)), int(r.integers(14, 30)), [(int(r.integers(5, w - 14)), int(r.integers(4, 12)))], rows=2, hip=bool(r.integers(0, 2)))
        x += w
    # A dome on its drum.
    layer.rect(372, GROUND - 136, 448, GROUND)
    layer.round(410, GROUND - 138, 34, 42)
    layer.rect(406, GROUND - 200, 414, GROUND - 176)
    layer.round(410, GROUND - 203, 4)
    for at in range(5):
        window(holes, 380 + at * 13.5, GROUND - 128, 6, 16, True)
    return layer, holes


# Where the steam begins: the middle and the top of each tall chimney.
STACKS = [(96, 452, 15), (214, 492, 12), (322, 468, 14), (586, 486, 13), (700, 448, 16)]


def near_town():
    """The row in front: works with tall chimneys, a clock tower, a viaduct with a train."""
    layer, holes = Layer(), Layer()
    for cx, top, half in STACKS:
        layer.poly((cx - half * .62, top), (cx + half * .62, top), (cx + half, GROUND), (cx - half, GROUND))
        layer.rect(cx - half * .9, top - 2, cx + half * .9, top + 5)
        layer.rect(cx - half * .78, top + 11, cx + half * .78, top + 14)
    # Works: saw-tooth roofs.
    for left, count, top in ((40, 5, GROUND - 52), (560, 6, GROUND - 56)):
        for at in range(count):
            x = left + at * 32
            layer.poly((x, GROUND), (x, top - 20), (x + 32, top), (x + 32, GROUND))
            holes.poly((x + 2.5, top - 12), (x + 8, top - 9), (x + 8, top + 4), (x + 2.5, top + 4))
            window(holes, x + 12, top + 18, 11, 16, True)
    house(layer, holes, -8, 52, GROUND - 84, 30, [(10, 10), (34, 6)], rows=3)
    house(layer, holes, 200, 60, GROUND - 70, 26, [(40, 9)], rows=2)
    house(layer, holes, 262, 44, GROUND - 92, 34, [(8, 8)], rows=3)
    house(layer, holes, 306, 74, GROUND - 62, 22, [(12, 8), (54, 8)], rows=2, hip=True)
    # The clock tower.
    layer.rect(470, GROUND - 176, 510, GROUND)
    layer.rect(465, GROUND - 180, 515, GROUND - 173)
    layer.rect(467, GROUND - 132, 513, GROUND - 127)
    layer.poly((468, GROUND - 180), (490, GROUND - 246), (512, GROUND - 180))
    layer.rect(488.6, GROUND - 264, 491.4, GROUND - 240)
    holes.round(490, GROUND - 153, 14)
    for row in range(4):
        window(holes, 479, GROUND - 112 + row * 25, 6, 12, True)
        window(holes, 495, GROUND - 112 + row * 25, 6, 12, True)
    house(layer, holes, 386, 78, GROUND - 78, 30, [(14, 9), (56, 9)], rows=2)
    house(layer, holes, 512, 48, GROUND - 74, 30, [(30, 8)], rows=2)
    # The viaduct and its train.
    top = GROUND - 62
    layer.rect(752, top, WIDTH, GROUND)
    layer.rect(748, top - 4, WIDTH, top + 3)
    for at in range(6):
        cx = 778 + at * 46
        holes.round(cx, GROUND - 32, 17, 19, fill=128)
        holes.rect(cx - 17, GROUND - 32, cx + 17, GROUND, fill=128)
    rail = top - 4
    for cx in (796, 812, 828, 846):
        layer.round(cx, rail - 5.5, 6)
    layer.rect(790, rail - 24, 840, rail - 7)          # the boiler
    layer.round(790, rail - 15.5, 8.5)
    layer.rect(838, rail - 34, 860, rail - 6)          # the cab
    layer.rect(834, rail - 37, 864, rail - 33)
    layer.poly((797, rail - 24), (795, rail - 40), (807, rail - 40), (805, rail - 24))
    layer.round(820, rail - 25, 5)
    window(holes, 844, rail - 29, 9, 8)
    for left in (868, 916, 964):
        layer.rect(left, rail - 28, left + 44, rail - 6)
        layer.rect(left - 2, rail - 32, left + 46, rail - 27)
        for cx in (left + 9, left + 35):
            layer.round(cx, rail - 5, 5)
        for at in range(4):
            window(holes, left + 4 + at * 10, rail - 23, 6, 8)
    layer.rect(856, rail - 11, WIDTH, rail - 8)
    layer.rect(-4, GROUND - 2, WIDTH, GROUND + 4)
    layer.rect(-4, GROUND - 46, 752, GROUND)  # yard walls, so no light stands between two houses
    return layer, holes


def clock(layer):
    """Hands and hours over the lit face."""
    cx, cy = 490, GROUND - 153
    for hour in range(12):
        a = hour * np.pi / 6
        layer.line([(cx + 10.5 * np.cos(a), cy + 10.5 * np.sin(a)), (cx + 12.8 * np.cos(a), cy + 12.8 * np.sin(a))], 1.2)
    layer.line([(cx, cy), (cx - 5, cy - 5.5)], 2)
    layer.line([(cx, cy), (cx + 2, cy - 10)], 1.4)


def airship():
    """A long hull with ribs, a car on its keel, fins and a screw."""
    cx, cy, half, high = 700, 252, 150, 37
    t = np.linspace(0, np.pi, 120)
    hull = [(cx - half * np.cos(a), cy - high * np.sin(a) ** .72) for a in t] + [(cx + half * np.cos(a), cy + high * np.sin(a) ** .72) for a in t]
    # It sails between the steam of two chimneys, so no thread ends at its car.
    place = (.76, (cx, cy), (562, 246))
    body, lines, car = Layer(*place), Layer(*place), Layer(*place)
    body.poly(*hull)
    car.poly((cx + 104, cy - 14), (cx + 168, cy - 50), (cx + 172, cy - 12), (cx + 140, cy - 2))
    car.poly((cx + 104, cy + 14), (cx + 168, cy + 50), (cx + 172, cy + 12), (cx + 140, cy + 2))
    car.poly((cx + 100, cy - 3), (cx + 176, cy - 9), (cx + 176, cy + 9), (cx + 100, cy + 3))
    for bend in (-.62, -.22, .22, .62):
        lines.line([(cx - half * .985 * np.cos(a), cy + bend * high * np.sin(a) ** .72) for a in t], 1.1)
    for at in (-.78, -.52, -.24, .06, .36, .64):
        x, room = cx + at * half, high * (1 - at * at) ** .36
        lines.line([(x + 5 * np.cos(b) * .9, cy + room * np.sin(b)) for b in np.linspace(-np.pi / 2, np.pi / 2, 30)], 1.1)
    keel = cy + high + 14
    car.poly((cx - 62, keel - 4), (cx + 48, keel - 4), (cx + 36, keel + 13), (cx - 48, keel + 13))
    car.rect(cx - 66, keel - 7, cx + 52, keel - 3)
    for x in (cx - 56, cx - 20, cx + 14, cx + 42):
        car.line([(x, keel - 5), (x + (6 if x < cx else -6), cy + high - 4)], 1.4)
    car.poly((cx + 46, keel), (cx + 62, keel + 2), (cx + 62, keel + 6), (cx + 42, keel + 8))
    car.round(cx + 65, keel + 4, 2.2, 15)
    lights = Layer(*place)
    for at in range(8):
        window(lights, cx - 46 + at * 10, keel + 0, 5.5, 6)
    return body, lines, car, lights


def threads():
    """The steam: each thread rises from its chimney and turns into the cloth, where the threads of one way pass over and under those of the other."""
    along = []  # the threads that run from left to right, as the cloth hangs in the wind
    for row in range(9):
        def line(x, row=row):
            return 250 + row * 13 + 26 * np.sin(x / 150 + .5) * (1 - row * .03) - x * .085 + 9 * np.sin(x / 61 + row * .22)
        along.append(line)
    up = []
    for number, (cx, top, _) in enumerate(STACKS):
        for side in (-1, 0, 1):
            up.append((cx, top, side, number))
    return along, up


def risen(cx, top, side, number, s):
    """A point of a rising thread, s from 0 at the chimney to 1 where it is lost above the cloth."""
    lean = 120 + 14 * number
    x = cx + side * (2.5 + 15 * s ** .8) + lean * s ** 1.7 + 9 * np.sin(s * 7 + number * 1.3) * s * (1 - s * .4)
    y = top - 4 - (top - 196) * s
    return x, y


def steam():
    """The lines of the threads that run along, and of the rising ones."""
    along, up = threads()
    xs = np.linspace(-6, WIDTH + 6, 700)
    run = [[(x, line(x)) for x in xs] for line in along]
    rise = [[risen(*one, s) for s in np.linspace(0, 1, 260)] for one in up]
    return run, rise


def woven():
    """The mask of the threads, with a dark gap where one passes under another."""
    image = Image.new("L", (WIDTH * FINE, HEIGHT * FINE))
    draw = ImageDraw.Draw(image)
    run, rise = steam()

    def stroke(points, width, fill):
        points = [(x * FINE, y * FINE) for x, y in points]
        draw.line(points, fill=fill, width=round(width * FINE), joint="curve")

    for points in run:
        stroke(points, 3.2, 255)
    for points in rise:
        stroke(points, 7.0, 0)
        stroke(points, 3.6, 255)
    # Where the threads of the cloth come up again over the rising ones: every second crossing.
    for r_at, line in enumerate(run):
        ys = np.array([p[1] for p in line])
        xs = np.array([p[0] for p in line])
        for u_at, points in enumerate(rise):
            px, py = np.array([p[0] for p in points]), np.array([p[1] for p in points])
            off = py - np.interp(px, xs, ys)
            for cross in np.nonzero(np.diff(np.sign(off)))[0]:
                if (r_at + u_at) % 2:
                    continue
                near = np.abs(xs - px[cross]) < 7
                piece = [(x, y) for x, y, ok in zip(xs, ys, near) if ok]
                if len(piece) > 1:
                    stroke(piece, 7.0, 0)
                    stroke(piece, 3.2, 255)
    return ndimage.gaussian_filter(np.asarray(image, float) / 255, .6)


def fade():
    """The cloth thins out towards the top and where the page begins."""
    x, y = grid(WIDTH, HEIGHT)
    left = np.clip((x + 60) / 200, 0, 1)
    right = np.clip((WIDTH - x) / 160, 0, 1)
    above = np.clip((y - 178) / 90, 0, 1)
    return left * (above * above * (3 - 2 * above)) * (.25 + .75 * right)


def veneer(seed, stops, upright=False, dark=0.0, figure=.6):
    """A board of another wood: the walnut of the kit with its own colours."""
    board = wood(seed, HEIGHT, WIDTH, dark=dark, figure=figure).transpose(1, 0, 2) if upright else wood(seed, WIDTH, HEIGHT, dark=dark, figure=figure)
    return ramp(np.clip(board.mean(-1) * 2.1, 0, 1), stops)


MAPLE = [(0, "#4a2c12"), (.4, "#8a5f31"), (.7, "#b48648"), (1, "#d6ab68")]
CHERRY = [(0, "#2a0f06"), (.4, "#592813"), (.7, "#7b3e20"), (1, "#9a5a32")]
EBONY = [(0, "#050302"), (.5, "#130b07"), (1, "#2a1a10")]
PEAR = [(0, "#2c1709"), (.4, "#5d3a1c"), (.7, "#7d5530"), (1, "#9a7040")]


def inlay(picture, mask, wood_of, strength=1.0):
    """A piece let into the board: its own wood, a fine dark joint around it and a little light on the joint's lower side."""
    picture = over(picture, wood_of, mask * strength)
    low = ndimage.shift(mask, (.35 * FINE, .25 * FINE), order=1)
    edge = ndimage.gaussian_gradient_magnitude(mask, .28 * FINE)
    edge = np.clip(edge / (edge.max() + 1e-9) * 1.7, 0, 1)
    return over(picture, colour("#070301"), edge * .8 * strength), low


@draws("wood", "picture")
def _():
    far, far_holes = (layer.mask() for layer in far_town())
    near, near_holes = (layer.mask() for layer in near_town())
    body, lines, car, lights = (layer.mask() for layer in airship())
    hands = Layer()
    clock(hands)
    maple = veneer(701, MAPLE)
    picture = empty(WIDTH, HEIGHT)
    soft = fade()
    cloth = woven() * soft
    picture, _ = inlay(picture, cloth, maple, .80)
    picture = over(picture, colour("#000000"), np.clip(body + car, 0, 1) * 1.0)
    picture, _ = inlay(picture, body, veneer(711, CHERRY, figure=.9))
    picture = over(picture, colour("#0a0402"), lines * body * .85)
    picture, _ = inlay(picture, car, veneer(715, EBONY))
    picture, _ = inlay(picture, lights, maple)
    picture, _ = inlay(picture, far, veneer(721, PEAR, upright=True, dark=.10), .92)
    picture = over(picture, colour("#0a0402"), far_holes * far * .55)
    picture, _ = inlay(picture, near, veneer(731, EBONY, upright=True))
    picture, _ = inlay(picture, np.where(near_holes > .75, near_holes, 0) * near, maple)
    picture = over(picture, veneer(721, PEAR, upright=True, dark=.16), np.where((near_holes > .2) & (near_holes < .75), 1, 0) * near * .95)
    picture = over(picture, colour("#0a0402"), hands.mask())
    return line_below(picture, 0)


def line_below(picture, tone):
    """A wire of brass the town stands on."""
    x, y = grid(WIDTH, HEIGHT)
    wire = np.abs(y - GROUND - 3.5) - 1.1
    ends = np.clip((WIDTH - x) / 120, 0, 1)
    picture[..., 3] *= (y < GROUND + 4)
    return metal(picture, 1.1 * np.sqrt(np.clip(1 - (np.abs(y - GROUND - 3.5) / 1.1) ** 2, 0, 1)), inside(wire) * ends, seed=741, tone=tone, period=48)


@draws("glass", "picture")
def _():
    """Etched: frosted where the sand has bitten, so it catches a little of the light; drawn lines are cut deeper and brighter."""
    far, far_holes = (layer.mask() for layer in far_town())
    near, near_holes = (layer.mask() for layer in near_town())
    body, lines, car, lights = (layer.mask() for layer in airship())
    hands = Layer()
    clock(hands)
    frost = np.clip(1 + .10 * noise(751, .35, .35, 240, 138), 0, 2)
    frost = np.tile(frost, (HEIGHT // 138 + 1, WIDTH // 240 + 1))[:HEIGHT * FINE, :WIDTH * FINE]
    cold, warm = colour("#8fa9a2"), colour("#c98f3c")
    picture = empty(WIDTH, HEIGHT)
    cloth = woven() * fade()
    picture = over(picture, cold, cloth * .34 * frost)

    def etched(picture, mask, inner, edge):
        """A frosted face that is thickest at its upper edge, and the cut line around it."""
        rim = np.clip(ndimage.gaussian_gradient_magnitude(mask, .3 * FINE), 0, None)
        rim = np.clip(rim / (rim.max() + 1e-9) * 1.6, 0, 1)
        picture = over(picture, colour("#070b0d"), mask * .88)
        picture = over(picture, cold, mask * inner * frost)
        return over(picture, cold, rim * edge)

    picture = etched(picture, far, .10, .34)
    picture = over(picture, cold, far_holes * far * .12)
    picture = etched(picture, body, .20, .55)
    picture = over(picture, cold, lines * body * .42)
    picture = etched(picture, car, .12, .55)
    picture = over(picture, warm, lights * .75)
    picture = etched(picture, near, .045, .50)
    lit = np.where(near_holes > .75, near_holes, 0) * near
    glow = ndimage.gaussian_filter(lit, 2.2 * FINE)
    picture = over(picture, warm, np.clip(glow, 0, 1) * .22)
    picture = over(picture, warm, lit * .62)
    picture = over(picture, cold, np.where((near_holes > .2) & (near_holes < .75), 1, 0) * near * .10)
    picture = over(picture, colour("#0b0d0c"), hands.mask())
    return line_below(picture, -.08)
