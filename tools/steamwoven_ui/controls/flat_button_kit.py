#!/usr/bin/env python3
"""ARC-UI-3311 (batch B-BUTTONS, slice 5d): the two dark strip buttons Fate (art 293, 18 x 13 units, two frames) and End Turn (art 297, 31 x 15 units, three frames) and the three choose scrolls of the character creation (arts 320, 324, 325, 129 x 59 units, one frame: two paper scrolls each on a wooden ground).

PACK FIRST (rule P, owner 2026-11-25): the old HD pack has a 4x frame of every state of every one of these arts, so a part is that frame at the master's size. The symbols are the pack's own (the green checkered arrows, the painted
figures: not recomputed, no cell added, no ornament). Per art:

* Fate and the three scrolls are opaque rectangles (the original's frames are whole), so the part is the frame resampled to the master (area-weighted).
* End Turn is a pill with transparent corners: an ANALYTIC alpha (a rectangle with an elliptic corner of its own radius at each of the four corners, fitted by `measure` to the original's mask: the original's outline is a pixel staircase one cell
  heavier on the left), the colour of the frame beyond the shape carried inwards so no old background reaches the soft edge.
* The scrolls' paper and wood are `--tone matched` by default (palette rule, owner: muted dusty original palette): the pack redrew the paper a saturated orange tan (blue 105 against the original's 141) and the wood a sixth darker, so
  each channel is moved by a smooth quantile mapping (the pack's own colour distribution onto the original frame's), which keeps every stroke and texel of the pack frame and moves only its colour. `--tone pack` keeps the pack's colours
  (the alternative of the owner's composite).

    python3 -B tools/steamwoven_ui/controls/flat_button_kit.py measure [--only NAME,...]          (mean colour per region of the original and the pack, the original's outline mask against the fitted shape)
    python3 -B tools/steamwoven_ui/controls/flat_button_kit.py check   [--only NAME,...]
    python3 -B tools/steamwoven_ui/controls/flat_button_kit.py build   [--out DIR] [--tone matched|pack] [--only NAME,...] [--dry-run]   (the parts -> DIR (default masters/) and DIR/records or provenance/rule/)
    python3 -B tools/steamwoven_ui/controls/flat_button_kit.py centres [--masters DIR] [--only NAME,...]   (per state the centre of the symbol or paper and of the outline against the original's, units)
    python3 -B tools/steamwoven_ui/controls/flat_button_kit.py sheet --out FILE [--only NAME,...] [--zoom N] [--masters DIR]
    python3 -B tools/steamwoven_ui/controls/flat_button_kit.py self-test

The parts follow the runtime's convention (`SteamwovenKitComposer.ButtonLayers`): `plate.<name>` the idle face, `plate.<name>_pressed` and `_hover` the other states' whole faces (laid over the idle face they replace it), and for the two buttons
`glyph.<name>` EMPTY (the symbol is in the frame). The scrolls carry no glyph. Fate's second frame is its lit look and is the `_pressed` part (a two-frame art has no hover). Nothing here holds art: every picture is read from and written to the
ignored `local/`. Standard library only (`pngio.py`); ImageMagick for `sheet`. Exit 0 = done, 1 = a check failed, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import dataclasses
import datetime
import hashlib
import json
import math
import shutil
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

UI_TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.menus import big_button_kit
from tools.steamwoven_ui.controls import button_kit
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.codex import prompt_library
from tools.steamwoven_ui.sheet import school_kit

Image = pngio.Image
TOOL_VERSION = 1
PACK_PX = 4                    # px per unit of the pack's frames
LABEL_FONT = button_kit.LABEL_FONT
INSET = 0.6                    # units: the colour beyond this far inside the pill's edge is carried outwards from it (the pack's frame is a staircase of 4 px cells there)
EDGE = 0.45                    # cells: the width over which one cell of the original blends into the next when enlarged (0.45: crisp, a little soft; 1.0 is plain bilinear)
SAMPLES = 4                    # coverage samples per axis in a master pixel


class FlatError(Exception):
    pass


@dataclass(frozen=True)
class Flat:
    art: int
    folder: str                                    # the original's frames in the census
    name: str                                      # the pack's art name and the parts' name
    size: tuple[int, int]                          # the art's size in units
    master: tuple[int, int]                        # the master's size in px (the manifest row of the idle plate)
    frames: dict[str, int]                         # state -> frame number
    pill: tuple[float, float, float, float] | None = None   # corner radii in units: left, right (x), top, bottom (y); None: an opaque rectangle
    glyph: bool = True                             # the button has an (empty) glyph layer
    toned: bool = False                            # the pack's colours are moved onto the original's (`--tone matched`)
    mode: str = "pack"                             # "pack": the frame as it is; "field": the inside of the brass frame is the original's cells enlarged (Fate); "arrow": the pack's plate with the original's symbol cells laid over it (End Turn)
    region: tuple[float, float, float, float] | None = None   # units (x0, y0, x1, y1): the symbol's box that `arrow` replaces
    tone_nudge: tuple[float, float] = (0.0, 0.0)   # units: added to the nudge when the colours are matched (the luma registration of `centres` reads the matched picture a little lower, 0.07 to 0.10 units, because the matched lighting moves the edges of the paper's shade)
    nudge: tuple[float, float] = (0.0, 0.0)        # units: the picture is moved this far right and down (the one shift of the art, from `centres`: the pack's redraw lies a little off the original's cells, so every state moves alike)


BUTTONS = (
    Flat(293, "293-FateBut", "fatebut", (18, 13), (66, 48), {"idle": 0, "pressed": 1}, mode="field", nudge=(0.2, 0.2)),
    Flat(297, "297-EndTurn_But", "endturn_but", (31, 15), (114, 54), {"idle": 0, "pressed": 1, "hover": 2}, pill=(6.0, 9.5, 6.0, 8.5), mode="arrow", region=(10.5, 1.8, 21.5, 11.2), nudge=(0.02, 0.0)),
    Flat(320, "320-ChoosBack", "choosback", (129, 59), (462, 210), {"idle": 0}, glyph=False, toned=True, nudge=(-0.14, 0.12), tone_nudge=(0.0, -0.07)),
    Flat(324, "324-ChoosCharRace", "chooscharrace", (129, 59), (462, 210), {"idle": 0}, glyph=False, toned=True, nudge=(-0.14, 0.11), tone_nudge=(0.0, -0.10)),
    Flat(325, "325-ChoosPortCust", "choosportcust", (129, 59), (462, 210), {"idle": 0}, glyph=False, toned=True, nudge=(-0.13, 0.38), tone_nudge=(0.0, -0.10)),
)


def ident_of(b: Flat, state: str) -> str:
    return f"plate.{b.name}" if state == "idle" else f"plate.{b.name}_{state}"


def part_ids(b: Flat) -> list[str]:
    ids = [ident_of(b, state) for state in b.frames]
    if b.glyph:
        ids.insert(1, f"glyph.{b.name}")
    return ids


def coverage() -> dict[str, Flat]:
    """Every part this tool makes, by id."""
    return {ident: b for b in BUTTONS for ident in part_ids(b)}


def provenance_of(ident: str) -> str:
    return f"rule:flat_button_kit:{ident}"


def note_of(ident: str) -> str:
    b = coverage()[ident]
    if ident.startswith("glyph."):
        return f"EMPTY: the symbol of art {b.art} is whole in the plate (flat_button_kit.py, ARC-UI-3311); the plate's canvas, size open"
    state = next(s for s in b.frames if ident_of(b, s) == ident)
    what = {"idle": "idle", "pressed": "lit (second)" if len(b.frames) == 2 else "pressed (down)", "hover": "hover (lit)"}[state]
    edge = "analytic pill alpha (own radius per corner)" if b.pill else "opaque rectangle"
    if b.mode == "field":
        edge += ", inside the brass the original's own cells enlarged (flat olive field, no pack rim)"
    if b.mode == "arrow":
        edge += ", the arrow is the original's own cells over the plate"
    tone = ", colours quantile-mapped onto the original's" if b.toned else ""
    tail = "" if state == "idle" else "; the plate's canvas, size open"
    return f"the old HD pack's {what} frame of art {b.art}, {edge}{tone} (pack-first); flat_button_kit.py, ARC-UI-3311{tail}"


# --- the pill -----------------------------------------------------------------------------------------------------------------------

def inside(b: Flat, x: float, y: float, inset: float = 0.0) -> bool:
    """Is the point (x, y) (units from the art's corner) inside the pill shrunk by `inset` on every side."""
    w, h = b.size
    left, right, top, bottom = b.pill  # type: ignore[misc]
    x0, y0, x1, y1 = inset, inset, w - inset, h - inset
    if x < x0 or y < y0 or x > x1 or y > y1:
        return False
    rx = max((left if x < w / 2 else right) - inset, 1e-6)
    ry = max((top if y < h / 2 else bottom) - inset, 1e-6)
    dx = (x0 + rx - x) if x < w / 2 else (x - (x1 - rx))     # positive inside the corner's column
    dy = (y0 + ry - y) if y < h / 2 else (y - (y1 - ry))
    if dx <= 0 or dy <= 0:
        return True
    return (dx / rx) ** 2 + (dy / ry) ** 2 <= 1.0


def pill_coverage(b: Flat, x: float, y: float, step: float) -> float:
    """Area coverage of the pill over the square of side `step` units centred on (x, y)."""
    n = SAMPLES
    hit = 0
    for j in range(n):
        for i in range(n):
            if inside(b, x + ((i + 0.5) / n - 0.5) * step, y + ((j + 0.5) / n - 0.5) * step):
                hit += 1
    return hit / (n * n)


def pulled_in(b: Flat, x: float, y: float) -> tuple[float, float]:
    """The point itself when it lies inside the inset pill, else the one on the line to the art's centre where that line meets the inset edge (bisection): the colour there is the frame's own."""
    if inside(b, x, y, INSET):
        return x, y
    cx, cy = b.size[0] / 2, b.size[1] / 2
    lo, hi = 0.0, 1.0
    for _ in range(18):
        mid = (lo + hi) / 2
        if inside(b, cx + (x - cx) * mid, cy + (y - cy) * mid, INSET):
            lo = mid
        else:
            hi = mid
    return cx + (x - cx) * lo, cy + (y - cy) * lo


# --- the frames ---------------------------------------------------------------------------------------------------------------------

def pack_frame(local: Path, b: Flat, state: str) -> tuple[Image, Path]:
    try:
        frame, path = school_kit.read_pack(local, b.name, b.frames[state])
    except school_kit.SchoolError as error:
        raise FlatError(str(error)) from error
    w, h = b.size
    if abs(frame.w / w - PACK_PX) > 0.05 or abs(frame.h / h - PACK_PX) > 0.05:
        raise FlatError(f"{b.name} {state}: the pack frame {frame.w} x {frame.h} is not the art's {w} x {h} at {PACK_PX} px per unit")
    return frame, path


def original_frame(frames: Path, b: Flat, number: int) -> Image:
    path = frames / b.folder / f"f{number}.png"
    try:
        image = pngio.read(path)
    except (OSError, pngio.PngError) as error:
        raise FlatError(f"{path}: {error}") from error
    if (image.w, image.h) != b.size:
        raise FlatError(f"{path}: {image.w} x {image.h}, the table says {b.size}")
    return image


# --- the colour map -----------------------------------------------------------------------------------------------------------------

def _cdf(values: list[int]) -> list[float]:
    hist = [0] * 256
    for v in values:
        hist[v] += 1
    total = float(len(values))
    out, run = [], 0.0
    for count in hist:
        out.append((run + count / 2) / total)     # the mid-rank of the value: ties share one quantile
        run += count
    return out


def quantile_lut(source: list[int], reference: list[int]) -> list[int]:
    """A smooth monotone map of the channel values `source` onto the distribution of `reference` (the value that has the same quantile in the reference, linearly interpolated)."""
    ref_sorted = sorted(reference)
    n = len(ref_sorted)
    cdf = _cdf(source)
    lut = []
    for v in range(256):
        position = min(max(cdf[v] * n - 0.5, 0.0), n - 1.0)
        i = int(position)
        f = position - i
        lut.append(ref_sorted[i] * (1 - f) + ref_sorted[min(i + 1, n - 1)] * f)
    for v in range(1, 256):                    # monotone, whole numbers at the end
        lut[v] = max(lut[v], lut[v - 1])
    return [int(round(x)) for x in lut]


def _grow(cells: set[tuple[int, int]], r: int, w: int, h: int) -> set[tuple[int, int]]:
    return {(x + dx, y + dy) for x, y in cells for dx in range(-r, r + 1) for dy in range(-r, r + 1) if 0 <= x + dx < w and 0 <= y + dy < h}


def paper_zone(original: Image) -> set[tuple[int, int]]:
    """The cells of the scrolls: the light cells closed over their ink (dilate by 2, erode by 2)."""
    grown = _grow(paper_mask(original), 2, original.w, original.h)
    return {(x, y) for (x, y) in grown if all((x + dx, y + dy) in grown for dx in range(-2, 3) for dy in range(-2, 3) if 0 <= x + dx < original.w and 0 <= y + dy < original.h)}


def toned(frame: Image, original: Image) -> Image:
    """`frame` with each colour channel moved onto the original's colour distribution, the paper and the wooden ground each on its own (two per-channel quantile maps, blended by the paper zone of the original enlarged to the frame and softened); alpha is kept. The zones are cells of the original: paper = the scrolls, wood = everything at least one cell away from them."""
    zone = paper_zone(original)
    wood_cells = {(x, y) for y in range(original.h) for x in range(original.w)} - _grow(zone, 1, original.w, original.h)
    scale = frame.w / original.w
    weight = [0.0] * (frame.w * frame.h)
    for y in range(frame.h):
        for x in range(frame.w):
            weight[y * frame.w + x] = 1.0 if (min(int(x / scale), original.w - 1), min(int(y / scale), original.h - 1)) in zone else 0.0
    soft, radius = [0.0] * len(weight), 3
    for y in range(frame.h):
        for x in range(frame.w):
            acc = n = 0
            for dy in range(-radius, radius + 1, 1):
                for dx in range(-radius, radius + 1, 1):
                    xx, yy = x + dx, y + dy
                    if 0 <= xx < frame.w and 0 <= yy < frame.h:
                        acc += weight[yy * frame.w + xx]
                        n += 1
            soft[y * frame.w + x] = acc / n
    luts = {}
    for name, in_zone in (("paper", True), ("wood", False)):
        source_px = [p for p in range(len(weight)) if (soft[p] > 0.5) == in_zone]
        ref_px = [(y * original.w + x) for (x, y) in (zone if in_zone else wood_cells)]
        luts[name] = [quantile_lut([frame.data[p * 4 + c] for p in source_px], [original.data[q * 4 + c] for q in ref_px]) for c in range(3)]
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for p in range(len(weight)):
        wp = soft[p]
        for c in range(3):
            v = frame.data[p * 4 + c]
            out.data[p * 4 + c] = big_button_kit.clamp8(luts["paper"][c][v] * wp + luts["wood"][c][v] * (1 - wp))
    return lit_like(out, original, wood_cells, soft)


GAIN_GRID = (8, 4)      # blocks across and down: the lighting of the wooden ground is matched at this coarseness (the texture stays the frame's own)


def lit_like(frame: Image, original: Image, wood_cells: set[tuple[int, int]], soft: list[float]) -> Image:
    """The wooden ground of `frame` brought to the original's coarse lighting: per block the ratio of the original's mean wood colour to the frame's, smoothly interpolated between block centres and clamped to 0.8 to 1.25, applied where there is no paper."""
    gw, gh = GAIN_GRID
    scale = frame.w / original.w
    ratios = []
    for gy in range(gh):
        row = []
        for gx in range(gw):
            ox0, ox1, oy0, oy1 = gx * original.w // gw, (gx + 1) * original.w // gw, gy * original.h // gh, (gy + 1) * original.h // gh
            o_acc, n_o = [0.0] * 3, 0
            for y in range(oy0, oy1):
                for x in range(ox0, ox1):
                    if (x, y) in wood_cells:
                        for c in range(3):
                            o_acc[c] += original.data[(y * original.w + x) * 4 + c]
                        n_o += 1
            f_acc, n_f = [0.0] * 3, 0
            for y in range(int(oy0 * scale), int(oy1 * scale)):
                for x in range(int(ox0 * scale), int(ox1 * scale)):
                    if soft[y * frame.w + x] < 0.01 and (min(int(x / scale), original.w - 1), min(int(y / scale), original.h - 1)) in wood_cells:
                        for c in range(3):
                            f_acc[c] += frame.data[(y * frame.w + x) * 4 + c]
                        n_f += 1
            row.append([min(max((o_acc[c] / n_o) / (f_acc[c] / n_f), 0.8), 1.25) if n_o > 20 and n_f > 20 and f_acc[c] else 1.0 for c in range(3)])
        ratios.append(row)
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for y in range(frame.h):
        fy = min(max(y / frame.h * gh - 0.5, 0.0), gh - 1.0)
        j, ty = int(fy), fy - int(fy)
        j1 = min(j + 1, gh - 1)
        for x in range(frame.w):
            p = y * frame.w + x
            wood = 1.0 - soft[p]
            if wood <= 0:
                continue
            fx = min(max(x / frame.w * gw - 0.5, 0.0), gw - 1.0)
            i, tx = int(fx), fx - int(fx)
            i1 = min(i + 1, gw - 1)
            for c in range(3):
                g = (ratios[j][i][c] * (1 - tx) + ratios[j][i1][c] * tx) * (1 - ty) + (ratios[j1][i][c] * (1 - tx) + ratios[j1][i1][c] * tx) * ty
                out.data[p * 4 + c] = big_button_kit.clamp8(frame.data[p * 4 + c] * (1 + (g - 1) * wood))
    return out


# --- the parts ----------------------------------------------------------------------------------------------------------------------

def opaque_part(frame: Image, master: tuple[int, int]) -> Image:
    """The frame at the master's size, whole (alpha 255): the area-weighted resample of `big_button_kit.alpha_part` over an opaque copy."""
    solid = Image(frame.w, frame.h, bytearray(frame.data))
    for k in range(3, len(solid.data), 4):
        solid.data[k] = 255
    return big_button_kit.alpha_part(solid, master)


def moved(frame: Image, nudge: tuple[float, float]) -> Image:
    """The frame with its picture moved by `nudge` units (Catmull-Rom, the edge colour carried outwards); the frame itself when the nudge is nothing."""
    if nudge == (0.0, 0.0):
        return frame
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for y in range(frame.h):
        for x in range(frame.w):
            r, g, bl = big_button_kit.sample(frame, x + 0.5 - nudge[0] * PACK_PX, y + 0.5 - nudge[1] * PACK_PX)
            k = (y * frame.w + x) * 4
            out.data[k], out.data[k + 1], out.data[k + 2] = big_button_kit.clamp8(r), big_button_kit.clamp8(g), big_button_kit.clamp8(bl)
    return out


def pill_part(frame: Image, b: Flat) -> Image:
    """The frame at the master's size under the analytic pill alpha; the colour at a pixel near the edge is the frame's own further in."""
    mw, mh = b.master
    ux, uy = b.size[0] / mw, b.size[1] / mh      # units per master px
    out = Image(mw, mh, bytearray(mw * mh * 4))
    step = max(ux, uy)
    for j in range(mh):
        for i in range(mw):
            u, v = (i + 0.5) * ux, (j + 0.5) * uy
            pu, pv = pulled_in(b, u, v)
            r, g, bl = big_button_kit.sample(frame, (pu - b.nudge[0]) * PACK_PX, (pv - b.nudge[1]) * PACK_PX)
            o = (j * mw + i) * 4
            out.data[o], out.data[o + 1], out.data[o + 2] = (big_button_kit.clamp8(r), big_button_kit.clamp8(g), big_button_kit.clamp8(bl))
            out.data[o + 3] = int(round(255 * pill_coverage(b, u, v, step)))
    return out


def smooth_sample(frame: Image, u: float, v: float) -> tuple[float, float, float]:
    """The original frame's colour at the unit position (u, v) with every cell kept an even square: the blend between two cells' centres confined to the middle EDGE of a cell, so a cell's edge is soft but its colour holds."""
    x, y = u - 0.5, v - 0.5
    x0, y0 = math.floor(x), math.floor(y)
    fx, fy = x - x0, y - y0
    fx, fy = _ease((fx - 0.5) / EDGE + 0.5), _ease((fy - 0.5) / EDGE + 0.5)
    acc = [0.0, 0.0, 0.0]
    for dy, wy in ((0, 1 - fy), (1, fy)):
        for dx, wx in ((0, 1 - fx), (1, fx)):
            px, py = min(max(x0 + dx, 0), frame.w - 1), min(max(y0 + dy, 0), frame.h - 1)
            k = (py * frame.w + px) * 4
            for c in range(3):
                acc[c] += wx * wy * frame.data[k + c]
    return acc[0], acc[1], acc[2]


def _ease(t: float) -> float:
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def field_part(pack: Image, original: Image, b: Flat) -> Image:
    """Fate: the pack's brass frame (the outermost unit) round the INSIDE of the original's cells enlarged, so the field is the original's flat olive with its own bevel cells and its window, no rim or bevel of the pack's redraw."""
    mw, mh = b.master
    w, h = b.size
    ux, uy = w / mw, h / mh
    out = Image(mw, mh, bytearray(mw * mh * 4))
    for j in range(mh):
        for i in range(mw):
            u, v = (i + 0.5) * ux, (j + 0.5) * uy
            d = min(u, v, w - u, h - v)
            inner = smooth_sample(original, min(max(u, 1.5), w - 1.5), min(max(v, 1.5), h - 1.5))
            ring = big_button_kit.sample(pack, (u - b.nudge[0]) * PACK_PX, (v - b.nudge[1]) * PACK_PX)
            t = _ease((d - 0.8) / 0.4)
            o = (j * mw + i) * 4
            for c in range(3):
                out.data[o + c] = big_button_kit.clamp8(ring[c] * (1 - t) + inner[c] * t)
            out.data[o + 3] = 255
    return out


def inpainted(image: Image, mask: list[bool], passes: int = 300) -> Image:
    """`image` with the masked pixels filled by diffusing the colour of the unmasked ones in (the plate under a symbol)."""
    out = Image(image.w, image.h, bytearray(image.data))
    cols = [[float(out.data[(p * 4) + c]) for p in range(image.w * image.h)] for c in range(3)]
    inside = [p for p, m in enumerate(mask) if m]
    for _ in range(passes):
        for p in inside:
            x, y = p % image.w, p // image.w
            near = [(y + dy) * image.w + x + dx for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) if 0 <= x + dx < image.w and 0 <= y + dy < image.h]
            for c in range(3):
                cols[c][p] = sum(cols[c][q] for q in near) / len(near)
    for p in inside:
        for c in range(3):
            out.data[p * 4 + c] = big_button_kit.clamp8(cols[c][p])
    return out


def arrow_part(plate: Image, original: Image, b: Flat) -> Image:
    """End Turn: the pill plate (pack frame, analytic alpha) with its arrow taken out and the ORIGINAL's arrow cells laid over it: where an original cell differs from the plate colour round the box (the green cells and their dark shade) it is drawn, enlarged with even cells; nowhere else, so no fringe of the pack's redraw is left."""
    x0, y0, x1, y1 = b.region  # type: ignore[misc]
    mw, mh = plate.w, plate.h
    ux, uy = b.size[0] / mw, b.size[1] / mh
    inside = [x0 <= (p % mw + 0.5) * ux <= x1 and y0 <= (p // mw + 0.5) * uy <= y1 for p in range(mw * mh)]
    base = inpainted(plate, inside)
    ring = [original.data[(y * original.w + x) * 4:(y * original.w + x) * 4 + 3] for y in range(original.h) for x in range(original.w)
            if (x0 - 1 <= x + 0.5 <= x1 + 1 and y0 - 1 <= y + 0.5 <= y1 + 1) and not (x0 <= x + 0.5 <= x1 and y0 <= y + 0.5 <= y1)]
    plate_colour = [sorted(c[i] for c in ring)[len(ring) // 2] for i in range(3)]
    out = Image(mw, mh, bytearray(base.data))
    for j in range(mh):
        for i in range(mw):
            u, v = (i + 0.5) * ux, (j + 0.5) * uy
            if not (x0 - 0.5 <= u <= x1 + 0.5 and y0 - 0.5 <= v <= y1 + 0.5):
                continue
            c = smooth_sample(original, u, v)
            delta = max(abs(c[k] - plate_colour[k]) for k in range(3))
            a = _ease((delta - 3.0) / 14.0)
            edge = min(_ease((u - (x0 - 0.5)) / 0.5), _ease(((x1 + 0.5) - u) / 0.5), _ease((v - (y0 - 0.5)) / 0.5), _ease(((y1 + 0.5) - v) / 0.5))
            a *= edge
            o = (j * mw + i) * 4
            for k in range(3):
                out.data[o + k] = big_button_kit.clamp8(out.data[o + k] * (1 - a) + c[k] * a)
    return out


def button_parts(local_root: Path, b: Flat, tone: str = "matched", frames: Path | None = None) -> dict[str, Image]:
    if b.toned and tone == "matched" and b.tone_nudge != (0.0, 0.0):
        b = dataclasses.replace(b, nudge=(b.nudge[0] + b.tone_nudge[0], b.nudge[1] + b.tone_nudge[1]))
    local = school_kit.pack_local(local_root)
    frames = frames or local_root / "census" / "frames"
    parts: dict[str, Image] = {}
    for state in b.frames:
        frame = pack_frame(local, b, state)[0]
        if b.toned and tone == "matched":
            frame = toned(frame, original_frame(frames, b, b.frames[state]))
        original = original_frame(frames, b, b.frames[state])
        if b.mode == "field":
            parts[ident_of(b, state)] = field_part(frame, original, b)
        elif b.mode == "arrow":
            parts[ident_of(b, state)] = arrow_part(pill_part(frame, b), original, b)
        else:
            parts[ident_of(b, state)] = pill_part(frame, b) if b.pill else opaque_part(moved(frame, b.nudge), b.master)
    if b.glyph:
        parts[f"glyph.{b.name}"] = school_kit.empty_layer(b.master)
    return {ident: parts[ident] for ident in part_ids(b)}


# --- measuring ----------------------------------------------------------------------------------------------------------------------

def mean_colour(image: Image, region=None) -> tuple[float, float, float]:
    acc, n = [0.0, 0.0, 0.0], 0
    for p in range(image.w * image.h):
        if region is not None and not region(p % image.w, p // image.w):
            continue
        k = p * 4
        if image.data[k + 3] == 0:
            continue
        for c in range(3):
            acc[c] += image.data[k + c]
        n += 1
    return tuple(a / n for a in acc) if n else (0.0, 0.0, 0.0)   # type: ignore[return-value]


def paper_mask(original: Image) -> set[tuple[int, int]]:
    """The cells of the original's paper: the light ones (luma over 112; the wood is under 90 everywhere)."""
    return {(p % original.w, p // original.w) for p in range(original.w * original.h)
            if 0.3 * original.data[p * 4] + 0.59 * original.data[p * 4 + 1] + 0.11 * original.data[p * 4 + 2] > 112}


def region_means(original: Image, other: Image, scale: float, paper: set[tuple[int, int]]) -> dict[str, tuple[float, float, float]]:
    """Mean colour of the original's paper and wood cells, and of the same cells in `other` (the frame at `scale` px per unit)."""
    def inside_paper(x: int, y: int) -> bool:
        return (min(int(x / scale), original.w - 1), min(int(y / scale), original.h - 1)) in paper

    return {"paper": mean_colour(other, inside_paper), "wood": mean_colour(other, lambda x, y: not inside_paper(x, y))}


def dark_mean(image: Image, limit: float = 80.0) -> tuple[float, float, float]:
    """Mean colour of the pixels darker than `limit` (luma): the wooden ground, not the paper."""
    return mean_colour(image, lambda x, y: 0.3 * image.data[(y * image.w + x) * 4] + 0.59 * image.data[(y * image.w + x) * 4 + 1] + 0.11 * image.data[(y * image.w + x) * 4 + 2] < limit)


def dark_share(image: Image, limit: float = 80.0) -> float:
    n = image.w * image.h
    return sum(1 for p in range(n) if 0.3 * image.data[p * 4] + 0.59 * image.data[p * 4 + 1] + 0.11 * image.data[p * 4 + 2] < limit) / n


def symbol_centroid(image: Image, size: tuple[int, int]) -> tuple[float, float]:
    """The centre of the green symbol (the colour excess of green over the other channels, above 10), original units."""
    sx = sy = n = 0.0
    for p in range(image.w * image.h):
        k = p * 4
        w = max(0.0, image.data[k + 1] - max(image.data[k], image.data[k + 2]) - 10.0) * image.data[k + 3] / 255.0
        sx += w * ((p % image.w) + 0.5)
        sy += w * ((p // image.w) + 0.5)
        n += w
    return (sx / n * size[0] / image.w, sy / n * size[1] / image.h) if n else (float("nan"), float("nan"))


def mask_centroid(image: Image) -> tuple[float, float]:
    sx = sy = n = 0.0
    for p in range(image.w * image.h):
        a = image.data[p * 4 + 3] / 255.0
        sx += a * ((p % image.w) + 0.5)
        sy += a * ((p // image.w) + 0.5)
        n += a
    return sx / n, sy / n


# --- records and commands -----------------------------------------------------------------------------------------------------------

def record_of(local_root: Path, b: Flat, ident: str, image_path: Path, image: Image, tone: str) -> dict:
    """The provenance record of a part (SWI-GEN-6): no generator, the rule and the hash of the pack frame."""
    state = next((s for s in b.frames if ident_of(b, s) == ident), None)
    sources: dict[str, dict] = {}
    if state is not None:
        path, index_sha = school_kit.pack_path(school_kit.pack_local(local_root), b.name, b.frames[state])
        sources[f"{school_kit.PACK_DIR}/{b.name}-f{b.frames[state]:03d}"] = {"sha256": button_kit.sha256_file(path), "index_sha12": index_sha}
    parameters: dict = {"master": [image.w, image.h], "pack_px_per_unit": PACK_PX, "art_size": list(b.size)}
    if b.pill:
        parameters["pill_corner_radii_units"] = {"left": b.pill[0], "right": b.pill[1], "top": b.pill[2], "bottom": b.pill[3]}
    if b.nudge != (0.0, 0.0):
        parameters["nudge_units"] = list(b.nudge)
    if b.toned:
        parameters["tone"] = tone
    return {"part": ident, "rule": "flat_button_kit", "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(), "source": "pack" if state is not None else "none (empty layer)",
            "sources": sources, "empty": not any(image.data[3::4]), "parameters": parameters, "image_sha256": hashlib.sha256(image_path.read_bytes()).hexdigest(), "image_size": [image.w, image.h], "run_by": "agent"}


def selected(args: argparse.Namespace) -> list[Flat]:
    only = set(args.only.split(",")) if getattr(args, "only", None) else None
    if only and only - {b.name for b in BUTTONS}:
        raise FlatError(f"--only names buttons this slice does not hold: {sorted(only - {b.name for b in BUTTONS})}")
    return [b for b in BUTTONS if not only or b.name in only]


def frames_of(args: argparse.Namespace) -> Path:
    return getattr(args, "frames", None) or args.local_root / "census" / "frames"


def cmd_check(args: argparse.Namespace) -> int:
    for b in selected(args):
        for number in sorted(b.frames.values()):
            original_frame(frames_of(args), b, number)
        for state in b.frames:
            pack_frame(school_kit.pack_local(args.local_root), b, state)
    print(f"FLAT BUTTON KIT check PASS ({len(selected(args))} arts)")
    return 0


def cmd_measure(args: argparse.Namespace) -> int:
    local = school_kit.pack_local(args.local_root)
    for b in selected(args):
        for state, number in b.frames.items():
            original = original_frame(frames_of(args), b, number)
            pack = pack_frame(local, b, state)[0]
            if b.toned:
                paper = paper_mask(original)
                o, p = region_means(original, original, 1, paper), region_means(original, pack, PACK_PX, paper)
                for region in ("paper", "wood"):
                    print(f"{b.name:14s} {state:8s} {region:5s} original {tuple(round(x, 1) for x in o[region])}  pack {tuple(round(x, 1) for x in p[region])}")
            else:
                o, p = mean_colour(original), mean_colour(pack)
                print(f"{b.name:14s} {state:8s} mean original {tuple(round(x, 1) for x in o)}  pack {tuple(round(x, 1) for x in p)}")
            if state == "idle" and b.toned:
                print(f"{b.name:14s} dark ground (luma < 80, {dark_share(original) * 100:.0f} % of cells) original {tuple(round(x, 1) for x in dark_mean(original))}  pack {tuple(round(x, 1) for x in dark_mean(pack))}")
            if b.pill and state == "idle":
                ox, oy = mask_centroid(original)
                cells = sum(1 for p_ in range(original.w * original.h) if original.data[p_ * 4 + 3])
                area = sum(pill_coverage(b, x + 0.5, y + 0.5, 1.0) for y in range(original.h) for x in range(original.w))
                sx = sum(pill_coverage(b, x + 0.5, y + 0.5, 1.0) * (x + 0.5) for y in range(original.h) for x in range(original.w)) / area
                sy = sum(pill_coverage(b, x + 0.5, y + 0.5, 1.0) * (y + 0.5) for y in range(original.h) for x in range(original.w)) / area
                print(f"{b.name:14s} outline: original mask centroid ({ox:.2f}, {oy:.2f}) {cells} cells; fitted pill ({sx:.2f}, {sy:.2f}) area {area:.1f}")
    return 0


def luma_sat(image: Image) -> list[list[float]]:
    """The summed-area table of the part's luma weighted by its alpha over a black ground (one row and column of zeros first)."""
    table = [[0.0] * (image.w + 1) for _ in range(image.h + 1)]
    for y in range(image.h):
        run = 0.0
        for x in range(image.w):
            k = (y * image.w + x) * 4
            run += (0.3 * image.data[k] + 0.59 * image.data[k + 1] + 0.11 * image.data[k + 2]) * image.data[k + 3] / 255.0
            table[y + 1][x + 1] = table[y][x + 1] + run
    return table


def _sat_at(table: list[list[float]], x: float, y: float) -> float:
    x = min(max(x, 0.0), len(table[0]) - 1.0)
    y = min(max(y, 0.0), len(table) - 1.0)
    i, j = min(int(x), len(table[0]) - 2), min(int(y), len(table) - 2)
    fx, fy = x - i, y - j
    return (table[j][i] * (1 - fx) * (1 - fy) + table[j][i + 1] * fx * (1 - fy) + table[j + 1][i] * (1 - fx) * fy + table[j + 1][i + 1] * fx * fy)


def registration(original: Image, part: Image, size: tuple[int, int]) -> tuple[float, float]:
    """Where the part's picture lies relative to the original's, in units (x, y; positive = the part's picture is further right or down): the shift that minimises the squared difference of the original's luma and the part's
    luma averaged over one original cell at that shift, a coarse search over 1 unit by 0.25, then 0.05, then the parabola's minimum. The border cell of the art is left out (the edge, where an outline's soft alpha is not the original's)."""
    sat = luma_sat(part)
    ux, uy = part.w / size[0], part.h / size[1]
    cells = [(x, y, 0.3 * original.data[(y * original.w + x) * 4] + 0.59 * original.data[(y * original.w + x) * 4 + 1] + 0.11 * original.data[(y * original.w + x) * 4 + 2])
             for y in range(1, original.h - 1) for x in range(1, original.w - 1) if original.data[(y * original.w + x) * 4 + 3]]

    def error(dx: float, dy: float) -> float:
        total = 0.0
        for x, y, value in cells:
            x0, y0, x1, y1 = (x + dx) * ux, (y + dy) * uy, (x + 1 + dx) * ux, (y + 1 + dy) * uy
            mean = (_sat_at(sat, x1, y1) - _sat_at(sat, x0, y1) - _sat_at(sat, x1, y0) + _sat_at(sat, x0, y0)) / ((x1 - x0) * (y1 - y0))
            total += (mean - value) ** 2
        return total / len(cells)

    best = min(((error(i * 0.25, j * 0.25), i * 0.25, j * 0.25) for i in range(-4, 5) for j in range(-4, 5)))
    best = min(((error(best[1] + i * 0.05, best[2] + j * 0.05), best[1] + i * 0.05, best[2] + j * 0.05) for i in range(-5, 6) for j in range(-5, 6)))

    def vertex(f_minus: float, f0: float, f_plus: float) -> float:
        denom = f_minus - 2 * f0 + f_plus
        return 0.0 if denom <= 0 else 0.5 * (f_minus - f_plus) / denom * 0.05

    cx = vertex(error(best[1] - 0.05, best[2]), best[0], error(best[1] + 0.05, best[2]))
    cy = vertex(error(best[1], best[2] - 0.05), best[0], error(best[1], best[2] + 0.05))
    return best[1] + cx, best[2] + cy


def mask_centre(image: Image, size: tuple[int, int]) -> tuple[float, float]:
    cx, cy = mask_centroid(image)
    return cx * size[0] / image.w, cy * size[1] / image.h


def cmd_centres(args: argparse.Namespace) -> int:
    """Per state: the part's picture against the original's (registration shift, original units; target 0.00, at most 0.05) and, for the pill, the centre of the outline's alpha against the original mask's."""
    masters = args.masters or args.local_root / "masters"
    worst = 0.0
    for b in selected(args):
        for state, number in b.frames.items():
            original = original_frame(frames_of(args), b, number)
            part = pngio.read(masters / f"{ident_of(b, state)}.png")
            dx, dy = registration(original, part, b.size)
            line = f"{b.name:14s} {state:8s} picture shift ({dx:+.2f}, {dy:+.2f})"
            worst = max(worst, abs(dx), abs(dy))
            if b.glyph:
                so, sm = symbol_centroid(original, b.size), symbol_centroid(part, b.size)
                line += f"  symbol ({sm[0] - so[0]:+.2f}, {sm[1] - so[1]:+.2f})"
                worst = max(worst, abs(sm[0] - so[0]), abs(sm[1] - so[1]))
            if b.pill:
                o, m = mask_centre(original, b.size), mask_centre(part, b.size)
                line += f"   outline centre original ({o[0]:.2f}, {o[1]:.2f}) part ({m[0]:.2f}, {m[1]:.2f}) offset ({m[0] - o[0]:+.2f}, {m[1] - o[1]:+.2f})"
                worst = max(worst, abs(m[0] - o[0]), abs(m[1] - o[1]))
            print(line)
    print(f"FLAT BUTTON KIT centres: worst offset {worst:.2f} units")
    return 0


def cmd_build(args: argparse.Namespace) -> int:
    local_root = args.local_root
    out = args.out or local_root / "masters"
    records = local_root / "provenance" / "rule" if args.out is None else out / "records"
    built = [(b, button_parts(local_root, b, args.tone, frames_of(args))) for b in selected(args)]
    for _, parts in built:
        for ident, image in parts.items():
            covered = sum(1 for i in range(3, len(image.data), 4) if image.data[i] > 0) / (image.w * image.h)
            print(f"{ident:34s} {image.w} x {image.h}  covered {covered * 100:5.1f} %")
    count = sum(len(parts) for _, parts in built)
    if args.dry_run:
        print(f"FLAT BUTTON KIT build DRY-RUN PASS ({count} parts); nothing written")
        return 0
    out.mkdir(parents=True, exist_ok=True)
    records.mkdir(parents=True, exist_ok=True)
    for b, parts in built:
        for ident, image in parts.items():
            path = out / f"{ident}.png"
            pngio.write(path, image)
            (records / f"{ident}.json").write_text(json.dumps(record_of(local_root, b, ident, path, image, args.tone), indent=2) + "\n", encoding="utf-8")
    print(f"FLAT BUTTON KIT build PASS ({count} parts written to {out})")
    return 0


def cmd_sheet(args: argparse.Namespace) -> int:
    """Per button three rows: the original (nearest cells) | the old pack frame as it is | after (the kit parts), a column per state, all over one ground."""
    local_root, frames = args.local_root, frames_of(args)
    local = school_kit.pack_local(local_root)
    if shutil.which("magick") is None:
        raise FlatError("ImageMagick `magick` is not installed")
    masters = args.masters or local_root / "masters"
    work = Path(tempfile.mkdtemp(prefix="flat-button-sheet-"))
    ground = (70, 52, 36)
    try:
        blocks = []
        for b in selected(args):
            cell = (b.master[0] * args.zoom, b.master[1] * args.zoom)
            lines = []
            for number, label in enumerate(("original", "old pack frame", "after")):
                cells = []
                for state in b.frames:
                    if label == "original":
                        image = school_kit.upscaled(original_frame(frames, b, b.frames[state]), b.master)
                    elif label == "old pack frame":
                        image = school_kit.resampled(pack_frame(local, b, state)[0], *b.master)
                    else:
                        image = pngio.read(masters / f"{ident_of(b, state)}.png")
                    path = work / f"{b.name}-{number}-{state}.png"
                    pngio.write(path, big_button_kit.over_ground(image, ground))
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
    print(f"FLAT BUTTON KIT sheet PASS: {args.out}")
    return 0


def self_test() -> int:
    code = subprocess.run([sys.executable, "-B", "-m", "unittest", "tools.steamwoven_ui.controls.test_flat_button_kit"], cwd=UI_TOOLS.parents[1]).returncode
    print("FLAT BUTTON KIT self-test " + ("PASS" if code == 0 else "FAIL"))
    return 0 if code == 0 else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "check", "measure", "sheet", "centres"):
        s = sub.add_parser(name)
        s.add_argument("--local-root", type=Path, default=None)
        s.add_argument("--only")
        s.add_argument("--frames", type=Path)
        if name == "build":
            s.add_argument("--dry-run", action="store_true")
            s.add_argument("--out", type=Path)
            s.add_argument("--tone", choices=("matched", "pack"), default="matched")
        if name == "sheet":
            s.add_argument("--out", type=Path, required=True)
            s.add_argument("--zoom", type=int, default=2)
        if name in ("sheet", "centres"):
            s.add_argument("--masters", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    try:
        if args.command == "self-test":
            return self_test()
        args.local_root = args.local_root or prompt_library.default_local_root()
        return {"build": cmd_build, "check": cmd_check, "measure": cmd_measure, "sheet": cmd_sheet, "centres": cmd_centres}[args.command](args)
    except (FlatError, school_kit.SchoolError, button_kit.ButtonError, pngio.PngError, OSError, ValueError, subprocess.CalledProcessError) as error:
        print(f"FLAT BUTTON KIT FAIL: {error}")
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
