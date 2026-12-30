"""Tests of icon_rim.py (ARC-UI-6148) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.icons import icon_rim as ir  # noqa: E402

BRASS, STONE = (110.0, 98.0, 70.0), (60.0, 60.0, 60.0)


def pictures() -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """The original with a two px brass rim, the pack's frame of bare stone, the neighbour of plain brass."""
    original = np.full((64, 64, 3), STONE)
    original[:2] = original[-2:] = BRASS
    original[:, :2] = original[:, -2:] = BRASS
    return original, np.full((256, 256, 3), STONE), np.full((256, 256, 3), BRASS)


class IconRimTests(unittest.TestCase):
    def setUp(self) -> None:
        self.out = ir.build(*pictures())

    def test_all_four_sides_carry_the_originals_rim(self) -> None:
        for turn in range(4):
            side = np.rot90(self.out, turn)[2:6, 60:196]
            np.testing.assert_allclose(side.mean((0, 1)), BRASS, atol=8)

    def test_the_bar_is_lit_at_its_outer_edge_and_falls_to_the_stone(self) -> None:
        for turn in range(4):
            across = np.rot90(self.out, turn)[:8, 128, 0]
            self.assertTrue((np.diff(across) < 0).all(), across)

    def test_the_corners_are_round_and_alike(self) -> None:
        light = self.out.sum(2) > 1
        for corner in (light[:20, :20], light[:20, ::-1][:, :20], light[::-1][:20, :20], light[::-1, ::-1][:20, :20]):
            self.assertFalse(corner[0, 0])
            np.testing.assert_array_equal(corner, light[:20, :20])

    def test_the_stone_inside_stays_the_packs(self) -> None:
        np.testing.assert_allclose(self.out[40:240, 40:240], 60.0)

    def test_the_shadow_lies_under_the_top_and_the_left_only(self) -> None:
        self.assertLess(self.out[10, 128, 0], 50)
        self.assertLess(self.out[128, 10, 0], 50)
        np.testing.assert_allclose(self.out[245, 128], 60.0)
        np.testing.assert_allclose(self.out[128, 245], 60.0)

    def test_the_packs_own_rim_gives_way_to_the_stone_and_the_inside_stays(self) -> None:
        frame = np.random.default_rng(1).uniform(40, 80, (256, 256, 3))
        want = frame.copy()
        frame[:12], frame[-12:], frame[:, :12], frame[:, -12:] = ((250.0,) * 3,) * 4       # a pale rim three units wide
        for rows in (slice(0, 20), slice(-20, None)):
            for columns in (slice(0, 20), slice(-20, None)):
                frame[rows, columns] = 250.0                                             # and its notches
        out = ir.bare_stone(frame)
        self.assertLess(out.max(), 90)
        np.testing.assert_array_equal(out[28:228, 28:228], want[28:228, 28:228])
        np.testing.assert_array_equal(out[40:216, 16:28], want[40:216, 16:28])

    def test_the_neighbours_dark_outline_does_not_come_along(self) -> None:
        original, _, neighbour = pictures()
        for turn in range(4):
            np.rot90(neighbour, turn)[7] = 20.0
        across = [ir.rim(original, neighbour, even)[:8, 128, 0] for even in (False, True)]
        self.assertLess(across[0][7], 60)
        np.testing.assert_allclose(across[1], BRASS[0], atol=2)

    def test_each_icon_is_made_of_its_own_frame(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root, pack = Path(folder) / "local", Path(folder) / "pack"
            (pack / ir.ICONS).mkdir(parents=True)
            original, _, neighbour = pictures()
            for art, name in ir.NAMES.items():
                (root / f"census/frames/{art}-x").mkdir(parents=True)
                Image.fromarray(original.astype(np.uint8), "RGB").save(root / f"census/frames/{art}-x/f0.png")
                Image.fromarray(np.full((256, 256, 3), art - 400, np.uint8), "RGB").save(pack / ir.ICONS / f"{name}-f000.png")
            for art in ir.NAMES:
                out = Path(folder) / f"{art}.png"
                with contextlib.redirect_stdout(io.StringIO()):
                    self.assertEqual(ir.main(["--art", str(art), "--local-root", str(root), "--pack", str(pack), "--out", str(out)]), 0)
                self.assertEqual(Image.open(out).getpixel((128, 128))[:3], (art - 400,) * 3)

    def test_main_writes_the_frame_and_never_into_the_pack(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root, pack = Path(folder) / "local", Path(folder) / "pack"
            (root / "census/frames/444-x").mkdir(parents=True)
            (pack / ir.ICONS).mkdir(parents=True)
            original, frame, neighbour = (Image.fromarray(p.astype(np.uint8), "RGB") for p in pictures())
            original.save(root / "census/frames/444-x/f0.png")
            frame.save(pack / ir.ICONS / "levelupicon-f000.png")
            neighbour.save(pack / ir.ICONS / "question_icon-f000.png")
            before = (pack / ir.ICONS / "levelupicon-f000.png").read_bytes()
            common = ["--local-root", str(root), "--pack", str(pack), "--out"]
            with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
                self.assertEqual(ir.main([*common, str(Path(folder) / "out.png")]), 0)
                self.assertEqual(ir.main([*common, str(pack / ir.ICONS / "levelupicon-f000.png")]), 2)
                self.assertEqual(ir.main(["--local-root", str(pack), "--pack", str(pack), "--out", str(Path(folder) / "b.png")]), 2)
            self.assertEqual(Image.open(Path(folder) / "out.png").size, (256, 256))
            self.assertEqual((pack / ir.ICONS / "levelupicon-f000.png").read_bytes(), before)


if __name__ == "__main__":
    unittest.main()
