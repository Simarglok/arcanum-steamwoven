#!/usr/bin/env python3
"""ARC-UI-6768: the left end of the options slider without a dark band (owner 2026-12-31).

    PY -B tools/steamwoven_ui/strips/slider_end.py build --out DIR [--local-root DIR]      # PY: the private venv of schematic.py (numpy, Pillow)
    PY -B tools/steamwoven_ui/strips/slider_end.py self-test

The slider's plate (`hardware.optionslider`, art 688) has two units of red glass at the left of the field, and the level (`gauge.skilgauge`, art 623) is drawn from the field on. In the original both are one red. In the kit the plate's
glass was a darker red and the level's first columns were darkened, so a band stood between them. Here the level's first columns get the light of those after them, and the plate's glass gets the colour of the level's end, row by row.
Works on the kit's own masters; a second run changes nothing. Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

LEVEL, PLATE = "gauge.skilgauge", "hardware.optionslider"
END = 14                         # columns of the level that were darkened, master px
AFTER = slice(14, 24)            # the columns whose light they get
RED_ROWS = slice(20, 72)         # rows of the level that are glass from side to side
FALL = 0.04                      # the original's first column is this much darker
PLATE_UNITS, LEVEL_UNITS = (213, 56), (120, 27)
FIELD = (47, 24)                 # units: where the level lies on the plate (AreaOptionsControlLayout.Field)
GLASS = (45.0, 47.4)             # units: the plate's own red glass, left and right (the level covers it from 47)
GLASS_ROWS = (28.0, 47.6)        # units


def level_without_band(level: np.ndarray) -> np.ndarray:
    """RGBA 0..255. One factor a column and channel, so the glass keeps its drawing; the brass rows above and below keep theirs."""
    out = level.astype(float).copy()
    mean = out[RED_ROWS, :, :3].mean(0)
    wanted = mean[AFTER].mean(0) * (1 - FALL * (1 - np.arange(END) / END))[:, None]
    factor = wanted / np.maximum(mean[:END], 1)
    rows = np.zeros(level.shape[0])
    rows[RED_ROWS.start - 6:RED_ROWS.stop + 14] = 1
    out[:, :END, :3] *= 1 + (factor - 1)[None] * rows[:, None, None]
    return np.clip(out, 0, 255)


def plate_with_red(plate: np.ndarray, level: np.ndarray) -> np.ndarray:
    """RGBA 0..255. The plate with its red glass in the colours of `level`'s end."""
    out = plate.astype(float).copy()
    height, width = plate.shape[:2]
    across, down = width / PLATE_UNITS[0], height / PLATE_UNITS[1]
    profile = level[:, :4, :3].astype(float).mean(1)
    rows = ((np.arange(height) + 0.5) / down - FIELD[1]) * level.shape[0] / LEVEL_UNITS[1] - 0.5
    colour = np.stack([np.interp(rows, np.arange(level.shape[0]), profile[:, k]) for k in range(3)], -1)
    def share(count: int, scale: float, ends: tuple[float, float]) -> np.ndarray:
        """1 for each pixel that lies between the ends, whole pixels only, so a second run finds what the first left."""
        at = np.arange(count)
        return (np.clip(np.minimum(at + 1, ends[1] * scale) - np.maximum(at, ends[0] * scale), 0, 1) > 0.5).astype(float)
    cover = (share(height, down, GLASS_ROWS)[:, None] * share(width, across, GLASS)[None])[..., None]
    out[..., :3] = out[..., :3] * (1 - cover) + colour[:, None] * cover
    return out


def read(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGBA"), float)


def build(root: Path, out: Path) -> list[Path]:
    out.mkdir(parents=True, exist_ok=True)
    level = level_without_band(read(root / "masters" / f"{LEVEL}.png"))
    paths = []
    for name, picture in ((LEVEL, level), (PLATE, plate_with_red(read(root / "masters" / f"{PLATE}.png"), level))):
        paths.append(out / f"{name}.png")
        Image.fromarray(np.rint(picture).astype(np.uint8), "RGBA").save(paths[-1])
    return paths


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make = sub.add_parser("build")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    make.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        import unittest
        from tools.steamwoven_ui.strips import test_slider_end
        return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_slider_end)).wasSuccessful() else 1
    root = args.local_root or prompt_library.default_local_root()
    if root.resolve() not in args.out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    for path in build(root, args.out):
        print(path)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
