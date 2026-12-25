"""ARC-UI-3189: the lip repair of the top strip's centre slots, on a synthetic strip."""
from __future__ import annotations

import unittest

from tools.steamwoven_ui import pngio, slot_lip_repair as slr


def put(image: pngio.Image, x: int, y: int, *rgb: int) -> None:
    i = (y * image.w + x) * 4
    image.data[i:i + 3] = bytes(rgb)


def strip() -> pngio.Image:
    """Five openings with a black gap and a brass line under each; stray pieces in the gap under slots 1, 3 and 5."""
    w, h = slr.SIZE
    image = pngio.Image.blank(w, h, (60, 45, 30, 255))
    for slot in range(5):
        x0 = slr.opening_x(slot)
        for x in range(x0, x0 + slr.OPENING_W):
            for y in range(11, slr.OPENING_FOOT + 1):
                image.data[(y * w + x) * 4 + 3] = 0
            for y in range(slr.OPENING_FOOT + 1, 132):
                put(image, x, y, 2, 2, 2)
            for y in range(132, 137):
                put(image, x, y, 100 + 4 * slot, 80, 50)
    for slot in (0, 4):
        for x in range(slr.opening_x(slot) + 20, slr.opening_x(slot) + 105):
            for y in range(slr.OPENING_FOOT + 1, 132):
                put(image, x, y, 70, 55, 35)
    put(image, slr.opening_x(2) + 60, 130, 90, 70, 50)
    return image


class LipRepairTests(unittest.TestCase):
    def test_the_stray_light_goes(self) -> None:
        image = strip()
        self.assertTrue(all(slr.gap_light(image, slot) > 50 for slot in (0, 2, 4)))
        fixed = slr.repair(image)
        self.assertTrue(all(slr.gap_light(fixed, slot) <= 3 for slot in range(5)))

    def test_alpha_good_slots_and_the_rest_are_unchanged(self) -> None:
        image = strip()
        fixed = slr.repair(image)
        self.assertEqual(image.data[3::4], fixed.data[3::4])
        for y in range(image.h):
            edges = [0]
            for piece in slr.PIECES:
                x0 = slr.opening_x(piece.slot)
                edges += [x0 - slr.LEFT, x0 + slr.OPENING_W + slr.RIGHT] if slr.TOP <= y < piece.foot else []
            edges.append(image.w)
            for a, b in zip(edges[0::2], edges[1::2]):
                self.assertEqual(image.data[(y * image.w + a) * 4:(y * image.w + b) * 4], fixed.data[(y * image.w + a) * 4:(y * image.w + b) * 4], y)

    def test_the_line_keeps_its_own_tone(self) -> None:
        fixed = slr.repair(strip())
        for slot in (0, 4):
            self.assertEqual((100 + 4 * slot, 80, 50), fixed.pixel(slr.opening_x(slot) + 50, 134)[:3])

    def test_the_wood_below_keeps_the_tone_beside_it(self) -> None:
        image = strip()
        for x in range(slr.opening_x(3) - 40, slr.opening_x(3) + 150):   # the source's wood is darker and has a bright line of its own
            for y in range(137, 150):
                put(image, x, y, 30, 22, 15)
        fixed = slr.repair(image)
        for slot in (0, 4):
            for y in (141, 149):
                self.assertEqual((60, 45, 30), fixed.pixel(slr.opening_x(slot) + 60, y)[:3])

    def test_the_copy_meets_the_slots_own_bars(self) -> None:
        for piece in slr.PIECES:
            moves = [slr.offset(piece, x) for x in range(-slr.LEFT, slr.OPENING_W + slr.RIGHT)]
            self.assertEqual((piece.left, piece.right, 0), (moves[0], moves[-1], moves[slr.LEFT + slr.OPENING_W // 2]))
            self.assertTrue(all(abs(b - a) <= 1 for a, b in zip(moves, moves[1:])))
        self.assertEqual([(-2, 0), (0, 0), (0, 1)], [(p.left, p.right) for p in slr.PIECES])

    def test_another_shape_or_size_is_refused(self) -> None:
        image = strip()
        image.data[(140 * image.w + slr.opening_x(0) + 50) * 4 + 3] = 0
        with self.assertRaises(slr.LipError):
            slr.repair(image)
        with self.assertRaises(slr.LipError):
            slr.repair(pngio.Image.blank(10, 10))


if __name__ == "__main__":
    unittest.main()
