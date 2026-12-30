"""ARC-UI-5977: tests of scroll_arrow_build.py on synthetic pictures; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest import mock

import numpy as np
from PIL import Image

from tools.steamwoven_ui.shared import fit
from tools.steamwoven_ui.schematics import scroll_arrow_build as b

GOLD, BROWN, DARK, GREEN = (150, 105, 50), (75, 50, 25), (35, 24, 14), (60, 95, 5)
PANES = {"idle": (25, 40, 3), "pressed": GREEN, "hover": (90, 150, 10)}


def frame(arrow: b.Arrow, green: tuple[int, int, int] = GREEN) -> np.ndarray:
    """An original's frame: a triangle in the arrow's place, its bevel gold at the left and the top, brown elsewhere, green inside."""
    x, y = b.grid((arrow.units[0] * b.FINE, arrow.units[1] * b.FINE), arrow.units)
    metal, pane = b.basis(arrow, x, y, 0)
    colours = np.array([DARK if band == 0 else GOLD if side in ("left", "top") else BROWN for band in range(2) for side in arrow.sides for _ in range(b.KNOTS)], float)
    small = b.by_pixel(metal @ colours + pane[..., :1] * np.array(green, float), arrow.units)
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

    def test_each_state_gets_the_glass_of_its_own_frame(self) -> None:
        for arrow in b.ARROWS:
            _, glass = b.fitted(arrow, [frame(arrow, PANES[state]) for state in b.STATES])
            for colours, state in zip(glass, b.STATES, strict=True):
                np.testing.assert_allclose(colours[0], PANES[state], atol=6, err_msg=f"{arrow.name} {state}")

    def test_build_writes_each_state_from_its_own_frame(self) -> None:
        sheets = {f"plate.{arrow.name}{end}": SimpleNamespace(data=sheet(arrow).astype(np.uint8).tobytes()) for arrow in b.ARROWS for end in b.STATES.values()}
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(b.small_kit, "codex_parts", return_value=(sheets, {})):
            root = Path(folder)
            for arrow in b.ARROWS:
                button = b.small_kit.button_named(arrow.name)
                (root / "census" / "frames" / arrow.folder).mkdir(parents=True)
                for state, green in PANES.items():
                    Image.fromarray(np.rint(frame(arrow, green)).astype(np.uint8), "RGBA").save(root / "census" / "frames" / arrow.folder / f"f{button.frames[state]}.png")
            paths = {path.stem: np.asarray(Image.open(path), float) for path in b.build(root, root / "out")}
            for arrow in b.ARROWS:
                for state, end in b.STATES.items():
                    seen = b.zones(arrow, paths[f"plate.{arrow.name}{end}"])["glass"]
                    self.assertAlmostEqual(seen, np.array(PANES[state]) @ b.LUMA, delta=12, msg=f"{arrow.name} {state}")

    def test_small_kit_writes_none_of_these_parts_wherever_its_output_goes(self) -> None:
        idents = [f"plate.{arrow.name}{end}" for arrow in b.ARROWS for end in b.STATES.values()]
        parts = {ident: b.small_kit.Image.blank(4, 4) for ident in idents}
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(b.small_kit, "build_parts", return_value=(parts, {})), contextlib.redirect_stdout(io.StringIO()):
            args = SimpleNamespace(local_root=Path(folder), out=Path(folder) / "masters", only="scrllup,scrlldwn", dry_run=False)
            self.assertEqual(b.small_kit.cmd_build(args), 0)
            self.assertEqual(list((Path(folder) / "masters").glob("*.png")), [])

    def test_fit_knows_the_one_writer(self) -> None:
        for arrow in b.ARROWS:
            for end in b.STATES.values():
                self.assertEqual(fit.SCROLL_ARROWS[f"plate.{arrow.name}{end}"], "scroll_arrow_build")


if __name__ == "__main__":
    unittest.main()
