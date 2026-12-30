#!/usr/bin/env python3
"""Idle-state centre of the schematic page arrows (`plate.schm_larrow` / `plate.schm_rarrow`, arts 372 and 373), kit against original (ARC-UI-5008).

**Why.** The rest ("idle") layer of these arrows is faint ink, and the correlation of its map with the original's is flat-topped: ARC-UI-4993 saw the right arrow's peak stay at 0.909 to 0.913 for x from -0.20 to +0.20, so the *argmax*
jumped 0.17 unit for a 0.02 unit shift, and a parabola's vertex followed the shift but was off by up to 0.09 in a planted-shift test. A position read from the top of a flat peak is the wrong tool.

**Method (`ink_shift`).** No peak is searched. The kit's arrow and the original's (`...-faces-previous|next-STATE-kit|own.png`, the same window, the same place) are cut out at the same pixels. Ink is read only within `REACH` units of the arrow's
outline (`outline_mask`, the original's fitted drawing `small_kit.INK_PATH`: the paper's dark patches and texture away from the arrow stay out), as the darkness below the page level (the `PAGE_RANK` share of the masked luma). The reading is
the shift d that makes the original's ink map, moved by d, match the kit's, by Gauss-Newton on the sum of squared differences of the two maps blurred by `BLUR` units (Lucas-Kanade): a *gradient* fit, linear in a small shift of the ink, with no grid
and no peak to flatten. A reading of the ink-weighted centroids was tried first and fails on the real frames (it reads 0.5 to 1.5 units where the fit reads 0.0 to 0.1: the paper's texture inside the mask outweighs the faint ink), so it is not offered.

**Bound (`python3 -B tools/steamwoven_ui/idle_centre.py --self-test`).** Arrows of both sides are drawn from the kit's own outline as faint 8-bit ink (45 luma levels on a flat page; jittered 32 x 32 supersampling with a seeded generator: no grid bias, deterministic, but the 0.03 margin at 1920 x 1080 is partly that noise) at 2560 x 1440,
1920 x 1080 and 1024 x 768 scale (2.4, 1.8 and 1.28 px per unit), planted shifts of 0.1 to 0.2 unit in x, y and both, five pixel phases; the fit returns the planted shift within `SIZE_BOUND`: 0.03 unit (the AC of ARC-UI-5008) at 2560 and 1920,
**0.035 unit at 1024 x 768** (measured worst 0.033): the stroke there is 1.28 px wide and the sampling of so thin a stroke limits the reading. This is the measured limit of the method, not of the kit. What the method cannot see: when the kit's
ink and the original's differ in *shape* the fit settles between them, and *where* depends on the weighting. Measured on the real frames of the installed kit (ARC-UI-5008, left arrow idle at 2560, `REACH` 0.6 to 1.2 and `BLUR` 0.7 to 1.4):
x +0.01 to +0.34 and y +0.11 to +0.34, the right arrow's x -0.05 to +0.03 and y -0.05 to +0.13. The original's idle ink has an inner hatch the kit's drawing has not, so the left arrow's reading moves by up to 0.5 unit with the weighting while the planted
test, where the shapes are equal, does not. The defaults (`REACH` 1.2, `BLUR` 0.7) are the widest reach and the tightest blur, the fit of #4882 and #4993; a reading of one cell is therefore good for *comparing* two kits of the same shape against
the same original (the change of the reading is what the planted test bounds), and for judging a 0.05 unit target only on the arrow whose ink shape the kit matches (the right arrow). The left arrow's tip touches the box edge, so ink pushed past it is lost from the kit's map.

**Frames.** `idle_frames.py` makes them for a baked kit and prints this table (ARC-UI-5044). The kit smoke's `bar` stage with `ARC_STEAMWOVEN_VARIANTS=kit,own` and the faces page writes `PREFIX-hud-steamwoven-kit-WxH-faces-(previous|next)-(idle|hover|pressed)-(kit|own).png`; `--frames DIR` is the folder of one size (or its
parent holding `TAG-WxH` folders). The box of arrow `previous` stands at unit x 204, `next` at 687, y 16 of the 800 x 600 window, which is `(W - 800 s) / 2` px from the left and 41 s from the top, both rounded like the view's (`window_origin`); the box is 18 x 22 units.

**Limit at 1024 x 768 (ARC-UI-5043).** The +0.05 to +0.11 unit x reading of the real frames at 1024 x 768 is not a placement offset. The view rounds the window origin to whole pixels (x 0 and y 52 there, `SteamwovenWindowZone.Body`), but the
arrows' face rect (`AreaSchematicWindowView.DrawPageArrow`, x 261.12 and 879.36 px) is drawn unrounded: with a shift planted in the kit's rect (0.25, 0.5, 0.75 and 1 px) or in the original's (0.25, 0.5, 0.75 px) the frames change in proportion
(mean pixel difference 1.2, 2.4, 3.5, 4.6 for the kit's 0.25 px steps), with no step at whole pixels, so the project's `snap_2d_transforms_to_pixel` does not move a rect inside an item. What the readings do show is the estimator's own error on
real frames: the same planted shifts read back 0.54 to 1.0 of their size (left idle worst) and with a scatter of 0.05 to 0.1 unit, more than the 0.035 of the synthetic bound. A reading at 1024 x 768 below 0.12 unit is therefore within the
method's error, not evidence of a displaced part. The estimator takes the window's origin rounded like the view (52 px at 1024, not 41 s = 52.48; ARC-DEV-5067).

**Planted shift on real frames (ARC-DEV-5068).** `--frames DIR --planted` moves the kit's crop by 0.2 unit (bilinear resampling, x and y in turn) and prints planted against read, the reading of the unmoved crop subtracted. Measured on the installed kit's frames (ARC-UI-5042 `now`, all
states): worst error 0.048 at 2560, 0.054 at 1920, **0.082 at 1024 x 768** (left arrow idle reads 0.118 of 0.2 in x; hover and pressed 0.15, the right arrow 0.15 to 0.19); the tests of the opt-in class (`ARC_IDLE_FRAMES=DIR`) hold `REAL_FRAME_BOUND` (0.055, 0.06, 0.09). So the
0.05 unit target holds on real frames at 2560 only, and at 1024 the documented bound is **0.09 unit** for a 0.2 unit shift (a reading is 0.6 to 1.0 of the shift, hence the table's `over 0.05` marks are estimator error up to there). No gain correction is offered: the gain differs with the arrow, state and weighting
(left idle 0.2 to 0.6, right 0.8 to 1.0 over `REACH` 0.6 to 1.2 and `BLUR` 0.4 to 1.0; trimming the 10 to 30 % largest residuals does not stabilise it), so one factor would fit one cell. The cause is the original's inner hatch (above), which the kit's drawing lacks and which does not move with the kit.
The gradient-free method is below (ARC-DEV-5073).
The planted runs behind these numbers were temporary local patches on the owner's Mac (reverted, not in git); #5067 and #5068 hold the follow-ups.
**Absolute reading (ARC-DEV-5073, `--absolute --masters DIR`).** No gradient and no ink map: the kit master's alpha (`plate.schm_larrow|rarrow[_hover|_pressed].png`, 66 x 78 px for the 18 x 22 unit box, a local folder like the frames) is laid over the window background
at the face's own opacity (`FACE_GAIN`: 0.23 for the rest ink, 1 for hover and pressed) and compared with the frame pixel by pixel (`face_residual`); the reading is the master's place that minimises the sum of squared differences (`face_shift`: a 5 x 5 look, then a pattern search
down to 0.002 unit). The background under the face is the kit frame's own, with the face taken out (`face_background`: bg = (frame - g a c) / (1 - g a); pixels the face covers over 0.9 are left out); it belongs to the window and stays where it is when the face moves. The plant is
therefore the face alone moved over the unmoved window (`move_face`), not the whole crop (`shift_luma` moves the paper's texture with it, which no displaced part does; read that way the fit reads 0.7 of a 0.2 shift, as the paper's texture outweighs the faint ink).
Planted 0.2 unit on the installed kit's frames (ARC-UI-5042 `now`), worst error (the cells of a size read alike): **0.002 at 2560, 0.001 at 1920, 0.006 at 1024 x 768** (the gradient fit: 0.048, 0.054, 0.082), so AC1 (0.05 at 1024) holds for this reading, within the caveat below;
`ABSOLUTE_BOUND` is 0.02. Planted and read, x / y, worst cell of each size: old 1024 left idle 0.118 / 0.143, new 0.199 / 0.206. What the number is: a self-consistency check of the reading, not a test against the real picture. The background is taken from the same frame (bg = (frame - g a c) / (1 - g a)), so it absorbs the frame's texture and noise, and the planted frame equals the model at the planted place exactly: the residual at the true place is zero by construction, and the six cells of a size read alike. The 0.001 to 0.006 unit is what the pixel sampling of the master and the pattern search leave at each scale (the grid at 1024 x 768 is coarsest); it excludes the model's mismatch with the real draw (opacity, master against the baked face) and real-frame noise. What it does not do: the same reading of the *original's* frame (`measure` rows, the `own` columns) is not usable at rest, the original's ink has the inner hatch and a paper tint inside the box that the master does not
(idle own: x and y -0.39 to +0.82 unit at the three sizes, hover and pressed 0.000 to 0.016 where the original's black outline is the master's shape); the kit's own reading there is zero by construction (the background is taken from its frame at the nominal place), so for the kit against the original at rest the
difference of two gradient fits stays the tool, with its documented bound. The model needs the kit's masters and the window's face opacity; both are those of ARC-UI-4330 and ARC-UI-4842 and change with the kit.
"""

from __future__ import annotations

import argparse
import functools
import math
import random
import sys
from array import array
from operator import mul
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import pngio
    import small_kit
else:
    from . import pngio, small_kit

SIZES = {"2560x1440": 2.4, "1920x1080": 1.8, "1024x768": 1.28}
BOX_UNITS = (18, 22)
WINDOW_BOX = {"previous": (204, 16), "next": (687, 16)}       # the arrow's box in the 800 x 600 window, units
ARROW_NAME = {"previous": "schm_larrow", "next": "schm_rarrow"}
STATES = ("idle", "hover", "pressed")
REACH = 1.2           # units from the outline where ink is read
PAGE_RANK = 0.8        # share of the masked luma that is page (the ink is the darker rest)
MARGIN = 1.0           # units of the crop kept round the box
INK_FLOOR = 0.0        # luma below which the page's own texture is not ink (a floor clips the faint edge pixels unevenly: 2 luma cost the planted-shift test up to 0.03 unit, so none)
BLUR = 0.7             # units: the blur of the fit's maps, the sigma of the #4882 and #4993 fits (1.4 moves the real left arrow by 0.1 to 0.3 unit: see the module doc)
SIZE_BOUND = {"2560x1440": 0.03, "1920x1080": 0.03, "1024x768": 0.035}   # units: AC1 of ARC-UI-5008, and the measured limit at 1024
PLANTED_UNITS = 0.2    # units: the shift planted into real frames (AC1 of ARC-DEV-5068)
REAL_FRAME_BOUND = {"2560x1440": 0.055, "1920x1080": 0.06, "1024x768": 0.09}   # units: worst read-back error of a planted 0.2 unit on the real frames (ARC-DEV-5068, measured 0.048, 0.054, 0.082)
LIMIT = 0.05           # units: the target of ARC-UI-4993 for a cell

Luma = list[list[float]]


class IdleError(ValueError):
    """A frame that cannot be read (no ink in the box, a crop outside the picture)."""


def luma_crop(image: pngio.Image, x0: int, y0: int, w: int, h: int) -> Luma:
    """Rec. 601 luma of a crop of `image`."""
    if x0 < 0 or y0 < 0 or x0 + w > image.w or y0 + h > image.h:
        raise IdleError(f"crop {x0},{y0} {w}x{h} lies outside the {image.w}x{image.h} frame")
    d = image.data
    out = []
    for y in range(y0, y0 + h):
        row = []
        for x in range(x0, x0 + w):
            i = (y * image.w + x) * 4
            row.append(0.299 * d[i] + 0.587 * d[i + 1] + 0.114 * d[i + 2])
        out.append(row)
    return out


def segments_of(arrow: str, shift: tuple[float, float] = (0.0, 0.0)) -> list[tuple[tuple[float, float], tuple[float, float]]]:
    """The arrow's `INK_PATH` outline and head bar as segments in box units, moved by `shift`."""
    q = small_kit.INK_PATH[arrow]
    outline, bar = small_kit.path_vertices(q, BOX_UNITS[0] if arrow in small_kit.INK_PATH_MIRROR else None)
    pts = outline + [outline[0]]
    segs = [(pts[i], pts[i + 1]) for i in range(len(outline))] + [bar]
    return [((ax + shift[0], ay + shift[1]), (bx + shift[0], by + shift[1])) for (ax, ay), (bx, by) in segs]


def seg_dist(seg, px: float, py: float) -> float:
    (ax, ay), (bx, by) = seg
    ddx, ddy = bx - ax, by - ay
    t = max(0.0, min(1.0, ((px - ax) * ddx + (py - ay) * ddy) / (ddx * ddx + ddy * ddy)))
    return math.hypot(px - ax - t * ddx, py - ay - t * ddy)


def outline_mask(arrow: str, scale: float, size: tuple[int, int], phase: tuple[float, float]) -> list[list[bool]]:
    """The pixels of a crop (`size` = w, h; the box's corner `MARGIN` units and `phase` px in) within `REACH` units of the arrow's outline: where the arrow's ink may stand, the same for the kit's reading and the original's. The page's own
    dark patches and the paper's texture away from the arrow stay out of the reading."""
    segs = segments_of(arrow)
    w, h = size
    return [[min(seg_dist(sg, (x + 0.5 - phase[0]) / scale - MARGIN, (y + 0.5 - phase[1]) / scale - MARGIN) for sg in segs) <= REACH for x in range(w)] for y in range(h)]


def ink_map(luma: Luma, mask: list[list[bool]]) -> Luma:
    """Ink, in luma levels: inside `mask`, the page's bright level (the `PAGE_RANK` share of the masked luma) minus the luma, never below `INK_FLOOR`; outside it nothing."""
    vals = sorted(v for row, mrow in zip(luma, mask) for v, m in zip(row, mrow) if m)
    if not vals:
        raise IdleError("empty mask")
    page = vals[int(PAGE_RANK * (len(vals) - 1))]
    return [[max(0.0, page - v - INK_FLOOR) if m else 0.0 for v, m in zip(row, mrow)] for row, mrow in zip(luma, mask)]


def _blur(a: Luma, sigma: float) -> Luma:
    r = max(1, math.ceil(3 * sigma))
    k = [math.exp(-i * i / (2 * sigma * sigma)) for i in range(-r, r + 1)]
    s = sum(k)
    k = [v / s for v in k]

    def run(line) -> list[float]:
        padded = [0.0] * r + list(line) + [0.0] * r
        return [sum(map(mul, k, padded[i:i + len(k)])) for i in range(len(line))]
    return [list(row) for row in zip(*[run(column) for column in zip(*[run(row) for row in a])])]


def _bilinear_rows(a: Luma, ys: list[float], xs: list[float]) -> list[list[float]]:
    """`a` read bilinearly at every (x, y) of `ys` x `xs`, one list per y; outside `a` is 0."""
    h, w = len(a), len(a[0])
    empty = [0.0] * (w + 4)
    padded = [[0.0, 0.0, *row, 0.0, 0.0] for row in a]
    at = []
    for x in xs:
        x0 = math.floor(x)
        fx = x - x0
        at.append((min(max(x0 + 2, 0), w + 2), 1 - fx, fx))
    out = []
    for y in ys:
        y0 = math.floor(y)
        fy = y - y0
        gy = 1 - fy
        upper, lower = (padded[j] if 0 <= j < h else empty for j in (y0, y0 + 1))
        out.append([(upper[i] * gx + upper[i + 1] * fx) * gy + (lower[i] * gx + lower[i + 1] * fx) * fy for i, gx, fx in at])
    return out


def ink_shift(kit: Luma, own: Luma, scale: float, mask: list[list[bool]], rounds: int = 12) -> tuple[float, float]:
    """Kit minus original, in units, by a gradient fit (Lucas-Kanade): the shift d that makes the original's blurred ink map, moved by d, match the kit's, found by Gauss-Newton on the sum of squared differences."""
    k = _blur(ink_map(kit, mask), BLUR * scale)
    o = _blur(ink_map(own, mask), BLUR * scale)
    h, w = len(k), len(k[0])
    dx = dy = 0.0
    for _ in range(rounds):
        sxx = sxy = syy = bx = by = 0.0
        cxs, cys = [x + 0.5 - dx for x in range(1, w - 1)], [y + 0.5 - dy for y in range(1, h - 1)]
        mid_x, mid_y = [cx - 0.5 for cx in cxs], [cy - 0.5 for cy in cys]
        reads = zip(k[1:h - 1], _bilinear_rows(o, mid_y, [cx + 0.5 for cx in cxs]), _bilinear_rows(o, mid_y, [cx - 1.5 for cx in cxs]),
                    _bilinear_rows(o, [cy + 0.5 for cy in cys], mid_x), _bilinear_rows(o, [cy - 1.5 for cy in cys], mid_x), _bilinear_rows(o, mid_y, mid_x))
        for want, right, left, below, above, here in reads:
            for v, vr, vl, vb, va, vh in zip(want[1:w - 1], right, left, below, above, here):
                gx, gy, e = (vr - vl) / 2, (vb - va) / 2, v - vh
                sxx += gx * gx
                sxy += gx * gy
                syy += gy * gy
                bx += gx * e
                by += gy * e
        det = sxx * syy - sxy * sxy
        if det <= 1e-9:
            raise IdleError("no gradient in the box")
        ddx, ddy = (syy * bx - sxy * by) / det, (sxx * by - sxy * bx) / det
        dx, dy = dx - ddx, dy - ddy
        if abs(ddx) < 1e-4 and abs(ddy) < 1e-4:
            break
    return dx / scale, dy / scale


# ---- the planted-shift test: faint 8-bit ink drawn by the kit's own outline ---------------------------------------------------------------------------

JITTER_BLOCK = 4       # samples along one side of the blocks `_covered` decides as a whole


@functools.lru_cache(maxsize=None)
def _jitter(sub: int) -> tuple[random.Random, list[tuple[array, array]]]:
    """The jittered sample places of `sub` x `sub` samples, one pair of x and y lists (px, 0..1) per edge pixel in drawing order, block by block: every drawing uses the same fixed sequence, so it is drawn once and grows on demand."""
    return random.Random(5008), []


def _jitter_blocks(sub: int) -> list[list[int]]:
    """The sample numbers (row by row) of every block of a pixel."""
    b = JITTER_BLOCK
    return [[j * sub + i for j in range(y, min(y + b, sub)) for i in range(x, min(x + b, sub))] for y in range(0, sub, b) for x in range(0, sub, b)]


def _jitter_of(sub: int, number: int) -> tuple[array, array]:
    rng, places = _jitter(sub)
    while len(places) <= number:
        xs, ys = [], []
        for k in range(sub * sub):
            xs.append(((k % sub) + rng.random()) / sub)
            ys.append(((k // sub) + rng.random()) / sub)
        order = [k for block in _jitter_blocks(sub) for k in block]
        places.append((array("d", [xs[k] for k in order]), array("d", [ys[k] for k in order])))
    return places[number]


def _dist(line: tuple[float, float, float, float, float], px: float, py: float) -> float:
    """`seg_dist` for a segment given as its start, its direction and its squared length."""
    ax, ay, ddx, ddy, square = line
    t = ((px - ax) * ddx + (py - ay) * ddy) / square
    t = 0.0 if t < 0.0 else 1.0 if t > 1.0 else t
    return math.hypot(px - ax - t * ddx, py - ay - t * ddy)


def render_luma(arrow: str, scale: float, shift: tuple[float, float] = (0.0, 0.0), phase: tuple[float, float] = (0.0, 0.0), ink: float = 45.0, page: float = 170.0, sub: int = 32) -> Luma:
    """The arrow's `INK_PATH` outline (stroked at `INK_PATH_WIDTH`) as faint ink of `ink` luma levels on a flat page of `page`, 8-bit, drawn into a crop of the box plus `MARGIN` units at `scale` px per unit,
    the box's corner `phase` px (0..1) off the pixel grid and the whole drawing moved by `shift` units."""
    segments = segments_of(arrow, shift)
    w = round((BOX_UNITS[0] + 2 * MARGIN) * scale) + 1
    h = round((BOX_UNITS[1] + 2 * MARGIN) * scale) + 1
    half = small_kit.INK_PATH_WIDTH / 2
    r = 0.75 / scale        # more than half the pixel's diagonal, units
    lines = [(ax, ay, bx - ax, by - ay, (bx - ax) * (bx - ax) + (by - ay) * (by - ay)) for (ax, ay), (bx, by) in segments]
    blocks = [(min(k % sub for k in b) / sub, (max(k % sub for k in b) + 1) / sub, min(k // sub for k in b) / sub, (max(k // sub for k in b) + 1) / sub, len(b)) for b in _jitter_blocks(sub)]
    edge_pixels = 0

    out: Luma = []
    for y in range(h):
        row = []
        for x in range(w):
            cx, cy = (x + 0.5 - phase[0]) / scale - MARGIN, (y + 0.5 - phase[1]) / scale - MARGIN
            ds = [(_dist(line, cx, cy), line) for line in lines]
            d = min(v for v, _ in ds)
            if d > half + r:
                hit = 0.0
            elif d < half - r:
                hit = 1.0
            else:
                near = [line for v, line in ds if v <= half + r]
                # jittered supersampling (a fixed sequence): a regular grid locks to the vertical and horizontal edges and biases the coverage, which the test would then read as a shift
                jx, jy = _jitter_of(sub, edge_pixels)
                edge_pixels += 1
                n = first = 0
                for x0, x1, y0, y1, count in blocks:
                    # a distance changes by no more than the way moved: a block far enough inside or outside the stroke needs no sample
                    bx, by = (x + (x0 + x1) / 2 - phase[0]) / scale - MARGIN, (y + (y0 + y1) / 2 - phase[1]) / scale - MARGIN
                    reach = math.hypot(x1 - x0, y1 - y0) / 2 / scale + 1e-9
                    far = [(_dist(line, bx, by), line) for line in near]
                    if min(far)[0] <= half - reach:
                        n += count
                    else:
                        close = [line for v, line in far if v <= half + reach]
                        if close:
                            for k in range(first, first + count):
                                px, py = (x + jx[k] - phase[0]) / scale - MARGIN, (y + jy[k] - phase[1]) / scale - MARGIN
                                for line in close:
                                    if _dist(line, px, py) <= half:
                                        n += 1
                                        break
                    first += count
                hit = n / (sub * sub)
            row.append(float(round(page - ink * hit)))
        out.append(row)
    return out


PLANTED = ((0.1, 0.0), (0.0, 0.1), (0.2, 0.0), (0.0, 0.2), (0.15, 0.15), (-0.2, 0.1))
PHASES = ((0.0, 0.0), (0.25, 0.5), (0.5, 0.25), (0.75, 0.75), (0.4, 0.9))


def planted_errors(scale: float, arrow: str, reader=ink_shift, planted=PLANTED, phases=PHASES) -> list[tuple[tuple[float, float], tuple[float, float], float]]:
    """(planted shift, phase, worst axis error in units) for every pair: the original drawn at the phase, the kit's the same drawing moved by the planted shift."""
    rows = []
    for ph in phases:
        base = render_luma(arrow, scale, (0.0, 0.0), ph)
        mask = outline_mask(arrow, scale, (len(base[0]), len(base)), ph)
        for p in planted:
            got = reader(render_luma(arrow, scale, p, ph), base, scale, mask)
            rows.append((p, ph, max(abs(got[0] - p[0]), abs(got[1] - p[1]))))
    return rows


def self_test(reader=ink_shift) -> tuple[bool, list[str]]:
    """(every size within its `SIZE_BOUND`, one line per size and arrow naming its worst case)."""
    ok, lines = True, []
    for size, scale in SIZES.items():
        for arrow in ("schm_larrow", "schm_rarrow"):
            rows = planted_errors(scale, arrow, reader)
            top = max(rows, key=lambda r: r[2])
            good = top[2] <= SIZE_BOUND[size]
            ok = ok and good
            lines.append(f"{size} {arrow}: worst error {top[2]:.4f} unit (planted {top[0]}, phase {top[1]}), {len(rows)} pairs, bound {SIZE_BOUND[size]}: {'ok' if good else 'OVER'}")
    return ok, lines


# ---- frames of the kit smoke -----------------------------------------------------------------------------------------------------------------------

def frame_path(folder: Path, size: str, side: str, state: str, variant: str) -> Path:
    """`folder/TAG-WxH/c-hud-steamwoven-kit-WxH-faces-SIDE-STATE-VARIANT.png` (the smoke's folder layout), or the same file straight in `folder` when it holds one size."""
    name = f"c-hud-steamwoven-kit-{size}-faces-{side}-{state}-{variant}.png"
    for candidate in (folder / name, *sorted(folder.glob(f"*{size}/{name}"))):
        if candidate.is_file():
            return candidate
    return folder / name


def window_origin(width: int, s: float) -> tuple[int, int]:
    """The 800 x 600 window's top-left in px, rounded like the view (`SteamwovenWindowZone.Body`: `Math.Round(..., AwayFromZero)` on x and y): x from the centred window, y as 41 s
    (the zone's top plus the free height over two; 52, 74 and 98 px at 1024, 1920 and 2560). Not Python's `round`, which takes halves to even."""
    return math.floor((width - 800 * s) / 2 + 0.5), math.floor(41 * s + 0.5)


def crops(kit: pngio.Image, own: pngio.Image, size: str, side: str) -> tuple[Luma, Luma, float, tuple[float, float]]:
    """The same crop of the kit's frame and the original's: the arrow's box and `MARGIN` units round it."""
    s = SIZES[size]
    width = int(size.split("x")[0])
    ox, oy = window_origin(width, s)
    x0 = ox + WINDOW_BOX[side][0] * s - MARGIN * s
    y0 = oy + WINDOW_BOX[side][1] * s - MARGIN * s
    w = round((BOX_UNITS[0] + 2 * MARGIN) * s) + 1
    h = round((BOX_UNITS[1] + 2 * MARGIN) * s) + 1
    return luma_crop(kit, int(x0), int(y0), w, h), luma_crop(own, int(x0), int(y0), w, h), s, (x0 - int(x0), y0 - int(y0))


def measure(folder: Path, sizes=tuple(SIZES), states=STATES) -> list[dict]:
    """One row per (size, arrow side, state): both readings of kit minus original, in units."""
    rows = []
    for size in sizes:
        for side in ("previous", "next"):
            for state in states:
                row = {"size": size, "side": side, "state": state}
                try:
                    kit = pngio.read(frame_path(folder, size, side, state, "kit"))
                    own = pngio.read(frame_path(folder, size, side, state, "own"))
                    kc, oc, s, ph = crops(kit, own, size, side)
                    mask = outline_mask(ARROW_NAME[side], s, (len(kc[0]), len(kc)), ph)
                    row["shift"] = ink_shift(kc, oc, s, mask)
                except (OSError, pngio.PngError, IdleError) as e:
                    row["error"] = str(e)
                rows.append(row)
    return rows


def shift_luma(luma: Luma, dx: float, dy: float) -> Luma:
    """`luma` moved by (dx, dy) px: bilinear resampling, the edge pixels repeated. Planting a shift into a real frame's kit crop (it also blurs the picture a little, which the readings below include)."""
    h, w = len(luma), len(luma[0])

    def at(i: int, j: int) -> float:
        return luma[min(h - 1, max(0, j))][min(w - 1, max(0, i))]
    out = []
    for y in range(h):
        row = []
        for x in range(w):
            sx, sy = x - dx, y - dy
            x0, y0 = math.floor(sx), math.floor(sy)
            fx, fy = sx - x0, sy - y0
            row.append((at(x0, y0) * (1 - fx) + at(x0 + 1, y0) * fx) * (1 - fy) + (at(x0, y0 + 1) * (1 - fx) + at(x0 + 1, y0 + 1) * fx) * fy)
        out.append(row)
    return out


def planted_measure(folder: Path, planted: float = PLANTED_UNITS, sizes=tuple(SIZES), states=STATES) -> list[dict]:
    """One row per (size, arrow side, state, axis): the reading of the kit crop moved by `planted` units along the axis minus the reading of the unmoved crop, in units (ARC-DEV-5068; the real frames' own error, the unmoved reading is the base)."""
    rows = []
    for size in sizes:
        for side in ("previous", "next"):
            for state in states:
                row = {"size": size, "side": side, "state": state}
                try:
                    kit = pngio.read(frame_path(folder, size, side, state, "kit"))
                    own = pngio.read(frame_path(folder, size, side, state, "own"))
                    kc, oc, s, ph = crops(kit, own, size, side)
                    mask = outline_mask(ARROW_NAME[side], s, (len(kc[0]), len(kc)), ph)
                    base = ink_shift(kc, oc, s, mask)
                    gx = ink_shift(shift_luma(kc, planted * s, 0.0), oc, s, mask)
                    gy = ink_shift(shift_luma(kc, 0.0, planted * s), oc, s, mask)
                    row["planted"] = planted
                    row["read"] = (gx[0] - base[0], gy[1] - base[1])
                    row["cross"] = (gx[1] - base[1], gy[0] - base[0])
                except (OSError, pngio.PngError, IdleError) as e:
                    row["error"] = str(e)
                rows.append(row)
    return rows


def planted_table(rows: list[dict]) -> str:
    lines = ["| size | arrow | state | planted | read x | read y | worst error | note |", "| --- | --- | --- | ---: | ---: | ---: | ---: | --- |"]
    for r in rows:
        if "error" in r:
            lines.append(f"| {r['size']} | {r['side']} | {r['state']} | | | | | {r['error']} |")
            continue
        err = max(abs(r["read"][0] - r["planted"]), abs(r["read"][1] - r["planted"]))
        lines.append(f"| {r['size']} | {r['side']} | {r['state']} | {r['planted']:.2f} | {r['read'][0]:+.3f} | {r['read'][1]:+.3f} | {err:.3f} | {'over ' + str(LIMIT) if err > LIMIT else ''} |")
    return "\n".join(lines)


def table(rows: list[dict]) -> str:
    lines = ["| size | arrow | state | x | y | note |", "| --- | --- | --- | ---: | ---: | --- |"]
    for r in rows:
        if "error" in r:
            lines.append(f"| {r['size']} | {r['side']} | {r['state']} | | | {r['error']} |")
            continue
        x, y = r["shift"]
        note = f"over {LIMIT}" if max(abs(x), abs(y)) > LIMIT else ""
        lines.append(f"| {r['size']} | {r['side']} | {r['state']} | {x:+.3f} | {y:+.3f} | {note} |")
    return "\n".join(lines)


# ---- the absolute reading: the kit master composited over the window background (ARC-DEV-5073) ---------------------------------------------------------

FACE_GAIN = {"idle": 0.23, "hover": 1.0, "pressed": 1.0}                 # the face's opacity as drawn: the rest ink at alpha 0.23, the pointed and pressed black at full
FACE_LUMA = {"idle": 0.299 * 100 + 0.587 * 66 + 0.114 * 24, "hover": 0.0, "pressed": 0.0}   # luma of the ink colour (`small_kit.INK_REST` at rest, black when pointed at or pressed)
MASTER_UNITS = (18, 22)    # the box the 66 x 78 px masters of both arrows cover
OPAQUE = 0.9              # a pixel the face covers more than this is left out: the window under it cannot be read from the frame (bg = (frame - g a c) / (1 - g a))
SEARCH_STEP = 0.15         # units: grid step of the first look of `face_shift`, 5 x 5 round the start
SEARCH_END = 0.002         # units: the pattern search stops at this step
ABSOLUTE_BOUND = {"2560x1440": 0.02, "1920x1080": 0.02, "1024x768": 0.02}   # units: worst read-back error of a planted 0.2 unit by the absolute reading on the real frames (ARC-DEV-5073, measured 0.002, 0.001, 0.006; the AC is 0.05)


def master_alpha(folder: Path, arrow: str, state: str) -> Luma:
    """The alpha plane (0..1) of the kit master `plate.ARROW[_STATE]` in `folder` (the kit smoke's masters, a local folder, never in git)."""
    name = f"plate.{arrow}" + ("" if state == "idle" else f"_{state}")
    try:
        img = pngio.read(folder / f"{name}.png")
    except (OSError, pngio.PngError) as e:
        raise IdleError(f"master {name}: {e}") from e
    return [[img.data[(y * img.w + x) * 4 + 3] / 255.0 for x in range(img.w)] for y in range(img.h)]


def face_coverage(al: Luma, scale: float, size: tuple[int, int], phase: tuple[float, float], d: tuple[float, float], pts: list[tuple[int, int]], n: int = 3) -> dict[tuple[int, int], float]:
    """The master's alpha averaged over each listed pixel (`n` x `n` samples), the master laid over the box moved by `d` units; the crop's corner is `MARGIN` units and `phase` px before the box, as in `outline_mask`."""
    mh, mw = len(al), len(al[0])
    kx, ky = mw / MASTER_UNITS[0], mh / MASTER_UNITS[1]
    out = {}
    for x, y in pts:
        t = 0.0
        for j in range(n):
            v = (y + (j + 0.5) / n - phase[1]) / scale - MARGIN - d[1]
            my = int(math.floor(v * ky))
            if not 0 <= my < mh:
                continue
            row = al[my]
            for i in range(n):
                u = (x + (i + 0.5) / n - phase[0]) / scale - MARGIN - d[0]
                mx = int(math.floor(u * kx))
                if 0 <= mx < mw:
                    t += row[mx]
        out[(x, y)] = t / (n * n)
    return out


def face_background(frame: Luma, cover: dict[tuple[int, int], float], state: str) -> dict[tuple[int, int], float]:
    """The window background under the face: the frame's luma with the face taken out, bg = (frame - g a c) / (1 - g a) at each pixel of `cover` (a = the face's coverage there, g = `FACE_GAIN`). It belongs to the window, not to the face:
    the reading below holds it where it stands while the face moves."""
    g, c = FACE_GAIN[state], FACE_LUMA[state]
    return {p: (frame[p[1]][p[0]] - g * a * c) / (1.0 - g * a) for p, a in cover.items()}


def face_residual(frame: Luma, bg: dict[tuple[int, int], float], al: Luma, scale: float, size: tuple[int, int], phase: tuple[float, float], state: str, d: tuple[float, float]) -> float:
    """Sum of squared differences between the frame and the background with the master composited over it at `d`: the absolute comparison, no gradient."""
    g, c = FACE_GAIN[state], FACE_LUMA[state]
    cov = face_coverage(al, scale, size, phase, d, list(bg))
    return sum((frame[y][x] - (b * (1.0 - g * cov[(x, y)]) + g * cov[(x, y)] * c)) ** 2 for (x, y), b in bg.items())


def face_shift(frame: Luma, bg: dict[tuple[int, int], float], al: Luma, scale: float, size: tuple[int, int], phase: tuple[float, float], state: str) -> tuple[float, float]:
    """Where the master stands in `frame`, in units from the nominal place: the d that minimises `face_residual`. A 5 x 5 look round zero (so a flat residual does not start the search in a side valley), then a pattern
    search on x and y with a halving step down to `SEARCH_END`."""
    def f(d):
        return face_residual(frame, bg, al, scale, size, phase, state, d)
    best, bd = None, (0.0, 0.0)
    for i in range(-2, 3):
        for j in range(-2, 3):
            d = (i * SEARCH_STEP, j * SEARCH_STEP)
            v = f(d)
            if best is None or v < best:
                best, bd = v, d
    step = SEARCH_STEP / 2
    while step >= SEARCH_END:
        moved = False
        for d in ((bd[0] + step, bd[1]), (bd[0] - step, bd[1]), (bd[0], bd[1] + step), (bd[0], bd[1] - step)):
            v = f(d)
            if v < best:
                best, bd, moved = v, d, True
        if not moved:
            step /= 2
    return bd


def move_face(frame: Luma, bg: dict[tuple[int, int], float], al: Luma, scale: float, size: tuple[int, int], phase: tuple[float, float], state: str, d: tuple[float, float]) -> Luma:
    """`frame` with the face moved by `d` units over the window that stays: each pixel of `bg` gets the difference of the face's composite at `d` and at zero added, so what the real frame holds beyond the model (the paper's texture, the
    draw's own rounding) stays in place. The background does not move with the face: shifting the whole crop (`shift_luma`) would move the paper's texture too, which a displaced part does not."""
    g, c = FACE_GAIN[state], FACE_LUMA[state]
    pts = list(bg)
    a0 = face_coverage(al, scale, size, phase, (0.0, 0.0), pts)
    a1 = face_coverage(al, scale, size, phase, d, pts)
    out = [row[:] for row in frame]
    for (x, y), b in bg.items():
        out[y][x] += g * (c - b) * (a1[(x, y)] - a0[(x, y)])
    return out


def absolute_cell(folder: Path, masters: Path, size: str, side: str, state: str, planted: float | None = None) -> dict:
    """One cell of the absolute reading. Without `planted`: the kit's face and the original's read against the same background (taken from the kit's frame), both in units from the nominal place, `shift` = kit minus original (the kit's reading is zero by construction). With `planted`:
    the kit's face moved by `planted` units along x and along y over the unmoved window (`move_face`) read against the background of the unmoved crop, the reading of the unmoved crop subtracted (zero here by construction, kept to match `planted_measure`)."""
    kit = pngio.read(frame_path(folder, size, side, state, "kit"))
    own = pngio.read(frame_path(folder, size, side, state, "own"))
    kc, oc, s, ph = crops(kit, own, size, side)
    dims = (len(kc[0]), len(kc[0]) and len(kc))
    mask = outline_mask(ARROW_NAME[side], s, (dims[0], dims[1]), ph)
    pts = [(x, y) for y, row in enumerate(mask) for x, m in enumerate(row) if m]
    if not pts:
        raise IdleError("empty mask")
    al = master_alpha(masters, ARROW_NAME[side], state)
    cover = face_coverage(al, s, dims, ph, (0.0, 0.0), pts)
    bg = face_background(kc, {p: a for p, a in cover.items() if FACE_GAIN[state] * a <= OPAQUE}, state)
    if not bg:
        raise IdleError("the face covers the whole mask")
    read = lambda frame: face_shift(frame, bg, al, s, dims, ph, state)
    if planted is None:
        k, o = read(kc), read(oc)
        return {"size": size, "side": side, "state": state, "kit": k, "own": o, "shift": (k[0] - o[0], k[1] - o[1])}
    base = read(kc)
    gx = read(move_face(kc, bg, al, s, dims, ph, state, (planted, 0.0)))
    gy = read(move_face(kc, bg, al, s, dims, ph, state, (0.0, planted)))
    return {"size": size, "side": side, "state": state, "planted": planted, "read": (gx[0] - base[0], gy[1] - base[1]), "cross": (gx[1] - base[1], gy[0] - base[0])}


def absolute_measure(folder: Path, masters: Path, planted: float | None = None, sizes=tuple(SIZES), states=STATES) -> list[dict]:
    """`absolute_cell` for every (size, arrow side, state); a cell that cannot be read is a row with an `error`."""
    rows = []
    for size in sizes:
        for side in ("previous", "next"):
            for state in states:
                try:
                    rows.append(absolute_cell(folder, masters, size, side, state, planted))
                except (OSError, pngio.PngError, IdleError) as e:
                    rows.append({"size": size, "side": side, "state": state, "error": str(e)})
    return rows


def absolute_table(rows: list[dict]) -> str:
    """The measure rows as `table`, with the two readings (kit, original) beside their difference; the planted rows as `planted_table`."""
    if rows and all("planted" in r or "error" in r for r in rows):
        return planted_table(rows)
    lines = ["| size | arrow | state | kit x | kit y | own x | own y | x | y | note |", "| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |"]
    for r in rows:
        if "error" in r:
            lines.append(f"| {r['size']} | {r['side']} | {r['state']} | | | | | | | {r['error']} |")
            continue
        (kx, ky), (ox, oy), (x, y) = r["kit"], r["own"], r["shift"]
        lines.append(f"| {r['size']} | {r['side']} | {r['state']} | {kx:+.3f} | {ky:+.3f} | {ox:+.3f} | {oy:+.3f} | {x:+.3f} | {y:+.3f} | {'over ' + str(LIMIT) if max(abs(x), abs(y)) > LIMIT else ''} |")
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("--self-test", action="store_true", help="planted-shift test of the estimator")
    p.add_argument("--frames", type=Path, help="folder of the kit smoke's faces frames")
    p.add_argument("--states", default=",".join(STATES))
    p.add_argument("--planted", action="store_true", help="with --frames: plant a shift of PLANTED_UNITS into the kit crops and print planted against read (ARC-DEV-5068)")
    p.add_argument("--absolute", action="store_true", help="with --frames and --masters: the gradient-free reading, the kit master composited over the window background against the frame (ARC-DEV-5073); with --planted the planted table")
    p.add_argument("--masters", type=Path, help="folder of the kit masters (plate.schm_larrow*.png), for --absolute")
    a = p.parse_args(argv)
    if a.absolute and not (a.frames and a.masters):
        p.error("--absolute needs --frames DIR and --masters DIR")
    if a.absolute:
        rows = absolute_measure(a.frames, a.masters, PLANTED_UNITS if a.planted else None, states=tuple(a.states.split(",")))
        print(absolute_table(rows))
        return 1 if any("error" in r for r in rows) else 0
    if a.self_test:
        ok, lines = self_test()
        print("\n".join(lines))
        print(f"idle_centre self-test: {'PASS' if ok else 'FAIL'}")
        return 0 if ok else 1
    if a.planted and not a.frames:
        p.error("--planted needs --frames DIR")
    if a.frames and a.planted:
        rows = planted_measure(a.frames, states=tuple(a.states.split(",")))
        print(planted_table(rows))
        return 1 if any("error" in r for r in rows) else 0
    if a.frames:
        rows = measure(a.frames, states=tuple(a.states.split(",")))
        print(table(rows))
        return 1 if any("error" in r for r in rows) else 0
    p.error("give --self-test or --frames DIR")
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
