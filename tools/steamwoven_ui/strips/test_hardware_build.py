"""ARC-UI-2481: tests of the hardware batch helpers (grid rounding, shapes, the erase fill, the part table and its sync with the runtime table) on synthetic pixels only (no original art)."""
from __future__ import annotations

import argparse
import contextlib
import io
import json
import re
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.steamwoven_ui.shared import fit, pngio
from tools.steamwoven_ui.strips import hardware_build as hb

ROOT = Path(__file__).resolve().parents[3]
COMPOSER = ROOT / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs"


def flat(w: int, h: int, rgba: tuple[int, int, int, int]) -> pngio.Image:
    return pngio.Image(w, h, bytearray(bytes(rgba) * (w * h)))


class TopStripOwnerTests(unittest.TestCase):
    """ARC-UI-3189: the top strip's masters have one writer, top_strip_build.py."""

    def test_fit_refuses_every_top_strip_part(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            for part in sorted(fit.TOP_STRIP_PARTS):
                with contextlib.redirect_stderr(io.StringIO()) as err, contextlib.redirect_stdout(io.StringIO()):
                    code = fit.main(["fit", part, "--source", str(Path(folder) / "none.png"), "--size", "10x10", "--local-root", folder, "--replace"])
                self.assertNotEqual(0, code, part)
                self.assertIn("top_strip_build.py alone", err.getvalue(), part)

    def test_fit_refuses_every_small_part_of_the_strip(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            for part in sorted(fit.TOP_STRIP_SMALL):
                with contextlib.redirect_stderr(io.StringIO()) as err, contextlib.redirect_stdout(io.StringIO()):
                    code = fit.main(["fit", part, "--source", str(Path(folder) / "none.png"), "--size", "10x10", "--local-root", folder, "--replace"])
                self.assertNotEqual(0, code, part)
                self.assertIn("top_strip_parts.py alone", err.getvalue(), part)

    def test_fit_refuses_every_bottom_strip_part_that_has_one_writer(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            for part, tool in fit.BOTTOM_STRIP_PARTS.items():
                with contextlib.redirect_stderr(io.StringIO()) as err, contextlib.redirect_stdout(io.StringIO()):
                    code = fit.main(["fit", part, "--source", str(Path(folder) / "none.png"), "--size", "10x10", "--local-root", folder, "--replace"])
                self.assertNotEqual(0, code, part)
                self.assertIn(f"{tool}.py alone", err.getvalue(), part)

    def test_fit_refuses_the_other_parts_with_one_writer_and_the_manifest_names_it(self) -> None:
        rows = {p["id"]: p["provenance"] for p in json.loads(fit.MANIFEST.read_text(encoding="utf-8"))["parts"]}
        listed = {part: tool for part, tool in fit.OWN_WRITERS.items() if part in rows}
        self.assertEqual({part: f"rule:{tool}:{part}" for part, tool in listed.items()}, {part: rows[part] for part in listed})
        for tool in set(fit.OWN_WRITERS.values()):                       # and every part the manifest gives to such a tool is in the table
            self.assertEqual({i for i, p in rows.items() if (p or "").startswith(f"rule:{tool}:")}, {i for i, t in listed.items() if t == tool}, tool)
        school = {i: "school_draw" for i, p in rows.items() if (p or "").startswith("rule:school_draw:")}      # ARC-UI-4224: known by their provenance
        self.assertEqual(len(school), 84)
        with tempfile.TemporaryDirectory() as folder:
            for part, tool in (listed | school).items():
                with contextlib.redirect_stderr(io.StringIO()) as err, contextlib.redirect_stdout(io.StringIO()):
                    code = fit.main(["fit", part, "--source", str(Path(folder) / "none.png"), "--size", "10x10", "--local-root", folder, "--replace"])
                self.assertNotEqual(0, code, part)
                self.assertIn(f"{tool}.py alone", err.getvalue(), part)

    def test_the_fit_command_passes_the_iron_ends_by(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            work = Path(folder) / "work" / "B-HARDWARE"
            work.mkdir(parents=True)
            ends = {f"hardware.hud_plate_{side}": {"size": [948, 150]} for side in ("left", "right")}
            ends |= {part: {"size": [30, 30]} for part in fit.TOP_STRIP_SMALL if part.startswith("hardware.")}
            (work / "placements.json").write_text(json.dumps(ends), encoding="utf-8")
            with mock.patch.object(hb.subprocess, "run") as run, contextlib.redirect_stdout(io.StringIO()) as out:
                self.assertEqual(0, hb.cmd_fit(argparse.Namespace(local_root=Path(folder), only=None)))
            run.assert_not_called()
            self.assertEqual(10, out.getvalue().count("passed by"))


class HardwareBuildTests(unittest.TestCase):
    def test_self_test(self):
        self.assertEqual(hb.self_test(), 0)

    def test_grid_rounding(self):
        self.assertEqual(hb.ceil_grid(1), 6)
        self.assertEqual(hb.ceil_grid(6), 6)
        self.assertEqual(hb.ceil_grid(7.2), 12)
        self.assertEqual(hb.round_grid(8.9), 6)
        self.assertEqual(hb.round_grid(9), 12)

    def test_bbox_and_shift_follow_every_shape_kind_and_skip_holes(self):
        shapes = [("rect", 10, 20, 50, 60), ("ellipse", 100, 100, 10, 20), ("poly", 5, 70, 15, 90, 0, 80), ("-rect", 0, 0, 500, 500)]
        self.assertEqual(hb.bbox_of(shapes), (0, 20, 110, 120))
        self.assertEqual(hb.shift(("rect", 10, 20, 50, 60), 10, 20), ("rect", 0, 0, 40, 40))
        self.assertEqual(hb.shift(("ellipse", 100, 100, 10, 20), 10, 20), ("ellipse", 90, 80, 10, 20))

    def test_an_unknown_shape_is_refused(self):
        with self.assertRaises(hb.HardwareError):
            hb.shape_args([("star", 1, 2, 3)])

    def test_the_erase_fill_mirrors_wood_from_beside_the_run_and_leaves_the_rest(self):
        image = flat(12, 1, (100, 90, 80, 255))
        for x in range(0, 4):
            image.data[x * 4:x * 4 + 3] = bytes((10 * (x + 1), 0, 0))     # wood grain left of the run: 10, 20, 30, 40
        erase = flat(12, 1, (0, 0, 0, 255))
        for x in (4, 5):
            erase.data[x * 4] = 255
        wood = flat(12, 1, (255, 255, 255, 255))   # a wood mask: white = wood
        filled = hb.mirror_fill(image, erase, wood)
        self.assertEqual(filled, 2)
        self.assertEqual(image.pixel(4, 0)[0], 40)      # the first erased pixel is the wood pixel just left of the run
        self.assertEqual(image.pixel(5, 0)[0], 30)
        self.assertEqual(image.pixel(6, 0), (100, 90, 80, 255))

    def test_brass_match_brings_the_coloured_pixels_to_the_target_and_leaves_grey_and_clear_pixels(self):
        import tempfile
        image = flat(200, 1, (200, 150, 40, 255))   # a saturated brass
        for x in range(0, 10):
            image.data[x * 4:x * 4 + 4] = bytes((90, 90, 90, 255))   # grey steel
        for x in range(10, 20):
            image.data[x * 4:x * 4 + 4] = bytes((0, 0, 0, 0))   # clear
        for x in range(20, 100):
            image.data[x * 4:x * 4 + 4] = bytes((170, 130, 60, 255))   # a second, duller brass
        image.data[100 * 4:100 * 4 + 4] = bytes((200, 150, 40, 128))   # a fringe pixel: not counted, still shifted
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "brass.png"
            pngio.write(path, image)
            report = hb.brass_match(path, (50.0, 30.0, 78.0))
            out = pngio.read(path)
            again = hb.brass_match(path, (50.0, 30.0, 78.0))
        self.assertAlmostEqual(report["after"][0], 50.0, delta=2.5)
        self.assertAlmostEqual(report["after"][1], 30.0, delta=2.5)
        self.assertAlmostEqual(report["after"][2], 78.0, delta=2.0)
        self.assertEqual(out.pixel(0, 0)[:3], (90, 90, 90))   # steel unchanged
        self.assertEqual(out.pixel(15, 0)[3], 0)               # clear stays clear
        self.assertNotEqual(out.pixel(100, 0)[:3], (200, 150, 40))   # the fringe follows the body
        self.assertEqual(out.pixel(100, 0)[3], 128)
        self.assertAlmostEqual(again["after"][1], report["after"][1], delta=0.6)   # a second pass changes nothing noticeable

    def test_brass_match_takes_the_short_way_round_the_hue_circle_and_refuses_a_part_without_brass(self):
        import tempfile
        image = flat(100, 1, (60, 150, 90, 255))   # a green: its hue is far from the target's
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "green.png"
            pngio.write(path, image)
            report = hb.brass_match(path, (50.0, 30.0, -170.0))
            grey = flat(100, 1, (90, 90, 90, 255))
            pngio.write(path, grey)
            self.assertEqual(hb.brass_match(path, (50.0, 30.0, 78.0)), {})   # no coloured pixels: nothing to match, nothing divided by zero
        self.assertAlmostEqual(report["after"][2], -170.0, delta=3.0)

    def test_every_part_stands_on_the_grid_in_its_strip_and_the_draw_order_is_the_table_s(self):
        self.assertEqual(sorted(hb.HARDWARE_ORDER), sorted(hb.PARTS))
        for part_id, part in hb.PARTS.items():
            self.assertIn(part["strip"], hb.STRIPS, part_id)
            self.assertTrue(part["instances"], part_id)
            for strip, *_ in part["instances"]:
                self.assertIn(strip, hb.STRIPS, part_id)
        self.assertEqual(hb.layers_of("board.inttop")[0], "hardware.hud_plate_left")
        self.assertEqual(set().union(*(hb.layers_of(strip) for strip in hb.STRIPS)), set(hb.PARTS))
        # ARC-UI-3260: the two HUD strips and the two menu strips are made of their own parts, except the rivet the top strips share
        shared = set(hb.layers_of("board.inttop")) & set(hb.layers_of("board.charcreatetopbar"))
        self.assertEqual(shared, {"hardware.hud_top_rivet"})
        self.assertFalse(set(hb.layers_of("board.inttop")) & set(hb.layers_of("board.intbotom")))
        self.assertFalse(set(hb.layers_of("board.charcreatetopbar")) & set(hb.layers_of("board.charcreatebottombar")))
        self.assertEqual(hb.layers_of("board.charcreatetopbar"), ["hardware.menu_plate_left", "hardware.menu_plate_right", "hardware.hud_top_rivet"])   # the rivets stand over the plates
        self.assertEqual(hb.layers_of("board.charcreatebottombar"), ["hardware.menu_window", "hardware.menu_ring"])

    def test_the_manifest_holds_the_hardware_parts_and_the_strips_list_them_as_layers(self):
        kit = json.loads((ROOT / "tools" / "steamwoven_ui" / "kit.json").read_text(encoding="utf-8"))
        parts = {row["id"]: row for row in kit["parts"]}
        for part_id in hb.PARTS:
            self.assertEqual(parts[part_id]["kind"], "hardware", part_id)
            self.assertEqual(parts[part_id]["status"], "master", part_id)
        for strip in hb.STRIPS:
            layers = parts[strip].get("layers", [])
            rivets = list(fit.TOP_RIVETS) if "top" in strip else []          # ARC-UI-5885: made by top_strip_parts.py alone
            self.assertEqual([layer for layer in layers if layer.startswith("hardware.")], hb.layers_of(strip) + rivets, strip)
            for part_id in hb.layers_of(strip):
                self.assertIn(part_id, layers, strip)

    def test_the_runtime_table_lays_each_part_as_often_as_the_batch_stands_it_and_in_the_same_order(self):
        text = COMPOSER.read_text(encoding="utf-8")
        for marker, strip in (("[AreaBarStrip.Top]", "board.inttop"), ("[AreaBarStrip.Bottom]", "board.intbotom"), ("MenuTopLayers { get; } =", "board.charcreatetopbar"), ("MenuBottomLayers { get; } =", "board.charcreatebottombar")):
            start = text.index(marker)
            block = text[start:text.index("];" if "Layers {" in marker else "]),", start)]
            laid = re.findall(r'new\("(hardware\.[a-z_]+)", (\d+), (\d+)(?:, (?:\(-?[0-9.]+, -?[0-9.]+\)|HotkeySlot\([0-9]\)|Menu[A-Za-z]+))*\)', block)
            # ARC-UI-5885: the rivets are `TopRivets` on both top strips, each on the original's middle between the grid's steps; the empty slot layer is not laid.
            apart = {"hardware.hud_top_rivet", "hardware.hud_top_slot"}
            self.assertEqual(".. TopRivets" in block, "top" in strip, strip)
            expected = [part for part in hb.layers_of(strip) if part not in apart for instance in hb.PARTS[part]["instances"] if instance[0] == strip]
            self.assertEqual([part for part, _, _ in laid], expected, strip)
            for _, x, y in laid:
                self.assertEqual((int(x) % hb.GRID, int(y) % hb.GRID), (0, 0), strip)


if __name__ == "__main__":
    unittest.main()
