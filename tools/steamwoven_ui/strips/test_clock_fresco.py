"""Tests of clock_fresco.py (ARC-UI-5921) on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.strips import clock_fresco as cf  # noqa: E402
from tools.steamwoven_ui.shared import fit  # noqa: E402


def circle(step: float = 0.0) -> np.ndarray:
    """A sky of 512 x 29 units that closes on itself, with grain; `step` makes the night lighter."""
    x = (np.arange((cf.DAY + cf.NIGHT) * cf.K) + 0.5) / cf.K
    light = 60 + 40 * np.cos(2 * np.pi * (x - 192) / 512) + step * (x > cf.DAY)
    grain = np.random.default_rng(3).normal(0, 3, (cf.HIGH * cf.K, len(x)))
    return (light + grain)[..., None] * np.array([1.0, 0.9, 0.8])


class JoinTests(unittest.TestCase):
    def parts(self, step: float = 0.0) -> dict[str, np.ndarray]:
        whole = circle(step)
        day = cf.masters(whole, [(np.zeros((290, 1280, 3)), np.zeros((290, 1280)))] * 7, np.zeros((102, 1380, 3)))
        return day

    def test_a_closed_picture_has_no_step_and_a_little_lighter_or_darker_night_fails_at_every_size(self):
        self.assertTrue(cf.check(self.parts())[1])
        for step in (4, -4):
            lines, good = cf.check(self.parts(step))
            self.assertFalse(good)
            self.assertEqual(len(lines), 3 * 8 * 2)
            self.assertTrue(all(line.endswith("STEP") for line in lines), step)

    def test_the_accepted_day_keeps_its_bytes_and_the_night_ground_is_one(self):
        whole = circle()
        accepted = np.random.default_rng(5).integers(0, 256, (102, 1380, 3)).astype(float)
        cover = np.zeros((290, 1280))
        cover[20:200, 550:760] = 1
        parts = cf.masters(whole, [(np.full((290, 1280, 3), 200.0), cover)] * 7, accepted)
        inner = slice(int(cf.EDGE * 1380 / 384) + 1, int((384 - cf.EDGE) * 1380 / 384))
        np.testing.assert_array_equal(parts["gauge.clk_timestrip"][:, inner, :3], accepted[:, inner])
        for n in range(2, 9):
            np.testing.assert_array_equal(parts[f"gauge.clk_moon{n}"][:, :180], parts["gauge.clk_moon1"][:, :180])
            np.testing.assert_array_equal(parts[f"gauge.clk_moon{n}"][:, 300:], parts["gauge.clk_moon1"][:, 300:])
        self.assertEqual({k: v.shape for k, v in parts.items()}, {"gauge.clk_timestrip": (102, 1380, 4), **{f"gauge.clk_moon{n}": (102, 462, 4) for n in range(1, 9)}})

    def test_pieces_cover_every_column_once(self):
        day, night = np.full((102, 1380, 4), 90, np.uint8), np.full((102, 462, 4), 90, np.uint8)
        for scale in cf.WINDOWS.values():
            row = cf.shown(day, night, scale)
            self.assertEqual(row.shape[1], round((2 * cf.DAY + cf.NIGHT) * scale))
            np.testing.assert_allclose(row, 90, atol=1e-3)


class PaintTests(unittest.TestCase):
    def test_the_change_runs_where_the_pictures_agree(self):
        left, right = np.full((40, 60, 3), 10.0), np.full((40, 60, 3), 200.0)
        right[:, 28:33] = 10.0
        out = cf.joined(left, right, 10, 50, 1.0)
        np.testing.assert_allclose(out[:, :26], 10)
        np.testing.assert_allclose(out[:, 35:], 200)

    def test_a_disc_is_laid_on_the_originals_moon(self):
        yy, xx = np.mgrid[:29, :128] + 0.5
        art = np.where(np.hypot(xx - 64.0, yy - 9.0) < 10, 180.0, 5.0)[..., None].repeat(3, -1)
        ys, xs = np.mgrid[:512, :384]
        cell = np.where(np.hypot(xs - 192, ys - 256) < 150, 160.0, 0.0)[..., None].repeat(3, -1)
        face, cover, place = cf.disc(cell, art, 65)
        self.assertAlmostEqual(place["middle"][0], 64.0, delta=0.3)
        self.assertAlmostEqual(place["middle"][1], 9.0, delta=0.3)
        self.assertAlmostEqual(place["scale"] * 150 / 14, 10, delta=0.3)
        self.assertAlmostEqual(face[90, 640, 0], 180, delta=6)
        self.assertEqual(cover[250, 100], 0)

    def test_a_crescent_ends_past_its_middle_and_the_right_one_mirrors(self):
        yy, xx = np.mgrid[:1024, :768]
        ring = (np.hypot(xx - 384, yy - 512) < 300) & (np.hypot(xx - 430, yy - 480) > 270)
        sheet = np.hstack([ring, ring[:, ::-1]])[..., None].repeat(3, -1) * 150.0
        left, right = cf.crescent(sheet, False), cf.crescent(sheet, True)
        self.assertLess(left[300:, 192 + 30:].max(), 1)          # the horn is cut off soon after the middle
        row = 256 + 4 * cf.MOON_K                                 # a row of the jaw stands on the original's edges
        lit = np.nonzero(left[row, :, 0] > 75)[0]
        self.assertAlmostEqual((lit[-1] - 192) / cf.MOON_K, -3.5, delta=0.3)
        np.testing.assert_allclose(right[:, ::-1], left, atol=1e-6)


    def test_a_hill_is_lifted_and_the_sky_above_stays(self):
        units = (np.arange(200 * cf.K) + 0.5) / cf.K - 40
        picture = np.zeros((cf.HIGH * cf.K, len(units), 3))
        picture[180:] = 100
        out = cf.outline(picture, units)
        top = lambda u: int(np.argmax(out[:, round((u + 40) * cf.K), 0] > 50))
        self.assertEqual(top(60), 180)
        self.assertLess(top(14), 171)
        self.assertGreater(top(112), 189)
        np.testing.assert_array_equal(out[:140], picture[:140])


class OwnerTests(unittest.TestCase):
    def test_the_manifest_names_the_one_writer_and_fit_refuses_the_parts(self):
        rows = {p["id"]: p for p in json.loads((Path(cf.__file__).parents[1] / "kit.json").read_text(encoding="utf-8"))["parts"]}
        self.assertEqual(len(fit.CLOCK_SKY), 9)
        with tempfile.TemporaryDirectory() as folder:
            for part in sorted(fit.CLOCK_SKY):
                self.assertEqual(rows[part]["provenance"], f"rule:clock_fresco:{part}")
                self.assertEqual(tuple(rows[part]["size"]), cf.DAY_SIZE if part.endswith("strip") else cf.NIGHT_SIZE)
                with contextlib.redirect_stderr(io.StringIO()) as err, contextlib.redirect_stdout(io.StringIO()):
                    code = fit.main(["fit", part, "--source", str(Path(folder) / "none.png"), "--size", "10x10", "--local-root", folder, "--replace"])
                self.assertNotEqual(code, 0)
                self.assertIn("clock_fresco.py alone", err.getvalue())

    def test_a_changed_input_is_refused(self):
        with tempfile.TemporaryDirectory() as folder, self.assertRaises(cf.FrescoError):
            path = Path(folder) / cf.INPUTS["night"][0]
            path.parent.mkdir(parents=True)
            path.write_bytes(b"other")
            cf.loaded(Path(folder), "night")


if __name__ == "__main__":
    unittest.main()
