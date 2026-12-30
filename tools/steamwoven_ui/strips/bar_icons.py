#!/usr/bin/env python3
"""ARC-UI-5928: the five pictures of the bottom strip's counter (gold, arrows, bullets, charges, fuel: arts 474 and 250 to 253, 37 x 24 units) in the hand of the inventory's count signs.

    PY -B tools/steamwoven_ui/strips/bar_icons.py build --out DIR [--local-root DIR]          # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/strips/bar_icons.py fit [--local-root DIR]

The objects are the two pinned sheets of `count_icons.py` (#3315), nothing is generated. Each is laid where it fits the counter's own art best (`fit` searches the places, they are kept in `PLACES`), then its hue and its broad light are
brought to that art by the rule of `count_icons.corrected`. The ground is the art's plain black, opaque as in the original, so there is no shadow. The mana store (art 469) has no drawing on the sheets and keeps the HD pack's frame.

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import optimize

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import count_icons as ci  # noqa: E402
from tools.steamwoven_ui.materials import plank  # noqa: E402

UNITS, SIZE = (37, 24), (132, 84)
# part -> the art's folder and the signs of `count_icons.SIGNS` in it
PICTURES = {
    "picture.ammo_icon_gold": ("474-Ammo_Icon_Gold", ("coins", "coins, right")),
    "picture.ammo_icon_arrows": ("250-Ammo_Icon_Arrows", ("arrows",)),
    "picture.ammo_icon_bullets": ("251-Ammo_Icon_Bullets", ("bullets",)),
    "picture.ammo_icon_charges": ("252-Ammo_Icon_Charges", ("charges",)),
    "picture.ammo_icon_fuel": ("253-Ammo_Icon_Fuel", ("fuel",)),
}
# sign -> units a sheet px across and down, and the units (art) of its sheet box's corner
PLACES = {
    "coins": (0.0196, 0.0181, 5.9606, 3.2737),
    "coins, right": (0.0175, 0.0172, 20.8157, 6.8141),
    "arrows": (0.066, 0.0679, 2.4389, 0.2077),
    "bullets": (0.0677, 0.0691, 3.9732, 0.8408),
    "charges": (0.0591, 0.0598, 10.6111, 1.0516),
    "fuel": (0.0644, 0.0662, 7.7086, 2.2934),
}


def original(local_root: Path, folder: str) -> np.ndarray:
    path = local_root / "census" / "frames" / folder / "f0.png"
    if not path.is_file():
        raise ci.IconError(f"{path} not found")
    image = Image.open(path).convert("RGBA")
    if image.size != UNITS:
        raise ci.IconError(f"{folder} is {image.size}, not {UNITS}")
    return np.asarray(Image.alpha_composite(Image.new("RGBA", UNITS, (0, 0, 0, 255)), image).convert("RGB"), float)


def fit(local_root: Path) -> dict[str, tuple[float, ...]]:
    """The place of every sign where it lies best on its art, one gain a channel free."""
    cut, places = ci.signs(local_root), {}
    for folder, names in PICTURES.values():
        art = original(local_root, folder)
        for name in names:
            sign = cut[name].astype(np.float32)
            columns = np.ones(UNITS[0], bool)
            if len(names) > 1:                       # the two stacks of coins are apart: each is judged on its own half
                columns[:] = np.arange(UNITS[0]) < 20 if name == names[0] else np.arange(UNITS[0]) >= 20

            def miss(place):
                if min(place[:2]) < 0.01:
                    return 1e9
                low = ci.placed(sign, tuple(place), UNITS, 1)
                total = 0.0
                for c in range(3):
                    have, wish = low[..., c][:, columns].ravel(), art[..., c][:, columns].ravel()
                    total += ((have * (have @ wish) / max(have @ have, 1e-6) - wish) ** 2).sum()
                return total

            best = None
            for dx, dy in ((0, 0), (-1.5, -1.5), (1.5, -1.5), (-1.5, 1.5), (1.5, 1.5)):
                start = np.array(PLACES[name]) + (0, 0, dx, dy)
                simplex = np.array([start] + [start + step for step in np.diag((start[0] / 14, start[1] / 14, 0.8, 0.8))])
                found = optimize.minimize(miss, start, method="Nelder-Mead", options={"initial_simplex": simplex, "xatol": 1e-4, "fatol": 1.0, "maxiter": 220})
                if best is None or found.fun < best.fun:
                    best = found
            places[name] = tuple(round(float(v), 4) for v in best.x)
    return places


def picture(art: np.ndarray, cut: dict[str, np.ndarray], names: tuple[str, ...]) -> Image.Image:
    plane = np.zeros((UNITS[1] * ci.FINE, UNITS[0] * ci.FINE, 4))
    for name in names:
        top = ci.placed(cut[name], PLACES[name], UNITS)
        plane = top + plane * (1 - top[..., 3:])
    black = np.zeros((*plane.shape[:2], 3))
    plane = ci.corrected(plane, art, black, np.zeros(plane.shape[:2]))
    small = np.clip(plank.resized(plane[..., :3], SIZE, Image.LANCZOS), 0, 255)
    return Image.fromarray(np.rint(np.dstack([small, np.full(small.shape[:2], 255.0)])).astype(np.uint8), "RGBA")


def build(local_root: Path, out: Path) -> list[Path]:
    cut, made = ci.signs(local_root), []
    out.mkdir(parents=True, exist_ok=True)
    for part, (folder, names) in PICTURES.items():
        path = out / f"{part}.png"
        picture(original(local_root, folder), cut, names).save(path)
        made.append(path)
    return made


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("command", choices=("build", "fit"))
    parser.add_argument("--out", type=Path)
    parser.add_argument("--local-root", type=Path, default=None)
    options = parser.parse_args(argv)
    root = options.local_root or ci.fb.default_local_root()
    try:
        if options.command == "fit":
            for name, place in fit(root).items():
                print(f'    "{name}": {place},')
            return 0
        if options.out is None:
            parser.error("build needs --out")
        print(f"BAR ICONS {len(build(root, options.out))} parts in {options.out}")
    except ci.IconError as error:
        print(f"BAR ICONS FAIL {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
