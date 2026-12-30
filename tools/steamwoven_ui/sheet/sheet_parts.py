#!/usr/bin/env python3
"""ARC-UI-3321: the character sheet's solid fixtures as kit parts, cut out of the player's own HD frame of the sheet.

    python3 -B tools/steamwoven_ui/sheet_parts.py list
    python3 -B tools/steamwoven_ui/sheet_parts.py build --hd-frame HD_char_maint.png [--needle-dir DIR] [--out DIR] [--only ID,...]
    python3 -B tools/steamwoven_ui/sheet_parts.py self-test

Since ARC-UI-5989 `sheet_sockets.py` makes the stat oval and the two discs from the original itself (`REMADE`): here only their boxes and sockets are kept, `list` and `build` leave them out.

Art 22 of the sheet bakes in the figured brass frames of the name box and the derived-stats box, the stat ovals (brass, with their two sockets), the alignment dial, the health and fatigue discs and the magic-technology ruler. The kit's surface carries none of them, and the
rule-drawn stand-ins of ARC-UI-3098 are poor beside the earlier generative HD version that the owner likes (#3321, pack-first). So each is cut from that HD frame the way `label_parts.py` cuts the labels, but
for a solid part that sits on the wood with a cast shadow instead of lettering that is the wood's own tone:

  1. **Find the part.** The HD frame's own colours tell the part from the wood: the black pits (luma under 10), brass (a yellow cast, not the wood's red-brown), parchment and bright metal (luma over 105). The
     find is closed over the small gaps of the rim, its holes are filled (the dial's face, the ruler's strip), the specks of grain are opened away, and only the pieces of a real size are kept. The piece that holds the
     part's anchor point is the part; the other pieces in the read box (the next oval, a label) only keep their own shadow out of its measurements.
  2. **The wood under the shadow.** Around the part the wood is darkened by the part's cast shadow (down and right of every part of the sheet, a few units long, dark at the rim). The darkening is measured, not
     differenced pixel by pixel (the wood's grain is rougher than the shadow is deep): the pixels around the part are grouped by their direction away from the nearest part pixel (16 sectors) and their distance, the
     median luma of each (sector, distance) bin is compared with the median of the unshadowed ring beyond the shadow in the same sector, and the ratio is the shadow's alpha profile. It is smoothed along the distance,
     made flat toward the rim and non-increasing outward, and cleared under a floor, so the shadow comes out as a clean translucent dark layer without the old wood's grain.
  3. **Layers.** The part itself is one opaque layer, its own pixels at the HD picture's colours with a soft edge (the found piece, blurred); round it lies the dark shadow layer (black, alpha by the profile, interpolated between
     the sectors). The two are one RGBA picture: part over shadow. Over the kit's own wood the part keeps its shading and shape and its shadow darkens the new grain the way the old one darkened the old wood.
  4. **Master.** The part's box (sheet units, in the HD frame's own coordinates, at 4 px per unit) is reduced by an exact area average of the premultiplied picture to the master size on the 6 px grid
     (`kit_check.snap`), written to `local/steamwoven-ui/masters/<id>.png` (ignored by git: derived from the player's own pack, SWI-PRV-1), ready for `bake.py`.
  5. **Clean edge** (ARC-UI-5847). The measured shadow layer of steps 2 and 3 held torn pieces of the HD frame's wood, so a sheet part does not keep it (`window_parts.py` does): `clean_edge` takes the dark pieces off and
     draws one even shadow (`PART_SHADOWS`; of the ruler only its four studs cast one), and the dial ends at its bezel's circle (`DIAL_CIRCLE`), its shadow on the window's background. Tune a sheet shadow there, not in `shadow_profile`.

**Sockets.** The HD frame draws the + and − sockets of the ovals and discs a fraction of a unit off the original's; those parts are cut over a slightly narrower, shifted window so that each socket lands on the original's place (`fit_window`).

What the runtime draws on top stays out: the numbers in the pits and the dial's number pit text, the heart's and cross's live fill, the plus and minus buttons (button parts of #3270). The dial's E&G with its curls is the label part
of ARC-UI-3299: the dial part holds the paper under it rebuilt by `label_parts` (the same rule, the ground without the letters). The ruler's divisions 75 50 25 0 25 50 75 are in the ruler part (digits carry no language).

**The needle** (`fixture.align_needle`) is the pack's 21 frames of art 254 (4 px per unit, `align/f000.png` to `f020.png` beside the frame) cleaned: each frame bakes the needle's shadow as opaque grey pixels painted for the original's paper,
which stand as a pale second needle over the dial (#3312). Only the needle's own red, rust and brass pixels stay (a red-over-blue cast), with their enclosed highlights and a soft edge, over a translucent shadow drawn by rule down and to the
right. The 21 frames are one picture of cells of 35 units, 7 across; the viewer draws a frame's cell at the original's hot point.

Standard library only, on `pngio`. Same input gives the same bytes. No original or derived pixel is in git: this file holds the rule and the places.
"""
from __future__ import annotations

import argparse
import math
import sys
from dataclasses import dataclass
from pathlib import Path

try:
    from . import fixtures, image_archive, label_parts, pngio
except ImportError:  # run as a script
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import fixtures  # type: ignore
    import image_archive  # type: ignore
    import label_parts  # type: ignore
    import pngio  # type: ignore

HD = label_parts.HD  # HD frame pixels per original unit
READ_MARGIN = 10  # units read around a part's box: the ring of unshadowed wood the shadow is measured against
SECTORS = 16  # directions the shadow's profile is measured in
REACH = 16  # px (4 units): the shadow is measured and drawn out to here
REFERENCE = (26, 40)  # px: the ring of unshadowed wood beyond the shadow (distance from the part)
MIN_BIN = 12  # a (sector, distance) bin with fewer pixels than this takes the profile of all sectors
MIN_PIECE = 150  # px: a found piece smaller than this is grain, not a part
FLOOR = 0.06  # a shadow alpha under this is the grain's noise, not a shadow
EDGE_SIGMA = 0.9  # px: softness of the part's edge
SHAPE_SIGMA = 2.0  # px: the found rim is smoothed this much before the shadow's distance is taken from it (a ragged rim would spike the shadow)
SHADOW_SIGMA = 1.2  # px: softness of the drawn shadow
EDGE_FADE = 6  # px: the shadow fades out over this much at the part's box edge, so a box that cuts the shadow shows no straight line
BLACK_LUMA, BRIGHT_LUMA, BRASS_CAST, BRASS_FLOOR = 10.0, 105.0, 0.5, 22.0


@dataclass(frozen=True)
class SolidPart:
    ident: str
    x: int  # the part's box in sheet units (the HD frame's coordinates)
    y: int
    width: int
    height: int
    anchor: tuple[int, int]  # a point inside the part itself (sheet units): picks the found piece
    repaint: tuple[tuple[int, int, int, int], ...]  # boxes (x0, y0, x1, y1) of lettering rebuilt to bare ground first (the dial's E&G is the label part of ARC-UI-3299)
    note: str
    sockets: tuple[tuple[tuple[float, float], tuple[float, float]], ...] = ()  # none, or the two + and − sockets as ((x, y) of the HD frame, (x, y) of the original), both in units from the part's corner


# The HD frame draws the sockets a fraction of a unit off the original's (the original's + and − art matches art 22 pixel for pixel); the cut is stretched across and moved down or up so that both land on the original's places.
OVAL_SOCKETS = (((12.69, 21.25), (12.5, 21.5)), ((67.25, 21.28), (67.5, 21.5)))
HEALTH_SOCKETS = (((14.94, 31.94), (14.5, 32.0)), ((70.19, 32.0), (70.5, 32.0)))
FATIGUE_SOCKETS = (((14.94, 32.06), (14.5, 32.0)), ((70.19, 32.06), (70.5, 32.0)))
FIT_PAD = 8  # px of the read box kept round the part's box for a fitted cut's window to move into

PARTS: tuple[SolidPart, ...] = (
    SolidPart("fixture.sheet_name_box", 106, 2, 390, 102, (300, 50), (),
              "the name and info box: the figured brass frame with its curls and the black field, cut from the old HD frame (ARC-UI-3321)"),
    SolidPart("fixture.sheet_derived_box", 10, 270, 488, 128, (200, 330), (),
              "the derived-stats and resistance box: the figured brass frame with its curls, the black field and the divider, cut from the old HD frame (ARC-UI-3321)"),
    SolidPart("fixture.stat_oval", 167, 105, 80, 44, (207, 127), (),
              "the brass oval round a stat number with its two sockets and the dark green pit, drawn eight times; made by sheet_sockets.py (ARC-UI-5989)", OVAL_SOCKETS),
    SolidPart("fixture.align_dial", 3, 128, 109, 111, (56, 190), ((28, 146, 90, 170),),
              "the alignment dial: brass bezel, paper face with its ticks and the two end glyphs, the hub with its screw, the brass lower plate, the number pit; no needle, no E&G (ARC-UI-3321)"),
    SolidPart("fixture.health_disc", 405, 122, 87, 68, (448, 140), (),
              "the health disc: brass ring with two sockets, dark green pit, the red heart; made by sheet_sockets.py (ARC-UI-5989)", HEALTH_SOCKETS),
    SolidPart("fixture.fatigue_disc", 405, 192, 87, 67, (448, 225), (),
              "the fatigue disc: brass ring with two sockets, dark green pit, the blue cross; made by sheet_sockets.py (ARC-UI-5989)", FATIGUE_SOCKETS),
    SolidPart("fixture.mt_ruler", 740, 60, 60, 332, (770, 223), (),
              "the magic-technology ruler: parchment strip with its ticks and the divisions 75 50 25 0 25 50 75, the magic sign, the technology gear, the two number caps (ARC-UI-3321)"),
)
BY_ID = {part.ident: part for part in PARTS}
# ARC-UI-5847: the dial's bezel in its master, px: centre and radius of the least squares circle through its outer edge, half a px beyond the brass. The cut held torn pieces of the HD frame's dark wood outside
# it, so the part ends at this circle; its shadow lies on the wood of the window's background (`sheet_backdrop.SHEET_SHADOWS`).
DIAL = "fixture.align_dial"
# The other cuts held such pieces too: dark pixels without brass that touch the outside are taken off (`clean_edge`) and the part casts one even shadow, right and down (units: dx, dy, softness; how dark), fitted
# against art 22 together with the wood's share of the two large frames (mean error 0.02 to 0.05 of the light, 0.06 to 0.26 without). Of the ruler only
# the four studs cast one, short and sharp (`STUDS`), as in the original.
TORN_LUMA, TORN_CAST, TORN_DEPTH = 34.0, 20.0, 16   # a pixel darker than this, with less red over blue, at most so many px from the outside
PART_SHADOWS: dict[str, tuple[float, float, float, float]] = {
    "fixture.health_disc": (2.8, 2.3, 0.9, 0.70), "fixture.fatigue_disc": (2.8, 2.3, 0.9, 0.70), "fixture.stat_oval": (1.5, 2.5, 1.25, 0.93), "fixture.mt_ruler": (1.9, 1.7, 0.4, 0.9),
    "fixture.sheet_name_box": (0.8, 3.8, 1.3, 0.24), "fixture.sheet_derived_box": (2.5, 2.95, 1.9, 0.72),
}
STUDS = ((28.5, 56.0), (185.0, 57.0), (28.5, 1133.0), (184.5, 1133.0))  # the ruler's studs in its master, px
STUD_RADIUS = 11.5
# The health disc's ring held a dark brown piece on its upper right edge, too warm for the rule above: above y (px) the part ends at the ring's own circle (centre and radius fitted to its brass edge, px).
UPPER_ARC: dict[str, tuple[float, tuple[float, float, float]]] = {"fixture.health_disc": (40.0, (153.4, 114.87, 99.8))}
DIAL_CIRCLE = (191.86, 190.11, 175.3)

NEEDLE = "fixture.align_needle"
NEEDLE_FRAMES, NEEDLE_COLUMNS, NEEDLE_CELL = 21, 7, 35  # art 254's frames in cells of 35 units, 7 across (the viewer's AreaCharacterSheetArtLayout.NeedleCell)
NEEDLE_CAST = 0.30  # (red - blue) / (red + 1) above this is the needle's own red, rust or brass; the baked grey shadow is under it
NEEDLE_PIECE = 40  # px: a smaller piece of that colour is a stray, as is one under a quarter of the frame's largest
NEEDLE_SMOOTH = 1.6  # px: the found outline is smoothed this much (the pack's own edge keeps the original's pixel stairs)
NEEDLE_SHADOW_OFFSET, NEEDLE_SHADOW_SIGMA, NEEDLE_SHADOW = 14, 4.8, 0.49  # px, px, alpha: the thin-part exception of the shared soft shadow (#3249; owner 2026-11-26): its offset in whole px (3.5 units down and right), a near and sharp blur of 1.2 units, and the original's strength (its needle shadow darkens the scale by 36 %; at 0.49 the footprint here darkens it by the same 36 % in the median, measured on the composed picture)
NEEDLE_FOOT_FADE = 8  # px: the shadow fades in over this from the needle's foot, so none of it falls past the foot onto the dial's hub
# ARC-UI-5989: these are made from the original by `sheet_sockets.py` now; their rows above stay for the boxes and sockets, and `build` never writes them.
REMADE = frozenset({"fixture.stat_oval", "fixture.health_disc", "fixture.fatigue_disc"})
IDENTS = tuple(part.ident for part in PARTS if part.ident not in REMADE) + (NEEDLE,)  # every id this tool cuts


# ---------------------------------------------------------------- small raster helpers (flat row-major lists, width w)

def classify(rgb: list[list[list[float]]]) -> list[list[bool]]:
    """Where the HD picture is part and not wood: a black pit, brass (a yellow cast), parchment or bright metal."""
    out = []
    for reds, greens, blues in zip(*rgb):
        row = []
        for r, g, b in zip(reds, greens, blues):
            light = label_parts.luma(r, g, b)
            cast = (r - b) / (r + 1.0)
            row.append(light < BLACK_LUMA or (cast > BRASS_CAST and light > BRASS_FLOOR) or light > BRIGHT_LUMA)
        out.append(row)
    return out


def erode(mask: list[list[bool]], steps: int) -> list[list[bool]]:
    inverse = [[not v for v in row] for row in mask]
    grown = label_parts.dilate(inverse, steps)
    return [[not v for v in row] for row in grown]


def fill_holes(mask: list[list[bool]]) -> list[list[bool]]:
    """Every pixel that is not reached from the border through the background is part of the shape."""
    height, width = len(mask), len(mask[0])
    outside = [[False] * width for _ in range(height)]
    stack = [(y, x) for y in range(height) for x in (0, width - 1) if not mask[y][x]] + [(y, x) for x in range(width) for y in (0, height - 1) if not mask[y][x]]
    for y, x in stack:
        outside[y][x] = True
    while stack:
        y, x = stack.pop()
        for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
            if 0 <= ny < height and 0 <= nx < width and not mask[ny][nx] and not outside[ny][nx]:
                outside[ny][nx] = True
                stack.append((ny, nx))
    return [[not outside[y][x] for x in range(width)] for y in range(height)]


def pieces(mask: list[list[bool]], least: int) -> tuple[list[list[int]], list[int]]:
    """4-connected pieces of at least `least` pixels: label image (0 = none, 1.. = piece) and the size of each piece."""
    height, width = len(mask), len(mask[0])
    label = [[0] * width for _ in range(height)]
    seen = [[False] * width for _ in range(height)]
    sizes: list[int] = []
    for y0 in range(height):
        for x0 in range(width):
            if not mask[y0][x0] or seen[y0][x0]:
                continue
            piece, stack = [], [(y0, x0)]
            seen[y0][x0] = True
            while stack:
                y, x = stack.pop()
                piece.append((y, x))
                for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
                    if 0 <= ny < height and 0 <= nx < width and mask[ny][nx] and not seen[ny][nx]:
                        seen[ny][nx] = True
                        stack.append((ny, nx))
            if len(piece) >= least:
                sizes.append(len(piece))
                for y, x in piece:
                    label[y][x] = len(sizes)
    return label, sizes


def nearest_piece(label: list[list[int]]) -> tuple[list[list[float]], list[list[int]], list[list[int]], list[list[int]]]:
    """Distance (px) from every pixel to the nearest pixel of any piece, and that pixel's piece and coordinates (a two-pass chamfer that carries the seed along: Euclidean to within a fraction of a pixel)."""
    height, width = len(label), len(label[0])
    far = float(height + width) * 2
    dist = [[0.0 if label[y][x] else far for x in range(width)] for y in range(height)]
    owner = [row[:] for row in label]
    # every seed row ends in one more -1 (no seed): the index -1 and the index `width`, beyond both edges, read it
    sy = [[y if label[y][x] else -1 for x in range(width)] + [-1] for y in range(height)]
    sx = [[x if label[y][x] else -1 for x in range(width)] + [-1] for y in range(height)]
    beyond = [-1] * (width + 1)
    hypot = math.hypot
    for step in (1, -1):  # down and right, then up and left
        near_y, near_x, near_owner = beyond, beyond, beyond  # the row before
        for y in range(height)[::step]:
            labels, dists, owners, seeds_y, seeds_x = label[y], dist[y], owner[y], sy[y], sx[y]
            for x in range(width)[::step]:
                if labels[x]:
                    continue
                d0, y0, x0 = dists[x], seeds_y[x], seeds_x[x]
                own = owners[x]
                for nx in (x - step, x, x + step):
                    ny = near_y[nx]
                    if ny >= 0 and (near_x[nx] != x0 or ny != y0):  # the seed it already has gives no nearer distance
                        d = hypot(y - ny, x - near_x[nx])
                        if d < d0:
                            d0, y0, x0, own = d, ny, near_x[nx], near_owner[nx]
                nx = x - step
                ny = seeds_y[nx]
                if ny >= 0 and (seeds_x[nx] != x0 or ny != y0):
                    d = hypot(y - ny, x - seeds_x[nx])
                    if d < d0:
                        d0, y0, x0, own = d, ny, seeds_x[nx], owners[nx]
                dists[x], seeds_y[x], seeds_x[x], owners[x] = d0, y0, x0, own
            near_y, near_x, near_owner = seeds_y, seeds_x, owners
    for row in (*sy, *sx):
        row.pop()
    return dist, owner, sy, sx


def median(values: list[float]) -> float:
    ordered = sorted(values)
    return ordered[len(ordered) // 2]


# ---------------------------------------------------------------- the cut

@dataclass
class Solid:
    """RGBA straight-alpha result of one part at HD px, plus what the checks compare."""
    width: int
    height: int
    rgb: list[list[list[float]]]  # [channel][y][x]
    alpha: list[list[float]]  # 0..1
    core: list[list[bool]]  # the found part
    profile: list[list[float]]  # [sector][distance px] shadow alpha


def find_part(rgb: list[list[list[float]]], anchor: tuple[int, int]) -> tuple[list[list[int]], int]:
    """The labelled pieces of the read box and the number of the one that holds `anchor` (px of the read box; the nearest piece if the anchor sits on a gap)."""
    found = classify(rgb)
    found = erode(label_parts.dilate(found, 3), 3)  # close the small gaps of the rim
    found = fill_holes(found)
    found = label_parts.dilate(erode(found, 3), 3)  # open the specks of grain away
    label, sizes = pieces(found, MIN_PIECE)
    if not sizes:
        raise ValueError("no part found in the read box")
    ax, ay = anchor
    target = label[ay][ax]
    if not target:
        _, owner, _, _ = nearest_piece(label)
        target = owner[ay][ax]
    return label, target


def smooth_pieces(label: list[list[int]]) -> list[list[int]]:
    """The pieces with their rims smoothed (each piece blurred by SHAPE_SIGMA and cut at one half), so the distance to the rim, and the shadow drawn by it, do not follow the grain of the find."""
    height, width = len(label), len(label[0])
    count = max((v for row in label for v in row), default=0)
    out = [[0] * width for _ in range(height)]
    best = [[0.0] * width for _ in range(height)]
    for piece in range(1, count + 1):
        soft = label_parts.blur([[1.0 if label[y][x] == piece else 0.0 for x in range(width)] for y in range(height)], SHAPE_SIGMA)
        for y in range(height):
            for x in range(width):
                if soft[y][x] > 0.5 and soft[y][x] > best[y][x]:
                    best[y][x], out[y][x] = soft[y][x], piece
    return out


def shadow_profile(light: list[list[float]], dist: list[list[float]], owner: list[list[int]], sy: list[list[int]], sx: list[list[int]], target: int, reach: int = REACH, reference: tuple[int, int] = REFERENCE) -> list[list[float]]:
    """(A part whose box touches the frame edge, the ruler's right edge and bottom, has no reference ring there: those sectors take the median of all sectors.) The shadow's alpha by (sector, distance px): the median luma of the bin against the median of the unshadowed ring beyond, smoothed, flat toward the rim, non-increasing outward, under a floor cleared, tapered at the reach."""
    height, width = len(light), len(light[0])
    bins = [[[] for _ in range(reach + 1)] for _ in range(SECTORS)]
    rings: list[list[float]] = [[] for _ in range(SECTORS)]
    for y in range(height):
        for x in range(width):
            if owner[y][x] != target:
                continue
            d = dist[y][x]
            if d < 0.5 or d >= reference[1]:
                continue
            angle = math.atan2(y - sy[y][x], x - sx[y][x]) % (2 * math.pi)
            sector = int(angle / (2 * math.pi) * SECTORS) % SECTORS
            if d <= reach + 0.5:
                bins[sector][int(round(d))].append(light[y][x])
            elif d >= reference[0]:
                rings[sector].append(light[y][x])
    everything_ring = [v for ring in rings for v in ring]
    if len(everything_ring) < MIN_BIN:
        raise ValueError("no ring of unshadowed wood beyond the part: the read box is too small")
    general_ring = median(everything_ring)
    general = [median([v for s in range(SECTORS) for v in bins[s][d]]) if any(bins[s][d] for s in range(SECTORS)) else general_ring for d in range(reach + 1)]
    profile = []
    for sector in range(SECTORS):
        ground = median(rings[sector]) if len(rings[sector]) >= MIN_BIN * 4 else general_ring
        raw = [0.0] * (reach + 1)
        for d in range(1, reach + 1):
            tone = median(bins[sector][d]) if len(bins[sector][d]) >= MIN_BIN else general[d]
            raw[d] = min(max(1.0 - tone / max(ground, 1.0), 0.0), 1.0)
        smooth = raw[:]
        for d in range(1, reach + 1):
            smooth[d] = 0.25 * raw[max(d - 1, 1)] + 0.5 * raw[d] + 0.25 * raw[min(d + 1, reach)]
        peak = max(range(1, min(reach, 9) + 1), key=lambda i: smooth[i])
        for d in range(1, peak):  # the rim's own edge blur makes the nearest bins read light: flat toward the rim
            smooth[d] = smooth[peak]
        for d in range(peak + 1, reach + 1):  # non-increasing outward
            smooth[d] = min(smooth[d], smooth[d - 1])
        for d in range(1, reach + 1):
            taper = min(max((reach - d) / 4.0, 0.0), 1.0)
            smooth[d] = smooth[d] * taper
            if smooth[d] < FLOOR:
                smooth[d] = 0.0
        profile.append(smooth)
    return profile


def cut_solid(rgb: list[list[list[float]]], anchor: tuple[int, int], keep: tuple[float, float, float, float] | None = None) -> Solid:
    """`rgb` is the read box of the HD frame ([channel][y][x] floats, with unshadowed wood round the part); `anchor` a px inside the part; `keep` the part's own box (x0, y0, x1, y1) in px of the read box, the shadow fades out toward its edge."""
    label, target = find_part(rgb, anchor)
    return cut_labelled(rgb, smooth_pieces(label), target, keep)


def cut_labelled(rgb: list[list[list[float]]], label: list[list[int]], target: int, keep: tuple[float, float, float, float] | None = None, reach: int = REACH) -> Solid:
    """The cut of `cut_solid` for a part already found: `label` numbers the pieces of the read box (0 = wood) and `target` is the part's own; `window_parts.py` (ARC-UI-3474) finds its pieces its own ways."""
    height, width = len(rgb[0]), len(rgb[0][0])
    dist, owner, sy, sx = nearest_piece(label)
    light = [[label_parts.luma(rgb[0][y][x], rgb[1][y][x], rgb[2][y][x]) for x in range(width)] for y in range(height)]
    profile = shadow_profile(light, dist, owner, sy, sx, target, reach, (reach + REFERENCE[0] - REACH, reach + REFERENCE[1] - REACH))
    core = [[label[y][x] == target for x in range(width)] for y in range(height)]
    soft = label_parts.blur([[1.0 if core[y][x] else 0.0 for x in range(width)] for y in range(height)], EDGE_SIGMA)
    shadow = [[0.0] * width for _ in range(height)]
    for y in range(height):
        for x, (d, own) in enumerate(zip(dist[y], owner[y])):
            if own == target and 0.0 < d <= reach + 0.5:
                t = (math.atan2(y - sy[y][x], x - sx[y][x]) % (2 * math.pi)) / (2 * math.pi) * SECTORS - 0.5
                i0 = int(math.floor(t)) % SECTORS
                frac = t - math.floor(t)
                i1 = (i0 + 1) % SECTORS
                k = min(int(round(d)), reach)
                shadow[y][x] = profile[i0][k] * (1 - frac) + profile[i1][k] * frac
    shadow = label_parts.blur(shadow, SHADOW_SIGMA)
    if keep is not None:
        kx0, ky0, kx1, ky1 = keep
        for y in range(height):
            for x in range(width):
                if shadow[y][x] > 0.0:
                    shadow[y][x] *= min(max(min(x - kx0, kx1 - 1 - x, y - ky0, ky1 - 1 - y) / EDGE_FADE, 0.0), 1.0)
    layer = [[[0.0] * width for _ in range(height)] for _ in range(3)]
    alpha = [[0.0] * width for _ in range(height)]
    for y in range(height):
        for x, (edge, solid, shade) in enumerate(zip(soft[y], core[y], shadow[y])):
            if edge <= 0.25 and (solid or shade == 0.0):
                continue  # bare ground
            a_core = min(max((edge - 0.25) / 0.5, 0.0), 1.0)
            total = a_core + (1.0 - a_core) * (0.0 if solid else shade)
            if total <= 0.0:
                continue
            alpha[y][x] = total
            for c in range(3):  # part over shadow; the shadow is black
                layer[c][y][x] = min(max(a_core * rgb[c][y][x] / total, 0.0), 255.0)
    return Solid(width, height, layer, alpha, core, profile)


# ---------------------------------------------------------------- parts

def fit_window(part: SolidPart) -> tuple[float, float, float, float]:
    """The span of the HD frame (x0, x1, y0, y1 in units from the part's corner) that the part's master covers: the whole box, or for a part with sockets the span whose linear map onto the box puts the HD sockets on the original's."""
    if not part.sockets:
        return 0.0, float(part.width), 0.0, float(part.height)
    ((ax, ay), (tx, ty)), ((bx, by), (ux, uy)) = part.sockets
    scale = (ux - tx) / (bx - ax)
    shift = tx - scale * ax
    down = ((ty - ay) + (uy - by)) / 2.0
    return -shift / scale, (part.width - shift) / scale, -down, part.height - down


def build_part(frame: pngio.Image, part: SolidPart) -> pngio.Image:
    """The master of one part: the read box cut, the part's window (`fit_window`) of it premultiplied at 4 px per unit on a transparent ground, reduced to the part's master size, straight again."""
    x0, y0 = max(part.x - READ_MARGIN, 0), max(part.y - READ_MARGIN, 0)
    x1, y1 = min(part.x + part.width + READ_MARGIN, frame.w // HD), min(part.y + part.height + READ_MARGIN, frame.h // HD)
    read = label_parts.read_box(frame, (x0, y0, x1, y1))
    for box in part.repaint:  # lettering rebuilt to bare ground (the label part of ARC-UI-3299 draws it)
        ground = label_parts.cut_box(label_parts.read_box(frame, box), "paper", label_parts.dial_geometry(box)).ground
        ox, oy = (box[0] - x0) * HD, (box[1] - y0) * HD
        for c in range(3):
            for y, row in enumerate(ground[c]):
                read[c][oy + y][ox:ox + len(row)] = row
    anchor = ((part.anchor[0] - x0) * HD, (part.anchor[1] - y0) * HD)
    px_w, px_h = part.width * HD, part.height * HD
    ox, oy = (part.x - x0) * HD, (part.y - y0) * HD
    wx0, wx1, wy0, wy1 = (v * HD for v in fit_window(part))
    solid = cut_solid(read, anchor, (ox + wx0, oy + wy0, ox + wx1, oy + wy1))
    pad = FIT_PAD
    planes = [[[0.0] * (px_w + 2 * pad) for _ in range(px_h + 2 * pad)] for _ in range(4)]
    for y in range(px_h + 2 * pad):
        for x in range(px_w + 2 * pad):
            sy, sx = oy + y - pad, ox + x - pad
            if not (0 <= sy < solid.height and 0 <= sx < solid.width) or solid.alpha[sy][sx] <= 0.0:
                continue
            a = solid.alpha[sy][sx]
            for c in range(3):
                planes[c][y][x] = solid.rgb[c][sy][sx] * a
            planes[3][y][x] = a * 255.0
    master_w, master_h = fixtures.snap(part.width), fixtures.snap(part.height)
    small = label_parts.area_resample(planes, master_w, master_h, (pad + wx0, pad + wx1, pad + wy0, pad + wy1))
    master = straight(small, master_w, master_h)
    if part.ident == DIAL:
        return cut_round(master, DIAL_CIRCLE)
    if part.ident in UPPER_ARC:
        below, circle = UPPER_ARC[part.ident]
        master = cut_round(master, circle, below)
    return clean_edge(master, PART_SHADOWS[part.ident], STUDS if part.ident == "fixture.mt_ruler" else None)


def cut_round(image: pngio.Image, circle: tuple[float, float, float], below: float = math.inf) -> pngio.Image:
    """The picture inside the circle (px), unchanged, with a one px soft edge; clear outside. From the row `below` down nothing is cut."""
    cx, cy, radius = circle
    out = pngio.Image(image.w, image.h, bytearray(image.data))
    for y in range(min(image.h, math.ceil(below)) if below < math.inf else image.h):
        for x in range(image.w):
            cover = min(max(radius + 0.5 - math.hypot(x + 0.5 - cx, y + 0.5 - cy), 0.0), 1.0)
            if cover < 1.0:
                r, g, b, a = image.pixel(x, y)
                a = int(a * cover + 0.5)
                i = (y * image.w + x) * 4
                out.data[i:i + 4] = bytes((r, g, b, a) if a else (0, 0, 0, 0))
    return out


def core_of(image: pngio.Image) -> list[list[bool]]:
    """The part itself: its opaque pixels without the torn dark pieces at the outside, in one piece without holes."""
    width, height = image.w, image.h
    outside = [[image.data[(y * width + x) * 4 + 3] < 250 for x in range(width)] for y in range(height)]
    front = [(x, y) for y in range(height) for x in range(width) if outside[y][x] or x in (0, width - 1) or y in (0, height - 1)]
    for x, y in front:
        outside[y][x] = True
    for _ in range(TORN_DEPTH):
        reached = []
        for x, y in front:
            for u, v in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
                if 0 <= u < width and 0 <= v < height and not outside[v][u]:
                    r, g, b, _a = image.pixel(u, v)
                    if label_parts.luma(r, g, b) < TORN_LUMA and r - b < TORN_CAST:
                        outside[v][u] = True
                        reached.append((u, v))
        front = reached
    inside = [[not v for v in row] for row in label_parts.dilate(outside, 2)]
    opened = label_parts.dilate(inside, 2)
    label, sizes = pieces(opened, 1)
    if not sizes:
        raise ValueError("nothing of the part is left")
    largest = sizes.index(max(sizes)) + 1
    return fill_holes([[v == largest for v in row] for row in label])


def clean_edge(image: pngio.Image, shadow: tuple[float, float, float, float] | None, casting: tuple[tuple[float, float], ...] | None = None) -> pngio.Image:
    """The master cut again at its core with an even soft edge, its colours unchanged, over the shadow by rule (`PART_SHADOWS`), which fades at the picture's border. With `casting` (px) only
    what lies within `STUD_RADIUS` of these places casts it."""
    width, height = image.w, image.h
    soft = label_parts.blur([[1.0 if v else 0.0 for v in row] for row in core_of(image)], 1.5)
    cover = [[min(max((v - 0.3) / 0.4, 0.0), 1.0) for v in row] for row in soft]
    shade = [[0.0] * width for _ in range(height)]
    if shadow is not None:
        dx, dy, sigma, dark = round(shadow[0] * 3.6), round(shadow[1] * 3.6), shadow[2] * 3.6, shadow[3]
        caster = cover if casting is None else [[v if any(math.hypot(x + 0.5 - cx, y + 0.5 - cy) <= STUD_RADIUS for cx, cy in casting) else 0.0 for x, v in enumerate(row)] for y, row in enumerate(cover)]
        cast = label_parts.blur([[caster[y - dy][x - dx] if x >= dx and y >= dy else 0.0 for x in range(width)] for y in range(height)], sigma)
        shade = [[dark * v * min(1.0, min(x, width - 1 - x, y, height - 1 - y) / EDGE_FADE) for x, v in enumerate(row)] for y, row in enumerate(cast)]
    out = pngio.Image.blank(width, height)
    for y in range(height):
        for x in range(width):
            r, g, b, a = image.pixel(x, y)
            own = cover[y][x] * a / 255.0
            total = own + (1.0 - own) * shade[y][x]
            if total > 0.002:
                i = (y * width + x) * 4
                out.data[i:i + 4] = bytes((*(int(c * own / total + 0.5) for c in (r, g, b)), int(total * 255.0 + 0.5)))
    return out


# ---------------------------------------------------------------- the needle

def clean_needle(frame: pngio.Image, index: int = NEEDLE_FRAMES // 2) -> list[list[list[float]]]:
    """A needle frame of the pack without its baked grey shadow, premultiplied planes (red, green, blue, alpha 0..255), in its cell with room right and below for the shadow drawn by rule; `index` (0 points left, 10 up, 20 right) says which end is the foot."""
    width = height = NEEDLE_CELL * HD  # the whole cell, so the shadow has room right and below the needle
    if frame.w > width or frame.h > height:
        raise ValueError(f"a needle frame of {frame.w} x {frame.h} does not fit a cell of {NEEDLE_CELL} units")
    own = [[False] * width for _ in range(height)]
    for y in range(frame.h):
        for x in range(frame.w):
            r, _, b, a = frame.pixel(x, y)
            own[y][x] = a > 127 and (r - b) / (r + 1.0) > NEEDLE_CAST
    label, sizes = pieces(own, NEEDLE_PIECE)
    if not sizes:
        raise ValueError("no needle found in a frame")
    kept = fill_holes([[label[y][x] > 0 and sizes[label[y][x] - 1] * 4 >= max(sizes) for x in range(width)] for y in range(height)])
    kept = [[v > 0.5 for v in row] for row in label_parts.blur([[1.0 if v else 0.0 for v in row] for row in kept], NEEDLE_SMOOTH)]
    _, _, sy, sx = nearest_piece([[1 if kept[y][x] and y < frame.h and x < frame.w and frame.pixel(x, y)[3] > 127 and own[y][x] else 0 for x in range(width)] for y in range(height)])
    soft = label_parts.blur([[1.0 if v else 0.0 for v in row] for row in kept], EDGE_SIGMA * 0.75)
    moved = [[1.0 if y >= NEEDLE_SHADOW_OFFSET and x >= NEEDLE_SHADOW_OFFSET and kept[y - NEEDLE_SHADOW_OFFSET][x - NEEDLE_SHADOW_OFFSET] else 0.0 for x in range(width)] for y in range(height)]
    shadow = label_parts.blur(moved, NEEDLE_SHADOW_SIGMA)
    angle = math.pi * (1.0 - index / (NEEDLE_FRAMES - 1))
    ux, uy = math.cos(angle), -math.sin(angle)  # towards the tip
    foot = min(x * ux + y * uy for y in range(height) for x in range(width) if kept[y][x])
    shadow = [[v * min(max((x * ux + y * uy - foot) / NEEDLE_FOOT_FADE, 0.0), 1.0) for x, v in enumerate(row)] for y, row in enumerate(shadow)]
    planes = [[[0.0] * width for _ in range(height)] for _ in range(4)]
    for y in range(height):
        for x in range(width):
            a = min(max((soft[y][x] - 0.25) / 0.5, 0.0), 1.0)
            total = a + (1.0 - a) * shadow[y][x] * NEEDLE_SHADOW
            if total <= 0.0:
                continue
            if a > 0.0:
                # a pixel the smoothed outline takes in beyond the needle's own colour (the baked grey, the ground) is drawn in the nearest pixel of the needle
                inside = y < frame.h and x < frame.w and own[y][x]
                colour = frame.pixel(x, y) if inside else frame.pixel(sx[y][x], sy[y][x])
                for c in range(3):
                    planes[c][y][x] = a * colour[c]
            planes[3][y][x] = total * 255.0
    return planes


def build_needle(folder: Path) -> pngio.Image:
    """The 21 cleaned frames in their cells, reduced to the part's master size."""
    rows = (NEEDLE_FRAMES + NEEDLE_COLUMNS - 1) // NEEDLE_COLUMNS
    cell = NEEDLE_CELL * HD
    atlas = [[[0.0] * (NEEDLE_COLUMNS * cell) for _ in range(rows * cell)] for _ in range(4)]
    for index in range(NEEDLE_FRAMES):
        planes = clean_needle(pngio.read(folder / f"f{index:03d}.png"), index)
        ox, oy = (index % NEEDLE_COLUMNS) * cell, (index // NEEDLE_COLUMNS) * cell
        for c in range(4):
            for y, row in enumerate(planes[c]):
                atlas[c][oy + y][ox:ox + len(row)] = row
    master = (fixtures.snap(NEEDLE_COLUMNS * NEEDLE_CELL), fixtures.snap(rows * NEEDLE_CELL))
    return straight(label_parts.area_resample(atlas, *master), *master)


def straight(small: list[list[list[float]]], width: int, height: int) -> pngio.Image:
    """Premultiplied planes (alpha 0..255) as a straight-alpha picture."""
    out = pngio.Image.blank(width, height)
    for y in range(height):
        for x in range(width):
            a = small[3][y][x]
            i = (y * width + x) * 4
            if a < 0.5:
                continue
            for c in range(3):
                out.data[i + c] = int(min(max(round(small[c][y][x] * 255.0 / a), 0), 255))
            out.data[i + 3] = int(min(round(a), 255))
    return out


def build(frame_path: Path, out: Path, only: set[str] | None = None, needle_dir: Path | None = None) -> list[str]:
    frame = pngio.read(frame_path)
    if (frame.w, frame.h) != (3200, 1600):
        raise ValueError(f"the HD frame of the sheet must be 3200 x 1600 (4x of art 22), got {frame.w} x {frame.h}")
    out.mkdir(parents=True, exist_ok=True)
    written = []
    for part in PARTS:
        if part.ident in REMADE or only and part.ident not in only:
            continue
        pngio.write(out / f"{part.ident}.png", build_part(frame, part))
        written.append(part.ident)
    if not only or NEEDLE in only:
        pngio.write(out / f"{NEEDLE}.png", build_needle(needle_dir or frame_path.parent / "align"))
        written.append(NEEDLE)
    return written


# ---------------------------------------------------------------- self-test on a synthetic frame (no game pixel)

def _synthetic(width: int, height: int, centre: tuple[int, int], radius: int):
    """Dark grainy wood with a brass disc (a black pit in it) and a cast shadow down and to the right, dark at the rim and gone 8 px beyond the shifted disc; returns the picture and the bare wood."""
    wood = [[[0.0] * width for _ in range(height)] for _ in range(3)]
    for y in range(height):
        grain = 5.0 * math.sin(y * 0.9) + 3.0 * math.sin(y * 2.3)
        for x in range(width):
            base = 52.0 + 0.04 * x + grain
            wood[0][y][x], wood[1][y][x], wood[2][y][x] = base * 1.15, base * 0.85, base * 0.62
    picture = [[row[:] for row in plane] for plane in wood]
    cx, cy = centre
    for y in range(height):
        for x in range(width):
            d = math.hypot(x - cx - 4, y - cy - 4) - radius  # the shadow's own disc is shifted down and right
            if d < 8.0:
                a = 0.6 if d <= 0 else 0.6 * (1.0 - d / 8.0)
                for c in range(3):
                    picture[c][y][x] = wood[c][y][x] * (1.0 - a)
    for y in range(height):
        for x in range(width):
            r = math.hypot(x - cx, y - cy)
            if r < radius:
                if r < radius * 0.55:
                    picture[0][y][x], picture[1][y][x], picture[2][y][x] = 1.0, 1.0, 1.0
                else:
                    shade = 1.0 - 0.3 * (y - cy) / radius
                    picture[0][y][x], picture[1][y][x], picture[2][y][x] = 170.0 * shade, 125.0 * shade, 55.0 * shade
    return picture, wood


def self_test() -> int:
    problems = []
    for part in PARTS:
        if part.x + part.width > 800 or part.y + part.height > 400:
            problems.append(f"{part.ident}: the part's box leaves the sheet's art")
        if not (part.x <= part.anchor[0] < part.x + part.width and part.y <= part.anchor[1] < part.y + part.height):
            problems.append(f"{part.ident}: the anchor is outside the part's box")
        if part.ident not in fixtures.BY_ID or fixtures.BY_ID[part.ident].master != (fixtures.snap(part.width), fixtures.snap(part.height)):
            problems.append(f"{part.ident}: not a fixture of the kit or its size differs from the fixture's")
    width, height, centre, radius = 240, 240, (120, 120), 70
    picture, wood = _synthetic(width, height, centre, radius)
    solid = cut_solid(picture, centre)
    again = cut_solid(picture, centre)
    if solid.alpha != again.alpha or solid.rgb != again.rgb:
        problems.append("cut is not deterministic")
    if not solid.core[120][120] or not solid.core[120][70] or solid.core[5][5]:
        problems.append("the part is not found where it is (the pit, the rim) or is found where the wood is")
    if abs(sum(1 for row in solid.core for v in row if v) - math.pi * radius * radius) > 0.04 * math.pi * radius * radius:
        problems.append("the found part's area is not the disc's")
    if solid.alpha[120][120] < 0.999 or solid.alpha[120][70 + 5] < 0.999:
        problems.append("the part's inside is not opaque")
    if solid.alpha[5][5] != 0.0:
        problems.append("alpha far from the part is not zero")
    # the shadow: strongest down and right, none up and left, non-increasing outward, tapered to zero at the reach
    sector_down_right = int((math.atan2(1, 1) % (2 * math.pi)) / (2 * math.pi) * SECTORS) % SECTORS
    sector_up_left = (sector_down_right + SECTORS // 2) % SECTORS
    if max(solid.profile[sector_down_right][2], solid.profile[(sector_down_right - 1) % SECTORS][2]) < 0.3:  # 45 degrees is the border of two sectors
        problems.append("the shadow on the lit-away side is not found")
    if max(solid.profile[sector_up_left]) > 0.25:
        problems.append("a shadow is found on the lit side")
    for s, row in enumerate(solid.profile):
        if any(row[d] > row[d - 1] + 1e-9 for d in range(max(row.index(max(row)), 1) + 1, REACH + 1)):
            problems.append(f"sector {s}: the shadow's profile rises outward")
        if row[REACH] != 0.0 and row[REACH] > 0.01:
            problems.append(f"sector {s}: the shadow does not taper to zero at the reach")
    # over the bare wood the layer gives the shadow back: wood * (1 - alpha) near the rim down-right is close to the picture
    worst = 0.0
    for y in range(height):
        for x in range(width):
            if solid.core[y][x] or solid.alpha[y][x] <= 0.0:
                continue
            back = [wood[c][y][x] * (1.0 - solid.alpha[y][x]) + solid.rgb[c][y][x] * solid.alpha[y][x] for c in range(3)]
            worst = max(worst, max(abs(back[c] - picture[c][y][x]) for c in range(3)))
    if worst > 22.0:
        problems.append(f"layer over the bare wood does not give the shadow back (worst {worst:.1f} levels)")
    # the needle: a red bar beside a grey "baked shadow" bar: the grey goes, the bar stays, a translucent shadow lies down and to the right of it
    bar = pngio.Image.blank(40, 60)
    for y in range(8, 52):
        for x in range(40):
            colour = (90, 25, 20, 255) if 10 <= x < 16 else (110, 102, 92, 255) if 22 <= x < 30 else None
            if colour:
                bar.data[(y * 40 + x) * 4:(y * 40 + x) * 4 + 4] = bytes(colour)
    planes = clean_needle(bar)
    if planes[3][30][12] < 254.0 or abs(planes[0][30][12] * 255.0 / planes[3][30][12] - 90.0) > 1.0:
        problems.append("the needle's own pixels are not kept as they are")
    if planes[0][30][26] != 0.0 or planes[3][30][26] > NEEDLE_SHADOW * 255.0 + 1.0:
        problems.append("the needle frame keeps its baked grey shadow")
    under = (30 + NEEDLE_SHADOW_OFFSET, 13 + NEEDLE_SHADOW_OFFSET)  # the shadow of the bar's middle
    if not 0.1 * 255.0 < planes[3][under[0]][under[1]] <= NEEDLE_SHADOW * 255.0 + 1.0 or planes[0][under[0]][under[1]] != 0.0:
        problems.append("no translucent dark shadow down and right of the needle")
    for problem in problems:
        print("SHEET PARTS FAIL:", problem)
    if problems:
        return 1
    print(f"SHEET PARTS PASS: {len(PARTS)} parts and the needle, deterministic cut, the part found, the shadow measured by sector (down-right {solid.profile[sector_down_right][2]:.2f} at 2 px), layer over bare wood within {worst:.0f} levels of the picture")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("list")
    build_parser = sub.add_parser("build")
    build_parser.add_argument("--hd-frame", type=Path, required=True, help="the HD pack's frame of art 22 (3200 x 1600)")
    build_parser.add_argument("--needle-dir", type=Path, default=None, help="the HD pack's frames of art 254 (f000.png to f020.png); default: the `align` folder beside the frame")
    build_parser.add_argument("--out", type=Path, default=None, help="default: local/steamwoven-ui/masters of the main checkout")
    build_parser.add_argument("--only", default="")
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "list":
        for part in (part for part in PARTS if part.ident not in REMADE):
            master = (fixtures.snap(part.width), fixtures.snap(part.height))
            print(f"{part.ident}  at {part.x}, {part.y}  {part.width} x {part.height} units  master {master[0]} x {master[1]}")
        print(f"{NEEDLE}  {NEEDLE_FRAMES} frames of art 254 in cells of {NEEDLE_CELL} units, {NEEDLE_COLUMNS} across  master {fixtures.BY_ID[NEEDLE].master[0]} x {fixtures.BY_ID[NEEDLE].master[1]}")
        return 0
    if args.command == "self-test":
        return self_test()
    only = {item for item in args.only.split(",") if item}
    unknown = only - set(IDENTS) - REMADE
    if unknown:
        print("unknown part:", ", ".join(sorted(unknown)), file=sys.stderr)
        return 2
    if only & REMADE:
        print("made by sheet_sockets.py, not cut here:", ", ".join(sorted(only & REMADE)), file=sys.stderr)
        return 2
    out = args.out or fixtures.default_out()
    image_archive.warn_if_ephemeral(out, "sheet_parts.py build")
    try:
        done = build(args.hd_frame, out, only or None, args.needle_dir)
    except (ValueError, pngio.PngError, OSError) as error:
        print("SHEET PARTS FAIL:", error, file=sys.stderr)
        return 2
    print("SHEET PARTS wrote", ", ".join(done))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
