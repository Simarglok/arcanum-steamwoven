"""ARC-UI-3203: tests of the dark-dome button kit tool on synthetic, non-square frames (no art)."""
from __future__ import annotations

import io
import json
import math
import tempfile
import unittest
from unittest import mock
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

from tools.steamwoven_ui.controls import button_kit as bk, disc_kit as dk, round_kit as rk
from tools.steamwoven_ui.shared import pinned_source, pngio
from tools.steamwoven_ui.shared.test_pinned_source import plant

W, H = 24, 22
FAM = dk.Family("test", "plate-test", (W, H), (84, 78), (10.0, 10.0), 10.0, (1, 1),
                (dk.Disc(1, "1-a", "a_btn"), dk.Disc(2, "2-b", "b_btn", "3-b"), dk.Disc(4, "4-c", "c_btn")))
DOME = (30, 28, 10)
RED = (200, 30, 40)
LIT = (250, 90, 90)


def frame(symbol=(), colour=RED, shade=1.0, arc=False) -> pngio.Image:
    """A disc of radius 10 in a W x H frame: a flat dome inside radius 8.5 cells, a lighter rim outside it, a brass crescent at the lower right; `symbol` cells take `colour`."""
    image = pngio.Image(W, H, bytearray(W * H * 4))
    for y in range(H):
        for x in range(W):
            r = math.hypot(x + 0.5 - 10.0, y + 0.5 - 10.0)
            crescent = 10.5 < r < 12.0 and x > 10 and y > 10
            if r > 10.0 and not crescent:
                continue
            base = (150, 120, 40) if crescent else (DOME if r < 8.5 else (70 + int(6 * (10 - r)), 62, 24))
            image.data[(y * W + x) * 4:(y * W + x) * 4 + 4] = bytes((*(int(c * shade) for c in base), 255))
    if arc:  # the glossy arc of the dome: light cells along the upper-left rim
        for y in range(H):
            for x in range(W):
                if image.data[(y * W + x) * 4 + 3] and x + y < 13 and math.hypot(x + 0.5 - 10.0, y + 0.5 - 10.0) > 8.0:
                    image.data[(y * W + x) * 4:(y * W + x) * 4 + 3] = bytes((220, 215, 180))
    for x, y in symbol:
        image.data[(y * W + x) * 4:(y * W + x) * 4 + 3] = bytes(colour)
    return image


def cells(x0: int, x1: int, y0: int = 8, y1: int = 12) -> list[tuple[int, int]]:
    return [(x, y) for x in range(x0, x1) for y in range(y0, y1)]


BRASS = (140, 105, 55)


def ring_master() -> pngio.Image:
    """A stand-in for the strip's brass ring: a band between the radii 12 and 19 pixels in a 40 x 40 picture, a hole inside."""
    image = pngio.Image(40, 40, bytearray(40 * 40 * 4))
    for y in range(40):
        for x in range(40):
            if 12.0 <= math.hypot(x + 0.5 - 20.0, y + 0.5 - 20.0) <= 19.5:
                image.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 4] = bytes((*BRASS, 255))
    return image


SYMBOLS = {"1-a": cells(6, 11), "2-b": cells(9, 14), "4-c": cells(5, 9, 6, 14)}


def write_frames(root: Path, arc: bool = False) -> None:
    for folder, symbol in SYMBOLS.items():
        (root / folder).mkdir(parents=True)
        for n, image in enumerate((frame(symbol, arc=arc), frame(symbol, LIT, 0.8, arc=arc), frame(symbol, LIT, arc=arc))):
            pngio.write(root / folder / f"f{n}.png", image)
    (root / "3-b").mkdir()
    for n in range(3):
        (root / "3-b" / f"f{n}.png").write_bytes((root / "2-b" / f"f{n}.png").read_bytes())


class TemplateTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.frames = Path(self.tmp.name)
        write_frames(self.frames)

    def tearDown(self):
        self.tmp.cleanup()

    def test_template_is_the_empty_plate_wherever_one_button_covers_a_cell(self):
        template = dk.vote_template(FAM, dk.plate_frames(self.frames, FAM))
        want = frame()
        for y in range(H):
            for x in range(W):
                o = (y * W + x) * 4
                if (x, y) in set(SYMBOLS["1-a"]) & set(SYMBOLS["2-b"]):
                    continue  # two buttons cover it: filled from the neighbours
                self.assertEqual(tuple(template.data[o:o + 4]), tuple(want.data[o:o + 4]), (x, y))

    def test_a_cell_two_buttons_cover_is_filled_from_its_neighbours(self):
        template = dk.vote_template(FAM, dk.plate_frames(self.frames, FAM))
        for x, y in set(SYMBOLS["1-a"]) & set(SYMBOLS["2-b"]):
            self.assertLessEqual(bk.distance(tuple(template.data[(y * W + x) * 4:(y * W + x) * 4 + 3]), DOME), 3.0, (x, y))

    def test_two_symbols_of_one_colour_do_not_vote_themselves_into_the_plate(self):
        """The two Big Green arrows are the same red: where both cover a cell the plate must not take the red."""
        for folder in ("1-a", "4-c"):
            for n in (0, 2):
                pngio.write(self.frames / folder / f"f{n}.png", frame(SYMBOLS[folder], RED))
        pngio.write(self.frames / "2-b" / "f0.png", frame(SYMBOLS["2-b"], RED))
        pngio.write(self.frames / "2-b" / "f2.png", frame(SYMBOLS["2-b"], RED))
        two = dk.Family("two", "p", FAM.units, FAM.master, FAM.centre, FAM.radius, (1, 1), FAM.members[:2])
        template = dk.vote_template(two, dk.plate_frames(self.frames, two))
        for x, y in set(SYMBOLS["1-a"]) & set(SYMBOLS["2-b"]):
            self.assertLessEqual(bk.distance(tuple(template.data[(y * W + x) * 4:(y * W + x) * 4 + 3]), DOME), 6.0, (x, y))

    def test_template_refuses_frames_of_other_outlines_and_too_few_frames(self):
        shown = dk.plate_frames(self.frames, FAM)
        shown[3].data[3] = 255 if shown[3].data[3] == 0 else 0
        with self.assertRaises(dk.DiscError):
            dk.vote_template(FAM, shown)
        with self.assertRaises(dk.DiscError):
            dk.vote_template(FAM, dk.plate_frames(self.frames, FAM)[:2])

    def test_a_frame_of_the_wrong_size_is_refused(self):
        pngio.write(self.frames / "1-a" / "f0.png", pngio.Image(5, 5, bytearray(100)))
        with self.assertRaises(dk.DiscError):
            dk.read_frame(self.frames, FAM, "1-a", 0)


class PartTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.frames = Path(self.tmp.name)
        write_frames(self.frames)
        self.parts = dk.family_parts(self.frames, FAM, None)

    def tearDown(self):
        self.tmp.cleanup()

    def at(self, image, ux, uy):
        return image.pixel(int((ux + 0.5) * image.w / W), int((uy + 0.5) * image.h / H))

    def test_every_part_is_built_at_the_master_size_which_is_not_square(self):
        want = {f"{kind}.{m.name}{suffix}" for m in FAM.members for kind, suffix in (("glyph", ""), ("plate", "_hover"), ("plate", "_pressed"))}
        self.assertEqual(set(self.parts), want)
        for image in self.parts.values():
            self.assertEqual((image.w, image.h), FAM.master)

    def test_the_glyph_is_the_symbol_in_its_own_colour_and_nothing_else(self):
        glyph = self.parts["glyph.a_btn"]
        inside = self.at(glyph, 8, 9)
        self.assertEqual(inside[3], 255)
        self.assertLessEqual(bk.distance(tuple(inside[:3]), RED), 4.0)
        for ux, uy in ((3, 3), (16, 16), (20, 8)):
            self.assertEqual(self.at(glyph, ux, uy)[3], 0, (ux, uy))

    def test_glyph_over_the_plate_gives_the_idle_frame_back_at_the_symbol(self):
        template = dk.vote_template(FAM, dk.plate_frames(self.frames, FAM))
        plate = dk.upscaled(template, FAM.master)
        idle = bk.composite(plate, self.parts["glyph.a_btn"])
        original = dk.upscaled(dk.read_frame(self.frames, FAM, "1-a", 0), FAM.master)
        for ux, uy in ((7, 9), (9, 10), (3, 3), (18, 12)):
            self.assertLessEqual(bk.distance(tuple(self.at(idle, ux, uy)[:3]), tuple(self.at(original, ux, uy)[:3])), 6.0, (ux, uy))

    def test_hover_overlay_lights_the_symbol_and_stays_off_the_crescent(self):
        hover = self.parts["plate.a_btn_hover"]
        self.assertGreater(self.at(hover, 8, 9)[3], 200)
        self.assertLessEqual(bk.distance(tuple(self.at(hover, 8, 9)[:3]), LIT), 6.0)
        self.assertEqual(self.at(hover, 17, 17)[3], 0)  # the crescent is not owned by an overlay

    def test_pressed_overlay_darkens_the_plate_with_a_soft_black_layer(self):
        pressed = self.parts["plate.a_btn_pressed"]
        ring = self.at(pressed, 16, 9)
        self.assertGreater(ring[3], 20)
        self.assertLess(sum(ring[:3]), 60)

    def test_an_existing_plate_master_clips_the_overlays(self):
        with tempfile.TemporaryDirectory() as tmp:
            plate_dir = Path(tmp)
            plate = pngio.Image(*FAM.master, bytearray(FAM.master[0] * FAM.master[1] * 4))
            for y in range(FAM.master[1]):
                for x in range(FAM.master[0] // 2):  # only the left half of the plate exists
                    plate.data[(y * plate.w + x) * 4:(y * plate.w + x) * 4 + 4] = bytes((40, 40, 20, 255))
            for m in FAM.members:
                pngio.write(plate_dir / f"plate.{m.name}.png", plate)
            clipped = dk.family_parts(self.frames, FAM, plate_dir)
        for ident, image in clipped.items():
            if ident.startswith("glyph."):
                continue
            for y in range(image.h):
                for x in range(image.w // 2, image.w):
                    self.assertEqual(image.data[(y * image.w + x) * 4 + 3], 0, (ident, x, y))
        self.assertGreater(clipped["plate.a_btn_hover"].data[(36 * FAM.master[0] + 30) * 4 + 3], 0)
        wrong = pngio.Image(10, 10, bytearray(400))
        with tempfile.TemporaryDirectory() as tmp:
            pngio.write(Path(tmp) / "plate.a_btn.png", wrong)
            with self.assertRaises(dk.DiscError):
                dk.family_parts(self.frames, FAM, Path(tmp))

    def test_a_twin_with_different_frames_is_refused(self):
        pngio.write(self.frames / "3-b" / "f1.png", frame(SYMBOLS["2-b"], LIT, 0.5))
        with self.assertRaises(dk.DiscError):
            dk.family_parts(self.frames, FAM, None)

    def test_the_parts_are_deterministic(self):
        again = dk.family_parts(self.frames, FAM, None)
        for ident, image in self.parts.items():
            self.assertEqual(bytes(image.data), bytes(again[ident].data), ident)


class GeometryTests(unittest.TestCase):
    def test_resample_of_a_constant_plane_is_constant_at_any_aspect(self):
        out = bk.resample_plane([0.5] * (7 * 5), (7, 5), (21, 14), 0.4)
        self.assertEqual(len(out), 21 * 14)
        self.assertTrue(all(abs(v - 0.5) < 1e-9 for v in out))

    def test_resample_square_is_unchanged_by_the_pair_form(self):
        plane = [float((i * 7) % 5) for i in range(36)]
        self.assertEqual(bk.resample_plane(plane, 6, 18, 0.5), bk.resample_plane(plane, (6, 6), (18, 18), 0.5))

    def test_gloss_layer_follows_a_dome_that_is_not_in_the_frames_middle(self):
        template = frame()
        for y in range(H):
            for x in range(W):
                o = (y * W + x) * 4
                if template.data[o + 3] and x + y < 14 and math.hypot(x + 0.5 - 10.0, y + 0.5 - 10.0) > 8.0:
                    template.data[o:o + 3] = bytes((220, 215, 180))
        layer = rk.gloss_layer(template, DOME, FAM.master, centre=FAM.centre)
        self.assertEqual((layer.w, layer.h), FAM.master)
        self.assertTrue(any(layer.data[3::4]))
        self.assertEqual(layer.data[(FAM.master[1] - 1) * FAM.master[0] * 4 + (FAM.master[0] - 1) * 4 + 3], 0)  # nothing at the lower right

    def test_the_crescent_is_read_from_the_originals_brass_cells(self):
        profile = dk.crescent_profile(FAM, frame())
        self.assertGreaterEqual(len(profile), 10)
        for r0, r1 in profile.values():
            self.assertAlmostEqual(r0, 10.5, delta=1.6)
            self.assertGreater(r1 - r0, 0.8)
        with self.assertRaises(dk.DiscError):
            dk.crescent_profile(dk.Family("n", "p", FAM.units, FAM.master, (10.0, 10.0), 10.0, (1, 1), FAM.members), pngio.Image(W, H, bytearray(W * H * 4)))

    def test_the_crescent_layer_is_thin_brass_with_a_dark_gap_at_the_lower_right_only(self):
        layer = dk.crescent_layer(FAM, frame(), ring_master())
        self.assertEqual((layer.w, layer.h), FAM.master)
        brass = gap = 0
        for y in range(layer.h):
            for x in range(layer.w):
                o = (y * layer.w + x) * 4
                if not layer.data[o + 3]:
                    continue
                self.assertGreater((x + 0.5) * W / layer.w + (y + 0.5) * H / layer.h, 20.0)  # nothing on the upper-left half
                if layer.data[o + 3] > 200 and bk.distance(tuple(layer.data[o:o + 3]), BRASS) < 6:
                    brass += 1
                if layer.data[o + 3] > 150 and sum(layer.data[o:o + 3]) < 40:
                    gap += 1
        self.assertGreater(brass, 30)
        self.assertGreater(gap, 10)
        self.assertLess(brass, layer.w * layer.h * 0.15)  # a crescent, not a disc

    def test_the_ring_geometry_finds_the_band(self):
        cx, cy, inner, outer = dk.ring_geometry(ring_master())
        self.assertAlmostEqual((cx, cy), (20.0, 20.0), delta=0.6)
        self.assertAlmostEqual(inner, 12.0, delta=1.0)
        self.assertAlmostEqual(outer, 19.5, delta=1.0)
        with self.assertRaises(dk.DiscError):
            dk.ring_geometry(pngio.Image(8, 8, bytearray(256)))

    def test_an_overlay_never_takes_the_originals_brass_cells(self):
        self.assertTrue(dk.is_brass(FAM, frame(), 19, 14))
        self.assertFalse(dk.is_brass(FAM, frame(), 10, 10))
        self.assertFalse(dk.is_brass(FAM, frame(), 2, 2))

    def test_the_dome_reference_has_no_brass_and_is_clear_outside_the_disc(self):
        ref = dk.dome_reference(FAM, frame(), (60, 60))
        self.assertEqual(ref.data[3], 0)  # the corner
        self.assertEqual(ref.data[(30 * 60 + 30) * 4 + 3], 255)
        for i in range(0, len(ref.data), 4):
            if ref.data[i + 3]:
                self.assertFalse(ref.data[i] - ref.data[i + 2] >= 100 and ref.data[i] > 100)

    def test_the_families_name_the_slice_buttons(self):
        self.assertEqual(dk.all_names(), ["cncl_big", "done_big", "cler_big", "big_grn_l", "big_grn_r"])
        self.assertEqual({f.master for f in dk.FAMILIES}, {(138, 132), (120, 120)})
        fam, disc = dk.owner_of("done_big")
        self.assertEqual((fam.key, disc.twin), ("crescent-big", "203-done_big"))
        with self.assertRaises(dk.DiscError):
            dk.owner_of("nope")
        with self.assertRaises(dk.DiscError):
            dk.family("nope")

    def test_the_skill_buttons_share_the_round_plate_and_its_circle(self):
        self.assertEqual([b.name for b in rk.SKILL_BUTTONS], ["char_common_skills", "char_tech_skills", "char_spells_skills"])
        self.assertEqual(rk.button_names()[:7], [b.name for b in rk.ALL_ROUND])


class CommandTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.local = Path(self.tmp.name)
        write_frames(self.local / "census" / "frames", arc=True)
        self.patch = mock.patch.object(dk, "FAMILIES", (FAM,))
        self.patch.start()
        (self.local / "masters").mkdir()
        pinned = mock.patch.dict(pinned_source.SOURCES, plant(self.local, {dk.RING_MASTER: ring_master()}))
        pinned.start()
        self.addCleanup(pinned.stop)

    def tearDown(self):
        self.patch.stop()
        self.tmp.cleanup()

    def run_main(self, *argv):
        buffer = io.StringIO()
        with redirect_stdout(buffer), redirect_stderr(buffer):
            code = dk.main([*argv, "--local-root", str(self.local)] if argv[0] != "self-test" else list(argv))
        return code, buffer.getvalue()

    def fitted(self):
        fitted = self.local / "work" / "B-BUTTONS" / "fitted"
        fitted.mkdir(parents=True, exist_ok=True)
        records = self.local / "provenance" / "fit"
        records.mkdir(parents=True, exist_ok=True)
        for m in FAM.members:
            plate = dk.upscaled(frame(arc=True), FAM.master)
            pngio.write(fitted / f"plate.{m.name}.png", plate)
            (records / f"plate.{m.name}.json").write_text(json.dumps({"record": f"fit:plate.{m.name}", "master": {"sha256": "old"}, "limits": {"halo_mean_de": 15.0}}))
        return fitted

    def test_build_writes_the_parts_and_honest_records(self):
        self.fitted()
        code, text = self.run_main("gloss")
        self.assertEqual(code, 0, text)
        code, text = self.run_main("build")
        self.assertEqual(code, 0, text)
        masters, rules = self.local / "masters", self.local / "provenance" / "rule"
        self.assertEqual(json.loads((self.local / "provenance" / "fit" / "plate.a_btn.json").read_text())["crescent"]["ring_master"], Path(pinned_source.SOURCES[dk.RING_MASTER].file).name)
        self.assertEqual(len(list(masters.glob("glyph.*.png"))), 3)
        glyph = json.loads((rules / "glyph.b_btn.json").read_text())
        hover = json.loads((rules / "plate.b_btn_hover.json").read_text())
        self.assertEqual(set(glyph["sources"]), {f"{folder}/f{k}" for folder in ("2-b", "3-b") for k in range(3)})  # the twin's frames are sources too
        self.assertTrue(glyph["template_sources"])
        self.assertFalse(hover["template_sources"])
        self.assertIsNone(glyph["clip_source"])
        self.assertEqual(hover["clip_source"], bk.sha256_file(masters / "plate.b_btn.png"))  # an overlay is clipped by the plate master: its hash is in the record
        self.assertEqual(glyph["image_sha256"], bk.sha256_file(masters / "glyph.b_btn.png"))
        for key in ("vote_de", "min_support", "dome_de", "speck_de", "symbol_share"):
            self.assertIn(key, glyph["parameters"])
        gloss = json.loads((self.local / "provenance" / "fit" / "plate.a_btn.json").read_text())
        self.assertEqual(gloss["fit_master"], {"sha256": "old"})
        self.assertTrue(gloss["halo_gate"]["relaxed"])

    def test_gloss_refuses_a_plate_with_no_fit_record_and_a_wrong_size(self):
        fitted = self.fitted()
        (self.local / "provenance" / "fit" / "plate.c_btn.json").unlink()
        code, text = self.run_main("gloss")
        self.assertEqual(code, 2)
        self.assertIn("no fit record", text)
        self.assertFalse((self.local / "masters" / "plate.a_btn.png").exists())
        (self.local / "provenance" / "fit" / "plate.c_btn.json").write_text("{}")
        pngio.write(fitted / "plate.a_btn.png", pngio.Image(6, 6, bytearray(144)))
        code, text = self.run_main("gloss", "--dry-run")
        self.assertEqual(code, 2)
        self.assertIn("plate master is", text)

    def test_gloss_dry_run_writes_nothing(self):
        self.fitted()
        code, _ = self.run_main("gloss", "--dry-run")
        self.assertEqual(code, 0)
        self.assertFalse((self.local / "masters" / "plate.a_btn.png").exists())

    def test_gloss_refuses_without_the_pinned_ring(self):
        self.fitted()
        (self.local / pinned_source.SOURCES[dk.RING_MASTER].file).unlink()
        code, text = self.run_main("gloss")
        self.assertEqual(code, 2)
        self.assertIn("is missing", text)

    def test_only_and_family_must_agree(self):
        code, text = self.run_main("build", "--only", "nope")
        self.assertEqual(code, 2)
        self.assertIn("do not hold", text)
        code, text = self.run_main("build", "--family", "test", "--only", "c_btn", "--dry-run")
        self.assertEqual(code, 0)
        self.assertIn("3 parts", text)
        self.assertNotIn("glyph.a_btn", text)
        with self.assertRaises(dk.DiscError):
            dk.chosen_families("nope", None)

    def test_place_refuses_a_dome_with_no_generator_record(self):
        code, text = self.run_main("place")
        self.assertEqual(code, 2)
        self.assertIn("no generator record", text)

    def test_build_with_missing_frames_fails_cleanly(self):
        for path in (self.local / "census" / "frames" / "4-c").glob("*.png"):
            path.unlink()
        code, text = self.run_main("build", "--dry-run")
        self.assertEqual(code, 2)
        self.assertIn("no frame", text)


if __name__ == "__main__":
    unittest.main()
