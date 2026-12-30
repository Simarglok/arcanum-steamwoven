"""ARC-UI-6367: an item picture made from its twin, without a generator (docs/ui/item-picture-recipe.md, "A refused picture from its twin"). The worn and the inventory picture of an
item are often one rendering, turned, mirrored and seen a little from the side. `measure` lays one original over the other and says how far they agree; `make` draws the accepted
new picture of the twin through the same turn, in one resampling. numpy and scipy; run through `item_batch.py twin`.

A turn is a 3 x 3 matrix from the twin's units to the units of the wanted picture. It is found from the four corners of the twin: where they come to lie.
"""
from __future__ import annotations

import math

import numpy as np
from scipy import ndimage as ndi
from scipy import optimize

from tools.steamwoven_ui.items import item_core as core

ANGLES = 24                             # directions tried, each plain and mirrored
KEEP = 4                                # of them that go on to the fine fit
APART = 4                               # units between the corners of two different turns
PAD = 18                                # units round the wanted picture: what sticks out of its frame counts against the fit
OVER = 3                                # samples a side of a master pixel, averaged: the one resampling
LIGHTS, LIGHT = (0.5, 1.5), 0.4         # what the light counts against the outline: in the rough search (both are tried) and in the fine fit
LIGHT_VOTE = 0.1                        # what a light that agrees counts when two turns fit nearly alike (a blade is nearly the same mirrored)
DARK, GAIN, FLOOR = 12.0, (0.8, 1.8), 0.5       # levels, times, share: `relight`
GLINT = 60                              # levels a pixel of the original stands over the light round it: a glint
WENT_DARK = 2                           # units: `went_dark`
ENDS, MARGIN = 1.5, 0.15                # units: an end that sticks out so far is brought in, to this distance from the frame
BEYOND = 6.0                            # times that what lies beyond the frame counts: `settle`
FINE = 1.0                              # units: the second, finer pass of the light
BEND = 0.35                             # the most the far side may shrink against the near one; more is another view, not the same drawing
SAME = {"overlap": 0.85, "outline_p95": 1.25}      # the two originals are one drawing: overlap at least, outline (units) at most. The light is only told: it stays where it was when the item turns


def homography(size: tuple[int, int], corners: np.ndarray) -> np.ndarray:
    """The matrix that brings the corners of a `size` (w, h) picture, clockwise from the upper left, to `corners`."""
    w, h = size
    rows, right = [], []
    for (x, y), (u, v) in zip(((0, 0), (w, 0), (w, h), (0, h)), corners):
        rows += [[x, y, 1, 0, 0, 0, -u * x, -u * y], [0, 0, 0, x, y, 1, -v * x, -v * y]]
        right += [u, v]
    return np.append(np.linalg.solve(np.array(rows, float), np.array(right, float)), 1).reshape(3, 3)


def moved(matrix: np.ndarray, points: np.ndarray) -> np.ndarray:
    p = np.column_stack([points, np.ones(len(points))]) @ matrix.T
    return p[:, :2] / p[:, 2:]


def sample(source: np.ndarray, step: float, matrix: np.ndarray, shape: tuple[int, int], out_step: float, origin: float = 0.0) -> np.ndarray:
    """`source` (channels last, `step` px a unit) through `matrix` into `shape` px at `out_step` px a unit; `origin` units lie before the frame. What the matrix turns behind the eye is empty."""
    yy, xx = np.meshgrid((np.arange(shape[0]) + 0.5) / out_step - origin, (np.arange(shape[1]) + 0.5) / out_step - origin, indexing="ij")
    p = np.linalg.inv(matrix) @ np.stack([xx.ravel(), yy.ravel(), np.ones(xx.size)])
    depth = np.where(np.abs(p[2]) < 1e-9, 1e-9, p[2])
    at = [(p[1] / depth * step - 0.5).reshape(shape), (p[0] / depth * step - 0.5).reshape(shape)]
    return np.stack([ndi.map_coordinates(source[..., c], at, order=1, mode="constant") for c in range(source.shape[-1])], -1)


def _planes(a: np.ndarray) -> np.ndarray:
    """Shape and light (premultiplied), 0..1."""
    p = core.premultiplied(a)
    return np.dstack([a[..., 3] / 255, p[..., :3] @ core.LUM / 255])


def _spread_of(a: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Middle, axes (columns, the long one first) and spread along them of an item's shape."""
    yy, xx = np.nonzero(a[..., 3] > 127)
    points = np.column_stack([xx, yy]) + 0.5
    values, axes = np.linalg.eigh(np.cov(points.T))
    return points.mean(0), axes[:, ::-1], np.sqrt(values[::-1])


def _improve(source, target, size, flat, sigma, scale, affine, skip, rounds, light):
    """One least-squares step from the corners `flat`. Both pictures are made equally soft in the wanted picture's units."""
    corners = np.array(((0, 0), (size[0], 0), size, (0, size[1])), float)
    soft = ndi.gaussian_filter(source, (sigma / scale, sigma / scale, 0))
    goal = ndi.gaussian_filter(target, (sigma, sigma, 0))
    goal = goal[skip // 2::skip, skip // 2::skip]          # every `skip`-th unit
    norm = np.sqrt((goal[..., 0] ** 2).sum())
    shape, origin = goal.shape[:2], PAD - (skip // 2 + 0.5) + skip / 2

    def cost(eight):
        matrix = homography(size, eight.reshape(4, 2))
        if (np.column_stack([corners, np.ones(4)]) @ matrix[2]).min() <= 0.05:
            return np.full(goal.size, 10.0)
        off = sample(soft, 1, matrix, shape, 1 / skip, origin) - goal
        off[..., 1] *= light
        return off.ravel() / norm

    full = (lambda six: np.concatenate([six, six[0:2] + six[4:6] - six[2:4]])) if affine else (lambda eight: eight)      # three corners move, the fourth follows
    found = optimize.least_squares(lambda free: cost(full(free)), flat[:6] if affine else flat, diff_step=1e-3, max_nfev=rounds)
    return full(found.x), 2 * found.cost


def _target(wanted: np.ndarray) -> np.ndarray:
    return np.pad(_planes(wanted), ((PAD, PAD), (PAD, PAD), (0, 0)))


def fit(twin: np.ndarray, wanted: np.ndarray, angles: int = ANGLES) -> np.ndarray:
    """The matrix that lays the original `twin` over the original `wanted`: every direction roughly, plain and mirrored, then the best ones finely."""
    h, w = twin.shape[:2]
    source, target = _planes(twin), _target(wanted)
    corners = np.array(((0, 0), (w, 0), (w, h), (0, h)), float)
    (c0, axes0, r0), (c1, axes1, r1) = _spread_of(twin), _spread_of(wanted)
    size = math.sqrt(r1.prod() / r0.prod())

    def improve(flat, sigma, affine, skip, rounds, light):
        return _improve(source, target, (w, h), flat, sigma, size, affine, skip, rounds, light)

    turns = []
    for flip in (1, -1):
        turns += [np.array([[math.cos(a), -math.sin(a)], [math.sin(a), math.cos(a)]]) @ np.diag([flip, 1]) * size for a in 2 * math.pi * np.arange(angles) / angles]
        turns += [axes1 @ np.diag([end * r1[0] / r0[0], end * flip * r1[1] / r0[1]]) @ axes0.T for end in (1, -1)]      # a long item: axis on axis, each with its own scale
    best = []
    for light in LIGHTS:
        starts = [improve(((corners - c0) @ turn.T + c1).ravel(), 3.0, True, 3, 12, light) for turn in turns]
        chosen: list[np.ndarray] = []
        for flat, _ in sorted(starts, key=lambda s: s[1]):                       # only different turns: many starts end in the same one
            if len(chosen) < KEEP and all(np.abs(flat - other).mean() > APART for other in chosen):
                chosen.append(flat)
        for flat in chosen:
            for sigma, affine, rounds in ((1.5, True, 12), (1.5, False, 40), (0.7, False, 30)):
                flat, _ = improve(flat, sigma, affine, 1, rounds, LIGHT)
            matrix = homography((w, h), flat.reshape(4, 2))
            numbers = measure(twin, wanted, matrix)["numbers"]
            best.append((numbers["overlap"] + LIGHT_VOTE * numbers["light"], len(best), matrix))
    return max(best)[2]


def describe(matrix: np.ndarray, size: tuple[int, int]) -> dict:
    """The turn in words a reader can check: angle, mirrored or not, the two scales at the middle, the slant between them, how much the far side shrinks."""
    w, h = size
    mid = np.array([w / 2, h / 2])
    a, b, c = moved(matrix, np.array([mid, mid + [0.01, 0], mid + [0, 0.01]]))
    across, along = (b - a) / 0.01, (c - a) / 0.01
    depth = np.column_stack([((0, 0), (w, 0), (w, h), (0, h)), np.ones(4)]) @ matrix[2]
    mirrored = across[0] * along[1] - across[1] * along[0] < 0
    cosine = across @ along / max(np.linalg.norm(across) * np.linalg.norm(along), 1e-9)
    return {"angle": round(math.degrees(math.atan2(-along[0], along[1])), 1), "mirrored": bool(mirrored), "scale_across": round(float(np.linalg.norm(across)), 3),
            "scale_along": round(float(np.linalg.norm(along)), 3), "slant": round(90 - math.degrees(math.acos(np.clip(cosine, -1, 1))), 1),
            "far_side": round(float(depth.min() / depth.max()), 3)}


def measure(twin: np.ndarray, wanted: np.ndarray, matrix: np.ndarray) -> dict:
    """How far the two originals agree under `matrix`: outline, light and colour; `gates` names what says that they are two drawings."""
    shape = wanted.shape[:2]
    laid = np.clip(core.straight(average(core.premultiplied(twin), 1, matrix, shape, core.K, OVER)), 0, 255)
    solid = wanted[..., 3] > 127
    small = core.boxed(laid, core.K)
    mask = small[..., 3] > 127
    both = core.material(wanted) * mask
    soft = [core._spread((p[..., :3] @ core.LUM)[..., None].repeat(3, -1), both, 1.0)[..., 0] for p in (small, wanted)]
    inside = both > 0.5
    alike = float(np.corrcoef(soft[0][inside], soft[1][inside])[0, 1]) if inside.sum() > 9 else 0.0
    numbers = {**describe(matrix, (twin.shape[1], twin.shape[0])), "overlap": round(float((mask & solid).sum() / max((mask | solid).sum(), 1)), 3),
               "outline_p95": round(core.outline_distance(laid[..., 3], solid), 2), "light": round(alike, 2), "colour": round(core.colour_distance(laid, wanted), 1)}
    gates = [f"overlap {numbers['overlap']} (at least {SAME['overlap']})"] if numbers["overlap"] < SAME["overlap"] else []
    gates += [f"outline {numbers['outline_p95']} units off (limit {SAME['outline_p95']})"] if numbers["outline_p95"] > SAME["outline_p95"] else []
    gates += [f"the far side is {numbers['far_side']} of the near one: another view"] if numbers["far_side"] < 1 - BEND else []
    return {"numbers": numbers, "gates": gates}


def average(planes: np.ndarray, step: float, matrix: np.ndarray, shape: tuple[int, int], out_step: int, over: int) -> np.ndarray:
    h, w = shape
    fine = sample(planes, step, matrix, (h * out_step * over, w * out_step * over), out_step * over)
    return fine.reshape(h * out_step, over, w * out_step, over, planes.shape[-1]).mean((1, 3))


def settle(new: np.ndarray, step: int, matrix: np.ndarray, wanted: np.ndarray) -> np.ndarray:
    """The last touch with the new picture itself, whose outline is not the original's pixel steps: size and place alone, upright, so nothing tilts. A part beyond the frame costs much:
    a guard or a pommel keeps its end."""
    small, target = _planes(core.boxed(new, step))[..., :1], _target(wanted)[..., :1]
    frame = np.full(target.shape, BEYOND)
    frame[PAD:-PAD, PAD:-PAD] = 1
    middle = np.array(wanted.shape[1::-1]) / 2

    def moved_by(four):
        sx, sy, tx, ty = four / np.array([50, 50, 1, 1])                        # steps of the solver of one size: a fiftieth of the size, a unit of place
        return np.array([[sx, 0, middle[0] * (1 - sx) + tx], [0, sy, middle[1] * (1 - sy) + ty], [0, 0, 1]]) @ matrix

    goal = ndi.gaussian_filter(target, (0.5, 0.5, 0))
    cost = lambda four: ((ndi.gaussian_filter(sample(small, 1, moved_by(four), target.shape[:2], 1, PAD), (0.5, 0.5, 0)) - goal) * frame).ravel()
    return _inside(new, step, moved_by(optimize.least_squares(cost, np.array([50.0, 50.0, 0, 0]), diff_step=2e-3, x_scale=1.0, max_nfev=40).x), wanted.shape[1::-1])


def _inside(new: np.ndarray, step: int, matrix: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    """An end that still sticks out by at most `ENDS` units is brought in, the other end stays where it is. More stays: there the frame of the original cuts the item too."""
    yy, xx = np.nonzero(new[..., 3] > 127)
    points = moved(matrix, np.column_stack([xx + 0.5, yy + 0.5]) / step)
    change = np.eye(3)
    for axis in (0, 1):
        low, high = points[:, axis].min(), points[:, axis].max()
        if low < -ENDS or high > size[axis] + ENDS:
            continue
        new_low, new_high = max(low, MARGIN), min(high, size[axis] - MARGIN)
        change[axis, axis] = (new_high - new_low) / (high - low)
        change[axis, 2] = new_low - low * change[axis, axis]
    return change @ matrix


def relight(master: np.ndarray, wanted: np.ndarray, sigma: float) -> np.ndarray:
    """The wanted original's light and colour over `sigma` units, with the strokes of the drawing on it. A stroke is taken against the drawing's own broad light and made stronger or weaker
    with the new light; it darkens a place to no less than `FLOOR` of it, so what the original lights never turns black under a highlight that lay elsewhere in the twin."""
    small = core.boxed(master, core.K)
    weight = core.material(wanted) * (small[..., 3] / 255)
    want, have = (np.stack([ndi.zoom(c, core.K, order=1, grid_mode=True, mode="nearest") for c in np.moveaxis(core._spread(p[..., :3], weight, sigma), -1, 0)], -1) for p in (wanted, small))
    gain = np.clip((want @ core.LUM + DARK) / (have @ core.LUM + DARK), *GAIN)[..., None]
    glint = np.maximum(wanted[..., :3] @ core.LUM - core._spread(wanted[..., :3], weight, sigma) @ core.LUM - GLINT, 0) * (wanted[..., 3] > 127)
    near = ndi.zoom(np.clip(ndi.gaussian_filter(glint, 0.8) / 12, 0, 1), core.K, order=1, grid_mode=True, mode="nearest")[..., None]
    stroke = (master[..., :3] - have) * gain
    stroke = np.where(stroke > 0, stroke * (1 + near), stroke)                    # studs and edges that the drawing has already, where the original sparkles
    out = master.copy()
    out[..., :3] = np.where(master[..., 3:] > 0, np.clip(np.maximum(want + stroke, FLOOR * want), 0, 255), 0)
    return out


def went_dark(master: np.ndarray, wanted: np.ndarray) -> int:
    """Units that the original lights and the drawing leaves black: the mean colour over 1.5 units does not see them."""
    small = core.boxed(master, core.K)
    return int(((wanted[..., 3] > 127) & (wanted[..., :3] @ core.LUM > 40) & (small[..., :3] @ core.LUM < 12) & (small[..., 3] > 204)).sum())


def without_cold(master: np.ndarray, wanted: np.ndarray) -> np.ndarray:
    """No place greener or bluer against its red than the wanted original within two units: light taken off gold or brown leaves green and violet in the shade."""
    out = master.copy()
    for channel in (1, 2):
        lean = lambda a: a[..., channel] - a[..., 0]
        most = ndi.maximum_filter(np.where(wanted[..., 3] > 127, lean(wanted), -255), 5)
        out[..., channel] -= np.maximum(lean(out) - ndi.zoom(most, core.K, order=1, grid_mode=True, mode="nearest"), 0)
    return np.clip(out, 0, 255)


def make(new: np.ndarray, step: int, matrix: np.ndarray, wanted: np.ndarray) -> tuple[np.ndarray, dict]:
    """The accepted picture `new` of the twin (`step` px a unit of the twin's original) through `matrix`: one resampling, then the wanted original's light instead of the twin's
    (its highlights do not turn with the item), and the checks of every master."""
    matrix = settle(new, step, matrix, wanted)
    out = np.clip(core.straight(average(core.premultiplied(new), step, matrix, wanted.shape[:2], core.K, OVER)), 0, 255)
    out[out[..., 3] < 3] = 0
    out[out[..., 3] > 252, 3] = 255
    out = relight(relight(out, wanted, core.COLOUR_SIGMA), wanted, FINE)
    out = without_cold(core.without_new_tints(core.lift_lights(out, wanted), wanted), wanted)
    result = core.check(out, wanted)
    result["numbers"]["went_dark"] = went_dark(out, wanted)
    if result["numbers"]["went_dark"] > WENT_DARK:
        result["gates"].append(f"{result['numbers']['went_dark']} units that the original lights are black")
    return out, result
