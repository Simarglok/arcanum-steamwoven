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

    def test_the_plane_is_the_shaded_plank_and_keeps_its_light_to_the_last_row(self):
        plank = np.full((1440, 16, 3), 100.0)
        out, numbers = f.plank_plane(plank, np.full((2160, 16, 3), 50.0))
        self.assertEqual((out[0, 0, 0], out[30, 0, 0], out[700, 0, 0], out[-1, 0, 0]), (62, 62, 100, 100))
        self.assertEqual(set(numbers["seams"]), {f"y={row}" for row in f.ss.SCREEN_ZONE})

    def test_no_pixel_of_the_plane_comes_from_the_strips(self):
        """ARC-UI-6101: the strips are today's masters; a new one may change the seam ratios, never the background."""
        plank = np.random.default_rng(1).uniform(40, 160, (1440, 16, 3))
        (dark, dark_numbers), (light, light_numbers) = (f.plank_plane(plank, np.full((2160, 16, 3), level)) for level in (10.0, 240.0))
        np.testing.assert_array_equal(dark, light)
        self.assertNotEqual(dark_numbers, light_numbers)

    def test_every_piece_has_an_art_and_meets_only_pieces(self):
        self.assertEqual(set(f.ARTS), set(f.PIECES))
        for ident, edges in f.MEETS.items():
            self.assertTrue({ident, *(other for _edge, other in edges)} <= set(f.PIECES), ident)

    def test_a_piece_has_its_own_tone_and_leads_over_to_its_neighbours(self):
        tones = {ident: np.full((2, 3), float(i)) for i, ident in enumerate(f.PIECES)}
        left, cover = f.tone_field("backdrop.pdoll", tones)[..., 0, 0], f.tone_field("backdrop.loot_pd", tones)[..., 0, 0]
        own = tones["backdrop.pdoll"][0, 0]
        self.assertEqual((left[700, 0], left[700, -1 - f.LEAD], left[700, -1]), (own, own, tones["backdrop.inventor"][0, 0]))
        self.assertEqual((cover[0, 300], cover[f.LEAD, 300]), (tones["backdrop.loot"][0, 0], tones["backdrop.loot_pd"][0, 0]))
        self.assertLess(np.abs(np.diff(left[700])).max(), 0.05, "no step on the way")
        self.assertEqual(np.ptp(f.tone_field("backdrop.inventor", tones)), 0)


if __name__ == "__main__":
    unittest.main()
