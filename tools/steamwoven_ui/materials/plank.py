"""ARC-UI-5833: the one wooden plank of the original's windows, whole and in high resolution.

    python3 -B tools/steamwoven_ui/materials/plank.py bare --out PLANK.png [--local-root DIR]
    python3 -B tools/steamwoven_ui/materials/plank.py build --out PLANE.png [--local-root DIR]
    python3 -B tools/steamwoven_ui/materials/plank.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Everything is written only into an ignored `local/` folder.

The original paints one and the same plank (800 x 400 units) into the arts of its windows, each art with its own palette and its own objects on it. `bare` puts it together again:

- `CLEAR` names, per art, the rectangles where its wood is bare. The arts of the reading window are the measure of the tone; the others are brought to it (one gain and offset a channel, least
  noise first), then each place is the mean of the arts that agree on it. Every art has another palette, so the mean has the plank's own grain and no dither.
- A place that no art shows is taken from the plank's own repeat (`REPEATS`: 189 units down, and 404 units across for x 40 to 240 only: the plank is not a pure tile), the last ones from the
  wood beside them (the grain is level). These are the wood round the round view, and else what lies under the sheet, the book, the page or the map. Where the inventory family and the
  character sheet show such a place, it comes from their arts (`MEND`, ARC-UI-5847).
- The plank is without the shade that the upper strip casts on it in most arts (`TOP_SHADE`); a window that has it asks for it with `shaded`.

`build` makes the plane of 2880 x 1440 px (3.6 px a unit). Its fine detail comes from four pinned pictures made FROM `bare` (`DETAIL`): two runs of Real-ESRGAN (sharp edges of the figure) and two
Codex pictures (batches ARC-UI-5833-wood and -wood2: the splinters and pores finer than the original's pixel), half and half. Then the plane is corrected until, brought down to the original's
size, it is the original again (`fitted`): figure, both colours and the strength of the grain come from the original, only what is finer than its pixel is new. The correction is smoothed along the
grain, so no pixel step comes back.

Another window takes the plank with `load(local_root)`, `shaded` and the window's own shadows; where its art paints the plank in a paler palette, `art_tone` measures that and `in_tone` gives it. No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
import warnings
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402

K = 3.6                                          # master px per unit
UNITS = (800, 400)
ZONE = fb.ZONE
LUMA = np.array([0.299, 0.587, 0.114])
SHADED_ROWS = 19                                 # the rows of an art that hold the strip's shade are not used
MEASURE = 3                                      # the first arts of CLEAR (note, telegram, portrait) are the measure of the tone
AGREE = 14.0                                     # levels: an art farther than this from the median at a place is left out there
# art folder -> (window x of its left edge, rows above the window zone, the rectangles (x0, y0, x1, y1) of bare wood in window units)
CLEAR = {
    "489-NoteBackground": (132, 0, ((132, 0, 800, 20), (132, 0, 314, 400), (610, 0, 800, 400))),
    "491-TeleBackground": (132, 0, ((132, 0, 800, 18), (132, 0, 306, 400), (604, 0, 800, 400))),
    "829-Vorman": (132, 0, ((132, 0, 312, 400), (616, 0, 800, 400))),
    "764-TollosMap": (132, 0, ((132, 0, 270, 400), (662, 0, 800, 400))),
    "633-Stone_Plaque": (132, 0, ((132, 0, 208, 400), (774, 0, 800, 400))),
    "477-BookBackground": (132, 0, ((132, 0, 166, 400), (752, 0, 800, 400))),
    "264-LogBooks_Side": (0, 0, ((0, 8, 12, 130), (132, 8, 165, 130), (0, 130, 165, 400))),
    "494-WritenSideBar": (0, 0, ((0, 132, 132, 400),)),
    "365-Schematic_Base": (0, 0, ((0, 128, 24, 400), (168, 0, 194, 400), (744, 0, 800, 400))),
    "138-mapmain": (0, 0, ((0, 124, 146, 158), (660, 220, 800, 262))),
    "322-CharRace_Base": (0, 0, ((0, 0, 34, 400), (120, 0, 158, 400), (158, 350, 196, 400), (196, 366, 420, 400), (368, 0, 418, 400), (716, 0, 800, 400))),
    "556-OptionsMenuBack": (0, 41, ((0, 125, 30, 400), (0, 372, 800, 400), (232, 72, 256, 400), (482, 80, 526, 400), (752, 0, 800, 400), (256, 142, 800, 152), (256, 217, 800, 227),
                                    (256, 293, 800, 302), (256, 366, 800, 400), (640, 0, 800, 76), (190, 0, 345, 78), (0, 0, 70, 130))
                            + tuple((x0, y0, x1, y1) for x0, x1 in ((276, 466), (548, 738)) for y0, y1 in ((94, 127), (169, 201), (243, 277), (318, 352)))),
    "745-SaveLoadBackground": (0, 0, ((190, 10, 430, 24), (236, 10, 275, 140), (236, 260, 275, 400), (0, 360, 90, 400), (170, 360, 275, 400), (275, 372, 430, 400))),
    "798-MPOptionsBackground": (0, 70, ((326, 4, 430, 18), (326, 36, 432, 68), (326, 50, 560, 68), (326, 118, 560, 138), (326, 188, 560, 208), (326, 258, 560, 278), (326, 328, 560, 348),
                                        (20, 110, 300, 130))),
    "753-MPCharacterSelectionBackground": (0, 70, ((320, 0, 340, 205), (0, 92, 300, 118))),
    "766-PreGenCharacterBase": (0, 0, ((0, 20, 30, 400),)),
    "333-PortName_Base": (0, 0, ((0, 0, 34, 400), (120, 0, 130, 400), (135, 10, 486, 28), (140, 376, 486, 400), (512, 10, 565, 200))),
}
REPEATS = ((0, 404, 40, 240), (0, -404, 444, 644), (189, 0, 0, 800), (-189, 0, 0, 800))   # rows down, columns right to the same wood, and the columns where that holds
# ARC-UI-5847: the wood of x 314 to 500 lies under the sheets of the reading window, the logbook and the schematics, and the repeats left patch edges there. The inventory family and the
# character sheet show it, so it is taken from their arts: art folder -> (window x of its left edge, window y of its top edge, rectangles of bare wood in window units)
MEND = {
    "234-Loot": (0, 0, ((314, 21, 356, 132),)),
    "235-Barter": (0, 0, ((314, 21, 356, 122),)),
    "825-Barter_Follower": (0, 0, ((314, 21, 356, 122),)),
    "337-Barter_PD": (0, 157, ((314, 166, 356, 396),)),
    "349-Loot_PD": (0, 134, ((314, 134, 356, 396),)),
    "22-char_maint": (0, 0, ((391, 110, 398, 256), (402, 110, 408, 256), (402, 110, 500, 124), (402, 184, 500, 194), (391, 258, 500, 268), (491, 110, 500, 268), (356, 143, 391, 147),
                             (356, 184, 391, 187), (356, 223, 391, 228))),
}
MEND_SOFT = 3                                    # units inside a mended place over which it leads over to the wood beside it
BESIDE = (24, -24, 48, -48)                      # units along the grain
TOP_SHADE = ((0, 0.62), (13, 0.62), (14, 0.73), (15, 0.87), (16, 0.98), (17, 1.0))   # light left by row, units, under the upper strip (arts 260, 264, 477, 494, 817 over the plank)
# the four pictures made from the bare plank, below the local folder: name -> (file, sha256)
DETAIL = {
    "edges-photo": ("outbox/ARC-UI-5833-plank/realesrgan-x4plus.png", "64a109199cc28c4ff03a9e5a218e2377bd19ea5ca13a865d87af0ba830aee926"),
    "edges-line": ("outbox/ARC-UI-5833-plank/realesrgan-x4plus-anime.png", "2485424542a0653c71bb92f17864dfdc45d23b8f4aabfff9f1d2e080144e8f47"),
    "fibre-left": ("outbox/ARC-UI-5833-wood/wood-left.png", "61babe13eed846a656bfa4410a97278ea655dbe0d07b1b26c46794ba0b480d04"),
    "fibre-right": ("outbox/ARC-UI-5833-wood2/wood-right.png", "21f99e7b3de7b87e8289b248f8071c5085c40eab5591b2f6214d7c7944d3a148"),
}
FIBRE_CROP = (420, 95, 305)                      # units: a Codex picture's width, and its rows; the left one starts at x 0, the right one ends at 800
FIBRE_PERIOD = 680                               # px: the picture is laid again this much higher and lower, as the original's own figure repeats
FIBRE_FADE = 30                                  # px: its upper and lower edge fade over this
FIBRE_SHARE = 0.5
ROUNDS = 4                                       # corrections toward the original
SMOOTH = (1.25, 2.5)                             # px down and along the grain: the correction's softness

# the tone of another art (`art_tone`)
TONE_MATCH = 0.8                                 # correlation of the art with the plank over 9 units, from which its wood is bare there
TONE_EVEN = 0.12                                 # and its light lies this near the art's usual one, else a shadow is on it
TONE_PLACES = 2000                               # units
TONE_SOFT = 1.5                                  # units
TONE_RANGE = (30.0, 74.0)                        # the soft light the arts show; beyond it the shift stays level

class PlankError(fb.FamilyError):
    """An input that cannot be used."""


def resized(image: np.ndarray, size: tuple[int, int], how=Image.BICUBIC) -> np.ndarray:
    return np.dstack([np.asarray(Image.fromarray(image[..., c].astype(np.float32), "F").resize(size, how), float) for c in range(image.shape[2])])


def window_art(path: Path, x: int, cut: int, clear) -> np.ndarray:
    """The art on the window zone, NaN where its wood is not bare."""
    if not path.is_file():
        raise PlankError(f"{path} not found")
    art = np.asarray(Image.open(path).convert("RGB"), float)[cut:cut + UNITS[1]]
    if art.shape[0] != UNITS[1] or x + art.shape[1] > UNITS[0]:
        raise PlankError(f"{path}: {art.shape[1]} x {art.shape[0]} units do not fit the window at x {x}")
    out = np.full((UNITS[1], UNITS[0], 3), np.nan)
    for x0, y0, x1, y1 in clear:
        x1 = min(x1, x + art.shape[1])
        out[y0:y1, x0:x1] = art[y0:y1, x0 - x:x1 - x]
    return out


def to_tone(art: np.ndarray, reference: np.ndarray) -> np.ndarray:
    """The art with each channel at the reference's mean and spread, both measured where the two show the same place; as it is when they share too little."""
    both = ~np.isnan(art[..., 0]) & ~np.isnan(reference[..., 0])
    if both.sum() < 400:
        return art
    gain = np.clip(reference[both].std(0) / np.maximum(art[both].std(0), 1e-6), 0.7, 1.4)
    return (art - art[both].mean(0)) * gain + reference[both].mean(0)


def quiet(function, *arrays, **options):
    """The function without numpy's warnings about places that no art shows."""
    with warnings.catch_warnings():
        warnings.simplefilter("ignore", RuntimeWarning)
        return function(*arrays, **options)


def agreed(arts: np.ndarray) -> np.ndarray:
    """The mean of the arts that lie near the median at each place."""
    middle = quiet(np.nanmedian, arts, axis=0)
    near = quiet(np.abs, arts - middle).max(3) < AGREE
    mean = quiet(np.nanmean, np.where(near[..., None], arts, np.nan), axis=0)
    return np.where(np.isnan(mean), middle, mean)


def filled(wood: np.ndarray) -> np.ndarray:
    """The places no art shows, from the repeats, then from the wood beside them."""
    out = wood.copy()
    for _ in range(2):
        for down, right, first, last in REPEATS:
            moved = np.full_like(out, np.nan)
            rows, columns = UNITS[1] - abs(down), UNITS[0] - abs(right)
            moved[max(-down, 0):max(-down, 0) + rows, max(-right, 0):max(-right, 0) + columns] = out[max(down, 0):max(down, 0) + rows, max(right, 0):max(right, 0) + columns]
            moved[:, :first], moved[:, last:] = np.nan, np.nan
            out = np.where(np.isnan(out), moved, out)
    for step in BESIDE:
        out = np.where(np.isnan(out), np.roll(out, -step, 1), out)
    if np.isnan(out).any():
        raise PlankError(f"{int(np.isnan(out[..., 0]).sum())} units of the plank are seen in no art")
    return out


def mended(local_root: Path, wood: np.ndarray) -> np.ndarray:
    """The plank with the places of `MEND` from the arts that show them, each brought to the plank's tone, leading over to the wood beside them."""
    arts = []
    for name, (x, y, clear) in MEND.items():
        path = local_root / "census" / "frames" / name / "f0.png"
        if not path.is_file():
            raise PlankError(f"{path} not found")
        art = np.asarray(Image.open(path).convert("RGB"), float)
        out = np.full_like(wood, np.nan)
        for x0, y0, x1, y1 in clear:
            out[y0:y1, x0:x1] = art[y0 - y:y1 - y, x0 - x:x1 - x]
        arts.append(to_tone(out, wood))
    shown = agreed(np.stack(arts))
    seen = ~np.isnan(shown[..., 0])
    share = np.clip(ndi.distance_transform_edt(seen) / (MEND_SOFT + 1), 0, 1)[..., None]
    return wood * (1 - share) + np.where(seen[..., None], shown, 0) * share


def bare_plank(local_root: Path) -> np.ndarray:
    """The original's plank, 400 x 800 units, without objects, dither or the strip's shade."""
    arts = [window_art(local_root / "census" / "frames" / name / "f0.png", x, cut, clear) for name, (x, cut, clear) in CLEAR.items()]
    for art in arts[MEASURE:]:
        art[:SHADED_ROWS] = np.nan
    reference = quiet(np.nanmean, np.stack(arts[:MEASURE]), axis=0)
    for _ in range(3):                           # an art that shares no place with the measure is reached through the others
        arts[MEASURE:] = [to_tone(art, reference) for art in arts[MEASURE:]]
        reference = quiet(np.nanmedian, np.stack(arts), axis=0)
    return np.clip(mended(local_root, filled(agreed(np.stack(arts)))), 0, 255)


def detail_picture(local_root: Path, name: str) -> Image.Image:
    file, sha = DETAIL[name]
    path = local_root / file
    if not path.is_file():
        raise PlankError(f"{path} not found")
    if hashlib.sha256(path.read_bytes()).hexdigest() != sha:
        raise PlankError(f"{path} is not the picture this rule was measured on (sha256 {sha[:12]}...)")
    image = Image.open(path).convert("RGB")
    width, height = UNITS if name.startswith("edges") else (FIBRE_CROP[0], FIBRE_CROP[2] - FIBRE_CROP[1])
    if abs(image.width / image.height / (width / height) - 1) > 0.01:
        raise PlankError(f"{path}: {image.width} x {image.height} has not the shape of {width} x {height} units")
    return image


def fibre(left: np.ndarray, right: np.ndarray) -> np.ndarray:
    """The two Codex pictures (each at 3.6 px a unit) on the whole plane, joined where they overlap and laid again with the figure's own period."""
    height, width = left.shape[:2]
    first = ZONE[0] - width                      # the right picture's corner
    overlap = width - first
    share = ((np.arange(overlap) + 0.5) / overlap)[None, :, None]
    band = np.concatenate([left[:, :first], left[:, first:] * (1 - share) + right[:, :overlap] * share, right[:, overlap:]], 1)
    at = np.arange(height) + 0.5
    weight = np.clip(np.minimum(at, height - at) / FIBRE_FADE, 0, 1)[:, None, None]
    total, shares = np.zeros((ZONE[1], ZONE[0], 3)), np.zeros((ZONE[1], 1, 1))
    for turn in (-1, 0, 1):
        top = round(FIBRE_CROP[1] * K) + turn * FIBRE_PERIOD
        y0, y1 = max(top, 0), min(top + height, ZONE[1])
        total[y0:y1] += band[y0 - top:y1 - top] * weight[y0 - top:y1 - top]
        shares[y0:y1] += weight[y0 - top:y1 - top]
    return total / np.maximum(shares, 1e-6)


def at_original_size(plane: np.ndarray) -> np.ndarray:
    return resized(plane, UNITS, Image.BOX)


def fitted(plane: np.ndarray, bare: np.ndarray) -> np.ndarray:
    """The plane corrected until it is the original's plank at the original's size."""
    for _ in range(ROUNDS):
        miss = resized(bare - at_original_size(plane), ZONE)
        plane = plane + np.dstack([ndi.gaussian_filter(miss[..., c], SMOOTH) for c in range(3)])
    return np.clip(plane, 0, 255)


def load(local_root: Path, bare: np.ndarray | None = None) -> np.ndarray:
    """The plank at the master's size, 1440 x 2880 x 3, without any shade."""
    bare = bare_plank(local_root) if bare is None else bare
    crop = (round(FIBRE_CROP[0] * K), round((FIBRE_CROP[2] - FIBRE_CROP[1]) * K))
    edges = [resized(np.asarray(detail_picture(local_root, name), float), ZONE, Image.LANCZOS) for name in ("edges-photo", "edges-line")]
    fibres = [resized(np.asarray(detail_picture(local_root, name), float), crop, Image.LANCZOS) for name in ("fibre-left", "fibre-right")]
    return fitted(sum(edges) / 2 * (1 - FIBRE_SHARE) + fibre(*fibres) * FIBRE_SHARE, bare)


def art_tone(art: np.ndarray, bare: np.ndarray, x: int = 0, y: int = 0) -> np.ndarray:
    """What an art's palette adds to the plank, as (a, b) a channel: a + b * the plank's soft light. Measured where the art, its corner at unit x, y of the window, shows the plank bare: there its
    figure follows the plank's own (correlation over 9 units) and no shadow lies on it. So the dark figure and the light ground each get their own shift (ARC-UI-5847)."""
    seen = np.zeros(bare.shape[:2], bool)
    laid = np.zeros_like(bare)
    height, width = min(art.shape[0], UNITS[1] - y), min(art.shape[1], UNITS[0] - x)
    laid[y:y + height, x:x + width] = art[:height, :width]
    seen[max(y + 5, SHADED_ROWS + 1):min(y + height, UNITS[1] - 5), x:x + width] = True
    own, light = bare @ LUMA, laid @ LUMA
    mean, own_mean = ndi.uniform_filter(light, 9), ndi.uniform_filter(own, 9)
    spread = (ndi.uniform_filter(light * light, 9) - mean ** 2) * (ndi.uniform_filter(own * own, 9) - own_mean ** 2)
    seen &= (ndi.uniform_filter(light * own, 9) - mean * own_mean) / np.sqrt(np.maximum(spread, 1e-3)) > TONE_MATCH
    if seen.sum() < TONE_PLACES:
        raise PlankError(f"the art shows the plank bare at {int(seen.sum())} units, too few for its tone")
    level = ndi.gaussian_filter(light * seen, 4) / np.maximum(ndi.gaussian_filter(own * seen, 4), 1e-3)
    seen &= np.abs(level / np.median(level[seen]) - 1) < TONE_EVEN
    key = ndi.gaussian_filter(own, TONE_SOFT)[seen]
    return np.linalg.lstsq(np.stack([np.ones_like(key), key], 1), (laid - bare)[seen], rcond=None)[0]


def in_tone(plane: np.ndarray, tone: np.ndarray) -> np.ndarray:
    """The plane with a tone of `art_tone` (2 x 3, or a field of them, rows x columns x 2 x 3). The shift follows the soft light alone, so every fine detail keeps its full strength."""
    key = np.clip(ndi.gaussian_filter(plane @ LUMA, TONE_SOFT * K), *TONE_RANGE)[..., None]
    return np.clip(plane + tone[..., 0, :] + key * tone[..., 1, :], 0, 255)


def shaded(plane: np.ndarray, shade=TOP_SHADE) -> np.ndarray:
    """The plank under the upper strip's shade (light left by row, units)."""
    rows = (np.arange(plane.shape[0]) + 0.5) * UNITS[1] / plane.shape[0] - 0.5
    return plane * np.interp(rows, *zip(*shade))[:, None, None]


def likeness(image: np.ndarray, bare: np.ndarray, where: np.ndarray | None = None) -> dict:
    """How near a picture of the plank is to the original, at the original's size: the mean colour of the dark figure and of the light ground (told apart on the original), the strength of the
    fine grain, and how well the figure and the grain lie on the original's (correlation)."""
    small = image if image.shape[:2] == bare.shape[:2] else at_original_size(image)
    where = np.ones(bare.shape[:2], bool) if where is None else where
    key, light, own = ndi.gaussian_filter(bare @ LUMA, 1.5), small @ LUMA, bare @ LUMA
    low, high = np.percentile(key[where], (35, 65))
    grain, own_grain = light - ndi.gaussian_filter(light, 1.5), own - ndi.gaussian_filter(own, 1.5)
    return {"dark": [round(float(v), 1) for v in small[where & (key < low)].mean(0)], "light": [round(float(v), 1) for v in small[where & (key > high)].mean(0)],
            "grain": round(float(grain[where].std()), 2), "figure_match": round(float(np.corrcoef(light[where], own[where])[0, 1]), 3),
            "grain_match": round(float(np.corrcoef(grain[where], own_grain[where])[0, 1]), 3)}


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.materials import test_plank
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_plank))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("bare", "build"):
        command = sub.add_parser(name)
        command.add_argument("--out", type=Path, required=True)
        command.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    if root.resolve() not in args.out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    try:
        bare = bare_plank(root)
        image = bare if args.command == "bare" else load(root, bare)
    except (PlankError, fb.FamilyError) as error:
        print(f"plank: {error}", file=sys.stderr)
        return 2
    args.out.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.rint(image).astype(np.uint8)).save(args.out)
    print(json.dumps({"original": likeness(bare, bare), "result": likeness(image, bare)}, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
