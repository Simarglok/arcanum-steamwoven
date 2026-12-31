"""ARC-DEV-2454: validator of the Steamwoven kit manifest `tools/steamwoven_ui/kit.json` (TRD SWI-KIT-1..3, SWI-VER-2).

    python3 -B tools/steamwoven_ui/kit/kit_check.py [--manifest PATH] [--census-tsv PATH] [--census-md PATH] [--no-census] [--masters DIR | --no-masters]

Checks the manifest alone (unique ids, known kinds including the strip's end cap `cap`, master sizes that are multiples of 6, layers that
name existing parts and make no cycle, known windows, kind rules of the 4:3 composition) and, unless `--no-census`, against the census of
docs/ui: every census art is the source of exactly one part or is listed as excluded, each part says what its census rows say (kind, batch, size, windows, frames), and every window is known and every window that draws art is used. The manifest holds
no pixels: only the fields of the schema below, short text and numbers.

Masters on disk (ARC-UI-2483): unless `--no-masters`, every part with status master or baked whose file is in the masters folder (default `local/steamwoven-ui/masters`
of the main checkout, `--masters DIR` names another) must carry its transparency in the alpha channel alone: a pixel with alpha above 0 that has the colour of the generation
ground (magenta: red and blue both above 100 and the smaller of them 90 above green; on the outer two lines of the master also the darker violet blends: both above 30 and 40 above green) is a leaked key colour and fails. A master missing from the folder is counted, not failed (the
masters are local files); a folder that does not exist skips the check and says so.

Socketed parts (ARC-DEV-4214, `socket_check.py`): in the same folder every face that stands in a socket must have its alpha centred on that socket and no light or dark fringe on its alpha edge; each failing face is a line with its id, state and number.

Window backgrounds (ARC-UI-4407, `painted_controls.py`, TRD SWI-VER-12): no window background of the folder may have a control, a lens or socket ring or another brass fitting painted in. That check runs in the private venv of `schematic.py`
when the folder holds a window background; one that cannot run is a failure.

Lens rings (ARC-UI-4795, `ring_centre.py`, TRD SWI-VER-11): the painted circle of `hardware.lens_ring` and `hardware.lens_ring_filled` is centred in the picture, in the masters, `masters/steps/<step>/` and the baked steps.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.kit import census as census_mod  # noqa: E402

MANIFEST = Path(__file__).resolve().parents[1] / "kit.json"
SCHEMA = 1

# The asset kit's kinds (TRD "Asset kit"): `board` is the strip art (2880 px wide), `backdrop` a window background (inside the 2880 x 1440
# zone) or a full-screen plate (2880 x 2160), `cap` the end cap of a strip.
KINDS = ("material", "board", "backdrop", "cap", "hardware", "plate", "glyph", "state", "sheet", "grid", "picture", "gauge", "decor", "cursor", "fixture")
STRIP_ANCHORS = ("top-strip", "bottom-strip")
CAP_ANCHORS = ("top-strip-left-end", "top-strip-right-end", "bottom-strip-left-end", "bottom-strip-right-end")
ANCHORS = STRIP_ANCHORS + CAP_ANCHORS + ("window-edge", "zone", "composition", "world", "overlay", "cursor", "window", "none")
STATES = ("idle", "hover", "pressed", "disabled")
STATUSES = ("planned", "not-made", "generated", "master", "baked")  # not-made: no kit picture is made for it, the reason is its row in docs/ui/steamwoven-kit-not-made.tsv (production_check.py)
FAMILIES = ("BOARD", "BD-A", "BD-B", "BD-C", "BD-D", "BD-E", "BD-F", "BD-G", "BD-H")
BATCHES = ("B-BOARD", "BD-A", "BD-B", "BD-C", "BD-D", "BD-E", "BD-F", "BD-G", "BD-H", "B-HARDWARE", "B-BUTTONS", "B-GAUGES",
           "B-ICONS-SPELL", "B-ICONS", "B-SCHEMATIC", "B-CURSORS")
SIZE_BASES = ("units", "provisional", "open", "placed", "rule")  # rule: a new part whose size its tool fixes (the highlighted map markers, ARC-UI-3350), checked against its master file; placed: a new part whose size is the original's place of the element it stands for (a fixture, ARC-UI-3098)
EXCLUDED_REASONS = ("font", "out-of-scope", "unused")
GRID = 6  # SWI-LAY-7: every master length is a multiple of 6 px
COMPOSITION = (2880, 2160)  # master px of the centred 4:3 composition
ZONE = (2880, 1440)  # the window zone
STRIP_HEIGHTS = (150, 570)  # top, bottom strip: 41 and 159 units on the 6 px grid (TRD open question "Strip master heights")

# A face that is larger than its art by this many units on every side: the original's list tab ring (art 6) runs over its art's edge (ARC-UI-5956).
REACH_UNITS = {"plate.bgrn_but": 1}
PART_KEYS = ("id", "kind", "size", "size_basis", "anchor", "layers", "states", "used_by", "source_arts", "family", "batch", "provenance",
             "status", "frames", "note")
OPTIONAL_PART_KEYS = ("note",)
TOP_KEYS = ("schema", "windows", "parts", "excluded")
WINDOW_KEYS = ("name", "anchor")
ID_PATTERN = re.compile(r"^[a-z]+\.[a-z0-9_]+(-[a-z0-9_]+)?$")
SOURCE_PATTERN = re.compile(r"^(\d+|file:[A-Za-z0-9_.-]+)$")
NEW_PART_KINDS = ("cap", "material", "backdrop", "grid", "decor", "hardware", "plate", "glyph", "state", "fixture")  # parts no original art feeds (TRD asset kit, SWI-LAY-12, SWI-LAY-16; the shared button plate and the button glyphs, ARC-UI-3058; the lit faces' pressed overlays, ARC-UI-2482; the fixtures, ARC-UI-3098; the reading window's bare desk, which the original paints into every sheet, ARC-UI-2931)
CAP_ID = re.compile(r"^cap\.(top|bottom)_strip_(left|right)$")
WINDOW_ID = re.compile(r"^[HGM]\d\d$")
BASE64_RUN = re.compile(r"[A-Za-z0-9+/]{40,}={0,2}")  # 40 characters with no space: an encoded blob, not a note
MAX_TEXT = 240  # a longer string is not an identifier or a note: it could carry pixels


def snap(units: int) -> int:
    """Original units -> master px on the 6 px grid (units x 3.6, halves up): 800 x 600 units are the 2880 x 2160 composition."""
    return GRID * ((6 * units + 5) // 10)


def _is_int(value: object) -> bool:
    return isinstance(value, int) and not isinstance(value, bool)


def _text_errors(where: str, value: object, errors: list[str]) -> None:
    """AC4: no pixels, so no long strings and no data URIs anywhere in the manifest."""
    if isinstance(value, str):
        if len(value) > MAX_TEXT or value.startswith("data:") or BASE64_RUN.search(value):
            errors.append(f"{where}: text of {len(value)} characters looks like data, not an identifier or a note")
    elif isinstance(value, dict):
        for key, item in value.items():
            _text_errors(f"{where}.{key}", item, errors)
    elif isinstance(value, list):
        for index, item in enumerate(value):
            _text_errors(f"{where}[{index}]", item, errors)


def check_manifest(manifest: object, arts: list[census_mod.CensusArt] | None = None,
                   windows: list[census_mod.CensusWindow] | None = None) -> list[str]:
    """All problems of a manifest (empty = valid). `arts` and `windows` switch on the census checks."""
    errors: list[str] = []
    if not isinstance(manifest, dict):
        return ["manifest: not an object"]
    for key in manifest:
        if key not in TOP_KEYS:
            errors.append(f"manifest: unknown key {key!r}")
    for key in TOP_KEYS:
        if key not in manifest:
            errors.append(f"manifest: missing key {key!r}")
    if not _is_int(manifest.get("schema")) or manifest["schema"] != SCHEMA:
        errors.append(f"manifest: schema must be {SCHEMA}")
    _text_errors("manifest", manifest, errors)

    window_table = manifest.get("windows")
    known_windows: set[str] = set()
    if not isinstance(window_table, dict):
        errors.append("windows: not an object")
    else:
        for ident, row in window_table.items():
            known_windows.add(ident)
            if not WINDOW_ID.match(ident):
                errors.append(f"windows.{ident}: not a window id (H01, G01, M01 form)")
            if not isinstance(row, dict) or set(row) != set(WINDOW_KEYS) or not all(isinstance(row[k], str) and row[k] for k in WINDOW_KEYS):
                errors.append(f"windows.{ident}: needs exactly the non-empty text fields {list(WINDOW_KEYS)}")
            elif row["anchor"] not in ANCHORS:
                errors.append(f"windows.{ident}: unknown anchor {row['anchor']!r}")

    parts = manifest.get("parts")
    if not isinstance(parts, list):
        errors.append("parts: not a list")
        parts = []
    by_id: dict[str, dict] = {}
    for index, part in enumerate(parts):
        where = f"parts[{index}]"
        if not isinstance(part, dict):
            errors.append(f"{where}: not an object")
            continue
        ident = part.get("id")
        where = f"part {ident!r}" if isinstance(ident, str) else where
        _check_part(part, where, known_windows, errors)
        if isinstance(ident, str):
            if ident in by_id:
                errors.append(f"{where}: duplicate id")
            else:
                by_id[ident] = part
    _check_layers(by_id, errors)

    sources: dict[str, str] = {}
    for ident, part in by_id.items():
        for art in part.get("source_arts", []) if isinstance(part.get("source_arts"), list) else []:
            if isinstance(art, str):
                if art in sources:
                    errors.append(f"source art {art}: feeds both {sources[art]} and {ident} (one art is one part, SWI-KIT-3)")
                sources[art] = ident

    excluded = manifest.get("excluded")
    excluded_ids: dict[str, str] = {}
    if not isinstance(excluded, dict):
        errors.append("excluded: not an object")
    else:
        for reason, items in excluded.items():
            if reason not in EXCLUDED_REASONS:
                errors.append(f"excluded: unknown reason {reason!r}")
            if not isinstance(items, list) or not all(isinstance(i, str) and SOURCE_PATTERN.match(i) for i in items):
                errors.append(f"excluded.{reason}: not a list of art identifiers")
                continue
            for art in items:
                if art in sources:
                    errors.append(f"art {art}: excluded ({reason}) and also the source of {sources[art]}")
                if art in excluded_ids:
                    errors.append(f"art {art}: excluded twice")
                excluded_ids[art] = reason
    if arts is not None:
        _check_census_arts(arts, sources, excluded_ids, errors)
        _check_parts_against_census(arts, by_id, errors)
    if windows is not None:
        _check_census_windows(windows, window_table if isinstance(window_table, dict) else {}, by_id, errors)
    return errors


def _check_part(part: dict, where: str, known_windows: set[str], errors: list[str]) -> None:
    for key in part:
        if key not in PART_KEYS:
            errors.append(f"{where}: unknown key {key!r}")
    for key in PART_KEYS:
        if key not in part and key not in OPTIONAL_PART_KEYS:
            errors.append(f"{where}: missing key {key!r}")
    ident, kind = part.get("id"), part.get("kind")
    if not isinstance(ident, str) or not ID_PATTERN.match(ident):
        errors.append(f"{where}: id must look like kind.name (lower case, digits, underscore)")
    elif isinstance(kind, str) and not ident.startswith(kind + "."):
        errors.append(f"{where}: id must start with its kind {kind!r}")
    if kind not in KINDS:
        errors.append(f"{where}: unknown kind {kind!r}")

    size, basis, anchor = part.get("size"), part.get("size_basis"), part.get("anchor")
    if basis not in SIZE_BASES:
        errors.append(f"{where}: size_basis must be one of {list(SIZE_BASES)}")
    sources_list = part.get("source_arts")
    fed = isinstance(sources_list, list) and bool(sources_list)
    if basis == "open" and fed:
        errors.append(f"{where}: a part made from original art has a size from the census, not an open one")
    elif basis in ("units", "provisional") and isinstance(sources_list, list) and not fed:
        errors.append(f"{where}: a new part (no source art) has an open size until its batch fixes it")
    elif basis == "placed" and (fed or kind not in ("grid", "fixture")):
        errors.append(f"{where}: only a grid or a fixture with no source art takes the size of its place in the original")
    elif basis == "rule" and fed:
        errors.append(f"{where}: a part made from original art has a size from the census, not a rule size")
    if basis == "provisional" and kind != "board":
        errors.append(f"{where}: only the strips' heights are provisional (open question of the TRD)")
    if basis == "open":
        if size is not None:
            errors.append(f"{where}: an open size must be null (the batch issue fixes it)")
    elif not (isinstance(size, list) and len(size) == 2 and all(_is_int(v) for v in size)):
        errors.append(f"{where}: size must be [width, height] in master px")
    else:
        for value, axis in zip(size, "wh"):
            if value <= 0 or value % GRID:
                errors.append(f"{where}: master {axis} {value} is not a positive multiple of {GRID} (SWI-LAY-7, SWI-KIT-2)")
        if size[0] > COMPOSITION[0] or size[1] > COMPOSITION[1]:
            errors.append(f"{where}: master {size[0]} x {size[1]} is larger than the composition {COMPOSITION[0]} x {COMPOSITION[1]}")
        elif kind == "backdrop" and not (size[1] <= ZONE[1] or list(size) == list(COMPOSITION)):
            errors.append(f"{where}: a backdrop is a window background (inside {ZONE[0]} x {ZONE[1]}) or a plate of exactly "
                          f"{COMPOSITION[0]} x {COMPOSITION[1]}")
        if kind == "board" and size[0] != COMPOSITION[0]:
            errors.append(f"{where}: a strip's art is {COMPOSITION[0]} px wide (no full-width board)")
        elif kind == "board" and size[1] not in (STRIP_HEIGHTS[0], STRIP_HEIGHTS[1]):
            errors.append(f"{where}: a strip is {STRIP_HEIGHTS[0]} (top) or {STRIP_HEIGHTS[1]} (bottom) px high (the grid choice of #2927)")
        elif kind == "board" and size[1] != STRIP_HEIGHTS[anchor == "bottom-strip"]:
            errors.append(f"{where}: the {anchor} art is {STRIP_HEIGHTS[anchor == 'bottom-strip']} px high")

    anchor = part.get("anchor")
    if anchor not in ANCHORS:
        errors.append(f"{where}: unknown anchor {anchor!r}")
    elif kind == "cap" and anchor not in CAP_ANCHORS:
        errors.append(f"{where}: a cap stands at a strip's end ({list(CAP_ANCHORS)})")
    elif kind == "board" and anchor not in STRIP_ANCHORS:
        errors.append(f"{where}: a strip's art anchors to the top or bottom strip")
    elif kind == "backdrop" and isinstance(size, list) and len(size) == 2 and anchor != ("composition" if list(size) == list(COMPOSITION)
                                                                                         else "zone"):
        errors.append(f"{where}: a full-screen plate anchors to the composition and a window background to the zone")
    elif anchor in CAP_ANCHORS and kind != "cap":
        errors.append(f"{where}: only a cap takes a strip-end anchor")

    for key in ("layers", "states", "used_by", "source_arts"):
        value = part.get(key)
        if not isinstance(value, list) or not all(isinstance(v, str) for v in value):
            errors.append(f"{where}: {key} must be a list of text")
        elif len(set(value)) != len(value):
            errors.append(f"{where}: {key} has a duplicate")
    states = part.get("states")
    if isinstance(states, list):
        for state in states:
            if state not in STATES:
                errors.append(f"{where}: unknown state {state!r}")
    used_by = part.get("used_by")
    if isinstance(used_by, list) and all(isinstance(w, str) for w in used_by):
        for window in used_by:
            if window not in known_windows:
                errors.append(f"{where}: used by unknown window {window!r}")
    sources = part.get("source_arts")
    if isinstance(sources, list):
        for art in sources:
            if isinstance(art, str) and not SOURCE_PATTERN.match(art):
                errors.append(f"{where}: source art {art!r} is not an art number or file:NAME identifier")
        if kind == "cap" and sources:
            errors.append(f"{where}: an end cap is new and has no source art")
        if not sources and kind not in NEW_PART_KINDS:
            errors.append(f"{where}: a part with no source art must be a new part ({list(NEW_PART_KINDS)}), not a {kind}")
    if kind == "cap" and isinstance(ident, str):
        match = CAP_ID.match(ident)
        if not match:
            errors.append(f"{where}: a cap id is cap.top_strip_left, cap.top_strip_right, cap.bottom_strip_left or cap.bottom_strip_right")
        else:
            strip, side = match.groups()
            if anchor != f"{strip}-strip-{side}-end":
                errors.append(f"{where}: anchor must be {strip}-strip-{side}-end to match its id")
            if used_by != ["H01" if strip == "top" else "H02"]:
                errors.append(f"{where}: a {strip} strip cap is used by the {'H01' if strip == 'top' else 'H02'} strip window alone")

    family, batch = part.get("family"), part.get("batch")
    if family is not None and family not in FAMILIES:
        errors.append(f"{where}: unknown family {family!r}")
    if batch is None:
        if kind != "material":
            errors.append(f"{where}: only a material (the material sheet of #2455) has no batch")
    elif batch not in BATCHES:
        errors.append(f"{where}: unknown batch {batch!r}")

    status, provenance = part.get("status"), part.get("provenance")
    if status not in STATUSES:
        errors.append(f"{where}: status must be one of {list(STATUSES)}")
    elif status in ("planned", "not-made") and provenance is not None:
        errors.append(f"{where}: a planned part has no provenance record yet")
    elif status not in ("planned", "not-made") and not (isinstance(provenance, str) and provenance):
        errors.append(f"{where}: a {status} part needs its provenance record id (SWI-GEN-6)")
    if provenance is not None and not isinstance(provenance, str):
        errors.append(f"{where}: provenance must be a record id or null")

    frames = part.get("frames")
    if not (_is_int(frames) and frames >= 1):
        errors.append(f"{where}: frames must be a whole number >= 1 (the original art's frame count; 1 for a new part)")
    if "note" in part and not isinstance(part["note"], str):
        errors.append(f"{where}: note must be text")


def _check_layers(by_id: dict[str, dict], errors: list[str]) -> None:
    for ident, part in by_id.items():
        layers = part.get("layers")
        if not isinstance(layers, list):
            continue
        for layer in layers:
            if not isinstance(layer, str):
                continue  # reported by the list-of-text check of the part
            if layer == ident:
                errors.append(f"part {ident!r}: lists itself as a layer")
            elif layer not in by_id:
                errors.append(f"part {ident!r}: layer {layer!r} names no part")
    # A layer chain must end: depth-first search over the layer graph.
    edges = {ident: [layer for layer in part.get("layers", []) if isinstance(layer, str) and layer in by_id and layer != ident]
             if isinstance(part.get("layers"), list) else [] for ident, part in by_id.items()}
    state: dict[str, int] = {}  # 1 on the current path, 2 finished; iterative, so a long chain cannot exhaust the stack
    for root in edges:
        if root in state:
            continue
        state[root] = 1
        stack = [(root, iter(edges[root]))]
        while stack:
            ident, children = stack[-1]
            child = next(children, None)
            if child is None:
                state[ident] = 2
                stack.pop()
            elif state.get(child) == 1:
                errors.append(f"part {ident!r}: the layers make a cycle (through {child!r})")
            elif child not in state:
                state[child] = 1
                stack.append((child, iter(edges[child])))


def _check_census_arts(arts: list[census_mod.CensusArt], sources: dict[str, str], excluded: dict[str, str], errors: list[str]) -> None:
    census_ids = set()
    for art in arts:
        census_ids.add(art.ident)
        reason = census_mod.excluded_reason(art)
        if reason is None:
            if art.ident not in sources:
                errors.append(f"census art {art.ident} ({art.name}): not mapped to any part")
        elif excluded.get(art.ident) != reason:
            errors.append(f"census art {art.ident} ({art.name}): must be excluded as {reason!r}, found {excluded.get(art.ident)!r}")
    for art in list(sources) + list(excluded):
        if art not in census_ids:
            errors.append(f"art {art}: not in the census")


def _check_parts_against_census(arts: list[census_mod.CensusArt], by_id: dict[str, dict], errors: list[str]) -> None:
    """A part made from original art says what its census rows say: kind, batch, size on the grid, windows and frames."""
    rows = {art.ident: art for art in arts}
    for ident, part in by_id.items():
        sources = part.get("source_arts")
        if not isinstance(sources, list) or not sources or not all(isinstance(s, str) and s in rows for s in sources):
            continue  # a new part, or an unknown art (reported elsewhere)
        group = [rows[s] for s in sources]
        where = f"part {ident!r}"
        if part.get("kind") not in {a.kind for a in group}:
            errors.append(f"{where}: kind {part.get('kind')!r} is not the census kind of its arts {sorted({a.kind for a in group})}")
        if part.get("batch") not in {a.batch for a in group}:
            errors.append(f"{where}: batch {part.get('batch')!r} is not the census batch of its arts {sorted({a.batch for a in group})}")
        if len({a.size for a in group}) != 1:
            errors.append(f"{where}: its arts are not one size ({sorted({a.size for a in group})}), so they are not one file")
        else:
            width, height = (side + 2 * REACH_UNITS.get(ident, 0) for side in group[0].size)
            expected = [snap(width), snap(height)]
            if part.get("size") != expected:
                errors.append(f"{where}: size {part.get('size')} is not the census size {width} x {height} units as {expected} px")
        if part.get("used_by") != sorted({w for a in group for w in a.windows}):
            errors.append(f"{where}: used_by {part.get('used_by')} is not the windows of its arts {sorted({w for a in group for w in a.windows})}")
        if part.get("frames") != max(a.frames for a in group):
            errors.append(f"{where}: frames {part.get('frames')} is not the census frame count {max(a.frames for a in group)}")


def _check_census_windows(windows: list[census_mod.CensusWindow], table: dict, by_id: dict[str, dict], errors: list[str]) -> None:
    census_ids = {w.ident for w in windows}
    for ident in sorted(census_ids - set(table)):
        errors.append(f"window {ident}: in the census, not in the manifest")
    for ident in sorted(set(table) - census_ids):
        errors.append(f"window {ident}: in the manifest, not in the census")
    used = {w for part in by_id.values() if isinstance(part.get("used_by"), list) for w in part["used_by"]}
    for window in windows:
        if window.arts > 0 and window.ident not in used:
            errors.append(f"window {window.ident} ({window.name}): draws {window.arts} arts but no part is used by it")


GROUND_MIN = 100   # the key colour of the generation ground (FF00FF) and its blends: red and blue above this ...
GROUND_LEAN = 90   # ... and the smaller of them this far above green (a violet of the art, such as 120 60 140, is art)
RIM = 2            # on the outer RIM lines of a master a dark blend of the ground (45 1 55: violet, red and blue both above green) is a leak as well
RIM_MIN = 30
RIM_LEAN = 40      # (a mauve of the art such as 90 59 89 leans 30 and is art)


OWN_MAGENTA = frozenset({"plate.s_phantasm", "plate.s_phantasm_hover", "plate.s_phantasm_pressed",    # ARC-UI-3204: the college of Phantasm is magenta in the original: so are its hover and pressed faces, drawn from it (ARC-UI-4224) (its idle face is a dark purple whose lightest spots reach the limit, 127 33 124; no generation ground is involved)
                         "glyph.mm_loc"})   # ARC-UI-3207: the place marker's ring is the original's own violet and reaches the master's rim; it is drawn by rule, no generation ground


def ground_pixels(data: bytes | bytearray, width: int | None = None) -> list[int]:
    """The indexes (pixel numbers) of the visible pixels of straight RGBA `data` that have the colour of the generation ground: the strict magenta anywhere, and, when the `width`
    is given, the darker violet blends on the outer `RIM` lines."""
    out = []
    height = len(data) // 4 // width if width else 0
    for i in range(0, len(data), 4):
        if not data[i + 3]:
            continue
        low = min(data[i], data[i + 2])
        if low > GROUND_MIN and low - data[i + 1] > GROUND_LEAN:
            out.append(i // 4)
        elif width and data[i + 3] >= 16 and low > RIM_MIN and low - data[i + 1] > RIM_LEAN:     # (a resampling overshoot at alpha 5 is no pixel anybody sees)
            x, y = (i // 4) % width, (i // 4) // width
            if min(x, y, width - 1 - x, height - 1 - y) < RIM:
                out.append(i // 4)
    return out


def check_masters(manifest: dict, masters: Path) -> tuple[list[str], int, int]:
    """(problems, checked, missing): the masters of the parts that are masters or baked, looked at for a leaked ground colour."""
    from tools.steamwoven_ui.shared import pngio  # noqa: PLC0415
    errors: list[str] = []
    checked = missing = 0
    for part in manifest["parts"]:
        if part.get("status") not in ("master", "baked"):
            continue
        path = masters / f"{part['id']}.png"
        if not path.is_file():
            missing += 1
            continue
        try:
            image = pngio.read(path)
        except Exception as error:  # noqa: BLE001  (a file the PNG reader cannot read is a finding too)
            errors.append(f"{part['id']}: master {path.name} cannot be read: {error}")
            continue
        checked += 1
        if part.get("size_basis") == "rule" and [image.w, image.h] != part.get("size"):
            errors.append(f"{part['id']}: master {path.name} is {image.w} x {image.h} px, the manifest's rule size is {part.get('size')}")
        bad = [] if part["id"] in OWN_MAGENTA else ground_pixels(image.data, image.w)
        if bad:
            first = bad[0]
            errors.append(f"{part['id']}: {len(bad)} visible pixel(s) have the colour of the generation ground (magenta), the first at {first % image.w},{first // image.w}: transparency must be the alpha channel alone")
    return errors, checked, missing


def check_sockets(manifest: dict, masters: Path):
    """ARC-DEV-4214: the centre and the alpha edge of the manifest's socketed parts that are on disk (`socket_check.Report`)."""
    from tools.steamwoven_ui.checks import socket_check  # noqa: PLC0415  (its tools import this module)
    return socket_check.check_folder(masters, {part["id"] for part in manifest["parts"]})


def check_lens_rings(masters: Path):
    """ARC-UI-4795: the painted lens rings of the masters, their step folders and the baked steps (`ring_centre.Report`)."""
    from tools.steamwoven_ui.checks import ring_centre  # noqa: PLC0415
    return ring_centre.check_masters(masters)


def check_backgrounds(masters: Path) -> tuple[int, list[str]]:
    """ARC-UI-4407: (window backgrounds looked at, what is painted into them), by `painted_controls.py` in its private venv. What it could not compare is printed."""
    from tools.steamwoven_ui.checks import painted_controls  # noqa: PLC0415
    from tools.steamwoven_ui.schematics import schematic  # noqa: PLC0415
    count = len(list(masters.glob("backdrop.*.png")))
    if not count:
        return 0, []
    try:
        python = schematic.venv_python()
    except SystemExit as error:
        return count, [f"the check of the window backgrounds did not run: {error}"]
    command = [str(python), "-B", str(Path(painted_controls.__file__).resolve()), "--masters", str(masters)]
    done = subprocess.run(command, capture_output=True, text=True, check=False)
    lines = done.stdout.splitlines()
    for line in lines:
        if " not compared: " in line:
            print(line)
    found = [line for line in lines if line.startswith("backdrop.") and " controls compared, " not in line and "[known, " not in line]
    if done.returncode == 0 or (done.returncode == 1 and found):
        return count, found
    return count, [f"the check of the window backgrounds did not run (exit {done.returncode}): {(done.stderr.strip().splitlines() or lines or ['no output'])[-1]}"]


def load_manifest(path: Path = MANIFEST) -> object:
    with open(path, encoding="utf-8") as handle:
        return json.load(handle)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--manifest", type=Path, default=MANIFEST)
    parser.add_argument("--census-tsv", type=Path, default=census_mod.CENSUS_TSV)
    parser.add_argument("--census-md", type=Path, default=census_mod.CENSUS_MD)
    parser.add_argument("--no-census", action="store_true", help="check the manifest alone")
    parser.add_argument("--masters", type=Path, default=None, help="the masters folder to look at for leaked ground colour (default: local/steamwoven-ui/masters of the main checkout)")
    parser.add_argument("--no-masters", action="store_true", help="skip the look at the masters on disk")
    args = parser.parse_args(argv)
    try:
        manifest = load_manifest(args.manifest)
    except (OSError, ValueError) as error:
        print(f"KIT CHECK FAIL: cannot read {args.manifest}: {error}")
        return 1
    arts = windows = None
    if not args.no_census:
        arts, windows = census_mod.load_arts(args.census_tsv), census_mod.load_windows(args.census_md)
    errors = check_manifest(manifest, arts, windows)
    if errors:
        for line in errors[:60]:
            print(line)
        print(f"KIT CHECK FAIL: {len(errors)} problem(s)" + (" (first 60 shown)" if len(errors) > 60 else ""))
        return 1
    note = ""
    if not args.no_masters:
        masters = args.masters
        if masters is None:
            from tools.steamwoven_ui.shared import fit  # noqa: PLC0415
            masters = fit.default_local_root() / "masters"
        if masters.is_dir():
            problems, checked, absent = check_masters(manifest, masters)
            for line in problems[:60]:
                print(line)
            sockets = check_sockets(manifest, masters)
            for finding in sockets.findings:
                print(finding.line())
            rings = check_lens_rings(masters)
            for finding in rings.findings:
                print(finding.line())
            backgrounds, painted = check_backgrounds(masters)
            for line in painted[:60]:
                print(line)
            failed = []
            if problems:
                failed.append(f"{len(problems)} master(s) with a leaked ground colour" + (" (first 60 shown)" if len(problems) > 60 else ""))
            if sockets.findings:
                failed.append(f"{len(sockets.findings)} centring or edge finding(s) on {len({f.part for f in sockets.findings})} socketed part(s)")
            if rings.findings:
                failed.append(f"{len(rings.findings)} lens ring picture(s) not centred")
            if painted:
                failed.append(f"{len(painted)} finding(s) of something painted into a window background" + (" (first 60 shown)" if len(painted) > 60 else ""))
            if failed:
                print("KIT CHECK FAIL: " + "; ".join(failed))
                return 1
            note = (f", masters {checked} looked at for ground colour ({absent} not on disk), "
                    f"{sockets.parts} socketed parts ({sockets.faces} faces) centred with clean edges, "
                    f"{rings.pictures} lens ring pictures centred, {backgrounds} window backgrounds with no control or hardware painted in")
        else:
            note = f", masters folder {masters} not found: ground colour not checked, centring and edges not checked, backgrounds not checked"
    parts = manifest["parts"]
    kinds: dict[str, int] = {}
    for part in parts:
        kinds[part["kind"]] = kinds.get(part["kind"], 0) + 1
    print("KIT CHECK PASS: " + f"{len(parts)} parts (" + ", ".join(f"{k} {n}" for k, n in sorted(kinds.items())) + f"), "
          f"{len(manifest['windows'])} windows" + ("" if args.no_census else f", census {len(arts)} arts mapped") + note)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
