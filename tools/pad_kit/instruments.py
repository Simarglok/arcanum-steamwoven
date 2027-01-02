"""What the page Character shows of the hero: the signs of the sixteen skills and of their four groups, the dial of the alignment and the scale of the aptitude (ARC-GPAD-7116).

Every shape, ring, stroke and letter is drawn by rule around one centre. Three pictures in `painted/`, made for this kit by Codex (gpt-6.3-astra, images) from words alone, give what a rule gives badly:
  skills.png   the sixteen things on black, four in a row, in the order of SKILLS
  brass.png    the tarnish of old brass, laid on the brass of the kit
  face.png     the grain of the card of a dial
No picture of the original game was a source or a reference of them (the words they were made from: painted/README.md). parts.py makes the files.
"""
import functools
import pathlib

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage
from scipy.interpolate import CubicSpline

from surface import *

HERE = pathlib.Path(__file__).resolve().parent
# In the order of the painted sheet, row by row.
SKILLS = ("bow", "dodge", "melee", "throwing", "backstab", "pickpocket", "prowling", "spottraps", "gambling", "haggling", "persuasion", "healing", "repair", "picklocks", "disarmtraps", "firearms")
GROUPS = ("fight", "thief", "social", "tech")
DIAL, NEEDLE, SCALE, POINTER = (300, 300), (30, 150), (528, 90), (30, 54)
PARTS = {**{"skill." + name: ("fit", 0, 0, 72, 72) for name in SKILLS}, **{"group." + name: ("fit", 0, 0, 48, 48) for name in GROUPS},
         "dial": ("fit", 0, 0, *DIAL), "dial.needle": ("fit", 0, 0, *NEEDLE), "scale": ("fit", 0, 0, *SCALE), "scale.pointer": ("fit", 0, 0, *POINTER)}

INK = {"wood": "#1c130b", "glass": "#d5dcd6"}  # strokes and signs on the face of the dial
GROUND = {"wood": ((0, "#4a3422"), (.55, "#2a1b10"), (1, "#0f0804")), "glass": ((0, "#2d4148"), (.55, "#16242a"), (1, "#070d10"))}  # behind a sign, from its light upper left to its rim
MIDDLE = 150  # of ring, strokes, hub and needle alike, on both sides
LEAN = 90  # degrees the needle leans at 100
DOT = 3.02  # units for one dot of the original's dial
SIGN = 75, -31  # the middle of the sign of good from MIDDLE; above the needle that lies level at 100
CAP, BASE, LETTERS_AT = 26, -58, {"E": -30, "&": -.5, "G": 32}  # the letters of the dial: how high, the line they stand on and the middle of each from MIDDLE
REACH = 84, 444  # where -100 and 100 stand on the scale


@functools.cache
def painted(name):
    return np.asarray(Image.open(HERE / "painted" / (name + ".png")).convert("RGB")) / 255


def texture(name, width, height, scale):
    """The unevenness of a painted material, around 1, over so many units; scale: pixels of the picture a unit."""
    picture = painted(name)
    x, y = grid(width, height)
    at = np.stack([np.minimum(y * scale, picture.shape[0] - 1), np.minimum(x * scale, picture.shape[1] - 1)])
    found = np.stack([ndimage.map_coordinates(ndimage.gaussian_filter(picture[..., i], .5 * scale / FINE), at, order=1) for i in range(3)], -1)
    return found / picture.mean((0, 1))


def metal(picture, height, alpha, patina=.8, **how):
    """The brass of the kit with the tarnish of the painted plate."""
    size = height.shape[1] / FINE, height.shape[0] / FINE
    return over(picture, np.clip(brass(height, **how) * texture("brass", *size, 627 / 330) ** patina, 0, 1), alpha)


def torus(distance, half, height):
    """A rounded moulding around the line where the distance is 0."""
    return height * np.sqrt(np.clip(1 - (distance / half) ** 2, 0, 1))


# ---- the signs: one thing each, in a thin ring of brass

@functools.cache
def things():
    """The sixteen things cut from their black ground: (colours, alpha), each square and as large as the circle around it."""
    sheet, out = painted("skills"), {}
    rows, columns = sheet.shape[0] / 4, sheet.shape[1] / 4
    light = ndimage.gaussian_filter(sheet.max(2), .8)
    marks, count = ndimage.label(light < .06)  # the ground around a thing and in its openings; a spot smaller than that is a dark place of the thing itself
    open_ = np.isin(marks, 1 + np.nonzero(ndimage.sum(light < .06, marks, range(1, count + 1)) > 90)[0])
    solid = ndimage.binary_opening(~open_, iterations=1)
    pieces, count = ndimage.label(ndimage.binary_dilation(solid, iterations=3))
    middles = ndimage.center_of_mass(solid, pieces, range(1, count + 1))
    sizes = ndimage.sum(solid, pieces, range(1, count + 1))
    for i, name in enumerate(SKILLS):
        mine = [k + 1 for k, (y, x) in enumerate(middles) if sizes[k] > 60 and (int(y // rows), int(x // columns)) == divmod(i, 4)]
        mask = solid & np.isin(pieces, mine)
        ys, xs = np.nonzero(mask ^ ndimage.binary_erosion(mask))
        cx, cy, r = circle(xs.astype(float), ys.astype(float))
        out[name] = sheet, ndimage.gaussian_filter(ndimage.binary_erosion(mask, iterations=1).astype(float), .8), cx, cy, r
    return out


def circle(x, y):
    """The smallest circle around points, near enough: its middle goes a little to the farthest point, again and again."""
    cx, cy = (x.min() + x.max()) / 2, (y.min() + y.max()) / 2
    for i in range(1, 2000):
        k = np.argmax(np.hypot(x - cx, y - cy))
        cx, cy = cx + (x[k] - cx) / (i + 1), cy + (y[k] - cy) / (i + 1)
    return cx, cy, np.hypot(x - cx, y - cy).max()


def medal(theme, size, seed):
    """A thin ring of brass around a dark ground that is a little domed, as the signs of crafts and colleges: the picture, and the coordinates from its middle."""
    x, y = grid(size, size)
    x, y = x - size / 2, y - size / 2
    far, outer = np.hypot(x, y), size / 2 - .6
    wide = size * .062
    ground = ramp(np.clip(np.hypot(x + .25 * outer, y + .3 * outer) / (1.25 * outer), 0, 1), GROUND[theme])
    picture = over(empty(size, size), ground, inside(far - outer + wide / 2))
    picture = over(picture, colour("#000000"), np.clip((far - outer + wide + 2.2) / 2.2, 0, 1) ** 2 * .55 * inside(far - outer + wide / 2))
    return metal(picture, torus(far - outer + wide / 2, wide / 2, wide * .42), inside(far - outer) * inside(outer - wide - far), seed=seed, tone=.05 if theme == "wood" else .0), x, y, outer - wide


def skill(theme, name):
    picture, x, y, room = medal(theme, 72, 811 + SKILLS.index(name))
    sheet, alpha, cx, cy, r = things()[name]
    k = r / (room - .4)
    at = np.stack([cy + y * k, cx + x * k])
    blur = .4 * k / FINE
    mask = ndimage.map_coordinates(ndimage.gaussian_filter(alpha, blur), at, order=1, mode="constant")
    colours = np.stack([ndimage.map_coordinates(ndimage.gaussian_filter(sheet[..., i], blur), at, order=1, mode="nearest") for i in range(3)], -1)
    picture = over(picture, colour("#000000"), shadow(mask, 1.3, (1.2, 1.6), .75) * inside(np.hypot(x, y) - room))
    return over(picture, np.clip(colours ** .84 * 1.14, 0, 1), mask)


def raised(theme, shape):
    """The sign of a group: a flat shape of brass with one bevel, its shadow on the ground."""
    picture, x, y, room = medal(theme, 48, 841)
    form = shape(x, y)
    picture = over(picture, colour("#000000"), shadow(inside(form), .9, (.8, 1.1), .8) * inside(np.hypot(x, y) - room))
    return over(picture, np.clip(brass(bevel(form, 1.5, 1.2), seed=845, tone=.10), 0, 1), inside(form))


LINE = 1.5  # half the weight of a line in the four signs


def swords(x, y):
    form = np.full(x.shape, 1e3)
    for side in (-1, 1):
        u, v = (side * x - y) * .7071, (side * x + y) * .7071  # along the blade to its point, and across it
        blade = np.maximum(np.maximum(np.abs(v) - 2.5, np.abs(v) + (u - 18.5) * .8), -9 - u)
        form = np.minimum(form, np.minimum(blade, np.minimum(segment(u, v, -8.5, -6, -8.5, 6, LINE * 1.15), segment(u, v, -8.5, 0, -15.5, 0, LINE * 1.15))))
    return form


def half_mask(x, y):
    side = np.abs(x)
    form = np.maximum(box(x, y, -17.5, -8.5, 17.5, 9.5, 8), -disc(side, y, 0, 14.5, 7.2))
    form = np.maximum(form, -disc(side, y, 0, -12.5, 6.2))
    eye = np.hypot((side - 8.4) / 1.5, y - .2 + (side - 8.4) * .16) - 3.
    return np.maximum(form, -eye)


def speech(x, y):
    tail = np.maximum(np.maximum(-11.5 - x, 4 - y), (x + 11.5) * .8 + (y - 15.5) * .9)
    form = np.minimum(box(x, y, -16.5, -12.5, 16.5, 7.5, 5), tail)
    return np.maximum(form, -np.minimum(segment(x, y, -9, -6, 9, -6, LINE), segment(x, y, -9, .6, 3.5, .6, LINE)))


def gear(x, y):
    """Nine teeth, one of them upright, that grow a little narrower, and a round hole: the kind of the gear at the technological end of the scale."""
    far, turn = np.hypot(x, y), np.arctan2(x, -y)
    step = 2 * np.pi / 9
    off = np.abs((turn + step / 2) % step - step / 2) * far
    tip, root = 17., 13.4
    tooth = np.maximum(off - (2.85 - .22 * (far - root)), far - tip)
    return np.maximum(np.minimum(far - root, np.maximum(tooth, 8 - far)), 6. - far)


# ---- the dial of the alignment

def good(x, y, side):
    """The sign of good at the right, after the outline of the original's: an upright cross whose three free ends flare, on a long stem that ends below in a hook open to the left. The sign of evil is the same one turned by half a turn.
    Drawn in the dots of the original's dial, 15.6 high around 0, a dot being DOT units."""
    x, y = x * side / DOT, y * side / DOT
    def arm(along, across):  # from the middle of the cross outwards: straight, then wider to its end
        return np.maximum(np.abs(across) - 1 - .55 * np.clip((along - 1.5) / 1.3, 0, 1) ** 1.6, np.maximum(along - 2.95, -along))
    cross = np.minimum(np.minimum(arm(x, y + 4), arm(-x, y + 4)), np.maximum(np.abs(x) - 1 - .5 * np.clip((-5.9 - y) / 1.7, 0, 1) ** 1.6, np.maximum(-7.8 - y, y - 2)))
    bend = np.array([(0, 2, 1.), (1.2, 2.75, 1.), (2., 4.2, 1.02), (1.5, 5.7, 1.), (0, 6.75, 1.), (-1.45, 5.8, 1.), (-2., 4.6, 1.1)])
    hook = stroke(x, y, [tuple(point) for point in CubicSpline(range(len(bend)), bend)(np.linspace(0, len(bend) - 1, 37))])
    return np.minimum(cross, hook) * DOT


def letters(shape):
    """E for evil at the left and G for good at the right of the needle that stands upright, with the & behind it, as on the original's dial: how much of each fine pixel they fill. The original's two small scrolls beside them are left out: they would touch the strokes of 50, and at the real size they are no more than specks."""
    picture = Image.new("L", shape[::-1])
    face = ImageFont.truetype(str(LETTERS), round(CAP / .645 * FINE))
    for letter, at in LETTERS_AT.items():
        ImageDraw.Draw(picture).text(((MIDDLE + at) * FINE, (MIDDLE + BASE) * FINE), letter, fill=255, font=face, anchor="ms", stroke_width=2, stroke_fill=255)  # half a unit heavier all round, so that the thin arms of the E hold at 1280 x 800
    return np.asarray(picture) / 255


def dial(theme):
    """A ring, a pale card cut off by a plate that carries the hub and the window. Ring, strokes, hub and needle stand around MIDDLE; the strokes go from -100 at the left over 0 at the top to 100 at the right."""
    wood = theme == "wood"
    x, y = grid(*DIAL)
    x, y = x - MIDDLE, y - MIDDLE
    far, outer, inner = np.hypot(x, y), 147., 127. if wood else 133.
    if wood:
        card = ramp(np.clip(far / 127, 0, 1) ** 3, [(0, "#d6ccb2"), (.6, "#cdc2a6"), (1, "#a99c7e")]) * texture("face", *DIAL, 627 / 300)
    else:
        card = ramp(np.clip(np.hypot(x + 30, y + 40) / 170, 0, 1), [(0, "#26383f"), (.6, "#142228"), (1, "#0a1317")]) * texture("face", *DIAL, 627 / 300) ** .6
    picture = over(empty(*DIAL), np.clip(card, 0, 1), inside(far - inner - 4))
    marks = np.full(x.shape, 1e3)
    for value in range(-100, 101, 10):
        a = np.radians(value / 100 * LEAN)
        long, half = (23, 2.1) if value % 50 == 0 else (13, 1.25)
        first = inner - 5
        marks = np.minimum(marks, np.maximum(np.abs(x * np.cos(a) + y * np.sin(a)) - half, np.abs(x * np.sin(a) - y * np.cos(a) - first + long / 2) - long / 2))
    marks = np.minimum(marks, np.minimum(good(x - SIGN[0], y - SIGN[1], 1), good(x + SIGN[0], y - SIGN[1], -1)))
    picture = over(picture, colour(INK[theme]), np.maximum(inside(marks), letters(x.shape)) * .94)
    # The ring throws its shadow on the card from the upper left.
    picture = over(picture, colour("#0a0603"), np.clip(1 - (inner - np.hypot(x - 5, y - 7)) / 11, 0, 1) ** 1.5 * .55 * inside(far - inner - 2))
    hub, slope = far - 34, np.radians(20)
    plate = np.minimum(np.abs(x) * np.sin(slope) + 9 - y * np.cos(slope) + 0., 1e3)
    plate = np.minimum(np.maximum(plate, far - inner - 2), hub)
    window = box(x, y, -47, 46, 47, 88, 3)
    solid = np.maximum(plate, -window)
    picture = over(picture, colour("#0a0603"), shadow(inside(plate), 3.2, (2.5, 2.), .6) * inside(far - inner))
    height = bevel(plate, 4, 2.6) + torus(window - 3.5, 3.5, 2.2)
    height = np.where(hub < 0, 2.6 + bevel(hub, 6, 4.5) + groove(far - 23, 1.1, 1.8), height)
    rise, head = screw_head(x, y, 17, .9)
    height = np.where(head < 0, 7.1 + rise, height) + np.where(head >= 0, -2.2 * np.exp(-(head / 1.1) ** 2), 0)
    if wood:
        picture = metal(picture, height, inside(solid), seed=861, patina=1.15, tone=.02)
    else:
        dark = ramp(np.clip(brass(height, seed=861, cloud=.5).mean(2) * 1.25, 0, 1), [(0, "#03070a"), (.55, "#26343a"), (.8, "#5d6f74"), (1, "#c9d6d6")])
        picture = over(picture, dark, inside(solid))
        edge = np.minimum(np.abs(plate + 1.6) - 1.7, np.abs(window - 3.5) - 3.)
        picture = metal(picture, height, inside(edge) * inside(solid), seed=861, tone=.08)
        picture = metal(picture, height, inside(hub), seed=861, tone=.02)
    picture = over(picture, colour("#060403" if wood else "#04080a"), inside(window))
    picture = over(picture, colour("#000000"), np.clip(1 - (y - 46) / 7, 0, 1) * .8 * inside(window))
    half = (outer - inner) / 2
    line = far - (outer + inner) / 2
    profile = torus(line, half, half * .85) + groove(far - inner - half * .55, 1., 1.3)
    return metal(picture, profile, inside(far - outer) * inside(inner - far), seed=866, patina=1., tone=.03)


def screw_head(x, y, radius, angle):
    head = disc(x, y, 0, 0, radius)
    slot = np.maximum(np.abs(x * np.sin(angle) - y * np.cos(angle)) - 2.2, head)
    return bevel(head, radius * .9, radius * .36) + np.where(head < 0, -3.4 * inside(slot), 0), head


def needle(theme):
    """Upright, and it turns around the middle of its lower edge, which lies on the middle of the dial. It begins at the hub, so that the light on the hub and its screw stays where it is."""
    x, y = grid(*NEEDLE)
    x, y = x - NEEDLE[0] / 2, NEEDLE[1] - y  # y: how far from the middle of the dial
    form = np.maximum(np.maximum(np.abs(x) - (6.2 - 5. * (y - 34) / 82), 34.5 - y), y - 116)
    steel = [(0, "#120a07"), (.5, "#2c1a13"), (1, "#6b4c3c")] if theme == "wood" else [(0, "#7d9097"), (.5, "#dfe9e8"), (1, "#ffffff")]
    picture = over(empty(*NEEDLE), colour("#050302"), ndimage.gaussian_filter(inside(form), 1.6 * FINE) * (.5 if theme == "wood" else .7) * np.clip((y - 34) / 2, 0, 1))
    return over(picture, ramp(np.clip(.95 - np.abs(x) / 4.2, 0, 1), steel), inside(form))


# ---- the scale of the aptitude

def scale(theme):
    """A strip of pale card in a frame of brass, in both themes, and long enough for a sign at each end: technology at the left, magick at the right. Strokes at the upper edge, the numbers under them."""
    wood = theme == "wood"
    x, y = grid(*SCALE)
    wide = 7 if wood else 4.5
    frame = box(x, y, 3, 6, 525, 84, 7)
    card = box(x, y, 3 + wide, 6 + wide, 525 - wide, 84 - wide, 3)
    picture = over(empty(*SCALE), colour("#000000"), shadow(inside(frame), 1.6, (1, 2), .6))
    paper = colour("#d3c8ac" if wood else "#b7b9ab") * np.clip(texture("face", *SCALE, 627 / 528), 0, 1.2)
    picture = over(picture, np.clip(paper, 0, 1), inside(card - 1))
    picture = over(picture, colour("#2a1a0c" if wood else "#10181a"), np.clip(1 + card / 9, 0, 1) ** 2 * .35 * inside(card - 1))
    marks = np.full(x.shape, 1e3)
    for i in range(21):
        at, long, half = REACH[0] + (REACH[1] - REACH[0]) * i / 20, 27 if i % 5 == 0 else 17, 1.7 if i % 5 == 0 else 1.1
        marks = np.minimum(marks, box(x, y, at - half, 6 + wide, at + half, 6 + wide + long))
    ink = colour("#1c130b")
    picture = over(picture, ink, inside(marks) * .92)
    letters = Image.new("L", (x.shape[1], x.shape[0]))
    pen, font = ImageDraw.Draw(letters), ImageFont.truetype(str(FONT), 37 * FINE)
    font.set_variation_by_axes([650])
    for share, word in ((.25, "50"), (.5, "0"), (.75, "50")):
        pen.text(((REACH[0] + (REACH[1] - REACH[0]) * share) * FINE, 73 * FINE), word, fill=255, font=font, anchor="ms")
    picture = over(picture, ink, np.asarray(letters) / 255 * .94)
    picture = over(picture, colour("#000000"), np.clip(1 - (y - 6 - wide) / 5, 0, 1) * .5 * inside(card))
    along = np.minimum(-frame, wide)
    return metal(picture, torus(along - wide / 2, wide / 2, wide * .42), inside(frame) * inside(-card), seed=871, tone=.05)


def pointer(theme):
    """It rides on the upper edge of the frame and its point, red as that of the original, ends on the strokes."""
    x, y = grid(*POINTER)
    x = x - POINTER[0] / 2
    form = np.maximum(np.maximum(np.abs(x) - 11, 3 - y), (np.abs(x) * .88 + (y - 46) * .475))
    picture = over(empty(*POINTER), colour("#050201"), np.clip(ndimage.gaussian_filter(inside(form - 1), .9 * FINE), 0, 1) * .85)
    height = bevel(form, 5, 3.6) + groove(y - 11, .8, 1.) + groove(y - 15, .8, 1.)
    picture = metal(picture, height, inside(form), seed=875, tone=.10, patina=.5)
    red = np.maximum(form + 2, 18.5 - y)
    return over(picture, ramp(np.clip(.55 - x / 16 + .2 * (-red < 1), 0, 1), [(0, "#4a0806"), (.5, "#a8140e"), (1, "#f0564a")]), inside(red))


FONT = HERE.parents[1] / "assets/fonts/alegreya/Alegreya[wght].ttf"
LETTERS = HERE.parents[1] / "assets/fonts/libertinusserif/LibertinusSerif-SemiBold.ttf"  # of the free fonts here the nearest to the letters of the original's dial
SHAPES = {"fight": swords, "thief": half_mask, "social": speech, "tech": gear}


def draw(theme, name):
    if name.startswith("skill."):
        return skill(theme, name[6:])
    if name.startswith("group."):
        return raised(theme, SHAPES[name[6:]])
    return {"dial": dial, "dial.needle": needle, "scale": scale, "scale.pointer": pointer}[name](theme)
