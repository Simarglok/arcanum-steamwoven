"""ARC-UI-4488: the character sheet's three tabs (arts 34, 35, 36) as ringless domes and their one ring part, `hardware.sheet_tab_ring`.

    python3 -B tools/steamwoven_ui/sheet_tab_kit.py target --out TARGET.json [--local-root DIR]
    python3 -B tools/steamwoven_ui/sheet_tab_kit.py ring   --pre RING.png --target TARGET.json --out RING.png [--factor F] [--gap-darken D]
    python3 -B tools/steamwoven_ui/sheet_tab_kit.py plates --masters DIR --out DIR [--report]
    python3 -B tools/steamwoven_ui/sheet_tab_kit.py pressed-rim --masters DIR --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/sheet_tab_kit.py measure --masters DIR

The owner's rule of 2026-12-11 (#2929, playbook rule 7): a round button or tab in a brass-ringed socket has one ring, drawn by a separate hardware part as on the bottom strip (#4226); the background holds none and the
button part is a dome without a ring of its own.

* `target` measures the original's socket ring of the three tabs in art 22 (the window's 800 x 400 art, its own frame resampled by Lanczos to the kit's 3.6 px a unit, as the bottom strip's target of #4226 was): the
  ring's centre is fitted by its dark gap (18.6 to 19.8 units from it), the mean luma by radius (0.1 unit bins, 18.6 to 27 units) of the three is the target of `ring_retone.py`.
* `ring` is `ring_retone.make` of the generated ring of the strips (the one that was retoned for #4226, from before its promotion) to that target: the same defaults, so the result is the strip's ring in the sheet's tone.
* `plates` makes the three tab plates ringless domes: the dome is made concentric with the plate's alpha circle (`plate_rim_even.py`, as the top strip's plates of #4390), the rim light is dipped to the original's dome rim
  (`ring_retone.darken_rim`, as the bottom strip's plates of #4226), and the plate's alpha is cut again to one smooth circle (`CUT_RADIUS` master px, an edge one pixel wide): the generated plate's own edge is ragged by 1.3 px. The
  hover and pressed overlays are resampled the same way beside the idle plate and clipped to it.
* `pressed-rim` (ARC-UI-4404) dims the rim light that the pressed overlays leave on the dome: the original's pressed frame has no lit arc at all (its rim reads 26 luma at the upper left, the idle frame's 166), and the plate plus the overlay
  read 66. The overlay's alpha in the rim zone is raised by a gain per radius and angle (`PRESSED_SECTORS` sectors, 1 unit bins from `PRESSED_FROM`) that brings the composite's mean luma to the original pressed frame's, never lightening; the idle
  and hover looks already stand at the original's rim (157 against 166 at the upper left, 79 against 78 at the top, at the original's own sampling) and are not changed.
* `measure` prints, for each master of the three tabs, the dome (`centring_check.visible_dome`) and the alpha circle, and for the ring the inner brass edge.

Reads and writes local files only (`local/steamwoven-ui/`); no picture is in git. Standard library only; ImageMagick (`magick`) for `target`.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import centring_check, pngio, plate_rim_even, prompt_library, ring_retone, round_kit  # noqa: E402

TOOL_VERSION = 1
NAMES = ("char_common_skills", "char_tech_skills", "char_spells_skills")
ARTS = (34, 35, 36)
TAB_UNITS = 39                  # the art's side in original units
TAB_MASTER = 138                # master px of the 39-unit art (MasterOf(39))
# The top left of each tab's art in the character window (AreaCharacterSheetArtLayout.Tab) and the centre of the socket ring the original draws around it in art 22, fitted by the ring's dark gap (units from the window's corner).
TAB_PLACES = ((527, 11), (595, 11), (663, 11))
SOCKETS = ((547.0, 30.5), (615.0, 30.5), (683.0, 30.5))
FRAMES = ("34-char_Common_Skills", "35-char_Tech_Skills", "36-char_Spells_Skills")   # the original's frames of the three arts (census/frames/)
RIM_FROM, RIM_TO = 15.5, 19.5   # units: the zone of the dome's rim, from the body's edge to the dark beyond
RIM_SHRINK = 0.965             # the even plate's rim light stands at 18.0 to 18.5 units, the original's at 17.5 (peak 55 luma): the picture is scaled about its middle by this
CUT_RADIUS = 66.5               # master px (18.8 units): the smooth circle the plate's alpha is cut to, a little beyond the ring's opening (18.6 units), which hides the rest
EDGE_VALID = 66.5               # master px: the plate's colour is clean (opaque, no ragged alpha) out to this radius before it is scaled
RING_PART = "hardware.sheet_tab_ring"
POLAR_R0, POLAR_STEP, POLAR_RINGS, POLAR_SECTORS = 18.0, 0.25, 36, 24   # the polar target: 0.25 unit bins from 18.0 to 27.0 units, 24 sectors of 15 degrees
POLAR_SOFT = 1.0                # bins: radial softness of the target (the original is seen at one pixel a unit, drawn by nearest: its thin lines read as wide as a pixel)
POLAR_CLAMP = (0.35, 5.0)       # the scale of a pixel's colour by the retone
POLAR_FULL, POLAR_END = 25.2, 26.2   # units: the retone is full out to here and gone beyond (the outer shadow is the ring's own)
GAP_COLOUR = (6, 4, 2)          # the dark between the opening and the brass: the original's gap is 5 to 8 luma at its darkest
RING_PRE = "hardware.hud_ring"  # the strips' ring before its retone (work/ARC-UI-4226/before-promotion)
ART = "census/frames/22-char_maint/f0.png"
PRESSED_FRAME = 1               # census frame of the pressed state (0 idle, 1 pressed, 2 hover)
PRESSED_FROM, PRESSED_TO = 14.5, 18.5   # units: the radial bins (1 unit wide, centred 15 to 18) of the rim zone the pressed dimming reads
PRESSED_SECTORS = 12            # angular sectors of 30 degrees, the first centred on the left, turning with the picture's y down
ORIGINAL_CENTRE = (19.82, 19.76)   # the original's dome centre in its 39 x 39 px frames (the alpha circle's)


class TabKitError(Exception):
    pass


def socket_offset() -> tuple[float, float]:
    """The original's socket centre minus the middle of its tab's art (units): the same for the three tabs."""
    offsets = {(round(s[0] - (p[0] + TAB_UNITS / 2), 3), round(s[1] - (p[1] + TAB_UNITS / 2), 3)) for s, p in zip(SOCKETS, TAB_PLACES)}
    if len(offsets) != 1:
        raise TabKitError(f"the three sockets stand differently on their arts: {sorted(offsets)}")
    return next(iter(offsets))


def target(local: Path) -> dict[str, float]:
    """The mean luma by radius of the original's three socket rings (`ring_retone.target_profile` on art 22 at 3.6 px a unit)."""
    if shutil.which("magick") is None:
        raise TabKitError("ImageMagick `magick` is not installed")
    art = local / ART
    if not art.is_file():
        raise TabKitError(f"no {art}")
    with tempfile.TemporaryDirectory() as tmp:
        big = Path(tmp) / "art22.png"
        subprocess.run(["magick", str(art), "-filter", "Lanczos", "-resize", "2880x1440!", str(big)], check=True)
        return ring_retone.target_profile(pngio.read(big), SOCKETS)


def clip_circle(image: pngio.Image, radius: float | None = None) -> pngio.Image:
    """The picture with its alpha multiplied by a smooth circle about its middle (an edge one pixel wide); `radius` is `CUT_RADIUS` at the master's size."""
    radius = CUT_RADIUS * image.w / TAB_MASTER if radius is None else radius
    out = pngio.Image(image.w, image.h, bytearray(image.data), image.source_alpha)
    cx, cy = image.w / 2.0, image.h / 2.0
    for y in range(image.h):
        for x in range(image.w):
            i = (y * image.w + x) * 4
            if not image.data[i + 3]:
                continue
            k = max(0.0, min(1.0, radius - math.hypot(x + 0.5 - cx, y + 0.5 - cy) + 0.5))
            out.data[i + 3] = int(round(image.data[i + 3] * k))
    return out


def luma_by_radius(image: pngio.Image, centre: tuple[float, float], per_unit: float, lo: float, hi: float, step: float = 0.5, glyph_free: bool = True) -> dict[float, float]:
    """Mean luma of the opaque pixels by radius in units (bins of `step` from `lo` to `hi`) about `centre` (px)."""
    bins: dict[int, list[float]] = {}
    for y in range(image.h):
        for x in range(image.w):
            r, g, b, a = image.pixel(x, y)
            if a < 200:
                continue
            u = math.hypot(x + 0.5 - centre[0], y + 0.5 - centre[1]) / per_unit
            if lo <= u < hi:
                bins.setdefault(int((u - lo) / step), []).append((299 * r + 587 * g + 114 * b) / 1000.0)
    return {lo + (k + 0.5) * step: sum(v) / len(v) for k, v in sorted(bins.items())}


def original_rim(frames: Path) -> dict[float, float]:
    """The mean luma by radius of the original's three tab frames (idle, 39 x 39 px) about their alpha circle's centre (19.82, 19.76), from `RIM_FROM` to `RIM_TO` units: the dome's body, its rim light (peak at 17.5) and the dark beyond it."""
    sums: dict[float, list[float]] = {}
    for folder in FRAMES:
        for radius, luma in luma_by_radius(pngio.read(frames / folder / "f0.png"), (19.82, 19.76), 1.0, RIM_FROM, RIM_TO).items():
            sums.setdefault(radius, []).append(luma)
    return {radius: sum(v) / len(v) for radius, v in sums.items()}


def shrink(image: pngio.Image, factor: float, extend: float | None = None) -> pngio.Image:
    """The picture scaled about its middle by `factor` (bilinear, premultiplied alpha), so what was at radius r stands at r x factor. `extend` (px, for an opaque plate): a source farther from the middle than this is read at this radius along the same
    direction, so the plate's ragged edge is not carried in (its colour stays opaque to the new edge)."""
    w, h = image.w, image.h
    out = pngio.Image(w, h, bytearray(w * h * 4), image.source_alpha)
    cx, cy = w / 2.0, h / 2.0

    def at(x: int, y: int) -> tuple[float, float, float, float]:
        if not (0 <= x < w and 0 <= y < h):
            return (0.0, 0.0, 0.0, 0.0)
        r, g, b, a = image.pixel(x, y)
        return (r * a, g * a, b * a, float(a))

    for y in range(h):
        for x in range(w):
            px, py = (x + 0.5 - cx) / factor, (y + 0.5 - cy) / factor
            if extend is not None and math.hypot(px, py) > extend:
                px, py = px * extend / math.hypot(px, py), py * extend / math.hypot(px, py)
            sx, sy = cx + px - 0.5, cy + py - 0.5
            x0, y0 = math.floor(sx), math.floor(sy)
            fx, fy = sx - x0, sy - y0
            acc = [0.0, 0.0, 0.0, 0.0]
            for i, j, k in ((x0, y0, (1 - fx) * (1 - fy)), (x0 + 1, y0, fx * (1 - fy)), (x0, y0 + 1, (1 - fx) * fy), (x0 + 1, y0 + 1, fx * fy)):
                q = at(i, j)
                for n in range(4):
                    acc[n] += q[n] * k
            if acc[3] > 0:
                o = (y * w + x) * 4
                out.data[o:o + 4] = bytes((*(max(0, min(255, round(acc[n] / acc[3]))) for n in range(3)), max(0, min(255, round(acc[3])))))
    return out


def match_rim(plate: pngio.Image, target: dict[float, float]) -> pngio.Image:
    """The plate's brightness by radius (0.5 unit bins from `RIM_FROM` out) brought to the original dome's: a gain per radius, 1 inside the dome's body (the symbol's zone) and rising over a unit to the full gain, so the rim light stands where the original's does
    and the dome meets the dark gap with the original's edge. Alpha untouched."""
    per = plate.w / TAB_UNITS
    own = luma_by_radius(plate, (plate.w / 2.0, plate.h / 2.0), per, RIM_FROM, RIM_TO)
    gain = {radius: max(0.5, min(1.8, target[radius] / max(own[radius], 1.0))) for radius in own if radius in target}
    out = pngio.Image(plate.w, plate.h, bytearray(plate.data), plate.source_alpha)
    keys = sorted(gain)
    for y in range(plate.h):
        for x in range(plate.w):
            i = (y * plate.w + x) * 4
            if not plate.data[i + 3]:
                continue
            u = math.hypot(x + 0.5 - plate.w / 2.0, y + 0.5 - plate.h / 2.0) / per
            if u < RIM_FROM:
                continue
            lower = max((k for k in keys if k <= u), default=keys[0])
            upper = min((k for k in keys if k >= u), default=keys[-1])
            t = 0.0 if upper == lower else (u - lower) / (upper - lower)
            g = gain[lower] * (1 - t) + gain[upper] * t
            g = 1 + (g - 1) * min(1.0, (u - RIM_FROM) / 1.0)
            out.data[i:i + 3] = bytes(max(0, min(255, round(v * g))) for v in plate.data[i:i + 3])
    return out


def dome_plate(idle: pngio.Image, target: dict[float, float] | None = None) -> pngio.Image:
    """The ringless idle dome: concentric dome (`plate_rim_even`), scaled by `RIM_SHRINK` so that its rim light stands at the original's radius, the rim brought to the original's brightness by radius (`match_rim`; the strips' plain `ring_retone.darken_rim`
    when no target is given) and one smooth circle (`CUT_RADIUS`: the generated plate's ragged edge, 67.6 to 68.9 px, is gone)."""
    moved = shrink(plate_rim_even.even_plate(idle), RIM_SHRINK, extend=EDGE_VALID)
    return clip_circle(match_rim(moved, target) if target else ring_retone.darken_rim(moved))


def overlay(over: pngio.Image, idle: pngio.Image, plate: pngio.Image) -> pngio.Image:
    """A hover or pressed overlay resampled beside its idle plate (the same dome and the same scale) and clipped to the new plate."""
    moved = shrink(plate_rim_even.even_plate(over, idle), RIM_SHRINK)
    out = pngio.Image(moved.w, moved.h, bytearray(moved.data), moved.source_alpha)
    for i in range(3, len(out.data), 4):
        out.data[i] = out.data[i] * plate.data[i] // 255
    return out


def rim_table(image: pngio.Image, centre: tuple[float, float], per_unit: float) -> list[list[float]]:
    """The mean luma of the opaque pixels (alpha 250 and more) by sector (`PRESSED_SECTORS`) and 1 unit radial bin (centred `PRESSED_FROM` + 0.5 up to `PRESSED_TO`) about `centre` px; a bin with no pixel reads -1."""
    rings = int(round(PRESSED_TO - PRESSED_FROM))
    sums = [[0.0] * rings for _ in range(PRESSED_SECTORS)]
    counts = [[0] * rings for _ in range(PRESSED_SECTORS)]
    for y in range(image.h):
        for x in range(image.w):
            r, g, b, a = image.pixel(x, y)
            if a < 250:
                continue
            dx, dy = (x + 0.5 - centre[0]) / per_unit, (y + 0.5 - centre[1]) / per_unit
            u = math.hypot(dx, dy)
            if not PRESSED_FROM <= u < PRESSED_TO:
                continue
            sector = int(((math.degrees(math.atan2(dy, dx)) + 180.0 + 180.0 / PRESSED_SECTORS) % 360.0) // (360.0 / PRESSED_SECTORS))
            k = int(u - PRESSED_FROM)
            sums[sector][k] += (299 * r + 587 * g + 114 * b) / 1000.0
            counts[sector][k] += 1
    return [[sums[s][k] / counts[s][k] if counts[s][k] else -1.0 for k in range(rings)] for s in range(PRESSED_SECTORS)]


def original_pressed_table(frames: Path) -> list[list[float]]:
    """`rim_table` of the original's three pressed frames (39 x 39 px, 1 px a unit), averaged."""
    tables = [rim_table(pngio.read(frames / folder / f"f{PRESSED_FRAME}.png"), ORIGINAL_CENTRE, 1.0) for folder in FRAMES]
    return [[(lambda v: sum(v) / len(v) if v else -1.0)([t[s][k] for t in tables if t[s][k] >= 0]) for k in range(len(tables[0][0]))] for s in range(PRESSED_SECTORS)]


def pressed_rim(overlay_in: pngio.Image, idle: pngio.Image, goal: list[list[float]]) -> pngio.Image:
    """The pressed overlay with more alpha in the rim zone, so that the plate under it plus the overlay read `goal` (`original_pressed_table`) by sector and radius. A gain below 1 per (sector, bin) is the goal over the composite's own mean (sampled the
    same way, bins of 1 unit), interpolated between bin centres and sectors and fading in over a unit from `PRESSED_FROM`; where the overlay colour is dark the alpha rises to `1 - gain (1 - alpha)` (the general form for any overlay colour is solved
    on luma). The overlay never lightens and its colour is kept."""
    per = idle.w / TAB_UNITS
    centre = (idle.w / 2.0, idle.h / 2.0)
    composite = pngio.Image(idle.w, idle.h, bytearray(idle.data), idle.source_alpha)
    for i in range(0, len(composite.data), 4):
        a = overlay_in.data[i + 3] / 255.0
        for c in range(3):
            composite.data[i + c] = int(round(overlay_in.data[i + c] * a + idle.data[i + c] * (1 - a)))
    own = rim_table(composite, centre, per)
    rings = len(own[0])
    gain = [[1.0 if goal[s][k] < 0 or own[s][k] <= 0 else max(0.0, min(1.0, goal[s][k] / own[s][k])) for k in range(rings)] for s in range(PRESSED_SECTORS)]
    out = pngio.Image(overlay_in.w, overlay_in.h, bytearray(overlay_in.data), overlay_in.source_alpha)
    width = 360.0 / PRESSED_SECTORS
    for y in range(out.h):
        for x in range(out.w):
            i = (y * out.w + x) * 4
            if not idle.data[i + 3]:
                continue
            dx, dy = (x + 0.5 - centre[0]) / per, (y + 0.5 - centre[1]) / per
            u = math.hypot(dx, dy)
            if u < PRESSED_FROM:
                continue
            angle = (math.degrees(math.atan2(dy, dx)) + 180.0) / width    # sector centres at 0, 1, 2 ... (the first is the left)
            s0 = int(math.floor(angle)) % PRESSED_SECTORS
            s1, ts = (s0 + 1) % PRESSED_SECTORS, angle - math.floor(angle)
            pos = min(max(u - PRESSED_FROM - 0.5, 0.0), rings - 1.0)
            k0 = int(math.floor(pos))
            k1, tk = min(k0 + 1, rings - 1), pos - math.floor(pos)
            g = 0.0
            for s, ws in ((s0, 1 - ts), (s1, ts)):
                g += ws * (gain[s][k0] * (1 - tk) + gain[s][k1] * tk)
            g = 1.0 + (g - 1.0) * min(1.0, u - PRESSED_FROM)
            a = out.data[i + 3] / 255.0
            li = (299 * idle.data[i] + 587 * idle.data[i + 1] + 114 * idle.data[i + 2]) / 1000.0
            lc = (299 * out.data[i] + 587 * out.data[i + 1] + 114 * out.data[i + 2]) / 1000.0
            if li - lc < 8.0:
                continue
            lcomp = li * (1 - a) + lc * a
            want = (li - g * lcomp) / (li - lc)
            out.data[i + 3] = int(round(255 * max(a, min(1.0, want))))
    return out


def plates(masters: Path, target: dict[float, float] | None = None) -> dict[str, pngio.Image]:
    """The new plate and overlays of the three tabs by part id."""
    out: dict[str, pngio.Image] = {}
    for name in NAMES:
        idle = pngio.read(masters / f"plate.{name}.png")
        new = dome_plate(idle, target)
        out[f"plate.{name}"] = new
        for state in ("hover", "pressed"):
            out[f"plate.{name}_{state}"] = overlay(pngio.read(masters / f"plate.{name}_{state}.png"), idle, new)
    return out


def concentric(image: pngio.Image) -> pngio.Image:
    """The ring with its brass edge and its opening on one centre. The generated ring's inner shadow is thick at the lower right and thin at the top (the circle fitted to the brass edge stands 1.2 px left and 2.2 px up of the enclosed pocket's centre, and a
    dome seen through the pocket looks pushed up), where the original's dark gap is even all round (fitted on art 22, `target`). The picture is moved so that the brass edge's circle is about `ring_retone.OPENING`, the opening is cut again as a circle of
    `ring_retone.R0` units about it (a pixel soft edge) and what the old opening left uncovered between that circle and the brass is filled with the gap's own dark."""
    fit = brass_opening(image)
    if fit is None:
        raise TabKitError("the ring's brass edge cannot be read")
    moved = round_kit.translated(image, ring_retone.OPENING[0] - fit[0], ring_retone.OPENING[1] - fit[1])
    out = pngio.Image(moved.w, moved.h, bytearray(moved.data), moved.source_alpha)
    hole, brass = ring_retone.R0 * ring_retone.PER_UNIT, fit[2]
    for y in range(moved.h):
        for x in range(moved.w):
            d = math.hypot(x + 0.5 - ring_retone.OPENING[0], y + 0.5 - ring_retone.OPENING[1])
            i = (y * moved.w + x) * 4
            edge = max(0.0, min(1.0, d - hole + 0.5))
            if edge == 0.0:
                out.data[i:i + 4] = bytes(4)
                continue
            old = moved.data[i + 3] / 255.0
            if d < brass - 1.0 and old < 1.0:
                keep = [moved.data[i + k] * old for k in range(3)]
                out.data[i:i + 3] = bytes(int(round(keep[k] + GAP_COLOUR[k] * (1.0 - old))) for k in range(3))
                out.data[i + 3] = int(round(255 * edge))
            else:
                out.data[i + 3] = int(round(moved.data[i + 3] * edge))
    return out


def polar_target(local: Path) -> list[list[float]]:
    """The mean luma of the original's three socket rings by radius (`POLAR_STEP` bins from `POLAR_R0`) and angle (`POLAR_SECTORS` sectors, from the left, turning with the picture's y down) about each ring's centre (fitted by its dark gap), art 22 at 3.6 px a unit by the nearest pixel, as the game draws it (its thin lines are as wide as a pixel there)."""
    if shutil.which("magick") is None:
        raise TabKitError("ImageMagick `magick` is not installed")
    art = local / ART
    if not art.is_file():
        raise TabKitError(f"no {art}")
    with tempfile.TemporaryDirectory() as tmp:
        big = Path(tmp) / "art22.png"
        subprocess.run(["magick", str(art), "-filter", "point", "-resize", "2880x1440!", str(big)], check=True)
        strip = pngio.read(big)
    sums = [[[0.0, 0] for _ in range(POLAR_SECTORS)] for _ in range(POLAR_RINGS)]
    reach = int((POLAR_R0 + POLAR_RINGS * POLAR_STEP) * ring_retone.PER_UNIT) + 2
    for ux, uy in SOCKETS:
        cx, cy = ring_retone.fit_centre(strip, ux * ring_retone.PER_UNIT, uy * ring_retone.PER_UNIT)
        for y in range(int(cy) - reach, int(cy) + reach):
            for x in range(int(cx) - reach, int(cx) + reach):
                if not (0 <= x < strip.w and 0 <= y < strip.h):
                    continue
                dx, dy = x + 0.5 - cx, y + 0.5 - cy
                u = math.hypot(dx, dy) / ring_retone.PER_UNIT
                k = int((u - POLAR_R0) / POLAR_STEP)
                if 0 <= k < POLAR_RINGS:
                    r, g, b, _ = strip.pixel(x, y)
                    cell = sums[k][int((math.atan2(dy, dx) + math.pi) / (2 * math.pi) * POLAR_SECTORS) % POLAR_SECTORS]
                    cell[0] += ring_retone.luma(r, g, b)
                    cell[1] += 1
    return soften([[cell[0] / cell[1] if cell[1] else 0.0 for cell in row] for row in sums])


def soften(table: list[list[float]]) -> list[list[float]]:
    """The table smoothed along the radius (gaussian, `POLAR_SOFT` bins) and, lightly, round the angle (1 2 1)."""
    weights = {d: math.exp(-0.5 * (d / POLAR_SOFT) ** 2) for d in range(-4, 5)}
    n, m = len(table), len(table[0])
    along = [[sum(weights[d] * table[min(n - 1, max(0, k + d))][j] for d in weights) / sum(weights.values()) for j in range(m)] for k in range(n)]
    return [[(along[k][(j - 1) % m] + 2 * along[k][j] + along[k][(j + 1) % m]) / 4.0 for j in range(m)] for k in range(n)]


def polar_mean(image: pngio.Image) -> list[list[float]]:
    """The mean luma of the ring's opaque pixels by radius and angle about its opening, the same bins as `polar_target` (0 where a bin holds none)."""
    sums = [[[0.0, 0] for _ in range(POLAR_SECTORS)] for _ in range(POLAR_RINGS)]
    for y in range(image.h):
        for x in range(image.w):
            r, g, b, a = image.pixel(x, y)
            if a < 128:
                continue
            dx, dy = x + 0.5 - ring_retone.OPENING[0], y + 0.5 - ring_retone.OPENING[1]
            k = int((math.hypot(dx, dy) / ring_retone.PER_UNIT - POLAR_R0) / POLAR_STEP)
            if 0 <= k < POLAR_RINGS:
                cell = sums[k][int((math.atan2(dy, dx) + math.pi) / (2 * math.pi) * POLAR_SECTORS) % POLAR_SECTORS]
                cell[0] += ring_retone.luma(r, g, b)
                cell[1] += 1
    return [[cell[0] / cell[1] if cell[1] else 0.0 for cell in row] for row in sums]


def angular(image: pngio.Image, target_table: list[list[float]]) -> pngio.Image:
    """The ring's colours scaled so its mean luma by radius and angle is the target's: the bright arc at the upper left, the even dark gap and the two lines of the original's profile (a scale of each pixel, `POLAR_CLAMP`, interpolated between the bins; gone beyond `POLAR_END` units)."""
    have = soften_angle(polar_mean(image))
    scale = [[min(POLAR_CLAMP[1], max(POLAR_CLAMP[0], target_table[k][j] / have[k][j])) if have[k][j] > 0.5 and target_table[k][j] > 0 else 1.0 for j in range(POLAR_SECTORS)] for k in range(POLAR_RINGS)]
    out = pngio.Image(image.w, image.h, bytearray(image.data), image.source_alpha)
    for y in range(image.h):
        for x in range(image.w):
            i = (y * image.w + x) * 4
            if image.data[i + 3] == 0:
                continue
            dx, dy = x + 0.5 - ring_retone.OPENING[0], y + 0.5 - ring_retone.OPENING[1]
            u = math.hypot(dx, dy) / ring_retone.PER_UNIT
            if u < POLAR_R0 or u >= POLAR_R0 + POLAR_RINGS * POLAR_STEP:
                continue
            fk = (u - POLAR_R0) / POLAR_STEP - 0.5
            k0 = max(0, min(POLAR_RINGS - 2, int(math.floor(fk))))
            tk = max(0.0, min(1.0, fk - k0))
            fj = (math.atan2(dy, dx) + math.pi) / (2 * math.pi) * POLAR_SECTORS - 0.5
            j0 = int(math.floor(fj))
            tj = fj - j0
            row = [scale[k0 + a][(j0 + b) % POLAR_SECTORS] for a in (0, 1) for b in (0, 1)]
            factor = (row[0] * (1 - tj) + row[1] * tj) * (1 - tk) + (row[2] * (1 - tj) + row[3] * tj) * tk
            weight = 1.0 if u <= POLAR_FULL else max(0.0, (POLAR_END - u) / (POLAR_END - POLAR_FULL))
            factor = 1.0 + (factor - 1.0) * weight
            for c in range(3):
                out.data[i + c] = max(0, min(255, int(round(image.data[i + c] * factor))))
    return out


def soften_angle(table: list[list[float]]) -> list[list[float]]:
    m = len(table[0])
    return [[(row[(j - 1) % m] + 2 * row[j] + row[(j + 1) % m]) / 4.0 if row[j] > 0 else 0.0 for j in range(m)] for row in table]


def ring(pre: pngio.Image, tgt: dict[str, float], factor: float = 0.86, gap_darken: float = 0.7, polar: list[list[float]] | None = None) -> pngio.Image:
    """The strips' retone (`ring_retone.retone`), the brass edge and the opening brought to one centre, and the radial brightness brought to the target again about that centre."""
    first = ring_retone.retone(pre, tgt, factor, gap_darken, ring_retone.BLUR)
    out = ring_retone.retone(concentric(first), tgt, 1.0, 0.0, 0.0)
    return angular(out, polar) if polar else out


def brass_opening(image: pngio.Image) -> tuple[float, float, float] | None:
    """The circle (x, y, r) in master px fitted to the inner edge of the ring's brass (the half rise of each ray's own brightness, `centring_check.relative_inner_fit`: the ring's lighting is uneven, so a fixed brass colour fails on its dark side)."""
    fit = centring_check.opening(image)
    if fit is None:
        return None
    seed = (fit[0] * image.w, fit[1] * image.h)
    return centring_check.relative_inner_fit(image, seed)


def composer_opening() -> tuple[float, float] | None:
    """`SheetTabRingOpeningX/Y` of the viewer's composer (the ring's brass circle the game centres on the dome): it is the fit of the master, so a new ring master needs the pair again."""
    source = (ROOT / "src/Arcanum.Presentation/SteamwovenKitComposer.cs").read_text(encoding="utf-8")
    found = dict(re.findall(r"(SheetTabRingOpening[XY]) = ([\d.]+)", source))
    return (float(found["SheetTabRingOpeningX"]), float(found["SheetTabRingOpeningY"])) if len(found) == 2 else None


def measure(masters: Path) -> list[str]:
    lines = []
    for name in NAMES:
        plate = pngio.read(masters / f"plate.{name}.png")
        dome = centring_check.visible_dome(plate)
        alpha = centring_check.face_circle(plate)
        lines.append(f"plate.{name}: dome {dome[0] - plate.w / 2:+.2f}, {dome[1] - plate.h / 2:+.2f} px from the middle, r {dome[2]:.2f}; alpha circle {alpha[0] - plate.w / 2:+.2f}, {alpha[1] - plate.h / 2:+.2f}, r {alpha[2]:.2f}" if dome and alpha else f"plate.{name}: no circle")
    path = masters / f"{RING_PART}.png"
    if path.is_file():
        image = pngio.read(path)
        fit = brass_opening(image)
        lines.append(f"{RING_PART}: {image.w} x {image.h}, inner brass edge " + (f"{fit[0]:.3f}, {fit[1]:.3f} r {fit[2]:.2f} px ({fit[2] / ring_retone.PER_UNIT:.2f} units)" if fit else "not found"))
        constants = composer_opening()
        if fit and constants:
            state = "OK" if abs(fit[0] - constants[0]) <= 0.01 and abs(fit[1] - constants[1]) <= 0.01 else "MISMATCH: set SheetTabRingOpeningX/Y to the fitted pair"
            lines.append(f"SteamwovenKitTable.SheetTabRingOpeningX/Y = {constants[0]}, {constants[1]}: {state}")
    return lines


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    t = sub.add_parser("target")
    t.add_argument("--out", type=Path, required=True)
    t.add_argument("--local-root", type=Path, default=None)
    t.add_argument("--polar-out", type=Path, default=None)
    r = sub.add_parser("ring")
    r.add_argument("--pre", type=Path, required=True)
    r.add_argument("--target", type=Path, required=True)
    r.add_argument("--out", type=Path, required=True)
    r.add_argument("--factor", type=float, default=0.86)
    r.add_argument("--gap-darken", type=float, default=0.7)
    r.add_argument("--polar", type=Path, default=None)
    p = sub.add_parser("plates")
    p.add_argument("--masters", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--report", action="store_true")
    p.add_argument("--local-root", type=Path, default=None)
    q = sub.add_parser("pressed-rim")
    q.add_argument("--masters", type=Path, required=True)
    q.add_argument("--out", type=Path, required=True)
    q.add_argument("--local-root", type=Path, default=None)
    m = sub.add_parser("measure")
    m.add_argument("--masters", type=Path, required=True)
    args = parser.parse_args(argv)
    try:
        if args.command == "target":
            local = args.local_root or prompt_library.default_local_root()
            args.out.write_text(json.dumps(target(local)))
            if args.polar_out:
                args.polar_out.write_text(json.dumps(polar_target(local)))
            print(f"SHEET TAB target written {args.out}")
        elif args.command == "ring":
            pngio.write(args.out, ring(pngio.read(args.pre), json.loads(args.target.read_text()), args.factor, args.gap_darken, json.loads(args.polar.read_text()) if args.polar else None))
            print(f"SHEET TAB ring written {args.out}")
        elif args.command == "plates":
            local = args.local_root or prompt_library.default_local_root()
            args.out.mkdir(parents=True, exist_ok=True)
            for ident, image in plates(args.masters, original_rim(local / "census" / "frames")).items():
                pngio.write(args.out / f"{ident}.png", image)
            print(f"SHEET TAB plates written {args.out}")
            if args.report:
                print("\n".join(measure(args.out)))
        elif args.command == "pressed-rim":
            local = args.local_root or prompt_library.default_local_root()
            goal = original_pressed_table(local / "census" / "frames")
            args.out.mkdir(parents=True, exist_ok=True)
            for name in NAMES:
                pngio.write(args.out / f"plate.{name}_pressed.png", pressed_rim(pngio.read(args.masters / f"plate.{name}_pressed.png"), pngio.read(args.masters / f"plate.{name}.png"), goal))
            print(f"SHEET TAB pressed overlays written {args.out}")
        else:
            print("\n".join(measure(args.masters)))
    except (TabKitError, OSError, ValueError) as error:
        print(f"SHEET TAB FAIL: {error}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
