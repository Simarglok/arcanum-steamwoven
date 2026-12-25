#!/usr/bin/env python3
"""ARC-UI-5677: the iron frame of a follower's portrait (art 503, 40 x 49) rebuilt from the original's own picture, by rule, nothing generated.

    python3 -B tools/steamwoven_ui/follower_frame.py --out DIR [--local-root DIR] [--size W H]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). Writes `hardware.followerframe`. The original is the measure of form, place, light and
colour (TRD SWI-KIT-8, look rules L1 to L6): a flat iron plate with a light bevel on its left and top edge and a dark one on the right and bottom edge,
a thin black line round the open portrait window (it runs on a little under the portrait, so no ground shows between them), and TWO recessed bar slots (health and poisoned health, arts 505 and 616, share the first one; fatigue,
art 504, has the second), each with a dark upper edge and a light lower and right one. The old HD pack's frame was tried first (rule P): its opening is
right, but its black recess ends almost one unit too far to the right (37.8 against 37), so the bars do not fill it; the light lower lips are thin brown lines
about twice as light as the original's; the dark right and bottom bevel is lighter and browner (39 32 30 against 21 19 21).

How: every band of the plate (BANDS, in original units) is read by itself, so no colour runs over an edge; along the band the original's figure goes on
with a clear edge to each speck; the bands meet at crisp, slightly worn edges and in mitred corners; over it lies the grain of the kit's accepted iron (the
kept plate of ARC-UI-3189, pinned by hash). `--size` renders the same rule at another size (for a capture through a copy of the HD pack).
Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import top_strip_build as strip  # noqa: E402

PART = "hardware.followerframe"
UNITS = (40, 49)
SIZE = (144, 174)
WINDOW = (4, 4, 36, 36)                         # the opening: the portrait's 32 x 32 (x0, y0, x1, y1, units)
UNDER = 0.4                                     # units the black line runs on under the portrait, which covers it: with a soft edge at 4.0 the ground shone through beside the portrait
SLOTS = ((3, 38, 37, 41), (3, 43, 37, 46))      # the two black bar slots
BLACK_LINE = (3, 3, 37, 37)                     # the black line round the opening, one unit wide
RIDGES = {"over": (3, 37, 37, 38), "between_light": (3, 41, 37, 42), "between_dark": (3, 42, 37, 43), "under": (3, 46, 37, 47)}
SIDE = (37, 38, 38, 47)                         # the light right edge of the recess
FINE = 4                                        # samples a master pixel, each way
FIGURE_SOFT = 0.50                              # units: how far one original pixel's colour reaches inside its band
TINT_SOFT = 3.5                                 # how many times wider the tint is read than the light
WEAR = 0.07                                     # units: how far a worn edge strays
GRAIN = 5.0                                     # luma levels (sd) of the fine grain at luma 45
EDGE_LIMIT = 0.05                               # units: how far an edge may lie from its place
DIFFERENCE_LIMIT = 6.0                          # luma levels, mean, at the original's size
LUMA = strip.LUMA


class FrameError(ValueError):
    pass


def bands(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The band number of every point (units): 0 face, 1 light bevel, 2 dark bevel, 3 black line, 4 slot, 5.. the ridges, 9 the recess's light right edge, 10 opening."""
    w, h = UNITS
    out = np.zeros(np.broadcast(x, y).shape, int)
    near, far = np.minimum(x, y), np.minimum(w - x, h - y)
    out[(near < 1) & (near <= far)] = 1
    out[(far < 1) & (far < near)] = 2

    def put(box: tuple, number: int) -> None:
        out[(x >= box[0]) & (x < box[2]) & (y >= box[1]) & (y < box[3])] = number

    put(BLACK_LINE, 3)
    x0, y0, x1, y1 = WINDOW
    put((x0 + UNDER, y0 + UNDER, x1 - UNDER, y1 - UNDER), 10)
    for number, box in enumerate(RIDGES.values(), 5):
        put(box, number)
    put(SIDE, 9)
    for box in SLOTS:
        put(box, 4)
    return out


def noise(shape: tuple[int, int], soft: float, seed: int) -> np.ndarray:
    plane = ndi.gaussian_filter(np.random.default_rng(seed).normal(0, 1, shape), soft)
    return plane / plane.std()


def band_colour(art: np.ndarray, mask: np.ndarray, size: tuple[int, int], rough: np.ndarray) -> np.ndarray:
    """One band's own colours at the master's size: the pixels of the original inside the band only, each speck with a clear uneven edge."""
    kx, ky = size[0] / UNITS[0], size[1] / UNITS[1]
    index = np.ix_(((np.arange(size[1]) + 0.5) / ky).astype(int), ((np.arange(size[0]) + 0.5) / kx).astype(int))
    weight = mask[index].astype(float)
    soft = (FIGURE_SOFT * ky, FIGURE_SOFT * kx)
    cover = ndi.gaussian_filter(weight, soft)
    out = np.stack([ndi.gaussian_filter(art[..., c][index] * weight, soft) for c in range(3)], -1) / np.maximum(cover, 1e-12)[..., None]
    far = cover < 1e-6
    if far.any():                                # away from the band: the nearest colour of it (only the worn edge ever reads one)
        at = ndi.distance_transform_edt(far, return_distances=False, return_indices=True)
        out = np.where(far[..., None], out[tuple(at)], out)
    light = out @ LUMA
    # The original's single lilac, blue and red pixels are its palette's noise: the tint is taken broadly, the light of each speck locally.
    broad = [TINT_SOFT * v for v in soft]
    tint = np.stack([ndi.gaussian_filter(art[..., c][index] * weight, broad) for c in range(3)], -1) / np.maximum(ndi.gaussian_filter(weight, broad), 1e-12)[..., None]
    tint = np.where((ndi.gaussian_filter(weight, broad) < 1e-6)[..., None], out, tint)
    out = tint * (light / np.maximum(tint @ LUMA, 1e-6))[..., None]
    reach = (round(3 * ky) | 1, round(3 * kx) | 1)
    low = ndi.gaussian_filter(ndi.minimum_filter(light, reach), 2)
    span = np.maximum(ndi.gaussian_filter(ndi.maximum_filter(light, reach), 2) - low, 1e-6)
    steep = np.clip(((light - low) / span + 0.16 * rough - 0.5) * 2.6 + 0.5, 0, 1)
    share = np.clip((span - 5) / 12, 0, 1)
    new = light + (low + steep * span - light) * share
    return out * (np.maximum(new, 0) / np.maximum(light, 2))[..., None]


def crown(x: np.ndarray, y: np.ndarray, band: np.ndarray) -> np.ndarray:
    """The roundness of a narrow band across its one unit, light from the upper left: mean 1, so the original's tone stays."""
    out = np.ones(band.shape)
    near = np.minimum(x, y)
    far = np.minimum(UNITS[0] - x, UNITS[1] - y)
    out = np.where(band == 1, 1 + 0.06 * np.cos(np.pi * np.clip((near - 0.05) / 0.95, 0, 1)), out)
    out = np.where(band == 2, 1 + 0.08 * np.cos(np.pi * np.clip(1 - far, 0, 1)), out)
    for number, box in enumerate(RIDGES.values(), 5):
        across = np.clip(y - box[1], 0, 1)
        out = np.where(band == number, 1 + 0.08 * np.cos(np.pi * across), out)
    return np.where(band == 9, 1 + 0.08 * np.cos(np.pi * np.clip(x - SIDE[0], 0, 1)), out)


def render(art: np.ndarray, grain: np.ndarray, size: tuple[int, int] = SIZE) -> np.ndarray:
    """The part as RGBA (float) at `size` from the original's 40 x 49 RGBA and a grain plane (mean 0) of that size."""
    if art.shape != (UNITS[1], UNITS[0], 4) or grain.shape != size[::-1]:
        raise FrameError(f"the art must be {UNITS} RGBA and the grain {size}")
    x0, y0, x1, y1 = WINDOW
    hole = np.zeros(art.shape[:2], bool)
    hole[y0:y1, x0:x1] = True
    if ((art[..., 3] == 0) != hole).any():
        raise FrameError("the original's opening is not the 32 x 32 window at 4, 4")
    w, h = size
    kx, ky = w / UNITS[0], h / UNITS[1]
    ys, xs = np.mgrid[0:h * FINE, 0:w * FINE]
    x, y = (xs + 0.5) / (kx * FINE), (ys + 0.5) / (ky * FINE)
    plain = bands(x, y)
    # A worn edge strays a little; the opening, the slots and the outer edge do not: the portrait and the bars lie in them.
    stray = [np.clip(noise(plain.shape, 1.1 * kx * FINE / 2, seed), -2, 2) * WEAR for seed in (5677, 5678)]
    worn = bands(np.clip(x + stray[0], 0.001, UNITS[0] - 0.001), np.clip(y + stray[1], 0.001, UNITS[1] - 0.001))
    fixed = np.isin(plain, (3, 4, 10)) | np.isin(worn, (3, 4, 10))
    band = np.where(fixed, plain, worn)
    small = bands(*np.meshgrid(np.arange(UNITS[0]) + 0.5, np.arange(UNITS[1]) + 0.5))
    rough = np.clip(noise((h, w), 0.9, 5679), -2, 2)
    colour = np.zeros((h, w, 3))
    shape = crown(x, y, band)

    def shrink(plane: np.ndarray) -> np.ndarray:
        return plane.reshape(h, FINE, w, FINE).mean((1, 3))

    solid = shrink((band != 10).astype(float))
    for number in range(10):
        colour += band_colour(art[..., :3], small == number, size, rough) * shrink((band == number) * shape)[..., None]
    colour /= np.maximum(solid, 1e-6)[..., None]
    light = colour @ LUMA
    base = np.maximum(ndi.gaussian_filter(light, 1.5), 6)
    fine = np.clip(grain / max(float(grain.std()), 1e-6), -2.5, 2.5)
    metal = 1 - shrink(np.isin(band, (3, 4, 10)).astype(float))
    colour *= (1 + metal * fine * GRAIN * np.sqrt(base / 45) / base)[..., None]
    colour[solid <= 0] = 0
    return np.dstack((np.clip(colour, 0, 255), 255 * solid))


def grain_plane(plate: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    whole = strip.fine_iron(plate)
    return np.vstack((whole, whole[::-1]))[:size[1], 300:300 + size[0]]


def build(local_root: Path, out: Path, size: tuple[int, int] = SIZE) -> dict:
    iron = local_root / strip.IRON
    if not iron.is_file() or strip.sha256(iron) != strip.IRON_SHA:
        raise FrameError(f"{iron} is not the iron this rule was measured on")
    art = strip.rgba(original(local_root), UNITS)
    picture = np.rint(render(art, grain_plane(strip.rgba(iron, (strip.PLATE_W, strip.SIZE[1])), size), size)).astype(np.uint8)
    picture[picture[..., 3] == 0] = 0
    report = likeness(picture, art)
    failures = gates(report)
    if failures:
        raise FrameError("nothing is written: " + "; ".join(failures))
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(picture, "RGBA").save(path)
    return {"file": path, "sha256": hashlib.sha256(path.read_bytes()).hexdigest(), **report}


def original(local_root: Path) -> Path:
    found = sorted((local_root / "census" / "frames" / "503-FollowerFrame").glob("*.png"))
    if len(found) != 1:
        raise FrameError("one frame of art 503 is needed in census/frames/503-FollowerFrame")
    return found[0]


def shrunk(picture: np.ndarray) -> np.ndarray:
    """The part at the original's size: each original pixel the mean of what lies on it."""
    return np.asarray([np.asarray(Image.fromarray(picture[..., c].astype(np.float32)).resize(UNITS, Image.BOX)) for c in range(4)]).transpose(1, 2, 0)


def openings(size: tuple[int, int] = SIZE) -> dict:
    """Where the opening and the two slots end (x0, y0, x1, y1) in units: read from the rule's own render of an even plate, so that no speck or grain blurs the reading."""
    flat = np.zeros((UNITS[1], UNITS[0], 4))
    flat[...] = (100, 100, 100, 255)
    flat[WINDOW[1]:WINDOW[3], WINDOW[0]:WINDOW[2]] = 0
    for x0, y0, x1, y1 in SLOTS:
        flat[y0:y1, x0:x1, :3] = 0
    picture = render(flat, np.zeros(size[::-1]), size)
    kx, ky = size[0] / UNITS[0], size[1] / UNITS[1]

    def reach(line: np.ndarray, middle: int, step: int) -> float:
        """Pixels from the middle's near side to the edge: the empty ones and the share of the one the edge crosses."""
        at = middle
        while line[at] < 1:
            at += step
        whole = float(line[at + step])
        return abs(at - middle) + 1 - min(float(line[at]) / whole, 1) if whole else abs(at - middle)

    def ends(plane: np.ndarray, box: tuple) -> tuple[float, ...]:
        mx, my = int((box[0] + box[2]) / 2 * kx), int((box[1] + box[3]) / 2 * ky)
        row, column = plane[my], plane[:, mx]
        return tuple(round(v, 3) for v in ((mx + 1 - reach(row, mx, -1)) / kx, (my + 1 - reach(column, my, -1)) / ky,
                                           (mx + reach(row, mx, 1)) / kx, (my + reach(column, my, 1)) / ky))

    light = picture[..., :3] @ LUMA
    return {"window": ends(picture[..., 3], WINDOW), **{f"slot {i}": ends(light, box) for i, box in enumerate(SLOTS, 1)}}


def likeness(picture: np.ndarray, art: np.ndarray) -> dict:
    """How the part, brought down to the original's size, differs from it: luma mean, light tenth and dark tenth of the metal, mean difference and correlation."""
    small = shrunk(picture.astype(float))
    metal = (art[..., 3] > 0) & ((art[..., :3] @ LUMA) > 8)
    a, b = art[..., :3][metal] @ LUMA, small[..., :3][metal] @ LUMA
    cut = lambda v: tuple(round(float(np.percentile(v, q)), 1) for q in (10, 50, 90))  # noqa: E731
    return {"original": cut(a), "part": cut(b), "difference": round(float(np.abs(a - b).mean()), 2), "correlation": round(float(np.corrcoef(a, b)[0, 1]), 3),
            "colour": tuple(np.round(small[..., :3][metal].mean(0) - art[..., :3][metal].mean(0), 1).tolist()), "edges": openings((picture.shape[1], picture.shape[0]))}


def gates(report: dict) -> list[str]:
    """What keeps the part from being written: an edge off its place, or a picture that is not the original's when brought down to its size."""
    x0, y0, x1, y1 = WINDOW
    wanted = {"window": (x0 + UNDER, y0 + UNDER, x1 - UNDER, y1 - UNDER), "slot 1": SLOTS[0], "slot 2": SLOTS[1]}
    failures = [f"{name} ends at {report['edges'][name]}, {place} is wanted within {EDGE_LIMIT}" for name, place in wanted.items()
                if max(abs(a - b) for a, b in zip(report["edges"][name], place)) > EDGE_LIMIT]
    if report["difference"] > DIFFERENCE_LIMIT:
        failures.append(f"mean difference from the original {report['difference']}, limit {DIFFERENCE_LIMIT}")
    return failures


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--size", type=int, nargs=2, default=SIZE, metavar=("W", "H"))
    args = parser.parse_args(argv)
    if args.local_root is None:
        import fit
        args.local_root = fit.default_local_root()
    for key, value in build(args.local_root, args.out, tuple(args.size)).items():
        print(f"{key}: {value}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
