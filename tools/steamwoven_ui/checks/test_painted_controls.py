"""ARC-DEV-5356: painted_controls.py on synthetic pictures only (needs numpy, scipy and Pillow: the private venv of `schematic.py`; skipped without them)."""
from __future__ import annotations

import contextlib
import io
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

try:
    import numpy as np
    from PIL import Image
except ImportError:  # the system python has none
    np = None

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.steamwoven_ui.kit import kit_check  # noqa: E402
from tools.steamwoven_ui.checks import painted_controls as pc  # noqa: E402
from tools.steamwoven_ui.schematics import schematic  # noqa: E402

BOOK = "backdrop.book_main"
COMPOSER = "src/Arcanum.Presentation/SteamwovenKitComposer.cs"


WOOD = "backdrop.schematic_base"

NO_LENS = ("options", "pre-made characters", "new character", "race (undrawn)", "portrait and name (undrawn)")   # the original has no round view in them

class TableTests(unittest.TestCase):
    def test_the_places_are_the_viewers(self) -> None:
        for file, texts in pc.SOURCES.items():
            source = (pc.ROOT / file).read_text(encoding="utf-8")
            for text in texts:
                self.assertIn(text, source, f"{file} moved a control: update painted_controls.WINDOWS and SOURCES")

    def test_every_kit_window_background_has_a_row_of_its_size(self) -> None:
        source = (pc.ROOT / COMPOSER).read_text(encoding="utf-8")
        windows = source[source.index("SteamwovenKitWindowSpec> Windows"):source.index("BarterDoll { get; }")]
        pieces = re.findall(r'\("(backdrop\.\w+)", (\d+)\)', windows)
        self.assertGreaterEqual(len(pieces), 12)
        for name, width in pieces:
            self.assertIn(name, pc.BACKGROUNDS)
            self.assertLessEqual(abs(pc.BACKGROUNDS[name][0][0] * pc.UNIT - int(width)), 6, name)
        overlays = re.findall(r'new\("(backdrop\.\w+)", (\d+), (\d+)\)', source)
        self.assertGreaterEqual(len(overlays), 4)
        for name, width, height in overlays:
            self.assertIn(name, pc.BACKGROUNDS)
            size = pc.BACKGROUNDS[name][0]
            self.assertLessEqual(max(abs(size[0] * pc.UNIT - int(width)), abs(size[1] * pc.UNIT - int(height))), 6, name)

    def test_every_control_lies_on_a_background(self) -> None:
        for window, controls in pc.WINDOWS.items():
            keys = {c.key for name, (_, uses) in pc.BACKGROUNDS.items() if window in {use[0] for use in uses} for c in pc.controls_on(name)}
            self.assertEqual({c.key for c in controls} - keys, set(), window)

    def test_every_window_but_the_options_has_its_lens_ring_and_the_kits_parts_exist(self) -> None:
        parts = {part["id"] for part in json.loads((pc.ROOT / "tools/steamwoven_ui/kit.json").read_text(encoding="utf-8"))["parts"]}
        for window, controls in pc.WINDOWS.items():
            lenses = 0 if window in NO_LENS else 1
            self.assertEqual(sum(c.names == ("lens_ring",) for c in controls), lenses, window)
            for control in controls:
                if not control.art:
                    self.assertIn(control.title, parts)

    def test_the_sheets_discs_have_the_buttons_the_kit_draws_there(self) -> None:
        source = (pc.ROOT / COMPOSER).read_text(encoding="utf-8")
        self.assertIn('(row < 2 ? "char_htft" : "char_") + (plus ? "plus" : "minus")', source)
        discs = {(c.names[0], c.x, c.y) for c in pc.controls_on("backdrop.char_maint") if c.size == (21, 21)}
        self.assertEqual(discs, {("char_htftminus", 409, 144), ("char_htftminus", 409, 214), ("char_htftplus", 465, 144), ("char_htftplus", 465, 214)})

    def test_a_doll_view_is_searched_for_the_toggles_above_it(self) -> None:
        for name in ("backdrop.loot_pd", "backdrop.barter_pd"):
            self.assertLessEqual({338, 339}, {c.art for c in pc.controls_on(name) if c.y < 0}, name)


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class PaintedTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temporary = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temporary.cleanup)
        cls.folder = Path(cls.temporary.name)
        cls.faces = {}
        for index, control in enumerate(pc.WINDOWS["logbook"]):
            cls.faces[control.art] = cls.face(control, index)
            Image.fromarray(cls.faces[control.art]).save(cls.folder / f"plate.{control.names[0]}.png")
        # the open book: noisy paper, a striped page edge under the tabs, dark wood right of it (units from the book's corner)
        rng = np.random.default_rng(1)
        ground = np.full((1440, 2286), 140.0)
        ground[:, 1908:2013] = np.where(np.arange(105) // 7 % 2, 95.0, 55.0)
        ground[:, 2013:] = 35.0
        ground += rng.normal(0, 4, ground.shape)
        cls.clean = np.dstack([np.clip(ground, 0, 255).astype(np.uint8)] * 3 + [np.full(ground.shape, 255, np.uint8)])

    @staticmethod
    def face(control, seed: int):
        """A tab or an arrow: a light plate cut off at the lower right with a sign of its own."""
        rng = np.random.default_rng(100 + seed)
        w, h = round(control.size[0] * pc.UNIT), round(control.size[1] * pc.UNIT)
        luma = np.full((h, w), 170.0)
        sign = np.kron(rng.integers(0, 2, (5, 4)), np.ones((h // 9, w // 9)))
        top, left = h // 6, w // 4
        luma[top:top + sign.shape[0], left:left + sign.shape[1]][sign > 0] = 40
        ys, xs = np.mgrid[0:h, 0:w]
        alpha = np.where(xs + ys < (w + h) * 0.8, 255, 0)
        return np.dstack([luma] * 3 + [alpha]).astype(np.uint8)

    def book(self, down: float = 0, arts: tuple[int, ...] = (), gain: float = 1.0):
        picture = self.clean.copy()
        for control in pc.WINDOWS["logbook"]:
            if control.art in arts:
                face = self.faces[control.art]
                x, y = round((control.x - 165) * pc.UNIT), round((control.y + down) * pc.UNIT)
                face = face[:max(0, picture.shape[0] - y)]
                shape = face[..., 3] > 0
                picture[y:y + face.shape[0], x:x + face.shape[1], :3][shape] = (face[..., :3][shape] * gain).astype(np.uint8)
        return picture

    def check(self, picture, name: str = BOOK, **options) -> pc.Report:
        with tempfile.TemporaryDirectory() as folder:
            Image.fromarray(picture).save(Path(folder) / f"{name}.png")
            return pc.check_folder(Path(folder), self.folder, **options)

    def test_the_arrow_and_the_seven_tabs_painted_41_units_low_are_named(self) -> None:
        arts = (265, 267, 271, 266, 270, 268, 269, 273)
        report = self.check(self.book(41, arts, gain=0.8))
        self.assertEqual({f.art for f in report.failed}, set(arts))
        self.assertEqual(len(report.findings), 8)
        for finding in report.findings:
            self.assertRegex(finding.detail, r"\([+-][01], \+4[012] from the control's place\)")

    def test_a_clean_background_passes(self) -> None:
        report = self.check(self.clean)
        self.assertEqual(report.findings, [])
        compared, clean = report.looked[BOOK]
        self.assertEqual(compared, 9)
        self.assertLess(clean, 0.9)

    def test_a_control_painted_at_its_own_place_is_found_and_named_alone(self) -> None:
        self.assertEqual([f.art for f in self.check(self.book(0, (271,))).findings], [271])

    def test_a_flat_plate_with_no_sign_is_not_the_control(self) -> None:
        picture = self.clean.copy()
        picture[300:450, 1915:2010, :3] = 170
        self.assertEqual(self.check(picture).findings, [])

    def test_the_originals_frames_are_faces_too(self) -> None:
        with tempfile.TemporaryDirectory() as empty, tempfile.TemporaryDirectory() as frames, tempfile.TemporaryDirectory() as masters:
            (Path(frames) / "271-Tab_Rep").mkdir()
            Image.fromarray(self.faces[271]).resize((46, 41), Image.Resampling.BOX).save(Path(frames) / "271-Tab_Rep" / "f0.png")
            Image.fromarray(self.book(20, (271,))).save(Path(masters) / f"{BOOK}.png")
            report = pc.check_folder(Path(masters), Path(empty), Path(frames))
        self.assertEqual([f.art for f in report.findings], [271])
        self.assertIn("original 271-Tab_Rep f0", report.findings[0].detail)
        self.assertEqual(sum("not compared: no face" in note for note in report.notes), 8)

    def test_a_toggle_painted_low_on_the_doll_view_is_found(self) -> None:
        with tempfile.TemporaryDirectory() as folder, tempfile.TemporaryDirectory() as masters:
            toggle = next(c for c in pc.controls_on("backdrop.loot_pd") if c.art == 338)
            face = self.face(toggle, 50)
            Image.fromarray(face).save(Path(folder) / "plate.pd_lil_butt.png")
            picture = np.full((960, 1290, 4), 255, np.uint8)
            picture[..., :3] = np.random.default_rng(3).integers(30, 70, (960, 1290, 1))
            x, y = round(toggle.x * pc.UNIT), round((toggle.y + 40) * pc.UNIT)
            picture[y:y + face.shape[0], x:x + face.shape[1]] = face
            Image.fromarray(picture).save(Path(masters) / "backdrop.loot_pd.png")
            self.assertEqual([f.art for f in pc.check_folder(Path(masters), Path(folder)).findings], [338])

    def test_no_face_on_disk_is_a_finding_not_a_pass(self) -> None:
        with tempfile.TemporaryDirectory() as empty, tempfile.TemporaryDirectory() as masters:
            Image.fromarray(self.clean).save(Path(masters) / f"{BOOK}.png")
            self.assertIn("no control of it could be compared", pc.check_folder(Path(masters), Path(empty)).failed[0].detail)

    def test_a_known_finding_does_not_fail_and_a_stale_row_is_noted(self) -> None:
        with mock.patch.dict(pc.KNOWN, {(BOOK, 271): "#1"}):
            report = self.check(self.book(0, (271,)))
            self.assertEqual((len(report.findings), report.failed), (1, []))
            self.assertTrue(any("no longer painted in" in note for note in self.check(self.clean).notes))

    def test_the_maps_kept_dome_excuses_no_other_control(self) -> None:
        # ARC-UI-5491: the owner keeps the Travel button's dome (813) in the map's background, and only that one.
        rng = np.random.default_rng(11)
        controls = {c.art: c for c in pc.controls_on("backdrop.mapmain") if c.art in (811, 813)}
        with tempfile.TemporaryDirectory() as folder:
            ground = np.full((1440, 2880, 4), 255, np.uint8)
            ground[..., :3] = rng.integers(30, 70, (1440, 2880, 1))
            for art, control in controls.items():
                face = self.face(control, art)
                Image.fromarray(face).save(Path(folder) / f"plate.{control.names[0]}.png")
                x, y = round(control.x * pc.UNIT), round(control.y * pc.UNIT)
                ground[y:y + face.shape[0], x:x + face.shape[1]] = face
            Image.fromarray(ground).save(Path(folder) / "backdrop.mapmain.png")
            report = pc.check_folder(Path(folder), Path(folder), only=["backdrop.mapmain"])
        self.assertEqual({f.art for f in report.findings}, {811, 813})
        self.assertEqual([f.art for f in report.failed], [811])
        self.assertIn("kept by the owner", next(f.line() for f in report.findings if f.art == 813))

    def test_a_background_without_a_row_or_of_another_size_is_a_finding(self) -> None:
        self.assertIn("no row", self.check(self.clean, "backdrop.new_window").failed[0].detail)
        self.assertIn("units, its row says", self.check(self.clean[:720]).failed[0].detail)
        self.assertIn("no such master", self.check(self.clean, only=["backdrop.loot"]).failed[0].detail)

    def test_the_commands_exit_codes(self) -> None:
        def run(picture) -> int:
            with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()) as self.out:
                if picture is not None:
                    Image.fromarray(picture).save(Path(folder) / f"{BOOK}.png")
                return pc.main(["--masters", folder, "--faces", str(self.folder), "--frames", folder])
        self.assertEqual(run(self.clean), 0)
        self.assertIn("PAINTED CONTROLS PASS: 1 backgrounds", self.out.getvalue())
        self.assertEqual(run(self.book(41, (273,))), 1)
        self.assertEqual(run(None), 2)


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class HardwareTests(unittest.TestCase):
    """ARC-UI-4407: rings and fittings painted into a synthetic wood."""

    @classmethod
    def setUpClass(cls) -> None:
        rng = np.random.default_rng(7)
        grain = np.repeat(rng.normal(0, 7, (1440, 1)), 2880, axis=1) + rng.normal(0, 5, (1440, 2880))
        cls.wood = np.dstack([np.clip(48 + grain, 0, 255).astype(np.uint8)] * 3 + [np.full(grain.shape, 255, np.uint8)])

    @staticmethod
    def ringed(picture, x: float, y: float, inner: float, outer: float, light: float = 90, dark: float = 0):
        """A brass band round (x, y) units, lit from the upper left, with a shadow inside when `dark`."""
        picture = picture.copy()
        ys, xs = np.mgrid[0:picture.shape[0], 0:picture.shape[1]] / pc.UNIT
        radius = np.hypot(xs - x, ys - y)
        shade = 1 - 0.3 * ((xs - x) + (ys - y)) / np.maximum(radius, 1)
        band = (radius >= inner) & (radius <= outer)
        picture[..., :3][band] = np.clip(light * shade, 0, 255)[band][:, None]
        if dark:
            picture[..., :3][radius < inner] = dark
        return picture

    def report(self, picture, name: str = WOOD, faces: Path | None = None) -> pc.Report:
        with tempfile.TemporaryDirectory() as folder:
            Image.fromarray(picture).save(Path(folder) / f"{name}.png")
            return pc.check_folder(Path(folder), faces or Path(folder))

    def test_a_lens_ring_baked_near_its_place_is_named_without_any_part_on_disk(self) -> None:
        for x, y, inner, outer in ((95, 69, 44.2, 47.6), (94.5, 95, 45.5, 48.2), (120, 69.5, 44, 49)):
            report = self.report(self.ringed(self.wood, x, y, inner, outer))
            named = [f for f in report.failed if f.art == "lens_ring"]
            self.assertEqual(len(named), 1, (x, y))
            self.assertIn("hardware.lens_ring is painted in", named[0].detail)
            corner = re.search(r"at (\d+), (\d+) units", named[0].detail)
            self.assertLessEqual(max(abs(int(corner[1]) + 48 - x), abs(int(corner[2]) + 48 - y)), 2)

    def test_bare_wood_a_dark_disc_a_bright_disc_and_half_a_ring_are_no_ring(self) -> None:
        half = self.ringed(self.wood, 94.5, 69.5, 45.5, 48.2)
        half[250:] = self.wood[250:]
        for picture in (self.wood, self.ringed(self.wood, 94.5, 69.5, 0, 0, dark=5), self.ringed(self.wood, 94.5, 69.5, 0, 47), half):
            self.assertEqual([f for f in self.report(picture).findings if f.art == "lens_ring"], [])

    def test_the_rings_of_the_sheets_tabs_are_named_and_empty_sockets_are_not(self) -> None:
        sockets = self.wood
        for x in (547, 615, 683):
            sockets = self.ringed(sockets, x, 30.5, 19.5, 19.5, dark=6)
        self.assertEqual([f for f in self.report(sockets, "backdrop.char_maint").findings if f.art], [])
        ringed = sockets
        for x in (547, 615, 683):
            ringed = self.ringed(ringed, x, 30.5, 20.4, 24.6)
        self.assertEqual([f.art for f in self.report(ringed, "backdrop.char_maint").findings if f.art], ["sheet_tab_ring"] * 3)

    @staticmethod
    def dome():
        """A small button: a dark dome with a sheen and a plus on it, in a lighter rim of its own, 19 units."""
        side = round(19 * pc.UNIT)
        ys, xs = (np.mgrid[:side, :side] + 0.5) / pc.UNIT - 9.5
        radius = np.hypot(xs, ys)
        luma = 14 + 40 * np.exp(-((xs + 2.6) ** 2 + (ys + 2.6) ** 2) / 2.5)
        luma[(np.minimum(abs(xs), abs(ys)) < 0.6) & (np.maximum(abs(xs), abs(ys)) < 2.6)] = 34
        luma = np.where(radius > 5.3, 62.0, luma)
        return np.dstack([luma] * 3 + [np.where(radius < 6.6, 255, 0)]).astype(np.uint8)

    @staticmethod
    def loaded(picture):
        with tempfile.TemporaryDirectory() as folder:
            Image.fromarray(picture).save(Path(folder) / "ground.png")
            return pc.load(Path(folder) / "ground.png")

    def test_a_black_socket_under_a_dark_domed_button_is_no_button_and_the_button_is(self) -> None:
        """ARC-DEV-6068: a flat well has the dome's outline and none of its drawing."""
        name = "backdrop.char_maint"
        plus = next(c for c in pc.controls_on(name) if c.art == 24)
        face = self.dome()
        x, y = round(plus.x * pc.UNIT), round(plus.y * pc.UNIT)
        with tempfile.TemporaryDirectory() as folder:
            Image.fromarray(face).save(Path(folder) / f"plate.{plus.names[0]}.png")
            socket = self.ringed(self.wood, plus.x + 9.5, plus.y + 9.5, 0, 5.5, light=0)
            looks = pc.faces(plus, Path(folder), None)
            with mock.patch.object(pc, "beside_well", return_value=None):       # what the match alone says: the false alarm
                self.assertGreater(pc.best_match(self.loaded(socket), plus, looks).reading, 1)
            self.assertLess(pc.best_match(self.loaded(socket), plus, looks).reading, 0.9)
            self.assertEqual([f.art for f in self.report(socket, name, Path(folder)).findings if f.art == 24], [])
            for gain in (1.0, 0.5):                                             # painted in over the socket, also dimmed
                painted, shape = socket.copy(), face[..., 3] > 0
                painted[y:y + face.shape[0], x:x + face.shape[1], :3][shape] = (face[..., :3][shape] * gain).astype(np.uint8)
                self.assertIn(24, [f.art for f in self.report(painted, name, Path(folder)).findings], gain)

    def test_one_bar_ring_inside_a_bars_bright_rim_is_named_at_each_of_its_places(self) -> None:
        """ARC-DEV-5891: the ring stands inside the bar's own rounded rim, so it does not stand out from the ground on both sides; no part of the ring is on disk."""
        name = "backdrop.createcharacterbase"
        places = [(52.4, 250.2), (52.4, 300.2), (52.4, 351.2), (266.4, 251.2), (266.4, 301.2), (266.4, 351.2)]
        ys, xs = np.mgrid[0:1440, 0:2880] / pc.UNIT
        bars = self.wood.copy()
        for row in range(3):        # a black bar from ring to ring in a brass rim, close round the rings at both ends
            (left, high), (right, low) = places[row], places[row + 3]
            away = np.hypot(xs - np.clip(xs, left + 2, right - 2), ys - (high + low) / 2)
            bars[..., :3][away < 16] = 120
            bars[..., :3][away < 13] = 0
        self.assertEqual([f for f in self.report(bars, name).findings if f.art == "bar_ring"], [])
        control = next(c for c in pc.controls_on(name) if c.key == "bar_ring")
        self.assertLess(pc.best_ring(self.loaded(bars), control).reading, 0.9)
        for x, y in places:
            found = [f for f in self.report(self.ringed(bars, x, y, 11.5, 12.7), name).findings if f.art == "bar_ring"]
            self.assertEqual(len(found), 1, (x, y))

    def test_a_brass_fitting_is_compared_by_its_own_part(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            gear = next(c for c in pc.WINDOWS["schematic"] if c.key == "gear_hat")
            face = PaintedTests.face(gear, 9)
            Image.fromarray(face).save(Path(folder) / "fixture.gear_hat.png")
            picture = self.wood.copy()
            x, y = round(gear.x * pc.UNIT), round((gear.y + 20) * pc.UNIT)
            shape = face[..., 3] > 0
            picture[y:y + face.shape[0], x:x + face.shape[1]][shape] = face[shape]
            self.assertEqual([f.art for f in self.report(picture, faces=Path(folder)).findings], ["gear_hat"])
            self.assertEqual(self.report(self.wood, faces=Path(folder)).findings, [])
            with tempfile.TemporaryDirectory() as candidate:       # a candidate folder that holds another part: this one comes from the kit
                Image.fromarray(PaintedTests.face(pc.WINDOWS["schematic"][0], 3)).save(Path(candidate) / "plate.schm_larrow.png")
                Image.fromarray(picture).save(Path(candidate) / f"{WOOD}.png")
                self.assertEqual([f.art for f in pc.check_folder(Path(candidate), [Path(candidate), Path(folder)]).findings], ["gear_hat"])

    def test_a_ring_is_named_beside_the_control_it_stands_round(self) -> None:
        tab = next(c for c in pc.WINDOWS["character"] if c.art == 34)
        ys, xs = np.mgrid[0:140, 0:140] - 69.5
        plate = np.dstack([np.where(np.hypot(xs, ys) < 60, 90 + 60 * (xs * ys > 0), 20)] * 3 + [np.where(np.hypot(xs, ys) < 66, 255, 0)]).astype(np.uint8)
        with tempfile.TemporaryDirectory() as folder:
            Image.fromarray(plate).save(Path(folder) / f"plate.{tab.names[0]}.png")
            picture = self.ringed(self.wood, 547, 30.5, 20.4, 24.6)
            x, y = round(tab.x * pc.UNIT), round(tab.y * pc.UNIT)
            shape = plate[..., 3] > 0
            picture[y:y + 140, x:x + 140][shape] = plate[shape]
            self.assertEqual({f.art for f in self.report(picture, "backdrop.char_maint", Path(folder)).findings}, {34, "sheet_tab_ring"})

    def test_kit_check_fails_on_a_baked_ring_and_passes_without_it(self) -> None:
        gear = next(c for c in pc.WINDOWS["schematic"] if c.key == "gear_hat")
        for picture, code in ((self.wood, 0), (self.ringed(self.wood, 95, 71, 44.2, 47.6), 1)):
            with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()) as out:
                Image.fromarray(PaintedTests.face(gear, 9)).save(Path(folder) / "fixture.gear_hat.png")
                Image.fromarray(PaintedTests.face(pc.WINDOWS["schematic"][0], 3)).save(Path(folder) / "plate.schm_larrow.png")
                Image.fromarray(picture).save(Path(folder) / f"{WOOD}.png")
                self.assertEqual(kit_check.main(["--masters", folder]), code, out.getvalue())
            self.assertEqual("hardware.lens_ring is painted in" in out.getvalue(), code == 1)
            self.assertIn("1 finding(s) of something painted into a window background" if code else "1 window backgrounds with no control or hardware painted in", out.getvalue())

    def test_kit_check_reports_a_background_check_that_did_not_run(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / f"{WOOD}.png").write_bytes(b"")
            no_venv = mock.patch.object(schematic, "venv_python", side_effect=SystemExit("no network"))
            for code, text in ((2, "no folder"), (1, ""), (-9, ""), (None, "")):
                process = mock.Mock(run=mock.Mock(return_value=mock.Mock(returncode=code, stdout=text, stderr="")))
                with mock.patch.object(kit_check, "subprocess", process), no_venv if code is None else mock.patch.object(schematic, "venv_python", return_value=Path("python")):
                    count, found = kit_check.check_backgrounds(Path(folder))
                self.assertEqual((count, len(found)), (1, 1))
                self.assertIn("did not run", found[0])


if __name__ == "__main__":
    unittest.main()
