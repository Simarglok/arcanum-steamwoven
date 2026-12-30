"""ARC-UI-4405: the lens ring's brass grain, measured, and whether an installed kit holds the rings' own step pictures.

    python3 -B tools/steamwoven_ui/checks/ring_grain.py measure MASTER.png [STEP.png ...] [--radii U,...] [--sigma U] [--issue-metric]
    python3 -B tools/steamwoven_ui/checks/ring_grain.py delivered [--baked DIR]

`measure` (pictures of the whole ring, `hardware.lens_ring` at any step; the first one is what the others are compared with), per quarter of the ring (TL 180..270 degrees, TR 270..360, BR 0..90, BL 90..180, image
coordinates): the luma (0.299, 0.587, 0.114) of the straight colour is sampled bilinearly on circles of the radii (interface units; the canvas is 105 units, so px per unit = width / 105; centre at (width - 1) / 2 in pixel
index coordinates) every 0.25 unit of arc, from 32 samples before the quarter to 32 after it; from each sample inside the quarter the Gaussian mean of its neighbours (sigma 2 units, cut at 4 sigma) is taken away; the
value is the RMS of what is left, over all radii. The default radii lie inside the gold band. STEP_GRAIN (`hardware_kit.py`) was fitted with exactly these defaults, so agreement under them is by construction; other
radii or sigma are the independent look. `--issue-metric` is issue #4405's own: the one radius 45.5, no samples beyond the quarter (the filter reflects at its ends). Since ARC-UI-4408 the gold starts at 45.7 units, so
that radius now lies on the dark line's edge, not in the brass.

`delivered` passes when both whole rings' records at x2-3, x1-2 and x1-3 in the baked sets name a step picture, i.e. `hardware_kit.py rule` was run for them before `kit_install.py`.
"""
from __future__ import annotations

import argparse
import math
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.kit import bake  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

CANVAS_UNITS = 105.0
QUARTERS = {"TL": 180.0, "TR": 270.0, "BR": 0.0, "BL": 90.0}
RADII = (46.3, 46.7, 47.1, 47.5, 47.9)
SIGMA = 2.0
ARC_STEP = 0.25
ISSUE_RADIUS = 45.5
RINGS = ("hardware.lens_ring", "hardware.lens_ring_filled")
STEPS = ("x2-3", "x1-2", "x1-3")


def _luma(image: pngio.Image, x: float, y: float) -> float:
    i, j = math.floor(x), math.floor(y)
    fx, fy = x - i, y - j
    total = 0.0
    for dy, wy in ((0, 1 - fy), (1, fy)):
        for dx, wx in ((0, 1 - fx), (1, fx)):
            r, g, b, _ = image.pixel(min(image.w - 1, max(0, i + dx)), min(image.h - 1, max(0, j + dy)))
            total += (0.299 * r + 0.587 * g + 0.114 * b) * wx * wy
    return total


def grain(image: pngio.Image, quarter: str, radii: tuple[float, ...] = RADII, sigma: float = SIGMA, issue: bool = False) -> float:
    """The RMS of the brightness along the ring in one quarter (see the module doc)."""
    scale = image.w / CANVAS_UNITS
    cx, cy = (image.w - 1) / 2.0, (image.h - 1) / 2.0
    spread = sigma / ARC_STEP
    reach = int(4 * spread + 0.5)
    kernel = [math.exp(-0.5 * (k / spread) ** 2) for k in range(-reach, reach + 1)]
    norm = sum(kernel)
    squares, count = 0.0, 0
    for radius in ((ISSUE_RADIUS,) if issue else radii):
        n = int(math.radians(90) * radius / ARC_STEP)
        pad = 0 if issue else reach
        values = []
        for s in range(-pad, n + pad):
            angle = math.radians(QUARTERS[quarter]) + s * ARC_STEP / radius
            values.append(_luma(image, cx + radius * scale * math.cos(angle), cy + radius * scale * math.sin(angle)))
        size = len(values)
        for s in range(pad, pad + n):
            low = 0.0
            for k, weight in enumerate(kernel):
                at = (s + k - reach) % (2 * size)
                low += weight * values[at if at < size else 2 * size - 1 - at]
            squares += (values[s] - low / norm) ** 2
            count += 1
    return math.sqrt(squares / count)


def delivered(baked: Path) -> list[str]:
    """What is missing: a line per whole ring and reduced step whose baked record names no step picture."""
    missing = []
    for step in STEPS:
        manifest = bake.read_manifest(bake.set_dir(baked, step))
        held = {part["id"]: part for part in manifest["parts"]} if manifest else {}
        for ring in RINGS:
            if not held.get(ring, {}).get("step_picture_sha256"):
                missing.append(f"{step} {ring}: no step_picture_sha256")
    return missing


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="the lens ring's grain (ARC-UI-4405)")
    commands = parser.add_subparsers(dest="command", required=True)
    m = commands.add_parser("measure")
    m.add_argument("pictures", type=Path, nargs="+")
    m.add_argument("--radii", type=lambda text: tuple(float(x) for x in text.split(",")), default=RADII)
    m.add_argument("--sigma", type=float, default=SIGMA)
    m.add_argument("--issue-metric", action="store_true")
    d = commands.add_parser("delivered")
    d.add_argument("--baked", type=Path)
    args = parser.parse_args(argv)
    if args.command == "delivered":
        baked = args.baked or prompt_library.default_local_root() / "baked"
        missing = delivered(baked)
        for line in missing:
            print(f"ERROR {line}")
        print(f"RING GRAIN delivered {'FAIL' if missing else 'PASS'}: {baked}")
        return 1 if missing else 0
    first: dict[str, float] = {}
    for path in args.pictures:
        image = pngio.read(path)
        row = {q: grain(image, q, args.radii, args.sigma, args.issue_metric) for q in QUARTERS}
        first = first or row
        print(f"{path}: " + "  ".join(f"{q} {v:.2f} ({v / first[q]:.2f})" if first[q] else f"{q} {v:.2f}" for q, v in row.items()))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
