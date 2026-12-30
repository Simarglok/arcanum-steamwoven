"""ARC-UI-4453: pressed_centre.py on synthetic pictures only (needs numpy, scipy and Pillow: the private venv of `schematic.py`; skipped without them)."""
from __future__ import annotations

import json
import math
import tempfile
import unittest
from pathlib import Path

try:
    import numpy as np
    from PIL import Image
except ImportError:  # the system python has neither
    np = None

from tools.steamwoven_ui.checks import centring_check, socket_check
from tools.steamwoven_ui.sheet import school_kit

PLATE = socket_check.Socketed("plate.lilgrnbut", (23, 23), None, True, 137)
RING = "hardware.hud_top_ring"
SCALE = 2.4            # px a unit at 2560 x 1440
SIDE = 23 * SCALE
RING_PX = 72
CORNER = (90, 40)


def radius(size: int, dx: float = 0.0, dy: float = 0.0):
    ys, xs = np.mgrid[0:size, 0:size] + 0.5
    return xs - size / 2 - dx, ys - size / 2 - dy, np.hypot(xs - size / 2 - dx, ys - size / 2 - dy)


def layer(colours, alpha):
    return np.round(np.dstack([colours, np.clip(alpha, 0, 1) * 255]))


def ball(size: int = 84):
    x, y, r = radius(size)
    light = np.exp(-(np.hypot(x + 0.24 * size, y + 0.24 * size) / (0.09 * size)) ** 2)[..., None]
    return layer(np.array([28, 27, 6]) * (1 - light) + np.array([190, 190, 150]) * light, size / 2 - 1 - r)


def down(size: int = 84, dx: float = 0.0):
    """The pressed look: the upper left darker, the lower right rim brass."""
    x, y, r = radius(size, dx)
    lit = (x + y > 0.35 * size) & (r > 0.4 * size)
    colours = np.where(lit[..., None], np.array([170, 120, 50]), np.array([2, 2, 0]))
    return layer(colours, np.where(lit | (x + y < 0), 0.6, 0.0) * (r < size / 2 - 1))


def brass(size: int = 108):
    x, y, r = radius(size)
    return layer(np.repeat((np.array([200, 150, 60]) + 0.0)[None, None], size, 0).repeat(size, 1) - ((x + y) * 0.4)[..., None], np.minimum(r - 0.36 * size, 0.48 * size - r))


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class PressedCentreTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.kit = self.root / "baked"
        (self.kit / "x1").mkdir(parents=True)
        (self.root / "pressed").mkdir()
        self.over = down()
        self.save_kit()

    def save(self, path: Path, picture) -> None:
        Image.fromarray(np.clip(np.rint(picture), 0, 255).astype(np.uint8), "RGBA").save(path)

    def save_kit(self):
        for name, texture in ((PLATE.name, ball()), (PLATE.name + "_pressed", self.over), ("glyph.fate_but", np.zeros((84, 84, 4))), (RING, brass())):
            self.save(self.kit / "x1" / f"{name}.png", texture)

    def frame(self, face_px=(0.0, 0.0), pressed=True, drop=()):
        """The rendered crop of one held button, the face moved by `face_px` from the ring's middle, and its capture; the rows of one button."""
        from tools.steamwoven_ui.checks import pressed_centre, tab_render_check as t
        ring_at = (CORNER[0] + 20, CORNER[1] + 20)
        face_at = (ring_at[0] + RING_PX / 2 - SIDE / 2, ring_at[1] + RING_PX / 2 - SIDE / 2)
        ys, xs = np.mgrid[0:112, 0:112]
        out = np.tile(np.array([90.0, 70.0, 50.0, 255.0]), (112 * 112, 1))
        # As the bars draw it: the ring, then the face over its inner edge.
        layers = [(t.read(self.kit / "x1" / f"{RING}.png"), ring_at, RING_PX, (0, 0)), (t.read(self.kit / "x1" / f"{PLATE.name}.png"), face_at, SIDE, face_px)]
        if pressed:
            layers.append((t.read(self.kit / "x1" / f"{PLATE.name}_pressed.png"), face_at, SIDE, face_px))
        for texture, at, side, shift in layers:
            top = t.sampled(texture, (at[0] + shift[0] - CORNER[0], at[1] + shift[1] - CORNER[1]), (side, side), xs.ravel(), ys.ravel())
            top[:, :3] *= top[:, 3:4] / 255.0
            out = top + out * (1 - top[:, 3:4] / 255.0)
        self.save(self.root / "pressed" / "one.png", out.reshape(112, 112, 4))

        def row(label, at, side):
            return {"label": label, "x": at[0], "y": at[1], "w": side, "h": side, "shift": [0, 0]}
        kit = [row(PLATE.name, face_at, SIDE), row("glyph.fate_but", face_at, SIDE), row(PLATE.name + "_pressed", face_at, SIDE), row(RING, ring_at, RING_PX)]
        entry = {"button": "FatePoints", "art": 137, "picture": "one.png", "corner": list(CORNER), "kit": [e for e in kit if e["label"] not in drop]}
        (self.root / "pressed" / "play-2560x1440.json").write_text(json.dumps({"schema": 1, "window": "play", "size": [2560, 1440], "step": "x1", "buttons": [entry]}))
        before, pressed_centre.BUTTONS = pressed_centre.BUTTONS, {"play": (137,)}
        try:
            (found,) = pressed_centre.rows(self.root, self.kit, {PLATE.name: PLATE}, ("2560x1440",))
        finally:
            pressed_centre.BUTTONS = before
        return found

    def test_a_pressed_dome_on_the_opening_passes_and_a_moved_one_reads_its_shift(self):
        base = self.frame()
        self.assertTrue(base.passed, base)
        self.assertEqual((137, "pressed FatePoints", RING), (base.art, base.state, base.part))
        for move in ((2.0, 0.0), (0.0, -2.0), (-2.0, 1.0)):
            found = self.frame(face_px=move)
            self.assertFalse(found.passed, (move, found))
            for axis in (0, 1):
                self.assertAlmostEqual(-move[axis], found.pixels[axis] - base.pixels[axis], delta=0.05)
                self.assertAlmostEqual(found.pixels[axis] / SCALE, found.offset[axis], places=6)

    def test_the_picture_has_to_show_the_pressed_look(self):
        found = self.frame(pressed=False)
        self.assertFalse(found.passed)
        self.assertRegex(found.note, "does not look like|shows the idle face")

    def test_a_pressed_layer_painted_off_its_plate_moves_the_dome(self):
        base = self.frame()
        self.over = down(dx=5.0)
        self.save_kit()
        found = self.frame()
        self.assertLess(found.pixels[0], base.pixels[0] - 0.3)

    def test_what_is_not_there_fails_by_name(self):
        self.assertIn("plate.lilgrnbut_pressed is not drawn", self.frame(drop=(PLATE.name + "_pressed",)).note)
        self.assertIn("hardware.hud_top_ring is not drawn", self.frame(drop=(RING,)).note)
        (self.root / "pressed" / "one.png").unlink()
        (self.root / "pressed" / "play-2560x1440.json").unlink()
        from tools.steamwoven_ui.checks import pressed_centre
        found = pressed_centre.rows(self.root, self.kit, {PLATE.name: PLATE})
        self.assertEqual([(window, size) for window in ("play", "new-character") for size in centring_check.SIZES], [(row.window, row.size) for row in found])
        self.assertTrue(all(not row.passed and "no capture of the held buttons" in row.note and math.isinf(row.distance) for row in found))
        self.assertIn("6 rows (button, size), 6 fail", pressed_centre.table_text(found))


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class MenuButtonTests(unittest.TestCase):
    """ARC-UI-5553: Back and Next, whose pressed state is a whole face of its own."""

    PART = socket_check.Socketed("plate.backbut", (61, 61), school_kit.Circle(61, 61, 28.5, 28.05, 27.73, 0.4), False, 323)
    UNIT = 2                       # texture px a unit, drawn at as many device px
    SIDE = 122
    RING_SIDE = 172

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        (self.root / "baked" / "x1").mkdir(parents=True)
        (self.root / "pressed").mkdir()

    def face(self, colour, painted):
        """A ball cut on the socket (28.5, 28.05), its lit face inside the black gap painted at `painted` (units), with a sign."""
        ys, xs = (np.mgrid[0:self.SIDE, 0:self.SIDE] + 0.5) / self.UNIT
        inner = np.hypot(xs - painted[0], ys - painted[1])
        colours = np.where((inner < 26.4)[..., None], np.array(colour, dtype=float), 0.0)
        colours[(abs(xs - 28) < 8) & (abs(ys - 27) < 3)] = (190, 30, 20)
        return layer(colours, (28.0 - np.hypot(xs - 28.5, ys - 28.05)) * self.UNIT + 0.5)

    def measure(self, painted=(28.44, 27.86), move=(0, 0), roll=0, shown="_pressed", label="plate.backbut_pressed"):
        from tools.steamwoven_ui.checks import pressed_centre, tab_render_check as t
        faces = {"": self.face((70, 72, 30), (28.5, 28.05)), "_pressed": np.roll(self.face((45, 40, 22), painted), roll, axis=1)}
        ys, xs = np.mgrid[0:self.RING_SIDE, 0:self.RING_SIDE] + 0.5
        # The ring's opening stands on the socket: the button's corner is (29, 30) px in the ring's rectangle, so the opening's middle is (86, 86.1).
        r = np.hypot(xs - 86.0, ys - 86.1)
        ring = layer(np.array([200, 150, 60]) - ((xs + ys) * 0.25)[..., None], np.minimum(r - 60, 82 - r))
        for name, texture in (("plate.backbut", faces[""]), ("plate.backbut_pressed", faces["_pressed"]), ("hardware.menu_ring", ring)):
            Image.fromarray(np.clip(np.rint(texture), 0, 255).astype(np.uint8), "RGBA").save(self.root / "baked" / "x1" / f"{name}.png")
        height = width = self.RING_SIDE + 20
        ys, xs = np.mgrid[0:height, 0:width]
        out = np.tile(np.array([90.0, 70.0, 50.0, 255.0]), (height * width, 1))
        for texture, at, side in ((ring, (10, 10), self.RING_SIDE), (faces[shown], (39 + move[0], 40 + move[1]), self.SIDE)):
            top = t.sampled(np.round(texture), at, (side, side), xs.ravel(), ys.ravel())
            top[:, :3] *= top[:, 3:4] / 255.0
            if texture is not ring:      # the button's soft shadow lies over the ring, under the face
                circle = self.PART.circle
                shade = [school_kit.shadow_alpha(circle, (x + 0.5 - at[0]) / self.UNIT, (y + 0.5 - at[1]) / self.UNIT, 1 / self.UNIT) for y, x in zip(ys.ravel(), xs.ravel())]
                out[:, :3] *= 1 - np.array(shade)[:, None]
            out = top + out * (1 - top[:, 3:4] / 255.0)
        Image.fromarray(np.clip(np.rint(out.reshape(height, width, 4)), 0, 255).astype(np.uint8), "RGBA").save(self.root / "pressed" / "one.png")

        def row(name, x, y, side):
            return {"label": name, "x": x, "y": y, "w": side, "h": side, "shift": [0, 0]}
        entry = {"button": "Back", "art": 323, "picture": "one.png", "corner": [100, 50], "kit": [row(label, 139, 90, self.SIDE), row("hardware.menu_ring", 110, 60, self.RING_SIDE)]}
        (self.root / "pressed" / "new-character-2560x1440.json").write_text(
            json.dumps({"schema": 1, "window": "new-character", "size": [2560, 1440], "step": "x1", "buttons": [entry]}))
        before, pressed_centre.BUTTONS = pressed_centre.BUTTONS, {"new-character": (323,)}
        try:
            (found,) = pressed_centre.rows(self.root, self.root / "baked", {self.PART.name: self.PART}, ("2560x1440",))
        finally:
            pressed_centre.BUTTONS = before
        return found

    def test_a_whole_pressed_face_on_the_opening_passes_and_a_moved_one_fails(self):
        base = self.measure()
        self.assertTrue(base.passed, base)
        self.assertEqual((323, "pressed Back", "hardware.menu_ring"), (base.art, base.state, base.part))
        self.assertLess(max(abs(v) for v in base.laid), 0.05)
        self.assertFalse(self.measure(move=(0.4, 0)).passed, "a face less than half a pixel off its ring fails too (ARC-UI-5966)")
        found = self.measure(move=(1.5, -1))
        self.assertFalse(found.passed)
        self.assertAlmostEqual(-1.5, found.pixels[0] - base.pixels[0], delta=0.05)
        self.assertAlmostEqual(1, found.pixels[1] - base.pixels[1], delta=0.05)

    def test_a_face_painted_off_its_outline_moves_the_dome(self):
        base, found = self.measure(), self.measure(painted=(28.94, 27.86))
        self.assertFalse(found.passed)
        self.assertAlmostEqual(-0.5, found.offset[0] - base.offset[0], delta=0.1)

    def test_a_face_that_moves_with_its_outline_is_counted_once(self):
        base, found = self.measure(), self.measure(roll=1)
        self.assertAlmostEqual(-1, found.pixels[0] - base.pixels[0], delta=0.1)
        self.assertFalse(self.measure(roll=1, move=(-1.8, 0)).passed)

    def test_the_idle_face_is_not_taken_for_the_pressed_one(self):
        self.assertFalse(self.measure(shown="").passed)
        self.assertIn("plate.backbut_pressed is not drawn", self.measure(shown="", label="plate.backbut").note)


if __name__ == "__main__":
    unittest.main()
