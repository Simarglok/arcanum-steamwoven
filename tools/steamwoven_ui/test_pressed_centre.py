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

from tools.steamwoven_ui import centring_check, socket_check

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
        from tools.steamwoven_ui import pressed_centre, tab_render_check as t
        ring_at = (CORNER[0] + 20, CORNER[1] + 20)
        face_at = (ring_at[0] + RING_PX / 2 - SIDE / 2, ring_at[1] + RING_PX / 2 - SIDE / 2)
        ys, xs = np.mgrid[0:112, 0:112]
        out = np.tile(np.array([90.0, 70.0, 50.0, 255.0]), (112 * 112, 1))
        # As the bars draw it: the ring, then the face over its inner edge.
        layers = [(t.read(self.kit / "x1" / f"{RING}.png"), ring_at, RING_PX, (0, 0)), (t.read(self.kit / "x1" / f"{PLATE.name}.png"), face_at, SIDE, face_px)]
        if pressed:
            layers.append((t.read(self.kit / "x1" / f"{PLATE.name}_pressed.png"), face_at, SIDE, face_px))
        for texture, at, side, shift in layers:
            top = t.sampled(texture, (math.floor(at[0] + 0.5) + shift[0] - CORNER[0], math.floor(at[1] + 0.5) + shift[1] - CORNER[1]), (side, side), xs.ravel(), ys.ravel())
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
        from tools.steamwoven_ui import pressed_centre
        found = pressed_centre.rows(self.root, self.kit, {PLATE.name: PLATE})
        self.assertEqual(list(centring_check.SIZES), [row.size for row in found])
        self.assertTrue(all(not row.passed and "no capture of the held buttons" in row.note and math.isinf(row.distance) for row in found))
        self.assertIn("3 rows (button, size), 3 fail", pressed_centre.table_text(found))


if __name__ == "__main__":
    unittest.main()
