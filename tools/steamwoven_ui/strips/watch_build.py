#!/usr/bin/env python3
"""ARC-UI-6768: the watch of the load screen (art 601, 30 frames) as the owner chose it on 2026-12-31: the HD pack's dial and hands in an even case, whose metal follows the original's by measure.

    PY -B tools/steamwoven_ui/strips/watch_build.py build --out DIR --pack PACK [--rim plain|seen] [--local-root DIR]      # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/strips/watch_build.py check DIR                                           # the dial and the case are the same in all frames, the hands stand at the original's angles
    PY -B tools/steamwoven_ui/strips/watch_build.py self-test

The pack redrew each of the 30 frames alone, so its dial moves by a pixel and its case has the original's pixel steps. Here one dial is made of two of its frames (each gives what the other's hands cover). Of each frame only the hands
are taken, brought to the common axis. The case's metal is read off the original's own frames in the local census, by angle and radius (`Metal`): gold only in the arc above, brown at the sides, next to none below, a silver gleam at the
bottom, and a dark gap between the gold and the dial above. Its edges are true circles, the bow is a thin wire, and the fine wear comes from the large cut of the kit's `gauge.loadindicator`.
PACK is the folder of the pack's 30 frames (`f000.png` ..). They become one part of the local kit, `hardware.loadwatch`: the pack itself would cut the even edge back to the original's pixel steps. Derived from its pictures, never in git.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.spatial import cKDTree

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
OUTER, INNER, GLASS = 19.9, 18.0, 17.5  # units: the metal's two edges, and the dial's, with the bezel's thin line between them
PACK_AXIS = (20.5, 30.0)               # units: about where the pack's frames have it; found to a fraction of a pixel (`axis_of`)
PACK_GLASS = 17.55                     # units: the radius of the pack's glass
DIAL, COVERED = 7, 20                  # the frame the dial is taken from, and the one that gives what its hands cover
CASE = Path("work/B-GAUGES/gauge.loadindicator.png")
CASE_AXIS = (0.5010, 0.5930)           # of the cut's size
CASE_RADIUS = 0.4960                   # of its width: the outer edge
ORIGINAL = Path("census/frames/601-loadindicator")                        # f0.png .. f29.png, 40x50
RADII = (17.75, 18.25, 18.75, 19.25, 19.75)                              # units: where the original's metal is read; the first is the bezel's line
TURN = 7.0                             # degrees: over how wide an arc its pixels are taken together
GOLD = ((0.0, "080401"), (0.2, "2c1703"), (0.4, "744408"), (0.6, "b87012"), (0.78, "f0a024"), (0.9, "ffd865"), (1.0, "fffbd8"))   # the original's metal, dark to bright
WEAR = 0.45                            # how much of the cut's own fine light and dark stays in the metal
GAP = ((0, 0.95), (45, 0.90), (60, 0.62), (75, 0.40), (95, 0.15), (180, 0.10))      # the dark gap on the dial along the metal: its depth by the angle from the top
GAP_WIDE = (15.7, 16.8)                # units: where the gap begins and where it is whole
RIM = np.array((60.0, 42.0, 19.0))     # `--rim seen`: the least colour of the outer edge below, so the watch does not melt into the black screen
WIRE = (4.5, 4.05, 4.6, 0.42)          # units: the bow's half axes, its middle's height, half the wire
WIRE_COLOUR = np.array((224.0, 174.0, 88.0))
CROWN = ((3.95, 1.5), (4.15, 2.0), (4.85, 2.05), (5.1, 1.75), (5.75, 1.75), (6.0, 2.6), (6.25, 2.9), (6.75, 2.85), (7.05, 1.9), (7.8, 1.45), (8.1, 1.05), (8.9, 1.1), (9.4, 1.6), (10.0, 2.4), (10.6, 3.0))      # height, half the width
CROWN_LIGHT = ((3.95, 0.62), (4.4, 0.80), (4.9, 0.66), (5.15, 0.32), (5.7, 0.34), (6.05, 0.62), (6.4, 0.78), (6.8, 0.62), (7.1, 0.28), (7.8, 0.34), (8.1, 0.52), (9.0, 0.58), (9.7, 0.80), (10.6, 0.92))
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
    """A pack frame on the sample grid: its axis on the common one, at its own size, which is the original's."""
    scale = SCALE
    return sample(whole_glass(picture)[..., :3], (x - AXIS[0]) * scale + axis[0], (y - AXIS[1]) * scale + axis[1])


class Metal:
    """The original's metal by angle and radius, read off its frames: the hands never reach it, so the frames' median is the case."""

    def __init__(self, original: np.ndarray) -> None:
        yy, xx = np.mgrid[:UNITS[1], :UNITS[0]] + 0.5
        radius, turn = np.hypot(xx - AXIS[0], yy - AXIS[1]), np.degrees(np.arctan2(xx - AXIS[0], AXIS[1] - yy))
        self.table = np.zeros((361, len(RADII), 3))
        for angle in range(361):
            near = np.exp(-0.5 * (((turn - angle + 180) % 360 - 180) / TURN) ** 2) * (original[..., 3] > 0)
            for k, at in enumerate(RADII):
                weight = near * np.clip(1 - np.abs(radius - at) / 0.6, 0, 1)
                self.table[angle, k] = (original[..., :3] * weight[..., None]).sum((0, 1)) / max(weight.sum(), 1e-9)

    def at(self, turn: np.ndarray, radius: np.ndarray) -> np.ndarray:
        """The bezel's line inside `INNER`, the metal outside it: the line's grey does not run into the gold."""
        column = np.where(radius < INNER, 0, np.interp(radius, RADII[1:], range(1, len(RADII))))
        return np.stack([ndi.map_coordinates(self.table[..., k], (turn % 360, column), order=1, mode="nearest") for k in range(3)], -1)


def wear(cut: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The fine light and dark of the cut's metal, about 1; its own large light is taken out."""
    size = cut.shape[1]
    scale = CASE_RADIUS * size / OUTER
    radius, turn = np.hypot(x - AXIS[0], y - AXIS[1]), np.arctan2(x - AXIS[0], AXIS[1] - y)
    middle = 18.6 + 0.6 * np.clip(radius - 19, -1, 1)      # within the cut's own ring
    light = ndi.gaussian_filter(cut[..., :3] @ LUMA, scale / MASTER / FINE / 2)
    fine = light / np.maximum(ndi.gaussian_filter(light, scale * 0.35), 8)
    seen = sample(fine[..., None], middle * np.sin(turn) * scale + CASE_AXIS[0] * size, -middle * np.cos(turn) * scale + CASE_AXIS[1] * cut.shape[0], 1)[..., 0]
    return 1 + WEAR * np.clip(seen - 1, -0.5, 0.5)


def bow(x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The thin wire over the crown and its two short arms: RGB and cover."""
    wide, high, middle, half = WIRE
    turn = np.radians(np.arange(-100, 100.5, 0.5))
    path = np.stack([AXIS[0] + wide * np.sin(turn), middle - high * np.cos(turn) * np.where(np.abs(turn) > np.pi / 2, 0.9, 1)], -1)
    ends = [np.stack([np.linspace(path[k, 0], AXIS[0], 60), np.linspace(path[k, 1], 5.5, 60)], -1) for k in (0, -1)]
    path = np.concatenate([path, *ends])
    far, nearest = cKDTree(path).query(np.stack([x, y], -1), distance_upper_bound=2.0)
    aside = np.where(np.isfinite(far), (y - path[np.minimum(nearest, len(path) - 1), 1]) + 0.6 * (x - path[np.minimum(nearest, len(path) - 1), 0]), 0) / half
    light = np.where(y > 4.95, 0.62, 1.0) - 0.20 * np.clip(aside, -1, 1) - 0.12 * np.clip(far / half, 0, 1) ** 2
    return WIRE_COLOUR * light[..., None], far <= half


def crown(x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    half = np.interp(y, *zip(*CROWN, strict=True))
    seen = (np.abs(x - AXIS[0]) <= half) & (y >= CROWN[0][0]) & (y < CROWN[-1][0]) & (np.hypot(x - AXIS[0], y - AXIS[1]) > OUTER - 0.05)
    across = np.clip((x - AXIS[0]) / half, -1, 1)
    light = np.interp(y, *zip(*CROWN_LIGHT, strict=True)) * (1 - 0.62 * np.abs(across + 0.18).clip(0, 1) ** 2.2)
    colour = gold(np.clip(light, 0, 1))
    silver = np.interp(y, (7.8, 8.2, 9.2, 10.0), (0, 0.75, 0.6, 0))[..., None]      # the neck is steel
    grey = (colour @ LUMA)[..., None] * np.array((1.04, 0.99, 0.94))
    return colour + (grey - colour) * silver, seen


def case(metal: Metal, cut: np.ndarray, x: np.ndarray, y: np.ndarray, rim: str = "plain") -> tuple[np.ndarray, np.ndarray]:
    """The case, its crown and its bow, with no glass: RGB and cover."""
    radius, turn = np.hypot(x - AXIS[0], y - AXIS[1]), np.degrees(np.arctan2(x - AXIS[0], AXIS[1] - y))
    ring = (radius <= OUTER) & (radius >= GLASS)
    colour = metal.at(turn, radius) * wear(cut, x, y)[..., None]
    if rim == "seen":
        share = np.clip((np.abs(turn) - 80) / 40, 0, 1) * np.exp(-0.5 * ((radius - 19.4) / 0.32) ** 2)
        colour = np.maximum(colour, RIM * share[..., None])
    cover = ring
    for part, seen in (bow(x, y), crown(x, y)):
        seen = seen & ~ring
        colour, cover = np.where(seen[..., None], part, colour), cover | seen
    return colour.clip(0, 255), cover.astype(float)


def glass_shadow(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """What the dark gap between the metal and the dial leaves of the dial's light."""
    radius, turn = np.hypot(x - AXIS[0], y - AXIS[1]), np.degrees(np.arctan2(np.abs(x - AXIS[0]), AXIS[1] - y))
    inward = np.clip((radius - GAP_WIDE[0]) / (GAP_WIDE[1] - GAP_WIDE[0]), 0, 1)
    return 1 - np.interp(turn, *zip(*GAP, strict=True)) * inward * inward * (3 - 2 * inward)


def down(values: np.ndarray) -> np.ndarray:
    h, w = values.shape[:2]
    return values.reshape(h // FINE, FINE, w // FINE, FINE, -1).mean((1, 3))


def pictures(pack: list[np.ndarray], cut: np.ndarray, original: np.ndarray, rim: str = "plain") -> list[np.ndarray]:
    """The 30 frames, RGBA 0..255."""
    x, y = grid()
    model = pack[DIAL]
    middle = axis_of(model)
    axes = []
    for picture in pack:
        dx, dy = shift_to(picture, model)
        axes.append((middle[0] + dx, middle[1] + dy))
    dial, other = laid(model, axes[DIAL], x, y), laid(pack[COVERED], axes[COVERED], x, y)
    inside = np.hypot(x - AXIS[0], y - AXIS[1]) <= GLASS
    hub = np.clip((1.75 - np.hypot(x - AXIS[0], y - AXIS[1])) / 0.25, 0, 1)
    covered = np.clip(near_hands(x, y, DIAL, 1.9, 0.8) - hub, 0, 1)[..., None]
    other = np.clip(other + np.median(dial[inside], 0) - np.median(other[inside], 0), 0, 255)
    lighter = np.clip((ndi.gaussian_filter((other - dial) @ LUMA, FINE / 2) + 6) / 6, 0, 1)[..., None]      # not where the other frame has a hand of its own
    dial = dial + (other - dial) * covered * lighter
    metal, cover = case(Metal(original), cut, x, y, rim)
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


def original_of(folder: Path) -> np.ndarray:
    return np.median([read(folder / f"f{n}.png") for n in range(FRAMES)], 0)


def build(root: Path, pack: Path, out: Path, rim: str = "plain") -> Path:
    made = pictures([read(pack / f"f{n:03d}.png") for n in range(FRAMES)], read(root / CASE), original_of(root / ORIGINAL), rim)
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
    make.add_argument("--rim", choices=("plain", "seen"), default="plain")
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
    print(build(root, args.pack, args.out, args.rim))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
