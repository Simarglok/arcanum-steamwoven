"""Tests of reading_picture.py (ARC-UI-5793) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import csv
import io
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image, ImageFont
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


class StepTests(unittest.TestCase):
    """Each step of the sheet leaves its mark: a sheet made without it fails here. The window is made small, so that a sheet takes no time."""
    BOX = (30, 20, 100, 70)

    def setUp(self):
        self.enterContext(mock.patch.object(rp, "UNITS", (160, 100)))
        self.bare = wood(size=(rp.WINDOW_X + 170, 100))
        self.original = picture_on(self.bare[:, rp.WINDOW_X:rp.WINDOW_X + 160].copy(), self.BOX, PAPER + np.random.default_rng(4).uniform(-1, 1, (50, 70, 1)))
        self.base = rp.resized(self.original, (640, 400), Image.BICUBIC)

    def made(self, base=None, original=None, enlarged=None, **steps):
        return rp.sheet_of(rp.Picture(1, "", None, **steps), self.base if base is None else base, self.original if original is None else original, self.bare, None, enlarged)

    def sheet(self, **steps):
        return self.made(**steps)[0]

    def striped(self):
        """The same picture at the art's size, with a stripe finer than the art's pixel: the correction leaves it, so it tells which base was taken."""
        return self.base + np.where(np.arange(640) % 2, -12.0, 12.0)[:, None]

    @staticmethod
    def stripe(image, x, y):
        return float(np.abs(np.diff(image[y * 4 - 4:y * 4 + 4, x * 4 - 4:x * 4 + 4, 0], axis=1)).mean())

    def test_a_base_of_another_tone_gets_the_originals(self):
        self.assertTrue(np.allclose(self.sheet(base=self.base * 0.8 + 10)[180, 260, :3], PAPER, atol=2))

    def test_the_shadow_is_in_the_sheet(self):
        image = self.sheet()
        self.assertAlmostEqual(image[50 * 4, 102 * 4, 3] / 255, 0.6, delta=0.08)
        self.assertLess(image[50 * 4, 103 * 4, :3].max(), 5)
        self.assertEqual(image[50 * 4, 25 * 4, 3], 0)

    def test_the_enlarged_art_is_the_base_at_the_edge_and_in_the_drift_boxes_only(self):
        image = self.sheet(enlarged=self.striped(), drift=((50, 35, 12, 12),))
        self.assertGreater(self.stripe(image, 56, 41), 15)
        self.assertGreater(self.stripe(image, 65, 23), 10)
        self.assertLess(self.stripe(image, 80, 45), 2)
        self.assertLess(self.stripe(self.sheet(enlarged=self.striped(), rim=0.0), 65, 24), 5)

    def test_a_straight_edged_picture_is_its_box(self):
        cover = self.sheet(box=(36, 26, 94, 64))[..., 3]
        self.assertTrue((cover[27 * 4:63 * 4, 37 * 4:93 * 4] == 255).all())
        self.assertLess(cover[45 * 4, 32 * 4], 255)

    def test_the_objects_own_black_side_belongs_to_it(self):
        original = self.original.copy()
        original[30:60, 100:130] = 1.0
        mask = np.zeros((100, 160), bool)
        mask[20:70, 30:104] = True
        with mock.patch.object(rp, "object_mask", return_value=mask):
            self.assertEqual(self.made(original=original)[1]["object_units"][2], 104)
            self.assertGreater(self.made(original=original, black=0.3)[1]["object_units"][2], 125)

    def test_the_outermost_ring_takes_the_colour_inside_it(self):
        def ring(sheet):
            return sheet[45 * 4, 30 * 4 + 1, :3].mean()
        original = self.original.copy()
        original[20:70, 30] = self.bare[20:70, rp.WINDOW_X + 30]                         # wood left in the rim
        base = rp.resized(original, (640, 400), Image.BICUBIC)
        mask = np.zeros((100, 160), bool)
        mask[20:70, 30:100] = True
        with mock.patch.object(rp, "object_mask", return_value=mask), mock.patch.object(rp, "matte", return_value=mask.astype(float)):
            cleaned = ring(self.sheet(base=base, original=original))
            with mock.patch.object(rp, "clean_edge", side_effect=lambda image, cover: image):
                self.assertGreater(cleaned, ring(self.sheet(base=base, original=original)) + 20)

    def test_a_crumb_beside_the_object_is_left_out(self):
        share = np.zeros((100, 160))
        share[20:70, 30:100] = 1
        share[84:90, 130:136] = 1
        with mock.patch.object(rp, "matte", return_value=share):
            self.assertEqual(self.sheet()[87 * 4, 133 * 4, 3], 0)

    def test_the_names_are_written(self):
        with mock.patch.object(rp, "written", side_effect=lambda base, names, face: base) as call:
            self.sheet(names=(rp.Name("A", 60, 45, 10, 10),))
        call.assert_called_once()


class NameTests(unittest.TestCase):
    """With Pillow's own face, so that no local file is needed."""

    def write(self, base, *names):
        with mock.patch.object(rp.ImageFont, "truetype", return_value=ImageFont.load_default(160)):
            return rp.written(base, names, Path("face"))

    def test_the_bases_ink_goes_and_the_name_comes(self):
        base = np.full((400, 800, 3), 180.0)
        base[134:138, 240:270] = 20                                                      # the pack's stroke in the name's box
        out = self.write(base, rp.Name("l            l", 50, 40, 10, 10)).mean(-1)
        self.assertGreater(out[130:142, 235:275].min(), 150)
        self.assertLess(out[120:160, 200:215].min(), 60)

    def test_a_spaced_name_stands_letter_by_letter_and_turned(self):
        base = np.full((400, 800, 3), 180.0)
        base[180:190, 240:250] = 20                                                      # a drawing between the letters stays
        flat = self.write(base, rp.Name("l l", 40, 50, 12, 12, ((40, 50), (80, 50))))
        dark = flat.mean(-1) < 100
        self.assertTrue(dark[160:200, 160:175].any() and dark[160:200, 320:335].any())
        self.assertFalse(dark[160:200, 190:240].any() or dark[160:200, 250:310].any())
        self.assertTrue((flat[182:188, 242:248] < 30).all())
        turned = self.write(np.full((400, 800, 3), 180.0), rp.Name("l", 100, 50, 12, 12, ((100, 50),), turn=90)).mean(-1) < 100
        rows, columns = np.nonzero(turned[:290])
        self.assertGreater(np.ptp(columns), 3 * np.ptp(rows))                              # an upright stroke lies down
        self.assertLessEqual(columns.max(), 402)                                         # to the left of its origin: it reads upward

    def test_a_place_for_every_letter(self):
        for picture in rp.PICTURES.values():
            for name in picture.names:
                if name.letters:
                    self.assertEqual(len(name.letters), len(name.text.replace(" ", "")))
        with self.assertRaises(ValueError):
            self.write(np.full((400, 800, 3), 180.0), rp.Name("ll", 40, 50, 12, 12, ((40, 50),)))


class InputTests(unittest.TestCase):
    def test_the_output_stays_in_the_local_folder(self):
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stderr(io.StringIO()) as said:
            self.assertEqual(rp.main(["build", "--local-root", f"{folder}/a", "--out", f"{folder}/b"]), 2)
            self.assertIn("must lie below the ignored", said.getvalue())
            self.assertFalse((Path(folder) / "b").exists())

    def test_another_face_is_refused(self):
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(rp.pk, "bare_plank", return_value=None):
            face = Path(folder) / rp.FACE[0]
            face.parent.mkdir(parents=True)
            face.write_bytes(b"another")
            with self.assertRaisesRegex(rp.PictureError, "not the pinned file"):
                rp.build(Path(folder), Path(folder), Path(folder) / "out")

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
