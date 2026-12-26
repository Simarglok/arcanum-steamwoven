"""ARC-UI-3278: tests of popup_kit.py on synthetic arts (no original art is read)."""
from __future__ import annotations

import json
import math
import dataclasses
import tempfile
import types
import unittest
from unittest import mock
from pathlib import Path

from tools.steamwoven_ui import popup_kit, pngio

BRASS = {"tone": [140.0, 106.0, 58.0], "grain_sd": 3.0, "sha256": {}}


def synthetic(w: int = 40, h: int = 24) -> pngio.Image:
    """Iron, a brass frame round a dark window, a transparent corner."""
    img = pngio.Image.blank(w, h, (60, 60, 60, 255))

    def fill(x0, y0, x1, y1, rgba):
        for y in range(y0, y1):
            for x in range(x0, x1):
                img.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes(rgba)
    fill(4, 4, 36, 20, (180, 140, 50, 255))
    fill(8, 8, 32, 16, (0, 0, 6, 255))
    fill(0, 0, 6, 3, (0, 0, 0, 0))
    return img


class PopupKitTests(unittest.TestCase):
    def test_every_spec_has_a_manifest_row_of_a_grid_size(self):
        rows = {r["id"]: r for r in json.loads(popup_kit.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        self.assertEqual(len(popup_kit.SPECS), 16)         # 128 is unused: no part (#3307); the three option plates of #3279
        for spec in popup_kit.SPECS:
            row = rows[spec.ident]
            self.assertEqual(row["source_arts"], ["file:optionminibackground" if spec.art == "x" else spec.art])
            self.assertEqual(row["status"], "master")
            self.assertEqual(row["provenance"], popup_kit.provenance_of(spec.ident))
            self.assertTrue(all(side % popup_kit.GRID == 0 for side in row["size"]), spec.ident)

    def test_pack_first_where_a_frame_exists(self):
        by = popup_kit.BY_ID
        self.assertEqual(sorted(s.art for s in popup_kit.SPECS if not s.pack), ["291", "292", "565", "671", "688", "826"])
        self.assertTrue(all(s.compose for s in popup_kit.SPECS if not s.pack), "an art without a frame of its own is composed from pack frames")
        self.assertEqual(popup_kit.provenance_of("hardware.mess_rot"), "pack:popup_kit:hardware.mess_rot")
        self.assertEqual(popup_kit.provenance_of("hardware.broadcast_rot"), "pack:popup_kit:hardware.broadcast_rot")
        self.assertIn("pack-first", popup_kit.note_of("hardware.trap_rot"))
        self.assertIn("composed", popup_kit.note_of("hardware.broadcast_rot"))
        self.assertNotIn("hardware.skill_ro", by)
        self.assertTrue(by["hardware.skill_rot"].stone_wells and by["hardware.magickweapon_rot"].stone_wells)

    def test_pack_master_takes_the_frame_and_the_originals_alpha(self):
        original = synthetic()
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot", pack="x/test")
        frame = pngio.Image.blank(160, 96, (70, 60, 50, 255))            # 4 times the original; a pack frame with its own wrong alpha
        for y in range(4 * 4, 20 * 4):                                    # its brass frame lies where the original's does
            for x in range(4 * 4, 36 * 4):
                frame.data[(y * 160 + x) * 4:(y * 160 + x) * 4 + 4] = bytes((180, 140, 50, 255))
        for y in range(0, 12):
            for x in range(0, 24):
                frame.data[(y * 160 + x) * 4:(y * 160 + x) * 4 + 4] = bytes((255, 0, 255, 255))   # the pack covers the hole with magenta: it must not show
        image, extra = popup_kit.pack_master(spec, frame, original, (144, 84))
        self.assertEqual(image.pixel(1, 1)[3], 0, "the alpha is the original's")
        self.assertEqual(image.pixel(100, 60)[3], 255)
        self.assertEqual(image.pixel(72, 14)[0] > 150, True, "the pack's brass is kept")
        self.assertEqual(extra["pack_scale"], 4)
        self.assertEqual(popup_kit.gates(spec, image, (144, 84), original, rule_build=False), [])
        with self.assertRaises(popup_kit.KitError):
            popup_kit.pack_master(spec, pngio.Image.blank(100, 50, (1, 1, 1, 255)), original, (144, 84))

    def test_a_pack_frame_that_moves_the_window_is_refused(self):
        original = synthetic()                                            # brass frame x 4..36, y 4..20
        frame = pngio.Image.blank(160, 96, (60, 60, 60, 255))
        for y in range(4 * 4 + 24, 20 * 4):                               # the pack's frame lies 6 px lower than the original's: a bigger shift than the tolerance
            for x in range(4 * 4, 36 * 4):
                frame.data[(y * 160 + x) * 4:(y * 160 + x) * 4 + 4] = bytes((180, 140, 50, 255))
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot", pack="x/test")
        with self.assertRaises(popup_kit.KitError):
            popup_kit.pack_master(spec, frame, original, (144, 84))

    def test_pack_master_leaves_the_callers_frame_and_repairs_the_edge(self):
        original = synthetic()
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot", pack="x/test")
        frame = pngio.Image.blank(160, 96, (70, 60, 50, 255))
        for y in range(4 * 4, 20 * 4):
            for x in range(4 * 4, 36 * 4):
                frame.data[(y * 160 + x) * 4:(y * 160 + x) * 4 + 4] = bytes((180, 140, 50, 255))
        before = bytes(frame.data)
        image, _ = popup_kit.pack_master(spec, frame, original, (144, 84))
        self.assertEqual(bytes(frame.data), before)
        for y in range(0, 14):                                   # beside the hole no pixel is opaque black (the colour of a pack frame's open place)
            for x in range(0, 30):
                p = image.pixel(x, y)
                self.assertFalse(p[3] == 255 and sum(p[:3]) < 30, (x, y, p))

    def test_build_dry_run_writes_nothing_and_a_missing_pack_frame_is_an_error(self):
        with tempfile.TemporaryDirectory() as tmp:
            local = Path(tmp)
            spec = popup_kit.BY_ID["hardware.mess_rot"]
            folder = local / "census" / "frames" / f"{spec.art}-{spec.name}"
            folder.mkdir(parents=True)
            original = pngio.Image.blank(410, 107, (60, 60, 60, 255))
            pngio.write(folder / "f0.png", original)
            pack = local / "pack"
            args = types.SimpleNamespace(local_root=local, frames=None, pack=pack, alt_dir=None, tone=None, only=spec.ident, dry_run=True)
            with mock.patch.object(popup_kit, "brass_material", return_value=BRASS):
                with self.assertRaises(popup_kit.KitError) as ctx:          # no pack frame on disk
                    popup_kit.cmd_build(args)
                self.assertIn("pack", str(ctx.exception))
                same = types.SimpleNamespace(local_root=local, frames=None, pack=pack, alt_dir=local / "masters", only=spec.ident, dry_run=True)
                with self.assertRaises(popup_kit.KitError) as ctx:          # the alternative must not overwrite the masters
                    popup_kit.cmd_build(same)
                self.assertIn("alt-dir", str(ctx.exception))
            self.assertFalse((local / "masters").exists())

    def test_pack_master_gives_the_originals_tone_and_stone_back(self):
        original = synthetic()
        for y in range(10, 14):                                  # the original's slot: dark stone, not black
            for x in range(10, 14):
                original.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 4] = bytes((44, 40, 48, 255))
        frame = pngio.Image.blank(160, 96, (70, 60, 50, 255))
        for y in range(4 * 4, 20 * 4):
            for x in range(4 * 4, 36 * 4):
                frame.data[(y * 160 + x) * 4:(y * 160 + x) * 4 + 4] = bytes((180, 140, 50, 255))
        for y in range(8 * 4, 16 * 4):                           # the pack paints the window and the slot black
            for x in range(8 * 4, 32 * 4):
                frame.data[(y * 160 + x) * 4:(y * 160 + x) * 4 + 4] = bytes((0, 0, 0, 255))
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot", pack="x/test", wells=((10, 10, 14, 14),), stone_wells=True, fills=((9, 9, 12, 10, (30, 30, 32)),))
        image, extra = popup_kit.pack_master(spec, frame, original, (144, 84))
        self.assertEqual(image.pixel(72, 42)[:3], (0, 0, 6), "the window takes the original's own tone (0, 0, 6) back from the pack's black")
        r, g, b, a = image.pixel(43, 43)
        self.assertTrue(40 <= r <= 48 and a == 255, f"the slot has the original's stone: {(r, g, b)}")
        self.assertEqual(image.pixel(36, 33)[:3], (30, 30, 32), "a fill box takes its flat colour")
        self.assertIn("window_tone", extra)

    def test_the_option_plates_lose_the_rings_and_keep_the_rest(self):
        pack_plate, plain, ring = (90, 70, 40, 255), (30, 30, 34, 255), (250, 200, 90)
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            folder = root / "interface" / "menus" / "panels"
            folder.mkdir(parents=True)
            plate = pngio.Image.blank(852, 224, pack_plate)
            for y in range(224):
                for x in range(852):
                    for cx in (popup_kit.RING_L, popup_kit.RING_R):           # the painted ring: 15.4 wide, 15.9 high (half axes), 1.6 thick
                        dx, dy = (x + 0.5) / 4 - cx, (y + 0.5) / 4 - popup_kit.RING_Y
                        if math.hypot(dx / 15.4, dy / 15.9) <= 1.0 and math.hypot(dx / 13.8, dy / 14.3) >= 1.0:
                            plate.data[(y * 852 + x) * 4:(y * 852 + x) * 4 + 3] = bytes(ring)
            pngio.write(folder / "optionslider-f000.png", plate)
            pngio.write(folder / "optionminibackground-f000.png", pngio.Image.blank(852, 224, plain))
            spec = popup_kit.BY_ID["hardware.optionslider"]
            original = pngio.Image.blank(213, 56, (60, 50, 40, 255))
            frame = popup_kit.compose_frame(spec, root, original)
            left = [(x, y) for y in range(224) for x in range(852) if frame.pixel(x, y)[0] > 100]
            self.assertEqual(left, [], "no pixel of the painted rings is left")
            self.assertEqual(frame.pixel(82, 143)[:3], plain[:3], "the plain plate's machinery stands where the ring was")
            for x, y in ((150, 143), (400, 140), (706, 143), (400, 20), (848, 100)):
                self.assertEqual(frame.pixel(x, y), pack_plate, f"the fittings, the field and the frame stay the pack's: {(x, y)}")
            before = bytes(frame.data)
            master, extra = popup_kit.pack_master(spec, frame, original, (768, 204), [200.0, 160.0, 90.0])
            self.assertEqual(bytes(frame.data), before)
            self.assertNotIn("brass_gain", extra, "the plate keeps the pack's colours")
            self.assertEqual(master.pixel(384, 130)[:3], pack_plate[:3])
            self.assertLess(master.pixel(384, 40)[0], 70, "behind the label the plate has the original's tone (#5701)")
            self.assertEqual(popup_kit.gates(spec, master, (768, 204), original, rule_build=False), [])

    def test_the_rows_of_the_list_panels_stand_on_the_originals_places(self):
        """#5806: a pack frame with its rows where the old pack drew them (565: the left ends 3 px too far right) fails the gate as it is and passes with the recipe's moves; the iron outside the rows stays the pack's."""
        spec = dataclasses.replace(popup_kit.BY_ID["hardware.sleep_base"], tone="pack")
        x0, x1, y0, pitch, count, height = spec.rows[0]
        iron, rim, dark = (44, 42, 40, 255), (80, 76, 70, 255), (14, 14, 14, 255)
        off = (0.25, 0.0, 0.0, 0.25)
        frame = pngio.Image.blank(908, 608, iron)
        for r in range(count):
            left, top, right, bottom = (round(v * 4) for v in (x0 + 3, y0 + r * pitch - off[r], x1, y0 + r * pitch + height - off[r]))
            for y in range(top - 3, bottom + 3):
                for x in range(left - 3, right + 3):
                    frame.data[(y * 908 + x) * 4:(y * 908 + x) * 4 + 4] = bytes(dark if left <= x < right and top <= y < bottom else rim)
        original = pngio.Image.blank(227, 152, (40, 40, 40, 255))
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp) / "interface" / "world-map" / "panels"
            folder.mkdir(parents=True)
            pngio.write(folder / "sleep_base-f000.png", frame)
            moved = popup_kit.compose_frame(spec, Path(tmp), original)
        for r, edges in enumerate(popup_kit.recess_edges(moved, (227, 152), spec.rows[0])):
            top = y0 + r * pitch
            for got, want in zip(edges, (x0, top, x1, top + height)):
                self.assertAlmostEqual(got, want, delta=0.2)
        outside = [(x, y) for y in range(0, 608, 5) for x in range(0, 908, 5) if not any(y0 + r * pitch - 2 <= y / 4 < y0 + r * pitch + height + 2 for r in range(count))]
        self.assertTrue(all(moved.pixel(x, y) == frame.pixel(x, y) for x, y in outside))
        self.assertEqual(popup_kit.gates(spec, moved, (908, 608), original, rule_build=False), ["size 908x608 is not on the 6 px grid"])
        self.assertEqual(sum("the left edge of the recessed row" in f for f in popup_kit.gates(spec, frame, (908, 608), original, rule_build=False)), count)

    def test_the_follower_menu_is_the_sleep_frames_right_end_with_its_rims(self):
        """#5802: 826 comes from the pack's Sleep frame unsqueezed: the rows on the original's places, the iron 1:1 from 91 px further right, the bottom rim 4 px higher, the left rim at the left and, turned, along the top."""
        spec = popup_kit.BY_ID["hardware.follwercomandmenu"]
        x0, x1, y0, pitch, count, height = popup_kit.SLEEP_ROWS
        rim, dark, light, low, corner = (80, 76, 70, 255), (14, 14, 14, 255), (127, 127, 127, 255), (16, 16, 16, 255), (70, 90, 70, 255)
        inner, end = (30, 60, 30, 255), (110, 127, 110, 255)               # the left rim's inner px and its lower end
        off = (0.25, 0.0, 0.0, 0.25)
        frame = pngio.Image.blank(908, 608, (44, 42, 40, 255))
        for y in range(608):
            for x in range(908):                       # the iron of every place is its own
                frame.data[(y * 908 + x) * 4:(y * 908 + x) * 4 + 4] = bytes(corner if y >= 600 and x < 56 else low if y >= 600 else end if y >= 572 and x < 7 else light if x < 6 else inner if x < 9 else (40 + x // 4 % 8, 42, 38 + y // 4 % 8, 255))
        for r in range(count):
            left, top, right, bottom = (round(v * 4) for v in (x0 + 3, y0 + r * pitch - off[r], x1, y0 + r * pitch + height - off[r]))
            for y in range(top - 3, bottom + 3):
                for x in range(left - 3, right + 3):
                    frame.data[(y * 908 + x) * 4:(y * 908 + x) * 4 + 4] = bytes(dark if left <= x < right and top <= y < bottom else rim)
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp) / "interface" / "world-map" / "panels"
            folder.mkdir(parents=True)
            pngio.write(folder / "sleep_base-f000.png", frame)
            menu = popup_kit.compose_frame(spec, Path(tmp), pngio.Image.blank(136, 148, (40, 40, 40, 255)))
        self.assertEqual((menu.w, menu.h), (544, 592))
        mx0, mx1 = spec.rows[0][:2]
        for r, edges in enumerate(popup_kit.recess_edges(menu, (136, 148), spec.rows[0])):
            top = y0 + r * pitch
            for got, want in zip(edges, (mx0, top, mx1, top + height)):
                self.assertAlmostEqual(got, want, delta=0.2)
        outside = [(x, y) for y in range(12, 576, 5) for x in range(60, 544, 5) if not any(y0 + r * pitch - 2.5 <= y / 4 < y0 + r * pitch + height + 2.5 for r in range(count))]
        self.assertTrue(all(menu.pixel(x, y) == frame.pixel(x + 91 * 4, y) for x, y in outside))
        self.assertEqual((menu.pixel(300, 590), menu.pixel(2, 590), menu.pixel(14, 590)), (low, corner, corner))
        self.assertEqual((menu.pixel(2, 300), menu.pixel(2, 562)), (light, end))
        top, under = (117, 117, 117, 255), (28, 55, 28, 255)               # 0.92 of the left rim and of its inner px
        self.assertEqual((menu.pixel(300, 2), menu.pixel(542, 2), menu.pixel(300, 6)), (top, top, under))
        self.assertNotEqual(menu.pixel(542, 6), under)

    def test_the_tone_of_a_list_panel_is_the_packs_or_the_originals(self):
        """#5802, #5962: with `tone` "original" the darker and the lighter half of iron and recesses take the original's mean colour, the right and bottom edge its dark band, and nothing moves; "pack" leaves the frame as it was."""
        spec = dataclasses.replace(popup_kit.BY_ID["hardware.sleep_base"], tone="pack", compose=(), pack="x")
        x0, x1, y0, pitch, count, height = spec.rows[0]

        def panel(iron, recess, rim, edge, noise, foot) -> pngio.Image:
            image = pngio.Image.blank(227, 152, (0, 0, 0, 255))
            for y in range(152):
                for x in range(227):
                    light = noise * ((x * 7 + y * 5) % 11 - 5) / 5
                    inside = x0 <= x < x1 and any(y0 + r * pitch <= y < y0 + r * pitch + height for r in range(count))
                    base = rim if x < 2 else edge if x >= 225 or y >= 150 else recess if inside else iron
                    image.data[(y * 227 + x) * 4:(y * 227 + x) * 4 + 3] = bytes(round(c + (0 if base in (rim, edge) else light)) for c in base)
            for x in (0, 1):                                         # the rim's outer px ends at `foot`, the inner one a row earlier, below it is the dark band
                for y in range(foot - x, 152):
                    image.data[(y * 227 + x) * 4:(y * 227 + x) * 4 + 3] = bytes(edge)
            for y in range(40, 50):                                  # an opening, as in art 292
                for x in range(205, 220):
                    image.data[(y * 227 + x) * 4 + 3] = 0
            return image

        original = panel((40, 38, 41), (30, 28, 31), (120, 120, 122), (22, 22, 23), 10, 152)
        warm = panel((46, 42, 38), (24, 22, 20), (126, 126, 126), (38, 36, 34), 8, 148)
        frame = pngio.Image.blank(908, 608, (0, 0, 0, 255))
        for y in range(608):
            for x in range(908):
                frame.data[(y * 908 + x) * 4:(y * 908 + x) * 4 + 4] = bytes(warm.pixel(x // 4, y // 4))
        for y in range(160, 176):                                                      # a spot the pack has neutral already, in the iron
            for x in range(720, 740):
                frame.data[(y * 908 + x) * 4:(y * 908 + x) * 4 + 3] = bytes((84, 83, 83))
        kept, extra = popup_kit.pack_master(spec, frame, original, (816, 546))
        self.assertNotIn("tone", extra)
        toned_spec = dataclasses.replace(spec, tone="original")
        toned, extra = popup_kit.pack_master(toned_spec, frame, original, (816, 546))
        self.assertIn("tone", extra)
        want = popup_kit.tone_halves(popup_kit.unit_means(original, original), original, spec.rows[0])
        have = popup_kit.tone_halves(popup_kit.unit_means(toned, original), original, spec.rows[0])
        for name in ("iron", "recess"):
            for o, m in zip(want[name], have[name]):
                self.assertLess(max(abs(a - b) for a, b in zip(o, m)), 2.5)
        self.assertEqual(toned.pixel(3, 300), kept.pixel(3, 300))                      # the light rim stays
        self.assertLess(max(abs(a - b) for a, b in zip(toned.pixel(812, 300)[:3], (22, 22, 23))), 4)
        self.assertLess(max(abs(a - b) for a, b in zip(toned.pixel(400, 542)[:3], (22, 22, 23))), 4)
        spot = toned.pixel(656, 151)
        self.assertLess(spot[2] - spot[0], 4.5)                                        # it does not turn blue
        self.assertEqual(toned.data[3::4], kept.data[3::4])                            # and so does the opening
        self.assertGreater(min(toned.pixel(1, 544)[:3]), 100)                          # the rim that faded out at row 148 runs to where the original's ends
        self.assertLess(max(toned.pixel(5, 544)[:3]), 60)
        self.assertGreater(min(toned.pixel(5, 538)[:3]), 80)
        self.assertEqual(popup_kit.gates(toned_spec, toned, (816, 546), original, rule_build=False, untoned=kept), [])
        failures = " ".join(popup_kit.gates(toned_spec, kept, (816, 546), original, rule_build=False, untoned=kept))
        for text in ("half of the iron", "dark right edge", "dark bottom edge", "of the left rim does not end"):
            self.assertIn(text, failures)

    def test_an_opening_beside_a_recess_is_not_read_as_its_dark_inside(self):
        """#5806: the openings of art 292 end 1 px before the recess's right edge; read as black they hid an edge that stood too far out."""
        rows = (6, 242, 20, 36, 1, 16)
        for right in (242.0, 243.0):
            image = pngio.Image.blank(1000, 200, (44, 42, 40, 255))
            for y in range(80, 144):
                for x in range(24, int(right * 4) + 3):
                    inside = x < right * 4
                    image.data[(y * 1000 + x) * 4:(y * 1000 + x) * 4 + 4] = bytes((0, 0, 0, 0) if 892 <= x < 964 else (24, 24, 24, 255) if inside else (80, 76, 70, 255))
            self.assertAlmostEqual(popup_kit.recess_edges(image, (250, 50), rows)[0][2], right, delta=0.2)

    def test_the_label_band_takes_the_originals_dark_and_light_and_nothing_else_moves(self):
        def stripes(w, h, k, dark, light):
            image = pngio.Image.blank(w, h, (*dark, 255))
            for y in range(h):
                for x in range(w):
                    if (x // k // 4) % 2:
                        image.data[(y * w + x) * 4:(y * w + x) * 4 + 3] = bytes(light)
            return image
        original = stripes(213, 56, 1, (4, 3, 2), (30, 24, 18))
        plate = stripes(852, 224, 4, (24, 18, 12), (100, 80, 60))
        before = bytes(plate.data)
        popup_kit.label_tone(plate, original)
        for x, want in ((392, (4, 3, 2)), (408, (30, 24, 18))):
            for got, target in zip(plate.pixel(x, 40)[:3], want):
                self.assertAlmostEqual(got, target, delta=4)
                self.assertGreater(got, 0, "dark, not black")
        for x, y in ((420, 2), (420, 110), (420, 215), (2, 40), (849, 40), (60, 150)):          # the rims, the field, what lies below it
            i = (y * 852 + x) * 4
            self.assertEqual(bytes(plate.data[i:i + 4]), before[i:i + 4], f"{(x, y)} stays")
        kept = bytes(plate.data)
        popup_kit.label_tone(plate, original)
        self.assertLessEqual(max(abs(a - b) for a, b in zip(kept[40 * 852 * 4 + 1200:40 * 852 * 4 + 2000], plate.data[40 * 852 * 4 + 1200:40 * 852 * 4 + 2000])), 2, "a plate in the original's tone keeps it")
        darker = stripes(852, 224, 4, (2, 2, 1), (20, 16, 12))
        same = bytes(darker.data)
        popup_kit.label_tone(darker, original)
        self.assertLessEqual(max(abs(a - b) for a, b in zip(same, darker.data)), 1, "never lighter")

    def test_highlights_behind_the_label_do_not_lift_its_light_over_the_originals(self):
        def light(image, k):
            total = [((c + 0.055) / 1.055) ** 2.4 if c > 0.04045 else c / 12.92 for y in range(5 * k, 18 * k) for x in range(60 * k, 154 * k) for c in (image.pixel(x, y)[0] / 255,)]
            return sum(total) / len(total)

        def plate(every, bright):
            image = pngio.Image.blank(852, 224, (40, 40, 40, 255))
            for y in range(224):
                for x in range(0, 852, every):
                    image.data[(y * 852 + x) * 4:(y * 852 + x) * 4 + 3] = bytes((bright,) * 3)
            return image
        original = pngio.Image.blank(213, 56, (12, 12, 12, 255))
        streaked = plate(10, 70)
        popup_kit.label_tone(streaked, original)
        self.assertLessEqual(light(streaked, 4), light(original, 1), "the scale takes the highlights' light away")
        self.assertGreater(streaked.pixel(120, 40)[0], streaked.pixel(400, 40)[0], "the scale stays behind the name")
        self.assertGreater(streaked.pixel(400, 40)[0], streaked.pixel(405, 40)[0] + 5, "and the highlights stay highlights")
        with self.assertRaises(popup_kit.KitError):
            popup_kit.label_tone(plate(5, 255), pngio.Image.blank(213, 56, (5, 5, 5, 255)))

    def test_a_piece_keeps_its_clip_and_gain(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "interface").mkdir()
            pngio.write(root / "interface" / "p-f000.png", pngio.Image.blank(160, 96, (100, 80, 40, 255)))
            piece = popup_kit.Piece("p", (0, 0, 40, 24), (0, 0, 40, 24), clip=(10, 0, 20, 24), gain=0.5)
            frame = popup_kit.compose_frame(popup_kit.Spec("hardware.test", "0", "test", "plain", compose=(piece,)), root, pngio.Image.blank(40, 24, (0, 0, 0, 255)))
            self.assertEqual([frame.pixel(x, 40)[:3] for x in (39, 40, 79, 80)], [(0, 0, 0), (50, 40, 20), (50, 40, 20), (0, 0, 0)])

    def test_the_rule_build_takes_a_file_without_an_art_number(self):
        spec = popup_kit.BY_ID["hardware.optionminibackground"]
        self.assertFalse(spec.art.isdigit())
        image, _ = popup_kit.render(spec, synthetic(), (144, 84), BRASS)
        self.assertEqual((image.w, image.h), (144, 84))

    def test_sample_and_compose_a_frame_from_pieces(self):
        img = pngio.Image.blank(8, 8, (0, 0, 0, 255))
        for y in range(8):
            for x in range(8):
                img.data[(y * 8 + x) * 4:(y * 8 + x) * 4 + 3] = bytes((x * 30, y * 30, 7))
        r, g, b = popup_kit.sample_rgb(img, 4.0, 4.0)             # the corner shared by four pixels
        self.assertAlmostEqual(r, 105.0)
        self.assertAlmostEqual(g, 105.0)
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "interface" / "a").mkdir(parents=True)
            big = pngio.Image.blank(160, 96, (0, 0, 0, 255))
            for y in range(96):
                for x in range(160):
                    big.data[(y * 160 + x) * 4:(y * 160 + x) * 4 + 3] = bytes((min(255, x), min(255, y * 2), 9))
            pngio.write(root / "interface" / "a" / "p-f000.png", big)
            original = pngio.Image.blank(40, 24, (60, 60, 60, 255))
            piece = popup_kit.Piece("a/p", (0, 0, 20, 24), (0, 0, 20, 24))
            flipped = popup_kit.Piece("a/p", (0, 0, 20, 24), (20, 0, 40, 24), flip_x=True)
            turned = popup_kit.Piece("a/p", (0, 0, 24, 20), (0, 0, 20, 24), transpose=True)
            spec = popup_kit.Spec("hardware.test", "0", "test", "rot", compose=(piece, flipped))
            frame = popup_kit.compose_frame(spec, root, original)
            self.assertEqual((frame.w, frame.h), (160, 96))
            self.assertEqual(frame.pixel(10, 10)[:3], big.pixel(10, 10)[:3], "a plain piece is the pack frame itself")
            self.assertEqual(frame.pixel(159, 10)[:3], big.pixel(0, 10)[:3], "a flipped piece is mirrored")
            turned_frame = popup_kit.compose_frame(popup_kit.Spec("hardware.test", "0", "test", "rot", compose=(turned,)), root, original)
            r, g, _ = turned_frame.pixel(5, 90)[:3]                   # a turned piece: the target's y runs along the source's x, the target's x along the source's y
            self.assertAlmostEqual(r, 90, delta=2)
            self.assertAlmostEqual(g, 10, delta=3)
            with self.assertRaises(popup_kit.KitError):
                popup_kit.compose_frame(popup_kit.Spec("hardware.test", "0", "test", "rot", compose=(popup_kit.Piece("a/none", (0, 0, 1, 1), (0, 0, 1, 1)),)), root, original)
            with self.assertRaises(popup_kit.KitError):
                popup_kit.compose_frame(popup_kit.Spec("hardware.test", "0", "test", "rot", compose=(popup_kit.Piece("a/p", (0, 0, 0, 5), (0, 0, 5, 5)),)), root, original)
            with self.assertRaises(popup_kit.KitError):          # a source rectangle outside the pack frame (40 x 24 px) and a target outside the art
                popup_kit.compose_frame(popup_kit.Spec("hardware.test", "0", "test", "rot", compose=(popup_kit.Piece("a/p", (0, 0, 50, 5), (0, 0, 5, 5)),)), root, original)
            with self.assertRaises(popup_kit.KitError):
                popup_kit.compose_frame(popup_kit.Spec("hardware.test", "0", "test", "rot", compose=(popup_kit.Piece("a/p", (0, 0, 5, 5), (0, 0, 45, 5)),)), root, original)

    def test_the_brass_is_lifted_only_when_it_is_duller_than_the_approved_tone(self):
        approved = [145.0, 113.0, 65.0]
        dull = pngio.Image.blank(60, 60, (128, 90, 46, 255))
        gain = popup_kit.lift_brass(dull, approved)
        self.assertTrue(all(1.0 < g <= 1.3 for g in gain), gain)
        self.assertGreater(dull.pixel(5, 5)[0], 128)
        fine = pngio.Image.blank(60, 60, (146, 112, 64, 255))
        self.assertEqual(popup_kit.lift_brass(fine, approved), [1.0, 1.0, 1.0])
        self.assertEqual(fine.pixel(5, 5)[:3], (146, 112, 64))
        mixed = pngio.Image.blank(60, 60, (128, 90, 46, 255))        # a core of brass and an edge: a dim brass pixel and a half-transparent one
        mixed.data[0:4] = bytes((80, 60, 40, 255))
        mixed.data[4:8] = bytes((128, 90, 46, 128))
        popup_kit.lift_brass(mixed, approved)
        n = 60 * 60 - 2
        mean = [sum(mixed.data[i * 4 + c] for i in range(2, 3600)) / n for c in range(3)]
        for got, want in zip(mean[:2], approved[:2]):
            self.assertAlmostEqual(got, want, delta=0.04 * want)       # the core's mean reaches the approved tone
        self.assertAlmostEqual(mean[2], 46 * 1.3, delta=2.0)           # blue needs 1.41: the gain stops at 1.3
        self.assertGreater(mixed.pixel(1, 0)[0], 128, "an edge pixel with alpha is lifted too")
        iron = pngio.Image.blank(60, 60, (60, 60, 62, 255))
        self.assertEqual(popup_kit.lift_brass(iron, approved), [1.0, 1.0, 1.0], "no brass: nothing to lift")

    def test_dark_pixels_take_the_tone_inside_the_mask_only(self):
        img = pngio.Image.blank(4, 1, (0, 0, 0, 255))
        img.data[12:15] = bytes((200, 180, 90))                  # a brass pixel
        popup_kit.tone_of_dark(img, [1.0, 0.0, 1.0, 1.0], (30, 30, 32))
        self.assertEqual(img.pixel(0, 0)[:3], (30, 30, 32))
        self.assertEqual(img.pixel(1, 0)[:3], (0, 0, 0), "outside the mask")
        self.assertEqual(img.pixel(3, 0)[:3], (200, 180, 90), "a bright pixel stays")

    def test_the_arts_of_the_issue_less_the_unused_128(self):
        self.assertEqual(sorted(int(s.art) for s in popup_kit.SPECS if s.art != "x"),
                         sorted([7, 200, 274, 288, 290, 291, 564, 842, 822, 826, 292, 565, 328, 671, 688]))

    def test_classes(self):
        c = popup_kit.classify
        self.assertEqual(c(0, 0, 8, 255), popup_kit.WIN)
        self.assertEqual(c(180, 140, 50, 255), popup_kit.BRASS)
        self.assertEqual(c(90, 62, 20, 255), popup_kit.BRASS, "shadowed brass is still brass")
        self.assertEqual(c(32, 32, 0, 255), popup_kit.OLIVE)
        self.assertEqual(c(60, 60, 60, 255), popup_kit.I)
        self.assertEqual(c(9, 9, 9, 0), popup_kit.HOLE)

    def test_small_or_hollow_dark_pieces_are_not_windows(self):
        w, h = 40, 24
        cmap = [popup_kit.I] * (w * h)
        for x in range(2, 38):                       # a one-pixel dark line (an outline): hollow, thin
            cmap[3 * w + x] = popup_kit.WIN
        for y in range(8, 18):                       # a solid field: a window
            for x in range(8, 30):
                cmap[y * w + x] = popup_kit.WIN
        popup_kit.keep_solid_windows(cmap, w, h)
        self.assertEqual(cmap[3 * w + 10], popup_kit.I)
        self.assertEqual(cmap[12 * w + 12], popup_kit.WIN)

    def test_edt(self):
        d = popup_kit.edt([False, True, True, True, False, False, True, True], 8, 1)
        self.assertEqual([round(v, 2) for v in d], [0.0, 1.0, 2.0, 1.0, 0.0, 0.0, 1.0, 2.0])

    def test_render_is_deterministic_and_keeps_the_originals_shapes(self):
        original = synthetic()
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot", wells=((10, 5, 14, 7),))
        a, _ = popup_kit.render(spec, original, (144, 84), BRASS)
        b, _ = popup_kit.render(spec, original, (144, 84), BRASS)
        self.assertEqual(a.data, b.data)
        self.assertEqual(a.pixel(1, 1)[3], 0, "the transparent corner stays transparent")
        self.assertEqual(a.pixel(0, 40)[3], 255)
        r, _, _, alpha = a.pixel(72, 42)
        self.assertEqual(alpha, 255)
        self.assertLess(r, 12, "the window keeps its dark fill")
        r, g, bl, _ = a.pixel(72, 20)
        self.assertTrue(r > g > bl and r > 100, f"the frame is brass: {(r, g, bl)}")
        self.assertEqual(popup_kit.gates(spec, a, (144, 84), original), [])

    def test_the_light_comes_from_the_top_left(self):
        original = synthetic()
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot")
        image, _ = popup_kit.render(spec, original, (144, 84), BRASS)
        top = sum(popup_kit.lum(*image.pixel(x, 15)[:3]) for x in range(40, 100)) / 60      # the top edge band of the frame
        bottom = sum(popup_kit.lum(*image.pixel(x, 71)[:3]) for x in range(40, 100)) / 60    # the bottom edge band
        self.assertGreater(top, bottom)

    def test_no_magenta_and_gates_catch_it(self):
        original = synthetic()
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot")
        image, _ = popup_kit.render(spec, original, (144, 84), BRASS)
        for i in range(100):
            image.data[(40 * 144 + 20 + i % 40) * 4:(40 * 144 + 20 + i % 40) * 4 + 3] = bytes((255, 0, 255))
        self.assertTrue(any("magenta" in f for f in popup_kit.gates(spec, image, (144, 84), original)))

    def test_brass_on_the_border_is_shaded(self):
        original = pngio.Image.blank(20, 12, (60, 60, 60, 255))
        for x in range(20):
            for y in range(0, 4):
                original.data[(y * 20 + x) * 4:(y * 20 + x) * 4 + 4] = bytes((180, 140, 50, 255))
        spec = popup_kit.Spec("hardware.test", "0", "test", "rot")
        image, _ = popup_kit.render(spec, original, (72, 42), BRASS)
        self.assertGreater(sum(image.pixel(30, 0)[:3]), 60, "the brass on the first row is lit, not black")
        self.assertEqual(popup_kit.gates(spec, image, (72, 42), original), [])
        image.data[(0 * 72 + 5) * 4:(0 * 72 + 5) * 4 + 3] = bytes((0, 0, 0))
        self.assertTrue(any("border" in f for f in popup_kit.gates(spec, image, (72, 42), original)))

    def test_only_rejects_unknown_ids(self):
        self.assertEqual(popup_kit.chosen("hardware.mess_rot"), {"hardware.mess_rot"})
        with self.assertRaises(popup_kit.KitError):
            popup_kit.chosen("hardware.nope")

    def test_ring_mask_is_an_annulus(self):
        w = h = 120
        mask = popup_kit.ring_mask(((10.0, 10.0, 6.0),), w, h, 4.0, 4.0)
        centre, band, outside = mask[40 * w + 40], mask[40 * w + 40 + 24], mask[40 * w + 40 + 40]
        self.assertEqual((centre, outside), (0.0, 0.0))
        self.assertEqual(band, 1.0)

    def test_coverage_and_notes(self):
        self.assertEqual(set(popup_kit.coverage()), {s.ident for s in popup_kit.SPECS})
        for spec in popup_kit.SPECS:
            self.assertIn(spec.task, popup_kit.note_of(spec.ident))


if __name__ == "__main__":
    unittest.main()
