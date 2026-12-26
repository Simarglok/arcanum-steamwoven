"""ARC-UI-5977: tests of scroll_arrow_build.py on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import unittest

import numpy as np

from tools.steamwoven_ui import fit, scroll_arrow_build as b

GOLD, BROWN, DARK, GREEN = (150, 105, 50), (75, 50, 25), (35, 24, 14), (60, 95, 5)


def frame(arrow: b.Arrow) -> np.ndarray:
    """An original's frame: a triangle in the arrow's place, its bevel gold at the left and the top, brown elsewhere, green inside."""
    x, y = b.grid((arrow.units[0] * b.FINE, arrow.units[1] * b.FINE), arrow.units)
    metal, pane = b.basis(arrow, x, y, 0)
    colours = np.array([DARK if band == 0 else GOLD if side in ("left", "top") else BROWN for band in range(2) for side in arrow.sides for _ in range(b.KNOTS)], float)
    small = b.by_pixel(metal @ colours + pane[..., :1] * np.array(GREEN, float), arrow.units)
    cover = b.by_pixel(metal.sum(-1) + pane[..., 0], arrow.units)
    rgb = np.where(cover > 0.3, small / np.maximum(cover, 1e-6), 0)
    return np.dstack([rgb.reshape(arrow.units[1], arrow.units[0], 3), np.where(cover > 0.3, 255, 0).reshape(arrow.units[1], arrow.units[0])])


def sheet(arrow: b.Arrow) -> np.ndarray:
    yy, xx = np.mgrid[:arrow.master[1], :arrow.master[0]]
    return np.dstack([np.repeat((60 + 20 * ((xx + yy) % 8 < 4))[..., None], 3, 2), np.full(xx.shape, 255)]).astype(float)


class ScrollArrowTests(unittest.TestCase):
    def setUp(self) -> None:
        self.made = {}
        for arrow in b.ARROWS:
            metal, glass = b.fitted(arrow, [frame(arrow)] * 3)
            self.made[arrow.name] = (arrow, metal, b.picture(arrow, metal, glass[0], sheet(arrow), True), b.picture(arrow, metal, glass[1], sheet(arrow), False))

    def test_the_canvas_and_the_outline_are_those_the_kit_had(self) -> None:
        for arrow, _, idle, state in self.made.values():
            self.assertEqual(state.shape, (arrow.master[1], arrow.master[0], 4))
            row = arrow.master[1] // 2
            corners = dict(zip(arrow.sides, zip(arrow.corners, arrow.corners[1:] + arrow.corners[:1])))
            for side, seen in (("left", lambda r: arrow.master[0] / 2 - r[:arrow.master[0] // 2].sum()), ("right", lambda r: arrow.master[0] / 2 + r[arrow.master[0] // 2:].sum())):
                (x0, y0), (x1, y1) = corners[side]
                self.assertAlmostEqual(seen(state[row, :, 3] / 255), x0 + (row + 0.5 - y0) * (x1 - x0) / (y1 - y0), delta=0.6, msg=f"{arrow.name} {side}")
            inside = state[..., 3] > 254
            np.testing.assert_allclose(idle[inside], state[inside], atol=1.0)                  # the shadow changes nothing on the part itself

    def test_the_facets_get_the_colours_of_the_original(self) -> None:
        for arrow, metal, *_ in self.made.values():
            for k, side in enumerate(arrow.sides):
                found = metal[(3 + k) * b.KNOTS:(4 + k) * b.KNOTS].mean(0) @ b.LUMA
                self.assertAlmostEqual(found, np.array(GOLD if side in ("left", "top") else BROWN) @ b.LUMA, delta=12, msg=f"{arrow.name} {side}")

    def test_the_bevel_is_lit_at_the_left_and_the_top(self) -> None:
        for arrow, _, _, state in self.made.values():
            light = b.zones(arrow, state)
            self.assertGreater(light["left inner"], light["right inner"] + 25)
            if "top" in arrow.sides:
                self.assertGreater(light["top inner"], light["right inner"] + 25)

    def test_only_the_idle_plate_holds_the_shadow_and_it_falls_to_the_lower_right(self) -> None:
        for arrow, _, idle, state in self.made.values():
            extra = np.clip(idle[..., 3] - state[..., 3], 0, None)
            half = arrow.master[0] // 2
            self.assertGreater(extra[:, half:].sum(), 2 * extra[:, :half].sum() if arrow.name == "scrlldwn" else extra[:, :half].sum())
            self.assertLess(idle[(state[..., 3] == 0) & (idle[..., 3] > 0)][:, :3].max(), 1)

    def test_no_other_tool_writes_these_parts(self) -> None:
        for arrow in b.ARROWS:
            for end in b.STATES.values():
                self.assertEqual(fit.SCROLL_ARROWS[f"plate.{arrow.name}{end}"], "scroll_arrow_build")


if __name__ == "__main__":
    unittest.main()
