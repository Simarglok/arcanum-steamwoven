"""Tests of reading_picture.py (ARC-UI-5793) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import csv
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_kit  # noqa: E402
import census  # noqa: E402
import reading_picture as rp  # noqa: E402

SIZE = (120, 80)                                 # units of the synthetic pictures
BIG = (SIZE[0] * rp.PACK_K, SIZE[1] * rp.PACK_K)
PAPER = np.array([200.0, 185.0, 150.0])


def wood(seed: int = 1, size: tuple[int, int] = SIZE) -> np.ndarray:
    grain = ndi.gaussian_filter(np.random.default_rng(seed).normal(size=(size[1], size[0])), (0.7, 5))
    return np.clip(np.array([64.0, 46.0, 35.0]) * (1 + 0.3 * grain / grain.std())[..., None], 5, 255)


def picture_on(plank: np.ndarray, box=(30, 20, 80, 60), colour=PAPER) -> np.ndarray:
    """A paper with the shadow the original paints: right and down of it, 40 % of the light left."""
    x0, y0, x1, y1 = box
    dark = np.zeros(plank.shape[:2])
    dark[y0 + 5:y1 + 5, x0 + 5:x1 + 5] = 0.6
    out = plank * (1 - ndi.gaussian_filter(dark, 1.5))[..., None]
    out[y0:y1, x0:x1] = colour
    return out


class CorrectionTests(unittest.TestCase):
    def test_the_base_becomes_the_original_at_the_originals_size(self):
        original = ndi.gaussian_filter(np.random.default_rng(2).uniform(20, 230, (SIZE[1], SIZE[0], 3)), (1.5, 1.5, 0))
        out = rp.corrected(np.full((BIG[1], BIG[0], 3), 90.0), original, noise=0)
        self.assertLess(np.abs(rp.resized(out, SIZE, Image.BOX) - original).mean(), 1.5)

    def test_a_lone_pixels_dither_is_left_to_the_base(self):
        original = np.full((SIZE[1], SIZE[0], 3), 120.0)
        original[40, 60] += rp.NOISE
        out = rp.corrected(np.full((BIG[1], BIG[0], 3), 120.0), original)
        self.assertLess(np.abs(out - 120).max(), rp.NOISE / 2)


class ObjectTests(unittest.TestCase):
    def test_the_paper_is_the_object_and_its_shadow_is_not(self):
        plank = wood()
        mask = rp.object_mask(picture_on(plank), plank)
        wanted = np.zeros(mask.shape, bool)
        wanted[20:60, 30:80] = True
        self.assertLess((mask != wanted).sum(), 180)                                      # less than one pixel all round

    def test_a_dark_object_no_lighter_than_the_wood_is_found(self):
        plank = wood()
        rough = np.random.default_rng(3).uniform(0, 75, (40, 50, 1)) * np.array([1.0, 1.0, 1.0])
        mask = rp.object_mask(picture_on(plank, colour=rough), plank)
        self.assertGreater(mask[23:57, 33:77].mean(), 0.97)
        self.assertLess(mask[:, :25].sum() + mask[:12].sum(), 1)

    def test_a_bare_plank_is_refused(self):
        plank = wood()
        with self.assertRaises(rp.PictureError):
            rp.object_mask(plank.copy(), plank)

    def test_the_shadow_has_the_originals_place_and_depth(self):
        plank = wood()
        mask = np.zeros((SIZE[1], SIZE[0]), bool)
        mask[20:60, 30:80] = True
        dark = rp.shade_field(picture_on(plank), plank, mask, BIG)
        self.assertAlmostEqual(float(dark[45 * 4, 82 * 4 + 2]), 0.6, delta=0.08)              # right of the paper
        self.assertEqual(float(dark[45 * 4, 20 * 4]), 0)                                      # none at its left
        self.assertEqual(float(dark[8 * 4, 50 * 4]), 0)                                      # none above it

    def test_the_rim_keeps_a_half_covered_pixel(self):
        plank = wood()
        original = picture_on(plank)
        original[20:60, 80] = 0.5 * PAPER + 0.5 * plank[20:60, 80] * 0.4
        mask = np.zeros((SIZE[1], SIZE[0]), bool)
        mask[20:60, 30:80] = True
        share = rp.matte(original, plank, mask)
        self.assertTrue(0.25 < share[40, 80] < 0.75)
        self.assertEqual(share[40, 50], 1)
        self.assertLess(share[40, 83], 0.2)


class SheetTests(unittest.TestCase):
    def test_a_sheet_is_whole_inside_and_clear_away_from_the_object(self):
        bare = wood(size=(800, 400))
        original = picture_on(bare[:, rp.WINDOW_X:].copy(), (100, 60, 400, 300))
        base = rp.resized(original, (rp.UNITS[0] * 4, rp.UNITS[1] * 4), Image.BICUBIC)
        image, record = rp.sheet_of(rp.Picture(1, "", None), base, original, bare, None)
        self.assertEqual(image[720, 1000, 3], 255)
        self.assertEqual(image[720, 100, 3], 0)
        self.assertTrue(np.allclose(image[720, 1000, :3], PAPER, atol=2))
        for got, wanted in zip(record["object_units"], (100, 60, 400, 300)):
            self.assertLessEqual(abs(got - wanted), 1)
        desk = np.broadcast_to(rp.resized(bare[:, rp.WINDOW_X:], (rp.UNITS[0] * 4, rp.UNITS[1] * 4), Image.BICUBIC), base.shape)
        laid = image[..., :3] * image[..., 3:] / 255 + desk * (1 - image[..., 3:] / 255)
        self.assertLess(np.abs(rp.resized(laid, rp.UNITS, Image.BOX) - original).mean(), 3)

    def test_the_lower_stretch_of_the_plank_and_the_strips_shade(self):
        bare = wood(size=(800, 400))
        got = rp.wood_of(rp.Picture(1, "", None, strip_shade=True, lower_wood=True), bare)
        self.assertTrue(np.allclose(got[350, :-1], bare[350 - 188, rp.WINDOW_X + 1:]))
        self.assertTrue(np.allclose(got[100], bare[100, rp.WINDOW_X:rp.WINDOW_X + rp.UNITS[0]]))
        self.assertTrue(np.allclose(got[5], bare[5, rp.WINDOW_X:rp.WINDOW_X + rp.UNITS[0]] * 0.62))


class InputTests(unittest.TestCase):
    def test_a_file_that_is_not_the_pinned_one_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "a.png"
            Image.new("RGB", (4, 4)).save(path)
            with self.assertRaises(rp.PictureError):
                rp.loaded(path, (4, 4), "0" * 64)
            with self.assertRaises(rp.PictureError):
                rp.loaded(path, (5, 4))
            with self.assertRaises(rp.PictureError):
                rp.loaded(Path(folder) / "b.png", (4, 4))

    def test_the_kit_and_the_census_hold_the_same_pictures(self):
        self.assertEqual(set(rp.PICTURES), build_kit.READING_PICTURES)
        self.assertTrue(all(p.pack or p.art in rp.ENLARGED for p in rp.PICTURES.values()))
        with open(census.CENSUS_TSV, newline="", encoding="utf-8") as handle:
            rows = {row["art_id"]: row for row in csv.DictReader(handle, delimiter="\t")}
        for picture in rp.PICTURES.values():
            self.assertNotEqual(rows[str(picture.art)]["status"], "unused")
        for art in ("627", "687", "749"):
            self.assertEqual(rows[art]["status"], "unused")


if __name__ == "__main__":
    unittest.main()
