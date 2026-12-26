"""ARC-UI-2929: tests of sheet_backdrop.py on synthetic arrays only (no original art). Run with `python3 -B tools/steamwoven_ui/sheet_backdrop.py self-test` (private venv of schematic.py)."""
import json
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import numpy as np  # noqa: E402
from PIL import Image  # noqa: E402

import sheet_backdrop as s  # noqa: E402

SMALL = (72, 36)     # a 20 x 10 unit plane at 3.6 px per unit


class SheetBackdropTests(unittest.TestCase):
    def test_pages_match_the_kit_manifest(self):
        kit = json.loads((Path(__file__).resolve().parent / "kit.json").read_text())
        rows = {p["id"]: p for p in kit["parts"]}
        for ident in list(s.PAGE_FILES) + [s.BACKDROP]:
            self.assertEqual(rows[ident]["batch"], "BD-B", ident)
            self.assertEqual(rows[ident]["status"], "master", ident)
        for ident in s.PAGE_FILES:
            self.assertEqual(tuple(rows[ident]["size"]), s.PAGE_PX, ident)
        self.assertEqual(tuple(rows[s.BACKDROP]["size"]), s.ZONE)

    def test_build_kit_lists_the_same_parts(self):
        sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
        from tools.steamwoven_ui import build_kit
        self.assertEqual(set(s.PAGE_FILES), set(build_kit.SHEET_PAGES))
        self.assertEqual(s.BACKDROP, build_kit.SHEET_BACKDROP)

    def test_page_px_is_the_page_at_the_master_scale(self):
        self.assertEqual(s.PAGE_PX, (round(s.PAGE_UNITS[0] * s.K), round(s.PAGE_UNITS[1] * s.K)))
        self.assertEqual(s.ZONE, (round(800 * s.K), round(400 * s.K)))

    def test_cov_rect_is_exact_on_the_grid_and_partial_between(self):
        cover = s.cov_rect((36, 72), (1.0, 1.0, 3.0, 2.0))
        self.assertAlmostEqual(cover.sum(), 2 * 1 * s.K * s.K, places=6)
        half = s.cov_rect((36, 72), (0.0, 0.0, 0.5 / s.K, 1.0))
        self.assertAlmostEqual(half[:, 0].max(), 0.5, places=6)

    def test_cov_ellipse_area_and_centre(self):
        cover = s.cov_ellipse((72, 72), 10.0, 10.0, 4.0, 4.0)
        self.assertAlmostEqual(cover.sum(), np.pi * (4 * s.K) ** 2, delta=3.0)
        ys, xs = np.nonzero(cover > 0.5)
        self.assertAlmostEqual((xs.mean() + 0.5) / s.K, 10.0, delta=0.05)
        self.assertAlmostEqual((ys.mean() + 0.5) / s.K, 10.0, delta=0.05)

    def test_pits_are_black_at_the_centres_and_leave_the_wood_alone(self):
        wood = np.full((s.ZONE[1], s.ZONE[0], 3), 90.0)
        out = s.pits(wood)

        def at(x, y):
            return out[int(y * s.K), int(x * s.K)]
        for x, y in [(206.5, 126.0), (349.5, 246.0), (448.0, 154.0), (448.0, 224.0), (620.0, 200.0), (769.0, 36.0), (70.0 - 13, 207.0)]:
            self.assertTrue((at(x, y) == 0).all(), (x, y))
        for x, y in [(10.0, 10.0), (300.0, 104.0), (500.0, 200.0), (741.0, 200.0)]:
            self.assertTrue((at(x, y) == 90).all(), (x, y))

    def test_page_pit_leaves_a_unit_round_the_sheet(self):
        x0, y0, x1, y1 = s.PAGE_PIT
        self.assertEqual((503 - x0, 63 - y0, x1 - (503 + s.PAGE_UNITS[0]), y1 - (63 + s.PAGE_UNITS[1])), (1, 1, 1, 1))

    def test_divider_ratio_has_a_dark_groove_and_a_light_lip_only_between_its_rows(self):
        ratio = s.divider_ratio((int(400 * s.K), int(130 * s.K)))
        row = int(180 * s.K)
        column = ratio[row]
        dark = int(s.DIVIDERS[0] * s.K)
        self.assertLess(column[dark], 0.4)
        self.assertGreater(column[int((s.DIVIDERS[0] + 1.0) * s.K)], 1.1)
        self.assertEqual(ratio[int(10 * s.K), dark], 1.0)     # above the rows nothing is drawn
        self.assertEqual(ratio[row, int(60 * s.K)], 1.0)

    def test_inpaint_fills_the_hole_from_the_surround_only(self):
        image = np.full((40, 40, 3), 50.0)
        image[:, 20:] = 150.0
        mask = np.zeros((40, 40), bool)
        mask[15:25, 15:25] = True
        image[mask] = 0.0
        out = s.inpaint(image, mask)
        self.assertTrue((out[~mask] == image[~mask]).all())
        self.assertGreater(out[mask].min(), 45)
        self.assertLess(out[mask].max(), 155)

    def test_the_missing_shadows_fall_right_and_down_of_the_frames_and_the_tabs(self):
        dark = s.shadow_of(np.zeros((s.ZONE[1], s.ZONE[0])), s.SHEET_SHADOWS, s.K)

        def at(x, y):
            return float(dark[int(y * s.K), int(x * s.K)])
        for x, y in [(300.0, 101.0), (483.0, 80.0), (483.0, 350.0), (300.0, 396.0), (565.0, 49.0), (633.0, 49.0), (701.0, 49.0)]:
            self.assertGreater(at(x, y), 0.2, (x, y))
        for x, y in [(110.0, 90.0), (300.0, 3.0), (12.0, 330.0), (300.0, 268.0), (521.0, 14.0), (300.0, 115.0), (499.5, 330.0)]:
            self.assertLess(at(x, y), 0.06, (x, y))

    def test_the_join_numbers_are_those_of_the_returned_picture(self):
        rng = np.random.default_rng(5)
        plank, strips = rng.uniform(40, 80, (s.ZONE[1], s.ZONE[0], 3)), rng.uniform(40, 80, (2160, s.ZONE[0], 3))
        out, numbers = s.backdrop(plank, strips)
        for key, value in s.ss.seams_in(strips, out).items():
            self.assertAlmostEqual(numbers["seams"][key], value, delta=0.02)

    def test_a_recess_has_a_dark_upper_left_and_a_lit_lower_right_edge(self):
        ratio = s.recess_edges((s.ZONE[1], s.ZONE[0]))
        x0, y0, x1, y1 = s.PAGE_PIT

        def at(x, y):
            return round(float(ratio[int(y * s.K), int(x * s.K)]), 2)
        self.assertEqual((at(x0 - 0.5, 200), at(600, y0 - 0.5), at(x1 + 0.5, 200), at(600, y1 + 0.5)), (0.49, 0.49, 2.05, 2.05))
        self.assertEqual((at(x0 - 1.7, 200), at(600, y0 - 1.7), at(x1 + 1.7, 200), at(600, y1 + 1.7), at(300, 200)), (1, 1, 1, 1, 1))

    def test_punch_leaves_a_black_socket_at_the_original_centre_and_a_flat_surround(self):
        page = np.full((1300, 940, 3), 60.0)
        yy, xx = np.mgrid[0:1300, 0:940]
        page[np.hypot(xx / 4 - 32.5, yy / 4 - 99.0) < 14.0] = 220.0      # a bright pack disc, 0.5 unit off the original's centre
        out = s.punch(page, (32.5, 99.0), s.SKILL_DISC_ERASE, (32.0, 99.0), s.SKILL_DISC_PIT)
        self.assertTrue((out[int(99.0 * 4), int(32.0 * 4)] == 0).all())
        ring = np.hypot(xx / 4 - 32.5, yy / 4 - 99.0)
        zone = (ring > s.SKILL_DISC_PIT + 1.2) & (ring < s.SKILL_DISC_ERASE + 0.3)
        self.assertLess(abs(out[zone] - 60.0).max(), 1.0)                  # no bright remnant of the disc between the pit and the erased circle
        self.assertTrue((out[ring > 20] == 60.0).all())

    def test_skills_tabs_lays_iron_over_the_wells_and_leaves_only_a_hidden_pit(self):
        """ARC-UI-5969: no well, rim or painted shadow round the four group buttons; the pit stays under the button at the original's place and at the viewer's socket."""
        yy, xx = (np.mgrid[:s.PAGE_UNITS[1] * 4, :s.PAGE_UNITS[0] * 4] + 0.5) / 4
        page = np.repeat((60.0 + np.random.default_rng(1).integers(-6, 7, xx.shape))[..., None], 3, -1)
        near = np.zeros(xx.shape, bool)
        for x, y in s.SKILL_TAB_WELLS:
            page[np.hypot(xx - x - 1.5, yy - y - 1.5) < 17.5] = 25.0      # the painted shadow
            page[np.hypot(xx - x, yy - y) < 16.4] = 150.0                  # the light rim
            page[np.hypot(xx - x, yy - y) < 16.0] = 0.0
            near |= np.hypot(xx - x, yy - y) < s.SKILL_TAB_ERASE + 4
        out = s.skills_tabs(page.copy())
        pit = np.zeros(xx.shape, bool)
        for x, y in s.SKILL_TAB_PITS:
            self.assertTrue((out[np.hypot(xx - x, yy - y) < s.SKILL_TAB_PIT - 0.5] == 0).all())
            pit |= np.hypot(xx - x, yy - y) < s.SKILL_TAB_PIT + 0.5
        self.assertGreater(out[~pit & (yy < 60)].min(), 50.0)
        self.assertLess(out[~pit & (yy < 60)].max(), 70.0)
        self.assertTrue((out[~near] == page[~near]).all())
        sockets = {302: (38.12, 34.45), 303: (92.04, 34.35), 304: (146.29, 34.27), 305: (200.38, 34.35)}
        for (x, y), (sx, sy) in zip(s.SKILL_TAB_PITS, sockets.values()):
            self.assertLess(np.hypot(sx - x, sy - y) + s.SKILL_TAB_PIT, 14.5 - 0.3)

    def test_iron_fill_repeats_and_refuses_a_hole_at_the_edge(self):
        image = np.random.default_rng(2).integers(40, 80, (80, 80, 3)).astype(float)
        hole = np.zeros((80, 80), bool)
        hole[35:45, 35:45] = True
        first = s.iron_fill.fill(image, hole, ~hole)
        self.assertTrue((first == s.iron_fill.fill(image, hole, ~hole)).all())
        self.assertFalse((first[hole] == image[hole]).all())
        hole[0, 40] = True
        with self.assertRaises(ValueError):
            s.iron_fill.fill(image, hole, ~hole)

    def test_tab_sockets_are_black_wells_with_no_ring(self):
        plane = np.full((s.ZONE[1], s.ZONE[0], 3), 90.0)
        out = s.tab_sockets(plane)
        for cx, cy in s.TAB_SOCKETS:
            self.assertTrue((out[int(cy * s.K), int(cx * s.K)] == 0).all())
            self.assertTrue((out[int((cy + s.TAB_WELL - 1) * s.K), int(cx * s.K)] == 0).all())
            self.assertTrue((out[int((cy + s.TAB_WELL + 1) * s.K), int(cx * s.K)] == 90).all())    # nothing but wood outside the well: no ring, no shadow
        self.assertEqual(int((out != 90).any(2).sum()), int((out == 0).all(2).sum()) + int(((out != 90).any(2) & ~(out == 0).all(2)).sum()))
        self.assertLess(int(((out != 90).any(2) & ~(out == 0).all(2)).sum()), 3 * 2 * 3.14 * s.TAB_WELL * s.K * 2)   # only the anti-aliased edge of the three discs

    @staticmethod
    def _pack_window(cx: float, cy: float, inner: float, off: tuple[float, float] = (0.6, 1.4)) -> np.ndarray:
        """A synthetic 4 px per unit frame: wood, a 2.5 unit gold ring whose inner edge is `inner`, a dark groove inside it and a blue-grey medallion of radius 42.3 whose centre is `off` from the ring's."""
        yy, xx = np.mgrid[0:1600, 0:3200]
        d = np.hypot((xx + 0.5) / 4 - cx, (yy + 0.5) / 4 - cy)
        dm = np.hypot((xx + 0.5) / 4 - cx - off[0], (yy + 0.5) / 4 - cy - off[1])
        out = np.empty((1600, 3200, 3))
        out[:] = (60.0, 45.0, 35.0)
        out[(d >= inner) & (d < inner + 2.5)] = (200.0, 160.0, 40.0)
        out[d < inner] = (8.0, 8.0, 8.0)
        out[dm < 42.3] = (50.0, 60.0, 80.0)
        return out

    def test_pack_ring_inner_finds_the_ring_centre_and_inner_radius(self):
        cx, cy, r = s.pack_ring_inner(self._pack_window(57.3, 52.6, 46.0))
        self.assertAlmostEqual(cx, 57.3, delta=0.05)
        self.assertAlmostEqual(cy, 52.6, delta=0.05)
        self.assertAlmostEqual(r, 46.0, delta=0.15)
        with self.assertRaises(s.SheetError):
            s.pack_ring_inner(np.full((1600, 3200, 3), 60.0))

    def test_pack_medallion_finds_the_visible_edge_and_its_own_centre(self):
        mx, my, r = s.pack_medallion(self._pack_window(57.3, 52.6, 46.0), (57.3, 52.6, s.LENS_RING_VISIBLE))
        self.assertAlmostEqual(mx, 57.9, delta=0.08)
        self.assertAlmostEqual(my, 54.0, delta=0.08)
        self.assertAlmostEqual(r, 42.3, delta=0.15)
        with self.assertRaises(s.SheetError):
            s.pack_medallion(np.full((1600, 3200, 3), 0.0), (57.3, 52.6, s.LENS_RING_VISIBLE))

    def test_lens_knot_centres_the_medallion_so_the_groove_is_equal_all_round(self):
        plane = np.full((s.ZONE[1], s.ZONE[0], 3), 90.0)
        out, numbers = s.lens_knot(plane, self._pack_window(57.3, 52.6, 46.0))
        self.assertEqual(numbers["scale"], s.KNOT_SCALE)

        def at(dx, dy):
            return out[int((s.LENS_CENTRE[1] + dy) * s.K), int((s.LENS_CENTRE[0] + dx) * s.K)]
        for dx, dy in [(0, 0), (30, 0), (0, -30), (41.5, 0), (-41.5, 0), (0, 41.5), (0, -41.5), (29, 29), (-29, -29)]:
            self.assertTrue(np.allclose(at(dx, dy), (50, 60, 80), atol=2), (dx, dy))        # the medallion fills the same radius on every side
        for dx, dy in [(43.3, 0), (-43.3, 0), (0, 43.3), (0, -43.3)]:
            self.assertTrue(np.allclose(at(dx, dy), (8, 8, 8), atol=3), (dx, dy))           # then the dark groove on every side, no gold, no wood
        for dx, dy in [(45.0, 0), (0, 45.0), (-45.0, 0), (0, -45.0)]:
            self.assertTrue((at(dx, dy) == 90).all(), (dx, dy))                             # nothing beyond the cut: the ring part draws the ring
        covered = (out != 90).any(2)
        ys, xs = np.nonzero(covered)
        self.assertAlmostEqual((xs.mean() + 0.5) / s.K, s.LENS_CENTRE[0], delta=0.03)
        self.assertAlmostEqual((ys.mean() + 0.5) / s.K, s.LENS_CENTRE[1], delta=0.03)
        self.assertFalse((out[..., 0] > 150).any())                                         # none of the pack's gold


if __name__ == "__main__":
    unittest.main()
