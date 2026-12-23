"""ARC-DEV-5356: no kit window background has a control (button, arrow, tab) painted in (TRD SWI-VER-12).

    python3 -B tools/steamwoven_ui/painted_controls.py [--masters DIR] [--faces DIR] [--frames DIR] [--backdrop ID ...]

Runs in the private venv of `schematic.py` (numpy, scipy, Pillow; made on first use). `--masters` holds the backgrounds to judge and `--faces` the kit's control parts (default for both: `masters/` of
the main checkout's `local/steamwoven-ui`); `--frames` holds the original's frames as `<art>-<name>/f<n>.png` at one pixel a unit (default `census/frames` there, left out when absent). Nothing is
written. Exit 0 = pass, 1 = a painted control or an input finding, 2 = no folder or background to look at.

How: `WINDOWS` names each window's controls and their places in window units, `BACKGROUNDS` the windows a background serves and where it lies in them. Each face of a control (the kit's plate, alone and
with its glyph, its hover, pressed and lit looks, the original's frames) is laid over the background at every offset of up to `REACH` units from the control's place, and the normalised correlation
of the luma inside the face's own shape is taken: 1 = the same picture whatever its brightness and contrast (`PAINTED`). That alone also answers to a single big edge (a page's side under a tab, a black socket
under a button), so at the `PEAKS` best offsets the fine drawing is compared too: the same correlation after everything wider than about `DETAIL` units is taken away (`FINE`). A control is painted in when both limits are
reached. The search round the place is the point: the logbook's tabs and arrow of #5350 were painted 41 units low. One painted picture is named once, by the face that fits it best.

The printed reading is the smaller of the two correlations' shares of their limits: 1 or more = painted in.
Measured 2026-12-23: the eight controls painted into the logbook's background before #5350 and the map's Travel button (#5491) correlate 0.93 to 0.99, fine 0.75 to 0.97 (0.78 to 0.94 and 0.68 to 0.91 with
the kit's own faces alone); clean ground reads at most 0.62 of the limit, the character sheet's empty black sockets under their plus and minus buttons 0.89. Not seen: a control painted turned, at another size or as another drawing than any face; an empty ring, plate or socket (hardware, #4407);
controls of a panel over the background (the sheet's pages) and controls without a fixed place (map markers, scroll knobs).

To cover another window or a new background add its rows to `WINDOWS` and `BACKGROUNDS`: a background master on disk with no row is a finding, not a skip. A row is a set of part names and a place, so a hardware
part can be listed like a control. `KNOWN` holds the findings that have an open issue: they are printed and do not fail.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass, field
from pathlib import Path

try:
    import numpy as np
    from PIL import Image
    from scipy.ndimage import gaussian_filter
    from scipy.signal import fftconvolve
except ImportError:  # the system python has none: main() continues in the private venv, the tables stay importable
    np = None  # type: ignore[assignment]

ROOT = Path(__file__).resolve().parents[2]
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
MIN_SHAPE = 0.25   # share of the frame a look must cover: an overlay with less (a rim light, a sign) is no face by itself
LOOKS = ("", "_hover", "_pressed")


@dataclass(frozen=True)
class Control:
    art: int
    names: tuple[str, ...]     # part names after `plate.`, `glyph.` or `state.`
    x: float                   # window units, top left of the art
    y: float
    size: tuple[int, int]      # the art's frame, units

    @property
    def title(self) -> str:
        return f"art {self.art} {self.names[0]}"


def _controls(size: tuple[int, int], *rows: tuple) -> list[Control]:
    return [Control(art, tuple(names.split()), x, y, size) for art, names, x, y in rows]


LOGBOOK = "src/Arcanum.Presentation/AreaLogbookArt.cs"
SHEET = "src/Arcanum.Presentation/AreaCharacterSheetArt.cs"
PACK = "src/Arcanum.World/AreaInventoryArtLayout.cs"
LOOT = "src/Arcanum.World/AreaLootArt.cs"
BARTER = "src/Arcanum.Presentation/AreaBarterArt.cs"
TOGGLE = "src/Arcanum.World/AreaHeroDollToggle.cs"
STATS = "src/Arcanum.World/AreaStatHotSpots.cs"
SCHEMATIC = "src/Arcanum.World/AreaSchematicWindowLayout.cs"
WORLD_MAP = "src/Arcanum.Presentation/AreaWorldMapArt.cs"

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
}

_BOXES = _controls((80, 43), (224, "drop_off drop_on drop_ill", 703, 344), (342, "use_box_off use_box_on use_box_ill", 703, 290))
_ARRANGE = _controls((28, 27), (340, "tiny_butt", 763, 197))
_HERO_DOLL = (_controls((28, 27), (338, "pd_lil_butt", 713, 37), (339, "inven_lil_butt", 751, 37)) + _controls((54, 71), (676, "totalattack", 374, 318))
              + _controls((83, 71), (677, "totaldefens", 599, 319)))
_SHEET_ROWS = [(144 if row == 0 else 214) if row < 2 else 117 + 40 * ((row - 2) % 4) for row in range(10)]
_DISCIPLINES = ("anatomical", "chemistry", "electrical", "explosives", "gunsmithy", "mechanical", "smithy", "theraputics")

WINDOWS: dict[str, list[Control]] = {
    "inventory": _BOXES + _ARRANGE + _controls((54, 71), (676, "totalattack", 29, 318)) + _controls((83, 71), (677, "totaldefens", 254, 319)),
    "loot": _BOXES + _ARRANGE + _HERO_DOLL + _controls((51, 50), (808, "takeallbutt", 301, 47)) + _controls((28, 27), (338, "pd_lil_butt", 23, 108), (339, "inven_lil_butt", 74, 108)),
    "barter": (_BOXES + _ARRANGE + _HERO_DOLL + _controls((80, 43), (345, "gamble_box_off gamble_box_on gamble_box_ill", 703, 236))
               + _controls((28, 27), (338, "pd_lil_butt", 8, 123), (339, "inven_lil_butt", 46, 123))
               + _controls((23, 23), (757, "mpcycleleftbutton", 155, 55), (758, "mpcyclerightbutton", 253, 55))),
    "character": (_controls((39, 39), (34, "char_common_skills", 527, 11), (35, "char_tech_skills", 595, 11), (36, "char_spells_skills", 663, 11)) + _controls((32, 32), (568, "char_schem_skills", 754, 21))
                  + _controls((19, 19), *[(23, "char_minus oldchar_minus", 409 if row < 2 else 170 if row < 6 else 313, y) for row, y in enumerate(_SHEET_ROWS)],
                              *[(24, "char_plus oldchar_plus", 465 if row < 2 else 224 if row < 6 else 367, y) for row, y in enumerate(_SHEET_ROWS)])
                  # the health and fatigue discs: the kit draws the 21 x 21 pair at the same corners
                  + _controls((21, 21), *[(770, "char_htftminus", 409, y) for y in _SHEET_ROWS[:2]], *[(771, "char_htftplus", 465, y) for y in _SHEET_ROWS[:2]])),
    "logbook": (_controls((46, 41), (265, "tab_note", 696, 42), (267, "tab_quest", 696, 88), (271, "tab_rep", 696, 134), (266, "tab_blesscurse", 695, 180), (270, "tab_egoinjure", 696, 226),
                          (268, "tab_backgrnd", 696, 272), (269, "tab_keys", 696, 318)) + _controls((18, 22), (272, "pageturn_l", 213, 36), (273, "pageturn_r", 675, 36))),
    "world map": (_controls((111, 56), (811, "mapzoombut", 20, 165)) + _controls((106, 56), (812, "mapwholebut", 19, 267)) + _controls((57, 57), (813, "maptravelbut", 698, 312))
                  + _controls((45, 45), (139, "navbutton", 375, 347))),
    "schematic": (_controls((18, 22), (372, "schm_larrow", 204, 16), (373, "schm_rarrow", 687, 16)) + _controls((51, 51), (357, "combinebutt", 76, 324))
                  + _controls((37, 36), (6, "bgrn_but", 29, 160), (6, "bgrn_but", 29, 248))
                  + _controls((27, 40), *[(art, f"{name}_tab", 707, 17 + 45 * i) for i, (art, name) in enumerate(zip((355, 356, 361, 362, 363, 364, 368, 369), _DISCIPLINES))])),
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
    "backdrop.mapmain": ((800, 400), [("world map", 0, 0)]),
    "backdrop.schematic_base": ((800, 400), [("schematic", 0, 0)]),
}

KNOWN: dict[tuple[str, int], str] = {
    ("backdrop.mapmain", 813): "#5491",     # the original's art 138 has the dome painted in too
}


@dataclass(frozen=True)
class Finding:
    backdrop: str
    detail: str
    art: int | None = None     # a painted control; None: an input finding
    known: str | None = None   # the open issue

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


def faces(control: Control, folder: Path, frames: Path | None) -> list[tuple[str, object]]:
    """Every look of a control that is on disk and holds a picture: (its name, RGBA)."""
    found = []
    for name in control.names:
        base = None
        for kind in ("plate", "state"):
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
    if frames is not None:
        for path in sorted(frames.glob(f"{control.art}-*/f*.png")):
            found.append((f"original {path.parent.name} {path.stem}", load(path, control.size)))
    good = []
    for name, picture in found:
        shape = picture[..., 3] > 128
        if shape.mean() >= MIN_SHAPE and luma(picture)[shape].std() >= FLAT:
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
            moved = Control(c.art, c.names, c.x - left, c.y - top, c.size)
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

    @property
    def reading(self) -> float:
        return min(self.whole / PAINTED, self.fine / FINE)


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
                best = match
    return best


def check_backdrop(backdrop: str, picture, looks_of) -> tuple[list[Finding], int, float, list[str]]:
    """(painted controls, controls compared, the best clean reading, notes); `looks_of(control)` gives its faces."""
    hits: list[tuple[Match, Control]] = []
    notes, compared, clean = [], 0, 0.0
    for control in controls_on(backdrop):
        looks = looks_of(control)
        if not looks:
            notes.append(f"{backdrop}: {control.title} not compared: no face of it on disk")
            continue
        compared += 1
        match = best_match(picture, control, looks)
        if match.reading >= 1:
            hits.append((match, control))
        else:
            clean = max(clean, match.reading)
    findings: list[Finding] = []
    taken: list[tuple[float, float]] = []
    for match, control in sorted(hits, key=lambda hit: -hit[0].reading):
        middle = (match.x + control.size[0] / 2, match.y + control.size[1] / 2)
        if any(abs(middle[0] - a) < control.size[0] / 2 and abs(middle[1] - b) < control.size[1] / 2 for a, b in taken):
            continue      # the same painted picture, already named by a face that fits it better
        taken.append(middle)
        findings.append(Finding(backdrop, f"{control.title} is painted in at {match.x:.0f}, {match.y:.0f} units ({match.x - control.x:+.0f}, {match.y - control.y:+.0f} from the control's place), "
                                          f"correlation {match.whole:.2f}, fine {match.fine:.2f} with {match.face}", control.art, KNOWN.get((backdrop, control.art))))
    return findings, compared, clean, notes


def check_folder(masters: Path, folder: Path, frames: Path | None = None, only: list[str] | None = None) -> Report:
    """Every background master in `masters` (or those named) against the faces in `folder` and the original's frames."""
    report = Report()
    cache: dict[Control, list] = {}

    def looks_of(control: Control) -> list:
        key = Control(control.art, control.names, 0, 0, control.size)
        if key not in cache:
            cache[key] = faces(key, folder, frames)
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
        if controls_on(name) and not compared:
            report.findings.append(Finding(name, "no control of it could be compared: no face on disk"))
        report.notes += [f"{name}: art {art} is no longer painted in, drop its row in KNOWN ({issue})"
                         for (backdrop, art), issue in KNOWN.items() if backdrop == name and all(f.art != art for f in findings)]
    return report


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--masters", type=Path, help="the folder of the backgrounds to judge")
    parser.add_argument("--faces", type=Path, help="the folder of the control parts (plate.*, glyph.*, state.*)")
    parser.add_argument("--frames", type=Path, help="the original's frames, <art>-<name>/f<n>.png")
    parser.add_argument("--backdrop", action="append", metavar="ID", help="look at this background only (repeatable)")
    args = parser.parse_args(argv)
    from tools.steamwoven_ui import fit  # noqa: PLC0415
    root = fit.default_local_root()
    masters, folder, frames = args.masters or root / "masters", args.faces or root / "masters", args.frames or root / "census" / "frames"
    if not frames.is_dir() and not args.frames:
        print(f"note: no folder {frames}: only the kit's own faces are compared")
    for path in (masters, folder, *([args.frames] if args.frames else [])):
        if not path.is_dir():
            print(f"PAINTED CONTROLS: no folder {path}")
            return 2
    report = check_folder(masters, folder, frames if frames.is_dir() else None, args.backdrop)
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
        from tools.steamwoven_ui import schematic  # noqa: PLC0415
        python = schematic.venv_python()
        os.execv(str(python), [str(python), "-B", str(Path(__file__).resolve()), *sys.argv[1:]])
    raise SystemExit(main())
