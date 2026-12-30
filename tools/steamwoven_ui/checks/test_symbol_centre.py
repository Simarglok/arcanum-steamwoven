"""ARC-UI-4263: symbol_centre.py on synthetic pictures only (needs numpy, scipy and Pillow: the private venv of `schematic.py`; skipped without them)."""
from __future__ import annotations

import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

try:
    import numpy as np
    from PIL import Image
except ImportError:  # the system python has neither
    np = None

from tools.steamwoven_ui.controls import button_kit
from tools.steamwoven_ui.checks import centring_check
from tools.steamwoven_ui.shared import pngio

UNITS, MASTER = button_kit.UNITS, button_kit.MASTER
OLIVE = (52, 48, 20)


def painted(seed: int) -> "tuple[np.ndarray, np.ndarray]":
    """(colours, mask) of a made-up symbol of 34 x 34 cells: a lopsided shape of flat cells, a checker in half of it."""
    rng = np.random.default_rng(seed)
    ys, xs = np.mgrid[0:UNITS, 0:UNITS]
    cx, cy = rng.uniform(13, 20, 2)
    mask = (np.abs(xs - cx) + 0.7 * np.abs(ys - cy) < 8) | ((np.abs(xs - cx - 3) < 3) & (np.abs(ys - cy) < 9))
    colours = np.array([(170, 120, 40), (210, 170, 80), (110, 60, 20)])[rng.integers(0, 3, (UNITS, UNITS))]
    checker = ((xs + ys) % 2 == 0) & (xs > cx)
    colours[checker] = (190, 40, 20)
    return colours.astype(float), mask


def frame_of(colours, mask):
    frame = np.zeros((UNITS, UNITS, 4))
    frame[...] = (*OLIVE, 255)
    frame[:2] = frame[-2:] = frame[:, :2] = frame[:, -2:] = (120, 90, 30, 255)
    frame[mask, :3] = colours[mask]
    return frame


def layer_of(colours, mask, shift=(0.0, 0.0), pixels=MASTER):
    """The symbol as a layer of `pixels`, moved by `shift` units: each pixel takes the cells by the exact share of it they cover."""
    def shares(moved):
        low, cell = np.arange(pixels)[:, None] * UNITS / pixels, np.arange(UNITS)[None, :] + moved
        return np.clip(np.minimum(low + UNITS / pixels, cell + 1) - np.maximum(low, cell), 0, None) * pixels / UNITS
    down, across = shares(shift[1]), shares(shift[0])
    cover = down @ mask.astype(float) @ across.T
    colour = [down @ (colours[..., k] * mask) @ across.T / np.maximum(cover, 1e-9) for k in range(3)]
    return np.round(np.dstack([*colour, cover * 255]))


def save(path: Path, picture) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.clip(picture, 0, 255).astype(np.uint8), "RGBA").save(path)


@unittest.skipIf(np is None, "numpy, scipy and Pillow are needed (private venv)")
class SymbolCentreTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        for k, b in enumerate(button_kit.BUTTONS):
            for folder, seed in ((b.folder, k), (b.on_folder, 10 + k)):
                save(self.root / "frames" / folder / "f0.png", frame_of(*painted(seed)))
        self.button = button_kit.BUTTONS[0]
        self.glyph = f"glyph.{self.button.name}"

    def layers(self, shift=(0.0, 0.0), step_shift=None, seed=0):
        """The layer the rule makes of made-up symbol `seed`, moved by `shift` units, at the full size and baked at x2-3."""
        from tools.steamwoven_ui.checks import symbol_centre as s
        whole = s.symbols()[f"glyph.{button_kit.BUTTONS[seed].name}"]
        rule = s.rule_layer(self.root / "frames", whole)
        from tools.steamwoven_ui.kit import bake
        total = s.summed(s.finer(s.tab_render_check.premultiplied(rule)))
        for step, by in (("x1", shift), ("x2-3", step_shift or shift)):
            picture = rule
            if by != (0.0, 0.0):
                moved = np.clip(s.cell_means(total, np.arange(MASTER), np.arange(MASTER), (MASTER, MASTER), (by[0] * MASTER / UNITS, by[1] * MASTER / UNITS)), 0, 255)
                picture = np.round(np.dstack([moved[..., :3] * 255 / np.maximum(moved[..., 3:], 1), moved[..., 3]]))
            path = self.root / "baked" / step / f"{self.glyph}.png"
            save(path, picture)
            pngio.write(path, bake.resample(pngio.read(path), step))

    def rows(self, dx=0.0, scale=2.4, glyphs=None, art=None):
        from tools.steamwoven_ui.checks import symbol_centre
        side = UNITS * scale
        kit = [{"label": name, "x": 100.4 + dx * scale, "y": 4.8, "w": side, "h": side} for name in (glyphs if glyphs is not None else [self.glyph])]
        capture = {"schema": 1, "window": "play", "size": [2560, 1440], "step": "x2-3", "kit": kit, "art": [{"label": art or f"art {self.button.art} #2", "x": 100.4, "y": 4.8, "w": side, "h": side}]}
        table = {self.glyph: symbol_centre.symbols()[self.glyph]}
        return symbol_centre.rows([capture], self.root / "baked", self.root / "frames", table)

    def test_a_known_shift_is_read_inside_the_stated_bound(self):
        from tools.steamwoven_ui.checks import symbol_centre as s
        self.assertLess(s.BOUND_UNITS, centring_check.LIMIT / 2)
        rng = np.random.default_rng(4263)
        plate = frame_of(np.zeros((UNITS, UNITS, 3)), np.zeros((UNITS, UNITS), dtype=bool))
        own = np.zeros((UNITS, UNITS), dtype=bool)
        own[2:-2, 2:-2] = True
        for seed in range(8):
            shift = rng.uniform(-0.2, 0.2, 2)
            found = s.symbol_shift(layer_of(*painted(seed), shift), plate, frame_of(*painted(seed)), own)
            for k in range(2):
                self.assertAlmostEqual(shift[k], found[k], delta=s.BOUND_UNITS, msg=f"seed {seed} axis {k}")

    def test_a_centred_symbol_passes_and_one_006_units_off_fails(self):
        self.layers()
        row, = self.rows()
        self.assertTrue(row.passed, row)
        self.assertEqual(("play", self.glyph, "2560x1440"), (row.window, row.part, row.size))
        for scale in (1.28, 1.8, 2.4):           # drawn off its place
            row, = self.rows(dx=0.08, scale=scale)
            self.assertFalse(row.passed, row)
            self.assertAlmostEqual(0.08, row.placement[0], places=6)
        self.layers(shift=(0.0, 0.08))           # painted off its place
        row, = self.rows()
        self.assertFalse(row.passed, row)
        self.assertAlmostEqual(0.0, row.placement[1], places=6)
        self.assertAlmostEqual(0.08, row.offset[1], delta=0.012)

    def test_006_units_off_fails_every_way_on_the_layer_and_on_the_place(self):
        from tools.steamwoven_ui.checks import symbol_centre as s
        self.layers()
        self.assertFalse(self.rows(dx=0.06)[0].passed)
        self.assertFalse(self.rows(dx=-0.06)[0].passed)
        for shift in ((0.06, 0.0), (-0.06, 0.0), (0.0, 0.06), (0.0, -0.06)):
            self.layers(shift=shift)
            row, = self.rows()
            self.assertFalse(row.passed, row)
            for k in range(2):
                self.assertAlmostEqual(shift[k], row.offset[k], delta=s.BOUND_UNITS, msg=str(shift))

    def test_the_rules_layer_is_the_kit_tools(self):
        from tools.steamwoven_ui.checks import symbol_centre as s
        for b in button_kit.BUTTONS[:1]:
            for k in (1, 2):
                save(self.root / "frames" / b.folder / f"f{k}.png", frame_of(*painted(20 + k)))
            made = button_kit.build_parts(self.root / "frames", "crisp", None, {b.name})
            for glyph in (f"glyph.{b.name}", f"glyph.{b.name}_lit"):
                self.assertTrue(np.array_equal(s.array(made[glyph]), s.rule_layer(self.root / "frames", s.symbols()[glyph])), glyph)

    def test_a_rule_that_puts_the_symbol_off_the_originals_place_is_no_reference(self):
        from unittest import mock
        from tools.steamwoven_ui.checks import symbol_centre as s
        self.layers(shift=(0.2, 0.0))
        moved = s.tab_render_check.read(self.root / "baked" / "x1" / f"{self.glyph}.png")
        with mock.patch.object(s, "rule_layer", lambda frames, symbol: moved):
            row, = self.rows()
        self.assertFalse(row.passed)
        self.assertIn("rule itself", row.note)

    def test_the_strips_four_signs_have_a_wider_limit_of_their_own(self):
        from unittest import mock
        from tools.steamwoven_ui.strips import strip_details
        from tools.steamwoven_ui.checks import symbol_centre as s
        self.layers()
        for signs, off, stands in (({self.button.name: None}, 0.3, True), ({self.button.name: None}, 0.5, False), ({}, 0.3, False)):
            with self.subTest(signs=signs, off=off), mock.patch.object(strip_details, "SIGNS", signs), mock.patch.object(s, "symbol_shift", lambda *_: (off, 0.0)), \
                    mock.patch.object(s, "rule_layer", lambda frames, symbol: s.tab_render_check.read(self.root / "baked" / "x1" / f"{self.glyph}.png")):
                row, = self.rows()
                self.assertEqual(stands, "rule itself" not in row.note)

    def test_a_step_baked_off_its_place_fails(self):
        self.layers(step_shift=(0.1, 0.0))
        row, = self.rows()
        self.assertFalse(row.passed)
        self.assertAlmostEqual(0.1, row.offset[0], delta=0.012)

    def test_what_cannot_be_measured_fails_with_its_reason(self):
        self.layers(seed=3)                      # the layer holds another symbol
        self.assertIn("symbol", self.rows()[0].note)
        self.assertFalse(self.rows()[0].passed)
        self.layers()
        self.assertIn("no reference", self.rows(art="art 1")[0].note)
        missing = self.rows(glyphs=[])
        self.assertEqual({"missing", "symbol"}, {r.state for r in missing})      # the art stands with no symbol over it; the layer alone is still measured
        self.assertFalse(next(r for r in missing if r.state == "missing").passed)
        save(self.root / "baked" / "x2-3" / "glyph.new.png", layer_of(*painted(1), pixels=80))
        self.assertIn("does not know", next(r for r in self.rows(glyphs=[self.glyph, "glyph.new"]) if r.part == "glyph.new").note)
        save(self.root / "baked" / "x2-3" / "glyph.new.png", np.zeros((80, 80, 4)))
        self.assertEqual([self.glyph], [r.part for r in self.rows(glyphs=[self.glyph, "glyph.new"])])   # an empty layer: the symbol is in the plate

    def test_the_covers_of_empty_slots_are_no_symbols(self):
        import re
        from tools.steamwoven_ui.checks import symbol_centre
        source = (Path(__file__).resolve().parents[3] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        block = source[source.index("SlotCovers { get; }"):]
        self.assertEqual(symbol_centre.SLOT_COVERS, set(re.findall(r'\[\d+\] = "(glyph\.\w+)"', block[:block.index("};")])))
        arts = source[source.index("MapMarkers { get; }"):]
        self.assertEqual(symbol_centre.MAP_MARKERS, set(re.findall(r'"(glyph\.\w+)"', arts[:arts.index("};")])))
        self.layers()
        cover = min(symbol_centre.SLOT_COVERS)
        for glyph in (cover, "glyph.cvr_new"):
            save(self.root / "baked" / "x2-3" / f"{glyph}.png", layer_of(*painted(1), pixels=80))
        self.assertEqual([self.glyph], [r.part for r in self.rows(glyphs=[self.glyph, cover])])
        self.assertIn("does not know", next(r for r in self.rows(glyphs=[self.glyph, "glyph.cvr_new"]) if r.part == "glyph.cvr_new").note)

    def test_the_symbols_are_those_the_composer_names(self):
        import re
        from tools.steamwoven_ui.checks import symbol_centre
        source = (Path(__file__).resolve().parents[3] / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        block = source[source.index("ButtonGlyphs { get; }"):source.index("SharedArtGlyphs { get; }")]
        named = {name: int(art) for art, name in re.findall(r'\[(\d+)\] = "(glyph\.\w+)"', block)}
        known = symbol_centre.symbols()
        self.assertEqual(14, len(named))
        for name, art in named.items():
            self.assertIn(art, known[name].arts, name)
        self.assertEqual(3, sum(s.stand != (0.0, 0.0) for s in known.values()))

    def test_the_command_reports_the_symbols(self):
        self.layers(shift=(0.3, 0.0))
        captures = self.root / "captures"
        captures.mkdir()
        side = UNITS * 2.4
        at = {"x": 10.0, "y": 5.0, "w": side, "h": side, "shift": [0, 0]}
        (captures / "play.json").write_text(json.dumps({"schema": 1, "window": "play", "size": [2560, 1440], "step": "x2-3", "kit": [{"label": f"plate.{self.button.name}", **at}, {"label": self.glyph, **at}], "art": [{"label": f"art {self.button.art}", **at}]}))
        save(self.root / "baked" / "x2-3" / f"plate.{self.button.name}.png", np.full((80, 80, 4), 255.0))
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = centring_check.main([str(captures), "--kit", str(self.root / "baked"), "--symbols", str(self.root / "frames"), "--out", str(self.root / "table.md")])
        self.assertEqual(1, code)
        self.assertRegex(out.getvalue(), rf"play {self.glyph} \(symbol\) 2560x1440: 0\.\d+ units off")
        self.assertIn("# Symbols over button faces", (self.root / "table.md").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
