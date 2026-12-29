"""ARC-UI-6174: the requests and the layout of record pictures that show the made item, on synthetic pictures. No game byte. In the locked venv: `python3 -B tools/steamwoven_ui/schematic.py self-test`."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))

import schematic_core as core  # noqa: E402
import schematic_made as made  # noqa: E402
import schematic_run  # noqa: E402


class Requests(unittest.TestCase):
    def test_every_request_is_whole_and_names_no_absolute_path(self):
        data, known = made.load(), schematic_run.schematic_arts()
        for art, record in data["records"].items():
            with self.subTest(art=art):
                self.assertIn(int(art), known)
                text = made.compose(data, int(art))
                self.assertNotRegex(text, r"[{}]")
                self.assertNotIn("ORIGINAL", text)
                self.assertTrue(record["places"])
                self.assertFalse(Path(record["item"]).is_absolute())
        with self.assertRaises(ValueError):
            made.compose(data, 1)


class Layout(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        item = Image.new("RGBA", (60, 80), (0, 0, 0, 0))
        item.paste((90, 60, 30, 255), (10, 20, 50, 70))              # 40 x 50 inside a clear border
        item.save(self.root / "item.png")

    def cell(self, **more):
        return made.layout({"records": {"5": {"item": "item.png", "places": [{"center": [100, 80], "height": 100}], **more}}}, 5, self.root)

    def test_the_item_lies_at_its_place_and_size(self):
        ink, mask = made.shape_of(self.cell())
        rows, columns = np.flatnonzero(mask.any(1)), np.flatnonzero(mask.any(0))
        self.assertEqual((rows[0], rows[-1]), (30, 129))
        self.assertEqual((columns[0], columns[-1]), (60, 139))
        self.assertEqual(mask.shape, (core.UH, core.UW))
        self.assertGreater(ink[80, 100], 0.3)
        self.assertEqual(ink[5, 5], 0)

    def test_a_piece_and_a_cord_are_added(self):
        _, mask = made.shape_of(self.cell(places=[{"from": [10, 20, 30, 70], "center": [50, 100], "height": 50}], cord={"width": 4, "lines": [[[200, 20], [210, 60], [200, 100]]]}))
        self.assertEqual(np.flatnonzero(mask[100]).tolist(), [*range(40, 60), *np.flatnonzero(mask[100])[20:]])
        self.assertTrue(mask[60, 209])

    def test_a_drawing_loses_its_green_ground(self):
        drawing = Image.new("RGB", (40, 30), made.KEY)
        drawing.paste((120, 80, 40), (10, 5, 20, 25))
        rgba = np.asarray(made.unkeyed(drawing))
        self.assertEqual(int((rgba[..., 3] == 255).sum()), 200)
        self.assertEqual(rgba[0, 0].tolist(), [0, 0, 0, 0])

    def test_a_shaded_part_alone_gets_darker(self):
        cutout = np.full((core.MH, core.MW, 4), 200.0)
        out = made.shade(cutout, [{"name": "neck", "box": [0, 0, 295, 100], "gain": 0.5}])
        self.assertAlmostEqual(out[100, 500, 0], 100, 1)
        self.assertAlmostEqual(out[600, 500, 0], 200, 1)
        self.assertEqual(out[100, 500, 3], 200)

    def test_the_grain_of_a_calmed_strip_is_weaker_and_the_rest_stays(self):
        cutout = np.full((core.MH, core.MW, 4), 160.0)
        cutout[::4, :, :3] = 60
        cutout[..., 3] = 255
        out = made.calm(cutout, [{"name": "band", "along": [[50, 50], [200, 50]], "width": 20}], 1)
        rows = lambda z, y: float(z[y - 24:y + 24, 300:600, 0].mean(1).std())
        self.assertLess(rows(out, 180), 0.6 * rows(cutout, 180))
        self.assertTrue((out[500:] == cutout[500:]).all())
        self.assertTrue((out[..., 3] == 255).all())

    def test_a_vial_gets_a_lip_and_light_from_the_left(self):
        cutout = np.zeros((core.MH, core.MW, 4))
        cutout[139:440, 253:305] = cutout[440:740, 221:340] = (110, 80, 50, 255)
        out = made.finish_vials(cutout, [{"neck": [253, 305], "glass": [221, 340], "liquid": [245, 327], "top": 139, "level": 455, "floor": 716}], 1)
        self.assertGreater(out[133, 279, 3], 200)
        self.assertEqual(out[120, 279, 3], 0)
        light = out[480:640, :, 0].mean(0)
        self.assertGreater(light[252:260].mean(), 1.3 * light[300:335].mean())

    def test_a_wire_and_a_cross_hatch_stay_in_their_places(self):
        cutout = np.full((core.MH, core.MW, 4), 150.0)
        cutout[..., 3] = 255
        wired = made.wires(cutout, [{"name": "rod", "along": [[100, 100], [100, 200]], "width": 8}])
        self.assertGreater(wired[150, 98:101, 0].max(), 200)
        self.assertTrue((wired[:, 120:, 0] == 150).all())
        hatched = made.cross_hatch(cutout, [{"name": "face", "polygon": [[300, 300], [500, 300], [500, 500], [300, 500]], "even": 1, "keep": 1, "density": 0.02, "angles": [30, -60]}], 1)
        self.assertGreater(hatched[320:480, 320:480, 0].std(), 5)
        self.assertTrue(np.allclose(hatched[600:, :, 0], 150))

    def test_the_upper_cell_is_four_to_three(self):
        page = Image.new("RGB", (1086, 1448))
        page.paste((9, 9, 9), (0, 820, 1086, 1448))
        cell = made.upper_cell(page)
        self.assertEqual(cell.size, (1086, 814))
        self.assertEqual(np.asarray(cell).max(), 0)


if __name__ == "__main__":
    unittest.main()
