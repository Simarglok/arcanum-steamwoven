"""Tests of reading_backdrop.py (ARC-UI-2931) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_kit  # noqa: E402
import cast_shadow  # noqa: E402
import reading_backdrop as rb  # noqa: E402

WOOD, PAPER = np.array([40.0, 30.0, 25.0]), np.array([200.0, 190.0, 160.0])


def frame_with(box, scale: int = rb.PACK_K, paper=PAPER, wood=WOOD) -> np.ndarray:
    frame = np.tile(wood, (rb.UNITS[1] * scale, rb.UNITS[0] * scale, 1))
    x0, y0, x1, y1 = (v * scale for v in box)
    frame[y0:y1, x0:x1] = paper
    return frame


class PagesShadeTests(unittest.TestCase):
    def test_the_pages_shade_the_lower_and_right_flap_only_and_a_weaker_shadow_is_not_doubled(self):
        scale, corner = 4, (40, 23)
        book = np.zeros((400 * scale, 668 * scale, 3))
        cover = book[23 * scale:378 * scale, 40 * scale:601 * scale]
        cover[:] = 60
        cover[345 * scale:] = 40                                                            # the drawing has a weak shadow of its own on the lower flap
        light = cast_shadow.pages_shade(book, corner, scale)

        def at(picture, x, y):
            return picture[round((y + corner[1]) * scale), round((x + corner[0]) * scale)]

        for x, y in ((300, 350), (557, 200), (150, 348)):
            self.assertAlmostEqual(at(light, x, y) * at(book, x, y)[0], 0.33 * 60, delta=1.5, msg=f"{x}, {y}")
        self.assertAlmostEqual(at(light, 557, 350) * 40, 0.33 * 60, delta=4)               # the corner, where the two flaps' light is mixed
        for x, y in ((300, 200), (5, 200), (300, 5), (5, 350), (557, 5)):                   # the pages, the left and upper flap and the two corners the light reaches
            self.assertGreater(at(light, x, y), 0.99, f"{x}, {y}")
        self.assertEqual(light[10, 10], 1)


class CoverTests(unittest.TestCase):
    def test_a_box_is_covered_at_its_place_with_one_pixel_of_edge(self):
        cover = rb.box_cover((10.5, 5, 20, 15), 0, 4, (80, 100))
        self.assertEqual(rb.cover_box(cover), (42, 20, 80, 60))
        self.assertEqual(cover[40, 60], 1)
        self.assertEqual(cover[10, 60], 0)
        self.assertLess(rb.box_cover((10, 5, 20, 15), 3, 4, (80, 100))[20, 40], 0.01)   # a round corner is open

    def test_a_paper_is_cut_by_its_light_and_its_rules_do_not_open_it(self):
        frame = frame_with((100, 50, 300, 200))
        frame[400:408, 480:1100] = 0                                                      # a black rule inside
        frame[20:28, 20:28] = 255                                                         # a speck on the desk
        cover = rb.paper_cover(frame)
        self.assertEqual(rb.cover_box(cover), (400, 200, 1200, 800))
        self.assertEqual(cover[404, 700], 1)
        self.assertEqual(cover[24, 24], 0)

    def test_a_floor_adds_a_dim_part(self):
        frame = frame_with((100, 50, 300, 200))
        frame[760:800, 400:1200] = 60
        self.assertEqual(rb.cover_box(rb.paper_cover(frame))[3], 760)
        self.assertEqual(rb.cover_box(rb.paper_cover(frame, ((100, 185, 300, 200),)))[3], 800)

    def test_a_shaded_page_stack_is_whole_inside_its_outline(self):
        frame = frame_with((100, 50, 300, 200))
        frame[200:800, 1200:1220] = WOOD + 15
        cover = rb.paper_cover(frame, (), ((298, 52), (305, 52), (303, 198), (298, 198)))
        self.assertEqual(cover[500, 1210], 1)
        self.assertEqual(cover[780, 1218], 0)
        self.assertEqual(cover[500, 1230], 0)

    def test_the_stack_falls_dark_right_of_the_front_page_only(self):
        light = rb.fall_of((300, 100, 200, 0.1), (1600, 2672))
        self.assertEqual(light[300, 1300], 1)
        self.assertAlmostEqual(light[900, 1300], 0.1)
        self.assertEqual(light[900, 1190], 1)

    def test_a_frame_without_a_sheet_is_refused(self):
        with self.assertRaises(rb.ReadingError):
            rb.paper_cover(np.tile(WOOD, (60, 60, 1)))


class ShadowTests(unittest.TestCase):
    def test_a_moved_shadow_lies_right_and_below_only(self):
        cover = rb.box_cover((20, 20, 60, 60), 0, 2, (200, 200))
        dark = rb.shadow_of(cover, (rb.Shadow(0.5, 0.2, (10, 10)),), 2)
        self.assertAlmostEqual(dark[100, 130], 0.5, places=2)
        self.assertAlmostEqual(dark[130, 100], 0.5, places=2)
        self.assertLess(dark[100, 30], 0.01)
        self.assertLess(dark[100, 146], 0.01)
        self.assertLess(dark[45, 136], 0.01)                                              # the swept corner stays slanted

    def test_the_darkest_shadow_counts(self):
        cover = np.zeros((60, 60))
        square = ((5, 5), (25, 5), (25, 25), (5, 25))
        dark = rb.shadow_of(cover, (rb.Shadow(0.3, 0.1, polygon=square), rb.Shadow(0.6, 0.1, polygon=square)), 2)
        self.assertAlmostEqual(dark[30, 30], 0.6, places=2)


class SheetTests(unittest.TestCase):
    def cut(self):
        sheet = rb.Sheet(1, "", "", (120, 70, 280, 180), (rb.Shadow(0.5, 0.5, (6, 6)),))
        return rb.cut_sheet(sheet, frame_with((100, 50, 300, 200)), frame_with((100, 50, 300, 200), 1, PAPER * 0.9))

    def test_the_sheet_takes_the_originals_mean_and_the_rest_is_clear(self):
        rgba, facts = self.cut()
        np.testing.assert_allclose(rgba[500, 800], [180, 171, 144, 255], atol=0.01)
        self.assertEqual(facts["cover_units"], [100, 50, 300, 200])
        self.assertEqual(rgba[100, 100, 3], 0)

    def test_a_move_lays_the_packs_object_farther(self):
        sheet = rb.Sheet(1, "", "", (120, 70, 280, 180), (), move=(8, -4))
        _, facts = rb.cut_sheet(sheet, frame_with((100, 50, 300, 200)), frame_with((102, 49, 302, 199), 1))
        self.assertEqual(facts["cover_units"], [102, 49, 302, 199])

    def test_the_shadow_is_black_at_half_cover(self):
        rgba, _ = self.cut()
        np.testing.assert_allclose(rgba[500, 1212], [0, 0, 0, 127.5], atol=2)

    def test_no_wood_of_the_pack_stays_in_the_edge(self):
        frame = frame_with((100, 50, 300, 200))
        frame[200:800, 400] = (PAPER + WOOD) / 2
        cover = rb.paper_cover(frame)
        np.testing.assert_allclose(rb.clean_edge(frame, cover)[500, 400], PAPER)


class TableTests(unittest.TestCase):
    def test_the_manifest_holds_every_piece_at_its_size(self):
        parts = {p["id"]: p for p in json.loads((Path(rb.__file__).parent / "kit.json").read_text())["parts"]}
        for ident, (_x, _y, width, height) in rb.PIECES.items():
            self.assertEqual((parts[ident]["size"], parts[ident]["status"]), ([width, height], "master"), ident)
        for ident, sheet in rb.SHEETS.items():
            self.assertEqual((parts[ident]["size"], parts[ident]["source_arts"], parts[ident]["status"]), (list(rb.SHEET_PX), [str(sheet.art)], "master"), ident)
        self.assertEqual(set(rb.PIECES), {build_kit.READING_SIDE, build_kit.READING_DESK})
        self.assertEqual(set(rb.SHEETS), build_kit.READING_SHEETS)
        self.assertEqual(rb.PIECES[build_kit.READING_DESK][2:], build_kit.READING_DESK_SIZE)

    def test_the_books_shadow_stands_at_the_arts_own_place(self):
        shadow, = rb.SHEETS["sheet.bookbackground"].shadows
        self.assertEqual(shadow.polygon, tuple((x - 132, y) for x, y in cast_shadow.BOOK_OUTLINE))

    def test_the_two_desk_pieces_meet(self):
        side, desk = rb.PIECES.values()
        self.assertEqual((side[0] + side[2], desk[0] + desk[2]), (desk[0], rb.fb.ZONE[0]))


class StripShadeTests(unittest.TestCase):
    def test_it_darkens_the_clear_desk_and_the_shadow_and_leaves_the_object(self):
        sheet = np.zeros((1440, 4, 4))
        sheet[:, 1] = (200, 150, 100, 255)                                                     # the object
        sheet[:, 2, 3] = 0.5 * 255                                                             # its cast shadow
        out = rb.strip_shade(sheet)
        self.assertEqual([round(v / 255, 2) for v in out[10, (0, 2), 3]], [0.38, 0.69])         # 1 - 0.62 and 1 - 0.62 * 0.5
        np.testing.assert_array_equal(out[:, 1], sheet[:, 1])
        np.testing.assert_array_equal(out[70:], sheet[70:])

    def test_the_open_column_beside_the_side_bar_has_its_shade_in_every_step(self):
        wood = np.full((1440, 12, 3), 100.0)
        desk, steps = rb.desk_pictures(wood, True)
        self.assertEqual([tuple(steps[s].shape) for s in ("x2-3", "x1-2", "x1-3")], [(960, 8, 4), (720, 6, 4), (480, 4, 4)])
        for image, open_column in ((desk, True), (steps["x2-3"], True), (steps["x1-2"], True), (steps["x1-3"], False)):
            self.assertAlmostEqual(image[5, 0, 0], 62 if open_column else 100, delta=1)
            self.assertAlmostEqual(image[5, 1, 0], 100, delta=1)
            self.assertAlmostEqual(image[-1, 0, 0], 100, delta=1)
        self.assertEqual(rb.desk_pictures(wood, False)[1], {})

    def test_the_arts_that_have_it(self):
        self.assertEqual({s.art for s in rb.SHEETS.values() if s.strip}, {477, 487, 633, 817})


class BuildTests(unittest.TestCase):
    def test_a_build_writes_the_eight_masters_and_the_desk_is_the_plank_without_a_seam(self):
        with tempfile.TemporaryDirectory() as folder:
            root, pack, out = Path(folder) / "local", Path(folder) / "pack", Path(folder) / "out"
            for name, size in (("board.inttop", (2880, 150)), ("board.intbotom", (2880, 570))):
                (root / "masters").mkdir(parents=True, exist_ok=True)
                Image.new("RGB", size, (50, 40, 30)).save(root / "masters" / f"{name}.png")
            for sheet in rb.SHEETS.values():
                art, frame = root / "census" / "frames" / sheet.frame / "f0.png", pack / "interface" / f"{sheet.pack}-f000.png"
                for path, picture in ((art, frame_with((180, 30, 460, 370), 1)), (frame, frame_with((180, 30, 460, 370)))):
                    path.parent.mkdir(parents=True, exist_ok=True)
                    Image.fromarray(picture.astype(np.uint8)).save(path)
            with self.assertRaises(rb.pk.PlankError):                                          # no original art to take the plank from
                rb.build(root, pack, out)
            self.assertFalse(out.exists())
            rng = np.random.default_rng(1)
            bare, wood = rng.uniform(20, 90, (400, 800, 3)), rng.integers(20, 90, (1440, 2880, 3)).astype(float)
            with mock.patch.object(rb.pk, "bare_plank", return_value=bare), mock.patch.object(rb.pk, "load", return_value=wood):
                record = rb.build(root, pack, out)
            self.assertEqual(set(record["outputs"]), set(rb.PIECES) | set(rb.SHEETS))
            for ident in record["outputs"]:
                self.assertEqual(Image.open(out / f"{ident}.png").size, rb.PIECES[ident][2:] if ident in rb.PIECES else rb.SHEET_PX, ident)
            pieces = [np.asarray(Image.open(out / f"{ident}.png"))[..., :3] for ident in rb.PIECES]
            np.testing.assert_array_equal(np.concatenate(pieces, 1)[100:1400], wood[100:1400])
            np.testing.assert_array_equal(pieces[1][:, 1:], wood[:, rb.SIDE_PX + 1:])                     # the desk is the bare wood to its first and last row (ARC-UI-5964)
            self.assertLess(pieces[0][:40].mean(), 0.7 * wood[:40, :rb.SIDE_PX].mean())        # the side bar lies in the upper strip's shade
            for ident, sheet in rb.SHEETS.items():
                corner = np.asarray(Image.open(out / f"{ident}.png"))[10, 10, 3]
                self.assertAlmostEqual(corner, 0.38 * 255 if sheet.strip else 0, delta=1, msg=ident)


if __name__ == "__main__":
    unittest.main()
