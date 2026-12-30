#!/usr/bin/env python3
"""ARC-UI-5997, ARC-UI-6000: the wood of the menu strip's board (`board.charcreatebottombar`, art 335) from the original's own picture.

    PY -B tools/steamwoven_ui/menus/menu_socket_build.py build --out DIR [--local-root DIR]       # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/menus/menu_socket_build.py compare BOARD [--local-root DIR]                        # the wood's mean colour by fields and round the rings by eight sectors: the original's and a board's
    PY -B tools/steamwoven_ui/menus/menu_socket_build.py self-test

The board is made whole. Under the message window (`WINDOW`) it is the plain black that the original shows round the window's frame; the frame is a layer of its own (`hardware.menu_window`,
`message_frame_build.py`, ARC-UI-6003). The way is that of the play screen's strip
(`bottom_strip_build`):

- wood: each field (the board, the two recesses of each button, the two in the middle) keeps the original's figure, light and soft shadow, enlarged within the field, with the splinters and pores
  of the windows' accepted plank (`plank.py`) between its pixels, as strong as the original's own grain; under the rings the wood is carried on from round them, and each ring's opening is the dark
  hole that the original shows round the dome;
- the straight edges keep the original's pixel rows, even along; the recesses' arcs are true circles, read along the circle and drawn along it.

The viewer casts the buttons' soft round shadows over the board (`AreaKitRoundParts`), and the original's picture has its own already, so the wood is made lighter by exactly those shadows
(`shade`, as `menu_ring_build.dome_shade`): what the player sees is the original's one shadow. Local art in, local art out; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.strips import bottom_strip_build as bs  # noqa: E402
from tools.steamwoven_ui.materials import plank  # noqa: E402
from tools.steamwoven_ui.menus import menu_ring_build as mr  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.sheet import school_kit  # noqa: E402

PART = "board.charcreatebottombar"
KX, KY, UNITS, SIZE = bs.KX, bs.KY, bs.UNITS, bs.SIZE
TOP, FOOT = 10, 149                                          # units: the recesses' first row, and the row after the last
RING = 36.2                                                  # units from the ring's middle: nearer it the original shows brass or its soft pixels
HOLE = 29.4                                                  # units from the dome's middle: the dark opening; the ring is opaque from 28 to its edge
WELL = np.array([4.0, 3.0, 4.0])                             # the colour of the opening: the original's gap round the dome
WINDOW = (194, 48, 608, 159)                                 # units: the black round the message window and the window itself; its frame is a layer of its own
BLACK = np.array([4.0, 0.0, 8.0])                            # that black: the field of `message_frame_build`, so the two make one
MIDDLE = ((195, 386), (407, 604))                            # units: the first column of a middle recess, and the column after its last
MIDDLE_ROWS = (9, 38)
EDGES = [((0, 0, 800, 2), "x"), ((192, 46, 608, 48), "x"), ((192, 46, 194, 159), "y"), ((608, 48, 610, 159), "y")]      # the strip's upper edge; the bevel round the window
PORES = (300, (2.0, 5.0))                                    # the plank's row (master px) whose pores lie at the strip's top; px down and along the grain: only what is finer is taken
ALONG, LEVEL, SIDE = 1.6, 2.5, 1.0                           # units: how far an arc, a level edge and an upright one are evened along themselves
TIP = (54.2, 1.25)                                           # units: the upper recess's right light ends in a point: its lowest row at the recess's side, and how much it rises a column
FIBRE = 1.35                                                 # the drawn fibre against the original's own grain, so that the wood is as crisp as the windows' plank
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


def window(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """Signed distance into the message window's black, units: positive inside."""
    return np.minimum(np.minimum(x - WINDOW[0], WINDOW[2] - x), y - WINDOW[1])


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


def draw_edge(plane: np.ndarray, art: np.ndarray, fibre: np.ndarray, box: tuple[int, int, int, int], way: str, end=None) -> None:
    """An edge into `plane`: the original's pixels whole across, even along; `end` (0..1 at master points) cuts it."""
    x0, y0, x1, y1 = box
    piece = ndi.gaussian_filter1d(art[y0:y1, x0:x1], LEVEL if way == "x" else SIDE, axis=1 if way == "x" else 0, mode="nearest")
    piece = np.pad(np.dstack([piece, np.ones(piece.shape[:2])]), ((2, 2), (2, 2), (0, 0)))
    piece[..., :3] = np.pad(piece[2:-2, 2:-2, :3], ((2, 2), (2, 2), (0, 0)), mode="edge")
    if y0 == 0:
        piece[:2, :, 3] = piece[2, :, 3]             # the strip's upper edge and its foot are cuts, not soft ends
    if y1 == UNITS[1]:
        piece[-2:, :, 3] = piece[-3, :, 3]
    if x0 == 0 and x1 == UNITS[0]:
        piece[:, :2, 3], piece[:, -2:, 3] = piece[:, 2:3, 3], piece[:, -3:-2, 3]
    left, top = max(int(np.floor((x0 - 1) * KX)), 0), max(int(np.floor((y0 - 1) * KY)), 0)
    right, foot = min(int(np.ceil((x1 + 1) * KX)), SIZE[0]), min(int(np.ceil((y1 + 1) * KY)), SIZE[1])
    drawn = bs.crisp(piece, (right - left, foot - top), (left / KX - x0 + 2, top / KY - y0 + 2))
    at = (slice(top, foot), slice(left, right))
    cover = drawn[..., 3:] * (1.0 if end is None else end[at][..., None])
    plane[at] = plane[at] * (1 - cover) + drawn[..., :3] * (1 + 0.05 * fibre[at])[..., None] * cover


def recess_lines(plane: np.ndarray, art: np.ndarray, fibre: np.ndarray, socket: Socket, which: str, x: np.ndarray, y: np.ndarray) -> None:
    """The arc of a button's recess and its straight edges into `plane`."""
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    middle, at = ring_middle(socket), circle(socket, which)
    inside = np.minimum(np.minimum(x - socket.left - 1, socket.right - 2 - x), (middle[1] - y) if which == "upper" else (y - middle[1]))
    d = off(at, x, y)
    share = np.clip((d - LINE[0]) / 0.8, 0, 1) * np.clip((LINE[1] - d) / 2.0, 0, 1) * step(inside)
    todo = share > 0
    usable = (np.hypot(gx - middle[0], gy - middle[1]) >= RING) & (gx > socket.left + 1) & (gx < socket.right - 2) & ((gy < middle[1]) == (which == "upper"))
    line = read_arc(art, at, usable, x[todo], y[todo]) * (1 + 0.05 * fibre[todo])[:, None]
    plane[todo] = plane[todo] * (1 - share[todo][:, None]) + line * share[todo][:, None]
    for box, way in edges(socket, which):
        end = None
        if way == "y" and which == "lower":
            end = step(d)
        elif way == "y":
            end = step(d - 1.2) if box[0] == socket.left else step(TIP[0] - (socket.right - x) * TIP[1] - y)
        draw_edge(plane, art, fibre, box, way, end)


def middle_edges(left: int, right: int) -> list[tuple[tuple[int, int, int, int], str]]:
    top, foot = MIDDLE_ROWS
    return [((left, top, left + 2, foot), "y"), ((right - 2, top + 2, right, foot), "y"), ((left, top, right, top + 2), "x"), ((left + 2, foot - 2, right, foot), "x")]


def wood(art: np.ndarray, fibre: np.ndarray) -> np.ndarray:
    """The whole strip as the original shows it, without rings, domes and what the message window holds, at the master's size."""
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    x, y = places()
    top, foot = MIDDLE_ROWS

    def middle(left: int, right: int, x: np.ndarray, y: np.ndarray) -> np.ndarray:
        return np.minimum(np.minimum(x - left, right - x), np.minimum(y - top, foot - y))

    fields = [(recess(s, which, gx, gy), recess(s, which, x, y), 2.2) for s in SOCKETS for which in ("upper", "lower")]
    fields += [(middle(*m, gx, gy), middle(*m, x, y), 2.0) for m in MIDDLE]
    into = np.max([f[0] for f in fields], axis=0)
    ground = (into < -0.5) & (window(gx, gy) < 0)
    brass = np.min([np.hypot(gx - ring_middle(s)[0], gy - ring_middle(s)[1]) for s in SOCKETS], axis=0) < RING
    clean = ground & ~brass & (into < -1.4) & (window(gx, gy) < -2) & (gy > 2)
    with ThreadPoolExecutor(4) as pool:
        carried = pool.submit(lambda: bs.enlarge(np.where((ground & ~clean)[..., None], bs.carried_on(art, clean, ground), art), ground, FIBRE * fibre))
        made = [pool.submit(bs.enlarge, art, unit > border, FIBRE * fibre) for unit, _, border in fields]
        plane = carried.result()
        for (_, place, _), field in zip(fields, made):
            mask = step(place)[..., None]
            plane = plane * (1 - mask) + field.result() * mask
    for socket in SOCKETS:
        for which in ("upper", "lower"):
            recess_lines(plane, art, fibre, socket, which, x, y)
    for box, way in [e for m in MIDDLE for e in middle_edges(*m)] + EDGES:
        draw_edge(plane, art, fibre, box, way)
    return np.clip(plane, 0, 255)


def pores(plane: np.ndarray) -> np.ndarray:
    """The splinters and pores of the windows' plank (`plank.load`) for the strip, everywhere as strong."""
    row, soft = PORES
    light = plane[row:row + SIZE[1]] @ bs.LUMA
    return bs.even_fibre(light - ndi.gaussian_filter(light, soft))


def seen_share(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The light left (0..1) under the viewer's shadows of both buttons."""
    return (1 - shade(SOCKETS[0], x, y)) * (1 - shade(SOCKETS[1], x, y))


def board(art: np.ndarray, fibre: np.ndarray) -> np.ndarray:
    """The board's master (RGBA 0..255): the wood, and black under the message window."""
    x, y = places()
    plane = wood(art[..., :3], fibre) / seen_share(x, y)[..., None]
    for socket in SOCKETS:
        hole = step(HOLE - np.hypot(x - socket.corner[0] - mr.DOME[0], y - socket.corner[1] - mr.DOME[1]))[..., None]
        plane = plane * (1 - hole) + WELL * hole
    made = np.where((window(x, y) >= 0)[..., None], BLACK, np.clip(plane, 0, 255))  # a hard edge: every pixel whose middle is in the window is the black alone
    return np.dstack([made, np.full(x.shape, 255.0)])


def fields_mean(picture: np.ndarray, x: np.ndarray, y: np.ndarray) -> dict[str, np.ndarray]:
    """Mean RGB of the wood of each field, `x` and `y` the pixels' places in units."""
    top, foot = MIDDLE_ROWS
    far = np.min([np.hypot(x - ring_middle(s)[0], y - ring_middle(s)[1]) for s in SOCKETS], axis=0)
    plain = (y > 3) & (far > 37)
    for s in SOCKETS:
        plain &= ~((x > s.left - 2) & (x < s.right + 2))
    where = {"left end": plain & (x < 60), "between Back and window": plain & (x > 136) & (x < 190), "between window and Next": plain & (x > 612) & (x < 665), "right end": plain & (x > 741),
             "over the window": plain & (x > 197) & (x < 603) & (y > foot + 1) & (y < 45)}
    for name, (left, right) in zip(("middle recess, left", "middle recess, right"), MIDDLE):
        where[name] = (x > left + 3) & (x < right - 3) & (y > top + 3) & (y < foot - 3)
    for name, s in zip(("Back", "Next"), SOCKETS):
        for which in ("upper", "lower"):
            where[f"{name}, {which} recess"] = recess(s, which, x, y) > 3
    return {name: picture[at].mean(0) for name, at in where.items()}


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


def build(local_root: Path, out: Path) -> Path:
    picture = np.rint(board(original(local_root), pores(plank.load(local_root)))).clip(0, 255).astype(np.uint8)
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{PART}.png"
    Image.fromarray(picture, "RGBA").save(path)
    return path


def compared_fields(local_root: Path, picture: Path) -> dict[str, tuple[np.ndarray, np.ndarray]]:
    """Mean RGB of each field: (the original's, a board's as the viewer shows it)."""
    x, y = places()
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    ours = fields_mean(rgba(picture)[..., :3] * seen_share(x, y)[..., None], x, y)
    return {name: (mean, ours[name]) for name, mean in fields_mean(original(local_root)[..., :3], gx, gy).items()}


def compared(local_root: Path, picture: Path) -> np.ndarray:
    """(socket, original or board as the viewer shows it, sector, RGB)."""
    art, made = original(local_root), rgba(picture).astype(float)
    x, y = places()
    return np.array([[sectors(art, (1, 1), socket), sectors(made, (KX, KY), socket, shade(socket, x, y))] for socket in SOCKETS])


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.menus import test_menu_socket_build
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_menu_socket_build)).wasSuccessful() else 1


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
        if root.resolve() not in args.out.resolve().parents or args.out.resolve() == (root / "masters").resolve():
            print("the output must lie below the ignored local/steamwoven-ui folder, not in its masters", file=sys.stderr)
            return 2
        print(build(root, args.out))
        return 0
    worst = 0.0
    for name, (one, two) in compared_fields(root, args.picture).items():
        print(f"{name:26}" + " ".join(f"{v:5.1f}" for v in one) + "  ->" + " ".join(f"{v:5.1f}" for v in two))
        worst = max(worst, np.abs(one - two).max())
    for name, (a, b) in zip(("Back", "Next"), compared(root, args.picture)):
        for sector, one, two in zip(("right", "lower right", "bottom", "lower left", "left", "upper left", "top", "upper right"), a, b):
            print(f"{name} {sector:12}" + " ".join(f"{v:4.0f}" for v in one) + "  ->" + " ".join(f"{v:4.0f}" for v in two))
        worst = max(worst, np.abs(a - b).max())
    print(f"largest difference {worst:.1f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
