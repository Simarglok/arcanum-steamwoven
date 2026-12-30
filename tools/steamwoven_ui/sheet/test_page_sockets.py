"""ARC-DEV-6109: the well of the schemes tab in a synthetic sheet; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
from tools.steamwoven_ui.sheet import page_sockets as ps  # noqa: E402

VIEW = "internal static readonly Vector2 SchemesTabFaceShift = new({}f, {}f);"


def sheet(left: int = 2708, top: int = 69, side: int = 125, spots: bool = True) -> np.ndarray:
    """Wood with the black well at whole px, and beside it dark grain (never quite black) and a small black knot."""
    picture = np.random.default_rng(3).integers(18, 60, (260, 2880, 3)).astype(np.uint8)
    if spots:
        picture[60:75, 2835:2849] = 8                       # 24 in all: dark wood, under the old bound of 40
        picture[190:204, 2694:2705] = 5
        picture[100:110, 2838:2846] = 0                     # black, but a spot of its own
        picture[top + 20:top + 60, left + side:left + side + 9] = 9      # grain that touches the well
    picture[top:top + side, left:left + side] = 0
    return picture


class WellTests(unittest.TestCase):
    def shift(self, picture: np.ndarray) -> tuple[float, float]:
        with tempfile.TemporaryDirectory() as folder:
            Image.fromarray(picture).save(Path(folder) / "backdrop.char_maint.png")
            return ps.tab_568(Path(folder))

    def test_dark_wood_beside_the_well_does_not_move_it(self) -> None:
        for left, top in ((2708, 69), (2712, 72)):
            for spots in (False, True):
                found = self.shift(sheet(left, top, spots=spots))
                for own, want in zip(found, ((left + 62.5) / 3.6 - 770, (top + 62.5) / 3.6 - 37)):
                    self.assertAlmostEqual(own, want, delta=0.05)

    def test_a_sheet_without_the_well_or_with_a_button_painted_over_it_is_an_error(self) -> None:
        covered = sheet()
        covered[75:190, 2712:2830] = 120
        for picture in (np.full((260, 2880, 3), 40, np.uint8), covered):
            with self.assertRaises(ps.WellError):
                self.shift(picture)

    def test_a_shift_off_the_well_is_named_with_the_line_for_the_code(self) -> None:
        self.assertIsNone(ps.tab_finding((-0.42, -0.47), VIEW.format("-0.42", "-0.47")))
        self.assertIn("0.09 units off; the line for the code: SchemesTabFaceShift = new(-0.42f, -0.47f);", ps.tab_finding((-0.42, -0.47), VIEW.format("-0.33", "-0.47")))
        self.assertIn("source None", ps.tab_finding((-0.42, -0.47), "no such line"))

    def test_the_check_exits_by_the_result(self) -> None:
        view = (ps.SRC.parents[1] / "Arcanum.Godot/Character/AreaCharacterSheetArtView.cs").read_text(encoding="utf-8")
        with mock.patch.object(ps, "sockets", return_value={art: (*at, 12.5) for art, at in ps.source_table().items()}):
            own = tuple(float(v) for v in ps.re.search(r"SchemesTabFaceShift = new\((-?[\d.]+)f, (-?[\d.]+)f\)", view).groups())
            for tab, code in ((own, 0), ((own[0] - 0.1, own[1]), 1), (ps.WellError("none"), 1)):
                with mock.patch.object(ps, "tab_568", side_effect=[tab]), contextlib.redirect_stdout(io.StringIO()):
                    self.assertEqual(ps.main(["--masters", "unused", "--check"]), code)

    def test_a_missing_well_does_not_hide_a_moved_socket(self) -> None:
        moved = {art: (x + (0.1 if art == 302 else 0), y, 12.5) for art, (x, y) in ps.source_table().items()}
        with mock.patch.object(ps, "sockets", return_value=moved), mock.patch.object(ps, "tab_568", side_effect=ps.WellError("no black well")), contextlib.redirect_stdout(io.StringIO()) as out:
            self.assertEqual(ps.main(["--masters", "unused", "--check"]), 1)
        self.assertIn("MISMATCH art 302", out.getvalue())
        self.assertIn("no black well", out.getvalue())


if __name__ == "__main__":
    unittest.main()
