"""Synthetic-fixture tests of the font pilot (ARC-UI-4246): no game data, no font file, no network.

Needs the packages of requirements.lock: `local/font-pilot/venv/bin/python -B -m unittest tools.font_pilot.test_font_pilot`.
"""
import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import font_pilot  # noqa: E402
import interface_roles  # noqa: E402
import metrics  # noqa: E402

S = metrics.SUPER


def block(left: float, right: float, top: float, bottom: float) -> metrics.Glyph:
    """A solid rectangle in original pixels from the pen and the baseline (up is negative)."""
    pad, baseline = 2 * S, 12 * S
    coverage = np.zeros((16 * S, 16 * S))
    coverage[baseline + round(top * S):baseline + round(bottom * S), pad + round(left * S):pad + round(right * S)] = 1
    return metrics.make_glyph(coverage, pad, baseline)


class MetricsTests(unittest.TestCase):
    def test_edges_are_in_original_pixels_from_pen_and_baseline(self) -> None:
        self.assertEqual(metrics.edges(block(1, 3, -6, 0.5)), (1.0, 3.0, -6.0, 0.5))
        self.assertIsNone(metrics.edges(block(1, 1, -6, 0)))

    def test_even_face_has_no_jitter_and_no_gap_spread(self) -> None:
        letters = set(metrics.BASELINE_LETTERS + metrics.XHEIGHT_LETTERS + metrics.CAP_LETTERS + metrics.STEM_LETTERS)
        glyphs = {ch: block(0.5, 3.5, -6 if ch.islower() else -9, 0) for ch in letters}
        report = metrics.measure(glyphs, lambda a, b: 4.0)
        self.assertEqual((report.baseline_range, report.xtop_range, report.cap_range, report.gap_sd), (0, 0, 0, 0))
        self.assertEqual(report.x_height, 6.0)

    def test_a_raised_letter_and_a_shifted_letter_show_up(self) -> None:
        glyphs = {ch: block(0.5, 3.5, -6, 0) for ch in "hilmnurvwxz"}
        glyphs["n"] = block(0.5, 3.5, -6.5, -0.5)
        glyphs["i"] = block(1.5, 3.5, -6, 0)
        report = metrics.measure(glyphs, lambda a, b: 4.0)
        self.assertAlmostEqual(report.baseline_range, 0.5)
        self.assertAlmostEqual(report.xtop_range, 0.5)
        self.assertAlmostEqual(report.gap_range, 1.0)

    def test_gap_error_is_zero_against_itself_and_one_for_one_pixel_wider_advances(self) -> None:
        glyphs = {ch: block(0.5, 3.5, -6, 0) for ch in "mnrx"}
        self.assertEqual(metrics.gap_error(glyphs, lambda a, b: 4.0, glyphs, lambda a, b: 4.0, "mnrx mn"), 0.0)
        self.assertAlmostEqual(metrics.gap_error(glyphs, lambda a, b: 5.0, glyphs, lambda a, b: 4.0, "mnrx"), 1.0)

    def test_wrap_and_fit_size(self) -> None:
        self.assertEqual(metrics.wrap("aaa bbb cc", 7, lambda ch: 1), ["aaa bbb", "cc"])
        self.assertEqual(metrics.wrap("toolongword a", 4, lambda ch: 1), ["toolongword", "a"])
        self.assertEqual(metrics.fit_size(600, 50), 12)
        with self.assertRaises(ValueError):
            metrics.fit_size(0, 1)


class PilotTests(unittest.TestCase):
    def test_every_listed_candidate_has_an_allowed_licence_and_a_pinned_source(self) -> None:
        data = font_pilot.load_candidates()
        self.assertTrue(3 <= len(data["candidates"]) <= 5)
        self.assertIn(font_pilot.RECOMMENDED, [item["id"] for item in data["candidates"]])
        for item in data["candidates"]:
            self.assertIn(item["license"], font_pilot.ALLOWED_LICENSES)
            self.assertIn(data["commit"], font_pilot.raw_url(data, item["path"]))

    def test_every_interface_font_has_its_candidates_in_a_known_order(self) -> None:
        items = {item["id"]: item for item in font_pilot.load_candidates()["interface_candidates"]}
        self.assertEqual(sorted(interface_roles.CHOICES), [27, 28, 171, 230, 301, 327, 371, 483])
        for art, (decide, order) in interface_roles.CHOICES.items():
            self.assertTrue(decide)
            self.assertTrue(2 <= len(order) <= 4, art)
            self.assertEqual({name for name, item in items.items() if str(art) in item["fonts"]}, set(order), art)

    def test_an_interface_candidate_with_a_disallowed_licence_is_refused(self) -> None:
        bad = json.loads((Path(font_pilot.HERE) / "candidates.json").read_text(encoding="utf-8"))
        bad["interface_candidates"][0]["license"] = "Freeware"
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "candidates.json"
            path.write_text(json.dumps(bad), encoding="utf-8")
            with self.assertRaises(font_pilot.PilotError):
                font_pilot.load_candidates(path)

    def test_a_disallowed_licence_or_a_loose_path_is_refused(self) -> None:
        good = json.loads((Path(font_pilot.HERE) / "candidates.json").read_text(encoding="utf-8"))
        for change in ({"license": "Personal-Use"}, {"path": "ofl/../x.ttf"}, {"sha256": "0"}, {"license_sha256": ""},
                       {"license_file": "ofl/../OFL.txt"}):
            bad = json.loads(json.dumps(good))
            bad["candidates"][0].update(change)
            with tempfile.TemporaryDirectory() as folder:
                path = Path(folder) / "candidates.json"
                path.write_text(json.dumps(bad), encoding="utf-8")
                with self.assertRaises(font_pilot.PilotError):
                    font_pilot.load_candidates(path)

    def test_composites_only_go_under_a_checkouts_local_folder(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            for refused in ("out", "local/out", "docs/local/out"):
                with self.assertRaises(font_pilot.PilotError):
                    font_pilot.local_out(str(Path(folder) / refused))
            (Path(folder) / ".git").mkdir()
            with self.assertRaises(font_pilot.PilotError):
                font_pilot.local_out(str(Path(folder) / "docs" / "local" / "out"))
            self.assertTrue(font_pilot.local_out(str(Path(folder) / "local" / "out")).is_dir())

    def test_bitmap_frames_are_chosen_by_cp1252_byte(self) -> None:
        self.assertEqual(font_pilot.BitmapFace.index("A"), 65 - 31)
        self.assertEqual(font_pilot.BitmapFace.index("’"), 0x92 - 31)
        self.assertEqual(font_pilot.BitmapFace.index("Ж"), -1)


class BarFace:
    """Every letter is a bar `wide` original pixels thick from `top` to `bottom`, on a line that starts at the given place."""

    def __init__(self, wide: float, top: float, bottom: float, cover: int = 255) -> None:
        self.wide, self.top, self.bottom, self.cover = wide, top, bottom, cover

    def width(self, text: str) -> float:
        return 6.0 * len(text)

    def draw(self, layer, text: str, x: float, top: float, k: float) -> None:
        for place in range(len(text)):
            left = (x + 6 * place) * k
            layer.paste(self.cover, (round(left), round((top + self.top) * k), round(left + self.wide * k), round((top + self.bottom) * k)))


class InterfaceMeasureTests(unittest.TestCase):
    def test_stroke_is_the_ink_across_a_stem_paleness_included(self) -> None:
        self.assertAlmostEqual(interface_roles.stroke(BarFace(2, 2, 12), 4), 2.0)
        self.assertAlmostEqual(interface_roles.stroke(BarFace(2, 2, 12, cover=102), 4), 0.8)

    def test_height_counts_soft_rows_and_ignores_faint_ones(self) -> None:
        self.assertEqual(interface_roles.height(BarFace(2, 2, 12, cover=102), "x"), 10.0)
        self.assertEqual(interface_roles.height(BarFace(2, 2, 12, cover=25), "x"), 0.0)

    def test_a_stronger_copy_multiplies_the_cover_and_caps_it(self) -> None:
        from types import SimpleNamespace
        from PIL import Image
        frame = SimpleNamespace(width=4, height=8, centre_x=5, red=bytes([255] * 32))
        art = SimpleNamespace(frames=[frame] * 226)
        plain, strong = (font_pilot.BitmapFace(art, {ord("I") - 31: Image.new("L", (16, 32), 120)}, strength) for strength in (1.0, 1.5))
        centre = [interface_roles.rendered(face, "I", 2.0).max() * 255 for face in (plain, strong)]
        self.assertAlmostEqual(centre[0], 120, delta=1)
        self.assertAlmostEqual(centre[1], 180, delta=1)
        inks = [metrics.edges(face.glyph("I")) for face in (plain, strong)]  # 120 is under the ink threshold of 128, 180 over it
        self.assertIsNone(inks[0])
        self.assertEqual(inks[1], (0.0, 4.0, float(-strong.baseline), 8.0 - strong.baseline))

    def test_the_haze_goes_before_the_gain_and_the_letter_stays(self) -> None:
        values = font_pilot.levels(16)
        self.assertEqual([values[value] for value in (0, 8, 16)], [0, 0, 0])
        self.assertEqual([values[value] for value in (48, 120, 255)], [48, 120, 255])
        self.assertEqual(values, sorted(values))


if __name__ == "__main__":
    unittest.main()
