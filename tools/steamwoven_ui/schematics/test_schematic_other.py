"""ARC-UI-6178: the requests for another image service and the way back, on synthetic pictures. No game byte. In the locked venv: `python3 -B tools/steamwoven_ui/schematics/schematic.py self-test`."""
from __future__ import annotations

import re
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.steamwoven_ui.schematics import schematic, schematic_other as other, schematic_run  # noqa: E402

BOX = re.compile(r"x (\d\.\d+) to (\d\.\d+), y (\d\.\d+) to (\d\.\d+)")
POINT = re.compile(r"\((\d\.\d+), (\d\.\d+)\)")
GREEN = (0, 255, 0)


def picture(size=(1448, 1086), ground=GREEN) -> Image.Image:
    out = Image.new("RGB", size, ground)
    out.paste((120, 80, 40), (size[0] // 4, size[1] // 4, size[0] // 2, size[1] // 2))
    return out


class Requests(unittest.TestCase):
    def test_every_request_is_whole_and_its_places_lie_in_the_picture(self):
        data = other.load()
        known = schematic_run.schematic_arts()
        slugs = [r["slug"] for r in data["records"].values()]
        self.assertEqual(len(set(slugs)), len(slugs))
        for art, record in data["records"].items():
            with self.subTest(art=art):
                self.assertIn(int(art), known)
                self.assertTrue(set(record["samples"]) <= set(known) - {int(a) for a in data["records"]})
                self.assertEqual(len(record["samples"]), 3)
                text = other.compose(data, int(art))
                self.assertNotRegex(text, r"[{}]")
                self.assertEqual(text.count("\nImage "), len(other.roles(record)))
                self.assertIn(f"The hand of image {len(other.roles(record))}:", text)      # STYLE is the last one
                for part in record["parts"]:
                    for x0, x1, y0, y1 in BOX.findall(part):
                        self.assertTrue(0 <= float(x0) < float(x1) <= 1 and 0 <= float(y0) < float(y1) <= 1, part)
                    for x, y in POINT.findall(part):
                        self.assertTrue(0 <= float(x) <= 1 and 0 <= float(y) <= 1, part)

    def test_a_record_without_an_item_numbers_the_other_images_without_a_gap(self):
        data = other.load()
        art = next(a for a, r in data["records"].items() if not r.get("attach_item", True))
        self.assertIn("Image 3, STYLE", other.compose(data, int(art)))
        self.assertNotIn("ITEM", other.compose(data, int(art)))

    def test_the_list_names_the_twin_picture(self):
        data = other.load()
        self.assertEqual(other.list_rows(data), [])                  # every picture is accepted: none is asked for, nor is a twin of one
        for twin, source in data["same_picture"].items():
            del data["records"][str(source)]["done"]
            rows = {row[0]: row for row in other.list_rows(data)}
            self.assertEqual(set(rows), {str(source), twin})
            self.assertIn(str(source), rows[twin][3])
            data["records"][str(source)]["done"] = "ARC-UI-6347"


class Sheets(unittest.TestCase):
    def test_the_layout_loses_paper_and_grid_and_keeps_the_object_at_its_place(self):
        from tools.steamwoven_ui.schematics.test_schematic import template
        page = template()
        drawn = page.copy()
        drawn[60:120, 100:200] *= 0.4
        light = np.asarray(other.cleaned(np.clip(drawn, 0, 255), page).convert("L"), float)
        self.assertEqual(light.shape, (900, 1200))
        self.assertLess(light[260:460, 430:790].max(), 150)
        self.assertEqual(light[600:, :].min(), 255)

    def test_the_item_sheet_holds_one_to_three_pictures(self):
        with tempfile.TemporaryDirectory() as folder:
            paths = []
            for n, size in enumerate(((90, 30), (30, 90), (60, 40))):
                paths.append(Path(folder) / f"{n}.png")
                Image.new("RGBA", size, (200, 0, 0, 255)).save(paths[-1])
                sheet = np.asarray(other.item_sheet(paths))
                self.assertEqual(sheet.shape, (900, 1200, 3))
                self.assertGreater((sheet[..., 1] < 50).mean(), 0.1)
            with self.assertRaises(ValueError):
                other.item_sheet([])


class Pack(unittest.TestCase):
    def test_a_second_pack_keeps_results_and_a_prompt_changed_by_hand(self):
        from tools.steamwoven_ui.schematics.test_schematic import template
        page, data = template(), other.load()
        art = 520
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            raw, frame, out = root / other.RAW / str(art), root / "frame.png", root / other.PACK
            raw.mkdir(parents=True)
            (root / "masters").mkdir()
            Image.fromarray(page.astype(np.uint8)).save(frame)
            for name in ("original-1x.png", "item-product-1-inventory-1x.png", "item-ingredient-2-inventory-1x.png"):
                Image.new("RGBA", (60, 40), (90, 60, 30, 255)).save(raw / name)
            for name in ("contents.txt", "prompt.txt", "codex-answer.txt"):
                (raw / name).write_text(name, encoding="utf-8")
            for sample in data["records"][str(art)]["samples"]:
                Image.new("RGB", (1062, 810), "white").save(root / "masters" / f"{other.masters()[sample]}.png")
            with mock.patch.object(schematic_run, "common_page", return_value=(page, page, 134)), mock.patch.object(schematic_run, "frame_path", return_value=frame):
                self.assertEqual(other.pack({art}, root, out), 0)
                made = out / "520-elephant-gun"
                self.assertEqual(sorted(p.name for p in (made / "attach").iterdir()), ["1-layout.png", "2-original.png", "3-item.png", "4-style.png"])
                self.assertEqual((made / "prompt.txt").read_text(encoding="utf-8"), other.compose(data, art))
                self.assertEqual((made / "refused" / "prompt.txt").read_text(encoding="utf-8"), "prompt.txt")
                self.assertTrue((made / "more" / "item-ingredient-2-inventory-1x.png").is_file())
                (out / "results" / "520.png").write_bytes(b"mine")
                (made / "prompt.txt").write_text("changed", encoding="utf-8")
                other.pack({art}, root, out)
                self.assertEqual((made / "prompt.txt").read_text(encoding="utf-8"), "changed")
                self.assertEqual((out / "results" / "520.png").read_bytes(), b"mine")
                other.pack({art}, root, out, new_prompts=True)
                self.assertEqual((made / "prompt.txt").read_text(encoding="utf-8"), other.compose(data, art))


class WayBack(unittest.TestCase):
    def test_a_rounded_format_and_a_noisy_ground_become_a_plain_drawing(self):
        noisy = np.asarray(picture((1184, 864), (3, 250, 4))).astype(int)
        noisy = noisy + np.random.default_rng(1).integers(-4, 5, noisy.shape)
        out = other.plain_drawing(Image.fromarray(np.clip(noisy, 0, 255).astype(np.uint8)))
        self.assertEqual(out.size, (1184, 888))
        self.assertEqual(len(np.unique(np.asarray(out)[:100].reshape(-1, 3), axis=0)), 1)

    def test_a_transparent_ground_becomes_green(self):
        rgba = picture().convert("RGBA")
        pixels = np.asarray(rgba).copy()
        pixels[(pixels[..., :3] == GREEN).all(-1)] = 0
        self.assertEqual(other.plain_drawing(Image.fromarray(pixels, "RGBA")).getpixel((0, 0)), GREEN)

    def test_another_format_or_ground_is_refused(self):
        with self.assertRaisesRegex(ValueError, "not 4:3"):
            other.plain_drawing(picture((1024, 1024)))
        with self.assertRaisesRegex(ValueError, "not green"):
            other.plain_drawing(picture(ground=(255, 255, 255)))

    def test_the_match_of_the_contour_is_told_in_numbers(self):
        line = other.match_line("520", {"shape": {"iou": 0.8756, "outline_recall": 0.874, "contour_recall": 0.95, "shift": [0, 0.25]}, "fit": {"sx": 0.998, "sy": 0.993, "tx": 0, "ty": -0.25}})
        self.assertIn("overlap 0.876", line)
        self.assertIn("scale 0.998 0.993", line)
        self.assertIn("not built", other.match_line("520", {"failures": ["x"]}))

    def test_results_are_built_with_the_twin_and_a_bad_one_does_not_stop_the_others(self):
        twin, source = next(iter(other.load()["same_picture"].items()))
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            results = root / "results"
            results.mkdir()
            picture().save(results / f"{source}.jpg")
            picture((500, 500)).save(results / "520.png")
            (results / "note.txt").write_text("x")
            with mock.patch.object(schematic, "main", return_value=0) as build:
                self.assertEqual(other.take_back(set(), root, results, root / "out"), 2)
            command = build.call_args[0][0]
            records = [command[i + 1].partition("=")[0] for i, word in enumerate(command) if word == "--record"]
            self.assertEqual(records, [str(source), twin])
            self.assertTrue((root / "out" / "1" / "drawings" / f"{source}.png").is_file())
            with mock.patch.object(schematic, "main") as build:         # a bad picture of an art that had a good result: nothing old in its new folder
                picture((500, 500)).save(results / f"{source}.jpg")
                self.assertEqual(other.take_back({source}, root, results, root / "out"), 2)
            build.assert_not_called()
            self.assertEqual(list((root / "out" / "2" / "drawings").iterdir()), [])
            picture().save(results / f"{source}.png")
            with self.assertRaisesRegex(ValueError, "two results"):
                other.found_results(results, set())
            with self.assertRaisesRegex(ValueError, "no result"):
                other.take_back({521}, root, results, root / "out")


class Acceptance(unittest.TestCase):
    def test_the_page_is_paper_times_ink_minus_ruling_and_a_close_up_shows_its_part(self):
        from tools.steamwoven_ui.schematics import schematic_page as page
        paper, grid = np.full((1374, 1920, 4), 200, np.uint8), np.zeros((1374, 1920, 4), np.uint8)
        grid[..., :3], grid[..., 3] = 40, 128
        ink = np.full((810, 1062, 3), 255, np.uint8)
        ink[:, 531:] = 128
        whole = page.on_page(ink, paper, grid, (0, 0, 295, 225), 1.0)
        self.assertEqual(whole.shape, (225, 295, 3))
        self.assertAlmostEqual(whole[100, 50, 0], 200 - 40 * 128 / 255, delta=0.01)
        self.assertAlmostEqual(whole[100, 250, 0], 200 * 128 / 255 - 40 * 128 / 255, delta=0.01)
        picture = np.zeros((225, 295, 3))
        close = page.row("520 X", picture, ink, paper, grid, (140, 100, 20, 10))
        self.assertLessEqual(close.width, 1300)
        right = np.asarray(close, float)[page.HEAD + 20, close.width // 2 + page.GAP:, 0]
        self.assertGreater(right[50], right[-50] + 80)

    def test_the_sheets_hold_three_rows_and_a_wrong_close_up_is_refused(self):
        from tools.steamwoven_ui.schematics import schematic_page as page
        with tempfile.TemporaryDirectory() as folder:
            made = page.write([Image.new("RGB", (100, 50))] * 4, [Image.new("RGB", (90, 20))], Path(folder))
            self.assertEqual([Image.open(p).size for p in made], [(100, 170), (100, 50)])
            with self.assertRaisesRegex(ValueError, "one a sheet"):
                page.write([Image.new("RGB", (100, 50))], [Image.new("RGB", (90, 20))] * 2, Path(folder))
        self.assertEqual(other.parse_close("618=200,20,90,110"), (618, (200, 20, 90, 110)))
        for bad in ("618", "618=1,2,3", "618=280,0,30,10", "618=0,0,0,5"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                other.parse_close(bad)


if __name__ == "__main__":
    unittest.main()
