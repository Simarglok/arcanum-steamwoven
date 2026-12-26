"""ARC-UI-2929 (batch BD-B): the character sheet's window background and its four right-hand pages, with no kit part in them.

    python3 -B tools/steamwoven_ui/sheet_backdrop.py build [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/sheet_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, the seven masters and `sheet.json`:

- `backdrop.char_maint` (2880 x 1440 px, the window zone, 3.6 px per unit): the original's own plank under the upper strip's shade (`plank.py`,
  ARC-UI-5847: one wood for all such windows, owner 2026-12-25), its own light kept to the last row (ARC-UI-5925), the engraved lines between the stat columns (drawn from the original's measured profile), the three
  tab sockets as plain black wells (no ring in the background: the ring is a separate kit part, #4488) and BLACK SOCKETS under every kit part (oval and disc pits, the name and derived-stats
  fields, the dial and ruler number pits, the page pit, the schemes tab well) at the centres of the original's. No oval, disc, dial, needle, ruler, name plate, label, tab face or lens ring is
  in it, and no ring shadow (the lens ring part casts its own, #4388). The lens carries the original's Celtic knot (ARC-UI-4573): the sheet's round view covers it in the game, the creation editor shows it
  through the lens ring part.
- the four pages of 235 x 325 units (846 x 1170 px): `sheet.skills_window` (art 29), `.disciplines_window` (30), `.char_spells` (31) and `.scheme_rot` (567); the creation editor draws the skill and
  discipline pages (arts 29 and 30) from the kit too (the original has no other skill pages: `char_skill_comm` and `char_skill_tech` are shipped but unreferenced, #4857): the HD pack's frame (pack first, #3206) with the round buttons the game draws over it taken out: the wells of the four group buttons and the eight + and - discs of the skills page and the sixteen
  college rings of the spells page are inpainted from their surround and replaced by a black socket at the original's centre. Everything else of the frame (iron, the row frames with their
  tubes, the wells, the slots, the name plate of the schemes page) stays as the pack has it.

No original or derived pixel is in git: this file holds the rule and the places. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import family_backdrop as fb  # noqa: E402
import iron_fill  # noqa: E402
import plank as pk  # noqa: E402
import schematic_surface as ss  # noqa: E402
from cast_shadow import Shadow, shadow_of  # noqa: E402

K = 3.6
ZONE = fb.ZONE
PAGE_UNITS = (235, 325)
PAGE_PX = (846, 1170)
PACK_PANELS = "interface/character-sheet/panels"
PACK_WINDOW = "interface/character-sheet/panels/char_maint-f000.png"   # the pack's frame of art 22 (3200 x 1600, 4 px per unit): the source of the lens knot (rule P)
PAGE_FILES = {
    "sheet.skills_window": "skills_window",
    "sheet.disciplines_window": "disciplines_window",
    "sheet.char_spells": "char_spells",
    "sheet.scheme_rot": "scheme_rot",            # lives in interface/schematics/buttons
}
PAGE_DIR = {"scheme_rot": "interface/schematics/buttons"}
BACKDROP = "backdrop.char_maint"

# --- the places, window units of art 22 (800 x 400); every one measured on the original's black pits and olive domes ---------------------------------------------------------------
NAME_PIT = (141.0, 13.0, 464.0, 93.0)            # x0, y0, x1, y1: inside the name box's black field, clear of its curls
DERIVED_PIT = (46.0, 283.0, 458.0, 388.0)
OVAL_X = (206.5, 349.5)                          # the pit centres of the stat ovals; rows 40 units apart
OVAL_Y = 126.0
OVAL_PIT = (21.5, 12.0)                          # semi axes, one unit inside the original's 45 x 26 pit
OVAL_SOCKETS = ((180.0, 235.0), (323.0, 378.0))  # the minus and plus socket pits of the left and the right column, centre y = OVAL_Y + 0.5
SOCKET_R = 5.0
DISCS = ((448.0, 154.0), (448.0, 224.0))         # the health and fatigue discs' pits
DISC_R = 19.5
DISC_SOCKETS = (419.5, 475.5)
DIAL_PIT = (44.0, 201.0, 70.0, 214.0)
RULER_PITS = ((757.0, 67.0, 785.0, 81.0), (757.0, 367.0, 785.0, 382.0))
PAGE_PIT = (502.0, 62.0, 739.0, 389.0)           # the black the sheet lies on; the sheet (503, 63, 235 x 325) leaves a unit of it on every side
SCHEMES_WELL = (752.0, 19.0, 787.0, 54.0)
TAB_SOCKETS = ((546.5, 30.0), (614.5, 30.0), (682.5, 30.0))   # the olive domes' bbox centres in the original
TAB_WELL = 19.35                                 # the well's radius (units): the face part (r 19.2) stands in it and draws the one ring
DIVIDERS = (116.5, 257.5, 399.5)                 # the engraved lines' dark column centres, rows 115..256
DIVIDER_ROWS = (115.0, 256.0)
DIVIDER_PROFILE = ((-1.0, 0.78), (0.0, 0.25), (1.0, 1.28))   # (column offset, ratio of the wood) measured on the original: a dark groove with a lighter lip
# ARC-UI-5847: the light on the wood, measured in art 22 against the bare plank. The upper strip's shade fades evenly here (the other arts have a flat band), and the two large frames and the three tab
# rings cast a wider and darker shadow than the kit's parts bring with them: these are the missing shares, fitted together with the parts' own shadows (`sheet_parts.PART_SHADOWS`)
SHEET_SHADE = ((0, 0.57), (5, 0.66), (10, 0.84), (17, 1.0))


def frame_outline(x0: float, y0: float, x1: float, y1: float) -> tuple[tuple[float, float], ...]:
    """A frame's box with the curl that stands out of its right side."""
    return ((x0, y0), (x1, y0), (x1, y0 + 30), (x1 + 7, y0 + 36), (x1 + 7, y0 + 42), (x1, y0 + 48), (x1, y1), (x0, y1))


def moved(polygon, dx: float, dy: float) -> tuple[tuple[float, float], ...]:
    return tuple((x + dx, y + dy) for x, y in polygon)


def circle(cx: float, cy: float, r: float) -> tuple[tuple[float, float], ...]:
    return tuple((cx + r * math.cos(t), cy + r * math.sin(t)) for t in (2 * math.pi * i / 180 for i in range(180)))


# ARC-UI-5925: below the derived-stats frame the shadow reaches a unit and a half farther than at its side, up to the lower strip; the former lean to the strip hid that it was missing
STATS_FOOT = Shadow(0.62, 2.3, polygon=((30, 370), (476, 370), (478, 399.4), (110, 399.2), (30, 398.8)))
SHEET_SHADOWS = (STATS_FOOT, Shadow(0.76, 2.4, polygon=moved(frame_outline(119, 6, 480, 99), 4.05, 4.1)), Shadow(0.55, 2.9, polygon=moved(frame_outline(23, 275, 481, 394), 2.9, 3.25)),
                 *(Shadow(0.97, 2.8, polygon=moved(circle(x + 0.8, 30.5, 24.5), 2.85, 3.05)) for x, _y in TAB_SOCKETS),
                 Shadow(0.93, 2.7, polygon=moved(circle(56.3, 180.6, 48.4), 3.3, 4.6)))   # the dial's whole shadow: its part has none
# the cut edges of the two square recesses in art 22, one unit wide: dark at the left and the top, lit at the right and the bottom (the light comes from the upper left): the recess and the shares of the
# wood's light (the schemes well's dark edge is inside the black the backdrop has there)
RECESS_EDGES = ((PAGE_PIT, 0.49, 2.05), (SCHEMES_WELL, 1.0, 1.7))
# the pack's discs of the skills page and the rings of the spells page: erased by inpainting, the black socket at the original's centre
SKILL_DISC_X = ((31.99, 98.35), (205.75, 98.57))   # row 0 centres (left = minus, right = plus) in panel units; rows 66 apart
SKILL_DISC_PIT = 14.4
SKILL_DISC_ERASE = 15.6
# ARC-UI-5969: the four group buttons (arts 302 to 305) stand on the iron itself. The original's page has only a shadow at their lower right, which the viewer casts (#3270).
SKILL_TAB_WELLS = ((37.5, 34.1), (91.6, 34.1), (146.0, 34.1), (200.0, 34.1))   # the pack's painted wells (radius 16.4 with their light rim)
SKILL_TAB_ERASE = 20.5                           # the well, its rim and its painted shadow
SKILL_TAB_PITS = ((37.05, 33.15), (91.45, 33.0), (146.8, 33.1), (200.65, 33.2))   # the button circles' centres in the original: the button's corner + its circle (AreaKitRoundParts.Parts)
SKILL_TAB_PIT = 12.5                             # the black under the button: it stays hidden (cut radius 14.5 to 14.7) at the original's place and at the place the viewer's PageSockets gives it, up to 1.7 units away
SKILL_IRON = (5.0, 5.0, 230.0, 60.0)             # the bare iron of the page's head, the texture's source, without the five rivets
SKILL_RIVETS = ((65.0, 17.8), (119.0, 17.8), (173.8, 17.8), (6.3, 5.3), (231.3, 5.2))
SPELL_TABS_ONE = (13, 38, 63, 88, 113, 138, 162, 187)
SPELL_TABS_TWO = (25, 50, 75, 100, 124, 149, 174, 199)
SPELL_CENTRE = (12.0, 11.8)                       # the college art's ring centre (AreaKitRoundParts, median over the 16 arts)
SPELL_PIT = 11.5
# ARC-UI-4573: the lens knot. The lens circle of the editor's window (the common place, the circle inscribed in the 89 unit square at (12, 9)); the lens ring part's brass band lies 44.3..47.5 units from it (hardware_kit.py).
LENS_CENTRE = (56.5, 53.5)
LENS_RING_INNER = 44.3                           # the ring part's inner brass edge (units; opaque from about 44.5), for the record
KNOT_SCALE = 1.0                                 # the pack draws art 22 at 4 px per unit and its knot 0.8 % wider than the original's (inner edge of its ring 46.42 against 46.03 units): kept 1:1, the measured difference is under half a unit at the rim
LENS_RING_VISIBLE = 44.25                        # where the lens ring part's brass is seen to begin in the game (units; the half-level edge measured in renders at 2560, 1920 and 1024 is 44.19 to 44.30)
PACK_CLAMP = 44.4                                # the pack's ring gold starts to rise 44.6 units from its centre; samples beyond 44.4 are taken from this circle
KNOT_CUT = 44.6                                  # the knot is cut here (units): the pack's gold ring starts rising at 44.6 units from its centre (a baseline of 14 in r - b, 21 at 45.0), and the ring part's brass is opaque from 44.5
KNOT_GUESS = (57.0, 53.0)                        # near the pack ring's centre (units of art 22)
SPELL_ERASE = 12.7


class SheetError(Exception):
    """An input that cannot be used."""


def cov_rect(shape: tuple[int, int], rect: tuple[float, float, float, float]) -> np.ndarray:
    """Anti-aliased coverage of a rectangle given in units (the plane is K px per unit)."""
    x0, y0, x1, y1 = (v * K for v in rect)
    xs = np.clip(np.minimum(np.arange(shape[1]) + 1, x1) - np.maximum(np.arange(shape[1]), x0), 0, 1)
    ys = np.clip(np.minimum(np.arange(shape[0]) + 1, y1) - np.maximum(np.arange(shape[0]), y0), 0, 1)
    return ys[:, None] * xs[None, :]


def cov_ellipse(shape: tuple[int, int], cx: float, cy: float, rx: float, ry: float, scale: float = K) -> np.ndarray:
    """Coverage of an ellipse (units) by its signed distance, one pixel wide edge."""
    yy, xx = np.mgrid[0:shape[0], 0:shape[1]]
    ux, uy = (xx + 0.5) / scale - cx, (yy + 0.5) / scale - cy
    d = (np.hypot(ux / rx, uy / ry) - 1.0) * min(rx, ry) * scale
    return np.clip(0.5 - d, 0, 1)


def over(base: np.ndarray, colour: np.ndarray | float, cover: np.ndarray) -> np.ndarray:
    return base * (1 - cover[..., None]) + np.asarray(colour, float) * cover[..., None] if base.ndim == 3 else base * (1 - cover) + colour * cover


def divider_ratio(shape: tuple[int, int]) -> np.ndarray:
    """The multiplier of the wood for the three engraved lines: the measured one-unit profile (dark groove, lighter lip), drawn at K px per unit with a 0.5 px soft edge, faded over two units at both ends."""
    ratio = np.ones(shape)
    xs = (np.arange(shape[1]) + 0.5) / K
    ys = (np.arange(shape[0]) + 0.5) / K
    row = np.clip(np.minimum(ys - DIVIDER_ROWS[0], DIVIDER_ROWS[1] - ys) / 2.0, 0, 1)
    for centre in DIVIDERS:
        line = np.ones(shape[1])
        for offset, value in DIVIDER_PROFILE:
            c = centre + offset
            inside = np.clip(0.5 - (np.abs(xs - c) - 0.5) * K, 0, 1)
            line = line * (1 - inside) + value * inside
        ratio = ratio * (1 - row[:, None] * (1 - line[None, :]))
    return ratio


def recess_edges(shape: tuple[int, int]) -> np.ndarray:
    """The multiplier of the wood for the edges of the square recesses (`RECESS_EDGES`)."""
    ratio = np.ones(shape)
    for (x0, y0, x1, y1), dark, light in RECESS_EDGES:
        for rect, value in (((x0 - 1, y0 - 1, x1, y0), dark), ((x0 - 1, y0, x0, y1), dark), ((x0, y1, x1 + 1, y1 + 1), light), ((x1, y0, x1 + 1, y1), light)):
            ratio *= 1 + (value - 1) * cov_rect(shape, rect)
    return ratio


def tab_sockets(plane: np.ndarray) -> np.ndarray:
    """The three tab sockets (owner 2026-12-11, option C: the ring is a separate kit part laid over the tab, #4488): a plain black well at the original's dome centre, no ring and no shadow in the background."""
    out = plane
    for cx, cy in TAB_SOCKETS:
        out = over(out, 0.0, cov_ellipse(out.shape[:2], cx, cy, TAB_WELL, TAB_WELL))
    return out


def pack_ring_inner(page: np.ndarray, guess: tuple[float, float] = KNOT_GUESS, level: float = 0.5) -> tuple[float, float, float]:
    """The inner edge of the pack's brass ring round the knot (centre x, y and radius, units of art 22; the pack frame is 4 px per unit): per angle the radius where the gold (r - b) of the ring falls to `level` of its crest on the knot side,
    then a least squares circle through the 360 points (iterated once from its own centre). The knot's disc is concentric with this circle."""
    gold = ndi.gaussian_filter(page[..., 0] - page[..., 2], 1.2)
    rs = np.arange(38.0, 52.0, 0.05)
    centre = guess
    for _ in range(3):
        pts = []
        for t in np.linspace(0, 2 * np.pi, 360, endpoint=False):
            v = ndi.map_coordinates(gold, [(centre[1] + rs * np.sin(t)) * 4 - 0.5, (centre[0] + rs * np.cos(t)) * 4 - 0.5], order=1, mode="nearest")
            i = int(v.argmax())
            if v[i] < 40 or i < 80:
                continue
            base = v[:i - 60].mean()
            j = i
            while j > 0 and v[j] > base + level * (v[i] - base):
                j -= 1
            pts.append((centre[0] + rs[j] * np.cos(t), centre[1] + rs[j] * np.sin(t)))
        p = np.array(pts)
        if len(p) < 200:
            raise SheetError("the pack's lens ring was not found")
        c = np.linalg.lstsq(np.c_[2 * p[:, 0], 2 * p[:, 1], np.ones(len(p))], p[:, 0] ** 2 + p[:, 1] ** 2, rcond=None)[0]
        centre = (float(c[0]), float(c[1]))
    return centre[0], centre[1], float(np.sqrt(c[2] + c[0] ** 2 + c[1] ** 2))


MEDALLION_LEVEL = 38.0                           # luminance (0.3 r + 0.59 g + 0.11 b, 0..255) above which the knot's relief begins, looking inward from the ring's brass


def pack_medallion(page: np.ndarray, ring: tuple[float, float, float]) -> tuple[float, float, float]:
    """ARC-UI-4573: the knot medallion's visible outer edge in the pack frame, the way the eye reads the gap between the knot and the brass (centre x, y and radius in units of art 22; the frame is 4 px per unit). The pack's knot is
    not concentric with its own ring (the dark groove between them is 3.3 units at the top and 0.4 at the bottom), so the knot is centred by this circle, not by the ring. Edge definition: per angle (360), from the ring's inner edge `ring`
    (x, y, r) minus 0.25 unit inward, the first radius where the smoothed luminance (gaussian 0.21 unit) exceeds `MEDALLION_LEVEL`; a least squares circle through the 360 points, refitted five times without the points further than
    1.5 sd (or 0.3 unit) from it (about 200 stay: the knot's ridges are irregular)."""
    lum = ndi.gaussian_filter(page @ np.array([0.3, 0.59, 0.11]), 0.21 * 4)
    cx, cy, r = ring
    rs = np.arange(r - 0.25, r - 8.0, -0.02)
    pts = []
    for t in np.linspace(0, 2 * np.pi, 360, endpoint=False):
        v = ndi.map_coordinates(lum, [(cy + rs * np.sin(t)) * 4 - 0.5, (cx + rs * np.cos(t)) * 4 - 0.5], order=1, mode="nearest")
        hit = np.nonzero(v > MEDALLION_LEVEL)[0]
        if len(hit) == 0 or hit[0] == 0:
            continue                                           # no relief, or the brass itself at the start: not an edge
        pts.append((cx + rs[hit[0]] * np.cos(t), cy + rs[hit[0]] * np.sin(t)))
    if len(pts) < 200:
        raise SheetError("the pack's knot medallion was not found")
    p = np.array(pts)

    def circle(q: np.ndarray) -> tuple[float, float, float, float]:
        c = np.linalg.lstsq(np.c_[2 * q[:, 0], 2 * q[:, 1], np.ones(len(q))], q[:, 0] ** 2 + q[:, 1] ** 2, rcond=None)[0]
        radius = float(np.sqrt(c[2] + c[0] ** 2 + c[1] ** 2))
        return float(c[0]), float(c[1]), radius, float(np.std(np.hypot(q[:, 0] - c[0], q[:, 1] - c[1]) - radius))
    for _ in range(5):
        mx, my, mr, sd = circle(p)
        p = p[np.abs(np.hypot(p[:, 0] - mx, p[:, 1] - my) - mr) <= max(1.5 * sd, 0.3)]
        if len(p) < 100:
            raise SheetError("the pack's knot medallion was not found")
    mx, my, mr, _ = circle(p)
    return mx, my, mr


def lens_knot(plane: np.ndarray, pack_window: np.ndarray) -> tuple[np.ndarray, dict]:
    """ARC-UI-4573 (rule P): the knot of the lens from the pack's frame of art 22. The medallion (`pack_medallion`: its visible outer edge, measured with the lens ring part's inner brass edge `LENS_RING_VISIBLE` as the reference)
    is centred on the lens circle (`LENS_CENTRE`), 1:1 (`KNOT_SCALE`), so the dark groove between knot and brass is the same width all round (owner 2026-12-12: top and bottom were unequal). Cut at `KNOT_CUT` units about the lens
    centre by an anti-aliased circle. The pack's own gold ring is not used: a sample further than `PACK_CLAMP` units from the pack ring's centre (where its gold rises) is taken from that circle along the radius, which extends the dark
    groove smoothly. No ring is in the result: the one ring is the separate part (playbook rule 7)."""
    rx, ry, radius = pack_ring_inner(pack_window)
    mx, my, medallion_r = pack_medallion(pack_window, (rx, ry, LENS_RING_VISIBLE))
    scale = KNOT_SCALE
    shape = plane.shape[:2]
    yy, xx = np.mgrid[0:shape[0], 0:shape[1]]
    ux, uy = (xx + 0.5) / K - LENS_CENTRE[0], (yy + 0.5) / K - LENS_CENTRE[1]
    qx, qy = mx + ux / scale, my + uy / scale
    d = np.hypot(qx - rx, qy - ry)
    clamp = np.where(d > PACK_CLAMP, PACK_CLAMP / np.maximum(d, 1e-9), 1.0)
    px, py = (rx + (qx - rx) * clamp) * 4 - 0.5, (ry + (qy - ry) * clamp) * 4 - 0.5
    sigma = max(0.0, 4 / (K / scale) / 2 - 0.5)          # box-like pre-filter for the small minification (pack px per master px)
    source = np.stack([ndi.gaussian_filter(pack_window[..., c], sigma) for c in range(3)], -1)
    knot = np.stack([ndi.map_coordinates(source[..., c], [py, px], order=3, mode="nearest") for c in range(3)], -1)
    cover = cov_ellipse(shape, LENS_CENTRE[0], LENS_CENTRE[1], KNOT_CUT, KNOT_CUT)
    info = {"pack_ring_inner": {"centre": [round(rx, 3), round(ry, 3)], "radius": round(radius, 3)}, "pack_medallion": {"centre": [round(mx, 3), round(my, 3)], "radius": round(medallion_r, 3)},
            "medallion_minus_ring_pack_units": [round(mx - rx, 3), round(my - ry, 3)], "scale": round(scale, 4), "lens_centre": list(LENS_CENTRE), "cut_units": KNOT_CUT}
    return over(plane, np.clip(knot, 0, 255), cover), info


def pits(image: np.ndarray) -> np.ndarray:
    """The black sockets under the kit parts, at the original's centres."""
    shape = image.shape[:2]
    cover = np.zeros(shape)

    def add(c: np.ndarray) -> None:
        nonlocal cover
        cover = np.maximum(cover, c)

    for rect in (NAME_PIT, DERIVED_PIT, DIAL_PIT, PAGE_PIT, SCHEMES_WELL, *RULER_PITS):
        add(cov_rect(shape, rect))
    for row in range(4):
        for x in OVAL_X:
            add(cov_ellipse(shape, x, OVAL_Y + 40 * row, *OVAL_PIT))
        for pair in OVAL_SOCKETS:
            for x in pair:
                add(cov_ellipse(shape, x, OVAL_Y + 0.5 + 40 * row, SOCKET_R, SOCKET_R))
    for cx, cy in DISCS:
        add(cov_ellipse(shape, cx, cy, DISC_R, DISC_R))
        for x in DISC_SOCKETS:
            add(cov_ellipse(shape, x, cy, 5.5, 5.5))
    return over(image, 0.0, cover)


def resize_area(array: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    channels = [np.asarray(Image.fromarray(np.clip(array[..., c], 0, 255).astype(np.float32), "F").resize(size, Image.BOX)) for c in range(array.shape[2])]
    return np.stack(channels, -1)


def backdrop(plank: np.ndarray, strips: np.ndarray, pack_window: np.ndarray | None = None) -> tuple[np.ndarray, dict]:
    """The background as RGB floats and the numbers; with the pack's frame of art 22 the lens carries the knot (ARC-UI-4573), without it the lens is plain wood."""
    shadowed = plank * (1 - shadow_of(np.zeros(plank.shape[:2]), SHEET_SHADOWS, K))[..., None]
    plane, numbers = fb.plank_plane(shadowed, strips, SHEET_SHADE)
    plane = plane * divider_ratio(plane.shape[:2])[..., None]
    plane = plane * recess_edges(plane.shape[:2])[..., None]
    if pack_window is not None:
        plane, knot = lens_knot(plane, pack_window)
        numbers = {**numbers, "lens_knot": knot}
    out = pits(tab_sockets(plane))
    return np.clip(np.rint(out), 0, 255), numbers


def inpaint(image: np.ndarray, mask: np.ndarray) -> np.ndarray:
    """Fill the masked pixels from their surround by normalised convolution over growing scales (a smooth fill: the removed disc leaves no ring, the pipework round it stays)."""
    known = (~mask).astype(float)
    out = image * known[..., None]
    filled = np.zeros(mask.shape, bool)
    result = image.copy()
    for sigma in (1.5, 3, 6, 12, 24):
        num = np.stack([ndi.gaussian_filter(out[..., c], sigma) for c in range(3)], -1)
        den = ndi.gaussian_filter(known, sigma)
        guess = num / np.maximum(den, 1e-6)[..., None]
        take = mask & ~filled & (den > 0.35)
        result[take] = guess[take]
        filled |= take
    return np.where(mask[..., None], result, image)


def pack_page(path: Path) -> np.ndarray:
    image = Image.open(path).convert("RGB")
    if image.size != (PAGE_UNITS[0] * 4, PAGE_UNITS[1] * 4):
        raise SheetError(f"{path}: {image.size}, not 4 px per unit of 235 x 325")
    return np.asarray(image, float)


def olive_centre(page: np.ndarray, guess: tuple[float, float], reach: float = 6.0) -> tuple[float, float]:
    """The pack's dome near `guess` (panel units): the bbox centre of the olive pixels."""
    r, g, b = page[..., 0], page[..., 1], page[..., 2]
    dome = (g >= r - 10) & (g > b * 1.4) & (r > 20) & (g < 120)
    x0, x1, y0, y1 = (int((guess[0] - reach) * 4), int((guess[0] + reach) * 4), int((guess[1] - reach) * 4), int((guess[1] + reach) * 4))
    box = ndi.binary_opening(dome[y0:y1, x0:x1], iterations=3)
    ys, xs = np.nonzero(box)
    if len(xs) < 400:
        raise SheetError(f"no dome near {guess}")
    return (x0 + (xs.min() + xs.max() + 1) / 2) / 4, (y0 + (ys.min() + ys.max() + 1) / 2) / 4


def ring_centre(page: np.ndarray, guess: tuple[float, float], reach: float = 2.5) -> tuple[float, float]:
    """The pack's brass ring near `guess` (panel units) by a crest fit of its gold (r - b), radius 10..13."""
    gold = ndi.gaussian_filter(page[..., 0] - page[..., 2], 1.6)
    ang = np.linspace(0, 2 * np.pi, 72, endpoint=False)

    def ring(cx: float, cy: float, r: float) -> float:
        return float(ndi.map_coordinates(gold, [(cy + r * np.sin(ang)) * 4 - 0.5, (cx + r * np.cos(ang)) * 4 - 0.5], order=1, mode="nearest").mean())

    best = None
    for cx in np.arange(guess[0] - reach, guess[0] + reach + 1e-9, 0.25):
        for cy in np.arange(guess[1] - reach, guess[1] + reach + 1e-9, 0.25):
            score = max(ring(cx, cy, r) - 0.5 * (ring(cx, cy, r + 2.0) + ring(cx, cy, r - 2.5)) for r in (10.5, 11.0, 11.5, 12.0, 12.5))
            if best is None or score > best[0]:
                best = (score, cx, cy)
    assert best is not None
    return best[1], best[2]


def punch(page: np.ndarray, found: tuple[float, float], erase: float, pit_at: tuple[float, float], pit: float) -> np.ndarray:
    """Inpaint the pack's round button (a disc of `erase` units at its own centre `found`) and put the black socket at the original's centre `pit_at`."""
    shape = page.shape[:2]
    mask = cov_ellipse(shape, found[0], found[1], erase, erase, scale=4.0) > 0.5
    filled = inpaint(page, mask)
    return over(filled, 0.0, cov_ellipse(shape, pit_at[0], pit_at[1], pit, pit, scale=4.0))


def skills_page(page: np.ndarray) -> tuple[np.ndarray, dict]:
    centres = {}
    for row in range(4):
        for side, (x, y) in enumerate(SKILL_DISC_X):
            at = (x, y + 66 * row)
            found = olive_centre(page, at)
            page = punch(page, found, SKILL_DISC_ERASE, at, SKILL_DISC_PIT)
            centres[f"row{row}_{'minus' if side == 0 else 'plus'}"] = {"original": [round(at[0], 2), round(at[1], 2)], "pack": [round(found[0], 2), round(found[1], 2)]}
    return page, centres


def skills_tabs(page: np.ndarray) -> np.ndarray:
    """ARC-UI-5969: the head of the skills page (the pack's frame, 4 px per unit) without the four painted wells: the iron goes on under the buttons (`iron_fill`), and a small black pit the button always covers
    marks its place for `page_sockets.py`. Replaces the flat ring of ARC-UI-4571, round which the well's dark rim showed as an arc."""
    head = page[:int(62 * 4)]
    shape = head.shape[:2]
    yy, xx = (np.mgrid[:shape[0], :shape[1]] + 0.5) / 4
    hole = np.zeros(shape, bool)
    for x, y in SKILL_TAB_WELLS:
        hole |= np.hypot(xx - x, yy - y) < SKILL_TAB_ERASE
    x0, y0, x1, y1 = SKILL_IRON
    iron = (xx > x0) & (xx < x1) & (yy > y0) & (yy < y1)
    for x, y in SKILL_RIVETS:
        iron &= np.hypot(xx - x, yy - y) > 4
    head = iron_fill.fill(head, hole, iron)
    for x, y in SKILL_TAB_PITS:
        head = over(head, 0.0, cov_ellipse(shape, x, y, SKILL_TAB_PIT, SKILL_TAB_PIT, scale=4.0))
    return np.concatenate([head, page[head.shape[0]:]])


def spells_page(page: np.ndarray) -> tuple[np.ndarray, dict]:
    centres = {}
    places = [(x, 15) for x in SPELL_TABS_ONE] + [(x, 40) for x in SPELL_TABS_TWO]
    for i, (x, y) in enumerate(places):
        at = (x + SPELL_CENTRE[0], y + SPELL_CENTRE[1])
        found = ring_centre(page, at)
        page = punch(page, found, SPELL_ERASE, at, SPELL_PIT)
        centres[f"college{i}"] = {"original": [round(at[0], 2), round(at[1], 2)], "pack": [round(found[0], 2), round(found[1], 2)]}
    return page, centres


def pages(pack_dir: Path) -> dict[str, tuple[np.ndarray, dict]]:
    out = {}
    for ident, stem in PAGE_FILES.items():
        path = pack_dir / PAGE_DIR.get(stem, PACK_PANELS) / f"{stem}-f000.png"
        if not path.is_file():
            raise SheetError(f"{path} not found")
        page, info = pack_page(path), {}
        if ident == "sheet.skills_window":
            page, info = skills_page(page)
            page = skills_tabs(page)
        elif ident == "sheet.char_spells":
            page, info = spells_page(page)
        rgb = np.clip(np.rint(resize_area(page, PAGE_PX)), 0, 255)
        out[ident] = (np.dstack([rgb, np.full(rgb.shape[:2], 255.0)]), info)
    return out


def save_rgba(array: np.ndarray, path: Path) -> None:
    rgba = array if array.shape[2] == 4 else np.dstack([array, np.full(array.shape[:2], 255.0)])
    Image.fromarray(rgba.astype(np.uint8), "RGBA").save(path)


def build(local_root: Path, pack_dir: Path, out: Path) -> dict:
    window = pack_dir / PACK_WINDOW
    if not window.is_file():
        raise SheetError(f"{window} not found")
    pack_window = np.asarray(Image.open(window).convert("RGB"), float)
    if pack_window.shape[:2] != (1600, 3200):
        raise SheetError(f"{window}: not 4 px per unit of 800 x 400")
    bare = pk.bare_plank(local_root)
    image, numbers = backdrop(pk.load(local_root, bare), ss.kit_screen(local_root), pack_window)
    out.mkdir(parents=True, exist_ok=True)
    save_rgba(image, out / f"{BACKDROP}.png")
    files = {BACKDROP: hashlib.sha256((out / f"{BACKDROP}.png").read_bytes()).hexdigest()}
    centres = {}
    for ident, (page, info) in pages(pack_dir).items():
        save_rgba(page, out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
        if info:
            centres[ident] = info
    record = {"schema": "steamwoven-sheet-backdrop/2", **numbers, "page_discs": centres, "outputs": files}
    (out / "sheet.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def default_local_root() -> Path:
    return fb.default_local_root()


def self_test() -> int:
    import unittest
    import test_sheet_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_sheet_backdrop))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    b.add_argument("--out", type=Path)
    b.add_argument("--local-root", type=Path)
    b.add_argument("--pack", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or default_local_root()
    out = args.out or root / "work" / "2929" / "masters"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    pack = args.pack or Path.home() / "Library" / "Application Support" / "Arcanum Steamwoven Game" / "hd-packs" / "interface-redraw-4x"
    try:
        record = build(root, pack, out)
    except (SheetError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"sheet_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("seams",)}, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
