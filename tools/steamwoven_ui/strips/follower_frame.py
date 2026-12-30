#!/usr/bin/env python3
"""ARC-UI-5677: the iron frame of a follower's portrait (art 503, 40 x 49) rebuilt from the original's own picture, by rule, nothing generated.

    python3 -B tools/steamwoven_ui/strips/follower_frame.py --out DIR [--local-root DIR] [--size W H]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). Writes `hardware.followerframe`. The original is the measure of form, place, light and
colour (TRD SWI-KIT-8, look rules L1 to L6): a flat iron plate with a light bevel on its left and top edge and a dark one on the right and bottom edge,
a thin black line round the open portrait window (it runs on a little under the portrait, so no ground shows between them), and TWO recessed bar slots (health and poisoned health, arts 505 and 616, share the first one; fatigue,
art 504, has the second), each with a dark upper edge and a light lower and right one. The old HD pack's frame was tried first (rule P): its opening is
right, but its black recess ends almost one unit too far to the right (37.8 against 37), so the bars do not fill it; the light lower lips are thin brown lines
about twice as light as the original's; the dark right and bottom bevel is lighter and browner (39 32 30 against 21 19 21).

How: every band of the plate (BANDS, in original units) is read by itself, so no colour runs over an edge. The original gives each band's light, taken broadly
along it, and one cool tint for all the metal: its single light and coloured pixels are palette noise and are not enlarged. The bands meet at straight crisp
edges and in mitred corners. Over the quiet iron lie, placed by a fixed seed in units (so every size shows the same marks): fine engraved scratches lit from
the upper left, a few nicks in the light bevel and a thin broken glint on the lit edges; and, pixel for pixel, the weak grain of the kit's accepted iron (the
kept plate of ARC-UI-3189, pinned by hash). `--size` renders the same rule at another size (for a capture through a copy of the HD pack).
Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.strips import top_strip_build as strip  # noqa: E402

PART = "hardware.followerframe"
UNITS = (40, 49)
SIZE = (144, 174)
WINDOW = (4, 4, 36, 36)                         # the opening: the portrait's 32 x 32 (x0, y0, x1, y1, units)
UNDER = 0.8                                     # units the black line runs on under the portrait, which covers it: with a soft edge at 4.0 the ground shone through beside the portrait
SLOTS = ((3, 38, 37, 41), (3, 43, 37, 46))      # the two black bar slots
BLACK_LINE = (3, 3, 37, 37)                     # the black line round the opening, one unit wide
RIDGES = {"over": (3, 37, 37, 38), "between_light": (3, 41, 37, 42), "between_dark": (3, 42, 37, 43), "under": (3, 46, 37, 47)}
SIDE = (37, 38, 38, 47)                         # the light right edge of the recess
FINE = 4                                        # samples a master pixel, each way
TONE_SOFT = 4.0                                 # units: how broadly a band's light is read along it
TINT = 0.6                                      # share of the metal's own mean tint; the rest is a plain cool grey
SCRATCHES, DEEP, NICKS = 170, 60, 16           # fine scratches, wider ones that still show at the game's size, nicks
LIP_WEAR = 0.45                                 # the slots' thin light lips are worn less than the face
GLINT = 0.32                                    # share of light the glint adds on the inner edge of a lit band
GRAIN = 3.0                                     # luma levels (sd) of the fine grain at luma 45
EDGE_LIMIT = 0.05                               # units: how far an edge may lie from its place
DIFFERENCE_LIMIT = 8.0                          # luma levels, mean, at the original's size: its single specks (about 6 levels) are left out on purpose
LUMA = strip.LUMA


class FrameError(ValueError):
    pass


def bands(x: np.ndarray, y: np.ndarray, under: float = UNDER) -> np.ndarray:
    """The band number of every point (units): 0 face, 1 light bevel, 2 dark bevel, 3 black line, 4 slot, 5.. the ridges, 9 the recess's light right edge, 10 opening. `under` 0: the original's own opening."""
    w, h = UNITS
    out = np.zeros(np.broadcast(x, y).shape, int)
    near, far = np.minimum(x, y), np.minimum(w - x, h - y)
    out[(near < 1) & (near <= far)] = 1
    out[(far < 1) & (far < near)] = 2

    def put(box: tuple, number: int) -> None:
        out[(x >= box[0]) & (x < box[2]) & (y >= box[1]) & (y < box[3])] = number

    put(BLACK_LINE, 3)
    x0, y0, x1, y1 = WINDOW
    put((x0 + under, y0 + under, x1 - under, y1 - under), 10)
    for number, box in enumerate(RIDGES.values(), 5):
        put(box, number)
    put(SIDE, 9)
    for box in SLOTS:
        put(box, 4)
    return out


def band_light(light: np.ndarray, mask: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    """One band's own light at the master's size, broad along the band: only the original's pixels inside it are read."""
    weight = mask.astype(float)
    cover = ndi.gaussian_filter(weight, TONE_SOFT, mode="constant")
    broad = ndi.gaussian_filter(light * weight, TONE_SOFT, mode="constant") / np.maximum(cover, 1e-12)
    kx, ky = size[0] / UNITS[0], size[1] / UNITS[1]
    at = np.meshgrid((np.arange(size[1]) + 0.5) / ky - 0.5, (np.arange(size[0]) + 0.5) / kx - 0.5, indexing="ij")
    nearest = ndi.distance_transform_edt(~mask, return_distances=False, return_indices=True)     # beside the band: its nearest pixel's light
    return ndi.map_coordinates(broad[tuple(nearest)], at, order=1, mode="nearest")


def metal_tint(art: np.ndarray, metal: np.ndarray) -> np.ndarray:
    """The one tint of all the metal, of luma 1."""
    mean = art[..., :3][metal].mean(0)
    cool = np.array([1.0, 1.0, 1.05])
    tint = TINT * mean / (mean @ LUMA) + (1 - TINT) * cool / (cool @ LUMA)
    return tint / (tint @ LUMA)


def wear(size: tuple[int, int]) -> np.ndarray:
    """The marks on the metal as a share of light, at FINE samples a pixel: scratches cut into the iron and nicks in the light bevel. Placed in units by a fixed seed."""
    dice = np.random.default_rng(5677)
    kx, ky = size[0] / UNITS[0] * FINE, size[1] / UNITS[1] * FINE
    shape = (size[1] * FINE, size[0] * FINE)

    def layer(marks: list, wide: float) -> np.ndarray:
        image = Image.new("F", shape[::-1], 0.0)
        pen = ImageDraw.Draw(image)
        for x, y, dx, dy, strength in marks:
            pen.line(((x * kx, y * ky), ((x + dx) * kx, (y + dy) * ky)), fill=strength, width=max(round(wide * kx), 1))
        return np.asarray(image, float)

    cuts = []
    for _ in range(SCRATCHES):
        angle = dice.normal(-0.75, 0.30) if dice.random() < 0.8 else dice.uniform(0, np.pi)
        length = dice.uniform(0.7, 3.4)
        cuts.append((dice.uniform(0, UNITS[0]), dice.uniform(0, UNITS[1]), length * np.cos(angle), length * np.sin(angle), dice.uniform(0.15, 0.95)))
    # A cut lit from the upper left: its far (lower right) lip shines, its near side is dark.
    out = layer(cuts, 0.20) - 0.55 * np.roll(layer(cuts, 0.20), (-round(0.20 * ky), -round(0.20 * kx)), (0, 1))
    deep = []
    for _ in range(DEEP):
        angle, length = dice.normal(-0.65, 0.35), dice.uniform(1.0, 3.6)
        deep.append((dice.uniform(0, UNITS[0]), dice.uniform(0, UNITS[1]), length * np.cos(angle), length * np.sin(angle), dice.uniform(0.25, 0.75)))
    out = out + layer(deep, 0.42) - 0.55 * np.roll(layer(deep, 0.42), (-round(0.42 * ky), -round(0.42 * kx)), (0, 1))
    nicks = []
    for i in range(NICKS):
        along, deep = dice.uniform(2, 38 if i % 2 else 47), dice.uniform(0.3, 0.6)
        place = (along, 0.7 + dice.uniform(0, 0.3)) if i % 2 else (0.7 + dice.uniform(0, 0.3), along)
        nicks.append((*place, deep * 0.5, -deep * 0.6, -dice.uniform(0.25, 0.45)))
    return out + layer(nicks, 0.26)


def glint(x: np.ndarray, y: np.ndarray, band: np.ndarray) -> np.ndarray:
    """The thin light on the lit edges: where the light bevel meets the face, and on the slots' light lips. Broken along its length; the band's mean light stays."""
    dice = np.random.default_rng(5678)
    along = np.interp(np.arange(0, 60, 0.05), np.arange(0, 60, 0.9), dice.uniform(0.35, 1.0, 67))

    def line(across: np.ndarray, run: np.ndarray, start: float) -> np.ndarray:
        on = (across > start) & (across < start + 0.34)
        return GLINT * (on * along[np.clip(run / 0.05, 0, len(along) - 1).astype(int)] - 0.34 * 0.675)

    out = np.ones(band.shape)
    left = x < y
    out = np.where(band == 1, 1 + line(np.where(left, x, y), np.where(left, y, x), 0.62), out)
    for number in (6, 8):
        out = np.where(band == number, 1 + line(y - list(RIDGES.values())[number - 5][1], x + 7 * number % 13, 0.0), out)
    return np.where(band == 9, 1 + line(x - SIDE[0], y, 0.0), out)


def render(art: np.ndarray, grain: np.ndarray, size: tuple[int, int] = SIZE, marks: bool = True) -> np.ndarray:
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
    band = bands(x, y)
    small = bands(*np.meshgrid(np.arange(UNITS[0]) + 0.5, np.arange(UNITS[1]) + 0.5), under=0)
    metal = ~np.isin(small, (3, 4, 10))
    tint = metal_tint(art, metal)
    light = np.zeros((h, w))
    shape = np.maximum(glint(x, y, band) + wear(size) * np.where(np.isin(band, (6, 8, 9)), LIP_WEAR, 1), 0.3) if marks else np.ones(band.shape)
    for number in np.unique(band):               # the marks change a band's drawing, not its mean light
        shape[band == number] /= shape[band == number].mean()

    def shrink(plane: np.ndarray) -> np.ndarray:
        return plane.reshape(h, FINE, w, FINE).mean((1, 3))

    solid = shrink((band != 10).astype(float))
    for number in range(10):
        inside = band == number
        shaped = inside * shape if number not in (3, 4) else inside.astype(float)
        light += band_light(art[..., :3] @ LUMA, small == number, size) * shrink(shaped)
    light /= np.maximum(solid, 1e-6)
    base = np.maximum(ndi.gaussian_filter(light, 1.5), 6)
    fine = np.clip(grain / max(float(grain.std()), 1e-6), -2.5, 2.5)
    iron = 1 - shrink(np.isin(band, (3, 4, 10)).astype(float))
    light *= 1 + iron * fine * GRAIN * np.sqrt(base / 45) / base
    colour = light[..., None] * tint
    colour[solid <= 0] = 0
    return np.dstack((np.clip(colour, 0, 255), 255 * solid))


def grain_plane(plate: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    whole = strip.even_grain(strip.fine_iron(plate), (max(size[1], strip.SIZE[1]), strip.SIZE[0]))
    return whole[:size[1], 300:300 + size[0]]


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
    """Where the opening and the two slots end (x0, y0, x1, y1) in units: read from the rule's own render of an even plate, without marks, so that no scratch or grain blurs the reading."""
    flat = np.zeros((UNITS[1], UNITS[0], 4))
    flat[...] = (100, 100, 100, 255)
    flat[WINDOW[1]:WINDOW[3], WINDOW[0]:WINDOW[2]] = 0
    for x0, y0, x1, y1 in SLOTS:
        flat[y0:y1, x0:x1, :3] = 0
    picture = render(flat, np.zeros(size[::-1]), size, marks=False)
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


def whole(value: float) -> int:
    """Rounded half up, as the viewer's `AreaThinBarCode.SnapSpan` rounds."""
    return int(np.floor(value + 0.5))


def screen_layout(scale: float) -> dict:
    """The rule the game must lay the portrait entry by (#5940), in whole screen pixels from the entry's own origin, itself rounded to a whole pixel.

    One picture stretched as a whole cannot do it: its edges fall between pixels, at each place of the column otherwise. So the black line is as wide on all four
    sides (one unit, rounded), both slots are alike and the bars lie alike in both. Boxes are x0, y0, x1, y1."""
    one, tall = max(whole(scale), 1), max(whole(3 * scale), 3)
    x0, y0, x1, y1 = (whole(edge * scale) for edge in WINDOW)
    ring = (x0 - one, y0 - one, x1 + one, y1 + one)
    first = max(whole(SLOTS[0][1] * scale), ring[3] + one)
    tops = (first, first + whole((SLOTS[1][1] - SLOTS[0][1]) * scale))
    slots = tuple((ring[0], top, ring[2], top + tall) for top in tops)
    return {"size": (whole(UNITS[0] * scale), whole(UNITS[1] * scale)), "portrait": (x0, y0, x1, y1), "ring": ring, "slots": slots,
            "bars": tuple((ring[0], top + one, ring[2], top + one + tall) for top in tops)}


def on_screen(picture: np.ndarray, scale: float) -> tuple[np.ndarray, dict]:
    """The frame as that rule draws it: (RGB, layout). The metal is drawn in pieces between the edges and reads no picture pixel that a black edge crosses; the ring and the slots are plain black."""
    place = screen_layout(scale)
    w, h = place["size"]
    ring, slots = place["ring"], place["slots"]
    kx, ky = picture.shape[1] / UNITS[0], picture.shape[0] / UNITS[1]
    columns = ((0, 3, 37, 40), (0, ring[0], ring[2], w))
    rows = ((0, 3, 37, 38, 41, 43, 46, 49), (0, ring[1], ring[3], slots[0][1], slots[0][3], slots[1][1], slots[1][3], h))
    black = {(1, 1), (1, 3), (1, 5)}                                       # (column, row) of the pieces that are black
    out = np.zeros((h, w, 3))
    fine = 4
    for i in range(3):
        for j in range(7):
            if (i, j) in black:
                continue

            def source(knots: tuple, at: int, k: float, touches: tuple[bool, bool]) -> np.ndarray:
                """Where the piece's fine samples read the picture, in its pixels, kept off the pixels a black edge crosses."""
                units, pixels = knots
                a, b = units[at] * k, units[at + 1] * k
                count = (pixels[at + 1] - pixels[at]) * fine
                read = a + (np.arange(count) + 0.5) / count * (b - a)
                low, high = np.ceil(a - 1e-9) if touches[0] else a, np.floor(b + 1e-9) if touches[1] else b
                return np.clip(read, low + 0.5 * touches[0], high - 0.5 * touches[1]) - 0.5

            # A side column keeps off the ring along its whole height: a piece that meets black at a corner alone would else mix it in.
            xs = source(columns, i, kx, (i == 2, i == 0))
            ys = source(rows, j, ky, ((i, j - 1) in black, (i, j + 1) in black))
            grid = np.meshgrid(ys, xs, indexing="ij")
            piece = np.stack([ndi.map_coordinates(picture[..., c].astype(float), grid, order=1, mode="nearest") for c in range(3)], -1)
            piece = piece.reshape(len(ys) // fine, fine, len(xs) // fine, fine, 3).mean((1, 3))
            out[rows[1][j]:rows[1][j + 1], columns[1][i]:columns[1][i + 1]] = piece
    return out, place


def likeness(picture: np.ndarray, art: np.ndarray) -> dict:
    """How the part, brought down to the original's size, differs from it: dark tenth, middle and light tenth of the metal, mean difference and correlation."""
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
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    for key, value in build(args.local_root, args.out, tuple(args.size)).items():
        print(f"{key}: {value}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
