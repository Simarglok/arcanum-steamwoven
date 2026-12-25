"""ARC-UI-5793 (batch BD-D, second slice): the pictures a script or a written item shows in the reading window, as sheets on the kit's one desk.

    python3 -B tools/steamwoven_ui/reading_picture.py build [--out DIR] [--local-root DIR] [--pack DIR] [--only ART ...]
    python3 -B tools/steamwoven_ui/reading_picture.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, one 2406 x 1440 px master a picture (the art's 668 x 400 units) and `pictures.json`.

- The original art is the measure. A base four times its size gives only what is finer than its pixel: the HD pack's frame of the same art, or (art 803, which the pack lacks) the art enlarged by
  Real-ESRGAN, pinned by hash; so enlarged it is also the base at every torn edge and where the pack drew a name or a line beside its place (`drift`). The base is corrected until, brought down to the art's size, it is the art again (`corrected`), so drawing, tone, light and every written name are the original's.
- The pack misspells names on art 626. There its ink is taken out and the original's words are written in a face of the same cut, each placed by fitting it to the original's own pixels (`Name`);
  the correction then lays the original's strokes over it. The cartouche's lowest line is too small in the original to be read with certainty, so no word of it is guessed: it stays the art's own pixels, enlarged.
- The original paints these pictures over the very plank of `plank.py`, pixel for pixel. The object is what is not that plank (`object_mask`), and its cast shadow is the art divided by the plank,
  so its shape, softness and depth are the original's (`shade_field`). Round the object the sheet is clear and `backdrop.readingdesk` shows.

No original or derived pixel is in git: this file holds the rule and the places. Same inputs give the same bytes.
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
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import family_backdrop as fb  # noqa: E402
import logbook_backdrop as lb  # noqa: E402
import plank as pk  # noqa: E402

PACK_K = 4
UNITS = (668, 400)
SHEET_PX = (2406, 1440)
WINDOW_X = 132                                   # the picture's left edge in the window
LUMA = pk.LUMA
ROUNDS = 4                                       # corrections toward the original
SOFT = 1.7                                       # base px: the correction's softness, so the art's pixel grid is not drawn
NOISE = 5.0                                      # levels: a single pixel's difference below this is the art's palette dither and is left to the base's own grain
WOOD_NEAR = 13.0                                 # levels: how near a pixel must be to the shaded plank to be wood
ALIKE = 45.0                                     # levels: object and wood nearer than this in colour are not told apart by it at the rim
RIM_CRISP = 1.5
ROUGH = 14.0                                     # levels: what differs from the plank under any one shade by more than this is an object, however dark it is
SHADE_LEAST = 0.035                              # a darkening below this is dither, not shadow
EDGE_SOFT = 0.8                                  # units: how softly
EDGE_IN = 0.7                                    # units: the object's outermost ring takes its colour from this much farther in


@dataclass(frozen=True)
class Name:
    """One line of writing: its text, its left end and baseline and its size across and down (units), all fitted to the original's pixels."""
    text: str
    x: float
    y: float
    across: float
    down: float


@dataclass(frozen=True)
class Picture:
    art: int
    frame: str                                   # the census frame's folder
    pack: str | None                             # the pack's file below interface/, or None: the pinned enlargement
    names: tuple[Name, ...] = ()
    own: tuple[tuple[int, int, int, int], ...] = ()   # units: where the art itself, enlarged, stands instead of the pack's invented writing
    drift: tuple[tuple[int, int, int, int], ...] = ()   # units: where the pack drew a line or a name beside the original's place: the art enlarged by Real-ESRGAN is the base there
    rim: float = 4.0                             # units: this near the outline the base is the art enlarged, for the pack tears and frays the edge its own way
    fades: bool = False                          # the paper's edge fades into its shadow over some units instead of ending at a line
    near: float = WOOD_NEAR
    rough: bool = True                           # look for dark parts too (`rough_mask`); not where the art's own wood is smeared beside the object
    strip_shade: bool = False                    # the art has the upper strip's shade painted into its wood
    lower_wood: bool = False                     # below row 294 the art's wood is another stretch of the same plank (LOWER)
    black: float = 0.0                           # a piece of the object wider than a shadow's core and with less light than this is the object's own black side
    box: tuple[int, int, int, int] | None = None   # units: a straight-edged object, taken by its rectangle


LOWER = ((-188, 1), ((280, 0.0), (282, 0.07), (284, 0.16), (286, 0.34), (288, 0.65), (290, 0.81), (292, 0.9), (294, 1.0)))   # rows up and columns right to that stretch, and its share by row
# The names of art 626 that the pack spells otherwise, and one it only blurs (Isle of Thanatos). The fit's agreement with the original (correlation of the strokes) is in the TRD.
TARANT_NAMES = (Name("Vendigroth Wastes", 458.07, 57.32, 8.37, 8.78), Name("Isle of Despair", 491.15, 122.63, 8.32, 8.26), Name("Morbihan Plains", 356.23, 155.37, 9.83, 9.77),
                Name("Isle of Thanatos", 373.33, 355.76, 8.43, 8.02), Name("The", 502.26, 318.46, 5.79, 5.55), Name("World of", 496.87, 325.93, 5.38, 5.60))
PICTURES = {
    "sheet.tarantsewer": Picture(566, "566-TarantSewer", "world-map/panels/tarantsewer", drift=((84, 33, 500, 3), (84, 33, 3, 335), (581, 33, 3, 335), (84, 365, 500, 3)), rim=1.0, lower_wood=True),
    "sheet.tarantmap": Picture(626, "626-TarantMap", "world-map/panels/tarantmap", TARANT_NAMES, own=((470, 343, 76, 8),), drift=((276, 48, 112, 21), (164, 150, 48, 110), (494, 312, 28, 17)), lower_wood=True),
    "sheet.saltysmap": Picture(763, "763-SaltysMap", "world-map/panels/saltysmap", fades=True),
    "sheet.tollosmap": Picture(764, "764-TollosMap", "world-map/panels/tollosmap", near=15.0, rough=False),
    "sheet.tullamural": Picture(788, "788-TullaMural", "world-map/panels/tullamural", box=(13, 0, 668, 400)),
    "sheet.mazzerinsmystery": Picture(803, "803-MazzerinsMystery", None),
    "sheet.musicboxmap": Picture(806, "806-MusicBoxMap", "world-map/panels/musicboxmap", fades=True),
    "sheet.bloodstone": Picture(816, "816-BloodStone", "character-sheet/panels/bloodstone", strip_shade=True, lower_wood=True, black=0.3),
    "sheet.vorman": Picture(829, "829-Vorman", "world-map/panels/vorman", box=(186, 4, 473, 396)),
}
ENLARGED_IN = "outbox/ARC-UI-5793-enlarged"      # <art>-realesrgan-x4plus.png: `realesrgan-ncnn-vulkan -s 4 -n realesrgan-x4plus` over the art, pinned
ENLARGED = {
    566: "c54d2bf579d839bfdfde53f11554286e3ebb106ef10deabbd2512e979915c457",
    626: "502a47be28f50cf5f9ca1d28d6c7944e42dc424eb7608e1376b74eba711b6d15",
    763: "abdda6736efc569f6d92829079f12f639dde88a1fc95ed90bf1af3851c50c527",
    764: "2985582ea89263daef7671bc86cebde0672a8564455085c8203eac903dc6ea5f",
    803: "d0ed7f895201fa4e91ef9f73a056e6029d0dbecb2a5f3003d5211adb83ad4390",
    806: "99326399b5c9f7be3f9b2641e1d3711df7b21d233bef8d2d186b8b142ec032de",
    816: "542363c8ada3ea3fa69b3c7790624ac465f848d47c68183d9e0245e2792d0fb4",
}
FACE = ("outbox/ARC-UI-5793-face/texgyrechorus-mediumitalic.otf", "b26e0f8edc4c56d881be73c871fb3fbeed045873f9a3202ccad967256d192e65")   # TeX Gyre Chorus, GUST Font License
INK = (24.0, 17.0, 10.0)


class PictureError(Exception):
    """An input that cannot be used."""


def resized(image: np.ndarray, size: tuple[int, int], how) -> np.ndarray:
    if image.ndim == 2:
        return np.asarray(Image.fromarray(image.astype(np.float32), "F").resize(size, how), float)
    return np.dstack([resized(image[..., c], size, how) for c in range(image.shape[2])])


def corrected(base: np.ndarray, original: np.ndarray, rounds: int = ROUNDS, noise: float = NOISE) -> np.ndarray:
    """The base moved until it is the original at the original's size. A lone pixel's small difference (the palette's dither) is not followed."""
    small, big = (original.shape[1], original.shape[0]), (base.shape[1], base.shape[0])
    out = base.astype(float)
    for _ in range(rounds):
        miss = original - resized(out, small, Image.BOX)
        broad = ndi.gaussian_filter(miss, (0.8, 0.8, 0))
        lone = miss - broad
        miss = broad + np.sign(lone) * np.maximum(np.abs(lone) - noise, 0)
        out = np.clip(out + ndi.gaussian_filter(resized(miss, big, Image.BICUBIC), (SOFT, SOFT, 0)), 0, 255)
    return out


def written(base: np.ndarray, names: tuple[Name, ...], face: Path) -> np.ndarray:
    """The base with its own ink taken out round each name and the name written there."""
    out = base.astype(float).copy()
    em, fine = 160, 4
    font = ImageFont.truetype(str(face), em)
    for name in names:
        width = font.getlength(name.text) / em * name.across
        x0, y0, x1, y1 = (int(v * PACK_K) for v in (name.x - 2, name.y - name.down * 0.9, name.x + width + 2, name.y + name.down * 0.4))
        part = out[y0:y1, x0:x1]
        light = part @ LUMA
        ink = ndi.binary_dilation(light < ndi.percentile_filter(light, 70, size=33) - 22, iterations=3)
        free = (~ink).astype(float)
        weight = np.maximum(ndi.gaussian_filter(free, 5), 1e-6)
        fill = np.dstack([ndi.gaussian_filter(part[..., c] * free, 5) / weight for c in range(3)])
        grain = np.random.default_rng(5793).permutation((part @ LUMA - ndi.gaussian_filter(light, 3))[~ink])
        noise = ndi.gaussian_filter(np.resize(grain, light.shape), 0.8)
        rim = np.minimum.outer(*(np.minimum(np.arange(n) + 0.5, n - 0.5 - np.arange(n)) for n in light.shape))
        soft = (np.clip(ndi.gaussian_filter(ink.astype(float), 1.0), 0, 1) * np.clip(rim / 5, 0, 1))[..., None]
        ground = part * (1 - soft) + (fill + noise[..., None]) * soft
        sheet = Image.new("L", (int(font.getlength(name.text)) + 2 * em, 2 * em))
        ImageDraw.Draw(sheet).text((em // 2, em * 5 // 4), name.text, font=font, fill=255, anchor="ls")
        size = ((x1 - x0) * fine, (y1 - y0) * fine)
        across, down = em / name.across / PACK_K / fine, em / name.down / PACK_K / fine
        cover = sheet.transform(size, Image.AFFINE, (across, 0, em // 2 - (name.x * PACK_K - x0) * fine * across, 0, down, em * 5 // 4 - (name.y * PACK_K - y0) * fine * down), Image.BICUBIC)
        cover = np.asarray(cover.resize((x1 - x0, y1 - y0), Image.BOX), float)[..., None] / 255
        out[y0:y1, x0:x1] = ground * (1 - cover) + np.array(INK) * cover
    return out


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


def matte(original: np.ndarray, wood: np.ndarray, mask: np.ndarray, crisp: float = RIM_CRISP) -> np.ndarray:
    """The object's coverage (0..1) at the art's own size: how far each pixel of the rim lies between the shaded plank beside it and the object just inside. Where the two are alike the mask alone decides."""
    core = ndi.binary_erosion(mask, iterations=2, border_value=1)
    rows, columns = ndi.distance_transform_edt(~core, return_distances=False, return_indices=True)
    weight = np.maximum(ndi.gaussian_filter(core.astype(float), 1.0), 1e-6)
    inner = np.dstack([(ndi.gaussian_filter(original[..., c] * core, 1.0) / weight)[rows, columns] for c in range(3)])
    free = ~ndi.binary_dilation(mask, iterations=2)
    shade = fitted_shade(original, wood, free, 0.9)
    rows, columns = ndi.distance_transform_edt(~free, return_distances=False, return_indices=True)
    outer = wood * shade[rows, columns][..., None]
    span = inner - outer
    length = (span * span).sum(-1)
    share = np.clip(((original - outer) * span).sum(-1) / np.maximum(length, 1e-6), 0, 1)
    share = np.where(length > ALIKE ** 2, share, mask)
    share = np.clip((share - 0.5) * crisp + 0.5, 0, 1)
    return np.where(core, 1.0, np.where(ndi.binary_dilation(mask, iterations=2), share, 0.0))


def cover_of(share: np.ndarray, size: tuple[int, int], crisp: float = RIM_CRISP) -> np.ndarray:
    """The coverage at the base's size, without the art's pixel steps."""
    k, edge = size[0] / share.shape[1], 4
    large = resized(np.pad(share, edge, mode="edge"), (size[0] + int(2 * edge * k), size[1] + int(2 * edge * k)), Image.BICUBIC)
    large = ndi.gaussian_filter(large, 0.3 * k)[int(edge * k):int(edge * k) + size[1], int(edge * k):int(edge * k) + size[0]]
    return np.clip((large - 0.5) * crisp + 0.5, 0, 1)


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


def clean_edge(image: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """The object's outermost ring in the colours just inside it, softly, so no wood stays in it and no row is drawn out into strokes; the picture's own rim is no edge."""
    inside = ndi.binary_erosion(np.pad(cover, 8, mode="edge") > 0.99, iterations=max(1, round(EDGE_IN * PACK_K)), border_value=1)[8:-8, 8:-8]
    rows, columns = ndi.distance_transform_edt(~inside, return_distances=False, return_indices=True)
    weight = ndi.gaussian_filter(inside.astype(float), EDGE_SOFT * PACK_K)
    soft = np.dstack([ndi.gaussian_filter(image[..., c] * inside, EDGE_SOFT * PACK_K) / np.maximum(weight, 1e-6) for c in range(3)])
    ring = np.where(weight[..., None] > 0.02, soft, image[rows, columns])
    keep = np.clip(ndi.distance_transform_edt(inside) / PACK_K, 0, 1)[..., None]
    return np.where(inside[..., None], image * keep + (image + ring) / 2 * (1 - keep), ring)


def loaded(path: Path, size: tuple[int, int], digest: str | None = None) -> np.ndarray:
    if not path.is_file():
        raise PictureError(f"{path} not found")
    if digest is not None and hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise PictureError(f"{path} is not the pinned file")
    image = Image.open(path).convert("RGB")
    if image.size != size:
        raise PictureError(f"{path}: {image.size}, not {size}")
    return np.asarray(image, float)


def boxes_soft(boxes, shape: tuple[int, int], soft: float) -> np.ndarray:
    out = np.zeros(shape)
    for x, y, w, h in boxes:
        out[y * PACK_K:(y + h) * PACK_K, x * PACK_K:(x + w) * PACK_K] = 1
    return ndi.gaussian_filter(out, soft)[..., None]


def sheet_of(picture: Picture, base: np.ndarray, original: np.ndarray, bare: np.ndarray, face: Path | None, enlarged: np.ndarray | None = None) -> tuple[np.ndarray, dict]:
    """RGBA at the base's scale: the object as the original has it over its own shadow."""
    size = (base.shape[1], base.shape[0])
    wood = wood_of(picture, bare)
    if picture.box:
        mask = np.zeros(original.shape[:2], bool)
        mask[picture.box[1]:picture.box[3], picture.box[0]:picture.box[2]] = True
    else:
        mask = object_mask(original, wood, picture.near, picture.rough)
        if picture.black:
            deep = fitted_shade(original, wood, np.ones(mask.shape), 1.0) < picture.black
            mask = ndi.binary_fill_holes(largest(mask | ndi.binary_opening(deep, iterations=6)))
    if enlarged is not None:
        base = base * (1 - (share := boxes_soft(picture.drift, base.shape[:2], 3))) + enlarged * share
        if not picture.box:
            deep = np.where(mask, ndi.distance_transform_edt(np.pad(mask, 1, mode="edge"))[1:-1, 1:-1], 0)
            share = resized(np.clip((picture.rim + 1.5 - deep) / 1.5, 0, 1), size, Image.BICUBIC)[..., None]
            rim = ndi.gaussian_filter(enlarged, (2, 2, 0)) if picture.fades else enlarged
            base = base * (1 - share) + rim * share
    if picture.own:
        share = boxes_soft(picture.own, base.shape[:2], 3)
        base = base * (1 - share) + resized(original, size, Image.BICUBIC) * share
    if picture.names:
        base = written(base, picture.names, face)
    drawn = corrected(base, original)
    crisp = 1.0 if picture.fades else RIM_CRISP
    cover = cover_of(mask.astype(float) if picture.box else matte(original, wood, mask, crisp), size, crisp)
    if not picture.box:
        labels, _ = ndi.label(cover > 0.25)                                                   # a crumb beside the object is smeared wood
        cover = cover * ndi.binary_dilation(labels == 1 + int(np.argmax(np.bincount(labels.ravel())[1:])), iterations=2)
    dark = shade_field(original, wood, mask, size)
    alpha = cover + (1 - cover) * dark
    rgb = (drawn if picture.box else clean_edge(drawn, cover)) * (cover / np.maximum(alpha, 1e-6))[..., None]
    inner = ndi.binary_erosion(mask, iterations=3, border_value=1)
    back = resized(drawn, UNITS, Image.BOX)
    a, b = original[inner], back[inner]
    light = a @ LUMA > np.median(a @ LUMA)
    rows, columns = np.nonzero(mask.any(1))[0], np.nonzero(mask.any(0))[0]
    record = {"art": picture.art, "object_units": [int(columns[0]), int(rows[0]), int(columns[-1]) + 1, int(rows[-1]) + 1],
              "match": round(float(np.corrcoef(a @ LUMA, b @ LUMA)[0, 1]), 4),
              "dark": {"original": a[~light].mean(0).round(1).tolist(), "master": b[~light].mean(0).round(1).tolist()},
              "light": {"original": a[light].mean(0).round(1).tolist(), "master": b[light].mean(0).round(1).tolist()},
              "shadow_deepest": round(float(dark[cover < 0.01].max(initial=0)), 2)}
    return np.dstack([rgb, alpha * 255]), record


def build(local_root: Path, pack_dir: Path, out: Path, only: set[int] | None = None) -> dict:
    bare = pk.bare_plank(local_root)
    face = local_root / FACE[0]
    if not face.is_file() or hashlib.sha256(face.read_bytes()).hexdigest() != FACE[1]:
        raise PictureError(f"{face} is missing or not the pinned file")
    out.mkdir(parents=True, exist_ok=True)

    def one(item):
        ident, picture = item
        big = (UNITS[0] * PACK_K, UNITS[1] * PACK_K)
        enlarged = loaded(local_root / ENLARGED_IN / f"{picture.art}-realesrgan-x4plus.png", big, ENLARGED[picture.art]) if picture.art in ENLARGED else None
        base = loaded(pack_dir / "interface" / f"{picture.pack}-f000.png", big) if picture.pack else enlarged
        original = loaded(local_root / "census" / "frames" / picture.frame / "f0.png", UNITS)
        image, record = sheet_of(picture, base, original, bare, face, enlarged)
        Image.fromarray(lb.scale_to(image, SHEET_PX).astype(np.uint8), "RGBA").save(out / f"{ident}.png")
        return ident, record | {"sha256": hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()}

    wanted = [(i, p) for i, p in PICTURES.items() if only is None or p.art in only]
    with ThreadPoolExecutor(3) as pool:
        result = {"schema": "steamwoven-reading-picture/1", "sheets": dict(pool.map(one, wanted))}
    (out / "pictures.json").write_text(json.dumps(result, indent=1) + "\n")
    return result


def self_test() -> int:
    import unittest
    import test_reading_picture
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_reading_picture))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    for name in ("--out", "--local-root", "--pack"):
        b.add_argument(name, type=Path)
    b.add_argument("--only", type=int, nargs="+")
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-5793" / "candidate"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    pack = args.pack or Path.home() / "Library" / "Application Support" / "Arcanum Steamwoven Game" / "hd-packs" / "interface-redraw-4x"
    try:
        record = build(root, pack, out, set(args.only) if args.only else None)
    except (PictureError, pk.PlankError, lb.LogbookError, fb.FamilyError) as error:
        print(f"reading_picture: {error}", file=sys.stderr)
        return 2
    print(json.dumps(record["sheets"], indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
