"""ARC-UI-4480 (with #4251 to #4254): synthetic-picture tests of the schematic tool's shape, cut and tone rules, the parchment ground, the region table and the Codex batch.
No game byte. In the locked venv: `python3 -B tools/steamwoven_ui/schematic.py self-test`."""
from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))

import pngio  # noqa: E402
import prompt_library  # noqa: E402
import schematic_batch  # noqa: E402
import schematic_core as core  # noqa: E402
import schematic_run  # noqa: E402
import schematic_sheet  # noqa: E402
from test_schematic import BROWN, PAPER, blob, drawing, master_of, original, template  # noqa: E402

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


class KeyPockets(unittest.TestCase):
    """#4254."""

    def pocketed(self, colour, box=(200, 212, 200, 230)) -> pngio.Image:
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
            self.assertTrue((pixels[202:210, 202:228, :3] == GREEN).all(), colour)
            self.assertTrue((pixels[195:199, 202:228, :3] == BROWN).all(), colour)
        cutout, report = core.cut(self.pocketed((150, 235, 130)))
        self.assertEqual(report["gates"], [])
        self.assertLess(cutout[round(206 / 450 * core.MH), round((215 - 5) / 590 * core.MW), 3], 30)

    def test_a_large_key_coloured_area_fails_instead(self):
        _, report = core.cut(self.pocketed((120, 200, 110), (150, 300, 200, 350)))
        self.assertEqual(report["pockets"]["cleared"], 0)
        self.assertTrue(any("key-coloured area" in g for g in report["gates"]))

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
            made = schematic_batch.build_inbox("ARC-UI-1-a", [700], root, root / "no-pack", prompts)
            item = json.loads((made / "batch.json").read_text())["items"][0]
            self.assertEqual([r["slot"] for r in item["references"]], ["DETAIL ART", "SCHEMATIC"])
            self.assertEqual(item["prompt_sha256"], prompt_library.sha256_file(made / item["prompt_file"]))
            for ref in item["references"]:
                with Image.open(made / ref["file"]) as picture:
                    self.assertEqual(picture.size, schematic_batch.CANVAS)
            with self.assertRaises(core.InputError):               # an existing batch is not touched
                schematic_batch.build_inbox("ARC-UI-1-a", [700], root, root / "no-pack", prompts)
            with self.assertRaises(core.InputError):               # a reference outside the local folder; nothing half made is left
                schematic_batch.build_inbox("ARC-UI-1-b", [701], root, root / "no-pack", prompts)
            self.assertEqual([p.name for p in (root / "inbox").iterdir()], ["ARC-UI-1-a"])


if __name__ == "__main__":
    unittest.main()
