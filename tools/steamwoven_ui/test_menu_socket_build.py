"""ARC-UI-5997: the board's two sockets by rule, on a synthetic strip (no game picture is read)."""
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
    """Level grain with both sockets: dark recesses, brass rings."""
    gy, gx = np.mgrid[0:ms.UNITS[1], 0:ms.UNITS[0]] + 0.5
    light = 40 + 6 * np.sin(gy / 2.3) + np.random.default_rng(1).normal(size=gx.shape)
    for socket in ms.SOCKETS:
        for which in ("upper", "lower"):
            light = np.where(ms.recess(socket, which, gx, gy) > 0, light - 15, light)
        light = np.where(np.hypot(gx - ms.ring_middle(socket)[0], gy - ms.ring_middle(socket)[1]) < 35, 200, light)
    return np.dstack([light, light * 0.7, light * 0.45])


class MenuSocketBuild(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.art = strip()
        cls.old = np.full((ms.SIZE[1], ms.SIZE[0], 4), 90, np.uint8)
        cls.old[..., 3] = 255
        cls.x, cls.y = ms.places()
        cls.made = ms.board(cls.art, cls.old, np.random.default_rng(2).normal(size=ms.SIZE[::-1]))

    def test_only_the_sockets_change(self) -> None:
        far = np.all([(self.x < s.left - 21) | (self.x > s.right + 22) for s in ms.SOCKETS], axis=0)
        self.assertTrue(np.array_equal(self.made[far], self.old[far]))
        untouched = sum(ms.seat(s, self.x, self.y) for s in ms.SOCKETS) == 0
        self.assertTrue(np.array_equal(self.made[untouched], self.old[untouched]))
        self.assertTrue((self.made[..., 3] == 255).all())
        self.assertTrue(untouched[: round(5 * ms.KY)].all())          # the strip's upper edge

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

    def test_the_arcs_meet_the_recesses_sides(self) -> None:
        for socket in ms.SOCKETS:
            for which in ("upper", "lower"):
                for (x0, y0, x1, y1), _ in ms.edges(socket, which):
                    self.assertTrue(socket.left <= x0 < x1 <= socket.right and ms.TOP <= y0 < y1 <= ms.FOOT)


if __name__ == "__main__":
    unittest.main()
