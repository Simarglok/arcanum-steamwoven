"""ARC-UI-6347: the two-field request of a refused schematic record and the way back, on synthetic pictures. No game byte. In the locked venv: `python3 -B tools/steamwoven_ui/schematics/schematic.py self-test`."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.steamwoven_ui.schematics import schematic_other as other, schematic_pair as pair  # noqa: E402

GREEN, BROWN = (0, 255, 0), (120, 80, 40)
WIDTH, HEIGHT = pair.SIZE


def result(upper=(100, 100, 900, 780), lower=(200, 900, 800, 1380), size=pair.SIZE) -> Image.Image:
    out = Image.new("RGB", pair.SIZE, GREEN)
    out.paste(BROWN, upper)
    out.paste((60, 60, 60), lower)
    return out.resize(size, Image.NEAREST)


class Requests(unittest.TestCase):
    def test_every_refused_record_has_a_whole_request(self):
        pairs, records = pair.load(), other.load()
        self.assertEqual(set(pairs["records"]), set(records["records"]))
        self.assertFalse({str(s) for s in pairs["samples"]} & set(records["records"]))
        for art in pairs["records"]:
            with self.subTest(art=art):
                record = pair.merged(int(art), pairs, records)
                text = pair.compose(record)
                self.assertNotRegex(text, r"[{}]")
                self.assertIn(record["title"], text)
                self.assertIn(record["companion"]["text"], text)
                self.assertEqual(record["samples"], pairs["samples"])
                self.assertEqual("\nDETAIL = " in text, record.get("attach_item", True))       # an emblem has no item to show
                for name in [record["companion"]["picture"], *record.get("detail", [])]:
                    self.assertFalse(Path(name).is_absolute() or ".." in Path(name).parts, name)

    def test_a_record_without_a_description_is_refused(self):
        with self.assertRaisesRegex(ValueError, "no entry"):
            pair.merged(1, pair.load(), other.load())


class Fields(unittest.TestCase):
    def test_the_sheet_holds_the_record_above_and_the_second_picture_inside_its_room(self):
        item = Image.new("RGBA", (400, 300), (0, 0, 0, 0))
        item.paste((90, 60, 200, 255), (50, 100, 350, 160))
        for turn in (0, 90):
            sheet = np.asarray(pair.layout(Image.new("RGB", other.SHEET, BROWN), item, turn)).astype(int)
            self.assertEqual(sheet.shape, (HEIGHT, WIDTH, 3))
            self.assertTrue((sheet[:pair.FIELD] == BROWN).all())
            rows, columns = np.nonzero((sheet[pair.FIELD:] < 200).any(axis=-1))
            x0, y0, x1, y1 = pair.ROOM
            self.assertTrue(x0 <= columns.min() and columns.max() < x1 and y0 <= rows.min() + pair.FIELD and rows.max() + pair.FIELD < y1)
            self.assertEqual(np.ptp(rows) > np.ptp(columns), turn == 90)

    def test_an_empty_second_picture_is_refused(self):
        with self.assertRaisesRegex(ValueError, "empty"):
            pair.layout(Image.new("RGB", other.SHEET, "white"), Image.new("RGBA", (40, 40), (0, 0, 0, 0)))


class Cut(unittest.TestCase):
    def test_the_upper_field_comes_back_at_its_place_in_any_size(self):
        for size in (pair.SIZE, (1536, 2048)):
            field = pair.upper_field(result(size=size))
            self.assertAlmostEqual(field.width / field.height, 4 / 3, delta=0.003)
            rows, columns = np.nonzero((np.asarray(field) != GREEN).any(axis=-1))
            scale = size[0] / WIDTH
            self.assertAlmostEqual(columns.min() / scale, 100, delta=1)
            self.assertAlmostEqual(rows.max() / scale, 779, delta=1)

    def test_a_lower_object_that_reaches_into_the_upper_field_is_taken_off(self):
        pixels = np.asarray(pair.upper_field(result(lower=(200, 800, 800, 1380))))
        self.assertTrue((pixels[790:] == GREEN).all())
        self.assertTrue((pixels[700, 500] == BROWN).all())

    def test_what_cannot_be_divided_is_refused(self):
        with self.assertRaisesRegex(ValueError, "no empty ground"):
            pair.upper_field(result(upper=(100, 100, 900, 1000)))
        with self.assertRaisesRegex(ValueError, "below its field"):
            pair.upper_field(result(upper=(100, 100, 900, 840)))
        with self.assertRaisesRegex(ValueError, "not 3:4"):
            pair.upper_field(result().resize((1000, 1000)))
        with self.assertRaisesRegex(ValueError, "not green"):
            pair.upper_field(Image.new("RGB", pair.SIZE, "white"))


if __name__ == "__main__":
    unittest.main()
