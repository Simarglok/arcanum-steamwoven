"""ARC-UI-4481: tests of the menu strips' two round buttons (tools/steamwoven_ui/menus/menu_dome.py) on synthetic frames (no art)."""
from __future__ import annotations

import math
import unittest

from tools.steamwoven_ui.menus import big_button_kit as bk, menu_dome as md
from tools.steamwoven_ui.shared import pngio

MASTER = (222, 222)
FACE, SHADED = (60, 70, 20), (30, 35, 10)
LIT = {"nextbut": ((0, 230, 80), (0, 62, 35)), "backbut": ((250, 60, 60), (80, 11, 25))}
CELLS = {"nextbut": ((0, 160, 60), (0, 60, 30)), "backbut": ((200, 30, 30), (80, 10, 20))}


def frame(name: str, state: str) -> pngio.Image:
    """A frame as the original has it: an olive dome in black, the arrow in cells of one unit, no lines; pressed: the sign one unit lower and the dome dark outside SHADE."""
    image = pngio.Image(md.SIZE, md.SIZE, bytearray(md.SIZE * md.SIZE * 4))
    points, _ = md.arrow(name, state)
    down = 1 if state == "pressed" else 0
    for y in range(md.SIZE):
        for x in range(md.SIZE):
            u, v = x + 0.5, y + 0.5
            colour = (0, 0, 0)
            if math.hypot(u - md.CENTRE[0], v - md.CENTRE[1]) <= md.FACE:
                colour = SHADED if state == "pressed" and math.hypot(u - md.SHADE[0], v - md.SHADE[1]) > md.SHADE[2] else FACE
                if md.distance(u, v, points) < 0:
                    colour = (LIT if state == "hover" else CELLS)[name][0 if (x + y - down) % 2 else 1]
            image.data[(y * md.SIZE + x) * 4:(y * md.SIZE + x) * 4 + 4] = bytes((*colour, 255))
    return image


class MenuDomeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        frames = {name: {state: frame(name, state) for state in ("idle", "pressed", "hover")} for name in md.ARROWS}
        cls.parts = {name: md.parts(name, frames, MASTER, lambda i, j: 1.0) for name in md.ARROWS}
        cls.plain = {name: md.parts(name, frames, MASTER, lambda i, j: 1.0, {}) for name in md.ARROWS}

    def at(self, name: str, state: str, u: float, v: float) -> tuple[int, ...]:
        image = self.parts[name][state]
        x, y = int(u * MASTER[0] / md.SIZE), int(v * MASTER[1] / md.SIZE)
        return tuple(image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 3])

    def close(self, got, want, delta=6):
        self.assertTrue(all(abs(a - b) <= delta for a, b in zip(got, want)), (got, want))

    def test_both_buttons_have_one_dome_on_the_originals_circle(self):
        for name in md.ARROWS:
            image = self.parts[name]["idle"]
            cx, cy, r, _ = bk.face_circle(image, MASTER[0] / md.SIZE, md.CENTRE)
            self.assertAlmostEqual(cx, md.CENTRE[0], delta=0.05)
            self.assertAlmostEqual(cy, md.CENTRE[1], delta=0.05)
            self.assertAlmostEqual(r, md.FACE, delta=0.15)
        a, b = (self.parts[name] for name in ("nextbut", "backbut"))
        for state in a:
            for y in range(0, MASTER[1], 3):
                for x in range(0, MASTER[0], 3):
                    u, v = (x + 0.5) * md.SIZE / MASTER[0], (y + 0.5) * md.SIZE / MASTER[1]
                    if all(md.distance(u, v, md.arrow(name, state)[0]) > 2 for name in md.ARROWS):
                        k = (y * MASTER[0] + x) * 4
                        self.assertEqual(a[state].data[k:k + 3], b[state].data[k:k + 3], (state, u, v))

    def test_the_cells_are_one_unit_and_keep_their_two_colours(self):
        for name, (light, dark) in CELLS.items():
            stepped = md.deepened(light, dark, md.CELL_STEP["pressed"])
            for x, y in ((24, 27), (25, 27), (25, 28), (34, 30)):
                self.close(self.at(name, "idle", x + 0.5, y + 0.5), light if (x + y) % 2 else dark)
                self.close(self.at(name, "pressed", x + 0.5, y + 1.5), stepped[0] if (x + y) % 2 else stepped[1])

    def test_the_hover_picture_is_made_from_the_hover_frame(self):
        for name, colours in LIT.items():
            light, dark = md.deepened(*colours, md.CELL_STEP["hover"])
            for x, y in ((24, 27), (25, 27)):
                self.close(self.at(name, "hover", x + 0.5, y + 0.5), light if (x + y) % 2 else dark)

    def test_the_stronger_step_changes_only_the_lit_arrows_inside(self):
        for name in md.ARROWS:
            self.assertEqual(self.parts[name]["idle"].data, self.plain[name]["idle"].data)
            for state in md.CELL_STEP:
                a, b, points = self.parts[name][state], self.plain[name][state], md.arrow(name, state)[0]
                changed = [k for k in range(0, len(a.data), 4) if a.data[k:k + 4] != b.data[k:k + 4]]
                self.assertTrue(changed)
                unit = md.SIZE / a.w
                self.assertTrue(all(md.distance((k // 4 % a.w + 0.5) * unit, (k // 4 // a.w + 0.5) * unit, points) <= unit / 2 for k in changed))
                self.assertTrue(all(a.data[k + 3] == b.data[k + 3] for k in changed))

    def test_a_stronger_step_keeps_the_hues(self):
        light, dark = md.deepened((120, 30, 20), (80, 20, 10), 1.5)
        self.assertAlmostEqual(light[0] / light[1], 4)
        self.assertAlmostEqual(dark[0] / dark[2], 8)
        self.assertGreater(light[0], 120)
        full, rest = md.deepened((255, 96, 96), (80, 11, 25), 1.5)      # at full brightness the light cell stays as it is and the dark one gives the step
        self.assertEqual(full, (255, 96, 96))
        self.assertAlmostEqual(rest[0], 80 * md.DARK_FLOOR)
        self.assertEqual(md.deepened((10, 10, 10), (20, 20, 20), 1.5), ((10, 10, 10), (20, 20, 20)))

    def test_a_narrow_highlight_keeps_its_strength(self):
        # a light band one unit wide on the rim, read back as pixels of one unit: the kernel alone smears it, the corrections bring it back
        samples = []
        for y in range(md.SIZE):
            for x in range(md.SIZE):
                share = sum(1 for i in range(8) for j in range(8) if abs(math.hypot(x + (i + 0.5) / 8 - md.CENTRE[0], y + (j + 0.5) / 8 - md.CENTRE[1]) - 24.5) < 0.5) / 64
                if math.hypot(x + 0.5 - md.CENTRE[0], y + 0.5 - md.CENTRE[1]) <= md.FACE + 0.2:
                    samples.append((x + 0.5, y + 0.5, (40 + 200 * share,) * 3))
        table, plain = md._polar(samples), md._splat(samples)
        for angle in range(0, 360, 15):
            self.assertGreater(md._polar_at(table, 24.5, angle)[0], md._polar_at(plain, 24.5, angle)[0] + 20, angle)
            self.assertLess(md._polar_at(table, 22.8, angle)[0], 70, angle)

    def test_the_lines_follow_one_light_from_the_upper_left(self):
        # above a shaft the edge is dark, below it is light, at both buttons; Next's left end is dark, Back's right end light
        for name in md.ARROWS:
            for state, down in (("idle", 0), ("pressed", 1)):
                self.close(self.at(name, state, 28.5 if name == "nextbut" else 32.5, 21.5 + down), md.LINES["dark"])
                self.close(self.at(name, state, 28.5 if name == "nextbut" else 32.5, 35.5 + down), md.LINES["light"])
        self.close(self.at("nextbut", "idle", 12.5, 28.5), md.LINES["dark"])
        self.close(self.at("nextbut", "idle", 40.75, 20.75), md.LINES["glint"], 8)
        self.close(self.at("backbut", "idle", 18.25, 36.25), md.LINES["shade"], 8)
        self.close(self.at("backbut", "idle", 46.5, 28.5), md.LINES["light"])
        self.close(self.at("backbut", "idle", 46.5, 35.5), md.LINES["light"])       # two light lines meet round the outer corner

    def test_the_pressed_dome_is_shaded_outside_the_circle_only(self):
        self.close(self.at("nextbut", "pressed", 16, 14), SHADED)
        self.close(self.at("nextbut", "pressed", 28.5, 48), FACE)
        self.close(self.at("nextbut", "idle", 16, 14), FACE)

    def test_frames_of_one_art_are_refused(self):
        with self.assertRaises(ValueError):
            md.parts("nextbut", {"nextbut": {"idle": frame("nextbut", "idle")}}, MASTER, lambda i, j: 1.0)


if __name__ == "__main__":
    unittest.main()
