"""ARC-UI-4615: the pits' brass rim and shadow re-ruled to the original's numbers (synthetic pictures only, no game pixel)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui.kit import fixtures
from tools.steamwoven_ui.inventory import pit_rim, window_parts
from tools.steamwoven_ui.shared import pngio

PIT = pit_rim.Pit("synthetic", "none", (10, 10, 70, 60), 4, 4, 80, 64)  # 8 px per unit
ORIGINAL = {"rim": {"left": (120.0, 95.0, 50.0), "top": (125.0, 100.0, 50.0), "right": (156.0, 115.0, 66.0), "bottom": (160.0, 120.0, 70.0)}, "darkening": 0.12}


class PitRimTests(unittest.TestCase):
    def test_self_test_passes(self) -> None:
        self.assertEqual(pit_rim.self_test(), 0)

    def test_the_pits_are_the_window_parts_pits_of_the_same_boxes(self) -> None:
        for pit in pit_rim.PITS:
            part = window_parts.BY_ID[pit.ident]
            self.assertEqual((pit.x, pit.y, pit.width, pit.height), (part.x, part.y, part.width, part.height), pit.ident)
            self.assertEqual(part.find, "rect", pit.ident)

    def test_the_rim_is_two_units_and_the_shadow_lies_only_below(self) -> None:
        master = pit_rim._synthetic_master(640, 512, 26, PIT)
        new = pit_rim.build_pit(master, PIT, ORIGINAL)
        got = pit_rim.measure_master(new, PIT)
        for side in pit_rim.SIDES:
            self.assertAlmostEqual(got["thick_units"][side], 2.0, delta=0.2, msg=side)
        self.assertAlmostEqual(got["shadow_below"], 0.12, delta=0.03)
        self.assertLess(got["shadow_right"], 0.01)
        # nothing above or left of the rim: the old master's own shadow and rim are gone
        self.assertEqual(new.pixel(2, 256)[3], 0)
        self.assertEqual(new.pixel(320, 2)[3], 0)

    def test_the_rim_begins_and_ends_where_the_original_s_does(self) -> None:
        """The sub-pixel reading of the master's edges: the outer edge is the ground edge plus two units, the inner is the ground edge, within a tenth of a unit."""
        new = pit_rim.build_pit(pit_rim._synthetic_master(640, 512, 26, PIT), PIT, ORIGINAL)
        got, want = pit_rim.edge_units(new, PIT), pit_rim.expected_edges(PIT)
        for side in pit_rim.SIDES:
            for ours, theirs in zip(got[side], want[side]):
                self.assertAlmostEqual(ours, theirs, delta=0.1, msg=side)

    def test_the_ground_is_the_original_s_rectangle_and_keeps_the_chain(self) -> None:
        master = pit_rim._synthetic_master(640, 512, 26, PIT)
        new = pit_rim.build_pit(master, PIT, ORIGINAL)
        # the original's ground begins at its unit 10 (px 48), the synthetic old one 3 px later: the strip between is black, not brass
        self.assertEqual(new.pixel(48 + 1, 256)[:4], (0, 0, 0, 255))
        self.assertEqual(new.pixel(int((70 - 4) * 8 - 3 - 25), 256)[:3], (150, 110, 60))

    def test_each_side_takes_the_original_s_mean_colour(self) -> None:
        master = pit_rim._synthetic_master(640, 512, 26, PIT)
        got = pit_rim.measure_master(pit_rim.build_pit(master, PIT, ORIGINAL), PIT)
        for side, target in ORIGINAL["rim"].items():
            for c in range(3):
                self.assertAlmostEqual(got["rim"][side][c], target[c], delta=8.0, msg=f"{side} {c}")

    def test_a_highlight_across_the_old_rim_does_not_reach_the_new_one(self) -> None:
        master = pit_rim._synthetic_master(640, 512, 26, PIT)
        # a bright line along the outer half of the old bottom rim, as the HD frame's bevel has
        bottom = int(pit_rim.locate_old(master).inner["bottom"])
        for y in range(bottom + 13, bottom + 20):
            for x in range(master.w):
                if master.pixel(x, y)[:3] == (90, 65, 35):
                    master.data[(y * master.w + x) * 4:(y * master.w + x) * 4 + 3] = bytes((180, 130, 70))
        new = pit_rim.build_pit(master, PIT, ORIGINAL)
        # the new rim's rows from just past the ground to just short of its outer edge: 8 px per unit, ground ends at unit 60
        rows = [new.pixel(320, y)[:3] for y in range((60 - 4) * 8 + 1, (60 - 4) * 8 + 15)]
        for c in range(3):
            self.assertLess(max(row[c] for row in rows) - min(row[c] for row in rows), 4, msg=f"channel {c}: {rows}")
            self.assertAlmostEqual(rows[len(rows) // 2][c], ORIGINAL["rim"]["bottom"][c], delta=4)

    def test_a_table_rectangle_that_is_no_pit_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            frame = pngio.Image.blank(100, 100, (74, 57, 49, 255))  # wood only
            Path(folder, "none").mkdir()
            pngio.write(Path(folder, "none", "f0.png"), frame)
            with self.assertRaisesRegex(ValueError, "not brass"):
                pit_rim.read_original(pit_rim.Pit("synthetic", "none", (20, 20, 80, 80), 10, 10, 80, 80), Path(folder))

    def test_a_master_with_no_pit_is_refused(self) -> None:
        with self.assertRaises(ValueError):
            pit_rim.locate_old(pngio.Image.blank(60, 60, (0, 0, 0, 255)))

    def test_the_cut_fixtures_stay_cut(self) -> None:
        for pit in pit_rim.PITS:
            self.assertTrue(fixtures.BY_ID[pit.ident].cut)


if __name__ == "__main__":
    unittest.main()
