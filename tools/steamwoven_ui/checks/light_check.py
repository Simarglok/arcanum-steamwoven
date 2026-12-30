#!/usr/bin/env python3
"""ARC-UI-5838: one light from the upper left (TRD SWI-KIT-8): the direction of the light edge and of the shadow of every kit part, beside the original's.

    PY -B tools/steamwoven_ui/checks/light_check.py check [--masters DIR ...] [--local-root DIR] [--out TABLE.tsv] [--only ID,...] [--all]     # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/checks/light_check.py shadows ORIGINAL KIT --at X,Y,RADIUS ...     # the shadow the game draws round a button (800 x 600 units), in two captures of the same window
    PY -B tools/steamwoven_ui/checks/light_check.py self-test

A later `--masters` folder goes over an earlier one, so candidates of other tasks are measured without a copy of the kit (default: `masters/` of the local root). Prints the failing parts by part of the screen (`--all`: every part).
Exit 0 = no part fails, 1 = some do, 2 = an input could not be used. Reads local files only.

The kit's picture is brought down to the original's pixels, so both are measured alike, in the kit's own outline:
- the light edge: in a band of `BAND` units inside the outline, how much lighter than its mean the band is on which side: a vector along the outline's normal. Its direction is given in degrees, 0 right, 90 down, 180 left, 270 up: light
  from the upper left is 225 on a raised part and 45 on a sunk one. Its length is the share of the band's light (under `WEAK` it says nothing: the part is evenly lit).
- the glint: the brightest luma of the edge that faces the upper left; where the original has one (metal), the kit has at least `GLINT` of it. An evenly lit ring has the right direction from its dome alone and still fails here.
- the shadow: the same outside the outline, for what is dark there: the kit's own soft shadow, in the original the ground of the window the part stands in (`PLACES`; a part whose art has nothing round it has none to compare).
- a dome in a circle with a crescent of brass beside it (`DOMES`): the edge and the glint are the dome's, the crescent's light is compared by itself.
- the agreement: how far light and dark steps inside the part run the same way as the original's (1 the same, -1 all turned round). It judges boards and sheets, which have no bevel round them.
The original is right where it is lit otherwise itself: a part is compared with its own original, and a raised or sunk part is told by the original's direction (`otherwise` marks an original lit from neither).
A part the viewer lays under a button's own soft shadow, and that is made lighter by it (`SHADED`), is read under that shadow, as the player sees it.
A symbol lying on a button is measured in its own outline on the button's art. Overlays of a pressed or hovered button have no edge of their own and are left out with their count.
"""
from __future__ import annotations

import argparse
import json
import sys
from collections import Counter
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.shared import fit  # noqa: E402
from tools.steamwoven_ui.maps import marker_faces  # noqa: E402
from tools.steamwoven_ui.menus import menu_ring_build  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

MANIFEST = Path(__file__).resolve().parents[1] / "kit.json"
LUMA = np.array([0.299, 0.587, 0.114])
UNIT = 3.6                                       # master px a unit, where the art's size does not say it
BAND = 2.6                                       # units inside the outline
ROUND = 4.0                                      # units outside it
WEAK = 0.10                                      # share of the light: below it a direction says nothing
WEAK_SHADOW = 0.07
FLAT = 0.4                                       # a kit part with less than this share of the original's strength is flat
GLINT = (5.0, 60.0, 150.0, 0.7)                  # the glint: units inside the outline, degrees round the upper left, luma from which the original has one, the least share of it in the kit
TURN = 60.0                                      # degrees: the most a direction may differ
UPPER_LEFT, LOWER_RIGHT = 225.0, 45.0
OPEN = 65.0                                      # degrees round them that still are light from the upper left
AGREE = 0.25                                     # below it a board's or a sheet's steps do not follow the original's
SURFACES = {"board", "sheet"}
METAL = {"plate", "hardware", "fixture"}
SKIP = {"backdrop": "a window's wood: its objects are parts of their own", "picture": "a drawing, no bevel", "cursor": "a drawing", "gauge": "glass and liquid, drawn by value", "grid": "lines"}
OVERLAYS = ("_hover", "_pressed", "_lit", "_off", "_down")
# Parts that the original paints into a strip or a window: the art and the picture's upper left corner on it, units.
PLACES: dict[str, tuple[str, float, float]] = {
    "fixture.align_dial": ("22", 3, 128), "fixture.arrange_legend": ("221", 333, 193), "fixture.count_icons": ("221", 332, 67), "fixture.count_pit": ("221", 368, 70),
    "fixture.doll_pit": ("223", 8, 101), "fixture.fatigue_disc": ("22", 405, 192), "fixture.follower_plate": ("825", 145, 26), "fixture.gear_hat": ("365", 72, 141),
    "fixture.gear_scroll": ("365", 66, 228), "fixture.health_disc": ("22", 405, 122), "fixture.holder_frame_loot": ("234", 181, 31), "fixture.holder_pit_barter": ("235", 3, 162),
    "fixture.holder_pit_loot": ("234", 2, 130), "fixture.mt_ruler": ("22", 740, 60), "fixture.name_pit": ("223", 113, 21), "fixture.pack_pit": ("221", 5, 2),
    "fixture.panel_divider": ("234", 356, 0), "fixture.quote_field": ("825", 79, 122), "fixture.schem_channel": ("365", 33, 315), "fixture.sheet_derived_box": ("22", 10, 270),
    "fixture.sheet_name_box": ("22", 106, 2), "fixture.shield_frame": ("223", 245, 312), "fixture.stat_oval": ("22", 167, 225), "fixture.weapon_frame": ("223", 21, 312),
    "hardware.cycle_ring": ("825", 151.42, 51.17), "hardware.delete_ring": ("745", 104.94, 345.43), "hardware.hud_cylinder": ("184", 163.33, 56.67), "hardware.hud_cylinder_r": ("184", 608.33, 56.67),
    "hardware.hud_dial": ("184", 160, 0), "hardware.hud_gem": ("184", 606.67, 1.67), "hardware.hud_plate_left": ("185", 0, 0), "hardware.hud_plate_right": ("185", 537, 0),
    "hardware.hud_ring": ("184", 79, 9), "hardware.hud_slot": ("184", 273, 0), "hardware.hud_top_clock": ("185", 645, 1.67), "hardware.hud_top_hourglass": ("185", 577, 0),
    "hardware.hud_top_infinity": ("185", 187, 3), "hardware.hud_top_ring": ("185", 600.55, 4.37), "hardware.hud_vial": ("184", 0, 2), "hardware.hud_vial_r": ("184", 740, 2),
    "hardware.hud_wires": ("184", 386, 0), "hardware.lens_ring": ("22", 4, 2), "hardware.lens_ring_filled": ("22", 4, 2), "hardware.menu_plate_left": ("336", 0, 0), "hardware.menu_plate_right": ("336", 532, 0),
    "hardware.menu_ring": ("335", 667.97, 48.03), "hardware.menu_window": ("335", 196, 51), "hardware.pane_ring": ("200", 74.98, 47.53), "hardware.sheet_tab_ring": ("22", 587.61, 3.72),
    "plate.schematic_wide_button": ("365", 18, 301),
    "plate.char_plus": ("24", 1.5, 0.5), "plate.char_htftplus": ("771", 1.25, 0),     # the original's ring stands right of its art's middle, the left is the dark of the pair's common figure
}
# Parts no window of the game draws any more: the lens arts' own squares hold the ring of `hardware.lens_ring`, cut by the square.
UNDRAWN = {"hardware." + name for name in ("pcwincvr", "char_pcc", "lns_bart", "lns_loot", "lns_papr", "schm_pc_lens", "optionspclens", "saveloadpclens")}
# Parts the viewer shades with the soft shadow of the button in them, and that are made lighter by it: how dark (0..1) it makes the master's pixels. They are read as the player sees them. (ARC-UI-6155)
SHADED = {menu_ring_build.PART: menu_ring_build.dome_shade}
# Parts whose picture is one circle with a dome in it that stands off its middle and a crescent of the ring's brass beside it: the dome's middle and radius, units of the art. The dome is lit from the upper left, the hollow
# crescent from the lower right, so round the whole circle the two nearly cancel and the direction says nothing; each is compared by itself. (ARC-UI-6371)
DOMES = {f"plate.{name}": (*marker_faces.DOME, marker_faces.DOME_RADIUS) for _, name in fit.MARKER_FACES}
# Parts looked at that the numbers judge wrongly (ARC-UI-5838): which findings, and why; any other finding of the part still fails.
NEIGHBOURS = (frozenset({"shadow"}), "the original's ground beside it is dark from its neighbours")
KNOWN: dict[str, tuple[frozenset[str], str]] = {
    **{f"hardware.hkslt{n}": (frozenset({"light", "flat", "glint"}), "a sunk slot: only its shade and lip, the wood shows through; the ten original woods differ") for n in range(10)},
    **{f"plate.{name}_tab": (frozenset({"shadow"}), "a page's tab: only its lower edge is free, so its shadow falls below it")
       for name in ("anatomical", "chemistry", "electrical", "explosives", "gunsmithy", "mechanical", "smithy", "theraputics")},
    "plate.mmb_ques": (frozenset({"glint"}), "the original's art holds a piece of the socket's ring; the ring is a part of its own"),
    "hardware.hud_cylinder_r": NEIGHBOURS, "hardware.hud_dial": NEIGHBOURS, "fixture.gear_scroll": NEIGHBOURS,
    "hardware.menu_plate_left": (frozenset({"flat", "glint"}), "its dark foot and the wood's bright edge are the board's"),
    "hardware.menu_plate_right": (frozenset({"flat", "glint"}), "its dark foot and the wood's bright edge are the board's"),
    **{f"cap.{strip}_strip_right": (frozenset({"light"}), "a strip's end beyond the original's picture, seen from its left edge only") for strip in ("top", "bottom")},
    "fixture.align_dial": (frozenset({"shadow"}), "its shadow is drawn apart from it, in the game as dark as the original's"),
    "fixture.holder_pit_loot": (frozenset({"light"}), "a black pit in a thin frame, three degrees over the bound; the original is lit from neither side"),
    "plate.schm_larrow": (frozenset({"flat"}), "a line drawn on paper"), "glyph.mm_note": (frozenset({"flat"}), "a drawn sheet of paper, no bevel"),
    "fixture.arrange_legend": (frozenset({"flat"}), "many small cells, no edge of its own"),
    "plate.fatebut": (frozenset({"flat"}), "the panel's brass round the button is part of the art; the button's own edge follows the original's (agreement 0.98)"),
}
GROUPS = (("top strip", ("H01", "H19")), ("bottom strip", ("H",)), ("inventory", ("G01", "G02", "G03", "G04", "G05", "G06", "G07", "G08", "G09", "G10", "G17")), ("maps, books, schematics", ("G",)), ("menus", ("M",)))


@dataclass(frozen=True)
class Light:
    angle: float      # degrees
    strength: float   # share

    def __str__(self) -> str:
        return f"{self.angle:3.0f}/{self.strength:.2f}"


@dataclass(frozen=True)
class Row:
    part: str
    group: str
    edge: tuple[Light, Light | None]       # kit, original
    shadow: tuple[Light, Light | None]
    glint: tuple[float, float | None]
    agreement: float | None
    verdict: str                           # pass | fail | known | none
    why: str

    def cells(self) -> list[str]:
        return [self.part, self.group, *(str(v) if v else "-" for pair in (self.edge, self.shadow) for v in (pair[1], pair[0])), *("-" if v is None else f"{v:.0f}" for v in (self.glint[1], self.glint[0])), "-" if self.agreement is None else f"{self.agreement:.2f}", self.verdict, self.why]


def turn_between(a: float, b: float) -> float:
    return abs((a - b + 180) % 360 - 180)


def group_of(part: dict) -> str:
    used = part.get("used_by") or []
    names = {next(name for name, heads in GROUPS if any(window.startswith(head) for head in heads)) for window in used if window[0] in "GHM"}
    return names.pop() if len(names) == 1 else "shared"


def outline(cover: np.ndarray, scale: float = 1.0) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """The distance to the outline in units (inside positive) and the outward normal."""
    margin = round(4 * scale) + 2                    # an opaque part ends at the picture's edge: there is ground beyond it
    body = np.pad(ndi.binary_fill_holes(cover > 0.5), margin)
    away = (ndi.distance_transform_edt(body) - ndi.distance_transform_edt(~body)) / scale
    dy, dx = np.gradient(ndi.gaussian_filter(away, 1.0 * scale))
    length = np.maximum(np.hypot(dx, dy), 1e-6)
    inner = (slice(margin, -margin),) * 2
    return away[inner], (-dx / length)[inner], (-dy / length)[inner]


def vector(value: np.ndarray, weight: np.ndarray, nx: np.ndarray, ny: np.ndarray) -> Light:
    """Where along the normals `value` is above its mean, as a share of the mean. The outline's own uneven spread of normals is taken out (a wide bar has more top than side)."""
    total = weight.sum()
    if total < 12:
        return Light(0.0, 0.0)
    mean = (value * weight).sum() / total
    basis = np.stack([np.ones_like(nx), nx, ny], -1)[weight > 0]
    w = weight[weight > 0][:, None]
    fit = np.linalg.solve((basis * w).T @ basis + np.diag([1e-6, 0.02 * total, 0.02 * total]), (basis * w).T @ value[weight > 0])
    return Light(float(np.degrees(np.arctan2(fit[2], fit[1])) % 360), float(np.hypot(fit[1], fit[2]) / max(mean, 12.0)))


def edge_light(luma: np.ndarray, cover: np.ndarray) -> Light:
    away, nx, ny = outline(cover)
    return vector(luma, cover * (cover > 0.6) * (away > 0) * (away <= BAND), nx, ny)


def dome_and_crescent(cover: np.ndarray, at: tuple[float, float, float], corner: tuple[float, float]) -> tuple[np.ndarray, np.ndarray]:
    """The cover of the dome at `at` (middle and radius, units of the art) and of what the part shows beside it, for a picture whose corner lies at `corner`."""
    rows, columns = np.mgrid[:cover.shape[0], :cover.shape[1]] + 0.5
    share = np.clip(at[2] - np.hypot(columns + corner[0] - at[0], rows + corner[1] - at[1]) + 0.5, 0, 1)
    return cover * share, cover * (1 - share)


def crescent_light(luma: np.ndarray, cover: np.ndarray, beside: np.ndarray) -> Light:
    """The light of a crescent between a dome and the part's outline, along that outline's normals."""
    _, nx, ny = outline(cover)
    return vector(luma, beside * (beside > 0.6), nx, ny)


def glint(luma: np.ndarray, cover: np.ndarray) -> float:
    away, nx, ny = outline(cover)
    facing = (nx + ny) * -np.sqrt(0.5) > np.cos(np.radians(GLINT[1]))
    zone = (cover > 0.9) & (away > 0) & (away <= GLINT[0]) & facing
    return float(np.sort(luma[zone])[-8:].mean()) if zone.sum() >= 24 else 0.0      # the eight brightest pixels


def kit_shadow(rgba: np.ndarray, body: np.ndarray) -> Light:
    """The part's own soft shadow: how dark it makes the ground, by side."""
    away, nx, ny = outline(body)
    dark = np.clip(rgba[..., 3] / 255 - body, 0, 1) * np.clip(1 - rgba[..., :3] @ LUMA / 60, 0, 1)
    zone = ((away <= 0) & (away > -ROUND)).astype(float)
    if zone.sum() < 12:
        return Light(0.0, 0.0)
    found = vector(100 * (1 + dark), zone, nx, ny)
    return found


def ground_shadow(luma: np.ndarray, body: np.ndarray) -> Light:
    """The same on the original's ground: where it is darker."""
    away, nx, ny = outline(body)
    found = vector(luma, ((away <= -0.7) & (away > -ROUND)).astype(float), nx, ny)
    return Light((found.angle + 180) % 360, found.strength)


def agreement(kit: np.ndarray, art: np.ndarray, cover: np.ndarray) -> float:
    """-1 .. 1: the steps of light of both, softened by a unit, multiplied place by place."""
    steps = [np.stack(np.gradient(ndi.gaussian_filter(luma, 1.0))) * (ndi.minimum_filter(cover, 5) > 0.9) for luma in (kit, art)]
    size = np.sqrt((steps[0] ** 2).sum() * (steps[1] ** 2).sum())
    return float((steps[0] * steps[1]).sum() / size) if size > 0 else 0.0


def judge(kind: str, edge: tuple[Light, Light | None], shadow: tuple[Light, Light | None], agree: float | None, shine: tuple[float, float | None] = (0.0, None)) -> tuple[dict[str, str], str]:
    """What is wrong, by its kind (`light`, `flat`, `glint`, `shadow`), and a remark."""
    wrong: dict[str, str] = {}
    kit, art = edge
    if kind in SURFACES:
        if agree is not None and agree < AGREE:
            wrong["light"] = f"the light inside follows the original's by {agree:.2f} only"
        return wrong, ""
    remark = ""
    if art is None:
        if kit.strength >= WEAK and min(turn_between(kit.angle, UPPER_LEFT), turn_between(kit.angle, LOWER_RIGHT)) > OPEN:
            wrong["light"] = "light edge from neither side of the upper left light"
    elif art.strength >= WEAK:
        if min(turn_between(art.angle, UPPER_LEFT), turn_between(art.angle, LOWER_RIGHT)) > OPEN:
            remark = "original lit otherwise"
        if kit.strength < max(FLAT * art.strength, WEAK / 2):
            wrong["flat"] = "flat: no light edge"
        elif turn_between(kit.angle, art.angle) > TURN:
            wrong["light"] = f"light edge turned by {turn_between(kit.angle, art.angle):.0f} degrees"
    elif kit.strength >= 2 * WEAK and min(turn_between(kit.angle, side) for side in ((UPPER_LEFT, LOWER_RIGHT) if kind == "glyph" else (UPPER_LEFT,))) > OPEN:
        wrong["light"] = "light edge where the original is even"
    if kind in METAL and art is not None and shine[1] is not None and shine[1] >= GLINT[2] and shine[0] < GLINT[3] * shine[1] and turn_between(art.angle, UPPER_LEFT) <= OPEN:
        wrong["glint"] = f"no glint at the upper left: {shine[0]:.0f} against {shine[1]:.0f}"
    dark, want = shadow
    if dark.strength >= WEAK_SHADOW:
        if want is not None and want.strength >= 2 * WEAK_SHADOW:
            if turn_between(dark.angle, want.angle) > TURN:
                wrong["shadow"] = f"shadow turned by {turn_between(dark.angle, want.angle):.0f} degrees"
        elif turn_between(dark.angle, LOWER_RIGHT) > OPEN and not (kind == "glyph" and turn_between(dark.angle, UPPER_LEFT) <= OPEN):      # a sunk sign is shaded at the upper left
            wrong["shadow"] = "shadow not to the lower right"
    elif kind == "fixture" and want is not None and want.strength >= 4 * WEAK_SHADOW and turn_between(want.angle, LOWER_RIGHT) <= OPEN:
        wrong["shadow"] = "no shadow"
    return wrong, remark


class Kit:
    def __init__(self, root: Path, masters: list[Path]):
        self.parts = {part["id"]: part for part in json.loads(MANIFEST.read_text())["parts"]}
        self.files = {path.stem: path for folder in masters for path in sorted(folder.glob("*.png")) if path.stem in self.parts}
        self.frames = {folder.name.split("-")[0]: folder for folder in (root / "census" / "frames").iterdir() if not folder.name.startswith("x-")}
        self.arts: dict[str, np.ndarray] = {}

    def art(self, number: str) -> np.ndarray:
        if number not in self.arts:
            self.arts[number] = np.asarray(Image.open(self.frames[number] / "f0.png").convert("RGBA"), float)
        return self.arts[number]

    def original_of(self, ident: str) -> tuple[str, float, float] | None:
        """The art and the corner of the picture on it; None: no original is known."""
        if ident in PLACES:
            return PLACES[ident]
        part = self.parts[ident]
        arts = part["source_arts"] or (self.parts.get(ident.replace("glyph.", "plate.", 1), {}).get("source_arts") if ident.startswith("glyph.") else None)
        if not arts or arts[0] not in self.frames:
            return None
        height, width = self.art(arts[0]).shape[:2]
        with Image.open(self.files[ident]) as picture:
            w, h = picture.size
        if abs(w / width / (h / height) - 1) < 0.06 and 3.0 < w / width < 4.4:
            return arts[0], 0.0, 0.0
        return arts[0], (width - w / UNIT) / 2, (height - h / UNIT) / 2     # a wider canvas stands round the art's middle

    def measure(self, ident: str) -> Row:
        part = self.parts[ident]
        place = self.original_of(ident)
        rgba = Image.open(self.files[ident]).convert("RGBA")
        art, corner = None, (0.0, 0.0)
        if place:
            whole = self.art(place[0])
            corner = place[1:]
            same = corner == (0.0, 0.0) and ident not in PLACES
            size = (whole.shape[1], whole.shape[0]) if same else tuple(max(1, round(v / UNIT)) for v in rgba.size)
        else:
            size = tuple(max(1, round(v / UNIT)) for v in rgba.size)
        planes = np.asarray(rgba, float)
        if ident in SHADED:
            shade = SHADED[ident]()
            if shade.shape != planes.shape[:2]:
                raise ValueError(f"{ident}: {rgba.size} px, its shade is made for {shade.shape[::-1]}")
            planes[..., :3] *= (1 - shade)[..., None]
        share = planes[..., 3:] / 255
        small = [np.asarray(Image.fromarray(plane.astype(np.float32), "F").resize(size, Image.BOX), float) for plane in (*np.moveaxis(planes[..., :3] * share, 2, 0), planes[..., 3])]
        alpha = small[3]
        view = np.dstack([np.where(alpha > 0.5, v / np.maximum(alpha / 255, 1e-6), 0) for v in small[:3]] + [alpha])
        luma = view[..., :3] @ LUMA
        body = np.where((luma > 10) | (alpha > 235), alpha / 255, 0) * (alpha > 150)
        if place:
            pad = 12
            wide = np.pad(whole, ((pad, pad), (pad, pad), (0, 0)))
            grid = np.mgrid[:size[1], :size[0]].astype(float)
            at = [grid[0] + corner[1] + pad, grid[1] + corner[0] + pad]
            order = 0 if all(float(v).is_integer() for v in corner) else 1
            art = np.dstack([ndi.map_coordinates(wide[..., c], at, order=order, mode="constant") for c in range(4)])
        edge: tuple[Light, Light | None] = (edge_light(luma, body), None)
        shadow: tuple[Light, Light | None] = (kit_shadow(view, body), None)
        agree, crescent = None, None
        shine: tuple[float, float | None] = (glint(luma, body), None)
        if art is not None:
            seen = art[..., 3] > 128
            both = body * seen
            art_luma = art[..., :3] @ LUMA
            if both.sum() > 0.4 * body.sum():
                edge = (edge_light(luma, both), edge_light(art_luma, both))
                agree = agreement(luma, art_luma, both)
                shine = (glint(luma, both), glint(art_luma, both))
                if ident in DOMES:
                    dome, beside = dome_and_crescent(both, DOMES[ident], corner)
                    edge = (edge_light(luma, dome), edge_light(art_luma, dome))
                    shine = (glint(luma, dome), glint(art_luma, dome))
                    crescent = (crescent_light(luma, both, beside), crescent_light(art_luma, both, beside))
            if ident in PLACES:
                shadow = (shadow[0], ground_shadow(art_luma, body))
        wrong, remark = judge(part["kind"], edge, shadow, agree, shine)
        if crescent and "light" not in wrong and (min(light.strength for light in crescent) < WEAK or turn_between(crescent[0].angle, crescent[1].angle) > TURN):
            wrong["light"] = f"the brass beside the dome is lit {crescent[1]} in the original, {crescent[0]} in the kit"
        kinds, reason = KNOWN.get(ident, (frozenset(), ""))
        verdict = "none" if art is None or edge[1] is None else "pass"
        if wrong:
            verdict = "known" if set(wrong) <= kinds else "fail"
        why = "; ".join([*wrong.values(), *([remark] if remark else []), *([f"known: {reason}"] if verdict == "known" else [])])
        return Row(ident, group_of(part), edge, shadow, shine, agree, verdict, why)


def check(root: Path, masters: list[Path], only: set[str] | None = None) -> tuple[list[Row], Counter]:
    kit = Kit(root, masters)
    left, rows = Counter(), []
    for ident in sorted(kit.files):
        if only is not None and ident not in only:
            continue
        kind = kit.parts[ident]["kind"]
        if ident in UNDRAWN or (kind == "plate" and not kit.parts[ident]["used_by"] and not kit.parts[ident].get("source_arts")):
            left["undrawn"] += 1
            continue
        if kind in SKIP or kind == "state" or any(ident.endswith(end) and ident.removesuffix(end) in kit.parts for end in OVERLAYS):
            left["overlay" if kind not in SKIP else kind] += 1
            continue
        rows.append(kit.measure(ident))
    return rows, left


def beside(luma: np.ndarray, centre: tuple[float, float], radius: float) -> np.ndarray:
    """The light 0 to 10 units past a round button's edge, by 2 units, at the lower right over that at the upper left: 1 = no shadow."""
    yy, xx = np.mgrid[:luma.shape[0], :luma.shape[1]] + 0.5
    away, turn = np.hypot(xx - centre[0], yy - centre[1]) - radius, np.degrees(np.arctan2(yy - centre[1], xx - centre[0]))
    return np.array([luma[(turn_of(turn, LOWER_RIGHT)) & (away > k) & (away <= k + 2)].mean() / max(luma[turn_of(turn, UPPER_LEFT) & (away > k) & (away <= k + 2)].mean(), 1.0) for k in range(0, 10, 2)])


def turn_of(turn: np.ndarray, side: float) -> np.ndarray:
    return np.abs((turn - side + 180) % 360 - 180) < 40


def shadow_heads(luma: np.ndarray, centre: tuple[float, float], radius: float) -> Light:
    """Where the ground 1 to 6 units round a round button is darkest."""
    yy, xx = np.mgrid[:luma.shape[0], :luma.shape[1]] + 0.5
    dx, dy = xx - centre[0], yy - centre[1]
    far = np.maximum(np.hypot(dx, dy), 1e-6)
    found = vector(luma, ((far > radius + 1) & (far < radius + 6)).astype(float), dx / far, dy / far)
    return Light((found.angle + 180) % 360, found.strength)


def screen(path: Path) -> np.ndarray:
    """A game picture's 800 x 600 units, luma."""
    picture = Image.open(path).convert("RGB")
    scale = min(picture.width / 800, picture.height / 600)
    left, top = (picture.width - 800 * scale) / 2, (picture.height - 600 * scale) / 2
    return np.asarray(picture.resize((800, 600), Image.BOX, box=(left, top, left + 800 * scale, top + 600 * scale)), float) @ LUMA


HEAD = ("part", "group", "edge original", "edge kit", "shadow original", "shadow kit", "glint original", "glint kit", "agreement", "verdict", "why")


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.checks import test_light_check
    return 0 if unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromModule(test_light_check)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    run = sub.add_parser("check")
    sub.add_parser("self-test")
    run.add_argument("--masters", type=Path, action="append")
    run.add_argument("--local-root", type=Path)
    run.add_argument("--out", type=Path)
    run.add_argument("--only")
    run.add_argument("--all", action="store_true")
    drawn = sub.add_parser("shadows")
    drawn.add_argument("original", type=Path)
    drawn.add_argument("kit", type=Path)
    drawn.add_argument("--at", action="append", required=True, metavar="X,Y,RADIUS")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    if args.command == "shadows":
        pictures = screen(args.original), screen(args.kit)
        for place in args.at:
            x, y, radius = (float(v) for v in place.split(","))
            print(f"{place}: " + "; ".join(f"{name} to {shadow_heads(luma, (x, y), radius)}, light left " + " ".join(f"{v:.2f}" for v in beside(luma, (x, y), radius))
                                          for name, luma in zip(("original", "kit"), pictures)))
        return 0
    root = args.local_root or prompt_library.default_local_root()
    masters = args.masters or [root / "masters"]
    if missing := [str(path) for path in (root / "census" / "frames", *masters) if not path.is_dir()]:
        print(f"light_check: not found: {', '.join(missing)}", file=sys.stderr)
        return 2
    try:
        rows, left = check(root, masters, set(args.only.split(",")) if args.only else None)
    except ValueError as error:
        print(f"light_check: {error}", file=sys.stderr)
        return 2
    if not rows:
        print("light_check: no part to measure", file=sys.stderr)
        return 2
    if args.out:
        args.out.write_text("\n".join("\t".join(cells) for cells in (HEAD, *(row.cells() for row in rows))) + "\n")
    order = [name for name, _ in GROUPS] + ["shared"]
    for name in order:
        shown = [row for row in rows if row.group == name and (args.all or row.verdict == "fail")]
        if shown:
            print(f"== {name}")
        for row in shown:
            cells = row.cells()
            print(f"{row.verdict.upper():5}{row.part}: edge {cells[2]} -> {cells[3]}, shadow {cells[4]} -> {cells[5]}, glint {cells[6]} -> {cells[7]}, agreement {cells[8]}; {row.why}")
    count = Counter(row.verdict for row in rows)
    no_edge = sum(row.edge[1] is None for row in rows)     # of every verdict: no art, no place on it, or too little of the part over it
    print(f"LIGHT {'FAIL' if count['fail'] else 'PASS'}: {count['pass']} pass, {count['fail']} fail, {count['known']} known, {count['none']} not judged; {no_edge} of all without an original edge to compare; left out: " + (", ".join(f"{n} {k}" for k, n in sorted(left.items())) or "none"))
    return 1 if count["fail"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
