"""ARC-UI-5835: the small parts of the play screen's top strip after the original's own picture: the five window buttons with their frames, the counter with the infinity sign, the
hourglass, the rivet, the day window's frame.

    python3 -B tools/steamwoven_ui/top_strip_parts.py --out DIR [--local-root DIR] [--masters DIR] [--only NAME,...]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). The measure is the original (owner 2026-12-25), light from the upper left:

- symbols of the window buttons: in the original they are PRESSED INTO the plate and painted: a dark edge at the upper left, a light one at the lower right, flat paint between them. The paint's
  outline is read from the frame's own mixed pixels (the share of paint in each), drawn as a smooth curve; the two edges are the same outline moved up left and down right, so they always fit it.
  The colours of every state (idle, hover, pressed, lit) are read from that state's own frame, region by region; the plate's grain goes on through the paint;
- plate: the original's flat olive and its light and dark lines (light at the top and the left, dark at the bottom and the right), with the corner steps drawn as cut corners;
- frames of the four window buttons: lines one unit wide with the original's colours along each side, each frame its own. They are the edge of the iron plate's openings, so they are drawn into
  `hardware.hud_plate_left` at their exact places; the shared layer `hardware.hud_top_slot` is empty and no longer laid by the viewer (ARC-UI-5885);
- counter and day window: the same lines; the infinity sign is a light wire with its shadow; the stud at the day window's corner is in its frame's part;
- rivets: four domes lit from the upper left, each as light as the original's at its place;
- hourglass: the round glass and the sand of the old HD pack's drawing (owner 2026-12-25) at the original's place and tones, brass caps and a short shadow by rule;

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
from scipy.interpolate import PchipInterpolator

sys.path.insert(0, str(Path(__file__).resolve().parent))

K = 3.6                                               # master px of a unit in a hardware layer
SS = 4                                                # the drawing is made this much larger and brought down
LUMA = np.array([0.299, 0.587, 0.114])
CELLS, FACE = 34, 120                                 # a window button: units, master px
BUTTONS = {"char_but": (169, 561), "log_but": (187, 560), "tmap_but": (193, 558), "invn_but": (186, 559), "wmap_but": (194, 195)}
HOLES = {"log_but": ((18, 22, 20, 24), (22.6, 22, 25, 24))}   # units: the two square holes in the book's cover, two pixels each way (ARC-UI-3138)
GRAIN = 0.035                                         # the plate's grain, share of its light
SLOTS = ((3, 1), (40, 1), (77, 1), (114, 1))          # units: the outer corner of each window button's frame
SLOT_SIZE = (36, 36)
BED = (4, 3, 3)                                       # the black between the frames (top_strip_build.BUTTONS_DARK)
COUNTER = (189, 16, 26, 15)                           # units: the outer box of the counter's frame
DAY = (646, 3, 132, 33)                               # units: the outer box of the day window's frame, two units thick
INFINITY = (202.0, 8.3, 13.6, 2.85)                  # units: middle, half width, half height of the wire's middle line
AT = {"hud_top_infinity": (672, 12, 108, 108), "hud_top_clock": (2322, 6, 486, 132), "hud_top_hourglass": (2076, 0, 78, 132)}   # master px: SteamwovenKitTable.Strips
RIVET = 30
HOURGLASS = "archive/ARC-UI-5835/master/hourglass-pack-source.png"       # the old HD pack's art 185, units 574 to 602 by 0 to 38, 4 px a unit: kept, the rule never reads the pack itself
GLASS_SHA = "040563f28fd99de89cf4f03355deff164f4b180c026a256e18c7309bd537fd76"
GLASS_FROM = 574.0                                       # units: the left edge of that cut
GLASS_BOX = (579.0, 3.0, 597.0, 35.0)                   # units: the original's hourglass from the edges of its caps, without the shadow round it
CAPS = ((3.0, 6.0), (32.0, 35.0))                        # units: the rows of its two caps
GLASS_MIDDLE = 588.55
GLASS_HALF = ((5.5, 6.45), (7.5, 6.9), (9.5, 7.1), (11.5, 6.95), (13.2, 6.35), (14.8, 5.2), (16.4, 3.5), (17.8, 2.35), (19.0, 2.0), (20.2, 2.4), (21.6, 3.75), (23.2, 5.4), (24.9, 6.5), (26.8, 7.05), (28.8, 7.1), (30.6, 6.85), (32.5, 6.45))     # row, half width of the round glass
OCHRE = ((142, 92, 33), (118, 84, 47))                   # the original's sand: running, lying


class PartError(Exception):
    pass


def frame(frames: Path, art: int, number: int = 0) -> np.ndarray:
    found = sorted(frames.glob(f"{art}-*/f{number}.png"))
    if not found:
        raise PartError(f"no frame {number} of art {art} in {frames}")
    return np.asarray(Image.open(found[0]).convert("RGBA")).astype(float)


def sized(plane: np.ndarray, size: tuple[int, int], how=Image.BICUBIC) -> np.ndarray:
    planes = plane[..., None] if plane.ndim == 2 else plane
    out = np.dstack([np.asarray(Image.fromarray(planes[..., c].astype(np.float32), "F").resize(size, how), float) for c in range(planes.shape[2])])
    return out[..., 0] if plane.ndim == 2 else out


def boxed(plane: np.ndarray, step: int = SS) -> np.ndarray:
    h, w = plane.shape[0] // step, plane.shape[1] // step
    return plane.reshape(h, step, w, step, *plane.shape[2:]).mean((1, 3))


def grain(shape: tuple[int, int], seed: int, soft=(0.6, 1.4)) -> np.ndarray:
    """A fine even grain, mean 0, deviation 1."""
    noise = np.random.default_rng(seed).standard_normal(shape)
    noise = ndi.gaussian_filter(noise, soft, mode="wrap") + 0.6 * ndi.gaussian_filter(noise, (soft[0] * 3, soft[1] * 3), mode="wrap") * 3
    return np.clip(noise / noise.std(), -2.5, 2.5)


# ---- the window buttons

def paint_share(idle: np.ndarray, blue: bool) -> np.ndarray:
    """The share of paint in each pixel of an idle frame: the plate, its lines and the symbol's edges have red next to green, the orange has not (the globe: blue)."""
    r, g, b = idle[..., 0], idle[..., 1], idle[..., 2]
    share = (b - 70) / 120 if blue else (r - g - 1) / 59
    if blue:
        share[:, 30:] = 0                              # the dark inner line at the right is no sea
    return np.clip(np.where(share < 0.08, 0, share), 0, 1)


def outline(share: np.ndarray, level: float = 0.46) -> np.ndarray:
    """The paint's outline as a mask of the large drawing: the shares enlarged smoothly and cut at a level that sinks where a line is thinner than a pixel."""
    size = FACE * SS
    unit = size / CELLS
    smooth = ndi.gaussian_filter(sized(share, (size, size)), 0.40 * unit)
    top = ndi.maximum_filter(smooth, round(2.2 * unit) | 1)
    top = ndi.gaussian_filter(top, 0.8 * unit)
    # The level is moved until the drawn paint covers little more than the original's shares say (a line of one pixel must stay whole), so no line grows fatter than it was.
    low, high = 0.6, 1.9
    for _ in range(14):
        middle = (low + high) / 2
        mask = smooth > np.maximum(level * middle * np.minimum(top / 0.9, 1), 0.17)
        low, high = (middle, high) if mask.mean() > share.mean() * 1.15 else (low, middle)
    return mask


def moved(mask: np.ndarray, dx: float, dy: float) -> np.ndarray:
    unit = FACE * SS / CELLS
    return ndi.shift(mask.astype(np.uint8), (round(dy * unit), round(dx * unit)), order=0) > 0


def plate_regions() -> dict[str, np.ndarray]:
    """The plate's lines as masks of the large drawing: an outer and an inner step, light at the top and the left, dark at the bottom and the right, the corners cut."""
    size = FACE * SS
    y, x = (np.mgrid[0:size, 0:size] + 0.5) * CELLS / size

    def cut_box(inset0: float, inset1: float, corner: float) -> np.ndarray:
        a, b, c, d = x - inset0, CELLS - inset1 - x, y - inset0, CELLS - inset1 - y
        inside = np.minimum.reduce([a, b, c, d])
        diagonal = np.minimum.reduce([a + c, a + d, b + c, b + d]) - corner
        return np.minimum(inside, diagonal / np.sqrt(2) + 0.0)

    regions = {}
    for name, inset0, inset1, corner in (("outer", 0, 0, 1.4), ("inner", 3, 2, 2.0)):
        depth = cut_box(inset0, inset1, corner)
        line = (depth >= 0) & (depth < 1)
        light = (x + y) < CELLS + (inset0 - inset1)
        regions[f"{name}_light"], regions[f"{name}_dark"] = line & light, line & ~light
        if name == "outer":
            regions["corner"] = depth < 0
    return regions


def button_regions(share: np.ndarray, blue: bool, holes: tuple = ()) -> dict[str, np.ndarray]:
    """name -> mask; the masks part the whole face. `holes`: boxes (left, top, right, bottom, units) that are square in the original: cut into the paint with straight sides."""
    paint = outline(share, 0.5 if blue else 0.46)
    for left, top, right, bottom in holes:
        unit = FACE * SS / CELLS
        x0, y0, x1, y1 = (round(v * unit) for v in (left, top, right, bottom))
        rim = round(0.7 * unit)
        paint[y0 - rim:y1 + rim, x0 - rim:x1 + rim] = True
        paint[y0:y1, x0:x1] = False
    regions = plate_regions()
    dark = (moved(paint, -1.0, -0.15) | moved(paint, -0.15, -1.0) | moved(paint, -0.8, -0.8)) & ~paint
    light = (moved(paint, 0.85, 0.1) | moved(paint, 0.1, 0.85) | moved(paint, 0.65, 0.65)) & ~paint & ~dark
    order = [("paint", paint), ("edge_dark", dark), ("edge_light", light)] if not blue else [("paint", paint)]
    if blue:                                           # the globe: the seas are the paint; the lands lie on its disc, a dark line runs round it
        size = FACE * SS
        y, x = (np.mgrid[0:size, 0:size] + 0.5) * CELLS / size
        far = np.hypot(x - GLOBE[0], y - GLOBE[1]) - GLOBE[2]
        paint &= far < -0.2
        order = [("paint", paint), ("land", far < -0.2), ("rim", far < 0.9)]
    taken = np.zeros_like(paint)
    out = {}
    for name, mask in order + list(regions.items()):
        out[name] = mask & ~taken
        taken |= mask
    out["ground"] = ~taken
    return out


GLOBE = (17.7, 16.6, 11.8)                            # units: the middle and radius of the globe
SOFT = {"ground": 0.55, "paint": 1.6, "land": 0.6, "rim": 1.2}                 # units: how far a region's colour is read round a point


def state_picture(state: np.ndarray, regions: dict[str, np.ndarray], shares: dict[str, np.ndarray]) -> np.ndarray:
    """The state's face at the master's size: each region in the colour the state's own pixels have where that region covers them."""
    size = FACE * SS
    out = np.zeros((size, size, 3))
    for name, mask in regions.items():
        if not mask.any():
            continue
        weight = shares[name] ** 6
        soft = SOFT.get(name, 2.2)
        near = ndi.gaussian_filter(weight, soft)
        field = np.dstack([ndi.gaussian_filter(state[..., c] * weight, soft) for c in range(3)])
        wide = np.array([(state[..., c] * weight).sum() for c in range(3)]) / max(weight.sum(), 1e-9)
        field = (field + wide * 1e-4) / (near + 1e-4)[..., None]
        out[mask] = sized(field, (size, size))[mask]
    return boxed(out)


def button_faces(frames: Path, name: str) -> dict[str, np.ndarray]:
    """part name -> RGBA (master px) of one button's parts."""
    art, lit = BUTTONS[name]
    blue = name == "wmap_but"
    idle = frame(frames, art)[..., :3]
    regions = button_regions(paint_share(idle, blue), blue, HOLES.get(name, ()))
    shares = {key: boxed(sized(mask.astype(float), (CELLS * 16, CELLS * 16), Image.BOX), 16) for key, mask in regions.items()}
    texture = 1 + grain((FACE, FACE), 5835)[..., None] * GRAIN

    def face(picture: np.ndarray) -> np.ndarray:
        return np.clip(state_picture(picture, regions, shares) * texture, 0, 255)

    empty = {**plate_regions()}
    taken = np.zeros((FACE * SS, FACE * SS), bool)
    for mask in empty.values():
        taken |= mask
    empty["ground"] = ~taken
    bare_shares = {key: boxed(sized(mask.astype(float), (CELLS * 16, CELLS * 16), Image.BOX), 16) for key, mask in empty.items()}
    plate = np.clip(state_picture(template(frames), empty, bare_shares) * texture, 0, 255)
    faces = {"idle": face(idle), "pressed": face(frame(frames, art, 1)[..., :3]), "hover": face(frame(frames, art, 2)[..., :3]), "lit": face(frame(frames, lit)[..., :3])}
    solid = np.full((FACE, FACE, 1), 255.0)
    parts = {f"plate.{name}": np.dstack((plate, solid)), f"state.{name.removesuffix('_but')}_on": np.dstack((plate, solid)),
             f"glyph.{name}": over(faces["idle"], plate), f"glyph.{name}_lit": over(faces["lit"], plate),
             f"plate.{name}_hover": over(faces["hover"], faces["idle"]), f"plate.{name}_pressed": over(faces["pressed"], faces["idle"])}
    if sorted(frames.glob(f"{lit}-*/f1.png")):
        parts[f"state.{name.removesuffix('_but')}_on_pressed"] = over(face(frame(frames, lit, 1)[..., :3]), faces["lit"])
    return parts


def template(frames: Path) -> np.ndarray:
    """The plate without a symbol: the middle value of the four olive buttons at each pixel outside the inset, the plate's own olive inside."""
    stack = np.stack([frame(frames, BUTTONS[n][0])[..., :3] for n in ("char_but", "log_but", "tmap_but", "invn_but")])
    out = np.median(stack, axis=0)
    values, counts = np.unique(stack[:, 5:30, 5:29].reshape(-1, 3), axis=0, return_counts=True)
    out[4:31, 4:31] = values[counts.argmax()]
    return out


def over(picture: np.ndarray, base: np.ndarray) -> np.ndarray:
    """A layer that turns `base` into `picture`: solid wherever they differ, with a soft end where the difference runs out."""
    miss = np.abs(picture - base).max(-1)
    alpha = np.clip(miss / 6, 0, 1)
    alpha = np.maximum(alpha, ndi.maximum_filter((alpha >= 1).astype(float), 3))
    colour = np.where(alpha[..., None] > 0, base + (picture - base) / np.maximum(alpha, 1e-6)[..., None], 0)
    return np.dstack((np.clip(colour, 0, 255), alpha * 255))


# ---- lines and frames

def along(cells: np.ndarray, soft: float) -> np.ndarray:
    return np.dstack([ndi.gaussian_filter1d(cells[None, :, c], soft, axis=1, mode="nearest") for c in range(3)])[0]


def draw_frame(canvas: np.ndarray, strip: np.ndarray, box: tuple[int, int, int, int], thick: int, origin: tuple[float, float], soft: float = 1.3, whole: tuple[str, ...] = ()) -> None:
    """A frame of lines one unit wide each into a large RGBA drawing (origin: the drawing's upper left corner in units): the colour runs along the side as in the original, the corners are mitred; the sides named in `whole` keep the corner pixels, as the original's dark sides do."""
    x0, y0, w, h = box
    step = K * SS
    yy, xx = np.mgrid[0:canvas.shape[0], 0:canvas.shape[1]]
    ux, uy = origin[0] + (xx + 0.5) / step, origin[1] + (yy + 0.5) / step
    sides = {"top": uy - y0, "left": ux - x0, "bottom": y0 + h - uy, "right": x0 + w - ux}
    order = {name: depth - 0.5 * (name in whole) for name, depth in sides.items()}
    nearest = np.minimum.reduce(list(order.values()))
    for name, depth in sides.items():
        for line in range(thick):
            own = (order[name] == nearest) & (depth >= line) & (depth < line + 1)
            if not own.any():
                continue
            if name in ("top", "bottom"):
                row = y0 + line if name == "top" else y0 + h - 1 - line
                cells, at = strip[row, x0 + thick:x0 + w - thick, :3], ux - (x0 + thick) - 0.5
            else:
                column = x0 + line if name == "left" else x0 + w - 1 - line
                cells, at = strip[y0 + thick:y0 + h - thick, column, :3], uy - (y0 + thick) - 0.5
            colours = along(cells, soft)
            places = np.arange(len(colours))
            across = 1 + 0.10 * np.cos((depth - line - (0.35 if name in ("top", "left") else 0.65)) * np.pi * 2)      # a line is a narrow rounded edge, not a flat band
            for c in range(3):
                canvas[..., c][own] = (np.interp(at, places, colours[:, c]) * across)[own]
            canvas[..., 3][own] = 255


def finish(canvas: np.ndarray, seed: int, share: float = 0.05) -> np.ndarray:
    """The large drawing brought down (colour weighted by its cover) with a fine metal grain."""
    alpha = boxed(canvas[..., 3])
    colour = boxed(canvas[..., :3] * canvas[..., 3:] / 255) / np.maximum(alpha, 1e-6)[..., None] * 255
    colour = np.clip(colour * (1 + grain(alpha.shape, seed, (0.5, 0.9))[..., None] * share), 0, 255)
    return np.dstack((np.where(alpha[..., None] > 0, colour, 0), alpha))


def lay(under: np.ndarray, top: np.ndarray) -> np.ndarray:
    a, b = top[..., 3:] / 255, under[..., 3:] / 255
    cover = a + b * (1 - a)
    colour = (top[..., :3] * a + under[..., :3] * b * (1 - a)) / np.maximum(cover, 1e-6)
    return np.dstack((np.where(cover > 0, colour, 0), cover * 255))


def slot_frames(strip: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    """The four frames of the window buttons as a layer of the left plate's size."""
    canvas = np.zeros((size[1] * SS, size[0] * SS, 4))
    for corner in SLOTS:
        draw_frame(canvas, strip, (*corner, *SLOT_SIZE), 1, (0, 0), whole=("right", "bottom"))
    return finish(canvas, 1)


def framed_plate(plate: np.ndarray, strip: np.ndarray) -> np.ndarray:
    """The iron plate with the four frames; every other pixel is the plate's own. A plate that has them already comes out the same: the soft edge of a line always lies on the black bed."""
    frames_ = slot_frames(strip, (plate.shape[1], plate.shape[0]))
    out = plate.copy()
    out[(frames_[..., 3] > 0)] = (*BED, 255)
    out = lay(out, frames_)
    return np.where(frames_[..., 3:] > 0, out, plate)


def wire(origin: tuple[float, float], size: tuple[int, int], shift: tuple[float, float], width: float) -> np.ndarray:
    """The cover of the infinity sign's wire in a large drawing."""
    cx, cy, a, b = INFINITY
    t = np.linspace(0, 2 * np.pi, 2400)
    px = cx + a * np.sin(t) + 0.45 * np.cos(t) ** 2          # the original's sign crosses right of its middle
    py = cy + b * np.tanh(1.1 * np.sin(2 * t)) / np.tanh(1.1)
    step = K * SS
    mark = np.ones((size[1] * SS, size[0] * SS), bool)
    col = np.clip(((px + shift[0] - origin[0]) * step).astype(int), 0, mark.shape[1] - 1)
    row = np.clip(((py + shift[1] - origin[1]) * step).astype(int), 0, mark.shape[0] - 1)
    mark[row, col] = False
    return np.clip(width / 2 * step - ndi.distance_transform_edt(mark) + 0.5, 0, 1)


def infinity(strip: np.ndarray) -> np.ndarray:
    x, y, w, h = AT["hud_top_infinity"]
    origin = (x / K, y / K)
    canvas = np.zeros((h * SS, w * SS, 4))
    x0, y0, cw, ch = COUNTER
    draw_frame(canvas, strip, COUNTER, 1, origin)
    yy, xx = np.mgrid[0:canvas.shape[0], 0:canvas.shape[1]]
    ux, uy = origin[0] + (xx + 0.5) / (K * SS), origin[1] + (yy + 0.5) / (K * SS)
    inside = (ux >= x0 + 1) & (ux < x0 + cw - 1) & (uy >= y0 + 1) & (uy < y0 + ch - 1)
    roller = np.median(strip[y0 + 1:y0 + ch - 1, x0 + 2:x0 + cw - 2, :3], axis=1)
    for c in range(3):
        canvas[..., c][inside] = np.interp(uy - y0 - 1.5, np.arange(len(roller)), roller[:, c])[inside]
    canvas[..., 3][inside] = 255
    # The wire: its light along the sign is the original's, read where the wire covers the pixels; its shadow falls to the lower right.
    line = wire(origin, (w, h), (0, 0), 0.95)
    shade = np.maximum(wire(origin, (w, h), (0.75, 0.85), 1.1), wire(origin, (w, h), (0.4, 0.45), 1.1))
    area = strip[4:13, 187:216, :3]
    share = np.asarray(Image.fromarray(line.astype(np.float32), "F").resize((29, 9), Image.BOX, box=((187 - origin[0]) * K * SS, (4 - origin[1]) * K * SS, (216 - origin[0]) * K * SS, (13 - origin[1]) * K * SS)), float)
    weight = share ** 2 * np.clip(area @ LUMA - 45, 0, None)
    near = ndi.gaussian_filter(weight, 1.0)
    field = np.dstack([ndi.gaussian_filter(area[..., c] * weight, 1.0) for c in range(3)]) / np.maximum(near, 1e-6)[..., None]
    gy, gx = np.clip(uy - 4.5, 0, 8), np.clip(ux - 187.5, 0, 28)
    colours = np.dstack([ndi.map_coordinates(field[..., c], (gy, gx), order=1) for c in range(3)])
    sign = np.zeros_like(canvas)
    sign[..., :3], sign[..., 3] = (16, 13, 18), ndi.gaussian_filter(shade, 1.6) * 205
    body = np.dstack((np.clip(colours * 1.12, 0, 255), line * 255))
    return finish(lay(canvas, lay(sign, body)), 2, 0.03)


def day_frame(strip: np.ndarray) -> np.ndarray:
    x, y, w, h = AT["hud_top_clock"]
    origin = (x / K, y / K)
    canvas = np.zeros((h * SS, w * SS, 4))
    clean = strip.copy()
    clean[3:5, 707:713] = clean[3:5, 700:706]                  # the two pointers are drawn on their own
    clean[34:36, 706:713] = clean[34:36, 714:721]
    draw_frame(canvas, clean, DAY, 2, origin, 2.0, ("top", "left"))
    yy, xx = np.mgrid[0:canvas.shape[0], 0:canvas.shape[1]]
    ux, uy = origin[0] + (xx + 0.5) / (K * SS), origin[1] + (yy + 0.5) / (K * SS)
    dx = ux - 710.5
    for tip, base, half, foot in ((3.0, 5.0, 2.6, 8.0), (31.0, 34.6, 3.3, 34.6)):
        up = np.clip((uy - tip) / (base - tip), 0, 1) * half if foot == base else np.where(uy < base, 0.62, half)      # the upper pointer hangs on a pin
        down = np.clip((foot - uy) / max(foot - base, 1e-6), 0, 1) * half if foot > base else half
        inside = (np.abs(dx) < np.minimum(up, down)) & (uy > tip) & (uy < foot)
        light = np.clip(0.5 - dx / 2.0, 0, 1)[..., None]
        colour = np.array((90, 66, 41)) * (1 - light) + np.array((226, 176, 100)) * light
        canvas[..., :3] = np.where(inside[..., None], colour, canvas[..., :3])
        canvas[..., 3] = np.where(inside, 255, canvas[..., 3])
    # The stud behind the frame's upper left corner: only its left edge is seen.
    stud = np.hypot((ux - 646.3) / 1.5, (uy - 5.9) / 2.1)
    seen = (stud < 1) & (ux < DAY[0])
    lit = np.clip(1.25 - np.hypot((ux - 645.6) / 1.4, (uy - 5.4) / 1.9), 0, 1)[..., None]
    colour = np.array((60, 38, 20)) * (1 - lit) + np.array((255, 244, 205)) * lit
    canvas[..., :3] = np.where(seen[..., None], colour, canvas[..., :3])
    canvas[..., 3] = np.where(seen, 255, canvas[..., 3])
    return finish(canvas, 3)


# ARC-UI-5885, ARC-UI-6168: the original's four rivets stand in different light. For each part: the highest light its dome takes (1: the full glint) and its
# brightness; measured on arts 185 and 336 (the mean and the brightest pixels of each dome).
RIVETS = {"hardware.hud_top_rivet": None, "hardware.hud_top_rivet_left": (0.92, 0.86), "hardware.hud_top_rivet_right": (0.95, 0.88), "hardware.hud_top_rivet_shade": (0.79, 0.72)}


def rivet(tone: tuple[float, float] | None = None) -> np.ndarray:
    """One dome, 6 units wide, lit from the upper left; its colours are constants measured from the original's four. `tone` (the highest light it takes, the brightness) is the rivet's own of `RIVETS`; None: the full glint."""
    size = RIVET * SS
    yy, xx = (np.mgrid[0:size, 0:size] + 0.5) / (K * SS)
    middle = RIVET / K / 2
    x, y = (xx - middle) / 2.95, (yy - (middle - 0.62)) / 2.95
    far = np.hypot(x, y)
    z = np.sqrt(np.clip(1 - far ** 2, 0, 1))
    light = np.clip(-0.50 * x - 0.62 * y + 0.60 * z, 0, 1)
    if tone is not None:                                                              # a dome in shade: the light rolls off before the glint, so none is cut flat
        light = np.where(light < 0.5, light, 0.5 + (tone[0] - 0.5) * (1 - np.exp(-(light - 0.5) / (tone[0] - 0.5))) / (1 - np.exp(-0.5 / (tone[0] - 0.5))))
    stops = np.array([[0.0, 16, 8, 1], [0.25, 40, 22, 9], [0.55, 80, 52, 28], [0.76, 146, 106, 54], [0.88, 206, 164, 94], [0.94, 253, 240, 190], [1.0, 255, 254, 246]])
    colour = np.dstack([np.interp(light, stops[:, 0], stops[:, c]) for c in (1, 2, 3)])
    bounce = np.clip((x * 0.85 + y * 0.1 - 0.55) * 2.2, 0, 1) * np.clip((1 - far) * 6, 0, 1)
    colour = colour + bounce[..., None] * np.array((40, 24, 14))
    if tone is not None:
        colour = colour * tone[1]
    body = np.dstack((colour, (far < 1) * 255.0))
    shadow = np.zeros_like(body)
    shadow[..., :3] = (14, 9, 6)
    shadow[..., 3] = ndi.gaussian_filter((np.hypot(x - 0.16, y - 0.24) < 1.0).astype(float), 2.2 * SS / 2) * 190
    return finish(lay(shadow, body), 4, 0.03)


def hourglass(strip: np.ndarray, picture: np.ndarray) -> np.ndarray:
    """The round glass with its sand and its glints from the kept drawing, without the dark line round it, between two brass caps by rule; a short shadow sets it on the iron."""
    x, y, w, h = AT["hud_top_hourglass"]
    big = (h * SS, w * SS)
    yy, xx = (np.mgrid[0:big[0], 0:big[1]] + 0.5) / (K * SS)
    yy, xx = yy + y / K, xx + x / K
    rows, half = np.array(GLASS_HALF).T
    half = PchipInterpolator(rows, half, extrapolate=False)(np.clip(yy[:, 0], rows[0], rows[-1]))[:, None]
    side = (xx - GLASS_MIDDLE) / half                                                 # -1 at the left edge of the glass, 1 at the right one
    slope = np.gradient(half[:, 0], yy[:, 0])[:, None]
    depth = (half - np.abs(xx - GLASS_MIDDLE)) / np.sqrt(1 + slope ** 2)              # units from the edge of the glass inwards
    inside = np.clip(depth * K * SS / 2 + 0.5, 0, 1) * ((yy > CAPS[0][1] - 0.2) & (yy < CAPS[1][0] + 0.2))
    scale = picture.shape[0] / 38
    # The drawing is read a little further in at the edge, so its dark surround stays out.
    reach = GLASS_MIDDLE + side * np.maximum(half - 0.55 * np.clip(np.abs(side) * 2 - 1, 0, 1), 0.2)
    at = (np.clip(yy, 6.3, 31.0) * scale - 0.5, (reach - GLASS_FROM) * scale - 0.5)
    drawn = np.dstack([ndi.map_coordinates(picture[..., c], at, order=1, mode="nearest") for c in range(3)])
    light = (drawn @ LUMA)[..., None]
    sand = np.clip((drawn.max(-1) - drawn.min(-1) - 22) / 22, 0, 1)[..., None]
    heap = np.clip((yy - 23.6 - 0.62 * np.abs(xx - GLASS_MIDDLE)) * 2, 0, 1) * np.clip((30.8 - yy) * 4, 0, 1)
    sand = np.maximum(sand, 0.72 * heap[..., None] * np.clip((170 - light) / 60, 0, 1))              # the heap goes on behind the glints
    running = np.clip((23.5 - yy) / 1.5, 0, 1)[..., None]
    ochre = np.array(OCHRE[0]) * running + np.array(OCHRE[1]) * (1 - running)
    sandy = light * ochre / (ochre @ LUMA)[..., None] * 0.94
    # A body of glass: a little grey and milky towards the sides, thickest at the rim and in the neck, lighter on the side of the light.
    round_ = np.clip(1 - depth / 1.5, 0, 1) ** 1.6
    rim = np.exp(-((depth - 0.22) / 0.20) ** 2)
    neck = np.exp(-((yy - 19.0) / 1.6) ** 2)
    uneven = 1 + 0.45 * ndi.gaussian_filter(grain(big, 57, (1.6 * SS, 1.0 * SS)), SS)
    lit = np.where(side < 0, 1.0, 0.62)
    milk = ((30 * round_ + 14 * neck + 8) * lit + 24 * rim * lit * uneven)[..., None] * np.array((1.0, 0.99, 1.0))
    glass = light * np.array((0.995, 0.99, 1.01)) * 1.02 + milk * (1 - light / 255)
    colour = glass * (1 - sand) + (sandy + milk * 0.35) * sand
    colour *= 1 - 0.5 * np.clip(1 - np.abs(yy - 6.0) / 0.8, 0, 1)[..., None]                       # the upper cap's shadow on the glass
    clear = np.clip(1 - round_ * 1.2, 0, 1) * (1 - sand[..., 0]) * np.clip((95 - light[..., 0]) / 50, 0, 1)
    body = np.dstack((np.clip(colour, 0, 255), 255 * inside * (1 - 0.22 * clear)))
    body = finish(body, 58, 0.012)
    caps = glass_caps(strip)
    cast = np.zeros_like(caps)
    cast[..., :3] = (8, 6, 7)
    thrown = np.maximum(ndi.shift(boxed(inside), (0.35 * K, 0.70 * K), order=1) * 0.9, ndi.shift(caps[..., 3] / 255, (0.60 * K, 0.45 * K), order=1))
    cast[..., 3] = np.clip(ndi.gaussian_filter(thrown, 0.33 * K), 0, 1) * 215
    return lay(cast, lay(body, caps))


def glass_caps(strip: np.ndarray) -> np.ndarray:
    """The hourglass's two caps: brass bars three units thick with the original's tone along them, a thin light edge above and at the left, a darker side below and at the right, fine wear."""
    x, y, w, h = AT["hud_top_hourglass"]
    canvas = np.zeros((h * SS, w * SS, 4))
    yy, xx = (np.mgrid[0:h * SS, 0:w * SS] + 0.5) / (K * SS)
    yy, xx = yy + y / K, xx + x / K
    left, right = GLASS_BOX[0], GLASS_BOX[2]
    for number, (top, bottom) in enumerate(CAPS):
        cells = strip[int(top):int(bottom), int(left):int(right), :3].mean(0)
        slow = ndi.gaussian_filter1d(cells, 1.6, axis=0, mode="nearest")
        slow = slow + ((slow @ LUMA)[:, None] * (1.0, 0.80, 0.50) / 0.8256 - slow) * 0.45       # worn brass, without the rust's spots
        tone = np.dstack([np.interp(xx, np.arange(len(slow)) + left + 0.5, slow[:, c]) for c in range(3)])
        dx, dy = np.maximum(np.maximum(left + 0.3 - xx, xx - right + 0.3), 0), np.maximum(np.maximum(top + 0.3 - yy, yy - bottom + 0.3), 0)
        inside = np.hypot(dx, dy) < 0.3
        down, along_ = (yy - top) / (bottom - top), xx
        shade = np.interp(down, (0, 0.06, 0.13, 0.22, 0.62, 0.80, 0.90, 1.0), (1.35, 1.95, 1.75, 1.05, 1.08, 0.82, 0.55, 0.40))
        shade *= np.interp(along_ - left, (0, 0.12, 0.35, 0.6), (1.2, 1.3, 1.15, 1.0)) * np.interp(right - along_, (0, 0.35, 0.8), (0.55, 0.75, 1.0))
        wear = 1 + grain(shade.shape, 40 + number, (0.30 * SS, 0.55 * SS)) * 0.05
        canvas = np.where(inside[..., None], np.dstack((np.clip(tone * (shade * wear)[..., None], 0, 255), np.full(shade.shape, 255.0))), canvas)
    return finish(canvas, 41, 0.04)


def pinned(path: Path, digest: str) -> np.ndarray:
    if not path.is_file() or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise PartError(f"{path} is not the picture this rule was measured on")
    return np.asarray(Image.open(path).convert("RGB")).astype(float)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--masters", type=Path, default=None, help="the masters the left plate is read from (default <local root>/masters)")
    parser.add_argument("--only", default="", help="names or beginnings of names, by comma")
    args = parser.parse_args(argv)
    if args.local_root is None:
        import fit
        args.local_root = fit.default_local_root()
    masters = args.masters or args.local_root / "masters"
    try:
        if args.out.resolve() in (masters.resolve(), (args.local_root / "masters").resolve()):
            raise PartError(f"{args.out} is the kit's own folder; draw into another one, compare, then install")
        parts = build(args.local_root, masters)
        wanted = tuple(v for v in args.only.split(",") if v)
        unknown = [v for v in wanted if not any(name.startswith(v) for name in parts)]
        if unknown:
            raise PartError(f"--only names no part: {', '.join(unknown)}")
    except (PartError, OSError) as failure:
        print(f"top_strip_parts: {failure}", file=sys.stderr)
        return 2
    args.out.mkdir(parents=True, exist_ok=True)
    record = {}
    for name, picture in sorted(parts.items()):
        if wanted and not name.startswith(wanted):
            continue
        data = np.rint(picture).clip(0, 255).astype(np.uint8)
        data[data[..., 3] == 0] = 0
        Image.fromarray(data, "RGBA").save(args.out / f"{name}.png")
        record[name] = hashlib.sha256((args.out / f"{name}.png").read_bytes()).hexdigest()
    (args.out / "top_strip_parts.json").write_text(json.dumps({"tool": "top_strip_parts.py", "files": record}, indent=2) + "\n", encoding="utf-8")
    print(f"top_strip_parts: {len(record)} parts in {args.out}")
    return 0


def build(local_root: Path, masters: Path) -> dict[str, np.ndarray]:
    frames = local_root / "census" / "frames"
    strip = frame(frames, 185)
    parts: dict[str, np.ndarray] = {}
    for name in BUTTONS:
        parts.update(button_faces(frames, name))
    plate_file = masters / "hardware.hud_plate_left.png"
    if not plate_file.is_file():
        raise PartError(f"no {plate_file}")
    plate = np.asarray(Image.open(plate_file).convert("RGBA")).astype(float)
    parts["hardware.hud_plate_left"] = framed_plate(plate, strip)
    parts["hardware.hud_top_slot"] = np.zeros((144, 150, 4))
    parts["hardware.hud_top_infinity"] = infinity(strip)
    parts["hardware.hud_top_clock"] = day_frame(strip)
    parts.update({name: rivet(tone) for name, tone in RIVETS.items()})
    parts["hardware.hud_top_hourglass"] = hourglass(strip, pinned(local_root / HOURGLASS, GLASS_SHA))
    return parts


if __name__ == "__main__":
    raise SystemExit(main())
