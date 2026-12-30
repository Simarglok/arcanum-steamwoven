"""Tests of top_strip_parts.py (ARC-UI-5835) on synthetic art; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.shared import fit  # noqa: E402
from tools.steamwoven_ui.strips import top_strip_build, top_strip_parts as tp  # noqa: E402


def face(symbol: tuple[int, int, int, int]) -> np.ndarray:
    """A synthetic olive face with a block of orange paint."""
    out = np.full((34, 34, 3), (46.0, 45.0, 19.0))
    x0, y0, x1, y1 = symbol
    out[y0:y1, x0:x1] = (140, 80, 13)
    return out


class SymbolTests(unittest.TestCase):
    def setUp(self) -> None:
        self.regions = tp.button_regions(tp.paint_share(face((10, 10, 20, 22)), False), False)
        self.unit = tp.FACE * tp.SS / tp.CELLS

    def at(self, name: str, x: float, y: float) -> bool:
        return bool(self.regions[name][round(y * self.unit), round(x * self.unit)])

    def test_the_paint_lies_where_the_original_has_it(self) -> None:
        ys, xs = np.nonzero(self.regions["paint"])
        self.assertAlmostEqual(xs.mean() / self.unit, 15.0, delta=0.05)
        self.assertAlmostEqual(ys.mean() / self.unit, 16.0, delta=0.05)
        self.assertAlmostEqual(self.regions["paint"].mean() * tp.CELLS ** 2, 120 * 1.15, delta=6)

    def test_the_symbol_is_pressed_in(self) -> None:
        """Light from the upper left: a hollow is dark at its upper left edge and light at its lower right one."""
        self.assertTrue(self.at("edge_dark", 9.4, 16) and self.at("edge_dark", 15, 9.4))
        self.assertTrue(self.at("edge_light", 20.6, 16) and self.at("edge_light", 15, 22.6))

    def test_a_square_hole_keeps_its_corners_and_its_light(self) -> None:
        """ARC-UI-3138: a hole of two pixels each way is part of the shape; lit from the upper left its upper edge is light and its lower one dark."""
        art = face((8, 8, 24, 24))
        art[14:16, 14:16] = (46, 45, 19)
        self.regions = tp.button_regions(tp.paint_share(art, False), False, ((14, 14, 16, 16),))
        for x, y in ((14.1, 14.1), (15.9, 14.1), (14.1, 15.9), (15.9, 15.9)):
            self.assertFalse(self.at("paint", x, y), "a corner of the hole")
        for x, y in ((13.8, 13.8), (16.2, 16.2), (13.8, 15), (15, 16.2)):
            self.assertTrue(self.at("paint", x, y), "the paint round the hole")
        self.assertTrue(self.at("edge_light", 14.3, 14.3) and self.at("edge_dark", 15.7, 15.7))

    def test_the_regions_part_the_whole_face(self) -> None:
        self.assertTrue(np.array_equal(sum(m.astype(int) for m in self.regions.values()), np.ones_like(self.regions["paint"], int)))

    def test_the_plate_stands_out(self) -> None:
        for step in ("outer", "inner"):
            y, x = np.nonzero(self.regions[f"{step}_light"])
            v, u = np.nonzero(self.regions[f"{step}_dark"])
            self.assertLess(x.mean() + y.mean(), u.mean() + v.mean())

    def test_a_layer_turns_its_base_into_the_picture(self) -> None:
        base = np.random.default_rng(1).uniform(20, 200, (40, 40, 3))
        picture = base.copy()
        picture[10:20, 10:20] = (200, 30, 20)
        layer = tp.over(picture, base)
        share = layer[..., 3:] / 255
        self.assertLess(np.abs(layer[..., :3] * share + base * (1 - share) - picture).max(), 0.01)
        self.assertEqual(0, layer[0, 0, 3])


class FrameTests(unittest.TestCase):
    def setUp(self) -> None:
        self.strip = np.zeros((41, 800, 4))
        self.strip[..., 3] = 255
        for x, y in tp.SLOTS:
            self.strip[y, x:x + 36, :3] = (220, 170, 70)
            self.strip[y:y + 36, x, :3] = (220, 170, 70)
            self.strip[y + 35, x + 1:x + 36, :3] = (60, 35, 16)
            self.strip[y + 1:y + 36, x + 35, :3] = (60, 35, 16)
        self.plate = np.full((150, 948, 4), 255.0)
        self.plate[..., :3] = np.random.default_rng(5).integers(20, 60, (150, 948, 3))

    def test_the_frames_stand_at_the_places_of_the_original(self) -> None:
        cover = tp.slot_frames(self.strip, (948, 150))[..., 3] / 255
        for x, y in tp.SLOTS:
            part = cover[:, round((x - 0.6) * tp.K):round((x + 36.6) * tp.K)]
            columns = np.nonzero(part[60] > 0.5)[0] + round((x - 0.6) * tp.K)
            self.assertAlmostEqual((columns[0] + columns[-1] + 1) / 2 / tp.K, x + 18, delta=0.15)

    def test_the_frames_are_light_above_and_left_and_dark_below_and_right(self) -> None:
        light = tp.slot_frames(self.strip, (948, 150))[..., :3] @ tp.LUMA
        x, y = tp.SLOTS[1]
        middle = lambda u, v: light[round(v * tp.K), round(u * tp.K)]
        self.assertGreater(min(middle(x + 0.5, y + 18), middle(x + 18, y + 0.5)), 3 * max(middle(x + 35.4, y + 18), middle(x + 18, y + 35.4)))

    def test_the_plate_changes_only_under_the_frames_and_only_once(self) -> None:
        once = tp.framed_plate(self.plate, self.strip)
        touched = tp.slot_frames(self.strip, (948, 150))[..., 3] > 0
        self.assertTrue(np.array_equal(once[~touched], self.plate[~touched]))
        self.assertTrue(np.array_equal(tp.framed_plate(once, self.strip), once))


class HardwareTests(unittest.TestCase):
    def test_the_rivet_is_lit_from_the_upper_left(self) -> None:
        dome = tp.rivet()
        light = dome[..., :3] @ tp.LUMA
        y, x = np.unravel_index(np.argmax(light * (dome[..., 3] > 250)), light.shape)
        self.assertLess(x, 15)
        self.assertLess(y, 14)
        self.assertGreater(light[y, x], 180)

    def test_each_rivet_is_as_light_as_the_originals_at_its_place(self) -> None:
        yy, xx = (np.mgrid[0:30, 0:30] + 0.5) / tp.K
        dome = np.hypot(xx - 15 / tp.K, yy - 12.77 / tp.K) < 2.95                 # the middle SteamwovenKitComposer.TopRivetX, TopRivetY lays on the original's
        # Mean RGB of the original's pixels within 2.95 units of each rivet's middle, frame 0 of arts 185 and 336:
        # left end above and below, right end above and below (ARC-UI-5885).
        for part, mean in (("_left", (79, 56.5, 34)), ("_shade", (53.5, 36.5, 20.5)), ("_right", (85.5, 63.5, 37.5)), ("", (108.5, 85.5, 54.5))):
            picture = tp.rivet(tp.RIVETS["hardware.hud_top_rivet" + part])
            light = picture[..., :3] @ tp.LUMA
            self.assertAlmostEqual(light[dome].mean() / (np.array(mean) @ tp.LUMA), 1, delta=0.15, msg=part)
            body = picture[..., 3] > 253
            self.assertTrue(np.allclose((xx[body].mean() * tp.K, yy[body].mean() * tp.K), (15, 12.77), atol=0.3), part)
            if part == "_shade":
                self.assertLess(light.max(), 150, "no glint in the shade")

    def test_the_hourglass_is_round_without_a_dark_line_at_its_place(self) -> None:
        picture = np.zeros((152, 112, 3))                                        # the drawing's dark surround
        yy, xx = (np.mgrid[0:152, 0:112] + 0.5) / 4
        rows, half = np.array(tp.GLASS_HALF).T
        picture[np.abs(xx + tp.GLASS_FROM - tp.GLASS_MIDDLE) < np.interp(yy, rows, half) - 0.4] = (90, 90, 90)
        strip = np.zeros((41, 800, 4))
        strip[..., :3] = (120, 85, 50)
        out = tp.hourglass(strip, picture)
        solid = out[..., 3] > 250
        columns, down = np.flatnonzero(solid.any(0)), np.flatnonzero(solid.any(1))
        x, y = tp.AT["hud_top_hourglass"][:2]
        for cells, at, ends in ((columns, x, tp.GLASS_BOX[::2]), (down, y, tp.GLASS_BOX[1::2])):
            self.assertAlmostEqual((cells[0] + cells[-1] + 1) / 2 + at, sum(ends) / 2 * tp.K, delta=1.0)
        light = out[..., :3] @ tp.LUMA
        for units in (10, 27):                                                   # both bulbs end in the glass's own light rim
            row = round(units * tp.K)
            self.assertGreater(light[row, np.flatnonzero(solid[row])[0]], 60)
        width = lambda units: solid[round(units * tp.K)].sum()
        self.assertGreater(width(9.5), width(13.5))                              # round: widest in the middle of a bulb
        self.assertGreater(width(13.5), 2 * width(19))
        self.assertGreater(light[down[0] + 1, 39], light[down[0] + 7, 39])       # a cap is light above


class CommandTests(unittest.TestCase):
    PARTS = {"glyph.char_but": np.full((4, 4, 4), 200.0), "plate.char_but": np.full((4, 4, 4), 90.0)}

    def run_main(self, folder: str, *more: str) -> tuple[int, str]:
        with mock.patch.object(tp, "build", return_value=self.PARTS), contextlib.redirect_stderr(io.StringIO()) as err, contextlib.redirect_stdout(io.StringIO()):
            return tp.main(["--local-root", folder, *more]), err.getvalue()

    def test_the_kits_own_folder_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "masters").mkdir()
            for more in (("--out", f"{folder}/masters"), ("--out", f"{folder}/x/../masters"), ("--out", f"{folder}/own", "--masters", f"{folder}/own")):
                code, said = self.run_main(folder, *more)
                self.assertEqual(2, code)
                self.assertIn("the kit's own folder", said)
            self.assertEqual([], list((Path(folder) / "masters").iterdir()))

    def test_only_writes_the_named_parts_and_refuses_a_wrong_name(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            out = Path(folder) / "out"
            self.assertEqual(2, self.run_main(folder, "--out", str(out), "--only", "glyph.typo")[0])
            self.assertFalse(out.exists())
            self.assertEqual(0, self.run_main(folder, "--out", str(out), "--only", "glyph")[0])
            self.assertEqual({"glyph.char_but.png", "top_strip_parts.json"}, {p.name for p in out.iterdir()})

    def test_missing_sources_are_a_message_not_a_trace(self) -> None:
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(2, tp.main(["--local-root", folder, "--out", f"{folder}/out"]))


class ManifestTests(unittest.TestCase):
    def test_the_manifest_names_this_rule_for_every_part_it_writes(self) -> None:
        rows = json.loads((Path(__file__).parents[1] / "kit.json").read_text(encoding="utf-8"))["parts"]
        named = {p["id"] for p in rows if str(p.get("provenance")).startswith("rule:top_strip_parts:")}
        self.assertEqual(42, len(named))
        self.assertEqual(set(fit.TOP_STRIP_SMALL), named)

    def test_the_bed_is_the_strip_builders(self) -> None:
        self.assertEqual(tuple(top_strip_build.BUTTONS_DARK), tuple(map(float, tp.BED)))

    def test_the_pictures_read_are_pinned_and_never_the_masters(self) -> None:
        self.assertFalse(tp.HOURGLASS.startswith("masters/"))
        self.assertEqual(64, len(tp.GLASS_SHA))


if __name__ == "__main__":
    unittest.main()
