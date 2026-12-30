"""ARC-RES-6176: where the installed game gives an item: objects on maps and in containers, stock lists, encounters, the new hero's kit, schematics, scripts.

Python because the census runs beside the picture tools without a .NET build. The v119 record, the sector frame and the SCR line are read as the C# readers document
them (`StaticObjectLoader` field kinds, `ObjectWireReader`, `TerrainLoader.ParseSector`, `ScrProgram`); nothing here is a second definition of a rule of the game."""
from __future__ import annotations

import re
import struct
from dataclasses import dataclass, field


class SourceError(ValueError):
    pass


PROTOTYPE_OFFSET = 20
MAX_ELEMENTS, MAX_OBJECTS, MAX_LIGHTS, MAX_TILE_SCRIPTS = 1 << 16, 4096, 1024, 4096
# i 32 bits, p optional 64 bits, o optional object id, s optional text, 1/2/3/4/6 an array of 4-, 8-, 12-, 16- and 24-byte elements
COMMON = "ipiii111iiiiiii111" + "i" * 12 + "13ii12"
ITEM = "io" + "i" * 19 + "12"
CRITTER = "ii1111iiii11oiooooo" + "i6ii6p" + "iiiiii12"
FIRST = {0: "iii12", 1: "iiiiii12", 2: "iiii6iiii12", 3: "ioii12", 4: "iiioii12", 15: CRITTER, 16: CRITTER, 17: "iii12", **{t: ITEM for t in range(5, 15)}}
SECOND = {5: "iiii111" + "i" * 18 + "12", 6: "iiiii12", 7: "iiii11iiii12", 8: "iiii12", 9: "iii12", 10: "iii12", 11: "iii12", 12: "i1ii12", 13: "iiiiii12", 14: "iii12",
          15: "ii12ii41212i2111isi11ii12", 16: "ioiooii2ippiiioii611iii16"}
WIDTH = {"1": 4, "2": 8, "3": 12, "4": 16, "6": 24}
ITEMS, CONTAINER, NPC, PC = range(5, 15), 2, 16, 15
ART, SCRIPTS, NAME, DESCRIPTION, INVENTORY_ART, WORN_ART = 0, 31, 21, 22, 42, 60
CONTAINER_SOURCE, CRITTER_SOURCE = 41, 57
WRITTEN, WRITTEN_KIND, WRITTEN_START, SCHEMATIC_PAPER = 13, 60, 61, 5


@dataclass
class Record:
    type: int
    prototype: int | None
    number: int | None
    values: dict[int, object]
    end: int


def _masks(kind: int):
    """(first slot, length) of every presence word of a type (`StaticObjectLoader.MaskStart`, `MaskLength`)."""
    common, first, second = len(COMMON), len(FIRST[kind]), len(SECOND.get(kind, ""))
    yield 0, 32
    yield 32, common - 32
    yield common, min(32, first)
    if kind in (PC, NPC):
        yield common + 32, first - 32
    if second:
        yield common + first, second


def read_record(data: bytes, at: int = 0, prototype: bool = False) -> Record:
    """One v119 object record; every field is walked, numbers and script arrays are kept."""
    try:
        if struct.unpack_from("<I", data, at)[0] != 119:
            raise SourceError("not a v119 record")
        parent, own = struct.unpack_from("<h6xi", data, at + 4), struct.unpack_from("<h6xi", data, at + 28)
        kind = struct.unpack_from("<I", data, at + 52)[0]
        if kind not in FIRST:
            raise SourceError(f"object type {kind}")
        at += 56
        kinds = COMMON + FIRST[kind] + SECOND.get(kind, "")
        if not prototype:
            count = struct.unpack_from("<h", data, at)[0]
            at += 2
        present = []
        for start, length in _masks(kind):
            word = struct.unpack_from("<I", data, at)[0]
            at += 4
            if word >> length:
                raise SourceError("a presence bit past the type's fields")
            if not prototype:
                present += [start + bit for bit in range(length) if word >> bit & 1]
        if prototype:
            present = range(len(kinds))
        elif len(present) != count:
            raise SourceError("the field count differs from the presence words")
        values: dict[int, object] = {}
        for slot in present:
            code = kinds[slot]
            if code == "i":
                values[slot] = struct.unpack_from("<I", data, at)[0]
                at += 4
                continue
            at += 1
            if data[at - 1] == 0:
                continue
            if code == "p":
                at += 8
            elif code == "o":
                at += 24
            elif code == "s":
                at += 5 + _bounded(struct.unpack_from("<i", data, at)[0])
            else:
                width, count = struct.unpack_from("<2i", data, at)
                if width != WIDTH[code]:
                    raise SourceError(f"slot {slot} has elements of {width} bytes")
                body = at + 12
                at = body + width * _bounded(count)
                at += 4 + 4 * _bounded(struct.unpack_from("<i", data, at)[0])
                if slot == SCRIPTS:
                    values[slot] = [struct.unpack_from("<I", data, body + 12 * i + 8)[0] for i in range(count)]
        if at > len(data):
            raise SourceError("the record is cut short")
        return Record(kind, parent[1] if parent[0] == 1 else None, own[1] if own[0] == 1 else None, values, at)
    except (struct.error, IndexError) as error:
        raise SourceError("the record is cut short") from error


def _bounded(count: int) -> int:
    if not 0 <= count <= MAX_ELEMENTS:
        raise SourceError(f"{count} elements")
    return count


def read_sector(data: bytes) -> tuple[list[Record], set[int]]:
    """The objects of a sector file and the scripts of its tiles and of the sector itself."""
    try:
        at, scripts = 4, set()
        lights = struct.unpack_from("<i", data)[0]
        if not 0 <= lights <= MAX_LIGHTS:
            raise SourceError(f"{lights} lights")
        at += 48 * lights + 4 * 4096
        roof = struct.unpack_from("<i", data, at)[0]
        at += 4 + (0 if roof else 1024)
        version = struct.unpack_from("<i", data, at)[0]
        at += 4
        if not 0xAA0000 <= version <= 0xAA0004:
            raise SourceError(f"sector version {version:#x}")
        if version > 0xAA0000:
            count = struct.unpack_from("<i", data, at)[0]
            if not 0 <= count <= MAX_TILE_SCRIPTS:
                raise SourceError(f"{count} tile scripts")
            scripts |= {struct.unpack_from("<I", data, at + 4 + 24 * i + 16)[0] for i in range(count)}
            at += 4 + 24 * count
        if version >= 0xAA0002:
            scripts.add(struct.unpack_from("<I", data, at + 8)[0])
            at += 12
        at += (24 if version >= 0xAA0003 else 0) + (512 if version >= 0xAA0004 else 0)
        total = struct.unpack_from("<i", data, len(data) - 4)[0]
        if not 0 <= total <= MAX_OBJECTS:
            raise SourceError(f"{total} objects")
        objects = []
        for _ in range(total):
            objects.append(read_record(data, at))
            at = objects[-1].end
        if at != len(data) - 4:
            raise SourceError("bytes left after the last object")
        return objects, scripts - {0}
    except struct.error as error:
        raise SourceError("the sector is cut short") from error


def stock_items(line: str) -> list[int]:
    """The basic prototypes of a line `Name: min,max rate,basic ...` of InvenSource.mes with a rate above 0 (`InventorySourceRules`)."""
    pairs = re.findall(r"(-?\d+)\s*,\s*(\d+)", line.partition(":")[2])
    return [int(basic) for rate, basic in pairs[1:] if int(rate) > 0]


def script_lines(data: bytes):
    """(type, kinds, values) of the two actions of every line of an SCR file (64-byte header, 132-byte lines of three 44-byte clauses)."""
    if len(data) < 64:
        raise SourceError("the script is shorter than its header")
    count = struct.unpack_from("<i", data, 52)[0]
    if count < 0 or len(data) != 64 + 132 * count:
        raise SourceError("the script's length differs from its line count")
    for line in range(count):
        for clause in (1, 2):
            at = 64 + 132 * line + 44 * clause
            yield struct.unpack_from("<i", data, at)[0], data[at + 4:at + 12], struct.unpack_from("<8i", data, at + 12)


def dialog_gives(data: bytes) -> set[int]:
    """The item names `IN -name` of a DLG file moves from the speaker (docs/scripting/dialog-conversation-runtime.md)."""
    return {int(n) for n in re.findall(rb"(?i)\bin\s*-\s*(\d+)", data)}


CREATE_OBJECT, CREATE_ITEM, TRANSFORM = 52, 66, 40
CALLS = {6: 0, 7: 0, 54: 0, 55: 0, 99: 2}        # change this script, call script, call in, call at, change script: the operand that names the script
LITERAL = 3


@dataclass
class Script:
    makes: set[int] = field(default_factory=set)         # basic prototypes
    calls: set[int] = field(default_factory=set)
    computed: int = 0                                    # a created prototype that is not a number in the script


def read_script(data: bytes) -> Script:
    out = Script()
    for action, kinds, values in script_lines(data):
        if action in (CREATE_OBJECT, CREATE_ITEM, TRANSFORM):
            if kinds[0] == LITERAL:
                out.makes.add(values[0])
            else:
                out.computed += 1
        elif action in CALLS and kinds[CALLS[action]] == LITERAL:
            out.calls.add(values[CALLS[action]])
    return out


def reached_scripts(attached: set[int], scripts: dict[int, Script]) -> set[int]:
    """The attached scripts and every script they call by a literal number."""
    todo, seen = list(attached), set()
    while todo:
        number = todo.pop()
        if number not in seen:
            seen.add(number)
            todo += scripts.get(number, Script()).calls
    return seen


# the maps the maplist names that no transition of the single game leads to: item found only there is "unsure" (their names say what they are for)
TEST_MAPS = frozenset({"network test", "multi2"})
ENCOUNTERS = "rules/wmap_rnd.mes"
# basic prototypes the executable makes itself: the new hero's kit 0x460FF0, the newspaper, gold 0x464970
BUILT_IN = {**{b: "the new hero's clothes and kit (0x460FF0)" for b in (8049, 8065, 8069, 8110, 8118, 8126, 8133, 8134, 8135, 15178, 15179)},
            9056: "every purse (0x464970)", 14064: "the newspaper seller"}
PREMADE = range(16067, 16087)            # prototypes of the pre-made heroes (ledger FH14)
UNSURE = {"test map", "schematic unsure", "script unsure"}
RANKS = ("map", "stock", "encounter", "start", "schematic", "script", "test map", "schematic unsure", "script unsure")


class Sources:
    """Prototype number -> {kind of source: text}; `arts` holds the art ids that placed items carry instead of their prototype's."""

    def __init__(self, prototypes: dict[int, Record]):
        self.prototypes = prototypes
        self.found: dict[int, dict[str, str]] = {}
        self.counts: dict[int, int] = {}
        self.arts: dict[tuple[int, int, int], int | None] = {}   # (prototype, field, art id) of a placed item that overrides its prototype's -> its description number
        self.placed_names: set[int] = set()
        self.dialog_names: set[int] = set()               # the item names a dialog hands over (`IN -name` moves an item that exists, it makes none)
        self.papers: set[int] = set()                     # schematic records whose paper lies on a map as an object of its own
        self.holders: dict[int, int] = {}                 # stock list -> objects on maps that carry it
        self.attached: set[int] = set()
        self._stock: dict[int, set[str]] = {}

    def add(self, number: int, kind: str, text: str) -> None:
        self.found.setdefault(number, {}).setdefault(kind, text)

    def value(self, record: Record, slot: int):
        if slot in record.values:
            return record.values[slot]
        parent = self.prototypes.get(record.prototype)
        return parent.values.get(slot) if parent else None

    def holder(self, record: Record, where: str) -> None:
        slot = {CONTAINER: CONTAINER_SOURCE, NPC: CRITTER_SOURCE}.get(record.type)
        number = self.value(record, slot) if slot else None
        if number:
            self._stock.setdefault(number, set()).add(where)
            self.holders[number] = self.holders.get(number, 0) + (where == "map")

    def place(self, map_name: str, record: Record) -> None:
        scripts = self.value(record, SCRIPTS)
        if map_name.lower() not in TEST_MAPS:
            self.attached.update(scripts or ())
            self.holder(record, "map")
        if record.type not in ITEMS or record.prototype is None:
            return
        self.counts[record.prototype] = self.counts.get(record.prototype, 0) + 1
        self.add(record.prototype, "test map" if map_name.lower() in TEST_MAPS else "map", map_name)
        if record.type == WRITTEN and WRITTEN_START in record.values and self.value(record, WRITTEN_KIND) == SCHEMATIC_PAPER and map_name.lower() not in TEST_MAPS:
            self.papers.add(record.values[WRITTEN_START])
        self.placed_names.add(self.value(record, NAME) or 0)
        for slot in (INVENTORY_ART, WORN_ART) if map_name.lower() not in TEST_MAPS else ():
            if slot in record.values and (slot == INVENTORY_ART or record.type in (5, 7)):
                parent = self.prototypes.get(record.prototype)
                if parent and parent.values.get(slot) != record.values[slot]:
                    self.arts.setdefault((record.prototype, slot, record.values[slot]), self.value(record, DESCRIPTION))

    def critter(self, basic: int, where: str) -> None:
        """A critter the game makes at run time: its scripts run and its stock is met."""
        record = self.prototypes.get(basic + PROTOTYPE_OFFSET)
        if record is not None:
            self.attached.update(record.values.get(SCRIPTS) or ())
            self.holder(record, where)

    def finish(self, lines: dict[int, str], scripts: dict[int, Script], schematics: dict[int, str], backgrounds: dict[int, str], encounters: str) -> None:
        for basic in {int(b) for b in re.findall(r"(?:First|Second|Third|Fourth|Fifth): *(\d+)", encounters)}:
            self.critter(basic, "encounter")
        for number in PREMADE:
            if number in self.prototypes and self.prototypes[number].type == PC:
                self.holder(self.prototypes[number], "start")
        for key, text in backgrounds.items():
            if key % 10 == 4:
                for basic in text.split():
                    self.add(int(basic) + PROTOTYPE_OFFSET, "start", "a background gives it")
        for basic, text in BUILT_IN.items():
            self.add(basic + PROTOTYPE_OFFSET, "start", text)
        # an item's own scripts run when it is met, so scripts are followed until nothing new comes
        while True:
            before = len(self.attached), len(self.found)
            for number in list(self.found):
                record = self.prototypes.get(number)
                if record and set(self.found[number]) - UNSURE:
                    self.attached.update(record.values.get(SCRIPTS) or ())
            for number in reached_scripts(self.attached, scripts):
                for basic in scripts.get(number, Script()).makes:
                    record = self.prototypes.get(basic + PROTOTYPE_OFFSET)
                    if record and record.type == NPC:
                        self.critter(basic, "script")
                    elif record and record.type in ITEMS:
                        self.add(basic + PROTOTYPE_OFFSET, "script", f"script {number}")
            for number, places in self._stock.items():
                for basic in stock_items(lines.get(number, "")):
                    kind = "stock" if places & {"map", "script"} else "encounter" if "encounter" in places else "start"
                    self.add(basic + PROTOTYPE_OFFSET, kind, f"stock list {number}")
            if before == (len(self.attached), len(self.found)):
                break
        found_records = self.papers | {record.values.get(WRITTEN_START) for number, record in self.prototypes.items()
                         if record.type == WRITTEN and record.values.get(WRITTEN_KIND) == SCHEMATIC_PAPER and self.reach(number)[0] == "yes"}
        for start in (n for n in schematics if n % 10 == 0 and n + 5 in schematics):
            learned = 2000 <= start < 4000                       # docs/formats/schematics.md: 2000..3999 are learned, 4000 and up are found as a paper
            for basic in re.findall(r"\d+", schematics[start + 5]):
                kind = "schematic" if learned or start in found_records else "schematic unsure"
                self.add(int(basic) + PROTOTYPE_OFFSET, kind, f"{'learned' if learned else 'found'} schematic {start}" + ("" if kind == "schematic" else ", whose paper nothing gives"))
        reached = reached_scripts(self.attached, scripts)
        for number, script in scripts.items():
            for basic in script.makes if number not in reached else ():
                self.add(basic + PROTOTYPE_OFFSET, "script unsure", f"script {number}, which nothing met carries")

    def dialog_gaps(self) -> list[int]:
        """The names a dialog hands over that no met item carries."""
        met = {record.values.get(NAME) for number, record in self.prototypes.items() if record.type in ITEMS and self.reach(number)[0] == "yes"}
        return sorted(self.dialog_names - self.placed_names - met)

    def reach(self, number: int) -> tuple[str, str]:
        """(yes | no-user | unsure, reason) of a prototype."""
        found = self.found.get(number, {})
        for kind in RANKS:
            if kind in found:
                text = {"map": f"on a map ({self.counts.get(number, 0)} placed)", "test map": f"only on the map {found[kind]}"}.get(kind, f"{kind}: {found[kind]}")
                return ("unsure" if kind in ("test map", "schematic unsure", "script unsure") else "yes"), text
        return "no-user", "no user found"
