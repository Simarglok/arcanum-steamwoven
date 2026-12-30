"""ARC-UI-5981: tests of the four small olive plates on synthetic pictures (no art). Runs in the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import unittest

import numpy as np

from tools.steamwoven_ui.inventory import olive_plate as op

FACE, LIT, DARK, BAND = (42, 39, 10), (78, 76, 43), (14, 14, 1), (31, 29, 7)
SHEET = np.full((460, 1751, 3), 60.0)


def frame(p: op.Plate, state: str) -> np.ndarray:
    """An original-like frame: lit left and top, dark right and bottom, black corners, the sign one cell lower when pressed."""
    w, h = p.units
    art = np.empty((h, w, 3))
    art[:] = FACE
    pressed = state == "_pressed"
    depth = p.bands[-1] if pressed else 1
    art[:depth], art[:, :depth] = (BAND if pressed else LIT), (BAND if pressed else LIT)
    art[-1], art[:, -1] = DARK, DARK
    for y in (0, -1):
        for x in (0, -1):
            art[y, x] = 0
    down = int(pressed)
    if p.name == "oldchar_minus":
        art[4 + down, 4:9] = 255 if state else 115
    elif p.name == "oldchar_plus":
        art[4 + down, 4:9] = art[2 + down:7 + down, 6] = 255 if state else 115
    else:
        for k in range(7):
            x = 2 + k if p.name.endswith("left") else 9 - k
            art[9 + down - k:10 + down + k, x] = (255 if state else 92, 0, 0)
    return art


def build(p: op.Plate, state: str, sheet: np.ndarray = SHEET) -> np.ndarray:
    return op.drawn(frame(p, state), p, state, sheet)


class PlateTest(unittest.TestCase):
    def test_size_and_state_of_every_plate(self):
        for p in op.PLATES:
            for state in op.STATES:
                self.assertEqual(build(p, state).shape, (p.master[1], p.master[0], 3), (p.name, state))

    def test_lit_left_and_top_dark_right_and_bottom_one_unit_wide(self):
        for p in op.PLATES:
            small = op.differences(build(p, ""), frame(p, ""), p, "")
            for edge in ("top", "left", "bottom", "right", "face"):
                want, got = small[edge]
                self.assertTrue(all(abs(a - b) <= 7 for a, b in zip(want, got)), (p.name, edge, want, got))

    def test_pressed_has_the_shadow_bands_and_no_light_line(self):
        for p in op.PLATES:
            image = build(p, "_pressed").astype(float)
            px = p.master[0] / p.units[0]
            middle = image[p.master[1] // 2]
            self.assertLess(middle[round(0.5 * px)].mean(), np.mean(FACE), p.name)
            self.assertLess(image[round(0.5 * px), p.master[0] // 2].mean(), np.mean(FACE), p.name)

    def test_the_pressed_arrows_outer_band_runs_into_both_corners(self):
        for p in op.PLATES[2:]:
            art = frame(p, "_pressed")
            art[0], art[:, 0] = 0, 0
            image = op.drawn(art, p, "_pressed", SHEET)
            self.assertLess(max(image[:3, -4:].max(), image[-4:, :3].max()), 5, p.name)

    def test_no_pin_and_no_other_mark_on_the_face(self):
        for p in op.PLATES:
            image = build(p, "").astype(float)
            px = p.master[0] / p.units[0]
            for x, y in ((1.8, 1.8), (p.units[0] - 1.8, 1.8), (1.8, p.units[1] - 1.8), (p.units[0] - 1.8, p.units[1] - 1.8)):
                spot = image[round(y * px) - 1:round(y * px) + 1, round(x * px) - 1:round(x * px) + 1]
                self.assertLess(np.abs(spot - FACE).max(), 5, (p.name, x, y))

    def test_the_sign_stands_on_the_originals_middle_and_sinks_one_unit(self):
        for p in (q for q in op.PLATES if q.bars):
            for state, y in (("", 4.5), ("_hover", 4.5), ("_pressed", 5.5)):
                cover = op.bar_cover(p.bars, p, 0, 1.0 if state == "_pressed" else 0.0)
                rows, columns = np.indices(cover.shape)
                centre = ((columns + 0.5) * cover).sum() / cover.sum() * 13 / 48, ((rows + 0.5) * cover).sum() / cover.sum() / 3.6
                self.assertLess(max(abs(centre[0] - 6.5), abs(centre[1] - y)), 0.05, (p.name, state, centre))

    def test_the_sign_lies_in_the_metal(self):
        p = op.PLATES[0]
        art = frame(p, "")
        art[5, 4:10] = art[4, 9] = (69, 68, 36)          # the lit lip
        art[3, 3:9] = art[4, 3] = (14, 14, 1)            # the dark wall
        image = op.drawn(art, p, "", SHEET).astype(float).mean(-1)
        above, below = image[round(3.6 * 3.6), 24], image[round(5.5 * 3.6), 24]
        self.assertLess(above, np.mean(FACE) - 5)
        self.assertGreater(below, np.mean(FACE) + 5)

    def test_grain_changes_no_broad_colour_and_refuses_a_small_sheet(self):
        noise = SHEET + np.random.default_rng(5).normal(0, 8, SHEET.shape[:2])[..., None]
        for p in op.PLATES:
            self.assertAlmostEqual(op.grain(noise, p).mean(), 1.0, delta=0.02)
        with self.assertRaises(ValueError):
            op.grain(SHEET[:300], op.PLATES[0])

    def test_the_pack_scale_is_four_pixels_a_unit_and_the_same_run_gives_the_same_bytes(self):
        p = op.replace(op.PLATES[2], master=(48, 76))
        self.assertEqual(build(p, "").shape, (76, 48, 3))
        self.assertEqual(build(p, "").tobytes(), build(p, "").tobytes())


if __name__ == "__main__":
    unittest.main()
