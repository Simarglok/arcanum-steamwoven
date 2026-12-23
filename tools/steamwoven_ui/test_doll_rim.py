"""ARC-UI-5443: the paper doll's frames re-ruled to the original's numbers (synthetic pictures only, no game pixel)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui import build_kit, doll_rim, fixtures, pngio, window_parts

WOOD, BRASS, BLACK = (74, 57, 49), (150, 108, 55), (0, 0, 0)
SHIELD = doll_rim.BY_ID["fixture.shield_frame"]


def original() -> pngio.Image:
    """Wood with the three frames' wires as flat brass two units thick, no shadow; a brass block in each curl's box."""
    image = pngio.Image.blank(358, 400, (*WOOD, 255))
    for wires in doll_rim.WIRES.values():
        for points in wires:
            for i in doll_rim.Wire(points).near(0.0, 0.0, 1.0, 1.0, image.w, image.h, 1.0):
                image.data[i * 4:i * 4 + 3] = bytes(BRASS)
    for x0, y0, _, _ in doll_rim.CURLS["fixture.doll_pit"]:
        for y in range(y0 + 10, y0 + 20):
            for x in range(x0 + 12, x0 + 22):
                image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 3] = bytes(BRASS)
    return image


def cut_master(part: doll_rim.Doll) -> pngio.Image:
    """An old-style master: a duller rim three units thick on the wires' line, black inside its reach, a hard black patch outside."""
    w, h = fixtures.BY_ID[part.ident].master
    image = pngio.Image.blank(w, h)
    for y in range(h - 30, h):  # the old shadow's hard strip under the foot
        for x in range(w):
            image.data[(y * w + x) * 4 + 3] = 255
    for points in doll_rim.WIRES[part.ident]:
        for i in doll_rim.Wire(points).near(part.x, part.y, w / part.width, h / part.height, w, h, 1.5):
            image.data[i * 4:i * 4 + 4] = bytes((110, 84, 40, 255))
    return image


class DollRimTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.original = original()
        cls.shield = doll_rim.build_part(cut_master(SHIELD), SHIELD, cls.original)

    def at(self, u: float, v: float) -> tuple[int, int, int, int]:
        """The shield master's pixel at a place of the art."""
        return self.shield.pixel(int((u - SHIELD.x) * self.shield.w / SHIELD.width), int((v - SHIELD.y) * self.shield.h / SHIELD.height))

    def test_the_frames_are_the_window_parts_frames_of_the_same_boxes(self) -> None:
        for part in doll_rim.PARTS:
            cut = window_parts.BY_ID[part.ident]
            self.assertEqual((part.x, part.y, part.width, part.height), (cut.x, cut.y, cut.width, cut.height), part.ident)
        self.assertEqual(doll_rim.SMALL_BOX[2:], (fixtures.BY_ID[doll_rim.SMALL_ID].width, fixtures.BY_ID[doll_rim.SMALL_ID].height))
        self.assertEqual(build_kit.fixture_tool(fixtures.BY_ID[doll_rim.SMALL_ID]), "doll_rim")

    def test_the_left_corner_frame_is_the_mirror_of_the_right(self) -> None:
        for (ax, ay), (bx, by) in zip(doll_rim.WIRES["fixture.shield_frame"][0], doll_rim.WIRES["fixture.weapon_frame"][0]):
            self.assertAlmostEqual(ax + bx, doll_rim.MIRROR)
            self.assertEqual(ay, by)

    def test_each_side_of_the_rim_is_two_units_thick_on_the_original_s_place(self) -> None:
        kx, ky = self.shield.w / SHIELD.width, self.shield.h / SHIELD.height
        bright = lambda p: p[3] > 200 and p[0] > 100
        row = int((350 - SHIELD.y) * ky)
        right = [x for x in range(self.shield.w // 2, self.shield.w) if bright(self.shield.pixel(x, row))]
        self.assertAlmostEqual((right[0]) / kx + SHIELD.x, 339.0, delta=0.3)
        self.assertAlmostEqual((right[-1] + 1) / kx + SHIELD.x, 341.0, delta=0.3)
        column = int((300 - SHIELD.x) * kx)
        foot = [y for y in range(self.shield.h // 2, self.shield.h) if bright(self.shield.pixel(column, y))]
        self.assertAlmostEqual(foot[0] / ky + SHIELD.y, 392.0, delta=0.3)
        self.assertAlmostEqual((foot[-1] + 1) / ky + SHIELD.y, 394.0, delta=0.3)

    def test_the_rim_has_the_original_s_colour_and_the_ground_is_black(self) -> None:
        for place in ((340.0, 350.0), (300.0, 393.0)):
            for got, want in zip(self.at(*place), (*BRASS, 255)):
                self.assertAlmostEqual(got, want, delta=12, msg=str(place))
        self.assertEqual(self.at(320, 360), (*BLACK, 255))

    def test_the_shadow_is_soft_falls_right_and_down_only_and_nothing_of_the_old_one_stays(self) -> None:
        right = [self.at(342.3 + 0.25 * i, 350)[3] for i in range(18)]
        self.assertGreater(right[0], 150)
        self.assertLess(right[-1], 20)
        self.assertLess(max(a - b for a, b in zip(right, right[1:])), 70, right)  # no hard edge
        self.assertEqual(self.at(250, 340)[3], 0)  # the wood left of the long curve
        self.assertEqual(self.at(247, 398.5)[3], 0)  # the old strip under the foot, left of the frame's own shadow

    def test_the_doll_s_grid_is_one_unit_wide_on_the_original_s_places(self) -> None:
        self.assertEqual(sorted(x for x, _, c, _ in doll_rim.GRID if c == x + 1), list(range(54, 311, 32)))
        doll = doll_rim.BY_ID["fixture.doll_pit"]
        total = sum(doll_rim.grid_cover(x, 400, doll, 3.6, 3.6, ((54, 105, 55, 397),)) for x in range(120, 200))
        self.assertAlmostEqual(total / 3.6, 1.0, delta=0.01)

    def test_a_shadow_sweeps_to_its_reach(self) -> None:
        out = doll_rim.cast_shadow([0b1000 << 4 if y == 5 else 0 for y in range(20)], 30, 20, (6.0, 6.0), 0)
        dark = {(i % 30, i // 30) for i, a in enumerate(out) if a > 0}
        self.assertEqual(dark, {(7 + t, 5 + t) for t in range(7)})
        self.assertAlmostEqual(out[5 * 30 + 7], doll_rim.SHADOW_DARK[0])

    def test_the_small_shadow_is_black_and_lies_off_the_brass(self) -> None:
        masters = {part.ident: self.shield if part is SHIELD else pngio.Image.blank(*fixtures.BY_ID[part.ident].master) for part in doll_rim.PARTS}
        small = doll_rim.small_shadow(masters)
        self.assertEqual((small.w, small.h), fixtures.BY_ID[doll_rim.SMALL_ID].master)
        self.assertEqual(max(max(small.data[c::4]) for c in range(3)), 0)
        x0, y0 = doll_rim.SMALL_BOX[:2]
        place = lambda u, v: small.pixel(int((u - x0) * 3.6), int((v - y0) * 3.6))[3]
        corner = lambda u, v: (doll_rim.SMALL_CORNER[0] + (u - 8) * 0.66, doll_rim.SMALL_CORNER[1] + (v - 101) * 0.66)
        self.assertEqual(place(*corner(320, 360)), 0)
        u, v = corner(300, 394)
        self.assertGreater(place(u, v + 3.5), 60)
        self.assertLess(place(u, v + 8.0), 10)

    def test_a_frame_without_the_brass_is_refused(self) -> None:
        with self.assertRaisesRegex(ValueError, "no brass"):
            doll_rim.build_part(cut_master(SHIELD), SHIELD, pngio.Image.blank(358, 400, (*WOOD, 255)))
        with tempfile.TemporaryDirectory() as folder:
            Path(folder, doll_rim.FRAME).mkdir()
            pngio.write(Path(folder, doll_rim.FRAME, "f0.png"), pngio.Image.blank(10, 10))
            with self.assertRaisesRegex(ValueError, "358 x 400"):
                doll_rim.read_original(Path(folder))


if __name__ == "__main__":
    unittest.main()
