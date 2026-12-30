"""Tests of stone_sign.py (ARC-UI-3356) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import json
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.controls import small_kit, stone_sign as ss  # noqa: E402

LIGHT, DARK, STONE = (255.0, 120.0, 120.0), (150.0, 0.0, 24.0), (45.0, 44.0, 46.0)


def art_of(button: ss.Button) -> np.ndarray:
    """A flat stone with the button's sign in two kinds of cells."""
    cells = ss.sign_cells(button.shape, button.units)
    yy, xx = np.indices(cells.shape)
    art = np.full((*cells.shape, 3), STONE)
    art[cells & ((xx + yy) % 2 == 0)] = LIGHT
    art[cells & ((xx + yy) % 2 == 1)] = DARK
    return art


class SignTests(unittest.TestCase):
    def test_the_shapes_cover_the_originals_cells(self):
        counts = {b.name: int(ss.sign_cells(b.shape, b.units).sum()) for b in ss.BUTTONS}
        self.assertEqual(counts["follow_scroll_up"], 1 + 3 + 5 + 7 + 9 + 11)
        self.assertEqual(counts["follow_scroll_dwn"], 11 + 9 + 7 + 5 + 3 + 1)
        self.assertEqual(counts["spelltech_add"], 45 + 36 + 8)        # two bars of 3 x 15 with their crossing once, eight flares
        self.assertEqual(counts["spelltech_minus"], 39 + 4)

    def test_every_cell_keeps_its_own_colour_and_none_is_mixed(self):
        for b in ss.BUTTONS:
            art, size = art_of(b), (b.units[0] * 8, b.units[1] * 8)
            colour, cover = ss.sign_picture(art, b.shape, b.units, size)
            whole = ss.coverage(b.shape, b.units, b.units) > 0.999
            for y, x in zip(*np.nonzero(whole)):
                self.assertTrue(np.allclose(colour[y * 8:y * 8 + 8, x * 8:x * 8 + 8], art[y, x]), (b.name, x, y))
                self.assertTrue(np.allclose(cover[y * 8:y * 8 + 8, x * 8:x * 8 + 8], 1), (b.name, x, y))

    def test_a_sign_stands_on_the_originals_place(self):
        for b in ss.BUTTONS:
            cells, cover = ss.sign_cells(b.shape, b.units), ss.coverage(b.shape, b.units, b.master)
            yy, xx = np.indices(cells.shape) + 0.5
            my, mx = np.indices(cover.shape) + 0.5
            for original, made in (((xx * cells).sum() / cells.sum(), (mx * cover).sum() / cover.sum() * b.units[0] / b.master[0]),
                                   ((yy * cells).sum() / cells.sum(), (my * cover).sum() / cover.sum() * b.units[1] / b.master[1])):
                self.assertAlmostEqual(original, made, delta=0.05, msg=b.name)

    def test_the_slot_is_dark_up_left_and_lit_down_right(self):
        b = ss.BUTTONS[1]
        art = art_of(b)
        art[17, 10:22], art[14:17, 22] = 120.0, 120.0
        ground = np.full((114, 114, 3), 45.0)
        image = ss.sunk(ground, art, b, (114, 114), shadow=0.95, lip=0.7)
        k = 114 / 32
        self.assertLess(image[int(13.5 * k), int(15.5 * k)].mean(), 25)
        self.assertGreater(image[int(17.5 * k), int(15.5 * k)].mean(), 60)
        self.assertTrue(np.allclose(image[int(24 * k), int(15.5 * k)], 45, atol=1))

    def test_the_pressed_sign_throws_its_red_light_round_it(self):
        b = ss.BUTTONS[0]
        art = art_of(b)
        art[7, 13:18] = (120.0, 28.0, 30.0)
        image = ss.glowing(np.full((114, 114, 3), 45.0), art, b, (114, 114))
        near, far = image[int(7.4 * 114 / 32), 55], image[4, 4]
        self.assertGreater(near[0] - near[1], 40)
        self.assertTrue(np.allclose(far, 45, atol=1))


class StoneTests(unittest.TestCase):
    def test_a_stone_takes_the_originals_broad_colour_and_keeps_its_grain(self):
        b = ss.BUTTONS[0]
        grain = np.random.default_rng(1).normal(0, 8, (114, 114, 1))
        made = ss.toned(np.clip(90 + grain, 1, 255) * np.ones(3), art_of(b), ss.clear_of(b, 1), (114, 114), b.units, ss.TONE)
        self.assertTrue(np.allclose(made.mean((0, 1)), STONE, atol=1.5))
        self.assertGreater(made[..., 0].std(), 2.5)

    def test_the_slab_button_is_dark_at_the_right_and_the_bottom_and_when_pressed_all_round(self):
        b = ss.BUTTONS[2]
        slab = np.full((1254, 1254, 3), 90.0)
        art = art_of(b)
        art[0], art[:, 0] = 174.0, 174.0
        idle, pressed = (ss.slab_stone(slab, art, b, b.master, pressed=p) for p in (False, True))
        self.assertGreater(idle[1, 60].mean(), 120)
        self.assertGreater(idle[20, 1].mean(), 120)
        for image, x, y in ((idle, 118, 20), (idle, 60, 46), (pressed, 60, 1), (pressed, 1, 20), (pressed, 118, 20), (pressed, 60, 46)):
            self.assertLess(image[y, x].mean(), 10, (x, y))


class PanelTests(unittest.TestCase):
    def test_the_wide_button_is_stone_down_to_its_lower_edge_and_dark_only_at_the_right(self):
        b = next(b for b in ss.BUTTONS if b.name == "followerarrow_dwn")
        made = ss.slab_stone(np.full((1254, 1254, 3), 90.0), art_of(b), b, b.master, pressed=False)
        self.assertGreater(made[47, 20:200].mean(), 0.8 * made[24, 20:60].mean())
        self.assertLess(made[20, 238].mean(), 10)

    def test_a_button_wider_than_the_slab_takes_two_pieces_joined_in_the_middle(self):
        slab = np.full((1254, 1254, 3), 90.0)
        slab[500:] = 150.0
        made = ss.slab_cut(slab, (67, 13), (240, 48))
        self.assertEqual(made.shape, (48, 240, 3))
        self.assertTrue(np.allclose(made[24, 5], 90, atol=1) and np.allclose(made[24, 100], 90, atol=1))
        self.assertGreater(made.min(), 85)                                               # no gap between the two
        self.assertTrue(np.allclose(made[24, 140], 150, atol=1) and np.allclose(made[24, 235], 150, atol=1))

    def test_the_rivets_stand_on_the_stone_with_a_shadow_at_their_lower_right(self):
        b = next(b for b in ss.BUTTONS if b.name == "followerarrow_dwn")
        made = ss.riveted(np.full((48, 240, 3), 60.0), np.full((48, 240, 3), 200.0), b, b.master)
        k = 240 / 67
        for x, y in ss.RIVETS:
            at = lambda dx, dy: made[int((y + dy) * k), int((x + dx) * k)].mean()
            self.assertGreater(at(0, 0), 190)
            self.assertLess(at(2.2, 2.2), at(-2.2, -2.2) - 8)
        self.assertTrue(np.allclose(made[24, 120], 60, atol=1))


class ManifestTests(unittest.TestCase):
    def test_the_buttons_agree_with_the_kit(self):
        parts = {part["id"]: part for part in json.loads((Path(ss.__file__).parents[1] / "kit.json").read_text())["parts"]}
        for b in ss.BUTTONS:
            self.assertEqual(parts[f"plate.{b.name}"]["size"], list(b.master))
            self.assertEqual((small_kit.button_named(b.name).units, small_kit.button_named(b.name).folder), (b.units, b.folder))
            for state in b.states:
                self.assertEqual(parts[f"plate.{b.name}{state}"]["provenance"], f"rule:stone_sign:plate.{b.name}{state}")


if __name__ == "__main__":
    unittest.main()
