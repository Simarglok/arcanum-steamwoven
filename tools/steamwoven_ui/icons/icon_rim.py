"""ARC-UI-6148, ARC-UI-6255: the rims of the message window's icons for the HD pack's frames: the hint (arts 438 and 444, one picture in the original), the exclamation mark (442) and the question mark (443).

    python3 -B tools/steamwoven_ui/icons/icon_rim.py --out FILE.png [--art 444|442|443] [--local-root DIR] [--pack DIR]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). The pack's frame `character-sheet/icons/levelupicon-f000.png` (256 x 256, 4 px a unit) lost the rim: a thin line at the left, the top and the right, none at the bottom, cut lower corners. The
original's rim is two units wide on all four sides, its corners are round (the steps of the original's px are no shape), and the stone lies in the rim's shadow under its top and its left. The rim is drawn by rule: form and broad tone from the original, the metal's fine
surface from the rim of the pack's own neighbour, the question mark (art 443). Everything inside the rim and its shadow stays the pack's, pixel by pixel. Local art in, local art out; no picture is in git, and the installed pack is only read.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

K, SIDE = 4, 256                       # px a unit, px of the frame
RIM = 2.0                              # units: the rim's width
OUTER, INNER = 4.4, 3.0                # units: the radii of the outer corner and of the inner one
BEVEL = (1.22, 0.74)                   # the light of the rim's outer edge and of its inner one: a low round bar
SHADE = ((1.9, 0.90), (1.2, 0.72))     # units and strength of the rim's shadow on the stone: under the top, beside the left
SHADED = 0.45                          # that strength under the top of 442 and 443: their stone has a part of the shadow already
LUMA = np.array([0.299, 0.587, 0.114])
OLD_SIDE, OLD_CORNER = 3.2, 6.6         # units: how far the pack's own rim of 442 and 443 reaches in on a side, and its notches at the corners
INWARDS = 1.8                           # units: that stone lies this much further in, clear of the old rim and short of the signs (the new rim hides the outer RIM units)
ALONG = 4.0                             # units along a side between a px laid over the old rim and the stone it is taken from
MITRE = 0.6                             # units: how softly two sides of the rim run into each other at a corner
NAMES = {444: "levelupicon", 442: "exclaimation_icon", 443: "question_icon"}      # art: the pack's frame
ICONS = "interface/character-sheet/icons"
PACK = Path.home() / "Library/Application Support/Arcanum Steamwoven Game/hd-packs/interface-redraw-4x"


def smooth(value: np.ndarray, width: float = 0.25) -> np.ndarray:
    """0 to 1 over `width` units about 0: an edge one px soft."""
    return np.clip(value / width + 0.5, 0, 1)


def shapes() -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """The plate (1 inside the round corners), the opening of the rim, and the place of each px in units."""
    y, x = (np.mgrid[0:SIDE, 0:SIDE] + 0.5) / K
    side = SIDE / K
    near_x, near_y = np.minimum(x, side - x), np.minimum(y, side - y)
    plate = smooth(OUTER - np.hypot(np.maximum(OUTER - near_x, 0), np.maximum(OUTER - near_y, 0)))
    in_x, in_y = near_x - RIM, near_y - RIM
    corner = INNER - np.hypot(np.maximum(INNER - in_x, 0), np.maximum(INNER - in_y, 0))
    return plate, smooth(np.where((in_x < INNER) & (in_y < INNER), corner, np.minimum(in_x, in_y))), x, y


def along(ring: np.ndarray, width: float) -> np.ndarray:
    """A side's values smoothed along it (px)."""
    return ndi.gaussian_filter1d(ring, width, axis=0, mode="nearest")


def rim(original: np.ndarray, neighbour: np.ndarray, even: bool = False) -> np.ndarray:
    """The rim's metal over the whole frame: each side's own tone from the original's two outer rows, the fine surface of the neighbour's rim over it, mitred at the corners.
    `even`: each row of that surface is taken about its own mean, so the dark outline of the neighbour's rim does not come along as a straight line that cuts through the round corners."""
    y, x = (np.mgrid[0:SIDE, 0:SIDE] + 0.5) / K
    side = SIDE / K
    depth = np.stack([y, x, side - y, side - x])               # top, left, bottom, right
    metal = np.zeros((4, SIDE, SIDE, 3))
    for i in range(4):
        old, near = (np.rot90(picture, -i) for picture in (original, neighbour))     # the side at the top, read from its left end
        tone = old[:2].mean(0)
        tone[:3], tone[-3:] = tone[3:9].mean(0), tone[-9:-3].mean(0)                 # the corners are cut: no tone of the black beside them
        tone = np.stack([np.interp((np.arange(SIDE) + 0.5) / K, np.arange(len(tone)) + 0.5, along(tone, 1.6)[:, c]) for c in range(3)], 1)
        light = near[: int(RIM * K)] @ LUMA
        light[:, :28], light[:, -28:] = light[:, 28:56], light[:, -56:-28]
        fine = np.clip(light / np.maximum(along(light.mean(0)[:, None], 14)[:, 0], 20), 0.45, 1.7)
        if even:
            light[:, :28], light[:, -28:] = light[:, 55:27:-1].copy(), light[:, -29:-57:-1].copy()       # mirrored, so no step stands where the corner begins
            fine = np.clip(1 + 0.8 * (light / np.maximum(along(light.T, 14).T, 20) - 1), 0.6, 1.5)
        drawn = np.zeros((SIDE, SIDE, 3))
        drawn[: int(RIM * K)] = fine[..., None] * tone
        drawn[int(RIM * K):] = tone
        metal[i] = np.rot90(drawn, i)
    if even:
        share = np.exp(-(depth - depth.min(0)) / MITRE)
        return (metal * share[..., None]).sum(0) / share.sum(0)[..., None]
    return np.take_along_axis(metal, depth.argmin(0)[None, ..., None], 0)[0]


def bare_stone(frame: np.ndarray) -> np.ndarray:
    """The frame with the stone running on where the pack's own rim and its notched corners lie: the stone inside them, moved outwards on the sides and mirrored in the corners. Further in every px stays."""
    y, x = (np.mgrid[0:SIDE, 0:SIDE] + 0.5) / K
    side = SIDE / K
    near_x, near_y = np.minimum(x, side - x), np.minimum(y, side - y)

    def taken(lay) -> np.ndarray:      # noqa: ANN001
        """The picture read at the place `lay` gives for each unit along x and along y."""
        return np.dstack([ndi.map_coordinates(frame[..., c], [lay[0] * K - 0.5, lay[1] * K - 0.5], order=1, mode="nearest") for c in range(3)])

    def mirrored(edge: float) -> np.ndarray:
        """The picture mirrored about a line `edge` units in."""
        return taken([np.where(at < edge, 2 * edge - at, np.where(at > side - edge, 2 * (side - edge) - at, at)) for at in (y, x)])

    def moved() -> np.ndarray:
        """The picture moved outwards on the nearest side, and along it towards the middle: no mark stands beside its own mirror image or itself."""
        out = lambda at: np.clip(at + INWARDS * np.where(at < side / 2, 1, -1), OLD_SIDE + 0.5, side - OLD_SIDE - 0.5)      # noqa: E731
        on = lambda at: at + ALONG * np.where(at < side / 2, 1, -1)      # noqa: E731
        flat = near_y < near_x
        return taken([np.where(flat, out(y), on(y)), np.where(flat, on(x), out(x))])
    at_side = smooth(OLD_SIDE - np.minimum(near_x, near_y), 0.5)[..., None]
    at_corner = smooth(OLD_CORNER - np.maximum(near_x, near_y), 1.0)[..., None]
    laid = moved()
    # The sign's glow comes along with the stone: over the old rim it is no redder than the stone where the rim began, and fades outwards.
    glow = lambda picture: picture[..., 0] - picture[..., 1:].max(2)      # noqa: E731
    line = [np.clip(at, OLD_SIDE + 0.5, side - OLD_SIDE - 0.5) * K - 0.5 for at in (y, x)]
    most = ndi.map_coordinates(ndi.gaussian_filter(glow(frame), 3), line, order=1) * np.clip(np.minimum(near_x, near_y) / OLD_SIDE, 0, 1)
    laid[..., 0] -= np.clip(glow(laid) - np.maximum(most, 12), 0, None)
    out = frame * (1 - at_side) + laid * at_side
    # The shadow under the rim runs on into the corners: the frame's own fall of light across the middle of its top and of its left.
    middle, deep = slice(SIDE // 4, 3 * SIDE // 4), slice(round(OLD_CORNER * K), round(2 * OLD_CORNER * K))
    top, left = (np.clip(ndi.gaussian_filter1d((lines @ LUMA).mean(1), 2) / (lines[deep] @ LUMA).mean(), 0, 1) for lines in (out[:, middle], out.transpose(1, 0, 2)[:, middle]))
    top[SIDE // 2:] = left[SIDE // 2:] = 1
    patch = mirrored(OLD_CORNER) * (np.where(np.arange(SIDE) < deep.start, top, 1)[:, None] * np.where(np.arange(SIDE) < deep.start, left, 1)[None])[..., None]
    return out * (1 - at_corner) + patch * at_corner


def build(original: np.ndarray, frame: np.ndarray, neighbour: np.ndarray, even: bool = False) -> np.ndarray:
    """The pack's frame with the original's rim: RGB arrays of 64 x 64 and twice 256 x 256."""
    plate, opening, x, y = shapes()
    near = np.minimum(np.minimum(x, y), SIDE / K - np.maximum(x, y))
    # How far across the bar a px lies, 0 at its outer edge, 1 at the stone: by both edges, so the light follows the round corners.
    # The picture's own edge is the plate's edge on the straight sides, so the plate gets a border of nothing.
    out, into = ndi.distance_transform_edt(np.pad(plate > 0.5, 1))[1:-1, 1:-1], ndi.distance_transform_edt(opening < 0.5)
    bar = np.interp(out / np.maximum(out + into, 1), (0, 0.25, 0.65, 1), (BEVEL[0], 1.06, 1.0, BEVEL[1]))[..., None]
    shade = 1 - np.maximum((SHADED if even else SHADE[0][1]) * np.clip(1 - (y - RIM) / SHADE[0][0] / 1.5, 0, 1), SHADE[1][1] * np.clip(1 - (x - RIM) / SHADE[1][0] / 1.5, 0, 1))
    stone = frame * np.where(near < RIM + 3 * SHADE[0][0], shade, 1)[..., None]
    return (rim(original, neighbour, even) * bar * (1 - opening[..., None]) + stone * opening[..., None]) * plate[..., None]


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--art", type=int, choices=sorted(NAMES), default=444)
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--pack", type=Path, default=PACK)
    args = parser.parse_args(argv)
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    if args.out.resolve().is_relative_to(args.pack.resolve()):
        print("icon_rim: the installed pack is only read; its frames change through tools/hd_pack/hd_pack.py", file=sys.stderr)
        return 2

    def read(path: Path) -> np.ndarray:
        return np.asarray(Image.open(path).convert("RGB")).astype(float)
    try:
        original = read(next(args.local_root.glob(f"census/frames/{args.art}-*/f0.png")))
        frame, neighbour = (read(args.pack / ICONS / f"{name}-f000.png") for name in (NAMES[args.art], "question_icon"))
    except (OSError, StopIteration) as failure:
        print(f"icon_rim: an input is missing: {failure}", file=sys.stderr)
        return 2
    if args.art != 444:       # the hint's frame has no rim of its own to take away
        frame = bare_stone(frame)
    args.out.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.rint(build(original, frame, neighbour, even=args.art != 444)).clip(0, 255).astype(np.uint8), "RGB").convert("RGBA").save(args.out)
    print(f"icon_rim: {args.out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
