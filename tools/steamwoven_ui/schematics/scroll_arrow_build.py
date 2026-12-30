#!/usr/bin/env python3
"""ARC-UI-5977: the two green triangles that scroll the schematics list (`plate.scrllup`, `plate.scrlldwn`, arts 317 and 318, idle, hover and pressed), with the original's bevel.

    PY -B tools/steamwoven_ui/schematics/scroll_arrow_build.py build --out DIR [--local-root DIR]      # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/schematics/scroll_arrow_build.py compare DIR [--local-root DIR]          # each side's bevel and the glass against the original, luma
    PY -B tools/steamwoven_ui/schematics/scroll_arrow_build.py self-test

The original's brass edge is a bevel of two facets: an outer one that falls away to the ground and a wider inner one, bright at the left and the top, brown at the right and at the foot. `fitted` lays straight facets on the
outline the kit had (place and size stay) and finds the colours whose means over the original's pixels are those pixels; so width, light and tone are the original's and its pixel steps are not. The facets take the common brass wear
(SWI-KIT-9). The glass keeps the drawing of the Codex sheet (ARC-UI-3323), on the original's own green, lit at its left and upper edge.
Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.controls import small_kit  # noqa: E402

LUMA = np.array([0.299, 0.587, 0.114])
STATES = {"idle": "", "pressed": "_pressed", "hover": "_hover"}
LIP = 1.0                            # units: the glass is lit or shaded this far from the bevel
FINE = 12                            # samples a unit and side
KNOTS = 3                            # places along a side with a colour of their own
EVEN = 0.05                          # how much neighbouring colours are held together
CREASE = (0.10, 0.22)                # units, share of the light: the fine dark line where the glass sits in the brass
RIDGE = (0.09, 0.16)                 # units, share: the worn, lighter line on the ridge
SHADOW = ((0.45, 0.5), 0.22, 0.70)   # units to the right and down, softness in units, strength: the shadow on the ground, under the idle plate only (a state is laid over it)
FOOT = (0.55, 0.60)                  # units above the canvas's end where the foot's brass ends (the original's last row there is black: shadow, not brass), the light of its shaded edge
DRAWING = 0.55                       # share of the sheet's light and dark in the glass


@dataclass(frozen=True)
class Arrow:
    name: str
    folder: str
    units: tuple[int, int]
    master: tuple[int, int]
    corners: tuple[tuple[float, float], ...]   # px on the master, clockwise from the upper left: those the kit had
    sides: tuple[str, ...]                     # the side from each corner to the next
    outer: tuple[float, ...]                   # units inside the outline, by side: the ridge between the facets
    inner: tuple[float, ...]                   # the same: where the glass begins


ARROWS = (
    Arrow("scrllup", "317-ScrllUP", (11, 15), (42, 54), ((21.0, 1.2), (41.4, 54.0), (0.6, 54.0)), ("right", "foot", "left"), (0.4, 1.0, 0.5), (1.4, 2.0, 1.5)),
    Arrow("scrlldwn", "318-ScrllDWN", (11, 14), (42, 48), ((0.7, 0.0), (41.4, 0.0), (21.05, 46.8)), ("top", "right", "left"), (0.9, 0.4, 0.6), (2.0, 1.4, 1.4)),
)


def shape(arrow: Arrow, x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Of points in units: how far inside each side (last axis: the sides) and where along it, 0..1."""
    scale = np.array(arrow.units) / np.array(arrow.master)
    corners = np.array(arrow.corners) * scale
    away, along = [], []
    for a, b in zip(corners, np.roll(corners, -1, 0)):
        way = (b - a) / np.hypot(*(b - a))
        away.append(way[0] * (y - a[1]) - way[1] * (x - a[0]))
        along.append(((x - a[0]) * way[0] + (y - a[1]) * way[1]) / np.hypot(*(b - a)))
    return np.stack(away, -1), np.clip(np.stack(along, -1), 0, 1)


def basis(arrow: Arrow, x: np.ndarray, y: np.ndarray, soft: float) -> tuple[np.ndarray, np.ndarray]:
    """The share of every brass and every glass colour at the points; `soft`: the width of a border between two of them, units."""
    away, along = shape(arrow, x, y)
    depth = away / np.array(arrow.inner)                                          # the mitre runs from the outline's corner to the glass's
    side = np.eye(3)[depth.argmin(-1)] if soft == 0 else _softly(depth, soft)
    def past(limit: np.ndarray | float) -> np.ndarray:
        return (away > limit).astype(float) if soft == 0 else np.clip((away - limit) / soft + 0.5, 0, 1)
    inside, ridge, glass = past(0).min(-1), past(np.array(arrow.outer)), past(np.array(arrow.inner)).min(-1)
    hats = np.clip(1 - np.abs(along[..., None] * (KNOTS - 1) - np.arange(KNOTS)), 0, 1) * side[..., None]
    metal = np.concatenate([(hats * band[..., None]).reshape(*glass.shape, -1) for band in (inside[..., None] * (1 - ridge), (inside - glass)[..., None] * ridge)], -1)
    metal *= ((inside - glass) / np.maximum(metal.sum(-1), 1e-6))[..., None]
    lip = np.clip(1 - (away - np.array(arrow.inner)) / LIP, 0, 1) * glass[..., None]
    width, height = arrow.units
    pane = np.stack([glass, glass * (y / height - 0.5), glass * (x / width - 0.5)], -1)
    return metal, np.concatenate([pane, lip], -1)


def _softly(away: np.ndarray, soft: float) -> np.ndarray:
    """Which side a point belongs to; the mitre is one pixel soft."""
    share = np.clip((away.min(-1, keepdims=True) - away) / soft + 1, 0, 1)
    return share / share.sum(-1, keepdims=True)


def grid(size: tuple[int, int], units: tuple[int, int]) -> tuple[np.ndarray, np.ndarray]:
    yy, xx = np.mgrid[:size[1], :size[0]] + 0.5
    return xx * units[0] / size[0], yy * units[1] / size[1]


def by_pixel(values: np.ndarray, units: tuple[int, int]) -> np.ndarray:
    width, height = units
    return values.reshape(height, FINE, width, FINE, -1).mean((1, 3)).reshape(width * height, -1)


def fitted(arrow: Arrow, frames: list[np.ndarray]) -> tuple[np.ndarray, list[np.ndarray]]:
    """The brass colours, shared by all frames, and the glass colours of each frame (RGB)."""
    width, height = arrow.units
    metal, pane = (by_pixel(part, arrow.units) for part in basis(arrow, *grid((width * FINE, height * FINE), arrow.units), 0))
    cover = metal.sum(1) + pane[:, 0]
    m, g = metal.shape[1], pane.shape[1]
    rows, wanted = [], []
    for k, frame in enumerate(frames):
        use = (frame[..., 3].reshape(-1) > 128) & (cover > 0.45)
        block = np.zeros((use.sum(), m + g * len(frames)))
        block[:, :m], block[:, m + k * g:m + (k + 1) * g] = metal[use], pane[use]
        rows.append(block)
        wanted.append(frame[..., :3].reshape(-1, 3)[use] * cover[use][:, None])      # the original's edge pixels are full: only the covered share is the facet's
    hold = []
    for band in range(2):
        for side in range(3):
            for knot in range(KNOTS - 1):
                line = np.zeros(m + g * len(frames))
                line[(band * 3 + side) * KNOTS + knot:(band * 3 + side) * KNOTS + knot + 2] = (EVEN * 10, -EVEN * 10)
                hold.append(line)
    for k in range(len(frames)):
        for j in range(1, g):
            line = np.zeros(m + g * len(frames))
            line[m + k * g + j] = EVEN * 10
            hold.append(line)
    hold = np.array(hold)
    found = np.linalg.lstsq(np.vstack([*rows, hold]), np.vstack([*wanted, np.zeros((len(hold), 3))]), rcond=None)[0]
    return np.clip(found[:m], 4, 235), [found[m + k * g:m + (k + 1) * g] for k in range(len(frames))]


def drawing(sheet: np.ndarray, glass: np.ndarray) -> np.ndarray:
    """The light and dark of the sheet's glass, about 1; its broad light is taken out."""
    luma = sheet[..., :3] @ LUMA
    weight = ndi.gaussian_filter(glass, 6.0) + 1e-6
    return np.where(glass > 0, 1 + DRAWING * (luma / np.maximum(ndi.gaussian_filter(luma * glass, 6.0) / weight, 1) - 1), 1.0)


def picture(arrow: Arrow, metal_colours: np.ndarray, glass_colours: np.ndarray, sheet: np.ndarray, shadow: bool) -> np.ndarray:
    """One state, RGBA 0..255."""
    fine = 4
    size = (arrow.master[0] * fine, arrow.master[1] * fine)
    x, y = grid(size, arrow.units)
    metal, pane = basis(arrow, x, y, 0.06)
    away, _ = shape(arrow, x, y)
    near, side = away.min(-1), (away / np.array(arrow.inner)).argmin(-1)
    mine = np.take_along_axis(away, side[..., None], -1)[..., 0]
    cover = metal.sum(-1)
    end = np.zeros(3)
    if "foot" in arrow.sides:
        end[arrow.sides.index("foot")] = FOOT[0]
        outer, inner = (slice((band * 3 + arrow.sides.index("foot")) * KNOTS, (band * 3 + arrow.sides.index("foot") + 1) * KNOTS) for band in range(2))
        metal_colours = metal_colours.copy()
        metal_colours[outer] = metal_colours[inner] * FOOT[1]
    colour = np.clip(metal @ metal_colours, 0, 255)
    ridge = np.exp(-0.5 * ((mine - np.array(arrow.outer)[side]) / RIDGE[0]) ** 2) * cover * (side != arrow.sides.index("right"))
    colour *= (1 + RIDGE[1] * ridge)[..., None]
    green = np.clip(pane @ glass_colours, 0, 255)
    whole = colour + green
    whole *= (1 - CREASE[1] * np.exp(-0.5 * ((away - np.array(arrow.inner)).min(-1) / CREASE[0]) ** 2))[..., None]
    alpha = np.clip((away - end).min(-1) / 0.06 + 0.5, 0, 1)
    def down(values: np.ndarray) -> np.ndarray:
        return values.reshape(arrow.master[1], fine, arrow.master[0], fine, -1).mean((1, 3))
    shown, seen, brassy, glassy = down(whole * alpha[..., None]), down(alpha)[..., 0], down(cover)[..., 0], down(pane[..., 0])[..., 0]
    rgb = shown / np.maximum(seen, 1e-6)[..., None]
    rgb = brass.worn(rgb, brassy, edge=0.25)
    marks = drawing(sheet, (sheet[..., 3] > 250) * (ndi.minimum_filter(glassy, 3) > 0.5).astype(float))
    rgb = np.clip(rgb * (1 + (marks - 1) * glassy)[..., None], 0, 255)
    if shadow:
        px = np.array(arrow.master) / np.array(arrow.units)
        far = np.pad(seen, ((0, 12), (0, 0)), mode="constant")
        dark = SHADOW[2] * ndi.gaussian_filter(ndi.shift(far, (SHADOW[0][1] * px[1], SHADOW[0][0] * px[0]), order=1), SHADOW[1] * px[::-1])[:seen.shape[0]] * (1 - seen)
        rgb, seen = rgb * (seen / np.maximum(seen + dark, 1e-6))[..., None], seen + dark
    return np.dstack([np.where(seen[..., None] > 0, rgb, 0), seen * 255])


def frames_of(root: Path, arrow: Arrow) -> list[np.ndarray]:
    button = small_kit.button_named(arrow.name)
    return [np.asarray(Image.open(root / "census" / "frames" / arrow.folder / f"f{button.frames[state]}.png").convert("RGBA"), float) for state in STATES]


def build(root: Path, out: Path) -> list[Path]:
    sheets, _ = small_kit.codex_parts(root / "small-sheets", [small_kit.button_named(arrow.name) for arrow in ARROWS])
    out.mkdir(parents=True, exist_ok=True)
    paths = []
    for arrow in ARROWS:
        metal, glass = fitted(arrow, frames_of(root, arrow))
        for colours, end in zip(glass, STATES.values(), strict=True):
            ident = f"plate.{arrow.name}{end}"
            sheet = np.frombuffer(bytes(sheets[ident].data), np.uint8).reshape(arrow.master[1], arrow.master[0], 4).astype(float)
            paths.append(out / f"{ident}.png")
            Image.fromarray(np.clip(np.rint(picture(arrow, metal, colours, sheet, not end)), 0, 255).astype(np.uint8), "RGBA").save(paths[-1])
    return paths


def zones(arrow: Arrow, rgba: np.ndarray) -> dict[str, float]:
    """Mean luma of the original's pixels, or of a picture brought to them, by side and facet, and of the glass."""
    width, height = arrow.units
    x, y = grid((width, height), arrow.units)
    away, along = shape(arrow, x, y)
    side = (away / np.array(arrow.inner)).argmin(-1)
    near = np.take_along_axis(away, side[..., None], -1)[..., 0]
    outer, inner = np.array(arrow.outer)[side], np.array(arrow.inner)[side]
    share = rgba[..., 3:] / 255
    small = np.dstack([np.asarray(Image.fromarray(plane.astype(np.float32), "F").resize((width, height), Image.BOX)) for plane in np.moveaxis(np.dstack([rgba[..., :3] * share, share]), 2, 0)])
    luma = small[..., :3] @ LUMA / np.maximum(small[..., 3], 1e-6)
    out = {}
    for k, name in enumerate(arrow.sides):
        mine = (side == k) & (small[..., 3] > 0.45)
        out[f"{name} outer"], out[f"{name} inner"] = luma[mine & (near > 0) & (near <= outer)].mean(), luma[mine & (near > outer) & (near <= inner)].mean()
    out["glass"] = luma[near > inner].mean()
    return out


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.schematics import test_scroll_arrow_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_scroll_arrow_build)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, check = sub.add_parser("build"), sub.add_parser("compare")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    check.add_argument("folder", type=Path)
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
    for arrow in ARROWS:
        for frame, (state, end) in zip(frames_of(root, arrow), STATES.items(), strict=True):
            before, after = zones(arrow, frame), zones(arrow, np.asarray(Image.open(args.folder / f"plate.{arrow.name}{end}.png").convert("RGBA"), float))
            print(f"{arrow.name:9s}{state:8s} " + "  ".join(f"{name} {before[name]:.0f}->{after[name]:.0f}" for name in before))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
