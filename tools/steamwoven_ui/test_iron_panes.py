"""Tests of iron_panes.py (ARC-UI-5980) on synthetic arts; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import fit  # noqa: E402
import iron_panes as ip  # noqa: E402
import popup_kit  # noqa: E402

IRON, BRASS, RED = np.array([46.0, 44.0, 47.0]), np.array([150.0, 115.0, 50.0]), np.array([165.0, 0.0, 24.0])


def ground(part: str) -> np.ndarray:
    units = ip.ARTS[part][1]
    art = np.dstack((np.full((*units[::-1], 3), IRON), np.full(units[::-1], 255.0)))
    y, x = np.mgrid[:units[1], :units[0]] + 0.5
    for at in ip.ROUNDS[part]:
        radius = np.hypot(x - at.x, y - at.y)
        art[radius < at.outer, :3] = BRASS
        art[radius < at.dome, :3] = (30, 28, 8)
        if at.sign:
            art[radius < 3, :3] = RED
    return art


def quantity() -> np.ndarray:
    art = ground(ip.QUANTITY)
    x0, y0, x1, y1 = ip.PLATE
    outside = np.ones(art.shape[:2], bool)
    outside[y0:y1, x0:x1] = False
    art[outside, :3] = ip.BLACK
    art[y0 + 1, x0:x1, :3] = art[y0:y1, x0, :3] = 140
    for (a, b, c, d), tone in ((ip.WINDOW, 16.0), (ip.COUNTER, BRASS), (ip.COUNTER_IN, 180.0), (ip.BUTTONS, BRASS)):
        art[b:d, a:c, :3] = tone
    a, b, c, d = ip.WINDOW
    art[d - ip.SUNK:d, a:c, :3] = art[b:d, c - ip.SUNK:c, :3] = 90
    art[b + ip.SUNK:d - ip.SUNK, a + ip.SUNK:c - ip.SUNK, :3] = ip.BLACK
    return art


class QuantityPaneTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.size = ip.SIZES[ip.QUANTITY]
        cls.art = quantity()
        before = np.full((cls.size[1], cls.size[0], 4), 255.0)
        before[..., :3] = (40, 40, 10)
        fine = np.random.default_rng(1).normal(0, 4, cls.size[::-1])
        cls.picture = ip.quantity_pane(cls.art, before, np.random.default_rng(4).normal(0, 0.05, (448, 1664)), fine, cls.size)
        cls.x, cls.y = ip.grid(cls.size, ip.ARTS[ip.QUANTITY][1])

    def mean(self, box: tuple) -> np.ndarray:
        inside = (self.x > box[0]) & (self.x < box[2]) & (self.y > box[1]) & (self.y < box[3])
        return self.picture[inside][:, :3].mean(0)

    def test_the_iron_keeps_the_originals_tone(self) -> None:
        self.assertLess(np.abs(self.mean((20, 20, 60, 90)) - IRON).max(), 1.5)

    def test_the_sunk_window_is_dark_above_and_lit_below(self) -> None:
        a, b, c, d = ip.WINDOW
        self.assertLess(self.mean((a + 5, b + 0.3, c - 5, b + 1.7)).mean(), 25)
        self.assertGreater(self.mean((a + 5, d - 1.7, c - 5, d - 0.3)).mean(), 70)
        self.assertLess(np.abs(self.mean((a + 3, b + 3, c - 3, d - 3)) - ip.BLACK).max(), 1)

    def test_the_rings_are_round_about_their_middle(self) -> None:
        for at in ip.ROUNDS[ip.QUANTITY]:
            radius = np.hypot(self.x - at.x, self.y - at.y)
            brass = (self.picture[..., 0] - self.picture[..., 2] > 45) & (radius < at.outer + 0.5) & (radius > at.dome - 0.5)
            self.assertLess(abs((self.x[brass].min() + self.x[brass].max()) / 2 - at.x), 0.15)     # half a pixel is 0.14 unit
            self.assertLess(abs((self.y[brass].min() + self.y[brass].max()) / 2 - at.y), 0.15)     # half a pixel is 0.14 unit

    def test_the_shadow_falls_to_the_lower_right(self) -> None:
        at = ip.ROUNDS[ip.QUANTITY][1]
        step = (at.outer + 1) / np.sqrt(2)
        def beside(sign: int) -> float:
            x, y = at.x + sign * step, at.y + sign * step
            return self.mean((x - 0.6, y - 0.6, x + 0.6, y + 0.6)).mean()
        self.assertLess(beside(1), beside(-1) - 15)

    def test_the_plus_and_the_minus_are_carried_over(self) -> None:
        for (x0, y0, x1, y1), _ in ip.FACES:
            self.assertLess(np.abs(self.mean((x0 + 1, y0 + 1, x1 - 1, y1 - 1)) - (40, 40, 10)).max(), 1)

    def test_it_is_opaque(self) -> None:
        self.assertTrue((self.picture[..., 3] == 255).all())


class PrivateWindowTests(unittest.TestCase):
    def test_the_frame_is_the_message_windows_rule_with_its_own_measures(self) -> None:
        module = ip.same_frame()
        self.assertEqual((module.OUTER, module.FIELD), (ip.OUTER, ip.FIELD))
        self.assertNotEqual(ip.mf.OUTER, ip.OUTER)
        self.assertEqual(module.WIDE, ip.mf.WIDE)

    def test_field_and_typing_line_keep_their_places(self) -> None:
        size, art = ip.SIZES[ip.PRIVATE], ground(ip.PRIVATE)
        a, b, c, d = (int(v) for v in ip.OUTER)
        art[b:d, a:c, :3] = BRASS
        a, b, c, d = (int(v) for v in ip.FIELD)
        art[b:d, a:c, :3] = ip.BLACK
        picture = ip.private_window(art, np.random.default_rng(5).normal(0, 0.05, (448, 1664)), np.random.default_rng(2).normal(0, 4, size[::-1]), size)
        x, y = ip.grid(size, ip.ARTS[ip.PRIVATE][1])
        row = picture[size[1] // 2, :, 0]
        dark = x[0][(row < 40) & (x[0] > 6) & (x[0] < 370)]
        self.assertLess(abs(dark.min() - ip.FIELD[0]), 0.4)
        self.assertLess(abs(dark.max() - ip.FIELD[2]), 0.4)
        blue = (picture[..., 2] > 60) & (picture[..., 0] < 10)
        for got, want in zip((x[blue].min(), y[blue].min(), x[blue].max(), y[blue].max()), ip.BLUE):
            self.assertLess(abs(got - want), 0.4)


class IronTests(unittest.TestCase):
    def test_a_speck_runs_over_into_the_iron_and_the_figure_stays(self) -> None:
        art = np.full((40, 60, 3), 40.0)
        art[10:25, 20:40] = 62
        out = ip.forged(art, np.ones((40, 60), bool), np.zeros((160, 240)), (240, 160))
        light = out @ ip.ts.LUMA
        cut = ip.ts.sharp_iron(art, np.ones((40, 60), bool), np.zeros((160, 240)), (240, 160)) @ ip.ts.LUMA
        steep = [np.median(np.abs(np.diff(v[48:92, 60:100], axis=1)).max(1)) for v in (light, cut)]
        self.assertLess(steep[0], 0.8 * steep[1])          # the tone runs over in steps, no cut-out piece
        small = ip.ts.resized(out, (60, 40), ip.Image.BOX) @ ip.ts.LUMA
        self.assertGreater(np.corrcoef(small.ravel(), (art @ ip.ts.LUMA).ravel())[0, 1], 0.97)
        self.assertLess(abs(small.mean() - (art @ ip.ts.LUMA).mean()), 0.5)

    def test_the_relief_has_no_part_and_no_scratch(self) -> None:
        pack = np.full((448, 1664, 4), 50.0)
        pack[..., :3] += np.random.default_rng(6).normal(0, 2, (448, 1664, 1))
        a, b, c, d = (4 * v for v in ip.WINDOW)
        pack[b:d, a:c, :3] = 0
        for k in range(-1, 2):
            for x in range(60, 190):
                pack[round(130 - (x - 60) * 100 / 130) + k, x, :3] = 200
        out = ip.relief(pack)
        self.assertLess(np.abs(out).max(), 0.3)
        self.assertGreater(out[b + 40:d - 40, a + 40:c - 40].std(), 0.01)


class ToolTests(unittest.TestCase):
    def test_the_grain_has_no_mirror_and_no_repeat(self) -> None:
        tile = np.random.default_rng(3).normal(size=(60, 80))
        tile = np.vstack((np.hstack((tile, tile[:, ::-1])), np.hstack((tile, tile[:, ::-1]))[::-1]))
        grain = ip.even_grain(np.tile(tile, (2, 5)), (300, 900))
        for axis in range(80, 820, 5):
            self.assertLess(abs(np.corrcoef(grain[:, axis - 60:axis].ravel(), grain[:, axis:axis + 60][:, ::-1].ravel())[0, 1]), 0.1)
        for step in (160, 320):
            self.assertLess(abs(np.corrcoef(grain[:, :-step].ravel(), grain[:, step:].ravel())[0, 1]), 0.1)

    def test_a_missing_input_is_named(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaises(ip.PaneError):
                ip.build(Path(folder), Path(folder) / "out")

    def test_no_other_tool_writes_the_parts(self) -> None:
        for part in ip.ARTS:
            self.assertEqual(fit.BOTTOM_STRIP_PARTS[part], "iron_panes")
            self.assertNotIn(part, popup_kit.BY_ID)


if __name__ == "__main__":
    unittest.main()
