"""Tests of map_cover.py (ARC-UI-5674) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import re
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import build_kit  # noqa: E402
from tools.steamwoven_ui.maps import map_backdrop as mb, map_cover as mc  # noqa: E402
from tools.steamwoven_ui.maps.test_map_backdrop import BRASS, LAYOUT, WOOD, original_art, pack_frame  # noqa: E402

K = mb.K


def cover_art(colour=(150.0, 112.0, 60.0)) -> np.ndarray:
    """Art 217 as one flat brass on its outline, clear round it."""
    yy, xx = np.mgrid[0:mc.ART_SIZE[1], 0:mc.ART_SIZE[0]] + 0.5
    held = mc.outline(xx + mc.AT[0], yy + mc.AT[1])
    return np.dstack([np.where(held, c, 0.0) for c in (*colour, 255.0)])


class CoverTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.colour = (150.0, 112.0, 60.0)
        cls.frame_art = original_art()
        cls.frame_art[376:392, 296:499] = cls.colour                                  # the lower half in the same metal
        cls.image = mc.compose(pack_frame(), cls.frame_art, cover_art(cls.colour))

    def at(self, x: float, y: float) -> np.ndarray:
        """The pixel at a point of the window, units."""
        return self.image[int((y - mc.AT[1]) * K), int((x - mc.AT[0]) * K)]

    def test_the_master_has_the_kits_size_and_whole_metal(self):
        self.assertEqual(self.image.shape, (126, 744, 4))
        for x, y in ((397, 344), (345, 356), (450, 356), (330, 370), (460, 370)):
            self.assertEqual(self.at(x, y)[3], 255, (x, y))

    def test_the_map_shows_round_it_and_through_its_opening(self):
        for x, y in ((310, 350), (480, 350), (397, 366), (397, 375.5), (296, 362)):
            self.assertEqual(self.at(x, y)[3], 0, (x, y))

    def test_the_light_is_the_originals(self):
        for x, y in ((345, 357), (330, 366), (460, 366), (397, 343.5)):
            self.assertLess(np.abs(self.at(x, y)[:3] - self.colour).max(), 22, (x, y))

    def test_the_metal_goes_over_row_376_into_the_lower_half(self):
        plate = np.zeros((204, 204, 4))
        below, _ = mb.compose(np.tile(np.array(WOOD), (1440, 2880, 1)), pack_frame(), pack_frame()[..., :3], self.frame_art, plate_of(plate))
        row = below[int(mb.VIEW[3] * K) + 2]
        for x in (310, 330, 350, 440, 460, 480):
            self.assertLess(np.abs(self.at(x, 375.8)[:3] - row[int(x * K) - 2:int(x * K) + 3].mean(0)).max(), 14, x)

    def test_the_outline_is_one_with_the_lower_halfs_opening(self):
        self.assertAlmostEqual(mc.HOLE[0], mb.BRACKET_HOLE[0] + mb.BRACKET_MOVE[0])
        self.assertAlmostEqual(mc.HOLE[1], mb.BRACKET_HOLE[1] + mb.BRACKET_MOVE[1])
        self.assertEqual(mc.HOLE[2], mb.BRACKET_HOLE[2])


def plate_of(plate: np.ndarray) -> np.ndarray:
    yy, xx = np.mgrid[0:204, 0:204] + 0.5
    plate[np.hypot(xx - 102, yy - 102) <= 100] = (40, 60, 10, 255)
    return plate


class PinTests(unittest.TestCase):
    def test_the_place_is_the_windows_own(self):
        found = re.search(r"CoverAt = \((\d+), (\d+)\)", LAYOUT.read_text(encoding="utf-8"))
        self.assertEqual(mc.AT, tuple(map(int, found.groups())))
        self.assertEqual(mc.AT[1] + mc.ART_SIZE[1], mb.VIEW[3])

    def test_the_kit_knows_the_part(self):
        self.assertEqual(mc.IDENT, build_kit.MAP_COVER)


class BrassTests(unittest.TestCase):
    def test_a_ragged_edge_is_run_over_with_clean_brass(self):
        part, known = np.full((40, 40, 3), 200.0), np.zeros((40, 40))
        part[:, :20], known[:, 20:] = BRASS, 1.0
        self.assertLess(np.abs(mb.run_out(part, known) - 200).max(), 1e-6)

    def test_the_right_capsules_scratches_go_and_nothing_else_changes(self):
        x0, y0, x1, y1 = mb.BRACKET
        P = mb.PACK_K
        frame = np.tile(np.array(BRASS), ((y1 - y0) * P, (x1 - x0) * P, 1))
        scratch = (slice(int((376 - y0) * P), int((376 - y0) * P) + 2), slice(int((452 - x0) * P), int((480 - x0) * P)))
        frame[scratch] *= 1.5
        out = mb.healed(frame)
        self.assertLess(np.abs(out[scratch] / BRASS - 1).max(), 0.12)
        self.assertEqual(np.abs(out - frame)[:, :int((440 - x0) * P)].max(), 0)

    def test_an_edge_is_painted_in_the_colours_of_its_own_depth(self):
        art = np.zeros((mb.UNITS[1], mb.UNITS[0], 3))
        art[100], art[101] = 200, 50
        small = np.tile(np.arange(mb.UNITS[1])[:, None] - 99.5, (1, mb.UNITS[0]))
        rows = (np.arange(1440) + 0.5) / K - 100
        depth = np.tile(rows[:, None], (1, 2880))
        known, where = np.zeros(small.shape, bool), np.zeros(depth.shape, bool)
        known[100:102, 100:120] = True
        where[361:367, 395] = True
        out = mb.edge_paint(art, known, small, depth, where, 0.24, 1.8)[361:367, 395, 0]
        self.assertGreater(out[0], 195)
        self.assertLess(out[-1], 60)


if __name__ == "__main__":
    unittest.main()
