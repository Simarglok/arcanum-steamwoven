#!/usr/bin/env python3
"""ARC-UI-5997: whole wood round the sockets of Back and Next on the menu strip's board (`board.charcreatebottombar`, art 335), from the original's own picture.

    PY -B tools/steamwoven_ui/menu_socket_build.py build --out DIR [--local-root DIR] [--board PNG]       # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/menu_socket_build.py compare BOARD [--local-root DIR]                        # the wood's mean colour by eight sectors: the original's and a board's
    PY -B tools/steamwoven_ui/menu_socket_build.py self-test

Only the two sockets are made anew: the two recesses over and under each button, their edges, the wood between them and the wood round the ring (`seat`). Everything else of the board that is there
(`--board`, else the installed master) keeps its pixels. The way is that of the play screen's strip (`bottom_strip_build`):

- wood: each field (the board, the upper and the lower recess) keeps the original's figure, light and soft shadow, enlarged within the field, with the fibre of a drawn wood as strong as the
  original's own grain; under the ring the wood is carried on from round it, and the ring's opening is the dark hole that the original shows round the dome;
- the recesses' straight edges keep the original's pixel rows, even along; the two arcs are true circles, read along the circle and drawn along it.

The viewer casts the button's soft round shadow over the board (`AreaKitRoundParts`), and the original's picture has its own already, so the wood is made lighter by exactly that shadow
(`shade`, as `menu_ring_build.dome_shade`): what the player sees is the original's one shadow. Local art in, local art out; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[2]
for entry in (str(ROOT), str(ROOT / "tools" / "steamwoven_ui")):
    if entry not in sys.path:
        sys.path.insert(0, entry)

import bottom_strip_build as bs  # noqa: E402
import top_strip_build as ts  # noqa: E402
from tools.steamwoven_ui import menu_ring_build as mr, prompt_library, school_kit  # noqa: E402

PART = "board.charcreatebottombar"
KX, KY, UNITS, SIZE = bs.KX, bs.KY, bs.UNITS, bs.SIZE
TOP, FOOT = 10, 149                                          # units: the recesses' first row, and the row after the last
RING = 36.2                                                  # units from the ring's middle: nearer it the original shows brass or its soft pixels
HOLE = 29.4                                                  # units from the dome's middle: the dark opening; the ring is opaque from 28 to its edge
WELL = np.array([4.0, 3.0, 4.0])                             # the colour of the opening: the original's gap round the dome
REACH, SOFT = 50.0, 7.0                                      # units from the ring's middle: the new wood, and over how much it passes into the old
BESIDE = 15.0                                                # units: beside a recess the new wood runs out along the grain within this, each fibre ending somewhere else
RIM = (2.6, 1.6)                                             # units outside a recess that are made anew with it (the old master's edges stand up to 1.5 units off), and over how much more they pass into the old wood
ALONG, LEVEL, SIDE = 1.6, 2.5, 1.0                           # units: how far an arc, a level edge and an upright one are evened along themselves
TIP = (54.2, 1.25)                                           # units: the upper recess's right light ends in a point: its lowest row at the recess's side, and how much it rises a column
FIBRE = 1.35                                                 # the drawn fibre against the original's own grain, so that the wood is as crisp as the rest of the strip
CRISP = (0.7, 0.8)                                           # an arc's line is set off from what lies this far (units) on both sides of it, by this share
LINE = (-2.6, 4.0)                                           # units from an arc: its line and the edge of its shadow


@dataclass(frozen=True)
class Socket:
    corner: tuple[int, int]                                  # units: the button's corner in the strip
    left: int                                                # the recesses' first column, and the column after the last
    right: int
    upper: tuple[float, float, float]                        # the circle of the upper arc's bright line, from the button's corner: middle and radius
    lower: tuple[float, float, float]                        # the circle of the lower arc's edge


SOCKETS = (Socket((69, 55), 62, 134, (27.91, 25.91, 43.77), (29.54, 29.74, 46.18)), Socket((675, 55), 667, 739, (27.78, 27.12, 45.20), (28.55, 29.77, 46.19)))


def ring_middle(socket: Socket) -> tuple[float, float]:
    return socket.corner[0] + mr.CENTRE[0], socket.corner[1] + mr.CENTRE[1]


def circle(socket: Socket, which: str) -> tuple[float, float, float]:
    x, y, r = getattr(socket, which)
    return socket.corner[0] + x, socket.corner[1] + y, r


def off(at: tuple[float, float, float], x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """Distance from the circle's line, units: outside it, which is the recess, positive."""
    return np.hypot(x - at[0], y - at[1]) - at[2]


def places() -> tuple[np.ndarray, np.ndarray]:
    yy, xx = np.mgrid[:SIZE[1], :SIZE[0]]
    return (xx + 0.5) / KX, (yy + 0.5) / KY


def step(value: np.ndarray) -> np.ndarray:
    """An edge at 0 of a distance in units, one master px soft."""
    return np.clip(value * KX + 0.5, 0, 1)


def seat(socket: Socket, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """How much of the board is made anew (0..1): the recesses with their rim, and the circle of wood round the ring, softly passing into the old wood."""
    mx, my = ring_middle(socket)
    level = np.clip(1 - (np.maximum(TOP - y, y - FOOT) - RIM[0]) / RIM[1], 0, 1)
    rows = np.clip(ndi.gaussian_filter1d(np.random.default_rng(5997).normal(size=512), 2.0) * 1.4 + 0.5, 0, 1)      # half a unit a step
    beside = np.maximum(socket.left - x, x - socket.right) - RIM[0]
    ends = np.interp(y * 2 + (x > (socket.left + socket.right) / 2) * 200, np.arange(512), rows) * (BESIDE - RIM[0]) * 0.5
    box = np.minimum(level, np.clip(1 - (beside - ends) / ((BESIDE - RIM[0]) * 0.5), 0, 1))
    disc = np.clip((REACH - np.hypot(x - mx, y - my)) / SOFT + 1, 0, 1)
    whole = np.maximum(box, disc)
    return whole * whole * (3 - 2 * whole)


def shade(socket: Socket, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """How dark (0..1) the viewer's shadow of the button makes the board."""
    part = school_kit.circles()[int(mr.BUTTONS[0][1].split("-")[0])]
    shadow = school_kit.shadow_of(part)
    past = np.hypot(x - socket.corner[0] - mr.DOME[0] - shadow.offset, y - socket.corner[1] - mr.DOME[1] - shadow.offset) - part.cut
    return shadow.strength / (1 + np.exp(np.clip(1.702 * past / shadow.sigma, -60, 60)))


def recess(socket: Socket, which: str, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """Signed distance into a recess, units: positive inside."""
    middle = ring_middle(socket)[1]
    straight = np.minimum(np.minimum(x - socket.left, socket.right - x), np.minimum(y - TOP, middle - y) if which == "upper" else np.minimum(y - middle, FOOT - y))
    return np.minimum(straight, off(circle(socket, which), x, y))


def read_arc(colour: np.ndarray, at: tuple[float, float, float], usable: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The original's colours along a circle's line at the master points `x`, `y`, the line set off from its two sides (the original's pixels soften it)."""
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    d0 = off(at, gx, gy)
    near = usable & (d0 > LINE[0] - 1.5) & (d0 < LINE[1] + 1.5)
    turn0, d0, c0 = np.arctan2(gy - at[1], gx - at[0])[near], d0[near], colour[near]
    turn, d = np.arctan2(y - at[1], x - at[0]), off(at, x, y)
    out = np.zeros((x.size, 3))
    for i in range(0, x.size, 2000):
        part = slice(i, i + 2000)
        gap = (turn[part, None] - turn0 + np.pi) % (2 * np.pi) - np.pi
        beside = np.exp(-0.5 * (gap * at[2] / ALONG) ** 2)
        there = [(w @ c0) / w.sum(1, keepdims=True) for w in (beside * np.exp(-0.5 * ((d[part, None] + shift - d0) / 0.32) ** 2) + 1e-30 for shift in (0, -CRISP[0], CRISP[0]))]
        out[part] = there[0] + CRISP[1] * (there[0] - (there[1] + there[2]) / 2)
    return np.clip(out, 0, 255)


def edges(socket: Socket, which: str) -> list[tuple[tuple[int, int, int, int], str]]:
    """The straight edges of a recess (x0, y0, x1, y1 in units, the way they run), as far as the arc leaves them."""
    at = circle(socket, which)

    def meets(column: float) -> float:
        drop = np.sqrt(at[2] ** 2 - (column - at[0]) ** 2)
        return at[1] - drop if which == "upper" else at[1] + drop

    left = meets(socket.left + 1)
    if which == "upper":
        return [((socket.left, TOP, socket.left + 2, int(np.ceil(left)) + 1), "y"), ((socket.right - 2, TOP + 1, socket.right, int(np.ceil(TIP[0]))), "y"), ((socket.left, TOP, socket.right, TOP + 2), "x")]
    return [((socket.left, int(left) - 1, socket.left + 2, FOOT), "y"), ((socket.right - 2, int(meets(socket.right - 1)) - 1, socket.right, FOOT), "y"), ((socket.left + 2, FOOT - 2, socket.right, FOOT), "x")]


def socket_plane(art: np.ndarray, fibre: np.ndarray, socket: Socket) -> np.ndarray:
    """The strip with this socket as the original shows it, whole under the ring, at the master's size (only `seat` of it is meant)."""
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    x, y = places()
    brass = np.hypot(gx - ring_middle(socket)[0], gy - ring_middle(socket)[1]) < RING
    into = {which: recess(socket, which, gx, gy) for which in ("upper", "lower")}
    near = (np.abs(gx - ring_middle(socket)[0]) < 75)
    board = near & (into["upper"] < -0.5) & (into["lower"] < -0.5) & (gy > 3)
    grown = np.maximum(into["upper"], into["lower"]) > -1.4
    clean = board & ~brass & ~grown
    whole = np.where((board & ~clean)[..., None], bs.carried_on(art, clean, board), art)
    plane = bs.enlarge(whole, board, FIBRE * fibre)
    for which in ("upper", "lower"):
        field = into[which] > 2.2
        wood = bs.enlarge(art, field, FIBRE * fibre)
        mask = step(recess(socket, which, x, y))[..., None]
        plane = plane * (1 - mask) + wood * mask
        at = circle(socket, which)
        inside = np.minimum(np.minimum(x - socket.left - 1, socket.right - 2 - x), (ring_middle(socket)[1] - y) if which == "upper" else (y - ring_middle(socket)[1]))
        d = off(at, x, y)
        share = np.clip((d - LINE[0]) / 0.8, 0, 1) * np.clip((LINE[1] - d) / 2.0, 0, 1) * step(inside)
        todo = share > 0
        usable = ~brass & (gx > socket.left + 1) & (gx < socket.right - 2) & ((gy < ring_middle(socket)[1]) == (which == "upper"))
        line = np.zeros_like(plane)
        line[todo] = read_arc(art, at, usable, x[todo], y[todo])
        line *= (1 + 0.05 * fibre)[..., None]
        plane = plane * (1 - share[..., None]) + line * share[..., None]
        for (x0, y0, x1, y1), way in edges(socket, which):
            piece = ndi.gaussian_filter1d(art[y0:y1, x0:x1], LEVEL if way == "x" else SIDE, axis=1 if way == "x" else 0, mode="nearest")
            sheet = np.zeros_like(art)
            sheet[y0:y1, x0:x1] = piece
            lit = np.zeros(UNITS[::-1])
            lit[y0:y1, x0:x1] = 1
            full = bs.crisp(sheet)
            cover = bs.crisp(lit)
            colour = full / np.maximum(cover, 1e-3)[..., None] * (1 + 0.05 * fibre)[..., None]
            end = 1.0
            if way == "y" and which == "lower":
                end = step(d)
            elif way == "y":
                end = step(d - 1.2) if x0 == socket.left else step(TIP[0] - (socket.right - x) * TIP[1] - y)
            cover = (cover * end)[..., None]
            plane = plane * (1 - cover) + colour * cover
    return np.clip(plane, 0, 255)


def board(art: np.ndarray, old: np.ndarray, fibre: np.ndarray) -> np.ndarray:
    """The board's master (RGBA 0..255) with both sockets made anew in `old`."""
    x, y = places()
    out = old.astype(float).copy()
    for socket in SOCKETS:
        plane = socket_plane(art[..., :3], fibre, socket)
        hole = step(HOLE - np.hypot(x - socket.corner[0] - mr.DOME[0], y - socket.corner[1] - mr.DOME[1]))[..., None]
        plane = plane / (1 - shade(socket, x, y))[..., None] * (1 - hole) + WELL * hole
        share = seat(socket, x, y)[..., None]
        out[..., :3] = out[..., :3] * (1 - share) + np.clip(plane, 0, 255) * share
    return out


def sectors(picture: np.ndarray, scale: tuple[float, float], socket: Socket, lit: np.ndarray | None = None, radii: tuple[float, float] = (36.5, 45.0)) -> np.ndarray:
    """Mean RGB of the wood round the ring by eight sectors, from the right clockwise."""
    mx, my = ring_middle(socket)
    r, t = np.meshgrid(np.arange(*radii, 0.25), np.radians(np.arange(-22.5, 337.5, 0.5) + 0.25), indexing="ij")
    at = [(my + r * np.sin(t)) * scale[1] - 0.5, (mx + r * np.cos(t)) * scale[0] - 0.5]
    seen = np.dstack([ndi.map_coordinates(picture[..., c] if lit is None else picture[..., c] * (1 - lit), at, order=1) for c in range(3)])
    return (seen * r[..., None]).reshape(len(r), 8, -1, 3).mean((0, 2)) / r.mean()


def original(local_root: Path) -> np.ndarray:
    path = local_root / "census" / "frames" / mr.STRIP / "f0.png"
    image = Image.open(path).convert("RGBA")
    if image.size != UNITS:
        raise bs.StripError(f"art 335 is {image.size}, not {UNITS}")
    return np.asarray(image, float)


def rgba(path: Path) -> np.ndarray:
    image = Image.open(path).convert("RGBA")
    if image.size != SIZE:
        raise bs.StripError(f"{path.name} is {image.size}, not {SIZE}")
    return np.asarray(image)


def build(local_root: Path, old: Path, out: Path) -> Path:
    drawn = local_root / ts.WOOD
    if not drawn.is_file() or ts.sha256(drawn) != ts.WOOD_SHA:
        raise bs.StripError(f"{drawn} is not the picture this rule was measured on")
    picture = np.rint(board(original(local_root), rgba(old), bs.even_fibre(bs.fine_wood(drawn)))).clip(0, 255).astype(np.uint8)
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(picture, "RGBA").save(path)
    return path


def compared(local_root: Path, picture: Path) -> np.ndarray:
    """(socket, original or board as the viewer shows it, sector, RGB)."""
    art, made = original(local_root), rgba(picture).astype(float)
    x, y = places()
    return np.array([[sectors(art, (1, 1), socket), sectors(made, (KX, KY), socket, shade(socket, x, y))] for socket in SOCKETS])


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui import test_menu_socket_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_menu_socket_build)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    make, check = sub.add_parser("build"), sub.add_parser("compare")
    sub.add_parser("self-test")
    make.add_argument("--out", type=Path, required=True)
    make.add_argument("--board", type=Path)
    check.add_argument("picture", type=Path)
    for command in (make, check):
        command.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    if args.command == "build":
        if root.resolve() not in args.out.resolve().parents or args.out.resolve() == (root / "masters").resolve():
            print("the output must lie below the ignored local/steamwoven-ui folder, not in its masters", file=sys.stderr)
            return 2
        print(build(root, args.board or root / "masters" / f"{PART}.png", args.out))
        return 0
    worst = 0.0
    for name, (a, b) in zip(("Back", "Next"), compared(root, args.picture)):
        for sector, one, two in zip(("right", "lower right", "bottom", "lower left", "left", "upper left", "top", "upper right"), a, b):
            print(f"{name} {sector:12}" + " ".join(f"{v:4.0f}" for v in one) + "  ->" + " ".join(f"{v:4.0f}" for v in two))
        worst = max(worst, np.abs(a - b).max())
    print(f"largest difference {worst:.1f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
