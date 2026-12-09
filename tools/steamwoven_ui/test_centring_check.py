"""ARC-DEV-4216: the in-game centring measure on synthetic captures and synthetic faces."""
from __future__ import annotations

import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui import centring_check, pngio, socket_check

# A part whose socket is the middle of its frame, with overlay states (the bar's round button, 39 units).
PART = next(p for p in socket_check.socketed() if p.name == "plate.combat_button")
UNITS = PART.units[0]
PX = UNITS * 4          # a face of 4 px per unit: 0.25 px is 0.0625 units


def face(dx: int = 0, size: int = PX) -> pngio.Image:
    """An opaque square in the middle, `dx` px to the right."""
    image = pngio.Image(size, size, bytearray(size * size * 4))
    for y in range(size // 4, size * 3 // 4):
        for x in range(size // 4 + dx, size * 3 // 4 + dx):
            image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = b"\x80\x80\x80\xff"
    return image


class CentringTest(unittest.TestCase):
    def setUp(self):
        self._temp = tempfile.TemporaryDirectory()
        self.addCleanup(self._temp.cleanup)
        self.root = Path(self._temp.name)
        (self.root / "baked" / "x1").mkdir(parents=True)
        (self.root / "captures").mkdir()
        self.faces({})

    def faces(self, shifted: dict[str, int]):
        folder = self.root / "baked" / "x1"
        pngio.write(folder / f"{PART.name}.png", face(shifted.get("idle", 0)))
        empty = pngio.Image(PX, PX, bytearray(PX * PX * 4))
        for state in ("hover", "pressed"):
            pngio.write(folder / f"{PART.name}_{state}.png", empty)
        if "pressed" in shifted:   # an overlay heavy enough on one side to move the composed face
            overlay = pngio.Image(PX, PX, bytearray(PX * PX * 4))
            for y in range(PX // 4, PX * 3 // 4):
                for x in range(PX * 3 // 4, PX * 3 // 4 + shifted["pressed"]):
                    overlay.data[(y * PX + x) * 4:(y * PX + x) * 4 + 4] = b"\xff\xff\xff\xff"
            pngio.write(folder / f"{PART.name}_pressed.png", overlay)

    def capture(self, scale: float, kit_dx_units: float = 0.0, shift=(0.0, 0.0), art_label=None, name="play"):
        side = UNITS * scale
        original = {"label": art_label or f"art {PART.art}", "x": 100.0, "y": 50.0, "w": side, "h": side}
        kit = {"label": PART.name, "x": 100.0 + kit_dx_units * scale, "y": 50.0, "w": side, "h": side, "shift": list(shift)}
        (self.root / "captures" / f"{name}.json").write_text(json.dumps(
            {"schema": 1, "window": name, "size": [2560, 1440], "step": "x1", "kit": [kit, {"label": "glyph.combat_button", "x": 0, "y": 0, "w": 1, "h": 1}], "art": [original]}))

    def rows(self):
        rows, undrawn, _ = centring_check.check(self.root / "captures", self.root / "baked")
        self.assertNotIn(PART.name, undrawn)
        return {row.state: row for row in rows}

    def test_centred_at_one_and_at_a_fractional_scale(self):
        for scale in (1.0, 1.8):
            self.capture(scale)
            rows = self.rows()
            self.assertEqual({"idle", "hover", "pressed"}, set(rows))
            for row in rows.values():
                self.assertTrue(row.passed, row)
                self.assertAlmostEqual(0.0, row.distance, places=6)

    def test_006_units_off_fails_and_004_passes_at_both_scales(self):
        for scale in (1.0, 1.8):
            self.capture(scale, kit_dx_units=0.06)
            row = self.rows()["idle"]
            self.assertFalse(row.passed)
            self.assertAlmostEqual(0.06, row.offset[0], places=6)
            self.assertAlmostEqual(0.06, row.placement[0], places=6)
            self.capture(scale, kit_dx_units=-0.04)
            self.assertTrue(self.rows()["idle"].passed)

    def test_a_state_shifted_alone_fails_alone(self):
        self.faces({"pressed": 4})
        for scale in (1.0, 1.8):
            self.capture(scale)
            rows = self.rows()
            self.assertTrue(rows["idle"].passed and rows["hover"].passed)
            self.assertFalse(rows["pressed"].passed)
            self.assertGreater(rows["pressed"].offset[0], 0.05)
            self.assertAlmostEqual(0.0, rows["pressed"].placement[0], places=6)

    def test_a_face_off_its_own_middle_is_not_placement(self):
        self.faces({"idle": 2})   # 0.5 units
        self.capture(1.8)
        row = self.rows()["idle"]
        self.assertAlmostEqual(0.5, row.offset[0], places=6)
        self.assertAlmostEqual(0.0, row.placement[0], places=6)

    def test_a_socket_shift_moves_the_socket(self):
        self.capture(2.0, kit_dx_units=1.25, shift=(1.25, 0.0))
        self.assertTrue(self.rows()["idle"].passed)
        self.capture(2.0, shift=(1.25, 0.0))
        self.assertAlmostEqual(-1.25, self.rows()["idle"].offset[0], places=6)

    def test_a_part_with_no_original_art_there_fails_and_is_listed(self):
        self.capture(1.0, art_label="art 1")
        row = self.rows()["idle"]
        self.assertFalse(row.passed)
        self.assertIn("no reference", row.note)

    def test_a_frame_label_is_the_same_art(self):
        self.capture(1.0, art_label=f"art {PART.art} #2")
        self.assertTrue(self.rows()["idle"].passed)

    def test_a_shown_state_of_a_whole_face_part_is_that_part(self):
        parts = {p.name: p for p in socket_check.socketed()}
        self.assertEqual("plate.s_air", centring_check.part_of("plate.s_air_pressed", parts).name)
        self.assertIsNone(centring_check.part_of(f"{PART.name}_pressed", parts))
        self.assertIsNone(centring_check.part_of("glyph.combat_button", parts))

    def test_a_disc_button_is_measured_from_the_corner_of_the_art_the_original_draws(self):
        part = next(p for p in socket_check.socketed() if p.art == 771)
        image = face(size=84)
        circle = part.circle
        ex, ey = socket_check.expected_centre(circle, (84, 84))
        scale = 2.4
        original = centring_check.Rect(10, 20, 19 * scale, 19 * scale)
        kit = centring_check.Rect(10, 20, 21 * scale, 21 * scale)
        offset, placement = centring_check.measure(part, image, kit, original, (0, 0))
        self.assertAlmostEqual(0.0, placement[0], places=6)
        self.assertAlmostEqual(0.0, placement[1], places=6)
        self.assertAlmostEqual((42 - ex) / 4, offset[0], places=6)

    def test_a_socketed_art_with_no_kit_part_over_it_fails(self):
        self.capture(1.0)
        path = self.root / "captures" / "play.json"
        capture = json.loads(path.read_text())
        capture["art"].append({"label": f"art {PART.art}", "x": 500.0, "y": 50.0, "w": 39.0, "h": 39.0})
        capture["art"].append({"label": "art 34", "x": 700.0, "y": 50.0, "w": 39.0, "h": 39.0})   # known unwired (#4227)
        path.write_text(json.dumps(capture))
        rows, _, _ = centring_check.check(self.root / "captures", self.root / "baked")
        missing = [row for row in rows if row.state == "missing"]
        self.assertEqual([PART.name], [row.part for row in missing])
        self.assertFalse(missing[0].passed)

    def test_a_disc_button_is_paired_with_the_art_the_original_draws_there(self):
        part = next(p for p in socket_check.socketed() if p.art == 771)
        pngio.write(self.root / "baked" / "x1" / f"{part.name}.png", face(size=84))
        original = {"label": "art 24", "x": 10.0, "y": 20.0, "w": 38.0, "h": 38.0}
        kit = {"label": part.name, "x": 10.0, "y": 20.2, "w": 42.0, "h": 42.0}   # 0.1 units low
        (self.root / "captures" / "sheet.json").write_text(json.dumps({"schema": 1, "window": "sheet", "size": [2560, 1440], "step": "x1", "kit": [kit], "art": [original]}))
        rows, _, _ = centring_check.check(self.root / "captures", self.root / "baked")
        self.assertEqual(["idle"], [row.state for row in rows])
        self.assertAlmostEqual(0.0, rows[0].placement[0], places=6)
        self.assertAlmostEqual(0.1, rows[0].placement[1], places=6)

    def test_main_writes_the_table_and_exits_by_the_result(self):
        arguments = [str(self.root / "captures"), "--kit", str(self.root / "baked"), "--out", str(self.root / "table.md")]
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(2, centring_check.main(arguments))
            self.capture(1.0)
            self.assertEqual(1, centring_check.main(arguments))   # the other windows and sizes are missing
            whole = json.loads((self.root / "captures" / "play.json").read_text())
            for window in centring_check.WINDOWS:
                for size in centring_check.SIZES:
                    (self.root / "captures" / f"{window}-{size}.json").write_text(json.dumps({**whole, "window": window, "size": [int(n) for n in size.split("x")]}))
            (self.root / "captures" / "play.json").unlink()
            self.assertEqual(0, centring_check.main(arguments))
            (self.root / "captures" / "play-2560x1440.json").unlink()
            self.capture(1.0, kit_dx_units=0.06)
            self.assertEqual(1, centring_check.main(arguments))
        text = (self.root / "table.md").read_text()
        self.assertIn(f"| play | {PART.name} | idle | 2560x1440 | 1 | +0.060, +0.000 | +0.060, +0.000 | FAIL |", text)


if __name__ == "__main__":
    unittest.main()
