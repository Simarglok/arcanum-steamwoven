"""Tests of top_strip_build.py (ARC-UI-3189) on a synthetic strip; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import build_kit  # noqa: E402
from tools.steamwoven_ui.strips import top_strip_build as ts  # noqa: E402

WOOD, IRON = np.array([60.0, 45.0, 35.0]), np.array([50.0, 48.0, 52.0])


def cuts() -> tuple[np.ndarray, np.ndarray]:
    y = np.arange(ts.UNITS[1]) + 0.5
    left = ts.edge_line(ts.LEFT_EDGE, ts.TIPS["left"], True)
    right = ts.edge_line(ts.RIGHT_EDGE, ts.TIPS["right"], False)
    return np.interp(y, left[::-1, 1], left[::-1, 0]), np.interp(y, right[::-1, 1], right[::-1, 0])


def synthetic() -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """(strip, opened, plugged): wood between two iron ends, black along the left curve, a light bevel along the lower right one, slots with a shadow line and a lip."""
    x = np.arange(ts.UNITS[0]) + 0.5
    left, right = cuts()
    noise = np.random.default_rng(1).normal(0, 2, (*ts.UNITS[::-1], 1))
    plugged = np.zeros((*ts.UNITS[::-1], 4))
    plugged[..., 3] = 255
    for y in range(ts.UNITS[1]):
        wood = (x > left[y]) & (x < right[y])
        row = np.where(wood[:, None], WOOD, IRON) + noise[y]
        row[(x > left[y]) & (x < left[y] + 2.5)] = 0
        if y > 20:
            row[(x > right[y]) & (x < right[y] + 2)] = 150
        else:
            row[(x < right[y]) & (x > right[y] - 2.5)] = 0
        if y >= ts.FOOT:
            row = np.where(wood[:, None], (30.0, 22.0, 15.0), 0)
        plugged[y, :, :3] = row
    opened = plugged.copy()
    for slot in range(5):
        x0, y0, n = ts.SLOT_X + ts.SLOT_STEP * slot, ts.SLOT_Y, ts.SLOT
        opened[y0 - 1:y0 + n + 1, x0 - 1:x0 + n + 1, :3] *= 0.4
        opened[y0:y0 + n, x0:x0 + n, :3] = plugged[y0:y0 + n, x0:x0 + n, :3]
        opened[y0 + n + 1, x0:x0 + n + 2, :3] = 110
        opened[y0:y0 + n + 2, x0 + n + 1, :3] = 110
    return opened.copy(), opened, plugged


class StripTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        dice = np.random.default_rng(2)
        cls.opened, cls.plugged, cls.cover, cls.fits = ts.strip_plane(*synthetic(), dice.normal(0, 4, ts.SIZE[::-1]), dice.normal(0, 4, ts.SIZE[::-1]))

    def at(self, plane: np.ndarray, x: float, y: float, reach: int = 2) -> np.ndarray:
        cx, cy = round(x * ts.KX), round(y * ts.KY)
        return plane[cy - reach:cy + reach + 1, cx - reach:cx + reach + 1].mean((0, 1))

    def test_wood_and_iron_keep_their_colours(self) -> None:
        self.assertLess(np.abs(self.at(self.opened, 420, 1, 3) - WOOD).max(), 6)
        self.assertLess(np.abs(self.opened[30:100, round(300 * ts.KX):round(306 * ts.KX)].mean((0, 1)) - WOOD).max(), 4)
        self.assertLess(np.abs(self.opened[20:130, round(785 * ts.KX):round(795 * ts.KX)].mean((0, 1)) - IRON).max(), 4)

    def test_the_left_curve_has_an_unbroken_black_line_and_the_right_one_a_bevel(self) -> None:
        left, right = cuts()
        for y in range(6, 38):
            self.assertLess(self.at(self.opened, left[y] + 1.2, y + 0.5, 0).max(), 14, y)
        for y in range(24, 38):
            self.assertGreater(self.at(self.opened, right[y] + 1.0, y + 0.5, 0).min(), 110, y)
        for y in range(6, 18):
            self.assertLess(self.at(self.opened, right[y] - 1.2, y + 0.5, 0).max(), 14, y)

    def test_a_slot_has_its_line_and_lip_and_a_plug_hides_both(self) -> None:
        lip = ts.SLOT_X + ts.SLOT + 1.5
        self.assertGreater(self.at(self.opened, lip, 18, 0)[0], 95)
        self.assertLess(self.at(self.opened, ts.SLOT_X - 0.5, 18, 0)[0], 35)
        self.assertLess(np.abs(self.at(self.plugged, lip, 18, 1) - WOOD).max(), 12)

    def test_the_foot_is_black_under_iron_and_dark_under_wood_with_a_sharp_edge(self) -> None:
        self.assertEqual(0, self.opened[-6:, :round(200 * ts.KX)].max())
        self.assertLess(np.abs(self.opened[-5:, 1200:1800].mean((0, 1)) - (30, 22, 15)).max(), 3)
        edge = round(ts.FOOT * ts.KY)
        self.assertGreater(self.opened[edge - 3, 1200:1800].mean(), 35)

    def test_the_iron_covers_the_ends_alone(self) -> None:
        self.assertEqual((1.0, 0.0, 1.0), (self.cover[75, 10], self.cover[75, 1440], self.cover[75, 2870]))

    def test_the_curves_meet_the_read_points(self) -> None:
        with self.assertRaises(ts.StripError):
            ts.edge_line(tuple((y, x + 6 * (i % 2)) for i, (y, x) in enumerate(ts.LEFT_EDGE)), ts.TIPS["left"], True)


class LayerScaleTests(unittest.TestCase):
    def test_a_layer_drawn_at_its_own_scale_falls_on_the_board(self) -> None:
        """The viewer lays a hardware layer at 3.6 px a unit and the board at 150 / 41: a mark of the strip stands at one unit in both."""
        picture = np.zeros((ts.SIZE[1], 4, 4))
        picture[..., 3] = 1
        picture[round(ts.FOOT * ts.KY):, :, 0] = 100          # the foot's edge, 39 units down
        laid = ts.at_layer_scale(picture)
        edge = np.interp(50, laid[:, 0, 0], (np.arange(ts.SIZE[1]) + 0.5) / ts.PLATE_KY)
        self.assertAlmostEqual(round(ts.FOOT * ts.KY) / ts.KY, edge, delta=0.05)
        rows = (np.arange(ts.SIZE[1]) + 0.5) / ts.PLATE_KY
        self.assertTrue((laid[rows > ts.UNITS[1] + 0.2, :, 3] == 0).all())
        self.assertTrue((laid[rows < ts.UNITS[1] - 0.2, :, 3] == 1).all())


class IronTests(unittest.TestCase):
    def test_the_iron_is_sharper_than_an_enlargement_and_the_original_at_its_size(self) -> None:
        dice = np.random.default_rng(7)
        bare = np.full((*ts.UNITS[::-1], 3), 45.0)
        bare[10:20, 300:330] = 85.0                            # one speck
        known = np.ones(bare.shape[:2], bool)
        iron = ts.sharp_iron(bare, known, dice.normal(0, 1, ts.SIZE[::-1]))
        small = ts.resized(iron, ts.UNITS, ts.Image.BOX)
        self.assertLess(np.abs(small - bare).mean(), 0.5)
        self.assertLess(np.abs(small[8:22, 298:332] - bare[8:22, 298:332]).max(), 14)
        across = iron[round(12 * ts.KY):round(18 * ts.KY), :, 0].mean(0)
        smooth = ts.resized(bare)[round(12 * ts.KY):round(18 * ts.KY), :, 0].mean(0)
        self.assertGreater(np.abs(np.diff(across)).max(), 1.2 * np.abs(np.diff(smooth)).max())
        self.assertGreater(iron[:20, :200, 0].std(), 1.5)       # the grain
        self.assertLess(iron[:20, :200, 0].std(), 6)


def mirrored(plane: np.ndarray, wide: int = 60) -> float:
    """The strongest likeness of the plane to its own mirror about any upright or level line, 0..1."""
    return max(abs(np.corrcoef(g[:, x - wide:x].ravel(), g[:, x:x + wide][:, ::-1].ravel())[0, 1]) for g in (plane, plane.T) for x in range(wide, g.shape[1] - wide, 2))


class GrainTests(unittest.TestCase):
    def test_the_even_grain_has_no_mirror_and_no_repeat_and_keeps_its_strength(self) -> None:
        plate = np.zeros((150, 400, 4))
        plate[..., :3], plate[..., 3] = 50 + 4 * np.random.default_rng(3).normal(size=(150, 400, 1)), 255
        plate[:, 118:, 3] = 0                                     # one whole piece of iron, as on the real plate
        tiles = ts.fine_iron(plate)
        self.assertGreater(mirrored(tiles[:, :900]), 0.9)         # what this rule is for: the tiles are mirrored
        grain = ts.even_grain(tiles, (300, 900))
        self.assertLess(mirrored(grain), 0.1)
        for step in (232, 464):
            self.assertLess(abs(np.corrcoef(grain[:, :-step].ravel(), grain[:, step:].ravel())[0, 1]), 0.1)
        self.assertAlmostEqual(grain.std() / tiles.std(), 1, delta=0.05)


class RustTests(unittest.TestCase):
    """The rust at the right end (ARC-UI-6005)."""

    @classmethod
    def setUpClass(cls) -> None:
        cls.strip = np.zeros((*ts.UNITS[::-1], 4))
        cls.strip[..., :3], cls.strip[..., 3] = IRON, 255
        rows = np.where(np.arange(ts.UNITS[1])[:, None] % 4 == 0, (48.0, 34.0, 20.0), (20.0, 11.0, 3.0))      # bright bars one pixel high
        cls.strip[:, ts.RUST:, :3] = rows[:, None]
        cls.strip[ts.FOOT:, :ts.RUST, :3] = 0
        cls.width = ts.SIZE[0] - ts.RUST_FROM
        iron = np.full((ts.SIZE[1], cls.width, 3), 1.0) * IRON
        iron[round(ts.FOOT * ts.KY):] = 0
        cls.end = ts.rusty_end(cls.strip, iron)
        planes = synthetic()                                     # and the same rust through the whole rule, on both planes
        for plane in planes:
            plane[:, ts.RUST:, :3] = rows[:, None]
        dice = np.random.default_rng(2)
        opened, plugged, _, _ = ts.strip_plane(*planes, dice.normal(0, 4, ts.SIZE[::-1]), dice.normal(0, 4, ts.SIZE[::-1]))
        cls.ends = {"alone": cls.end, "opened": opened[:, ts.RUST_FROM:], "plugged": plugged[:, ts.RUST_FROM:]}

    def test_the_edge_is_one_straight_line(self) -> None:
        edge = round(ts.RUST * ts.KX) - ts.RUST_FROM
        for name, end in self.ends.items():
            with self.subTest(name):
                face = end[:round(ts.FOOT * ts.KY) - 2, :, 2]
                iron, rust = face[:, :edge - 1], face[:, edge:]
                self.assertGreater(iron.min(), 42)               # iron up to it in every row
                self.assertLess(rust.max(), 40)                  # rust behind it in every row

    def test_a_pixel_row_of_the_original_is_no_bar(self) -> None:
        def bars(rows: np.ndarray, period: float) -> float:      # how strongly the light swings with the original's bars
            return abs((rows - rows.mean()) @ np.exp(2j * np.pi * np.arange(len(rows)) / period)) / len(rows)

        whole = 36                                               # rows of the original: nine bars
        original = bars(self.strip[:whole, ts.RUST, :3] @ ts.LUMA, 4)
        for name, end in self.ends.items():
            with self.subTest(name):
                rust = end[:round(ts.FOOT * ts.KY), -7:] @ ts.LUMA
                self.assertLess(bars(rust.mean(1)[:round(whole * ts.KY)], 4 * ts.KY), 0.3 * original)
                self.assertGreater(rust.std(), 5)                # and still no even fill

    def test_the_slow_light_stands_at_the_originals_height(self) -> None:
        strip = self.strip.copy()
        strip[14:20, ts.RUST:, :3] *= 1.8                        # one pale patch
        rust = ts.rusty_end(strip, np.full((ts.SIZE[1], self.width, 3), 1.0) * IRON)[:, -7:] @ ts.LUMA
        inside, outside = rust[round(15 * ts.KY):round(19 * ts.KY)].mean(), rust[round(25 * ts.KY):round(35 * ts.KY)].mean()
        self.assertGreater(inside, 1.4 * outside)

    def test_the_colours_are_the_originals_at_its_size(self) -> None:
        whole = np.zeros((ts.SIZE[1], 36, 3))
        whole[:, -self.width:] = self.end
        small = ts.resized(whole, (10, ts.UNITS[1]), ts.Image.BOX)
        for part in (slice(0, ts.FOOT), slice(ts.FOOT, None)):
            for column in ((-3, -2, -1) if part.start == 0 else (-2, -1)):
                self.assertLess(np.abs(small[part, column].mean(0) - self.strip[part, column, :3].mean(0)).max(), 1, (part, column))


class ManifestTests(unittest.TestCase):
    def test_the_manifest_names_this_rule_for_every_part_it_writes(self) -> None:
        self.assertEqual(13, len(build_kit.TOP_STRIP_PARTS))
        manifest = __import__("json").loads((Path(__file__).parents[1] / "kit.json").read_text(encoding="utf-8"))
        named = {p["id"] for p in manifest["parts"] if str(p.get("provenance")).startswith("rule:top_strip_build:")}
        self.assertEqual(set(build_kit.TOP_STRIP_PARTS), named)

    def test_the_drawn_wood_and_the_iron_grain_are_pinned_copies_outside_the_masters(self) -> None:
        for path, digest in ((ts.WOOD, ts.WOOD_SHA), (ts.IRON, ts.IRON_SHA)):
            self.assertFalse(path.startswith("masters/"))
            self.assertRegex(digest, "^[0-9a-f]{64}$")


if __name__ == "__main__":
    unittest.main()
