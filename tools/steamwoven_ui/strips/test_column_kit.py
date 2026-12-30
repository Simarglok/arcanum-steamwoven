"""Tests of column_kit.py (ARC-UI-5836) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.strips import bottom_strip_build as bs, column_kit as ck  # noqa: E402

GROUND = (255.0, 0.0, 255.0)


def sheet() -> np.ndarray:
    """Two grey columns on magenta, 8 px a unit, each with a nozzle at its right only."""
    k = 8
    out = np.full((ck.SHEET[1] * k, ck.SHEET[0] * k, 3), GROUND)
    for _, _, x in ck.COLUMNS.values():
        out[5 * k:155 * k, (x + 11) * k:(x + 47) * k] = 100
        out[110 * k:116 * k, (x + 47) * k:(x + 56) * k] = 100
    return out


def strip() -> tuple[np.ndarray, np.ndarray]:
    """(art, board): the columns bright at the left and dark at the right over even wood."""
    board = np.full((*bs.UNITS[::-1], 3), 50.0)
    art = board.copy()
    for _, x, _ in ck.COLUMNS.values():
        art[3:153, x + 11:x + 29] = (200, 170, 90)
        art[3:153, x + 29:x + 47] = (70, 55, 30)
        art[108:114, x + 47:min(x + 56, 800)] = (120, 100, 60)
    return art, board


class ColumnTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.art, cls.board = strip()
        fine = np.random.default_rng(3).normal(0, 1, bs.SIZE[::-1])
        cls.parts = {part: ck.housing(sheet(), cls.board, cls.art, ck.glass_plane(cls.art, fine, part), part).astype(float) for part in ck.COLUMNS}

    def test_both_columns_are_lit_from_the_left(self) -> None:
        for part, picture in self.parts.items():
            (left, _), x, _ = ck.COLUMNS[part]
            bright = picture[500:530, round((x + 14) * ck.K - left):round((x + 24) * ck.K - left), :3].mean((0, 1))
            dark = picture[500:530, round((x + 34) * ck.K - left):round((x + 44) * ck.K - left), :3].mean((0, 1))
            self.assertLess(np.abs(bright - (200, 170, 90)).max(), 25, part)
            self.assertLess(np.abs(dark - (70, 55, 30)).max(), 20, part)

    def test_the_fatigue_column_is_not_the_mirrored_health_column(self) -> None:
        for part, picture in self.parts.items():
            (left, top), x, _ = ck.COLUMNS[part]
            y = round(111 * ck.K - top)
            self.assertEqual(255, picture[y, round((x + 52) * ck.K - left), 3], part)
            self.assertEqual(0, picture[y, round((x + 6) * ck.K - left), 3], part)

    def test_no_magenta_is_left_and_the_ground_is_clear(self) -> None:
        for part, picture in self.parts.items():
            shown = picture[picture[..., 3] > 0]
            self.assertLess((np.minimum(shown[:, 0], shown[:, 2]) - shown[:, 1]).max(), 25, part)
            self.assertEqual(0, picture[300, 200, 3], part)

    def test_the_glass_is_the_strips_own(self) -> None:
        for part, picture in self.parts.items():
            (left, top), x, _ = ck.COLUMNS[part]
            rows = slice(round(40 * ck.K - top), round(110 * ck.K - top))
            pane = picture[rows, round((x + 16) * ck.K - left):round((x + 26) * ck.K - left), :3].mean((0, 1))
            self.assertLess(np.abs(pane - (200, 170, 90)).max(), 6, part)


if __name__ == "__main__":
    unittest.main()
