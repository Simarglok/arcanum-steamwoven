"""ARC-UI-4795: the painted lens ring is centred in its picture, on synthetic rings only (a planted off-centre brass circle inside a centred alpha)."""
from __future__ import annotations

import contextlib
import io
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.kit import kit_check
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.checks import ring_centre, socket_check

SIZE = 378          # the ring master, 3.6 px a unit
PX_UNIT = SIZE / ring_centre.ring_units()


EVEN = mock.patch.object(ring_centre, "LIGHT", {})       # the synthetic rings are lit evenly


def setUpModule() -> None:
    EVEN.start()


def tearDownModule() -> None:
    EVEN.stop()


def ring(shift: tuple[float, float] = (0.0, 0.0), size: int = SIZE, filled: bool = False, shadow: bool = True) -> pngio.Image:
    """A dark-outlined band (alpha: radii 159 to 175 of 378 around the middle) with a brass circle of radii 163 to 171 painted `shift` px off the middle (scaled to `size`),
    over a soft shadow down and right of the band; `filled` adds the dark fill inside."""
    k = size / SIZE
    image = pngio.Image.blank(size, size)
    mid = size / 2.0
    for y in range(size):
        for x in range(size):
            r = ((x + 0.5 - mid) ** 2 + (y + 0.5 - mid) ** 2) ** 0.5 / k
            rb = ((x + 0.5 - mid - shift[0] * k) ** 2 + (y + 0.5 - mid - shift[1] * k) ** 2) ** 0.5 / k
            rs = ((x + 0.5 - mid - 4 * k) ** 2 + (y + 0.5 - mid - 5 * k) ** 2) ** 0.5 / k
            cover = lambda v, lo, hi: max(0.0, min(1.0, min(v - lo, hi - v) * k + 0.5))
            band = cover(r, 159, 175)
            brass = cover(rb, 163, 171)
            dim = 0.45 * cover(rs, 158, 178) * (1 - band) if shadow else 0.0
            fill = 1.0 if filled and r < 159 else 0.0
            if band or dim or fill:
                luma = 150 * brass + 8 * (1 - brass)
                value = int(luma) if band else 0
                a = round(255 * max(band, dim, fill))
                image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((value, value, value // 2, a)) if band else bytes((8, 8, 8, a)) if fill and not dim else bytes((0, 0, 0, a))
    return image


def offset(image: pngio.Image) -> float:
    found, why = ring_centre.offset_units(image)
    assert found is not None, why
    return (found[0] ** 2 + found[1] ** 2) ** 0.5


class ImageTests(unittest.TestCase):
    def test_a_centred_ring_passes_with_and_without_fill(self) -> None:
        for filled in (False, True):
            image = ring(filled=filled)
            self.assertEqual(ring_centre.check_image(image, "hardware.lens_ring", "masters"), [])
            self.assertLess(offset(image), 0.01)

    def test_the_planted_brass_circle_off_centre_inside_a_centred_alpha_fails_where_the_alpha_check_passes(self) -> None:
        planted = ring(shift=(0.4, -0.3), shadow=False)      # 0.5 px = about 0.14 units; the alpha is untouched, centred and symmetric
        self.assertEqual(ring_centre.check_image(planted, "hardware.lens_ring", "masters/steps/x1-2")[0].detail[:21], "the painted ring is 0")
        self.assertAlmostEqual(offset(planted), 0.5 / PX_UNIT, delta=0.02)
        face = socket_check.ring_face(planted)
        part = next(p for p in socket_check.socketed() if p.name == "hardware.lens_ring")
        self.assertEqual([f.check for f in socket_check.check_face(part, "idle", face) if f.check == "centre"], [], "the alpha check does not see it")

    def test_the_limit_is_005_units(self) -> None:
        edge = 0.05 * PX_UNIT
        self.assertEqual(ring_centre.check_image(ring(shift=(edge * 0.8, 0)), "hardware.lens_ring", "masters"), [])
        self.assertTrue(ring_centre.check_image(ring(shift=(edge * 1.3, 0)), "hardware.lens_ring", "masters"))
        self.assertTrue(ring_centre.check_image(ring(shift=(0, -edge * 1.3), filled=True), "hardware.lens_ring_filled", "masters"))

    def test_the_bevels_light_is_taken_off_and_a_ring_without_it_fails(self) -> None:
        with mock.patch.object(ring_centre, "LIGHT", {SIZE: (0.3, -0.2)}):
            self.assertEqual(ring_centre.check_image(ring(shift=(0.3 * PX_UNIT, -0.2 * PX_UNIT)), "hardware.lens_ring", "masters"), [])
            self.assertTrue(ring_centre.check_image(ring(), "hardware.lens_ring", "masters"))

    def test_a_step_picture_of_a_smaller_size_is_judged_in_units(self) -> None:
        for size in (252, 189, 126):
            self.assertEqual(ring_centre.check_image(ring(size=size), "hardware.lens_ring", "baked/x"), [], size)
            planted = ring(shift=(0.9, 0.0), size=size)
            self.assertTrue(ring_centre.check_image(planted, "hardware.lens_ring", "baked/x"), size)

    def test_an_empty_picture_and_a_non_square_one_are_input_findings(self) -> None:
        self.assertIn("no ring band", ring_centre.check_image(pngio.Image.blank(SIZE, SIZE), "hardware.lens_ring", "masters")[0].detail)
        self.assertIn("square", ring_centre.check_image(pngio.Image.blank(SIZE, SIZE - 2), "hardware.lens_ring", "masters")[0].detail)


class FolderTests(unittest.TestCase):
    def make(self, root: Path, where: str, name: str, image: pngio.Image) -> None:
        folder = root / where
        folder.mkdir(parents=True, exist_ok=True)
        pngio.write(folder / f"{name}.png", image)

    def pair(self, root: Path, where: str, size: int = 126, shift: tuple[float, float] = (0.0, 0.0)) -> None:
        self.make(root, where, "hardware.lens_ring", ring(size=size, shift=shift, shadow=False))
        self.make(root, where, "hardware.lens_ring_filled", ring(size=size, shift=shift, filled=True, shadow=False))

    def test_masters_step_folders_and_baked_steps_are_all_read(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            self.pair(root, "masters")
            self.pair(root, "masters/steps/x1-3")
            self.pair(root, "masters/steps/x2-3", shift=(0.9, 0.0))
            self.make(root, "baked/x1-3", "hardware.lens_ring_filled", ring(size=126, filled=True, shift=(0.0, 0.9)))
            self.make(root, "baked/x1-3", "plate.other", ring(size=126))
            report = ring_centre.check_masters(root / "masters")
        self.assertEqual(report.pictures, 7)
        self.assertEqual(sorted((f.where, f.part) for f in report.findings),
                         [("baked/x1-3", "hardware.lens_ring"), ("baked/x1-3", "hardware.lens_ring_filled"),
                          ("masters/steps/x2-3", "hardware.lens_ring"), ("masters/steps/x2-3", "hardware.lens_ring_filled")])

    def test_a_folder_with_one_ring_of_the_pair_fails(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            self.make(root, "masters", "hardware.lens_ring", ring(size=126, shadow=False))
            found = ring_centre.check_masters(root / "masters").findings
        self.assertEqual([(f.part, f.where) for f in found], [("hardware.lens_ring_filled", "masters")])
        self.assertIn("is missing", found[0].detail)

    def test_main_exit_codes(self) -> None:
        with tempfile.TemporaryDirectory() as tmp, contextlib.redirect_stdout(io.StringIO()) as out:
            root = Path(tmp)
            (root / "masters").mkdir()
            self.assertEqual(ring_centre.main(["--root", str(root)]), 2)
            self.pair(root, "masters")
            self.assertEqual(ring_centre.main(["--root", str(root)]), 0)
            self.pair(root, "baked/x1-3", shift=(0.9, 0.0))
            self.assertEqual(ring_centre.main(["--root", str(root)]), 1)
        self.assertIn("RING CENTRE FAIL", out.getvalue())

    def test_kit_check_fails_on_a_baked_ring_and_names_it(self) -> None:
        with tempfile.TemporaryDirectory() as tmp, contextlib.redirect_stdout(io.StringIO()) as out:
            root = Path(tmp)
            self.pair(root, "masters")
            self.assertEqual(kit_check.main(["--no-census", "--masters", str(root / "masters")]), 0, out.getvalue())
            self.pair(root, "baked/x1-3", shift=(0.0, 0.9))
            self.assertEqual(kit_check.main(["--no-census", "--masters", str(root / "masters")]), 1)
        self.assertIn("hardware.lens_ring_filled (baked/x1-3): the painted ring is 0.", out.getvalue())
        self.assertIn("KIT CHECK FAIL: 2 lens ring picture(s) not centred", out.getvalue())


if __name__ == "__main__":
    unittest.main()
