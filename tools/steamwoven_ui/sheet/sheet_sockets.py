#!/usr/bin/env python3
"""ARC-UI-5989: the character sheet's stat oval and its health and fatigue discs (`fixture.stat_oval`, `fixture.health_disc`, `fixture.fatigue_disc`), made from the original's own picture.

    PY -B tools/steamwoven_ui/sheet/sheet_sockets.py build [--local-root DIR] --out DIR [--only ID,...]      # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/sheet/sheet_sockets.py compare PICTURE X Y SCALE [--local-root DIR]            # the sheet's corner in a picture of the game, px, and px a unit
    PY -B tools/steamwoven_ui/sheet/sheet_sockets.py self-test

Art 22 paints one oval eight times and one disc twice, each time on other wood, so the middle value of the copies is the brass and the pixels where the copies differ are wood. A part is a few bands of metal bent round true curves (`oval`,
`disc`): the socket of each button, the frame, the lobe behind the socket. `solved` finds the light of every band, by its depth and by the place along it, that averaged over each original pixel gives the original's pixels back (the way
of `hud_ring_build.py`): the bright yellow edges and the dark grooves come out finer than a pixel, the steps of the pixels, which are no shape (playbook, L5), do not. The brass takes the kit's common wear (`brass.py`), the pit is the
original's dark green, and the part casts a soft shadow right and down (`SHADOWS`). Canvas, places, sockets and openings are those of the cut parts of ARC-UI-3321, so only the picture changes.

`compare` prints the mean colour of the light and the dark brass and of the pit, the original's and the picture's. Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy import sparse
from scipy.sparse import linalg

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.kit import fixtures  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.sheet import sheet_parts  # noqa: E402

SHEET = "22-char_maint"
OVAL, HEALTH, FATIGUE = "fixture.stat_oval", "fixture.health_disc", "fixture.fatigue_disc"
PLACES = {OVAL: tuple((x, 105 + 40 * row) for row in range(4) for x in (167, 310)), HEALTH: ((405, 122),), FATIGUE: ((405, 192),)}     # units: the corners of a part in the sheet
STEP, TURN = 0.2, 1.2                                        # units: the grid of the light, by depth and along the band
FINE = 6                                                     # samples a side in an original pixel
EVEN = {"bow": (2.0, 0.012), "disc": (6.0, 0.05), "ear": (6.0, 0.12)}      # how even the light is along a band and by depth: the bows' lines are fine, the disc's broad ring and the ears are calm metal
SAME = 6.0                                                   # copies of one part that differ less than this show metal, not wood
OVER = 4                                                     # samples a side in a master pixel
WEAR, LIT = 0.7, 0.0                                         # the common wear; the lit edge is the original's own
PIT = (0.0, 8.0, 0.0)
LEAN = ((0.90, 0.93, 0.50), (1.10, 1.07, 1.25))             # how far a place's red, green and blue may leave the row of `tones`
EDGE = 0.4                                                   # units: the light so near a band's edge is that of this depth
GLOW = 0.06                                                  # the light the bright lines lose to their round course, given back
GROOVE = 8.0                                                 # and the dark the grooves lose, levels
EAR, DISC_EAR = 9.5, 9.6                                     # units: the lobe behind a socket is a true circle about the button's own middle (ARC-UI-7121)
RIM = 0.55                                                   # units: the crest of a lobe's light line lies so deep under its edge
LINE = 0.5                                                   # units: and is so wide
FLAT = (7.3, 8.0)                                            # units from the middle: the lobe's flat brass beside the button's ring
JOINT = (0.5, 1.6), (1.0, 2.2)                               # units: where the frame's edge runs over a lobe it is the lobe's flat brass: wholly from so deep in the lobe, no more from so deep in the frame
DOME = 5.6                                                   # units: the radius of the dark dome in a socket
HEART = (43.5, 7.4, 28.2, 7.95, 47.05, -0.35)                   # units: the heart's middle; its lobes' middles beside and below, their radius; the tip; how far the sides bulge
SIGNS = {HEALTH: (123.0, 0.0, 0.0), FATIGUE: (0.0, 0.0, 130.0)}
SHADOWS = {OVAL: (1.5, 2.5, 1.25, 0.88), HEALTH: (2.2, 3.4, 1.2, 0.76), FATIGUE: (2.2, 3.4, 1.2, 0.76)}      # units right, down and soft, and how dark, by art 22's wood beside the parts
FADE = 6                                                     # px: the shadow ends within so much of the canvas's edge
LUMA = np.array([0.299, 0.587, 0.114])


@dataclass(frozen=True)
class Ring:
    """A round band: middle, outer radius, how deep it goes."""
    x: float
    y: float
    radius: float
    deep: float

    def at(self, x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        """Depth below the outer edge and place along the band, units."""
        dx, dy = x - self.x, y - self.y
        return self.radius - np.hypot(dx, dy), np.arctan2(dy, dx) % (2 * np.pi) * self.radius

    @property
    def long(self) -> float:
        return 2 * np.pi * self.radius


@dataclass(frozen=True)
class Bow:
    """One bow of the oval's frame: the ellipse arch of half width `a` and height `b` about (x, y), up (-1) or down (1)."""
    x: float
    y: float
    a: float
    b: float
    side: int
    deep: float

    def at(self, x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        dx, dy = (x - self.x) / self.a, (y - self.y) / self.b
        far = np.hypot(dx, dy)
        slope = np.hypot(dx / self.a, dy / self.b) / np.maximum(far, 1e-6)
        depth = np.where(dy * self.side > 0, (1 - far) / np.maximum(slope, 1e-6), -9.0)
        return depth, np.clip(x - self.x + self.a, 0, 2 * self.a)

    @property
    def long(self) -> float:
        return 2 * self.a


@dataclass(frozen=True)
class Shape:
    """A part's bands, the front one first, and how deep each lies over what is behind; behind them all is the pit."""
    width: int
    height: int
    bands: tuple[Ring | Bow, ...]
    metal: int                                               # the bands before this one are sockets: their middle is the button's dome


# Units from the part's corner. The sockets are the places the plus and minus stand on; the frames are fitted to the pixels in which the copies of the part agree, and the lobes share the sockets' middles, their radius where the original's outermost light falls off.
OVAL_SHAPE = Shape(80, 45, (Ring(12.5, 21.5, 7.2, 7.2), Ring(67.5, 21.5, 7.2, 7.2), Bow(40.4, 21.5, 31.5, 17.8, -1, 5.6), Bow(40.4, 21.3, 31.8, 17.1, 1, 5.6), Ring(12.5, 21.5, EAR, EAR), Ring(67.5, 21.5, EAR, EAR)), 2)
DISC_SHAPE = Shape(87, 67, (Ring(14.5, 32.0, 7.2, 7.2), Ring(70.5, 32.0, 7.2, 7.2), Ring(43.2, 31.85, 27.3, 7.6), Ring(14.5, 32.0, DISC_EAR, DISC_EAR), Ring(70.5, 32.0, DISC_EAR, DISC_EAR)), 2)


def assigned(shape: Shape, x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Of points (units): the band seen there (-1 the pit, -2 outside), the depth and the place along it."""
    which, depth, along = np.full(x.shape, -2), np.zeros(x.shape), np.zeros(x.shape)
    for number, band in enumerate(shape.bands):
        d, s = band.at(x, y)
        here = (which == -2) & (d >= 0) & (d < band.deep)
        which[here], depth[here], along[here] = number, d[here], s[here]
        if number >= shape.metal and band.deep < getattr(band, "radius", 99):      # inside the frame and not on it: the pit
            which[(which == -2) & (d >= band.deep)] = -1 if isinstance(band, Ring) else -3
    if any(isinstance(band, Bow) for band in shape.bands):   # the oval's pit lies inside both bows
        up, down = (band for band in shape.bands if isinstance(band, Bow))
        inner = np.where(y < up.y, up.at(x, y)[0], down.at(x, y)[0]) > 0
        which[(which == -3) | ((which > 3) & inner)] = -1
    return which, depth, along


def layout(shape: Shape) -> list[tuple[int, int, int]]:
    """First unknown, rows by depth and columns along, of each band."""
    out, first = [], 0
    for band in shape.bands:
        rows, columns = int(np.ceil(band.deep / STEP)) + 1, int(round(band.long / TURN)) + 1
        out.append((first, rows, columns))
        first += rows * columns
    return out


def weights(shape: Shape, which: np.ndarray, depth: np.ndarray, along: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """For the points on a band: the point, the unknown and its share (bilinear)."""
    points, unknowns, shares = [], [], []
    for number, (band, (first, rows, columns)) in enumerate(zip(shape.bands, layout(shape))):
        at = np.flatnonzero(which.ravel() == number)
        r, t = depth.ravel()[at] / STEP, along.ravel()[at] / band.long * (columns if isinstance(band, Ring) else columns - 1)
        r0, t0 = np.clip(np.floor(r).astype(int), 0, rows - 2), np.floor(t).astype(int)
        fr, ft = r - r0, t - t0
        for a, b, share in ((0, 0, (1 - fr) * (1 - ft)), (1, 0, fr * (1 - ft)), (0, 1, (1 - fr) * ft), (1, 1, fr * ft)):
            column = (t0 + b) % columns if isinstance(band, Ring) else np.clip(t0 + b, 0, columns - 1)
            points.append(at)
            unknowns.append(first + (r0 + a) * columns + column)
            shares.append(share)
    return np.concatenate(points), np.concatenate(unknowns), np.concatenate(shares)


def evenness(shape: Shape) -> sparse.csr_matrix:
    """The rows that keep the light even along each band and, less, by depth."""
    entries, row = [], 0
    for number, (band, (first, rows, columns)) in enumerate(zip(shape.bands, layout(shape))):
        along, deep = EVEN["bow" if isinstance(band, Bow) or number < shape.metal else "ear" if band.radius < 15 else "disc"]
        index = first + np.arange(rows * columns).reshape(rows, columns)
        turned = isinstance(band, Ring)
        middle = index if turned else index[:, 1:-1]
        before, after = (np.roll(index, 1, 1), np.roll(index, -1, 1)) if turned else (index[:, :-2], index[:, 2:])
        for one, two, three, share in ((before, middle, after, along ** 0.5), (index[:-2], index[1:-1], index[2:], deep ** 0.5)):
            count = one.size
            at = row + np.arange(count)
            entries += [(at, one.ravel(), share), (at, two.ravel(), -2 * share), (at, three.ravel(), share)]
            row += count
    last = layout(shape)[-1]
    size = last[0] + last[1] * last[2]
    entries.append((row + np.arange(size), np.arange(size), 1e-3))
    rows_, columns_, values = (np.concatenate([np.broadcast_to(e[k], e[0].shape) for e in entries]) for k in range(3))
    return sparse.csr_matrix((values.astype(float), (rows_, columns_)), shape=(row + size, size))


def solved(shape: Shape, picture: np.ndarray, metal: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The light of every band (unknowns x RGB), and what it leaves over at the pixels used."""
    part = (np.arange(FINE) + 0.5) / FINE
    height, width = metal.shape
    y, x = np.meshgrid((np.arange(height)[:, None] + part).ravel(), (np.arange(width)[:, None] + part).ravel(), indexing="ij")
    which, depth, along = assigned(shape, x, y)
    pixel = (np.floor(y).astype(int) * width + np.floor(x).astype(int)).ravel()
    count = lambda mask: np.bincount(pixel, mask.ravel().astype(float), height * width) / FINE ** 2  # noqa: E731
    pit, outside = count(which == -1), count(which == -2)
    used = np.flatnonzero(metal.ravel() & (outside < 0.02) & (pit < 0.98))
    point, unknown, share = weights(shape, which, depth, along)
    first = layout(shape)[-1]
    lay = sparse.csr_matrix((share / FINE ** 2, (pixel[point], unknown)), shape=(height * width, first[0] + first[1] * first[2]))[used]
    want = picture.reshape(-1, 3)[used] - pit[used, None] * np.array(PIT)
    even = evenness(shape)
    solve = linalg.factorized((lay.T @ lay + even.T @ even).tocsc())
    light = np.column_stack([solve(lay.T @ want[:, c]) for c in range(3)])
    return light, lay @ light - want


def copies(sheet: np.ndarray, ident: str) -> tuple[np.ndarray, np.ndarray]:
    """The part as the original paints it (the middle value of its copies) and where the copies agree. The two discs differ by their sign, which is no metal either."""
    shape = OVAL_SHAPE if ident == OVAL else DISC_SHAPE
    corners = PLACES[OVAL] if ident == OVAL else PLACES[HEALTH] + PLACES[FATIGUE]
    pieces = np.stack([sheet[y:y + shape.height, x:x + shape.width] for x, y in corners])
    return np.median(pieces, axis=0), pieces.std(axis=0).max(axis=2) < SAME


def ease(share: np.ndarray) -> np.ndarray:
    share = np.clip(share, 0, 1)
    return share * share * (3 - 2 * share)


def lobe(shape: Shape, number: int, picture: np.ndarray, metal: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The colour of the lobe `number` at points (units): the original's own pixels by distance from the button's middle, evened along the circle. It is flat brass from the button's ring out to one thin light line on the rim (ARC-UI-7121);
    the light solved band by band made a round bead of it, with a black line beside the ring. Where the frame covers the lobe the nearest open places go on."""
    ear = shape.bands[number]
    steps, angles = np.arange(0, ear.radius + STEP, STEP), np.arange(360) * np.pi / 180
    r, t = np.meshgrid(steps, angles, indexing="ij")
    px, py = ear.x + r * np.cos(t), ear.y + r * np.sin(t)
    at = [py - 0.5, px - 0.5]
    seen = np.ones(r.shape)
    for band in shape.bands[shape.metal:len(shape.bands) - shape.metal]:
        seen *= np.clip(-band.at(px, py)[0] + 0.3, 0, 1)      # the frame's own light stays out
    open_ = seen.copy()
    seen = seen * (ndi.map_coordinates(metal.astype(float), at, order=1, mode="constant") > 0.6) + 1e-9
    even = lambda plane: sum(w * ndi.gaussian_filter1d(plane, sigma, axis=1, mode="wrap") for sigma, w in ((9, 1.0), (40, 1e-3)))  # noqa: E731
    light = np.dstack([ndi.map_coordinates(picture[..., c], at, order=1, mode="nearest") for c in range(3)])
    flat = (steps >= FLAT[0]) & (steps <= FLAT[1])
    plain = np.column_stack([even((light[flat, :, c] * seen[flat]).sum(0)[None])[0] for c in range(3)]) / even(seen[flat].sum(0)[None]).T
    line = np.flatnonzero((steps >= ear.radius - 1.2) & (steps <= ear.radius - 0.2))      # the steps of the pixels put the line nearer or farther: its brightest place in each direction is the line
    whole = picture[np.clip(np.floor(py[line]).astype(int), 0, shape.height - 1), np.clip(np.floor(px[line]).astype(int), 0, shape.width - 1)]
    luma = whole @ LUMA
    best = np.where(luma.max(0) > 1.2 * (plain @ LUMA), np.argmax(luma, axis=0), 0)      # on the shaded side there is none and the wood may be lighter: the brass farthest from it
    crest, open_ = whole[best, np.arange(360)], open_[line[best], np.arange(360)] + 1e-9
    crest = np.column_stack([even((crest[:, c] * open_)[None])[0] for c in range(3)]) / even(open_[None]).T
    share = np.exp(-((ear.radius - steps - RIM) / LINE) ** 2)[:, None, None]
    ring = plain[None] * (1 - share) + crest[None] * share
    spot = [np.hypot(x - ear.x, y - ear.y) / STEP, np.arctan2(y - ear.y, x - ear.x) % (2 * np.pi) * 180 / np.pi]
    return np.dstack([ndi.map_coordinates(np.concatenate([ring[..., c], ring[:, :1, c]], axis=1), spot, order=1, mode="nearest") for c in range(3)])


def tones(sheet: np.ndarray) -> np.ndarray:
    """The brass's colour by its luma, 0 to 255 in steps of one: the mean of the original's brass pixels about each luma. The original paints all this metal from one row of colours, dark green to near white."""
    pixels = []
    for ident in (OVAL, HEALTH):
        shape = OVAL_SHAPE if ident == OVAL else DISC_SHAPE
        picture, metal = copies(sheet, ident)
        y, x = np.mgrid[:shape.height, :shape.width] + 0.5
        which, depth, _ = assigned(shape, x, y)
        pixels.append(picture[metal & ((which >= shape.metal) | ((which >= 0) & (depth < 1.2)))])
    brass_pixels = np.concatenate([*pixels, np.repeat([PIT], 20, 0)])
    near = np.exp(-0.5 * ((np.arange(256)[:, None] - (brass_pixels @ LUMA)[None]) / 6.0) ** 2) + 1e-12
    row = near @ brass_pixels / near.sum(1)[:, None]
    return row * (np.arange(256) / np.maximum(row @ LUMA, 1e-6))[:, None]


def heart(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """How far inside the health disc's heart the points lie (units, below 0 outside): two circles and two gently bent sides to the tip, fitted to the original's red pixels, whose steps are no shape."""
    side, high, radius, tip, bend = HEART[1:]
    across = np.abs(x - HEART[0])
    lobe = radius - np.hypot(across - side, y - high)
    far = np.hypot(side, tip - high)                         # from the lobe's middle to the tip: the side touches the circle
    turn = np.arctan2(tip - high, side) + np.arccos(radius / far)
    normal = np.array([np.cos(np.pi - turn), np.sin(np.pi - turn)])
    start = np.array([side, high]) + radius * normal
    way, length = np.array([0.0, tip]) - start, np.hypot(start[0], tip - start[1])
    along = np.clip(((across - start[0]) * way[0] + (y - start[1]) * way[1]) / length ** 2, 0, 1)
    edge = radius - ((across - side) * normal[0] + (y - high) * normal[1]) + bend * 4 * along * (1 - along)
    wedge = np.minimum(edge, (across * 0 + y) - (high + (start[1] - high) * np.clip(across / start[0], 0, 1)))
    return np.maximum(lobe, wedge)


def cross(sheet: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """1 on the fatigue disc's cross, whose edges are the original's straight ones."""
    (left, top), = PLACES[FATIGUE]
    piece = sheet[top:top + 67, left:left + 87]
    blue = (piece[..., 2] > 100) & (piece[..., 0] < 8)
    rows, columns = np.flatnonzero(blue.any(1)), np.flatnonzero(blue.any(0))
    bar, post = np.flatnonzero(blue[:, columns[0]]), np.flatnonzero(blue[rows[0]])
    inside = lambda v, line: (v >= line[0]) & (v < line[-1] + 1)  # noqa: E731
    return ((inside(x, columns) & inside(y, bar)) | (inside(x, post) & inside(y, rows))).astype(float)


def made(sheet: np.ndarray, ident: str) -> np.ndarray:
    """The part's master, RGBA 0..255."""
    shape = OVAL_SHAPE if ident == OVAL else DISC_SHAPE
    place = sheet_parts.BY_ID[ident]
    picture, metal = copies(sheet, ident)
    light, _ = solved(shape, picture, metal)
    size = (fixtures.snap(place.height), fixtures.snap(place.width))
    y, x = np.meshgrid((np.arange(size[0] * OVER) + 0.5) / (size[0] * OVER) * place.height, (np.arange(size[1] * OVER) + 0.5) / (size[1] * OVER) * place.width, indexing="ij")
    which, depth, along = assigned(shape, x, y)
    deep = np.array([band.deep for band in shape.bands])[np.maximum(which, 0)]
    point, unknown, share = weights(shape, which, np.clip(depth, EDGE, deep - EDGE), along)      # the outermost light is a guess: no pixel of the original is all metal there
    colour = np.column_stack([np.bincount(point, share * light[unknown, c], x.size) for c in range(3)]).reshape(*x.shape, 3)
    frames = shape.bands[shape.metal:len(shape.bands) - shape.metal]
    edge = np.max([band.at(x, y)[0] for band in frames], axis=0)
    for number in range(len(shape.bands) - shape.metal, len(shape.bands)):
        (near, far), (top, foot) = JOINT
        over = ease((shape.bands[number].at(x, y)[0] - near) / (far - near)) * ease((foot - edge) / (foot - top))
        share = np.where(which == number, 1.0, np.where((which >= shape.metal) & (which < number), over, 0.0))[..., None]
        colour = colour * (1 - share) + lobe(shape, number, picture, metal, x, y) * share
    luma = np.clip(colour @ LUMA, 0, 255)
    luma = luma - GROOVE * np.clip(1 - np.abs(luma - 55) / 35, 0, 1)
    luma = np.clip(luma * (1 + GLOW * np.clip(luma / 60 - 1, 0, 1)), 0, 255)
    row = tones(sheet)
    metal_tone = np.dstack([np.interp(luma, np.arange(256), row[:, c]) for c in range(3)])
    free = np.minimum.accumulate(np.clip(colour, 0, 255), axis=2)
    lean = np.clip((free + 4) / (metal_tone + 4), *LEAN)     # the place's own colour, yellower or whiter, but near the row
    metal_tone = metal_tone * lean
    metal_tone = np.minimum.accumulate(metal_tone * (luma / np.maximum(metal_tone @ LUMA, 1e-6))[..., None], axis=2)
    own = np.zeros(x.shape)                                  # the dome keeps its own olive
    for number in range(shape.metal):
        own += (which == number) * np.clip((depth - 1.3) / 0.6, 0, 1)
    colour = np.clip(metal_tone * (1 - own[..., None]) + free * own[..., None], 0, 255)
    fade = np.where(which >= shape.metal, np.clip((depth - deep + 1.2) / 1.0, 0, 1), 0.0)[..., None]      # the frame's shade runs out into the pit
    colour = colour * (1 - fade) + np.array(PIT) * fade
    colour[which == -1] = PIT
    dome = np.zeros(x.shape, bool)
    for number in range(shape.metal):
        dome |= (which == number) & (depth > shape.bands[number].radius - DOME)
    if ident != OVAL:
        tone = SIGNS[ident]
        cover = (heart(x, y) > 0).astype(float) if ident == HEALTH else cross(sheet, x, y)
        cover = cover * (which == -1)
        colour = colour * (1 - cover[..., None]) + np.array(tone) * cover[..., None]
    small = lambda plane: plane.reshape(size[0], OVER, size[1], OVER, *plane.shape[2:]).mean((1, 3))  # noqa: E731
    solid = small((which != -2).astype(float))
    colour = small(colour * (which != -2)[..., None]) / np.maximum(solid, 1e-6)[..., None]
    colour = brass.worn(colour, small(((which >= 0) & ~dome).astype(float)), at=(int(place.x * brass_scale(place)), int(place.y * brass_scale(place))), strength=WEAR, edge=LIT)
    right, down, soft, dark = SHADOWS[ident]
    unit = size[1] / place.width
    shadow = dark * ndi.gaussian_filter(ndi.shift(solid, (down * unit, right * unit), order=1), soft * unit)
    row, column = np.arange(size[0])[:, None], np.arange(size[1])[None]
    shadow = shadow * np.clip(np.minimum(np.minimum(row, size[0] - 1 - row), np.minimum(column, size[1] - 1 - column)) / FADE, 0, 1)
    alpha = solid + (1 - solid) * shadow
    return np.dstack([colour * (solid / np.maximum(alpha, 1e-6))[..., None], alpha * 255])


def brass_scale(place: sheet_parts.SolidPart) -> float:
    return fixtures.snap(place.width) / place.width


def sheet_of(root: Path) -> np.ndarray:
    return np.asarray(Image.open(root / "census" / "frames" / SHEET / "f0.png").convert("RGB"), float)


def build(root: Path, out: Path, only: tuple[str, ...] = tuple(PLACES)) -> list[Path]:
    sheet, paths = sheet_of(root), []
    out.mkdir(parents=True, exist_ok=True)
    for ident in only:
        paths.append(out / f"{ident}.png")
        Image.fromarray(np.clip(np.rint(made(sheet, ident)), 0, 255).astype(np.uint8), "RGBA").save(paths[-1])
    return paths


def halves(sheet: np.ndarray, ident: str, view: np.ndarray, scale: float) -> list[tuple[str, np.ndarray, np.ndarray]]:
    """The mean colour of the light brass, the dark brass and the pit: the original's and that of `view`, a picture (RGB) whose corner is the part's first copy, `scale` px a unit."""
    shape = OVAL_SHAPE if ident == OVAL else DISC_SHAPE
    picture, metal = copies(sheet, ident)
    y, x = np.mgrid[:shape.height, :shape.width] + 0.5
    which = assigned(shape, x, y)[0]
    free = np.min([np.hypot(x - ring.x, y - ring.y) for ring in shape.bands[:shape.metal]], axis=0) > 8.3      # clear of the buttons
    luma, frame = picture @ LUMA, metal & (which >= shape.metal) & free
    middle = np.median(luma[frame])
    pit = ndi.binary_erosion((which == -1) & metal, iterations=2) & (np.abs(x - shape.width / 2) > 13 if ident == OVAL else True)      # beside the number
    part = (np.arange(4) + 0.5) / 4
    grid = np.meshgrid((np.arange(shape.height)[:, None] + part).ravel() * scale - 0.5, (np.arange(shape.width)[:, None] + part).ravel() * scale - 0.5, indexing="ij")
    seen = np.dstack([ndi.map_coordinates(view[..., c].astype(float), grid, order=1, mode="nearest").reshape(shape.height, 4, shape.width, 4).mean((1, 3)) for c in range(3)])
    return [(name, picture[mask].mean(0), seen[mask].mean(0)) for name, mask in (("light", frame & (luma >= middle)), ("dark", frame & (luma < middle)), ("inside", pit))]


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make = sub.add_parser("build")
    make.add_argument("--out", type=Path, required=True)
    make.add_argument("--only", default=",".join(PLACES))
    make.add_argument("--local-root", type=Path)
    check = sub.add_parser("compare")
    check.add_argument("picture", type=Path)
    for name in ("x", "y", "scale"):
        check.add_argument(name, type=float)
    check.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        import unittest
        from tools.steamwoven_ui.sheet import test_sheet_sockets
        return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_sheet_sockets)).wasSuccessful() else 1
    root = args.local_root or prompt_library.default_local_root()
    if args.command == "compare":
        sheet, view = sheet_of(root), np.asarray(Image.open(args.picture).convert("RGB"))
        for ident, ((x, y), *_) in PLACES.items():
            shift = (args.x + x * args.scale, args.y + y * args.scale)
            corner = (int(shift[0]), int(shift[1]))
            for name, before, after in halves(sheet, ident, view[corner[1]:, corner[0]:], args.scale):
                print(f"{ident:22} {name:6} original {np.rint(before).astype(int)}  picture {np.rint(after).astype(int)}  largest difference {np.abs(after - before).max():.1f}")
        return 0
    if root.resolve() not in args.out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    print(*build(root, args.out, tuple(args.only.split(","))), sep="\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
