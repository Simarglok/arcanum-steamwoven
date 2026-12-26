#!/usr/bin/env python3
"""ARC-UI-3261 (batch B-HARDWARE, slice 3): the small hardware of the windows BY RULE from the original's own frames (no Codex): the lens rings, the hotkey slot insets, the wood of the maintain slots and
their plugs, and three small selection frames (arts 198 222 231 232 233 367 670 746, 172 to 181, 188 to 192, 628 to 632, 646, 332, 314; 31 arts, 33 parts: the whole lens ring and its filled look are two parts of their own).

    python3 -B tools/steamwoven_ui/hardware_kit.py plan
    python3 -B tools/steamwoven_ui/hardware_kit.py rule  [--only PART,...] [--dry-run] [--frames DIR] [--local-root DIR]    (the masters and their rule records)
    python3 -B tools/steamwoven_ui/hardware_kit.py shadow [--dry-run] [--out DIR] [--local-root DIR]                        (ARC-UI-4388: the whole lens rings of the masters get their shadow, 354 -> 378 px)
    python3 -B tools/steamwoven_ui/hardware_kit.py sheet --out FILE [--zoom N] [--frames DIR] [--local-root DIR]            (before / after composite with English labels, needs ImageMagick)
    python3 -B tools/steamwoven_ui/hardware_kit.py self-test

The rules (TRD SWI-KIT, the owner's rules: the original's muted palette and lighting, no added ornament; the old art's wood in a corner is NOT part of a hardware part, SWI-LAY-12 / #3101):

* **Lens ring** (`lens_whole`, `lens`): the SHAPE is analytic (owner 2026-11-25: even, exact): a dark line (`RING_LINE`) and a gold band (`RING_WIDTH`) outside the lens art's transparent circle, anti-aliased, on a canvas 18 px larger on every side so the ring is whole (the old art clipped it
  where the circle touches its edge). Its MATERIAL (ARC-UI-4408) is the original's: the brightest colour of the band by angle measured on the original's ring (`RING_LIGHT`: cream at the top left, yellow at the bottom right, dim between), one cross-section (`RING_PROFILE`) for every angle, and the fine grain of the kit's
  approved brass, the rings of the HUD (#3259; its accepted master of before ARC-UI-4226, pinned, `BRASS_SOURCES`) and the menu sockets (#3260) unrolled along their circumference (the two details end to end, longer than the lens ring, so nothing repeats; their slow light is removed, only the grain is kept). The grain is added in luminance steps and fitted per quarter (`GRAIN_QUADRANTS`, `GRAIN_STRIDE`) to the noise of the ring before.
  Parts: `hardware.lens_ring` (378 x 378: the ring on the art's square plus 30 px each side, with its shadow, the circle open), `hardware.lens_ring_filled` (with the dark fill of art 367) and the eight lens arts' rows, the same ring cut to the art's own 318 x 318 square (a drop-in for the old art; cut where the old art cut it).
  **The grain at the reduced steps** (ARC-UI-4405): `rule` also writes the whole rings' own pictures of x2-3, x1-2 and x1-3 to `masters/steps/` (`step_picture`, `STEP_GRAIN`), because the bake's area average flattens the grain.
  **The ring's shadow** (ARC-UI-4388, owner 2026-12-10: one definition for every window that draws the part, none in a background): `hardware.lens_ring` and `_filled` are 378 x 378 and hold a black shadow under the brass (`with_shadow`, `RING_SHADOW_*`), measured
  on the original's four ring windows; the drop-in rows are the ring only.
* **Slot inset** (`inset`): the ten hotkey slot arts are one inset (a dark shadow along the top and left, a light line along the bottom and right) over ten crops of the strip's wood. The inset is the mean of the ten, each normalised by its own wood, so the
  wood cancels; the part holds only what is not wood: the shadow as black with the original's depth as alpha, the edge lines in their own colour, and a transparent middle (the strip's wood shows through). The ten parts are one picture.
* **Slot wood** and **plug** (`wood`, `plug`): the five maintain slots of the top strip are openings in the strip art, so their back and their plug are wood: a crop of the strip's own wood, flipped to differ, shaded by the original's smooth light
  (the original's low-pass luminance over its mean) and nothing else.
* **Selection frames** (`outline`): the white and black bevel of the portrait highlight and the red frame of the portrait selection are flat colours: every original pixel is a block of the master (the crisp lines stay exact). The roller template
  (`roller`) is a smooth shaded cylinder: resampled smoothly.

Everything stays under the ignored `local/steamwoven-ui/`; nothing here holds art. Standard library only (`pngio`, `fit`); ImageMagick for the composite. Exit 0 = done, 1 = a check failed, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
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

HERE = Path(__file__).resolve().parent
try:
    from . import bake, fit, pngio, prompt_library
except ImportError:  # run as a script
    sys.path.insert(0, str(HERE))
    import bake  # type: ignore
    import fit  # type: ignore
    import pngio  # type: ignore
    import prompt_library  # type: ignore

TOOL_VERSION = 3
BATCH = "B-HARDWARE"
GRID = 6
LABEL_FONT = "/System/Library/Fonts/Supplemental/Arial.ttf"   # the labels of a composite are English (project rule)
MANIFEST = HERE / "kit.json"

# the lens ring
RING_WIDTH_MAX = 3.8          # the widest gold band the part's canvas holds beyond the dark line (LENS_PAD master px round the circle); a trial build (`rule --ring-width`) goes from 1 up to it
RING_WIDTH = 3.05             # the ring's gold band, original px, outside the dark line (ARC-UI-4408, owner 2026-12-17: the original's width): 2.8 units of opaque gold in the master (alpha over 250)
RING_LINE = 1.2               # the dark line between the lens circle and the gold, original px; the inner edge of the line stays on the lens circle
# ARC-UI-4408: the brass measured on the original's lens ring (art 198 over the character window's art), by angle in image coordinates (0 right, 90 bottom, 225 top left, the cream highlight): the brightest colour of the band.
RING_LIGHT = ((0.0, (122, 82, 36)), (30.0, (145, 92, 34)), (60.0, (215, 180, 85)), (90.0, (130, 96, 46)), (120.0, (92, 68, 36)), (150.0, (140, 112, 56)), (180.0, (200, 160, 72)),
              (210.0, (242, 228, 168)), (232.0, (252, 250, 238)), (260.0, (214, 196, 122)), (285.0, (134, 96, 44)), (315.0, (92, 56, 22)), (345.0, (146, 98, 38)))
RING_PROFILE = ((0.0, 0.55), (0.18, 0.82), (0.38, 1.0), (0.55, 1.0), (0.74, 0.84), (1.0, 0.62))   # the band's cross-section: (share of the width from the dark line, share of the angle's brightest colour)
RING_FLANK_HUE = (1.22, 0.91, 0.44)   # the colour the flanks turn to as they darken, in shares of the peak's luminance: the original's edges are gold, not paler cream
RING_FLANK_WARMTH = 3.5       # how fast the flanks turn to that hue
RING_LINE_DARK, RING_LINE_BOUNCE = (9, 7, 5), (46, 36, 22)
LINE_SOFT = 0.14              # original px: half the width of the step from the dark line to the gold (about one master px)
# the ring's shadow (ARC-UI-4388, owner 2026-12-10): ONE definition for every window that draws `hardware.lens_ring`, drawn with the ring (a black layer under the brass in the part's own picture), not baked into any background.
# Measured on the original's four ring windows (inventory, character sheet, logbook, schematics; a joint fit of the wood's multiplier outside the ring, 2026-12-10): a hard crescent below and to the right,
# the ring's outer disc shifted by (0.55, 2.35) original px, edge softness 0.3 px (sigma), the wood darkened by 0.78 at the full shadow (a multiplier of 0.22; spread of the four windows 0.66 to 0.86); none in the opening.
RING_SHADOW_DX, RING_SHADOW_DY = 0.55, 2.35   # original px: the shadow disc's offset from the ring's outer circle (right, down: light from the top left)
RING_SHADOW_SIGMA = 0.3                       # original px: the Gaussian softness of the shadow's edge
RING_SHADOW_STRENGTH = 0.78                   # the shadow's alpha (black) at full coverage
RING_SHADOW_CLEAR = 1.0                       # master px: the shadow starts this far outside the opening's edge (the ring's own anti-aliased inner edge must not sit on a dark ground)
LENS_PAD = 18                 # master px added on every side of a lens art's square so the ring is whole (3 grid steps)
BRASS_ROWS = 18               # rows of the brass texture a band is made of (the kit's HUD and socket rings are 18 master px wide); a narrower band compresses them, light and grain with it
# the approved brass of the kit the ring's grain is taken from: the menu socket ring (#3260) and the HUD socket ring (#3259), each a circle of brass; (file under the kit's local root, first row of a band of BRASS_ROWS rows,
# counted from the centre, the file's sha256). ARC-UI-4400: the accepted lens ring was drawn from the HUD ring as it was BEFORE ARC-UI-4226 recentred and retoned it (the new master no longer has brass at these rows),
# so the HUD ring is read from the image archive's accepted copy, never from `masters/`, and since ARC-UI-5992 the menu ring as well; both files are pinned, so a changed source is refused and can never change the ring silently.
BRASS_SOURCES = (("archive/ARC-UI-5992/master/hardware.menu_ring-before.png", 104, "0beb5e9886963cdf9a0bec6233bbf181b70635e1232b1e84bae2cfb585c424f0"),
                 ("archive/ARC-UI-3165/final/hardware.hud_ring.png", 73, "9a20939f3ca51667ca1d2dbecdb18a35d16a32e3df9fa729fcbb3512128b7092"))
# ARC-UI-4408: the grain is fitted so that each quarter of the ring at each baked step reads as noisy as the ring before (RMS of brightness against the along-ring median) with no texel more than 30 off it. Fitted to RING_WIDTH: at the bottom right of step x1-3 it stays at 1.16 of that ring, as the owner accepted it; another `--ring-width` takes the same values unfitted.
GRAIN_QUADRANTS = (1.6191, 5.0, 3.5363, 4.3657)  # how strongly the grain (the brass's detail without its slow light) is added, per luminance step of the strip, at the middle of the quarters bottom right, bottom left, top left, top right (45, 135, 225, 315 degrees); smooth between
GRAIN_CLIP = 47.1763  # the strip's grain is soft-clipped to this (luminance steps), so no single texel reads as a black pit or a white spark
GRAIN_ROWS = (4.7617, 17.0)  # the rows of the brass strip the band takes its grain from (the first rows hold the bright inner edge of the kit's rings, which drew dots along the dark line)
GRAIN_FADE = 0.04  # the share of the band's width over which the grain fades out towards both edges
GRAIN_STRIDE = (1.0, 1.0, 0.7626, 0.688)  # strip texels per master pixel along the ring at the same quarters' middles: how fine the grain is
GRAIN_STEPS = 10                # entries per degree of the table that integrates the stride round the ring
GRAIN_SHIFT = 1143  # where on the strip the ring starts, texels
GRAIN_LIMIT = 16.4748  # the added grain is soft-limited to this after its strength (luminance steps)
# ARC-UI-4405: the bake's area average flattens the grain below 1:1, so the whole ring brings its own picture of each reduced step (`bake.STEP_PICTURES`): the area average with the grain's part of it (the average minus the average of
# the same ring without grain) multiplied up, so that each quarter reads as noisy as the master. Per step, at the middles of the quarters bottom right, bottom left, top left, top right; smooth between.
# Step x1-3 (720p and lower) is the exception: the gains that reach the master there (up to 2.85) read as dots and blotches, not fine grain, so it takes x1-2's and stops at about 70 % of the master's RMS.
STEP_GRAIN = {"x2-3": (1.61, 1.41, 1.49, 1.28), "x1-2": (1.79, 1.66, 1.65, 1.42), "x1-3": (1.79, 1.66, 1.65, 1.42)}
# ARC-UI-4408: the yellow glint of the original at the lower right (angle, its half spread in degrees, share of the band, spread, colour)
RING_GLINT = (55.0, 13.0, 0.42, 0.24, (252, 249, 117))

# the strip wood the maintain slots and plugs are cut from (board.inttop master px): the one plain stretch of wood left of the slot openings (the strip's other opaque stretches are filled-in erasures, smeared), 126 px square;
# a smaller tile is cut at a corner or the middle of it, flipped, so the five tiles differ (a 126 px plug fills the area, so its four flips differ and the fifth plug repeats the first)
WOOD_AREA = (878, 12)
WOOD_SIZE = 126
WOOD_CUTS = ((0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0), (0.5, 0.5))      # slot i: where in the area (0 = start, 1 = end of the free margin)
WOOD_FLIPS = ((False, False), (True, False), (False, True), (True, True), (False, False))   # slot i: its flip


class KitError(Exception):
    pass


@dataclass(frozen=True)
class Part:
    ident: str
    art: str           # census art number
    name: str          # census art name (the frames folder is `<art>-<name>`)
    family: str        # lens | inset | wood | plug | outline | roller
    index: int = 0     # the slot number of a wood or plug part
    fill: bool = False  # a lens that keeps the original's opaque fill (art 367)


LENS = (("pcwincvr", "198", "PCWinCvr"), ("char_pcc", "222", "Char_PCC"), ("lns_bart", "231", "Lns_Bart"), ("lns_loot", "232", "Lns_Loot"), ("lns_papr", "233", "Lns_Papr"),
        ("schm_pc_lens", "367", "Schm_PC_Lens"), ("optionspclens", "670", "OptionsPCLens"), ("saveloadpclens", "746", "SaveLoadPCLens"))
PARTS: tuple[Part, ...] = (
    *(Part(f"hardware.{i}", art, name, "lens", fill=art == "367") for i, art, name in LENS),
    Part("hardware.lens_ring", "", "", "lens_whole"),
    Part("hardware.lens_ring_filled", "", "", "lens_whole", fill=True),
    *(Part(f"hardware.hkslt{n}", str(172 + n), f"HKSlt{n}", "inset", n) for n in range(10)),
    *(Part(f"hardware.splslt{n + 1}", str(188 + n), f"SplSlt{n + 1}", "wood", n) for n in range(5)),
    *(Part(f"hardware.sp_plugged{n + 1}", str(628 + n), f"SP_Plugged{n + 1}", "plug", n) for n in range(5)),
    Part("hardware.portrait_highlight", "646", "Portrait_Highlight", "outline"),
    Part("hardware.portselect", "332", "PortSelect", "outline"),
    Part("hardware.rollertemplate", "314", "RollerTemplate", "roller"),
)
BY_ID = {p.ident: p for p in PARTS}
# ARC-UI-3189: the slots' wood and the plugs are cuts of the strip's own plane now (top_strip_build.py); `rule` never writes them again.
# ARC-UI-5838: the whole lens rings are made from the original's own light (lens_ring_build.py).
ELSEWHERE = {p.ident: "top_strip_build" for p in PARTS if p.family in ("wood", "plug")} | {p.ident: "lens_ring_build" for p in PARTS if p.family == "lens_whole"}
LENS_ARTS = tuple(p for p in PARTS if p.family == "lens")
LENS_BASE = 318                # a lens art's master square (89 units); the whole ring is LENS_BASE + 2 * LENS_PAD
LENS_WHOLE = (LENS_BASE + 2 * LENS_PAD, LENS_BASE + 2 * LENS_PAD)
RING_PAD = 30                  # master px of the whole ring parts (`hardware.lens_ring`, `_filled`) beyond the lens art's square: the shadow's canvas (5 grid steps; 378 px, 105 units, divisible at every baked step)
RING_WHOLE = (LENS_BASE + 2 * RING_PAD, LENS_BASE + 2 * RING_PAD)
INSET_ARTS = tuple(p for p in PARTS if p.family == "inset")
FAMILY_NOTE = {
    "lens_whole": "the whole lens ring: dark line and 3.05 px of gold in the original's colours (ARC-UI-4408), own shadow (ARC-UI-4388); the art's square plus 30 px each side; circle open or dark-filled",
    "lens": "the lens art's square with the ring of hardware.lens_ring on it (drop-in for the old art, cut where the old art cut it); no wood corners, circle open",
    "inset": "the hotkey slot's inset by rule from the ten slot arts: shadow top and left, light line bottom and right, the middle open for the strip's wood",
    "wood": "the maintain slot's wood: a crop of the strip's wood shaded by the original's smooth light (the slot is an opening in the strip art)",
    "plug": "the plug of a closed maintain slot: a crop of the strip's wood shaded by the original's smooth light",
    "outline": "a flat-colour selection frame by rule: every original pixel is a block of the master, lines crisp and exact",
    "roller": "the shaded roller by rule from the original's frame: smooth along its height, crisp across",
}


def coverage() -> dict[str, str]:
    """Part id -> how it is made (every part is made by rule, no Codex)."""
    return {p.ident: f"rule:{p.family}" for p in PARTS}


def provenance_of(part: str) -> str:
    return f"rule:hardware_kit:{part}"


def note_of(part: str) -> str:
    return f"{FAMILY_NOTE[BY_ID[part].family]}; hardware_kit.py, ARC-UI-3261, no Codex"


# --- shared helpers -----------------------------------------------------------------------------------------------------------------------

def load_manifest() -> dict:
    return json.loads(MANIFEST.read_text(encoding="utf-8"))


def master_of(part: str, manifest: dict | None = None) -> tuple[int, int]:
    manifest = manifest or load_manifest()
    for row in manifest["parts"]:
        if row["id"] == part:
            size = row.get("size")
            if not size:
                raise KitError(f"{part}: the manifest row has no size")
            return int(size[0]), int(size[1])
    raise KitError(f"{part} is not in the kit manifest")


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_frame(frames: Path, part: Part, frame: int = 0) -> pngio.Image:
    folder = frames / f"{part.art}-{part.name}"
    path = folder / f"f{frame}.png"
    if not path.is_file():
        raise KitError(f"{path} is missing (the census frames of the original, `local/steamwoven-ui/census/frames`)")
    return pngio.read(path)


def lum(r: float, g: float, b: float) -> float:
    return 0.299 * r + 0.587 * g + 0.114 * b


def clamp(v: float, lo: float, hi: float) -> float:
    return lo if v < lo else hi if v > hi else v


def box_blur(plane: list[float], w: int, h: int, radius: int) -> list[float]:
    """A separable box blur with clamped edges (a low-pass for a shading map)."""
    def one(src: list[float], stride: int, step: int, count: int, lines: int) -> list[float]:
        out = [0.0] * len(src)
        for line in range(lines):
            base = line * stride
            for i in range(count):
                lo, hi = max(0, i - radius), min(count - 1, i + radius)
                total = sum(src[base + j * step] for j in range(lo, hi + 1))
                out[base + i * step] = total / (hi - lo + 1)
        return out
    return one(one(plane, w, 1, w, h), 1, w, h, w)


# --- lens ring ----------------------------------------------------------------------------------------------------------------------------

def hole_of(image: pngio.Image) -> tuple[float, float, float]:
    """The centre and radius of the transparent circle of a lens art (the area of the open pixels is the circle's)."""
    pts = [(x, y) for y in range(image.h) for x in range(image.w) if image.pixel(x, y)[3] == 0]
    if len(pts) < 100:
        raise KitError("a lens art has no transparent circle")
    cx = sum(p[0] for p in pts) / len(pts) + 0.5
    cy = sum(p[1] for p in pts) / len(pts) + 0.5
    return cx, cy, math.sqrt(len(pts) / math.pi)


def bilinear(image: pngio.Image, x: float, y: float) -> list[float]:
    x -= 0.5
    y -= 0.5
    x0, y0 = int(math.floor(x)), int(math.floor(y))
    fx, fy = x - x0, y - y0
    out = [0.0, 0.0, 0.0]
    for dx, dy, w in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
        p = image.pixel(min(image.w - 1, max(0, x0 + dx)), min(image.h - 1, max(0, y0 + dy)))
        for c in range(3):
            out[c] += w * p[c]
    return out


def ring_centre(image: pngio.Image) -> tuple[float, float]:
    """The centre of a ring master: the centroid of its transparent pixels near the middle (the hole)."""
    pts = [(x, y) for y in range(image.h) for x in range(image.w) if image.pixel(x, y)[3] < 10 and math.hypot(x - image.w / 2, y - image.h / 2) < image.w * 0.3]
    if not pts:
        raise KitError("a brass ring master has no hole")
    return sum(p[0] for p in pts) / len(pts) + 0.5, sum(p[1] for p in pts) / len(pts) + 0.5


def unwrap(image: pngio.Image, first_row: int) -> list[list[list[float]]]:
    """The brass of a ring master unrolled along its circumference: for every pixel step round the circle at the band's middle, BRASS_ROWS colours from `first_row` px of radius outwards (bilinear)."""
    cx, cy = ring_centre(image)
    n = int(round(2 * math.pi * (first_row + BRASS_ROWS / 2)))
    strip = []
    for i in range(n):
        th = 2 * math.pi * i / n
        cos, sin = math.cos(th), math.sin(th)
        column = []
        for j in range(BRASS_ROWS):
            r = first_row + j + 0.5
            x, y = cx + r * cos, cy + r * sin
            if image.pixel(min(image.w - 1, max(0, int(x))), min(image.h - 1, max(0, int(y))))[3] < 250:   # the unrolled band must be brass all through: no hole, no soft rim
                raise KitError("the brass band of a ring master is not opaque brass all through: the band rows no longer fit the master")
            column.append(bilinear(image, x, y))
        strip.append(column)
    return strip


def grain_of(strip: list[list[list[float]]]) -> list[list[float]]:
    """The strip's detail: its luminance minus its slow light (a Gaussian, 3 px round the circle and 1.5 px across), so the grain is kept and the master's own shading is not."""
    n, rows = len(strip), len(strip[0])
    plane = [[lum(*c) for c in column] for column in strip]
    sigma = 3
    kernel = [(di, dj, math.exp(-(di * di) / (2 * sigma * sigma)) * math.exp(-(dj * dj) / (2 * 1.5 ** 2))) for di in range(-2 * sigma, 2 * sigma + 1) for dj in range(-2, 3)]
    out = []
    for i in range(n):
        row = []
        for j in range(rows):
            acc = total = 0.0
            for di, dj, w in kernel:
                if 0 <= j + dj < rows:
                    acc += w * plane[(i + di) % n][j + dj]
                    total += w
            row.append(plane[i][j] - acc / total)
        out.append(row)
    return out


def brass_material(local: Path, sources: tuple[tuple[str, int, str], ...] = BRASS_SOURCES) -> dict:
    """The ring's grain (the two rings' details end to end, longer than the lens ring's circumference, so nothing repeats) and its body tone (the mean colour of the two bands). `local` is the kit's local root; every
    source is the pinned file (`BRASS_SOURCES`)."""
    grain, tones, hashes = [], [], {}
    for name, first_row, pinned in sources:
        path = local / name
        if not path.is_file():
            raise KitError(f"{path} is missing: the approved brass of the kit (#3259 HUD rings, #3260 socket rings) the lens ring's grain is taken from")
        found = sha256_file(path)
        if found != pinned:
            raise KitError(f"{path} is not the pinned brass (sha256 {found[:12]}, expected {pinned[:12]}): the accepted lens ring cannot be rebuilt from it")
        strip = unwrap(pngio.read(path), first_row)
        grain += grain_of(strip)
        count = len(strip) * BRASS_ROWS
        tones.append([sum(c[k] for column in strip for c in column) / count for k in range(3)])
        hashes[name] = found
    tone = [sum(t[k] for t in tones) / len(tones) for k in range(3)]
    return {"grain": grain, "tone": tone, "sha256": hashes}


def angle_gap(a: float, b: float) -> float:
    return (a - b + 180.0) % 360.0 - 180.0


def smoothstep(lo: float, hi: float, x: float) -> float:
    t = clamp((x - lo) / (hi - lo), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def ring_light(th: float) -> tuple[float, float, float]:
    """The brass at angle `th` (degrees, image coordinates: the top left is 225) at its brightest, from RING_LIGHT: smooth between the keyframes and closed round the circle."""
    th %= 360.0
    for i, (angle, colour) in enumerate(RING_LIGHT):
        following, next_colour = RING_LIGHT[(i + 1) % len(RING_LIGHT)]
        span = (following - angle) % 360.0
        if (th - angle) % 360.0 <= span:
            t = smoothstep(0.0, 1.0, ((th - angle) % 360.0) / span)
            return tuple(colour[k] + (next_colour[k] - colour[k]) * t for k in range(3))
    raise KitError("RING_LIGHT does not close the circle")


def ring_colour(th: float, rho: float) -> list[float]:
    """The band's colour at angle `th` and `rho` (0 next to the dark line, 1 the outer edge): the angle's brightest brass times the cross-section (RING_PROFILE); the flanks turn from the peak's colour to gold as they darken."""
    level = RING_PROFILE[-1][1]
    for (x0, y0), (x1, y1) in zip(RING_PROFILE, RING_PROFILE[1:]):
        if rho <= x1:
            level = y0 + (y1 - y0) * clamp((rho - x0) / (x1 - x0), 0.0, 1.0)
            break
    peak = ring_light(th)
    gold = lum(*peak)
    warm = clamp((1 - level) * RING_FLANK_WARMTH, 0.0, 1.0)
    colour = [(peak[k] + (min(255.0, gold * RING_FLANK_HUE[k]) - peak[k]) * warm) * level for k in range(3)]
    angle, spread, where, width, glint = RING_GLINT
    w = math.exp(-(angle_gap(th, angle) / spread) ** 2 - ((rho - where) / width) ** 2)
    return [colour[k] + (glint[k] - colour[k]) * w for k in range(3)]


def by_quadrant(th: float, values: tuple[float, ...]) -> float:
    """The value at angle `th`: `values` at the middles of the quarters (45, 135, 225, 315 degrees), smooth between them."""
    at = ((th - 45.0) % 360.0) / 90.0
    i = int(at) % 4
    t = smoothstep(0.0, 1.0, at - int(at))
    return values[i] + (values[(i + 1) % 4] - values[i]) * t


def grain_table(middle: float, stride: tuple[float, ...]) -> list[float]:
    """Where on the strip each angle of the ring is (entry i at i / GRAIN_STEPS degrees, texels): the stride integrated round the circle of radius `middle` master px. The stride changes with the angle, so multiplying it by the angle
    would run backwards where it falls and replay the grain mirrored, as radial streaks."""
    step = math.radians(1.0 / GRAIN_STEPS) * middle
    table = [0.0]
    for i in range(360 * GRAIN_STEPS):
        table.append(table[-1] + by_quadrant((i + 0.5) / GRAIN_STEPS, stride) * step)
    return table


def grain_index(th: float, table: list[float]) -> float:
    """The strip position at angle `th` (degrees, 0..360), linear between the table's entries."""
    at = th * GRAIN_STEPS
    i = min(int(at), len(table) - 2)
    return table[i] + (table[i + 1] - table[i]) * (at - i)


def line_colour(th: float) -> list[float]:
    """The dark line between the opening and the band: black at the top left, a dim brown at the bottom (the original's bounce light)."""
    w = math.exp(-(angle_gap(th, 90) / 55) ** 2)
    return [RING_LINE_DARK[k] + (RING_LINE_BOUNCE[k] - RING_LINE_DARK[k]) * w for k in range(3)]


EDGE_SAMPLES = 8   # sub-samples per side of an edge pixel's footprint (64 per pixel)
EDGE_REACH = 1.0   # the footprint reaches this far (master px) from the pixel's centre: a tent of 2 px, so the analytic edge fades over about 1.5 px instead of stepping


def edge_coverage(dx: float, dy: float, dist: float, inner: float, outer: float) -> tuple[float, float]:
    """The share of a master pixel (centre at dx, dy from the ring's centre, `dist` away) inside the circle and inside the band: the analytic edges filtered with a tent (sub-pixel coverage), so the inner and the outer edge fade without a stair."""
    margin = EDGE_REACH * 1.5
    if dist < inner - margin:
        return 1.0, 0.0
    if inner + margin < dist < outer - margin:
        return 0.0, 1.0
    if dist > outer + margin:
        return 0.0, 0.0
    n = EDGE_SAMPLES
    a_in = a_ring = total = 0.0
    for j in range(n):
        oy = (j + 0.5) / n * 2 - 1
        wy = 1 - abs(oy)
        y = dy + oy * EDGE_REACH
        for i in range(n):
            ox = (i + 0.5) / n * 2 - 1
            weight = wy * (1 - abs(ox))
            q = math.hypot(dx + ox * EDGE_REACH, y)
            total += weight
            if q < inner:
                a_in += weight
            elif q <= outer:
                a_ring += weight
    return a_in / total, a_ring / total


def render_ring(radius: float, material: dict, size: tuple[int, int], fill: tuple[int, int, int] | None = None, pad: int = LENS_PAD, quadrants: tuple[float, ...] | None = None) -> pngio.Image:
    """The ring at the master size: the lens art's square (`size` minus `pad` on every side) with `pad` master px added all round, so the ring is drawn whole (the old art clipped it where the circle touches its edge). The shape is
    analytic: a dark line of RING_LINE original px outside the circle of `radius` original px and a gold band of RING_WIDTH outside it, anti-aliased, centred on the canvas; the gold's colour is the original's by angle
    (`ring_colour`) with the grain of the kit's approved brass.
    A fill colour makes the circle's inside opaque (art 367). `quadrants` replaces GRAIN_QUADRANTS (all zero draws the ring without its grain)."""
    strength = GRAIN_QUADRANTS if quadrants is None else quadrants
    w, h = size
    s = (w - 2 * pad) / (2 * radius)            # master px per original px (the art's square is the circle's diameter)
    if len(material["grain"]) < 2 * math.pi * (radius + RING_LINE + RING_WIDTH / 2) * s:
        raise KitError("the brass grain is shorter than the lens ring's circumference: it would repeat with a seam")
    cx, cy = w / 2.0, h / 2.0
    grain, tone = material["grain"], material["tone"]
    rows, count = BRASS_ROWS, len(grain)
    middle = (radius + RING_LINE + RING_WIDTH / 2) * s
    tone_light = lum(*tone)
    along = grain_table(middle, GRAIN_STRIDE)
    out = pngio.Image.blank(w, h)
    inner, outer = radius * s, (radius + RING_LINE + RING_WIDTH) * s     # the ring's edges, master px from the centre
    for my in range(h):
        for mx in range(w):
            dx, dy = mx + 0.5 - cx, my + 0.5 - cy
            dist = math.hypot(dx, dy)
            if dist > outer + 2.0 and fill is None:
                continue
            a_in, a_ring = edge_coverage(dx, dy, dist, inner, outer)
            if a_ring <= 0 and (fill is None or a_in <= 0):
                continue
            r = g = b = 0.0
            if a_ring > 0:
                d = (dist - inner) / s                  # original px beyond the circle's edge (negative inside)
                th = (math.degrees(math.atan2(dy, dx)) + 360.0) % 360.0
                rho = clamp((d - RING_LINE) / RING_WIDTH, 0.0, 1.0)   # an edge pixel takes the colour of the band's edge row
                colour = ring_colour(th, rho)
                row = int(GRAIN_ROWS[0] + (GRAIN_ROWS[1] - GRAIN_ROWS[0]) * rho + 0.5)
                g = GRAIN_CLIP * math.tanh(grain[(int(grain_index(th, along)) + GRAIN_SHIFT) % count][min(rows - 1, row)] / GRAIN_CLIP)
                k = GRAIN_LIMIT * math.tanh(by_quadrant(th, strength) * g / GRAIN_LIMIT) * smoothstep(0.0, GRAIN_FADE, rho) * smoothstep(0.0, GRAIN_FADE, 1.0 - rho)
                gold = smoothstep(RING_LINE - LINE_SOFT, RING_LINE + LINE_SOFT, d)
                dark = line_colour(th)
                r, g, b = (clamp(dark[n] + (colour[n] + k - dark[n]) * gold, 0.0, 255.0) for n in range(3))
            alpha = a_ring
            if fill is not None and a_in > 0:           # the pixel's inside part is the fill: ring and fill share the pixel in straight (not premultiplied) colour
                alpha = a_ring + a_in
                r = (r * a_ring + fill[0] * a_in) / alpha
                g = (g * a_ring + fill[1] * a_in) / alpha
                b = (b * a_ring + fill[2] * a_in) / alpha
            i = (my * w + mx) * 4
            out.data[i:i + 4] = bytes((int(round(r)), int(round(g)), int(round(b)), int(round(alpha * 255))))
    return out


def ring_shadow_alpha(dx: float, dy: float, dist: float, inner: float, outer: float, scale: float, shadow: tuple[float, float, float, float]) -> float:
    """The alpha of the ring's black shadow at the master pixel (dx, dy from the ring's centre, `dist` away): the disc of the ring's outer edge shifted by (dx, dy) original px, its edge a Gaussian of sigma original px
    (the normal distribution function of the distance from the shifted edge), scaled by the strength; none in the opening (up to RING_SHADOW_CLEAR master px outside its edge)."""
    sx, sy, sigma, strength = shadow
    if dist <= inner + RING_SHADOW_CLEAR:
        return 0.0
    rho = math.hypot(dx - sx * scale, dy - sy * scale)
    z = (outer - rho) / (max(sigma, 0.05) * scale)
    if z < -4.0:
        return 0.0
    return strength * 0.5 * math.erfc(-z / math.sqrt(2.0))


def with_shadow(ring: pngio.Image, radius: float, size: tuple[int, int] = RING_WHOLE, shadow: tuple[float, float, float, float] = (RING_SHADOW_DX, RING_SHADOW_DY, RING_SHADOW_SIGMA, RING_SHADOW_STRENGTH)) -> pngio.Image:
    """A ring-only picture (`render_ring` at LENS_WHOLE, the circle of `radius` original px open) on the canvas `size`, centred, with the ring's black shadow under the brass: one picture, the part's. The brass pixels are the ring's own
    (the shadow is added under them, straight colour of the pair); outside the ring and its shadow the picture is clear."""
    w, h = size
    if (w - ring.w) % 2 or (h - ring.h) % 2 or w < ring.w or h < ring.h:
        raise KitError(f"a ring of {ring.w}x{ring.h} does not centre on a canvas of {w}x{h}")
    ex, ey = (w - ring.w) // 2, (h - ring.h) // 2
    s = (ring.w - 2 * LENS_PAD) / (2 * radius)             # master px per original px
    inner, outer = radius * s, (radius + RING_LINE + RING_WIDTH) * s
    out = pngio.Image.blank(w, h)
    for my in range(h):
        for mx in range(w):
            dx, dy = mx + 0.5 - w / 2.0, my + 0.5 - h / 2.0
            shade = ring_shadow_alpha(dx, dy, math.hypot(dx, dy), inner, outer, s, shadow)
            rx, ry = mx - ex, my - ey
            r = g = b = 0
            a = 0
            if 0 <= rx < ring.w and 0 <= ry < ring.h:
                r, g, b, a = ring.pixel(rx, ry)
            if shade <= 0 and not a:
                continue
            alpha = a / 255.0
            total = alpha + shade * (1 - alpha)
            k = alpha / total if total else 0.0
            i = (my * w + mx) * 4
            out.data[i:i + 4] = bytes((int(round(r * k)), int(round(g * k)), int(round(b * k)), int(round(total * 255))))
    return out


# --- slot inset ---------------------------------------------------------------------------------------------------------------------------

def normalised_mean(images: list[pngio.Image]) -> list[tuple[float, float, float]]:
    """The mean of the slot arts, each scaled by its own wood (the mean luminance of its middle third) so the ten woods cancel."""
    w, h = images[0].w, images[0].h
    lo_x, hi_x, lo_y, hi_y = w // 3, 2 * w // 3, h // 3, 2 * h // 3
    scales = []
    for image in images:
        total = sum(lum(*image.pixel(x, y)[:3]) for y in range(lo_y, hi_y) for x in range(lo_x, hi_x)) / ((hi_x - lo_x) * (hi_y - lo_y))
        scales.append(total)
    ref = sum(scales) / len(scales)
    out = []
    for y in range(h):
        for x in range(w):
            acc = [0.0, 0.0, 0.0]
            for image, scale in zip(images, scales):
                p = image.pixel(x, y)
                for c in range(3):
                    acc[c] += p[c] * ref / scale
            out.append((acc[0] / len(images), acc[1] / len(images), acc[2] / len(images)))
    return out


def inset_layer(images: list[pngio.Image]) -> pngio.Image:
    """The slot inset at the arts' own size: shadow as black with alpha, the edge lines opaque, the middle open. Rows are compared with the wood of their own row (the strip's wood is lit from below), the shadow zone being
    the top and the left (up to a third of the art), the lines the first row, the last row and the last column."""
    w, h = images[0].w, images[0].h
    if w != h or w < 16:
        raise KitError("a slot art is a square of at least 16 px")
    mean = normalised_mean(images)
    mid = w // 3, 2 * w // 3
    wood_rows = []
    for y in range(h):
        row = [lum(*mean[y * w + x]) for x in range(mid[0] + 1, w - 2)]
        wood_rows.append(sum(row) / len(row))
    shadow_end = max(5, int(round(w * 0.30)))   # the shadow zone: the first rows and columns after the first (to about 9 px of 32)
    top_wood = wood_rows[shadow_end + 2]
    out = pngio.Image.blank(w, h)
    for y in range(h):
        for x in range(w):
            r, g, b = mean[y * w + x]
            line = y == 0 or y == h - 1 or x == w - 1
            if line:
                out.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((int(clamp(r, 0, 255)), int(clamp(g, 0, 255)), int(clamp(b, 0, 255)), 255))
                continue
            if x == 0 or (x > shadow_end + 2 and y > shadow_end + 2):
                continue
            wood = wood_rows[y] if y > shadow_end + 2 else top_wood
            ratio = lum(r, g, b) / wood if wood > 1e-6 else 1.0
            alpha = clamp(1.0 - ratio, 0.0, 0.85)
            if alpha > 0.01:
                out.data[(y * w + x) * 4:(y * w + x) * 4 + 4] = bytes((0, 0, 0, int(round(alpha * 255))))
    return out


# --- wood tiles ---------------------------------------------------------------------------------------------------------------------------

def flipped(image: pngio.Image, flip_x: bool, flip_y: bool) -> pngio.Image:
    out = pngio.Image.blank(image.w, image.h)
    for y in range(image.h):
        sy = image.h - 1 - y if flip_y else y
        for x in range(image.w):
            sx = image.w - 1 - x if flip_x else x
            i, j = (y * image.w + x) * 4, (sy * image.w + sx) * 4
            out.data[i:i + 4] = image.data[j:j + 4]
    return out


def strip_wood(strip: pngio.Image, index: int, size: int) -> pngio.Image:
    """A `size` x `size` tile of the strip's own wood for slot `index` (a cut of the plain area, a flip)."""
    margin = WOOD_SIZE - size
    fx, fy = WOOD_CUTS[index % len(WOOD_CUTS)]
    x0, y0 = WOOD_AREA[0] + int(round(margin * fx)), WOOD_AREA[1] + int(round(margin * fy))
    tile = strip.crop(x0, y0, size, size)
    if any(a != 255 for a in tile.data[3::4]):
        raise KitError(f"the strip's wood at ({x0}, {y0}) is not opaque: the wood area changed with the strip")
    return flipped(tile, *WOOD_FLIPS[index % len(WOOD_FLIPS)])


def light_map(original: pngio.Image, size: tuple[int, int]) -> list[float]:
    """The original's smooth light: its low-pass luminance over its mean, bilinear to the master size (grain and noise stay out)."""
    w, h = original.w, original.h
    plane = [lum(*original.pixel(x, y)[:3]) for y in range(h) for x in range(w)]
    low = box_blur(plane, w, h, 2)
    mean = sum(low) / len(low)
    ratio = [v / mean for v in low]
    out = []
    for my in range(size[1]):
        fy = clamp((my + 0.5) * h / size[1] - 0.5, 0.0, h - 1.0)
        y0 = int(fy)
        y1 = min(h - 1, y0 + 1)
        wy = fy - y0
        for mx in range(size[0]):
            fx = clamp((mx + 0.5) * w / size[0] - 0.5, 0.0, w - 1.0)
            x0 = int(fx)
            x1 = min(w - 1, x0 + 1)
            wx = fx - x0
            top = ratio[y0 * w + x0] * (1 - wx) + ratio[y0 * w + x1] * wx
            bottom = ratio[y1 * w + x0] * (1 - wx) + ratio[y1 * w + x1] * wx
            out.append(top * (1 - wy) + bottom * wy)
    return out


def shaded_wood(tile: pngio.Image, original: pngio.Image) -> pngio.Image:
    """The strip's wood in the original art's tone (each channel's mean the original's) and under the original's smooth light."""
    shade = light_map(original, (tile.w, tile.h))
    n = tile.w * tile.h
    tone = [(sum(original.data[c::4]) / (original.w * original.h)) / max(1.0, sum(tile.data[c:n * 4:4]) / n) for c in range(3)]
    out = pngio.Image.blank(tile.w, tile.h)
    for i, s in enumerate(shade):
        p = tile.data[i * 4:i * 4 + 4]
        out.data[i * 4:i * 4 + 4] = bytes((int(clamp(p[0] * tone[0] * s, 0, 255)), int(clamp(p[1] * tone[1] * s, 0, 255)), int(clamp(p[2] * tone[2] * s, 0, 255)), p[3]))
    return out


# --- flat frames and the roller -------------------------------------------------------------------------------------------------------------

def blocks(original: pngio.Image, size: tuple[int, int]) -> pngio.Image:
    """Every original pixel is a block of the master (nearest): the crisp lines of a flat-colour frame stay exact."""
    w, h = size
    out = pngio.Image.blank(w, h)
    for my in range(h):
        sy = min(original.h - 1, int((my + 0.5) * original.h / h))
        for mx in range(w):
            sx = min(original.w - 1, int((mx + 0.5) * original.w / w))
            i, j = (my * w + mx) * 4, (sy * original.w + sx) * 4
            out.data[i:i + 4] = original.data[j:j + 4]
    return out


def roller(original: pngio.Image, size: tuple[int, int]) -> pngio.Image:
    """The roller's shading runs along its height: smooth that way (a cylinder), and blocks across it so the grooves and the highlight stay crisp lines."""
    tall = fit.resample_image(original, (0, 0, original.w, original.h), original.w, size[1])
    return blocks(tall, size)


# --- the parts ----------------------------------------------------------------------------------------------------------------------------

def build_part(part: Part, frames: Path, masters: Path, size: tuple[int, int], cache: dict) -> tuple[pngio.Image, dict]:
    """The master of one part and what the record says about it. `cache` shares the ring table and the inset among the parts of a family."""
    if part.family in ("lens", "lens_whole"):
        if "brass" not in cache:
            cache["brass"] = brass_material(masters.parent)
            cache["hole"] = hole_of(read_frame(frames, LENS_ARTS[0]))
        own = part.family == "lens" and not part.fill     # a filled art (367) has no open circle: its centre is the first art's
        art_of_shape = read_frame(frames, part if own else LENS_ARTS[0])
        cx, cy, _ = hole_of(art_of_shape) if own else cache["hole"]
        if abs(cx - art_of_shape.w / 2) > 0.6 or abs(cy - art_of_shape.h / 2) > 0.6:
            raise KitError(f"{part.ident}: the lens circle is not centred in its art (centre {cx:.1f}, {cy:.1f} of {art_of_shape.w}x{art_of_shape.h}); the ring is drawn on the canvas centre")
        fill = None
        if part.fill:
            source = part if part.art else BY_ID["hardware.schm_pc_lens"]
            original = read_frame(frames, source)
            r, g, b, a = original.pixel(original.w // 2, original.h // 2)
            if a != 255:
                raise KitError(f"{part.ident}: the original's fill is not opaque")
            fill = (r, g, b)
        radius = cache["hole"][2]
        if part.family == "lens_whole":     # the whole ring carries its shadow (ARC-UI-4388); the drop-in rows below are the art's square, ring only
            image = with_shadow(render_ring(radius, cache["brass"], LENS_WHOLE, fill), radius)
            cache.setdefault("smooth", {})[part.ident] = with_shadow(render_ring(radius, cache["brass"], LENS_WHOLE, fill, quadrants=(0.0, 0.0, 0.0, 0.0)), radius)
        else:
            image = render_ring(radius, cache["brass"], LENS_WHOLE, fill).crop(LENS_PAD, LENS_PAD, LENS_BASE, LENS_BASE)
        return image, {"circle_radius": round(radius, 2), "fill": list(fill) if fill else None, "pad": RING_PAD if part.family == "lens_whole" else LENS_PAD, "ring_width": RING_WIDTH, "ring_line": RING_LINE,
                       "shadow": {"dx": RING_SHADOW_DX, "dy": RING_SHADOW_DY, "sigma": RING_SHADOW_SIGMA, "strength": RING_SHADOW_STRENGTH} if part.family == "lens_whole" else None, "brass_rows": BRASS_ROWS,
                       "grain": {"quadrants": GRAIN_QUADRANTS, "clip": GRAIN_CLIP, "rows": GRAIN_ROWS, "fade": GRAIN_FADE, "stride": GRAIN_STRIDE, "shift": GRAIN_SHIFT, "limit": GRAIN_LIMIT},
                       "step_grain": STEP_GRAIN if part.family == "lens_whole" else None, "brass_sources": [list(x[:2]) for x in BRASS_SOURCES], "brass_sha256": cache["brass"]["sha256"], "shape_from": f"{LENS_ARTS[0].art}-{LENS_ARTS[0].name}/f0 (the circle)"}
    if part.family == "inset":
        if "inset" not in cache:
            cache["inset"] = inset_layer([read_frame(frames, p) for p in INSET_ARTS])
        layer = cache["inset"]
        return fit.resample_image(layer, (0, 0, layer.w, layer.h), size[0], size[1]), {"pooled_arts": [p.art for p in INSET_ARTS]}
    if part.family in ("wood", "plug"):
        if "strip" not in cache:
            path = masters / "board.inttop.png"
            if not path.is_file():
                raise KitError(f"{path} is missing: the strip master the wood is cut from")
            cache["strip"] = pngio.read(path)
            cache["strip_sha"] = sha256_file(path)
        tile = strip_wood(cache["strip"], part.index, size[0])
        original = read_frame(frames, part)
        return shaded_wood(tile, original), {"wood_source": ["board.inttop", *WOOD_AREA, WOOD_SIZE], "cut": list(WOOD_CUTS[part.index % len(WOOD_CUTS)]), "flip": list(WOOD_FLIPS[part.index % len(WOOD_FLIPS)]),
                                              "strip_sha256": cache["strip_sha"]}
    original = read_frame(frames, part)
    if part.family == "outline":
        return blocks(original, size), {"mode": "blocks"}
    if part.family == "roller":
        return roller(original, size), {"mode": "smooth along the cylinder, blocks across it"}
    raise KitError(f"unknown family {part.family}")


def step_picture(master: pngio.Image, smooth: pngio.Image, step: str, gains: tuple[float, ...] | None = None) -> pngio.Image:
    """The whole ring at a reduced step (ARC-UI-4405): the area average of `master` with its grain, the difference to the average of `smooth` (the same ring without grain), multiplied by the step's STEP_GRAIN. Only the colour of
    drawn pixels changes, and only where the grain is: the alpha, so the ring's shape, shadow and centre, is the area average's own."""
    gains = STEP_GRAIN[step] if gains is None else gains
    out, flat = bake.resample(master, step), bake.resample(smooth, step)
    cx, cy = out.w / 2.0, out.h / 2.0
    for y in range(out.h):
        for x in range(out.w):
            i = (y * out.w + x) * 4
            if out.data[i:i + 3] == flat.data[i:i + 3] or not out.data[i + 3]:
                continue
            gain = by_quadrant((math.degrees(math.atan2(y + 0.5 - cy, x + 0.5 - cx)) + 360.0) % 360.0, gains)
            for c in range(3):
                out.data[i + c] = int(round(clamp(flat.data[i + c] + gain * (out.data[i + c] - flat.data[i + c]), 0.0, 255.0)))
    return out


def step_pictures(part: Part, master: pngio.Image, cache: dict) -> dict[str, pngio.Image]:
    """The part's own pictures of the reduced steps: the whole lens rings' only (`build_part` leaves their ring without grain in `cache`)."""
    if part.family != "lens_whole":
        return {}
    smooth = cache["smooth"][part.ident]
    return {step: step_picture(master, smooth, step) for step in STEP_GRAIN}


def gates(part: Part, image: pngio.Image, size: tuple[int, int]) -> list[str]:
    """The checks of a rule master: the size is the manifest's and on the grid, the part is not empty, a solid detail has no see-through pixel inside it (an opaque detail's alpha is 255 where all its
    neighbours are drawn), and the pixels of a translucent part stay a thin edge."""
    failures = []
    if (image.w, image.h) != size:
        failures.append(f"size {image.w}x{image.h} is not the manifest's {size[0]}x{size[1]}")
    if size[0] % GRID or size[1] % GRID:
        failures.append(f"size {size[0]}x{size[1]} is not on the {GRID} px grid")
    alpha = image.data[3::4]
    drawn = sum(1 for a in alpha if a)
    if drawn < 0.001 * len(alpha):
        failures.append("the part is empty")
    if part.family in ("lens", "lens_whole", "outline", "roller", "wood", "plug"):
        w, h = image.w, image.h
        hollow = 0
        for y in range(1, h - 1):
            for x in range(1, w - 1):
                a = alpha[y * w + x]
                if 0 < a < 250 and all(alpha[(y + dy) * w + x + dx] for dy in (-1, 0, 1) for dx in (-1, 0, 1)) and image.pixel(x, y)[:3] != (0, 0, 0):   # the ring's black shadow is translucent by design
                    hollow += 1
        limit = 0.30 if part.family.startswith("lens") else 0.0   # a lens's soft edges (the inner anti-alias, the outer fade) are translucent by design, a flat detail's are not inside it
        if drawn and hollow > limit * drawn:
            failures.append(f"{hollow} translucent pixels inside a solid detail (the detail must be opaque)")
        if part.family in ("wood", "plug") and any(a != 255 for a in alpha):
            failures.append("a wood tile is opaque")
    return failures


def provenance_record(part: Part, frames: Path, extra: dict, size: tuple[int, int], blob: bytes) -> dict:
    sources = {}
    arts = list(extra.get("pooled_arts") or ([part.art] if part.art else []))
    if part.family in ("lens", "lens_whole"):          # the circle comes from the first lens art, the filled look from art 367
        arts += [a for a in [LENS_ARTS[0].art] + ([BY_ID["hardware.schm_pc_lens"].art] if part.fill else []) if a not in arts]
    names = {p.art: p.name for p in PARTS}
    for art in arts:
        path = frames / f"{art}-{names[art]}" / "f0.png"
        sources[f"{art}-{names[art]}/f0"] = sha256_file(path)
    return {"part": part.ident, "rule": "hardware_kit", "family": part.family, "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(), "source": f"{part.art}-{part.name}/f0" if part.art else f"{LENS_ARTS[0].art}-{LENS_ARTS[0].name}/f0 (the circle) and the kit's brass rings",
            "sources_sha256": sources, **extra, "image_size": list(size), "image_sha256": hashlib.sha256(blob).hexdigest(), "run_by": "agent"}


def cmd_plan(args: argparse.Namespace) -> int:
    manifest = load_manifest()
    rows = {r["id"]: r for r in manifest["parts"]}
    for part in PARTS:
        row = rows.get(part.ident)
        print(f"{part.ident:34} art {part.art:>3} {part.family:10} {'x'.join(map(str, row['size'])) if row and row['size'] else 'open' if row else 'NO ROW'}")
    missing = [p.ident for p in PARTS if p.ident not in rows]
    print(f"HARDWARE KIT plan: {len(PARTS)} parts" + (f", rows missing: {missing}" if missing else ""))
    return 1 if missing else 0


def cmd_rule(args: argparse.Namespace) -> int:
    global RING_WIDTH
    if args.ring_width is not None:        # ARC-UI-3296: a trial of the lens ring's band width (original px; the inner edge stays on the lens circle); the kit's own width is RING_WIDTH
        if not 1.0 <= args.ring_width <= RING_WIDTH_MAX:
            raise KitError(f"--ring-width {args.ring_width}: from 1 up to {RING_WIDTH_MAX} original px (the part's canvas holds a band of that width at most)")
        RING_WIDTH = args.ring_width
    local = args.local_root
    frames = args.frames or local / "census" / "frames"
    masters = local / "masters"
    manifest = load_manifest()
    only = {x for x in (args.only or "").split(",") if x}
    cache: dict = {}
    done = 0
    for part in PARTS:
        if only and part.ident not in only:
            continue
        if part.ident in ELSEWHERE:
            print(f"{part.ident}: made by {ELSEWHERE[part.ident]}.py, not here")
            continue
        size = RING_WHOLE if part.family == "lens_whole" else master_of(part.ident, manifest)
        image, extra = build_part(part, frames, masters, size, cache)
        failures = gates(part, image, size)
        if failures:
            raise KitError(f"{part.ident}: " + "; ".join(failures))
        blob = pngio.encode(image)
        print(f"{part.ident}: {size[0]}x{size[1]} ({part.family}) {sha256_hex_short(blob)}")
        if not args.dry_run:
            target = masters / f"{part.ident}.png"
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(blob)
            for step, picture in step_pictures(part, image, cache).items():
                bake.write_step_picture(masters, step, part.ident, picture, bake.sha256(blob))
            record = provenance_record(part, frames, extra, size, blob)
            (local / "provenance" / "rule").mkdir(parents=True, exist_ok=True)
            (local / "provenance" / "rule" / f"{part.ident}.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
        done += 1
    print(f"HARDWARE KIT rule PASS: {done} part(s)" + (" (dry run, nothing written)" if args.dry_run else ""))
    return 0


def sha256_hex_short(blob: bytes) -> str:
    return hashlib.sha256(blob).hexdigest()[:12]


# --- the composite ------------------------------------------------------------------------------------------------------------------------

def run(cmd: list[str]) -> None:
    subprocess.run(cmd, check=True)


def cmd_sheet(args: argparse.Namespace) -> int:
    """The before / after composite: per family the ORIGINAL art (its own pixels, nearest) over the KIT part on the same surface (the strip's own wood), at one zoom."""
    local = args.local_root
    frames = args.frames or local / "census" / "frames"
    masters = local / "masters"
    if shutil.which("magick") is None:
        raise KitError("ImageMagick (magick) is needed for the composite")
    zoom = args.zoom
    work = Path(tempfile.mkdtemp(prefix="hardware-sheet-"))
    try:
        strip = masters / "board.inttop.png"
        wood = work / "wood.png"
        run(["magick", str(strip), "-crop", "126x126+878+12", "+repage", str(wood)])
        sets = (("Lens ring drop-in rows (the art's own square: no wood corners, the circle open, the ring a dark line and a gold band of 3.05 px; the whole 378 px ring with its shadow is hardware.lens_ring)", ["hardware.pcwincvr", "hardware.lns_loot", "hardware.optionspclens", "hardware.schm_pc_lens"], 318),
                ("Hotkey slot insets (the strip's wood shows through the middle)", ["hardware.hkslt0", "hardware.hkslt5"], 114),
                ("Maintain slot wood and plugs (top strip)", ["hardware.splslt1", "hardware.splslt3", "hardware.sp_plugged1", "hardware.sp_plugged4"], 126),
                ("Selection frames and roller", ["hardware.portrait_highlight", "hardware.portselect", "hardware.rollertemplate"], 240))
        rows = []
        for title, ids, cell in sets:
            side = int(cell * zoom / 3.6)
            columns = []
            for ident in ids:
                part = BY_ID[ident]
                original = work / f"{ident}-o.png"
                pngio.write(original, read_frame(frames, part))
                master = masters / f"{ident}.png"
                if not master.is_file():
                    raise KitError(f"{master} is missing: run `rule` first")
                for tag, src, nearest in (("o", original, True), ("k", master, False)):
                    out = work / f"{ident}-{tag}-cell.png"
                    # the original sits on its own pixels; the kit part over the strip's wood (a lens or an inset has nothing of its own behind it)
                    if tag == "o":
                        run(["magick", "-size", f"{side}x{side}", "xc:#606060", "(", str(src), "-filter", "point", "-resize", f"{side}x{side}!", ")", "-composite", str(out)])
                    else:
                        base = ["magick", "-size", f"{side}x{side}", "xc:#606060"] if part.family not in ("inset", "lens") else ["magick", str(wood), "-filter", "Lanczos", "-resize", f"{side}x{side}!"]
                        flt = "point" if part.family in ("outline", "roller") else "Lanczos"
                        run([*base, "(", str(src), "-filter", flt, "-resize", f"{side}x{side}!", ")", "-composite", str(out)])
                column = work / f"{ident}-col.png"
                run(["magick", str(work / f"{ident}-o-cell.png"), str(work / f"{ident}-k-cell.png"), "-background", "#202020", "-splice", "0x6", "-append", str(column)])
                columns.append(column)
            row = work / f"row-{len(rows)}.png"
            run(["magick", *columns, "-background", "#202020", "-splice", "6x0", "+append", str(row)])
            head = work / f"head-{len(rows)}.png"
            run(["magick", "-size", f"{max(900, side * len(ids))}x30", "xc:#303030", "-font", LABEL_FONT, "-fill", "white", "-pointsize", "17", "-gravity", "west", "-annotate", "+8+0", title, str(head)])
            rows.append((head, row))
        pieces = []
        for head, row in rows:
            pieces += [str(head), str(row)]
        run(["magick", *pieces, "-background", "#202020", "-gravity", "west", "-append", str(work / "sheet.png")])
        title = work / "title.png"
        run(["magick", "-size", "1500x38", "xc:#202020", "-font", LABEL_FONT, "-fill", "white", "-pointsize", "20", "-gravity", "west", "-annotate", "+8+0",
             "ARC-UI-3261, B-HARDWARE slice 3: top of each pair = ORIGINAL art (its own pixels), bottom = KIT part (on the strip's wood where it has nothing behind it)", str(title)])
        run(["magick", str(title), str(work / "sheet.png"), "-background", "#202020", "-append", str(args.out)])
    finally:
        shutil.rmtree(work, ignore_errors=True)
    print(f"HARDWARE KIT sheet PASS: {args.out}")
    return 0


def cmd_shadow(args: argparse.Namespace) -> int:
    """ARC-UI-4388: puts the ring's shadow under the two whole rings of a masters folder that holds them ring-only (354 x 354, the accepted ones of ARC-UI-3296) and writes the 378 x 378 parts to --out (default: the folder itself)."""
    local = args.local_root
    frames = args.frames or local / "census" / "frames"
    masters = local / "masters"
    out = args.out or masters
    radius = hole_of(read_frame(frames, LENS_ARTS[0]))[2]
    for part in (BY_ID["hardware.lens_ring"], BY_ID["hardware.lens_ring_filled"]):
        ring = pngio.read(masters / f"{part.ident}.png")
        if (ring.w, ring.h) != LENS_WHOLE:
            raise KitError(f"{part.ident}: {ring.w}x{ring.h}, a ring-only master of {LENS_WHOLE[0]}x{LENS_WHOLE[1]} is expected (one that already holds its shadow is {RING_WHOLE[0]}x{RING_WHOLE[1]})")
        image = with_shadow(ring, radius)
        failures = gates(part, image, RING_WHOLE)
        if failures:
            raise KitError(f"{part.ident}: " + "; ".join(failures))
        print(f"{part.ident}: {image.w}x{image.h} with its shadow {sha256_hex_short(pngio.encode(image))}")
        if not args.dry_run:
            out.mkdir(parents=True, exist_ok=True)
            pngio.write(out / f"{part.ident}.png", image)
    print("HARDWARE KIT shadow PASS" + (" (dry run, nothing written)" if args.dry_run else ""))
    return 0


def cmd_self_test(args: argparse.Namespace) -> int:
    code = subprocess.run([sys.executable, "-B", "-m", "unittest", "tools.steamwoven_ui.test_hardware_kit"], cwd=HERE.parents[1]).returncode
    print("HARDWARE KIT self-test " + ("PASS" if code == 0 else "FAIL"))
    return 0 if code == 0 else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name, fn in (("plan", cmd_plan), ("rule", cmd_rule), ("shadow", cmd_shadow), ("sheet", cmd_sheet), ("self-test", cmd_self_test)):
        s = sub.add_parser(name)
        s.set_defaults(fn=fn)
        s.add_argument("--only")
        s.add_argument("--frames", type=Path)
        s.add_argument("--local-root", type=Path)
        s.add_argument("--dry-run", action="store_true")
        s.add_argument("--out", type=Path)
        s.add_argument("--zoom", type=int, default=2)
        s.add_argument("--ring-width", type=float, help="rule only: build the lens rings with a band of this width (original px), for a trial in a local root of its own")
    args = parser.parse_args(argv)
    args.local_root = args.local_root or prompt_library.default_local_root()
    try:
        return args.fn(args)
    except (KitError, fit.FitError, fit.GateError, pngio.PngError) as error:
        print(f"HARDWARE KIT {args.command} FAIL: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
