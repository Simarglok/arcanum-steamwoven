"""ARC-UI-3204: tests of the college tab / skill-school button kit tool (the HD pack's frames cut to the ring's circle) on synthetic frames (no art)."""
from __future__ import annotations

import json
import math
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.menus import big_button_kit as bbk
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.controls import ring_kit as rk
from tools.steamwoven_ui.sheet import school_kit as sk
from tools.steamwoven_ui.checks import socket_check

TAB = sk.TABS[0]            # art 11, 24 x 24 units, master 84 x 84
HD = 96                     # pack pixels (4 per unit)
INSIDE, OUTSIDE = (200, 30, 30), (30, 200, 30)


def pack_frame(colour=INSIDE) -> pngio.Image:
    """A 96 x 96 pack frame: the colour inside the art's circle (a little wider than the cut), the old background (green) outside it."""
    circle = sk.circle_of(TAB)
    image = pngio.Image(HD, HD, bytearray(HD * HD * 4))
    for y in range(HD):
        for x in range(HD):
            inside = math.hypot(x + 0.5 - circle.cx * 4, y + 0.5 - circle.cy * 4) <= circle.cut * 4 - 1
            image.data[(y * HD + x) * 4:(y * HD + x) * 4 + 4] = bytes((*(colour if inside else OUTSIDE), 255))
    return image


def tree(folder: str, escape: bool = False) -> Path:
    """`<folder>/local/hd-packs/interface-redraw-4x/` with the three frames of TAB (idle red, pressed blue, hover yellow) and their index; returns `<folder>/local`."""
    local = Path(folder) / "local"
    pack = local / sk.PACK_DIR
    (pack / "interface").mkdir(parents=True)
    header = "screen\tkind\tart\tframe\tpath\tlegacy_w\tlegacy_h\thd_w\thd_h\tslice\talpha\treview\tsha12\n"
    rows = []
    for number, colour in ((0, INSIDE), (1, (30, 30, 200)), (2, (200, 200, 30))):
        pngio.write(pack / "interface" / f"{TAB.name}-f{number:03d}.png", pack_frame(colour))
        rows.append(f"x\tbuttons\t{TAB.name}\t{number}\t{'../../x.png' if escape else f'interface/{TAB.name}-f{number:03d}.png'}\t24\t24\t{HD}\t{HD}\ts\t\tunreviewed\tabc123def45{number}\n")
    (pack / "index.tsv").write_text(header + "".join(rows), encoding="utf-8")
    return local


class CircleTests(unittest.TestCase):
    def test_every_button_has_a_circle_in_the_viewers_table(self):
        for tab in sk.TABS:
            circle = sk.circle_of(tab)
            self.assertGreater(circle.radius, 10.0, tab.name)
            self.assertAlmostEqual(circle.trim, 0.4)
            self.assertAlmostEqual(circle.cx, circle.width / 2, delta=2.0, msg=tab.name)
        # The school tabs, (ARC-UI-3347) the ringed buttons of ring_kit, (ARC-UI-5204, ARC-UI-5203) the big round buttons of big_button_kit and (ARC-DEV-5668) the uncut layered buttons and the schematic window's.
        extra = set(sk.circles()) - {t.art for t in sk.TABS} - {r.art for r in rk.RINGS}
        self.assertEqual(extra, {b.art for b in bbk.BUTTONS} | {624, 625, 667, 668} | {6, 357})
        self.assertEqual(len(sk.circles()), 28 + 12 + len(extra))

    def test_the_reader_takes_every_kind_of_row_and_refuses_one_it_cannot_read(self):
        """ARC-DEV-5668: `Uncut` and `Shadowless` rows and arts named by a constant were passed by without a word."""
        def table(*rows: str) -> str:
            return "x\n    private static readonly Dictionary<int, Part> Parts = new()\n    {\n        // a remark\n" + "".join(f"        {row}\n" for row in rows) + "    };\n    [1] = nonsense,\n"
        read = sk.table_rows(table("[7] = new(24, 25, 12.1f, 11f, 10.5f),   // why", "[8] = new(24, 25, 12.1f, 11f, 10.5f, true, true),", "[9] = new Part(24, 25, 12.1f, 11f, 10.5f) with { Shadowless = true },",
                                   "[AreaMenuArtLayout.MoreArt] = new(24, 25, 12.1f, 11f, 10.5f, true),", "[AreaSchematicWindowLayout.AssembleArt] = new(24, 25, 12.1f, 11f, 10.5f),"), 0.4)
        self.assertEqual(set(read), {7, 8, 9, 668, 357})
        self.assertEqual(set(read.values()), {sk.Circle(24, 25, 12.1, 11.0, 10.5, 0.4)})
        for bad in ("[7] = new(24, 25, 12.1f, 11f),", "[7] = Tab(24),", "[Other.Art] = new(24, 25, 12.1f, 11f, 10.5f),", "[AreaMenuArtLayout.NoSuchArt] = new(24, 25, 12.1f, 11f, 10.5f),", "[7] = new(24, 25, 12.1f, 11f, 10.5f, Uncut: true),"):
            with self.assertRaises(sk.SchoolError, msg=bad):
                sk.table_rows(table("[5] = new(24, 25, 12.1f, 11f, 10.5f),", bad), 0.4)
        with self.assertRaises(sk.SchoolError):
            sk.table_rows(table("[5] = new(24, 25, 12.1f, 11f, 10.5f),", "[5] = new(24, 25, 12.1f, 11f, 10.5f),"), 0.4)
        with self.assertRaises(sk.SchoolError):
            sk.table_rows("no table", 0.4)

    def test_the_shadow_numbers_are_the_viewers(self):
        s = sk.shadow_of(sk.Circle(24, 24, 12, 12, 11.35, 0.4))      # 23.5 units across: the accepted numbers
        self.assertAlmostEqual(s.offset, 13 / 3.6, places=4)
        self.assertAlmostEqual(s.sigma, 16 / 3.6, places=4)
        self.assertAlmostEqual(s.strength, 0.7)

    def test_the_shadow_and_the_sheets_margin_grow_with_the_part(self):
        """ARC-UI-3348: the viewer's rule (`AreaKitRoundParts.Part.ShadowOffset`), read from its source."""
        travel = sk.circles()[813]
        s = sk.shadow_of(travel)
        self.assertAlmostEqual(s.offset, 13 / 3.6 * 2 * travel.cut / 23.5, places=4)
        self.assertAlmostEqual(s.sigma, 16 / 3.6 * 2 * travel.cut / 23.5, places=4)
        self.assertAlmostEqual(s.strength, 0.7)
        self.assertGreater(sk.margin_of(travel, (travel.width, travel.height))[0], s.offset + s.sigma)

    def test_a_button_with_a_shadow_of_its_own_is_read_from_the_viewers_table(self):
        circle = sk.circles()[338]
        self.assertEqual({sk.shadow_of(sk.circles()[art], art) for art in (338, 339, 340)}, {sk.Shadow(1.5, 1.5, 0.6)})
        self.assertAlmostEqual(sk.shadow_of(circle).offset, 13 / 3.6 * 2 * circle.cut / 23.5, places=4)    # without the art: the shared one
        self.assertEqual(sk.shadow_of(sk.circles()[11], 11), sk.Shadow(0.8, 0.5, 0.25))      # the sheet's pages (ARC-UI-6107)
        self.assertEqual(sk.shadow_of(sk.circles()[321], 321), sk.shadow_of(sk.circles()[321]))
        blank = sk.Image(39, 38, bytearray(39 * 38 * 4))
        self.assertNotEqual(sk.staged(blank, sk.circles()[6], (39, 38), 6).data, sk.staged(blank, sk.circles()[6], (39, 38)).data)   # a sheet shows the art's own
        head = "Dictionary<int, Shadow> OwnShadows = new()\n    {\n"
        self.assertEqual(sk.own_shadows(head + "        // a remark\n        [7] = new(1f, 2.5f, 0.5f),   // why\n    };\n"), {7: sk.Shadow(1.0, 2.5, 0.5)})
        for bad in (head + "        [7] = new(1f, 2.5f),\n    };\n", "no table"):
            with self.assertRaises(sk.SchoolError, msg=bad):
                sk.own_shadows(bad)

    def test_coverage_is_one_inside_zero_outside_and_half_on_the_edge(self):
        circle = sk.circle_of(TAB)
        master = sk.master_of(TAB.name)
        mx = master[0] / circle.width
        centre = (circle.cx * mx, circle.cy * mx)
        self.assertEqual(sk.coverage(circle, master, *centre), 1.0)
        self.assertEqual(sk.coverage(circle, master, centre[0] + circle.cut * mx + 2, centre[1]), 0.0)
        self.assertAlmostEqual(sk.coverage(circle, master, centre[0] + circle.cut * mx, centre[1]), 0.5, places=3)

    def test_the_shadow_lies_lower_right_and_never_under_the_part(self):
        circle = sk.circle_of(TAB)
        under = sk.shadow_alpha(circle, circle.cx, circle.cy, 0.3)
        lower_right = sk.shadow_alpha(circle, circle.cx + circle.cut + 1.0, circle.cy + circle.cut + 1.0, 0.3)
        upper_left = sk.shadow_alpha(circle, circle.cx - circle.cut - 1.0, circle.cy - circle.cut - 1.0, 0.3)
        self.assertEqual(under, 0.0)
        self.assertGreater(lower_right, upper_left * 3)
        self.assertLessEqual(lower_right, sk.shadow_of(circle).strength)


class PartTests(unittest.TestCase):
    def test_the_old_background_never_reaches_the_edge(self):
        circle = sk.circle_of(TAB)
        part = sk.round_part(pack_frame(), circle, sk.master_of(TAB.name))
        for y in range(part.h):
            for x in range(part.w):
                k = (y * part.w + x) * 4
                if part.data[k + 3]:
                    self.assertGreater(part.data[k], 150, (x, y))       # red
                    self.assertLess(part.data[k + 1], 90, (x, y))       # no green of the old background

    def test_extruded_carries_the_inside_colour_outwards_and_leaves_the_inside_alone(self):
        circle = sk.circle_of(TAB)
        frame = pack_frame()
        out = sk.extruded(frame, circle)
        cx, cy = circle.cx * 4, circle.cy * 4
        rx = circle.cut * 4
        inner = 1.0 - sk.EXTRUDE_PX / rx
        for y in range(HD):
            for x in range(HD):
                d = math.hypot(x + 0.5 - cx, y + 0.5 - cy) / rx
                k = (y * HD + x) * 4
                if d <= inner:
                    self.assertEqual(out.data[k:k + 3], frame.data[k:k + 3])      # untouched inside
                else:
                    self.assertEqual(tuple(out.data[k:k + 3]), INSIDE, (x, y))     # the old background is gone

    def test_the_part_is_round_cut_smooth_and_at_the_masters_size(self):
        circle, master = sk.circle_of(TAB), sk.master_of(TAB.name)
        part = sk.round_part(pack_frame(), circle, master)
        self.assertEqual((part.w, part.h), master)
        alpha = lambda x, y: part.data[(y * part.w + x) * 4 + 3]
        self.assertEqual(alpha(master[0] // 2, master[1] // 2), 255)
        self.assertEqual(alpha(0, 0), 0)
        self.assertEqual(alpha(master[0] - 1, 0), 0)
        partial = {part.data[i] for i in range(3, len(part.data), 4)} - {0, 255}
        self.assertGreater(len(partial), 8)                              # an even smoothed edge, not a staircase

    def test_a_frame_of_another_aspect_is_stretched_to_the_master(self):
        circle = sk.circle_of(next(t for t in sk.TABS if t.name == "anatomical_but"))        # 32 x 31 art on a 114 x 114 master
        master = sk.master_of("anatomical_but")
        frame = pngio.Image(128, 124, bytearray(bytes((90, 120, 150, 255)) * (128 * 124)))
        part = sk.round_part(frame, circle, master)
        self.assertEqual((part.w, part.h), master)
        mx, my = master[0] / circle.width, master[1] / circle.height
        self.assertEqual(part.data[(int(circle.cy * my) * part.w + int(circle.cx * mx)) * 4 + 3], 255)

    def test_the_three_states_are_the_three_pack_frames_and_the_glyph_is_empty(self):
        with tempfile.TemporaryDirectory() as folder:
            parts = sk.tab_parts(tree(folder), TAB)
        self.assertEqual(set(parts), {f"plate.{TAB.name}", f"glyph.{TAB.name}", f"plate.{TAB.name}_hover", f"plate.{TAB.name}_pressed"})
        master = sk.master_of(TAB.name)
        centre = ((master[1] // 2) * master[0] + master[0] // 2) * 4
        self.assertEqual(tuple(parts[f"plate.{TAB.name}"].data[centre:centre + 3]), INSIDE)
        self.assertEqual(tuple(parts[f"plate.{TAB.name}_pressed"].data[centre:centre + 3]), (30, 30, 200))     # frame 1
        self.assertEqual(tuple(parts[f"plate.{TAB.name}_hover"].data[centre:centre + 3]), (200, 200, 30))       # frame 2
        self.assertFalse(any(parts[f"glyph.{TAB.name}"].data[3::4]))
        for image in parts.values():
            self.assertEqual((image.w, image.h), master)


def short_frame() -> pngio.Image:
    """`pack_frame` with a transparent strip of 4 px on the right inside the circle (garbage colour hidden under it), as the three pack frames of ARC-UI-4219 have."""
    image = pack_frame()
    for y in range(HD):
        for x in range(HD - 4, HD):
            image.data[(y * HD + x) * 4:(y * HD + x) * 4 + 4] = bytes((0, 0, 255, 0))
    return image


class ShortAlphaTests(unittest.TestCase):
    def test_the_three_buttons_of_the_task_and_no_other(self):
        self.assertEqual(sk.SHORT_ALPHA, {"s_air", "s_divination", "s_phantasm"})

    def test_filled_covers_the_circle_with_the_colour_inwards_and_leaves_the_rest(self):
        circle, frame = sk.circle_of(TAB), short_frame()
        out = sk.filled(frame, circle)
        y = round(circle.cy * 4)
        x = HD - 2
        self.assertEqual(tuple(out.data[(y * HD + x) * 4:(y * HD + x) * 4 + 4]), (*INSIDE, 255))
        self.assertEqual(out.data[3], 255)                                        # the synthetic corner is opaque and stays
        centre = (y * HD + round(circle.cx * 4)) * 4
        self.assertEqual(out.data[centre:centre + 4], frame.data[centre:centre + 4])
        self.assertEqual(frame.data[(y * HD + x) * 4 + 3], 0)                     # the input is not changed

    def test_filled_refuses_a_frame_with_nothing_to_take_a_colour_from(self):
        with self.assertRaises(sk.SchoolError):
            sk.filled(pngio.Image(HD, HD, bytearray(HD * HD * 4)), sk.circle_of(TAB))

    def test_a_short_pack_frame_is_centred_only_for_a_button_of_the_list(self):
        circle, master = sk.circle_of(TAB), sk.master_of(TAB.name)
        part = socket_check.Socketed(f"plate.{TAB.name}", (circle.width, circle.height), circle, False)
        with tempfile.TemporaryDirectory() as folder:
            local = tree(folder)
            for number in (0, 1, 2):
                pngio.write(local / sk.PACK_DIR / "interface" / f"{TAB.name}-f{number:03d}.png", short_frame())
            kept = sk.tab_parts(local, TAB)
            with mock.patch.object(sk, "SHORT_ALPHA", frozenset({TAB.name})):
                mended = sk.tab_parts(local, TAB)
        for ident in (f"plate.{TAB.name}", f"plate.{TAB.name}_hover", f"plate.{TAB.name}_pressed"):
            self.assertGreater(math.hypot(*socket_check.centre_offset(part, kept[ident])), socket_check.CENTRE_LIMIT, ident)
            self.assertLess(math.hypot(*socket_check.centre_offset(part, mended[ident])), 0.01, ident)
        got, whole = mended[f"plate.{TAB.name}"].data, sk.round_part(pack_frame(), circle, master).data
        self.assertEqual(got[3::4], whole[3::4])                                  # the analytic alpha alone
        self.assertTrue(all(got[k:k + 3] == whole[k:k + 3] for k in range(0, len(got), 4) if got[k + 3]))   # no hidden colour shows


class PackTests(unittest.TestCase):
    def test_a_missing_index_or_frame_is_a_school_error(self):
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaises(sk.SchoolError):
                sk.pack_path(Path(folder), TAB.name, 0)
            local = tree(folder)
            with self.assertRaises(sk.SchoolError):
                sk.pack_path(local, TAB.name, 7)
            with self.assertRaises(sk.SchoolError):
                sk.pack_path(local, "no_such_art", 0)
            (local / sk.PACK_DIR / "interface" / f"{TAB.name}-f000.png").write_bytes(b"not a png")
            with self.assertRaises(sk.SchoolError):
                sk.read_pack(local, TAB.name, 0)

    def test_a_pack_frame_of_another_aspect_is_refused(self):
        wide = pngio.Image(128, 96, bytearray(128 * 96 * 4))
        with self.assertRaises(sk.SchoolError):
            sk.check_aspect(TAB, wide, "idle")
        sk.check_aspect(TAB, pack_frame(), "idle")

    def test_an_index_that_points_outside_the_pack_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            local = tree(folder, escape=True)
            with self.assertRaises(sk.SchoolError):
                sk.pack_path(local, TAB.name, 0)

    def test_the_record_names_the_pack_frame_it_was_cut_from(self):
        with tempfile.TemporaryDirectory() as folder:
            local = tree(folder)
            parts = sk.tab_parts(local, TAB)
            out = Path(folder) / "out"
            out.mkdir()
            records = {}
            for ident, image in parts.items():
                path = out / f"{ident}.png"
                pngio.write(path, image)
                records[ident] = sk.record_of(local, TAB, ident, path, image)
        idle = records[f"plate.{TAB.name}"]
        self.assertEqual(idle["source"], "pack")
        (key, source), = idle["sources"].items()
        self.assertTrue(key.endswith(f"{TAB.name}-f000"))
        self.assertEqual(len(source["sha256"]), 64)
        self.assertEqual(source["index_sha12"], "abc123def450")
        self.assertIn("f001", next(iter(records[f"plate.{TAB.name}_pressed"]["sources"])))
        self.assertIn("f002", next(iter(records[f"plate.{TAB.name}_hover"]["sources"])))
        self.assertTrue(records[f"glyph.{TAB.name}"]["empty"])
        self.assertEqual(records[f"glyph.{TAB.name}"]["sources"], {})


class CodexFixTests(unittest.TestCase):
    """The three symbols the pack reads wrongly are redrawn by Codex on the pack frame; the redrawn frame is registered back onto the pack frame's geometry."""

    def test_the_prompts_are_ascii_say_the_symbol_and_the_idle_sample_only_for_the_states(self):
        for name in sk.CODEX_SYMBOLS:
            idle, hover = sk.codex_prompt(name, "idle"), sk.codex_prompt(name, "hover")
            self.assertTrue(idle.isascii() and hover.isascii())
            self.assertIn(sk.CODEX_SYMBOLS[name], idle)
            self.assertNotIn("Image 3", idle)
            self.assertIn("Image 3", hover)
            self.assertIn("same symbol", idle.lower())

    @staticmethod
    def generated_of(sent: pngio.Image, big: float, pad: int = 20) -> pngio.Image:
        """A 'generated' image: the sent picture `big` times larger on the flat ground with `pad` px more ground round it."""
        w = int(sent.w * big)
        out = pngio.Image(w + 2 * pad, w + 2 * pad, bytearray(bytes((*sk.CODEX_GROUND, 255)) * ((w + 2 * pad) ** 2)))
        for y in range(w):
            for x in range(w):
                sx, sy = min(sent.w - 1, int(x / big)), min(sent.h - 1, int(y / big))
                o = ((y + pad) * out.w + x + pad) * 4
                out.data[o:o + 4] = sent.data[(sy * sent.w + sx) * 4:(sy * sent.w + sx) * 4 + 4]
        return out

    def test_a_registered_copy_matches_the_frame_and_a_shift_moves_it(self):
        circle = sk.circle_of(TAB)
        frame = pack_frame()
        sent = sk.staged_input(frame, circle)
        cx, cy, r = sk.disc_of_image(sent)
        self.assertAlmostEqual(r, circle.cut * sk.CODEX_SCALE, delta=3.0)
        placed = sk.placed_frame(self.generated_of(sent, 1.0), circle, (frame.w, frame.h))
        self.assertEqual((placed.w, placed.h), (HD, HD))
        at = lambda image, x, y: tuple(image.data[(y * HD + x) * 4:(y * HD + x) * 4 + 3])
        self.assertEqual(at(placed, HD // 2, HD // 2), INSIDE)
        self.assertEqual(at(placed, 30, 40), INSIDE)                                    # an off-centre pixel of the dome
        # a frame with one green pixel: a shift of (+1, 0) shows the pixel one place to the left
        marked = pack_frame()
        marked.data[(48 * HD + 50) * 4:(48 * HD + 50) * 4 + 3] = bytes((0, 0, 255))
        generated = self.generated_of(sk.staged_input(marked, circle), 1.0)
        plain = sk.placed_frame(generated, circle, (HD, HD))
        moved = sk.placed_frame(generated, circle, (HD, HD), (1, 0))
        self.assertGreater(plain.data[(48 * HD + 50) * 4 + 2], moved.data[(48 * HD + 50) * 4 + 2])
        self.assertGreater(moved.data[(48 * HD + 49) * 4 + 2], plain.data[(48 * HD + 49) * 4 + 2])

    def test_a_generated_image_that_kept_no_framing_or_no_disc_is_refused(self):
        circle = sk.circle_of(TAB)
        sent = sk.staged_input(pack_frame(), circle)
        with self.assertRaises(sk.SchoolError):
            sk.placed_frame(self.generated_of(sent, 1.0, pad=150), circle, (HD, HD))   # the button came back much smaller on a wider canvas
        flat = pngio.Image(200, 200, bytearray(bytes((*sk.CODEX_GROUND, 255)) * 40000))
        with self.assertRaises(sk.SchoolError):
            sk.disc_of_image(flat)                                                      # no button at all
        wide = pngio.Image(200, 200, bytearray(bytes((*sk.CODEX_GROUND, 255)) * 40000))
        for y in range(80, 120):
            for x in range(20, 180):
                wide.data[(y * 200 + x) * 4:(y * 200 + x) * 4 + 3] = bytes((200, 30, 30))
        with self.assertRaises(sk.SchoolError):
            sk.disc_of_image(wide)                                                      # a wide bar is no disc

    def test_the_states_of_a_button_are_aligned_onto_the_idle_symbol(self):
        circle = sk.circle_of(TAB)

        def with_cross(dx: int, dy: int) -> pngio.Image:
            image = pack_frame()
            for y in range(36, 60):
                for x in range(42, 54):
                    image.data[((y + dy) * HD + x + dx) * 4:((y + dy) * HD + x + dx) * 4 + 3] = bytes((3, 3, 3))
            return image
        self.assertEqual(sk.aligned_shift(with_cross(0, 0), with_cross(0, 0), circle), (0, 0))
        self.assertEqual(sk.aligned_shift(with_cross(0, 0), with_cross(2, 1), circle), (2, 1))      # the state's symbol stands 2 right and 1 down: `placed_frame` samples it 2 right and 1 down of each pixel

    def test_a_redrawn_frame_replaces_the_pack_frame_and_the_record_says_codex(self):
        name = "s_nature"
        tab = sk.tab_named(name)
        with tempfile.TemporaryDirectory() as folder:
            local = Path(folder) / "local"
            local_root = local / "steamwoven-ui"
            pack = local / sk.PACK_DIR
            (pack / "interface").mkdir(parents=True)
            header = "screen\tkind\tart\tframe\tpath\tlegacy_w\tlegacy_h\thd_w\thd_h\tslice\talpha\treview\tsha12\n"
            rows = []
            for number in range(3):
                pngio.write(pack / "interface" / f"{name}-f{number:03d}.png", pack_frame())
                rows.append(f"x\tbuttons\t{name}\t{number}\tinterface/{name}-f{number:03d}.png\t24\t24\t{HD}\t{HD}\ts\t\tunreviewed\tabc123def45{number}\n")
            (pack / "index.tsv").write_text(header + "".join(rows), encoding="utf-8")
            placed = sk.codex_dirs(local_root)[2]
            placed.mkdir(parents=True)
            pngio.write(placed / f"{name}-f0.png", pack_frame((0, 200, 0)))      # a green redrawn idle frame
            self.assertIsNone(sk.fixed_frame(local_root, name, 0))                # only the idle is redrawn: the button is never half redrawn
            pngio.write(placed / f"{name}-f1.png", pack_frame((0, 0, 200)))
            pngio.write(placed / f"{name}-f2.png", pack_frame((200, 0, 200)))
            self.assertIsNotNone(sk.fixed_frame(local_root, name, 0))
            self.assertIsNone(sk.fixed_frame(local_root, "s_air", 0))             # not one of the three
            parts = sk.tab_parts(local, tab, local_root)
            master = sk.master_of(name)
            k = ((master[1] // 2) * master[0] + master[0] // 2) * 4
            self.assertEqual(tuple(parts[f"plate.{name}"].data[k:k + 3]), (0, 200, 0))          # idle: redrawn
            self.assertEqual(tuple(parts[f"plate.{name}_pressed"].data[k:k + 3]), (0, 0, 200))   # pressed: redrawn (frame 1)
            self.assertEqual(tuple(parts[f"plate.{name}_hover"].data[k:k + 3]), (200, 0, 200))   # hover: redrawn (frame 2)
            out = Path(folder) / "o.png"
            pngio.write(out, parts[f"plate.{name}"])
            self.assertEqual(sk.record_of(local, tab, f"plate.{name}", out, parts[f"plate.{name}"], local_root)["source"], "codex")
            self.assertEqual(sk.record_of(local, tab, f"plate.{name}_hover", out, parts[f"plate.{name}"], local_root)["source"], "codex")


class DataTests(unittest.TestCase):
    def test_names_and_arts_are_unique_and_every_button_has_a_sized_plate_row(self):
        self.assertEqual(len({t.name for t in sk.TABS}), 28)
        self.assertEqual(len({t.art for t in sk.TABS}), 28)
        for tab in sk.TABS:
            circle, master = sk.circle_of(tab), sk.master_of(tab.name)
            self.assertAlmostEqual(master[0] / master[1], circle.width / circle.height, delta=0.12, msg=tab.name)

    def test_the_manifest_rows_of_the_slice(self):
        manifest = json.loads(sk.MANIFEST.read_text(encoding="utf-8"))
        rows = {p["id"]: p for p in manifest["parts"]}
        for tab in sk.TABS:
            for ident in (f"plate.{tab.name}", f"glyph.{tab.name}", f"plate.{tab.name}_hover", f"plate.{tab.name}_pressed"):
                self.assertIn(ident, rows)
                self.assertEqual(rows[ident]["provenance"], f"rule:{'school_kit' if ident.startswith('glyph.') else 'school_draw'}:{ident}")
                self.assertEqual(rows[ident]["status"], "master")

    def test_a_group_filter_and_a_wrong_name_are_refused(self):
        self.assertEqual(len(sk.tabs_of("college")), 16)
        self.assertEqual(len(sk.tabs_of("school")), 12)
        with self.assertRaises(sk.SchoolError):
            sk.tabs_of("nope")
        with self.assertRaises(sk.SchoolError):
            sk.tab_named("nope")



class ViewerTableTests(unittest.TestCase):
    def test_the_viewers_round_faces_are_this_tools_buttons_art_for_art(self):
        """ARC-UI-3320: `SteamwovenKitTable.RoundFaces` (the composer) names the plate of each of the 28 arts as this tool's table and the manifest do."""
        import re
        source = (sk.UI_TOOLS.parents[1] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        block = source[source.index("RoundFaces { get; }"):]
        block = block[:block.index("};")]
        viewer = {int(art): name for art, name in re.findall(r'\[(\d+)\] = "plate\.([a-z_]+)"', block)}
        self.assertEqual({tab.art: tab.name for tab in sk.TABS}, viewer)
        manifest = {part["id"] for part in json.loads(sk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        for name in viewer.values():
            for suffix in ("", "_hover", "_pressed"):
                self.assertIn(f"plate.{name}{suffix}", manifest)
            self.assertIn(f"glyph.{name}", manifest)


if __name__ == "__main__":
    unittest.main()
