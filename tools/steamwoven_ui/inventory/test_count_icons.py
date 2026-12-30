"""Tests of count_icons.py (ARC-UI-3315) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import io
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import count_icons as ci  # noqa: E402
from tools.steamwoven_ui.kit import fixtures  # noqa: E402

GROUND = (255.0, 0.0, 255.0)


def drawing(colour=(120, 90, 40)) -> np.ndarray:
    picture = np.full((40, 60, 3), GROUND)
    picture[10:30, 20:40] = colour
    return picture


class KeyTests(unittest.TestCase):
    def test_the_ground_goes_and_the_drawing_stays(self):
        cut = ci.keyed(drawing())
        self.assertEqual((cut[0, 0, 3], cut[20, 30, 3]), (0, 1))
        np.testing.assert_allclose(cut[20, 30, :3], (120, 90, 40))

    def test_red_and_blue_violet_paint_is_not_taken_for_the_ground(self):
        for colour in ((215, 95, 95), (90, 85, 140), (150, 30, 40)):
            self.assertGreater(ci.keyed(drawing(colour))[20, 30, 3], 0.9, colour)

    def test_an_edge_pixel_has_no_magenta(self):
        picture = drawing()
        picture[10:30, 19] = (np.array(GROUND) + (120, 90, 40)) / 2
        edge = ci.keyed(picture)[20, 19]
        self.assertTrue(0 < edge[3] < 1)
        np.testing.assert_allclose(edge[:3] / edge[3], (120, 90, 40))


class PlaceTests(unittest.TestCase):
    def test_a_sign_lands_at_its_place_and_size(self):
        cut = ci.keyed(drawing())
        for step in (1, ci.FINE):
            low = ci.reduced(ci.placed(cut, (0.1, 0.1, 1.0, 2.0), (8, 8), step), step)
            np.testing.assert_allclose(low[3:5, 3:5, 3], 1, atol=0.05)
            self.assertAlmostEqual(low[..., 3].sum(), 4, delta=0.1)

    def test_the_places_keep_every_sign_inside_the_part(self):
        self.assertEqual(set(ci.PLACES), set(ci.SIGNS))
        for name, (across, down, x, y) in ci.PLACES.items():
            sheet, (x0, y0, x1, y1), _, _ = ci.SIGNS[name]
            self.assertIn(sheet, ci.SHEETS)
            self.assertGreaterEqual(min(x, y), 0, name)
            self.assertLessEqual(x + (x1 - x0) * across, ci.BOX[2], name)
            self.assertLessEqual(y + (y1 - y0) * down, ci.BOX[3], name)
            self.assertAlmostEqual(across / down, 1, delta=0.1, msg=name)

    def test_the_part_is_the_fixture_of_the_table(self):
        fixture = fixtures.BY_ID[ci.IDENT]
        self.assertEqual((fixture.width, fixture.height, fixture.cut), (ci.BOX[2], ci.BOX[3], True))


class ToneTests(unittest.TestCase):
    def setUp(self):
        self.plane = ci.placed(ci.keyed(drawing()), (0.2, 0.2, 0.0, 0.0), (12, 8))
        self.wood = np.full((8 * ci.FINE, 12 * ci.FINE, 3), 60.0)
        self.shade = ci.shadow_of(self.plane[..., 3])

    def test_the_colours_come_to_the_original(self):
        lit = np.dstack([self.plane[..., :3] * 1.3, self.plane[..., 3]])
        aim = ci.reduced(ci.over(lit, self.shade, self.wood))
        near = ci.reduced(ci.over(ci.corrected(self.plane, aim, self.wood, self.shade), self.shade, self.wood))
        solid = ci.reduced(self.plane)[..., 3] > 0.99
        self.assertTrue(solid.any())
        self.assertLess(np.abs(near - aim)[solid].max(), 3)

    def test_every_paint_takes_its_own_hue_only(self):
        picture = drawing((90, 90, 90))
        picture[10:30, 30:40] = (150, 135, 20)
        plane = ci.placed(ci.keyed(picture), (0.2, 0.2, 0.0, 0.0), (12, 8))
        cast = np.ones(plane.shape[:2] + (3,))
        cast[:, :6 * ci.FINE] = (1.2, 1.0, 0.8)       # the grey is warmer in the original, the yellow is as it was
        aim = ci.reduced(ci.over(np.dstack([plane[..., :3] * cast, plane[..., 3]]), self.shade, self.wood))
        out = ci.corrected(plane, aim, self.wood, self.shade)
        for x, wish in ((4.7, np.array((108, 90, 72))), (7.3, np.array((150, 135, 20)))):
            got = out[4 * ci.FINE, int(x * ci.FINE), :3]
            np.testing.assert_allclose(got / (got @ ci.LUMA), wish / (wish @ ci.LUMA), atol=0.05)

    def test_the_brightness_moves_softly(self):
        aim = ci.reduced(ci.over(self.plane, self.shade, self.wood))
        aim[4, 5] *= 1.4                               # one bright pixel of the original
        row = ci.corrected(self.plane, aim, self.wood, self.shade)[int(4.5 * ci.FINE), 4 * ci.FINE + 4:7 * ci.FINE - 4] @ np.append(ci.LUMA, 0)
        self.assertLess(np.abs(np.diff(row)).max(), 0.12 * (row.max() - row.min()))   # no step at the pixel's edge

    def test_a_false_blue_is_counted(self):
        rgba = np.zeros((426, 138, 4))
        rgba[260:320, 40:80] = (60, 60, 60, 255)
        self.assertEqual(ci.false_hue(rgba, "charges"), 0)
        rgba[270:275, 50:54] = (40, 40, 70, 255)
        self.assertEqual(ci.false_hue(rgba, "charges"), 20)

    def test_the_shadow_darkens_the_wood_and_fades(self):
        shade = ci.reduced(self.shade[..., None])[..., 0]
        self.assertGreater(shade[4, 8], shade[4, 10])
        self.assertLess(shade[0, 11], 0.05)

    def test_the_shadow_moves_right_and_down(self):
        alpha = np.zeros((10 * ci.FINE, 10 * ci.FINE))
        alpha[4 * ci.FINE:6 * ci.FINE, 4 * ci.FINE:6 * ci.FINE] = 1
        shade = ci.reduced(ci.shadow_of(alpha, (1.0, 1.0, 1.0, 0.5))[..., None])[..., 0]
        self.assertGreater(shade[4, 7], 2 * shade[4, 2])
        self.assertGreater(shade[7, 5], 1.5 * shade[2, 5])

    def test_the_master_has_the_kit_size_and_a_clear_corner(self):
        plane = np.zeros((ci.BOX[3] * ci.FINE, ci.BOX[2] * ci.FINE, 4))
        plane[600:700, 200:300] = (120, 90, 40, 1)
        image = ci.master(plane, np.zeros(plane.shape[:2]))
        self.assertEqual(image.size, fixtures.BY_ID[ci.IDENT].master)
        self.assertEqual(image.getpixel((0, 0)), (0, 0, 0, 0))
        self.assertEqual(image.getpixel((75, 195)), (120, 90, 40, 255))


class InputTests(unittest.TestCase):
    def test_another_sheet_and_an_output_outside_local_are_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for file, _ in ci.SHEETS.values():
                (root / file).parent.mkdir(parents=True, exist_ok=True)
                Image.new("RGB", (8, 8)).save(root / file)
            with self.assertRaisesRegex(ci.IconError, "not the sheet"):
                ci.sheet(root, "set")
            with mock.patch("sys.stderr", new_callable=io.StringIO) as said, mock.patch.object(ci, "build") as built:
                self.assertEqual(ci.main(["build", "--local-root", str(root / "outbox"), "--out", folder]), 1)
            built.assert_not_called()
            self.assertIn("must lie below", said.getvalue())

    def test_a_master_that_is_not_there_or_of_another_size_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            with mock.patch("sys.stderr", new_callable=io.StringIO) as said:
                self.assertEqual(ci.main(["measure", str(Path(folder) / "none.png"), "--local-root", folder]), 1)
            self.assertIn("not found", said.getvalue())
            with mock.patch.object(ci, "ground", return_value=(None, None)), self.assertRaisesRegex(ci.IconError, "the master is"):
                ci.measure(Image.new("RGBA", (8, 8)), Path(folder))


if __name__ == "__main__":
    unittest.main()
