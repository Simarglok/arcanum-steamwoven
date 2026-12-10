"""ARC-UI-2928: tests of family_backdrop.py on synthetic arrays only (no original art). Run with `python3 -B tools/steamwoven_ui/family_backdrop.py self-test` (private venv of schematic.py)."""
import json
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import numpy as np  # noqa: E402

import family_backdrop as f  # noqa: E402


class FamilyBackdropTests(unittest.TestCase):
    def test_pieces_match_the_kit_manifest(self):
        kit = json.loads((Path(__file__).resolve().parent / "kit.json").read_text())
        sizes = {p["id"]: tuple(p["size"]) for p in kit["parts"] if p.get("size")}
        for ident, (_x, _y, width, height) in f.PIECES.items():
            self.assertEqual(sizes[ident], (width, height), ident)
            self.assertEqual(next(p for p in kit["parts"] if p["id"] == ident)["batch"], "BD-A")

    def test_build_kit_lists_the_same_pieces(self):
        sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
        from tools.steamwoven_ui import build_kit
        self.assertEqual(set(f.PIECES), set(build_kit.FAMILY_BACKDROPS))

    def test_the_two_halves_tile_the_zone(self):
        left, right = f.PIECES["backdrop.pdoll"], f.PIECES["backdrop.inventor"]
        self.assertEqual((left[0] + left[2], right[0], right[0] + right[2]), (right[0], f.LEFT, f.ZONE[0]))

    def test_covers_stay_inside_their_halves(self):
        for ident, limit in (("backdrop.barter_pd", f.LEFT), ("backdrop.loot_pd", f.LEFT), ("backdrop.pd_cover4inven", f.ZONE[0])):
            x0, _y0, width, _h = f.PIECES[ident]
            self.assertLessEqual(x0 + width, limit, ident)

    def test_a_cover_is_the_same_wood_as_the_piece_under_it(self):
        plane = np.random.default_rng(3).uniform(0, 255, (f.ZONE[1], f.ZONE[0], 3))
        x0, y0, width, height = f.PIECES["backdrop.barter_pd"]
        cover = f.crop_piece(plane, x0, y0, width, height)
        self.assertTrue((cover[:height - 1] == plane[y0:y0 + height - 1, x0:x0 + width]).all())

    def test_crop_past_the_plane_repeats_the_last_row(self):
        plane = np.arange(5 * 4 * 3, dtype=float).reshape(5, 4, 3)
        out = f.crop_piece(plane, 0, 3, 4, 4)
        self.assertEqual(out.shape, (4, 4, 3))
        self.assertTrue((out[2] == plane[4]).all() and (out[3] == plane[4]).all())

    def test_ring_shadow_falls_down_right_and_not_into_the_opening(self):
        factor = f.ring_shadow((600, 700))
        cx, cy = f.LENS_CENTRE
        self.assertAlmostEqual(float(factor[int(cy), int(cx)]), 1.0, places=6)
        below_right = factor[int(cy + f.LENS_RING + 6), int(cx + f.LENS_RING + 6) - 20]
        above_left = factor[int(cy - f.LENS_RING - 6), int(cx - f.LENS_RING - 6) + 20] if cy - f.LENS_RING - 6 >= 0 else 1.0
        self.assertLess(below_right, above_left + 1e-9)
        self.assertLessEqual(float(factor.min()), 1.0)
        self.assertGreaterEqual(float(factor.min()), 1.0 - f.SHADOW_STRENGTH - 1e-9)

    def test_ramp_edges_leans_to_the_strip_rows(self):
        strips = np.zeros((2160, 8, 3))
        strips[f.ss.SCREEN_ZONE[1]] = 200
        zone = np.full((1440, 8, 3), 100.0)
        out = f.ramp_edges(zone, strips)
        self.assertEqual(out[0, 0, 0], 100 * (1 - f.EDGE_RAMP[0]))
        self.assertEqual(out[-1, 0, 0], 100 * (1 - f.EDGE_RAMP[0]) + 200 * f.EDGE_RAMP[0])
        self.assertEqual(out[len(f.EDGE_RAMP), 0, 0], 100.0)

    def test_a_wood_that_is_not_two_to_one_is_refused(self):
        from PIL import Image
        with self.assertRaises(f.FamilyError):
            f.plane_of(Image.new("RGB", (100, 100)), {"L_mean": 20.0, "L_std": 5.0, "a_mean": 5.0, "b_mean": 7.0}, np.zeros((2160, 2880, 3)))


if __name__ == "__main__":
    unittest.main()
