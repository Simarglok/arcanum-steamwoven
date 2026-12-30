"""ARC-DEV-4216: where the game draws each socketed kit part against the original art's socket (TRD SWI-VER-10).

    python3 -B tools/steamwoven_ui/checks/centring_check.py CAPTURES --kit BAKED [--symbols FRAMES] [--pressed] [--out TABLE.md]

`CAPTURES` is the folder the kit smoke wrote with `ARC_STEAMWOVEN_CENTRING` (one JSON file per window and size: the kit parts drawn over the kit, and the original arts drawn with no kit, rectangles in viewport pixels).
`BAKED` is the folder that run's `ARC_STEAMWOVEN_KIT` named (`x1`, `x1-2`, ...). Nothing in either is changed and no picture is written. Exit 0 = pass, 1 = a part failed, 2 = an input could not be used.

The socketed parts, their centres and the limit are `socket_check`'s (#4214); the shift of a socket dome is the run time's own (`AreaKitRoundParts.SocketShift`), carried in the capture.
For the round buttons of a two-strip screen (321, 323, 757, 758) it includes the move onto the drawn ring or body (`SteamwovenKitSeat`, #4287), so a wrong move is not seen here: `round_centres.py` (SWI-VER-13) judges it. There is no table here.

For one drawn part and state:

* socket: the original art's rectangle R (the same art drawn with no kit, the nearest of them), at (expected centre of the art's circle + the dome's shift) units of the art;
* drawn: the alpha-weighted centre of the state's face of the baked step, placed in the kit's draw rectangle K (the states of a part share the rectangle: the viewer swaps the texture only);
* offset = drawn - socket, in original units (R's pixels per unit). `placement` is the same with a perfectly centred face: what the runtime's layout, shift, scaling and rounding add on their own. The rest is the face (#4214).

Rings over buttons (#4295): a hardware layer drawn over a round button is no socketed part, so it is measured on its own. For each ring layer of `RINGS` in the capture the opening (the enclosed transparent pocket of its baked master) is placed
in the layer's draw rectangle and compared with the centre of the button the original draws there (`RINGS` names its arts) and with that art's socket (`socket_check`'s, the circle centre plus the plate's shift); the offset is in original units and
in device px. A layer is whole device pixels, so a ring is failed when its offset is above `LIMIT` units AND above half a device pixel (plus `GRID_SLACK_PX`) on either axis (`GRID_PX`; the recorded exception of TRD SWI-VER-10, ARC-UI-4226): inside half a pixel the row
reads `grid`. An offset that is the same in units at all of `SIZES` is no rounding and fails (`mark_constant`, ARC-UI-5539). The cycle ring is read by the middle of its brass band (`BAND_RINGS`). Lens rings (`LENS_RINGS`) have no button; the table counts them. A ring with no button in reach is failed.

The character sheet's tab plates (`TAB_PLATES`, arts 34 to 36, ARC-UI-4853) are measured against the socket of the ring in art 22 (the art's middle plus `TAB_SOCKET_SHIFT`), by the dome the eye sees: the idle face's `visible_dome` in every state (the dark disc rule;
the hover and pressed layers only add a glow). Three sizes are read (`SIZES`).

The barter cycle arrows (`plate.mpcycleleftbutton` and `plate.mpcyclerightbutton`, arts 757 and 758, ARC-UI-4953) stand in the captures' window `barter-follower` (ARC-UI-4263) by their alpha; the dome the eye sees is read from the
frames of the smoke's cycle states (`--cycle-frames DIR`, see `reflection_meter`): in each state (idle, hover, pressed) at `SIZES` the centre of the dome, the bounding box of the dome's body (the pixels darker than `CYCLE_DARK`, luma 0 to 255, and less brass than `CYCLE_BRASS`,
connected to those in its middle; a body that runs out of the ring is not read and fails, ARC-DEV-5595), of the kit's frame against the original's frame, after the kit frame is laid over the original's by `reflection_meter.window_shift` (the brass ring round the dome, found in each idle frame, whole px). So the offset is the dome's against the *ring it sits in*, in every state, and the arrow's place in the window is not judged here. Offset = kit - original, in original units and device px; the arrows pass
under the same rule as the rings (`LIMIT` units, or half a device pixel plus `GRID_SLACK_PX` on each axis: both centres are read to half a pixel, so a real error of up to 0.6 px passes: 0.25 units at 2560 x 1440, 0.5 at 1024 x 768). The two arrows share one window, so their shifts must agree within 1 px (else both fail); the dark body is read below luma 90 (Rec. 709 here, the reflection meter's is Rec. 601), so a pale arc that crosses that level in only one variant would cut the box on its side.

The top strip's light buttons (`light_plates`, ARC-UI-4263): the five square plates (Character, Inventory, Logbook, the Map button's two faces) and their lit faces `state.*_on` are measured like the socketed parts, the centre of the face's alpha against the
middle of the original art's rectangle; the smoke's windows `bar-idle-*` and `bar-lit-*` draw all ten. The window `barter-follower` is the barter window as the follower's (art 825), the only one with the cycle buttons: their place in the window is in
the captures, `--cycle-frames` reads the dome in its ring.

Symbols (`--symbols FRAMES`, ARC-UI-4263, `symbol_centre`): the symbol layers `glyph.*` against the symbol of the original's frames (`FRAMES`: the local census, `local/steamwoven-ui/census/frames`). It needs the private venv of `schematic.py`; without the
option the run says that the symbols were not measured. A symbol painted into its plate (the empty `glyph.*` layers) is not measured: a by-hand check (TRD SWI-VER-10).

Held buttons (`--pressed`, ARC-UI-4453, `pressed_centre`): the six ringed buttons of the play screen and the menu strips' Back and Next (ARC-UI-5553, the menu smoke's new character screen), each held down in the smoke: the pressed dome against the ring's opening, read in the rendered frame (`CAPTURES/pressed`), under the rings' rule.
It needs the private venv too; without the option the run says that the held buttons were not measured (the ring rows then judge the pressed state by the idle dome).

A part is failed when the offset's length is above `socket_check.CENTRE_LIMIT`. A drawn part with no original art to measure against is failed too (`no reference`), and so is a socketed art drawn with no kit
where no kit part stood over the kit (state `missing`; `UNWIRED` names the known ones), so nothing is left out. A run also fails when a window of `WINDOWS` is not captured at both `SIZES`.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import sys
from dataclasses import dataclass, replace
from functools import lru_cache
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.controls import button_kit  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.checks import reflection_meter, socket_check  # noqa: E402
from tools.steamwoven_ui.sheet import school_kit  # noqa: E402

LIMIT = socket_check.CENTRE_LIMIT

# The one part the original draws a different art for (TRD "Sheet buttons", owner 2026-11-26): on the sheet's two discs the original draws its 19 x 19 minus and plus (23, 24); the kit's 21 x 21 pair (770, 771)
# stands at the same corner, which puts its knob in the fixture's socket. For these the socket is the part's own circle measured from that art's corner. {the part's art: (the art drawn there, its size in units)}.
CORNER_REFERENCE = {770: (23, (19, 19)), 771: (24, (19, 19))}

# What a whole run holds: the windows the two smoke runs capture and the two sizes. A capture that is missing fails the run.
WINDOWS = ("play", "bar-idle-town", "bar-idle-world", "bar-lit-town", "bar-lit-world", "inventory", "loot", "barter", "barter-follower", "sheet-skills", "sheet-tech", "sheet-spells", "sheet-schemes", "logbook", "schematics", "quantity-note", "dialog-box", "new-character", "creation-skills", "creation-tech", "creation-spells", "creation-schemes")
SIZES = ("2560x1440", "1920x1080", "1024x768")

# Socketed arts the viewer is known to draw from the original although the kit holds a part, each with its issue.
UNWIRED: dict[int, str] = {}   # none now: the three skill-group tabs (34, 35, 36) are wired since #4488


# Ring layers over buttons (#4295): {the kit part: the original arts of the buttons it is laid over}. The bottom strip's four round buttons (470-473), the top strip's round button (137), the menu strips' two (321, 323).
STRICT_RINGS = frozenset({"hardware.menu_ring"})   # rings over a dark dome: no fallback to the pocket's centre when the brass edge cannot be read (#4391)
RINGS = {"hardware.hud_ring": (470, 471, 472, 473), "hardware.hud_top_ring": (137,), "hardware.menu_ring": (321, 323), "hardware.sheet_tab_ring": (34, 35, 36), "hardware.cycle_ring": (757, 758)}
# ARC-UI-4488: the ring of the character sheet's tabs is lit from the upper left like the original's, so its lower right brass is dark (red 60 to 80 where the other rings' lowest is above 80): its inner edge is read by the half-rise of each ray's own
# brightness, not by a fixed brass colour, and it has no fallback to the pocket's centre.
RELATIVE_RINGS = frozenset({"hardware.sheet_tab_ring"})
# ARC-UI-5539: the cycle ring is a full round band lit from the upper left. Its lit inner lip starts at the opening's edge there and its dark one about 0.6 unit further out at the lower right, so any reading of the inner edge alone stands 0.2 unit right
# and down (the original's own socket, which is concentric with its dome, reads +0.16, +0.33 the same way). Light moves the two edges of the band apart, a brass off its place moves them together: the middle of both edges is read (`band_middle`).
BAND_RINGS = frozenset({"hardware.cycle_ring"})
BAND_CUT = 0.3           # share of a ray's brightest brass where the band ends: low, so near the metal's own edge and not its lit ridge (0.25 to 0.35 agree within 0.07 unit on the master, the half cut follows the ridge towards the light)
BAND_MIN_PEAK = 40.0     # luma: a ray whose brightest sample is darker has no brass
# ARC-UI-5869: rings round about the middle of their canvas by construction, with a clean circle for the inner edge of their alpha: the opening is that circle. The brass is lit from the upper left like the original's, so a colour threshold would follow the light.
# ARC-UI-5881: the same for the bottom strip's ring, whose brass is as dark at the lower right as the original's (at 2560 x 1440 the innermost bright brass reads 0.38, 0.33 unit off); `test_hud_ring_build` tests on a synthetic ring that both edges of the part are circles about the opening's middle.
# ARC-UI-5992: the same for the menu strip's ring; the original's brass stands 0.53 unit right and 0.90 down of its dome, so its opening is the alpha's circle (`test_menu_ring_build`).
POCKET_RINGS = frozenset({"hardware.hud_top_ring", "hardware.hud_ring", "hardware.menu_ring"})
# ARC-UI-5869: the round bar buttons' faces are laid on their rings by a layer of the panel's own, between pixels: their corner is not snapped (`SteamwovenKitComposer.RingedFace`).
SEATED_PLATES = frozenset({"plate.lilgrnbut", "plate.skills_button", "plate.spells_button", "plate.combat_button", "plate.schematics_button"})
# The menu strips' Back and Next (whole faces) are laid with the middle of their cut on their ring's opening (`SteamwovenKitSeat`), and the capture's rectangle holds that move: ring and dome are one point at every size, so their rows have no pixel-grid
# exception (ARC-UI-5966).
RINGED_PLATES = {323: "plate.backbut", 321: "plate.nextbut"}
# ARC-UI-5018, ARC-UI-5888: screens named as not drawing a ring of `RINGS` over buttons of its group: {(window, art): reason}. The new character screen's cycle buttons (757, 758) stand in `hardware.bar_ring`, not in the bars' `hardware.cycle_ring`.
_NEWCHAR_NO_RING = "the screen's six arrows stand in hardware.bar_ring (SteamwovenMenuParts.Sockets; TerrainViewerKitMenuPartsSmoke checks where it is drawn), so hardware.cycle_ring is not drawn"
NO_RING_SCREENS = {("new-character", 757): _NEWCHAR_NO_RING, ("new-character", 758): _NEWCHAR_NO_RING}
# ARC-UI-5888: the middles of those six sockets from their arts' corners in original units, top to bottom, the numbers of `SteamwovenMenuParts.Sockets` (a unit test compares them). The dome stands in the ring the original's
# background paints, and the original's own frame draws its dome up to 1.7 units off it, so on this screen the socket is the ring's middle and not the art's circle.
# The dome is laid on the body as drawn, whose edges are whole device pixels, so it goes with its ring up to half a pixel from the unrounded place (the rule of `SEATED_PLATES`).
RING_SOCKETS = {("new-character", 757): ((10.42, 10.20), (10.42, 10.20), (10.42, 11.21)), ("new-character", 758): ((11.44, 10.22), (11.44, 10.22), (11.44, 10.22))}
# The size in original units of each of those buttons' arts (470-473 and 137 are socketed parts' arts; the menu strips' round buttons are 61 x 61: 146.4 px at 2.4 px a unit).
BUTTON_UNITS = {470: 39, 471: 39, 472: 39, 473: 39, 137: 23, 321: 61, 323: 61, 34: 39, 35: 39, 36: 39, 757: 23, 758: 23}
# The dome of the menu strips' two round buttons (ARC-UI-5203): {art: (the dome's centre minus the art's middle, original units)}. The kit plates `plate.backbut` and `plate.nextbut` are cut on the ORIGINAL's face circle (centre 28.50, 28.05 in the
# 61 x 61 art, `big_button_kit.BUTTONS`), so both stand -2.00, -2.45 from the middle; the same numbers as `SteamwovenKitTable.MenuBackDisc` and `MenuNextDisc` (a unit test compares them). Before #5203 the buttons were the pack's frames, whose dome stood
# at -1.98, -2.49 (Back) and -2.24, -2.86 (Next) (#4391). The follower barter's cycle buttons (757, 758, ARC-UI-4716) are round parts, not socketed plates: their dome is `ring_kit.ORIGINAL_DOME` less the middle of the 23 x 23 art. The art is drawn at its
# unsnapped place. A ring over such a button is measured against that dome, not the art's rectangle; where a socketed kit plate is drawn there, its own dome is measured instead.
BUTTON_DOMES = {323: (-2.00, -2.45), 321: (-2.00, -2.45), 757: (-0.08, -0.33), 758: (-0.08, -0.33)}
# Rings of the lens windows: the lens is in the window's surface, not in the capture, so they are counted and not measured.
LENS_RINGS = ("hardware.lens_ring", "hardware.lens_ring_filled")
GRID_PX = 0.5          # the layer is whole device pixels: the opening can stand up to half a pixel from the exact centre on each axis
GRID_SLACK_PX = 0.1    # what the opening's own reading adds (its edge pixels have alpha ramps and the brass edge is fitted on each step's own raster: on the real masters the worst reading was 0.56)
OPAQUE = 128           # alpha below this is transparent when the pocket is found
DARK_LUMA, LIT_LUMA = 45, 100   # a plate's dome: dark (mean of R, G, B below the first) or a lit rim (above the second)
DOME_BRASS_R, DOME_BRASS_RB = 110, 50   # the brass crescent beyond the dome's rim
# Plates whose dome is judged by its visible edge. Until ARC-UI-5869 also the top strip's round button, which had a lit rim at the upper left and a dark rim and brass crescent at the lower right inside its alpha, so its visible dome stands 0.60 unit left and 0.20 up of the alpha circle (#4390). The bottom strip's olive plates (luma 55 to 65) are not such plates, nor is the top strip's since its dome has no rim of its own: their alpha circle is the dome.
# The character sheet's three tab plates (arts 34 to 36, ARC-UI-4853): domes the kit stands on the socket of art 22's ring, which is half a unit right of the tab art's middle (`sheet_tab_kit.socket_offset`). The rows measure them against that socket, and
# the dome the eye sees (`visible_dome` of the idle face; the hover and pressed layers only add a glow, as in the ring rows) is the one that is placed.
TAB_PLATES = frozenset({"plate.char_common_skills", "plate.char_tech_skills", "plate.char_spells_skills"})
TAB_SOCKET_SHIFT = (0.5, 0.0)   # units: the socket's centre minus the middle of the tab's art; a test holds it equal to `sheet_tab_kit.socket_offset()`
# ARC-UI-5880: a tab's dome and ring are draws of one canvas item, so the engine, which snaps an item's corner and not its draws, moves them together: the dome stands where the view lays it (`SheetTabPlace`), between the pixels. Read in the render with
# `tab_render_check.py --kit`; until then this check rounded the dome's corner and read up to 0.30 unit that no frame shows.
DARK_DISC_PLATES = TAB_PLATES
BRASS_R, BRASS_RB = 80, 35   # the brass of a ring: red at least this, and red minus blue at least that (the edge fit of #4390 gives the same centre from 80/35 to 140/60 on the top ring)


class CentringError(ValueError):
    pass


@dataclass(frozen=True)
class Rect:
    x: float
    y: float
    w: float
    h: float

    @property
    def middle(self) -> tuple[float, float]:
        return self.x + self.w / 2, self.y + self.h / 2


@dataclass(frozen=True)
class Row:
    window: str
    part: str
    state: str
    size: str                                 # `2560x1440`
    offset: tuple[float, float] | None        # None: not measured (`note` says why)
    placement: tuple[float, float] | None
    note: str = ""
    count: int = 1                            # instances of the part in the window; the numbers are the worst one's
    pixels: tuple[float, float] | None = None # the placement in device px, for a face that stands on its ring (`SEATED_PLATES`)

    @property
    def distance(self) -> float:
        return math.inf if self.offset is None else math.hypot(*self.offset)

    @property
    def grid(self) -> bool:
        """A seated face goes with its ring, which is whole px: half a device pixel off the original's place on each axis is the pixel grid (the ring rows judge the face against the ring). The face itself has to stand in its canvas within `LIMIT`."""
        return self.pixels is not None and self.distance > LIMIT and math.dist(self.offset, self.placement) <= LIMIT and all(abs(v) <= GRID_PX + GRID_SLACK_PX for v in self.pixels)

    @property
    def passed(self) -> bool:
        return self.distance <= LIMIT or self.grid


@dataclass(frozen=True)
class RingRow:
    window: str
    part: str
    art: int                                  # the button's original art; 0 when none stood there
    size: str
    offset: tuple[float, float] | None        # opening centre - the drawn dome's centre (button centre when no plate), original units
    pixels: tuple[float, float] | None        # the same in device px
    socket: tuple[float, float] | None        # opening centre - the art's socket, original units
    note: str = ""
    count: int = 1
    state: str = ""                           # the plate state whose dome the offset is measured to ("" : the button's rectangle, no plate to measure)
    named: bool = False                       # the screen is named as not drawing this ring (`NO_RING_SCREENS`); `note` holds the reason
    laid: tuple[float, float] | None = None   # a button of `RINGED_PLATES`: opening centre - the middle of the face's cut as laid, original units; within `LIMIT`, without the grid exception
    constant: bool = False                    # the same offset in units at every size (`mark_constant`): not the pixel grid's

    @property
    def distance(self) -> float:
        return math.inf if self.offset is None else math.hypot(*self.offset)

    @property
    def grid(self) -> bool:
        """Over the limit but inside half a device pixel on each axis: the pixel grid's residual (the recorded exception)."""
        return not self.constant and self.pixels is not None and self.distance > LIMIT and max(abs(self.pixels[0]), abs(self.pixels[1])) <= GRID_PX + GRID_SLACK_PX

    @property
    def passed(self) -> bool:
        return self.named or (self.offset is not None and (self.distance <= LIMIT or self.grid) and (self.laid is None or math.hypot(*self.laid) <= LIMIT))

    @property
    def result(self) -> str:
        return "named" if self.named else "FAIL" if not self.passed else "grid" if self.grid else "pass"


def light_plates() -> list[socket_check.Socketed]:
    """ARC-UI-4263: the top strip's five light buttons and their lit faces: square plates, whose centre is the middle of the art's frame; `_hover` and `_pressed` are layers over them."""
    units = (float(button_kit.UNITS), float(button_kit.UNITS))
    return [socket_check.Socketed(name, units, None, True, art) for b in button_kit.BUTTONS for name, art in ((f"plate.{b.name}", b.art), (f"state.{b.on_name}", b.on_art))]


def measured_parts() -> dict[str, socket_check.Socketed]:
    return {part.name: part for part in [*socket_check.socketed(), *light_plates()]}


def expected_parts(window: str) -> tuple[str, ...]:
    """ARC-UI-4263: the parts a window is captured for. They are named because a part drawn neither over the kit nor without it (a light that did not light, a button that did not appear) leaves no trace in the capture."""
    if window == "barter-follower":
        return tuple(CYCLE_SIDES.values())
    if window == "sheet-skills":
        return tuple(f"glyph.{part.removeprefix('plate.')}" for part in sorted(TAB_PLATES))
    mode, _, face = window.removeprefix("bar-").partition("-")
    if not window.startswith("bar-") or mode not in ("idle", "lit"):
        return ()
    shown = [b for b in button_kit.BUTTONS if b.name != ("wmap_but" if face == "town" else "tmap_but")]
    lit = mode == "lit"
    return (*(f"state.{b.on_name}" if lit else f"plate.{b.name}" for b in shown), *(f"glyph.{b.name}{'_lit' if lit else ''}" for b in shown),
            *(f"glyph.{name}" for name in ("combat_button", "schematics_button", "skills_button", "spells_button")))


def _rect(element: dict) -> Rect:
    rect = Rect(float(element["x"]), float(element["y"]), float(element["w"]), float(element["h"]))
    if rect.w <= 0 or rect.h <= 0:
        raise CentringError(f"an empty rectangle of {element.get('label')!r}")
    return rect


def reference(art: int, kit: Rect, originals: list[dict]) -> Rect | None:
    """The original art's rectangle the kit's part stands for: the nearest draw of that art (any frame) whose middle lies within half the art of the part's."""
    label = re.compile(rf"art {art}( #\d+)?")
    best, distance = None, math.inf
    for element in originals:
        if not label.fullmatch(element["label"]):
            continue
        rect = _rect(element)
        away = math.dist(rect.middle, kit.middle)
        if away <= max(rect.w, rect.h) / 2 and away < distance:
            best, distance = rect, away
    return best


@lru_cache(maxsize=None)
def _expected(circle: school_kit.Circle | None, size: tuple[int, int]) -> tuple[float, float]:
    """The socket's centre as fractions of the face."""
    x, y = socket_check.expected_centre(circle, size)
    return x / size[0], y / size[1]


def socket_shift(part: socket_check.Socketed, shift: tuple[float, float]) -> tuple[float, float]:
    """The capture's shift plus the socket's own stand off the art's middle (the tab plates', the top strip's ball's)."""
    if part.name in TAB_PLATES:
        return shift[0] + TAB_SOCKET_SHIFT[0], shift[1] + TAB_SOCKET_SHIFT[1]
    return shift[0] + part.seat[0], shift[1] + part.seat[1]


def ring_socket_shift(window: str, part: socket_check.Socketed, original: Rect, arts: list[dict]) -> tuple[float, float] | None:
    """How far the ring's middle stands from the art's own circle for a button of `RING_SOCKETS` (units); None for any other button, or when the capture does not hold the whole column."""
    sockets = RING_SOCKETS.get((window, part.art))
    if sockets is None:
        return None
    tops = sorted({_rect(e).y for e in arts if re.fullmatch(rf"art {part.art}( #\d+)?", e["label"])})
    if len(tops) != len(sockets) or original.y not in tops:
        return None
    x, y = sockets[tops.index(original.y)]
    ex, ey = _expected(part.circle, (100, 100))
    return x - ex * part.units[0], y - ey * part.units[1]


def measure(part: socket_check.Socketed, image: pngio.Image, kit: Rect, original: Rect, shift: tuple[float, float], dome: tuple[float, float] | None = None) -> tuple[tuple[float, float], tuple[float, float]] | None:
    """(offset, placement) in original units, None for an empty face. `dome` (px of the face) replaces the alpha's centre as the drawn centre (the dark disc rule)."""
    found = dome or socket_check.centroid(image.data[3::4], image.w)
    if found is None:
        return None
    shift = socket_shift(part, shift)
    ex, ey = _expected(part.circle, (image.w, image.h))
    units = CORNER_REFERENCE[part.art][1] if part.art in CORNER_REFERENCE else part.units
    ppu = original.w / units[0], original.h / units[1]
    socket = original.x + (ex * part.units[0] + shift[0]) * ppu[0], original.y + (ey * part.units[1] + shift[1]) * ppu[1]
    drawn = kit.x + found[0] / image.w * kit.w, kit.y + found[1] / image.h * kit.h
    centred = kit.x + ex * kit.w, kit.y + ey * kit.h
    return (((drawn[0] - socket[0]) / ppu[0], (drawn[1] - socket[1]) / ppu[1]),
            ((centred[0] - socket[0]) / ppu[0], (centred[1] - socket[1]) / ppu[1]))


def opening(image: pngio.Image, strict: bool = False, relative: bool = False, band: bool = False, pocket_only: bool = False) -> tuple[float, float] | None:
    """The centre of the ring's opening as fractions of the image: the centroid of the transparent pixels the border cannot reach (the enclosed pocket). None when there is no such pocket. `strict` (the rings over a dark-disc plate, #4390): None also when the brass edge cannot be read, instead of the pocket's centre. `band` (`BAND_RINGS`): the middle of the brass band's two edges, None when they cannot be read."""
    w, h = image.w, image.h
    alpha = image.data[3::4]
    reached = bytearray(w * h)
    stack = [i for x in range(w) for i in (x, (h - 1) * w + x)] + [i for y in range(h) for i in (y * w, y * w + w - 1)]
    while stack:
        i = stack.pop()
        if reached[i] or alpha[i] >= OPAQUE:
            continue
        reached[i] = 1
        x, y = i % w, i // w
        if x > 0: stack.append(i - 1)
        if x < w - 1: stack.append(i + 1)
        if y > 0: stack.append(i - w)
        if y < h - 1: stack.append(i + w)
    pocket = {i for i in range(w * h) if alpha[i] < OPAQUE and not reached[i]}
    if not pocket:
        return None
    edge = [(i % w + 0.5, i // w + 0.5) for i in pocket if any(j not in pocket for j in (i - 1, i + 1, i - w, i + w) if 0 <= j < w * h)]
    fit = circle_fit(edge)
    seed = (fit[0], fit[1]) if fit else (sum(i % w for i in pocket) / len(pocket) + 0.5, sum(i // w for i in pocket) / len(pocket) + 0.5)
    # What the eye reads as the opening is the inner edge of the brass: the dark shadow inside it merges with the dome, and a ring's shadow can be lopsided (the top strip's is 2.4 px thick at the top and 1.2 at the bottom
    # at 108 px: the pocket's centre stands 0.4 unit below the brass's, #4390). Where the brass edge can be read the circle fitted to it is the opening; otherwise the pocket's.
    if pocket_only:
        return (seed[0] / w, seed[1] / h) if fit else None
    if band:
        brass = band_middle(image, seed, fit[2]) if fit else None
    else:
        brass = relative_inner_fit(image, seed) if relative else brass_inner_fit(image, seed)
    if (strict or relative or band) and not brass:
        return None
    centre = brass[:2] if brass else seed
    return centre[0] / w, centre[1] / h


def brass_inner_fit(image: pngio.Image, seed: tuple[float, float]) -> tuple[float, float, float] | None:
    """The circle (x, y, r) fitted to the innermost brass pixel on 240 rays from `seed` (brass: opaque, R >= BRASS_R and R - B >= BRASS_RB); None when fewer than 180 rays meet brass."""
    w, h, data = image.w, image.h, image.data
    points = []
    for k in range(240):
        angle = k * math.tau / 240
        cos, sin = math.cos(angle), math.sin(angle)
        step = 0.0
        while step < max(w, h) / 2:
            x, y = seed[0] + step * cos, seed[1] + step * sin
            if 0 <= x < w and 0 <= y < h:
                r, g, b, a = data[(int(y) * w + int(x)) * 4:(int(y) * w + int(x)) * 4 + 4]
                if a >= OPAQUE and r >= BRASS_R and r - b >= BRASS_RB:
                    points.append((x, y))
                    break
            step += 0.1
    fit = circle_fit(points) if len(points) >= 180 else None
    return fit


def relative_inner_fit(image: pngio.Image, seed: tuple[float, float], reach: float = 16.0) -> tuple[float, float, float] | None:
    """ARC-UI-4488: the circle (x, y, r) fitted to the inner edge of the brass of a ring whose lighting is uneven. On 240 rays from `seed` it walks out to the first opaque pixel (the ring's inner edge, over its own dark shadow), takes the brightest luma within
    `reach` px beyond it as that ray's brass and puts the edge where the luma first reaches half of it (the dark shadow inside has about a tenth); None when fewer than 180 rays have a band."""
    w, h, data = image.w, image.h, image.data

    def luma_at(x: float, y: float) -> float | None:
        if not (0 <= x < w and 0 <= y < h):
            return None
        r, g, b, a = data[(int(y) * w + int(x)) * 4:(int(y) * w + int(x)) * 4 + 4]
        return (299 * r + 587 * g + 114 * b) / 1000.0 if a >= OPAQUE else None

    points = []
    for k in range(240):
        angle = k * math.tau / 240
        cos, sin = math.cos(angle), math.sin(angle)
        step, start = 0.0, None
        while step < max(w, h) / 2:
            if luma_at(seed[0] + step * cos, seed[1] + step * sin) is not None:
                start = step
                break
            step += 0.1
        if start is None:
            continue
        profile = [(start + j * 0.1, luma_at(seed[0] + (start + j * 0.1) * cos, seed[1] + (start + j * 0.1) * sin)) for j in range(int(reach / 0.1))]
        known = [(t, v) for t, v in profile if v is not None]
        if len(known) < 20:
            continue
        peak = max(v for _, v in known)
        edge = next((t for t, v in known if v >= peak / 2), None)
        if edge is not None and peak >= 40:
            points.append((seed[0] + edge * cos, seed[1] + edge * sin))
    return circle_fit(points) if len(points) >= 180 else None


def band_middle(image: pngio.Image, seed: tuple[float, float], radius: float) -> tuple[float, float] | None:
    """ARC-UI-5539: the middle (x, y) of the centres of the two circles fitted to the inner and the outer edge of the brass band round a pocket of `radius` px. On 240 rays from `seed` the alpha-weighted luma is read from inside the pocket to the picture's
    edge, and the band is the run round its brightest sample that stays above `BAND_CUT` of it. None when a ray has no brass or its band has no end inside the picture (a ring off by that much is not measured, and fails)."""
    w, h, data = image.w, image.h, image.data
    luma = [data[i + 3] * (299 * data[i] + 587 * data[i + 1] + 114 * data[i + 2]) / 255000.0 for i in range(0, w * h * 4, 4)]

    def at(x: float, y: float) -> float:
        x, y = x - 0.5, y - 0.5
        x0, y0 = math.floor(x), math.floor(y)
        fx, fy = x - x0, y - y0
        return sum(k * luma[yy * w + xx] for xx, yy, k in ((x0, y0, (1 - fx) * (1 - fy)), (x0 + 1, y0, fx * (1 - fy)), (x0, y0 + 1, (1 - fx) * fy), (x0 + 1, y0 + 1, fx * fy)) if 0 <= xx < w and 0 <= yy < h)

    step = radius / 200.0
    radii = [0.85 * radius + step * i for i in range(int((min(w, h) / 2 - 0.85 * radius) / step) + 1)]
    inner, outer = [], []
    for k in range(240):
        cos, sin = math.cos(k * math.tau / 240), math.sin(k * math.tau / 240)
        values = [at(seed[0] + r * cos, seed[1] + r * sin) for r in radii]
        peak = max(values)
        cut = BAND_CUT * peak
        lo = hi = values.index(peak)
        while lo > 0 and values[lo] >= cut:
            lo -= 1
        while hi < len(values) - 1 and values[hi] >= cut:
            hi += 1
        if peak < BAND_MIN_PEAK or values[lo] >= cut or values[hi] >= cut:
            return None
        for points, r in ((inner, radii[lo]), (outer, radii[hi])):
            points.append((seed[0] + r * cos, seed[1] + r * sin))
    a, b = circle_fit(inner), circle_fit(outer)
    return ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2) if a and b else None


def circle_fit(points: list[tuple[float, float]]) -> tuple[float, float, float] | None:
    """The least-squares circle (x, y, r) through the points (Kasa's algebraic fit); None for fewer than three or collinear points."""
    n = len(points)
    if n < 3:
        return None
    mx, my = sum(p[0] for p in points) / n, sum(p[1] for p in points) / n
    suu = suv = svv = suuu = svvv = suvv = svuu = 0.0
    for x, y in points:
        u, v = x - mx, y - my
        suu += u * u; suv += u * v; svv += v * v
        suuu += u ** 3; svvv += v ** 3; suvv += u * v * v; svuu += v * u * u
    det = suu * svv - suv * suv
    if abs(det) < 1e-9:
        return None
    a, b = (suuu + suvv) / 2, (svvv + svuu) / 2
    uc, vc = (a * svv - b * suv) / det, (b * suu - a * suv) / det
    return mx + uc, my + vc, math.sqrt(uc * uc + vc * vc + (suu + svv) / n)


def visible_dome(image: pngio.Image) -> tuple[float, float, float] | None:
    """The circle (x, y, r) fitted to the edge of the dome of a plate face as the eye reads it (#4390): from the face's middle outwards on 360 rays, the outermost pixel that is dark (mean of R, G, B below DARK_LUMA) or a lit rim
    (above LIT_LUMA and not brass), stopping at the first brass pixel (the crescent) or transparent one. The plate's alpha circle is concentric with the dome's rim, but the rim is lit at the upper left and dark at the lower
    right with a brass crescent beyond it, so the dome looks pushed up and left of the alpha circle; this circle is what the ring has to be concentric with. Stable to 0.1 unit over thresholds 35 to 60 / 80 to 120 / brass 95 to 130."""
    w, h, data = image.w, image.h, image.data
    points = []
    for k in range(360):
        angle = k * math.tau / 360
        cos, sin = math.cos(angle), math.sin(angle)
        step, last = 0.0, 0.0
        while step < w / 2:
            x, y = w / 2 + step * cos, h / 2 + step * sin
            if not (0 <= x < w and 0 <= y < h):
                break
            r, g, b, a = data[(int(y) * w + int(x)) * 4:(int(y) * w + int(x)) * 4 + 4]
            if a < OPAQUE or (r >= DOME_BRASS_R and r - b >= DOME_BRASS_RB):
                break
            luma = (r + g + b) / 3
            if luma < DARK_LUMA or (luma > LIT_LUMA and r - b < 45):
                last = step
            step += 0.05
        points.append((w / 2 + last * cos, h / 2 + last * sin))
    return circle_fit(points)


def face_circle(image: pngio.Image) -> tuple[float, float, float] | None:
    """The circle fitted to the edge of a face's alpha (the dome of a plate), in the image's px: (x, y, r)."""
    w, h = image.w, image.h
    alpha = image.data[3::4]
    solid = lambda x, y: 0 <= x < w and 0 <= y < h and alpha[y * w + x] >= OPAQUE
    edge = [(x + 0.5, y + 0.5) for y in range(h) for x in range(w) if solid(x, y) and not all(solid(x + dx, y + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    return circle_fit(edge)


def dome_centres(capture: dict, kit_root: Path, plate: socket_check.Socketed, art: int, button: Rect, ppu: tuple[float, float]) -> list[tuple[str, tuple[float, float]]]:
    """(state, centre in viewport px) of the dome of the plate drawn over `button`, one per state the baked plate holds: the circle fitted to its face's alpha edge, placed in the kit's draw rectangle whose top left the engine
    snaps to whole device pixels (halves up; a sharp edge in the render, #4390; not for `SEATED_PLATES`, nor for `TAB_PLATES`, which one view draws with their rings) plus the capture's shift. Empty when the plate is not in the capture or its faces cannot be read."""
    element = next((e for e in capture["kit"] if e["label"] == plate.name and reference(art, _rect(e), capture["art"]) == button), None)
    if element is None:
        return []
    rect = _rect(element)
    shift = tuple(element.get("shift", (0, 0)))
    corner = (rect.x, rect.y) if plate.name in SEATED_PLATES | TAB_PLATES else (math.floor(rect.x + 0.5), math.floor(rect.y + 0.5))
    out = []
    dome = None
    for state, image in socket_check.faces(plate, kit_root / capture["step"]):
        if isinstance(image, str):
            continue
        if state == "idle":
            dome = _face_fit(capture["step"], plate.name, state, image)
        if dome is None:
            continue
        # The hover and pressed layers only add a glow around the same dome: their own circles stand within 0.07 px of the idle one, so every state uses the idle dome (a glow must not move it).
        out.append((state, (corner[0] + dome[0] / image.w * rect.w + shift[0] * ppu[0], corner[1] + dome[1] / image.h * rect.h + shift[1] * ppu[1])))
    return out


@lru_cache(maxsize=None)
def _face_fit_cached(key: tuple, w: int, h: int, data: bytes) -> tuple[float, float, float] | None:
    image = pngio.Image(w, h, bytearray(data))
    if key[1] in DARK_DISC_PLATES:
        return visible_dome(image)           # no fallback to the alpha circle: a dome that cannot be read is a failure (#4390)
    return face_circle(image)


def _face_fit(step: str, name: str, state: str, image: pngio.Image) -> tuple[float, float, float] | None:
    return _face_fit_cached((step, name, state), image.w, image.h, bytes(image.data))


def ringed_faces(capture: dict, kit_root: Path, plate: socket_check.Socketed, button: Rect) -> list[tuple[str, tuple[float, float]]]:
    """The middle of the cut of a `RINGED_PLATES` face as laid over `button`, in device px, for every state; empty when the plate is not drawn there or a face cannot be read."""
    element = next((e for e in capture["kit"] if e["label"].removesuffix("_pressed").removesuffix("_hover") == plate.name and reference(plate.art, _rect(e), capture["art"]) == button), None)
    if element is None:
        return []
    rect, out = _rect(element), []
    for state, image in socket_check.faces(plate, kit_root / capture["step"]):
        cut = None if isinstance(image, str) else _face_fit(capture["step"], plate.name, state, image)
        if cut is None:
            return []
        out.append((state, (rect.x + cut[0] / image.w * rect.w, rect.y + cut[1] / image.h * rect.h)))
    return out


def severity(row: RingRow) -> tuple[int, float]:
    """The row to keep as the worst: a failed one over any that passed, then the larger device-pixel offset (the exception is judged in px)."""
    return (0 if row.passed else 1, math.inf if row.pixels is None else max(abs(row.pixels[0]), abs(row.pixels[1])))


def ring_rows(capture: dict, kit_root: Path, parts: dict[str, socket_check.Socketed], openings: dict) -> list[RingRow]:
    """The worst instance of every (ring part, button art) of one window and size, and the lens rings counted."""
    window, size = capture["window"], f"{capture['size'][0]}x{capture['size'][1]}"
    worst: dict[tuple, RingRow] = {}
    count: dict[tuple, int] = {}
    used: set[Rect] = set()                   # the buttons a ring stands over
    for element in capture["kit"]:
        name = element["label"]
        if name not in RINGS:
            continue
        key0 = capture["step"], name
        if key0 not in openings:
            path = kit_root / capture["step"] / f"{name}.png"
            try:
                openings[key0] = opening(pngio.read(path), name in STRICT_RINGS, name in RELATIVE_RINGS, name in BAND_RINGS, name in POCKET_RINGS) if path.is_file() else f"{path.name} is not in {capture['step']}"
            except (OSError, pngio.PngError) as error:
                openings[key0] = f"{path.name} cannot be read: {error}"
            if openings[key0] is None:
                openings[key0] = f"{name} opening unreadable: " + ("no brass inner edge or no enclosed pocket" if name in STRICT_RINGS else "no enclosed pocket or no brass band with two edges" if name in BAND_RINGS else "no enclosed opening")
        found = openings[key0]
        rect = _rect(element)
        if isinstance(found, str):
            row = RingRow(window, name, 0, size, None, None, None, found)
        else:
            centre = rect.x + found[0] * rect.w, rect.y + found[1] * rect.h
            button, away = None, math.inf
            for art in RINGS[name]:
                original = reference(art, rect, capture["art"])
                if original is not None and math.dist(original.middle, centre) < away:
                    button, away, art_of = original, math.dist(original.middle, centre), art
            if button is None:
                row = RingRow(window, name, 0, size, None, None, None, "no button: none of the arts " + "/".join(map(str, RINGS[name])) + " is drawn at its place without the kit")
            else:
                ppu = button.w / BUTTON_UNITS[art_of], button.h / BUTTON_UNITS[art_of]
                used.add(button)
                px = centre[0] - button.middle[0], centre[1] - button.middle[1]
                state = ""
                socket = None
                plate = next((p for p in parts.values() if p.art == art_of and p.overlay), None)
                if plate is not None:
                    drawn = dome_centres(capture, kit_root, plate, art_of, button, ppu)
                    if not drawn and plate.name in DARK_DISC_PLATES | {"plate.lilgrnbut"}:
                        row = RingRow(window, name, art_of, size, None, None, None, f"dome unreadable: {plate.name} is not drawn over this button in the capture or its visible dome cannot be fitted")
                        key = name, row.art
                        count[key] = count.get(key, 0) + 1
                        if key not in worst or severity(row) > severity(worst[key]):
                            worst[key] = row
                        continue
                    if drawn:
                        # What the player sees (#4390): the ring's opening against the centre of the dome as drawn, in every state the plate has; the worst state is the row.
                        state, px = max(((name, (centre[0] - at[0], centre[1] - at[1])) for name, at in drawn), key=lambda item: max(abs(item[1][0]), abs(item[1][1])))
                laid = None
                ringed = next((p for p in parts.values() if p.name == RINGED_PLATES.get(art_of)), None)
                if ringed is not None and any(e["label"].startswith(ringed.name) for e in capture["kit"]):
                    drawn = ringed_faces(capture, kit_root, ringed, button)
                    if not drawn:
                        row = RingRow(window, name, art_of, size, None, None, None, f"dome unreadable: {ringed.name} is not drawn over this button in the capture or a face of it cannot be read")
                        key = name, row.art
                        count[key] = count.get(key, 0) + 1
                        if key not in worst or severity(row) > severity(worst[key]):
                            worst[key] = row
                        continue
                    state, px = max(((of, (centre[0] - at[0], centre[1] - at[1])) for of, at in drawn), key=lambda item: math.hypot(*item[1]))
                    laid = px[0] / ppu[0], px[1] / ppu[1]
                if not state and plate is None and art_of in BUTTON_DOMES:
                    # What the player sees (#4391): the dome of the pack's frame of this button, at the art's own (unsnapped) rectangle.
                    dome = button.middle[0] + BUTTON_DOMES[art_of][0] * ppu[0], button.middle[1] + BUTTON_DOMES[art_of][1] * ppu[1]
                    px = centre[0] - dome[0], centre[1] - dome[1]
                    state = "dome"
                if plate is not None:
                    ex, ey = _expected(plate.circle, (100, 100))
                    shift = socket_shift(plate, next((tuple(e.get("shift", (0, 0))) for e in capture["kit"] if e["label"] == plate.name and reference(art_of, _rect(e), capture["art"]) == button), (0.0, 0.0)))
                    target = button.x + (ex * plate.units[0] + shift[0]) * ppu[0], button.y + (ey * plate.units[1] + shift[1]) * ppu[1]
                    socket = (centre[0] - target[0]) / ppu[0], (centre[1] - target[1]) / ppu[1]
                row = RingRow(window, name, art_of, size, (px[0] / ppu[0], px[1] / ppu[1]), px, socket, state=state, laid=laid)
        key = name, row.art
        count[key] = count.get(key, 0) + 1
        if key not in worst or severity(row) > severity(worst[key]):
            worst[key] = row
    # The other way round: a button of a ring's strip drawn with no kit that no ring stands over (the layer is missing, or stands over another button).
    arts = {art: name for name, group in RINGS.items() for art in group}
    kit_labels = {e["label"] for e in capture["kit"]}
    for element in capture["art"]:
        label = re.fullmatch(r"art (\d+)( #\d+)?", element["label"])
        name = arts.get(int(label[1])) if label else None
        if name is None or _rect(element) in used:
            continue
        used.add(_rect(element))
        key = name, int(label[1]), "missing"
        if (window, int(label[1])) in NO_RING_SCREENS:
            worst[key] = RingRow(window, name, int(label[1]), size, None, None, None, "not drawn: " + NO_RING_SCREENS[window, int(label[1])], named=True)
            count[key] = count.get(key, 0) + 1
            continue
        worst[key] = (RingRow(window, name, int(label[1]), size, None, None, None, f"missing: art {label[1]} is drawn with no kit but no {name} stands over it" + ("" if name in kit_labels else f" ({name} is not drawn at all)")))
        count[key] = count.get(key, 0) + 1
    return [replace(r, count=count[key]) for key, r in worst.items()]


def lens_rings(capture: dict) -> int:
    return sum(1 for e in capture["kit"] if e["label"] in LENS_RINGS)


def load(path: Path) -> dict:
    try:
        capture = json.loads(path.read_text(encoding="utf-8"))
        if capture["schema"] != 1:
            raise CentringError(f"{path.name}: schema {capture['schema']}")
        _ = capture["window"], capture["step"], capture["size"][1], capture["kit"], capture["art"]
    except (OSError, ValueError, KeyError, IndexError, TypeError) as error:
        raise CentringError(f"{path.name}: {error!r}") from error
    return capture


def part_of(label: str, parts: dict[str, socket_check.Socketed]) -> socket_check.Socketed | None:
    """The socketed part a drawn kit id stands for. A part whose states are whole faces is drawn by the shown state's id (a selected button by `_pressed`); an overlay part's `_hover` and `_pressed` lie over its plate, which is read."""
    if label in parts:
        return parts[label]
    base, _, state = label.rpartition("_")
    part = parts.get(base) if state in socket_check.STATES else None
    return None if part is None or part.overlay else part


def rows_of(capture: dict, kit_root: Path, parts: dict[str, socket_check.Socketed], faces: dict) -> list[Row]:
    """The worst instance of every (part, state) of one window and size."""
    window, size = capture["window"], f"{capture['size'][0]}x{capture['size'][1]}"
    folder = kit_root / capture["step"]
    drawn: dict[tuple, tuple[socket_check.Socketed, dict]] = {}
    for element in capture["kit"]:
        part = part_of(element["label"], parts)
        if part is not None:
            rect = _rect(element)
            drawn[(part.name, round(rect.x, 1), round(rect.y, 1), round(rect.w, 1), round(rect.h, 1))] = part, element
    worst: dict[tuple[str, str], Row] = {}
    count: dict[tuple[str, str], int] = {}
    used: set[Rect] = set()                   # the originals a kit part stands for

    def keep(row: Row) -> None:
        key = row.part, row.state
        count[key] = count.get(key, 0) + 1
        # A failed row over any that passed: a seated face inside the pixel grid may stand farther off than one that fails.
        if key not in worst or (not row.passed, row.distance) > (not worst[key].passed, worst[key].distance):
            worst[key] = row

    for part, element in drawn.values():
        if (capture["step"], part.name) not in faces:
            faces[capture["step"], part.name] = socket_check.faces(part, folder)
        states = faces[capture["step"], part.name]
        if not states:
            keep(Row(window, part.name, "idle", size, None, None, f"no plate in {capture['step']}"))
            continue
        kit = _rect(element)
        art = CORNER_REFERENCE.get(part.art, (part.art,))[0]
        original = reference(art, kit, capture["art"])
        if original is not None:
            used.add(original)
        dome = None
        if part.name in TAB_PLATES:
            # The dark disc rule (ARC-UI-4853): the dome the eye sees, of the idle face, in every state (a glow layer moves none).
            idle = next((image for state, image in states if state == "idle" and not isinstance(image, str)), None)
            fit = _face_fit(capture["step"], part.name, "idle", idle) if idle is not None else None
            dome = fit and (fit[0], fit[1])
        shift = tuple(element.get("shift", (0, 0)))
        if original is not None and (window, part.art) in RING_SOCKETS:
            shift = ring_socket_shift(window, part, original, capture["art"])
        for state, image in states:
            if isinstance(image, str):
                keep(Row(window, part.name, state, size, None, None, image))
            elif shift is None:
                keep(Row(window, part.name, state, size, None, None, f"no socket: the capture does not hold the {len(RING_SOCKETS[window, part.art])} arts {part.art} of the column"))
            elif original is None:
                keep(Row(window, part.name, state, size, None, None, f"no reference: art {art} is not drawn at its place without the kit"))
            elif part.name in TAB_PLATES and dome is None:
                keep(Row(window, part.name, state, size, None, None, "dome unreadable: the idle face's visible dome cannot be fitted"))
            elif (found := measure(part, image, kit, original, shift, dome)) is None:
                keep(Row(window, part.name, state, size, None, None, "the face has no visible pixel"))
            else:
                seated = (found[1][0] * original.w / part.units[0], found[1][1] * original.h / part.units[1]) if part.name in SEATED_PLATES or (window, part.art) in RING_SOCKETS else None
                keep(Row(window, part.name, state, size, *found, pixels=seated))
    drawn_names = {part.name for part, _ in drawn.values()}
    for name in expected_parts(window):
        if name in parts and name not in drawn_names:
            keep(Row(window, name, "missing", size, None, None, "the window is captured for it, but the kit does not draw it there"))
    # The other way round: a socketed art drawn with no kit where no kit part stood for it over the kit would leave the part out of the table.
    by_art = {CORNER_REFERENCE.get(part.art, (part.art,))[0]: part for part in sorted(parts.values(), key=lambda p: p.art in CORNER_REFERENCE, reverse=True)}
    for element in capture["art"]:
        label = re.fullmatch(r"art (\d+)( #\d+)?", element["label"])
        part = by_art.get(int(label[1])) if label else None
        if part is None or part.art in UNWIRED or _rect(element) in used:
            continue
        used.add(_rect(element))
        keep(Row(window, part.name, "missing", size, None, None, f"art {label[1]} is drawn with no kit but no kit part stands for it over the kit"))
    return [Row(row.window, row.part, row.state, row.size, row.offset, row.placement, row.note, count[key], row.pixels) for key, row in worst.items()]


def missing_captures(read: list[str]) -> list[str]:
    return [f"{window} {size}" for window in WINDOWS for size in SIZES if f"{window} {size}" not in read]


def check(captures: Path, kit_root: Path) -> tuple[list[Row], list[str], list[str]]:
    """(rows of every capture, socketed parts that no capture draws, `window WxH` of every capture read)."""
    files = sorted(captures.glob("*.json"))
    if not files:
        raise CentringError(f"no capture in {captures}")
    parts = measured_parts()
    faces: dict = {}
    rows: list[Row] = []
    read: list[str] = []
    for path in files:
        capture = load(path)
        read.append(f"{capture['window']} {capture['size'][0]}x{capture['size'][1]}")
        rows += rows_of(capture, kit_root, parts, faces)
    return sorted(rows, key=lambda r: (r.window, r.part, r.size, r.state)), sorted(set(parts) - {row.part for row in rows if row.state != "missing"}), read


def check_rings(captures: Path, kit_root: Path, parts: dict[str, socket_check.Socketed] | None = None) -> tuple[list[RingRow], int]:
    """(the ring rows of every capture, lens rings drawn in them). `parts` replaces the socketed parts' table (the unit tests')."""
    parts = parts if parts is not None else {part.name: part for part in socket_check.socketed()}
    openings: dict = {}
    rows: list[RingRow] = []
    lens = 0
    for path in sorted(captures.glob("*.json")):
        capture = load(path)
        rows += ring_rows(capture, kit_root, parts, openings)
        lens += lens_rings(capture)
    return sorted(mark_constant(rows), key=lambda r: (r.window, r.part, r.art, r.size)), lens


def mark_constant(rows: list[RingRow]) -> list[RingRow]:
    """ARC-UI-5539: a ring that reads `grid` at every one of `SIZES` with the same offset in units (each within `LIMIT` of their mean) is off its button by itself: rounding to device pixels gives another offset at each scale. Its rows are marked `constant` and fail.
    One way only: a constant offset mixed with real rounding, or under `LIMIT` at one size, still reads `grid`."""
    groups: dict[tuple, list[RingRow]] = {}
    for row in rows:
        groups.setdefault((row.window, row.part, row.art), []).append(row)
    marked = {}
    for key, group in groups.items():
        if {r.size for r in group} < set(SIZES) or not all(r.grid for r in group):
            continue
        mean = tuple(sum(r.offset[axis] for r in group) / len(group) for axis in (0, 1))
        if all(math.dist(r.offset, mean) <= LIMIT for r in group):
            marked[key] = f"the same offset at every size (mean {mean[0]:+.3f}, {mean[1]:+.3f} units), not the pixel grid's"
    return [replace(r, constant=True, note=marked[r.window, r.part, r.art]) if (r.window, r.part, r.art) in marked else r for r in rows]


CYCLE_DARK = 90        # luma (Rec. 709): the dome's body is darker than this in every state (62 splits the body in the lit states), the brass round it is not
CYCLE_BRASS = 35       # red less blue (0 to 255): the dome's body is less brass than this, the band round it more, also on its dark side (30 to 40 agree within half a pixel on the real frames)
CYCLE_SEED = 7.0       # units from the dome's place in which the body starts (its lit arc and red arrow are no body, so no single point will do)
CYCLE_REACH = 15.5     # units: a body that reaches this far has run out of the ring
CYCLE_SIDES = {"left": "plate.mpcycleleftbutton", "right": "plate.mpcyclerightbutton"}


@dataclass(frozen=True)
class CycleRow:
    part: str
    state: str
    size: str
    offset: tuple[float, float] | None        # kit dome centre - original dome centre, original units
    pixels: tuple[float, float] | None        # the same in device px
    note: str = ""
    shift: tuple[int, int] | None = None      # the kit window's stand-off from the original's, px (x, y)

    @property
    def distance(self) -> float:
        return math.inf if self.offset is None else math.hypot(*self.offset)

    @property
    def passed(self) -> bool:
        return not self.note and self.pixels is not None and (self.distance <= LIMIT or max(abs(self.pixels[0]), abs(self.pixels[1])) <= GRID_PX + GRID_SLACK_PX)


def cycle_dome_centre(image: pngio.Image, side: str, dy: float) -> tuple[float, float] | None:
    """(x, y) px of the middle of the bounding box of the dome's body in a cycle frame whose window stands `dy` px lower: the pixels darker than `CYCLE_DARK` and less brass than `CYCLE_BRASS` within `CYCLE_SEED` units of the dome's place, and all such
    pixels 4-connected to them. The brass round the dome ends the body by its colour: its dark lower right is darker than `CYCLE_DARK`, and by brightness alone the body ran out through it to the search's edge, where every dome reads the same
    (ARC-DEV-5595). None when no such pixel is there, or when the body reaches `CYCLE_REACH` units from the place: it has run out of the ring and is no dome."""
    s = reflection_meter.geom(image.w, image.h)[0]
    gx, gy = reflection_meter.dome_home(image.w, image.h, side)
    gy += dy
    w, h, data = image.w, image.h, image.data
    reach, near = CYCLE_REACH * s, CYCLE_SEED * s

    def body(x: int, y: int) -> bool:
        i = (y * w + x) * 4
        return data[i] - data[i + 2] < CYCLE_BRASS and 0.2126 * data[i] + 0.7152 * data[i + 1] + 0.0722 * data[i + 2] < CYCLE_DARK

    if not (reach <= gx < w - reach and reach <= gy < h - reach):
        return None
    n = math.ceil(near)
    todo = [(x, y) for y in range(int(gy) - n, int(gy) + n + 1) for x in range(int(gx) - n, int(gx) + n + 1) if math.hypot(x + 0.5 - gx, y + 0.5 - gy) <= near and body(x, y)]
    seen = set(todo)
    while todo:
        x, y = todo.pop()
        if max(abs(x + 0.5 - gx), abs(y + 0.5 - gy)) >= reach - 1:
            return None
        for p in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if p not in seen and body(*p):
                seen.add(p)
                todo.append(p)
    if not seen:
        return None
    xs, ys = [p[0] for p in seen], [p[1] for p in seen]
    return (min(xs) + max(xs) + 1) / 2, (min(ys) + max(ys) + 1) / 2


def cycle_rows(folder: Path, prefix: str = "c", sizes: tuple[str, ...] = SIZES) -> list[CycleRow]:
    """One row per (arrow, state, size): where the kit's dome stands against the original's in the cycle frames of `folder`. Both arrows are in one window, so their window shifts must agree (within 1 px); a plate drawn off its place
    would move its own ring and show as a disagreement, which fails both arrows of that size."""
    rows = []
    for size in sizes:
        w, h = map(int, size.split("x"))
        s = reflection_meter.geom(w, h)[0]
        part_rows: dict[str, list[CycleRow]] = {}
        shifts: dict[str, tuple[int, int]] = {}
        for side, part in CYCLE_SIDES.items():
            try:
                frames = {tag: {state: reflection_meter.read_frame(reflection_meter.frame_path(folder, prefix, tag, size, side, state)) for state in reflection_meter.STATES} for tag in ("legacy", "kit")}
                place = reflection_meter.ring_place(frames["legacy"]["idle"], side)
                dx, dy = shifts[part] = reflection_meter.window_shift(frames["legacy"]["idle"], frames["kit"]["idle"], side, place)
            except reflection_meter.MeterError as error:
                part_rows[part] = [CycleRow(part, state, size, None, None, f"no frame or no match: {error}") for state in reflection_meter.STATES]
                continue
            part_rows[part] = []
            for state in reflection_meter.STATES:
                original, kit = cycle_dome_centre(frames["legacy"][state], side, place[1]), cycle_dome_centre(frames["kit"][state], side, place[1] + dy)
                if original is None or kit is None:
                    part_rows[part].append(CycleRow(part, state, size, None, None, "the dome cannot be read (no dark body, or it runs out of its ring)", (dx, dy)))
                else:
                    px = kit[0] - dx - original[0], kit[1] - dy - original[1]
                    part_rows[part].append(CycleRow(part, state, size, (px[0] / s, px[1] / s), px, shift=(dx, dy)))
        if len(shifts) == 2 and max(abs(a - b) for a, b in zip(*shifts.values())) > 1:
            note = f"the two arrows' window shifts disagree ({', '.join(f'{p[-10:-6]} {v}' for p, v in shifts.items())} px): one plate is off its ring"
            part_rows = {part: [CycleRow(r.part, r.state, r.size, r.offset, r.pixels, note, r.shift) for r in group] for part, group in part_rows.items()}
        for group in part_rows.values():
            rows += group
    return rows


def cycle_table(rows: list[CycleRow]) -> str:
    def pair(value: tuple[float, float] | None, digits: int) -> str:
        return "-" if value is None else f"{value[0]:+.{digits}f}, {value[1]:+.{digits}f}"

    failed = [r for r in rows if not r.passed]
    lines = ["", f"# Barter cycle arrows (limit {LIMIT} original units, or half a device pixel on each axis: the pixel grid)", "",
             f"{len(rows)} rows (arrow, state, size), {len(failed)} fail.", "",
             "| part | state | size | window shift x, y (px) | kit - original dome centre x, y (units) | in device px | result |", "|---|---|---|---|---|---|---|"]
    lines += [f"| {r.part} | {r.state} | {r.size} | {'-' if r.shift is None else f'{r.shift[0]}, {r.shift[1]}'} | {pair(r.offset, 3)} | {pair(r.pixels, 2)} | {'pass' if r.passed else 'FAIL'}{' - ' + r.note if r.note else ''} |" for r in rows]
    return "\n".join(lines) + "\n"


def ring_table(rings: list[RingRow], lens: int) -> str:
    def pair(value: tuple[float, float] | None, digits: int = 3) -> str:
        return "-" if value is None else f"{value[0]:+.{digits}f}, {value[1]:+.{digits}f}"

    failed = [r for r in rings if not r.passed]
    lines = ["", f"# Rings over buttons (limit {LIMIT} original units, or half a device pixel on each axis: the pixel grid)", "",
             f"{len(rings)} rows (window, ring part, button art, size), {len(failed)} fail, {sum(r.grid for r in rings)} inside the pixel grid only; lens rings drawn in the captures: {lens} (not measured: the lens is in the window's surface).", "",
             "| window | ring | button art | size | n | opening - drawn dome x, y (units) | in device px | worst state | offset from the art's socket x, y (units) | result |", "|---|---|---|---|---|---|---|---|---|---|"]
    lines += [f"| {r.window} | {r.part} | {r.art or '-'} | {r.size} | {r.count} | {pair(r.offset)} | {pair(r.pixels, 2)} | {r.state or 'rect'} | {pair(r.socket)} | {r.result}{' - ' + r.note if r.note else ''} |" for r in rings]
    return "\n".join(lines) + "\n"


def table(rows: list[Row], undrawn: list[str], read: list[str]) -> str:
    def pair(value: tuple[float, float] | None) -> str:
        return "-" if value is None else f"{value[0]:+.3f}, {value[1]:+.3f}"

    failed = [row for row in rows if not row.passed]
    lines = [f"# In-game centring of socketed kit parts (limit {LIMIT} original units)", "",
             f"{len(rows)} rows (window, part, state, size), {len(failed)} fail; {len({r.part for r in rows})} parts drawn, {len(undrawn)} socketed parts drawn in no capture.", "",
             f"Captures read ({len(read)}): " + "; ".join(read) + ".", "",
             "| window | part | state | size | n | offset x, y | placement x, y | result |", "|---|---|---|---|---|---|---|---|"]
    lines += [f"| {r.window} | {r.part} | {r.state} | {r.size} | {r.count} | {pair(r.offset)} | {pair(r.placement)} | {'FAIL' if not r.passed else 'grid' if r.grid else 'pass'}{' - ' + r.note if r.note else ''} |" for r in rows]
    lines += ["", "Socketed parts drawn in no capture: " + (", ".join(undrawn) or "none")]
    return "\n".join(lines) + "\n"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("captures", type=Path, help="the folder of ARC_STEAMWOVEN_CENTRING")
    parser.add_argument("--kit", type=Path, required=True, help="the folder ARC_STEAMWOVEN_KIT named in that run")
    parser.add_argument("--out", type=Path, help="write the whole table here")
    parser.add_argument("--cycle-frames", type=Path, help="the folder of the smoke's cycle frames (ARC_STEAMWOVEN_CYCLE_STATES=1, variants legacy and kit): also measure plate.mpcycle*")
    parser.add_argument("--symbols", type=Path, metavar="FRAMES", help="the original's frames (local/steamwoven-ui/census/frames): also measure the symbol layers glyph.* (needs the private venv of schematic.py)")
    parser.add_argument("--pressed", action="store_true", help="also measure the held buttons of CAPTURES/pressed in the rendered frame (needs the private venv of schematic.py)")
    parser.add_argument("--cycle-prefix", default="c", help="the cycle frames' file prefix")
    args = parser.parse_args(argv)
    try:
        rows, undrawn, read = check(args.captures, args.kit)
        rings, lens = check_rings(args.captures, args.kit)
        cycles = cycle_rows(args.cycle_frames, args.cycle_prefix) if args.cycle_frames else []
        symbols, symbol_text = [], ""
        if args.symbols:
            try:
                from tools.steamwoven_ui.checks import symbol_centre  # noqa: PLC0415  (numpy, scipy and Pillow only for this)
            except ImportError as error:
                raise CentringError(f"--symbols needs the private venv of schematic.py: {error}") from error
            if not args.symbols.is_dir():
                raise CentringError(f"no folder {args.symbols}")
            symbols = symbol_centre.rows([load(path) for path in sorted(args.captures.glob("*.json"))], args.kit, args.symbols)
            symbol_text = symbol_centre.table_text(symbols)
        pressed: list[RingRow] = []
        if args.pressed:
            try:
                from tools.steamwoven_ui.checks import pressed_centre  # noqa: PLC0415  (as above)
            except ImportError as error:
                raise CentringError(f"--pressed needs the private venv of schematic.py: {error}") from error
            pressed = pressed_centre.rows(args.captures, args.kit)
            symbol_text += pressed_centre.table_text(pressed)
        if args.out:
            args.out.write_text(table(rows, undrawn, read) + symbol_text + ring_table(rings, lens) + (cycle_table(cycles) if cycles else ""), encoding="utf-8")
    except (OSError, ValueError, KeyError, school_kit.SchoolError) as error:
        print(f"CENTRING CHECK: {error}")
        return 2
    failed = [row for row in [*rows, *symbols] if not row.passed]
    failed_rings = [row for row in [*rings, *pressed] if not row.passed]
    missing = missing_captures(read)
    if missing:
        print("missing captures: " + "; ".join(missing))
    for row in failed:
        where = row.note or f"{row.distance:.3f} units off ({row.offset[0]:+.3f}, {row.offset[1]:+.3f}), placement ({row.placement[0]:+.3f}, {row.placement[1]:+.3f})"
        print(f"{row.window} {row.part} ({row.state}) {row.size}: {where}")
    for row in failed_rings:
        where = row.note or f"{row.distance:.3f} units off ({row.offset[0]:+.3f}, {row.offset[1]:+.3f}), {row.pixels[0]:+.2f}, {row.pixels[1]:+.2f} px"
        print(f"{row.window} {row.part} (button art {row.art or '-'}{', ' + row.state if row in pressed else ''}) {row.size}: {where}")
    for row in (r for r in cycles if not r.passed):
        print(f"{row.part} ({row.state}) {row.size}: " + (row.note or f"{row.distance:.3f} units off ({row.offset[0]:+.3f}, {row.offset[1]:+.3f}), {row.pixels[0]:+.2f}, {row.pixels[1]:+.2f} px"))
    counted = f"{len(symbols)} symbol rows{'' if args.symbols else ' (symbols not measured: --symbols)'}, {len(pressed)} held button rows{'' if args.pressed else ' (held buttons not measured: --pressed)'}, {len(cycles)} cycle rows, {len(rings)} ring rows, {len(read)} captures, {len(rows)} rows, {len({r.part for r in rows})} parts drawn, {len(undrawn)} drawn nowhere"
    if not rows:
        print(f"CENTRING CHECK: no socketed kit part in any capture; {counted}")
        return 2
    failed += failed_rings + [r for r in cycles if not r.passed]
    verdict = f"FAIL: {len(failed)} row(s), {len(missing)} capture(s) missing" if failed or missing else "PASS"
    print(f"CENTRING CHECK {verdict}; {counted}")
    return 1 if failed or missing else 0


if __name__ == "__main__":
    raise SystemExit(main())
