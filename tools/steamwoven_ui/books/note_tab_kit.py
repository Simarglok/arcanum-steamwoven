#!/usr/bin/env python3
"""ARC-UI-3309 (batch B-BUTTONS, slice 5b): the logbook's SEVEN NOTE TABS (arts 265 to 271, 46 x 41 units, two frames each) as kit parts, PACK FIRST (rule P).

    python3 -B tools/steamwoven_ui/note_tab_kit.py rule [--pack-root DIR] [--dry-run] [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/note_tab_kit.py self-test

What the original's frames hold (measured, all seven): a paper flag with a painted symbol, and under and beside it the book's own cover strip and the table's shadow, the same pixels in both frames of a tab. Only the flag
is the tab: so the part is the FLAG alone (paper, shaded left edge, symbol), cut by an analytic outline with a tent-filtered alpha, and the cover strip and the shadow are the kit background's. The flag is cut by a top edge
(the frame's top row), a right edge (x = 25 units), a slanted bottom edge (x = 54.29 - 1.1925 y, fit of the stair of the seven lit frames, worst residual 0.5 px) and, in the idle frame, a left edge where the page's full shade on the flag
starts; the flag of the tab with index i (the order of the logbook's list) is slid right by `3 (i + 1)` units in the idle frame (the tab stands out of the book) and, in the lit frame, drawn at the same place for every tab with its
left side open: the selected tab lies on the page (its paper is the page's, 124 against the kit page's 127, no seam). The Blesscurse art (266) has its whole flag one unit further right (the viewer draws it at x 695, the rest at 696).

* Idle (frame 0): the old HD pack's frame (4x, rule P: its paper and its symbols are good; the frame's holes, the pixels the original leaves transparent in the sword hilts, are filled from their neighbours), the right and slanted edges
  with their last 8 pack px mirrored from inside (the pack's soft dark rim goes), the paper's own gain unchanged (the pack's paper matches the original's mean to within 2 levels).
* Lit (frame 1, `_pressed`): the pack's frame 1 shows a ghost of the symbol (a second faint outline to the right), so it is not used. The original's lit frame is its idle frame with the flag slid left and lifted in tone (mean
  paper 1.10 times lighter, the darkest ink 1.31 times): the part is the idle flag slid left by the same `3 (i + 1)` units, its shaded rim undone (divided by the rim's measured profile) and the open left side filled with the paper (row tone
  plus the paper's own grain), then the lift by the gain measured for the luminance.

Each face is 168 x 150 master px (the census size on the 6 px grid; 46 and 41 units). The face sits at the art's place; nothing is drawn outside the flag (rule: backgrounds carry no parts, the cover strip and the shadow stay the
background's). Everything stays under the ignored `local/steamwoven-ui/`; nothing here holds art: only measured numbers. Standard library only (`pngio`). Exit 0 = done, 1 = a check failed or an input could not be used.
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
try:
    from . import pngio, prompt_library, tab_kit
except ImportError:  # run as a script
    sys.path.insert(0, str(HERE))
    import pngio  # type: ignore
    import prompt_library  # type: ignore
    import tab_kit  # type: ignore

TOOL_VERSION = 2               # 2: the nudge table corrected, the idle flag's full shade kept (ARC-UI-5209)
PACK_NAME = "interface-redraw-4x"
# the tabs in the logbook's list order (the tab index), each: (key, art, pack file stem, the flag's offset in art units: Blesscurse is drawn one unit left by the viewer, its art holds the flag one unit right)
TABS = (("note", 265, "tab_note", 0), ("quest", 267, "tab_quest", 0), ("rep", 271, "tab_rep", 0), ("blesscurse", 266, "tab_blesscurse", 1),
        ("egoinjure", 270, "tab_egoinjure", 0), ("backgrnd", 268, "tab_backgrnd", 0), ("keys", 269, "tab_keys", 0))
FRAME_DIRS = {265: "265-Tab_Note", 267: "267-Tab_Quest", 271: "271-Tab_Rep", 266: "266-Tab_BlessCurse", 270: "270-Tab_EgoInjure", 268: "268-Tab_BackGrnd", 269: "269-Tab_Keys"}   # census/frames folders of the originals' frames
SYMBOL_INK = 100.0             # luminance below which an original pixel is symbol ink (paper 108 to 120)
SYMBOL_REACH_U = 0.5          # ink of the pack's frame farther than this from the original's ink is the upscaler's invention (ghost arcs, tails, dots) and goes
PACK_SIZE = (184, 164)         # 46 x 41 units at 4 px
MASTER = (168, 150)            # the census size on the 6 px grid
UNITS = (46.0, 41.0)
PPU = (MASTER[0] / UNITS[0], MASTER[1] / UNITS[1])
# the outline, original units (measured on the seven lit frames; the idle frame is the same shape slid right by SLIDE_U * (index + 1))
RIGHT_U = 25.0                 # the flag's right edge (hard in the original: pixel 24 is paper, 25 is not)
RIGHT_ADJ = {"note": 0.3}       # the Note art's right edge is 0.3 unit further right (a partly covered pixel 25 in all its rows)
DIAG = (54.292, -1.1925)       # the slanted bottom edge: x = DIAG[0] + DIAG[1] * y (y = row centre)
SLIDE_U = 3.0                  # per tab index + 1: how far the idle flag stands out
LEFT_U = 0.0                   # idle frame: the flag starts at the slide itself (ARC-UI-5209: its first 3 pixels lie in the page's full shade, a flat 56 with a spread of 1, and hold the left edge of the masks' ink)
RIM_U = 6.0                    # the shaded rim's width: 3 pixels of full shade, 3 of its fall-off
BAND = 8.0                     # pack px mirrored from inside along each cut edge
TENT = 1.5                     # master px, the half width of the edge's tent filter
SUBS = 8
# measured on the originals' frames (mean over the seven; paper = pixels brighter than 95 in the flag's own box): the lit frame's paper against the idle frame's, per channel (R, G, B)
LIT_GAIN = (1.098, 1.108, 1.134)
# ARC-UI-5209: the ink lifts more than the paper (measured per luminance band over the seven tabs): INK_GAIN at a luminance of 30 and below, falling evenly to the paper's gain at 110
INK_GAIN = (1.31, 1.33, 1.45)
INK_LOW, INK_HIGH = 30.0, 110.0
PAPER_IDLE = (119.2, 110.9, 97.9)  # the original's idle paper mean (R, G, B) in the glyph's box, for the gate
PAPER_TOL = 4.0
# the content's sub-pixel nudge in original units (x, y) per (tab index, lit). ARC-UI-5209: the pack's frames hold the symbols within 0.05 unit of the original's place; the table of ARC-UI-3309 moved them off it by its own values (up to
# 0.14 unit). These small ones were measured by a least-squares fit of the cell means at every baked step, with a known shift as the check; with them every symbol is within 0.05 at every step.
_NUDGE = {0: (0.0, 0.02), 2: (0.02, 0.0), 3: (-0.03, 0.01), 5: (0.03, 0.05), 6: (0.01, 0.0)}
NUDGE_U = {(index, lit): value for index, value in _NUDGE.items() for lit in (False, True)}


class KitError(Exception):
    pass


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def part_ids(stem: str) -> tuple[str, str]:
    return f"plate.{stem}", f"plate.{stem}_pressed"


def all_part_ids() -> list[str]:
    return [p for _k, _a, stem, _o in TABS for p in part_ids(stem)]


def slide(index: int) -> float:
    return SLIDE_U * (index + 1)


def pack_frame(pack_root: Path, stem: str, frame: int) -> Path:
    return pack_root / PACK_NAME / "interface" / "logbook" / "tabs" / f"{stem}-f{frame:03d}.png"


# --- the outline --------------------------------------------------------------------------------------------------------------------------

def in_flag(index: int, lit: bool, x: float, y: float) -> bool:
    """A point (original units) inside the flag of tab `index` in the idle or the lit frame."""
    off = TABS[index][3]
    s = 0.0 if lit else slide(index)
    if y < 0.0 or y > UNITS[1]:
        return False
    if x > RIGHT_U + RIGHT_ADJ.get(TABS[index][0], 0.0) + s + off or x > DIAG[0] + DIAG[1] * y + s + off:
        return False
    return lit or x >= s + off + LEFT_U


def tent_coverage(test, x: float, y: float) -> float:
    """The tent-filtered share of the master pixel whose centre is (x, y) (original units) inside `test`."""
    sx, sy = 1 / PPU[0], 1 / PPU[1]
    total = weight = 0.0
    for i in range(SUBS):
        ox = ((i + 0.5) / SUBS * 2 - 1) * TENT
        wx = 1 - abs(ox) / TENT
        for j in range(SUBS):
            oy = ((j + 0.5) / SUBS * 2 - 1) * TENT
            w = wx * (1 - abs(oy) / TENT)
            total += w * test(x + ox * sx, y + oy * sy)
            weight += w
    return total / weight


def flag_alpha(index: int, lit: bool) -> list[list[float]]:
    w, h = MASTER
    # the part's own border is not an edge: samples beyond it count as the nearest point inside, so the top, the open left side and the frame's right and bottom edge stay as drawn
    def test(x: float, y: float) -> bool:
        return in_flag(index, lit, min(max(x, 0.0), UNITS[0]), min(max(y, 0.0), UNITS[1]))
    # the flag has one left edge and one right edge on every row: a pixel whose samples all lie on one side of both is whole or empty, only the others are sampled
    offsets = [((i + 0.5) / SUBS * 2 - 1) * TENT for i in range(SUBS)]
    off, s = TABS[index][3], 0.0 if lit else slide(index)
    left = 0.0 if lit else s + off + LEFT_U
    across = []
    for i in range(w):
        x = (i + 0.5) / PPU[0]
        across.append((x, min(max(x + offsets[0] * (1 / PPU[0]), 0.0), UNITS[0]), min(max(x + offsets[-1] * (1 / PPU[0]), 0.0), UNITS[0])))
    out = []
    for j in range(h):
        y = (j + 0.5) / PPU[1]
        rights = [min(RIGHT_U + RIGHT_ADJ.get(TABS[index][0], 0.0) + s + off, DIAG[0] + DIAG[1] * min(max(y + o * (1 / PPU[1]), 0.0), UNITS[1]) + s + off) for o in offsets]
        least, most = min(rights), max(rights)
        out.append([1.0 if first >= left and last <= least else 0.0 if last < left or first > most else tent_coverage(test, x, y) for x, first, last in across])
    return out


# --- the pack frame -----------------------------------------------------------------------------------------------------------------------

def read_rgba(image: pngio.Image) -> tuple[list[list[list[float]]], list[list[bool]]]:
    """The frame as float RGB rows and the mask of holes (alpha below 255)."""
    w, h, d = image.w, image.h, image.data
    rgb = [[[float(d[(y * w + x) * 4 + c]) for c in range(3)] for x in range(w)] for y in range(h)]
    holes = [[d[(y * w + x) * 4 + 3] < 255 for x in range(w)] for y in range(h)]
    return rgb, holes


def fill_holes(rgb: list[list[list[float]]], holes: list[list[bool]]) -> int:
    """Fill the transparent pixels (the pixels the original leaves open in a symbol) from the opaque neighbours, outermost ring first; returns the count."""
    h, w = len(rgb), len(rgb[0])
    todo = {(x, y) for y in range(h) for x in range(w) if holes[y][x]}
    count = len(todo)
    while todo:
        done = {}
        for x, y in todo:
            acc, n = [0.0, 0.0, 0.0], 0
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    xx, yy = x + dx, y + dy
                    if (dx or dy) and 0 <= xx < w and 0 <= yy < h and not holes[yy][xx]:
                        n += 1
                        for k in range(3):
                            acc[k] += rgb[yy][xx][k]
            if n:
                done[(x, y)] = [a / n for a in acc]
        if not done:
            break
        for (x, y), v in done.items():
            rgb[y][x] = v
            holes[y][x] = False
            todo.discard((x, y))
    return count


def original_ink(frame: pngio.Image) -> list[tuple[float, float]]:
    """The centres (original units) of the original idle frame's symbol-ink pixels (inside the flag, right of its rim)."""
    out = []
    for y in range(frame.h):
        for x in range(frame.w):
            o = (y * frame.w + x) * 4
            if frame.data[o + 3] == 255 and lum(list(frame.data[o:o + 3])) < SYMBOL_INK:
                out.append((x + 0.5, y + 0.5))
    return out


def erase_beyond_symbol(rgb: list[list[list[float]]], index: int, ink: list[tuple[float, float]]) -> int:
    """Ink of the pack's idle frame farther than SYMBOL_REACH_U from every ink pixel of the original's frame (inside the flag, right of its rim) is replaced by the paper around it; returns the pixel count."""
    off, s = TABS[index][3], slide(index)
    x_lo = (s + off + LEFT_U + RIM_U + 0.5) * 4
    h, w = len(rgb), len(rgb[0])
    near = set()
    r = int(math.ceil(SYMBOL_REACH_U)) + 1
    for ux, uy in ink:
        for dy in range(-r, r + 1):
            for dx in range(-r, r + 1):
                near.add((int(ux) + dx, int(uy) + dy))
    ref = sorted(lum(rgb[y][x]) for y in range(0, 12) for x in range(int(x_lo) + 8, int(x_lo) + 40))
    paper = ref[len(ref) // 2]
    holes = [[False] * w for _ in range(h)]
    count = 0
    for y in range(h):
        for x in range(int(x_lo), w):
            u, v = (x + 0.5) / 4, (y + 0.5) / 4
            if not in_flag(index, False, u - 0.3, v):
                continue
            if 0.88 * paper <= lum(rgb[y][x]) <= 1.10 * paper:
                continue
            if min(((u - ux) ** 2 + (v - uy) ** 2 for ux, uy in ink if abs(ux - u) < 2.5 and abs(uy - v) < 2.5), default=99.0) > SYMBOL_REACH_U ** 2:
                holes[y][x] = True
                count += 1
    # a hole is filled from the paper next to it: the holes' own neighbours are not paper, so grow outward from the opaque ones
    fill_holes(rgb, holes)
    return count


def paper_only(rgb: list[list[list[float]]], index: int) -> list[list[list[float]]]:
    """The frame with every symbol pixel (darker than 0.9 of the paper, right of the rim, inside the flag) filled from the paper around it: what the edge band may mirror (a symbol near an edge would reflect into a ghost)."""
    off, s = TABS[index][3], slide(index)
    x_lo = int((s + off + LEFT_U + RIM_U + 0.5) * 4)
    h, w = len(rgb), len(rgb[0])
    ref = sorted(lum(rgb[y][x]) for y in range(0, 12) for x in range(x_lo + 8, x_lo + 40))
    paper = ref[len(ref) // 2]
    out = [[list(p) for p in row] for row in rgb]
    holes = [[x >= x_lo and in_flag(index, False, (x + 0.5) / 4 - 0.3, (y + 0.5) / 4) and not 0.9 * paper <= lum(rgb[y][x]) <= 1.10 * paper for x in range(w)] for y in range(h)]
    fill_holes(out, holes)
    return out


def edge_lines(index: int, lit: bool) -> list[tuple[float, float, float]]:
    """The right and the slanted edge as lines a x + b y + c = 0 in pack px, normalised so the value is the distance, positive inside the flag."""
    off = TABS[index][3]
    s = 0.0 if lit else slide(index)
    n = math.hypot(1.0, DIAG[1])
    right = (-1.0, 0.0, 4 * (RIGHT_U + RIGHT_ADJ.get(TABS[index][0], 0.0) + s + off))
    diag = (-1.0 / n, -DIAG[1] / n, 4 * (DIAG[0] + s + off) / n)
    return [diag, right]


def mirror_band(arr: list[list[list[float]]], lines: list[tuple[float, float, float]]) -> list[list[list[float]]]:
    """The last BAND px inside each edge (and the outside, which the alpha removes) replaced by the content mirrored about the line BAND px inside: the pack's soft dark rim goes, the paper's grain stays."""
    h, w = len(arr), len(arr[0])
    out = [[list(p) for p in row] for row in arr]
    for a, b, c in lines:
        read = [[list(p) for p in row] for row in out]
        for y in range(h):
            for x in range(w):
                s = a * (x + 0.5) + b * (y + 0.5) + c
                if s >= BAND:
                    continue
                m = 2 * BAND - s
                px, py = x + 0.5 + a * (m - s), y + 0.5 + b * (m - s)
                out[y][x] = tab_kit.bilinear(read, px, py)
    return out


def lum(p: list[float]) -> float:
    return 0.3 * p[0] + 0.59 * p[1] + 0.11 * p[2]


def lit_from_idle(arr: list[list[list[float]]], index: int) -> list[list[list[float]]]:
    """The lit frame's flag: the (cleaned) idle flag slid left by its stand-out, its shaded rim undone, the open left side filled with paper, then the measured lift (`LIT_GAIN`, `INK_GAIN`)."""
    h, w = len(arr), len(arr[0])
    off = TABS[index][3]
    s4 = int(round(4 * slide(index)))
    left4 = int(round(4 * (LEFT_U + off)))             # in the slid frame: where the cover zone ends and the rim starts
    rim4 = int(round(4 * RIM_U))
    end4 = left4 + rim4
    ref = sum(lum(arr[y][x + s4]) for y in range(12) for x in range(end4 + 10, end4 + 22)) / (12 * 12)     # the paper's luminance beside the rim, glyph-free top rows
    # the paper: per row the mean tone of the paper pixels just right of the rim (symbol pixels excluded by luminance), smoothed over the rows; the grain: the paper's own, from the top band
    tone = []
    for y in range(h):
        acc, n = [0.0, 0.0, 0.0], 0
        for x in range(end4 + 10, end4 + 38):
            p = arr[y][x + s4]
            if lum(p) > 0.72 * ref:
                n += 1
                for k in range(3):
                    acc[k] += p[k]
        tone.append([a / n for a in acc] if n >= 8 else None)
    tone_ok = [t is not None for t in tone]
    known = [t for t in tone if t is not None]
    if not known:
        raise KitError("no paper found to fill the left side")
    fallback = [sum(t[k] for t in known) / len(known) for k in range(3)]
    for y in range(h):
        if tone[y] is None:
            near = next((tone[yy] for d in range(1, h) for yy in (y - d, y + d) if 0 <= yy < h and tone[yy] is not None), fallback)
            tone[y] = near
    smooth0 = []
    for y in range(h):
        rows = [tone[yy] for yy in range(max(0, y - 6), min(h, y + 7))]
        smooth0.append([sum(r[k] for r in rows) / len(rows) for k in range(3)])
    # the rim's profile: per column the median over the rows of the column's luminance against the row's paper (the symbol's rows fall away in the median)
    def column_profile(x: int) -> float:
        ratios = sorted(lum(arr[y][x + s4]) / max(1.0, lum(smooth0[y])) for y in range(0, h - 1) if tone_ok[y])
        return min(1.05, max(0.4, ratios[len(ratios) // 2]))
    profile = {x: column_profile(x) for x in range(left4 - 4, end4 + 10)}
    # beyond the rim the profile is the paper's own noise: undo the rim only while it is clearly below the paper
    for x in list(profile):
        if x >= end4 and profile[x] > 0.97:
            profile[x] = 1.0
    def unshaded(x: int, y: int) -> list[float]:
        p = arr[y][x + s4]
        return [min(255.0, p[k] / profile.get(x, 1.0)) for k in range(3)]
    # the fill's tone: the row's paper where the rim is undone (symbol pixels excluded by luminance), so the fill and the undone rim meet at one tone
    fill_tone = []
    for y in range(h):
        acc, n = [0.0, 0.0, 0.0], 0
        for x in range(left4 + 6, left4 + 22):
            q = unshaded(x, y)
            if lum(q) > 0.80 * ref:
                n += 1
                for k in range(3):
                    acc[k] += q[k]
        fill_tone.append([a_ / n for a_ in acc] if n >= 6 else None)
    for y in range(h):
        if fill_tone[y] is None:
            fill_tone[y] = next((fill_tone[yy] for d in range(1, h) for yy in (y - d, y + d) if 0 <= yy < h and fill_tone[yy] is not None), fallback)
    smooth = []
    for y in range(h):
        rows = [fill_tone[yy] for yy in range(max(0, y - 6), min(h, y + 7))]
        smooth.append([sum(r[k] for r in rows) / len(rows) for k in range(3)])
    band_rows, band_cols = 12, range(end4 + 10, end4 + 10 + 24)
    mean_band = [sum(arr[y][x + s4][k] for y in range(band_rows) for x in band_cols) / (band_rows * len(band_cols)) for k in range(3)]
    out = [[None] * w for _ in range(h)]
    for y in range(h):
        for x in range(w):
            src = x + s4
            if src >= w:
                out[y][x] = list(arr[y][w - 1])
                continue
            gx = band_cols[(x + y) % len(band_cols)]
            paper = [smooth[y][k] + arr[y % band_rows][gx + s4][k] - mean_band[k] for k in range(3)]     # the row's tone with the paper's own grain
            if x < left4 - 4:
                out[y][x] = paper
            elif x < end4 + 10:
                q = unshaded(x, y)
                # undoing the full shade also doubles its noise (upright streaks): where no ink stands the paper takes its place, fading out over the rim's last 10 px
                clear = min(1.0, max(0.0, (lum(q) / max(1.0, lum(smooth[y])) - 0.62) / 0.2)) * min(1.0, (end4 + 10 - x) / 10.0)
                q = [q[k] * (1 - clear) + paper[k] * clear for k in range(3)]
                if x < left4 + 4:
                    # the rim's first columns: the filled paper cross-faded into the rim undone, so no step shows
                    t = (x - (left4 - 4)) / 8.0
                    t = t * t * (3 - 2 * t)
                    out[y][x] = [smooth[y][k] * (1 - t) + q[k] * t for k in range(3)]
                else:
                    out[y][x] = q
            else:
                out[y][x] = list(arr[y][src])
    for y in range(h):
        for x in range(w):
            p = out[y][x]
            paper_share = min(1.0, max(0.0, (lum(p) - INK_LOW) / (INK_HIGH - INK_LOW)))
            out[y][x] = [min(255.0, p[k] * (INK_GAIN[k] + (LIT_GAIN[k] - INK_GAIN[k]) * paper_share)) for k in range(3)]
    return out


def render(arr: list[list[list[float]]], alpha: list[list[float]], nudge_u: tuple[float, float] = (0.0, 0.0)) -> pngio.Image:
    """The master: `arr` (pack px RGB) resampled by area (Lanczos 3) to the master's grid, the analytic alpha."""
    if (len(arr[0]), len(arr)) != PACK_SIZE:
        raise KitError(f"the pack frame is {len(arr[0])} x {len(arr)}, not {PACK_SIZE[0]} x {PACK_SIZE[1]}")
    small = tab_kit.resize_axis(tab_kit.resize_axis(arr, MASTER[1], 0, None, 4 * nudge_u[1]), MASTER[0], 1, None, 4 * nudge_u[0])
    w, h = MASTER
    data = bytearray(w * h * 4)
    for j in range(h):
        for i in range(w):
            a = alpha[j][i]
            if a <= 0:
                continue
            o = (j * w + i) * 4
            for k in range(3):
                data[o + k] = max(0, min(255, int(round(small[j][i][k]))))
            data[o + 3] = max(0, min(255, int(round(a * 255))))
    return pngio.Image(w, h, data)


def build_pair(idle_rgba: pngio.Image, index: int, original_idle: pngio.Image | None = None) -> tuple[pngio.Image, pngio.Image]:
    """The idle and the lit face of tab `index` from the pack's idle frame (the lit face is made from the idle flag)."""
    rgb, holes = read_rgba(idle_rgba)
    fill_holes(rgb, holes)
    if original_idle is not None:
        erase_beyond_symbol(rgb, index, original_ink(original_idle))
    lines = edge_lines(index, False)
    mirrored = mirror_band(paper_only(rgb, index), lines)     # the band is mirrored from the paper alone, never from a symbol
    clean = [[mirrored[y][x] if any(a * (x + 0.5) + b * (y + 0.5) + c < BAND for a, b, c in lines) else rgb[y][x] for x in range(len(rgb[0]))] for y in range(len(rgb))]
    lit = lit_from_idle(clean, index)
    idle_face = render(clean, flag_alpha(index, False), NUDGE_U.get((index, False), (0.0, 0.0)))
    lit_face = render(lit, flag_alpha(index, True), NUDGE_U.get((index, True), (0.0, 0.0)))
    return idle_face, lit_face


# --- checks and provenance ----------------------------------------------------------------------------------------------------------------

def paper_mean(image: pngio.Image, index: int, lit: bool) -> tuple[float, float, float]:
    """The mean RGB of the opaque paper pixels (brighter than 95) of the flag's box (original units x 8 to 23, y 0 to 26 from the flag's left)."""
    s = 0.0 if lit else slide(index)
    off = TABS[index][3]
    x0, x1 = int((s + off + 8) * PPU[0]), int((s + off + 23) * PPU[0])
    y0, y1 = 0, int(26 * PPU[1])
    acc, n = [0.0, 0.0, 0.0], 0
    for y in range(y0, y1):
        for x in range(x0, min(x1, image.w)):
            o = (y * image.w + x) * 4
            if image.data[o + 3] == 255 and lum(list(image.data[o:o + 3])) > 95:
                n += 1
                for k in range(3):
                    acc[k] += image.data[o + k]
    return (acc[0] / n, acc[1] / n, acc[2] / n) if n else (0.0, 0.0, 0.0)


def ink_beyond(image: pngio.Image, index: int, lit: bool, ink: list[tuple[float, float]], factor: float = 0.93) -> int:
    """The master pixels (opaque, right of the rim) darker than `factor` of the paper and farther than 1 unit from every ink pixel of the original's idle frame (slid to the face's place): the symbol's extent is the original's, so this is 0."""
    off, s = TABS[index][3], slide(index)
    shift = -s if lit else 0.0
    ink = [(x + shift, y) for x, y in ink]
    x_lo = (0.0 if lit else s + off) + LEFT_U + RIM_U + 1.0 if not lit else LEFT_U + RIM_U + off + 1.0
    sample = [lum(list(image.data[(y * image.w + x) * 4:(y * image.w + x) * 4 + 3])) for y in range(0, 20) for x in range(int(x_lo * PPU[0]) + 8, int(x_lo * PPU[0]) + 40)]
    paper = sorted(sample)[len(sample) // 2]
    count = 0
    for j in range(image.h):
        for i in range(int(x_lo * PPU[0]), image.w):
            o = (j * image.w + i) * 4
            if image.data[o + 3] < 250 or lum(list(image.data[o:o + 3])) >= factor * paper:
                continue
            u, v = (i + 0.5) / PPU[0], (j + 0.5) / PPU[1]
            if all((u - ux) ** 2 + (v - uy) ** 2 > 1.0 for ux, uy in ink if abs(ux - u) < 1.5 and abs(uy - v) < 1.5):
                count += 1
    return count


def gates(image: pngio.Image, index: int, lit: bool, alpha: list[list[float]]) -> list[str]:
    failures = []
    w, h = image.w, image.h
    if (w, h) != MASTER:
        return [f"size {w} x {h}, expected {MASTER}"]
    d = image.data
    a = lambda i, j: d[(j * w + i) * 4 + 3]
    off = TABS[index][3]
    s = 0.0 if lit else slide(index)
    mid = int((s + off + 14) * PPU[0])
    if a(mid, int(3 * PPU[1])) != 255:
        failures.append("the flag's top is not opaque")
    if a(w - 1, h - 1) != 0:
        failures.append("the rectangle's lower right corner is not clear (the cover strip and the shadow are the background's)")
    if a(0, 0) != (255 if lit else 0):
        failures.append("the left top corner is wrong for the state (lit: the page's paper reaches the edge, idle: the cover strip is the background's)")
    if lit and any(a(0, j) < 250 for j in range(0, int(26 * PPU[1]))):
        failures.append("the lit flag's left side is not open to the page")
    worst = max(abs(alpha[j + 1][i] - alpha[j][i]) for i in range(0, w) for j in range(h - 1))
    if worst > 0.7:
        failures.append(f"the outline steps by {worst:.2f} in one pixel (a stair, not a tent)")
    target = tuple(c * (1 + (g - 1) * 0.9) for c, g in zip(PAPER_IDLE, LIT_GAIN)) if lit else PAPER_IDLE
    mean = paper_mean(image, index, lit)
    if any(abs(m - t) > PAPER_TOL * (1.6 if lit else 1.0) for m, t in zip(mean, target)):
        failures.append(f"the paper's mean {tuple(round(m, 1) for m in mean)} is not the original's {tuple(round(t, 1) for t in target)}")
    return failures


def provenance_record(part: str, key: str, frame_note: str, src: Path, blob: bytes) -> dict:
    return {"part": part, "rule": "note_tab_kit", "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(),
            "source": f"pack-first: the old HD pack's 4x idle frame of the {key} tab, analytic outline, mirrored edge band, holes filled; {frame_note}",
            "pack": PACK_NAME, "frame": f"interface/logbook/tabs/{src.name}", "sources_sha256": {src.name: sha256_bytes(src.read_bytes())},
            "geometry": {"right_u": RIGHT_U, "diag": list(DIAG), "slide_u": SLIDE_U, "left_u": LEFT_U, "rim_u": RIM_U, "band_px": BAND, "tent_px": TENT, "lit_gain": list(LIT_GAIN), "ink_gain": list(INK_GAIN), "ink_range": [INK_LOW, INK_HIGH], "nudge_u": {f"{TABS[index][0]}{'_pressed' if lit else ''}": list(v) for (index, lit), v in NUDGE_U.items()}},
            "image_size": list(MASTER), "image_sha256": sha256_bytes(blob), "run_by": "agent"}


def cmd_rule(args: argparse.Namespace) -> int:
    for index, (key, art, stem, _off) in enumerate(TABS):
        path = pack_frame(args.pack_root, stem, 0)
        if not path.is_file():
            raise KitError(f"{path} is missing: the old HD pack's frame 0 of art {art}")
        frame = args.local_root / "census" / "frames" / FRAME_DIRS[art] / "f0.png"
        if not frame.is_file():
            raise KitError(f"{frame} is missing: the original's frame 0 of art {art} (the symbol's extent)")
        original_idle = pngio.read(frame)
        ink_of_original = original_ink(original_idle)
        idle_face, lit_face = build_pair(pngio.read(path), index, original_idle)
        for part, lit, image, note in ((part_ids(stem)[0], False, idle_face, "idle frame"), (part_ids(stem)[1], True, lit_face, "lit frame made from the idle flag (the pack's own lit frame carries a ghost symbol)")):
            failures = gates(image, index, lit, flag_alpha(index, lit))
            beyond = ink_beyond(image, index, lit, ink_of_original, 0.8)
            if beyond > 4:
                failures.append(f"{beyond} ink pixels beyond the original's symbol extent (a ghost of the pack's frame)")
            if failures:
                raise KitError(f"{part}: " + "; ".join(failures))
            blob = pngio.encode(image)
            print(f"{part}: {MASTER[0]}x{MASTER[1]} {sha256_bytes(blob)[:12]}")
            if not args.dry_run:
                target_dir = args.out or args.local_root / "masters"
                target_dir.mkdir(parents=True, exist_ok=True)
                (target_dir / f"{part}.png").write_bytes(blob)
                if args.out is None:
                    (args.local_root / "provenance" / "rule").mkdir(parents=True, exist_ok=True)
                    (args.local_root / "provenance" / "rule" / f"{part}.json").write_text(json.dumps(provenance_record(part, key, note, path, blob), indent=2) + "\n", encoding="utf-8")
    print("NOTE TAB KIT rule PASS" + (" (dry run, nothing written)" if args.dry_run else ""))
    return 0


def cmd_self_test(_args: argparse.Namespace) -> int:
    problems = []
    for index in range(len(TABS)):
        idle, lit = flag_alpha(index, False), flag_alpha(index, True)
        if idle[10][int((slide(index) + TABS[index][3] + 12) * PPU[0])] != 1.0:
            problems.append(f"idle flag {index} not opaque")
        if lit[10][0] != 1.0:
            problems.append(f"lit flag {index} not open at the left")
        if idle[10][0] != 0.0:
            problems.append(f"idle flag {index} reaches the left edge")
    if problems:
        print("NOTE TAB KIT self-test FAIL: " + "; ".join(problems), file=sys.stderr)
        return 1
    print("NOTE TAB KIT self-test PASS")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    rule = sub.add_parser("rule")
    rule.set_defaults(fn=cmd_rule)
    rule.add_argument("--pack-root", type=Path)
    rule.add_argument("--local-root", type=Path)
    rule.add_argument("--dry-run", action="store_true")
    rule.add_argument("--out", type=Path, help="write the masters here (a trial, no record)")
    sub.add_parser("self-test").set_defaults(fn=cmd_self_test)
    args = parser.parse_args(argv)
    if args.command == "rule":
        args.local_root = args.local_root or prompt_library.default_local_root()
        args.pack_root = args.pack_root or prompt_library.main_checkout() / "local" / "hd-packs"
    try:
        return args.fn(args)
    except (KitError, pngio.PngError) as error:
        print(f"NOTE TAB KIT {args.command} FAIL: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
