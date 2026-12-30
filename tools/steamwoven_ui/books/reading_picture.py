"""ARC-UI-5793 (batch BD-D, second slice): the pictures a script or a written item shows in the reading window, as sheets on the kit's one desk.

    python3 -B tools/steamwoven_ui/books/reading_picture.py check [--masters DIR] [--local-root DIR] [--only ART ...]
    python3 -B tools/steamwoven_ui/books/reading_picture.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). It reads the masters and writes nothing.

- One 2406 x 1440 px master a picture (the art's 668 x 400 units), clear round the object, so `backdrop.readingdesk` shows there. The owner accepted every sheet by eye; `PICTURES` pins the accepted file.
- The sheets were worked by hand-steered scripts from the original art, its Real-ESRGAN enlargement and the HD pack's frame, each with its own repairs. **No command makes them again**: a change to one is a
  new picture, looked at by the owner and pinned anew. The scripts are kept beside the pictures, in the ignored `local/steamwoven-ui/archive/ARC-UI-5793/scripts`. The paper of the maps is a rule: `rag_paper.py`.
- What a rule can say of a sheet is checked against the original art at the art's own size (`measured`): the object stands where the original's does, its colour and its drawing are the original's, and the shadow
  beside it is as deep. These are coarse measures of the whole picture: a hole, a place name or a small shift is not seen by them but judged by eye, and the pinned hash holds what was judged. The original paints these pictures over the very plank of `plank.py`, so the object is what is not that plank (`object_mask`) and the shadow is the art divided by the plank (`shade_field`).

No original or derived pixel is in git: this file holds the rule and the places.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402
from tools.steamwoven_ui.materials import plank as pk  # noqa: E402

UNITS = (668, 400)
SHEET_PX = (2406, 1440)
WINDOW_X = 132                                   # the picture's left edge in the window
LUMA = pk.LUMA
WOOD_NEAR = 13.0                                 # levels: how near a pixel must be to the shaded plank to be wood
ROUGH = 14.0                                     # levels: what differs from the plank under any one shade by more than this is an object, however dark it is
SHADE_LEAST = 0.035                              # a darkening below this is dither, not shadow
RIM = 3                                          # units: this near the outline neither the object nor the shadow is measured


@dataclass(frozen=True)
class Picture:
    art: int
    frame: str                                   # the census frame's folder
    sha256: str                                  # the master the owner accepted
    near: float = WOOD_NEAR
    rough: bool = True                           # look for dark parts too (`rough_mask`); not where the art's own wood is smeared beside the object
    strip_shade: bool = False                    # the art has the upper strip's shade painted into its wood, and the sheet carries it
    lower_wood: bool = False                     # below row 294 the art's wood is another stretch of the same plank (LOWER)
    black: float = 0.0                           # a piece of the object wider than a shadow's core and with less light than this is the object's own black side
    box: tuple[int, int, int, int] | None = None   # units: a straight-edged object, taken by its rectangle


LOWER = ((-188, 1), ((280, 0.0), (282, 0.07), (284, 0.16), (286, 0.34), (288, 0.65), (290, 0.81), (292, 0.9), (294, 1.0)))   # rows up and columns right to that stretch, and its share by row
PICTURES = {
    "sheet.tarantsewer": Picture(566, "566-TarantSewer", "038ee8af1c2a4878f7aa0248f148c4d7a3d8a9de5e9046b1ab653a5e64ce4c7f", lower_wood=True),
    "sheet.tarantmap": Picture(626, "626-TarantMap", "67925a0667e81b3812d9794920b17a2942b289c2f734f88a8b7a6101b807c6e7", lower_wood=True),
    "sheet.saltysmap": Picture(763, "763-SaltysMap", "9d9018355054e89534bcde5eee44e268d2acf72d9f143a3adcd3bcf02acf0a8a"),
    "sheet.tollosmap": Picture(764, "764-TollosMap", "488cc6fd2a8058f558c95398be9ebe9bc394b3ffc9d4fe5b50ebac1320dc2aee", near=15.0, rough=False),
    "sheet.tullamural": Picture(788, "788-TullaMural", "e50196093dda6d723188add7237d93fb7d9585d71e391668cfa7dc3341ec5a42", box=(13, 0, 668, 400)),
    "sheet.mazzerinsmystery": Picture(803, "803-MazzerinsMystery", "5cc3963cc2846383f0825b997df5e324d19e0a2b5af6cac0df6f8a73c8813bfd"),
    "sheet.musicboxmap": Picture(806, "806-MusicBoxMap", "0c36e95bf7f7ec95d3058beedf923284e7b6168caac4aaf02e383f9a8344c8c1"),
    "sheet.bloodstone": Picture(816, "816-BloodStone", "ca8c8c8b5b46bf7d44f698a9f8372b81a21a6808c44bc707b4aca64fcde6ddc7", strip_shade=True, lower_wood=True, black=0.3),
    "sheet.vorman": Picture(829, "829-Vorman", "f871c09252323ff6c39e310f038de5583474de32c347f4ce7b621fc94e739c6c", box=(186, 4, 473, 396)),
}


class PictureError(Exception):
    """An input or a sheet that does not fit."""


def resized(image: np.ndarray, size: tuple[int, int], how) -> np.ndarray:
    if image.ndim == 2:
        return np.asarray(Image.fromarray(image.astype(np.float32), "F").resize(size, how), float)
    return np.dstack([resized(image[..., c], size, how) for c in range(image.shape[2])])


def shade_rows(rows: int) -> np.ndarray:
    return np.interp(np.arange(rows), *zip(*pk.TOP_SHADE))


def wood_of(picture: Picture, bare: np.ndarray) -> np.ndarray:
    """The plank as this art shows it, 400 x 668 units, from the bare plank of the whole window zone."""
    wood = bare[:, WINDOW_X:WINDOW_X + UNITS[0]]
    if picture.lower_wood:
        (up, right), shares = LOWER
        share = np.interp(np.arange(UNITS[1]), *zip(*shares))[:, None, None]
        other = np.roll(bare, (-up, -right), (0, 1))[:, WINDOW_X:WINDOW_X + UNITS[0]]
        wood = wood * (1 - share) + other * share
    return wood * shade_rows(UNITS[1])[:, None, None] if picture.strip_shade else wood


def fitted_shade(original: np.ndarray, wood: np.ndarray, where: np.ndarray, reach: float) -> np.ndarray:
    """The light left on the plank at each place, from the wood pixels round it."""
    a = ndi.gaussian_filter((original * wood).sum(-1) * where, reach)
    b = ndi.gaussian_filter((wood * wood).sum(-1) * where, reach)
    return a / np.maximum(b, 1e-6)


def largest(mask: np.ndarray) -> np.ndarray:
    labels, count = ndi.label(mask)
    if not count:
        raise PictureError("no object found on the plank")
    return labels == 1 + int(np.argmax(np.bincount(labels.ravel())[1:]))


def rough_mask(original: np.ndarray, wood: np.ndarray) -> np.ndarray:
    """What no shade of the plank explains: it finds a dark object (the stone's black sides, a ship's hull) that is no lighter than the wood."""
    shade = fitted_shade(original, wood, np.ones(original.shape[:2]), 1.0)
    differs = np.sqrt(ndi.gaussian_filter(((original - shade[..., None] * wood) ** 2).sum(-1), 1.0)) > ROUGH
    return ndi.binary_erosion(ndi.binary_fill_holes(largest(ndi.binary_opening(ndi.binary_closing(np.pad(differs, 6, mode="edge"), iterations=3), iterations=2))), iterations=2, border_value=1)[6:-6, 6:-6]


def object_mask(original: np.ndarray, wood: np.ndarray, near: float = WOOD_NEAR, rough: bool = True) -> np.ndarray:
    """What is not the plank: the wood grows from the picture's rim over every pixel that is the plank under the shade of the wood beside it."""
    lo, lw = original @ LUMA, wood @ LUMA
    calm = ndi.gaussian_filter(np.abs(lo - lw), 1.5) < near * 0.6
    labels, count = ndi.label(calm)
    if not count:
        raise PictureError("no bare plank found in the picture")
    is_wood = labels == 1 + int(np.argmax(np.bincount(labels.ravel())[1:]))
    for label in range(1, count + 1):                                                         # every calm piece that touches the picture's rim is desk
        piece = labels == label
        if piece[0].any() or piece[-1].any() or piece[:, 0].any() or piece[:, -1].any():
            is_wood |= piece
    for _ in range(60):
        shade = np.minimum(fitted_shade(original, wood, is_wood, 1.0), 1.05)
        ring = ndi.binary_dilation(is_wood, np.ones((3, 3))) & ~is_wood
        grown = ring & (np.abs(lo - shade * lw) < near)
        if not grown.any():
            break
        is_wood |= grown
    body = ndi.binary_opening(~is_wood, iterations=1)
    return ndi.binary_fill_holes(largest(body | rough_mask(original, wood) if rough else body))


def shade_field(original: np.ndarray, wood: np.ndarray, mask: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    """How dark (0..1) the original's cast shadow makes the desk; under the object it goes on from the nearest wood."""
    free = ~ndi.binary_dilation(mask, iterations=1)
    shade = fitted_shade(original, wood, free, 0.9)
    rows, columns = ndi.distance_transform_edt(~free, return_distances=False, return_indices=True)
    dark = np.clip(1 - shade[rows, columns], 0, 0.97)
    dark = np.where(ndi.gaussian_filter(dark, 1.5) < SHADE_LEAST, 0, dark)
    labels, count = ndi.label(ndi.binary_dilation(dark > SHADE_LEAST) | mask)                  # only what touches the object is its shadow
    if count:
        dark = np.where(labels == np.bincount(labels[mask]).argmax(), dark, 0)
    return np.clip(ndi.gaussian_filter(resized(dark, size, Image.BICUBIC), 1.2), 0, 1)


def loaded(path: Path, size: tuple[int, int], digest: str | None = None, mode: str = "RGB") -> np.ndarray:
    if not path.is_file():
        raise PictureError(f"{path} not found")
    if digest is not None and hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise PictureError(f"{path} is not the pinned file")
    image = Image.open(path).convert(mode)
    if image.size != size:
        raise PictureError(f"{path}: {image.size}, not {size}")
    return np.asarray(image, float)


def place_of(picture: Picture, original: np.ndarray, wood: np.ndarray) -> np.ndarray:
    """The object in the original art, by its rectangle or by the plank round it."""
    if picture.box:
        mask = np.zeros(original.shape[:2], bool)
        mask[picture.box[1]:picture.box[3], picture.box[0]:picture.box[2]] = True
        return mask
    mask = object_mask(original, wood, picture.near, picture.rough)
    if picture.black:
        deep = fitted_shade(original, wood, np.ones(mask.shape), 1.0) < picture.black
        mask = ndi.binary_fill_holes(largest(mask | ndi.binary_opening(deep, iterations=6)))
    return mask


def measured(picture: Picture, sheet: np.ndarray, original: np.ndarray, bare: np.ndarray) -> dict[str, float]:
    """The sheet (RGBA) beside the original, at the art's size: cover, colour, drawing, shadow, clear."""
    wood = wood_of(picture, bare)
    mask = place_of(picture, original, wood)
    small = resized(sheet, UNITS, Image.BOX)
    inner = ndi.binary_erosion(mask, iterations=RIM, border_value=1)
    outer = ~ndi.binary_dilation(mask, iterations=RIM)
    a, b = original @ LUMA, small[..., :3] @ LUMA
    weight = ndi.gaussian_filter(inner.astype(float), 2.0) + 1e-6
    soft = [ndi.gaussian_filter(x * inner, 2.0) / weight for x in (a, b)]
    alpha = small[..., 3] / 255
    plain = wood_of(Picture(picture.art, picture.frame, "", lower_wood=picture.lower_wood), bare)
    dark = np.clip(1 - fitted_shade(original, plain, outer.astype(float), 2.0), 0, 1)
    cast = outer & (np.maximum(alpha, dark) > 0.1)                                              # where either has a shadow, so a missing one is not lost in the clear desk
    return {"cover": round(float((alpha[inner] > 0.98).mean()), 4),
            "colour": round(float(np.abs(original[inner].mean(0) - small[..., :3][inner].mean(0)).max()), 2),
            "drawing": round(float(np.corrcoef(soft[0][inner], soft[1][inner])[0, 1]), 4),
            "shadow": round(float(np.abs(alpha - dark)[cast].mean()), 4) if cast.any() else 0.0,
            "clear": round(float((alpha[outer & (dark < SHADE_LEAST)] < 0.1).mean()), 4) if (outer & (dark < SHADE_LEAST)).any() else 1.0}


LIMITS = {"cover": (0.99, None), "colour": (None, 8.0), "drawing": (0.93, None), "shadow": (None, 0.13), "clear": (0.99, None)}   # the worst of the nine sheets: 0.999, 5.6, 0.953, 0.124, 0.9997; without its shadow the nearest sheet gives 0.18


def faults(numbers: dict[str, float]) -> list[str]:
    return [f"{name} {value} is not within {LIMITS[name]}" for name, value in numbers.items()
            if not (LIMITS[name][0] is None or value >= LIMITS[name][0]) or not (LIMITS[name][1] is None or value <= LIMITS[name][1])]


def check(local_root: Path, masters: Path, only: set[int] | None = None) -> dict[str, dict]:
    """Every sheet's numbers and faults; a sheet that is missing, of another size or not the accepted file is a fault."""
    bare = pk.bare_plank(local_root)

    def one(item):
        ident, picture = item
        path = masters / f"{ident}.png"
        try:
            original = loaded(local_root / "census" / "frames" / picture.frame / "f0.png", UNITS)
            if not picture.sha256:
                raise PictureError("the owner has accepted no master yet")
            sheet = loaded(path, SHEET_PX, picture.sha256, "RGBA")
        except PictureError as error:
            return ident, {"faults": [str(error)]}
        numbers = measured(picture, sheet, original, bare)
        return ident, numbers | {"faults": faults(numbers)}

    with ThreadPoolExecutor(4) as pool:
        return dict(pool.map(one, [(i, p) for i, p in PICTURES.items() if only is None or p.art in only]))


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.books import test_reading_picture
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_reading_picture))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    c = sub.add_parser("check")
    for name in ("--masters", "--local-root"):
        c.add_argument(name, type=Path)
    c.add_argument("--only", type=int, nargs="+")
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    if args.only and (unknown := set(args.only) - {p.art for p in PICTURES.values()}):
        print(f"reading_picture: no such picture: {sorted(unknown)}", file=sys.stderr)
        return 2
    root = args.local_root or fb.default_local_root()
    try:
        result = check(root, args.masters or root / "masters", set(args.only) if args.only else None)
    except (PictureError, pk.PlankError, fb.FamilyError) as error:
        print(f"reading_picture: {error}", file=sys.stderr)
        return 2
    print(json.dumps(result, indent=1))
    bad = [ident for ident, row in result.items() if row["faults"]]
    print(f"READING PICTURES {'FAIL: ' + ', '.join(bad) if bad else 'PASS'} ({len(result)} sheets)")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
