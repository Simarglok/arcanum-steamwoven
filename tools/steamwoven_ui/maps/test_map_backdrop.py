"""Tests of map_backdrop.py (ARC-UI-2932) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import re
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import build_kit  # noqa: E402
from tools.steamwoven_ui.maps import map_backdrop as mb  # noqa: E402

LAYOUT = Path(__file__).resolve().parents[3] / "src" / "Arcanum.Presentation" / "AreaWorldMapArt.cs"
WOOD, BRASS, RED = (60.0, 48.0, 42.0), (190.0, 145.0, 70.0), (180.0, 25.0, 20.0)
GOLD = (170.0, 130.0, 50.0)                      # the original's brass, which the pack's takes
K, P = mb.K, mb.PACK_K


def pack_frame() -> np.ndarray:
    """A pack frame of flat colours: a rose of badges, disc and arms, the Travel ring, the bracket."""
    frame = np.zeros((mb.UNITS[1] * P, mb.UNITS[0] * P, 4))
    frame[..., :3], frame[..., 3] = WOOD, 255
    yy, xx = (np.mgrid[0:frame.shape[0], 0:frame.shape[1]] + 0.5) / P

    def round_(x, y, r, colour):
        frame[np.hypot(xx - x, yy - y) <= r, :3] = colour
    round_(*mb.HUB, BRASS)
    frame[round(40 * P):round(104 * P), round(727 * P):round(732 * P), :3] = BRASS                       # the upright arm
    for arm in mb.ARMS:
        x0, y0 = min(p[0] for p in arm), min(p[1] for p in arm)
        x1, y1 = max(p[0] for p in arm), max(p[1] for p in arm)
        frame[round(y0 * P):round(y1 * P), round(x0 * P):round(x1 * P), :3] = BRASS
    for x, y, r in mb.BADGES.values():
        round_(x, y, r, BRASS)
    round_(*mb.RING_AT, mb.RING_RADIUS + 1, BRASS)
    for x0, y0, x1, y1 in (*mb.BRACKET_CAPS, mb.BRACKET_PLATE):
        frame[round(y0 * P):round(y1 * P), round(x0 * P):round(x1 * P), :3] = BRASS
    return frame


def original_art() -> np.ndarray:
    art = np.tile(np.array(WOOD), (mb.UNITS[1], mb.UNITS[0], 1))
    for x0, y0, x1, y1 in (mb.VIEW, *mb.READOUTS):
        art[y0 - 2:y1 + 2, x0 - 2:x1 + 2] = (150, 110, 60)
        art[y0:y1, x0:x1] = 0
    art[266:310, 672:785] = RED                                                                         # the legend's red is read under its shapes
    yy, xx = np.mgrid[0:mb.UNITS[1], 0:mb.UNITS[0]] + 0.5
    art[np.hypot(xx - mb.RING_AT[0], yy - mb.RING_AT[1]) <= 35] = GOLD
    art[380:392, 296:372] = GOLD
    art[377:391, 374:421] = GOLD
    return art


class ComposeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        plate = np.zeros((204, 204, 4))
        yy, xx = np.mgrid[0:204, 0:204] + 0.5
        plate[np.hypot(xx - 102, yy - 102) <= 100] = (40, 60, 10, 255)
        plane = np.tile(np.array(WOOD), (1440, 2880, 1))
        cls.image, cls.record = mb.compose(plane, pack_frame(), pack_frame()[..., :3], original_art(), plate)

    def at(self, x: float, y: float) -> np.ndarray:
        return self.image[int(y * K), int(x * K)]

    def test_the_view_and_the_readouts_are_black_wells_to_their_edges(self):
        for x0, y0, x1, y1 in (mb.VIEW, *mb.READOUTS):
            for x, y in ((x0 + 0.5, y0 + 0.5), (x1 - 0.5, y0 + 0.5), (x0 + 0.5, y1 - 0.5), (x1 - 0.5, y1 - 0.5), ((x0 + x1) / 2, (y0 + y1) / 2)):
                self.assertEqual(self.at(x, y).max(), 0, (x, y))

    def test_a_gilt_line_of_two_units_closes_each_well(self):
        for x0, y0, x1, y1 in (mb.VIEW, *mb.READOUTS):
            for x, y in ((x0 - 1, y0 + 8), (x1 + 1, y0 + 8), (x0 + 30, y0 - 1), (x0 + 30, y1 + 1)):
                self.assertGreater(self.at(x, y)[0], 120, (x, y))
            self.assertEqual(self.at(x0 - 4, y0 + 8)[0], WOOD[0])                                         # the original's line casts no shadow

    def test_the_badges_stand_at_the_originals_places(self):
        measured = {"N": (727.46, 36.72, 10.3), "W": (693.69, 74.24, 8.2), "E": (761.12, 74.21, 8.2), "S": (727.5, 108.41, 8.3)}   # circles fitted to art 138
        for name, (x, y, r) in measured.items():
            rim = []
            for angle in np.radians(np.arange(0, 360, 3)):
                along = np.arange(r + 2.5, r - 2.5, -0.05)                                                # from outside in: the first brass is the disc's edge, or an arm's
                brass = [self.at(x + d * np.cos(angle), y + d * np.sin(angle))[0] > 110 for d in along]
                if any(brass) and not brass[0]:
                    rim.append((x + along[brass.index(True)] * np.cos(angle), y + along[brass.index(True)] * np.sin(angle)))
            rim = np.array([at for at in rim if abs(np.hypot(at[0] - x, at[1] - y) - r) < 0.8])           # an arm or a corner of the plate reaches farther out
            self.assertGreater(len(rim), 25, name)
            fit = np.linalg.lstsq(np.column_stack((2 * rim, np.ones(len(rim)))), (rim ** 2).sum(1), rcond=None)[0]
            radius = np.sqrt(fit[2] + fit[0] ** 2 + fit[1] ** 2)
            self.assertLess(max(abs(fit[0] - x), abs(fit[1] - y)), 0.2, (name, fit))
            self.assertLess(abs(radius - r), 0.4, (name, radius))

    def test_the_letters_are_sunk_into_the_badges_with_red_paint_on_the_floor(self):
        boxes = {"N": (724, 32, 731, 41), "W": (689, 70, 699, 79), "E": (759, 70, 763, 79), "S": (726, 105, 730, 114)}   # the red pixels of art 138
        for name, box in boxes.items():
            x, y, r = mb.BADGES[name]
            y0, x0, half = int(y * K), int(x * K), int(r * 0.8 * K)
            patch = self.image[y0 - half:y0 + half, x0 - half:x0 + half]
            red = (patch[..., 0] > 60) & (patch[..., 1] < 0.35 * patch[..., 0])
            rows, columns = np.nonzero(red)
            found = ((columns.min() + x0 - half) / K, (rows.min() + y0 - half) / K, (columns.max() + 1 + x0 - half) / K, (rows.max() + 1 + y0 - half) / K)
            self.assertLess(max(abs(a - b) for a, b in zip(found, box)), 0.6, (name, found))
            self.assertLess(np.abs(patch[red].mean(0) - np.array((105, 0, 0))).max(), 25, name)
        metal = self.at(765, 72)
        self.assertLess(self.at(758.6, 74.0) @ mb.LUMA, 0.55 * (metal @ mb.LUMA))                          # the wall at the left lies in the shadow,
        self.assertGreater(self.at(760.25, 72.6) @ mb.LUMA, 1.05 * (metal @ mb.LUMA))                      # the right edge takes the light

    def test_the_legend_is_paint_on_the_planks_own_relief(self):
        plank = np.tile(np.array(WOOD), (1440, 2880, 1))
        plank[(np.arange(1440) // 3) % 3 == 0] *= 0.45                                                     # furrows along the grain
        painted, _ = mb.painted_legend(plank, original_art())
        x0, head, _, row, body, _ = mb.LEGEND_ARROWS[1]
        arrow = painted[int((row - body + 0.8) * K):int((row + body - 0.8) * K), int((x0 + 1) * K):int((head - 1) * K)]
        self.assertTrue((arrow[..., 0] > 3 * arrow[..., 1]).all())
        self.assertGreater(arrow[..., 0].mean(1).std(), 4 * arrow[..., 0].mean(0).std())                    # the stripes run along the grain
        for x, y, _ in mb.LEGEND_DOTS:
            self.assertLess(np.abs(self.at(x, y) - RED).max(), 6, (x, y))                                   # an even plank takes even paint
        self.assertLess(self.at(700, 296)[0], WOOD[0])                                                      # the wood round it is scorched
        x, y, reach = mb.LEGEND_CROSS[:3]
        self.assertLess(self.at(x + 3, y - 3) @ mb.LUMA, 0.5 * np.array(WOOD) @ mb.LUMA)

    def test_the_ring_stands_at_the_originals_place_round_the_dome(self):
        x, y = mb.RING_AT
        self.assertGreater(self.at(x + 31.5, y)[0], 150)
        self.assertEqual(self.at(x, y + 28.1).max(), 0)
        self.assertLess(self.at(x + 28, y + 28)[0], 0.5 * WOOD[0])                                        # light from the upper left: the shadow lies right and below
        self.assertGreater(self.at(x - 28, y - 28)[0], 0.95 * WOOD[0])
        self.assertGreater(self.at(x, y)[1], self.at(x, y)[0])

    def test_the_wood_passes_behind_the_brackets_ring(self):
        x, y = mb.BRACKET_HOLE[0], 384.0
        self.assertLess(np.abs(self.at(x, y) - WOOD).max(), 45)
        self.assertLess(self.at(x, mb.VIEW[3] + 1.4)[0], 1.05 * WOOD[0])                                  # no gilt line is seen through it
        self.assertGreater(self.at(332, 385)[0], 150)

    def test_the_brackets_two_pins_lie_whole_on_the_gilt_line(self):
        art = np.tile(np.array(WOOD), (mb.UNITS[1], mb.UNITS[0], 1))
        art[373:378, 294:299] = art[374:378, 492:501] = (240, 220, 120)
        pins = mb.pin_layer(art)
        for x0, y0, x1, y1, _ in mb.BRACKET_PINS:
            middle = pins[int((y0 + y1) / 2 * K), int((x0 + x1) / 2 * K)]
            self.assertLess(np.abs(middle - (240, 220, 120, 1)).max(), 1)
            self.assertGreater(y1, mb.VIEW[3] + 1)                                                          # each reaches below the view, into this part
            self.assertEqual(pins[int((y1 + 0.6) * K), int((x0 + x1) / 2 * K), 3], 0)


class PinTests(unittest.TestCase):
    def test_the_places_are_the_windows_own(self):
        source = LAYOUT.read_text(encoding="utf-8")
        view = re.search(r"View = \((\d+), (\d+), (\d+), (\d+)\)", source)
        self.assertIsNotNone(view)
        x, y, width, height = map(int, view.groups())
        self.assertEqual(mb.VIEW, (x, y, x + width, y + height))
        pair = re.search(r"ReadoutWest = \((\d+), (\d+), (\d+), (\d+)\), ReadoutSouth = \((\d+), (\d+), (\d+), (\d+)\)", source)
        self.assertIsNotNone(pair)
        values = tuple(map(int, pair.groups()))
        for box, (x, y, width, height) in zip(mb.READOUTS, (values[:4], values[4:])):
            self.assertTrue(box[0] <= x and x + width <= box[2] and box[1] <= y and y + height <= box[3], (box, x, y))
        travel = re.search(r"AreaWorldMapArtButton\.Travel => \(TravelArt, (\d+), (\d+)\)", source)
        self.assertEqual(mb.DOME_AT, tuple(map(int, travel.groups())))

    def test_the_kit_knows_the_part(self):
        self.assertEqual(mb.IDENT, build_kit.MAP_FRAME)

    def test_a_letter_goes_from_the_picture_that_is_enlarged(self):
        art = np.tile(np.array(BRASS), (mb.UNITS[1], mb.UNITS[0], 1))
        x, y, _ = mb.BADGES["N"]
        art[int(y) - 4:int(y) + 5, int(x) - 3:int(x) + 4] = (105, 0, 0)
        bare = mb.upscale_input(art)
        self.assertEqual(bare.shape, (mb.SIGNS[3], mb.SIGNS[2] - mb.SIGNS[0], 3))
        self.assertLess(np.abs(bare - BRASS).max(), 2)

    def test_the_enlarged_crop_is_brought_to_the_originals_pixels(self):
        x0, y0, x1, y1 = mb.SIGNS
        small = np.random.default_rng(3).uniform(40, 200, (y1 - y0, x1 - x0, 3))
        big = np.full(((y1 - y0) * P, (x1 - x0) * P, 3), 120.0)
        out = mb.signs(big, small)[y0 * P:y1 * P, x0 * P:x1 * P].reshape(y1 - y0, P, x1 - x0, P, 3).mean((1, 3))
        self.assertLess(np.abs(out - small).mean(), 0.6 * np.abs(120 - small).mean())


if __name__ == "__main__":
    unittest.main()
