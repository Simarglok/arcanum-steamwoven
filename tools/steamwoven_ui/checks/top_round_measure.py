"""ARC-UI-5869: where the top strip's two round buttons and their rings stand in rendered frames, each fitted by itself.

    PY -B tools/steamwoven_ui/checks/top_round_measure.py CAPTURES --kit BAKED [--limit 0.05]          # PY: the private venv of schematic.py (numpy, Pillow)

`CAPTURES` is the folder of the smoke's variant `toprounds` (`*-top-*.json` and its pictures), `BAKED` the kit of that run. In every kit picture (idle, hover, pressed; both buttons; every size) the baked ring and the baked dome, the textures the
game draws, are laid at places of their own and moved until they match the pixels best (least squares, bilinear as the engine samples): the ring with a width and a height of its own, so an oval one shows (in the pressed picture it is held where the idle one shows it: the pressed part covers most of it). The two middles are compared in original
units: the row fails over `--limit` on either axis, when the ring's two sides differ by more than half a per cent, or when the match is bad (`RESIDUAL`). `place` is the ring's middle less the original's (`top_round_build.CENTRE`): the ring is whole pixels,
so up to half a pixel there is the grid. Exit 0 = pass, 1 = a row failed, 2 = an input could not be used. Writes nothing.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.strips import top_round_build as build  # noqa: E402

STEPS = {2560: "x2-3", 1920: "x1-2", 1366: "x1-2", 1024: "x1-2"}   # the step the viewer picks: the smallest that is not enlarged
RESIDUAL = 6.0           # levels (0 to 255): the root mean square of what the fitted parts leave
OVAL = 0.005
REACH = 13.4             # units: the picture is matched to this radius, a little beyond the ring's outer edge, which places the ring; the board under it is one colour, the median of `BOARD`
BOARD = (14.4, 16.0)     # units


def lay(texture: np.ndarray, x: float, y: float, w: float, h: float, under: np.ndarray, px: np.ndarray, py: np.ndarray) -> np.ndarray:
    """`texture` (RGBA) drawn over the colours `under` in the rectangle x, y, w, h (px), at the pixel middles px, py."""
    th, tw = texture.shape[:2]
    u, v = (px - x) / w * tw - 0.5, (py - y) / h * th - 0.5
    iu, iv = np.floor(u).astype(int), np.floor(v).astype(int)
    fu, fv = (u - iu)[:, None], (v - iv)[:, None]
    at = lambda a, b: texture[np.clip(b, 0, th - 1), np.clip(a, 0, tw - 1)]
    out = (at(iu, iv) * (1 - fu) + at(iu + 1, iv) * fu) * (1 - fv) + (at(iu, iv + 1) * (1 - fu) + at(iu + 1, iv + 1) * fu) * fv
    inside = (px >= x) & (px <= x + w) & (py >= y) & (py <= y + h)
    alpha = (out[:, 3] / 255 * inside)[:, None]
    return under * (1 - alpha) + out[:, :3] * alpha


def best_fit(picture: np.ndarray, ring: np.ndarray, faces: list[np.ndarray], start: np.ndarray, middle: tuple[float, float], unit: float, held: bool) -> tuple[np.ndarray, float]:
    """`fit` from the start and from the dome a pixel off it on each side: the dome is dark on dark, so one start can stop short. The best match counts."""
    moves = [np.array([0, 0, 0, 0, x, y, 0.0]) for x in (-1, 0, 1) for y in (-1, 0, 1)]
    return min((fit(picture, ring, faces, start + move, middle, unit, held) for move in moves), key=lambda found: found[1])


def fit(picture: np.ndarray, ring: np.ndarray, faces: list[np.ndarray], start: np.ndarray, middle: tuple[float, float], unit: float, held: bool) -> tuple[np.ndarray, float]:
    """The best (ring x, y, w, h, dome x, y, side) in px by Gauss-Newton from `start`, and the residual; `held` keeps the ring where `start` has it."""
    free = np.eye(7)[4 if held else 0:]
    y, x = np.mgrid[0:picture.shape[0], 0:picture.shape[1]] + 0.5
    away = np.hypot(x - middle[0], y - middle[1]) / unit
    use = away <= REACH
    px, py, wanted = x[use], y[use], picture[use][:, :3]
    board = np.tile(np.median(picture[(away >= BOARD[0]) & (away <= BOARD[1])][:, :3], axis=0), (len(px), 1))

    def left(p: np.ndarray) -> np.ndarray:
        out = lay(ring, *p[:4], board, px, py)
        for face in faces:
            out = lay(face, p[4], p[5], p[6], p[6], out, px, py)
        return (out - wanted).ravel()

    p, now = start.astype(float), left(start)
    for _ in range(40):
        slope = np.stack([(left(p + d) - left(p - d)) / 0.1 for d in free * 0.05], axis=1)
        step = np.linalg.lstsq(slope, -now, rcond=None)[0] @ free
        size = 1.0
        while size > 1e-3 and (left(p + size * step) ** 2).sum() >= (now ** 2).sum():
            size /= 2
        if size <= 1e-3:
            break
        p = p + size * step
        now = left(p)
        if np.abs(size * step).max() < 1e-4:
            break
    return p, float(np.sqrt((now ** 2).mean()))


def rows(captures: Path, kit: Path) -> list[dict]:
    out = []
    for path in sorted(captures.glob("*-top-*.json")):
        at_rest = None
        for row in json.loads(path.read_text(encoding="utf-8")):
            if row["look"] != "kit":
                continue
            folder = kit / STEPS[row["size"][0]]
            ring = build.read(folder / "hardware.hud_top_ring.png")
            faces = [build.read(folder / "plate.lilgrnbut.png")] + ([build.read(folder / "plate.lilgrnbut_pressed.png")] if row["state"] == "pressed" else [])
            unit = row["perUnit"]
            corner = np.array(row["box"][:2])
            wanted = corner + np.array(build.CENTRE) * unit
            scale = unit / build.PER_UNIT
            side, face = build.RING_SIDE * scale, build.PLATE_SIDE * scale
            start = np.array([*(wanted - side / 2), side, side, *(wanted - face / 2), face])
            pressed = row["state"] == "pressed"
            if pressed:
                if at_rest is None:
                    raise ValueError(f"{path.name}: no idle picture before the pressed one")
                start = at_rest      # the pressed part covers most of the ring: the ring stands where the idle picture shows it
            p, residual = best_fit(build.read(captures / row["file"]), ring, faces, start, tuple(wanted), unit, pressed)
            if row["state"] == "idle":
                at_rest = p
            ring_middle, dome_middle = p[:2] + p[2:4] / 2, p[4:6] + p[6] / 2
            out.append({"size": "x".join(map(str, row["size"])), "button": row["name"], "state": row["state"], "ring": (ring_middle - corner) / unit, "dome": (dome_middle - corner) / unit,
                        "off": (dome_middle - ring_middle) / unit, "place": (ring_middle - wanted) / unit, "sides": p[2:4] / unit, "residual": residual})
    return out


def failures(row: dict, limit: float) -> list[str]:
    out = []
    if np.abs(row["off"]).max() > limit:
        out.append("off its ring")
    if abs(row["sides"][0] / row["sides"][1] - 1) > OVAL:
        out.append("oval ring")
    if row["residual"] > RESIDUAL:
        out.append("no match")
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("captures", type=Path)
    parser.add_argument("--kit", type=Path, required=True)
    parser.add_argument("--limit", type=float, default=0.05)
    args = parser.parse_args(argv)
    try:
        found = rows(args.captures, args.kit)
    except (OSError, KeyError, ValueError) as error:
        print(f"TOP ROUND input: {error!r}", file=sys.stderr)
        return 2
    if not found:
        print("TOP ROUND input: no kit picture of the variant toprounds", file=sys.stderr)
        return 2
    print("| size | button | state | ring x, y | dome x, y | dome - ring | ring - original | ring w x h | residual | |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |")
    pair = lambda v, sign="": f"{v[0]:{sign}.2f}, {v[1]:{sign}.2f}"
    bad = 0
    for row in found:
        why = failures(row, args.limit)
        bad += bool(why)
        off = f"{row['off'][0]:+.3f}, {row['off'][1]:+.3f}"
        print(f"| {row['size']} | {row['button']} | {row['state']} | {pair(row['ring'])} | {pair(row['dome'])} | {off} | {pair(row['place'], '+')} | {pair(row['sides'])} | {row['residual']:.1f} | {', '.join(why) or 'ok'} |")
    print(f"TOP ROUND {'FAIL' if bad else 'PASS'}: {len(found)} rows, {bad} failed, limit {args.limit} unit")
    return 1 if bad else 0


if __name__ == "__main__":
    raise SystemExit(main())
