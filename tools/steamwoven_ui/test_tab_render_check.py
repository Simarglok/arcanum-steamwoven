"""ARC-UI-4488: tab_render_check.py on synthetic pictures only (needs numpy, scipy and Pillow: the private venv of `schematic.py`; skipped without them)."""
from __future__ import annotations

import math
import sys
import tempfile
import unittest
from pathlib import Path

try:
    import numpy as np
    from PIL import Image
    from scipy import ndimage as ndi
except ImportError:  # the system python has none of them
    np = None

sys.path.insert(0, str(Path(__file__).resolve().parent))


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class TabRenderCheckTests(unittest.TestCase):
    def test_a_part_drawn_at_a_fractional_place_is_found_to_a_twentieth_of_a_pixel(self):
        import tab_render_check as t
        rng = np.random.default_rng(1)
        master = np.zeros((60, 60, 4))
        yy, xx = np.mgrid[0:60, 0:60]
        disc = np.hypot(xx + 0.5 - 30, yy + 0.5 - 30) < 28
        master[..., :3] = rng.uniform(20, 200, (60, 60, 3))
        master[disc, 3] = 255
        size, place = (84.0, 84.0), (40.35, 25.7)
        capture = np.zeros((200, 200, 4)); capture[..., 3] = 255
        ys, xs = np.mgrid[0:200, 0:200]
        u, v = (xs + 0.5 - place[0]) / size[0] * 60 - 0.5, (ys + 0.5 - place[1]) / size[1] * 60 - 0.5
        for k in range(3):
            capture[..., k] = ndi.map_coordinates(master[..., k], [v, u], order=1, mode="nearest")
        found = t.match(capture, master, size, (38.0, 27.0), (master[..., 3] >= 250) & (np.hypot(xx + 0.5 - 30, yy + 0.5 - 30) < 20))
        self.assertAlmostEqual(place[0], found.x, delta=0.1)
        self.assertAlmostEqual(place[1], found.y, delta=0.1)

    def test_geometry_is_the_zone_of_the_verification_sizes(self):
        import tab_render_check as t
        self.assertEqual((2.4, 320.0, 98), t.geometry((2560, 1440)))
        self.assertEqual((1.8, 240.0, 74), t.geometry((1920, 1080)))
        scale, x, y = t.geometry((1024, 768))
        self.assertAlmostEqual(1.28, scale)
        self.assertEqual((0.0, 52), (x, y))

    def test_the_constants_are_the_composers(self):
        import re
        import tab_render_check as t
        source = (Path(__file__).resolve().parents[2] / "tools" / "terrain-viewer" / "Core" / "SteamwovenKitComposer.cs").read_text()
        found = dict(re.findall(r"(SheetTabRingOpening[XY]) = ([\d.]+)", source))
        self.assertEqual(t.RING_OPENING, (float(found["SheetTabRingOpeningX"]), float(found["SheetTabRingOpeningY"])))


if __name__ == "__main__":
    unittest.main()
