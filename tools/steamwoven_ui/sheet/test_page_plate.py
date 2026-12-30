"""ARC-UI-6102: the plate of the character sheet's three pages, on synthetic arts (no original pixel)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import iron_fill  # noqa: E402
from tools.steamwoven_ui.sheet import page_plate as p, page_sockets  # noqa: E402


def plate(height=80, width=90, seed=1) -> np.ndarray:
    """Two flat tones with a little noise: a dark ground and one light patch."""
    out = 40.0 + np.random.default_rng(seed).normal(0, 1.2, (height, width))
    out[25:55, 30:62] += 28
    return np.repeat(out[..., None], 3, -1) * np.array([1.0, 0.98, 1.05])


class PagePlateTests(unittest.TestCase):
    def test_drawn_plate_keeps_the_arts_tone_and_place_and_is_crisp(self):
        art = plate()
        full = p.draw(art, seed=3)
        self.assertEqual(full.shape, (288, 324, 3))
        small = full @ p.LUMA
        inside, outside = small[110:180, 125:205], small[10:70, 10:310]
        self.assertAlmostEqual(inside.mean(), (art[30:50, 35:57] @ p.LUMA).mean(), delta=3)
        self.assertAlmostEqual(outside.mean(), (art[3:19, 3:86] @ p.LUMA).mean(), delta=3)
        across = small[120:170, 90:126]                                     # over the patch's left edge (30 units = 108 px)
        self.assertGreater(np.abs(np.diff(across, axis=1)).max(1).mean(), 5)   # a step inside a pixel or two, not a blur over the 3.6 px of an art's pixel
        self.assertGreater(outside.std(), 1.0)                              # no flat fill

    def test_same_seed_same_plate(self):
        self.assertTrue((p.draw(plate(), seed=3) == p.draw(plate(), seed=3)).all())

    def test_edge_is_bright_at_the_top_and_left_and_black_outside(self):
        art = np.full((325, 235, 3), 45.0)
        art[0], art[1], art[2] = 60, 165, 82
        art[3:, 0:2] = 130
        full = p.edge(np.full((1170, 846, 3), 45.0), art, "skills", seed=1) @ p.LUMA
        self.assertGreater(full[5, 300:500].mean(), 130)
        self.assertGreater(full[400:600, 3].mean(), 105)
        self.assertLess(full[400:600, 835].mean(), 50)
        self.assertLess(full[400:600, 844:].max(), 1)
        self.assertLess(full[0, 0], 1)
        self.assertLess(full[1160:, :60].max(), 60)                          # no light hook round the lower left corner
        self.assertLess(abs(full[500, 400] - 45), 3)

    def test_cell_lines_are_dark_above_and_light_below(self):
        full = p.cells(np.full((400, 400, 3), 40.0), ((20, 20, 60, 60),), 2, sunk=0.75)[..., 0]
        middle = round(40 * p.K)
        self.assertLess(full[round(21 * p.K), middle], 30)
        self.assertGreater(full[round(59 * p.K), middle], 50)
        self.assertLess(full[middle, round(21 * p.K)], 30)
        self.assertGreater(full[middle, round(59 * p.K)], 50)
        self.assertAlmostEqual(full[middle, middle], 30, delta=0.1)
        self.assertEqual(full[10, 10], 40)

    def test_pits_lie_where_the_viewer_puts_the_buttons(self):
        """`PageSockets` holds the tool's fit to the pits, so a number may lie up to 0.05 units off its pit; the pit stays under the button (drawn radius 14.9 at least)."""
        table = page_sockets.source_table()
        for art, (x, y) in enumerate(p.SKILL_PITS + p.TECH_PITS, 302):
            self.assertLess(np.hypot(x - table[art][0], y - table[art][1]), 0.06, art)
        self.assertLess(p.PIT, 14.9 - 0.5)

    def test_panels_and_strip_keep_every_accepted_pixel_and_end_at_the_brass(self):
        """A synthetic page: grey iron, four brass frames with a dark inside and their feet; the alpha is whole over all of them and nothing beyond one pixel round them."""
        yy, xx = p._grid((1170, 846))
        page, part = np.full((1170, 846, 3), 50.0), np.zeros((1170, 846), bool)
        for y in p.PANEL_ROWS:
            outer, inner = p._cover(yy, xx, 12, y, 226, y + 56) > 0.5, p._cover(yy, xx, 13, y + 1, 225, y + 55) > 0.5
            page[outer], page[inner] = (180, 130, 60), (12, 9, 6)
            part |= p._cover(yy, xx, 13, y + 1, 225, y + 55) > 0.5
            for x0, x1, low in p.FOOT:
                foot = p._cover(yy, xx, x0, y + 50, x1, y + low) > 0.99
                page[foot] = (60, 42, 25)                                   # dark bronze: a threshold on brass would lose it (review of #6102)
                part |= foot
        alpha = p.panels(page)
        self.assertGreater(alpha[part].min(), 0.99)
        near = p.ndi.binary_dilation(part, np.ones((3, 3)), iterations=7)
        self.assertLess(alpha[~near].max(), 0.01)
        out = p.lay(np.full((1170, 846, 3), 99.0), page, alpha, shadow=0.6)
        self.assertLess(abs(out[part] - page[part]).max(), 1.0)
        self.assertAlmostEqual(out[400, 838, 0], 99, delta=1)
        band = p.strip(page)
        self.assertEqual(band[round(80 * p.K), round(120 * p.K)], 1)
        self.assertEqual(band[round(62.5 * p.K), round(120 * p.K)], 0)       # the pack's waves over the frame are left out
        with self.assertRaisesRegex(ValueError, "panel at row 63"):
            p.panels(np.full((1170, 846, 3), 50.0))

    def test_pits_are_black_and_nothing_else_changes(self):
        for places, radius in ((p.SKILL_PITS, p.PIT), (p.TECH_PITS, p.PIT), (p.SPELL_PITS, p.SPELL_PIT)):
            page = p.pits(np.full((1170, 846, 3), 50.0), places, radius)[..., 0]
            yy, xx = p._grid(page.shape)
            far = np.full(page.shape, np.inf)
            for x, y in places:
                self.assertEqual(page[round(y * p.K), round(x * p.K)], 0)
                far = np.minimum(far, np.hypot(xx - x, yy - y))
            self.assertTrue((page[far > radius + 0.3] == 50).all())
            self.assertTrue((page[far < radius - 0.3] == 0).all())

    def test_clean_plates_hold_no_button_panel_strip_or_line(self):
        shape = (325, 235)
        base = np.repeat(np.random.default_rng(5).normal(45, 2, shape)[..., None], 3, -1)
        arts = {page: base.copy() for page in p.ARTS}
        arts["skills"][p._discs(shape, p.SKILL_WELLS, 16)] = 0
        for y in p.PANEL_ROWS:
            arts["skills"][y:y + 56, 12:225] = (200, 140, 40)
            arts["skills"][y + 50:y + 61, 51:188] = (200, 140, 40)
            arts["skills"][y + 62:y + 64, 50:190] *= np.array([0.66, 0.84])[:, None, None]
            arts["skills"][y + 56:y + 62, 3:234] = np.minimum(arts["skills"][y + 56:y + 62, 3:234] * 0.87, 200)
        arts["technology"][p._discs(shape, p.TECH_WELLS, 16)] *= 0.5
        arts["technology"][p.STRIP[1]:p.STRIP[3], p.STRIP[0]:p.STRIP[2]] = (20, 25, 60)
        arts["technology"][p._lines(shape, p.TECH_CELLS, 1)] = 5
        arts["spells"][p._discs(shape, p.SPELL_WELLS, 12.5)] = (200, 150, 60)
        arts["spells"][p._lines(shape, p.SPELL_CELLS, 2)] = 5
        for x0, y0, x1, y1 in p.TECH_CELLS:
            arts["technology"][y0 + 1:min(y1 - 1, 325), x0 + 1:x1 - 1] *= p.TECH_CELL_TONE
        for page, plate in p.clean_plates(arts).items():
            inner = plate[4:320, 4:228] @ p.LUMA
            self.assertGreater(np.percentile(inner, 0.2), 33, page)
            self.assertLess(np.percentile(inner, 99.8), 58, page)

    def test_iron_fill_gives_texture_repeats_and_refuses_a_hole_at_the_edge(self):
        image = np.random.default_rng(2).normal(60, 5, (90, 90, 3))
        hole = np.zeros((90, 90), bool)
        hole[32:58, 32:58] = True
        first = iron_fill.fill(image, hole, ~hole)
        self.assertTrue((first == iron_fill.fill(image, hole, ~hole)).all())
        self.assertGreater(first[hole].std(), 3.5)                          # a smooth fill (ARC-UI-5969's grey ring) has almost none
        hole[0, 40] = True
        with self.assertRaises(ValueError):
            iron_fill.fill(image, hole, ~hole)


if __name__ == "__main__":
    unittest.main()
