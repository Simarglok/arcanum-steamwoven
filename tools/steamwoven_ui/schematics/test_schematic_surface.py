"""ARC-UI-2933: tests of schematic_surface.py on synthetic arrays only (no original art). Run with `python3 -B tools/steamwoven_ui/schematics/schematic.py self-test` (private venv)."""
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
import numpy as np  # noqa: E402

from tools.steamwoven_ui.schematics import schematic_surface as s  # noqa: E402


class SchematicSurfaceTests(unittest.TestCase):
    def test_the_sheet_is_cut_by_the_pinned_page_only(self):
        """ARC-UI-6101: today's page master does not stand in for the page the accepted sheet was made with."""
        with tempfile.TemporaryDirectory() as tmp:
            local = Path(tmp)
            (local / "masters").mkdir()
            for path in (local / "wood.png", local / "paper.png", local / "masters" / "fixture.schem_page.png"):
                s.save(np.full((4, 4, 3), 100.0), path)
            with self.assertRaisesRegex(s.SurfaceError, "is missing.*#3474"):
                s.build(local / "wood.png", local / "paper.png", local, local / "out")

    def test_lab_round_trip(self):
        rgb = np.random.default_rng(1).uniform(5, 250, (20, 20, 3))
        self.assertLess(np.abs(s.from_lab(s.to_lab(rgb)) - rgb).max(), 0.5)

    def test_fit_wood_matches_target_mean_and_spread(self):
        wood = np.random.default_rng(2).uniform(20, 120, (60, 60, 3))
        target = {"L_mean": 20.0, "L_std": 7.5, "a_mean": 6.0, "b_mean": 9.0}
        lab = s.to_lab(np.clip(s.fit_wood(wood, target), 0, 255))
        self.assertAlmostEqual(lab[..., 0].mean(), 20.0, delta=0.6)
        self.assertAlmostEqual(lab[..., 1].mean(), 6.0, delta=0.8)

    def test_line_coverage_is_one_unit_wide(self):
        cover = s.coverage(int(60 * s.K), 200.0, (227,))
        self.assertAlmostEqual(cover.sum() / s.K, 1.0, places=6)

    def test_subtract_never_goes_below_zero_and_keeps_alpha(self):
        sheet = np.full((4, 4, 4), 100.0)
        sheet[..., 3] = 200
        grid = np.zeros((4, 4, 4))
        grid[1, :, :3] = 150
        grid[1, :, 3] = 255
        out = s.subtract(sheet, grid)
        self.assertTrue((out[1, :, :3] == 0).all() and (out[0, :, :3] == 100).all() and (out[..., 3] == 200).all())

    def test_ramp_edges_leans_to_the_strip_rows(self):
        strips = np.zeros((2160, 8, 3))
        strips[s.SCREEN_ZONE[1]] = 200
        zone = np.full((1440, 8, 3), 100.0)
        out = s.ramp_edges(zone, strips)
        self.assertAlmostEqual(out[0, 0, 0], 25.0)         # top: 0.75 toward the black row above
        self.assertAlmostEqual(out[-1, 0, 0], 100 * 0.25 + 200 * 0.75)
        self.assertTrue((out[10] == 100).all())

    def test_seam_ratio_flat_is_one_and_a_step_is_large(self):
        flat = np.tile(np.arange(40.0)[:, None, None], (1, 4, 3))
        self.assertAlmostEqual(s.seam_ratio(flat, 20), 1.0, places=3)
        flat[20:] += 50
        self.assertGreater(s.seam_ratio(flat, 20), 10)

    def test_the_background_of_the_plank_is_the_plank_with_the_strips_shade_and_the_tabs_shadow(self):
        from tools.steamwoven_ui.materials import plank
        wood = np.full((1440, 2880, 3), 80.0)
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(plank, "load", return_value=wood), \
                mock.patch.object(s, "kit_screen", return_value=np.full((2160, 2880, 3), 50.0)):
            record = s.plank_background(Path(folder), Path(folder))
            with s.Image.open(Path(folder) / "backdrop.schematic_base.png") as image:
                out = np.asarray(image)
        self.assertEqual(set(record["seams"]), {"y=148", "y=1588"})
        self.assertEqual(out.shape, (1440, 2880, 4))
        self.assertTrue((out[100:1400, :2300, :3] == 80).all())
        self.assertEqual(out[20, 100, 0], 50)                                                   # 0.62 of the light under the upper strip
        self.assertLess(out[700, 2300:2700, 0].min(), 75)                                       # beside the tabs

    def test_tab_shadow_darkens_beside_the_tabs_and_not_far_from_them(self):
        field = s.sample(s.tab_field(), (1440, 2880))
        at = lambda x, y: field[int(y * s.K), int(x * s.K)]
        self.assertAlmostEqual(at(737, 40), s.TAB_SHADOW[3], delta=0.01)          # right of the first tab
        self.assertAlmostEqual(at(715, 59), s.TAB_SHADOW[3], delta=0.02)          # the gap beside the rail
        self.assertLess(at(744, 40), 0.02)                                        # gone 10 units out
        self.assertLess(at(737, 18), 0.02)                                        # offset downwards: none beside the tab's top
        self.assertLess(at(760, 40), 0.001)

    def test_tab_shadow_removes_the_page_shadow_right_of_the_rail_only(self):
        surface = np.full((1440, 2880, 3), 100.0)
        sheet = np.zeros((1374, 1920, 4))
        sheet[..., 3] = 128                                                       # a pure (black) half-strength shadow everywhere
        shaded, page = s.tab_shadow(surface, sheet)
        px = lambda x, y: (int((y - s.PAGE_AT[1]) * s.K), int((x - s.PAGE_AT[0]) * s.K))
        self.assertEqual(page[px(712, 59) + (3,)], 0)
        self.assertEqual(page[px(706, 59) + (3,)], 128)
        self.assertEqual(page[px(712, 10) + (3,)], 128)
        self.assertAlmostEqual(shaded[int(40 * s.K), int(737 * s.K), 0], 100 * (1 - s.TAB_SHADOW[3]), delta=1)

    def test_shade_masters_refuses_missing_same_folder_and_shaded_masters(self):
        with tempfile.TemporaryDirectory() as tmp:
            masters, out = Path(tmp) / "masters", Path(tmp) / "out"
            masters.mkdir()
            with self.assertRaisesRegex(s.SurfaceError, "not found"):
                s.shade_masters(masters, out)
            sheet = np.zeros((1374, 1920, 4))
            sheet[..., 3] = 128
            s.save(np.full((1440, 2880, 3), 100.0), masters / "backdrop.schematic_base.png")
            s.save(sheet, masters / "fixture.schem_paper.png")
            with self.assertRaisesRegex(s.SurfaceError, "must not be"):
                s.shade_masters(masters, masters)
            s.shade_masters(masters, out)
            with self.assertRaisesRegex(s.SurfaceError, "already carries"):
                s.shade_masters(out, Path(tmp) / "again")

    def test_page_tail_clears_the_dark_pixels_below_the_rail_end_once(self):
        px = lambda x, y: (int((y - s.PAGE_AT[1]) * s.K), int((x - s.PAGE_AT[0]) * s.K))
        with tempfile.TemporaryDirectory() as tmp:
            masters, out = Path(tmp) / "masters", Path(tmp) / "out"
            masters.mkdir()
            sheet = np.zeros((1374, 1920, 4))
            sheet[..., 3] = 128
            s.save(sheet, masters / "fixture.schem_paper.png")
            with self.assertRaisesRegex(s.SurfaceError, "not shaded"):
                s.clear_page_tail(masters, out)
            first = Path(tmp) / "first"
            first.mkdir()
            old = sheet.copy()                                                    # a sheet as the first pass (ARC-UI-4352) left it
            old[..., 3] = np.rint(sheet[..., 3] * (1 - s.sheet_shadow(sheet, s.PAGE_FADE_4352)))
            s.save(old, first / "fixture.schem_paper.png")
            s.clear_page_tail(first, out)
            page = np.asarray(s.Image.open(out / "fixture.schem_paper.png"), float)
            self.assertEqual(page[px(714, 383) + (3,)], 0)                        # the column below y 380 right of the rail
            self.assertEqual(page[px(714, 378) + (3,)], 0)
            self.assertEqual(page[px(706, 383) + (3,)], 128)                      # the page's shadow left of the rail's end stays
            self.assertTrue(0 < page[px(714, 387.5) + (3,)] < 128)                # the fade-out of the clearing, the sheet's last rows
            with self.assertRaisesRegex(s.SurfaceError, "no shadow left"):
                s.clear_page_tail(out, Path(tmp) / "again")

    def test_lowpass_uses_only_masked_samples(self):
        values = np.zeros((30, 30, 3))
        values[:, :15] = 200
        mask = np.zeros((30, 30), bool)
        mask[:, :15] = True
        self.assertTrue(np.allclose(s.lowpass(values, mask, 3.0)[:, :, 0], 200, atol=1e-6))


if __name__ == "__main__":
    unittest.main()
