"""ARC-UI-4488: tab_fit.py on synthetic pictures only (needs numpy, scipy and Pillow: the private venv of `schematic.py`; skipped without them)."""
from __future__ import annotations

import math
import sys
import unittest
from pathlib import Path

try:
    import numpy as np
except ImportError:  # the system python has none
    np = None

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class TabFitTests(unittest.TestCase):
    def render(self, cx: float, cy: float, scale: float, lit: float = 1.0) -> np.ndarray:
        ys, xs = np.mgrid[0:140, 0:140]
        r = np.hypot(xs + 0.5 - cx, ys + 0.5 - cy) / scale
        # a dark gap at 19.3 units, brass from 20.4 (rising) with a bright arc at the upper left, the dome inside
        luma = 40 + 0 * r
        luma = np.where(r < 19.3, 40 - 25 * np.clip((r - 17) / 2.3, 0, 1), luma)
        rise = np.clip((r - 19.3) / 2.4, 0, 1)
        luma = np.where(r >= 19.3, 10 + 90 * rise * (1 + lit * 0.5 * np.cos(np.arctan2(ys + 0.5 - cy, xs + 0.5 - cx) + 2.4)), luma)
        luma = np.where(r > 24.5, 40, luma)
        return np.stack([luma] * 3, axis=2)

    def test_the_circle_fit_finds_a_centre_and_radius(self) -> None:
        from tools.steamwoven_ui.checks import tab_fit as t
        angles = np.linspace(0, 2 * math.pi, 100, endpoint=False)
        points = np.c_[30.25 + 20 * np.cos(angles), 41.5 + 20 * np.sin(angles)]
        x, y, r = t.circle(points)
        self.assertAlmostEqual(x, 30.25, places=6)
        self.assertAlmostEqual(y, 41.5, places=6)
        self.assertAlmostEqual(r, 20.0, places=6)

    def test_the_brass_edge_fit_follows_the_ring_when_it_moves(self) -> None:
        from tools.steamwoven_ui.checks import tab_fit as t
        a = t.edge_fit(self.render(70.0, 70.0, 2.56), (70.5, 69.5), 2.56)
        b = t.edge_fit(self.render(70.5, 70.25, 2.56), (70.0, 70.0), 2.56)
        self.assertAlmostEqual((b[0] - a[0]) / 2.56, 0.5 / 2.56, delta=0.03)
        self.assertAlmostEqual((b[1] - a[1]) / 2.56, 0.25 / 2.56, delta=0.03)
        self.assertAlmostEqual(a[2], b[2], delta=0.03)

    def test_the_shift_between_two_pictures_is_found(self) -> None:
        from tools.steamwoven_ui.checks import tab_fit as t
        base = self.render(70.0, 70.0, 2.56)
        moved = self.render(70.75, 69.5, 2.56)
        dx, dy = t.shift(base, moved, (70.0, 70.0), 2.56, units=22.0)
        self.assertAlmostEqual(dx, 0.75, delta=0.1)
        self.assertAlmostEqual(dy, -0.5, delta=0.1)


if __name__ == "__main__":
    unittest.main()
