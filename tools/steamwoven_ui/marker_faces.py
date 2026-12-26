#!/usr/bin/env python3
"""The faces of the map note's marker buttons (arts 145, 146, 148, `plate.mmb_chest`, `_note`, `_skull`) at the original's places. (ARC-UI-6170)

    PY -B tools/steamwoven_ui/marker_faces.py --out DIR [--local-root DIR]          # PY: the private venv of schematic.py (numpy, scipy, Pillow)

A face fills the pane's small ring (`StripPaneParts.SmallRing`), but the original's dome does not stand in the ring's middle: it lies about a unit up and left of it, and the space it leaves at the lower right is a
crescent of brass, dim at rest and lit when pressed. So a face is one circle about the ring's middle with, inside it:

- the crescent, the original's own brass between dome and ring, taken along the circle and smoothed only that way, with the common wear of `brass.py`;
- the accepted socket dome of `ring_kit.py`, about the original dome's middle;
- the accepted sign (the map markers' drawing, `ring_kit.marker_symbol`), at its accepted size, moved in each state until it lies on the original's sign: the place of the best agreement of light over the sign's box.

Nothing is generated. Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import dataclasses
import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(1, str(Path(__file__).resolve().parents[2]))
import brass  # noqa: E402
import fit  # noqa: E402
import menu_backdrop as mb  # noqa: E402
from tools.steamwoven_ui import ring_kit, school_kit  # noqa: E402

UNITS, MASTER = 23, 84                             # the art's side and the master's
K = MASTER / UNITS                                 # master px a unit
RING = (11.55, 11.40)                              # units of the art: the middle of the pane's small ring (StripPaneParts.SmallRing)
CANVAS = (RING[0] - UNITS / 2, RING[1] - UNITS / 2)      # where the viewer lays the face's corner, units of the art: the face's own middle on the ring's
REACH = 11.1                                       # units: the face's circle, a tenth under the ring's inner edge
DOME, DOME_RADIUS = (10.5, 10.5), 10.6             # units of the art: the original's dome, fitted to where the brass begins
PANE_AT = ((145, (17, 71)), (146, (17, 17)), (148, (17, 44)))      # the buttons' corners on the pane's art 200
TURNS, LIGHT = 720, 9.0                            # samples round the crescent; degrees the brass is smoothed along it
LIP, LIP_DEEP = 0.35, 0.6                          # units, share: the dark line where the dome meets the brass
FINE = 12                                          # the sign's drawing, pixels a master pixel, one way
NAMES = dict(fit.MARKER_FACES)
STATES = {"idle": "", "pressed": "_pressed"}


def art(local_root: Path, folder: str, number: int) -> Image.Image:
    path = local_root / "census" / "frames" / folder / f"f{number}.png"
    if not path.is_file():
        raise mb.MenuError(f"{path} not found")
    return Image.open(path).convert("RGBA")


def distance(x: float, y: float) -> np.ndarray:
    """Units from a point of the art, for every master pixel's middle."""
    rows, columns = np.mgrid[:MASTER, :MASTER] + 0.5
    return np.hypot(columns / K + CANVAS[0] - x, rows / K + CANVAS[1] - y)


def crescent(local_root: Path, state: str) -> np.ndarray:
    """The brass between dome and ring as the original has it, RGB on the master's canvas: read from inner to outer edge at every angle about the dome's middle on the pane with its buttons (the median of three), and smoothed along the circle."""
    scenes = []
    for number, (x, y) in PANE_AT:
        pane = art(local_root, "200-MpWt_Rot", 0)
        pane.alpha_composite(art(local_root, f"{number}-{NAMES[number]}", ring_kit.STATE_FRAMES[state]), (x, y))
        scenes.append(np.asarray(pane.convert("RGB"), float)[y - 6:y + UNITS + 6, x - 6:x + UNITS + 6])
    scene = np.median(scenes, axis=0)
    turns = np.arange(TURNS) * 2 * np.pi / TURNS
    steps = np.linspace(0, 1, 9)[:, None]
    inner, outer = np.full(TURNS, DOME_RADIUS), outer_edge(turns)
    wide = outer - inner
    far = inner + 0.35 + steps * np.maximum(wide - 0.5, 0)
    at = [DOME[1] + far * np.sin(turns) + 6 - 0.5, DOME[0] + far * np.cos(turns) + 6 - 0.5]
    polar = np.dstack([ndi.map_coordinates(scene[..., c], at, order=1) for c in range(3)])
    known = np.clip((wide - 0.6) / 0.6, 1e-3, 1)                 # where the crescent is thinner than a pixel its colour is its neighbour's
    soft = LIGHT * TURNS / 360
    weight = ndi.gaussian_filter1d(known, soft, mode="wrap")
    polar = np.dstack([ndi.gaussian_filter1d(polar[..., c] * known, soft, axis=1, mode="wrap") / weight for c in range(3)])
    rows, columns = np.mgrid[:MASTER, :MASTER] + 0.5
    dx, dy = columns / K + CANVAS[0] - DOME[0], rows / K + CANVAS[1] - DOME[1]
    turn = np.arctan2(dy, dx) % (2 * np.pi)
    share = (np.hypot(dx, dy) - DOME_RADIUS) / np.maximum(outer_edge(turn) - DOME_RADIUS, 0.05)
    where = [np.clip(share, 0, 1) * 8, turn / (2 * np.pi) * TURNS]
    return np.dstack([ndi.map_coordinates(polar[..., c], where, order=1, mode="grid-wrap") for c in range(3)])


def outer_edge(turn: np.ndarray) -> np.ndarray:
    """How far the ring's inner edge lies from the dome's middle at an angle, units."""
    dx, dy = RING[0] - DOME[0], RING[1] - DOME[1]
    along = dx * np.cos(turn) + dy * np.sin(turn)
    return along + np.sqrt(np.maximum(REACH ** 2 - (dx ** 2 + dy ** 2 - along ** 2), 0))


def dome(local_root: Path, ring: ring_kit.Ring, state: str) -> np.ndarray:
    """The accepted socket dome, about the original dome's middle."""
    own = dataclasses.replace(ring.circle, cx=DOME[0] - CANVAS[0], cy=DOME[1] - CANVAS[1], radius=round(DOME_RADIUS - ring.circle.trim, 3))
    return mb.array(ring_kit.dome_plate(local_root, dataclasses.replace(ring, circle=own), ring_kit.MARKER_REFLECTION_GAIN[state]))


def sign(local_root: Path, ring: ring_kit.Ring, state: str) -> np.ndarray:
    """The accepted sign at its accepted size, premultiplied RGBA at `FINE` pixels a master pixel."""
    symbol = ring_kit.marker_symbol(local_root, ring.name)
    x0, y0, x1, y1 = ring_kit.SYMBOL_BOXES[ring.name]
    scale = math.sqrt((x1 - x0) * (y1 - y0) / (symbol.w * symbol.h)) * K * FINE
    picture = mb.array(school_kit.resampled(symbol, round(symbol.w * scale), round(symbol.h * scale)))
    if state == "idle":
        picture[..., :3] *= ring_kit.IDLE_DIM[ring.name]
    picture[..., :3] *= picture[..., 3:] / 255
    return picture


def laid(face: np.ndarray, picture: np.ndarray, x: float, y: float) -> np.ndarray:
    """The face with the sign's middle at (x, y), units of the art, to a twelfth of a master pixel."""
    left, top = round((x - CANVAS[0]) * K * FINE - picture.shape[1] / 2), round((y - CANVAS[1]) * K * FINE - picture.shape[0] / 2)
    canvas = np.zeros((MASTER * FINE, MASTER * FINE, 4))
    canvas[top:top + picture.shape[0], left:left + picture.shape[1]] = picture
    small = canvas.reshape(MASTER, FINE, MASTER, FINE, 4).mean((1, 3))
    share = small[..., 3:] / 255
    return np.dstack([face[..., :3] * (1 - share) + small[..., :3], face[..., 3]])


def seen(face: np.ndarray, x: float = 0.0, y: float = 0.0) -> np.ndarray:
    """The light of a face at the art's own pixels, the face moved by (x, y) units: each pixel the mean of what lies on it."""
    light = face[..., :3] @ mb.LUMA
    across = (np.arange(UNITS * 8) + 0.5) / 8
    at = np.meshgrid((across - CANVAS[1] - y) * K - 0.5, (across - CANVAS[0] - x) * K - 0.5, indexing="ij")
    return ndi.map_coordinates(light, at, order=1, mode="nearest").reshape(UNITS, 8, UNITS, 8).mean((1, 3))


def offset(face: np.ndarray, original: np.ndarray, box: tuple[int, int, int, int]) -> tuple[float, float]:
    """How far the face's sign stands from the original's, units: the opposite of the shift with which their light agrees best (correlation over the sign's box and a unit round it), to about a hundredth."""
    x0, y0, x1, y1 = box
    view = np.s_[max(y0 - 1, 0):y1 + 1, max(x0 - 1, 0):x1 + 1]
    want = (original @ mb.LUMA)[view]
    def worth(x: float, y: float) -> float:
        return float(np.corrcoef(seen(face, x, y)[view].ravel(), want.ravel())[0, 1])
    best, step = (0.0, 0.0), 0.8
    most = worth(*best)
    while step >= 0.008:
        around = {at: worth(*at) for at in ((best[0] + i * step, best[1] + j * step) for i in (-1, 0, 1) for j in (-1, 0, 1) if i or j)}
        better = max(around, key=around.__getitem__)
        if around[better] <= most + 1e-9:
            step /= 2
        else:
            best, most = better, around[better]
    return -best[0], -best[1]


def original_of(local_root: Path, ring: ring_kit.Ring, state: str) -> np.ndarray:
    return np.asarray(art(local_root, ring.folder, ring_kit.STATE_FRAMES[state]).convert("RGB"), float)


def ground(local_root: Path, ring: ring_kit.Ring, state: str) -> np.ndarray:
    """Crescent and dome, RGBA, one circle about the ring's middle."""
    rim = distance(*RING)
    cover = np.clip((REACH - rim) * K + 0.5, 0, 1)
    under = distance(*DOME) - DOME_RADIUS
    metal = np.clip(under * K + 0.5, 0, 1) * cover
    picture = crescent(local_root, state)
    picture *= (1 - LIP_DEEP * np.exp(-np.clip(under, 0, None) / LIP))[..., None]
    picture = brass.worn(picture, metal, at=(360, 250), strength=0.8, edge=0.0)
    face = dome(local_root, ring, state)
    share = np.clip(-under * K + 0.5, 0, 1)[..., None]
    return np.dstack([face[..., :3] * share + picture * (1 - share), 255 * cover])


def faces(local_root: Path, ring: ring_kit.Ring) -> dict[str, np.ndarray]:
    """Both states, each with its sign on the original's."""
    box = ring_kit.SYMBOL_BOXES[ring.name]
    done = {}
    for state in STATES:
        under, picture, original = ground(local_root, ring, state), sign(local_root, ring, state), original_of(local_root, ring, state)
        x, y = (box[0] + box[2]) / 2, (box[1] + box[3]) / 2
        nearest = math.inf
        for _ in range(8):
            face = laid(under, picture, x, y)
            off = offset(face, original, box)
            if math.hypot(*off) < nearest:
                nearest, done[state] = math.hypot(*off), face
            if nearest < 0.02:
                break
            x, y = x - off[0] * 0.8, y - off[1] * 0.8
    return done


def build(local_root: Path, out: Path, names=tuple(NAMES.values())) -> dict:
    out.mkdir(parents=True, exist_ok=True)
    files, off = {}, {}
    for name in names:
        ring = ring_kit.ring_named(name)
        for state, face in faces(local_root, ring).items():
            ident = f"plate.{name}{STATES[state]}"
            files[ident] = mb.save(face, out / f"{ident}.png")
            off[ident] = [round(v, 3) for v in offset(face, original_of(local_root, ring, state), ring_kit.SYMBOL_BOXES[name])]
    return {"tool": "marker_faces.py", "files": files, "sign_off_units": off}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True, help="a folder of the task, never the shared masters/")
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.local_root is None:
        args.local_root = fit.default_local_root()
    if args.out.resolve() == (args.local_root / "masters").resolve():
        print("MARKER FACES: --out DIR, a folder of the task (the shared masters are placed after the owner's OK)", file=sys.stderr)
        return 2
    record = build(args.local_root, args.out)
    (args.out / "marker_faces.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    for ident, (x, y) in record["sign_off_units"].items():
        print(f"{ident}: sign {x:+.3f}, {y:+.3f} units off the original's")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
