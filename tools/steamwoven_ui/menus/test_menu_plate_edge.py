"""Tests of menu_plate_edge.py (ARC-UI-5988) on synthetic plates; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.menus import menu_plate_edge as m  # noqa: E402


def plate(left: bool = True) -> np.ndarray:
    """Even iron with a round end like the menu strip's: concave, wide at the top."""
    rows, columns = np.mgrid[:150, :400]
    mask = (columns < 200) | (np.hypot(columns - 330, rows - 160) > 130) & (columns < 330)
    out = np.dstack([np.full((150, 400, 3), 40.0), np.where(mask, 255.0, 0.0)])
    out[0, :, 3] *= 0.3
    out[-1, :, 3] *= 0.2
    return out if left else out[:, ::-1].copy()


class PlateTests(unittest.TestCase):
    def test_the_left_end_stands_in_its_dark_and_shades_the_wood(self):
        out = m.edged(plate())
        edge = 200 - m.MOVE
        self.assertLess(out[140, edge - 4, :3].max(), 6)
        self.assertAlmostEqual(out[100, 60, 0], 40.0)
        shade = out[140, edge + 2:edge + 30, 3] / 255
        self.assertGreater(shade[0], 0.4)
        self.assertTrue((np.diff(shade) <= 1e-9).all())
        self.assertEqual(shade[-1], 0)

    def test_the_right_end_is_lit_at_its_side_and_dark_under_its_top(self):
        out = m.edged(plate(False))
        first = int((out[135, :, 3] > 200).argmax())
        self.assertGreater(out[135, first + 3, :3].mean(), 80)
        self.assertEqual(out[135, first - 8, 3], 0)
        column = 100
        under = int(np.flatnonzero(out[:, column, 3] > 250).max())
        self.assertLess(out[under - 3, column, :3].max(), 8)

    def test_the_right_tip_at_the_canvas_side_is_lit_and_the_light_ends_over_the_foot(self):
        out = m.edged(plate(False)[:, 70:])        # the tip stands at the canvas's side and the move takes it past it
        self.assertGreater(out[4, 3, :3].mean(), 70)
        self.assertAlmostEqual(out[4, 14, 0], 40.0, delta=1)
        first = int((out[148, :, 3] > 200).argmax())
        self.assertLess(out[148, first:first + 12, :2].max(), 3)

    def test_the_foot_is_black_then_navy_and_the_sides_are_no_edge(self):
        out = m.edged(plate())
        self.assertLess(out[144, 60, :3].max(), 6)
        self.assertGreater(out[149, 60, 2], 20)
        self.assertLess(out[149, 60, 0], 3)
        self.assertEqual(out[141, 60].tolist(), [40, 40, 40, 255])
        self.assertEqual(out[0, 60].tolist(), [40, 40, 40, 255])
        self.assertEqual(out[70, 0].tolist(), [40, 40, 40, 255])

    def test_another_plate_is_refused(self):
        with tempfile.TemporaryDirectory() as folder, self.assertRaises(m.PlateError):
            m.plate_of(Path(folder), "hardware.menu_plate_left")


if __name__ == "__main__":
    unittest.main()
