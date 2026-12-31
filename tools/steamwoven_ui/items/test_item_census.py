"""ARC-RES-6176: the item picture census on synthetic records, sectors, scripts and pictures (no game data)."""
from __future__ import annotations

import struct
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.items import item_census as census, item_sources as sources  # noqa: E402

word = lambda value: struct.pack("<I", value)
IDENTITY = lambda number: struct.pack("<h6xi12x", 1, number)
SHEET = census.TABLE


def record(kind: int, own: int, parent: int, values: dict[int, object]) -> bytes:
    """A placed v119 object with the given number and script fields."""
    kinds = sources.COMMON + sources.FIRST[kind] + sources.SECOND.get(kind, "")
    masks = [sum(1 << (slot - start) for slot in values if start <= slot < start + length) for start, length in sources._masks(kind)]
    out = [word(119), IDENTITY(parent), IDENTITY(own), word(kind), struct.pack("<h", len(values)), *map(word, masks)]
    for slot in sorted(values):
        out.append(word(values[slot]) if kinds[slot] == "i" else script_array(values[slot]))
    return b"".join(out)


def script_array(numbers: list[int]) -> bytes:
    return b"\1" + struct.pack("<3i", 12, len(numbers), 0) + b"".join(struct.pack("<3I", 0, 0, n) for n in numbers) + struct.pack("<iI", 1, (1 << len(numbers)) - 1)


def prototype(kind: int, number: int, values: dict[int, object]) -> bytes:
    kinds = sources.COMMON + sources.FIRST[kind] + sources.SECOND.get(kind, "")
    out = [word(119), struct.pack("<h22x", -1), IDENTITY(number), word(kind), *(word((1 << length) - 1) for _, length in sources._masks(kind))]
    for slot, code in enumerate(kinds):
        out.append(word(values.get(slot, 0)) if code == "i" else script_array(values[slot]) if slot in values else b"\0")
    return b"".join(out)


def sector(objects: list[bytes], tile_scripts: tuple[int, ...] = ()) -> bytes:
    tiles = b"".join(struct.pack("<6I", 0, 0, 0, 0, n, 0) for n in tile_scripts)
    return b"".join([word(0), bytes(4 * 4096), word(1), word(0xAA0004), word(len(tile_scripts)), tiles, bytes(12), bytes(24), bytes(512), *objects, word(len(objects))])


def script(*actions: tuple[int, int, int]) -> bytes:
    """One line per (action, operand kind, value); the value stands in operand 0."""
    clause = lambda action, kind, value: struct.pack("<i8B8i", action, kind, *[0] * 7, value, *[0] * 7)
    return bytes(52) + struct.pack("<iii", len(actions), len(actions), 0) + b"".join(clause(0, 0, 0) + clause(*a) + clause(0, 0, 0) for a in actions)


def art(width: int, height: int, pixels: bytes, colours: dict[int, tuple[int, int, int]], palettes: int = 1) -> bytes:
    table = b"".join(struct.pack("<4B", *reversed(colours.get(i, (0, 0, 0))), 0) for i in range(256))
    head = [1, 0, 0] + [int(p < palettes) for p in range(4)] + [0, 1] + [0] * 24
    return struct.pack("<33I", *head) + table * palettes + struct.pack("<7i", width, height, width * height, 0, 0, 0, 0) + pixels


def item_art(kind: int, subtype: int, number: int, palette: int = 0) -> int:
    return 6 << 28 | number << 17 | subtype << 6 | palette << 4 | kind


class Records(unittest.TestCase):
    def test_every_type_reads_to_its_end(self):
        for kind in sources.FIRST:
            data = prototype(kind, 7, {sources.SCRIPTS: [5, 6]})
            got = sources.read_record(data, prototype=True)
            self.assertEqual((got.type, got.number, got.end, got.values[sources.SCRIPTS]), (kind, 7, len(data), [5, 6]))

    def test_a_placed_object_keeps_only_its_own_fields(self):
        data = record(16, 0, 900, {sources.CRITTER_SOURCE: 4, sources.SCRIPTS: [31]})
        got = sources.read_record(data)
        self.assertEqual((got.prototype, got.values, got.end), (900, {sources.CRITTER_SOURCE: 4, sources.SCRIPTS: [31]}, len(data)))

    def test_a_cut_or_wrong_record_is_refused(self):
        data = record(5, 0, 900, {sources.INVENTORY_ART: 1})
        for bad in (data[:-1], word(118) + data[4:], data[:52] + word(40) + data[56:], data[:56] + struct.pack("<h", 2) + data[58:]):
            with self.assertRaises(sources.SourceError):
                sources.read_record(bad)

    def test_a_sector_gives_objects_and_tile_scripts(self):
        objects = [record(5, 0, 900, {}), record(2, 0, 901, {sources.CONTAINER_SOURCE: 3})]
        got, scripts = sources.read_sector(sector(objects, (77,)))
        self.assertEqual(([r.type for r in got], scripts), ([5, 2], {77}))
        with self.assertRaises(sources.SourceError):
            sources.read_sector(sector(objects)[:-4] + word(1))

    def test_stock_line_and_script(self):
        self.assertEqual(sources.stock_items("Shop: 5,10 50,8001 0,8002 100, 8003"), [8001, 8003])
        got = sources.read_script(script((66, 3, 8001), (52, 0, 4), (7, 3, 12)))
        self.assertEqual((got.makes, got.computed, got.calls), ({8001}, 1, {12}))
        self.assertEqual(sources.dialog_gives(b"{1}{Take it.}{}{}{}{gf 2 1, in -5681}{2}{Yes}{M}{5}{IN 801}{3}{}"), {5681})
        self.assertEqual(sources.reached_scripts({1}, {1: sources.Script(calls={2}), 2: sources.Script(calls={1})}), {1, 2})


class Reach(unittest.TestCase):
    def setUp(self):
        def add(kind, number, **values):
            self.prototypes[number] = sources.read_record(prototype(kind, number, {getattr(sources, k): v for k, v in values.items()}), prototype=True)

        self.prototypes: dict[int, sources.Record] = {}
        for number in range(5001, 5010):
            add(14, number)
        add(2, 3000, CONTAINER_SOURCE=9)
        add(16, 4000, CRITTER_SOURCE=8, SCRIPTS=[50])
        self.found = sources.Sources(self.prototypes)

    def place(self, name, kind, parent, values=None):
        self.found.place(name, sources.read_record(record(kind, 0, parent, values or {})))

    def finish(self, scripts=None, encounters="", schematics=None):
        self.found.finish({8: "Critter: 0,0 100,4983", 9: "Chest: 0,0 100,4982"}, scripts or {}, schematics or {}, {4: "4984"}, encounters)

    def test_the_sources_of_an_item(self):
        self.place("town", 14, 5001)
        self.place("town", 2, 3000)
        self.place("Network Test", 14, 5005)
        self.finish({50: sources.Script(makes={4986}), 60: sources.Script(makes={4987})}, "{1}{50%, First: 3980, 1}")
        reach = {n: self.found.reach(n) for n in range(5001, 5010)}
        self.assertEqual({n: r[0] for n, r in reach.items()},
                         {5001: "yes", 5002: "yes", 5003: "yes", 5004: "yes", 5005: "unsure", 5006: "yes", 5007: "unsure", 5008: "no-user", 5009: "no-user"})
        self.assertIn("1 placed", reach[5001][1])
        self.assertTrue(reach[5002][1].startswith("stock"))
        self.assertTrue(reach[5003][1].startswith("encounter"))
        self.assertTrue(reach[5006][1].startswith("script: script 50"))

    def test_a_found_schematic_needs_its_paper(self):
        table = {2000 + i: "4981" for i in range(6)} | {4000 + i: "4988" for i in range(6)}
        self.finish(schematics=table)
        self.assertEqual((self.found.reach(5001)[0], self.found.reach(5008)[0]), ("yes", "unsure"))

    def test_a_paper_on_a_map_makes_its_schematic_found(self):
        self.prototypes[6000] = sources.read_record(prototype(13, 6000, {sources.WRITTEN_KIND: sources.SCHEMATIC_PAPER}), prototype=True)
        self.place("town", 13, 6000, {sources.WRITTEN_START: 4000})
        self.finish(schematics={4000 + i: "4988" for i in range(6)})
        self.assertEqual(self.found.reach(5008)[0], "yes")


class Rows(unittest.TestCase):
    RED, BLUE = {1: (200, 40, 40), 2: (90, 10, 10)}, {1: (40, 40, 255), 2: (10, 10, 120)}
    COAT = bytes([0, 1, 1, 0, 1, 1, 2, 2, 1, 2, 2, 1, 0, 1, 2, 0])

    def rows(self, sizes=(("i_red_m.art", "i_red_s.art"),), drawn=()):
        big = bytes(self.COAT[y // 2 * 4 + x // 2] for y in range(8) for x in range(8))
        make = lambda *a, **k: census.Picture(art(*a, **k), None)
        pictures = {"i_red_m.art": make(8, 8, big, self.RED, palettes=2), "i_red_s.art": make(4, 4, self.COAT, self.RED), "i_blue_m.art": make(8, 8, big, self.BLUE),
                    "other.art": make(4, 4, bytes([0, 2, 0, 0] * 4), self.RED), "twin.art": make(4, 4, bytes([0, 2, 0, 0] * 4), self.RED)}
        tables = {"inventory": {2020: "I_Red_M.ART", 2021: "I_Red_S.ART", 2023: "I_Blue_M.ART", 2300: "Other.ART", 2301: "Twin.ART", 2302: "Gone.ART", 2303: "Twin.ART"},
                  "paper": {2300: "Other.ART", 12300: "Other.ART"}, "ground": {2020: "G.ART"}, "schematic": {}}
        prototypes = {}
        # an armour's art id: type 2; subtype 1 = the numbers from 2020, coverage 1 = the shields from 2300
        ids = {101: item_art(2, 1, 0), 102: item_art(2, 1, 0, 1), 103: item_art(2, 1, 1), 104: item_art(2, 1, 3), 105: item_art(2, 0, 0) | 1 << 14, 106: item_art(2, 0, 1) | 1 << 14,
               107: item_art(2, 0, 2) | 1 << 14}
        for number, aid in ids.items():
            data = prototype(7, number, {sources.INVENTORY_ART: aid, sources.WORN_ART: aid, census.ARMOUR_FLAGS: 10})
            prototypes[number] = sources.read_record(data, prototype=True)
        found = sources.Sources(prototypes)
        for number in ids:
            found.place("town", sources.read_record(record(7, 0, number, {})))
        rows = census.build_rows(tables, found, {n - 20: f"Item {n}" for n in ids}, pictures, {"gone.art": "the file is missing"}, (set(sizes), set(drawn)))
        census.assign_groups(rows)
        return rows

    def test_make_master_and_users(self):
        rows = {census.name_of(r): r for r in self.rows()}
        self.assertEqual({k: (r["make"], r["master"]) for k, r in rows.items()}, {
            "inventory:2020": ("draw", "-"), "inventory:2021": ("size", "inventory:2020"), "inventory:2023": ("recolour", "inventory:2020"), "inventory:2300": ("draw", "-"),
            "inventory:2301": ("same", "inventory:2300"), "inventory:2302": ("none", "-"), "inventory:2303": ("none", "-"), "paper:2300": ("same", "inventory:2300"),
            "paper:12300": ("none", "-")})
        coat = rows["inventory:2020"]
        self.assertEqual((coat["palettes"], coat["palettes_used"], coat["items"], coat["partners"], coat["size"], coat["wearer"]),
                         ([0, 1], [0, 1], ["101 Item 101", "102 Item 102"], ["ground:G.ART"], "M", "male"))
        self.assertIn("the file is missing", rows["inventory:2302"]["reason"])
        self.assertEqual((rows["inventory:2302"]["reach"], rows["inventory:2303"]["reach"]), ("yes", "no-user"))

    def test_a_filled_key_ring_is_used_when_the_empty_one_is(self):
        for placed in (True, False):
            prototypes = {101: sources.read_record(prototype(10, 101, {sources.INVENTORY_ART: item_art(7, 0, 1)}), prototype=True)}
            found = sources.Sources(prototypes)
            if placed:
                found.place("town", sources.read_record(record(10, 0, 101, {})))
            picture = census.Picture(art(4, 4, self.COAT, self.RED), None)
            tables = {"inventory": {7000: "Full.ART", 7001: "Empty.ART"}, "paper": {}, "ground": {}, "schematic": {}}
            rows = census.build_rows(tables, found, {81: "Key Ring"}, {"full.art": picture, "empty.art": picture}, {}, (set(), set()))
            full = next(r for r in rows if r["number"] == 7000)
            self.assertEqual((full["reach"], full["items"], "0x466BD0" in full["reason"]), ("yes", ["101 Key Ring"], True) if placed else ("no-user", [], False))

    def test_only_listed_rules_make_a_size_and_a_listed_file_is_drawn(self):
        rows = {census.name_of(r): r["make"] for r in self.rows(sizes=(), drawn=("i_blue_m.art",))}
        self.assertEqual((rows["inventory:2021"], rows["inventory:2023"]), ("draw", "draw"))

    def test_the_tracked_rules(self):
        sizes, drawn = census.read_rules(census.RULES.read_text(encoding="utf-8"))
        self.assertTrue(all(census.family(a) == census.family(b) and a != b for a, b in sizes))
        table = census.read_table(census.TABLE.read_text(encoding="utf-8"))
        made = {(r["set"], r["number"]): r for r in table}
        for row in table:
            if row["make"] == "size":
                place, number = row["master"].split(":")
                self.assertIn((made[place, number if isinstance(row["number"], str) else int(number)]["file"].lower(), row["file"].lower()), sizes)
            if row["file"].lower() in drawn:
                self.assertIn(row["make"], ("draw", "same", "none"), row["file"])
        census.check_rules((sizes, drawn), {row["file"].lower() for row in table})
        with self.assertRaisesRegex(census.items.ItemError, "misspelt.art"):
            census.check_rules(({("a_l.art", "misspelt.art")}, set()), {"a_l.art"})

    def test_a_wrong_line_of_the_rules_is_refused(self):
        size, draw = "size\ta_s.art\ta_l.art\tno\t1\t\n", "draw\ta_s.art\t-\t-\t-\t\n"
        for lines in ("shrink\ta\tb\tno\t1\t", size + draw, draw + size, size + size, draw + draw):
            with self.assertRaises(census.items.ItemError, msg=lines):
                census.read_rules("head\n" + lines)

    def test_groups_and_table(self):
        rows = self.rows()
        self.assertEqual({r["group"] for r in rows if r["number"] < 2300}, {"jackets"})
        self.assertEqual({r["group"] for r in rows if r["make"] == "same"}, {"shields-gloves"})
        text = census.write_table(rows)
        self.assertEqual(text, census.write_table(self.rows()))
        read = census.read_table(text)
        self.assertEqual((len(read), census.group_names(read)), (len(rows), ["jackets", "shields-gloves"]))
        self.assertIn("| 2021 | inventory | `I_Red_S.ART` | 4 x 4 | size of inventory:2020 | 0 | 103 Item 103 |", census.group_list(read, "jackets"))
        self.assertIn("jackets: 3 pictures = draw 1, recolour 1, size 1; palette colours 1; same 0", census.summary(read))

    def test_a_long_group_is_cut_between_items(self):
        row = lambda number, place, master="-": {"number": number, "set": place, "file": f"{number}.art", "kind": "sword", "make": "draw" if master == "-" else "recolour", "master": master,
                                                 "group": "-"}
        rows = [row(n, place) for n in range(60, 80) for place in census.SETS]
        rows[-1] = row(79, "paper", "paper:60")
        census.assign_groups(rows)
        groups = {n: {r["group"] for r in rows if r["number"] == n} for n in range(60, 80)}
        self.assertTrue(all(len(g) == 1 for g in groups.values()))
        self.assertEqual(groups[60], groups[79])
        self.assertEqual({r["group"] for r in rows}, {"swords-1", "swords-2"})

    def test_contact_sheet(self):
        try:
            from PIL import Image
        except ImportError:
            self.fail("this module runs where Pillow is")
        read = census.read_table(census.write_table(self.rows()))
        asked = []
        out = census.contact_sheet(read, "jackets", lambda file, palette: asked.append((file, palette)) or Image.new("RGBA", (4, 4), (255, 0, 0, 255)))
        self.assertEqual(asked, [("I_Red_M.ART", 0), ("I_Red_M.ART", 1), ("I_Red_S.ART", 0), ("I_Blue_M.ART", 0)])
        self.assertEqual(out.width, census.SHEET_WIDTH)


class Tracked(unittest.TestCase):
    """The table in git holds together (what the game gives is `item_census.py check`, on the player's data)."""

    def test_rows(self):
        rows = census.read_table(SHEET.read_text(encoding="utf-8"))
        named = {census.name_of(r): r for r in rows}
        self.assertEqual(len(named), len(rows))
        self.assertEqual(rows, sorted(rows, key=lambda r: (census.SETS.index(r["set"]), r["number"])))
        for name, row in named.items():
            with self.subTest(name):
                self.assertIn(row["reach"], ("yes", "unsure", "no-user"))
                self.assertNotEqual(row["reason"], "-")
                self.assertEqual(row["make"] == "none", row["group"] == "-")
                self.assertEqual(row["make"] in ("draw", "none"), row["master"] == "-")
                if row["master"] != "-":
                    self.assertEqual(named[row["master"]]["group"], row["group"])
        for group in census.group_names(rows):
            with self.subTest(group):
                self.assertTrue(15 <= sum(r["group"] == group and r["make"] != "same" for r in rows) <= census.LARGEST)
        self.assertEqual(set(census.group_names(rows)), {r["group"] for r in rows} - {"-"})

    def test_a_bad_file_is_an_error_not_a_trace(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(census.main(["table", "--game", folder, "--out", str(Path(folder) / "t.tsv")]), 2)


if __name__ == "__main__":
    unittest.main()
