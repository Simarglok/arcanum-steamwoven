"""Tests of plank.py (ARC-UI-5833) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import hashlib
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import plank as pk  # noqa: E402


def wood(seed: int = 1) -> np.ndarray:
    """A plank with a dark figure and a fine grain, 400 x 800 x 3."""
    rng = np.random.default_rng(seed)
    figure = ndi.gaussian_filter(rng.standard_normal((400, 800)), (5, 25))
    light = 55 + 14 * np.tanh(figure / figure.std() * 2) + ndi.gaussian_filter(rng.standard_normal((400, 800)), (0.4, 1.5)) * 8
    return light[..., None] * np.array([1.2, 0.95, 0.7])


def write_mending_arts(root: Path, own: np.ndarray) -> None:
    """The arts of `MEND`, each showing the plank `own` at its own place."""
    for name, (x, y, _clear) in pk.MEND.items():
        path = root / "census" / "frames" / name / "f0.png"
        path.parent.mkdir(parents=True, exist_ok=True)
        Image.fromarray(np.rint(own[y:, x:]).astype(np.uint8)).save(path)


class BareTests(unittest.TestCase):
    def test_an_art_shows_only_its_clear_rectangles(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "f0.png"
            Image.new("RGB", (668, 400), (10, 20, 30)).save(path)
            out = pk.window_art(path, 132, 0, ((132, 5, 140, 9), (790, 0, 800, 400)))
            self.assertEqual(int((~np.isnan(out[..., 0])).sum()), 8 * 4 + 10 * 400)
            np.testing.assert_array_equal(out[5, 132], (10, 20, 30))
            with self.assertRaises(pk.PlankError):
                pk.window_art(path, 140, 0, ())
            with self.assertRaises(pk.PlankError):
                pk.window_art(Path(folder) / "none.png", 0, 0, ())

    def test_every_rectangle_lies_in_the_window(self):
        for name, (x, cut, clear) in pk.CLEAR.items():
            for x0, y0, x1, y1 in clear:
                self.assertTrue(x <= x0 < x1 <= 800 and 0 <= y0 < y1 <= 400 and cut >= 0, (name, x0, y0, x1, y1))

    def test_an_art_in_another_tone_comes_to_the_measure(self):
        reference, art = wood(), wood() * 0.8 + 12
        art[:, 300:], reference[:, :50] = np.nan, np.nan
        np.testing.assert_allclose(pk.to_tone(art, reference)[:, 50:300], reference[:, 50:300], atol=1e-6)
        art[:, 40:] = np.nan
        self.assertIs(pk.to_tone(art, reference), art)

    def test_an_object_in_one_art_does_not_reach_the_plank(self):
        arts = np.stack([wood()] * 4)
        arts[1, 50:60, 50:60] = 250
        np.testing.assert_allclose(pk.agreed(arts), wood())

    def test_holes_take_the_repeat_and_then_the_wood_beside(self):
        full = np.tile(wood()[:189], (3, 1, 1))[:400]
        full[:, 444:644] = full[:, 40:240]
        holed = full.copy()
        holed[100:120, 500:600] = np.nan
        np.testing.assert_allclose(pk.filled(holed), full)
        holed[:, 390:400] = np.nan
        self.assertFalse(np.isnan(pk.filled(holed)).any())
        with self.assertRaises(pk.PlankError):
            pk.filled(np.full((400, 800, 3), np.nan))

    def test_the_whole_plank_comes_back_from_arts_in_their_own_palettes(self):
        own = np.clip(np.tile(wood()[:189], (3, 1, 1))[:400], 0, 255)
        own[:, 444:644] = own[:, 40:240]
        with tempfile.TemporaryDirectory() as folder:
            for i, (name, (x, cut, clear)) in enumerate(pk.CLEAR.items()):
                screen = np.full((400 + cut, 800 - x, 3), 200.0)
                for x0, y0, x1, y1 in clear:
                    screen[cut + y0:cut + y1, x0 - x:x1 - x] = own[y0:y1, x0:x1] + (0 if i < pk.MEASURE else i / 4)
                path = Path(folder) / "census" / "frames" / name / "f0.png"
                path.parent.mkdir(parents=True)
                Image.fromarray(np.rint(screen).astype(np.uint8)).save(path)
            write_mending_arts(Path(folder), own)
            out = pk.bare_plank(Path(folder))
        self.assertLess(np.abs(out[:, :300] - own[:, :300]).mean(), 1.0)
        self.assertLess(np.abs(out[:, 620:] - own[:, 620:]).mean(), 1.0)


    def test_the_repeat_across_fills_where_the_one_below_cannot(self):
        full = wood()
        full[:, 444:644] = full[:, 40:240]                                                      # no repeat down in this plank
        holed = full.copy()
        holed[:, 500:560] = np.nan
        np.testing.assert_allclose(pk.filled(holed), full)

    def test_a_shaded_art_does_not_darken_the_top_rows(self):
        own = np.full((400, 800, 3), 80.0)
        def art(path, x, cut, clear):
            shown = own.copy()
            if "Note" not in str(path) and "Tele" not in str(path) and "Vorman" not in str(path):
                shown[:17] *= 0.62                                                  # where TOP_SHADE ends
            return shown
        with mock.patch.object(pk, "window_art", side_effect=art), mock.patch.object(pk, "mended", side_effect=lambda _root, wood: wood):
            np.testing.assert_allclose(pk.bare_plank(Path("none")), own)


    def test_a_mended_place_comes_from_the_arts_that_show_it_and_nothing_else_changes(self):
        own, patched = np.clip(wood(), 0, 255), np.clip(wood(), 0, 255)
        patched[150:300, 320:352] = patched[150:300, 100:132]                      # a patch from elsewhere
        with tempfile.TemporaryDirectory() as folder:
            write_mending_arts(Path(folder), own)
            out = pk.mended(Path(folder), patched)
            with self.assertRaises(pk.PlankError):
                pk.mended(Path(folder) / "none", patched)
        place = np.s_[170:290, 322:350]                                            # the tone fit sees the patch too, so a small shift stays
        self.assertLess(np.abs(out[place] - own[place]).mean(), 0.25 * np.abs(patched[place] - own[place]).mean())
        np.testing.assert_array_equal(out[:, :314], patched[:, :314])               # what the accepted windows show
        np.testing.assert_array_equal(out[:, 500:], patched[:, 500:])
        np.testing.assert_array_equal(out[:21], patched[:21])

    def test_the_mended_places_lie_in_their_arts_and_under_the_sheets_of_the_accepted_windows(self):
        for name, (x, y, clear) in pk.MEND.items():
            for x0, y0, x1, y1 in clear:
                self.assertTrue(max(x, 314) <= x0 < x1 <= 500 and max(y, 21) <= y0 < y1 <= 396, (name, x0, y0, x1, y1))


class PlaneTests(unittest.TestCase):
    def test_the_built_plank_has_the_fibre_of_the_pictures_and_is_the_original_at_its_size(self):
        bare = wood()
        rng = np.random.default_rng(3)
        with tempfile.TemporaryDirectory() as folder:
            detail = {}
            for name in pk.DETAIL:
                edges = name.startswith("edges")
                picture = pk.resized(bare, pk.ZONE) if edges else np.full((756, 1512, 3), 60.0) + rng.choice((-30, 30), (756, 1512, 1))
                path = Path(folder) / f"{name}.png"
                Image.fromarray(np.clip(np.rint(picture), 0, 255).astype(np.uint8)).save(path)
                detail[name] = (path.name, hashlib.sha256(path.read_bytes()).hexdigest())
            with mock.patch.object(pk, "DETAIL", detail):
                plane = pk.load(Path(folder), bare)
                with mock.patch.object(pk, "FIBRE_SHARE", 0.0):
                    without = pk.load(Path(folder), bare)
        numbers, own = pk.likeness(plane, bare), pk.likeness(bare, bare)
        self.assertGreater(numbers["figure_match"], 0.95)
        for colour in ("dark", "light"):
            np.testing.assert_allclose(numbers[colour], own[colour], atol=1.0)
        def step(image):
            return np.abs(np.diff(image[..., 0], axis=1))[:, ::7]
        self.assertGreater(step(plane).mean(), 3 * step(without).mean())                         # the fibre is there ...
        self.assertGreater(step(plane)[:300].mean(), 0.8 * step(plane)[400:1000].mean())         # ... and laid again above and below its own rows
        self.assertGreater(step(plane)[1150:].mean(), 0.8 * step(plane)[400:1000].mean())

    def test_the_fibre_lies_on_its_own_rows_and_returns_with_the_figure(self):
        picture = np.zeros((756, 1512, 3))
        picture[300:304] = 90
        plane = pk.fibre(picture, picture)
        self.assertEqual(np.nonzero(plane[:, 0, 0] > 45)[0].tolist(), [*range(642, 646), *range(1322, 1326)])

    def test_likeness_names_the_darker_wood_dark(self):
        numbers = pk.likeness(wood(), wood())
        self.assertLess(max(numbers["dark"]), max(numbers["light"]) - 10)

    def test_a_detail_picture_of_another_shape_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "a.png"
            Image.new("RGB", (30, 30)).save(path)
            with mock.patch.object(pk, "DETAIL", {"fibre-left": ("a.png", hashlib.sha256(path.read_bytes()).hexdigest())}), self.assertRaises(pk.PlankError):
                pk.detail_picture(Path(folder), "fibre-left")

    def test_the_plane_is_the_original_again_at_its_size(self):
        bare = wood()
        numbers = pk.likeness(pk.fitted(np.full((1440, 2880, 3), 60.0), bare), bare)
        self.assertGreater(numbers["figure_match"], 0.95)
        own = pk.likeness(bare, bare)
        for colour in ("dark", "light"):
            np.testing.assert_allclose(numbers[colour], own[colour], atol=1.0)

    def test_likeness_tells_a_wrong_figure_that_has_the_right_mean(self):
        numbers = pk.likeness(wood(2), wood())
        self.assertLess(abs(numbers["figure_match"]), 0.3)

    def test_the_two_fibre_pictures_join_and_cover_the_plane(self):
        height, width = 756, 1512
        plane = pk.fibre(np.full((height, width, 3), 40.0), np.full((height, width, 3), 80.0))
        self.assertEqual(plane.shape, (1440, 2880, 3))
        np.testing.assert_allclose(plane[:, 0], 40)
        np.testing.assert_allclose(plane[:, -1], 80)
        self.assertLess(np.abs(np.diff(plane[..., 0], axis=1)).max(), 0.5)

    def test_the_shade_lies_under_the_upper_strip_alone(self):
        out = pk.shaded(np.full((1440, 4, 3), 100.0))
        self.assertAlmostEqual(out[0, 0, 0], 62)
        self.assertTrue((np.diff(out[:, 0, 0]) >= -1e-9).all())
        self.assertAlmostEqual(out[70, 0, 0], 100)

    def test_a_detail_picture_that_is_not_the_pinned_one_is_refused(self):
        with tempfile.TemporaryDirectory() as folder, mock.patch.dict(pk.DETAIL, {"edges-photo": ("a.png", "0" * 64)}):
            with self.assertRaises(pk.PlankError):
                pk.detail_picture(Path(folder), "edges-photo")
            Image.new("RGB", (8, 4)).save(Path(folder) / "a.png")
            with self.assertRaisesRegex(pk.PlankError, "sha256"):
                pk.detail_picture(Path(folder), "edges-photo")


class ToneTests(unittest.TestCase):
    """ARC-UI-5847: the tone of another art."""

    def setUp(self) -> None:
        noise = np.random.default_rng(5).normal(0, 1, (400, 800))
        key = ndi.gaussian_filter(noise, (2, 8))
        key = 52 + key / key.std() * 9
        self.bare = np.dstack([key * 1.2, key, key * 0.75])
        self.key = ndi.gaussian_filter(self.bare @ pk.LUMA, pk.TONE_SOFT)[..., None]
        self.tone = np.array([[8.0, 14.0, 12.0], [-0.12, -0.2, -0.1]])
        self.art = self.bare + self.tone[0] + self.key * self.tone[1]

    def test_the_tone_is_found_beside_objects_and_shadows(self) -> None:
        art = self.art[:, 358:].copy()
        art[100:300, 100:300] = np.random.default_rng(6).uniform(0, 255, (200, 200, 3))
        art[320:380, 20:200] *= 0.5
        found = pk.art_tone(art, self.bare, 358)
        np.testing.assert_allclose(found[0] + 52 * found[1], self.tone[0] + 52 * self.tone[1], atol=0.3)
        np.testing.assert_allclose(found[1], self.tone[1], atol=0.03)

    def test_an_art_that_shows_no_plank_is_refused(self) -> None:
        with self.assertRaises(pk.PlankError):
            pk.art_tone(np.random.default_rng(7).uniform(0, 255, (400, 358, 3)), self.bare)

    def test_the_shift_is_broad_and_the_fine_detail_keeps_its_strength(self) -> None:
        lines = np.zeros((60, 60, 3))
        lines[:, ::2] = 12.0
        plane = 50.0 + lines
        out = pk.in_tone(plane, self.tone)
        self.assertAlmostEqual(np.ptp(out[30, 20:40, 1]), 12.0, places=1)
        self.assertAlmostEqual(out[30, 20:40, 1].mean() - plane[30, 20:40, 1].mean(), 14.0 - 0.2 * 56, places=1)

    def test_a_field_gives_each_place_its_own_tone(self) -> None:
        field = np.zeros((40, 40, 2, 3))
        field[:, 20:, 0] = 5.0
        out = pk.in_tone(np.full((40, 40, 3), 50.0), field)
        self.assertEqual((out[20, 5, 0], out[20, 35, 0]), (50.0, 55.0))


if __name__ == "__main__":
    unittest.main()
