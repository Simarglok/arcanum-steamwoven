"""Tests of message_frame_build.py (ARC-UI-5834) on a synthetic frame; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.shared import fit  # noqa: E402
from tools.steamwoven_ui.strips import iron_panes, message_frame_build as mf  # noqa: E402
from tools.steamwoven_ui.controls import popup_kit  # noqa: E402

IRON, SIZE = np.array([60.0, 58.0, 60.0]), mf.SIZES["hardware.dialoguewindow"]
TONES = np.array([[140.0, 108, 46], [240, 205, 100], [135, 105, 45], [190, 152, 68], [220, 180, 80]])     # from the outer edge inward


def synthetic() -> np.ndarray:
    art = np.zeros((*mf.UNITS[::-1], 4))
    art[..., :3], art[..., 3] = IRON, 255
    art[0, 0, 3] = 0
    x0, y0, x1, y1 = (int(v) for v in mf.OUTER)
    for n, tone in enumerate(TONES):
        art[y0 + n:y1 - n, x0 + n:x1 - n, :3] = tone
    x0, y0, x1, y1 = (int(v) for v in mf.FIELD)
    art[y0:y1, x0:x1, :3] = mf.BLACK
    art[104, 5:, :3] = art[106, 5:, :3] = art[:, 409, :3] = mf.BLACK
    return art


class FrameTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.art = synthetic()
        cls.picture = mf.frame(cls.art, np.random.default_rng(1).normal(0, 4, SIZE[::-1]), SIZE)
        cls.light = cls.picture[..., :3] @ mf.ts.LUMA
        cls.kx, cls.ky = SIZE[0] / mf.UNITS[0], SIZE[1] / mf.UNITS[1]

    def test_the_forged_iron_changes_the_iron_alone(self) -> None:
        forge = np.random.default_rng(2).normal(0, 0.1, (448, 1664))
        other = mf.frame(self.art, np.random.default_rng(1).normal(0, 4, SIZE[::-1]), SIZE, forge)
        x, y = (np.arange(SIZE[0]) + 0.5) / self.kx, ((np.arange(SIZE[1]) + 0.5) / self.ky)[:, None]
        x0, y0, x1, y1 = mf.OUTER
        brass = (x > x0 + 1.2) & (x < x1 - 1.2) & (y > y0 + 1.2) & (y < y1 - 1.2)
        self.assertTrue(np.array_equal(other[brass], self.picture[brass]))
        self.assertTrue(np.array_equal(other[..., 3], self.picture[..., 3]))
        side = np.broadcast_to((x > x1 + 0.5) & (x < 408) & (y > 10) & (y < 95), brass.shape)
        self.assertGreater(np.abs(other - self.picture)[side].max(), 1)
        self.assertLess(np.abs((other - self.picture)[side][:, :3].mean(0)).max(), 1.5)

    def test_the_field_is_the_originals_within_a_fifth_of_a_unit(self) -> None:
        row, column = self.light[SIZE[1] // 2], self.light[:, SIZE[0] // 2]
        for line, scale, near, far in ((row, self.kx, mf.FIELD[0], mf.FIELD[2]), (column, self.ky, mf.FIELD[1], mf.FIELD[3])):
            dark = np.flatnonzero(line < 40)
            middle = len(line) // 2
            run = next(r for r in np.split(dark, np.flatnonzero(np.diff(dark) > 1) + 1) if middle in r)
            self.assertLess(abs(run[0] / scale - near), 0.2)
            self.assertLess(abs((run[-1] + 1) / scale - far), 0.2)

    def test_there_is_one_frame(self) -> None:
        """From the field outward: the brass's five units, then iron to the edge, no second brass."""
        colour = self.picture[..., 0] - self.picture[..., 2]
        for line, scale in ((colour[SIZE[1] // 2], self.kx), (colour[:, SIZE[0] // 2], self.ky)):
            brass = np.flatnonzero(line > 30)
            runs = np.split(brass, np.flatnonzero(np.diff(brass) > 2) + 1)
            self.assertEqual(len(runs), 2)
            for run in runs:
                self.assertAlmostEqual(len(run) / scale, mf.WIDE, delta=0.4)

    def test_the_brass_keeps_the_originals_mean_colour_and_its_lines(self) -> None:
        small = mf.boxed(self.picture[..., :3], mf.UNITS)
        sides = np.stack([small[20:90, 5 + n].mean(0) for n in range(5)])
        self.assertLess(np.abs(sides.mean(0) - TONES.mean(0)).max(), 12)
        light = sides @ mf.ts.LUMA
        self.assertGreater(light[1], light[0] + 40)
        self.assertGreater(light[1], light[2] + 40)
        self.assertGreater(light[4], light[2] + 30)

    def test_only_the_upper_left_corner_is_open(self) -> None:
        alpha = self.picture[..., 3]
        self.assertEqual(alpha[0, 0], 0)
        self.assertEqual(alpha[8:, 8:].min(), 255)
        self.assertEqual(alpha[0, -1], 255)

    def test_the_packs_frame_has_the_originals_alpha(self) -> None:
        width, height = mf.SIZES[mf.PACK]
        self.assertEqual((width, height), (4 * mf.UNITS[0], 4 * mf.UNITS[1]))
        round_corner = np.full((height, width, 4), 200, np.uint8)
        alpha = mf.with_originals_alpha(round_corner, self.art)[..., 3]
        self.assertTrue(np.array_equal(alpha[::4, ::4], self.art[..., 3]))
        self.assertEqual(int((alpha == 0).sum()), 16)

    def test_a_missing_or_wrong_original_stops_the_build(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaisesRegex(mf.FrameError, "no frame"):
                mf.original(root)
            place = root / "census" / "frames" / "354-x"
            place.mkdir(parents=True)
            mf.Image.new("RGBA", (40, 10)).save(place / "f0.png")
            with self.assertRaisesRegex(mf.FrameError, "not"):
                mf.original(root)

    def test_another_iron_stops_the_build(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder) / mf.ts.IRON
            source.parent.mkdir(parents=True)
            source.write_bytes(b"another picture")
            with self.assertRaisesRegex(mf.FrameError, "not the iron"):
                mf.build(Path(folder), Path(folder) / "out")
            self.assertFalse((Path(folder) / "out").exists())

    def test_the_menu_strips_part_stands_at_the_originals_place(self) -> None:
        part, (right, down) = mf.moved(self.picture), mf.SHIFT
        self.assertEqual(part.shape, self.picture.shape)
        self.assertTrue(np.array_equal(part[down:, right:], self.picture[:-down, :-right]))
        self.assertEqual(part[:down].max() + part[:, :right].max(), 0)
        self.assertTrue((self.picture[-down:, 40:, :3].max(1) < 20).all() and (self.picture[40:, -right:, :3].max(1) < 20).all())     # only black leaves the picture
        for at, laid, shift, scale, size in zip(mf.MENU_AT, mf.MENU_LAID, mf.SHIFT, (2880 / 800, 570 / 159), (self.kx, self.ky)):
            for edge in (mf.FIELD[:2] + mf.FIELD[2:])[mf.MENU_AT.index(at)::2]:
                self.assertLess(abs((laid + shift + edge * size) / scale - at - edge), 0.2)

    def test_both_strips_frames_take_the_same_iron(self) -> None:
        calls = []

        def frame(art, fine, size, forge=None):
            calls.append((fine, forge))
            return np.zeros((*size[::-1], 4))

        with tempfile.TemporaryDirectory() as folder, mock.patch.object(mf, "frame", frame), mock.patch.object(mf, "original", return_value=self.art), \
                mock.patch.object(mf, "menu_original", return_value=self.art), mock.patch.object(mf.ts, "sha256", return_value=mf.ts.IRON_SHA), \
                mock.patch.object(mf.ts, "rgba"), mock.patch.object(mf.ts, "fine_iron"), mock.patch.object(mf.ts, "even_grain", return_value=object()), \
                mock.patch.object(iron_panes, "pack_relief", return_value=object()):
            source = Path(folder) / mf.ts.IRON
            source.parent.mkdir(parents=True)
            source.write_bytes(b"iron")
            files = mf.build(Path(folder), Path(folder) / "out")["files"]
        self.assertEqual(set(files), {*mf.SIZES, mf.MENU})
        self.assertEqual(len(calls), 3)
        for fine, forge in calls:
            self.assertIsNotNone(forge)
            self.assertIs(fine, calls[0][0])
            self.assertIs(forge, calls[0][1])

    def test_the_menu_strips_frame_is_cut_from_its_place(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaisesRegex(mf.FrameError, "no frame of art 335"):
                mf.menu_original(root)
            strip = np.zeros((*mf.MENU_UNITS[::-1], 4), np.uint8)
            strip[..., 3] = 255
            left, top = mf.MENU_AT
            strip[top:top + mf.UNITS[1], left:left + mf.UNITS[0], :3] = self.art[..., :3]
            place = root / "census" / "frames" / "335-x"
            place.mkdir(parents=True)
            mf.Image.fromarray(strip, "RGBA").save(place / "f0.png")
            self.assertTrue(np.array_equal(mf.menu_original(root), self.art))

    def test_the_part_has_one_writer(self) -> None:
        self.assertEqual(fit.BOTTOM_STRIP_PARTS[mf.MENU], "message_frame_build")
        self.assertEqual(fit.BOTTOM_STRIP_PARTS["hardware.dialoguewindow"], "message_frame_build")
        self.assertNotIn("hardware.dialoguewindow", popup_kit.BY_ID)


if __name__ == "__main__":
    unittest.main()
