"""ARC-UI-6635: the edge of an item picture against the HD pack's outline rule (`item_edge.py`), on synthetic shapes; no game data."""
from __future__ import annotations

import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
import numpy as np  # noqa: E402

from tools.steamwoven_ui.items import item_batch, item_core as core, item_edge as edge  # noqa: E402
from tools.steamwoven_ui.items.item_source import Row  # noqa: E402

K = core.K


def original() -> np.ndarray:
    """A plate of 20 x 20 units in a frame of 36 x 44, with a spike below it, 2 units wide and 6 long."""
    a = np.zeros((44, 36, 4))
    a[8:28, 8:28] = a[28:34, 17:19] = (150, 120, 90, 255)
    return a


def master(spike: int, bulge: int = 0) -> np.ndarray:
    """The plate and its spike at `K` px a unit; the spike goes on `spike` px below the original's, `bulge` px of the right side lean out."""
    a = np.kron(original(), np.ones((K, K, 1)))
    a[34 * K:34 * K + spike, 17 * K + 2:19 * K - 2] = (230, 225, 215, 255)
    for y in range(12 * K, 24 * K):
        a[y, 28 * K:28 * K + round(bulge * np.sin(np.pi * (y - 12 * K) / (12 * K)))] = (150, 120, 90, 255)
    return a.astype(np.uint8)


class EdgeTests(unittest.TestCase):
    def test_a_picture_inside_has_no_step_and_is_not_touched(self):
        inside = master(K, K)
        self.assertEqual(edge.steps(inside, edge.imported(inside, original())), {"cleared": 0, "step": 0, "seen": 0})
        made, moved = edge.fit(inside, original())
        self.assertTrue((made == inside).all())
        self.assertEqual((moved["most"], moved["left"]), (0, 0))

    def test_a_tip_and_a_leaning_side_come_inside_whole(self):
        for name, was in (("tip", master(K + 6)), ("side", master(0, K + 2))):
            with self.subTest(name):
                self.assertGreaterEqual(edge.steps(was, edge.imported(was, original()))["step"], K)
                made, moved = edge.fit(was, original())
                now = edge.steps(made, edge.imported(made, original()))
                self.assertEqual((now["step"], now["seen"], moved["left"]), (0, 0, 0))
                self.assertGreaterEqual(moved["fold"], edge.SQUEEZED)
        tip = edge.fit(master(K + 6), original())[0]
        self.assertGreater(int(tip[33 * K:, 17 * K:19 * K, 2].max()), 200, "the light end of the spike is still there")

    def test_the_command_measures_and_writes_beside_the_masters(self):
        row = Row("inventory", 7, "i_plate.art", "sword", "", "draw", "", (0,))
        pictures = SimpleNamespace(picture=lambda file, palette: core.image(original()))
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()):
            masters, out = Path(folder) / "accepted", Path(folder) / "fitted"
            masters.mkdir()
            path = masters / "inventory-7.png"
            core.image(master(0, K + 2)).save(path)
            before = path.read_bytes()
            self.assertEqual(item_batch.fit_edges([row], pictures, masters, None), 1)
            said = []
            item_batch.fit_edges([row], pictures, masters, out, say=said.append)
            self.assertIn("'step': 0", said[1])
            self.assertTrue((out / "inventory-7.png").is_file())
            self.assertEqual(path.read_bytes(), before)
            with self.assertRaises(ValueError):
                item_batch.fit_edges([row], pictures, masters, masters)


if __name__ == "__main__":
    unittest.main()
