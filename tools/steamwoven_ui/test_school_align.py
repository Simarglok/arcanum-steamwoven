"""ARC-UI-4224: tests of the tool that brings the ring and dome painted into the school buttons onto the button's circle, on synthetic frames (no art)."""
from __future__ import annotations

import contextlib
import functools
import io
import math
import tempfile
import unittest
from pathlib import Path

from . import pngio
from . import school_align as sa
from . import school_kit as sk

TAB = sk.TABS[0]            # art 11, 24 x 24 units, master 84 x 84
HD = 96                     # pack pixels (4 per unit)
SHIFT = (0.4, -0.3)         # units: how far the painted ring sits off the circle
WAVE = 0.25                 # units: how far it leaves a true circle (three waves round)
GOLD, DEEP, DOME = (200, 150, 60), (40, 26, 10), (40, 70, 160)
CIRCLE = sk.circle_of(TAB)
MASTER = sk.master_of(TAB.name)


@functools.lru_cache
def frame(shift=SHIFT, wave=WAVE, gain=1.0) -> pngio.Image:
    """A blue dome in a brown groove in a brass ring, off the circle by `shift` and waving by `wave`; dark outside. Four samples a pixel and axis."""
    image = pngio.Image(HD, HD, bytearray(HD * HD * 4))
    for y in range(HD):
        for x in range(HD):
            total = [0.0, 0.0, 0.0]
            for sub in range(16):
                ux, uy = (x + (sub % 4 + 0.5) / 4) / 4 - CIRCLE.cx, (y + (sub // 4 + 0.5) / 4) / 4 - CIRCLE.cy
                r = math.hypot(ux - shift[0], uy - shift[1]) - wave * math.cos(3 * math.atan2(uy, ux))
                colour = [min(255, c * gain) for c in DOME] if r < 9.6 else DEEP if r < 10.2 else GOLD if r < 12.4 else (8, 8, 8)
                total = [t + c / 16 for t, c in zip(total, colour)]
            image.data[(y * HD + x) * 4:(y * HD + x) * 4 + 4] = bytes((*(round(t) for t in total), 255))
    return image


class CourseTests(unittest.TestCase):
    def test_the_offset_and_the_waves_of_a_painted_ring_are_measured(self):
        frames = [frame()]
        inner = sa.inner_edge(frames, CIRCLE)
        dome = sa.dome_edge(frames, CIRCLE, inner)
        for edge, radius in ((inner, 10.2), (dome, 9.6)):
            self.assertAlmostEqual(edge.offset[0], SHIFT[0], delta=0.05)
            self.assertAlmostEqual(edge.offset[1], SHIFT[1], delta=0.05)
            self.assertAlmostEqual(edge.radius, radius, delta=0.15)
            self.assertAlmostEqual(edge.unround, WAVE, delta=0.08)

    def test_a_true_ring_on_the_circle_measures_as_one(self):
        inner = sa.inner_edge([frame((0.0, 0.0), 0.0)], CIRCLE)
        self.assertLess(math.hypot(*inner.offset), 0.03)
        self.assertLess(inner.unround, 0.05)

    def test_a_streak_does_not_pull_the_course(self):
        values = [10.0] * sa.ANGLES
        values[100:115] = [9.0] * 15
        self.assertLess(max(abs(v - 10.0) for v in sa.smoothed(values)), 0.12)


class AlignTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.frames = {"idle": frame(), "hover": frame(gain=1.2), "pressed": frame(gain=1.5)}
        cls.parts = sa.aligned_states(cls.frames, CIRCLE, MASTER)

    def test_the_ring_and_the_dome_become_circles_on_the_centre(self):
        every = list(self.parts.values())
        inner = sa.inner_edge(every, CIRCLE)
        for edge in [inner, sa.dome_edge(every, CIRCLE, inner)] + [sa.inner_edge([part], CIRCLE) for part in every]:
            self.assertLess(math.hypot(*edge.offset), 0.05)
            self.assertLess(edge.unround, 0.08)

    def test_the_size_the_alpha_and_the_colours_stay(self):
        for state, part in self.parts.items():
            self.assertEqual((part.w, part.h), MASTER)
            flat = sk.round_part(self.frames[state], CIRCLE, MASTER)
            self.assertLessEqual(max(abs(a - b) for a, b in zip(part.data[3::4], flat.data[3::4])), 1)   # the analytic cut of the frame as it is
            middle = (MASTER[1] // 2 * MASTER[0] + MASTER[0] // 2) * 4
            self.assertEqual(part.data[middle:middle + 3], flat.data[middle:middle + 3])

    def test_the_rings_mean_lightness_stays(self):
        flat = sk.round_part(self.frames["idle"], CIRCLE, MASTER)
        self.assertAlmostEqual(sa._band_light(self.parts["idle"], CIRCLE, 10.2) / sa._band_light(flat, CIRCLE, 10.2), 1.0, delta=0.02)

    def test_the_middle_of_the_dome_stays_where_it_was(self):
        """A dot off the middle (a symbol) keeps its place although the ring round it moves."""
        dotted = {state: pngio.Image(HD, HD, bytearray(image.data)) for state, image in self.frames.items()}
        for image in dotted.values():
            for y in range(40, 44):
                for x in range(54, 58):
                    image.data[(y * HD + x) * 4:(y * HD + x) * 4 + 3] = bytes((250, 250, 250))
        found = sa.courses(list(dotted.values()), CIRCLE)
        part = sa.aligned_part(dotted["idle"], CIRCLE, MASTER, found, found.dome.radius, found.inner.radius)
        lit = [(part.data[k * 4] - 45, k % MASTER[0] + 0.5, k // MASTER[0] + 0.5) for k in range(MASTER[0] * MASTER[1]) if part.data[k * 4] > 60 and math.hypot(k % MASTER[0] - 42, k // MASTER[0] - 42) < 25]
        total = sum(w for w, _, _ in lit)
        self.assertAlmostEqual(sum(w * x for w, x, _ in lit) / total * 24 / MASTER[0], 14.0, delta=0.05)
        self.assertAlmostEqual(sum(w * y for w, _, y in lit) / total * 24 / MASTER[1], 10.5, delta=0.05)


class MeasureTests(unittest.TestCase):
    def test_masters_over_the_limit_fail_and_under_it_pass(self):
        with tempfile.TemporaryDirectory() as folder:
            for suffix in ("", "_hover", "_pressed"):
                pngio.write(Path(folder) / f"plate.{TAB.name}{suffix}.png", frame())
            shared = ["measure", "--masters", folder, "--only", TAB.name, "--local-root", folder]
            for limit, code in (("0.05", 1), ("0.9", 0)):
                out = io.StringIO()
                with contextlib.redirect_stdout(out):
                    self.assertEqual(sa.main([*shared, "--limit", limit]), code)
                self.assertIn("dome", out.getvalue())

    def test_a_missing_master_is_an_input_error(self):
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(sa.main(["measure", "--masters", folder, "--only", TAB.name, "--local-root", folder]), 2)


if __name__ == "__main__":
    unittest.main()
