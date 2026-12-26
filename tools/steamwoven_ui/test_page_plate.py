"""ARC-UI-6102: the plate of the character sheet's three pages, on synthetic arts (no original pixel)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import iron_fill  # noqa: E402
import page_plate as p  # noqa: E402


def plate(height=80, width=90, seed=1) -> np.ndarray:
    """Two flat tones with a little noise: a dark ground and one light patch."""
    out = 40.0 + np.random.default_rng(seed).normal(0, 1.2, (height, width))
    out[25:55, 30:62] += 28
    return np.repeat(out[..., None], 3, -1) * np.array([1.0, 0.98, 1.05])


class PagePlateTests(unittest.TestCase):
    def test_drawn_plate_keeps_the_arts_tone_and_place_and_is_crisp(self):
        art = plate()
        full = p.draw(art, seed=3)
        self.assertEqual(full.shape, (288, 324, 3))
        small = full @ p.LUMA
        inside, outside = small[110:180, 125:205], small[10:70, 10:310]
        self.assertAlmostEqual(inside.mean(), (art[30:50, 35:57] @ p.LUMA).mean(), delta=3)
        self.assertAlmostEqual(outside.mean(), (art[3:19, 3:86] @ p.LUMA).mean(), delta=3)
        across = small[120:170, 90:126]                                     # over the patch's left edge (30 units = 108 px)
        self.assertGreater(np.abs(np.diff(across, axis=1)).max(1).mean(), 5)   # a step inside a pixel or two, not a blur over the 3.6 px of an art's pixel
        self.assertGreater(outside.std(), 1.0)                              # no flat fill

    def test_same_seed_same_plate(self):
        self.assertTrue((p.draw(plate(), seed=3) == p.draw(plate(), seed=3)).all())

    def test_edge_is_bright_at_the_top_and_left_and_black_outside(self):
        art = np.full((325, 235, 3), 45.0)
        art[0], art[1], art[2] = 60, 165, 82
        art[3:, 0:2] = 130
        full = p.edge(np.full((1170, 846, 3), 45.0), art, "skills", seed=1) @ p.LUMA
        self.assertGreater(full[5, 300:500].mean(), 130)
        self.assertGreater(full[400:600, 3].mean(), 105)
        self.assertLess(full[400:600, 835].mean(), 50)
        self.assertLess(full[400:600, 844:].max(), 1)
        self.assertLess(full[0, 0], 1)
        self.assertLess(abs(full[500, 400] - 45), 3)

    def test_cell_lines_are_dark_above_and_light_below(self):
        full = p.cells(np.full((400, 400, 3), 40.0), ((20, 20, 60, 60),), 2, sunk=0.75)[..., 0]
        middle = round(40 * p.K)
        self.assertLess(full[round(21 * p.K), middle], 30)
        self.assertGreater(full[round(59 * p.K), middle], 50)
        self.assertLess(full[middle, round(21 * p.K)], 30)
        self.assertGreater(full[middle, round(59 * p.K)], 50)
        self.assertAlmostEqual(full[middle, middle], 30, delta=0.1)
        self.assertEqual(full[10, 10], 40)

    def test_pits_stay_under_the_buttons_at_both_places(self):
        """The buttons (drawn radius 14.9 at least) stand at the viewer's PageSockets until #6095 and #6096 give them the original's places."""
        now = {(38.12, 34.45), (92.04, 34.35), (146.29, 34.27), (200.38, 34.35), (23.64, 22.48), (50.20, 45.15), (78.45, 23.30), (104.18, 44.12), (131.92, 22.36), (157.90, 44.53), (186.74, 22.21), (214.05, 44.55)}
        for x, y in p.SKILL_PITS + p.TECH_PITS:
            self.assertLess(min(np.hypot(x - a, y - b) for a, b in now) + p.PIT, 14.9 - 0.5)

    def test_iron_fill_gives_texture_repeats_and_refuses_a_hole_at_the_edge(self):
        image = np.random.default_rng(2).normal(60, 5, (90, 90, 3))
        hole = np.zeros((90, 90), bool)
        hole[32:58, 32:58] = True
        first = iron_fill.fill(image, hole, ~hole)
        self.assertTrue((first == iron_fill.fill(image, hole, ~hole)).all())
        self.assertGreater(first[hole].std(), 3.5)                          # a smooth fill (ARC-UI-5969's grey ring) has almost none
        hole[0, 40] = True
        with self.assertRaises(ValueError):
            iron_fill.fill(image, hole, ~hole)


if __name__ == "__main__":
    unittest.main()
