#!/usr/bin/env python3
"""ARC-UI-3270 (batch B-BUTTONS, slice 3c): the small round buttons in a thin brass ring (16 arts, 19 x 19 to 28 x 29 units): the character sheet's plus and minus (two sizes), the message window's four buttons, the multiplayer
cycle arrows and the small right arrow, the three inventory "lil" buttons and the small accept and cancel.

How each is made (owner decisions of 2026-11-26 in the issue's thread; every part is a full face cut to a circle by an analytic round alpha, no shadow baked; the ring's circle, or the socket's inner circle for a socket dome):

* `codex`  23, 24, 770, 771: ONE generated ring and glossy dome (the idle Minus of the sheet `pm`, drawn large and reduced, its bar taken out, cut inside the outer lip of its ring: one thin ring of the original's size, `THIN_RING`, ARC-UI-4567) for every face of both sizes, and the sign drawn over it by rule (owner 2026-11-26:
  the generated stroke was too thin): the original's stroke, `SIGN_LENGTH` x `SIGN_THICKNESS` units on both sizes, in the original's colour of the state (`SIGN`), cut into the glass (#6103): the slot's
  black wall above it and, on the plus, left of it, an olive light at the lower right; hover only lights the sign, pressed also darkens the dome and keeps the original's narrow red halo tight to the sign.
* `marker` 145 to 148: the symbol cut from the generated marker sheet of the map markers 141 to 144 (#3207, one source for both places), on the socket dome (below), at the original symbol's extent; the idle symbol is
  dimmed as the original's frame 0 is dimmer than frame 1.
* `wedge`  757, 758: the socket dome, a straight-edged triangle by rule fitted to the original's red cells (the method of arts 827 and 828, #3272), solid in every state, lying in a cut of the dome whose walls are dark on the light's side and lit across from it (`WALLS`, #4290).

The socket dome (145 to 148, 757, 758; owner 2026-11-26, #3347): these arts have no ring of their own. Each stands in a socket the screen paints, whose gold ring is 22.2 units inside and 26.0 outside (crest 23.9) on all three screens, so a ring of
the kit's own showed as a second ring. The face is the same glossy dome without any ring, as wide as the socket's inside (`SOCKET_DOME_CUT`), centred in the art's box; the symbol keeps its place relative to the original's dome (`ORIGINAL_DOME`). The
viewer puts the dome's centre on the socket's centre and casts no shadow for it (`AreaKitRoundParts.SocketShift`).
* `arrow`  299 (the kit's faces of it are made by `pane_faces.py` since ARC-UI-5993, a bare dome, since the pane under it has the ring; this face is drawn only with `--out`): the same generated button with its whole ring, the bar taken out, the arrow by rule: a straight outline fitted to the original's red cells, the original's cells inside as even squares (rule E), a soft glow where the original lights up.
* `pack`   338 to 340, 823, 824: the player's own HD-pack frames, the pack's own alpha not used.

Every ring but the thin one of the plus and minus, which has the original's own light and brass (`THIN_RELIEF`, `THIN_BRASS`, ARC-UI-5975), is brought to the accepted brass (`BRASS`, #3259 and #3260, `hardware_build.brass_match`); the dome inside is not recoloured.

    python3 -B tools/steamwoven_ui/controls/ring_kit.py codex-inbox                                       (the inbox of batch B-BUTTONS-RING: prompt and references)
    python3 -B tools/steamwoven_ui/codex/codex_batch.py run B-BUTTONS-RING                             (the owner's Codex subscription: one sheet)
    python3 -B tools/steamwoven_ui/controls/ring_kit.py build [--only NAME,...] [--out DIR] [--dry-run]   (the parts -> masters/ and provenance/rule/)
    python3 -B tools/steamwoven_ui/controls/ring_kit.py steps [--only NAME,...] [--masters DIR] [--dry-run]   (the cycle arrows' own per-size pictures, STEP_REFLECTION_GAIN, into DIR/steps/)
    python3 -B tools/steamwoven_ui/controls/ring_kit.py check [--only NAME,...]                           (every input of every state is there; the circles lie in the arts)
    python3 -B tools/steamwoven_ui/controls/ring_kit.py sheet --out FILE [--real FILE] [--only NAME,...]  (original | new, with the shadow except under a part in a socket; --real: all buttons at their size on a 2560 x 1440 screen; English labels)
    python3 -B tools/steamwoven_ui/controls/ring_kit.py self-test

The parts of a button (TRD SWI-KIT-5; all at the plate's size, the manifest row `plate.<name>`):

* `plate.<name>` the idle face; `glyph.<name>` EMPTY (the symbol is in the face).
* `plate.<name>_pressed` the face of frame 1, `plate.<name>_hover` of frame 2 (arts of two frames have no hover look: the original wraps hover to frame 0). Frame 3 of the four plus and minus arts (the empty plate) is never
  drawn by the original (census, ledger OF9), so it has no part.

The circles are this tool's own table (`RINGS`: centre and outer radius in art units, plus `TRIM` for the cut). Those of the plus and minus stand on the sheet's socket centres (#3321). The viewer draws all these arts from the kit
(`AreaKitRoundParts` holds the same circles except those of the plus and minus, #3321 and #3347; art 147 is drawn by no window). The soft shadow under a round part is the run-time layer's, and a part in a socket
(a socket dome, the plus and minus) has none; its offset and blur grow with the part's diameter (`school_kit.shadow_of`, TRD).

Nothing here holds art: every picture is read from and written to the ignored `local/` (the pack is `local/hd-packs/interface-redraw-4x`, read only). Standard library only (`pngio.py`); ImageMagick for `sheet`.
Exit 0 = done, 1 = a check failed, 2 = an input could not be used.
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

UI_TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import bake
from tools.steamwoven_ui.controls import button_kit
from tools.steamwoven_ui.shared import fit, pngio
from tools.steamwoven_ui.strips import hardware_build
from tools.steamwoven_ui.maps import marker_kit
from tools.steamwoven_ui.codex import prompt_library
from tools.steamwoven_ui.sheet import school_kit

Image = pngio.Image
TOOL_VERSION = 2            # 1 was the pack-first build of all sixteen (superseded by the owner on 2026-11-26)
TRIM = 0.4                   # units: the cut keeps this much beyond the ring's radius (the viewer's trim of the round parts)
OVERSHOOT = 1.2              # units: how far the cut's circle may lie beyond the art's rectangle (the ring of the 28 x 27 buttons is cut flat by the top of the frame, as the original's own is)
BLEED_PASSES = 64            # pack px: enough to colour every transparent pixel of the largest frame (112 x 116) next to an opaque one
STATE_FRAMES = {"idle": 0, "pressed": 1, "hover": 2}   # the pack's frame of each state (the original's order, ledger OF9)


class RingError(Exception):
    pass


@dataclass(frozen=True)
class Ring:
    art: int
    folder: str              # the census frames' folder
    name: str                # `plate.<name>`, `glyph.<name>`; the pack's index name
    frames: int              # the original's frame count
    master: tuple[int, int]  # the plate row's size
    circle: school_kit.Circle
    method: str              # `codex`, `marker`, `wedge`, `arrow` or `pack` (the module's header)

    @property
    def socket_dome(self) -> bool:
        """True for a face without a ring of its own: it stands in a socket the screen paints (#3347)."""
        return self.method in SOCKET_DOME_METHODS

    @property
    def in_socket(self) -> bool:
        """True for a face the viewer draws in a socket, without the round-part shadow: the socket domes and the character sheet's plus and minus (#3321, not in `AreaKitRoundParts`)."""
        return self.socket_dome or self.method in SHEET_SOCKET_METHODS

    @property
    def states(self) -> tuple[str, ...]:
        return ("idle", "pressed", "hover") if self.frames >= 3 else ("idle", "pressed")


def _ring(method: str, art: int, folder: str, frames: int, master: tuple[int, int], size: tuple[int, int], cx: float, cy: float, cut: float) -> Ring:
    return Ring(art, f"{art}-{folder}", folder.lower(), frames, master, school_kit.Circle(size[0], size[1], cx, cy, round(cut - TRIM, 3), TRIM), method)


SOCKET_DOME_METHODS = frozenset({"marker", "wedge"})   # the methods whose face is a socket dome
SHEET_SOCKET_METHODS = frozenset({"codex"})             # the plus and minus: a ring of their own, in the character sheet's sockets
SOCKET_DOME_CUT = 11.1       # units: half the inner diameter of the socket's gold ring (22.2, measured on arts 200, 765 and 825)
DOME_SHARE = 0.735           # where the generated button's ring begins, as a share of its disc's radius: the socket dome is the disc inside it
ORIGINAL_DOME = {**{art: (10.4, 10.14) for art in (145, 146, 147, 148)}, 757: (11.42, 11.17), 758: (11.42, 11.17)}   # the dome's centre in the original art (matched against the socket the screen paints)


RINGS = (
    # the plus and minus stand on the sheet's socket centres (#3321); the ring is as large as the original's own thin ring (half height of its outer edge, measured on frame 3: 7.1 units on arts 23 and 24, 7.7 on 770 and 771); the wide
    # brass round it is the oval's or the disc's (ARC-UI-4567)
    _ring("codex", 23, "char_minus", 4, (66, 66), (19, 19), 9.5, 9.5, 7.1),
    _ring("codex", 24, "char_plus", 4, (66, 66), (19, 19), 10.5, 9.5, 7.1),
    _ring("codex", 770, "Char_HTFTMinus", 4, (78, 78), (21, 21), 10.5, 10.0, 7.7),
    _ring("codex", 771, "Char_HTFTPlus", 4, (78, 78), (21, 21), 10.5, 10.0, 7.7),
    # the socket domes: no ring of their own, as wide as the inside of the socket's ring
    *(_ring("marker", art, name, 2, (84, 84), (23, 23), 11.5, 11.5, SOCKET_DOME_CUT) for art, name in ((145, "mmb_chest"), (146, "mmb_note"), (147, "mmb_ques"), (148, "mmb_skull"))),
    *(_ring("wedge", art, name, 3, (84, 84), (23, 23), 11.5, 11.5, SOCKET_DOME_CUT) for art, name in ((757, "MPCycleLeftButton"), (758, "MPCycleRightButton"))),
    _ring("arrow", 299, "Sm_RightArrow", 3, (84, 84), (23, 23), 11.5, 11.5, 11.5),
    *(_ring("pack", art, name, 2, (102, 96), (28, 27), 13.4, 12.1, 13.2) for art, name in ((338, "PD_lil_butt"), (339, "Inven_lil_butt"), (340, "tiny_butt"))),
    *(_ring("pack", art, name, 3, (102, 102), (28, 29), 13.35, 13.0, 13.2) for art, name in ((823, "Lil_Accept"), (824, "Lil_Cancel"))),
)


def ring_named(name: str) -> Ring:
    for ring in RINGS:
        if ring.name == name:
            return ring
    raise RingError(f"{name} is no button of this slice")


# --- the part ---------------------------------------------------------------------------------------------------------------------

def bled(frame: Image, passes: int = BLEED_PASSES) -> Image:
    """The frame fully opaque: every pixel that is not (nearly) opaque takes the mean colour of its already coloured neighbours, ring by ring outwards, so the pack's own edge and holes never show through the analytic cut."""
    w, h = frame.w, frame.h
    out = Image(w, h, bytearray(frame.data))
    known = [frame.data[i * 4 + 3] >= 250 for i in range(w * h)]
    if not any(known):
        raise RingError("a frame with no opaque pixel has nothing to cut")
    todo = [i for i in range(w * h) if not known[i]]
    for _ in range(passes):
        if not todo:
            break
        fresh: list[tuple[int, bytes]] = []
        for i in todo:
            x, y = i % w, i // w
            near = [j for j in ((i - 1) if x else -1, (i + 1) if x < w - 1 else -1, (i - w) if y else -1, (i + w) if y < h - 1 else -1) if j >= 0 and known[j]]
            if near:
                fresh.append((i, bytes(round(sum(out.data[j * 4 + k] for j in near) / len(near)) for k in range(3))))
        for i, colour in fresh:
            out.data[i * 4:i * 4 + 3] = colour
            known[i] = True
        todo = [i for i in todo if not known[i]]
    if todo:
        raise RingError(f"{len(todo)} transparent pixel(s) lie further than {passes} px from the frame's opaque ones")
    for i in range(w * h):
        out.data[i * 4 + 3] = 255
    return out


def part_of(ring: Ring, frame: Image) -> Image:
    return school_kit.round_part(bled(frame), ring.circle, ring.master)


def state_frame(local: Path, ring: Ring, state: str) -> tuple[Image, Path]:
    try:
        frame, path = school_kit.read_pack(local, ring.name, STATE_FRAMES[state])
    except school_kit.SchoolError as error:
        raise RingError(str(error)) from error
    ux, uy = frame.w / ring.circle.width, frame.h / ring.circle.height
    if abs(ux - uy) > 0.05 * ux:
        raise RingError(f"{ring.name} {state}: the pack frame {frame.w} x {frame.h} is not the art's aspect {ring.circle.width} x {ring.circle.height}")
    return frame, path


def original_frame(frames: Path, ring: Ring, state: str) -> Image:
    path = frames / ring.folder / f"f{STATE_FRAMES[state]}.png"
    try:
        return pngio.read(path)
    except (OSError, pngio.PngError) as error:
        raise RingError(f"{path}: {error}") from error


def over(target: Image, layer: Image, ox: int = 0, oy: int = 0) -> None:
    """`layer` laid over `target` at (ox, oy), straight alpha; what falls outside the target is dropped."""
    for y in range(layer.h):
        for x in range(layer.w):
            dx, dy = x + ox, y + oy
            if not (0 <= dx < target.w and 0 <= dy < target.h):
                continue
            s, d = (y * layer.w + x) * 4, (dy * target.w + dx) * 4
            a = layer.data[s + 3] / 255.0
            if a <= 0:
                continue
            below = target.data[d + 3] / 255.0
            total = a + below * (1 - a)
            for c in range(3):
                target.data[d + c] = int(round((layer.data[s + c] * a + target.data[d + c] * below * (1 - a)) / total))
            target.data[d + 3] = int(round(total * 255))


# --- the accepted brass -----------------------------------------------------------------------------------------------------------

BRASS = (50.0, 32.0, 78.0)   # L*, C*, hue of the accepted brass: the target `hardware_build.py` gives the menu window to match the HUD strips' rings (#3259, #3260)
THIN_RING = 0.83             # the plus and minus take the generated ring only up to this share of the disc's radius: its inner band before the dark groove, one convex ring like the original's; the groove and the outer lip are left out (ARC-UI-4567)
THIN_DOME = 0.81             # the dome's share of the thin ring's radius: the original's (half height of the ring's inner edge: 5.65 of 7.1 on arts 23 and 24, 6.35 of 7.7 on 770 and 771); the generated band is spread over the rest
INNER = {"codex": 0.74, "thin": THIN_DOME, "pack": 0.79}   # where the ring begins, as a share of the cut's radius: inside it nothing is recoloured


def ring_weight(circle: school_kit.Circle, w: int, h: int, x: int, y: int, inner: float, feather: float = 0.35) -> float:
    """1 on the ring, 0 on the dome, a linear step `feather` units wide at `inner` x the cut's radius; (x, y) a pixel of a w x h picture of the art."""
    d = math.hypot((x + 0.5) * circle.width / w - circle.cx, (y + 0.5) * circle.height / h - circle.cy)
    return max(0.0, min(1.0, (d - inner * circle.cut) / feather + 0.5))


def toned(part: Image, circle: school_kit.Circle, inner: float) -> Image:
    """The ring of a face brought to the accepted brass: only the ring's pixels are measured and shifted, the dome keeps its colours."""
    only = Image(part.w, part.h, bytearray(part.data))
    weights = [ring_weight(circle, part.w, part.h, i % part.w, i // part.w, inner) for i in range(part.w * part.h)]
    for i, weight in enumerate(weights):
        if weight <= 0:
            only.data[i * 4 + 3] = 0
    with tempfile.TemporaryDirectory(prefix="ring-brass-") as folder:
        path = Path(folder) / "ring.png"
        pngio.write(path, only)
        if not hardware_build.brass_match(path, BRASS):
            raise RingError("the ring has too few coloured pixels to be brought to the accepted brass")
        shifted = pngio.read(path)
    out = Image(part.w, part.h, bytearray(part.data))
    for i, weight in enumerate(weights):
        if weight > 0:
            for c in range(3):
                out.data[i * 4 + c] = int(round(shifted.data[i * 4 + c] * weight + part.data[i * 4 + c] * (1 - weight)))
    return out


# --- the accepted plate and the symbols on it -------------------------------------------------------------------------------------

SYMBOL_REACH, SYMBOL_FADE = 0.52, 0.08   # shares of the cut's radius: the middle of the dome that moves with the symbol, and the width over which that fades out


def symbol_offset(frame: Image, circle: school_kit.Circle) -> tuple[int, int]:
    """How far the red symbol's box of a generated frame stands from the circle's centre, in frame px (the generator draws it a little beside the middle)."""
    ux, uy = frame.w / circle.width, frame.h / circle.height
    xs, ys = [], []
    for i in range(frame.w * frame.h):
        r, g = frame.data[i * 4], frame.data[i * 4 + 1]
        x, y = i % frame.w + 0.5, i // frame.w + 0.5
        if r > 90 and r - g > 70 and math.hypot(x / ux - circle.cx, y / uy - circle.cy) < SYMBOL_REACH * circle.cut:
            xs.append(x)
            ys.append(y)
    if not xs:
        raise RingError("no red symbol in the middle of the generated button")
    return round((min(xs) + max(xs)) / 2 - circle.cx * ux), round((min(ys) + max(ys)) / 2 - circle.cy * uy)


def centred(frame: Image, circle: school_kit.Circle, offset: tuple[int, int]) -> Image:
    """The middle of the dome moved by -offset, fading into the unmoved rest, so the symbol stands in the middle of the button."""
    ux, uy = frame.w / circle.width, frame.h / circle.height
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for y in range(frame.h):
        for x in range(frame.w):
            d = math.hypot((x + 0.5) / ux - circle.cx, (y + 0.5) / uy - circle.cy) / circle.cut
            weight = max(0.0, min(1.0, (SYMBOL_REACH + SYMBOL_FADE - d) / SYMBOL_FADE))
            if weight > 0:
                k = (y * frame.w + x) * 4
                j = (max(0, min(frame.h - 1, y + offset[1])) * frame.w + max(0, min(frame.w - 1, x + offset[0]))) * 4
                for c in range(3):
                    out.data[k + c] = int(round(frame.data[j + c] * weight + frame.data[k + c] * (1 - weight)))
    return out


BAR_HALF_WIDTH, BAR_TOP, BAR_BOTTOM = 0.50, -0.22, 0.30   # the box (shares of the cut's radius, from the centre) that holds the idle Minus's bar and its slot's shade on the generated frame


def without_bar(frame: Image, circle: school_kit.Circle) -> Image:
    """The idle Minus's frame with its symbol taken out: every column of the bar's box is a straight blend from the dome pixel above the box to the one below it (the dome is smooth there), softened at the box's two sides."""
    out = Image(frame.w, frame.h, bytearray(frame.data))
    ux, uy = frame.w / circle.width, frame.h / circle.height
    left, right = int((circle.cx - BAR_HALF_WIDTH * circle.cut) * ux), int(math.ceil((circle.cx + BAR_HALF_WIDTH * circle.cut) * ux))
    top, bottom = int((circle.cy + BAR_TOP * circle.cut) * uy), int(math.ceil((circle.cy + BAR_BOTTOM * circle.cut) * uy))
    soft = max(1, (right - left) // 8)
    for x in range(left, right):
        side = min(1.0, (min(x - left, right - 1 - x) + 1) / soft)
        above, below = ((top - 1) * frame.w + x) * 4, (bottom * frame.w + x) * 4
        for y in range(top, bottom):
            t = (y - top + 1) / (bottom - top + 1)
            k = (y * frame.w + x) * 4
            for c in range(3):
                blend = frame.data[above + c] * (1 - t) + frame.data[below + c] * t
                out.data[k + c] = int(round(blend * side + frame.data[k + c] * (1 - side)))
    return out


def thin_ringed(frame: Image, circle: school_kit.Circle) -> Image:
    """The frame of `circle` / `THIN_RING` with its radii respaced: the dome (`INNER["codex"]` of the large circle) ends at `THIN_DOME` of `circle`, the band up to `THIN_RING` fills the rest; directions are kept, so circles stay circles."""
    out = Image(frame.w, frame.h, bytearray(frame.data))
    ux, uy = frame.w / circle.width, frame.h / circle.height
    source_dome, dome = INNER["codex"] * circle.cut / THIN_RING, THIN_DOME * circle.cut
    for y in range(frame.h):
        for x in range(frame.w):
            u, v = (x + 0.5) / ux - circle.cx, (y + 0.5) / uy - circle.cy
            d = math.hypot(u, v)
            to = d * source_dome / dome if d <= dome else source_dome + (d - dome) * (circle.cut - source_dome) / (circle.cut - dome)
            share = to / d if d else 1.0
            sx, sy = (circle.cx + u * share) * ux - 0.5, (circle.cy + v * share) * uy - 0.5
            x0, y0 = math.floor(sx), math.floor(sy)
            fx, fy = sx - x0, sy - y0
            k = (y * frame.w + x) * 4
            corners = [((min(max(y0 + j, 0), frame.h - 1) * frame.w + min(max(x0 + i, 0), frame.w - 1)) * 4, (fx if i else 1 - fx) * (fy if j else 1 - fy)) for j in (0, 1) for i in (0, 1)]
            for c in range(3):
                out.data[k + c] = int(round(sum(frame.data[at + c] * w for at, w in corners)))
    return out


# The thin ring's own light on the original (ARC-UI-5975), fitted to the pixels of art 23, frame 0 (each pixel the mean of what it covers, error 4.7 levels) and evened round the ring: its luma by direction, from the right clockwise in steps of
# 22.5 degrees, and across its width at THIN_SHARES of the cut's radius. A lit crest, dark to both sides: bright from the left over the top, brown at the lower right, its outer foot in shade below. The larger pair takes it too: the original
# draws the small pair on the discs as well.
THIN_SHARES = (0.80, 0.85, 0.90, 0.95, 1.0)
THIN_RELIEF = ((28, 75, 98, 76, 27), (37, 72, 81, 54, 8), (44, 69, 70, 39, 8), (48, 70, 67, 34, 8), (51, 75, 72, 38, 8), (52, 81, 83, 48, 8), (52, 87, 94, 62, 12), (50, 89, 103, 77, 30),
               (44, 87, 109, 93, 53), (35, 81, 112, 110, 79), (23, 76, 116, 125, 103), (22, 72, 121, 137, 118), (22, 72, 127, 142, 119), (22, 74, 129, 138, 106), (22, 77, 125, 123, 82), (22, 77, 114, 101, 53))
THIN_LARGE = 0.9             # the larger pair's share of that light: beside the discs the original's rings are as much darker (mean luma 70 against 75, and the wider ring shows more of its crest)
THIN_BRASS = ((1.31, 0.95, 0.42), (1.32, 0.95, 0.42), (1.31, 0.95, 0.43), (1.30, 0.96, 0.44), (1.30, 0.96, 0.44), (1.31, 0.95, 0.42), (1.34, 0.94, 0.41), (1.36, 0.93, 0.40),
              (1.36, 0.93, 0.40), (1.33, 0.94, 0.42), (1.28, 0.96, 0.46), (1.23, 0.98, 0.48), (1.20, 1.00, 0.49), (1.21, 0.99, 0.48), (1.24, 0.98, 0.46), (1.28, 0.97, 0.43))   # its red, green and blue as shares of its luma, by the same directions
THIN_WEAR = 0.08             # the fine wear the thin ring keeps: a pixel's luma against the band's own mean round it, at most this share either way
THIN_BANDS = 5               # the band's own mean luma across its width is taken in so many steps, blended between them
THIN_SECTORS, THIN_SMOOTH = 72, 5   # the generated band's own broad light is its mean luma in so many directions, averaged over this many neighbours to each side (25 degrees), and is divided out first
THIN_REFLECTION = 1.35   # the dome's pale arc, weaker than the original's on the generated dome, lifted as on the cycle arrows (the pressed face dims it, `codex_face`)


def thin_turn(degrees: float) -> tuple[int, int, float]:
    """The two measured directions a direction (degrees clockwise from the right) lies between and how far it is from the first to the second, as a soft step."""
    at = (degrees % 360.0) * len(THIN_BRASS) / 360.0
    first = int(at) % len(THIN_BRASS)
    return first, (first + 1) % len(THIN_BRASS), (1.0 - math.cos(math.pi * (at - int(at)))) / 2.0


def thin_light(degrees: float, share: float) -> float:
    """The original ring's luma in a direction and at a share of the cut's radius (`THIN_RELIEF`)."""
    first, second, turn = thin_turn(degrees)
    at = min(len(THIN_SHARES) - 1.0, max(0.0, (share - THIN_SHARES[0]) / (THIN_SHARES[1] - THIN_SHARES[0])))
    low = min(len(THIN_SHARES) - 2, int(at))
    a, b = (row[low] + (row[low + 1] - row[low]) * (at - low) for row in (THIN_RELIEF[first], THIN_RELIEF[second]))
    return a + (b - a) * turn


def thin_brass(degrees: float) -> tuple[float, ...]:
    """The original ring's red, green and blue in a direction, as shares of its luma."""
    first, second, turn = thin_turn(degrees)
    return tuple(a + (b - a) * turn for a, b in zip(THIN_BRASS[first], THIN_BRASS[second]))


def thin_lit(plate: Image, ring: Ring) -> Image:
    """The thin-ringed plate with the original's broad light: the dome's reflection lifted, the ring's own broad light (its mean luma by direction and across its width) replaced by the original's. What is left of the generated band is its fine wear, at most `THIN_WEAR` either way."""
    c = ring.circle
    out = Image(plate.w, plate.h, bytearray(plate.data))
    scale_reflection(out, ring, THIN_REFLECTION)
    total, count, places = [[0.0] * THIN_BANDS for _ in range(THIN_SECTORS)], [[0.0] * THIN_BANDS for _ in range(THIN_SECTORS)], []

    def split(at: float) -> tuple[int, float]:
        return math.floor(at), at - math.floor(at)

    for y in range(plate.h):
        for x in range(plate.w):
            weight = ring_weight(c, plate.w, plate.h, x, y, INNER["thin"])
            k = (y * plate.w + x) * 4
            if weight <= 0 or plate.data[k + 3] == 0:
                continue
            u, v = (x + 0.5) * c.width / plate.w - c.cx, (y + 0.5) * c.height / plate.h - c.cy
            angle, share = math.degrees(math.atan2(v, u)) % 360.0, math.hypot(u, v) / c.cut
            luma = 0.3 * plate.data[k] + 0.59 * plate.data[k + 1] + 0.11 * plate.data[k + 2]
            (sector, turn), (band, step) = split(angle * THIN_SECTORS / 360.0 - 0.5), split(min(THIN_BANDS - 1.0, max(0.0, (share - THIN_DOME) / (1.0 - THIN_DOME) * (THIN_BANDS - 1))))
            corners = [((sector + i) % THIN_SECTORS, min(THIN_BANDS - 1, band + j), (turn if i else 1.0 - turn) * (step if j else 1.0 - step)) for i in (0, 1) for j in (0, 1)]
            places.append((k, weight, angle, share, luma, corners))
            for i, j, part in corners:
                total[i][j] += part * plate.data[k + 3] * luma
                count[i][j] += part * plate.data[k + 3]
    near = range(-THIN_SMOOTH, THIN_SMOOTH + 1)
    own = [[sum(total[(i + n) % THIN_SECTORS][j] for n in near) / max(1e-6, sum(count[(i + n) % THIN_SECTORS][j] for n in near)) for j in range(THIN_BANDS)] for i in range(THIN_SECTORS)]
    bright = THIN_LARGE if ring.art in (770, 771) else 1.0
    for k, weight, angle, share, luma, corners in places:
        wear = luma / max(1.0, sum(own[i][j] * part for i, j, part in corners))
        light = bright * thin_light(angle, share) * max(1.0 - THIN_WEAR, min(1.0 + THIN_WEAR, wear))
        for i, part in enumerate(thin_brass(angle)):
            out.data[k + i] = max(0, min(255, int(round(part * light * weight + out.data[k + i] * (1 - weight)))))
    return out


def thin_plate(local_root: Path, ring: Ring) -> Image:
    """The plate of the plus and minus: the generated button with its bar taken out, drawn so large that the outer lip of its ring falls outside the circle (`THIN_RING`), so the ring is one thin band as wide as the original's; in the original's light and brass (`thin_lit`) and cut to this circle."""
    c = ring.circle
    large = school_kit.Circle(c.width, c.height, c.cx, c.cy, round(c.cut / THIN_RING - c.trim, 3), c.trim)
    placed = placed_minus(local_root, large)
    return thin_lit(part_of(ring, thin_ringed(without_bar(centred(placed, large, symbol_offset(placed, large)), large), c)), ring)


def empty_plate(local_root: Path, ring: Ring) -> Image:
    """The ringed plate under a drawn sign or arrow (`arrow_face`; the plus and minus take `thin_plate`, a socket dome `dome_plate`): the generated button of the plus and minus (the idle Minus of the generated set, its bar taken out) with its whole ring, brought to the accepted brass and cut to this circle."""
    placed = placed_minus(local_root, ring.circle)
    frame = without_bar(centred(placed, ring.circle, symbol_offset(placed, ring.circle)), ring.circle)
    return toned(part_of(ring, frame), ring.circle, INNER["codex"])


SYMBOL_BOXES = {"mmb_chest": (5, 4, 17, 17), "mmb_note": (5, 3, 16, 18), "mmb_ques": (7, 4, 15, 16), "mmb_skull": (3, 3, 19, 17)}   # the symbol's cells in the original's frames (x0, y0, x1, y1)
IDLE_DIM = {"mmb_chest": 0.77, "mmb_note": 0.67, "mmb_ques": 0.78, "mmb_skull": 0.66}   # frame 0's symbol lightness as a share of frame 1's, measured on the originals


# The socket dome's light and shade at its rim (ARC-UI-5979; measured on arts 757 and 758 and on 145 to 148, whose domes are the same picture in every state): the light comes from the upper left, so the far side of the glossy
# dome carries a thin grey arc (light thrown back from the socket's ring) that grows from the top round to the right and ends just below the middle, and the lower right rim turns away from the light into near black.
# Both are laid on the generated dome as smooth curves (no cell steps). Angles in degrees, 0 = right, 90 = down; radii in units from the dome's centre.
EDGE_LIGHT = (33.0, 29.0, 30.0)                       # what the arc adds to each channel at its brightest: a grey, less yellow than the olive dome
EDGE_LIGHT_R, EDGE_LIGHT_IN, EDGE_LIGHT_OUT = 8.8, 0.45, 0.38   # the arc's middle and how softly it fades inwards and outwards (sigmas)
EDGE_LIGHT_TURN = ((-105.0, 0.0), (-80.0, 0.25), (-60.0, 0.35), (-40.0, 0.55), (-20.0, 0.92), (-5.0, 1.0), (10.0, 0.75), (22.0, 0.15), (32.0, 0.0))   # the arc's strength along the rim
EDGE_SHADE = ((6.4, 0.0), (7.8, -0.32), (8.5, -0.08), (9.2, 0.35), (9.8, 0.58), (11.2, 0.70))   # by radius: how much of the dome's colour the shade takes; below 0 it gives: the original's dome keeps its olive up to the rim and falls off there, the generated one is already dim
EDGE_SHADE_TURN = ((-20.0, 0.0), (15.0, 0.55), (35.0, 1.0), (100.0, 1.0), (125.0, 0.6), (150.0, 0.0))


def along(turn: tuple[tuple[float, float], ...], at: float) -> float:
    """A strength given at a few places, passed smoothly from one to the next; 0 outside them."""
    for (a, va), (b, vb) in zip(turn, turn[1:]):
        if a <= at <= b:
            t = (at - a) / (b - a)
            return va + (vb - va) * t * t * (3 - 2 * t)
    return 0.0


def edge_at(r: float, angle: float) -> tuple[float, float]:
    """(light, shade) of the socket dome's rim at `r` units from its centre: the light 0 to 1, the shade the share of the dome's colour it takes."""
    away = (r - EDGE_LIGHT_R) / (EDGE_LIGHT_IN if r < EDGE_LIGHT_R else EDGE_LIGHT_OUT)
    return along(EDGE_LIGHT_TURN, angle) * math.exp(-away * away / 2), along(EDGE_SHADE_TURN, angle) * along(EDGE_SHADE, r)


def shade_edge(face: Image, ring: Ring) -> None:
    """Lay the rim's grey light and dark lower right side on a socket dome; the alpha and the middle of the dome stay."""
    c = ring.circle
    ux, uy = c.width / face.w, c.height / face.h
    for y in range(face.h):
        for x in range(face.w):
            dx, dy = (x + 0.5) * ux - c.cx, (y + 0.5) * uy - c.cy
            light, shade = edge_at(math.hypot(dx, dy), math.degrees(math.atan2(dy, dx)))
            if light <= 0 and shade == 0:
                continue
            o = (y * face.w + x) * 4
            for k in range(3):
                face.data[o + k] = min(255, int(round(face.data[o + k] * (1 - shade) + EDGE_LIGHT[k] * light)))


def dome_plate(local_root: Path, ring: Ring, gain: float = 1.0) -> Image:
    """The socket dome: the same glossy dome as the plus and minus with its bar taken out, drawn so large that its ring falls outside the circle (`DOME_SHARE`), and cut to this circle; its reflection scaled by `gain`, its rim lit and shaded as the original's (`shade_edge`). No ring, so no brass tone."""
    c = ring.circle
    large = school_kit.Circle(c.width, c.height, c.cx, c.cy, round(c.cut / DOME_SHARE - c.trim, 3), c.trim)
    placed = placed_minus(local_root, large)
    face = part_of(ring, without_bar(centred(placed, large, symbol_offset(placed, large)), large))
    scale_reflection(face, ring, gain)            # first: it reads the dome's own round shading
    shade_edge(face, ring)
    return face


def symbol_shift(ring: Ring) -> tuple[float, float]:
    """How far a symbol moves from the original art's cells so that it stands to this dome as it stands to the original's."""
    x, y = ORIGINAL_DOME[ring.art]
    return ring.circle.cx - x, ring.circle.cy - y


def marker_name(name: str) -> str:
    """The map marker (`marker_kit.py`, #3207) whose drawing a message button shows."""
    return "mm_" + name.removeprefix("mmb_")


def marker_sheet(local_root: Path, name: str) -> Path:
    """The picture a symbol is cut from, as `marker_kit.py` reads it: the marker sheet, or the item of its own that replaced the marker's cell."""
    item = marker_kit.REDRAWN.get(marker_name(name), marker_kit.MARKER_ITEM)
    return local_root / "outbox" / marker_kit.MARKER_BATCH / f"{item}.png"


def cropped(picture: Image, x0: int, y0: int, x1: int, y1: int) -> Image:
    out = Image(x1 - x0, y1 - y0, bytearray((x1 - x0) * (y1 - y0) * 4))
    for y in range(out.h):
        i = ((y0 + y) * picture.w + x0) * 4
        out.data[y * out.w * 4:(y + 1) * out.w * 4] = picture.data[i:i + out.w * 4]
    return out


def marker_symbol(local_root: Path, name: str) -> Image:
    """The symbol of a message button: its marker's cell of the sheet (or the picture that replaced it), cut and keyed by `marker_kit.py`, cropped to what is drawn."""
    marker = marker_name(name)
    try:
        picture = pngio.read(marker_sheet(local_root, name))
    except (OSError, pngio.PngError) as error:
        raise RingError(f"the marker drawing of #3207 cannot be read: {error}") from error
    cell = marker_kit.keyed(picture if marker in marker_kit.REDRAWN else marker_kit.sheet_cell(picture, marker))
    on = [i for i in range(cell.w * cell.h) if cell.data[i * 4 + 3] > 40]
    if not on:
        raise RingError(f"{name}: the marker sheet's cell is empty")
    xs, ys = [i % cell.w for i in on], [i // cell.w for i in on]
    return cropped(cell, min(xs), min(ys), max(xs) + 1, max(ys) + 1)


def marker_face(local_root: Path, ring: Ring, state: str) -> Image:
    symbol = marker_symbol(local_root, ring.name)
    x0, y0, x1, y1 = SYMBOL_BOXES[ring.name]
    mx, my = ring.master[0] / ring.circle.width, ring.master[1] / ring.circle.height
    scale = math.sqrt((x1 - x0) * mx * (y1 - y0) * my / (symbol.w * symbol.h))   # the original symbol's area: its share of the disc, whatever the drawing's aspect
    w, h = max(1, round(symbol.w * scale)), max(1, round(symbol.h * scale))
    small = school_kit.resampled(symbol, w, h)
    if state == "idle":
        for i in range(w * h):
            for c in range(3):
                small.data[i * 4 + c] = int(round(small.data[i * 4 + c] * IDLE_DIM[ring.name]))
    face = dome_plate(local_root, ring, MARKER_REFLECTION_GAIN[state])
    dx, dy = symbol_shift(ring)
    over(face, small, round(((x0 + x1) / 2 + dx) * mx - w / 2), round(((y0 + y1) / 2 + dy) * my - h / 2))
    return face


RED_DE = 25                  # a cell whose red exceeds its green by this much is the symbol (the plate is olive), as `small_kit.py`
LIT = 140                    # a symbol cell this red is the symbol's body; a dimmer one is the glow round it
SAMPLES = 6                  # a drawn shape's coverage of a master pixel is sampled on a SAMPLES x SAMPLES grid


def symbol_colours(frame: Image) -> dict[tuple[int, int], tuple[int, int, int]]:
    """The red cells inside the dome and their colours."""
    out = {}
    for y in range(frame.h):
        for x in range(frame.w):
            r, g, b, a = frame.data[(y * frame.w + x) * 4:(y * frame.w + x) * 4 + 4]
            if a and r - g >= RED_DE and math.hypot(x - 11, y - 11) < 9:
                out[(x, y)] = (r, g, b)
    return out


def drawn(ring: Ring, shade) -> Image:
    """A layer at the master size: `shade(x, y)` (art units) returns a colour inside the shape, None outside; the coverage is sampled, the colour the mean of the samples inside."""
    mw, mh = ring.master
    out = Image(mw, mh, bytearray(mw * mh * 4))
    ux, uy = ring.circle.width / mw, ring.circle.height / mh
    for py in range(mh):
        for px in range(mw):
            hits = [c for j in range(SAMPLES) for i in range(SAMPLES) if (c := shade((px + (i + 0.5) / SAMPLES) * ux, (py + (j + 0.5) / SAMPLES) * uy)) is not None]
            if hits:
                o = (py * mw + px) * 4
                out.data[o:o + 4] = bytes((*(round(sum(h[k] for h in hits) / len(hits)) for k in range(3)), round(255 * len(hits) / (SAMPLES * SAMPLES))))
    return out


@dataclass(frozen=True)
class Wedge:
    """A sideways isosceles triangle in original cells: the tip's and the base's column edge, the axis row and the half height at the base (the method of #3272)."""
    tip: float
    base: float
    axis: float
    half: float
    colour: tuple[int, int, int]

    def holds(self, x: float, y: float) -> bool:
        along = (x - self.tip) / (self.base - self.tip)
        return 0.0 <= along <= 1.0 and abs(y - self.axis) <= self.half * along


def fit_wedge(frame: Image) -> Wedge:
    """The straight-edged triangle of a frame's staircase of red cells: it spans the cells' columns, stands on their middle row and covers the same area; the tip is at the end with the shorter column."""
    cells = symbol_colours(frame)
    columns: dict[int, int] = {}
    for x, _ in cells:
        columns[x] = columns.get(x, 0) + 1
    first, last = min(columns, default=0), max(columns, default=0)
    if first == last or columns[first] == columns[last]:
        raise RingError("no sideways red triangle in the frame")
    left = columns[first] < columns[last]
    rows = [y for _, y in cells]
    colour = tuple(round(sum(c[k] for c in cells.values()) / len(cells)) for k in range(3))
    return Wedge(first if left else last + 1, last + 1 if left else first, (min(rows) + max(rows) + 1) / 2.0, len(cells) / (last + 1 - first), colour)  # type: ignore[arg-type]


# The lit frames of the cycle arrows (ARC-UI-4801; measured on arts 757 and 758, frames 1 and 2): the red cells are not flat but glow from the middle of the button: the green and blue channels follow a round bump
# G = B = GLOW_PEAK * exp(-d^2 / (2 GLOW_SIGMA^2)) of the distance d from the glow's centre (rms error 2 of 255 over the 36 cells), the red stays full (255); the idle frame is flat dark red. The glow's centre lies on the
# art's middle column (GLOW_CENTRE_X, the original's cell units) and a fifth of a unit above the arrow's axis, in both arrows and both lit frames.
GLOW_PEAK, GLOW_SIGMA = 150.0, 2.2
GLOW_CENTRE_X, GLOW_CENTRE_DY = 11.45, -0.2
# The dome's reflection (the pale arc along its upper left rim): the original's idle and hover frames carry the same arc, the pressed frame has it all but gone (ARC-UI-4801; measured on the screen at 2560 x 1440,
# 1920 x 1080 and 1024 x 768 as the brightest 1 unit square of the arc: 165 to 199 in idle and hover, 48 to 54 in pressed, of 255), so the pressed button looks pushed in. The generated dome's arc is weaker than the
# original's (136 to 164) and the same in every state, so it is scaled per state: `scale_reflection` lifts what the dome holds above its own round shading by these factors, set so that the rendered arc reaches
# the original's peak in each state on all three screens.
REFLECTION_GAIN = {"idle": 1.35, "hover": 1.35, "pressed": 0.24}
# The note buttons' dome (arts 145 to 148, ARC-UI-5996) holds the same arc at rest, but pressed it only dims to about half (195 and 103 of 255 in the original's cells), where the arrows' goes nearly out.
MARKER_REFLECTION_GAIN = {"idle": 1.35, "pressed": 0.6}


def reflection_excess(face: Image, ring: Ring) -> list[tuple[int, tuple[float, float, float]]]:
    """The pixels of a dome that stand above its round shading in the upper left quarter (pixel index, excess of each channel): the shading is the median of a ring of equal radius, so the arc, a small part of the ring, does not count in it."""
    c = ring.circle
    ux, uy = face.w / c.width, face.h / c.height
    mx, my = c.cx * ux, c.cy * uy
    bins: dict[int, list[tuple[int, int, int]]] = {}
    where: dict[int, int] = {}
    for y in range(face.h):
        for x in range(face.w):
            o = (y * face.w + x) * 4
            if face.data[o + 3] < 250:
                continue
            key = int(round(math.hypot(x + 0.5 - mx, y + 0.5 - my) * 2))
            bins.setdefault(key, []).append((face.data[o], face.data[o + 1], face.data[o + 2]))
            where[y * face.w + x] = key
    shading = {key: tuple(sorted(p[k] for p in px)[len(px) // 2] for k in range(3)) for key, px in bins.items()}
    out = []
    for index, key in where.items():
        x, y = index % face.w, index // face.w
        if x + 0.5 - mx > ux or y + 0.5 - my > uy:
            continue
        o = index * 4
        excess = tuple(max(0.0, face.data[o + k] - shading[key][k]) for k in range(3))
        if any(excess):
            out.append((o, excess))
    return out  # type: ignore[return-value]


def scale_reflection(face: Image, ring: Ring, gain: float) -> None:
    """Scale the dome's reflection by `gain` (1.0 changes nothing); the dome's shading and everything outside the upper left quarter stay."""
    if gain == 1.0:
        return
    for o, excess in reflection_excess(face, ring):
        for k in range(3):
            face.data[o + k] = max(0, min(255, int(round(face.data[o + k] + (gain - 1.0) * excess[k]))))


# Per-size reflection gain of the cycle arrows (ARC-UI-4905). The master carries `REFLECTION_GAIN`, but the brightest pixel of the arc a screen shows also depends on where the baked step's pixels fall on the screen's pixel grid (a
# thin arc is about one pixel wide), which differs by size and by arrow (the original's own arc is a fixed cell in an art of 23 x 23 units). So the bake takes, for the steps listed here, a picture of the part's own of the step (`bake.STEP_PICTURES`),
# made from the same face with this gain: STEP_REFLECTION_GAIN[step][arrow name][state]; a step or state not listed keeps the master's gain. Set so that the brightest `round(s)` pixel square of the arc on kit-drawn frames
# matches the original's on the same screen (s = the screen's pixels per unit: 2560 x 1440 -> step x2-3, 1920 x 1080 -> x1-2, 1024 x 768 -> x1-3; the measure and the numbers are in the ARC-UI-4905 composite). ARC-UI-4290 set 1024 x 768 again: the game now draws the original's frame there
# with a dimmer arc (185 and 180 of 255, where 4905 read 197 and 199).
STEP_REFLECTION_GAIN: dict[str, dict[str, dict[str, float]]] = {
    "x2-3": {"mpcycleleftbutton": {"idle": 1.44, "hover": 1.44}, "mpcyclerightbutton": {"idle": 1.41, "hover": 1.41}},
    "x1-2": {"mpcycleleftbutton": {"idle": 1.47, "hover": 1.47}, "mpcyclerightbutton": {"idle": 1.29, "hover": 1.29}},
    "x1-3": {"mpcycleleftbutton": {"idle": 1.38, "hover": 1.38, "pressed": 0.26}, "mpcyclerightbutton": {"idle": 1.44, "hover": 1.44, "pressed": 0.30}},
}


def step_gain(step: str, name: str, state: str) -> float:
    return STEP_REFLECTION_GAIN.get(step, {}).get(name, {}).get(state, REFLECTION_GAIN[state])


def step_pictures(local_root: Path, frames: Path, ring: Ring) -> dict[str, dict[str, Image]]:
    """The cycle arrow's own pictures of the steps that have a gain of their own: step -> part id -> the face of the master drawn with that gain, reduced as the bake reduces (`bake.resample`)."""
    out: dict[str, dict[str, Image]] = {}
    for step, by_name in STEP_REFLECTION_GAIN.items():
        if ring.name not in by_name:
            continue
        for ident, state in idents(ring):
            if state is None:
                continue
            out.setdefault(step, {})[ident] = bake.resample(face_of(local_root, frames, ring, state, step_gain(step, ring.name, state)), step)
    return out


def glow_colour(wedge_axis: float, x: float, y: float) -> tuple[int, int, int]:
    """The colour of a lit arrow's cell at (x, y) in the original's cell units: full red, the other channels the glow."""
    d2 = (x - GLOW_CENTRE_X) ** 2 + (y - (wedge_axis + GLOW_CENTRE_DY)) ** 2
    g = int(round(GLOW_PEAK * math.exp(-d2 / (2 * GLOW_SIGMA ** 2))))
    return 255, g, g


# The recess of the cycle arrows (ARC-UI-4290; arts 757 and 758, the same in all three frames): the red triangle is no flat sign on the dome but lies in a cut. The light comes from the upper left, so the cut's walls towards
# it are in shadow (black cells, 1 to 3 units wide) and the wall across from it (art 757's right side, art 758's lower right side) catches the light (olive cells two to three times as bright as the dome, fading over two units). The pressed frame
# holds the same cut one unit lower. Each side of the triangle has its wall here: (tone, width in units at the side's first end, at its second end; the ends of `WALL_SIDES`); tone below 0 is shadow (its opacity), above 0 the light's first colour as a share of `WALL_LIGHT`. Widths and tones are
# fitted to the original's cells; the steps of the cells are not kept (straight edges, a soft outer end).
WALL_LIGHT = (96, 90, 8)     # the lit wall next to the triangle, where it faces away from the light's side squarely (art 758's lower right side)
WALLS = {
    "mpcycleleftbutton": {"upper": (-1.0, 1.2, 2.9), "lower": (-1.0, 1.4, 1.9), "base": (0.5, 2.3, 2.3)},
    "mpcyclerightbutton": {"upper": (-1.0, 0.8, 1.25), "lower": (0.95, 2.0, 2.4), "base": (-1.0, 1.45, 1.4)},
}
WALL_SIDES = {"upper": ("tip", "top"), "lower": ("tip", "bottom"), "base": ("top", "bottom")}
WALL_ENDS = (0.8, 0.0)      # units: the shadow ends this far above the triangle's top corner and below its bottom one, as the original's cut does (it does not run round the corners)
WALL_SOFT = 0.25             # units: how far the shadow's outer end fades to each side of its width


def wall_at(wedge: Wedge, walls: dict[str, tuple[float, float, float]], x: float, y: float) -> tuple[float, float]:
    """(tone, width share) of the cut's wall at a point (cell units): the tone of the wall and how far out in it the point lies (0 at the triangle, 1 at the wall's outer end). Round a corner the walls of the two sides pass into each other by the direction from the corner."""
    corners = {"tip": (wedge.tip, wedge.axis), "top": (wedge.base, wedge.axis - wedge.half), "bottom": (wedge.base, wedge.axis + wedge.half)}
    middle = ((wedge.tip + 2 * wedge.base) / 3, wedge.axis)
    sides = {}
    for name, (a, b) in WALL_SIDES.items():
        (ax, ay), (bx, by) = corners[a], corners[b]
        length = math.hypot(bx - ax, by - ay)
        nx, ny = (by - ay) / length, -(bx - ax) / length
        if (middle[0] - ax) * nx + (middle[1] - ay) * ny > 0:
            nx, ny = -nx, -ny
        sides[name] = (nx, ny, (x - ax) * nx + (y - ay) * ny, ((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / length ** 2)
    name = max(sides, key=lambda key: sides[key][2])
    if sides[name][2] <= 0:                                  # under the triangle: the nearest side's wall, so no dome shows through the triangle's soft edge
        return walls[name][0], 0.0
    for key, (_, _, distance, along) in sides.items():
        if distance > 0 and 0 <= along <= 1:
            return walls[key][0], distance / (walls[key][1] * (1 - along) + walls[key][2] * along)
    corner = min(corners, key=lambda key: math.hypot(x - corners[key][0], y - corners[key][1]))
    first, second = {"tip": ("upper", "lower"), "top": ("upper", "base"), "bottom": ("lower", "base")}[corner]
    dx, dy = x - corners[corner][0], y - corners[corner][1]
    distance = math.hypot(dx, dy)
    turn = [math.acos(max(-1.0, min(1.0, (dx * sides[key][0] + dy * sides[key][1]) / distance))) for key in (first, second)]
    share = turn[0] / (turn[0] + turn[1])
    ends = [walls[key][1 + WALL_SIDES[key].index(corner)] for key in (first, second)]
    return walls[first][0] * (1 - share) + walls[second][0] * share, distance / (ends[0] * (1 - share) + ends[1] * share)


def wall_layer(ring: Ring, wedge: Wedge, dx: float, dy: float) -> Image:
    """The cut's walls round the triangle as a layer of the master's size: black in the shadow, `WALL_LIGHT` in the light; the opacity is the tone's, with a soft outer end."""
    walls = WALLS[ring.name]
    mw, mh = ring.master
    out = Image(mw, mh, bytearray(mw * mh * 4))
    ux, uy = ring.circle.width / mw, ring.circle.height / mh
    reach = max(max(side[1:]) for side in walls.values()) * (1 + WALL_SOFT) + 0.5   # units: no wall lies further out
    x0, x1 = sorted((wedge.tip + dx, wedge.base + dx))
    y0, y1 = wedge.axis - wedge.half + dy, wedge.axis + wedge.half + dy
    for py in range(max(0, int((y0 - reach) / uy)), min(mh, math.ceil((y1 + reach) / uy))):
        for px in range(max(0, int((x0 - reach) / ux)), min(mw, math.ceil((x1 + reach) / ux))):
            dark = light = 0.0
            for j in range(SAMPLES):
                for i in range(SAMPLES):
                    y = (py + (j + 0.5) / SAMPLES) * uy - dy
                    tone, out_share = wall_at(wedge, walls, (px + (i + 0.5) / SAMPLES) * ux - dx, y)
                    if tone < 0:
                        edge = min(1.0, max(0.0, (1.0 + WALL_SOFT - out_share) / (2 * WALL_SOFT)))
                        end = min(wedge.half + WALL_ENDS[0] - (wedge.axis - y), wedge.half + WALL_ENDS[1] - (y - wedge.axis))
                        end = min(1.0, max(0.0, 0.5 + end / (2 * WALL_SOFT)))
                        dark += -tone * edge * edge * (3 - 2 * edge) * end * end * (3 - 2 * end)
                    else:
                        light += tone * max(0.0, 1.0 - out_share) ** 1.3
            dark, light = dark / SAMPLES ** 2, light / SAMPLES ** 2
            alpha = dark + light
            if alpha > 0:
                o = (py * mw + px) * 4
                out.data[o:o + 4] = bytes((*(round(c * light / alpha) for c in WALL_LIGHT), round(255 * min(1.0, alpha))))
    return out


def wedge_face(local_root: Path, ring: Ring, frame: Image, state: str = "idle", gain: float | None = None) -> Image:
    wedge = fit_wedge(frame)
    face = dome_plate(local_root, ring, REFLECTION_GAIN[state] if gain is None else gain)
    dx, dy = symbol_shift(ring)
    lit = state != "idle"
    over(face, wall_layer(ring, wedge, dx, dy))
    over(face, drawn(ring, lambda x, y: (glow_colour(wedge.axis, x - dx, y - dy) if lit else wedge.colour) if wedge.holds(x - dx, y - dy) else None))
    return face


@dataclass(frozen=True)
class Arrow:
    """A block arrow pointing right, in original cells: the shaft's left edge, top and bottom; the head's base edge, tip edge, top and bottom."""
    left: float
    shaft_top: float
    shaft_bottom: float
    neck: float
    tip: float
    head_top: float
    head_bottom: float

    def holds(self, x: float, y: float) -> bool:
        if self.left <= x < self.neck:
            return self.shaft_top <= y <= self.shaft_bottom
        if self.neck <= x <= self.tip:
            axis, half = (self.head_top + self.head_bottom) / 2, (self.head_bottom - self.head_top) / 2
            return abs(y - axis) <= half * (self.tip - x) / (self.tip - self.neck)
        return False


def fit_arrow(cells: dict[tuple[int, int], tuple[int, int, int]]) -> Arrow:
    """The arrow of a frame's symbol cells (all of them): the shaft is what the second column holds, the head begins where a column grows past it and ends after the last column."""
    if len(cells) < 12:
        raise RingError("no arrow in the frame")
    xs = sorted({x for x, _ in cells})
    left = xs[0]
    shaft = sorted(y for x, y in cells if x == (xs[1] if len(xs) > 1 else left))
    neck = next((x for x in xs if min(y for i, y in cells if i == x) < shaft[0] or max(y for i, y in cells if i == x) > shaft[-1]), None)
    if neck is None:
        raise RingError("no arrow head in the frame")
    head = [y for x, y in cells if x >= neck]
    return Arrow(left, shaft[0], shaft[-1] + 1, neck, xs[-1] + 1.5, min(head) - 0.5, max(head) + 1.5)


def arrow_face(local_root: Path, ring: Ring, frame: Image, idle: Image, glow: bool) -> Image:
    """One outline for every state (the idle frame's, so the arrow neither grows nor moves), each state's own cells inside it."""
    cells = symbol_colours(frame)
    if not cells:
        raise RingError(f"{ring.name}: no red cells in a frame of the arrow")
    arrow = fit_arrow(symbol_colours(idle))
    body = {k: v for k, v in cells.items() if v[0] >= (LIT if glow else 0)} or cells

    def shade(x: float, y: float):
        if not arrow.holds(x, y):
            return None
        at = (int(x), int(y))
        if at in body:
            return body[at]
        return body[min(body, key=lambda k: (k[0] + 0.5 - x) ** 2 + (k[1] + 0.5 - y) ** 2)]

    face = empty_plate(local_root, ring)
    if glow:
        colour = tuple(round(sum(c[k] for c in body.values()) / len(body)) for k in range(3))
        mx, my = ring.master[0] / ring.circle.width, ring.master[1] / ring.circle.height
        halo = Image(ring.master[0], ring.master[1], bytearray(ring.master[0] * ring.master[1] * 4))
        mask = drawn(ring, lambda x, y: colour if arrow.holds(x, y) else None)
        reach = round(mx)
        plane = [mask.data[i * 4 + 3] / 255.0 for i in range(halo.w * halo.h)]
        for _ in range(2):
            for step in (1, halo.w):
                plane = [sum(plane[i + k * step] for k in range(-reach, reach + 1) if 0 <= i + k * step < len(plane)) / (2 * reach + 1) for i in range(len(plane))]
        for i, a in enumerate(plane):
            halo.data[i * 4:i * 4 + 4] = bytes((*colour, int(round(min(1.0, a) * 150))))
        over(face, halo)
    over(face, drawn(ring, shade))
    return face


SIGN = {"idle": (169, 0, 0), "hover": (255, 0, 0), "pressed": (255, 94, 94)}   # the original's own colours of the plus and minus sign in the three states
DOME_PRESSED, DOME_PRESSED_LIGHT = 0.55, 18.0   # a pressed dome keeps this share of its colour and no pixel lighter than this (the original's highlight arc goes out)
HALO_PEAK, HALO_SPREAD = 126.0, 2.25      # the narrow red halo of a pressed sign: peak x exp(-((units from the sign's edge + 0.5) / spread)^2), fitted to the original's pressed cells (art 23: mean 108 in the cells above and below the stroke, 60 one further, 16 beyond)
HALO_GREEN, HALO_BLUE = 0.17, 0.012       # the halo's green and blue as shares of its red
SIGN_LENGTH, SIGN_THICKNESS = 5.0, 1.0    # units: the stroke on arts 23, 24, 770 and 771 in every frame, the same on both sizes (#6103; before, 1.5 times as thick to make up for the weight of its hard cells, owner 2026-11-26)
SIGN_ROUND = 0.12                         # the radius of the stroke's corners, as a share of its thickness
# The sign is cut into the glass (#6103), measured as frame 0 less frame 3 (the empty dome) of the same arts: the slot's wall above the stroke, and left of it on the plus, is black for one unit (`SLOT`: how far the shaded wall reaches from the
# lying and the upright stroke; `SLOT_DARK` of the dome is taken, its outer edge fades over `SLOT_FADE` units); the glass at the lower right gets an olive light (`GLINT`, levels added) for `GLINT_REACH` units from the stroke, rising
# along u by `GLINT_ALONG` to its end on the minus, which has a faint light (`GLINT_FAINT` of it) under the stroke but for its first unit, and in the lower right corner on the plus. A pressed sign has neither: it is lit itself.
SLOT = {"minus": ((0.0, -1.0, False),), "plus": ((-1.0, -1.0, False), (-1.0, 0.0, False), (0.0, -1.0, False), (-1.0, 0.0, True))}      # (right, down, of the upright stroke)
SLOT_DARK, SLOT_FADE = 0.97, 0.25
GLINT, GLINT_REACH, GLINT_FAINT = (44.0, 41.0, 2.5), 1.25, 0.22
GLINT_ALONG = {"minus": (1.0, 2.1, 3.3), "plus": (0.4, 0.6, 2.6)}
SIGN_SAMPLES = 4                                 # a pixel's coverage by the sign is sampled on a SIGN_SAMPLES x SIGN_SAMPLES grid


def bar_distance(a: float, b: float) -> float:
    """How far a point lies outside one stroke (0 or less: on it): `a` along the stroke and `b` across it, in units from its middle."""
    r = SIGN_ROUND * SIGN_THICKNESS
    qa, qb = abs(a) - (SIGN_LENGTH / 2 - r), abs(b) - (SIGN_THICKNESS / 2 - r)
    return math.hypot(max(qa, 0.0), max(qb, 0.0)) + min(max(qa, qb), 0.0) - r


def sign_distance(u: float, v: float, plus: bool) -> float:
    """How far the point (u, v) units from the button's middle lies outside the sign (0 or less: on it): one lying stroke, and for the plus the same stroke upright."""
    return min(bar_distance(u, v), bar_distance(v, u)) if plus else bar_distance(u, v)


def swept_distance(a: float, b: float, move: tuple[float, float], upright: bool) -> float:
    """The distance to a stroke swept along `move`: the nearest of its places on the way."""
    steps = 5
    places = ((a - move[0] * i / steps, b - move[1] * i / steps) for i in range(steps + 1))
    return min(bar_distance(y, x) if upright else bar_distance(x, y) for x, y in places)


def step(value: float, low: float, high: float) -> float:
    return max(0.0, min(1.0, (value - low) / (high - low)))


def slot_shade(u: float, v: float, plus: bool) -> float:
    """How dark the wall of the sign's slot is at a point (0 to 1), beside the sign itself."""
    away = min(swept_distance(u, v, (right, down), upright) for right, down, upright in SLOT["plus" if plus else "minus"])
    return SLOT_DARK * (1.0 - step(away, -SLOT_FADE / 2, SLOT_FADE / 2))


def slot_glint(u: float, v: float, plus: bool) -> float:
    """How much of the olive light the glass has at a point (0 to 1): below and right of the stroke, fading away from it."""
    start, full, end = GLINT_ALONG["plus" if plus else "minus"]
    if v < (0.3 if plus else -0.2) or u < (start if plus else -SIGN_LENGTH / 2 + 1.0):
        return 0.0
    near = 1.0 - step(sign_distance(u, v, plus), 0.75, GLINT_REACH)
    return near * max(0.0 if plus or v < SIGN_THICKNESS / 2 else GLINT_FAINT, step(u, start, full)) * (1.0 - step(max(u, v) if plus else u, end - 0.5, end + 0.3))


def codex_face(local_root: Path, ring: Ring, state: str) -> Image:
    """The ONE generated ring and dome of the set (the idle Minus, its bar taken out, in the original's light) with the sign drawn by rule in it: the same stroke for every plus and minus, in the original's colour of the state, cut into
    the glass; a pressed button's dome is darkened and the sign has the original's narrow red halo instead of the slot's shade and light."""
    face = thin_plate(local_root, ring)
    circle, plus = ring.circle, "plus" in ring.name
    ux, uy = face.w / circle.width, face.h / circle.height
    steps = [(i + 0.5) / SIGN_SAMPLES for i in range(SIGN_SAMPLES)]
    for y in range(face.h):
        for x in range(face.w):
            u, v = (x + 0.5) / ux - circle.cx, (y + 0.5) / uy - circle.cy
            dome = 1.0 - ring_weight(circle, face.w, face.h, x, y, INNER["thin"])
            if dome <= 0:
                continue
            k = (y * face.w + x) * 4
            colour = [float(face.data[k + c]) for c in range(3)]
            if state == "pressed":
                dark = [c * DOME_PRESSED for c in colour]
                light = 0.3 * dark[0] + 0.59 * dark[1] + 0.11 * dark[2]
                if light > DOME_PRESSED_LIGHT:
                    dark = [c * DOME_PRESSED_LIGHT / light for c in dark]
                strokes = [bar_distance(u, v)] + ([bar_distance(v, u)] if plus else [])
                red = HALO_PEAK * math.sqrt(sum(math.exp(-2.0 * ((max(0.0, away) + 0.5) / HALO_SPREAD) ** 2) for away in strokes))      # both strokes light the plus's corners
                dark = [max(d, red * share) for d, share in zip(dark, (1.0, HALO_GREEN, HALO_BLUE))]
                colour = [d * dome + c * (1 - dome) for d, c in zip(dark, colour)]   # soft into the ring, no stepped edge
            if max(abs(u), abs(v)) <= SIGN_LENGTH / 2 + 1.5:
                total = [0.0, 0.0, 0.0]
                for i in steps:
                    for j in steps:
                        a, b = (x + i) / ux - circle.cx, (y + j) / uy - circle.cy
                        if sign_distance(a, b, plus) <= 0:
                            total = [t + c for t, c in zip(total, SIGN[state])]
                        elif state == "pressed":
                            total = [t + c for t, c in zip(total, colour)]
                        else:
                            shade, glint = 1.0 - slot_shade(a, b, plus), slot_glint(a, b, plus)
                            total = [t + c * shade + g * glint for t, c, g in zip(total, colour, GLINT)]
                colour = [t / SIGN_SAMPLES ** 2 for t in total]
            face.data[k:k + 3] = bytes(int(round(min(255.0, c))) for c in colour)
    return face


def face_of(local_root: Path, frames: Path, ring: Ring, state: str, gain: float | None = None) -> Image:
    if ring.method == "codex":
        return codex_face(local_root, ring, state)
    if ring.method == "pack":
        return toned(part_of(ring, state_frame(school_kit.pack_local(local_root), ring, state)[0]), ring.circle, INNER["pack"])
    if ring.method == "marker":
        return marker_face(local_root, ring, state)
    frame = original_frame(frames, ring, state)
    if ring.method == "wedge":
        return wedge_face(local_root, ring, frame, state, gain)
    return arrow_face(local_root, ring, frame, original_frame(frames, ring, "idle"), state != "idle")


def ring_parts(local_root: Path, frames: Path, ring: Ring) -> dict[str, Image]:
    return {ident: school_kit.empty_layer(ring.master) if state is None else face_of(local_root, frames, ring, state) for ident, state in idents(ring)}


# --- the shadow the run-time layer casts (for the sheets) -------------------------------------------------------------------------

SHADOWLESS = frozenset({299})   # bare domes in a ring that belongs to the picture below (`Shadowless` in the viewer's table; the quantity pane's arrow, ARC-UI-5993, #6002)


def sheet_shadow(ring: Ring) -> school_kit.Shadow | None:
    """The shadow a sheet draws under a new face: none for a part in a socket, as in the game: a socket dome (`AreaKitRoundParts.IsSocketDome`, #3347) or the character sheet's plus and minus (not in that table, #3321), nor for an art of `SHADOWLESS`."""
    return None if ring.in_socket or ring.art in SHADOWLESS else school_kit.shadow_of(ring.circle, ring.art)


def idents(ring: Ring) -> list[tuple[str, str | None]]:
    """The parts of a button and the state each one shows (None: the empty glyph)."""
    return [(f"plate.{ring.name}", "idle"), (f"glyph.{ring.name}", None), *((f"plate.{ring.name}_{s}", s) for s in ring.states if s != "idle")]


def sources_of(local_root: Path, frames: Path, ring: Ring, state: str) -> dict:
    """The hash of everything a face is made from; a missing input (a picture or a generated picture's own record) is an error."""
    sources: dict = {}

    def add(key: str, path: Path) -> None:
        if not path.is_file():
            raise RingError(f"{ring.name} {state}: no input {path}")
        sources[key] = {"sha256": button_kit.sha256_file(path)}

    def generated(batch: str, picture: Path) -> None:
        add(f"outbox/{batch}/{picture.name}", picture)
        add(f"outbox/{batch}/{picture.stem}.provenance.json", picture.with_suffix(".provenance.json"))

    if ring.method == "pack":
        path, index_sha = school_kit.pack_path(school_kit.pack_local(local_root), ring.name, STATE_FRAMES[state])
        key = f"{school_kit.PACK_DIR}/{ring.name}-f{STATE_FRAMES[state]:03d}"
        add(key, path)
        sources[key]["index_sha12"] = index_sha
        return sources
    generated(CODEX_BATCH, sheet_path(local_root))   # the ring and dome of every other face
    if ring.method == "marker":
        generated(marker_kit.MARKER_BATCH, marker_sheet(local_root, ring.name))
    elif ring.method in ("wedge", "arrow"):
        for number in sorted({STATE_FRAMES[state], *([0] if ring.method == "arrow" else [])}):   # the arrow's outline is the idle frame's
            add(f"census/frames/{ring.folder}/f{number}.png", frames / ring.folder / f"f{number}.png")
    return sources


def record_of(local_root: Path, frames: Path, ring: Ring, ident: str, image_path: Path, image: Image) -> dict:
    """The provenance record of a part (SWI-GEN-6): the method and the hash of everything it was made from."""
    state = dict(idents(ring))[ident]
    sources = {} if state is None else sources_of(local_root, frames, ring, state)
    c = ring.circle
    return {"part": ident, "rule": "ring_kit", "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(), "source": "none (empty layer)" if state is None else ring.method, "sources": sources,
            "empty": not any(image.data[3::4]), "parameters": {"circle_units": {"cx": c.cx, "cy": c.cy, "radius": c.radius, "trim": c.trim, "art_size": [c.width, c.height]}, "brass_target": list(BRASS), "master": [image.w, image.h]},
            "image_sha256": hashlib.sha256(image_path.read_bytes()).hexdigest(), "image_size": [image.w, image.h], "run_by": "agent"}


# --- the Codex sheets (owner rule 2026-11-26: a detail under about 40 units is generated large and reduced) ------------------------

CODEX_BATCH = "B-BUTTONS-RING"
CELL_SHARE = 0.4             # the disc's radius on a sent sheet, as a share of a cell's side (the rest is ground)
PLACE_SCALE = 12             # px per art unit of the placed frame: the generated disc registered onto the circle, before the reduction to the master


SHEET_ITEM = "pm"                                       # the one generated sheet: its rows are the buttons, its columns the states in the original's order
SHEET_NAMES, SHEET_STATES = ("char_minus", "char_plus"), ("idle", "pressed", "hover")
SHEET_SIZE = (1536, 1024)
SHEET_WHAT = ("the small Minus (top row) and Plus (bottom row) buttons of a character sheet. Symbol: a red enamel Minus (one straight horizontal bar) or Plus (two equal straight bars), small, in the middle of the dome, in a shallow dark slot. "
          "Columns, left to right: IDLE (deep red symbol), PRESSED (the symbol lit, pale pink-red core, a soft red light on the dome round it, as in image 1), HOVER (bright pure red symbol).")


def sheet_cells() -> list[tuple[int, int, str, str]]:
    """(column, row, button, state) of every cell, row by row."""
    return [(column, row, name, state) for row, name in enumerate(SHEET_NAMES) for column, state in enumerate(SHEET_STATES)]


def sheet_prompt() -> str:
    columns, rows = len(SHEET_STATES), len(SHEET_NAMES)
    return (f"Image 1 is the ORIGINAL low-resolution game art, enlarged with hard pixels: a grid of {columns} columns and {rows} rows of small round buttons on a flat mid-grey ground. It is the truth for the layout, for what each symbol is, where it stands, how big it is, and for the colour of every state. "
            "Image 2 shows the same buttons in the same grid from a blurry earlier upscale; use it ONLY as a hint of the materials and colours. Its blur and smeared edges are wrong and must not be copied.\n\n"
            f"TASK: redraw image 1 as one clean, sharp, high-definition sheet of the same {columns} x {rows} grid. The buttons are {SHEET_WHAT}\n\n"
            "EVERY BUTTON: a perfectly circular button seen straight from the front: a thin ring of aged darkened brass with a crisp bevel (a light edge at the upper left, a dark lower right, a thin dark outline), and inside it a smooth convex glossy dome with one narrow curved reflection at the upper left, as in image 1. "
            "The ring keeps the same width relative to the button as in image 1. All buttons of the sheet share exactly the same ring, dome, light and size relative to image 1; the states of one button differ only in the way image 1 shows, and the symbol keeps exactly the same shape, size and place in all of them. "
            "Late-1800s steampunk-gothic game interface, painted, muted dusty palette and the brightness of image 1.\n\n"
            "FRAMING: every button in the same place and at the same size as in image 1. Nothing outside the round buttons: NO drop shadow, no dark crescent, no halo, no stone, no parchment, no frame, no grid lines; the ground stays one perfectly flat mid-grey (RGB 128, 128, 128). "
            "No text, no letters, no watermark, no added ornament, no rivets, no studs, no noise, no grain that looks like dirt, no lens blur.\n\n"
            f"Output one PNG {SHEET_SIZE[0]} x {SHEET_SIZE[1]} px. It is reduced about six times afterwards, so every edge must be perfectly clean, sharp and even.\n")


def staged_cell(source: Image, circle: school_kit.Circle, side: int, smooth: bool) -> Image:
    """One cell of a sent sheet: the button of `source` (any scale of the art) with its circle in the middle at `CELL_SHARE` of the side, cut round, on the flat ground; `smooth` samples bilinearly (the pack), else by hard cells (the original)."""
    src = bled(source)
    ground = school_kit.CODEX_GROUND
    radius = CELL_SHARE * side
    per_unit = radius / circle.cut
    sx, sy = src.w / circle.width, src.h / circle.height
    out = Image(side, side, bytearray(bytes((*ground, 255)) * (side * side)))
    for y in range(side):
        for x in range(side):
            a = max(0.0, min(1.0, 0.5 - (math.hypot(x + 0.5 - side / 2, y + 0.5 - side / 2) - radius)))
            if a <= 0:
                continue
            fx = (circle.cx + (x + 0.5 - side / 2) / per_unit) * sx
            fy = (circle.cy + (y + 0.5 - side / 2) / per_unit) * sy
            if smooth:
                gx, gy = max(0.0, min(src.w - 1.0, fx - 0.5)), max(0.0, min(src.h - 1.0, fy - 0.5))
                x0, y0 = int(gx), int(gy)
                x1, y1, tx, ty = min(src.w - 1, x0 + 1), min(src.h - 1, y0 + 1), gx - x0, gy - y0
                colour = [(src.data[(y0 * src.w + x0) * 4 + c] * (1 - tx) + src.data[(y0 * src.w + x1) * 4 + c] * tx) * (1 - ty) + (src.data[(y1 * src.w + x0) * 4 + c] * (1 - tx) + src.data[(y1 * src.w + x1) * 4 + c] * tx) * ty for c in range(3)]
            else:
                i = (max(0, min(src.h - 1, int(math.floor(fy)))) * src.w + max(0, min(src.w - 1, int(math.floor(fx))))) * 4
                colour = list(src.data[i:i + 3])
            o = (y * side + x) * 4
            out.data[o:o + 3] = bytes(int(round(ground[c] * (1 - a) + colour[c] * a)) for c in range(3))
    return out


def paste(target: Image, picture: Image, ox: int, oy: int) -> None:
    for y in range(picture.h):
        o = ((oy + y) * target.w + ox) * 4
        target.data[o:o + picture.w * 4] = picture.data[y * picture.w * 4:(y + 1) * picture.w * 4]


def cell_of(sheet_image: Image, column: int, row: int) -> Image:
    columns, rows = len(SHEET_STATES), len(SHEET_NAMES)
    return cropped(sheet_image, round(column * sheet_image.w / columns), round(row * sheet_image.h / rows), round((column + 1) * sheet_image.w / columns), round((row + 1) * sheet_image.h / rows))


def registered(cell: Image, circle: school_kit.Circle, scale: int = PLACE_SCALE) -> Image:
    """The generated disc of a cell mapped onto the art's circle (its centre onto the centre, its radius onto the cut's radius) at `scale` px per unit, box-averaged; a disc whose size is far from the sent one's is refused."""
    cx, cy, radius = school_kit.disc_of_image(cell)
    share = radius / min(cell.w, cell.h) / CELL_SHARE
    if not school_kit.CODEX_FRAME_SCALE[0] - 0.04 <= share <= school_kit.CODEX_FRAME_SCALE[1] + 0.04:
        raise RingError(f"the generated button's size differs from the sent one's (share {share:.3f})")
    w, h = circle.width * scale, circle.height * scale
    per_unit = radius / circle.cut                        # generated px per art unit
    step = per_unit / scale                               # generated px per placed px
    foot = max(1, int(round(step)))
    out = Image(w, h, bytearray(w * h * 4))
    for y in range(h):
        oy = cy + ((y + 0.5) / scale - circle.cy) * per_unit
        for x in range(w):
            ox = cx + ((x + 0.5) / scale - circle.cx) * per_unit
            acc, count = [0, 0, 0], 0
            for j in range(foot):
                py = int(oy + (j + 0.5) * step / foot - step / 2)
                for i in range(foot):
                    px = int(ox + (i + 0.5) * step / foot - step / 2)
                    if 0 <= px < cell.w and 0 <= py < cell.h:
                        k = (py * cell.w + px) * 4
                        acc[0] += cell.data[k]
                        acc[1] += cell.data[k + 1]
                        acc[2] += cell.data[k + 2]
                        count += 1
            o = (y * w + x) * 4
            out.data[o:o + 3] = bytes(int(round(acc[c] / count)) for c in range(3)) if count else bytes(school_kit.CODEX_GROUND)
            out.data[o + 3] = 255
    return out


def codex_dirs(local_root: Path) -> tuple[Path, Path]:
    return local_root / "inbox" / CODEX_BATCH, local_root / "outbox" / CODEX_BATCH


def sheet_path(local_root: Path) -> Path:
    return codex_dirs(local_root)[1] / f"{SHEET_ITEM}.png"


_PLACED_CACHE: dict[tuple, Image] = {}


def placed_minus(local_root: Path, circle: school_kit.Circle) -> Image:
    """The generated idle Minus (the sheet's first cell, the only one a part uses) registered onto `circle`."""
    path = sheet_path(local_root)
    try:
        key = (str(path), path.stat().st_mtime_ns, circle)
        if key not in _PLACED_CACHE:
            _PLACED_CACHE[key] = registered(cell_of(pngio.read(path), 0, 0), circle)
    except (OSError, pngio.PngError) as error:
        raise RingError(f"no generated sheet {path} (run codex-inbox, then codex_batch.py run {CODEX_BATCH}): {error}") from error
    return _PLACED_CACHE[key]


def cmd_codex_inbox(args: argparse.Namespace) -> int:
    local_root = args.local_root
    local = school_kit.pack_local(local_root)
    frames = args.frames or local_root / "census" / "frames"
    inbox, outbox = codex_dirs(local_root)
    refs = inbox / "refs" / SHEET_ITEM
    for folder in (inbox / "prompts", refs, outbox):
        folder.mkdir(parents=True, exist_ok=True)
    columns, rows = len(SHEET_STATES), len(SHEET_NAMES)
    side = SHEET_SIZE[0] // columns
    pictures = {slot: Image(side * columns, side * rows, bytearray(side * columns * side * rows * 4)) for slot in ("original", "style")}
    for column, row, name, state in sheet_cells():
        ring = ring_named(name)
        paste(pictures["original"], staged_cell(original_frame(frames, ring, state), ring.circle, side, False), column * side, row * side)
        paste(pictures["style"], staged_cell(state_frame(local, ring, state)[0], ring.circle, side, True), column * side, row * side)
    ref_rows = []
    for slot, picture in pictures.items():
        path = refs / f"{slot}.png"
        pngio.write(path, picture)
        ref_rows.append({"slot": slot, "file": f"refs/{SHEET_ITEM}/{slot}.png", "sha256": button_kit.sha256_file(path)})
    prompt = inbox / "prompts" / f"{SHEET_ITEM}.txt"
    prompt.write_text(sheet_prompt(), encoding="ascii")
    item = {"id": SHEET_ITEM, "title": "small brass-ringed buttons: the plus and minus sheet", "prompt_file": f"prompts/{SHEET_ITEM}.txt", "prompt_sha256": hashlib.sha256(prompt.read_bytes()).hexdigest(),
            "size": list(SHEET_SIZE), "references": ref_rows, "outbox_file": f"outbox/{CODEX_BATCH}/{SHEET_ITEM}.png"}
    (inbox / "batch.json").write_text(json.dumps({"batch": CODEX_BATCH, "after": None, "items": [item]}, indent=2) + "\n", encoding="utf-8")
    print(f"RING KIT codex-inbox PASS: 1 sheet in {inbox}")
    return 0


# --- commands ---------------------------------------------------------------------------------------------------------------------

def selected(args: argparse.Namespace) -> list[Ring]:
    only = [n for n in args.only.split(",") if n] if args.only else None
    if only is None:
        return list(RINGS)
    unknown = sorted(set(only) - {r.name for r in RINGS})
    if unknown or not only:
        raise RingError(f"--only names buttons this slice does not hold: {unknown}")
    return [r for r in RINGS if r.name in only]


def cmd_check(args: argparse.Namespace) -> int:
    local_root = args.local_root
    frames = args.frames or local_root / "census" / "frames"
    if not local_root.is_dir():
        raise RingError(f"no local folder {local_root}")
    bad = []
    rings = selected(args)
    for ring in rings:
        c = ring.circle
        if min(c.cx - c.cut, c.cy - c.cut, c.width - c.cx - c.cut, c.height - c.cy - c.cut) < -OVERSHOOT:
            bad.append(f"{ring.name}: the circle leaves the art by more than {OVERSHOOT} unit")
        for state in ring.states:
            try:
                face_of(local_root, frames, ring, state)
                sources_of(local_root, frames, ring, state)
            except (RingError, school_kit.SchoolError) as error:
                bad.append(f"{ring.name} {state}: {error}")
    for line in bad:
        print(line)
    print("RING KIT check " + ("FAIL" if bad else f"PASS ({len(rings)} buttons, a face for every state, circles inside the arts)"))
    return 1 if bad else 0


def cmd_steps(args: argparse.Namespace) -> int:
    """Writes the steps' own pictures of the cycle arrows (`STEP_REFLECTION_GAIN`) under `--masters`/steps/; the master of each part there must be the one `build` writes."""
    local_root = args.local_root
    frames = args.frames or local_root / "census" / "frames"
    masters = args.masters or local_root / "masters"
    total = 0
    for ring in selected(args):
        parts = ring_parts(local_root, frames, ring)
        for step, pictures in step_pictures(local_root, frames, ring).items():
            for ident, picture in pictures.items():
                master = masters / f"{ident}.png"
                if not master.is_file() or master.read_bytes() != pngio.encode(parts[ident]):
                    raise RingError(f"{ident}: the master {master} is not the one this tool builds; build it first")
                print(f"{ident:34s} {step:5s} {picture.w} x {picture.h}")
                if not args.dry_run:
                    bake.write_step_picture(masters, step, ident, picture, bake.sha256(master.read_bytes()))
                total += 1
    print(f"RING KIT steps PASS ({total} step pictures" + (", dry run, nothing written)" if args.dry_run else ")"))
    return 0


def cmd_build(args: argparse.Namespace) -> int:
    local_root = args.local_root
    frames = args.frames or local_root / "census" / "frames"
    out = args.out or local_root / "masters"
    records = local_root / "provenance" / "rule" if args.out is None else out / "records"
    built = [(ring, ring_parts(local_root, frames, ring)) for ring in selected(args)]
    for _, parts in built if out.resolve() == (local_root / "masters").resolve() else ():
        for ident in [i for i in parts if i in fit.BOTTOM_STRIP_PARTS]:
            print(f"{ident}: passed by, {fit.BOTTOM_STRIP_PARTS[ident]}.py makes it (ARC-UI-5993)")
            del parts[ident]
    for ring, _ in built:
        for state in ring.states:
            sources_of(local_root, frames, ring, state)   # every input is there before anything is written
    total = 0
    for ring, parts in built:
        for ident, image in parts.items():
            covered = sum(1 for i in range(3, len(image.data), 4) if image.data[i] > 0) / (image.w * image.h)
            print(f"{ident:34s} {image.w} x {image.h}  {ring.method:6s}  covered {covered * 100:5.1f} %")
            total += 1
    if args.dry_run:
        print(f"RING KIT build DRY-RUN PASS ({total} parts); nothing written")
        return 0
    out.mkdir(parents=True, exist_ok=True)
    records.mkdir(parents=True, exist_ok=True)
    for ring, parts in built:
        for ident, image in parts.items():
            path = out / f"{ident}.png"
            pngio.write(path, image)
            (records / f"{ident}.json").write_text(json.dumps(record_of(local_root, frames, ring, ident, path, image), indent=2) + "\n", encoding="utf-8")
    print(f"RING KIT build PASS ({total} parts written to {out})")
    return 0


# --- the sheets for the owner ---------------------------------------------------------------------------------------------------------

SHEET_MARGIN = 5.0           # units of ground round a button on the sheets
REAL_PX = 2.4                # px per art unit on a 2560 x 1440 screen (1440 / 600 units)


def staged(picture: Image, ring: Ring, shadow: school_kit.Shadow | None) -> Image:
    """A picture of the art's box (any size) on the sheet's ground with `SHEET_MARGIN` units round it, and the run-time layer's shadow under it when one is given (`AreaKitRoundParts.ShadowAt`'s formula)."""
    c = ring.circle
    ux, uy = picture.w / c.width, picture.h / c.height
    mw, mh = int(round(SHEET_MARGIN * ux)), int(round(SHEET_MARGIN * uy))
    w, h = picture.w + 2 * mw, picture.h + 2 * mh
    out = Image(w, h, bytearray(bytes((*school_kit.GROUND, 255)) * (w * h)))
    for y in range(h):
        for x in range(w):
            o = (y * w + x) * 4
            if shadow is not None:
                px, py = (x - mw + 0.5) / ux, (y - mh + 0.5) / uy
                moved = math.hypot(px - c.cx - shadow.offset, py - c.cy - shadow.offset) - c.cut
                edge = 1.0 / (1.0 + math.exp(max(-60.0, min(60.0, 1.702 * moved / shadow.sigma))))
                keep = max(0.0, min(1.0, 0.5 - (math.hypot(px - c.cx, py - c.cy) - c.cut) * ux))
                a = shadow.strength * edge * (1.0 - keep)
                out.data[o:o + 3] = bytes(int(round(g * (1 - a))) for g in school_kit.GROUND)
    over(out, picture, mw, mh)
    return out


def magick(*command: str) -> None:
    subprocess.run(["magick", *command], check=True)


def label(path: Path, width: int, height: int, text: str, size: int = 18) -> Path:
    magick("-size", f"{width}x{height}", "xc:#202020", "-font", school_kit.LABEL_FONT, "-fill", "white", "-pointsize", str(size), "-gravity", "center", "-annotate", "+0+0", text, str(path))
    return path


def cmd_sheet(args: argparse.Namespace) -> int:
    """The composite for the owner: per button ORIGINAL (idle, pressed, hover) | NEW (the same, with the shadow except under a part in a socket, `sheet_shadow`; the row's label says which), two columns of buttons; `--real`: every button idle and pressed at its size on a 2560 x 1440 screen."""
    local_root = args.local_root
    frames = args.frames or local_root / "census" / "frames"
    if shutil.which("magick") is None:
        raise RingError("ImageMagick `magick` is not installed")
    rings = selected(args)
    states = ("idle", "pressed", "hover")
    per_unit = 4 * args.zoom
    cell = int((29 + 2 * SHEET_MARGIN) * per_unit)
    label_w, gap = 170, 10
    parts = {ring.name: ring_parts(local_root, frames, ring) for ring in rings}

    def part(ring: Ring, state: str) -> Image:
        return parts[ring.name][f"plate.{ring.name}" if state == "idle" else f"plate.{ring.name}_{state}"]

    work = Path(tempfile.mkdtemp(prefix="ring-sheet-"))
    try:
        blank, spacer = label(work / "blank.png", cell, cell, "no hover"), work / "spacer.png"
        magick("-size", f"{gap}x{cell}", "xc:#d0d0d0", str(spacer))
        rows = []
        for ring in rings:
            cells: list[Path] = [label(work / f"{ring.name}-label.png", label_w, cell, f"{ring.name}\nart {ring.art}\n{ring.method}\nnew: {'no shadow' if sheet_shadow(ring) is None else 'shadow'}")]
            for new in (False, True):
                cells.append(spacer)
                for state in states:
                    if state not in ring.states:
                        cells.append(blank)
                        continue
                    box = (ring.circle.width * per_unit, ring.circle.height * per_unit)
                    picture = part(ring, state) if new else school_kit.upscaled(original_frame(frames, ring, state), ring.master)
                    shot = staged(picture, ring, sheet_shadow(ring) if new else None)
                    path = work / f"{ring.name}-{int(new)}-{state}.png"
                    pngio.write(path, shot)
                    show = (round(shot.w * box[0] / ring.master[0]), round(shot.h * box[1] / ring.master[1]))
                    magick(str(path), "-filter", "Lanczos" if new else "point", "-resize", f"{show[0]}x{show[1]}!", "-background", "#202020", "-gravity", "center", "-extent", f"{cell}x{cell}", str(path))
                    cells.append(path)
            row = work / f"{ring.name}-row.png"
            magick(*map(str, cells), "+append", str(row))
            rows.append(row)
        width = label_w + 2 * (gap + 3 * cell)
        head = work / "head.png"
        magick("-size", f"{width}x44", "xc:#202020", "-font", school_kit.LABEL_FONT, "-fill", "white", "-pointsize", "22", "-annotate", f"+{label_w + gap + 10}+30", "ORIGINAL: idle | pressed | hover",
               "-annotate", f"+{label_w + 2 * gap + 3 * cell + 10}+30", "NEW: idle | pressed | hover", str(head))
        half = (len(rows) + 1) // 2
        columns = []
        for k, chunk in enumerate((rows[:half], rows[half:])):
            if chunk:
                path = work / f"column-{k}.png"
                magick(str(head), *map(str, chunk), "-background", "#202020", "-append", str(path))
                columns.append(path)
        magick(*map(str, columns), "-background", "#202020", "-splice", "16x0", "+append", "-chop", "16x0", str(args.out))
        if args.real:
            real_sheet(work, args.real, rings, frames, part)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    print(f"RING KIT sheet PASS: {args.out}" + (f", {args.real}" if args.real else ""))
    return 0


def real_sheet(work: Path, out: Path, rings: list[Ring], frames: Path, part) -> None:
    """Every button at `REAL_PX` px per unit, 1:1 pixels: original and new (with the shadow except under a part in a socket, `sheet_shadow`), idle and pressed."""
    cell = int(round((29 + 2 * SHEET_MARGIN) * REAL_PX))
    label_w = 150
    lines = []
    for state in ("idle", "pressed"):
        for new in (False, True):
            cells = [label(work / f"real-{state}-{int(new)}-label.png", label_w, cell, f"{'NEW' if new else 'ORIGINAL'} {state}", 14)]
            for ring in rings:
                path = work / f"real-{ring.name}-{state}-{int(new)}.png"
                size = (round(ring.circle.width * REAL_PX), round(ring.circle.height * REAL_PX))
                if new:
                    shot = staged(part(ring, state), ring, sheet_shadow(ring))
                    pngio.write(path, shot)
                    magick(str(path), "-filter", "Lanczos", "-resize", f"{round(shot.w * size[0] / ring.master[0])}x{round(shot.h * size[1] / ring.master[1])}!", "-background", "#202020", "-gravity", "center", "-extent", f"{cell}x{cell}", str(path))
                else:
                    pngio.write(path, staged(school_kit.upscaled(original_frame(frames, ring, state), size), ring, None))
                    magick(str(path), "-background", "#202020", "-gravity", "center", "-extent", f"{cell}x{cell}", str(path))
                cells.append(path)
            line = work / f"real-line-{state}-{int(new)}.png"
            magick(*map(str, cells), "+append", str(line))
            lines.append(line)
    title = label(work / "real-title.png", label_w + cell * len(rings), 30, "Actual size on a 2560 x 1440 screen (view at 1:1 zoom)", 16)
    magick(str(title), *map(str, lines), "-background", "#202020", "-append", str(out))


def self_test() -> int:
    code = subprocess.run([sys.executable, "-B", "-m", "unittest", "tools.steamwoven_ui.controls.test_ring_kit"], cwd=UI_TOOLS.parents[1]).returncode
    print("RING KIT self-test " + ("PASS" if code == 0 else "FAIL"))
    return code


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "check", "sheet", "codex-inbox", "steps", "self-test"):
        p = sub.add_parser(name)
        if name == "self-test":
            continue
        p.add_argument("--local-root", type=Path, default=None, help="the steamwoven-ui folder of the main checkout's local/ (default)")
        p.add_argument("--frames", type=Path, help="the original's frames (default: census/frames of the local root)")
        if name != "codex-inbox":
            p.add_argument("--only", help="button names, comma separated")
        if name == "build":
            p.add_argument("--out", type=Path)
            p.add_argument("--dry-run", action="store_true")
        if name == "steps":
            p.add_argument("--masters", type=Path, help="the masters folder whose steps/ folder is written (default: the local root's masters)")
            p.add_argument("--dry-run", action="store_true")
        if name == "sheet":
            p.add_argument("--out", type=Path, required=True)
            p.add_argument("--real", type=Path, help="also write the actual-size strip here")
            p.add_argument("--zoom", type=int, default=1, choices=range(1, 5))
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    if args.local_root is None:
        args.local_root = prompt_library.default_local_root()
    try:
        return {"build": cmd_build, "check": cmd_check, "sheet": cmd_sheet, "codex-inbox": cmd_codex_inbox, "steps": cmd_steps}[args.command](args)
    except (RingError, school_kit.SchoolError, OSError, pngio.PngError, subprocess.CalledProcessError) as error:
        print(f"RING KIT {args.command} ERROR: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
