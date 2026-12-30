#!/usr/bin/env python3
"""ARC-UI-5976: the ring round the two cycle buttons of the follower's barter window (`hardware.cycle_ring`), made from the original's own picture.

    PY -B tools/steamwoven_ui/inventory/cycle_ring_build.py build --out DIR [--local-root DIR]     # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/inventory/cycle_ring_build.py compare PICTURE [--local-root DIR]     # the original's and a 108 px picture's light, by angle and radius
    PY -B tools/steamwoven_ui/inventory/cycle_ring_build.py self-test

The original paints the ring twice into art 825, the same pixels both times but for the plate round it. `hud_ring_build.unrolled` finds the light of a true circle whose means over the original's pixels are those pixels: near-white and yellow
at the upper left, dark brass at the lower right (light from the upper left, SWI-KIT-8). `ring` lays the common brass (SWI-KIT-9) on it. The canvas, the middle, the opening and the outer edge are those of the ring before
(`follower_plate.py`), so the viewer lays it as it did. The reduced steps get their own pictures, the area average of the master. Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import hashlib
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.kit import bake  # noqa: E402
from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.inventory import follower_plate  # noqa: E402
from tools.steamwoven_ui.strips import hud_ring_build, lens_ring_build  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

PART = follower_plate.RING
WINDOW, FACES = "825-Barter_Follower", (("757-MPCycleLeftButton", 155, 55), ("758-MPCycleRightButton", 253, 55))     # the art; each button and its corner in it, units
PAD, PIECE = 7, 37                                           # units: the piece read round a button, from PAD before its corner
CENTRE = (11.42, 11.17)                                      # units from the button's corner: the dome's middle, where the viewer lays the ring (`follower_plate.SOCKETS`)
SIDE, PER_UNIT = 108, 3.6                                    # px; px a unit: fixed by the viewer
SEEN, STEP, TURNS = (9.6, 15.2), 0.2, 72                     # units: the radii that are solved; angles
OPENING, OUTER = follower_plate.RING_IN, follower_plate.RING_OUT     # units: the metal's edges
FIRST, LAST = 11.0, 13.0                                     # units: nearer the edges the original's pixels are half dome or half plate, so the light goes on from here
SHADOW, SHADOW_AT, SHADOW_END = 0.35, np.radians(50.0), 14.6     # the contact shadow: strength, direction (y down), end in units
HUE = (11.6, 12.3)                                           # units: the brass's own colour is read here; outside it the original's stray purple pixels lend only their light
GROOVE = (12.5, 13.0)                                        # units: the groove outside the ring begins; where the original's pixels are read for its least light
INNER = (11.3, 28.0)                                         # units, luma: the inner edge is dark brass, not black
WEAR, LIT, WEAR_AT = 1.8, 0.0, (960, 360)                       # the common wear; the lit edge is in the original's own light; the place on the wear tile, px: one without a scratch across the ring


def original(frames: Path) -> np.ndarray:
    """The ring with its dome in it, RGB, a pixel a unit: the mean of its two places."""
    window = Image.open(frames / WINDOW / "f0.png").convert("RGBA")
    pieces = []
    for face, x, y in FACES:
        view = window.copy()
        view.alpha_composite(Image.open(frames / face / "f0.png").convert("RGBA"), (x, y))
        pieces.append(np.asarray(view.convert("RGB"), float)[y - PAD:y - PAD + PIECE, x - PAD:x - PAD + PIECE])
    return np.mean(pieces, axis=0)


def light_of(picture: np.ndarray) -> np.ndarray:
    middle = (PAD + CENTRE[0], PAD + CENTRE[1])
    return lifted(hud_ring_build.unrolled(picture, middle, SEEN, TURNS, STEP), by_angle(picture, middle, 1.0, np.array([GROOVE[1]]), TURNS)[:, 0])


def lifted(light: np.ndarray, groove: np.ndarray) -> np.ndarray:
    """No line darker than the original's pixels show it: finer than a pixel, the groove outside the ring is solved nearly black and would read as a drawn outline (playbook, L3). The luma outside `GROOVE[0]` is at least `groove` (by angle),
    the one of the inner edge, where the dome's shadow comes in, at least `INNER`."""
    radii = SEEN[0] + STEP * np.arange(light.shape[0])
    light = np.clip(light, 0, 255)
    body = light[(radii > HUE[0] - 0.01) & (radii < HUE[1] + 0.01)].mean(0)
    least = np.clip((radii - GROOVE[0]) / 0.2, 0, 1)[:, None] * groove[None] + np.where(radii < INNER[0], INNER[1], 0.0)[:, None]
    missing = np.clip(least - light @ hud_ring_build.LUMA, 0, None)
    return light + missing[..., None] * (body / np.maximum(body @ hud_ring_build.LUMA, 1.0)[:, None])[None]


def brassy(light: np.ndarray) -> np.ndarray:
    """The light with the hue of the brass (`HUE`, by angle) on every radius outside it, so no coloured line runs round the ring; the luma stays."""
    radii = SEEN[0] + STEP * np.arange(light.shape[0])
    body = light[(radii > HUE[0] - 0.01) & (radii < HUE[1] + 0.01)].mean(0)
    body = ndi.gaussian_filter1d(body, 2.0, axis=0, mode="wrap")
    toned = body[None] * ((light @ hud_ring_build.LUMA) / np.maximum(body @ hud_ring_build.LUMA, 1.0))[..., None]
    share = np.clip((radii - HUE[1]) / 0.4, 0, 1)[:, None, None]
    return light * (1 - share) + toned * share


def ring(light: np.ndarray) -> np.ndarray:
    """The part, RGBA 0..255."""
    yy, xx = np.mgrid[:SIDE, :SIDE] + 0.5
    dx, dy = (xx - SIDE / 2) / PER_UNIT, (yy - SIDE / 2) / PER_UNIT
    far, turn = np.hypot(dx, dy), np.arctan2(dy, dx)
    at = [(np.clip(far, FIRST, LAST) - SEEN[0]) / STEP, turn % (2 * np.pi) / (2 * np.pi) * light.shape[1]]
    light = brassy(np.clip(light, 0, 255))
    wide = np.concatenate([light, light[:, :4]], axis=1)
    colour = np.clip(np.dstack([ndi.map_coordinates(wide[..., c], at, order=1) for c in range(3)]), 0, 255)
    metal = np.clip((OUTER - far) * PER_UNIT + 0.5, 0, 1) * np.clip((far - OPENING) * PER_UNIT + 0.5, 0, 1)
    colour = np.clip(brass.worn(colour, metal, WEAR_AT, strength=WEAR, edge=LIT), 0, 255)
    shade = SHADOW * np.clip(np.cos(turn - SHADOW_AT) * 1.4, 0, 1) * np.clip((SHADOW_END - far) / (SHADOW_END - OUTER), 0, 1) ** 1.5 * (far > OPENING + 1)
    alpha = metal + (1 - metal) * shade
    rgb = colour * (metal / np.maximum(alpha, 1e-6))[..., None]
    return np.dstack([np.where(alpha[..., None] > 0, rgb, 0), alpha * 255])


def build(local_root: Path, out: Path) -> Path:
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(np.clip(np.rint(ring(light_of(original(local_root / "census" / "frames")))), 0, 255).astype(np.uint8), "RGBA").save(path)
    for step in lens_ring_build.STEPS:
        bake.write_step_picture(out, step, PART, bake.resample(pngio.read(path), step), hashlib.sha256(path.read_bytes()).hexdigest())
    return path


def by_angle(picture: np.ndarray, middle: tuple[float, float], scale: float, radii: np.ndarray, turns: int = 24) -> np.ndarray:
    """Mean luma by angle (the first sector about 0 degrees, y down) and radius in units round `middle` (px)."""
    angles = np.radians(np.arange(0, 360, 0.5) - 180 / turns + 0.25)
    x, y = (middle[k] + radii[:, None] * scale * wave(angles) for k, wave in ((0, np.cos), (1, np.sin)))
    return ndi.map_coordinates(picture[..., :3] @ hud_ring_build.LUMA, [y - 0.5, x - 0.5], order=1).reshape(len(radii), turns, -1).mean(2).T


def as_seen(part: np.ndarray, around: np.ndarray) -> np.ndarray:
    """A 108 px ring laid on the original's piece `around` and brought down to its pixels, so both are measured alike; only the metal is the picture's."""
    fine = 10
    side = PIECE * fine
    yy, xx = (np.mgrid[:side, :side] + 0.5) / fine
    at = [(yy - PAD - CENTRE[1]) * PER_UNIT + SIDE / 2 - 0.5, (xx - PAD - CENTRE[0]) * PER_UNIT + SIDE / 2 - 0.5]
    layers = [ndi.map_coordinates(part[..., c] * (1 if c == 3 else part[..., 3] / 255), at, order=1) for c in range(4)]
    ground = around.repeat(fine, 0).repeat(fine, 1)
    laid = np.dstack(layers[:3]) + ground * (1 - layers[3] / 255)[..., None]
    return laid.reshape(PIECE, fine, PIECE, fine, 3).mean((1, 3))


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.inventory import test_cycle_ring_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_cycle_ring_build)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, check = sub.add_parser("build"), sub.add_parser("compare")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    check.add_argument("picture", type=Path)
    for command in (make, check):
        command.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    if args.command == "build":
        if root.resolve() not in args.out.resolve().parents:
            print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
            return 2
        print(build(root, args.out))
        return 0
    radii = np.arange(11, 13.6, 0.5)
    piece, middle = original(root / "census" / "frames"), (PAD + CENTRE[0], PAD + CENTRE[1])
    before = by_angle(piece, middle, 1.0, radii)
    after = by_angle(as_seen(np.asarray(Image.open(args.picture).convert("RGBA"), float), piece), middle, 1.0, radii)
    print("degrees  luma at " + " ".join(f"{r:g}" for r in radii) + " units, original -> picture")
    for k in range(len(before)):
        print(f"{k * 15:7d}  " + " ".join(f"{a:3.0f}->{b:<3.0f}" for a, b in zip(before[k], after[k])))
    print(f"mean difference on the metal {np.abs(after - before).mean():.1f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
