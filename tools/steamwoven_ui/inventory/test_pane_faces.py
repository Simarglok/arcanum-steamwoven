#!/usr/bin/env python3
"""Tests of pane_faces.py (ARC-UI-5993). Synthetic pictures only, except the last class, which reads the local arts and is skipped without them. Needs numpy, scipy and Pillow (the private venv of schematic.py)."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
try:
    import numpy as np
    from PIL import Image
    import scipy.ndimage
except ImportError:
    np = None
if np is not None:
    from tools.steamwoven_ui.shared import fit
    from tools.steamwoven_ui.strips import iron_panes as ip
    from tools.steamwoven_ui.inventory import pane_faces as pf
    from tools.steamwoven_ui.checks import socket_check


def circle(alpha, k):
    """The middle and the radius of a face's edge, units, fitted to the places where its cover is a half (not at the frame's edge)."""
    points = []
    for y in range(alpha.shape[0]):
        for x in range(alpha.shape[1] - 1):
            a, b = alpha[y, x], alpha[y, x + 1]
            if (a - 127.5) * (b - 127.5) < 0 and abs(b - a) > 60 and x > 8 and y > 8:
                points.append((x + 0.5 + (127.5 - a) / (b - a), y + 0.5))
    p = np.array(points) / k
    fit = np.linalg.lstsq(np.column_stack((2 * p, np.ones(len(p)))), (p ** 2).sum(1), rcond=None)[0]
    return fit[0], fit[1], float(np.sqrt(fit[2] + fit[0] ** 2 + fit[1] ** 2))


@unittest.skipIf(np is None, "numpy, scipy and Pillow are in the private venv of schematic.py")
class Rules(unittest.TestCase):
    def test_a_face_stands_in_the_middle_of_the_panes_ring(self):
        small, ok, cancel = ip.ROUNDS[ip.QUANTITY]
        for ring, place, at, radius in ((small, (168, 56), pf.SMALL_AT, pf.SMALL_RADIUS), (ok, (349, 14), pf.BIG_AT, pf.BIG_RADIUS), (cancel, (349, 65), pf.BIG_AT, pf.BIG_RADIUS)):
            self.assertAlmostEqual(ring.x - place[0], at[0], delta=0.05)
            self.assertAlmostEqual(ring.y - place[1], at[1], delta=0.05)
            self.assertLessEqual(radius, ring.dome + 1e-6)

    def test_the_kits_check_judges_the_arrow_by_the_panes_ring(self):
        ring, at = ip.ROUNDS[ip.QUANTITY][0], socket_check.PAINTED_SOCKETS[299]
        self.assertEqual((at.width, at.height, at.cx, at.cy, at.cut), (*pf.SMALL_UNITS, *pf.SMALL_AT, pf.SMALL_RADIUS))
        self.assertAlmostEqual(at.cx, ring.x - 168, places=6)
        self.assertAlmostEqual(at.cy, ring.y - 56, places=6)
        self.assertIs(next(p for p in socket_check.socketed() if p.art == 299).circle, at)

    def test_the_socket_cuts_one_circle_and_leaves_no_colour_outside(self):
        face = pf.in_socket(np.full((pf.BIG_PX[1], pf.BIG_PX[0], 4), 255.0))
        x, y, radius = circle(face[..., 3], 4)
        self.assertAlmostEqual(x, pf.BIG_AT[0], delta=0.05)
        self.assertAlmostEqual(y, pf.BIG_AT[1], delta=0.05)
        self.assertAlmostEqual(radius, pf.BIG_RADIUS, delta=0.05)
        self.assertEqual(face[-1, -1, 3], 0)

    def test_the_arrow_is_taken_off_its_dome(self):
        art = np.zeros((23, 23, 4)) + (26, 25, 2, 255)
        art[9:14, 7:18, :3] = (148, 0, 30)
        self.assertLess(np.abs(pf.bare_dome(art)[4:19, 4:19, :3] - (26, 25, 2)).max(), 1.0)


    def test_the_arrow_keeps_the_originals_cells_as_even_squares(self):
        art = np.zeros((23, 23, 4)) + (26, 25, 2, 255)
        for y in range(7, 16):
            for x in range(7, 18):
                if (9 <= y < 14 and x < 13) or (x >= 13 and abs(y - 11) + x <= 17):
                    art[y, x, :3] = (148, 0, 30) if (x + y) % 2 else (124, 0, 25)
        cells = pf.arrow_cells(art, (92, 92))
        for x, y in ((8, 10), (9, 10), (13, 8), (16, 11)):
            np.testing.assert_allclose(cells[4 * y + 1:4 * y + 3, 4 * x + 1:4 * x + 3, 0], art[y, x, 0])
        self.assertEqual(cells[4 * 8, 4 * 8, 3], 0)

    def test_the_kit_names_this_tool_as_the_arrows_one_writer(self):
        for state in pf.STATES.values():
            self.assertEqual(fit.BOTTOM_STRIP_PARTS[f"plate.sm_rightarrow{state}"], "pane_faces")


ROOT = None
if np is not None:
    ROOT = fit.default_local_root()


@unittest.skipUnless(ROOT is not None and (ROOT / "census" / "frames" / "299-Sm_RightArrow" / "f0.png").is_file(), "the arts are local")
class LocalArts(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.folder = tempfile.TemporaryDirectory()
        cls.record = pf.build(ROOT, Path(cls.folder.name))

    @classmethod
    def tearDownClass(cls):
        cls.folder.cleanup()

    def test_every_face_is_round_and_carries_no_brass(self):
        for name, at, radius, most in (("done_big", pf.BIG_AT, pf.BIG_RADIUS, 20), ("cncl_big", pf.BIG_AT, pf.BIG_RADIUS, 20), ("sm_rightarrow", pf.SMALL_AT, pf.SMALL_RADIUS, 70)):
            for state in range(3):
                face = np.asarray(Image.open(Path(self.folder.name) / f"{name}-f{state:03d}.png")).astype(float)
                got = circle(face[..., 3], 4)
                for value, wanted in zip(got, (*at, radius)):
                    self.assertAlmostEqual(value, wanted, delta=0.05)
                rows, columns = (np.mgrid[:face.shape[0], :face.shape[1]] + 0.5) / 4
                rim = np.hypot(columns - at[0], rows - at[1]) > radius - 0.6
                self.assertLess((face[..., :3].max(2) * face[..., 3] / 255)[rim].max(), most)

    def test_the_packs_reader_takes_the_frames(self):
        for name, folder in (("done_big", "33-done_big"), ("cncl_big", "32-cncl_big"), ("sm_rightarrow", "299-Sm_RightArrow")):
            for state in range(3):
                mask = np.asarray(Image.open(ROOT / "census" / "frames" / folder / f"f{state}.png").convert("RGBA"))[..., 3] > 127
                near = scipy.ndimage.binary_dilation(mask, np.ones((3, 3))).repeat(4, 0).repeat(4, 1)
                alpha = np.asarray(Image.open(Path(self.folder.name) / f"{name}-f{state:03d}.png"))[..., 3]
                self.assertEqual(int(((alpha > 0) & ~near).sum()), 0)

    def test_the_mean_colour_is_the_originals(self):
        for name, folder, units, at, reach in (("done_big", "33-done_big", (38, 37), (17.4, 17.7), 15.5), ("cncl_big", "32-cncl_big", (38, 37), (17.4, 17.7), 15.5), ("sm_rightarrow", "299-Sm_RightArrow", (23, 23), pf.SMALL_AT, 9.6)):
            rows, columns = np.mgrid[:units[1], :units[0]] + 0.5
            disc = np.hypot(columns - at[0], rows - at[1]) < reach
            for state in range(3):
                art = np.asarray(Image.open(ROOT / "census" / "frames" / folder / f"f{state}.png").convert("RGBA")).astype(float)
                face = np.asarray(Image.open(Path(self.folder.name) / f"{name}-f{state:03d}.png").resize(units, Image.BOX)).astype(float)
                self.assertLess(np.abs(art[disc][:, :3].mean(0) - face[disc][:, :3].mean(0)).max(), 6)

    def test_the_sign_and_the_highlight_stand_at_the_originals_places(self):
        for name, folder, units, at, reach in (("done_big", "33-done_big", (38, 37), (17.4, 17.7), 15.5), ("cncl_big", "32-cncl_big", (38, 37), (17.4, 17.7), 15.5), ("sm_rightarrow", "299-Sm_RightArrow", (23, 23), pf.SMALL_AT, 9.6)):
            rows, columns = np.mgrid[:units[1], :units[0]] + 0.5
            far = np.hypot(columns - at[0], rows - at[1])

            def places(picture, state):
                sign = np.abs(picture[..., 0] - picture[..., 1])
                weights = [sign * (sign > 30) * (far < 9)]
                if state != 1:                       # pressed, the highlight is out
                    shine = picture[..., :3] @ np.array([0.299, 0.587, 0.114])
                    weights.append(np.clip(shine - 45, 0, None) * (far < reach) * (far > reach * 0.62) * (columns + rows < sum(at)))
                return [((w * columns).sum() / w.sum(), (w * rows).sum() / w.sum()) for w in weights]

            for state in range(3):
                art = np.asarray(Image.open(ROOT / "census" / "frames" / folder / f"f{state}.png").convert("RGBA")).astype(float)
                face = np.asarray(Image.open(Path(self.folder.name) / f"{name}-f{state:03d}.png").resize(units, Image.BOX)).astype(float)
                np.testing.assert_allclose(places(face, state), places(art, state), atol=0.5, err_msg=f"{name} {state}")

    def test_the_same_inputs_give_the_same_bytes(self):
        with tempfile.TemporaryDirectory() as again:
            self.assertEqual(pf.build(ROOT, Path(again)), self.record)


if __name__ == "__main__":
    unittest.main()
