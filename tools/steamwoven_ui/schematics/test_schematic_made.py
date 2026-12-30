"""ARC-UI-6174: the requests and the layout of record pictures that show the made item, on synthetic pictures. No game byte. In the locked venv: `python3 -B tools/steamwoven_ui/schematics/schematic.py self-test`."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.steamwoven_ui.schematics import schematic_core as core, schematic_made as made, schematic_run  # noqa: E402


class Requests(unittest.TestCase):
    def test_every_request_is_whole_and_names_no_absolute_path(self):
        data, known = made.load(), schematic_run.schematic_arts()
        for art, record in data["records"].items():
            with self.subTest(art=art):
                self.assertIn(int(art), known)
                self.assertFalse(Path(record["item"]).is_absolute())
                if record.get("fuse"):
                    with self.assertRaises(ValueError):
                        made.compose(data, int(art))
                    continue
                text = made.compose(data, int(art))
                self.assertNotRegex(text, r"[{}]")
                self.assertNotIn("ORIGINAL", text)
                self.assertTrue(record.get("places") or record.get("cell"))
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

    def test_a_piece_of_the_picture_and_a_whole_cell(self):
        _, mask = made.shape_of(self.cell(places=[{"from": [10, 20, 30, 70], "center": [50, 100], "height": 50}]))
        self.assertEqual(np.flatnonzero(mask[100]).tolist(), list(range(40, 60)))
        self.cell().save(self.root / "cell.png")
        self.assertEqual(np.asarray(self.cell(cell="cell.png")).tolist(), np.asarray(self.cell()).tolist())

    def test_a_fuse_leaves_the_rest_of_the_record_alone(self):
        base = Image.new("RGB", (core.MW, core.MH), (255, 255, 255))
        out = np.asarray(made.fuse(base, [[[200, 200], [300, 100], [400, 300]], [[250, 220], [300, 100]]], [[200, 200]], None, 12.5, 1)).astype(int)
        self.assertLess(out[270:300, 380:410].min(), 200)
        self.assertTrue((out[350:] == 255).all() and (out[:, 450:] == 255).all())

    def test_a_drawing_loses_its_green_ground(self):
        drawing = Image.new("RGB", (40, 30), made.KEY)
        drawing.paste((120, 80, 40), (10, 5, 20, 25))
        rgba = np.asarray(made.unkeyed(drawing))
        self.assertEqual(int((rgba[..., 3] == 255).sum()), 200)
        self.assertEqual(rgba[0, 0].tolist(), [0, 0, 0, 0])

    def test_the_grain_of_a_calmed_strip_is_weaker_and_the_rest_stays(self):
        cutout = np.full((core.MH, core.MW, 4), 160.0)
        cutout[::4, :, :3] = 60
        cutout[..., 3] = 255
        out = made.calm(cutout, [{"name": "band", "along": [[50, 50], [200, 50]], "width": 20}], 1)
        rows = lambda z, y: float(z[y - 24:y + 24, 300:600, 0].mean(1).std())
        self.assertLess(rows(out, 180), 0.6 * rows(cutout, 180))
        self.assertTrue((out[500:] == cutout[500:]).all())
        self.assertTrue((out[..., 3] == 255).all())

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
