#!/usr/bin/env python3
"""ARC-UI-6181: real words on the labels, letters and papers of the HD item pictures (docs/ui/item-picture-recipe.md, "Writing").

The painter leaves the place of the writing empty; the words come from the game's own texts and are set here with free-licensed fonts, so no letter is invented.
`letter(master, lines, quad, size)` returns the master with the lines in it; `clear(master, box)` takes painted marks off a label first. A `quad` lays the lines on a slanting label, a `Drum` bends them round a tin. `fetch` gets the fonts into
`<local root>/item-fonts/`, never into git. numpy, scipy and Pillow come from the caller's environment (the item tools' own)."""
from __future__ import annotations

import argparse
import hashlib
import sys
import urllib.request
from dataclasses import dataclass, replace
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

K = 4                                   # master px a unit
FINE = 3                                # the letters are drawn at this many times the master's pixels
LOST = 0.1                              # a line that loses more of its ink than this past the label or the item is refused
LUM = (0.299, 0.587, 0.114)
SOURCE = "https://raw.githubusercontent.com/google/fonts/d50d12f162efc7bde4ce60f64b03949c56c9f317/"       # one commit: a later update of a font does not break `fetch`
# name: (file, path at SOURCE, licence, sha256)
FONTS = {
    "slab": ("AlfaSlabOne-Regular.ttf", "ofl/alfaslabone/", "SIL OFL 1.1", "28664afa698a3393bd5a29eec750230a0645c5301d62200e5f2d3a027fb2299d"),
    "western": ("Rye-Regular.ttf", "ofl/rye/", "SIL OFL 1.1", "b7edee5e615ae1b6b07e9d030c1309152bf3672a0e8a2a46293e273730f5adba"),
    "serif": ("OldStandard-Bold.ttf", "ofl/oldstandardtt/", "SIL OFL 1.1", "7d831e9d799ad23ee98e889381a9db2a283b2dac7f228dd5c06071decb9c54db"),
    "caps": ("IMFeGPsc28P.ttf", "ofl/imfellgreatprimersc/", "SIL OFL 1.1", "78952e5990c83116ef01ad7402f4384b1b9bc5c6c38690d2048f16a5317ff0c4"),
    "blackletter": ("UnifrakturCook-Bold.ttf", "ofl/unifrakturcook/", "SIL OFL 1.1", "ea002fa9c65f1a612af100e00d87ab65f16381f450020ec3d021f3dbf79a6dcd"),
    "script": ("PinyonScript-Regular.ttf", "ofl/pinyonscript/", "SIL OFL 1.1", "4aab130a6ed27f8b8117738c84a5602edf9300cdcc0651a9a65bf96f451ac29a"),
    "hand": ("LaBelleAurore.ttf", "ofl/labelleaurore/", "SIL OFL 1.1", "ed67462999e05f0cdac92f686374661e4d68c56fdcd7d05725c6df7b41eabd2a"),
    "typewriter": ("SpecialElite-Regular.ttf", "apache/specialelite/", "Apache 2.0", "a776fcb4ceb8bdf03e2967688ebdad42680de5b91a7e62c17e718ae212d14bc4"),
}


class LetteringError(Exception):
    pass


@dataclass(frozen=True)
class Line:
    """One line of writing. All places are in units of the original, or of the flat label when a quad is given."""
    text: str
    x0: float
    x1: float
    base: float                         # the base line at x0
    cap: float                          # height of a capital
    font: str | Path                    # a name of FONTS or a font file
    ink: tuple[int, int, int]
    strength: float = 0.9
    align: str = "center"               # left, center, or fit: stretched to x0..x1
    arch: float = 0.0                   # the middle stands this much higher than the ends
    slope: float = 0.0                  # rise per unit to the right
    wear: float = 0.2                   # share of the ink that worn places lose
    weight: float = 0.0                 # the strokes thicker by this share of the capital
    space: float = 0.0                  # extra room between letters, share of the capital


@dataclass(frozen=True)
class Drum:
    """The round side of a tin, jar or bottle that carries a label, all in units of the original. An upright one is seen from above: its rows are arcs whose middle hangs
    lower. A lying one is seen from the side of an end: its columns are arcs whose middle stands further to the right."""
    centre: float                       # upright: x of the axis; lying: y of the axis
    radius: float                       # half the width (lying: half the height) of the round side
    sag: tuple[tuple[float, float], tuple[float, float]]    # two measured arcs: (place of its middle, how far its ends would stand back at the outline); see `measure_sag`
    lying: bool = False


def measure_sag(points: list[tuple[float, float]], centre: float, radius: float) -> tuple[float, float]:
    """An arc for `Drum.sag` from at least two points read off a drawn rim or label edge: (place across the drum, place along its axis). The best fit of all points."""
    import numpy as np
    across, along = np.array(points, float).T
    if len(points) < 2 or np.ptp(np.abs(across - centre)) < 0.1 * radius or (np.abs(across - centre) >= radius).any():
        raise LetteringError("an arc needs points inside the outline, near the axis and away from it")
    lean = 1 - np.sqrt(1 - ((across - centre) / radius) ** 2)
    (middle, sag), *_ = np.linalg.lstsq(np.stack([np.ones_like(lean), -lean], 1), along, rcond=None)
    return float(middle), float(sag)


def font_file(font: str | Path, folder: Path) -> Path:
    path = folder / FONTS[font][0] if isinstance(font, str) and font in FONTS else Path(font)
    if not path.is_file():
        raise LetteringError(f"no font {path}: run item_lettering.py fetch")
    return path


def strip(line: Line, folder: Path, px: float):
    """The line as a flat grey strip: (ink 0..1 as an array, row of the base line). `px` pixels a unit."""
    import numpy as np
    from PIL import Image, ImageDraw, ImageFont
    path = str(font_file(line.font, folder))
    probe = ImageFont.truetype(path, 200)
    box = probe.getbbox("H", anchor="ls")
    font = ImageFont.truetype(path, max(4, round(200 * line.cap * px / -box[1])))
    if not line.text.strip():
        raise LetteringError("a line without text")
    shape = lambda c: (font.getmask(c).size, bytes(font.getmask(c)))  # noqa: E731
    none = shape("\uffff")                                              # what the font draws for a letter it does not have
    cmap_gap = [c for c in line.text if c != " " and (font.getmask(c).getbbox() is None or shape(c) == none)]
    if cmap_gap:
        raise LetteringError(f"{path} has no {''.join(cmap_gap)!r}")
    cap, room = line.cap * px, round(line.cap * px * 1.2)
    gap, pen = line.space * cap, 0.0
    places = []
    for at, letter in enumerate(line.text):
        places.append(pen)
        pen += font.getlength(line.text[at:at + 2]) - font.getlength(line.text[at + 1:at + 2]) + gap        # with the kerning of the pair
    image = Image.new("L", (round(pen - gap) + 2 * room, round(cap) + 2 * room), 0)
    draw = ImageDraw.Draw(image)
    if gap:
        for letter, x in zip(line.text, places):
            draw.text((room + x, room + cap), letter, font=font, fill=255, anchor="ls", stroke_width=round(line.weight * cap))
    else:
        draw.text((room, room + cap), line.text, font=font, fill=255, anchor="ls", stroke_width=round(line.weight * cap))
    a = np.asarray(image, float) / 255
    columns = np.flatnonzero(a.max(0) > 0.05)
    return a[:, columns[0]:columns[-1] + 1], room + cap


def flat_page(lines: list[Line], size: tuple[float, float], folder: Path, px: float, seed: int):
    """Every line on the flat label of `size` units: per line its ink 0..1, already worn."""
    import numpy as np
    from scipy import ndimage as ndi
    height, width = round(size[1] * px), round(size[0] * px)
    out = []
    for n, line in enumerate(lines):
        ink, base = strip(line, folder, px)
        room = (line.x1 - line.x0) * px
        if line.align == "fit" or ink.shape[1] > room:                     # never wider than its place
            ink = ndi.zoom(ink, (1, room / ink.shape[1]), order=1, grid_mode=True, mode="nearest")
        left = line.x0 * px + (0 if line.align != "center" else (room - ink.shape[1]) / 2)
        page = np.zeros((height, width))
        for c in range(ink.shape[1]):
            x = round(left) + c
            if not 0 <= x < width:
                continue
            along = ((x / px - line.x0) / (line.x1 - line.x0) - 0.5) * 2
            top = round((line.base - line.slope * (x / px - line.x0) - line.arch * (1 - along ** 2)) * px - base)
            y0, y1 = max(top, 0), min(top + ink.shape[0], height)
            if y1 > y0:
                page[y0:y1, x] = np.maximum(page[y0:y1, x], ink[y0 - top:y1 - top, c])
        if page.sum() < (1 - LOST) * ink.sum():
            raise LetteringError(f"{line.text!r} is cut off by the edge of its label")
        noise = ndi.gaussian_filter(np.random.default_rng(seed + n).normal(0, 1, page.shape), 0.35 * px)
        out.append(page * (1 - line.wear * np.clip(noise / max(noise.std(), 1e-9), 0, 1)))
    return out


def square_to(quad, size: tuple[float, float]):
    """The 3x3 matrix from a place in the master (units) to the flat label (units). `quad`: upper left, upper right, lower right, lower left."""
    import numpy as np
    w, h = size
    rows, right = [], []
    for (x, y), (u, v) in zip(quad, ((0, 0), (w, 0), (w, h), (0, h))):
        rows += [[x, y, 1, 0, 0, 0, -u * x, -u * y], [0, 0, 0, x, y, 1, -v * x, -v * y]]
        right += [u, v]
    try:
        return np.append(np.linalg.solve(np.array(rows, float), np.array(right, float)), 1).reshape(3, 3)
    except np.linalg.LinAlgError as error:
        raise LetteringError(f"the quad {quad} has no area") from error


def flat_places(yy, xx, quad, size: tuple[float, float]):
    """(rows, columns) on the flat label of the places `yy`, `xx` of the picture."""
    a = square_to(quad, size)
    w = a[2, 0] * xx + a[2, 1] * yy + a[2, 2]
    return (a[1, 0] * xx + a[1, 1] * yy + a[1, 2]) / w, (a[0, 0] * xx + a[0, 1] * yy + a[0, 2]) / w


def drum_places(yy, xx, drum: Drum):
    """(rows, columns) on the unrolled label of the places `yy`, `xx` of the picture. On the axis both are the picture's own; away from it the label runs on round the drum,
    so letters get narrower towards the outline and every row keeps the arc of the rims. Past the outline the places are far outside."""
    import numpy as np
    (a, at_a), (b, at_b) = drum.sag
    if drum.radius <= 0 or a == b:
        raise LetteringError("a drum needs a radius and two different arcs")
    across, along = (yy, xx) if drum.lying else (xx, yy)
    side = (across - drum.centre) / drum.radius
    lean = 1 - np.sqrt(np.clip(1 - side ** 2, 0, 1))
    grows = (at_b - at_a) / (b - a)
    if grows >= 1:                                                      # the rows would meet and run upside down towards the outline
        raise LetteringError("the arcs of the drum cross: the lower one hangs too much deeper than the upper one")
    along = (along + (at_a - grows * a) * lean) / (1 - grows * lean)
    around = np.where(np.abs(side) < 1, drum.centre + drum.radius * np.arcsin(np.clip(side, -1, 1)), -1e6)
    return (around, along) if drum.lying else (along, around)


def letter(master, lines: list[Line], folder: Path, quad=None, size: tuple[float, float] | None = None, seed: int = 1, drum: Drum | None = None):
    """The master (H x W x 4, 0..255, K px a unit) with the lines in it. With a `quad` (units of the original) the lines stand on a flat label of `size` units that is laid
    into it. With a `drum` they run round a tin or a bottle; their places are those of the picture on the drum's axis. The ink takes the paper's own light, so a label in shade has dark ink and a lit one does not lose its shine."""
    import numpy as np
    from scipy import ndimage as ndi
    height, width = master.shape[:2]
    if (quad is None) != (size is None):
        raise LetteringError("a quad needs the size of its flat label, and a size needs a quad")
    if drum is not None and quad is not None:
        raise LetteringError("a label lies on a quad or round a drum, not both")
    size = size or (width / K, height / K)
    room = 0.0
    if drum is not None:                                                # the unrolled label is wider than the picture
        for line in lines:
            ends = (line.base - line.cap, line.base) if drum.lying else (line.x0, line.x1)
            if max(abs(end - drum.centre) for end in ends) > 1.4 * drum.radius:              # 80 degrees round
                raise LetteringError(f"{line.text!r} runs round the side out of sight")
        room = 2 * drum.radius
        size = (size[0] + 2 * room, size[1] + 2 * room)
        lines = [replace(line, x0=line.x0 + room, x1=line.x1 + room, base=line.base + room) for line in lines]
    px = K * FINE
    pages = flat_page(lines, size, folder, px, seed)
    sub = FINE
    pad = 0 if drum is None else int(np.ceil(room)) * K                 # round a drum the ink beyond the picture is counted too, so that a cut line is seen
    yy, xx = (np.mgrid[-pad * sub:(height + pad) * sub, -pad * sub:(width + pad) * sub] + 0.5) / (K * sub)
    if quad is not None:
        yy, xx = flat_places(yy, xx, quad, size)
    if drum is not None:
        yy, xx = drum_places(yy, xx, drum)
        yy, xx = yy + room, xx + room
    out = master.astype(float).copy()
    lum = out[..., :3] @ np.array(LUM)
    solid = out[..., 3] / 255
    paper = ndi.gaussian_filter(lum * solid, 2 * K) / np.maximum(ndi.gaussian_filter(solid, 2 * K), 1e-3)
    for line, page in zip(lines, pages):
        cover = ndi.map_coordinates(page, [yy * px - 0.5, xx * px - 0.5], order=1, mode="constant")
        cover = cover.reshape(height + 2 * pad, sub, width + 2 * pad, sub).mean((1, 3)) * line.strength
        drawn, cover = cover.sum(), cover[pad:pad + height, pad:pad + width]
        if cover.sum() < (1 - LOST) * drawn:
            raise LetteringError(f"{line.text!r} is cut off by the edge of the picture")
        whole, cover = cover.sum(), cover * solid
        there = cover > 0.05
        if not there.any():
            raise LetteringError(f"{line.text!r} does not lie on the picture")
        if cover.sum() < (1 - LOST) * whole:
            raise LetteringError(f"{line.text!r} runs past the item")
        light = np.clip(paper / max(float(np.percentile(paper[there], 90)), 1), 0.15, 1.1)
        out[..., :3] = out[..., :3] * (1 - cover[..., None]) + np.array(line.ink, float) * light[..., None] * cover[..., None]
    return np.clip(out, 0, 255)


def clear(master, box: tuple[float, float, float, float], drop: float = 8, reach: float = 1.5, quad=None, size: tuple[float, float] | None = None):
    """The marks darker than their paper by `drop` inside `box` (x0, y0, x1, y1 in units, on the flat label when a quad is given) filled with the
    paper round them; the paper keeps its grain and light."""
    import numpy as np
    from scipy import ndimage as ndi
    if (quad is None) != (size is None):
        raise LetteringError("a quad needs the size of its flat label, and a size needs a quad")
    out = master.astype(float).copy()
    yy, xx = (np.mgrid[:out.shape[0], :out.shape[1]] + 0.5) / K
    if quad is not None:
        yy, xx = flat_places(yy, xx, quad, size)
    x0, y0, x1, y1 = box
    inside = (xx >= x0) & (xx < x1) & (yy >= y0) & (yy < y1) & (out[..., 3] > 200)
    lum = out[..., :3] @ np.array(LUM)
    paper = ndi.gaussian_filter(ndi.percentile_filter(lum, 80, size=(4 * K + 1, 2 * K + 1)), K / 2)
    bad = ndi.binary_dilation(inside & (lum < paper - drop)) & inside
    good = (inside & ~bad).astype(float)
    if not good.any():
        raise LetteringError(f"no clean paper in {box}")
    sigma = reach * K
    near = ndi.gaussian_filter(good, sigma)
    fill = np.stack([ndi.gaussian_filter(out[..., c] * good, sigma) for c in range(3)], -1) / np.maximum(near, 1e-3)[..., None]
    mean = out[..., :3][good > 0].mean(0)
    fill = np.where(near[..., None] > 0.02, fill, mean)
    grain = out[..., :3] - np.stack([ndi.gaussian_filter(out[..., c], K / 2) for c in range(3)], -1)
    spare = grain[good > 0]
    deep = np.clip((spare @ np.array(LUM)).std(), 0, 6)                     # one grain for the three colours, joined into short fibres: no bright single pixels
    noise = ndi.gaussian_filter(np.random.default_rng(1).normal(0, 1, bad.shape), (0.6, 1.2))
    fill = fill + np.clip(noise / noise.std(), -2, 2)[..., None] * deep
    soft = np.clip(ndi.gaussian_filter(bad.astype(float), 0.8) * 1.6, 0, 1)[..., None]
    out[..., :3] = np.clip(out[..., :3] * (1 - soft) + fill * soft, 0, 255)
    return out


def fetch(folder: Path, say=print) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    for name, (file, place, licence, digest) in FONTS.items():
        path = folder / file
        if not path.is_file():
            with urllib.request.urlopen(SOURCE + place + file, timeout=30) as answer:
                data = answer.read(4 << 20)
            if hashlib.sha256(data).hexdigest() != digest:
                raise LetteringError(f"{file}: not the file this tool knows (sha256)")
            part = path.with_suffix(".part")
            part.write_bytes(data)
            part.replace(path)                                          # never half a font under its name
        elif hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise LetteringError(f"{path}: not the file this tool knows (sha256); delete it and fetch again")
        say(f"{name}: {path} ({licence})")


def default_folder() -> Path:
    from tools.steamwoven_ui.codex import prompt_library
    return prompt_library.default_local_root() / "item-fonts"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=("fetch",))
    parser.add_argument("--folder", type=Path)
    args = parser.parse_args(argv)
    try:
        fetch(args.folder or default_folder())
    except (LetteringError, OSError) as error:
        print(f"lettering: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
