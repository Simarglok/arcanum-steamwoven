#!/usr/bin/env python3
"""ARC-UI-3271 (batch B-BUTTONS, slice 3d): the large and special round buttons NextBut 321, BackBut 323 (61 x 61 units), MapTravelBut 813 (57 x 57), TakeAllButt 808 (51 x 50), navbutton 139 (45 x 45) and MagickWeapon_Butt 563 (35 x 36) as kit
parts, PACK FIRST (rule P, owner 2026-11-25): the old HD pack has a 4x frame of every state of every one of these arts, so a part is that frame + an ANALYTIC alpha (the runtime's soft shadow is the round-part layer's, not baked); nothing is generated and the
symbol of a frame is the pack's own (it is not recomputed, redrawn or recoloured).

    python3 -B tools/steamwoven_ui/big_button_kit.py measure [--only NAME,...]                       (the circle of each art on the original and on the pack frames: the numbers the table below holds)
    python3 -B tools/steamwoven_ui/big_button_kit.py check   [--only NAME,...]
    python3 -B tools/steamwoven_ui/big_button_kit.py build   [--out DIR] [--only NAME,...] [--dry-run]    (the parts -> DIR (default masters/) and DIR/records or provenance/rule/)
    python3 -B tools/steamwoven_ui/big_button_kit.py sheet --out FILE [--only NAME,...] [--zoom N] [--masters DIR]   (rows original | old pack frame | after, columns the states, English labels)
    python3 -B tools/steamwoven_ui/big_button_kit.py self-test

Two cuts, by the art:

* `round` (NextBut, BackBut, MapTravelBut: an olive dome in a black outline; navbutton: a bronze ball in a gold ring; MagickWeapon_Butt: a silver ring round a black well): the circle the runtime's round-part layer cuts (`AreaKitRoundParts`:
  centre and the gold's or the dome's radius in units from the art's corner, plus the half unit `Trim`), measured on the original's frames and checked on the pack's (`measure`). The olive domes' circle is the dome's face plus its black outline
  (1.5 units; MapTravelBut ends at 27.2 units, inside the runtime's circle, ARC-UI-5863); the old drop shadow that the original paints lower right inside its frame lies outside the cut and is dropped. NextBut and BackBut are ONE picture in the original (the two frames are identical apart from the arrow), but the pack
  redrew them at two sizes (the dome's face is 1.0 unit smaller in the pack's NextBut, TRD `MenuBackButton`), so each pack frame of the three olive domes is put onto the ORIGINAL's face circle (a similarity: shift and scale, Catmull-Rom) before the cut.
TakeAllButt has a cut of its own: the original paints a ragged disc of its wood round the gold ring, redder than the window's. The part ends at the ring's outer edge and casts a soft short shadow to the lower right, baked in because the runtime draws this art `Uncut` and
`Shadowless` (ARC-UI-5847, owner 2026-12-26).
* `pack` (no art now): the pack's own alpha, resampled to the master (bilinear), no circle; the colour beyond the alpha is carried outwards.

The parts follow the runtime's convention (`SteamwovenKitComposer.ButtonLayers`): `plate.<name>` the idle face, `glyph.<name>` EMPTY (the symbol is in the frame), `plate.<name>_hover` and `_pressed` the other states' whole faces (a state the art has no frame for has
no part: the two-frame arts have no hover). The frames: idle 0, pressed 1, hover 2 (the bar's look order, `round_kit.py`; NextBut and BackBut: the pressed frame's symbol is one unit lower, the hover frame's is lit, measured).

Nothing here holds art: every picture is read from and written to the ignored `local/` (the pack is `local/hd-packs/interface-redraw-4x`, read only). Standard library only (`pngio.py`); ImageMagick for `sheet`. Exit 0 = done, 1 = a check failed, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import math
import shutil
import statistics
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

HERE = Path(__file__).resolve().parent
try:
    from . import button_kit, pngio, prompt_library, school_kit
except ImportError:  # run as a script
    sys.path.insert(0, str(HERE))
    import button_kit  # type: ignore
    import pngio  # type: ignore
    import prompt_library  # type: ignore
    import school_kit  # type: ignore

Image = pngio.Image
Circle = school_kit.Circle
TOOL_VERSION = 1
MANIFEST = HERE / "kit.json"
PACK_PX = 4                    # px per unit of the pack's frames
SMOOTH_MEDIAN, SMOOTH_SIGMA = 0.75, 0.5      # units: the median window and the Gaussian of the grain smoothing (the wide button's dome, #3365, `ring_button_kit.py`)
SMOOTH_FACE = (23.4, 24.4)                  # units: full smoothing inside the first radius, none from the second (the wide button's is (20.8, 22.0) on its 25.0 dome; here the thin ring and the rim dots lie just outside 24)
GLYPH_FLOOR = 20                             # the sign's weight is its colour excess over this
GLYPH_GROW = {"olive": 1.5, "ring": 1.0}     # units: the region round a sign that moves with it (its cells, bevel lines and glow)
GLYPH_TOLERANCE = 0.02                       # units: a sign nearer than this to the original's is left alone
FACE_PASSES = 2                              # read-back corrections of the dome's shift and scale
RIM_MEDIAN = 0.5                             # units: the median window that takes the single-pixel dots off the dome's rim
SIGN_KEEP = 1.5                              # units: a sign's cells and bevel lines are kept this far round the sign's colour
OUTLINE = 1.5                  # units: the olive domes' black outline kept outside the face
FACE_GAP = 18                  # luma at or under which a pixel is the black gap round an olive dome's face
LABEL_FONT = button_kit.LABEL_FONT
STATE_NUMBER = {"idle": 0, "pressed": 1, "hover": 2}


class BigButtonError(Exception):
    pass


@dataclass(frozen=True)
class Button:
    art: int
    folder: str                                    # the original's frames in the census
    name: str                                      # the pack's art name and the parts' name
    frames: dict[str, int]                         # state -> frame number
    circle: Circle | None                          # the runtime's cut (None: the pack's own alpha)
    face: tuple[float, float, float] | None = None  # the dome's face circle on the ORIGINAL (cx, cy, radius, units): every pack frame is put onto it (None: the pack frame as it is)
    sign: object = None                            # the test of a sign pixel (r, g, b) -> bool on an olive dome (None: a plain dome); the dome's fine grain is smoothed off outside the sign
    excess: object = None                          # (r, g, b) -> how far the sign's colour stands over the others (None: no sign); the weight of a pixel in the sign's centre (GLYPH_FLOOR taken off)
    swap: bool = False                             # the pressed frame's sign is the hover frame's moved to where the original's pressed sign stands (the pack's pressed sign carries a doubled bevel edge)
    rim: tuple = ()                                # ((state, dx, dy), ...): the state's rim and body are moved by (dx, dy) units, the sign and the alpha stay (ARC-UI-5203: the pack's pressed Next frame has its rim off the original's)
    shadow: object = None                          # `school_kit.Shadow`, units: a soft shadow baked in under the cut (None: the runtime casts it)
    fit: bool = True                               # put every pack frame onto the original's face circle (a similarity); False: the frame stays on the art's grid as the pack has it (the face circle is read only to find the dome the grain smoothing covers)
    gap: tuple[float, float] | None = None         # units from the face circle's centre: the colour is the frame's own up to the first radius and black from the second (ARC-UI-5863; None: the frame's own gap)
    rim_band: tuple[float, float, float, float] | None = None   # units on the dome (its face OLIVE_FACE): `calm_rim` starts at the first radius, is whole from the second to the third and ends at the fourth (ARC-UI-5973; None: the rim as `calm_face` leaves it)


# The circles are measured on the original's frames (`measure`): the olive domes' face up to the black gap (first crossing of luma FACE_GAP, a circle fitted to 120 rays), the rings' outer gold or silver edge (checked on the pack's frames and by overlay).
OLIVE_FACE = 26.63
# ARC-UI-5863: the pack's frames of 813 keep dashes of the old brass ring (luma up to 88) in the black gap outside the dome; the original's gap is black and the dome's edge a circle.
# The step starts 0.23 unit inside the face's radius, on the dome's own falling edge: from the radius itself the pack's wobble of the edge stays.
GAP_TRAVEL = (26.4, 27.0)
# The face ends just outside its black edge: the ring's metal in `backdrop.mapmain` starts 27.5 units from the dome's centre at the upper left (27.1 to 27.8 in the original), and a face cut at the
# other olive domes' 28.13 lays black over it, which doubles the thin line there. The runtime's own cut (28.13) stays outside this one.
CUT_TRAVEL = 27.2

# ARC-UI-5973: the pack's upscale left a row of dots on the pressed dome's upper left band and a thin broken line 24.5 units from the centre low on the dome, both under the reach of `calm_face`'s small median. The original's rim is even along the arc.
RIM_TRAVEL = (23.2, 23.9, 26.0, 26.4)       # ends where GAP_TRAVEL starts, so the dome's edge stays the accepted one
RIM_ARC_SIGMA = 1.5                         # units along the arc: over the dots' step of about 1.1 units, far under the highlight's length
RIM_LINE = 0.55                             # units: half the radial median's window; it takes off the line (0.4 unit wide) and keeps the highlight (2 units wide)
RIM_RADIAL_SIGMA = 0.35                     # units: softens the median's steps and the pack's step of tone at the line
RIM_LIGHT = (60.0, 100.0)                   # luma of the evened rim: under the first it is taken whole, from the second the frame's own pixels stay (the idle highlight)
RIM_STEP = 0.125                            # units: the polar grid's step, half a pixel of the pack's frame


def _excess(index: int):
    others = [i for i in range(3) if i != index]
    return lambda r, g, b: (r, g, b)[index] - max((r, g, b)[others[0]], (r, g, b)[others[1]])


def green_sign(r: int, g: int, b: int) -> bool:
    return g - r >= 25 and g >= 60


def red_sign(r: int, g: int, b: int) -> bool:
    return r - g >= 30 and r >= 60


# ARC-UI-5203 (owner 2026-12-22, option A): the pack's pressed NextBut frame, put on the idle frame's face circle like the other states, has its rim 0.3 to 0.46 unit right and 0.2 down of where the original's pressed frame stands relative to its idle one
# (two estimators on the 61 px original: the face edge at the black gap and the half-rise of the rim; `plate.backbut_pressed` is within 0.05). The rim and body move by this shift; the sign (already on the original's place) and the alpha stay.
RIM_SHIFT_NEXT_PRESSED = (("pressed", -0.50, -0.24),)

# ARC-UI-5847: the outer edge of the take-all button's gold ring, on the original's and the pack's frames; its shadow ends about 5 units past the ring, as the dark in the original's disc does
TAKE_ALL = Circle(51, 50, 24.30, 24.00, 18.30, 0.0)
TAKE_ALL_SHADOW = school_kit.Shadow(2.4, 1.4, 0.8)

BUTTONS = (
    Button(321, "321-NextBut", "nextbut", {"idle": 0, "pressed": 1, "hover": 2}, Circle(61, 61, 28.50, 28.05, OLIVE_FACE + OUTLINE - 0.4, 0.4), (28.50, 28.05, OLIVE_FACE), green_sign, _excess(1), True, RIM_SHIFT_NEXT_PRESSED),
    Button(323, "323-BackBut", "backbut", {"idle": 0, "pressed": 1, "hover": 2}, Circle(61, 61, 28.50, 28.05, OLIVE_FACE + OUTLINE - 0.4, 0.4), (28.50, 28.05, OLIVE_FACE), red_sign, _excess(0), True),
    Button(813, "813-MapTravelBut", "maptravelbut", {"idle": 0, "pressed": 1}, Circle(57, 57, 27.51, 28.05, CUT_TRAVEL - 0.4, 0.4), (27.51, 28.05, OLIVE_FACE), fit=False, gap=GAP_TRAVEL, rim_band=RIM_TRAVEL),
    Button(139, "139-navbutton", "navbutton", {"idle": 0, "pressed": 1}, Circle(45, 45, 21.45, 21.60, 21.1, 0.4), None, None, None),
    Button(563, "563-MagickWeapon_Butt", "magickweapon_butt", {"idle": 0, "pressed": 1, "hover": 2}, Circle(35, 36, 17.60, 17.60, 17.6, 0.4), None, None, _excess(2)),
    Button(808, "808-TakeAllButt", "takeallbutt", {"idle": 0, "pressed": 1, "hover": 2}, TAKE_ALL, None, None, None, shadow=TAKE_ALL_SHADOW),
)
# The glyph of every button is empty (the symbol is in the frame); the order the parts are written in
_MANIFEST: dict | None = None


def ident_of(b: Button, state: str) -> str:
    return f"plate.{b.name}" if state == "idle" else f"plate.{b.name}_{state}"


def part_ids(b: Button) -> list[str]:
    ids = [ident_of(b, state) for state in b.frames]
    ids.insert(1, f"glyph.{b.name}")
    return ids


def coverage() -> dict[str, Button]:
    """Every part this tool makes, by id."""
    return {ident: b for b in BUTTONS for ident in part_ids(b)}


def provenance_of(ident: str) -> str:
    return f"rule:big_button_kit:{ident}"


def note_of(ident: str) -> str:
    b = coverage()[ident]
    if ident.startswith("glyph."):
        return f"EMPTY: the face of art {b.art} is whole in the plate (big_button_kit.py, ARC-UI-3271); the plate's canvas, size open"
    state = next(s for s in b.frames if ident_of(b, s) == ident)
    how = "cut at the ring's outer edge with a soft short shadow to the lower right (ARC-UI-5847)" if b.shadow is not None else "round alpha" if b.circle is not None else "the pack's own alpha (the wooden ring's ragged edge is the art)"
    aligned = ", put onto the original's dome circle" if b.face and b.fit else ""
    tail = "" if state == "idle" else "; the plate's canvas, size open"
    return f"the old HD pack's {state} frame of art {b.art}{aligned}, {how} (pack-first); big_button_kit.py, ARC-UI-3271{tail}"


def master_of(b: Button) -> tuple[int, int]:
    """The master's size of a button: the manifest row of its idle part."""
    global _MANIFEST
    if _MANIFEST is None:
        _MANIFEST = json.loads(MANIFEST.read_text(encoding="utf-8"))
    ident = ident_of(b, "idle")
    for part in _MANIFEST["parts"]:
        if part["id"] == ident and part.get("size"):
            return part["size"][0], part["size"][1]
    raise BigButtonError(f"the manifest has no sized row {ident}")


def art_size(b: Button) -> tuple[int, int]:
    """The art's size in units (the first frame of the census, or the circle's)."""
    if b.circle is not None:
        return b.circle.width, b.circle.height
    return {808: (51, 50)}[b.art]


# --- the pack frames ------------------------------------------------------------------------------------------------------------

def pack_frame(local: Path, b: Button, state: str) -> tuple[Image, Path]:
    try:
        frame, path = school_kit.read_pack(local, b.name, b.frames[state])
    except school_kit.SchoolError as error:
        raise BigButtonError(str(error)) from error
    w, h = art_size(b)
    if abs(frame.w / w - PACK_PX) > 0.05 or abs(frame.h / h - PACK_PX) > 0.05:
        raise BigButtonError(f"{b.name} {state}: the pack frame {frame.w} x {frame.h} is not the art's {w} x {h} at {PACK_PX} px per unit")
    return frame, path


def original_frame(frames: Path, b: Button, number: int) -> Image:
    path = frames / b.folder / f"f{number}.png"
    try:
        return pngio.read(path)
    except (OSError, pngio.PngError) as error:
        raise BigButtonError(f"{path}: {error}") from error


# --- measuring (the numbers of the table) -----------------------------------------------------------------------------------------

def kasa(points: list[tuple[float, float]]) -> tuple[float, float, float]:
    """Least-squares circle (centre x, y, radius) through the points (Kasa's algebraic fit)."""
    n = len(points)
    sx, sy = sum(p[0] for p in points), sum(p[1] for p in points)
    sxx, syy, sxy = sum(p[0] ** 2 for p in points), sum(p[1] ** 2 for p in points), sum(p[0] * p[1] for p in points)
    b1 = sum(p[0] ** 3 + p[0] * p[1] ** 2 for p in points)
    b2 = sum(p[0] ** 2 * p[1] + p[1] ** 3 for p in points)
    b3 = sxx + syy
    a = [[sxx, sxy, sx], [sxy, syy, sy], [sx, sy, n]]

    def det(m):
        return (m[0][0] * (m[1][1] * m[2][2] - m[1][2] * m[2][1]) - m[0][1] * (m[1][0] * m[2][2] - m[1][2] * m[2][0]) + m[0][2] * (m[1][0] * m[2][1] - m[1][1] * m[2][0]))
    d = det(a)
    if abs(d) < 1e-9:
        raise BigButtonError("the circle fit is degenerate")
    solution = []
    for column in range(3):
        m = [row[:] for row in a]
        for r, value in enumerate((b1, b2, b3)):
            m[r][column] = value
        solution.append(det(m) / d)
    cx, cy = solution[0] / 2, solution[1] / 2
    return cx, cy, math.sqrt(max(solution[2] + cx * cx + cy * cy, 0.0))


def face_circle(frame: Image, scale: float, start: tuple[float, float], gap: int = FACE_GAP) -> tuple[float, float, float, int]:
    """The circle of an olive dome's face in a frame at `scale` px per unit: along 120 rays from the centre outwards the first pixel at or under luma `gap` (the black gap round the face); outliers (the arrow's black edge reaches the face) are dropped;
    in units from the frame's corner."""
    w, h = frame.w, frame.h

    def luma(x: int, y: int) -> float:
        k = (y * w + x) * 4
        return frame.data[k] * 0.3 + frame.data[k + 1] * 0.59 + frame.data[k + 2] * 0.11
    cx, cy, r0 = start[0] * scale, start[1] * scale, 20.0 * scale
    kept: list[tuple[float, float]] = []
    for _ in range(5):
        hits = []
        for deg in range(0, 360, 3):
            t = math.radians(deg)
            dx, dy = math.cos(t), -math.sin(t)
            r = r0
            while r < min(w, h) / 2 * 1.1:
                x, y = cx + dx * r, cy + dy * r
                xi, yi = int(x), int(y)
                if not (0 <= xi < w and 0 <= yi < h):
                    break
                if luma(xi, yi) <= gap:
                    hits.append((x, y, r))
                    break
                r += 0.25
        if len(hits) < 30:
            raise BigButtonError("too few edge points for a face circle")
        median = statistics.median(p[2] for p in hits)
        kept = [(p[0], p[1]) for p in hits if abs(p[2] - median) < 1.2 * scale]
        cx, cy, radius = kasa(kept)
        r0 = radius * 0.8
    return cx / scale, cy / scale, radius / scale, len(kept)


# --- the grain of the pack's upscale ------------------------------------------------------------------------------------------------

def calm_face(frame: Image, face: tuple[float, float, float], sign=None) -> Image:
    """The dome's frame without the fine grain of the pack's upscale (the dot grid, the thin scratches, a thin ring: the original's olive is smooth; the wide button's dome did the same, #3365): a median, then a Gaussian that takes the face's pixels
    only (the dark rim is never mixed in), fading out between the radii of SMOOTH_FACE; `sign` (a pixel test) keeps the sign's cells, its colour and the bevel lines round it SIGN_KEEP units wide as the frame has them. `face` is the dome's face circle in
    this frame's own geometry (units)."""
    scale = PACK_PX
    cx, cy = face[0] * scale, face[1] * scale
    k = face[2] / OLIVE_FACE
    full, edge = SMOOTH_FACE[0] * k * scale, SMOOTH_FACE[1] * k * scale
    median, sigma = round(SMOOTH_MEDIAN * scale), SMOOTH_SIGMA * scale
    reach = round(3 * sigma)
    weights = [(i, math.exp(-i * i / (2 * sigma * sigma))) for i in range(-reach, reach + 1)] if reach else [(0, 1.0)]
    window = [(dx, dy) for dy in range(-median, median + 1) for dx in range(-median, median + 1) if dx * dx + dy * dy <= median * median + median]
    w, h = frame.w, frame.h
    distance = {(x, y): math.hypot(x + 0.5 - cx, y + 0.5 - cy) for y in range(h) for x in range(w)}
    face_px = [point for point, d in distance.items() if d < edge]
    keep: dict[tuple[int, int], float] = {}
    if sign is not None:
        marks = [(x, y) for y in range(h) for x in range(w) if frame.data[(y * w + x) * 4 + 3] and sign(*frame.data[(y * w + x) * 4:(y * w + x) * 4 + 3])]
        grow = round(SIGN_KEEP * scale)
        near = set(marks)
        for _ in range(grow):
            near |= {(x + dx, y + dy) for x, y in near for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))}
        for point in near:
            keep[point] = 1.0
        soft = round(0.5 * scale)
        for _ in range(soft):   # a short feather outwards so the smoothing does not stop on a line
            ring = {(x + dx, y + dy) for x, y in list(keep) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))} - set(keep)
            for point in ring:
                keep[point] = 0.0
        feather = {}
        for (x, y), v in keep.items():
            total = n = 0
            for dy in range(-soft, soft + 1):
                for dx in range(-soft, soft + 1):
                    total += keep.get((x + dx, y + dy), 0.0)
                    n += 1
            feather[x, y] = total / n
        keep = feather
    out = Image(w, h, bytearray(frame.data))
    for channel in range(3):
        value = {(x, y): frame.data[(y * w + x) * 4 + channel] for x, y in face_px}
        flat = {}
        for x, y in face_px:
            around = sorted(value[x + dx, y + dy] for dx, dy in window if (x + dx, y + dy) in value)
            flat[x, y] = around[len(around) // 2]
        rows: dict[tuple[int, int], tuple[float, float]] = {}
        for x, y in distance:
            around = [(wt, flat[x + i, y]) for i, wt in weights if (x + i, y) in flat]
            if around:
                rows[x, y] = sum(wt * v for wt, v in around), sum(wt for wt, _ in around)
        for x, y in face_px:
            around = [(wt, rows[x, y + i]) for i, wt in weights if (x, y + i) in rows]
            mean = sum(wt * total for wt, (total, _) in around) / sum(wt * weight for wt, (_, weight) in around)
            t = min(1.0, (edge - distance[x, y]) / (edge - full))
            t = t * t * (3.0 - 2.0 * t) * (1.0 - keep.get((x, y), 0.0))
            o = (y * w + x) * 4 + channel
            out.data[o] = clamp8(out.data[o] + (mean - out.data[o]) * t)
    # the rim: its dots are single pixels, so a median of radius RIM_MEDIAN takes them off and keeps the highlight (several pixels wide) and the dark gap
    ring = round(RIM_MEDIAN * scale)
    small = [(dx, dy) for dy in range(-ring, ring + 1) for dx in range(-ring, ring + 1) if dx * dx + dy * dy <= ring * ring + ring]
    inner, outer = edge, face[2] * scale - 0.3 * scale
    base = Image(w, h, bytearray(out.data))
    for y in range(h):
        for x in range(w):
            d = distance[x, y]
            if not inner - 1 <= d <= outer or keep.get((x, y), 0.0) > 0.0:
                continue
            for channel in range(3):
                around = sorted(base.data[((y + dy) * w + x + dx) * 4 + channel] for dx, dy in small if 0 <= x + dx < w and 0 <= y + dy < h)
                out.data[(y * w + x) * 4 + channel] = around[len(around) // 2]
    return out


def calm_rim(frame: Image, face: tuple[float, float, float], band: tuple[float, float, float, float]) -> Image:
    """The dome's rim made even along the arc: on a polar grid round `face` (units of this frame) a Gaussian along the arc takes off dots, then a radial median takes off a thin line that follows the arc. Whole between the
    middle radii of `band`, fading to nothing at its outer ones and in the highlight (RIM_LIGHT); the alpha and every pixel outside the band stay."""
    k = face[2] / OLIVE_FACE * PACK_PX                      # px per unit of the dome
    cx, cy = face[0] * PACK_PX, face[1] * PACK_PX
    start, whole, last, end = band
    margin = RIM_LINE + 3 * RIM_RADIAL_SIGMA
    r0 = start - margin - RIM_STEP
    rows = math.ceil((end + margin + RIM_STEP - r0) / RIM_STEP) + 1
    mean = (start + end) / 2
    columns = round(2 * math.pi * mean / RIM_STEP)
    turns = [(math.cos(2 * math.pi * j / columns), math.sin(2 * math.pi * j / columns)) for j in range(columns)]

    def bell(sigma: float) -> list[tuple[int, float]]:
        reach = math.ceil(3 * sigma / RIM_STEP)
        weights = [(i, math.exp(-(i * RIM_STEP / sigma) ** 2 / 2)) for i in range(-reach, reach + 1)]
        total = sum(w for _, w in weights)
        return [(i, w / total) for i, w in weights]

    def at_px(x: float, y: float, channel: int) -> float:
        x, y = min(max(x - 0.5, 0.0), frame.w - 1.001), min(max(y - 0.5, 0.0), frame.h - 1.001)
        i, j = int(x), int(y)
        fx, fy, o = x - i, y - j, (j * frame.w + i) * 4 + channel
        d, w = frame.data, frame.w * 4
        return (d[o] * (1 - fx) + d[o + 4] * fx) * (1 - fy) + (d[o + w] * (1 - fx) + d[o + w + 4] * fx) * fy

    along, across, half = bell(RIM_ARC_SIGMA), bell(RIM_RADIAL_SIGMA), round(RIM_LINE / RIM_STEP)
    grids = []
    for channel in range(3):
        arcs = []
        for i in range(rows):
            r = (r0 + i * RIM_STEP) * k
            line = [at_px(cx + r * c, cy + r * s, channel) for c, s in turns]
            arcs.append([sum(w * line[(j + n) % columns] for n, w in along) for j in range(columns)])
        flat = []
        for i in range(rows):
            near = arcs[max(0, i - half):i + half + 1]
            flat.append([sorted(row[j] for row in near)[len(near) // 2] for j in range(columns)])
        grids.append([[sum(w * flat[min(max(i + n, 0), rows - 1)][j] for n, w in across) for j in range(columns)] for i in range(rows)])
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for y in range(frame.h):
        for x in range(frame.w):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            d = math.hypot(dx, dy) / k
            if not start < d < end:
                continue
            t = min((d - start) / (whole - start), (end - d) / (end - last), 1.0)
            t = t * t * (3.0 - 2.0 * t)
            u, v = (d - r0) / RIM_STEP, (math.atan2(dy, dx) / (2 * math.pi) % 1.0) * columns
            i, j = int(u), int(v)
            fu, fv, n, j = u - i, v - j, (j + 1) % columns, j % columns
            even = [(g[i][j] * (1 - fv) + g[i][n] * fv) * (1 - fu) + (g[i + 1][j] * (1 - fv) + g[i + 1][n] * fv) * fu for g in grids]
            light = even[0] * 0.3 + even[1] * 0.59 + even[2] * 0.11
            t *= min(1.0, max(0.0, (RIM_LIGHT[1] - light) / (RIM_LIGHT[1] - RIM_LIGHT[0])))
            for channel in range(3):
                o = (y * frame.w + x) * 4 + channel
                out.data[o] = clamp8(frame.data[o] + (even[channel] - frame.data[o]) * t)
    return out


# --- resampling ---------------------------------------------------------------------------------------------------------------------

def _cubic(t: float) -> float:
    """Catmull-Rom weight."""
    t = abs(t)
    if t < 1.0:
        return 1.5 * t ** 3 - 2.5 * t ** 2 + 1.0
    if t < 2.0:
        return -0.5 * t ** 3 + 2.5 * t ** 2 - 4.0 * t + 2.0
    return 0.0


def sample(frame: Image, x: float, y: float) -> tuple[float, float, float]:
    """The colour of the frame at the pixel position (x, y) (pixel centres at +0.5), Catmull-Rom, edges clamped."""
    x0, y0 = math.floor(x - 0.5), math.floor(y - 0.5)
    fx, fy = x - 0.5 - x0, y - 0.5 - y0
    wx = [_cubic(fx + 1), _cubic(fx), _cubic(1 - fx), _cubic(2 - fx)]
    wy = [_cubic(fy + 1), _cubic(fy), _cubic(1 - fy), _cubic(2 - fy)]
    acc = [0.0, 0.0, 0.0]
    for j in range(4):
        py = min(max(y0 - 1 + j, 0), frame.h - 1)
        for i in range(4):
            px = min(max(x0 - 1 + i, 0), frame.w - 1)
            w = wx[i] * wy[j]
            k = (py * frame.w + px) * 4
            acc[0] += w * frame.data[k]
            acc[1] += w * frame.data[k + 1]
            acc[2] += w * frame.data[k + 2]
    return acc[0], acc[1], acc[2]


def clamp8(v: float) -> int:
    return 0 if v < 0 else 255 if v > 255 else int(round(v))


def gap_light(b: Button, distance: float) -> float:
    """The share of its own light a pixel keeps at this distance (units) from the dome's centre: whole on the dome, none in the black gap, a smooth step between."""
    near, far = b.gap  # type: ignore[misc]
    t = max(0.0, min(1.0, (far - distance) / (far - near)))
    return t * t * (3.0 - 2.0 * t)


def round_part(frame: Image, b: Button, master: tuple[int, int], pack_face: tuple[float, float, float] | None) -> Image:
    """A pack frame as a round kit part: the frame at the master's scale (put onto the original's face circle when `pack_face` says where its own face is), the colour beyond the cut carried outwards, the analytic round alpha."""
    circle = b.circle
    assert circle is not None
    aw, ah = circle.width, circle.height
    mw, mh = master
    ux, uy = aw / mw, ah / mh      # units per master px
    out = Image(mw, mh, bytearray(mw * mh * 4))
    clamp_r = circle.cut - 1.5 * max(ux, uy)
    for j in range(mh):
        for i in range(mw):
            u, v = (i + 0.5) * ux, (j + 0.5) * uy
            light = 1.0 if b.gap is None else gap_light(b, math.hypot(u - b.face[0], v - b.face[1]))  # type: ignore[index]
            d = math.hypot(u - circle.cx, v - circle.cy)
            if d > clamp_r:           # outside the cut: the colour at the edge, so no old background reaches the smoothed alpha
                u, v = circle.cx + (u - circle.cx) * clamp_r / d, circle.cy + (v - circle.cy) * clamp_r / d
            if pack_face is not None:
                k = pack_face[2] / b.face[2]  # type: ignore[index]
                u, v = pack_face[0] + (u - b.face[0]) * k, pack_face[1] + (v - b.face[1]) * k  # type: ignore[index]
            r, g, bl = (c * light for c in sample(frame, u * PACK_PX, v * PACK_PX))
            o = (j * mw + i) * 4
            out.data[o], out.data[o + 1], out.data[o + 2] = clamp8(r), clamp8(g), clamp8(bl)
            out.data[o + 3] = int(round(255 * school_kit.coverage(circle, master, i + 0.5, j + 0.5)))
    return out


def with_shadow(part: Image, circle: Circle, shadow: "school_kit.Shadow") -> Image:
    """The part over its own soft black shadow: the cut's circle moved `offset` units right and down, its edge blurred by `sigma` (the runtime layer's rule)."""
    out = Image(part.w, part.h, bytearray(part.data))
    ux, uy = circle.width / part.w, circle.height / part.h
    for j in range(part.h):
        for i in range(part.w):
            past = math.hypot((i + 0.5) * ux - circle.cx - shadow.offset, (j + 0.5) * uy - circle.cy - shadow.offset) - circle.cut
            shade = shadow.strength / (1.0 + math.exp(max(-60.0, min(60.0, 1.702 * past / shadow.sigma))))
            o = (j * part.w + i) * 4
            own = part.data[o + 3] / 255
            alpha = own + shade * (1.0 - own)
            for c in range(3):
                out.data[o + c] = clamp8(part.data[o + c] * own / alpha) if alpha > 0 else 0
            out.data[o + 3] = clamp8(alpha * 255)
    return out


def alpha_part(frame: Image, master: tuple[int, int]) -> Image:
    """A pack frame as a kit part with the pack's own alpha: premultiplied bilinear to the master (area-weighted), so no old background colour bleeds into the edge."""
    mw, mh = master
    sx, sy = frame.w / mw, frame.h / mh
    out = Image(mw, mh, bytearray(mw * mh * 4))
    for j in range(mh):
        y0, y1 = j * sy, (j + 1) * sy
        for i in range(mw):
            x0, x1 = i * sx, (i + 1) * sx
            acc = [0.0, 0.0, 0.0, 0.0]
            weight = 0.0
            for py in range(int(y0), min(math.ceil(y1), frame.h)):
                wy = min(y1, py + 1) - max(y0, py)
                for px in range(int(x0), min(math.ceil(x1), frame.w)):
                    w = wy * (min(x1, px + 1) - max(x0, px))
                    k = (py * frame.w + px) * 4
                    a = frame.data[k + 3] / 255.0
                    acc[0] += w * a * frame.data[k]
                    acc[1] += w * a * frame.data[k + 1]
                    acc[2] += w * a * frame.data[k + 2]
                    acc[3] += w * a
                    weight += w
            o = (j * mw + i) * 4
            if acc[3] > 0:
                for c in range(3):
                    out.data[o + c] = clamp8(acc[c] / acc[3])
            out.data[o + 3] = clamp8(255 * acc[3] / weight) if weight else 0
    return out


# --- the sign's place ---------------------------------------------------------------------------------------------------------------

def glyph_centre(image: Image, art: tuple[int, int], excess) -> tuple[float, float, float] | None:
    """The centre (units) and the weight of the sign: the mean of the pixel positions weighted by the colour excess over GLYPH_FLOOR, on opaque pixels."""
    sx, sy = art[0] / image.w, art[1] / image.h
    total = x = y = 0.0
    for j in range(image.h):
        for i in range(image.w):
            k = (j * image.w + i) * 4
            if image.data[k + 3] >= 128:
                w = excess(*image.data[k:k + 3]) - GLYPH_FLOOR
                if w > 0:
                    total += w
                    x += w * (i + 0.5) * sx
                    y += w * (j + 0.5) * sy
    return (x / total, y / total, total * sx * sy) if total > 0 else None


def glyph_region(image: Image, excess, grow: int, soft: int = 2) -> dict[tuple[int, int], float]:
    """The sign and what moves with it: the pixels of the sign grown by `grow` px, with a feather of `soft` px (weight 1 inside, falling to 0)."""
    w, h = image.w, image.h
    region = {(i, j) for j in range(h) for i in range(w) if image.data[(j * w + i) * 4 + 3] >= 128 and excess(*image.data[(j * w + i) * 4:(j * w + i) * 4 + 3]) > GLYPH_FLOOR}
    for _ in range(grow):
        region |= {(x + dx, y + dy) for x, y in region for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) if 0 <= x + dx < w and 0 <= y + dy < h}
    weight = {point: 1.0 for point in region}
    edge = set(region)
    for step in range(1, soft + 1):
        edge = {(x + dx, y + dy) for x, y in edge for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) if 0 <= x + dx < w and 0 <= y + dy < h} - set(weight)
        for point in edge:
            weight[point] = 1.0 - step / (soft + 1)
    return weight


def filled(image: Image, region: dict[tuple[int, int], float], passes: int = 80) -> Image:
    """`image` with the region's colour replaced by what the pixels round it say (a diffusion: the unknown pixels take the mean of their four neighbours, the rest stay fixed)."""
    out = Image(image.w, image.h, bytearray(image.data))
    unknown = [point for point, wt in region.items() if wt > 0]
    known = set(unknown)
    start = {}
    for x, y in unknown:
        near = [(x + dx, y + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) if (x + dx, y + dy) not in known and 0 <= x + dx < image.w and 0 <= y + dy < image.h]
        start[x, y] = near
    value = {point: [float(c) for c in out.data[(point[1] * image.w + point[0]) * 4:(point[1] * image.w + point[0]) * 4 + 3]] for point in unknown}
    # seed: the mean of the known ring, then relax
    ring = [out.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 3] for x, y in (q for p in unknown for q in start[p])]
    mean = [sum(c[i] for c in ring) / len(ring) for i in range(3)] if ring else [0.0, 0.0, 0.0]
    for point in unknown:
        value[point] = list(mean)
    for _ in range(passes):
        for x, y in unknown:
            acc, n = [0.0, 0.0, 0.0], 0
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                q = (x + dx, y + dy)
                if q in value:
                    c = value[q]
                elif 0 <= q[0] < image.w and 0 <= q[1] < image.h:
                    k = (q[1] * image.w + q[0]) * 4
                    c = image.data[k:k + 3]
                else:
                    continue
                for i in range(3):
                    acc[i] += c[i]
                n += 1
            if n:
                value[x, y] = [v / n for v in acc]
    for (x, y), c in value.items():
        k = (y * image.w + x) * 4
        wt = region[x, y]
        for i in range(3):
            out.data[k + i] = clamp8(image.data[k + i] * (1 - wt) + c[i] * wt)
    return out


def moved_glyph(dst: Image, src: Image, b: Button, shift: tuple[float, float], art: tuple[int, int]) -> Image:
    """`dst` with its sign taken out (the colour round it carried over the gap) and the sign of `src` (the same image, or another state's) put in, moved by `shift` units as a whole: the sign, its bevel lines and glow keep their shapes, nothing is redrawn."""
    scale = dst.w / art[0]
    kind = "olive" if b.face is not None else "ring"
    grow = round(GLYPH_GROW[kind] * scale)
    cleared = filled(dst, glyph_region(dst, b.excess, grow))
    region = glyph_region(src, b.excess, grow)
    dx, dy = shift[0] * scale, shift[1] * scale
    out = Image(dst.w, dst.h, bytearray(cleared.data))
    # inverse mapping over the moved region's bounding pixels
    xs = [p[0] for p in region]
    ys = [p[1] for p in region]
    for y in range(max(0, min(ys) - 3 + math.floor(dy)), min(dst.h, max(ys) + 4 + math.ceil(dy))):
        for x in range(max(0, min(xs) - 3 + math.floor(dx)), min(dst.w, max(xs) + 4 + math.ceil(dx))):
            sx, sy = x + 0.5 - dx, y + 0.5 - dy
            x0, y0 = math.floor(sx - 0.5), math.floor(sy - 0.5)
            fx, fy = sx - 0.5 - x0, sy - 0.5 - y0
            total, colour = 0.0, [0.0, 0.0, 0.0]
            for (i, j, wgt) in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
                q = (x0 + i, y0 + j)
                if wgt > 0 and 0 <= q[0] < src.w and 0 <= q[1] < src.h:
                    wt = region.get(q, 0.0)
                    k = (q[1] * src.w + q[0]) * 4
                    total += wgt * wt
                    for c in range(3):
                        colour[c] += wgt * wt * src.data[k + c]
            if total > 0:
                k = (y * dst.w + x) * 4
                for c in range(3):
                    # the sign's own pixels over the cleared face, by the weight of the region
                    out.data[k + c] = clamp8(cleared.data[k + c] * (1 - total) + colour[c])
    return out


def place_glyphs(local_root: Path, frames: Path, b: Button, parts: dict[str, Image]) -> None:
    """Put every state's sign where the ORIGINAL's stands (whole-glyph shift, owner remark 2026-12-08 on centring): the pack redrew the sign a little off. NextBut and BackBut: the pressed sign is the hover frame's, moved
    to the original's pressed place (the pack's pressed sign has a doubled bevel edge)."""
    art = art_size(b)
    done: dict[str, Image] = {}
    for state in sorted(b.frames, key=lambda s: s == "pressed" and b.swap):
        ident = ident_of(b, state)
        target = glyph_centre(original_frame(frames, b, b.frames[state]), art, b.excess)
        part = parts[ident]
        source = done[ident_of(b, "hover")] if (b.swap and state == "pressed") else part
        here = glyph_centre(source, art, b.excess)
        if target is None or here is None:
            done[ident] = part
            continue
        shift = (target[0] - here[0], target[1] - here[1])
        if source is part and math.hypot(*shift) < GLYPH_TOLERANCE:
            done[ident] = part
            continue
        moved = moved_glyph(part, source, b, shift, art)
        for _ in range(4):   # read back, move by what is left (a dark sign's weight changes when it is moved)
            here = glyph_centre(moved, art, b.excess)
            left = (target[0] - here[0], target[1] - here[1]) if here else (0.0, 0.0)
            if math.hypot(*left) < GLYPH_TOLERANCE:
                break
            moved = moved_glyph(moved, moved, b, left, art)
        done[ident] = moved
    parts.update(done)


def shift_rim(part: Image, b: Button, shift: tuple[float, float], art: tuple[int, int]) -> Image:
    """`part` with its colour moved by `shift` units (Catmull-Rom) everywhere except the sign and what moves with it (its cells, bevel lines and glow, feathered), which stay where they are; the alpha is the part's own."""
    scale = part.w / art[0]
    grow = round(GLYPH_GROW["olive" if b.face is not None else "ring"] * scale)
    keep = glyph_region(part, b.excess, grow)
    dx, dy = shift[0] * scale, shift[1] * scale
    out = Image(part.w, part.h, bytearray(part.data))
    for y in range(part.h):
        for x in range(part.w):
            k = (y * part.w + x) * 4
            moved = sample(part, x + 0.5 - dx, y + 0.5 - dy)
            w = keep.get((x, y), 0.0)
            for c in range(3):
                out.data[k + c] = clamp8(moved[c] * (1 - w) + part.data[k + c] * w)
    return out


def button_parts(local_root: Path, b: Button, frames: Path | None = None) -> dict[str, Image]:
    local = school_kit.pack_local(local_root)
    master = master_of(b)
    parts: dict[str, Image] = {}
    pack_face = None
    if b.face is not None:   # one shift and scale per button, from its idle frame: a pressed frame's rim is darkened and its gap wider, so its own face does not fit, and the states are one render in the pack
        idle = pack_frame(local, b, "idle")[0]
        cx, cy, r, _ = face_circle(idle, PACK_PX, (b.face[0], b.face[1]))
        pack_face = (cx, cy, r)
        for _ in range(FACE_PASSES if b.fit else 0):   # the part's own face is read back (the same fit as on the original) and the shift corrected by what is left
            probe = round_part(calm_face(idle, pack_face, b.sign), b, master, pack_face)
            fx, fy, fr, _ = face_circle(probe, master[0] / b.circle.width, (b.face[0], b.face[1]))
            k = pack_face[2] / b.face[2]
            pack_face = (pack_face[0] + (fx - b.face[0]) * k, pack_face[1] + (fy - b.face[1]) * k, pack_face[2] * (1 + (fr - b.face[2]) / b.face[2]))
    for state in b.frames:
        frame = pack_frame(local, b, state)[0]
        if b.face is not None:
            frame = calm_face(frame, pack_face, b.sign)
            if b.rim_band is not None:
                frame = calm_rim(frame, pack_face, b.rim_band)
        parts[ident_of(b, state)] = alpha_part(frame, master) if b.circle is None else round_part(frame, b, master, pack_face if b.fit else None)
        if b.shadow is not None:
            parts[ident_of(b, state)] = with_shadow(parts[ident_of(b, state)], b.circle, b.shadow)
    if b.excess is not None:
        frames = frames or local_root / "census" / "frames"
        if all((frames / b.folder / f"f{n}.png").is_file() for n in b.frames.values()):
            place_glyphs(local_root, frames, b, parts)
    for state, dx, dy in b.rim:
        parts[ident_of(b, state)] = shift_rim(parts[ident_of(b, state)], b, (dx, dy), art_size(b))
    parts[f"glyph.{b.name}"] = school_kit.empty_layer(master)
    return {ident: parts[ident] for ident in part_ids(b)}


# --- records and commands -----------------------------------------------------------------------------------------------------------

def record_of(local_root: Path, b: Button, ident: str, image_path: Path, image: Image) -> dict:
    """The provenance record of a part (SWI-GEN-6): no generator, the rule and the hash of the pack frame."""
    state = next((s for s in b.frames if ident_of(b, s) == ident), None)
    sources: dict[str, dict] = {}
    if state is not None:
        path, index_sha = school_kit.pack_path(school_kit.pack_local(local_root), b.name, b.frames[state])
        sources[f"{school_kit.PACK_DIR}/{b.name}-f{b.frames[state]:03d}"] = {"sha256": button_kit.sha256_file(path), "index_sha12": index_sha}
    parameters: dict = {"master": [image.w, image.h], "pack_px_per_unit": PACK_PX}
    if b.circle is not None:
        c = b.circle
        parameters["circle_units"] = {"cx": c.cx, "cy": c.cy, "radius": c.radius, "trim": c.trim, "art_size": [c.width, c.height]}
    if b.shadow is not None:
        parameters["shadow_units"] = {"offset": b.shadow.offset, "sigma": b.shadow.sigma, "strength": b.shadow.strength}
    if b.face is not None:
        parameters["original_face_circle_units"] = list(b.face)
    if state is not None and b.gap is not None:
        parameters["black_gap_units"] = list(b.gap)
    if state is not None and b.rim_band is not None:
        parameters["calm_rim_units"] = {"band": list(b.rim_band), "arc_sigma": RIM_ARC_SIGMA, "line": RIM_LINE, "radial_sigma": RIM_RADIAL_SIGMA, "light": list(RIM_LIGHT)}
    if state is not None and any(entry[0] == state for entry in b.rim):
        parameters["rim_shift_units"] = [[entry[1], entry[2]] for entry in b.rim if entry[0] == state]
    return {"part": ident, "rule": "big_button_kit", "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(), "source": "pack" if state is not None else "none (empty layer)",
            "sources": sources, "empty": not any(image.data[3::4]), "parameters": parameters, "image_sha256": hashlib.sha256(image_path.read_bytes()).hexdigest(), "image_size": [image.w, image.h], "run_by": "agent"}


def selected(args: argparse.Namespace) -> list[Button]:
    only = set(args.only.split(",")) if getattr(args, "only", None) else None
    if only and only - {b.name for b in BUTTONS}:
        raise BigButtonError(f"--only names buttons this slice does not hold: {sorted(only - {b.name for b in BUTTONS})}")
    return [b for b in BUTTONS if not only or b.name in only]


def frames_of(args: argparse.Namespace) -> Path:
    return getattr(args, "frames", None) or args.local_root / "census" / "frames"


def cmd_check(args: argparse.Namespace) -> int:
    for b in selected(args):
        master_of(b)
        for number in sorted(b.frames.values()):
            original_frame(frames_of(args), b, number)
        for state in b.frames:
            pack_frame(school_kit.pack_local(args.local_root), b, state)
    print(f"BIG BUTTON KIT check PASS ({len(selected(args))} arts)")
    return 0


def cmd_measure(args: argparse.Namespace) -> int:
    local = school_kit.pack_local(args.local_root)
    for b in selected(args):
        if b.face is None:
            print(f"{b.name:18s} no face circle (the cut is {'the pack alpha' if b.circle is None else 'a ring circle ' + str(b.circle)})")
            continue
        for state, number in b.frames.items():
            if state == "pressed":
                continue    # the pressed rim is darkened: no face circle (the idle frame's is used for every state)
            o = face_circle(original_frame(frames_of(args), b, number), 1, (b.face[0], b.face[1]))
            p = face_circle(pack_frame(local, b, state)[0], PACK_PX, (b.face[0], b.face[1]))
            print(f"{b.name:14s} {state:8s} original face ({o[0]:.2f}, {o[1]:.2f}) r {o[2]:.2f}   pack ({p[0]:.2f}, {p[1]:.2f}) r {p[2]:.2f}")
    return 0


def cmd_build(args: argparse.Namespace) -> int:
    local_root = args.local_root
    out = args.out or local_root / "masters"
    records = local_root / "provenance" / "rule" if args.out is None else out / "records"
    built = [(b, button_parts(local_root, b, frames_of(args))) for b in selected(args)]
    for _, parts in built:
        for ident, image in parts.items():
            covered = sum(1 for i in range(3, len(image.data), 4) if image.data[i] > 0) / (image.w * image.h)
            print(f"{ident:34s} {image.w} x {image.h}  covered {covered * 100:5.1f} %")
    count = sum(len(parts) for _, parts in built)
    if args.dry_run:
        print(f"BIG BUTTON KIT build DRY-RUN PASS ({count} parts); nothing written")
        return 0
    out.mkdir(parents=True, exist_ok=True)
    records.mkdir(parents=True, exist_ok=True)
    for b, parts in built:
        for ident, image in parts.items():
            path = out / f"{ident}.png"
            pngio.write(path, image)
            (records / f"{ident}.json").write_text(json.dumps(record_of(local_root, b, ident, path, image), indent=2) + "\n", encoding="utf-8")
    print(f"BIG BUTTON KIT build PASS ({count} parts written to {out})")
    return 0


# --- the sheet --------------------------------------------------------------------------------------------------------------------

def over_ground(part: Image, ground: tuple[int, int, int]) -> Image:
    out = Image(part.w, part.h, bytearray(part.w * part.h * 4))
    for k in range(0, len(part.data), 4):
        a = part.data[k + 3] / 255.0
        for c in range(3):
            out.data[k + c] = clamp8(part.data[k + c] * a + ground[c] * (1 - a))
        out.data[k + 3] = 255
    return out


def cmd_sheet(args: argparse.Namespace) -> int:
    """Per button three rows: the original (nearest cells) | the old pack frame as it is | after (the kit parts), a column per state, all over one ground."""
    local_root, frames = args.local_root, frames_of(args)
    local = school_kit.pack_local(local_root)
    if shutil.which("magick") is None:
        raise BigButtonError("ImageMagick `magick` is not installed")
    masters = args.masters or local_root / "masters"
    work = Path(tempfile.mkdtemp(prefix="big-button-sheet-"))
    ground = (70, 52, 36)
    try:
        blocks = []
        for b in selected(args):
            master = master_of(b)
            cell = (master[0] * args.zoom, master[1] * args.zoom)
            lines = []
            for number, label in enumerate(("original", "old pack frame", "after")):
                cells = []
                for state in b.frames:
                    if label == "original":
                        image = school_kit.upscaled(original_frame(frames, b, b.frames[state]), master)
                    elif label == "old pack frame":
                        image = school_kit.resampled(pack_frame(local, b, state)[0], *master)
                    else:
                        image = pngio.read(masters / f"{ident_of(b, state)}.png")
                    path = work / f"{b.name}-{number}-{state}.png"
                    pngio.write(path, over_ground(image, ground))
                    subprocess.run(["magick", str(path), "-filter", "point" if label == "original" else "Lanczos", "-resize", f"{cell[0]}x{cell[1]}!", "-background", "#202020", "-font", LABEL_FONT, "-fill", "white",
                                    "-undercolor", "#000000aa", "-pointsize", "22", "-gravity", "northwest", "-annotate", "+4+2", f"{b.name} {state}: {label}", str(path)], check=True)
                    cells.append(path)
                line = work / f"{b.name}-{number}.png"
                subprocess.run(["magick", *cells, "+append", str(line)], check=True)
                lines.append(line)
            block = work / f"{b.name}.png"
            subprocess.run(["magick", *lines, "-background", "#202020", "-append", "-bordercolor", "#505050", "-border", "3", str(block)], check=True)
            blocks.append(block)
        subprocess.run(["magick", *blocks, "-background", "#202020", "-append", str(args.out)], check=True)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    print(f"BIG BUTTON KIT sheet PASS: {args.out}")
    return 0


def self_test() -> int:
    code = subprocess.run([sys.executable, "-B", "-m", "unittest", "tools.steamwoven_ui.test_big_button_kit"], cwd=HERE.parents[1]).returncode
    print("BIG BUTTON KIT self-test " + ("PASS" if code == 0 else "FAIL"))
    return 0 if code == 0 else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "check", "measure", "sheet"):
        s = sub.add_parser(name)
        s.add_argument("--local-root", type=Path, default=None)
        s.add_argument("--only")
        s.add_argument("--frames", type=Path)
        if name == "build":
            s.add_argument("--dry-run", action="store_true")
            s.add_argument("--out", type=Path)
        if name == "sheet":
            s.add_argument("--out", type=Path, required=True)
            s.add_argument("--zoom", type=int, default=2)
            s.add_argument("--masters", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    try:
        if args.command == "self-test":
            return self_test()
        args.local_root = args.local_root or prompt_library.default_local_root()
        return {"build": cmd_build, "check": cmd_check, "measure": cmd_measure, "sheet": cmd_sheet}[args.command](args)
    except (BigButtonError, school_kit.SchoolError, button_kit.ButtonError, pngio.PngError, OSError, ValueError, subprocess.CalledProcessError) as error:
        print(f"BIG BUTTON KIT FAIL: {error}")
        return 2


if __name__ == "__main__":
    sys.exit(main())
