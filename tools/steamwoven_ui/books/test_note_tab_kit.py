"""ARC-UI-3309: tests of the logbook note tab kit parts (`note_tab_kit.py`): the analytic outline of the idle and the lit flag, the tent alpha, the hole fill, the idle-to-lit construction, the gates and the manifest rows. A synthetic pack frame only."""
from __future__ import annotations

import json
import unittest
from pathlib import Path

try:
    from . import build_kit, pngio, note_tab_kit as nk
except ImportError:  # run as a script
    import build_kit  # type: ignore
    import pngio  # type: ignore
    import note_tab_kit as nk  # type: ignore


def synthetic_pack(index: int, holes: int = 0) -> pngio.Image:
    """A 184 x 164 idle frame: wood-brown everywhere, the idle flag in the original's mean paper colour with a dark rim at its left edge and a dark 'symbol' square in it, and `holes` transparent pixels inside the symbol."""
    w, h = nk.PACK_SIZE
    data = bytearray(w * h * 4)
    s, off = nk.slide(index), nk.TABS[index][3]
    paper = tuple(int(round(c)) for c in nk.PAPER_IDLE)
    made = 0
    for y in range(h):
        for x in range(w):
            u, v = (x + 0.5) / 4, (y + 0.5) / 4
            if nk.in_flag(index, False, u, v):
                colour = paper
                if u < s + off + nk.LEFT_U + nk.RIM_U:
                    colour = tuple(int(c * 0.62) for c in paper)        # the shaded rim
                if s + off + 11 <= u < s + off + 15 and 8 <= v < 14:
                    colour = (45, 35, 25)                              # the symbol
            else:
                colour = (58, 46, 36)
            alpha = 255
            if made < holes and 4 * (s + off + 12) <= x < 4 * (s + off + 13) and 36 <= y < 38:
                alpha, made = 0, made + 1
            data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((*colour, alpha))
    return pngio.Image(w, h, data)


class OutlineTests(unittest.TestCase):
    def test_idle_flag_stands_out_by_three_units_per_tab_and_has_a_left_edge(self):
        for index in range(len(nk.TABS)):
            s, off = nk.slide(index), nk.TABS[index][3]
            self.assertEqual(s, 3.0 * (index + 1))
            self.assertTrue(nk.in_flag(index, False, s + off + 10, 5))
            self.assertFalse(nk.in_flag(index, False, s + off - 1, 5), "left of the slide is the page edge")
            self.assertFalse(nk.in_flag(index, False, nk.RIGHT_U + s + off + 0.5, 5), "right of the right edge is the shadow")
            self.assertFalse(nk.in_flag(index, False, s + off + 12, 40), "under the slanted edge is the cover strip")

    def test_lit_flag_is_the_same_for_every_tab_and_open_to_the_left(self):
        for index in range(len(nk.TABS)):
            off = nk.TABS[index][3]
            self.assertTrue(nk.in_flag(index, True, 0.2, 5), "the lit flag reaches the part's left edge")
            self.assertTrue(nk.in_flag(index, True, nk.RIGHT_U + off - 0.5, 5))
            self.assertFalse(nk.in_flag(index, True, nk.RIGHT_U + off + 0.5, 5))

    def test_blesscurse_is_one_unit_further_right(self):
        index = [t[0] for t in nk.TABS].index("blesscurse")
        self.assertEqual(nk.TABS[index][3], 1)
        self.assertTrue(nk.in_flag(index, True, nk.RIGHT_U + 0.5, 5))
        self.assertFalse(nk.in_flag(index, True, nk.RIGHT_U + 1.5, 5))
        self.assertFalse(nk.in_flag(0, True, nk.RIGHT_U + 0.5, 5), "the others end at 25")

    def test_alpha_is_open_where_the_part_ends_and_clear_below_the_slant(self):
        w, h = nk.MASTER
        for index in range(len(nk.TABS)):
            idle, lit = nk.flag_alpha(index, False), nk.flag_alpha(index, True)
            self.assertEqual(idle[0][int((nk.slide(index) + nk.TABS[index][3] + 12) * nk.PPU[0])], 1.0, "the flag runs up to the part's top row")
            self.assertEqual(lit[10][0], 1.0)
            self.assertEqual(idle[10][0], 0.0)
            self.assertEqual(idle[h - 1][w - 1], 0.0)
            worst = max(abs(lit[j + 1][i] - lit[j][i]) for i in range(w) for j in range(h - 1))
            self.assertLessEqual(worst, 0.7, "a tent, not a stair")


class BuildTests(unittest.TestCase):
    def test_holes_are_filled_from_their_neighbours(self):
        image = synthetic_pack(0, holes=4)
        rgb, holes = nk.read_rgba(image)
        self.assertEqual(sum(sum(row) for row in holes), 4)
        count = nk.fill_holes(rgb, holes)
        self.assertEqual(count, 4)
        self.assertFalse(any(any(row) for row in holes))

    def test_pair_passes_the_gates_and_the_lit_face_is_lighter_paper_with_an_open_left(self):
        for index in (0, 3, 6):
            idle, lit = nk.build_pair(synthetic_pack(index, holes=2), index)
            self.assertEqual((idle.w, idle.h), nk.MASTER)
            self.assertEqual(nk.gates(idle, index, False, nk.flag_alpha(index, False)), [])
            self.assertEqual(nk.gates(lit, index, True, nk.flag_alpha(index, True)), [])
            a, b = nk.paper_mean(idle, index, False), nk.paper_mean(lit, index, True)
            for k in range(3):
                self.assertGreater(b[k], a[k] * 1.05, "the lit paper is lifted")

    def test_the_idle_flag_starts_at_its_slide_and_ink_in_the_shade_reaches_both_faces(self):
        """ARC-UI-5209: the first 3 units of the idle flag are its shaded paper, not the cover: a symbol that starts there (the masks) is cut in neither face."""
        index = 2
        s, off = nk.slide(index), nk.TABS[index][3]
        self.assertTrue(nk.in_flag(index, False, s + off + 0.1, 5))
        self.assertFalse(nk.in_flag(index, False, s + off - 0.1, 5))
        pack = synthetic_pack(index)
        w = nk.PACK_SIZE[0]
        for y in range(40, 60):
            for x in range(int(4 * (s + off + 1.25)), int(4 * (s + off + 2.5))):
                pack.data[(y * w + x) * 4:(y * w + x) * 4 + 3] = bytes((18, 14, 8))
        idle, lit = nk.build_pair(pack, index)
        for face, left in ((idle, s + off), (lit, off)):
            o = (int(12.5 * nk.PPU[1]) * face.w + int((left + 1.9) * nk.PPU[0])) * 4
            self.assertEqual(face.data[o + 3], 255)
            self.assertLess(nk.lum(list(face.data[o:o + 3])), 60, "the ink in the shade is drawn")

    def test_lit_rim_is_undone_no_dark_vertical_band(self):
        index = 1
        _idle, lit = nk.build_pair(synthetic_pack(index), index)
        row = 100
        line = [sum(lit.data[(row * lit.w + x) * 4:(row * lit.w + x) * 4 + 3]) / 3 for x in range(0, 40)]
        self.assertLess(max(line) - min(line), 18.0, f"the lit flag's left side has a band: {[round(v) for v in line]}")

    def test_layer_over_base_round_trip(self):
        """Laid over a base the part changes only the flag: outside it every pixel is the base's own, inside (alpha 255) every pixel is the part's."""
        index = 2
        idle, lit = nk.build_pair(synthetic_pack(index), index)
        for part, alpha in ((idle, nk.flag_alpha(index, False)), (lit, nk.flag_alpha(index, True))):
            base = (31, 77, 123)
            for j in range(part.h):
                for i in range(part.w):
                    o = (j * part.w + i) * 4
                    a = part.data[o + 3] / 255.0
                    over = [round(part.data[o + k] * a + base[k] * (1 - a)) for k in range(3)]
                    if part.data[o + 3] == 0:
                        self.assertEqual(over, list(base))
                    elif part.data[o + 3] == 255:
                        self.assertEqual(over, list(part.data[o:o + 3]))
                    self.assertAlmostEqual(a, alpha[j][i], delta=0.01)

    def test_ghost_beyond_the_original_symbol_is_erased_and_the_band_never_mirrors_a_symbol(self):
        index = 3
        w, h = nk.PACK_SIZE
        pack = synthetic_pack(index)
        s, off = nk.slide(index), nk.TABS[index][3]
        # a ghost arc 2 units from the symbol and a symbol close to the right edge (it would reflect into the band)
        for y in range(80, 100):
            for x in range(int(4 * (s + off + 17)), int(4 * (s + off + 17)) + 3):
                pack.data[(y * w + x) * 4:(y * w + x) * 4 + 3] = bytes((45, 35, 25))
        orig = pngio.Image(46, 41, bytearray(46 * 41 * 4))
        for y in range(8, 14):                      # the original's symbol: the square only, opaque dark ink
            for x in range(int(s + off + 11), int(s + off + 15)):
                orig.data[(y * 46 + x) * 4:(y * 46 + x) * 4 + 4] = bytes((30, 25, 20, 255))
        ink = nk.original_ink(orig)
        self.assertTrue(ink, "the original frame holds the symbol")
        idle, lit = nk.build_pair(pack, index, orig)
        self.assertGreater(nk.ink_beyond(nk.render(nk.read_rgba(pack)[0], nk.flag_alpha(index, False)), index, False, ink), 20, "the ghost is there before")
        rgb = nk.read_rgba(pack)[0]
        self.assertGreater(nk.erase_beyond_symbol(rgb, index, ink), 0, "the ghost is erased")
        for face, is_lit in ((idle, False), (lit, True)):
            self.assertLessEqual(nk.ink_beyond(face, index, is_lit, ink), 4, "no ink beyond the symbol's extent")
        # the real symbol survives in the idle face
        cx, cy = int((s + off + 13) * idle.w / 46), int(11 * idle.h / 41)
        o = (cy * idle.w + cx) * 4
        self.assertLess(nk.lum(list(idle.data[o:o + 3])), nk.SYMBOL_INK, "the symbol's ink is still there")

    def test_wrong_pack_size_is_refused(self):
        with self.assertRaises(nk.KitError):
            nk.render([[[0.0, 0.0, 0.0]] * 10] * 10, nk.flag_alpha(0, False))

    def test_part_ids_follow_the_manifest(self):
        self.assertEqual(nk.part_ids("tab_note"), ("plate.tab_note", "plate.tab_note_pressed"))
        self.assertEqual(len(nk.all_part_ids()), 14)
        self.assertEqual(sorted(nk.TABS[i][1] for i in range(7)), [265, 266, 267, 268, 269, 270, 271])


class ManifestTests(unittest.TestCase):
    def test_the_fourteen_rows_are_masters_with_a_rule_record(self):
        rows = {p["id"]: p for p in json.loads((Path(__file__).resolve().parent / "kit.json").read_text(encoding="utf-8"))["parts"]}
        for ident in nk.all_part_ids():
            part = rows[ident]
            self.assertEqual(part["status"], "master", ident)
            self.assertEqual(part["provenance"], f"rule:note_tab_kit:{ident}")
            self.assertEqual(part["used_by"], ["G11"])
        for _key, art, stem, _off in nk.TABS:
            self.assertEqual(rows[f"plate.{stem}"]["source_arts"], [str(art)])
            self.assertEqual(rows[f"plate.{stem}"]["size"], list(nk.MASTER))

    def test_build_kit_lists_the_pressed_rows(self):
        self.assertEqual([p["id"] for p in build_kit.note_tab_pressed_parts()], [nk.part_ids(stem)[1] for _k, _a, stem, _o in nk.TABS])


if __name__ == "__main__":
    unittest.main()
