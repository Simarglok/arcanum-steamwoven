"""ARC-UI-6347: acceptance sheets of schematic records on the kit's own page, as `AreaSchematicWindowView` draws it (TRD "Schematic window layers in the viewer"): the paper, the record's ink
multiplied, the ruling subtracted, each sampled linearly. Up to three records in a column, the original at the left, the
new picture at the right, and below them an accepted drawing to compare the hand with. All labels are English."""
from __future__ import annotations

from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

from tools.steamwoven_ui.schematics import schematic_core as core, schematic_sheet as sheet

PAPER_BOX = (193, 6, 533, 381)           # units of the window: x, y, width, height of the paper and of the ruling
RECORD_AT = (240, 146)
SCALE = 2.19                             # px per unit: a little under a 2560x1440 screen (2.4), so that a row is under 1300 px
ROWS = 3
GAP, HEAD, FOOT = 6, 26, 8


def sample(layer: np.ndarray, box: tuple, area: tuple, scale: float) -> np.ndarray:
    """The part `area` (x, y, width, height in units) of a layer that fills `box`, at `scale` px per unit, linearly."""
    h, w = layer.shape[:2]
    ys = ((np.arange(round(area[3] * scale)) + 0.5) / scale + area[1] - box[1]) * h / box[3] - 0.5
    xs = ((np.arange(round(area[2] * scale)) + 0.5) / scale + area[0] - box[0]) * w / box[2] - 0.5
    at = np.meshgrid(ys, xs, indexing="ij")
    return np.stack([ndi.map_coordinates(layer[..., c].astype(float), at, order=1, mode="nearest") for c in range(layer.shape[2])], -1)


def on_page(ink: np.ndarray, paper: np.ndarray, grid: np.ndarray, area: tuple, scale: float) -> np.ndarray:
    """The page with the record's ink; `area` in units of the record's picture."""
    place = (RECORD_AT[0] + area[0], RECORD_AT[1] + area[1], area[2], area[3])
    page = sample(paper, PAPER_BOX, place, scale)[..., :3] * sample(ink, (*RECORD_AT, core.UW, core.UH), place, scale)[..., :3] / 255
    lines = sample(grid, PAPER_BOX, place, scale)
    return np.clip(page - lines[..., :3] * lines[..., 3:] / 255, 0, 255)


def row(label: str, picture: np.ndarray, ink: np.ndarray, paper: np.ndarray, grid: np.ndarray, area: tuple | None = None, what: str = "NEW") -> Image.Image:
    """Original and new side by side; `area` (units of the picture) makes it a close-up of the same width."""
    whole = (0, 0, core.UW, core.UH)
    area = area or whole
    scale = SCALE * core.UW / area[2]
    size = round(area[2] * scale), round(area[3] * scale)
    left = Image.fromarray(picture.astype(np.uint8)).crop((area[0], area[1], area[0] + area[2], area[1] + area[3])).resize(size, Image.NEAREST)
    right = sheet.to_image(on_page(ink, paper, grid, area, scale))
    out = Image.new("RGB", (2 * size[0] + GAP, HEAD + size[1] + FOOT), sheet.BACK)
    draw = ImageDraw.Draw(out)
    close = "" if area == whole else ", close-up"
    draw.text((4, 4), f"{label}{close} - ORIGINAL", fill=sheet.TEXT, font=sheet.font(15))
    draw.text((size[0] + GAP + 4, 4), f"{label}{close} - {what}, on the schematics page", fill=sheet.TEXT, font=sheet.font(15))
    out.paste(left, (0, HEAD))
    out.paste(right, (size[0] + GAP, HEAD))
    return out


def stack(rows: list[Image.Image]) -> Image.Image:
    out = Image.new("RGB", (max(r.width for r in rows), sum(r.height for r in rows)), sheet.BACK)
    y = 0
    for one in rows:
        out.paste(one, (0, y))
        y += one.height
    return out


def write(records: list[Image.Image], beside: list[Image.Image], out: Path) -> list[Path]:
    """`sheet-1.png` and on, `ROWS` records each and, where there is one, its accepted drawing below."""
    if len(beside) > -(-len(records) // ROWS):
        raise ValueError(f"{len(beside)} accepted drawings for {-(-len(records) // ROWS)} sheets: one a sheet")
    out.mkdir(parents=True, exist_ok=True)
    made = []
    for number, start in enumerate(range(0, len(records), ROWS)):
        made.append(out / f"sheet-{number + 1}.png")
        stack(records[start:start + ROWS] + beside[number:number + 1]).save(made[-1])
    return made
