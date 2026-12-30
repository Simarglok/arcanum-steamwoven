#!/usr/bin/env python3
"""ARC-UI-6768: the watch of the load screen (art 601, 30 frames) as the owner chose it on 2026-12-31: the HD pack's dial and hands in the kit's even case.

    PY -B tools/steamwoven_ui/strips/watch_build.py build --out DIR --pack PACK [--local-root DIR]      # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/strips/watch_build.py check DIR                                           # the dial and the case are the same in all frames, the hands stand at the original's angles
    PY -B tools/steamwoven_ui/strips/watch_build.py self-test

The pack redrew each of the 30 frames alone, so its dial moves by a pixel and its case has the original's pixel steps. Here one dial is made of two of its frames (each gives what the other's hands cover), and one case from the large
cut of the kit's `gauge.loadindicator`, in the original's gold: bright above, in shadow below, with true circles for its edges. Of each frame only the hands are taken, brought to the common axis.
PACK is the folder of the pack's 30 frames (`f000.png` ..). They become one part of the local kit, `hardware.loadwatch`: the pack itself would cut the even edge back to the original's pixel steps. Derived from its pictures, never in git.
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

from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

FRAMES = 30
PART, COLUMNS = "hardware.loadwatch", 6      # the kit part: all frames in one picture
UNITS = (40, 50)
SCALE = 4                              # px a unit of the pack's frames
MASTER = 3.6                           # px a unit of the kit's master
FINE = 4                               # samples a pixel and side
LUMA = np.array([0.299, 0.587, 0.114])
AXIS = (20.0, 30.0)                    # units: the hands' axis and the case's middle (art 601)
OUTER, INNER = 19.85, 17.15            # units: the case's two edges
PACK_AXIS = (20.5, 30.0)               # units: about where the pack's frames have it; found to a fraction of a pixel (`axis_of`)
PACK_GLASS = 17.55                     # units: the radius of the pack's glass
DIAL, COVERED = 7, 20                  # the frame the dial is taken from, and the one that gives what its hands cover
CASE = Path("work/B-GAUGES/gauge.loadindicator.png")
CASE_AXIS = (0.5010, 0.5930)           # of the cut's size
CASE_RADIUS = 0.4960                   # of its width: the outer edge
GOLD = ((0.0, "080401"), (0.2, "2c1703"), (0.4, "744408"), (0.6, "b87012"), (0.78, "f0a024"), (0.9, "ffd865"), (1.0, "fffbd8"))   # the original's metal, dark to bright
LEVEL = ((0, 0.72), (20, 0.69), (45, 0.60), (70, 0.50), (100, 0.41), (140, 0.33), (180, 0.31))        # the case's light by the angle from the top, degrees
GRAIN = 0.55                           # how much of the cut's own light and dark stays in the metal
SHADOW = (1.5, 0.62)                   # units, share: the case's soft shadow on the glass at the top and the left
HAND = (1.5, 0.5)                      # units: half the width beside a hand's line in which its pixels are taken, and the soft end
DARKER = (7.0, 26.0)                   # luma under the dial's where a hand begins and where it is whole


def angles(frame: int) -> tuple[float, float]:
    """The hour and the minute hand, degrees clockwise from the top (art 601: one turn and ten turns over the 29 steps)."""
    return frame * 360 / 29 % 360, frame * 3600 / 29 % 360


def gold(value: np.ndarray) -> np.ndarray:
    at = [v for v, _ in GOLD]
    return np.stack([np.interp(value, at, [int(code[k:k + 2], 16) for _, code in GOLD]) for k in (0, 2, 4)], -1)


def grid() -> tuple[np.ndarray, np.ndarray]:
    """Units of the samples."""
    n = MASTER * FINE
    yy, xx = np.mgrid[:round(UNITS[1] * n), :round(UNITS[0] * n)] + 0.5
    return xx / n, yy / n


def sample(picture: np.ndarray, x: np.ndarray, y: np.ndarray, order: int = 3) -> np.ndarray:
    """The picture at pixel places (centres at .5)."""
    return np.stack([ndi.map_coordinates(picture[..., k], (y - 0.5, x - 0.5), order=order, mode="nearest") for k in range(picture.shape[2])], -1)


def shift_to(picture: np.ndarray, model: np.ndarray) -> tuple[float, float]:
    """How far (x, y, px) the dial of `picture` lies from the model's: the least median difference of light, so the hands do not count."""
    yy, xx = np.mgrid[:model.shape[0], :model.shape[1]] + 0.5
    ring = np.hypot(xx - PACK_AXIS[0] * SCALE, yy - PACK_AXIS[1] * SCALE)
    use = (ring > 6) & (ring < PACK_GLASS * SCALE - 5)
    ours, theirs = (ndi.gaussian_filter(p[..., :3] @ LUMA, 0.6) for p in (picture, model))
    ours, theirs = (p - ndi.gaussian_filter(p, 6) for p in (ours, theirs))
    best = (np.inf, 0.0, 0.0)
    for step, reach in ((0.5, 2.0), (0.125, 0.5)):
        _, x0, y0 = best
        for dy in np.arange(y0 - reach, y0 + reach + 1e-6, step):
            for dx in np.arange(x0 - reach, x0 + reach + 1e-6, step):
                moved = ndi.shift(ours, (-dy, -dx), order=1, mode="nearest")
                cost = np.minimum(np.abs(moved - theirs), 12)[use].mean()
                if cost < best[0]:
                    best = (cost, dx, dy)
    return best[1], best[2]


def axis_of(picture: np.ndarray) -> tuple[float, float]:
    """The middle of the brass hub, px."""
    x0, y0 = (v * SCALE for v in PACK_AXIS)
    yy, xx = np.mgrid[:picture.shape[0], :picture.shape[1]] + 0.5
    warm = np.clip(picture[..., 0] - picture[..., 2] - 40, 0, None) * (np.hypot(xx - x0, yy - y0) < 7)
    return float((warm * xx).sum() / warm.sum()), float((warm * yy).sum() / warm.sum())


def from_line(x: np.ndarray, y: np.ndarray, degrees: float) -> np.ndarray:
    """Units from the ray that leaves the axis at the angle; behind the axis there is none."""
    way = np.sin(np.radians(degrees)), -np.cos(np.radians(degrees))
    along, aside = (x - AXIS[0]) * way[0] + (y - AXIS[1]) * way[1], (x - AXIS[0]) * way[1] - (y - AXIS[1]) * way[0]
    return np.where(along > 0, np.abs(aside), np.inf)


def near_hands(x: np.ndarray, y: np.ndarray, frame: int, wide: float, soft: float) -> np.ndarray:
    return np.max([np.clip((wide - from_line(x, y, a)) / soft + 0.5, 0, 1) for a in angles(frame)], 0)


def whole_glass(picture: np.ndarray) -> np.ndarray:
    """The pack's frames have a small hole in the dial at the top: it takes the nearest colours."""
    row, column = ndi.distance_transform_edt(picture[..., 3] < 250, return_distances=False, return_indices=True)
    return picture[row, column]


def laid(picture: np.ndarray, axis: tuple[float, float], x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """A pack frame on the sample grid: its axis on the common one, its glass as wide as the case's opening."""
    scale = PACK_GLASS / INNER * SCALE
    return sample(whole_glass(picture)[..., :3], (x - AXIS[0]) * scale + axis[0], (y - AXIS[1]) * scale + axis[1])


def case(cut: np.ndarray, x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The case, its crown and its bow, with no glass: RGB and cover."""
    size = cut.shape[1]
    scale = CASE_RADIUS * size / OUTER
    ax, ay = CASE_AXIS[0] * size, CASE_AXIS[1] * cut.shape[0]
    soft = ndi.gaussian_filter(np.where(cut[..., 3:] > 128, cut, 0), (scale / MASTER / FINE / 2, scale / MASTER / FINE / 2, 0))
    seen = sample(soft, (x - AXIS[0]) * scale + ax, (y - AXIS[1]) * scale + ay, 1)
    radius, turn = np.hypot(x - AXIS[0], y - AXIS[1]), np.degrees(np.arctan2(np.abs(x - AXIS[0]), AXIS[1] - y))
    ring = (radius <= OUTER) & (radius >= INNER)
    top = AXIS[1] - ay / scale
    above = (radius > OUTER) & (y > top) & (y < AXIS[1] - OUTER + 1.2) & (np.abs(x - AXIS[0]) < np.where(y > AXIS[1] - OUTER - 0.35, 2.6, UNITS[0])) & (seen[..., 3] > 128)
    light = seen[..., :3] @ LUMA / np.maximum(seen[..., 3] / 255, 0.3)
    usual = np.median(light[ring])
    detail = np.clip(light / usual - 1, -0.8, 0.9) * GRAIN * 0.5
    level = np.interp(turn, *zip(*LEVEL, strict=True))
    # a rounded band: a bright line where it faces the light, falling to both edges
    across = np.clip((radius - INNER) / (OUTER - INNER), 0, 1)
    round_ = np.sin(np.pi * np.clip(across * 0.92 + 0.04, 0, 1)) ** 0.6
    leaning = np.cos(np.radians(np.degrees(np.arctan2(x - AXIS[0], AXIS[1] - y)) + 25))              # 1 at the upper left
    band = level * (0.62 + 0.38 * round_) + 0.17 * np.clip(leaning, 0, 1) ** 6 * np.exp(-0.5 * ((across - 0.62) / 0.11) ** 2) + 0.07 * np.exp(-0.5 * ((across - 0.06) / 0.05) ** 2)
    lone = 0.60 + 0.03 * (AXIS[1] - OUTER - y) / 5 + 0.10 * np.clip(AXIS[0] - x, -3, 3) / 3
    return gold(np.clip(np.where(ring, band, lone) + detail * np.where(ring, 0.5 + level, 1.0), 0, 1)), (ring | above).astype(float)


def glass_shadow(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """What the case's shadow leaves of the dial's light: soft all round, deeper at the top and the left."""
    inside = INNER - np.hypot(x - AXIS[0], y - AXIS[1])
    leaning = np.cos(np.arctan2(x - AXIS[0], AXIS[1] - y) + np.radians(25))
    depth = SHADOW[1] * (0.62 + 0.38 * leaning)
    return 1 - depth * np.exp(-np.clip(inside, 0, None) / (SHADOW[0] * (0.55 + 0.25 * (leaning + 1) / 2)))


def down(values: np.ndarray) -> np.ndarray:
    h, w = values.shape[:2]
    return values.reshape(h // FINE, FINE, w // FINE, FINE, -1).mean((1, 3))


def pictures(pack: list[np.ndarray], cut: np.ndarray) -> list[np.ndarray]:
    """The 30 frames, RGBA 0..255."""
    x, y = grid()
    model = pack[DIAL]
    middle = axis_of(model)
    axes = []
    for picture in pack:
        dx, dy = shift_to(picture, model)
        axes.append((middle[0] + dx, middle[1] + dy))
    dial, other = laid(model, axes[DIAL], x, y), laid(pack[COVERED], axes[COVERED], x, y)
    inside = np.hypot(x - AXIS[0], y - AXIS[1]) <= INNER
    hub = np.clip((1.75 - np.hypot(x - AXIS[0], y - AXIS[1])) / 0.25, 0, 1)
    covered = np.clip(near_hands(x, y, DIAL, 1.9, 0.8) - hub, 0, 1)[..., None]
    other = np.clip(other + np.median(dial[inside], 0) - np.median(other[inside], 0), 0, 255)
    lighter = np.clip((ndi.gaussian_filter((other - dial) @ LUMA, FINE / 2) + 6) / 6, 0, 1)[..., None]      # not where the other frame has a hand of its own
    dial = dial + (other - dial) * covered * lighter
    metal, cover = case(cut, x, y)
    shade = glass_shadow(x, y)[..., None]
    frames = []
    for n, picture in enumerate(pack):
        mine = laid(picture, axes[n], x, y)
        mine = mine + np.median(dial[inside], 0) - np.median(mine[inside], 0)
        under = ndi.gaussian_filter((dial - mine) @ LUMA, FINE / 2)
        hand = np.clip((under - DARKER[0]) / (DARKER[1] - DARKER[0]), 0, 1) * near_hands(x, y, n, *HAND) * (1 - hub)
        face = (dial * (1 - hand[..., None]) + mine * hand[..., None]) * shade
        colour = np.where(cover[..., None] > 0, metal, face)
        whole = np.maximum(cover, inside)[..., None]
        seen = down(whole)
        frames.append(np.dstack([down(colour * whole) / np.maximum(seen, 1e-6), seen * 255]).clip(0, 255))
    return frames


def read(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGBA"), float)


def sheet_of(frames: list[np.ndarray]) -> np.ndarray:
    """The frames as one picture, `COLUMNS` in a row; each lies on whole pixels at every step of the kit."""
    return np.vstack([np.hstack(frames[n:n + COLUMNS]) for n in range(0, FRAMES, COLUMNS)])


def frames_of(sheet: np.ndarray) -> list[np.ndarray]:
    return [cell for row in np.vsplit(sheet, FRAMES // COLUMNS) for cell in np.hsplit(row, COLUMNS)]


def build(root: Path, pack: Path, out: Path) -> Path:
    made = pictures([read(pack / f"f{n:03d}.png") for n in range(FRAMES)], read(root / CASE))
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(np.rint(sheet_of(made)).astype(np.uint8), "RGBA").save(path)
    return path


def steadiness(frames: list[np.ndarray]) -> tuple[float, float]:
    """The largest change of a channel between frames away from the hands, and the share of pixels whose alpha changes."""
    n = MASTER
    yy, xx = np.mgrid[:round(UNITS[1] * n), :round(UNITS[0] * n)] + 0.5
    worst, moved = 0.0, 0.0
    free = [near_hands(xx / n, yy / n, k, HAND[0] + 0.5, 0.01) == 0 for k in range(len(frames))]
    for k in range(1, len(frames)):
        both = free[0] & free[k]
        worst = max(worst, float(np.abs(frames[k] - frames[0])[both].max()))
        moved = max(moved, float((frames[k][..., 3] != frames[0][..., 3]).mean()))
    return worst, moved


def hand_angles(frame: np.ndarray, dial: np.ndarray, at: float = 9.0) -> np.ndarray:
    """How dark the ring at `at` units is against the dial, by degree."""
    turn = np.radians(np.arange(360))
    x, y = ((AXIS[0] + at * np.sin(turn)) * MASTER, (AXIS[1] - at * np.cos(turn)) * MASTER)
    dark = sample(((dial - frame)[..., :3] @ LUMA)[..., None], x[None], y[None], 1)[0, :, 0]
    return dark


def check(folder: Path) -> list[str]:
    frames = frames_of(read(folder / f"{PART}.png"))
    worst, moved = steadiness(frames)
    problems = [] if worst <= 1 and moved == 0 else [f"the dial or the case moves: {worst:.0f} of 255, alpha {moved:.4f}"]
    dial = np.max(frames, 0)
    for n, frame in enumerate(frames):
        dark = ndi.gaussian_filter1d(hand_angles(frame, dial), 1.5, mode="wrap")
        for name, angle in zip(("hour", "minute"), angles(n), strict=True):
            near = [round(angle + d) % 360 for d in range(-8, 9)]
            if dark[near].max() < 15:
                problems.append(f"frame {n}: no {name} hand at {angle:.0f} degrees")
    return problems


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, look = sub.add_parser("build"), sub.add_parser("check")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    make.add_argument("--pack", type=Path, required=True)
    make.add_argument("--local-root", type=Path)
    look.add_argument("folder", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        import unittest
        from tools.steamwoven_ui.strips import test_watch_build
        return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_watch_build)).wasSuccessful() else 1
    if args.command == "check":
        problems = check(args.folder)
        for line in problems:
            print(line)
        print("WATCH check " + ("FAIL" if problems else "PASS"))
        return 1 if problems else 0
    root = args.local_root or prompt_library.default_local_root()
    if root.resolve() not in args.out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    print(build(root, args.pack, args.out))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
