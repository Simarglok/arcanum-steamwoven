"""ARC-DEV-4216: where the game draws each socketed kit part against the original art's socket (TRD SWI-VER-10).

    python3 -B tools/steamwoven_ui/centring_check.py CAPTURES --kit BAKED [--out TABLE.md]

`CAPTURES` is the folder the kit smoke wrote with `ARC_STEAMWOVEN_CENTRING` (one JSON file per window and size: the kit parts drawn over the kit, and the original arts drawn with no kit, rectangles in viewport pixels).
`BAKED` is the folder that run's `ARC_STEAMWOVEN_KIT` named (`x1`, `x1-2`, ...). Nothing in either is changed and no picture is written. Exit 0 = pass, 1 = a part failed, 2 = an input could not be used.

The socketed parts, their centres and the limit are `socket_check`'s (#4214); the shift of a socket dome is the run time's own (`AreaKitRoundParts.SocketShift`), carried in the capture. There is no table here.

For one drawn part and state:

* socket: the original art's rectangle R (the same art drawn with no kit, the nearest of them), at (expected centre of the art's circle + the dome's shift) units of the art;
* drawn: the alpha-weighted centre of the state's face of the baked step, placed in the kit's draw rectangle K (the states of a part share the rectangle: the viewer swaps the texture only);
* offset = drawn - socket, in original units (R's pixels per unit). `placement` is the same with a perfectly centred face: what the runtime's layout, shift, scaling and rounding add on their own. The rest is the face (#4214).

Rings over buttons (#4295): a hardware layer drawn over a round button is no socketed part, so it is measured on its own. For each ring layer of `RINGS` in the capture the opening (the enclosed transparent pocket of its baked master) is placed
in the layer's draw rectangle and compared with the centre of the button the original draws there (`RINGS` names its arts) and with that art's socket (`socket_check`'s, the circle centre plus the plate's shift); the offset is in original units and
in device px. A layer is whole device pixels, so a ring is failed when its offset is above `LIMIT` units AND above half a device pixel (plus `GRID_SLACK_PX`) on either axis (`GRID_PX`; the recorded exception of TRD SWI-VER-10, ARC-UI-4226): inside half a pixel the row
reads `grid`. Lens rings (`LENS_RINGS`) have no button; the table counts them. A ring with no button in reach is failed.

A part is failed when the offset's length is above `socket_check.CENTRE_LIMIT`. A drawn part with no original art to measure against is failed too (`no reference`), and so is a socketed art drawn with no kit
where no kit part stood over the kit (state `missing`; `UNWIRED` names the known ones), so nothing is left out. A run also fails when a window of `WINDOWS` is not captured at both `SIZES`.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import sys
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import pngio, school_kit, socket_check  # noqa: E402

LIMIT = socket_check.CENTRE_LIMIT

# The one part the original draws a different art for (TRD "Sheet buttons", owner 2026-11-26): on the sheet's two discs the original draws its 19 x 19 minus and plus (23, 24); the kit's 21 x 21 pair (770, 771)
# stands at the same corner, which puts its knob in the fixture's socket. For these the socket is the part's own circle measured from that art's corner. {the part's art: (the art drawn there, its size in units)}.
CORNER_REFERENCE = {770: (23, (19, 19)), 771: (24, (19, 19))}

# What a whole run holds: the windows the two smoke runs capture and the two sizes. A capture that is missing fails the run.
WINDOWS = ("play", "inventory", "loot", "barter", "sheet-skills", "sheet-tech", "sheet-spells", "sheet-schemes", "logbook", "schematics", "quantity-note", "dialog-box", "new-character")
SIZES = ("2560x1440", "1920x1080")

# Socketed arts the viewer is known to draw from the original although the kit holds a part, each with its issue.
UNWIRED = {34: "#4227", 35: "#4227", 36: "#4227"}


# Ring layers over buttons (#4295): {the kit part: the original arts of the buttons it is laid over}. The bottom strip's four round buttons (470-473), the top strip's round button (137), the menu strips' two (321, 323).
RINGS = {"hardware.hud_ring": (470, 471, 472, 473), "hardware.hud_top_ring": (137,), "hardware.menu_ring": (321, 323)}
# The size in original units of each of those buttons' arts (470-473 and 137 are socketed parts' arts; the menu strips' round buttons are 61 x 61: 146.4 px at 2.4 px a unit).
BUTTON_UNITS = {470: 39, 471: 39, 472: 39, 473: 39, 137: 23, 321: 61, 323: 61}
# Rings of the lens windows: the lens is in the window's surface, not in the capture, so they are counted and not measured.
LENS_RINGS = ("hardware.lens_ring", "hardware.lens_ring_filled")
GRID_PX = 0.5          # the layer is whole device pixels: the opening can stand up to half a pixel from the exact centre on each axis
GRID_SLACK_PX = 0.05   # what the opening's own reading adds (its edge pixels have alpha ramps; on the real masters the worst reading was 0.52)
OPAQUE = 128           # alpha below this is transparent when the pocket is found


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

    @property
    def distance(self) -> float:
        return math.inf if self.offset is None else math.hypot(*self.offset)

    @property
    def passed(self) -> bool:
        return self.distance <= LIMIT


@dataclass(frozen=True)
class RingRow:
    window: str
    part: str
    art: int                                  # the button's original art; 0 when none stood there
    size: str
    offset: tuple[float, float] | None        # opening centre - button centre, original units
    pixels: tuple[float, float] | None        # the same in device px
    socket: tuple[float, float] | None        # opening centre - the art's socket, original units
    note: str = ""
    count: int = 1

    @property
    def distance(self) -> float:
        return math.inf if self.offset is None else math.hypot(*self.offset)

    @property
    def grid(self) -> bool:
        """Over the limit but inside half a device pixel on each axis: the pixel grid's residual (the recorded exception)."""
        return self.pixels is not None and self.distance > LIMIT and max(abs(self.pixels[0]), abs(self.pixels[1])) <= GRID_PX + GRID_SLACK_PX

    @property
    def passed(self) -> bool:
        return self.offset is not None and (self.distance <= LIMIT or self.grid)

    @property
    def result(self) -> str:
        return "FAIL" if not self.passed else "grid" if self.grid else "pass"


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


def measure(part: socket_check.Socketed, image: pngio.Image, kit: Rect, original: Rect, shift: tuple[float, float]) -> tuple[tuple[float, float], tuple[float, float]] | None:
    """(offset, placement) in original units, None for an empty face."""
    found = socket_check.centroid(image.data[3::4], image.w)
    if found is None:
        return None
    ex, ey = _expected(part.circle, (image.w, image.h))
    units = CORNER_REFERENCE[part.art][1] if part.art in CORNER_REFERENCE else part.units
    ppu = original.w / units[0], original.h / units[1]
    socket = original.x + (ex * part.units[0] + shift[0]) * ppu[0], original.y + (ey * part.units[1] + shift[1]) * ppu[1]
    drawn = kit.x + found[0] / image.w * kit.w, kit.y + found[1] / image.h * kit.h
    centred = kit.x + ex * kit.w, kit.y + ey * kit.h
    return (((drawn[0] - socket[0]) / ppu[0], (drawn[1] - socket[1]) / ppu[1]),
            ((centred[0] - socket[0]) / ppu[0], (centred[1] - socket[1]) / ppu[1]))


def opening(image: pngio.Image) -> tuple[float, float] | None:
    """The centre of the ring's opening as fractions of the image: the centroid of the transparent pixels the border cannot reach (the enclosed pocket). None when there is no such pocket."""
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
    pocket = [i for i in range(w * h) if alpha[i] < OPAQUE and not reached[i]]
    if not pocket:
        return None
    return (sum(i % w for i in pocket) / len(pocket) + 0.5) / w, (sum(i // w for i in pocket) / len(pocket) + 0.5) / h


def severity(row: RingRow) -> tuple[int, float]:
    """The row to keep as the worst: a failed one over any that passed, then the larger device-pixel offset (the exception is judged in px)."""
    return (0 if row.passed else 1, math.inf if row.pixels is None else max(abs(row.pixels[0]), abs(row.pixels[1])))


def ring_rows(capture: dict, kit_root: Path, parts: dict[str, socket_check.Socketed], openings: dict) -> list[RingRow]:
    """The worst instance of every (ring part, button art) of one window and size, and the lens rings counted."""
    window, size = capture["window"], f"{capture['size'][0]}x{capture['size'][1]}"
    worst: dict[tuple[str, int], RingRow] = {}
    count: dict[tuple[str, int], int] = {}
    used: set[Rect] = set()                   # the buttons a ring stands over
    for element in capture["kit"]:
        name = element["label"]
        if name not in RINGS:
            continue
        key0 = capture["step"], name
        if key0 not in openings:
            path = kit_root / capture["step"] / f"{name}.png"
            try:
                openings[key0] = opening(pngio.read(path)) if path.is_file() else f"{path.name} is not in {capture['step']}"
            except (OSError, pngio.PngError) as error:
                openings[key0] = f"{path.name} cannot be read: {error}"
            if openings[key0] is None:
                openings[key0] = f"{name} has no enclosed opening"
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
                socket = None
                plate = next((p for p in parts.values() if p.art == art_of and p.overlay), None)
                if plate is not None:
                    ex, ey = _expected(plate.circle, (100, 100))
                    shift = next((tuple(e.get("shift", (0, 0))) for e in capture["kit"] if e["label"] == plate.name and reference(art_of, _rect(e), capture["art"]) == button), (0.0, 0.0))
                    target = button.x + (ex * plate.units[0] + shift[0]) * ppu[0], button.y + (ey * plate.units[1] + shift[1]) * ppu[1]
                    socket = (centre[0] - target[0]) / ppu[0], (centre[1] - target[1]) / ppu[1]
                row = RingRow(window, name, art_of, size, (px[0] / ppu[0], px[1] / ppu[1]), px, socket)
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
        key = name, int(label[1])
        worst.setdefault(key, RingRow(window, name, int(label[1]), size, None, None, None, f"missing: art {label[1]} is drawn with no kit but no {name} stands over it" + ("" if name in kit_labels else f" ({name} is not drawn at all)")))
        count[key] = count.get(key, 0) + (0 if key in count else 1)
    return [RingRow(r.window, r.part, r.art, r.size, r.offset, r.pixels, r.socket, r.note, count[key]) for key, r in worst.items()]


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
        if key not in worst or row.distance > worst[key].distance:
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
        for state, image in states:
            if isinstance(image, str):
                keep(Row(window, part.name, state, size, None, None, image))
            elif original is None:
                keep(Row(window, part.name, state, size, None, None, f"no reference: art {art} is not drawn at its place without the kit"))
            elif (found := measure(part, image, kit, original, tuple(element.get("shift", (0, 0))))) is None:
                keep(Row(window, part.name, state, size, None, None, "the face has no visible pixel"))
            else:
                keep(Row(window, part.name, state, size, *found))
    # The other way round: a socketed art drawn with no kit where no kit part stood for it over the kit would leave the part out of the table.
    by_art = {CORNER_REFERENCE.get(part.art, (part.art,))[0]: part for part in sorted(parts.values(), key=lambda p: p.art in CORNER_REFERENCE, reverse=True)}
    for element in capture["art"]:
        label = re.fullmatch(r"art (\d+)( #\d+)?", element["label"])
        part = by_art.get(int(label[1])) if label else None
        if part is None or part.art in UNWIRED or _rect(element) in used:
            continue
        used.add(_rect(element))
        keep(Row(window, part.name, "missing", size, None, None, f"art {label[1]} is drawn with no kit but no kit part stands for it over the kit"))
    return [Row(row.window, row.part, row.state, row.size, row.offset, row.placement, row.note, count[key]) for key, row in worst.items()]


def missing_captures(read: list[str]) -> list[str]:
    return [f"{window} {size}" for window in WINDOWS for size in SIZES if f"{window} {size}" not in read]


def check(captures: Path, kit_root: Path) -> tuple[list[Row], list[str], list[str]]:
    """(rows of every capture, socketed parts that no capture draws, `window WxH` of every capture read)."""
    files = sorted(captures.glob("*.json"))
    if not files:
        raise CentringError(f"no capture in {captures}")
    parts = {part.name: part for part in socket_check.socketed()}
    faces: dict = {}
    rows: list[Row] = []
    read: list[str] = []
    for path in files:
        capture = load(path)
        read.append(f"{capture['window']} {capture['size'][0]}x{capture['size'][1]}")
        rows += rows_of(capture, kit_root, parts, faces)
    return sorted(rows, key=lambda r: (r.window, r.part, r.size, r.state)), sorted(set(parts) - {row.part for row in rows if row.state != "missing"}), read


def check_rings(captures: Path, kit_root: Path) -> tuple[list[RingRow], int]:
    """(the ring rows of every capture, lens rings drawn in them)."""
    parts = {part.name: part for part in socket_check.socketed()}
    openings: dict = {}
    rows: list[RingRow] = []
    lens = 0
    for path in sorted(captures.glob("*.json")):
        capture = load(path)
        rows += ring_rows(capture, kit_root, parts, openings)
        lens += lens_rings(capture)
    return sorted(rows, key=lambda r: (r.window, r.part, r.art, r.size)), lens


def ring_table(rings: list[RingRow], lens: int) -> str:
    def pair(value: tuple[float, float] | None, digits: int = 3) -> str:
        return "-" if value is None else f"{value[0]:+.{digits}f}, {value[1]:+.{digits}f}"

    failed = [r for r in rings if not r.passed]
    lines = ["", f"# Rings over buttons (limit {LIMIT} original units, or half a device pixel on each axis: the pixel grid)", "",
             f"{len(rings)} rows (window, ring part, button art, size), {len(failed)} fail, {sum(r.grid for r in rings)} inside the pixel grid only; lens rings drawn in the captures: {lens} (not measured: the lens is in the window's surface).", "",
             "| window | ring | button art | size | n | offset from the button x, y (units) | in device px | offset from the art's socket x, y (units) | result |", "|---|---|---|---|---|---|---|---|---|"]
    lines += [f"| {r.window} | {r.part} | {r.art or '-'} | {r.size} | {r.count} | {pair(r.offset)} | {pair(r.pixels, 2)} | {pair(r.socket)} | {r.result}{' - ' + r.note if r.note else ''} |" for r in rings]
    return "\n".join(lines) + "\n"


def table(rows: list[Row], undrawn: list[str], read: list[str]) -> str:
    def pair(value: tuple[float, float] | None) -> str:
        return "-" if value is None else f"{value[0]:+.3f}, {value[1]:+.3f}"

    failed = [row for row in rows if not row.passed]
    lines = [f"# In-game centring of socketed kit parts (limit {LIMIT} original units)", "",
             f"{len(rows)} rows (window, part, state, size), {len(failed)} fail; {len({r.part for r in rows})} parts drawn, {len(undrawn)} socketed parts drawn in no capture.", "",
             f"Captures read ({len(read)}): " + "; ".join(read) + ".", "",
             "| window | part | state | size | n | offset x, y | placement x, y | result |", "|---|---|---|---|---|---|---|---|"]
    lines += [f"| {r.window} | {r.part} | {r.state} | {r.size} | {r.count} | {pair(r.offset)} | {pair(r.placement)} | {'pass' if r.passed else 'FAIL'}{' - ' + r.note if r.note else ''} |" for r in rows]
    lines += ["", "Socketed parts drawn in no capture: " + (", ".join(undrawn) or "none")]
    return "\n".join(lines) + "\n"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("captures", type=Path, help="the folder of ARC_STEAMWOVEN_CENTRING")
    parser.add_argument("--kit", type=Path, required=True, help="the folder ARC_STEAMWOVEN_KIT named in that run")
    parser.add_argument("--out", type=Path, help="write the whole table here")
    args = parser.parse_args(argv)
    try:
        rows, undrawn, read = check(args.captures, args.kit)
        rings, lens = check_rings(args.captures, args.kit)
        if args.out:
            args.out.write_text(table(rows, undrawn, read) + ring_table(rings, lens), encoding="utf-8")
    except (OSError, ValueError, KeyError, school_kit.SchoolError) as error:
        print(f"CENTRING CHECK: {error}")
        return 2
    failed = [row for row in rows if not row.passed]
    failed_rings = [row for row in rings if not row.passed]
    missing = missing_captures(read)
    if missing:
        print("missing captures: " + "; ".join(missing))
    for row in failed:
        where = row.note or f"{row.distance:.3f} units off ({row.offset[0]:+.3f}, {row.offset[1]:+.3f}), placement ({row.placement[0]:+.3f}, {row.placement[1]:+.3f})"
        print(f"{row.window} {row.part} ({row.state}) {row.size}: {where}")
    for row in failed_rings:
        where = row.note or f"{row.distance:.3f} units off ({row.offset[0]:+.3f}, {row.offset[1]:+.3f}), {row.pixels[0]:+.2f}, {row.pixels[1]:+.2f} px"
        print(f"{row.window} {row.part} (button art {row.art or '-'}) {row.size}: {where}")
    counted = f"{len(rings)} ring rows, {len(read)} captures, {len(rows)} rows, {len({r.part for r in rows})} parts drawn, {len(undrawn)} drawn nowhere"
    if not rows:
        print(f"CENTRING CHECK: no socketed kit part in any capture; {counted}")
        return 2
    failed += failed_rings
    verdict = f"FAIL: {len(failed)} row(s), {len(missing)} capture(s) missing" if failed or missing else "PASS"
    print(f"CENTRING CHECK {verdict}; {counted}")
    return 1 if failed or missing else 0


if __name__ == "__main__":
    raise SystemExit(main())
