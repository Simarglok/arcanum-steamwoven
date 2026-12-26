"""ARC-UI-5997, ARC-UI-6000: the menu strip's board by rule, on a synthetic strip (no game picture is read)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
for entry in (str(ROOT), str(ROOT / "tools" / "steamwoven_ui")):
    if entry not in sys.path:
        sys.path.insert(0, entry)
try:
    import numpy as np
    from tools.steamwoven_ui import menu_socket_build as ms
except ImportError as error:
    raise unittest.SkipTest("the private venv of schematic.py is needed") from error


def strip() -> np.ndarray:
    """Level grain with dark recesses, brass rings and a white message window."""
    gy, gx = np.mgrid[0:ms.UNITS[1], 0:ms.UNITS[0]] + 0.5
    light = 40 + 6 * np.sin(gy / 2.3) + np.random.default_rng(1).normal(size=gx.shape)
    for socket in ms.SOCKETS:
        for which in ("upper", "lower"):
            light = np.where(ms.recess(socket, which, gx, gy) > 0, light - 15, light)
        light = np.where(np.hypot(gx - ms.ring_middle(socket)[0], gy - ms.ring_middle(socket)[1]) < 35, 200, light)
    for left, right in ms.MIDDLE:
        light = np.where((gx > left) & (gx < right) & (gy > ms.MIDDLE_ROWS[0]) & (gy < ms.MIDDLE_ROWS[1]), light - 15, light)
    light = np.where(ms.window(gx, gy) > 0, 250, light)
    return np.dstack([light, light * 0.7, light * 0.45])


class MenuSocketBuild(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.art = strip()
        cls.old = np.random.default_rng(3).integers(90, 256, (ms.SIZE[1], ms.SIZE[0], 4), np.uint8)
        cls.x, cls.y = ms.places()
        cls.made = ms.board(cls.art, cls.old, np.random.default_rng(2).normal(size=ms.SIZE[::-1]))

    def test_the_message_window_keeps_its_pixels_and_nothing_else_does(self) -> None:
        left, top, right, foot = ms.WINDOW
        inside = (self.x >= left) & (self.x <= right) & (self.y >= top) & (self.y <= foot)
        self.assertTrue(np.array_equal(self.made[inside], self.old[inside]))
        self.assertTrue(np.array_equal(self.made[..., 3], self.old[..., 3]))
        self.assertLess(self.made[~inside][:, 0].min(), 40)
        self.assertLess((self.made[~inside][:, :3] == self.old[~inside][:, :3]).all(1).mean(), 0.001)

    def test_the_window_does_not_shine_into_the_wood(self) -> None:
        beside = (ms.window(self.x, self.y) < -0.5) & (ms.window(self.x, self.y) > -6)
        self.assertLess(self.made[beside][:, 0].max(), 90)

    def test_every_field_has_the_originals_colour(self) -> None:
        gy, gx = np.mgrid[0:ms.UNITS[1], 0:ms.UNITS[0]] + 0.5
        shown = ms.fields_mean(self.made[..., :3] * ms.seen_share(self.x, self.y)[..., None], self.x, self.y)
        for name, mean in ms.fields_mean(self.art, gx, gy).items():
            self.assertLess(np.abs(mean - shown[name]).max(), 2.0, name)

    def test_no_brass_is_left_and_the_opening_is_dark(self) -> None:
        for socket in ms.SOCKETS:
            seen = self.made[..., 0] * (1 - ms.shade(socket, self.x, self.y))
            middle = ms.ring_middle(socket)
            far = np.hypot(self.x - middle[0], self.y - middle[1])
            self.assertLess(seen[(far > 31) & (far < 40)].max(), 80)
            self.assertLess(self.made[far < 27, :3].max(), 6)

    def test_the_wood_has_the_originals_colour_under_the_viewers_shadow(self) -> None:
        for socket in ms.SOCKETS:
            shown = ms.sectors(self.made, (ms.KX, ms.KY), socket, ms.shade(socket, self.x, self.y))
            self.assertLess(np.abs(shown - ms.sectors(self.art, (1, 1), socket)).max(), 2.0)

    def test_the_middle_recesses_edges_lie_inside_them(self) -> None:
        for left, right in ms.MIDDLE:
            for (x0, y0, x1, y1), _ in ms.middle_edges(left, right):
                self.assertTrue(left <= x0 < x1 <= right and ms.MIDDLE_ROWS[0] <= y0 < y1 <= ms.MIDDLE_ROWS[1])

    def test_the_arcs_meet_the_recesses_sides(self) -> None:
        for socket in ms.SOCKETS:
            for which in ("upper", "lower"):
                for (x0, y0, x1, y1), _ in ms.edges(socket, which):
                    self.assertTrue(socket.left <= x0 < x1 <= socket.right and ms.TOP <= y0 < y1 <= ms.FOOT)


if __name__ == "__main__":
    unittest.main()
