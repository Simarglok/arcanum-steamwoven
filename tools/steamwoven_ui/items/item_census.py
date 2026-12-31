"""ARC-RES-6176: the census of the HD item pictures (docs/ui/item-pictures.md): one row per number of `item_inven.mes` and `item_paper.mes`, the drawing groups and
their contact sheets, read from the player's installed game at run time only. Nothing of the pictures themselves goes into git: numbers, file names and item names may.

    python3 -B tools/steamwoven_ui/items/item_census.py table  --game DIR --out docs/ui/item-pictures.tsv     # writes the table (deterministic)
    python3 -B tools/steamwoven_ui/items/item_census.py check  --game DIR                                    # the tracked table is what the game gives
    python3 -B tools/steamwoven_ui/items/item_census.py lists  --out DIR                                     # one issue list per group, from the tracked table
    python3 -B tools/steamwoven_ui/items/item_census.py sheets --game DIR --out DIR [--group G]             # 4x contact sheets of the groups"""
from __future__ import annotations

import argparse
import re
import struct
import sys
from collections import Counter
from pathlib import Path

UI_TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.items import item_sources as sources  # noqa: E402
from tools.steamwoven_ui.schematics import schematic_items as items  # noqa: E402

TABLE = UI_TOOLS.parents[1] / "docs/ui/item-pictures.tsv"
COLUMNS = ("number", "set", "file", "kind", "group", "make", "master", "width", "height", "palettes", "palettes_used", "size", "wearer", "partners", "items", "reach", "reason")
SETS = ("inventory", "paper")
BROKEN = 10000                       # numbers from here on name the pictures of broken items; no code asks for them (0x4EC290 leaves the destroyed bit out)
QUANTITY_ICONS = (1000, 1001, 1002, 1003, 3000)          # the worn numbers the quantity pane draws (0x551210): ammunition kinds and gold
SAME_MASK, SAME_LIGHT = 0.995, 0.80                      # a recolour: the same outline and the same light and shade
RULES = UI_TOOLS / "item_rules.tsv"                          # which sizes a rule makes from which (measured by `item_batch.py sizes`, then looked at), and what looks like a recolour but is drawn
ARMOUR_FLAGS = 59                                        # 1, 2, 4 small, medium, large; 8 men only, 16 women only
MOST_ITEMS = 6

RING_FILLED, RING_EMPTY = 7000, 7001                     # the client swaps a key ring's inventory picture as soon as it holds a key (0x466BD0); no prototype names the filled one

EMBLEMS = range(2805, 2821)                              # the college amulets share a rim and differ by the sign on it: each is a drawing of its own

KIND_RANGES = ((20, "thrown"), (40, "dagger"), (60, "sword"), (80, "axe"), (100, "mace"), (120, "pistol"), (140, "sword-2h"), (160, "bow"), (200, "rifle"), (260, "staff"),
               (1000, "ammunition"), (2020, "jacket"), (2040, "armour-leather"), (2060, "armour-chain"), (2080, "armour-plate"), (2100, "robe"), (2120, "armour-plate"),
               (2140, "clothes-barbarian"), (2160, "suit"), (2300, "shield"), (2400, "helmet"), (2500, "gloves"), (2600, "boots"), (2700, "ring"), (2800, "amulet"), (3000, "gold"),
               (4000, "medicine"), (5000, "scroll"), (6000, "key"), (8000, "book"), (9000, "curio"), (BROKEN, "broken"))
KIND_NUMBERS = {
    "undershirt": (2022, 2025, 2028, 2031, 2034, 2037), "dress": (2164, 2165, 2166, 2167),
    "potion": (*range(4000, 4004), *range(4079, 4088)), "herb": (4005, 4012, 4013, 4014, 4015, 4017, 4028, 4035, 4067),
    "food": (4031, 4051, 4068, 4069, 4071, 4073, 4074, 4075, 4076, 4088, 9145, 9146),
    "chemical": (4020, 4023, 4024, 4025, 4027, 4030, 4041, 4043, 4046, 9041, 9043, 9093, *range(9098, 9104), 9111, 9114, 9115, 9116, 9170, 9185),
    "paper": (8006, 8007, 8008, 8009, 9001, 9003, 9011, 9079, 9080, 9094, 9156), "book": (9026, *range(9159, 9167)),
    "explosive": (9025, 9040, *range(9118, 9122), *range(9136, 9145), 9184), "trap": (9005, 9015, 9018, 9019, 9042, 9069, 9070, 9122),
    "device": (9000, 9010, 9014, 9022, 9036, 9037, 9049, 9050, 9052, 9056, 9066, 9096, 9113, 9134, 9135, 9175, 9192),
    "machine-part": (*range(9006, 9010), 9012, 9013, 9020, 9027, *range(9029, 9033), 9035, 9038, 9039, *range(9044, 9049), 9051, 9055, 9060, 9092, 9104, *range(9106, 9110), 9112, 9117,
                     9147, 9148),
    "material": (9028, 9053, 9054, *range(9057, 9060), *range(9061, 9066), 9105, 9169, 9186, 9071, 9072),
    "gem": (9075, 9082, *range(9083, 9087), 9125, 9130, 9131, *range(9149, 9153), *range(9178, 9184), 9187, 9188)}
NUMBER_KIND = {number: kind for kind, numbers in KIND_NUMBERS.items() for number in numbers}


def kind_of(number: int) -> str:
    return NUMBER_KIND.get(number) or next(kind for start, kind in reversed(KIND_RANGES) if number >= start)


class Picture:
    """The first frame of an ART file as palette numbers, with the colour tables of the palettes it holds."""

    def __init__(self, data: bytes, decode_rle):
        if len(data) < 132:
            raise items.ItemError("the ART file is shorter than its header")
        words = struct.unpack_from("<33I", data)
        self.palettes = [i for i, selector in enumerate(words[3:7]) if selector]
        groups, frames = 1 if words[0] & 1 else 8, words[8]
        header = 132 + 1024 * len(self.palettes)
        payload = header + 28 * groups * frames
        if not self.palettes or not 0 < frames <= 512 or payload > len(data):
            raise items.ItemError("the ART file is cut short")
        self.width, self.height, size = struct.unpack_from("<3I", data, header)
        if not (0 < self.width <= items.MAX_SIDE and 0 < self.height <= items.MAX_SIDE) or payload + size > len(data):
            raise items.ItemError(f"the first frame is {self.width}x{self.height}, {size} bytes")
        pixels = data[payload:payload + size]
        self.pixels = pixels if size == self.width * self.height else decode_rle(pixels, self.width * self.height, "item art")
        self._tables = {p: data[132 + 1024 * i:132 + 1024 * (i + 1)] for i, p in enumerate(self.palettes)}

    def colours(self) -> bytes:
        """The picture in its first palette, 3 bytes a pixel after one of coverage; equal bytes are the same picture."""
        table = self._tables[self.palettes[0]]
        cells = [b"\0\0\0\0"] + [b"\1" + table[4 * i:4 * i + 3] for i in range(1, 256)]
        return b"".join(cells[p] for p in self.pixels)

    def light(self) -> list[float]:
        table = self._tables[self.palettes[0]]
        level = [0.114 * table[4 * i] + 0.587 * table[4 * i + 1] + 0.299 * table[4 * i + 2] for i in range(256)]
        return [level[p] for p in self.pixels]


def overlap(a: Picture, b: Picture) -> float:
    """The shared part of two outlines, the second stretched to the size of the first."""
    both = either = 0
    columns = [(2 * x + 1) * b.width // (2 * a.width) for x in range(a.width)]
    for y in range(a.height):
        row, start = a.pixels[y * a.width:(y + 1) * a.width], (2 * y + 1) * b.height // (2 * a.height) * b.width
        for x, p in enumerate(row):
            q = b.pixels[start + columns[x]]
            both += bool(p and q)
            either += bool(p or q)
    return both / either if either else 0.0


def same_light(a: Picture, b: Picture) -> float:
    """The correlation of light and shade of two pictures of one size, where both are covered."""
    pairs = [(x, y) for x, y, p, q in zip(a.light(), b.light(), a.pixels, b.pixels) if p and q]
    if not pairs:
        return 0.0
    ma, mb = sum(x for x, _ in pairs) / len(pairs), sum(y for _, y in pairs) / len(pairs)
    ab, aa, bb = sum((x - ma) * (y - mb) for x, y in pairs), sum((x - ma) ** 2 for x, _ in pairs), sum((y - mb) ** 2 for _, y in pairs)
    return ab / (aa * bb) ** 0.5 if aa and bb else 0.0


def family(file: str) -> str | None:
    """`I_BlackSuit_M.ART` -> `i_blacksuit`: the name one garment's sizes share."""
    match = re.fullmatch(r"(.+)_[sml]\.art", file, re.I)
    return match[1].lower() if match else None


def read_rules(text: str) -> tuple[set[tuple[str, str]], set[str]]:
    """((from, file) of every size a rule makes, the files that are drawn although they look like a recolour), in lower case."""
    sizes, drawn = set(), set()
    for number, line in enumerate(text.splitlines()[1:], 2):
        cells = line.lower().split("\t")
        if len(cells) != 6 or cells[0] not in ("size", "draw"):
            raise items.ItemError(f"{RULES.name}:{number}: not a rule")
        if cells[1] in drawn or cells[0] == "draw" and any(cells[1] == file for _, file in sizes) or (cells[2], cells[1]) in sizes:
            raise items.ItemError(f"{RULES.name}:{number}: {cells[1]} has a rule already")
        if cells[0] == "size":
            sizes.add((cells[2], cells[1]))
        else:
            drawn.add(cells[1])
    return sizes, drawn


def check_rules(rules: tuple[set[tuple[str, str]], set[str]], files: set[str]) -> None:
    """A rule for a file no table names would do nothing and say nothing: refused."""
    if unknown := sorted(({file for pair in rules[0] for file in pair} | rules[1]) - files):
        raise items.ItemError(f"{RULES.name}: no table names {', '.join(unknown)}")


def relate(rows: list[dict], pictures: dict[str, Picture], rules: tuple[set[tuple[str, str]], set[str]]) -> None:
    """Fills `make` and `master` of the rows that need a picture (`make` is `draw`); a master stands before its followers: the larger picture, then the smaller number."""
    sizes, drawn = rules
    placed: list[dict] = []
    first: dict[bytes, dict] = {}
    todo = sorted((r for r in rows if r["make"] == "draw"), key=lambda r: (r["reach"] != "yes", r["set"] != "inventory", -(r["width"] * r["height"]), r["number"]))
    for row in todo:
        picture = pictures[row["file"].lower()]
        key = struct.pack("<2I", picture.width, picture.height) + picture.colours()
        if key in first:
            row["make"], row["master"] = "same", name_of(first[key])
            continue
        first[key] = row
        file = row["file"].lower()
        for other in placed:
            if other["set"] != row["set"] or other["kind"] != row["kind"] or file in drawn:
                continue
            that = pictures[other["file"].lower()]
            if (other["file"].lower(), file) in sizes:
                row["make"], row["master"] = "size", name_of(other)
                break
            if ((that.width, that.height) == (picture.width, picture.height) and row["number"] not in EMBLEMS
                    and overlap(picture, that) >= SAME_MASK and same_light(picture, that) >= SAME_LIGHT):
                row["make"], row["master"] = "recolour", name_of(other)
                break
        placed.append(row)


def name_of(row: dict) -> str:
    return f"{row['set']}:{row['number']}"


def reach_of(users: list[tuple[str, str]]) -> tuple[str, str]:
    """The best answer of a picture's users, each `(reach, reason)`."""
    for answer in ("yes", "unsure"):
        for reach, reason in users:
            if reach == answer:
                return reach, reason
    return "no-user", "only items that nothing gives use it" if users else "no prototype and no placed item uses it"


def build_rows(tables: dict[str, dict[int, str]], found: "sources.Sources", names: dict[int, str], pictures: dict[str, Picture], problems: dict[str, str],
               rules: tuple[set[tuple[str, str]], set[str]] | None = None) -> list[dict]:
    """The rows without groups, sorted by set and number."""
    users: dict[tuple[str, int], list[dict]] = {}

    def use(place: str, aid: int, prototype: int, reach: tuple[str, str], text: str) -> None:
        number = items.art_key(aid)
        if number is not None:
            users.setdefault((place, number), []).append({"prototype": prototype, "palette": aid >> 4 & 3, "reach": reach, "name": text, "record": found.prototypes[prototype]})

    for prototype, record in sorted(found.prototypes.items()):
        if record.type not in sources.ITEMS:
            continue
        label, reach = names.get(prototype - sources.PROTOTYPE_OFFSET, "?"), found.reach(prototype)
        for place, slot in (("inventory", sources.INVENTORY_ART), ("paper", sources.WORN_ART)):
            if place == "inventory" or record.type in (5, 7):
                use(place, record.values.get(slot, 0), prototype, reach, label)
    for (prototype, slot, aid), description in sorted(found.arts.items(), key=lambda pair: pair[0]):
        use("inventory" if slot == sources.INVENTORY_ART else "paper", aid, prototype, ("yes", "on a map (a placed item with its own picture)"),
            names.get(description, "?") + " (placed)")
    if ring := [u for u in users.get(("inventory", RING_EMPTY), []) if u["reach"][0] != "no-user"]:
        users.setdefault(("inventory", RING_FILLED), []).extend(
            {**u, "reach": (u["reach"][0], f"the picture of {RING_EMPTY}'s key ring while it holds a key (0x466BD0)")} for u in ring)

    rows = []
    for place in SETS:
        for number, file in sorted(tables[place].items()):
            mine = users.get((place, number), [])
            picture = pictures.get(file.lower())
            reach, reason = reach_of([u["reach"] for u in mine])
            if place == "paper" and number in QUANTITY_ICONS:
                reach, reason = "yes", "the icon of the quantity pane (0x551210)"
            elif number >= BROKEN:
                reach, reason = "no-user", "a broken item's picture; no code asks for these numbers (0x4EC290)"
            if picture is None:
                reason += f"; {problems.get(file.lower(), 'the file is missing')}"
            met = [u for u in mine if u["reach"][0] == reach]
            palettes = sorted({u["palette"] for u in met} or ({0} if reach != "no-user" else set()))
            if picture:                                              # a palette the file lacks draws the first one it holds
                palettes = sorted({p if p in picture.palettes else picture.palettes[0] for p in palettes})
            flags = {u["record"].values.get(ARMOUR_FLAGS, 0) for u in mine if u["record"].type == 7}
            wear = bool(re.search(r"_[SML]\.art$", file, re.I)) or kind_of(number) == "dress"
            partners = [f"{other}:{tables[other][number]}" for other in ("inventory", "paper", "ground", "schematic") if other != place and number in tables.get(other, {})]
            labels = list(dict.fromkeys(f"{u['prototype']} {u['name']}" for u in sorted(mine, key=lambda u: (u["reach"][0] != "yes", u["prototype"]))))
            rows.append({
                "number": number, "set": place, "file": file, "kind": kind_of(number), "group": "-", "make": "none" if reach == "no-user" or picture is None else "draw", "master": "-",
                "width": picture.width if picture else "-", "height": picture.height if picture else "-", "palettes": picture.palettes if picture else [], "palettes_used": palettes,
                "size": "".join(letter for bit, letter in ((1, "S"), (2, "M"), (4, "L")) if any(f & bit for f in flags)) or (family(file) and file[-5].upper()) if wear else "-",
                "wearer": ("female" if all(f & 16 for f in flags) else "male" if all(f & 8 for f in flags) else "any") if flags else "-",
                "partners": partners, "items": labels[:MOST_ITEMS] + ([f"+{len(labels) - MOST_ITEMS}"] if len(labels) > MOST_ITEMS else []), "reach": reach, "reason": reason})
    if rules is None:
        rules = read_rules(RULES.read_text(encoding="utf-8"))
        check_rules(rules, {row["file"].lower() for row in rows})
    relate(rows, pictures, rules)
    by_name = {name_of(r): r for r in rows}
    for row in rows:                                                 # a colour only a twin's items use still has to be made: once, at the master
        if row["make"] == "same":
            master = by_name[row["master"]]
            if master["file"].lower() == row["file"].lower():
                master["palettes_used"] = sorted({*master["palettes_used"], *row["palettes_used"]})
    return rows


def load(folder: Path):
    """(tables, sources, description names, pictures, problems) of the installed game."""
    sys.path.insert(0, str(UI_TOOLS.parent / "hd_font"))
    try:
        import artfont
    finally:
        sys.path.pop(0)
    content = artfont.Content(artfont.discover_sources(folder))

    def read(name: str) -> bytes:
        got = content.find(name)
        if got is None:
            raise items.ItemError(f"{name} is in no content source of {folder}")
        return got[0]

    table = lambda name: artfont.parse_mes(read(name))
    protos = next((folder / n / "proto" for n in ("data", "Data") if (folder / n / "proto").is_dir()), None)
    if protos is None:
        raise items.ItemError(f"{folder}: no data/proto folder")
    prototypes = {int(p.name[:6]): sources.read_record(p.read_bytes(), prototype=True) for p in sorted(protos.glob("*.pro")) if re.match(r"\d{6} - ", p.name)}
    found = sources.Sources(prototypes)
    paths = {name for source in content.sources if source.kind == "dat" for name in content._index(source)}
    for source in content.sources:                                   # loose files of the module folder and data/ lie over the archives
        if source.kind == "dir" and source.path != folder.resolve():
            paths |= {p.relative_to(source.path).as_posix().lower() for p in source.path.rglob("*") if p.suffix.lower() in (".mob", ".sec", ".scr", ".dlg") and p.is_file()}
    scripts = {}
    for path in sorted(paths):
        if match := re.fullmatch(r"scr/(\d+)[^/]*\.scr", path):
            scripts[int(match[1])] = sources.read_script(read(path))
        elif path.endswith(".dlg"):
            found.dialog_names |= sources.dialog_gives(read(path))
        elif match := re.fullmatch(r"maps/([^/]+)/[^/]+\.(mob|sec)", path):
            data = read(path)
            objects, own = ([sources.read_record(data)], set()) if match[2] == "mob" else sources.read_sector(data)
            if match[1] not in sources.TEST_MAPS:
                found.attached |= own
            for record in objects:
                found.place(match[1], record)
    found.finish(table("rules/invensource.mes"), scripts, table("rules/schematic.mes"), table("rules/backgrnd.mes"), read(sources.ENCOUNTERS).decode("latin-1"))
    tables = {place: items.corrected(table(name), lambda file: content.find("art/item/" + file) is not None) for place, name in items.PLACES.items()}
    pictures, problems = {}, {}
    for file in sorted({f.lower() for place in SETS for f in tables[place].values()}):
        try:
            if not re.fullmatch(r"[^/\\:]+\.art", file):
                raise items.ItemError("not a plain ART file name")
            got = content.find("art/item/" + file)
            if got is None:
                raise items.ItemError("the file is missing")
            pictures[file] = Picture(got[0], artfont.decode_rle)
        except (items.ItemError, ValueError) as error:
            problems[file] = str(error)
    names = table("mes/description.mes")
    if content.find("mes/gamedesc.mes"):                            # the module's own names, of the items it places
        names = {**table("mes/gamedesc.mes"), **names}
    return tables, found, names, pictures, problems


# the groups in the order of work: (slug, title, kinds, moderation refusals to expect); a group over LARGEST pictures is cut into even parts between items
LARGEST = 30
GROUPS = (
    ("potions-food", "potions, herbs and food", ("potion", "herb", "food"), "the poison bottles and the wine and brandy labels"),
    ("money-papers", "money, ammunition, papers and books", ("gold", "ammunition", "paper", "book", "scroll"), "the ammunition (bullets, charges)"),
    ("medicines", "medicines and tonics", ("medicine",), "the poisons, venom and hallucinite by name"),
    ("machine-parts", "machine and gun parts", ("machine-part",), "the gun parts (chassis, chambers)"),
    ("daggers", "daggers and thrown weapons", ("dagger", "thrown"), "blades: seldom, when named as an item on a table"),
    ("jackets", "jackets and undershirts", ("jacket", "undershirt"), "-"),
    ("gems", "gems, ores and essences", ("gem",), "-"),
    ("chemicals", "chemicals", ("chemical",), "black powder, nitroglycerin, saltpeter, fertilizer and acids by name: describe the vessel only"),
    ("rings-amulets", "rings and amulets", ("ring", "amulet"), "the necromantic signs with a skull"),
    ("materials-traps", "materials and traps", ("material", "trap"), "the traps"),
    ("leather", "leather armour", ("armour-leather",), "-"),
    ("robes-dresses", "robes, dresses and barbarian clothes", ("robe", "dress", "clothes-barbarian"), "the barbarian clothes and dresses, if a body is drawn: the garment lies empty"),
    ("swords", "one-handed swords", ("sword",), "blades: seldom"),
    ("bows", "bows", ("bow",), "seldom"),
    ("chain", "chain mail", ("armour-chain",), "-"),
    ("maces", "maces and hammers", ("mace",), "-"),
    ("axes", "axes", ("axe",), "blades: seldom"),
    ("helmets-boots", "helmets, hats, glasses and boots", ("helmet", "boots"), "-"),
    ("shields-gloves", "shields and gloves", ("shield", "gloves"), "-"),
    ("plate", "plate armour", ("armour-plate",), "-"),
    ("devices", "devices and keys", ("device", "key"), "the lockpicks by name"),
    ("swords-2h", "two-handed swords", ("sword-2h",), "blades: seldom"),
    ("staffs", "staffs", ("staff",), "-"),
    ("suits", "gentlemen's suits", ("suit",), "-"),
    ("pistols", "pistols", ("pistol",), "firearms: likely; set aside at once for another service"),
    ("rifles", "rifles and heavy guns", ("rifle",), "firearms: likely; set aside at once for another service"),
    ("curios", "quest items and curios", ("curio",), "the eyeballs, skulls and the carcass"),
    ("explosives", "grenades and explosives", ("explosive",), "explosives: likely, by name and by look; set aside at once for another service"))


def cluster(rows: list[dict]) -> list[list[dict]]:
    """Rows that must stay together (one item in both sets, a garment's sizes, a master and what is made from it), ordered by the smallest number."""
    parent: dict[str, str] = {}

    def root(key: str) -> str:
        while parent.setdefault(key, key) != key:
            key = parent[key]
        return key

    for row in rows:
        ties = [f"n{row['number']}"] + ([f"f{family(row['file'])}"] if family(row["file"]) else []) + ([f"n{row['master'].split(':')[1]}"] if row["make"] in ("size", "recolour") else [])
        for tie in ties[1:]:
            parent[root(tie)] = root(ties[0])
    found: dict[str, list[dict]] = {}
    for row in sorted(rows, key=lambda r: (r["number"], r["set"])):
        found.setdefault(root(f"n{row['number']}"), []).append(row)
    return list(found.values())


def assign_groups(rows: list[dict]) -> None:
    by_name = {name_of(r): r for r in rows}
    for slug, _, kinds, _ in GROUPS:
        clusters = [c for kind in kinds for c in cluster([r for r in rows if r["kind"] == kind and r["make"] in ("draw", "size", "recolour")])]
        total = sum(map(len, clusters))
        parts = max(1, -(-total // LARGEST))
        part = taken = 0
        for rowset in clusters:
            if part + 1 < parts and taken + len(rowset) / 2 > total * (part + 1) / parts:
                part += 1
            taken += len(rowset)
            for row in rowset:
                row["group"] = f"{slug}-{part + 1}" if parts > 1 else slug
    for row in rows:
        if row["make"] == "same":
            row["group"] = by_name[row["master"]]["group"]


def cell(value) -> str:
    text = ",".join(map(str, value)) if isinstance(value, list) else str(value)
    return re.sub(r"[\t\r\n]+", " ", text) or "-"


def write_table(rows: list[dict]) -> str:
    lines = ["\t".join(COLUMNS)]
    for row in rows:
        lines.append("\t".join("; ".join(cell(v) for v in row[c]) or "-" if c == "items" else cell(row[c]) for c in COLUMNS))
    return "\n".join(lines) + "\n"


def read_table(text: str) -> list[dict]:
    header, *lines = text.splitlines()
    columns = header.split("\t")
    if columns[:len(COLUMNS)] != list(COLUMNS):
        raise items.ItemError("the table's header is not the census header")
    rows = []
    for line in lines:
        row = dict(zip(columns, line.split("\t"), strict=True))
        row["number"] = int(row["number"])
        rows.append(row)
    return rows


def group_names(rows: list[dict]) -> list[str]:
    """The groups in the order of work."""
    held = {r["group"] for r in rows} - {"-"}
    return [name for slug, *_ in GROUPS for name in sorted(n for n in held if re.fullmatch(re.escape(slug) + r"(-\d+)?", n))]


def recolours(row: dict) -> int:
    return max(0, len(row["palettes_used"].split(",")) - 1)


def summary(rows: list[dict]) -> list[str]:
    """The numbers of the page, from the table's text rows."""
    out = []
    for place in SETS:
        mine = [r for r in rows if r["set"] == place]
        made, reach = Counter(r["make"] for r in mine), Counter(r["reach"] for r in mine)
        colours = sum(recolours(r) for r in mine if r["make"] in ("draw", "size", "recolour"))
        out.append(f"{place}: {len(mine)} numbers; " + ", ".join(f"{k} {made[k]}" for k in ("draw", "recolour", "size", "same", "none")) + f"; palette colours {colours}; "
                   + ", ".join(f"{k} {reach[k]}" for k in ("yes", "unsure", "no-user")))
    for name in group_names(rows):
        mine = Counter(r["make"] for r in rows if r["group"] == name)
        colours = sum(recolours(r) for r in rows if r["group"] == name and r["make"] != "same")
        out.append(f"{name}: {mine['draw'] + mine['recolour'] + mine['size']} pictures = draw {mine['draw']}, recolour {mine['recolour']}, size {mine['size']}; palette colours {colours}; same {mine['same']}")
    return out


def group_list(rows: list[dict], name: str) -> str:
    """The list of one group for its issue."""
    lines = ["| Number | Set | File | Pixels | Make | Palettes | Items |", "| ---: | --- | --- | --- | --- | --- | --- |"]
    for row in sorted((r for r in rows if r["group"] == name and r["make"] != "same"), key=lambda r: (r["number"], r["set"])):
        make = row["make"] if row["master"] == "-" else f"{row['make']} of {row['master']}"
        lines.append(f"| {row['number']} | {row['set']} | `{row['file']}` | {row['width']} x {row['height']} | {make}{', unsure' if row['reach'] == 'unsure' else ''} | {row['palettes_used']} | {row['items']} |")
    return "\n".join(lines) + "\n"


SHEET_WIDTH, SHEET_ZOOM, SHEET_GROUND = 2400, 4, (112, 104, 92)


def contact_sheet(rows: list[dict], name: str, picture):
    """The originals of a group at 4x nearest with their numbers; `picture(file, palette)` gives an RGBA image. Every used palette is shown."""
    from PIL import Image, ImageDraw
    from tools.steamwoven_ui.schematics import schematic_sheet
    font, bar, gap = schematic_sheet.font(20), 30, 16
    cells = []
    for row in sorted((r for r in rows if r["group"] == name and r["make"] != "same"), key=lambda r: (r["number"], r["set"])):
        for index, palette in enumerate(row["palettes_used"].split(",")):
            image = picture(row["file"], int(palette))
            mark = f"{row['number']} {'worn' if row['set'] == 'paper' else 'inv'}" + (f" p{palette}" if index else "") + ("" if row["make"] == "draw" else f" {row['make']}")
            cells.append((mark, image.resize((image.width * SHEET_ZOOM, image.height * SHEET_ZOOM), Image.NEAREST)))
    probe = ImageDraw.Draw(Image.new("RGB", (8, 8)))
    places, x, y, tall = [], gap, 48, 0
    for mark, image in cells:
        wide = max(image.width, round(probe.textlength(mark, font=font)))
        if x > gap and x + wide + gap > SHEET_WIDTH:
            x, y, tall = gap, y + tall + bar + gap, 0
        places.append((x, y))
        x, tall = x + wide + gap, max(tall, image.height)
    out = Image.new("RGB", (SHEET_WIDTH, y + tall + bar + gap), SHEET_GROUND)
    draw = ImageDraw.Draw(out)
    draw.text((gap, 10), f"{name}: original item pictures, 4x", fill=(255, 255, 255), font=font)
    for (mark, image), (x, y) in zip(cells, places):
        draw.text((x, y + 2), mark, fill=(255, 255, 255), font=font)
        out.paste(image, (x, y + bar), image)
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=("table", "check", "summary", "lists", "sheets"))
    parser.add_argument("--game", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--group")
    args = parser.parse_args(argv)
    if args.command in ("table", "check", "sheets") and args.game is None or args.command in ("table", "lists", "sheets") and args.out is None:
        parser.error(f"{args.command} needs " + ("--game" if args.game is None and args.command != "lists" else "--out"))
    try:
        if args.command in ("table", "check"):
            game_data = load(args.game)
            rows = build_rows(*game_data)
            assign_groups(rows)
            text = write_table(rows)
            if args.command == "check":
                same = TABLE.read_text(encoding="utf-8") == text
                print("the tracked table is what the game gives" if same else "the tracked table differs from what the game gives: write it again with `table`")
                return 0 if same else 1
            args.out.write_text(text, encoding="utf-8", newline="\n")
            print("\n".join(summary(read_table(text))))
            print(f"dialogs hand over {len(game_data[1].dialog_names)} item names; without a met item: {', '.join(map(str, game_data[1].dialog_gaps())) or 'none'}")
            return 0
        rows = read_table(TABLE.read_text(encoding="utf-8"))
        names = group_names(rows)
        if args.group and args.group not in names:
            raise items.ItemError(f"no group {args.group}")
        if args.command == "summary":
            print("\n".join(summary(rows)))
            return 0
        args.out.mkdir(parents=True, exist_ok=True)
        game = items.Game(args.game) if args.command == "sheets" else None
        for name in [args.group] if args.group else names:
            if game:
                contact_sheet(rows, name, game.picture).save(args.out / f"{name}.png", optimize=True)
            else:
                (args.out / f"{name}.md").write_text(group_list(rows, name), encoding="utf-8", newline="\n")
            print(name)
        return 0
    except (items.ItemError, sources.SourceError, OSError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
