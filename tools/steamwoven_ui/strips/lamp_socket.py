"""ARC-UI-5240: empties the lens place of the lamp housing `hardware.hud_gem` and measures its socket.

    python3 -B tools/steamwoven_ui/strips/lamp_socket.py measure IN.png
    python3 -B tools/steamwoven_ui/strips/lamp_socket.py clean IN.png OUT.png

The housing at the right end of the hot key panel was generated with a lit red lens painted in, as the original's strip has one. The game draws the lamp's own art over
that place (the unlit lens 182; with ARC-UI-5240 also the lit one 183), so a lens in the background shows as a red rim wherever the lamp's octagon does not cover it.
`clean` finds the painted lens (the red pixels joined to its middle), widens it by `GROW` master px, but not into the soft step of the metal's inner edge, and paints it as an empty dark recess:
the colour of the dark gap that already lies around the lens, a little lighter at the lower right, where light from the upper left reaches a hollow's wall. Every other pixel,
the metal and the alpha of the whole part stay byte for byte. `clean` refuses a housing without a painted lens (one already cleaned).

`measure` fits a circle to the inner edge of the metal (half the rise from the dark gap to the metal, 180 rays, outliers dropped) and prints its centre and the shift from the
original lamp's centre in units; `SteamwovenKitTable.LampSocketX` and `LampSocketY` hold the centre. The metal and not the red is measured: the lamp stands in the metal, and a red threshold
follows the painted light. The edge does not depend on the lens, so the housing gives the same number before and after `clean`. Reads and writes local files only; no art in git.
"""
from __future__ import annotations

import argparse
import math
import sys
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.shared import pngio  # noqa: E402

MASTER_PER_UNIT = 3.6
PLACE = (2184, 6)          # master px: the housing's corner on `board.intbotom` (the runtime table's place)
LAMP_CENTRE = (623.0, 21.0)  # units in the strip: the middle of arts 182 and 183
START = (64.5, 72.5)       # master px: about the middle of the socket
RED = 14                   # red above the larger of green and blue by this: the painted lens
GAP = (24.0, 28.0)         # master px from the centre: where the dark gap between the lens and the metal lies
RISE = 4.0                 # master px outward from the gap in which the metal reaches its light
GROW = 2                   # master px: the lens's own dark edge
SOFT = 1.0                 # master px inside the metal's edge that stay as they are (its own soft step from the gap), unless red
RECESS = (0.75, 0.55)      # the recess's light at its upper left edge, times the gap's colour, and what the lower right adds to it


class SocketError(Exception):
    pass


@dataclass(frozen=True)
class Circle:
    x: float
    y: float
    r: float
    spread: float   # standard deviation of the kept points from the circle, master px
    kept: int

    @property
    def shift(self) -> tuple[float, float]:
        return (PLACE[0] + self.x) / MASTER_PER_UNIT - LAMP_CENTRE[0], (PLACE[1] + self.y) / MASTER_PER_UNIT - LAMP_CENTRE[1]


def luma(p: tuple) -> float:
    return (299 * p[0] + 587 * p[1] + 114 * p[2]) / 1000.0


def redness(p: tuple) -> int:
    return p[0] - max(p[1], p[2])


def _sample(image: pngio.Image, x: float, y: float) -> float:
    """The luma at a point (pixel centres at +0.5), bilinear."""
    x, y = x - 0.5, y - 0.5
    ix, iy = math.floor(x), math.floor(y)
    fx, fy = x - ix, y - iy
    total = 0.0
    for dx, dy, w in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
        total += w * luma(image.pixel(min(max(ix + dx, 0), image.w - 1), min(max(iy + dy, 0), image.h - 1)))
    return total


def fit_circle(points: list[tuple[float, float]]) -> Circle:
    """Least squares circle (x2 + y2 = 2ax + 2by + c), points farther than twice the spread (at least 1 px) dropped."""
    kept = points
    for _ in range(8):
        if len(kept) < 30:
            raise SocketError(f"only {len(kept)} points of the metal's edge lie on one circle")
        rows = [(2 * x, 2 * y, 1.0, x * x + y * y) for x, y in kept]
        m = [[sum(r[i] * r[j] for r in rows) for j in range(3)] + [sum(r[i] * r[3] for r in rows)] for i in range(3)]
        for i in range(3):
            pivot = max(range(i, 3), key=lambda k: abs(m[k][i]))
            m[i], m[pivot] = m[pivot], m[i]
            for k in range(3):
                if k != i:
                    f = m[k][i] / m[i][i]
                    m[k] = [a - f * b for a, b in zip(m[k], m[i])]
        a, b, c = (m[i][3] / m[i][i] for i in range(3))
        r = math.sqrt(c + a * a + b * b)
        off = [math.hypot(x - a, y - b) - r for x, y in kept]
        spread = math.sqrt(sum(o * o for o in off) / len(off))
        limit = max(1.0, 2 * spread)
        again = [p for p in points if abs(math.hypot(p[0] - a, p[1] - b) - r) < limit]
        if again == kept:
            break
        kept = again
    return Circle(a, b, r, spread, len(kept))


def socket(image: pngio.Image) -> Circle:
    """The circle of the metal's inner edge."""
    cx, cy = START
    circle = None
    for _ in range(4):
        points = []
        for k in range(180):
            t = 2 * math.pi * k / 180
            ray = [(r / 10, _sample(image, cx + r / 10 * math.cos(t), cy + r / 10 * math.sin(t))) for r in range(round(GAP[0] * 10), round((GAP[1] + RISE) * 10) + 1)]
            gap = min(range(len(ray)), key=lambda i: (ray[i][1], -i) if ray[i][0] <= GAP[1] else (999.0, 0))
            wall = ray[gap:gap + round(RISE * 10) + 1]
            half = (wall[0][1] + max(v for _, v in wall)) / 2
            edge = next(r for r, v in wall if v >= half)
            points.append((cx + edge * math.cos(t), cy + edge * math.sin(t)))
        circle = fit_circle(points)
        cx, cy = circle.x, circle.y
    return circle


def lens_pixels(image: pngio.Image, circle: Circle) -> set[tuple[int, int]]:
    """The painted lens: the red pixels joined to each other inside the metal's edge, widened by `GROW` and never past that edge."""
    def inside(x: int, y: int, margin: float = 0.0) -> bool:
        return 0 <= x < image.w and 0 <= y < image.h and math.hypot(x + 0.5 - circle.x, y + 0.5 - circle.y) <= circle.r - margin

    red = {(x, y) for y in range(image.h) for x in range(image.w) if inside(x, y) and redness(image.pixel(x, y)) >= RED}
    if len(red) < 0.5 * math.pi * circle.r ** 2:
        raise SocketError("no painted lens in this housing (already cleaned?)")
    # the holes of the lattice (its dark lines) belong to the lens too: everything nearer to the middle than the red's own edge
    edge = sorted(math.hypot(x + 0.5 - circle.x, y + 0.5 - circle.y) for x, y in red)[int(0.98 * len(red))]
    core = {(x, y) for y in range(image.h) for x in range(image.w) if inside(x, y) and math.hypot(x + 0.5 - circle.x, y + 0.5 - circle.y) <= edge} | red
    grown = {(x + dx, y + dy) for x, y in core for dx in range(-GROW, GROW + 1) for dy in range(-GROW, GROW + 1) if dx * dx + dy * dy <= GROW * GROW}
    return {p for p in grown if p in red or inside(*p, SOFT)}


def clean(image: pngio.Image) -> tuple[pngio.Image, Circle, int]:
    """The housing with an empty dark recess in the lens's place, the socket and the number of repainted pixels."""
    circle = socket(image)
    lens = lens_pixels(image, circle)
    gap = sorted((p for p in (image.pixel(x, y) for x, y in lens if math.hypot(x + 0.5 - circle.x, y + 0.5 - circle.y) > circle.r - SOFT - GROW) if redness(p) < RED), key=luma)
    if not gap:
        raise SocketError("no dark gap between the lens and the metal")
    grey = luma(gap[len(gap) // 2])
    pixels = bytearray(image.data)
    for x, y in lens:
        # how far the point lies to the lower right (away from the light), 0 at the upper left edge, 1 at the lower right one
        along = 0.5 + ((x + 0.5 - circle.x) + (y + 0.5 - circle.y)) / (2 * math.sqrt(2) * circle.r)
        deep = (math.hypot(x + 0.5 - circle.x, y + 0.5 - circle.y) / circle.r) ** 2
        value = min(255, round(grey * (RECESS[0] + RECESS[1] * along * deep)))
        i = 4 * (y * image.w + x)
        pixels[i:i + 3] = bytes((value, value, value))
    return pngio.Image(image.w, image.h, pixels), circle, len(lens)


def report(circle: Circle) -> str:
    dx, dy = circle.shift
    return (f"socket centre {circle.x:.2f},{circle.y:.2f} px, diameter {2 * circle.r / MASTER_PER_UNIT:.2f} units, spread {circle.spread:.2f} px over {circle.kept} of 180 rays; "
            f"from the original lamp's centre {dx:+.2f},{dy:+.2f} units")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    commands = parser.add_subparsers(dest="command", required=True)
    one = commands.add_parser("measure")
    one.add_argument("image", type=Path)
    two = commands.add_parser("clean")
    two.add_argument("image", type=Path)
    two.add_argument("out", type=Path)
    args = parser.parse_args(argv)
    try:
        image = pngio.read(args.image)
        if args.command == "measure":
            print(report(socket(image)))
            return 0
        cleaned, circle, count = clean(image)
        pngio.write(args.out, cleaned)
        print(f"{count} px emptied; {report(circle)}")
        return 0
    except SocketError as error:
        print(f"lamp_socket: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
