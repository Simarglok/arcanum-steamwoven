"""ARC-UI-4331: tests of the discipline tab kit parts (`tab_kit.py`): the analytic outline, the tent-filtered alpha, the mirrored edge band, the shadow and the gates. A synthetic pack frame only."""
from __future__ import annotations

import unittest

try:
    from . import pngio, tab_kit as tk
except ImportError:  # run as a script
    import pngio  # type: ignore
    import tab_kit as tk  # type: ignore


def synthetic_pack(wood: bool = True) -> pngio.Image:
    """A 108 x 160 frame: bright paper with a vertical gradient, dark 'wood' above the flag and under the slanted edge (so a leaked wood pixel shows)."""
    w, h = tk.PACK_SIZE
    data = bytearray(w * h * 4)
    for y in range(h):
        for x in range(w):
            u, v = x / 4, y / 4
            paper = tk.in_flag(u, v)
            colour = (200 + (y // 20) % 20, 180, 120) if paper or not wood else (30, 20, 10)
            data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((*colour, 255))
    return pngio.Image(w, h, data)


class OutlineTests(unittest.TestCase):
    def test_flag_is_open_to_the_left_and_cut_by_three_edges(self):
        self.assertTrue(tk.in_flag(10, 10))
        self.assertFalse(tk.in_flag(10, 0.2), "above the top edge is wood")
        self.assertTrue(tk.in_flag(1, 0.2), "the page strip at the left runs up to the top")
        self.assertFalse(tk.in_flag(26.9, 10), "right of the right edge")
        self.assertFalse(tk.in_flag(20, 35), "under the slanted edge")
        self.assertTrue(tk.in_flag(2, 39), "left of the slant the flag reaches the bottom")
        self.assertTrue(tk.in_flag(1, 41.5), "the rail runs on through the gap")
        self.assertFalse(tk.in_flag(5, 41.5), "but the flag does not")

    def test_alpha_has_partial_pixels_on_the_slant_and_no_step_above_the_tent(self):
        flag = tk.flag_alpha()
        w, h = tk.MASTER
        self.assertEqual(flag[76][60], 1.0)
        self.assertEqual(flag[h - 1][w - 1], 0.0)
        worst = max(abs(flag[j + 1][i] - flag[j][i]) for i in range(20, 90) for j in range(h - 1))
        self.assertLessEqual(worst, 0.65)
        partial = sum(1 for i in range(20, 90) for j in range(h) if 0.05 < flag[j][i] < 0.95)
        self.assertGreater(partial, 70)

    def test_shadow_fades_before_the_rectangles_right_and_bottom_edges(self):
        shadow = tk.shadow_alpha()
        w, h = tk.MASTER
        self.assertLessEqual(max(shadow[j][w - 1] for j in range(h)), 0.01)
        self.assertLessEqual(max(shadow[h - 1][i] for i in range(w)), 0.01)
        self.assertGreater(max(max(row) for row in shadow), 0.05)


class RenderTests(unittest.TestCase):
    def test_render_keeps_no_wood_and_passes_the_gates(self):
        flag, shadow = tk.flag_alpha(), tk.shadow_alpha()
        image = tk.render(synthetic_pack(), flag, shadow)
        self.assertEqual((image.w, image.h), tk.MASTER)
        self.assertEqual(tk.gates(image, flag), [])
        self.assertEqual(tk.rail_gain(tk.to_array(image), None), 1.0)
        for j in range(image.h):
            for i in range(image.w):
                o = (j * image.w + i) * 4
                if flag[j][i] > 0.9:
                    self.assertGreater(image.data[o], 150, f"a dark pixel inside the flag at {i},{j}")

    def test_rail_takes_the_pages_colour_and_keeps_its_texture(self):
        flag, shadow = tk.flag_alpha(), tk.shadow_alpha()
        image = tk.render(synthetic_pack(), flag, shadow, [230.0, 210.0, 160.0])
        o = (76 * image.w + 1) * 4
        r, g, b = image.data[o], image.data[o + 1], image.data[o + 2]
        self.assertAlmostEqual(g / r, 210 / 230, delta=0.03)
        self.assertAlmostEqual(b / r, 160 / 230, delta=0.03)

    def test_wrong_pack_size_is_refused(self):
        with self.assertRaises(tk.KitError):
            tk.render(pngio.Image(10, 10, bytearray(400)), tk.flag_alpha(), tk.shadow_alpha())

    def test_part_ids_follow_the_manifest(self):
        self.assertEqual(tk.part_ids("anatomical"), ("plate.anatomical_tab", "plate.anatomical_tab_pressed"))
        self.assertEqual(len(tk.TABS), 8)


if __name__ == "__main__":
    unittest.main()
