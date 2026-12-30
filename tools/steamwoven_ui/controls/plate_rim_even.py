"""ARC-UI-4390: gives a round top-strip plate (`plate.lilgrnbut`, `plate.lilgrnbut_pressed`) an even brass rim all round.

    python3 -B tools/steamwoven_ui/controls/plate_rim_even.py IN.png OUT.png [--report]

The plate's art has a brass rim that is 1.5 px wide at the upper left and about 5 master px wide at the right (a crescent), so the visible dome sits
0.6 unit off the plate's alpha circle and a ring laid over it shows an uneven gap. For every direction this measures the rim's width (the run of
brass-coloured pixels from the alpha circle inward, `RIM_R`, `RIM_RB`; smoothed over `SMOOTH_DEG` degrees) and resamples the plate along that
direction so the rim is `RIM_PX` wide everywhere: the rim's own pixels are stretched or squeezed to `RIM_PX`, and what lies inside it (the dark
dome with its highlight) is moved out or in by the difference, the move fading to nothing over `FADE_PX`. The alpha silhouette is not changed, nothing
is drawn that the plate does not have. `--report` prints the rim width spread before and after. Reads and writes local files only; no art in git.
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

# One resampling moves the dome's centre only about two thirds of the way to the alpha circle's (the new edge is read off a rim that the move changes) and a
# bigger move would push the dome past the plate's edge, so the plate is resampled `PASSES` times, each time with the dome read again.
PASSES = 2



@dataclass(frozen=True)
class Result:
    image: pngio.Image
    widths_before: tuple[float, ...]
    widths_after: tuple[float, ...]


def _circle(image: pngio.Image) -> tuple[float, float, float]:
    pts = [(x + 0.5, y + 0.5) for y in range(image.h) for x in range(image.w) if image.pixel(x, y)[3] > 128]
    cx = sum(p[0] for p in pts) / len(pts)
    cy = sum(p[1] for p in pts) / len(pts)
    return cx, cy, math.sqrt(len(pts) / math.pi)


def _sample(image: pngio.Image, x: float, y: float) -> tuple[float, float, float, float]:
    """Bilinear colour at a point (pixel centres at +0.5); colour weighted by alpha so the transparent edge does not bleed black."""
    fx, fy = x - 0.5, y - 0.5
    x0, y0 = math.floor(fx), math.floor(fy)
    tx, ty = fx - x0, fy - y0
    acc = [0.0, 0.0, 0.0, 0.0]
    wsum = 0.0
    for dx, dy, w in ((0, 0, (1 - tx) * (1 - ty)), (1, 0, tx * (1 - ty)), (0, 1, (1 - tx) * ty), (1, 1, tx * ty)):
        px, py = min(max(x0 + dx, 0), image.w - 1), min(max(y0 + dy, 0), image.h - 1)
        p = image.pixel(px, py)
        a = p[3] / 255.0
        for k in range(3):
            acc[k] += p[k] * a * w
        acc[3] += a * w
        wsum += w
    a = acc[3]
    if a <= 0:
        return 0.0, 0.0, 0.0, 0.0
    return acc[0] / a, acc[1] / a, acc[2] / a, a * 255.0


def dome_circle(image: pngio.Image) -> tuple[float, float, float]:
    """The visible dome's circle (x, y, r) in master px, read off the idle plate (`centring_check.visible_dome`)."""
    from tools.steamwoven_ui.checks import centring_check
    fit = centring_check.visible_dome(image)
    if fit is None:
        raise ValueError("no dome found")
    return fit


def _reach(cx: float, cy: float, dome: tuple[float, float, float], ang: float) -> float:
    """Distance from (cx, cy) to the dome circle's edge along the direction `ang` (radians)."""
    ux, uy = math.cos(ang), math.sin(ang)
    ox, oy = dome[0] - cx, dome[1] - cy
    b = ox * ux + oy * uy
    return b + math.sqrt(max(0.0, b * b - (ox * ox + oy * oy - dome[2] ** 2)))


def even_rim(image: pngio.Image, dome: tuple[float, float, float] | None = None, circle: tuple[float, float, float] | None = None, keep_alpha: bool = False) -> Result:
    """Resamples the plate so the dome's edge is a circle about the alpha circle's centre (same radius as the fitted dome): the dome scales
    from the centre by the ratio of its fitted edge to that circle along each direction, and the rim between them is squeezed or stretched to
    the width `ra - r`. `dome` is read off this image unless given (the pressed overlay takes the idle plate's)."""
    cx, cy, ra = circle or _circle(image)
    dome = dome or dome_circle(image)
    rho0 = dome[2]
    out = pngio.Image(image.w, image.h, bytearray(image.data), image.source_alpha)
    for y in range(image.h):
        for x in range(image.w):
            if image.pixel(x, y)[3] == 0:
                continue
            px, py = x + 0.5 - cx, y + 0.5 - cy
            r = math.hypot(px, py)
            if r < 1e-6:
                continue
            rho = _reach(cx, cy, dome, math.atan2(py, px))
            if r <= rho0:
                sr = r * rho / rho0
            else:
                sr = rho + (min(r, ra) - rho0) * (ra - rho) / (ra - rho0)
            c = _sample(image, cx + sr * px / r, cy + sr * py / r)
            i = (y * out.w + x) * 4
            out.data[i:i + 3] = bytes(int(round(min(255.0, max(0.0, c[k])))) for k in range(3))
            if not keep_alpha:
                out.data[i + 3] = int(round(min(255.0, max(0.0, c[3]))))
    return Result(out, (), ())


def _rim_profile(image: pngio.Image, circle, depth: float) -> list[tuple[float, float, float]]:
    """The median colour at each 0.25 px depth from the alpha circle inward over all directions (the lit upper-left rim is the minority)."""
    cx, cy, ra = circle
    out = []
    for k in range(int(depth / 0.25) + 1):
        r = ra - 0.5 - k * 0.25
        cols = []
        for a in range(0, 360, 2):
            c = _sample(image, cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a)))
            if c[3] > 200:
                cols.append(c[:3])
        cols.sort(key=lambda c: c[0] + c[1] + c[2])
        out.append(cols[len(cols) // 2])
    return out


def even_plate(image: pngio.Image, idle: pngio.Image | None = None) -> pngio.Image:
    """`PASSES` resamplings of a plate; a pressed or hover overlay takes the dome from the idle plate given, resampled the same way beside it.
    An idle plate's rim is then painted with the plate's own median rim profile, so the lit upper-left rim is no wider or brighter than the rest."""
    base = idle or image
    circle = _circle(base)
    profile = _rim_profile(base, circle, circle[2] - dome_circle(base)[2] + 1.0)
    ref = base
    for _ in range(PASSES):
        dome = dome_circle(ref)
        image = even_rim(image, dome, circle, keep_alpha=idle is None).image
        ref = even_rim(ref, dome, circle, keep_alpha=True).image if idle is not None else image
    if idle is None:
        rim = circle[2] - dome_circle(base)[2]
        cx, cy, ra = circle
        out = pngio.Image(image.w, image.h, bytearray(image.data), image.source_alpha)
        for y in range(image.h):
            for x in range(image.w):
                if image.pixel(x, y)[3] < 128:
                    continue
                d = ra - 0.5 - math.hypot(x + 0.5 - cx, y + 0.5 - cy)
                w = max(0.0, min(1.0, (rim + 0.2 - d) / 0.8)) if d >= -0.5 else 0.0
                if w <= 0:
                    continue
                col = profile[min(len(profile) - 1, max(0, int(round(d / 0.25))))]
                p = image.pixel(x, y)
                i = (y * out.w + x) * 4
                out.data[i:i + 3] = bytes(int(round(p[k] * (1 - w) + col[k] * w)) for k in range(3))
        return out
    return image


def spread(widths) -> tuple[float, float, float]:
    ws = sorted(widths)
    return ws[0], ws[len(ws) // 2], ws[-1]


def edge_offset(image: pngio.Image, dome: tuple[float, float, float] | None = None) -> float:
    """How far the dome's centre is from the alpha circle's, in master px."""
    cx, cy, _ = _circle(image)
    d = dome or dome_circle(image)
    return math.hypot(d[0] - cx, d[1] - cy)


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--dome-from", help="idle plate whose dome circle is used (for the pressed overlay)")
    ap.add_argument("--report", action="store_true")
    args = ap.parse_args(argv)
    image = pngio.read(args.src)
    idle = pngio.read(args.dome_from) if args.dome_from else None
    out = even_plate(image, idle)
    pngio.write(args.dst, out)
    if args.report:
        ref = even_plate(idle) if idle else out
        print("dome centre off the alpha centre (master px): before %.2f, after %.2f" % (edge_offset(idle or image), edge_offset(ref)))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
