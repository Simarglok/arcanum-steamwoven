"""Tests of spell_icon_edge.py (ARC-UI-6416) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.icons import spell_icon_edge as se  # noqa: E402

LIGHT, DARK, STONE = (120.0, 118.0, 120.0), (17.0, 17.0, 18.0), (40.0, 60.0, 90.0)


def original(raised: bool) -> np.ndarray:
    art = np.full((32, 32, 3), STONE)
    art[-1], art[:, -1] = DARK, DARK
    art[0, :31] = art[:31, 0] = LIGHT if raised else DARK
    return art


def frame() -> np.ndarray:
    """The pack's icon: stone with a sign and a bar, a black worn rim and a grey line at the right edge."""
    y, x = np.mgrid[:128, :128]
    picture = np.full((128, 128, 3), STONE) * (1 + 0.05 * np.random.default_rng(1).standard_normal((128, 128)))[..., None]
    near = np.minimum.reduce((x, y, 127 - x, 127 - y))
    picture[near < 5] = 3
    picture[:, 126:] = 128
    picture[40:90, 50:60] = 12
    picture[14:22, 96:117] = 220
    return picture


class SpellIconEdgeTests(unittest.TestCase):
    def test_a_raised_icon_is_light_at_the_left_and_top_and_dark_at_the_right_and_bottom(self) -> None:
        sides = se.four_sides(se.build(original(True), frame()))
        self.assertTrue(np.allclose(sides, (118.8, 118.8, 17.1, 17.1), atol=8), sides)

    def test_a_pressed_icon_is_dark_on_all_sides(self) -> None:
        self.assertLess(se.four_sides(se.build(original(False), frame())).max(), 25)

    def test_the_sign_and_the_bars_stay_the_packs(self) -> None:
        before, after = frame(), se.build(original(True), frame())
        self.assertTrue(np.array_equal(after[16:112, 16:112], np.rint(before[16:112, 16:112]).clip(0, 255).astype(np.uint8)))
        self.assertTrue(np.array_equal(after[14:22, 96:117], np.full((8, 21, 3), 220)))

    def test_no_dark_rim_and_no_grey_line_is_left_between_the_edge_and_the_stone(self) -> None:
        light = se.build(original(True), frame()) @ se.LUMA
        want = np.dot(STONE, se.LUMA)
        for strip in (light[30:98, 4:8], light[4:8, 30:90], light[30:98, 120:124], light[120:124, 30:98]):
            self.assertLess(abs(strip.mean() - want), 5)

    def test_light_and_dark_meet_on_the_diagonal_of_a_corner(self) -> None:
        light = se.build(original(True), frame()) @ se.LUMA
        self.assertGreater(light[0, 125], 80)
        self.assertLess(light[3, 127], 40)
        self.assertGreater(light[125, 0], 80)
        self.assertLess(light[127, 3], 40)

    def test_the_installed_pack_is_not_written(self) -> None:
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            se.main(["build", "--out", folder + "/x", "--pack", folder, "--local-root", folder])

    def test_a_build_from_a_copy_does_not_write_the_installed_pack_either(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            installed, copy = Path(folder, "installed"), Path(folder, "copy")
            installed.mkdir()
            copy.mkdir()
            self.assertTrue(se.inside_a_pack(installed / "interface" / "new", (copy, installed)))
            self.assertFalse(se.inside_a_pack(Path(folder, "out"), (copy, installed)))
            other = Path(folder, "INSTALLED", "interface")
            self.assertEqual(se.inside_a_pack(other, (installed,)), other.parent.exists())


if __name__ == "__main__":
    unittest.main()
