"""Synthetic checks of `cover_foot.py`: a made weave with a pack's join and a rim of stretched threads. No game picture is used."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

try:
    import numpy as np
    import cover_foot
except ImportError as error:                     # the private venv of schematic.py
    raise unittest.SkipTest(f"needs numpy and scipy: {error}")

SCALE = 4
LENT = ((2.0, 38.0), (52.0, 98.0))
FOOT = cover_foot.Foot(clean=(4.0, 12.0), end=14.0, rims=(((4.0, 96.0), LENT),), joins=((42.0, 46.0),), lent=LENT)


def weave(height: int = 64, width: int = 400) -> np.ndarray:
    """Threads four pixels apart, brighter to the left, greenish."""
    yy, xx = np.mgrid[0:height, 0:width]
    noise = np.random.default_rng(7).normal(0, 0.05, (height, width))
    light = (1 + 0.4 * np.sin(xx * np.pi / 2 + 0.6) * np.sin(yy * np.pi / 2 + 0.6) + noise) * np.linspace(60, 30, width)
    return light[..., None] * np.array([1.0, 0.95, 0.6])


def damaged() -> np.ndarray:
    cloth = weave()
    cloth[16:48, 168:184] = cloth[16:48, 168:184].mean((0, 1))      # a join without threads
    cloth[48:] = cloth[47]                                          # the last clean row pulled out
    return cloth


def along(picture: np.ndarray, rows: slice) -> float:
    """How much the light changes down a column: 0 for a stretched thread."""
    return float(np.abs(np.diff(picture[rows, 20:380, 0], axis=0)).mean())


class FootTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.old, cls.whole = damaged(), weave()
        cls.new = cover_foot.even_foot(cls.old, FOOT, SCALE)

    def test_the_rim_has_threads_again(self):
        self.assertEqual(along(self.old, slice(48, 56)), 0)
        self.assertGreater(along(self.new, slice(48, 56)), 0.6 * along(self.whole, slice(48, 56)))

    def test_the_join_has_the_weave_beside_it(self):
        contrast = [picture[18:42, 168:184, 0].std() for picture in (self.old, self.new, self.whole)]
        self.assertLess(contrast[0], 0.1)
        self.assertGreater(contrast[1], 0.6 * contrast[2])

    def test_nothing_else_moves(self):
        same = np.ones(self.old.shape[:2], bool)
        same[16:48, 168 - 5:184 + 5] = False
        same[48 - 5:56, 16 - 5:384 + 5] = False
        np.testing.assert_array_equal(self.new[same], self.old[same])

    def test_the_light_and_the_colour_stay_the_places(self):
        for left, right in ((20, 100), (200, 280), (300, 380)):
            np.testing.assert_allclose(self.new[48:56, left:right].mean((0, 1)), self.whole[48:56, left:right].mean((0, 1)), rtol=0.12)

    def test_the_input_is_kept_and_the_result_repeats(self):
        np.testing.assert_array_equal(self.old, damaged())
        np.testing.assert_array_equal(self.new, cover_foot.even_foot(self.old, FOOT, SCALE))

    def test_no_clean_weave_is_refused(self):
        with self.assertRaises(ValueError):
            cover_foot.even_foot(self.old, cover_foot.Foot(clean=(4, 12), end=14, rims=(), joins=((42, 46),), lent=((10, 12),)), SCALE)

    def test_the_cut_takes_the_cheap_way(self):
        error = np.ones((5, 4))
        for row, column in enumerate((0, 1, 2, 2, 3)):
            error[row, column] = 0
        self.assertEqual(cover_foot.cut_line(error).tolist(), [0, 1, 2, 2, 3])


if __name__ == "__main__":
    unittest.main()
