"""ARC-UI-4480: the game's own pictures of what a schematic makes and of its ingredients (inventory, ground, paper-doll and schematic item art), read from the player's
installed game at run time only; candidates for the DETAIL ART of a record. Run through `schematic.py items`.

The way: schematic record -> product and ingredient bases (`schematic_context`) -> prototype file `proto/NNNNNN - *.pro` (number = base + 20) -> its item art ids -> the key of the
item art tables (as `AreaObjectArt.ResolveItemInventory` does) -> the ART file."""
from __future__ import annotations

import re
import struct
import sys
from pathlib import Path

UI_TOOLS = Path(__file__).resolve().parents[1]
PROTOTYPE_OFFSET = 20                    # a base's prototype number (docs/formats/schematics.md)
PLACES = {"inventory": "art/item/item_inven.mes", "ground": "art/item/item_ground.mes", "paper": "art/item/item_paper.mes", "schematic": "art/item/item_schematic.mes"}
# the one name of item_inven.mes that is not its file's in the installed game (number 4064); the client corrects the same one name (`AreaObjectArt.CorrectedItemFile`)
MISSPELLED = {"i_elixir_of_hypnotic_suggestion.art": "i_elixr_of_hypnotic_suggestion.ART"}
ITEM_CLASS = 6
ITEM_TYPES = range(5, 15)
# the prototype record up to the inventory art id: i = 32 bits, p = one byte, then 8 bytes when it is set, o = the same with 24 bytes, a = an array (StaticObjectLoader's field kinds)
COMMON = "i" + "p" + "iii" + "aaa" + "i" * 7 + "aaa" + "i" * 12 + "aa" + "ii" + "aa"
ITEM_HEAD = "i" + "o" + "iiiii"          # slots 36..42; 42 is the inventory art id
CURRENT_ART, INVENTORY_ART = 0, 42
MAX_ARRAY = 1 << 16
MAX_SIDE = 2048


class ItemError(Exception):
    pass


def prototype_arts(data: bytes) -> tuple[int, int]:
    """(current art id, inventory art id) of an item's v119 prototype record."""
    at = 0

    def take(count):
        nonlocal at
        if count < 0 or at + count > len(data):
            raise ItemError("the prototype record is cut short")
        at += count
        return data[at - count:at]

    word = lambda: struct.unpack("<I", take(4))[0]
    if word() != 119:
        raise ItemError("not a v119 prototype record")
    take(48)                                            # the parent's and its own id
    if word() not in ITEM_TYPES:
        raise ItemError("the prototype is not an item")
    take(16)                                            # four presence words: a prototype stores every field
    values = {}
    for slot, kind in enumerate(COMMON + ITEM_HEAD):
        if kind == "i":
            values[slot] = word()
        elif take(1) != b"\0":
            if kind == "a":
                width, count = word(), word()
                if width > 64 or count > MAX_ARRAY:
                    raise ItemError("an array of the prototype is out of range")
                take(4 + width * count)
                words = word()
                if words > MAX_ARRAY:
                    raise ItemError("an array of the prototype is out of range")
                take(4 * words)
            else:
                take(8 if kind == "p" else 24)
    return values[CURRENT_ART], values[INVENTORY_ART]


def art_key(aid: int) -> int | None:
    """The number of an item art id in the item art tables; None for an id of another class."""
    if aid >> 28 != ITEM_CLASS:
        return None
    kind, subtype, number, coverage = aid & 15, (aid >> 6) & 15, (aid >> 17) & 2047, (aid >> 14) & 7
    return number + 20 * (subtype + 50 * kind) + (20 * (5 * coverage + 10) if kind == 2 and coverage else 0)


def item_arts(base: int, prototypes: dict[int, bytes], tables: dict[str, dict[int, str]]) -> dict[str, tuple[str, int]]:
    """Place -> (ART file name, palette) of an item: the inventory id's number in every table; the ground also by the current art id."""
    data = prototypes.get(base + PROTOTYPE_OFFSET)
    if data is None:
        return {}
    current, inventory = prototype_arts(data)
    out = {}
    for place, table in tables.items():
        for aid in (current, inventory) if place == "ground" else (inventory, current):
            name = table.get(art_key(aid))
            if name and re.fullmatch(r"[^/\\:]+\.art", name, re.I):
                if name.lower() not in (known.lower() for known, _ in out.values()):      # one file may serve several places
                    out[place] = (name, (aid >> 4) & 3)
                break
    return out


def listing(records: dict[int, dict], art: int, prototypes: dict[int, bytes], tables: dict[str, dict[int, str]], named: tuple[int, ...] = ()) -> list[dict]:
    """The product first, then each ingredient alternative once: `role`, `base`, `name`, `arts` (or the `problem`). `named` bases stand for the record of a picture the
    installed game has no schematic for."""
    record = records.get(art)
    if named:
        record = {"product_ids": named, "product": [f"item {base}" for base in named], "part_ids": [], "parts": []}
    if record is None:
        raise ItemError(f"art {art}: no schematic record of the installed game names it (name its item with --item {art}=BASE)")
    wanted = [("product", b, n) for b, n in zip(record["product_ids"], record["product"])]
    for group, names in zip(record["part_ids"], record["parts"]):
        wanted += [("ingredient", b, n) for b, n in zip(group, names)]
    rows, seen = [], set()
    for role, base, name in wanted:
        if base in seen:
            continue
        seen.add(base)
        row = {"role": role, "base": base, "name": name, "arts": {}, "problem": None}
        try:
            row["arts"] = item_arts(base, prototypes, tables)
            if not row["arts"]:
                row["problem"] = f"no prototype {base + PROTOTYPE_OFFSET}" if base + PROTOTYPE_OFFSET not in prototypes else "no item art names it"
        except ItemError as error:
            row["problem"] = str(error)
        rows.append(row)
    return rows


def decode_art(data: bytes, palette: int, decode_rle):
    """The first frame of an ART file as an RGBA picture (index 0 is transparent)."""
    from PIL import Image
    if len(data) < 132:
        raise ItemError("the ART file is shorter than its header")
    words = struct.unpack_from("<33I", data, 0)
    groups, frames = 1 if words[0] & 1 else 8, words[8]
    if not 0 < frames <= 512:
        raise ItemError(f"the ART file has {frames} frames")
    used = [i for i, selector in enumerate(words[3:7]) if selector]
    if not used:
        raise ItemError("the ART file has no palette")
    colours = 132 + 1024 * (used.index(palette) if palette in used else 0)
    header = 132 + 1024 * len(used)
    payload = header + 28 * groups * frames
    if payload > len(data):
        raise ItemError("the ART file is cut short")
    width, height, size = struct.unpack_from("<3I", data, header)
    if not (0 < width <= MAX_SIDE and 0 < height <= MAX_SIDE) or payload + size > len(data):
        raise ItemError(f"the first frame is {width}x{height}, {size} bytes")
    pixels = data[payload:payload + size]
    if size != width * height:
        pixels = decode_rle(pixels, width * height, "item art")
    table = b"".join(bytes((data[colours + 4 * i + 2], data[colours + 4 * i + 1], data[colours + 4 * i], 255 if i else 0)) for i in range(256))
    return Image.frombytes("RGBA", (width, height), b"".join(table[4 * p:4 * p + 4] for p in pixels))


def corrected(table: dict, held) -> dict:
    """The name table with the misspelled name replaced where no content source holds it (`held(file)`) and one holds the real file."""
    return {number: MISSPELLED[file.lower()] if file.lower() in MISSPELLED and not held(file) and held(MISSPELLED[file.lower()]) else file for number, file in table.items()}


class Game:
    """The installed game's records, prototypes and item art, read on demand."""

    def __init__(self, folder: Path):
        sys.path.insert(0, str(UI_TOOLS.parent / "hd_font"))
        try:
            import artfont
        finally:
            sys.path.pop(0)
        from tools.steamwoven_ui.schematics import schematic_context
        self._artfont = artfont
        self.records = schematic_context.load(folder)
        if not self.records:
            raise ItemError(f"{folder}: the schematic table of the installed game cannot be read")
        self._content = artfont.Content(artfont.discover_sources(folder))
        self.tables = {}
        for place, name in PLACES.items():
            found = self._content.find(name)
            self.tables[place] = corrected(artfont.parse_mes(found[0]) if found else {}, lambda file: self._content.find("art/item/" + file) is not None)
        self._files = {}
        data = next((p for p in folder.iterdir() if p.name.lower() == "data" and p.is_dir()), None)
        for path in sorted((data / "proto").glob("*.pro")) if data is not None else []:      # the installed prototypes are loose files
            match = re.fullmatch(r"(\d{6}) - .*", path.stem)
            if match:
                self._files.setdefault(int(match[1]), path)

    def listing(self, art: int, named: tuple[int, ...] = ()) -> list[dict]:
        record = self.records.get(art, {"product_ids": [], "part_ids": []})
        numbers = {base + PROTOTYPE_OFFSET for base in named} | {b + PROTOTYPE_OFFSET for group in (record["product_ids"], *record["part_ids"]) for b in group}
        return listing(self.records, art, {n: self._files[n].read_bytes() for n in numbers if n in self._files}, self.tables, named)

    def picture(self, name: str, palette: int):
        found = self._content.find("art/item/" + name)
        if found is None:
            raise ItemError(f"art/item/{name} is in no content source")
        return decode_art(found[0], palette, self._artfont.decode_rle)


def sheet(game: Game, art: int, original, rows: list[dict]):
    """The schematic original and every item picture beside it, 4x nearest, labelled in English."""
    from PIL import Image, ImageDraw
    from tools.steamwoven_ui.schematics import schematic_sheet
    font = schematic_sheet.font(18)
    cells = [(f"SCHEMATIC art {art}", original.convert("RGBA").resize((original.width * 4, original.height * 4), Image.NEAREST))]
    for row in rows:
        for place, (name, palette) in row["arts"].items():
            try:
                picture = game.picture(name, palette)
            except (ItemError, ValueError) as error:
                print(f"    {name}: {error}")
                continue
            cells.append((f"{row['role'].upper()} {row['base']}, {place}: {name}", picture.resize((picture.width * 4, picture.height * 4), Image.NEAREST)))
    gap, bar, limit = 12, 28, max(2400, cells[0][1].width + 24)
    probe = ImageDraw.Draw(cells[0][1])
    places, x, y, tall = [], gap, gap, 0
    for label, picture in cells:
        wide = max(picture.width, round(probe.textlength(label, font=font)))
        if x > gap and x + wide + gap > limit:
            x, y, tall = gap, y + tall + bar + gap, 0
        places.append((x, y))
        x, tall = x + wide + gap, max(tall, picture.height)
    out = Image.new("RGB", (limit, y + tall + bar + gap), (128, 128, 128))
    draw = ImageDraw.Draw(out)
    for (label, picture), (x, y) in zip(cells, places):
        draw.text((x, y + 2), label, fill=(255, 255, 255), font=font)
        out.paste(picture, (x, y + bar), picture)
    return schematic_sheet.headline(out, schematic_sheet.REFERENCE_LINE)


def save_pictures(game: Game, rows: list[dict], folder: Path) -> list[str]:
    """Every item picture at 1x and 4x nearest: `item-<role>-<base>-<place>-<1x|4x>.png`."""
    from PIL import Image
    saved = []
    for row in rows:
        for place, (name, palette) in row["arts"].items():
            try:
                picture = game.picture(name, palette)
            except (ItemError, ValueError) as error:
                print(f"    {name}: {error}")
                continue
            for zoom in (1, 4):
                file = f"item-{row['role']}-{row['base']}-{place}-{zoom}x.png"
                picture.resize((picture.width * zoom, picture.height * zoom), Image.NEAREST).save(folder / file)
                saved.append(file)
    return saved


def describe(rows: list[dict]) -> list[str]:
    return [f"{row['role']} {row['base']} {row['name']}: " + (", ".join(f"{place} {name}" for place, (name, _) in row["arts"].items()) or row["problem"]) for row in rows]
