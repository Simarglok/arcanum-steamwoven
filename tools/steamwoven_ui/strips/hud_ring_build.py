#!/usr/bin/env python3
"""ARC-UI-5881: the ring of the bottom strip's four round buttons (`hardware.hud_ring`: Combat, Skills, Spells, Schematics), made from the original's own picture.

    PY -B tools/steamwoven_ui/strips/hud_ring_build.py build [--local-root DIR] --out DIR       # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/strips/hud_ring_build.py compare PICTURE X Y SCALE [--local-root DIR]
    PY -B tools/steamwoven_ui/strips/hud_ring_build.py self-test

The original paints one ring four times into art 184, the same but for a few pixels at its outer edge, so the middle value of the four has no wood in it. The ring is round about `CENTRE`. `unrolled` finds the light by radius and angle that, laid down as a round
ring and averaged over each original pixel, gives the original's pixels back: the pixels cut the circle at every phase, so contours finer than a pixel come out (the double groove at the lower right, the near-white glint at the upper left),
and the steps of the pixels, which are no shape (playbook, L5), do not. `ring` turns that light into the part: the dark gap round the dome, the brass with the kit's common wear (`brass.py`) and a short contact shadow; the long shadow on the
wood is in `board.intbotom`. The canvas and the opening's middle are those the viewer knows (`SteamwovenKitComposer.RingOpeningX`), so only the picture changes.

`compare` prints the mean luma by sector and radius of the original and of the ring in a picture (its middle at X, Y px, SCALE px a unit). Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

PART = "hardware.hud_ring"
STRIP, FACE = "184-IntBotom", "472-Skills_Button"
BUTTONS = ((86, 16), (693, 15), (649, 53), (693, 98))        # units: the corners of the four 39-unit buttons in the strip (`SteamwovenKitTable.Strips`)
PAD, SIDE = 8, 56                                            # units: the piece read round a button: from PAD before its corner, SIDE wide, so the whole ring is in it (26.4 units each way)
CENTRE = (20.18, 19.79)                                      # units from the button's corner: circles fitted to the brass's inner and outer edge, which agree within 0.06
CANVAS, OPENING, PER_UNIT = (198, 192), (98.708, 95.936), 3.6     # px, px, px a unit: fixed by the viewer
SEEN = (18.6, 26.4)                                          # units: the radii that are solved
STEP, TURNS = 0.2, 90                                        # units; angles
ROUND, FLAT = 3.0, 0.05                                     # how even the light is along the arc and along the radius
OUTER = 24.8                                                 # units: the brass ends here
LAST = 24.8                                                  # units: beyond it the original's pixels are half wood, so its light goes on to the edge
GAP = (18.8, 19.3)                                           # units: the dark gap round the dome begins and is full
SHADOW, SHADOW_AT, SHADOW_END = 0.5, np.radians(55.0), 26.3  # the contact shadow: strength, direction (y down), end in units (the canvas ends 26.6 units below the middle)
WEAR, LIT = 0.8, 0.15                                        # the common wear and its lit edge
TRIM = (0.85, 1.18)                                          # the most one round of `matched` changes a place
LUMA = np.array([0.299, 0.587, 0.114])


def original(frames: Path) -> np.ndarray:
    """The ring with the Skills dome in it and wood round it, RGB, a pixel a unit: the middle value of its four places."""
    strip = Image.open(frames / STRIP / "f0.png").convert("RGBA")
    face = Image.open(frames / FACE / "f0.png").convert("RGBA")
    pieces = []
    for x, y in BUTTONS:
        view = strip.copy()
        view.alpha_composite(face, (x, y))
        pieces.append(np.asarray(view.convert("RGB"), float)[y - PAD:y - PAD + SIDE, x - PAD:x - PAD + SIDE])
    return np.median(pieces, axis=0)


def unrolled(picture: np.ndarray, middle: tuple[float, float], seen: tuple[float, float] = SEEN, turns: int = TURNS, step: float = STEP) -> np.ndarray:
    """RGB by radius (`seen`, `step`) and angle (`turns`): the light of a round ring whose means over the picture's pixels are the picture."""
    rows, columns = int(round((seen[1] - seen[0]) / step)) + 1, turns
    yy, xx = np.mgrid[:picture.shape[0], :picture.shape[1]]
    far = np.hypot(xx + 0.5 - middle[0], yy + 0.5 - middle[1])
    ys, xs = np.nonzero((far > seen[0] + 0.7) & (far < seen[1] - 0.7))
    part = (np.arange(6) + 0.5) / 6
    sy, sx = (grid.ravel() for grid in np.meshgrid(part, part, indexing="ij"))
    dx, dy = xs[:, None] + sx - middle[0], ys[:, None] + sy - middle[1]
    r, t = (np.hypot(dx, dy) - seen[0]) / step, np.arctan2(dy, dx) % (2 * np.pi) / (2 * np.pi) * columns
    r0, t0 = np.clip(np.floor(r).astype(int), 0, rows - 2), np.floor(t).astype(int)
    fr, ft = r - r0, t - t0
    lay = np.zeros((len(ys), rows * columns))
    which = np.repeat(np.arange(len(ys))[:, None], part.size ** 2, 1)
    for a, b, weight in ((0, 0, (1 - fr) * (1 - ft)), (1, 0, fr * (1 - ft)), (0, 1, (1 - fr) * ft), (1, 1, fr * ft)):
        np.add.at(lay, (which, (r0 + a) * columns + (t0 + b) % columns), weight / part.size ** 2)
    one = np.eye(rows * columns).reshape(-1, rows, columns)
    along = (np.roll(one, 1, 2) - 2 * one + np.roll(one, -1, 2)).reshape(rows * columns, -1)
    across = np.zeros_like(one)
    across[:, 1:-1] = one[:, 2:] - 2 * one[:, 1:-1] + one[:, :-2]
    across = across.reshape(rows * columns, -1)
    system = lay.T @ lay + ROUND * along @ along.T + FLAT * across @ across.T + 1e-6 * np.eye(rows * columns)
    return np.linalg.solve(system, lay.T @ picture[ys, xs]).reshape(rows, columns, 3)


def ring(light: np.ndarray) -> np.ndarray:
    """The part, RGBA 0..255."""
    width, height = CANVAS
    yy, xx = np.mgrid[:height, :width] + 0.5
    dx, dy = (xx - OPENING[0]) / PER_UNIT, (yy - OPENING[1]) / PER_UNIT
    far, turn = np.hypot(dx, dy), np.arctan2(dy, dx)
    at = [(np.clip(far, SEEN[0], LAST) - SEEN[0]) / STEP, turn % (2 * np.pi) / (2 * np.pi) * light.shape[1]]
    wide = np.concatenate([light, light[:, :4]], axis=1)
    colour = np.clip(np.dstack([ndi.map_coordinates(wide[..., c], at, order=1) for c in range(3)]), 0, 255)
    metal = np.clip((OUTER - far) * PER_UNIT + 0.5, 0, 1)
    colour = colour * np.clip((far - GAP[1]) / 0.2 + 0.2, 0, 1)[..., None]
    cover = metal * np.clip((far - GAP[1] - 0.2) / 0.35, 0, 1)
    colour = brass.worn(colour, cover, strength=WEAR, edge=LIT)
    gap = np.clip((far - GAP[0]) / (GAP[1] - GAP[0]), 0, 1) ** 1.5
    shade = SHADOW * np.clip(np.cos(turn - SHADOW_AT) * 1.4, 0, 1) * np.clip((SHADOW_END - far) / (SHADOW_END - OUTER), 0, 1)
    alpha = np.where(far < GAP[1], gap, metal + (1 - metal) * shade)
    return np.dstack([colour * (metal / np.maximum(np.where(far < GAP[1], 1, alpha), 1e-6))[..., None], alpha * 255])


def sectors(picture: np.ndarray, middle: tuple[float, float], scale: float) -> np.ndarray:
    """Mean luma of the ring in a picture: eight 45 degree sectors (the first about 0 degrees, y down) by six rings of one unit from 19 to 25 units."""
    luma = np.asarray(picture, float)[..., :3] @ LUMA
    angles, radii = np.radians(np.arange(0, 360, 1.0) - 22.5), np.arange(19.05, 25, 0.1)
    x, y = (middle[k] + radii[:, None] * turn(angles) for k, turn in ((0, np.cos), (1, np.sin)))
    values = ndi.map_coordinates(luma, [y * scale - 0.5, x * scale - 0.5], order=1)
    return values.reshape(6, 10, 8, 45).mean((1, 3)).T


def matched(light: np.ndarray, picture: np.ndarray, middle: tuple[float, float]) -> np.ndarray:
    """The light set broadly, by 45 degree sectors and rings of a unit, so the finished ring has the picture's mean luma there; the first and the last unit (half dome, half wood in the original) are not measured, they go with their neighbours."""
    want, given = sectors(picture, middle, 1.0)[:, 1:5], light
    radii, turns = SEEN[0] + STEP * np.arange(light.shape[0]), np.arange(light.shape[1]) * 8 / light.shape[1]
    for _ in range(3):
        have = sectors(ring(given), (OPENING[0] / PER_UNIT, OPENING[1] / PER_UNIT), PER_UNIT)[:, 1:5]
        share = np.clip((want + 6) / (have + 6), *TRIM)
        grid = np.meshgrid(np.clip(radii - 20.5, 0, 3), turns, indexing="ij")
        given = given * ndi.map_coordinates(np.concatenate([share, share[:1]]).T, grid, order=1)[..., None]
    return given


def build(local_root: Path, out: Path) -> Path:
    picture, middle = original(local_root / "census" / "frames"), (PAD + CENTRE[0], PAD + CENTRE[1])
    light = matched(unrolled(picture, middle), picture, middle)
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(np.clip(np.rint(ring(light)), 0, 255).astype(np.uint8), "RGBA").save(path)
    return path


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.strips import test_hud_ring_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_hud_ring_build)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, check = sub.add_parser("build"), sub.add_parser("compare")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    check.add_argument("picture", type=Path)
    for name in ("x", "y", "scale"):
        check.add_argument(name, type=float)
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
        print(build(root, args.out))
        return 0
    before = sectors(original(root / "census" / "frames"), (PAD + CENTRE[0], PAD + CENTRE[1]), 1.0)
    after = sectors(np.asarray(Image.open(args.picture).convert("RGB")), (args.x / args.scale, args.y / args.scale), args.scale)
    print("degrees  luma at 19-20 .. 24-25 units, original -> picture")
    for k in range(8):
        print(f"{k * 45:7d}  " + "  ".join(f"{a:3.0f}->{b:3.0f}" for a, b in zip(before[k], after[k])))
    worst = np.abs(after - before)
    print(f"largest difference {worst.max():.1f}, mean {worst.mean():.1f}, cells over 10: {(worst > 10).sum()} of 48")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
