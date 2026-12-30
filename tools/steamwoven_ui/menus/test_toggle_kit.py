"""Tests of toggle_kit.py (ARC-UI-5675) on a synthetic button; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
from tools.steamwoven_ui.menus import toggle_kit as tk  # noqa: E402


def frame(number: int) -> np.ndarray:
    """A brass ring lit from the upper left, a dark groove and a dome, drawn fine and averaged to the art's pixels, with the sign's cells and a hard outline."""
    fine = 8
    yy, xx = (np.mgrid[:33 * fine, :33 * fine] + 0.5) / fine
    dx, dy = xx - tk.CENTRE[0], yy - tk.CENTRE[1]
    far = np.hypot(dx, dy)
    side = -(dx + dy) / np.maximum(far, 1) / 2 ** 0.5
    light = np.where(far < 10.4, 85 + 90 * np.exp(-((far - 9.3) / 0.6) ** 2) * np.clip(side, 0, 1), np.where(far < 11.4, 4, 90 + 130 * side * np.exp(-((far - 13) / 1.5) ** 2)))
    if number:
        light = np.where((far > 11.4) & (side < 0), light * 0.4, light)
    small = np.clip(light, 0, 235).reshape(33, fine, 33, fine).mean((1, 3))[..., None] * (1.0, 0.8, 0.45)
    art = np.dstack([small, np.where(np.hypot(*(np.mgrid[:33, :33] + 0.5 - np.array([tk.CENTRE[1], tk.CENTRE[0]])[:, None, None])) < 16.3, 255, 0)])
    art[..., :3][tk.sign_cells()] = tk.LIP_INK
    x0, y0, x1, y1 = tk.PAGE
    page = np.zeros((33, 33), bool)
    page[y0:y1, x0:x1] = True
    art[..., :3][tk.sign_cells() & page] = tk.INKS[number]
    return art


class ToggleTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        cls.root = Path(cls.temp.name)
        folder = cls.root / "census" / "frames" / tk.FOLDER
        folder.mkdir(parents=True)
        for number in (0, 1):
            Image.fromarray(np.rint(frame(number)).astype(np.uint8), "RGBA").save(folder / f"f{number}.png")
        cls.made = tk.build(cls.root, cls.root / "out")
        cls.parts = [np.asarray(Image.open(cls.root / "out" / f"{name}.png")).astype(float) for name in tk.PARTS]

    def test_the_ring_is_round_about_the_middle(self):
        for part in self.parts:
            yy, xx = (np.mgrid[:tk.MASTER, :tk.MASTER] + 0.5) / tk.PER_UNIT
            full = part[..., 3] > 254
            far = np.hypot(xx - tk.CENTRE[0], yy - tk.CENTRE[1])
            self.assertTrue(full[far < tk.OUTER - 0.2].all())
            self.assertFalse((part[..., 3] > 0)[far > tk.SHADOW_END + 0.2].any())
            self.assertAlmostEqual(tk.CENTRE[0], xx[full].mean(), delta=0.05)
            self.assertAlmostEqual(tk.CENTRE[1], yy[full].mean(), delta=0.05)

    def test_the_dome_and_the_ring_are_concentric(self):
        """In an even light, so that the original's shade does not move an edge: both sides of the groove lie about the middle within 0.05 unit."""
        luma = tk.metal(np.full((int(tk.OUTER / tk.STEP) + 3, tk.TURNS, 3), 120.0))[..., :3] @ tk.LUMA
        angles = np.radians(np.arange(0, 360, 2))
        for low, high, edge in ((9.6, sum(tk.GROOVE) / 2, tk.GROOVE[0]), (sum(tk.GROOVE) / 2, 12.2, tk.GROOVE[1])):
            radii = np.arange(low, high, 0.02)
            x, y = (tk.CENTRE[k] + radii[:, None] * turn(angles) for k, turn in ((0, np.cos), (1, np.sin)))
            dark = ndi.map_coordinates(luma, [y * tk.PER_UNIT - 0.5, x * tk.PER_UNIT - 0.5], order=1) < 60
            wide = dark.mean(0) * (high - low)
            at = high - wide if edge == tk.GROOVE[0] else low + wide
            self.assertAlmostEqual(edge, at.mean(), delta=0.1)
            for turn in (np.cos, np.sin):
                self.assertLess(abs((at * turn(angles)).mean() * 2), 0.05)

    def test_the_light_is_the_originals(self):
        for number, part in enumerate(self.parts):
            with self.subTest(number=number):
                before, after = (tk.sectors(picture) @ tk.LUMA for picture in (frame(number)[..., :3], tk.at_original_size(part)))
                self.assertLess(np.abs(after - before).max(), 15)

    def test_the_sign_is_solid_at_the_originals_cells(self):
        for number, part in enumerate(self.parts):
            middle = lambda x, y: part[int((y + 0.6) * tk.PER_UNIT), int((x + 0.6) * tk.PER_UNIT), :3]
            x0, y0, x1, y1 = tk.PAGE
            for x, y in [(x0, y0), (x1 - 1, y0), (x0, y1 - 1), (x1 - 1, y1 - 1)] + [(x, top) for left, top, right in tk.LINES for x in range(left, right)]:
                np.testing.assert_allclose(middle(x, y), tk.INKS[number], atol=1)
            self.assertGreater(middle(17, 13)[1], tk.INKS[number][1] + 30)     # brass between the lines

    def test_the_sign_is_sunk(self):
        """Dark toward the light, a light lip away from it (SWI-KIT-8)."""
        part = self.parts[0]
        row = int(15.5 * tk.PER_UNIT)
        x0, _, x1, _ = tk.PAGE
        self.assertLess(part[row, int(np.ceil(x0 * tk.PER_UNIT)), 0], 200)
        np.testing.assert_allclose(part[row, int((x1 + 0.4) * tk.PER_UNIT), :3], tk.LIP_INK, atol=1)

    def test_same_inputs_same_bytes(self):
        self.assertEqual(self.made, tk.build(self.root, self.root / "again"))

    def test_the_kit_rows(self):
        rows = {part["id"]: part for part in json.loads((ROOT / "tools/steamwoven_ui/kit.json").read_text())["parts"]}
        for name in tk.PARTS:
            self.assertEqual([tk.MASTER, tk.MASTER], rows[name]["size"])
            self.assertEqual(("master", f"rule:toggle_kit:{name}"), (rows[name]["status"], rows[name]["provenance"]))

    def test_refusals(self):
        with contextlib.redirect_stderr(io.StringIO()), tempfile.TemporaryDirectory() as other:
            self.assertEqual(2, tk.main(["build", "--local-root", str(self.root), "--out", other]))
            self.assertEqual(2, tk.main(["build", "--local-root", other, "--out", str(Path(other) / "out")]))


if __name__ == "__main__":
    unittest.main()
