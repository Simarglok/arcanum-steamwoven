"""ARC-UI-3189: the strips' seam measure on synthetic masters and on the layouts of the viewer's own table."""
from __future__ import annotations

import contextlib
import io
from pathlib import Path
import tempfile
import unittest

from tools.steamwoven_ui import pngio, strip_seams as ss

SOURCE = ss.COMPOSER.read_text(encoding="utf-8")


def rows(width: int, height: int, first: int, step: int = 2) -> pngio.Image:
    """A picture whose rows zigzag by `step` around `first`: every inner step is the same."""
    image = pngio.Image.blank(width, height, (0, 0, 0, 255))
    for y in range(height):
        v = first + (y % 2) * step
        image.data[y * width * 4:(y + 1) * width * 4] = bytes((v, v, v, 255)) * width
    return image


class LayoutTests(unittest.TestCase):
    def setUp(self) -> None:
        self.screens = {s.name: s for s in ss.screens(SOURCE)}

    def test_every_window_and_screen_of_the_viewer_is_read(self) -> None:
        for name in ("Inventory", "Loot", "Character", "Logbook", "WorldMap", "Schematic", "Barter", "BarterFollower", "Reading",
                     "SaveLoad (two strips)", "PremadeBrowser (two strips)", "NewCharacter (two strips)", "CharacterEditor (two strips)", "OpeningShop (two strips)"):
            self.assertIn(name, self.screens)

    def test_pieces_strips_and_layers(self) -> None:
        inventory = self.screens["Inventory"]
        self.assertEqual((("backdrop.pdoll", 0, 0), ("backdrop.inventor", 1290, 0)), inventory.window)
        self.assertEqual(("board.inttop", 0, 0), inventory.top[0])
        self.assertIn(("hardware.hud_plate_right", 1938, 0), inventory.top)
        self.assertEqual(("board.intbotom", 0, 0), inventory.bottom[0])
        self.assertIn(("hardware.hud_vial_r", 2664, 6), inventory.bottom)
        self.assertNotIn("hardware.hud_vial", {part for part, _, _ in inventory.top})

    def test_a_two_strip_screen_borrows_its_window(self) -> None:
        editor = self.screens["CharacterEditor (two strips)"]
        self.assertEqual("board.charcreatetopbar", editor.top[0][0])
        self.assertEqual("board.charcreatebottombar", editor.bottom[0][0])
        self.assertEqual((("backdrop.char_maint", 0, 0),), editor.window)

    def test_a_table_it_cannot_read_is_an_error(self) -> None:
        with self.assertRaises(ss.SeamError):
            ss.screens("class Empty { }")

    def test_a_row_in_another_form_is_an_error_not_a_gap(self) -> None:
        for old, new in (('[SteamwovenKitWindow.Schematic] = new([(', '[SteamwovenKitWindow.Schematic] = new([\n('),
                         ('("backdrop.loot", 1290)', '("backdrop.loot", LootWidth)'), ('("backdrop.loot", 1290)', '("backdrop.loot", 1200)'),
                         ('[SteamwovenKitScreen.SaveLoad] = new("', '[SteamwovenKitScreen.SaveLoad] = new(\n"'),
                         ('new("hardware.hud_wires", 1392, 0)', 'new("hardware.hud_wires", -6, 0)'), ('new("hardware.menu_window", 702', 'new("plate.menu_window", 702')):
            with self.subTest(new):
                self.assertIn(old, SOURCE)
                with self.assertRaises(ss.SeamError):
                    ss.screens(SOURCE.replace(old, new))

    def test_the_doll_covers_lie_in_the_zone_and_reach_its_foot(self) -> None:
        heights = {"backdrop.loot_pd": 960, "backdrop.barter_pd": 876, "backdrop.pd_cover4inven": 1440}
        for base, label, (part, x, y) in ss.COVERS:
            self.assertEqual((part, x, y), self.screens[f"{base}, {label}"].window[-1])
            self.assertEqual(ss.WINDOW_H, y + heights[part])


class MeasureTests(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.folder = Path(folder.name)

    def put(self, part: str, image: pngio.Image) -> None:
        pngio.write(self.folder / f"{part}.png", image)

    def measure(self, zone: int) -> dict:
        self.put("top", rows(ss.WIDTH, ss.TOP_H, 40))
        self.put("bottom", rows(ss.WIDTH, 30, 40))
        self.put("zone", rows(ss.WIDTH, ss.WINDOW_H, zone))
        return ss.measure(ss.Screen("w", (("top", 0, 0),), (("zone", 0, 0),), (("bottom", 0, 0),)), ss.Masters(self.folder))

    def test_a_smooth_join_passes_and_a_step_fails(self) -> None:
        smooth = self.measure(40)
        self.assertEqual(1.0, smooth["top"]["ratio"])
        self.assertTrue(smooth["bottom"]["passed"])
        step = self.measure(60)
        self.assertGreater(step["top"]["ratio"], ss.TARGET)
        self.assertFalse(step["top"]["passed"])
        self.assertFalse(step["bottom"]["within_target"])

    def test_the_target_does_not_pass_the_gate(self) -> None:
        between = ss.lines([{"window": "w", "top": self.measure(40)["top"], "bottom": {"ratio": 1.7, "passed": False, "within_target": True, "edge_luma": 1.0, "edge_over_ground": 0.0}}])
        self.assertIn("FAIL (within 1.8)", between[-1])

    def test_a_missing_master_is_named(self) -> None:
        result = ss.measure(ss.Screen("w", (("top", 0, 0),), (("zone", 0, 0),), (("bottom", 0, 0),)), ss.Masters(self.folder))
        self.assertEqual(["bottom", "top", "zone"], result["missing"])
        with contextlib.redirect_stdout(io.StringIO()) as out:
            self.assertEqual(2, ss.main(["--masters", str(self.folder)]))
        self.assertIn("SEAMS NONE", out.getvalue())

    def test_a_layer_covers_what_lies_below_it(self) -> None:
        self.put("under", rows(4, 4, 10, 0))
        half = rows(2, 4, 110, 0)
        for i in range(3, len(half.data), 4):
            half.data[i] = 128
        self.put("over", half)
        got = ss.slab(ss.Masters(self.folder), (("under", 0, 0), ("over", 1, 1)), 1, 2, 4)
        self.assertEqual([10, 60, 60, 10], list(got[0::4]))


if __name__ == "__main__":
    unittest.main()
