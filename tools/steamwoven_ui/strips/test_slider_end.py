"""ARC-UI-6768: tests of slider_end.py on synthetic pictures; run with the private venv of schematic.py (numpy, Pillow)."""
from __future__ import annotations

import tempfile
import unittest

import numpy as np

from tools.steamwoven_ui.strips import slider_end as b


def level() -> np.ndarray:
    out = np.dstack([np.tile(np.array((190.0, 35.0, 30.0)), (96, 432, 1)), np.full((96, 432), 255.0)])
    out[:16, :, :3] = out[86:, :, :3] = (85, 45, 12)
    out[16:86, :10, :3] *= np.linspace(0.7, 1, 10)[None, :, None]
    return out


def plate() -> np.ndarray:
    out = np.dstack([np.full((204, 768, 3), 20.0), np.full((204, 768), 255.0)])
    out[102:172, 163:171, :3] = (110, 20, 18)
    return out


class SliderEndTests(unittest.TestCase):
    def test_the_level_has_no_dark_columns(self) -> None:
        made = b.level_without_band(level())
        light = made[b.RED_ROWS, :, 0].mean(0)
        self.assertGreater(light[0] / light[20], 0.95)
        self.assertLess(np.abs(np.diff(light[:20])).max(), 2)
        np.testing.assert_array_equal(made[:, b.END:], level()[:, b.END:])
        np.testing.assert_array_equal(made[:8], level()[:8])

    def test_the_plates_red_is_the_levels_end(self) -> None:
        end = b.level_without_band(level())
        made = b.plate_with_red(plate(), end)
        self.assertLess(np.abs(made[137, 164:169, :3] - end[48, :4, :3].mean(0)).max(), 3)
        changed = np.argwhere(np.abs(made - plate()).max(-1) > 0)
        self.assertGreaterEqual(changed[:, 1].min(), 162)
        self.assertLessEqual(changed[:, 1].max(), 170)
        np.testing.assert_array_equal(made[..., 3], plate()[..., 3])

    def test_a_second_run_changes_nothing(self) -> None:
        once = b.level_without_band(level())
        self.assertLess(np.abs(b.level_without_band(once) - once).max(), 0.5)
        laid = b.plate_with_red(plate(), once)
        self.assertLess(np.abs(b.plate_with_red(laid, once) - laid)[:, 163:170].max(), 0.5)

    def test_a_folder_outside_the_local_root_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as t, tempfile.TemporaryDirectory() as other:
            self.assertEqual(b.main(["build", "--out", other, "--local-root", t]), 2)


if __name__ == "__main__":
    unittest.main()
