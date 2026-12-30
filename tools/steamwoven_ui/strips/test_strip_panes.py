"""Tests of strip_panes.py (ARC-UI-5803) on synthetic arts; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import re
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.shared import fit  # noqa: E402
from tools.steamwoven_ui.strips import iron_panes as ip, strip_panes as sp  # noqa: E402
from tools.steamwoven_ui.controls import popup_kit  # noqa: E402

IRON, BRASS = np.array([46.0, 44.0, 47.0]), np.array([150.0, 115.0, 50.0])


def synthetic(name: str) -> np.ndarray:
    """An art with every detail at its place in one flat colour."""
    pane, (w, h) = sp.PANES[name], sp.UNITS
    y, x = np.mgrid[:h, :w] + 0.5
    art = np.dstack((np.full((h, w, 3), IRON), np.full((h, w), 255.0)))
    for shapes, field in zip(pane.brasses, pane.fields):
        art[sp.depth_of(shapes, x, y) > 0, :3] = BRASS
        art[sp.rim_of(field, x, y) < 0, :3] = 6
    for at in (*pane.rings, *pane.sockets, *pane.domes):
        art[np.hypot(x - at.x, y - at.y) < at.outer, :3] = BRASS
    for a, b, c, d in pane.wells:
        art[b:d, a:c, :3] = IRON * 0.8
    return art


class StripPaneTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        random = np.random.default_rng(3)
        forge, fine = random.normal(0, 0.05, (448, 1664)), random.normal(0, 4, sp.SIZE[::-1])
        cls.pictures = {name: sp.pane_picture(name, synthetic(name), forge, fine, Path("/nowhere")) for name in (sp.NOTE, sp.SKILL, sp.ORDER, sp.SPELL)}
        cls.ring = sp.ring_part(synthetic(sp.NOTE), fine)
        cls.x, cls.y = ip.grid(sp.SIZE, sp.UNITS)

    def test_a_pane_is_opaque_and_of_the_manifests_size(self) -> None:
        for name, picture in self.pictures.items():
            self.assertEqual(picture.shape, (*sp.SIZE[::-1], 4), name)
            self.assertTrue((picture[..., 3] == 255).all(), name)

    def test_the_text_field_is_black_at_the_originals_place(self) -> None:
        for name, picture in self.pictures.items():
            a, b, c, d = sp.PANES[name].fields[0][:4]
            inside = (self.x > a + 1) & (self.x < c - 1) & (self.y > b + 1) & (self.y < d - 1)
            self.assertLess(np.abs(picture[inside][:, :3] - 6).max(), 1.5, name)
            above = (self.x > a + 60) & (self.x < c - 60) & (self.y > b - 1.6) & (self.y < b - 0.6)
            brass = picture[above][:, :3].mean(0)
            self.assertGreater(brass[0] - brass[2], 30, name)

    def test_the_wells_of_the_round_buttons_hold_no_ring(self) -> None:
        picture = self.pictures[sp.NOTE]
        self.assertEqual(len(sp.PANES[sp.NOTE].sockets), 3)
        for at in sp.PANES[sp.NOTE].sockets:
            radius = np.hypot(self.x - at.x, self.y - at.y)
            self.assertLess(np.abs(picture[radius < ip.SOCKET - 0.5][:, :3] - ip.BLACK).max(), 1.5)
            around = picture[(radius > ip.SOCKET + 1) & (radius < ip.SOCKET + 2) & (self.y > 60)][:, :3]
            self.assertLess((around[:, 0] - around[:, 2]).mean(), 20, "iron, no brass, round the well")

    def test_the_rings_shadow_lies_on_the_pane_to_the_lower_right(self) -> None:
        picture, at = self.pictures[sp.NOTE], sp.PANES[sp.NOTE].sockets[1]
        luma = picture[..., :3].mean(2)
        far, turn = np.hypot(self.x - at.x, self.y - at.y), np.arctan2(self.y - at.y, self.x - at.x)
        band = (far > at.outer + 0.2) & (far < at.outer + 1.2)
        self.assertLess(luma[band & (np.abs(turn - np.pi / 4) < 0.5)].mean(), 0.7 * luma[band & (np.abs(turn + 3 * np.pi / 4) < 0.5)].mean())

    def test_the_ring_part_is_an_even_circle_about_its_canvas(self) -> None:
        ring = self.ring
        self.assertEqual(ring.shape, (sp.RING_SIZE, sp.RING_SIZE, 4))
        rows, columns = np.nonzero(ring[..., 3] > 127)
        self.assertAlmostEqual((rows.min() + rows.max() + 1) / 2, sp.RING_SIZE / 2, delta=0.6)
        self.assertAlmostEqual((columns.min() + columns.max() + 1) / 2, sp.RING_SIZE / 2, delta=0.6)
        self.assertEqual(ring[sp.RING_SIZE // 2, sp.RING_SIZE // 2, 3], 0)

    def test_the_small_rings_stand_about_the_originals_middles(self) -> None:
        for at in sp.PANES[sp.NOTE].rings:
            radius = np.hypot(self.x - at.x, self.y - at.y)
            self.assertLess(self.pictures[sp.NOTE][radius < at.dome - 0.5][:, :3].max(), 12)

    def test_the_viewer_lays_the_rings_at_the_same_middles(self) -> None:
        source = (Path(sp.__file__).resolve().parents[3] / "src/Arcanum.Presentation/Hud/StripPaneParts.cs").read_text(encoding="utf-8")
        for ring, middles, corners in (("BigRing", sp.PANES[sp.NOTE].sockets, ((85, 57), (200, 58), (315, 58))), ("SmallRing", sp.PANES[sp.NOTE].rings, ((17, 17), (17, 44), (17, 71)))):
            found = re.search(ring + r" \{ get; \} = \(([\d.]+), ([\d.]+)\);", source)
            for at, (x, y) in zip(middles, corners):
                self.assertAlmostEqual(x + float(found[1]), at.x, delta=0.005)
                self.assertAlmostEqual(y + float(found[2]), at.y, delta=0.005)

    def test_a_spells_icon_stands_in_the_middle_of_its_well(self) -> None:
        source = (Path(sp.__file__).resolve().parents[3] / "src/Arcanum.Presentation/Hud/SpellPane.cs").read_text(encoding="utf-8")
        xs = [int(v) for v in re.search(r"SpellButtonX \{ get; \} = \[([\d, ]+)\]", source)[1].split(",")]
        left, top, y, side = (int(re.search(name + r" = (\d+)", source)[1]) for name in ("BackgroundX", "BackgroundY", "SpellButtonY", "SpellButtonSize"))
        self.assertEqual([(x - left + side / 2, y - top + side / 2, side) for x in xs],
                         [((a + c) / 2, (b + d) / 2, c - a - 2 * sp.SUNK) for a, b, c, d in sp.PANES[sp.SPELL].wells])

    def test_a_skills_plate_stands_in_the_middle_of_its_well(self) -> None:
        root = Path(sp.__file__).resolve().parents[3] / "src/Arcanum.Presentation/Hud"
        source = (root / "SkillPane.cs").read_text(encoding="utf-8")
        xs = [int(v) for v in re.search(r"ButtonX \{ get; \} = \[([\d, ]+)\]", source)[1].split(",")]
        left, top, y = (int(re.search(name + r" = (\d+)", source)[1]) for name in ("BackgroundX", "BackgroundY", "ButtonY"))
        # The icon's last 2 units are its own shadow, so its plate is 30 units wide.
        self.assertEqual([(x - left + 15, y - top + 16) for x in xs], [((a + c) / 2, (b + d) / 2) for a, b, c, d in sp.PANES[sp.SKILL].wells])

    def test_the_iron_under_the_spell_panes_bar_is_the_originals(self) -> None:
        parts, shades = sp.hidden_by(sp.PANES[sp.SPELL])
        self.assertTrue((parts | shades)[102, 20:390].all())
        self.assertFalse((parts | shades)[103:105, 20:390].any())

    def test_the_iron_between_the_college_rings_is_the_originals(self) -> None:
        parts, shades = sp.hidden_by(sp.PANES[sp.SPELL])
        gy, gx = np.mgrid[:sp.UNITS[1], :sp.UNITS[0]] + 0.5
        free = np.minimum.reduce([np.hypot(gx - at.x, gy - at.y) for at in sp.PANES[sp.SPELL].domes]) > 12.5
        self.assertFalse((parts | shades)[free & (gy < 33) & (gx > 5) & (gx < 405)].any())

    def test_a_college_ring_has_a_worked_surface_of_its_own(self) -> None:
        # On an even ring of the original the form and the wear are the tool's: dark edges, a bright line, and no two rings alike.
        picture, rings = self.pictures[sp.SPELL][..., :3] @ ip.ts.LUMA, sp.PANES[sp.SPELL].domes
        middle, edge, marks = [], [], []
        for at in rings[4:7]:
            radius, angle = np.hypot(self.x - at.x, self.y - at.y), np.arctan2(self.y - at.y, self.x - at.x)
            middle.append(picture[np.abs(radius - 11.2) < 0.2].mean())
            edge.append(picture[np.abs(radius - 11.85) < 0.12].mean())
            marks.append([picture[(np.abs(radius - 11.0) < 0.5) & (np.abs(angle - turn) < 0.08)].mean() for turn in np.arange(-3, 3, 0.2)])
        self.assertGreater(min(middle), 1.2 * max(edge))
        self.assertLess(np.corrcoef(marks[0], marks[1])[0, 1], 0.95)

    def test_a_missing_art_is_named(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaises(sp.PaneError):
                sp.original(Path(folder), sp.PANES[sp.NOTE])
            with self.assertRaises(sp.PaneError):
                sp.build(Path(folder), Path(folder) / "out")

    def test_no_other_tool_writes_the_parts(self) -> None:
        for part in (*sp.PANES, sp.RING):
            self.assertEqual(fit.BOTTOM_STRIP_PARTS[part], "strip_panes")
            self.assertNotIn(part, popup_kit.BY_ID)


if __name__ == "__main__":
    unittest.main()
