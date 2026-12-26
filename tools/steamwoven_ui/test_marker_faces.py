#!/usr/bin/env python3
"""Tests of marker_faces.py (ARC-UI-6170). Synthetic pictures only, except the last class, which reads the local arts and is skipped without them. Needs numpy, scipy and Pillow (the private venv of schematic.py)."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(1, str(Path(__file__).resolve().parents[2]))
try:
    import numpy as np
    from PIL import Image
    import scipy.ndimage  # noqa: F401
except ImportError:
    np = None
ROOT = None
if np is not None:
    import fit
    import marker_faces as mf
    from tools.steamwoven_ui import ring_kit
    ROOT = fit.default_local_root()


def plain(value: float = 40.0) -> "np.ndarray":
    return np.dstack([np.full((mf.MASTER, mf.MASTER, 3), value), np.full((mf.MASTER, mf.MASTER), 255.0)])


@unittest.skipIf(np is None, "numpy, scipy and Pillow are in the private venv of schematic.py")
class Rules(unittest.TestCase):
    def test_the_dome_touches_the_ring_at_the_upper_left_and_leaves_a_crescent_at_the_lower_right(self):
        wide = mf.outer_edge(np.radians([225.0, 45.0])) - mf.DOME_RADIUS
        self.assertLess(abs(wide[0]), 1.0)
        self.assertGreater(wide[1], 1.5)
        self.assertLess(mf.REACH, 11.5)

    def test_the_sign_is_laid_where_it_is_asked_and_measured_there(self):
        picture = np.zeros((20 * mf.FINE, 20 * mf.FINE, 4))
        picture[4 * mf.FINE:-3 * mf.FINE, 2 * mf.FINE:-6 * mf.FINE] = (200, 180, 90, 255)
        want = np.dstack([mf.seen(mf.laid(plain(), picture, 11.0, 11.0))] * 3)
        for dx, dy in ((0.0, 0.0), (0.3, -0.2), (-0.15, 0.4)):
            x, y = mf.offset(mf.laid(plain(), picture, 11.0 + dx, 11.0 + dy), want, (6, 6, 17, 17))
            self.assertAlmostEqual(x, dx, delta=0.03)
            self.assertAlmostEqual(y, dy, delta=0.03)

    def test_the_kit_names_this_tool_as_the_one_writer(self):
        for name in mf.NAMES.values():
            for state in mf.STATES.values():
                self.assertEqual(fit.BOTTOM_STRIP_PARTS[f"plate.{name}{state}"], "marker_faces")

    def test_the_shared_masters_are_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(mf.main(["--local-root", folder, "--out", f"{folder}/masters"]), 2)


@unittest.skipUnless(ROOT is not None and (ROOT / "census" / "frames" / "145-mmb_chest" / "f0.png").is_file(), "the arts are local")
class LocalArts(unittest.TestCase):
    def test_a_built_face_is_one_circle_with_its_sign_on_the_originals(self):
        with tempfile.TemporaryDirectory() as folder:
            record = mf.build(ROOT, Path(folder), ("mmb_note",))
            for ident, off in record["sign_off_units"].items():
                self.assertLessEqual(max(map(abs, off)), 0.05, ident)
                alpha = np.asarray(Image.open(Path(folder) / f"{ident}.png"))[..., 3] > 127
                rows, columns = np.nonzero(alpha)
                self.assertAlmostEqual(columns.mean(), (mf.MASTER - 1) / 2, delta=0.1)
                self.assertAlmostEqual(np.sqrt(alpha.sum() / np.pi) / mf.K, mf.REACH, delta=0.05)


if __name__ == "__main__":
    unittest.main()
