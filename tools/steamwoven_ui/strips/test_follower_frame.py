"""Tests of follower_frame.py (ARC-UI-5677) on a synthetic frame; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import argparse
import json
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.shared import fit  # noqa: E402
from tools.steamwoven_ui.strips import follower_frame as ff  # noqa: E402

PLACES = {"window": (ff.WINDOW[0] + ff.UNDER, ff.WINDOW[1] + ff.UNDER, ff.WINDOW[2] - ff.UNDER, ff.WINDOW[3] - ff.UNDER), "slot 1": ff.SLOTS[0], "slot 2": ff.SLOTS[1]}


def synthetic() -> np.ndarray:
    """A plate with a light upper left bevel, a dark lower right one, a black line round the opening, two slots, their light lips and one speck."""
    x, y = np.meshgrid(np.arange(ff.UNITS[0]) + 0.5, np.arange(ff.UNITS[1]) + 0.5)
    band = ff.bands(x, y, under=0)
    light = np.array([50, 120, 18, 3, 0, 28, 75, 30, 62, 60, 0], float)[band]
    light[10, 1] = 100
    return np.dstack((light, light * 0.95, light, np.where(band == 10, 0, 255)))


class FrameTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.art = synthetic()
        cls.grain = np.random.default_rng(3).normal(0, 4, ff.SIZE[::-1])
        cls.part = ff.render(cls.art, cls.grain)
        cls.small = ff.shrunk(cls.part)

    def test_openings_are_the_originals_places_within_the_limit(self) -> None:
        for name, found in ff.openings().items():
            for got, want in zip(found, PLACES[name]):
                self.assertLessEqual(abs(got - want), 0.05, name)

    def test_the_viewers_portrait_and_bars_lie_in_the_openings(self) -> None:
        source = (Path(__file__).resolve().parents[3] / "src/Arcanum.Presentation/AreaPanelArt.cs").read_text(encoding="utf-8")
        for line in ("ImageX = 4, ImageY = 4, PortraitSize = 32", "BarX = 3, HealthBarY = 39, FatigueBarY = 44", "BarWidth = 34, BarHeight = 3"):
            self.assertIn(line, source)      # the bars stand one unit below the slots' tops, as the original's draw call has them (0x56B290)
        self.assertEqual([s[0] for s in ff.SLOTS], [3, 3])
        self.assertEqual([s[1] + 1 for s in ff.SLOTS], [39, 44])

    def test_no_ground_shows_beside_the_portrait(self) -> None:
        kx, ky = ff.SIZE[0] / ff.UNITS[0], ff.SIZE[1] / ff.UNITS[1]
        x0, y0, x1, y1 = ff.WINDOW
        alpha = self.part[..., 3]
        self.assertEqual(alpha[:, :int(x0 * kx) + 1].min(), 255)
        self.assertEqual(alpha[:int(y0 * ky) + 1].min(), 255)
        self.assertEqual(alpha[:, int(x1 * kx):].min(), 255)
        self.assertEqual(alpha[int(y1 * ky):].min(), 255)

    def test_light_comes_from_the_upper_left(self) -> None:
        light = self.small[..., :3] @ ff.LUMA
        self.assertGreater(light[5:35, 0].mean(), 2 * light[5:35, 1].mean())
        self.assertGreater(light[0, 5:35].mean(), 2 * light[1, 5:35].mean())
        self.assertLess(light[5:35, 39].mean(), light[5:35, 38].mean())
        self.assertGreater(light[41, 5:35].mean(), light[37, 5:35].mean())     # a recess: dark above, light below

    def test_brought_down_it_is_the_original(self) -> None:
        metal = (self.art[..., 3] > 0) & (self.art[..., 0] > 8)
        self.assertLess(np.abs(self.small[..., :3] - self.art[..., :3])[metal].mean(), 7)

    def test_the_light_bevel_is_one_edge_with_a_clear_step(self) -> None:
        light = self.part[..., :3] @ ff.LUMA
        rows = light[20:120].mean(0)
        self.assertGreater(rows[:3].min(), 0.8 * rows[:3].max())
        self.assertGreater(rows[2] - rows[4], 0.7 * (120 - 50))

    def test_a_single_speck_is_not_enlarged(self) -> None:
        plain = self.art.copy()
        plain[10, 1, :3] = plain[14, 1, :3]
        self.assertLess(np.abs(ff.render(plain, self.grain) - self.part).max(), 5)

    def test_the_metal_has_one_tint(self) -> None:
        light = self.part[..., :3] @ ff.LUMA
        ratio = (self.part[..., 0] / np.maximum(light, 1))[light > 20]
        self.assertLess(ratio.max() - ratio.min(), 0.01)

    def test_the_opening_is_clear_and_the_plate_solid(self) -> None:
        alpha = self.part[..., 3]
        self.assertEqual(alpha[60, 72], 0)
        self.assertEqual(alpha[:10].min(), 255)
        self.assertEqual(alpha[136:].min(), 255)

    def test_same_inputs_same_picture(self) -> None:
        self.assertTrue(np.array_equal(self.part, ff.render(self.art, self.grain)))

    def test_the_grain_is_not_mirrored(self) -> None:
        plate = np.zeros((150, 400, 4))
        plate[..., :3], plate[..., 3] = 50 + 4 * np.random.default_rng(3).normal(size=(150, 400, 1)), 255
        plate[:, 118:, 3] = 0
        grain = ff.grain_plane(plate, ff.SIZE)
        self.assertEqual(grain.shape, ff.SIZE[::-1])
        for plane in (grain, grain.T):
            for at in range(40, plane.shape[1] - 40, 2):
                self.assertLess(abs(np.corrcoef(plane[:, at - 40:at].ravel(), plane[:, at:at + 40][:, ::-1].ravel())[0, 1]), 0.15)

    def test_another_opening_is_refused(self) -> None:
        art = self.art.copy()
        art[4, 4, 3] = 255
        with self.assertRaises(ff.FrameError):
            ff.render(art, self.grain)

    def test_a_part_off_its_place_or_unlike_the_original_is_refused(self) -> None:
        good = {"edges": PLACES, "difference": 3.0}
        self.assertEqual(ff.gates(good), [])
        self.assertEqual(len(ff.gates({**good, "difference": 9.0})), 1)
        self.assertEqual(len(ff.gates({**good, "edges": {**PLACES, "slot 1": (3.0, 38.1, 37.0, 41.0)}})), 1)

    def test_fit_does_not_overwrite_it(self) -> None:
        with self.assertRaisesRegex(fit.FitError, "follower_frame.py alone"):
            fit.run_fit(argparse.Namespace(part=ff.PART, manifest=None, local_root="."))

    def test_on_screen_the_black_line_is_even_at_every_scale(self) -> None:
        for scale in [2.4, 1.8, 1.28, *np.arange(1.0, 4.0, 0.07)]:
            place = ff.screen_layout(scale)
            (x0, y0, x1, y1), ring = place["portrait"], place["ring"]
            self.assertEqual(len({x0 - ring[0], y0 - ring[1], ring[2] - x1, ring[3] - y1}), 1, scale)
            self.assertEqual(len({slot[3] - slot[1] for slot in place["slots"]}), 1, scale)
            self.assertEqual(len({bar[1] - slot[1] for bar, slot in zip(place["bars"], place["slots"])}), 1, scale)
            self.assertLessEqual(place["bars"][1][3], place["size"][1])

    def test_on_screen_no_pixel_at_the_black_line_is_half_dark(self) -> None:
        for scale in (2.4, 1.8, 1.28):
            picture, place = ff.on_screen(self.part, scale)
            light = picture @ ff.LUMA
            x0, y0, x1, y1 = place["ring"]
            self.assertEqual(light[y0:y1, x0:x1].max(), 0)
            for top, bottom in ((s[1], s[3]) for s in place["slots"]):
                self.assertEqual(light[top:bottom, x0:x1].max(), 0)
            middle = (y0 + y1) // 2
            self.assertGreater(light[middle, x0 - 1], 0.7 * light[middle, x0 - 2])
            self.assertGreater(light[y0 - 1, middle], 0.7 * light[y0 - 2, middle])
            self.assertGreater(light[middle, x1], 15)

    def test_on_screen_no_metal_reads_a_pixel_a_black_edge_crosses(self) -> None:
        kx, ky = ff.SIZE[0] / ff.UNITS[0], ff.SIZE[1] / ff.UNITS[1]
        marked = np.zeros((ff.SIZE[1], ff.SIZE[0], 3))
        for x0, y0, x1, y1 in (ff.BLACK_LINE, *ff.SLOTS):
            marked[int(np.floor(y0 * ky + 1e-9)):int(np.ceil(y1 * ky - 1e-9)), int(np.floor(x0 * kx + 1e-9)):int(np.ceil(x1 * kx - 1e-9))] = 1
        for scale in [2.4, 1.8, 1.28, *np.arange(1.0, 4.0, 0.13)]:
            self.assertEqual(ff.on_screen(marked, scale)[0].max(), 0, scale)

    def test_the_manifest_row(self) -> None:
        part = next(p for p in json.loads((Path(__file__).resolve().parents[1] / "kit.json").read_text(encoding="utf-8"))["parts"] if p["id"] == ff.PART)
        self.assertEqual((part["status"], part["provenance"], part["size"]), ("master", "rule:follower_frame:" + ff.PART, list(ff.SIZE)))


if __name__ == "__main__":
    unittest.main()
