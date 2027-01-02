"""Tests of sheet_sockets.py (ARC-UI-5989) on a synthetic sheet; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
from tools.steamwoven_ui.kit import fixtures  # noqa: E402
from tools.steamwoven_ui.sheet import sheet_parts, sheet_sockets as ss  # noqa: E402


def synthetic_sheet() -> np.ndarray:
    """Wood of another tone under every copy; on it the parts' own bands, lit at the upper left, drawn fine and averaged to the original's pixels."""
    sheet = np.random.default_rng(5).uniform(30, 90, (400, 800, 3))
    fine = 6
    for ident, corners in ss.PLACES.items():
        shape = ss.OVAL_SHAPE if ident == ss.OVAL else ss.DISC_SHAPE
        y, x = (np.mgrid[:shape.height * fine, :shape.width * fine] + 0.5) / fine
        which, depth, _ = ss.assigned(shape, x, y)
        light = 90 + 120 * np.exp(-((depth - 0.6) / 0.5) ** 2) * (x + y < (shape.width + shape.height) / 2)
        light = light * np.clip((np.array([band.deep for band in shape.bands])[np.maximum(which, 0)] - depth) / 1.5, 0, 1)      # the shade by the pit
        colour = np.where((which >= 0)[..., None], light[..., None] * (1.1, 0.86, 0.45), np.array(ss.PIT))
        small = lambda plane: plane.reshape(shape.height, fine, shape.width, fine, *plane.shape[2:]).mean((1, 3))  # noqa: E731
        cover = small((which != -2).astype(float)) > 0.5
        picture = np.rint(small(colour))
        if ident == ss.HEALTH:
            picture[20:47, 28:59] = np.where(small((ss.heart(x, y) > 0).astype(float))[20:47, 28:59, None] > 0.5, (123, 0, 0), picture[20:47, 28:59])
        if ident == ss.FATIGUE:
            picture[27:36, 30:57] = picture[18:45, 39:48] = (0, 0, 132)
        for left, top in corners:
            place = sheet[top:top + shape.height, left:left + shape.width]
            place[cover] = picture[cover]
    return np.rint(sheet)


class SheetSocketsTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.sheet = synthetic_sheet()
        cls.parts = {ident: ss.made(cls.sheet, ident) for ident in ss.PLACES}

    def test_the_canvas_is_the_one_the_viewer_knows(self) -> None:
        self.assertEqual(set(ss.PLACES), sheet_parts.REMADE)
        for ident, part in self.parts.items():
            self.assertEqual(max(part[0, :, 3].max(), part[-1, :, 3].max(), part[:, 0, 3].max(), part[:, -1, 3].max()), 0, "no shadow is cut by the canvas")
            box = fixtures.BY_ID[ident]
            self.assertEqual((part.shape[1], part.shape[0]), box.master, ident)
            self.assertEqual(ss.PLACES[ident][0], (sheet_parts.BY_ID[ident].x, sheet_parts.BY_ID[ident].y))

    def test_the_sockets_stand_on_the_originals_places(self) -> None:
        for ident, shape in ((ss.OVAL, ss.OVAL_SHAPE), (ss.HEALTH, ss.DISC_SHAPE)):
            self.assertEqual([(ring.x, ring.y) for ring in shape.bands[:shape.metal]], [target for _, target in sheet_parts.BY_ID[ident].sockets])

    def test_each_lobe_is_a_circle_about_its_button(self) -> None:
        for shape, radius in ((ss.OVAL_SHAPE, ss.EAR), (ss.DISC_SHAPE, ss.DISC_EAR)):
            lobes = shape.bands[-shape.metal:]
            self.assertEqual([(lobe.x, lobe.y, lobe.radius) for lobe in lobes], [(ring.x, ring.y, radius) for ring in shape.bands[:shape.metal]])

    def test_a_lobe_is_flat_with_one_light_line_on_its_rim(self) -> None:
        for ident, shape in ((ss.OVAL, ss.OVAL_SHAPE), (ss.HEALTH, ss.DISC_SHAPE)):
            lobe = shape.bands[len(shape.bands) - shape.metal]
            scale = self.parts[ident].shape[1] / shape.width
            away = np.radians(np.arange(195, 235, 5))         # the lit, open side of the minus's lobe
            seen = lambda r: float(np.mean(self.parts[ident][((lobe.y + r * np.sin(away)) * scale).astype(int), ((lobe.x + r * np.cos(away)) * scale).astype(int), :3] @ ss.LUMA))  # noqa: E731
            flat = [seen(r) for r in np.arange(7.5, 8.2, 0.2)]
            self.assertLess(max(flat) / min(flat), 1.2, (ident, flat))
            self.assertGreater(seen(lobe.radius - ss.RIM), 1.3 * max(flat), ident)

    def test_the_frames_edge_does_not_cut_the_lobe(self) -> None:
        bow, lobe = ss.OVAL_SHAPE.bands[2], ss.OVAL_SHAPE.bands[4]
        x = np.arange(lobe.x - 3, lobe.x + 3, 0.05)
        y = bow.y - bow.b * np.sqrt(np.clip(1 - ((x - bow.x) / bow.a) ** 2, 0, 1)) + 0.5          # half a unit inside the frame's outer edge
        deep = lobe.at(x, y)[0]
        on = (deep > 1.8) & (deep < lobe.radius - 7.3)
        self.assertGreater(on.sum(), 3)
        scale = self.parts[ss.OVAL].shape[1] / ss.OVAL_SHAPE.width
        at = lambda px, py: self.parts[ss.OVAL][(py * scale).astype(int), (px * scale).astype(int), :3] @ ss.LUMA  # noqa: E731
        picture, metal = ss.copies(self.sheet, ss.OVAL)
        plain = ss.lobe(ss.OVAL_SHAPE, 4, picture, metal, x[on][None], y[on][None])[0] @ ss.LUMA
        self.assertTrue((at(x[on], y[on]) > 0.9 * plain).all(), (at(x[on], y[on]), plain))
        self.assertLess(np.median(np.abs(at(x[on], y[on]) - plain)), 10)

    def test_the_ovals_canvas_fits_the_grid_at_every_step(self) -> None:
        for ident in (ss.OVAL, "fixture.mt_ruler"):           # a part exact across only was drawn with a row twice
            box = sheet_parts.BY_ID[ident]
            self.assertEqual((fixtures.snap(box.width), fixtures.snap(box.height)), (box.width * 3.6, box.height * 3.6))

    def test_the_part_has_the_originals_colours(self) -> None:
        for ident, part in self.parts.items():
            wide = sheet_parts.BY_ID[ident].width
            solid = part[..., :3] * (part[..., 3:] / 255)
            for name, before, after in ss.halves(self.sheet, ident, solid, part.shape[1] / wide):
                self.assertLess(np.abs(after - before).max(), 12, (ident, name, before, after))

    def test_the_pit_is_dark_green_and_the_signs_are_the_originals(self) -> None:
        pixel = lambda ident, x, y: tuple(int(v) for v in np.rint(self.parts[ident][int(y * 3.6), int(x * 3.6)]))  # noqa: E731
        self.assertEqual(pixel(ss.OVAL, 40, 21), (0, 8, 0, 255))
        self.assertEqual(pixel(ss.HEALTH, 43.5, 30), (123, 0, 0, 255))
        self.assertEqual(pixel(ss.FATIGUE, 43.5, 30), (*(int(v) for v in ss.SIGNS[ss.FATIGUE]), 255))
        self.assertEqual(pixel(ss.FATIGUE, 33, 20), (0, 8, 0, 255))

    def test_the_shadow_falls_right_and_down_only(self) -> None:
        part = self.parts[ss.HEALTH]
        ring = ss.DISC_SHAPE.bands[ss.DISC_SHAPE.metal]
        reach = (ring.radius + 1.5) * 0.7071
        at = lambda side: part[int((ring.y + side * reach) * 3.6), int((ring.x + side * reach) * 3.6)]  # noqa: E731
        self.assertGreater(at(1)[3], 60)
        self.assertLess(at(1)[:3].max(), 8)
        self.assertLess(at(-1)[3], 8)

    def test_the_heart_is_as_wide_and_as_high_as_the_originals(self) -> None:
        y, x = (np.mgrid[:67 * 10, :87 * 10] + 0.5) / 10
        inside = ss.heart(x, y) > 0
        rows, columns = np.flatnonzero(inside.any(1)) / 10, np.flatnonzero(inside.any(0)) / 10
        self.assertAlmostEqual(columns[-1] - columns[0], 31, delta=0.6)       # units, read from art 22
        self.assertAlmostEqual(rows[-1] - rows[0], 27, delta=0.6)
        self.assertAlmostEqual((columns[-1] + columns[0] + 0.1) / 2, 43.5, delta=0.05)

    def test_build_writes_only_below_the_local_root_and_is_the_same_twice(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "root"
            frame = root / "census" / "frames" / ss.SHEET / "f0.png"
            frame.parent.mkdir(parents=True)
            Image.fromarray(self.sheet.astype(np.uint8)).save(frame)
            first, second = (ss.build(root, root / name, (ss.OVAL,))[0].read_bytes() for name in "ab")
            self.assertEqual(first, second)
            with contextlib.redirect_stderr(io.StringIO()):
                self.assertEqual(ss.main(["build", "--local-root", str(root), "--out", str(Path(temp) / "else")]), 2)

    def test_the_old_cutter_leaves_these_parts_alone(self) -> None:
        with contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(sheet_parts.main(["build", "--hd-frame", "none.png", "--only", ss.OVAL]), 2)
        with contextlib.redirect_stdout(io.StringIO()) as listed:
            self.assertEqual(sheet_parts.main(["list"]), 0)
        self.assertEqual({line.split()[0] for line in listed.getvalue().splitlines()}, set(sheet_parts.IDENTS))
        self.assertFalse(sheet_parts.REMADE & set(sheet_parts.IDENTS))


if __name__ == "__main__":
    unittest.main()
