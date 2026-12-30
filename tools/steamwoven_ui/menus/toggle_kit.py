#!/usr/bin/env python3
"""ARC-UI-5675: the round info button of the save and load windows (art 747 `TextToggle`, 33 x 33 units, two frames), made from the original's own picture.

    PY -B tools/steamwoven_ui/menus/toggle_kit.py build [--local-root DIR] --out DIR       # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/menus/toggle_kit.py compare [--local-root DIR] --masters DIR
    PY -B tools/steamwoven_ui/menus/toggle_kit.py self-test

`hardware.texttoggle` is frame 0 (the save's info is on show: the sign burns red) and `hardware.texttoggle_down` frame 1 (the button is down, the info hidden: the sign is dark, the ring's
right and lower side goes out, the dome's upper left is a little lighter). Each is the whole button: the brass ring, the dark groove, the brass dome and the sign, on the art's own 33-unit frame.

Pack first (rule P): the old HD pack's two frames were tried and left. Their outer edge is a row of teeth (the original's pixel steps, enlarged), and frame 1 has green patches in the sign and broken lines.

- `unrolled` finds the light by radius and angle that, laid down round and averaged over each original pixel, gives the original's pixels back. So the groove, the glint and the dome's lit edge are even circles
  about `CENTRE`, and the steps of the pixels, which are no shape (playbook, L5), are gone. The cells of the sign are left out, so the dome runs on under it.
- The brass has the kit's common wear (`brass.py`, SWI-KIT-9); `matched` then sets the light broadly, by sector and radius, to the original's.
- The sign is drawn as shapes at the original's cells: a page of 9 x 11 units with four lines, solid as in the original (rule E), sunk into the dome: a thin dark edge toward the light, and the original's
  light lip along the page's right and lower side.

Reads and writes local files only; no picture is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from functools import lru_cache
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

PARTS = ("hardware.texttoggle", "hardware.texttoggle_down")  # frame 0, frame 1
FOLDER, UNITS, MASTER = "747-TextToggle", 33, 120
PER_UNIT = MASTER / UNITS
FINE = 4                                         # the drawing's own scale over the master
CENTRE = (16.65, 16.15)                          # units: circles fitted to the groove and to the art's outline, which agree within 0.1
OUTER = 15.85                                    # units: the brass ends here; the art's few pixels farther out are its shadow
LAST = 15.3                                      # units: beyond it the original's pixels are half shadow, so the brass goes on in its own light
STEP, TURNS = 0.2, 72                            # units; angles
ROUND, FLAT = 1.5, 0.08                          # how even the light is along the arc and along the radius
GROOVE = (10.3, 11.5)                            # units: the dark groove between the dome and the ring: where the original's light is half gone on each side
BESIDE = (9.8, 11.9)                             # units: the dome's and the ring's light is taken from here and carried on to the groove's edges
GROOVE_LIGHT = 0.05                              # share of that light left in the groove
QUIET = 7.0                                      # units: the dome's flat middle, where the light is evened more
SHADOW, SHADOW_AT, SHADOW_END = (0.45, 0.9), np.radians(55.0), 16.6      # the contact shadow: strength toward the light and away from it, direction (y down), end in units
WEAR, LIT = 1.1, 0.0                            # the common wear; its lit edge is not needed, the glint is the original's
CRISP = (1.6, 5, 1.2)                            # px of the softness taken out, px of the neighbours, how much of it
TRIM = (0.8, 1.25)                               # the most one round of `matched` changes a place
RINGS = ((0.0, 4.5), (4.5, 8.0), (8.0, 10.0), (10.0, 12.0), (12.0, 13.7), (13.7, 15.4))     # units: the radii `sectors` measures between
PAGE = (12, 10, 21, 21)                          # x0, y0, x1, y1, units: the sign's outline, one unit wide
LINES = ((14, 12, 19), (14, 14, 17), (14, 16, 19), (15, 18, 19))      # x0, y0, x1: the lines, one unit high
INKS = ((255, 0, 0), (97, 20, 20))               # the sign in frame 0 and in frame 1: the original's one colour each
EDGE, EDGE_INK = 0.22, 0.45                      # units, share of the light: the sunk sign's dark edge toward the light
LIP, LIP_INK = 0.75, (143, 116, 69)              # units, colour: the lit lip beyond the page's right and lower side
LUMA = np.array([0.299, 0.587, 0.114])


class ToggleError(Exception):
    """An input that cannot be used."""


def original(local_root: Path, number: int) -> np.ndarray:
    path = local_root / "census" / "frames" / FOLDER / f"f{number}.png"
    if not path.is_file():
        raise ToggleError(f"{path} not found")
    art = np.asarray(Image.open(path).convert("RGBA"), float)
    if art.shape[:2] != (UNITS, UNITS):
        raise ToggleError(f"{path} is not {UNITS} x {UNITS}")
    return art


def sign_cells() -> np.ndarray:
    """True on the original's cells that show the sign or its lip."""
    out = np.zeros((UNITS, UNITS), bool)
    x0, y0, x1, y1 = PAGE
    out[y0:y1 + 1, x0:x1 + 1] = True
    out[y0 + 1:y1 - 1, x0 + 1:x1 - 1] = False
    for left, top, right in LINES:
        out[top, left:right] = True
    return out


def distance(size: int, scale: float) -> tuple[np.ndarray, np.ndarray]:
    """Radius (units) and angle (y down) of each pixel's middle about the button's middle."""
    yy, xx = (np.mgrid[:size, :size] + 0.5) / scale
    return np.hypot(xx - CENTRE[0], yy - CENTRE[1]), np.arctan2(yy - CENTRE[1], xx - CENTRE[0]) % (2 * np.pi)


@lru_cache(maxsize=1)
def evenness(rows: int) -> np.ndarray:
    """What holds the light even along the arc and along the radius; the same for every picture."""
    one = np.eye(rows * TURNS).reshape(-1, rows, TURNS)
    calm = np.clip(QUIET / np.maximum(np.arange(rows) * STEP, STEP), 1, 12)      # toward the middle the angles crowd together, and the dome is flat
    along = ((np.roll(one, 1, 2) - 2 * one + np.roll(one, -1, 2)) * calm[None, :, None]).reshape(rows * TURNS, -1)
    across = np.zeros_like(one)
    across[:, 1:-1] = one[:, 2:] - 2 * one[:, 1:-1] + one[:, :-2]
    across = (across * np.clip(calm, 1, 6)[None, :, None] ** 1.5).reshape(rows * TURNS, -1)
    return ROUND * along @ along.T + FLAT * across @ across.T + 1e-6 * np.eye(rows * TURNS)


def unrolled(art: np.ndarray) -> np.ndarray:
    """RGB by radius (from 0, `STEP`) and angle (`TURNS`): the light of a round button whose means over the art's pixels are the art."""
    rows = int(round(OUTER / STEP)) + 2
    far, _ = distance(UNITS, 1.0)
    ys, xs = np.nonzero((art[..., 3] > 127) & (far < LAST) & ~sign_cells())
    part = (np.arange(5) + 0.5) / 5
    sy, sx = (grid.ravel() for grid in np.meshgrid(part, part, indexing="ij"))
    dx, dy = xs[:, None] + sx - CENTRE[0], ys[:, None] + sy - CENTRE[1]
    r, t = np.hypot(dx, dy) / STEP, np.arctan2(dy, dx) % (2 * np.pi) / (2 * np.pi) * TURNS
    r0, t0 = np.clip(np.floor(r).astype(int), 0, rows - 2), np.floor(t).astype(int)
    fr, ft = np.clip(r - r0, 0, 1), t - t0
    lay = np.zeros((len(ys), rows * TURNS))
    which = np.repeat(np.arange(len(ys))[:, None], part.size ** 2, 1)
    for a, b, weight in ((0, 0, (1 - fr) * (1 - ft)), (1, 0, fr * (1 - ft)), (0, 1, (1 - fr) * ft), (1, 1, fr * ft)):
        np.add.at(lay, (which, (r0 + a) * TURNS + (t0 + b) % TURNS), weight / part.size ** 2)
    system = lay.T @ lay + evenness(rows)
    return np.clip(np.linalg.solve(system, lay.T @ art[ys, xs][:, :3]).reshape(rows, TURNS, 3), 0, 255)


def reduced(fine: np.ndarray) -> np.ndarray:
    size = fine.shape[0] // FINE
    return fine.reshape(size, FINE, size, FINE, -1).mean((1, 3))


def crisp(picture: np.ndarray) -> np.ndarray:
    """The edges of the ring, groove and dome as sharp as new material, without a halo: no pixel leaves the range of its neighbours (as `menu_backdrop.crisp`)."""
    low, high = (kind(picture, (CRISP[1], CRISP[1], 1)) for kind in (ndi.minimum_filter, ndi.maximum_filter))
    soft = np.dstack([ndi.gaussian_filter(picture[..., c], CRISP[0]) for c in range(3)])
    return np.clip(picture + CRISP[2] * (picture - soft), low, high)


def metal(light: np.ndarray) -> np.ndarray:
    """The button without its sign, RGBA 0..255 on the master."""
    far, turn = distance(MASTER * FINE, PER_UNIT * FINE)
    wide = np.concatenate([light, light[:, :4]], axis=1)
    middle = sum(GROOVE) / 2
    from_radius = np.where(far < middle, np.minimum(far, BESIDE[0]), np.clip(far, BESIDE[1], LAST))
    at = [from_radius / STEP, turn / (2 * np.pi) * TURNS]
    colour = np.dstack([ndi.map_coordinates(wide[..., c], at, order=1) for c in range(3)])
    colour *= np.clip(np.maximum(GROOVE[0] - far, far - GROOVE[1]) * PER_UNIT + 0.5, GROOVE_LIGHT, 1)[..., None]
    cover = np.clip((OUTER - far) * PER_UNIT * FINE + 0.5, 0, 1)
    small, face = reduced(np.clip(colour, 0, 255)), reduced(cover)[..., 0]
    small = crisp(small)
    small = brass.worn(small, face * np.clip((small @ LUMA - 12) / 20, 0, 1), strength=WEAR, edge=LIT)       # the groove is no brass
    far, turn = distance(MASTER, PER_UNIT)
    shade = (SHADOW[0] + (SHADOW[1] - SHADOW[0]) * np.clip(0.5 + 0.7 * np.cos(turn - SHADOW_AT), 0, 1)) * np.clip((SHADOW_END - far) / (SHADOW_END - OUTER), 0, 1)
    alpha = face + (1 - face) * shade
    return np.dstack([small * (face / np.maximum(alpha, 1e-6))[..., None], alpha * 255])


def box(x0: float, y0: float, x1: float, y1: float) -> np.ndarray:
    """0..1: the share of each master pixel inside the rectangle (units)."""
    at = np.arange(MASTER)
    row, column = (np.clip(np.minimum(at + 1, high * PER_UNIT) - np.maximum(at, low * PER_UNIT), 0, 1) for low, high in ((y0, y1), (x0, x1)))
    return row[:, None] * column[None, :]


def sign(ink: tuple[int, int, int]) -> list[tuple[np.ndarray, np.ndarray]]:
    """The layers of the sign from below, each as colour and cover: the lip, the ink, the dark edge inside the ink."""
    x0, y0, x1, y1 = PAGE
    strokes = [(x0, y0, x1, y0 + 1), (x0, y1 - 1, x1, y1), (x0, y0 + 1, x0 + 1, y1 - 1), (x1 - 1, y0 + 1, x1, y1 - 1)] + [(left, top, right, top + 1) for left, top, right in LINES]
    face = np.clip(sum(box(*stroke) for stroke in strokes), 0, 1)
    wall = [(x0, y0, x1, y0 + EDGE), (x0, y0 + EDGE, x0 + EDGE, y1), (x0 + 1, y1 - 1, x1 - 1, y1 - 1 + EDGE), (x1 - 1, y0 + 1, x1 - 1 + EDGE, y1 - 1)]
    wall += [(left, top, right, top + EDGE) for left, top, right in LINES] + [(left, top + EDGE, left + EDGE, top + 1) for left, top, _ in LINES]
    lip = np.clip(box(x1, y0, x1 + LIP, y1 + LIP) + box(x0, y1, x1, y1 + LIP), 0, 1)
    colour = np.array(ink, float)
    return [(np.array(LIP_INK, float), lip), (colour, face), (colour * EDGE_INK, np.clip(sum(box(*edge) for edge in wall), 0, 1))]


def signed(button: np.ndarray, number: int) -> np.ndarray:
    out = button.copy()
    for colour, cover in sign(INKS[number]):
        out[..., :3] = out[..., :3] * (1 - cover[..., None]) + colour * cover[..., None]
    return out


def at_original_size(part: np.ndarray) -> np.ndarray:
    """The part on black, RGB, averaged over the original's pixels."""
    flat = np.clip(part[..., :3] * part[..., 3:] / 255, 0, 255).astype(np.float32)
    return np.dstack([np.asarray(Image.fromarray(flat[..., c], "F").resize((UNITS, UNITS), Image.BOX), float) for c in range(3)])


def sectors(picture: np.ndarray) -> np.ndarray:
    """Mean RGB at the original's size without the sign: eight 45 degree sectors (the first about 0 degrees, y down) by `RINGS`."""
    far, turn = distance(UNITS, 1.0)
    which, free = np.floor((np.degrees(turn) + 22.5) % 360 / 45).astype(int), ~sign_cells()
    return np.array([[picture[free & (which == k) & (far >= low) & (far < high)].mean(0) for low, high in RINGS] for k in range(8)])


def matched(light: np.ndarray, art: np.ndarray) -> np.ndarray:
    """The light set broadly, by sector and radius, so the finished button has the original's mean colours there."""
    want, given = sectors(art[..., :3]), light
    middles = [(low + high) / 2 for low, high in RINGS]
    row = np.interp(np.arange(light.shape[0]) * STEP, middles, range(len(RINGS)))
    grid = np.meshgrid(row, np.arange(TURNS) * 8 / TURNS, indexing="ij")
    for _ in range(4):
        share = np.clip((want + 6) / (sectors(at_original_size(metal(given))) + 6), *TRIM)
        gain = np.concatenate([share, share[:1]]).transpose(1, 0, 2)
        given = np.clip(given * np.dstack([ndi.map_coordinates(gain[..., c], grid, order=1) for c in range(3)]), 0, 255)
    return given


def button(art: np.ndarray, number: int) -> np.ndarray:
    return signed(metal(matched(unrolled(art), art)), number)


def build(local_root: Path, out: Path) -> dict[str, str]:
    out.mkdir(parents=True, exist_ok=True)
    made = {}
    for number, name in enumerate(PARTS):
        path = out / f"{name}.png"
        Image.fromarray(np.clip(np.rint(button(original(local_root, number), number)), 0, 255).astype(np.uint8), "RGBA").save(path)
        made[name] = hashlib.sha256(path.read_bytes()).hexdigest()
    return made


def compare(local_root: Path, masters: Path) -> float:
    """Prints the mean luma by sector and radius, original -> part; returns the largest difference."""
    worst = 0.0
    for number, name in enumerate(PARTS):
        part = np.asarray(Image.open(masters / f"{name}.png").convert("RGBA"), float)
        before, after = (sectors(picture) @ LUMA for picture in (original(local_root, number)[..., :3], at_original_size(part)))
        print(f"{name}: degrees  luma by radius " + "  ".join(f"{low:g}-{high:g}" for low, high in RINGS) + ", original -> part")
        for k in range(8):
            print(f"{k * 45:7d}  " + "  ".join(f"{a:3.0f}->{b:3.0f}" for a, b in zip(before[k], after[k])))
        worst = max(worst, float(np.abs(after - before).max()))
    print(f"largest difference {worst:.1f}")
    return worst


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.menus import test_toggle_kit
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_toggle_kit)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("self-test")
    for name, folder in (("build", "--out"), ("compare", "--masters")):
        command = sub.add_parser(name)
        command.add_argument(folder, type=Path, required=True)
        command.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    try:
        if args.command == "compare":
            compare(root, args.masters)
        elif root.resolve() not in args.out.resolve().parents:
            print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
            return 2
        else:
            print(json.dumps(build(root, args.out), indent=1))
    except (ToggleError, OSError) as error:
        print(f"toggle_kit: {error}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
