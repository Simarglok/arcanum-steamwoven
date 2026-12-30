"""ARC-UI-5992: the menu strip's ring made from the original's picture. Synthetic pictures only. Run with the private venv (numpy, scipy, Pillow); without it the module is skipped (GitHub has none)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

try:
    import numpy as np
    from PIL import Image
    from tools.steamwoven_ui.checks import centring_check
    from tools.steamwoven_ui.shared import fit, pngio
    from tools.steamwoven_ui.menus import menu_dome, menu_ring_build as build
except ImportError as error:
    raise unittest.SkipTest(f"needs the private venv: {error}") from error


def light(value=(120.0, 80.0, 45.0)) -> np.ndarray:
    rows = int(round((build.SEEN[1] - build.SEEN[0]) / build.STEP)) + 1
    return np.ones((rows, build.TURNS, 1)) * np.array(value)


class MenuRingTests(unittest.TestCase):
    def test_the_opening_is_a_clean_circle_on_the_dome(self):
        part = build.ring(light())
        self.assertEqual(part.shape, (258, 258, 4))
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "ring.png"
            Image.fromarray(part.round().astype(np.uint8), "RGBA").save(path)
            x, y = centring_check.opening(pngio.read(path), pocket_only=True)
        self.assertAlmostEqual(x * 258, build.OPENING[0], delta=0.05 * build.PER_UNIT)
        self.assertAlmostEqual(y * 258, build.OPENING[1], delta=0.05 * build.PER_UNIT)
        self.assertEqual(build.DOME, menu_dome.CENTRE)
        self.assertEqual(fit.MENU_RING, build.PART)
        self.assertIn(build.PART, centring_check.POCKET_RINGS)

    def test_the_brass_ends_inside_the_canvas(self):
        alpha = build.ring(light())[..., 3]
        self.assertEqual(max(alpha[0].max(), alpha[-1].max(), alpha[:, 0].max(), alpha[:, -1].max()), 0)
        ys, xs = np.nonzero(alpha > 127)
        self.assertAlmostEqual((xs.min() + xs.max() + 1) / 2, build.MIDDLE[0], delta=0.6)
        self.assertAlmostEqual((ys.min() + ys.max() + 1) / 2, build.MIDDLE[1], delta=0.6)
        self.assertAlmostEqual((xs.max() - xs.min() + 1) / 2, build.OUTER * build.PER_UNIT, delta=0.8)

    def test_the_part_is_lighter_where_the_viewer_casts_the_buttons_shadow(self):
        part, shade = build.ring(light(), wear=0.0), build.dome_shade()
        middle = [int(v) for v in build.MIDDLE]
        reach = int(32 * build.PER_UNIT / 2 ** 0.5)
        low, high = (middle[1] + reach, middle[0] + reach), (middle[1] - reach, middle[0] - reach)
        self.assertGreater(shade[low], 0.5)
        self.assertLess(shade[high], 0.1)
        for place in (low, high):
            self.assertAlmostEqual(part[place][0] * (1 - shade[place]), 120, delta=4.0)

    def test_the_light_of_a_picture_comes_back_as_a_ring_of_its_colours(self):
        size = build.PIECE
        yy, xx = np.mgrid[:size, :size] + 0.5
        turn = np.arctan2(yy - build.PAD - build.CENTRE[1], xx - build.PAD - build.CENTRE[0])
        picture = (100 + 60 * np.cos(turn + 3 * np.pi / 4))[..., None] * np.array([1.0, 0.7, 0.4])
        part = build.ring(build.light_of(picture))
        want = build.bands(picture, (build.PAD + build.CENTRE[0], build.PAD + build.CENTRE[1]), 1.0)
        have = build.bands(build.seen(part), tuple(v / build.PER_UNIT for v in build.MIDDLE), build.PER_UNIT)
        self.assertLess(np.abs(want - have)[:3].max(), 4.0)
        self.assertGreater(have[3, 0], have[1, 0] + 30, "the light is at the left")


if __name__ == "__main__":
    unittest.main()
