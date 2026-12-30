"""ARC-UI-3206, ARC-UI-3323, ARC-UI-3305: tests of the small button kit tool (pack frames, the parchment, ink and wedge parts, the round dome by rule, Codex sheets, the shift lamps) on synthetic pictures (no art)."""
from __future__ import annotations

import contextlib
import io
import json
import math
import tempfile
import unittest
from unittest import mock
from pathlib import Path

from tools.steamwoven_ui.kit import build_kit
from tools.steamwoven_ui.shared import pinned_source, pngio
from tools.steamwoven_ui.controls import small_kit as sk
from tools.steamwoven_ui.shared.test_pinned_source import plant

BASE = (60, 60, 40)
RIM = (200, 150, 60)


def disc_frame(w: int, h: int, colour=BASE, rim=RIM) -> pngio.Image:
    """A synthetic old pack frame: an opaque disc with a rim, the corners transparent AND dark (as the pack's are)."""
    image = pngio.Image(w, h, bytearray(w * h * 4))
    cx, cy, r = w / 2.0, h / 2.0, min(w, h) / 2.0
    for y in range(h):
        for x in range(w):
            d = ((x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2) ** 0.5
            o = (y * w + x) * 4
            if d <= r:
                image.data[o:o + 4] = bytes((*(rim if d > r - 3 else colour), 255))
            else:
                image.data[o:o + 4] = bytes((5, 5, 5, 0))
    return image


def flat_frame(w: int, h: int, colour) -> pngio.Image:
    return pngio.Image(w, h, bytearray(bytes((*colour, 255)) * (w * h)))


def synthetic_pack(root: Path, b: sk.Small, make) -> Path:
    """A pack folder with an index.tsv and one frame per state of `b`; `make(state, w, h)` gives the frame."""
    pack = root / "pack"
    (pack / "interface").mkdir(parents=True)
    lines = ["screen\tkind\tart\tframe\tpath\tlegacy_w\tlegacy_h\thd_w\thd_h\tslice\talpha\treview\tsha12"]
    for state, number in b.frames.items():
        w, h = b.units[0] * sk.PACK_SCALE, b.units[1] * sk.PACK_SCALE
        rel = f"interface/{b.name}-f{number:03d}.png"
        pngio.write(pack / rel, make(state, w, h))
        lines.append(f"scr\tbuttons\t{b.name}\t{number}\t{rel}\t{b.units[0]}\t{b.units[1]}\t{w}\t{h}\tinterface\t\tunreviewed\t000000000000")
    (pack / "index.tsv").write_text("\n".join(lines) + "\n", encoding="utf-8")
    return pack


RECT = sk.Small("slab", 2, "2-slab", "rect", (12, 6), (36, 18), frames={"idle": 0, "pressed": 1})
ARGS = type("Args", (), {})


class PartTest(unittest.TestCase):
    def test_the_olive_plates_have_another_writer_and_keep_their_empty_glyphs_here(self):
        for name in sk.OLIVE:
            self.assertIn(sk.button_named(name), sk.selected(None))
            for state in ("", "_hover", "_pressed"):
                self.assertEqual(sk.made_elsewhere(f"plate.{name}{state}"), "olive_plate")
            self.assertIsNone(sk.made_elsewhere(f"glyph.{name}"))
        self.assertIsNone(sk.made_elsewhere("plate.scrllup_hover"))

    def test_the_plates_of_stone_sign_are_never_written_into_the_masters(self):
        parts = {ident: None for ident in ("plate.spelltech_add", "plate.spelltech_add_hover", "glyph.spelltech_add", "plate.follow_scroll_dwn_off", "plate.scrllup")}
        self.assertEqual(set(sk.kit_owned(parts)), {"glyph.spelltech_add", "plate.scrllup"})
        self.assertTrue({b.name for b in sk.selected(None)} >= set(sk.SIGNED))        # their empty glyph layers are still made here

    def test_resample_is_exact_on_a_flat_frame_and_keeps_the_colour_of_a_half_covered_pixel(self):
        part = sk.resample(flat_frame(48, 24, (10, 20, 30)), 36, 18)
        self.assertEqual((part.w, part.h), (36, 18))
        self.assertTrue(all(part.pixel(x, y) == (10, 20, 30, 255) for y in range(18) for x in range(36)))

    def test_over_blends_straight_alpha(self):
        dst = pngio.Image.blank(2, 1, (0, 0, 0, 0))
        sk.over(dst, flat_frame(1, 1, (200, 100, 0)), 0, 0)
        self.assertEqual(dst.pixel(0, 0), (200, 100, 0, 255))
        half = pngio.Image(1, 1, bytearray((100, 100, 100, 128)))
        sk.over(dst, half, 0, 0)
        self.assertEqual(dst.pixel(0, 0)[3], 255)
        self.assertTrue(100 < dst.pixel(0, 0)[0] < 200)
        self.assertEqual(dst.pixel(1, 0), (0, 0, 0, 0))


class DomeTest(unittest.TestCase):
    def frame(self, symbol=True) -> pngio.Image:
        """A 29 x 30 round frame: olive dome, brass ring, one red checkered 3 x 3 symbol in the middle."""
        w, h = 29, 30
        image = pngio.Image(w, h, bytearray(w * h * 4))
        for y in range(h):
            for x in range(w):
                r = sk.dome_radius(x, y, w, h)
                o = (y * w + x) * 4
                if r > 14.5:
                    image.data[o:o + 4] = bytes((0, 0, 0, 0))
                elif r >= sk.DOME_FLAT:
                    image.data[o:o + 4] = bytes((150, 110, 40, 255))
                else:
                    image.data[o:o + 4] = bytes((35, 36, 3, 255))
        if symbol:
            for y in range(13, 16):
                for x in range(13, 16):
                    image.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((110, 0, 0, 255) if (x + y) % 2 else (80, 0, 50, 255))
        return image

    def test_symbol_cells_are_the_red_ones_inside_the_dome_only(self):
        cells = sk.symbol_cells(self.frame())
        self.assertEqual(sum(cells), 9)
        self.assertTrue(cells[14 * 29 + 14])
        self.assertFalse(cells[0])

    def test_the_symbols_cells_are_taken_out_of_the_frame(self):
        frame = self.frame()
        base = sk.inpaint(frame, sk.symbol_cells(frame))
        self.assertEqual(base.pixel(14, 14)[:3], (35, 36, 3))   # inpainted from the dome round it
        self.assertEqual(base.pixel(14, 1), frame.pixel(14, 1))   # the rest is the frame as it is

    def test_inpaint_fills_from_the_rim_inward(self):
        frame = flat_frame(9, 9, (10, 20, 30))
        frame.data[(4 * 9 + 4) * 4:(4 * 9 + 4) * 4 + 3] = bytes((255, 0, 0))
        hole = [False] * 81
        hole[4 * 9 + 4] = True
        self.assertEqual(sk.inpaint(frame, hole).pixel(4, 4)[:3], (10, 20, 30))

    def test_only_symbol_drops_the_pixels_that_are_not_red_and_with_relief_keeps_the_symbol_on_top(self):
        glyph = pngio.Image.blank(8, 8)
        glyph.data[(3 * 8 + 3) * 4:(3 * 8 + 3) * 4 + 4] = bytes((120, 0, 0, 255))
        glyph.data[(3 * 8 + 4) * 4:(3 * 8 + 4) * 4 + 4] = bytes((10, 10, 10, 255))
        clean = sk.only_symbol(glyph)
        self.assertEqual(clean.pixel(3, 3)[3], 255)
        self.assertEqual(clean.pixel(4, 3)[3], 0)
        relief = sk.with_relief(clean)
        self.assertEqual(relief.pixel(3, 3), (120, 0, 0, 255))
        self.assertTrue(any(relief.data[i * 4 + 3] > 0 for i in range(64) if i != 3 * 8 + 3))   # the relief round it
        self.assertEqual(relief.pixel(1, 1), (0, 0, 0, 255))   # the black edge of the slot, up and left
        self.assertEqual(relief.pixel(3, 1)[3], 0)   # along the diagonal only
        self.assertEqual(sk.with_relief(clean, straight=True).pixel(3, 1), (0, 0, 0, 255))

    def test_squared_cuts_the_sign_along_its_cells(self):
        frame = flat_frame(3, 3, (100, 0, 0))
        cells = [i == 4 for i in range(9)]
        cut = sk.squared(pngio.Image.blank(8, 8), frame, cells)   # 2.67 px to the cell
        self.assertEqual(cut.pixel(3, 3), (100, 0, 0, 255))
        self.assertEqual(cut.pixel(2, 3)[3], 85)    # a third of the pixel is the cell's
        self.assertEqual(cut.pixel(1, 3)[3], 0)

    def test_dome_parts_and_their_records_on_synthetic_frames(self):
        with tempfile.TemporaryDirectory() as tmp:
            local = Path(tmp)
            (local / "masters").mkdir()
            self.pin(local, flat_frame(138, 138, (30, 40, 10)), flat_frame(198, 192, (180, 140, 60)))
            group = [b for b in sk.SMALL if b.name in ("skiladdbut", "skilminusbut")]
            frames = local / "frames"
            for b in group:
                (frames / b.folder).mkdir(parents=True)
                for k in (0, 1, 2):
                    pngio.write(frames / b.folder / f"f{k}.png", self.frame())
            parts = sk.dome_parts(local, frames, group)
            for b in group:
                for ident in (f"plate.{b.name}", f"glyph.{b.name}", f"plate.{b.name}_hover", f"plate.{b.name}_pressed"):
                    self.assertEqual((parts[ident].w, parts[ident].h), b.master, ident)
                self.assertTrue(any(a > 0 for a in parts[f"glyph.{b.name}"].data[3::4]))   # the symbol is there
            args = ARGS()
            args.pack, args.local_root = local, local
            out = local / "g.png"
            pngio.write(out, parts["glyph.skiladdbut"])
            record = sk.record_of("plate.skiladdbut", group[0], None, out, args)
            self.assertEqual(len(record["source"]["face_sha256"]), 64)
            self.assertEqual(len(record["source"]["ring_sha256"]), 64)

    def pin(self, local, face, ring):
        patch = mock.patch.dict(pinned_source.SOURCES, plant(local, {sk.DOME_PLATE: face, sk.DOME_RING: ring}))
        patch.start()
        self.addCleanup(patch.stop)

    def dome_sources(self, local):
        """A flat olive face with a bright spot up and left, and a flat brass ring, at the sizes of the real masters."""
        (local / "masters").mkdir()
        face = flat_frame(138, 138, (30, 40, 10))
        for y in range(20, 40):
            for x in range(20, 40):
                face.data[(y * 138 + x) * 4:(y * 138 + x) * 4 + 3] = bytes((200, 200, 160))
        ring = pngio.Image.blank(198, 192)
        inner, outer = sk.DOME_RING_RADII
        for y in range(192):
            for x in range(198):
                if inner <= math.hypot(x + .5 - sk.DOME_RING_MIDDLE[0], y + .5 - sk.DOME_RING_MIDDLE[1]) <= outer:
                    ring.data[(y * 198 + x) * 4:(y * 198 + x) * 4 + 4] = bytes((180, 140, 60, 255))
        self.pin(local, face, ring)

    def test_the_dome_plate_is_a_true_circle_in_the_arts_units(self):
        # ARC-UI-5666 (owner 2026-12-24: the ring round the button must be a ring, not stretched).
        with tempfile.TemporaryDirectory() as tmp:
            local = Path(tmp)
            self.dome_sources(local)
            plate = sk.dome_plate(local, (102, 108))
        self.assertEqual((plate.w, plate.h), (102, 108))
        alpha = [a / 255 for a in plate.data[3::4]]
        cx, cy = sk.DOME_CENTRE[0] * 102 / 29, sk.DOME_CENTRE[1] * 108 / 30
        width = sum(alpha[int(cy) * 102:int(cy) * 102 + 102]) * 29 / 102
        height = sum(alpha[int(cx)::102]) * 30 / 108
        self.assertAlmostEqual(width, 2 * sk.DOME_OUTER, delta=0.05)
        self.assertAlmostEqual(width, height, delta=0.05)
        total = sum(alpha)
        self.assertAlmostEqual(sum(a * (i % 102 + .5) for i, a in enumerate(alpha)) / total * 29 / 102, sk.DOME_CENTRE[0], delta=0.01)
        self.assertAlmostEqual(sum(a * (i // 102 + .5) for i, a in enumerate(alpha)) / total * 30 / 108, sk.DOME_CENTRE[1], delta=0.01)
        self.assertEqual(plate.pixel(51, 52)[:3], (30, 40, 10))      # the dome
        self.assertEqual(plate.pixel(5, 52)[:3], (180, 140, 60))     # the ring
        self.assertEqual(plate.pixel(0, 0)[3], 0)

    def test_the_pressed_part_darkens_the_dome_puts_out_the_arc_and_leaves_the_ring(self):
        # ARC-UI-5669: the original's ring keeps its brightness when the button is held.
        with tempfile.TemporaryDirectory() as tmp:
            local = Path(tmp)
            self.dome_sources(local)
            group = [b for b in sk.SMALL if b.name == "skiladdbut"]
            (local / "frames" / group[0].folder).mkdir(parents=True)
            for k in (0, 1, 2):
                pngio.write(local / "frames" / group[0].folder / f"f{k}.png", self.frame())
            parts = sk.dome_parts(local, local / "frames", group)
        plate, pressed = parts["plate.skiladdbut"], parts["plate.skiladdbut_pressed"]
        reach = sk.DOME_FACE + sk.DOME_LIP + 0.3
        for i in range(102 * 108):
            r = math.hypot((i % 102 + .5) * 29 / 102 - sk.DOME_CENTRE[0], (i // 102 + .5) * 30 / 108 - sk.DOME_CENTRE[1])
            if r > reach:
                self.assertEqual(pressed.data[i * 4 + 3], 0, "nothing of the pressed part lies on the ring")
            elif 7 < r < 10:
                self.assertEqual(pressed.data[i * 4 + 3], 255)
                self.assertLess(sum(pressed.data[i * 4:i * 4 + 3]), sum(plate.data[i * 4:i * 4 + 3]))
                self.assertLessEqual(max(pressed.data[i * 4:i * 4 + 3]), 60)


class SheetTest(unittest.TestCase):
    def test_every_codex_button_state_has_exactly_one_cell(self):
        for b in sk.GENERATED:
            for state in b.frames:
                sheet, k = sk.sheet_for(b.name, state, "sp-b")
                self.assertEqual(sheet.cells[k], (b.name, state))
        self.assertEqual(sk.sheet_for("sp_minus", "idle", "sp-a")[0].id, "sp-a")
        self.assertEqual(sk.sheet_for("sp_minus", "idle", "sp-b")[0].id, "sp-b")
        with self.assertRaises(sk.SmallError):
            sk.sheet_for("sp_minus", "hover")

    def test_the_layout_of_each_sheet_is_pinned(self):
        # the cell of a button state in the sheet as it was laid out for Codex (columns idle, pressed, hover; fs: up and down side by side, rows normal, pressed, off)
        self.assertEqual(sk.sheet_for("oldchar_plus", "hover")[1], 5)
        self.assertEqual(sk.sheet_for("oldchar_minus", "idle")[1], 0)
        self.assertEqual(sk.sheet_for("scrlldwn", "pressed")[1], 4)
        self.assertEqual((sk.sheet_for("follow_scroll_dwn", "pressed")[0].id, sk.sheet_for("follow_scroll_dwn", "pressed")[1]), ("fs", 3))
        self.assertEqual(sk.sheet_for("follow_scroll_up_off", "idle")[1], 4)
        self.assertEqual(sk.sheet_for("sp_plus", "pressed", "sp-a")[1], 3)
        self.assertEqual(sk.sheet_for("sp_minus", "pressed", "sp-b")[1], 1)

    def test_every_sheet_grid_holds_its_cells(self):
        for sheet in sk.SHEETS:
            self.assertEqual(sheet.cols * sheet.rows, len(sheet.cells), sheet.id)

    def test_a_cell_is_cut_by_equal_division(self):
        image = pngio.Image(40, 20, bytearray(40 * 20 * 4))
        for y in range(20):
            for x in range(40):
                image.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 4] = bytes((x // 20 * 100, y // 10 * 100, 0, 255))
        sheet = sk.Sheet("t", 2, 2, (("a", "idle"),) * 4)
        self.assertEqual(sk.sheet_cell(image, sheet, 3).pixel(0, 0)[:3], (100, 100, 0))
        self.assertEqual(sk.sheet_cell(image, sheet, 1).pixel(0, 0)[:3], (100, 0, 0))

    def test_triangle_clip_cuts_the_ground_and_a_rim_and_keeps_the_inside(self):
        cell = pngio.Image(30, 30, bytearray(b"\xff\x00\xff\xff" * 900))
        for y in range(5, 25):
            for x in range(8, 22):
                cell.data[(y * 30 + x) * 4:(y * 30 + x) * 4 + 4] = bytes((40, 90, 10, 255))
        # a pink anti-aliased edge pixel is ground too
        cell.data[(10 * 30 + 8) * 4:(10 * 30 + 8) * 4 + 3] = bytes((200, 60, 200))
        out = sk.triangle_clip(cell)
        self.assertEqual(out.pixel(15, 15)[3], 255)
        self.assertEqual(out.pixel(0, 0)[3], 0)
        self.assertEqual(out.pixel(8, 10)[3], 0)
        self.assertEqual(out.pixel(8 + sk.TRIANGLE_ERODE + 1, 15)[3], 255)

    def test_a_broken_provenance_record_is_a_small_error_and_a_good_one_is_kept(self):
        b = sk.button_named("sp_plus")
        with tempfile.TemporaryDirectory() as tmp:
            sheet = Path(tmp) / "sp-a.png"
            pngio.write(sheet, flat_frame(8, 8, (1, 2, 3)))
            args = ARGS()
            args.pack, args.local_root = Path(tmp), Path(tmp)
            (Path(tmp) / "sp-a.provenance.json").write_text("{not json", encoding="utf-8")
            with self.assertRaises(sk.SmallError):
                sk.record_of("plate.sp_plus", b, sheet, sheet, args)
            (Path(tmp) / "sp-a.provenance.json").write_text('{"generator": "codex"}', encoding="utf-8")
            record = sk.record_of("plate.sp_plus", b, sheet, sheet, args)
            self.assertEqual(record["source"]["generation"]["generator"], "codex")
            self.assertEqual(record["source"]["sheet"], "sp-a.png")

    def test_codex_parts_cut_reduce_and_give_an_empty_glyph(self):
        b = sk.button_named("sp_plus")
        with tempfile.TemporaryDirectory() as tmp:
            sheets = Path(tmp)
            image = pngio.Image(400, 200, bytearray(400 * 200 * 4))
            colours = {0: (10, 0, 0), 1: (20, 0, 0), 2: (30, 0, 0), 3: (40, 0, 0)}
            for y in range(200):
                for x in range(400):
                    image.data[(y * 400 + x) * 4:(y * 400 + x) * 4 + 4] = bytes((*colours[(y // 100) * 2 + x // 200], 255))
            pngio.write(sheets / "sp-a.png", image)
            parts, sources = sk.codex_parts(sheets, [b], "sp-a")
            self.assertEqual(parts["plate.sp_plus"].pixel(5, 5), (30, 0, 0, 255))
            self.assertEqual(parts["plate.sp_plus_pressed"].pixel(5, 5), (40, 0, 0, 255))
            self.assertEqual((parts["plate.sp_plus"].w, parts["plate.sp_plus"].h), b.master)
            self.assertTrue(all(a == 0 for a in parts["glyph.sp_plus"].data[3::4]))
            self.assertEqual(sources["plate.sp_plus"].name, "sp-a.png")
            with self.assertRaises(sk.SmallError):
                sk.codex_parts(sheets / "none", [b], "sp-a")


class PackTest(unittest.TestCase):
    def test_parts_are_read_from_the_pack_and_the_glyph_is_empty(self):
        with tempfile.TemporaryDirectory() as tmp:
            pack = synthetic_pack(Path(tmp), RECT, lambda state, w, h: flat_frame(w, h, (10, 20, 30) if state == "idle" else (90, 20, 30)))
            parts, sources = sk.button_parts(pack, sk.pack_index(pack), RECT)
            self.assertEqual(set(parts), {"plate.slab", "plate.slab_pressed", "glyph.slab"})
            self.assertEqual(parts["plate.slab_pressed"].pixel(3, 3), (90, 20, 30, 255))
            self.assertEqual(sum(parts["glyph.slab"].data[3::4]), 0)
            self.assertEqual((parts["glyph.slab"].w, parts["glyph.slab"].h), RECT.master)
            self.assertEqual({k: v.name for k, v in sources.items()}, {"plate.slab": "slab-f000.png", "plate.slab_pressed": "slab-f001.png"})

    def test_a_missing_state_is_an_error(self):
        with tempfile.TemporaryDirectory() as tmp:
            pack = synthetic_pack(Path(tmp), RECT, lambda state, w, h: flat_frame(w, h, (1, 2, 3)))
            lines = (pack / "index.tsv").read_text(encoding="utf-8").splitlines()
            (pack / "index.tsv").write_text("\n".join(lines[:2]) + "\n", encoding="utf-8")
            with self.assertRaises(sk.SmallError):
                sk.button_parts(pack, sk.pack_index(pack), RECT)

    def test_a_frame_of_the_wrong_size_is_an_error(self):
        with tempfile.TemporaryDirectory() as tmp:
            pack = synthetic_pack(Path(tmp), RECT, lambda state, w, h: flat_frame(w + 4, h, (1, 2, 3)))
            with self.assertRaises(sk.SmallError):
                sk.button_parts(pack, sk.pack_index(pack), RECT)

    def test_no_pack_index_is_an_error_and_the_first_row_of_an_art_wins(self):
        with self.assertRaises(sk.SmallError):
            sk.pack_index(Path("/nonexistent-pack"))
        with tempfile.TemporaryDirectory() as tmp:
            pack = Path(tmp)
            (pack / "index.tsv").write_text("h\nscr\tk\tslab\t0\tfirst.png\nscr2\tk\tslab\t0\tsecond.png\n", encoding="utf-8")
            self.assertEqual(sk.pack_index(pack)[("slab", 0)], "first.png")

    def test_rect_parts_and_records_carry_the_pack_files_hash(self):
        with tempfile.TemporaryDirectory() as tmp:
            pack = synthetic_pack(Path(tmp), RECT, lambda state, w, h: flat_frame(w, h, (10, 20, 30)))
            args = ARGS()
            args.pack, args.local_root, args.frames, args.sheets, args.sp_variant = pack, Path(tmp), None, None, "sp-b"
            parts, sources = sk.build_parts(args, [RECT])
            out = Path(tmp) / "out"
            out.mkdir()
            pngio.write(out / "plate.slab.png", parts["plate.slab"])
            record = sk.record_of("plate.slab", RECT, sources["plate.slab"], out / "plate.slab.png", args)
            self.assertEqual(record["source"]["file"], "interface/slab-f000.png")
            self.assertEqual(len(record["source"]["sha256"]), 64)
            self.assertEqual(record["source_art"], 2)
            glyph = sk.record_of("glyph.slab", RECT, None, out / "plate.slab.png", args)
            self.assertIsNone(glyph["source"])


PACKED_B = sk.Small("blob", 3, "3-blob", "pack", (10, 10), (36, 36), frames={"idle": 0})


def stair_frame(units: int) -> pngio.Image:
    """A pack frame as the pack has it: an original cell mask (a diagonal cut corner) at 4 px per cell, opaque colour inside, dark transparent outside."""
    n = sk.PACK_SCALE
    w = units * n
    image = pngio.Image(w, w, bytearray(w * w * 4))
    for y in range(w):
        for x in range(w):
            cx, cy = x // n, y // n
            inside = cx + cy >= 3
            image.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((200, 100, 50, 255)) if inside else bytes((5, 5, 5, 0))
    return image


class PackFirstPlatesTest(unittest.TestCase):
    def test_packed_plates_match_the_manifest_sizes_and_the_grid(self):
        manifest = {r["id"]: r for r in json.loads(sk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        for b in sk.PACKED:
            row = manifest[f"plate.{b.name}"]
            self.assertEqual(row["size"], list(b.master), b.name)
            self.assertEqual(row["status"], "master", b.name)
            self.assertEqual(row["frames"], len(b.frames), b.name)
            self.assertEqual([round(u * 3.6 / 6) * 6 for u in b.units], list(b.master), b.name)

    def test_an_opaque_frame_stays_opaque(self):
        out = sk.analytic_alpha(flat_frame(40, 40, (9, 9, 9)), (10, 10), (36, 36))
        self.assertEqual({out.data[i] for i in range(3, len(out.data), 4)}, {255})

    def test_the_analytic_alpha_smooths_the_stairs_and_keeps_the_colour_under_the_cut(self):
        out = sk.analytic_alpha(stair_frame(10), (10, 10), (36, 36))
        alphas = [out.data[i] for i in range(3, len(out.data), 4)]
        self.assertEqual(out.pixel(35, 35)[3], 255)
        self.assertEqual(out.pixel(0, 0)[3], 0)
        # a stair edge of 4 px steps becomes a ramp: more than 2 distinct partial values, no dark fringe colour
        self.assertGreater(len({a for a in alphas if 0 < a < 255}), 2)
        for i in range(0, len(out.data), 4):
            if 0 < out.data[i + 3] < 255:
                self.assertGreater(out.data[i], 150, "the edge colour is the frame's, not the transparent dark")

    def test_the_build_leaves_the_strips_lamp_to_its_own_tool(self):
        parts = {"plate.hktshon": pngio.Image.blank(4, 4), "plate.blob": pngio.Image.blank(4, 4)}
        with tempfile.TemporaryDirectory() as tmp, mock.patch.object(sk, "build_parts", lambda *_: (parts, {})), mock.patch.object(sk, "owner_of", lambda _: None), mock.patch.object(sk, "record_of", lambda *_: {}):
            text = io.StringIO()
            with contextlib.redirect_stdout(text):
                self.assertEqual(sk.main(["build", "--local-root", tmp]), 0)
            self.assertEqual(["plate.blob.png"], [p.name for p in (Path(tmp) / "masters").iterdir()])
            self.assertIn("(1 parts written", text.getvalue())

    def test_pack_family_builds_parts_and_records(self):
        with tempfile.TemporaryDirectory() as tmp:
            pack = synthetic_pack(Path(tmp), PACKED_B, lambda state, w, h: stair_frame(10))
            args = ARGS()
            args.pack, args.local_root, args.frames, args.sheets, args.sp_variant = pack, Path(tmp), None, None, "sp-b"
            parts, sources = sk.build_parts(args, [PACKED_B])
            self.assertEqual(set(parts), {"plate.blob", "glyph.blob"})
            self.assertEqual(parts["plate.blob"].pixel(0, 0)[3], 0)
            out = Path(tmp) / "out"
            out.mkdir()
            pngio.write(out / "plate.blob.png", parts["plate.blob"])
            record = sk.record_of("plate.blob", PACKED_B, sources["plate.blob"], out / "plate.blob.png", args)
            self.assertEqual(record["source"]["file"], "interface/blob-f000.png")
            self.assertIn("pack-first", record["rule"])


PIC_B = sk.Small("blobpic", 4, "4-blobpic", "pic", (10, 10), (36, 36), frames={"idle": 0, "pressed": 1})


class PicFamilyTest(unittest.TestCase):
    def test_cells_are_cut_by_equal_division_and_a_cut_out_art_takes_the_original_mask(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            sheets = root / "sheets"
            frames = root / "frames" / PIC_B.folder
            frames.mkdir(parents=True)
            sheet = pngio.Image(80, 40, bytearray(b"\x00" * (80 * 40 * 4)))
            for y in range(40):
                for x in range(80):
                    sheet.data[(y * 80 + x) * 4:(y * 80 + x) * 4 + 4] = bytes((200, 10, 10, 255) if x < 40 else (10, 10, 200, 255))
            sheets.mkdir()
            pngio.write(sheets / "pic-blobpic.png", sheet)
            original = pngio.Image(10, 10, bytearray(b"\x00" * 400))
            for y in range(10):
                for x in range(10):
                    original.data[(y * 10 + x) * 4:(y * 10 + x) * 4 + 4] = bytes((9, 9, 9, 255 if x + y >= 3 else 0))
            pngio.write(frames / "f0.png", original)
            pngio.write(frames / "f1.png", original)
            parts, sources = sk.pic_parts(sheets, root / "frames", [PIC_B])
            self.assertEqual(set(parts), {"plate.blobpic", "plate.blobpic_pressed", "glyph.blobpic"})
            first, second = parts["plate.blobpic"].pixel(35, 35), parts["plate.blobpic_pressed"].pixel(35, 35)
            self.assertTrue(first[0] > first[2] and second[2] > second[0], "the cells keep their colours (the tone fit moves their level, not their hue order)")
            self.assertEqual((first[3], second[3]), (255, 255))
            self.assertEqual(parts["plate.blobpic"].pixel(0, 0)[3], 0)
            self.assertEqual(sources["plate.blobpic"].name, "pic-blobpic.png")

    def test_the_pics_are_the_packed_plates_in_the_manifest(self):
        self.assertEqual([b.name for b in sk.PICS], [b.name for b in sk.PACKED])
        self.assertTrue(all(b.family == "pic" for b in sk.PICS))


class IconPictureTest(unittest.TestCase):
    """ARC-UI-5389: the plain hexed icon is a picture part of the kit: no plate, no glyph."""

    def test_the_icon_is_a_picture_row_of_the_manifest_at_its_size(self):
        manifest = {r["id"]: r for r in json.loads(sk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        for b in sk.ICONS:
            row = manifest[sk.idle_part(b)]
            self.assertEqual((row["kind"], row["status"], row["size"], row["source_arts"]), ("picture", "master", list(b.master), [str(b.art)]))
            self.assertNotIn(f"plate.{b.name}", manifest)
            self.assertNotIn(f"glyph.{b.name}", manifest)
        self.assertEqual(sk.idle_part(sk.PICS[0]), "plate.hexedmeleeicon")

    def test_the_build_gives_one_opaque_picture_and_its_owner(self):
        b = sk.ICONS[0]
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "frames" / b.folder).mkdir(parents=True)
            (root / "sheets").mkdir()
            pngio.write(root / "sheets" / f"pic-{b.name}.png", flat_frame(256, 256, (120, 80, 40)))
            pngio.write(root / "frames" / b.folder / "f0.png", flat_frame(64, 64, (140, 95, 45)))
            parts, sources = sk.pic_parts(root / "sheets", root / "frames", [b])
        self.assertEqual(set(parts), {"picture.hexedicon"})
        self.assertEqual(set(sources), set(parts))
        image = parts["picture.hexedicon"]
        self.assertEqual((image.w, image.h), b.master)
        self.assertEqual(set(image.data[3::4]), {255})
        self.assertIs(sk.owner_of("picture.hexedicon"), b)

    def test_the_record_names_the_icon_s_own_references(self):
        b = sk.ICONS[0]
        with tempfile.TemporaryDirectory() as tmp:
            sheet = Path(tmp) / f"pic-{b.name}.png"
            pngio.write(sheet, flat_frame(8, 8, (1, 2, 3)))
            record = sk.record_of("picture.hexedicon", b, sheet, sheet, ARGS())
        self.assertIn("792 and 796", record["rule"])
        self.assertNotIn("pack", record["rule"])


class ToneCurveTest(unittest.TestCase):
    def test_each_channel_goes_through_its_own_points_and_the_alpha_stays(self):
        out = sk.tone_curve(flat_frame(2, 2, (50, 100, 255)), (((0, 0), (100, 200), (255, 255)), ((0, 0), (255, 255)), ((0, 0), (255, 255))))
        self.assertEqual(out.pixel(1, 1), (100, 100, 255, 255))

    def test_the_curves_rise_from_0_to_255(self):
        for curves in sk.PIC_CURVE.values():
            self.assertEqual(len(curves), 3)
            for points in curves:
                self.assertEqual((points[0], points[-1]), ((0, 0), (255, 255)))
                self.assertTrue(all(a[0] < b[0] and a[1] < b[1] for a, b in zip(points, points[1:])))


class ToneMatchTest(unittest.TestCase):
    def test_the_mean_colour_and_the_bright_end_move_to_the_originals(self):
        picture = pngio.Image(20, 20, bytearray(b"".join(bytes((60 + (x * 4), 40, 30, 255)) for y in range(20) for x in range(20))))
        original = pngio.Image(20, 20, bytearray(b"".join(bytes((100 + (x * 6), 70, 50, 255)) for y in range(20) for x in range(20))))
        out = sk.tone_match(picture, original)
        mo, lo = sk._tone_stats(original)
        mn, ln = sk._tone_stats(out)
        for c in range(3):
            self.assertLess(abs(mo[c] - mn[c]), 12)
        self.assertLess(abs(lo[int(.95 * len(lo))] - ln[int(.95 * len(ln))]), 15)


class PicFixesTest(unittest.TestCase):
    def test_translate_moves_a_picture_by_whole_and_fractional_pixels(self):
        img = pngio.Image(8, 8, bytearray(b"".join(bytes((x * 30, 0, 0, 255)) for y in range(8) for x in range(8))))
        out = sk.translate(img, 2, 0)
        self.assertEqual(out.pixel(5, 3)[0], img.pixel(3, 3)[0])
        half = sk.translate(img, 0.5, 0)
        self.assertEqual(half.pixel(4, 3)[0], int(round((img.pixel(3, 3)[0] + img.pixel(4, 3)[0]) / 2)))

    def test_bevel_fit_gives_each_side_the_originals_band(self):
        def slab(top, bottom):
            data = bytearray()
            for y in range(40):
                for x in range(40):
                    v = top if y < 4 else bottom if y >= 36 else 50
                    data += bytes((v, v, v, 255))
            return pngio.Image(40, 40, data)
        original = slab(120, 20)
        fitted = sk.bevel_fit(slab(60, 60), original)
        self.assertGreater(fitted.pixel(20, 1)[0], 100)
        self.assertLess(fitted.pixel(20, 38)[0], 35)
        self.assertEqual(fitted.pixel(20, 20)[0], 50)

    def test_split_tone_keeps_a_neutral_object_neutral_on_a_red_glow(self):
        def art(metal):
            data = bytearray()
            for y in range(20):
                for x in range(20):
                    data += bytes(metal + (255,)) if 6 <= x < 14 and 6 <= y < 14 else bytes((90, 5, 5, 255))
            return pngio.Image(20, 20, data)
        out = sk.tone_match_split(art((60, 90, 110)), art((120, 118, 116)))
        r, g, b, _ = out.pixel(10, 10)
        self.assertLess(max(r, g, b) - min(r, g, b), 16, "the metal ends neutral like the original's")

    def test_patch_tone_moves_the_patch_mean_and_leaves_the_far_corner(self):
        def flat(v):
            return pngio.Image(20, 20, bytearray(b"".join(bytes(v + (255,)) for _ in range(400))))
        out = sk.patch_tone(flat((110, 90, 60)), flat((90, 75, 55)), (5, 5, 15, 15), feather=2.0)
        self.assertEqual(out.pixel(10, 10)[:3], (90, 75, 55))
        self.assertEqual(out.pixel(0, 0)[:3], (110, 90, 60))

    def test_the_shifts_are_small_and_named_for_the_pictures(self):
        names = {b.name for b in (*sk.PICS, *sk.ICONS)}
        for key, (dx, dy) in sk.PIC_SHIFT.items():
            self.assertIn(key if isinstance(key, str) else key[0], names)
            self.assertLess(max(abs(dx), abs(dy)), 1.6)


class WedgeTest(unittest.TestCase):
    PLATE, RED = (30, 28, 0), (92, 0, 0)

    def stair(self, left: bool) -> pngio.Image:
        """A synthetic follower cycle arrow: a flat olive plate with a staircase triangle of 7 columns of 1, 3, ... 13 cells."""
        frame = flat_frame(12, 19, self.PLATE)
        for k in range(7):
            x = 2 + k if left else 9 - k
            for y in range(9 - k, 10 + k):
                frame.data[(y * 12 + x) * 4:(y * 12 + x) * 4 + 4] = bytes((*self.RED, 255))
        return frame

    def test_the_fit_spans_the_cells_and_keeps_their_area(self):
        for left in (True, False):
            wedge = sk.fit_wedge(self.stair(left))
            self.assertEqual((wedge.tip, wedge.base), (2, 9) if left else (10, 3))
            self.assertEqual((wedge.axis, wedge.colour), (9.5, self.RED))
            self.assertAlmostEqual(abs(wedge.base - wedge.tip) * wedge.half, 49)

    def test_the_face_keeps_the_plate_and_draws_a_straight_triangle(self):
        for left in (True, False):
            plate = flat_frame(48, 76, (7, 8, 9))
            face = sk.wedge_face(self.stair(left), plate)
            self.assertEqual(face.pixel(2, 2), (7, 8, 9, 255))
            self.assertEqual(face.pixel(24, 38), (*self.RED, 255))
            covered = sum(1 for y in range(76) for x in range(48) if face.pixel(x, y)[:3] == self.RED)
            self.assertAlmostEqual(covered / 16, 49, delta=4)
            heights = [sum(1 for y in range(76) if face.pixel(x, y)[0] > 50) for x in (range(10, 34) if left else range(37, 13, -1))]
            self.assertEqual(heights, sorted(heights))
            self.assertLess(max(b - a for a, b in zip(heights, heights[1:])), 4, "no stair of a whole cell (4 px) is left")

    def test_the_empty_plate_keeps_the_corners_and_covers_the_whole_shape(self):
        cell = flat_frame(584, 449, (40, 40, 10))
        for y in range(20):
            for x in range(20):
                cell.data[(y * 584 + x) * 4:(y * 584 + x) * 4 + 4] = bytes((200, 100, 0, 255))
        plate = sk.empty_plate(cell, (12, 19), (42, 66))
        self.assertEqual((plate.w, plate.h), (42, 66))
        self.assertEqual(plate.pixel(0, 0), (200, 100, 0, 255))
        self.assertEqual(plate.pixel(21, 33), (40, 40, 10, 255))
        self.assertEqual(set(plate.data[3::4]), {255})
        with self.assertRaises(sk.SmallError):
            sk.empty_plate(flat_frame(150, 150, (1, 1, 1)), (12, 19), (42, 66))

    def test_the_pressed_plate_darkens_only_where_the_original_does(self):
        idle = flat_frame(12, 19, self.PLATE)
        pressed = pngio.Image(12, 19, bytearray(idle.data))
        pressed.data[:19 * 0 + 12 * 4] = bytes((0, 0, 0, 255)) * 12
        shaded = sk.pressed_shade(idle, pressed, flat_frame(48, 76, (100, 100, 100)))
        self.assertLess(shaded.pixel(24, 1)[0], 20)
        self.assertEqual(shaded.pixel(24, 40), (100, 100, 100, 255))

    def test_the_parts_are_full_faces_with_an_empty_glyph(self):
        b = sk.button_named("followercycleleft")
        with tempfile.TemporaryDirectory() as tmp:
            (Path(tmp) / b.folder).mkdir()
            for number in b.frames.values():
                pngio.write(Path(tmp) / b.folder / f"f{number}.png", self.stair(True))
            parts = sk.wedge_parts(Path(tmp), flat_frame(584, 449, (40, 40, 10)), [b])
        self.assertEqual(set(parts), {f"plate.{b.name}", f"plate.{b.name}_hover", f"plate.{b.name}_pressed", f"glyph.{b.name}"})
        self.assertEqual(sk.face(parts, b, "hover").data, parts[f"plate.{b.name}_hover"].data)
        self.assertEqual(sum(parts[f"glyph.{b.name}"].data[3::4]), 0)

    def test_a_frame_without_a_sideways_triangle_is_an_error(self):
        for colour in (self.PLATE, self.RED):   # no red cell at all; a red rectangle (both ends as tall)
            with self.assertRaises(sk.SmallError):
                sk.fit_wedge(flat_frame(12, 19, colour))

    def test_a_shifted_triangle_keeps_its_shift(self):
        frame = self.stair(True)
        shifted = pngio.Image(12, 19, bytearray(flat_frame(12, 19, self.PLATE).data))
        shifted.data[12 * 4:] = frame.data[:-12 * 4]
        self.assertEqual((sk.fit_wedge(shifted).axis, sk.fit_wedge(shifted).half), (10.5, 7.0))

    def test_the_build_path_and_records_name_the_plate_sheet_and_the_frames(self):
        b = sk.button_named("followercycleleft")
        with tempfile.TemporaryDirectory() as tmp:
            (Path(tmp) / b.folder).mkdir()
            for number in b.frames.values():
                pngio.write(Path(tmp) / b.folder / f"f{number}.png", self.stair(True))
            pngio.write(Path(tmp) / "ol.png", flat_frame(1752, 898, (40, 40, 10)))
            args = ARGS()
            args.pack, args.local_root, args.frames, args.sheets, args.sp_variant = Path(tmp) / "none", Path(tmp), Path(tmp), Path(tmp), "sp-b"
            parts, sources = sk.build_parts(args, [b])
            self.assertEqual(set(sources), set(parts))
            path = Path(tmp) / "part.png"
            pngio.write(path, parts[f"plate.{b.name}"])
            source = sk.record_of(f"plate.{b.name}", b, sources[f"plate.{b.name}"], path, args)["source"]
            self.assertEqual((source["sheet"], source["frames"], len(source["sha256"])), ("ol.png", b.folder, 64))
            glyph = sk.record_of(f"glyph.{b.name}", b, sources[f"glyph.{b.name}"], path, args)
            self.assertIsNone(glyph["source"])
            self.assertIn("empty glyph", glyph["rule"])


class ToneTest(unittest.TestCase):
    def test_the_paper_moves_to_the_target_with_its_texture_and_the_symbol_stays(self):
        cut = flat_frame(4, 1, (200, 170, 100))
        cut.data[4:8] = bytes((220, 190, 120, 255))
        cut.data[8:12] = bytes((90, 45, 10, 255))
        cut.data[12:16] = bytes((200, 170, 100, 0))
        out = sk.toned(cut, (100.0, 90.0, 80.0))
        self.assertEqual([out.pixel(x, 0) for x in range(4)], [(90, 80, 70, 255), (110, 100, 90, 255), (90, 45, 10, 255), (200, 170, 100, 0)])

    def test_the_symbol_is_the_dark_brown_or_the_bright_red(self):
        self.assertEqual([sk.symbolness(*c) for c in ((90, 45, 10), (230, 20, 10), (210, 180, 130))], [1.0, 1.0, 0.0])

    def test_the_symbol_layer_is_the_largest_body_with_its_soft_edge(self):
        cut = flat_frame(40, 40, (200, 170, 100))
        for x0, y0, x1, y1, rgb in ((10, 10, 20, 20, (230, 20, 10)), (20, 10, 21, 20, (220, 150, 100)), (34, 34, 36, 36, (90, 45, 10))):
            for y in range(y0, y1):
                for x in range(x0, x1):
                    cut.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 4] = bytes((*rgb, 255))
        out = sk.symbol_layer(cut)
        self.assertEqual(out.pixel(15, 15), (230, 20, 10, 255))
        self.assertTrue(0 < out.pixel(20, 15)[3] < 255 and out.pixel(20, 15)[:3] == (230, 20, 10), "the soft edge in the body's colour")
        self.assertEqual((out.pixel(35, 35)[3], out.pixel(5, 5)[3]), (0, 0), "neither a stain nor the paper")
        with self.assertRaises(sk.SmallError):
            sk.symbol_layer(flat_frame(8, 8, (200, 170, 100)))

    def test_the_parchment_takes_the_originals_rows_and_ignores_a_lone_chip(self):
        frame = flat_frame(32, 32, (80, 80, 82))
        for y in range(2, 30):
            for x in range(5, 27):
                frame.data[(y * 32 + x) * 4:(y * 32 + x) * 4 + 4] = bytes((170, 140, 100, 255))
        for x in (6, 8):
            frame.data[(30 * 32 + x) * 4:(30 * 32 + x) * 4 + 4] = bytes((100, 90, 70, 255))
        self.assertEqual(sk.parchment_box(frame), (5, 2, 27, 30))
        with self.assertRaises(sk.SmallError):
            sk.parchment_box(flat_frame(32, 32, (80, 80, 82)))

    def test_a_stone_sheet_that_is_not_an_opaque_square_is_an_error(self):
        frame = flat_frame(32, 32, (80, 80, 82))
        paper = pngio.Image.blank(114, 114)
        clear = flat_frame(64, 64, (40, 40, 40))
        clear.data[3] = 0
        for slab in (clear, flat_frame(64, 48, (40, 40, 40))):
            with self.assertRaises(sk.SmallError):
                sk.raised_stone(slab, frame, paper)

    def test_a_cell_without_paper_is_an_error(self):
        with self.assertRaises(sk.SmallError):
            sk.toned(flat_frame(4, 4, (90, 45, 10)), (1.0, 1.0, 1.0))


class CutOutTest(unittest.TestCase):
    """The parchment and ink families on synthetic sheets (no art)."""

    def frames(self, tmp: Path, b: sk.Small, paint) -> None:
        (tmp / b.folder).mkdir()
        for state, number in b.frames.items():
            pngio.write(tmp / b.folder / f"f{number}.png", paint(state))

    @staticmethod
    def block(image: pngio.Image, x0: int, y0: int, x1: int, y1: int, rgb: tuple) -> pngio.Image:
        for y in range(y0, y1):
            for x in range(x0, x1):
                image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4] = bytes((*rgb, 255))
        return image

    def schem_frame(self, state: str) -> pngio.Image:
        """A synthetic original: grey stone, the parchment on it, a black last column and row, a black top row too when pressed."""
        frame = self.block(flat_frame(32, 32, (80, 80, 82)), 6, 4, 26, 30, (170, 140, 100))
        frame = self.block(self.block(frame, 31, 0, 32, 32, (28, 28, 28)), 0, 31, 32, 32, (28, 28, 28))
        return self.block(self.block(frame, 0, 1, 31, 2, (40, 40, 41)), 0, 0, 32, 1, (28, 28, 28)) if state == "pressed" else frame

    def parchment_sheets(self) -> tuple:
        sheet = flat_frame(240, 120, (255, 0, 255))
        for k, symbol in enumerate(((90, 45, 10), (230, 20, 10))):
            self.block(sheet, k * 120 + 20, 20, k * 120 + 100, 100, (170, 140, 100))
            self.block(sheet, k * 120 + 50, 45, k * 120 + 70, 65, symbol)
        piece = self.block(flat_frame(120, 120, (255, 0, 255)), 20, 10, 100, 110, (170, 140, 100))
        piece.data[(119 * 120) * 4:(119 * 120) * 4 + 4] = bytes((90, 90, 90, 255))   # a stray corner pixel is not the parchment's edge
        slab = self.block(flat_frame(114, 114, (40, 40, 40)), 0, 0, 114, 2, (120, 120, 120))
        return sheet, piece, slab

    def test_the_three_layers_and_the_pressed_look_one_cell_lower(self):
        b = sk.button_named("char_schem_skills")
        with tempfile.TemporaryDirectory() as tmp:
            self.frames(Path(tmp), b, self.schem_frame)
            parts = sk.paper_parts(Path(tmp), *self.parchment_sheets(), b)
        idle, hover, pressed = (parts[f"plate.{b.name}{s}"] for s in ("", "_hover", "_pressed"))
        for image in (idle, hover, pressed):
            self.assertEqual(set(image.data[3::4]), {255})
        seen = [idle.pixel(x, y)[0] for y in range(110) for x in range(110) if not (21 <= x < 93 and 14 <= y < 106)]
        self.assertAlmostEqual(sum(seen) / len(seen), 80, delta=1.5, msg="the visible stone has the original's mean tone")
        self.assertGreater(idle.pixel(50, 0)[0], 180, "the lit upper chamfer")
        for image, at in ((idle, ((112, 50), (50, 112))), (pressed, ((112, 50), (50, 112), (1, 50), (50, 1)))):
            self.assertEqual({image.pixel(*xy)[:3] for xy in at}, {(28, 28, 28)}, "the black lines")
        self.assertEqual(pressed.crop(4, 8, 106, 102).data, hover.crop(4, 4, 106, 102).data, "the whole button one cell lower, none sideways")
        self.assertAlmostEqual(pressed.pixel(50, 4)[0], hover.pixel(50, 0)[0] / 2, delta=2, msg="the top row dimmed as the original dims it")
        self.assertLess(idle.pixel(50, 108)[0], 100, "a row of stone under the standing parchment")
        self.assertGreater(pressed.pixel(50, 109)[0], 150, "the whole parchment, down to the black line")
        paper = [x for x in range(114) if idle.pixel(x, 80)[0] > 150]
        self.assertAlmostEqual(min(paper), 6 * 114 / 32, delta=2)
        self.assertEqual((idle.pixel(57, 50)[:3], hover.pixel(57, 50)[:3]), ((90, 45, 10), (230, 20, 10)), "the symbol solid in both looks")

    def test_a_parchment_sheet_without_the_magenta_ground_is_an_error(self):
        with self.assertRaises(sk.SmallError):
            sk.cut_from_magenta(flat_frame(60, 60, (255, 255, 255)))

    def test_the_arrow_is_one_shape_black_and_wider_when_pointed_at(self):
        b = sk.button_named("schm_larrow")
        sheet = flat_frame(1600, 980, (255, 255, 255))
        self.block(sheet, 100, 200, 700, 800, (30, 5, 0))
        with tempfile.TemporaryDirectory() as tmp:
            self.frames(Path(tmp), b, lambda state: self.block(flat_frame(18, 22, (170, 150, 110)), 2, 3, 16, 20, (120, 85, 30) if state == "idle" else (30, 5, 0)))
            keep, sk.INK_HOT_RIM = sk.INK_HOT_RIM, None   # the black stroke of ARC-UI-4386 (the rim has its own test)
            try:
                parts = sk.ink_parts(Path(tmp), sheet, b, None, shifts={b.name: {"idle": (0.0, 0.0), "hot": (0.0, 0.0)}})  # the same shift: the growth alone (the shifts have their own test)
            finally:
                sk.INK_HOT_RIM = keep
        idle, pressed = parts[f"plate.{b.name}"], parts[f"plate.{b.name}_pressed"]
        self.assertEqual(pressed.data, parts[f"plate.{b.name}_hover"].data)
        self.assertTrue(all(p >= i for i, p in zip(idle.data[3::4], pressed.data[3::4])), "the hot ink covers the rest ink (ARC-UI-4386)")
        self.assertGreater(sum(pressed.data[3::4]), sum(idle.data[3::4]))
        self.assertEqual(idle.pixel(33, 39)[:3], sk.INK_REST, "the rest colour, not the original's lighter ink cells (ARC-UI-4330)")
        self.assertEqual(pressed.pixel(33, 39)[:3], sk.INK_HOT)
        self.assertEqual(idle.pixel(1, 1)[3], 0)

    def test_each_state_of_an_arrow_takes_its_own_shift(self):
        """ARC-UI-4842: the rest ink and the hot ink are placed by their own measured shifts (idle against the original's idle frame, hover and pressed against its pressed frame)."""
        b = sk.button_named("schm_larrow")
        sheet = flat_frame(1600, 980, (255, 255, 255))
        self.block(sheet, 100, 200, 700, 800, (30, 5, 0))
        with tempfile.TemporaryDirectory() as tmp:
            self.frames(Path(tmp), b, lambda state: self.block(flat_frame(18, 22, (170, 150, 110)), 2, 3, 16, 20, (120, 85, 30) if state == "idle" else (30, 5, 0)))
            base = {"idle": (0.0, 0.0), "hot": (0.0, 0.0)}
            shifted = {"idle": (0.0, 1.0), "hot": (0.0, 0.0)}
            still = sk.ink_parts(Path(tmp), sheet, b, None, shifts={b.name: base})
            moved = sk.ink_parts(Path(tmp), sheet, b, None, shifts={b.name: shifted})
        rows = lambda part: [y for y in range(part.h) if any(part.pixel(x, y)[3] for x in range(part.w))]
        self.assertIn(rows(moved[f"plate.{b.name}"])[0] - rows(still[f"plate.{b.name}"])[0], (3, 4), "the rest ink moved by its own shift (one unit is 3.5 master px)")
        self.assertEqual(moved[f"plate.{b.name}_hover"].data, still[f"plate.{b.name}_hover"].data, "the hot ink did not")

    def test_hot_ink_is_a_dark_core_in_a_warm_rim_and_none_gives_the_black_stroke(self):
        """ARC-UI-5087: the installed `INK_HOT_RIM` (the owner's C) draws the hot ink as a core layer over a wider rim layer; None gives the black stroke of ARC-UI-4386; the rest ink does not change."""
        b = sk.button_named("schm_larrow")
        sheet = flat_frame(1600, 980, (255, 255, 255))
        self.block(sheet, 100, 200, 700, 800, (30, 5, 0))
        rim = sk.INK_HOT_RIM
        self.assertEqual((rim["core_colour"], rim["rim_colour"], rim["core_width"], rim["rim_width"]), ((3, 2, 1), (142, 88, 42), 0.9, 1.5))
        with tempfile.TemporaryDirectory() as tmp:
            self.frames(Path(tmp), b, lambda state: self.block(flat_frame(18, 22, (170, 150, 110)), 2, 3, 16, 20, (120, 85, 30) if state == "idle" else (30, 5, 0)))
            after = sk.ink_parts(Path(tmp), sheet, b, None)
            sk.INK_HOT_RIM = None
            try:
                before = sk.ink_parts(Path(tmp), sheet, b, None)
            finally:
                sk.INK_HOT_RIM = rim
        self.assertEqual(after[f"plate.{b.name}"].data, before[f"plate.{b.name}"].data, "idle unchanged")
        hot = after[f"plate.{b.name}_hover"]
        self.assertEqual(hot.data, after[f"plate.{b.name}_pressed"].data)
        self.assertNotEqual(hot.data, before[f"plate.{b.name}_hover"].data)
        colours = {hot.pixel(x, y)[:3] for y in range(hot.h) for x in range(hot.w) if hot.pixel(x, y)[3] == 255}
        self.assertIn((3, 2, 1), colours, "the core in its own colour")
        self.assertTrue(any(c[0] >= 90 and c[0] - c[2] >= 60 for c in colours), "a warm rim outside the core (the 0.3 unit band either side is mixed with the core's edge)")

    def test_over_layer_puts_the_top_layer_on_the_bottom_one(self):
        top, bottom = sk.Image.blank(2, 1), sk.Image.blank(2, 1)
        top.data[:] = bytes((10, 20, 30, 255, 0, 0, 0, 0))
        bottom.data[:] = bytes((200, 100, 50, 255, 200, 100, 50, 128))
        out = sk.over_layer(top, bottom)
        self.assertEqual(out.pixel(0, 0), (10, 20, 30, 255))
        self.assertEqual(out.pixel(1, 0), (200, 100, 50, 128))

    def test_a_shift_may_clip_a_little_ink_but_not_a_lot(self):
        image = sk.Image.blank(10, 10)
        for y in range(10):
            for x in range(10):
                image.data[(y * 10 + x) * 4 + 3] = 255
        sk.moved(image, 0, 0.15, (0, 0, 0), loss=0.02)
        with self.assertRaises(sk.SmallError):
            sk.moved(image, 0, 0.15, (0, 0, 0))
        with self.assertRaises(sk.SmallError):
            sk.moved(image, 0, 2.0, (0, 0, 0), loss=0.02)

    def test_the_left_arrow_is_drawn_by_rule_inside_the_art_box(self):
        """ARC-UI-4882: the left arrow is a stroked outline of INK_PATH, not the sheet's drawing: its ink and all of its vertices stay in the 18 x 22 unit art box, the ribbon ends above the box's bottom edge."""
        b = sk.button_named("schm_larrow")
        outline, bar = sk.path_vertices(sk.INK_PATH[b.name])
        for x, y in outline + list(bar):
            self.assertTrue(0.0 <= x <= 18.0 and 0.0 <= y <= 21.0, (x, y))
        part = sk.path_alpha(sk.INK_PATH[b.name], b.units, b.master, sk.INK_REST)
        rows = [y for y in range(part.h) if any(part.pixel(x, y)[3] for x in range(part.w))]
        cols = [x for x in range(part.w) if any(part.pixel(x, y)[3] for y in range(part.h))]
        self.assertLessEqual(max(rows) + 1, round(21.5 * b.master[1] / b.units[1]), "the ribbon's foot is above the box's bottom edge")
        self.assertLessEqual(max(cols) + 1, b.master[0])
        centre = part.pixel(round(11.445 * 66 / 18), round(15.0 * 78 / 22))
        self.assertGreater(centre[3], 200, "the ribbon's left edge runs through its x")
        inside = part.pixel(round(5.0 * 66 / 18), round(8.5 * 78 / 22))
        self.assertEqual(inside[3], 0, "the head is hollow")

    def test_the_right_arrow_is_the_left_ones_mirror_image_inside_the_art_box(self):
        """ARC-UI-4993: the right arrow is a stroked outline of its own INK_PATH values mirrored in the box's width: all vertices stay in the 18 x 22 unit box, the head points right, the ribbon is on the left, the head is hollow."""
        b = sk.button_named("schm_rarrow")
        self.assertIn(b.name, sk.INK_PATH_MIRROR)
        outline, bar = sk.path_vertices(sk.INK_PATH[b.name], b.units[0])
        for x, y in outline + list(bar):
            self.assertTrue(0.0 <= x <= 18.0 and 0.0 <= y <= 21.0, (x, y))
        left, _ = sk.path_vertices(sk.INK_PATH[b.name])
        self.assertEqual([(18.0 - x, y) for x, y in left], outline)
        part = sk.path_alpha(sk.INK_PATH[b.name], b.units, b.master, sk.INK_REST, mirror=True)
        cols = [x for x in range(part.w) if any(part.pixel(x, y)[3] for y in range(part.h))]
        rows = [y for y in range(part.h) if any(part.pixel(x, y)[3] for x in range(part.w))]
        self.assertLessEqual(max(cols) + 1, b.master[0])
        self.assertLessEqual(max(rows) + 1, round(21.5 * b.master[1] / b.units[1]), "the ribbon's foot is above the box's bottom edge")
        self.assertGreater(part.pixel(round((18 - 11.445) * 66 / 18), round(15.0 * 78 / 22))[3], 200, "the ribbon's right edge runs through its mirrored x")
        self.assertEqual(part.pixel(round(13.0 * 66 / 18), round(8.5 * 78 / 22))[3], 0, "the head is hollow")

    def test_the_shifts_of_every_arrow_state_are_small(self):
        for name, states in sk.INK_SHIFT.items():
            self.assertEqual(set(states), {"idle", "hot"}, name)
            for state, (dx, dy) in states.items():
                self.assertLess(abs(dx), 1.0, f"{name} {state}")
                self.assertLess(abs(dy), 1.5, f"{name} {state}")

    def test_grown_ink_widens_alike_on_every_side_and_the_canvas_cuts_it(self):
        image = sk.Image.blank(9, 9)
        image.data[(4 * 9 + 4) * 4:(4 * 9 + 4) * 4 + 4] = bytes((9, 8, 7, 200))
        out = sk.grown(image, 0.5, 1.5, (1, 2, 3))
        self.assertEqual(out.pixel(4, 4), (1, 2, 3, 255))
        self.assertEqual({out.pixel(x, y)[3] for x, y in ((3, 4), (5, 4), (4, 3), (4, 5))}, {150}, "half the 200 half a pixel out, times 1.5")
        self.assertEqual(out.pixel(2, 4)[3], 0)
        image = sk.Image.blank(9, 9)
        image.data[3] = 200
        self.assertEqual(sk.grown(image, 1.0, 1.0, (1, 2, 3)).pixel(1, 0)[3], 200)

    def test_moved_ink_keeps_its_colour_and_alpha_and_refuses_to_leave_the_canvas(self):
        image = sk.Image.blank(10, 10)
        for y, x in ((4, 4), (4, 5), (5, 4), (5, 5)):
            image.data[(y * 10 + x) * 4:(y * 10 + x) * 4 + 4] = bytes((9, 8, 7, 255))
        out = sk.moved(image, 2, 1.5, (1, 2, 3))
        self.assertEqual(out.pixel(6, 5)[:3], (1, 2, 3))
        self.assertEqual(out.pixel(6, 5)[3], 128, "half a pixel down is a half-weight row")
        self.assertEqual(out.pixel(4, 5)[3], 0)
        with self.assertRaises(sk.SmallError):
            sk.moved(image, 7, 0, (1, 2, 3))

    def test_the_trim_cuts_to_the_line_and_fills_the_notch_under_it(self):
        sheet = flat_frame(20, 120, (255, 255, 255))
        self.block(sheet, 0, 0, 20, 4, (0, 0, 0))          # ink above the line
        self.block(sheet, 0, 30, 20, 40, (10, 0, 0))       # ink under it, a notch between
        out = sk.trimmed(sheet, (5, 10, 5, 20, 0.0))
        self.assertEqual([out.pixel(7, y)[0] for y in (2, 19, 20, 29, 35, 50)], [255, 255, 10, 10, 10, 255])
        self.assertEqual([out.pixel(2, y)[0] for y in (2, 25)], [0, 255])

    def test_another_arrow_sheet_is_refused(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "glyph-schem-arrows.png"
            pngio.write(path, flat_frame(8, 8, (255, 255, 255)))
            with self.assertRaises(sk.SmallError):
                sk.ink_trim(path, "schm_larrow")

    def test_the_build_path_of_the_parchment_records_its_sheet(self):
        b = sk.button_named("char_schem_skills")
        with tempfile.TemporaryDirectory() as tmp:
            self.frames(Path(tmp), b, self.schem_frame)
            for name, image in zip((sk.PAPER_SHEET, sk.PAPER_PIECE, sk.PAPER_SLAB), self.parchment_sheets()):
                pngio.write(Path(tmp) / f"{name}.png", image)
            (Path(tmp) / f"{sk.PAPER_SLAB}.provenance.json").write_text('{"model": "m"}', encoding="utf-8")
            args = ARGS()
            args.pack, args.local_root, args.frames, args.sheets, args.sp_variant = Path(tmp) / "none", Path(tmp), Path(tmp), Path(tmp), "sp-b"
            parts, sources = sk.build_parts(args, [b])
            path = Path(tmp) / "part.png"
            pngio.write(path, parts[f"plate.{b.name}"])
            record = sk.record_of(f"plate.{b.name}", b, sources[f"plate.{b.name}"], path, args)
            source = record["source"]
            self.assertEqual((source["sheet"], source["frames"], source["paper"]["sheet"], source["slab"]["sheet"]), (f"{sk.PAPER_SHEET}.png", b.folder, f"{sk.PAPER_PIECE}.png", f"{sk.PAPER_SLAB}.png"))
            self.assertEqual(source["slab"]["generation"], {"model": "m"})
            self.assertIsNone(sk.record_of(f"glyph.{b.name}", b, sources[f"glyph.{b.name}"], path, args)["source"])


class TableTest(unittest.TestCase):
    def test_every_button_matches_its_manifest_row(self):
        manifest = {r["id"]: r for r in json.loads(sk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        for b in (*sk.SMALL, *sk.GENERATED):
            row = manifest[f"plate.{b.name}"]
            self.assertEqual(row["size"], list(b.master), b.name)
            self.assertEqual(row["source_arts"], [str(b.art)], b.name)
            self.assertEqual(b.folder, f"{b.art}-{b.folder.split('-', 1)[1]}", b.name)
            self.assertEqual(b.folder.split("-", 1)[1].lower(), b.name, b.name)

    def test_names_are_unique_and_the_families_are_known(self):
        names = [b.name for b in (*sk.SMALL, *sk.GENERATED)]
        self.assertEqual(len(names), len(set(names)))
        self.assertTrue(all(b.family in ("rect", "paper", "ink", "wedge", "dome") for b in sk.SMALL))
        self.assertEqual({b.name for b in sk.SMALL if b.family == "rect"}, {"spelltech_add", "spelltech_minus", "followerarrow_dwn", "followerarrow_up"})   # the pack frames kept
        self.assertEqual({b.name for b in sk.SMALL if b.family in ("paper", "ink", "wedge")}, {"char_schem_skills", "schm_larrow", "schm_rarrow", "followercycleleft", "followercycleright"})
        self.assertTrue(all(b.family == "codex" for b in sk.GENERATED))
        self.assertTrue(all("idle" in b.frames for b in (*sk.SMALL, *sk.GENERATED)))

    def test_build_kit_rows_cover_every_glyph_and_overlay(self):
        every = (*sk.SMALL, *sk.GENERATED)
        plates = {f"plate.{b.name}": {"anchor": "window", "used_by": ["G01"]} for b in every}
        rows = {r["id"]: r for r in build_kit.small_parts(plates)}
        for b in every:
            self.assertIn(f"glyph.{b.name}", rows)
            for state in ("hover", "pressed"):
                self.assertEqual(f"plate.{b.name}_{state}" in rows, state in b.frames, (b.name, state))
        self.assertTrue(all(r["status"] == "master" and r["provenance"].split(":")[1] == "small_kit" for r in rows.values()))
        self.assertTrue(rows["plate.sp_plus_pressed"]["provenance"].startswith("codex:") and rows["glyph.skiladdbut"]["provenance"].startswith("rule:"))

    def test_the_masters_stretch_a_frame_by_a_few_percent_at_most(self):
        # the masters are snapped to the 6 px grid in kit.json: the original's aspect and the master's differ by at most 12 % (a pack frame is 4 x the units, a Codex cell is cut at the original's aspect)
        for b in (*sk.SMALL, *sk.GENERATED):
            self.assertLess(abs((b.master[0] / b.units[0]) / (b.master[1] / b.units[1]) - 1.0), 0.12, b.name)

    def test_resampling_at_a_fractional_ratio_keeps_a_flat_colour_and_an_edge(self):
        frame = pngio.Image(116, 120, bytearray(116 * 120 * 4))
        for y in range(120):
            for x in range(57):
                frame.data[(y * 116 + x) * 4:(y * 116 + x) * 4 + 4] = bytes((100, 50, 20, 255))
        out = sk.resample(frame, 102, 108)
        self.assertEqual(out.pixel(10, 50), (100, 50, 20, 255))
        self.assertEqual(out.pixel(90, 50)[3], 0)
        mid = out.pixel(50, 50)
        self.assertTrue(0 < mid[3] < 255 and mid[:3] == (100, 50, 20))   # a half-covered pixel keeps the colour, not a darkened one

    def test_owner_of_a_part_id(self):
        self.assertEqual(sk.owner_of("plate.scrllup_hover").name, "scrllup")
        self.assertEqual(sk.owner_of("plate.sp_plus_pressed").name, "sp_plus")
        self.assertEqual(sk.owner_of("glyph.skiladdbut").name, "skiladdbut")
        self.assertEqual(sk.owner_of("plate.follow_scroll_up").name, "follow_scroll_up")

    def test_unknown_button_is_an_error(self):
        with self.assertRaises(sk.SmallError):
            sk.button_named("nope")

    def test_self_test_passes(self):
        self.assertEqual(sk.self_test(), 0)

GROUND = (255, 0, 255)


def lens_sheet(cell: int = 20, x0: int = 10, y0: int = 5, size: int = 300, dark=(30, 4, 4), light=(52, 5, 6)) -> pngio.Image:
    """A synthetic Codex lamp sheet: a flat magenta ground and a 14 x 14 checker of two dark reds whose first cell is at (x0, y0), `cell` px each (the first cell dark)."""
    image = pngio.Image(size, size, bytearray(bytes((*GROUND, 255)) * (size * size)))
    for cy in range(14):
        for cx in range(14):
            if abs(cx + 0.5 - 7) + abs(cy + 0.5 - 7) > 10:                 # the corner cells are the octagon's cut: the ground
                continue
            colour = dark if (cx + cy) % 2 == 0 else light
            for y in range(y0 + cy * cell, y0 + (cy + 1) * cell):
                for x in range(x0 + cx * cell, x0 + (cx + 1) * cell):
                    image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*colour, 255))
    return image


def lamp_frame() -> pngio.Image:
    """A synthetic original lamp frame 14 x 14: the checker of the original's colours, (x + y) even = dark."""
    image = pngio.Image(14, 14, bytearray(14 * 14 * 4))
    for y in range(14):
        for x in range(14):
            image.data[(y * 14 + x) * 4:(y * 14 + x) * 4 + 4] = bytes((*(sk.LAMP_DARK if (x + y) % 2 == 0 else sk.LAMP_LIGHT), 255))
    return image


class LampTest(unittest.TestCase):
    def test_lattice_lines_collapse_a_two_pixel_step_and_the_run_is_the_consistent_part(self):
        sums = [10] * 5 + [40] * 20 + [10] * 20 + [40] * 20 + [10] * 20 + [60] * 3
        lines = sk.lattice_lines(sums)
        self.assertEqual(lines[:3], [5.0, 25.0, 45.0])
        run = sk.lattice_run([2.0, *lines[:-1], 300.0], 3)           # a stray boundary at each end is not part of the run
        self.assertEqual(run, [5.0, 25.0, 45.0, 65.0])
        with self.assertRaises(sk.SmallError):
            sk.lattice_run([0.0, 20.0, 40.0], 14)

    def test_the_box_holds_exactly_fourteen_cells(self):
        self.assertEqual(sk.lamp_box(lens_sheet()), (10.0, 5.0, 290.0, 285.0))

    def test_the_cell_colours_are_read_from_cells_inside_the_octagon_only(self):
        sheet = lens_sheet()
        self.assertEqual(sk.lamp_colours(sheet, sk.lamp_box(sheet)), ((30, 4, 4), (52, 5, 6)))

    def test_octagon_is_the_originals_cut_symmetric_and_antialiased(self):
        cover = sk.lamp_octagon(48, 48)
        at = lambda x, y: cover[y * 48 + x]
        self.assertEqual((at(0, 0), at(47, 0), at(0, 47), at(47, 47)), (0.0, 0.0, 0.0, 0.0))
        self.assertEqual(at(24, 24), 1.0)
        self.assertEqual((at(24, 0), at(0, 24), at(47, 24), at(24, 47)), (1.0, 1.0, 1.0, 1.0))        # the flat sides touch the plate
        self.assertAlmostEqual(sum(cover) / (48 * 48), (196 - 4 * 0.5 * sk.LAMP_CUT ** 2) / 196, delta=0.003)
        self.assertTrue(all(cover[y * 48 + x] == cover[y * 48 + 47 - x] == cover[(47 - y) * 48 + x] for y in range(48) for x in range(48)))

    def test_the_lens_takes_the_originals_cell_colours_and_parity_and_hides_the_ground(self):
        part = sk.lamp_off(lens_sheet(), lamp_frame(), (48, 48))
        self.assertEqual(part.pixel(24, 24)[3], 255)
        self.assertEqual(part.pixel(0, 0)[3], 0)
        first = part.pixel(int(48 * 4.5 / 14), int(48 * 6.5 / 14))        # cell (4, 6), an even sum: the original's dark one
        second = part.pixel(int(48 * 3.5 / 14), int(48 * 6.5 / 14))      # cell (3, 6), odd: the light one
        self.assertLess(sum(first[:3]), sum(second[:3]))
        self.assertTrue(all(abs(a - b) <= 2 for a, b in zip(first[:3], sk.LAMP_DARK)) and all(abs(a - b) <= 2 for a, b in zip(second[:3], sk.LAMP_LIGHT)))
        self.assertTrue(all(not (p[0] - p[1] > 60 and p[2] - p[1] > 60) for p in (part.pixel(x, y) for x in range(48) for y in range(48) if part.pixel(x, y)[3] > 0)))   # no key colour leaks

    def test_a_lens_whose_first_cell_is_light_is_mirrored(self):
        part = sk.lamp_off(lens_sheet(dark=(52, 5, 6), light=(30, 4, 4)), lamp_frame(), (48, 48))
        first = part.pixel(int(48 * 4.5 / 14), int(48 * 6.5 / 14))
        second = part.pixel(int(48 * 3.5 / 14), int(48 * 6.5 / 14))
        self.assertLess(sum(first[:3]), sum(second[:3]))

    def test_the_gain_falls_with_the_distance_and_the_lit_lens_is_the_unlit_one_brighter_in_the_glow(self):
        self.assertGreater(sk.lamp_gain(0.0), sk.lamp_gain(3.0))
        self.assertGreater(sk.lamp_gain(3.0), sk.lamp_gain(6.0))
        self.assertGreater(sk.lamp_gain(7.0), 1.0)
        off = sk.lamp_off(lens_sheet(), lamp_frame(), (48, 48))
        on = sk.lamp_on(off, (14, 14))
        self.assertEqual(on.data[3::4], off.data[3::4])                      # the alpha is the unlit plate's
        mid = (int(48 * sk.LAMP_GLOW[1] / 14) * 48 + int(48 * sk.LAMP_GLOW[0] / 14)) * 4
        self.assertGreater(on.data[mid], off.data[mid] * 3)
        self.assertTrue(all(v <= 255 for v in on.data))

    def test_the_lamp_has_two_plates_and_no_glyph(self):
        names = [b.name for b in sk.LAMPS]
        self.assertEqual(names, ["hktshoff", "hktshon"])
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            pngio.write(root / "lamp.png", lens_sheet())
            frames = root / "frames"
            for b in sk.LAMPS:
                (frames / b.folder).mkdir(parents=True)
                pngio.write(frames / b.folder / "f0.png", lamp_frame())
            parts, sources = sk.lamp_parts(root, frames, list(sk.LAMPS))
            self.assertEqual(sorted(parts), ["plate.hktshoff", "plate.hktshon"])
            self.assertTrue(all((p.w, p.h) == (48, 48) for p in parts.values()))
            self.assertEqual(sources["plate.hktshon"].name, "lamp.png")
            self.assertEqual(sk.owner_of("plate.hktshon").name, "hktshon")
            with self.assertRaises(sk.SmallError):
                sk.lamp_parts(root / "none", frames, list(sk.LAMPS))

    def test_the_manifest_rows_of_the_lamps_match_the_buttons(self):
        rows = {r["id"]: r for r in json.loads(sk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        for b in sk.LAMPS:
            row = rows[f"plate.{b.name}"]
            self.assertEqual((row["size"], row["status"], row["source_arts"]), (list(b.master), "master", [str(b.art)]))
            self.assertNotIn(f"glyph.{b.name}", rows)


if __name__ == "__main__":
    unittest.main()
