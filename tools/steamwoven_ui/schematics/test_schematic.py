"""ARC-UI-4229: synthetic-picture tests of the schematic record constructor. No game byte. Run inside the locked venv: `python3 -B tools/steamwoven_ui/schematics/schematic.py self-test`
(a missing numpy, scipy or Pillow is a failed run, never a skip)."""
from __future__ import annotations

import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.steamwoven_ui.shared import fit, pngio  # noqa: E402
from tools.steamwoven_ui.schematics import schematic, schematic_context, schematic_core as core, schematic_run, schematic_sheet  # noqa: E402

MAGENTA, BROWN = (255, 0, 255), (120, 80, 40)
PAPER = np.array([230.0, 210.0, 170.0])


def template() -> np.ndarray:
    page = np.tile(PAPER, (core.UH, core.UW, 1))
    page[core.lines_mask()] -= (4, 30, 80)
    return page


def blob(shift=(0, 0)) -> np.ndarray:
    """An asymmetric object at 295 x 225: a box with an arm and a disc."""
    mask = np.zeros((core.UH, core.UW), bool)
    dx, dy = shift
    mask[60 + dy:170 + dy, 80 + dx:180 + dx] = True
    mask[90 + dy:104 + dy, 180 + dx:240 + dx] = True
    yy, xx = np.mgrid[0:core.UH, 0:core.UW]
    return mask | ((xx - 110 - dx) ** 2 + (yy - 45 - dy) ** 2 <= 22 ** 2)


def original(mask: np.ndarray) -> np.ndarray:
    """The object as ink darkening the paper, darker to the right; the grid's ink is subtracted over it."""
    ink = np.tile(np.linspace(0.25, 0.75, core.UW)[None, :, None], (core.UH, 1, 3)) * np.array([1.0, 0.9, 0.7])
    picture = np.tile(PAPER, (core.UH, core.UW, 1))
    picture[mask] *= ink[mask]
    picture[core.lines_mask()] -= (4, 30, 80)
    return np.clip(picture, 0, 255)


def master_of(mask: np.ndarray, colour=BROWN) -> np.ndarray:
    big = core.box(mask.astype(float) * 255, core.MW, core.MH)
    rgba = np.zeros((core.MH, core.MW, 4))
    rgba[..., :3] = colour
    rgba[..., 3] = big
    return rgba


def drawing(mask: np.ndarray, w: int = 600, h: int = 450, fringe: bool = True) -> pngio.Image:
    """What a generator returns: the object on magenta, 300 x 225 units (2.5 of ground on each side), its edge mixed with the ground."""
    canvas = np.zeros((core.UH, core.UW + 5))
    canvas[:, 2:2 + core.UW] = mask
    part = core.box(canvas * 255, w, h)[..., None] / 255
    if fringe:
        part = ndi.gaussian_filter(part, (0.8, 0.8, 0))
    shade = np.linspace(0.6, 1.2, h)[:, None, None]
    rgb = np.array(BROWN) * shade * part + np.array(MAGENTA) * (1 - part)
    data = np.dstack([np.clip(np.rint(rgb), 0, 255), np.full((h, w), 255)]).astype(np.uint8)
    return pngio.Image(w, h, bytearray(data.tobytes()), False)


class PaperAndSilhouette(unittest.TestCase):
    def test_template_keeps_the_common_colour_and_falls_back_to_the_light_one(self):
        records = np.tile(PAPER, (25, 4, 4, 1))
        records[:10, 1, 1] = (40, 30, 20)            # a minority object: the mode is the paper
        records[:15, 2, 2] = (40, 30, 20)            # a majority object: the 80th percentile is still the paper
        np.testing.assert_array_equal(core.template_of(records), np.tile(PAPER, (4, 4, 1)))

    def test_silhouette_ignores_the_grid_and_small_parts(self):
        mask = blob()
        picture = original(mask)
        picture[200:204, 20:24] = 0                  # 16 px: under the smallest part
        found = core.silhouette(picture, template())
        self.assertGreater(core.iou(found, mask), 0.96)
        self.assertFalse(found[195:210, 15:30].any())

    def test_original_ink_cancels_the_grid(self):
        ink = core.original_ink(original(blob()), template())
        self.assertLess(ink[20, core.GRID_X[1]], 0.02)
        self.assertGreater(ink[100, 120], 0.3)


class CutAndClean(unittest.TestCase):
    def test_cut_places_the_object_and_removes_the_key_from_the_edge(self):
        mask = blob()
        cutout, report = core.cut(drawing(mask))
        self.assertEqual(report["gates"], [])
        self.assertEqual(cutout.shape, (core.MH, core.MW, 4))
        self.assertGreater(core.iou(core.box(cutout[..., 3], core.UW, core.UH) > 127, mask), 0.97)
        image = pngio.Image(core.MW, core.MH, bytearray(np.rint(cutout).astype(np.uint8).tobytes()), True)
        spill = fit.key_spill(image, MAGENTA)
        self.assertEqual(fit.spill_failures(spill), [])
        self.assertEqual(spill["edge_tinted"], 0)
        self.assertGreater(report["despill"]["pixels"] + report["despill"]["haze_removed"], 0)

    def test_a_part_may_touch_the_edge_of_the_drawing(self):
        mask = blob()
        mask[100:120, 0:90] = True
        cutout, report = core.cut(drawing(mask))
        self.assertEqual(report["gates"], [])
        self.assertTrue((cutout[110 * 4 - 40, 0:20, 3] > 200).all())

    def test_a_thin_line_keeps_its_dark_edge_unbroken(self):
        """ARC-UI-6133: a rod of about 4 master px, a bright core over a dark lower edge, whose core is one row in some columns and dark in others. Every column of the ink
        must hold the dark edge; before, the columns with a bright core became bright from edge to edge and the line a row of dashes."""
        image = drawing(blob(), 1448, 1086)
        data = np.frombuffer(bytes(image.data), np.uint8).reshape(image.h, image.w, 4).copy()
        top, left, right = 900, 400, 900
        for row, colour in enumerate(((190, 110, 120), (222, 205, 108), (215, 200, 105), (110, 70, 25), (75, 30, 28), (140, 20, 95))):
            data[top + row, left:right, :3] = colour
        for x in range(left, right, 40):                       # the edge's place wanders by a pixel, as a drawn line's does
            data[top:top + 7, x:x + 20] = np.roll(data[top:top + 7, x:x + 20], 1, axis=0)
        cutout, report = core.cut(pngio.Image(image.w, image.h, bytearray(data.tobytes()), image.source_alpha))
        self.assertGreater(report["key"]["own_colour_pixels"], 0)
        scale = core.MW / (image.w * core.UW / (core.UW + 2 * core.SIDE_PAD))
        first, last = (round((x - image.w * core.SIDE_PAD / (core.UW + 2 * core.SIDE_PAD)) * scale) for x in (left + 10, right - 10))
        band = cutout[round(top * scale) - 4:round((top + 7) * scale) + 4, first:last]
        light, solid = band[..., :3] @ core.LUMW, band[..., 3] > 127
        thickness = solid.sum(0)
        self.assertTrue(((thickness >= 3) & (thickness <= 6)).all(), (thickness.min(), thickness.max()))
        darkest, brightest = np.where(solid, light, 255).min(0), np.where(solid, light, 0).max(0)
        self.assertLess(darkest.max(), 100)                    # the dark edge in every column
        self.assertGreater(brightest.min(), 130)               # and the bright core

    def line_drawing(self, colour, width, slope=0.0):
        """The blob with a line of one tone beside it, `width` source px wide, softly mixed with the ground; returns the drawing and the line's middle row by column."""
        image = drawing(blob(), 1448, 1086)
        data = np.frombuffer(bytes(image.data), np.uint8).reshape(image.h, image.w, 4).copy()
        columns = np.arange(400, 900)
        middle = 900 + slope * (columns - 400)
        rows = np.arange(image.h)[:, None]
        cover = np.clip(width / 2 + 0.5 - np.abs(rows - middle), 0, 1)[..., None]
        data[:, columns, :3] = np.rint(data[:, columns, :3] * (1 - cover) + np.array(colour) * cover)
        return pngio.Image(image.w, image.h, bytearray(data.tobytes()), image.source_alpha), columns, middle

    def test_a_hair_line_keeps_one_tone_along_its_length(self):
        """ARC-UI-6365: a line under 4 px is all edge; it took the colours of whatever art lay near it and printed as dashes."""
        side = core.UW + 2 * core.SIDE_PAD
        pale, dark = (225, 200, 130), (90, 60, 30)
        for colour, width, slope in ((dark, 3, 0.0), (pale, 3, 0.13), (pale, 2, 0.13), (dark, 3, -0.1)):
            with self.subTest(colour=colour, width=width, slope=slope):
                image, columns, middle = self.line_drawing(colour, width, slope)
                cutout, report = core.cut(image)
                self.assertGreater(report["key"]["hair_pixels"], 0)
                self.assertEqual(report["gates"], [])
                scale = core.MW / (image.w * core.UW / side)
                tones, solid = [], []
                for x, y in list(zip(columns, middle))[20:-20]:
                    column = cutout[round(y * scale) - 4:round(y * scale) + 5, round((x - image.w * core.SIDE_PAD / side) * scale)]
                    tones.append(column[column[:, 3].argmax(), :3] @ core.LUMW)
                    solid.append(column[:, 3].max())
                self.assertGreater(min(solid), 150)
                self.assertLessEqual(max(tones) - min(tones), 15)
                self.assertLess(abs(np.median(tones) - np.array(colour) @ core.LUMW), 25)

    def test_hair_lines_near_and_across_each_other_keep_their_own_tones(self):
        pale, dark = np.array((225, 200, 130)), np.array((90, 60, 30))
        for gap in (3, 5):
            image = np.tile(np.array(MAGENTA, float), (60, 160, 1))
            image[20:23, 10:150] = pale
            image[23 + gap:26 + gap, 60:150] = dark
            with self.subTest(gap=gap):
                out = self.keyed(image)
                self.assertLess(np.abs(out[21, 15:145, :3] - pale).max(), 15)
                self.assertLess(np.abs(out[24 + gap, 65:145, :3] - dark).max(), 15)
                self.assertGreater(out[21, 15:145, 3].min(), 200)
        image = np.tile(np.array(MAGENTA, float), (100, 160, 1))
        image[48:51, 10:150] = pale
        image[10:90, 80:83] = dark
        out = self.keyed(image)
        aside = np.r_[15:74, 89:145]                         # up to 6 px from the other line
        self.assertLess(np.abs(out[49, aside, :3] - pale).max(), 15)
        self.assertGreater(out[49, aside, 3].min(), 200)
        self.assertLess(np.abs(out[15:85, 81, :3] - dark).max(), 15)

    def test_a_short_bar_is_no_hair_line(self):
        image = np.tile(np.array(MAGENTA, float), (60, 60, 1))
        image[20:36, 20:26], image[20:28, 20:26] = (90, 60, 30), (225, 200, 130)
        out = self.keyed(image)
        self.assertLess(np.abs(out[22, 22, :3] - (225, 200, 130)).max(), 15)
        self.assertLess(np.abs(out[33, 22, :3] - (90, 60, 30)).max(), 15)

    def keyed(self, rgb):
        """The picture keyed at its own size with the marks of `thin_parts`."""
        data = np.dstack([rgb, np.full(rgb.shape[:2], 255.0)]).astype(np.uint8)
        image = pngio.Image(rgb.shape[1], rgb.shape[0], bytearray(data.tobytes()), False)
        fit.key_background(image, MAGENTA, 0.0, core.thin_parts(image, "border"))
        return np.frombuffer(bytes(image.data), np.uint8).reshape(data.shape).astype(float)

    def test_a_haze_of_the_ground_is_no_hair_line(self):
        image = drawing(blob(), 1448, 1086)
        data = np.frombuffer(bytes(image.data), np.uint8).reshape(image.h, image.w, 4).copy()
        data[900:902, 400:900, :3] = (235, 20, 235)            # a little off the magenta, as round an object
        padded, _ = core.pad_drawing(pngio.Image(image.w, image.h, bytearray(data.tobytes()), image.source_alpha))
        self.assertNotIn(fit.HAIR, core.thin_parts(padded, "border"))

    def test_a_drawing_that_is_not_4_3_is_refused(self):
        with self.assertRaises(core.InputError):
            core.cut(drawing(blob(), 600, 600))


class FitToOriginal(unittest.TestCase):
    def fitted(self, shift):
        mask = blob()
        return core.register(master_of(blob(shift)), core.original_ink(original(mask), template()), mask)

    def test_a_small_error_is_undone_within_the_bounds(self):
        fitted = self.fitted((3, -2))
        self.assertTrue(fitted["within_bounds"])
        self.assertAlmostEqual(fitted["tx"], -3, delta=0.5)
        self.assertAlmostEqual(fitted["ty"], 2, delta=0.5)
        self.assertGreater(fitted["iou_fitted"], 0.97)
        self.assertGreater(fitted["iou_fitted"], fitted["iou_raw"])

    def test_a_drawing_that_needs_more_than_the_bounds_is_reported(self):
        self.assertFalse(self.fitted((8, 0))["within_bounds"])

    def test_a_drawing_that_needs_more_than_the_scale_bound_is_reported(self):
        mask = blob()
        scaled = core.warp(master_of(mask), (1.07, 1.07, 0, 0))
        fitted = core.register(scaled, core.original_ink(original(mask), template()), mask)
        self.assertLess(fitted["sx"], 0.97)
        self.assertFalse(fitted["within_bounds"])

    def test_warp_moves_and_remaining_shift_reads_it_back(self):
        mask = blob()
        moved = core.warp(master_of(mask), (1, 1, 2.0, 1.0))
        self.assertGreater(core.iou(core.box(moved[..., 3], core.UW, core.UH) > 127, blob((2, 1))), 0.97)
        dx, dy = core.remaining_shift(moved, core.original_ink(original(mask), template()))
        self.assertAlmostEqual(dx, 2, delta=0.5)
        self.assertAlmostEqual(dy, 1, delta=0.5)


class Recolour(unittest.TestCase):
    def setUp(self):
        self.mask = blob()
        self.picture = original(self.mask)
        self.ramp = core.sepia_ramp(self.picture, template(), self.mask)

    def test_step_1_ramp_is_the_originals_transmissions_darkest_first(self):
        light = self.ramp @ core.LUMW
        self.assertEqual(self.ramp.shape, (core.RAMP_BINS, 3))
        self.assertTrue((np.diff(light) >= -1e-9).all())
        self.assertGreater(self.ramp[:, 0].mean(), self.ramp[:, 2].mean())
        with self.assertRaises(core.InputError):
            core.sepia_ramp(self.picture, template(), np.zeros_like(self.mask))

    def test_ramp_reading_scales_down_below_the_darkest_bin(self):
        darkest = float(self.ramp[0] @ core.LUMW)
        out = core.read_ramp(np.array([darkest / 2, darkest, 1.0]), self.ramp)
        np.testing.assert_allclose(out[0], self.ramp[0] / 2, rtol=1e-6)
        np.testing.assert_allclose(out[1], self.ramp[0], rtol=1e-6)
        np.testing.assert_allclose(out[2], self.ramp[-1], rtol=1e-6)

    def test_step_2_quantile_map_follows_the_drawings_rank(self):
        light = np.tile(np.arange(100.0), (4, 1))
        out = core.quantile_map(light, np.ones_like(light, bool), self.ramp) @ core.LUMW
        self.assertTrue((np.diff(out[0]) >= -1e-9).all())
        self.assertAlmostEqual(out[0, 0], float(self.ramp[0] @ core.LUMW), places=2)
        self.assertGreater(out[0, -1], out[0, 0] + 0.2)

    def test_step_3_broad_shading_comes_from_the_original(self):
        rgba = master_of(self.mask)
        alpha = rgba[..., 3] / 255
        flat = np.tile(core.read_ramp(np.array([float(np.median(self.ramp @ core.LUMW))]), self.ramp), (core.MH, core.MW, 1))
        out = core.broad_shading(flat, alpha, self.picture, template(), self.mask, self.ramp) @ core.LUMW
        left, right = out[int(120 * core.K), int(95 * core.K)], out[int(120 * core.K), int(165 * core.K)]
        self.assertGreater(right, left + 0.08)       # the original's ink gets lighter to the right

    def test_step_4_detail_is_capped_only_above_the_cap(self):
        opaque = np.zeros((80, 80), bool)
        opaque[10:70, 10:70] = True
        noise = np.random.default_rng(1).standard_normal((80, 80))
        drawing_light = 120 + 5 * noise
        mild = core.read_ramp(np.clip(0.5 + 5 / 235 * noise, 0, 1), self.ramp)
        same, ratio = core.cap_detail(mild, drawing_light, opaque, self.ramp)
        self.assertIs(same, mild)
        self.assertLess(ratio, core.DETAIL_CAP)
        harsh = core.read_ramp(np.clip(0.5 + 25 / 235 * noise, 0, 1), self.ramp)
        capped, ratio = core.cap_detail(harsh, drawing_light, opaque, self.ramp)
        self.assertGreater(ratio, core.DETAIL_CAP)
        _, after = core.cap_detail(capped, drawing_light, opaque, self.ramp, cap=99)
        self.assertLess(after, core.DETAIL_CAP * 1.15)

    def test_step_4b_local_cap_removes_speckle_on_a_smooth_drawing_only(self):
        rng = np.random.default_rng(3)
        opaque = np.ones((120, 160), bool)
        ramp = np.stack([np.linspace(0.05, 0.9, 64)] * 3, -1)
        speckle = np.clip(0.3 + rng.normal(0, 0.12, opaque.shape), 0, 1)
        ink = np.stack([speckle] * 3, -1)
        smooth = np.full(opaque.shape, 100.0)                       # a drawing with no fine detail
        out, share = core.cap_detail_local(ink, smooth, opaque, ramp)
        def fine(z):
            return float((z @ core.LUMW - ndi.gaussian_filter(z @ core.LUMW, core.DETAIL_SIGMA)).std())
        self.assertGreater(share, 0.5)
        self.assertLess(fine(out), 0.4 * fine(ink))
        grain = 100 + 235 * rng.normal(0, 0.05, opaque.shape)       # a drawing with detail of its own, the result is only a few times stronger
        same, share = core.cap_detail_local(ink, grain, opaque, ramp)
        self.assertEqual(share, 0.0)
        self.assertTrue((same == ink).all())

    def test_per_record_tail_floor_and_gain_bounds_leave_the_defaults_alone(self):
        rng = np.random.default_rng(5)
        opaque = np.ones((60, 80), bool)
        light = np.clip(rng.uniform(0, 255, opaque.shape), 0, 255)
        ramp = np.stack([np.linspace(0.05, 0.9, 64)] * 3, -1)
        plain = core.quantile_map(light, opaque, ramp)
        self.assertTrue((core.quantile_map(light, opaque, ramp, 0.0) == plain).all())          # no floor = the old step 2
        floored = core.quantile_map(light, opaque, ramp, 0.25)
        self.assertGreaterEqual(float(floored[..., 0].min()), float(plain[..., 0][light > np.quantile(light, 0.2)].min()) - 0.02)
        self.assertGreater(float(floored[..., 0].min()), float(plain[..., 0].min()))              # the darkest tail is out
        self.assertEqual(core.BROAD_GAIN, (0.4, 2.0))                                              # the defaults are what they were
        self.assertEqual(set(core.TAIL_FLOOR) | set(core.GAIN_BOUNDS), {531, 535, 538, 539, 541, 544, 547, 550, 551, 552, 589, 593, 599, 600, 691, 704, 713, 717, 723, 725, 740, 769, 790})

    def test_step_4b_leaves_a_record_with_detail_of_its_own_untouched(self):
        rgba = master_of(self.mask)
        rgba[..., :3] += np.random.default_rng(4).normal(0, 12, rgba.shape[:2])[..., None]       # a drawing with fine detail of its own
        usual, colour = core.recolour(rgba, self.picture, template(), self.mask)
        with mock.patch.object(core, "cap_detail_local", lambda ink, light, opaque, ramp, cap=core.DETAIL_CAP: (ink, 0.0)):
            without, _ = core.recolour(rgba, self.picture, template(), self.mask)
        self.assertEqual(colour["local_capped_share"], 0.0)
        self.assertTrue(np.array_equal(usual, without))                                           # the output itself is equal, not only the share

    def test_step_5_flat_emblem_loses_the_drawings_grain(self):
        rgba = master_of(self.mask)
        rgba[..., :3] += np.random.default_rng(2).normal(0, 25, rgba.shape[:2])[..., None]
        usual, first = core.recolour(rgba, self.picture, template(), self.mask)
        flat, second = core.recolour(rgba, self.picture, template(), self.mask, flat=True)
        self.assertEqual((first["flat"], second["flat"]), (False, True))
        inside = ndi.binary_erosion(rgba[..., 3] > 127, iterations=20)

        def grain(ink):
            light = ink @ core.LUMW
            return (light - ndi.gaussian_filter(light, 3))[inside].std()

        self.assertLess(grain(flat), grain(usual) * 0.5)

    def test_multiply_layer_is_white_where_there_is_nothing(self):
        rgba = np.zeros((1, 3, 4))
        rgba[0, :, 3] = (0, 255, 127.5)
        layer = core.multiply_layer(np.full((1, 3, 3), 0.2), rgba)
        self.assertEqual(layer[0, :, 0].tolist(), [255, 51, 153])


class MirroredRing(unittest.TestCase):
    REGION = {"left": 10.0, "right": 30.0, "bottom": 50.0, "fade": 1.5}

    def cut_out(self) -> np.ndarray:
        """In the region a slanted bar whose left part is dark and right part light; outside it, noise."""
        rgba = np.random.default_rng(1).uniform(0, 255, (core.MH, core.MW, 4))
        rgba[:184, 20:140] = 0                          # the region and all it can be read from
        for y in range(40, 184):
            x = 50 + (y - 40) // 8
            rgba[y, x:x + 20] = (40, 40, 40, 255)
            rgba[y, x + 20:x + 30] = (200, 200, 200, 255)
        return rgba

    def test_each_row_of_the_region_is_mirrored_about_its_own_centre(self):
        before = self.cut_out()
        after = core.mirror_rows(before, self.REGION)
        for y in (60, 100, 150):                        # away from the faded bottom
            x = 50 + (y - 40) // 8
            self.assertTrue((after[y, x + 1:x + 9, 0] > 180).all(), y)      # the light part is on the left now
            self.assertTrue((after[y, x + 12:x + 29, 0] < 60).all(), y)
            opaque = np.flatnonzero(after[y, 30:116, 3] > 127) + 30
            self.assertAlmostEqual((opaque[0] + opaque[-1]) / 2, x + 14.5, delta=1.0)   # the outline stays (the slant is kept)

    def test_nothing_changes_outside_the_region(self):
        before = self.cut_out()
        kept = before.copy()
        after = core.mirror_rows(before, self.REGION)
        np.testing.assert_array_equal(before, kept)     # the input is not written
        inside = np.zeros(before.shape[:2], bool)
        inside[:180, 36:109] = True                     # units 10..30 and above 50 at 3.6 px
        np.testing.assert_array_equal(after[~inside], before[~inside])
        self.assertTrue((after[inside] != before[inside]).any())

    def test_a_region_without_an_object_is_refused(self):
        with self.assertRaises(core.InputError):
            core.mirror_rows(np.zeros((core.MH, core.MW, 4)), self.REGION)

    def test_only_the_rifle_record_has_the_rule(self):
        self.assertEqual(set(core.MIRRORED_RINGS), {537})


class ShapeBounds(unittest.TestCase):
    GOOD = {"iou": 0.85, "outline_recall": 0.75, "contour_recall": 0.85, "shift": [0.5, -0.5]}

    def test_the_bounds_themselves_pass(self):
        self.assertEqual(core.shape_check(self.GOOD), [])

    def test_each_bound_fails_alone(self):
        for key, value, word in (("iou", 0.849, "silhouette"), ("outline_recall", 0.749, "outline"), ("contour_recall", 0.849, "contour"),
                                 ("shift", [0.75, 0.0], "shift"), ("shift", [0.0, -0.75], "shift")):
            failures = core.shape_check({**self.GOOD, key: value})
            self.assertEqual(len(failures), 1, (key, failures))
            self.assertIn(word, failures[0])

    def test_outline_recall_counts_the_originals_outline_only(self):
        mask = blob()
        self.assertEqual(core.outline_recall(mask, mask), 1.0)
        added = mask.copy()
        added[190:215, 20:60] = True
        self.assertEqual(core.outline_recall(mask, added), 1.0)
        self.assertLess(core.outline_recall(mask, blob((9, 9))), 0.5)

    def test_contour_recall_drops_when_the_edges_move(self):
        def plain(mask):                             # no grid: its lines are the same edges in both pictures
            picture = np.tile(PAPER, (core.UH, core.UW, 1))
            picture[mask] = (90, 60, 30)
            return picture

        self.assertEqual(core.contour_recall(plain(blob()), plain(blob())), 1.0)
        self.assertLess(core.contour_recall(plain(blob()), plain(blob((9, 9)))), 0.85)

    def test_measure_flags_a_moved_cut_out(self):
        mask = blob()
        picture = original(mask)
        good = core.measure(master_of(mask), picture, template(), mask, picture)
        self.assertEqual(good["failures"], [])
        bad = core.measure(master_of(blob((12, 0))), picture, template(), mask, original(blob((12, 0))))
        self.assertTrue(bad["failures"])


class Command(unittest.TestCase):
    def test_output_goes_only_below_a_checkouts_local_folder(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder).resolve()
            (root / ".git").mkdir()
            self.assertEqual(schematic.checked_out_dir(root / "local" / "work"), root / "local" / "work")
            for bad in (root / "work", root / "local", root / "tools" / "local"):
                with self.assertRaises(ValueError):
                    schematic.checked_out_dir(bad)

    def test_record_argument(self):
        self.assertEqual(schematic.parse_record("734=a.png"), (734, Path("a.png")))
        for bad in ("734", "x=a.png", "734="):
            with self.assertRaises(ValueError):
                schematic.parse_record(bad)

    def test_context_from_synthetic_tables(self):
        rules = {10: "1 x", 11: "2 x", 12: "900 x", 13: "5", 14: "6 7", 15: "8", 16: "2",
                 20: "3 x", 21: "4 x", 22: "901 x", 23: "8", 24: "6", 25: "9", 26: "1"}
        texts = {1: "Alpha", 2: "A long synthetic description " * 30, 3: "Beta", 4: "Short."}
        names = {5: "Part A", 6: "Part B", 7: "Part C", 8: "Mid", 9: "Final"}
        found = schematic_context.parse(rules, texts, names)
        self.assertEqual(sorted(found), [900, 901])
        text = schematic_context.text_of(found, 900)
        self.assertIn("...", text)                                    # the description is cut, the ingredients are not
        self.assertIn("INGREDIENTS: Part A; Part B or Part C.", text)
        chained = schematic_context.text_of(found, 901)
        self.assertIn("Mid [made from Part A; Part B or Part C]", chained)
        self.assertEqual(schematic_context.text_of(found, 5), schematic_context.UNAVAILABLE)
        unnamed = schematic_context.parse(rules, texts, names | {6: "Component 2", 7: "Component 1"})
        self.assertIn("INGREDIENTS: Part A; components not named.", schematic_context.text_of(unnamed, 900))
        self.assertEqual(schematic_context.load(None), {})
        self.assertEqual(schematic_context.load(Path("/nonexistent-game-folder")), {})
        lines = schematic_sheet.record_notes([{"art": 900, "note": None, "context": None}])
        self.assertEqual(lines, (f"CONTEXT art 900: {schematic_context.UNAVAILABLE}",))

    def test_context_load_names_the_error_and_leaves_sys_path_alone(self):
        before = list(sys.path)
        with contextlib.redirect_stderr(io.StringIO()) as err:
            self.assertEqual(schematic_context.load(Path("/nonexistent-game-folder")), {})
        self.assertEqual(sys.path, before)
        self.assertIn("while reading the game data", err.getvalue())
        self.assertRegex(err.getvalue(), r"schematic context: \w+Error")
        self.assertEqual(schematic_context.load(None), {})

    def test_context_blocks_start_at_the_table_stride(self):
        rules = {n: f"{n} x" for n in range(2000, 2007)} | {n: f"{n} x" for n in range(2001 + 10, 2008 + 10)}      # the second run starts off the stride
        rules[2000], rules[2001], rules[2002] = "5 x", "6 x", "321"
        records = schematic_context.parse(rules, {5: "First", 6: "Desc"}, {})
        self.assertEqual(list(records), [321])
        self.assertEqual(records[321]["name"], "First")

    def test_note_argument(self):
        self.assertEqual(schematic.parse_note("537=first ring = wrong"), (537, "first ring = wrong"))
        for bad in ("537", "x=text", "537= "):
            with self.assertRaises(ValueError):
                schematic.parse_note(bad)

    def test_edge_crops_include_the_places_the_despill_changed(self):
        plain = master_of(blob())
        cutout = plain.copy()
        cutout[int(150 * core.K):int(156 * core.K), int(130 * core.K):int(136 * core.K), :3] = 0
        spots = schematic_sheet.edge_spots(cutout, plain)
        self.assertEqual([name for name, _, _ in spots[4:]], ["most despilled"])
        _, x, y = spots[4]
        self.assertTrue(x <= 133 < x + schematic_sheet.CROP and y <= 153 < y + schematic_sheet.CROP)

    def test_build_writes_the_layers_numbers_and_sheets(self):
        arts = schematic_run.schematic_arts()
        mask = blob()
        art = min(arts)
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder).resolve()
            frames = root / "census" / "frames"
            for i, (number, name) in enumerate(sorted(arts.items())[:schematic_run.MIN_RECORDS + 2]):
                (frames / f"{number}-{name}").mkdir(parents=True)
                picture = original(mask) if number == art else template()
                Image.fromarray(np.rint(picture).astype(np.uint8)).save(frames / f"{number}-{name}" / "f0.png")
            (frames / "365-window").mkdir()
            window = np.tile(PAPER, (600, 800, 1))
            window[22::32] -= (4, 30, 80)
            window[:, 227 % 32::32] -= (4, 30, 80)
            Image.fromarray(window.astype(np.uint8)).save(frames / "365-window" / "f0.png")
            source = root / "drawing.png"
            pngio.write(source, drawing(mask))
            few = {n: arts[n] for n in sorted(arts)[:schematic_run.MIN_RECORDS + 2]}
            full, schematic_run.schematic_arts = schematic_run.schematic_arts, lambda: few
            square = root / "square.png"
            pngio.write(square, drawing(mask, 450, 450))
            other = sorted(few)[1]
            try:
                with contextlib.redirect_stdout(io.StringIO()):
                    code = schematic_run.build([(other, square), (art, source)], root, root / "out", root / "no-pack", "border", {art: "a known deviation"})
            finally:
                schematic_run.schematic_arts = full
            metrics = json.loads((root / "out" / "metrics.json").read_text())
            record = metrics["records"][str(art)]
            self.assertEqual((code, record["failures"]), (1, []))      # the 1:1 drawing is refused, the other record is still built
            self.assertIn("not 4:3", metrics["records"][str(other)]["failures"][0])
            self.assertFalse((root / "out" / str(other)).exists())
            self.assertEqual((record["drawing"], record["note"]), ("drawing.png", "a known deviation"))
            ink = np.asarray(Image.open(root / "out" / str(art) / "ink.png"))
            self.assertEqual(ink.shape, (core.MH, core.MW, 3))
            self.assertEqual(ink[5, 5].tolist(), [255, 255, 255])
            self.assertLess(int(ink[int(120 * core.K), int(120 * core.K)].sum()), 600)
            for name in ("cutout.png", "preview.png"):
                self.assertTrue((root / "out" / str(art) / name).is_file())
            self.assertEqual(sorted(p.name for p in (root / "out" / "sheets").iterdir()),
                             sorted([f"{art}-1920x1080.png", f"{art}-2560x1440.png", f"{art}-edges-x4.png", "overview-1920x1080.png", "overview-2560x1440.png", "notes.txt"]))


class OwnerLines(unittest.TestCase):
    """The sheet rules of 2026-12-10: the first line says what the owner decides, the list says it is reference, a row label is only what needs his eye."""

    def test_headline_is_the_first_line_and_grows_the_sheet(self):
        from tools.steamwoven_ui.schematics import schematic_sheet as sheet
        image = Image.new("RGB", (800, 200), (60, 60, 64))
        out = sheet.headline(image, "DECIDE: is it acceptable?")
        self.assertGreater(out.height, image.height)
        self.assertEqual(out.width, image.width)
        top = np.asarray(out)[:20]
        self.assertTrue((top.sum(-1) > 600).any())                      # white text in the first rows
        self.assertEqual(np.asarray(out)[-1, 5].tolist(), np.asarray(image)[-1, 5].tolist())

    def test_a_failing_row_stays_marked_and_a_quiet_one_has_no_label(self):
        from tools.steamwoven_ui.schematics import schematic_sheet as sheet
        passing, failing = {"art": 510, "numbers": {"failures": []}}, {"art": 514, "numbers": {"failures": ["shape: x"]}}
        self.assertEqual(sheet.row_labels(passing), [])
        self.assertEqual(sheet.row_labels(failing), [sheet.FAILED_LABEL])
        self.assertEqual(sheet.row_labels(failing, frozenset({514})), [sheet.CHANGED_LABEL, sheet.FAILED_LABEL])
        self.assertEqual(sheet.row_labels(passing, frozenset({510})), [sheet.CHANGED_LABEL])

    def test_decide_and_changed_must_name_a_built_record(self):
        self.assertEqual(schematic.parse_arts("514, 521"), {514, 521})
        self.assertEqual(schematic.parse_arts(""), set())
        with self.assertRaises(ValueError):
            schematic.parse_arts("514,x")
        base = ["build", "--record", "514=/nonexistent/d.png", "--out", "ignored"]
        with mock.patch.object(schematic, "ensure_venv"), mock.patch.object(schematic, "checked_out_dir", lambda p: p), \
                contextlib.redirect_stderr(io.StringIO()) as err:
            self.assertEqual(schematic.main(base + ["--decide", "999=DECIDE: x"]), 2)
            self.assertEqual(schematic.main(base + ["--changed", "999"]), 2)
        self.assertIn("names an art no --record builds", err.getvalue())

    def test_the_wording_constants(self):
        from tools.steamwoven_ui.schematics import schematic_sheet as sheet
        self.assertTrue(sheet.LIST_LINE.startswith("REFERENCE"))
        self.assertIn("nothing to decide", sheet.LIST_LINE)
        self.assertIn("nothing to decide", sheet.REFERENCE_LINE)
        self.assertEqual(sheet.CHANGED_LABEL, "CHANGED THIS ROUND")


if __name__ == "__main__":
    unittest.main()
