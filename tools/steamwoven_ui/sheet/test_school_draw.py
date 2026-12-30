"""ARC-UI-4224: tests of the tool that draws the school buttons from the original's frames, on a synthetic frame (no art); run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import hashlib
import io
import json
import math
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.sheet import school_align, school_draw, school_kit  # noqa: E402
from tools.steamwoven_ui.sheet.school_symbols import SYMBOLS, Pen  # noqa: E402

GLASS, GOLD, DARK, INK = (60, 80, 170), (190, 145, 70), (30, 24, 16), (12, 12, 14)


def original(name: str, ring_shift: float = 0.0) -> np.ndarray:
    """A button as the original paints it: a ring a little off its circle, a dark line, blue glass, the symbol and a white highlight, one pixel a unit."""
    tab = school_kit.tab_named(name)
    circle, sign = school_kit.circle_of(tab), SYMBOLS[name]
    pen = Pen(circle.width, circle.height)
    sign.draw(pen)
    cover = school_draw._cells(pen.mask())
    y, x = np.mgrid[0:circle.height, 0:circle.width] + 0.5
    r = np.hypot(x - circle.cx - ring_shift, y - circle.cy)
    out = np.zeros((circle.height, circle.width, 4))
    out[..., :3] = np.where((r < circle.radius - 1.9)[..., None], GLASS, np.where((r < circle.radius - 1.4)[..., None], DARK, GOLD))
    out[..., :3] = out[..., :3] * (1 - cover[..., None]) + np.array(INK) * cover[..., None]
    out[np.hypot(x - sign.light[0], y - sign.light[1]) < 1.0, :3] = 250
    out[..., 3] = 255 * (r < circle.radius + 0.6)
    return out


def drawn(name: str, ring_shift: float = 0.0) -> tuple[Image.Image, school_kit.Circle]:
    circle = school_kit.circle_of(school_kit.tab_named(name))
    return school_draw.draw(name, "idle", original(name, ring_shift), circle, school_kit.master_of(name)), circle


class SymbolTests(unittest.TestCase):
    def test_every_button_has_a_symbol_inside_its_glass(self):
        self.assertEqual(set(SYMBOLS), {tab.name for tab in school_kit.TABS})
        for tab in school_kit.TABS:
            circle = school_kit.circle_of(tab)
            pen = Pen(circle.width, circle.height)
            SYMBOLS[tab.name].draw(pen)
            rows, columns = np.nonzero(pen.mask() > 0.5)
            self.assertGreater(len(rows), 0, tab.name)
            far = np.hypot((columns + 0.5) / 16 - circle.cx, (rows + 0.5) / 16 - circle.cy).max()
            self.assertLess(far, circle.radius - 1.2, tab.name)


class DrawTests(unittest.TestCase):
    def test_the_ring_is_a_circle_on_the_centre_though_the_originals_is_not(self):
        for name in ("s_fire", "social_but"):
            image, circle = drawn(name, 0.35)
            edge = school_align.inner_edge([pngio.Image(image.width, image.height, bytearray(image.tobytes()))], circle)
            self.assertLess(math.hypot(*edge.offset), 0.05, name)
            self.assertLess(edge.unround, 0.08, name)

    def test_size_and_alpha_are_the_kits_cut(self):
        image, circle = drawn("electrical_but")
        master = school_kit.master_of("electrical_but")
        self.assertEqual((image.size, image.mode), (master, "RGBA"))
        cut = np.array(school_kit.coverage_rows(circle, master)) * 255
        self.assertLessEqual(np.abs(np.asarray(image)[..., 3] - cut).max(), 0.5)

    def test_glass_symbol_and_ring_keep_the_originals_colours(self):
        image, circle = drawn("s_fire")
        size = (circle.width, circle.height)
        small = np.asarray(image.convert("RGB").resize(size, Image.BOX)).astype(float)
        there = original("s_fire")[..., :3]
        for x, y, near in ((17, 16, 12), (12, 14, 12)):                          # free glass, the symbol's stem
            self.assertLess(np.abs(small[y, x] - there[y, x]).max(), near, (x, y))
        rows, columns = np.mgrid[0:circle.height, 0:circle.width] + 0.5
        r = np.hypot(columns - circle.cx, rows - circle.cy)
        band = (r > circle.radius - 1.0) & (r < circle.radius - 0.1)
        self.assertAlmostEqual((small @ school_draw.LUMA)[band].mean() / (there @ school_draw.LUMA)[band].mean(), 1.0, delta=0.06)


class CommandTests(unittest.TestCase):
    def run_tool(self, *args: str) -> tuple[int, str]:
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = school_draw.main(list(args))
        return code, out.getvalue()

    def test_build_check_and_the_shared_kit(self):
        with tempfile.TemporaryDirectory() as folder:
            root, tab = Path(folder), school_kit.tab_named("s_fire")
            frames = root / "census" / "frames" / tab.folder
            frames.mkdir(parents=True)
            for number in school_kit.STATE_FRAMES.values():
                Image.fromarray(original("s_fire").astype("uint8")).save(frames / f"f{number}.png")
            shared = ["--only", "s_fire", "--local-root", folder]
            self.assertEqual(self.run_tool("build", "--out", str(root / "masters"), *shared)[0], 2)
            self.assertFalse((root / "masters").exists())
            self.assertEqual(self.run_tool("build", "--out", str(root / "new"), *shared)[0], 0)
            self.assertEqual(self.run_tool("check", "--masters", str(root / "new"), *shared)[0], 0)
            record = json.loads((root / "new" / "records" / "plate.s_fire_hover.json").read_text(encoding="utf-8"))
            self.assertEqual((record["part"], record["rule"]), ("plate.s_fire_hover", "school_draw"))
            self.assertEqual(record["image_sha256"], hashlib.sha256((root / "new" / "plate.s_fire_hover.png").read_bytes()).hexdigest())
            Image.new("RGBA", (84, 84)).save(root / "new" / "plate.s_fire_hover.png")
            code, text = self.run_tool("check", "--masters", str(root / "new"), *shared)
            self.assertEqual(code, 1)
            self.assertIn("plate.s_fire_hover", text)

    def test_a_missing_frame_is_an_input_error(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(self.run_tool("build", "--out", folder + "/new", "--only", "s_fire", "--local-root", folder)[0], 2)


if __name__ == "__main__":
    unittest.main()
