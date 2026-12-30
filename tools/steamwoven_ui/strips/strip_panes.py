"""ARC-UI-5803: five panes of the bottom strip's message window rebuilt from the original's own pictures, by rule, nothing generated.

    PY -B tools/steamwoven_ui/strips/strip_panes.py --out DIR [--local-root DIR]          # PY: the private venv of schematic.py (numpy, scipy, Pillow)

Writes the round buttons' ring `hardware.pane_ring` (192 x 192 px) and `hardware.mpwt_rot` (art 200, the map note), `hardware.skill_rot` (274, the skills), `plate.spell_ro` (art 8, the spells, ARC-UI-6386), `hardware.broadcast_rot` (291, the order line) and `hardware.magickweapon_rot` (564, the magick weapon), 1476 x 384 px each. The measure is
the original:

- iron: the forged iron of the quantity pane (`iron_panes.forged`), so all the panes and the message window are one metal; the lit upper and left edge are the message window's (`message_frame_build.lips`);
- brass: a frame or a bar is a shape with even curves; its light is read from the original's pixels at the same depth from the edge, on a side that looks the same way, near the same place (`light`), so the moulding, its glints and
  its slow stains stay and the pixel steps go; over it lies the kit's common wear (`brass.py`);
- the studs and the two screws are read about their middle (`iron_panes.samples`), so they are round;
- the wells of the skills, of the spells and of the weapon's spells are the original's iron with its dark upper and left edge and its lit lower and right one, at the original's places, where the game lays the buttons;
- Done, Clear and Cancel of the map note are black wells: the game lays their ring (`hardware.pane_ring`, read here from the original's Done) and their face (ARC-UI-5939); the ring's soft shadow is the pane's. The three note markers keep their small rings in the brass, the game lays their domes;
- the sixteen empty sockets of the colleges are the original's rings with their dark domes, each about its own middle: the game lays the buttons of the colleges the hero knows over them;
- the sign in the weapon's picture field is the HD pack's drawing, from the archived master of before;
- light from the upper left (SWI-KIT-8); the original's dark pixels under and right of the brass are a short soft shadow, no outline (L3).

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.strips import iron_panes as ip, message_frame_build as mf, top_strip_build as ts  # noqa: E402

UNITS, SIZE = (410, 107), (1476, 384)
K = SIZE[0] / UNITS[0]
NOTE, SKILL, ORDER, WEAPON, SPELL = "hardware.mpwt_rot", "hardware.skill_rot", "hardware.broadcast_rot", "hardware.magickweapon_rot", "plate.spell_ro"
SIGN = "archive/ARC-UI-5803/reference/hardware.magickweapon_rot.png"          # the master of before: the sign in the picture field is taken from it
SIGN_SHA = "e65ad33290e7fc662905a52987affd3280e0d5100a84fe9a308d14a57d538f07"
SIGN_BOX = (33, 69, 70, 94)                          # units


class Pane:
    """One pane, units. `shapes`: rounded boxes (x0, y0, x1, y1, radius) whose union is one piece of brass; `fields`: the black openings in it; `studs`: middle and radius; `rings`: small rings that stay in the brass; `domes`: small rings with their dome, on the iron; `wells`: sunk iron
    squares; `sockets`: black wells of buttons with a ring part of their own; `cast`: how far right and down the brass's shadow hides the original's iron."""
    def __init__(self, art: str, brasses=(), fields=(), studs=(), screws=(), rings=(), wells=(), sockets=(), domes=(), cast=((1.5, 1.7), (3.0, 3.4))):
        self.art, self.brasses, self.fields, self.studs, self.screws, self.rings, self.wells, self.sockets, self.domes, self.cast = art, brasses, fields, studs, screws, rings, wells, sockets, domes, cast


# The rings of art 200 are those of art 298 pixel for pixel, so their middles are `iron_panes.ROUNDS` moved by whole units.
PANES = {
    NOTE: Pane("200-*/f0.png", (((12, 12, 393, 43.6, 15.8), (12, 12, 45, 98.7, 16.4)),), ((66, 16, 370, 41),), screws=((55.0, 29.0, 4.1), (380.1, 29.0, 4.1)),
               rings=tuple(ip.Round(28.55, y, 10.9, 12.9) for y in (28.4, 55.4, 82.4)), sockets=tuple(ip.Round(x, y, 18.1, 20.4) for x, y in ((101.65, 74.2), (216.65, 75.2), (331.65, 75.2))),
               cast=((1.5, 1.7), (3.0, 3.4), (4.5, 5.1), (6.0, 6.8))),       # the thick bar throws a long one
    SKILL: Pane("274-*/f0.png", (((9, 71, 403, 96, 1.6),),), ((13, 75, 399, 93),), studs=((9.6, 82.6, 3.3), (403.0, 83.3, 2.9)), wells=tuple((x, 16, x + 44, 60) for x in (85, 148, 211, 274))),
    ORDER: Pane("291-*/f0.png", (((14, 6, 395, 99, 2.2), (7, 21, 402, 83, 6.5)),), ((22, 11, 387, 94),), studs=tuple((x, y, 3.3) for x in (13.6, 396.0) for y in (28.6, 54.7, 78.2))),
    WEAPON: Pane("564-*/f0.png", (((153, 11, 388, 34, 1.6),), ((30, 13, 130, 97, 0.3),)), ((157, 14, 385, 32), (32, 15, 128, 95)), studs=((153.6, 21.5, 3.1), (389.2, 22.5, 2.7)),
                 wells=tuple((x, 48, x + 36, 84) for x in (155, 204, 253, 303, 352))),
    SPELL: Pane("8-*/f0.png", (((9, 78, 403, 102, 1.6),),), ((13, 82, 399, 100),), studs=((9.6, 89.6, 3.3), (403.0, 90.3, 2.9)), wells=tuple((x, 34, x + 36, 70) for x in (86, 136, 186, 237, 287)),
                domes=tuple(ip.Round(17.6 + 24.87 * n, 17.9, 9.9, 12.0) for n in range(16)),
                 cast=((0.3, 0.5),)),                 # one row in the original, and only three rows of iron under the bar
}
DEEP = 4.0                                           # units: how far in from an edge the moulding's lines are read
ACROSS, ALONG, FACE, TURN = 0.27, 3.0, 1.3, 0.35     # units, units, units, share: how near a pixel of the original must be to give its light: across an edge, along it, on the flat face, and in the way the edge looks
SHADE_AT, SHADE_SOFT, SHADE_DEEP = (1.0, 1.3), 0.7, 0.62       # units, share: the brass's shadow on the iron; the thick bar of the map note stands higher (`HIGH`)
HIGH = {"hardware.mpwt_rot": (2.0, 2.5)}
WEAR = {"hardware.mpwt_rot": 1.3, "hardware.skill_rot": 1.9, "hardware.broadcast_rot": 0.75, "hardware.magickweapon_rot": 1.9, "plate.spell_ro": 1.9}      # of the common wear, which is weaker on a narrow bar (`brass.WIDTH`): the thin ones would read as smooth
CRISP, CRISP_SOFT = 0.9, 0.35                         # the share and the width (units) of the edge given back to the bevels, which the reading across the pixels softens
RING, RING_SIZE = "hardware.pane_ring", 192           # the ring of the panes' round buttons, its middle the canvas's
RING_IN, RING_FULL = 17.35, 17.75                     # units: where the ring's dim inner bevel begins under the dome and where it is whole
STAIN_SPECK, STAIN_EDGE, STAIN_FLOW, STAIN_CLEAR = (2.0, 6.0), 0.26, ((9.0, 0.35), (3.2, 0.3), (1.4, 0.22)), 0.6      # of the spell pane's iron: its stains have hard, broken edges, as the original's and no softer than the old pack's
STAIN_CRISP, STAIN_CALM, STAIN_STEEP = 1.5, 0.3, (0.8, 2.2)      # of `iron_panes.drawn_crisp` on the edges of the stains; how much of the grain of calm iron goes; levels a px: from where the light's change is a stain's edge
DOME_RING = 3.2, 0.65, 0.55, 0.9                      # the wear, the dark edges and the bright line of a college's ring, 2 units wide
DOME_SHADE = 0.55, 0.9, 0.6                          # units, units, share: the shadow of a college's ring
SUNK = 2                                             # units: the edge of a well
SLOT = (0.5, 2.7)                                   # units: half the width and half the length of a screw's cross


class PaneError(RuntimeError):
    pass


def original(local_root: Path, pane: Pane) -> np.ndarray:
    found = sorted((local_root / "census" / "frames").glob(pane.art))
    if not found:
        raise PaneError(f"no frame {pane.art} in {local_root / 'census' / 'frames'}")
    image = Image.open(found[0]).convert("RGBA")
    if image.size != UNITS:
        raise PaneError(f"{found[0].parent.name} is {image.size}, not {UNITS}")
    return np.asarray(image).astype(float)


def depth_of(shapes: tuple, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """How far inside the brass a point lies, units (negative outside); the boxes of one piece run into each other."""
    return np.maximum.reduce([mf.rounded(x, y, shape[:4], shape[4]) for shape in shapes])


def rim_of(field: tuple, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """How far outside an opening a point lies, units (negative in it)."""
    return -mf.rounded(x, y, field, 0.0)


def light(art: np.ndarray, usable: np.ndarray, shapes: tuple, field: tuple, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The colour of the brass at the points (x, y): the mean of the original's usable pixels at the same depth from the outer edge and from the opening, on an edge that looks the same way, near the same place."""
    gy, gx = np.mgrid[:UNITS[1], :UNITS[0]] + 0.5

    def traits(px: np.ndarray, py: np.ndarray) -> tuple:
        depth, rim, step = depth_of(shapes, px, py), rim_of(field, px, py), 0.05
        nx = (depth_of(shapes, px + step, py) - depth_of(shapes, px - step, py)) / (2 * step)
        ny = (depth_of(shapes, px, py + step) - depth_of(shapes, px, py - step)) / (2 * step)
        near = np.clip(DEEP - depth, 0, 1)
        return np.minimum(depth, DEEP), np.minimum(rim, 1.5), nx * near, ny * near, near

    have = [t[usable] for t in (*traits(gx, gy), gx, gy)]
    colour = art[usable][:, :3]
    out = np.empty((x.size, 3))
    want = [t.ravel() for t in (*traits(x, y), x, y)]
    for start in range(0, x.size, 4000):
        cut = slice(start, start + 4000)
        d, r, nx, ny, near, px, py = (w[cut][:, None] for w in want)
        soft = FACE + (ALONG - FACE) * near
        far = ((d - have[0]) / (ACROSS + (0.6 - ACROSS) * (1 - near))) ** 2 + ((r - have[1]) / ACROSS) ** 2 + ((nx - have[2]) / TURN) ** 2 + ((ny - have[3]) / TURN) ** 2 + ((px - have[5]) / soft) ** 2 + ((py - have[6]) / soft) ** 2
        weight = np.exp(-(far - far.min(1, keepdims=True)) / 2)
        out[cut] = weight @ colour / weight.sum(1, keepdims=True)
    return out.reshape(*x.shape, 3)


def hidden_by(pane: Pane) -> tuple[np.ndarray, np.ndarray]:
    """Of the original's pixels: those of brass and fields, and those the shadows lie on."""
    gy, gx = np.mgrid[:UNITS[1], :UNITS[0]] + 0.5
    parts, shades = np.zeros(gx.shape, bool), np.zeros(gx.shape, bool)
    for shapes in pane.brasses:
        parts |= depth_of(shapes, gx, gy) > -0.6
        for right, down in pane.cast:
            shades |= depth_of(shapes, gx - right, gy - down) > -0.8
    for x, y, r in pane.studs:
        parts |= np.hypot(gx - x, gy - y) < r + 0.5
        shades |= np.hypot(gx - x - 1, gy - y - 1) < r + 0.7
    for at in pane.sockets + pane.domes:
        parts |= np.hypot(gx - at.x, gy - at.y) < at.outer + 0.4
    for at in pane.sockets:
        shades |= np.hypot(gx - at.x - ip.SHADOW_AT[0], gy - at.y - ip.SHADOW_AT[1]) < at.outer + 3
    for a, b, c, d in pane.wells:
        edge = (gx > a) & (gx < c) & (gy > b) & (gy < d) & ~((gx > a + SUNK) & (gx < c - SUNK) & (gy > b + SUNK) & (gy < d - SUNK))
        parts |= edge
    return parts, shades & ~parts


def well(iron: np.ndarray, art: np.ndarray, at: tuple, x: np.ndarray, y: np.ndarray, rough: np.ndarray) -> np.ndarray:
    """The dark upper and left edge and the lit lower and right one of a sunk square, each its original's lines."""
    a, b, c, d = at
    rgb = art[..., :3]
    ways = ((rgb[b:b + SUNK], y - b, x), (rgb[:, a:a + SUNK].transpose(1, 0, 2), x - a, y), (rgb[d - SUNK:d][::-1], d - y, x), (rgb[:, c - SUNK:c][:, ::-1].transpose(1, 0, 2), c - x, y))
    least = np.minimum.reduce([w[1] for w in ways])
    rim, total = np.zeros_like(iron), np.zeros(x.shape)
    for strip, across, along in ways:
        share = np.clip(0.5 - (across - least) / 0.4, 0, 1) + 1e-9
        low, high = (a + 3, c - 3) if along is x else (b + 3, d - 3)
        rim += ip.line(strip, across, np.clip(along, low, high), 0.8) * share[..., None]
        total += share
    cover = ip.box(x, y, at, K) * np.clip((SUNK - least) / 0.5 + 0.5, 0, 1)
    return ip.over(iron, rim / total[..., None] * rough, cover)


def stud(picture: np.ndarray, art: np.ndarray, at: tuple, x: np.ndarray, y: np.ndarray, slotted: bool) -> np.ndarray:
    """A round stud, or a screw with its cross, about its middle."""
    cx, cy, r = at
    radius, angle = np.hypot(x - cx, y - cy), np.arctan2(y - cy, x - cx)
    gy, gx = np.mgrid[:UNITS[1], :UNITS[0]] + 0.5
    cross = (np.minimum(np.abs(gx - cx), np.abs(gy - cy)) < 0.6) if slotted else np.zeros(gx.shape, bool)
    face = ip.samples(art, ip.Round(cx, cy, r, r), 0.0, r + 0.3, ~cross, 0.42, 0.75, radius, angle)
    tone = face @ ts.LUMA
    face = np.clip(face * (1 + 0.35 * np.clip((tone / max(tone[radius < r].max(), 1) - 0.6) / 0.4, 0, 1))[..., None], 0, 255)
    if slotted:
        arm = np.minimum(np.where(np.abs(y - cy) < SLOT[1], np.abs(x - cx), 9), np.where(np.abs(x - cx) < SLOT[1], np.abs(y - cy), 9))
        lit = np.minimum(np.where(np.abs(y - cy) < SLOT[1], np.abs(x - cx - 0.75), 9), np.where(np.abs(x - cx) < SLOT[1], np.abs(y - cy - 0.75), 9))
        face = face * (1 + 0.35 * np.clip((0.35 - lit) * K + 0.5, 0, 1))[..., None]
        face = ip.over(face, np.array([14.0, 10.0, 6.0])[None, None], 0.92 * np.clip((SLOT[0] - arm) * K + 0.5, 0, 1))
    shade = 0.5 * np.clip((r + 0.2 - np.hypot(x - cx - 0.6, y - cy - 0.7)) / 1.0 + 0.5, 0, 1)
    picture = ip.over(picture, ip.BLACK[None, None], shade)
    return ip.over(picture, face, np.clip((r - radius) * K + 0.5, 0, 1))


def sign(picture: np.ndarray, local_root: Path) -> np.ndarray:
    """The weapon's sign in the picture field, as the HD pack draws it."""
    source = local_root / SIGN
    if not source.is_file() or ts.sha256(source) != SIGN_SHA:
        raise PaneError(f"{source} is not the master the sign is taken from")
    before = np.asarray(Image.open(source).convert("RGB")).astype(float)
    a, b, c, d = SIGN_BOX
    cut = np.s_[round(b * SIZE[1] / UNITS[1]):round(d * SIZE[1] / UNITS[1]), round(a * K):round(c * K)]
    picture[cut] = np.maximum(picture[cut], before[cut])
    return picture


def stain_edges(iron: np.ndarray) -> np.ndarray:
    """0..1 on the edges of the iron's stains, 0 on the calm iron between them, whose grain is no edge."""
    light = ndi.gaussian_filter(iron @ ts.LUMA, 2.0)
    steep = np.hypot(ndi.sobel(light, 0), ndi.sobel(light, 1)) / 8
    return ndi.gaussian_filter(np.clip((steep - STAIN_STEEP[0]) / (STAIN_STEEP[1] - STAIN_STEEP[0]), 0, 1), 1.0)


def pane_picture(name: str, art: np.ndarray, forge: np.ndarray, fine: np.ndarray, local_root: Path) -> np.ndarray:
    pane, rgb = PANES[name], art[..., :3]
    x, y = ip.grid(SIZE, UNITS)
    grain = np.clip(fine[:SIZE[1], :SIZE[0]] / fine.std(), -2.5, 2.5)
    rough = (1 + 0.066 * grain)[..., None]
    gy, gx = np.mgrid[:UNITS[1], :UNITS[0]]
    parts, shades = hidden_by(pane)
    solid = (gx < 408) & (gy < 105) & (gy >= mf.LIP["top"]) & (gx >= mf.LIP["left"])
    known = solid & ~parts & ~shades
    # What the brass and the buttons cover is carried on from the iron beside them; only the button wells' surroundings are ever seen.
    left = gx < 60                                        # there the iron comes from the right, or it would come round the picture's edge
    bare = ip.carried(ip.carried(art, known, ~known & ~left, -48, 0), known, ~known & left, 140, 0)
    crisp = {"speck": STAIN_SPECK}, {"soft_edge": STAIN_EDGE, "flow": STAIN_FLOW, "clear": STAIN_CLEAR}
    bare = ip.calm(bare, np.ones_like(known), **(crisp[0] if name == SPELL else {}))
    iron = ip.forged(bare[..., :3], np.ones_like(known), forge, SIZE, ip.FORGE_AT, **(crisp[1] if name == SPELL else {}))
    if name == SPELL:
        iron = ip.drawn_crisp(iron, np.ones(x.shape), stain_edges(iron) * STAIN_CRISP - STAIN_CALM)
    iron = mf.lips(iron, art, x, y, fine[:SIZE[1], :SIZE[0]] / fine.std())
    for at in pane.wells:
        iron = well(iron, art, at, x, y, rough)

    shade, (right, down) = np.zeros(x.shape), HIGH.get(name, SHADE_AT)
    for shapes in pane.brasses:
        shade = np.maximum(shade, np.clip(depth_of(shapes, x - right, y - down) / (2 * SHADE_SOFT) + 0.5, 0, 1))
    iron = ip.over(iron, ip.BLACK[None, None], SHADE_DEEP * ndi.gaussian_filter(shade, 0.3 * K))
    iron = ip.shadow(iron, pane.sockets, x, y, K)
    for at in pane.domes:                                 # in the original a thin dark line at the lower right, no more
        far = np.hypot(x - at.x - DOME_SHADE[0], y - at.y - DOME_SHADE[0])
        iron = ip.over(iron, ip.BLACK[None, None], DOME_SHADE[2] * np.clip((at.outer - far) / DOME_SHADE[1] + 0.5, 0, 1))

    picture = iron
    for shapes, field in zip(pane.brasses, pane.fields):
        depth, rim = depth_of(shapes, x, y), rim_of(field, x, y)
        near = (depth > -0.6) & (rim > -0.6)
        pixel = depth_of(shapes, gx + 0.5, gy + 0.5), rim_of(field, gx + 0.5, gy + 0.5)
        usable = (pixel[0] > 0.3) & (pixel[1] > 0.3) & (rgb[..., 0] - rgb[..., 2] > 3)
        for cx, cy, r in (*pane.studs, *pane.screws, *((at.x, at.y, at.outer) for at in pane.rings)):
            usable &= np.hypot(gx + 0.5 - cx, gy + 0.5 - cy) > r + 0.6
        metal = np.zeros((*x.shape, 3))
        metal[near] = light(art, usable, shapes, field, x[near], y[near])
        weight = ndi.gaussian_filter(near.astype(float), CRISP_SOFT * K) + 1e-6
        soft = np.dstack([ndi.gaussian_filter(metal[..., c], CRISP_SOFT * K) / weight for c in range(3)])
        metal = np.clip(metal + CRISP * (metal - soft) * near[..., None], 0, 255)
        cover = np.clip(depth * K + 0.5, 0, 1) * np.clip(rim * K + 0.5, 0, 1)
        laid = brass.worn(metal, cover, strength=WEAR[name], edge=0.0)
        down = np.dstack([np.asarray(Image.fromarray((laid[..., c]).astype(np.float32)).resize(UNITS, Image.BOX)) for c in range(3)])
        laid = np.clip(laid * (rgb[usable].mean(0) / down[usable].mean(0)), 0, 255)        # the brass keeps the original's mean colour
        picture = ip.over(picture, laid, cover)
        inside = rim_of(field, gx + 0.5, gy + 0.5) < -2       # the original's own black: the game draws its text on the same one
        picture = ip.over(picture, np.median(rgb[inside], 0)[None, None], ip.box(x, y, field, K))
    if name == WEAPON:
        picture = sign(picture, local_root)
    for at in pane.studs:
        picture = stud(picture, art, at, x, y, False)
    for at in pane.screws:
        picture = stud(picture, art, at, x, y, True)
    for at in pane.rings:
        picture = ip.button(picture, art, at, x, y, SIZE, grain)
        picture = ip.over(picture, ip.BLACK[None, None], np.clip((at.dome - np.hypot(x - at.x, y - at.y)) * K + 0.5, 0, 1))      # the game lays the marker's dome
    for at in pane.domes:
        picture = ip.button(picture, art, at, x, y, SIZE, grain, worked=DOME_RING)
    picture = ip.sockets(picture, pane.sockets, x, y, K)
    ends = np.clip((x - mf.END) / 0.9 + 0.5, 0, 1) + np.clip((y - 105.9) / 0.9 + 0.5, 0, 1)
    picture = ip.over(picture, ip.BLACK[None, None], 0.95 * np.clip(ends, 0, 1))
    return np.dstack((picture, np.full(x.shape, 255.0)))


def ring_part(art: np.ndarray, fine: np.ndarray) -> np.ndarray:
    """The brass ring of Done, Clear, Cancel and OK as a part of its own (RGBA), read along its circles from the map note's Done (art 298 has the same rings): with the dim inner bevel, over which the dome lies. Its shadow is the panel's."""
    at = PANES[NOTE].sockets[0]
    y, x = (np.mgrid[:RING_SIZE, :RING_SIZE] + 0.5 - RING_SIZE / 2) / 3.6
    radius, angle = np.hypot(x, y), np.arctan2(y, x)
    ring = ip.samples(art, at, RING_IN - 0.3, at.outer - 0.35, np.ones(art.shape[:2], bool), 0.26, 0.9, radius, angle)
    tone = ring.max(2, keepdims=True)
    ring = np.minimum(ring * (1 + ip.RING_PEAK[False] * np.clip((tone / tone.max() - 0.55) / 0.45, 0, 1)), 255)
    cover = np.clip((at.outer - radius) * 3.6 + 0.5, 0, 1) * np.clip((radius - RING_IN) / (RING_FULL - RING_IN), 0, 1)
    grain = np.clip(fine[:RING_SIZE, :RING_SIZE] / fine.std(), -2.5, 2.5)
    ring = brass.worn(ring * (1 + ip.RING_GRAIN * grain)[..., None], cover, strength=ip.RING_WEAR, edge=0.0)
    return np.dstack((ring, cover * 255))


def build(local_root: Path, out: Path) -> dict:
    source = local_root / ts.IRON
    if not source.is_file() or ts.sha256(source) != ts.IRON_SHA:
        raise PaneError(f"{source} is not the iron this rule was measured on")
    fine = ts.fine_iron(ts.rgba(source, (ts.PLATE_W, ts.SIZE[1])))
    fine = ts.even_grain(fine, SIZE[::-1])
    forge = ip.pack_relief(local_root)
    arts = {name: original(local_root, pane) for name, pane in PANES.items()}
    pictures = {name: pane_picture(name, art, forge, fine, local_root) for name, art in arts.items()}
    pictures[RING] = ring_part(arts[NOTE], fine)
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    for name, picture in pictures.items():
        picture = np.rint(picture).clip(0, 255).astype(np.uint8)
        path = out / f"{name}.png"
        Image.fromarray(picture, "RGBA").save(path)
        files[name] = hashlib.sha256(path.read_bytes()).hexdigest()
    return {"tool": "strip_panes.py", "files": files}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    record = build(args.local_root, args.out)
    (args.out / "strip_panes.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    print(f"STRIP PANES in {args.out}: {', '.join(record['files'])}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
