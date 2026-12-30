"""ARC-UI-5988 (#6004): the edges of the two iron plates of the menu screens' top strip, `hardware.menu_plate_left` and `_right`, as art 336 has them.

    python3 -B tools/steamwoven_ui/menus/menu_plate_edge.py build --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/menus/menu_plate_edge.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). It reads the plates of ARC-UI-3260 from `<local root>/masters` or, once the new ones are installed, from
`<local root>/backup-pre-ARC-UI-5988/masters`, pinned by hash, and writes only below the ignored `local/steamwoven-ui`. The canvas and so the place of both parts stay.

- The light comes from the upper left. Where the plate's round end looks right or down (the whole end of the left plate, the top of the right one's) it stands in its own dark: two units of black and a
  soft shadow on the wood. Where it looks left (the lower side of the right plate) the bevel catches the light: a pale line two units wide.
- The last two units over the window are black, then the navy of the original.
- The round end moves `MOVE` px to the left: against art 336 both ends of the old plates stood about two units too far right.

The shares were measured on art 336. No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

K = 3.6                                          # master px a unit
UNIT_ROWS = 150 / 41                             # master rows a unit: the strip's 150 rows are drawn over 41 units
MOVE = 7                                         # px
PLATES = {"hardware.menu_plate_left": "5c3e07466542", "hardware.menu_plate_right": "0c7068954480"}
FADE = 2                                         # px
FINE = 4                                         # the distance is taken on a mesh this much finer
DARK_WIDE, LIT_WIDE = 2.0, 2.2                   # units
SHADOWS = {True: (4.5, 0.55), False: (3.0, 0.28)}  # the left and the right plate: reach in units, the share of the wood's light it takes at the plate (at the right one the board has a dark of its own)
DARK_TURN, LIT_TURN = (-0.02, 0.12), (0.1, 0.42)  # how far the end must look away from the light, or toward it (cosine), from none to all
BLACK, NAVY, LIT = (2.0, 2.0, 2.0), (0.0, 0.0, 30.0), (106.0, 105.0, 114.0)
LUMA = np.array([0.299, 0.587, 0.114])


class PlateError(Exception):
    """An input that cannot be used."""


def step(x: np.ndarray, start: float, end: float) -> np.ndarray:
    t = np.clip((x - start) / (end - start), 0, 1)
    return t * t * (3 - 2 * t)


def moved(image: np.ndarray, by: int) -> np.ndarray:
    """The picture `by` px to the left, its last column repeated."""
    return np.concatenate([image[:, by:], np.repeat(image[:, -1:], by, 1)], 1)


def is_left(alpha: np.ndarray) -> bool:
    return bool(alpha[-FADE - 1, FADE] > alpha[-FADE - 1, -FADE - 1])


def sided(alpha: np.ndarray) -> np.ndarray:
    """The old plate's alpha without the fade in its outermost rows and in the columns at the strip's end: those are the strip's own sides, no edge of the plate."""
    out = alpha.copy()
    out[:FADE], out[-FADE:] = out[FADE], out[-FADE - 1]
    if is_left(alpha):
        out[:, :FADE], out[:, -1] = out[:, FADE:FADE + 1], 0
    else:
        out[:, -FADE:], out[:, 0] = out[:, -FADE - 1:-FADE], 0
    return out


def round_end(alpha: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """For each pixel its distance from the plate's round end in units (inside above 0) and how far the end looks away from the light. The canvas's own sides are no edge."""
    pad = 40
    mask = np.pad(alpha, pad, mode="edge")
    size = (mask.shape[1] * FINE, mask.shape[0] * FINE)
    inside = np.asarray(Image.fromarray(mask.astype(np.float32), "F").resize(size, Image.BICUBIC)) > 127
    far = np.where(inside, ndi.distance_transform_edt(inside) - 0.5, 0.5 - ndi.distance_transform_edt(~inside))
    far = far.reshape(mask.shape[0], FINE, mask.shape[1], FINE).mean((1, 3)) / FINE
    down, right = np.gradient(ndi.gaussian_filter(far, 5))
    away = -(down + right) / np.maximum(np.hypot(down, right), 1e-6) / np.sqrt(2)
    cut = np.s_[pad:-pad, pad:-pad]
    return far[cut] / K, away[cut]


def edged(plate: np.ndarray) -> np.ndarray:
    """The plate (RGBA) with its round end moved, dark or lit as it looks, its shadow and the two dark units at its foot."""
    old, left = sided(plate[..., 3]), is_left(plate[..., 3])
    alpha = moved(old, MOVE)
    if not left:
        alpha[:, 0] = 0                            # the tip of the right plate now ends with the canvas: that side is its edge
    whole = ndi.binary_erosion(np.pad(old > 250, 3, mode="edge"), iterations=3)[3:-3, 3:-3]
    metal = np.where(whole[..., None], plate[..., :3], moved(plate[..., :3], MOVE))
    far, away = round_end(alpha)
    dark, lit = step(away, *DARK_TURN), step(-away, *LIT_TURN)
    line = dark * (1 - step(far, DARK_WIDE - 0.4, DARK_WIDE + 0.6))
    colour = metal * (1 - line[..., None]) + np.array(BLACK) * line[..., None]
    light = metal @ LUMA
    grain = np.clip(light / np.maximum(ndi.gaussian_filter(light, 6), 1), 0.75, 1.25)
    bevel = lit * step(far, -0.3, 0.7) * (1 - step(far, LIT_WIDE - 1.0, LIT_WIDE + 0.6))
    colour = colour * (1 - bevel[..., None]) + np.array(LIT) * (grain * bevel)[..., None]
    rows = (plate.shape[0] - np.arange(plate.shape[0]) - 0.5) / UNIT_ROWS          # units over the foot
    foot, navy = 1 - step(rows, 1.85, 2.15), 1 - step(rows, 0.7, 1.3)
    foot = np.broadcast_to(foot[:, None], light.shape)
    under = np.array(BLACK) * (1 - navy[:, None]) + np.array(NAVY) * navy[:, None]
    colour = colour * (1 - foot[..., None]) + under[:, None] * foot[..., None]
    cover = np.clip(alpha / 255, 0, 1)
    shade = dark * SHADOWS[left][1] * (1 - step(-far, 0, SHADOWS[left][0]))
    columns = np.arange(alpha.shape[1])
    shade = shade * np.clip((np.minimum(columns, columns[::-1])) / MOVE, 0, 1)     # nothing is cut off at the canvas's side
    out = cover + shade * (1 - cover)
    colour = np.where(out[..., None] > 1e-3, colour * cover[..., None] / np.maximum(out, 1e-3)[..., None], 0)     # the shadow is black
    return np.dstack([np.clip(colour, 0, 255), out * 255])


def plate_of(local_root: Path, name: str) -> np.ndarray:
    for folder in (local_root / "backup-pre-ARC-UI-5988" / "masters", local_root / "masters"):
        path = folder / f"{name}.png"
        if path.is_file() and hashlib.sha256(path.read_bytes()).hexdigest().startswith(PLATES[name]):
            print(f"{name}: from {folder.parent.name}/{folder.name}")
            return np.asarray(Image.open(path).convert("RGBA"), float)
    raise PlateError(f"the plate of ARC-UI-3260 is not there: {name}.png")


def build(local_root: Path, out: Path) -> None:
    out.mkdir(parents=True, exist_ok=True)
    for name in PLATES:
        Image.fromarray(np.rint(edged(plate_of(local_root, name))).astype(np.uint8), "RGBA").save(out / f"{name}.png")


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.menus import test_menu_plate_edge
    return 0 if unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_menu_plate_edge)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    command = sub.add_parser("build")
    command.add_argument("--out", type=Path, required=True)
    command.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    if root.resolve() not in args.out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    try:
        build(root, args.out)
    except PlateError as error:
        print(f"menu_plate_edge: {error}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
