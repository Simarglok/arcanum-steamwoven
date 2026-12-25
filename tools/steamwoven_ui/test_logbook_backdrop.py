"""ARC-UI-2930: tests of logbook_backdrop.py on synthetic arrays only (no original art). Run with `python3 -B tools/steamwoven_ui/logbook_backdrop.py self-test` (private venv of schematic.py)."""
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import numpy as np  # noqa: E402

import logbook_backdrop as b  # noqa: E402


class LogbookBackdropTests(unittest.TestCase):
    def test_pieces_match_the_kit_manifest_and_tile_the_zone(self):
        parts = {p["id"]: p for p in json.loads((Path(__file__).resolve().parent / "kit.json").read_text())["parts"]}
        for ident, size in {**{k: v[2:] for k, v in b.PIECES.items()}, b.FRAME: b.FRAME_PX}.items():
            self.assertEqual(tuple(parts[ident]["size"]), size, ident)
            self.assertEqual((parts[ident]["batch"], parts[ident]["status"]), ("BD-C", "master"), ident)
        side, book = b.PIECES["backdrop.logbooks_side"], b.PIECES["backdrop.book_main"]
        self.assertEqual((side[2], book[0] + book[2]), (book[0], b.ZONE[0]))

    def test_build_kit_lists_the_same_ids(self):
        sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
        from tools.steamwoven_ui import build_kit
        self.assertEqual(set(b.PIECES), set(build_kit.LOGBOOK_PIECES))
        self.assertEqual(b.FRAME, build_kit.LOGBOOK_FRAME)

    def test_the_book_casts_its_shadow_to_the_right_and_below_only(self):
        wood = np.full((b.ZONE[1], b.ZONE[0], 3), 100.0)
        out = b.desk(wood, np.full((2160, b.ZONE[0], 3), 100.0))[..., 0]
        x0, y0, x1, y1 = (round(v * b.K) for v in (b.COVER[0] + b.BOOK_X, b.COVER[1], b.COVER[2] + b.BOOK_X, b.COVER[3]))
        self.assertAlmostEqual(out[700, x1 + 25], 44, delta=1)                                  # beside the cover
        self.assertAlmostEqual(out[y1 + 25, 1500], 44, delta=1)                                 # below it
        self.assertAlmostEqual(out[y1 + 25, x0 + 60], 100, delta=1)                             # the narrow strip at the lower left corner ...
        self.assertLess(out[y1 + 4, x0 + 60], 80)
        self.assertAlmostEqual(out[y0 + 80, x1 + 30], 100, delta=1)                             # ... and at the upper right one
        self.assertLess(out[y0 + 80, x1 + 6], 80)
        for row, column in ((700, x0 - 30), (700, x1 + 90), (y1 + 25, x0 - 10), (y0 + 5, x1 + 50)):
            self.assertAlmostEqual(out[row, column], 100, delta=1)

    def test_the_wood_beside_the_book_is_the_plank(self):
        wood = np.random.default_rng(5).integers(0, 255, (b.ZONE[1], b.ZONE[0], 3)).astype(float)
        out = b.compose(b.desk(wood, np.zeros((2160, b.ZONE[0], 3))), np.full((1440, 2286, 3), 200.0))
        self.assertTrue((out[100:1400, :b.SIDE_PX] == wood[100:1400, :b.SIDE_PX]).all())
        self.assertTrue((out[100:1400, 2770:] == wood[100:1400, 2770:]).all())
        self.assertTrue((out[700, b.SIDE_PX + 100] == 200).all())

    def test_the_cover_covers_exactly_its_rectangle(self):
        mask = b.cover_mask()
        x0, y0, x1, y1 = b.COVER
        self.assertAlmostEqual(mask.sum(), (x1 - x0) * (y1 - y0) * b.K ** 2, delta=1)
        self.assertEqual((x1 - x0, y1 - y0), b.FRAME_UNITS)

    def test_fit_pages_brings_the_page_colour_to_the_originals(self):
        book = np.full((1600, 2540, 3), (150.0, 140.0, 120.0))
        original = np.full((400, 635, 3), (140.0, 134.0, 121.0))
        out, _gain = b.fit_pages(book, original)
        self.assertTrue(np.allclose(b.page_mean(out, b.PACK_K), (140, 134, 121), atol=0.01))

    def test_scaling_an_open_frame_leaves_no_dark_edge(self):
        frame = np.zeros((1420, 2244, 4))
        frame[:, :56] = (90, 30, 30, 255)
        out = b.scale_to(frame, b.FRAME_PX)
        self.assertEqual(out.shape, (1278, 2022, 4))
        seen = out[600][out[600, :, 3] > 0]
        self.assertTrue((abs(seen[:, 0] - 90) <= 1).all())
        self.assertEqual(out[600, 1000, 3], 0)

    def test_clean_frame_covers_the_stray_line_with_the_cloth_beside_it(self):
        frame = np.full((40, 20, 4), 60.0)
        frame[-6:, :10] = 90
        frame[:, :b.FRAME_STRAY] = 200
        self.assertTrue((b.clean_frame(frame) == 60).all())

    def test_a_missing_input_is_an_error_not_a_picture(self):
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaises(b.LogbookError):
                b.build(Path(folder), Path(folder), Path(folder) / "out")
            self.assertFalse((Path(folder) / "out").exists())


if __name__ == "__main__":
    unittest.main()
