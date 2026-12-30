"""Tests of bar_icons.py (ARC-UI-5928) on synthetic signs; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.strips import bar_icons as bi  # noqa: E402
from tools.steamwoven_ui.inventory import count_icons as ci  # noqa: E402
from tools.steamwoven_ui.shared import fit  # noqa: E402


class BarIconTests(unittest.TestCase):
    def test_every_picture_is_opaque_on_black_and_keeps_its_arts_colour(self) -> None:
        y, x = np.mgrid[:300, :300]
        sign = np.zeros((300, 300, 4))
        sign[np.hypot(x - 150, y - 150) < 120] = (120, 120, 120, 255)
        sign = sign / (1, 1, 1, 255)                     # as `count_icons.signs` gives them: premultiplied colour, cover 0 to 1
        art = np.zeros((*bi.UNITS[::-1], 3))
        art[6:20, 12:26] = (150, 110, 40)
        before = dict(bi.PLACES)
        bi.PLACES["arrows"] = (14 / 240, 14 / 240, 19 - 150 * 14 / 240, 13 - 150 * 14 / 240)
        try:
            picture = np.asarray(bi.picture(art, {"arrows": sign}, ("arrows",))).astype(float)
        finally:
            bi.PLACES.clear()
            bi.PLACES.update(before)
        self.assertEqual(picture.shape, (*bi.SIZE[::-1], 4))
        self.assertTrue((picture[..., 3] == 255).all())
        self.assertLess(picture[:8, :, :3].max(), 3)
        middle = picture[40:52, 60:76, :3].mean((0, 1))
        self.assertGreater(middle[0] - middle[2], 60)

    def test_a_missing_art_is_named(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaises(ci.IconError):
                bi.original(Path(folder), "474-Ammo_Icon_Gold")

    def test_the_mana_store_keeps_the_packs_frame_and_the_rest_have_one_writer(self) -> None:
        self.assertNotIn("picture.ammo_icon_mana", bi.PICTURES)
        self.assertEqual({part for part, tool in fit.BOTTOM_STRIP_PARTS.items() if tool == "bar_icons"}, set(bi.PICTURES))
        self.assertEqual({name for _, names in bi.PICTURES.values() for name in names}, set(bi.PLACES))


if __name__ == "__main__":
    unittest.main()
