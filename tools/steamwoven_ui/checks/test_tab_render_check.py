"""ARC-UI-4488: tab_render_check.py on synthetic pictures only (needs numpy, scipy and Pillow: the private venv of `schematic.py`; skipped without them)."""
from __future__ import annotations

import math
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

try:
    import numpy as np
    from PIL import Image
    from scipy import ndimage as ndi
except ImportError:  # the system python has none of them
    np = None

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

SIZES = ((2560, 1440), (1920, 1080), (1024, 768))
UNIT = 3.6                 # master px a unit


def ring_picture(w, h, per, centre, uneven, fine=6):
    """A ring as the sheet tab's: a dark gap from 18.6 units, two pieces of brass lit from the upper left by `uneven` (0 even, 1 no light at the lower right), each pixel the mean of `fine` x `fine` points."""
    ys, xs = np.mgrid[0:h * fine, 0:w * fine]
    x, y = ((xs + 0.5) / fine - centre[0]) / per, ((ys + 0.5) / fine - centre[1]) / per
    r = np.hypot(x, y)
    light = 1 - uneven * (1 - np.cos(np.arctan2(y, x) + 3 * math.pi / 4)) / 2
    luma = np.interp(r, [0, 18.4, 18.8, 20.2, 21.0, 22.0, 23.0, 23.4, 24.4, 25.2, 25.8, 27], [22, 22, 6, 6, 110, 150, 70, 60, 130, 60, 8, 8])
    luma = np.where(r > 20.2, 6 + (luma - 6) * light, luma)
    alpha = ((r > 18.6) & (r < 26)) * 255.0
    mean = lambda a: a.reshape(h, fine, w, fine).mean((1, 3))  # noqa: E731
    luma, alpha = mean(luma), mean(alpha)
    return np.round(np.clip(np.dstack([luma * 1.15, luma * 0.95, luma * 0.5, alpha]), 0, 255))


def drawn(frame, layer, place, size):
    """The engine's bilinear draw of `layer` into the rectangle, written apart from the tool's (texel by texel, straight alpha over the frame)."""
    h, w = layer.shape[:2]
    rows, cols = np.mgrid[0:frame.shape[0], 0:frame.shape[1]]
    u, v = (cols + 0.5 - place[0]) / size[0] * w - 0.5, (rows + 0.5 - place[1]) / size[1] * h - 0.5
    inside = (u >= -0.5) & (u <= w - 0.5) & (v >= -0.5) & (v <= h - 0.5)
    pre = np.dstack([layer[..., :3] * layer[..., 3:] / 255.0, layer[..., 3]])
    left, top = np.floor(u).astype(int), np.floor(v).astype(int)
    fu, fv = (u - left)[..., None], (v - top)[..., None]
    texel = lambda i, j: pre[np.clip(j, 0, h - 1), np.clip(i, 0, w - 1)]  # noqa: E731
    out = (texel(left, top) * (1 - fu) + texel(left + 1, top) * fu) * (1 - fv) + (texel(left, top + 1) * (1 - fu) + texel(left + 1, top + 1) * fu) * fv
    out[~inside] = 0
    frame[..., :3] = np.round(out[..., :3] + frame[..., :3] * (1 - out[..., 3:] / 255.0))


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class TabRenderCheckTests(unittest.TestCase):
    def test_a_part_drawn_at_a_fractional_place_is_found_to_a_twentieth_of_a_pixel(self):
        from tools.steamwoven_ui.checks import tab_render_check as t
        rng = np.random.default_rng(1)
        master = np.zeros((60, 60, 4))
        yy, xx = np.mgrid[0:60, 0:60]
        disc = np.hypot(xx + 0.5 - 30, yy + 0.5 - 30) < 28
        master[..., :3] = rng.uniform(20, 200, (60, 60, 3))
        master[disc, 3] = 255
        size, place = (84.0, 84.0), (40.35, 25.7)
        capture = np.zeros((200, 200, 4)); capture[..., 3] = 255
        ys, xs = np.mgrid[0:200, 0:200]
        u, v = (xs + 0.5 - place[0]) / size[0] * 60 - 0.5, (ys + 0.5 - place[1]) / size[1] * 60 - 0.5
        for k in range(3):
            capture[..., k] = ndi.map_coordinates(master[..., k], [v, u], order=1, mode="nearest")
        found = t.match(capture, master, size, (38.0, 27.0), (master[..., 3] >= 250) & (np.hypot(xx + 0.5 - 30, yy + 0.5 - 30) < 20))
        self.assertAlmostEqual(place[0], found.x, delta=0.1)
        self.assertAlmostEqual(place[1], found.y, delta=0.1)

    def test_a_ring_and_a_dome_with_known_shifts_are_measured_inside_the_stated_bound(self):
        """AC2 of ARC-UI-4559: from the frame to the three figures, at the three sizes, all in original units."""
        from tools.steamwoven_ui.checks import tab_render_check as t
        rng = np.random.default_rng(4559)
        self.assertLess(max(t.BOUND_UNITS, t.ORIGINAL_BOUND_UNITS), 0.05)
        worst: dict[tuple, float] = {}
        trials = int(os.environ.get("ARC_BOUND_TRIALS", "4"))   # more of them: the sweep the bound was set by, printed
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            masters, kit = root / "masters", root / "kit"
            true = (t.RING_OPENING[0] + 0.21, t.RING_OPENING[1] - 0.17)             # master px: the ring's brass is not where the composer takes it to be
            yy, xx = np.mgrid[0:138, 0:138]
            far = np.hypot(xx + 0.5 - 69, yy + 0.5 - 69)
            plate, glyph = np.zeros((138, 138, 4)), np.zeros((138, 138, 4))
            plate[..., :3] = (22 + 90 * np.exp(-((far - 63) / 2.5) ** 2) * (1 - (xx + yy) / 276))[..., None]
            plate[..., 3] = np.clip(68.3 - far + 0.5, 0, 1) * 255
            glyph[40:98, 60:78] = glyph[62:76, 44:94] = (170, 140, 70, 255)
            pictures = {"plate.char_common_skills": plate, "glyph.char_common_skills": glyph, "hardware.sheet_tab_ring": ring_picture(198, 192, UNIT, true, 0.8)}
            for step, share in {"": 1.0, "x2-3": 2 / 3, "x1-2": 1 / 2}.items():
                where = kit / step if step else masters
                where.mkdir(parents=True)
                for name, picture in pictures.items():
                    image = Image.fromarray(np.round(picture).astype(np.uint8), "RGBA")
                    image.resize((round(image.width * share), round(image.height * share)), Image.LANCZOS).save(where / f"{name}.png")
            for size in [s for s in SIZES if os.environ.get("ARC_BOUND_SIZE", str(s[0])) == str(s[0])]:
                scale, ox, oy = t.geometry(size)
                for _ in range(trials):
                    painted = (547.0 + rng.uniform(-0.5, 0.5), 30.5 + rng.uniform(-0.5, 0.5))   # units: the ring the "original" paints, at any place of its pixels
                    strip = ring_picture(60, 60, 1.0, (painted[0] - 517, painted[1]), 0.8)
                    art = np.zeros((60, 800, 4))
                    art[:, 517:577] = strip
                    Image.fromarray(art.astype(np.uint8), "RGBA").save(root / "art.png")
                    dome_shift, ring_shift = rng.uniform(-0.25, 0.25, 2), rng.uniform(-0.25, 0.25, 2)   # units
                    grow = 1 + rng.uniform(-0.014, 0.014, 2)                         # the composer trims the ring's size by up to 1.4 %
                    dome = (ox + (547.0 + dome_shift[0]) * scale, oy + (30.5 + dome_shift[1]) * scale)
                    ring_size = (55 * scale * grow[0], 53 * scale * grow[1])
                    opening = (ox + (547.0 + ring_shift[0]) * scale, oy + (30.5 + ring_shift[1]) * scale)
                    frame = np.full((size[1], size[0], 4), 255.0)
                    frame[..., :3] = (52, 44, 34)
                    step = kit / t.STEP[f"{size[0]}x{size[1]}"]
                    side = 39 * scale
                    face = (dome[0] - side / 2, dome[1] - side / 2)
                    x0, y0 = int(opening[0] - 40 * scale), 0
                    part = frame[y0:y0 + int(200 * scale), x0:x0 + int(80 * scale)]
                    at = lambda p: (p[0] - x0, p[1] - y0)  # noqa: E731
                    drawn(part, t.read(step / "plate.char_common_skills.png"), at(face), (side, side))
                    drawn(part, t.read(step / "glyph.char_common_skills.png"), at((face[0] + t.GLYPH_SHIFT[0] * scale, face[1] + t.GLYPH_SHIFT[1] * scale)), (side, side))
                    drawn(part, t.read(step / "hardware.sheet_tab_ring.png"), at((opening[0] - true[0] / 198 * ring_size[0], opening[1] - true[1] / 192 * ring_size[1])), ring_size)
                    part[..., :3] = np.clip(np.round(part[..., :3] + rng.normal(0, 1.0, part[..., :3].shape)), 0, 255)
                    Image.fromarray(frame.astype(np.uint8), "RGBA").save(root / "frame.png", compress_level=1)
                    row = t.measure_layers(root / "frame.png", masters, kit, size, 34, "idle", root / "art.png")
                    original = (547.0 + ring_shift[0] - painted[0], 30.5 + ring_shift[1] - painted[1])
                    for key, expected in (("opening_dome", ring_shift - dome_shift), ("opening_socket", ring_shift), ("dome_socket", dome_shift), ("opening_original", original)):
                        for k in range(2):
                            worst[size, key] = max(worst.get((size, key), 0.0), abs(row[key][k] - expected[k]))
                            self.assertAlmostEqual(expected[k], row[key][k], delta=t.ORIGINAL_BOUND_UNITS if key == "opening_original" else t.BOUND_UNITS, msg=f"{size} {key} axis {k}")
            with mock.patch.object(t, "ERROR_LIMIT", 0.1), self.assertRaisesRegex(t.TabRenderError, "the face of tab 34"):    # the noise alone is over this limit
                t.measure_layers(root / "frame.png", masters, kit, size, 34, "idle")
            with self.assertRaises(t.TabRenderError):            # the last frame shows the idle face; asked for another look, it gives no figure
                pressed = np.zeros((138, 138, 4)); pressed[far < 66] = (200, 200, 200, 30)
                Image.fromarray(pressed.astype(np.uint8), "RGBA").save(step / "plate.char_common_skills_pressed.png")
                t.measure_layers(root / "frame.png", masters, kit, size, 34, "pressed")
        if "ARC_BOUND_TRIALS" in os.environ:
            for (size, key), value in worst.items():
                print(f"{size[0]}x{size[1]} {key}: worst {value:.4f} units")

    def test_a_frame_without_the_part_is_an_error_and_not_a_number(self):
        from tools.steamwoven_ui.checks import tab_render_check as t
        layer = np.full((40, 40, 4), 255.0)
        everywhere = lambda u, v: np.ones_like(u, dtype=bool)  # noqa: E731
        frame = np.full((100, 100, 4), 60.0)
        with self.assertRaises(t.TabRenderError):
            t.register(frame, [(layer, (0.0, 0.0))], (40.0, 40.0), (20.0, 20.0), everywhere)
        with self.assertRaises(t.TabRenderError):
            t.register(frame, [(layer, (0.0, 0.0))], (40.0, 40.0), (300.0, 20.0), everywhere)
        with self.assertRaises(t.TabRenderError):
            t.brass_circle(np.full((60, 60, 3), 60.0), (30.0, 30.0), 1.0)

    def test_geometry_is_the_zone_of_the_verification_sizes(self):
        from tools.steamwoven_ui.checks import tab_render_check as t
        self.assertEqual((2.4, 320.0, 98), t.geometry((2560, 1440)))
        self.assertEqual((1.8, 240.0, 74), t.geometry((1920, 1080)))
        scale, x, y = t.geometry((1024, 768))
        self.assertAlmostEqual(1.28, scale)
        self.assertEqual((0.0, 52), (x, y))

    def test_the_constants_are_the_composers(self):
        import re
        from tools.steamwoven_ui.checks import tab_render_check as t
        source = (Path(__file__).resolve().parents[3] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text()
        found = dict(re.findall(r"(SheetTabRingOpening[XY]) = ([\d.]+)", source))
        self.assertEqual(t.RING_OPENING, (float(found["SheetTabRingOpeningX"]), float(found["SheetTabRingOpeningY"])))
        shift = dict(re.findall(r"(SheetTabGlyphShift[XY]) = (-?[\d.]+)", source))
        self.assertEqual(t.GLYPH_SHIFT, (float(shift["SheetTabGlyphShiftX"]), float(shift["SheetTabGlyphShiftY"])))
        from tools.steamwoven_ui.sheet import sheet_tab_kit
        self.assertEqual(sheet_tab_kit.SOCKETS, tuple((t.SOCKET_CENTRE[0] + t.TABS[art][1] - t.TABS[34][1], t.SOCKET_CENTRE[1]) for art in (34, 35, 36)))


if __name__ == "__main__":
    unittest.main()
