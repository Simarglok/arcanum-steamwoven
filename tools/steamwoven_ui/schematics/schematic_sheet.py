"""ARC-UI-4229: the review sheets of the schematic constructor: per record and screen size the original, the installed HD pack and the constructor's result at the size
the game would draw them, with the numbers; and per record 4x crops of the cut-out's edges. All labels are English."""
from __future__ import annotations

from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

from tools.steamwoven_ui.schematics import schematic_context, schematic_core as core

SCREENS = ((1.8, "1920x1080"), (2.4, "2560x1440"))   # px per unit
BACK, TEXT, NOTE, BAD, GOOD = (60, 60, 64), (230, 230, 230), (255, 205, 130), (255, 120, 110), (150, 230, 150)
NOTES = ("C = the generated drawing cut, fitted and recoloured into the original's sepia ink by rule. Tone and shading broader than about 3 units are copied from the original.",
         "Paper is a synthetic stand-in for the kit parchment (#2933) and there is no window around it: the record / page seam is NOT judged here. Titles are not drawn.",
         "Numbers cannot see a lost, added or turned detail: look at every record beside the original. A \"...\" inside a CONTEXT text is in the game data itself or marks a cut description; the ingredients are never cut.")
REFERENCE_LINE = "REFERENCE ONLY: nothing to decide"          # the first line of a sheet the owner is not asked about
LIST_LINE = "REFERENCE: all records of the slice, nothing to decide here"    # the first line of a full-slice list page
FAILED_LABEL = "FAILED A GATE"                         # kept on the list: a failing record is never quiet
CHANGED_LABEL = "CHANGED THIS ROUND"                   # the only label a list row carries: what needs the owner's eye
NOTES_FILE = "notes.txt"                               # the long per-record notes and contexts, not on the list pages
REGION_CHECK = "CHECKLIST, per region beside the original: the same parts and their count; the same place and size; the same connections; the same view and facing."
CROP = 40                                              # units, side of an edge crop
MASTER_ZOOM = 3                                        # whole zoom of the master crops (128 master px, the middle of the crop)
CHANGED_SPOTS = 3                                      # crops where the despill changed most
OVERVIEW_ROWS = 10                                     # records per overview page


def font(size: float):
    return ImageFont.load_default(size=max(10, round(size)))


def to_image(a: np.ndarray) -> Image.Image:
    return Image.fromarray(np.clip(np.rint(a), 0, 255).astype(np.uint8))


def sample_linear(a: np.ndarray, source_scale: float, scale: float, w: int, h: int) -> np.ndarray:
    """Linear sampling without a prefilter, as a linear texture filter draws a `source_scale` px/unit picture at `scale` px/unit."""
    ys = (np.arange(h) + 0.5) / scale * source_scale - 0.5
    xs = (np.arange(w) + 0.5) / scale * source_scale - 0.5
    at = np.meshgrid(ys, xs, indexing="ij")
    return np.stack([ndi.map_coordinates(a[..., c], at, order=1, mode="nearest") for c in range(3)], -1)


def cells(record: dict, scale: float) -> list[tuple[str, Image.Image]]:
    """The record picture's rectangle as original, HD pack (over the original) and constructor, at `scale` px per unit."""
    w, h = round(core.UW * scale), round(core.UH * scale)
    original = to_image(record["picture"]).resize((w, h), Image.NEAREST)
    if record["pack"] is None:
        pack = Image.new("RGB", (w, h), (40, 40, 40))
        ImageDraw.Draw(pack).text((w // 12, h // 2), "no HD pack frame", fill=NOTE, font=font(9 * scale))
    else:
        under = to_image(record["picture"]).resize(record["pack"].size, Image.NEAREST).convert("RGBA")
        under.alpha_composite(record["pack"])
        pack = to_image(sample_linear(np.asarray(under.convert("RGB"), float), record["pack"].width / core.UW, scale, w, h))
    new = to_image(sample_linear(record["rect"].astype(float), core.K, scale, w, h))
    return [("ORIGINAL (nearest)", original), ("HD PACK today", pack), ("C  constructor", new)]


def number_lines(record: dict) -> list[tuple[str, tuple]]:
    n = record["numbers"]
    shape, fitted, bounds = n["shape"], n["fit"], core.BOUNDS
    lines = [(f"art {record['art']}  {record['name']}", TEXT), (f"drawing {record['drawing']}", TEXT), ("", TEXT)]
    if record["note"]:
        lines += [(f"NOTE: {record['note']}", NOTE), ("", TEXT)]
    for key, label in (("iou", "silhouette overlap"), ("outline_recall", "outline within 2 units"), ("contour_recall", "contour recall")):
        lines.append((f"{label}: {shape[key]:.2f}  (at least {bounds[key]})", GOOD if shape[key] >= bounds[key] else BAD))
    dx, dy = shape["shift"]
    lines.append((f"remaining shift: {dx:+.2f}, {dy:+.2f}  (at most {bounds['shift']})", GOOD if max(abs(dx), abs(dy)) <= bounds["shift"] else BAD))
    lines.append((f"fit: scale {fitted['sx']:.3f}, {fitted['sy']:.3f}; shift {fitted['tx']:+.2f}, {fitted['ty']:+.2f}", TEXT if fitted["within_bounds"] else BAD))
    if shape.get("opened_units"):
        lines.append((f"enclosed paper in the original: {shape['opened_units']} square units, {shape['opened_painted']:.0%} painted over (a pale part or a real opening? look)", TEXT))
    pockets = n["cut"].get("pockets")
    if pockets and (pockets["cleared"] or pockets["left"]):
        lines.append((f"key-coloured pockets: {pockets['cleared']} source px cleared, {pockets['left']} left", BAD if pockets["left"] else TEXT))
    colour = n["recolour"]
    lines.append((f"detail ratio {colour['detail_ratio']:.2f}{', capped' if colour['detail_capped'] else ''}{', flat emblem rule' if colour['flat'] else ''}", TEXT))
    if "despill" in n["cut"]:
        lines.append((f"edge pixels repainted by the despill: {n['cut']['despill']['pixels']}", TEXT))
    halo = n["cut"].get("halo_final")
    if halo:
        lines.append((f"edge halo dE: mean {halo['mean_de']:.2f}, p95 {halo['p95_de']:.1f}, max {halo['max_de']:.1f}; orphans {halo['orphans']}", TEXT))
    lines.append(("", TEXT))
    lines.append(("ALL GATES PASS" if not n["failures"] else "FAILED:", GOOD if not n["failures"] else BAD))
    lines += [(reason, BAD) for reason in n["failures"]]
    return lines


def wrapped(draw: ImageDraw.ImageDraw, text: str, used, width: float) -> list[str]:
    out, line = [], ""
    for word in text.split():
        longer = f"{line} {word}".strip()
        if line and draw.textlength(longer, font=used) > width:
            out.append(line)
            line = word
        else:
            line = longer
    return out + [line]


def headline(image: Image.Image, text: str) -> Image.Image:
    """The sheet's FIRST LINE: what the owner must decide ("DECIDE: ...") or that the sheet is reference only."""
    used = font(min(30, max(16, image.width / 70)))
    probe = ImageDraw.Draw(image)
    lines = wrapped(probe, text, used, image.width - 24)
    step = round(used.size * 1.4)
    out = Image.new("RGB", (image.width, image.height + step * len(lines) + 14), (20, 20, 22))
    draw = ImageDraw.Draw(out)
    for i, line in enumerate(lines):
        draw.text((12, 7 + i * step), line, fill=(255, 255, 255), font=used)
    out.paste(image, (0, step * len(lines) + 14))
    return out


def with_notes(image: Image.Image, notes=NOTES) -> Image.Image:
    used = font(min(24, max(14, image.width / 90)))
    probe = ImageDraw.Draw(image)
    lines = [part for note in notes for part in wrapped(probe, note, used, image.width - 24)]
    step = round(used.size * 1.4)
    out = Image.new("RGB", (image.width, image.height + step * len(lines) + 14), (20, 20, 22))
    out.paste(image, (0, 0))
    draw = ImageDraw.Draw(out)
    for i, line in enumerate(lines):
        draw.text((12, image.height + 7 + i * step), line, fill=NOTE, font=used)
    return out


def record_sheet(record: dict, scale: float, size: str, decide: str | None = None) -> Image.Image:
    made = cells(record, scale)
    w, h = made[0][1].size
    bar, gap = round(14 * scale), 8
    out = Image.new("RGB", (4 * w + 5 * gap, h + bar + 2 * gap), BACK)
    draw = ImageDraw.Draw(out)
    for i, (label, image) in enumerate(made):
        x = gap + i * (w + gap)
        draw.text((x + 4, gap), f"{label}  [{size}]", fill=TEXT, font=font(8.5 * scale))
        out.paste(image, (x, gap + bar))
    x, y, used = gap + 3 * (w + gap) + 6, gap + bar, font(7.6 * scale)
    draw.rectangle([x - 6, y, x - 6 + w, y + h], fill=(28, 28, 30))
    y += 8
    for text, colour in number_lines(record):
        for line in wrapped(draw, text, used, w - 16):
            draw.text((x, y), line, fill=colour, font=used)
            y += round(used.size * 1.35)
    return headline(with_notes(out, record_notes([record]) + NOTES), decide or REFERENCE_LINE)


def record_notes(records: list[dict]) -> tuple[str, ...]:
    """Per record its note and its context (in-game description and ingredients, or "context unavailable"): the sheet's context column."""
    lines = []
    for r in records:
        if r.get("note"):
            lines.append(f"NOTE art {r['art']}: {r['note']}")
        lines.append(f"CONTEXT art {r['art']}: {r.get('context') or schematic_context.UNAVAILABLE}")
    return tuple(lines)


def edge_spots(cutout: np.ndarray, plain: np.ndarray) -> list[tuple[str, int, int]]:
    """Places to enlarge (units, the crop's top-left): the outline's four extremes, then the places the despill changed most, apart from one another."""
    ys, xs = np.nonzero(core.box(cutout[..., 3], core.UW, core.UH) > 127)
    if not len(xs):
        return []

    def corner(x, y):
        return min(max(int(x) - CROP // 2, 0), core.UW - CROP), min(max(int(y) - CROP // 2, 0), core.UH - CROP)

    spots = [(f"{name} edge", *corner(xs[i], ys[i])) for name, i in (("left", xs.argmin()), ("right", xs.argmax()), ("top", ys.argmin()), ("bottom", ys.argmax()))]

    def seen(rgba):
        return rgba[..., :3] * (rgba[..., 3:] / 255.0)

    changed = core.box(np.abs(seen(cutout) - seen(plain)).sum(-1), core.UW, core.UH)
    density = ndi.uniform_filter(changed, CROP // 2, mode="constant")
    for _ in range(CHANGED_SPOTS):
        y, x = np.unravel_index(int(density.argmax()), density.shape)
        if density[y, x] <= 1e-6:
            break
        spots.append(("most despilled", *corner(x, y)))
        density[max(y - CROP, 0):y + CROP, max(x - CROP, 0):x + CROP] = 0
    return spots


def edge_sheet(record: dict, scale: float = 2.4, zoom: int = 4, decide: str | None = None) -> Image.Image:
    """Crops at whole-number zooms: original and result as the screen shows them (`zoom` x), and the cut-out on grey before and after the despill (master pixels)."""
    made = cells(record, scale)
    screen_side = round(CROP * scale)
    side = screen_side * zoom
    master_side = side // MASTER_ZOOM
    gap, bar = 8, 34

    def on_grey(rgba):
        alpha = rgba[..., 3:] / 255.0
        return rgba[..., :3] * alpha + 128 * (1 - alpha)

    greys = [to_image(on_grey(record["plain"])), to_image(on_grey(record["cutout"]))]
    columns = [f"ORIGINAL, screen {zoom}x", f"C  constructor, screen {zoom}x", f"cut-out before despill, master {MASTER_ZOOM}x", f"cut-out despilled, master {MASTER_ZOOM}x"]
    spots = edge_spots(record["cutout"], record["plain"])
    out = Image.new("RGB", (4 * side + 5 * gap, bar + len(spots) * (side + bar + gap)), BACK)
    draw = ImageDraw.Draw(out)
    for i, label in enumerate(columns):
        draw.text((gap + i * (side + gap), 6), label, fill=TEXT, font=font(20))
    for row, (name, x, y) in enumerate(spots):
        top = bar + row * (side + bar + gap)
        draw.text((gap, top + 6), f"art {record['art']}, {name}, at x {x} y {y} units; screen = {scale} px per unit, master = {core.K} px per unit", fill=NOTE, font=font(20))
        left, upper = round(x * scale), round(y * scale)
        screen = (left, upper, left + screen_side, upper + screen_side)
        centre_x, centre_y = (x + CROP / 2) * core.K, (y + CROP / 2) * core.K
        at_x = min(max(round(centre_x - master_side / 2), 0), core.MW - master_side)
        at_y = min(max(round(centre_y - master_side / 2), 0), core.MH - master_side)
        master = (at_x, at_y, at_x + master_side, at_y + master_side)
        parts = [made[0][1].crop(screen), made[2][1].crop(screen)] + [grey.crop(master) for grey in greys]
        for i, part in enumerate(parts):
            out.paste(part.resize((side, side), Image.NEAREST), (gap + i * (side + gap), top + bar))
    return headline(with_notes(out, record_notes([record]) + ("Look for key colour left on the edge and for art repainted by the despill (copper, leather, rust or red wood beside brass on a magenta ground).",)), decide or REFERENCE_LINE)


def row_labels(record: dict, changed: frozenset = frozenset()) -> list[str]:
    """The only labels a list row carries: what changed this round, and that a gate failed (a failing record must stay visible on the list)."""
    labels = [CHANGED_LABEL] if record["art"] in changed else []
    if record["numbers"]["failures"]:
        labels.append(FAILED_LABEL)
    return labels


def overview(results: list[dict], scale: float, size: str, changed: frozenset = frozenset()) -> Image.Image:
    w, h = round(core.UW * scale), round(core.UH * scale)
    bar, gap = 40, 8
    out = Image.new("RGB", (3 * w + 4 * gap, len(results) * (h + bar + gap) + gap), BACK)
    draw = ImageDraw.Draw(out)
    for row, record in enumerate(results):
        y = gap + row * (h + bar + gap)
        made = cells(record, scale)
        for i, (label, image) in enumerate(made):
            x = gap + i * (w + gap)
            draw.text((x + 4, y + 8), f"{label}: art {record['art']} [{size}]", fill=TEXT, font=font(20))
            out.paste(image, (x, y + bar))
        for i, label in enumerate(row_labels(record, changed)):
            draw.text((gap + 2 * (w + gap) + 4, y + bar + 4 + i * 28), label, fill=(200, 0, 0), font=font(24))
    return headline(with_notes(out, NOTES + (f"The notes, contexts and numbers of every record are in {NOTES_FILE} and metrics.json, not on this page.",)), LIST_LINE)


def region_lines(record: dict) -> list[str]:
    """The region table as text: per box the overlap, the ink left bare and the drawing outside the ink."""
    percent = lambda v: "none" if v is None else f"{v:.0%}"
    return [f"{i}. {r['name']}  x {r['box'][0]}-{r['box'][2]} y {r['box'][1]}-{r['box'][3]}:  overlap {percent(r['iou'])},  ink left bare {percent(r['missing'])},  drawing outside the ink {percent(r['outside'])}"
            for i, r in enumerate(record["numbers"]["regions"], 1)]


def region_sheet(record: dict, scale: float = 2.4, decide: str | None = None) -> Image.Image:
    """The numbered boxes on the original and on the result, the region table and the checklist to go through by eye."""
    made = cells(record, scale)
    w, h = made[0][1].size
    gap, bar = 8, 34
    lines = [("REGIONS (open paper of the original left out)", NOTE)] + [(line, TEXT) for line in region_lines(record)]
    lines += [("", TEXT), (REGION_CHECK, NOTE)] + [(f"[  ] {i}. {r['name']}", TEXT) for i, r in enumerate(record["numbers"]["regions"], 1)]
    used = font(20)
    probe = ImageDraw.Draw(made[0][1])
    rows = [(part, colour) for text, colour in lines for part in wrapped(probe, text, used, 2 * w)]
    out = Image.new("RGB", (2 * w + 3 * gap, h + bar + 2 * gap + 27 * len(rows) + 8), BACK)
    draw = ImageDraw.Draw(out)
    for column, (label, image) in enumerate((made[0], made[2])):
        x = gap + column * (w + gap)
        draw.text((x, 6), f"{label}: art {record['art']}", fill=TEXT, font=used)
        out.paste(image, (x, bar))
        for i, region in enumerate(record["numbers"]["regions"], 1):
            x0, y0, x1, y1 = (round(v * scale) for v in region["box"])
            draw.rectangle([x + x0, bar + y0, x + x1 - 1, bar + y1 - 1], outline=(200, 0, 0), width=2)
            draw.text((x + x0 + 5, bar + y0 + 2), str(i), fill=(200, 0, 0), font=used)
    for i, (text, colour) in enumerate(rows):
        draw.text((gap, bar + h + gap + 27 * i), text, fill=colour, font=used)
    return headline(out, decide or REFERENCE_LINE)


def _save(image: Image.Image, folder: Path, name: str) -> int:
    folder.mkdir(parents=True, exist_ok=True)
    image.save(folder / name)
    return 1


def write_record_sheets(record: dict, folder: Path, decide: str | None = None) -> int:
    """One record's sheets (both screen sizes and the edges); returns how many were written."""
    written = sum(_save(record_sheet(record, scale, size, decide), folder, f"{record['art']}-{size}.png") for scale, size in SCREENS)
    if record["numbers"].get("regions"):
        written += _save(region_sheet(record, decide=decide), folder, f"{record['art']}-regions.png")
    return written + _save(edge_sheet(record, decide=decide), folder, f"{record['art']}-edges-x4.png")


def write_overviews(results: list[dict], folder: Path, changed: frozenset = frozenset()) -> int:
    pages = [results[i:i + OVERVIEW_ROWS] for i in range(0, len(results), OVERVIEW_ROWS)]
    written = 0
    for scale, size in SCREENS:
        for number, rows in enumerate(pages, 1):
            name = f"overview-{size}.png" if len(pages) == 1 else f"overview-{size}-p{number:02d}.png"
            written += _save(overview(rows, scale, size, changed), folder, name)
    folder.mkdir(parents=True, exist_ok=True)
    (folder / NOTES_FILE).write_text("\n".join(record_notes(results)) + "\n", encoding="utf-8")
    return written
