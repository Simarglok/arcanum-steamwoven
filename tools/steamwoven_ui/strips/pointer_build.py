#!/usr/bin/env python3
"""ARC-UI-6768: four small parts drawn as clean shapes: the clock's needle (`gauge.timepnts`, art 216), the aptitude pointer (`gauge.mt_apt`, 255) and the scroll thumb's cap and foot (`gauge.scrllslidet`, `gauge.scrllslideb`, 238 and 240).

    PY -B tools/steamwoven_ui/strips/pointer_build.py build --out DIR [--local-root DIR]      # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/strips/pointer_build.py compare DIR [--local-root DIR]          # each part against the original, by original pixel
    PY -B tools/steamwoven_ui/strips/pointer_build.py self-test

A smooth enlargement of so small an art is blurred, and a redraw keeps its pixel steps. Here the outline is geometry laid through the original's steps, and the colours are the original's own.
The needle and the pointer are flat facets, each in the colour of the original's pixels it covers. The cap and the foot are a brass shell round the thumb's green glass: a rounded ring lit from the upper left with the original's gleam
at the glass, in the original's metal colours, whose broad light and hue follow the original's pixels. Where they meet the thumb's middle piece both take its own column colours, so no joint shows.
Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import interpolate, ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

FINE = 16                 # samples a master pixel and side
LUMA = np.array([0.299, 0.587, 0.114])
Points = tuple[tuple[float, float], ...]


@dataclass(frozen=True)
class Facets:
    """A part of flat facets: later ones lie over earlier ones; a colour is the original's own."""
    folder: str
    units: tuple[int, int]
    master: tuple[int, int]
    outlines: tuple[Points, ...]                  # units
    facets: tuple[tuple[str, Points], ...]        # colour, units; cut by the outlines


@dataclass(frozen=True)
class Shell:
    """A brass end of the thumb round its glass."""
    folder: str
    units: tuple[int, int]
    master: tuple[int, int]
    corner: tuple[float, float]                   # the round corner of the free end, units
    glass: tuple[tuple[float, float, float], ...]  # height from the seam, left and right border, units; the last is its tip
    lip: float                                    # width of the polished ring round the glass, units
    gleam: tuple[float, float]                    # the way to the lip's brightest place (x, y), from the glass
    seam_below: bool


NEEDLE = Facets("216-TimePnts", (5, 29), (18, 102), (
    ((0, 0), (5, 0), (5, 0.5), (2.5, 3.1), (0, 0.5)),
    ((2.5, 25.8), (5, 28.5), (5, 29), (0, 29), (0, 28.5))), (
    # the upper arrow: its left side lit, the right one turned away from the light
    ("c69452", ((0, 0), (5, 0), (5, 3.2), (0, 3.2))),
    ("8c6b42", ((0, 0), (1.0, 0), (0.35, 0.95), (0, 0.6))),
    ("846339", ((3.0, 0), (4.0, 0), (2.5, 3.2), (2.5, 3.0))),
    ("5a4229", ((4.0, 0), (5, 0), (5, 1), (2.5, 3.2))),
    # the lower one: a lit side with a bright edge, the bright ridge, the side in shadow
    ("c69452", ((0, 25.5), (2.5, 25.5), (2.5, 29), (0, 29))),
    ("dead63", ((2.5, 25.6), (2.5, 26.6), (0.9, 28.3), (0, 28.6), (0, 28.3))),
    ("dead63", ((2.5, 25.6), (3.0, 29), (2.0, 29))),
    ("846339", ((2.5, 25.6), (4.0, 29), (3.0, 29))),
    ("5a4229", ((2.5, 25.6), (5.2, 28.5), (5.2, 29), (4.0, 29)))))

APTITUDE = Facets("255-MT_Apt", (14, 6), (48, 24), (((0, 2.75), (5.2, 0), (14, 0), (14, 6), (5.9, 6)),), (
    ("801414", ((0, 0), (14, 0), (14, 6), (0, 6))),
    ("7c1c20", ((0, 2.75), (5.2, 0), (14, 0), (14, 0.8), (5.4, 0.8), (1.6, 2.75))),
    ("76161a", ((1.6, 2.75), (6.3, 4.4), (14, 4.4), (14, 6), (5.9, 6))),
    ("38312b", ((0, 2.75), (6.15, 5.15), (14, 5.15), (14, 6), (5.9, 6)))))

CAP = Shell("238-ScrllSlideT", (11, 5), (42, 18), (2.2, 1.7), ((0, 2.0, 8.0), (1, 3.1, 8.0), (2, 3.9, 7.6), (2.75, 4.4, 6.7), (3.1, 5.5, 5.5)), 1.0, (-0.8, -0.6), True)
FOOT = Shell("240-ScrllSlideB", (11, 7), (42, 24), (3.0, 2.6), ((0, 2.0, 8.0), (1.2, 2.2, 8.6), (2.2, 3.0, 8.0), (3.0, 4.2, 6.8), (3.4, 5.5, 5.5)), 1.0, (-0.75, 0.66), False)
PARTS = {"gauge.timepnts": NEEDLE, "gauge.mt_apt": APTITUDE, "gauge.scrllslidet": CAP, "gauge.scrllslideb": FOOT}
MIDDLE = "787-ScrllSlideM1"
MIDDLE_PART = "gauge.scrllslidem1"
SEAM = 1.2                # units from the seam over which an end takes the middle piece's columns
ROUND = 1.5               # units over which the shell curves down to an edge
LIGHT = np.array([-0.55, -0.60, 0.58])       # from the upper left (SWI-KIT-8)
CREASE = (0.16, 0.30)     # units, share of the light: the dark line where the glass sits in the brass
BROAD = 0.9               # original pixels: the light and hue of the metal follow the original's this broadly
HUE = 0.12                # the most a colour channel follows them apart from the light
BRASS = ("060302", "281b13", "4f391f", "6d532e", "826033", "a08048", "b0a286", "dbd6b7")   # the original's own metal colours, dark to bright


def grid(part: Facets | Shell, across: int) -> tuple[np.ndarray, np.ndarray]:
    """The units of the centres of `across` x `across` samples a master pixel."""
    (w, h), (mw, mh) = part.units, part.master
    yy, xx = np.mgrid[:mh * across, :mw * across] + 0.5
    return xx * w / (mw * across), yy * h / (mh * across)


def inside(points: Points, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """Whether each point lies in the polygon (even-odd)."""
    out = np.zeros(x.shape, bool)
    for (ax, ay), (bx, by) in zip(points, (*points[1:], points[0]), strict=True):
        if ay == by:
            continue
        out ^= ((ay > y) != (by > y)) & (x < (bx - ax) * (y - ay) / (by - ay) + ax)
    return out


def rgb(code: str) -> np.ndarray:
    return np.array([int(code[k:k + 2], 16) for k in (0, 2, 4)], float)


def facet_picture(part: Facets) -> tuple[np.ndarray, np.ndarray]:
    x, y = grid(part, FINE)
    cover = np.any([inside(points, x, y) for points in part.outlines], 0)
    colour = np.zeros((*x.shape, 3))
    for code, points in part.facets:
        colour[inside(points, x, y)] = rgb(code)
    return colour, cover.astype(float)


def shell(part: Shell, across: int) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """On the sample grid: whether the end covers a point, whether its glass does, the light on its brass (0 dark to 1 brightest) and the units from the seam."""
    x, y = grid(part, across)
    (w, h), (rx, ry) = part.units, part.corner
    seam = h - y if part.seam_below else y
    aside = np.clip(np.maximum(rx - x, x - (w - rx)) / rx, 0, None)
    cover = aside ** 2 + (np.clip(ry - (h - seam), 0, None) / ry) ** 2 <= 1
    heights, lefts, rights = (np.array(v) for v in zip(*part.glass, strict=True))
    at = np.clip(seam, 0, heights[-1])
    pane = (x >= interpolate.PchipInterpolator(heights, lefts)(at)) & (x <= interpolate.PchipInterpolator(heights, rights)(at)) & (seam <= heights[-1])
    pitch = (h / y.shape[0], w / y.shape[1])
    room = int(np.ceil(3 / pitch[0]))                    # past the seam the shell goes on, so its rings do not bend in there
    more = ((0, room), (0, 0)) if part.seam_below else ((room, 0), (0, 0))
    keep = slice(0, y.shape[0]) if part.seam_below else slice(room, None)
    def away(mask: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        """How far inside the mask, and the way out of it (x, y)."""
        far = ndi.distance_transform_edt(np.pad(np.pad(mask, more, mode="edge"), ((0, 0), (1, 1))), sampling=pitch)[:, 1:-1]
        down, right = np.gradient(ndi.gaussian_filter(far, 0.10 / pitch[0]), *pitch)
        size = np.maximum(np.hypot(right, down), 1e-6)
        return far[keep], np.stack([-right / size, -down / size], -1)[keep]
    from_edge, outward = away(cover)
    from_glass, inward = away(~pane)
    # the shell is a rounded ring: it falls away to the outline and to the glass
    rise = np.clip(from_edge / ROUND, 0, 1), np.clip(from_glass / ROUND, 0, 1)
    tilt = outward * (0.95 * (1 - rise[0]) ** 0.8)[..., None] + inward * (0.55 * (1 - rise[1]))[..., None]
    size = np.hypot(tilt[..., 0], tilt[..., 1])
    tilt /= np.maximum(size / 0.97, 1)[..., None]
    facing = np.clip(tilt @ LIGHT[:2] + np.sqrt(np.clip(1 - (tilt ** 2).sum(-1), 0, 1)) * LIGHT[2], 0, 1)
    light = 0.04 + 0.46 * facing + 0.55 * facing ** 14
    # the polished lip round the glass: bright at the left, as the original has it at the cap and at the foot
    lip = np.exp(-0.5 * ((from_glass - part.lip / 2) / (part.lip / 3)) ** 2) * np.clip(-(inward @ part.gleam), 0, 1) ** 2 * np.clip(seam / 0.8, 0, 1)
    light = light + 0.75 * lip - CREASE[1] * np.exp(-0.5 * (from_glass / CREASE[0]) ** 2)
    return cover.astype(float), pane, np.clip(light, 0, 1), seam


def brass(light: np.ndarray) -> np.ndarray:
    steps = np.linspace(0, 1, len(BRASS))
    return np.stack([np.interp(light, steps, [rgb(code)[k] for code in BRASS]) for k in range(3)], -1)


def by_pixel(values: np.ndarray, units: tuple[int, int]) -> np.ndarray:
    """Means over the original's pixels; the sample grid need not divide into them."""
    height, width = values.shape[:2]
    rows, columns = (np.minimum(((np.arange(n) + 0.5) * u / n).astype(int), u - 1) for n, u in ((height, units[1]), (width, units[0])))
    flat = (rows[:, None] * units[0] + columns).ravel()
    many = np.bincount(flat, minlength=units[0] * units[1])
    planes = values.reshape(height * width, -1)
    return np.stack([np.bincount(flat, planes[:, k], len(many)) / many for k in range(planes.shape[1])], -1)


def spread(values: np.ndarray, weight: np.ndarray, part: Shell, shape: tuple[int, int], soft: float) -> np.ndarray:
    """Values of the original's pixels as a smooth field on the sample grid; pixels without weight take their neighbours'."""
    w, h = part.units
    planes = []
    mass = ndi.gaussian_filter(weight.reshape(h, w), soft, mode="nearest") + 1e-6
    rows, columns = (np.arange(shape[0]) + 0.5) * h / shape[0] - 0.5, (np.arange(shape[1]) + 0.5) * w / shape[1] - 0.5
    for plane in np.moveaxis(values.reshape(h, w, -1), 2, 0):
        field = ndi.gaussian_filter(plane * weight.reshape(h, w), soft, mode="nearest") / mass
        planes.append(ndi.map_coordinates(field, np.meshgrid(rows, columns, indexing="ij"), order=1, mode="nearest"))
    return np.stack(planes, -1)


def shell_picture(part: Shell, frame: np.ndarray, middle: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """`middle`: the colours of the thumb's middle piece, one a master column."""
    cover, pane, light, seam = shell(part, FINE)
    x, _ = grid(part, FINE)
    metal = brass(light)
    theirs, seen = frame[..., :3].reshape(-1, 3), frame[..., 3].ravel() > 128
    glassy = by_pixel(pane.astype(float), part.units)[:, 0]
    covered = by_pixel(cover, part.units)[:, 0]
    # the broad light and hue of the metal are the original's
    ours = by_pixel(metal * (cover * ~pane)[..., None], part.units) / np.maximum(covered - glassy, 1e-6)[:, None]
    weight = seen * np.clip(covered - glassy, 0, 1) ** 2
    wanted, have = (spread(values, weight, part, x.shape, BROAD) for values in (theirs, ours))
    level = np.clip((wanted @ LUMA) / np.maximum(have @ LUMA, 4), 0.35, 2.0)[..., None]
    metal = metal * level * np.clip(wanted / np.maximum(have, 4) / level, 1 - HUE, 1 + HUE)
    green = spread(theirs, seen * (glassy > 0.6) * glassy, part, x.shape, 0.45)
    colour = np.where(pane[..., None], green, metal)
    centres = (np.arange(len(middle)) + 0.5) * part.units[0] / len(middle)
    column = np.stack([np.interp(x[0], centres, middle[:, k]) for k in range(3)], -1)
    near = np.clip(1 - seam / SEAM, 0, 1)
    near = (near * near * (3 - 2 * near))[..., None]
    return np.clip(colour * (1 - near) + column * near, 0, 255), cover


def picture(name: str, frame: np.ndarray, middle: np.ndarray) -> np.ndarray:
    """The master, RGBA 0..255."""
    part = PARTS[name]
    colour, cover = facet_picture(part) if isinstance(part, Facets) else shell_picture(part, frame, middle)
    width, height = part.master
    shown, seen = ((values.reshape(height, FINE, width, FINE, -1)).mean((1, 3)) for values in (colour * cover[..., None], cover))
    return np.dstack([shown / np.maximum(seen, 1e-6), seen * 255])


def read(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGBA"), float)


def frame_of(root: Path, folder: str) -> np.ndarray:
    return read(root / "census" / "frames" / folder / "f0.png")


def build(root: Path, out: Path) -> list[Path]:
    out.mkdir(parents=True, exist_ok=True)
    middle = read(root / "masters" / f"{MIDDLE_PART}.png")[..., :3].mean(0)
    paths = []
    for name, part in PARTS.items():
        paths.append(out / f"{name}.png")
        Image.fromarray(np.clip(np.rint(picture(name, frame_of(root, part.folder), middle)), 0, 255).astype(np.uint8), "RGBA").save(paths[-1])
    return paths


def differences(name: str, made: np.ndarray, frame: np.ndarray) -> tuple[float, float, float]:
    """Against the original: mean luma of the original and of the part over its pixels, and the mean distance of a pixel's colour (RGB)."""
    part = PARTS[name]
    share = made[..., 3:] / 255
    means = by_pixel(np.dstack([made[..., :3] * share, share]), part.units)
    use = (frame[..., 3].ravel() > 128) & (means[:, 3] > 0.45)
    ours, theirs = means[use, :3] / means[use, 3:], frame[..., :3].reshape(-1, 3)[use]
    return float((theirs @ LUMA).mean()), float((ours @ LUMA).mean()), float(np.abs(ours - theirs).mean())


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
        import unittest
        from tools.steamwoven_ui.strips import test_pointer_build
        return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_pointer_build)).wasSuccessful() else 1
    root = args.local_root or prompt_library.default_local_root()
    if args.command == "build":
        if root.resolve() not in args.out.resolve().parents:
            print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
            return 2
        for path in build(root, args.out):
            print(path)
        return 0
    for name, part in PARTS.items():
        theirs, ours, away = differences(name, read(args.folder / f"{name}.png"), frame_of(root, part.folder))
        print(f"{name:18s} luma {theirs:.0f}->{ours:.0f}  mean colour distance {away:.1f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
