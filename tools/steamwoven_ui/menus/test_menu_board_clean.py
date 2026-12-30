"""Tests of menu_board_clean.py (ARC-UI-6007) on a synthetic strip; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.menus import menu_board_clean as m  # noqa: E402


def strip():
    """Drawn wood with iron at both ends, the board made of it with the iron cut out as flat bands and one pasted dot, the art, and plates that end earlier than the cut."""
    columns = np.arange(m.WIDTH)
    grain = 6 * np.sin(np.arange(m.HEIGHT) / 3)[:, None] + 3 * np.sin(columns / 9)[None]
    wood = np.stack([70 + grain, 55 + grain, 38 + grain], 2)
    wood[:, :900] = wood[:, 1960:] = 40
    cut = np.zeros((m.HEIGHT, m.WIDTH), bool)
    cut[:, :950] = cut[:, 1910:] = True
    board = wood.copy()
    board[cut] = 25
    board[60:64, 1400:1404] = (120, 40, 30)
    art = np.full((m.UNITS[1], m.UNITS[0], 3), (70.0, 55.0, 38.0))
    plate = np.zeros((m.HEIGHT, m.WIDTH, 4))
    plate[:, :900] = plate[:, 1960:] = (40, 40, 40, 255)
    return board, wood, cut, art, [(plate, 0, 0)]


class BoardTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.inputs = strip()
        cls.out, cls.masks = m.cleaned(*cls.inputs)

    def test_the_bands_have_the_arts_light_and_a_grain(self):
        for part in (self.out[20:130, 905:950], self.out[20:130, 1910:1955]):
            self.assertAlmostEqual((part @ m.LUMA).mean(), np.array([70, 55, 38]) @ m.LUMA, delta=3)
            self.assertGreater((part @ m.LUMA).std(), 1)

    def test_the_dot_is_the_drawn_wood_again(self):
        board, wood = self.inputs[:2]
        self.assertGreater(np.abs(board - wood)[60:64, 1400:1404].max(), 40)
        self.assertLess(np.abs(self.out - wood)[60:64, 1400:1404].max(), 1)

    def test_every_field_at_the_right_tip_has_the_arts_light_and_the_tip_itself_does_not_count(self):
        board, _, _, art, parts = self.inputs
        self.assertGreater(m.worst_field(board, art, parts, (531, 4, 544, 36)), 8)
        self.assertLess(m.worst_field(self.out, art, parts, (531, 4, 544, 36)), 8)
        tip = art.copy()
        tip[4:7, 540] = (108, 105, 114)              # grey iron in the art where the strip shows wood
        self.assertLess(m.worst_field(self.out, tip, parts, (531, 4, 544, 36)), 8)
        tip[4:7, 540] = (190, 170, 140)              # wood that light would count
        self.assertGreater(m.worst_field(self.out, tip, parts, (531, 4, 544, 36)), 8)

    def test_nothing_else_changes(self):
        same = ~(self.masks["zone"] | self.masks["dots"])
        self.assertTrue((self.out == self.inputs[0])[same].all())
        self.assertTrue(same[m.FOOT:].all())
        self.assertTrue(same[:50, 1000:1860].all())

    def test_another_board_is_refused(self):
        with tempfile.TemporaryDirectory() as folder, self.assertRaises(m.BoardError):
            m.old_board(Path(folder))


if __name__ == "__main__":
    unittest.main()
