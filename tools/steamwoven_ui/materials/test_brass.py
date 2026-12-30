"""Tests of brass.py (ARC-UI-2934) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import brass  # noqa: E402

COLOUR = np.array([150.0, 112.0, 55.0])


def plate(height: int = 260, width: int = 420, rim: int = 60) -> tuple[np.ndarray, np.ndarray]:
    cover = np.zeros((height, width))
    cover[rim:height - rim, rim:width - rim] = 1
    return np.full((height, width, 3), COLOUR), cover


class BrassTests(unittest.TestCase):
    def test_only_the_brass_changes_and_its_colour_stays(self):
        flat, cover = plate()
        done = brass.worn(flat, cover)
        self.assertTrue(np.array_equal(done[cover == 0], flat[cover == 0]))
        self.assertLess(abs(done[cover == 1].mean(0) - COLOUR).max(), 1.5)
        share = (done[90:-90, 90:-90] @ brass.LUMA).std() / (COLOUR @ brass.LUMA)
        self.assertTrue(0.03 < share < 0.12, share)

    def test_an_upper_or_left_edge_is_lit_and_the_others_are_not(self):
        lit = brass.lit_edge(plate()[1])
        self.assertGreater(lit[61, 100:300].mean(), 0.4)
        self.assertGreater(lit[80:180, 61].mean(), 0.4)
        self.assertLess(lit[-62, 100:300].mean() + lit[80:180, -62].mean(), 0.05)

    def test_a_thin_trim_is_quieter_than_a_wide_plate(self):
        wide, trim = plate(), plate(rim=126)
        spread = [(brass.worn(flat, cover, edge=0)[cover == 1] @ brass.LUMA).std() for flat, cover in (wide, trim)]
        self.assertLess(spread[1], 0.75 * spread[0])

    def test_parts_with_one_origin_share_one_surface(self):
        whole = brass.field((100, 200), (30, 50))
        self.assertTrue(np.array_equal(whole[20:60, 40:90], brass.field((40, 50), (70, 70))))
        self.assertTrue(np.array_equal(brass.field((9, 9)), brass.field((9, 9), (brass.TILE, brass.TILE))))

    def test_the_self_test_passes(self):
        self.assertEqual(brass.self_test(), 0)


if __name__ == "__main__":
    unittest.main()
