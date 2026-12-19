"""ARC-UI-4953: the reflection meter and the cycle arrows' centring on synthetic domes (a dark disc in a brass ring, a pale arc on its upper left)."""
from __future__ import annotations

import contextlib
import io
import math
import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui import centring_check, pngio, reflection_meter as rm

W, H = 800, 600        # 1 px a unit: the square is one pixel, the cell grid is the pixel grid
SIZE = "800x600"


def frame(side: str = "left", dy: int = 0, dx: int = 0, arc: int = 180, dome_dx: int = 0) -> pngio.Image:
    """A frame of the follower's barter window: brass round a dark dome (radius 11 px), a notch in the brass (so a match is unambiguous), and the arc, a 2 px wide pale curve 8 px from the dome's centre in its upper left."""
    image = pngio.Image(W, H, bytearray(b"\xdc\xdc\xdc\xff" * W * H))
    cx = rm.CORNER[side][0] + rm.DOME[0] + dx
    cy = rm.CORNER[side][1] + rm.DOME[1] + dy
    for y in range(int(cy) - 16, int(cy) + 16):
        for x in range(int(cx) - 16, int(cx) + 16):
            u, v = x + 0.5 - cx, y + 0.5 - cy
            r = math.hypot(u, v)
            if r <= 11:
                colour = (30, 30, 30)
                if u < 0 and v < 0 and 7.5 <= r <= 8.5 and abs(abs(u) - abs(v)) < 4:
                    colour = (arc, arc, arc)
                x2 = x + dome_dx
            elif r <= 15 and not (u > 9 and abs(v) < 2):
                colour, x2 = (200, 160, 60), x
            else:
                continue
            if r <= 11:
                x2 = x + dome_dx
            else:
                x2 = x
            i = (y * W + x2) * 4
            image.data[i:i + 4] = bytes((*colour, 255))
    return image


def write_set(folder: Path, original: dict, kit: dict) -> None:
    for tag, args in (("legacy", original), ("kit", kit)):
        for side in rm.SIDES:
            for state in rm.STATES:
                pngio.write(rm.frame_path(folder, "c", tag, SIZE, side, state), frame(side, **args))


class ReflectionMeterTest(unittest.TestCase):
    def test_the_peak_is_the_arcs_brightest_square_and_the_dome_alone_reads_dark(self):
        luma = rm.luma_plane(frame(arc=180))
        value, _ = rm.peak(luma, W, H, "left")
        self.assertAlmostEqual(value, 180.0, delta=0.5)
        self.assertLess(rm.peak(rm.luma_plane(frame(arc=30)), W, H, "left")[0], 31.0)

    def test_the_peak_is_read_in_the_upper_left_quarter_of_the_region_only(self):
        image = frame(arc=30)
        i = (int(rm.CORNER["left"][1] + rm.DOME[1] + 8) * W + int(rm.CORNER["left"][0] + rm.DOME[0] + 2)) * 4      # a bright pixel in the lower right
        image.data[i:i + 3] = b"\xff\xff\xff"
        self.assertLess(rm.peak(rm.luma_plane(image), W, H, "left")[0], 31.0)

    def test_the_square_side_is_a_unit_rounded_to_pixels(self):
        self.assertEqual([rm.square_side(2560, 1440), rm.square_side(1920, 1080), rm.square_side(1024, 768), rm.square_side(800, 600)], [2, 2, 1, 1])

    def test_the_window_shift_is_found_from_the_brass_ring(self):
        self.assertEqual(rm.window_shift(frame(), frame(dy=17, dx=2), "left"), (2, 17))

    def test_the_kit_is_read_in_its_lowered_window(self):
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            write_set(folder, {"arc": 180}, {"arc": 176, "dy": 20})
            rows = rm.measure(folder, "c", (SIZE,))
        self.assertEqual(len(rows), 6)
        for row in rows:
            self.assertAlmostEqual(row["delta"], -4.0, delta=0.6)
            self.assertTrue(row["pass"])

    def test_a_dim_or_a_bright_arc_beyond_the_limit_fails_and_the_cli_says_so(self):
        for kit_arc, ok in ((180 - 9, False), (180 + 9, False), (180 - 7, True)):
            with tempfile.TemporaryDirectory() as temp:
                write_set(Path(temp), {"arc": 180}, {"arc": kit_arc, "dy": 5})
                out = io.StringIO()
                with contextlib.redirect_stdout(out):
                    code = rm.main(["--frames", temp, "--sizes", SIZE])
            self.assertEqual(code, 0 if ok else 1, kit_arc)
            self.assertIn("0 outside" if ok else "6 outside", out.getvalue())

    def test_a_missing_frame_is_an_input_error(self):
        with tempfile.TemporaryDirectory() as temp, contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(rm.main(["--frames", temp, "--sizes", SIZE]), 2)


class CycleCentringTest(unittest.TestCase):
    def rows(self, kit: dict):
        with tempfile.TemporaryDirectory() as temp:
            write_set(Path(temp), {}, kit)
            return centring_check.cycle_rows(Path(temp), "c", (SIZE,))

    def test_a_dome_on_the_original_centre_passes_in_every_state_of_both_arrows(self):
        rows = self.rows({"dy": 30})
        self.assertEqual({(r.part, r.state) for r in rows}, {(p, s) for p in centring_check.CYCLE_SIDES.values() for s in rm.STATES})
        for row in rows:
            self.assertTrue(row.passed, row)
            self.assertLess(row.distance, 0.01)

    def test_a_dome_three_px_right_of_its_ring_fails_with_the_offset(self):
        rows = self.rows({"dy": 30, "dome_dx": 3})
        self.assertTrue(all(not r.passed for r in rows))
        self.assertAlmostEqual(rows[0].pixels[0], 3.0, delta=0.51)
        self.assertAlmostEqual(rows[0].pixels[1], 0.0, delta=0.51)

    def test_half_a_pixel_is_the_pixel_grid_and_passes(self):
        row = centring_check.CycleRow("plate.mpcycleleftbutton", "idle", SIZE, (0.5, 0.0), (0.5, 0.0))
        self.assertTrue(row.passed)
        self.assertFalse(centring_check.CycleRow("plate.mpcycleleftbutton", "idle", SIZE, (0.8, 0.0), (0.8, 0.0)).passed)

    def test_missing_frames_fail_with_a_note_and_the_table_lists_every_row(self):
        with tempfile.TemporaryDirectory() as temp:
            rows = centring_check.cycle_rows(Path(temp), "c", (SIZE,))
        self.assertEqual(len(rows), 6)
        self.assertTrue(all(not r.passed and r.note.startswith("no frame") for r in rows))
        self.assertIn("6 fail", centring_check.cycle_table(rows))


if __name__ == "__main__":
    unittest.main()
