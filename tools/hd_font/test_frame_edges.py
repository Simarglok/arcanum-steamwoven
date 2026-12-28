"""ARC-UI-6527: the edge check of HD font frames on covers made by the test."""
from __future__ import annotations

import unittest

from tools.hd_font import frame_edges as fe


def cover(width: int, height: int, box: tuple[int, int, int, int], value: int = 255) -> bytes:
    x0, y0, x1, y1 = box
    return bytes(value if x0 <= x < x1 and y0 <= y < y1 else 0 for y in range(height) for x in range(width))


class FrameEdgeTests(unittest.TestCase):
    def test_a_whole_letter_has_no_finding(self):
        self.assertEqual(fe.findings(cover(6, 8, (1, 2, 5, 7)), 6, 8, cover(24, 32, (4, 8, 20, 28)), 4), [])

    def test_ink_on_a_side_the_original_leaves_empty_is_cut(self):
        for side, box in (("top", (4, 0, 20, 28)), ("bottom", (4, 8, 20, 32)), ("left", (0, 8, 20, 28)), ("right", (4, 8, 24, 28))):
            self.assertEqual(fe.findings(cover(6, 8, (1, 2, 5, 7)), 6, 8, cover(24, 32, box), 4), [("cut", side)])

    def test_a_stroke_that_leaves_the_original_frame_may_leave_the_hd_one(self):
        self.assertEqual(fe.findings(cover(6, 8, (1, 0, 5, 7)), 6, 8, cover(24, 32, (4, 0, 20, 28)), 4), [])

    def test_a_soft_edge_is_no_ink(self):
        self.assertEqual(fe.findings(cover(6, 8, (1, 2, 5, 7)), 6, 8, cover(24, 32, (0, 0, 24, 32), fe.INK - 1), 4), [])

    def test_an_accent_that_was_left_out_is_lost(self):
        self.assertEqual(fe.findings(cover(6, 8, (1, 0, 5, 7)), 6, 8, cover(24, 32, (4, 8, 20, 28)), 4), [("lost", "top")])

    def test_a_cover_of_another_size_is_refused(self):
        with self.assertRaises(ValueError):
            fe.findings(cover(6, 8, (1, 2, 5, 7)), 6, 8, cover(6, 8, (1, 2, 5, 7)), 4)


if __name__ == "__main__":
    unittest.main()
