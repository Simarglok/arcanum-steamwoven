#!/usr/bin/env python3
"""ARC-UI-3205 (batch B-BUTTONS, slice 5, part one): the three OVAL BOXES of the inventory, loot and barter windows (Drop 224, Use 342, Gamble 345; 80 x 43 units, one frame each) with their lit (ON 225, 343, 344) and refused
(ILL 348, 347, 346) states, as kit parts by the owner's PACK-FIRST rule (2026-11-25, TRD SWI-KIT-5 "Pack-first"): when the old generated HD pack (`local/hd-packs/interface-redraw-4x`, ARC-RES-095) has a good frame of a part, the part is that
frame with an analytic alpha; generation (Codex, rule E, rule F) is only for parts the pack lacks. The pack's frames of these nine arts are good (a painted hand, dice with their dots, the brass ring, green and red corners): nothing is generated.

    python3 -B tools/steamwoven_ui/parchment_kit.py build [--out DIR] [--only NAME,...] [--dry-run] [--local-root DIR]    (the nine parts -> masters/ and provenance/rule/)
    python3 -B tools/steamwoven_ui/parchment_kit.py pages [--out DIR] [--only NAME,...] [--dry-run] [--local-root DIR]    (ARC-UI-3310: the page-turn arrows and the bookmark buttons, 24 parts -> masters/ and provenance/rule/)
    python3 -B tools/steamwoven_ui/parchment_kit.py sheet --out FILE [--zoom N] [--local-root DIR]                       (original | the new part on a wood stand-in, English labels; needs ImageMagick)
    python3 -B tools/steamwoven_ui/parchment_kit.py self-test

The parts (TRD SWI-KIT-5; all at the face's size, 288 x 156 px, the 80 x 43 unit frame at 3.6 px per unit snapped to the 6 px grid):

* `plate.<name>` the idle face: the pack's idle frame, resampled (Lanczos) to the master, with the alpha below.
* `state.<on_name>`, `state.<ill_name>` the lit and the refused face: the pack's frames of those states, the same way (the green and the red corners are kept).

The alpha is analytic (no stair of old pixels, no old background): the union of the ring's ellipse and the four corner triangles. The old frame is a rectangle: between the gold ring and the four dark corners it holds old WOOD, which on the new
wood of the window surface would be a patch (owner decision, #3101). The ring's ellipse has semi-axes `RING` px about `RING_CENTRE`, and the ring itself, which the pack drew up to
0.4 unit off the original's place (another way in each frame), is moved onto the original's ellipse (`ring_to_place`, ARC-UI-5368; the symbol and the corners stay); the corners are the rectangle minus a larger ellipse (`CORNER`: the ellipse fitted on the original to the inner edges of its four dark corners, ARC-UI-3290, refitted to 157 x 92.5 by ARC-UI-5368, against the ring's 141 x 78
on the 2880 px master, here scaled to the 288 px frame); all edges are anti-aliased by `SAMPLES` x `SAMPLES` samples per pixel. The corners are lamps (dark at rest, green when lit, red when refused) that stand
one unit inside the frame (`LAMP_BOX`); the outermost unit is clear: between the lamps it is old wood, beside them the original has the
lamp's own thin dark rim, which is left out on purpose (ARC-UI-5368: opaque, the pack's near-black strip drew a rectangle on the new wood). The soft shadow of the oval on the wood is the surface's (`surface_compose.py` `disc_boxes`, #3249), not the part's.

ARC-UI-3310 (slice 5c) adds the second family of this tool, `pages`: the four page-turn arrows of the logbook and the reading window (arts 272, 273, 495, 496: 18 x 22 units, an outline arrow and a ribbon on a flat patch of the page,
three frames) and the two round bookmark buttons (751, 752: 23 x 23 units, a dark button with a blue tick or a red cross in a thin brass ring, three frames). By the same pack-first rule the part of every state is the old HD pack's frame
(idle f000, pressed f001, hover f002; the original's and the pack's pressed and hover frames of the four arrows are the same picture): the logbook's arrows (272, 273) are the frame resampled to the master, opaque (the patch is a piece of the page and is
as light as the kit page around it); the reading window's (495, 496) are the arrow's ink alone, cut from that frame to alpha by difference, because no kit page lies under them and an opaque patch shows as a lighter square
(ARC-UI-5216); the bookmark buttons the frame cut to the ring's circle by the analytic round alpha of `school_kit.round_part` (owner decision of #3204, 2026-11-25: round buttons take the pack's frames as they
are). Per button `plate.<name>` (idle), `plate.<name>_hover` and `plate.<name>_pressed` (the pack's frame of that state in full: laid over the idle face it replaces it), and `glyph.<name>` (an EMPTY layer at the plate's size: the symbol
is in the frame). The pack frames match the original's at the original's own pixel grid (the 4 x 4 box average of the pack frame differs from the original frame by 0.2 to 0.5 grey levels at offset 0 for the idle frames, no shift at all).
Nothing here holds art: every picture is read from and written to the ignored `local/`. Standard library only (`pngio.py`); ImageMagick for the resampling and `sheet`.
Exit 0 = done, 1 = a check failed, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import shutil
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

HERE = Path(__file__).resolve().parent
try:
    from . import pngio, prompt_library, school_kit
except ImportError:  # run as a script
    sys.path.insert(0, str(HERE))
    import pngio  # type: ignore
    import prompt_library  # type: ignore
    import school_kit  # type: ignore

TOOL_VERSION = 3
UNITS = (80, 43)                 # the original frame, in units
MASTER = (288, 156)              # 80 x 3.6 = 288, 43 x 3.6 = 154.8 snapped to the 6 px grid (kit.json)
CENTRE = (142.5, 78.0)           # the corner ellipse's centre in master px (the pack's ring is a pixel and a half left of the frame's middle, as the original's: ring box 2532 to 2814 in a plate 2531 to 2817)
RING = (141.5, 78.5)             # the ring's ellipse: semi-axes in master px, measured on the pack frame's brass (141 x 78 on the 2880 px master of ARC-UI-3290) with its dark outline
RING_CENTRE = (143.0, 77.3)      # the ring cut's centre: the original's ridge centre (`RING_AT`) in master px
CORNER = (157.0, 92.5)           # the corner ellipse: semi-axes in master px, fitted to the inner edges of the original's lamps (12 units along the top row, 8.5 down the side; ARC-UI-5368: the 160 x 98 of ARC-UI-3290 cut into them); the lamps are `LAMP_BOX` outside it
LAMP_BOX = (1.0, 1.0, 79.0, 42.0)  # units: the rectangle the four corner lamps stand in (x0, y0, x1, y1). The frame's outermost unit is left out: old wood between the lamps, the lamps' own thin dark rim beside them; opaque, the pack's near-black strip drew a rectangle on the new wood (ARC-UI-5368)
RING_AT = (39.73, 21.31, 37.32, 20.75)  # units: the gold ridge of the ring in the original's nine frames (one ellipse: centre x, y, semi-axes; ARC-UI-5368)
PACK_RING_AT = {                 # units: the same ridge in each of the pack's frames (4 x 4 box average to the original's grid, the same ellipse fit): up to 0.4 off the original's, so `ring_to_place` moves the ring band
    "drop_off": (39.87, 21.15, 37.25, 21.06), "drop_on": (39.65, 21.42, 37.37, 20.69), "drop_ill": (39.69, 21.30, 37.27, 20.89),
    "use_box_off": (39.92, 21.61, 37.19, 20.66), "use_box_on": (39.77, 21.62, 37.21, 20.70), "use_box_ill": (39.93, 21.56, 37.14, 20.70),
    "gamble_box_off": (39.94, 21.68, 37.17, 20.68), "gamble_box_on": (39.67, 21.44, 37.30, 20.90), "gamble_box_ill": (39.84, 21.68, 37.14, 20.76),
}
RING_BAND = (0.80, 0.93, 1.07, 1.12)    # of the ridge ellipse's radius: the move grows from 0 to full between the first two and fades between the last two (the parchment's middle with the symbol and the lamps stay)
SAMPLES = 4                      # anti-aliasing samples per pixel side
PACK_SIZE = (320, 172)           # the pack's frames, 4 x the original's units
PACK_DIR = ("hd-packs", "interface-redraw-4x")
PACK_FOLDERS = ("interface/inventory/buttons", "interface/inventory/panels")
LABEL_FONT = "/System/Library/Fonts/Supplemental/Arial.ttf"  # the labels of a composite are English (project rule)
STAND_IN = (62, 44, 30)          # the wood stand-in of a composite

Image = pngio.Image


class ParchmentError(Exception):
    pass


@dataclass(frozen=True)
class Box:
    art: int
    folder: str
    name: str          # `plate.<name>`; the pack frame is `<name>-f000.png`
    on_art: int
    on_folder: str
    on_name: str       # `state.<on_name>`
    ill_art: int
    ill_folder: str
    ill_name: str      # `state.<ill_name>`


BOXES = (
    Box(224, "224-Drop_OFF", "drop_off", 225, "225-Drop_ON", "drop_on", 348, "348-Drop_ILL", "drop_ill"),
    Box(342, "342-Use_Box_OFF", "use_box_off", 343, "343-Use_Box_ON", "use_box_on", 347, "347-Use_Box_ILL", "use_box_ill"),
    Box(345, "345-Gamble_Box_OFF", "gamble_box_off", 344, "344-Gamble_Box_ON", "gamble_box_on", 346, "346-Gamble_Box_ILL", "gamble_box_ill"),
)


def part_ids(box: Box) -> list[str]:
    """The three kit parts of a box by id: the idle face, the lit face, the refused face."""
    return [f"plate.{box.name}", f"state.{box.on_name}", f"state.{box.ill_name}"]


def pack_name(ident: str) -> str:
    """The pack frame's art name of a part id (`plate.use_box_off` -> `use_box_off`)."""
    return ident.split(".", 1)[1]


def all_part_ids() -> list[str]:
    return [i for b in BOXES for i in part_ids(b)]


# --- the analytic alpha --------------------------------------------------------------------------------------------------

def coverage(x: int, y: int, size: tuple[int, int] = MASTER) -> float:
    """The share of pixel (x, y) that is part: inside the ring's ellipse, or in `LAMP_BOX` outside the corner ellipse (the four corner lamps), by SAMPLES x SAMPLES samples. The ring's ellipse stands on `RING_CENTRE`, the corner ellipse on `CENTRE`."""
    w, h = size
    cx, cy = CENTRE[0] * w / MASTER[0], CENTRE[1] * h / MASTER[1]
    rx, ry = RING_CENTRE[0] * w / MASTER[0], RING_CENTRE[1] * h / MASTER[1]
    ra, rb = RING[0] * w / MASTER[0], RING[1] * h / MASTER[1]
    ca, cb = CORNER[0] * w / MASTER[0], CORNER[1] * h / MASTER[1]
    x0, y0, x1, y1 = LAMP_BOX[0] * w / UNITS[0], LAMP_BOX[1] * h / UNITS[1], LAMP_BOX[2] * w / UNITS[0], LAMP_BOX[3] * h / UNITS[1]
    hit = 0
    for j in range(SAMPLES):
        for i in range(SAMPLES):
            sx, sy = x + (i + 0.5) / SAMPLES, y + (j + 0.5) / SAMPLES
            px, py = sx - cx, sy - cy
            inside_ring = ((sx - rx) / ra) ** 2 + ((sy - ry) / rb) ** 2 <= 1.0
            outside_corner = (px / ca) ** 2 + (py / cb) ** 2 > 1.0 and x0 <= sx < x1 and y0 <= sy < y1
            hit += inside_ring or outside_corner
    return hit / (SAMPLES * SAMPLES)


def alpha_plane(size: tuple[int, int] = MASTER) -> list[float]:
    return [coverage(x, y, size) for y in range(size[1]) for x in range(size[0])]


# --- the parts ------------------------------------------------------------------------------------------------------------

def pack_root(local: Path) -> Path:
    return local.parent / PACK_DIR[0] / PACK_DIR[1]


def pack_frame(local: Path, name: str) -> Path:
    """The pack's frame of an art name, or an error naming where it was looked for (every state of every box must be there)."""
    root = pack_root(local)
    for folder in PACK_FOLDERS:
        path = root / folder / f"{name}-f000.png"
        if path.is_file():
            return path
    raise ParchmentError(f"the HD pack has no frame {name}-f000.png under {root} ({', '.join(PACK_FOLDERS)})")


def need_magick() -> None:
    if shutil.which("magick") is None:
        raise ParchmentError("ImageMagick (`magick`) is needed for this command")


def resampled(path: Path, work: Path) -> Image:
    """A pack frame at the master size (Lanczos); a frame of another size than the pack's is refused."""
    source = pngio.read(path)
    if (source.w, source.h) != PACK_SIZE:
        raise ParchmentError(f"{path}: {source.w} x {source.h}, a pack frame of a box is {PACK_SIZE[0]} x {PACK_SIZE[1]}")
    need_magick()
    out = work / f"{path.stem}-master.png"
    subprocess.run(["magick", str(path), "-filter", "Lanczos", "-resize", f"{MASTER[0]}x{MASTER[1]}!", f"PNG32:{out}"], check=True)
    return pngio.read(out)


def band_weight(r: float) -> float:
    """How much of the ring's move a point at radius `r` of the ridge ellipse takes (`RING_BAND`, smooth steps)."""
    a, b, c, d = RING_BAND
    t = (r - a) / (b - a) if r < b else (d - r) / (d - c)
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def ring_to_place(frame: Image, name: str) -> Image:
    """The frame with its ring moved onto the original's ellipse (ARC-UI-5368): each point of the ring band is read (bilinear) where the pack's own ring has it, the symbol and the lamps stay where they are."""
    cx, cy, a, b = RING_AT
    px, py, pa, pb = PACK_RING_AT[name]
    ux, uy = frame.w / UNITS[0], frame.h / UNITS[1]
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for y in range(frame.h):
        for x in range(frame.w):
            gx, gy = (x + 0.5) / ux, (y + 0.5) / uy
            u, v = (gx - cx) / a, (gy - cy) / b
            weight = band_weight(math_hypot(u, v))
            if weight <= 0.0:
                continue
            sx = max(0.0, min(frame.w - 1.0, (gx + weight * (px + pa * u - gx)) * ux - 0.5))
            sy = max(0.0, min(frame.h - 1.0, (gy + weight * (py + pb * v - gy)) * uy - 0.5))
            i, j = min(int(sx), frame.w - 2), min(int(sy), frame.h - 2)
            fx, fy = sx - i, sy - j
            o, at = (y * frame.w + x) * 4, (j * frame.w + i) * 4
            for c in range(4):
                top = frame.data[at + c] * (1 - fx) + frame.data[at + 4 + c] * fx
                low = frame.data[at + frame.w * 4 + c] * (1 - fx) + frame.data[at + frame.w * 4 + 4 + c] * fx
                out.data[o + c] = int(round(top * (1 - fy) + low * fy))
    return out


def with_alpha(frame: Image, plane: list[float]) -> Image:
    """The frame with the analytic alpha (the frame's own alpha, opaque in the pack, times the coverage); the colour of a clear pixel is stored as 0 0 0 0."""
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for i, c in enumerate(plane):
        o = i * 4
        a = int(round(frame.data[o + 3] * c))
        out.data[o:o + 4] = bytes((frame.data[o], frame.data[o + 1], frame.data[o + 2], a)) if a else bytes(4)
    return out


def build_parts(local: Path, only: set[str] | None = None) -> dict[str, Image]:
    """Every part by id (a box's three, or those of `only`), each its pack frame at the master with the analytic alpha."""
    plane = alpha_plane()
    parts: dict[str, Image] = {}
    with tempfile.TemporaryDirectory() as tmp:
        for box in BOXES:
            if only and box.name not in only:
                continue
            for ident in part_ids(box):
                parts[ident] = with_alpha(ring_to_place(resampled(pack_frame(local, pack_name(ident)), Path(tmp)), pack_name(ident)), plane)
    return parts


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def record_of(ident: str, local: Path, image_path: Path) -> dict:
    """The provenance record of a rule-made part (SWI-GEN-6): no generator, the rule and the hash of the pack frame it took."""
    source = pack_frame(local, pack_name(ident))
    return {"part": ident, "rule": "parchment_kit", "tool_version": TOOL_VERSION, "method": "pack-first", "date": datetime.date.today().isoformat(),
            "sources": {str(source.relative_to(local.parent)): sha256_file(source)},
            "parameters": {"centre": list(CENTRE), "ring": list(RING), "ring_centre": list(RING_CENTRE), "ring_at": list(RING_AT), "pack_ring_at": list(PACK_RING_AT[pack_name(ident)]), "ring_band": list(RING_BAND), "corner": list(CORNER), "lamp_box": list(LAMP_BOX), "samples": SAMPLES, "master": list(MASTER), "pack_size": list(PACK_SIZE)},
            "image_sha256": sha256_file(image_path), "image_size": list(MASTER), "run_by": "agent"}


# --- the page buttons (ARC-UI-3310, slice 5c) ----------------------------------------------------------------------------

PAGE_STATE_FRAMES = {"idle": 0, "hover": 2, "pressed": 1}   # the pack's frame of each state (the original's order: f0 idle, f1 pressed, f2 hover)
BOOKMARK_CIRCLE = (23, 23, 11.55, 11.55, 11.4, 0.4)   # art size in units, the ring's centre and outer gold radius in units (centre: the opaque shape of the original's frames fitted by lattice, 11.55 / 11.55; radius 11.4: the cut at 11.8 keeps the brass ring's whole mass, the sum of R - B over the ring zone 10.4 to 12.2 units equal to the original's within 1 %, where 11.2 kept 85 %), the half unit of the dark outline the cut keeps
ARROW_MASTER = (66, 78)          # 18 x 22 units at 3.6 px per unit, snapped to the 6 px grid (kit.json)
BOOKMARK_MASTER = (84, 84)       # 23 x 23 units, the same rule


@dataclass(frozen=True)
class PageButton:
    art: int
    folder: str        # the census frame folder (`census/frames/<folder>/f<n>.png`)
    name: str          # `plate.<name>`, the pack's art name
    kind: str          # `arrow` (opaque patch), `ink` (the arrow's ink alone over alpha) or `round` (cut to the ring's circle)
    master: tuple[int, int]


PAGE_BUTTONS = (
    PageButton(272, "272-PageTurn_L", "pageturn_l", "arrow", ARROW_MASTER),
    PageButton(273, "273-PageTurn_R", "pageturn_r", "arrow", ARROW_MASTER),
    PageButton(495, "495-WrtnBookLArro", "wrtnbooklarro", "ink", ARROW_MASTER),
    PageButton(496, "496-WrtnBookRArro", "wrtnbookrarro", "ink", ARROW_MASTER),
    PageButton(751, "751-BookmarkButt", "bookmarkbutt", "round", BOOKMARK_MASTER),
    PageButton(752, "752-UnBookmarkButt", "unbookmarkbutt", "round", BOOKMARK_MASTER),
)


def page_part_ids(button: PageButton) -> list[str]:
    """The four kit parts of a page button: the idle face, the empty glyph, the hover face and the pressed face."""
    return [f"plate.{button.name}", f"glyph.{button.name}", f"plate.{button.name}_hover", f"plate.{button.name}_pressed"]


def all_page_part_ids() -> list[str]:
    return [i for b in PAGE_BUTTONS for i in page_part_ids(b)]


def bookmark_circle() -> "school_kit.Circle":
    w, h, cx, cy, radius, trim = BOOKMARK_CIRCLE
    return school_kit.Circle(w, h, cx, cy, radius, trim)


def page_frame_state(ident: str) -> str:
    return "hover" if ident.endswith("_hover") else "pressed" if ident.endswith("_pressed") else "idle"


def page_frame(local: Path, button: PageButton, state: str) -> tuple[Path, str]:
    """The pack's frame of a state and the sha12 its index states; all three frames must be there."""
    try:
        return school_kit.pack_path(local.parent, button.name, PAGE_STATE_FRAMES[state])
    except school_kit.SchoolError as error:
        raise ParchmentError(str(error)) from error


def lanczos(path: Path, size: tuple[int, int], work: Path) -> Image:
    """A pack frame at the master size (Lanczos, the way the boxes are cut)."""
    need_magick()
    out = work / f"{path.parent.name}-{path.stem}-master.png"
    subprocess.run(["magick", str(path), "-filter", "Lanczos", "-resize", f"{size[0]}x{size[1]}!", f"PNG32:{out}"], check=True)
    return pngio.read(out)


def check_pack_frame(button: PageButton, frame: Image, state: str) -> None:
    """The pack frame must be 4 x the art (a frame of another aspect would be stretched out of shape), the arrows' patch fully opaque, and the bookmark's disc without a hole."""
    units = (23, 23) if button.kind == "round" else (18, 22)
    if (frame.w, frame.h) != (units[0] * 4, units[1] * 4):
        raise ParchmentError(f"{button.name} {state}: the pack frame is {frame.w} x {frame.h}, expected {units[0] * 4} x {units[1] * 4}")
    if button.kind != "round":
        if any(frame.data[i] != 255 for i in range(3, len(frame.data), 4)):
            raise ParchmentError(f"{button.name} {state}: the pack frame of a page patch must be opaque")
        return
    circle = bookmark_circle()
    for y in range(frame.h):
        for x in range(frame.w):
            if math_hypot((x + 0.5) / 4 - circle.cx, (y + 0.5) / 4 - circle.cy) < circle.radius - 1.0 and frame.data[(y * frame.w + x) * 4 + 3] != 255:
                raise ParchmentError(f"{button.name} {state}: the pack frame has a hole inside the ring at {x},{y}")


def math_hypot(a: float, b: float) -> float:
    return (a * a + b * b) ** 0.5


PAPER_KEEP = 0.25        # the share of the pack's paper grain that stays (the pack's 4 x redraw adds fibres and specks the flat original and the kit's own page do not have)
PAPER_RADIUS = 3         # master px: the window of the paper's low-pass
PAPER_INK_FROM = 12.0    # luma levels below the paper where a pixel starts to count as the symbol's ink (kept whole)
PAPER_INK_SPAN = 22.0    # ... and the span over which it becomes fully ink


def calm_paper(frame: Image) -> Image:
    """The arrow patch with the paper's grain brought down to `PAPER_KEEP` of the pack's: the paper (everything that is not the symbol's ink) goes towards its own low-pass (a box mean over the paper pixels only, so the ink never bleeds
    into it), the ink (a pixel darker than the paper by `PAPER_INK_FROM` levels, fully at `PAPER_INK_FROM + PAPER_INK_SPAN`) is kept as it is. Target (ARC-UI-3310): the paper's fine-scale RMS (5 x 5 high-pass over ink-free pixels) at most 1.5 times
    the kit page's own (1.19 at 3.6 px per unit)."""
    w, h = frame.w, frame.h
    lum = [0.299 * frame.data[i * 4] + 0.587 * frame.data[i * 4 + 1] + 0.114 * frame.data[i * 4 + 2] for i in range(w * h)]
    weight = [1.0] * (w * h)          # the paper share of each pixel, refined in two passes
    low = [(0.0, 0.0, 0.0)] * (w * h)
    for _ in range(2):
        for y in range(h):
            for x in range(w):
                sw = sr = sg = sb = 0.0
                for j in range(max(0, y - PAPER_RADIUS), min(h, y + PAPER_RADIUS + 1)):
                    for i in range(max(0, x - PAPER_RADIUS), min(w, x + PAPER_RADIUS + 1)):
                        k = j * w + i
                        a = weight[k]
                        sw += a
                        sr += a * frame.data[k * 4]
                        sg += a * frame.data[k * 4 + 1]
                        sb += a * frame.data[k * 4 + 2]
                low[y * w + x] = (sr / sw, sg / sw, sb / sw) if sw > 1e-6 else (frame.data[(y * w + x) * 4], frame.data[(y * w + x) * 4 + 1], frame.data[(y * w + x) * 4 + 2])
        for k in range(w * h):
            lp = 0.299 * low[k][0] + 0.587 * low[k][1] + 0.114 * low[k][2]
            ink = max(0.0, min(1.0, (lp - lum[k] - PAPER_INK_FROM) / PAPER_INK_SPAN))
            weight[k] = 1.0 - ink
    out = Image(w, h, bytearray(frame.data))
    for k in range(w * h):
        paper = weight[k]
        for c in range(3):
            calm = low[k][c] + PAPER_KEEP * (frame.data[k * 4 + c] - low[k][c])
            out.data[k * 4 + c] = max(0, min(255, int(round(frame.data[k * 4 + c] * (1 - paper) + calm * paper))))
    return out


CUT_FROM = 12.0          # luma levels below the paper where a pixel joins the ink of the symbol
CUT_SEED = 34.0          # ... and the darkness at which the ink starts: a weaker pixel counts only next to such a one (the pack's paper fibres and specks stay out)
CUT_GROW = 2             # master px the ink's mask grows from its seeds through the weaker pixels (the anti-aliased fringe)
CUT_PAPER_RADIUS = 6     # master px: the window of the paper's colour under the ink (the mean of the pixels outside the mask)
CUT_MIN_ALPHA = 0.12     # a coverage below this is paper grain, cleared
CUT_FULL = 0.9           # the share of the way to the ink colour that already is solid: a stroke's middle is not the darkest fifth, and must not let the page through
CUT_SOLID = 0.6          # from this coverage the pixel's own unmixed colour is used; below it the unmixed colour is too noisy and fades into the state's ink colour


def cut_ink(frame: Image) -> Image:
    """The arrow of a reading-window patch without its paper (ARC-UI-5216, playbook rule 5, difference cut): the window's page is the player's own background, lighter or darker than the pack's patch, so an opaque patch shows as a square.
    The paper under the symbol is the mean of the pixels around it, a pixel's coverage is how far it goes from that paper towards the state's ink colour (the mean of its darkest fifth), and the colour is the pixel with the paper taken out.
    Every pixel outside the ink's mask is clear."""
    w, h = frame.w, frame.h
    rgb = [tuple(frame.data[i * 4:i * 4 + 3]) for i in range(w * h)]
    lum = [0.299 * r + 0.587 * g + 0.114 * b for r, g, b in rgb]
    paper_lum = sorted(lum)[int(len(lum) * 0.7)]

    def around(k: int, radius: int):
        x, y = k % w, k // w
        for j in range(max(0, y - radius), min(h, y + radius + 1)):
            for i in range(max(0, x - radius), min(w, x + radius + 1)):
                yield j * w + i

    mask = [paper_lum - v >= CUT_SEED for v in lum]
    for _ in range(CUT_GROW):
        mask = [mask[k] or (paper_lum - lum[k] >= CUT_FROM and any(mask[n] for n in around(k, 1))) for k in range(w * h)]
    if not any(mask) or all(mask):
        raise ParchmentError("no ink to cut: the pack frame holds no symbol darker than its paper")
    clean = [not any(mask[n] for n in around(k, 1)) for k in range(w * h)]

    def paper(k: int) -> tuple[float, float, float]:
        radius = CUT_PAPER_RADIUS
        while True:
            near = [rgb[n] for n in around(k, radius) if clean[n]]
            if near or radius > max(w, h):
                break
            radius *= 2
        if not near:
            raise ParchmentError("no clean paper around the symbol")
        return tuple(sum(p[c] for p in near) / len(near) for c in range(3))

    dark = sorted((k for k in range(w * h) if mask[k]), key=lambda k: lum[k])
    core = dark[:max(1, len(dark) // 5)]
    ink = tuple(sum(rgb[k][c] for k in core) / len(core) for c in range(3))
    out = Image.blank(w, h)
    for k in dark:
        under = paper(k)
        span = [under[c] - ink[c] for c in range(3)]
        norm = sum(v * v for v in span)
        alpha = max(0.0, min(1.0, sum((under[c] - rgb[k][c]) * span[c] for c in range(3)) / norm / CUT_FULL)) if norm else 0.0
        if alpha < CUT_MIN_ALPHA:
            continue
        own = max(0.0, min(1.0, (alpha - 0.25) / (CUT_SOLID - 0.25)))
        for c in range(3):
            unmixed = max(0.0, min(255.0, (rgb[k][c] - (1.0 - alpha) * under[c]) / alpha))
            out.data[k * 4 + c] = int(round(ink[c] + own * (unmixed - ink[c])))
        out.data[k * 4 + 3] = int(round(alpha * 255))
    return out


RING_ZONE = (10.4, 11.9)   # units from the ring's centre: the brass ring of a bookmark button, where its tone is matched to the original's (the cut at 11.8 keeps the whole ring)
RING_SOFT = 0.4            # units: the gain fades in and out over this much at the zone's edges


def ring_mean(image: Image, size_units: float = 23.0, zone: tuple[float, float] = RING_ZONE) -> float:
    """The mean luma of the fully opaque pixels in the brass zone (a pixel's centre in units from the ring's centre)."""
    c = bookmark_circle()
    ux = image.w / size_units
    total = count = 0.0
    for y in range(image.h):
        for x in range(image.w):
            i = (y * image.w + x) * 4
            if image.data[i + 3] < 250:
                continue
            d = math_hypot((x + 0.5) / ux - c.cx, (y + 0.5) / ux - c.cy)
            if zone[0] <= d < zone[1]:
                total += 0.299 * image.data[i] + 0.587 * image.data[i + 1] + 0.114 * image.data[i + 2]
                count += 1
    if not count:
        raise ParchmentError("no opaque pixel in the brass zone")
    return total / count


def ring_gained(part: Image, original: Image) -> tuple[Image, float]:
    """The part with one gain on its brass ring (a soft radial window over `RING_ZONE`) that brings the zone's mean luma to the original frame's: the pack's 4 x ring is as bright as the original's, but the resampling to the master and the
    cut take 5 to 8 % of it (the reviewer's 'thinner and duller brass'); the gain is not a recolouring (all channels alike)."""
    gain = ring_mean(original, 23.0) / ring_mean(part)
    c = bookmark_circle()
    ux = part.w / 23.0
    out = Image(part.w, part.h, bytearray(part.data))
    lo, hi = RING_ZONE
    for y in range(part.h):
        for x in range(part.w):
            i = (y * part.w + x) * 4
            if not part.data[i + 3]:
                continue
            d = math_hypot((x + 0.5) / ux - c.cx, (y + 0.5) / ux - c.cy)
            window = max(0.0, min(1.0, (d - (lo - RING_SOFT)) / RING_SOFT, (hi + RING_SOFT - d) / RING_SOFT))
            g = 1.0 + (gain - 1.0) * window
            for k in range(3):
                out.data[i + k] = max(0, min(255, int(round(part.data[i + k] * g))))
    return out, gain


def edge_of_base(overlay: Image, base: Image) -> Image:
    """A round state overlay with its alpha taken away where the base is not fully opaque (the anti-aliased edge): the runtime lays the overlay over the idle face, and two equal soft edges would add up (alpha 2a - a^2: a harder, darker rim in the lit
    state); with the edge left to the base the layer over the base is the state's frame cut to the same circle, exactly inside the ring and with the base's own edge (the rim is the same brass in every state)."""
    out = Image(overlay.w, overlay.h, bytearray(overlay.data))
    for i in range(3, len(out.data), 4):
        if base.data[i] != 255:
            out.data[i - 3:i + 1] = bytes(4)
    return out


RING_GAINS: dict[str, float] = {}   # the gain `page_parts` applied to each round part's brass ring (for the provenance record)


def page_parts(local: Path, only: set[str] | None = None) -> dict[str, Image]:
    """Every part of the page buttons by id, each from the pack frame of its state."""
    parts: dict[str, Image] = {}
    census_frames = local / "census" / "frames"
    RING_GAINS.clear()
    if not census_frames.is_dir():
        census_frames = None     # no original frames: the ring is left as the pack has it (a synthetic test pack)
    with tempfile.TemporaryDirectory() as tmp:
        for button in PAGE_BUTTONS:
            if only and button.name not in only:
                continue
            for ident in page_part_ids(button):
                if ident.startswith("glyph."):
                    parts[ident] = school_kit.empty_layer(button.master)
                    continue
                state = page_frame_state(ident)
                path, _ = page_frame(local, button, state)
                frame = pngio.read(path)
                check_pack_frame(button, frame, state)
                if button.kind == "arrow":
                    parts[ident] = calm_paper(lanczos(path, button.master, Path(tmp)))
                elif button.kind == "ink":
                    parts[ident] = cut_ink(lanczos(path, button.master, Path(tmp)))
                else:
                    parts[ident] = school_kit.round_part(school_kit.filled(frame, bookmark_circle()), bookmark_circle(), button.master)
            if button.kind == "round" and census_frames is not None:
                for ident in (f"plate.{button.name}", f"plate.{button.name}_hover", f"plate.{button.name}_pressed"):
                    if ident in parts:
                        original = pngio.read(census_frames / button.folder / f"f{PAGE_STATE_FRAMES[page_frame_state(ident)]}.png")
                        parts[ident], RING_GAINS[ident] = ring_gained(parts[ident], original)
            if button.kind == "round":
                for ident in (f"plate.{button.name}_hover", f"plate.{button.name}_pressed"):
                    if ident in parts:
                        parts[ident] = edge_of_base(parts[ident], parts[f"plate.{button.name}"])
    return parts


def page_record_of(local: Path, button: PageButton, ident: str, image_path: Path, image: Image) -> dict:
    """The provenance record of a page part (SWI-GEN-6): no generator, the rule, and the hash of the pack frame it was cut from."""
    sources = {}
    if not ident.startswith("glyph."):
        state = page_frame_state(ident)
        path, index_sha = page_frame(local, button, state)
        sources = {f"{school_kit.PACK_DIR}/{button.name}-f{PAGE_STATE_FRAMES[state]:03d}": {"sha256": sha256_file(path), "index_sha12": index_sha}}
    parameters: dict = {"master": list(button.master), "kind": button.kind, "pack_size": [92, 92] if button.kind == "round" else [72, 88]}
    if button.kind == "ink":
        parameters["ink_cut"] = {"from": CUT_FROM, "seed": CUT_SEED, "grow_px": CUT_GROW, "paper_radius_px": CUT_PAPER_RADIUS, "min_alpha": CUT_MIN_ALPHA, "solid_alpha": CUT_SOLID, "full_at": CUT_FULL}
    if button.kind == "round":
        c = bookmark_circle()
        parameters["circle_units"] = {"cx": c.cx, "cy": c.cy, "radius": c.radius, "trim": c.trim, "art_size": [c.width, c.height]}
        if ident in RING_GAINS:
            parameters["ring_gain"] = {"gain": round(RING_GAINS[ident], 4), "zone_units": list(RING_ZONE), "soft_units": RING_SOFT, "target": "the original frame's mean luma of the zone"}
    return {"part": ident, "rule": "parchment_kit", "tool_version": TOOL_VERSION, "method": "pack-first", "date": datetime.date.today().isoformat(),
            "source": "none (empty layer)" if not sources else "pack", "sources": sources, "empty": not any(image.data[3::4]), "parameters": parameters,
            "image_sha256": sha256_file(image_path), "image_size": [image.w, image.h], "run_by": "agent"}


def cmd_pages(args: argparse.Namespace) -> int:
    local = args.local_root
    out = args.out or local / "masters"
    records = local / "provenance" / "rule" if args.out is None else out / "records"
    only = set(args.only.split(",")) if args.only else None
    if only and not only <= {b.name for b in PAGE_BUTTONS}:
        raise ParchmentError(f"--only names unknown buttons {sorted(only - {b.name for b in PAGE_BUTTONS})}; the buttons are {[b.name for b in PAGE_BUTTONS]}")
    parts = page_parts(local, only)
    for ident, image in parts.items():
        covered = sum(1 for i in range(3, len(image.data), 4) if image.data[i] > 0) / (image.w * image.h)
        print(f"{ident:34s} {image.w} x {image.h}  covered {covered * 100:5.1f} %")
    if args.dry_run:
        print(f"PARCHMENT KIT pages DRY-RUN PASS ({len(parts)} parts); nothing written")
        return 0
    out.mkdir(parents=True, exist_ok=True)
    records.mkdir(parents=True, exist_ok=True)
    owner = {ident: b for b in PAGE_BUTTONS for ident in page_part_ids(b)}
    for ident, image in parts.items():
        path = out / f"{ident}.png"
        pngio.write(path, image)
        (records / f"{ident}.json").write_text(json.dumps(page_record_of(local, owner[ident], ident, path, image), indent=2) + "\n", encoding="utf-8")
    print(f"PARCHMENT KIT pages PASS ({len(parts)} parts written to {out})")
    return 0


# --- commands --------------------------------------------------------------------------------------------------------------

def cmd_build(args: argparse.Namespace) -> int:
    local = args.local_root
    out = args.out or local / "masters"
    records = local / "provenance" / "rule" if args.out is None else out / "records"
    only = set(args.only.split(",")) if args.only else None
    if only and not only <= {b.name for b in BOXES}:
        raise ParchmentError(f"--only names unknown boxes {sorted(only - {b.name for b in BOXES})}; the boxes are {[b.name for b in BOXES]}")
    parts = build_parts(local, only)
    for ident, image in parts.items():
        covered = sum(1 for i in range(3, len(image.data), 4) if image.data[i] > 0) / (image.w * image.h)
        print(f"{ident:24s} {image.w} x {image.h}  covered {covered * 100:5.1f} %")
    if args.dry_run:
        print(f"PARCHMENT KIT build DRY-RUN PASS ({len(parts)} parts); nothing written")
        return 0
    out.mkdir(parents=True, exist_ok=True)
    records.mkdir(parents=True, exist_ok=True)
    for ident, image in parts.items():
        path = out / f"{ident}.png"
        pngio.write(path, image)
        (records / f"{ident}.json").write_text(json.dumps(record_of(ident, local, path), indent=2) + "\n", encoding="utf-8")
    print(f"PARCHMENT KIT build PASS ({len(parts)} parts written to {out})")
    return 0


def upscale(frame: Image) -> Image:
    """An original frame at the master size, nearest (the 'original' column of a comparison)."""
    out = Image(MASTER[0], MASTER[1], bytearray(MASTER[0] * MASTER[1] * 4))
    for y in range(MASTER[1]):
        for x in range(MASTER[0]):
            sx, sy = x * frame.w // MASTER[0], y * frame.h // MASTER[1]
            out.data[(y * MASTER[0] + x) * 4:(y * MASTER[0] + x) * 4 + 4] = bytes(frame.data[(sy * frame.w + sx) * 4:(sy * frame.w + sx) * 4 + 3]) + b"\xff"
    return out


def over_stand_in(part: Image) -> Image:
    out = Image(part.w, part.h, bytearray(part.w * part.h * 4))
    for i in range(0, len(part.data), 4):
        a = part.data[i + 3] / 255.0
        out.data[i:i + 4] = bytes([int(round(part.data[i + k] * a + STAND_IN[k] * (1.0 - a))) for k in range(3)] + [255])
    return out


def cmd_sheet(args: argparse.Namespace) -> int:
    """Per box and state: the original frame | the new part on a wood stand-in (English labels)."""
    need_magick()
    local = args.local_root
    frames = local / "census" / "frames"
    rows = []
    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp)
        parts = build_parts(local)
        for box in BOXES:
            tiles = []
            for ident, folder, label in ((part_ids(box)[0], box.folder, "idle"), (part_ids(box)[1], box.on_folder, "lit"), (part_ids(box)[2], box.ill_folder, "refused")):
                for kind, image in (("original", upscale(pngio.read(frames / folder / "f0.png"))), ("new part", over_stand_in(parts[ident]))):
                    raw, tile = work / f"{ident}-{kind}.png", work / f"{ident}-{kind}-l.png"
                    pngio.write(raw, image)
                    subprocess.run(["magick", str(raw), "-filter", "point", "-resize", f"{args.zoom * 100}%", "-background", "#202020", "-fill", "white", "-font", LABEL_FONT, "-pointsize", "18",
                                    "-gravity", "North", "-splice", "0x28", "-annotate", "+0+4", f"{kind}, {label}", str(tile)], check=True)
                    tiles.append(str(tile))
            row = work / f"{box.name}-row.png"
            subprocess.run(["magick", "montage", *tiles, "-tile", "6x1", "-geometry", "+4+4", "-background", "#202020", str(row)], check=True)
            rows.append(str(row))
        args.out.parent.mkdir(parents=True, exist_ok=True)
        subprocess.run(["magick", *rows, "-background", "#202020", "-append", str(args.out)], check=True)
    print(f"PARCHMENT KIT sheet written to {args.out}")
    return 0


def self_test() -> int:
    """Checks that need no art: the analytic alpha's geometry and the part table."""
    w, h = MASTER
    assert coverage(5, 5) == 1.0, "a corner lamp starts one unit inside the frame"
    assert coverage(0, 0) == 0.0 and coverage(w - 1, h - 1) == 0.0, "the frame's outermost unit is clear"
    assert coverage(w // 2, h // 2) == 1.0, "the middle of the ring is part"
    assert coverage(w // 2, 0) == 1.0 and coverage(w // 2, h - 2) == 1.0, "the ring reaches the middle of the top and the bottom"
    assert coverage(w - 1, h // 2) == 0.0, "the ring stops short of the middle of a side: old wood there is clear"
    assert len(all_part_ids()) == 9 and len(set(all_part_ids())) == 9
    assert len(all_page_part_ids()) == 24 and len(set(all_page_part_ids())) == 24
    print("PARCHMENT KIT self-test PASS")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "pages", "sheet"):
        s = sub.add_parser(name)
        s.add_argument("--local-root", type=Path, default=None)
        if name == "sheet":
            s.add_argument("--out", type=Path, required=True)
            s.add_argument("--zoom", type=int, default=2)
        else:
            s.add_argument("--out", type=Path, default=None)
            s.add_argument("--only", default=None)
            s.add_argument("--dry-run", action="store_true")
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    try:
        if args.command == "self-test":
            return self_test()
        args.local_root = args.local_root or prompt_library.default_local_root()
        return {"build": cmd_build, "pages": cmd_pages, "sheet": cmd_sheet}[args.command](args)
    except (ParchmentError, pngio.PngError, OSError, subprocess.CalledProcessError) as error:
        print(f"PARCHMENT KIT FAIL: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
