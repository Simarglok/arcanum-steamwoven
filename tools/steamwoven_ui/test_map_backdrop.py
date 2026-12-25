"""Tests of map_backdrop.py (ARC-UI-2932) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import re
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_kit  # noqa: E402
import map_backdrop as mb  # noqa: E402

LAYOUT = Path(__file__).resolve().parents[2] / "src" / "Arcanum.Presentation" / "AreaWorldMapArt.cs"
WOOD, BRASS, RED = (60.0, 48.0, 42.0), (190.0, 145.0, 70.0), (180.0, 25.0, 20.0)
K, P = mb.K, mb.PACK_K


def pack_frame() -> np.ndarray:
    """A pack frame of flat colours: a rose of badges, disc and arms with red letters, the legend, the Travel ring, the bracket."""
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
        frame[round((y - 4) * P):round((y + 4) * P), round((x - 1) * P):round((x + 1) * P), :3] = (110, 20, 15)
    frame[round(280 * P):round(284 * P), round(690 * P):round(760 * P), :3] = RED
    round_(*mb.RING, BRASS)
    for x0, y0, x1, y1 in (*mb.BRACKET_CAPS, mb.BRACKET_PLATE):
        frame[round(y0 * P):round(y1 * P), round(x0 * P):round(x1 * P), :3] = BRASS
    return frame


def original_art() -> np.ndarray:
    art = np.tile(np.array(WOOD), (mb.UNITS[1], mb.UNITS[0], 1))
    for x0, y0, x1, y1 in (mb.VIEW, *mb.READOUTS):
        art[y0 - 2:y1 + 2, x0 - 2:x1 + 2] = (150, 110, 60)
        art[y0:y1, x0:x1] = 0
    art[280:284, 688:758] = RED
    return art


class ComposeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        plate = np.zeros((204, 204, 4))
        yy, xx = np.mgrid[0:204, 0:204] + 0.5
        plate[np.hypot(xx - 102, yy - 102) <= 100] = (40, 60, 10, 255)
        plane = np.tile(np.array(WOOD), (1440, 2880, 1))
        cls.image, cls.record = mb.compose(plane, pack_frame(), original_art(), plate)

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
            self.assertLess(self.at(x0 - 3, y0 + 8)[0], 62)

    def test_the_badges_are_bare_brass_on_the_originals_places(self):
        for name, (x, y) in self.record["badges"].items():
            patch = self.image[int((y - 5) * K):int((y + 5) * K), int((x - 5) * K):int((x + 5) * K)].reshape(-1, 3)
            self.assertTrue((patch[:, 0] < 2.2 * patch[:, 1]).all(), f"red is left on the badge {name}")
            self.assertLess(np.abs(patch.mean(0) - BRASS).max(), 25, name)
        measured = {"N": (727.46, 36.72), "W": (693.69, 74.24), "E": (761.12, 74.21), "S": (727.5, 108.41)}   # circles fitted to art 138
        for name, place in measured.items():
            self.assertLess(max(abs(a - b) for a, b in zip(self.record["badges"][name], place)), 0.2, name)

    def test_the_legend_is_red_at_the_originals_place(self):
        colour = self.at(723, 282)
        self.assertGreater(colour[0], 5 * colour[1])
        self.assertLess(self.at(723, 292)[0], 62)

    def test_the_ring_stands_round_the_live_dome(self):
        x, y = self.record["travel_centre"]
        self.assertGreater(self.at(x + 31.5, y)[0], 150)
        self.assertEqual(self.at(x + 28.2, y).max(), 0)
        self.assertGreater(self.at(x, y)[1], self.at(x, y)[0])

    def test_the_wood_passes_behind_the_brackets_ring(self):
        x, y = mb.BRACKET_HOLE[0], 384.0
        self.assertLess(np.abs(self.at(x, y) - WOOD).max(), 45)
        self.assertGreater(self.at(332, 385)[0], 150)


class WoodTests(unittest.TestCase):
    def setUp(self):
        random = np.random.default_rng(1)
        yy = np.arange(400)[:, None]
        dark = np.sin(2 * np.pi * yy / mb.REPEAT * 7 + np.arange(800) / 90) > 0.2
        self.bare = np.where(dark[..., None], (54.0, 34, 29), (78.0, 62, 45)) + random.normal(0, 8, (400, 800, 1))
        self.drawn = np.repeat(random.uniform(20, 90, (1440, 2880, 1)), 3, 2)

    def test_the_plank_is_the_two_arts_and_no_lens(self):
        side = np.tile(np.arange(400.0)[:, None, None], (1, 165, 3))
        sheet = np.full((400, 668, 3), 500.0)
        out = mb.plank(side, sheet)
        self.assertEqual(out[200, 164, 0], 200)
        self.assertEqual(out[200, 165, 0], 500)
        self.assertEqual(out[5, 400, 0], 310)                                                             # the shade under the upper strip
        self.assertEqual(out[60, 60, 0], 60 + mb.REPEAT)
        self.assertEqual(out[60, 130, 0], 60)

    def test_the_wood_keeps_both_colours_and_has_grain(self):
        plane = mb.wood_plane(self.bare, self.drawn)
        before, after = mb.two_colours(self.bare, self.bare), mb.two_colours(plane, self.bare)
        for name in ("dark", "light"):
            self.assertLess(max(abs(a - b) for a, b in zip(before[name], after[name])), 2.5, name)
        soft = mb.two_colours(mb.resized(np.dstack([mb.ndi.gaussian_filter(self.bare[..., c], mb.FIGURE_SOFT) for c in range(3)]), mb.ss.ZONE), self.bare)
        self.assertGreater(after["grain"], 1.3 * soft["grain"])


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
        letters = {m[0]: (float(m[1]), float(m[2])) for m in re.findall(r'\("([NEWS])", \(([\d.]+), ([\d.]+)\)\)', source)}
        self.assertEqual(set(letters), set(mb.BADGES))
        for name, place in letters.items():
            badge = [mb.ROSE.at[i] + (mb.BADGES[name][i] - mb.ROSE.centre[i]) * mb.ROSE.scale[i] for i in (0, 1)]
            self.assertLess(max(abs(a - b) for a, b in zip(badge, place)), 0.65, name)

    def test_the_kit_knows_the_part(self):
        self.assertEqual(mb.IDENT, build_kit.MAP_FRAME)

    def test_the_same_inputs_give_the_same_picture(self):
        part = np.tile(np.array(BRASS), (80, 80, 1))
        self.assertTrue(np.array_equal(mb.bare_badge(part, 40, 40, 30), mb.bare_badge(part, 40, 40, 30)))


if __name__ == "__main__":
    unittest.main()
