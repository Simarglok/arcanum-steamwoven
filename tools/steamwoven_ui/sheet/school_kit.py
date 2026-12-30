#!/usr/bin/env python3
"""ARC-UI-3204 (batch B-BUTTONS, slice 4): the college tabs of the spell window (16 arts, 24 x 24 units) and the skill-school buttons (12 arts, 31 to 34 x 31 to 32 units), round buttons with a coloured dome in a thin brass ring, three
frames each (idle 0, pressed 1, hover 2).

SUPERSEDED for the plates by `school_draw.py` (ARC-UI-4224, owner decision 2026-12-26): the kit's 84 `plate.*` masters are drawn from the original. This tool still holds the buttons' table, circles, cut and shadow, which `school_draw`,
`socket_check` and others use, the empty glyph layers, and the old frames for comparison (`build --out DIR`; it refuses the kit's own folder).

Owner decision 2026-11-25: the kit parts are the player's own HD-pack frames of these buttons AS THEY ARE (symbol, dome and ring; the old generated pack icons read better than any rebuilt dome or symbol and agree with each other), one frame
per state, cut to the circle of the ring by an ANALYTIC round alpha (an even smoothed edge: no corners of the old background, no staircase). The soft shadow under round parts is the run-time layer's (`AreaKitRoundParts`, #3249 and #3288: the
disc moved 13 px down and right, sigma 16 px, strength 0.7 of a 3.6 px unit), cast from the very same circle, so it fits the part. Nothing of the symbol, the dome or the ring is recalculated; no Codex item is used.

    python3 -B tools/steamwoven_ui/sheet/school_kit.py build --out DIR [--only NAME,...] [--dry-run]                 (the pack's frames as parts, for comparison)
    python3 -B tools/steamwoven_ui/sheet/school_kit.py check [--only NAME,...]                                       (every button has its three pack frames; the circles lie inside the frames)
    python3 -B tools/steamwoven_ui/sheet/school_kit.py codex-inbox --stage idle|states [--only NAME,...]            (the Codex batch B-BUTTONS-FIX for the three symbols the pack reads wrongly: the inbox, prompts and references)
    python3 -B tools/steamwoven_ui/sheet/school_kit.py codex-place [--only NAME,...]                               (the generated frames registered onto the pack frames' geometry -> work/B-BUTTONS-FIX/placed)
    python3 -B tools/steamwoven_ui/sheet/school_kit.py sheet --out FILE [--only NAME,...] [--zoom N] [--columns N]   (original | idle | hover | pressed over a wood ground with the run-time shadow, English labels)
    python3 -B tools/steamwoven_ui/sheet/school_kit.py self-test

The parts of a button (TRD SWI-KIT-5; the runtime's convention `SteamwovenKitComposer.ButtonLayers`: the face, over it the glyph, over both the overlay `<face>_hover` or `<face>_pressed`; all parts of a button are at the face's size, the
manifest row `plate.<name>`):

* `plate.<name>` the pack's idle frame (f000) cut to the ring's circle.
* `glyph.<name>` EMPTY (the symbol is in the pack frame; the runtime composes a face only with a glyph of its size).
* `plate.<name>_hover` the pack's hover frame (f002) in full, cut to the same circle: laid over the idle face it replaces it.
* `plate.<name>_pressed` the pack's pressed frame (f001) in full, cut the same way.

The circle is the one `AreaKitRoundParts` holds per art (the circle of the ring's gold measured on the original's frames plus the cut's half unit): read from that source file, so the part's edge and the run-time shadow's hole are one circle. The frame
is stretched to the master's size (the master is not always the art's aspect: 114 x 114 for a 32 x 31 art), the colour outside the circle is first replaced by the nearest colour inside it, so the smoothed edge takes nothing of the old frame's background.

The analytic alpha is multiplied with the pack frame's own, except for the buttons of `SHORT_ALPHA` (ARC-UI-4219: s_air, s_divination, s_phantasm): their pack frames are transparent in places up to 0.5 units wide inside the circle (s_air on the right; s_divination on the right and at the top; s_phantasm at the top, at the upper left
from 10 to 11 o'clock and in smaller places on the right and lower left), which left the face off its socket (socket_check.py). `filled` makes those frames opaque over the whole circle first, each missing pixel in the colour of the first opaque one inwards along its radius.

Nothing here holds art: every picture is read from and written to the ignored `local/` (the pack is `local/hd-packs/interface-redraw-4x`, read only). Standard library only (`pngio.py`); ImageMagick for `sheet`.
Exit 0 = done, 1 = a check failed, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import datetime
import functools
import hashlib
import json
import math
import re
import shutil
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

UI_TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.controls import button_kit
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.codex import prompt_library

Image = pngio.Image
TOOL_VERSION = 2            # 1 was the first, rule-F build (the coloured dome and the symbol rebuilt; rejected 2026-11-25)
MANIFEST = UI_TOOLS / "kit.json"
ROUND_PARTS_SOURCE = UI_TOOLS.parents[1] / "src" / "Arcanum.Presentation" / "AreaKitRoundParts.cs"   # the viewer's table of the round parts (the circle of each art) and the shadow's numbers
PACK_DIR = "hd-packs/interface-redraw-4x"   # under `local/`
STATE_FRAMES = {"idle": 0, "hover": 2, "pressed": 1}   # the pack's frame of each state (the original's order: f0 idle, f1 pressed, f2 hover)
OVERSHOOT = 0.5             # units: how far the cut's circle may lie beyond the art's rectangle (the ring of a few arts touches the frame's edge; the frame cuts it there, as at run time)
EXTRUDE_PX = 2.0            # source px: the colour inside this far from the circle's edge is carried outwards (the smoothed edge never mixes in the frame's old background)
SHORT_ALPHA = frozenset({"s_air", "s_divination", "s_phantasm"})   # ARC-UI-4219: these pack frames are transparent in places at the outer edge inside the ring's circle (right; right and top; top, upper left and smaller places elsewhere), so the face sat off the socket; they take the analytic alpha alone
FILL_REACH_PX = 2.0         # source px beyond the cut's circle that `filled` makes opaque (the analytic edge is half a master pixel wide)
SOLID_ALPHA = 255           # the alpha a pixel needs to lend its colour to a filled one
LABEL_FONT = button_kit.LABEL_FONT
GROUND = (96, 68, 44)       # the wood-like ground of the sheet
CODEX_BATCH = "B-BUTTONS-FIX"
CODEX_GROUND = (128, 128, 128)   # the flat ground of the Codex input and output
CODEX_SCALE = 32            # input px per art unit (the pack frame is 4 px per unit, so 8 times; the original, 24 x 24 units, 32 times with hard pixels)
CODEX_FRAME_SCALE = (0.92, 1.08)   # the generated button's size against the sent one's (as shares of the image) must lie in this range: Codex keeps the framing
CODEX_FRAME_SHIFT = 0.6     # art units: the generated disc's centre may differ from the sent one's by this much at most
CODEX_FG_DE = 36.0          # RGB distance from the ground at which a pixel of the generated image belongs to the button


class SchoolError(Exception):
    pass


@dataclass(frozen=True)
class Tab:
    art: int
    folder: str
    name: str          # `plate.<name>`, `glyph.<name>`
    group: str         # `college` or `school`


def _college(art: int, name: str) -> Tab:
    return Tab(art, f"{art}-{name}", name, "college")


def _school(art: int, folder: str) -> Tab:
    return Tab(art, f"{art}-{folder}", folder.lower(), "school")


TABS = (
    _college(11, "s_conveyance"), _college(38, "s_air"), _college(44, "s_divination"), _college(50, "s_fire"), _college(56, "s_forc"), _college(62, "s_meta"), _college(68, "s_morph"), _college(74, "s_nature"),
    _college(80, "s_phantasm"), _college(86, "s_water"), _college(92, "s_earth"), _college(98, "s_mental"), _college(104, "s_evilnecro"), _college(110, "s_goodnecro"), _college(116, "s_summoning"), _college(122, "s_temporal"),
    _school(302, "Combat_But"), _school(303, "Thieving_But"), _school(304, "Social_But"), _school(305, "Technological_But"), _school(306, "Anatomical_But"), _school(307, "Chemistry_But"),
    _school(308, "Electrical_But"), _school(309, "Explosives_But"), _school(310, "GunSmithy_But"), _school(311, "Mechanical_But"), _school(312, "Smithy_But"), _school(313, "Therapeutics_But"),
)
GROUPS = ("college", "school")


def tabs_of(group: str | None) -> list[Tab]:
    if group is not None and group not in GROUPS:
        raise SchoolError(f"no group {group!r}; the groups are {list(GROUPS)}")
    return [t for t in TABS if group is None or t.group == group]


def tab_named(name: str) -> Tab:
    for t in TABS:
        if t.name == name:
            return t
    raise SchoolError(f"{name} is no button of this slice")


# --- the circle of each round part and the shadow (the viewer's own numbers) -----------------------------------------------------

@dataclass(frozen=True)
class Circle:
    """One round part's art: its size in original units and the circle of its ring's gold (centre and outer radius in units from the art's top-left corner); the cut keeps `trim` more."""
    width: int
    height: int
    cx: float
    cy: float
    radius: float
    trim: float

    @property
    def cut(self) -> float:
        return self.radius + self.trim


@dataclass(frozen=True)
class Shadow:
    offset: float     # units
    sigma: float      # units
    strength: float


_CIRCLES: dict[int, Circle] | None = None
_SHADOW: tuple[Shadow, float] | None = None


def _viewer_source() -> str:
    try:
        return ROUND_PARTS_SOURCE.read_text(encoding="utf-8")
    except OSError as error:
        raise SchoolError(f"the viewer's round-part table cannot be read: {error}") from error


# Where the arts that the table names by a constant have their numbers.
_ART_NAMES = {"AreaMenuArtLayout": "src/Arcanum.Presentation/AreaMenuArt.cs", "AreaSchematicWindowLayout": "src/Arcanum.World/Technology/AreaSchematicWindowLayout.cs"}
_ROW = re.compile(r"\[([\w.]+)\] = new(?: Part)?\((\d+), (\d+), ([0-9.]+)f, ([0-9.]+)f, ([0-9.]+)f(?:, (?:true|false)){0,2}\)(?: with \{ Shadowless = true \})?,\s*(?://.*)?")


def _art_number(name: str) -> int:
    if name.isdigit():
        return int(name)
    owner, _, constant = name.partition(".")
    if owner not in _ART_NAMES:
        raise SchoolError(f"AreaKitRoundParts: the art {name} is named by a class school_kit does not know")
    try:
        found = re.search(rf"\bconst int (?:[^;]*, )?{re.escape(constant)} = (\d+)[,;]", (UI_TOOLS.parents[1] / _ART_NAMES[owner]).read_text(encoding="utf-8"))
    except OSError as error:
        raise SchoolError(f"AreaKitRoundParts: the number of {name} cannot be read: {error}") from error
    if found is None:
        raise SchoolError(f"AreaKitRoundParts: no number for the art {name} in {_ART_NAMES[owner]}")
    return int(found.group(1))


def table_rows(text: str, trim: float) -> dict[int, Circle]:
    """The rows of the viewer's `Parts` table, `Uncut` and `Shadowless` ones too (ARC-DEV-5668). A row that cannot be read, or an art named twice, is an error: a part left out here is a part no check measures."""
    start = text.find("Dictionary<int, Part> Parts = new()")
    end = text.find("\n    };", start)
    if start < 0 or end < 0:
        raise SchoolError("AreaKitRoundParts: no table of parts found")
    found: dict[int, Circle] = {}
    for line in (line.strip() for line in text[start:end].splitlines()[1:]):
        if line in ("", "{") or line.startswith("//"):
            continue
        row = _ROW.fullmatch(line)
        if row is None:
            raise SchoolError(f"AreaKitRoundParts: a row that cannot be read: {line[:120]}")
        art = _art_number(row[1])
        if art in found:
            raise SchoolError(f"AreaKitRoundParts: art {art} has two rows")
        found[art] = Circle(int(row[2]), int(row[3]), float(row[4]), float(row[5]), float(row[6]), trim)
    return found


def circles() -> dict[int, Circle]:
    """The circle of every art in `AreaKitRoundParts` (one source for the cut and the run-time shadow)."""
    global _CIRCLES
    if _CIRCLES is None:
        text = _viewer_source()
        trim = re.search(r"const float Trim = ([0-9.]+)f", text)
        if trim is None:
            raise SchoolError("AreaKitRoundParts: no Trim constant found")
        found = table_rows(text, float(trim.group(1)))
        missing = [t.name for t in TABS if t.art not in found]
        if missing:
            raise SchoolError(f"AreaKitRoundParts: no circle for {missing} (the table's format changed?)")
        _CIRCLES = found
    return _CIRCLES


def _shadow_rule() -> tuple[Shadow, float]:
    """The viewer's base shadow and the cut's diameter (units) it stands for."""
    global _SHADOW
    if _SHADOW is None:
        m = re.search(r"BaseShadowOffset = ([0-9.]+)f / ([0-9.]+)f, BaseShadowSigma = ([0-9.]+)f / ([0-9.]+)f, ShadowStrength = ([0-9.]+)f", _viewer_source())
        d = re.search(r"const float ShadowDiameter = ([0-9.]+)f", _viewer_source())
        if m is None or d is None:
            raise SchoolError("AreaKitRoundParts: no shadow constants found")
        _SHADOW = Shadow(float(m.group(1)) / float(m.group(2)), float(m.group(3)) / float(m.group(4)), float(m.group(5))), float(d.group(1))
    return _SHADOW


def own_shadows(text: str) -> dict[int, Shadow]:
    """The arts with a shadow of their own (`AreaKitRoundParts.OwnShadows`). A row that cannot be read is an error."""
    start = text.find("Dictionary<int, Shadow> OwnShadows = new()")
    end = text.find("\n    };", start)
    if start < 0 or end < 0:
        raise SchoolError("AreaKitRoundParts: no table of own shadows found")
    found: dict[int, Shadow] = {}
    for line in (line.strip() for line in text[start:end].splitlines()[1:]):
        if line in ("", "{") or line.startswith("//"):
            continue
        row = re.fullmatch(r"\[([\w.]+)\] = new\(([0-9.]+)f, ([0-9.]+)f, ([0-9.]+)f\),\s*(?://.*)?", line)
        if row is None:
            raise SchoolError(f"AreaKitRoundParts: a shadow that cannot be read: {line[:120]}")
        found[_art_number(row[1])] = Shadow(float(row[2]), float(row[3]), float(row[4]))
    return found


def shadow_of(circle: Circle, art: int | None = None) -> Shadow:
    """The run-time shadow of a part (`AreaKitRoundParts.Part`): offset and blur in proportion to the cut's diameter (owner 2026-11-26, #3348), the strength the same; for an `art` with a shadow of its own, that one."""
    if art is not None and (own := own_shadows(_viewer_source()).get(art)) is not None:
        return own
    base, diameter = _shadow_rule()
    k = 2 * circle.cut / diameter
    return Shadow(base.offset * k, base.sigma * k, base.strength)


def circle_of(tab: Tab) -> Circle:
    found = circles().get(tab.art)
    if found is None:
        raise SchoolError(f"AreaKitRoundParts has no circle for art {tab.art} ({tab.name})")
    return found


_MANIFEST: dict | None = None


def master_of(name: str) -> tuple[int, int]:
    """The plate master's size of a button (the manifest row `plate.<name>`)."""
    global _MANIFEST
    if _MANIFEST is None:
        _MANIFEST = json.loads(MANIFEST.read_text(encoding="utf-8"))
    for part in _MANIFEST["parts"]:
        if part["id"] == f"plate.{name}" and part.get("size"):
            return part["size"][0], part["size"][1]
    raise SchoolError(f"the manifest has no sized row plate.{name}")


# --- the pack ---------------------------------------------------------------------------------------------------------------------

def pack_path(local: Path, name: str, number: int) -> tuple[Path, str]:
    """The pack frame of an art and the sha12 its index states."""
    root = local / PACK_DIR
    index = root / "index.tsv"
    if not index.is_file():
        raise SchoolError(f"no HD pack index at {index}")
    for line in index.read_text(encoding="utf-8").splitlines():
        fields = line.split("\t")
        if len(fields) > 12 and fields[2] == name and fields[3] == str(number):
            path = (root / fields[4]).resolve()
            if not path.is_relative_to(root.resolve()):
                raise SchoolError(f"the pack's index points outside the pack: {fields[4]}")
            return path, fields[12]
    raise SchoolError(f"the pack has no frame {number} of {name}")


def check_aspect(tab: "Tab", frame: Image, state: str) -> None:
    """A pack frame must have the art's aspect (a frame rebuilt at another one would be stretched out of shape)."""
    circle = circle_of(tab)
    ux, uy = frame.w / circle.width, frame.h / circle.height
    if abs(ux - uy) > 0.05 * ux:
        raise SchoolError(f"{tab.name} {state}: the pack frame {frame.w} x {frame.h} is not the art's aspect {circle.width} x {circle.height}")


def read_pack(local: Path, name: str, number: int) -> tuple[Image, Path]:
    path, _ = pack_path(local, name, number)
    try:
        return pngio.read(path), path
    except (OSError, pngio.PngError) as error:
        raise SchoolError(f"{path}: {error}") from error


# --- the part ---------------------------------------------------------------------------------------------------------------------

def extruded(frame: Image, circle: Circle) -> Image:
    """`frame` with the colour outside the circle's edge (less `EXTRUDE_PX`) replaced by the nearest one inside: the frame's old background never reaches the smoothed edge."""
    ux, uy = frame.w / circle.width, frame.h / circle.height
    cx, cy, rx, ry = circle.cx * ux, circle.cy * uy, circle.cut * ux, circle.cut * uy
    inner = 1.0 - EXTRUDE_PX / min(rx, ry)
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for y in range(frame.h):
        for x in range(frame.w):
            nx, ny = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
            d = math.hypot(nx, ny)
            if d <= inner:
                continue
            sx, sy = cx + nx / d * inner * rx, cy + ny / d * inner * ry
            i = (max(0, min(frame.h - 1, int(sy))) * frame.w + max(0, min(frame.w - 1, int(sx)))) * 4
            out.data[(y * frame.w + x) * 4:(y * frame.w + x) * 4 + 3] = frame.data[i:i + 3]
    return out


def filled(frame: Image, circle: Circle) -> Image:
    """`frame` made opaque over the whole circle: a pixel there that is not fully opaque takes the colour of the first fully opaque one inwards along its radius (never the colour hidden under the transparency)."""
    ux, uy = frame.w / circle.width, frame.h / circle.height
    cx, cy = circle.cx * ux, circle.cy * uy
    reach_x, reach_y = circle.cut * ux + FILL_REACH_PX, circle.cut * uy + FILL_REACH_PX
    out = Image(frame.w, frame.h, bytearray(frame.data))
    for y in range(frame.h):
        for x in range(frame.w):
            k = (y * frame.w + x) * 4
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            if frame.data[k + 3] >= SOLID_ALPHA or math.hypot(dx / reach_x, dy / reach_y) > 1.0:
                continue
            length = math.hypot(dx, dy)
            for step in range(1, int(length) + 1):
                sx, sy = int(x + 0.5 - dx / length * step), int(y + 0.5 - dy / length * step)
                if 0 <= sx < frame.w and 0 <= sy < frame.h and frame.data[(sy * frame.w + sx) * 4 + 3] >= SOLID_ALPHA:
                    out.data[k:k + 3] = frame.data[(sy * frame.w + sx) * 4:(sy * frame.w + sx) * 4 + 3]
                    out.data[k + 3] = 255
                    break
            else:
                raise SchoolError(f"no opaque colour inwards of the pixel {x},{y}: the frame is not a filled disc")
    return out


def resampled(frame: Image, w: int, h: int) -> Image:
    """The frame at w x h by area averaging (the whole of each source pixel's overlap with the target pixel, weighted by its alpha), straight RGBA."""
    out = Image(w, h, bytearray(w * h * 4))
    data = frame.data

    def overlaps(source: int, target: int) -> list[list[tuple[int, float]]]:
        """Per target pixel the source pixels it covers and how much of each."""
        step = source / target
        spans = []
        for n in range(target):
            first, last = n * step, (n + 1) * step
            spans.append([(i, min(last, i + 1) - max(first, i)) for i in range(int(first), min(source, int(math.ceil(last))))])
        return spans

    across = overlaps(frame.w, w)
    for y, down in enumerate(overlaps(frame.h, h)):
        for x, columns in enumerate(across):
            red = green = blue = alpha = weight = 0.0
            for j, wy in down:
                line = j * frame.w
                for i, wx in columns:
                    area = wy * wx
                    k = (line + i) * 4
                    weight += area
                    if data[k + 3]:
                        a = data[k + 3] / 255.0
                        red += data[k] * a * area
                        green += data[k + 1] * a * area
                        blue += data[k + 2] * a * area
                        alpha += a * area
            if alpha > 0:
                o = (y * w + x) * 4
                out.data[o:o + 4] = bytes((round(red / alpha), round(green / alpha), round(blue / alpha), round(255 * alpha / weight)))
    return out


def coverage(circle: Circle, master: tuple[int, int], x: float, y: float) -> float:
    """The analytic round alpha at the master pixel (x, y) (its centre): one pixel wide, centred on the circle (an ellipse when the master's aspect is not the art's)."""
    mx, my = master[0] / circle.width, master[1] / circle.height
    rx, ry = circle.cut * mx, circle.cut * my
    d = (math.hypot((x - circle.cx * mx) / rx, (y - circle.cy * my) / ry) - 1.0) * math.sqrt(rx * ry)
    return max(0.0, min(1.0, 0.5 - d))


@functools.lru_cache(maxsize=4)
def coverage_rows(circle: Circle, master: tuple[int, int]) -> tuple[tuple[float, ...], ...]:
    """`coverage` at the centre of every master pixel, row by row (the states of a button share one)."""
    mx, my = master[0] / circle.width, master[1] / circle.height
    rx, ry = circle.cut * mx, circle.cut * my
    scale = math.sqrt(rx * ry)
    across = [(x + 0.5 - circle.cx * mx) / rx for x in range(master[0])]
    rows = []
    for y in range(master[1]):
        down = (y + 0.5 - circle.cy * my) / ry
        rows.append(tuple([max(0.0, min(1.0, 0.5 - (math.hypot(nx, down) - 1.0) * scale)) for nx in across]))
    return tuple(rows)


def round_part(frame: Image, circle: Circle, master: tuple[int, int]) -> Image:
    """A pack frame as a kit part: stretched to the master, cut to the circle by the analytic alpha."""
    out = resampled(extruded(frame, circle), *master)
    for y, row in enumerate(coverage_rows(circle, master)):
        for k, a in enumerate(row, y * master[0]):
            if a != 1.0:
                out.data[k * 4 + 3] = int(round(out.data[k * 4 + 3] * a))
    return out


def empty_layer(master: tuple[int, int]) -> Image:
    return Image(master[0], master[1], bytearray(master[0] * master[1] * 4))


def state_frame(local: Path, tab: Tab, state: str, local_root: Path | None = None) -> tuple[Image, str]:
    """The frame of a state and where it comes from: the Codex-redrawn one (`codex-place`) if the button has it, else the pack's."""
    fixed = fixed_frame(local_root, tab.name, STATE_FRAMES[state])
    if fixed is not None:
        return pngio.read(fixed), "codex"
    return read_pack(local, tab.name, STATE_FRAMES[state])[0], "pack"


def tab_parts(local: Path, tab: Tab, local_root: Path | None = None) -> dict[str, Image]:
    circle, master = circle_of(tab), master_of(tab.name)
    frames = {state: state_frame(local, tab, state, local_root)[0] for state in STATE_FRAMES}
    for state, frame in frames.items():
        check_aspect(tab, frame, state)
    if tab.name in SHORT_ALPHA:
        frames = {state: filled(frame, circle) for state, frame in frames.items()}
    return {f"plate.{tab.name}": round_part(frames["idle"], circle, master),
            f"glyph.{tab.name}": empty_layer(master),
            f"plate.{tab.name}_hover": round_part(frames["hover"], circle, master),
            f"plate.{tab.name}_pressed": round_part(frames["pressed"], circle, master)}


def build_parts(local: Path, tabs: list[Tab], local_root: Path | None = None) -> dict[str, Image]:
    parts: dict[str, Image] = {}
    for tab in tabs:
        parts.update(tab_parts(local, tab, local_root))
    return parts


# --- the shadow of the sheet (the run-time layer's formula, for the composite) ----------------------------------------------------

def shadow_alpha(circle: Circle, units_x: float, units_y: float, pixel: float, shadow: Shadow | None = None) -> float:
    """`AreaKitRoundParts.ShadowAt`: the disc moved by the offset, a logistic edge of the blur, times the strength, nothing where the part itself is. `shadow`: a shadow of the part's own instead of the shared one."""
    s = shadow or shadow_of(circle)
    moved = math.hypot(units_x - circle.cx - s.offset, units_y - circle.cy - s.offset) - circle.cut
    edge = 1.0 / (1.0 + math.exp(max(-60.0, min(60.0, 1.702 * moved / s.sigma))))
    keep = max(0.0, min(1.0, 0.5 - (math.hypot(units_x - circle.cx, units_y - circle.cy) - circle.cut) / max(pixel, 1e-4)))
    return s.strength * edge * (1.0 - keep)


MARGIN = 8.0 / 23.5   # the ground left round a part on the sheet, in cut diameters (8 units round a college tab): the run-time shadow reaches its offset and a few sigma, which grow with the part; the sheet cuts it at about one sigma past the offset


def margin_of(circle: Circle, master: tuple[int, int]) -> tuple[int, int]:
    units = MARGIN * 2 * circle.cut
    return int(math.ceil(units * master[0] / circle.width)), int(math.ceil(units * master[1] / circle.height))


def staged(part: Image, circle: Circle, master: tuple[int, int], art: int | None = None) -> Image:
    """The part over the wood-like ground with the run-time shadow of the `art` (the master pixel grid, a margin all round)."""
    shadow = shadow_of(circle, art)
    mw, mh = margin_of(circle, master)
    w, h = master[0] + 2 * mw, master[1] + 2 * mh
    out = Image(w, h, bytearray(w * h * 4))
    mx, my = master[0] / circle.width, master[1] / circle.height
    for y in range(h):
        for x in range(w):
            px, py = x - mw + 0.5, y - mh + 0.5
            a = shadow_alpha(circle, px / mx, py / my, 1.0 / mx, shadow)
            base = [c * (1.0 - a) for c in GROUND]
            if 0 <= px < master[0] and 0 <= py < master[1]:
                k = (int(py) * master[0] + int(px)) * 4
                pa = part.data[k + 3] / 255.0
                base = [part.data[k + c] * pa + base[c] * (1.0 - pa) for c in range(3)]
            o = (y * w + x) * 4
            out.data[o:o + 3] = bytes(int(round(max(0.0, min(255.0, v)))) for v in base)
            out.data[o + 3] = 255
    return out


# --- commands ---------------------------------------------------------------------------------------------------------------------

def need_magick() -> None:
    if shutil.which("magick") is None:
        raise SchoolError("ImageMagick `magick` is not installed")


def pack_local(local_root: Path) -> Path:
    """The `local/` folder the HD pack lies under: the parent of `local/steamwoven-ui` (`--local-root`)."""
    return local_root.resolve().parent


def selected(args: argparse.Namespace) -> list[Tab]:
    only = set(args.only.split(",")) if getattr(args, "only", None) else None
    if only and only - {t.name for t in TABS}:
        raise SchoolError(f"--only names buttons this slice does not hold: {sorted(only - {t.name for t in TABS})}")
    tabs = [t for t in TABS if not only or t.name in only]
    if not tabs:
        raise SchoolError("no button selected")
    return tabs


def record_of(local: Path, tab: Tab, ident: str, image_path: Path, image: Image, local_root: Path | None = None) -> dict:
    """The provenance record of a part (SWI-GEN-6): no generator, the rule, and the hash of the pack frame it was cut from."""
    state = "idle" if ident == f"plate.{tab.name}" else ("hover" if ident.endswith("_hover") else "pressed")
    sources = {}
    source = "none (empty layer)"
    if ident != f"glyph.{tab.name}":
        path, index_sha = pack_path(local, tab.name, STATE_FRAMES[state])
        sources = {f"{PACK_DIR}/{tab.name}-f{STATE_FRAMES[state]:03d}": {"sha256": button_kit.sha256_file(path), "index_sha12": index_sha}}
        source = "pack"
        fixed = fixed_frame(local_root, tab.name, STATE_FRAMES[state])
        if fixed is not None:   # a Codex-redrawn frame: the pack frame was its input, its generation record names the prompt and the references
            source = "codex"
            generation = codex_dirs(local_root)[1] / f"fix-{tab.name}-{state}.provenance.json"
            sidecar = fixed.with_suffix(".json")
            sources["codex_frame"] = {"sha256": button_kit.sha256_file(fixed), "generation_record": str(generation.relative_to(local_root)) if generation.is_file() else "MISSING",
                                      "generation_sha256": button_kit.sha256_file(generation) if generation.is_file() else None, "input": "pack frame + original x32 (+ idle sample for hover and pressed)",
                                      "placement": json.loads(sidecar.read_text(encoding="utf-8")) if sidecar.is_file() else None}
    circle = circle_of(tab)
    filled_alpha = {"filled_alpha": {"reach_px": FILL_REACH_PX, "why": "the pack frame is transparent inside the circle (ARC-UI-4219)"}} if tab.name in SHORT_ALPHA and sources else {}
    return {"part": ident, "rule": "school_kit", "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(), "source": source,
            "sources": sources, "empty": not any(image.data[3::4]),
            "parameters": {"circle_units": {"cx": circle.cx, "cy": circle.cy, "radius": circle.radius, "trim": circle.trim, "art_size": [circle.width, circle.height]}, "extrude_px": EXTRUDE_PX, "master": [image.w, image.h], **filled_alpha},
            "image_sha256": hashlib.sha256(image_path.read_bytes()).hexdigest(), "image_size": [image.w, image.h], "run_by": "agent"}


# --- Codex-redrawn frames for the symbols the pack reads wrongly (owner decision 2026-11-25) ------------------------------------------

CODEX_SYMBOLS = {   # per button: what the symbol is (the prompt's own words, ASCII)
    "s_nature": "a living tree drawn as a dark, nearly black engraved silhouette: one trunk in the middle of the symbol that widens gently towards the base (with a hint of roots at the very bottom), branches growing out of the trunk upwards and to the sides and forking into smaller branches, and round leafy clusters at the branch tips, so that the whole crown is rounded and lies in the upper half of the symbol. It is a natural tree, not geometry: NO straight horizontal crossbar and no T shape (ignore any crossbar in image 1), no balls, no stars and no flat blocks at the branch ends. The outline and the proportions of the tree follow image 2 (trunk in the centre, crown in the upper half).",
    "s_water": "the sign of water (like the sign of Aquarius): two smooth, continuous, parallel wavy lines drawn as a dark, nearly black engraving, one above the other, both running the whole width of the symbol. The waves are soft rounded sine-like curves, NOT a sharp zig-zag, NOT pointed or angular: every wave alike, the lines of the same even width, no breaks, no gaps, no blobs. The curve shape follows image 2.",
    "s_forc": "the dark symbol of image 1 and image 2 (a short bar with a stem at the upper left, a diagonal stroke, and a curved hook-shaped tail at the bottom). The hook tail at the bottom must be ONE whole, sharp, clean curved hook of an even width, never broken, blurred, cut off or missing.",
}
CODEX_STATE_WORDS = {"idle": "IDLE (the dome as in image 1)", "hover": "HOVER (the dome is lit brighter, exactly as in image 1)", "pressed": "PRESSED (the dome is lit brightest, exactly as in image 1)"}


def codex_prompt(name: str, state: str) -> str:
    first = ("Image 1 is a round game-interface button (a coloured glossy dome in a thin brass ring) of a steampunk role-playing game, on a flat mid-grey ground. Image 2 is the ORIGINAL low-resolution version of the same button, enlarged with hard pixels: "
             "it is the truth for what the symbol is, where it stands and how big it is." + ("" if state == "idle" else " Image 3 is the finished IDLE version of this button: draw the symbol EXACTLY as it is in image 3."))
    return (first + "\n\nEdit image 1. Keep EVERYTHING of image 1 exactly as it is: the dome colour, the surface texture, the light and the highlights, the brass ring, the dark outline, the position and the size of the button and the flat mid-grey ground. "
            "Change only the symbol on the dome and redraw it cleanly.\n\nSYMBOL: " + CODEX_SYMBOLS[name] + "\n\nSame symbol, same position, same size and same proportions as the symbol in image 2; clean even lines, no reinterpretation, no extra details, no text, no numbers, no new glow, no new shine, no shadow outside the button. "
            f"State: {CODEX_STATE_WORDS[state]}.\n\nOutput one PNG with the same aspect and the same framing as image 1: the button in the middle of the flat mid-grey ground, nothing else.\n")


def staged_input(frame: Image, circle: Circle) -> Image:
    """A pack frame at `CODEX_SCALE` px per art unit on the flat ground: bilinear, cut to the circle by the analytic alpha (nothing of the frame's old background)."""
    w, h = circle.width * CODEX_SCALE, circle.height * CODEX_SCALE
    src = extruded(frame, circle)
    out = Image.blank(w, h, (*CODEX_GROUND, 255))
    data = src.data
    ux, uy = src.w / w, src.h / h
    across = []
    for x in range(w):
        fx = max(0.0, min(src.w - 1.0, (x + 0.5) * ux - 0.5))
        x0 = int(fx)
        across.append((x0 * 4, min(src.w - 1, x0 + 1) * 4, fx - x0))
    for y, row in enumerate(coverage_rows(circle, (w, h))):
        fy = max(0.0, min(src.h - 1.0, (y + 0.5) * uy - 0.5))
        y0 = int(fy)
        ty = fy - y0
        upper, lower = y0 * src.w * 4, min(src.h - 1, y0 + 1) * src.w * 4
        for x, a in enumerate(row):
            if a == 0.0:
                continue  # the bare ground
            left, right, tx = across[x]
            o = (y * w + x) * 4
            for c in range(3):
                v = (data[upper + left + c] * (1 - tx) + data[upper + right + c] * tx) * (1 - ty) + (data[lower + left + c] * (1 - tx) + data[lower + right + c] * tx) * ty
                out.data[o + c] = round(CODEX_GROUND[c] * (1 - a) + v * a)
    return out


def staged_original(original: Image, circle: Circle) -> Image:
    """The original frame at `CODEX_SCALE` px per art unit with hard pixels (nearest), on the flat ground, cut to the circle."""
    w, h = circle.width * CODEX_SCALE, circle.height * CODEX_SCALE
    out = Image.blank(w, h, (*CODEX_GROUND, 255))
    across = [min(original.w - 1, int((x + 0.5) * original.w / w)) * 4 for x in range(w)]
    for y, row in enumerate(coverage_rows(circle, (w, h))):
        line = min(original.h - 1, int((y + 0.5) * original.h / h)) * original.w * 4
        for x, a in enumerate(row):
            if a == 0.0:
                continue  # the bare ground
            k, o = line + across[x], (y * w + x) * 4
            if a == 1.0:
                out.data[o:o + 3] = original.data[k:k + 3]
                continue
            for c in range(3):
                out.data[o + c] = round(CODEX_GROUND[c] * (1 - a) + original.data[k + c] * a)
    return out


def disc_of_image(image: Image) -> tuple[float, float, float]:
    """The button's disc on a flat ground: the centre and radius of the bounding box of the largest piece that differs from the ground (a refusal when it is no round button: not square, or most of the image)."""
    w, h = image.w, image.h
    on = [math.dist(image.data[i * 4:i * 4 + 3], CODEX_GROUND) > CODEX_FG_DE for i in range(w * h)]
    seen = [False] * (w * h)
    best: list[int] = []
    for start in range(w * h):
        if not on[start] or seen[start]:
            continue
        stack, piece = [start], []
        seen[start] = True
        while stack:
            i = stack.pop()
            piece.append(i)
            x, y = i % w, i // w
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                if 0 <= x + dx < w and 0 <= y + dy < h and on[(y + dy) * w + x + dx] and not seen[(y + dy) * w + x + dx]:
                    seen[(y + dy) * w + x + dx] = True
                    stack.append((y + dy) * w + x + dx)
        if len(piece) > len(best):
            best = piece
    if not best:
        raise SchoolError("no button found on the flat ground")
    xs, ys = [i % w for i in best], [i // w for i in best]
    bw, bh = max(xs) - min(xs) + 1, max(ys) - min(ys) + 1
    if abs(bw - bh) > 0.03 * max(bw, bh) or len(best) > 0.85 * w * h:
        raise SchoolError(f"the button found is no round disc on a flat ground ({bw} x {bh} px, {len(best) / (w * h) * 100:.0f} % of the image)")
    return (min(xs) + max(xs) + 1) / 2, (min(ys) + max(ys) + 1) / 2, (bw + bh) / 4


def sent_disc(circle: Circle) -> tuple[float, float, float]:
    """The disc of what was sent (`staged_input`), analytic: the circle's centre and cut radius at `CODEX_SCALE` px per unit (the border of the image may clip it, so it is not measured)."""
    return circle.cx * CODEX_SCALE, circle.cy * CODEX_SCALE, circle.cut * CODEX_SCALE


def placed_frame(generated: Image, circle: Circle, size: tuple[int, int], shift: tuple[int, int] = (0, 0)) -> Image:
    """The generated image registered onto the pack frame's geometry (`size` px): the button's disc in it is mapped onto the disc of what was SENT (a shift and one uniform scale), box-averaged down to the frame's pixels; `shift` (frame pixels)
    moves the picture on top of that (`aligned_shift`). A generated disc whose size or place is far from the sent one's (the framing was not kept) is refused."""
    cx_in, cy_in, r_in = sent_disc(circle)
    cx_out, cy_out, r_out = disc_of_image(generated)
    share = (r_out / generated.w) / (r_in / (circle.width * CODEX_SCALE))
    off = max(abs(cx_out / generated.w - cx_in / (circle.width * CODEX_SCALE)) * circle.width, abs(cy_out / generated.h - cy_in / (circle.height * CODEX_SCALE)) * circle.height)
    if not CODEX_FRAME_SCALE[0] <= share <= CODEX_FRAME_SCALE[1] or off > CODEX_FRAME_SHIFT:
        raise SchoolError(f"the generated button's framing differs from the sent one's (size share {share:.3f}, centre off by {off:.2f} unit)")
    k = r_out / r_in
    w, h = size
    step_x, step_y = circle.width * CODEX_SCALE / w, circle.height * CODEX_SCALE / h     # sent px per frame pixel
    foot_x, foot_y = max(1, int(round(step_x * k))), max(1, int(round(step_y * k)))      # generated px per frame pixel
    out = Image(w, h, bytearray(w * h * 4))
    for y in range(h):
        for x in range(w):
            ox = cx_out + ((x + 0.5 + shift[0]) * step_x - cx_in) * k
            oy = cy_out + ((y + 0.5 + shift[1]) * step_y - cy_in) * k
            acc = [0.0, 0.0, 0.0]
            count = 0
            for j in range(foot_y):
                py = int(oy - foot_y / 2 + j + 0.5)
                for i in range(foot_x):
                    px = int(ox - foot_x / 2 + i + 0.5)
                    if 0 <= px < generated.w and 0 <= py < generated.h:
                        k4 = (py * generated.w + px) * 4
                        acc[0] += generated.data[k4]
                        acc[1] += generated.data[k4 + 1]
                        acc[2] += generated.data[k4 + 2]
                        count += 1
            o = (y * w + x) * 4
            for c in range(3):
                out.data[o + c] = int(round(acc[c] / count)) if count else CODEX_GROUND[c]
            out.data[o + 3] = 255
    return out


ALIGN_REACH = 2             # frame px: how far a state's symbol may be shifted onto the idle one (a button whose best shift is at the limit is reported)
ALIGN_DARK = 0.45           # a symbol pixel is darker than this share of the dome's median lightness (the symbol stays dark in every state)


def dark_symbol(frame: Image, circle: Circle) -> list[bool]:
    """The frame's near-black symbol pixels inside the dome (for the alignment of the states only)."""
    ux, uy = frame.w / circle.width, frame.h / circle.height
    cx, cy, r = circle.cx * ux, circle.cy * uy, circle.radius * ux * 0.78
    lum = {}
    for y in range(frame.h):
        for x in range(frame.w):
            if math.hypot(x + 0.5 - cx, y + 0.5 - cy) <= r:
                k = (y * frame.w + x) * 4
                lum[y * frame.w + x] = 0.299 * frame.data[k] + 0.587 * frame.data[k + 1] + 0.114 * frame.data[k + 2]
    median = sorted(lum.values())[len(lum) // 2]
    return [i in lum and lum[i] < ALIGN_DARK * median for i in range(frame.w * frame.h)]


def aligned_shift(idle: Image, state: Image, circle: Circle) -> tuple[int, int]:
    """The whole-pixel shift of `state` (within `ALIGN_REACH`) that puts its symbol best over the idle one's (overlap of the dark symbol pixels): the states of a redrawn button must show ONE symbol."""
    a, b = dark_symbol(idle, circle), dark_symbol(state, circle)
    w, h = idle.w, idle.h
    best = (-1.0, 0, 0)
    for dy in range(-ALIGN_REACH, ALIGN_REACH + 1):
        for dx in range(-ALIGN_REACH, ALIGN_REACH + 1):
            inter = union = 0
            for i in range(w * h):
                x, y = i % w + dx, i // w + dy
                on_b = 0 <= x < w and 0 <= y < h and b[y * w + x]
                inter += a[i] and on_b
                union += a[i] or on_b
            score = inter / union if union else 0.0
            if score > best[0] + 1e-9 or (abs(score - best[0]) <= 1e-9 and abs(dx) + abs(dy) < abs(best[1]) + abs(best[2])):
                best = (score, dx, dy)
    return best[1], best[2]


def codex_dirs(local_root: Path) -> tuple[Path, Path, Path]:
    return local_root / "inbox" / CODEX_BATCH, local_root / "outbox" / CODEX_BATCH, local_root / "work" / CODEX_BATCH / "placed"


def fixed_frame(local_root: Path | None, name: str, number: int) -> Path | None:
    """The Codex-redrawn frame of a button's state, once `codex-place` made ALL THREE of its states (None: the pack's own frames stand; a button is never half redrawn)."""
    if local_root is None or name not in CODEX_SYMBOLS:
        return None
    folder = codex_dirs(local_root)[2]
    paths = [folder / f"{name}-f{n}.png" for n in STATE_FRAMES.values()]
    return folder / f"{name}-f{number}.png" if all(p.is_file() for p in paths) else None


def cmd_codex_inbox(args: argparse.Namespace) -> int:
    local_root = args.local_root
    local = pack_local(local_root)
    frames = args.frames or local_root / "census" / "frames"
    inbox, outbox, placed = codex_dirs(local_root)
    states = ("idle",) if args.stage == "idle" else ("hover", "pressed")
    wanted = set(args.only.split(",")) if args.only else None
    if wanted and wanted - set(CODEX_SYMBOLS):
        raise SchoolError(f"--only names buttons that have no Codex redraw: {sorted(wanted - set(CODEX_SYMBOLS))}")
    names = [t for t in TABS if t.name in CODEX_SYMBOLS and (not wanted or t.name in wanted)]
    if not names:
        raise SchoolError("no button selected")
    if args.stage == "states":
        missing = [t.name for t in names if not (placed / f"{t.name}-f0.png").is_file()]
        if missing:
            raise SchoolError(f"the idle frame is not placed yet for {missing}: run the idle stage and `codex-place` first")
    (inbox / "prompts").mkdir(parents=True, exist_ok=True)
    items = []
    for tab in names:
        circle = circle_of(tab)
        for state in states:
            number = STATE_FRAMES[state]
            item = f"fix-{tab.name}-{state}"
            refs_dir = inbox / "refs" / item
            refs_dir.mkdir(parents=True, exist_ok=True)
            pack_frame = read_pack(local, tab.name, number)[0]
            refs = [("image", "pack-frame.png", staged_input(pack_frame, circle)), ("original", "original-x32.png", staged_original(pngio.read(frames / tab.folder / f"f{number}.png"), circle))]
            if state != "idle":
                done = placed / f"{tab.name}-f0.png"
                if not done.is_file():
                    raise SchoolError(f"{done} is missing: run the idle stage and `codex-place` first")
                refs.append(("idle", "idle-sample.png", staged_input(pngio.read(done), circle)))
            ref_rows = []
            for slot, filename, image in refs:
                path = refs_dir / filename
                pngio.write(path, image)
                ref_rows.append({"slot": slot, "file": f"refs/{item}/{filename}", "sha256": button_kit.sha256_file(path)})
            text = codex_prompt(tab.name, state)
            prompt = inbox / "prompts" / f"{item}.txt"
            prompt.write_text(text, encoding="utf-8")
            items.append({"id": item, "title": f"{tab.name} ({state}): the symbol redrawn on the pack frame", "prompt_file": f"prompts/{item}.txt", "prompt_sha256": hashlib.sha256(prompt.read_bytes()).hexdigest(),
                          "size": [circle.width * CODEX_SCALE, circle.height * CODEX_SCALE], "references": ref_rows, "outbox_file": f"outbox/{CODEX_BATCH}/{item}.png"})
    batch = inbox / "batch.json"
    old = json.loads(batch.read_text(encoding="utf-8")) if batch.is_file() else {"batch": CODEX_BATCH, "after": None, "items": []}
    keep = [i for i in old.get("items", []) if i["id"] not in {n["id"] for n in items}]
    if args.stage == "idle":   # a new idle sample makes the old state items stale: drop them (their outbox images and placed frames, if any, are the old chain's: delete them before the states run)
        stale = [i["id"] for i in keep if any(i["id"] == f"fix-{t.name}-{st}" for t in names for st in ("hover", "pressed"))]
        keep = [i for i in keep if i["id"] not in stale]
        if stale:
            print(f"SCHOOL KIT codex-inbox NOTE: the state items {stale} follow the old idle sample and were dropped; remove their outbox images and placed frames before the states run")
    batch.write_text(json.dumps({"batch": CODEX_BATCH, "after": None, "items": keep + items}, indent=2) + "\n", encoding="utf-8")
    outbox.mkdir(parents=True, exist_ok=True)
    print(f"SCHOOL KIT codex-inbox PASS: {len(items)} item(s) in {inbox}")
    return 0


def cmd_codex_place(args: argparse.Namespace) -> int:
    local_root = args.local_root
    local = pack_local(local_root)
    _, outbox, placed = codex_dirs(local_root)
    placed.mkdir(parents=True, exist_ok=True)
    wanted = set(args.only.split(",")) if args.only else None
    if wanted and wanted - set(CODEX_SYMBOLS):
        raise SchoolError(f"--only names buttons that have no Codex redraw: {sorted(wanted - set(CODEX_SYMBOLS))}")
    count, problems = 0, []
    for tab in [t for t in TABS if t.name in CODEX_SYMBOLS and (not wanted or t.name in wanted)]:
        circle = circle_of(tab)
        idle_path = placed / f"{tab.name}-f0.png"
        for state in ("idle", "hover", "pressed"):   # idle first: the states are aligned onto it
            number = STATE_FRAMES[state]
            generated = outbox / f"fix-{tab.name}-{state}.png"
            if not generated.is_file():
                problems.append(f"{tab.name} {state}: no generated image {generated.name}")
                continue
            try:
                pack_frame = read_pack(local, tab.name, number)[0]
                generated_image = pngio.read(generated)
                frame = placed_frame(generated_image, circle, (pack_frame.w, pack_frame.h))
                moved, note = (0, 0), ""
                if state != "idle":
                    if not idle_path.is_file():
                        problems.append(f"{tab.name} {state}: the idle frame is not placed, so the state cannot be aligned onto it")
                        continue
                    moved = aligned_shift(pngio.read(idle_path), frame, circle)
                    if moved != (0, 0):
                        frame = placed_frame(generated_image, circle, (pack_frame.w, pack_frame.h), moved)
                    if max(abs(moved[0]), abs(moved[1])) >= ALIGN_REACH:
                        note = " (AT THE ALIGNMENT LIMIT: look at the overlay)"
            except SchoolError as error:
                problems.append(f"{tab.name} {state}: {error}")
                continue
            pngio.write(placed / f"{tab.name}-f{number}.png", frame)
            (placed / f"{tab.name}-f{number}.json").write_text(json.dumps({"generated": generated.name, "generated_sha256": button_kit.sha256_file(generated), "shift_px": list(moved), "align_reach": ALIGN_REACH, "foreground_distance": CODEX_FG_DE,
                                                                          "frame_scale_range": list(CODEX_FRAME_SCALE), "frame_shift_units": CODEX_FRAME_SHIFT}, indent=2) + "\n", encoding="utf-8")
            count += 1
            print(f"{tab.name} {state}: placed {pack_frame.w} x {pack_frame.h}" + (f", symbol shifted by {moved} px onto the idle one's{note}" if moved != (0, 0) else ""))
    for line in problems:
        print(line)
    print(f"SCHOOL KIT codex-place {'PASS' if count and not problems else 'FAIL'} ({count} frame(s) in {placed}, {len(problems)} problem(s))")
    return 0 if count and not problems else 1


def cmd_check(args: argparse.Namespace) -> int:
    local = pack_local(args.local_root)
    bad = []
    for tab in selected(args):
        circle = circle_of(tab)
        if min(circle.cx - circle.cut, circle.cy - circle.cut, circle.width - circle.cx - circle.cut, circle.height - circle.cy - circle.cut) < -OVERSHOOT:
            bad.append(f"{tab.name}: the circle leaves the art by more than {OVERSHOOT} unit")
        for state, number in STATE_FRAMES.items():
            try:
                check_aspect(tab, read_pack(local, tab.name, number)[0], state)
            except SchoolError as error:
                bad.append(str(error))
    for line in bad:
        print(line)
    print("SCHOOL KIT check " + ("FAIL" if bad else f"PASS ({len(selected(args))} buttons, three pack frames each, circles inside the art)"))
    return 1 if bad else 0


def cmd_build(args: argparse.Namespace) -> int:
    local_root = args.local_root
    local = pack_local(local_root)
    if not args.dry_run and (args.out is None or args.out.resolve() == (local_root / "masters").resolve()):
        raise SchoolError("the kit's 84 plates are school_draw.py's since ARC-UI-4224; build the pack's frames into another folder with --out")
    out = args.out or local_root / "masters"
    records = out / "records"
    tabs = selected(args)
    parts = build_parts(local, tabs, local_root)
    for ident, image in parts.items():
        covered = sum(1 for i in range(3, len(image.data), 4) if image.data[i] > 0) / (image.w * image.h)
        print(f"{ident:34s} {image.w} x {image.h}  covered {covered * 100:5.1f} %")
    if args.dry_run:
        print(f"SCHOOL KIT build DRY-RUN PASS ({len(parts)} parts); nothing written")
        return 0
    out.mkdir(parents=True, exist_ok=True)
    records.mkdir(parents=True, exist_ok=True)
    by_ident = {f"{kind}.{t.name}{suffix}": t for t in tabs for kind, suffix in (("plate", ""), ("glyph", ""), ("plate", "_hover"), ("plate", "_pressed"))}
    for ident, image in parts.items():
        path = out / f"{ident}.png"
        pngio.write(path, image)
        (records / f"{ident}.json").write_text(json.dumps(record_of(local, by_ident[ident], ident, path, image, local_root), indent=2) + "\n", encoding="utf-8")
    print(f"SCHOOL KIT build PASS ({len(parts)} parts written to {out})")
    return 0


def upscaled(frame: Image, pixels: tuple[int, int]) -> Image:
    """An original frame at the master size: nearest cells (the 'original' column is the original's own pixels)."""
    pw, ph = pixels
    out = Image(pw, ph, bytearray(pw * ph * 4))
    for py in range(ph):
        cy = min(frame.h - 1, int((py + 0.5) * frame.h / ph))
        for px in range(pw):
            cx = min(frame.w - 1, int((px + 0.5) * frame.w / pw))
            out.data[(py * pw + px) * 4:(py * pw + px) * 4 + 4] = frame.data[(cy * frame.w + cx) * 4:(cy * frame.w + cx) * 4 + 4]
    return out


def cmd_sheet(args: argparse.Namespace) -> int:
    """original (nearest cells) | idle | hover | pressed per button, each part over a wood-like ground with the run-time shadow (the original on the same ground, uncut)."""
    local_root = args.local_root
    local = pack_local(local_root)
    frames = args.frames or local_root / "census" / "frames"
    need_magick()
    tabs = selected(args)
    work = Path(tempfile.mkdtemp(prefix="school-sheet-"))
    try:
        rows = []
        cell = (max(master_of(t.name)[0] + 2 * margin_of(circle_of(t), master_of(t.name))[0] for t in tabs) * args.zoom,
                max(master_of(t.name)[1] + 2 * margin_of(circle_of(t), master_of(t.name))[1] for t in tabs) * args.zoom)
        for tab in tabs:
            circle, master = circle_of(tab), master_of(tab.name)
            parts = tab_parts(local, tab, local_root)
            original = upscaled(pngio.read(frames / tab.folder / "f0.png"), master)
            shots = [("original", original), ("idle", parts[f"plate.{tab.name}"]), ("hover", parts[f"plate.{tab.name}_hover"]), ("pressed", parts[f"plate.{tab.name}_pressed"])]
            margin = margin_of(circle, master)
            size = (master[0] + 2 * margin[0], master[1] + 2 * margin[1])
            cells = []
            for tag, image in shots:
                path = work / f"{tab.name}-{tag}.png"
                pngio.write(path, staged(image, circle, master))
                subprocess.run(["magick", str(path), "-filter", "point" if tag == "original" else "Lanczos", "-resize", f"{size[0] * args.zoom}x{size[1] * args.zoom}!", "-background", "#202020", "-gravity", "center",
                                "-extent", f"{cell[0]}x{cell[1]}", str(path)], check=True)
                cells.append(path)
            row = work / f"{tab.name}-row.png"
            subprocess.run(["magick", *cells, "+append", "-font", LABEL_FONT, "-fill", "white", "-undercolor", "#00000099", "-pointsize", "16", "-gravity", "southwest", "-annotate", "+4+2", f"{tab.name} (art {tab.art})", str(row)], check=True)
            rows.append(row)
        per = max(1, args.columns)
        grid = []
        for k in range(0, len(rows), per):
            line = work / f"line-{k}.png"
            subprocess.run(["magick", *rows[k:k + per], "+append", "-background", "#202020", "-extent", f"{cell[0] * 4 * per}x{cell[1]}", str(line)], check=True)
            grid.append(line)
        sheet = work / "sheet.png"
        subprocess.run(["magick", *grid, "-background", "#202020", "-append", str(sheet)], check=True)
        head = work / "head.png"
        caption = f"{args.title}: ORIGINAL idle (nearest cells, uncut) | NEW part idle | hover | pressed (pack frames, analytic round alpha, run-time shadow)"
        subprocess.run(["magick", "-size", f"{cell[0] * 4 * per}x40", "xc:#202020", "-font", LABEL_FONT, "-fill", "white", "-pointsize", "22", "-gravity", "west", "-annotate", "+10+0", caption, str(head)], check=True)
        subprocess.run(["magick", str(head), str(sheet), "-append", str(args.out)], check=True)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    print(f"SCHOOL KIT sheet PASS: {args.out}")
    return 0


def self_test() -> int:
    """The unit tests, run as the package module (they import this tool relatively, so not in this process when it runs as a script)."""
    code = subprocess.run([sys.executable, "-B", "-m", "unittest", "tools.steamwoven_ui.sheet.test_school_kit"], cwd=UI_TOOLS.parents[1]).returncode
    print("SCHOOL KIT self-test " + ("PASS" if code == 0 else "FAIL"))
    return 0 if code == 0 else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "check", "sheet", "codex-inbox", "codex-place"):
        s = sub.add_parser(name)
        s.add_argument("--only")
        s.add_argument("--local-root", type=Path, default=None)
        if name == "codex-inbox":
            s.add_argument("--stage", choices=("idle", "states"), required=True)
        if name in ("codex-inbox", "codex-place"):
            s.add_argument("--frames", type=Path)
        if name == "build":
            s.add_argument("--out", type=Path)
            s.add_argument("--dry-run", action="store_true")
        if name == "sheet":
            s.add_argument("--out", type=Path, required=True)
            s.add_argument("--zoom", type=int, default=3)
            s.add_argument("--columns", type=int, default=2)
            s.add_argument("--frames", type=Path)
            s.add_argument("--title", default="ARC-UI-3204, college tabs and skill-school buttons")
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    try:
        if args.command == "self-test":
            return self_test()
        args.local_root = args.local_root or prompt_library.default_local_root()
        return {"build": cmd_build, "check": cmd_check, "sheet": cmd_sheet, "codex-inbox": cmd_codex_inbox, "codex-place": cmd_codex_place}[args.command](args)
    except (SchoolError, button_kit.ButtonError, pngio.PngError, OSError, ValueError, subprocess.CalledProcessError) as error:
        print(f"SCHOOL KIT FAIL: {error}")
        return 2


if __name__ == "__main__":
    sys.exit(main())
