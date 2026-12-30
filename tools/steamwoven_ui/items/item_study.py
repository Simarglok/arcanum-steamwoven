"""ARC-UI-6177: synthetic items for the item tools, and the study of how many small ones one generated picture may hold (docs/ui/item-picture-recipe.md).

    python3 -B tools/steamwoven_ui/items/item_batch.py study [--part N/M]

Nothing of the game is read. An item is drawn by rule (outline, material with scratches, one thin part, light from the upper left) at any scale: at 1 px a unit with a dark rim it
stands for the original, at the sheet's scale on the flat ground, moved and scaled a little, for what a generator returns. So the study measures the layout, the cut and the
resampling; how well a generator PAINTS a small cell only the pilot shows.
"""
from __future__ import annotations

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

from tools.steamwoven_ui.items import item_core as core

SHAPES = ("flask", "ring", "blade", "gear")
FINE = 16                               # px a unit of the drawn truth


def truth(shape: str, size: tuple[int, int], texture: bool = True, seed: int = 0) -> np.ndarray:
    """A crisp RGBA picture of the item at `FINE` px a unit."""
    w, h = size
    yy, xx = np.mgrid[0:h * FINE, 0:w * FINE]
    u, v = (xx + 0.5) / (w * FINE) * 2 - 1, (yy + 0.5) / (h * FINE) * 2 - 1
    unit = 2 / min(w, h)
    if shape == "flask":
        mask = ((u / 0.96) ** 2 + ((v - 0.35) / 0.63) ** 2 < 1) | ((np.abs(u) < 0.3) & (v < 0) & (v > -0.98))
        colour = np.where((v < -0.7)[..., None], (150, 110, 60), (170, 40, 45))
    elif shape == "ring":
        radius = np.hypot(u, v)
        mask = (radius < 0.97) & (radius > 0.62)
        colour = np.full(mask.shape + (3,), (190, 150, 70))
    elif shape == "blade":
        mask = ((np.abs(u) < 0.45 * np.minimum(1, (0.99 - v) / 0.5)) & (v > -0.3)) | ((np.abs(v + 0.36) < 0.08) & (np.abs(u) < 0.97)) | ((np.abs(u) < 0.25) & (v < -0.3) & (v > -0.98))
        colour = np.where((v < -0.28)[..., None], (110, 70, 45), (165, 170, 180))
    else:
        angle, radius = np.arctan2(v, u), np.hypot(u, v)
        mask = (radius < 0.78 + 0.19 * (np.sin(9 * angle) > 0)) & (radius > 0.25) & ~((radius > 0.36) & (radius < 0.36 + unit * 1.2) & (np.abs(angle) < 2.2))
        colour = np.full(mask.shape + (3,), (150, 105, 70))
    depth = np.clip(ndi.distance_transform_edt(np.pad(mask, 1))[1:-1, 1:-1] / FINE / 3, 0, 1)
    light = 0.55 + 0.45 * depth - 0.22 * (u + v)
    if texture:
        rng = np.random.default_rng(seed + SHAPES.index(shape))
        noise = ndi.gaussian_filter(rng.standard_normal(mask.shape), (0.14 * FINE, 0.8 * FINE)) + 0.8 * ndi.gaussian_filter(rng.standard_normal(mask.shape), 0.22 * FINE)
        light = light * (1 + 0.17 * noise / noise.std())
    rgb = np.clip(colour * light[..., None], 0, 255)
    return np.dstack([rgb, 255.0 * mask])


def original(drawn: np.ndarray) -> np.ndarray:
    """The game's small picture of it: 1 px a unit, hard edge, the edge pixels mixed with black."""
    small = core.boxed(drawn, FINE)
    alpha = small[..., 3]
    rgb = small[..., :3] * np.clip(alpha / 255, 0, 1)[..., None]
    solid = alpha > 60
    rim = solid & ~ndi.binary_erosion(np.pad(solid, 1), np.ones((3, 3)))[1:-1, 1:-1]
    rgb = np.where(rim[..., None], rgb * 0.45, rgb)
    return np.dstack([np.where(solid[..., None], np.rint(rgb), 0), 255.0 * solid])


def generated(drawings: list[np.ndarray], places: list[dict], canvas: tuple[int, int], key: str = "green", shift: float = 0.0, scale: float = 0.0, outline: bool = False, seed: int = 1) -> Image.Image:
    """The sheet a generator might return: each item up to `shift` (share of its longer side) off its place and up to `scale` larger or smaller."""
    rng = np.random.default_rng(seed)
    out = np.empty((canvas[1], canvas[0], 3))
    out[:] = core.KEYS[key]
    for drawing, at in zip(drawings, places):
        x, y, w, h = at["box"]
        grow = 1 + scale * rng.choice((-1, 1))
        dx, dy = (shift * max(w, h) * rng.choice((-1, 1)) for _ in range(2))
        nw, nh = round(w * grow), round(h * grow)
        x0, y0 = round(x + (w - nw) / 2 + dx), round(y + (h - nh) / 2 + dy)
        p = core.premultiplied(drawing).astype(np.float32)
        small = np.stack([np.asarray(Image.fromarray(p[..., c], "F").resize((nw, nh), Image.BOX), float) for c in range(4)], -1)
        alpha = small[..., 3:] / 255
        if outline:
            solid = np.pad(alpha[..., 0] > 0.5, 1)
            near = ndi.distance_transform_edt(solid)[1:-1, 1:-1] < 1.2 * at["scale"]
            small[..., :3] = np.where(near[..., None], small[..., :3] * 0.06, small[..., :3])
        sx, sy = max(0, -x0), max(0, -y0)
        ex, ey = min(nw, canvas[0] - x0), min(nh, canvas[1] - y0)
        room = out[y0 + sy:y0 + ey, x0 + sx:x0 + ex]
        room[:] = room * (1 - alpha[sy:ey, sx:ex]) + small[sy:ey, sx:ex, :3]
    noise = rng.normal(0, 1.5, out.shape)
    return Image.fromarray(np.clip(np.rint(out + noise), 0, 255).astype(np.uint8), "RGB")


def ideal_detail(drawing: np.ndarray) -> float:
    return core.detail(core.boxed(drawing, FINE // core.K))


CASES = [(grid, size, drift) for grid, sizes in (((1, 1), (28, 56)), ((2, 1), (56,)), ((2, 2), (28, 56)), ((3, 2), (28, 48, 56)), ((4, 3), (28, 36, 56))) for size in sizes for drift in (0.0, 0.06, 0.12)]


def study(part: int = 0, parts: int = 1, say=print) -> list[dict]:
    """Per grid, item size and drift: how many items pass every check, and the mean overlap, outline distance and share of the true fine detail that is left."""
    rows = []
    for grid, size, drift in CASES[part::parts]:
        canvas = core.GRID_CANVAS
        count = grid[0] * grid[1]
        sizes = [(size, size) if SHAPES[n % 4] != "blade" else (max(size // 2, 12), size) for n in range(count)]
        drawn = [truth(SHAPES[n], s) for n, s in enumerate(sizes[:4])]          # the four shapes; further cells repeat them
        small = [original(d) for d in drawn]
        drawings, originals = [drawn[n % 4] for n in range(count)], [small[n % 4] for n in range(count)]
        places = core.place(sizes, grid, canvas)
        row = {"grid": f"{grid[0]}x{grid[1]}", "unit_size": size, "px_a_unit": min(p["scale"] for p in places), "drift": drift, "items": count, "passed": 0}
        try:
            alone = core.cut_apart(generated(drawings, places, canvas, shift=drift, scale=drift / 2, seed=7), places, canvas)
        except core.ItemPictureError as error:
            row["refused"] = str(error)
            rows.append(row)
            say(row)
            continue
        kept, seen = [], []
        for n in range(min(count, 4)):
            master, report = core.make_master(alone[n], places[n], originals[n], canvas)
            seen.append(report)
            kept.append(report["detail"] / ideal_detail(drawings[n]))
            row["passed"] += not report["failures"]
        row |= {"measured": len(seen), "overlap": round(float(np.mean([r["overlap"] for r in seen])), 3), "outline_p95": max(r["outline_p95"] for r in seen),
                "detail_kept": round(min(kept), 2), "failures": sorted({f for r in seen for f in r["failures"]})}
        rows.append(row)
        say(row)
    return rows
