"""Tests of slot_overlay.py (ARC-UI-5676) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import json
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_kit  # noqa: E402
import schematic_surface as ss  # noqa: E402
import slot_overlay as so  # noqa: E402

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
        cls.window, cls.sheet = window_art(), sheet()
        x, y = so.PAPER_OF
        cls.art = red_of(cls.window[y:y + so.ART_SIZE[1], x:x + so.ART_SIZE[0]])
        cls.master = so.compose(cls.sheet, cls.window, cls.art, so.GRAIN["hardware.schem_no_item"])

    def test_the_dye_is_found_from_the_paper_and_the_art(self):
        x, y = so.PAPER_OF
        own = self.window[y:y + so.ART_SIZE[1], x:x + so.ART_SIZE[0]]
        self.assertLess(np.abs(so.dyed(own, so.dye(own, self.art)) - self.art).max(), 0.5)

    def test_the_master_has_the_kits_size_and_the_arts_colours_and_spots(self):
        self.assertEqual(self.master.shape, (so.SIZE[1], so.SIZE[0], 3))
        found = so.likeness(self.master, self.art)
        self.assertLess(np.abs(np.subtract(*found["mean"])).max(), 1.5)
        self.assertGreater(found["correlation"], 0.8)

    def test_the_fibres_are_the_sheets_and_no_line_of_the_box_is_in_it(self):
        fine = self.master - so.broad(self.master, (4, 4))
        self.assertGreater(fine[..., 1].std(), 1.5)
        for edge in (fine[:4], fine[-4:], fine[:, :4], fine[:, -4:]):
            self.assertLess(abs(edge[..., 1].mean()), 1.5)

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
