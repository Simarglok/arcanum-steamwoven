"""ARC-DEV-4214: the centring and edge check of the socketed parts, on synthetic parts only."""
from __future__ import annotations

import contextlib
import io
import math
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.menus import big_button_kit
from tools.steamwoven_ui.kit import kit_check, kit_install
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.controls import ring_kit
from tools.steamwoven_ui.sheet import school_kit
from tools.steamwoven_ui.checks import socket_check

BODY = (120, 120, 120)
CIRCLE = school_kit.Circle(24, 24, 12.0, 12.0, 10.0, 0.4)
PART = socket_check.Socketed("plate.synthetic", (24, 24), CIRCLE, False)
SIZE = 96  # 4 px per unit


def disc(shift: float = 0.0, edge: tuple[int, int, int] = BODY, circle: school_kit.Circle = CIRCLE, size: int = SIZE) -> pngio.Image:
    """A grey disc of `circle` moved right by `shift` units, its partly transparent pixels in the colour `edge`."""
    moved = school_kit.Circle(circle.width, circle.height, circle.cx + shift, circle.cy, circle.radius, circle.trim)
    image = pngio.Image.blank(size, size)
    for y in range(size):
        for x in range(size):
            alpha = round(255 * school_kit.coverage(moved, (size, size), x + 0.5, y + 0.5))
            colour = edge if alpha < socket_check.SOLID else BODY
            image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*colour, alpha))
    return image


def checks(image: pngio.Image, part: socket_check.Socketed = PART, **kwargs) -> list[str]:
    return [f.check for f in socket_check.check_face(part, "idle", image, **kwargs)]


class FaceTests(unittest.TestCase):
    def test_a_centred_disc_with_a_clean_edge_passes(self) -> None:
        self.assertEqual(checks(disc()), [])

    def test_a_disc_off_by_006_units_fails_and_004_passes(self) -> None:
        found = socket_check.check_face(PART, "idle", disc(0.06))
        self.assertEqual([f.check for f in found], ["centre"])
        self.assertAlmostEqual(found[0].value, 0.06, delta=0.005)
        self.assertEqual(checks(disc(0.04)), [])

    def test_a_disc_the_frame_clips_is_judged_as_clipped(self) -> None:
        clipped = school_kit.Circle(24, 24, 12.0, 10.0, 11.0, 0.4)
        part = socket_check.Socketed("plate.synthetic", (24, 24), clipped, False)
        self.assertEqual(checks(disc(circle=clipped), part), [])

    def test_a_light_and_a_dark_fringe_fail(self) -> None:
        self.assertEqual(checks(disc(edge=(240, 240, 240))), ["light fringe"])
        self.assertEqual(checks(disc(edge=(0, 0, 0))), ["dark fringe"])

    def test_an_edge_between_the_part_and_a_given_ground_is_no_fringe(self) -> None:
        self.assertEqual(checks(disc(edge=(240, 240, 240)), ground=(250, 250, 250)), [])
        self.assertEqual(checks(disc(edge=(0, 0, 0)), ground=(0, 0, 0)), [])
        self.assertEqual(checks(disc(edge=(240, 240, 240)), ground=(0, 0, 0)), ["light fringe"])

    def test_the_worst_place_is_on_the_fringe(self) -> None:
        image = disc()
        for y in range(SIZE // 2):  # the upper half of the edge only
            for x in range(SIZE):
                i = (y * SIZE + x) * 4
                if 0 < image.data[i + 3] < socket_check.SOLID:
                    image.data[i:i + 3] = bytes((250, 250, 250))
        found = socket_check.check_face(PART, "hover", image)
        self.assertEqual([f.check for f in found], ["light fringe"])
        self.assertRegex(found[0].line(), r"^plate\.synthetic \(hover\): light fringe of [0-9.]+ luma on the alpha edge at \d+,(\d|[1-4]\d) px")


class SourceTests(unittest.TestCase):
    def test_every_round_art_of_the_viewer_and_the_tools_is_socketed(self) -> None:
        parts = {p.name: p for p in socket_check.socketed()}
        circles = school_kit.circles()
        own = socket_check.PAINTED_SOCKETS                # ARC-UI-5993: judged by the ring the window's picture has there, not by the viewer's circle
        self.assertEqual({p.circle for p in parts.values() if p.circle in circles.values()}, {circle for art, circle in circles.items() if art not in own and art not in (813, 808)})      # ARC-UI-5863: the Travel face is cut smaller; 808 has its own rule
        self.assertEqual({p.art: p.circle for p in parts.values() if p.art in own}, own)
        self.assertEqual([p.name for p in parts.values() if p.art == 813], ["plate.maptravelbut"])
        self.assertEqual(parts["plate.s_air"].circle, circles[38])
        self.assertIsNotNone(parts["plate.char_plus"].circle)  # ring_kit's own: the viewer's table has none
        self.assertTrue(parts["plate.combat_button"].overlay)
        self.assertIsNone(parts["plate.lilgrnbut"].circle)
        self.assertIsNone(parts["hardware.lens_ring"].circle)  # ARC-UI-2928: the lens rings stand by the middle of their frame
        self.assertAlmostEqual(parts["hardware.lens_ring_filled"].units[0], 378 / 3.6)

    def test_the_map_and_strip_buttons_are_socketed_on_their_circles(self) -> None:
        # ARC-UI-5204: arts 813, 139 and 563 are in the viewer's round-part table; big_button_kit names them, cut on the circles it measured.
        parts = {p.name: p for p in socket_check.socketed()}
        circles = school_kit.circles()
        for name, art, units in (("plate.maptravelbut", 813, (57, 57)), ("plate.navbutton", 139, (45, 45)), ("plate.magickweapon_butt", 563, (35, 36))):
            circle, table = parts[name].circle, circles[art]
            self.assertEqual((circle.cx, circle.cy), (table.cx, table.cy))
            self.assertAlmostEqual(circle.cut, 27.2 if art == 813 else table.cut)      # ARC-UI-5863: the Travel face is cut inside the viewer's circle
            self.assertEqual((parts[name].art, parts[name].units, parts[name].overlay), (art, units, False))

    def test_the_uncut_parts_are_socketed(self) -> None:
        """ARC-DEV-5668: the rows with flags and those whose art is a constant were left out without an error."""
        parts, circles = {p.name: p for p in socket_check.socketed()}, school_kit.circles()
        for name, art in (("plate.skiladdbut", 624), ("plate.skilminusbut", 625), ("plate.sldrbutt_l_arrow", 667), ("plate.sldrbutt_r_arrow", 668)):
            self.assertEqual((parts[name].art, parts[name].units, parts[name].circle, parts[name].overlay), (art, (29, 30), circles[art], True))
        for name, art in (("plate.bgrn_but", 6), ("plate.combinebutt", 357)):
            self.assertEqual((parts[name].art, parts[name].circle, parts[name].overlay), (art, circles[art], False))
        self.assertEqual((parts["plate.takeallbutt"].art, parts["plate.takeallbutt"].circle), (808, big_button_kit.TAKE_ALL))
        self.assertEqual({p.art for p in parts.values()} & set(circles), set(circles))

    def test_the_menu_strip_buttons_are_socketed_on_the_originals_face_circle(self) -> None:
        # ARC-UI-5203: arts 321 and 323 are in the viewer's round-part table; big_button_kit names them, cut on the original's face circle (28.50, 28.05 of 61 units).
        parts = {p.name: p for p in socket_check.socketed()}
        circles = school_kit.circles()
        for name, art in (("plate.nextbut", 321), ("plate.backbut", 323)):
            self.assertEqual(parts[name].circle, circles[art])
            self.assertEqual((parts[name].art, parts[name].units, parts[name].overlay), (art, (61, 61), False))
            self.assertAlmostEqual(circles[art].cx - 30.5, -2.0)
            self.assertAlmostEqual(circles[art].cy - 30.5, -2.45)

    def test_every_socketed_part_is_in_the_manifest(self) -> None:
        ids = {p["id"] for p in kit_check.load_manifest()["parts"]}
        self.assertEqual([p.name for p in socket_check.socketed() if p.name not in ids], [])


class FolderTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.part = next(p for p in socket_check.socketed() if p.name == "plate.mmb_note")

    def write(self, name: str, shift: float = 0.0) -> None:
        pngio.write(self.folder / f"{name}.png", disc(shift, circle=self.part.circle, size=92))

    def run_main(self, module, argv: list[str]) -> tuple[int, str]:
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = module.main(argv)
        return code, out.getvalue()

    def test_the_lens_ring_is_judged_without_its_shadow(self) -> None:
        """ARC-UI-4388: the lens ring part holds its translucent shadow down and right of the band; the face judged is the ring's inner half."""
        from tools.steamwoven_ui.controls import hardware_kit
        material = {"grain": [[0.0] * hardware_kit.BRASS_ROWS for _ in range(1300)], "tone": [99.0, 77.0, 43.0], "sha256": {}}
        ring = hardware_kit.render_ring(44.5, material, hardware_kit.LENS_WHOLE)
        shadowed = hardware_kit.with_shadow(ring, 44.5)
        part = next(p for p in socket_check.socketed() if p.name == "hardware.lens_ring")
        self.assertGreater(math.hypot(*socket_check.centre_offset(part, shadowed)), 0.5)          # the shadow alone pulls the alpha centre off by units
        pngio.write(self.folder / "hardware.lens_ring.png", shadowed)
        report = socket_check.check_folder(self.folder, {"hardware.lens_ring"})
        self.assertEqual((report.parts, report.faces, report.findings), (1, 1, []))
        face = socket_check.ring_face(shadowed)
        self.assertLess(math.hypot(*socket_check.centre_offset(part, face)), 0.02)

    def test_a_layered_button_is_judged_by_its_plate(self) -> None:
        """ARC-DEV-5668: the plate of the skills page's plus, whose hover and pressed parts are layers, on its circle and off it."""
        circle = next(p for p in socket_check.socketed() if p.name == "plate.skiladdbut").circle
        glow = school_kit.Circle(29, 30, 18.0, 14.5, 4.0, 0.0)
        for shift, wrong in ((0.0, []), (0.2, ["idle", "hover"])):
            pngio.write(self.folder / "plate.skiladdbut.png", disc(shift, circle=circle, size=96))
            pngio.write(self.folder / "plate.skiladdbut_hover.png", disc(circle=glow, size=96))
            self.assertEqual([f.state for f in socket_check.check_folder(self.folder).findings if f.check == "centre"], wrong)

    def test_the_take_all_button_is_judged_without_its_baked_shadow(self) -> None:
        """ARC-DEV-5668: art 808 by its opaque body, on the circle of the original's ring; the shadow alone would pull the middle off by more than a unit."""
        def button(shift: float) -> pngio.Image:
            body, dark = disc(shift, circle=big_button_kit.TAKE_ALL, size=150), disc(shift + 3.0, circle=big_button_kit.TAKE_ALL, size=150)
            for i in range(0, len(dark.data), 4):
                dark.data[i:i + 4] = bytes((0, 0, 0, round(dark.data[i + 3] * 0.8)))
            ring_kit.over(dark, body)
            return dark
        part = next(p for p in socket_check.socketed() if p.name == "plate.takeallbutt")
        self.assertGreater(math.hypot(*socket_check.centre_offset(part, button(0.0))), 0.2)
        for shift, wrong in ((0.0, []), (0.1, [("idle", "centre")])):
            pngio.write(self.folder / "plate.takeallbutt.png", button(shift))
            self.assertEqual([(f.state, f.check) for f in socket_check.check_folder(self.folder).findings], wrong)

    def test_a_state_shifted_alone_fails_by_its_name(self) -> None:
        self.write("plate.mmb_note")
        self.write("plate.mmb_note_pressed", 0.2)
        report = socket_check.check_folder(self.folder)
        self.assertEqual([(f.part, f.state, f.check) for f in report.findings], [("plate.mmb_note", "pressed", "centre")])
        self.assertEqual((report.parts, report.faces), (1, 2))

    def test_an_overlay_is_judged_over_its_plate(self) -> None:
        plate = next(p for p in socket_check.socketed() if p.name == "plate.combat_button")
        circle = school_kit.Circle(39, 39, 19.5, 19.5, 18.0, 0.4)
        pngio.write(self.folder / f"{plate.name}.png", disc(circle=circle, size=138))
        small = school_kit.Circle(39, 39, 25.0, 19.5, 6.0, 0.4)  # a symbol's glow well inside the plate, off the middle
        pngio.write(self.folder / f"{plate.name}_hover.png", disc(circle=small, size=138))
        self.assertEqual(socket_check.check_folder(self.folder).findings, [])
        pngio.write(self.folder / f"{plate.name}_pressed.png", disc(circle=circle, size=96))
        self.assertEqual([(f.state, f.check) for f in socket_check.check_folder(self.folder).findings], [("pressed", "input")])

    def test_the_ball_is_judged_on_its_ring(self) -> None:
        """ARC-UI-5930: the ball's edge in the ring's own light colour is no fringe; the same edge without the ring, on a darker ring or on the ring's translucent shadow, or lighter than the ring, is one."""
        circle, lit, name = school_kit.Circle(84 / 3.6, 84 / 3.6, 42 / 3.6, 42 / 3.6, 11.5, 0.0), (200, 200, 200), "plate.lilgrnbut"

        def found(edge: tuple[int, int, int], ring: tuple[int, int, int, int] | None) -> list[tuple[str, str]]:
            pngio.write(self.folder / f"{name}.png", disc(circle=circle, size=84))
            pngio.write(self.folder / f"{name}_pressed.png", disc(edge=edge, circle=circle, size=84))
            path = self.folder / f"{socket_check.BALL_RING}.png"
            path.unlink(missing_ok=True)
            if ring is not None:
                pngio.write(path, pngio.Image(108, 108, bytearray(bytes(ring) * (108 * 108))))
            return [(f.state, f.check) for f in socket_check.check_folder(self.folder, {name}).findings]

        fringe = [("pressed", "light fringe")]
        self.assertEqual(found(lit, (*lit, 255)), [])
        self.assertEqual(found(lit, None), fringe)
        self.assertEqual(found(lit, (*BODY, 255)), fringe)
        self.assertEqual(found(lit, (*lit, 128)), fringe)
        self.assertEqual(found((250, 250, 250), (150, 150, 150, 255)), fringe)

    def test_the_ground_under_a_face_is_read_middle_on_middle(self) -> None:
        ring = pngio.Image(108, 108, bytearray(bytes((*BODY, 255)) * (108 * 108)))
        for y in range(54):  # the ring's upper half is light, so only the upper half of a light edge is its colour
            ring.data[y * 108 * 4:(y + 1) * 108 * 4] = bytes((200, 200, 200, 255)) * 108
        circle = school_kit.Circle(24, 24, 12.0, 12.0, 11.5, 0.0)
        light, _ = socket_check.worst_fringe(disc(edge=(200, 200, 200), circle=circle, size=84), under=ring)
        self.assertGreater(light[0], socket_check.LIGHT_LIMIT)
        self.assertGreaterEqual(light[2], 42)

    def test_kit_check_fails_with_the_id_the_state_and_the_number(self) -> None:
        self.write("plate.mmb_note")
        self.write("plate.mmb_note_pressed", 0.2)
        code, out = self.run_main(kit_check, ["--masters", str(self.folder)])
        self.assertEqual(code, 1)
        self.assertRegex(out, r"plate\.mmb_note \(pressed\): centre 0\.(19|20)\d units off the socket")
        self.assertIn("KIT CHECK FAIL: 1 centring or edge finding(s) on 1 socketed part(s)", out)
        (self.folder / "plate.mmb_note_pressed.png").unlink()
        code, out = self.run_main(kit_check, ["--masters", str(self.folder)])
        self.assertEqual(code, 0, out)
        self.assertIn("1 socketed parts (1 faces) centred with clean edges", out)

    def test_the_install_warns_and_passes(self) -> None:
        self.write("plate.mmb_note", 0.2)
        note, lines = kit_install.socket_warnings(self.folder, {"plate.mmb_note"})
        self.assertIn("1 socketed part(s) fail", note)
        self.assertTrue(lines[0].startswith("WARN plate.mmb_note (idle): centre "), lines)
        self.assertEqual(kit_install.socket_warnings(self.folder, set()), ("", []))
        with mock.patch.object(socket_check, "check_folder", side_effect=school_kit.SchoolError("no table")):
            note, lines = kit_install.socket_warnings(self.folder, {"plate.mmb_note"})
        self.assertEqual((note, lines), ("; centring and edges not checked (warned above)", ["WARN centring and edges not checked: no table"]))

    def test_the_tool_exits_by_the_result(self) -> None:
        self.assertEqual(self.run_main(socket_check, ["--masters", str(self.folder)])[0], 2)  # nothing to look at
        self.write("plate.mmb_note")
        self.assertEqual(self.run_main(socket_check, ["--masters", str(self.folder), "--all"])[0], 0)
        self.write("plate.mmb_note", 0.2)
        self.assertEqual(self.run_main(socket_check, ["--masters", str(self.folder), "--only", "mmb_note"])[0], 1)
        self.assertEqual(self.run_main(socket_check, ["--masters", str(self.folder), "--only", "nothing"])[0], 2)
        self.assertEqual(self.run_main(socket_check, ["--masters", str(self.folder), "--ground", "1,2"])[0], 2)


class DomePlateTests(unittest.TestCase):
    def test_the_sheet_tab_plates_are_judged_by_their_visible_dome_not_their_alpha(self) -> None:
        """ARC-UI-4944 (option A): a tab plate whose dome stands on the canvas' middle passes with its alpha circle off the middle; one whose alpha is centred and whose dome is off fails."""
        from tools.steamwoven_ui.sheet.test_sheet_tab_kit import plate
        from tools.steamwoven_ui.sheet import sheet_tab_kit

        def folder_of(image: pngio.Image) -> Path:
            root = Path(self.enterContext(tempfile.TemporaryDirectory()))
            for name in sheet_tab_kit.NAMES:
                pngio.write(root / f"plate.{name}.png", image)
            return root

        centred_alpha = sheet_tab_kit.clip_circle(plate(offset=0.8, size=70), 34.6)
        ids = {f"plate.{n}" for n in sheet_tab_kit.NAMES}
        before = [f.value for f in socket_check.check_folder(folder_of(centred_alpha), ids).findings if f.check == "centre"]
        from tools.steamwoven_ui.controls import round_kit
        dx = sheet_tab_kit.dome_offset(centred_alpha)
        moved = round_kit.translated(centred_alpha, -dx[0], -dx[1])
        after = [f.value for f in socket_check.check_folder(folder_of(moved), ids).findings if f.check == "centre"]
        self.assertEqual(3, len(before))     # three plates, the idle face each
        self.assertLess(max(after, default=0.0), 0.5 * max(before))


if __name__ == "__main__":
    unittest.main()
