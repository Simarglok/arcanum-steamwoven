"""Tests of menu_backdrop.py (ARC-UI-2934) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import hashlib
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import build_kit  # noqa: E402
from tools.steamwoven_ui.menus import menu_backdrop as mb  # noqa: E402

BRASS = np.array([150.0, 110.0, 45.0])


def wood(seed: int = 1) -> np.ndarray:
    rng = np.random.default_rng(seed)
    light = 60 + ndi.gaussian_filter(rng.standard_normal((400, 800)), (1.0, 5.0)) * 40
    return np.clip(light, 25, 100)[..., None] * np.array([1.2, 0.95, 0.7])


class PlaceTests(unittest.TestCase):
    def test_the_manifest_names_the_same_parts(self):
        self.assertEqual(set(mb.MASTERS.values()), set(build_kit.MENU_PIECES))
        self.assertEqual(mb.COVER, build_kit.MENU_COVER)
        self.assertEqual(set(mb.RING_PARTS), {part["id"] for part in build_kit.menu_ring_parts()})
        parts = {part["id"]: part for part in json.loads(build_kit.MANIFEST.read_text())["parts"]}
        self.assertEqual(tuple(parts[mb.COVER]["size"]), mb.COVER_PX)
        for ident in (*mb.MASTERS.values(), mb.COVER, *mb.RING_PARTS):
            self.assertEqual(parts[ident]["status"], "master", ident)

    def test_the_viewer_draws_the_rings_at_their_places_and_sizes(self):
        source = (Path(__file__).resolve().parents[3] / "src/Arcanum.Presentation/SteamwovenMenuParts.cs").read_text(encoding="utf-8")
        names = {"DeleteRing": mb.DELETE, "PortraitRing": mb.PORTRAIT, "BarRing": mb.BAR}
        found = {(names[name], float(x), float(y)) for name, x, y in re.findall(r"new\((\w+Ring), \d+, ([\d.]+), BodyTop \+ ([\d.]+)\)", source)}
        drawn = {(ring.part, ring.x, ring.y) for ring in mb.RINGS if ring.part != mb.CHOICE and (ring.part != mb.PORTRAIT or ring.art == 766)}      # the portrait's rings of art 765 agree within 0.02
        self.assertEqual(found, drawn)
        fam = {disc.name: family for family in mb.disc_kit.FAMILIES for disc in family.members}
        for name, *numbers in re.findall(r'= \("(\w+)", (\d+), (\d+), (\d+), (\d+), ([\d.]+), ([\d.]+)\)', source):
            numbers = [float(number) for number in numbers]
            self.assertEqual(numbers, [*fam[name].units, *fam[name].master, *fam[name].centre], name)

    def test_every_ring_lies_in_its_window_and_has_a_part(self):
        for ring in mb.RINGS:
            self.assertIn(ring.part, mb.RING_PARTS)
            self.assertIn(ring.art, mb.MASTERS)
            _, brass, reach = mb.RING_PARTS[ring.part]
            self.assertTrue(brass < reach and ring.radius + brass < min(ring.x, ring.y, 800 - ring.x, 400 - ring.y))

    def test_the_boxes_lie_in_the_window(self):
        for table in (mb.TRIMS, mb.STRAIGHTS, mb.PICTURES, mb.SCROLLS, mb.WHOLE):
            for boxes in table.values():
                for x0, y0, x1, y1 in boxes:
                    self.assertTrue(0 <= x0 < x1 <= 800 and 0 <= y0 < y1 <= 400, (x0, y0, x1, y1))


class WoodTests(unittest.TestCase):
    def test_the_wood_takes_the_colours_of_the_originals_dark_and_light_grain(self):
        clean, found = wood(), np.zeros((400, 800), bool)
        plane = mb.plank.resized(clean * (0.95, 0.9, 0.8) + (1, 0, 2), mb.ZONE)
        light = np.ones((*plane.shape[:2], 1))
        light[720:] = 0.5
        clean[200:] *= 0.5
        done = mb.plank.at_original_size(mb.mended(mb.tinted(plane, light, clean, found) * light, clean, found))
        for where in mb.quarters(clean, found):
            miss = mb.cells(done)[where].mean(0) - mb.cells(clean)[where].mean(0)
            self.assertLess(abs(miss).max(), 0.5, miss)

    def test_a_gap_between_two_strokes_is_closed_and_a_whole_place_is_a_fitting(self):
        bare = wood()
        clean = bare.copy()
        clean[100:104, 100:200] = clean[109:113, 100:200] = BRASS
        self.assertFalse(mb.fittings(clean, bare)[106, 110:190].any())
        self.assertTrue(mb.fittings(clean, bare, scrolls=((90, 90, 210, 125),))[106, 110:190].all())
        found = mb.fittings(clean, bare, whole=((300, 50, 320, 90),))
        self.assertTrue(found[50:90, 300:320].all())
        self.assertFalse(found[50:90, 330:340].any())

    def test_a_shadow_is_wood_and_brass_and_black_are_fittings(self):
        bare = wood()
        clean = bare.copy()
        clean[100:140, 100:200] *= 0.4
        clean[200:220, 100:200] = BRASS
        clean[240:300, 100:200] = 0
        clean[320:360, 100:200] = (0, 8, 0)
        found = mb.fittings(clean, bare)
        self.assertLess(found[104:136, 104:196].mean(), 0.01)
        for rows in (slice(203, 217), slice(244, 296), slice(324, 356)):
            self.assertGreater(found[rows, 104:196].mean(), 0.99)
        self.assertLess(found[:, 300:].mean(), 0.01)

    def test_a_straight_rim_has_no_gap_of_wood(self):
        bare = wood()
        clean = bare.copy()
        clean[200:206, 100:200] = BRASS
        clean[200:206, 104:116] = bare[200:206, 104:116]
        self.assertFalse(mb.fittings(clean, bare)[203, 106:114].any())
        self.assertTrue(mb.fittings(clean, bare, ((100, 195, 200, 211),))[203, 100:200].all())

    def test_the_shade_is_the_original_s(self):
        bare = wood()
        clean = bare.copy()
        clean[100:200, 100:300] *= 0.5
        shade = mb.shade_of(clean, bare, np.zeros((400, 800), bool))
        self.assertAlmostEqual(float(shade[120:180, 120:280].mean()), 0.5, delta=0.02)
        self.assertAlmostEqual(float(shade[250:, 400:].mean()), 1.0, delta=0.02)


class CleanTests(unittest.TestCase):
    def test_a_ring_on_wood_leaves_plank_and_a_black_socket(self):
        bare = wood()
        art = np.dstack([bare, np.full((400, 800), 255.0)])
        far = mb.distance((400, 800), 594.29, 339.07)
        art[(far > 16.4) & (far < 18.5), :3] = BRASS
        out = mb.without_ring(art[..., :3], art, bare, mb.RINGS[7])
        self.assertEqual(out[far < 17].max(), 0)
        np.testing.assert_array_equal(out[far > 18], bare[far > 18])

    def test_a_ring_on_a_lug_leaves_the_brass_beside_it(self):
        ring = mb.RINGS[3]
        art = np.full((400, 800, 4), 255.0)
        art[..., :3] = BRASS
        far = mb.distance((400, 800), ring.x, ring.y)
        art[(far > 16.4) & (far < 18.3), :3] = 240
        out = mb.without_ring(art[..., :3], art, wood(), ring)
        np.testing.assert_allclose(out[(far > 18) & (far < 30)], np.broadcast_to(BRASS, out[(far > 18) & (far < 30)].shape), atol=0.5)


class PictureTests(unittest.TestCase):
    def test_a_line_s_breaks_go_and_the_line_stays(self):
        image = np.zeros((120, 400, 3))
        image[58:62] = 200
        image[58:62, 200:204] = 60
        out = mb.flowed(image, np.ones(image.shape[:2], bool))
        self.assertGreater(out[59, 202, 0], 130)
        self.assertGreater(out[59, 50, 0], 190)
        self.assertLess(out[50, 202, 0], 10)

    def test_a_trim_has_its_full_width_and_its_own_colours(self):
        clean, image, cover = np.zeros((400, 800, 3)), np.zeros((1440, 2880, 3)), np.zeros((1440, 2880))
        clean[100, 50:150], clean[101, 50:150] = BRASS, BRASS / 2
        mb.trimmed(image, cover, clean, ((50, 100, 150, 102),))
        np.testing.assert_allclose(image[361, 300], BRASS)
        np.testing.assert_allclose(image[366, 300], BRASS / 2)
        self.assertEqual((image[358:360].max(), image[367:369].max(), int(cover.sum())), (0, 0, 7 * 360))

    def test_a_rivet_takes_the_original_s_light(self):
        clean, image = np.full((400, 800, 3), 50.0), np.full((1440, 2880, 3), 50.0)
        far = mb.distance((400, 800), 86.0, 76.0)
        clean[far < 2.8] = 120
        mb.dome(image, clean, 86.0, 76.0, 2.8)
        self.assertAlmostEqual(float(image[round(76 * 3.6), round(86 * 3.6), 0]), 120, delta=25)
        np.testing.assert_allclose(image[mb.distance((1440, 2880), 86, 76, 3.6) > 3.2], 50, atol=1e-6)


class RingTests(unittest.TestCase):
    def test_a_ring_is_round_and_centred_and_keeps_its_light(self):
        ring = mb.Ring(mb.CHOICE, 333, 101.3, 90.7, 16.4)
        unit, big = mb.distance((200, 200), ring.x, ring.y), mb.distance((720, 720), ring.x, ring.y, 3.6)
        ground = np.full((200, 200, 3), 60.0)
        whole, picture = ground.copy(), np.full((720, 720, 3), 60.0)
        whole[(unit > 16.4) & (unit < 18.5)] = BRASS
        picture[(big > 16.4) & (big < 18.5)] = BRASS
        lit = np.arange(720)[None, :] < 365
        picture[(big > 16.4) & (big < 18.5) & lit] = BRASS * 1.4
        part = mb.ring_part(ring, 2.1, 9.0, whole, ground, picture)
        self.assertEqual(part.shape[0], part.shape[1])
        middle = part.shape[0] / 2
        metal = part[..., 3] * (part[..., 0] > 60)
        yy, xx = np.mgrid[0:part.shape[0], 0:part.shape[1]] + 0.5
        self.assertAlmostEqual(float((metal * xx).sum() / metal.sum()), middle, delta=0.1)
        self.assertAlmostEqual(float((metal * yy).sum() / metal.sum()), middle, delta=0.1)
        self.assertEqual(part[round(middle), round(middle), 3], 0)
        row = part[round(middle)]
        self.assertGreater(row[round(middle - 17.4 * 3.6), 0], row[round(middle + 17.4 * 3.6), 0] * 1.2)

    def test_a_part_is_laid_on_its_middle(self):
        ground = np.zeros((360, 360, 3))
        part = np.zeros((20, 20, 4))
        part[5:15, 5:15] = 255
        out = mb.laid(ground, part, 50.1, 40.3)[..., 0]
        yy, xx = np.mgrid[0:360, 0:360] + 0.5
        self.assertAlmostEqual(float((out * xx).sum() / out.sum()), 50.1 * 3.6, delta=0.02)
        self.assertAlmostEqual(float((out * yy).sum() / out.sum()), 40.3 * 3.6, delta=0.02)


class FaceTests(unittest.TestCase):
    def test_a_face_is_a_clean_dome_without_the_painted_piece_of_ring(self):
        fam, _ = mb.disc_kit.owner_of("big_grn_l")
        rows, columns = np.mgrid[:fam.units[1], :fam.units[0]] + 0.5
        far = np.hypot(columns - fam.centre[0], rows - fam.centre[1])
        art = np.dstack([np.where(far < 14, 25.0, 0.0)] * 3 + [np.full(far.shape, 255.0)])
        art[(far > 16.2) & (columns > 20) & (rows > 16), :3] = BRASS
        face = mb.dome_face(fam, art)
        self.assertEqual(face.shape, (*fam.master[::-1], 4))
        self.assertLess((face[..., :3] @ mb.LUMA)[face[..., 3] > 0].max(), 30)
        rows, columns = np.mgrid[:fam.master[1], :fam.master[0]] + 0.5
        away = np.hypot(columns * fam.units[0] / fam.master[0] - fam.centre[0], rows * fam.units[1] / fam.master[1] - fam.centre[1])
        self.assertEqual(face[away > fam.radius + 0.4][:, 3].max(), 0)
        self.assertEqual(face[away < fam.radius - 0.4][:, 3].min(), 255)

    def test_the_gloss_is_as_bright_as_the_originals(self):
        fam, _ = mb.disc_kit.owner_of("big_grn_l")
        rows, columns = np.mgrid[:fam.units[1], :fam.units[0]] + 0.5
        dx, dy = columns - fam.centre[0], rows - fam.centre[1]
        far, turn = np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
        art = np.dstack([np.where(far < 14, 25.0, 0.0)] * 3 + [np.full(far.shape, 255.0)])
        art[(abs(far - 11.5) < 0.6) & (abs(turn + 135) < 20), :3] = 230
        face = mb.dome_face(fam, art)
        self.assertLess(abs((face[..., :3] @ mb.LUMA).max() - 230), 12)

    def test_a_sign_has_straight_sides_a_dark_edge_above_and_a_light_one_below(self):
        fam, _ = mb.disc_kit.owner_of("big_grn_l")
        shape, _ = mb.SIGNS["big_grn_l"]
        rest = mb.sign(fam, shape, 0, False)
        red = (rest[..., 0] > 90) & (rest[..., 1] < 20) & (rest[..., 3] > 250)
        across, up = fam.master[0] / fam.units[0], fam.master[1] / fam.units[1]
        shaft = [np.flatnonzero(red[:, column]) for column in range(round(16 * across), round(21 * across))]
        self.assertEqual((len({rows[0] for rows in shaft}), len({rows[-1] for rows in shaft})), (1, 1))
        self.assertAlmostEqual(shaft[0][0] / up, 12, delta=0.35)
        columns = np.s_[round(16 * across):round(21 * across)]
        self.assertLess((rest[round(11.6 * up), columns, :3] @ mb.LUMA).max(), 20)
        self.assertGreater((rest[round(19.2 * up), columns, :3] @ mb.LUMA).min(), 60)
        self.assertGreater(rest[[round(11.6 * up), round(19.2 * up)]][:, columns, 3].min(), 200)

    def test_a_pressed_cross_sinks_and_the_signs_lie_at_the_originals_middle(self):
        for name, (shape, sinks) in mb.SIGNS.items():
            fam, _ = mb.disc_kit.owner_of(name)
            middles = []
            strong = {"done_big": lambda c: (c[..., 1] > 72) & (c[..., 2] < c[..., 1] * 0.8), "cler_big": lambda c: (c[..., 0] > 70) & (c[..., 2] < 12)}.get(name, lambda c: (c[..., 0] > 130) & (c[..., 1] < c[..., 0] * 0.7))
            for down in (0, sinks):
                part = mb.sign(fam, shape, down, True)
                rows, columns = np.nonzero(strong(part) & (part[..., 3] > 250))
                middles.append((np.array([columns.min() + columns.max() + 1, rows.min() + rows.max() + 1]) / 2 * np.array(fam.units) / np.array(fam.master)))
            self.assertAlmostEqual(middles[1][1] - middles[0][1], sinks, delta=0.3)
            across, up, sunk = {"cncl_big": (17.5, 17.5, 1.0), "done_big": (16.5, 17.5, 1.0), "cler_big": (17.0, 19.0, 1.0)}.get(name, (15.5, 15.5, 0.0))      # read from the original's frames
            self.assertEqual(sinks, sunk)
            self.assertAlmostEqual(middles[0][0], across, delta=0.7, msg=name)
            self.assertAlmostEqual(middles[0][1], up, delta=0.4, msg=name)

    def test_the_shadow_of_the_delete_ring_begins_under_its_brass(self):
        ring, width, reach = mb.Ring("r", 745, 40.0, 40.0, 18.47), 2.4, 8.0
        rows, columns = np.mgrid[:80, :80] + 0.5
        far, right = np.hypot(columns - 40, rows - 40), columns > 40
        whole = np.dstack([np.where(far < 18.47, 0.0, np.where(far < 21.6, 150.0, np.where(right & (far < 25), 40.0, 80.0)))] * 3)      # the brass's last pixels lie on the shadow's first
        picture = np.repeat(np.repeat(whole, 4, 0), 4, 1)[:288, :288]
        alpha = {touch: mb.ring_part(ring, width, reach, whole, np.full((80, 80, 3), 80.0), picture, touch)[..., 3] for touch in (0.0, 2.0)}
        middle = alpha[0.0].shape[0] // 2
        just_outside = middle + round((18.47 + 2.4 + 0.5) * mb.K)
        self.assertLess(alpha[0.0][middle, just_outside], 40)
        self.assertGreater(alpha[2.0][middle, just_outside], 100)
        self.assertLess(alpha[2.0][middle, 2 * middle - just_outside], 5)

    def test_the_sign_at_rest_is_hidden_under_the_sunk_one(self):
        fam, _ = mb.disc_kit.owner_of("cncl_big")
        shape, sinks = mb.SIGNS["cncl_big"]
        dome = np.dstack([np.full(fam.master[::-1], 20.0)] * 3 + [np.full(fam.master[::-1], 255.0)])
        rest, low = mb.sign(fam, shape, 0, False), mb.sign(fam, shape, sinks, True)
        shown = mb.over(mb.over(dome, rest), mb.pressed_part(fam, dome, dome, rest, low, sinks))
        self.assertLess(abs(shown - mb.over(dome, low)).max(), 6)


class OwnFigureTests(unittest.TestCase):
    def test_a_strand_runs_on_where_the_plank_is_made_up(self):
        clean, found = wood(), np.zeros((400, 800), bool)
        clean[100:110, 200:400] *= 0.6
        cut = clean.copy()
        cut[100:110, 300:400] = clean[90:100, 300:400]
        where = np.zeros((400, 800), bool)
        where[80:130, 300:420] = True
        big = lambda image: mb.plank.resized(image, mb.ZONE)
        done = mb.plank.at_original_size(mb.own_figure(big(cut), big(clean), big(clean), clean, found, where))
        self.assertLess(abs(done[102:108, 310:390] - clean[102:108, 310:390]).mean(), 3)
        self.assertLess(abs(done[200:, :] - cut[200:, :]).mean(), 1)


class CoverTests(unittest.TestCase):
    def test_the_cover_is_the_window_s_own_cut_with_an_open_oval(self):
        plane = np.dstack([np.tile(np.linspace(20, 200, 2880), (1440, 1))] * 3)
        far = np.hypot((np.arange(2880) + 0.5) / 3.6 - 515, ((np.arange(1440) + 0.5) / 3.6 - 205)[:, None])
        look = np.where(far < 120, 0.0, 255.0)
        part = mb.cover_part(np.where(look[..., None] > 0, plane, 0), look)
        self.assertEqual((part.shape[1], part.shape[0]), mb.COVER_PX)
        self.assertEqual(part[540, 843, 3], 0)
        self.assertEqual(part[5, 5, 3], 255)
        for column in (3, 200, 1500, 1680):      # the cover's pixel shows the plane's own place: both halves of the frame meet
            place = (281 + (column + 0.5) * 468 / 1686) * 3.6
            self.assertAlmostEqual(float(part[5, column, 0]), float(np.interp(place - 0.5, np.arange(2880), plane[0, :, 0])), delta=0.3)


class InputTests(unittest.TestCase):
    def test_a_changed_or_missing_picture_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaises(mb.MenuError):
                mb.enlarged(root, "745", (8, 4))
            shelf = root / mb.ENLARGED_FOLDER
            shelf.mkdir(parents=True)
            pins = {}
            for look in mb.MODELS:
                Image.new("RGB", (8, 4), (9, 9, 9)).save(shelf / f"745-{look}.png")
                pins[f"745-{look}"] = hashlib.sha256((shelf / f"745-{look}.png").read_bytes()).hexdigest()
            with mock.patch.object(mb, "ENLARGED", pins):
                np.testing.assert_allclose(mb.enlarged(root, "745", (8, 4)), 9)
            with mock.patch.object(mb, "ENLARGED", {**pins, "745-line": "0"}), self.assertRaises(mb.MenuError):
                mb.enlarged(root, "745", (8, 4))

    def test_every_picture_is_pinned(self):
        names = {f"{n}" for n in mb.MASTERS} | {f"{ring.art}-rings" for ring, _, _ in mb.RING_PARTS.values()} | {"oval"}
        self.assertEqual(set(mb.ENLARGED), {f"{name}-{look}" for name in names for look in mb.MODELS})


if __name__ == "__main__":
    unittest.main()
