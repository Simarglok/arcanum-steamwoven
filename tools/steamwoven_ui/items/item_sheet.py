"""ARC-UI-6177: the owner sheet of HD item pictures: ORIGINAL | NEW large, and both as the game draws them at 2560x1440, on the inventory's own cells. Run through `item_batch.py sheet`."""
from __future__ import annotations

from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

from tools.steamwoven_ui.items import item_core as core
from tools.steamwoven_ui.schematics import schematic_sheet

GAME = 2.4                              # px a unit at 2560x1440
CELL = 32                               # units of a cell of the item grids
MAX_ROWS = 10
BACK, INK, DIM, BAD = (58, 54, 50), (240, 236, 226), (190, 184, 172), (255, 150, 120)
HEADS = ("ORIGINAL, enlarged 4x", "NEW, full size", "AS IN GAME 2560x1440: ORIGINAL", "NEW")


def cells(local_root: Path, columns: int, rows: int, scale: float) -> Image.Image:
    """The ground of the item grids at `scale` px a unit: the kit's cell (`grid.inventory_cells`), or a plain black cell with its line when the kit is not there."""
    path = local_root / "masters" / "grid.inventory_cells.png"
    side = round(CELL * scale)
    if path.is_file():
        with Image.open(path) as image:
            cell = image.convert("RGB").resize((side, side), Image.LANCZOS if side < image.width else Image.BICUBIC)
    else:
        cell = Image.new("RGB", (side, side), (8, 8, 8))
        ImageDraw.Draw(cell).line([(side - 1, 0), (side - 1, side - 1), (0, side - 1)], fill=(60, 56, 50))
    out = Image.new("RGB", (columns * side, rows * side))
    for y in range(rows):
        for x in range(columns):
            out.paste(cell, (x * side, y * side))
    return out


def drawn(picture: np.ndarray, step: int, scale: float) -> Image.Image:
    """The picture as the viewer draws it: the original (one step a unit) by the nearest pixel, a master linear through its mipmaps like the kit (area average, then linear)."""
    if step == 1:
        h, w = round(picture.shape[0] * scale), round(picture.shape[1] * scale)
        return core.image(picture[((np.arange(h) + 0.5) * picture.shape[0] / h).astype(int)][:, ((np.arange(w) + 0.5) * picture.shape[1] / w).astype(int)])
    p = core.premultiplied(picture)
    while step / scale >= 2:
        p, step = p[:p.shape[0] // 2 * 2, :p.shape[1] // 2 * 2].reshape(p.shape[0] // 2, 2, p.shape[1] // 2, 2, 4).mean((1, 3)), step // 2
    h, w = round(p.shape[0] / step * scale), round(p.shape[1] / step * scale)
    yy, xx = ((np.arange(h) + 0.5) * p.shape[0] / h - 0.5, (np.arange(w) + 0.5) * p.shape[1] / w - 0.5)
    grid = np.meshgrid(yy, xx, indexing="ij")
    out = np.stack([ndi.map_coordinates(p[..., c], grid, order=1, mode="nearest") for c in range(4)], -1)
    return core.image(core.straight(out))


def on_cells(local_root: Path, picture: Image.Image, size: tuple[int, int], scale: float) -> Image.Image:
    """The picture centred in the cells it takes."""
    columns, rows = (max(-(-side // CELL), 1) for side in size)
    room = cells(local_root, columns, rows, scale)
    room.paste(picture, ((room.width - picture.width) // 2, (room.height - picture.height) // 2), picture)
    return room


def owner_sheet(items: list[dict], local_root: Path, decide: str) -> Image.Image:
    """`items`: name, original and master (float RGBA), failures, an optional note (one line: how the new one differs). At most `MAX_ROWS` rows; the first line says what the owner decides."""
    if not 1 <= len(items) <= MAX_ROWS:
        raise core.ItemPictureError(f"{len(items)} items: a sheet holds 1 to {MAX_ROWS}")
    rows = []
    for item in items:
        original, master = item["original"], item["master"]
        size = (original.shape[1], original.shape[0])
        if master.shape[:2] != (size[1] * core.K, size[0] * core.K):
            raise core.ItemPictureError(f"{item['name']}: the master is {master.shape[1]}x{master.shape[0]}, not {core.K} times {size[0]}x{size[1]}")
        big = core.image(original).resize((size[0] * core.K, size[1] * core.K), Image.NEAREST)
        rows.append((item, [on_cells(local_root, big, size, core.K), on_cells(local_root, core.image(master), size, core.K),
                            on_cells(local_root, drawn(original, 1, GAME), size, GAME), on_cells(local_root, drawn(master, core.K, GAME), size, GAME)]))
    font, small = schematic_sheet.font(22), schematic_sheet.font(17)
    gap, bar = 24, 34
    probe = ImageDraw.Draw(Image.new("RGB", (1, 1)))
    widths = [max(max(cell[n].width for _, cell in rows), round(probe.textlength(HEADS[n], font=small))) for n in range(4)]
    said = [item.get("note", "") for item, _ in rows]
    notes = [f"DID NOT PASS: {'; '.join(item['failures'])}" if item.get("failures") else "" for item, _ in rows]
    width = max(sum(widths) + 5 * gap, *(round(probe.textlength(text, font=font if text is decide else small)) + 2 * gap for text in (decide, *notes, *said)))
    height = bar * 2 + sum(max(c.height for c in cell) + bar + (26 if note else 0) + (26 if line else 0) + gap for (_, cell), note, line in zip(rows, notes, said))
    out = Image.new("RGB", (width, height), BACK)
    draw = ImageDraw.Draw(out)
    draw.text((gap, 6), decide, fill=INK, font=font)
    y, lefts = bar + 4, [gap + sum(widths[:n]) + n * gap for n in range(4)]
    for left, head in zip(lefts, HEADS):
        draw.text((left, y), head, fill=DIM, font=small)
    y += bar - 4
    for (item, cell), note, line in zip(rows, notes, said):
        draw.text((gap, y), item["name"], fill=INK, font=font)
        y += bar
        if note:
            draw.text((gap, y - 4), note, fill=BAD, font=small)
            y += 26
        for left, picture in zip(lefts, cell):
            out.paste(picture, (left, y))
        y += max(c.height for c in cell) + gap
        if line:
            draw.text((gap, y - gap + 4), line, fill=DIM, font=small)
            y += 26
    return out
