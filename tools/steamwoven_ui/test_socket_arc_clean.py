"""ARC-UI-4226: the socket arc clean of the strip board, on a synthetic board only."""
from __future__ import annotations

import unittest

from tools.steamwoven_ui import pngio, socket_arc_clean as sac

S = sac.MASTER_PER_UNIT
CENTRE = (60.0, 40.0)   # units, in a board of 160 x 90 units


def board() -> pngio.Image:
    """Row-striped 'wood' (the grain runs along the rows), an opening of 19.5 units' radius and a dark arc 27 units from the centre at the lower right."""
    w, h = int(160 * S), int(90 * S)
    image = pngio.Image.blank(w, h, (0, 0, 0, 255))
    cx, cy = CENTRE[0] * S, CENTRE[1] * S
    for y in range(h):
        wood = 110 + (y % 7) * 3
        for x in range(w):
            r = ((x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2) ** 0.5 / S
            i = (y * w + x) * 4
            if r < 19.5:
                image.data[i + 3] = 0
                continue
            v = wood
            if abs(r - 27.0) < 0.8 and x > cx and y > cy:
                v = 30
            image.data[i:i + 3] = bytes((v, max(v - 20, 0), max(v - 40, 0)))
    return image


class ArcCleanTests(unittest.TestCase):
    def test_arc_removed_and_nothing_else_touched(self) -> None:
        image = board()
        result = sac.clean(image, centres=(CENTRE,))
        self.assertGreater(result.dark_before[0], 500)
        self.assertEqual(0, result.dark_after[0])
        cx, cy = CENTRE[0] * S, CENTRE[1] * S
        for y in range(image.h):
            for x in range(image.w):
                r = ((x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2) ** 0.5 / S
                if r < sac.INNER - 0.1 or r > sac.OUTER + 0.1:
                    self.assertEqual(image.pixel(x, y), result.image.pixel(x, y), (x, y))

    def test_opening_stays_open(self) -> None:
        image = board()
        result = sac.clean(image, centres=(CENTRE,))
        self.assertEqual(0, result.image.pixel(int(CENTRE[0] * S), int(CENTRE[1] * S))[3])

    def test_plain_wood_is_left_alone(self) -> None:
        image = board()
        # no arc: only grain, whose steps are below the drop
        for y in range(image.h):
            for x in range(image.w):
                i = (y * image.w + x) * 4
                if image.data[i] == 30:
                    image.data[i:i + 3] = bytes((120, 100, 80))
        result = sac.clean(image, centres=(CENTRE,))
        self.assertEqual(0, result.dark_before[0])
        self.assertEqual(bytes(image.data), bytes(result.image.data))


if __name__ == "__main__":
    unittest.main()
