"""ARC-UI-3474: the fixtures of the inventory family and the schematic window cut from the player's HD pack (synthetic pictures only, no game pixel)."""
from __future__ import annotations

import re
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.kit import build_kit, fixtures
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.inventory import window_parts

VIEWER = Path(__file__).resolve().parents[2] / "terrain-viewer"
CLIENT = Path(__file__).resolve().parents[3] / "src" / "Arcanum.Godot"
STAND_INS = CLIENT / "Hd/AreaKitStandIns.cs"


class WindowPartTests(unittest.TestCase):
    def test_self_test_passes(self) -> None:
        self.assertEqual(window_parts.self_test(), 0)

    def test_every_part_is_a_cut_fixture_of_the_table_with_the_same_size_and_is_not_drawn(self) -> None:
        manifest = {p["id"]: p for p in build_kit.json.loads(build_kit.MANIFEST.read_text())["parts"]}
        for part in window_parts.PARTS:
            fixture = fixtures.BY_ID[part.ident]
            self.assertTrue(fixture.cut, part.ident)
            self.assertEqual((fixture.width, fixture.height), (part.width, part.height), part.ident)
            row = manifest[part.ident]
            self.assertEqual((row["size"], row["size_basis"]), ([fixtures.snap(part.width), fixtures.snap(part.height)], "placed"), part.ident)
            self.assertIn("window_parts.py", row["note"])
            with self.assertRaises(KeyError):
                fixtures.draw(part.ident)

    def test_a_build_into_the_shared_masters_leaves_the_assemble_bar_alone(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            shared, own = Path(folder) / "masters", Path(folder) / "own"
            with mock.patch.object(window_parts, "read_frame"), mock.patch.object(window_parts, "build_part", return_value=pngio.Image(1, 1, bytearray(4))), \
                    mock.patch.object(window_parts.fixtures, "default_out", return_value=shared):
                self.assertNotIn(window_parts.MOVED, window_parts.build(Path("pack"), shared))
                self.assertFalse((shared / f"{window_parts.MOVED}.png").exists())
                self.assertIn(window_parts.MOVED, window_parts.build(Path("pack"), own))

    def test_a_moved_right_rim_leaves_the_rest_in_place(self) -> None:
        # ARC-UI-5483: dark ground, a 6 px rim at 540, a shadow fading to the box edge at 560
        row = [10.0] * 540 + [200.0] * 6 + [50.0 - 3 * i for i in range(14)]
        (moved,) = window_parts.move_right([row], 530, 548, 3)
        self.assertEqual(len(moved), len(row))
        self.assertEqual(moved[:543], [10.0] * 543)
        self.assertEqual(moved[543:549], [200.0] * 6)
        self.assertLess(moved[-1], 14)  # the shadow still fades out at the edge
        self.assertEqual(moved[549:], sorted(moved[549:], reverse=True))
        ramp = [float(i) for i in range(560)]
        self.assertEqual(window_parts.move_right([ramp], 530, 548, 3)[0][:130], ramp[:130])
        with self.assertRaises(ValueError):
            window_parts.move_right([row], 530, 548, 12)

    def test_only_the_quote_field_s_right_rim_is_moved(self) -> None:
        moved = {part.ident: part.right for part in window_parts.PARTS if part.right}
        self.assertEqual(moved, {"fixture.quote_field": (1296, 1396, 2.64)})
        part = window_parts.BY_ID["fixture.quote_field"]
        start, end, shift = part.right
        self.assertTrue(start < part.rect[2] < end and end + shift < (part.x + part.width) * window_parts.HD)

    def test_the_table_s_notes_name_the_place_of_each_part(self) -> None:
        for part in window_parts.PARTS:
            x, y = part.place
            if part.ident == "fixture.count_pit":  # five of them, 23 units apart
                pattern = rf"at {x}, {y} \+ 23 k"
            elif part.ident == "fixture.pack_pit":
                pattern = rf"at {x}, {y}\b"
            else:
                pattern = rf"(at|and) {x}, {y}\b"
            self.assertRegex(fixtures.BY_ID[part.ident].note, pattern, part.ident)

    def test_the_viewer_draws_each_part_at_the_corner_of_its_cut(self) -> None:
        source = STAND_INS.read_text(encoding="utf-8")
        for part in window_parts.PARTS:
            x, y = part.place
            if part.ident == "fixture.count_pit":  # five of them, 23 units apart: the viewer's y is 71 + 23 k
                self.assertIn(f'"fixture.count_pit", {x}, y - {71 - y},', source)
                continue
            if part.ident in ("fixture.holder_frame_loot", "fixture.panel_divider_shade"):  # ARC-UI-4613, ARC-UI-4632: drawn within a unit of its cut, moved by the offsets measured on the original
                (drawn,) = re.findall(rf'"{part.ident}", ([\d.]+)f, ([\d.]+)f', source)
                self.assertTrue(abs(float(drawn[0]) - x) < 1 and abs(float(drawn[1]) - y) < 1, drawn)
                continue
            if part.ident == "fixture.holder_dot_loot":  # ARC-UI-4613: drawn six times; one of the places (the dot the part was cut from) is within 1.5 units of the cut
                (table,) = re.findall(r"HolderDotCorners = \[(.*)\];", source)
                corners = [(float(a), float(b)) for a, b in re.findall(r"\(([\d.]+)f, ([\d.]+)f\)", table)]
                self.assertEqual(len(corners), 6)
                self.assertTrue(any(abs(a - x) < 1.5 and abs(b - y) < 1.5 for a, b in corners), corners)
                self.assertIn(f'foreach (var (dx, dy) in HolderDotCorners) AreaKitFixtures.Draw(canvas, scale, "{part.ident}"', source)
                continue
            if part.ident in ("fixture.doll_pit", "fixture.weapon_frame", "fixture.shield_frame"):  # ARC-UI-5443: drawn within a quarter unit of its cut, at the row measured on the original
                name = "DollFrameY" if part.ident == "fixture.doll_pit" else "DollCornerY"
                self.assertEqual(re.findall(rf'"{part.ident}", (\d+), SteamwovenKitTable\.(\w+)', source), [(str(x), name)], part.ident)
                composer = (VIEWER.parents[1] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text(encoding="utf-8")
                (row,) = re.findall(rf"\b{name} = ([\d.]+)f", composer)
                self.assertLess(abs(float(row) - y), 0.25, part.ident)
                continue
            found = re.findall(rf'"{re.escape(part.ident)}", (\d+), (\d+)', source)
            if part.ident == "fixture.schem_page":  # ARC-UI-4230: not drawn any more; the unruled sheet and its ruling are laid at its corner instead
                self.assertEqual(found, [])
                composer = (VIEWER.parents[1] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text(encoding="utf-8")
                view = (CLIENT / "Technology/AreaSchematicWindowView.cs").read_text(encoding="utf-8")
                self.assertIn(f"SchematicSheetAt {{ get; }} = ({x}, {y});", composer)
                self.assertIn("var (x, y) = SteamwovenKitTable.SchematicSheetAt;", view)
                for layer in ("SchematicPaper", "SchematicGrid"):
                    self.assertIn(f"AreaKitFixtures.Layer(SteamwovenKitTable.{layer})", view)
                self.assertIn("var rect = new Rect2(x, y, width, height);", view)  # both layers lie in one box, at the corner itself
                self.assertIn("paper.Add(new(sheet.Part, sheet.Texture, rect));", view)
                self.assertIn("ruling.Add(new(grid.Part, grid.Texture, rect));", view)
                continue
            self.assertEqual(found, [(str(x), str(y))], part.ident)

    def test_the_divider_shade_is_an_even_black_of_the_measured_darkening(self) -> None:  # ARC-UI-4632
        master = window_parts.draw_rule(window_parts.BY_ID["fixture.panel_divider_shade"])
        self.assertEqual((master.w, master.h), (6, 1440))
        self.assertEqual({bytes(master.data[i:i + 4]) for i in range(0, len(master.data), 4)}, {bytes((0, 0, 0, round(255 * window_parts.SHADE_ALPHA)))})

    def test_a_frame_of_another_size_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "interface" / window_parts.FRAMES[223][0]
            path.parent.mkdir(parents=True)
            pngio.write(path, pngio.Image.blank(8, 8, (0, 0, 0, 255)))
            with self.assertRaises(ValueError):
                window_parts.read_frame(Path(folder), 223)

    def test_a_see_through_pixel_becomes_black(self) -> None:
        frame = pngio.Image.blank(2, 1, (200, 100, 50, 255))
        frame.data[4:8] = bytes((200, 100, 50, 0))
        flat = window_parts.flatten(frame)
        self.assertEqual((flat.pixel(0, 0), flat.pixel(1, 0)), ((200, 100, 50, 255), (0, 0, 0, 255)))

    def test_an_unknown_part_is_refused(self) -> None:
        self.assertEqual(window_parts.main(["build", "--pack", "nowhere", "--only", "fixture.nothing"]), 2)


if __name__ == "__main__":
    unittest.main()
