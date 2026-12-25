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

    @staticmethod
    def _wood():
        return np.repeat(np.linspace(60, 100, b.ZONE[1])[:, None, None], b.ZONE[0], 1) * np.ones(3)

    def _generated(self, wood):
        source = (wood - np.array([o for _, o in b.TONE])) / np.array([g for g, _ in b.TONE])
        return np.concatenate([source[:b.GENERATED_DOWN], source[:-b.GENERATED_DOWN]], 0)

    def test_mending_clean_wood_changes_nothing_but_the_lens_and_its_ring_band(self):
        wood = self._wood()
        out = b.mend_wood(wood, self._generated(wood))
        change = np.abs(out - wood).max(2)
        yy, xx = np.mgrid[0:b.ZONE[1], 0:b.ZONE[0]]
        near = np.hypot(xx - b.LENS[0], yy - b.LENS[1]) < sum(b.RING_BAND) + b.RING_FEATHER + 1
        self.assertLess(change[~near].max(), 1.0)

    def test_mending_takes_the_ring_shadow_and_the_spoiled_places_away(self):
        wood = self._wood()
        spoiled = wood.copy()
        spoiled[5:30, 400:490] = (40, 5, 5)                                                     # a remnant at the top strip
        yy, xx = np.mgrid[0:b.ZONE[1], 0:b.ZONE[0]]
        distance = np.hypot(xx - b.LENS[0], yy - b.LENS[1])
        spoiled[distance < 240] *= 0.4                                                          # the old shadow
        generated = self._generated(wood)
        generated[(distance > 160) & (distance < 172)] = (200, 150, 40)                         # the picture's own ring
        out = b.mend_wood(spoiled, generated)
        self.assertLess(np.abs(out - wood)[5:30, 400:490].max(), 1.0)
        outside = (distance > sum(b.RING_BAND) + b.RING_FEATHER + 1) & (distance < 300)
        self.assertLess(np.abs(out - wood).max(2)[outside].max(), 1.0)
        self.assertLess(out[distance < 300].max(), 110)                                         # no gold

    def test_old_cloth_beside_the_cover_is_covered_with_wood(self):
        wood = self._wood()
        spoiled, generated = wood.copy(), self._generated(wood)
        top, bottom = int(b.COVER[1] * b.K), int(np.ceil(b.COVER[3] * b.K))
        x0, x1, rows = b.CORNER
        rows -= b.FEATHER // 2 + 1                                                              # the last rows of the patch fade
        spoiled[bottom:bottom + rows - 1, x0 + 20:x1 - 20] = (120, 5, 5)                        # under the cover's right end, where only the masters' wood is used
        generated[top - 2 + b.GENERATED_DOWN:top + b.GENERATED_DOWN, 700:2500] = (120, 5, 5)    # the picture's cloth reaches above the new cover
        out = b.mend_wood(spoiled, generated)
        self.assertLess(np.abs(out - wood)[bottom:bottom + rows - 1, x0 + 20:x1 - 20].max(), 2.0)
        self.assertLess(np.abs(out - wood)[top - 2:top, 700:2500].max(), 2.0)

    def test_the_wood_away_from_the_mended_places_is_the_masters_own(self):
        wood = np.random.default_rng(5).integers(0, 255, (b.ZONE[1], b.ZONE[0], 3)).astype(float)
        out = b.compose(b.mend_wood(wood, np.zeros_like(wood)), np.full((1440, 2286, 3), 200.0))
        self.assertTrue((out[520:, :b.SIDE_PX] == wood[520:, :b.SIDE_PX]).all())
        self.assertTrue((out[100:1430, 2770:] == wood[100:1430, 2770:]).all())
        self.assertTrue((out[700, b.SIDE_PX + 100] == 200).all())

    def test_an_input_that_is_not_the_pinned_one_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "a.png"
            b.Image.new("RGB", (4, 4)).save(path)
            with self.assertRaises(b.LogbookError):
                b.pinned(path, b.GENERATED_SHA)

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
                b.build(Path(folder), Path(folder), Path(folder) / "previous", Path(folder) / "out")
            self.assertFalse((Path(folder) / "out").exists())


if __name__ == "__main__":
    unittest.main()
