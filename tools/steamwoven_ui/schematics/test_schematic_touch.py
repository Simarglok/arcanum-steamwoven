"""ARC-UI-6347: the key and the local repairs of a picture of another service, on synthetic pictures. No game byte. In the locked venv: `schematic.py self-test`."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.steamwoven_ui.schematics import schematic_other as other, schematic_run, schematic_touch as touch  # noqa: E402

W, H = touch.SIZE
BOX = [[0.2, 0.2], [0.8, 0.2], [0.8, 0.8], [0.2, 0.8]]


def scene(ground=(0, 255, 0), draw=None) -> Image.Image:
    """A brown plate over x and y 0.2 to 0.8, with a dark contour."""
    big = Image.new("RGB", (2304, 1728), ground)
    pen = ImageDraw.Draw(big)
    pen.rectangle((461, 346, 1843, 1382), fill=(150, 110, 70), outline=(50, 30, 15), width=8)
    if draw:
        draw(pen)
    return big.resize((1152, 864), Image.LANCZOS)


def at(x: float, y: float) -> tuple[int, int]:
    return round(y * H), round(x * W)


def run(picture: Image.Image, *touches: dict):
    return touch.apply(*touch.key(picture), list(touches), 1)


class Key(unittest.TestCase):
    def test_any_flat_green_goes_and_the_edge_keeps_its_place_and_no_green(self):
        for ground in ((0, 255, 0), (75, 200, 60)):
            with self.subTest(ground=ground):
                rgb, alpha = touch.key(scene(ground))
                self.assertEqual(alpha[at(0.1, 0.5)], 0)
                self.assertEqual(alpha[at(0.5, 0.5)], 1)
                self.assertAlmostEqual((alpha > 0.5).mean(), 0.36, delta=0.004)
                self.assertTrue((rgb[..., 1] <= np.maximum(rgb[..., 0], rgb[..., 2]) + 1e-9).all())
                self.assertLess(rgb[at(0.2015, 0.5)].mean(), 90)          # the contour keeps its own dark colour

    def test_a_wire_survives(self):
        _, alpha = touch.key(scene(draw=lambda pen: pen.line((100, 100, 2200, 160), fill=(60, 40, 20), width=5)))
        self.assertGreater(alpha[:round(0.15 * H), W // 2].max(), 0.9)

    def test_a_picture_without_green_or_without_an_object_is_refused(self):
        with self.assertRaisesRegex(ValueError, "not green"):
            touch.key(scene((250, 250, 250)))
        with self.assertRaisesRegex(ValueError, "no object"):
            touch.key(Image.new("RGB", (1152, 864), (0, 255, 0)))


class Repairs(unittest.TestCase):
    def outside(self, before, after, area):
        """The picture and its matte are untouched away from the area."""
        far = np.asarray(Image.fromarray((touch.mask_of(area, (H, W)) > 0).astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(25))) == 0
        for old, new in zip(before, after):
            self.assertLess(np.abs(old[far] - new[far]).max(), 1e-6)

    def test_metal_runs_marks_through_and_keeps_the_object(self):
        def marks(pen):
            for x in range(600, 1700, 24):
                pen.line((x, 600, x + 6, 1100), fill=(90, 60, 30), width=6)
        before = touch.key(scene(draw=marks))
        area = [[0.3, 0.4], [0.7, 0.4], [0.7, 0.6], [0.3, 0.6]]
        for extra in ({"axis": [-5, 5]}, {}):
            with self.subTest(extra=extra):
                after = run(scene(draw=marks), {"do": "metal", "area": area, "strength": 1, **extra})
                self.outside(before, after, area)
                np.testing.assert_array_equal(before[1], after[1])
                spot = np.s_[round(0.45 * H):round(0.55 * H), round(0.35 * W):round(0.65 * W)]
                self.assertLess(after[0][spot].mean(-1).std(), before[0][spot].mean(-1).std() * (0.7 if extra else 1.0))

    def test_engrave_takes_the_shade_of_the_original_and_rules_it(self):
        ruled = {"do": "engrave", "area": BOX, "top": [[0.2, 0.2], [0.8, 0.2]], "bottom": [[0.2, 0.8], [0.8, 0.8]], "lines": 24}
        shade = np.full((225, 295), 0.75)
        shade[:112] = 0.25                                            # the original is dark in its upper half
        shade[::47] = np.nan                                          # the lines of its page
        spots = lambda pen: [pen.rectangle((x, y, x + 40, y + 40), fill=(60 + x // 20, 40, 20)) for x in range(500, 1800, 90) for y in range(400, 1350, 90)]
        rgb, alpha = touch.key(scene(draw=spots))
        after, matte = touch.apply(rgb, alpha, [ruled], 1, shade)
        light, inner = after.mean(-1), np.s_[round(0.25 * H):round(0.45 * H), round(0.3 * W):round(0.7 * W)]
        self.assertLess(light[inner].mean(), light[round(0.55 * H):round(0.75 * H), round(0.3 * W):round(0.7 * W)].mean() - 5)
        lower = light[round(0.55 * H):round(0.75 * H), round(0.3 * W):round(0.7 * W)]
        self.assertGreater(np.abs(np.diff(lower, axis=0)).mean(), 2 * np.abs(np.diff(lower, axis=1)).mean(), "the lines run along the tube")
        np.testing.assert_array_equal(matte, alpha)
        np.testing.assert_allclose(after[:round(0.19 * H)], rgb[:round(0.19 * H)])
        np.testing.assert_array_equal(after, touch.apply(rgb, alpha, [ruled], 1, shade)[0])
        with self.assertRaisesRegex(ValueError, "shade"):
            touch.apply(rgb, alpha, [ruled], 1)
        for wrong in ({"lines": 2}, {"lines": 27.9}, {"top": ruled["bottom"]}, {"bottom": ruled["bottom"][::-1]}, {"top": [[0.2, 0.2]]}, {"bottom": [[0.2, 0.8], [1.2, 0.8]]}):
            with self.assertRaises(ValueError):
                touch.check([{**ruled, **wrong}])

    def test_soften_joins_hard_islands_and_leaves_the_rest(self):
        def islands(pen):
            for x in range(700, 1600, 60):
                pen.rectangle((x, 700, x + 30, 1000), fill=(60, 30, 10))
        area = [[0.35, 0.45], [0.6, 0.45], [0.6, 0.55], [0.35, 0.55]]
        before, after = touch.key(scene(draw=islands)), run(scene(draw=islands), {"do": "soften", "area": area, "blur": 12})
        self.outside(before, after, area)
        spot = np.s_[round(0.48 * H):round(0.52 * H), round(0.4 * W):round(0.55 * W)]
        self.assertLess(after[0][spot].mean(-1).std(), before[0][spot].mean(-1).std() / 2)
        self.assertGreater(after[0][spot].mean(-1).std(), 2)

    def test_cover_closes_a_hole_and_refuses_the_open_edge(self):
        hole = scene(draw=lambda pen: pen.ellipse((1100, 820, 1200, 920), fill=(0, 255, 0)))
        area = {"centre": [0.4991, 0.5035], "radii": [0.03, 0.04]}
        before, after = touch.key(hole), run(hole, {"do": "cover", "area": area, "light": 0.5})
        self.assertLess(before[1][at(0.4991, 0.5035)], 0.01)
        self.assertGreater(after[1][at(0.4991, 0.5035)], 0.99)
        self.assertGreater(after[0][at(0.4991, 0.5035)].mean(), 125)
        self.outside(before, after, area)
        with self.assertRaisesRegex(ValueError, "touches the ground"):
            run(scene(), {"do": "cover", "area": {"centre": [0.2, 0.5], "radii": [0.03, 0.04]}})

    def test_erase_tone_and_a_ring(self):
        ring = {"centre": [0.5, 0.5], "radii": [0.1, 0.1], "inner": [0.05, 0.05]}
        before = touch.key(scene())
        after = run(scene(), {"do": "tone", "area": ring, "by": -0.5})
        self.assertLess(after[0][at(0.575, 0.5)].mean(), 70)
        self.assertGreater(after[0][at(0.5, 0.5)].mean(), 105)
        self.outside(before, after, ring)
        two = scene(draw=lambda pen: pen.rectangle((1152, 700, 1300, 1000), fill=(230, 220, 200)))
        rgb, _ = run(two, {"do": "tone", "area": [[0.4, 0.4], [0.6, 0.4], [0.6, 0.6], [0.4, 0.6]], "by": -0.5, "below": 0.6})
        self.assertGreater(rgb[at(0.53, 0.5)].mean(), 200)                 # the light part stays
        self.assertLess(rgb[at(0.45, 0.5)].mean(), 70)
        _, alpha = run(scene(), {"do": "erase", "area": [[0.7, 0.1], [0.9, 0.1], [0.9, 0.9], [0.7, 0.9]]})
        self.assertEqual((alpha[at(0.75, 0.5)], alpha[at(0.65, 0.5)]), (0, 1))

    def test_copy_turns_and_scales_and_keeps_what_it_is_told(self):
        def mark(pen):                                                     # a pale bar to the right of (0.3, 0.3)
            pen.rectangle((691, 510, 800, 526), fill=(240, 230, 210))
        turned = {"do": "copy", "area": {"centre": [0.6, 0.6], "radii": [0.06, 0.08]}, "at": [0.6, 0.6], "source": [0.3, 0.3], "scale": 1, "turn": -90}
        rgb, _ = run(scene(draw=mark), turned)
        self.assertGreater(rgb[at(0.6, 0.63)].mean(), 200)                 # now below
        self.assertLess(rgb[at(0.63, 0.6)].mean(), 130)
        rgb, _ = run(scene(draw=mark), {**turned, "keep": [[0.59, 0.61], [0.61, 0.61], [0.61, 0.66], [0.59, 0.66]]})
        self.assertLess(rgb[at(0.6, 0.63)].mean(), 130)
        gone = {"do": "erase", "area": [[0.25, 0.25], [0.4, 0.25], [0.4, 0.4], [0.25, 0.4]]}
        plain = {"do": "copy", "raw": True, "area": turned["area"], "at": [0.6, 0.6], "source": [0.3, 0.3], "matrix": [[0.5, 0], [0, 1]]}
        rgb, alpha = run(scene(draw=mark), gone, plain)                    # the source is the picture as it came
        self.assertGreater(rgb[at(0.65, 0.603)].mean(), 200)               # twice as long there: half a source step per step
        self.assertLess(rgb[at(0.6, 0.63)].mean(), 130)
        self.assertEqual((alpha[at(0.6, 0.6)], alpha[at(0.3, 0.3)]), (1, 0))

    def test_a_disc_maps_rim_to_rim_and_hub_to_hub(self):
        def disc(pen):
            pen.ellipse((922, 634, 1382, 1094), fill=(100, 70, 40), outline=(230, 220, 200), width=24)
            pen.ellipse((1132, 844, 1172, 884), fill=(255, 250, 240))
        change = {"do": "disc", "at": [0.5, 0.5], "radii": [0.06, 0.1331], "hub": [0.53, 0.5], "source": [0.5, 0.5], "source_radii": [0.0998, 0.1331], "source_hub": [0.5, 0.5]}
        rgb, alpha = run(scene(draw=disc), change)
        self.assertGreater(rgb[at(0.53, 0.5)].mean(), 220)
        self.assertGreater(rgb[at(0.4425, 0.5)].mean(), 180)
        self.assertLess(rgb[at(0.49, 0.5)].mean(), 100)
        self.assertEqual(alpha[at(0.5, 0.5)], 1)

    def test_wear_breaks_the_contour_adds_no_part_and_repeats(self):
        change = {"do": "wear", "amount": 1}
        before, after, again = touch.key(scene()), run(scene(), change), run(scene(), change)
        np.testing.assert_array_equal(after[0], again[0])
        np.testing.assert_array_equal(before[1], after[1])
        row = np.s_[round(0.203 * H), round(0.25 * W):round(0.75 * W)]
        self.assertGreater(after[0][row].mean(-1).std(), 2 * before[0][row].mean(-1).std())


class Data(unittest.TestCase):
    def test_the_repairs_in_the_library_are_known_and_every_picture_says_who_drew_it(self):
        records, known = other.load_touch(), schematic_run.schematic_arts()
        described = other.load()["records"]
        self.assertLessEqual({art for art, record in described.items() if "done" not in record}, set(records))
        self.assertLessEqual(set(records), set(described))                  # an installed record keeps its repairs: they rebuild it
        for art, record in records.items():
            with self.subTest(art=art):
                self.assertIn(int(art), known)
                self.assertTrue(record["drawn_by"])
                touch.check(record.get("touch", []))
                for change in record.get("touch", []):
                    self.assertTrue(change["why"])

    def test_a_wrong_repair_is_refused(self):
        for bad in ({"do": "paint", "area": BOX}, {"do": "erase"}, {"do": "erase", "area": {"radii": [0.1, 0.1]}}, {"do": "erase", "area": {"centre": [0.5, 0.5], "radii": [0, 0.1]}}, {"do": "erase", "area": BOX[:2]}, {"do": "erase", "area": [[0, 0], [2, 0], [0, 1]]},
                    {"do": "metal", "area": BOX, "strength": 3}, {"do": "metal", "area": BOX, "strength": 1, "run": 50}, {"do": "tone", "area": BOX, "by": -2}, {"do": "soften", "area": BOX, "blur": 90}, {"do": "wear", "amount": 0.5, "area": BOX},
                    {"do": "copy", "area": BOX, "at": [0, 0], "source": [0, 0], "turn": 5, "matrix": [[1, 0], [0, 1]]},
                    {"do": "disc", "at": [0.5, 0.5], "radii": [0.1, 0.1], "hub": [0.6, 0.5], "source": [0.5, 0.5], "source_radii": [0.1, 0.1], "source_hub": [0.5, 0.5]}):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                touch.check([bad])


if __name__ == "__main__":
    unittest.main()
