"""ARC-UI-6768: tests of pointer_build.py on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

from tools.steamwoven_ui.shared import fit
from tools.steamwoven_ui.strips import pointer_build as b

MIDDLE = np.linspace((130, 96, 51), (67, 45, 21), 42)


def frame(part: b.Facets | b.Shell) -> np.ndarray:
    """An original's frame: brown metal, green glass, clear where the shape leaves most of a pixel free."""
    cover = b.facet_picture(part)[1] if isinstance(part, b.Facets) else b.shell(part, b.FINE)[0]
    seen = b.by_pixel(cover, part.units)[:, 0] > 0.4
    colour = np.tile((120.0, 85.0, 45.0), (len(seen), 1))
    if isinstance(part, b.Shell):
        colour[b.by_pixel(b.shell(part, b.FINE)[1].astype(float), part.units)[:, 0] > 0.6] = (55, 75, 6)
    return np.dstack([colour.reshape(part.units[1], part.units[0], 3), np.where(seen, 255, 0).reshape(part.units[1], part.units[0])])


class PointerTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.made = {name: b.picture(name, frame(part), MIDDLE) for name, part in b.PARTS.items()}

    def test_the_masters_have_the_sizes_of_the_manifest_and_this_writer(self) -> None:
        parts = {p["id"]: p for p in json.loads(fit.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        for name, picture in self.made.items():
            self.assertEqual([picture.shape[1], picture.shape[0]], parts[name]["size"], name)
            self.assertEqual(parts[name]["provenance"], f"rule:pointer_build:{name}")
            self.assertEqual(fit.OWN_WRITERS[name], "pointer_build")

    def test_an_edge_is_one_pixel_soft(self) -> None:
        for name, picture in self.made.items():
            partly = (picture[..., 3] > 5) & (picture[..., 3] < 250)
            for line in partly:      # along a row a slanting edge passes at most four pixels
                runs = "".join("x" if p else " " for p in line).split()
                self.assertLessEqual(max((len(r) for r in runs), default=0), 4 if name != "gauge.scrllslideb" else 6, name)

    def test_the_needle_is_two_separate_arrows_lit_at_the_left(self) -> None:
        picture = self.made["gauge.timepnts"]
        self.assertEqual(picture[14:88, :, 3].max(), 0)
        for rows in (slice(0, 5), slice(96, 102)):
            self.assertGreater((picture[rows, 6:8, :3] @ b.LUMA).mean(), 1.4 * (picture[rows, 14:16, :3] @ b.LUMA).mean())

    def test_the_pointer_has_a_sharp_tip_and_one_dark_foot(self) -> None:
        picture = self.made["gauge.mt_apt"]
        self.assertLessEqual((picture[:, 0, 3] > 100).sum(), 1)
        self.assertGreater(picture[4, 30, 0], 100)
        self.assertLess(picture[22, 30, 0], 70)

    def test_the_thumbs_ends_meet_the_middle_piece_in_its_own_colours(self) -> None:
        for name, row in (("gauge.scrllslidet", -1), ("gauge.scrllslideb", 0)):
            self.assertLess(np.abs(self.made[name][row, :, :3] - MIDDLE).max(), 6, name)
            self.assertGreaterEqual(self.made[name][row, :, 3].min(), 254, name)

    def test_the_picture_is_measured_by_original_pixel(self) -> None:
        part = b.PARTS["gauge.mt_apt"]
        same = np.kron(frame(part), np.ones((4, 4, 1)))
        theirs, ours, away = b.differences("gauge.mt_apt", same, frame(part))
        self.assertAlmostEqual(theirs, ours, places=6)
        self.assertAlmostEqual(away, 0, places=6)

    def test_a_folder_outside_the_local_root_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as t, tempfile.TemporaryDirectory() as other:
            self.assertEqual(b.main(["build", "--out", other, "--local-root", t]), 2)

    def test_build_writes_the_four_parts(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            root = Path(t)
            for part in b.PARTS.values():
                (root / "census" / "frames" / part.folder).mkdir(parents=True)
                Image.fromarray(frame(part).astype(np.uint8), "RGBA").save(root / "census" / "frames" / part.folder / "f0.png")
            (root / "masters").mkdir()
            Image.fromarray(np.dstack([np.tile(MIDDLE, (6, 1, 1)), np.full((6, 42), 255)]).astype(np.uint8), "RGBA").save(root / "masters" / f"{b.MIDDLE_PART}.png")
            self.assertEqual([p.stem for p in b.build(root, root / "out")], list(b.PARTS))


if __name__ == "__main__":
    unittest.main()
