"""ARC-UI-5240: the lamp housing's socket (its centre, the emptied lens place), on synthetic housings only."""
from __future__ import annotations

import math
import unittest

from tools.steamwoven_ui.strips import lamp_socket as ls
from tools.steamwoven_ui.shared import pngio

LENS, METAL = 25.2, 26.6   # master px: the painted lens and the inner edge of the metal


def housing(cx: float, cy: float, lens: tuple[int, int, int] | None = (190, 40, 40)) -> pngio.Image:
    """Lit metal (light at the upper left, dark at the lower right) round a dark gap round a latticed lens, drawn with 4 x 4 samples per pixel; a brown rim outside."""
    image = pngio.Image.blank(138, 144)
    for y in range(image.h):
        for x in range(image.w):
            total = [0.0, 0.0, 0.0]
            for k in range(16):
                px, py = x + (k % 4 + 0.5) / 4, y + (k // 4 + 0.5) / 4
                r = math.hypot(px - cx, py - cy)
                light = 110 - 50 * ((px - cx) + (py - cy)) / (math.sqrt(2) * max(r, 1))
                colour = (90, 60, 40) if r > 60 else (light, light, light) if r > METAL else (22, 20, 20) if r > LENS or lens is None else (60, 8, 8) if (x + y) % 6 == 0 else lens
                total = [a + b for a, b in zip(total, colour)]
            i = (y * image.w + x) * 4
            image.data[i:i + 4] = bytes((*(round(v / 16) for v in total), 255 if math.hypot(x - 69, y - 72) < 68 else 0))
    return image


class LampSocketTests(unittest.TestCase):
    def test_the_centre_is_the_metal_s_and_does_not_need_the_lens(self) -> None:
        for cx, cy in ((64.2, 72.5), (65.0, 71.7)):
            for lens in ((190, 40, 40), None):
                found = ls.socket(housing(cx, cy, lens))
                self.assertAlmostEqual(cx, found.x, delta=0.1)
                self.assertAlmostEqual(cy, found.y, delta=0.1)
                self.assertAlmostEqual(METAL, found.r, delta=0.5)

    def test_the_shift_is_from_the_original_lamp_s_centre_in_units(self) -> None:
        dx, dy = ls.Circle(62.4, 73.2, 26.6, 0.0, 180).shift
        self.assertAlmostEqual(1.0, dx, places=6)
        self.assertAlmostEqual(1.0, dy, places=6)

    def test_clean_leaves_no_red_and_touches_nothing_outside_the_metal_s_edge(self) -> None:
        image = housing(64.2, 72.5)
        before = bytes(image.data)
        cleaned, circle, count = ls.clean(image)
        self.assertEqual(before, bytes(image.data), "the input is not changed")
        self.assertGreater(count, 1900)
        for y in range(image.h):
            for x in range(image.w):
                r = math.hypot(x + 0.5 - circle.x, y + 0.5 - circle.y)
                old, new = image.pixel(x, y), cleaned.pixel(x, y)
                self.assertEqual(old[3], new[3])
                if r > circle.r:
                    self.assertEqual(old, new, (x, y))
                else:
                    self.assertLess(ls.redness(new), ls.RED, (x, y))
                    if r < circle.r - 1:
                        self.assertLess(ls.luma(new), 60, (x, y))
        self.assertAlmostEqual(circle.x, ls.socket(cleaned).x, delta=0.1)
        self.assertAlmostEqual(circle.y, ls.socket(cleaned).y, delta=0.1)

    def test_an_emptied_housing_is_refused(self) -> None:
        with self.assertRaises(ls.SocketError):
            ls.clean(ls.clean(housing(64.2, 72.5))[0])


if __name__ == "__main__":
    unittest.main()
