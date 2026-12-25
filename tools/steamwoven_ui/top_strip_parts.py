"""ARC-UI-5835: the small parts of the play screen's top strip after the original's own picture: the five window buttons with their frames, the counter with the infinity sign, the
hourglass, the rivet, the day window's frame and the day strip.

    python3 -B tools/steamwoven_ui/top_strip_parts.py --out DIR [--local-root DIR] [--masters DIR] [--only NAME,...] [--day-strip]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). The measure is the original (owner 2026-12-25), light from the upper left:

- symbols of the window buttons: in the original they are PRESSED INTO the plate and painted: a dark edge at the upper left, a light one at the lower right, flat paint between them. The paint's
  outline is read from the frame's own mixed pixels (the share of paint in each), drawn as a smooth curve; the two edges are the same outline moved up left and down right, so they always fit it.
  The colours of every state (idle, hover, pressed, lit) are read from that state's own frame, region by region; the plate's grain goes on through the paint;
- plate: the original's flat olive and its light and dark lines (light at the top and the left, dark at the bottom and the right), with the corner steps drawn as cut corners;
- frames of the four window buttons: lines one unit wide with the original's colours along each side, each frame its own. They are the edge of the iron plate's openings, so they are drawn into
  `hardware.hud_plate_left` at their exact places; the shared layer `hardware.hud_top_slot`, which the viewer lays up to one unit off, is left empty;
- counter and day window: the same lines; the infinity sign is a light wire with its shadow; the stud at the day window's corner is in its frame's part;
- rivet: a dome lit from the upper left, the mean of the original's four;
- hourglass: one Codex picture (batch ARC-UI-5835-hourglass) brought to the original's outline and tones;
- day strip (only with --day-strip: a candidate, not accepted and not in the kit): the painted figures of the master there was, the original's light and colours (`day_strip`).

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

sys.path.insert(0, str(Path(__file__).resolve().parent))

K = 3.6                                               # master px of a unit in a hardware layer
SS = 4                                                # the drawing is made this much larger and brought down
LUMA = np.array([0.299, 0.587, 0.114])
CELLS, FACE = 34, 120                                 # a window button: units, master px
BUTTONS = {"char_but": (169, 561), "log_but": (187, 560), "tmap_but": (193, 558), "invn_but": (186, 559), "wmap_but": (194, 195)}
GRAIN = 0.035                                         # the plate's grain, share of its light
SLOTS = ((3, 1), (40, 1), (77, 1), (114, 1))          # units: the outer corner of each window button's frame
SLOT_SIZE = (36, 36)
BED = (4, 3, 3)                                       # the black between the frames (top_strip_build.BUTTONS_DARK)
GLASS_ROWS, GLASS_SHIFT = (0.163, 0.835), 0.011          # shares of the Codex picture's height: the rows between the bars, their move to the right
COUNTER = (189, 16, 26, 15)                           # units: the outer box of the counter's frame
DAY = (646, 3, 132, 33)                               # units: the outer box of the day window's frame, two units thick
INFINITY = (202.0, 8.3, 13.6, 2.85)                  # units: middle, half width, half height of the wire's middle line
AT = {"hud_top_infinity": (672, 12, 108, 108), "hud_top_clock": (2322, 6, 486, 132), "hud_top_hourglass": (2076, 0, 78, 132)}   # master px: SteamwovenKitTable.Strips
RIVET = 30
HOURGLASS = "outbox/ARC-UI-5835-hourglass/hourglass.png"
DAY_PAINTED = "archive/ARC-UI-5835/master/day-strip-painted-source.png"      # the master of before this rule (Codex, ARC-UI-2483), kept: the rule never reads its own picture
DAY_SHA = "182fd6eaa36a57c47f8875b3107fab5408a864a0be2e8ec57beb4852f5d1fb2f"
GLASS_SHA = "a9eb9b0299a27262a8b60190a403ab024fe3c37891545345a7b18a5863897257"
GLASS_BOX = (578.76, 2.66, 597.28, 35.48)                # units: the original's hourglass with its black outline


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


def button_regions(share: np.ndarray, blue: bool) -> dict[str, np.ndarray]:
    """name -> mask; the masks part the whole face."""
    paint = outline(share, 0.5 if blue else 0.46)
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
    regions = button_regions(paint_share(idle, blue), blue)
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


def rivet(strip: np.ndarray) -> np.ndarray:
    """One dome for the four places: 6 units wide, lit from the upper left; its colours are the mean of the original's four."""
    size = RIVET * SS
    yy, xx = (np.mgrid[0:size, 0:size] + 0.5) / (K * SS)
    middle = RIVET / K / 2
    x, y = (xx - middle) / 2.95, (yy - (middle - 0.62)) / 2.95
    far = np.hypot(x, y)
    z = np.sqrt(np.clip(1 - far ** 2, 0, 1))
    light = np.clip(-0.50 * x - 0.62 * y + 0.60 * z, 0, 1)
    stops = np.array([[0.0, 16, 8, 1], [0.25, 40, 22, 9], [0.55, 80, 52, 28], [0.76, 146, 106, 54], [0.88, 206, 164, 94], [0.94, 253, 240, 190], [1.0, 255, 254, 246]])
    colour = np.dstack([np.interp(light, stops[:, 0], stops[:, c]) for c in (1, 2, 3)])
    bounce = np.clip((x * 0.85 + y * 0.1 - 0.55) * 2.2, 0, 1) * np.clip((1 - far) * 6, 0, 1)
    colour = colour + bounce[..., None] * np.array((40, 24, 14))
    body = np.dstack((colour, (far < 1) * 255.0))
    shadow = np.zeros_like(body)
    shadow[..., :3] = (14, 9, 6)
    shadow[..., 3] = ndi.gaussian_filter((np.hypot(x - 0.16, y - 0.24) < 1.0).astype(float), 2.2 * SS / 2) * 190
    return finish(lay(shadow, body), 4, 0.03)


def hourglass(strip: np.ndarray, picture: np.ndarray) -> np.ndarray:
    """The painted hourglass cut from its magenta ground, laid on the original's outline, its slow colours the original's."""
    # The original's glass stands a little to the right between its bars.
    top, bottom, step = (round(picture.shape[0] * v) for v in (*GLASS_ROWS, GLASS_SHIFT))
    picture = picture.copy()
    picture[top:bottom] = np.roll(picture[top:bottom], step, axis=1)
    ground = np.clip((np.minimum(picture[..., 0], picture[..., 2]) - picture[..., 1] - 60) / 120, 0, 1)
    solid = ground < 0.5
    rows, columns = np.flatnonzero(solid.mean(1) > 0.05), np.flatnonzero(solid.mean(0) > 0.05)
    box = (float(columns[0]), float(rows[0]), float(columns[-1] + 1), float(rows[-1] + 1))
    solid = ndi.binary_erosion(solid, iterations=2)
    x, y, w, h = AT["hud_top_hourglass"]
    x0, y0, x1, y1 = (GLASS_BOX[0] * K - x, GLASS_BOX[1] * K - y, GLASS_BOX[2] * K - x, GLASS_BOX[3] * K - y)
    sx, sy = (box[2] - box[0]) / (x1 - x0), (box[3] - box[1]) / (y1 - y0)
    source = (box[0] - x0 * sx, box[1] - y0 * sy, box[0] + (w - x0) * sx, box[1] + (h - y0) * sy)
    pad = 400
    source = tuple(v + pad for v in source)
    cover = np.pad(solid.astype(float), pad)
    colour = np.pad(picture * solid[..., None], ((pad, pad), (pad, pad), (0, 0)))

    def fitted(plane: np.ndarray) -> np.ndarray:
        planes = plane[..., None] if plane.ndim == 2 else plane
        return np.dstack([np.asarray(Image.fromarray(planes[..., c].astype(np.float32), "F").resize((w, h), Image.BOX, box=source), float) for c in range(planes.shape[2])])

    alpha = fitted(cover)[..., 0]
    out = fitted(colour) / np.maximum(alpha, 1e-6)[..., None]
    units = np.mgrid[0:h, 0:w] + 0.5
    uy, ux = (units[0] + y) / K, (units[1] + x) / K
    grid = (np.floor(uy).astype(int), np.floor(ux).astype(int))
    bars = np.clip((6.3 - uy) * 2, 0, 1) + np.clip((uy - 31.7) * 2, 0, 1)
    glow = np.clip((out.max(-1) - out.min(-1) - 60) / 60, 0, 1) * (1 - bars)
    out = out + (out @ LUMA - out.transpose(2, 0, 1)).transpose(1, 2, 0) * 0.16 * glow[..., None]      # the painter's sand is more orange than the original's
    for gain in (0.55 + 0.35 * bars, 0.9 * bars):              # the bars take the original's tones whole, the glass half (its thin parts lie beside other pixels)
        weight, total = np.zeros(strip.shape[:2]), np.zeros((*strip.shape[:2], 3))
        np.add.at(weight, grid, alpha)
        np.add.at(total, grid, out * alpha[..., None])
        known = weight > K * K * 0.95
        miss = np.where(known[..., None], strip[..., :3] - total / np.maximum(weight, 1e-6)[..., None], 0)
        near = ndi.gaussian_filter(known.astype(float), 1.1)
        slow = np.dstack([ndi.gaussian_filter(miss[..., c], 1.1) for c in range(3)]) / np.maximum(near, 0.05)[..., None]
        out = np.clip(out + gain[..., None] * np.dstack([ndi.map_coordinates(slow[..., c], (uy - 0.5, ux - 0.5), order=1) for c in range(3)]), 0, 255)
    # The empty glass is clear: the iron shows through it; its lights, the sand, the outline and the bars stay solid.
    light, hue = out @ LUMA, out.max(-1) - out.min(-1)
    within = ndi.gaussian_filter(ndi.binary_erosion(alpha > 0.99, iterations=round(1.1 * K)).astype(float), 0.8)
    within *= np.clip((uy - 6.3) * K, 0, 1) * np.clip((31.5 - uy) * K, 0, 1)
    empty = within * np.clip((74 - light) / 30, 0, 1) * np.clip((34 - hue) / 16, 0, 1)
    alpha = alpha * (1 - 0.7 * ndi.gaussian_filter(empty, 0.7))
    return np.dstack((np.where(alpha[..., None] > 0, out, 0), alpha * 255))


def pinned(path: Path, digest: str) -> np.ndarray:
    if not path.is_file() or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise PartError(f"{path} is not the picture this rule was measured on")
    return np.asarray(Image.open(path).convert("RGB")).astype(float)


def chips(specks: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    """The original's light and dark specks as small chips of the plaster with sharp corners: each of its pixels gives one flake with three to five straight broken edges, of its own size; where a row of
    pixels has one tone, a hairline scratch runs along it. Every flake has a light and a dark side."""
    width, height = size
    rows, columns = specks.shape[:2]
    light = specks @ LUMA
    wide = np.pad(light, 1, mode="edge")
    ways = ((0, 1), (1, 1), (1, 0), (1, -1))
    like = np.stack([np.minimum(np.sign(light) * wide[1 + a:rows + 1 + a, 1 + b:columns + 1 + b], np.sign(light) * wide[1 - a:rows + 1 - a, 1 - b:columns + 1 - b]) for a, b in ways])
    dice = np.random.default_rng(2071)
    along_ = np.array([np.arctan2(a, b) for a, b in ways])[like.argmax(0)] + dice.uniform(-0.15, 0.15, light.shape)
    scratch = like.max(0) > 4
    edges = 5
    turn = dice.uniform(0, 2 * np.pi, light.shape) + np.arange(edges)[:, None, None] * 2 * np.pi / edges + dice.uniform(-0.55, 0.55, (edges, *light.shape))
    reach = dice.uniform(0.18, 0.62, (edges, *light.shape)) * dice.uniform(0.75, 1.2, light.shape)
    move = dice.uniform(-0.22, 0.22, (2, *light.shape))
    force = np.where(np.abs(light) < 1.5, 0, light)
    big = 3
    y, x = (np.mgrid[0:height * big, 0:width * big] + 0.5)
    y, x = y * rows / (height * big), x * columns / (width * big)
    out = np.zeros(y.shape)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            cy, cx = np.clip(y.astype(int) + dy, 0, rows - 1), np.clip(x.astype(int) + dx, 0, columns - 1)
            v, u = y - cy - 0.5 - move[0][cy, cx], x - cx - 0.5 - move[1][cy, cx]
            inside = np.ones(y.shape, bool)
            for k in range(edges):
                inside &= u * np.cos(turn[k][cy, cx]) + v * np.sin(turn[k][cy, cx]) < reach[k][cy, cx]
            sine, cosine = np.sin(along_[cy, cx]), np.cos(along_[cy, cx])
            inside |= scratch[cy, cx] & (np.abs(u * cosine + v * sine) < 0.75) & (np.abs(v * cosine - u * sine) < 0.13)
            out = np.where(inside & (np.abs(force[cy, cx]) > np.abs(out)), force[cy, cx], out)
    slope = out - ndi.shift(out, (big, big), order=0, mode="nearest")
    out = out + np.clip(slope, -16, 16) * 0.5
    return out.reshape(height, big, width, big).mean((1, 3))[..., None] * np.array((1.0, 1.0, 0.92))


def shorter_ray(painted: np.ndarray) -> np.ndarray:
    """The morning sun's top ray ends where the original's does: the painter made it more than a unit too long."""
    out, k = painted.copy(), painted.shape[1] / 384
    left, right, top, new, foot = (round(v * k) for v in (59.0, 66.5, 5.2, 6.6, 11.6))
    for y in range(top, foot):
        at = top + (y - new) * (foot - top) / (foot - new) if y >= new else top - 1
        low = int(at)
        out[y, left:right] = painted[low, left:right] * (1 - at + low) + painted[low + 1, left:right] * (at - low)
    return out


def sun_figures(painted: np.ndarray) -> np.ndarray:
    """2 inside the painted suns, stars and rays, closed over the light lines in them; 1 on weak yellow marks; 0 elsewhere."""
    k = painted.shape[1] / 384
    top = np.array([np.median(painted[:round(11 * k), max(0, x - 18):x + 19].reshape(-1, 3), 0) for x in range(painted.shape[1])])
    x = np.arange(painted.shape[1])
    noon = (x > 153 * k) & (x < 222 * k)
    top = np.dstack([np.interp(x, x[~noon], top[~noon, c]) for c in range(3)])[0]
    more = (painted[..., 0] - painted[..., 2]) - (top[:, 0] - top[:, 2])
    marks, count = ndi.label(ndi.binary_closing(np.pad(more > 26, 12, mode="edge"), iterations=2)[12:-12, 12:-12])
    peak = ndi.maximum(more, marks, np.arange(1, count + 1))
    strong = np.isin(marks, 1 + np.flatnonzero(peak > 75))
    closed = ndi.binary_closing(np.pad(strong, 12, mode="edge"), iterations=3)[12:-12, 12:-12]
    holes = ndi.label(~closed)[0]
    closed |= np.isin(holes, np.flatnonzero(np.bincount(holes.ravel()) < 90))          # a gap between two rays is sky
    return np.where(closed, 2, np.where(marks > 0, 1, 0))


def day_strip(original: np.ndarray, painted: np.ndarray) -> np.ndarray:
    """The day strip: the painted figures of `painted`, on the sky of the original. The long cracks the painter put into the plaster go, the original's own light and dark specks come back, and the slow
    colour is the original's everywhere."""
    painted = shorter_ray(painted)
    height, width = painted.shape[:2]
    size, units = (width, height), (original.shape[1], original.shape[0])
    light = painted @ LUMA
    calm = ndi.gaussian_filter(light, 7)
    spread_ = np.sqrt(np.maximum(ndi.gaussian_filter((ndi.median_filter(light, 9) - calm) ** 2, 5), 0))
    sky = ndi.gaussian_filter(np.clip((13 - spread_) / 5, 0, 1), 1.5)
    clean = np.dstack([ndi.gaussian_filter(ndi.median_filter(painted[..., c], 15), 2.0) for c in range(3)])
    # The stars and the ends of the sun's rays are yellower than the plaster round them: they stay as painted.
    yellow = (painted[..., 0] - painted[..., 2]) - (clean[..., 0] - clean[..., 2])
    found = ndi.label(yellow > 18)[0]
    whole = np.isin(found, 1 + np.flatnonzero(np.bincount(found.ravel())[1:] >= 12)) & (found > 0)      # not the painter's yellow dust
    there = original[..., 0] - original[..., 2]
    there = sized(np.clip(ndi.maximum_filter(there - ndi.gaussian_filter(there, 4), 3), 0, None), size)
    for mark in np.unique(found[whole]):                        # nor a mark the original has not
        if there[found == mark].mean() < 14:
            whole[found == mark] = False
    figures = sun_figures(painted)
    whole &= ~(ndi.binary_dilation(whole & (figures == 1), iterations=3))          # a yellow mark that is no star and no ray
    gold = np.clip((yellow - 6) / 20, 0, 1) * ndi.binary_dilation(whole, iterations=2)
    plain = sky * (1 - ndi.gaussian_filter(ndi.maximum_filter(gold, 7), 1.0))
    bare = np.maximum(ndi.gaussian_filter(plain, 8), 1e-3)[..., None]
    clean = np.dstack([ndi.gaussian_filter(painted[..., c] * plain, 8) for c in range(3)]) / bare       # the sky's own colour, nothing of a ray in it
    sun = ndi.gaussian_filter((figures == 2).astype(float), 0.7)
    sky = sky * (1 - np.maximum(gold, sun))
    fibre = grain((height, width), 207, (0.5, 0.5))[..., None] * 0.022
    steady = 1 - np.clip(sized(ndi.maximum_filter(gold, 9), units, Image.BOX) * 2, 0, 1)          # a star is no measure of the sky round it
    near = np.maximum(ndi.gaussian_filter(steady, 1.1), 0.02)
    specks = (original - np.dstack([ndi.gaussian_filter(original[..., c] * steady, 1.1) / near for c in range(3)])) * steady[..., None]
    relief = chips(specks, size)
    # As strong as the original's own specks, zone by zone.
    aim, got = (np.sqrt(ndi.gaussian_filter(v ** 2, 4)) for v in (specks @ LUMA, sized(relief, units, Image.BOX) @ LUMA))
    relief = relief * sized(np.clip(0.92 * aim / np.maximum(got, 1), 0.8, 3.2), size)[..., None]
    own = clean * (1 + fibre) + relief
    out = painted * (1 - sky[..., None]) + own * sky[..., None]
    for soft in (3.0, 1.4):
        miss = np.clip(original - sized(out, units, Image.BOX), -40, 40) * steady[..., None]
        near = np.maximum(ndi.gaussian_filter(steady, soft, mode="nearest"), 0.05)
        out = out + sized(np.dstack([ndi.gaussian_filter(miss[..., c], soft, mode="nearest") / near for c in range(3)]), size)
    floor = sized(np.dstack([ndi.minimum_filter(original[..., c], 3) for c in range(3)]), size, Image.BILINEAR)
    return np.dstack((np.clip(np.maximum(out, 0.6 * floor), 0, 255), np.full((height, width), 255.0)))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--masters", type=Path, default=None, help="the masters the left plate and the day strip are read from (default <local root>/masters)")
    parser.add_argument("--only", default="", help="names or beginnings of names, by comma")
    parser.add_argument("--day-strip", action="store_true", help="also draw the day strip, a candidate the owner has not chosen yet")
    args = parser.parse_args(argv)
    if args.local_root is None:
        import fit
        args.local_root = fit.default_local_root()
    masters = args.masters or args.local_root / "masters"
    try:
        parts = build(args.local_root, masters, args.day_strip)
    except PartError as failure:
        print(f"top_strip_parts: {failure}", file=sys.stderr)
        return 2
    wanted = tuple(v for v in args.only.split(",") if v)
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


def build(local_root: Path, masters: Path, day: bool = False) -> dict[str, np.ndarray]:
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
    parts["hardware.hud_top_rivet"] = rivet(strip)
    parts["hardware.hud_top_hourglass"] = hourglass(strip, pinned(local_root / HOURGLASS, GLASS_SHA))
    if day:
        parts["gauge.clk_timestrip"] = day_strip(frame(frames, 207)[..., :3], pinned(local_root / DAY_PAINTED, DAY_SHA))
    return parts


if __name__ == "__main__":
    raise SystemExit(main())
