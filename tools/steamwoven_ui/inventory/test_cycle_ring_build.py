"""ARC-UI-5976: tests of cycle_ring_build.py on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

from tools.steamwoven_ui.kit import bake
from tools.steamwoven_ui.inventory import cycle_ring_build as b


def lit() -> np.ndarray:
    """A ring lit from the upper left on a grey plate, as the original's pixels show it, with a purple line outside it."""
    fine = 8
    yy, xx = (np.mgrid[:b.PIECE * fine, :b.PIECE * fine] + 0.5) / fine
    dx, dy = xx - b.PAD - b.CENTRE[0], yy - b.PAD - b.CENTRE[1]
    far = np.hypot(dx, dy)
    value = 130 - 70 * (dx + dy) / np.maximum(far, 1e-6) / np.sqrt(2)
    picture = np.where((far < 11)[..., None], 10.0, np.where((far < 12.8)[..., None], value[..., None] * np.array([1.2, 1.0, 0.4]), np.array([90.0, 60.0, 90.0])))
    return picture.reshape(b.PIECE, fine, b.PIECE, fine, 3).mean((1, 3))


class CycleRingTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.picture = lit()
        cls.light = b.light_of(cls.picture)
        cls.part = b.ring(cls.light)

    def at(self, degrees: float, radius: float) -> np.ndarray:
        turn = np.radians(degrees)
        return self.part[round(54 + np.sin(turn) * radius * b.PER_UNIT - 0.5), round(54 + np.cos(turn) * radius * b.PER_UNIT - 0.5)]

    def test_the_canvas_the_opening_and_the_metal_are_those_of_the_ring_before(self) -> None:
        self.assertEqual(self.part.shape, (108, 108, 4))
        for line in (self.part[54, :, 3], self.part[:, 54, 3]):
            solid = np.nonzero(line > 200)[0]
            self.assertAlmostEqual(solid[0], 54 - b.OUTER * b.PER_UNIT, delta=1)
            self.assertAlmostEqual(solid[solid < 54][-1] + 1, 54 - b.OPENING * b.PER_UNIT, delta=1)
        self.assertEqual(self.part[54, 54, 3], 0)

    def test_the_ring_is_lit_from_the_upper_left(self) -> None:
        self.assertGreater(self.at(225, 12)[:3] @ b.hud_ring_build.LUMA, self.at(45, 12)[:3] @ b.hud_ring_build.LUMA + 80)

    def test_brought_down_it_has_the_light_of_the_original(self) -> None:
        middle, radii = (b.PAD + b.CENTRE[0], b.PAD + b.CENTRE[1]), np.array([11.5, 12.0, 12.5])
        before, after = (b.by_angle(p, middle, 1.0, radii) for p in (self.picture, b.as_seen(self.part, self.picture)))
        self.assertLess(np.abs(after - before).mean(), 8)

    def test_no_purple_line_runs_round_it(self) -> None:
        for degrees in range(0, 360, 30):
            red, _, blue, _ = self.at(degrees, 13.1)
            self.assertLess(blue, red * 0.75)

    def test_no_line_is_darker_than_the_original_shows_it(self) -> None:
        radii = b.SEEN[0] + b.STEP * np.arange(29)
        light = np.where(((radii > 12.7) | (radii < 11.3))[:, None, None], 5.0, np.array([150.0, 110.0, 50.0])) * np.ones((1, b.TURNS, 1))
        groove = np.linspace(40, 90, b.TURNS)
        luma = b.lifted(light, groove) @ b.hud_ring_build.LUMA
        np.testing.assert_allclose(luma[radii > 12.75], np.broadcast_to(groove, luma[radii > 12.75].shape), atol=1e-6)
        np.testing.assert_allclose(luma[radii < 11.25], b.INNER[1], atol=1e-6)
        np.testing.assert_allclose(b.lifted(light, groove)[(radii > 11.5) & (radii < 12.3)], light[(radii > 11.5) & (radii < 12.3)])

    def test_the_shadow_falls_to_the_lower_right_only(self) -> None:
        self.assertGreater(self.at(50, 13.8)[3], 30)
        self.assertEqual(self.at(230, 13.8)[3], 0)

    def test_build_writes_the_ring_and_its_steps(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for name, size in ((b.WINDOW, (358, 400)), *((face, (23, 23)) for face, _, _ in b.FACES)):
                (root / "census/frames" / name).mkdir(parents=True)
                Image.new("RGBA", size, (90, 70, 40, 255)).save(root / "census/frames" / name / "f0.png")
            with mock.patch.object(b, "light_of", return_value=self.light):
                path = b.build(root, root / "out")
            self.assertEqual(path.stem, b.PART)
            for step in b.lens_ring_build.STEPS:
                self.assertIsNotNone(bake.step_picture_hash(root / "out", step, b.PART))


if __name__ == "__main__":
    unittest.main()
