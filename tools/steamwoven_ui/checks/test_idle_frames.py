"""ARC-UI-5044: tests of the faces-frames recipe (`idle_frames`): the smoke command per size and the collecting of frames."""
from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from tools.steamwoven_ui.checks import idle_frames as f


class RecipeTests(unittest.TestCase):
    def test_command_names_the_step_of_each_size(self) -> None:
        for size, step in (("2560x1440", "x2-3"), ("1920x1080", "x1-2"), ("1024x768", "x1-2")):
            cmd = f.smoke_command(Path("/k"), Path("/p"), size, Path("/o/c"))
            self.assertIn(f"ARC_STEAMWOVEN_KIT_LOOK=/k/{step}", cmd)
            self.assertIn("ARC_STEAMWOVEN_VARIANTS=kit", cmd)
            self.assertIn(f"ARC_STEAMWOVEN_SIZES={size}", cmd)
            self.assertEqual(cmd[1:5], ["smoke", "pr", "--stages", "bar"])

    def test_collect_copies_only_faces_previous_and_next(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            cap, out = Path(t, "cap"), Path(t, "frames")
            cap.mkdir()
            for n in ("c-hud-x-faces-previous-idle-kit.png", "c-hud-x-faces-next-idle-own.png", "c-hud-x-faces-other.png"):
                (cap / n).write_bytes(b"x")
            self.assertEqual(f.collect(cap, out), 2)
            self.assertEqual(sorted(p.name for p in out.iterdir()), ["c-hud-x-faces-next-idle-own.png", "c-hud-x-faces-previous-idle-kit.png"])

    def test_dry_run_runs_no_smoke_and_reads_no_frames(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            kit = Path(t, "kit")
            for step in ("x2-3", "x1-2"):
                (kit / step).mkdir(parents=True)
            self.assertEqual(f.main(["--kit", str(kit), "--pack", t, "--out", str(Path(t, "out")), "--dry-run"]), 0)
            self.assertFalse(Path(t, "out").exists())


if __name__ == "__main__":
    unittest.main()
