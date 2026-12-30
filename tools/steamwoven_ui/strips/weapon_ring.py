#!/usr/bin/env python3
"""The three faces of the magick weapon's button (`plate.magickweapon_butt`, `_hover`, `_pressed`, art 563) with a ring of their own (ARC-UI-6256).

    PY -B tools/steamwoven_ui/strips/weapon_ring.py build --out DIR [--local-root DIR]          # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/strips/weapon_ring.py compare DIR [--local-root DIR]              # the ring's mean luma by sector, original | DIR
    PY -B tools/steamwoven_ui/strips/weapon_ring.py self-test

`big_button_kit.py` cuts the button from the old HD pack's frames. The pack drew the ring with a torn silvery edge at the lower right and at the left, where the original's brass is dull. Here the dome, its glint and the sign stay the
pack's, pixel by pixel, and so does the cut; the ring round them is made anew: its light by radius and angle is read from the original's frame of the same state (`hud_ring_build.unrolled`, so the steps of the original's pixels do not come
along), and it carries the kit's common wear (`brass.py`). Outside the ring, at the lower right, the original's frame holds the ring's dark brown foot, which hides the steel cover of the strip's dial there; the faces carry it too
(`grounded`), so the viewer draws them uncut (`AreaKitRoundParts`). Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.menus import big_button_kit  # noqa: E402
from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.strips import hud_ring_build  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

BUTTON = next(button for button in big_button_kit.BUTTONS if button.art == 563)
CENTRE = (BUTTON.circle.cx, BUTTON.circle.cy)       # units from the art's corner
SEEN = (14.0, 18.8)                                 # units: the radii whose light is solved
STEP, TURNS = 0.2, 90                               # units; angles
LAST = 17.6                                         # units: the original's pixels beyond are half ground, so the light of the edge goes on
BLACK = (14.4, 15.0)                                # units: the pack's dome ends and the ring's own dark lip is whole; both are black there
METAL = 40.0                                        # luma over which the light is brass and takes the wear
PAD = 3                                             # units added round the art, so the whole edge can be read
WEAR, LIT = 1.8, 0.10                               # the common wear and its lit edge
FOOT = (18.2, 19.4, 19.9, 20.4)                      # units: the foot's lighter band, its dark outer line, where it begins to end and where it ends
FOOT_AT = (-12.0, 3.0, 78.0, 92.0)                  # degrees, y down: the foot begins, is whole, begins to end, ends
WARM = 6.0                                          # how far blue stays under red: the original's brass has no cold light
LUMA = np.array([0.299, 0.587, 0.114])


def light_of(original: np.ndarray) -> np.ndarray:
    """RGB by radius and angle of the ring in an RGBA frame of the original, a pixel a unit; clear pixels and the half ones of the edge take the colour of the nearest whole one."""
    frame = np.pad(original.astype(float), ((PAD, PAD), (PAD, PAD), (0, 0)))
    yy, xx = np.mgrid[:frame.shape[0], :frame.shape[1]] + 0.5
    far = np.hypot(xx - PAD - CENTRE[0], yy - PAD - CENTRE[1])
    empty = (frame[..., 3] < 255) | (far > LAST + 0.2)
    near = ndi.distance_transform_edt(empty, return_distances=False, return_indices=True)
    return hud_ring_build.unrolled(frame[..., :3][tuple(near)], (PAD + CENTRE[0], PAD + CENTRE[1]), SEEN, TURNS, STEP)


def ringed(face: np.ndarray, light: np.ndarray) -> np.ndarray:
    """The face (RGBA) with the ring of `light` laid round its dome; the alpha stays."""
    height, width = face.shape[:2]
    yy, xx = np.mgrid[:height, :width] + 0.5
    dx, dy = xx * BUTTON.circle.width / width - CENTRE[0], yy * BUTTON.circle.height / height - CENTRE[1]
    far, turn = np.hypot(dx, dy), np.arctan2(dy, dx)
    at = [(np.clip(far, SEEN[0], LAST) - SEEN[0]) / STEP, turn % (2 * np.pi) / (2 * np.pi) * light.shape[1]]
    wide = np.concatenate([light, light[:, :4]], axis=1)
    colour = np.clip(np.dstack([ndi.map_coordinates(wide[..., c], at, order=1) for c in range(3)]), 0, 255)
    cover = np.clip((colour @ LUMA - METAL / 2) / METAL, 0, 1) * np.clip((far - BLACK[0]) / (BLACK[1] - BLACK[0]), 0, 1)
    colour = brass.worn(colour, cover, strength=WEAR, edge=LIT)
    colour[..., 2] = np.minimum(colour[..., 2], np.maximum(colour[..., 0] - WARM, 0))
    share = np.clip((far - BLACK[0]) / (BLACK[1] - BLACK[0]), 0, 1)[..., None]
    out = face.astype(float)
    out[..., :3] = out[..., :3] * (1 - share) + colour * share
    return out


def grounded(face: np.ndarray, frame: np.ndarray) -> np.ndarray:
    """The face over the ring's dark foot at the lower right, its two tones read from the original's frame (`frame`, a pixel a unit)."""
    def places(shape):
        yy, xx = np.mgrid[:shape[0], :shape[1]] + 0.5
        dx, dy = xx * BUTTON.circle.width / shape[1] - CENTRE[0], yy * BUTTON.circle.height / shape[0] - CENTRE[1]
        return np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
    far, turn = places(frame.shape)
    seen = (frame[..., 3] == 255) & (turn > 15) & (turn < 75)
    tones = [np.median(frame[seen & (far >= a) & (far < b)][:, :3], axis=0) for a, b in ((FOOT[0], FOOT[1]), (FOOT[1], 25.0))]
    far, turn = places(face.shape)
    dark = np.clip((far - FOOT[1] + 0.3) / 0.6, 0, 1)[..., None]
    foot = (tones[0] * (1 - dark) + tones[1] * dark) * (1 + 0.6 * (brass.field(far.shape) - 1))[..., None]
    around = np.clip((turn - FOOT_AT[0]) / (FOOT_AT[1] - FOOT_AT[0]), 0, 1) * np.clip((FOOT_AT[3] - turn) / (FOOT_AT[3] - FOOT_AT[2]), 0, 1)
    under = np.clip((FOOT[3] - far) / (FOOT[3] - FOOT[2]), 0, 1) * around * (far > 17)
    own = face[..., 3] / 255
    alpha = own + (1 - own) * under
    colour = (face[..., :3] * own[..., None] + foot * ((1 - own) * under)[..., None]) / np.maximum(alpha, 1e-6)[..., None]
    return np.dstack([np.where(under[..., None] > 0, colour, face[..., :3]), alpha * 255])


def sectors(picture: np.ndarray) -> np.ndarray:
    """Mean luma of the ring, 15 to 17.6 units, in eight sectors of 45 degrees: right, lower right, below, lower left, left, upper left, above, upper right."""
    height, width = picture.shape[:2]
    yy, xx = np.mgrid[:height, :width] + 0.5
    dx, dy = xx * BUTTON.circle.width / width - CENTRE[0], yy * BUTTON.circle.height / height - CENTRE[1]
    far, part = np.hypot(dx, dy), ((np.degrees(np.arctan2(dy, dx)) + 22.5) % 360 // 45).astype(int)
    luma, ring = picture[..., :3].astype(float) @ LUMA, (far > 15) & (far < LAST) & (picture[..., 3] > 200)
    return np.array([luma[ring & (part == k)].mean() for k in range(8)])


def original(local_root: Path, state: str) -> np.ndarray:
    return np.asarray(Image.open(local_root / "census" / "frames" / BUTTON.folder / f"f{BUTTON.frames[state]}.png").convert("RGBA"))


def build(local_root: Path, out: Path) -> list[Path]:
    parts = big_button_kit.button_parts(local_root, BUTTON)
    out.mkdir(parents=True, exist_ok=True)
    written = []
    for state in BUTTON.frames:
        ident = big_button_kit.ident_of(BUTTON, state)
        part = parts[ident]
        face = np.frombuffer(bytes(part.data), np.uint8).reshape(part.h, part.w, 4)
        path, frame = out / f"{ident}.png", original(local_root, state)
        Image.fromarray(np.clip(np.rint(grounded(ringed(face, light_of(frame)), frame)), 0, 255).astype(np.uint8), "RGBA").save(path)
        written.append(path)
    return written


def compare(local_root: Path, folder: Path) -> None:
    print("state    picture   right  l.right  below  l.left  left  u.left  above  u.right")
    for state in BUTTON.frames:
        for name, picture in (("original", original(local_root, state)), ("kit", np.asarray(Image.open(folder / f"{big_button_kit.ident_of(BUTTON, state)}.png").convert("RGBA")))):
            print(f"{state:8} {name:8}" + "".join(f"{value:7.0f}" for value in sectors(picture)))


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.strips import test_weapon_ring
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_weapon_ring)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, check = sub.add_parser("build"), sub.add_parser("compare")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    check.add_argument("folder", type=Path)
    for command in (make, check):
        command.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    try:
        if args.command == "compare":
            compare(root, args.folder)
            return 0
        out = args.out.resolve()
        if not out.is_relative_to((root).resolve()) or out == (root / "masters").resolve():
            print("weapon_ring: --out must lie below the local kit folder and not be its masters/ (kit_install.py installs)", file=sys.stderr)
            return 2
        for path in build(root, out):
            print(f"weapon_ring: {path}")
    except (OSError, big_button_kit.BigButtonError) as failure:
        print(f"weapon_ring: an input is missing: {failure}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
