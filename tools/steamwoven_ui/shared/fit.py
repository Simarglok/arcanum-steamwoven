"""ARC-DEV-2459: the fit tool of the Steamwoven kit (TRD SWI-GEN-4, SWI-KIT-2, SWI-KIT-4, SWI-VER-3): a generated image -> the kit master of a manifest part.

    python3 -B tools/steamwoven_ui/shared/fit.py fit PART_ID (--batch B --prompt ID | --source FILE [--provenance FILE | --no-provenance]) [--size WxH] [--crop X,Y,W,H]
                                             [--key none|border|#RRGGBB] [--material wood,brass] [--lock-strength S] [--lock-reach DE] [--force-lock] [--min-speck N] [--soft-shadow] [--halo-limits MEAN,P95]
                                             [--despill] [--date D] [--local-root DIR] [--masters DIR] [--replace] [--dry-run] [--json]
    python3 -B tools/steamwoven_ui/shared/fit.py self-test

`--dry-run` does the whole fit and prints the report and the plan; it writes nothing (run it first). Standard library only (`pngio.py`); the same inputs give the same bytes.

The steps (each is a function below):
  1. size: the part's master size is the manifest's (`kit.json`; a part with an open size takes `--size`), sides multiples of 6 px (SWI-KIT-2). The source is cropped
     (`--crop`, source pixels) or, without it, must have the master's aspect within 1 % (SWI-GEN-8); a master size above the generator's budget is reached here.
  2. alpha: a source with real alpha keeps it (alpha at most 3 or at least 252 is first made 0 or 255: a nearly opaque pixel is art, not an edge). `--key border` keys a flat
     background (its colour is the median of the border, its spread must be small), `--key #RRGGBB` keys that colour (the border must be that colour: a part that touches the
     border cannot be keyed); the keyed edge zone (2 source px around the background, and what is still close to its colour) takes the colour of the nearest interior pixels
     and its alpha is the share of the way from the background to them.
  3. edge decontamination: a pixel with partial alpha whose colour is more than `KEEP_DE` (CIE76) away from the mean of the nearest opaque pixels takes that mean,
     so no colour of the generator's background stays in the edge; a fully transparent pixel is stored as 0 0 0 0 (as the bake does).
  4. resample: premultiplied alpha, linear light; area average down, Catmull-Rom up (per axis); the alpha is clamped (no ringing outside 0..1).
  5. alpha clean-up: alpha at most `ALPHA_LOW` becomes 0, at least `ALPHA_HIGH` 255; a connected group of non-transparent pixels smaller than `--min-speck` is removed.
  6. colour lock (`--material`): the low frequencies of the colour are moved to the approved material sheet (SWI-GEN-2, SWI-GEN-11): the pixels are assigned, in blocks,
     to the nearest named material (L*a*b* distance to the mean of its cut-outs in the sheet), the weights are smoothed over a few blocks, and each material's mean L*a*b* is
     moved to the sheet's by a smooth field of additive shifts (`--lock-strength` 0 to 1 scales it), so texture and shape (the high frequencies) stay. A part with a region of a colour the sheet has no material for (a plate's olive dome beside its brass rim, ARC-DEV-3074) takes `--lock-reach DE`: a block whose mean is farther than DE from every named material is left unlocked (zero shift, blended smoothly into its neighbours; the report counts `free_blocks`, at most `LOCK_FREE_MAX_SHARE` of the blocks, else the generation is off-tone); without the option every block is locked, as before. A shift larger than `LOCK_MAX_DE` means a wrong
     generation, not a colour error: the fit stops (`--force-lock` overrides). The sheet must be the approved one (`APPROVED_SHEET_SHA256`).
  7. checks (the gates; a master is written only when every one holds): the size; the halo metric (below), measured on what the steps above made, before the safety net of step 3
     is run again on the master (the final value after it is reported as `halo_final`, it cannot fail by construction); the orphans (at most `ORPHAN_MAX_SHARE` of the edge
     pixels without an opaque pixel in reach: art too faint or thin for a clean edge); a master with at least `MIN_OPAQUE_SHARE` opaque pixels; the high-frequency energy of the lock within `HF_TOLERANCE`.

Despill (`--despill`, ARC-UI-4223), for a keyed cut-out of a thin or textured object, whose edge the halo metric below cannot judge (the texture itself is far from the
nearest interior colour): last, after the safety net, every key-coloured edge pixel takes the hue of the nearest clean opaque art and keeps (half of) its own brightness, a
faint key-coloured haze away from the art is removed, and the dE gate is replaced by the spill gate (`key_spill`, `spill_failures`). "Key-coloured": the key's strong
channels all exceed its weak ones by more than `KEY_TINT_MAX` (magenta: min(R, B) - G), or the pixel is a faint mix: it reads as the art beside it with the key added
(`key_mix`, `_key_coloured`). The edge (`edge_pixels`) is every partly transparent pixel and every opaque one within `EDGE_RADIUS` of a pixel under half alpha. The gate: no
key-coloured edge pixel in the master, at most `SPILL_RING_MAX_SHARE` of the ring of the same width behind the edge strongly key-coloured, and at most `SPILL_INTERIOR_MAX_SHARE` of all opaque
pixels behind the edge strongly key-coloured (the despill never touches those: that is key colour in the art itself, or a bad generation; a small patch deep inside
passes). So the art must not use the key's colour, nor a colour that is mathematically its neighbour plus the key: on a magenta key, copper, leather, rust and reddish wood
beside brass or brown read as spill and are repainted on the edge while the gate passes; give such a part a green key. A faint mix with no clean opaque art connected to it is not seen. A key without a hue (grey, black, white) cannot be despilled. The dE halo numbers stay in the report; the size, empty and texture gates hold as
without it (the texture gate reads the lock, before the despill), and the orphans are counted on the master (the haze is gone by then). The colour is the keyed one; a source with real alpha takes `--key #RRGGBB` as the colour to remove. Without `--despill` nothing here runs. Another tool
calls `despill(image, colour)` and then `spill_failures(key_spill(image, colour))` on its own cut-out (RGBA `pngio.Image`, alpha 0 where there is no art; alpha
`ALPHA_HIGH` and more counts as the clean art's colour).

The halo metric (`edge_halo`): in the semi-transparent edge band (alpha 1..254) the mean CIE76 colour difference to the mean of the nearest opaque pixels (the first
ring, up to `EDGE_RADIUS`, that holds any) must be at most `HALO_MEAN_DE` and its 95th percentile at most `HALO_P95_DE`; a band pixel with no opaque pixel in reach is an
orphan and is counted and reported, not measured. For a keyed source (ARC-DEV-3073) only the part of the difference that points to the key colour counts: a band
pixel whose colour moved less than `MATTE_DIRECTION` of its difference toward the key is rim shading (a bevelled rim, a thin light edge: darker or lighter by design),
reported as `rim_pixels` and counted as 0, provided its colour lies within `RIM_PALETTE_DE` of a shade or tint ramp of the interior colour `RIM_DEEP` px inside (ARC-DEV-5158: a fringe of another colour, e.g. dark grey, is counted whole); the undirected numbers stay in `raw_mean_de` / `raw_p95_de`. A source with real alpha has no key colour and is judged undirected. The high-frequency energy (`hf_energy`) is the standard deviation of a plane minus its 7 x 7 box blur over the interior opaque
pixels, for L*, a* and b* (an additive shift of the means, which is what the lock is, leaves it unchanged; the sRGB bytes would change its size with the brightness), on the whole image up to 1.5 MP and on four 512 x 512 windows beyond.

Outputs: the master `<masters>/<part id>.png` (default `local/steamwoven-ui/masters`, the one the bake reads) and the provenance record
`<local root>/provenance/fit/<part id>.json` (SWI-GEN-6: the generator record of the source, the source hash and crop, the keying and the lock with the sheet hash, the
metrics, the master hash); the record id `fit:<part id>` is what the manifest's `provenance` field of the part names when its batch sets the part's status to `master`.
Exit 0 = fitted (or dry-run fine), 1 = a gate failed, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import datetime
import functools
import hashlib
import json
import math
import os
import re
import sys
from array import array
from itertools import repeat
from operator import add, itemgetter, mul
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.kit import kit_guard
from tools.steamwoven_ui.shared import pngio, tone_check

UI_TOOLS = Path(__file__).resolve().parents[1]
MANIFEST = UI_TOOLS / "kit.json"
TOOL_VERSION = 1
GRID = 6
APPROVED_SHEET_SHA256 = "4d5fb9c01fcec386d13a55a7deb133d99c86c93dd693dc23e9a8140ea555ab06"  # TRD SWI-GEN-11
ASPECT_TOLERANCE = 0.01          # SWI-GEN-8
ALPHA_LOW, ALPHA_HIGH = 3, 252   # alpha at most / at least becomes 0 / 255
MIN_SPECK = 24                   # px: a group of non-transparent pixels smaller than this is removed
EDGE_RADIUS = 4                  # px: reach of the nearest-opaque search at the master
SOURCE_EDGE_RADIUS = 6           # px: the same at the source
KEEP_DE = 3.0                    # a band pixel closer than this to the interior colour keeps its colour
HALO_MEAN_DE = 3.0               # gate: mean CIE76 of the edge band
HALO_P95_DE = 6.0                # gate: 95th percentile
RIM_PALETTE_DE = 6.0             # ARC-DEV-5158: a rim-shading band pixel farther than this from the shade/tint ramps of the part's own interior colours is a fringe (counted whole)
RIM_DEEP = 5                     # px: the first ring radius of the palette anchor (past a 1-2 px fringe and the edge band)
MATTE_DIRECTION = 0.7            # a band pixel counts as matte halo when at least this share of its colour difference points to the matte (key) colour
HALO_OVERRIDE_MAX = (20.0, 45.0)   # the largest halo override --halo-limits accepts (MEAN, P95)
HF_TOLERANCE = 0.10              # gate: high-frequency energy kept within 10 %
HF_FLOOR = 0.25                  # grey levels: a change below this is no change (a flat part has no energy to compare by ratio)
HF_RADIUS = 3                    # 7 x 7 box
LOCK_MAX_DE = 15.0               # the largest shift of a material mean the lock accepts
ORPHAN_MAX_SHARE = 0.10          # gate: the share of edge pixels with no opaque pixel in reach
MIN_OPAQUE_SHARE = 0.001         # gate: the master has at least this share of opaque pixels
LOCK_FREE_MAX_SHARE = 0.6        # --lock-reach: at most this share of the blocks may stay unlocked (a dome, not the whole part)
LOCK_BLOCKS = 160                # blocks along the longer side of the lock's field
KEY_SPREAD_MAX = 40.0            # the 99th percentile of the border's distance from its median colour
KEY_LOW_MIN, KEY_SOFT = 6.0, 36.0
KEY_EDGE_ZONE = 2                # px at the source: the width of the mixed edge of a keyed part
WHOLE_IMAGE_PIXELS = 1_500_000   # up to this many pixels the hf check reads the whole image
THIN_ART_MIN = 0.4               # a pixel of a thin part with a smaller share of art takes the interior colour like any edge: its own is mostly key
HAIR = 2                         # the mark of a hair-line in `thin_parts`: a line that is all edge
HAIR_REACH = 6                   # px along a hair-line: its colour is evened over so far to each side ...
HAIR_ACROSS = 3                  # ... and first read from its own pixels this near (across it)
HAIR_PIECE = 12                  # px of clear art that make a line of their own; less is a crumb of a pale one
HAIR_CORE = 0.25                 # the middle of the line: this share of them, the farthest from the key colour
HAIR_ART_MIN = 0.25              # a hair-line pixel with a smaller share of art says too little of its colour
HAIR_SHADE = 0.5                 # the colour is that of this share of its art, the darkest: the shaded side of a drawn wire is what shows on paper
KEY_HUE_MIN = 128                # a key whose channels differ by less has no hue to despill
KEY_TINT_MAX = 6                 # byte levels: more of the key's channel excess than this is key-coloured
KEY_LEAN_SHARE = 0.08            # of the brightest channel: how far below zero the tint of a possible faint mix may be
KEY_MIX_MIN = 0.06               # a faint mix holds at least this much of the key colour ...
KEY_MIX_RESIDUAL = 20.0          # ... and is this close (RGB distance) to "the art beside it, brighter or darker, plus that much key"
DESPILL_ROUNDS = 16              # a bound only: the pilot's objects settle in a few
HAZE_ALPHA = 48                  # a key-coloured pixel fainter than this, with no opaque art in reach, is removed by the despill
SPILL_RING_MAX_SHARE = 0.05      # gate (--despill): the share of the ring behind the edge that may be key-coloured (noise of dark and grey art; a 1 px fringe is a quarter)
SPILL_INTERIOR_MAX_SHARE = 0.02  # gate (--despill): the share of opaque pixels behind the edge that may be key-coloured

LIMITS = {"halo_mean_de": HALO_MEAN_DE, "halo_p95_de": HALO_P95_DE, "hf_tolerance": HF_TOLERANCE, "keep_de": KEEP_DE, "lock_max_de": LOCK_MAX_DE,
          "edge_radius": EDGE_RADIUS, "orphan_max_share": ORPHAN_MAX_SHARE, "min_opaque_share": MIN_OPAQUE_SHARE, "alpha_low": ALPHA_LOW, "alpha_high": ALPHA_HIGH, "min_speck": MIN_SPECK, "aspect_tolerance": ASPECT_TOLERANCE}

ID_PATTERN = re.compile(r"^[A-Za-z0-9_-][A-Za-z0-9_.-]*(/[A-Za-z0-9_-][A-Za-z0-9_.-]*)*$")


# The top strip's masters have one writer, top_strip_build.py (ARC-UI-3189): fit refuses them and the older strip builders pass them by.
# The bottom strip's board, slot frame and columns (ARC-UI-5836), its brackets, dial with the lamps under the slots, lamp, wires and four round buttons (ARC-UI-5889): part -> its one writer.
MARKER_FACES = ((145, "mmb_chest"), (146, "mmb_note"), (148, "mmb_skull"))     # the marker buttons of the map note (ARC-UI-6170); art 147 has no button there
BOTTOM_STRIP_PARTS = {"hardware.pane_ring": "strip_panes", "board.intbotom": "bottom_strip_build", "hardware.hud_slot": "bottom_strip_build", "hardware.hud_vial": "column_kit", "hardware.hud_vial_r": "column_kit",
                      **{f"hardware.{name}": "strip_details" for name in ("hud_cylinder", "hud_cylinder_r", "hud_dial", "hud_gem", "hud_wires")},
                      **{f"{part}_button{state}": "strip_details" for name in ("combat", "schematics", "skills", "spells")
                         for part, state in ((f"plate.{name}", ""), (f"plate.{name}", "_hover"), (f"plate.{name}", "_pressed"), (f"glyph.{name}", ""))},
                      "plate.hktshoff": "strip_details", "plate.hktshon": "strip_details",
                      "hardware.dialoguewindow": "message_frame_build", "hardware.menu_window": "message_frame_build",     # ARC-UI-5834, ARC-UI-6003: the message window's frame
                      "hardware.privmes_window": "iron_panes", "hardware.multimove_base": "iron_panes",     # ARC-UI-5980
                      **{f"hardware.{name}": "strip_panes" for name in ("mpwt_rot", "skill_rot", "broadcast_rot", "magickweapon_rot")}, "plate.spell_ro": "strip_panes",     # ARC-UI-5803
                      **{f"picture.ammo_icon_{name}": "bar_icons" for name in ("gold", "arrows", "bullets", "charges", "fuel")},     # ARC-UI-5928
                      "board.charcreatebottombar": "menu_socket_build",     # ARC-UI-5997, ARC-UI-6003: the menu screens' strip
                      **{f"plate.sm_rightarrow{state}": "pane_faces" for state in ("", "_hover", "_pressed")},     # ARC-UI-5993
                      **{f"plate.{name}{state}": "marker_faces" for _, name in MARKER_FACES for state in ("", "_pressed")}}     # ARC-UI-6170
# ARC-UI-5869: the ball of the top strip's two round buttons, its pressed part and their ring are made together from the original's picture by top_round_build.py; no other tool writes them.
TOP_ROUND_PARTS = frozenset(("plate.lilgrnbut", "plate.lilgrnbut_pressed", "hardware.hud_top_ring"))
FOLLOWER_FRAME = "hardware.followerframe"
# ARC-UI-5977: the two arrows of the schemes list's scroll bar: part -> its one writer.
SCROLL_ARROWS = {f"plate.{name}{state}": "scroll_arrow_build" for name in ("scrllup", "scrlldwn") for state in ("", "_hover", "_pressed")}
# More parts with one writer, pictures of their own tasks: the sheet tabs' signs (ARC-UI-5961; the domes `plate.char_*_skills` are the round plate and stay fit's), the olive plates (ARC-UI-5981), the small stone buttons
# (ARC-UI-3356), the whole lens rings (ARC-UI-5838) and the cycle buttons' ring (ARC-UI-5976).
SHEET_TAB_SIGNS = {f"{kind}.char_{name}_skills{state}": "sheet_tab_signs" for name in ("common", "tech", "spells") for kind, state in (("glyph", ""), ("plate", "_hover"), ("plate", "_pressed"))}
POINTERS = {f"gauge.{name}": "pointer_build" for name in ("timepnts", "mt_apt", "scrllslidet", "scrllslideb")}     # ARC-UI-6768: small parts drawn as clean shapes
OWN_WRITERS = {**SHEET_TAB_SIGNS, **POINTERS,
               **{f"plate.{name}{state}": "olive_plate" for name in ("oldchar_minus", "oldchar_plus", "followercycleleft", "followercycleright") for state in ("", "_hover", "_pressed")},
               **{f"plate.{name}{state}": "stone_sign" for name in ("spelltech_add", "spelltech_minus", "follow_scroll_up", "follow_scroll_up_off", "follow_scroll_dwn", "follow_scroll_dwn_off",
                                                                    "followerarrow_dwn", "followerarrow_up") for state in ("", "_hover", "_pressed")},
               **{f"plate.magickweapon_butt{state}": "weapon_ring" for state in ("", "_hover", "_pressed")},     # ARC-UI-6256
               "hardware.lens_ring": "lens_ring_build", "hardware.lens_ring_filled": "lens_ring_build", "hardware.cycle_ring": "cycle_ring_build",
               "hardware.texttoggle": "toggle_kit", "hardware.texttoggle_down": "toggle_kit", "hardware.loadwatch": "watch_build",
               **{f"plate.{name}{state}": "map_buttons" for name in ("mapzoombut", "mapwholebut") for state in ("", "_pressed")}}     # ARC-UI-6769
HUD_RING = "hardware.hud_ring"     # ARC-UI-5881: made by hud_ring_build.py
MENU_RING = "hardware.menu_ring"   # ARC-UI-5992: made by menu_ring_build.py
TOP_STRIP_PARTS = frozenset(("board.inttop", "hardware.hud_plate_left", "hardware.hud_plate_right", *(f"hardware.{name}{n}" for name in ("splslt", "sp_plugged") for n in range(1, 6))))
# ARC-UI-5835: the strip's small parts, also with one writer, top_strip_parts.py (it lays the window buttons' frames into the left plate too).
TOP_RIVETS = ("hardware.hud_top_rivet_left", "hardware.hud_top_rivet_shade", "hardware.hud_top_rivet_right")     # ARC-UI-5885: beside the lower right one, hud_top_rivet
TOP_STRIP_SMALL = frozenset(("hardware.hud_top_slot", "hardware.hud_top_infinity", "hardware.hud_top_clock", "hardware.hud_top_hourglass", "hardware.hud_top_rivet", *TOP_RIVETS,
                             *(f"{kind}.{name}_but{state}" for name in ("char", "log", "tmap", "invn", "wmap")
                               for kind, state in (("plate", ""), ("plate", "_hover"), ("plate", "_pressed"), ("glyph", ""), ("glyph", "_lit"))),
                             *(f"state.{name}_on" for name in ("char", "log", "tmap", "invn", "wmap")), *(f"state.{name}_on_pressed" for name in ("log", "tmap", "invn", "wmap"))))
# ARC-UI-5921: the clock window's sky, day and eight nights, is one picture with one writer, clock_fresco.py.
CLOCK_SKY = frozenset(("gauge.clk_timestrip", *(f"gauge.clk_moon{n}" for n in range(1, 9))))


class FitError(Exception):
    """An input cannot be used (exit 2)."""


class GateError(Exception):
    """A gate failed (exit 1); carries the report."""

    def __init__(self, failures: list[str], report: dict) -> None:
        super().__init__("; ".join(failures))
        self.failures, self.report = failures, report


# --- small helpers ---------------------------------------------------------------------------------------------------------------------

def sha256_bytes(blob: bytes) -> str:
    return hashlib.sha256(blob).hexdigest()


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def read_json(path: Path) -> object:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError) as error:
        raise FitError(f"cannot read {path}: {error}") from error


def parse_size(text: str) -> tuple[int, int]:
    match = re.fullmatch(r"(\d+)[x,](\d+)", text)
    if not match:
        raise FitError(f"size {text!r} must look like WxH")
    return int(match.group(1)), int(match.group(2))


def percentile(values: list[float], share: float) -> float:
    if not values:
        return 0.0
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(math.ceil(share * len(ordered))) - 1)]


def lab_of(rgb: tuple[float, float, float]) -> tuple[float, float, float]:
    return tone_check._pixel_lab(*(max(0, min(255, round(v))) for v in rgb))


def delta_e(a: tuple[float, float, float], b: tuple[float, float, float]) -> float:
    return math.sqrt((a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2 + (a[2] - b[2]) ** 2)


def default_local_root() -> Path:
    from tools.steamwoven_ui.codex import prompt_library  # noqa: PLC0415
    return prompt_library.default_local_root()


# --- the manifest part and the master size -----------------------------------------------------------------------------------------------

def find_part(part_id: str, manifest_path: Path = MANIFEST) -> dict:
    if not ID_PATTERN.match(part_id) or ".." in part_id:
        raise FitError(f"part id {part_id!r} is not a valid id")
    manifest = read_json(manifest_path)
    for part in manifest["parts"]:  # type: ignore[index]
        if part["id"] == part_id:
            return part
    raise FitError(f"part {part_id!r} is not in the kit manifest")


def master_size(part: dict, override: tuple[int, int] | None) -> tuple[int, int]:
    size = part.get("size")
    if size is None:
        if override is None:
            raise FitError(f"part {part['id']} has an open size in the manifest; give --size WxH (its batch fixes it)")
        want = override
    else:
        want = (size[0], size[1])
        if override is not None and override != want:
            raise FitError(f"--size {override[0]}x{override[1]} differs from the manifest size {want[0]}x{want[1]} of {part['id']}")
    if want[0] % GRID or want[1] % GRID or want[0] < GRID or want[1] < GRID:
        raise FitError(f"master size {want[0]}x{want[1]} is not a multiple of {GRID} px (SWI-KIT-2)")
    if want[0] * want[1] > pngio.MAX_PIXELS:
        raise FitError(f"master size {want[0]}x{want[1]} is too large")
    return want


def source_rect(src_w: int, src_h: int, want: tuple[int, int], crop: tuple[int, int, int, int] | None) -> tuple[int, int, int, int]:
    if crop is not None:
        x, y, w, h = crop
        if w < 1 or h < 1 or x < 0 or y < 0 or x + w > src_w or y + h > src_h:
            raise FitError(f"crop {x},{y},{w},{h} is outside the {src_w}x{src_h} source")
        rect = crop
    else:
        rect = (0, 0, src_w, src_h)
    if abs((rect[2] / rect[3]) / (want[0] / want[1]) - 1) > ASPECT_TOLERANCE:
        what = f"crop {rect[2]}x{rect[3]}" if crop is not None else f"source {src_w}x{src_h}"
        raise FitError(f"{what} is not the aspect of {want[0]}x{want[1]} within {ASPECT_TOLERANCE:.0%} (SWI-GEN-8); "
                       + ("give another --crop X,Y,W,H" if crop is not None else "give --crop X,Y,W,H"))
    return rect


# --- alpha: keying ---------------------------------------------------------------------------------------------------------------------

def nearest_opaque(data: bytearray, w: int, h: int, x: int, y: int, opaque_min: int, rmax: int, rmin: int = 1) -> tuple[float, float, float] | None:
    """The mean colour of the opaque pixels (alpha >= opaque_min) on the first ring around (x, y) that holds any, up to radius `rmax`."""
    for r in range(rmin, rmax + 1):
        sr = sg = sb = n = 0
        for yy in range(max(0, y - r), min(h - 1, y + r) + 1):
            xs = range(max(0, x - r), min(w - 1, x + r) + 1) if yy in (y - r, y + r) else (x - r, x + r)
            for xx in xs:
                if 0 <= xx < w:
                    o = (yy * w + xx) * 4
                    if data[o + 3] >= opaque_min:
                        sr += data[o]
                        sg += data[o + 1]
                        sb += data[o + 2]
                        n += 1
        if n:
            return sr / n, sg / n, sb / n
    return None


@functools.lru_cache(maxsize=4096)
def ramp_labs(anchor: tuple[int, int, int], steps: int = 24) -> tuple[tuple[float, float, float], ...]:
    """The Lab points of the shade ramp (anchor to black) and the tint ramp (anchor to white) of an anchor colour, cached per rounded anchor."""
    return tuple(lab_of(tuple(a + (end - a) * k / steps for a in anchor)) for end in (0.0, 255.0) for k in range(steps + 1))


def ramp_distance(colour: tuple[float, float, float], anchor: tuple[float, float, float]) -> float:
    """ARC-DEV-5158: the smallest CIE76 distance from `colour` to the shade or tint ramp of the anchor colour."""
    target = lab_of(colour)
    return min(delta_e(target, point) for point in ramp_labs((round(anchor[0]), round(anchor[1]), round(anchor[2]))))


def border_ring(image: pngio.Image) -> list[tuple[int, int, int]]:
    width = max(1, min(image.w, image.h) // 200)
    out = []
    data, w, h = image.data, image.w, image.h
    for y in range(h):
        xs = range(w) if y < width or y >= h - width else list(range(width)) + list(range(w - width, w))
        for x in xs:
            o = (y * w + x) * 4
            out.append((data[o], data[o + 1], data[o + 2]))
    return out


def estimate_background(image: pngio.Image) -> tuple[tuple[int, int, int], float]:
    """The median colour of the border and the 99th percentile of the border's distance from it."""
    ring = border_ring(image)
    median = tuple(sorted(p[c] for p in ring)[len(ring) // 2] for c in range(3))
    spread = percentile([math.dist(p, median) for p in ring], 0.99)
    return median, spread  # type: ignore[return-value]


def parse_key(text: str, image: pngio.Image) -> tuple[tuple[int, int, int], float]:
    if text == "border":
        colour, spread = estimate_background(image)
        if spread > KEY_SPREAD_MAX:
            raise FitError(f"the border is not a flat background (99th percentile {spread:.0f} from its median colour, limit {KEY_SPREAD_MAX:.0f}); "
                           "give --key #RRGGBB or use a source with real alpha")
        return colour, spread
    match = re.fullmatch(r"#([0-9A-Fa-f]{6})", text)
    if not match:
        raise FitError(f"--key {text!r} must be none, border or #RRGGBB")
    colour = tuple(int(match.group(1)[i:i + 2], 16) for i in (0, 2, 4))
    ring = border_ring(image)
    spread = percentile([math.dist(p, colour) for p in ring], 0.99)
    if spread > KEY_SPREAD_MAX:
        raise FitError(f"the border is not the key colour {text} (99th percentile {spread:.0f} from it, limit {KEY_SPREAD_MAX:.0f}); a part that touches the border cannot be keyed")
    return colour, spread  # type: ignore[return-value]


def _edge_zone(w: int, h: int, background: bytearray, radius: int) -> set[int]:
    """The pixels that are not background but lie within `radius` (Chebyshev) of a background pixel that touches a non-background one (4-neighbours)."""
    edge: set[int] = set()
    rows = [bytes(background[y * w:(y + 1) * w]) for y in range(h)]
    flip = re.compile(b"\x01")
    for y in range(h):
        row = rows[y]
        sideways = (int.from_bytes(row[:-1], "big") ^ int.from_bytes(row[1:], "big")).to_bytes(w - 1, "big") if w > 1 else b""
        for m in flip.finditer(sideways):
            x = m.start()
            edge.add(y * w + (x if row[x] else x + 1))
        if y + 1 < h:
            nxt = rows[y + 1]
            down = (int.from_bytes(row, "big") ^ int.from_bytes(nxt, "big")).to_bytes(w, "big")
            for m in flip.finditer(down):
                x = m.start()
                edge.add((y if row[x] else y + 1) * w + x)
    zone: set[int] = set()
    for i in edge:
        y, x = divmod(i, w)
        for yy in range(max(0, y - radius), min(h - 1, y + radius) + 1):
            for xx in range(max(0, x - radius), min(w - 1, x + radius) + 1):
                if not background[yy * w + xx]:
                    zone.add(yy * w + xx)
    return zone


def key_background(image: pngio.Image, colour: tuple[int, int, int], spread: float, thin_parts: bytes | None = None) -> dict:
    """Make the alpha of a flat background (in place). Distance up to `low` from the key colour is background (alpha 0). The edge zone, the pixels within `KEY_EDGE_ZONE`
    of the background and those still close to it (distance below `high`), is a mix of the art and the background: its colour becomes the nearest interior colour (the
    mean of the nearest pixels outside the zone) and its alpha the share of the way from the background to that colour. The rest is opaque art.

    `thin_parts` (one byte a pixel, ARC-UI-6133) marks the art that is mostly edge zone: a line of 5 or 6 px keeps one row of interior, and if that row is its highlight the
    whole line would become highlight. A marked pixel keeps its own colour with the key taken out of it (`key_mix`), unless too little of it is art.
    The mark `HAIR` (ARC-UI-6365) is a line of under 4 px, all of it edge zone: it takes the colour of its own middle (`_hair_colours`), never that of other art near it."""
    low = max(KEY_LOW_MIN, spread + 2.0)
    high = low + KEY_SOFT
    data, w, h = image.data, image.w, image.h
    low2, high2 = low * low, high * high
    br, bg, bb = colour
    dist2 = [(r - br) ** 2 + (g - bg) ** 2 + (b - bb) ** 2 for r, g, b in zip(data[0::4], data[1::4], data[2::4])]
    background = bytearray(1 if d <= low2 else 0 for d in dist2)
    zone = _edge_zone(w, h, background, KEY_EDGE_ZONE)
    zone.update(i for i, d in enumerate(dist2) if low2 < d < high2)
    alpha = bytearray(0 if background[i] else 255 for i in range(w * h))
    for i in zone:
        alpha[i] = 1
    data[3::4] = alpha
    hair = {} if thin_parts is None else _hair_colours(data, w, h, [i for i, mark in enumerate(thin_parts) if mark == HAIR and not background[i]], colour, dist2, high2)
    refined = kept = 0
    thin: dict[int, int] = {}  # decided after the loop, so a thin pixel is never taken as interior by the pixels after it
    for i in sorted(zone):
        y, x = divmod(i, w)
        o = i * 4
        d = math.sqrt(dist2[i])
        if i in hair:
            continue
        inner = nearest_opaque(data, w, h, x, y, 255, SOURCE_EDGE_RADIUS)
        if inner is not None and thin_parts is not None and thin_parts[i]:
            own = tuple(data[o:o + 3])
            share, residual = key_mix(own, inner, colour)
            art = 1.0 - max(0.0, share)
            if residual < math.inf and art >= THIN_ART_MIN:
                data[o + 3] = max(1, min(254, round(255 * art)))
                data[o], data[o + 1], data[o + 2] = (max(0, min(255, round((v - (1 - art) * k) / art))) for v, k in zip(own, colour))
                kept += 1
                continue
        if inner is None:  # a feature thinner than the zone: opaque unless it is still close to the background colour
            thin[i] = 255 if d >= high else max(1, min(254, round(255 * (d - low) / (high - low))))
            continue
        axis = (inner[0] - br, inner[1] - bg, inner[2] - bb)
        norm2 = sum(v * v for v in axis)
        share = sum((data[o + c] - col) * a for c, (col, a) in enumerate(zip(colour, axis))) / norm2 if norm2 > 1e-6 else 1.0
        data[o + 3] = max(0, min(254, round(255 * share)))
        data[o], data[o + 1], data[o + 2] = (round(v) for v in inner)
        refined += 1
    for i, a in thin.items():
        data[i * 4 + 3] = a
    for i, (middle, own) in hair.items():
        data[i * 4 + 3] = max(1, min(255, round(255 * _art_share(data[i * 4:i * 4 + 3], middle, colour))))
        data[i * 4:i * 4 + 3] = bytes(max(0, min(255, round(v))) for v in own)
    return {"colour": list(colour), "low": round(low, 2), "high": round(high, 2), "zone_pixels": len(zone), "refined_pixels": refined, **({} if thin_parts is None else {"own_colour_pixels": kept, "hair_pixels": len(hair)})}


def _art_share(rgb, art, colour) -> float:
    """How far a colour lies on the way from the key colour to the art's."""
    axis = [a - k for a, k in zip(art, colour)]
    norm2 = sum(v * v for v in axis)
    return sum((p - k) * a for p, k, a in zip(rgb, colour, axis)) / norm2 if norm2 > 1e-6 else 1.0


def _nearest(i: int, w: int, h: int, among, reach: int) -> int:
    """The pixel of `among` nearest to pixel `i`: within `reach`, else of them all."""
    y, x = divmod(i, w)
    near = [j for yy in range(max(0, y - reach), min(h, y + reach + 1)) for j in range(yy * w + max(0, x - reach), yy * w + min(w, x + reach + 1)) if j in among]
    return min(near or among, key=lambda j: ((j // w - y) ** 2 + (j % w - x) ** 2, j))


def _hair_lines(w: int, h: int, marked: set[int], clear: set[int]) -> dict[int, int]:
    """The number of the hair-line each pixel belongs to: a connected piece of `clear` art of at least `HAIR_PIECE` px is a line, and the soft pixels take the line they touch. A pixel of none (the pale
    end of a line, broken into crumbs) has no number."""
    line: dict[int, int] = {}
    seen: set[int] = set()
    number = 0
    for start in sorted(clear):
        if start in seen:
            continue
        piece = [start]
        seen.add(start)
        for i in piece:
            for j in _neighbours(i, w, h):
                if j in clear and j not in seen:
                    seen.add(j)
                    piece.append(j)
        if len(piece) >= HAIR_PIECE:
            number += 1
            line.update((i, number) for i in piece)
    edge = sorted(line)
    for _ in range(KEY_EDGE_ZONE):
        grown = {}
        for i in edge:
            for j in _neighbours(i, w, h):
                if j in marked and j not in line and j not in grown:
                    grown[j] = line[i]
        line.update(grown)
        edge = sorted(grown)
    return line


def _hair_colours(data: bytearray, w: int, h: int, hair: list[int], colour: tuple[int, int, int], dist2: list[int], clear2: float) -> dict[int, tuple[tuple[float, ...], tuple[float, ...]]]:
    """Of each hair-line pixel, the middle of the line, which counts as opaque (the mean of the pixels farthest from the key colour, `HAIR_CORE`), and the colour of the art: the mean of the
    line's shaded pixels (`HAIR_SHADE`), each less the key it holds (as much as brings the key's tint to nothing) and weighted by the rest. Both are read across the line first (`HAIR_ACROSS` steps
    from pixel to pixel) and then evened along it: the mean of the middle third, by tone, of what lies within `HAIR_REACH` steps, so a line that crosses this one colours no more than about 6 px of it beside the crossing. The steps never
    enter another line (`_hair_lines`). A key without a hue leaves the middle's own colour."""
    marked = set(hair)
    line = _hair_lines(w, h, marked, {i for i in hair if dist2[i] >= clear2})
    beside = {i: [j for j in _neighbours(i, w, h) if j in marked] for i in hair}
    channels = key_channels(colour) if max(colour) - min(colour) >= KEY_HUE_MIN else None
    clean: dict[int, tuple[float, list[float]]] = {}
    for i in hair:
        rgb = data[i * 4:i * 4 + 3]
        share = min(1.0, max(0.0, key_tint(rgb, channels) / key_tint(colour, channels))) if channels else 0.0
        clean[i] = 1 - share, [v - share * k for v, k in zip(rgb, colour)]     # the art's share, and its colour times that share

    def reached(i: int, steps: int) -> list[int]:
        own, found, ring = line.get(i), {i}, [i]
        for _ in range(steps):
            ring = list(dict.fromkeys(j for k in ring for j in beside[k] if j not in found and (own is None or line.get(j, own) == own)))
            found.update(ring)
        return sorted(found)

    local = {}
    for i in hair:
        near = sorted(reached(i, HAIR_ACROSS), key=lambda j: (-dist2[j], j))
        core = near[:max(1, round(len(near) * HAIR_CORE))]
        art = sorted((clean[j] for j in (near if channels else core) if clean[j][0] >= HAIR_ART_MIN), key=lambda one: _luma(one[1]) / one[0])
        art = art[:math.ceil(len(art) * HAIR_SHADE)] or [max((clean[j] for j in core), key=lambda one: one[0])]     # nothing but the pale end of a line: its purest pixel
        weight = max(sum(a for a, _ in art), 1e-3)
        own = [max(0.0, sum(rgb[c] for _, rgb in art) / weight) for c in range(3)]
        local[i] = _luma(own), [sum(data[j * 4 + c] for j in core) / len(core) for c in range(3)], own
    own_tone = [i for i in hair if i in line] or hair
    found: dict[int, tuple[tuple[float, ...], tuple[float, ...]]] = {}
    for i in own_tone:
        along = sorted((local[j] for j in reached(i, HAIR_REACH)), key=lambda one: one[0])
        third = along[len(along) // 3:max(len(along) // 3 + 1, len(along) - len(along) // 3)]
        found[i] = tuple(tuple(sum(one[k][c] for one in third) / len(third) for c in range(3)) for k in (1, 2))
    return found | {i: found[_nearest(i, w, h, found, HAIR_REACH)] for i in hair if i not in found}     # soft crumbs beside a line and its pale end: the tone where the line still is one


def has_alpha(image: pngio.Image) -> bool:
    return image.source_alpha and min(image.data[3::4]) < 255


# --- edge decontamination and the halo metric ------------------------------------------------------------------------------------------

def decontaminate(image: pngio.Image, opaque_min: int, radius: int, keep_de: float = KEEP_DE, skip: bytes | None = None) -> int:
    """Edge pixels (alpha 1..opaque_min-1) farther than `keep_de` from the nearest opaque colour take it; alpha 0 becomes 0 0 0 0. Returns the band pixels changed.
    A pixel marked in `skip` keeps its colour."""
    data, w = image.data, image.w
    changed = 0
    for i, a in enumerate(data[3::4]):
        if a >= opaque_min:
            continue
        o = i * 4
        if a == 0:
            data[o] = data[o + 1] = data[o + 2] = 0
            continue
        if skip is not None and skip[i]:
            continue
        y, x = divmod(i, w)
        inner = nearest_opaque(data, w, image.h, x, y, opaque_min, radius)
        if inner is None:
            continue
        if delta_e(lab_of((data[o], data[o + 1], data[o + 2])), lab_of(inner)) > keep_de:
            data[o], data[o + 1], data[o + 2] = (max(0, min(255, round(v))) for v in inner)
            changed += 1
    return changed


def edge_halo(image: pngio.Image, radius: int = EDGE_RADIUS, soft_shadow: bool = False, matte: tuple[int, int, int] | None = None, hair: bytes | None = None) -> dict:
    """SWI-VER-3: the colour difference of the semi-transparent edge band to the nearest opaque interior (see the module text).

    `soft_shadow` (ARC-UI-2927, `--soft-shadow`): the part carries a designed soft shadow (an end cap, whose art is an opaque bar): every semi-transparent pixel is the
    shadow, counted as `shadow_pixels`, neither measured nor an orphan (its colour is the shadow's by design, not a contamination of the art's edge). The edge
    decontamination is skipped for such a part too (it would recolour the shadow to the art's colour).

    `matte` (ARC-DEV-3073): the colour of the generator background the cut-out was keyed from. A matte halo is the band pulled to that colour; a bevelled rim or a thin
    light edge is darker or lighter than the interior by design, in any direction. With `matte` a band pixel counts as halo (its whole difference) only when at least
    `MATTE_DIRECTION` of the difference points to the matte (the interior is that much farther from the matte than the pixel is), else as rim shading (`rim_pixels`, counted
    as 0). `raw_mean_de` / `raw_p95_de` keep the undirected numbers. Without `matte` every difference counts, as before.

    `hair` (one byte a pixel, ARC-UI-6365): a pixel marked `HAIR` with no opaque pixel in reach is `hair_pixels`, no orphan: the line's colour was read from the line itself."""
    data, w, h = image.data, image.w, image.h
    matte_lab = lab_of(matte) if matte is not None else None
    diffs: list[float] = []
    raw: list[float] = []
    rim = 0
    orphans = lines = 0
    shadow = 0
    for i, a in enumerate(data[3::4]):
        if a == 0 or a == 255:
            continue
        if soft_shadow:
            shadow += 1
            continue
        y, x = divmod(i, w)
        inner = nearest_opaque(data, w, h, x, y, 255, radius)
        if inner is None:
            if hair is not None and hair[i] & HAIR:
                lines += 1
            else:
                orphans += 1
            continue
        o = i * 4
        pixel_lab, inner_lab = lab_of((data[o], data[o + 1], data[o + 2])), lab_of(inner)
        d = delta_e(pixel_lab, inner_lab)
        raw.append(d)
        if matte_lab is not None and delta_e(inner_lab, matte_lab) - delta_e(pixel_lab, matte_lab) < MATTE_DIRECTION * d:
            # rim shading is darker or lighter than the interior by design, in the interior's own hue: the colour lies on a shade or tint ramp of the interior colour
            # a few px inside; a fringe of another colour (a dark matte line, a grey fringe) does not and is gated whole (ARC-DEV-5158)
            deep = nearest_opaque(data, w, h, x, y, 255, RIM_DEEP + radius, RIM_DEEP)
            off = ramp_distance((data[o], data[o + 1], data[o + 2]), deep if deep is not None else inner)
            if off <= RIM_PALETTE_DE:
                rim += 1 if d > HALO_MEAN_DE else 0
                d = 0.0
            else:
                d = max(d, off)
        diffs.append(d)
    return {"band_pixels": len(diffs) + orphans, "measured": len(diffs), "orphans": orphans, "shadow_pixels": shadow, **({"hair_pixels": lines} if lines else {}),
            "mean_de": round(sum(diffs) / len(diffs), 3) if diffs else 0.0, "p95_de": round(percentile(diffs, 0.95), 3),
            "max_de": round(max(diffs), 3) if diffs else 0.0,
            "raw_mean_de": round(sum(raw) / len(raw), 3) if raw else 0.0, "raw_p95_de": round(percentile(raw, 0.95), 3), "rim_pixels": rim}


# --- despill and the spill gate (ARC-UI-4223) ---------------------------------------------------------------------------------------------

def key_channels(colour: tuple[int, int, int]) -> tuple[tuple[int, ...], tuple[int, ...]]:
    """The strong and the weak channels of a key colour; a colour without a hue is refused."""
    low, high = min(colour), max(colour)
    if high - low < KEY_HUE_MIN:
        raise FitError(f"the key colour #{colour[0]:02X}{colour[1]:02X}{colour[2]:02X} has no hue to despill (its channels differ by less than {KEY_HUE_MIN})")
    middle = (low + high) / 2
    return tuple(c for c in range(3) if colour[c] > middle), tuple(c for c in range(3) if colour[c] <= middle)


def key_tint(rgb, channels: tuple[tuple[int, ...], tuple[int, ...]]) -> float:
    """How far a colour leans to the key: its weakest strong channel minus its strongest weak one (magenta: min(R, B) - G). At most 0 = no key in it."""
    strong, weak = channels
    return min(rgb[c] for c in strong) - max(rgb[c] for c in weak)


def edge_pixels(image: pngio.Image, radius: int = EDGE_RADIUS) -> set[int]:
    """The pixel indexes of the edge: alpha 1..254, and alpha 255 within `radius` (Chebyshev) of a pixel under half alpha (a faint haze does not move the edge)."""
    alpha = image.data[3::4]
    edge = {i for i in _edge_zone(image.w, image.h, bytearray(1 if a < 128 else 0 for a in alpha), radius) if alpha[i]}
    edge.update(i for i, a in enumerate(alpha) if 0 < a < 255)
    return edge


def _neighbours(i: int, w: int, h: int):
    y, x = divmod(i, w)
    for yy in range(max(0, y - 1), min(h, y + 2)):
        for xx in range(max(0, x - 1), min(w, x + 2)):
            j = yy * w + xx
            if j != i:
                yield j


def key_mix(rgb, art, colour) -> tuple[float, float]:
    """(t, residual) of the least-squares reading rgb = a * art + t * colour: how much of the key a colour holds if it is the art beside it, brighter or darker, with the key
    added; and how far (RGB distance) it is from that reading. A colour of its own (red, steel or near black beside brass) has a large residual or no share."""
    aa, kk, ak = sum(v * v for v in art), sum(v * v for v in colour), sum(v * k for v, k in zip(art, colour))
    pa, pk = sum(p * v for p, v in zip(rgb, art)), sum(p * k for p, k in zip(rgb, colour))
    det = aa * kk - ak * ak
    if det <= 1e-6 * aa * kk:  # black art, or art of the key's own colour: no reading
        return 0.0, math.inf
    a, t = (pa * kk - pk * ak) / det, (aa * pk - ak * pa) / det
    if a < 0:
        return 0.0, math.inf
    return t, math.dist(rgb, [a * v + t * k for v, k in zip(art, colour)])


def _key_coloured(image: pngio.Image, colour: tuple[int, int, int]) -> tuple[set[int], set[int], dict[int, tuple[float, ...]]]:
    """(strong, weak, reference): the key-coloured pixels among those with any alpha, and for each pixel that may be one the colour of the clean opaque art (alpha
    `ALPHA_HIGH` and more) nearest to it through such pixels. Strong: `key_tint` above `KEY_TINT_MAX`. Weak (a faint mix of the key into warm art): the strongest key channel
    leads the weak ones, the tint is near zero (`KEY_LEAN_SHARE`), and `key_mix` reads the pixel as the art beside it with at least `KEY_MIX_MIN` of the key."""
    data, w, h = image.data, image.w, image.h
    channels = key_channels(colour)
    strong_channels, weak_channels = channels
    strong, suspect = set(), set()
    for i, (a, rgb) in enumerate(zip(data[3::4], zip(data[0::4], data[1::4], data[2::4]))):
        if not a:
            continue
        tint = key_tint(rgb, channels)
        if tint > KEY_TINT_MAX:
            strong.add(i)
        elif tint > -KEY_LEAN_SHARE * max(rgb) and max(rgb[c] for c in strong_channels) > max(rgb[c] for c in weak_channels):
            suspect.add(i)
    pending = strong | suspect
    reference: dict[int, tuple[float, ...]] = {}
    frontier = pending
    while frontier:  # one ring a round, read before it is stored: the result does not depend on the order inside a ring
        found = {}
        for i in frontier:
            near = [reference[j] if j in reference else tuple(data[j * 4:j * 4 + 3])
                    for j in _neighbours(i, w, h) if j in reference or (j not in pending and data[j * 4 + 3] >= ALPHA_HIGH)]
            if near:
                found[i] = tuple(sum(v[c] for v in near) / len(near) for c in range(3))
        reference.update(found)
        frontier = {j for i in found for j in _neighbours(i, w, h) if j in pending and j not in reference}
    weak = set()
    for i in suspect:
        if i in reference:
            share, residual = key_mix(data[i * 4:i * 4 + 3], reference[i], colour)
            if share >= KEY_MIX_MIN and residual <= KEY_MIX_RESIDUAL:
                weak.add(i)
    return strong, weak, reference


def _luma(rgb) -> float:
    return 0.299 * rgb[0] + 0.587 * rgb[1] + 0.114 * rgb[2]


def _haze(image: pngio.Image, tinted: set[int], radius: int) -> set[int]:
    """Faint key-coloured pixels (alpha under `HAZE_ALPHA`) with no opaque pixel within `radius`: noise of the backdrop, not art."""
    data, w, h = image.data, image.w, image.h
    return {i for i in tinted if data[i * 4 + 3] < HAZE_ALPHA and nearest_opaque(data, w, h, i % w, i // w, 255, radius) is None}


def despill(image: pngio.Image, colour: tuple[int, int, int], radius: int = EDGE_RADIUS) -> dict:
    """Remove the key colour from the edge (in place). A key-coloured edge pixel takes the hue of the clean opaque art nearest to it at a brightness half way from its own
    to that art's (the key is in its own too). Where no clean art is connected (a hair-thin part tinted all over) the key's strong channels are
    capped at the strongest weak one instead. Cleaned pixels are clean art to their neighbours, so it repeats until nothing on the edge is key-coloured (at most `DESPILL_ROUNDS` times). Alpha stays,
    except that a faint key-coloured haze away from any opaque art becomes transparent."""
    channels = key_channels(colour)
    data = image.data
    cleaned: set[int] = set()
    unreferenced: set[int] = set()
    removed = rounds = 0
    while rounds < DESPILL_ROUNDS:
        strong, weak, reference = _key_coloured(image, colour)
        haze = _haze(image, strong, radius)
        for i in haze:
            data[i * 4:i * 4 + 4] = bytes(4)
        removed += len(haze)
        targets = ((strong | weak) - haze) & edge_pixels(image, radius)
        if not targets and not haze:
            break
        rounds += 1
        for i in targets:
            o = i * 4
            own = tuple(data[o:o + 3])
            ref = reference.get(i)
            if ref is None:
                unreferenced.add(i)
            else:
                scale = (_luma(own) + _luma(ref)) / 2 / max(_luma(ref), 1.0)
                scale = min(scale, 255 / max(max(ref), 1.0))  # the hue stays: no channel is clipped
                own = tuple(max(0, min(255, round(v * scale))) for v in ref)
            if ref is None or key_tint(own, channels) > KEY_TINT_MAX:  # no key channel is left leading
                top = max(own[c] for c in channels[1])
                own = tuple(min(v, top) if c in channels[0] else v for c, v in enumerate(own))
            data[o:o + 3] = bytes(own)
        cleaned |= targets
    return {"colour": list(colour), "radius": radius, "pixels": len(cleaned), "without_clean_art": len(unreferenced), "haze_removed": removed, "rounds": rounds}


def key_spill(image: pngio.Image, colour: tuple[int, int, int], radius: int = EDGE_RADIUS) -> dict:
    """The spill metric of a cut-out: the key-coloured pixels on the edge (strong and weak), in the ring behind it (as wide as the edge; strong only, which the despill does
    not clean) and anywhere behind the edge, the ring included (strong only). The edge count uses the despill's own reading: after a despill it only shows that the despill
    finished; the ring and the share behind the edge judge the picture."""
    strong, weak, _ = _key_coloured(image, colour)
    edge = edge_pixels(image, radius)
    interior = {i for i, a in enumerate(image.data[3::4]) if a == 255} - edge
    ring = edge_pixels(image, 2 * radius) & interior
    inside = len(strong & interior)
    return {"colour": list(colour), "radius": radius, "tint_max": KEY_TINT_MAX, "mix_min": KEY_MIX_MIN, "mix_residual": KEY_MIX_RESIDUAL, "haze_alpha": HAZE_ALPHA,
            "edge_pixels": len(edge), "edge_tinted": len((strong | weak) & edge), "ring_pixels": len(ring), "ring_tinted": len(strong & ring), "ring_max_share": SPILL_RING_MAX_SHARE,
            "interior_pixels": len(interior), "interior_tinted": inside, "interior_share": round(inside / len(interior), 5) if interior else 0.0,
            "interior_max_share": SPILL_INTERIOR_MAX_SHARE}


def spill_failures(spill: dict) -> list[str]:
    """The spill gate on a `key_spill` metric; an empty list passes. A cut-out with no art at all fails."""
    failures = []
    if not spill["edge_pixels"] and not spill["interior_pixels"]:
        failures.append("key spill: the image has no art to judge")
    if spill["edge_tinted"]:
        failures.append(f"key spill: {spill['edge_tinted']} of {spill['edge_pixels']} edge pixels are key-coloured (none allowed)")
    if spill["ring_tinted"] > SPILL_RING_MAX_SHARE * spill["ring_pixels"]:
        failures.append(f"key spill: {spill['ring_tinted']} of {spill['ring_pixels']} pixels just behind the edge are key-coloured (limit {SPILL_RING_MAX_SHARE:.0%}): the key reaches deeper than the despill cleans")
    if spill["interior_tinted"] > SPILL_INTERIOR_MAX_SHARE * spill["interior_pixels"]:
        failures.append(f"key spill: {spill['interior_tinted']} of {spill['interior_pixels']} pixels behind the edge are key-coloured (limit {SPILL_INTERIOR_MAX_SHARE:.0%}): "
                        "the art uses the key's colour or the generation is tinted")
    return failures


# --- resample (premultiplied, linear light) ----------------------------------------------------------------------------------------------

_LIN = [tone_check._lin(v) for v in range(256)]
_UNIT = [v / 255 for v in range(256)]
_ENC_STEPS = 16384
_ENC = bytes(max(0, min(255, round(255 * (12.92 * (i / _ENC_STEPS) if i / _ENC_STEPS <= 0.0031308 else 1.055 * (i / _ENC_STEPS) ** (1 / 2.4) - 0.055))))
             for i in range(_ENC_STEPS + 1))


def axis_taps(src_len: int, dst_len: int, offset: int = 0, kind: str = "auto") -> tuple[list[list[int]], list[list[float]]]:
    """Taps for one axis: K index lists and K weight lists (one entry per output index); indices are absolute (`offset` is the crop's start).
    kind auto: area average when shrinking, Catmull-Rom when growing; `linear` for smooth fields."""
    scale = src_len / dst_len
    rows: list[list[tuple[int, float]]] = []
    for o in range(dst_len):
        row: list[tuple[int, float]] = []
        if kind == "auto" and scale >= 1:
            lo, hi = o * scale, (o + 1) * scale
            i = int(math.floor(lo))
            while i < hi and i < src_len:
                weight = min(hi, i + 1) - max(lo, i)
                if weight > 1e-9:
                    row.append((i, weight / scale))
                i += 1
        else:
            centre = (o + 0.5) * scale - 0.5
            base = int(math.floor(centre))
            t = centre - base
            if kind == "linear":
                spots = ((base, 1 - t), (base + 1, t))
            else:
                spots = ((base - 1, -0.5 * t ** 3 + t ** 2 - 0.5 * t), (base, 1.5 * t ** 3 - 2.5 * t ** 2 + 1),
                         (base + 1, -1.5 * t ** 3 + 2 * t ** 2 + 0.5 * t), (base + 2, 0.5 * t ** 3 - 0.5 * t ** 2))
            for i, weight in spots:
                row.append((max(0, min(src_len - 1, i)), weight))
        rows.append(row)
    taps = max(len(r) for r in rows)
    idx = [[(r[k][0] if k < len(r) else r[0][0]) + offset for r in rows] for k in range(taps)]
    wts = [[(r[k][1] if k < len(r) else 0.0) for r in rows] for k in range(taps)]
    return idx, wts


def _gather(row, idx: list[int]):
    if len(idx) == 1:
        return [row[idx[0]]]
    return itemgetter(*idx)(row)


def resample_planes(planes: list, src_w: int, rect: tuple[int, int, int, int], dst_w: int, dst_h: int, kind: str = "auto") -> list[array]:
    """Separable resample of float planes (row-major, `src_w` wide) of the crop `rect` = (x, y, w, h) to dst_w x dst_h."""
    x0, y0, cw, ch = rect
    hx_idx, hx_w = axis_taps(cw, dst_w, x0, kind)
    vy_idx, vy_w = axis_taps(ch, dst_h, y0, kind)
    needed = sorted({i for k in vy_idx for i in k})
    out: list[array] = []
    for plane in planes:
        rows: dict[int, array] = {}
        for y in needed:
            row = plane[y * src_w:(y + 1) * src_w]
            acc: list[float] | None = None
            for k_idx, k_w in zip(hx_idx, hx_w):
                term = list(map(mul, _gather(row, k_idx), k_w))
                acc = term if acc is None else list(map(add, acc, term))
            rows[y] = array("f", acc)  # type: ignore[arg-type]
        result = array("f")
        for o in range(dst_h):
            acc2: list[float] | None = None
            for k_idx, k_w in zip(vy_idx, vy_w):
                weight = k_w[o]
                if weight == 0.0:
                    continue
                term2 = list(map(mul, rows[k_idx[o]], repeat(weight)))
                acc2 = term2 if acc2 is None else list(map(add, acc2, term2))
            result.extend(acc2 if acc2 is not None else [0.0] * dst_w)
        out.append(result)
    return out


def resample_image(image: pngio.Image, rect: tuple[int, int, int, int], dst_w: int, dst_h: int) -> pngio.Image:
    """Premultiplied linear-light resample of an RGBA image; the result is straight-alpha RGBA with the alpha clamped to 0..1."""
    data = image.data
    alpha = [_UNIT[v] for v in data[3::4]]
    planes = [list(map(mul, [_LIN[v] for v in data[c::4]], alpha)) for c in range(3)]
    planes.append(alpha)
    r_, g_, b_, a_ = resample_planes(planes, image.w, rect, dst_w, dst_h)
    out = bytearray(dst_w * dst_h * 4)
    a_bytes = bytearray(max(0, min(255, round(255 * v))) for v in a_)
    out[3::4] = a_bytes
    for c, plane in enumerate((r_, g_, b_)):
        values = bytearray(dst_w * dst_h)
        for i, (v, av) in enumerate(zip(plane, a_)):
            if a_bytes[i]:
                values[i] = _ENC[int(max(0.0, min(1.0, v / av if av > 1e-6 else 0.0)) * _ENC_STEPS + 0.5)]
        out[c::4] = values
    return pngio.Image(dst_w, dst_h, out)


# --- alpha clean-up ----------------------------------------------------------------------------------------------------------------------

def crush_alpha(image: pngio.Image) -> int:
    alpha = image.data[3::4]
    changed = 0
    for i, a in enumerate(alpha):
        if 0 < a <= ALPHA_LOW:
            alpha[i] = 0
            changed += 1
        elif ALPHA_HIGH <= a < 255:
            alpha[i] = 255
            changed += 1
    image.data[3::4] = alpha
    return changed


def remove_specks(image: pngio.Image, min_area: int) -> int:
    """Remove every 4-connected group of non-transparent pixels smaller than `min_area` (run-length labelling, union-find). Returns the pixels removed."""
    w, h, data = image.w, image.h, image.data
    alpha = bytes(data[3::4])
    if min_area <= 1 or min(alpha) != 0:
        return 0
    runs: list[tuple[int, int, int]] = []  # (row, start, end exclusive)
    by_row: list[list[int]] = []
    pattern = re.compile(rb"[\x01-\xff]+")
    for y in range(h):
        ids = []
        for m in pattern.finditer(alpha, y * w, (y + 1) * w):
            ids.append(len(runs))
            runs.append((y, m.start() - y * w, m.end() - y * w))
        by_row.append(ids)
    parent = list(range(len(runs)))

    def find(i: int) -> int:
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for y in range(1, h):
        above = by_row[y - 1]
        j = 0
        for i in by_row[y]:
            _, s, e = runs[i]
            while j < len(above) and runs[above[j]][2] <= s:
                j += 1
            k = j
            while k < len(above) and runs[above[k]][1] < e:
                ra, rb = find(i), find(above[k])
                if ra != rb:
                    parent[ra] = rb
                k += 1
    area: dict[int, int] = {}
    for i, (_, s, e) in enumerate(runs):
        root = find(i)
        area[root] = area.get(root, 0) + e - s
    removed = 0
    for i, (y, s, e) in enumerate(runs):
        if area[find(i)] < min_area:
            for x in range(s, e):
                o = (y * w + x) * 4
                data[o] = data[o + 1] = data[o + 2] = data[o + 3] = 0
            removed += e - s
    return removed


# --- the colour lock ---------------------------------------------------------------------------------------------------------------------

def sheet_reference(local_root: Path, materials: list[str]) -> dict:
    """The mean L*a*b* of each named material over the opaque pixels of its cut-outs in the approved sheet (hashes checked)."""
    sheet = local_root / "material-sheet" / "sheet.png"
    if not sheet.is_file():
        raise FitError(f"the approved material sheet {sheet} is missing")
    digest = sha256_file(sheet)
    if digest != APPROVED_SHEET_SHA256:
        raise FitError(f"the material sheet's sha256 {digest} is not the approved one ({APPROVED_SHEET_SHA256}, TRD SWI-GEN-11); "
                       "a changed sheet needs the owner's new approval")
    record_path = local_root / "material-sheet" / "cutouts" / "cutouts.provenance.json"
    record = read_json(record_path)
    refs: dict[str, dict] = {}
    for material in materials:
        ids = sorted(k for k, v in record.items() if v.get("material") == material)  # type: ignore[union-attr]
        if not ids:
            known = sorted({str(v.get("material")) for v in record.values()})  # type: ignore[union-attr]
            raise FitError(f"the material sheet has no cut-out of material {material!r} (known: {', '.join(known)})")
        sums = [0.0, 0.0, 0.0]
        count = 0
        for cut_id in ids:
            path = record_path.parent / f"{cut_id}.png"
            if not path.is_file() or sha256_file(path) != record[cut_id]["sha256"]:  # type: ignore[index]
                raise FitError(f"cut-out {cut_id} is missing or differs from its provenance record")
            image = pngio.read(path)
            step = max(1, int(math.sqrt(image.w * image.h / 40000)))
            for y in range(0, image.h, step):
                for x in range(0, image.w, step):
                    o = (y * image.w + x) * 4
                    if image.data[o + 3] == 255:
                        lab = tone_check._pixel_lab(image.data[o], image.data[o + 1], image.data[o + 2])
                        for c in range(3):
                            sums[c] += lab[c]
                        count += 1
        if not count:
            raise FitError(f"the cut-outs of material {material!r} have no opaque pixel")
        refs[material] = {"lab": tuple(s / count for s in sums), "cutouts": ids}
    return {"sheet_sha256": digest, "materials": refs}


def colour_lock(image: pngio.Image, reference: dict, strength: float = 1.0, force: bool = False, reach: float | None = None) -> dict:
    """Move the low frequencies of the colour of `image` (in place) to the sheet's material means (module text, step 6); returns the report."""
    if not 0.0 <= strength <= 1.0:
        raise FitError(f"--lock-strength {strength} must be between 0 and 1")
    if reach is not None and not (math.isfinite(reach) and reach > 0):
        raise FitError(f"--lock-reach {reach} must be a positive number (dE)")
    w, h, data = image.w, image.h, image.data
    names = list(reference["materials"])
    refs = [reference["materials"][n]["lab"] for n in names]
    pixels = [i for i, a in enumerate(data[3::4]) if a == 255]
    if not pixels:
        raise FitError("the colour lock needs opaque pixels, the part has none")
    zeros = bytes(4 * w * h)
    labs = [array("f", zeros), array("f", zeros), array("f", zeros)]
    pixel_lab = tone_check._pixel_lab
    for i in pixels:
        o = i * 4
        labs[0][i], labs[1][i], labs[2][i] = pixel_lab(data[o], data[o + 1], data[o + 2])
    block = max(1, round(max(w, h) / LOCK_BLOCKS))
    bw, bh = -(-w // block), -(-h // block)
    sums = [[0.0] * (bw * bh) for _ in range(3)]
    count = [0] * (bw * bh)
    for i in pixels:
        y, x = divmod(i, w)
        b = (y // block) * bw + x // block
        for c in range(3):
            sums[c][b] += labs[c][i]
        count[b] += 1
    local = None
    if reach is not None:  # the reach test reads the means over a few blocks (the weights' own smoothing), not one block's noise
        smooth_sum = [tone_check.box_blur(plane, 2, bw, bh) for plane in sums]
        smooth_count = tone_check.box_blur([float(n) for n in count], 2, bw, bh)
        local = [tuple(smooth_sum[c][b] / smooth_count[b] for c in range(3)) if smooth_count[b] > 1e-6 else (0.0, 0.0, 0.0) for b in range(bw * bh)]
    assigned = [[0.0] * (bw * bh) for _ in names]
    free = [0.0] * (bw * bh)  # blocks of a region of its own colour (reach): no shift
    totals = [[0.0, 0.0, 0.0, 0] for _ in names]  # the sums of the L*a*b* of each material's pixels and their number
    for b in range(bw * bh):
        if not count[b]:
            continue
        mean = (sums[0][b] / count[b], sums[1][b] / count[b], sums[2][b] / count[b])
        m = min(range(len(names)), key=lambda k, mean=mean: delta_e(mean, refs[k])) if len(names) > 1 else 0
        if reach is not None and delta_e(local[b], refs[m]) > reach:
            free[b] = 1.0
            continue
        assigned[m][b] = 1.0
        for c in range(3):
            totals[m][c] += sums[c][b]
        totals[m][3] += count[b]
    free_blocks = int(sum(free))
    used_blocks = sum(1 for n in count if n)
    if free_blocks and free_blocks > LOCK_FREE_MAX_SHARE * used_blocks:
        raise FitError(f"--lock-reach leaves {free_blocks} of {used_blocks} blocks unlocked (limit {LOCK_FREE_MAX_SHARE:.0%}): the generation is off-tone, "
                       "regenerate it")
    deltas = []
    for k, name in enumerate(names):
        if not totals[k][3]:
            raise FitError(f"no part of the image is nearest to material {name!r}; check --material (or --lock-reach, which may have freed all its blocks)")
        mean = tuple(totals[k][c] / totals[k][3] for c in range(3))
        full_shift = tuple(refs[k][c] - mean[c] for c in range(3))
        shift_de = math.sqrt(sum(v * v for v in full_shift))
        if shift_de > LOCK_MAX_DE and not force:
            raise FitError(f"the colour lock would move material {name!r} by dE {shift_de:.1f} (limit {LOCK_MAX_DE:g}): the generation is off-tone, "
                           "regenerate it (or --force-lock)")
        deltas.append({"material": name, "mean_lab": [round(v, 2) for v in mean], "sheet_lab": [round(v, 2) for v in refs[k]],
                       "shift": [round(strength * v, 2) for v in full_shift], "shift_de": round(strength * shift_de, 2), "blocks": int(sum(assigned[k]))})
    # one smooth field of shifts: the material weights smoothed over a few blocks, normalised
    weights = [tone_check.box_blur(plane, 2, bw, bh) for plane in assigned]
    free_weight = tone_check.box_blur(free, 2, bw, bh) if free_blocks else None  # an unlocked region blends to a zero shift
    total_pixels = sum(t[3] for t in totals)
    overall = [sum(deltas[k]["shift"][c] * totals[k][3] for k in range(len(names))) / total_pixels for c in range(3)]
    field = [[0.0] * (bw * bh) for _ in range(3)]
    for b in range(bw * bh):
        norm = sum(wm[b] for wm in weights) + (free_weight[b] if free_weight else 0.0)
        for c in range(3):
            field[c][b] = sum(weights[k][b] * deltas[k]["shift"][c] for k in range(len(names))) / norm if norm > 1e-6 else overall[c]
    if block == 1:
        full = field
    else:
        up = resample_planes(field, bw, (0, 0, bw, bh), bw * block, bh * block, "linear")
        full = [[plane[y * bw * block + x] for y in range(h) for x in range(w)] for plane in up]
    from_lab = tone_check._from_lab
    for i, a in enumerate(data[3::4]):
        if a:
            o = i * 4
            lab = pixel_lab(data[o], data[o + 1], data[o + 2])
            data[o], data[o + 1], data[o + 2] = from_lab(lab[0] + full[0][i], lab[1] + full[1][i], lab[2] + full[2][i])
    return {"sheet_sha256": reference["sheet_sha256"], "strength": strength, "block": block, "materials": deltas, "reach": reach,
            "free_blocks": free_blocks, "cutouts": {n: reference["materials"][n]["cutouts"] for n in names}}


def hf_windows(w: int, h: int) -> list[tuple[int, int, int, int]]:
    if w * h <= WHOLE_IMAGE_PIXELS:
        return [(0, 0, w, h)]
    size = 512
    xs = [max(0, min(w - size, round(w * f) - size // 2)) for f in (0.25, 0.75)]
    ys = [max(0, min(h - size, round(h * f) - size // 2)) for f in (0.25, 0.75)]
    return [(x, y, min(size, w), min(size, h)) for y in ys for x in xs]


def hf_energy(image: pngio.Image) -> dict:
    """The high-frequency energy of the opaque interior: the std of a plane minus its box blur, for L*, a* and b* (module text)."""
    sums = [0.0, 0.0, 0.0]
    count = 0
    for x0, y0, ww, hh in hf_windows(image.w, image.h):
        piece = image.crop(x0, y0, ww, hh).data
        alpha = [1.0 if a == 255 else 0.0 for a in piece[3::4]]
        inside = [v >= 0.9999 for v in tone_check.box_blur(alpha, HF_RADIUS, ww, hh)]
        labs = [tone_check._pixel_lab(*piece[o:o + 3]) if ok else (0.0, 0.0, 0.0) for o, ok in zip(range(0, len(piece), 4), inside)]
        planes = [[lab[k] for lab in labs] for k in range(3)]
        for k, plane in enumerate(planes):
            blurred = tone_check.box_blur(plane, HF_RADIUS, ww, hh)
            sums[k] += sum((p - q) ** 2 for p, q, ok in zip(plane, blurred, inside) if ok)
        count += sum(inside)
    if not count:
        return {"pixels": 0, "l": 0.0, "a": 0.0, "b": 0.0, "total": 0.0}
    stds = [math.sqrt(s / count) for s in sums]
    return {"pixels": count, "l": stds[0], "a": stds[1], "b": stds[2], "total": math.sqrt(sum(v * v for v in stds))}


def hf_check(before: dict, after: dict) -> dict:
    ok = True
    ratios = {}
    for key in ("l", "a", "b", "total"):
        b, a = before[key], after[key]
        ratios[key] = round(a / b, 4) if b > 1e-9 else 1.0
        if abs(a - b) > max(HF_TOLERANCE * b, HF_FLOOR):
            ok = False
    return {"before": {k: round(v, 4) for k, v in before.items() if k != "pixels"}, "after": {k: round(v, 4) for k, v in after.items() if k != "pixels"},
            "ratio": ratios, "within_tolerance": ok, "pixels": before["pixels"]}


# --- the fit -----------------------------------------------------------------------------------------------------------------------------

def _at_master(marks: bytes, w: int, h: int, rect: tuple[int, int, int, int], want: tuple[int, int]) -> bytes:
    """The marked source pixels, and those beside them (the resampling spreads a line by about one), at the master size."""
    rows = [int.from_bytes(marks[y * w:(y + 1) * w], "big") for y in range(h)]
    wide = [row | row >> 8 | (row << 8 & (1 << 8 * w) - 1) for row in rows]
    grown = [(wide[max(y - 1, 0)] | wide[y] | wide[min(y + 1, h - 1)]).to_bytes(w, "big") for y in range(h)]
    x0, y0, rw, rh = rect
    columns = [min(w - 1, int(x0 + (x + 0.5) * rw / want[0])) for x in range(want[0])]
    return b"".join(bytes(row[x] for x in columns) for row in (grown[min(h - 1, int(y0 + (y + 0.5) * rh / want[1]))] for y in range(want[1])))


def fit_image(source: pngio.Image, want: tuple[int, int], crop: tuple[int, int, int, int] | None = None, key: str = "none",
              reference: dict | None = None, strength: float = 1.0, force_lock: bool = False, min_speck: int = MIN_SPECK,
              soft_shadow: bool = False, remove_spill: bool = False, lock_reach: float | None = None, thin_parts: bytes | None = None) -> tuple[pngio.Image, dict]:
    """The whole pipeline on pixels; returns the master image and the report (no file is touched). Raises FitError; the gates are checked by `gates`.
    `thin_parts`: see `key_background`; the two edge decontaminations leave the marked parts alone too."""
    report: dict = {}
    rect = source_rect(source.w, source.h, want, crop)
    report["crop"] = list(rect)
    work = pngio.Image(source.w, source.h, bytearray(source.data), source.source_alpha)
    if has_alpha(work):
        report["alpha"] = "source"
    elif key != "none":
        colour, spread = parse_key(key, work)
        report["alpha"] = "key"
        report["key"] = key_background(work, colour, spread, thin_parts)
    else:
        report["alpha"] = "opaque"
    spill_colour = None
    if remove_spill:
        if report["alpha"] == "opaque":
            raise FitError("--despill needs a cut-out: key the source (--key) or give one with real alpha")
        if report["alpha"] == "key":
            spill_colour = tuple(report["key"]["colour"])
        else:
            match = re.fullmatch(r"#([0-9A-Fa-f]{6})", key)
            if not match:
                raise FitError("--despill on a source with real alpha needs the colour to remove: --key #RRGGBB")
            spill_colour = tuple(int(match.group(1)[i:i + 2], 16) for i in (0, 2, 4))
        key_channels(spill_colour)  # refuse a key without a hue before the work
    if report["alpha"] != "opaque":
        crush_alpha(work)  # alpha 252..254 is opaque to every later step, so it is cleaned as opaque, not left as a contaminated "interior"
        report["source_decontaminated"] = 0 if soft_shadow else decontaminate(work, 255, SOURCE_EDGE_RADIUS, skip=thin_parts)  # a designed shadow is semi-transparent by intent: its colour is not contamination
    master = resample_image(work, rect, want[0], want[1])
    report["alpha_crushed"] = crush_alpha(master)
    report["specks_removed_px"] = remove_specks(master, min_speck)
    if reference is not None:
        before = hf_energy(master)
        report["lock"] = colour_lock(master, reference, strength, force_lock, lock_reach)
        report["hf"] = hf_check(before, hf_energy(master))
    thin_master = None if thin_parts is None else _at_master(thin_parts, source.w, source.h, rect, want)
    matte = tuple(report["key"]["colour"]) if "key" in report else None  # a keyed source: the background colour tells a matte halo from a rim shading
    report["halo"] = edge_halo(master, soft_shadow=soft_shadow, matte=matte, hair=thin_master)  # what the pipeline made: the gate (the safety net below can only make the final edge better)
    report["master_decontaminated"] = 0 if soft_shadow else decontaminate(master, 255, EDGE_RADIUS, skip=thin_master)
    if spill_colour is not None:
        report["despill"] = despill(master, spill_colour)  # last: the safety net takes its colours from opaque art that may still carry the key
    report["halo_final"] = edge_halo(master, soft_shadow=soft_shadow, matte=matte, hair=thin_master)
    if spill_colour is not None:
        report["spill"] = key_spill(master, spill_colour)  # of the master as written
    report["opaque_share"] = round(sum(1 for a in master.data[3::4] if a == 255) / (master.w * master.h), 5)
    report["size"] = [master.w, master.h]
    return master, report


def gates(report: dict, want: tuple[int, int], halo_limits: tuple[float, float] | None = None) -> list[str]:
    """`halo_limits` (ARC-UI-2483, `--halo-limits MEAN,P95`): a recorded override of the halo gate for a textured or hair-thin cut-out, whose edge band is measured before the safety net and is far from
    flat at the master's scale (a bumpy brass rim, a needle a few pixels wide). It is capped (`HALO_OVERRIDE_MAX`) and must be finite. The safety net still recolours the band afterwards, so the final
    edge (`halo_final`) is within the standard limits by construction; the override only admits a rougher pipeline edge, it does not switch the gate off."""
    failures = []
    if tuple(report["size"]) != want:
        failures.append(f"size {report['size']} is not the master size {list(want)}")
    halo = report["halo"]
    limit_mean, limit_p95 = halo_limits or (HALO_MEAN_DE, HALO_P95_DE)
    if "spill" in report:  # a despilled cut-out: the dE of a thin or textured edge says nothing, the key colour left does
        failures.extend(spill_failures(report["spill"]))
    elif halo["mean_de"] > limit_mean or halo["p95_de"] > limit_p95:
        failures.append(f"edge halo: mean dE {halo['mean_de']} (limit {limit_mean}), 95th percentile {halo['p95_de']} (limit {limit_p95})")
    if "spill" in report:
        halo = report["halo_final"]  # the despill removes the key haze, which is not art: count the orphans of the master
    if halo["band_pixels"] and halo["orphans"] / halo["band_pixels"] > ORPHAN_MAX_SHARE:
        failures.append(f"{halo['orphans']} of {halo['band_pixels']} edge pixels have no opaque pixel within {EDGE_RADIUS} px (limit {ORPHAN_MAX_SHARE:.0%}): "
                        "the art is too faint or too thin for a clean edge")
    if report["opaque_share"] < MIN_OPAQUE_SHARE:
        failures.append(f"the master is empty (opaque share {report['opaque_share']}, at least {MIN_OPAQUE_SHARE} needed): check the alpha or the key")
    if "hf" in report and not report["hf"]["within_tolerance"]:
        failures.append(f"the colour lock changed the high-frequency energy by more than {HF_TOLERANCE:.0%}: {report['hf']['ratio']} "
                        "(lower --lock-strength; a region of a colour of its own, such as a dome, takes --lock-reach DE)")
    return failures


def batch_provenance_path(local_root: Path, batch: str, prompt: str) -> Path:
    """ARC-DEV-3072: the record of an outbox image is the runner's `outbox/<batch>/<id>.provenance.json` (codex_batch) or, for an outbox filled by hand,
    `provenance/<batch>/<id>.json` (prompt_library.py provenance); the runner's record is taken first, the hand-made layout is the fallback and the error's path."""
    runner = local_root / "outbox" / batch / f"{prompt}.provenance.json"
    return runner if runner.is_file() else local_root / "provenance" / batch / f"{prompt}.json"


def load_source(args: argparse.Namespace, local_root: Path) -> tuple[Path, pngio.Image, dict | None]:
    if args.source:
        path = Path(args.source)
        provenance_path = Path(args.provenance) if args.provenance else None
    else:
        if not args.batch or not args.prompt:
            raise FitError("give --source FILE, or --batch B --prompt ID for an outbox image")
        path = local_root / "outbox" / args.batch / f"{args.prompt}.png"
        provenance_path = Path(args.provenance) if args.provenance else batch_provenance_path(local_root, args.batch, args.prompt)
    if not path.is_file():
        raise FitError(f"source image {path} not found")
    try:
        image = pngio.read(path)
    except pngio.PngError as error:
        raise FitError(f"{path}: {error}") from error
    record = None
    if provenance_path is not None and not args.no_provenance:
        if not provenance_path.is_file():
            raise FitError(f"provenance record {provenance_path} not found (SWI-GEN-6: run prompt_library.py provenance, or pass --no-provenance for a hand-made source)")
        record = read_json(provenance_path)
        if record.get("image_sha256") != sha256_file(path):  # type: ignore[union-attr]
            raise FitError(f"{path.name} differs from the image its provenance record {provenance_path.name} describes (hash mismatch)")
    elif not args.no_provenance:
        raise FitError("a source needs its generator provenance record (--provenance FILE), or --no-provenance for a hand-made source")
    return path, image, record  # type: ignore[return-value]


def provenance_record(part: dict, source_path: Path, source: pngio.Image, generator: dict | None, report: dict, master_bytes: bytes,
                      master: pngio.Image, date: str, rel_master: str, local_root: Path, key: str) -> dict:
    try:
        shown = str(source_path.resolve().relative_to(local_root.resolve()))
    except ValueError:
        shown = source_path.name
    record: dict = {"record": f"fit:{part['id']}", "tool": "tools/steamwoven_ui/shared/fit.py", "tool_version": TOOL_VERSION, "date": date,
                    "part": part["id"], "kind": part.get("kind"),
                    "master": {"file": rel_master, "size": [master.w, master.h], "sha256": sha256_bytes(master_bytes), "pixel_sha256": sha256_bytes(bytes(master.data))},
                    "source": {"file": shown, "sha256": sha256_bytes(source_path.read_bytes()), "size": [source.w, source.h], "crop": report["crop"],
                              "alpha": report["alpha"], "key": key if report["alpha"] == "key" else "none"},
                    "generator": generator, "limits": LIMITS}
    for k in ("key", "despill", "spill", "lock", "hf", "halo", "halo_final", "opaque_share", "alpha_crushed", "specks_removed_px", "source_decontaminated", "master_decontaminated"):
        if k in report:
            record["keying" if k == "key" else k] = report[k]
    return record


def run_fit(args: argparse.Namespace) -> dict:
    local_root = Path(args.local_root) if args.local_root else default_local_root()
    part = find_part(args.part, Path(args.manifest) if args.manifest else MANIFEST)
    if part["id"] in TOP_STRIP_PARTS:
        raise FitError(f"{part['id']} is made by top_strip_build.py alone (ARC-UI-3189)")
    if part["id"] in TOP_STRIP_SMALL:
        raise FitError(f"{part['id']} is made by top_strip_parts.py alone (ARC-UI-5835)")
    if part["id"] in CLOCK_SKY:
        raise FitError(f"{part['id']} is made by clock_fresco.py alone (ARC-UI-5921)")
    if part["id"] in BOTTOM_STRIP_PARTS:
        raise FitError(f"{part['id']} is made by {BOTTOM_STRIP_PARTS[part['id']]}.py alone (fit.BOTTOM_STRIP_PARTS)")
    if part["id"] in OWN_WRITERS:
        raise FitError(f"{part['id']} is made by {OWN_WRITERS[part['id']]}.py alone (fit.OWN_WRITERS)")
    if str(part.get("provenance")).startswith("rule:school_draw:"):
        raise FitError(f"{part['id']} is made by school_draw.py alone (ARC-UI-4224)")
    if part["id"] in SCROLL_ARROWS:
        raise FitError(f"{part['id']} is made by {SCROLL_ARROWS[part['id']]}.py alone (ARC-UI-5977)")
    if part["id"] in TOP_ROUND_PARTS:
        raise FitError(f"{part['id']} is made by top_round_build.py alone (ARC-UI-5869)")
    if part["id"] == FOLLOWER_FRAME:
        raise FitError(f"{part['id']} is made by follower_frame.py alone (ARC-UI-5677)")
    if part["id"] == HUD_RING:
        raise FitError(f"{part['id']} is made by hud_ring_build.py alone (ARC-UI-5881)")
    if part["id"] == MENU_RING:
        raise FitError(f"{part['id']} is made by menu_ring_build.py alone (ARC-UI-5992)")
    want = master_size(part, parse_size(args.size) if args.size else None)
    source_path, source, generator = load_source(args, local_root)
    try:
        crop = tuple(int(v) for v in args.crop.split(",")) if args.crop else None
    except ValueError:
        raise FitError(f"--crop {args.crop!r} must be four integers X,Y,W,H") from None
    if crop is not None and len(crop) != 4:
        raise FitError("--crop needs X,Y,W,H")
    if not 0.0 <= args.lock_strength <= 1.0:
        raise FitError(f"--lock-strength {args.lock_strength} must be between 0 and 1")
    lock_reach = getattr(args, "lock_reach", None)
    if lock_reach is not None and not (math.isfinite(lock_reach) and lock_reach > 0):
        raise FitError(f"--lock-reach {lock_reach} must be a positive number (dE)")
    materials = [m for m in args.material.split(",") if m] if args.material else []
    reference = sheet_reference(local_root, materials) if materials else None
    remove_spill = getattr(args, "despill", False)
    if remove_spill and getattr(args, "halo_limits", None):
        raise FitError("--halo-limits does not go with --despill: the spill gate replaces the halo limits")
    master, report = fit_image(source, want, crop, args.key, reference, args.lock_strength, args.force_lock, args.min_speck, args.soft_shadow, remove_spill, getattr(args, "lock_reach", None))  # type: ignore[arg-type]
    halo_limits = tuple(float(v) for v in args.halo_limits.split(",")) if getattr(args, "halo_limits", None) else None
    if halo_limits is not None:
        if len(halo_limits) != 2 or not all(math.isfinite(v) and 0 < v for v in halo_limits):
            raise FitError("--halo-limits needs MEAN,P95 as two finite positive numbers")
        if halo_limits[0] > HALO_OVERRIDE_MAX[0] or halo_limits[1] > HALO_OVERRIDE_MAX[1]:
            raise FitError(f"--halo-limits {halo_limits[0]},{halo_limits[1]} is above the cap {HALO_OVERRIDE_MAX[0]},{HALO_OVERRIDE_MAX[1]}: the art is not a cut-out this gate can describe")
    failures = gates(report, want, halo_limits)  # type: ignore[arg-type]
    masters = Path(args.masters) if args.masters else local_root / "masters"
    target = masters / f"{part['id']}.png"
    blob = pngio.encode(master)
    report.update({"part": part["id"], "master_file": str(target), "master_sha256": sha256_bytes(blob), "gates": "FAIL" if failures else "PASS",
                   "dry_run": bool(args.dry_run)})
    if failures:
        raise GateError(failures, report)
    date = args.date or datetime.date.today().isoformat()
    record = provenance_record(part, source_path, source, generator, report, blob, master, date, str(target), local_root, args.key)
    if halo_limits is not None:
        record["limits"] = {**record["limits"], "halo_override": {"mean_de": halo_limits[0], "p95_de": halo_limits[1], "cap": list(HALO_OVERRIDE_MAX)}}
    report["record"] = record
    if target.exists() and not args.replace:
        raise FitError(f"master {target} exists; pass --replace to overwrite it")
    if args.dry_run:
        return report
    target.parent.mkdir(parents=True, exist_ok=True)
    # beside masters of the task's own folder, laid out as `kit_install.py parts --from` reads it; never into the shared kit (kit_guard.py)
    records = masters if args.masters and kit_guard.is_shared(local_root / "provenance" / "fit") else local_root
    record_path = records / "provenance" / "fit" / f"{part['id']}.json"
    record_path.parent.mkdir(parents=True, exist_ok=True)
    for path, data in ((record_path, (json.dumps(record, indent=2) + "\n").encode("utf-8")), (target, blob)):  # the record first: a master never lacks its record
        temp = path.with_name(path.name + ".tmp")
        try:
            temp.write_bytes(data)
            os.replace(temp, path)
        finally:
            temp.unlink(missing_ok=True)
    report["record_file"] = str(record_path)
    return report


def describe(report: dict) -> str:
    halo = report["halo"]
    rim_note = f", rim shading {halo['rim_pixels']} px (undirected mean {halo['raw_mean_de']}, p95 {halo['raw_p95_de']})" if halo.get('rim_pixels') else ''
    lines = [f"{'DRY-RUN ' if report.get('dry_run') else ''}fit {report['part']} -> {report['size'][0]}x{report['size'][1]}  {report['gates']}",
             f"  alpha: {report['alpha']}  crop {report['crop']}  specks removed {report['specks_removed_px']} px  alpha crushed {report['alpha_crushed']}",
             f"  halo: {halo['measured']} edge pixels, mean dE {halo['mean_de']} (limit {HALO_MEAN_DE}), p95 {halo['p95_de']} (limit {HALO_P95_DE}), orphans {halo['orphans']}{rim_note}; after the safety net p95 {report['halo_final']['p95_de']}"
             + (f" (dE not gated: --despill; orphans of the master {report['halo_final']['orphans']})" if "spill" in report else "")]
    if "spill" in report:
        spill = report["spill"]
        lines.append(f"  despill #{''.join(f'{v:02X}' for v in spill['colour'])}: {report['despill']['pixels']} edge pixels cleaned ({report['despill']['without_clean_art']} without clean art), {report['despill']['haze_removed']} haze pixels removed; "
                     f"key-coloured after: edge {spill['edge_tinted']} of {spill['edge_pixels']}, ring behind it {spill['ring_tinted']}, all behind it {spill['interior_tinted']} of {spill['interior_pixels']}")
    if "lock" in report:
        for m in report["lock"]["materials"]:
            lines.append(f"  lock {m['material']}: shift L*a*b* {m['shift']} (dE {m['shift_de']}), {m['blocks']} blocks")
        lines.append(f"  high-frequency energy ratio {report['hf']['ratio']}  (tolerance {HF_TOLERANCE:.0%})")
    lines.append(f"  master {report['master_file']}  sha256 {report['master_sha256']}")
    return "\n".join(lines)


# --- self test and CLI -------------------------------------------------------------------------------------------------------------------

def synthetic_disc(size: int, background: tuple[int, int, int] | None) -> pngio.Image:
    """A brass-coloured disc with a darker outline, anti-aliased, on a flat background or (background None) on transparent. No art."""
    image = pngio.Image(size, size, bytearray(size * size * 4), source_alpha=background is None)
    c, radius = (size - 1) / 2, size * 0.36
    for y in range(size):
        for x in range(size):
            d = math.hypot(x - c, y - c)
            cover = max(0.0, min(1.0, radius + 0.5 - d))
            ring = 1.0 if d > radius - size * 0.04 else 0.0
            fg = (160 - 40 * ring + (x % 5) * 3, 128 - 30 * ring + (y % 4) * 3, 72 - 12 * ring)
            o = (y * size + x) * 4
            if background is None:
                image.data[o:o + 4] = bytes((*(round(v) for v in fg), round(255 * cover)))
            else:
                image.data[o:o + 4] = bytes((*(round(cover * f + (1 - cover) * b) for f, b in zip(fg, background)), 255))
    return image


def self_test() -> list[str]:
    """Synthetic disc only (no game file): keyed on magenta and with real alpha, both fitted to a 6 px grid size and checked by the gates."""
    failures = []
    for label, source, key in (("keyed", synthetic_disc(96, (255, 0, 255)), "border"), ("alpha", synthetic_disc(96, None), "none")):
        master, report = fit_image(source, (180, 180), key=key)
        problems = gates(report, (180, 180))
        if (master.w, master.h) != (180, 180) or problems:
            failures.append(f"{label} disc: {problems}")
        if pngio.encode(fit_image(source, (180, 180), key=key)[0]) != pngio.encode(master):
            failures.append(f"{label} disc: a second run gave other bytes")
    return failures


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=(__doc__ or "").split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("self-test")
    f = sub.add_parser("fit")
    f.add_argument("part")
    f.add_argument("--batch")
    f.add_argument("--prompt")
    f.add_argument("--source")
    f.add_argument("--provenance")
    f.add_argument("--no-provenance", action="store_true")
    f.add_argument("--size")
    f.add_argument("--crop")
    f.add_argument("--key", default="none")
    f.add_argument("--material")
    f.add_argument("--lock-strength", type=float, default=1.0)
    f.add_argument("--lock-reach", type=float, default=None, help="dE: a region farther than this from every named material (a dome of its own colour) is left unlocked")
    f.add_argument("--force-lock", action="store_true")
    f.add_argument("--halo-limits", help="MEAN,P95: a recorded override of the halo gate for a textured or hair-thin cut-out (capped; the safety net still recolours the band)")
    f.add_argument("--despill", action="store_true", help="a keyed cut-out of a thin or textured object: remove the key colour from the edge and gate the colour left instead of the halo dE")
    f.add_argument("--soft-shadow", action="store_true", help="the part carries a designed soft shadow (an end cap): shadow pixels away from the art are not orphans")
    f.add_argument("--min-speck", type=int, default=MIN_SPECK)
    f.add_argument("--date")
    f.add_argument("--local-root")
    f.add_argument("--masters")
    f.add_argument("--manifest")
    f.add_argument("--replace", action="store_true")
    f.add_argument("--dry-run", action="store_true")
    f.add_argument("--json", action="store_true")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        failures = self_test()
        print("FIT self-test " + ("PASS" if not failures else "FAIL: " + "; ".join(failures)))
        return 1 if failures else 0
    try:
        report = run_fit(args)
    except FitError as error:
        print(f"FIT error: {error}", file=sys.stderr)
        return 2
    except GateError as error:
        print(describe(error.report))
        for failure in error.failures:
            print(f"  GATE FAILED: {failure}", file=sys.stderr)
        return 1
    print(json.dumps(report, indent=2) if args.json else describe(report))
    return 0


if __name__ == "__main__":
    sys.exit(main())
