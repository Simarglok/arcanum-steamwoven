"""Tests of weapon_ring.py (ARC-UI-6256) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import tempfile
import unittest
from pathlib import Path

import numpy as np

from tools.steamwoven_ui.strips import weapon_ring as w


def original() -> np.ndarray:
    """An art of 35 x 36 units: a black dome with a blue middle in a ring of 15 to 18 units, light at the upper left and dull at the lower right; nothing outside."""
    fine = 6
    yy, xx = (np.mgrid[:36 * fine, :35 * fine] + 0.5) / fine
    dx, dy = xx - w.CENTRE[0], yy - w.CENTRE[1]
    far, side = np.hypot(dx, dy), -(dx + dy) / np.maximum(np.hypot(dx, dy), 1e-6) / np.sqrt(2)
    luma = np.where((far > 15) & (far < 18), 100 + 70 * side, 0.0)
    colour = np.dstack([luma, luma, np.where(far < 8, 220.0, luma)]).reshape(36, fine, 35, fine, 3).mean((1, 3))
    alpha = np.where((far < 18).reshape(36, fine, 35, fine).mean((1, 3)) > 0.5, 255.0, 0.0)
    return np.dstack([colour, alpha])


def torn_face() -> np.ndarray:
    """The pack's face at 126 x 132 px: the same dome, its ring one flat grey with a white arc at the lower right."""
    yy, xx = np.mgrid[:132, :126] + 0.5
    dx, dy = xx * 35 / 126 - w.CENTRE[0], yy * 36 / 132 - w.CENTRE[1]
    far, turn = np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
    luma = np.where(far > 15, np.where(np.abs(turn - 45) < 25, 250.0, 100.0), 0.0)
    return np.dstack([luma, luma, np.where(far < 8, 220.0, luma), np.clip(18 - far, 0, 1) * 255])


class WeaponRingTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.face, cls.original = torn_face(), original()
        cls.out = w.ringed(cls.face, w.light_of(cls.original))

    def test_the_ring_has_the_originals_light_all_round_and_no_pale_arc(self) -> None:
        want, before, after = (w.sectors(picture) for picture in (self.original, self.face, self.out))
        self.assertGreater(before[1] - want[1], 100)
        np.testing.assert_allclose(after, want, atol=9)

    def test_the_dome_the_sign_and_the_cut_stay_pixel_by_pixel(self) -> None:
        yy, xx = np.mgrid[:132, :126] + 0.5
        inside = np.hypot(xx * 35 / 126 - w.CENTRE[0], yy * 36 / 132 - w.CENTRE[1]) < w.BLACK[0]
        np.testing.assert_array_equal(self.out[inside], self.face[inside])
        np.testing.assert_array_equal(self.out[..., 3], self.face[..., 3])

    def test_the_foot_hides_what_lies_under_the_lower_right_and_nothing_else(self) -> None:
        frame = self.original.copy()
        yy, xx = np.mgrid[:36, :35] + 0.5
        dx, dy = xx - w.CENTRE[0], yy - w.CENTRE[1]
        far = np.hypot(dx, dy)
        frame[(far > 18) & (far < 19.4) & (dx > 0) & (dy > 0)] = (53, 43, 32, 255)
        frame[(far >= 19.4) & (far < 20) & (dx > 0) & (dy > 0)] = (25, 25, 25, 255)
        out = w.grounded(self.out, frame)
        yy, xx = np.mgrid[:132, :126] + 0.5
        dx, dy = xx * 35 / 126 - w.CENTRE[0], yy * 36 / 132 - w.CENTRE[1]
        far, turn = np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
        foot = (np.abs(turn - 45) < 20) & (far > 18.6) & (far < 19)
        np.testing.assert_allclose(out[foot][:, 3], 255)
        np.testing.assert_allclose(out[foot][:, :3].mean(0), (53, 43, 32), atol=5)
        away = (far < 17) | (turn < -15) | (turn > 95)
        np.testing.assert_allclose(out[away], self.out[away])

    def test_the_light_of_the_ring_is_warm(self) -> None:
        cold = self.original.copy()
        cold[..., 2] = np.where(cold[..., 0] > 60, 255, cold[..., 2])
        out = w.ringed(self.face, w.light_of(cold))
        yy, xx = np.mgrid[:132, :126] + 0.5
        ring = np.hypot(xx * 35 / 126 - w.CENTRE[0], yy * 36 / 132 - w.CENTRE[1]) > 15.2
        self.assertLess((out[..., 2] - out[..., 0])[ring].max(), 0)

    def test_the_output_never_goes_into_the_shared_masters(self) -> None:
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stderr(io.StringIO()):
            root = Path(folder) / "kit"
            self.assertEqual(w.main(["build", "--local-root", str(root), "--out", str(root / "masters")]), 2)
            self.assertEqual(w.main(["build", "--local-root", str(root), "--out", folder]), 2)


if __name__ == "__main__":
    unittest.main()
