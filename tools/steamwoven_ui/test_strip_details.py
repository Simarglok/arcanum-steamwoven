"""Tests of strip_details.py on synthetic pictures (the private venv: numpy, scipy, Pillow)."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

from tools.steamwoven_ui import gauge_kit
from tools.steamwoven_ui import strip_details as sd

GREEN, GLOSS, INK = (40, 39, 12), (220, 220, 180), ((110, 28, 32), (80, 28, 32))


def frames(root: Path) -> None:
    """The four buttons: a dome with a gloss at the upper left and its sign in two colours; pressed without the gloss."""
    y, x = np.mgrid[:39, :39] + 0.5
    r, turn = np.hypot(x - sd.DOME[0], y - sd.DOME[1]), np.degrees(np.arctan2(y - sd.DOME[1], x - sd.DOME[0]))
    odd = ((np.floor(x) + np.floor(y)) % 2 == 1)[..., None]
    for number, outlines, holes in sd.SIGNS.values():
        folder = root / "census" / "frames" / f"{number}-button"
        folder.mkdir(parents=True)
        sign = sd.cover(outlines, holes, 39, 1.0, corner=(0, 0))[..., None] > 0.5
        for state in range(3):
            art = np.zeros((39, 39, 4)) + (*GREEN, 255)
            if state != 1:
                art[(np.abs(r - 17.6) < 0.7) & (np.abs(turn + 135) < 40), :3] = GLOSS
            art[..., :3] = np.where(sign, np.where(odd, INK[1], INK[0]), art[..., :3])
            art[r > 19.6] = 0
            Image.fromarray(art.astype(np.uint8), "RGBA").save(folder / f"f{state}.png")


class ButtonTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        with tempfile.TemporaryDirectory() as folder:
            frames(Path(folder))
            cls.parts = sd.buttons(Path(folder))

    def test_every_button_has_its_four_parts_on_one_canvas(self) -> None:
        self.assertEqual(16, len(self.parts))
        self.assertEqual({(138, 138, 4)}, {p.shape for p in self.parts.values()})

    def test_the_dome_is_a_round_disc_in_the_middle_of_the_canvas(self) -> None:
        alpha = self.parts["plate.combat_button"][..., 3]
        y, x = np.mgrid[:138, :138] + 0.5
        self.assertAlmostEqual(69, float((x * alpha).sum() / alpha.sum()), 2)
        self.assertAlmostEqual(69, float((y * alpha).sum() / alpha.sum()), 2)
        self.assertLess(np.abs(alpha - alpha.T).max(), 1e-6)

    def test_the_gloss_lies_at_the_upper_left_alone(self) -> None:
        light = self.parts["plate.combat_button"][..., :3].mean(2)
        step = 17.6 * sd.S / 2 ** 0.5
        self.assertGreater(light[round(69 - step), round(69 - step)], 120)
        self.assertLess(light[round(69 + step), round(69 + step)], 45)

    def test_a_sunk_sign_is_dark_up_left_and_light_down_right_of_its_colour(self) -> None:
        sign = self.parts["glyph.combat_button"]
        at = lambda x, y: sign[round((y - sd.DOME[1] + 19.5) * sd.S), round((x - sd.DOME[0] + 19.5) * sd.S)]
        self.assertLess(at(10.5, 15)[:3].max(), 40)
        self.assertGreater(at(21.3, 17.3)[:3].min(), 50)
        self.assertGreater(at(16, 13)[0] - at(16, 13)[1], 40)

    def test_pressed_darkens_the_gloss_and_hover_does_not(self) -> None:
        step = round(69 - 17.6 * sd.S / 2 ** 0.5)
        self.assertGreater(self.parts["plate.spells_button_pressed"][step, step, 3], 120)
        self.assertEqual(0, self.parts["plate.spells_button_hover"][step, step, 3])


class LampRowTests(unittest.TestCase):
    def test_the_lit_sections_burn_between_the_caps(self) -> None:
        between = [(left[1] + sd.TUBE_GAP, right[0]) for left, right in zip(sd.HEADS[::2], sd.HEADS[1::2])]
        self.assertEqual(10, len(between))
        for (left, right), tube in zip(between, gauge_kit.RAIL_TUBES):
            self.assertEqual((round(left * sd.KX), round(right * sd.KX)), tube)
        self.assertLess(abs(sum(sd.ROW["tube"]) / 2 * sd.KY - gauge_kit.RAIL_MIDDLE), 0.6)

    def test_no_pins_stand_after_the_fifth_and_the_tenth_lamp(self) -> None:
        self.assertFalse([x for x in sd.PINS if 397 < x < 407 or x > 567])
        self.assertEqual(24, len(sd.PINS))

    def test_caps_and_pins_stand_on_a_clear_ground(self) -> None:
        art = np.full((159, 800, 3), 120.0)
        plane = sd.Plane(*sd.CANVAS["dial"])
        sd.lamps(plane, art, np.zeros(plane.out.shape[:2]))
        alpha = plane.out[..., 3]
        self.assertGreater(alpha[round(42 * sd.KY), round(219 * sd.KX) - 576], 0.99)
        self.assertEqual(0, alpha[round(42 * sd.KY), round(402 * sd.KX) - 576])
        self.assertEqual(0, alpha[: round(37 * sd.KY)].max())


class HousingTests(unittest.TestCase):
    def test_a_part_goes_to_the_originals_place_and_colour(self) -> None:
        for name in ("left", "right", "dial", "lamp"):
            with self.subTest(name):
                units = np.zeros((sd.SHEET[1], sd.SHEET[0], 3)) + (255, 0, 255)
                (left, top), (sx, sy), (w, h) = sd.CELLS[name]
                part = sd.mask(name) > 0.5
                units[sy:sy + h, sx:sx + w][part] = 90
                picture = units.repeat(12, 0).repeat(12, 1)
                art = np.zeros((159, 800, 3)) + 20
                room = art[top:top + h, left:left + w]
                room[part[:room.shape[0]]] = (150, 140, 130)
                plane = sd.Plane(*sd.CANVAS[name])
                record = sd.housing(picture, art, name, plane)
                self.assertLess(max(abs(a - b) for a, b in zip(record["drawn"], record["original"])), 0.7)
                solid = plane.out[..., 3] > 0.99
                self.assertLess(np.abs(np.median(plane.out[solid][:, :3], axis=0) - (150, 140, 130)).max(), 12)

    def test_the_two_brackets_are_no_mirror_of_each_other(self) -> None:
        self.assertGreater(np.abs(sd.mask("left") - sd.mask("right")[:, ::-1]).mean(), 0.02)


class LensTests(unittest.TestCase):
    def test_the_glass_is_round_and_the_lit_one_brighter(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            for number, red in ((182, 60), (183, 230)):
                place = Path(folder) / "census" / "frames" / f"{number}-lamp"
                place.mkdir(parents=True)
                Image.new("RGBA", (14, 14), (red, 10, 12, 255)).save(place / "f0.png")
            dark, lit = sd.lens(Path(folder), 182), sd.lens(Path(folder), 183)
        self.assertEqual((0, 255), (lit[1, 1, 3], lit[24, 24, 3]))
        self.assertGreater(lit[24, 24, 0], dark[24, 24, 0] + 120)
        self.assertGreater(lit[12, 12, 1], lit[36, 12, 1] + 20)          # the glass's light at the upper left


if __name__ == "__main__":
    unittest.main()
