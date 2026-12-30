"""ARC-UI-6367: an item picture from its twin (`item_twin.py`) on synthetic daggers; no game data."""
from __future__ import annotations

import contextlib
import io
import math
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
import numpy as np  # noqa: E402
from PIL import Image, ImageDraw  # noqa: E402

from tools.steamwoven_ui.items import item_batch, item_core as core, item_twin as twin  # noqa: E402
from tools.steamwoven_ui.items.item_source import Row  # noqa: E402

SIZE = (24, 70)                         # units of the twin: a dagger that stands, its guard longer on the right


def dagger(guard=(3, 20), light=0.0) -> np.ndarray:
    """The accepted picture of the twin, `core.K` px a unit; `light` moves its highlight across the blade."""
    k = core.K * 4
    image = Image.new("RGBA", (SIZE[0] * k, SIZE[1] * k), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    at = lambda *points: [(x * k, y * k) for x, y in points]
    draw.polygon(at((8, 24), (14, 24), (13, 60), (11, 68), (9, 60)), fill=(120, 120, 126, 255))
    draw.polygon(at((9 + light, 24), (10.5 + light, 24), (10.5 + light, 58), (9.6 + light, 58)), fill=(220, 220, 226, 255))
    draw.rectangle(at((guard[0], 20), (guard[1], 24)), fill=(180, 130, 50, 255))
    draw.rectangle(at((9, 7), (13, 20)), fill=(110, 70, 35, 255))
    draw.ellipse(at((7.5, 1), (14.5, 8)), fill=(170, 30, 25, 255))
    fine = np.asarray(image, float)
    noise = np.random.default_rng(3).normal(0, 9, (SIZE[1] * core.K, SIZE[0] * core.K, 1))
    out = core.boxed(fine, 4)
    out[..., :3] = np.clip(out[..., :3] + noise * (out[..., 3:] > 0), 0, 255)
    return out


def small(picture: np.ndarray) -> np.ndarray:
    """The game's picture of it: one px a unit, no half-seen pixels."""
    out = core.boxed(picture, core.K)
    out[..., 3] = np.where(out[..., 3] > 127, 255, 0)
    out[out[..., 3] == 0] = 0
    return out


def turned(picture: np.ndarray, corners, size) -> tuple[np.ndarray, np.ndarray]:
    matrix = twin.homography(SIZE, np.array(corners, float))
    drawn = twin.average(core.premultiplied(picture), core.K, matrix, size[::-1], core.K, 2)
    return np.clip(core.straight(drawn), 0, 255), matrix


def slanting(mirrored=False, scale=0.9, angle=35.0):
    a = math.radians(angle)
    w, h = SIZE
    points = np.array(((0, 0), (w, 0), (w, h), (0, h)), float) - (w / 2, h / 2)
    points[:, 0] *= -1 if mirrored else 1
    return points @ np.array([[math.cos(a), math.sin(a)], [-math.sin(a), math.cos(a)]]) * scale + (30, 34)


class Turn(unittest.TestCase):
    def test_corners_go_where_they_are_sent(self):
        corners = np.array(((3, 4), (30, 2), (33, 60), (1, 50)), float)
        matrix = twin.homography(SIZE, corners)
        np.testing.assert_allclose(twin.moved(matrix, np.array(((0, 0), (SIZE[0], 0), SIZE, (0, SIZE[1])), float)), corners, atol=1e-6)

    def test_a_turned_and_a_mirrored_twin_are_found(self):
        source = dagger()
        for mirrored in (False, True):
            wanted, real = turned(source, slanting(mirrored), (60, 68))
            found = twin.fit(small(source), small(wanted), angles=8)
            result = twin.measure(small(source), small(wanted), found)
            self.assertEqual(result["gates"], [], result)
            self.assertEqual(result["numbers"]["mirrored"], mirrored)
            ends = np.array(((11, 68), (11, 1), (3, 22), (20, 22)), float)
            self.assertLess(np.abs(twin.moved(found, ends) - twin.moved(real, ends)).max(), 1.5)

    def test_another_drawing_is_refused(self):
        wanted, _ = turned(dagger(guard=(8, 14)), slanting(), (60, 68))
        source = dagger(guard=(0, 24))
        source[: 24 * core.K] = np.roll(source[: 24 * core.K], 5 * core.K, 1)
        result = twin.measure(small(source), small(wanted), twin.fit(small(source), small(wanted), angles=8))
        self.assertTrue(result["gates"], result)


    def test_each_limit_refuses_alone(self):
        source = small(dagger())
        alone = lambda wanted, matrix: twin.measure(source, wanted, matrix)["gates"]
        self.assertEqual(alone(source, np.eye(3)), [])
        for name, wrong, word in (("overlap", 2.0, "overlap"), ("outline_p95", -1.0, "outline")):
            with mock.patch.dict(twin.SAME, {name: wrong}):
                gates = alone(source, np.eye(3))
            self.assertEqual(len(gates), 1, gates)
            self.assertIn(word, gates[0])
        corners = np.array(((0, 0), (SIZE[0], 0), SIZE, (0, SIZE[1])), float)
        bent = twin.homography(SIZE, corners + ((7, 0), (-7, 0), (0, 0), (0, 0)))         # the pommel far, the point near
        gates = alone(small(turned(dagger(), corners + ((7, 0), (-7, 0), (0, 0), (0, 0)), SIZE)[0]), bent)
        self.assertEqual(len(gates), 1, gates)
        self.assertIn("far side", gates[0])


class Light(unittest.TestCase):
    def test_the_picture_takes_the_light_of_the_wanted_original(self):
        wanted, matrix = turned(dagger(light=2.6), slanting(), (60, 68))
        made, result = twin.make(dagger(light=0.0), core.K, matrix, small(wanted))
        self.assertEqual(result["gates"], [], result)
        across = twin.moved(matrix, np.array(((9.6, 40), (12.4, 40)), float)) * core.K
        lum = made[..., :3] @ core.LUM
        old, new = (lum[int(y) - 3:int(y) + 4, int(x) - 3:int(x) + 4].mean() for x, y in across)
        self.assertGreater(new, old + 20)

    def test_a_lit_place_does_not_turn_black(self):
        master = np.zeros((80, 80, 4))
        master[..., 3] = 255
        master[..., :3] = 20
        master[:, 36:44, :3] = 250                          # a sharp highlight of the twin
        wanted = np.full((20, 20, 4), 60.0)
        wanted[..., 3] = 255
        lit = twin.relight(master, wanted, 1.5)
        self.assertGreaterEqual((lit[..., :3] @ core.LUM).min(), 60 * twin.FLOOR - 1)
        self.assertEqual(twin.went_dark(lit, wanted), 0)
        self.assertGreater(twin.went_dark(np.where(np.arange(4) < 3, 0.0, master), wanted), twin.WENT_DARK)

    def test_brown_in_the_shade_gets_no_violet(self):
        master = np.full((40, 40, 4), 255.0)
        master[..., :3] = (40, 20, 90)
        wanted = np.full((10, 10, 4), 255.0)
        wanted[..., :3] = (75, 45, 14)
        cold = twin.without_cold(master, wanted)
        self.assertEqual(cold[..., 2].max(), 0)                         # the original's lean (14 - 75) under a red of 40 leaves no blue


class Ends(unittest.TestCase):
    def test_a_guard_that_sticks_out_a_little_is_brought_in_and_a_cut_item_stays_cut(self):
        source = dagger()
        near = np.eye(3)
        near[0, 2] = -3.6                                   # the guard's left end 0.6 units outside
        inside = twin._inside(source, core.K, near, SIZE)
        self.assertGreaterEqual(twin.moved(inside, np.array([[3.0, 22.0]]))[0, 0], 0)
        far = np.eye(3)
        far[0, 2] = -8.0
        np.testing.assert_allclose(twin._inside(source, core.K, far, SIZE), far)


    def test_the_last_touch_puts_a_shifted_picture_back(self):
        source = dagger()
        off = np.eye(3)
        off[0, 2], off[1, 2] = 0.9, -0.8
        back = twin.settle(source, core.K, off, small(source))
        self.assertLess(np.abs(back[:2, 2] + (back[:2, :2] - np.eye(2)) @ np.array(SIZE) / 2).max(), 0.35)


class Command(unittest.TestCase):
    def run_command(self, folder: Path, source, wanted, accepted) -> int:
        """`twin` through `run`, on one made-up item in place of the game."""
        files = {"i.art": small(wanted), "p.art": small(source)}
        pictures = SimpleNamespace(game=SimpleNamespace(tables={"paper": {1: "p.art"}, "inventory": {1: "i.art"}}), picture=lambda file, palette: core.image(files[file]))
        (folder / "in").mkdir(exist_ok=True)
        core.image(accepted).save(folder / "in" / "paper-1.png")
        (folder / "list.tsv").write_text("number\tset\tfile\tkind\n1\tinventory\ti.art\tdagger\n", encoding="utf-8")
        args = item_batch.parser().parse_args(["twin", "--list", str(folder / "list.tsv"), "--only", "inventory:1", "--accepted", str(folder / "in"), "--out", str(folder / "out"), "--local-root", str(folder)])
        with mock.patch("tools.steamwoven_ui.items.item_source.Pictures", return_value=pictures), mock.patch("tools.steamwoven_ui.schematics.schematic_items.Game"), mock.patch("tools.steamwoven_ui.schematics.schematic.checked_out_dir", side_effect=Path), contextlib.redirect_stdout(io.StringIO()):
            return item_batch.run(args)

    def test_a_refused_twin_leaves_no_picture_and_exit_1(self):
        source = dagger()
        wanted, _ = turned(source, slanting(), (60, 68))
        other, _ = turned(dagger(guard=(8, 14)), slanting(), (60, 68))
        strange = dagger(guard=(0, 24))
        strange[: 24 * core.K] = np.roll(strange[: 24 * core.K], 5 * core.K, 1)
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            made = folder / "out" / "inventory-1.png"
            self.assertEqual(self.run_command(folder, source, wanted, source), 0)
            self.assertTrue(made.is_file())
            with mock.patch.object(twin, "WENT_DARK", -1):                         # a check of the made picture fails: it is written to be looked at
                self.assertEqual(self.run_command(folder, source, wanted, source), 1)
            self.assertIn("are black", item_batch.read_metrics(folder / "out")["inventory-1"]["failures"][0])
            self.assertTrue(made.is_file())
            self.assertEqual(self.run_command(folder, strange, other, strange), 1)
            self.assertFalse(made.exists(), "the picture of the earlier run")
            self.assertIn("another drawing", item_batch.read_metrics(folder / "out")["inventory-1"]["failures"][0])
            self.assertEqual(self.run_command(folder, source, wanted, source[:-core.K]), 1)
            self.assertIn("not 4 times", item_batch.read_metrics(folder / "out")["inventory-1"]["failures"][0])

    def test_an_accepted_or_foreign_picture_is_never_touched(self):
        with tempfile.TemporaryDirectory() as name:
            accepted, out = Path(name) / "in", Path(name) / "out"
            for folder in (accepted, out):
                folder.mkdir()
                (folder / "inventory-1.png").write_bytes(b"kept")
                with self.assertRaises(ValueError):
                    item_batch.make_twins([Row("inventory", 1, "i.art", "dagger")], None, accepted, folder, str)
                self.assertEqual((folder / "inventory-1.png").read_bytes(), b"kept")

    def test_a_twin_is_written_and_a_missing_one_is_named(self):
        source = dagger()
        wanted, _ = turned(source, slanting(), (60, 68))
        files = {"i.art": small(wanted), "p.art": small(source)}
        pictures = SimpleNamespace(game=SimpleNamespace(tables={"paper": {1: "p.art"}, "inventory": {1: "i.art"}}), picture=lambda file, palette: core.image(files[file]))
        with tempfile.TemporaryDirectory() as folder:
            accepted, out, said = Path(folder) / "in", Path(folder) / "out", []
            accepted.mkdir()
            core.image(source).save(accepted / "paper-1.png")
            rows = [Row("inventory", 1, "i.art", "dagger"), Row("inventory", 2, "none.art", "dagger")]
            self.assertEqual(item_batch.make_twins(rows, pictures, accepted, out, said.append), 1, said)
            with Image.open(out / "inventory-1.png") as made:
                self.assertEqual(made.size, (240, 272))
            self.assertFalse((out / "inventory-2.png").exists())
            metrics = item_batch.read_metrics(out)
            self.assertEqual(metrics["inventory-1"]["failures"], [])
            self.assertIn("no accepted", metrics["inventory-2"]["failures"][0])


if __name__ == "__main__":
    unittest.main()
