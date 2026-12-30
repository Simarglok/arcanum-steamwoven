"""ARC-UI-5838: tests of lens_ring_build.py on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

from tools.steamwoven_ui.kit import bake
from tools.steamwoven_ui.strips import lens_ring_build as b


def lit(picture_side: int = b.LENS + 2 * b.PAD) -> np.ndarray:
    """A bevel lit from the upper left on grey wood, as the original's pixels show it: bright outside at the upper left, bright inside at the lower right."""
    fine = 6
    yy, xx = (np.mgrid[:picture_side * fine, :picture_side * fine] + 0.5) / fine
    dx, dy = xx - b.MIDDLE, yy - b.MIDDLE
    far, side = np.hypot(dx, dy), -(dx + dy) / np.maximum(np.hypot(dx, dy), 1e-6) / np.sqrt(2)
    value = np.where(far < 45, 0.0, np.where(far < b.OUTER, np.clip(120 + 100 * side * np.where(far > 47, 1, -1), 0, 255), 60.0))
    return np.repeat(value.reshape(picture_side, fine, picture_side, fine).mean((1, 3))[..., None], 3, 2)


class LensRingTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.light = b.light_of(lit())
        cls.part = b.ring(cls.light)

    def test_the_canvas_the_opening_and_the_metal_are_those_the_viewer_lays(self) -> None:
        part = self.part
        self.assertEqual(part.shape, (378, 378, 4))
        self.assertEqual(part[189, 189, 3], 0)
        row = part[189, :, 3] / 255
        self.assertAlmostEqual(np.nonzero(row > 0.5)[0][0], 189 - b.OUTER * b.PER_UNIT, delta=1)
        self.assertAlmostEqual(np.nonzero(row[:189] > 0.5)[0][-1], 189 - b.OPENING * b.PER_UNIT, delta=1)

    def test_the_bevel_is_lit_from_the_upper_left(self) -> None:
        polar = b.polar(b.flat(self.part), b.PER_UNIT, np.array([45.7, 48.5]))[..., 0]
        upper, lower = polar[15], polar[3]          # 225 and 45 degrees
        self.assertGreater(upper[1], upper[0] + 80)
        self.assertGreater(lower[0], lower[1] + 80)

    def test_the_shadow_is_short_and_falls_to_the_lower_right_only(self) -> None:
        def alpha(turn: float, radius: float) -> float:
            return self.part[round(189 + np.sin(np.radians(turn)) * radius * b.PER_UNIT - 0.5), round(189 + np.cos(np.radians(turn)) * radius * b.PER_UNIT - 0.5), 3]
        self.assertGreater(alpha(60, 49.8), 60)
        self.assertEqual(alpha(60, b.SHADOW_END + 0.5), 0)
        self.assertEqual(alpha(240, 49.8), 0)

    def test_the_filled_ring_covers_the_lens_and_is_the_same_ring(self) -> None:
        filled = b.ring(self.light, (9, 8, 7))
        self.assertEqual(filled[189, 189].round().tolist(), [9, 8, 7, 255])
        band = np.hypot(*(np.mgrid[:378, :378] - 188.5)) / b.PER_UNIT > 45
        np.testing.assert_allclose(filled[band], self.part[band], atol=1e-6)

    def test_build_writes_both_rings_and_their_steps(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            pictures = {name: Image.new("RGBA", (200, 200), (60, 50, 40, 255)) for name, _, _ in b.WINDOWS}
            pictures |= {name: Image.new("RGBA", (89, 89), (90, 70, 40, 255)) for name in (*b.LENSES, b.FILL_ART)}
            for name, picture in pictures.items():
                (root / "census/frames" / name).mkdir(parents=True)
                picture.save(root / "census/frames" / name / "f0.png")
            with mock.patch.object(b, "light_of", return_value=self.light):
                paths = b.build(root, root / "out")
            self.assertEqual([path.stem for path in paths], [b.PART, b.FILLED])
            for step in b.STEPS:
                for path in paths:
                    self.assertIsNotNone(bake.step_picture_hash(root / "out", step, path.stem))


if __name__ == "__main__":
    unittest.main()
