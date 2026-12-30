"""ARC-UI-4795: the lens ring's painted circle is centred in its picture (TRD SWI-VER-11).

    python3 -B tools/steamwoven_ui/checks/ring_centre.py [--root DIR] [--all]

`--root` is the kit's local root (default `local/steamwoven-ui` of the main checkout). Looked at: `hardware.lens_ring` and `hardware.lens_ring_filled` in the masters folder
(`masters/`), in every step folder of it (`masters/steps/<step>/`) and in every baked step (`baked/<step>/`), whichever of the two files a folder holds. Nothing is written.
Exit 0 = pass, 1 = a ring is off centre or unreadable, 2 = nothing to look at.

`socket_check.py` reads the ring's alpha, which a brass circle painted off the middle inside a symmetric alpha does not move. This reads what the eye sees: along each of 360 rays
from the picture's middle the alpha-weighted luma is cut at half of its peak (the band's outer and inner edge, a shadow under the brass or a dark fill inside it is too dark to count),
the midpoint of the two cuts is a point of the painted circle (moved by the light of the bevel, `LIGHT`), and the circle through the 360 points (least squares) is the one compared with the picture's middle. The distance, in
original units (the ring master draws at `AreaKitLens.RingSide`, 3.6 px a unit, whatever the size of the step picture), is at most `CENTRE_LIMIT` = 0.05, the bound of SWI-VER-8.
A folder that holds only one of the two rings fails. Baked steps are looked for only as `baked/` beside the masters folder. A ray whose band does not show (peak below `MIN_PEAK` luma) or touches the end of the search window is an input finding: a ring that is missing or off by a band's width is not "centred".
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

from tools.steamwoven_ui.controls import hardware_kit  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402

RINGS = ("hardware.lens_ring", "hardware.lens_ring_filled")
CENTRE_LIMIT = 0.05      # original units, as SWI-VER-8 (the 126 px step resolves about 0.03 units, measured 2026-12-18: a smaller error is not seen there, a new resampler may need a look)
# ARC-UI-5838: the ring has the original's light, whose bright band lies on the outer edge at the upper left and on the inner one at the lower right (a bevel lit from the upper left). So the bright band's circle stands off the
# metal's middle, by this much at each width of the picture (units; the smaller, the softer): what is judged is the distance from it.
LIGHT = {378: (0.154, -1.081), 252: (0.138, -1.066), 189: (0.129, -1.060), 126: (0.092, -1.026)}
RAYS = 360
WINDOW = (0.34, 0.50)    # the search along a ray, in shares of the picture's width (the band lies at 0.42 to 0.46)
STEP = 1 / 756           # share of the width between two samples (half a pixel of the 378 px master)
MIN_PEAK = 20.0          # luma of the band's brightest sample on a ray; the dark outline and shadow stay far below it


@dataclass(frozen=True)
class Finding:
    where: str       # `masters`, `masters/steps/x1-2`, `baked/x1`
    part: str
    detail: str
    value: float     # units off the middle (0 for an input finding)

    def line(self) -> str:
        return f"{self.part} ({self.where}): {self.detail}"


@dataclass(frozen=True)
class Report:
    findings: list[Finding]
    pictures: int


def _sample(image: pngio.Image, x: float, y: float) -> float:
    """Alpha-weighted Rec. 601 luma at (x, y) (pixel middles at +0.5), bilinear."""
    x -= 0.5
    y -= 0.5
    x0, y0 = math.floor(x), math.floor(y)
    fx, fy = x - x0, y - y0
    total = 0.0
    for dx, dy, weight in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
        xx, yy = x0 + dx, y0 + dy
        if weight and 0 <= xx < image.w and 0 <= yy < image.h:
            i = (yy * image.w + xx) * 4
            r, g, b, a = image.data[i:i + 4]
            total += weight * a * (299 * r + 587 * g + 114 * b) / 255000.0
    return total


def circle_points(image: pngio.Image) -> tuple[list[tuple[float, float]], str | None]:
    """(a point of the painted circle on each ray, why it cannot be read or None)."""
    w, h = image.w, image.h
    cx, cy = w / 2.0, h / 2.0
    count = round((WINDOW[1] - WINDOW[0]) / STEP) + 1
    radii = [(WINDOW[0] + i * STEP) * w for i in range(count)]
    points = []
    for k in range(RAYS):
        angle = 2 * math.pi * k / RAYS
        cos, sin = math.cos(angle), math.sin(angle)
        values = [_sample(image, cx + r * cos, cy + r * sin) for r in radii]
        peak = max(values)
        if peak < MIN_PEAK:
            return [], f"no ring band on the ray at {math.degrees(angle):.0f} deg (brightest sample {peak:.1f} luma, needs {MIN_PEAK:.0f})"
        top = values.index(peak)
        cut = peak / 2.0
        lo = top
        while lo > 0 and values[lo - 1] >= cut:
            lo -= 1
        hi = top
        while hi < count - 1 and values[hi + 1] >= cut:
            hi += 1
        if lo == 0 or hi == count - 1:
            return [], f"the ring band reaches the end of the search window on the ray at {math.degrees(angle):.0f} deg"
        inner = radii[lo - 1] + (radii[lo] - radii[lo - 1]) * (cut - values[lo - 1]) / (values[lo] - values[lo - 1])
        outer = radii[hi] + (radii[hi + 1] - radii[hi]) * (values[hi] - cut) / (values[hi] - values[hi + 1])
        mid = (inner + outer) / 2.0
        points.append((cx + mid * cos, cy + mid * sin))
    return points, None


def fit_centre(points: list[tuple[float, float]]) -> tuple[float, float]:
    """Centre of the least-squares circle through `points` (Kasa fit)."""
    n = len(points)
    mx = sum(p[0] for p in points) / n
    my = sum(p[1] for p in points) / n
    suu = suv = svv = suuu = svvv = suvv = svuu = 0.0
    for x, y in points:
        u, v = x - mx, y - my
        suu += u * u
        suv += u * v
        svv += v * v
        suuu += u ** 3
        svvv += v ** 3
        suvv += u * v * v
        svuu += v * u * u
    det = suu * svv - suv * suv
    uc = (svv * (suuu + suvv) / 2 - suv * (svvv + svuu) / 2) / det
    vc = (suu * (svvv + svuu) / 2 - suv * (suuu + suvv) / 2) / det
    return mx + uc, my + vc


def ring_units() -> float:
    """The picture's width in original units: the ring master draws at 3.6 px a unit."""
    return hardware_kit.RING_WHOLE[0] / 3.6


def offset_units(image: pngio.Image) -> tuple[tuple[float, float] | None, str | None]:
    """((dx, dy) of the painted circle from the picture's middle in original units, or None) and why it cannot be read."""
    points, why = circle_points(image)
    if why:
        return None, why
    x, y = fit_centre(points)
    scale = ring_units() / image.w
    light = LIGHT.get(image.w, (0.0, 0.0))
    return ((x - image.w / 2.0) * scale - light[0], (y - image.h / 2.0) * scale - light[1]), None


def check_image(image: pngio.Image, part: str, where: str) -> list[Finding]:
    if image.w != image.h:
        return [Finding(where, part, f"the picture is {image.w} x {image.h}, a ring's picture is square", 0.0)]
    offset, why = offset_units(image)
    if offset is None:
        return [Finding(where, part, why or "unreadable", 0.0)]
    distance = math.hypot(*offset)
    if distance > CENTRE_LIMIT:
        return [Finding(where, part, f"the painted ring is {distance:.3f} units off the picture's centre ({offset[0]:+.3f}, {offset[1]:+.3f}), limit {CENTRE_LIMIT}", distance)]
    return []


def folders(masters: Path) -> list[tuple[str, Path]]:
    """(name, folder) of the masters, each step folder of the masters and each baked step (`baked/` beside the masters folder) that exists, in name order."""
    out: list[tuple[str, Path]] = [("masters", masters)]
    for kind, base in (("masters/steps", masters / "steps"), ("baked", masters.parent / "baked")):
        if base.is_dir():
            out += [(f"{kind}/{d.name}", d) for d in sorted(base.iterdir()) if d.is_dir()]
    return [(name, path) for name, path in out if path.is_dir()]


def check_folders(items: list[tuple[str, Path]], report_all: list[str] | None = None) -> Report:
    findings: list[Finding] = []
    pictures = 0
    for where, folder in items:
        held = [part for part in RINGS if (folder / f"{part}.png").is_file()]
        for part in RINGS:
            path = folder / f"{part}.png"
            if not path.is_file():
                if held:   # one ring of the pair is there and the other is gone: not a pass
                    findings.append(Finding(where, part, f"{path.name} is missing though {held[0]}.png is in the folder", 0.0))
                continue
            pictures += 1
            try:
                image = pngio.read(path)
            except (OSError, pngio.PngError) as error:
                findings.append(Finding(where, part, f"{path.name} cannot be read: {error}", 0.0))
                continue
            found = check_image(image, part, where)
            findings += found
            if report_all is not None:
                offset, _ = offset_units(image)
                report_all.append(f"{part} ({where}): " + ("unreadable" if offset is None else f"{math.hypot(*offset):.3f} units ({offset[0]:+.3f}, {offset[1]:+.3f})"))
    return Report(findings, pictures)


def check_masters(masters: Path, report_all: list[str] | None = None) -> Report:
    return check_folders(folders(masters), report_all)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--root", type=Path, help="the kit's local root (default: local/steamwoven-ui of the main checkout)")
    parser.add_argument("--all", action="store_true", help="print the number of every picture, not only the failing ones")
    args = parser.parse_args(argv)
    root = args.root
    if root is None:
        from tools.steamwoven_ui.shared import fit  # noqa: PLC0415
        root = fit.default_local_root()
    lines: list[str] = []
    report = check_masters(root / "masters", lines if args.all else None)
    for line in lines:
        print(line)
    for finding in report.findings:
        print(finding.line())
    if report.findings:
        print(f"RING CENTRE FAIL: {len(report.findings)} finding(s); {report.pictures} ring pictures looked at under {root}")
        return 1
    if not report.pictures:
        print(f"RING CENTRE: nothing to look at under {root}")
        return 2
    print(f"RING CENTRE PASS: {report.pictures} ring pictures centred within {CENTRE_LIMIT} units under {root}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
