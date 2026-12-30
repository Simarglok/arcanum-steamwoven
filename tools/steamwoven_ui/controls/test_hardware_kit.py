"""ARC-UI-3261: tests of the hardware kit tool on synthetic frames (no art)."""
from __future__ import annotations

import math
import tempfile
from pathlib import Path
import unittest
from unittest import mock

from tools.steamwoven_ui.kit import bake, build_kit
from tools.steamwoven_ui.controls import hardware_kit as hk
from tools.steamwoven_ui.shared import pngio


def lens_art(size: int = 89, wood: tuple[int, int, int] = (60, 45, 30)) -> pngio.Image:
    """A synthetic lens: a transparent circle, a lit ring (brighter to the top left) round it, wood in the corners."""
    image = pngio.Image.blank(size, size)
    c = size / 2
    for y in range(size):
        for x in range(size):
            dx, dy = x + 0.5 - c, y + 0.5 - c
            d = math.hypot(dx, dy) - c
            if d < 0:
                continue
            if d < 3:
                light = 120 + int(100 * (-(dx + dy) / (2 * c)))
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((clip(light), clip(light - 30), 40, 255))
            else:
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*wood, 255))
    return image


def clip(v: int) -> int:
    return max(0, min(255, v))


class PlanTests(unittest.TestCase):
    def test_every_part_has_a_manifest_row_and_a_grid_size(self) -> None:
        manifest = hk.load_manifest()
        rows = {r["id"]: r for r in manifest["parts"]}
        self.assertEqual(len(hk.PARTS), 33)
        for part in hk.PARTS:
            self.assertIn(part.ident, rows)
            size = rows[part.ident]["size"]
            if part.family == "lens_whole":
                self.assertIsNone(size)   # a new part: its size is open in the manifest, the tool's is RING_WHOLE
                continue
            w, h = size
            self.assertEqual((w % 6, h % 6), (0, 0), part.ident)
            self.assertEqual(rows[part.ident]["batch"], "B-HARDWARE")

    def test_the_manifest_marks_every_part_a_master_with_its_rule_record(self) -> None:
        rows = {r["id"]: r for r in hk.load_manifest()["parts"]}
        for part in hk.PARTS:
            self.assertEqual(rows[part.ident]["status"], "master")
            self.assertEqual(rows[part.ident]["provenance"], f"rule:{hk.ELSEWHERE[part.ident]}:{part.ident}" if part.ident in hk.ELSEWHERE else hk.provenance_of(part.ident))
        self.assertEqual({*(ident for ident, tool in hk.ELSEWHERE.items() if tool == "top_strip_build"), "board.inttop", "hardware.hud_plate_left", "hardware.hud_plate_right"}, set(build_kit.TOP_STRIP_PARTS))

    def test_build_kit_covers_exactly_these_parts(self) -> None:
        self.assertEqual(build_kit.HARDWARE_RULE_PARTS, frozenset(p.ident for p in hk.PARTS if p.art))

    def test_the_art_numbers_are_the_census_ones(self) -> None:
        rows = {r["id"]: r for r in hk.load_manifest()["parts"]}
        for part in hk.PARTS:
            self.assertEqual(rows[part.ident]["source_arts"], [part.art] if part.art else [], part.ident)


def flat_material() -> dict:
    return {"grain": [[0.0] * hk.BRASS_ROWS for _ in range(1300)], "tone": [99.0, 77.0, 43.0], "sha256": {}}


def brass_ring_master(size: int = 258, inner: int = 90, outer: int = 135) -> pngio.Image:
    """A synthetic brass ring master: a transparent hole and outside, flat brass between the radii."""
    image = pngio.Image.blank(size, size)
    c = size / 2
    for y in range(size):
        for x in range(size):
            r = math.hypot(x + 0.5 - c, y + 0.5 - c)
            if inner <= r <= outer:
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((100, 78, 44, 255))
    return image


class RingTests(unittest.TestCase):
    def test_the_hole_is_found_from_the_alpha(self) -> None:
        cx, cy, r = hk.hole_of(lens_art())
        self.assertAlmostEqual(cx, 44.5, delta=0.1)
        self.assertAlmostEqual(r, 44.5, delta=0.3)

    def test_the_ring_is_whole_lit_from_the_top_left_and_leaves_corners_and_circle_open(self) -> None:
        ring = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        self.assertEqual((ring.w, ring.h), (354, 354))
        self.assertEqual(ring.pixel(2, 2)[3], 0)       # the corner is open (the old art's wood is not part of the ring)
        self.assertEqual(ring.pixel(177, 177)[3], 0)   # the circle is open
        for x, y in ((177, 9), (177, 344), (9, 177), (344, 177)):   # the ring is whole at the four places the old art clipped it
            self.assertGreater(max(ring.pixel(x + dx, y + dy)[3] for dx in range(-5, 6) for dy in range(-5, 6)), 200, (x, y))
        top_left = max(sum(ring.pixel(x, y)[:3]) for x in range(40, 90) for y in range(40, 90) if ring.pixel(x, y)[3] > 200)
        bottom_right = max(sum(ring.pixel(x, y)[:3]) for x in range(260, 310) for y in range(260, 310) if ring.pixel(x, y)[3] > 200)
        self.assertGreater(top_left, bottom_right)  # the sharp highlight is at the top left

    def test_the_band_is_the_asked_width_with_no_dark_outline(self) -> None:
        ring = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        row = [ring.pixel(x, 177) for x in range(354)]
        solid = [i for i, p in enumerate(row) if p[3] > 250]
        right = [i for i in solid if i > 177]
        self.assertAlmostEqual(max(right) - min(right) + 1, (hk.RING_LINE + hk.RING_WIDTH) * 318 / 89, delta=3)
        self.assertGreater(sum(row[max(right)][:3]), 90)   # the outermost solid pixel is brass, not a black rim

    def test_the_kits_ring_is_a_dark_line_and_a_gold_band_and_a_trial_width_thins_it_from_the_outside(self) -> None:
        """ARC-UI-4408: a dark line of 1.2 original px then a gold band of 3.05 px (the original's width); the outer edge is 174 master px from the centre; `rule --ring-width W` builds another gold width for a trial: the inner edge stays on the lens circle, the whole stays centred."""
        self.assertEqual((hk.RING_WIDTH, hk.RING_LINE), (3.05, 1.2))
        ring = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        right = [i for i in range(178, 354) if ring.pixel(i, 177)[3] > 128]
        self.assertAlmostEqual(min(right), 177 + 159, delta=1)
        self.assertAlmostEqual(max(right) + 1, 177 + 174, delta=1)
        with mock.patch.object(hk, "RING_WIDTH", 2.3):
            thin = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        right = [i for i in range(178, 354) if thin.pixel(i, 177)[3] > 128]
        self.assertAlmostEqual(min(right), 177 + 159, delta=1)
        self.assertAlmostEqual(max(right) - min(right) + 1, (hk.RING_LINE + 2.3) * 318 / 89, delta=2)
        self.assertEqual(hk.main(["rule", "--ring-width", "6", "--dry-run", "--local-root", str(Path(tempfile.gettempdir()) / "no-such-root")]), 1)   # wider than the canvas holds

    def test_the_light_closes_the_circle(self) -> None:
        for rho in (0.1, 0.4, 0.9):
            for a, b in zip(hk.ring_colour(0.001, rho), hk.ring_colour(359.999, rho)):
                self.assertAlmostEqual(a, b, delta=0.1)

    def test_the_highlight_is_cream_at_the_top_left_and_the_top_right_is_dim(self) -> None:
        cream = hk.ring_colour(232, 0.45)
        self.assertGreater(min(cream), 230)
        self.assertLess(hk.lum(*hk.ring_colour(315, 0.45)), 0.3 * hk.lum(*cream))
        self.assertLess(hk.lum(*hk.ring_colour(232, 1.0)), 0.65 * hk.lum(*cream))   # one cross-section: the flanks fall off

    def test_a_dark_line_lies_between_the_opening_and_the_gold(self) -> None:
        ring = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        s = 318 / 89
        # along the top left diagonal: the line's middle is near black and opaque, the gold's middle is cream
        for units, check in ((44.5 + hk.RING_LINE / 2, lambda c: self.assertLess(hk.lum(*c[:3]), 20)), (44.5 + hk.RING_LINE + hk.RING_WIDTH * 0.45, lambda c: self.assertGreater(hk.lum(*c[:3]), 200))):
            d = units * s / math.sqrt(2)
            pixel = ring.pixel(int(ring.w / 2 - d), int(ring.h / 2 - d))
            self.assertEqual(pixel[3], 255)
            check(pixel)

    def test_the_grain_runs_one_way_round_the_ring(self) -> None:
        # a falling stride times the angle ran backwards and replayed the grain mirrored (ARC-UI-4408 review)
        for width, stride in ((hk.RING_WIDTH, hk.GRAIN_STRIDE), (hk.RING_WIDTH_MAX, (0.5, 1.5, 0.5, 1.5))):
            table = hk.grain_table((44.5 + hk.RING_LINE + width / 2) * 3.6, stride)
            index = [hk.grain_index(k / 20, table) for k in range(360 * 20 + 1)]
            self.assertTrue(all(b > a for a, b in zip(index, index[1:])), (width, stride))

    def test_the_brass_is_unrolled_and_only_its_grain_is_kept(self) -> None:
        strip = hk.unwrap(brass_ring_master(), 100)
        self.assertEqual(len(strip[0]), hk.BRASS_ROWS)
        self.assertGreater(len(strip), 600)
        self.assertLess(max(abs(v) for column in hk.grain_of(strip[:300]) for v in column), 1.0)   # a flat brass has no grain
        with self.assertRaises(hk.KitError):
            hk.unwrap(brass_ring_master(), 140)   # the rows are past the brass

    def test_a_missing_brass_master_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as folder, self.assertRaisesRegex(hk.KitError, "is missing"):
            hk.brass_material(Path(folder))

    def test_the_brass_comes_from_the_pinned_files_only(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "archive" / "ring.png"
            path.parent.mkdir()
            pngio.write(path, brass_ring_master())
            sources = (("archive/ring.png", 100, hk.sha256_file(path)),)
            material = hk.brass_material(Path(folder), sources)
            self.assertEqual(material["sha256"], {"archive/ring.png": sources[0][2]})
            self.assertGreater(len(material["grain"]), 600)
            with self.assertRaisesRegex(hk.KitError, "not the pinned brass"):
                hk.brass_material(Path(folder), (("archive/ring.png", 100, "0" * 64),))

    def test_the_hud_brass_is_never_read_from_the_masters(self) -> None:
        hud = [name for name, _, _ in hk.BRASS_SOURCES if "hud_ring" in name]
        self.assertEqual(hud, ["archive/ARC-UI-5942/master/hardware.hud_ring-before-4226.png"])   # ARC-UI-4400: `masters/` holds the recentred ring of ARC-UI-4226, which the accepted lens ring was not drawn from

    def test_the_menu_brass_is_the_archived_ring(self) -> None:
        menu = [name for name, _, _ in hk.BRASS_SOURCES if "menu_ring" in name]
        self.assertEqual(menu, ["archive/ARC-UI-5942/master/hardware.menu_ring-before-5992.png"])   # ARC-UI-5992: `masters/` holds the ring made from the original's light

    def test_the_edges_have_subpixel_coverage(self) -> None:
        ring = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        s = (hk.LENS_WHOLE[0] - 2 * hk.LENS_PAD) / (2 * 44.5)
        area = math.pi * (((44.5 + hk.RING_LINE + hk.RING_WIDTH) * s) ** 2 - (44.5 * s) ** 2)
        covered = sum(ring.data[i + 3] for i in range(0, len(ring.data), 4)) / 255.0
        self.assertAlmostEqual(covered / area, 1.0, delta=0.003)   # the alpha is the exact area of the band
        self.assertGreater(len({ring.data[i + 3] for i in range(0, len(ring.data), 4)}), 20)   # soft edge values, not only 0 and 255

    def test_the_filled_row_builds_from_the_dark_art(self) -> None:
        part = hk.BY_ID["hardware.schm_pc_lens"]
        frames = {p.art: lens_art() for p in hk.LENS_ARTS}
        dark = pngio.Image.blank(89, 89)
        for i in range(0, len(dark.data), 4):
            dark.data[i:i + 4] = bytes((8, 8, 8, 255))
        frames[part.art] = dark                      # an opaque art has no open circle: the shape comes from the first art
        with mock.patch.object(hk, "read_frame", lambda _f, p, frame=0: frames[p.art]), mock.patch.object(hk, "brass_material", lambda _m: flat_material()):
            image, extra = hk.build_part(part, None, Path("masters"), (318, 318), {})
        self.assertEqual(extra["fill"], [8, 8, 8])
        self.assertEqual(image.pixel(159, 159)[3], 255)

    def test_a_grain_shorter_than_the_ring_is_refused(self) -> None:
        short = {"grain": [[0.0] * hk.BRASS_ROWS for _ in range(900)], "tone": [99.0, 77.0, 43.0], "sha256": {}}
        with self.assertRaises(hk.KitError):
            hk.render_ring(44.5, short, hk.LENS_WHOLE)

    def test_an_off_centre_lens_circle_is_refused(self) -> None:
        part = hk.BY_ID["hardware.pcwincvr"]
        frames = {p.art: lens_art() for p in hk.LENS_ARTS}
        with mock.patch.object(hk, "read_frame", lambda _f, p, frame=0: frames[p.art]), mock.patch.object(hk, "brass_material", lambda _m: flat_material()), \
                mock.patch.object(hk, "hole_of", lambda _i: (46.0, 44.5, 44.5)), self.assertRaises(hk.KitError):
            hk.build_part(part, None, Path("masters"), (318, 318), {})

    def test_the_drop_in_part_is_the_whole_ring_on_the_arts_square(self) -> None:
        part = hk.BY_ID["hardware.pcwincvr"]
        frames = {p.art: lens_art() for p in hk.LENS_ARTS}
        with mock.patch.object(hk, "read_frame", lambda _f, p, frame=0: frames[p.art]), mock.patch.object(hk, "brass_material", lambda _m: flat_material()):
            cache: dict = {}
            drop, _ = hk.build_part(part, None, Path("masters"), (318, 318), cache)
            whole, _ = hk.build_part(hk.BY_ID["hardware.lens_ring"], None, None, hk.RING_WHOLE, cache)
            ring = hk.render_ring(cache["hole"][2], flat_material(), hk.LENS_WHOLE)
        self.assertEqual((drop.w, drop.h), (318, 318))
        self.assertEqual(drop.data, ring.crop(hk.LENS_PAD, hk.LENS_PAD, 318, 318).data)          # the drop-in row is the ring only, no shadow
        self.assertEqual((whole.w, whole.h), hk.RING_WHOLE)
        self.assertEqual(whole.data, hk.with_shadow(ring, cache["hole"][2]).data)                   # ARC-UI-4388: the whole part is the ring with its shadow

    def test_a_fill_makes_the_circle_opaque_and_keeps_the_ring_colour_at_the_edge(self) -> None:
        plain = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        filled = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE, fill=(8, 8, 8))
        self.assertEqual(filled.pixel(177, 177), (8, 8, 8, 255))
        self.assertEqual(filled.pixel(2, 2)[3], 0)
        edge = [(x, y) for y in range(354) for x in range(354) if 20 < plain.pixel(x, y)[3] < 200 and filled.pixel(x, y)[3] > plain.pixel(x, y)[3]]
        self.assertTrue(edge)
        for x, y in edge[:50]:
            for c in range(3):   # the blend lies between the ring's colour and the fill's
                lo, hi = sorted((plain.pixel(x, y)[c], 8))
                self.assertTrue(lo - 1 <= filled.pixel(x, y)[c] <= hi + 1, (x, y, c))

    def test_the_part_passes_its_gates(self) -> None:
        ring = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        self.assertEqual(hk.gates(hk.BY_ID["hardware.lens_ring"], ring, hk.LENS_WHOLE), [])
        self.assertTrue(hk.gates(hk.BY_ID["hardware.lens_ring"], ring, (360, 360)))

    def test_the_whole_ring_passes_its_gates_with_the_shadow(self) -> None:
        shadowed = hk.with_shadow(hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE), 44.5)
        self.assertEqual(hk.gates(hk.BY_ID["hardware.lens_ring"], shadowed, hk.RING_WHOLE), [])


class StepPictureTests(unittest.TestCase):
    """ARC-UI-4405: the whole ring's own pictures of the reduced steps."""

    def rings(self) -> tuple[pngio.Image, pngio.Image]:
        material = flat_material()
        material["grain"] = [[(((i * 7 + j * 3) % 11) - 5) * 4.0 for j in range(hk.BRASS_ROWS)] for i in range(1300)]
        radius = 44.5
        return (hk.with_shadow(hk.render_ring(radius, material, hk.LENS_WHOLE), radius),
                hk.with_shadow(hk.render_ring(radius, material, hk.LENS_WHOLE, quadrants=(0.0, 0.0, 0.0, 0.0)), radius))

    def test_the_grain_is_multiplied_and_nothing_else_moves(self) -> None:
        master, smooth = self.rings()
        plain = bake.resample(master, "x1-2")
        self.assertEqual(hk.step_picture(master, smooth, "x1-2", (1.0,) * 4).data, plain.data)
        boosted, flat = hk.step_picture(master, smooth, "x1-2", (2.0,) * 4), bake.resample(smooth, "x1-2")
        self.assertEqual(boosted.data[3::4], plain.data[3::4])  # shape, shadow and centre are the area average's
        spread = lambda image: sum(abs(image.data[i] - flat.data[i]) for i in range(0, len(flat.data), 4))
        self.assertGreater(spread(boosted), 1.7 * spread(plain))

    def test_only_the_whole_rings_have_step_pictures(self) -> None:
        master, _ = self.rings()
        self.assertEqual(hk.step_pictures(hk.BY_ID["hardware.pcwincvr"], master, {}), {})
        self.assertEqual(sorted(hk.STEP_GRAIN), ["x1-2", "x1-3", "x2-3"])


class ShadowTests(unittest.TestCase):
    """ARC-UI-4388: the lens ring's shadow, drawn with the ring."""

    def setUp(self) -> None:
        self.ring = hk.render_ring(44.5, flat_material(), hk.LENS_WHOLE)
        self.whole = hk.with_shadow(self.ring, 44.5)
        self.s = 318 / 89                       # master px per original px
        self.c = hk.RING_WHOLE[0] // 2           # the canvas middle (189)

    def alpha_at(self, angle: float, distance: float) -> int:
        x = self.c + distance * math.cos(math.radians(angle))
        y = self.c + distance * math.sin(math.radians(angle))
        return self.whole.pixel(int(x), int(y))[3]

    def test_the_canvas_is_the_rings_square_plus_the_shadows_margin_on_the_grid(self) -> None:
        self.assertEqual(hk.RING_WHOLE, (378, 378))
        self.assertEqual(hk.RING_WHOLE[0] % 6, 0)
        for divisor in (2, 3):                                   # the baked steps 1/2 and 1/3 (and 2/3) stay whole pixels
            self.assertEqual(hk.RING_WHOLE[0] % divisor, 0)
        self.assertEqual((self.whole.w, self.whole.h), (378, 378))

    def test_there_is_no_shadow_in_the_opening_and_none_up_and_left(self) -> None:
        for angle in range(0, 360, 15):
            self.assertEqual(self.alpha_at(angle, 150), 0, angle)                       # inside the opening (radius 159)
        for angle in (180, 225, 270):
            self.assertEqual(self.alpha_at(angle, (44.5 + hk.RING_LINE + hk.RING_WIDTH) * self.s + 3), 0, angle)                   # beyond the band, up and left

    def test_the_shadow_falls_down_and_right_by_the_measured_offset(self) -> None:
        outer = (44.5 + hk.RING_LINE + hk.RING_WIDTH) * self.s
        reach = {}
        for angle in (0, 78, 180, 258):                                                 # right, the shadow's own direction (down), left, up
            r = outer
            while self.alpha_at(angle, r) > 12 and r < outer + 40:
                r += 0.25
            reach[angle] = r - outer
        d = math.hypot(hk.RING_SHADOW_DX, hk.RING_SHADOW_DY) * self.s
        tail = 1.65 * hk.RING_SHADOW_SIGMA * self.s                        # the soft edge stays above alpha 12 of 255 this far past the shadow disc
        self.assertAlmostEqual(reach[78], d + tail, delta=1.0)           # the crescent is as thick as the offset where the shadow points (and its soft tail)
        self.assertLessEqual(reach[258], 1.5)                     # none the other way (at most the ring's own anti-aliased edge pixel)
        self.assertLess(reach[180], 1.5)
        self.assertGreater(reach[78], reach[0] + 3)

    def test_the_shadow_is_black_and_never_stronger_than_the_measured_strength(self) -> None:
        top = 0
        for y in range(0, 378, 3):
            for x in range(0, 378, 3):
                r, g, b, a = self.whole.pixel(x, y)
                under_ring = 12 <= x < 366 and 12 <= y < 366 and self.ring.pixel(x - 12, y - 12)[3] > 0
                if a and not under_ring:
                    self.assertEqual((r, g, b), (0, 0, 0))
                    top = max(top, a)
        self.assertLessEqual(top, round(hk.RING_SHADOW_STRENGTH * 255) + 1)
        self.assertGreater(top, 0.7 * 255)

    def test_the_brass_is_the_rings_own_and_the_centre_is_the_canvas_middle(self) -> None:
        for y in range(0, 354, 7):
            for x in range(0, 354, 7):
                r, g, b, a = self.ring.pixel(x, y)
                if a == 255:
                    self.assertEqual(self.whole.pixel(x + 12, y + 12), (r, g, b, 255))
        ys = [y for y in range(378) if self.whole.pixel(self.c, y)[3] >= 250]               # the ring's solid band down the vertical through the middle: symmetric about the middle
        top = [y for y in ys if y < self.c]
        bottom = [y for y in ys if y >= self.c]
        self.assertAlmostEqual(self.c - min(top), max(bottom) + 1 - self.c, delta=1.1)

    def test_a_ring_that_does_not_centre_on_the_canvas_is_refused(self) -> None:
        with self.assertRaises(hk.KitError):
            hk.with_shadow(self.ring, 44.5, size=(379, 379))


class SlotTests(unittest.TestCase):
    def art(self, tone: int) -> pngio.Image:
        image = pngio.Image.blank(32, 32, (tone, tone - 8, tone - 14, 255))
        for y in range(1, 9):
            for x in range(1, 32):
                image.data[(y * 32 + x) * 4:(y * 32 + x) * 4 + 3] = bytes((tone // 2, tone // 2 - 4, tone // 2 - 7))
        for y in range(1, 32):
            for x in range(1, 8):
                image.data[(y * 32 + x) * 4:(y * 32 + x) * 4 + 3] = bytes((tone // 2, tone // 2 - 4, tone // 2 - 7))
        for y in range(32):
            image.data[(y * 32 + 31) * 4:(y * 32 + 31) * 4 + 4] = bytes((200, 185, 140, 255))
        return image

    def test_the_inset_holds_the_shadow_and_the_line_and_leaves_the_middle_open(self) -> None:
        layer = hk.inset_layer([self.art(48), self.art(40), self.art(56)])
        self.assertEqual(layer.pixel(20, 20)[3], 0)
        shadow = layer.pixel(3, 20)
        self.assertEqual(shadow[:3], (0, 0, 0))
        self.assertGreater(shadow[3], 80)               # about half the wood's light is taken
        line = layer.pixel(31, 20)
        self.assertEqual(line[3], 255)
        self.assertLess(abs(line[0] - 200), 12)   # the line keeps its own colour (scaled by the wood's normalisation)

    def test_the_wood_of_one_tone_is_cut_flipped_and_shaded(self) -> None:
        strip = pngio.Image.blank(2880, 150, (40, 30, 20, 255))
        for i in range(5):
            tile = hk.strip_wood(strip, i, 114)
            self.assertEqual((tile.w, tile.h), (114, 114))
        original = pngio.Image.blank(32, 32, (60, 46, 36, 255))
        wood = hk.shaded_wood(hk.strip_wood(strip, 0, 114), original)
        self.assertEqual(wood.pixel(50, 50)[:3], (60, 46, 36))   # the tone is the original's
        self.assertEqual(wood.pixel(50, 50)[3], 255)

    def test_one_transparent_pixel_anywhere_in_the_wood_is_refused_and_never_filled(self) -> None:
        strip = pngio.Image.blank(2880, 150, (40, 30, 20, 255))
        strip.data[(40 * 2880 + 879) * 4 + 3] = 0   # a column the old every-seventh-pixel sample missed
        with self.assertRaises(hk.KitError):
            hk.strip_wood(strip, 0, 126)
        tile = pngio.Image.blank(8, 8, (40, 30, 20, 255))
        tile.data[3] = 0
        shaded = hk.shaded_wood(tile, pngio.Image.blank(32, 32, (60, 46, 36, 255)))
        self.assertTrue(hk.gates(hk.BY_ID["hardware.splslt1"], shaded, (8, 8)))   # the gate sees the hole (and the size)

    def test_a_wood_area_with_an_opening_is_refused(self) -> None:
        strip = pngio.Image.blank(2880, 150, (40, 30, 20, 255))
        for y in range(12, 138):
            for x in range(878, 1004):
                strip.data[(y * 2880 + x) * 4 + 3] = 0
        with self.assertRaises(hk.KitError):
            hk.strip_wood(strip, 0, 126)


class FrameTests(unittest.TestCase):
    def test_blocks_keep_the_flat_colours_and_the_alpha_exact(self) -> None:
        frame = pngio.Image.blank(4, 4, (255, 0, 0, 255))
        for y in range(1, 3):
            for x in range(1, 3):
                frame.data[(y * 4 + x) * 4:(y * 4 + x) * 4 + 4] = bytes((0, 0, 0, 0))
        out = hk.blocks(frame, (24, 24))
        self.assertEqual({out.pixel(x, y) for y in range(24) for x in range(24)}, {(255, 0, 0, 255), (0, 0, 0, 0)})
        self.assertEqual(out.pixel(12, 12)[3], 0)

    def test_the_roller_is_smooth_along_and_crisp_across(self) -> None:
        frame = pngio.Image.blank(20, 20, (170, 171, 171, 255))
        for y in range(20):
            frame.data[(y * 20 + 7) * 4:(y * 20 + 7) * 4 + 3] = bytes((100, 101, 101))
        out = hk.roller(frame, (72, 72))
        self.assertEqual({out.pixel(x, 30)[0] for x in range(72)}, {170, 100})


if __name__ == "__main__":
    unittest.main()
