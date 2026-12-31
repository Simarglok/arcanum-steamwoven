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


def original() -> np.ndarray:
    """The original's case in its own pixels: gold above, brown at the sides, black below with a silver gleam."""
    yy, xx = np.mgrid[:50, :40] + 0.5
    far, turn = np.hypot(xx - 20, yy - 30), np.degrees(np.arctan2(np.abs(xx - 20), 30 - yy))
    rgb = np.stack([np.interp(turn, (0, 30, 60, 90, 130, 165, 175), v) for v in ((250, 230, 130, 60, 10, 20, 130), (230, 150, 85, 38, 5, 20, 125), (150, 30, 14, 6, 0, 20, 120))], -1)
    rgb[far < 18] = 80
    return np.dstack([rgb, np.where(far < 20, 255.0, 0.0)])


class WatchTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.frames = b.pictures([pack_frame(n) for n in range(b.FRAMES)], cut(), original())
        cls.seen = b.pictures([pack_frame(n) for n in range(b.FRAMES)], cut(), original(), "seen")[0]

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

    def ring(self, frame: np.ndarray, angle: float, radius: float) -> np.ndarray:
        x, y = ((c + radius * way) * b.MASTER for c, way in zip(b.AXIS, (np.sin(np.radians(angle)), -np.cos(np.radians(angle))), strict=True))
        return frame[int(y) - 1:int(y) + 2, int(x) - 1:int(x) + 2, :3].mean((0, 1))

    def test_the_metal_follows_the_original_by_angle(self) -> None:
        for angle, wanted in ((0, (250, 230, 150)), (45, (180, 117, 22)), (-90, (60, 38, 6)), (130, (10, 5, 0))):
            np.testing.assert_allclose(self.ring(self.frames[0], angle, 18.9), wanted, atol=32, err_msg=str(angle))
        self.assertLess(self.ring(self.frames[0], 130, 19.2).max(), 30)
        self.assertGreater(self.ring(self.frames[0], 180, 18.6).min(), 70)      # the gleam at the bottom

    def test_the_seen_rim_changes_only_the_outer_edge_below(self) -> None:
        moved = np.abs(self.seen - self.frames[0]).max(-1)
        self.assertEqual(moved[:90].max(), 0)
        self.assertGreater(self.ring(self.seen, 135, 19.4)[0], self.ring(self.frames[0], 135, 19.4)[0] + 15)
        self.assertLess(self.ring(self.seen, 135, 19.4)[0], 80)

    def test_the_gap_above_is_dark_and_the_dial_below_is_not(self) -> None:
        self.assertLess(self.ring(self.frames[0], 20, 17).max(), 40)
        self.assertGreater(self.ring(self.frames[0], 160, 17).min(), 90)

    def test_the_bow_is_a_thin_wire(self) -> None:
        alpha = self.frames[0][round(3 * b.MASTER), :, 3] / 255
        self.assertAlmostEqual(alpha.sum() / b.MASTER, 2 * 2 * b.WIRE[3], delta=0.5)

    def test_nothing_of_the_crown_lies_below_the_case(self) -> None:
        self.assertLess(np.abs(self.frames[0][176:, 60:84, :3] - self.frames[0][176:, 60:84, :3].mean(-1, keepdims=True)).max(), 40)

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
