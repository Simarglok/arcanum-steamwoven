"""ARC-UI-6635: the edge of an item picture against the HD pack's outline rule (docs/ui/item-picture-recipe.md, "An edge outside the outline"). The import clears ink more than one original
pixel outside the original's outline and refuses a picture where that would leave a step. `steps` measures what the import would clear and what of it shows; `fit` brings the edge inside by a
smooth shift of the surface, so nothing is cut off. numpy and scipy; run through `item_batch.py edge`.
"""
from __future__ import annotations

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

from tools.steamwoven_ui.items import item_core as core

FAINT = 24                              # alpha up to this may stay outside: the import clears it and nobody sees it
SCREEN = 0.6                            # screen pixels a master pixel at 2560x1440 (2.4 a unit)
GROUND = np.array([17.0, 16.0, 14.0])   # the dark ground of a cell
SEEN = 20.0                             # levels of light a screen pixel changes by, to be counted
ROUNDS = 80
REACH = (7.0, 12.0, 18.0, 26.0)         # master pixels: the least width of the pull, tried from the narrowest
SQUEEZED = 0.5                          # the least the surface may be squeezed to: a narrower pull that does more gives way to a wider one
EIGHT = np.ones((3, 3), bool)


def allowed(original: np.ndarray) -> np.ndarray:
    """Where the pack keeps ink, in master pixels: the original's outline and one original pixel round it (`HdAlphaCheck`, masked)."""
    return np.kron(ndi.binary_dilation(original[..., 3] >= 128, EIGHT), np.ones((core.K, core.K), bool))


def imported(master: np.ndarray, original: np.ndarray) -> np.ndarray:
    """The picture as the import leaves it."""
    out = master.copy()
    out[~allowed(original)] = 0
    return out


def on_screen(picture: np.ndarray) -> np.ndarray:
    """The light of the picture on the dark ground at the size of the game, 2560x1440."""
    p = core.premultiplied(picture.astype(float))
    size = (round(picture.shape[1] * SCREEN), round(picture.shape[0] * SCREEN))
    p = np.dstack([np.asarray(Image.fromarray(p[..., c].astype("f4")).resize(size, Image.BILINEAR)) for c in range(4)])
    return (p[..., :3] + GROUND * (1 - p[..., 3:] / 255)) @ [0.2126, 0.7152, 0.0722]


def largest(mask: np.ndarray) -> int:
    lab, n = ndi.label(mask, EIGHT)
    return int(ndi.sum(mask, lab, range(1, n + 1)).max()) if n else 0


def longest(mask: np.ndarray) -> int:
    """The longer side of the longest connected patch: the import refuses a patch of `core.K` or more (`HdItemImport.LongestStep`)."""
    return max((max(s.stop - s.start for s in box) for box in ndi.find_objects(ndi.label(mask, EIGHT)[0])), default=0)


def steps(master: np.ndarray, kept: np.ndarray) -> dict:
    """What `kept` lost against `master`: `cleared` pixels, the longest `step` of ink at least half opaque (master pixels), and the largest patch of screen pixels that changed (`seen`)."""
    gone = (master[..., 3] > 0) & (kept[..., 3] == 0)
    return {"cleared": int(gone.sum()), "step": longest(gone & (master[..., 3] >= 128)), "seen": largest(np.abs(on_screen(master) - on_screen(kept)) > SEEN)}


def shifted(master: np.ndarray, shift: np.ndarray) -> np.ndarray:
    """The master drawn through the shift (rows, columns), in one resampling; what does not move keeps its bytes."""
    grid = np.mgrid[:master.shape[0], :master.shape[1]] + shift
    p = core.premultiplied(master.astype(float))
    p = np.stack([ndi.map_coordinates(p[..., c], grid, order=3, mode="constant") for c in range(4)], -1)
    p[..., 3] = p[..., 3].clip(0, 255)
    out = core.straight(p).clip(0, 255).round().astype(np.uint8)
    out[out[..., 3] == 0] = 0
    still = np.hypot(*shift) < 0.02
    out[still] = master[still]
    return out


def fit(master: np.ndarray, original: np.ndarray, reaches: tuple[float, ...] = REACH) -> tuple[np.ndarray, dict]:
    """`pulled` with the narrowest reach that squeezes the surface no more than `SQUEEZED`, else the one that squeezes it least."""
    tries = []
    for reach in reaches:
        tries.append(pulled(master, original, reach))
        if not tries[-1][1]["left"] and tries[-1][1]["fold"] >= SQUEEZED:
            return tries[-1]
    return min(tries, key=lambda t: (t[1]["left"] > 0, -t[1]["fold"]))


def pulled(master: np.ndarray, original: np.ndarray, reach: float) -> tuple[np.ndarray, dict]:
    """The master (RGBA bytes) with every edge that shows brought inside the outline rule. Each patch outside pulls the surface round it inwards, a little at a time and fading over a wide
    bell, always resampled from the master itself. `most` is the largest shift in master pixels, `fold` the least the surface is squeezed to (1 untouched; at 0 it would fold over)."""
    ok = allowed(original)
    far, near = ndi.distance_transform_edt(~ok, return_indices=True)
    grid = np.mgrid[:ok.shape[0], :ok.shape[1]].astype(float)
    shift, out = np.zeros_like(grid), master
    for _ in range(ROUNDS):
        lab, n = ndi.label((out[..., 3] > FAINT) & ~ok, EIGHT)
        if not n:
            break
        for k in range(1, n + 1):
            y, x = np.nonzero(lab == k)
            weight = far[y, x]
            pull = ((np.stack([y, x]) - near[:, y, x]) * weight).sum(1) / weight.sum()
            spread = max(reach, 0.7 * max(np.ptp(y), np.ptp(x)))
            cy, cx = (y * weight).sum() / weight.sum(), (x * weight).sum() / weight.sum()
            shift += pull[:, None, None] * 0.25 * np.exp(-((grid[0] - cy) ** 2 + (grid[1] - cx) ** 2) / (2 * spread ** 2))
        out = shifted(master, shift)
    (yy, yx), (xy, xx) = np.gradient(shift[0]), np.gradient(shift[1])
    return out, {"reach": reach, "most": round(float(np.hypot(*shift).max()), 2), "fold": round(float(((1 + yy) * (1 + xx) - yx * xy).min()), 2), "left": int(((out[..., 3] > FAINT) & ~ok).sum())}
