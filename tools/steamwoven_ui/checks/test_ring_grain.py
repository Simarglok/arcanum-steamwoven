"""ARC-UI-4405: the lens ring's grain measure and delivery check on synthetic pictures (no game file).

    python3 -B -m unittest tools.steamwoven_ui.checks.test_ring_grain
"""
from __future__ import annotations

import contextlib
import io
import json
import math
from pathlib import Path
import tempfile
import unittest

from tools.steamwoven_ui.kit import bake
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.checks import ring_grain


def waves(amplitude: float, size: int = 378) -> pngio.Image:
    """A grey disc whose brightness varies by angle only, 90 waves round (about 3.3 units each at the band's radius), the variation only in the upper half."""
    image = pngio.Image.blank(size, size)
    c = (size - 1) / 2
    for y in range(size):
        for x in range(size):
            angle = math.atan2(y - c, x - c)
            value = int(round(128 + (amplitude * math.sin(90 * angle) if y < c else 0)))
            image.data[(y * size + x) * 4:(y * size + x) * 4 + 4] = bytes((value, value, value, 255))
    return image


class GrainTests(unittest.TestCase):
    def test_a_wave_of_known_strength_reads_as_its_rms_and_a_flat_ring_as_nothing(self) -> None:
        image = waves(20.0)
        for issue in (False, True):
            self.assertAlmostEqual(ring_grain.grain(image, "TL", issue=issue), 20 / math.sqrt(2), delta=1.5)
        self.assertLess(ring_grain.grain(image, "BR"), 0.5)

    def test_measure_prints_each_quarter_against_the_first_picture(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            paths = [Path(folder) / "a.png", Path(folder) / "b.png"]
            for path, amplitude in zip(paths, (20.0, 10.0)):
                pngio.write(path, waves(amplitude, 126))
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                self.assertEqual(ring_grain.main(["measure", *map(str, paths), "--radii", "47"]), 0)
            ratio = float(out.getvalue().splitlines()[1].split("TL ")[1].split("(")[1].split(")")[0])
            self.assertAlmostEqual(ratio, 0.5, delta=0.05)


class DeliveredTests(unittest.TestCase):
    def test_both_rings_must_name_a_step_picture_at_every_reduced_step(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            baked = Path(folder)
            self.assertEqual(len(ring_grain.delivered(baked)), 6)
            for step in ring_grain.STEPS:
                (baked / step).mkdir()
                parts = [{"id": ring, "step_picture_sha256": "a", "master": {"size": [6, 6], "sha256": "m"}, "size": [2, 2], "bytes": 1, "sha256": "s",
                          "pixels_sha256": "p"} for ring in ring_grain.RINGS]
                (baked / step / "manifest.json").write_bytes(bake.manifest_bytes(step, parts))
            self.assertEqual(ring_grain.delivered(baked), [])
            del parts[1]["step_picture_sha256"]
            (baked / "x1-3" / "manifest.json").write_bytes(bake.manifest_bytes("x1-3", parts))
            self.assertEqual(ring_grain.delivered(baked), ["x1-3 hardware.lens_ring_filled: no step_picture_sha256"])


if __name__ == "__main__":
    unittest.main()
