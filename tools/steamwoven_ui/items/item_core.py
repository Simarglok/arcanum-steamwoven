"""ARC-UI-6177: the pixel rules of the HD item pictures (docs/ui/item-picture-recipe.md): the layout of a generated sheet, the cut, the fit to the original, the colour, the
checks, the colour variants by palette and the sizes of one garment. numpy and scipy; run through `item_batch.py`.

Units: one unit is one pixel of the original picture. A master is `K` px a unit and exactly the original's frame, so places, cells and click areas do not change.
Pictures are float RGBA arrays (0..255, not premultiplied) unless a name says otherwise.
"""
from __future__ import annotations

import math

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy import optimize

from tools.steamwoven_ui.shared import fit, pngio
from tools.steamwoven_ui.schematics import schematic_core

K = 4                                   # master px a unit: the scale of an HD pack; a 4K screen shows 3.6
WORK = 8                                # px a unit of the cut-out before the one resampling to the master
CANVASES = ((1448, 1086), (1254, 1254), (1536, 1024), (1086, 1448), (1024, 1536))    # the sizes the generator returns for 4:3, 1:1, 3:2, 3:4, 2:3 (outbox records)
FILL, GRID_FILL = 0.86, 0.80            # the most of the picture's, or of a cell's, width or height an item takes; the rest is ground
GRIDS = ((2, 1), (2, 2), (3, 2))        # columns, rows of a sheet of several items
GRID_MAX_SIDE, GRID_MIN_SCALE = 56, 6   # the largest side in units, and the least source px a unit, of an item on such a sheet (item_study.py, the recipe page)
GRID_CANVAS = (1448, 1086)
KEYS = {"green": (0, 255, 0), "magenta": (255, 0, 255)}
KEY_CLASH = 0.015                       # share of an item's pixels that may lean towards its ground: the cut refuses more than 2 % as spill of the ground (`fit.SPILL_INTERIOR_MAX_SHARE`)
MAIL_SIGMA, MAIL_GREY, MAIL_FACTOR, MAIL_CONTRAST = 2.2, 26, 2.5, 1.6
MAIL_BUSY = 0.30                        # mean step of a pixel from the light round it, share of that light: rings, not a smooth plate
MAIL_SHINE, MAIL_GAIN = 1.6, 0.7        # the most a glint's place may be lightened, and the share of the missing light that is given (all of it turns the brightest strokes white): `raise_glints`
MAIL_HOLE = 100                         # master px: `without_holes`
TINT_FREE = 4.0                         # levels: `without_new_tints`
NEUTRAL = 6                             # levels: an original palette without colour stays without
LIGHT_FROM, LIGHT_CAP = 150, 70         # levels of light: `lift_lights`
CAST_GROUND, CAST_EDGE = 90, 4          # levels from the ground's colour that are surely the item; source px of its edge that `without_cast` leaves alone
SPILL_INSIDE = " pixels behind the edge are key-coloured"   # `fit.spill_failures`
FRINGE = 3                              # master px of the edge that may carry a fringe
TINT_MORE = 0.03                        # more of the item than of the original may lean towards the ground's colour
LUM = np.array([0.299, 0.587, 0.114])
FOREIGN_SHARE = 0.35                    # of a loose part may lie outside its cell; more is two items that touch, and the sheet is refused
MIN_PART = 0.25                         # square units: a smaller loose part is a speck
MAX_SCALE, MAX_STRETCH, MAX_SHIFT = 0.15, 0.06, 0.15    # what the fit may undo: size, difference of the two directions, shift (share of the longer side)
SEAT_EDGE, SEAT_MOST, SEAT_BAND = 0.2, 5.0, 12.0          # units: the gap `seat` leaves at the frame, the largest overhang it takes back at one end, the stretch it is taken from
STRETCH_COST = 0.6                      # what one direction drawn larger than the other costs the fit: a pixel step of the original is no reason to stretch the drawing
COLOUR_SIGMA, COLOUR_CAP = 1.5, 80.0    # units the original's colour is taken over at; levels it may move a place
RIM_WEIGHT = 0.05                       # of the original's one-unit dark rim in its colour
RECOLOUR_REACH, RECOLOUR_TONE = 2, 28.0 # units, levels: how a master pixel finds the original pixels whose palette change it takes
PINHOLE = 6                             # square units
SIGN_REACH, SIGN_ALIKE, SIGN_CHANGE = 3, 30, 45     # units, levels, levels: `hidden_signs`
STRAY, STRAY_MOST = 15, 10               # levels, pixels of a picture: `stray_green`
RECOLOUR_OUTLINE = 0.01                 # share of the pixels in which the outlines of the two pictures of a recolour may differ
LIMITS = {"misfit": 0.02, "outline_p95": 1.25, "clipped": 0.02, "colour": 5.0, "rim": 0.45, "detail": 1.2, "detail_busy": 0.75}     # from the pilot of 18 pictures (#6219)
BUSY = 12.0                             # fine detail of an enlarged original that is itself all contrast (old gears, a thin slanting blade)
VARIANT_WORSE = 4.0                     # dE a recoloured master may be farther from its original than the base master from its own
GOES_ON = 1.5                           # units: the master goes on where it reaches farther than this past the other size's outline
SIZE_LIMITS = {"cover": 0.97, "match": 0.80, "colour": 9.0, "outline_p95": 1.5}


class ItemPictureError(Exception):
    pass


def rgba(picture: Image.Image) -> np.ndarray:
    return np.asarray(picture.convert("RGBA"), float)


def image(a: np.ndarray) -> Image.Image:
    return Image.fromarray(np.clip(np.rint(a), 0, 255).astype(np.uint8), "RGBA")


def lab(rgb: np.ndarray) -> np.ndarray:
    v = np.clip(rgb, 0, 255) / 255
    v = np.where(v <= 0.04045, v / 12.92, ((v + 0.055) / 1.055) ** 2.4)
    xyz = v @ np.array([[0.4124, 0.2126, 0.0193], [0.3576, 0.7152, 0.1192], [0.1805, 0.0722, 0.9505]]) / np.array([0.9505, 1.0, 1.089])
    f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)


def premultiplied(a: np.ndarray) -> np.ndarray:
    out = a.copy()
    out[..., :3] *= a[..., 3:] / 255
    return out


def straight(a: np.ndarray) -> np.ndarray:
    alpha = a[..., 3:] / 255
    out = a.copy()
    out[..., :3] = np.where(alpha > 1e-3, a[..., :3] / np.maximum(alpha, 1e-3), 0)
    return out


def boxed(a: np.ndarray, factor: int) -> np.ndarray:
    """Area average of whole blocks, premultiplied inside."""
    p = premultiplied(a)
    h, w = a.shape[0] // factor, a.shape[1] // factor
    return straight(p[:h * factor, :w * factor].reshape(h, factor, w, factor, 4).mean((1, 3)))


def enlarged(a: np.ndarray, factor: int) -> np.ndarray:
    """A smooth enlargement (Catmull-Rom family, premultiplied): the measure a new drawing must beat in fine detail."""
    p = premultiplied(a).astype(np.float32)
    size = (a.shape[1] * factor, a.shape[0] * factor)
    return np.clip(straight(np.stack([np.asarray(Image.fromarray(p[..., c], "F").resize(size, Image.BICUBIC), float) for c in range(4)], -1)), 0, 255)


# --- the layout of a sheet ----------------------------------------------------------------------------------------------------------------

def lean(rgb: np.ndarray, key: tuple[int, int, int]) -> np.ndarray:
    strong, weak = [c for c in range(3) if key[c]], [c for c in range(3) if not key[c]]
    return rgb[..., strong].min(-1) - rgb[..., weak].max(-1)


def key_clash(original: np.ndarray) -> dict[str, float]:
    """Per ground colour the share of the item's pixels that lean towards it by more than the cut calls clean (`fit.KEY_TINT_MAX`)."""
    solid = original[original[..., 3] > 127][:, :3]
    return {name: float((lean(solid, key) > fit.KEY_TINT_MAX).mean()) if len(solid) else 0.0 for name, key in KEYS.items()}


def choose_ground(original: np.ndarray) -> tuple[str, float]:
    """The item's ground and the share of the item that leans towards it: green (copper, leather and rust read as spill of magenta), magenta for what is green itself."""
    clash = key_clash(original)
    key = "green" if clash["green"] <= KEY_CLASH else min(KEYS, key=lambda name: (clash[name], name != "green"))
    return key, clash[key]


def best_scale(size: tuple[int, int], canvas: tuple[int, int], grid: tuple[int, int] = (1, 1)) -> float:
    fill = FILL if grid == (1, 1) else GRID_FILL
    return min(fill * canvas[0] / grid[0] / size[0], fill * canvas[1] / grid[1] / size[1])


def grid_for(size: tuple[int, int]) -> tuple[int, int] | None:
    """The fullest grid in which an item of this size still gets `GRID_MIN_SCALE` px a unit; None when it needs a picture of its own."""
    fits = [g for g in GRIDS if max(size) <= GRID_MAX_SIDE and best_scale(size, GRID_CANVAS, g) >= GRID_MIN_SCALE]
    return max(fits, key=lambda g: g[0] * g[1]) if fits else None


def place(sizes: list[tuple[int, int]], grid: tuple[int, int], canvas: tuple[int, int]) -> list[dict]:
    """Each item centred in its cell at a whole number of px a unit: `cell` and `box` (x, y, w, h in canvas px) and `scale`."""
    out = []
    cw, ch = canvas[0] / grid[0], canvas[1] / grid[1]
    for n, size in enumerate(sizes):
        scale = max(int(best_scale(size, canvas, grid)), 1)
        x, y = (n % grid[0]) * cw, (n // grid[0]) * ch
        w, h = size[0] * scale, size[1] * scale
        out.append({"cell": [round(x), round(y), round(cw), round(ch)], "box": [round(x + (cw - w) / 2), round(y + (ch - h) / 2), w, h], "scale": scale})
    return out


def compose_sheet(originals: list[np.ndarray], places: list[dict], key: str, canvas: tuple[int, int], soft: bool = False) -> Image.Image:
    """The shape reference: the originals enlarged by whole pixels at their places on the flat ground; `soft` enlarges them smoothly instead, to show the parts."""
    out = Image.new("RGB", canvas, KEYS[key])
    for original, at in zip(originals, places):
        x, y, w, h = at["box"]
        big = image(original).convert("RGBa").resize((w, h), Image.BICUBIC).convert("RGBA") if soft else image(original).resize((w, h), Image.NEAREST)
        out.paste(big, (x, y), big)
    return out


# --- cut ----------------------------------------------------------------------------------------------------------------------------------

def cut_apart(sheet: Image.Image, places: list[dict], canvas: tuple[int, int]) -> list[Image.Image]:
    """One picture of the whole canvas per item, everything that is not this item painted over with the ground. A loose part belongs to the cell that holds most of it; a
    part that lies in two cells, or a cell without any, refuses the sheet."""
    rgb = np.asarray(sheet.convert("RGB"), float)
    h, w = rgb.shape[:2]
    if abs(w / h / (canvas[0] / canvas[1]) - 1) > schematic_core.ASPECT_TOLERANCE:
        raise ItemPictureError(f"the picture is {w}x{h}, not the asked {canvas[0]}:{canvas[1]}")
    border = np.concatenate([rgb[0], rgb[-1], rgb[:, 0], rgb[:, -1]])
    ground = np.median(border, 0)
    art = np.linalg.norm(rgb - ground, axis=-1) > fit.KEY_SPREAD_MAX
    zoom = (w / canvas[0], h / canvas[1])
    owner = np.zeros((h, w), int)
    for n, at in enumerate(places, 1):
        x, y, cw, ch = at["cell"]
        owner[round(y * zoom[1]):round((y + ch) * zoom[1]), round(x * zoom[0]):round((x + cw) * zoom[0])] = n
    labels, count = ndi.label(art, np.ones((3, 3)))
    votes = np.zeros((count + 1, len(places) + 1))
    np.add.at(votes, (labels.ravel(), owner.ravel()), 1)
    size = votes.sum(1)
    speck = MIN_PART * min(at["scale"] for at in places) ** 2 * zoom[0] * zoom[1]
    belongs = votes.argmax(1)
    for part in range(1, count + 1):
        if size[part] >= speck and votes[part].max() < (1 - FOREIGN_SHARE) * size[part]:
            cells = [int(c) for c in np.flatnonzero(votes[part] > FOREIGN_SHARE * size[part])]
            raise ItemPictureError(f"one part of the drawing lies in cells {cells}: the items touch or lie across the grid")
    belongs[0] = 0
    out = []
    for n in range(1, len(places) + 1):
        mine = (belongs == n)[labels] & art
        if mine.sum() < speck:
            raise ItemPictureError(f"cell {n} of the sheet is empty")
        others = ndi.binary_dilation(art & ~mine, np.ones((3, 3)), iterations=3) & ~ndi.binary_dilation(mine, np.ones((3, 3)), iterations=3)
        alone = np.where(others[..., None], ground, rgb)
        out.append(Image.fromarray(alone.astype(np.uint8), "RGB"))
    return out


def cut_out(picture: Image.Image, at: dict, size: tuple[int, int], canvas: tuple[int, int]) -> tuple[np.ndarray, tuple[int, int], int, dict]:
    """(cut-out, margin in units, px a unit, report): the item with its soft edge and without the ground's colour, at the scale `WORK` (`K` for a very large one)."""
    w, h = size
    zoom = picture.width / canvas[0]
    scale = at["scale"] * zoom
    margin = max(math.ceil(0.18 * max(w, h)), 4)
    work = WORK if (w + 2 * margin) * (h + 2 * margin) * WORK * WORK <= 1_600_000 else K
    x, y = at["box"][0] * zoom - margin * scale, at["box"][1] * zoom - margin * scale
    cw, ch = round((w + 2 * margin) * scale), round((h + 2 * margin) * scale)
    pad = max(0, math.ceil(max(-x, -y, x + cw - picture.width, y + ch - picture.height))) + 2
    ground = tuple(int(v) for v in np.median(np.concatenate([np.asarray(picture)[0], np.asarray(picture)[-1]]), 0))
    room = Image.new("RGB", (picture.width + 2 * pad, picture.height + 2 * pad), ground)
    room.paste(picture, (pad, pad))
    left, top = round(x) + pad, round(y) + pad
    room = room.crop((left, top, left + cw, top + ch)).convert("RGBA")
    source = pngio.Image(cw, ch, bytearray(room.tobytes()), False)
    want = ((w + 2 * margin) * work, (h + 2 * margin) * work)
    key = "#%02X%02X%02X" % ground
    try:
        source, pockets = schematic_core.clear_pockets(source, key)
        master, report = fit.fit_image(source, want, crop=(0, 0, cw, ch), key=key, remove_spill=True)
    except (fit.FitError, schematic_core.InputError) as error:
        raise ItemPictureError(str(error)) from error
    failures = fit.gates(report, want)
    if pockets["left"]:
        failures.append(f"{pockets['left']} source pixels of a key-coloured area are left in the item: it needs the other ground colour")
    return np.frombuffer(bytes(master.data), np.uint8).reshape(want[1], want[0], 4).astype(float), (margin, margin), work, {"gates": failures, "source_scale": round(scale, 2), "pockets": pockets}


def key_tint(picture: np.ndarray, key: str) -> float:
    """The share of the solid pixels that lean towards the ground's colour."""
    solid = picture[picture[..., 3] > 250][:, :3]
    return float((lean(solid, KEYS[key]) > fit.KEY_TINT_MAX).mean()) if len(solid) else 0.0


# --- fit ----------------------------------------------------------------------------------------------------------------------------------

def without_cast(picture: Image.Image, key: str) -> tuple[Image.Image, float]:
    """(picture, share of the item that changed): the painter gives dark steel a cast of the ground. Well inside the item no colour may lean to the ground more than a neutral
    one; `match_colour` then gives the original's colour back. The edge is left to the fit tool."""
    a = np.asarray(picture.convert("RGB")).astype(float)
    inside = ndi.binary_erosion(np.abs(a - KEYS[key]).max(-1) > CAST_GROUND, iterations=CAST_EDGE)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    out = a.copy()
    if key == "green":
        out[..., 1] = np.minimum(g, np.maximum(r, (r + b) / 2))
    else:
        over = np.maximum(np.minimum(r, b) - g, 0)
        out[..., 0], out[..., 2] = r - over, b - over
    out[~inside] = a[~inside]
    changed = np.abs(out - a).max(-1) > 2
    return Image.fromarray(out.round().astype(np.uint8)), float(changed.sum() / max(inside.sum(), 1))


def without_fringe(master: np.ndarray) -> np.ndarray:
    """No fringe of the ground's colour, or of its opposite where the cut took too much of it: a pixel of the edge leans to green or violet no more than the item just behind it."""
    solid = master[..., 3] > 0
    behind = ndi.binary_erosion(solid, iterations=FRINGE)
    if not behind.any():
        return master
    near = ndi.distance_transform_edt(~behind, return_distances=False, return_indices=True)
    out, edge = master.copy(), solid & ~behind
    for key in (*KEYS.values(), (0, 255, 255)):                   # and none of cyan: what is left of green on dark steel
        own = lean(out[..., :3], key)
        over = np.where(edge, np.maximum(own - np.maximum(own[tuple(near)], 0), 0), 0)
        for channel in (c for c in range(3) if key[c]):
            out[..., channel] -= over
    return out


def _sample(source: np.ndarray, step: float, params, shape: tuple[int, int], out_step: float, over=((0.0, 0.0), (0.0, 0.0))) -> np.ndarray:
    """The premultiplied `source` (its px a unit `step`) drawn into a frame of `shape` px at `out_step` px a unit: (sx, sy) scale and (tx, ty) move the drawing, in units,
    about the frame's origin; `over`: see `seat`."""
    sx, sy, tx, ty = params
    yy = (drawn_in((np.arange(shape[0]) + 0.5) / out_step, shape[0] / out_step, over[1]) - ty) / sy * step - 0.5
    xx = (drawn_in((np.arange(shape[1]) + 0.5) / out_step, shape[1] / out_step, over[0]) - tx) / sx * step - 0.5
    grid = np.meshgrid(yy, xx, indexing="ij")
    return np.stack([ndi.map_coordinates(source[..., c], grid, order=1, mode="constant") for c in range(source.shape[-1])], -1)


def _extent(alpha: np.ndarray, step: float) -> tuple[float, float, float, float]:
    rows, cols = np.flatnonzero((alpha > 127).any(1)), np.flatnonzero((alpha > 127).any(0))
    if not len(rows):
        raise ItemPictureError("the cut-out is empty")
    return cols[0] / step, rows[0] / step, (cols[-1] + 1) / step, (rows[-1] + 1) / step


def register(cut: np.ndarray, work: int, margin: tuple[int, int], original: np.ndarray) -> tuple[np.ndarray, dict]:
    """The four numbers that lay the cut-out over the original (outline first, then light and dark), and how far that is from the asked place."""
    h, w = original.shape[:2]
    small = premultiplied(boxed(cut, work // 2))            # 2 px a unit
    small = np.dstack([small[..., 3] / 255, small[..., :3] @ LUM / 255])
    fine = premultiplied(original).repeat(2, 0).repeat(2, 1)
    target = np.dstack([fine[..., 3] / 255, fine[..., :3] @ LUM / 255])
    target = ndi.gaussian_filter(target, (0.8, 0.8, 0))
    pad = 6                                                 # what sticks out of the frame counts against the fit
    target = np.pad(target, ((pad, pad), (pad, pad), (0, 0)))
    weight = np.pad(material(original).repeat(2, 0).repeat(2, 1), pad)      # light and dark are compared inside the dark rim: it is no shape
    weight /= weight.sum()
    light = target[..., 1] - (target[..., 1] * weight).sum()

    def cost(params):
        sx, sy, tx, ty = params
        if not (0.5 < sx < 2 and 0.5 < sy < 2):
            return 10.0
        drawn = _sample(small, 2, (sx, sy, tx + pad / 2, ty + pad / 2), target.shape[:2], 2)
        drawn = ndi.gaussian_filter(drawn, (0.8, 0.8, 0))
        union = np.maximum(drawn[..., 0], target[..., 0]).sum()
        overlap = np.minimum(drawn[..., 0], target[..., 0]).sum() / max(union, 1e-6)
        lum = drawn[..., 1] - (drawn[..., 1] * weight).sum()
        alike = (lum * light * weight).sum() / max(np.sqrt((lum ** 2 * weight).sum() * (light ** 2 * weight).sum()), 1e-9)
        return STRETCH_COST * abs(math.log(sx / sy)) - overlap - 0.15 * float(alike)

    asked = (1.0, 1.0, -float(margin[0]), -float(margin[1]))
    x0, y0, x1, y1 = _extent(cut[..., 3], work)
    ox0, oy0, ox1, oy1 = _extent(original[..., 3], 1)
    sx, sy = (ox1 - ox0) / (x1 - x0), (oy1 - oy0) / (y1 - y0)
    boxes = (sx, sy, ox0 - x0 * sx, oy0 - y0 * sy)
    spread = np.array([0.03, 0.03, 1.0, 1.0])
    found = []
    for start in (asked, boxes):
        simplex = np.vstack([start, *(np.array(start) + spread * np.eye(4)[i] for i in range(4))])
        found.append(optimize.minimize(cost, start, method="Nelder-Mead", options={"initial_simplex": simplex, "xatol": 0.003, "fatol": 1e-5, "maxiter": 160}))
    best = min(found, key=lambda r: r.fun)
    sx, sy, tx, ty = (float(v) for v in best.x)
    centre = ((w / 2 - tx) / sx - margin[0] - w / 2, (h / 2 - ty) / sy - margin[1] - h / 2)     # where the frame's middle lay in the drawing
    failures = []
    if max(abs(sx - 1), abs(sy - 1)) > MAX_SCALE:
        failures.append(f"drawn {1 / sx:.2f} x {1 / sy:.2f} times the asked size (limit {MAX_SCALE:.0%})")
    stretch = MAX_STRETCH + 1.5 / min(w, h)                 # the original's own size is only known to about a unit and a half
    if abs(sx / sy - 1) > stretch:
        failures.append(f"drawn with other proportions: {sx / sy:.3f} (limit {stretch:.0%})")
    if max(map(abs, centre)) > MAX_SHIFT * max(w, h):
        failures.append(f"drawn {centre[0]:.1f}, {centre[1]:.1f} units off its place")
    return best.x, {"scale": [round(sx, 4), round(sy, 4)], "drawn_off": [round(v, 2) for v in centre], "gates": failures}


def seat(cut: np.ndarray, work: int, params, size: tuple[int, int]) -> list[tuple[float, float]]:
    """How far the fitted drawing sticks out of the frame, in units: (left, right) and (top, bottom). The outline of the game's picture is its dark rim, so the fit lets a painted
    point or knob run over the edge by about its width and the frame would cut it off straight. More than SEAT_MOST is no such rim and stays cut."""
    x0, y0, x1, y1 = _extent(cut[..., 3], work)
    sx, sy, tx, ty = params
    over = []
    for low, high, length in ((x0 * sx + tx, x1 * sx + tx, size[0]), (y0 * sy + ty, y1 * sy + ty, size[1])):
        ends = (SEAT_EDGE - low, high - (length - SEAT_EDGE))
        over.append(tuple(end if 0 < end <= SEAT_MOST else 0.0 for end in ends))
    return over


def drawn_in(at: np.ndarray, length: float, over: tuple[float, float]) -> np.ndarray:
    """The places `at` (units) of a frame's side, moved so that what sticks out by `over` comes inside: only the last SEAT_BAND units (at most a third) at that end are drawn
    together, the rest stays where the fit put it."""
    band = min(SEAT_BAND, length / 3)
    near = np.clip(1 - (at - SEAT_EDGE) / band, 0, None) ** 2 * over[0]
    far = np.clip(1 - (length - SEAT_EDGE - at) / band, 0, None) ** 2 * over[1]
    return at - near + far


def warp(cut: np.ndarray, work: int, params, size: tuple[int, int], over=((0.0, 0.0), (0.0, 0.0))) -> tuple[np.ndarray, float]:
    """The fitted drawing in the original's frame at `K` px a unit (sampled at twice that, then averaged), and the share of it that lies outside the frame."""
    w, h = size
    p = premultiplied(cut)
    fine = _sample(p, work, params, (h * K * 2, w * K * 2), K * 2, over)
    fine = fine.reshape(h * K, 2, w * K, 2, 4).mean((1, 3))
    sx, sy = params[:2]
    total = p[..., 3].sum() / work ** 2 * sx * sy
    out = np.clip(straight(fine), 0, 255)
    out[out[..., 3] < 3] = 0
    out[out[..., 3] > 252, 3] = 255
    return out, max(0.0, float(1 - out[..., 3].sum() / K ** 2 / max(total, 1e-6)))


def _drawn_in_share(cut: np.ndarray, work: int, params, size: tuple[int, int], over) -> float:
    """The share of the drawing that lies outside the frame but within the ends `over` draws in: it is not lost."""
    sx, sy, tx, ty = params
    solid = premultiplied(cut)[..., 3]
    xs = (np.arange(solid.shape[1]) + 0.5) / work * sx + tx
    ys = (np.arange(solid.shape[0]) + 0.5) / work * sy + ty
    inside = lambda at, length, ends: (at >= -ends[0]) & (at <= length + ends[1])     # noqa: E731
    wide = np.outer(inside(ys, size[1], over[1]), inside(xs, size[0], over[0]))
    frame = np.outer(inside(ys, size[1], (0, 0)), inside(xs, size[0], (0, 0)))
    return float(solid[wide & ~frame].sum() / max(solid.sum(), 1e-6))


# --- colour -------------------------------------------------------------------------------------------------------------------------------

def _spread(rgb: np.ndarray, weight: np.ndarray, sigma: float) -> np.ndarray:
    """The weighted mean colour round each place; a place out of reach takes the nearest one that has it."""
    total = ndi.gaussian_filter(weight, sigma)
    mean = np.stack([ndi.gaussian_filter(rgb[..., c] * weight, sigma) for c in range(3)], -1) / np.maximum(total, 1e-9)[..., None]
    known = total > 1e-4
    if not known.any():
        raise ItemPictureError("no pixel to take a colour from")
    at = ndi.distance_transform_edt(~known, return_distances=False, return_indices=True)
    return mean[tuple(at)]


def material(original: np.ndarray) -> np.ndarray:
    """The weight of each original pixel in its colour: the dark one-unit rim (the original's edge pixels, mixed with black) hardly counts."""
    solid = original[..., 3] > 127
    inner = ndi.binary_erosion(solid, np.ones((3, 3)))
    return np.where(inner, 1.0, np.where(solid, RIM_WEIGHT, 0.0))


def match_colour(master: np.ndarray, original: np.ndarray) -> tuple[np.ndarray, dict]:
    """The original's colour over about `COLOUR_SIGMA` units, the drawing's own detail: one smooth shift, capped. Never pixel by pixel (look rule L1)."""
    small = boxed(master, K)
    weight = material(original) * (small[..., 3] / 255)
    if weight.sum() < 1:
        raise ItemPictureError("the drawing does not lie on the original")
    shift = _spread(original[..., :3], weight, COLOUR_SIGMA) - _spread(small[..., :3], weight, COLOUR_SIGMA)
    capped = np.clip(shift, -COLOUR_CAP, COLOUR_CAP)
    big = np.stack([ndi.zoom(capped[..., c], K, order=1, grid_mode=True, mode="nearest") for c in range(3)], -1)
    out = master.copy()
    out[..., :3] = np.where(master[..., 3:] > 0, np.clip(master[..., :3] + big, 0, 255), 0)
    solid = weight > 0.2
    return out, {"shift_mean": [round(float(v), 1) for v in shift[solid].mean(0)] if solid.any() else [0, 0, 0], "capped_share": round(float((np.abs(shift) > COLOUR_CAP).any(-1).mean()), 3)}


def mail_places(original: np.ndarray, small: np.ndarray) -> np.ndarray:
    """1 where the original shows rings (grey and restless), 0 on cloth, straps and smooth plates; `small` is the drawing at one pixel a unit."""
    weight = material(original) * (small[..., 3] / 255)
    chroma = original[..., :3].max(-1) - original[..., :3].min(-1)
    grey = ((chroma < MAIL_GREY) & (weight > 0)).astype(float)
    shine = original[..., :3] @ LUM
    near = lambda a: ndi.uniform_filter(a * grey, 5) / np.maximum(ndi.uniform_filter(grey, 5), 1e-6)
    busy = near(np.abs(shine - near(shine))) > MAIL_BUSY * np.maximum(near(shine), 8)
    return np.where((ndi.uniform_filter(grey, 3) > 0.6) & (ndi.uniform_filter(busy.astype(float), 5) > 0.5), 1.0, 0.0)


def match_mail(master: np.ndarray, original: np.ndarray) -> tuple[np.ndarray, dict]:
    """The colour of mail, whose original is pixel noise: its single glints say nothing about a place, so light is taken over `MAIL_SIGMA` units, and by a factor, which leaves the
    holes of the rings black (a sum lays a pale haze over them). Cloth and straps, where the original has colour, go by `match_colour`."""
    plain, report = match_colour(master, original)
    small = boxed(master, K)
    weight = material(original) * (small[..., 3] / 255)
    grey = mail_places(original, small)
    if (weight * grey).sum() < 1:
        return plain, report
    want, have = (_spread(p[..., :3], weight * grey, MAIL_SIGMA) for p in (original, small))
    light = np.maximum(want @ LUM, 1)[..., None]                               # the original's tint, without the drawing's own: iron has no blue next to a blue cloth
    factor = np.clip(light / np.maximum(have @ LUM, 1)[..., None], 1 / MAIL_FACTOR, MAIL_FACTOR) * want / light
    part = ndi.zoom(ndi.gaussian_filter(grey, 0.5), K, order=1, grid_mode=True, mode="nearest")[..., None]
    big = np.stack([ndi.zoom(factor[..., c], K, order=1, grid_mode=True, mode="nearest") for c in range(3)], -1)
    rings = (master[..., :3] @ LUM)[..., None] * big
    mean = _spread(rings, master[..., 3] / 255, MAIL_SIGMA * K)
    rings = np.clip(mean + (rings - mean) * MAIL_CONTRAST, 0, 255)          # small rings are greyer than the original's large glints
    out = plain.copy()
    out[..., :3] = np.where(master[..., 3:] > 0, np.clip(plain[..., :3] * (1 - part) + rings * part, 0, 255), 0)
    return out, report


def raise_glints(master: np.ndarray, original: np.ndarray) -> np.ndarray:
    """Mail with the original's spread of light at the size of the game (one unit): drawn rings are smaller than its glints, and their average is dull. Every unit
    is multiplied by what brings the light units of the drawing towards the light units of the original of the same rank, so holes stay black and no place gets a
    haze. Nothing gets darker; cloth and straps, coloured in the drawing or in the original, stay."""
    small = boxed(master, K)
    coloured = lambda a: a[..., :3].max(-1) - a[..., :3].min(-1) >= MAIL_GREY
    chosen = (mail_places(original, small) > 0) & ~coloured(small) & ~coloured(original)
    if chosen.sum() < 50:
        return master
    have, want = small[..., :3] @ LUM, original[..., :3] @ LUM
    ranks = np.linspace(0, 100, 101)
    there, goal = np.percentile(have[chosen], ranks), np.percentile(want[chosen], ranks)
    factor = np.where(chosen, np.interp(have, there, goal) / np.maximum(have, 1), 1.0)
    factor = 1 + (np.clip(factor, 1.0, MAIL_SHINE) - 1) * MAIL_GAIN
    soft = lambda a: ndi.zoom(a, K, order=1, grid_mode=True, mode="nearest")
    big = (1 + (soft(factor) - 1) * np.clip(2 * soft(chosen.astype(float)) - 1, 0, 1))[..., None]      # runs out to nothing at the border of a strap
    out = master.copy()
    out[..., :3] = np.clip(master[..., :3] * big, 0, 255)
    return out


def without_holes(master: np.ndarray, original: np.ndarray) -> np.ndarray:
    """Mail without see-through specks between its rings: enclosed holes smaller than `MAIL_HOLE` px become the dark behind them. An opening of the
    original (an open net, a loop of a strap) stays."""
    solid = master[..., 3] > 127
    parts, number = ndi.label(~solid)
    if not number:
        return master
    sizes = ndi.sum(~solid, parts, range(number + 1))
    rim = set(np.unique(np.concatenate([parts[0], parts[-1], parts[:, 0], parts[:, -1]])).tolist())
    drawn = (original[..., 3] > 127).repeat(K, 0).repeat(K, 1)
    closed = ndi.mean(drawn, parts, range(number + 1))                         # how much of the hole is solid in the original
    small = np.array([0 < n and sizes[n] < MAIL_HOLE and closed[n] > 0.5 and n not in rim for n in range(number + 1)])[parts]
    near = ndi.binary_dilation(small, iterations=2) & ~ndi.binary_dilation(~solid & ~small, iterations=2)
    back = master.copy()
    alpha = master[..., 3:] / 255
    back[..., :3] = master[..., :3] * alpha + np.array([10, 10, 10]) * (1 - alpha)
    back[..., 3] = 255
    return np.where(near[..., None], back, master)


def without_new_tints(master: np.ndarray, original: np.ndarray) -> np.ndarray:
    """No green, cyan or violet that the original does not show within two units of the place: the shift of `match_colour` carries a neighbour's colour over a border."""
    out = master.copy()
    solid = original[..., 3] > 127
    for key in (*KEYS.values(), (0, 255, 255)):
        most = ndi.maximum_filter(np.where(solid, lean(original[..., :3], key), -255), 5)
        limit = ndi.zoom(np.maximum(most, 0) + TINT_FREE, K, order=1, grid_mode=True, mode="nearest")
        over = np.where(master[..., 3] > 0, np.maximum(lean(out[..., :3], key) - limit, 0), 0)
        for channel in (c for c in range(3) if key[c]):
            out[..., channel] -= over
    return out


def lift_lights(master: np.ndarray, original: np.ndarray) -> np.ndarray:
    """The brightest places of the original as bright in the drawing: only lighter, only there, softly over about one unit."""
    weight = material(original) * (boxed(master, K)[..., 3] / 255)
    if weight.sum() < 1:
        return master
    small = boxed(master, K)
    want, have = (_spread(np.repeat((p[..., :3] @ LUM)[..., None], 3, -1), weight, 0.6)[..., 0] for p in (original, small))
    lift = np.clip(want - have, 0, LIGHT_CAP) * np.clip((want - LIGHT_FROM) / 40, 0, 1)
    big = ndi.zoom(lift, K, order=1, grid_mode=True, mode="nearest")
    out = master.copy()
    out[..., :3] = np.where(master[..., 3:] > 0, np.clip(master[..., :3] + big[..., None], 0, 255), 0)
    return out


def colour_distance(master: np.ndarray, original: np.ndarray) -> float:
    """Mean CIE76 of the two pictures over about 1.5 units, the rim left out."""
    small = boxed(master, K)
    weight = material(original) * (small[..., 3] / 255)
    solid = weight > 0.5 if (weight > 0.5).any() else weight > 0
    if not solid.any():
        return float("inf")
    a, b = (lab(_spread(p[..., :3], weight, 1.5)) for p in (small, original))
    return float(np.linalg.norm(a - b, axis=-1)[solid].mean())


# --- checks -------------------------------------------------------------------------------------------------------------------------------

def _contour(mask: np.ndarray) -> np.ndarray:
    padded = np.pad(mask, 1)
    return (padded & ~ndi.binary_erosion(padded, np.ones((3, 3))))[1:-1, 1:-1]


def without_pinholes(mask: np.ndarray, step: int) -> np.ndarray:
    """Holes under `PINHOLE` square units closed: loose pixels of the original's mail and lace are no openings. What reaches the edge of the frame lies outside
    the item (the corner beside a round shoulder) and stays open."""
    holes, _ = ndi.label(~mask)
    size = np.bincount(holes.ravel())
    size[0] = PINHOLE * step ** 2
    size[np.unique(np.concatenate([holes[0], holes[-1], holes[:, 0], holes[:, -1]]))] = PINHOLE * step ** 2
    return mask | (size < PINHOLE * step ** 2)[holes]


def outline_distance(alpha: np.ndarray, solid: np.ndarray) -> float:
    """95th percentile, in units and both ways, of the distance between the two outlines (alpha at `K` px a unit, the original's mask at 1)."""
    a, b = alpha > 127, solid
    if not a.any() or not b.any():
        return float("inf")
    big = lambda mask: mask.repeat(K, 0).repeat(K, 1)
    all_a, all_b = _contour(a), _contour(big(b))                # measured from the outlines without pinholes to any outline of the other: a slit may break into pinholes there
    both = np.concatenate([ndi.distance_transform_edt(~all_b)[_contour(without_pinholes(a, K))], ndi.distance_transform_edt(~all_a)[_contour(big(without_pinholes(b, 1)))]])
    return float(np.percentile(both, 95)) / K


def detail(master: np.ndarray, of: np.ndarray | None = None) -> float:
    """Fine detail in levels: the spread of the luminance about its 7 x 7 mean, inside the item."""
    alpha = (master if of is None else of)[..., 3]
    inner = ndi.binary_erosion(alpha > 250, np.ones((3, 3)), iterations=4)
    if inner.sum() < 60:
        inner = ndi.binary_erosion(alpha > 250, np.ones((3, 3)), iterations=1)
    if not inner.any():
        return 0.0
    lum = premultiplied(master)[..., :3] @ LUM
    return float((lum - ndi.uniform_filter(lum, 7))[inner].std())


def rim_ratio(alpha: np.ndarray, rgb: np.ndarray, step: int) -> float:
    """Luminance of the outermost unit against the second and third: far under 1 is a black line round the item."""
    solid = np.pad(alpha > 200, 1)
    depth = ndi.distance_transform_edt(solid)[1:-1, 1:-1] / step
    lum = rgb @ LUM
    outer, inner = (depth > 0) & (depth <= 1), (depth > 1) & (depth <= 3)
    if not outer.any() or not inner.any():
        return 1.0
    return float((np.median(lum[outer]) + 8) / (np.median(lum[inner]) + 8))


def check(master: np.ndarray, original: np.ndarray, clipped: float = 0.0) -> dict:
    """The numbers of a master beside its original and the failed checks."""
    solid = original[..., 3] > 127
    small = boxed(master, K)[..., 3] > 127
    wide = ndi.binary_dilation(solid, np.ones((3, 3)))
    core = ndi.binary_erosion(np.pad(solid, 1), np.ones((3, 3)))[1:-1, 1:-1]
    fine = detail(master)
    base = detail(enlarged(original, K), master)
    numbers = {"overlap": round(float((small & solid).sum() / max((small | solid).sum(), 1)), 3),
               "misfit": round(float(((small & ~wide).sum() + (core & ~small).sum()) / solid.sum()), 4),
               "outline_p95": round(outline_distance(master[..., 3], solid), 2), "clipped": round(clipped, 4),
               "colour": round(colour_distance(master, original), 1),
               "rim": round(rim_ratio(master[..., 3], master[..., :3], K), 2), "rim_original": round(rim_ratio(original[..., 3], original[..., :3], 1), 2),
               "detail": round(fine, 2), "detail_original": round(base, 2), "detail_ratio": round(fine / max(base, 0.5), 2)}
    failures = []
    say = {"misfit": "of the shape lies more than one unit off the original's", "clipped": "of the drawing is cut off by the frame"}
    for name, text in say.items():
        if numbers[name] > LIMITS[name]:
            failures.append(f"{numbers[name]:.1%} {text} (limit {LIMITS[name]:.0%})")
    if numbers["outline_p95"] > LIMITS["outline_p95"]:
        failures.append(f"outline {numbers['outline_p95']} units off at the 95th percentile (limit {LIMITS['outline_p95']})")
    if numbers["colour"] > LIMITS["colour"]:
        failures.append(f"colour dE {numbers['colour']} from the original (limit {LIMITS['colour']})")
    if numbers["rim"] < LIMITS["rim"]:
        failures.append(f"a dark line round the item: the edge has {numbers['rim']} of the light beside it (at least {LIMITS['rim']})")
    if numbers["detail_ratio"] < LIMITS["detail_busy" if numbers["detail_original"] > BUSY else "detail"]:
        failures.append(f"smooth: fine detail {numbers['detail']} against {numbers['detail_original']} of the enlarged original")
    return {"numbers": numbers, "gates": failures}


def make_master(picture: Image.Image, at: dict, original: np.ndarray, canvas: tuple[int, int], key: str = "green",
                inside: bool = False) -> tuple[np.ndarray, dict]:
    """Cut, fit, colour and check one item of a sheet (`picture` from `cut_apart`); `inside`: see `seat`."""
    size = (original.shape[1], original.shape[0])
    cut, margin, work, report = cut_out(picture, at, size, canvas)
    tint, own = key_tint(cut, key), key_tint(original, key)
    if tint > own + TINT_MORE or (own <= KEY_CLASH and any(SPILL_INSIDE in f for f in report["gates"])):    # an item of the ground's colour keeps it
        clean, cast = without_cast(picture, key)
        cut, margin, work, report = cut_out(clean, at, size, canvas)
        tint, report["cast"] = key_tint(cut, key), round(cast, 3)
    if tint > own + TINT_MORE:
        report["gates"].append(f"{tint:.1%} of the item leans to the {key} ground, {own:.1%} of the original does: the ground's colour got into the painting")
    if own > KEY_CLASH:                                     # dark mail and steel lean a few levels to green or violet by themselves: judged against the original above
        report["gates"] = [f for f in report["gates"] if SPILL_INSIDE not in f]
    params, placed = register(cut, work, margin, original)
    drawn = {}
    if inside:
        over = seat(cut, work, params, size)
        drawn = {"drawn_in": [round(float(end), 2) for side in over for end in side]}      # units at the left, right, top and bottom end
        master, _ = warp(cut, work, params, size, over)
        clipped = max(0.0, warp(cut, work, params, size)[1] - _drawn_in_share(cut, work, params, size, over))
    else:
        master, clipped = warp(cut, work, params, size)
    if at.get("mail"):                                             # set by item_batch from the list `mail` of words.json
        master, colour = match_mail(master, original)
        master = raise_glints(without_holes(without_fringe(master), original), original)
    else:
        master, colour = match_colour(master, original)
        master = lift_lights(without_fringe(master), original)
    master = without_new_tints(master, original)
    result = check(master, original, clipped)
    return master, {**result["numbers"], **drawn, "fit": {k: v for k, v in placed.items() if k != "gates"}, "colour_shift": colour, "source_scale": report["source_scale"], "cast": report.get("cast", 0.0),
                    "failures": report["gates"] + placed["gates"] + result["gates"]}


# --- one master, several pictures -----------------------------------------------------------------------------------------------------------

def hidden_signs(base: np.ndarray, change: np.ndarray, solid: np.ndarray) -> np.ndarray:
    """The original pixels that only the other palette shows: their change is not that of the pixels round them that look alike in the base (the signs on the blade of the
    enchanted sword, black in one palette and red in another)."""
    r = SIGN_REACH
    pad = ((r, r), (r, r), (0, 0))
    colours, changes, there = np.pad(base[..., :3], pad), np.pad(change, pad), np.pad(solid, r)
    window = [(dy, dx) for dy in range(-r, r + 1) for dx in range(-r, r + 1) if dy or dx]
    h, w = solid.shape
    cut = lambda a, dy, dx: a[r + dy:r + dy + h, r + dx:r + dx + w]
    alike = np.stack([cut(there, *at) & (np.abs(cut(colours, *at) - base[..., :3]).max(-1) <= SIGN_ALIKE) for at in window])
    other = np.stack([np.abs(cut(changes, *at) - change).max(-1) > SIGN_CHANGE for at in window])
    count = alike.sum(0)
    return solid & (count >= 4) & ((alike & other).sum(0) > count / 2)


def stray_green(base: np.ndarray, variant: np.ndarray) -> np.ndarray:
    """Palette slips of the original: a few lone green pixels in a variant whose base is not green there. Green that is drawn has neighbours, or there is more of it."""
    own = lean(variant[..., :3], KEYS["green"])
    green = (own > STRAY) & (own - lean(base[..., :3], KEYS["green"]) > STRAY)
    if green.sum() > STRAY_MOST:
        return np.zeros_like(green)
    parts, number = ndi.label(green, np.ones((3, 3)))
    return green & (ndi.sum(green, parts, range(number + 1))[parts] == 1)


def recolour(master: np.ndarray, base: np.ndarray, variant: np.ndarray, others: tuple = ()) -> np.ndarray:
    """The master in the colours of another palette. Each master pixel takes the change (variant minus base) of the original pixels round it, those of its own colour first,
    so the border between a part that changes and one that does not stays as sharp as in the master. `others`: the item's further palettes; a sign is found best in one of them."""
    if base.shape != variant.shape:
        raise ItemPictureError("the two pictures differ in size: no recolour")
    r = RECOLOUR_REACH
    solid, other = base[..., 3] > 127, variant[..., 3] > 127
    if (solid ^ other).sum() > RECOLOUR_OUTLINE * solid.sum():
        raise ItemPictureError("the two pictures do not have the same outline: no recolour")
    solid &= other                                                # a variant may be a file of its own with a few other edge pixels
    change = variant[..., :3] - base[..., :3]
    stray = stray_green(base, variant)
    sign = np.zeros_like(solid)
    for picture in (variant, *(o for o in others if o.shape == base.shape)):
        sign |= hidden_signs(base, picture[..., :3] - base[..., :3], solid) & ~stray_green(base, picture)
    h, w = solid.shape
    total, weights = np.zeros(master.shape[:2] + (3,)), np.zeros(master.shape[:2])
    yy, xx = np.mgrid[0:h * K, 0:w * K]
    uy, ux = yy // K, xx // K
    fy, fx = (yy + 0.5) / K, (xx + 0.5) / K
    own = np.pad(base[..., :3], ((r, r), (r, r), (0, 0)))
    moved = np.pad(change, ((r, r), (r, r), (0, 0)))
    there = np.pad(solid & ~sign & ~stray, r)
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            y, x = uy + dy + r, ux + dx + r
            near = np.exp(-((fy - uy - dy - 0.5) ** 2 + (fx - ux - dx - 0.5) ** 2) / 2)
            alike = np.exp(-((master[..., :3] - own[y, x]) ** 2).sum(-1) / (2 * RECOLOUR_TONE ** 2)) + 1e-6
            weight = near * alike * there[y, x]
            total += weight[..., None] * moved[y, x]
            weights += weight
    out = master.copy()
    shift = total / np.maximum(weights, 1e-12)[..., None]
    sign &= ~stray
    if sign.any():                                                # drawn as strokes: the pixels' own change inside an evened outline
        shape = ndi.zoom(sign.astype(float), K, order=1, grid_mode=True, mode="nearest")
        shape = np.clip((ndi.gaussian_filter(shape, 0.8) - 0.3) / 0.3, 0, 1)[..., None]
        tone = _spread(change, sign.astype(float), 0.6)
        tone = np.stack([ndi.zoom(tone[..., c], K, order=1, grid_mode=True, mode="nearest") for c in range(3)], -1)
        shift = shift * (1 - shape) + tone * shape
    out[..., :3] = np.where((master[..., 3:] > 0) & (weights > 0)[..., None], np.clip(master[..., :3] + shift, 0, 255), master[..., :3])
    colour = variant[other][:, :3]
    if len(colour) and (colour.max(-1) - colour.min(-1)).max() <= NEUTRAL:
        out[..., :3] = (out[..., :3] @ LUM)[..., None]            # silver: no trace of the gold it was drawn in
    return out


def check_recolour(made: np.ndarray, variant: np.ndarray, master: np.ndarray, base: np.ndarray) -> dict:
    was, now = colour_distance(master, base), colour_distance(made, variant)
    worst = max(was + VARIANT_WORSE, 0)
    failures = [] if now <= worst else [f"colour dE {now:.1f} from the original's variant, the base master has {was:.1f} (limit {worst:.1f})"]
    return {"colour": round(now, 1), "colour_base": round(was, 1), "failures": failures}


def _gray(a: np.ndarray) -> np.ndarray:
    return premultiplied(a)[..., :3] @ LUM


def find_size(base: np.ndarray, other: np.ndarray) -> dict:
    """How the picture of another size lies in the base picture: mirrored or not, one scale and a shift, by the light and dark inside the other's outline. The originals of
    one garment are often one rendering, mirrored, scaled and cut off."""
    solid = (other[..., 3] > 127).astype(float)
    want = _gray(other) * solid
    count = solid.sum()
    want_mean = want.sum() / count
    want0 = (want - want_mean) * solid
    norm = np.sqrt((want0 ** 2).sum())
    best = None
    for mirror in (False, True):
        source = premultiplied(base[:, ::-1] if mirror else base)
        lum = source[..., :3] @ LUM
        for scale in np.arange(0.70, 1.431, 0.02):
            size = (max(round(base.shape[1] * scale), 1), max(round(base.shape[0] * scale), 1))
            drawn = np.asarray(Image.fromarray(lum.astype(np.float32), "F").resize(size, Image.BILINEAR), float)
            pad = max(8, abs(size[0] - other.shape[1]) + 8, abs(size[1] - other.shape[0]) + 8)
            room = np.pad(drawn, pad)
            if room.shape[0] < other.shape[0] or room.shape[1] < other.shape[1]:
                continue
            shape = [a + b for a, b in zip(room.shape, other.shape)]
            fr, frr = np.fft.rfft2(room, shape), np.fft.rfft2(room ** 2, shape)
            at = lambda f, k: np.fft.irfft2(f * np.conj(np.fft.rfft2(k, shape)), shape)[:room.shape[0] - other.shape[0] + 1, :room.shape[1] - other.shape[1] + 1]
            cross, mean, square = at(fr, want0), at(fr, solid), at(frr, solid)
            score = cross / (norm * np.sqrt(np.maximum(square - mean ** 2 / count, 1)))
            y, x = np.unravel_index(score.argmax(), score.shape)
            if best is None or score[y, x] > best[0]:
                best = (float(score[y, x]), mirror, float(scale), float(pad - x), float(pad - y))
    if best is None:
        raise ItemPictureError("the two pictures cannot be compared")
    _, mirror, scale, tx, ty = best
    source = premultiplied(base[:, ::-1] if mirror else base)
    source = np.dstack([source[..., :3] @ LUM, source[..., 3]])

    def cost(p):
        drawn = _sample(source, 1, (p[0], p[0], p[1], p[2]), other.shape[:2], 1)[..., 0]
        drawn = (drawn - (drawn * solid).sum() / count) * solid
        return -float((drawn * want0).sum() / (norm * max(np.sqrt((drawn ** 2).sum()), 1e-6)))

    start = np.array([scale, tx, ty])
    found = optimize.minimize(cost, start, method="Nelder-Mead", options={"initial_simplex": np.vstack([start, start + [0.01, 0, 0], start + [0, 0.7, 0], start + [0, 0, 0.7]]), "xatol": 0.002, "fatol": 1e-5})
    return {"mirror": mirror, "scale": float(found.x[0]), "shift": [float(found.x[1]), float(found.x[2])], "match": round(-float(found.fun), 3)}


def make_size(master: np.ndarray, other: np.ndarray, how: dict) -> np.ndarray:
    """The master laid into the frame of the other size, cut along that size's own outline where the garment goes on beyond it, and in its colours."""
    source = premultiplied(master[:, ::-1] if how["mirror"] else master)
    h, w = other.shape[:2]
    params = (how["scale"], how["scale"], *how["shift"])
    fine = _sample(source, K, params, (h * K * 2, w * K * 2), K * 2).reshape(h * K, 2, w * K, 2, 4).mean((1, 3))
    solid = np.pad(other[..., 3] > 127, 4, mode="edge").repeat(K, 0).repeat(K, 1)
    room = np.s_[4 * K:-4 * K, 4 * K:-4 * K]
    beyond = (fine[..., 3] > 127) & (ndi.distance_transform_edt(~solid)[room] > GOES_ON * K)
    keep = np.ones(beyond.shape)
    if beyond.any():                                              # only there the outline is cut, along a smooth line, not along the original's pixel steps
        near = ndi.gaussian_filter((ndi.distance_transform_edt(~beyond) < 3 * GOES_ON * K).astype(float), K / 2)
        line = np.clip((ndi.gaussian_filter(solid.astype(float), 1.5 * K)[room] - 0.45) * 1.5 * K + 0.5, 0, 1)
        keep = 1 - near * (1 - line)
    out = np.clip(straight(fine * keep[..., None]), 0, 255)
    out[out[..., 3] < 3] = 0
    if not (out[..., 3] > 127).any():
        raise ItemPictureError("nothing of the master lies in this size")
    return match_colour(out, other)[0]


def check_size(made: np.ndarray, other: np.ndarray, how: dict) -> dict:
    solid = other[..., 3] > 127
    core = ndi.binary_erosion(np.pad(solid, 1), np.ones((3, 3)))[1:-1, 1:-1]
    small = boxed(made, K)[..., 3] > 127
    numbers = {"match": how["match"], "cover": round(float((core & small).sum() / max(core.sum(), 1)), 3), "colour": round(colour_distance(made, other), 1),
               "outline_p95": round(outline_distance(made[..., 3], solid), 2)}
    failures = [f"{name} {numbers[name]} (at least {SIZE_LIMITS[name]})" for name in ("cover", "match") if numbers[name] < SIZE_LIMITS[name]]
    failures += [f"{name} {numbers[name]} (limit {SIZE_LIMITS[name]})" for name in ("colour", "outline_p95") if numbers[name] > SIZE_LIMITS[name]]
    return {**numbers, "mirror": how["mirror"], "scale": round(how["scale"], 3), "shift": [round(v, 1) for v in how["shift"]], "failures": failures}
