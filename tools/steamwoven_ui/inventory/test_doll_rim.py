"""ARC-UI-5443: the paper doll's frames re-ruled to the original's numbers (synthetic pictures only, no game pixel)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui.kit import build_kit, fixtures
from tools.steamwoven_ui.inventory import doll_rim, window_parts
from tools.steamwoven_ui.shared import pngio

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
        cut = {part.ident: cut_master(part) for part in doll_rim.PARTS}
        for x0, y0, _, _ in doll_rim.CURLS["fixture.doll_pit"]:  # a brass block in each curl's box
            image = cut["fixture.doll_pit"]
            for y in range(int((y0 + 10 - 101) * 3.6), int((y0 + 20 - 101) * 3.6)):
                for x in range(int((x0 + 12 - 8) * 3.6), int((x0 + 22 - 8) * 3.6)):
                    image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4] = bytes((110, 84, 40, 255))
        cls.shield = doll_rim.build_part(cut[SHIELD.ident], SHIELD, cls.original)
        cls.small = doll_rim.build_small(cut, cls.original)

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
        dark = {(i % 30 - 7, i // 30 - 5) for i, a in enumerate(out) if a > 0}
        self.assertTrue(all(x >= 0 and y >= 0 and x * x + y * y <= 7 * 7 for x, y in dark), dark)
        self.assertEqual((max(x for x, _ in dark), max(y for _, y in dark)), (6, 5))
        self.assertAlmostEqual(out[5 * 30 + 7], doll_rim.SHADOW_DARK[0])

    def test_the_small_part_holds_the_frames_at_0_66_with_the_longer_shadow(self) -> None:
        self.assertEqual((self.small.w, self.small.h), fixtures.BY_ID[doll_rim.SMALL_ID].master)

        def at(u: float, v: float) -> tuple[int, int, int, int]:
            """The pixel at a place of art 223."""
            x = doll_rim.SMALL_CORNER[0] + (u - 8) * doll_rim.SMALL_SCALE - doll_rim.SMALL_BOX[0]
            y = doll_rim.SMALL_CORNER[1] + (v - 101) * doll_rim.SMALL_SCALE - doll_rim.SMALL_BOX[1]
            return self.small.pixel(int(x * 3.6), int(y * 3.6))

        for place in ((344.0, 250.0), (340.0, 350.0), (25.0, 350.0), (300.0, 393.0)):
            self.assertGreater(at(*place)[0], 100, place)
        self.assertEqual({at(310.5, v / 2) for v in range(660, 780)}, {(*BLACK, 255)})  # none in the corner frame
        self.assertGreater(at(200, 402.5)[3], 100)  # the shadow under the foot reaches further than at full size
        self.assertLess(at(200, 408)[3], 20)
        self.assertEqual(at(12, 250)[3], 0)

    def test_a_slanting_rim_takes_the_original_s_thickness_and_place(self) -> None:
        wire = doll_rim.Wire(doll_rim.WIRES["fixture.weapon_frame"][0])
        thick = pngio.Image.blank(358, 400, (*WOOD, 255))
        for i, (_, _, side, _) in wire.near(0.0, 0.0, 1.0, 1.0, 358, 400, 2.5).items():
            if -1.0 < side < 2.0:  # three units, half a unit to one side
                thick.data[i * 4:i * 4 + 3] = bytes(BRASS)
        shape = doll_rim.original_shape(thick, wire)
        for s in range(0, int(wire.length)):
            x, y, dx, dy = wire.at(s + 0.5)
            if min(abs(dx), abs(dy)) < 0.02 and all(min(abs(c) for c in wire.at(s + k)[2:]) < 0.02 for k in (-14, 14)):
                self.assertAlmostEqual(shape[s][0], 1.0, delta=0.02)
                self.assertAlmostEqual(shape[s][1], 0.0, delta=0.02)
            elif min(abs(dx), abs(dy)) > 0.4 and all(min(abs(c) for c in wire.at(s + k)[2:]) > 0.3 for k in (-14, 14)):
                self.assertAlmostEqual(shape[s][0], 1.5, delta=0.12, msg=str((x, y)))
                self.assertAlmostEqual(shape[s][1], 0.5, delta=0.15, msg=str((x, y)))

    def test_a_frame_without_the_brass_is_refused(self) -> None:
        with self.assertRaisesRegex(ValueError, "no brass"):
            doll_rim.build_part(cut_master(SHIELD), SHIELD, pngio.Image.blank(358, 400, (*WOOD, 255)))
        with tempfile.TemporaryDirectory() as folder:
            Path(folder, doll_rim.FRAME).mkdir()
            pngio.write(Path(folder, doll_rim.FRAME, "f0.png"), pngio.Image.blank(10, 10))
            with self.assertRaisesRegex(ValueError, "358 x 400"):
                doll_rim.read_original(Path(folder))

    def test_the_tool_s_own_output_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            masters = Path(folder, "masters")
            masters.mkdir()
            with self.assertRaisesRegex(ValueError, "folder of the cut masters"):
                doll_rim.build(masters, Path(folder), masters)
            pngio.write(masters / f"{doll_rim.SMALL_ID}.png", pngio.Image.blank(6, 6))
            with self.assertRaisesRegex(ValueError, "re-ruled once"):
                doll_rim.build(masters, Path(folder), Path(folder, "out"))


if __name__ == "__main__":
    unittest.main()
