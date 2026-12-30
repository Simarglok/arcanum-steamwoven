"""Tests of rag_paper.py (ARC-UI-5793): the look the owner chose, as numbers; run with the private venv of schematic.py (numpy, scipy)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import rag_paper as paper  # noqa: E402

SHAPE = (360, 480)


class PaperTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.grain = paper.grain(SHAPE, 626)

    def test_the_same_seed_gives_the_same_paper_and_another_seed_another(self):
        self.assertTrue(np.array_equal(self.grain, paper.grain(SHAPE, 626)))
        self.assertLess(abs(np.corrcoef(self.grain.ravel(), paper.grain(SHAPE, 763).ravel())[0, 1]), 0.05)

    def test_the_finest_grain_is_the_strongest(self):
        """Bumps of 5 to 10 px made the paper look like leather to the owner."""
        steps = [self.grain] + [ndi.gaussian_filter(self.grain, s) for s in (0.7, 1.4, 2.8, 5.6)]
        bands = [(a - b).std() for a, b in zip(steps, steps[1:])]
        self.assertEqual(bands, sorted(bands, reverse=True))
        self.assertGreater(bands[0], 1.9 * bands[3])                                      # 2.07 to 2.18 on the five maps' seeds

    def test_nothing_repeats(self):
        power = np.abs(np.fft.rfft2(self.grain - self.grain.mean())) ** 2
        near = ndi.uniform_filter(power, 15, mode="wrap")
        rows, columns = np.indices(power.shape)
        waves = np.hypot(np.minimum(rows, SHAPE[0] - rows), columns)
        self.assertLess((power / near)[waves > 6].max(), 18)                               # longer waves are the pulp's cloud, not a pattern; noise gives 10 to 14
        again = np.fft.irfft2(power, SHAPE)
        again /= again[0, 0]
        again[:40, :40] = again[-40:, :40] = again[:40, -40:] = again[-40:, -40:] = 0
        self.assertLess(np.abs(again).max(), 0.1)

    def test_the_flecks_are_rare_and_dark(self):
        flecks = paper.flecks(SHAPE, 626, hairs=20, specks=40)
        self.assertTrue((flecks >= 0).all() and flecks.max() <= 0.4)
        self.assertTrue(0.0005 < (flecks > 0.05).mean() < 0.02)


if __name__ == "__main__":
    unittest.main()
