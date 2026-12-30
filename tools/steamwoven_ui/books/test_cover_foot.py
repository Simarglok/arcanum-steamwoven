"""Synthetic checks of `cover_foot.py`: a made weave with a pack's join and a rim of stretched threads. No game picture is used."""
from __future__ import annotations

import sys
import unittest
from dataclasses import replace
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

try:
    import numpy as np
    from tools.steamwoven_ui.books import cover_foot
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

    def test_the_cut_does_not_jump_to_a_cheap_place_out_of_reach(self):
        error = np.array([[1, 5, 5, 0], [1, 5, 5, 5], [1, 5, 5, 5.0]])      # the first row's cheapest column leads into dear cloth
        self.assertEqual(cover_foot.cut_line(error).tolist(), [0, 0, 0])
        self.assertEqual(cover_foot.cut_line(error[::-1]).tolist(), [0, 0, 0])      # and the same from below

    def lay(self, join=(0, 3, 0), used=None):
        """A field of noise with a hole of 6 x 10 at row 0, column 40; what stood there stands again at column 80, and a poorer copy at column 100."""
        thread = np.random.default_rng(3).uniform(0.5, 1.5, (6, 120))
        whole = thread[:, 40:50].copy()
        thread[:, 80:90], thread[:, 100:110] = whole, whole + 0.05
        top, left, right = join
        hole = np.ones((6, 10), bool)
        hole[:top], hole[:, :left] = False, False
        if right:
            hole[:, -right:] = False
        thread[:, 40:50][hole] = 9.0
        used = [] if used is None else used
        cover_foot.lay(thread, (0, 6, 40, 50), join, [(0, 0, 60, 110)], used, 5, np.ones((6, 120, 3)))
        return thread[:, 40:50], whole, used

    def test_the_best_fitting_piece_is_laid(self):
        done, whole, used = self.lay()
        self.assertEqual(used, [(0, 80)])
        np.testing.assert_allclose(done[:, 4:], whole[:, 4:], atol=0.02)

    def test_a_piece_is_not_taken_twice(self):
        _, _, used = self.lay(used=[(0, 80)])
        self.assertEqual(used, [(0, 80), (0, 100)])

    def test_each_cut_keeps_the_cloth_it_joins(self):
        for join, kept in (((3, 0, 0), np.s_[0, :]), ((0, 3, 0), np.s_[:, 0]), ((0, 0, 3), np.s_[:, -1])):
            thread = np.ones((12, 120))
            thread[:, 40:52] = 1.0
            thread[:, 60:72] = 2.0                                      # the only source differs everywhere but on the inner line of the join
            thread[2, 60:72] = 1.0 if join[0] else 2.0
            thread[:, 62] = 1.0 if join[1] else thread[:, 62]
            thread[:, 69] = 1.0 if join[2] else thread[:, 69]
            cover_foot.lay(thread, (0, 12, 40, 52), join, [(0, 0, 60, 60)], [], 5, np.ones((12, 120, 3)))
            np.testing.assert_allclose(thread[:, 40:52][kept], 1.0, atol=0.01, err_msg=str(join))
            np.testing.assert_allclose(thread[6:9, 45:47], 2.0, atol=0.01, err_msg=str(join))

    def test_a_fade_gives_way_to_the_drawing(self):
        new = cover_foot.even_foot(self.old, replace(FOOT, fade=(50.0, 70.0)), SCALE)
        np.testing.assert_array_equal(new[:, :200], self.new[:, :200])
        np.testing.assert_array_equal(new[:, 280:], self.old[:, 280:])
        np.testing.assert_allclose(new[:, 239:241].mean(1), (self.old + self.new)[:, 239:241].mean(1) / 2, atol=1.0)

    def test_every_side_is_mended_as_the_lower_one(self):
        turned = {"upper": lambda p: p[::-1], "right": lambda p: p.swapaxes(0, 1), "left": lambda p: p[::-1].swapaxes(0, 1)}
        far = self.old.shape[0] / SCALE
        for side, turn in turned.items():
            rows = {"clean": FOOT.clean, "end": FOOT.end} if side == "right" else {"clean": tuple(far - v for v in FOOT.clean), "end": far - FOOT.end}
            np.testing.assert_array_equal(cover_foot.even_foot(turn(self.old), replace(FOOT, side=side, **rows), SCALE), turn(self.new), side)

    def test_a_dyed_thread_keeps_its_own_colour(self):
        def pale(picture: np.ndarray) -> np.ndarray:                   # bright threads paler than dark ones
            light = picture[..., 0] / np.linspace(60, 30, picture.shape[1])
            out = picture.copy()
            out[..., 2] *= 0.6 + 0.4 * light
            return out
        old, whole = pale(self.old), pale(self.whole)

        def spread(picture: np.ndarray) -> float:                      # how much paler the bright threads of the rim are
            rim = picture[49:56, 20:160]
            blue, bright = rim[..., 2] / rim[..., 0], rim[..., 0] > np.median(rim[..., 0])
            return float(blue[bright].mean() - blue[~bright].mean())
        plain, dyed = (cover_foot.even_foot(old, replace(FOOT, dyed=value), SCALE) for value in (False, True))
        self.assertGreater(spread(dyed), 0.6 * spread(whole))
        self.assertLess(spread(plain), 0.3 * spread(whole))


if __name__ == "__main__":
    unittest.main()
