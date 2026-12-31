"""ARC-DEV-2454: make the kit manifest `tools/steamwoven_ui/kit.json` from the census of docs/ui (identifiers, sizes and verdicts only).

    python3 -B tools/steamwoven_ui/kit/build_kit.py            write kit.json
    python3 -B tools/steamwoven_ui/kit/build_kit.py --check    fail when kit.json differs from what the census gives

Rules (TRD SWI-KIT-1..3, SWI-BDR-8, SWI-LAY-7):
- One part per original art file; arts that are one file (same name and size, such as `cncl_big` 32 and 202) are one part whose
  `source_arts` lists every number (SWI-KIT-3). The 25 files without a message number are named `file:NAME`.
- Master size = the original unit size x 3.6 (the 2880 x 2160 composition is 800 x 600 units), snapped to the 6 px grid with halves up, so
  800 x 400 is 2880 x 1440, 358 x 400 is 1290 x 1440 (SWI-BDR-5) and the strips 41 and 159 units are 150 and 570 px: the strips' heights are the
  grid choice 150 / 570, fixed by #2927 (ARC-UI-2927; the units 147.6 / 572.4 are off the grid, so only the grid heights bake to the four steps exactly).
- Parts no original art feeds are rows of their own with an open size (`size_basis` "open", fixed by their batch issue): the four end caps, the
  materials of the material sheet, the grid layers painted into arts 221 and 365 today, and the corner and rivet decor.
- No pixels, no full-width board, no outward backdrop and no gap wood (SWI-BDR-8): none of them is a part.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.controls import button_kit, hardware_kit, popup_kit, ring_kit, disc_kit, flat_button_kit, ring_button_kit, round_kit, small_kit  # noqa: E402
from tools.steamwoven_ui.kit import census as census_mod, fixtures, kit_check, production_check  # noqa: E402
from tools.steamwoven_ui.inventory import doll_rim, follower_plate, window_parts, parchment_kit  # noqa: E402
from tools.steamwoven_ui.sheet import label_parts, sheet_parts, school_kit  # noqa: E402
from tools.steamwoven_ui.shared import fit  # noqa: E402
from tools.steamwoven_ui.strips import gauge_kit, hardware_build  # noqa: E402
from tools.steamwoven_ui.maps import marker_kit  # noqa: E402
from tools.steamwoven_ui.schematics import wide_button_kit, tab_kit  # noqa: E402
from tools.steamwoven_ui.menus import big_button_kit  # noqa: E402
from tools.steamwoven_ui.books import note_tab_kit  # noqa: E402

MANIFEST = Path(__file__).resolve().parents[1] / "kit.json"

# ARC-UI-2485 (B-ICONS, owner decision 2026-11-24): the pictures the pack cannot serve are made BY RULE from the original's own frames (`icon_rule.py upscale`, no Codex),
# so these parts are masters: the eight map indicators (jump, turn-based, waypoint, scroll lines in the iso and top-down looks) and the nine arts the pack has no frame for
# (the eight scroll cursors and `scroll_not`). `hoverover` (468) and `BlockedShot` (845) are NOT here: the pack serves them through the identical arts `hoverunder` and
# `magic-tech-penalty` (the audit #3144 looked them up by name and listed them as frameless), and its redraws are better than a rule's. Art numbers of the census.
ICON_RULE_ARTS = frozenset({"350", "351", "475", "476", "614", "615", "672", "673", "678", "679", "680", "681", "682", "683", "684", "685", "686"})
# ARC-UI-2486 (B-SCHEMATIC): the record pictures with a constructor ink layer (a Codex drawing through `schematic.py`, TRD "Schematic record constructor"). They are
# masters: every one is accepted by the owner and installed (ARC-UI-6869). Slice 1; arts 520 and 526 were refused and are not here; 510 was redrawn and accepted with slice 2 (#4494).
# Slice 2 (ARC-UI-4240), accepted by the owner on 2026-12-26; arts 534, 540, 544 and 552 were refused by the picture service and are not here.
# Slice 3 (ARC-UI-4241), accepted by the owner on 2026-12-27; arts 600, 618, 621, 622 and 659 were refused and are not here, 562 is blank, 592 is the picture of 513 (one part).
# Slice 4 (ARC-UI-4242), accepted by the owner on 2026-12-27; 692 and 699 equal picture 598 pixel by pixel and take its layer (slice 3); 697, 701, 704 and 708 were refused and are not here.
# Slice 5 (ARC-UI-4243), accepted by the owner on 2026-12-27; arts 710, 715-720, 722, 723, 725 and 726 were refused and are not here; 727-730 take the drawing of 598.
SCHEMATIC_GENERATED_ARTS = frozenset({"366", "510", "511", "512", "513", "514", "515", "516", "517", "518", "519", "521", "522", "523", "524", "525", "527", "528", "529", "530", "531", "532", "533", "535", "536", "537", "538", "539", "541", "542", "543", "545", "546", "547", "548", "549", "550", "551", "553", "554", "569", "589", "590", "591", "593", "594", "595", "596", "597", "598", "599", "619", "657", "658", "660", "661", "662", "663", "664", "689", "690", "691", "692", "693", "694", "695", "696", "698", "699", "700", "702", "703", "705", "706", "707", "709", "711", "712", "713", "714", "721", "724", "727", "728", "729", "730"})
# Slice 6 (ARC-UI-4244), accepted by the owner on 2026-12-27; 732 and 742 are the drawing of 598. Arts 735, 736, 741, 743, 789 and 821 were refused then by the picture
# service (735, 789 and 821 came later, below), nor is 767 here, which waits for the equal picture 622.
SCHEMATIC_GENERATED_ARTS |= {"731", "732", "733", "734", "737", "738", "739", "740", "742", "768", "769", "790", "807"}
# ARC-UI-6347: refused records that came back when asked beside a peaceful picture, accepted by the owner on 2026-12-29 and 2026-12-30. Refused again then: 520, 526, 540, 544,
# 618, 621, 622 (and so its equal picture 767), 708, 717 to 720, 725 and 741; 529 too, which had an older picture; 722, 723, 736 and 743 were not asked again. All these came from another service, below.
SCHEMATIC_GENERATED_ARTS |= {"534", "552", "600", "659", "697", "701", "704", "710", "715", "716", "726", "735", "789", "821"}
# ARC-UI-6347: the records left after that, drawn by the owner's other image service (`schematic_other.py`), accepted by the owner on 2026-12-31; 529 takes the place
# of its older Codex picture, 767 is the picture of 622.
SCHEMATIC_OTHER_SERVICE_ARTS = frozenset({"520", "526", "529", "540", "544", "618", "621", "622", "708", "717", "718", "719", "720", "722", "723", "725", "736", "741", "743", "767"})
SCHEMATIC_GENERATED_ARTS |= SCHEMATIC_OTHER_SERVICE_ARTS
PLATE_STATES = ["idle", "hover", "pressed", "disabled"]  # SWI-KIT-5: one button size's states are generated together
FAMILY_OF_BATCH = {"B-BOARD": "BOARD", **{f"BD-{c}": f"BD-{c}" for c in "ABCDEFGH"}}


snap = kit_check.snap  # original units -> master px on the 6 px grid (units x 3.6, halves up)
ART_NOTES = {
    "2": "census: a solid black fill, no kit part needed; kept as the row of the not-built credits and View Intro screens (M13) until a batch drops it",
    "330": "census: the network lobby backdrop is out of scope (M14, not built); kept as a row until a batch or the owner drops it",
}


def window_anchor(text: str) -> str:
    """The census' anchor text of a window -> the kit's anchor class."""
    lowered = text.lower()
    if lowered.startswith("top strip"):
        return "top-strip"
    if lowered.startswith("bottom strip"):
        return "bottom-strip"
    if "left edge" in lowered:
        return "window-edge"
    if lowered.startswith("full screen"):
        return "composition"
    if "panel" in lowered or "two strips" in lowered:
        return "zone"
    if "pop-up" in lowered:
        return "overlay"
    if "lens" in lowered:
        return "window"
    return "world"  # follows an object or the cursor, the play view's corners, the hidden-interface mode


def slug(name: str) -> str:
    return re.sub(r"[^a-z0-9]+", "_", name.lower()).strip("_")


def part_anchor(kind: str, size: tuple[int, int], windows: tuple[str, ...], classes: dict[str, str]) -> str:
    if kind == "cursor":
        return "cursor"
    if kind == "board":
        return "top-strip" if size[1] < 300 else "bottom-strip"
    if kind == "backdrop":
        return "composition" if size == kit_check.COMPOSITION else "zone"
    found = {classes[w] for w in windows}
    return found.pop() if len(found) == 1 else "window"  # shared by windows of different places, or by none: placed by its window


def new_part(ident: str, kind: str, anchor: str, used_by: list[str], family: str | None, batch: str | None, note: str,
             layers: list[str] | None = None, states: list[str] | None = None, master: bool = False, provenance: str | None = None) -> dict:
    return {"id": ident, "kind": kind, "size": None, "size_basis": "open", "anchor": anchor, "layers": layers or [], "states": states or [],
            "used_by": used_by, "source_arts": [], "family": family, "batch": batch, "provenance": provenance or (f"fit:{ident}" if master else None),
            "status": "master" if master else "planned", "frames": 1,
            "note": note}


CAP_WIDTH, BAR_WIDTH = 72, 24  # ARC-UI-2927: an end cap's master width and its brass bar (the rest is the soft shadow)
STRIP_HEIGHT = {"top": 150, "bottom": 570}
FIXTURE_BATCH = {"G05": "BD-B", "G15": "BD-F"}  # the window family of a fixture's first window; every other fixture is the inventory family's (BD-A)


CUT_TASKS = {"label_parts": "ARC-UI-3299", "sheet_parts": "ARC-UI-3321", "sheet_sockets": "ARC-UI-5989", "window_parts": "ARC-UI-3474", "follower_plate_build": "ARC-UI-5995", "doll_rim": "ARC-UI-5443", "count_icons": "ARC-UI-3315"}  # the tools that make a fixture `fixtures.py` does not draw, and their tasks


def fixture_tool(fixture: fixtures.Fixture) -> str:
    """ARC-DEV-4095: the module whose table makes this fixture's master; the provenance record names it, so a fixture no tool makes is an error."""
    if not fixture.cut:
        return "fixtures"
    if fixture.ident in sheet_parts.REMADE:                   # the module itself needs the private venv
        return "sheet_sockets"
    for module in (label_parts, sheet_parts, window_parts, follower_plate):
        if fixture.ident in module.BY_ID or module is sheet_parts and fixture.ident == sheet_parts.NEEDLE:
            return "follower_plate_build" if module is follower_plate else module.__name__.rsplit(".", 1)[-1]     # the drawing itself needs the private venv
    if fixture.ident == doll_rim.SMALL_ID:
        return "doll_rim"
    if fixture.ident == "fixture.count_icons":  # the module itself needs the private venv
        return "count_icons"
    raise ValueError(f"fixture {fixture.ident}: marked cut, but no cutting tool makes it")


def fixture_part(fixture: fixtures.Fixture) -> dict:
    """ARC-UI-3098: a required detail the old window arts painted into themselves, a part of its own at the size of its place in the original (cut from the player's HD pack; the item cell by rule, `fixtures.py`; the count signs from Codex sheets, `count_icons.py`)."""
    batch = FIXTURE_BATCH.get(fixture.windows[0], "BD-A")
    kind = "grid" if fixture.ident.startswith("grid.") else "fixture"
    tool = fixture_tool(fixture)
    how = ("no original art, drawn by fixtures.py (ARC-UI-3098)" if tool == "fixtures" else
           f"cut from the player's own HD {'pack' if fixture.ident == sheet_parts.NEEDLE else 'frame'} by {tool}.py ({CUT_TASKS[tool]})")
    if tool == "window_parts" and window_parts.BY_ID[fixture.ident].find == "rule":
        task = "ARC-UI-4632" if fixture.ident == "fixture.panel_divider_shade" else "ARC-UI-4613"
        how = f"drawn by rule from numbers measured on the original, by window_parts.py ({task})"
    if fixture.ident == window_parts.MOVED:
        how = "made from the original with three round holes by schem_rounds.py (ARC-UI-5742), once cut from the HD frame by window_parts.py"
    if tool == "sheet_sockets":
        how = "made from the original's own light by sheet_sockets.py (ARC-UI-5989)"
    if tool == "doll_rim":
        how = "rims, shadow and grid by rule, curls from the player's own HD frame, by doll_rim.py"
    if tool == "follower_plate_build":
        how = "by follower_plate_build.py (ARC-UI-5995; places: follower_plate.py)"
    if tool == "count_icons":
        how = "two Codex sheets, place, light, hue and shadow by art 221"
    part = new_part(fixture.ident, kind, "zone" if kind == "grid" else "window", list(fixture.windows), batch, batch, f"{fixture.note}; {how}",
                    master=True, provenance=f"rule:{tool}:{fixture.ident}")
    part["size"], part["size_basis"] = list(fixture.master), "placed"
    return part


def schematic_page_parts() -> list[dict]:
    """ARC-UI-2933: layers 1 and 3 of the schematic record constructor, in the box of `fixture.schem_page`; the viewer draws them (ARC-UI-4230)."""
    rows = (("fixture.schem_paper", "fixture", "window", "codex",
             "the unruled parchment sheet at 193, 6 with the two component boxes and the bracket: a Codex blank sheet, tone and outline by rule; no own shadow right of the tabs' rail (schematic_surface.py, ARC-UI-2933, ARC-UI-4352)"),
            ("grid.schematic", "grid", "zone", "rule",
             "the ruling of the sheet as its own SUBTRACTED layer in the sheet's box (RGB the levels taken away, alpha the coverage), by rule from art 365 (schematic_surface.py, ARC-UI-2933)"))
    parts = []
    for ident, kind, anchor, source, note in rows:
        part = new_part(ident, kind, anchor, ["G15"], "BD-F", "BD-F", note, master=True, provenance=f"{source}:schematic_surface:{ident}")
        part["size"], part["size_basis"] = list(fixtures.BY_ID["fixture.schem_page"].master), "placed"
        parts.append(part)
    return parts


def reading_desk_part() -> dict:
    """ARC-UI-2931: the desk under the reading window's sheets. No original art is the bare desk: it is painted into every sheet's art."""
    part = new_part(READING_DESK, "backdrop", "zone", ["G16"], "BD-D", "BD-D", f"{READING_WOOD}; the sheets lie on it", master=True, provenance=f"codex:reading_backdrop:{READING_DESK}")
    part["size"], part["size_basis"] = list(READING_DESK_SIZE), "rule"
    return part


def menu_ring_parts() -> list[dict]:
    """ARC-UI-2934: the rings of the two-strip menus' sockets, which the original paints into its backgrounds; the backgrounds carry none (owner 2026-12-11)."""
    rows = (("hardware.delete_ring", ["M05", "M06"], "the ring round the Delete button (art 32), from arts 745 and 32"),
            ("hardware.portrait_ring", ["M07", "M08"], "the ring round the two portrait arrows (arts 283, 284), from art 766"),
            ("hardware.bar_ring", ["M08"], "the ring round the six arrows on the bars (arts 757, 758), from art 765"),
            ("hardware.choice_ring", [], "the ring round the two buttons of arts 322 and 333, from art 333"))
    parts = []
    for ident, windows, note in rows:
        part = new_part(ident, "hardware", "window", windows, "BD-G", "BD-G", f"{note}; round by construction, its cast shadow with it; {MENU_MADE}", provenance=f"rule:menu_backdrop:{ident}")
        part["status"] = "master"
        parts.append(part)
    return parts


def toggle_part() -> dict:
    """ARC-UI-5675: frame 1 of art 747, the info button with the info hidden."""
    ident = f"{TOGGLE}_down"
    part = new_part(ident, "hardware", "zone", ["M05", "M06"], None, "B-HARDWARE", f"art 747's frame 1, the save's info hidden: {TOGGLE_NOTE}", master=True, provenance=f"rule:toggle_kit:{ident}")
    part["size"], part["size_basis"] = [120, 120], "rule"
    return part


def map_button_parts() -> list[dict]:
    """ARC-UI-6769: frame 1 of the world map's Zoom and Whole map buttons, the lamp lit."""
    out = []
    for ident, (art, size, _) in MAP_BUTTONS.items():
        part = new_part(f"{ident}_pressed", "plate", "zone", ["G12", "G13", "G14"], None, "B-BUTTONS", f"art {art}'s frame 1, the lamp lit: {MAP_BUTTON_NOTE}", states=["pressed"], master=True,
                        provenance=f"rule:map_buttons:{ident}_pressed")
        part["size"], part["size_basis"] = list(size), "rule"
        out.append(part)
    return out


def new_parts() -> list[dict]:
    parts = [
        new_part(f"cap.{strip}_strip_{side}", "cap", f"{strip}-strip-{side}-end", [window], "BOARD", "B-BOARD",
                 f"end cap of the {strip} HUD strip's {side} end: a brass edge and a soft shadow on the world (SWI-LAY-12); no original art; "
                 f"size {CAP_WIDTH} x {STRIP_HEIGHT[strip]} fixed by #2927 (a {BAR_WIDTH} px brass bar at the inner edge, the shadow outward)", master=True)
        for strip, window in (("top", "H01"), ("bottom", "H02")) for side in ("left", "right")]
    for material in ("wood", "dark_wood", "brass", "iron", "paper", "parchment"):
        parts.append(new_part(f"material.{material}", "material", "none", [], None, None,
                              "surface of the material sheet (#2455, #2456); no original art; size fixed with the sheet"))
    parts.extend(fixture_part(fixture) for fixture in fixtures.FIXTURES)
    parts.extend(schematic_page_parts())
    for decor in ("corner_piece", "rivet"):
        parts.append(new_part(f"decor.{decor}", "decor", "none", [], None, "B-HARDWARE",
                              "ornament that is not hardware; no original art; size fixed by #2481"))
    parts.extend(square_hud_parts())
    parts.extend(round_hud_parts())
    parts.extend(hud_hardware_parts())
    parts.extend(lens_ring_parts())
    parts.extend(sheet_tab_ring_parts())
    parts.extend(cycle_ring_parts())
    parts.extend(pane_ring_parts())
    parts.extend(top_rivet_parts())
    parts.append(load_watch_part())
    parts.append(wide_button_part())
    parts.extend(tab_pressed_parts())
    parts.extend(note_tab_pressed_parts())
    return parts


def wide_button_part() -> dict:
    """ARC-UI-3271, B-BUTTONS: the schematic window's wide round button (bar, ring, two wells; baked into art 365) as one part, PACK FIRST: the old HD pack's frame, an analytic alpha and the soft shadow, by `wide_button_kit.py`."""
    return new_part(wide_button_kit.PART, "plate", "window", ["G15"], "BD-F", "B-BUTTONS",
                    "the schematic window's wide round button (brass bar, ring round the dome, two wells open); pack first: the old HD pack's frame of art 365 + analytic alpha + soft shadow, "
                    "wide_button_kit.py, 600 x 354; size open",
                    master=True, provenance=f"rule:wide_button_kit:{wide_button_kit.PART}")


def tab_pressed_parts() -> list[dict]:
    """ARC-UI-4331, B-BUTTONS: the pressed (selected) face of each discipline tab of the schematic window, art frame 1, cut the same way as the idle face by `tab_kit.py` (pack first)."""
    return [new_part(tab_kit.part_ids(name)[1], "plate", "zone", ["G15"], None, "B-BUTTONS",
                     f"art {art}'s pressed frame (frame 1, the selected discipline), cut the same way as the idle face; tab_kit.py, a {tab_kit.MASTER[0]} x {tab_kit.MASTER[1]} canvas, so the size is open",
                     states=["pressed"], master=True, provenance=f"rule:tab_kit:{tab_kit.part_ids(name)[1]}")
            for name, art in tab_kit.TABS]


def note_tab_pressed_parts() -> list[dict]:
    """ARC-UI-3309, B-BUTTONS: the lit (selected) face of each of the logbook's seven note tabs, art frame 1, made by `note_tab_kit.py` from the idle flag (the pack's own lit frame carries a ghost symbol)."""
    return [new_part(note_tab_kit.part_ids(stem)[1], "plate", "zone", ["G11"], None, "B-BUTTONS",
                     f"art {art}'s lit frame (selected tab): the idle flag slid, left side open to the page, lifted in tone; "
                     f"note_tab_kit.py, {note_tab_kit.MASTER[0]} x {note_tab_kit.MASTER[1]}, size open",
                     states=["pressed"], master=True, provenance=f"rule:note_tab_kit:{note_tab_kit.part_ids(stem)[1]}")
            for _key, art, stem, _off in note_tab_kit.TABS]


def hud_hardware_parts() -> list[dict]:
    """ARC-UI-2481, slice 1 of B-HARDWARE: the metal of the two HUD strips, and ARC-UI-3260, slice 2: the metal of the menu screens' two strips (kit layers over the strip art, SWI-LAY-12), Codex sheets (hardware_build.py);
    a part placed several times (the ten slot frames, the four socket rings, the rail unit) is one master, a right-hand detail that mirrors the left one is its mirror."""
    parts = []
    menu_windows = ["M05", "M06", "M07", "M08", "M09", "M10"]   # ARC-UI-3260, slice 2: the metal of the menu screens' strips (census M05 to M10)
    for ident in hardware_build.HARDWARE_ORDER:
        info = hardware_build.PARTS[ident]
        strips = {instance[0] for instance in info["instances"]}
        used_by = (["H01"] if "board.inttop" in strips else []) + (["H02"] if "board.intbotom" in strips else []) + (menu_windows if strips & {"board.charcreatetopbar", "board.charcreatebottombar"} else [])
        top = info["strip"] in ("board.inttop", "board.charcreatetopbar")
        what = "mirror of " + info["mirror_of"].split(".")[1] if info.get("mirror_of") else "drawn once"
        parts.append(new_part(ident, "hardware", "top-strip" if top else "bottom-strip", used_by, None, "B-HARDWARE",
                              f"{info['note']}; a layer over the strip art ({what}); hardware_build.py, {'ARC-UI-3260' if info['strip'].startswith('board.charcreate') else 'ARC-UI-2481'}{', edges by menu_plate_edge.py, ARC-UI-5988' if ident.startswith('hardware.menu_plate') else ''}; open size", master=True))
    return parts


def lens_ring_parts() -> list[dict]:
    """ARC-UI-3261 (B-HARDWARE slice 3): the whole lens ring, a new part of an open size (the art's square plus 18 px on every side, centred on the lens) in two looks: open circle and with the dark fill of art 367. The
    eight lens arts' own rows hold the same ring on the art's own square (a drop-in for the old art; the old art clipped the ring where the circle touches its edge, so those four places are cut there)."""
    return [new_part(ident, "hardware", "window", used, None, "B-HARDWARE", LENS_RING_NOTE, master=True, provenance=f"rule:lens_ring_build:{ident}")
            for ident, used in (("hardware.lens_ring", ["G01", "G02", "G03", "G04", "G05", "G10", "G11", "G12", "G13", "G14", "G15", "G16", "G17", "H22", "M04", "M05", "M06", "M10"]),
                                ("hardware.lens_ring_filled", []))]


def sheet_tab_ring_parts() -> list[dict]:
    """ARC-UI-4488 (owner decision 2026-12-11, option C of #2929): the one brass ring of each of the character sheet's three tabs (arts 34, 35, 36), a hardware part of its own like the strips' rings. The window background carries no ring and
    the tab faces are domes with none; the part is the strips' generated ring re-toned to the profile of the original's socket ring in art 22 (`sheet_tab_kit.py`, `ring_retone.py`), 198 x 192 px (55 x 53 units) with its own shadow."""
    return [new_part("hardware.sheet_tab_ring", "hardware", "window", ["G05", "G10", "M09"], "BD-B", "B-HARDWARE",
                     "the brass ring of a character sheet tab (arts 34 to 36), over the tab's dome: the strips' ring re-toned to the original socket ring's profile, "
                     "own shadow; sheet_tab_kit.py, ARC-UI-4488; 198 x 192 px",
                     master=True, provenance="rule:sheet_tab_kit:hardware.sheet_tab_ring")]


def cycle_ring_parts() -> list[dict]:
    """ARC-UI-4716: the one brass ring of each of the two sockets of the follower barter's cycle buttons (arts 757, 758), a hardware part of its own like the other socket rings (owner rule 2026-12-11): the plate carries none."""
    return [new_part("hardware.cycle_ring", "hardware", "window", ["G03"], "BD-A", "B-HARDWARE",
                     "the brass ring of a follower barter cycle button socket (arts 757, 758), laid twice, centred: a true circle with the original's light by angle, common brass; "
                     "cycle_ring_build.py, ARC-UI-5976; 108 x 108 px",
                     master=True, provenance="rule:cycle_ring_build:hardware.cycle_ring")]


def load_watch_part() -> dict:
    """The load screen's watch as the owner chose it on 2026-12-31 (ARC-UI-6768): the 30 frames of art 601 in one picture, six in a row."""
    part = new_part("hardware.loadwatch", "hardware", "world", ["H10"], None, "B-HARDWARE",
                    "864 x 900 px: art 601 whole, its 30 frames of 144 x 180 px six in a row: the HD pack's dial and hands in an even case with the metal of the original's by measure; watch_build.py, ARC-UI-6768",
                    master=True, provenance="rule:watch_build:hardware.loadwatch")
    part["frames"] = 30
    return part


def top_rivet_parts() -> list[dict]:
    """The three rivets of the top strips' iron ends that do not stand in the light of `hardware.hud_top_rivet` (ARC-UI-5885, ARC-UI-6168)."""
    return [new_part(ident, "hardware", "top-strip", ["H01", "M05", "M06", "M07", "M08", "M09", "M10"], None, "B-HARDWARE", TOP_STRIP_SMALL_NOTES[ident],
                     master=True, provenance=f"rule:top_strip_parts:{ident}") for ident in fit.TOP_RIVETS]


def pane_ring_parts() -> list[dict]:
    """The one brass ring of the round buttons in the panes of the bottom strip (arts 200 and 298), laid by the game round Done, Clear, Cancel and OK (ARC-UI-5939)."""
    return [new_part("hardware.pane_ring", "hardware", "window", ["H05", "H09"], "BD-B", "B-HARDWARE", BOTTOM_STRIP_NOTES["hardware.pane_ring"],
                     master=True, provenance="rule:strip_panes:hardware.pane_ring")]


def square_hud_parts() -> list[dict]:
    """ARC-UI-2482, slice 1 of B-BUTTONS: the five square buttons of the top strip. Besides the plates and the lit faces (rows from the census, set to master below) each button has a glyph in two looks
    and the hover and pressed overlays (and, for the four lit arts with a second frame, the lit face's pressed overlay), made BY RULE from the original's frames by `button_kit.py` (no Codex)."""
    parts = []
    for b in button_kit.BUTTONS:
        for ident, states, what in ((f"glyph.{b.name}", ["idle"], f"the symbol of art {b.art} as the idle frame shows it over the plate"),
                                    (f"glyph.{b.name}_lit", ["hover", "pressed"], f"the symbol of art {b.art} lit (the lit art {b.on_art}'s frame 0: red, with its glow)"),
                                    (f"plate.{b.name}_hover", ["hover"], f"overlay of art {b.art}'s hover frame over its idle frame (the symbol turns red and glows)"),
                                    (f"plate.{b.name}_pressed", ["pressed"], f"overlay of art {b.art}'s pressed frame over its idle frame (the symbol turns red, the inset darkens)")):
            parts.append(new_part(ident, "plate" if ident.startswith("plate.") else "glyph", "top-strip", ["H01"], None, "B-BUTTONS",
                                  f"{what}; button_kit.py draws it from the original frames (no Codex), a 120 x 120 canvas of the whole 34-unit frame, so the size is open",
                                  states=states, master=True, provenance=f"rule:button_kit:{ident}"))
        if b.on_art != 561:  # Character's lit art has one frame
            parts.append(new_part(f"state.{b.on_name}_pressed", "state", "top-strip", ["H01"], None, "B-BUTTONS",
                                  f"overlay of the lit art {b.on_art}'s pressed frame over its frame 0; button_kit.py draws it from the original frames (no Codex), a 120 x 120 canvas, so the size is open",
                                  states=["pressed"], master=True, provenance=f"rule:button_kit:state.{b.on_name}_pressed"))
    return parts


def round_hud_parts() -> list[dict]:
    """ARC-UI-3202, slice 2 of B-BUTTONS: the four round buttons of the bottom strip (arts 470 to 473) and the ball of the Fate Points and Sleep buttons (art 137). Besides the plates (rows from the census, set to
    master below) each round button has its glyph and the hover and pressed overlays, the ball its two empty glyphs and the pressed overlay, made BY RULE from the original's frames by `round_kit.py` (no Codex)."""
    parts = []
    for b in round_kit.ROUND_BUTTONS:
        for ident, kind, states, what in ((f"glyph.{b.name}", "glyph", ["idle"], f"the symbol of art {b.art} as the idle frame shows it over the plate"),
                                          (f"plate.{b.name}_hover", "plate", ["hover"], f"overlay of art {b.art}'s hover frame over its idle frame (the symbol turns lit and glows)"),
                                          (f"plate.{b.name}_pressed", "plate", ["pressed"], f"overlay of art {b.art}'s pressed frame over its idle frame (the lit symbol, and the plate darkened where the original darkens it)")):
            parts.append(new_part(ident, kind, "bottom-strip", ["H02"], None, "B-BUTTONS",
                                  f"{what}; round_kit.py draws it from the original frames (no Codex), a 138 x 138 canvas, so the size is open",
                                  states=states, master=True, provenance=f"rule:round_kit:{ident}"))
    for glyph in round_kit.BALL_GLYPHS:
        parts.append(new_part(f"glyph.{glyph}", "glyph", "top-strip", ["H01"], None, "B-BUTTONS",
                              f"the {glyph.split('_')[0]} button's glyph on art 137: EMPTY (the ball has no symbol; the strip art 185 holds the infinity sign and the hourglass); an 84 x 84 layer so the runtime composes the face; size open",
                              states=["idle"], master=True, provenance=f"rule:round_kit:glyph.{glyph}"))
    parts.append(new_part("plate.lilgrnbut_pressed", "plate", "top-strip", ["H01"], None, "B-BUTTONS",
                          "overlay of art 137's pressed frame over its idle frame (the dome darkens, the rim brightens); round_kit.py draws it from the original frames (no Codex), 84 x 84, size open",
                          states=["pressed"], master=True, provenance="rule:round_kit:plate.lilgrnbut_pressed"))
    return parts


def dome_hud_parts(plates: dict[str, dict]) -> list[dict]:
    """ARC-UI-3203, slice 3 of B-BUTTONS: the glyph and the hover and pressed overlay of every dark-dome button whose plate row the census gave (the skills trio of the character sheet on the round plate: `round_kit.py`;
    the crescent family, Cancel / Done / Clear and the two Big Green arrows: `disc_kit.py`), BY RULE from the original's frames (no Codex). Each part sits where its plate sits (anchor and windows)."""
    parts = []
    rows = [(b.name, b.art, "round_kit.py", f"a {round_kit.ROUND_MASTER} x {round_kit.ROUND_MASTER} canvas") for b in round_kit.SKILL_BUTTONS]
    rows += [(m.name, m.art, "disc_kit.py" if m.here else "menu_backdrop.py", f"a {f.master[0]} x {f.master[1]} canvas") for f in disc_kit.FAMILIES for m in f.members]
    rows += [(t.name, t.art, "school_draw.py", None) for t in school_kit.TABS]  # ARC-UI-3204: the college tabs and the skill-school buttons (coloured domes), the canvas is the plate's size
    for name, art, tool, canvas in rows:
        plate = plates.get(f"plate.{name}")
        if canvas is None and plate is not None:
            canvas = f"{'an' if str(plate['size'][0]).startswith('8') else 'a'} {plate['size'][0]} x {plate['size'][1]} canvas"
        school = tool == "school_draw.py"   # ARC-UI-4224: whole faces drawn from the original; the empty glyph layer is school_kit's
        if plate is None:  # a census without the button (a test's synthetic one): nothing to hang the parts on (the real census has all eight, `build_kit.py --check` pins it)
            continue
        for ident, kind, states, what in ((f"glyph.{name}", "glyph", ["idle"], f"the symbol of art {art} as the idle frame shows it over the plate" if not school else f"an EMPTY layer: the symbol of art {art} is in the plate"),
                                          (f"plate.{name}_hover", "plate", ["hover"], f"overlay of art {art}'s hover frame over its idle frame (" + ("the hover face in full, over the idle face" if school else "the symbol lights up and glows") + ")"),
                                          (f"plate.{name}_pressed", "plate", ["pressed"], f"overlay of art {art}'s pressed frame over its idle frame (" + ("the pressed face in full, over the idle face" if school else "the lit symbol, and the plate darkened where the original darkens it") + ")")):
            maker = "school_kit.py" if school and kind == "glyph" else tool
            parts.append(new_part(ident, kind, plate["anchor"], list(plate["used_by"]), None, "B-BUTTONS",
                                  f"{what}; {maker} " + ("writes it, no Codex" if school and kind == "glyph" else "draws its sign as a shape (no Codex)" if tool == "menu_backdrop.py" else "draws it from the original frames (no Codex)") + f", {canvas}, so the size is open", states=states, master=True, provenance=f"rule:{maker.removesuffix('.py')}:{ident}"))
    return parts


def page_button_parts(plates: dict[str, dict]) -> list[dict]:
    """ARC-UI-3310, B-BUTTONS slice 5c: the empty glyph and the hover and pressed face of each page-turn arrow and bookmark button, the pack's frames of those states in full (parchment_kit.py pages, no Codex); each part sits where its plate sits."""
    parts = []
    for ident, button in PAGE_PLATES.items():
        plate = plates.get(ident)
        if plate is None:  # a census without the art (a test's synthetic one)
            continue
        canvas = f"{plate['size'][0]} x {plate['size'][1]}"
        state_text = "the pack's ink alone over alpha, no paper; it replaces the idle face" if button.kind == "ink" else "the pack's, in full: laid over the idle face it replaces it"
        for new, kind, states, what in ((f"glyph.{button.name}", "glyph", ["idle"], f"an EMPTY layer: the symbol of art {button.art} is in the plate (the pack's frame)"),
                                        (f"plate.{button.name}_hover", "plate", ["hover"], f"art {button.art}'s hover frame ({state_text})"),
                                        (f"plate.{button.name}_pressed", "plate", ["pressed"], f"art {button.art}'s pressed frame ({state_text})")):
            parts.append(new_part(new, kind, plate["anchor"], list(plate["used_by"]), None, "B-BUTTONS",
                                  f"{what}; parchment_kit.py pages cuts it from the HD pack's frame, no Codex, a {canvas} canvas, so the size is open", states=states, master=True, provenance=f"rule:parchment_kit:{new}"))
    return parts


SMALL_FAMILY_TEXT = {  # family -> (provenance prefix, the idle plate's note, the glyph's note, the overlay's note)
    "rect": ("rule", "the old HD pack's idle frame at the master size, opaque (the owner kept the stone Add / Remove and the follower arrows from the pack, ARC-UI-3206); the symbol is in the frame",
             "EMPTY: the symbol of art {art} is in the pack's frames", "the pack's {state} frame of art {art}, a full frame laid over the idle plate"),
    # kept for comparison only: no kit.json row uses it since the owner chose the Codex `pic` redraws (2026-12-22)
    "pack": ("rule", "art {art}: the old HD pack's frame at the master size as it is (owner 2026-12-21, ARC-UI-3306, rule P, no Codex); opaque where the pack's frame is, else an analytic alpha (small_kit.py)",
             "EMPTY: the symbol of art {art} is in the pack's frames", "the pack's {state} frame of art {art}, a full frame laid over the idle plate"),
    "pic": ("codex", "art {art}: a Codex redraw of the original picture (the old HD pack's frame only a hint), cut from its sheet at the master size; alpha opaque, or the original's own cell mask smoothed for a cut-out art (small_kit.py, ARC-UI-3306)",
            "EMPTY: the picture of art {art} is in the plate", "the Codex {state} look of art {art}, a full frame laid over the idle plate"),
    "paper": ("codex", "art {art}: Codex stone, parchment and symbol (small_kit.py, ARC-UI-3272)",
              "EMPTY: the symbol of art {art} is in the plate", "art {art}'s {state} face by rule, a full opaque frame"),
    "ink": ("codex", "art {art}: the arrow as an outline with alpha, no paper; rest ink INK_REST (3.1:1 on tone A), moved to the original's ink (INK_SHIFT); small_kit.py, ARC-UI-3272, ARC-UI-4330",
            "EMPTY: the arrow of art {art} is the plate", "art {art}'s {state} ink: the same shape, a dark core in a warm rim (ARC-UI-5087)"),
    "wedge": ("rule", "art {art}: the olive plate of #3323 and a triangle by rule (small_kit.py, ARC-UI-3272)",
              "EMPTY: the triangle of art {art} is in the plate", "art {art}'s {state} face by the same rule"),
    "dome": ("rule", "the round face of the bottom strip's buttons (#3202) with the brass ring of the sockets (#2481), 102 x 108 px, no shadow (a runtime layer, #3249); symbol and states by rule E from art {art}'s own frames (small_kit.py, ARC-UI-3323)",
             "the red checkered symbol of art {art} by rule E, with a soft relief of its slot", "what art {art}'s {state} frame adds over its idle frame (rule E, as round_kit.py), clipped to the plate"),
    "lamp": ("codex", "art {art}: a shift lamp lens of the hot key bar (small_kit.py, ARC-UI-3305): the unlit one is a Codex item fitted to the original's lattice and octagon, the lit one is that lens lit by rule; no glyph, no hover or pressed look",
             "", ""),
    "codex": ("codex", "generated by Codex as a sheet of cells (original and the neighbouring pack frames as input), cut and reduced to the master size (small_kit.py, ARC-UI-3323); alpha: opaque, or the triangle button cut from its ground",
              "EMPTY: the symbol of art {art} is in the generated plate", "the generated {state} look of art {art}, a full frame laid over the idle plate"),
}


def small_parts(plates: dict[str, dict]) -> list[dict]:
    """ARC-UI-3206, ARC-UI-3323 and ARC-UI-3272 (B-BUTTONS): the glyph and the hover and pressed plate of every small button of `small_kit.py`, by family: the pack's frames (the stone Add / Remove and the
    follower arrows), Codex and rules (the schematics skill button and arrows, the follower cycle arrows), by rule from the round plate of #3202 (the skill and slider buttons), or generated by Codex (the olive plus and minus, the scroll arrows, the follow scrolls, the skill-point plus and minus)."""
    parts = []
    for b in (*small_kit.SMALL, *small_kit.GENERATED, *small_kit.PICS):
        plate = plates.get(f"plate.{b.name}")
        if plate is None:  # a census without the button (a test's synthetic one)
            continue
        prefix, _, glyph_note, overlay_note = SMALL_FAMILY_TEXT[b.family]
        canvas = f"a {b.master[0]} x {b.master[1]} canvas"
        rows = [("glyph", "", "glyph", ["idle"], glyph_note.format(art=b.art))]
        for state in ("hover", "pressed"):
            if state in b.frames:
                rows.append(("plate", f"_{state}", "plate", [state], overlay_note.format(art=b.art, state=state)))
        for pre, suffix, kind, st, what in rows:
            ident = f"{pre}.{b.name}{suffix}"
            parts.append(new_part(ident, kind, plate["anchor"], list(plate["used_by"]), None, "B-BUTTONS",
                                  f"{what}; small_kit.py, {canvas}, so the size is open", states=st, master=True, provenance=f"{prefix}:small_kit:{ident}"))
    return parts


def ringed_parts(plates: dict[str, dict]) -> list[dict]:
    """ARC-UI-3269, slice 3b of B-BUTTONS: the glyph and the hover and pressed plate of the thick brass-ringed round buttons and of the wide schematic button's dome (`ring_button_kit.py`); each sits where its plate sits."""
    parts = []
    for b in ring_button_kit.BUTTONS:
        plate = plates.get(f"plate.{b.name}")
        if plate is None:  # an indicator (no states, no glyph) or a census without the button
            continue
        for ident in ring_button_kit.part_ids(b):
            if ident == plate["id"]:
                continue
            states = [next((s for s in b.frames if ring_button_kit.ident_of(b, s) == ident), "idle")]
            parts.append(new_part(ident, "glyph" if ident.startswith("glyph.") else "plate", plate["anchor"], list(plate["used_by"]), None, "B-BUTTONS",
                                  f"{ring_button_kit.note_of(ident)}; the plate's canvas, size open", states=states, master=True, provenance=ring_button_kit.provenance_of(ident)))
    return parts


RINGED_IDLE = frozenset(ring_button_kit.ident_of(b, "idle") for b in ring_button_kit.BUTTONS)


def big_button_parts(plates: dict[str, dict]) -> list[dict]:
    """ARC-UI-3271, slice 3d of B-BUTTONS: the glyph and the hover and pressed plate of the large and special round buttons (`big_button_kit.py`); each sits where its plate sits."""
    parts = []
    for b in big_button_kit.BUTTONS:
        plate = plates.get(f"plate.{b.name}")
        if plate is None:  # a census without the button
            continue
        for ident in big_button_kit.part_ids(b):
            if ident == plate["id"]:
                continue
            states = [next((s for s in b.frames if big_button_kit.ident_of(b, s) == ident), "idle")]
            parts.append(new_part(ident, "glyph" if ident.startswith("glyph.") else "plate", plate["anchor"], list(plate["used_by"]), None, "B-BUTTONS", big_button_kit.note_of(ident),
                                  states=states, master=True, provenance=big_button_kit.provenance_of(ident)))
    return parts


BIG_IDLE = frozenset(big_button_kit.ident_of(b, "idle") for b in big_button_kit.BUTTONS)


def flat_parts(plates: dict[str, dict]) -> list[dict]:
    """ARC-UI-3311, slice 5d of B-BUTTONS: the glyph and the hover and pressed plate of the Fate and End Turn buttons (the glyph empty) and the plates of the three choose scrolls (`flat_button_kit.py`); each sits where its plate sits."""
    parts = []
    for b in flat_button_kit.BUTTONS:
        plate = plates.get(f"plate.{b.name}")
        if plate is None:  # a census without the art
            continue
        for ident in flat_button_kit.part_ids(b):
            if ident == plate["id"]:
                continue
            states = [next((s for s in b.frames if flat_button_kit.ident_of(b, s) == ident), "idle")]
            parts.append(new_part(ident, "glyph" if ident.startswith("glyph.") else "plate", plate["anchor"], list(plate["used_by"]), None, "B-BUTTONS", flat_button_kit.note_of(ident),
                                  states=states, master=True, provenance=flat_button_kit.provenance_of(ident)))
    return parts


FLAT_IDLE = frozenset(flat_button_kit.ident_of(b, "idle") for b in flat_button_kit.BUTTONS)


def marker_parts(bases: dict[str, dict]) -> list[dict]:
    """ARC-UI-3207, slice 7 of B-BUTTONS: the second frame (the highlighted look) of a map marker whose art has one, a part of its own (`marker_kit.py`) at the size of that frame."""
    parts = []
    for ident, spec in marker_kit.PARTS.items():
        base = bases.get(f"glyph.{spec.art.name}")
        if spec.frame == 0 or base is None:  # a census without the marker (a test's synthetic one)
            continue
        note = f"{marker_kit.note_of(ident)}; a {spec.size[0]} x {spec.size[1]} canvas centred on the marker's place; the size is the rule's, checked against the master"
        part = new_part(ident, "glyph", base["anchor"], list(base["used_by"]), None, "B-BUTTONS", note, states=[], master=True, provenance=marker_kit.provenance_of(ident))
        part["size"], part["size_basis"] = list(spec.size), "rule"
        parts.append(part)
    return parts


RING_METHOD_TEXT = {  # method of `ring_kit.py` -> (provenance prefix, what the face is)
    "codex": ("codex", "the generated dome in the original's thin ring (4567), the sign by rule"),
    "marker": ("codex", "the #3207 marker symbol on the socket dome"),
    "wedge": ("codex", "a triangle in a cut of the dome (4290), lit glow (4801)"),
    "arrow": ("codex", "the arrow by rule E on the set's plate"),
    "pack": ("rule", "the old HD pack's frame"),
}


def ring_parts(plates: dict[str, dict]) -> list[dict]:
    """ARC-UI-3270, slice 3c of B-BUTTONS: the glyph and the pressed and hover plate of every small brass-ringed button and socket dome (`ring_kit.py`)."""
    parts = []
    for ring in ring_kit.RINGS:
        plate = plates.get(f"plate.{ring.name}")
        if plate is None:  # a census without the button (a test's synthetic one)
            continue
        prefix, face = RING_METHOD_TEXT[ring.method]
        canvas = f"a {ring.master[0]} x {ring.master[1]} canvas"
        bare = " (no ring of its own: the ring is the socket's)" if ring.socket_dome else ""
        for ident, state in ring_kit.idents(ring):
            if state == "idle":
                continue
            what = f"EMPTY: the symbol of art {ring.art} is in the faces" if state is None else f"the {state} face of art {ring.art}: {face}{bare}"
            parts.append(new_part(ident, ident.split(".")[0], plate["anchor"], list(plate["used_by"]), None, "B-BUTTONS",
                                  f"{what}; ring_kit.py, {canvas}, so the size is open", states=[state or "idle"], master=True, provenance=f"{'rule' if state is None else prefix}:ring_kit:{ident}"))
    return parts


RING_PLATES = {f"plate.{r.name}": r for r in ring_kit.RINGS}


def ring_idle_note(ring: ring_kit.Ring) -> str:
    """The note of a small round button's idle face: a ringed button, or (#3347) a socket dome without a ring and without a shadow of any layer."""
    face = RING_METHOD_TEXT[ring.method][1]
    if ring.socket_dome:
        return (f"art {ring.art}, idle face: {face}: no ring of its own, the ring is the socket's; cut to the socket's inner circle by an analytic round alpha, no shadow "
                "(ring_kit.py, ARC-UI-3270, ARC-UI-3347)")
    brass = "its light (5975)" if ring.method == "codex" else "the accepted brass"
    return f"art {ring.art}, idle face: {face}; cut to the ring's circle by an analytic round alpha, the ring in {brass}, no shadow (a runtime layer, #3249) (ring_kit.py, ARC-UI-3270)"


OLIVE_NOTE = ("a plain raised plate by rule, no pins: the original's lit left and top line and dark right and bottom line (pressed: its shadow bands), the grain of #3323's sheet, the sign at the original's place; "
              "opaque (olive_plate.py, ARC-UI-5981)")
SMALL_PLATES = {small_kit.idle_part(b): b for b in (*small_kit.SMALL, *small_kit.GENERATED, *small_kit.LAMPS, *small_kit.PICS, *small_kit.ICONS)}
ROUND_HUD_PLATES = {f"plate.{b.name}": b for b in (*round_kit.ROUND_BUTTONS, round_kit.BALL)}
SKILL_PLATES = {f"plate.{b.name}": b for b in round_kit.SKILL_BUTTONS}
DISC_PLATES = {f"plate.{m.name}": (f, m) for f in disc_kit.FAMILIES for m in f.members}
SCHOOL_PLATES = {f"plate.{t.name}": t for t in school_kit.TABS}
NOTE_TAB_PLATES = {note_tab_kit.part_ids(stem)[0]: art for _key, art, stem, _off in note_tab_kit.TABS}   # ARC-UI-3309: the logbook's seven note tabs, idle face
TAB_PLATES = {tab_kit.part_ids(name)[0]: art for name, art in tab_kit.TABS}   # ARC-UI-4331: the schematic window's discipline tabs, idle face
BOX_PLATES = {f"plate.{b.name}": b for b in parchment_kit.BOXES}
BOX_STATES = {f"state.{n}": b for b in parchment_kit.BOXES for n in (b.on_name, b.ill_name)}
PAGE_PLATES = {f"plate.{b.name}": b for b in parchment_kit.PAGE_BUTTONS}   # ARC-UI-3310: the page-turn arrows (opaque patch) and the round bookmark buttons, pack first
SQUARE_HUD_PLATES = {f"plate.{b.name}": b for b in button_kit.BUTTONS}
SQUARE_HUD_STATES = {f"state.{b.on_name}": b for b in button_kit.BUTTONS}
GAUGE_PARTS = frozenset(gauge_kit.coverage())
POPUP_PARTS = frozenset(popup_kit.coverage())    # ARC-UI-3278 (B-HARDWARE slice 4): the pop-up panel bases and frames
TOP_STRIP_PARTS = fit.TOP_STRIP_PARTS
SCROLL_ARROW_NOTE = "the original's two-facet bevel in common brass round the Codex sheet's glass (scroll_arrow_build.py, ARC-UI-5977); a state lies over the idle plate, which alone has the shadow; drawn: schemes page (#5984); lists: #6768"
LENS_RING_NOTE = "the ring round the hero's round view: a true circle with the light of the original's own ring (lens_ring_build.py, ARC-UI-5838), common brass, short soft shadow, no Codex; the art's square plus 30 px each side"
MENU_RING_NOTE = ("the brass ring round the menu strip's Back and Next buttons, one part at both places, round by construction, its light read from the original's art 335 (menu_ring_build.py, ARC-UI-5992), no Codex; "
                  "a layer over the strip art; open size")
HUD_RING_NOTE = ("the brass ring round the four round buttons of the bottom strip, round by construction, its light and its double groove read from the original's art 184 (hud_ring_build.py, ARC-UI-5881), no Codex; "
                 "a layer over the strip art; open size")
CLOCK_SKY_NOTE = "a cut of one Victorian fresco, day | night | day without a visible join, clock_fresco.py (ARC-UI-5921): the owner's day picture B2, the night and both joins one Codex picture, moons on the original's places"
BOTTOM_STRIP_NOTES = {
    "board.charcreatebottombar": "the menu screens' strip: art 335's wood with the plank's pores, plain black under the message window (menu_socket_build.py, ARC-UI-5997, ARC-UI-6003); strip height is the grid choice 150 / 570 (units 147.6 / 572.4), fixed by #2927",
    "board.intbotom": "wood, bevels, slot wells and shadows of art 184 by rule (bottom_strip_build.py, ARC-UI-5836), no Codex; strip height is the grid choice 150 / 570 (units 147.6 / 572.4), fixed by #2927",
    "hardware.hud_slot": "the thin brass frame of one hotkey slot (ten of them), by rule from the original (bottom_strip_build.py, ARC-UI-5836); a layer over the strip art (drawn once); open size",
    "hardware.hud_dial": "the dial at the left end of the slot panel and, in the same clear layer, the ten lamp tubes, their steel caps, the pins and the two screws under the slots, each at the original's own place; strip_details.py, ARC-UI-5889; open size",
    "hardware.hud_wires": "the four steel rods and the thin red and green wire between the fifth and the sixth slot on the bar's dark wood, by rule from the original (strip_details.py, ARC-UI-5889); open size",
    "hardware.hud_cylinder": "the bracket with the glass tubes left of the message window; one Codex picture for outline and detail, the original for place, light and colour, the common brass (strip_details.py, ARC-UI-5889); open size",
    "hardware.hud_cylinder_r": "the bracket right of the message window: its own picture, lit from the upper left, no mirror of the left one (strip_details.py, ARC-UI-5889); open size",
    "hardware.hud_gem": "the lamp's housing at the right end of the slot panel, its lens place black, at 623, 21 of the strip (art 182 or 183 lies there); one Codex picture relit to the original (strip_details.py, ARC-UI-5889, ARC-UI-5941); open size",
    "plate.hktshoff": "art 182: the unlit round glass of the hot key lamp, by rule from the original (strip_details.py, ARC-UI-5889); no glyph, no hover or pressed look",
    "plate.hktshon": "art 183: the lit round glass of the hot key lamp, by rule from the original (strip_details.py, ARC-UI-5889); no glyph, no hover or pressed look",
    "hardware.hud_vial": "the health column's housing with its nozzles and its glass; a layer over the strip art (drawn once); one Codex picture relit to the original's light, the glass the original's own (column_kit.py, ARC-UI-5836); open size",
    "hardware.hud_vial_r": "the fatigue column's housing: the same column, not mirrored, with nozzles of its own (one left, two right); a layer over the strip art (drawn once); column_kit.py, ARC-UI-5836; open size",
    "hardware.privmes_window": "the private message window (art 642): the message window's brass frame, cold iron, the round button and the blue typing line at the original's places, by rule from the original's own picture (iron_panes.py, ARC-UI-5980)",
    "hardware.multimove_base": "the quantity pane (art 298): cold iron, the sunk window, the counter and the arrow's ring, by rule from the original (iron_panes.py, ARC-UI-5980); black wells for OK and Cancel, whose ring is hardware.pane_ring (ARC-UI-5939)",
    "hardware.mpwt_rot": "the map note's pane (art 200): the message window's brass frame, cold iron, three marker rings, black wells for the three round buttons, by rule from the original's own picture (strip_panes.py, ARC-UI-5803)",
    "hardware.pane_ring": "the brass ring of Done, Clear, Cancel and OK of the panes 200 and 298, with its dim inner bevel, read from the original's Done by rule (strip_panes.py, ARC-UI-5939); 192 x 192 px; its shadow is the pane's",
    "hardware.skill_rot": "the skill pane (art 274): the message window's brass frame, cold iron and the four square wells at the original's places, by rule from the original's own picture (strip_panes.py, ARC-UI-5803)",
    "plate.spell_ro": "the spell pane (art 8): the message window's brass frame, cold iron, the sixteen empty college sockets and the five square wells at the original's places, by rule from the original's own picture (strip_panes.py, ARC-UI-6386)",
    "hardware.broadcast_rot": "the order line's pane (art 291): the message window's brass frame, cold iron and the typing line at the original's places, by rule from the original's own picture (strip_panes.py, ARC-UI-5803)",
    "hardware.magickweapon_rot": "the magick weapon's pane (art 564): the message window's brass frame, cold iron, the five square wells and the accepted sign in the picture field, by rule from the original's own picture (strip_panes.py, ARC-UI-5803)",
    **{f"picture.ammo_icon_{name}": f"art {art}: the {look} of the bottom strip's counter from the set of the inventory's count signs (ammo sheets of ARC-UI-3315), on black at the original's place (bar_icons.py, ARC-UI-5928)"
       for name, art, look in (("gold", 474, "gold"), ("arrows", 250, "arrows"), ("bullets", 251, "bullets"), ("charges", 252, "charge"), ("fuel", 253, "fuel"))},
    **{f"plate.{name}{state}": f"art {art}, the {look} face of a marker button: the dome and sign of ring_kit.py at the original's places, "
       "the original's brass crescent beside the dome, one circle in the pane's small ring (marker_faces.py, ARC-UI-6170)" for art, name in fit.MARKER_FACES for state, look in (("", "idle"), ("_pressed", "pressed"))},
    **{f"plate.sm_rightarrow{state}": f"art 299, the {look} face of the quantity pane's arrow: a bare dome, the original's cells in a straight outline, by rule from its own frame; the ring is the "
       "pane's (pane_faces.py, ARC-UI-5993)" for state, look in (("", "idle"), ("_hover", "hover"), ("_pressed", "pressed"))},
    "hardware.dialoguewindow": "the message window's one frame (art 354): brass moulding and iron at the original's places, by rule from the original's own picture (message_frame_build.py, ARC-UI-5834)",
    "hardware.menu_window": "the same frame round the message window of the menu screens' strip, in the colours of art 335 and at its place there; a layer over the strip art, black inside (message_frame_build.py, ARC-UI-6003, ARC-UI-6091); open size",
}
for _name, _art in (("combat_button", 470), ("schematics_button", 471), ("skills_button", 472), ("spells_button", 473)):  # ARC-UI-5889: by rule from the original's frames, no Codex
    BOTTOM_STRIP_NOTES.update({
        f"plate.{_name}": f"the round dome of art {_art}, no sign and no ring on it, read along its circles from the four buttons' frames (strip_details.py, ARC-UI-5889)",
        f"glyph.{_name}": f"the sign of art {_art} sunk into the dome: a drawn outline, the idle frame's two colours in its own cells, a dark edge up left and a light one down right (strip_details.py, ARC-UI-5889); a 138 x 138 canvas, so the size is open",
        f"plate.{_name}_hover": f"overlay of art {_art}'s hover frame: the same sign lit (strip_details.py, ARC-UI-5889); a 138 x 138 canvas, so the size is open",
        f"plate.{_name}_pressed": f"overlay of art {_art}'s pressed frame: the sign lit, the dome darkened where the original's is (strip_details.py, ARC-UI-5889); a 138 x 138 canvas, so the size is open"})
SHEET_TAB_SIGN_NOTES = {}
for _name, _art in (("char_common_skills", 34), ("char_tech_skills", 35), ("char_spells_skills", 36)):  # ARC-UI-5961: the sheet tabs' signs by the bottom strip's rule; the domes are not touched
    SHEET_TAB_SIGN_NOTES.update({
        f"glyph.{_name}": f"the sign of art {_art} sunk into the dome: a drawn outline, the idle frame's two colours in its own cells (sheet_tab_signs.py, ARC-UI-5961); a 138 x 138 canvas, so the size is open",
        f"plate.{_name}_hover": f"overlay of art {_art}'s hover frame: the same sign lit (sheet_tab_signs.py, ARC-UI-5961); a 138 x 138 canvas, so the size is open",
        f"plate.{_name}_pressed": f"overlay of art {_art}'s pressed frame: the sign lit, the dome darkened as before (sheet_tab_signs.py, ARC-UI-5961); a 138 x 138 canvas, so the size is open"})
TOP_ROUND_NOTES = {
    "plate.lilgrnbut": "the ball of the Fate Points and Sleep buttons: a dome with no rim of its own about the canvas middle, the original's own light enlarged (top_round_build.py, ARC-UI-5869), no Codex",
    "plate.lilgrnbut_pressed": "the ball pressed: the pressed frame's dome and the ring's inner side with the light it takes, a whole disc about the canvas middle (top_round_build.py, ARC-UI-5869); 84 x 84, size open",
    "hardware.hud_top_ring": "the brass ring of the top strip's round sockets (two of them), round about the canvas middle, lit as the original's (top_round_build.py, ARC-UI-5869); a layer over the strip art; open size",
}
TOP_STRIP_NOTE = "a cut of the one plane top_strip_build.py makes from art 185 with 188 to 192 and 628 to 632 (ARC-UI-3189): the original's figure, light and shadow enlarged, no Codex"
TOP_STRIP_BUTTON_NOTE = "a window button of the top strip by top_strip_parts.py (ARC-UI-5835): plate, engraved symbol and states drawn from the original's own frames, no Codex"
TOP_STRIP_SMALL_NOTES = {
    "hardware.hud_top_slot": "EMPTY since ARC-UI-5835: the four frames are part of hardware.hud_plate_left at the original's places; not laid by the viewer since ARC-UI-5885, kept for the builds of before it; top_strip_parts.py",
    "hardware.hud_top_infinity": "the infinity sign and the counter's frame and roller, from the original's lines and colours; top_strip_parts.py (ARC-UI-5835)",
    "hardware.hud_top_clock": "the day window's frame, two units thick, dark at the top and the left, with its two pointers and the stud at its corner; top_strip_parts.py (ARC-UI-5835)",
    "hardware.hud_top_hourglass": "the hourglass: the round glass and sand of the old HD pack's drawing (owner 2026-12-25) at the original's place and tones, brass caps by rule; top_strip_parts.py (ARC-UI-5835)",
    "hardware.hud_top_rivet": "the right end's lower rivet: a dome lit from the upper left, with its full glint; also the menu screens'; top_strip_parts.py (ARC-UI-5835)",
    "hardware.hud_top_rivet_left": "the left end's upper rivet: the same dome in the original's light there; also the menu screens'; top_strip_parts.py (ARC-UI-5885)",
    "hardware.hud_top_rivet_shade": "the left end's lower rivet, which stands in shade and has no glint; also the menu screens'; top_strip_parts.py (ARC-UI-5885, ARC-UI-6168)",
    "hardware.hud_top_rivet_right": "the right end's upper rivet: the same dome in the original's light there; also the menu screens'; top_strip_parts.py (ARC-UI-5885)",
}
FOLLOWER_FRAME = fit.FOLLOWER_FRAME
FOLLOWER_FRAME_NOTE = "the iron frame of a follower's portrait with its opening and two bar slots (health and poison share the first), from the original's own picture with the kit's iron grain (follower_frame.py, ARC-UI-5677), no Codex"
HARDWARE_RULE_PARTS = frozenset(p.ident for p in hardware_kit.PARTS if p.art)  # the parts made from census arts (the whole lens rings are new parts)
# ARC-UI-2928 (BD-A): the eight window backgrounds and covers of the inventory family; family_backdrop.PIECES holds their places (that module needs numpy, so the ids are repeated here and a test pins them)
FAMILY_BACKDROPS = frozenset({"backdrop.pdoll", "backdrop.loot", "backdrop.barter", "backdrop.barter_follower", "backdrop.inventor", "backdrop.barter_pd", "backdrop.loot_pd", "backdrop.pd_cover4inven"})
# ARC-UI-2929 (BD-B): the character sheet's window background (wood and black sockets, no part) and its four right-hand pages (the HD pack's frames without the round buttons the game draws over them);
# sheet_backdrop.py holds the places (that module needs numpy, so the ids are repeated here and a test pins them)
SHEET_BACKDROP = "backdrop.char_maint"
SHEET_PAGES = frozenset({"sheet.skills_window", "sheet.disciplines_window", "sheet.char_spells", "sheet.scheme_rot"})
# ARC-UI-2930 (BD-C): the logbook's two background pieces and its page frame; logbook_backdrop.py holds the places (a test pins the ids)
LOGBOOK_PIECES = frozenset({"backdrop.logbooks_side", "backdrop.book_main"})
LOGBOOK_FRAME = "sheet.book_quests"
# ARC-UI-2931 (BD-D): the reading window's side bar and the six sheets; the desk between them is a new part (`reading_desk_part`); reading_backdrop.py holds the places (a test pins the ids and sizes)
READING_SIDE, READING_DESK, READING_DESK_SIZE = "backdrop.writensidebar", "backdrop.readingdesk", (2406, 1440)
READING_SHEETS = frozenset({"sheet.bookbackground", "sheet.newsbackground", "sheet.notebackground", "sheet.telebackground", "sheet.stone_plaque", "sheet.vendnewsback"})
# ARC-UI-5793 (BD-D): the pictures a written item or a script opens there; reading_picture.py pins the accepted files (a test pins the ids)
READING_PICTURES = frozenset({"sheet.tarantsewer", "sheet.tarantmap", "sheet.saltysmap", "sheet.tollosmap", "sheet.tullamural", "sheet.mazzerinsmystery", "sheet.musicboxmap", "sheet.bloodstone",
                              "sheet.vorman"})
# ARC-UI-5833, ARC-UI-5847: the reading window, the logbook, the schematic window, the inventory family and the character sheet have one wood, the original's own plank in high resolution (plank.py)
PLANK = "the original's own plank in high resolution (plank.py, ARC-UI-5833)"
READING_WOOD = f"{PLANK}; no kit part and no lens ring shadow in it"

# ARC-UI-2934 (BD-G): the backgrounds of the two-strip menus and the save preview's cover; menu_backdrop.py holds the places (a test pins the ids). The viewer draws a screen from the kit only when the set holds
# its background and every part that stands on it (`SteamwovenMenuParts`, ARC-UI-5888).
MENU_PIECES = frozenset({"backdrop.saveloadbackground", "backdrop.pregencharacterbase", "backdrop.createcharacterbase", "backdrop.charrace_base", "backdrop.portname_base"})
MENU_COVER = "hardware.saveshotcover"
MENU_MADE = "menu_backdrop.py, ARC-UI-2934"
# ARC-UI-5675: the info button of the save and load windows; toggle_kit.py makes it (a test pins the ids)
TOGGLE = "hardware.texttoggle"
TOGGLE_NOTE = "the whole button, art 747's own ring, groove and dome made round, the sign drawn at its cells (toggle_kit.py, ARC-UI-5675); no Codex, the old HD pack's frame is jagged"
# ARC-UI-2932 (BD-E): the world map window's frame; map_backdrop.py holds the places (a test pins the id)
MAP_FRAME = "backdrop.mapmain"
SLOT_OVERLAYS = {"hardware.schem_no_item": "red", "hardware.schem_have_item": "green"}   # ARC-UI-5676: the schematic window's component overlays (slot_overlay.py)
STONE_SIGNS = {  # ARC-UI-3356: the lit signs of the small stone buttons by rule E (stone_sign.py)
    **{f"plate.{name}": "the old HD pack's stone (#3206) in the original's broad colour, its old sign filled in" for name in ("spelltech_add", "spelltech_minus")},
    **{f"plate.{name}": "the accepted slab of art 568 with the original's light and dark patches, no rivets" for name in (
        "follow_scroll_up", "follow_scroll_up_off", "follow_scroll_dwn", "follow_scroll_dwn_off")},
    **{f"plate.{name}": "the accepted slab of art 568 with the original's light and dark patches, the rivets of the old HD pack's frame"
       for name in ("followerarrow_dwn", "followerarrow_up")},
}
# ARC-UI-6769: the world map's Zoom and Whole map buttons (map_buttons.py; a test pins the ids and sizes): art, master size, what stands beside the dome
MAP_BUTTONS = {"plate.mapzoombut": ("811", (402, 204), "the map under a magnifying glass"), "plate.mapwholebut": ("812", (384, 204), "the map")}
MAP_BUTTON_NOTE = "the dome read from the original's own light, its lamp in the art's cells, the map the game's continent picture (map_buttons.py, ARC-UI-6769); no Codex, no old HD pack"
MAP_COVER = "hardware.nav_cvr"                   # ARC-UI-5674: the live upper half of its bracket (map_cover.py)

# ARC-UI-2935 (BD-H): of the eight full-screen plates only the options window's is drawn from the kit; options_backdrop.py makes it (a test pins the id)
OPTIONS_PLATE = "backdrop.optionsmenuback"
SCENE_NOTE = "with HD on the pack's 16:9 main-menu-16x9.png is drawn instead (owner 2026-11-28, #3483), so no kit plate is made (ARC-UI-2935)"
UNDRAWN_PLATES = {"backdrop.mainmenuback": SCENE_NOTE, "backdrop.singleplayerback": SCENE_NOTE,
                  "backdrop.intrface": "no window of the game draws art 3, so no kit plate is made (ARC-UI-2935)",
                  "backdrop.optionsbase": "the game draws art 556 for the options in the menu and in play, never art 669 (the same plate without its strips), so no kit plate is made (ARC-UI-2935)",
                  "backdrop.splash2": "with HD on the pack's 16:9 splash pictures are drawn, never a kit plate (ARC-UI-2935)"}


def build(arts: list[census_mod.CensusArt], windows: list[census_mod.CensusWindow]) -> dict:
    classes = {w.ident: window_anchor(w.anchor) for w in windows}
    excluded: dict[str, list[str]] = {reason: [] for reason in kit_check.EXCLUDED_REASONS}
    groups: dict[tuple[str, tuple[int, int]], list[census_mod.CensusArt]] = {}
    for art in arts:
        reason = census_mod.excluded_reason(art)
        if reason:
            excluded[reason].append(art.ident)
        else:
            groups.setdefault((art.name.lower(), art.size), []).append(art)
    parts: list[dict] = []
    taken: set[str] = set()
    for group in groups.values():
        lead = next((a for a in group if a.windows), group[0])  # one file, so one kind: the row a window draws wins
        size = (snap(lead.size[0]), snap(lead.size[1]))
        used_by = sorted({w for a in group for w in a.windows})
        ident = f"{lead.kind}.{slug(lead.name)}"
        if ident in taken:
            ident += f"-{slug(group[0].ident.removeprefix('file:'))}"
        taken.add(ident)
        batch = lead.batch
        reach = 2 * kit_check.REACH_UNITS.get(ident, 0)
        part = {"id": ident, "kind": lead.kind, "size": [snap(side + reach) for side in lead.size], "size_basis": "units",
                "anchor": part_anchor(lead.kind, size, tuple(used_by), classes), "layers": [],
                "states": list(PLATE_STATES) if lead.kind == "plate" else [], "used_by": used_by,
                "source_arts": [a.ident for a in group], "family": FAMILY_OF_BATCH.get(batch), "batch": batch, "provenance": None,
                "status": "planned", "frames": max(a.frames for a in group)}
        notes = [ART_NOTES[a.ident] for a in group if a.ident in ART_NOTES]
        if notes:
            part["note"] = notes[0]
        if ICON_RULE_ARTS.issuperset(part["source_arts"]) and part["source_arts"]:
            part["provenance"], part["status"] = f"rule:icon_rule:{ident}", "master"
            part["note"] = ("by rule from the original's own frames (icon_rule.py upscale, no Codex), square or smooth colour, exact alpha; "
                            "HD frames at x4 of each original frame (ARC-UI-2485)")
        if batch == "B-SCHEMATIC" and SCHEMATIC_GENERATED_ARTS.intersection(part["source_arts"]):
            maker = "other-service" if SCHEMATIC_OTHER_SERVICE_ARTS.intersection(part["source_arts"]) else "codex"
            part["provenance"], part["status"] = f"{maker}:schematic:{ident}", "master"
        if ident in SQUARE_HUD_PLATES:
            part["status"], part["provenance"] = "master", f"fit:{ident}"
            part["note"] = "the empty square plate: one Codex item (plate-square-hud), fitted to this part; the symbol, its states and the lit faces are made by rule (button_kit.py, ARC-UI-2482)"
        if ident in ROUND_HUD_PLATES:
            part["status"], part["provenance"] = "master", f"fit:{ident}"
            part["note"] = ("the empty ball: one Codex item (plate-ball-hud), fitted to this part; the pressed overlay is made by rule (round_kit.py, ARC-UI-3202)"
                            if ident == "plate.lilgrnbut" else
                            "the empty round face (no ring: the strip draws the socket): one Codex item (plate-round-hud), fitted to this part; symbol and states by rule (round_kit.py, ARC-UI-3202)")
        if ident in SKILL_PLATES:
            part["status"], part["provenance"] = "master", f"fit:{ident}"
            part["note"] = ("the round face of a character sheet tab: a dome with no ring (sheet_tab_kit.py, ARC-UI-4488; the ring is hardware.sheet_tab_ring), "
                            "symbol and states by rule (round_kit.py, ARC-UI-3203)")
        if ident in DISC_PLATES:
            part["status"], part["provenance"] = "master", f"fit:{ident}"
            part["note"] = (f"the dark dome with its brass crescent: the dome is one Codex item ({DISC_PLATES[ident][0].prompt}), fitted to this part; the crescent, the gloss arc, the symbol and the states are made by rule (disc_kit.py, ARC-UI-3203)"
                            + (f"; art {DISC_PLATES[ident][1].twin.split('-')[0]} is the same picture" if DISC_PLATES[ident][1].twin else ""))
        if ident in DISC_PLATES and not DISC_PLATES[ident][1].here:  # ARC-UI-2934: no piece of the socket's ring in the face
            part["provenance"] = f"rule:menu_backdrop:{ident}"
            part["note"] = ("a clean dark dome, no piece of ring painted in: it needs a whole ring under it, here "
                            + ("hardware.pane_ring" if ident in ("plate.done_big", "plate.cler_big") else "hardware.delete_ring, in the panes hardware.pane_ring" if DISC_PLATES[ident][0].key == "crescent-big" else "hardware.portrait_ring") + f" (menu_backdrop.py, {'ARC-UI-5932' if ident in ('plate.done_big', 'plate.cler_big') else 'ARC-UI-2934'})" + (f"; art {DISC_PLATES[ident][1].twin.split('-')[0]} is the same picture" if DISC_PLATES[ident][1].twin else ""))
        if ident in SCHOOL_PLATES:
            part["status"], part["provenance"] = "master", f"rule:school_draw:{ident}"
            part["note"] = ("drawn from the original's own frame of each state: symbol over its pixels, glass, highlight and ring colours read from it, a true round ring in the kit's brass "
                            "(school_draw.py, ARC-UI-4224, owner 2026-12-26)")
        if ident in TAB_PLATES:  # ARC-UI-4331: pack first, the old HD pack's 4x frame with an analytic outline
            part["status"], part["provenance"] = "master", f"rule:tab_kit:{ident}"
            part["note"] = (f"the {ident.removeprefix('plate.').removesuffix('_tab')} discipline tab, idle (frame 0): the old HD pack's 4x frame cut by an analytic outline "
                            "(top, right, slanted bottom edge), tent-filtered alpha, soft shadow; tab_kit.py (ARC-UI-4331)")
        if ident in NOTE_TAB_PLATES:  # ARC-UI-3309: pack first, the old HD pack's idle frame, the flag alone with an analytic outline
            part["status"], part["provenance"] = "master", f"rule:note_tab_kit:{ident}"
            part["note"] = (f"the {ident.removeprefix('plate.tab_')} logbook tab, idle (frame 0): the old HD pack's 4x frame, the paper flag alone, analytic outline, tent alpha; "
                            "cover strip and shadow are the background's; note_tab_kit.py, ARC-UI-3309)")
        if ident in BOX_PLATES or ident in BOX_STATES:  # ARC-UI-3205: pack-first (owner rule 2026-11-25): the old HD pack's frame with an analytic alpha, no Codex
            part["status"], part["provenance"] = "master", f"rule:parchment_kit:{ident}"
            part["note"] = (f"the idle face of art {part['source_arts'][-1]}: the old HD pack's frame (pack-first rule) resampled to the master, the alpha the ring's ellipse united with the four corner triangles (parchment_kit.py, ARC-UI-3205); the symbol is in the frame" if ident in BOX_PLATES else
                            f"the {'lit' if ident.endswith('_on') else 'refused'} face of art {part['source_arts'][-1]}: the old HD pack's frame of that state (green or red corners kept), the same alpha (parchment_kit.py, ARC-UI-3205)")
        if ident in PAGE_PLATES:  # ARC-UI-3310: pack first (rule P, owner decision 2026-11-25 for the round buttons), no Codex
            part["status"], part["provenance"] = "master", f"rule:parchment_kit:{ident}"
            part["note"] = (f"the idle face of art {PAGE_PLATES[ident].art}: the old HD pack's frame resampled to the master, an opaque patch of the page with the outline arrow; the states are the pack's frames (parchment_kit.py pages, ARC-UI-3310)"
                            if PAGE_PLATES[ident].kind == "arrow" else
                            f"the idle face of art {PAGE_PLATES[ident].art}: the HD pack frame's arrow alone over alpha, its paper cut out (parchment_kit.py pages, ARC-UI-3310, ARC-UI-5216); the states alike"
                            if PAGE_PLATES[ident].kind == "ink" else
                            f"the idle face of art {PAGE_PLATES[ident].art}: the pack's own frame as it is, cut to the ring's circle by an analytic round alpha; the states are the pack's frames (parchment_kit.py pages, ARC-UI-3310, owner 2026-11-25)")
        if ident in BIG_IDLE:  # ARC-UI-3271: the large and special round buttons, pack first
            part["status"], part["provenance"] = "master", big_button_kit.provenance_of(ident)
            part["note"] = big_button_kit.note_of(ident)
        if ident in FLAT_IDLE:  # ARC-UI-3311: the Fate and End Turn buttons and the three choose scrolls, pack first
            part["status"], part["provenance"] = "master", flat_button_kit.provenance_of(ident)
            part["note"] = flat_button_kit.note_of(ident)
        if ident in RINGED_IDLE:  # ARC-UI-3269: the thick brass-ringed buttons, the wide button's dome and its two wells
            part["status"], part["provenance"] = "master", ring_button_kit.provenance_of(ident)
            part["note"] = ring_button_kit.note_of(ident)
        if ident in RING_PLATES:  # ARC-UI-3270 (owner decisions of 2026-11-26): one method per family, every ring in the accepted brass
            ring = RING_PLATES[ident]
            part["status"], part["provenance"] = "master", f"{RING_METHOD_TEXT[ring.method][0]}:ring_kit:{ident}"
            part["note"] = ring_idle_note(ring)
        if ident in SMALL_PLATES:
            family = SMALL_PLATES[ident].family
            part["status"], part["provenance"] = "master", f"{SMALL_FAMILY_TEXT[family][0]}:small_kit:{ident}"
            part["note"] = SMALL_FAMILY_TEXT[family][1].format(art=SMALL_PLATES[ident].art)
            if SMALL_PLATES[ident] in small_kit.ICONS:  # ARC-UI-5389: two accepted icons, not the pack's frame, were the reference of the tone
                part["note"] = f"art {SMALL_PLATES[ident].art}: a Codex redraw of the original picture in the hand of the accepted icons 792 and 796, reduced to the master size, opaque (small_kit.py, ARC-UI-5389)"
        if ident in SQUARE_HUD_STATES:
            part["status"], part["provenance"] = "master", f"rule:button_kit:{ident}"
            part["note"] = f"the lit face of art {part['source_arts'][-1]}: the plate again; its symbol is glyph.{SQUARE_HUD_STATES[ident].name}_lit (button_kit.py, ARC-UI-2482)"
        if ident in GAUGE_PARTS:  # ARC-UI-2483 (B-GAUGES): every part of the batch is a master once gauge_kit.py has made it (a rule record or a fit record)
            part["status"], part["provenance"] = "master", gauge_kit.provenance_of(ident)
            part["note"] = gauge_kit.note_of(ident, part["frames"])
        if ident in POPUP_PARTS:  # ARC-UI-3278: every pop-up panel base is a master once popup_kit.py has made it (a rule record)
            part["status"], part["provenance"] = "master", popup_kit.provenance_of(ident)
            part["note"] = popup_kit.note_of(ident)
        if ident in marker_kit.PARTS:  # ARC-UI-3207: the map markers and slot covers, the old HD pack's frame or by rule (the picked mix of marker_kit.py)
            part["status"], part["provenance"] = "master", marker_kit.provenance_of(ident)
            part["note"] = marker_kit.note_of(ident)
        if ident in HARDWARE_RULE_PARTS:  # ARC-UI-3261 (B-HARDWARE slice 3): lens rings, slot insets, slot wood, plugs and small frames, by rule from the original's frames
            part["status"], part["provenance"] = "master", hardware_kit.provenance_of(ident)
            part["note"] = hardware_kit.note_of(ident)
        if ident == "backdrop.schematic_base":  # ARC-UI-2933: the bare wood of the schematic window, no part in it
            part["status"], part["provenance"] = "master", f"codex:schematic_surface:{ident}"
            part["note"] = f"{PLANK} (schematic.py plank); no part and no page in it, the lens a plain stretch of wood the viewer opens; the discipline tabs' cast shadow baked in (ARC-UI-4352)"
        if ident in FAMILY_BACKDROPS:  # ARC-UI-2928 (BD-A): the inventory family's bare wood and its covers, crops of the original's plank (family_backdrop.py, ARC-UI-5847)
            part["status"], part["provenance"] = "master", f"codex:family_backdrop:{ident}"
            part["note"] = f"{PLANK} (family_backdrop.py); no kit part in it, the lens a plain stretch of wood the viewer opens"
        if ident == SHEET_BACKDROP:  # ARC-UI-2929 (BD-B): the character sheet's bare wood with black sockets under the parts
            part["status"], part["provenance"] = "master", f"codex:sheet_backdrop:{ident}"
            part["note"] = f"{PLANK} (sheet_backdrop.py); no kit part in it, black sockets under them, the lens carries the original's knot (pack frame, no ring; ARC-UI-4573)"
        if ident in SHEET_PAGES:  # ARC-UI-2929 (BD-B), ARC-UI-6102
            part["status"], part["provenance"] = "master", f"rule:sheet_backdrop:{ident}"
            if ident == "sheet.scheme_rot":
                part["note"] = "pack first (#3206): the old HD pack's frame resampled by area to the master (sheet_backdrop.py, ARC-UI-2929)"
            else:  # ARC-UI-6102
                part["note"] = ("the iron plate drawn after the original's art, a hidden black pit under each round button (page_plate.py, ARC-UI-6102); the skills page's machinery panels and the "
                                "technology page's blue strip are the old HD pack's (sheet_backdrop.py)")
        if ident in LOGBOOK_PIECES:  # ARC-UI-2930 (BD-C): the logbook's wood with the book on it
            part["status"], part["provenance"] = "master", f"codex:logbook_backdrop:{ident}"
            part["note"] = f"{PLANK}, and the HD pack's book with the original's cast shadow on it (logbook_backdrop.py); no lens ring shadow in it"
        if ident == LOGBOOK_FRAME:  # ARC-UI-2930 (BD-C): the cloth cover round the pages
            part["status"], part["provenance"] = "master", f"rule:logbook_backdrop:{ident}"
            part["note"] = "pack first (#3206): the old HD pack's red cloth at the original's tone, the pages' hole open; the headband and page edges are backdrop.book_main's (logbook_backdrop.py, red_cover.py; ARC-UI-2930, ARC-UI-5978)"
        if ident == READING_SIDE:  # ARC-UI-2931 (BD-D): the left 132 units of the one desk
            part["status"], part["provenance"], part["note"] = "master", f"codex:reading_backdrop:{ident}", READING_WOOD
        if ident in READING_SHEETS:  # ARC-UI-2931 (BD-D): the sheet alone with its shadow, clear round it
            part["status"], part["provenance"] = "master", f"rule:reading_backdrop:{ident}"
            part["note"] = ("pack first (#3206): the sheet of the old HD pack's frame cut from its desk, in the original's tone, over the shadow the original casts there; "
                            "clear round it, so backdrop.readingdesk shows (reading_backdrop.py)")
            if ident == "sheet.bookbackground":  # ARC-UI-6055, ARC-UI-6100
                part["note"] += "; its flaps: cover_foot.py"
        if ident in READING_PICTURES:  # ARC-UI-5793 (BD-D): a script-given picture with its shadow, clear round it
            part["status"], part["provenance"] = "master", f"rule:reading_picture:{ident}"
            part["note"] = "worked by hand from the original art, its enlargement and the HD pack's frame; its own cast shadow, clear round it; accepted by the owner, pinned and checked by reading_picture.py"
        if ident in MENU_PIECES or ident == MENU_COVER:  # ARC-UI-2934 (BD-G)
            part["status"], part["provenance"] = "master", f"codex:menu_backdrop:{ident}"      # the plank's fine detail has two Codex pictures (plank.py)
            what = ("the preview's frame, a cut of the same picture as backdrop.saveloadbackground, the oval open" if ident == MENU_COVER else
                    f"{PLANK} in the art's shadows, the original's brass and black fields; no ring, dome or lens")
            part["note"] = f"{what}; {MENU_MADE}"
        if ident == TOGGLE:  # ARC-UI-5675
            part["status"], part["provenance"] = "master", f"rule:toggle_kit:{ident}"
            part["note"] = f"frame 0, the save's info on show: {TOGGLE_NOTE}"
        if ident == MAP_FRAME:  # ARC-UI-2932 (BD-E): the wood, the wells and gilt lines by rule, art 138's rose and ring enlarged, the letters and the legend by rule, only the bracket from the pack
            part["status"], part["provenance"] = "master", f"rule:map_backdrop:{ident}"
            part["note"] = ("the shared plank (plank.py); black wells with gilt lines; art 138's own rose and Travel ring enlarged; letters sunk in, legend soaked into the wood; "
                            "bracket from the old HD pack (map_backdrop.py, #3112, #5674); Travel dome kept (#5491)")
        if ident in SLOT_OVERLAYS:
            part["status"], part["provenance"] = "master", f"rule:slot_overlay:{ident}"
            part["note"] = (f"the art's paper dyed {SLOT_OVERLAYS[ident]}, opaque, no frame: the art's own specks with crisp irregular edges, thin fibres by rule; under the item's picture; "
                            "drawn at slot_overlay.DRAWN, up to 0.41 units past the art (slot_overlay.py, ARC-UI-5676)")
        if ident == MAP_COVER:
            part["status"], part["provenance"] = "master", f"rule:map_cover:{ident}"
            part["note"] = ("the upper half of backdrop.mapmain's bracket: the same brass (the old HD pack's art 138), place and light, its outline fitted to art 217, "
                            "its edge in the art's own colours, no cast shadow, as in the original (map_cover.py, ARC-UI-5674)")
        if ident in MAP_BUTTONS:  # ARC-UI-6769
            part["status"], part["provenance"] = "master", f"rule:map_buttons:{ident}"
            part["note"] = f"frame 0, the dome and {MAP_BUTTONS[ident][2]}: {MAP_BUTTON_NOTE}"
        if ident == OPTIONS_PLATE:  # ARC-UI-2935 (BD-H): the plank, the sunk fields, the ring and the message window by rule, the other fittings art 556's own, enlarged
            part["status"], part["provenance"] = "master", f"rule:options_backdrop:{ident}"
            part["note"] = ("the shared plank (plank.py) in the art's tone; art 556's own plates, frames and knots enlarged; the upper knot from the lower one, "
                            "its ring and the message window built by rule (options_backdrop.py)")
        if ident in UNDRAWN_PLATES:
            part["note"] = UNDRAWN_PLATES[ident]
        if lead.kind == "board":
            part["status"], part["provenance"] = "master", f"fit:{part['id']}"
            part["note"] = "strip height is the grid choice 150 / 570 (units 147.6 / 572.4), fixed by #2927: the only heights that bake to the four steps exactly"
            if part["id"] == "board.charcreatetopbar":
                part["note"] += "; wood cleaned by menu_board_clean.py (ARC-UI-6007)"
        parts.append(part)
    parts.extend(new_parts())
    parts.append(reading_desk_part())
    parts.extend(menu_ring_parts())
    parts.append(toggle_part())
    parts.extend(map_button_parts())
    parts.extend(dome_hud_parts({p["id"]: p for p in parts if p["id"] in SKILL_PLATES or p["id"] in DISC_PLATES or p["id"] in SCHOOL_PLATES}))
    parts.extend(page_button_parts({p["id"]: p for p in parts if p["id"] in PAGE_PLATES}))
    parts.extend(small_parts({p["id"]: p for p in parts if p["id"] in SMALL_PLATES}))
    parts.extend(ringed_parts({p["id"]: p for p in parts if p["id"] in RINGED_IDLE and p["id"].startswith("plate.")}))
    parts.extend(big_button_parts({p["id"]: p for p in parts if p["id"] in BIG_IDLE and p["id"].startswith("plate.")}))
    parts.extend(flat_parts({p["id"]: p for p in parts if p["id"] in FLAT_IDLE and p["id"].startswith("plate.")}))
    parts.extend(marker_parts({p["id"]: p for p in parts if p["id"] in marker_kit.PARTS}))
    parts.extend(ring_parts({p["id"]: p for p in parts if p["id"] in RING_PLATES}))
    by_art = {s: p for p in parts for s in p["source_arts"]}
    # Layers over a part (draw order, bottom first): the end caps over a HUD strip, the grid layer over a backdrop that paints it in today.
    for art, layers in (("335", hardware_build.layers_of("board.charcreatebottombar")), ("336", hardware_build.layers_of("board.charcreatetopbar") + list(fit.TOP_RIVETS)),
                        ("184", ["cap.bottom_strip_left", "cap.bottom_strip_right"] + hardware_build.layers_of("board.intbotom")),
                        ("185", ["cap.top_strip_left", "cap.top_strip_right"] + hardware_build.layers_of("board.inttop") + list(fit.TOP_RIVETS)),
                        ("221", ["grid.inventory_cells"]), ("365", ["fixture.schem_paper", "grid.schematic"])):
        if art in by_art:  # the real census has them all (a test pins it)
            by_art[art]["layers"] = layers
    for part in parts:  # ARC-UI-3189: the top strip's board, iron ends, slots and plugs, cuts of one plane made from the original's own picture
        if part["id"] in TOP_STRIP_PARTS:
            part["status"], part["provenance"] = "master", f"rule:top_strip_build:{part['id']}"
            part["note"] = TOP_STRIP_NOTE
        if part["id"] == fit.HUD_RING:
            part["status"], part["provenance"], part["note"] = "master", f"rule:hud_ring_build:{part['id']}", HUD_RING_NOTE
        if part["id"] == fit.MENU_RING:
            part["status"], part["provenance"], part["note"] = "master", f"rule:menu_ring_build:{part['id']}", MENU_RING_NOTE
        if part["id"] in fit.CLOCK_SKY:  # ARC-UI-5921: the clock window's sky, one picture
            part["provenance"], part["note"] = f"rule:clock_fresco:{part['id']}", CLOCK_SKY_NOTE
        if part["id"] in BOTTOM_STRIP_NOTES:  # ARC-UI-5836: the bottom strip's likewise
            part["status"], part["provenance"] = "master", f"rule:{fit.BOTTOM_STRIP_PARTS[part['id']]}:{part['id']}"
            part["note"] = BOTTOM_STRIP_NOTES[part["id"]]
        if part["id"] in fit.SCROLL_ARROWS:  # ARC-UI-5977: the scroll bar's arrows, the original's bevel
            part["status"], part["provenance"], part["note"] = "master", f"rule:{fit.SCROLL_ARROWS[part['id']]}:{part['id']}", SCROLL_ARROW_NOTE
        if part["id"] in SHEET_TAB_SIGN_NOTES:
            part["status"], part["provenance"], part["note"] = "master", f"rule:sheet_tab_signs:{part['id']}", SHEET_TAB_SIGN_NOTES[part["id"]]
        if part["id"] in TOP_ROUND_NOTES:
            part["status"], part["provenance"], part["note"] = "master", f"rule:top_round_build:{part['id']}", TOP_ROUND_NOTES[part["id"]]
    for part in parts:  # ARC-UI-5981: the four small olive plates, one writer; their glyph parts stay empty layers of small_kit.py
        if small_kit.made_elsewhere(part["id"]) == "olive_plate":
            part["status"], part["provenance"], part["note"] = "master", f"rule:olive_plate:{part['id']}", OLIVE_NOTE
    for part in parts:  # ARC-UI-5835: the strip's small parts, one writer
        if part["id"] in fit.TOP_STRIP_SMALL:
            part["status"], part["provenance"] = "master", f"rule:top_strip_parts:{part['id']}"
            part["note"] = TOP_STRIP_SMALL_NOTES.get(part["id"], TOP_STRIP_BUTTON_NOTE)
        if part["id"] == FOLLOWER_FRAME:
            part["status"], part["provenance"], part["note"] = "master", f"rule:follower_frame:{FOLLOWER_FRAME}", FOLLOWER_FRAME_NOTE
    for part in parts:  # ARC-UI-3356: the small stone buttons' signs, one writer; their glyph parts stay empty layers of small_kit.py
        base = part["id"].removesuffix("_hover").removesuffix("_pressed")
        if base in STONE_SIGNS:
            part["status"], part["provenance"] = "master", f"rule:stone_sign:{part['id']}"
            part["note"] = f"{STONE_SIGNS[base]}; the sign a shape with the original's own cells as even squares (rule E); opaque (stone_sign.py, ARC-UI-3356)"
        if base.replace("glyph.", "plate.", 1) in STONE_SIGNS and part["kind"] == "glyph":
            part["note"] = "EMPTY: the sign is in the plate (stone_sign.py, ARC-UI-3356); small_kit.py, so the size is open"
    not_made = production_check.load(production_check.NOT_MADE)
    for part in parts:  # ARC-UI-6869: no kit picture is made for these; a gap stays planned
        if part["status"] == "planned" and not_made.get(part["id"], {}).get("verdict") in production_check.NOT_MADE_VERDICTS:
            part["status"] = "not-made"
    parts.sort(key=lambda p: (kit_check.KINDS.index(p["kind"]), p["id"]))
    return {"schema": kit_check.SCHEMA,
            "windows": {w.ident: {"name": w.name, "anchor": classes[w.ident]} for w in windows},
            "parts": parts, "excluded": excluded}


def render(manifest: dict) -> str:
    """Stable text: the windows and the parts one per line, so a change is a small diff."""
    lines = ["{", f'  "schema": {manifest["schema"]},', '  "windows": {']
    items = [f'    {json.dumps(k)}: {json.dumps(v, ensure_ascii=False)}' for k, v in manifest["windows"].items()]
    lines.append(",\n".join(items))
    lines += ["  },", '  "parts": [']
    lines.append(",\n".join("    " + json.dumps(p, ensure_ascii=False) for p in manifest["parts"]))
    lines += ["  ],", '  "excluded": {']
    lines.append(",\n".join(f"    {json.dumps(k)}: {json.dumps(v)}" for k, v in manifest["excluded"].items()))
    lines += ["  }", "}", ""]
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--check", action="store_true", help="fail when kit.json differs from the census")
    parser.add_argument("--out", type=Path, default=MANIFEST)
    args = parser.parse_args(argv)
    text = render(build(census_mod.load_arts(), census_mod.load_windows()))
    if args.check:
        current = args.out.read_text(encoding="utf-8") if args.out.exists() else ""
        if current != text:
            print(f"KIT BUILD FAIL: {args.out} differs from the census; run build_kit.py")
            return 1
        print("KIT BUILD PASS: kit.json is what the census gives")
        return 0
    args.out.write_text(text, encoding="utf-8")
    print(f"wrote {args.out} ({len(text)} bytes)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
