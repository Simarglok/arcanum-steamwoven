#!/usr/bin/env python3
"""ARC-UI-3315: the five count signs of the inventory windows (coins, arrows, bullets, charges, fuel) as one set in one hand.

    python3 -B tools/steamwoven_ui/inventory/count_icons.py build --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/inventory/count_icons.py measure MASTER.png [--local-root DIR]
    python3 -B tools/steamwoven_ui/inventory/count_icons.py fit [--local-root DIR]
    python3 -B tools/steamwoven_ui/inventory/count_icons.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Everything is written only into an ignored `local/` folder.

The master `fixture.count_icons` holds all five signs, 38 x 118 units at 332, 67 of art 221. The objects come from two Codex sheets of one hand (`SHEETS`, pinned) on flat magenta: four are drawn from the
game's larger pictures of the same objects (arts 398 to 401, in the installed pack's HD frames), the coins, drawn second to match, from art 474
(prompts: `prompts/batches/arc-ui-3315-*.txt`). The rest is measured on the original:

- **Object and wood apart.** Art 221 paints the common plank under the signs, so `plank.bare_plank` shows the wood without them; what differs is the sign and its shadow.
- **Place** (`PLACES`): each sign's scale and corner are fitted to the original's (`fit` searches them; the numbers are kept here).
- **Light and colour**: each paint of each sign (grey, red, brown, yellow, blue) gets the original's hue as a whole, then the brightness alone is moved softly (`SMOOTH`) to the original's, so the light from the
  upper left and the dark right sides are the original's and no hue spills over an edge. What is finer than its pixel stays the sheet's, and the original's dither does not come back.
- **Shadow** (`SHADOW`): the original has a soft dark rim round every sign; its width, strength and shift are measured, one rule for all five.

No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy import optimize

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402
from tools.steamwoven_ui.kit import fixtures  # noqa: E402
from tools.steamwoven_ui.materials import plank  # noqa: E402

IDENT = "fixture.count_icons"
ART, ART_X = "221-Inventor", 358                 # the art and its left edge in the window
BOX = (332, 67, 38, 118)                         # the part in the art's units: x, y, width, height
SHEETS = {                                       # below the local folder: file, sha256
    "coins": ("outbox/ARC-UI-3315-coins-r3/coins.png", "6ce6bbb90fa055bd9ebcdbb161e96c5e28c17e0991a4bff5c54dc1246a6c83dd"),
    "set": ("outbox/ARC-UI-3315-count-icons/count-icons.png", "7c708cd835bcdd3ac460dfd0b2045d04ce7db7564bcb0743d0fb4495d6fcd748"),
}
# sign -> its sheet, its box there (px), its columns and rows in the part (units)
SIGNS = {
    "coins": ("coins", (150, 60, 850, 960), (0, 20), (0, 19)),
    "coins, right": ("coins", (870, 260, 1430, 960), (20, 37), (0, 19)),
    "arrows": ("set", (525, 90, 1000, 405), (0, 37), (20, 41)),
    "bullets": ("set", (1070, 110, 1475, 405), (0, 37), (45, 66)),
    "charges": ("set", (395, 610, 645, 945), (0, 37), (68, 89)),
    "fuel": ("set", (835, 625, 1175, 925), (0, 37), (92, 115)),
}
# sign -> units a sheet px across and down, and the units (part) of its sheet box's corner
PLACES = {
    "coins": (0.0181, 0.0176, 7.3314, 2.5098),
    "coins, right": (0.0169, 0.0158, 21.8925, 6.4309),
    "arrows": (0.0662, 0.0672, 2.4211, 23.3696),
    "bullets": (0.0674, 0.0677, 5.0407, 48.0461),
    "charges": (0.0591, 0.0591, 10.6220, 72.1905),
    "fuel": (0.0649, 0.0642, 7.6154, 96.5499),
}
FINE = 12                                        # px a unit while a sign is placed
KEY = (0.10, 0.75)                               # share of magenta: solid below, ground above
SMOOTH = 0.7                                     # units: the softness of the brightness correction
ROUNDS = 4
HUE = (0.75, 1.33)                               # the most a paint's channel is moved
SHADOW = (1.9, 0.86, 0.11, 0.03)                    # units of softness, strength, shift right and down (kept from the first fit; `fit` gives the same within 0.1)
LUMA = np.array([0.299, 0.587, 0.114])


class IconError(Exception):
    """An input the rule cannot use; the message names it."""


def keyed(rgb: np.ndarray) -> np.ndarray:
    """The picture on magenta as premultiplied RGBA (0..255, alpha 0..1), the magenta taken out of the edge."""
    share = np.clip((np.minimum(rgb[..., 0], rgb[..., 2]) - rgb[..., 1]) / 255.0, 0, 1)
    alpha = 1 - np.clip((share - KEY[0]) / (KEY[1] - KEY[0]), 0, 1)
    solid = np.where((alpha >= 1)[..., None], rgb, 0.0)
    near = ndi.distance_transform_edt(alpha < 1, return_distances=False, return_indices=True)
    colour = np.where((alpha >= 1)[..., None], rgb, solid[near[0], near[1]])   # an edge pixel takes the nearest solid colour
    return np.dstack([colour * alpha[..., None], alpha])


def placed(sign: np.ndarray, place, size: tuple[int, int], step: int = FINE) -> np.ndarray:
    """The premultiplied sign laid on a plane of `size` (width, height) units, `step` px a unit."""
    across, down, x, y = place
    width, height = size[0] * step, size[1] * step
    box = tuple(v / s for v, s in zip((-x, -y, size[0] - x, size[1] - y), (across, down, across, down)))
    pad = int(max(-box[0], -box[1], box[2] - sign.shape[1], box[3] - sign.shape[0], 0)) + 2
    wide = np.pad(sign, ((pad, pad), (pad, pad), (0, 0)))
    box = tuple(v + pad for v in box)
    return np.dstack([np.asarray(Image.fromarray(wide[..., c].astype(np.float32), "F").resize((width, height), Image.BOX if step == 1 else Image.BILINEAR, box=box), float) for c in range(4)])


def reduced(plane: np.ndarray, step: int = FINE) -> np.ndarray:
    height, width = plane.shape[0] // step, plane.shape[1] // step
    return plane.reshape(height, step, width, step, -1).mean((1, 3))


def shadow_of(alpha: np.ndarray, rule=SHADOW, step: int = FINE) -> np.ndarray:
    soft, strength, right, down = rule
    return np.clip(ndi.gaussian_filter(ndi.shift(alpha, (down * step, right * step), order=1), soft * step) * strength, 0, 1)


def over(sign: np.ndarray, shade: np.ndarray, wood: np.ndarray) -> np.ndarray:
    return sign[..., :3] + wood * ((1 - shade) * (1 - sign[..., 3]))[..., None]


def materials(colour: np.ndarray) -> list[np.ndarray]:
    """The picture's paints as masks: grey, red, brown, yellow, blue-violet."""
    high, low = colour.max(-1), colour.min(-1)
    r, g, b = np.moveaxis(colour, -1, 0)
    grey = (high - low) < 0.22 * np.maximum(high, 1)
    blue = ~grey & (b >= g) & (b >= 0.9 * r)
    warm = np.where(grey | blue, np.nan, (g - b) / np.maximum(r - b, 1))      # 0 red, 1 yellow
    return [grey, warm < 0.2, (warm >= 0.2) & (warm < 0.55), warm >= 0.55, blue]


def hued(colour: np.ndarray, alpha: np.ndarray, original: np.ndarray) -> np.ndarray:
    """Every paint brought as a whole to the original's hue there: one gain a channel for the paint, none for a paint the original shows too little of."""
    out = colour.copy()
    for paint in materials(colour):
        cover = reduced((paint * alpha)[..., None])[..., 0]
        weight = np.maximum(cover - 0.5, 0)
        if weight.sum() < 1.5:
            continue
        own = (reduced(colour * alpha[..., None] * paint[..., None]) / np.maximum(cover, 1e-3)[..., None] * weight[..., None]).sum((0, 1))
        aim = (original * weight[..., None]).sum((0, 1))
        gain = np.clip((aim / (aim @ LUMA)) / (own / (own @ LUMA)), *HUE)
        share = np.clip(ndi.gaussian_filter(paint.astype(float), FINE / 6), 0, 1)[..., None]
        out *= 1 + (gain - 1) * share
    return out


def corrected(sign: np.ndarray, original: np.ndarray, wood: np.ndarray, shade: np.ndarray, areas=((slice(0, None), slice(0, None)),)) -> np.ndarray:
    """The sign with the original's light and dark: hue by paint in each of the `areas` (`hued`), then brightness alone moved softly, one gain for the three channels, so no colour spills over a paint's edge."""
    alpha = sign[..., 3]
    cover = reduced(alpha[..., None])[..., 0]
    weight = np.kron(np.clip((cover - 0.4) / 0.5, 0, 1), np.ones((FINE, FINE)))
    spread = np.maximum(ndi.gaussian_filter(weight, SMOOTH * FINE), 1e-3)
    colour = np.where(alpha[..., None] > 1e-3, sign[..., :3] / np.maximum(alpha, 1e-3)[..., None], 0)
    for rows, columns in areas:
        big = tuple(slice(part.start * FINE, part.stop and part.stop * FINE) for part in (rows, columns))
        colour[big] = hued(colour[big], alpha[big], original[rows, columns])
    for _ in range(ROUNDS):
        now = reduced(over(np.dstack([colour * alpha[..., None], alpha]), shade, wood)) @ LUMA
        ratio = np.log(np.maximum(original @ LUMA, 4) / np.maximum(now, 4))
        colour = np.clip(colour * np.exp(ndi.gaussian_filter(np.kron(ratio, np.ones((FINE, FINE))) * weight, SMOOTH * FINE) / spread)[..., None], 0, 255)
    return np.dstack([colour * alpha[..., None], alpha])


def sheet(local_root: Path, name: str) -> np.ndarray:
    file, sha = SHEETS[name]
    path = local_root / file
    if not path.is_file():
        raise IconError(f"{path} not found")
    if hashlib.sha256(path.read_bytes()).hexdigest() != sha:
        raise IconError(f"{path} is not the sheet this rule was measured on (sha256 {sha[:12]}...)")
    return np.asarray(Image.open(path).convert("RGB"), float)


def ground(local_root: Path) -> tuple[np.ndarray, np.ndarray]:
    """The part's box in the original and the same wood without the signs, in the art's own tone."""
    x, y, width, height = BOX
    path = local_root / "census" / "frames" / ART / "f0.png"
    if not path.is_file():
        raise IconError(f"{path} not found")
    original = np.asarray(Image.open(path).convert("RGB"), float)[y:y + height, x:x + width]
    wood = plank.bare_plank(local_root)[y:y + height, ART_X + x:ART_X + x + width]
    bare = np.abs((original - wood) @ LUMA) < 12
    bare[:, -1] = False                          # the first column of the number fields' rims
    return original, wood * ((original[bare] * wood[bare]).sum(0) / (wood[bare] ** 2).sum(0))


def signs(local_root: Path) -> dict[str, np.ndarray]:
    sheets = {name: sheet(local_root, name) for name in SHEETS}
    out = {}
    for name, (source, (x0, y0, x1, y1), _, _) in SIGNS.items():
        out[name] = keyed(sheets[source][y0:y1, x0:x1])
        if out[name][0, :, 3].any() or out[name][-1, :, 3].any() or out[name][:, 0, 3].any() or out[name][:, -1, 3].any():
            raise IconError(f"{name}: the sign is cut by its box on the sheet")
    return out


def fit(local_root: Path) -> dict[str, tuple[float, ...]]:
    """The place of every sign where it lies best on the original's (its own tone free), and the one shadow rule."""
    original, wood = ground(local_root)
    places = {}
    cut = signs(local_root)
    for name, sign in cut.items():
        sign = sign.astype(np.float32)
        columns, (first, last) = slice(*SIGNS[name][2]), SIGNS[name][3]
        rows = slice(max(first - 2, 0), last + 3)
        aim, under = original[rows, columns], wood[rows, columns]

        def miss(place):
            x, y = place[2] - columns.start, place[3] - rows.start
            if min(place[:2]) < 0.01:
                return 1e9
            low = placed(sign, (place[0], place[1], x, y), (aim.shape[1], aim.shape[0]), 1)
            a = low[..., 3:]
            terms = np.concatenate([low[..., :3], a], 2)
            total = 0.0
            for c in range(3):                   # gain and offset of the channel are free: only shape and place count
                table = np.stack([terms[..., c].ravel(), a.ravel()], 1)
                wish = (aim[..., c] - under[..., c] * (1 - a[..., 0])).ravel()
                total += ((table @ np.linalg.lstsq(table, wish, rcond=None)[0] - wish) ** 2).sum()
            return total

        best = None
        for dx, dy in ((0, 0), (-1, -1), (1, -1), (-1, 1), (1, 1)):
            start = np.array(PLACES[name]) + (0, 0, dx, dy)
            simplex = np.array([start] + [start + step for step in np.diag((start[0] / 14, start[1] / 14, 0.8, 0.8))])
            found = optimize.minimize(miss, start, method="Nelder-Mead", options={"initial_simplex": simplex, "xatol": 1e-4, "fatol": 1.0, "maxiter": 220})
            if best is None or found.fun < best.fun:
                best = found
        places[name] = tuple(round(float(v), 4) for v in best.x)
    coarse = 4                                   # px a unit are enough for a soft shadow
    alpha = reduced(composed(cut, places)[..., 3:], FINE // coarse)[..., 0]
    far = reduced(alpha[..., None], coarse)[..., 0] < 0.02
    far[:, -1] = False

    def shade_miss(rule):
        shade = reduced(shadow_of(alpha, rule, coarse)[..., None], coarse)
        return float((((original - wood * (1 - shade)) @ LUMA)[far] ** 2).sum()) if 0.3 < rule[0] < 5 and 0 <= rule[1] <= 1.5 else 1e12

    rule = optimize.minimize(shade_miss, (1.5, 0.6, 0.1, 0.1), method="Nelder-Mead", options={"xatol": 0.01, "maxiter": 160}).x
    return {**places, "shadow": tuple(round(float(v), 2) for v in rule)}


def composed(cut: dict[str, np.ndarray], places=None) -> np.ndarray:
    plane = np.zeros((BOX[3] * FINE, BOX[2] * FINE, 4))
    for name, sign in cut.items():
        top = placed(sign, (places or PLACES)[name], (BOX[2], BOX[3]))
        plane = top + plane * (1 - top[..., 3:])
    return plane


def master(plane: np.ndarray, shade: np.ndarray) -> Image.Image:
    """The signs over their shadow, premultiplied while reduced to the master's size, straight again."""
    alpha = plane[..., 3] + shade * (1 - plane[..., 3])
    size = (fixtures.snap(BOX[2]), fixtures.snap(BOX[3]))
    small = np.clip(plank.resized(np.dstack([plane[..., :3], alpha * 255]), size, Image.LANCZOS), 0, 255)
    colour = np.where(small[..., 3:] > 0.5, small[..., :3] * 255 / np.maximum(small[..., 3:], 0.5), 0)
    return Image.fromarray(np.round(np.clip(np.dstack([colour, small[..., 3]]), 0, 255)).astype(np.uint8), "RGBA")


def build(local_root: Path) -> Image.Image:
    original, wood = ground(local_root)
    plane = composed(signs(local_root))
    shade = shadow_of(plane[..., 3])
    areas = [(slice(max(first - 2, 0), last + 3), slice(*columns)) for _, _, columns, (first, last) in SIGNS.values()]
    return master(corrected(plane, original, np.kron(wood, np.ones((FINE, FINE, 1))), shade, areas), shade)


def measure(image: Image.Image, local_root: Path) -> dict[str, dict]:
    """Each sign of a master on the original's wood at the original's size: box, dark and light colour against the original's, and the likeness of the drawing."""
    original, wood = ground(local_root)
    if image.size != fixtures.BY_ID[IDENT].master:
        raise IconError(f"the master is {image.width} x {image.height}, not {fixtures.BY_ID[IDENT].master}")
    rgba = np.asarray(image.convert("RGBA"), float)
    premultiplied = np.dstack([rgba[..., :3] * rgba[..., 3:] / 255, rgba[..., 3]])
    low = plank.resized(premultiplied, (BOX[2], BOX[3]), Image.BOX)
    now = low[..., :3] + wood * (1 - low[..., 3:] / 255)
    out = {}
    for name, (_, _, columns, (first, last)) in SIGNS.items():
        rows = slice(max(first - 1, 0), last + 2)
        a, b, w = (picture[rows, slice(*columns)] for picture in (original, now, wood))
        on = low[rows, slice(*columns), 3] > 200
        key = a @ LUMA
        dark, light = (on & (key <= np.percentile(key[on], 35))), (on & (key >= np.percentile(key[on], 65)))
        report = {"match": round(float(np.corrcoef((a @ LUMA)[on], (b @ LUMA)[on])[0, 1]), 3)}
        for label, where in (("dark", dark), ("light", light)):
            report[label] = ([round(float(v)) for v in a[where].mean(0)], [round(float(v)) for v in b[where].mean(0)])
        report["false hue, px"] = false_hue(rgba, name)
        report["box"] = [box_of(np.abs(v - w).max(2), columns[0], rows.start) for v in (a, b)]
        out[name] = report
    return out


def false_hue(rgba: np.ndarray, name: str) -> int:
    """Solid pixels of the master with a blue or teal the original has not (the feathers are blue, so only teal counts there)."""
    _, _, columns, (first, last) = SIGNS[name]
    down, across = rgba.shape[0] / BOX[3], rgba.shape[1] / BOX[2]
    part = rgba[int(max(first - 1, 0) * down):int((last + 3) * down), int(columns[0] * across):int(columns[1] * across)]
    r, g, b = np.moveaxis(part[..., :3], -1, 0)
    wrong = np.minimum(g, b) - r > 12
    if name != "arrows":
        wrong |= b - np.maximum(r, g) > 15
    return int((wrong & (part[..., 3] > 200)).sum())


def box_of(change: np.ndarray, left: int, first: int, level: float = 30.0) -> list[float]:
    """Left, top, right, bottom (units of the part) where the picture leaves the wood; its rows reach a little into the next sign's, so a place is judged by `fit`, not by this."""
    out = []
    for line in (change.max(0), change.max(1)):
        at = np.nonzero(line > level)[0]
        out += [float(at[0]), float(at[-1] + 1)]
    return [out[0] + left, out[2] + first, out[1] + left, out[3] + first]


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.inventory import test_count_icons
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_count_icons))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "measure", "fit", "self-test"):
        command = commands.add_parser(name)
        command.add_argument("--local-root", type=Path, default=fb.default_local_root())
        if name == "build":
            command.add_argument("--out", type=Path, required=True)
        if name == "measure":
            command.add_argument("master", type=Path)
    options = parser.parse_args(argv)
    try:
        if options.command == "self-test":
            return self_test()
        if options.command == "build":
            if options.local_root.resolve() not in options.out.resolve().parents:
                raise IconError("the output must lie below the ignored local/steamwoven-ui folder")
            options.out.mkdir(parents=True, exist_ok=True)
            build(options.local_root).save(options.out / f"{IDENT}.png")
            print(f"COUNT-ICONS {IDENT} -> {options.out}")
        else:
            if options.command == "measure" and not options.master.is_file():
                raise IconError(f"{options.master} not found")
            table = fit(options.local_root) if options.command == "fit" else measure(Image.open(options.master), options.local_root)
            for name, row in table.items():
                print(name, row)
    except (IconError, plank.PlankError) as error:
        print(f"COUNT-ICONS FAIL {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
