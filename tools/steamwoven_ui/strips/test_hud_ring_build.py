"""Tests of hud_ring_build.py (ARC-UI-5881) on a synthetic strip; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import argparse
import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
from tools.steamwoven_ui.checks import centring_check  # noqa: E402
from tools.steamwoven_ui.shared import fit, pngio  # noqa: E402
from tools.steamwoven_ui.strips import hud_ring_build as hr  # noqa: E402


def frames(root: Path) -> Path:
    """Four rings with a glint at the upper left and a dark groove at the lower right, drawn fine and averaged to the original's pixels, on wood of four tones."""
    fine, strip = 8, np.zeros((159, 800, 4))
    strip[...] = (50, 40, 30, 255)
    for tone, (x, y) in zip((20, 35, 50, 65), hr.BUTTONS):
        size = 60
        yy, xx = (np.mgrid[:size * fine, :size * fine] + 0.5) / fine
        dx, dy = xx - hr.PAD - hr.CENTRE[0], yy - hr.PAD - hr.CENTRE[1]
        r, side = np.hypot(dx, dy), -(dx + dy) / np.maximum(np.hypot(dx, dy), 1) / 2 ** 0.5
        band = np.exp(-((r - 22.5) / 0.7) ** 2)
        light = np.clip(80 + 150 * band * np.clip(side, 0, 1) - 75 * band * np.clip(-side, 0, 1), 0, 255)
        colour = np.where(r < 24.8, light, tone) * (r > 19.6)
        small = colour.reshape(size, fine, size, fine).mean((1, 3))
        inside = np.hypot(*(np.mgrid[:size, :size] + 0.5 - hr.PAD - 19.8)) < 27
        place = strip[y - hr.PAD:y - hr.PAD + size, x - hr.PAD:x - hr.PAD + size, :3]
        inside, small = inside[:place.shape[0], :place.shape[1]], small[:place.shape[0], :place.shape[1]]
        place[inside] = small[inside][:, None] * (1.0, 0.75, 0.4)
    for folder, picture in ((hr.STRIP, strip), (hr.FACE, np.zeros((39, 39, 4)))):
        (root / folder).mkdir(parents=True)
        Image.fromarray(np.rint(picture).astype(np.uint8), "RGBA").save(root / folder / "f0.png")
    return root


class RingTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        root = Path(cls.temp.name)
        cls.frames = frames(root / "census" / "frames")
        cls.path = hr.build(root, root / "out")
        cls.part = np.asarray(Image.open(cls.path)).astype(float)

    def test_the_canvas_and_the_opening_are_the_viewers(self):
        height, width = self.part.shape[:2]
        self.assertEqual((198, 192), (width, height))
        x, y = centring_check.opening(pngio.read(self.path), pocket_only=True)
        self.assertAlmostEqual(98.708, x * width, delta=0.18)          # 0.05 unit
        self.assertAlmostEqual(95.936, y * height, delta=0.18)
        source = (ROOT / "src/Arcanum.Presentation/SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        self.assertIn("RingOpeningX = 98.708, RingOpeningY = 95.936, RingButtonUnits = 39, RingMasterWidth = 198, RingMasterHeight = 192;", source)

    def test_the_dome_shows_through_and_the_brass_is_an_even_circle(self):
        yy, xx = np.mgrid[:192, :198] + 0.5
        far = np.hypot(xx - hr.OPENING[0], yy - hr.OPENING[1]) / hr.PER_UNIT
        self.assertEqual(0, self.part[far < hr.GAP[0] - 0.05, 3].max())
        self.assertEqual(255, self.part[(far > hr.GAP[1]) & (far < hr.OUTER - 0.2), 3].min())
        turn = np.arctan2(yy - hr.OPENING[1], xx - hr.OPENING[0])
        edge = [np.abs(far[(np.abs(turn - angle) < 0.1) & (self.part[..., 3] > 250)]).min() for angle in np.arange(-3, 3.1, 0.25)]
        self.assertLess(max(edge) - min(edge), 0.12)                    # the inner edge is as far from the opening's middle on every side
        outer = [far[(np.abs(turn - angle) < 0.1) & (self.part[..., 3] > 128 + 64)].max() for angle in (*np.arange(-3, -0.8, 0.25), 2.75, 3.0)]     # the sides without the shadow
        self.assertLess(max(outer) - min(outer), 0.3)
        self.assertAlmostEqual(hr.OUTER, float(np.mean(outer)), delta=0.15)
        self.assertIn(hr.PART, centring_check.POCKET_RINGS)
        self.assertLess(self.part[(far > hr.OUTER + 0.2) & (xx < hr.OPENING[0]) & (yy < hr.OPENING[1]), 3].max(), 2)

    def test_the_light_has_the_originals_glint_and_groove(self):
        before = hr.sectors(hr.original(self.frames), (hr.PAD + hr.CENTRE[0], hr.PAD + hr.CENTRE[1]), 1.0)
        after = hr.sectors(self.part, (hr.OPENING[0] / 3.6, hr.OPENING[1] / 3.6), 3.6)
        self.assertLess(np.abs(after - before)[:, 1:5].max(), 10)
        self.assertGreater(after[5, 3], 1.5 * after[5, 1])             # upper left: the middle of the band shines
        self.assertLess(after[1, 3], 0.7 * after[1, 1])                # lower right: it is a groove between two ridges
        self.assertLess(after[1, 3], 0.7 * after[1, 4])

    def test_the_part_has_one_writer(self):
        with self.assertRaisesRegex(fit.FitError, "hud_ring_build.py alone"):
            fit.run_fit(argparse.Namespace(part=hr.PART, local_root=self.temp.name, manifest=None))
        self.assertEqual(fit.HUD_RING, hr.PART)
        manifest = json.loads((ROOT / "tools/steamwoven_ui/kit.json").read_text(encoding="utf-8"))
        self.assertEqual([hr.PART], [p["id"] for p in manifest["parts"] if str(p.get("provenance")).startswith("rule:hud_ring_build:")])


if __name__ == "__main__":
    unittest.main()
