#!/usr/bin/env python3
"""ARC-UI-5992: the brass ring round the menu strip's Back and Next buttons (`hardware.menu_ring`), made from the original's own picture.

    PY -B tools/steamwoven_ui/menu_ring_build.py build --out DIR [--local-root DIR]       # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/menu_ring_build.py compare PICTURE [--local-root DIR]       # mean colour of the band, whole and by quarters: the original's and a 258 px picture's
    PY -B tools/steamwoven_ui/menu_ring_build.py self-test

One part is drawn at both places, and the original paints the same ring at both (art 335), so the mean of the two is taken with the buttons in them. `hud_ring_build.unrolled` finds the light of a true circle whose means over the
original's pixels are those pixels: the yellow glint at the upper left, the reddish inner lip, the dark groove of the lower half and the lit outer edge under it (light from the upper left, SWI-KIT-8). `ring` gives it the common wear
(SWI-KIT-9). The canvas and the opening are those the viewer knows (`SteamwovenKitTable.MenuRingOpeningX/Y`: the opening stands on the dome's middle); the original's ring stands 0.53 unit right and 0.90 down of its dome, so the dark
gap is wider at the lower right, and the brass keeps that place round a clean opening.

The viewer casts the button's soft round shadow (`AreaKitRoundParts`, `school_kit.shadow_of`) over the ring as well: up to 0.6 of the light at the lower right. The original's ring has its own shade there already, so the part is made lighter
by exactly that shadow (`dome_shade`) and what the player sees is the original's tone. A viewer that stops casting it over the ring needs the part built again with `dome_shade` 0.
Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import brass, hud_ring_build, prompt_library, school_kit  # noqa: E402

PART = "hardware.menu_ring"
STRIP = "335-CharCreateBottomBar"
BUTTONS = (((69, 55), "323-BackBut"), ((675, 55), "321-NextBut"))      # units: the button's corner in the strip
PAD, PIECE = 14, 89                                          # units: the piece read round a button
DOME = (28.50, 28.05)                                        # units from the button's corner (`menu_dome.CENTRE`)
CENTRE = (29.03, 28.95)                                      # units: the circle fitted to the brass's outer edge (its inner edge's agrees within 0.1)
SIDE, OPENING, PER_UNIT = 258, (127.91, 126.09), 3.6         # px, px, px a unit: fixed by the viewer
MIDDLE = tuple(OPENING[k] + (CENTRE[k] - DOME[k]) * PER_UNIT for k in (0, 1))      # px: the brass's middle on the canvas
SEEN, STEP, TURNS = (27.2, 37.0), 0.2, 90                    # units: the radii that are solved; angles
OUTER = 35.1                                                 # units: the brass ends here
LAST = 34.7                                                  # units: beyond it the original's pixels are half wood, so its light goes on to the edge
GAP = (27.6, 28.0)                                           # units from the dome's middle: the dark gap round the dome begins and is full
FIRST = 28.2                                                 # units from the brass's middle: nearer it is the dome's own outline
WEAR, LIT = 1.2, 0.0                                         # the common wear; the lit edge is in the original's own light
FADE = (0.4, 0.0)                                            # units: over how much inside the edge the colour fades; its share at the edge
BAND = (28.6, 34.6)                                          # units: the band that is compared
LUMA = np.array([0.299, 0.587, 0.114])


def original(frames: Path) -> np.ndarray:
    """The ring with its dome, RGB, a pixel a unit: the mean of its two places."""
    strip = Image.open(frames / STRIP / "f0.png").convert("RGBA")
    pieces = []
    for (x, y), face in BUTTONS:
        view = strip.copy()
        view.alpha_composite(Image.open(frames / face / "f0.png").convert("RGBA"), (x, y))
        pieces.append(np.asarray(view.convert("RGB"), float)[y - PAD:y - PAD + PIECE, x - PAD:x - PAD + PIECE])
    return np.mean(pieces, axis=0)


def light_of(picture: np.ndarray) -> np.ndarray:
    return hud_ring_build.unrolled(picture, (PAD + CENTRE[0], PAD + CENTRE[1]), SEEN, TURNS, STEP)


def dome_shade() -> np.ndarray:
    """How dark (0..1) the viewer's shadow of the button makes the part's pixels."""
    circle = school_kit.circles()[int(BUTTONS[0][1].split("-")[0])]
    shadow = school_kit.shadow_of(circle)
    yy, xx = np.mgrid[:SIDE, :SIDE] + 0.5
    past = np.hypot((xx - OPENING[0]) / PER_UNIT - shadow.offset, (yy - OPENING[1]) / PER_UNIT - shadow.offset) - circle.cut
    return shadow.strength / (1 + np.exp(1.702 * past / shadow.sigma))


def ring(light: np.ndarray, wear: float = WEAR) -> np.ndarray:
    """The part, RGBA 0..255: `light` as the player is to see it, without the shade the viewer adds."""
    yy, xx = np.mgrid[:SIDE, :SIDE] + 0.5
    dx, dy = (xx - MIDDLE[0]) / PER_UNIT, (yy - MIDDLE[1]) / PER_UNIT
    far, turn = np.hypot(dx, dy), np.arctan2(dy, dx) % (2 * np.pi)
    wide = np.concatenate([light, light[:, :4]], axis=1)
    at = [(np.clip(far, FIRST, LAST) - SEEN[0]) / STEP, turn / (2 * np.pi) * light.shape[1]]
    colour = np.clip(np.dstack([ndi.map_coordinates(wide[..., c], at, order=1) for c in range(3)]), 0, 255)
    metal = np.clip((OUTER - far) * PER_UNIT + 0.5, 0, 1)
    colour = np.clip(brass.worn(colour, metal * np.clip((far - FIRST) / 0.6, 0, 1), strength=wear, edge=LIT), 0, 255)
    colour = np.clip(colour / (1 - dome_shade())[..., None], 0, 255)
    inside = np.hypot(xx - OPENING[0], yy - OPENING[1]) / PER_UNIT
    alpha = metal * np.clip((inside - GAP[0]) / (GAP[1] - GAP[0]), 0, 1)
    # The menu screens blend the strip's layers as premultiplied (ARC-UI-3299 converts only a window's parts), which would light the half clear edge pixels up as a bright broken line. The colour fades just inside the edge, so that it follows the alpha in the baked steps too (#5998 ends this).
    return np.dstack([colour * np.clip((OUTER - far) / FADE[0] + FADE[1], 0, 1)[..., None], alpha * 255])


def bands(picture: np.ndarray, middle: tuple[float, float], scale: float) -> np.ndarray:
    """Mean RGB of the band: whole, right, bottom, left, top."""
    radii, angles = np.arange(BAND[0], BAND[1], 0.1), np.radians(np.arange(-45, 315, 0.5) + 0.25)
    x, y = (middle[k] + radii[:, None] * wave(angles) for k, wave in ((0, np.cos), (1, np.sin)))
    values = np.dstack([ndi.map_coordinates(picture[..., c], [y * scale - 0.5, x * scale - 0.5], order=1) for c in range(3)]) * radii[:, None, None]
    quarters = values.reshape(len(radii), 4, -1, 3).mean((0, 2)) / radii.mean()
    return np.vstack([quarters.mean(0), quarters])


def seen(part: np.ndarray) -> np.ndarray:
    """RGB of the part (RGBA) over black under the viewer's shadow."""
    return part[..., :3] * (part[..., 3:] / 255) * (1 - dome_shade())[..., None]


def compared(frames: Path, picture: Path) -> np.ndarray:
    """Two rows of `bands`: the original's and the picture's as the viewer shows it (over black: the band is opaque)."""
    rgba = np.asarray(Image.open(picture).convert("RGBA"), float)
    return np.stack([bands(original(frames), (PAD + CENTRE[0], PAD + CENTRE[1]), 1.0), bands(seen(rgba), (MIDDLE[0] / PER_UNIT, MIDDLE[1] / PER_UNIT), PER_UNIT)])


def build(local_root: Path, out: Path) -> Path:
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(np.clip(np.rint(ring(light_of(original(local_root / "census" / "frames")))), 0, 255).astype(np.uint8), "RGBA").save(path)
    return path


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui import test_menu_ring_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_menu_ring_build)).wasSuccessful() else 1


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
    before, after = compared(root / "census" / "frames", args.picture)
    for name, a, b in zip(("whole", "right", "bottom", "left", "top"), before, after):
        print(f"{name:7} " + " ".join(f"{v:3.0f}" for v in a) + "  ->  " + " ".join(f"{v:3.0f}" for v in b))
    print(f"largest difference {np.abs(after - before).max():.1f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
