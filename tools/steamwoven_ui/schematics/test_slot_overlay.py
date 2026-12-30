"""Tests of slot_overlay.py (ARC-UI-5676) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import json
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import build_kit  # noqa: E402
from tools.steamwoven_ui.schematics import schematic_surface as ss, slot_overlay as so  # noqa: E402

PAPER = np.array([244.0, 220.0, 166.0])
LINE = np.array([190.0, 130.0, 20.0])


def window_art() -> np.ndarray:
    """Art 365 as one paper with soft spots, other ones in each box."""
    yy, xx = np.mgrid[0:400, 0:800]
    spots = np.sin(xx / 9.0) * np.cos(yy / 7.0) + 0.6 * np.sin(xx / 23.0 + yy / 31.0)
    tint = np.cos(xx / 15.0) * np.sin(yy / 12.0)
    return np.clip(PAPER + 6 * spots[..., None] * np.array([0.7, 1.0, 1.4]) + 3 * tint[..., None] * np.array([1, 0, -1]), 0, 255)


def red_of(paper: np.ndarray) -> np.ndarray:
    return np.dstack([np.full(paper.shape[:2], 254.0), 166 + 1.5 * (paper[..., 1] - 220), 158 + 1.6 * (paper[..., 1] - 220)])


def sheet() -> np.ndarray:
    """The kit's sheet: fibres of one pixel, and both boxes' inner line just outside `DRAWN`."""
    height, width = ss.PAGE_MASTER[1], ss.PAGE_MASTER[0]
    out = PAPER + np.random.default_rng(5676).normal(0, 4, (height, width))[..., None]
    for x, y in so.SLOTS:
        x0, y0 = (x - ss.PAGE_AT[0]) * ss.K, (y - ss.PAGE_AT[1]) * ss.K
        a, b, c, d = (round(v) for v in (x0 + so.DRAWN[0] * ss.K, y0 + so.DRAWN[1] * ss.K, x0 + so.DRAWN[2] * ss.K, y0 + so.DRAWN[3] * ss.K))
        out[b - 4:d + 4, a - 4:a] = out[b - 4:d + 4, c:c + 4] = LINE
        out[b - 4:b, a - 4:c + 4] = out[d:d + 4, a - 4:c + 4] = LINE
    return np.clip(out, 0, 255)


class SlotOverlayTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.sheet = sheet()
        x, y = so.SLOTS[1]
        grain = np.random.default_rng(1).normal(0, 5, (so.ART_SIZE[1], so.ART_SIZE[0]))[..., None]
        cls.art = np.clip(red_of(window_art()[y:y + so.ART_SIZE[1], x:x + so.ART_SIZE[0]]) + grain * (0, 1, 1), 0, 255)
        cls.master = so.compose(cls.art, so.FIBRE_COLOUR["hardware.schem_no_item"])

    def test_the_master_has_the_kits_size_and_the_arts_colours_specks_and_spread(self):
        self.assertEqual(self.master.shape, (so.SIZE[1], so.SIZE[0], 3))
        found = so.likeness(self.master, self.art)
        self.assertLess(np.abs(np.subtract(*found["mean"])).max(), 1.5)
        self.assertGreater(found["correlation"], 0.85)
        self.assertLess(abs(found["spread"][0] / found["spread"][1] - 1), 0.15)

    def test_a_speck_has_a_crisp_edge_that_is_no_square(self):
        art = np.full((so.ART_SIZE[1], so.ART_SIZE[0], 3), 200.0)
        art[30:33, 40:43] = 100
        dark = 200 - so.specks(art)[..., 0]
        self.assertGreater(np.abs(np.diff(dark, axis=1)).max(), 40)                        # the edge takes two or three pixels
        widths = {int((row > 50).sum()) for row in dark if (row > 50).any()}
        self.assertGreater(len(widths), 3)

    def test_the_fibres_run_in_every_direction_and_repeat(self):
        plane = so.fibres()
        self.assertTrue(np.array_equal(plane, so.fibres()))
        across, down = np.abs(np.diff(plane, axis=1)).mean(), np.abs(np.diff(plane, axis=0)).mean()
        self.assertLess(abs(across / down - 1), 0.15)
        self.assertLessEqual(np.abs(plane).max(), 3)

    def test_the_drawn_place_lies_between_the_lines_of_both_boxes(self):
        for slot in so.SLOTS:
            box = so.box_lines(self.sheet, slot)
            self.assertLess(np.abs(np.subtract(box, so.DRAWN)).max(), 0.3, (slot, box))   # 0.28 unit is one pixel of the sheet

    def test_the_manifest_holds_both_masters(self):
        rows = {p["id"]: p for p in json.loads(build_kit.MANIFEST.read_text())["parts"]}
        self.assertEqual(set(so.PARTS), set(build_kit.SLOT_OVERLAYS))
        for ident, name in so.PARTS.items():
            row = rows[ident]
            self.assertEqual((row["status"], row["size"], row["provenance"]), ("master", list(so.SIZE), f"rule:slot_overlay:{ident}"))
            self.assertEqual(row["source_arts"], [name.split("-")[0]])


if __name__ == "__main__":
    unittest.main()
