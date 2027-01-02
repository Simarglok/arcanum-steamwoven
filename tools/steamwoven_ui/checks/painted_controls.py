"""ARC-DEV-5356, ARC-UI-4407: no kit window background has a control (button, arrow, tab) or a piece of hardware (lens ring, socket ring, brass fitting) painted in (TRD SWI-VER-12).

    python3 -B tools/steamwoven_ui/checks/painted_controls.py [--masters DIR] [--faces DIR] [--frames DIR] [--backdrop ID ...]

Runs in the private venv of `schematic.py` (numpy, scipy, Pillow; made on first use); `kit_check.py` runs it over the masters it checks. `--masters` holds the backgrounds to judge and `--faces` the kit's parts (default for both: `masters/` of
the main checkout's `local/steamwoven-ui`; without `--faces` a part that lies beside the judged backgrounds is compared as well); `--frames` holds the original's frames as `<art>-<name>/f<n>.png` at one pixel a unit (default `census/frames` there, left out when absent). Nothing is
written. Exit 0 = pass, 1 = a painted control or an input finding, 2 = no folder or background to look at.

How: `WINDOWS` names each window's controls and their places in window units, `BACKGROUNDS` the windows a background serves and where it lies in them. Each face of a control (the kit's plate, alone and
with its glyph, its hover, pressed and lit looks, the original's frames) is laid over the background at every offset of up to `REACH` units from the control's place, and the normalised correlation
of the luma inside the face's own shape is taken: 1 = the same picture whatever its brightness and contrast (`PAINTED`). That alone also answers to a single big edge (a page's side under a tab, a black socket
under a button), so at the `PEAKS` best offsets the fine drawing is compared too: the same correlation after everything wider than about `DETAIL` units is taken away (`FINE`). A control is painted in when both limits are
reached. The search round the place is the point: the logbook's tabs and arrow of #5350 were painted 41 units low. One painted picture is named once, by the face that fits it best.

The printed reading is the smaller of the two correlations' shares of their limits: 1 or more = painted in.
Measured 2026-12-23: the eight controls painted into the logbook's background before #5350 and the map's Travel button (#5491) correlate 0.93 to 0.99, fine 0.75 to 0.97 (0.78 to 0.94 and 0.68 to 0.91 with
the kit's own faces alone); clean ground reads at most 0.62 of the limit, the character sheet's empty black sockets under their plus and minus buttons 0.89. Not seen: a control painted turned, at another size or as another drawing than any face; an empty dark socket, a ring with no band brighter than its ground, a fitting with no row;
controls of a panel over the background (the sheet's pages) and controls without a fixed place (map markers, scroll knobs).

Hardware (ARC-UI-4407): the brass fittings the kit lays over a background (`_fittings` rows) are compared like controls, by the kit's own picture. A ring (`RINGS`) is not: its part has been redrawn several times, and the picture of today's
part misses yesterday's ring. It is looked for by its shape alone, so no part on disk is needed: a flat band of the ring's radii (at each of `RING_SIZES`) is correlated with the luma of the band and `RING_MARGIN` units on both sides of it
(`RING_WHOLE`), and at the best places the share of the rays on which the band is `RING_STEP` luma brighter than the ground on both sides is taken (`RING_SHARE`). The kit's own ring, when on disk, is compared like a fitting as well: over the sheet's sockets the band of
today's tab ring stands out no more than their own rims do.
Measured 2026-12-24: the lens ring pasted into the schematic background of #4338 correlates 0.51 to 0.60 with 0.74 to 0.79 of the rays, the rings of the composed surfaces before #2928, #2929 and #2933 0.46 to 0.65 with 0.79 to 0.99; the
rings' places on the 13 installed backgrounds read at most 0.63 of the limit by either test, the sheet's black sockets 0.88.

To cover another window or a new background add its rows to `WINDOWS` and `BACKGROUNDS`: a background master on disk with no row is a finding, not a skip. A row is a set of part names and a place, so a hardware
part can be listed like a control. `KNOWN` holds the findings that have an open issue or that the owner chose to keep: they are printed and do not fail.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass, field, replace
from pathlib import Path

try:
    import numpy as np
    from PIL import Image
    from scipy.ndimage import binary_dilation, gaussian_filter, map_coordinates, maximum_filter, minimum_filter
    from scipy.signal import fftconvolve
except ImportError:  # the system python has none: main() continues in the private venv, the tables stay importable
    np = None  # type: ignore[assignment]

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

UNIT = 3.6         # master px of one original unit
SCALE = 1.8        # px of one unit in the pictures compared (half the master: every line of a face still shows)
REACH = 60         # units searched round a control's place (#5350: 41)
PAINTED = 0.75     # least correlation of the whole picture
FINE = 0.55        # least correlation of its fine drawing
DETAIL = 2.0       # units: the blur whose result is taken away for the fine drawing
PEAKS = 12         # offsets of each face whose fine drawing is looked at, best first
FLAT = 2.0         # luma: a face or ground with less spread than this has no picture to compare
MIN_SHAPE = 0.25   # share of the frame a look must cover: an overlay with less (a rim light, a sign) is no face by itself (a fitting has no overlays: any share counts)
LOOKS = ("", "_hover", "_pressed")
RING_SIZES = (0.95, 0.975, 1.0, 1.025, 1.05)   # sizes of a ring tried, in shares of the part's
RING_MARGIN = 3.0  # units of ground looked at inside and outside a ring's band
RING_WHOLE = 0.4   # least correlation of a flat band with the ground
RING_SHARE = 0.6   # least share of the rays on which the band stands out
RING_STEP = 12.0   # luma: how much brighter the band is than the ground on both sides of it
RING_INNER = 0.9   # least share of the rays on which the band stands out from what lies inside it, for a ring found by its opening (`best_ring`)
RAYS = 120
WELL_STEP = 2.0    # luma: ground whose 3 x 3 px neighbourhoods differ by no more is flat
WELL_SHARE = 0.15  # least share of a face's shape a flat well covers to be looked at
WELL_DRAWN = 0.25  # a painted face shows in the well at least this share of the spread its own drawing has there


@dataclass(frozen=True)
class Control:
    art: int
    names: tuple[str, ...]     # part names after `plate.`, `glyph.` or `state.`
    x: float                   # window units, top left of the art
    y: float
    size: tuple[int, int]      # the art's frame, units
    kinds: tuple[str, ...] = ("plate", "state")   # the part names' first word
    band: tuple[float, float] | None = None       # a ring: the inner and outer radius of its brass, units (its frame is the circle's square)

    @property
    def key(self) -> int | str:
        """What `KNOWN` names it by: the art, or the part's name for hardware (art 0)."""
        return self.art or self.names[0]

    @property
    def title(self) -> str:
        return f"art {self.art} {self.names[0]}" if self.art else f"{self.kinds[0]}.{self.names[0]}"


def _controls(size: tuple[int, int], *rows: tuple) -> list[Control]:
    return [Control(art, tuple(names.split()), x, y, size) for art, names, x, y in rows]


def _fittings(*rows: tuple) -> list[Control]:
    return [Control(0, (name,), x, y, size, (kind,)) for kind, name, x, y, size in rows]


# The brass of the kit's rings: inner and outer radius in units, where the mean brightness of the master passes half its peak (2026-12-23). What the ring stands round fixes its opening.
RINGS: dict[str, tuple[float, float]] = {"lens_ring": (45.5, 48.2), "sheet_tab_ring": (20.4, 24.6), "cycle_ring": (11.1, 13.1),
                                         "delete_ring": (18.5, 20.8), "portrait_ring": (16.4, 18.2), "choice_ring": (16.4, 18.3), "bar_ring": (11.5, 12.7)}


def _rings(name: str, *middles: tuple[float, float]) -> list[Control]:
    """The ring part `hardware.<name>` round each middle, window units."""
    side = round(2 * RINGS[name][1])
    return [Control(0, (name,), x - side / 2, y - side / 2, (side, side), ("hardware",), RINGS[name]) for x, y in middles]


def _lens(x: float, y: float) -> list[Control]:
    """The lens ring round the 89 unit square whose corner is (x, y)."""
    return _rings("lens_ring", (x + 44.5, y + 44.5))


LOGBOOK = "src/Arcanum.Presentation/AreaLogbookArt.cs"
SHEET = "src/Arcanum.Presentation/AreaCharacterSheetArt.cs"
PACK = "src/Arcanum.World/Items/AreaInventoryArtLayout.cs"
LOOT = "src/Arcanum.World/Items/AreaLootArt.cs"
BARTER = "src/Arcanum.Presentation/AreaBarterArt.cs"
TOGGLE = "src/Arcanum.World/Equipment/AreaHeroDollToggle.cs"
STATS = "src/Arcanum.World/Character/AreaStatHotSpots.cs"
SCHEMATIC = "src/Arcanum.World/Technology/AreaSchematicWindowLayout.cs"
WORLD_MAP = "src/Arcanum.Presentation/AreaWorldMapArt.cs"
SAVE_LIST = "src/Arcanum.Presentation/AreaSaveListArt.cs"
PREMADE = "src/Arcanum.Presentation/AreaPremadeBrowserArt.cs"
NEW_CHARACTER = "src/Arcanum.Presentation/AreaNewCharacterArt.cs"
MENU_BACKDROP = "tools/steamwoven_ui/menus/menu_backdrop.py"
KIT_LENS = "src/Arcanum.Presentation/AreaKitLens.cs"
LENS_PLACE = "src/Arcanum.World/Interface/AreaLensPlace.cs"
COMPOSER = "src/Arcanum.Presentation/SteamwovenKitComposer.cs"
STAND_INS = "src/Arcanum.Godot/Hd/AreaKitStandIns.cs"
MENU = "src/Arcanum.Presentation/AreaMenuArt.cs"
WIDE_BUTTON = "tools/steamwoven_ui/schematics/wide_button_kit.py"

# Where the places below come from: the viewer's layout files and the text that holds them (test_painted_controls.py fails when a file no longer says so).
SOURCES: dict[str, tuple[str, ...]] = {
    LOGBOOK: ("(265, 696, 42), (267, 696, 88), (271, 696, 134), (266, 695, 180), (270, 696, 226), (268, 696, 272), (269, 696, 318)",
              "PreviousArt = 272, NextArt = 273", "PreviousCorner { get; } = (213, 36)", "NextCorner { get; } = (675, 36)", "BookCorner { get; } = (165, 0)"),
    SHEET: ("(SkillsTabArt, 527, 11,", "(TechTabArt, 595, 11,", "(SpellsTabArt, 663, 11,", "(SchemesTabArt, 754, 21,", "SchemesTabArt = 568", "Column(row, 409, 170, 313)", "Column(row, 465, 224, 367)",
            "0 => 144", "1 => 214", "117 + 40 * ((row - 2) % 4)"),
    PACK: ("PackX = 358", "DropBox = (703, 344), UseBox = (703, 290)", "ArrangeButton = (763, 197)"),
    LOOT: ("TakeAll = (301, 47)", "DollView = (0, 134), DollButton = (23, 108), BagButton = (74, 108)"),
    BARTER: ("GambleBox = (703, 236)", "CycleLeft = (155, 55), CycleRight = (253, 55)", "DollView = (0, 157), DollButton = (8, 123), BagButton = (46, 123)"),
    TOGGLE: ("Cover = (361, 0)", "DollButton = (713, 37), BagButton = (751, 37)"),
    STATS: ("OwnWeaponButton = (29, 318), OwnArmourButton = (254, 319)", "SideWeaponButton = (374, 318), SideArmourButton = (599, 319)"),
    SCHEMATIC: ("Previous { get; } = (204, 16)", "Next { get; } = (687, 16)", "Assemble { get; } = (76, 324)", "found ? (29, 248) : (29, 160)", "(707, 17 + 45 * Check(discipline))",
                "DisciplineArts = [355, 356, 361, 362, 363, 364, 368, 369]"),
    WORLD_MAP: ("(ZoomArt, 20, 165)", "(WholeArt, 19, 267)", "(TravelArt, 698, 312)", "(CompassArt, 375, 347)", "ZoomArt = 811, WholeArt = 812, TravelArt = 813, CompassArt = 139"),
    KIT_LENS: ("[SteamwovenKitWindow.Inventory] = (11, 9)", "[SteamwovenKitWindow.Loot] = (11, 9)", "[SteamwovenKitWindow.Barter] = (11, 9)", "[SteamwovenKitWindow.BarterFollower] = (11, 9)",
               "[SteamwovenKitWindow.Character] = (12, 10)", "[SteamwovenKitWindow.Logbook] = (25, 24)", "[SteamwovenKitWindow.Schematic] = (50, 26)",
               "[SteamwovenKitWindow.Reading] = (25, 24)", "[SteamwovenKitWindow.WorldMap] = (25, 24)"),
    LENS_PLACE: ("X = 11, Y = 9", "Side = 89"),
    COMPOSER: ("Tab(tab).Y), (0.5, 0.0))", "FollowerPlateX = 145, FollowerPlateY = 26", "DollCornerY = 311.04f", '("fixture.name_pit", 403.8f, 24.2f)', '("fixture.weapon_frame", 369f, DollCornerY)', '("fixture.shield_frame", 594f, DollCornerY)'),
    STAND_INS: ('"fixture.name_pit", 113, 21', '"fixture.weapon_frame", 21, SteamwovenKitTable.DollCornerY', '"fixture.shield_frame", 246, SteamwovenKitTable.DollCornerY', '"fixture.holder_frame_loot", 181f, 31f',
                '"fixture.stat_oval", 167, y', '"fixture.stat_oval", 310, y', "var y = 105 + 40 * r", '"fixture.align_dial", 3, 128', '"fixture.health_disc", 405, 122', '"fixture.fatigue_disc", 405, 192',
                '"fixture.schem_channel", 33, 315', '"fixture.gear_hat", 71, 141', '"fixture.gear_scroll", 65, 228'),
    SAVE_LIST: ("(DeleteArt, 115, 396)", "Toggle { get; } = (499, 82)", "(84, WindowTop + 10, 89, 89)", "WindowTop = 41"),
    PREMADE: ("(PreviousArt, 43, 118)", "(NextArt, 244, 118)"),
    NEW_CHARACTER: ("(CycleLeftArt, 42, 331)", "(CycleRightArt, 255, 332)", "(CycleLeftArt, 42, 381)", "(CycleRightArt, 255, 382)", "(CycleLeftArt, 42, 281)", "(CycleRightArt, 255, 282)"),
    MENU_BACKDROP: ("Ring(DELETE, 745, 131.61, 372.10, 18.47)", "Ring(PORTRAIT, 766, 57.27, 91.06, 16.40), Ring(PORTRAIT, 766, 259.27, 91.06, 16.40)",
                    "Ring(CHOICE, 322, 221.29, 344.06, 16.40), Ring(CHOICE, 322, 301.29, 344.07, 16.40)", "Ring(CHOICE, 333, 594.29, 339.07, 16.40), Ring(CHOICE, 333, 687.29, 339.06, 16.40)",
                    "Ring(BAR, 765, 52.42, 250.20, 11.50), Ring(BAR, 765, 266.44, 251.22, 11.50)"),
    MENU: ("OptionsArt = 556", "LessArt = 667, MoreArt = 668", "LessX = 6, MoreX = 180, ArrowY = 21", "OptionsSlotColumns { get; } = [261, 531]", "OptionsSlotRows { get; } = [122, 197, 272, 347]"),
    WIDE_BUTTON: ("WINDOW_TOP = 148", "CANVAS = (600, 354)", "ORIGIN = (66, 1230)"),
}

_BOXES = _controls((80, 43), (224, "drop_off drop_on drop_ill", 703, 344), (342, "use_box_off use_box_on use_box_ill", 703, 290))
_ARRANGE = _controls((28, 27), (340, "tiny_butt", 763, 197))

def _doll(x: float, name: tuple[float, float], y: float = 311) -> list[Control]:
    """The brass of a paper doll: the name plate and the weapon's and shield's frames."""
    return _fittings(("fixture", "name_pit", *name, (245, 66)), ("fixture", "weapon_frame", x, y, (101, 89)), ("fixture", "shield_frame", x + 225, y, (101, 89)))


_HOLDER_FRAME = _fittings(("fixture", "holder_frame_loot", 181, 31, (68, 68)))
_HERO_DOLL = (_doll(369, (403.8, 24.2)) + _controls((28, 27), (338, "pd_lil_butt", 713, 37), (339, "inven_lil_butt", 751, 37)) + _controls((54, 71), (676, "totalattack", 374, 318))
              + _controls((83, 71), (677, "totaldefens", 599, 319)))
_SHEET_ROWS = [(144 if row == 0 else 214) if row < 2 else 117 + 40 * ((row - 2) % 4) for row in range(10)]
_DISCIPLINES = ("anatomical", "chemistry", "electrical", "explosives", "gunsmithy", "mechanical", "smithy", "theraputics")

_PORTRAIT_ARROWS = _controls((33, 33), (283, "big_grn_l", 43, 77), (284, "big_grn_r", 244, 77)) + _rings("portrait_ring", (57.3, 91.1), (259.3, 91.1))   # the screen's y is 41 more
OPTION_ARROW = (29, 30)                           # units: the frame of arts 667 and 668

WINDOWS: dict[str, list[Control]] = {
    "save and load": (_controls((38, 37), (32, "cncl_big", 115, 355)) + _controls((33, 33), (747, "texttoggle", 499, 41)) + _rings("delete_ring", (131.6, 372.1)) + _lens(84, 10)),
    "pre-made characters": _PORTRAIT_ARROWS,
    "new character": (_PORTRAIT_ARROWS + _controls((23, 23), *[(757, "mpcycleleftbutton", 42, y) for y in (240, 290, 340)], *[(758, "mpcyclerightbutton", 255, y) for y in (241, 291, 341)])
                      + _rings("bar_ring", (52.4, 250.2), (52.4, 300.2), (52.4, 351.2), (266.4, 251.2), (266.4, 301.2), (266.4, 351.2))),
    "race (undrawn)": _rings("choice_ring", (221.3, 344.1), (301.3, 344.1)),
    "portrait and name (undrawn)": _rings("choice_ring", (594.3, 339.1), (687.3, 339.1)),
    "inventory": _BOXES + _ARRANGE + _controls((54, 71), (676, "totalattack", 29, 318)) + _controls((83, 71), (677, "totaldefens", 254, 319)) + _doll(21, (113, 21)) + _lens(11, 9),
    "loot": (_BOXES + _ARRANGE + _HERO_DOLL + _controls((51, 50), (808, "takeallbutt", 301, 47)) + _controls((28, 27), (338, "pd_lil_butt", 23, 108), (339, "inven_lil_butt", 74, 108))
             + _HOLDER_FRAME + _lens(11, 9)),
    "barter": (_BOXES + _ARRANGE + _HERO_DOLL + _controls((80, 43), (345, "gamble_box_off gamble_box_on gamble_box_ill", 703, 236))
               + _controls((28, 27), (338, "pd_lil_butt", 8, 123), (339, "inven_lil_butt", 46, 123))
               + _controls((23, 23), (757, "mpcycleleftbutton", 155, 55), (758, "mpcyclerightbutton", 253, 55))
               + _HOLDER_FRAME + _fittings(("fixture", "follower_plate", 145, 26, (140, 80))) + _rings("cycle_ring", (166.5, 66.5), (264.5, 66.5)) + _lens(11, 9)),
    "character": (_controls((39, 39), (34, "char_common_skills", 527, 11), (35, "char_tech_skills", 595, 11), (36, "char_spells_skills", 663, 11)) + _controls((32, 32), (568, "char_schem_skills", 754, 21))
                  + _controls((19, 19), *[(23, "char_minus oldchar_minus", 409 if row < 2 else 170 if row < 6 else 313, y) for row, y in enumerate(_SHEET_ROWS)],
                              *[(24, "char_plus oldchar_plus", 465 if row < 2 else 224 if row < 6 else 367, y) for row, y in enumerate(_SHEET_ROWS)])
                  # the health and fatigue discs: the kit draws the 21 x 21 pair at the same corners
                  + _controls((21, 21), *[(770, "char_htftminus", 409, y) for y in _SHEET_ROWS[:2]], *[(771, "char_htftplus", 465, y) for y in _SHEET_ROWS[:2]])
                  + _fittings(*[("fixture", "stat_oval", x, 105 + 40 * row, (80, 45)) for row in range(4) for x in (167, 310)], ("fixture", "align_dial", 3, 128, (109, 111)),
                              ("fixture", "health_disc", 405, 122, (87, 68)), ("fixture", "fatigue_disc", 405, 192, (87, 67)))
                  + _rings("sheet_tab_ring", (547, 30.5), (615, 30.5), (683, 30.5)) + _lens(12, 10)),
    "logbook": (_controls((46, 41), (265, "tab_note", 696, 42), (267, "tab_quest", 696, 88), (271, "tab_rep", 696, 134), (266, "tab_blesscurse", 695, 180), (270, "tab_egoinjure", 696, 226),
                          (268, "tab_backgrnd", 696, 272), (269, "tab_keys", 696, 318)) + _controls((18, 22), (272, "pageturn_l", 213, 36), (273, "pageturn_r", 675, 36))
                + _lens(25, 24)),
    "reading": _controls((18, 22), (495, "wrtnbooklarro", 213, 36), (496, "wrtnbookrarro", 675, 36)) + _lens(25, 24),
    "world map": (_controls((111, 56), (811, "mapzoombut", 20, 165)) + _controls((106, 56), (812, "mapwholebut", 19, 267)) + _controls((57, 57), (813, "maptravelbut", 698, 312))
                  + _controls((45, 45), (139, "navbutton", 375, 347)) + _lens(25, 24)),
    "schematic": (_controls((18, 22), (372, "schm_larrow", 204, 16), (373, "schm_rarrow", 687, 16)) + _controls((51, 51), (357, "combinebutt", 76, 324))
                  + _controls((37, 36), (6, "bgrn_but", 29, 160), (6, "bgrn_but", 29, 248))
                  + _controls((27, 40), *[(art, f"{name}_tab", 707, 17 + 45 * i) for i, (art, name) in enumerate(zip((355, 356, 361, 362, 363, 364, 368, 369), _DISCIPLINES))])
                  + _fittings(("fixture", "schem_channel", 33, 315, (137, 70)), ("fixture", "gear_hat", 71, 141, (94, 80)), ("fixture", "gear_scroll", 65, 228, (109, 82)),
                              ("plate", "schematic_wide_button", 66 / UNIT, (1230 - 148) / UNIT, (167, 98))) + _lens(50, 26)),
    "options": _controls(OPTION_ARROW, *[row for x in (261, 531) for y in (122, 197, 272, 347) for row in ((667, "sldrbutt_l_arrow", x + 6, y + 21), (668, "sldrbutt_r_arrow", x + 180, y + 21))]),
}

# background -> (size in units, [(window, the background's corner in it)]): the pieces of `SteamwovenKitTable.Windows` and the doll views and covers laid over them.
# A background is searched for every control whose search area reaches it (`controls_on`), so also for those that stand beside it or above it.
BACKGROUNDS: dict[str, tuple[tuple[float, float], list[tuple[str, float, float]]]] = {
    "backdrop.pdoll": ((358, 400), [("inventory", 0, 0)]),
    "backdrop.inventor": ((442, 400), [("inventory", 358, 0), ("loot", 358, 0), ("barter", 358, 0)]),
    "backdrop.loot": ((358, 400), [("loot", 0, 0)]),
    "backdrop.loot_pd": ((358, 266), [("loot", 0, 134)]),
    "backdrop.barter": ((358, 400), [("barter", 0, 0)]),
    "backdrop.barter_follower": ((358, 400), [("barter", 0, 0)]),
    "backdrop.barter_pd": ((358, 243), [("barter", 0, 157)]),
    "backdrop.pd_cover4inven": ((342, 400), [("loot", 361, 0), ("barter", 361, 0)]),
    "backdrop.char_maint": ((800, 400), [("character", 0, 0)]),
    "backdrop.logbooks_side": ((165, 400), [("logbook", 0, 0)]),
    "backdrop.book_main": ((635, 400), [("logbook", 165, 0)]),
    "backdrop.writensidebar": ((132, 400), [("reading", 0, 0)]),
    "backdrop.readingdesk": ((668, 400), [("reading", 132, 0)]),
    "backdrop.mapmain": ((800, 400), [("world map", 0, 0)]),
    "backdrop.optionsmenuback": ((800, 600), [("options", 0, 0)]),
    "backdrop.schematic_base": ((800, 400), [("schematic", 0, 0)]),
    "backdrop.saveloadbackground": ((800, 400), [("save and load", 0, 0)]),
    "backdrop.pregencharacterbase": ((800, 400), [("pre-made characters", 0, 0)]),
    "backdrop.createcharacterbase": ((800, 400), [("new character", 0, 0)]),
    "backdrop.charrace_base": ((800, 400), [("race (undrawn)", 0, 0)]),
    "backdrop.portname_base": ((800, 400), [("portrait and name (undrawn)", 0, 0)]),
}

KNOWN: dict[tuple[str, int | str], str] = {
    # The owner's choice of 2026-12-24: the dome stays painted in, because the original's art 138 has it (it shows wherever the live button is hidden: the continent view, a map view off the start map, a Teleportation cast, WM62).
    ("backdrop.mapmain", 813): "kept by the owner 2026-12-24, painted into the original's art 138 too, #5491",
}


@dataclass(frozen=True)
class Finding:
    backdrop: str
    detail: str
    art: int | str | None = None     # `Control.key` of a painted control; None: an input finding
    known: str | None = None   # its row in KNOWN: the open issue or the owner's choice

    def line(self) -> str:
        return f"{self.backdrop}: {self.detail}" + (f" [known, {self.known}]" if self.known else "")


@dataclass
class Report:
    findings: list[Finding] = field(default_factory=list)
    looked: dict[str, tuple[int, float]] = field(default_factory=dict)   # background -> (controls compared, the best reading that is no finding)
    notes: list[str] = field(default_factory=list)

    @property
    def failed(self) -> list[Finding]:
        return [f for f in self.findings if not f.known]


def luma(rgba):
    return rgba[..., 0] * 0.299 + rgba[..., 1] * 0.587 + rgba[..., 2] * 0.114


def load(path: Path, units: tuple[float, float] | None = None):
    """The picture as straight RGBA floats at `SCALE` px a unit; `units` is its size in units (default: a master, `UNIT` px a unit)."""
    with Image.open(path) as opened:
        image = opened.convert("RGBA")
    width, height = units or (image.width / UNIT, image.height / UNIT)
    size = (max(1, round(width * SCALE)), max(1, round(height * SCALE)))
    # premultiplied, so what lies under full transparency does not leak into the edge
    return np.asarray(image.convert("RGBa").resize(size, Image.Resampling.BOX if size[0] < image.width else Image.Resampling.BICUBIC).convert("RGBA")).astype(float)


def over(top, ground):
    """`top` laid over `ground`, both straight RGBA of one size."""
    a, b = top[..., 3:] / 255, ground[..., 3:] / 255
    alpha = a + b * (1 - a)
    rgb = (top[..., :3] * a + ground[..., :3] * b * (1 - a)) / np.maximum(alpha, 1e-6)
    return np.concatenate([rgb, alpha * 255], axis=2)


def faces(control: Control, folder: Path | None, frames: Path | None) -> list[tuple[str, object]]:
    """Every look of a control or fitting that is on disk and holds a picture: (its name, RGBA)."""
    found = []
    for name in control.names if folder else ():
        base = None
        for kind in control.kinds:
            for look in LOOKS:
                path = folder / f"{kind}.{name}{look}.png"
                if not path.is_file():
                    continue
                picture = load(path)
                if look == "":
                    base = picture
                    glyph = folder / f"glyph.{name}.png"
                    if glyph.is_file():
                        sign = load(glyph)
                        if sign.shape == picture.shape:
                            found.append((f"{path.stem} + {glyph.stem}", over(sign, picture)))
                elif base is not None and base.shape == picture.shape:
                    picture = over(picture, base)      # an overlay look shows its plate; a whole one hides it
                found.append((path.stem, picture))
    if frames is not None and control.art:
        for path in sorted(frames.glob(f"{control.art}-*/f*.png")):
            found.append((f"original {path.parent.name} {path.stem}", load(path, control.size)))
    good = []
    for name, picture in found:
        shape = picture[..., 3] > 128
        if (shape.mean() >= MIN_SHAPE or not control.art) and luma(picture)[shape].std() >= FLAT:
            good.append((name, picture))
    return good


def correlation(ground, face):
    """The normalised correlation of `face` (RGBA) with the luma `ground` at every whole offset inside it."""
    mask = (face[..., 3] > 128).astype(float)
    count = mask.sum()
    picture = luma(face)
    centred = (picture - (picture * mask).sum() / count) * mask
    slide = lambda a, kernel: fftconvolve(a, kernel[::-1, ::-1], mode="valid")  # noqa: E731
    total = slide(ground, mask)
    spread = np.maximum(slide(ground * ground, mask) - total * total / count, count * FLAT ** 2)
    return slide(ground, centred) / np.sqrt(spread * (centred ** 2).sum())


def fine_correlation(patch, face) -> float:
    """The correlation of the fine drawing of `face` with the luma `patch` under it, inside the face's shape."""
    shape = face[..., 3] > 128
    weight = np.maximum(gaussian_filter(shape.astype(float), DETAIL * SCALE), 1e-3)
    fine = [(picture - gaussian_filter(picture * shape, DETAIL * SCALE) / weight)[shape] for picture in (luma(face), patch)]
    a, b = (values - values.mean() for values in fine)
    return float((a * b).sum() / np.sqrt(max((a * a).sum(), a.size * 0.25) * max((b * b).sum(), b.size * 0.25)))   # (half a luma step of spread is no drawing)


def beside_well(patch, face):
    """The face without the part that lies over a flat well of the ground, None when there is no such well (ARC-DEV-6068). A black socket correlates with a face that is mostly a dark dome, and its edge even with the fine drawing;
    but where the face has a sign and a sheen the well has nothing. A face really painted in shows its drawing there too (in the brightness the match itself gives, dimmed too): then nothing is taken away. Not told from a well: a dark face painted in with its darks clipped to plain black."""
    shape = face[..., 3] > 128
    well = shape & (maximum_filter(patch, 3) - minimum_filter(patch, 3) <= WELL_STEP)
    if well.sum() < WELL_SHARE * shape.sum():
        return None
    picture = luma(face)
    own = picture[shape] - picture[shape].mean()
    gain = float((own * (patch[shape] - patch[shape].mean())).sum() / max((own * own).sum(), 1e-6))
    expected = np.maximum(patch[shape].mean() + gain * (picture[well] - picture[shape].mean()), 0).std()      # what is darker than black is not to be seen in a painted face either
    if expected < FLAT / 2 or patch[well].std() >= WELL_DRAWN * expected:
        return None
    rest = face.copy()
    rest[binary_dilation(well, iterations=2), 3] = 0      # with the soft edge of the well, which is the well's too
    return rest


def without_well(match: Match, patch, face) -> Match:
    """`match`, judged by what the face shares with the ground beside a flat well under it."""
    rest = beside_well(patch, face)
    if rest is None:
        return match
    if (rest[..., 3] > 128).sum() < RAYS or luma(rest)[rest[..., 3] > 128].std() < FLAT:
        return replace(match, whole=0.0, fine=0.0)       # nothing of the face is left to be seen
    return replace(match, whole=min(match.whole, float(correlation(patch, rest)[0, 0])), fine=min(match.fine, fine_correlation(patch, rest)))


def peaks(scores, apart: tuple[int, int]):
    """The offsets (row, column) of the `PEAKS` best scores, best first, no two closer than `apart`."""
    left = scores.copy()
    for _ in range(PEAKS):
        j, i = np.unravel_index(int(left.argmax()), left.shape)
        if left[j, i] <= 0:
            return
        yield int(j), int(i)
        left[max(0, j - apart[0]):j + apart[0] + 1, max(0, i - apart[1]):i + apart[1] + 1] = 0


def controls_on(backdrop: str) -> list[Control]:
    """The controls that fit whole on the background within `REACH` of their place, places in units from its corner, each once."""
    (width, height), windows = BACKGROUNDS[backdrop]
    out: list[Control] = []
    for window, left, top in windows:
        for c in WINDOWS[window]:
            moved = replace(c, x=c.x - left, y=c.y - top)
            if (max(0, moved.x - REACH) + c.size[0] <= min(width, moved.x + c.size[0] + REACH) and max(0, moved.y - REACH) + c.size[1] <= min(height, moved.y + c.size[1] + REACH)
                    and moved not in out):
                out.append(moved)
    return out


@dataclass(frozen=True)
class Match:
    whole: float = 0.0     # the two correlations
    fine: float = 0.0
    x: float = 0.0         # units from the background's corner
    y: float = 0.0
    face: str = ""
    limits: tuple[float, float] = (PAINTED, FINE)

    @property
    def reading(self) -> float:
        return min(self.whole / self.limits[0], self.fine / self.limits[1])


def best_match(picture, control: Control, looks) -> Match:
    """The best fit of any look within `REACH` of the control's place."""
    ground = luma(picture) * picture[..., 3] / 255
    best = Match()
    for name, face in looks:
        h, w = face.shape[:2]
        x0, y0 = max(0, round((control.x - REACH) * SCALE)), max(0, round((control.y - REACH) * SCALE))
        x1, y1 = min(ground.shape[1], round((control.x + REACH) * SCALE) + w), min(ground.shape[0], round((control.y + REACH) * SCALE) + h)
        if x1 - x0 < w or y1 - y0 < h:
            continue
        scores = correlation(ground[y0:y1, x0:x1], face)
        for j, i in peaks(scores, (h // 6, w // 6)):
            x, y = x0 + i, y0 + j
            match = Match(float(scores[j, i]), fine_correlation(ground[y:y + h, x:x + w], face), x / SCALE, y / SCALE, name)
            if match.reading > best.reading:
                match = without_well(match, ground[y:y + h, x:x + w], face)
            if match.reading > best.reading:
                best = match
    return best


def ring_face(inner: float, outer: float, outside: bool = True):
    """A flat bright band on dark ground, `RING_MARGIN` units of ground on both sides (without `outside`: inside only), as a face."""
    reach = outer + RING_MARGIN
    half = int(np.ceil(reach * SCALE))
    ys, xs = np.mgrid[-half:half + 1, -half:half + 1]
    radius = np.hypot(xs, ys) / SCALE
    face = np.zeros((*radius.shape, 4))
    face[..., :3] = np.where((radius >= inner) & (radius <= outer), 200.0, 40.0)[..., None]
    face[..., 3] = np.where((radius <= (reach if outside else outer)) & (radius >= inner - RING_MARGIN), 255.0, 0.0)
    return face


def ring_shares(ground, x: float, y: float, inner: float, outer: float) -> tuple[float, float]:
    """The shares of the rays from (x, y) units on which the band's brightest sample is `RING_STEP` above the mean ground on both sides of it, and above that inside it alone."""
    angles = np.linspace(0, 2 * np.pi, RAYS, endpoint=False)

    def samples(start: float, stop: float):
        radii = np.arange(start, stop + 0.01, 0.5)[:, None]
        return map_coordinates(ground, [(y + radii * np.sin(angles)) * SCALE - 0.5, (x + radii * np.cos(angles)) * SCALE - 0.5], order=1, mode="nearest")

    band, inside, outside = samples(inner, outer).max(axis=0), samples(inner - RING_MARGIN - 0.5, inner - 1.5).mean(axis=0), samples(outer + 1.5, outer + RING_MARGIN + 0.5).mean(axis=0)
    return float((band - np.maximum(inside, outside) > RING_STEP).mean()), float((band - inside > RING_STEP).mean())


def best_ring(picture, control: Control) -> Match:
    """The best place of a ring's band within `REACH` of the control's place: `whole` the correlation, `fine` the share of rays. It is looked for twice (ARC-DEV-5891): with the ground on both sides, and by its opening alone, the
    band and what lies inside it. A ring inside a bright rim (the bars of the new character screen) does not stand out from the ground outside it, but its band is there all round its opening: `RING_INNER` of the rays, besides
    `RING_SHARE` of them on both sides, which tells it from the end of the bar's own rim or a dark socket in lighter wood."""
    ground = gaussian_filter(luma(picture) * picture[..., 3] / 255, 0.4 * SCALE)
    middle = (control.x + control.size[0] / 2, control.y + control.size[1] / 2)
    best = Match(limits=(RING_WHOLE, RING_SHARE))
    for size in RING_SIZES:
        inner, outer = (radius * size for radius in control.band)
        for outside in (True, False):
            face = ring_face(inner, outer, outside)
            side = face.shape[0]
            # the band must lie on the background; the margin may hang over its edge
            pad = int(np.ceil(RING_MARGIN * SCALE)) + 1
            padded = np.pad(ground, pad, mode="edge")
            x0, y0 = (max(0, round((at - REACH) * SCALE - side / 2) + pad) for at in middle)
            x1, y1 = (min(limit, round((at + REACH) * SCALE + side / 2) + pad) for at, limit in zip(middle, padded.shape[::-1]))
            if x1 - x0 < side or y1 - y0 < side:
                continue
            scores = correlation(padded[y0:y1, x0:x1], face)
            for j, i in peaks(scores, (3, 3)):
                x, y = (x0 + i - pad + side / 2) / SCALE, (y0 + j - pad + side / 2) / SCALE
                both, opening = ring_shares(ground, x, y, inner, outer)
                share = both if outside else min(both, opening * RING_SHARE / RING_INNER)
                match = Match(float(scores[j, i]), share, x - control.size[0] / 2, y - control.size[1] / 2, f"a ring of {inner:.1f} to {outer:.1f} units" + ("" if outside else ", by its opening"), best.limits)
                if match.reading > best.reading:
                    best = match
    return best


def check_backdrop(backdrop: str, picture, looks_of) -> tuple[list[Finding], int, float, list[str]]:
    """(painted controls, controls compared, the best clean reading, notes); `looks_of(control)` gives its faces."""
    hits: list[tuple[Match, Control]] = []
    notes, compared, clean = [], 0, 0.0
    for control in controls_on(backdrop):
        looks = looks_of(control)
        if control.band:
            match = max(best_ring(picture, control), best_match(picture, control, looks), key=lambda found: found.reading)
        else:
            if not looks:
                notes.append(f"{backdrop}: {control.title} not compared: no face of it on disk")
                continue
            match = best_match(picture, control, looks)
        compared += 1
        if match.reading >= 1:
            hits.append((match, control))
        else:
            clean = max(clean, match.reading)
    findings: list[Finding] = []
    taken: list[tuple[float, float, bool]] = []
    for match, control in sorted(hits, key=lambda hit: -hit[0].reading):
        middle = (match.x + control.size[0] / 2, match.y + control.size[1] / 2)
        if any(abs(middle[0] - a) < control.size[0] / 2 and abs(middle[1] - b) < control.size[1] / 2 and ring == bool(control.band) for a, b, ring in taken):
            continue      # the same painted picture, already named by a face that fits it better (a ring is named beside the control it stands round)
        taken.append((*middle, bool(control.band)))
        findings.append(Finding(backdrop, f"{control.title} is painted in at {match.x:.0f}, {match.y:.0f} units ({match.x - control.x:+.0f}, {match.y - control.y:+.0f} from the control's place), "
                                          f"correlation {match.whole:.2f}, {'share of rays' if match.limits == (RING_WHOLE, RING_SHARE) else 'fine'} {match.fine:.2f} with {match.face}", control.key, KNOWN.get((backdrop, control.key))))
    return findings, compared, clean, notes


def check_folder(masters: Path, folder: Path | list[Path], frames: Path | None = None, only: list[str] | None = None) -> Report:
    """Every background master in `masters` (or those named) against the faces in `folder` (of several: the parts of all of them) and the original's frames."""
    report = Report()
    folders = folder if isinstance(folder, list) else [folder]
    cache: dict[Control, list] = {}

    def looks_of(control: Control) -> list:
        key = replace(control, x=0, y=0)
        if key not in cache:
            cache[key] = [face for each in folders for face in faces(key, each, None)] + faces(key, None, frames)
        return cache[key]

    on_disk = {path.stem: path for path in sorted(masters.glob("backdrop.*.png"))}
    for name in only if only else sorted(on_disk.keys() | BACKGROUNDS.keys()):
        if name not in on_disk:
            if only:
                report.findings.append(Finding(name, "no such master in the folder"))
            else:
                report.notes.append(f"{name}: not on disk")
            continue
        if name not in BACKGROUNDS:
            report.findings.append(Finding(name, "a background with no row in painted_controls.BACKGROUNDS: add it and its window's controls"))
            continue
        try:
            picture = load(on_disk[name])
        except OSError as error:
            report.findings.append(Finding(name, f"cannot be read: {error}"))
            continue
        width, height = BACKGROUNDS[name][0]
        if abs(picture.shape[1] / SCALE - width) > 2 or abs(picture.shape[0] / SCALE - height) > 2:
            report.findings.append(Finding(name, f"is {picture.shape[1] / SCALE:.0f} x {picture.shape[0] / SCALE:.0f} units, its row says {width:g} x {height:g}"))
            continue
        findings, compared, clean, notes = check_backdrop(name, picture, looks_of)
        report.findings += findings
        report.looked[name] = (compared, clean)
        report.notes += notes
        if (faced := [c for c in controls_on(name) if not c.band]) and compared == len(controls_on(name)) - len(faced):
            report.findings.append(Finding(name, "no control of it could be compared: no face on disk"))
        report.notes += [f"{name}: {f'art {art}' if isinstance(art, int) else art} is no longer painted in, drop its row in KNOWN ({issue})"
                         for (backdrop, art), issue in KNOWN.items() if backdrop == name and all(f.art != art for f in findings)]
    return report


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--masters", type=Path, help="the folder of the backgrounds to judge")
    parser.add_argument("--faces", type=Path, help="the folder of the control parts (plate.*, glyph.*, state.*)")
    parser.add_argument("--frames", type=Path, help="the original's frames, <art>-<name>/f<n>.png")
    parser.add_argument("--backdrop", action="append", metavar="ID", help="look at this background only (repeatable)")
    args = parser.parse_args(argv)
    from tools.steamwoven_ui.shared import fit  # noqa: PLC0415
    root = fit.default_local_root()
    masters, frames = args.masters or root / "masters", args.frames or root / "census" / "frames"
    if not frames.is_dir() and not args.frames:
        print(f"note: no folder {frames}: only the kit's own faces are compared")
    folders = [args.faces] if args.faces else [masters] if masters == root / "masters" else [masters, root / "masters"]
    for path in (masters, *([args.faces] if args.faces else []), *([args.frames] if args.frames else [])):
        if not path.is_dir():
            print(f"PAINTED CONTROLS: no folder {path}")
            return 2
    report = check_folder(masters, folders, frames if frames.is_dir() else None, args.backdrop)
    for name, (compared, clean) in report.looked.items():
        print(f"{name}: {compared} controls compared, best clean reading {clean:.2f} (limit 1)")
    for note in report.notes:
        print(f"note: {note}")
    for finding in report.findings:
        print(finding.line())
    if not report.looked and not report.findings:
        print("PAINTED CONTROLS: no background to look at")
        return 2
    known = len(report.findings) - len(report.failed)
    print(f"PAINTED CONTROLS {'FAIL' if report.failed else 'PASS'}: {len(report.looked)} backgrounds, {len(report.failed)} finding(s), {known} known")
    return 1 if report.failed else 0


if __name__ == "__main__":
    if np is None:
        import os  # noqa: PLC0415
        from tools.steamwoven_ui.schematics import schematic  # noqa: PLC0415
        python = schematic.venv_python()
        os.execv(str(python), [str(python), "-B", str(Path(__file__).resolve()), *sys.argv[1:]])
    raise SystemExit(main())
