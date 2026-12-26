"""Tests of strip_details.py on synthetic pictures (the private venv: numpy, scipy, Pillow)."""
from __future__ import annotations

import re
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

    def test_the_eye_of_the_key_is_the_originals_square(self) -> None:
        """ARC-UI-3138: a cut-out of a few pixels keeps its form: 3 x 3 pixels, open to its corners."""
        _, outlines, holes = sd.SIGNS["skills_button"]
        sign = sd.cover(outlines, holes, 39, 1.0, corner=(0, 0))
        self.assertEqual(0, sign[19:22, 7:10].max())
        self.assertGreater(min(sign[18, 7:10].min(), sign[22, 7:10].min(), sign[19:22, 6].min(), sign[19:22, 10].min()), 0.8)       # the drawing tool paints a polygon's last fine line too

    def test_a_sunk_sign_is_dark_up_left_and_light_down_right_of_its_colour(self) -> None:
        sign = self.parts["glyph.combat_button"]
        right, down = sd.SIGN_SHIFT["combat_button"]
        at = lambda x, y: sign[round((y + down - sd.DOME[1] + 19.5) * sd.S), round((x + right - sd.DOME[0] + 19.5) * sd.S)]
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


    def test_a_sleeve_has_a_rivet_and_a_dark_foot_and_a_tube_one_line_of_light(self) -> None:
        art = np.full((159, 800, 3), 100.0)
        art[44:] = 30
        plane = sd.Plane(*sd.CANVAS["dial"])
        sd.lamps(plane, art, np.zeros(plane.out.shape[:2]))
        light = plane.out[..., :3].mean(2)
        at = lambda x, y: light[int(y * sd.KY), int(x * sd.KX) - 576]
        (left, right), (y, r) = sd.HEADS[2], sd.RIVET
        middle = (left + right) / 2
        self.assertGreater(at(middle - 0.4 * r, y - 0.4 * r), 1.5 * at(middle + 0.7 * r, y + 0.7 * r))
        self.assertLess(at(left + 0.7, 45.0), 0.6 * at(left + 0.7, 41.0))
        column = light[int(41.3 * sd.KY):int(44.7 * sd.KY), int(267 * sd.KX) - 576]
        self.assertLess(column.argmax(), len(column) / 2)
        self.assertLessEqual((column > 0.85 * column.max()).sum(), 2)


class DialTests(unittest.TestCase):
    def test_the_ring_is_a_circle_and_the_ribs_are_quiet(self) -> None:
        plane = sd.Plane(sd.CANVAS["dial"][0], (150, 160))
        r, turn = sd.dial_polar(plane)
        light = np.where(r > 14.6, 90.0, 50.0 + 20 * np.sign(np.sin(np.radians(turn * 30))))
        picture = np.dstack([light, light, light, np.clip((16.4 - r) * sd.KX + 0.5, 0, 1)])
        done = sd.quiet_dial(plane, picture, np.zeros(r.shape), np.zeros((159, 800, 3)))
        reach = [r[(np.abs(turn - a) < 2) & (done[..., 3] > 0.5)].max() for a in (-150, -120, -60, 120, 150)]
        self.assertLess(max(reach) - min(reach), 0.35)
        self.assertAlmostEqual(16.4 + sd.RIM[1], float(np.mean(reach)), delta=0.2)
        band = (r > 8) & (r < 11)
        self.assertLess(done[band][:, 0].std(), 0.5 * light[band].std())
        self.assertLess(abs(done[band][:, 0].mean() - light[band].mean()), 2)

    def test_wear_keeps_the_mean_and_nothing_else_is_touched(self) -> None:
        image, cover = np.full((80, 90, 3), 90.0), np.zeros((80, 90))
        cover[10:70, 10:80] = 1
        done = sd.iron(image, cover, 1)
        self.assertLess(abs(done[cover > 0].mean() - 90), 1.5)
        self.assertGreater(done[cover > 0].std(), 3)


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

    def test_the_lamps_place_is_the_games(self) -> None:
        text = (Path(sd.__file__).resolve().parents[2] / "src/Arcanum.Presentation/SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        x, y = re.search(r"LampSocketX = ([\d.]+), LampSocketY = ([\d.]+)", text).groups()
        self.assertEqual((float(x), float(y)), sd.LAMP_SOCKET)
        self.assertIn('new("hardware.hud_gem", %d, %d)' % sd.CANVAS["lamp"][0], text)
        for at, corner, scale, original in zip(sd.LAMP_SOCKET, sd.CANVAS["lamp"][0], (sd.KX, sd.KY), (623, 21)):
            self.assertLess(abs((corner + at) / scale - original), 0.05)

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
