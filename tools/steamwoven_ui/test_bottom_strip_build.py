"""Tests of bottom_strip_build.py (ARC-UI-5836) on a synthetic strip; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import json
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bottom_strip_build as bs  # noqa: E402
import build_kit  # noqa: E402
import fit  # noqa: E402

WOOD, BAR, BRASS, METAL = np.array([70.0, 55.0, 42.0]), np.array([40.0, 32.0, 26.0]), np.array([190.0, 170.0, 120.0]), np.array([230.0, 60.0, 200.0])


def synthetic() -> np.ndarray:
    """Wood panels, a darker bar, ten wells with a dark upper left and a brass frame, a read-out with a light lower edge; garish metal where the parts lie."""
    lines = {"left": bs.curve(bs.LEFT_CURVE, 153.0, 183.0), "right": bs.curve(bs.RIGHT_CURVE, 649.0, 618.0)}
    art = np.zeros((*bs.UNITS[::-1], 3))
    noise = np.random.default_rng(1).normal(0, 2, (*bs.UNITS[::-1], 1))
    art[:5] = WOOD
    for name, field in bs.fields(lines).items():
        art[field] = BAR if name == "bar" else WOOD
    art += noise * (art.sum(2, keepdims=True) > 0)
    for part in bs.PARTS:
        art[bs.box(*part)] = METAL
    art[92, 60:157] = 120                                  # the read-out's light lower edge
    art[96, 56:161] = 100
    for x0, y0, x1, y1 in bs.SQUARES:
        art[y0:y1, x0:x1] = WOOD
        art[106, x0 + 3:x1 - 4] = art[106:140, x0 + 3] = 10    # the dark lines at the hollow's top and left, the light ones at its right and bottom
        art[107:140, x1 - 5] = art[139, x0 + 4:x1 - 4] = 90
    for x in bs.SLOTS:
        art[2:37, x:x + 36] = BRASS
        art[4:35, x + 2:x + 33] = WOOD
        art[4:12, x + 2:x + 33] = art[4:35, x + 2:x + 10] = 17
    return np.clip(art, 0, 255)


class StripTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.art = synthetic()
        cls.plane, _ = bs.strip_plane(cls.art, np.random.default_rng(2).normal(0, 4, bs.SIZE[::-1]))

    def at(self, x: float, y: float, reach: int = 1) -> np.ndarray:
        cx, cy = round(x * bs.KX), round(y * bs.KY)
        return self.plane[cy - reach:cy + reach + 1, cx - reach:cx + reach + 1].mean((0, 1))

    def test_no_colour_of_a_part_is_left_on_the_board(self) -> None:
        magenta = np.minimum(self.plane[..., 0], self.plane[..., 2]) - self.plane[..., 1]
        self.assertLess(magenta.max(), 40)

    def test_the_wood_keeps_its_colour_beside_and_under_the_parts(self) -> None:
        for x, y in ((90, 20), (30, 60), (170, 100), (700, 80), (765, 60), (625, 100)):
            self.assertLess(np.abs(self.at(x, y, 4) - WOOD).max(), 8, (x, y))

    def test_a_well_is_deep_at_the_top_and_left_and_runs_on_under_its_frame(self) -> None:
        for x in bs.SLOTS:
            self.assertLess(self.at(x + 20, 7).max(), 30)
            self.assertLess(self.at(x + 5, 25).max(), 30)
            self.assertGreater(self.at(x + 22, 25)[0], 55)
            self.assertLess(self.at(x + 34.5, 25)[0], 90)       # no brass of the old frame

    def test_an_edge_is_one_pixel_row_and_sharp(self) -> None:
        rows = self.plane[round(91 * bs.KY):round(94 * bs.KY), round(100 * bs.KX)][:, 0]
        self.assertGreater(rows.max(), 105)
        self.assertLess((rows > 60).sum(), 7)

    def test_the_squares_thin_lines_are_as_strong_as_the_originals_over_their_whole_width(self) -> None:
        for x0, y0, x1, y1 in bs.SQUARES:
            across = self.plane[round(112 * bs.KY):round(134 * bs.KY)].mean((0, 2))
            down = self.plane[:, round((x0 + 8) * bs.KX):round((x1 - 8) * bs.KX)].mean((1, 2))
            for profile, scale, dark, light in ((across, bs.KX, x0 + 3, x1 - 5), (down, bs.KY, y0 + 3, y1 - 5)):
                dark, light = (profile[round(at * scale):round((at + 1) * scale)].mean() for at in (dark, light))
                self.assertLess(dark, 10.5)
                self.assertGreater(light, 89.5)

    def test_the_first_row_and_column_of_the_original_keep_their_width(self) -> None:
        image = np.array([[200.0, 10, 10, 60], [10, 10, 10, 60], [90, 90, 90, 60]])
        big = bs.crisp(image, (40, 30), scale=(10, 10))
        self.assertEqual((200.0, 200.0, 60.0, 90.0), (big[0, 0], big[7, 7], big[0, 39], big[29, 0]))

    def test_the_curve_is_a_line_without_stairs(self) -> None:
        line = bs.curve(bs.LEFT_CURVE, 153.0, 183.0)
        turn = np.unwrap(np.arctan2(*np.diff(line, axis=0).T))
        self.assertLess(np.abs(np.diff(turn)).max(), 0.02)
        self.assertLess(max(np.hypot(line[:, 0] - x, line[:, 1] - y).min() for y, x in bs.LEFT_CURVE), 0.6)

    def test_the_openings_are_round_and_where_the_original_has_them(self) -> None:
        alpha = bs.openings()
        for x, y in bs.HOLES:
            cx, cy = round(x * bs.KX), round(y * bs.KY)
            self.assertEqual(0, alpha[cy, cx])
            for dx, dy in ((20.4, 0), (-20.4, 0), (0, 20.4), (0, -20.4)):
                self.assertEqual(1, alpha[round((y + dy) * bs.KY), round((x + dx) * bs.KX)])

    def test_a_slot_frame_is_thin_brass_round_a_clear_well(self) -> None:
        frame = bs.slot_frame(self.art)
        self.assertEqual((bs.SLOT_PART[1], bs.SLOT_PART[0], 4), frame.shape)
        self.assertEqual(0, frame[72, 68, 3])
        self.assertLess(np.abs(frame[72, 8, :3] - BRASS).max(), 40)
        self.assertEqual(255, frame[72, 8, 3])
        self.assertEqual(0, frame[72, 1, 3])                      # the dark gap between two slots stays open


class NeighbourTests(unittest.TestCase):
    def test_the_old_frames_are_gone_from_the_dial_and_the_wires(self) -> None:
        dial = np.full((144, 144, 4), 60.0)
        dial[..., 3] = 255
        dial[35:108, 123:131, :3] = 240
        out = bs.without_old_pieces("hardware.hud_dial", dial)
        self.assertLess(out[..., :3].max(), 61)
        self.assertEqual(0, out[:, 135:, 3].max())
        wires = np.full((144, 114, 4), 40.0)
        wires[..., 3] = 255
        wires[:, 3:13, :3] = wires[:, 102:112, :3] = 200
        out = bs.without_old_pieces("hardware.hud_wires", wires)
        self.assertLess(out[out[..., 3] > 0][:, :3].max(), 41)
        self.assertEqual((0, 0, 255), (out[70, 2, 3], out[70, 108, 3], out[70, 8, 3]))


class BracketTests(unittest.TestCase):
    def test_no_wood_is_left_round_a_bracket(self) -> None:
        part = np.full((324, 108, 4), 255.0)
        for name, flip in (("hardware.hud_cylinder", False), ("hardware.hud_cylinder_r", True)):
            alpha = bs.without_old_pieces(name, part)[..., 3]
            alpha = alpha[:, ::-1] if flip else alpha
            self.assertEqual((0, 0, 0, 0), (alpha[6, 60], alpha[14, 45], alpha[3, 95], alpha[316, 45]), name)
            self.assertEqual((255, 255, 255, 255), (alpha[34, 65], alpha[34, 31], alpha[150, 60], alpha[300, 31]), name)


class ManifestTests(unittest.TestCase):
    def test_the_manifest_names_the_one_writer_of_every_part(self) -> None:
        manifest = json.loads((Path(__file__).parent / "kit.json").read_text(encoding="utf-8"))
        rows = {p["id"]: p for p in manifest["parts"]}
        self.assertEqual(set(fit.BOTTOM_STRIP_PARTS), set(build_kit.BOTTOM_STRIP_NOTES))
        for part, tool in fit.BOTTOM_STRIP_PARTS.items():
            self.assertEqual(f"rule:{tool}:{part}", rows[part]["provenance"])

    def test_the_sources_are_pinned_copies_outside_the_masters(self) -> None:
        for path, digest in bs.NEIGHBOURS.values():
            self.assertFalse(path.startswith("masters/"))
            self.assertRegex(digest, "^[0-9a-f]{64}$")


if __name__ == "__main__":
    unittest.main()
