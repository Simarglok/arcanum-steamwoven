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
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_kit  # noqa: E402
import census  # noqa: E402
import reading_picture as rp  # noqa: E402

SIZE = (120, 80)                                 # units of the synthetic pictures
BIG = (SIZE[0] * 4, SIZE[1] * 4)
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

    def test_the_lower_stretch_of_the_plank_and_the_strips_shade(self):
        bare = wood(size=(800, 400))
        got = rp.wood_of(rp.Picture(1, "", "", strip_shade=True, lower_wood=True), bare)
        self.assertTrue(np.allclose(got[350, :-1], bare[350 - 188, rp.WINDOW_X + 1:]))
        self.assertTrue(np.allclose(got[100], bare[100, rp.WINDOW_X:rp.WINDOW_X + rp.UNITS[0]]))
        self.assertTrue(np.allclose(got[5], bare[5, rp.WINDOW_X:rp.WINDOW_X + rp.UNITS[0]] * 0.62))


class SheetTests(unittest.TestCase):
    """A right sheet has no fault, and each wrong one has the fault it was given."""

    @classmethod
    def setUpClass(cls):
        cls.bare = wood(size=(800, 400))
        x0, y0, x1, y1 = cls.box = (100, 60, 400, 300)
        picture = np.clip(PAPER + 25 * ndi.gaussian_filter(np.random.default_rng(5).normal(size=(y1 - y0, x1 - x0, 1)), (4, 4, 0)) * 14, 0, 255)
        cls.original = picture_on(cls.bare[:, rp.WINDOW_X:rp.WINDOW_X + rp.UNITS[0]].copy(), cls.box, picture)
        dark = np.zeros((400, 668))
        dark[y0 + 5:y1 + 5, x0 + 5:x1 + 5] = 0.6
        alpha = ndi.gaussian_filter(dark, 1.5)
        alpha[y0:y1, x0:x1] = 1
        colour = np.zeros((400, 668, 3))
        colour[y0:y1, x0:x1] = picture
        cls.sheet = rp.resized(np.dstack([colour, alpha * 255]), rp.SHEET_PX, Image.NEAREST)
        cls.picture = rp.Picture(1, "", "")

    def found(self, sheet):
        return [fault.split()[0] for fault in rp.faults(rp.measured(self.picture, sheet, self.original, self.bare))]

    def test_a_right_sheet_has_no_fault(self):
        self.assertEqual(self.found(self.sheet), [])

    def test_a_hole_in_the_object(self):
        sheet = self.sheet.copy()
        sheet[600:760, 600:900, 3] = 100
        self.assertIn("cover", self.found(sheet))

    def test_another_colour(self):
        sheet = self.sheet.copy()
        sheet[..., 0] *= 0.9
        self.assertEqual(self.found(sheet), ["colour"])

    def test_another_drawing(self):
        sheet = self.sheet.copy()
        x0, y0, x1, y1 = (round(v * 3.6) for v in self.box)
        sheet[y0:y1, x0:x1, :3] = sheet[y0:y1, x0:x1, :3][::-1]
        self.assertIn("drawing", self.found(sheet))

    def test_a_missing_shadow(self):
        sheet = self.sheet.copy()
        sheet[..., 3] = np.where(sheet[..., 3] < 250, 0, sheet[..., 3])
        with mock.patch.dict(rp.LIMITS, {"shadow": (None, 0.0015)}):                       # the small shadow of this picture weighs little in the whole
            self.assertEqual(self.found(self.sheet), [])
            self.assertEqual(self.found(sheet), ["shadow"])

    def test_dirt_on_the_clear_desk(self):
        sheet = self.sheet.copy()
        sheet[100:400, 1700:2200, 3] = 60
        self.assertIn("clear", self.found(sheet))

    def test_a_straight_edged_picture_is_its_box(self):
        mask = rp.place_of(rp.Picture(1, "", "", box=(13, 0, 668, 400)), self.original, self.original)
        self.assertTrue(mask[:, 13:].all())
        self.assertFalse(mask[:, :13].any())

    def test_the_objects_own_black_side_belongs_to_it(self):
        original = self.original.copy()
        original[100:200, 400:460] = 1.0
        base = np.zeros((400, 668), bool)
        base[60:300, 100:404] = True
        plank = self.bare[:, rp.WINDOW_X:rp.WINDOW_X + rp.UNITS[0]]
        with mock.patch.object(rp, "object_mask", return_value=base):
            self.assertFalse(rp.place_of(self.picture, original, plank)[150, 440])
            self.assertTrue(rp.place_of(rp.Picture(1, "", "", black=0.3), original, plank)[150, 440])


class InputTests(unittest.TestCase):
    def checked(self, digest: str, file: bytes | None):
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(rp.pk, "bare_plank", return_value=np.ones((400, 800, 3))), \
                mock.patch.object(rp, "PICTURES", {"sheet.x": rp.Picture(1, "1-x", digest), "sheet.y": rp.Picture(2, "2-y", digest)}):
            root = Path(folder)
            (root / "census/frames/1-x").mkdir(parents=True)
            Image.new("RGB", rp.UNITS).save(root / "census/frames/1-x/f0.png")
            (root / "masters").mkdir()
            if file is not None:
                (root / "masters/sheet.x.png").write_bytes(file)
            with contextlib.redirect_stdout(io.StringIO()) as said:
                code = rp.main(["check", "--local-root", folder, "--only", "1"])
            self.assertNotIn("sheet.y", said.getvalue())
            return code, said.getvalue()

    def test_a_sheet_that_is_missing_or_not_the_accepted_file_fails(self):
        for digest, file, words in (("0" * 64, None, "not found"), ("0" * 64, b"another", "not the pinned file"), ("", b"another", "accepted no master")):
            code, said = self.checked(digest, file)
            self.assertEqual(code, 1)
            self.assertIn(words, said)
            self.assertIn("READING PICTURES FAIL: sheet.x", said)

    def test_a_picture_that_is_not_there_is_refused(self):
        with contextlib.redirect_stderr(io.StringIO()) as said:
            self.assertEqual(rp.main(["check", "--only", "627"]), 2)
        self.assertIn("627", said.getvalue())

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
        with open(census.CENSUS_TSV, newline="", encoding="utf-8") as handle:
            rows = {row["art_id"]: row for row in csv.DictReader(handle, delimiter="\t")}
        for picture in rp.PICTURES.values():
            self.assertNotEqual(rows[str(picture.art)]["status"], "unused")
        for art in ("627", "687", "749"):
            self.assertEqual(rows[art]["status"], "unused")


if __name__ == "__main__":
    unittest.main()
