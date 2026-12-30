"""ARC-UI-6174: record pictures that show the item their schematic makes, where the original's picture shows another one (docs/ui/schematic-picture-differences.md).

    python3 -B tools/steamwoven_ui/schematics/schematic_made.py inbox --batch NAME --art ART [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic_made.py build --record ART=DRAWING.png [...] --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic_made.py draw-over --art ART --out DIR [--local-root DIR]

The original cannot be the layout of such a drawing, so `prompts/schematic/made-items.json` says how the accepted HD picture of the item lies in the place of the old drawing.
`inbox` writes one Codex batch: one tall picture of two cells, the drawing and below it an accepted drawing of the same book (`made-item.txt`), or with `alone` the drawing by itself
(`made-item-alone.txt`). `build` takes the upper cell,
cuts and fits it as `schematic.py build` does, but against that layout, and recolours it with the sepia ink of the original record; the original's broad shading is left out,
because it is the shading of another object. `draw-over` adds a part to an accepted record by rule, without a request. It installs nothing. Exit codes: 0 = every record passes, 1 = one failed a check, 2 = an input could not be used."""
from __future__ import annotations

import argparse
import json
import os
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.schematics import schematic  # noqa: E402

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
    if "subject" not in record:
        raise ValueError(f"art {art} is drawn by rule: nothing to ask for")
    style = json.loads((folder / "records.json").read_text(encoding="utf-8"))["variants"]["original"]["style"].replace("ORIGINAL", "LAYOUT")
    text = (folder / ("made-item-alone.txt" if record.get("alone") else "made-item.txt")).read_text(encoding="utf-8").format(
        subject=record["subject"], details=record["details"], style=style, more="".join(f"{extra['text']}\n" for extra in record.get("more", [])))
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


def layout(data: dict, art: int, local_root: Path):
    """Cell 1 as RGBA (1200 x 900): the item in the place of the old drawing, in tones of ink."""
    import numpy as np
    from PIL import Image
    record = record_of(data, art)
    if record.get("cell"):                                       # laid out by hand as a whole
        with Image.open(local_root / record["cell"]) as source:
            return source.convert("RGBA").resize(CELL, Image.LANCZOS)
    if not record.get("places"):
        raise ValueError(f"art {art} is drawn by rule, not built from a drawing: use draw-over")
    with Image.open(local_root / record["item"]) as source:
        picture = source.convert("RGBA")
    out = Image.new("RGBA", CELL, (0, 0, 0, 0))
    for place in record["places"]:
        piece = picture.crop(tuple(place["from"])) if place.get("from") else picture
        piece = piece.crop(piece.getchannel("A").point(lambda v: 255 * (v > 100)).getbbox())
        high = round(place["height"] * SCALE)
        piece = piece.resize((round(piece.width * high / piece.height), high), Image.LANCZOS)
        out.alpha_composite(piece, (round(place["center"][0] * SCALE + 10 - piece.width / 2), round(place["center"][1] * SCALE - high / 2)))
    rgba = np.asarray(out).astype(float)
    light = np.clip(rgba[..., :3] @ (0.299, 0.587, 0.114) / 255, 0, 1) ** LIFT
    rgba[..., :3] = np.array(INK) + (np.array(PAPER) - INK) * light[..., None]
    return Image.fromarray(np.rint(rgba).astype(np.uint8), "RGBA")


def references(data: dict, art: int, local_root: Path) -> list[tuple]:
    from PIL import Image
    page = Image.new("RGBA", CANVAS, (*KEY, 255))
    page.alpha_composite(layout(data, art, local_root))
    with Image.open(local_root / data["companion"]) as source:
        companion = unkeyed(source)
    companion = companion.crop(companion.getchannel("A").getbbox())
    companion = companion.resize((round(companion.width * COMPANION_HEIGHT / companion.height), COMPANION_HEIGHT), Image.LANCZOS)
    if record_of(data, art).get("alone"):
        page = page.crop((0, 0, *CELL))
    else:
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
    more = []
    for extra in record_of(data, art).get("more", []):
        with Image.open(local_root / extra["path"]) as source:
            picture = source.convert("RGB")
        zoom = max(1200 // picture.width, 1)
        more.append((extra["slot"], f"{extra['slot'].lower()}.png", picture.resize((picture.width * zoom, picture.height * zoom), Image.NEAREST)))
    return [("LAYOUT", "layout.png", page.convert("RGB")), ("ITEM", "item.png", shown.convert("RGB")), ("STYLE", "style.png", style), ("STROKES", "strokes.png", strokes)] + more


def inbox(batch: str, art: int, local_root: Path) -> Path:
    from tools.steamwoven_ui.codex import batch_folder
    data = load()
    return batch_folder.write_batch(local_root, batch, lambda root: [batch_folder.write_item(
        root, batch, f"art-{art}", f"schematic record {art} with the item it makes", compose(data, art), references(data, art, local_root), CELL if record_of(data, art).get("alone") else CANVAS, ValueError)], error=ValueError)


def fuse(base, ropes: list[list], sockets: list, thread: list | None, width: float, seed: int):
    """Cords drawn over the ink layer of an accepted record, in the pen strokes of the drawing: the grooves between the strands, fibres denser in the shade, a broken outline that
    bulges with the strands. `ropes` are points in master px, the first one is long and ends frayed; `sockets` are the places where a cord leaves the paper, `thread` binds them."""
    import numpy as np
    from PIL import Image, ImageDraw, ImageFilter
    zoom, random = 4, np.random.default_rng(seed)
    dark, brown, tan, pale = (122, 74, 8), (150, 110, 32), (186, 156, 92), (230, 218, 188)
    layer = Image.new("RGBA", (base.width * zoom, base.height * zoom), (*dark, 0))
    draw = ImageDraw.Draw(layer)

    def pen(points, colour, wide, strength=255):
        for i, (x, y) in enumerate(points):
            t = i / max(len(points) - 1, 1)
            r = zoom * wide * (0.35 + 0.65 * np.sin(np.pi * min(max(t, 0.05), 0.95))) / 2
            draw.ellipse([x * zoom - r, y * zoom - r, x * zoom + r, y * zoom + r], fill=(*colour, strength))

    def rope(points):
        curve = spline(points)
        along = np.r_[0, np.cumsum(np.hypot(*np.diff(curve, axis=0).T))]
        even = np.arange(0, along[-1], 0.5)
        curve = np.c_[np.interp(even, along, curve[:, 0]), np.interp(even, along, curve[:, 1])]
        ahead = np.gradient(curve, axis=0)
        ahead /= np.maximum(np.hypot(*ahead.T), 1e-6)[:, None]
        across = np.c_[-ahead[:, 1], ahead[:, 0]]
        across *= np.where(across.sum(1) >= 0, 1, -1)[:, None]
        for i in range(1, len(across)):                          # one side all along
            if across[i] @ across[i - 1] < 0:
                across[i] *= -1
        shade = across @ np.array([0.7, 0.7])                    # over 0: this side is away from the light
        for x, y in curve:
            r = zoom * width / 2
            draw.ellipse([x * zoom - r, y * zoom - r, x * zoom + r, y * zoom + r], fill=(*pale, 255))
        inside = lambda i: min(max(int(i), 0), len(curve) - 1)
        at = lambda i, side: curve[inside(i)] + across[inside(i)] * side * width / 2
        step, run = 15, 17                                       # half px: a strand every 7.5 px
        for i in np.arange(0, len(curve) - 6, step):
            i = i + random.uniform(-1.5, 1.5)
            pen([at(i + run * t, -1 + 2 * t) + random.normal(0, 0.12, 2) for t in np.linspace(0, 1, 26)], dark, random.uniform(1.2, 2.1), 235)
            for _ in range(int(random.integers(5, 9))):
                side = 1 if shade[inside(i)] >= 0 else -1
                a = np.clip(side * random.beta(3, 1.6) * 2 - side, -1, 1)
                b, off = a + random.uniform(-0.5, 0.5), random.uniform(3, 12)
                pen([at(i + off + run * (a + 1) / 2 + run / 2 * (b - a) * t, a + (b - a) * t) for t in np.linspace(0, 1, 10)], brown if random.random() < 0.7 else dark, random.uniform(0.8, 1.3), 215)
            if random.random() < 0.5:
                pen([at(i + 7 + run * t * 0.5, -0.6 + t * 0.6) for t in np.linspace(0, 1, 8)], tan, 0.9, 200)
        for side, wide in ((-1, 1.1), (1, 2.0)):
            i = 0
            while i < len(curve) - 4:
                j, away = min(i + int(random.integers(26, 70)), len(curve) - 1), shade[i] * side
                pen([at(q, side * (1 + 0.10 * np.sin(2 * np.pi * q / step))) for q in range(i, j)], dark, wide if away > 0 else 1.2)
                i = j + (int(random.integers(0, 5)) if away <= 0 else 0)
        return curve[-1], ahead[-1], across[-1]

    end, ahead, across = rope(ropes[0])
    for a in np.linspace(-1, 1, 6):                              # the cut end frays
        reach = random.uniform(8, 17)
        pen([end + across * a * 5 + (ahead * reach + across * a * random.uniform(2, 7)) * s + across * np.sin(s * 3) * random.uniform(-1, 1) for s in np.linspace(0, 1, 24)], dark if a > 0.3 else brown, 1.2)
    for points in ropes[1:]:
        rope(points)
    for x, y in sockets:
        for a in np.linspace(0.15, np.pi - 0.15, 11):
            way = np.array([np.cos(a) * 1.5, np.sin(a) * 0.55])
            pen([np.array([x, y]) + way * (6.5 + random.uniform(3, 7) * t) for t in np.linspace(0, 1, 8)], dark if a < 1.4 else brown, 1.3, 230)
    for i in range(3 if thread else 0):
        pen([np.array([thread[0] + 6 * i + 2 * np.sin(s * 3), thread[1] + 15 * s + i]) for s in np.linspace(0, 1, 20)], dark, 1.8)
    out = base.convert("RGBA")
    out.alpha_composite(layer.filter(ImageFilter.GaussianBlur(1.6)).resize(out.size, Image.LANCZOS))
    return out.convert("RGB")


def draw_over(art: int, local_root: Path, out: Path) -> Path:
    """`<out>/<art>/ink.png`: the accepted ink of a record with what `fuse` adds, without a generator."""
    from PIL import Image
    record = record_of(load(), art)
    if not record.get("fuse"):
        raise ValueError(f"art {art} has nothing to draw over it")
    with Image.open(local_root / record["base"]) as source:
        made = fuse(source, record["fuse"]["ropes"], record["fuse"]["sockets"], record["fuse"].get("thread"), record["fuse"]["width"], art)
    folder = out / str(art)
    folder.mkdir(parents=True, exist_ok=True)
    made.save(folder / "ink.png")
    return folder / "ink.png"


def upper_cell(picture):
    """Cell 1 of a returned picture, 4:3."""
    return picture.convert("RGB").crop((0, 0, picture.width, round(picture.width * CELL[1] / CELL[0])))


def calm(cutout, parts: list[dict], seed: int):
    """The drawing with the grain of the named parts taken back: metal bands drawn like boards. A part is a strip (`along`: points in units, `width`). Its fine lines keep `keep` of
    their strength (default 0.4), and irregular dark patches, pits and short pen strokes in every direction, as on worn metal, take their place (`wear` 0: none, for cloth). `spare` keeps discs [x, y, radius]
    (rivets) as they are drawn."""
    import numpy as np
    from tools.steamwoven_ui.schematics import schematic_core as core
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
    from tools.steamwoven_ui.schematics import schematic_core as core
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
    from tools.steamwoven_ui.schematics import schematic_core as core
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


def shape_of(cell) -> tuple:
    """(ink, silhouette) of a layout at 295 x 225, as `schematic_core.register` and the checks take them."""
    import numpy as np
    from tools.steamwoven_ui.schematics import schematic_core as core
    rgba = np.asarray(cell).astype(float)[:, 10:-10]
    alpha = core.box(rgba[..., 3], core.UW, core.UH) / 255
    light = core.box(rgba[..., :3] * rgba[..., 3:] / 255, core.UW, core.UH) @ core.LUMW / 255
    return np.clip(alpha - light, 0, 1), alpha > 0.5


def build(records: list[tuple[int, Path]], local_root: Path, out: Path) -> int:
    import numpy as np
    from PIL import Image
    from tools.steamwoven_ui.shared import pngio
    from tools.steamwoven_ui.schematics import schematic_core as core, schematic_run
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
        cutout = cross_hatch(calm(cutout, record_of(data, art).get("calm", []), art), record_of(data, art).get("cross_hatch", []), art)
        if record_of(data, art).get("wires"):
            cutout = wires(cutout, record_of(data, art)["wires"])
        tone = int(record_of(data, art).get("tone_art", art))        # whose ink: the original record's own, unless its tones cannot carry the new thing
        picture = schematic_run.load_rgb(schematic_run.frame_path(local_root, tone, arts[tone]))
        tones, colour = core.recolour(cutout, picture, template, core.silhouette(picture, template), gain=(1.0, 1.0))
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
    over = sub.add_parser("draw-over", help="an accepted record with a part drawn over it by rule (597: the fuse)")
    over.add_argument("--art", required=True, type=int)
    over.add_argument("--out", required=True)
    for command in (ask, make, over):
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
        if args.command == "draw-over":
            print(f"schematic made: wrote {draw_over(args.art, local_root, schematic.checked_out_dir(Path(args.out)))}")
            return 0
        return build([schematic.parse_record(r) for r in args.record], local_root, schematic.checked_out_dir(Path(args.out)))
    except (ValueError, OSError, KeyError) as error:
        print(f"schematic made: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
