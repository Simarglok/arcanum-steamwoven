"""ARC-UI-4226: re-tones a round button's brass ring to the original's radial profile (band width, dark gap, one contour).

    python3 -B tools/steamwoven_ui/controls/ring_retone.py target STRIP.png OUT.json [--centres X,Y;X,Y;...]
    python3 -B tools/steamwoven_ui/controls/ring_retone.py rim PLATE.png OUT.png
    python3 -B tools/steamwoven_ui/controls/ring_retone.py make RING.png TARGET.json OUT.png [--factor F] [--gap-darken D]

`target` reads a picture of the original's bottom strip at 3.6 px per original unit with the four round buttons drawn in, fits each ring's centre by its dark gap (the circle of the darkest mean luma at 18.6 to 19.8 units) and
writes the mean luma by radius (0.1-unit bins, 18.6 to 27 units) of the four, as JSON. The file is a local measurement and stays out of git with the picture it came from.

`make` changes a ring part (master, 3.6 px per unit, the opening's centre at `OPENING`): 1. the radius from the opening's edge outward (`R0` = 18.6 units) is scaled by `factor` (< 1 thins the band and shrinks the ring), 2. a gain per radius
brings the part's own mean luma by radius (pixels of alpha 230 and more) to the target's, so the double level of a generated ring becomes the original's single contour while the angular lighting and the grain stay, 3. the inner
`GAP` units are darkened by up to `gap-darken` (the dark line between the plate's rim and the brass). Alpha is warped with the colours, so the part's own soft shadow moves with it. Local files only; no art in git.

ARC-UI-5881: `hardware.hud_ring` itself is now made by `hud_ring_build.py`; the measures and the re-toning here stay for the rings that were made from the old one.
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.shared import pngio  # noqa: E402

PER_UNIT = 3.6
OPENING = (98.70822951519898, 95.93617854346124)   # px in hardware.hud_ring (measured on its master: the enclosed transparent pocket)
R0 = 18.6                                          # units: the opening's radius
GAP = 19.9                                         # units: the darkening of the gap ends here (the original's gap is about 0.9 unit wide at half depth, its darkest at 19.4)
BLUR = 0.4                                         # units: radial blur of the band from `R0 + BLUR_FROM` outward, so a generated thin bright line at the band's inner edge (a second contour) is gone
BLUR_FROM = 1.0
BUTTONS = ((105.5, 35.5), (712.5, 34.5), (668.5, 72.5), (712.5, 117.5))   # units, centres of the four buttons of the bottom strip
SOLID = 230


class RingError(Exception):
    pass


def luma(r: float, g: float, b: float) -> float:
    return (299 * r + 587 * g + 114 * b) / 1000.0


def sample_luma(image: pngio.Image, x: float, y: float) -> float:
    """Bilinear luma at the point (x, y) in px (pixel middles at +0.5)."""
    x -= 0.5
    y -= 0.5
    x0, y0 = math.floor(x), math.floor(y)
    fx, fy = x - x0, y - y0

    def at(i: int, j: int) -> float:
        p = image.pixel(min(max(i, 0), image.w - 1), min(max(j, 0), image.h - 1))
        return luma(p[0], p[1], p[2])

    return (at(x0, y0) * (1 - fx) + at(x0 + 1, y0) * fx) * (1 - fy) + (at(x0, y0 + 1) * (1 - fx) + at(x0 + 1, y0 + 1) * fx) * fy


def ring_mean(image: pngio.Image, cx: float, cy: float, radius: float) -> float:
    return sum(sample_luma(image, cx + radius * PER_UNIT * math.cos(math.radians(a)), cy + radius * PER_UNIT * math.sin(math.radians(a))) for a in range(0, 360, 3)) / 120


def fit_centre(image: pngio.Image, cx: float, cy: float, span: float = 1.2, step: float = 0.1) -> tuple[float, float]:
    """The ring's centre near (cx, cy) in px: where the mean luma on the dark gap's circles is lowest."""
    n = int(span / step)
    best = None
    for i in range(-n, n + 1):
        for j in range(-n, n + 1):
            x, y = cx + i * step * PER_UNIT, cy + j * step * PER_UNIT
            score = sum(ring_mean(image, x, y, r) for r in (18.6, 19.0, 19.4, 19.8)) / 4
            if best is None or score < best[0]:
                best = (score, x, y)
    assert best is not None
    return best[1], best[2]


def target_profile(strip: pngio.Image, centres=BUTTONS) -> dict[str, float]:
    bins: dict[int, list[float]] = {}
    for ux, uy in centres:
        cx, cy = fit_centre(strip, ux * PER_UNIT, uy * PER_UNIT)
        for k in range(int(R0 * 10), 270):
            bins.setdefault(k, []).append(ring_mean(strip, cx, cy, k / 10))
    return {str(k): sum(v) / len(v) for k, v in sorted(bins.items())}


def _bilinear(image: pngio.Image, x: float, y: float) -> tuple[float, float, float, float]:
    """Alpha-weighted bilinear sample at (x, y) px: (r, g, b, a) with straight colour."""
    x -= 0.5
    y -= 0.5
    x0, y0 = math.floor(x), math.floor(y)
    fx, fy = x - x0, y - y0
    acc = [0.0, 0.0, 0.0, 0.0]
    for i, j, w in ((x0, y0, (1 - fx) * (1 - fy)), (x0 + 1, y0, fx * (1 - fy)), (x0, y0 + 1, (1 - fx) * fy), (x0 + 1, y0 + 1, fx * fy)):
        if 0 <= i < image.w and 0 <= j < image.h:
            p = image.pixel(i, j)
            acc[0] += p[0] * p[3] * w
            acc[1] += p[1] * p[3] * w
            acc[2] += p[2] * p[3] * w
            acc[3] += p[3] * w
    if acc[3] <= 0:
        return 0.0, 0.0, 0.0, 0.0
    return acc[0] / acc[3], acc[1] / acc[3], acc[2] / acc[3], acc[3]


def warp(ring: pngio.Image, factor: float, blur: float = 0.0) -> pngio.Image:
    """Radius `r_new` shows what the part has at `R0 + (r_new - R0) / factor`: the band is `factor` times as thick; the opening is untouched."""
    out = pngio.Image.blank(ring.w, ring.h)
    for y in range(ring.h):
        for x in range(ring.w):
            dx, dy = (x + 0.5 - OPENING[0]) / PER_UNIT, (y + 0.5 - OPENING[1]) / PER_UNIT
            r = math.hypot(dx, dy)
            if r < 1e-9:
                continue
            source = R0 + (r - R0) / factor if r >= R0 else r
            offsets = (-1.0, -0.5, 0.0, 0.5, 1.0) if blur > 0 and r >= R0 + BLUR_FROM else (0.0,)
            samples = [_bilinear(ring, OPENING[0] + dx / r * (source + o * blur) * PER_UNIT, OPENING[1] + dy / r * (source + o * blur) * PER_UNIT) for o in offsets]
            weight = sum(q[3] for q in samples)
            p = (sum(q[0] * q[3] for q in samples) / weight, sum(q[1] * q[3] for q in samples) / weight, sum(q[2] * q[3] for q in samples) / weight, weight / len(samples)) if weight > 0 else (0.0, 0.0, 0.0, 0.0)
            i = (y * ring.w + x) * 4
            out.data[i:i + 4] = bytes(max(0, min(255, round(v))) for v in p)
    return out


def radial_mean(ring: pngio.Image) -> dict[int, float]:
    bins: dict[int, list[float]] = {}
    for y in range(ring.h):
        for x in range(ring.w):
            p = ring.pixel(x, y)
            if p[3] >= SOLID:
                bins.setdefault(round(math.hypot(x + 0.5 - OPENING[0], y + 0.5 - OPENING[1]) / PER_UNIT * 10), []).append(luma(p[0], p[1], p[2]))
    return {k: sum(v) / len(v) for k, v in bins.items()}


def retone(ring: pngio.Image, target: dict[str, float], factor: float, gap_darken: float, blur: float = BLUR, smooth: int = 4, low: float = 0.2, high: float = 1.6) -> pngio.Image:
    thin = warp(ring, factor, blur) if factor != 1.0 or blur > 0 else ring
    own = radial_mean(thin)
    gain = {k: max(low, min(high, target[str(k)] / max(own[k], 1.0))) for k in own if str(k) in target}
    smooth_gain = {k: sum(gain[j] for j in range(k - smooth, k + smooth + 1) if j in gain) / sum(1 for j in range(k - smooth, k + smooth + 1) if j in gain) for k in gain}
    out = pngio.Image(thin.w, thin.h, bytearray(thin.data))
    for y in range(thin.h):
        for x in range(thin.w):
            p = thin.pixel(x, y)
            if p[3] == 0:
                continue
            r = math.hypot(x + 0.5 - OPENING[0], y + 0.5 - OPENING[1]) / PER_UNIT
            g = 1.0
            if round(r * 10) in smooth_gain:
                g += (smooth_gain[round(r * 10)] - 1) * min(1.0, p[3] / 255 / 0.9)
            if r < GAP:
                g *= 1 - gap_darken * max(0.0, min(1.0, (GAP - r) / (GAP - R0 - 0.4)))
            i = (y * thin.w + x) * 4
            out.data[i:i + 3] = bytes(max(0, min(255, round(v * g))) for v in p[:3])
    return out


def darken_rim(plate: pngio.Image, units: float = 39.0, centre: float = 17.4, width: float = 0.9, depth: float = 0.4) -> pngio.Image:
    """A round plate's rim light: the colour is lowered by up to `depth` (a Gaussian of `width` units) at `centre` units from the plate's middle (the plate is `units` wide), so the dome meets the dark gap with the original's
    gentle edge (the original's dome rim peaks at 57 luma where the generated plate's reads 94 in the game) instead of a light ring inside the setting's dark gap. Alpha untouched."""
    out = pngio.Image(plate.w, plate.h, bytearray(plate.data))
    cx, cy, per = plate.w / 2, plate.h / 2, plate.w / units
    for y in range(plate.h):
        for x in range(plate.w):
            r = math.hypot(x + 0.5 - cx, y + 0.5 - cy) / per
            k = 1 - depth * math.exp(-(((r - centre) / width) ** 2))
            i = (y * plate.w + x) * 4
            out.data[i:i + 3] = bytes(max(0, min(255, round(v * k))) for v in plate.data[i:i + 3])
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    t = sub.add_parser("target")
    t.add_argument("strip")
    t.add_argument("out")
    m = sub.add_parser("make")
    m.add_argument("ring")
    m.add_argument("target")
    m.add_argument("out")
    m.add_argument("--factor", type=float, default=0.86)
    m.add_argument("--gap-darken", type=float, default=0.7)
    m.add_argument("--blur", type=float, default=BLUR)
    r = sub.add_parser("rim")
    r.add_argument("plate")
    r.add_argument("out")
    args = parser.parse_args(argv)
    if args.command == "rim":
        pngio.write(args.out, darken_rim(pngio.read(args.plate)))
    elif args.command == "target":
        Path(args.out).write_text(json.dumps(target_profile(pngio.read(args.strip))))
    else:
        pngio.write(args.out, retone(pngio.read(args.ring), json.loads(Path(args.target).read_text()), args.factor, args.gap_darken, args.blur))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
