"""ARC-DEV-5356: painted_controls.py on synthetic pictures only (needs numpy, scipy and Pillow: the private venv of `schematic.py`; skipped without them)."""
from __future__ import annotations

import contextlib
import io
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

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.steamwoven_ui import painted_controls as pc  # noqa: E402

BOOK = "backdrop.book_main"
COMPOSER = "src/Arcanum.Presentation/SteamwovenKitComposer.cs"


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
            arts = {c.art for name, (_, uses) in pc.BACKGROUNDS.items() if window in {use[0] for use in uses} for c in pc.controls_on(name)}
            self.assertEqual({c.art for c in controls} - arts, set(), window)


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


if __name__ == "__main__":
    unittest.main()
