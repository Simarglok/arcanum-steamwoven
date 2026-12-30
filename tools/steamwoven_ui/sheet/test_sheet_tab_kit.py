"""ARC-UI-4488: the sheet tabs' ringless domes and their ring part, on synthetic pictures only."""
from __future__ import annotations

import math
import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui.checks import centring_check
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.controls import ring_retone
from tools.steamwoven_ui.sheet import sheet_tab_kit as stk
from tools.steamwoven_ui.controls.test_ring_retone import synthetic


def plate(offset: float = 0.0, size: int = 138) -> pngio.Image:   # 138 px is the master; a smaller one keeps the proportions (the tests are pure Python)
    """A round plate of the kind of the generated one: a dark dome, a lit rim 4 px wide and a ragged alpha edge (radius 67.6 to 68.9); `offset` pushes the dome to the right."""
    image = pngio.Image.blank(size, size)
    mid, k = size / 2, size / 138
    for y in range(size):
        for x in range(size):
            px, py = x + 0.5 - mid, y + 0.5 - mid
            r = math.hypot(px, py)
            edge = (68.2 + 0.6 * math.sin(math.atan2(py, px) * 5)) * k
            if r > edge:
                continue
            d = math.hypot(px - offset * k, py)
            if d < 60 * k:
                colour = (30, 28, 12)
            elif d < 64 * k:
                colour = (140, 135, 110)
            else:
                colour = (60, 55, 30)
            image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*colour, 255))
    return image


class SheetTabKitTests(unittest.TestCase):
    def test_the_three_sockets_stand_alike_half_a_unit_right_of_their_arts_middle(self) -> None:
        self.assertEqual((0.5, 0.0), stk.socket_offset())
        self.assertEqual(stk.TAB_MASTER, round(stk.TAB_UNITS * ring_retone.PER_UNIT / 6) * 6)   # 39 x 3.6 = 140.4 on the 6 px grid

    def test_the_cut_is_one_smooth_circle_with_a_pixel_wide_edge(self) -> None:
        source = plate(size=70)
        cut = stk.clip_circle(source)
        mid, radius = cut.w / 2, stk.CUT_RADIUS * 70 / stk.TAB_MASTER
        for y in range(cut.h):
            for x in range(cut.w):
                r = math.hypot(x + 0.5 - mid, y + 0.5 - mid)
                if r < radius - 1.0 and source.pixel(x, y)[3]:
                    self.assertEqual(255, cut.pixel(x, y)[3], (x, y))
                elif r > radius + 1.0:
                    self.assertEqual(0, cut.pixel(x, y)[3], (x, y))

    def test_the_dome_plate_has_its_dome_on_the_middle_and_a_smooth_edge(self) -> None:
        made = stk.dome_plate(plate(offset=1.2, size=70))
        circle = centring_check.face_circle(made)
        assert circle is not None
        self.assertAlmostEqual(0.0, circle[0] - made.w / 2, delta=0.1)
        self.assertAlmostEqual(0.0, circle[1] - made.h / 2, delta=0.1)
        self.assertAlmostEqual(stk.CUT_RADIUS * 70 / stk.TAB_MASTER - 0.5, circle[2], delta=0.6)   # the fit reads the edge pixels' centres, half a pixel inside the cut
        dome = centring_check.visible_dome(made)
        assert dome is not None
        self.assertLess(math.hypot(dome[0] - made.w / 2, dome[1] - made.h / 2), 0.4)

    def test_the_shrink_scales_radii_and_the_rim_follows_the_original_profile(self) -> None:
        source = plate(size=70)
        small = stk.shrink(source, 0.9)
        mid = 35.0
        # the lit rim (4 px wide at 60 px of 138, i.e. 26 px of 70) now stands at 0.9 of its radius
        def rim_radius(image: pngio.Image) -> float:
            best = max(((sum(image.pixel(x, y)[:3]), math.hypot(x + 0.5 - mid, y + 0.5 - mid)) for y in range(70) for x in range(70) if image.pixel(x, y)[3] and math.hypot(x + 0.5 - mid, y + 0.5 - mid) < 31), key=lambda t: t[0])
            return best[1]
        self.assertAlmostEqual(rim_radius(source) * 0.9, rim_radius(small), delta=1.2)
        target = {15.75 + 0.5 * k: 60.0 for k in range(8)}
        matched = stk.match_rim(source, target)
        own = stk.luma_by_radius(matched, (35.0, 35.0), 70 / stk.TAB_UNITS, stk.RIM_FROM, stk.RIM_TO)
        self.assertTrue(all(abs(v - 60.0) < 12 for k, v in own.items() if k >= 18.5), own)
        self.assertEqual(bytes(source.data[3::4]), bytes(matched.data[3::4]))

    def test_an_overlay_is_clipped_to_the_new_plate(self) -> None:
        idle = plate(offset=1.2, size=70)
        new = stk.dome_plate(idle)
        over = pngio.Image.blank(70, 70)
        for i in range(0, len(over.data), 4):
            over.data[i:i + 4] = bytes((200, 40, 40, 180))
        made = stk.overlay(over, idle, new)
        self.assertEqual(0, made.pixel(0, 0)[3])
        self.assertLessEqual(made.pixel(35, 35)[3], 180)
        self.assertTrue(all(made.pixel(x, y)[3] <= new.pixel(x, y)[3] for y in range(70) for x in range(70)))

    def test_the_ring_follows_the_target_and_keeps_its_alpha(self) -> None:
        pre = synthetic()
        target = {str(k): 140.0 - abs(k - 215) for k in range(186, 270)}
        made = stk.ring(pre, target)
        self.assertEqual((pre.w, pre.h), (made.w, made.h))
        mean = ring_retone.radial_mean(made)
        for k in (215, 235):
            self.assertAlmostEqual(target[str(k)], mean[k], delta=12.0, msg=str(k))

    def test_the_seam_is_drawn_only_in_the_glare_sector_and_on_by_default(self) -> None:
        self.assertEqual(0.0, stk.seam_depth(0.0))
        self.assertEqual(0.0, stk.seam_depth(100.0))
        self.assertEqual(0.0, stk.seam_depth(-62.0))
        self.assertAlmostEqual(stk.SEAM_CORE, stk.seam_depth(-135.0), places=6)
        self.assertEqual(0.0, stk.seam_depth(-75.0))
        self.assertGreater(stk.seam_depth(-165.0), stk.SEAM_CORE)
        self.assertLessEqual(stk.seam_depth(-165.0), stk.SEAM_DEPTH)
        self.assertLess(stk.seam_depth(-90.0), stk.SEAM_CORE)
        pre = synthetic()
        target = {str(k): 140.0 - abs(k - 215) for k in range(186, 270)}
        plain = stk.ring(pre, target, with_seam=False)
        seamed = stk.ring(pre, target)
        self.assertEqual(plain.data[3::4], seamed.data[3::4])
        self.assertEqual(seamed.data, stk.ring(pre, target, with_seam=True).data)
        self.assertNotEqual(plain.data, seamed.data)
        mid = stk.seam(plain)
        cx, cy = ring_retone.OPENING
        probed = 0
        for angle, radius, dark in ((-135.0, stk.SEAM_RADIUS, True), (-135.0, stk.SEAM_RADIUS + 3.0, False), (0.0, stk.SEAM_RADIUS, False)):
            x = int(cx + radius * ring_retone.PER_UNIT * math.cos(math.radians(angle)))
            y = int(cy + radius * ring_retone.PER_UNIT * math.sin(math.radians(angle)))
            if 0 <= x < plain.w and 0 <= y < plain.h and plain.pixel(x, y)[3] > 0:
                self.assertEqual(dark, mid.pixel(x, y)[:3] != plain.pixel(x, y)[:3] and sum(mid.pixel(x, y)[:3]) < sum(plain.pixel(x, y)[:3]))
                probed += 1
        self.assertGreater(probed, 0)

    def test_masters_of_the_three_tabs_are_measured(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for name in stk.NAMES:
                pngio.write(root / f"plate.{name}.png", stk.clip_circle(plate()))
            lines = stk.measure(root)
        self.assertEqual(3, len(lines))
        self.assertTrue(all("dome" in line for line in lines), lines)


class PolarRetoneTests(unittest.TestCase):
    def test_a_ring_is_scaled_to_the_target_by_radius_and_angle(self) -> None:
        image = pngio.Image.blank(198, 192)
        for y in range(192):
            for x in range(198):
                r = math.hypot(x + 0.5 - ring_retone.OPENING[0], y + 0.5 - ring_retone.OPENING[1]) / ring_retone.PER_UNIT
                if 18.6 <= r <= 25.0:
                    image.data[(y * 198 + x) * 4:(y * 198 + x) * 4 + 4] = bytes((100, 100, 100, 255))
        table = [[50.0 + (40.0 if j < 12 else 0.0) for j in range(stk.POLAR_SECTORS)] for _ in range(stk.POLAR_RINGS)]
        out = stk.angular(image, table)
        have = stk.polar_mean(out)
        # sectors 3 (angles from the left: the upper left) and 18 (the right, lower): 90 and 50 luma
        self.assertAlmostEqual(have[12][3], 90.0, delta=6.0)
        self.assertAlmostEqual(have[12][18], 50.0, delta=6.0)
        # beyond the retone's end the picture is as it was
        self.assertEqual(image.pixel(197, 96), out.pixel(197, 96))

    def test_the_softened_table_keeps_a_constant_and_spreads_a_step(self) -> None:
        flat = stk.soften([[40.0] * stk.POLAR_SECTORS for _ in range(stk.POLAR_RINGS)])
        self.assertAlmostEqual(flat[10][5], 40.0, places=6)
        step = stk.soften([[0.0 if k < 18 else 100.0] * stk.POLAR_SECTORS for k in range(stk.POLAR_RINGS)])
        self.assertLess(step[16][0], step[18][0])
        self.assertGreater(step[18][0], 40.0)

    def test_the_pressed_rim_is_dimmed_to_the_goal_and_never_lightened(self) -> None:
        """ARC-UI-4404: a bright rim under a black overlay reads the goal after the dimming; where the goal is brighter nothing changes; the colour is kept."""
        idle = plate(size=138)
        over = pngio.Image.blank(138, 138)
        for i in range(0, len(over.data), 4):
            over.data[i:i + 4] = bytes((0, 0, 0, 40))
        rings, sectors = int(round((stk.PRESSED_TO - stk.PRESSED_FROM) / stk.PRESSED_STEP)), stk.PRESSED_SECTORS
        goal = [[30.0] * rings for _ in range(sectors)]
        made = stk.pressed_rim(over, idle, goal)
        composite = pngio.Image(138, 138, bytearray(idle.data), True)
        for i in range(0, len(composite.data), 4):
            a = made.data[i + 3] / 255.0
            composite.data[i:i + 3] = bytes(int(round(idle.data[i + k] * (1 - a))) for k in range(3))
        own = stk.rim_table(composite, (69.0, 69.0), 138 / stk.TAB_UNITS)
        self.assertTrue(all(own[s][k] <= 40.0 for s in range(sectors) for k in range(rings) if own[s][k] >= 0))
        self.assertTrue(all(made.data[i + 3] >= over.data[i + 3] for i in range(0, len(made.data), 4)))
        self.assertTrue(all(made.data[i:i + 3] == over.data[i:i + 3] for i in range(0, len(made.data), 4)))
        bright = stk.pressed_rim(over, idle, [[500.0] * rings for _ in range(sectors)])
        self.assertEqual(bytes(over.data), bytes(bright.data))


class RimAndSocketTests(unittest.TestCase):
    def test_the_original_rim_table_reads_a_ridge_at_the_upper_left_only(self) -> None:
        """ARC-UI-4851: three synthetic 39 px frames, a lit ridge 1 px wide at 17.5 units over the angles of the upper left, nothing at the top."""
        with tempfile.TemporaryDirectory() as tmp:
            for folder in stk.FRAMES:
                frame = pngio.Image.blank(39, 39)
                for y in range(39):
                    for x in range(39):
                        dx, dy = x + 0.5 - stk.ORIGINAL_CENTRE[0], y + 0.5 - stk.ORIGINAL_CENTRE[1]
                        r, angle = math.hypot(dx, dy), math.degrees(math.atan2(dy, dx))
                        value = 200 if abs(r - 17.5) < 0.6 and abs(angle + 135) < 25 else 40
                        frame.data[(y * 39 + x) * 4:(y * 39 + x) * 4 + 4] = bytes((value, value, value, 255))
                (Path(tmp) / folder).mkdir()
                pngio.write(Path(tmp) / folder / "f0.png", frame)
            table = stk.original_rim_polar(Path(tmp))
        ridge = int((17.5 - stk.RIM_POLAR_FROM) / stk.RIM_POLAR_STEP)
        upper_left, top = 3, 5      # the sectors centred at -127.5 and -97.5 degrees from the left turning with y down: indices from the left
        self.assertGreater(table[ridge][upper_left], 120.0)
        self.assertLess(table[ridge][top + 4], 60.0)

    def test_the_polar_match_brings_each_sector_to_the_goal(self) -> None:
        plate_image = stk.clip_circle(plate(size=70))
        goal = [[60.0 + (80.0 if j < 6 else 0.0) for j in range(stk.RIM_POLAR_SECTORS)] for _ in range(stk.RIM_POLAR_BINS)]
        matched = stk.match_rim_polar(plate_image, goal)
        have = stk.plate_rim_table(matched)
        k = int((17.6 - stk.RIM_POLAR_FROM) / stk.RIM_POLAR_STEP)   # the synthetic plate's lit rim stands at 17.5 to 18.5 units
        self.assertAlmostEqual(have[k][2], 140.0, delta=20.0)
        self.assertAlmostEqual(have[k][15], 60.0, delta=12.0)
        self.assertEqual(bytes(plate_image.data[3::4]), bytes(matched.data[3::4]))

    def test_the_pressed_goal_follows_a_narrow_ridge_by_the_fine_bins(self) -> None:
        """ARC-UI-4956: three synthetic pressed frames with a lit ridge 1 px wide at 17.5 units at the upper left; the table's fine bin at the ridge reads it, the bins beside it do not."""
        with tempfile.TemporaryDirectory() as tmp:
            for folder in stk.FRAMES:
                frame = pngio.Image.blank(39, 39)
                for y in range(39):
                    for x in range(39):
                        dx, dy = x + 0.5 - stk.ORIGINAL_CENTRE[0], y + 0.5 - stk.ORIGINAL_CENTRE[1]
                        value = 120 if abs(math.hypot(dx, dy) - 17.5) < 0.5 and abs(math.degrees(math.atan2(dy, dx)) + 135) < 20 else 20
                        frame.data[(y * 39 + x) * 4:(y * 39 + x) * 4 + 4] = bytes((value, value, value, 255))
                (Path(tmp) / folder).mkdir()
                pngio.write(Path(tmp) / folder / f"f{stk.PRESSED_FRAME}.png", frame)
            table = stk.original_pressed_table(Path(tmp))
        upper_left = 3     # 15 degree sectors from the left: -135 degrees
        ridge = int((17.5 - stk.PRESSED_FROM) / stk.PRESSED_STEP)
        self.assertEqual(24, stk.PRESSED_SECTORS)
        self.assertGreater(table[upper_left][ridge], 70.0)
        self.assertLess(table[upper_left][ridge - 8], 40.0)
        self.assertLess(table[upper_left + 9][ridge], 40.0)

    def test_the_brass_top_arc_takes_the_targets_colour_and_the_white_is_left_to_its_own_blend(self) -> None:
        """ARC-UI-4956: a bin of luma 111 (below ARC_FROM) with the table's blue at half the red is coloured; a dark bin is not."""
        image = pngio.Image.blank(198, 192)
        for y in range(192):
            for x in range(198):
                image.data[(y * 198 + x) * 4:(y * 198 + x) * 4 + 4] = bytes((130, 112, 90, 255))
        brass = (140.0, 106.0, 57.0)
        tables = [[[brass[c] if 21.0 < 18.0 + 0.25 * k < 23.0 else 20.0 for j in range(6)] for k in range(stk.POLAR_RINGS)] for c in range(3)]
        made = stk.chroma(image, tables, 1.0)
        k = int(round(22.0 * ring_retone.PER_UNIT))
        x, y = int(ring_retone.OPENING[0] + k), int(ring_retone.OPENING[1])
        r, g, b, _ = made.pixel(x, y)
        self.assertLess(b, 75)
        self.assertGreater(r, g)
        far = int(ring_retone.OPENING[0]) + int(19.5 * ring_retone.PER_UNIT)
        self.assertEqual(image.pixel(far, int(ring_retone.OPENING[1])), made.pixel(far, int(ring_retone.OPENING[1])))

    def test_a_plate_is_moved_so_that_its_visible_dome_stands_on_the_middle(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for name in stk.NAMES:
                for suffix in ("", "_hover", "_pressed"):
                    pngio.write(root / f"plate.{name}{suffix}.png", stk.clip_circle(plate(offset=0.8, size=70), 34.6))
            moved, move = stk.to_socket(root)
        self.assertGreater(move[0], 0.3)      # the dome stands right of the middle
        self.assertAlmostEqual(0.0, move[1], delta=0.3)
        for name in stk.NAMES:
            dome = centring_check.visible_dome(moved[f"plate.{name}"])
            assert dome is not None
            self.assertLess(math.hypot(dome[0] - 35.0, dome[1] - 35.0), 0.3)
        self.assertEqual(9, len(moved))

    def test_the_white_arc_takes_the_targets_colour_and_leaves_the_rest(self) -> None:
        image = pngio.Image.blank(198, 192)
        for y in range(192):
            for x in range(198):
                r = math.hypot(x + 0.5 - ring_retone.OPENING[0], y + 0.5 - ring_retone.OPENING[1]) / ring_retone.PER_UNIT
                if 18.6 <= r <= 25.0:
                    image.data[(y * 198 + x) * 4:(y * 198 + x) * 4 + 4] = bytes((240, 208, 140, 255))
        warm_white = (235.0, 232.0, 201.0)
        tables = [[[warm_white[c] if 22.0 < 18.0 + 0.25 * k < 22.8 else 60.0 for j in range(stk.POLAR_SECTORS)] for k in range(stk.POLAR_RINGS)] for c in range(3)]
        made = stk.chroma(image, tables, 1.0)
        k = int(round((22.4 * ring_retone.PER_UNIT)))
        x, y = int(ring_retone.OPENING[0] + k), int(ring_retone.OPENING[1])
        r, g, b, _ = made.pixel(x, y)
        self.assertGreater(b, 175)      # bluer: 140 before, the target's ratio of blue to luma at the pixel's own luma
        self.assertGreaterEqual(g, 208)
        self.assertLess(r, 240)
        self.assertEqual(image.pixel(197, 96), made.pixel(197, 96))
        self.assertEqual(image.pixel(int(ring_retone.OPENING[0]) + int(20.0 * ring_retone.PER_UNIT), int(ring_retone.OPENING[1])), made.pixel(int(ring_retone.OPENING[0]) + int(20.0 * ring_retone.PER_UNIT), int(ring_retone.OPENING[1])))


def profile_luma(r: float, floor: float = 12.0) -> float:
    """A synthetic ring profile by radius in units: a dark gap (10) at 19.5, the inner piece's peak (50) at 21.5, a dip (15) at 23, the outer piece's peak (33) at 24.5 and its fall to `floor` at 26.5 (the half rise stands at 20.5, the half fall at 25.5 for a floor of 13)."""
    points = [(17.5, 40.0), (19.5, 10.0), (21.5, 50.0), (23.0, 15.0), (24.5, 33.0), (26.5, floor), (30.0, floor)]
    for (r0, v0), (r1, v1) in zip(points, points[1:]):
        if r0 <= r <= r1:
            return v0 + (v1 - v0) * (r - r0) / (r1 - r0)
    return points[-1][1]


def synthetic_ring(k: float = 1.0) -> pngio.Image:
    """The ring master's size times `k` (198 x 192 px, 3.6 px a unit at k = 1), the profile above as grey over its opening, opaque to 26 units and fading to 26.5; beyond it nothing."""
    w, h = int(198 * k), int(192 * k)
    image = pngio.Image.blank(w, h)
    cx, cy = stk.RING_OPENING[0] * k, stk.RING_OPENING[1] * k
    for y in range(h):
        for x in range(w):
            r = math.hypot(x + 0.5 - cx, y + 0.5 - cy) / (ring_retone.PER_UNIT * k)
            alpha = 255 if r <= 26.0 else max(0, int(255 * (26.5 - r) / 0.5))
            v = int(round(profile_luma(r) if alpha else 0))
            image.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((v, v, v, alpha))
    return image


class RingWidthTests(unittest.TestCase):
    """#5017: the visible ring width of the part over black, and the render reading that a light floor spoils."""

    def test_edges_of_a_profile_on_a_dark_floor(self) -> None:
        radii = [17.5 + 0.05 * k for k in range(200)]
        inner, outer, peak = stk.ring_edges(radii, [profile_luma(r, 13.0) for r in radii])
        self.assertAlmostEqual(inner, 20.5, delta=0.1)
        self.assertAlmostEqual(outer, 25.5, delta=0.1)
        self.assertAlmostEqual(peak, 50.0, delta=2.0)

    def test_a_light_floor_moves_the_render_reading_but_not_the_layer(self) -> None:
        radii = [17.5 + 0.05 * k for k in range(200)]
        dark = stk.ring_edges(radii, [profile_luma(r, 13.0) for r in radii])
        light = stk.ring_edges(radii, [max(profile_luma(r, 13.0), 30.0) for r in radii])   # wood behind the ring that is lighter than the outer piece's fall
        self.assertGreater(abs(light[1] - dark[1]), 0.5)
        # the part's own size differs from its drawn rect, so `scale` and the opening scaling are exercised
        for k, rect, ppu in ((1.0, (198.0, 192.0), ring_retone.PER_UNIT), (2.0, (198.0, 192.0), ring_retone.PER_UNIT), (0.5, (198.0, 192.0), ring_retone.PER_UNIT), (2.0, (99.0, 96.0), ring_retone.PER_UNIT / 2)):
            part = synthetic_ring(k)
            inner, outer, width = stk.ring_width_over_black(part, rect, ppu)
            self.assertAlmostEqual(inner, 20.5, delta=0.15, msg=str((k, rect)))
            self.assertAlmostEqual(outer, 26.0, delta=0.2, msg=str((k, rect)))   # over black the fade of the alpha (26.0 to 26.5 units) takes the part below the floor of 12, so the half fall stands at 26.0
            self.assertAlmostEqual(width, 5.5, delta=0.3, msg=str((k, rect)))

    def test_opening_constants_match_the_composer(self) -> None:
        self.assertEqual(stk.composer_opening(), stk.RING_OPENING)


if __name__ == "__main__":
    unittest.main()
