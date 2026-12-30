"""ARC-UI-5995: tests of follower_plate_build.py on a synthetic picture; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import unittest

import numpy as np

from tools.steamwoven_ui.kit import fixtures
from tools.steamwoven_ui.inventory import follower_plate as places, follower_plate_build as b

LINE, FACE, GROUND = np.array([250.0, 240.0, 130.0]), np.array([110.0, 82.0, 42.0]), np.array([66.0, 49.0, 42.0])


def lit() -> np.ndarray:
    """A plate with a bright chamfer where its edge faces up or left, a dark one elsewhere, as the original's pixels would show it."""
    fine, (x0, y0, width, height) = 8, places.PLATE_BOX
    v, u = (np.mgrid[:height * fine, :width * fine] + 0.5) / fine
    u, v = u + x0, v + y0
    depth = -b.outline(u, v)
    up, left = (np.gradient(depth, axis=k) * fine for k in (0, 1))
    light = np.clip(0.5 + 0.5 * (up + left), 0.1, 1)[..., None]
    picture = np.where((depth < 0)[..., None], GROUND, np.where((depth < b.RIM)[..., None], LINE * light, FACE))
    picture = np.where((b.box_distance(u, v, places.OPENING) < 0)[..., None], 0.0, picture)
    art = np.tile(GROUND, (400, 358, 1))
    art[y0:y0 + height, x0:x0 + width] = picture.reshape(height, fine, width, fine, 3).mean((1, 3))
    return art


class FollowerPlateBuildTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.art = lit()
        cls.part = b.paint(cls.art)

    def at(self, u: float, v: float) -> np.ndarray:
        x, y, _, _ = places.PLATE_BOX
        return self.part[int((v - y) * b.PER_UNIT), int((u - x) * b.PER_UNIT)]

    def test_size_openings_and_shadow(self) -> None:
        _, _, width, height = places.PLATE_BOX
        self.assertEqual(self.part.shape, (fixtures.snap(height), fixtures.snap(width), 4))
        np.testing.assert_allclose(self.at(215, 65), (0, 0, 0, 255), atol=0.5)
        for x, y in places.SOCKETS:
            np.testing.assert_allclose(self.at(x, y), (*places.DARK, 255), atol=0.5)
        self.assertLess(self.at(147, 28)[3], 1)
        self.assertTrue(20 < self.at(215, 101.5)[3] < 250)

    def test_the_bright_edge_is_a_narrow_line(self) -> None:
        for x in (200, 215, 230):                             # AC1: at most 1.5 units at half of its height
            column = np.array([self.at(x, 29.5 + 0.05 * k)[:3] @ b.LUMA for k in range(68)])
            half = (column.max() + FACE @ b.LUMA) / 2
            self.assertTrue(0.8 < (column > half).sum() * 0.05 <= 1.5)
        x, y = places.LOBES[0]
        turn = np.radians(225)
        ray = np.array([self.at(x + np.cos(turn) * (17.0 - 0.05 * k), y + np.sin(turn) * (17.0 - 0.05 * k))[:3] @ b.LUMA for k in range(50)])
        self.assertLessEqual((ray > (ray.max() + FACE @ b.LUMA) / 2).sum() * 0.05, 1.5)

    def test_brought_down_it_has_the_light_of_the_original(self) -> None:
        for name, before, after in b.measures(self.part, self.art):
            with self.subTest(name):
                self.assertLess(abs((after - before) @ b.LUMA), 14)      # the synthetic left line covers 1.35 pixels, a row model draws one

    def test_the_face_has_wear_and_keeps_its_colour(self) -> None:
        name, before, after = next(row for row in b.measures(self.part, self.art) if row[0] == "face")
        self.assertLess(np.abs(after - before).max(), 4, name)      # AC2
        x, y, _, _ = places.PLATE_BOX
        patch = self.part[int((50.5 - y) * 3.6):int((52.5 - y) * 3.6), int((251.5 - x) * 3.6):int((262 - x) * 3.6), :3] @ b.LUMA
        self.assertTrue(0.01 < patch.std() / patch.mean() < 0.2)

    def test_the_same_picture_gives_the_same_part(self) -> None:
        np.testing.assert_array_equal(b.paint(self.art), self.part)


if __name__ == "__main__":
    unittest.main()
