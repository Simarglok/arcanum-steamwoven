#!/usr/bin/env python3
"""ARC-UI-5838: the ring round the hero's round view (`hardware.lens_ring`, `hardware.lens_ring_filled`), made from the original's own picture.

    PY -B tools/steamwoven_ui/strips/lens_ring_build.py build --out DIR [--local-root DIR]       # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/strips/lens_ring_build.py compare PICTURE [--local-root DIR]       # the original's and a 378 px picture's light, by angle and radius
    PY -B tools/steamwoven_ui/strips/lens_ring_build.py self-test

The original paints one ring into the arts of its windows: a piece in the lens art and the rest in the art under it. `original` puts it together over six windows and takes the middle value, so the wood goes and the ring stays.
`hud_ring_build.unrolled` finds the light of a true circle whose means over the original's pixels are those pixels. That light holds the whole bevel: the white glint at the upper left, reddish brass at the right, a yellow glint at
the lower right, the inner wall dark at the upper left and the outer one dark at the lower right (light from the upper left, SWI-KIT-8). `ring` gives it the common brass (SWI-KIT-9) and a short soft shadow at the lower right; the
opening and the canvas are those the viewer knows (the lens art's 89 units are 318 px, 30 px more on every side). The reduced steps get their own pictures, the area average of the master.
Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import hashlib
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.kit import bake  # noqa: E402
from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.strips import hud_ring_build  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

PART, FILLED = "hardware.lens_ring", "hardware.lens_ring_filled"
WINDOWS = (("138-mapmain", 25, 24), ("234-Loot", 16, 17), ("263-Book_Side", 25, 24), ("264-LogBooks_Side", 25, 24), ("365-Schematic_Base", 50, 26), ("494-WritenSideBar", 25, 24))   # the art and its lens hole's corner, units
LENSES = ("198-PCWinCvr", "222-Char_PCC", "231-Lns_Bart", "232-Lns_Loot", "233-Lns_Papr", "746-SaveLoadPCLens")      # one over each window: the ring is the same in all, only the wood differs
FILL_ART = "367-Schm_PC_Lens"
LENS, PAD = 89, 8                                            # units: the lens art's square; the piece read round it
MIDDLE = PAD + LENS / 2                                      # units in the piece
SIDE, PER_UNIT = 378, 318 / LENS                             # px; px a unit: fixed by the viewer (`AreaKitLens`)
SEEN, STEP, TURNS = (43.6, 52.4), 0.2, 180                   # units: the radii that are solved; angles
OPENING = 44.5                                               # units: the lens art's circle
FIRST = 44.9                                                 # units: nearer the opening the original's pixels are half clear, so the light goes on from here
OUTER = 49.3                                                 # units: the metal ends here
SHADOW, SHADOW_AT, SHADOW_END = 0.5, np.radians(60.0), 51.0  # the contact shadow: strength, direction (y down), end in units
WEAR, LIT = 1.6, 0.0                                         # the common wear; the lit edge is in the original's own light
STEPS = ("x2-3", "x1-2", "x1-3")
LUMA = np.array([0.299, 0.587, 0.114])


def original(frames: Path) -> np.ndarray:
    """The ring round a black lens with mixed wood round it, RGB, a pixel a unit: the middle value over the windows."""
    pieces = []
    for (window, x, y), lens in zip(WINDOWS, LENSES, strict=True):
        view = Image.open(frames / window / "f0.png").convert("RGBA")
        view.alpha_composite(Image.open(frames / lens / "f0.png").convert("RGBA"), (x, y))
        pieces.append(np.asarray(view, float)[y - PAD:y + LENS + PAD, x - PAD:x + LENS + PAD])
    return np.median([piece[..., :3] * (piece[..., 3:] / 255) for piece in pieces], axis=0)


def light_of(picture: np.ndarray) -> np.ndarray:
    return hud_ring_build.unrolled(picture, (MIDDLE, MIDDLE), SEEN, TURNS, STEP)


def ring(light: np.ndarray, fill: tuple[int, int, int] | None = None) -> np.ndarray:
    """The part, RGBA 0..255."""
    yy, xx = np.mgrid[:SIDE, :SIDE] + 0.5
    dx, dy = (xx - SIDE / 2) / PER_UNIT, (yy - SIDE / 2) / PER_UNIT
    far, turn = np.hypot(dx, dy), np.arctan2(dy, dx)
    at = [(np.clip(far, FIRST, OUTER - 0.1) - SEEN[0]) / STEP, turn % (2 * np.pi) / (2 * np.pi) * light.shape[1]]
    wide = np.concatenate([light, light[:, :4]], axis=1)
    colour = np.clip(np.dstack([ndi.map_coordinates(wide[..., c], at, order=1) for c in range(3)]), 0, 255)
    metal = np.clip((OUTER - far) * PER_UNIT + 0.5, 0, 1) * np.clip((far - OPENING) * PER_UNIT + 0.5, 0, 1)
    colour = np.clip(brass.worn(colour, metal * np.clip((far - FIRST) / 0.5, 0, 1), strength=WEAR, edge=LIT), 0, 255)
    shade = SHADOW * np.clip(np.cos(turn - SHADOW_AT) * 1.4, 0, 1) * np.clip((SHADOW_END - far) / (SHADOW_END - OUTER), 0, 1) ** 1.5 * (far > OPENING + 1)
    alpha = metal + (1 - metal) * shade
    rgb = colour * (metal / np.maximum(alpha, 1e-6))[..., None]
    if fill is not None:
        inside = np.clip((OPENING - far) * PER_UNIT + 0.5, 0, 1)
        rgb = (rgb * alpha[..., None] + np.array(fill, float) * inside[..., None]) / np.maximum(alpha + inside, 1e-6)[..., None]
        alpha = np.clip(alpha + inside, 0, 1)
    return np.dstack([np.where(alpha[..., None] > 0, rgb, 0), alpha * 255])


def polar(picture: np.ndarray, scale: float, radii: np.ndarray, turns: int = 24) -> np.ndarray:
    """Mean RGB by angle (the first sector about 0 degrees, y down) and radius in units; the picture's middle is the ring's."""
    half = 180 / turns
    angles = np.radians(np.arange(0, 360, 0.5) - half + 0.25)
    y, x = (picture.shape[i] / 2 / scale + radii[:, None] * wave(angles) for i, wave in ((0, np.sin), (1, np.cos)))
    values = np.dstack([ndi.map_coordinates(picture[..., c], [y * scale - 0.5, x * scale - 0.5], order=1) for c in range(3)])
    return values.reshape(len(radii), turns, -1, 3).mean(2).transpose(1, 0, 2)


def flat(rgba: np.ndarray, ground: tuple[float, float, float] = (55, 42, 38)) -> np.ndarray:
    share = rgba[..., 3:] / 255
    return rgba[..., :3] * share + np.array(ground) * (1 - share)


def build(local_root: Path, out: Path) -> list[Path]:
    frames = local_root / "census" / "frames"
    light = light_of(original(frames))
    lens = Image.open(frames / FILL_ART / "f0.png").convert("RGBA")
    out.mkdir(parents=True, exist_ok=True)
    paths = []
    for part, fill in ((PART, None), (FILLED, lens.getpixel((LENS // 2, LENS // 2))[:3])):
        path = out / f"{part}.png"
        Image.fromarray(np.clip(np.rint(ring(light, fill)), 0, 255).astype(np.uint8), "RGBA").save(path)
        paths.append(path)
        for step in STEPS:
            bake.write_step_picture(out, step, part, bake.resample(pngio.read(path), step), hashlib.sha256(path.read_bytes()).hexdigest())
    return paths


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.strips import test_lens_ring_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_lens_ring_build)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, check = sub.add_parser("build"), sub.add_parser("compare")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    check.add_argument("picture", type=Path)
    for command in (make, check):
        command.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    if args.command == "build":
        if root.resolve() not in args.out.resolve().parents:
            print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
            return 2
        for path in build(root, args.out):
            print(path)
        return 0
    radii = np.arange(45, 51.1, 0.5)
    before = polar(original(root / "census" / "frames"), 1.0, radii) @ LUMA
    after = polar(flat(np.asarray(Image.open(args.picture).convert("RGBA"), float)), PER_UNIT, radii) @ LUMA
    print("degrees  luma at " + " ".join(f"{r:g}" for r in radii) + " units, original -> picture")
    for k in range(len(before)):
        print(f"{k * 15:7d}  " + " ".join(f"{a:3.0f}->{b:<3.0f}" for a, b in zip(before[k], after[k])))
    print(f"mean difference on the metal {np.abs(after - before)[:, :9].mean():.1f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
