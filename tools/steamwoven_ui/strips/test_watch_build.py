"""ARC-UI-6768: tests of watch_build.py on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

from tools.steamwoven_ui.strips import watch_build as b


def pack_frame(n: int) -> np.ndarray:
    """A frame of the pack: a grey dial with marks, a brass hub and two dark hands, moved by up to a pixel."""
    dx, dy = ((n * 7) % 5 - 2) / 2, ((n * 3) % 5 - 2) / 2
    yy, xx = np.mgrid[:200, :160] + 0.5
    x, y = (xx - dx) / 4 - b.PACK_AXIS[0], (yy - dy) / 4 - b.PACK_AXIS[1]
    far, turn = np.hypot(x, y), np.degrees(np.arctan2(x, -y)) % 360
    rgb = np.repeat((150 + 8 * np.sin(x) * np.cos(y))[..., None], 3, 2)
    rgb[(far > 13) & (far < 16) & (np.abs((turn + 15) % 30 - 15) < 3)] = 60
    for angle in b.angles(n):
        way = np.sin(np.radians(angle)), -np.cos(np.radians(angle))
        along, aside = x * way[0] + y * way[1], x * way[1] - y * way[0]
        rgb[(along > 0) & (along < 12) & (np.abs(aside) < 0.6)] = 40
    rgb[far < 1.3] = (140, 90, 20)
    return np.dstack([rgb, np.where(far < 19.5, 255, 0)])


def cut() -> np.ndarray:
    """The large cut of the kit's watch: a brass ring with a grey dial and a neck above it."""
    yy, xx = np.mgrid[:1199, :957] + 0.5
    far = np.hypot(xx - b.CASE_AXIS[0] * 957, yy - b.CASE_AXIS[1] * 1199)
    seen = (far < b.CASE_RADIUS * 957) | ((np.abs(xx - 479) < 40) & (yy > 20) & (yy < 300))
    return np.dstack([np.where((far < 400)[..., None], 150.0, np.array((120.0, 95.0, 40.0))), np.where(seen, 255.0, 0.0)])


class WatchTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.frames = b.pictures([pack_frame(n) for n in range(b.FRAMES)], cut())

    def test_thirty_frames_of_the_kits_size(self) -> None:
        self.assertEqual([f.shape for f in self.frames], [(180, 144, 4)] * 30)

    def test_the_dial_and_the_case_stand_still(self) -> None:
        worst, moved = b.steadiness(self.frames)
        self.assertLessEqual(worst, 1)
        self.assertEqual(moved, 0)

    def test_the_hands_stand_at_the_originals_angles(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            def saved(frames: list[np.ndarray]) -> Path:
                Image.fromarray(np.rint(b.sheet_of(frames)).astype(np.uint8), "RGBA").save(Path(t) / f"{b.PART}.png")
                return Path(t)
            self.assertEqual(b.check(saved(self.frames)), [])
            self.assertEqual(b.read(Path(t) / f"{b.PART}.png").shape, (900, 864, 4))
            self.assertTrue(b.check(saved([*self.frames[:12], self.frames[3], *self.frames[13:]])))      # another frame's hands

    def test_the_case_is_an_even_circle(self) -> None:
        alpha = self.frames[0][..., 3]
        yy, xx = np.mgrid[:180, :144] + 0.5
        far = np.hypot(xx / 3.6 - b.AXIS[0], yy / 3.6 - b.AXIS[1])
        below = yy > 90
        self.assertEqual(alpha[below & (far < b.OUTER - 0.3)].min(), 255)
        self.assertEqual(alpha[below & (far > b.OUTER + 0.3)].max(), 0)

    def test_the_case_is_bright_above_and_dark_below(self) -> None:
        light = self.frames[0][..., :3] @ b.LUMA
        self.assertGreater(light[38:46, 54:63].mean(), 2 * light[171:177, 68:76].mean())

    def test_a_moved_dial_is_found(self) -> None:
        dx, dy = b.shift_to(np.roll(pack_frame(7), (1, -1), (0, 1)), pack_frame(7))
        self.assertAlmostEqual(dx, -1, delta=0.2)
        self.assertAlmostEqual(dy, 1, delta=0.2)

    def test_a_hole_in_the_dial_takes_the_nearest_colour(self) -> None:
        frame = pack_frame(0)
        frame[60:63, 80:84] = 0
        self.assertGreater(b.whole_glass(frame)[60:63, 80:84, 0].min(), 30)


if __name__ == "__main__":
    unittest.main()
