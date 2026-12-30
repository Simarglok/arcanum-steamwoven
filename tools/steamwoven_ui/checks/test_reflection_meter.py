"""ARC-UI-4953: the reflection meter and the cycle arrows' centring on synthetic domes (a dark disc in a brass ring, a pale arc on its upper left)."""
from __future__ import annotations

import contextlib
import io
import math
import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui.checks import centring_check, reflection_meter as rm
from tools.steamwoven_ui.shared import pngio

W, H = 800, 600        # 1 px a unit: the square is one pixel, the cell grid is the pixel grid
SIZE = "800x600"


def frame(side: str = "left", dy: int = 0, dx: int = 0, arc: int = 180, dome_dx: int = 0, dome_dy: int = 0, w: int = W, h: int = H) -> pngio.Image:
    """A frame of the follower's barter window at `w` x `h`: brass round a dark dome (radius 11 units), brass that varies round the ring (so a match is unambiguous), and the arc, a pale curve 8 units from the dome's centre in its upper left.
    `dome_dx` and `dome_dy` px move the dome alone off its ring."""
    s, ox, oy = rm.geom(w, h)
    image = pngio.Image(w, h, bytearray(b"\xdc\xdc\xdc\xff" * w * h))
    cx = ox + (rm.CORNER[side][0] + rm.DOME[0]) * s + dx
    cy = oy + (rm.CORNER[side][1] + rm.DOME[1]) * s + dy
    reach = int(16 * s)
    dome = []
    for y in range(int(cy) - reach, int(cy) + reach):
        for x in range(int(cx) - reach, int(cx) + reach):
            u, v = (x + 0.5 - cx) / s, (y + 0.5 - cy) / s
            r = math.hypot(u, v)
            if r <= 11:
                colour = (arc,) * 3 if u < 0 and v < 0 and 7.5 <= r <= 8.5 and abs(abs(u) - abs(v)) < 4 else (30, 30, 30)
                dome.append((x + dome_dx, y + dome_dy, colour))
                continue
            elif r <= 15 and not (u > 9 and abs(v) < 2):
                colour = (150 + int(70 * math.sin(3 * math.atan2(v, u) + r)), 150, 60)      # the brass varies with the angle: a plain ring would match at any turn
            else:
                continue
            i = (y * w + x) * 4
            image.data[i:i + 4] = bytes((*colour, 255))
    for x, y, colour in dome:                  # the dome last: it lies over the brass wherever it stands
        i = (y * w + x) * 4
        image.data[i:i + 4] = bytes((*colour, 255))
    return image


def write_set(folder: Path, original: dict, kit: dict, size: str = SIZE, kit_right: dict | None = None) -> None:
    w, h = map(int, size.split("x"))
    for tag, args in (("legacy", original), ("kit", kit)):
        for side in rm.SIDES:
            for state in rm.STATES:
                pngio.write(rm.frame_path(folder, "c", tag, size, side, state), frame(side, w=w, h=h, **(kit_right if kit_right is not None and tag == "kit" and side == "right" else args)))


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

    def test_a_frame_at_a_real_scale_is_read_with_its_two_pixel_square(self):
        size = "1440x1080"                 # 1.8 px a unit: the square is 2 x 2 px
        with tempfile.TemporaryDirectory() as temp:
            write_set(Path(temp), {"arc": 180}, {"arc": 176, "dy": 11}, size)
            rows = rm.measure(Path(temp), "c", (size,))
        self.assertEqual(rm.square_side(1440, 1080), 2)
        for row in rows:
            self.assertAlmostEqual(row["original"], 180.0, delta=12.0)
            self.assertAlmostEqual(row["delta"], -4.0, delta=3.0)

    def test_frames_that_do_not_match_are_refused_not_read_at_a_wrong_place(self):
        with self.assertRaises(rm.MeterError):
            rm.window_shift(frame(), frame(dy=-9), "left")        # a window higher than the original's
        with self.assertRaises(rm.MeterError):
            rm.window_shift(frame(), frame(dx=7), "left")         # more than SHIFT_X sideways

    def test_the_ring_is_found_where_it_stands_in_the_original_too(self):
        self.assertEqual(rm.ring_place(frame(dy=41), "left"), (0, 41))
        self.assertEqual(rm.window_shift(frame(dy=41), frame(dy=40, dx=1), "left"), (1, -1))     # both windows between the strips (ARC-DEV-5595)
        with tempfile.TemporaryDirectory() as temp:
            write_set(Path(temp), {"arc": 180, "dy": 41}, {"arc": 176, "dy": 40})
            for row in rm.measure(Path(temp), "c", (SIZE,)):
                self.assertAlmostEqual(row["original"], 180.0, delta=0.5)
                self.assertAlmostEqual(row["delta"], -4.0, delta=0.6)

    def test_a_patch_without_a_ring_is_never_a_match(self):
        def wood(x: int, y: int) -> tuple[int, int, int]:
            v = 60 + int(25 * math.sin(y / 2.3 + math.sin(x / 17)) + 12 * math.sin(x / 9 + y))
            return v, v * 3 // 4, v // 2

        def edge(x: int, y: int) -> tuple[int, int, int]:       # one straight brass bar on wood: brass on one side only
            return (190, 150, 70) if 164 <= x < 167 else wood(x, y)

        for name, colour in (("flat", lambda x, y: (150, 120, 70)), ("wood", wood), ("bar", edge)):
            image = pngio.Image(W, H, bytearray(b"".join(bytes((*colour(x, y), 255)) for y in range(H) for x in range(W))))
            for side in rm.SIDES:
                with self.subTest(name=name, side=side):
                    with self.assertRaisesRegex(rm.MeterError, "no brass ring"):
                        rm.window_shift(frame(side), image, side)       # no ring in the kit's frame
                    with self.assertRaisesRegex(rm.MeterError, "no brass ring"):
                        rm.window_shift(image, frame(side), side)       # none in the original's

    def test_a_ring_beside_wood_as_bright_as_the_original_is_the_match(self):
        kit = frame(dy=60)
        for y in range(40, 90):                # a patch of the original's mean brightness at the unshifted place: it matched before
            for x in range(145, 190):
                kit.data[(y * W + x) * 4:(y * W + x) * 4 + 3] = bytes((150, 140, 110))
        self.assertEqual(rm.window_shift(frame(), kit, "left"), (0, 60))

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

    def test_a_dome_off_its_ring_downwards_on_the_right_arrow_fails_too(self):
        with tempfile.TemporaryDirectory() as temp:
            write_set(Path(temp), {}, {"dy": 30}, kit_right={"dy": 30, "dome_dy": -3})
            rows = [r for r in centring_check.cycle_rows(Path(temp), "c", (SIZE,)) if r.part.endswith("rightbutton")]
        self.assertTrue(all(not r.passed for r in rows))
        self.assertAlmostEqual(rows[0].pixels[1], -3.0, delta=0.51)

    def test_a_dome_whose_body_runs_out_of_its_ring_is_not_read(self):
        image = frame()
        self.assertIsNotNone(centring_check.cycle_dome_centre(image, "left", 0))
        cx, cy = (int(v) for v in rm.dome_home(W, H, "left"))
        for x in range(cx, cx + 20):           # a dark gap through the brass, on to the frame outside
            i = (cy * W + x) * 4
            image.data[i:i + 3] = b"\x14\x14\x14"
        self.assertIsNone(centring_check.cycle_dome_centre(image, "left", 0))

    def test_brass_darker_than_the_body_limit_still_ends_the_dome(self):
        image = frame(dome_dx=2)
        cx, cy = rm.dome_home(W, H, "left")
        for y in range(int(cy) - 18, int(cy) + 18):
            for x in range(int(cx) - 18, int(cx) + 18):
                i = (y * W + x) * 4
                if x + y > cx + cy and image.data[i] - image.data[i + 2] >= 35:      # the ring's lower right in shade, and dark ground beyond it, as in the game
                    image.data[i:i + 3] = bytes((80, 60, 30))
                elif math.hypot(x + 0.5 - cx, y + 0.5 - cy) > 15:
                    image.data[i:i + 3] = bytes((50, 40, 32))
        centre, original = centring_check.cycle_dome_centre(image, "left", 0), centring_check.cycle_dome_centre(frame(), "left", 0)
        self.assertAlmostEqual(centre[0] - original[0], 2.0, delta=0.51)

    def test_two_arrows_whose_windows_disagree_both_fail(self):
        with tempfile.TemporaryDirectory() as temp:
            write_set(Path(temp), {}, {"dy": 30}, kit_right={"dy": 34})
            rows = centring_check.cycle_rows(Path(temp), "c", (SIZE,))
        self.assertTrue(all(not r.passed and "disagree" in r.note for r in rows))

    def test_the_command_line_fails_on_a_cycle_row_and_writes_the_table(self):
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            write_set(folder, {}, {"dy": 30, "dome_dx": 3})
            rows = centring_check.cycle_rows(folder, "c", (SIZE,))
            table = centring_check.cycle_table(rows)
        self.assertIn("window shift x, y (px)", table)
        self.assertIn("| FAIL |", table)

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
