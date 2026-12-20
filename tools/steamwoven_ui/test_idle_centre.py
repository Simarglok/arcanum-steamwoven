"""ARC-UI-5008: tests of the idle-state centre estimator of the schematic page arrows (`idle_centre`): the planted-shift bound, the crop and table helpers."""
from __future__ import annotations

import os
import tempfile
import unittest
from pathlib import Path

from . import idle_centre as ic
from . import pngio


class PlantedShiftTests(unittest.TestCase):
    def check(self, size: str, arrow: str) -> None:
        rows = ic.planted_errors(ic.SIZES[size], arrow, planted=((0.1, 0.0), (0.0, 0.2), (-0.2, 0.1)), phases=((0.0, 0.0), (0.4, 0.9)))
        worst = max(r[2] for r in rows)
        self.assertLessEqual(worst, ic.SIZE_BOUND[size], f"{size} {arrow}: {rows}")

    def test_left_arrow_at_2560(self) -> None:
        self.check("2560x1440", "schm_larrow")

    def test_right_arrow_at_1920(self) -> None:
        self.check("1920x1080", "schm_rarrow")

    def test_right_arrow_at_1024_within_its_documented_limit(self) -> None:
        self.check("1024x768", "schm_rarrow")

    def test_whole_self_test_passes(self) -> None:
        ok, lines = ic.self_test()
        self.assertTrue(ok, lines)

    def test_window_origin_is_rounded_like_the_view(self) -> None:
        # SteamwovenWindowZone.Body rounds half away from zero: y 98, 74, 52 (41 s = 98.4, 73.8, 52.48), x 320, 240, 0.
        for size, want in (("2560x1440", (320, 98)), ("1920x1080", (240, 74)), ("1024x768", (0, 52))):
            self.assertEqual(ic.window_origin(int(size.split("x")[0]), ic.SIZES[size]), want, size)

    def test_zero_shift_reads_zero(self) -> None:
        s = ic.SIZES["2560x1440"]
        base = ic.render_luma("schm_larrow", s, phase=(0.3, 0.6), sub=8)
        mask = ic.outline_mask("schm_larrow", s, (len(base[0]), len(base)), (0.3, 0.6))
        self.assertEqual(ic.ink_shift(base, base, s, mask), (0.0, 0.0))

    def test_flat_page_has_no_ink_to_fit(self) -> None:
        s = ic.SIZES["2560x1440"]
        flat = [[170.0] * 49 for _ in range(59)]
        mask = ic.outline_mask("schm_larrow", s, (49, 59), (0.0, 0.0))
        with self.assertRaises(ic.IdleError):
            ic.ink_shift(flat, flat, s, mask)


class FrameTests(unittest.TestCase):
    def test_crop_outside_the_frame_is_an_error(self) -> None:
        small = pngio.Image.blank(10, 10, (0, 0, 0, 255))
        with self.assertRaises(ic.IdleError):
            ic.luma_crop(small, 5, 5, 10, 10)

    def test_missing_frames_are_rows_with_an_error(self) -> None:
        with tempfile.TemporaryDirectory() as d:
            rows = ic.measure(Path(d), sizes=("2560x1440",), states=("idle",))
        self.assertEqual(len(rows), 2)
        self.assertTrue(all("error" in r for r in rows))

    def test_table_flags_a_cell_over_the_limit(self) -> None:
        text = ic.table([{"size": "2560x1440", "side": "previous", "state": "idle", "shift": (0.2, 0.0)}, {"size": "2560x1440", "side": "next", "state": "idle", "shift": (0.01, -0.02)}])
        lines = text.splitlines()
        self.assertIn("over", lines[2])
        self.assertNotIn("over", lines[3])

    def test_shift_luma_moves_a_ramp_and_repeats_the_edge(self) -> None:
        ramp = [[float(x) for x in range(6)] for _ in range(3)]
        moved = ic.shift_luma(ramp, 1.5, 0.0)
        self.assertAlmostEqual(moved[1][3], 1.5)
        self.assertAlmostEqual(moved[1][0], 0.0)

    def test_planted_table_flags_a_cell_over_the_limit(self) -> None:
        row = {"size": "1024x768", "side": "previous", "state": "idle", "planted": 0.2}
        text = ic.planted_table([{**row, "read": (0.118, 0.143)}, {**row, "read": (0.19, 0.21)}, {**row, "error": "no frame"}])
        lines = text.splitlines()
        self.assertIn("over", lines[2])
        self.assertNotIn("over", lines[3])
        self.assertIn("no frame", lines[4])


@unittest.skipUnless(os.environ.get("ARC_IDLE_FRAMES"), "opt-in: ARC_IDLE_FRAMES = folder of the kit smoke's faces frames (not in git)")
class RealFramePlantedShiftTests(unittest.TestCase):
    """ARC-DEV-5068, AC1: a shift of 0.2 unit planted into the kit's crop of real frames reads back within `REAL_FRAME_BOUND` of its size at each size (the documented bound of the module doc)."""

    def test_planted_shift_reads_back_within_the_documented_bound(self) -> None:
        rows = ic.planted_measure(Path(os.environ["ARC_IDLE_FRAMES"]))
        self.assertTrue(rows)
        for r in rows:
            self.assertNotIn("error", r, r)
            err = max(abs(r["read"][0] - r["planted"]), abs(r["read"][1] - r["planted"]))
            self.assertLessEqual(err, ic.REAL_FRAME_BOUND[r["size"]], f"{r['size']} {r['side']} {r['state']}: read {r['read']}")


if __name__ == "__main__":
    unittest.main()
