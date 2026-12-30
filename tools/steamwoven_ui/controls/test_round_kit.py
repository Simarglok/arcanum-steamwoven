"""ARC-UI-3202: tests of the round button kit tool on synthetic frames (no art)."""
from __future__ import annotations

import io
import json
import math
import tempfile
import unittest
from unittest import mock
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

from tools.steamwoven_ui.controls import button_kit as bk, round_kit as rk
from tools.steamwoven_ui.shared import pngio

N = rk.ROUND_UNITS
M = rk.ROUND_MASTER
DOME = (40, 39, 12)
ORANGE = (140, 80, 13)
RED = (240, 50, 30)


def ring_colour(x: int, y: int) -> tuple[int, int, int]:
    """A ring that is not flat: lighter at the upper left, darker at the lower right."""
    t = (x + y) / (2.0 * (N - 1))
    return (int(150 - 120 * t), int(130 - 100 * t), int(40 - 25 * t))


def disc(units: int = N, pixel=None) -> pngio.Image:
    """A round frame: transparent corners, a ring from the radius 16 cells out, a flat dome inside."""
    image = pngio.Image(units, units, bytearray(units * units * 4))
    for y in range(units):
        for x in range(units):
            r = rk.radius(x, y, units)
            if r > (units - 1) / 2 + 0.5:
                continue
            colour = DOME if r < rk.DOME_RADIUS * units / N else ring_colour(x, y)
            image.data[(y * units + x) * 4:(y * units + x) * 4 + 4] = bytes((*colour, 255))
    return image


def paint(image: pngio.Image, cells, colour) -> pngio.Image:
    out = pngio.Image(image.w, image.h, bytearray(image.data))
    for x, y in cells:
        out.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 3] = bytes(colour)
    return out


def symbol(shift: int) -> list[tuple[int, int]]:
    return [(x + shift, y) for x in range(14, 21) for y in range(14, 24)]


def darken(image: pngio.Image, share: float, left_of: int) -> pngio.Image:
    """The pressed look: every cell left of `left_of` keeps `share` of its colour."""
    out = pngio.Image(image.w, image.h, bytearray(image.data))
    for y in range(image.h):
        for x in range(left_of):
            o = (y * image.w + x) * 4
            if out.data[o + 3]:
                out.data[o:o + 3] = bytes(int(c * share) for c in out.data[o:o + 3])
    return out


def write_frames(root: Path) -> None:
    for index, b in enumerate(rk.ALL_ROUND):
        cells = symbol(index)
        idle = paint(disc(), cells, ORANGE)
        hover = paint(paint(disc(), [(x, y) for x in range(12 + index, 23 + index) for y in range(12, 26) if (x, y) not in set(cells)], (62, 45, 19)), cells, RED)
        pressed = darken(hover, 0.5, 14)
        (root / b.folder).mkdir(parents=True)
        for n, frame in enumerate((idle, pressed, hover)):
            pngio.write(root / b.folder / f"f{n}.png", frame)
    ball = disc(rk.BALL_UNITS)
    (root / rk.BALL.folder).mkdir(parents=True)
    pngio.write(root / rk.BALL.folder / "f0.png", ball)
    pngio.write(root / rk.BALL.folder / "f1.png", darken(ball, 0.5, 9))


class TemplateTests(unittest.TestCase):
    def frames(self):
        return [paint(disc(), symbol(i), ORANGE) for i in range(4)]

    def test_template_is_the_empty_plate_whatever_the_symbols(self):
        template = rk.round_template(self.frames())
        self.assertEqual(bytes(template.data), bytes(disc().data))

    def test_a_symbol_that_reaches_the_ring_is_outvoted(self):
        frames = self.frames()
        frames[0] = paint(frames[0], [(36, 19)], ORANGE)
        self.assertEqual(bytes(rk.round_template(frames).data), bytes(disc().data))

    def test_template_refuses_a_ring_the_frames_do_not_agree_on_and_other_circles(self):
        frames = self.frames()
        cell = (36, 19)
        for frame, colour in zip(frames, ((1, 2, 3), (90, 5, 6), (7, 200, 9), (10, 11, 255))):
            frame.data[(cell[1] * N + cell[0]) * 4:(cell[1] * N + cell[0]) * 4 + 3] = bytes(colour)
        with self.assertRaises(rk.RoundError):
            rk.round_template(frames)
        other = self.frames()
        other[1].data[3] = 255  # a corner that is not clear
        with self.assertRaises(rk.RoundError):
            rk.round_template(other)
        with self.assertRaises(rk.RoundError):
            rk.round_template(self.frames()[:2])


class PartTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.frames = self.root / "frames"
        write_frames(self.frames)

    def tearDown(self):
        self.tmp.cleanup()

    def at(self, image, ux, uy, units=N, master=M):
        return image.pixel(int((ux + 0.5) * master / units), int((uy + 0.5) * master / units))

    def test_every_part_of_the_slice_is_built_at_the_face_size(self):
        parts = rk.build_parts(self.frames, None)
        want = {f"{kind}.{b.name}{suffix}" for b in rk.ALL_ROUND for kind, suffix in (("glyph", ""), ("plate", "_hover"), ("plate", "_pressed"))}
        want |= {"glyph.fate_but", "glyph.sleep_but"}   # the ball and its pressed part are top_round_build.py's (ARC-UI-5869)
        self.assertEqual(set(parts), want)
        for ident, image in parts.items():
            self.assertEqual((image.w, image.h), (rk.BALL_MASTER,) * 2 if ident.endswith(("fate_but", "sleep_but")) else (M, M), ident)
        self.assertNotIn("plate.lilgrnbut_hover", parts)  # a two-frame art has no hover look

    def test_the_glyph_is_the_idle_symbol_in_its_own_colours_and_the_plate_stays_clear(self):
        glyph = rk.build_parts(self.frames, None, {"combat_button"})["glyph.combat_button"]
        self.assertEqual(self.at(glyph, 17, 18), (*ORANGE, 255))
        self.assertEqual(self.at(glyph, 8, 18)[3], 0)  # the dome is the plate's
        self.assertEqual(self.at(glyph, 37, 19)[3], 0)  # so is the ring

    def test_the_ball_has_empty_glyphs_and_a_record_that_says_why(self):
        parts = rk.build_parts(self.frames, None, {"lilgrnbut"})
        self.assertEqual(set(parts["glyph.fate_but"].data[3::4]), {0})
        out = self.root / "out"
        with redirect_stdout(io.StringIO()):
            self.assertEqual(rk.main(["build", "--frames", str(self.frames), "--local-root", str(self.root / "local"), "--out", str(out), "--only", "lilgrnbut"]), 0)
        record = json.loads((out / "records" / "glyph.sleep_but.json").read_text())
        self.assertTrue(record["empty"])
        self.assertIn("137-lilgrnbut/f1", record["sources"])
        self.assertEqual(record["image_size"], [rk.BALL_MASTER, rk.BALL_MASTER])

    def test_a_glyph_over_the_template_gives_the_idle_symbol_cells_back(self):
        template = rk.round_template([rk.read_frame(self.frames, b.folder, 0, N) for b in rk.ROUND_BUTTONS])
        idle = rk.read_frame(self.frames, rk.ROUND_BUTTONS[0].folder, 0, N)
        glyph = rk.build_parts(self.frames, None, {"combat_button"})["glyph.combat_button"]
        plate = rk.upscaled(template, M)
        over = bk.composite(plate, glyph)
        for ux, uy in ((15, 16), (19, 20), (17, 23)):
            cell = tuple(idle.data[(uy * N + ux) * 4:(uy * N + ux) * 4 + 3])
            self.assertEqual(self.at(over, ux, uy)[:3], cell)

    def test_the_pressed_overlay_darkens_the_plate_it_does_not_repaint_it(self):
        parts = rk.build_parts(self.frames, None, {"combat_button"})
        pressed = parts["plate.combat_button_pressed"]
        ring = self.at(pressed, 3, 19)  # a left ring cell: the plate's brightness x 0.5
        self.assertEqual(ring[:3], (0, 0, 0))  # a soft black layer
        self.assertAlmostEqual(ring[3] / 255.0, 0.5, delta=0.1)
        self.assertEqual(self.at(pressed, 30, 8)[3], 0)  # the right side keeps the idle look
        self.assertEqual(self.at(pressed, 16, 19)[:3], RED)  # the lit symbol keeps its own cells
        # laid over a plate of the idle frame's colours it gives the pressed frame back, to within the soft layer
        idle = rk.read_frame(self.frames, rk.ROUND_BUTTONS[0].folder, 0, N)
        want = rk.read_frame(self.frames, rk.ROUND_BUTTONS[0].folder, 1, N)
        over = bk.composite(rk.upscaled(idle, M), pressed)
        for ux, uy in ((3, 19), (6, 12), (24, 24), (16, 19)):
            cell = tuple(want.data[(uy * N + ux) * 4:(uy * N + ux) * 4 + 3])
            self.assertLessEqual(max(abs(a - b) for a, b in zip(self.at(over, ux, uy)[:3], cell)), 14, (ux, uy))

    def test_the_hover_overlay_is_the_lit_symbol_and_its_glow_only(self):
        hover = rk.build_parts(self.frames, None, {"combat_button"})["plate.combat_button_hover"]
        self.assertEqual(self.at(hover, 15, 16)[:3], RED)
        self.assertGreater(self.at(hover, 12, 19)[3], 0)  # the glow
        self.assertEqual(self.at(hover, 3, 19)[3], 0)  # the ring is untouched

    def test_an_overlay_never_leaves_the_plate(self):
        plates = self.root / "plates"
        plates.mkdir()
        small = pngio.Image(M, M, bytearray(M * M * 4))
        for py in range(M):
            for px in range(M):
                if (px - M / 2) ** 2 + (py - M / 2) ** 2 <= 40 ** 2:
                    small.data[(py * M + px) * 4:(py * M + px) * 4 + 4] = bytes((50, 50, 20, 255))
        pngio.write(plates / "plate.combat_button.png", small)
        pressed = rk.build_parts(self.frames, plates, {"combat_button"})["plate.combat_button_pressed"]
        self.assertEqual(self.at(pressed, 1, 19)[3], 0)  # a ring cell outside the small plate: clipped
        self.assertGreater(self.at(pressed, 8, 19)[3], 0)

    def test_a_wrong_sized_plate_master_or_frame_is_refused(self):
        plates = self.root / "plates"
        plates.mkdir()
        pngio.write(plates / "plate.combat_button.png", pngio.Image(6, 6, bytearray(144)))
        with self.assertRaises(rk.RoundError):
            rk.build_parts(self.frames, plates, {"combat_button"})
        (self.frames / "odd").mkdir()
        pngio.write(self.frames / "odd" / "f0.png", pngio.Image(4, 4, bytearray(64)))
        with self.assertRaises(rk.RoundError):
            rk.read_frame(self.frames, "odd", 0, N)
        with self.assertRaises(rk.RoundError):
            rk.read_frame(self.frames, "no-such-art", 0, N)

    def test_same_bytes_on_a_second_run(self):
        first = rk.build_parts(self.frames, None, {"skills_button"})
        second = rk.build_parts(self.frames, None, {"skills_button"})
        self.assertEqual({k: bytes(v.data) for k, v in first.items()}, {k: bytes(v.data) for k, v in second.items()})

    def test_build_command_dry_run_writes_nothing_and_a_misspelt_button_is_refused(self):
        local, out = self.root / "local", self.root / "out"
        base = ["build", "--frames", str(self.frames), "--local-root", str(local), "--out", str(out)]
        with redirect_stdout(io.StringIO()):
            self.assertEqual(rk.main(base + ["--only", "combat_button", "--dry-run"]), 0)
            self.assertFalse(out.exists())
            self.assertEqual(rk.main(base + ["--only", "combat"]), 2)
            self.assertEqual(rk.main(base + ["--only", "combat_button"]), 0)
        record = json.loads((out / "records" / "glyph.combat_button.json").read_text())
        self.assertEqual(record["rule"], "round_kit")
        self.assertEqual(len(record["template_sources"]), 4)
        self.assertEqual(record["image_size"], [M, M])
        with redirect_stdout(io.StringIO()), redirect_stderr(io.StringIO()):
            self.assertEqual(rk.main(["build", "--frames", str(self.root / "nope"), "--local-root", str(local), "--dry-run"]), 2)

    def test_source_folders_name_the_frames_a_part_reads(self):
        self.assertEqual(rk.source_folders("glyph.fate_but"), ([rk.BALL.folder], 2))
        self.assertEqual(rk.source_folders("plate.skills_button_pressed"), (["472-Skills_Button"], 3))
        with self.assertRaises(rk.RoundError):
            rk.source_folders("glyph.key")


class GlossTests(unittest.TestCase):
    """The gloss arc of the dome (ARC-UI-3202, owner request 2026-11-25) and the mask-given silhouette."""

    def arc_frame(self):
        """A round frame whose upper-left bevel carries a light staircase line (radius about 17.5 cells) and whose lower-right bevel carries a light cell that is NOT gloss."""
        frame = disc()
        cells = []
        for deg in range(185, 265, 3):
            a = math.radians(deg)
            cells.append((int(19.5 + 17.5 * math.cos(a)), int(19.5 + 17.5 * math.sin(a))))
        out = paint(frame, cells, (230, 229, 190))
        return paint(out, [(35, 30)], (230, 229, 190))  # lower right

    def test_the_arc_is_a_smooth_curve_as_bright_as_the_original_and_only_on_the_upper_left(self):
        layer = rk.gloss_layer(self.arc_frame(), DOME, M)
        peak = max(range(0, len(layer.data), 4), key=lambda i: layer.data[i + 3])
        self.assertGreaterEqual(layer.data[peak + 3], 250)
        self.assertGreater(layer.data[peak], 215)  # the original's pale colour, not a dimmed mean
        px, py = (peak // 4) % M, (peak // 4) // M
        self.assertLess(px + py, M)  # on the upper-left side
        self.assertEqual(layer.pixel(int(35.5 * M / N), int(30.5 * M / N))[3], 0)  # the lower-right light cell is no gloss
        self.assertEqual(layer.pixel(M // 2, M // 2)[3], 0)  # nothing in the dome
        radii = {round(math.hypot(i // 4 % M + 0.5 - M / 2, i // 4 // M + 0.5 - M / 2) * N / M) for i in range(0, len(layer.data), 4) if layer.data[i + 3] > 128}
        self.assertTrue(radii <= {17, 18, 19}, radii)  # a thin line along the rim

    def test_a_frame_without_a_lighter_arc_gives_a_clear_layer(self):
        flat = disc()
        for i in range(0, len(flat.data), 4):
            if flat.data[i + 3]:
                flat.data[i:i + 3] = bytes(DOME)
        self.assertEqual(set(rk.gloss_layer(flat, DOME, M).data[3::4]), {0})

    def test_the_gloss_command_lays_the_arc_over_the_fitted_plates_and_records_the_step(self):
        with tempfile.TemporaryDirectory() as tmp:
            local = Path(tmp)
            write_frames(local / "census" / "frames")
            fitted = local / "work" / "B-BUTTONS" / "fitted"
            fitted.mkdir(parents=True)
            records = local / "provenance" / "fit"
            records.mkdir(parents=True)
            for b in rk.SKILL_BUTTONS:  # the strip's own four need no fitted plate: strip_details makes them
                pngio.write(fitted / f"plate.{b.name}.png", rk.upscaled(disc(), M))
                (records / f"plate.{b.name}.json").write_text(json.dumps({"record": f"fit:plate.{b.name}", "master": {"sha256": "old"}, "limits": {"halo_mean_de": 15.0}}))
            with redirect_stdout(io.StringIO()):
                self.assertEqual(rk.main(["gloss", "--local-root", str(local), "--dry-run"]), 0)
                self.assertFalse((local / "masters").exists())
                self.assertEqual(rk.main(["gloss", "--local-root", str(local)]), 0)
            self.assertTrue((local / "masters" / "plate.char_tech_skills.png").is_file())
            self.assertEqual({f"plate.{b.name}.png" for b in rk.SKILL_BUTTONS}, {p.name for p in (local / "masters").iterdir()})
            record = json.loads((records / "plate.char_tech_skills.json").read_text())
            self.assertEqual(record["fit_master"], {"sha256": "old"})
            self.assertEqual(record["master"]["size"], [M, M])
            self.assertEqual(record["gloss"]["fitted_master_sha256"], bk.sha256_file(fitted / "plate.char_tech_skills.png"))
            self.assertTrue(record["halo_gate"]["relaxed"])
            self.assertEqual(record["halo_gate"]["limits"], {"halo_mean_de": 15.0})
            with redirect_stdout(io.StringIO()):
                self.assertEqual(rk.main(["gloss", "--local-root", str(local)]), 0)  # a second run keeps the fit's own master entry
            self.assertEqual(json.loads((records / "plate.char_tech_skills.json").read_text())["fit_master"], {"sha256": "old"})
            before = bk.sha256_file(local / "masters" / "plate.char_tech_skills.png")
            (local / "masters" / "plate.char_tech_skills.png").unlink()
            (fitted / "plate.char_common_skills.png").unlink()
            with redirect_stdout(io.StringIO()):
                self.assertEqual(rk.main(["gloss", "--local-root", str(local)]), 2)  # a missing fitted master is refused
            self.assertFalse((local / "masters" / "plate.char_tech_skills.png").exists())  # and nothing is written before every source is checked
            self.assertTrue(before)

    def test_the_build_leaves_the_strips_parts_to_their_own_tool(self):
        parts = {"glyph.combat_button": pngio.Image.blank(4, 4), "glyph.fate_but": pngio.Image.blank(4, 4)}
        with tempfile.TemporaryDirectory() as tmp, mock.patch.object(rk, "build_parts", lambda *_: parts), mock.patch.object(rk, "record_of", lambda *_: {}):
            text = io.StringIO()
            with redirect_stdout(text):
                self.assertEqual(rk.main(["build", "--local-root", tmp]), 0)
            self.assertEqual(["glyph.fate_but.png"], [p.name for p in (Path(tmp) / "masters").iterdir()])
            self.assertIn("(1 parts written", text.getvalue())

    def test_a_silhouette_mask_takes_the_outline_from_the_mask_and_drops_a_dark_speck_outside_it(self):
        base = disc()
        symbol_cells = [(x, y) for x in range(14, 22) for y in range(14, 24)]
        dull = [(13, 18), (13, 19)]  # dull edge cells the frame does not show strongly: under SOLID_DE from the base
        frame = paint(paint(paint(base, symbol_cells, ORANGE), dull, (46, 44, 15)), [(10, 18)], (5, 5, 2))  # and a dark speck outside the symbol
        mask = [False] * (N * N)
        for x, y in symbol_cells + dull:
            mask[y * N + x] = True
        plain = bk.render_crisp(frame, base, False, pixels=M, owned_cell=rk.own_cells(base, False))
        shaped = bk.render_crisp(frame, base, False, pixels=M, owned_cell=rk.own_cells(base, False), silhouette_mask=mask)
        at = lambda img, ux, uy: img.pixel(int((ux + 0.5) * M / N), int((uy + 0.5) * M / N))
        self.assertLess(at(plain, 13, 18)[3], 200)  # without the mask the dull edge cell is no symbol
        self.assertEqual(at(shaped, 13, 18)[3], 255)  # with it, it is, in its own colour
        self.assertEqual(at(shaped, 13, 18)[:3], (46, 44, 15))
        self.assertGreater(at(plain, 10, 18)[3], 128)  # the dark speck is a symbol cell by the plain rule
        self.assertEqual(at(shaped, 10, 18)[3], 0)  # and dropped by the mask rule

    def test_the_symbol_mask_reads_the_lit_frames(self):
        with tempfile.TemporaryDirectory() as tmp:
            frames = Path(tmp)
            write_frames(frames)
            hover = rk.read_frame(frames, rk.ROUND_BUTTONS[0].folder, 2, N)
            pressed = rk.read_frame(frames, rk.ROUND_BUTTONS[0].folder, 1, N)
            for x, y in symbol(0):  # the synthetic symbols are flat; a checker is what the pilot's mask reads
                if (x + y) % 2:
                    for frame in (hover, pressed):
                        frame.data[(y * N + x) * 4:(y * N + x) * 4 + 3] = bytes((200, 20, 20))
            mask = rk.symbol_mask(hover, pressed)
        self.assertEqual(len(mask), N * N)
        self.assertTrue(mask[18 * N + 17])


class CentreTests(unittest.TestCase):
    def soft_disc(self, cx: float, cy: float, radius: float = 66.0, size: int = M) -> pngio.Image:
        image = pngio.Image(size, size, bytearray(size * size * 4))
        for y in range(size):
            for x in range(size):
                alpha = max(0.0, min(1.0, radius - math.hypot(x + 0.5 - cx, y + 0.5 - cy) + 0.5))
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((*DOME, int(round(alpha * 255))))
        return image

    def test_an_off_centre_plate_is_moved_to_the_middle_and_keeps_its_colour_and_size(self):
        plate = self.soft_disc(M / 2 - 0.2, M / 2 - 0.7)
        moved, shift = rk.centre_plate(plate)
        self.assertAlmostEqual(shift[0], 0.2, delta=0.03)
        self.assertAlmostEqual(shift[1], 0.7, delta=0.03)
        for offset in rk.alpha_centre(moved):
            self.assertLessEqual(abs(offset), rk.CENTRE_TOLERANCE)
        self.assertAlmostEqual(sum(moved.data[3::4]) / sum(plate.data[3::4]), 1.0, delta=0.002)
        for i in range(0, len(moved.data), 4):
            if moved.data[i + 3] >= 128:  # no dark edge: premultiplied sampling keeps the one colour
                self.assertTrue(all(abs(moved.data[i + k] - DOME[k]) <= 1 for k in range(3)), moved.data[i:i + 4])

    def test_a_centred_plate_is_left_as_it_is(self):
        plate = self.soft_disc(M / 2, M / 2)
        moved, shift = rk.centre_plate(plate)
        self.assertEqual(shift, (0.0, 0.0))
        self.assertEqual(moved.data, plate.data)

    def test_a_move_by_whole_pixels_copies_them_and_nothing_wraps_round_the_canvas(self):
        image = pngio.Image(6, 6, bytearray(144))
        image.data[(2 * 6 + 5) * 4:(2 * 6 + 5) * 4 + 4] = bytes((10, 20, 30, 255))
        self.assertEqual(rk.translated(image, -1.0, 1.0).pixel(4, 3), (10, 20, 30, 255))
        self.assertEqual(set(rk.translated(image, 1.0, 0.0).data), {0})

    def test_a_badly_off_or_empty_plate_is_refused(self):
        with self.assertRaises(rk.RoundError):
            rk.centre_plate(self.soft_disc(M / 2 + 3.0, M / 2, radius=50.0))
        with self.assertRaises(rk.RoundError):
            rk.centre_plate(pngio.Image(M, M, bytearray(M * M * 4)))

    def test_a_build_into_the_masters_leaves_the_sheet_tabs_signs_to_their_own_tool(self):
        """ARC-UI-5961: `sheet_tab_signs.py` alone writes them, also when `--out` names the shared masters; another folder gets the older look."""
        ids = ("glyph.char_common_skills", "plate.char_common_skills_hover", "plate.char_common_skills_pressed")
        with tempfile.TemporaryDirectory() as tmp, mock.patch.object(rk, "build_parts", return_value={i: pngio.Image(1, 1, bytearray(4)) for i in ids}), \
                mock.patch.object(rk, "record_of", return_value={}), redirect_stdout(io.StringIO()) as text:
            masters, trial = Path(tmp) / "masters", Path(tmp) / "trial"
            base = ["build", "--local-root", tmp, "--only", "char_common_skills"]
            for extra in ([], ["--out", str(masters)], ["--out", str(trial)]):
                self.assertEqual(rk.main(base + extra), 0)
            self.assertEqual(list(masters.glob("*.png")), [])
            self.assertEqual({p.stem for p in trial.glob("*.png")}, set(ids))
        self.assertIn("sheet_tab_signs.py makes it", text.getvalue())

    def test_the_gloss_command_centres_the_round_plates_only_and_records_the_move(self):
        with tempfile.TemporaryDirectory() as tmp:
            local = Path(tmp)
            write_frames(local / "census" / "frames")
            fitted = local / "work" / "B-BUTTONS" / "fitted"
            fitted.mkdir(parents=True)
            records = local / "provenance" / "fit"
            records.mkdir(parents=True)
            for b in rk.SKILL_BUTTONS:
                pngio.write(fitted / f"plate.{b.name}.png", self.soft_disc(M / 2, M / 2 - 0.25, radius=68.0))
            (records / "plate.char_tech_skills.json").write_text(json.dumps({"master": {"sha256": "old"}}))
            with redirect_stdout(io.StringIO()):
                self.assertEqual(rk.main(["gloss", "--local-root", str(local)]), 0)
            for b in rk.SKILL_BUTTONS:
                self.assertLessEqual(abs(rk.alpha_centre(pngio.read(local / "masters" / f"plate.{b.name}.png"))[1]), 2 * rk.CENTRE_TOLERANCE)
            self.assertFalse((local / "masters" / "plate.lilgrnbut.png").exists())  # the ball is made by top_round_build.py alone (ARC-UI-5869)
            self.assertAlmostEqual(json.loads((records / "plate.char_tech_skills.json").read_text())["centre"]["shift_px"][1], 0.25, delta=0.03)


class ShadeTests(unittest.TestCase):
    """The shade, solid_cell and clip options of `button_kit.render_crisp` that this slice added."""

    def setUp(self):
        self.base = disc()
        self.frame = darken(paint(self.base, symbol(0), RED), 0.5, 14)

    def at(self, image, ux, uy):
        return image.pixel(int((ux + 0.5) * M / N), int((uy + 0.5) * M / N))

    def test_without_shade_a_darkened_cell_is_repainted_flat(self):
        flat = bk.render_crisp(self.frame, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, True))
        self.assertGreater(self.at(flat, 3, 19)[3], 200)  # a solid cell in the original's colour
        self.assertNotEqual(self.at(flat, 3, 19)[:3], (0, 0, 0))

    def test_shade_makes_it_a_soft_black_layer(self):
        soft = bk.render_crisp(self.frame, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, True), shade=True)
        self.assertEqual(self.at(soft, 3, 19)[:3], (0, 0, 0))
        self.assertLess(self.at(soft, 3, 19)[3], 200)

    def test_the_footprint_frame_keeps_the_symbol_out_of_the_shade(self):
        hover = paint(self.base, symbol(0), RED)
        shaded = bk.render_crisp(self.frame, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, True), shade=hover)
        self.assertEqual(self.at(shaded, 16, 19)[:3], RED)
        self.assertEqual(self.at(shaded, 16, 19)[3], 255)

    def test_solid_cell_turns_a_brightened_ring_into_a_soft_layer(self):
        ring = [(x, 19) for x in range(33, 37)]
        frame = paint(self.base, ring, (230, 200, 90))
        flat = bk.render_crisp(frame, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, True))
        soft = bk.render_crisp(frame, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, True), solid_cell=rk.own_cells(self.base, False, 8.5))
        self.assertEqual(self.at(flat, 34, 19)[:3], (230, 200, 90))
        self.assertGreater(self.at(soft, 34, 19)[3], 0)
        self.assertLess(self.at(soft, 34, 19)[3], 255)

    def test_clip_multiplies_the_alpha_and_shade_with_halo_is_refused(self):
        clip = pngio.Image(M, M, bytearray(M * M * 4))
        for i in range(3, len(clip.data), 4):
            clip.data[i] = 128
        half = bk.render_crisp(self.frame, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, True), shade=True, clip=clip)
        full = bk.render_crisp(self.frame, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, True), shade=True)
        self.assertAlmostEqual(self.at(half, 16, 19)[3], self.at(full, 16, 19)[3] * 128 / 255, delta=2)
        with self.assertRaises(bk.ButtonError):
            bk.render_crisp(self.frame, self.base, True, pixels=M, shade=True, halo=True)

    def test_clip_thins_the_alpha_and_leaves_the_colour_alone(self):
        clip = pngio.Image(M, M, bytearray(M * M * 4))
        for i in range(3, len(clip.data), 4):
            clip.data[i] = 128
        hover = paint(self.base, symbol(0), RED)
        clipped = bk.render_crisp(hover, self.base, True, pixels=M, owned_cell=rk.own_cells(self.base, False), clip=clip)
        pixel = self.at(clipped, 16, 19)
        self.assertEqual(pixel[:3], RED)
        self.assertAlmostEqual(pixel[3], 128, delta=1)

    def test_without_a_plate_master_the_disc_of_the_frames_own_circle_clips(self):
        clip = rk.disc_clip(self.base, M)
        self.assertEqual(clip.pixel(M // 2, M // 2)[3], 255)
        self.assertEqual(clip.pixel(1, 1)[3], 0)  # the corner of the picture
        parts = rk.build_parts(self.root_frames(), None, {"combat_button"})
        self.assertEqual(self.at(parts["plate.combat_button_pressed"], 0, 0)[3], 0)

    def root_frames(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        write_frames(Path(self.tmp.name))
        return Path(self.tmp.name)

    def test_the_ball_pressed_overlay_darkens_the_dome_and_lightens_the_rim_softly(self):
        ball = disc(rk.BALL_UNITS)
        rim = [(x, 11) for x in range(19, 22)]
        pressed = darken(paint(ball, rim, (230, 200, 90)), 0.5, 9)
        out = bk.render_crisp(pressed, ball, True, pixels=rk.BALL_MASTER, owned_cell=rk.own_cells(ball, True), shade=True, solid_cell=rk.own_cells(ball, False, rk.BALL_DOME))
        at = lambda ux, uy: out.pixel(int((ux + 0.5) * rk.BALL_MASTER / rk.BALL_UNITS), int((uy + 0.5) * rk.BALL_MASTER / rk.BALL_UNITS))
        self.assertEqual(at(5, 11)[:3], (0, 0, 0))  # the darkened dome: a soft black layer
        self.assertGreater(at(20, 11)[3], 0)
        self.assertLess(at(20, 11)[3], 255)  # the brightened rim: soft, no flat cell

    def test_shade_share(self):
        self.assertAlmostEqual(bk.shade_share((20, 20, 6), (40, 39, 12)), 0.505, places=2)
        self.assertIsNone(bk.shade_share((40, 39, 12), (40, 39, 12)))  # not darker
        self.assertIsNone(bk.shade_share((250, 250, 250), (40, 39, 12)))  # brighter
        self.assertIsNone(bk.shade_share((0, 0, 0), (2, 2, 2)))  # too dark to say a share


if __name__ == "__main__":
    unittest.main()
