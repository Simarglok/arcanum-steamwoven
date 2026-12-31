"""Tests of map_buttons.py (ARC-UI-6769) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import build_kit  # noqa: E402
from tools.steamwoven_ui.maps import map_buttons as mb  # noqa: E402
from tools.steamwoven_ui.shared import fit  # noqa: E402

BRASS, DOME, GREENS = (150.0, 120.0, 60.0), (26.0, 24.0, 4.0), ((12.0, 66.0, 13.0), (15.0, 79.0, 15.0))
PAPER, IRON, WOOD = (230.0, 210.0, 170.0), (40.0, 42.0, 44.0), (120.0, 65.0, 40.0)


def drawn(art: int, number: int) -> np.ndarray:
    """A button as the original has it: whole pixels, a brass ring, a dome, a chequered lamp, a map of one paper, and on the Zoom button a glass."""
    _, _, wide, _, (cx, cy), left = mb.BUTTONS[art]
    out = np.zeros((mb.HEIGHT, wide, 4))
    yy, xx = np.mgrid[:mb.HEIGHT, :wide]
    out[:, left:left + mb.MAP_WIDTH] = (*PAPER, 255)
    if art == 811:
        x, y = xx + 0.5, yy + 0.5
        _, w, half = mb.handle_place(x, y)
        out[(np.abs(w) < half) & (half > 0)] = (*WOOD, 255)
        out[mb.in_ellipse(mb.OUTER, x, y)[0] < 1] = (*IRON, 255)
        out[mb.in_ellipse(mb.INNER, x, y)[0] < 1] = (150, 148, 140, 255)
    far = np.hypot(xx + 0.5 - cx, yy + 0.5 - cy)
    out[far < 21.5] = (*BRASS, 255)
    out[far < 18.3] = (0, 0, 0, 255)
    out[far < 16] = (*DOME, 255)
    lamp = mb.lamp_cells(art, number)
    for light in (0, 1):
        out[lamp & ((xx - int(cx) + yy - int(cy) - number) % 2 == light)] = (*(np.array(GREENS[light]) * (1 + 1.2 * number)), 255)
    return out


class MapButtonTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.arts = {(art, n): drawn(art, n) for art in mb.BUTTONS for n in (0, 1)}
        cls.picture = np.full((365, 365, 3), 200.0)
        cls.picture[:, 180:186] = 60.0                                      # one line of ink down the map
        cls.made = {}
        for art in mb.BUTTONS:
            ground = mb.beside(cls.arts, cls.picture, art)
            for n in (0, 1):
                cls.made[art, n] = mb.button(cls.arts, ground, art, n)

    def at(self, art: int, number: int, x: float, y: float) -> np.ndarray:
        """The pixel at a point of the button, units."""
        _, _, wide, (w, h), _, _ = mb.BUTTONS[art]
        return self.made[art, number][int(y * h / mb.HEIGHT), int(x * w / wide)]

    def test_the_masters_have_the_manifests_sizes(self):
        self.assertEqual({row[1]: (str(art), row[3]) for art, row in mb.BUTTONS.items()}, {ident: row[:2] for ident, row in build_kit.MAP_BUTTONS.items()})
        for (art, _), made in self.made.items():
            self.assertEqual(made.shape, (*mb.BUTTONS[art][3][::-1], 4))

    def test_one_tool_writes_each_part(self):
        for row in mb.BUTTONS.values():
            for state in mb.STATES:
                self.assertEqual(fit.OWN_WRITERS[row[1] + state], "map_buttons")

    def test_the_wood_shows_between_the_dome_and_the_map(self):
        for art, x in ((811, 46.0), (812, 48.5)):
            for y in (3.0, 28.0) if art == 811 else (3.0, 28.0, 53.0):
                self.assertEqual(self.at(art, 0, x, y)[3], 0, (art, y))

    def test_the_dome_has_the_originals_colours_and_an_even_ring(self):
        for art, (_, _, _, _, (cx, cy), _) in mb.BUTTONS.items():
            self.assertLess(np.abs(self.at(art, 0, cx + 11, cy)[:3] - DOME).max(), 14)
            ring = [self.at(art, 0, cx + 19.3 * np.cos(turn), cy + 19.3 * np.sin(turn)) for turn in np.arange(0, 2 * np.pi, 0.2)]
            self.assertTrue(all(pixel[3] == 255 for pixel in ring))
            self.assertLess(np.abs(np.mean(ring, 0)[:3] - BRASS).max(), 25)
            _, _, radius = mb.circle(mb.at_original_size(self.made[art, 0], art), art)
            self.assertAlmostEqual(radius, 18.3, delta=0.35)

    def test_the_lamp_keeps_its_cells_and_lights_when_pressed(self):
        cx, cy = mb.BUTTONS[812][4]
        dx, dy = mb.LAMP_AT[1]
        dark, light = self.at(812, 1, cx + dx, cy + dy)[1], self.at(812, 1, cx + dx + 1, cy + dy)[1]
        self.assertGreater(light, dark + 10)
        self.assertGreater(self.at(812, 1, cx + dx, cy + dy)[1], self.at(812, 0, cx, cy)[1] * 1.6)

    def test_what_stands_beside_the_dome_is_the_same_in_both_frames(self):
        for art, row in mb.BUTTONS.items():
            start = int((row[5] + 1) * row[3][0] / row[2])
            np.testing.assert_array_equal(self.made[art, 0][:, start:], self.made[art, 1][:, start:])

    def test_the_map_lies_where_the_original_reduced_it(self):
        line = 183 / mb.MAP_FIT[2] + mb.MAP_FIT[0] + mb.BUTTONS[812][5]
        row = self.made[812, 0][30, int(56 * 384 / 106):int(100 * 384 / 106), :3] @ mb.LUMA
        self.assertAlmostEqual((int(56 * 384 / 106) + int(row.argmin()) + 0.5) * 106 / 384, line, delta=0.4)

    def test_the_glass_and_its_handle_are_whole_and_in_the_arts_colours(self):
        for x, y, colour in ((48.9, 50.9, WOOD), (62.0, 41.4, WOOD), (93.4, 5.5, IRON)):
            pixel = self.at(811, 0, x, y)
            self.assertEqual(pixel[3], 255)
            self.assertLess(np.abs(pixel[:3] - colour).max(), 40, (x, y, pixel))

    def test_a_shift_is_measured(self):
        light = self.arts[812, 0][..., :3] @ mb.LUMA
        where = mb.places(812)["ring"]
        moved = 0.8 * light + 0.2 * np.roll(light, 1, 0)
        dx, dy = mb.moved(light, moved, where)
        self.assertAlmostEqual(dx, 0, delta=0.03)
        self.assertAlmostEqual(dy, 0.2, delta=0.06)


if __name__ == "__main__":
    unittest.main()
