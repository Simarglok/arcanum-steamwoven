"""Tests for plate_rim_even.py (ARC-UI-4390): synthetic plates only."""
from __future__ import annotations

import math
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.controls import plate_rim_even as P  # noqa: E402

SIZE, RA = 48, 22.0


def plate(offset=(-2.5, -1.0), body_r=18.0) -> pngio.Image:
    """A round plate: brass rim, dark body whose circle is pushed off the plate's middle (the crescent at the far side)."""
    data = bytearray(SIZE * SIZE * 4)
    mid = SIZE / 2
    for y in range(SIZE):
        for x in range(SIZE):
            px, py = x + 0.5, y + 0.5
            if math.hypot(px - mid, py - mid) > RA:
                continue
            body = math.hypot(px - mid - offset[0], py - mid - offset[1]) <= body_r
            data[(y * SIZE + x) * 4:(y * SIZE + x) * 4 + 4] = bytes((20, 18, 4, 255) if body else (150, 110, 50, 255))
    return pngio.Image(SIZE, SIZE, data, True)


class EvenRimTests(unittest.TestCase):
    def test_the_dome_comes_out_concentric_with_the_plate(self):
        src = plate()
        self.assertGreater(P.edge_offset(src), 2.0)
        out = P.even_plate(src)
        self.assertLess(P.edge_offset(out), 0.5)

    def test_the_silhouette_is_not_changed(self):
        src = plate()
        out = P.even_plate(src)
        self.assertEqual(bytes(src.data[3::4]), bytes(out.data[3::4]))

    def test_an_already_even_plate_stays_as_it_is(self):
        src = plate(offset=(0.0, 0.0))
        out = P.even_plate(src)
        same = sum(1 for i in range(0, len(src.data), 4) if abs(src.data[i] - out.data[i]) < 12)
        self.assertGreater(same / (SIZE * SIZE), 0.93)

    def test_an_overlay_follows_the_idle_plate_geometry(self):
        idle = plate()
        overlay = pngio.Image(SIZE, SIZE, bytearray(idle.data), True)
        out = P.even_plate(overlay, idle)
        # the overlay's own alpha is its shading, moved with the dome: the two stay alike except in a rim of a pixel or two
        diff = sum(1 for a, b in zip(overlay.data[3::4], out.data[3::4]) if abs(a - b) > 40)
        self.assertLess(diff, SIZE * SIZE * 0.12)


if __name__ == "__main__":
    unittest.main()
