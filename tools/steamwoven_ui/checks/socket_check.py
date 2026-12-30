"""ARC-DEV-4214: the centre and the alpha edge of every kit face that stands in a socket (TRD SWI-VER-8 and SWI-VER-9).

    python3 -B tools/steamwoven_ui/checks/socket_check.py [--masters DIR] [--only NAME,...] [--ground R,G,B] [--all]

`--masters` names any folder of `<part id>.png` files: the masters (default `local/steamwoven-ui/masters` of the main checkout) or one baked step (`local/steamwoven-ui/baked/<step>`). `kit_check.py` runs the same check;
`kit_install.py` prints its findings as warnings. Nothing is written and no picture is kept. Exit 0 = pass, 1 = a part failed, 2 = an input could not be used.

The socketed parts and their centres come from the tools and the viewer that place them; there is no table here:

* the arts of `AreaKitRoundParts` (read from the viewer's source, `school_kit.circles`): the centre is the art's circle, which the run time puts on the socket (`SocketShift` moves a socket dome by socket - circle centre, so a
  face centred on its circle is centred in its socket); a face `big_button_kit` cuts smaller than that circle (813, ARC-UI-5863) is judged at its own size;
* the plus and minus of the skills page and the arrows of the options (624, 625, 667, 668, `small_kit`'s `dome` family): the viewer's circle; their states are layers over the plate;
* the schematic window's list tabs and the dome of its assemble button (6, 357, `ring_button_kit`): the viewer's circle (`schem_rounds.py` made the tab's ring whole inside its art's frame);
* the loot window's take-all button (808, `BODIES`): its alpha holds a baked shadow, which pulls the alpha centre 1.4 units off the ring, so the face judged is the opaque ring and disc, against the original's ring
  (`big_button_kit.TAKE_ALL`; the viewer's circle is that ring's too, and only a reference). Its edge lies on its own shadow and is not judged;
* the arrow of the quantity pane (art 299, ARC-UI-5993): the middle of the ring the pane's picture has there (`PAINTED_SOCKETS`);
* the menu strips' NextBut and BackBut of `big_button_kit` (arts 321 and 323, ARC-UI-5203): the art's circle, as the rings;
* the rings of `ring_kit.RINGS` the viewer's table lacks (the plus and minus, standing on the sheet's sockets, #3321);
* the round buttons and the ball of `round_kit`: the middle of their frame, the centre that tool builds them round;
* the two lens rings of `hardware_kit` (ARC-UI-2928): the viewer lays each by the middle of its frame on the lens circle (`AreaKitLens.RingRect`), so the middle of the frame is the expected centre.

**Centre.** The alpha-weighted centre of each state's face against that of the expected alpha at the same size (the analytic round cut of the circle, so a disc the art's frame clips on one side is judged as clipped; for the
parts of `round_kit` the middle of the picture), in original units. A state of a `ring_kit` or `school_kit` part is a whole face; a state of a `round_kit` part is its overlay laid over the plate, as the run time draws it. Only the
alpha is read: a symbol drawn off the middle inside a rightly cut disc is not seen here, nor is an overlay moved inside its plate.

**Edge.** The partly transparent pixels (alpha `EDGE_LOW` to `SOLID` - 1) against the lightness range of the nearly opaque pixels within `REACH` px, and of the ground when one is given (`--ground`; the masters carry none, so
without it the interior alone is the reference). The excess outside that range, weighted by the alpha (what shows on screen), is averaged over the edge pixels of a `WINDOW`-px neighbourhood; the worst place above
`LIGHT_LIMIT` is a light fringe, above `DARK_LIMIT` a dark one. Lightness is the Rec. 601 luma, 0 to 255; a fringe of hue alone is not seen.

A part that lies on another master (`Socketed.under`, ARC-UI-5930: the round top ball on its ring) has that master as the ground, pixel by pixel. The pressed ball ends inside the ring's band, where the brass still rises to its
crest, so its last pixels are lighter than its own interior while they are the ring's own colour (at the top within 1.3 luma of it): no fringe shows. On the right and lower right the press lights the brass, as in the original, and
the interior beside the edge is as light. Only the ring's nearly opaque pixels count, and without the ring's master the
interior alone is the reference.
"""
from __future__ import annotations

import argparse
import math
import sys
from dataclasses import dataclass, replace
from functools import lru_cache
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.menus import big_button_kit  # noqa: E402
from tools.steamwoven_ui.controls import hardware_kit, ring_button_kit, ring_kit, round_kit, small_kit  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.sheet import school_kit  # noqa: E402

CENTRE_LIMIT = 0.05      # original units (the owner's accepted bound, HD playbook "How a look is approved")
EDGE_LOW = 16            # below this alpha nobody sees the pixel
SOLID = 224              # from this alpha a pixel is the part's interior (the rings' own dark outline is cut at 232 to 236)
OPAQUE = 250             # from this alpha a pixel is a body's own, not its edge over a baked shadow
REACH = 3                # px: how far the interior reference of an edge pixel is looked for
WINDOW = 3               # px: half the side of the neighbourhood an excess is averaged over (one odd pixel is no fringe)
LIGHT_LIMIT = 20.0       # luma: accepted parts reach 6.2 (2026-12-08, 555 masters)
DARK_LIMIT = 40.0        # luma: accepted parts reach 25.6 (the rings' dark outline where the art's frame cuts them)
STATES = ("idle", "hover", "pressed")


RINGS = ("hardware.lens_ring", "hardware.lens_ring_filled")
RING_MIDDLE = 167 / 378      # the middle of the lens ring (the dark line and the gold, radii 159 to 174 px) in shares of the part's width


def ring_face(image: pngio.Image) -> pngio.Image:
    """ARC-UI-4388: the lens ring parts hold the ring's black shadow under the brass (translucent, down and right of the band), which would pull the alpha centre off the ring and read as a dark fringe on the band's outer
    edge. The face to judge is the ring itself: the band's inner half (and, for the filled ring, the fill): everything beyond the band's middle is cut away, a clean cut through solid brass, so the outer edge, where the shadow lies, is not judged."""
    out = pngio.Image(image.w, image.h, bytearray(image.data))
    middle = RING_MIDDLE * image.w
    for y in range(image.h):
        for x in range(image.w):
            i = (y * image.w + x) * 4
            if math.hypot(x + 0.5 - image.w / 2.0, y + 0.5 - image.h / 2.0) > middle:
                out.data[i:i + 4] = b"\x00\x00\x00\x00"
    return out


def body_face(image: pngio.Image) -> pngio.Image:
    """The opaque part of a face, without the shadow that is baked in beside it (`BODIES`). The bound is `OPAQUE`, not `SOLID`: an edge pixel over the shadow holds more alpha than one over nothing, which would pull the middle down and right."""
    out = pngio.Image(image.w, image.h, bytearray(image.data))
    for i in range(0, len(out.data), 4):
        if out.data[i + 3] < OPAQUE:
            out.data[i:i + 4] = b"\x00\x00\x00\x00"
    return out


def circle_face(image: pngio.Image, circle: school_kit.Circle) -> pngio.Image:
    """What a face holds inside its circle: without the ring's foot, which lies outside it at one side only and would pull the centre there (`FOOTED`)."""
    out = pngio.Image(image.w, image.h, bytearray(image.data))
    for y in range(image.h):
        for x in range(image.w):
            i = (y * image.w + x) * 4 + 3
            out.data[i] = min(out.data[i], int(round(255 * school_kit.coverage(circle, (image.w, image.h), x + 0.5, y + 0.5))))
    return out


@dataclass(frozen=True)
class Socketed:
    name: str                              # `plate.<name>`
    units: tuple[float, float]             # the art's size in original units
    circle: school_kit.Circle | None       # None: the middle of the frame
    overlay: bool                          # True: `_hover` and `_pressed` are layers over the plate
    art: int = 0                           # the original art the part stands for
    seat: tuple[float, float] = (0.0, 0.0) # units: the socket's centre minus the middle of the art, for a face made about the middle of its own canvas (the viewer lays it on its ring)
    under: str = ""                        # the master the face lies on, middle on middle at the same px a unit: the ground of its edge


@dataclass(frozen=True)
class Finding:
    part: str
    state: str
    check: str        # `centre`, `light fringe`, `dark fringe` or `input`
    value: float
    detail: str

    def line(self) -> str:
        return f"{self.part} ({self.state}): {self.detail}"


@dataclass(frozen=True)
class Report:
    findings: list[Finding]
    parts: int        # socketed parts with at least one face looked at
    faces: int        # faces looked at (a part's states)
    absent: int       # socketed parts with no plate in the folder


# ARC-UI-5869: the original's dome and ring stand at 10.55, 10.37 units in the 23 unit art 137 (`top_round_build.CENTRE`; `SteamwovenKitComposer.TopRingDiscShiftX/Y`; a test holds the three equal).
BALL_SOCKET = (-0.95, -1.13)
# ARC-UI-5939: the same for the bottom strip's four round buttons, whose domes go with the original's rings (`SteamwovenKitComposer.RingDiscShiftX/Y`; a test holds them equal).
BAR_SOCKET = (0.68, 0.29)
BAR_BUTTONS = frozenset(("skills_button", "spells_button", "combat_button", "schematics_button"))
# ARC-UI-5993: the quantity pane's arrow is drawn at the art's own place, and the ring painted there has its middle at 11.55, 11.40 units of the 23 unit art, not at the art's middle: {art: the dome's circle}
# (`iron_panes.ROUNDS` less the button's place 168, 56; `pane_faces.SMALL_AT`, `SMALL_RADIUS`; a test holds them equal).
PAINTED_SOCKETS = {299: school_kit.Circle(23, 23, 11.55, 11.40, 10.9, 0.0)}
BODIES = {808: big_button_kit.TAKE_ALL}  # ARC-DEV-5668: the arts whose master holds a shadow of its own: {art: the circle of the body}
FOOTED = frozenset({563})                 # ARC-UI-6256: the arts whose face holds the ring's dark foot at one side (`weapon_ring.grounded`): the face judged is what lies in the ring's circle
BALL_RING = "hardware.hud_top_ring"      # the ring the ball lies on, middle on middle (`SteamwovenKitComposer.RingedFace`)


def socketed() -> list[Socketed]:
    """Every kit face with a known socket, from the sources of the module header. An art of the viewer's table that no tool names is an error, not a silent skip."""
    viewer = school_kit.circles()
    out: dict[str, Socketed] = {}
    named: set[int] = set()
    for art, name in [(t.art, t.name) for t in school_kit.TABS] + [(r.art, r.name) for r in ring_kit.RINGS]:
        circle = PAINTED_SOCKETS.get(art) or viewer.get(art) or next(r.circle for r in ring_kit.RINGS if r.art == art)
        out[name] = Socketed(f"plate.{name}", (circle.width, circle.height), circle, False, art)
        named.add(art)
    # ARC-UI-5203: the menu strips' NextBut 321 and BackBut 323 are round parts of the viewer's table, cut on the original's face circle (big_button_kit); their states are whole faces.
    for button in big_button_kit.BUTTONS:
        if button.art in viewer and button.art not in named and button.circle is not None:
            circle = BODIES.get(button.art) or viewer[button.art]      # the socket's centre is the viewer's; ARC-UI-5863: a face the tool cuts smaller (813) is judged at its own size, which the art's frame may no longer clip
            if button.circle.radius < circle.radius - 0.01:
                circle = replace(circle, radius=button.circle.radius)
            out[button.name] = Socketed(f"plate.{button.name}", (button.circle.width, button.circle.height), circle, False, button.art)
            named.add(button.art)
    for small in small_kit.SMALL:
        if small.art in viewer and small.family == "dome":
            out[small.name] = Socketed(f"plate.{small.name}", tuple(map(float, small.units)), viewer[small.art], True, small.art)
            named.add(small.art)
    for button in ring_button_kit.BUTTONS:
        if button.art in viewer:
            circle = viewer[button.art]
            out[button.name] = Socketed(f"plate.{button.name}", (circle.width, circle.height), circle, False, button.art)
            named.add(button.art)
    unnamed = sorted(set(viewer) - named)
    if unnamed:
        raise school_kit.SchoolError(f"AreaKitRoundParts has arts no kit tool names: {unnamed}")
    for button in (*round_kit.ALL_ROUND, round_kit.BALL):
        units = round_kit.BALL_UNITS if button == round_kit.BALL else round_kit.ROUND_UNITS
        ball = button == round_kit.BALL
        out[button.name] = Socketed(f"plate.{button.name}", (units, units), None, True, button.art, BALL_SOCKET if ball else BAR_SOCKET if button.name in BAR_BUTTONS else (0.0, 0.0), BALL_RING if ball else "")
    ring_units = hardware_kit.RING_WHOLE[0] / 3.6      # the viewer draws the ring's master at 3.6 px a unit (`AreaKitLens.RingSide`)
    for ident in ("hardware.lens_ring", "hardware.lens_ring_filled"):
        out[ident] = Socketed(ident, (ring_units, ring_units), None, False, 0)
    return list(out.values())


# --- the centre ------------------------------------------------------------------------------------------------------------------

def centroid(alpha: bytes | bytearray, width: int) -> tuple[float, float] | None:
    """The alpha-weighted centre in px (pixel middles at +0.5), None for an empty alpha."""
    total = sx = sy = 0
    for y in range(len(alpha) // width):
        row = alpha[y * width:(y + 1) * width]
        weight = sum(row)
        if weight:
            total += weight
            sy += weight * (y + 0.5)
            sx += sum(v * (x + 0.5) for x, v in enumerate(row))
    return (sx / total, sy / total) if total else None


@lru_cache(maxsize=None)
def expected_centre(circle: school_kit.Circle | None, size: tuple[int, int]) -> tuple[float, float]:
    """Where the alpha's centre belongs in a picture of `size`: that of the analytic round cut, or the middle."""
    if circle is None:
        return size[0] / 2.0, size[1] / 2.0
    mask = bytes(round(255 * school_kit.coverage(circle, size, x + 0.5, y + 0.5)) for y in range(size[1]) for x in range(size[0]))
    found = centroid(mask, size[0])
    if found is None:
        raise school_kit.SchoolError(f"the circle {circle} covers nothing of a {size[0]} x {size[1]} picture")
    return found


def centre_offset(part: Socketed, image: pngio.Image) -> tuple[float, float] | None:
    """(dx, dy) in original units from the socket's centre to the face's, None for an empty face."""
    found = centroid(image.data[3::4], image.w)
    if found is None:
        return None
    ex, ey = expected_centre(part.circle, (image.w, image.h))
    return (found[0] - ex) * part.units[0] / image.w, (found[1] - ey) * part.units[1] / image.h


# --- the edge --------------------------------------------------------------------------------------------------------------------

def luma(r: int, g: int, b: int) -> float:
    return (299 * r + 587 * g + 114 * b) / 1000.0


def worst_fringe(image: pngio.Image, ground: tuple[int, int, int] | None = None, under: pngio.Image | None = None) -> tuple[tuple[float, int, int], tuple[float, int, int]]:
    """((light excess, x, y), (dark excess, x, y)) of the worst neighbourhood of the alpha edge; an excess of 0 where there is none. `under` is the master the face lies on, middle on middle."""
    w, h, data = image.w, image.h, image.data
    alpha = data[3::4]
    light = [luma(*data[i:i + 3]) for i in range(0, len(data), 4)]
    base = None if ground is None else luma(*ground)
    excess: dict[tuple[int, int], float] = {}
    for i, a in enumerate(alpha):
        if not EDGE_LOW <= a < SOLID:
            continue
        x, y = i % w, i // w
        near = [light[j] for yy in range(max(0, y - REACH), min(h, y + REACH + 1)) for j in range(yy * w + max(0, x - REACH), yy * w + min(w, x + REACH + 1)) if alpha[j] >= SOLID]
        if not near:
            continue
        if base is not None:
            near.append(base)
        if under is not None:
            ux, uy = x + (under.w - w) // 2, y + (under.h - h) // 2
            if 0 <= ux < under.w and 0 <= uy < under.h and under.data[(uy * under.w + ux) * 4 + 3] >= SOLID:
                near.append(luma(*under.data[(uy * under.w + ux) * 4:(uy * under.w + ux) * 4 + 3]))
        value, low, high = light[i], min(near), max(near)
        excess[(x, y)] = (value - high if value > high else value - low if value < low else 0.0) * a / 255.0
    best_light, best_dark = (0.0, 0, 0), (0.0, 0, 0)
    for (x, y), own in excess.items():
        if not own:
            continue
        around = [excess[(xx, yy)] for yy in range(y - WINDOW, y + WINDOW + 1) for xx in range(x - WINDOW, x + WINDOW + 1) if (xx, yy) in excess]
        up = sum(v for v in around if v > 0) / len(around)
        down = -sum(v for v in around if v < 0) / len(around)
        if own > 0 and up > best_light[0]:
            best_light = (up, x, y)
        if own < 0 and down > best_dark[0]:
            best_dark = (down, x, y)
    return best_light, best_dark


# --- a part, a folder -------------------------------------------------------------------------------------------------------------

# ARC-UI-4944 (option A): the character sheet's tab plates are moved in their canvas so that the dome the eye sees (the dark disc, `centring_check.visible_dome`) stands on the socket, which the game lays on the canvas' middle; their alpha circle is
# then off the socket on purpose, so these are judged by the idle face's visible dome against the middle, in every state (the hover and pressed layers only add a glow, `centring_check`).
DOME_PLATES = frozenset({"plate.char_common_skills", "plate.char_tech_skills", "plate.char_spells_skills"})


def dome_offset(part: Socketed, idle: pngio.Image) -> tuple[float, float] | None:
    """(dx, dy) in original units from the canvas' middle to the visible dome of the idle face, None when it cannot be fitted."""
    from tools.steamwoven_ui.checks import centring_check  # noqa: PLC0415  (it imports this module)
    fit = centring_check.visible_dome(idle)
    return None if fit is None else ((fit[0] - idle.w / 2.0) * part.units[0] / idle.w, (fit[1] - idle.h / 2.0) * part.units[1] / idle.h)


def check_face(part: Socketed, state: str, image: pngio.Image, ground: tuple[int, int, int] | None = None, centre: tuple[float, float] | None = None,
               under: pngio.Image | None = None) -> list[Finding]:
    offset = centre if centre is not None else centre_offset(part, image)
    if offset is None:
        return [Finding(part.name, state, "input", 0.0, "the face has no visible pixel")]
    found = []
    distance = math.hypot(*offset)
    if distance > CENTRE_LIMIT:
        found.append(Finding(part.name, state, "centre", distance, f"centre {distance:.3f} units off the socket ({offset[0]:+.3f}, {offset[1]:+.3f}), limit {CENTRE_LIMIT}"))
    for kind, (value, x, y), limit in zip(("light fringe", "dark fringe"), worst_fringe(image, ground, under), (LIGHT_LIMIT, DARK_LIMIT)):
        if value > limit:
            found.append(Finding(part.name, state, kind, value, f"{kind} of {value:.1f} luma on the alpha edge at {x},{y} px, limit {limit:.0f}"))
    return found


def under_of(part: Socketed, folder: Path) -> pngio.Image | None:
    """The master `part` lies on, None when it lies on none or the folder does not hold it."""
    path = folder / f"{part.under}.png"
    if not part.under or not path.is_file():
        return None
    try:
        return pngio.read(path)
    except pngio.PngError as error:
        raise ValueError(f"{path.name} cannot be read: {error}") from error


def faces(part: Socketed, folder: Path) -> list[tuple[str, pngio.Image | str]]:
    """(state, the face as drawn, or why it cannot be read) of every state the folder holds; none without the plate."""
    plate_path = folder / f"{part.name}.png"
    if not plate_path.is_file():
        return []
    out: list[tuple[str, pngio.Image | str]] = []
    plate: pngio.Image | None = None
    for state in STATES:
        path = plate_path if state == "idle" else folder / f"{part.name}_{state}.png"
        if not path.is_file():
            continue
        try:
            image = pngio.read(path)
        except (OSError, pngio.PngError) as error:
            out.append((state, f"{path.name} cannot be read: {error}"))
            continue
        if part.name in RINGS:
            image = ring_face(image)
        if part.art in BODIES:
            image = body_face(image)
        if part.art in FOOTED:
            image = circle_face(image, part.circle)
        if state == "idle":
            plate = image
        elif part.overlay:
            if plate is None:
                continue  # the unreadable plate is already named
            if (image.w, image.h) != (plate.w, plate.h):
                out.append((state, f"{path.name} is {image.w} x {image.h}, its plate {plate.w} x {plate.h}"))
                continue
            composed = pngio.Image(plate.w, plate.h, bytearray(plate.data))
            ring_kit.over(composed, image)
            image = composed
        out.append((state, image))
    return out


def check_folder(folder: Path, ids: set[str] | None = None, ground: tuple[int, int, int] | None = None) -> Report:
    """Every socketed part of `ids` (all when None) that the folder holds."""
    findings: list[Finding] = []
    parts = seen = absent = 0
    for part in socketed():
        if ids is not None and part.name not in ids:
            continue
        states = faces(part, folder)
        if not states:
            absent += 1
            continue
        parts += 1
        under = under_of(part, folder)
        centre = None
        if part.name in DOME_PLATES:
            idle = next((image for state, image in states if state == "idle" and not isinstance(image, str)), None)
            centre = dome_offset(part, idle) if idle is not None else None
            if centre is None:
                findings.append(Finding(part.name, "idle", "input", 0.0, "the idle face's visible dome cannot be fitted"))
        for state, image in states:
            if isinstance(image, str):
                findings.append(Finding(part.name, state, "input", 0.0, image))
                continue
            seen += 1
            findings += check_face(part, state, image, ground, centre, under)
    return Report(findings, parts, seen, absent)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--masters", type=Path, help="a folder of <part id>.png: the masters (default) or one baked step")
    parser.add_argument("--only", help="part names without `plate.` (a `hardware.` id as it is), comma separated")
    parser.add_argument("--ground", help="R,G,B of the ground under the parts: a colour between the part's and this one is no fringe")
    parser.add_argument("--all", action="store_true", help="print the numbers of every face, not only the failing ones")
    args = parser.parse_args(argv)
    try:
        ground = None
        if args.ground:
            ground = tuple(int(v) for v in args.ground.split(","))
            if len(ground) != 3 or not all(0 <= v <= 255 for v in ground):
                raise ValueError("--ground takes R,G,B of 0 to 255")
        folder = args.masters
        if folder is None:
            from tools.steamwoven_ui.shared import fit  # noqa: PLC0415
            folder = fit.default_local_root() / "masters"
        if not folder.is_dir():
            raise ValueError(f"no folder {folder}")
        ids = None
        if args.only:
            ids = {name if name.startswith("hardware.") else f"plate.{name}" for name in args.only.split(",")}
            unknown = ids - {part.name for part in socketed()}
            if unknown:
                raise ValueError(f"no socketed part {sorted(unknown)}")
        if args.all:
            for part in socketed():
                under = under_of(part, folder)
                for state, image in faces(part, folder) if ids is None or part.name in ids else []:
                    if isinstance(image, str) or (offset := centre_offset(part, image)) is None:
                        continue
                    bright, dark = worst_fringe(image, ground, under)
                    print(f"{part.name} ({state}): centre {math.hypot(*offset):.3f} units, light {bright[0]:.1f}, dark {dark[0]:.1f}")
        report = check_folder(folder, ids, ground)
    except (OSError, ValueError, school_kit.SchoolError) as error:
        print(f"SOCKET CHECK: {error}")
        return 2
    for finding in report.findings:
        print(finding.line())
    counted = f"{report.parts} socketed parts, {report.faces} faces looked at ({report.absent} parts not in {folder})"
    if report.findings:
        print(f"SOCKET CHECK FAIL: {len(report.findings)} finding(s) on {len({f.part for f in report.findings})} part(s); {counted}")
        return 1
    if not report.parts:
        print(f"SOCKET CHECK: nothing to look at; {counted}")
        return 2
    print(f"SOCKET CHECK PASS: {counted}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
