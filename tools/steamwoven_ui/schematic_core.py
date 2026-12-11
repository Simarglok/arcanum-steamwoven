"""ARC-UI-4229: the pixel rules of the schematic record constructor (TRD "Schematic record constructor (ARC-UI-3152)"). numpy and scipy; run through `schematic.py`.

Units: the record picture is 295 x 225 units, the master 3.6 px per unit (1062 x 810). The edge clean-up is the fit tool's despill (`fit.fit_image(remove_spill=True)`,
ARC-UI-4223); nothing of it is done here. On a magenta ground copper, leather, rust and reddish wood beside brass are repainted on the edge: give such a drawing a green one.
"""
from __future__ import annotations

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

import fit
import pngio

UW, UH = 295, 225                       # the record picture, units
K = 3.6                                 # master px per unit
MW, MH = 1062, 810                      # the master
SIDE_PAD = 2.5                          # units of edge ground on each side of the generator's 4:3 canvas
PAD_PX = 12                             # source px of ground added round the drawing, so a part may touch its edge
ASPECT_TOLERANCE = 0.01
LUMW = np.array([0.299, 0.587, 0.114])
GRID_X = [19 + 32 * k for k in range(9)]   # grid line columns and rows inside the picture (pitch 32, 1 unit wide)
GRID_Y = [4 + 32 * k for k in range(7)]
RECORD_X, RECORD_Y = 240, 146           # the picture's place in the schematic window
PAGE = (215, 22, 545, 376)              # the page crop of the window used for previews, units
TEMPLATE_AGREE = 10                     # levels: mode colour kept where it is this close to the 80th percentile colour
SILHOUETTE_LEVELS = 14
SILHOUETTE_MIN_PART = 30
MAX_SCALE = 0.03                        # fit bounds
MAX_SHIFT = 5.0
RAMP_BINS = 64
SHADING_SIGMA = 3.0                     # units
DETAIL_SIGMA = 4.0                      # master px
DETAIL_CAP = 1.5
DETAIL_ERODE = 6
LOCAL_SIGMA = 12.0                      # master px: the window in which the detail is compared with the drawing's own
LOCAL_TRIGGER = 6.0                     # only where the result's local detail is this many times the drawing's own (the other records stay below 5.3): a speckle, not detail
LOCAL_FLOOR = 0.012                     # luminance: the least local detail of the drawing that still counts (a smooth drawing may not get a speckled result)
FLAT_CAP, FLAT_MEDIAN, FLAT_SIGMA = 1.0, 11, 3.6
BROAD_GAIN = (0.4, 2.0)                 # step 3: the least and the most the original's broad shading may scale the drawing's tone
TAIL_FLOOR = {531: 0.1}                 # per record: the share below which the drawing's darkest pixels all take the same ramp colour (531: no dark blotch in the dark liquid)
GAIN_BOUNDS = {531: (0.9, 1.0)}         # per record: narrower bounds where the owner wants the drawing's own dark body and highlight kept (531: dark liquid with one highlight)
FLAT_EMBLEMS = frozenset({659})         # discipline title pages whose original is one smooth silhouette (set after a look at each)
# A ring the generator turned the wrong way, mirrored by rule (owner, 2026-12-08), in units of the picture: columns left..right, rows above `bottom`, fading out over the
# last `fade` units of it. It holds for the drawing the owner accepted (art 537: the first generation, whose lens ring stands above the mount lugs).
MIRRORED_RINGS = {537: {"left": 9.12, "right": 38.66, "bottom": 83.3, "fade": 1.5}}
RING_NOTE = "the lens ring is the drawing's own, mirrored by rule row by row (highlights too): it faces as in the original, its tilt and opening shape are not exact."
BOUNDS = {"iou": 0.85, "outline_recall": 0.75, "contour_recall": 0.85, "shift": 0.5}


class InputError(Exception):
    pass


def lines_mask() -> np.ndarray:
    mask = np.zeros((UH, UW), bool)
    mask[:, GRID_X] = True
    mask[GRID_Y, :] = True
    return mask


def box(a: np.ndarray, w: int, h: int) -> np.ndarray:
    """Area-average resize."""
    if a.ndim == 3:
        return np.stack([box(a[..., c], w, h) for c in range(a.shape[-1])], -1)
    return np.asarray(Image.fromarray(a.astype(np.float32), "F").resize((w, h), Image.BOX), float)


# --- the common paper and grid of the player's records -----------------------------------------------------------------------------------

def template_of(records: np.ndarray) -> np.ndarray:
    """P: per pixel the most frequent colour over the records (n, h, w, 3), or, where that differs from the colour of the 80th percentile of luminance by more
    than `TEMPLATE_AGREE` levels, the latter."""
    n = len(records)
    order = np.argsort(records @ LUMW, axis=0, kind="stable")[int(0.8 * n)]
    high = np.take_along_axis(records, order[None, ..., None], axis=0)[0]
    packed = records.astype(np.int64)
    packed = (packed[..., 0] << 16) | (packed[..., 1] << 8) | packed[..., 2]
    packed.sort(axis=0)
    run = np.ones(packed.shape, np.int32)
    for i in range(1, n):
        run[i] = np.where(packed[i] == packed[i - 1], run[i - 1] + 1, 1)
    best = np.take_along_axis(packed, run.argmax(axis=0)[None], axis=0)[0]
    mode = np.stack([(best >> 16) & 255, (best >> 8) & 255, best & 255], -1).astype(float)
    return np.where((np.abs(mode - high).max(-1) <= TEMPLATE_AGREE)[..., None], mode, high)


def original_ink(picture: np.ndarray, template: np.ndarray) -> np.ndarray:
    """Object ink of the original, the luminance of clip((P - O) / P): the grid cancels because its ink adds; line pixels take the 5 x 5 median."""
    ink = np.clip((template - picture) / np.maximum(template, 1), 0, 1) @ LUMW
    return np.where(lines_mask(), ndi.median_filter(ink, 5), ink)


def silhouette(picture: np.ndarray, template: np.ndarray) -> np.ndarray:
    difference = np.where(lines_mask(), np.nan, np.abs(picture - template).mean(-1))
    windows = np.lib.stride_tricks.sliding_window_view(np.pad(difference, 1, mode="symmetric"), (3, 3))
    mask = np.nanmedian(windows, axis=(-1, -2)) > SILHOUETTE_LEVELS
    mask = ndi.binary_opening(mask, np.ones((2, 2)))
    labels, count = ndi.label(mask)
    sizes = ndi.sum(mask, labels, range(1, count + 1))
    mask = np.isin(labels, [i + 1 for i, size in enumerate(sizes) if size >= SILHOUETTE_MIN_PART])
    return ndi.binary_fill_holes(ndi.binary_closing(mask, np.ones((3, 3)), iterations=2) | mask)


# --- cut and clean ------------------------------------------------------------------------------------------------------------------------

def pad_drawing(image: pngio.Image) -> tuple[pngio.Image, tuple[int, int, int, int]]:
    """The drawing with `PAD_PX` of its ground round it, and the crop of the picture in it (the generator's side padding cut off)."""
    if abs(image.w / image.h / (4 / 3) - 1) > ASPECT_TOLERANCE:
        raise InputError(f"the drawing is {image.w}x{image.h}, not 4:3")
    colour, _ = fit.estimate_background(image)
    w, h = image.w + 2 * PAD_PX, image.h + 2 * PAD_PX
    data = bytearray(bytes((*colour, 255)) * (w * h))
    for y in range(image.h):
        start = ((y + PAD_PX) * w + PAD_PX) * 4
        data[start:start + image.w * 4] = image.data[y * image.w * 4:(y + 1) * image.w * 4]
    canvas = 2 * SIDE_PAD + UW
    crop = (PAD_PX + round(image.w * SIDE_PAD / canvas), PAD_PX, round(image.w * UW / canvas), image.h)
    return pngio.Image(w, h, data, image.source_alpha), crop


def cut(image: pngio.Image, key: str = "border", despill: bool = True) -> tuple[np.ndarray, dict]:
    """The fit tool's cut-out of the drawing at the master size, float RGBA, and its report with the gate failures under `gates`."""
    padded, crop = pad_drawing(image)
    try:
        master, report = fit.fit_image(padded, (MW, MH), crop=crop, key=key, remove_spill=despill)
    except fit.FitError as error:
        raise InputError(str(error)) from error
    report["gates"] = fit.gates(report, (MW, MH))
    return np.frombuffer(bytes(master.data), np.uint8).reshape(MH, MW, 4).astype(float), report


# --- fit to the original ------------------------------------------------------------------------------------------------------------------

def warp(rgba: np.ndarray, params) -> np.ndarray:
    """Scale (sx, sy) about the picture centre and shift (tx, ty, units) a master, premultiplied, bilinear."""
    sx, sy, tx, ty = params
    h, w = rgba.shape[:2]
    cy, cx = (h - 1) / 2, (w - 1) / 2
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    at = [(yy - cy - ty * h / UH) / sy + cy, (xx - cx - tx * w / UW) / sx + cx]
    premultiplied = rgba.copy()
    premultiplied[..., :3] *= rgba[..., 3:] / 255
    out = np.stack([ndi.map_coordinates(premultiplied[..., c], at, order=1, mode="constant") for c in range(4)], -1)
    alpha = out[..., 3:] / 255
    out[..., :3] = np.where(alpha > 1e-4, out[..., :3] / np.maximum(alpha, 1e-4), 0)
    return out


def mirror_rows(rgba: np.ndarray, region: dict) -> np.ndarray:
    """Each row of the region mirrored about the centre of its own opaque pixels (alpha over 127), premultiplied, so the part keeps its outline and faces the other way.
    A row without any takes the centre of the row above (the region's centre before the first); centres are averaged over 5 rows. Pixels outside the region stay as they are."""
    left, right, bottom, fade = (region[k] * K for k in ("left", "right", "bottom", "fade"))
    height, width = rgba.shape[:2]
    columns = np.arange(max(int(np.ceil(left)), 0), min(int(right), width - 1) + 1)
    rows = np.arange(min(int(np.ceil(bottom)), height))
    low, high = max(int(left), 0), min(int(right) + 1, width)
    centres = np.full(height, (left + right) / 2 - 0.5)
    found = False
    for y in range(min(int((region["bottom"] + 0.1) * K), height)):
        opaque = np.flatnonzero(rgba[y, low:high, 3] > 127)
        if len(opaque):
            centres[y] = low + (opaque[0] + opaque[-1]) / 2
            found = True
        elif y:
            centres[y] = centres[y - 1]
    if not found:
        raise InputError("the region to mirror has no opaque pixel")
    centres = ndi.uniform_filter1d(centres, 5)
    at = [np.repeat(rows[:, None], len(columns), 1).astype(float), 2 * centres[rows][:, None] - columns[None, :]]
    premultiplied = rgba.astype(float)
    premultiplied[..., :3] *= premultiplied[..., 3:] / 255
    mirrored = np.stack([ndi.map_coordinates(premultiplied[..., c], at, order=1) for c in range(4)], -1)
    part = np.ix_(rows, columns)
    weight = np.clip((bottom - rows) / fade, 0, 1)[:, None, None]
    mixed = premultiplied[part] * (1 - weight) + mirrored * weight
    alpha = mixed[..., 3:] / 255
    mixed[..., :3] = np.where(alpha > 1e-4, mixed[..., :3] / np.maximum(alpha, 1e-4), 0)
    out = rgba.astype(float)
    out[part] = np.where(weight > 0, mixed, out[part])
    return out


def _up2(z):
    return ndi.zoom(z, 2, order=1, grid_mode=True, mode="nearest")


def _gradient(z):
    z = ndi.gaussian_filter(z, 1.2)
    return np.hypot(ndi.sobel(z, 0), ndi.sobel(z, 1))


def _correlation(a, b):
    a, b = a - a.mean(), b - b.mean()
    norm = np.sqrt((a * a).sum() * (b * b).sum())
    return float((a * b).sum() / norm) if norm > 0 else 0.0


def iou(a: np.ndarray, b: np.ndarray) -> float:
    return float((a & b).sum() / max((a | b).sum(), 1))


def _maps(rgba: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Alpha and drawn ink (alpha - 0.65 alpha luminance / 255) of a master at 2 px per unit."""
    alpha = box(rgba[..., 3] / 255, 2 * UW, 2 * UH)
    light = box(rgba[..., :3] @ LUMW * (rgba[..., 3] / 255) / 255, 2 * UW, 2 * UH)
    return alpha, np.clip(alpha - 0.65 * light, 0, 1)


def _moved(z: np.ndarray, params) -> np.ndarray:
    sx, sy, tx, ty = params
    cy, cx = (z.shape[0] - 1) / 2, (z.shape[1] - 1) / 2
    yy, xx = np.mgrid[0:z.shape[0], 0:z.shape[1]].astype(float)
    return ndi.map_coordinates(z, [(yy - cy - 2 * ty) / sy + cy, (xx - cx - 2 * tx) / sx + cx], order=1)


def _climb(score, start: list[float], steps) -> list[float]:
    """Coordinate hill climb; `steps` is a list of per-coordinate step tuples, coarse to fine (a zero step fixes a coordinate)."""
    best, value = list(start), score(start)
    for step in steps:
        changed = True
        while changed:
            changed = False
            for i, size in enumerate(step):
                if not size:
                    continue
                for delta in (-size, size):
                    trial = list(best)
                    trial[i] += delta
                    got = score(trial)
                    if got > value + 1e-5:
                        best, value, changed = trial, got, True
    return best


def register(rgba: np.ndarray, ink: np.ndarray, mask: np.ndarray) -> dict:
    """Scale and shift that maximise the gradient correlation with the original ink plus the silhouette overlap. The search is not held at the bounds: a drawing whose
    best fit lies outside them reports `within_bounds` False and must be generated again."""
    reference, target = _gradient(_up2(ink)), _up2(mask.astype(float)) > 0.5
    alpha, drawn = _maps(rgba)

    def score(p):
        if not (0.85 <= p[0] <= 1.15 and 0.85 <= p[1] <= 1.15 and abs(p[2]) <= 4 * MAX_SHIFT and abs(p[3]) <= 4 * MAX_SHIFT):
            return -np.inf
        return _correlation(reference, _gradient(_moved(drawn, p))) + iou(_moved(alpha, p) > 0.5, target)

    best = _climb(score, [1.0, 1.0, 0.0, 0.0], [(s, s, t, t) for s, t in ((0.02, 2), (0.01, 1), (0.005, 0.5), (0.0025, 0.25), (0.0015, 0.125))])
    sx, sy, tx, ty = best
    within = max(abs(sx - 1), abs(sy - 1)) <= MAX_SCALE + 1e-9 and max(abs(tx), abs(ty)) <= MAX_SHIFT + 1e-9
    return {"sx": round(sx, 4), "sy": round(sy, 4), "tx": round(tx, 3), "ty": round(ty, 3), "iou_raw": round(iou(alpha > 0.5, target), 4),
            "iou_fitted": round(iou(_moved(alpha, best) > 0.5, target), 4), "within_bounds": bool(within)}


def remaining_shift(rgba: np.ndarray, ink: np.ndarray) -> tuple[float, float]:
    """The translation (units, drawing minus original, +x right, +y down) that best matches the drawn edges to the original's."""
    reference, drawn = _gradient(_up2(ink)), _maps(rgba)[1]
    tx, ty = _climb(lambda p: _correlation(reference, _gradient(_moved(drawn, (1, 1, p[0], p[1])))) if max(abs(p[0]), abs(p[1])) <= MAX_SHIFT else -np.inf,
                    [0.0, 0.0], [(s, s) for s in (2, 1, 0.5, 0.25)])
    return (0.0 - tx, 0.0 - ty)


# --- the C recolour rule ------------------------------------------------------------------------------------------------------------------

def sepia_ramp(picture: np.ndarray, template: np.ndarray, mask: np.ndarray) -> np.ndarray:
    """Step 1: `RAMP_BINS` mean transmissions clip(O / P) of the silhouette pixels off the grid, darkest first."""
    chosen = mask & ~lines_mask()
    if chosen.sum() < RAMP_BINS:
        raise InputError(f"the original silhouette has {int(chosen.sum())} pixels off the grid, too few for a ramp")
    t = np.clip(picture[chosen] / np.maximum(template[chosen], 1), 0, 1)
    return np.array([part.mean(0) for part in np.array_split(t[np.argsort(t @ LUMW, kind="stable")], RAMP_BINS)])


def read_ramp(want: np.ndarray, ramp: np.ndarray) -> np.ndarray:
    """The ramp's colour at a wanted luminance; below the darkest bin that bin's colour scaled down."""
    light = ramp @ LUMW
    order = np.argsort(light, kind="stable")
    light, ramp = light[order], ramp[order]
    out = np.stack([np.interp(want, light, ramp[:, c]) for c in range(3)], -1)
    below = want < light[0]
    out[below] = ramp[0] * (want[below] / max(light[0], 1e-3))[:, None]
    return out


def quantile_map(light: np.ndarray, opaque: np.ndarray, ramp: np.ndarray, floor: float = 0.0) -> np.ndarray:
    """Step 2: a pixel takes the ramp at the share of the drawing's opaque pixels that are darker than it (not below `floor`, which keeps the darkest tail of the ramp out of a record)."""
    values = np.sort(light[opaque])
    share = np.maximum(np.searchsorted(values, light) / max(len(values), 1), floor)
    centres = (np.arange(len(ramp)) + 0.5) / len(ramp)
    return np.stack([np.interp(share, centres, ramp[:, c]) for c in range(3)], -1)


def broad_shading(ink: np.ndarray, alpha: np.ndarray, picture: np.ndarray, template: np.ndarray, mask: np.ndarray, ramp: np.ndarray, gain: tuple = BROAD_GAIN) -> np.ndarray:
    """Step 3: the shading larger than `SHADING_SIGMA` units comes from the original; `ink` and `alpha` (0..1) are at the master."""
    off_grid = mask & ~lines_mask()
    original = np.clip(picture / np.maximum(template, 1), 0, 1) @ LUMW
    scale = (alpha.shape[0] / UH, alpha.shape[1] / UW)

    def big(z):
        return ndi.zoom(z, scale, order=1, grid_mode=True, mode="nearest")

    def blur(z):
        return ndi.gaussian_filter(z, SHADING_SIGMA * scale[1])

    weight = big(off_grid.astype(float))
    have = blur(weight)
    low = blur(big(np.where(off_grid, original, 0))) / np.maximum(have, 1e-3)
    light = ink @ LUMW
    both = alpha * weight
    covered = blur(both)
    drawn_low = blur(light * both) / np.maximum(covered, 1e-3)
    support = np.clip(covered / 0.25, 0, 1) * np.clip(have / 0.25, 0, 1)
    gain = 1 + (np.clip(low / np.maximum(drawn_low, 0.05), gain[0], gain[1]) - 1) * support
    return read_ramp(np.clip(light * gain, 0, 1), ramp)


def cap_detail(ink: np.ndarray, drawing_light: np.ndarray, opaque: np.ndarray, ramp: np.ndarray, cap: float = DETAIL_CAP) -> tuple[np.ndarray, float]:
    """Step 4: the fine detail of the result is at most `cap` times the drawing's own. Returns the ink and the ratio found before the cap."""
    core = ndi.binary_erosion(opaque, iterations=DETAIL_ERODE)
    if not core.any():
        return ink, 0.0
    light = ink @ LUMW

    def high(z):
        return z - ndi.gaussian_filter(z, DETAIL_SIGMA)

    ratio = float(high(light)[core].std() / max(high(drawing_light / 235)[core].std(), 1e-6))
    if ratio <= cap:
        return ink, ratio
    weight = ndi.gaussian_filter(opaque.astype(float), DETAIL_SIGMA)
    base = ndi.gaussian_filter(light * opaque, DETAIL_SIGMA) / np.maximum(weight, 1e-3)
    return read_ramp(np.clip(np.where(opaque, base + (light - base) * cap / ratio, light), 0, 1), ramp), ratio


def cap_detail_local(ink: np.ndarray, drawing_light: np.ndarray, opaque: np.ndarray, ramp: np.ndarray, cap: float = DETAIL_CAP) -> tuple[np.ndarray, float]:
    """Step 4b: where the result's local fine detail is more than `LOCAL_TRIGGER` times the drawing's own (a smooth dark gradient meeting the steep dark tail of
    the ramp turns into speckle), that detail is scaled down to `cap` times the drawing's own. Returns the ink and the share of opaque pixels changed."""
    light = ink @ LUMW

    def high(z):
        return z - ndi.gaussian_filter(z, DETAIL_SIGMA)

    def local(z):
        return np.sqrt(ndi.gaussian_filter(z * z, LOCAL_SIGMA))

    detail, own = local(high(light)), np.maximum(local(high(drawing_light / 235)), LOCAL_FLOOR)
    speck = opaque & (detail > LOCAL_TRIGGER * own)
    if not speck.any():
        return ink, 0.0
    factor = ndi.gaussian_filter(np.where(speck, np.clip(cap * own / np.maximum(detail, 1e-6), 0, 1), 1.0), LOCAL_SIGMA / 3)
    weight = ndi.gaussian_filter(opaque.astype(float), DETAIL_SIGMA)
    base = ndi.gaussian_filter(light * opaque, DETAIL_SIGMA) / np.maximum(weight, 1e-3)
    out = np.where(opaque, base + (light - base) * factor, light)
    return read_ramp(np.clip(out, 0, 1), ramp), float(speck.sum() / max(int(opaque.sum()), 1))


def recolour(rgba: np.ndarray, picture: np.ndarray, template: np.ndarray, mask: np.ndarray, flat: bool = False, gain: tuple = BROAD_GAIN, floor: float = 0.0) -> tuple[np.ndarray, dict]:
    """The C rule: the ink (transmission, 0..1 per channel) of a fitted cut-out. `flat` is step 5, for the flat emblem records."""
    alpha = rgba[..., 3] / 255
    opaque = rgba[..., 3] > 127
    if not opaque.any():
        raise InputError("the cut-out has no opaque pixel")
    ramp = sepia_ramp(picture, template, mask)
    rgb = rgba[..., :3]
    if flat:
        _, (iy, ix) = ndi.distance_transform_edt(~opaque, return_indices=True)
        rgb = ndi.median_filter(rgb[iy, ix], size=(FLAT_MEDIAN, FLAT_MEDIAN, 1))
    light = rgb @ LUMW
    ink = broad_shading(quantile_map(light, opaque, ramp, floor), alpha, picture, template, mask, ramp, gain)
    ink, ratio = cap_detail(ink, light, opaque, ramp, FLAT_CAP if flat else DETAIL_CAP)
    local_share = 0.0
    if not flat:
        ink, local_share = cap_detail_local(ink, light, opaque, ramp)
    if flat:
        weight = ndi.gaussian_filter(opaque.astype(float), FLAT_SIGMA)
        soft = ndi.gaussian_filter((ink @ LUMW) * opaque, FLAT_SIGMA) / np.maximum(weight, 1e-3)
        ink = read_ramp(np.clip(np.where(weight > 1e-3, soft, ink @ LUMW), 0, 1), ramp)
    return ink, {"detail_ratio": round(ratio, 3), "detail_capped": bool(ratio > (FLAT_CAP if flat else DETAIL_CAP)), "flat": flat, "local_capped_share": round(local_share, 4)}


def multiply_layer(ink: np.ndarray, rgba: np.ndarray) -> np.ndarray:
    """The ink layer as the kit holds it: 1 - alpha (1 - ink) per channel, 8-bit, white = nothing."""
    alpha = rgba[..., 3:] / 255
    return np.clip(np.rint((1 - alpha * (1 - ink)) * 255), 0, 255).astype(np.uint8)


# --- the page and the shape check ---------------------------------------------------------------------------------------------------------

def _basis(x, y):
    u, v = (x - PAGE[0]) / (PAGE[2] - PAGE[0]), (y - PAGE[1]) / (PAGE[3] - PAGE[1])
    return np.stack([np.ones_like(u), u, v, u * u, v * v, u * v, u ** 3, v ** 3, u * u * v, u * v * v, u ** 4, v ** 4], -1)


class Page:
    """The preview page at the master scale: a synthetic parchment (a stand-in for #2933; smooth colour fitted to the original page plus seeded grain) and the grid's
    subtracted ink, fitted as a smooth field. `window` is the schematic window art, `template` is P."""

    def __init__(self, window: np.ndarray, template: np.ndarray):
        x0, y0, x1, y1 = PAGE
        page = window.copy()
        page[RECORD_Y:RECORD_Y + UH, RECORD_X:RECORD_X + UW] = template
        crop = page[y0:y1, x0:x1]
        yy, xx = np.mgrid[y0:y1, x0:x1]
        phase_x, phase_y = (xx - 227) % 32, (yy - 22) % 32
        near = (phase_x <= 1) | (phase_x >= 31) | (phase_y <= 1) | (phase_y >= 31)
        paper_fit = np.linalg.lstsq(_basis(xx[~near], yy[~near]), crop[~near], rcond=None)[0]
        spread = (crop[~near] - _basis(xx[~near], yy[~near]) @ paper_fit).std(0)
        height, width = crop.shape[:2]
        columns = [x for x in range(3, width - 3) if (x0 + x - 227) % 32 == 0]
        rows = [y for y in range(3, height - 3) if (y0 + y - 22) % 32 == 0]
        places, drops = [], []
        for x in columns:
            keep = np.nonzero(~((phase_y[:, x] <= 1) | (phase_y[:, x] >= 31)))[0]
            places.append(np.stack([np.full(len(keep), x0 + x), y0 + keep], -1))
            drops.append((crop[keep, x - 3] + crop[keep, x + 3]) / 2 - crop[keep, x])
        for y in rows:
            keep = np.nonzero(~((phase_x[y] <= 1) | (phase_x[y] >= 31)))[0]
            places.append(np.stack([x0 + keep, np.full(len(keep), y0 + y)], -1))
            drops.append((crop[y - 3, keep] + crop[y + 3, keep]) / 2 - crop[y, keep])
        places, drops = np.concatenate(places).astype(float), np.concatenate(drops)
        drop_fit = np.linalg.lstsq(_basis(places[:, 0], places[:, 1]), drops, rcond=None)[0]
        w, h = round((x1 - x0) * K), round((y1 - y0) * K)
        gx = x0 + (np.arange(w) + 0.5) / K
        gy = y0 + (np.arange(h) + 0.5) / K
        basis = _basis(*np.meshgrid(gx, gy))
        random = np.random.default_rng(3152)

        def noise(cell):
            z = ndi.zoom(random.standard_normal((h // cell + 3, w // cell + 3)), cell, order=3)[:h, :w]
            return z / z.std()

        grain = 0.3 * noise(40) + 0.45 * noise(12) + 0.65 * noise(4) + 0.45 * noise(1)
        grain /= grain.std()
        self.paper = np.clip(basis @ paper_fit + grain[..., None] * spread * 0.72, 0, 255)

        def cover(coordinate, origin):
            low, high = coordinate - 0.5 / K, coordinate + 0.5 / K
            total = np.zeros_like(coordinate)
            for line in range(origin % 32, int(coordinate[-1]) + 2, 32):
                total += np.clip(np.minimum(high, line + 1) - np.maximum(low, line), 0, None) * K
            return np.clip(total, 0, 1)

        coverage = 1 - (1 - cover(gx, 227))[None, :] * (1 - cover(gy, 22))[:, None]
        self.grid = np.clip(basis @ drop_fit, 0, 255) * coverage[..., None]
        self.record_at = (round((RECORD_Y - y0) * K), round((RECORD_X - x0) * K))

    def compose(self, layer: np.ndarray) -> np.ndarray:
        """Paper, then the multiply layer in the picture's place, then the grid subtracted."""
        canvas = self.paper.copy()
        top, left = self.record_at
        canvas[top:top + MH, left:left + MW] *= layer / 255
        return np.clip(canvas - self.grid, 0, 255)

    def rectangle(self, canvas: np.ndarray) -> np.ndarray:
        """The picture's rectangle of a composed page, at the master scale."""
        top, left = self.record_at
        return canvas[top:top + MH, left:left + MW]

    def record(self, canvas: np.ndarray) -> np.ndarray:
        """The same at 295 x 225."""
        return box(self.rectangle(canvas), UW, UH)


def outline_recall(original: np.ndarray, cutout: np.ndarray, units: int = 2) -> float:
    """The share of the original silhouette's outline within `units` of the cut-out's (the picture's own border is not outline)."""
    def outline(mask):
        return mask & ~ndi.binary_erosion(mask)

    wanted = outline(original)
    wanted[[0, -1]] = False
    wanted[:, [0, -1]] = False
    near = ndi.binary_dilation(outline(cutout), ndi.generate_binary_structure(2, 2), iterations=units)
    return float((wanted & near).sum() / max(wanted.sum(), 1))


def contour_recall(original: np.ndarray, result: np.ndarray) -> float:
    """The #3144 audit's contour agreement: the strongest 15 % gradients of the original found within 2 units among the result's."""
    def edges(picture):
        smooth = ndi.gaussian_filter(picture @ LUMW, 0.6)
        gradient = np.hypot(ndi.sobel(smooth, 1), ndi.sobel(smooth, 0))
        return (gradient >= np.percentile(gradient, 85)) & (gradient > 0)

    wanted = edges(original)
    near = ndi.binary_dilation(edges(result), ndi.generate_binary_structure(2, 2), iterations=2)
    return float((wanted & near).sum() / max(wanted.sum(), 1))


def shape_check(values: dict) -> list[str]:
    """The reasons a record is outside the bounds; `values` has iou, outline_recall, contour_recall and shift (x, y)."""
    failures = []
    for key, label in (("iou", "silhouette overlap"), ("outline_recall", "outline recall"), ("contour_recall", "contour recall")):
        if values[key] < BOUNDS[key]:
            failures.append(f"{label} {values[key]:.3f} is below {BOUNDS[key]}")
    if max(abs(v) for v in values["shift"]) > BOUNDS["shift"]:
        failures.append(f"remaining shift {values['shift'][0]:+.2f}, {values['shift'][1]:+.2f} is over {BOUNDS['shift']} unit")
    return failures


def measure(rgba: np.ndarray, picture: np.ndarray, template: np.ndarray, mask: np.ndarray, result: np.ndarray) -> dict:
    """The shape measures of a fitted cut-out and its composed result at 295 x 225."""
    cutout = box(rgba[..., 3], UW, UH) > 127
    values = {"iou": round(iou(mask, cutout), 4), "outline_recall": round(outline_recall(mask, cutout), 4),
              "contour_recall": round(contour_recall(picture, result), 4),
              "shift": [round(v, 3) for v in remaining_shift(rgba, original_ink(picture, template))]}
    values["failures"] = shape_check(values)
    return values
