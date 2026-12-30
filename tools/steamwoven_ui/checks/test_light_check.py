"""ARC-UI-5838: tests of light_check.py on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import json
import math
import re
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

from tools.steamwoven_ui.inventory import follower_plate
from tools.steamwoven_ui.strips import hud_ring_build, strip_details
from tools.steamwoven_ui.checks import light_check as lc


def button(size: int, light: float | None, scale: float = 1.0, shadow: float | None = None, glint: float = 90.0) -> np.ndarray:
    """A round button of 24 units in a square of `size` units: its rim lit from `light` degrees (None: evenly), its soft shadow towards `shadow`."""
    n = round(size * scale)
    yy, xx = (np.mgrid[:n, :n] + 0.5) / scale - size / 2
    far, turn = np.hypot(xx, yy), np.arctan2(yy, xx)
    luma = np.where(far > 9, 120 + (0 if light is None else glint * np.cos(turn - np.radians(light))), 60.0)
    alpha = (far < 12) * 255.0
    if shadow is not None:
        dx, dy = 3 * np.cos(np.radians(shadow)), 3 * np.sin(np.radians(shadow))
        under = (np.hypot(xx - dx, yy - dy) < 12) & (far >= 12)
        alpha, luma = np.where(under, 130.0, alpha), np.where(under, 0.0, luma)
    return np.dstack([luma] * 3 + [alpha]).clip(0, 255).astype(np.uint8)


class MeasureTests(unittest.TestCase):
    def test_the_light_edge_is_found_at_every_angle_and_an_even_rim_has_none(self) -> None:
        for angle in (0, 45, 135, 225, 300):
            view = button(30, angle).astype(float)
            found = lc.edge_light(view[..., 0], view[..., 3] / 255)
            self.assertLess(lc.turn_between(found.angle, angle), 4)
            self.assertGreater(found.strength, 0.3)
        view = button(30, None).astype(float)
        self.assertLess(lc.edge_light(view[..., 0], view[..., 3] / 255).strength, 0.02)

    def test_a_wide_bar_lit_evenly_has_no_direction(self) -> None:
        cover = np.zeros((40, 200))
        cover[10:30, 10:190] = 1
        self.assertLess(lc.edge_light(np.full(cover.shape, 100.0), cover).strength, 0.01)

    def test_the_shadow_of_the_kit_and_of_the_ground_head_the_same_way(self) -> None:
        view = button(36, 225, shadow=45).astype(float)
        body = ((view[..., 3] > 200) * 1.0)
        self.assertLess(lc.turn_between(lc.kit_shadow(view, body).angle, 45), 6)
        ground = np.where(body > 0, 0, 100 * (1 - (view[..., 3] == 130) * 0.5))
        self.assertLess(lc.turn_between(lc.ground_shadow(ground, body).angle, 45), 6)

    def test_agreement_is_one_for_the_same_and_minus_one_for_the_turned_light(self) -> None:
        rng = np.random.default_rng(1)
        art = rng.uniform(0, 255, (60, 60))
        whole = np.ones(art.shape)
        self.assertAlmostEqual(lc.agreement(art, art, whole), 1, places=6)
        self.assertAlmostEqual(lc.agreement(255 - art, art, whole), -1, places=6)

    def test_the_shadow_beside_a_button_of_a_capture(self) -> None:
        luma = np.full((100, 100), 80.0)
        yy, xx = np.mgrid[:100, :100] + 0.5
        luma[np.hypot(xx - 53, yy - 53) < 20] = 40
        luma[np.hypot(xx - 50, yy - 50) < 20] = 200
        found = lc.beside(luma, (50, 50), 20)
        self.assertLess(found[0], 0.6)
        self.assertAlmostEqual(found[3], 1, places=2)
        self.assertLess(lc.turn_between(lc.shadow_heads(luma, (50, 50), 20).angle, 45), 5)


class CheckTests(unittest.TestCase):
    def run_on(self, kit: dict[str, np.ndarray], arts: dict[str, np.ndarray], kind: str = "plate", known: dict[str, tuple[frozenset[str], str]] | None = None, more: list[dict[str, np.ndarray]] | None = None) -> tuple[int, str]:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for number, art in arts.items():
                (root / "census/frames" / f"{number}-A").mkdir(parents=True)
                Image.fromarray(art, "RGBA").save(root / "census/frames" / f"{number}-A/f0.png")
            folders = []
            for i, pictures in enumerate([kit, *(more or [])]):
                folder = root / f"m{i}"
                folder.mkdir()
                folders += ["--masters", str(folder)]
                for ident, picture in pictures.items():
                    Image.fromarray(picture, "RGBA").save(folder / f"{ident}.png")
            manifest = root / "kit.json"
            manifest.write_text(json.dumps({"parts": [{"id": ident, "kind": kind, "used_by": ["H02"], "source_arts": ["1"]} for ident in kit]}))
            with mock.patch.object(lc, "MANIFEST", manifest), mock.patch.object(lc, "KNOWN", known or {}), contextlib.redirect_stdout(io.StringIO()) as out:
                code = lc.main(["check", "--local-root", str(root), *folders])
            return code, out.getvalue()

    def test_a_part_lit_as_the_original_passes_and_one_lit_from_the_other_side_fails(self) -> None:
        art = {"1": button(30, 225)}
        code, text = self.run_on({"plate.a": button(30, 225, 3.6)}, art)
        self.assertEqual((code, text.splitlines()[-1].split(";")[0]), (0, "LIGHT PASS: 1 pass, 0 fail, 0 known, 0 not judged"))
        code, text = self.run_on({"plate.a": button(30, 45, 3.6)}, art)
        self.assertEqual(code, 1)
        self.assertIn("== bottom strip", text)
        self.assertRegex(text, r"light edge turned by 1[78]\d degrees")

    def test_a_part_painted_into_a_strip_is_compared_at_its_place(self) -> None:
        """ARC-DEV-5985: at a wrong place the measured band lies on the light plate beside the ring, and a rightly lit part fails."""
        art = np.full((60, 90, 4), 255, np.uint8)
        art[..., :3] = 60
        art[:, :22, :3] = 250                               # the plate's light edge
        ring = button(30, 225, glint=40)
        art[10:40, 25:55][ring[..., 3] > 0] = ring[ring[..., 3] > 0]
        def code(place: tuple[str, float, float], light: float) -> int:
            with mock.patch.dict(lc.PLACES, {"plate.a": place}):
                return self.run_on({"plate.a": button(30, light, 3.6, glint=40)}, {"1": art})[0]
        self.assertEqual(code(("1", 25, 10), 225), 0)
        self.assertEqual(code(("1", 25, 10), 45), 1)
        self.assertEqual(code(("1", 13, 10), 225), 1)

    def test_a_part_lightened_for_the_viewers_shadow_is_read_under_it(self) -> None:
        size = button(30, 225, 3.6).shape[:2]
        yy, xx = np.mgrid[:size[0], :size[1]] / size[0]
        shade = np.clip((xx + yy) / 2, 0, 0.6)
        light = np.clip(button(30, 225, 3.6).astype(float), 0, 255)
        dimmed = light.copy()
        dimmed[..., :3] *= (1 - shade)[..., None]                  # what the original's art shows
        small = np.asarray(Image.fromarray(np.rint(dimmed).astype(np.uint8), "RGBA").resize(button(30, 225).shape[1::-1], Image.BOX))
        kit = Image.fromarray(np.rint(light).astype(np.uint8), "RGBA")
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "census/frames/1-A").mkdir(parents=True)
            Image.fromarray(small, "RGBA").save(root / "census/frames/1-A/f0.png")
            (root / "m").mkdir()
            kit.save(root / "m/plate.a.png")
            (root / "kit.json").write_text(json.dumps({"parts": [{"id": "plate.a", "kind": "plate", "used_by": ["H02"], "source_arts": ["1"]}]}))

            def edges() -> tuple[lc.Light, lc.Light]:
                return lc.Kit(root, [root / "m"]).measure("plate.a").edge
            with mock.patch.object(lc, "MANIFEST", root / "kit.json"):
                bare, original = edges()
                self.assertGreater(abs(bare.strength - original.strength), 0.05)
                with mock.patch.object(lc, "SHADED", {"plate.a": lambda: shade}):
                    seen, original = edges()
                    self.assertAlmostEqual(seen.strength, original.strength, delta=0.02)
                    self.assertLess(lc.turn_between(seen.angle, original.angle), 3)
                with mock.patch.object(lc, "SHADED", {"plate.a": lambda: shade[1:]}), self.assertRaises(ValueError):
                    edges()

    def test_a_dome_and_the_brass_beside_it_are_judged_each_by_itself(self) -> None:
        """ARC-UI-6371: round the whole circle a dome lit from the upper left and a crescent lit from the lower right cancel, and the direction of the rest is no light."""
        def face(k: float, dome: float, brass: float) -> np.ndarray:
            side = round(23 * k)
            yy, xx = (np.mgrid[:side, :side] + 0.5) / k
            def lit(cx: float, cy: float, towards: float) -> np.ndarray:
                angle, turn = np.radians(towards), np.arctan2(yy - cy, xx - cx)
                return 60 + 50 * np.cos(turn - angle)
            inside = np.hypot(xx - 10.5, yy - 10.5) < 9.6
            picture = np.zeros((side, side, 4), np.uint8)
            picture[..., :3] = np.where(inside, lit(10.5, 10.5, dome), lit(11.5, 11.5, brass)).clip(0, 255)[..., None]
            picture[..., 3] = 255 * (np.hypot(xx - 11.5, yy - 11.5) < 11.3)
            return picture
        with mock.patch.object(lc, "DOMES", {"plate.a": (10.5, 10.5, 9.6)}):
            art = {"1": face(1, 225, 45)}
            self.assertEqual(self.run_on({"plate.a": face(3.6, 225, 45)}, art)[0], 0)
            self.assertIn("light edge turned", self.run_on({"plate.a": face(3.6, 45, 45)}, art)[1])
            self.assertIn("the brass beside the dome", self.run_on({"plate.a": face(3.6, 225, 225)}, art)[1])

    def test_an_evenly_lit_part_is_flat(self) -> None:
        self.assertIn("flat: no light edge", self.run_on({"plate.a": button(30, None, 3.6)}, {"1": button(30, 225)})[1])

    def test_an_edge_without_the_originals_glint_fails(self) -> None:
        self.assertIn("no glint at the upper left", self.run_on({"plate.a": button(30, 225, 3.6, glint=20)}, {"1": button(30, 225, glint=40) + np.uint8([90, 90, 90, 0]) * (button(30, 225)[..., :1] > 0)})[1])

    def test_a_sunk_part_follows_its_original_and_a_wrong_shadow_fails(self) -> None:
        art = {"1": button(36, 45)}
        self.assertEqual(self.run_on({"plate.a": button(36, 45, 3.6)}, art)[0], 0)
        self.assertIn("shadow not to the lower right", self.run_on({"plate.a": button(36, 45, 3.6, shadow=200)}, art)[1])
        self.assertEqual(self.run_on({"plate.a": button(36, 45, 3.6, shadow=45)}, art)[0], 0)

    def test_a_known_part_does_not_fail_and_a_candidate_goes_over_the_kit(self) -> None:
        art, wrong, right = {"1": button(30, 225)}, {"plate.a": button(30, 45, 3.6)}, {"plate.a": button(30, 225, 3.6)}
        self.assertIn("1 known", self.run_on(wrong, art, known={"plate.a": (frozenset({"light", "glint"}), "why")})[1])
        self.assertIn("1 fail, 0 known", self.run_on(wrong, art, known={"plate.a": (frozenset({"shadow"}), "why")})[1])     # another finding of a known part still fails
        self.assertEqual(self.run_on(wrong, art, more=[right])[0], 0)

    def test_an_opaque_rectangle_that_fills_its_picture_is_measured(self) -> None:
        def plate(turned: bool, scale: float) -> np.ndarray:
            w, h = round(24 * scale), round(12 * scale)
            yy, xx = (np.mgrid[:h, :w] + 0.5) / scale
            luma = np.full((h, w), 100.0)
            luma[(xx > 22) | (yy > 10)] = 30 if not turned else 220
            luma[(xx < 2) | (yy < 2)] = 220 if not turned else 30
            return np.dstack([luma] * 3 + [np.full((h, w), 255.0)]).astype(np.uint8)
        art = {"1": plate(False, 1)}
        self.assertEqual(self.run_on({"plate.a": plate(False, 3.6)}, art)[0], 0)
        self.assertRegex(self.run_on({"plate.a": plate(True, 3.6)}, art)[1], r"light edge turned by 1[78]\d degrees")

    def test_a_part_without_an_original_is_counted_apart(self) -> None:
        self.assertIn("0 pass, 0 fail, 0 known, 1 not judged; 1 of all without an original edge to compare", self.run_on({"plate.a": button(30, 225, 3.6)}, {"2": button(30, 225)})[1])

    def test_a_known_or_failing_part_without_an_original_is_still_counted(self) -> None:
        kit, art = {"plate.a": button(30, 225, 3.6, shadow=200)}, {"2": button(30, 225)}
        self.assertIn("1 fail, 0 known, 0 not judged; 1 of all without an original edge to compare", self.run_on(kit, art)[1])
        self.assertIn("0 fail, 1 known, 0 not judged; 1 of all without an original edge to compare", self.run_on(kit, art, known={"plate.a": (frozenset({"light", "shadow", "glint"}), "why")})[1])

    def test_only_a_state_of_another_part_is_an_overlay(self) -> None:
        good = button(30, 225, 3.6)
        text = self.run_on({"plate.a": good, "plate.a_off": good, "plate.b_off": good}, {"1": button(30, 225)})[1]
        self.assertIn("2 pass", text)
        self.assertIn("1 overlay", text)

    def test_nothing_to_measure_and_a_missing_folder_are_input_errors(self) -> None:
        self.assertEqual(self.run_on({"state.a": button(30, 225, 3.6)}, {"1": button(30, 225)}, kind="state")[0], 2)
        with contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(lc.main(["check", "--local-root", "/nonexistent"]), 2)


class TableTests(unittest.TestCase):
    def test_the_round_parts_stand_on_the_middle_of_the_originals_circle(self) -> None:
        middles = {"hardware.cycle_ring": ((15.0, 15.0), follower_plate.SOCKETS[0]), "hardware.delete_ring": ((26.67, 26.67), (131.61, 372.10)),
                   "hardware.hud_ring": ((27.42, 26.65), (86 + hud_ring_build.CENTRE[0], 16 + hud_ring_build.CENTRE[1])), "hardware.hud_top_ring": ((15.0, 15.0), (605 + 10.55, 9 + 10.37)),
                   "hardware.lens_ring": ((52.5, 52.5), (56.5, 54.5)), "hardware.lens_ring_filled": ((52.5, 52.5), (56.5, 54.5)), "hardware.menu_ring": ((35.53, 35.03), (703.5, 83.05)), "hardware.pane_ring": ((26.67, 26.67), (101.65, 74.2)), "hardware.sheet_tab_ring": ((27.39, 26.78), (615.0, 30.5))}
        for ident, (own, circle) in middles.items():       # the opening's middle in the part, the circle fitted to the original's ring (units)
            corner = lc.PLACES[ident][1:]
            self.assertLessEqual(math.dist((corner[0] + own[0], corner[1] + own[1]), circle), 0.5, ident)
        self.assertEqual({ident for ident in lc.PLACES if ident.endswith("_ring") or "lens_ring" in ident}, set(middles))     # a new ring row is compared too
        self.assertEqual(lc.PLACES["hardware.cycle_ring"], ("825", 151.42, 51.17))
        self.assertEqual(lc.PLACES["hardware.hud_top_ring"], ("185", 600.55, 4.37))

    def test_the_middles_of_the_circles_are_the_ones_the_viewer_uses(self) -> None:
        """ARC-DEV-5985: the numbers come from the viewer's own tables."""
        def source(name: str) -> str:
            return (lc.ROOT / "src/Arcanum.Presentation" / name).read_text(encoding="utf-8")
        half = 89 / 2                                       # `AreaLensPlace.Side`
        corner = re.search(r"\[SteamwovenKitWindow\.Character\] = \((\d+), (\d+)\)", source("AreaKitLens.cs"))
        lens = lc.PLACES["hardware.lens_ring"][1:]
        self.assertEqual((lens[0] + 52.5, lens[1] + 52.5), (int(corner[1]) + half, int(corner[2]) + half))
        cycle = re.search(r"\[\(155, 55\)\] = \(([\d.]+)f, ([\d.]+)f\)", source("AreaKitRoundParts.cs"))
        self.assertLess(math.dist((155 + float(cycle[1]), 55 + float(cycle[2])), [v + 15 for v in lc.PLACES["hardware.cycle_ring"][1:]]), 0.05)
        delete = re.search(r"DeleteRing, \d+, ([\d.]+), (?:BodyTop \+ )?([\d.]+)", source("SteamwovenMenuParts.cs"))
        self.assertLess(math.dist((float(delete[1]), float(delete[2])), [v + 26.67 for v in lc.PLACES["hardware.delete_ring"][1:]]), 0.05)
        tab = re.search(r"SheetTabRing, 0, 0, .*?, \(([\d.]+), ([\d.]+)\)\);", source("SteamwovenKitComposer.cs"))
        self.assertLess(math.dist((595 + 19.5 + float(tab[1]), 11 + 19.5 + float(tab[2])), [a + b for a, b in zip(lc.PLACES["hardware.sheet_tab_ring"][1:], (27.39, 26.78))]), 0.05)

    def test_the_strips_small_parts_are_read_where_their_builder_lays_them(self) -> None:
        for name, part in (("left", "hud_cylinder"), ("right", "hud_cylinder_r"), ("dial", "hud_dial"), ("lamp", "hud_gem")):
            corner = [v / 3.6 for v in strip_details.CANVAS[name][0]]
            self.assertLess(math.dist(lc.PLACES[f"hardware.{part}"][1:], corner), 0.05, part)

    def test_every_name_in_the_tables_is_a_part_of_the_kit(self) -> None:
        parts = {part["id"] for part in json.loads(lc.MANIFEST.read_text())["parts"]}
        self.assertEqual((set(lc.PLACES) | set(lc.KNOWN) | set(lc.SHADED) | set(lc.DOMES) | lc.UNDRAWN) - parts, set())


if __name__ == "__main__":
    unittest.main()
