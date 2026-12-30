"""ARC-UI-3270: tests of the small brass-ringed button kit tool on synthetic pictures (no art): the table, the brass tone, each family's face, the sheet of the generated set and the commands."""
from __future__ import annotations

import contextlib
import hashlib
import io
import json
import math
import re
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.kit import bake
from tools.steamwoven_ui.menus import big_button_kit as bbk
from tools.steamwoven_ui.shared import fit, pngio, tone_check
from tools.steamwoven_ui.maps import marker_kit as mk
from tools.steamwoven_ui.controls import ring_kit as rk
from tools.steamwoven_ui.sheet import school_kit as sk

PACKED = rk.ring_named("lil_accept")     # art 823, 28 x 29 units, master 102 x 102, three frames, from the pack
TWO = rk.ring_named("tiny_butt")         # art 340, two frames, from the pack
BRASSY, DOME, RED = (170, 120, 50), (30, 30, 8), (200, 10, 10)


def pixel(image: pngio.Image, x: int, y: int) -> tuple[int, ...]:
    return tuple(image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4])


def disc(w: int, h: int, cx: float, cy: float, radius: float, ring=BRASSY, dome=DOME, ground=(30, 200, 30, 0)) -> pngio.Image:
    """A w x h picture: a disc of `dome` colour with a ring of `ring` colour from 0.74 of the radius, on `ground` (RGBA)."""
    image = pngio.Image(w, h, bytearray(bytes(ground) * (w * h)))
    for y in range(h):
        for x in range(w):
            d = math.hypot(x + 0.5 - cx, y + 0.5 - cy)
            if d <= radius:
                image.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((*(ring if d >= 0.74 * radius else dome), 255))
    return image


def box(image: pngio.Image, x0: int, y0: int, x1: int, y1: int, colour) -> None:
    for y in range(y0, y1):
        for x in range(x0, x1):
            image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 4] = bytes((*colour, 255))


def pack_frame(ring: rk.Ring, dome=DOME, hole: bool = False) -> pngio.Image:
    """A pack frame of 4 px per unit with the button's disc (a little wider than the cut) on a transparent ground; `hole` makes the middle transparent."""
    c = ring.circle
    image = disc(c.width * 4, c.height * 4, c.cx * 4, c.cy * 4, c.cut * 4 + 1, dome=dome)
    if hole:
        for y in range(image.h):
            for x in range(image.w):
                if math.hypot(x + 0.5 - c.cx * 4, y + 0.5 - c.cy * 4) < 8:
                    image.data[(y * image.w + x) * 4 + 3] = 0
    return image


def generated_sheet(shift: int = 7) -> pngio.Image:
    """The generated plus and minus sheet at a quarter size: 3 x 2 cells of 128 px, each a disc on grey with a red bar (`shift` px right of the middle); the Minus's ring is brass, the Plus's another colour."""
    sheet = pngio.Image(384, 256, bytearray(bytes((128, 128, 128, 255)) * (384 * 256)))
    for row in range(2):
        for column in range(3):
            cx, cy = column * 128 + 64, row * 128 + 64
            cell = disc(128, 128, 64, 64, 128 * rk.CELL_SHARE, ring=BRASSY if row == 0 else (60, 60, 200), ground=(128, 128, 128, 255))
            box(cell, 64 - 10 + shift, 61, 64 + 10 + shift, 67, (200 + 20 * column, 10, 10))
            rk.paste(sheet, cell, cx - 64, cy - 64)
    return sheet


def original(ring: rk.Ring, cells: dict) -> pngio.Image:
    """An original frame in cells: an olive disc with `cells` {(x, y): colour} on it."""
    image = disc(ring.circle.width, ring.circle.height, 11.5, 11.5, 11.5, ring=(100, 80, 30))
    for (x, y), colour in cells.items():
        box(image, x, y, x + 1, y + 1, colour)
    return image


WEDGE_CELLS = {(x, y): RED for x, half in zip(range(9, 15), (6, 5, 4, 3, 2, 1)) for y in range(11 - half, 12 + half)}          # points right
ARROW_CELLS = {**{(x, y): RED for x in range(7, 12) for y in range(9, 14)}, **{(x, y): RED for x, half in zip(range(12, 18), (4, 4, 3, 2, 1, 0)) for y in range(11 - half, 12 + half)}}


def generated(path: Path, picture: pngio.Image) -> None:
    """A generated picture and the record the batch runner leaves beside it."""
    path.parent.mkdir(parents=True, exist_ok=True)
    pngio.write(path, picture)
    path.with_suffix(".provenance.json").write_text("{}", encoding="utf-8")


def tree(folder: str, bar_shift: int = 7) -> Path:
    """`<folder>/local/` with every input: the pack frames of the pack buttons, the generated sheet, the marker sheet and the original frames; returns `<folder>/local/steamwoven-ui`."""
    local = Path(folder) / "local"
    root = local / "steamwoven-ui"
    pack = local / sk.PACK_DIR
    (pack / "interface").mkdir(parents=True)
    rows = ["screen\tkind\tart\tframe\tpath\tlegacy_w\tlegacy_h\thd_w\thd_h\tslice\talpha\treview\tsha12\n"]
    for ring in rk.RINGS:
        for state in ring.states:
            number = rk.STATE_FRAMES[state]
            if ring.method == "pack":
                pngio.write(pack / "interface" / f"{ring.name}-f{number:03d}.png", pack_frame(ring))
                rows.append(f"x\tbuttons\t{ring.name}\t{number}\tinterface/{ring.name}-f{number:03d}.png\t1\t1\t1\t1\ts\tmasked\tunreviewed\tabc123def45{number}\n")
            if ring.method in ("wedge", "arrow"):
                path = root / "census" / "frames" / ring.folder / f"f{number}.png"
                path.parent.mkdir(parents=True, exist_ok=True)
                pngio.write(path, original(ring, WEDGE_CELLS if ring.method == "wedge" else ARROW_CELLS))
    (pack / "index.tsv").write_text("".join(rows), encoding="utf-8")
    generated(rk.sheet_path(root), generated_sheet(bar_shift))
    markers = pngio.Image(192, 128, bytearray(bytes((255, 0, 255, 255)) * (192 * 128)))
    for index, colour in enumerate(((240, 240, 240), (200, 220, 90), (240, 240, 240), (240, 240, 240))):   # the cells in `marker_kit.SHEET_ORDER`
        column, row = index % 3, index // 3
        box(markers, column * 64 + 16, row * 64 + 12, column * 64 + 48, row * 64 + 52, colour)
    generated(rk.marker_sheet(root, "mmb_chest"), markers)
    skull = pngio.Image(64, 64, bytearray(bytes((255, 0, 255, 255)) * (64 * 64)))
    box(skull, 8, 8, 56, 56, (250, 250, 250))
    generated(rk.marker_sheet(root, "mmb_skull"), skull)
    return root


def run(*argv: str) -> tuple[int, str]:
    out, err = io.StringIO(), io.StringIO()
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
        code = rk.main(list(argv))
    return code, out.getvalue() + err.getvalue()


def at(ring: rk.Ring, image: pngio.Image, ux: float, uy: float) -> tuple[int, ...]:
    return pixel(image, int(ux * image.w / ring.circle.width), int(uy * image.h / ring.circle.height))


def at_alpha(ring, image, ux, uy):
    return image.data[(int(uy * image.h / ring.circle.height) * image.w + int(ux * image.w / ring.circle.width)) * 4 + 3]


class ThinRingLightTests(unittest.TestCase):
    def test_the_thin_ring_is_lit_from_the_upper_left_and_the_dome_keeps_its_shading(self):
        ring = rk.ring_named("char_minus")
        c, (w, h) = ring.circle, ring.master
        flat = pngio.Image(w, h, bytearray(bytes((120, 90, 50, 255)) * (w * h)))
        lit = rk.thin_lit(flat, ring)
        at_ring = 0.92 * c.cut / math.sqrt(2)
        self.assertGreater(at(ring, lit, c.cx - at_ring, c.cy - at_ring)[0], 1.6 * at(ring, lit, c.cx + at_ring, c.cy + at_ring)[0])
        self.assertEqual(at(ring, lit, c.cx, c.cy)[:3], (120, 90, 50))

    def test_the_light_is_a_crest_with_a_shaded_foot_and_turns_evenly_round_the_ring(self):
        self.assertEqual((len(rk.THIN_RELIEF), {len(row) for row in rk.THIN_RELIEF}), (len(rk.THIN_BRASS), {len(rk.THIN_SHARES)}))
        for degrees in range(0, 360, 5):
            crest = max(rk.thin_light(degrees, share / 100) for share in range(80, 101))
            self.assertGreater(crest, 1.15 * rk.thin_light(degrees, 0.80))
            self.assertGreater(crest, 1.1 * rk.thin_light(degrees, 1.0))
            for share in rk.THIN_SHARES:
                self.assertLess(abs(rk.thin_light(degrees, share) - rk.thin_light(degrees + 5, share)), 15)      # no step
            self.assertAlmostEqual(sum(a * b for a, b in zip(rk.thin_brass(degrees), (0.299, 0.587, 0.114))), 1.0, delta=0.02)
        self.assertAlmostEqual(rk.thin_light(-90, 0.95), rk.thin_light(270, 0.95))


class TableTests(unittest.TestCase):
    def test_the_sixteen_arts_of_the_issue_once_each_by_the_owners_methods(self):
        self.assertEqual(sorted(r.art for r in rk.RINGS), [23, 24, 145, 146, 147, 148, 299, 338, 339, 340, 757, 758, 770, 771, 823, 824])
        by_method = {m: sorted(r.art for r in rk.RINGS if r.method == m) for m in ("codex", "marker", "wedge", "arrow", "pack")}
        self.assertEqual(by_method, {"codex": [23, 24, 770, 771], "marker": [145, 146, 147, 148], "wedge": [757, 758], "arrow": [299], "pack": [338, 339, 340, 823, 824]})

    def test_the_plus_and_minus_stand_on_the_sheets_socket_centres(self):
        centres = {r.art: (r.circle.cx, r.circle.cy, round(2 * r.circle.cut, 3)) for r in rk.RINGS if r.method == "codex"}
        self.assertEqual(centres, {23: (9.5, 9.5, 14.2), 24: (10.5, 9.5, 14.2), 770: (10.5, 10.0, 15.4), 771: (10.5, 10.0, 15.4)})

    def test_the_plus_and_minus_leave_the_brass_round_their_thin_ring_to_the_fixture(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            for ring in (r for r in rk.RINGS if r.method == "codex"):
                c, plate = ring.circle, rk.thin_plate(root, ring)
                self.assertEqual(at_alpha(ring, plate, c.cx, c.cy - c.cut - 0.5), 0)      # nothing of the button beyond the original's thin ring
                self.assertEqual(at_alpha(ring, plate, c.cx, c.cy - c.cut + 0.5), 255)
                self.assertGreater(at(ring, plate, c.cx, c.cy - 0.95 * c.cut)[0], at(ring, plate, c.cx, c.cy - 0.7 * c.cut)[0] + 40)   # brass, and dome inside it

    def test_two_frame_arts_have_no_hover_and_the_empty_fourth_frame_has_no_part(self):
        self.assertEqual(TWO.states, ("idle", "pressed"))
        self.assertEqual(rk.ring_named("char_minus").states, ("idle", "pressed", "hover"))
        self.assertEqual([i for i, _ in rk.idents(TWO)], ["plate.tiny_butt", "glyph.tiny_butt", "plate.tiny_butt_pressed"])

    def test_every_circle_lies_in_its_art_but_for_the_stated_overshoot(self):
        for ring in rk.RINGS:
            c = ring.circle
            self.assertGreaterEqual(min(c.cx - c.cut, c.cy - c.cut, c.width - c.cx - c.cut, c.height - c.cy - c.cut), -rk.OVERSHOOT, ring.name)
            self.assertGreater(c.radius, 0.34 * c.width, ring.name)

    def test_the_manifest_rows_of_the_slice(self):
        manifest = {p["id"]: p for p in json.loads(sk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        total = 0
        for ring in rk.RINGS:
            for ident, state in rk.idents(ring):
                row = manifest[ident]
                prefix = "rule" if state is None or ring.method == "pack" else "codex"
                self.assertEqual((row["status"], row["provenance"], row["batch"]), ("master", f"rule:{fit.BOTTOM_STRIP_PARTS[ident]}:{ident}" if ident in fit.BOTTOM_STRIP_PARTS else f"{prefix}:ring_kit:{ident}", "B-BUTTONS"), ident)     # ARC-UI-5993, ARC-UI-6170: the arrow and three marker faces have writers of their own
                total += 1
            plate = manifest[f"plate.{ring.name}"]
            self.assertEqual((tuple(plate["size"]), plate["frames"], plate["source_arts"]), (ring.master, ring.frames, [str(ring.art)]), ring.name)
            self.assertEqual(f"plate.{ring.name}_hover" in manifest, ring.frames >= 3, ring.name)
        self.assertEqual(total, 57)

    def test_the_shadow_grows_with_the_parts_diameter(self):
        base = sk.Shadow(13 / 3.6, 16 / 3.6, 0.7)
        small, large = sk.shadow_of(sk.Circle(19, 19, 9.5, 9.5, 8.6, 0.4)), sk.shadow_of(sk.Circle(24, 24, 12, 12, 11.35, 0.4))
        self.assertAlmostEqual(large.offset, base.offset, places=4)     # a cut diameter of 23.5 units keeps the accepted numbers
        self.assertAlmostEqual(small.offset, base.offset * 18 / 23.5, places=4)
        self.assertAlmostEqual(small.sigma, base.sigma * 18 / 23.5, places=4)
        self.assertEqual(small.strength, base.strength)


class PartTests(unittest.TestCase):
    def test_bled_colours_the_transparent_pixels_from_their_neighbours_and_keeps_the_opaque_ones(self):
        frame = pngio.Image(3, 1, bytearray(bytes((10, 20, 30, 255)) + bytes((0, 0, 0, 0)) + bytes((90, 90, 90, 100))))
        out = rk.bled(frame)
        self.assertEqual([pixel(out, x, 0) for x in range(3)], [(10, 20, 30, 255)] * 3)

    def test_a_frame_with_nothing_opaque_is_refused(self):
        with self.assertRaises(rk.RingError):
            rk.bled(pngio.Image(2, 2, bytearray(16)))

    def test_the_packs_own_alpha_is_not_used_and_the_cut_is_round(self):
        part = rk.part_of(PACKED, pack_frame(PACKED, hole=True))
        c, (w, h) = PACKED.circle, PACKED.master
        self.assertEqual((part.w, part.h), (w, h))
        self.assertEqual(at(PACKED, part, c.cx, c.cy), (*DOME, 255))                # the pack's hole is filled
        for corner in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)):
            self.assertEqual(pixel(part, *corner)[3], 0)

    def test_only_the_ring_is_brought_to_the_accepted_brass(self):
        part = rk.part_of(PACKED, pack_frame(PACKED))
        out = rk.toned(part, PACKED.circle, rk.INNER["pack"])
        c = PACKED.circle
        self.assertEqual(at(PACKED, out, c.cx, c.cy), (*DOME, 255))
        r, g, b, _ = at(PACKED, out, c.cx - 0.92 * c.cut, c.cy)
        lightness, a, bb = tone_check._pixel_lab(r, g, b)
        self.assertAlmostEqual(lightness, rk.BRASS[0], delta=3)
        self.assertAlmostEqual(math.hypot(a, bb), rk.BRASS[1], delta=3)
        self.assertAlmostEqual(math.degrees(math.atan2(bb, a)), rk.BRASS[2], delta=4)

    def test_a_message_buttons_symbol_is_its_markers_drawing(self):
        self.assertEqual([rk.marker_name(r.name) for r in rk.RINGS if r.method == "marker"], list(mk.SHEET_ORDER[:4]))
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            symbol = rk.marker_symbol(root, "mmb_note")                                   # the second cell of the sheet, its ground keyed out
            self.assertEqual((symbol.w, symbol.h, pixel(symbol, 0, 0)), (32, 40, (200, 220, 90, 255)))
            self.assertEqual(pixel(rk.marker_symbol(root, "mmb_skull"), 0, 0)[:3], (250, 250, 250))   # the redrawn skull, not the sheet's cell
            self.assertEqual(rk.marker_sheet(root, "mmb_skull").name, "skull-neutral.png")

    def test_a_triangle_is_fitted_to_the_red_cells_with_its_tip_at_the_short_end(self):
        wedge = rk.fit_wedge(original(rk.ring_named("mpcyclerightbutton"), WEDGE_CELLS))
        self.assertEqual((wedge.tip, wedge.base, wedge.axis, wedge.colour), (15, 9, 11.5, RED))
        self.assertTrue(wedge.holds(10, 11.5))
        self.assertFalse(wedge.holds(14, 6))
        with self.assertRaises(rk.RingError):
            rk.fit_wedge(original(rk.ring_named("mpcyclerightbutton"), {}))

    def test_a_lit_arrow_glows_from_the_middle_and_the_idle_one_is_flat(self):
        # ARC-UI-4801: the original's hover and pressed arrows are full red with the other channels a round bump (peak GLOW_PEAK) round the middle of the button; idle is flat dark red.
        self.assertEqual(rk.glow_colour(11.5, rk.GLOW_CENTRE_X, 11.5 + rk.GLOW_CENTRE_DY), (255, round(rk.GLOW_PEAK), round(rk.GLOW_PEAK)))
        near, far = rk.glow_colour(11.5, 11.5, 11.5), rk.glow_colour(11.5, 8.5, 5.5)
        self.assertGreater(near[1], 130)
        self.assertLess(far[1], 25)
        self.assertEqual((near[0], far[0]), (255, 255))
        dark = (138, 0, 0)
        cells = {k: dark for k in WEDGE_CELLS}
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            ring = rk.ring_named("mpcycleleftbutton")
            frame = original(ring, {(23 - x - 1, y): dark for (x, y) in cells})   # points left
            idle, lit = rk.wedge_face(root, ring, frame, "idle"), rk.wedge_face(root, ring, frame, "hover")
            middle = at(ring, lit, rk.GLOW_CENTRE_X, 11.5 + rk.GLOW_CENTRE_DY)
            self.assertGreater(middle[1], 110)
            self.assertEqual(at(ring, idle, rk.GLOW_CENTRE_X, 11.5 + rk.GLOW_CENTRE_DY)[:3], dark)

    def test_a_cycle_arrow_lies_in_a_cut_lit_from_the_upper_left(self):
        # ARC-UI-4290: in all three frames the walls of the cut on the light's side are black, the wall across from it is lit; the triangle itself stays solid.
        dark = (138, 0, 0)
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            left, right = rk.ring_named("mpcycleleftbutton"), rk.ring_named("mpcyclerightbutton")
            for ring, cells in ((left, {(23 - x - 1, y): dark for (x, y) in WEDGE_CELLS}), (right, {k: dark for k in WEDGE_CELLS})):
                frame = original(ring, cells)
                wedge = rk.fit_wedge(frame)
                layer = rk.wall_layer(ring, wedge, 0.0, 0.0)
                side = -1 if wedge.tip > wedge.base else 1                       # from the base into the triangle's outside
                base = at(ring, layer, wedge.base + side * 0.5, wedge.axis)
                slope = {name: at(ring, layer, (wedge.tip + wedge.base) / 2, wedge.axis + sign * (wedge.half / 2 + 0.6)) for name, sign in (("upper", -1), ("lower", 1))}
                for name, seen in {"base": base, **slope}.items():
                    if rk.WALLS[ring.name][name][0] < 0:
                        self.assertEqual(seen[:3], (0, 0, 0), (ring.name, name))
                        self.assertGreater(seen[3], 150, (ring.name, name))
                    else:
                        self.assertGreater(seen[0], 60, (ring.name, name))
                        self.assertLess(seen[2], 30, (ring.name, name))
                top, bottom = wedge.axis - wedge.half, wedge.axis + wedge.half      # the shadow does not run round the corners: it ends about a unit above and level with the lower one
                black = [y for x in range(23) for y in (top - 1.6, bottom + 0.5) if at(ring, layer, x + 0.5, y)[3] and at(ring, layer, x + 0.5, y)[0] == 0]
                self.assertEqual(black, [], ring.name)
                self.assertEqual(at(ring, layer, wedge.axis, 1.0)[3], 0)         # the dome away from the cut is untouched
                for state in ("idle", "hover", "pressed"):
                    face = rk.wedge_face(root, ring, frame, state)
                    dx, dy = rk.symbol_shift(ring)
                    red = at(ring, face, (wedge.tip + 2 * wedge.base) / 3 + dx, wedge.axis + dy)
                    self.assertEqual(red[0], 138 if state == "idle" else 255, (ring.name, state))
        self.assertLess(rk.WALLS["mpcycleleftbutton"]["upper"][0], 0)
        self.assertLess(rk.WALLS["mpcyclerightbutton"]["base"][0], 0)

    def test_the_cuts_walls_run_into_each_other_round_a_corner(self):
        wedge = rk.Wedge(16, 10, 11.5, 6.0, (138, 0, 0))
        walls = rk.WALLS["mpcyclerightbutton"]
        self.assertEqual(rk.wall_at(wedge, walls, 11, 11.5)[1], 0.0)                    # inside the triangle
        tone, share = rk.wall_at(wedge, walls, 16.5, 11.5)                                # off the tip, between the shadow and the light
        self.assertTrue(walls["upper"][0] < tone < walls["lower"][0])
        self.assertGreater(share, 0)
        self.assertEqual(rk.wall_at(wedge, walls, 9.5, 11.5)[0], -1.0)

    def test_the_reflection_is_scaled_in_the_upper_left_only(self):
        ring = rk.ring_named("mpcycleleftbutton")
        c = ring.circle
        k = 84 / c.width
        face = pngio.Image(84, 84, bytearray(bytes((40, 40, 40, 255)) * (84 * 84)))
        for y in range(84):
            for x in range(84):
                if math.hypot(x + 0.5 - c.cx * k, y + 0.5 - c.cy * k) > c.cut * k:
                    face.data[(y * 84 + x) * 4 + 3] = 0
        for corner in ((14, 14), (62, 62)):   # an equal bright patch in the upper left and in the lower right
            box(face, corner[0], corner[1], corner[0] + 5, corner[1] + 5, (100, 100, 100))
        for gain, upper in ((1.0, 100), (2.0, 160), (0.0, 40)):
            copy = pngio.Image(84, 84, bytearray(face.data))
            rk.scale_reflection(copy, ring, gain)
            self.assertEqual(pixel(copy, 16, 16)[0], upper, gain)
            self.assertEqual(pixel(copy, 64, 64)[0], 100, gain)            # the lower right is not the reflection
            self.assertEqual(pixel(copy, 42, 42)[0], 40, gain)
        self.assertEqual(rk.REFLECTION_GAIN.keys(), {"idle", "hover", "pressed"})
        self.assertGreater(rk.REFLECTION_GAIN["hover"], rk.REFLECTION_GAIN["pressed"])   # hover shines brighter than pressed, as the original's does

    def test_the_cycle_arrows_take_a_gain_per_size_and_the_master_keeps_its_own(self):
        self.assertEqual(rk.step_gain("x1", "mpcycleleftbutton", "idle"), rk.REFLECTION_GAIN["idle"])         # a step without an entry keeps the master's gain
        self.assertEqual(rk.step_gain("x1-3", "sm_rightarrow", "pressed"), rk.REFLECTION_GAIN["pressed"])
        for step, by_name in rk.STEP_REFLECTION_GAIN.items():
            self.assertIn(step, bake.STEPS)
            for name, by_state in by_name.items():
                self.assertEqual(rk.ring_named(name).method, "wedge", name)
                self.assertTrue(set(by_state) <= set(rk.REFLECTION_GAIN), (step, name))
                self.assertEqual(by_state["idle"], by_state["hover"], (step, name))   # the original's idle frame shines as its hover frame
                self.assertGreater(by_state["hover"], by_state.get("pressed", 0.0))

    def test_an_arrows_step_pictures_are_the_masters_face_with_the_steps_gain(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            ring = rk.ring_named("mpcycleleftbutton")
            frames = root / "census" / "frames"
            saved = rk.STEP_REFLECTION_GAIN
            rk.STEP_REFLECTION_GAIN = {"x1-3": {"mpcycleleftbutton": {"idle": 1.0, "hover": 1.0, "pressed": 1.0}}}
            try:
                pictures = rk.step_pictures(root, frames, ring)
                master = rk.face_of(root, frames, ring, "idle", 1.0)
            finally:
                rk.STEP_REFLECTION_GAIN = saved
        self.assertEqual(set(pictures), {"x1-3"})
        self.assertEqual(set(pictures["x1-3"]), {"plate.mpcycleleftbutton", "plate.mpcycleleftbutton_hover", "plate.mpcycleleftbutton_pressed"})
        reduced = bake.resample(master, "x1-3")
        self.assertEqual((pictures["x1-3"]["plate.mpcycleleftbutton"].w, pictures["x1-3"]["plate.mpcycleleftbutton"].h), (reduced.w, reduced.h))
        self.assertEqual(bytes(pictures["x1-3"]["plate.mpcycleleftbutton"].data), bytes(reduced.data))

    def test_an_arrow_is_a_shaft_and_a_head(self):
        arrow = rk.fit_arrow(ARROW_CELLS)
        self.assertEqual((arrow.left, arrow.neck), (7, 12))
        self.assertEqual((arrow.shaft_top, arrow.shaft_bottom), (9, 14))
        self.assertTrue(arrow.holds(8, 11.5) and arrow.holds(12.5, 8.5) and arrow.holds(17.5, 11.5))
        self.assertFalse(arrow.holds(8, 8))
        with self.assertRaises(rk.RingError):
            rk.fit_arrow({(1, 1): RED})


class ArrowStateTests(unittest.TestCase):
    def test_a_checkered_idle_and_a_glowing_state_keep_one_outline(self):
        ring = rk.ring_named("sm_rightarrow")
        checker = {k: (150, 0, 30) if sum(k) % 2 else (124, 0, 25) for k in ARROW_CELLS}
        lit = {**{k: (150, 0, 25) for k in ARROW_CELLS}, **{k: (255, 90, 90) for k in ARROW_CELLS if 8 <= k[0] <= 14}}
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            frames = root / "census" / "frames"
            for number, cells in ((0, checker), (1, lit)):
                pngio.write(frames / ring.folder / f"f{number}.png", original(ring, cells))
            plate = rk.empty_plate(root, ring)
            faces = [rk.face_of(root, frames, ring, state) for state in ("idle", "pressed")]
            for x, y in ((7.5, 11.5), (12.5, 7.5), (17.9, 11.5), (13.5, 14.5)):   # the shaft's end, the head's top, the tip, the head's lower side
                self.assertTrue(rk.fit_arrow(checker).holds(x, y), (x, y))
                for face in faces:
                    self.assertGreater(at(ring, face, x, y)[0], at(ring, plate, x, y)[0] + 60, (x, y))


class FaceTests(unittest.TestCase):
    def test_every_plus_and_minus_stands_on_the_idle_minus_ring(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            frames = root / "census" / "frames"
            minus, plus = rk.ring_named("char_minus"), rk.ring_named("char_htftplus")
            a, b = rk.face_of(root, frames, minus, "idle"), rk.face_of(root, frames, plus, "hover")

            def brass(ring, face):      # the mean of the ring, sampled evenly round it and across it
                points = [(ring.circle.cx + share / 100 * ring.circle.cut * math.cos(math.radians(turn)), ring.circle.cy + share / 100 * ring.circle.cut * math.sin(math.radians(turn))) for turn in range(0, 360, 5) for share in range(84, 97)]
                return [sum(at(ring, face, x, y)[i] for x, y in points) / len(points) for i in range(3)]

            ring_a, ring_b = brass(minus, a), brass(plus, b)
            self.assertLess(max(abs(x * rk.THIN_LARGE - y) for x, y in zip(ring_a, ring_b)), 6)       # the sheet's blue Plus ring is never used; the larger pair is as much darker
            self.assertGreater(ring_b[0], ring_b[2])

    def test_a_bar_drawn_far_beside_the_middle_still_leaves_the_plate_clean(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder, bar_shift=17)                                          # past the bar's box unless the dome is centred first
            ring = rk.ring_named("char_minus")
            c = ring.circle
            plate = rk.empty_plate(root, ring)
            reds = [(i % plate.w, i // plate.w) for i in range(plate.w * plate.h)
                    if plate.data[i * 4] > 90 and plate.data[i * 4 + 1] < 40 and math.hypot((i % plate.w + 0.5) * c.width / plate.w - c.cx, (i // plate.w + 0.5) * c.height / plate.h - c.cy) < 0.7 * c.cut]
            self.assertEqual(reds, [])

    def test_one_thin_stroke_cut_into_the_glass_of_every_plus_and_minus_and_a_pressed_halo_tight_to_it(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            frames = root / "census" / "frames"
            for name in ("char_minus", "char_htftminus", "char_plus"):
                ring = rk.ring_named(name)
                c = ring.circle
                idle, hover, pressed = (rk.face_of(root, frames, ring, s) for s in ("idle", "hover", "pressed"))
                length, thickness = rk.SIGN_LENGTH, rk.SIGN_THICKNESS
                self.assertEqual((length, thickness), (5.0, 1.0))                              # the original's, on both sizes (#6103)
                self.assertAlmostEqual(at(ring, idle, c.cx, c.cy)[0], 163, delta=8)
                self.assertGreater(at(ring, hover, c.cx, c.cy)[0], 240)
                self.assertGreater(at(ring, pressed, c.cx, c.cy)[1], 85)                       # the pink of the pressed sign
                inside, outside = (c.cx - 0.3 * length, c.cy + 0.1 * thickness), (c.cx - 0.3 * length, c.cy + 0.5 * thickness + 0.7)
                self.assertGreater(at(ring, hover, *inside)[0], 240)                           # the stroke is that thick
                self.assertEqual(at(ring, hover, *outside), at(ring, idle, *outside))          # nothing but the sign changes on hover
                self.assertGreater(at(ring, pressed, *outside)[0], at(ring, idle, *outside)[0] + 40)   # the red halo beside a pressed sign
                far = (c.cx + 0.45 * c.cut, c.cy + 0.45 * c.cut)
                self.assertLessEqual(at(ring, pressed, *far)[0], at(ring, idle, *far)[0])      # the dome further out stays dark
                bare = rk.thin_plate(root, ring)
                slot, glass = (c.cx - 0.3 * length, c.cy - 0.5 * thickness - 0.55), ((c.cx + 1.2, c.cy + 1.1) if "plus" in name else (c.cx + 2.4, c.cy + 0.95))
                self.assertLess(sum(at(ring, idle, *slot)[:3]), 0.3 * sum(at(ring, bare, *slot)[:3]))        # the slot's black wall above the stroke
                self.assertGreater(at(ring, idle, *glass)[1], at(ring, bare, *glass)[1] + 15)                # the olive light at the lower right
                self.assertGreaterEqual(at(ring, pressed, *slot)[0], at(ring, bare, *slot)[0])               # a pressed sign is lit, not shaded
                left = (c.cx - 1.05, c.cy + 0.3 * length)
                self.assertEqual(sum(at(ring, idle, *left)[:3]) < 0.3 * sum(at(ring, bare, *left)[:3]), "plus" in name)      # and left of the upright one
                end, under = (c.cx - 0.5 * length - 0.5, c.cy), (c.cx - 0.5, c.cy + 0.5 * thickness + 0.5)
                self.assertEqual(sum(at(ring, idle, *end)[:3]) < 0.3 * sum(at(ring, bare, *end)[:3]), "plus" in name)        # a wall at the left end of the plus only
                if "minus" in name:
                    self.assertGreater(at(ring, idle, *under)[1], at(ring, bare, *under)[1] + 4)                              # the faint light under the minus
                self.assertEqual(at(ring, hover, c.cx - 0.3 * length, c.cy)[:3], at(ring, hover, c.cx + 0.3 * length, c.cy)[:3])      # an even red
                upright = (c.cx, c.cy + 0.4 * length)
                self.assertEqual(at(ring, hover, *upright)[0] > 240, "plus" in name)

    def test_the_symbol_buttons_stand_on_the_socket_dome_and_the_idle_symbol_is_dimmed(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            frames = root / "census" / "frames"
            ring = rk.ring_named("mmb_chest")
            idle, lit = rk.face_of(root, frames, ring, "idle"), rk.face_of(root, frames, ring, "pressed")
            x0, y0, x1, y1 = rk.SYMBOL_BOXES[ring.name]
            dx, dy = rk.symbol_shift(ring)
            middle = ((x0 + x1) / 2 + dx, (y0 + y1) / 2 + dy)
            self.assertEqual(at(ring, lit, *middle)[:3], (240, 240, 240))
            self.assertAlmostEqual(at(ring, idle, *middle)[0], 240 * rk.IDLE_DIM[ring.name], delta=2)
            plate = rk.dome_plate(root, ring)
            centre = at(ring, plate, ring.circle.cx, ring.circle.cy)
            self.assertLess(centre[0], 60)                                             # the bar is gone from the plate
            arrow = rk.ring_named("mpcyclerightbutton")
            self.assertGreater(at(arrow, rk.face_of(root, frames, arrow, "idle"), 11, 11.5)[0], 150)

    def test_a_socket_dome_has_no_ring_and_fills_the_inside_of_the_sockets_ring(self):
        domes = [r for r in rk.RINGS if r.method in ("marker", "wedge")]
        self.assertEqual({(r.circle.cx, r.circle.cy, round(r.circle.cut, 3)) for r in domes}, {(11.5, 11.5, rk.SOCKET_DOME_CUT)})
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            for ring in domes:
                c = ring.circle
                plate = rk.dome_plate(root, ring)
                for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                    inside = at(ring, plate, c.cx + 0.95 * c.cut * dx, c.cy + 0.95 * c.cut * dy)
                    self.assertEqual(inside[3], 255, ring.name)
                    self.assertLess(inside[0], 60, ring.name)                          # the dome to its edge: no brass
                    self.assertEqual(at(ring, plate, c.cx + 1.03 * c.cut * dx, c.cy + 1.03 * c.cut * dy)[3], 0, ring.name)

    def test_a_socket_domes_right_rim_is_lit_and_its_lower_right_rim_is_near_black(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            ring = rk.ring_named("mpcycleleftbutton")
            c = ring.circle
            before = rk.dome_plate(root, ring)
            with mock.patch.object(rk, "shade_edge"):
                plain = rk.dome_plate(root, ring)
            spot = lambda face, r, angle: at(ring, face, c.cx + r * math.cos(math.radians(angle)), c.cy + r * math.sin(math.radians(angle)))
            lit, was = spot(before, rk.EDGE_LIGHT_R, -5), spot(plain, rk.EDGE_LIGHT_R, -5)
            self.assertGreater(lit[0], was[0] + 20)
            self.assertGreater(lit[2], was[2] + 20)                                    # a grey light, not a yellow one
            dark, was = spot(before, 10.2, 60), spot(plain, 10.2, 60)
            self.assertLess(dark[0], 0.5 * was[0])
            for r, angle in ((3.0, 0), (6.0, 60), (9.0, 180), (9.0, -135)):              # the middle, the left side and the pale arc's place stay
                self.assertEqual(spot(before, r, angle), spot(plain, r, angle))
            self.assertEqual(before.data[3::4], plain.data[3::4])

    def test_a_note_buttons_pale_arc_is_scaled_by_its_state(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            ring = rk.ring_named("mmb_chest")
            for state, gain in rk.MARKER_REFLECTION_GAIN.items():
                with mock.patch.object(rk, "dome_plate", wraps=rk.dome_plate) as made:
                    rk.face_of(root, root / "census" / "frames", ring, state)
                made.assert_called_once_with(root, ring, gain)
        self.assertLess(rk.MARKER_REFLECTION_GAIN["pressed"], 1.0)
        self.assertGreater(rk.MARKER_REFLECTION_GAIN["idle"], 1.0)

    def test_the_rims_curves_have_no_step(self):
        for turn in (rk.EDGE_LIGHT_TURN, rk.EDGE_SHADE_TURN, rk.EDGE_SHADE):
            low, high = turn[0][0], turn[-1][0]
            values = [rk.along(turn, low + (high - low) * i / 2000) for i in range(2001)]
            self.assertLess(max(abs(a - b) for a, b in zip(values, values[1:])), 0.01)
        self.assertEqual((rk.along(rk.EDGE_LIGHT_TURN, 90), rk.along(rk.EDGE_SHADE_TURN, 180)), (0.0, 0.0))

    def test_a_socket_domes_symbol_keeps_its_place_on_the_originals_dome(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            frames = root / "census" / "frames"
            for name, state in (("mmb_chest", "pressed"), ("mmb_skull", "pressed"), ("mpcyclerightbutton", "idle")):
                ring = rk.ring_named(name)
                c = ring.circle
                face, plate = rk.face_of(root, frames, ring, state), rk.dome_plate(root, ring)
                drawn = [(i % face.w, i // face.w) for i in range(face.w * face.h) if max(abs(face.data[i * 4 + k] - plate.data[i * 4 + k]) for k in range(3)) > 60]
                middle = ((min(x for x, _ in drawn) + max(x for x, _ in drawn) + 1) / 2 * c.width / face.w, (min(y for _, y in drawn) + max(y for _, y in drawn) + 1) / 2 * c.height / face.h)
                if ring.method == "marker":
                    x0, y0, x1, y1 = rk.SYMBOL_BOXES[name]
                    original_middle = ((x0 + x1) / 2, (y0 + y1) / 2)
                else:
                    original_middle = ((9 + 15) / 2, 11.5)                    # the synthetic original's triangle: columns 9 to 14, rows 5 to 17
                x, y = rk.ORIGINAL_DOME[ring.art]
                for axis, (got, was, dome, centre) in enumerate(zip(middle, original_middle, (x, y), (c.cx, c.cy))):
                    self.assertAlmostEqual(got - centre, was - dome, delta=0.2, msg=f"{name} axis {axis}")

    def test_a_missing_input_is_a_ring_error(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            arrow = rk.ring_named("sm_rightarrow")
            pngio.write(root / "census" / "frames" / arrow.folder / "f1.png", original(arrow, {}))
            with self.assertRaises(rk.RingError):
                rk.face_of(root, root / "census" / "frames", arrow, "pressed")            # a state with no red cells
            rk.marker_sheet(root, "mmb_chest").unlink()
            with self.assertRaises(rk.RingError):
                rk.face_of(root, root / "census" / "frames", rk.ring_named("mmb_chest"), "idle")
            rk.sheet_path(root).unlink()
            with self.assertRaises(rk.RingError):
                rk.face_of(root, root / "census" / "frames", rk.ring_named("char_minus"), "idle")

    def test_a_pack_frame_of_another_aspect_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            local = sk.pack_local(tree(folder))
            pngio.write(local / sk.PACK_DIR / "interface" / "tiny_butt-f000.png", pngio.Image(100, 40, bytearray(100 * 40 * 4)))
            with self.assertRaises(rk.RingError):
                rk.state_frame(local, TWO, "idle")


class CommandTests(unittest.TestCase):
    def test_a_default_build_makes_every_part_the_manifest_gives_to_it(self):
        rows = {p["id"]: p["provenance"] for p in json.loads(sk.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        ring = rk.ring_named("sm_rightarrow")
        parts = {ident: pngio.Image(1, 1, bytearray(4)) for ident, _ in rk.idents(ring)}
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(rk, "ring_parts", side_effect=lambda *_: dict(parts)), mock.patch.object(rk, "sources_of"):
            code, text = run("build", "--local-root", folder, "--only", "sm_rightarrow", "--dry-run")
            named = run("build", "--local-root", folder, "--only", "sm_rightarrow", "--dry-run", "--out", str(Path(folder) / "masters"))
        self.assertEqual(code, 0, text)
        self.assertEqual(named, (code, text))                     # the shared masters named by --out are the same folder
        made = {ident for ident in parts if f"{ident}: passed by" not in text}
        self.assertEqual(made, {ident for ident in parts if rows[ident].split(":")[1] == "ring_kit"})
        self.assertEqual(made, {"glyph.sm_rightarrow"})

    def test_a_dry_run_writes_nothing_and_a_build_writes_parts_and_records(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            only = ("--local-root", str(root), "--only", "tiny_butt,mpcycleleftbutton")
            code, text = run("build", *only, "--dry-run")
            self.assertEqual(code, 0, text)
            self.assertFalse((root / "masters").exists())
            code, text = run("build", *only)
            self.assertEqual(code, 0, text)
            self.assertEqual(len(list((root / "masters").iterdir())), 7)
            record = json.loads((root / "provenance" / "rule" / "plate.tiny_butt_pressed.json").read_text(encoding="utf-8"))
            self.assertEqual((record["rule"], record["source"]), ("ring_kit", "pack"))
            self.assertEqual([(k, v["index_sha12"]) for k, v in record["sources"].items()], [("hd-packs/interface-redraw-4x/tiny_butt-f001", "abc123def451")])
            wedge = json.loads((root / "provenance" / "rule" / "plate.mpcycleleftbutton.json").read_text(encoding="utf-8"))
            plate = ["outbox/B-BUTTONS-RING/pm.png", "outbox/B-BUTTONS-RING/pm.provenance.json"]
            self.assertEqual(sorted(wedge["sources"]), ["census/frames/757-MPCycleLeftButton/f0.png", *plate])
            with mock.patch.dict(fit.BOTTOM_STRIP_PARTS):
                del fit.BOTTOM_STRIP_PARTS["plate.mmb_skull"]     # marker_faces.py makes the kit's (ARC-UI-6170) of this dome and sign
                self.assertEqual(run("build", "--local-root", str(root), "--only", "mmb_skull")[0], 0)
            skull = json.loads((root / "provenance" / "rule" / "plate.mmb_skull.json").read_text(encoding="utf-8"))
            self.assertEqual(sorted(skull["sources"]), ["outbox/B-BUTTONS-3207-markers/skull-neutral.png", "outbox/B-BUTTONS-3207-markers/skull-neutral.provenance.json", *plate])
            glyph = json.loads((root / "provenance" / "rule" / "glyph.tiny_butt.json").read_text(encoding="utf-8"))
            self.assertEqual((glyph["empty"], glyph["sources"]), (True, {}))
            self.assertEqual(run("check", *only)[0], 0)
            record_beside = rk.sheet_path(root).with_suffix(".provenance.json")
            record_beside.unlink()
            self.assertEqual((run("check", *only)[0], run("build", *only)[0]), (1, 2))     # a picture without its record is a missing input
            record_beside.write_text("{}", encoding="utf-8")
            rk.sheet_path(root).unlink()
            self.assertEqual(run("check", *only)[0], 1)
            self.assertEqual(run("build", *only)[0], 2)

    def test_the_inbox_holds_the_one_sheet_with_its_hashes(self):
        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            pack = sk.pack_local(root.parent.parent / "local" / "steamwoven-ui") / sk.PACK_DIR
            rows = (pack / "index.tsv").read_text(encoding="utf-8")
            for ring in (rk.ring_named(n) for n in rk.SHEET_NAMES):
                for state in rk.SHEET_STATES:
                    number = rk.STATE_FRAMES[state]
                    pngio.write(pack / "interface" / f"{ring.name}-f{number:03d}.png", pack_frame(ring))
                    rows += f"x\tbuttons\t{ring.name}\t{number}\tinterface/{ring.name}-f{number:03d}.png\t1\t1\t1\t1\ts\tmasked\tunreviewed\tabc123def45{number}\n"
                    path = root / "census" / "frames" / ring.folder / f"f{number}.png"
                    path.parent.mkdir(parents=True, exist_ok=True)
                    pngio.write(path, original(ring, {}))
            (pack / "index.tsv").write_text(rows, encoding="utf-8")
            code, text = run("codex-inbox", "--local-root", str(root))
            self.assertEqual(code, 0, text)
            inbox = root / "inbox" / "B-BUTTONS-RING"
            batch = json.loads((inbox / "batch.json").read_text(encoding="utf-8"))
            self.assertEqual([i["id"] for i in batch["items"]], ["pm"])
            item = batch["items"][0]
            self.assertEqual(item["prompt_sha256"], hashlib.sha256((inbox / item["prompt_file"]).read_bytes()).hexdigest())
            self.assertEqual([(r["slot"], r["sha256"]) for r in item["references"]], [(r["slot"], hashlib.sha256((inbox / r["file"]).read_bytes()).hexdigest()) for r in item["references"]])
            self.assertEqual(item["outbox_file"], "outbox/B-BUTTONS-RING/pm.png")

    def test_an_unknown_button_or_a_missing_folder_is_an_input_error(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(run("build", "--local-root", folder, "--only", "nothing")[0], 2)
            self.assertEqual(run("check", "--local-root", str(Path(folder) / "absent"))[0], 2)


class SheetTests(unittest.TestCase):
    def test_no_sheet_draws_or_names_a_shadow_under_a_part_in_a_socket(self):
        """ARC-UI-3399, ARC-UI-5594: the owner composite and the actual-size strip cast the shadow under the ringed buttons outside a socket only, as the viewer does (#3321, #3347), and the labels say so."""
        signs = ("char_minus", "char_plus", "char_htftminus", "char_htftplus")      # 23, 24, 770, 771: in the character sheet's sockets
        only = ("tiny_butt", "mmb_note", "mpcycleleftbutton", *signs)               # a ring, a marker dome, a wedge dome and the plus and minus
        casts, texts = [], []

        def staged(picture, ring, shadow):
            casts.append((ring.name, shadow))
            return pngio.Image(1, 1, bytearray(4))

        def label(path, width, height, text, size=18):
            texts.append(text)
            return path

        with tempfile.TemporaryDirectory() as folder:
            root = tree(folder)
            with mock.patch.object(rk.shutil, "which", return_value="magick"), mock.patch.object(rk, "magick", side_effect=lambda *command: texts.extend(command)), \
                    mock.patch.object(rk, "label", side_effect=label), mock.patch.object(rk, "staged", side_effect=staged), \
                    mock.patch.object(rk, "original_frame", side_effect=lambda frames, ring, state: original(ring, WEDGE_CELLS)):
                sheet = str(Path(folder) / "sheet.png")
                code, text = run("sheet", "--local-root", str(root), "--only", ",".join(only), "--out", sheet)
                self.assertEqual(code, 0, text)
                composite = list(casts)
                casts.clear()
                code, text = run("sheet", "--local-root", str(root), "--only", ",".join(only), "--out", sheet, "--real", str(Path(folder) / "real.png"))
                self.assertEqual(code, 0, text)
                strip = casts[len(composite):]
        for name, drawn, states in (("composite", composite, None), ("strip", strip, 2)):
            for button in only:
                ring = rk.ring_named(button)
                shadows = [shadow for ring_name, shadow in drawn if ring_name == button]
                count = states or len(ring.states)
                self.assertEqual(len(shadows), 2 * count, (name, button))            # the original and the new face of every state
                cast = [shadow for shadow in shadows if shadow is not None]
                self.assertEqual(cast, [sk.shadow_of(ring.circle, ring.art)] * count if button == "tiny_butt" else [], (name, button))
        rows = {text.split("\n")[0]: text.split("\n")[-1] for text in texts if "\nart " in text}
        self.assertEqual(rows, {"tiny_butt": "new: shadow", "mmb_note": "new: no shadow", "mpcycleleftbutton": "new: no shadow", **dict.fromkeys(signs, "new: no shadow")})
        self.assertFalse([text for text in texts if "shadow" in text and "\nart " not in text])   # no heading claims one for all

    def test_the_sheets_leave_out_the_shadow_of_the_viewers_socket_domes(self):
        """Every art of the sheets against the viewer's rule (`AreaKitRoundPartsLayer.Show`): a shadow for an art of the `AreaKitRoundParts` table that is neither a socket dome nor `Shadowless`."""
        source = sk.ROUND_PARTS_SOURCE.read_text(encoding="utf-8")
        self.assertIn("IsSocketDome(int art) => art is >= 145 and <= 148 or 757 or 758;", source)
        domes = {145, 146, 147, 148, 757, 758}
        table = {int(art): row for art, row in re.findall(r"^ *\[(\d+)\] = new(.*)$", source.split("Dictionary<int, Part> Parts = new()", 1)[1].split("\n    };", 1)[0], re.MULTILINE)}
        for ring in rk.RINGS:
            row = table.get(ring.art)
            if row is not None:
                if ring.art in rk.SHADOWLESS:
                    self.assertRegex(row, r"^ Part\([^()]+\) with \{ Shadowless = true \},", ring.name)
                else:
                    self.assertRegex(row, r"^\(\d+, \d+, [0-9.]+f, [0-9.]+f, [0-9.]+f\),$", ring.name)   # the five numbers only: neither Uncut nor Shadowless
            self.assertEqual(rk.sheet_shadow(ring) is not None, row is not None and ring.art not in domes | rk.SHADOWLESS, ring.name)
        self.assertEqual({ring.art for ring in rk.RINGS if rk.sheet_shadow(ring) is None}, domes | rk.SHADOWLESS | {23, 24, 770, 771})


class ViewerTableTests(unittest.TestCase):
    def test_the_viewers_ringed_buttons_are_this_tools_arts_with_their_circles(self):
        """ARC-UI-3347: `SteamwovenKitTable.RingFaces` names the plate of each ringed button outside the sheet's sockets, and `AreaKitRoundParts` holds its circle, as this tool's table does."""
        source = (sk.UI_TOOLS.parents[1] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        block = source[source.index("RingFaces { get; }"):]
        block = block[:block.index("};")]
        viewer = {int(art): name for art, name in re.findall(r'\[(\d+)\] = "plate\.([a-z_]+)"', block)}
        # ARC-UI-5204: the big round buttons (big_button_kit: 813, 139, 563 and the uncut 808 of the map, the strip and the loot window; ARC-UI-5203 adds 321 and 323) are not this tool's: the two tools' tables are disjoint.
        for button in bbk.BUTTONS:
            if button.art in viewer:
                self.assertEqual(viewer.pop(button.art), button.name)
        self.assertTrue({813, 139, 563, 808, 321, 323}.isdisjoint(viewer))
        rings = {ring.art: ring for ring in rk.RINGS if ring.method != "codex"}     # 23, 24, 770, 771 stand in the sheet's sockets
        self.assertEqual({art: ring.name for art, ring in rings.items()}, viewer)
        table = sk.ROUND_PARTS_SOURCE.read_text(encoding="utf-8")
        rows = {int(a): (int(w), int(h), float(cx), float(cy), float(r)) for a, w, h, cx, cy, r in
                re.findall(r"\[(\d+)\] = new(?: Part)?\((\d+), (\d+), ([0-9.]+)f, ([0-9.]+)f, ([0-9.]+)f\)", table)}
        for art, ring in rings.items():
            c = ring.circle
            self.assertEqual(rows[art], (c.width, c.height, c.cx, c.cy, c.radius), ring.name)


if __name__ == "__main__":
    unittest.main()
