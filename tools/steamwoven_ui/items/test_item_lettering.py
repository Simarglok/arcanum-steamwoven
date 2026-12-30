"""ARC-UI-6181: the words on the item pictures. The tests draw with Pillow's own font, so they need no download."""
import hashlib
import io
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.items import item_lettering as lettering  # noqa: E402

try:
    import numpy as np
    from PIL import ImageFont
    import scipy  # noqa: F401
except ImportError:
    np = None


class Fonts(unittest.TestCase):
    def test_every_font_is_named_with_a_free_licence_and_a_digest(self):
        for name, (file, place, licence, digest) in lettering.FONTS.items():
            self.assertIn(licence, ("SIL OFL 1.1", "Apache 2.0"), name)
            self.assertEqual(place.split("/")[0], "apache" if licence.startswith("Apache") else "ofl", name)
            self.assertRegex(digest, r"^[0-9a-f]{64}$", name)

    def test_a_download_that_is_another_file_is_refused(self):
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(lettering.urllib.request, "urlopen", lambda *a, **k: io.BytesIO(b"no font")):
            with self.assertRaisesRegex(lettering.LetteringError, "sha256"):
                lettering.fetch(Path(folder), say=lambda _: None)
            self.assertEqual(list(Path(folder).iterdir()), [])

    def test_a_known_file_is_kept(self):
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "a.ttf").write_bytes(b"x")
            fonts = {"a": ("a.ttf", "ofl/a/", "SIL OFL 1.1", hashlib.sha256(b"x").hexdigest())}
            with mock.patch.object(lettering, "FONTS", fonts):
                said = []
                lettering.fetch(Path(folder), say=said.append)
                self.assertIn("SIL OFL 1.1", said[0])

    def test_a_download_lands_whole_under_its_name(self):
        with tempfile.TemporaryDirectory() as folder:
            fonts = {"a": ("a.ttf", "ofl/a/", "SIL OFL 1.1", hashlib.sha256(b"x").hexdigest())}
            with mock.patch.object(lettering, "FONTS", fonts), mock.patch.object(lettering.urllib.request, "urlopen", lambda *a, **k: io.BytesIO(b"x")):
                lettering.fetch(Path(folder), say=lambda _: None)
            self.assertEqual([p.name for p in Path(folder).iterdir()], ["a.ttf"])


@unittest.skipIf(np is None, "numpy, scipy and Pillow come with the item tools' environment")
class Letters(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.folder = Path(cls.temp.name)
        cls.font = cls.folder / "own.ttf"
        cls.font.write_bytes(ImageFont.load_default(size=20).font_bytes)

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def paper(self, w=40, h=20, light=200.0):
        out = np.full((h * 4, w * 4, 4), 255.0)
        out[..., :3] = light
        return out

    def line(self, text="WATER", **more):
        return lettering.Line(**{"text": text, "x0": 5, "x1": 35, "base": 12, "cap": 4, "font": self.font, "ink": (30, 20, 20), "wear": 0.0, **more})

    def dark(self, picture):
        return np.argwhere(picture[..., 0] < 120) / 4

    def test_the_line_stands_at_its_place(self):
        at = self.dark(lettering.letter(self.paper(), [self.line(align="fit")], self.folder))
        self.assertAlmostEqual(at[:, 1].min(), 5, delta=0.6)
        self.assertAlmostEqual(at[:, 1].max(), 35, delta=0.6)
        self.assertAlmostEqual(at[:, 0].min(), 8, delta=0.6)
        self.assertAlmostEqual(at[:, 0].max(), 12, delta=0.6)

    def test_slope_and_arch_move_the_ends(self):
        flat = self.dark(lettering.letter(self.paper(), [self.line("HHHHHHHH", align="fit")], self.folder))
        rising = self.dark(lettering.letter(self.paper(), [self.line("HHHHHHHH", align="fit", slope=0.1)], self.folder))
        arched = self.dark(lettering.letter(self.paper(), [self.line("HHHHHHHH", align="fit", arch=2)], self.folder))
        right = lambda at: at[at[:, 1] > 33][:, 0].max()
        middle = lambda at: at[abs(at[:, 1] - 20) < 2][:, 0].max()
        self.assertAlmostEqual(right(flat) - right(rising), 3, delta=0.6)
        self.assertAlmostEqual(middle(flat) - middle(arched), 2, delta=0.6)
        self.assertAlmostEqual(right(flat), right(arched), delta=0.8)

    def test_a_quad_lays_the_label_on_a_slanting_side(self):
        quad = ((10, 2), (30, 6), (30, 18), (10, 14))
        at = self.dark(lettering.letter(self.paper(), [self.line("HHHHHH", x0=1, x1=19, base=8, align="fit")], self.folder, quad, (20, 12)))
        left, right = at[at[:, 1] < 14][:, 0].max(), at[at[:, 1] > 26][:, 0].max()
        self.assertGreater(right - left, 1.8)
        self.assertGreaterEqual(at[:, 1].min(), 10)
        self.assertLessEqual(at[:, 1].max(), 30)

    def test_a_drum_bends_the_line_like_its_rims(self):
        drum = lettering.Drum(20, 16, ((8, 4), (16, 4)))
        at = self.dark(lettering.letter(self.paper(), [self.line("HHHHHHHHHHHH", x0=2, x1=38, base=14, align="fit")], self.folder, drum=drum))
        low = lambda x: at[abs(at[:, 1] - x) < 1.5][:, 0].max()
        for x in (8, 14, 20, 26, 32):
            self.assertAlmostEqual(low(x), 14 - 4 * (1 - (1 - ((x - 20) / 16) ** 2) ** 0.5), delta=0.6)
        self.assertGreater(at[:, 1].min(), 5)                              # 18 units round the side are only 14.4 seen from the front
        self.assertLess(at[:, 1].max(), 35)

    def test_a_row_between_two_arcs_has_a_sag_between_theirs(self):
        drum = lettering.Drum(20, 16, ((4, 1), (18, 6)))
        for base in (7, 15):
            at = self.dark(lettering.letter(self.paper(), [self.line("HHHHHHHHHHHH", x0=4, x1=36, base=base, cap=3, align="fit")], self.folder, drum=drum))
            sag = 1 + 5 * (base - 4) / 14
            for x in (9, 20, 31):
                self.assertAlmostEqual(at[abs(at[:, 1] - x) < 1.2][:, 0].max(), base - sag * (1 - (1 - ((x - 20) / 16) ** 2) ** 0.5), delta=0.5)

    def test_a_line_round_a_drum_is_refused_at_every_edge_of_the_picture(self):
        middle, left, right = (lettering.Drum(centre, 16, ((4, 2), (16, 2))) for centre in (20, 4, 36))
        for drum, line in ((middle, {"base": 2}), (middle, {"base": 22}), (left, {"x0": -8, "x1": 14}), (right, {"x0": 26, "x1": 48})):
            with self.assertRaisesRegex(lettering.LetteringError, "cut off by the edge of the picture"):
                lettering.letter(self.paper(), [self.line("HHHHHH", align="fit", **line)], self.folder, drum=drum)

    def test_a_lying_drum_bows_the_columns(self):
        drum = lettering.Drum(10, 9, ((10, 3), (30, 3)), lying=True)
        lines = [self.line("H", x0=18, x1=22, base=base, cap=2, align="fit") for base in (4, 11, 18)]
        at = self.dark(lettering.letter(self.paper(), lines, self.folder, drum=drum))
        left = lambda y0, y1: at[(at[:, 0] >= y0) & (at[:, 0] < y1)][:, 1].min()
        self.assertGreater(left(8, 12) - left(3, 6), 0.4)
        self.assertGreater(left(8, 12) - left(15, 18), 0.4)

    def test_the_arc_is_measured_from_a_drawn_rim(self):
        arc = [(x, 14 - 5 * (1 - (1 - ((x - 20) / 16) ** 2) ** 0.5)) for x in (6, 12, 21, 30)]
        middle, sag = lettering.measure_sag(arc, 20, 16)
        self.assertAlmostEqual(middle, 14)
        self.assertAlmostEqual(sag, 5)
        for bad in (arc[:1], [(12, 3), (28, 3)], [(20, 3), (40, 3)]):
            with self.assertRaisesRegex(lettering.LetteringError, "arc needs"):
                lettering.measure_sag(bad, 20, 16)

    def test_a_drum_refuses_what_it_cannot_show(self):
        drum = lettering.Drum(20, 10, ((8, 4), (16, 4)))
        for more, why in (({"drum": drum}, "out of sight"), ({"drum": drum, "quad": ((1, 1), (9, 1), (9, 9), (1, 9)), "size": (8, 8)}, "not both"),
                          ({"drum": lettering.Drum(20, 16, ((8, 4), (8, 5)))}, "different arcs"),
                          ({"drum": lettering.Drum(20, 16, ((8, 0), (12, 12)))}, "arcs of the drum cross")):
            with self.assertRaisesRegex(lettering.LetteringError, why):
                lettering.letter(self.paper(), [self.line()], self.folder, **more)

    def test_a_lying_drum_refuses_a_line_past_its_side(self):
        drum = lettering.Drum(10, 5, ((10, 1), (30, 1)), lying=True)       # the line is short along the drum, but its rows lie past the lower side
        with self.assertRaisesRegex(lettering.LetteringError, "out of sight"):
            lettering.letter(self.paper(), [self.line("H", x0=8, x1=12, base=19, cap=2)], self.folder, drum=drum)

    def test_the_ink_takes_the_light_of_the_paper(self):
        paper = self.paper()
        paper[:, 80:, :3] *= 0.3
        out = lettering.letter(paper, [self.line("HHHHHHHHHH", align="fit", ink=(120, 120, 120), strength=1.0)], self.folder)
        self.assertGreater(out[32:46, 30:60, 0].min(), 1.8 * out[32:46, 110:138, 0].min())

    def test_a_line_that_loses_ink_is_refused(self):
        paper = self.paper()
        paper[:, 80:] = 0
        with self.assertRaisesRegex(lettering.LetteringError, "past the item"):
            lettering.letter(paper, [self.line(align="fit")], self.folder)
        for bad in (self.line(base=2), self.line("HHHHHH", x0=25, x1=55, align="fit")):
            with self.assertRaisesRegex(lettering.LetteringError, "cut off"):
                lettering.letter(self.paper(), [bad], self.folder)

    def test_a_letter_the_font_lacks_is_refused(self):
        for text, why in (("W\u4e2dR", "has no"), (" ", "without text")):
            with self.assertRaisesRegex(lettering.LetteringError, why):
                lettering.letter(self.paper(), [self.line(text)], self.folder)

    def test_what_cannot_be_set_is_refused(self):
        for bad, why in ((self.line(base=90), "cut off"), (self.line(font="slab"), "no font")):
            with self.assertRaisesRegex(lettering.LetteringError, why):
                lettering.letter(self.paper(), [bad], self.folder)
        with self.assertRaisesRegex(lettering.LetteringError, "quad"):
            lettering.letter(self.paper(), [self.line()], self.folder, size=(3, 3))
        with self.assertRaisesRegex(lettering.LetteringError, "quad"):
            lettering.clear(self.paper(), (1, 1, 5, 5), quad=((1, 1), (9, 1), (9, 9), (1, 9)))
        with self.assertRaisesRegex(lettering.LetteringError, "no area"):
            lettering.letter(self.paper(), [self.line()], self.folder, ((1, 1), (1, 1), (1, 1), (1, 1)), (40, 20))

    def test_clear_takes_marks_off_and_leaves_the_rest(self):
        marked = lettering.letter(self.paper(), [self.line(align="fit")], self.folder)
        out = lettering.clear(marked, (3, 6, 37, 14))
        self.assertGreater(out[24:56, 12:148, 0].min(), 180)
        self.assertTrue((out[:20] == marked[:20]).all())


if __name__ == "__main__":
    unittest.main()
