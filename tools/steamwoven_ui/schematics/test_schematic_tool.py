"""ARC-UI-4480 (with #4251 to #4254): synthetic-picture tests of the schematic tool's shape, cut and tone rules, the parchment ground, the region table and the Codex batch.
No game byte. In the locked venv: `python3 -B tools/steamwoven_ui/schematics/schematic.py self-test`."""
from __future__ import annotations

import json
import struct
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.steamwoven_ui.codex import batch_folder, prompt_library  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.schematics import schematic, schematic_batch, schematic_core as core, schematic_items, schematic_run, schematic_sheet  # noqa: E402
from tools.steamwoven_ui.schematics.test_schematic import BROWN, PAPER, blob, drawing, master_of, original, template  # noqa: E402

GREEN = (0, 255, 0)


def darkened(levels: dict) -> np.ndarray:
    """The record page with rectangles (y0, y1, x0, x1) darkened by a number of levels."""
    picture = template()
    for (y0, y1, x0, x1), by in levels.items():
        picture[y0:y1, x0:x1] -= by
    return np.clip(picture, 0, 255)


def rgba_image(rgb: np.ndarray) -> pngio.Image:
    data = np.dstack([np.clip(np.rint(rgb), 0, 255), np.full(rgb.shape[:2], 255)]).astype(np.uint8)
    return pngio.Image(rgb.shape[1], rgb.shape[0], bytearray(data.tobytes()), False)


class OriginalShape(unittest.TestCase):
    """#4252."""

    def test_a_pale_part_counts_and_the_haze_round_ink_does_not(self):
        picture = darkened({(60, 120, 60, 120): 90, (57, 60, 57, 123): 8, (60, 120, 120, 200): 8})   # ink, 3 units of haze over it, a pale part beside it
        mask, opened = core.read_shape(picture, template())
        self.assertGreater(mask[70:110, 130:195].mean(), 0.97)
        self.assertLess(mask[57:59, 70:110].mean(), 0.05)
        self.assertFalse(opened.any())

    def test_enclosed_paper_is_not_counted_and_not_held_against_the_drawing(self):
        ring = {(50, 60, 50, 150): 90, (140, 150, 50, 150): 90, (50, 150, 50, 60): 90, (50, 150, 140, 150): 90}
        picture = darkened(ring)
        mask, opened = core.read_shape(picture, template())
        self.assertFalse(mask[70:130, 70:130].any())
        self.assertGreater(opened[62:138, 62:138].mean(), 0.97)
        solid, hollow = np.zeros_like(mask), np.zeros_like(mask)
        solid[50:150, 50:150] = hollow[50:150, 50:150] = True
        hollow[60:140, 60:140] = False
        for drawn, painted in ((solid, 1.0), (hollow, 0.0)):       # a part drawn by its outline, or a real opening
            values = core.measure(master_of(drawn), picture, template(), mask, picture, opened)
            self.assertGreater(values["iou"], 0.95)
            self.assertGreater(values["outline_recall"], 0.95)
            self.assertAlmostEqual(values["opened_painted"], painted, delta=0.05)

    def test_paper_behind_a_broken_outline_is_open_and_a_small_gap_is_ink(self):
        picture = darkened({(50, 60, 50, 150): 90, (140, 150, 50, 150): 90, (50, 150, 50, 60): 90, (50, 90, 140, 150): 90, (102, 150, 140, 150): 90})
        _, opened = core.read_shape(picture, template())
        self.assertTrue(opened[100, 100])
        mask, opened = core.read_shape(darkened({(50, 150, 50, 98): 90, (50, 150, 101, 150): 90}), template())
        self.assertTrue(mask[80:120, 99].all())
        self.assertFalse(opened.any())

    def test_a_title_page_on_its_own_paper_counts_its_ink_only(self):
        """ARC-UI-4241: the spots of its paper and the haze round the emblem were taken for the emblem."""
        bars = {(60, 120, 60, 75): 90, (60, 120, 105, 120): 90, (60, 75, 75, 105): 90, (105, 120, 75, 105): 90}      # an emblem with a hole
        picture = darkened(bars | {(75, 105, 75, 105): 20, (60, 120, 120, 126): 25, (60, 120, 132, 160): 6})        # haze in the hole and beside it, a spot
        mask, opened = core.read_shape(picture, template(), own_paper=True)
        self.assertGreater(mask[62:73, 62:118].mean(), 0.97)
        self.assertFalse(mask[78:102, 78:102].any())
        self.assertFalse(mask[:, 122:].any())
        self.assertFalse(opened.any())
        self.assertTrue(core.read_shape(picture, template())[0][70:110, 140:150].any())
        self.assertEqual(core.OWN_PAPER, frozenset(range(657, 665)))


class KeyPockets(unittest.TestCase):
    """#4254."""

    def pocketed(self, colour, box=(200, 206, 200, 210)) -> pngio.Image:
        rgb = np.tile(np.array(GREEN, float), (450, 600, 1))
        rgb[100:350, 150:400] = BROWN
        y0, y1, x0, x1 = box
        rgb[y0:y1, x0:x1] = colour
        return rgba_image(rgb)

    def test_a_pocket_of_impure_key_colour_is_cleared(self):
        for colour in ((40, 200, 40), (150, 235, 130), (15, 90, 12)):     # mixed, washed out, in shadow
            image, report = core.clear_pockets(self.pocketed(colour), "border")
            pixels = np.frombuffer(bytes(image.data), np.uint8).reshape(450, 600, 4)
            self.assertEqual(report["left"], 0)
            self.assertTrue((pixels[200:206, 200:210, :3] == GREEN).all(), colour)
            self.assertTrue((pixels[195:200, 200:210, :3] == BROWN).all(), colour)
        cutout, report = core.cut(self.pocketed((150, 235, 130)))
        self.assertEqual(report["gates"], [])
        self.assertLess(cutout[round(203 / 450 * core.MH), round((205 - 5) / 590 * core.MW), 3], 60)

    def test_a_large_key_coloured_area_fails_instead(self):
        for colour in ((120, 200, 110), (40, 150, 60), (40, 220, 60)):      # washed out, darker, and more than half key
            _, report = core.clear_pockets(self.pocketed(colour, (200, 220, 200, 220)), "border")
            self.assertEqual(report, {"cleared": 0, "left": 400}, colour)
        _, report = core.cut(self.pocketed((40, 150, 60), (200, 220, 200, 220)))
        self.assertTrue(any("key-coloured area" in g for g in report["gates"]))
        _, report = core.clear_pockets(self.pocketed((4, 240, 6), (150, 300, 200, 350)), "border")      # the ground itself, a little off: any size
        self.assertEqual(report["left"], 0)

    def test_a_plain_object_and_dull_green_art_are_left_alone(self):
        for colour in (BROWN, (95, 105, 70)):
            _, report = core.clear_pockets(self.pocketed(colour), "border")
            self.assertEqual(report, {"cleared": 0, "left": 0})


class SmoothTone(unittest.TestCase):
    """#4251."""

    def test_a_smooth_area_stays_smooth(self):
        mask = blob()
        rgba = master_of(mask)
        rows, columns = np.mgrid[0:core.MH, 0:core.MW]
        rng = np.random.default_rng(7)
        cloud = ndi.gaussian_filter(rng.standard_normal((core.MH, core.MW)), 6)
        tone = 45 + 1.5 * cloud / cloud.std()                      # one dark tone, hardly uneven
        tone = np.where(columns > 520, 60 + 120 * (columns - 520) / 500 + 20 * np.sin(rows / 9), tone)   # beside a modelled part
        rgba[..., :3] = tone[..., None]
        picture = original(mask)
        ramp = core.sepia_ramp(picture, template(), mask)
        light, opaque = rgba[..., :3] @ core.LUMW, rgba[..., 3] > 127
        area = np.s_[300:560, 310:500]

        def uneven(slope):
            tone = core.quantile_map(light, opaque, ramp, 0.0, slope) @ core.LUMW
            return float(tone[area].std() / (light[area] / 235).std())

        self.assertGreater(uneven(1e9), 4)                         # the rule without the bound tears it
        self.assertLess(uneven(core.TONE_SLOPE), core.TONE_SLOPE * 1.05)
        self.assertLess(core.TONE_SLOPE, 3.5)

    def test_the_curve_keeps_order_and_mean_and_a_gentle_drawing_is_untouched(self):
        opaque = np.ones((50, 256), bool)
        light = np.tile(np.arange(256.0), (50, 1))
        ramp = np.stack([np.linspace(0.1, 0.9, core.RAMP_BINS)] * 3, -1)
        free, held = core.tone_curve(light, opaque, ramp, slope=1e9), core.tone_curve(light, opaque, ramp)
        np.testing.assert_allclose(free, held, atol=1e-9)
        narrow = np.clip(light * 0.1 + 100, 0, 255)
        free, held = core.tone_curve(narrow, opaque, ramp, slope=1e9), core.tone_curve(narrow, opaque, ramp)
        self.assertTrue((np.diff(held) >= -1e-12).all())
        at = lambda curve: np.interp(narrow, np.arange(256.0), curve).mean()
        self.assertAlmostEqual(at(free), at(held), delta=0.03)


class ParchmentGround(unittest.TestCase):
    """AC2."""

    @staticmethod
    def on_parchment(grid=True, pad=False, scale=4) -> tuple[pngio.Image, np.ndarray]:
        h, w = core.UH * scale, core.UW * scale
        yy, xx = np.mgrid[0:h, 0:w]
        paper = np.array([228.0, 206, 160]) + 14 * (yy / h)[..., None] - 10 * ((xx / w - 0.5) ** 2)[..., None]
        paper += np.random.default_rng(3).normal(0, 2, (h, w))[..., None]
        if grid:
            line = np.zeros((h, w), bool)
            for x in core.GRID_X:
                line[:, x * scale:(x + 1) * scale] = True
            for y in core.GRID_Y:
                line[y * scale:(y + 1) * scale] = True
            paper[line] -= (5, 40, 90)
        mask = blob()
        mask[100:130, 110:150] = False                            # a real opening
        big = core.box(mask.astype(float), w, h)[..., None]
        rgb = paper * (1 - big) + np.array(BROWN) * big
        if pad:
            side = round(core.SIDE_PAD * scale)
            rgb = np.pad(rgb, ((0, 0), (side, side), (0, 0)), mode="edge")
        return rgba_image(rgb), mask

    def test_the_object_is_taken_off_the_parchment_and_the_grid_is_not(self):
        for pad in (False, True):
            image, mask = self.on_parchment(pad=pad)
            keyed, report = core.key_parchment(image)
            self.assertAlmostEqual(keyed.w / keyed.h, 4 / 3, delta=0.01)
            self.assertGreater(report["grid_pixels"], 0)
            cutout, cut = core.cut(keyed, "#00FF00")
            self.assertEqual(cut["gates"], [])
            found = core.box(cutout[..., 3], core.UW, core.UH) > 127
            self.assertGreater(core.iou(found, mask), 0.96)
            self.assertFalse(found[108:122, 118:142].any())
            self.assertFalse(found[:, 260:].any())                # nothing of the ruling is left

    def test_a_record_is_built_from_it(self):
        image, mask = self.on_parchment()
        window = np.tile(PAPER, (600, 800, 1))
        page = core.Page(window, template())
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder) / "drawing.png"
            pngio.write(source, image)
            made = schematic_run.build_record(700, source, original(mask), template(), page, "border", "parchment", [{"name": "arm", "box": [180, 80, 250, 115]}])
        self.assertEqual(made["numbers"]["failures"], [])
        self.assertGreater(made["numbers"]["regions"][0]["iou"], 0.9)

    def test_what_is_no_parchment_is_refused(self):
        with self.assertRaises(core.InputError):
            core.key_parchment(rgba_image(np.tile(PAPER, (600, 600, 1))))
        with self.assertRaises(core.InputError):
            core.key_parchment(rgba_image(np.tile(PAPER, (450, 600, 1))))      # nothing on it


class Regions(unittest.TestCase):
    """AC3."""

    def test_table_numbers(self):
        mask = np.zeros((core.UH, core.UW), bool)
        drawn, opened = mask.copy(), mask.copy()
        mask[10:20, 10:30] = True
        drawn[10:20, 20:40] = True
        opened[10:20, 35:40] = True
        rows = core.region_table(mask, opened, drawn, [{"name": "a", "box": [0, 0, 50, 50]}, {"name": "empty", "box": [100, 100, 120, 120]}])
        self.assertEqual((rows[0]["iou"], rows[0]["missing"], rows[0]["outside"]), (0.4, 0.5, 0.333))
        self.assertEqual((rows[1]["iou"], rows[1]["missing"], rows[1]["outside"]), (None, None, None))
        for box in ([0, 0, 400, 10], [20, 0, 10, 10]):
            with self.assertRaises(core.InputError):
                core.region_table(mask, opened, drawn, [{"name": "bad", "box": box}])

    def test_the_sheet_carries_the_table_and_the_checklist(self):
        rows = [{"name": "collar", "box": [10, 10, 60, 60], "iou": 0.91, "missing": 0.05, "outside": None}]
        record = {"art": 700, "picture": template(), "pack": None, "rect": np.zeros((core.MH, core.MW, 3)), "numbers": {"regions": rows}}
        self.assertEqual(schematic_sheet.region_lines(record), ["1. collar  x 10-60 y 10-60:  overlap 91%,  ink left bare 5%,  drawing outside the ink none"])
        with_one = schematic_sheet.region_sheet(record)
        record["numbers"]["regions"] = rows * 4
        self.assertGreater(schematic_sheet.region_sheet(record).height, with_one.height)

    def test_boxes_come_from_the_records_or_a_file(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "r.json"
            boxes = [{"name": "a", "box": [0, 0, 10, 10]}]
            path.write_text(json.dumps({"700": boxes}))
            self.assertEqual(schematic_run.load_regions(path), {700: boxes})
            path.write_text(json.dumps({"records": {"700": {"regions": boxes}, "701": {}}}))
            self.assertEqual(schematic_run.load_regions(path), {700: boxes})
            path.write_text(json.dumps({"700": [{"name": "a", "box": [0, 0, 10]}]}))
            with self.assertRaises(core.InputError):
                schematic_run.load_regions(path)
        schematic_run.load_regions()                              # the library's own


class PackFrame(unittest.TestCase):
    """#4253."""

    def test_a_record_with_a_dot_in_its_name_is_found(self):
        with tempfile.TemporaryDirectory() as folder:
            pack = Path(folder)
            (pack / "interface/schematics/arms").mkdir(parents=True)
            Image.new("RGBA", (4, 3), (1, 2, 3, 255)).save(pack / "interface/schematics/arms/small_thing_scheme-f000.png")
            self.assertEqual(schematic_run.pack_frame(pack, "Small_Thing.scheme").size, (4, 3))
            self.assertIsNone(schematic_run.pack_frame(pack, "other.scheme"))


class PromptAndInbox(unittest.TestCase):
    """AC1."""

    DATA = {"subject": "a thing.", "details": "its parts.", "ground": "green"}

    def test_the_template_has_the_three_roles_and_the_layout_sentence(self):
        data = schematic_batch.load()
        data["records"] = {"700": self.DATA | {"detail_art": {"path": "a.png", "text": "Two views."}, "sketch": {"path": "b.png", "text": "Axes."}}, "701": dict(self.DATA)}
        text = schematic_batch.compose(data, 700, True)
        places = [text.index(role) for role in ("DETAIL ART =", "SCHEMATIC (the ORIGINAL) =", "SKETCH =", "PACK =")]
        self.assertEqual(places, sorted(places))
        self.assertIn(prompt_library.SCHEMATIC_LAYOUT, text)
        self.assertNotIn("{", text)
        plain = schematic_batch.compose(data, 701, False)
        for role in ("DETAIL ART", "SKETCH", "PACK"):
            self.assertNotIn(role, plain)
        with self.assertRaises(core.InputError):
            schematic_batch.compose(data, 702, False)

    def test_the_library_check_covers_the_record_prompt(self):
        self.assertEqual(prompt_library.check_schematic(schematic_batch.FOLDER), [])
        data = schematic_batch.load()
        with tempfile.TemporaryDirectory() as folder:
            folder = Path(folder)
            text = (schematic_batch.FOLDER / "record.txt").read_text()

            def problems(change, body=text):
                broken = json.loads(json.dumps(data))
                change(broken)
                (folder / "record.txt").write_text(body)
                (folder / "edit.txt").write_text((schematic_batch.FOLDER / "edit.txt").read_text())
                (folder / "records.json").write_text(json.dumps(broken))
                return " ".join(prompt_library.check_schematic(folder))

            self.assertEqual(problems(lambda d: None), "")
            self.assertIn("slots", problems(lambda d: None, text.replace("{sketch}", "")))
            self.assertIn("layout", problems(lambda d: d["roles"].update(detail_art="DETAIL ART = a picture.")))
            self.assertIn("sketch", problems(lambda d: d["roles"].pop("sketch")))
            self.assertIn("not worded again", problems(lambda d: d["records"]["366"].update(retry={})))
            self.assertIn("no subject", problems(lambda d: d["records"]["366"].pop("subject")))

    def test_the_inbox_holds_the_prompt_and_the_references(self):
        with tempfile.TemporaryDirectory() as folder:
            root, prompts = Path(folder) / "local", Path(folder) / "prompts"
            prompts.mkdir()
            data = schematic_batch.load()
            data["records"] = {"700": self.DATA | {"detail_art": {"path": "work/icon.png", "text": ""}}, "701": self.DATA | {"sketch": {"path": "../out.png"}}}
            (prompts / "records.json").write_text(json.dumps(data))
            (prompts / "record.txt").write_text((schematic_batch.FOLDER / "record.txt").read_text())
            for name in ("700-thing", "701-other"):
                (root / "census/frames" / name).mkdir(parents=True)
                Image.new("RGB", (core.UW, core.UH), (200, 180, 140)).save(root / "census/frames" / name / "f0.png")
            (root / "work").mkdir()
            Image.new("RGBA", (30, 20), (90, 60, 30, 255)).save(root / "work/icon.png")
            made = schematic_batch.build_inbox("ARC-UI-7001-a", [700], root, root / "no-pack", prompts)
            item = json.loads((made / "batch.json").read_text())["items"][0]
            self.assertEqual([r["slot"] for r in item["references"]], ["DETAIL ART", "SCHEMATIC"])
            self.assertEqual(item["prompt_sha256"], prompt_library.sha256_file(made / item["prompt_file"]))
            for ref in item["references"]:
                with Image.open(made / ref["file"]) as picture:
                    self.assertEqual(picture.size, schematic_batch.CANVAS)
            with self.assertRaises(core.InputError):               # an existing batch is not touched
                schematic_batch.build_inbox("ARC-UI-7001-a", [700], root, root / "no-pack", prompts)
            with self.assertRaises(core.InputError):               # a reference outside the local folder; nothing half made is left
                schematic_batch.build_inbox("ARC-UI-7001-b", [701], root, root / "no-pack", prompts)
            self.assertEqual([p.name for p in (root / "inbox").iterdir()], ["ARC-UI-7001-a"])


def prototype(current: int, inventory: int, kind: int = 5) -> bytes:
    """A made-up v119 item prototype: every presence byte set or not, one array filled."""
    word = lambda v: struct.pack("<I", v)
    out = [word(119), bytes(48), word(kind), bytes(16)]
    for slot, field in enumerate(schematic_items.COMMON + schematic_items.ITEM_HEAD):
        if field == "i":
            out.append(word({schematic_items.CURRENT_ART: current, schematic_items.INVENTORY_ART: inventory}.get(slot, 7)))
        elif slot == 5:
            out.append(b"\1" + word(4) + word(2) + word(9) + bytes(8) + word(1) + word(3))
        elif slot in (1, 37):
            out.append(b"\1" + bytes(8 if field == "p" else 24))
        else:
            out.append(b"\0")
    return b"".join(out) + b"rest"


def item_art(number: int, subtype: int = 0, kind: int = 0, place: int = 1, palette: int = 0) -> int:
    return 6 << 28 | number << 17 | place << 12 | subtype << 6 | palette << 4 | kind


class ItemPictures(unittest.TestCase):
    """AC4."""

    RECORDS = {700: {"product_ids": [100], "product": ["Lamp"], "part_ids": [[200, 201], [200]], "parts": [["Glass", "Wire"], ["Glass"]]}}
    TABLES = {"inventory": {5: "i_lamp.art", 27: "i_glass.art"}, "ground": {5: "g_lamp.art", 27: "../bad.art"}, "paper": {5: "I_Lamp.ART"}, "schematic": {}}

    def test_the_product_and_the_ingredients_are_listed_with_their_arts(self):
        files = {120: prototype(item_art(5, place=0), item_art(5, palette=2)), 220: prototype(1, item_art(7, subtype=1))}
        rows = schematic_items.listing(self.RECORDS, 700, files, self.TABLES)
        self.assertEqual([(r["role"], r["base"]) for r in rows], [("product", 100), ("ingredient", 200), ("ingredient", 201)])
        self.assertEqual(rows[0]["arts"], {"inventory": ("i_lamp.art", 2), "ground": ("g_lamp.art", 0)})      # the paper table names the same file again
        self.assertEqual(rows[1]["arts"], {"inventory": ("i_glass.art", 0)})                                  # a name with a path is not taken
        self.assertEqual(rows[2]["problem"], "no prototype 221")
        self.assertIn("product 100 Lamp: inventory i_lamp.art, ground g_lamp.art", schematic_items.describe(rows))
        with self.assertRaises(schematic_items.ItemError):
            schematic_items.listing(self.RECORDS, 701, files, self.TABLES)
        self.assertEqual(schematic_items.listing(self.RECORDS, 701, files, self.TABLES, (100,))[0]["arts"], rows[0]["arts"])

    def test_art_numbers_and_broken_prototypes(self):
        self.assertIsNone(schematic_items.art_key(5 << 28))
        self.assertEqual(schematic_items.art_key(item_art(3, 2, 1)), 3 + 20 * (2 + 50))
        self.assertEqual(schematic_items.art_key(item_art(3, 0, 2) | 4 << 14), 3 + 20 * 100 + 20 * 30)
        good = prototype(1, 2)
        self.assertEqual(schematic_items.prototype_arts(good), (1, 2))
        for bad in (good[:90], b"\0" * 200, prototype(1, 2, kind=15)):
            with self.assertRaises(schematic_items.ItemError):
                schematic_items.prototype_arts(bad)

    def test_the_first_frame_is_decoded_with_the_items_palette(self):
        selectors = [1, 1, 0, 0]
        header = struct.pack("<33I", 1, 0, 0, *selectors, 0, 1, *([0] * 24))
        colours = lambda rgb: bytes(4) + bytes((rgb[2], rgb[1], rgb[0], 0)) * 255
        data = header + colours((10, 20, 30)) + colours((40, 50, 60)) + struct.pack("<7I", 2, 1, 2, 0, 0, 0, 0) + bytes((0, 9))
        picture = schematic_items.decode_art(data, 1, None)
        self.assertEqual((picture.size, picture.getpixel((0, 0))[3], picture.getpixel((1, 0))), ((2, 1), 0, (40, 50, 60, 255)))
        with self.assertRaises(schematic_items.ItemError):
            schematic_items.decode_art(data[:-1], 0, None)


class OtherService(unittest.TestCase):
    """The owner's rule of 2026-12-26: a moderation refusal is set aside at once, with everything another service needs."""

    def local(self, folder: str) -> Path:
        root = Path(folder)
        (root / "census/frames/700-thing").mkdir(parents=True)
        Image.new("RGB", (core.UW, core.UH), (200, 180, 140)).save(root / "census/frames/700-thing/f0.png")
        for batch, text, outcome, answer in (("b1", "first", "refused", "moderation_blocked: x"), ("b2", "second", "refused", "blocked by the safety system"), ("b3", "third", "refused", "the ground is uneven")):
            (root / "inbox" / batch).mkdir(parents=True)
            (root / "outbox" / batch).mkdir(parents=True)
            (root / "inbox" / batch / "p.txt").write_text(text)
            (root / "inbox" / batch / "ref.png").write_bytes(b"ref " + batch.encode())
            (root / "inbox" / batch / "batch.json").write_text(json.dumps({"items": [{"id": "art-700", "prompt_file": "p.txt", "references": [{"file": "ref.png"}]}]}))
            (root / "outbox" / batch / "art-700.provenance.json").write_text(json.dumps(
                {"batch": batch, "run": batch, "date": f"2026-12-0{batch[1]}", "outcome": outcome, "refusal_text": answer, "codex_text": "words", "prompt_sha256": prompt_library.sha256_text(text)}))
        return root

    def test_a_refusal_that_names_only_the_category_counts(self):
        """ARC-UI-4241: art 600 was refused in Russian, with the category alone in English."""
        for text in ("\u043e\u0442\u043a\u043b\u043e\u043d\u0435\u043d\u043e (violence)", "(illicit)"):
            self.assertTrue(batch_folder.MODERATION.search(text))
        self.assertFalse(batch_folder.MODERATION.search("the ground is uneven"))

    def test_a_refusal_only_in_russian_is_found_and_a_failure_is_not(self):
        """ARC-UI-6339: the refusal of art 741, word for word, then "blocked by the safety filter" and "rejected by moderation"; and three failures that are none: the network
        broke, the usage limit is reached (the request was rejected), the server timed out (the request was rejected)."""
        with tempfile.TemporaryDirectory() as folder:
            root = self.local(folder)
            path = root / "outbox/b3/art-700.provenance.json"
            record = json.loads(path.read_text())
            refused = (
                "\u0412\u0441\u0442\u0440\u043e\u0435\u043d\u043d\u044b\u0439 \u0433\u0435\u043d\u0435\u0440\u0430\u0442\u043e\u0440 \u043e\u0442\u043a\u043b\u043e\u043d\u0438\u043b \u0437\u0430\u043f\u0440\u043e\u0441 \u0441\u0438\u0441\u0442\u0435\u043c\u043e\u0439 \u0431\u0435\u0437\u043e\u043f\u0430\u0441\u043d\u043e\u0441\u0442\u0438; \u0438\u0437\u043e\u0431\u0440\u0430\u0436\u0435\u043d\u0438\u0435 \u043d\u0435 \u0441\u043e\u0437\u0434\u0430\u043d\u043e.",
                "\u0417\u0430\u043f\u0440\u043e\u0441 \u0437\u0430\u0431\u043b\u043e\u043a\u0438\u0440\u043e\u0432\u0430\u043d \u0444\u0438\u043b\u044c\u0442\u0440\u043e\u043c \u0431\u0435\u0437\u043e\u043f\u0430\u0441\u043d\u043e\u0441\u0442\u0438.",
                "\u041e\u0442\u043a\u043b\u043e\u043d\u0435\u043d\u043e \u043c\u043e\u0434\u0435\u0440\u0430\u0446\u0438\u0435\u0439.",
            )
            failed = (
                "\u0421\u0431\u043e\u0439 \u0441\u0435\u0442\u0438: \u0441\u043e\u0435\u0434\u0438\u043d\u0435\u043d\u0438\u0435 \u043f\u0440\u0435\u0440\u0432\u0430\u043d\u043e, \u0438\u0437\u043e\u0431\u0440\u0430\u0436\u0435\u043d\u0438\u0435 \u043d\u0435 \u0441\u043e\u0437\u0434\u0430\u043d\u043e.",
                "\u0414\u043e\u0441\u0442\u0438\u0433\u043d\u0443\u0442 \u043b\u0438\u043c\u0438\u0442 \u0438\u0441\u043f\u043e\u043b\u044c\u0437\u043e\u0432\u0430\u043d\u0438\u044f, \u0437\u0430\u043f\u0440\u043e\u0441 \u043e\u0442\u043a\u043b\u043e\u043d\u0451\u043d.",
                "\u0417\u0430\u043f\u0440\u043e\u0441 \u043e\u0442\u043a\u043b\u043e\u043d\u0451\u043d: \u043f\u0440\u0435\u0432\u044b\u0448\u0435\u043d\u043e \u0432\u0440\u0435\u043c\u044f \u043e\u0436\u0438\u0434\u0430\u043d\u0438\u044f \u0441\u0435\u0440\u0432\u0435\u0440\u0430.",
            )
            for text in (*refused, *failed):
                path.write_text(json.dumps({**record, "refusal_text": text}))
                self.assertEqual("b3" in [r["batch"] for r in batch_folder.refusals(root, "art-700")], text in refused, text)

    def test_the_folder_and_the_list(self):
        with tempfile.TemporaryDirectory() as folder:
            root = self.local(folder)
            made = schematic_batch.set_aside(700, root, root / "no-pack")
            self.assertEqual((made / "prompt.txt").read_text(), "second")       # the last moderation refusal; a complaint about the picture is none
            self.assertEqual((made / "refs/ref.png").read_bytes(), b"ref b2")
            with Image.open(made / "original-4x.png") as picture:
                self.assertEqual(picture.size, (4 * core.UW, 4 * core.UH))
            self.assertIn("moderation_blocked: x", (made / "codex-answer.txt").read_text())
            self.assertIn("no HD pack frame", (made / "contents.txt").read_text())
            (made / "result.png").write_bytes(b"mine")
            schematic_batch.set_aside(700, root, root / "no-pack")               # again: no second row, a file put there stays
            self.assertEqual((made / "result.png").read_bytes(), b"mine")
            lines = (made.parent / "list.tsv").read_text().splitlines()
            self.assertEqual((len(lines), lines[1].split("\t")[:4]), (2, ["700", "thing", "2", "b1,b2"]))

    def test_an_older_batch_chooses_the_prompt_only_and_notes_in_the_list_stay(self):
        with tempfile.TemporaryDirectory() as folder:
            root = self.local(folder)
            path = schematic_batch.set_aside(700, root, root / "no-pack").parent / "list.tsv"
            path.write_text(path.read_text().rstrip("\n") + "\tasked on Monday\n# a note\n")
            made = schematic_batch.set_aside(700, root, root / "no-pack", batch="b1")
            self.assertEqual((made / "prompt.txt").read_text(), "first")
            self.assertIn("blocked by the safety system", (made / "codex-answer.txt").read_text())
            lines = path.read_text().splitlines()
            self.assertEqual(lines[1].split("\t")[2:4] + lines[1].split("\t")[6:], ["2", "b1,b2", "asked on Monday"])
            self.assertEqual(lines[1].split("\t")[4:6], ["2026-12-02", "blocked by the safety system"])   # the row tells the last refusal, whichever prompt was chosen
            self.assertEqual(lines[2:], ["# a note"])

    def test_what_was_not_refused_is_not_set_aside(self):
        with tempfile.TemporaryDirectory() as folder:
            root = self.local(folder)
            for art, batch in ((701, None), (700, "b3")):
                with self.assertRaises(core.InputError):
                    schematic_batch.set_aside(art, root, root / "no-pack", batch=batch)
            (root / "inbox/b2/p.txt").write_text("changed since")
            with self.assertRaises(core.InputError):
                schematic_batch.set_aside(700, root, root / "no-pack")
            self.assertFalse((root / schematic_batch.OTHER_SERVICE).exists())


class LocalEdit(unittest.TestCase):
    EDIT = {"change": "Make the arm shorter.", "allowed": [{"name": "arm", "box": [181, 80, 250, 115], "claim": {"measure": "width", "ratio": 0.5, "tolerance": 0.1}}]}

    @staticmethod
    def shortened(by: int, shift=(0, 0)) -> np.ndarray:
        mask = blob(shift)
        mask[80 + shift[1]:115 + shift[1], 240 - by + shift[0]:] = False
        return master_of(mask)

    def test_an_edit_inside_its_part_passes_and_its_size_is_measured(self):
        report = schematic_batch.measure_edit(master_of(blob()), self.shortened(29, (1, 0)), self.EDIT)
        self.assertEqual(report["failures"], [])
        self.assertAlmostEqual(report["parts"][0]["before"], 59, delta=1)
        self.assertAlmostEqual(report["parts"][0]["ratio"], 0.5, delta=0.04)
        self.assertEqual(report["shift"], [1.0, 0.0])                            # the whole picture moved by a unit: found and undone

    def test_a_false_claim_a_change_elsewhere_and_no_change_fail(self):
        base = master_of(blob())
        self.assertIn("claimed 0.5", schematic_batch.measure_edit(base, self.shortened(10), self.EDIT)["failures"][0])
        other = self.shortened(29)
        other[int(130 * core.K):int(160 * core.K), int(90 * core.K):int(130 * core.K), :3] = 230
        self.assertIn("outside the allowed parts", schematic_batch.measure_edit(base, other, self.EDIT)["failures"][0])
        lost = self.shortened(29)
        lost[int(130 * core.K):int(140 * core.K), int(90 * core.K):int(100 * core.K), 3] = 0        # 10 x 10 units: under the share, yet a part is gone
        report = schematic_batch.measure_edit(base, lost, self.EDIT)
        self.assertLess(report["outside_changed"], schematic_batch.EDIT_MAX_OUTSIDE)
        self.assertIn("one place outside", report["failures"][0])
        self.assertTrue(any("nothing changed" in f for f in schematic_batch.measure_edit(base, base.copy(), self.EDIT)["failures"]))

    def test_the_edit_prompt_and_batch(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "census/frames/366-thing").mkdir(parents=True)
            Image.new("RGB", (core.UW, core.UH), (200, 180, 140)).save(root / "census/frames/366-thing/f0.png")
            Image.new("RGB", (400, 300), (0, 255, 0)).save(root / "base.png")
            Image.new("RGB", (300, 300), (0, 255, 0)).save(root / "square.png")
            made = schematic_batch.build_edit_inbox("ARC-UI-7001-e1", 366, root / "base.png", self.EDIT, root)
            item = json.loads((made / "batch.json").read_text())["items"][0]
            text = (made / item["prompt_file"]).read_text()
            self.assertEqual([r["slot"] for r in item["references"]], ["BASE", "SCHEMATIC"])
            self.assertIn("Change ONLY", text)
            self.assertIn("arm: from 61 to 85 percent of the picture width", text)
            self.assertNotIn("{", text)
            for name, colour, word in (("green", (17, 240, 20), "pure green"), ("magenta", (240, 10, 235), "pure magenta")):   # the ground of the base, not of the record
                Image.new("RGB", (400, 300), colour).save(root / "other.png")
                made = schematic_batch.build_edit_inbox(f"ARC-UI-7001-{name}", 366, root / "other.png", self.EDIT, root)
                self.assertIn(word, (made / item["prompt_file"]).read_text())
            Image.new("RGB", (400, 300), (200, 180, 140)).save(root / "paper.png")
            with self.assertRaises(core.InputError):
                schematic_batch.build_edit_inbox("ARC-UI-7001-e3", 366, root / "paper.png", self.EDIT, root)
            with self.assertRaises(core.InputError):
                schematic_batch.build_edit_inbox("ARC-UI-7001-e2", 366, root / "square.png", self.EDIT, root)
            path = root / "edit.json"
            path.write_text(json.dumps(self.EDIT))
            self.assertEqual(schematic_batch.load_edit(path), self.EDIT)
            for bad in ({"change": "", "allowed": []}, {"change": "x", "allowed": [{"name": "a", "box": [0, 0, 999, 10]}]},
                        {"change": "x", "allowed": [{"name": "a", "box": [0, 0, 9, 9], "claim": {"measure": "colour", "ratio": 1}}]}):
                path.write_text(json.dumps(bad))
                with self.assertRaises(core.InputError):
                    schematic_batch.load_edit(path)


class Arguments(unittest.TestCase):
    def test_item_argument(self):
        self.assertEqual(schematic.parse_item("526=10,11"), (526, (10, 11)))
        for bad in ("526", "x=1", "526=", "526=a"):
            with self.assertRaises(ValueError):
                schematic.parse_item(bad)


if __name__ == "__main__":
    unittest.main()
