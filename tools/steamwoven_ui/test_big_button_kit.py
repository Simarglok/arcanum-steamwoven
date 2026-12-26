"""ARC-UI-3271: tests of the large and special round button kit tool (tools/steamwoven_ui/big_button_kit.py) on synthetic frames (no art)."""
from __future__ import annotations

import contextlib
import dataclasses
import io
import json
import math
import tempfile
import unittest
from pathlib import Path

from . import big_button_kit as bk
from . import pngio
from . import school_kit

DOME, RING, OLD = (60, 70, 20), (10, 10, 4), (200, 40, 200)


def olive_frame(b: bk.Button, scale: int, centre: tuple[float, float], face: float, shift: float = 0.0) -> pngio.Image:
    """An olive dome of `face` units radius round `centre`, a black gap 1.7 units wide round it, old background beyond (alpha 255: the pack's frames are whole)."""
    w, h = b.circle.width * scale, b.circle.height * scale
    image = pngio.Image(w, h, bytearray(w * h * 4))
    for y in range(h):
        for x in range(w):
            d = math.hypot((x + 0.5) / scale - centre[0], (y + 0.5) / scale - centre[1])
            colour = DOME if d <= face else RING if d <= face + 1.7 else OLD
            image.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((*colour, 255))
    return image


def tree(folder: str, buttons, pack_face: dict[str, tuple[tuple[float, float], float]]) -> Path:
    """`<folder>/local/steamwoven-ui` with a synthetic pack (4x frames) and original frames; returns that folder."""
    root = Path(folder) / "local" / "steamwoven-ui"
    pack = root.parent / school_kit.PACK_DIR
    (pack / "interface").mkdir(parents=True)
    rows = ["screen\tkind\tart\tframe\tpath\tlegacy_w\tlegacy_h\thd_w\thd_h\tslice\talpha\treview\tsha12"]
    for b in buttons:
        w, h = bk.art_size(b)
        centre, face = pack_face[b.name]
        for number in b.frames.values():
            if b.circle is not None:
                frame = olive_frame(b, 4, centre, face)
            else:
                frame = pngio.Image(w * 4, h * 4, bytearray((120, 90, 40, 255) * (w * 4 * h * 4)))
                for y in range(h * 4):          # a ragged alpha: the left quarter is transparent
                    for x in range(w):
                        frame.data[(y * w * 4 + x) * 4 + 3] = 0
            pngio.write(pack / "interface" / f"{b.name}-f{number:03d}.png", frame)
            rows.append(f"x\tbuttons\t{b.name}\t{number}\tinterface/{b.name}-f{number:03d}.png\t1\t1\t4\t4\ts\t\tunreviewed\tabc123def456")
    (pack / "index.tsv").write_text("\n".join(rows) + "\n", encoding="utf-8")
    (root / "masters").mkdir(parents=True, exist_ok=True)
    return root


def at(image: pngio.Image, x: int, y: int) -> tuple[int, ...]:
    return tuple(image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4])


class TableTests(unittest.TestCase):
    def test_a_button_has_a_part_per_frame_and_an_empty_glyph(self):
        by = {b.name: b for b in bk.BUTTONS}
        self.assertEqual(bk.part_ids(by["nextbut"]), ["plate.nextbut", "glyph.nextbut", "plate.nextbut_pressed", "plate.nextbut_hover"])
        self.assertEqual(bk.part_ids(by["maptravelbut"]), ["plate.maptravelbut", "glyph.maptravelbut", "plate.maptravelbut_pressed"])
        self.assertEqual(bk.part_ids(by["navbutton"]), ["plate.navbutton", "glyph.navbutton", "plate.navbutton_pressed"])
        self.assertEqual(len(bk.coverage()), 22)

    def test_the_six_arts_are_the_issues(self):
        self.assertEqual(sorted(b.art for b in bk.BUTTONS), [139, 321, 323, 563, 808, 813])
        self.assertEqual(sorted(b.name for b in bk.BUTTONS), ["backbut", "magickweapon_butt", "maptravelbut", "navbutton", "nextbut", "takeallbutt"])

    def test_the_circles_lie_inside_their_arts(self):
        for b in bk.BUTTONS:
            c = b.circle
            if c is not None:
                self.assertGreaterEqual(min(c.cx - c.cut, c.cy - c.cut, c.width - c.cx - c.cut, c.height - c.cy - c.cut), -0.8, b.name)

    def test_the_olive_domes_share_one_face_size_and_the_pair_one_circle(self):
        by = {b.name: b for b in bk.BUTTONS}
        self.assertEqual(by["nextbut"].circle, by["backbut"].circle)
        self.assertEqual({by[n].face[2] for n in ("nextbut", "backbut", "maptravelbut")}, {bk.OLIVE_FACE})

    def test_every_part_is_a_master_row_of_the_manifest_with_the_tools_provenance(self):
        rows = {p["id"]: p for p in json.loads(bk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        for ident in bk.coverage():
            self.assertIn(ident, rows)
            self.assertEqual(rows[ident]["status"], "master", ident)
            self.assertEqual(rows[ident]["provenance"], bk.provenance_of(ident), ident)
            self.assertEqual(rows[ident]["note"], bk.note_of(ident), ident)

    def test_the_idle_rows_keep_their_sizes(self):
        for b in bk.BUTTONS:
            w, h = bk.master_of(b)
            self.assertAlmostEqual(w / bk.art_size(b)[0], 3.6, delta=0.25, msg=b.name)
            self.assertAlmostEqual(h / bk.art_size(b)[1], 3.6, delta=0.25, msg=b.name)


class FitTests(unittest.TestCase):
    def test_kasa_fits_a_circle(self):
        points = [(5 + 3 * math.cos(t / 10), -2 + 3 * math.sin(t / 10)) for t in range(63)]
        cx, cy, r = bk.kasa(points)
        self.assertAlmostEqual(cx, 5, places=6)
        self.assertAlmostEqual(cy, -2, places=6)
        self.assertAlmostEqual(r, 3, places=6)

    def test_face_circle_finds_the_domes_face_at_the_frames_scale(self):
        b = bk.BUTTONS[0]
        frame = olive_frame(b, 4, (28.9, 27.7), 25.6)
        cx, cy, r, n = bk.face_circle(frame, 4, (28.5, 28.05))
        self.assertAlmostEqual(cx, 28.9, delta=0.1)
        self.assertAlmostEqual(cy, 27.7, delta=0.1)
        self.assertAlmostEqual(r, 25.6, delta=0.15)
        self.assertGreater(n, 100)

    def test_catmull_rom_is_flat_on_a_flat_frame_and_exact_at_pixel_centres(self):
        frame = pngio.Image(6, 6, bytearray((90, 120, 30, 255) * 36))
        self.assertEqual([round(v) for v in bk.sample(frame, 2.37, 3.1)], [90, 120, 30])
        ramp = pngio.Image(6, 1, bytearray(b"".join(bytes((i * 40, 0, 0, 255)) for i in range(6))))
        self.assertAlmostEqual(bk.sample(ramp, 3.5, 0.5)[0], 120, places=6)


class PartTests(unittest.TestCase):
    def test_an_olive_dome_is_put_onto_the_originals_face_and_cut_round(self):
        by = {b.name: b for b in bk.BUTTONS}
        b = by["nextbut"]
        # the pack redrew the dome 1 unit smaller and a quarter unit off; the part must come out on the original's circle
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder, [b], {b.name: ((28.75, 28.3), 25.6)})
            master = (222, 222)
            parts = self.build(root, b)
            idle = parts["plate.nextbut"]
            self.assertEqual((idle.w, idle.h), master)
            ux = b.circle.width / idle.w
            cx, cy, r, _ = bk.face_circle(idle, idle.w / b.circle.width, (b.face[0], b.face[1]))
            self.assertAlmostEqual(cx, b.face[0], delta=0.15)
            self.assertAlmostEqual(cy, b.face[1], delta=0.15)
            self.assertAlmostEqual(r, b.face[2], delta=0.2)
            # the alpha is the analytic circle: opaque in the middle, clear outside the cut, a soft edge one pixel wide
            self.assertEqual(at(idle, int(b.circle.cx / ux), int(b.circle.cy / ux))[3], 255)
            self.assertEqual(at(idle, 0, 0)[3], 0)
            self.assertEqual(at(idle, idle.w - 1, idle.h - 1)[3], 0)
            edge = [at(idle, int((b.circle.cx + b.circle.cut) / ux) + k, int(b.circle.cy / ux))[3] for k in range(-2, 3)]
            self.assertEqual(edge, sorted(edge, reverse=True))

    def test_the_travel_dome_keeps_the_packs_own_grid_and_the_ringed_faces_keep_their_symbol(self):
        # ARC-UI-5204 (owner decision B): no face fit for 813 (the pack's frame is not moved, its face measured only to find the dome the grain smoothing covers), and no glyph is moved on 139 and 808 (the pack's own symbol stays)
        by = {b.name: b for b in bk.BUTTONS}
        self.assertFalse(by["maptravelbut"].fit)
        self.assertIsNone(by["navbutton"].excess)
        self.assertIsNone(by["takeallbutt"].excess)
        b = by["maptravelbut"]
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder, [b], {b.name: ((28.0, 28.5), 26.0)})   # the pack's dome: 0.5 unit right and 0.45 down of the original's centre, a smaller face
            idle = self.build(root, b)["plate.maptravelbut"]
            cx, cy, r, _ = bk.face_circle(idle, idle.w / b.circle.width, (28.0, 28.5))
            self.assertAlmostEqual(cx, 28.0, delta=0.15)
            self.assertAlmostEqual(cy, 28.5, delta=0.15)
            self.assertAlmostEqual(r, 26.0, delta=0.2)

    def test_no_old_background_colour_reaches_the_edge(self):
        by = {b.name: b for b in bk.BUTTONS}
        b = by["maptravelbut"]
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder, [b], {b.name: ((27.55, 28.07), 26.5)})
            idle = self.build(root, b)["plate.maptravelbut"]
            for y in range(idle.h):
                for x in range(idle.w):
                    p = at(idle, x, y)
                    if p[3] > 0:
                        self.assertLess(p[0], 150, (x, y, p))      # the old background of the synthetic frame is (200, 40, 200)

    def test_the_travel_domes_gap_is_black_and_the_dome_unchanged(self):
        # ARC-UI-5863: the old ring starts at 26.7 units here, inside the cut of 27.2
        by = {b.name: b for b in bk.BUTTONS}
        b = by["maptravelbut"]
        self.assertEqual([x.name for x in bk.BUTTONS if x.gap], ["maptravelbut"])
        near, far = b.gap
        self.assertAlmostEqual(b.circle.cut, 27.2)
        frame = olive_frame(b, 4, (27.51, 28.05), 25.0)
        master = bk.master_of(b)
        plain = bk.round_part(frame, dataclasses.replace(b, gap=None), master, None)
        part = bk.round_part(frame, b, master, None)
        stray = 0
        for y in range(part.h):
            for x in range(part.w):
                d = math.hypot((x + 0.5) * 57 / part.w - b.face[0], (y + 0.5) * 57 / part.h - b.face[1])
                p, q = at(part, x, y), at(plain, x, y)
                self.assertEqual(p[3], q[3])
                if d <= near:
                    self.assertEqual(p, q, (x, y))
                elif d >= far:
                    self.assertEqual(p[:3], (0, 0, 0), (x, y))
                    stray += max(q[:3]) > 60
        self.assertGreater(stray, 100)      # without the gap rule the old ring shows

    def test_the_travel_domes_rim_is_even_along_the_arc(self):
        # ARC-UI-5973: dots along the upper left band and a thin line round the dome go; the highlight, the inner dome, the edge and the alpha stay
        by = {b.name: b for b in bk.BUTTONS}
        self.assertEqual([x.name for x in bk.BUTTONS if x.rim_band], ["maptravelbut"])
        band = by["maptravelbut"].rim_band
        self.assertLessEqual(band[3], by["maptravelbut"].gap[0])
        face = (27.51, 28.05, bk.OLIVE_FACE)
        size = 57 * bk.PACK_PX

        def dome(faults: bool):
            data = bytearray()
            for y in range(size):
                for x in range(size):
                    dx, dy = (x + 0.5) / bk.PACK_PX - face[0], (y + 0.5) / bk.PACK_PX - face[1]
                    d, turn = math.hypot(dx, dy), math.degrees(math.atan2(dy, dx)) % 360
                    light = 30.0 if d < face[2] else 0.0
                    if 300 < turn < 340 and 23.5 < d < 25.5:
                        light = 220.0                                       # the highlight, 2 units wide
                    if faults and 190 < turn < 250 and 25.0 < d < 25.8:
                        light += 14 * (math.sin(math.radians(turn) * 25.4 * 2 * math.pi / 1.1) > 0)
                    if faults and 40 < turn < 140 and abs(d - 24.5) < 0.2:
                        light += 14
                    data += bytes((round(light), round(light), 5, 200))
            return pngio.Image(size, size, data)
        clean, faulty = dome(False), dome(True)
        out = bk.calm_rim(faulty, face, band)
        lit = 0
        for y in range(size):
            for x in range(size):
                dx, dy = (x + 0.5) / bk.PACK_PX - face[0], (y + 0.5) / bk.PACK_PX - face[1]
                d, turn = math.hypot(dx, dy), math.degrees(math.atan2(dy, dx)) % 360
                p = at(out, x, y)
                self.assertEqual(p[3], 200)
                if not band[0] < d < band[3]:
                    self.assertEqual(p, at(faulty, x, y), (x, y))
                elif band[1] < d < band[2] - 0.1 and not 285 < turn < 355:
                    # a dot is 14 over the dome and becomes its share of the arc, about 7; the line, 14 over it too, leaves at most a few levels
                    self.assertAlmostEqual(p[0], 30, delta=9 if 180 < turn < 260 else 4, msg=str((x, y, d, turn)))
                elif 305 < turn < 335 and 23.9 < d < 25.1:
                    self.assertGreaterEqual(p[0], 215, (x, y))
                    lit += 1
        self.assertGreater(lit, 100)
        self.assertGreater(max(abs(a - b) for a, b in zip(clean.data, faulty.data)), 10)

    def test_the_glyph_is_empty_and_the_states_share_the_size(self):
        by = {b.name: b for b in bk.BUTTONS}
        b = by["nextbut"]
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder, [b], {b.name: ((28.5, 28.05), 26.63)})
            parts = self.build(root, b)
            self.assertFalse(any(parts["glyph.nextbut"].data[3::4]))
            self.assertEqual({(p.w, p.h) for p in parts.values()}, {(222, 222)})

    def test_the_take_all_button_ends_at_its_ring_and_casts_a_soft_shadow_to_the_lower_right(self):
        by = {b.name: b for b in bk.BUTTONS}
        b = by["takeallbutt"]
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder, [b], {b.name: ((25.5, 25), 25.0)})
            parts = self.build(root, b)
        idle, c = parts["plate.takeallbutt"], b.circle
        self.assertEqual((idle.w, idle.h), (186, 180))

        def beside(degrees, past):
            t = math.radians(degrees)
            return at(idle, int((c.cx + math.cos(t) * (c.cut + past)) * 186 / 51), int((c.cy + math.sin(t) * (c.cut + past)) * 3.6))
        self.assertEqual(beside(45, -1.5)[3], 255)
        near, far = beside(45, 1.0), beside(45, 5.0)
        self.assertEqual(near[:3], (0, 0, 0), "no wood of the art beside the ring")
        self.assertGreater(near[3], 130)
        self.assertLess(far[3], 60)
        self.assertLess(beside(225, 1.5)[3], 12, "no shadow toward the light")
        self.assertLess(max(idle.data[(y * 186 + 185) * 4 + 3] for y in range(180)), 5, "the shadow ends inside the picture")
        self.assertEqual({bytes(p.data[3::4]) for n, p in parts.items() if n.startswith("plate.")}, {bytes(idle.data[3::4])})

    @staticmethod
    def build(root: Path, b: bk.Button) -> dict[str, pngio.Image]:
        return bk.button_parts(root, b)


class GlyphTests(unittest.TestCase):
    def square(self, x0: int, y0: int, size: int = 6) -> pngio.Image:
        image = pngio.Image(40, 40, bytearray(b"".join(bytes((50, 60, 20, 255)) for _ in range(1600))))
        for y in range(y0, y0 + size):
            for x in range(x0, x0 + size):
                image.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 3] = bytes((220, 20, 20))
        return image

    def test_the_centre_of_a_sign_is_its_weighted_mean(self):
        b = next(x for x in bk.BUTTONS if x.name == "backbut")
        cx, cy, weight = bk.glyph_centre(self.square(10, 20), (40, 40), b.excess)
        self.assertAlmostEqual(cx, 13.0, places=6)
        self.assertAlmostEqual(cy, 23.0, places=6)
        self.assertGreater(weight, 0)

    def test_a_sign_moves_as_a_whole_to_the_asked_place_and_leaves_no_ghost(self):
        b = next(x for x in bk.BUTTONS if x.name == "backbut")
        image = self.square(10, 20)
        moved = bk.moved_glyph(image, image, b, (7.0, -3.5), (40, 40))
        cx, cy, _ = bk.glyph_centre(moved, (40, 40), b.excess)
        self.assertAlmostEqual(cx, 20.0, delta=0.05)
        self.assertAlmostEqual(cy, 19.5, delta=0.05)
        old = at(moved, 12, 22)          # where the sign stood: the face colour again
        self.assertLess(old[0] - old[1], 30)


class RimShiftTests(unittest.TestCase):
    """ARC-UI-5203 (option A): the pressed NextBut's rim moves, its sign and its alpha stay."""

    def test_only_the_pressed_next_plate_has_a_rim_shift(self):
        by = {b.name: b.rim for b in bk.BUTTONS}
        self.assertEqual(by["nextbut"], (("pressed", -0.50, -0.24),))
        self.assertEqual([name for name, rim in by.items() if rim], ["nextbut"])

    def test_the_colour_moves_by_the_shift_the_sign_and_the_alpha_stay(self):
        b = next(x for x in bk.BUTTONS if x.name == "nextbut")
        size = 80                                     # 80 px for the 61-unit art
        art = (61, 61)
        image = pngio.Image(size, size, bytearray(size * size * 4))
        for y in range(size):                         # a vertical edge at x = 40 (dark left, olive right), an opaque alpha with a hole at the edge of the image
            for x in range(size):
                colour = (60, 70, 20) if x >= 40 else (10, 10, 4)
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*colour, 255 if x > 2 else 90))
        for y in range(36, 46):                       # a green sign
            for x in range(52, 62):
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 3] = bytes((20, 200, 60))
        scale = size / art[0]
        out = bk.shift_rim(image, b, (-1.0, 0.0), art)    # the colour moves one unit left
        edge_in = next(x for x in range(size) if image.data[(20 * size + x) * 4] > 30)
        edge_out = next(x for x in range(size) if out.data[(20 * size + x) * 4] > 30)
        self.assertAlmostEqual(edge_in - edge_out, scale, delta=0.6)
        self.assertEqual(bytes(out.data[3::4]), bytes(image.data[3::4]), "the alpha is the part's own")
        k = (40 * size + 57) * 4
        self.assertEqual(tuple(out.data[k:k + 3]), (20, 200, 60), "the sign's pixels stay")


class CommandTests(unittest.TestCase):
    def test_build_dry_run_writes_nothing_and_check_passes(self):
        by = {b.name: b for b in bk.BUTTONS}
        b = by["magickweapon_butt"]
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder, [b], {b.name: ((17.5, 17.5), 16.0)})
            with contextlib.redirect_stdout(io.StringIO()) as out:
                # check wants the original frames too
                frames = root / "census" / "frames" / b.folder
                frames.mkdir(parents=True)
                for number in b.frames.values():
                    pngio.write(frames / f"f{number}.png", pngio.Image(35, 36, bytearray(35 * 36 * 4)))
                self.assertEqual(bk.main(["check", "--local-root", str(root), "--only", b.name]), 0)
                self.assertEqual(bk.main(["build", "--local-root", str(root), "--only", b.name, "--dry-run"]), 0)
            self.assertIn("DRY-RUN PASS", out.getvalue())
            self.assertEqual(list((root / "masters").iterdir()), [])

    def test_an_unknown_name_is_refused(self):
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(bk.main(["check", "--local-root", "/nonexistent", "--only", "nosuch"]), 2)


if __name__ == "__main__":
    unittest.main()
