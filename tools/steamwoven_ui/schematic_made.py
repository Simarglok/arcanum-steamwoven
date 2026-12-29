"""ARC-UI-6174: record pictures that show the item their schematic makes, where the original's picture shows another one (docs/ui/schematic-picture-differences.md).

    python3 -B tools/steamwoven_ui/schematic_made.py inbox --batch NAME --art ART [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematic_made.py build --record ART=DRAWING.png [...] --out DIR [--local-root DIR]

The original cannot be the layout of such a drawing, so `prompts/schematic/made-items.json` says how the accepted HD picture of the item lies in the place of the old drawing.
`inbox` writes one Codex batch with one tall picture of two cells: the drawing, and below it an accepted drawing of the same book (`made-item.txt`). `build` takes the upper cell,
cuts and fits it as `schematic.py build` does, but against that layout, and recolours it with the sepia ink of the original record; the original's broad shading is left out,
because it is the shading of another object. It installs nothing. Exit codes: 0 = every record passes, 1 = one failed a check, 2 = an input could not be used."""
from __future__ import annotations

import argparse
import json
import os
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import prompt_library  # noqa: E402
import schematic  # noqa: E402

FOLDER = prompt_library.PROMPTS / "schematic"
SCALE = 4                                # px per unit of the layout
CELL = (1200, 900)                       # cell 1: the 4:3 canvas of a record with its side padding (2.5 units)
CANVAS = (1200, 1600)                    # 3:4, cell 2 is what lies below
COMPANION_HEIGHT = 620                   # px of the accepted drawing in cell 2
KEY = (0, 255, 0)
INK, PAPER = (45, 28, 10), (240, 215, 165)
LIFT = 0.6                               # exponent of the layout's light: the parts of a nearly black item can be seen


def load(folder: Path = FOLDER) -> dict:
    return json.loads((folder / "made-items.json").read_text(encoding="utf-8"))


def record_of(data: dict, art: int) -> dict:
    record = data["records"].get(str(art))
    if record is None:
        raise ValueError(f"art {art} has no lines in made-items.json")
    return record


def compose(data: dict, art: int, folder: Path = FOLDER) -> str:
    record = record_of(data, art)
    style = json.loads((folder / "records.json").read_text(encoding="utf-8"))["variants"]["original"]["style"].replace("ORIGINAL", "LAYOUT")
    text = (folder / "made-item.txt").read_text(encoding="utf-8").format(subject=record["subject"], details=record["details"], style=style)
    if not text.isascii():
        raise ValueError(f"art {art}: the prompt is not plain ASCII")
    return text


def unkeyed(picture):
    """A picture as RGBA; a drawing without alpha loses its flat green ground."""
    import numpy as np
    from PIL import Image
    rgba = np.asarray(picture.convert("RGBA")).copy()
    if rgba[..., 3].min() == 255:
        r, g, b = (rgba[..., i].astype(int) for i in range(3))
        green = np.clip((g - np.maximum(r, b)) / 255, 0, 1)
        rgba[..., 3] = np.where(green > 0.15, 255 * (1 - green), 255).astype(np.uint8)
        rgba[..., 1] = np.minimum(g, np.maximum(r, b))
        rgba[rgba[..., 3] < 60] = 0
    return Image.fromarray(rgba, "RGBA")


def spline(points: list):
    """A smooth curve (n, 2) through the points."""
    import numpy as np
    p = np.array([points[0], *points, points[-1]], float)
    return np.concatenate([[0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3) for t in np.linspace(0, 1, 60)]
                           for a, b, c, d in zip(p, p[1:], p[2:], p[3:])])


def cord(size: tuple[int, int], lines: list, width: float):
    """Twisted cords along smooth curves through the given points (units)."""
    import numpy as np
    from PIL import Image, ImageDraw
    out = Image.new("RGBA", size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(out)
    wide = width * SCALE
    for points in lines:
        curve = spline(points)
        curve = curve * SCALE + (10, 0)
        for x, y in curve:
            draw.ellipse([x - wide / 2, y - wide / 2, x + wide / 2, y + wide / 2], fill=(70, 46, 20, 255))
        run, last = 0.0, curve[0]
        for (x, y), (nx, ny) in zip(curve, curve[1:]):
            run += float(np.hypot(nx - last[0], ny - last[1]))
            last = (nx, ny)
            if run >= wide * 0.55:
                run = 0.0
                step = np.array([nx - x, ny - y]) / max(np.hypot(nx - x, ny - y), 1e-6)
                side = np.array([-step[1], step[0]]) * wide * 0.36
                a, b = np.array([x, y]) - side - step * wide * 0.25, np.array([x, y]) + side + step * wide * 0.25
                draw.line([tuple(a), tuple(b)], fill=(205, 170, 115, 255), width=max(round(wide * 0.3), 1))
    return out


def layout(data: dict, art: int, local_root: Path):
    """Cell 1 as RGBA (1200 x 900): the item in the place of the old drawing, in tones of ink."""
    import numpy as np
    from PIL import Image
    record = record_of(data, art)
    with Image.open(local_root / record.get("layout", {}).get("picture", record["item"])) as source:
        picture = unkeyed(source)
    out = Image.new("RGBA", CELL, (0, 0, 0, 0))
    for place in record["places"]:
        piece = picture.crop(tuple(place["from"])) if place.get("from") else picture
        piece = piece.crop(piece.getchannel("A").point(lambda v: 255 * (v > 100)).getbbox())
        high = round(place["height"] * SCALE)
        piece = piece.resize((round(piece.width * high / piece.height), high), Image.LANCZOS)
        out.alpha_composite(piece, (round(place["center"][0] * SCALE + 10 - piece.width / 2), round(place["center"][1] * SCALE - high / 2)))
    rgba = np.asarray(out).astype(float)
    light = np.clip(rgba[..., :3] @ (0.299, 0.587, 0.114) / 255, 0, 1) ** (1.0 if record.get("layout") else LIFT)
    rgba[..., :3] = np.array(INK) + (np.array(PAPER) - INK) * light[..., None]
    out = Image.fromarray(np.rint(rgba).astype(np.uint8), "RGBA")
    if record.get("cord"):
        out.alpha_composite(cord(CELL, record["cord"]["lines"], record["cord"]["width"]))
    return out


def references(data: dict, art: int, local_root: Path) -> list[tuple]:
    from PIL import Image
    page = Image.new("RGBA", CANVAS, (*KEY, 255))
    page.alpha_composite(layout(data, art, local_root))
    with Image.open(local_root / data["companion"]) as source:
        companion = unkeyed(source)
    companion = companion.crop(companion.getchannel("A").getbbox())
    companion = companion.resize((round(companion.width * COMPANION_HEIGHT / companion.height), COMPANION_HEIGHT), Image.LANCZOS)
    page.alpha_composite(companion, ((CANVAS[0] - companion.width) // 2, CELL[1] + (CANVAS[1] - CELL[1] - COMPANION_HEIGHT) // 2))
    with Image.open(local_root / record_of(data, art)["item"]) as source:
        item = source.convert("RGBA")
    zoom = min(1100 / item.width, 1100 / item.height)
    item = item.resize((round(item.width * zoom), round(item.height * zoom)), Image.LANCZOS)
    shown = Image.new("RGBA", (1200, 1200), (150, 150, 150, 255))
    shown.alpha_composite(item, ((1200 - item.width) // 2, (1200 - item.height) // 2))
    style = Image.new("RGB", (1220, 1420), (255, 255, 255))
    for n, name in enumerate(data["style"]):
        with Image.open(local_root / "masters" / f"{name}.png") as source:
            style.paste(source.convert("RGB").resize((600, 458), Image.LANCZOS), (5 + 610 * (n % 2), 8 + 470 * (n // 2)))
    with Image.open(local_root / data["strokes"]) as source:
        strokes = source.convert("RGB")
    return [("LAYOUT", "layout.png", page.convert("RGB")), ("ITEM", "item.png", shown.convert("RGB")), ("STYLE", "style.png", style), ("STROKES", "strokes.png", strokes)]


def inbox(batch: str, art: int, local_root: Path) -> Path:
    import batch_folder
    data = load()
    return batch_folder.write_batch(local_root, batch, lambda root: [batch_folder.write_item(
        root, batch, f"art-{art}", f"schematic record {art} with the item it makes", compose(data, art), references(data, art, local_root), CANVAS, ValueError)], error=ValueError)


def upper_cell(picture):
    """Cell 1 of a returned picture, 4:3."""
    return picture.convert("RGB").crop((0, 0, picture.width, round(picture.width * CELL[1] / CELL[0])))


def shade(cutout, parts: list[dict]):
    """The drawing with the named parts (boxes in units) darkened by `gain`, with a soft border: the layout lifts the dark of a nearly black item, a part that has to stay dark gets it back."""
    import numpy as np
    import schematic_core as core
    from scipy import ndimage as ndi
    factor = np.ones(cutout.shape[:2])
    for part in parts:
        x0, y0, x1, y1 = (round(v * core.K) for v in part["box"])
        factor[y0:y1, x0:x1] = part["gain"]
    out = cutout.copy()
    out[..., :3] *= ndi.gaussian_filter(factor, 2)[..., None]
    return out


def calm(cutout, parts: list[dict], seed: int):
    """The drawing with the grain of the named parts taken back: metal bands drawn like boards. A part is a strip (`along`: points in units, `width`). Its fine lines keep `keep` of
    their strength (default 0.4), and irregular dark patches, pits and short pen strokes in every direction, as on worn metal, take their place (`wear` 0: none, for cloth). `spare` keeps discs [x, y, radius]
    (rivets) as they are drawn."""
    import numpy as np
    import schematic_core as core
    from PIL import Image, ImageDraw
    from scipy import ndimage as ndi
    out, random = cutout.copy(), np.random.default_rng(seed)
    alpha = cutout[..., 3:] / 255
    fine = cutout[..., :3] - ndi.gaussian_filter(cutout[..., :3] * alpha, (4, 4, 0)) / np.maximum(ndi.gaussian_filter(alpha, (4, 4, 0)), 0.05)
    noise = lambda sigma: (lambda z: z / z.std())(ndi.gaussian_filter(random.standard_normal(cutout.shape[:2]), sigma))
    strokes = Image.new("L", (core.MW, core.MH))
    draw = ImageDraw.Draw(strokes)
    for x, y, angle, length, dark in random.random((core.MW * core.MH // 240, 5)):
        x, y, reach = x * core.MW, y * core.MH, 2 + 4 * length
        dx, dy = reach * np.cos(np.pi * angle), reach * np.sin(np.pi * angle)
        draw.line([x - dx, y - dy, x + dx, y + dy], fill=round(12 + 26 * dark * dark), width=2)
    patches = -14 * np.clip(noise(7) + 0.6 * noise(3) - 0.5, 0, 2) - ndi.gaussian_filter(np.asarray(strokes, float), 0.7) + 8
    for part in parts:
        mask = Image.new("L", (core.MW, core.MH))
        ImageDraw.Draw(mask).line([tuple(v * core.K for v in point) for point in part["along"]], fill=255, width=round(part["width"] * core.K), joint="curve")
        for x, y, radius in part.get("spare", []):
            ImageDraw.Draw(mask).ellipse([(v + r) * core.K for r, v in ((-radius, x), (-radius, y), (radius, x), (radius, y))], fill=0)
        weight = ndi.gaussian_filter(np.asarray(mask) / 255, 1.2)[..., None]
        out[..., :3] += weight * (part.get("wear", 1) * patches[..., None] - (1 - part.get("keep", 0.4)) * fine)
    out[..., :3] = np.clip(out[..., :3], 0, 255)
    return out


def wires(cutout, parts: list[dict]):
    """Thin round wires the returned drawing lost or left too faint: `along` (master px), `width` px; a dark edge, a brown body and a pale line towards the light."""
    import numpy as np
    import schematic_core as core
    from PIL import Image, ImageDraw
    zoom = 4
    body = Image.fromarray(np.clip(np.rint(cutout), 0, 255).astype(np.uint8), "RGBA")
    layer = Image.new("RGBA", (core.MW * zoom, core.MH * zoom), (0, 0, 0, 0))
    draw = ImageDraw.Draw(layer)
    for part in parts:
        curve = spline(part["along"])
        for colour, share, shift in (((52, 34, 18), 1.0, 0.0), ((150, 108, 66), 0.6, -0.06), ((246, 224, 182), 0.26, -0.14)):
            r = part["width"] * share * zoom / 2
            for x, y in (curve + shift * part["width"]) * zoom:
                draw.ellipse([x - r, y - r, x + r, y + r], fill=(*colour, 255))
    body.alpha_composite(layer.resize(body.size, Image.LANCZOS))
    return np.asarray(body).astype(float)


def cross_hatch(cutout, parts: list[dict], seed: int):
    """A face hatched one way only, which reads as fur: inside `polygon` (master px) its large pale bands keep `even` of their strength, its fine lines `keep`, and broken pen strokes
    at `angles` (degrees) go across; `lift` levels lighten it."""
    import numpy as np
    import schematic_core as core
    from PIL import Image, ImageDraw
    from scipy import ndimage as ndi
    out, random = cutout.copy(), np.random.default_rng(seed)
    for part in parts:
        mask = Image.new("L", (core.MW, core.MH))
        ImageDraw.Draw(mask).polygon([tuple(p) for p in part["polygon"]], fill=255)
        inside = ndi.gaussian_filter((np.asarray(mask) > 0).astype(float), 1.0)
        weight = inside[..., None]
        blur = lambda z, sigma: ndi.gaussian_filter(z * weight, (sigma, sigma, 0)) / np.maximum(ndi.gaussian_filter(weight, (sigma, sigma, 0)), 0.02)
        rgb = out[..., :3]
        near, far = blur(rgb, 5), blur(rgb, 45)
        face = far + (near - far) * part["even"] + (rgb - near) * part["keep"] + part.get("lift", 0)
        zoom = 3
        ink = Image.new("L", (core.MW * zoom, core.MH * zoom))
        draw = ImageDraw.Draw(ink)
        xs, ys = zip(*part["polygon"])
        for _ in range(round((max(xs) - min(xs)) * (max(ys) - min(ys)) * part["density"])):
            x, y = random.uniform(min(xs), max(xs)), random.uniform(min(ys), max(ys))
            angle, reach = np.radians(random.choice(part["angles"]) + random.normal(0, 4)), random.uniform(5, 16)
            dx, dy = reach * np.cos(angle), reach * np.sin(angle)
            steps = [(x + dx * t + 1.2 * dy / reach * (1 - t * t), y + dy * t - 1.2 * dx / reach * (1 - t * t)) for t in np.linspace(-1, 1, 7)]
            draw.line([(u * zoom, v * zoom) for u, v in steps], fill=int(random.integers(90, 200)), width=int(random.integers(3, 6)))
        strokes = np.asarray(ink.resize((core.MW, core.MH), Image.LANCZOS)).astype(float) / 255
        face = face * (1 - 0.6 * strokes[..., None])
        out[..., :3] = np.clip(rgb * (1 - weight) + face * weight, 0, 255)
    return out


def finish_vials(cutout, vials: list[dict], seed: int):
    """Glass vials whose item picture is cut off by its own border and too dark to show the glass: each neck gets a closed rounded lip, the glass its light from the upper left,
    in pen strokes: a pale upright reflection at the left, a darker right side, a thin bright line at the level of the liquid. All places are master px: `neck` and `glass`
    and `liquid` are [left, right], `top` the cut of the neck, `level` and `floor` the liquid's height."""
    import numpy as np
    import schematic_core as core
    from PIL import Image, ImageDraw
    zoom, random = 3, np.random.default_rng(seed)
    size = (core.MW * zoom, core.MH * zoom)
    cutout = cutout.copy()
    for vial in vials:                                           # under the strokes: the liquid nearly as dark as in the item, the side away from the light darker still
        (l0, l1), g1 = vial["liquid"], vial["glass"][1]
        cutout[vial["level"]:vial["floor"], l0:l1, :3] *= 0.78
        across = np.clip((np.arange(l0, g1) - l0) / (g1 - l0), 0, 1)
        cutout[vial["level"] - 12:vial["floor"] + 20, l0:g1, :3] *= (1 - 0.5 * np.clip(across - 0.35, 0, 1) / 0.65)[None, :, None]
    body = Image.fromarray(np.clip(np.rint(cutout), 0, 255).astype(np.uint8), "RGBA").resize(size, Image.LANCZOS)
    solid, layer = (Image.new("RGBA", size, (0, 0, 0, 0)) for _ in range(2))      # the lips; the strokes, which never thin what lies under them
    shapes, draw = ImageDraw.Draw(solid), ImageDraw.Draw(layer)
    dark, brown, pale, tan = (40, 27, 14), (62, 42, 22), (244, 222, 178), (190, 150, 98)

    def stroke(x0, y0, x1, y1, colour, width, strength=255, bend=0.0):
        """One pen line that swells and thins; `bend` px sideways in its middle."""
        steps = np.linspace(0, 1, max(int(np.hypot(x1 - x0, y1 - y0)), 2))
        for t in steps:
            x, y = x0 + (x1 - x0) * t + bend * 4 * t * (1 - t), y0 + (y1 - y0) * t
            r = zoom * width * (0.35 + 0.65 * np.sin(np.pi * min(max(t, 0.04), 0.96))) / 2
            draw.ellipse([x * zoom - r, y * zoom - r, x * zoom + r, y * zoom + r], fill=(*colour, strength))

    for vial in vials:
        (n0, n1), (g0, g1), (l0, l1), top, level, floor = (vial[k] for k in ("neck", "glass", "liquid", "top", "level", "floor"))
        # the lip: a low ring a little wider than the neck, its closed top seen a little from above
        a, b, rise, ry = n0 - 3.5, n1 + 3.5, top - 6, 5.5
        box = lambda x0, y0, x1, y1: [v * zoom for v in (x0, y0, x1, y1)]
        shapes.ellipse(box(a, top + 9 - ry, b, top + 9 + ry), fill=(*dark, 255))
        shapes.rectangle(box(a, rise, b, top + 9), fill=(*dark, 255))
        shapes.ellipse(box(a, rise - ry, b, rise + ry), fill=(*brown, 255), outline=(*dark, 255), width=4)
        for _ in range(60):                                      # the ring's side: the slanting hatching of the neck goes on, lightest at the left third
            t = random.uniform(0.05, 0.95)
            lit = np.exp(-((t - 0.36) / 0.2) ** 2)
            x, y = a + (b - a) * t, rise + ry * np.sqrt(1 - (2 * t - 1) ** 2) + random.uniform(1.5, 9)
            stroke(x - 2.2, y + 1.6, x + 2.2, y - 1.6, tan if lit < 0.6 else pale, 1.1, round(45 + 150 * lit))
        for k in range(9):                                       # the closed top: a few flat strokes
            y = rise + random.uniform(-0.6, 0.6) * ry
            half = 0.8 * (b - a) / 2 * np.sqrt(max(1 - ((y - rise) / ry) ** 2, 0))
            middle = (a + b) / 2
            stroke(middle - half, y, middle + half * random.uniform(-0.3, 1), y, tan if k % 3 else dark, 0.9, 130)
        draw.arc(box(a + 1, rise - ry + 1, b - 1, rise + ry - 0.5), 150, 260, fill=(*pale, 230), width=5)
        # the darker right side of glass and liquid: cross-hatching that gets denser to the right
        for _ in range(420):
            share = 1 - 0.42 * random.random() ** 1.6
            x, y = l0 + (g1 - 2 - l0) * share, random.uniform(level + 6, floor + 6)
            reach = random.uniform(4, 9)
            lean = 1 if random.random() < 0.5 else -0.45
            x1 = min(x + reach, g1 - 2)
            stroke(x, y, x1, y - lean * reach * 1.2, dark, 1.3, round(70 + 110 * share ** 4))
        # the pale upright reflection: broken strokes side by side, a second narrow one beside it
        wide, high = l1 - l0, floor - level
        for offset, share, count in ((random.uniform(0.12, 0.17), random.uniform(0.07, 0.12), int(random.integers(34, 50))), (random.uniform(0.28, 0.34), 0.03, int(random.integers(5, 10)))):
            first, last = level + high * random.uniform(0.06, 0.14), level + high * random.uniform(0.6, 0.78)
            for _ in range(count):
                y = random.uniform(first, last)
                fade = 1 - 0.55 * (y - first) / (last - first)            # weaker towards the floor
                x = l0 + wide * (offset + share * fade * random.uniform(-0.5, 0.5))
                stroke(x, y, x + random.uniform(-1.6, 1.6), y + random.uniform(10, 34), pale if random.random() < 0.45 else tan, random.uniform(0.7, 1.7), round(fade * random.integers(90, 215)), random.uniform(-0.8, 0.8))
            for _ in range(count // 2):                          # the liquid's hatching goes on through it
                x, y = l0 + wide * (offset + share * random.uniform(-0.7, 0.7)), random.uniform(first, last + 20)
                stroke(x - 4, y + 4, x + 4, y - 4, brown, 1.0, 190)
        for x in (g0 + 7, g0 + 10):                              # the lit outer wall at the left
            stroke(x, level + 4, x, floor - 30 * random.random(), pale, 1.7, 200)
        # the level: a thin bright line, dark under it
        for shift, colour, width in ((3.2, dark, 1.8), (0.0, pale, 1.5)):
            for t0, t1 in ((0.0, 0.2), (0.17, 0.4), (0.37, 0.58), (0.64, 0.82), (0.86, 1.0)):
                rise0, rise1 = (3 * np.sin(np.pi * t) for t in (t0, t1))
                stroke(l0 - 3 + (wide + 4) * t0, level + shift + rise0, l0 - 3 + (wide + 4) * t1, level + shift + rise1, colour, width, 215)
    body.alpha_composite(solid)
    body.alpha_composite(layer)
    return np.asarray(body.resize((core.MW, core.MH), Image.LANCZOS)).astype(float)


def shape_of(cell) -> tuple:
    """(ink, silhouette) of a layout at 295 x 225, as `schematic_core.register` and the checks take them."""
    import numpy as np
    import schematic_core as core
    rgba = np.asarray(cell).astype(float)[:, 10:-10]
    alpha = core.box(rgba[..., 3], core.UW, core.UH) / 255
    light = core.box(rgba[..., :3] * rgba[..., 3:] / 255, core.UW, core.UH) @ core.LUMW / 255
    return np.clip(alpha - light, 0, 1), alpha > 0.5


def build(records: list[tuple[int, Path]], local_root: Path, out: Path) -> int:
    import numpy as np
    from PIL import Image
    import pngio
    import schematic_core as core
    import schematic_run
    data, arts = load(), schematic_run.schematic_arts()
    template, window, _ = schematic_run.common_page(local_root, arts)
    page = core.Page(window, template)
    out.mkdir(parents=True, exist_ok=True)
    numbers, failed = {}, 0
    for art, drawing in records:
        ink, mask = shape_of(layout(data, art, local_root))
        folder = out / str(art)
        folder.mkdir(exist_ok=True)
        with Image.open(drawing) as source:
            upper_cell(source).save(folder / "drawing.png")
        cutout, report = core.cut(pngio.read(folder / "drawing.png"), "border")
        fitted = core.register(cutout, ink, mask)
        cutout = core.warp(cutout, (fitted["sx"], fitted["sy"], fitted["tx"], fitted["ty"]))
        if record_of(data, art).get("vials"):
            cutout = finish_vials(cutout, record_of(data, art)["vials"], art)
        cutout = cross_hatch(calm(cutout, record_of(data, art).get("calm", []), art), record_of(data, art).get("cross_hatch", []), art)
        if record_of(data, art).get("wires"):
            cutout = wires(cutout, record_of(data, art)["wires"])
        tone = int(record_of(data, art).get("tone_art", art))        # whose ink: the original record's own, unless its tones cannot carry the new thing
        picture = schematic_run.load_rgb(schematic_run.frame_path(local_root, tone, arts[tone]))
        tones, colour = core.recolour(shade(cutout, record_of(data, art).get("shade", [])), picture, template, core.silhouette(picture, template), gain=(1.0, 1.0))
        layer = core.multiply_layer(tones, cutout)
        small = core.box(cutout[..., 3], core.UW, core.UH) > 127
        shape = {"iou": round(core.iou(mask, small), 4), "outline_recall": round(core.outline_recall(mask, small), 4), "shift": [round(v, 3) for v in core.remaining_shift(cutout, ink)]}
        failures = [f"cut: {gate}" for gate in report["gates"]] + ([] if fitted["within_bounds"] else ["fit: outside the bounds"])
        failures += [f"{name} {shape[name]} is below {core.BOUNDS[name]}" for name in ("iou", "outline_recall") if shape[name] < core.BOUNDS[name]]
        failures += [f"remaining shift {shape['shift']}"] if max(map(abs, shape["shift"])) > core.BOUNDS["shift"] else []
        Image.fromarray(np.clip(np.rint(cutout), 0, 255).astype(np.uint8), "RGBA").save(folder / "cutout.png")
        Image.fromarray(layer, "RGB").save(folder / "ink.png")
        Image.fromarray(np.rint(page.rectangle(page.compose(layer))).astype(np.uint8)).save(folder / "preview.png")
        numbers[str(art)] = {"name": arts[art], "drawing": str(drawing), "tone_art": tone, "fit": fitted, "shape": shape, "recolour": colour, "failures": failures}
        failed += bool(failures)
        print(f"{art} {arts[art]}: {'FAIL ' + '; '.join(failures) if failures else 'PASS'} {shape}")
    (out / "metrics.json").write_text(json.dumps(numbers, indent=1) + "\n", encoding="utf-8")
    return 1 if failed else 0


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    ask = sub.add_parser("inbox", help="the Codex batch of one record")
    ask.add_argument("--batch", required=True)
    ask.add_argument("--art", required=True, type=int)
    make = sub.add_parser("build", help="cut, fit, check and recolour returned pictures")
    make.add_argument("--record", action="append", required=True, help="ART=DRAWING.png (the returned picture with both cells)")
    make.add_argument("--out", required=True)
    for command in (ask, make):
        command.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
    args = parser.parse_args(argv)
    if not os.environ.get(schematic.IN_VENV):       # the locked dependencies, as schematic.py itself
        python = schematic.venv_python()
        os.execve(str(python), [str(python), "-B", str(Path(__file__).resolve()), *argv], dict(os.environ, **{schematic.IN_VENV: "1"}))
    try:
        local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
        if args.command == "inbox":
            print(f"schematic made: wrote {inbox(args.batch, args.art, schematic.checked_out_dir(local_root))}")
            return 0
        return build([schematic.parse_record(r) for r in args.record], local_root, schematic.checked_out_dir(Path(args.out)))
    except (ValueError, OSError, KeyError) as error:
        print(f"schematic made: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
