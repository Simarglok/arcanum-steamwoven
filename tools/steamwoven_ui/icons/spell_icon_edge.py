"""ARC-UI-6416: the button edge of the 80 spell icons (32 x 32 units, raised and pressed) for the HD pack's frames.

    python3 -B tools/steamwoven_ui/icons/spell_icon_edge.py measure [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/icons/spell_icon_edge.py build --out DIR [--local-root DIR] [--pack DIR]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). The original's icon is a button with an edge one unit wide: raised, it is light at the left and the top and dark at the right and the bottom; pressed, it is dark on all four sides.
The pack's frames `character-sheet/spells/s_*-f00N.png` (128 x 128, 4 px a unit) have a worn plate with round chipped corners there instead, no light at the left, and on many icons a grey line at the right. The edge is drawn by rule: its place, tone and
corners from the original's own edge pixels, its fine surface from the kit's common wear. The strip between the edge and the clean stone, where the pack's chipped rim was, is stone again, its tone the original's, its grain the pack's.
Everything further in, the sign and the bars of the rank among it, stays the pack's pixel by pixel. Local art in, local art out; no picture is in git, and the installed pack is only read.
"""
from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import brass  # noqa: E402

UNITS, K = 32, 4                       # units of an icon's side, px a unit
SIDE = UNITS * K
EDGE = K                               # px: the edge is one unit wide
OLD_RIM, OLD_CORNER = 6.0, 10.0        # px: how far the pack's chipped rim reaches in on a side, and the radius of its round corners
ACROSS = (0.95, 1.05, 1.03, 0.94)      # the light of the edge from its outer px to its inner one: a flat bar with a soft shoulder
WEAR = 0.9                             # of the kit's common wear (brass.py) on the edge
ALONG = 1.5                            # units: how softly the original's tones run along the edge
GRAIN_FROM, GRAIN_MOST = 14, 0.22      # px: from this deep in the pack's stone gives its grain; share of the light: a stronger mark is a sign, a bar or a scratch and gives none
LUMA = np.array([0.299, 0.587, 0.114])
SIDES = ("left", "top", "right", "bottom")
NAME = re.compile(r"^\d+-(s_[a-z]+[1-5])$", re.IGNORECASE)
PACK = Path.home() / "Library/Application Support/Arcanum Steamwoven Game/hd-packs/interface-redraw-4x"
ICONS = "interface/character-sheet/spells"


def places(side: int = SIDE) -> tuple[np.ndarray, np.ndarray]:
    return np.mgrid[:side, :side] + 0.5


def sides_of(side: int = SIDE) -> np.ndarray:
    """0..1 a px for left, top, right, bottom: which side's edge a px belongs to, mitred at the corners."""
    y, x = places(side)
    depth = np.stack((x, y, side - x, side - y))
    rest = np.stack([np.delete(depth, n, 0).min(0) for n in range(4)])
    share = np.clip((rest - depth) + 0.5, 0, 1)
    return share / np.maximum(share.sum(0), 1e-9)


def along(line: np.ndarray, soft: float = ALONG) -> np.ndarray:
    """The original's colours along one side, corners left out (they belong to two sides), at the HD size."""
    inner = np.vstack([ndi.gaussian_filter1d(line[1:-1, c], soft, mode="nearest") for c in range(3)]).T
    at = (np.arange(SIDE) + 0.5) / K - 1.5
    return np.vstack([np.interp(at, np.arange(len(inner)), inner[:, c]) for c in range(3)]).T


def edge(original: np.ndarray, at: tuple[int, int] = (0, 0)) -> np.ndarray:
    """The four sides over the whole frame; only the outer EDGE px of it are used. `at`: the place on the common wear, so that no two icons beside each other have the same marks."""
    left, top, right, bottom = (along(line) for line in (original[:, 0], original[0], original[:, -1], original[-1]))
    share = sides_of()
    out = share[0][..., None] * left[:, None] + share[1][..., None] * top[None] + share[2][..., None] * right[:, None] + share[3][..., None] * bottom[None]
    y, x = places()
    depth = np.minimum.reduce((x, y, SIDE - x, SIDE - y))
    form = np.array(ACROSS)[np.clip(depth.astype(int), 0, EDGE - 1)]
    light = form * (1 + WEAR * (brass.field((SIDE, SIDE), at) - 1))
    for side in share * (depth < EDGE):                                # a side keeps the original's mean light, whatever marks fall on it
        light = light * (1 + side * (side.sum() / (light * side).sum() - 1))
    return out * light[..., None]


def stone(original: np.ndarray, frame: np.ndarray) -> np.ndarray:
    """The plate's stone for the place of the pack's old rim: the original's tone there, at the pack's own light, with the pack's grain."""
    bare = original.copy()
    bare[0], bare[-1] = bare[1], bare[-2]
    bare[:, 0], bare[:, -1] = bare[:, 1], bare[:, -2]
    at = (np.arange(SIDE) + 0.5) / K - 0.5
    rows, columns = np.meshgrid(at, at, indexing="ij")
    broad = np.dstack([ndi.map_coordinates(ndi.gaussian_filter(bare[..., c], 0.8, mode="nearest"), [rows, columns], order=1, mode="nearest") for c in range(3)])
    # The pack's light against the original's on the clean stone just inside.
    y, x = places()
    depth = np.minimum.reduce((x, y, SIDE - x, SIDE - y))
    ring = ((depth > OLD_RIM + 1) & (depth < OLD_RIM + 7)).astype(float)
    gain = np.dstack([(ndi.gaussian_filter(frame[..., c] * ring, 20) + 1e-3) / (ndi.gaussian_filter(broad[..., c] * ring, 20) + 1e-3) for c in range(3)])
    light = frame @ LUMA + 1
    grain = light / ndi.gaussian_filter(light, 2.5) - 1
    mark = ndi.binary_dilation(np.abs(grain) > GRAIN_MOST, iterations=3)
    grain = np.where(mark, 0, grain)
    inward = np.clip(np.arange(SIDE), GRAIN_FROM, SIDE - 1 - GRAIN_FROM)
    turn = np.where(np.arange(SIDE) < GRAIN_FROM, 2 * GRAIN_FROM - np.arange(SIDE), np.where(np.arange(SIDE) > SIDE - 1 - GRAIN_FROM, 2 * (SIDE - 1 - GRAIN_FROM) - np.arange(SIDE), inward))
    return np.clip(broad * np.clip(gain, 0.6, 1.6) * (1 + grain[np.ix_(turn, turn)])[..., None], 0, 255)


def build(original: np.ndarray, frame: np.ndarray, at: tuple[int, int] = (0, 0)) -> np.ndarray:
    """One frame with the original's edge (float RGB in, uint8 RGB out)."""
    if original.shape != (UNITS, UNITS, 3) or frame.shape != (SIDE, SIDE, 3):
        raise ValueError(f"an icon is {UNITS} units and {SIDE} px square, not {original.shape} and {frame.shape}")
    y, x = places()
    near_x, near_y = np.minimum(x, SIDE - x), np.minimum(y, SIDE - y)
    middle = OLD_RIM + OLD_CORNER
    inside = np.where((near_x < middle) & (near_y < middle), OLD_CORNER - np.hypot(middle - near_x, middle - near_y), np.minimum(near_x, near_y) - OLD_RIM)
    keep = np.clip(inside / 2, 0, 1)[..., None]                       # all of the pack's from 2 px inside the old rim on
    out = frame * keep + stone(original, frame) * (1 - keep)
    on = np.minimum(near_x, near_y) < EDGE
    out[on] = edge(original, at)[on]
    return np.rint(np.clip(out, 0, 255)).astype(np.uint8)


def four_sides(picture: np.ndarray) -> np.ndarray:
    """The mean light of the outer unit on the left, top, right and bottom, corners left out."""
    k = picture.shape[0] // UNITS
    light, mid = picture[..., :3].astype(float) @ LUMA, slice(3 * k, -3 * k)
    return np.array([light[mid, :k].mean(), light[:k, mid].mean(), light[mid, -k:].mean(), light[-k:, mid].mean()])


def icons(local_root: Path, pack: Path) -> list[tuple[str, int, Path, Path]]:
    found = []
    for folder in sorted((local_root / "census" / "frames").iterdir()):
        if match := NAME.match(folder.name):
            for n in (0, 1):
                found.append((match[1].lower(), n, folder / f"f{n}.png", pack / ICONS / f"{match[1].lower()}-f00{n}.png"))
    if len(found) != 160:
        raise ValueError(f"{len(found)} frames of spell icons in {local_root}, not 160")
    return found


def inside_a_pack(out: Path, packs: tuple[Path, ...]) -> bool:
    """Whether `out` lies in one of the packs, however its name is spelled (the Mac's disk does not tell letter cases apart)."""
    return any(pack.exists() and place.exists() and place.samefile(pack) for pack in packs for place in (out.resolve(), *out.resolve().parents))


def read(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGB")).astype(float)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("command", choices=("measure", "build"))
    parser.add_argument("--out", type=Path)
    parser.add_argument("--local-root", type=Path)
    parser.add_argument("--pack", type=Path, default=PACK)
    args = parser.parse_args(argv)
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    if args.command == "build":
        if args.out is None:
            parser.error("build needs --out")
        if inside_a_pack(args.out, (args.pack, PACK)):
            parser.error("the installed pack is only read; its frames change through tools/hd_pack/hd_pack.py")
        args.out.mkdir(parents=True, exist_ok=True)
    print("icon\tframe\t" + "\t".join(f"{side} original/HD" for side in SIDES) + "\tdiffers")
    differing = 0
    for number, (name, n, source, target) in enumerate(icons(args.local_root, args.pack)):
        picture = read(target)
        if args.command == "build":
            picture = build(read(source), picture, (number // 2 * 149, number // 2 * 83))
            Image.fromarray(picture, "RGB").convert(Image.open(target).mode).save(args.out / target.name)
        want, have = four_sides(read(source)), four_sides(picture)
        wrong = [side for side, a, b in zip(SIDES, want, have) if abs(a - b) > 12]
        differing += bool(wrong)
        print(f"{name}\t{n}\t" + "\t".join(f"{a:.0f}/{b:.0f}" for a, b in zip(want, have)) + "\t" + (",".join(wrong) or "-"))
    print(f"SPELL ICONS: {differing} of 160 frames differ from the original's edge by more than 12 levels on a side")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
