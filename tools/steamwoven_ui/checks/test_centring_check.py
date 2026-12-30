"""ARC-DEV-4216: the in-game centring measure on synthetic captures and synthetic faces."""
from __future__ import annotations

import contextlib
import io
import json
import math
import re
import tempfile
import unittest
import unittest.mock
from pathlib import Path

from tools.steamwoven_ui.checks import centring_check, socket_check
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.controls import ring_kit

# A part whose socket is the middle of its frame, with overlay states (the bar's round button, 39 units).
PART = next(p for p in socket_check.socketed() if p.name == "plate.combat_button")
SEAT = PART.seat         # units: the viewer lays the face this far off the middle of its art, on its ring (ARC-UI-5939)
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
        pngio.write(self.root / "baked" / "x1" / "hardware.hud_ring.png", ring_master())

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
        kit = {"label": PART.name, "x": 100.0 + (kit_dx_units + SEAT[0]) * scale, "y": 50.0 + SEAT[1] * scale, "w": side, "h": side, "shift": list(shift)}
        (self.root / "captures" / f"{name}.json").write_text(json.dumps(
            {"schema": 1, "window": name, "size": [2560, 1440], "step": "x1", "kit": [kit, {"label": "glyph.combat_button", "x": 0, "y": 0, "w": 1, "h": 1},
                                                                   {"label": "hardware.hud_ring", "x": 100.0 + SEAT[0] * scale - side / 4, "y": 50.0 + SEAT[1] * scale - side / 4, "w": side * 1.5, "h": side * 1.5}], "art": [original]}))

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

    def test_a_seated_face_may_stand_half_a_pixel_off_with_its_ring_but_not_in_its_canvas(self):
        """ARC-UI-5869: the ring is whole px and the bar's round face goes with it."""
        self.capture(2.4, kit_dx_units=0.2)
        self.assertTrue(self.rows()["idle"].passed and self.rows()["idle"].grid)
        self.capture(2.4, kit_dx_units=0.3)
        self.assertFalse(self.rows()["idle"].passed)

    def test_of_two_seated_faces_the_failing_one_is_kept_not_the_farther_one_inside_the_grid(self):
        self.capture(1.28)
        path = next((self.root / "captures").glob("*.json"))
        capture = json.loads(path.read_text())
        face, art = capture["kit"][0], capture["art"][0]
        far = {"x": art["x"] + 300}
        capture["art"].append(art | far)
        for order in (1, -1):
            left, top = SEAT[0] * 1.28, SEAT[1] * 1.28
            pair = [face | {"x": art["x"] + left + 0.5, "y": art["y"] + top + 0.5}, face | {"x": far["x"] + left + 0.65, "y": art["y"] + top}]    # 0.55 unit inside the grid, 0.51 unit outside
            path.write_text(json.dumps(capture | {"kit": pair[::order] + capture["kit"][1:]}))
            row = self.rows()["idle"]
            self.assertFalse(row.passed, row)
            self.assertAlmostEqual(0.65, row.pixels[0], places=3)
        self.faces({"idle": 4})
        self.capture(2.4)
        self.assertFalse(self.rows()["idle"].passed)

    @unittest.mock.patch.object(centring_check, "SEATED_PLATES", frozenset())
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

    def test_the_bars_light_buttons_and_their_lit_faces_are_measured(self):
        """ARC-UI-4263: a square plate and the lit face over the same art's place; one 0.06 units off fails, one that is not drawn is missing."""
        parts = centring_check.measured_parts()
        self.assertEqual({"plate.log_but": 187, "plate.char_but": 169, "plate.invn_but": 186, "plate.tmap_but": 193, "plate.wmap_but": 194,
                          "state.log_on": 560, "state.char_on": 561, "state.invn_on": 559, "state.tmap_on": 558, "state.wmap_on": 195}, {p.name: p.art for p in centring_check.light_plates()})
        for name, art in (("plate.log_but", 187), ("state.log_on", 560)):
            self.assertEqual((34.0, 34.0), parts[name].units)
            pngio.write(self.root / "baked" / "x1" / f"{name}.png", pngio.Image(120, 120, bytearray(b"\x80\x80\x80\xff" * 120 * 120)))
            for off, passed in ((0.0, True), (0.06, False)):
                at = {"x": 10.4, "y": 4.8, "w": 81.6, "h": 81.6}
                (self.root / "captures" / "bar.json").write_text(json.dumps({"schema": 1, "window": "w", "size": [2560, 1440], "step": "x1",
                                                                             "kit": [{**at, "label": name, "x": 10.4 + off * 2.4}], "art": [{**at, "label": f"art {art}"}]}))
                self.assertEqual({name: passed}, {row.part: row.passed for row in centring_check.check(self.root / "captures", self.root / "baked")[0]})
            (self.root / "captures" / "bar.json").write_text(json.dumps({"schema": 1, "window": "w", "size": [2560, 1440], "step": "x1", "kit": [], "art": [{**at, "label": f"art {art}"}]}))
            self.assertEqual([(name, "missing", False)], [(r.part, r.state, r.passed) for r in centring_check.check(self.root / "captures", self.root / "baked")[0]])

    def test_a_window_captured_for_a_part_fails_without_it(self):
        """A light that did not light is in neither reading of the capture, so nothing but the window's own list can miss it."""
        for window, count in (("bar-idle-town", 4), ("bar-idle-world", 4), ("bar-lit-town", 4), ("bar-lit-world", 4), ("barter-follower", 2)):
            (self.root / "captures" / "bar.json").write_text(json.dumps({"schema": 1, "window": window, "size": [2560, 1440], "step": "x1", "kit": [], "art": []}))
            rows = centring_check.check(self.root / "captures", self.root / "baked")[0]
            self.assertEqual([("missing", False)] * count, [(r.state, r.passed) for r in rows], window)
        named = {part for window in centring_check.WINDOWS for part in centring_check.expected_parts(window)}
        self.assertLessEqual({p.name for p in centring_check.light_plates()}, named)
        self.assertEqual(17, sum(part.startswith("glyph.") for part in named))
        self.assertEqual((), centring_check.expected_parts("play"))

    def test_the_symbols_ask_for_the_private_venv_or_a_real_folder(self):
        self.capture(1.0)
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(2, centring_check.main([str(self.root / "captures"), "--kit", str(self.root / "baked"), "--symbols", str(self.root / "none")]))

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
        capture["art"].append({"label": "art 34", "x": 700.0, "y": 50.0, "w": 39.0, "h": 39.0})   # a known unwired art (none now: the three sheet tabs are wired, #4488; the table is patched)
        path.write_text(json.dumps(capture))
        with unittest.mock.patch.dict(centring_check.UNWIRED, {34: "#test"}):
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

    @unittest.mock.patch.object(centring_check, "SEATED_PLATES", frozenset())
    @unittest.mock.patch.object(centring_check, "expected_parts", lambda window: ())   # one made-up part stands for every window here
    def test_main_writes_the_table_and_exits_by_the_result(self):
        arguments = [str(self.root / "captures"), "--kit", str(self.root / "baked"), "--out", str(self.root / "table.md")]
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(2, centring_check.main(arguments))
            self.capture(100.0)   # a scale that puts the face's seat on whole px: here no plate is a seated one
            self.assertEqual(1, centring_check.main(arguments))   # the other windows and sizes are missing
            whole = json.loads((self.root / "captures" / "play.json").read_text())
            for window in centring_check.WINDOWS:
                for size in centring_check.SIZES:
                    (self.root / "captures" / f"{window}-{size}.json").write_text(json.dumps({**whole, "window": window, "size": [int(n) for n in size.split("x")]}))
            (self.root / "captures" / "play.json").unlink()
            self.assertEqual(0, centring_check.main(arguments))
            (self.root / "captures" / "play-2560x1440.json").unlink()
            self.capture(100.0, kit_dx_units=0.06)
            self.assertEqual(1, centring_check.main(arguments))
        text = (self.root / "table.md").read_text()
        self.assertIn(f"| play | {PART.name} | idle | 2560x1440 | 1 | +0.060, +0.000 | +0.060, +0.000 | FAIL |", text)


def disc(size: int) -> pngio.Image:
    """An opaque round dome filling a square face."""
    image = pngio.Image(size, size, bytearray(size * size * 4))
    for y in range(size):
        for x in range(size):
            if math.hypot(x + 0.5 - size / 2, y + 0.5 - size / 2) < size / 2 - 0.5:
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((30, 30, 20, 255))
    return image


def ring_master(size: int = 40, pocket_dx: int = 0) -> pngio.Image:
    """A square ring: an opaque frame with an enclosed transparent pocket (`pocket_dx` px right of the middle) and a transparent corner outside."""
    image = pngio.Image(size, size, bytearray(size * size * 4))
    for y in range(4, size - 4):
        for x in range(4, size - 4):
            inside = size // 2 - 6 + pocket_dx <= x < size // 2 + 6 + pocket_dx and size // 2 - 6 <= y < size // 2 + 6
            if not inside:
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = b"\xb0\x90\x40\xff"
    return image


class RingTest(unittest.TestCase):
    """#4295: the hardware layers over the buttons."""
    ART = 470
    UNITS = 39

    def setUp(self):
        self._temp = tempfile.TemporaryDirectory()
        self.addCleanup(self._temp.cleanup)
        self.root = Path(self._temp.name)
        (self.root / "baked" / "x1").mkdir(parents=True)
        (self.root / "captures").mkdir()
        pngio.write(self.root / "baked" / "x1" / "hardware.hud_ring.png", ring_master())

    def capture(self, scale: float, dx_units: float = 0.0, dx_px: float = 0.0, art: int | None = None, extra=()):
        side = self.UNITS * scale
        button = {"label": f"art {art or self.ART}", "x": 100.0, "y": 50.0, "w": side, "h": side}
        ring_side = side * 1.5
        # the ring's opening is the middle of its rectangle: put that on the button's middle, then move it
        ring = {"label": "hardware.hud_ring", "x": 100.0 + side / 2 - ring_side / 2 + dx_units * scale + dx_px, "y": 50.0 + side / 2 - ring_side / 2, "w": ring_side, "h": ring_side}
        (self.root / "captures" / "play.json").write_text(json.dumps({"schema": 1, "window": "play", "size": [2560, 1440], "step": "x1", "kit": [ring, *extra], "art": [button]}))

    def rows(self):
        rows, lens = centring_check.check_rings(self.root / "captures", self.root / "baked")
        return rows, lens

    def test_the_opening_is_the_enclosed_pocket(self):
        self.assertEqual((0.5, 0.5), centring_check.opening(ring_master()))
        self.assertEqual((0.5 + 2 / 40, 0.5), centring_check.opening(ring_master(pocket_dx=2)))
        self.assertIsNone(centring_check.opening(pngio.Image(8, 8, bytearray(8 * 8 * 4))))   # nothing is enclosed

    def test_a_centred_ring_passes_at_one_and_at_a_fractional_scale(self):
        for scale in (1.0, 2.4):
            self.capture(scale)
            (row,), _ = self.rows()
            self.assertEqual("pass", row.result)
            self.assertAlmostEqual(0.0, row.distance, places=6)
            self.assertAlmostEqual(-SEAT[0], row.socket[0], places=6)

    def test_006_units_off_is_over_the_limit_and_inside_the_grid_at_small_scales(self):
        for scale in (1.0, 2.4):
            self.capture(scale, dx_units=0.06)
            (row,), _ = self.rows()
            self.assertAlmostEqual(0.06, row.offset[0], places=6)
            self.assertAlmostEqual(0.06 * scale, row.pixels[0], places=6)
            self.assertEqual("grid", row.result)    # 0.06 and 0.14 px: no pixel grid tells it from a placement
            self.capture(scale, dx_units=-0.04)
            self.assertEqual("pass", self.rows()[0][0].result)

    def test_006_units_off_at_a_large_scale_is_a_real_fail(self):
        self.capture(10.0, dx_units=0.06)    # 0.6 px
        (row,), _ = self.rows()
        self.assertEqual("FAIL", row.result)

    def test_the_pixel_grid_residual_is_the_recorded_exception_not_a_fail(self):
        for dx in (0.5, -0.5):
            self.capture(2.4, dx_px=dx)       # half a pixel: 0.21 units
            (row,), _ = self.rows()
            self.assertGreater(row.distance, centring_check.LIMIT)
            self.assertEqual("grid", row.result)
            self.assertTrue(row.passed)
        self.capture(2.4, dx_px=0.9)
        self.assertEqual("FAIL", self.rows()[0][0].result)

    def test_a_ring_with_no_button_fails_and_a_lens_ring_is_counted_only(self):
        self.capture(1.0, art=1, extra=[{"label": "hardware.lens_ring", "x": 0, "y": 0, "w": 9, "h": 9}])
        rows, lens = self.rows()
        self.assertEqual(1, lens)
        self.assertEqual(["FAIL"], [row.result for row in rows])
        self.assertIn("no button", rows[0].note)

    def test_a_button_with_no_ring_over_it_fails_as_missing(self):
        self.capture(1.0)
        path = self.root / "captures" / "play.json"
        capture = json.loads(path.read_text())
        capture["art"].append({"label": "art 471", "x": 400.0, "y": 50.0, "w": 39.0, "h": 39.0})
        path.write_text(json.dumps(capture))
        rows, _ = self.rows()
        self.assertEqual(["FAIL", "pass"], sorted(row.result for row in rows))
        self.assertIn("missing", next(row.note for row in rows if row.art == 471))

    def test_the_new_character_cycle_buttons_are_named_as_having_no_ring_and_other_windows_are_not(self):
        # ARC-UI-5018: the screen's sockets are the original backdrop's, so art 757 and 758 there are named, not failed; the same art elsewhere has no such reason.
        for window, art, result in (("new-character", 757, "named"), ("new-character", 758, "named"), ("barter", 757, "FAIL"), ("play", 471, "FAIL")):
            capture = {"schema": 1, "window": window, "size": [2560, 1440], "step": "x1", "kit": [], "art": [{"label": f"art {art}", "x": 100.0, "y": 50.0, "w": 55.2, "h": 55.2}]}
            (self.root / "captures" / "play.json").write_text(json.dumps(capture))
            rows, _ = self.rows()
            (row,) = rows
            self.assertEqual(result, row.result, (window, art))
            self.assertEqual(result == "named", row.passed)
            if result == "named":
                self.assertIn("hardware.bar_ring", row.note)

    def test_the_new_character_arrows_are_measured_against_the_middles_of_their_rings(self):
        # ARC-UI-5888: the three arrows of a side stand each in its own ring, whose middle the original's dome misses; an incomplete column has no socket.
        for art, name in ((757, "plate.mpcycleleftbutton"), (758, "plate.mpcyclerightbutton")):
            part = centring_check.measured_parts()[name]
            sockets = centring_check.RING_SOCKETS["new-character", art]
            arts = [{"label": f"art {art}" + (f" #{n}" if n else ""), "x": 100.0, "y": 50.0 + 100 * n, "w": 46.0, "h": 46.0} for n in range(3)]
            ex, ey = centring_check._expected(part.circle, (100, 100))
            for n, (x, y) in enumerate(sockets):
                original = centring_check._rect(arts[n])
                dx, dy = centring_check.ring_socket_shift("new-character", part, original, arts)
                self.assertAlmostEqual(x, ex * part.units[0] + dx, places=6)
                self.assertAlmostEqual(y, ey * part.units[1] + dy, places=6)
                self.assertIsNone(centring_check.ring_socket_shift("new-character", part, original, arts[:n] + arts[n + 1:]))
                self.assertIsNone(centring_check.ring_socket_shift("barter-follower", part, original, arts))

    def test_the_ring_sockets_are_the_viewers(self):
        text = (Path(__file__).resolve().parents[3] / "src/Arcanum.Presentation/SteamwovenMenuParts.cs").read_text(encoding="utf-8")
        for (_, art), sockets in centring_check.RING_SOCKETS.items():
            side = "Left" if art == 757 else "Right"
            rows = re.findall(rf"Cycle{side}Art, (\d+), (\d+)\)\] = new\(BarRing, \d+, ([\d.]+), BodyTop \+ ([\d.]+)\)", text)
            found = sorted((int(y), round(float(cx) - int(x), 2), round(41 + float(cy) - int(y), 2)) for x, y, cx, cy in rows)
            self.assertEqual(list(sockets), [(x, y) for _, x, y in found])

    def test_a_second_button_of_the_same_art_with_no_ring_is_not_hidden_by_the_first(self):
        self.capture(1.0)
        path = self.root / "captures" / "play.json"
        capture = json.loads(path.read_text())
        capture["art"].append({"label": f"art {self.ART}", "x": 400.0, "y": 50.0, "w": 39.0, "h": 39.0})
        path.write_text(json.dumps(capture))
        rows, _ = self.rows()
        self.assertEqual(["FAIL", "pass"], sorted(row.result for row in rows))
        self.assertTrue(all(row.art == self.ART for row in rows))

    def test_the_worst_row_is_the_failing_one_not_the_longest_inside_the_grid(self):
        grid = centring_check.RingRow("w", "hardware.hud_ring", 470, "s", (0.2, 0.2), (0.5, 0.5), None)
        fail = centring_check.RingRow("w", "hardware.hud_ring", 470, "s", (0.3, 0.0), (0.7, 0.0), None)
        self.assertTrue(grid.passed and not fail.passed)
        self.assertGreater(centring_check.severity(fail), centring_check.severity(grid))

    def test_the_opening_is_the_inner_brass_edge_where_the_shadow_inside_it_is_lopsided(self):
        """#4390: a ring whose dark inner shadow is thicker on one side has its pocket centre off the brass's: the brass circle is the opening."""
        size, brass = 80, (200, 150, 60, 255)
        image = pngio.Image(size, size, bytearray(size * size * 4))
        for y in range(size):
            for x in range(size):
                r = math.hypot(x + 0.5 - 40, y + 0.5 - 40)
                i = (y * size + x) * 4
                inner_shadow = 20 if y + 0.5 < 40 else 20 - 8     # the shadow is thicker above: the pocket's edge stands lower on that side
                if 24 <= r < 32:
                    image.data[i:i + 4] = bytes(brass)
                elif 24 - 6 <= r < 24:
                    image.data[i:i + 4] = bytes((30, 25, 20, 255)) if r >= 24 - (inner_shadow - 14) else bytes((0, 0, 0, 0))
        fraction = centring_check.opening(image)
        self.assertAlmostEqual(40.0, fraction[0] * size, delta=0.3)
        self.assertAlmostEqual(40.0, fraction[1] * size, delta=0.3)

    def test_a_ring_is_measured_against_the_drawn_dome_of_its_plate_at_the_snapped_top_left(self):
        """#4390: the plate's top left is snapped to whole pixels (halves up); the ring's opening is compared with its dome's circle there, not with the button's rectangle."""
        plate = socket_check.Socketed("plate.test_button", (self.UNITS, self.UNITS), None, True, self.ART)
        side = self.UNITS * 2.4
        pngio.write(self.root / "baked" / "x1" / "plate.test_button.png", disc(42))
        ring_side = side * 1.5
        button = {"label": f"art {self.ART}", "x": 100.6, "y": 50.6, "w": side, "h": side}
        kit_plate = {"label": plate.name, "x": 100.6, "y": 50.6, "w": side, "h": side, "shift": [0, 0]}
        dome = (101 + side / 2, 51 + side / 2)           # snapped top left plus half the rectangle
        ring = {"label": "hardware.hud_ring", "x": dome[0] - ring_side / 2, "y": dome[1] - ring_side / 2, "w": ring_side, "h": ring_side}
        (self.root / "captures" / "play.json").write_text(json.dumps({"schema": 1, "window": "play", "size": [2560, 1440], "step": "x1", "kit": [ring, kit_plate], "art": [button]}))
        rows, _ = centring_check.check_rings(self.root / "captures", self.root / "baked", {plate.name: plate})
        self.assertAlmostEqual(0.0, rows[0].pixels[0], places=2)
        self.assertAlmostEqual(0.0, rows[0].pixels[1], places=2)
        self.assertEqual("idle", rows[0].state)

    def test_the_visible_dome_of_a_plate_is_not_its_alpha_circle(self):
        """#4390: a dome with a brass crescent at the lower right (inside its alpha) has its visible dome (the crescent is no dome) up and left of the alpha circle; the check judges the visible dome."""
        size = 60
        image = pngio.Image(size, size, bytearray(size * size * 4))
        for y in range(size):
            for x in range(size):
                r = math.hypot(x + 0.5 - 30, y + 0.5 - 30)
                if r < 29.5:
                    crescent = r > 25 and x + y > 60       # lighter brass band on the lower right
                    image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((190, 140, 60, 255) if crescent else (30, 28, 12, 255))
        alpha, dark = centring_check.face_circle(image), centring_check.visible_dome(image)
        self.assertAlmostEqual(30.0, alpha[0], delta=0.2)
        self.assertLess(dark[0], alpha[0] - 0.5)
        self.assertLess(dark[1], alpha[1] - 0.5)

    def _top_strip(self, plate_in_capture=True, plate_image=None, ring_image=None):
        """The top strip's ring over its plate (art 137, 23 units), as ring_rows reads it."""
        side = 23 * 2.4
        pngio.write(self.root / "baked" / "x1" / "hardware.hud_top_ring.png", ring_image or ring_master())
        pngio.write(self.root / "baked" / "x1" / "plate.lilgrnbut.png", plate_image or disc(42))
        button = {"label": "art 137", "x": 100.0, "y": 50.0, "w": side, "h": side}
        ring_side = side * 1.5
        ring = {"label": "hardware.hud_top_ring", "x": 100.0 + side / 2 - ring_side / 2, "y": 50.0 + side / 2 - ring_side / 2, "w": ring_side, "h": ring_side}
        kit = [ring] + ([{"label": "plate.lilgrnbut", "x": 100.0, "y": 50.0, "w": side, "h": side, "shift": [0, 0]}] if plate_in_capture else [])
        (self.root / "captures" / "play.json").write_text(json.dumps({"schema": 1, "window": "play", "size": [2560, 1440], "step": "x1", "kit": kit, "art": [button]}))
        plate = socket_check.Socketed("plate.lilgrnbut", (23, 23), None, True, 137)
        rows, _ = centring_check.check_rings(self.root / "captures", self.root / "baked", {plate.name: plate})
        return [r for r in rows if r.part == "hardware.hud_top_ring"]

    def test_a_seated_face_is_read_between_pixels(self):
        """ARC-UI-5869: the bar's round faces are laid on their rings at the fraction, so the check does not snap their corner."""
        self._top_strip()
        capture = json.loads((self.root / "captures" / "play.json").read_text())
        for element in capture["kit"]:
            element["x"] += 0.4
        (self.root / "captures" / "play.json").write_text(json.dumps(capture))
        plate = socket_check.Socketed("plate.lilgrnbut", (23, 23), None, True, 137)
        moved, _ = centring_check.check_rings(self.root / "captures", self.root / "baked", {plate.name: plate})
        self.assertAlmostEqual(0.0, moved[0].pixels[0], delta=0.02)

    def test_the_bottom_strips_domes_are_measured_against_the_viewers_seat(self):
        """The viewer lays the four round buttons on the original's rings (ARC-UI-5939): the check holds the same shift."""
        source = (centring_check.ROOT / "src/Arcanum.Presentation/SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        shift = re.search(r"RingDiscShiftX = (-?[\d.]+), RingDiscShiftY = (-?[\d.]+);", source)
        parts = {part.name.removeprefix("plate."): part for part in socket_check.socketed()}
        for name in sorted(socket_check.BAR_BUTTONS):
            self.assertEqual((float(shift[1]), float(shift[2])), parts[name].seat, name)

    def test_a_dark_disc_plate_with_no_readable_dome_fails_instead_of_falling_back(self):
        """#4390: a plate the check cannot read a visible dome from (not in the capture, no dome in its face) is a failing row with a note, not a pass through the alpha circle or the button rectangle."""
        rows = self._top_strip()
        self.assertTrue(rows[0].passed, rows[0])                       # the readable case passes
        for label, kwargs in (("not in the capture", {"plate_in_capture": False}), ("face has no dome", {"plate_image": pngio.Image(42, 42, bytearray(42 * 42 * 4))})):
            rows = self._top_strip(**kwargs)
            self.assertFalse(rows[0].passed, label)
            self.assertIn("dome unreadable", rows[0].note, label)

    def test_a_top_ring_is_read_by_its_pocket_whatever_its_light(self):
        """ARC-UI-5869: the ring is lit from the upper left, so its opening is the circle of its alpha and no colour moves it; a ring with no pocket is unreadable."""
        ring = ring_master()
        for i in range(0, len(ring.data), 4):
            if ring.data[i + 3]:
                ring.data[i:i + 4] = bytes((60, 55, 50, 255))
        rows = self._top_strip(ring_image=ring)
        self.assertTrue(rows[0].passed, rows[0])
        for i in range(0, len(ring.data), 4):
            ring.data[i:i + 4] = bytes((60, 55, 50, 255))
        rows = self._top_strip(ring_image=ring)
        self.assertFalse(rows[0].passed)
        self.assertIn("opening unreadable", rows[0].note)

    def test_a_ring_master_that_is_missing_or_closed_fails_by_name(self):
        self.capture(1.0)
        (self.root / "baked" / "x1" / "hardware.hud_ring.png").unlink()
        self.assertIn("is not in x1", self.rows()[0][0].note)
        pngio.write(self.root / "baked" / "x1" / "hardware.hud_ring.png", pngio.Image(8, 8, bytearray(b"\xff" * 8 * 8 * 4)))
        self.assertIn("no enclosed opening", self.rows()[0][0].note)

    def test_main_prints_and_fails_a_ring_row_and_writes_it_to_the_table(self):
        self.capture(10.0, dx_units=0.06)
        table = self.root / "table.md"
        with contextlib.redirect_stdout(io.StringIO()) as out:
            code = centring_check.main([str(self.root / "captures"), "--kit", str(self.root / "baked"), "--out", str(table)])
        self.assertEqual(1, code)   # no socketed part in the capture: the run reads as unusable, or failed by the ring
        self.assertIn("hardware.hud_ring (button art 470)", out.getvalue())
        self.assertIn("# Rings over buttons", table.read_text())


class MenuRingTest(unittest.TestCase):
    """#4391: the menu strips' rings stand on the dome of the pack's frame of their button (up and left of the art's middle), not on the art's rectangle."""
    SIDE = 61 * 2.4

    def setUp(self):
        self._temp = tempfile.TemporaryDirectory()
        self.addCleanup(self._temp.cleanup)
        self.root = Path(self._temp.name)
        (self.root / "baked" / "x1").mkdir(parents=True)
        (self.root / "captures").mkdir()
        size = 80
        image = pngio.Image(size, size, bytearray(size * size * 4))
        for y in range(size):
            for x in range(size):
                if 24 <= math.hypot(x + 0.5 - 40, y + 0.5 - 40) < 32:
                    image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((200, 150, 60, 255))
        pngio.write(self.root / "baked" / "x1" / "hardware.menu_ring.png", image)

    def capture(self, art: int, dx_px: float = 0.0, on_dome: bool = True):
        dx, dy = centring_check.BUTTON_DOMES[art] if on_dome else (0.0, 0.0)
        ring_side = self.SIDE * 1.2
        button = {"label": f"art {art}", "x": 100.0, "y": 50.0, "w": self.SIDE, "h": self.SIDE}
        ring = {"label": "hardware.menu_ring", "x": 100.0 + self.SIDE / 2 + dx * 2.4 - ring_side / 2 + dx_px, "y": 50.0 + self.SIDE / 2 + dy * 2.4 - ring_side / 2, "w": ring_side, "h": ring_side}
        (self.root / "captures" / "new-character.json").write_text(json.dumps({"schema": 1, "window": "new-character", "size": [2560, 1440], "step": "x1", "kit": [ring], "art": [button]}))
        return centring_check.check_rings(self.root / "captures", self.root / "baked")[0]

    def test_a_ring_on_the_dome_passes_and_one_on_the_art_middle_fails(self):
        for art in (321, 323):
            (row,) = self.capture(art)
            self.assertEqual("dome", row.state)
            self.assertEqual("pass", row.result, row)
            self.assertAlmostEqual(0.0, row.distance, places=6)
            (row,) = self.capture(art, on_dome=False)   # the rectangle's middle: 2.6 to 3.6 units off the dome
            self.assertEqual("FAIL", row.result)
            self.assertGreater(row.distance, 2.5)

    def test_half_a_pixel_is_the_recorded_grid_exception_and_a_whole_one_fails(self):
        (row,) = self.capture(321, dx_px=0.5)
        self.assertEqual("grid", row.result)
        (row,) = self.capture(321, dx_px=1.0)
        self.assertEqual("FAIL", row.result)

    def test_the_drawn_dome_is_judged_as_laid_without_the_grid_exception(self):
        """ARC-UI-5966: with the kit's face in the capture the ring is measured against that face, and half a pixel between them is a failure."""
        side, middle = 122, (28.5 * 2, 28.05 * 2)
        face = pngio.Image(side, side, bytearray(side * side * 4))
        for y in range(side):
            for x in range(side):
                if math.hypot(x + 0.5 - middle[0], y + 0.5 - middle[1]) < 55.5:
                    face.data[(y * side + x) * 4:(y * side + x) * 4 + 4] = bytes((60, 60, 30, 255))
        for name in ("", "_hover", "_pressed"):
            pngio.write(self.root / "baked" / "x1" / f"plate.nextbut{name}.png", face)
        self.capture(321, dx_px=0.4)
        path = self.root / "captures" / "new-character.json"
        capture = json.loads(path.read_text())
        for moved, wanted in ((0.4, "pass"), (0.0, "FAIL")):      # the ring is rounded by 0.4 px: the face goes with it, or stays behind
            capture["kit"] = [capture["kit"][0], {"label": "plate.nextbut", "x": 100.0 + moved, "y": 50.0, "w": self.SIDE, "h": self.SIDE, "shift": [moved / 2.4, 0]}]
            path.write_text(json.dumps(capture))
            row = next(r for r in centring_check.check_rings(self.root / "captures", self.root / "baked")[0] if r.art == 321)
            self.assertIsNotNone(row.laid, row)
            self.assertEqual(wanted, row.result, row)
            self.assertAlmostEqual((0.4 - moved) / 2.4, row.laid[0], delta=0.02)

    def test_the_menu_ring_has_no_fallback_to_the_pocket(self):
        pngio.write(self.root / "baked" / "x1" / "hardware.menu_ring.png", pngio.Image(8, 8, bytearray(8 * 8 * 4)))
        rows = self.capture(321)
        self.assertTrue(all(row.result == "FAIL" for row in rows))
        self.assertTrue(any("opening unreadable" in row.note for row in rows))

    def test_the_domes_are_the_composers_discs(self):
        """The numbers of the check and of `SteamwovenKitTable` (the composer puts the ring on them) are one."""
        import re
        source = (Path(centring_check.__file__).resolve().parents[3] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text()
        found = {name: (float(x), float(y)) for name, x, y in re.findall(r"(MenuBackDisc|MenuNextDisc) = \((-?[\d.]+), (-?[\d.]+)\)", source)}
        self.assertEqual({"MenuBackDisc": centring_check.BUTTON_DOMES[323], "MenuNextDisc": centring_check.BUTTON_DOMES[321]}, found)


class CycleRingTest(unittest.TestCase):
    """ARC-UI-4716: the follower barter's cycle buttons have a ring each, measured to the dome of the art."""

    def test_the_cycle_ring_is_listed_with_its_two_buttons_and_their_domes(self):
        self.assertEqual((757, 758), centring_check.RINGS["hardware.cycle_ring"])
        self.assertNotIn("hardware.cycle_ring", centring_check.STRICT_RINGS)
        self.assertIn("hardware.cycle_ring", centring_check.BAND_RINGS)
        for art in (757, 758):
            dome = ring_kit.ORIGINAL_DOME[art]
            self.assertEqual(23, centring_check.BUTTON_UNITS[art])
            self.assertAlmostEqual(dome[0] - 11.5, centring_check.BUTTON_DOMES[art][0], places=6)
            self.assertAlmostEqual(dome[1] - 11.5, centring_check.BUTTON_DOMES[art][1], places=6)

    def test_a_cycle_ring_on_the_dome_passes_and_one_off_it_fails(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "captures").mkdir()
            (root / "baked" / "x1").mkdir(parents=True)
            side = 120
            ring = pngio.Image(side, side, bytearray(side * side * 4))
            for y in range(side):
                for x in range(side):
                    if 40 <= math.hypot(x + 0.5 - 60, y + 0.5 - 60) <= 56:
                        ring.data[(y * side + x) * 4:(y * side + x) * 4 + 4] = bytes((180, 130, 50, 255))
            pngio.write(root / "baked" / "x1" / "hardware.cycle_ring.png", ring)
            unit = 2.4
            for art in (757, 758):
                for off, passed in ((0.0, True), (2.0, False)):
                    button = {"label": f"art {art}", "x": 100.0, "y": 50.0, "w": 23 * unit, "h": 23 * unit}
                    dx, dy = ring_kit.ORIGINAL_DOME[art]
                    layer = {"label": "hardware.cycle_ring", "x": 100.0 + dx * unit - 15 * unit + off, "y": 50.0 + dy * unit - 15 * unit, "w": 30 * unit, "h": 30 * unit}
                    (root / "captures" / "barter.json").write_text(json.dumps({"schema": 1, "window": "barter", "size": [2560, 1440], "step": "x1", "kit": [layer], "art": [button]}))
                    rows = centring_check.check_rings(root / "captures", root / "baked", {})[0]
                    self.assertEqual([passed], [r.passed for r in rows], (art, off, rows))

    @staticmethod
    def lit_ring(side: int = 108, lit: float = 0.6, paint: tuple[float, float] = (0.0, 0.0)) -> pngio.Image:
        """A 30 unit picture with the alpha of the kit's ring (10.8 to 13.4 units, concentric). The brass is a rounded band lit from the upper left: its two rims are bright on that side and dark on the other, so the lit band looks wider. `paint` moves the brass, not the alpha (units)."""
        ring, unit, n = pngio.Image(side, side, bytearray(side * side * 4)), side / 30, 4
        for y in range(side):
            for x in range(side):
                total = alpha = 0.0
                for j in range(n):
                    for i in range(n):
                        dx, dy = (x + (i + 0.5) / n) / unit - 15, (y + (j + 0.5) / n) / unit - 15
                        if not 10.8 <= math.hypot(dx, dy) <= 13.4:
                            continue
                        alpha += 1
                        px, py = dx - paint[0], dy - paint[1]
                        r = math.hypot(px, py)
                        towards = -(px + py) / (r * math.sqrt(2))                # 1 at the upper left, -1 at the lower right
                        across = (r - 12.1) / 1.3                                # -1 at the inner edge, 1 at the outer
                        if abs(across) < 1:
                            total += 200 * math.sqrt(1 - across * across) * (1 + lit * towards * abs(across)) * (1 + 0.4 * lit * towards)
                if alpha:
                    v = min(255.0, total / alpha)
                    ring.data[(y * side + x) * 4:(y * side + x) * 4 + 4] = bytes((int(v), int(v * 0.72), int(v * 0.3), round(255 * alpha / n ** 2)))
        return ring

    @staticmethod
    def units(centre: tuple[float, float]) -> tuple[float, float]:
        return centre[0] * 30 - 15, centre[1] * 30 - 15

    def test_uneven_light_moves_the_inner_edge_but_not_the_band(self):
        ring = self.lit_ring()
        self.assertGreater(math.hypot(*self.units(centring_check.opening(ring))), 0.1)                       # the reading before: the light read as an offset
        for side in (108, 72, 54):
            self.assertLessEqual(math.hypot(*self.units(centring_check.opening(self.lit_ring(side), band=True))), centring_check.LIMIT, side)

    def test_a_brass_off_its_alpha_is_still_found_in_every_direction(self):
        for degrees in range(0, 360, 90):
            paint = 0.25 * math.cos(math.radians(degrees)), 0.25 * math.sin(math.radians(degrees))
            self.assertGreater(math.hypot(*self.units(centring_check.opening(self.lit_ring(paint=paint), band=True))), centring_check.LIMIT, degrees)

    def test_a_band_that_cannot_be_read_is_not_measured(self):
        dark = self.lit_ring()
        for i in range(0, len(dark.data), 4):
            dark.data[i:i + 3] = bytes((10, 8, 3))
        self.assertIsNone(centring_check.opening(dark, band=True))
        self.assertIsNone(centring_check.opening(pngio.Image(8, 8, bytearray(8 * 8 * 4)), band=True))


class ConstantOffsetTest(unittest.TestCase):
    """ARC-UI-5539: an offset that is the same in original units at every size is no residual of the pixel grid."""

    @staticmethod
    def rows(*offsets: tuple[float, float]) -> list:
        scale = {"2560x1440": 2.4, "1920x1080": 1.8, "1024x768": 1.28}
        return centring_check.mark_constant([centring_check.RingRow("barter-follower", "hardware.cycle_ring", 757, size, offset, (offset[0] * scale[size], offset[1] * scale[size]), None)
                                             for size, offset in zip(centring_check.SIZES, offsets)])

    def test_the_same_offset_in_units_at_every_size_fails(self):
        rows = self.rows((0.200, 0.198), (0.208, 0.181), (0.208, 0.181))
        self.assertEqual(["FAIL"] * 3, [r.result for r in rows])
        self.assertIn("the same offset at every size", rows[0].note)

    def test_an_offset_that_follows_the_grid_or_lacks_a_size_stays_grid(self):
        self.assertEqual(["grid"] * 3, [r.result for r in self.rows((0.010, 0.064), (0.175, -0.053), (0.374, 0.034))])
        self.assertEqual(["grid"] * 2, [r.result for r in self.rows((0.200, 0.198), (0.208, 0.181))])

    def test_a_ring_inside_the_limit_passes(self):
        self.assertEqual(["pass"] * 3, [r.result for r in self.rows((0.023, -0.004), (0.025, -0.004), (0.025, -0.004))])


class SheetTabPlateTest(unittest.TestCase):
    """ARC-UI-4853: the character sheet's tab plates are measured against the socket of the ring (half a unit right of the art's middle), by the dome the eye sees."""

    SIDE = 156                       # 4 px a unit
    TAB = next(p for p in socket_check.socketed() if p.name == "plate.char_tech_skills")

    def setUp(self):
        self._temp = tempfile.TemporaryDirectory()
        self.addCleanup(self._temp.cleanup)
        self.root = Path(self._temp.name)
        (self.root / "baked" / "x1").mkdir(parents=True)
        (self.root / "captures").mkdir()

    def dome_face(self, dx: float = 0.0, glow: bool = False, dome: bool = True) -> pngio.Image:
        """A round plate whose alpha is centred and whose dark dome (radius 60 px) stands `dx` px right of the middle, a brass crescent beyond it."""
        size = self.SIDE
        image = pngio.Image(size, size, bytearray(size * size * 4))
        for y in range(size):
            for x in range(size):
                r = math.hypot(x + 0.5 - size / 2, y + 0.5 - size / 2)
                if r >= 70:
                    continue
                inside = math.hypot(x + 0.5 - size / 2 - dx, y + 0.5 - size / 2) < 60 and dome
                colour = (30, 28, 12) if inside else (190, 140, 60)
                if glow and not inside and r < 66:
                    colour = (30, 28, 12)           # a hover or pressed layer that darkens the crescent on one side only
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*colour, 255))
        return image

    def run_rows(self, face: pngio.Image, kit_dx_units: float, scale: float = 2.4, window: str = "sheet-skills"):
        folder = self.root / "baked" / "x1"
        pngio.write(folder / "plate.char_tech_skills.png", face)
        empty = pngio.Image(face.w, face.h, bytearray(face.w * face.h * 4))
        for state in ("hover", "pressed"):
            pngio.write(folder / f"plate.char_tech_skills_{state}.png", empty)
        side = 39 * scale
        art = {"label": "art 35", "x": 100.0, "y": 50.0, "w": side, "h": side}
        kit = {"label": "plate.char_tech_skills", "x": 100.0 + kit_dx_units * scale, "y": 50.0, "w": side, "h": side, "shift": [0, 0]}
        (self.root / "captures" / f"{window}-2560x1440.json").write_text(json.dumps({"schema": 1, "window": window, "size": [2560, 1440], "step": "x1", "kit": [kit], "art": [art]}))
        rows, _, _ = centring_check.check(self.root / "captures", self.root / "baked")
        return {row.state: row for row in rows if row.part == self.TAB.name}

    def test_a_tabs_dome_is_read_where_the_view_lays_it_between_the_pixels(self):
        """ARC-UI-5880: the tab's view draws dome and ring together, so the dome's corner is not rounded; it was, and read up to 0.30 unit that no frame shows."""
        pngio.write(self.root / "baked" / "x1" / f"{self.TAB.name}.png", self.dome_face())
        side = 39 * 1.8
        button = {"x": 100.4, "y": 50.7, "w": side, "h": side}
        capture = {"step": "x1", "kit": [{"label": self.TAB.name, **button, "shift": [0, 0]}], "art": [{"label": "art 35", **button}]}
        centres = dict(centring_check.dome_centres(capture, self.root / "baked", self.TAB, 35, centring_check._rect(button), (1.8, 1.8)))
        self.assertAlmostEqual(100.4 + side / 2, centres["idle"][0], delta=0.05)
        self.assertAlmostEqual(50.7 + side / 2, centres["idle"][1], delta=0.05)

    def test_the_creation_editor_pages_are_required_and_their_tabs_are_measured(self):
        """ARC-UI-4995: the creation editor's four sheet pages are captured windows; a run without them names them, and a tab on its socket passes there, one on the art's middle fails."""
        pages = ["creation-skills", "creation-tech", "creation-spells", "creation-schemes"]
        self.assertLessEqual(set(pages), set(centring_check.WINDOWS))
        self.assertEqual([f"{page} 1024x768" for page in pages], [m for m in centring_check.missing_captures([f"{w} {s}" for w in centring_check.WINDOWS if w not in pages for s in centring_check.SIZES] + [f"{p} {s}" for p in pages for s in centring_check.SIZES if s != "1024x768"]) ])
        on = self.run_rows(self.dome_face(), kit_dx_units=0.5, window="creation-tech")
        self.assertEqual({"idle", "hover", "pressed"}, set(on))
        self.assertTrue(all(row.passed and row.window == "creation-tech" for row in on.values()), on)
        off = self.run_rows(self.dome_face(), kit_dx_units=0.0, window="creation-tech")
        self.assertTrue(all(not row.passed for row in off.values()), off)

    def test_the_socket_shift_is_the_sheet_tab_kits(self):
        from tools.steamwoven_ui.sheet import sheet_tab_kit
        self.assertEqual(centring_check.TAB_SOCKET_SHIFT, sheet_tab_kit.socket_offset())
        self.assertLessEqual(centring_check.TAB_PLATES, centring_check.DARK_DISC_PLATES)

    def test_a_dome_on_the_socket_passes_in_every_state_and_one_on_the_art_middle_fails(self):
        on = self.run_rows(self.dome_face(), kit_dx_units=0.5)
        self.assertEqual({"idle", "hover", "pressed"}, set(on))
        for row in on.values():
            self.assertTrue(row.passed, row)
            self.assertLess(row.distance, 0.05)
        for row in self.run_rows(self.dome_face(), kit_dx_units=0.0).values():
            self.assertFalse(row.passed)
            self.assertAlmostEqual(0.5, row.distance, delta=0.05)

    def test_the_dome_the_eye_sees_is_measured_not_the_alpha_circle(self):
        """The alpha is centred; a dome 2 px (0.5 unit) right of it is the offset."""
        for row in self.run_rows(self.dome_face(dx=2.0), kit_dx_units=0.5).values():
            self.assertAlmostEqual(0.5, row.offset[0], delta=0.1)
            self.assertFalse(row.passed)

    def test_a_face_with_no_dome_fails_with_a_note(self):
        for row in self.run_rows(self.dome_face(dome=False), kit_dx_units=0.5).values():
            self.assertFalse(row.passed)
            self.assertIn("dome unreadable", row.note)


class SheetTabRingTest(unittest.TestCase):
    """ARC-UI-4488: the sheet tabs' ring is read by the half rise of each ray's brightness (its lower right brass is dark), no fallback to the pocket."""

    def ring(self, dark_side: bool = True, shadow_offset: float = 0.0) -> pngio.Image:
        size = 120
        image = pngio.Image(size, size, bytearray(size * size * 4))
        for y in range(size):
            for x in range(size):
                px, py = x + 0.5 - 60, y + 0.5 - 60
                r = math.hypot(px, py)
                # the opaque ring from 30 px: a dark shadow 6 px wide (0.7 px wider at the lower right), then the brass to 44 px; the brass is lit from the upper left
                inner = 30 + shadow_offset * (px + py) / 85
                if inner <= r < 44:
                    lit = 1.0 if not dark_side else 0.45 + 0.55 * (1 - (px + py) / 170)
                    value = 12 if r < inner + 6 else int(200 * lit)
                    image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((value, int(value * 0.75), int(value * 0.4), 255))
        return image

    def test_the_fit_finds_the_edge_of_the_brass_where_a_fixed_colour_fails(self):
        image = self.ring()
        fit = centring_check.relative_inner_fit(image, (58.0, 61.0))
        self.assertIsNotNone(fit)
        self.assertAlmostEqual(60.0, fit[0], delta=0.3)
        self.assertAlmostEqual(60.0, fit[1], delta=0.3)
        self.assertAlmostEqual(36.0, fit[2], delta=1.0)

    def test_the_opening_of_a_ring_with_no_band_is_none_and_the_sheet_ring_is_listed(self):
        self.assertIsNone(centring_check.relative_inner_fit(pngio.Image(40, 40, bytearray(40 * 40 * 4)), (20, 20)))
        self.assertEqual((34, 35, 36), centring_check.RINGS["hardware.sheet_tab_ring"])
        self.assertIn("hardware.sheet_tab_ring", centring_check.RELATIVE_RINGS)
        self.assertEqual({34: 39, 35: 39, 36: 39}, {art: centring_check.BUTTON_UNITS[art] for art in (34, 35, 36)})
        self.assertEqual({}, centring_check.UNWIRED)


if __name__ == "__main__":
    unittest.main()
