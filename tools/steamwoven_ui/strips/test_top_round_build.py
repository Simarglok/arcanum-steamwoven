"""Tests of top_round_build.py and top_round_measure.py (ARC-UI-5869) on a synthetic button; run with the private venv of schematic.py (numpy, scipy, Pillow)."""
from __future__ import annotations

import json
import re
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
from tools.steamwoven_ui.kit import build_kit  # noqa: E402
from tools.steamwoven_ui.checks import centring_check, socket_check, top_round_measure as tm  # noqa: E402
from tools.steamwoven_ui.shared import fit, pngio  # noqa: E402
from tools.steamwoven_ui.strips import top_round_build as tr  # noqa: E402


def frames(root: Path) -> Path:
    """A strip with a brass ring (bright upper left, dark lower right) and a dark ball, idle and pressed, about `CENTRE` of the Sleep button."""
    strip = np.full((41, 800, 4), (45.0, 44.0, 48.0, 255.0))
    x, y = np.mgrid[0:800, 0:41].transpose(0, 2, 1) + 0.5
    dx, dy = x - tr.SLEEP[0] - tr.CENTRE[0], y - tr.SLEEP[1] - tr.CENTRE[1]
    r = np.hypot(dx, dy)
    light = 1 - 0.5 * (dx + dy) / np.maximum(r, 1) / 1.414
    strip[r < 13.1, :3] = (np.array([150.0, 110.0, 45.0]) * light[..., None])[r < 13.1]
    for state, level in ((0, 1.0), (1, 0.5)):
        button = np.zeros((23, 23, 4))
        inner = r[9:32, 605:628] < 10.9
        button[inner] = (27 * level, 26 * level, 2, 255)
        folder = root / "137-lilgrnbut"
        folder.mkdir(parents=True, exist_ok=True)
        Image.fromarray(button.astype(np.uint8), "RGBA").save(folder / f"f{state}.png")
    (root / "185-IntTop").mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.clip(strip, 0, 255).astype(np.uint8), "RGBA").save(root / "185-IntTop/f0.png")
    return root


class BuildTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        cls.root = Path(cls.temp.name)
        cls.parts = tr.build(frames(cls.root / "frames"))
        cls.pixels = {name: np.asarray(image).astype(float) for name, image in cls.parts.items()}

    def test_every_part_is_round_about_the_middle_of_its_canvas(self):
        self.assertEqual({"hardware.hud_top_ring": (108, 108), "plate.lilgrnbut": (84, 84), "plate.lilgrnbut_pressed": (84, 84)}, {name: image.size for name, image in self.parts.items()})
        for name in ("plate.lilgrnbut", "plate.lilgrnbut_pressed"):
            image = self.parts[name]
            x, y, _ = centring_check.face_circle(pngio.Image(image.width, image.height, bytearray(image.tobytes())))
            self.assertAlmostEqual(42.0, x, delta=0.02)
            self.assertAlmostEqual(42.0, y, delta=0.02)
        ring = self.parts["hardware.hud_top_ring"]
        x, y = centring_check.opening(pngio.Image(108, 108, bytearray(ring.tobytes())), pocket_only=True)
        self.assertAlmostEqual(54.0, x * 108, delta=0.02)
        self.assertAlmostEqual(54.0, y * 108, delta=0.02)

    def test_the_light_is_the_originals_upper_left_and_the_dome_has_no_brass(self):
        ring = self.pixels["hardware.hud_top_ring"]
        self.assertGreater(ring[54 - 30, 54 - 30, 0], 1.8 * ring[54 + 30, 54 + 30, 0])
        dome = self.pixels["plate.lilgrnbut"]
        self.assertLess((dome[..., 0] - dome[..., 2])[dome[..., 3] > 0].max(), 35)
        pressed = self.pixels["plate.lilgrnbut_pressed"]
        self.assertLess(pressed[42, 42, 0], 0.6 * dome[42, 42, 0])

    def test_no_gap_opens_between_the_dome_and_the_ring(self):
        """The ring reaches under the dome's edge all round."""
        radius, _ = tr.polar(tr.RING_SIDE, tr.PER_UNIT, (54, 54))
        edge = np.abs(radius - tr.OPENING) < 0.6
        self.assertEqual(255.0, self.pixels["hardware.hud_top_ring"][..., 3][edge].min())

    def test_the_viewer_the_check_and_the_tool_hold_one_centre(self):
        source = (ROOT / "src/Arcanum.Presentation/SteamwovenKitComposer.cs").read_text(encoding="utf-8")
        shift = re.search(r"TopRingDiscShiftX = (-?[\d.]+), TopRingDiscShiftY = (-?[\d.]+);", source)
        self.assertEqual(socket_check.BALL_SOCKET, (float(shift[1]), float(shift[2])))
        for value, centre in zip(socket_check.BALL_SOCKET, tr.CENTRE):
            self.assertAlmostEqual(centre - 11.5, value, places=6)
        self.assertIn("TopRingOpeningX = 54, TopRingOpeningY = 54, TopRingButtonUnits = 23, TopRingMaster = 108, TopRoundMaster = 84;", source)

    def test_the_tool_is_the_parts_only_writer(self):
        self.assertEqual(set(fit.TOP_ROUND_PARTS), set(self.parts))
        self.assertEqual(set(fit.TOP_ROUND_PARTS), set(build_kit.TOP_ROUND_NOTES))
        manifest = json.loads((ROOT / "tools/steamwoven_ui/kit.json").read_text(encoding="utf-8"))
        self.assertEqual(set(fit.TOP_ROUND_PARTS), {p["id"] for p in manifest["parts"] if str(p.get("provenance")).startswith("rule:top_round_build:")})


class MeasureTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        BuildTests.setUpClass.__func__(cls)

    def capture(self, dome: tuple[float, float] = (0.0, 0.0), tall: float = 0.0, state: str = "idle") -> dict:
        """The measured row of a picture with the ring at a whole place (its height `tall` px over its width) and the dome moved by `dome` px."""
        folder = self.root / "measure"
        (folder / "baked/x2-3").mkdir(parents=True, exist_ok=True)
        for name, image in self.parts.items():
            image.resize((image.width * 2 // 3, image.height * 2 // 3), Image.Resampling.LANCZOS).save(folder / f"baked/x2-3/{name}.png")
        baked = {name: tr.read(folder / f"baked/x2-3/{name}.png") for name in self.parts}
        y, x = np.mgrid[0:100, 0:100] + 0.5
        rows = []
        for shown in ("idle", "pressed"):
            out = tm.lay(baked["hardware.hud_top_ring"], 14, 13, 72, 72 + tall, np.full((10000, 3), 45.0), x.ravel(), y.ravel())
            for name in ("plate.lilgrnbut",) + (("plate.lilgrnbut_pressed",) if shown == "pressed" else ()):
                move = dome if shown == state else (0.0, 0.0)
                out = tm.lay(baked[name], 22 + move[0], 21 + move[1], 56, 56, out, x.ravel(), y.ravel())
            Image.fromarray(np.rint(out).astype(np.uint8).reshape(100, 100, 3)).save(folder / f"{shown}.png")
            rows.append({"file": f"{shown}.png", "name": "Sleep", "look": "kit", "state": shown, "size": [2560, 1440], "perUnit": 2.4, "box": [24.7, 24.1, 55.2, 55.2]})
        (folder / "t-top-Sleep.json").write_text(json.dumps(rows))
        return next(row for row in tm.rows(folder, folder / "baked") if row["state"] == state)

    def test_a_concentric_pair_passes_and_a_moved_dome_is_read_and_fails(self):
        for state in ("idle", "pressed"):
            row = self.capture(state=state)
            self.assertEqual([], tm.failures(row, 0.05))
            np.testing.assert_allclose(row["off"], 0, atol=0.01)
            row = self.capture((0.5, -0.3), state=state)
            np.testing.assert_allclose(row["off"], (0.5 / 2.4, -0.3 / 2.4), atol=0.02)
            self.assertIn("off its ring", tm.failures(row, 0.05))

    def test_an_oval_ring_fails(self):
        self.assertIn("oval ring", tm.failures(self.capture(tall=1.0), 0.05))


if __name__ == "__main__":
    unittest.main()
