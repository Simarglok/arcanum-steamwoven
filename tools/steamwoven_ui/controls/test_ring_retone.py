"""ARC-UI-4226: the ring re-tone, on a synthetic ring only."""
from __future__ import annotations

import math
import unittest

from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.controls import ring_retone as rr

S = rr.PER_UNIT


def synthetic() -> pngio.Image:
    """An opening of R0 units, a two-level band to 26 units (bright inner line at 19..20, dull step 22..26), alpha 255 in the band, a soft shadow to 28."""
    w, h = 198, 192
    image = pngio.Image.blank(w, h)
    for y in range(h):
        for x in range(w):
            r = math.hypot(x + 0.5 - rr.OPENING[0], y + 0.5 - rr.OPENING[1]) / S
            i = (y * w + x) * 4
            if rr.R0 <= r < 26:
                v = 200 if r < 20 else 120 if r < 22 else 160
                image.data[i:i + 4] = bytes((v, v - 20, v - 60, 255))
            elif 26 <= r < 28:
                image.data[i:i + 4] = bytes((10, 10, 10, 80))
    return image


class RingRetoneTests(unittest.TestCase):
    def test_warp_thins_the_band_and_keeps_the_opening(self) -> None:
        ring = synthetic()
        thin = rr.warp(ring, 0.8)
        edge = lambda img: max(math.hypot(x + 0.5 - rr.OPENING[0], y + 0.5 - rr.OPENING[1]) / S for y in range(img.h) for x in range(img.w) if img.pixel(x, y)[3] >= rr.SOLID)
        self.assertAlmostEqual(rr.R0 + (26 - rr.R0) * 0.8, edge(thin), delta=0.3)
        centre = (int(rr.OPENING[0]), int(rr.OPENING[1]))
        self.assertEqual(0, thin.pixel(*centre)[3])

    def test_mean_luma_by_radius_follows_the_target(self) -> None:
        target = {str(k): 150.0 - abs(k - 215) for k in range(186, 270)}   # one contour, peak at 21.5 units
        out = rr.retone(synthetic(), target, 1.0, 0.0, 0.0)
        mean = rr.radial_mean(out)
        for k in (210, 215, 245):
            self.assertAlmostEqual(target[str(k)], mean[k], delta=8.0, msg=str(k))

    def test_gap_is_darkened_and_alpha_kept(self) -> None:
        target = {str(k): 120.0 for k in range(186, 270)}
        plain = rr.retone(synthetic(), target, 1.0, 0.0, 0.0)
        dark = rr.retone(synthetic(), target, 1.0, 0.8, 0.0)
        self.assertLess(rr.radial_mean(dark)[190], 0.6 * rr.radial_mean(plain)[190])
        self.assertEqual(rr.radial_mean(dark)[240], rr.radial_mean(plain)[240])
        self.assertEqual(bytes(plain.data[3::4]), bytes(dark.data[3::4]))

    def test_blur_removes_a_thin_bright_line_of_the_band(self) -> None:
        ring = synthetic()
        for y in range(ring.h):   # a thin bright line at 22.0 units
            for x in range(ring.w):
                r = math.hypot(x + 0.5 - rr.OPENING[0], y + 0.5 - rr.OPENING[1]) / S
                if abs(r - 22.5) < 0.12:
                    i = (y * ring.w + x) * 4
                    ring.data[i:i + 3] = bytes((250, 230, 190))
        sharp, soft = rr.warp(ring, 1.0, 0.0), rr.warp(ring, 1.0, 0.5)
        peak = lambda img: max(rr.radial_mean(img)[k] for k in range(222, 228))
        self.assertLess(peak(soft), peak(sharp) - 20)

    def test_rim_goes_dark_and_the_dome_stays(self) -> None:
        plate = pngio.Image.blank(138, 138, (100, 110, 60, 255))
        out = rr.darken_rim(plate)
        self.assertEqual(plate.pixel(69, 69), out.pixel(69, 69))
        rim = out.pixel(int(69 - 17.4 * 138 / 39), 69)
        self.assertLess(rim[1], 0.65 * 110)
        self.assertEqual(255, rim[3])


if __name__ == "__main__":
    unittest.main()
