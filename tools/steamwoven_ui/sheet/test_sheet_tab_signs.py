"""Tests of sheet_tab_signs.py on synthetic pictures (the private venv: numpy, scipy, Pillow)."""
from __future__ import annotations

import hashlib
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

from tools.steamwoven_ui.sheet import sheet_tab_signs as st
from tools.steamwoven_ui.strips import strip_details as sd

GREEN = (40, 39, 12)
RED, GOLD = ((110, 28, 32), (75, 25, 28)), ((100, 96, 24), (70, 55, 24))
LIT = 2.2


def pictures(root: Path) -> Path:
    """The three arts (a sign of two colours in cells; lit in the hover and pressed frames, white in the middle) and masters of a dome whose pressed overlay is half black; the old signs are magenta."""
    ys, xs = np.mgrid[:39, :39]
    odd = ((xs + ys) % 2 == 1)[..., None]
    masters = root / "masters"
    masters.mkdir(parents=True)
    for name, (art, pieces) in st.TABS.items():
        folder = root / "census" / "frames" / f"{art}-tab"
        folder.mkdir(parents=True)
        old = np.zeros((138, 138, 4), np.uint8)
        old[..., 3] = 128
        for state in range(3):
            frame = np.zeros((39, 39, 4)) + (*GREEN, 255)
            for piece, inks in zip(pieces, (RED, GOLD)):
                ink = np.where(odd, inks[1], np.minimum(np.array(inks[0]) * (1, 1.9, LIT)[state], 255))
                if state:
                    ink = np.where((np.hypot(xs - 19, ys - 19) < 6)[..., None] & ~odd, 255, ink)
                frame[..., :3] = np.where(st.outline(piece, size=39, scale=1.0)[..., None] > 0.5, ink, frame[..., :3])
            Image.fromarray(frame.astype(np.uint8), "RGBA").save(folder / f"f{state}.png")
        for piece in pieces:
            old[st.outline(piece, st.GLYPH_SHIFT) > 0] = (255, 0, 255, 255)
        plate = np.zeros((138, 138, 4), np.uint8) + np.array((*GREEN, 255), np.uint8)
        Image.fromarray(plate, "RGBA").save(masters / f"plate.{name}.png")
        Image.fromarray(old, "RGBA").save(masters / f"plate.{name}_pressed.png")
    return masters


class SheetTabSignTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.folder = tempfile.TemporaryDirectory()
        cls.root = Path(cls.folder.name)
        cls.masters = pictures(cls.root)
        cls.pins = mock.patch.object(st, "SHADE_FROM", {n: hashlib.sha256((cls.masters / f"plate.{n}_pressed.png").read_bytes()).hexdigest() for n in st.TABS})
        cls.pins.start()
        cls.addClassCleanup(cls.pins.stop)
        cls.parts = st.build(cls.root, cls.masters)

    @classmethod
    def tearDownClass(cls) -> None:
        cls.folder.cleanup()

    def at(self, ident: str, x: float, y: float, shift=(0.0, 0.0)) -> np.ndarray:
        return self.parts[ident][int((y + shift[1]) * st.S), int((x + shift[0]) * st.S)].astype(int)

    def test_only_the_nine_sign_layers_are_made_and_no_dome(self) -> None:
        self.assertEqual({f"{kind}.{name}{end}" for name in st.TABS for kind, end in (("glyph", ""), ("plate", "_hover"), ("plate", "_pressed"))}, set(self.parts))
        self.assertEqual({(138, 138, 4)}, {p.shape for p in self.parts.values()})

    def test_a_lit_sign_lies_exactly_over_the_sign_at_rest(self) -> None:
        for name in st.TABS:
            idle = st.sign(self.root, name, 0, st.GLYPH_SHIFT)[..., 3]
            self.assertLessEqual(np.abs(self.parts[f"plate.{name}_hover"][..., 3] / 255 - idle).max(), 0.01)

    def test_the_key_lies_over_the_shield(self) -> None:
        key, shield = self.at("glyph.char_common_skills", 22.5, 19.5), self.at("glyph.char_common_skills", 22.5, 12.5)
        self.assertGreater(key[1] - key[2], 25)
        self.assertGreater(shield[0] - shield[1], 40)
        self.assertGreater(self.at("glyph.char_common_skills", 22.5, 27.5)[0], 60)

    def test_white_hot_cells_stay_white(self) -> None:
        self.assertGreater(self.at("plate.char_common_skills_hover", 20.5, 18.5, st.GLYPH_SHIFT)[2], 180)

    def test_the_old_sign_is_gone_and_the_shade_of_the_dome_stays(self) -> None:
        old = np.asarray(Image.open(self.masters / "plate.char_tech_skills_pressed.png"))
        new = self.parts["plate.char_tech_skills_pressed"]
        self.assertTrue((new[0:12, 0:12] == old[0:12, 0:12]).all())
        magenta = (new[..., 0] > 120) & (new[..., 2] > 120) & (new[..., 1] < 60)
        self.assertFalse(magenta.any())
        self.assertAlmostEqual(128, int(self.at("plate.char_tech_skills_pressed", 19.55, 20.0, st.GLYPH_SHIFT)[3]), delta=12)

    def test_both_lit_looks_keep_the_strips_share_of_the_contrast(self) -> None:
        out = self.root / "cand"
        st.write(self.parts, out, self.root, self.masters)
        for name, twin in st.TWINS.items():          # the strip's own layers, from the same pictures
            folder = next((self.root / "census" / "frames").glob(f"{st.TABS[name][0]}-*"))
            strip = self.root / "census" / "frames" / f"{sd.SIGNS[twin][0]}-strip"
            if not strip.exists():
                strip.symlink_to(folder)
            Image.open(self.masters / f"plate.{name}.png").save(self.masters / f"plate.{twin}.png")
            for ident, state in ((f"glyph.{twin}", 0), (f"plate.{twin}_hover", 2), (f"plate.{twin}_pressed", 1)):
                layer = sd.sign_layer(self.root, twin, state) * (1, 1, 1, 255)
                Image.fromarray(np.rint(layer).clip(0, 255).astype(np.uint8), "RGBA").save(self.masters / f"{ident}.png")
        shares = dict(st.measure(self.root, out, self.masters))
        self.assertEqual(10, len(shares))
        for name in st.TABS:
            for end in ("_hover", "_pressed"):
                self.assertGreater(shares[f"plate.{name}{end}"], 0.5)
                if name in st.TWINS:
                    self.assertGreater(shares[f"plate.{name}{end}"], shares[f"plate.{st.TWINS[name]}{end}"] - 0.02)

    def test_a_folder_without_the_candidate_layers_is_not_measured(self) -> None:
        empty = self.root / "empty"
        empty.mkdir()
        with self.assertRaisesRegex(st.SignError, "missing"):
            st.measure(self.root, empty, self.masters)

    def test_the_shade_is_never_read_from_the_tools_own_output(self) -> None:
        own = self.root / "own"
        st.write(self.parts, own, self.root, self.masters)
        for name in st.TABS:
            Image.open(self.masters / f"plate.{name}.png").save(own / f"plate.{name}.png")
        with self.assertRaisesRegex(st.SignError, "before ARC-UI-5961"):
            st.build(self.root, own)

    def test_the_shared_sets_are_never_written(self) -> None:
        with tempfile.TemporaryDirectory() as bare:          # not there yet: they are not made either
            for name in ("masters", "baked/x1", "Baked/x1", "backup-pre-X"):
                with self.subTest(absent=name), self.assertRaises(st.SignError):
                    st.write(self.parts, Path(bare) / name, Path(bare), self.masters)
            self.assertEqual([], list(Path(bare).iterdir()))
        source, backup = self.root / "set", self.root / "backup-pre-X"
        for folder in (source, backup, self.root / "baked"):
            folder.mkdir()
        alias = self.root / "alias"
        alias.symlink_to(self.masters)
        folders = [self.masters, self.root / "baked" / "x1", source, source / "inner", backup, alias, self.root, self.root.parent]
        if (self.root / "MASTERS").exists():             # a disk that does not tell the case
            folders.append(self.root / "MASTERS")
        for folder in folders:
            with self.subTest(folder=folder.name), self.assertRaises(st.SignError):
                st.write(self.parts, folder, self.root, source)
        out, kept = self.root / "linked", self.masters / "plate.char_tech_skills_pressed.png"
        out.mkdir()
        before = kept.read_bytes()
        (out / kept.name).symlink_to(kept)
        st.write(self.parts, out, self.root, self.masters)
        self.assertEqual(before, kept.read_bytes())
        self.assertFalse((out / kept.name).is_symlink())


if __name__ == "__main__":
    unittest.main()
