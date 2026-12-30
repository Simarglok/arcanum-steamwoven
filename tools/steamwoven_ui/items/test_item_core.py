"""ARC-UI-6177: the pixel rules of the item pictures on synthetic items (`item_study.py`); no game data."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
import numpy as np  # noqa: E402
from PIL import Image  # noqa: E402

from tools.steamwoven_ui.items import item_core as core, item_study as study  # noqa: E402

CANVAS = core.GRID_CANVAS


def one(shape="flask", texture=True, size=(28, 28), key="green", **how):
    """The master of one synthetic item in a sheet of four cells, its report and its original."""
    drawing = study.truth(shape, size)
    original = study.original(drawing)
    places = core.place([size], (2, 2), CANVAS)
    drawn = drawing if texture else study.truth(shape, size, texture=False)
    alone = core.cut_apart(study.generated([drawn], places, CANVAS, key, **how), places, CANVAS)
    master, report = core.make_master(alone[0], places[0], original, CANVAS, key)
    return master, report, original


class Layout(unittest.TestCase):
    """AC3: which items may share a picture."""

    def test_the_size_from_which_items_share(self):
        self.assertEqual(core.grid_for((26, 23)), (3, 2))
        self.assertEqual(core.grid_for((56, 56)), (3, 2))
        self.assertIsNone(core.grid_for((57, 20)))
        self.assertIsNone(core.grid_for((20, 57)))

    def test_places_are_whole_pixels_inside_their_cells(self):
        for at in core.place([(56, 56), (9, 40), (33, 7), (26, 23), (50, 31), (21, 32)], (3, 2), CANVAS):
            (cx, cy, cw, ch), (x, y, w, h) = at["cell"], at["box"]
            self.assertGreaterEqual(at["scale"], core.GRID_MIN_SCALE)
            self.assertGreaterEqual(min(x - cx, cx + cw - x - w, y - cy, cy + ch - y - h), 0.09 * min(cw, ch))

    def test_the_ground_follows_the_item(self):
        picture = np.zeros((8, 8, 4))
        picture[..., 3] = 255
        for colour, key in (((150, 90, 50), "green"), ((40, 160, 60), "magenta"), ((90, 90, 90), "green"), ((160, 60, 170), "green")):
            picture[..., :3] = colour
            self.assertEqual(core.choose_ground(picture)[0], key, colour)

    def test_the_sheet_holds_the_original_by_whole_pixels(self):
        original = study.original(study.truth("ring", (20, 20)))
        places = core.place([(20, 20)], (3, 2), CANVAS)
        sheet = np.asarray(core.compose_sheet([original], places, "magenta", CANVAS))
        x, y, w, _ = places[0]["box"]
        scale = places[0]["scale"]
        inside = sheet[y:y + w, x:x + w][scale // 2::scale, scale // 2::scale]
        solid = original[..., 3] > 127
        np.testing.assert_array_equal(inside[solid], original[solid][:, :3])
        self.assertTrue((inside[~solid] == core.KEYS["magenta"]).all())


class Master(unittest.TestCase):
    """AC2: cut, fit, colour and the checks."""

    def test_a_shifted_and_larger_drawing_is_laid_back(self):
        for shape, key in (("flask", "green"), ("gear", "green"), ("ring", "magenta")):
            master, report, original = one(shape, key=key, shift=0.06, scale=0.04)
            self.assertEqual(report["failures"], [], shape)
            self.assertEqual(master.shape[:2], (28 * core.K, 28 * core.K))
            self.assertGreater(report["overlap"], 0.88)
            self.assertLessEqual(report["outline_p95"], 1.0)
            self.assertGreater(np.abs(report["fit"]["drawn_off"]).max(), 1.0)
            soft = (master[..., 3] > 0) & (master[..., 3] < 255)
            self.assertTrue(soft.any())
            self.assertTrue((core.lean(master[master[..., 3] > 0][:, :3], core.KEYS[key]) < 40).all())

    def test_a_point_a_little_over_the_frame_is_drawn_in_and_the_rest_stays(self):
        cut = np.zeros((420, 100, 4))
        cut[20:390, 30:70] = (120, 120, 120, 255)             # at 10 px a unit: 3..7 by 2..39 units
        cut[200:210, 30:70] = (250, 250, 250, 255)            # a mark at 20..21
        params, size = (1.0, 1.0, 0.0, -2.0), (10, 36)          # 0 to 37: over at both ends
        over = core.seat(cut, 10, params, size)
        self.assertEqual(over[0], (0.0, 0.0))
        self.assertAlmostEqual(over[1][0], core.SEAT_EDGE)
        self.assertAlmostEqual(over[1][1], 1 + core.SEAT_EDGE)
        plain, lost = core.warp(cut, 10, params, size)
        whole, _ = core.warp(cut, 10, params, size, over)
        self.assertGreater(plain[-1, 20, 3], 250)
        self.assertLess(whole[-1, 20, 3], 128)
        self.assertGreater(whole[-3, 20, 3], 250)
        np.testing.assert_allclose(whole[60:84], plain[60:84])   # the middle, with the mark, is where the fit put it
        self.assertGreater(plain[74, 20, 0], 200)
        self.assertGreater(lost, 0.02)
        self.assertAlmostEqual(core._drawn_in_share(cut, 10, params, size, over), lost, places=2)   # nothing of it is lost

    def test_a_drawing_far_over_the_frame_stays_cut(self):
        cut = np.zeros((420, 100, 4))
        cut[20:390, 30:70] = (120, 120, 120, 255)
        self.assertEqual(core.seat(cut, 10, (1.0, 1.0, 0.0, 0.0), (10, 30))[1], (0.0, 0.0))

    def test_a_smooth_drawing_fails(self):
        self.assertTrue(any(f.startswith("smooth") for f in one(texture=False)[1]["failures"]))

    def test_a_dark_outline_fails_although_the_original_has_one(self):
        report = one(outline=True)[1]
        self.assertLess(report["rim_original"], core.LIMITS["rim"])
        self.assertTrue(any("dark line" in f for f in report["failures"]))

    def test_another_shape_fails(self):
        drawing, other = study.truth("flask", (28, 28)), study.original(study.truth("gear", (28, 28)))
        report = core.check(core.boxed(drawing, study.FINE // core.K), other)
        self.assertTrue(any("shape" in f for f in report["gates"]))

    def test_the_colour_goes_to_the_original_and_the_detail_stays(self):
        drawing = study.truth("gear", (28, 28))
        original = study.original(drawing)
        master = core.boxed(drawing, study.FINE // core.K)
        wrong = master.copy()
        wrong[..., :3] = np.clip(master[..., :3] + (25, -15, 20), 0, 255)
        right, report = core.match_colour(wrong, original)
        self.assertGreater(core.colour_distance(wrong, original), 2 * core.colour_distance(right, original))
        self.assertAlmostEqual(core.detail(right) / core.detail(master), 1, delta=0.1)
        self.assertLess(report["capped_share"], 0.1)

    def test_an_item_of_the_ground_s_colour_keeps_it(self):
        original = np.full((28, 28, 4), 255.0)
        original[..., :3] = (120, 90, 60)
        original[8:20, 8:20, :3] = (91, 29, 99)                                  # the violet ornament of a plate
        places = core.place([(28, 28)], (2, 2), CANVAS)
        sheet = core.compose_sheet([original], places, "magenta", CANVAS)
        self.assertGreater(core.key_tint(original, "magenta"), core.KEY_CLASH)
        master, report = core.make_master(core.cut_apart(sheet, places, CANVAS)[0], places[0], original, CANVAS, "magenta")
        self.assertEqual(report["cast"], 0)
        np.testing.assert_allclose(master[52:60, 52:60, :3].mean((0, 1)), (91, 29, 99), atol=8)

    def test_a_cast_of_the_ground_goes_and_the_edge_stays(self):
        a = np.zeros((60, 60, 3), np.uint8)
        a[...] = (0, 255, 0)
        a[10:50, 10:50] = (40, 70, 55)
        clean, share = core.without_cast(Image.fromarray(a), "green")
        clean = np.asarray(clean)
        self.assertLessEqual(core.lean(clean[30, 30].astype(float), core.KEYS["green"]), core.fit.KEY_TINT_MAX)
        self.assertEqual(clean[10, 30].tolist(), [40, 70, 55])
        self.assertEqual(clean[0, 0].tolist(), [0, 255, 0])
        self.assertGreater(share, 0.9)

    def test_a_fringe_of_either_ground_goes(self):
        for edge in ((90, 130, 90), (130, 90, 130)):
            a = np.zeros((40, 40, 4))
            a[5:35, 5:35] = (*edge, 255)
            a[7:33, 7:33] = (100, 100, 100, 255)
            out = core.without_fringe(a)
            self.assertTrue(all(core.lean(out[5, 20, :3], key) <= 0 for key in core.KEYS.values()))
            self.assertEqual(out[20, 20].tolist(), [100, 100, 100, 255])

    def test_the_brightest_places_are_lifted_and_nothing_else(self):
        original = np.zeros((20, 20, 4))
        original[..., :] = (90, 90, 90, 255)
        original[8:12, 8:12, :3] = 240
        drawing = core.enlarged(original, core.K)
        drawing[..., :3] = np.where(drawing[..., :3] > 90, 90 + (drawing[..., :3] - 90) * 0.5, drawing[..., :3])
        out = core.lift_lights(drawing, original)
        self.assertGreater(out[40, 40, 0], drawing[40, 40, 0] + 30)
        self.assertAlmostEqual(out[12, 12, 0], drawing[12, 12, 0], delta=0.5)

    def test_mail_keeps_its_black_holes_and_takes_the_light(self):
        original = np.zeros((40, 40, 4))
        original[..., :] = (90, 90, 90, 255)
        original[:, 20:, :3] = 30
        original[::2, :, :3] *= 0.2
        rings = np.zeros((160, 160, 4))
        rings[..., 3] = 255
        rings[::4, :, :3] = rings[1::4, :, :3] = (100, 100, 130)
        out, _ = core.match_mail(rings, original)
        self.assertLess(out[82, 40, :3].max(), 5)
        self.assertGreater(out[80, 40, 0], 2 * out[80, 140, 0])
        self.assertLess(abs(out[80, 40, 0] - out[80, 40, 2]), 2)

    def test_glints_of_mail_reach_the_original_and_holes_stay_black(self):
        rng = np.random.default_rng(5)
        light = np.where(rng.random((24, 24)) < 0.2, 180.0, 20.0)
        original = np.full((24, 24, 4), 255.0)
        original[..., :3] = light[..., None]
        dull = np.where(light > 100, 120.0, 22.0).repeat(core.K, 0).repeat(core.K, 1)
        dull[::4] = 0                                                           # the holes
        master = np.full((*dull.shape, 4), 255.0)
        master[..., :3] = dull[..., None]
        out = core.raise_glints(master, original)
        top = lambda a: np.percentile(core.boxed(a, core.K)[..., 0], 95)
        gain = (top(out) - top(master)) / (180 - top(master))
        self.assertGreater(gain, 0.25)                                          # under `MAIL_GAIN`: a glint of one lone pixel shares its gain with its dark neighbours
        self.assertLess(gain, 0.9)
        self.assertEqual(out[::4, :, :3].max(), 0)
        self.assertTrue((out[..., :3] >= master[..., :3]).all())

    def test_glints_leave_a_strap_in_the_mail_alone(self):
        rng = np.random.default_rng(6)
        original = np.full((24, 24, 4), 255.0)
        original[..., :3] = np.where(rng.random((24, 24)) < 0.2, 180.0, 20.0)[..., None]
        original[:, 12, :3] = (170, 130, 60)
        master = (original * np.array([0.6, 0.6, 0.6, 1])).repeat(core.K, 0).repeat(core.K, 1)
        out = core.raise_glints(master, original)
        np.testing.assert_array_equal(out[:, 48:52], master[:, 48:52])
        self.assertGreater(out[..., 0].sum(), master[..., 0].sum())

    def test_glints_leave_cloth_alone(self):
        original = np.zeros((24, 24, 4))
        original[...] = (40, 90, 200, 255)
        master = original.repeat(core.K, 0).repeat(core.K, 1) * np.array([0.7, 0.7, 0.7, 1])
        np.testing.assert_array_equal(core.raise_glints(master, original), master)

    def test_specks_in_mail_close_and_an_opening_stays(self):
        a = np.full((60, 60, 4), 255.0)
        a[10:14, 10:14] = a[30:45, 30:45] = a[0:3, 20:23] = 0
        drawn = np.full((15, 15, 4), 255.0)
        out = core.without_holes(a, drawn)
        self.assertEqual((out[12, 12, 3], out[37, 37, 3], out[1, 21, 3]), (255, 0, 0))
        self.assertLess(out[12, 12, 0], 20)
        drawn[2:4, 2:4, 3] = 0
        self.assertEqual(core.without_holes(a, drawn)[12, 12, 3], 0)                   # an open net stays open

    def test_a_smooth_plate_beside_mail_is_no_mail(self):
        original = np.zeros((30, 30, 4))
        original[..., :] = (100, 100, 100, 255)
        original[::2, :12, :3] = 20
        plate = np.full((120, 120, 4), 255.0)
        plate[..., :3] = 100
        plate[::4, :, :3] = 80
        out, _ = core.match_mail(plate, original)
        step = lambda a: a[60:64, 100, 0].max() - a[60:64, 100, 0].min()
        self.assertAlmostEqual(step(out), step(plate), delta=1)

    def test_no_tint_the_original_does_not_show(self):
        original = np.zeros((20, 20, 4))
        original[..., :] = (200, 190, 170, 255)
        original[:, 14:, :3] = (60, 160, 60)
        master = core.enlarged(original, core.K)
        master[40, 20, :3] = (170, 200, 180)
        out = core.without_new_tints(master, original)
        self.assertLessEqual(core.lean(out[40, 20, :3], core.KEYS["green"]), core.TINT_FREE)
        self.assertEqual(out[40, 70, :3].tolist(), master[40, 70, :3].tolist())

    def test_silver_has_no_trace_of_gold(self):
        gold = np.zeros((20, 20, 4))
        gold[2:18, 2:18] = (180, 140, 60, 255)
        silver = gold.copy()
        silver[2:18, 2:18, :3] = 150
        master = core.enlarged(gold, core.K)
        master[30:40, 30:40, :3] += (20, 0, -20)
        made = core.recolour(master, gold, silver)[20:60, 20:60, :3]
        self.assertLess((made.max(-1) - made.min(-1)).max(), 0.01)

    def test_signs_of_one_palette_stay_strokes(self):
        base = np.zeros((20, 12, 4))
        base[1:19, 1:11] = (80, 80, 85, 255)
        variant = base.copy()
        variant[5:12, 5, :3] = (90, 0, 0)
        made = core.recolour(core.enlarged(base, core.K), base, variant)
        self.assertLess(made[8 * core.K + 2, 5 * core.K + 2, 1], 20)
        self.assertGreater(made[8 * core.K + 2, 8 * core.K + 2, 1], 75)
        slip = variant.copy()
        slip[15, 7, :3] = (47, 137, 40)
        slip[8, 5, :3] = (47, 137, 40)
        for other in ((), (variant,)):
            made = core.recolour(core.enlarged(base, core.K), base, slip, other)
            self.assertLessEqual(core.lean(made[..., :3], core.KEYS["green"]).max(), 1)
        lone = base.copy()
        lone[8, 5, :3] = (47, 137, 40)
        red = base.copy()
        red[8, 5, :3] = (90, 0, 0)
        core.recolour(core.enlarged(base, core.K), base, lone, (red,))                 # its only sign is a slip here: no error
        line = base.copy()
        line[4:16, 5, :3] = (0, 111, 56)
        self.assertFalse(core.stray_green(base, line).any())
        whole = base.copy()
        whole[1:19, 1:11, :3] = (150, 60, 40)
        self.assertFalse(core.hidden_signs(base, whole[..., :3] - base[..., :3], base[..., 3] > 127).any())

    def test_pinholes_are_no_outline(self):
        solid = np.ones((20, 20), bool)
        solid[10, 10] = False
        self.assertLess(core.outline_distance(np.full((80, 80), 255.0), solid), 0.3)
        solid[5:9, 5:9] = False
        self.assertGreater(core.outline_distance(np.full((80, 80), 255.0), solid), 1)

    def test_an_open_corner_of_the_frame_is_no_pinhole(self):
        solid = np.ones((12, 10), bool)
        solid[0, :3] = solid[1, :2] = solid[2, 0] = False           # six units beside a round shoulder
        solid[7, 5] = False                                         # a pinhole inside
        closed = core.without_pinholes(solid, 1)
        self.assertFalse(closed[0, :2].any())
        self.assertTrue(closed[7, 5])
        self.assertEqual(core.outline_distance(np.where(solid.repeat(core.K, 0).repeat(core.K, 1), 255.0, 0.0), solid), 0.0)


class CutApart(unittest.TestCase):
    """AC3: several items in one picture."""

    def setUp(self):
        self.sizes = [(28, 28)] * 6
        self.places = core.place(self.sizes, (3, 2), CANVAS)
        self.drawings = [study.truth(study.SHAPES[n % 4], (28, 28), texture=False) for n in range(4)]
        self.drawings += self.drawings[:2]

    def test_each_cell_gives_its_own_item(self):
        alone = core.cut_apart(study.generated(self.drawings, self.places, CANVAS, shift=0.06), self.places, CANVAS)
        self.assertEqual(len(alone), 6)
        for picture, at in zip(alone, self.places):
            art = np.linalg.norm(np.asarray(picture, float) - core.KEYS["green"], axis=-1) > 60
            rows, cols = np.flatnonzero(art.any(1)), np.flatnonzero(art.any(0))
            x, y, w, h = at["cell"]
            self.assertTrue(x <= cols[0] and cols[-1] < x + w and y <= rows[0] and rows[-1] < y + h)

    def test_touching_items_an_empty_cell_and_another_aspect_are_refused(self):
        sheet = study.generated(self.drawings, self.places, CANVAS)
        joined = np.array(sheet)
        joined[260:290, 200:760] = (90, 60, 30)
        with self.assertRaisesRegex(core.ItemPictureError, "touch|empty"):
            core.cut_apart(Image.fromarray(joined), self.places, CANVAS)
        empty = np.array(sheet)
        x, y, w, h = self.places[4]["cell"]
        empty[y:y + h, x:x + w] = core.KEYS["green"]
        with self.assertRaisesRegex(core.ItemPictureError, "cell 5 .* empty"):
            core.cut_apart(Image.fromarray(empty), self.places, CANVAS)
        with self.assertRaisesRegex(core.ItemPictureError, "not the asked"):
            core.cut_apart(sheet.resize((1000, 1000)), self.places, CANVAS)


class Variants(unittest.TestCase):
    """AC4: palettes and sizes from one master."""

    @classmethod
    def setUpClass(cls):
        cls.drawing = study.truth("flask", (28, 28))
        cls.original = study.original(cls.drawing)
        cls.master = core.boxed(cls.drawing, study.FINE // core.K)

    def blue(self, picture):
        """The red liquid blue, the brown neck as it was."""
        red = picture[..., 0] > 2.2 * picture[..., 2]
        red &= picture[..., 1] < 0.5 * picture[..., 0]
        out = picture.copy()
        out[red, 0], out[red, 2] = picture[red, 2], picture[red, 0]
        return out

    def test_a_palette_changes_only_its_own_parts(self):
        variant = self.blue(self.original)
        made = core.recolour(self.master, self.original, variant)
        report = core.check_recolour(made, variant, self.master, self.original)
        self.assertEqual(report["failures"], [])
        np.testing.assert_array_equal(made[..., 3], self.master[..., 3])
        belly, neck = made[70, 56], made[6, 56]
        self.assertGreater(belly[2], 2 * belly[0])
        np.testing.assert_allclose(neck[:3], self.master[6, 56, :3], atol=6)
        self.assertNotEqual(core.check_recolour(self.master, variant, self.master, self.original)["failures"], [])
        with self.assertRaises(core.ItemPictureError):
            core.recolour(self.master, self.original, variant[:, ::-1] * (1, 1, 1, 0))

    def test_a_mirrored_scaled_and_cut_size_is_made(self):
        big = study.truth("gear", (60, 60))
        small = np.asarray(core.image(big[:, ::-1]).resize((50 * study.FINE,) * 2, Image.BOX), float)[:40 * study.FINE]
        base, other = study.original(big), study.original(small)
        how = core.find_size(base, other)
        self.assertTrue(how["mirror"])
        self.assertAlmostEqual(how["scale"], 50 / 60, delta=0.02)
        made = core.make_size(core.boxed(big, study.FINE // core.K), other, how)
        self.assertEqual(made.shape[:2], (40 * core.K, 50 * core.K))
        self.assertEqual(core.check_size(made, other, how)["failures"], [])

    def test_another_garment_is_not_made(self):
        other = study.original(study.truth("flask", (30, 40)))
        base = study.truth("gear", (32, 32))
        small = study.original(base)
        how = core.find_size(small, other)
        self.assertNotEqual(core.check_size(core.make_size(core.enlarged(small, core.K), other, how), other, how)["failures"], [])


if __name__ == "__main__":
    unittest.main()
