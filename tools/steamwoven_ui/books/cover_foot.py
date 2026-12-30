"""The flaps of the green book's cover (art 477, `sheet.bookbackground`): even weave over the HD pack's repairs and out to the rim (ARC-UI-6055: the lower flap, ARC-UI-6100: the other three).

The pack's drawing has straight joins in the lower flap where two patches of weave meet, and its outermost ring cannot be used (the pack's wood is mixed into it), so `reading_backdrop.clean_edge` pulls the
last clean row outward: threads stretched to the rim. Here pieces of the flap's own clean weave are laid over both, each the one whose threads fit the cloth it joins best, cut along the line where the
two differ least. The thread's own light and dark is taken from a piece (`dyed`: its colour too); the slow light and colour stay the place's. `red_cover.without_smears` (ARC-UI-5978) does the same by one fixed shift; this
flap is too short in clean weave for one shift to fit. Used by `reading_backdrop.py`; needs numpy and scipy (the private venv of `schematic.py`).
"""
from __future__ import annotations

from dataclasses import dataclass, replace

import numpy as np
from scipy import ndimage as ndi

LUMA = np.array([0.299, 0.587, 0.114])
LIGHT = (0.9, 4.0)                               # units down and along: slower than this is the place's light, faster is its thread
JOIN = 1.25                                      # units: how wide a piece overlaps the cloth it joins
PIECE = 9.0                                      # units: the length of a piece along the rim


@dataclass(frozen=True)
class Foot:
    """One flap, all in units of the art. For the left and right flap read columns for rows and rows for columns."""
    clean: tuple[float, float]                   # rows of the flap whose weave is whole, the one nearer the pages first
    end: float                                   # the row the cloth is carried to, just past the rim
    rims: tuple[tuple[tuple[float, float], tuple[tuple[float, float], ...]], ...]      # columns whose rim is laid anew, and the columns their pieces may come from
    joins: tuple[tuple[float, float], ...] = ()  # columns of the pack's own joins, covered over the whole clean height
    lent: tuple[tuple[float, float], ...] = ()   # the columns the pieces for the joins may come from
    side: str = "lower"                          # which flap: lower, upper, left or right
    dyed: bool = False                           # each thread keeps the colour it has in its piece (a bright thread is paler), else the place's
    fade: tuple[float, float] | None = None      # columns over which the mended rim gives way to the drawing's own


def cut_line(error: np.ndarray) -> np.ndarray:
    """For each row the column of the cheapest unbroken way down through `error`."""
    cost = error.copy()
    for y in range(1, len(cost)):
        before = np.pad(cost[y - 1], 1, constant_values=np.inf)
        cost[y] += np.minimum(np.minimum(before[:-2], before[1:-1]), before[2:])
    line = np.empty(len(cost), int)
    line[-1] = int(np.argmin(cost[-1]))
    for y in range(len(cost) - 2, -1, -1):
        low = max(line[y + 1] - 1, 0)
        line[y] = low + int(np.argmin(cost[y, low:line[y + 1] + 2]))
    return line


def lay(thread: np.ndarray, at: tuple[int, int, int, int], join: tuple[int, int, int], sources: list[tuple[int, int, int, int]], used: list[tuple[int, int]], apart: int, dye: np.ndarray) -> None:
    """The best piece laid into `thread` (changed in place) at rows y0..y1, columns x0..x1. `join`: how many px at its top, left and right lie over known cloth; `sources`: where the
    piece's upper left corner may lie (rows y0..y1, columns x0..x1); `used`: the corners taken before, kept `apart` px from, so no piece stands beside its twin; `dye`: the
    threads' own colours, laid with them."""
    y0, y1, x0, x1 = at
    height, width = y1 - y0, x1 - x0
    top, left, right = join
    known = np.zeros((height, width), bool)
    known[:top], known[:, :left] = True, True
    if right:
        known[:, -right:] = True
    here = thread[y0:y1, x0:x1].copy()
    best = None
    wanted = here[known]
    for a0, a1, b0, b1 in sources:
        if b1 < b0:
            continue
        for a in range(a0, a1 + 1):
            views = np.lib.stride_tricks.sliding_window_view(thread[a:a + height, b0:b1 + width], width, axis=1)      # rows, first columns, columns
            misses = np.square(views.transpose(1, 0, 2)[:, known] - wanted).sum(1)
            for u, v in used:
                if abs(a - u) < apart:
                    misses[max(v - apart + 1 - b0, 0):max(v + apart - b0, 0)] = np.inf
            b = int(np.argmin(misses))
            if np.isfinite(misses[b]) and (best is None or misses[b] < best[0]):
                best = (float(misses[b]), a, b0 + b)
    if best is None:
        raise ValueError("no clean weave to take a piece from")
    _, a, b = best
    used.append((a, b))
    piece = thread[a:a + height, b:b + width].copy()
    error = np.square(piece - here)
    take = np.ones((height, width), bool)
    yy, xx = np.mgrid[0:height, 0:width]
    if left:
        take &= xx >= cut_line(error[:, :left])[:, None]
    if right:
        take &= xx < width - cut_line(error[:, ::-1][:, :right])[:, None]
    if top:
        take &= yy >= cut_line(error[:top].T)[None, :]
    share = ndi.gaussian_filter(np.pad(take.astype(float), 2, mode="edge"), 0.5)[2:-2, 2:-2]      # half a pixel soft, as the drawing's own edges are
    thread[y0:y1, x0:x1] = here * (1 - share) + piece * share
    dye[y0:y1, x0:x1] = dye[y0:y1, x0:x1] * (1 - share[..., None]) + dye[a:a + height, b:b + width] * share[..., None]


def even_foot(cloth: np.ndarray, foot: Foot, scale: int) -> np.ndarray:
    """The picture with the flap's joins covered and its weave carried on to the rim."""
    if foot.side != "lower":                     # turned so that the pages lie above the flap and its rim below
        turned = cloth.swapaxes(0, 1) if foot.side in ("left", "right") else cloth
        flip = foot.side in ("upper", "left")
        far = turned.shape[0] / scale
        rows = {"clean": tuple(far - v for v in foot.clean), "end": far - foot.end} if flip else {}
        done = even_foot(turned[::-1] if flip else turned, replace(foot, side="lower", **rows), scale)
        done = done[::-1] if flip else done
        return done.swapaxes(0, 1) if foot.side in ("left", "right") else done

    def px(value: float) -> int:
        return round(value * scale)

    top, last = px(foot.clean[0]), px(foot.clean[1])
    end = px(foot.end)
    flap = cloth[top:last]
    # The place's light and colour: read from the clean rows alone and carried out to the rim.
    slow = np.dstack([ndi.gaussian_filter(np.pad(flap[..., c], ((0, end - last), (0, 0)), mode="reflect"), (LIGHT[0] * scale, LIGHT[1] * scale), mode="nearest") for c in range(3)])
    light = np.maximum(slow @ LUMA, 1e-3)
    luma = cloth[top:end] @ LUMA
    thread = luma / light
    before = thread.copy()
    tint = slow / light[..., None]               # the place's colour at light 1
    dye = cloth[top:end] / np.maximum(luma, 1e-3)[..., None] / np.maximum(tint, 1e-3) if foot.dyed else np.ones(slow.shape)
    changed = np.zeros(thread.shape, bool)
    join, height = px(JOIN), last - top
    used: list[tuple[int, int]] = []
    for left, right in foot.joins:
        x0, x1 = px(left) - join, px(right) + join
        lay(thread, (0, height, x0, x1), (0, join, join), [(0, 0, px(a), px(b) - (x1 - x0)) for a, b in foot.lent], used, join, dye)
        changed[:height, x0:x1] = True
    for (left, right), lent in foot.rims:
        deep = join + end - last
        x = px(left)
        while x < px(right):
            stop = min(x + px(PIECE), px(right))
            x0, x1 = x - join, stop + (join if stop == px(right) else 0)
            lay(thread, (height - join, height - join + deep, x0, x1), (join, join, join if stop == px(right) else 0),
                [(0, height - deep, px(a), px(b) - (x1 - x0)) for a, b in lent], used, px(PIECE / 2), dye)
            changed[height - join:, x0:x1] = True
            x = stop
    out = cloth.copy()
    # Where the thread is the old one the pixel is the old one; else the place's colour, or the thread's own, at the new thread's light.
    new = changed & (np.abs(thread - before) > 1e-9)
    out[top:end][new] = np.clip((thread * light)[..., None] * tint * dye, 0, 255)[new]
    if foot.fade:
        first, stop = (v * scale for v in foot.fade)
        keep = np.clip((np.arange(cloth.shape[1]) + 0.5 - first) / (stop - first), 0, 1)[None, :, None]
        out[top:end] = out[top:end] * (1 - keep) + cloth[top:end] * keep
    return out
