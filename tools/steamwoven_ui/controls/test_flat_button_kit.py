"""ARC-UI-3311: tests of the Fate / End Turn / choose-scroll kit tool (tools/steamwoven_ui/controls/flat_button_kit.py) on synthetic frames (no art)."""
from __future__ import annotations

import contextlib
import dataclasses
import io
import json
import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui.controls import flat_button_kit as fk
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.sheet import school_kit


def solid(w: int, h: int, colour: tuple[int, int, int], alpha: int = 255) -> pngio.Image:
    return pngio.Image(w, h, bytearray((*colour, alpha) * (w * h)))


def put(image: pngio.Image, x: int, y: int, colour: tuple[int, int, int, int]) -> None:
    image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4] = bytes(colour)


def at(image: pngio.Image, x: int, y: int) -> tuple[int, ...]:
    return tuple(image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4])


def tree(folder: str, buttons) -> Path:
    """`<folder>/local/steamwoven-ui` with a synthetic pack (4x frames) and original frames; returns that folder."""
    root = Path(folder) / "local" / "steamwoven-ui"
    pack = root.parent / school_kit.PACK_DIR
    (pack / "interface").mkdir(parents=True)
    rows = ["screen\tkind\tart\tframe\tpath\tlegacy_w\tlegacy_h\thd_w\thd_h\tslice\talpha\treview\tsha12"]
    for b in buttons:
        w, h = b.size
        for number in b.frames.values():
            frame = solid(w * 4, h * 4, (60 + 20 * number, 80, 20))
            for y in range(h * 4):                      # a bright bar across the middle: the picture to register
                for x in range(w * 4):
                    if abs(y - h * 2) < 6:
                        put(frame, x, y, (200, 180, 90, 255))
            pngio.write(pack / "interface" / f"{b.name}-f{number:03d}.png", frame)
            original = solid(w, h, (60 + 20 * number, 80, 20))
            for x in range(w):
                put(original, x, h // 2, (200, 180, 90, 255))
            (root / "census" / "frames" / b.folder).mkdir(parents=True, exist_ok=True)
            pngio.write(root / "census" / "frames" / b.folder / f"f{number}.png", original)
            rows.append(f"x\tbuttons\t{b.name}\t{number}\tinterface/{b.name}-f{number:03d}.png\t1\t1\t4\t4\ts\t\tunreviewed\tabc123def456")
    (pack / "index.tsv").write_text("\n".join(rows) + "\n", encoding="utf-8")
    (root / "masters").mkdir(parents=True, exist_ok=True)
    return root


class TableTests(unittest.TestCase):
    def test_the_five_arts_are_the_issues(self):
        self.assertEqual(sorted(b.art for b in fk.BUTTONS), [293, 297, 320, 324, 325])

    def test_parts_per_frame_with_an_empty_glyph_only_on_the_buttons(self):
        by = {b.name: b for b in fk.BUTTONS}
        self.assertEqual(fk.part_ids(by["fatebut"]), ["plate.fatebut", "glyph.fatebut", "plate.fatebut_pressed"])
        self.assertEqual(fk.part_ids(by["endturn_but"]), ["plate.endturn_but", "glyph.endturn_but", "plate.endturn_but_pressed", "plate.endturn_but_hover"])
        self.assertEqual(fk.part_ids(by["choosback"]), ["plate.choosback"])
        self.assertEqual(len(fk.coverage()), 10)

    def test_every_part_is_a_master_row_of_the_manifest_with_the_tools_provenance(self):
        rows = {p["id"]: p for p in json.loads((Path(fk.__file__).parents[1] / "kit.json").read_text(encoding="utf-8"))["parts"]}
        for ident in fk.coverage():
            self.assertIn(ident, rows)
            self.assertEqual(rows[ident]["status"], "master", ident)
            self.assertEqual(rows[ident]["provenance"], fk.provenance_of(ident), ident)
            self.assertEqual(rows[ident]["note"], fk.note_of(ident), ident)

    def test_the_masters_sizes_are_the_idle_rows(self):
        rows = {p["id"]: p for p in json.loads((Path(fk.__file__).parents[1] / "kit.json").read_text(encoding="utf-8"))["parts"]}
        for b in fk.BUTTONS:
            self.assertEqual(tuple(rows[fk.ident_of(b, "idle")]["size"]), b.master, b.name)
            self.assertAlmostEqual(b.master[0] / b.size[0], 3.6, delta=0.15, msg=b.name)
            self.assertAlmostEqual(b.master[1] / b.size[1], 3.6, delta=0.15, msg=b.name)


class PillTests(unittest.TestCase):
    pill = next(b for b in fk.BUTTONS if b.pill)

    def test_the_corners_are_cut_and_the_middle_is_whole(self):
        b = self.pill
        self.assertFalse(fk.inside(b, 0.2, 0.2))
        self.assertFalse(fk.inside(b, b.size[0] - 0.2, 0.2))
        self.assertFalse(fk.inside(b, 0.2, b.size[1] - 0.2))
        self.assertTrue(fk.inside(b, 15.5, 7.5))
        self.assertTrue(fk.inside(b, 0.3, 7.5))
        self.assertTrue(fk.inside(b, 30.7, 7.5))
        self.assertFalse(fk.inside(b, -0.1, 7.5))

    def test_the_corner_radii_are_each_corners_own(self):
        b = dataclasses.replace(self.pill, pill=(2.0, 9.0, 2.0, 9.0))
        self.assertTrue(fk.inside(b, 1.0, 1.0))            # the small left top corner reaches into its square
        self.assertFalse(fk.inside(b, 30.0, 1.0))          # the large right top corner does not
        self.assertFalse(fk.inside(b, 30.0, 14.0))

    def test_the_inset_shape_lies_inside_the_shape(self):
        b = self.pill
        for i in range(64):
            for j in range(32):
                x, y = (i + 0.5) / 2.0, (j + 0.5) / 2.1
                if fk.inside(b, x, y, fk.INSET):
                    self.assertTrue(fk.inside(b, x, y))

    def test_pulled_in_leaves_inside_points_and_moves_outside_ones_to_the_inset_edge(self):
        b = self.pill
        self.assertEqual(fk.pulled_in(b, 15.5, 7.5), (15.5, 7.5))
        x, y = fk.pulled_in(b, 0.1, 0.1)
        self.assertTrue(fk.inside(b, x, y, fk.INSET - 0.01))
        self.assertGreater(x, 0.1)

    def test_coverage_is_whole_inside_empty_outside_and_partial_on_the_edge(self):
        b = self.pill
        self.assertEqual(fk.pill_coverage(b, 15.5, 7.5, 0.3), 1.0)
        self.assertEqual(fk.pill_coverage(b, 0.1, 0.1, 0.1), 0.0)
        self.assertTrue(any(0.0 < fk.pill_coverage(b, 0.3 + i * 0.05, 3.0, 0.2) < 1.0 for i in range(40)))

    def test_the_fitted_outline_is_centred_on_the_originals_mask(self):
        """The census mask of art 297 (418 cells) has its centroid at about (15.15, 7.39); the pill's is within 0.05 (the note in the table)."""
        b = self.pill
        cov = [[fk.pill_coverage(b, x + 0.5, y + 0.5, 1.0) for x in range(31)] for y in range(15)]
        area = sum(map(sum, cov))
        cx = sum(cov[y][x] * (x + 0.5) for y in range(15) for x in range(31)) / area
        cy = sum(cov[y][x] * (y + 0.5) for y in range(15) for x in range(31)) / area
        self.assertAlmostEqual(cx, 15.15, delta=0.06)
        self.assertAlmostEqual(cy, 7.39, delta=0.06)
        self.assertAlmostEqual(area, 418, delta=8)


class ToneTests(unittest.TestCase):
    def test_the_quantile_lut_maps_the_sources_distribution_onto_the_references(self):
        lut = fk.quantile_lut([10] * 50 + [100] * 50, [40] * 50 + [200] * 50)
        self.assertAlmostEqual(lut[10], 40, delta=2)
        self.assertAlmostEqual(lut[100], 200, delta=2)
        self.assertEqual(lut, sorted(lut))

    def test_toned_moves_colour_and_keeps_alpha_and_structure(self):
        frame = solid(8, 8, (100, 100, 100), 200)
        for x in range(4):
            for y in range(8):
                put(frame, x, y, (60, 60, 60, 200))
        original = solid(8, 8, (180, 150, 120))
        for x in range(4):
            for y in range(8):
                put(original, x, y, (90, 70, 50, 255))
        out = fk.toned(frame, original)
        self.assertEqual(at(out, 0, 0)[3], 200)
        self.assertLess(at(out, 0, 0)[0], at(out, 7, 0)[0])         # dark stays darker than light
        self.assertAlmostEqual(at(out, 7, 0)[0], 180, delta=3)
        self.assertAlmostEqual(at(out, 0, 0)[2], 50, delta=3)


class PartTests(unittest.TestCase):
    def test_an_opaque_part_is_whole_at_the_masters_size(self):
        frame = solid(72, 52, (50, 60, 20), 0)                       # the pack's alpha is not trusted for a rectangle
        out = fk.opaque_part(frame, (66, 48))
        self.assertEqual((out.w, out.h), (66, 48))
        self.assertEqual(at(out, 0, 0), (50, 60, 20, 255))
        self.assertEqual(at(out, 65, 47)[3], 255)

    def test_a_pill_part_has_transparent_corners_and_the_frames_colour_to_the_edge(self):
        b = next(x for x in fk.BUTTONS if x.pill)
        frame = solid(b.size[0] * 4, b.size[1] * 4, (30, 40, 8))
        for y in range(frame.h):
            for x in range(frame.w):
                if x < 1 or y < 1 or x >= frame.w - 1 or y >= frame.h - 1:
                    put(frame, x, y, (250, 0, 250, 255))               # the old background in the outer pack pixel
        out = fk.pill_part(frame, b)
        self.assertEqual(at(out, 0, 0)[3], 0)
        self.assertEqual(at(out, out.w // 2, out.h // 2), (30, 40, 8, 255))
        edge = [at(out, x, out.h // 2) for x in range(0, 12) if at(out, x, out.h // 2)[3] > 0]
        self.assertTrue(edge)
        for pixel in edge:                                              # nothing of the old background mixes into the soft edge
            self.assertLess(max(abs(a - c) for a, c in zip(pixel[:3], (30, 40, 8))), 25)

    def test_a_nudge_moves_the_picture_and_nothing_else(self):
        frame = solid(40, 40, (20, 20, 20))
        for y in range(40):
            for x in range(20, 24):
                put(frame, x, y, (200, 200, 200, 255))
        out = fk.moved(frame, (1.0, 0.0))                              # 1 unit = 4 px to the right
        self.assertAlmostEqual(at(out, 24, 5)[0], 200, delta=2)
        self.assertAlmostEqual(at(out, 19, 5)[0], 20, delta=2)
        self.assertIs(fk.moved(frame, (0.0, 0.0)), frame)

    def test_registration_finds_a_planted_shift(self):
        w, h = 20, 12
        original = solid(w, h, (40, 40, 40))
        for x in range(6, 12):
            for y in range(3, 9):
                put(original, x, y, (220, 220, 220, 255))
        part = solid(w * 4, h * 4, (40, 40, 40))
        for x in range((6 * 4) + 3, (12 * 4) + 3):                    # the same block 3 px = 0.75 unit right
            for y in range(3 * 4, 9 * 4):
                put(part, x, y, (220, 220, 220, 255))
        dx, dy = fk.registration(original, part, (w, h))
        self.assertAlmostEqual(dx, 0.75, delta=0.06)
        self.assertAlmostEqual(dy, 0.0, delta=0.06)


class CellTests(unittest.TestCase):
    def test_smooth_sample_holds_a_cells_colour_and_changes_between_cells(self):
        original = solid(4, 1, (10, 10, 10))
        put(original, 2, 0, (200, 100, 50, 255))
        self.assertEqual([round(v) for v in fk.smooth_sample(original, 2.5, 0.5)], [200, 100, 50])
        self.assertAlmostEqual(fk.smooth_sample(original, 2.2, 0.5)[0], 200, delta=4)   # inside the cell: (nearly) its own colour
        middle = fk.smooth_sample(original, 2.0, 0.5)[0]
        self.assertTrue(10 < middle < 200)

    def test_inpainted_fills_the_mask_from_its_surroundings_only(self):
        image = solid(9, 9, (40, 50, 10))
        for y in range(3, 6):
            for x in range(3, 6):
                put(image, x, y, (250, 0, 250, 255))
        out = fk.inpainted(image, [3 <= p % 9 < 6 and 3 <= p // 9 < 6 for p in range(81)], 200)
        self.assertEqual(at(out, 4, 4)[:3], (40, 50, 10))
        self.assertEqual(at(out, 0, 0)[:3], (40, 50, 10))

    def test_the_arrow_keeps_the_originals_cells_and_leaves_the_plate_elsewhere(self):
        b = next(x for x in fk.BUTTONS if x.mode == "arrow")
        w, h = b.size
        original = solid(w, h, (30, 30, 8))
        put(original, 15, 6, (60, 200, 60, 255))
        plate = solid(b.master[0], b.master[1], (31, 29, 9))
        out = fk.arrow_part(plate, original, b)
        mx, my = round((15.5) / w * b.master[0]), round(6.5 / h * b.master[1])
        self.assertGreater(at(out, mx, my)[1], 150)
        self.assertEqual(at(out, 2, 2)[:3], (31, 29, 9))
        self.assertEqual(at(out, b.master[0] - 3, b.master[1] // 2)[:3], (31, 29, 9))

    def test_the_field_is_the_originals_cells_inside_and_the_packs_frame_at_the_edge(self):
        b = next(x for x in fk.BUTTONS if x.mode == "field")
        w, h = b.size
        original = solid(w, h, (42, 39, 10))
        pack = solid(w * 4, h * 4, (150, 100, 30))
        out = fk.field_part(pack, original, b)
        self.assertEqual(at(out, b.master[0] // 2, b.master[1] // 2)[:3], (42, 39, 10))
        self.assertEqual(at(out, 0, b.master[1] // 2)[:3], (150, 100, 30))
        self.assertEqual(at(out, 5, 5)[3], 255)


class BuildTests(unittest.TestCase):
    def run_tool(self, root: Path, *args: str) -> tuple[int, str]:
        buffer = io.StringIO()
        with contextlib.redirect_stdout(buffer):
            code = fk.main([args[0], "--local-root", str(root), *args[1:]])
        return code, buffer.getvalue()

    def test_check_and_build_write_every_part_and_a_record(self):
        with tempfile.TemporaryDirectory() as folder:
            small = tuple(dataclasses.replace(b, master=(b.size[0] * 3, b.size[1] * 3)) for b in fk.BUTTONS if b.name in ("fatebut", "endturn_but"))
            root = tree(folder, small)
            saved = fk.BUTTONS
            fk.BUTTONS = small
            try:
                self.assertEqual(self.run_tool(root, "check")[0], 0)
                out = Path(folder) / "out"
                code, text = self.run_tool(root, "build", "--out", str(out))
                self.assertEqual(code, 0, text)
                names = sorted(p.name for p in out.glob("*.png"))
                self.assertEqual(names, ["glyph.endturn_but.png", "glyph.fatebut.png", "plate.endturn_but.png", "plate.endturn_but_hover.png", "plate.endturn_but_pressed.png", "plate.fatebut.png", "plate.fatebut_pressed.png"])
                record = json.loads((out / "records" / "plate.endturn_but_hover.json").read_text(encoding="utf-8"))
                self.assertEqual(record["rule"], "flat_button_kit")
                self.assertEqual(record["parameters"]["pill_corner_radii_units"]["left"], 6.0)
                self.assertTrue(json.loads((out / "records" / "glyph.fatebut.json").read_text(encoding="utf-8"))["empty"])
                self.assertEqual(pngio.read(out / "plate.fatebut.png").w, 54)
                code, text = self.run_tool(root, "centres", "--masters", str(out))
                self.assertEqual(code, 0, text)
                self.assertIn("worst offset", text)
            finally:
                fk.BUTTONS = saved

    def test_an_unknown_name_is_an_error(self):
        with tempfile.TemporaryDirectory() as folder:
            code, text = self.run_tool(Path(folder), "check", "--only", "nonesuch")
            self.assertEqual(code, 2)
            self.assertIn("nonesuch", text)


if __name__ == "__main__":
    unittest.main()
