"""Tests of schem_rounds.py (ARC-UI-5743, ARC-UI-5742) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy)."""
from __future__ import annotations

import re
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np

UI_TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.schematics import schem_rounds as rounds  # noqa: E402

BRASS = np.array([118.0, 88.0, 40.0])


def window(*_):
    """A stand-in for the original's window: brass everywhere, brighter to the left."""
    columns = np.mgrid[:400, :800][1]
    return BRASS * (1.2 - columns / 400)[..., None].clip(0.6, 1.2)


class SchemRoundsTests(unittest.TestCase):
    def test_the_bar_has_three_round_holes_under_their_parts(self):
        with mock.patch.object(rounds, "bare", window):
            alpha = rounds.bar(Path("none"))[..., 3]
        self.assertEqual(alpha.shape, rounds.BAR_MASTER[::-1])
        for part, most in ((rounds.DOME, 25.36), (rounds.WELLS[0], 10.95), (rounds.WELLS[1], 11.0)):
            x, y, radius, off = rounds.rim_of(alpha, rounds.BAR_UNITS, part.x - rounds.BAR_AT[0], part.y - rounds.BAR_AT[1], part.radius - 3, part.radius + 2)
            self.assertLess(np.hypot(x + rounds.BAR_AT[0] - part.x, y + rounds.BAR_AT[1] - part.y), 0.05)
            self.assertLess(off, 0.08)
            self.assertLess(radius, most)

    def test_the_bars_brass_is_not_black_at_a_rim(self):
        with mock.patch.object(rounds, "bare", window):
            image = rounds.bar(Path("none"))
        solid = image[..., 3] > 250
        self.assertGreater((image[solid][:, :3] @ rounds.LUMA).min(), 25)

    def test_the_tab_is_a_whole_circle_and_goes_dark_at_the_upper_left_when_pressed(self):
        dome = np.full((rounds.TAB_MASTER[1] * rounds.FINE, rounds.TAB_MASTER[0] * rounds.FINE, 3), (24.0, 24.0, 4.0))
        with mock.patch.object(rounds, "scene", window), mock.patch.object(rounds, "dome_of", lambda *_: dome.copy()):
            idle, down = rounds.tab(Path("none"), 0), rounds.tab(Path("none"), 1)
        x, y, radius, off = rounds.rim_of(idle[..., 3], rounds.TAB_UNITS, rounds.TAB.x, rounds.TAB.y, 15.0, 19.5)
        self.assertLess(np.hypot(x - rounds.TAB.x, y - rounds.TAB.y), 0.05)
        self.assertLess(off, 0.08)
        self.assertAlmostEqual(radius, 18.4, delta=0.05)      # the original's ring (ARC-UI-5956)
        light = (down[..., :3] @ rounds.LUMA) / (idle[..., :3] @ rounds.LUMA + 1e-6)
        def at(dx, dy):
            return light[int((rounds.TAB.y + dy) * rounds.TAB_MASTER[1] / rounds.TAB_UNITS[1]), int((rounds.TAB.x + dx) * rounds.TAB_MASTER[0] / rounds.TAB_UNITS[0])]
        self.assertLess(at(-6, -6), 0.65)
        self.assertGreater(at(5, 5), 0.8)

    def test_the_tab_fits_the_viewers_cut(self):
        source = (UI_TOOLS.parents[1] / "src" / "Arcanum.Presentation" / "AreaKitRoundParts.cs").read_text(encoding="utf-8")
        x, y, radius = map(float, re.search(r"ListTabArt\] = new\(39, 38, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f\)", source).groups())
        self.assertEqual((x, y), (rounds.TAB.x, rounds.TAB.y))
        self.assertLessEqual(rounds.TAB.radius, radius + 0.4 + 1e-6)

    def test_build_refuses_the_shared_masters(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(rounds.main(["build", "--local-root", folder, "--out", f"{folder}/masters"]), 2)
            self.assertEqual(rounds.main(["check", "--local-root", folder, "--masters", folder]), 2)


if __name__ == "__main__":
    unittest.main()
