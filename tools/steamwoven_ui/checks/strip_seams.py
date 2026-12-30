"""ARC-UI-3189, ARC-UI-5925: the edges of the window backgrounds at the interface strips, against the original's (TRD SWI-VER-5).

    python3 -B tools/steamwoven_ui/checks/strip_seams.py [--masters DIR] [--originals DIR] [--bare] [--json OUT.json]

For every kit window (`SteamwovenKitTable.Windows`) and two-strip screen (`Screens`) this lays the strip masters with their hardware layers above and
below the window's own background masters (150 + 1440 + 570 rows, SWI-LAY-10). The layouts are read from `SteamwovenKitComposer.cs`, so a window wired
there is measured without a change here. A window whose background or strip has no master is listed as missing, never passed over in silence. `--bare`
leaves the hardware layers out.

GATE: `wood`, the mean light of the wood in the outermost EDGE_UNITS units at a join over the original's in the same place (its arts, from the census
frames, laid the same way), is within WOOD_BOUND of 1. Where a kit part or its shadow stands in the original's art, the columns are left out
(`COVERED`): the background has bare wood there and the part brings its own shadow.

`ratio` is the seam ratio (`surface_metrics.join_seam`), a number without a bound. It was the gate (1.5) until ARC-UI-5925: the original keeps the
wood's light to the last row and then has the strip's crisp line, so its own joins measure 1.5 to 4.3 at its own size, and holding 1.5 needed a
glow over the strip that the original does not have. `edge` is that line: the mean luma of the brightest row within EDGE_ROWS of the join, and that
row less the ground of the background beside it.

Exit code 0: every measured join passes; 1: a join fails; 2: nothing could be measured. Standard library only; reads local art, writes numbers.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from concurrent.futures import ProcessPoolExecutor
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.materials import surface_metrics  # noqa: E402

KIT = Path(__file__).resolve().parents[1] / "kit.json"
COMPOSER = ROOT / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs"
EDGE_UNITS, WOOD_BOUND = 2, 0.1
K = 3.6                                # master px per unit
WIDTH, TOP_H, WINDOW_H, BOTTOM_H = 2880, 150, 1440, 570
WORKERS = 4                            # processes: the PNG decoding and the measuring are plain Python
BAND = surface_metrics.SEAM_BAND + 2   # rows kept on each side of a join
EDGE_ROWS = 8

Layer = tuple[str, int, int]           # part, x, y from the corner of its strip or of the window zone


class SeamError(Exception):
    pass


@dataclass(frozen=True)
class Screen:
    name: str
    top: tuple[Layer, ...]
    window: tuple[Layer, ...]
    bottom: tuple[Layer, ...]


def _block(source: str, start: str) -> str:
    """The initializer that follows the declaration `start` (up to the line that closes it)."""
    at = source.find(start)
    if at < 0:
        raise SeamError(f"{COMPOSER.name}: no '{start}'")
    end = re.search(r"^    [}\]];", source[at:], re.M)
    if end is None:
        raise SeamError(f"{COMPOSER.name}: '{start}' has no end")
    return "\n".join(line for line in source[at:at + end.start()].splitlines() if not line.lstrip().startswith("//"))


def _whole(what: str, found: int, named: int) -> None:
    """A row the expressions here do not match must not drop out in silence."""
    if found != named or not named:
        raise SeamError(f"{COMPOSER.name}: {found} of {named} {what} understood")


def _layers(block: str) -> tuple[Layer, ...]:
    found = tuple((part, int(x), int(y)) for part, x, y in re.findall(r'new\("(hardware\.\w+)", (\d+), (\d+)', block))
    _whole("strip layers", len(found), len(re.findall(r'new\((?!"board\.)', block)))
    return found


# The windows the table names in one piece, but the game covers in part (master px in the zone; the covers of the loot and barter windows and of the hero's doll).
HERO_DOLL, MERCHANT_DOLL = ("backdrop.pd_cover4inven", 1300, 0), ("backdrop.barter_pd", 0, 564)
SHOP = "OpeningShop (two strips)"
COVERS = (("Loot", "body's doll", ("backdrop.loot_pd", 0, 480)), ("Loot", "hero's doll", HERO_DOLL), ("Barter", "merchant's doll", MERCHANT_DOLL),
          ("Barter", "hero's doll", HERO_DOLL), (SHOP, "merchant's doll", MERCHANT_DOLL), (SHOP, "hero's doll", HERO_DOLL))


# window units where the original's art has a kit part, or a part's shadow, over the wood at that join: screen -> join -> (x0, x1)
SHEET_COVERED = {"bottom": ((20, 480),)}                                    # the derived-stats frame's shadow
DOLL_COVERED = {"bottom": ((478, 600),)}                                   # the frame under the hero's doll, which the inventory has at x 120
COVERED = {"Inventory": {"bottom": ((120, 240),)}, **{f"{name}, hero's doll": DOLL_COVERED for name in ("Loot", "Barter", SHOP)}, "Character": SHEET_COVERED, "CharacterEditor (two strips)": SHEET_COVERED,
           "Logbook": {"bottom": ((400, 440),)},                            # the book's spine
           "Schematic": {"top": ((520, 720),)}}                             # the tabs' rail: this art alone has no strip's shade there (TRD, the plank)
DESK_ART = "489"                       # the bare desk has no art of its own: the note's shows most of it


def screens(source: str) -> list[Screen]:
    strips = _block(source, "SteamwovenKitStripSpec> Strips")
    top_text, _, bottom_text = strips.partition("[AreaBarStrip.Bottom]")
    top = (("board.inttop", 0, 0), *_layers(top_text))
    bottom = (("board.intbotom", 0, 0), *_layers(bottom_text))
    windows: dict[str, tuple[Layer, ...]] = {}
    table = _block(source, "SteamwovenKitWindowSpec> Windows")
    for name, body in re.findall(r"\[SteamwovenKitWindow\.(\w+)\] = new\(\[(.*?)\]\)", table):
        x, pieces = 0, []
        for part, width in re.findall(r'\("([\w.]+)", (\d+)\)', body):
            pieces.append((part, x, 0))
            x += int(width)
        _whole(f"pieces of {name}", len(pieces), body.count("("))
        if x != WIDTH:
            raise SeamError(f"{COMPOSER.name}: the pieces of {name} are {x} px wide together, not {WIDTH}")
        windows[name] = tuple(pieces)
    _whole("windows", len(windows), table.count("[SteamwovenKitWindow."))
    out = [Screen(name, top, pieces, bottom) for name, pieces in windows.items()]
    menu_top, menu_bottom = _layers(_block(source, "MenuTopLayers { get; }")), _layers(_block(source, "MenuBottomLayers { get; }"))
    table = _block(source, "SteamwovenKitScreenSpec> Screens")
    rows = re.findall(r'\[SteamwovenKitScreen\.(\w+)\] = new\("([\w.]+)", (null|"[\w.]+"), "([\w.]+)",\s*\[[^\]]*\], (null|SteamwovenKitWindow\.\w+)', table)
    _whole("two-strip screens", len(rows), table.count("[SteamwovenKitScreen."))
    for name, top_part, part, bottom_part, window in rows:
        pieces = windows[window.split(".")[1]] if part == "null" else ((part.strip('"'), 0, 0),)
        out.append(Screen(f"{name} (two strips)", ((top_part, 0, 0), *menu_top), pieces, ((bottom_part, 0, 0), *menu_bottom)))
    known = {s.name: s for s in out}
    for base, label, cover in COVERS:
        if base not in known:
            raise SeamError(f"{COMPOSER.name}: no window {base} for its cover")
        out.append(Screen(f"{base}, {label}", known[base].top, (*known[base].window, cover), known[base].bottom))
    return out


class Masters:
    def __init__(self, folder: Path):
        self.folder, self.cache, self.slabs = folder, {}, {}

    def has(self, part: str) -> bool:
        return (self.folder / f"{part}.png").is_file()

    def load(self, parts, pool) -> None:
        """Decodes the parts that have a master, several at a time."""
        found = sorted(p for p in set(parts) if self.has(p) and p not in self.cache)
        self.cache.update(zip(found, pool.map(pngio.read, [self.folder / f"{p}.png" for p in found])))

    def get(self, part: str) -> pngio.Image:
        if part not in self.cache:
            self.cache[part] = pngio.read(self.folder / f"{part}.png")
        return self.cache[part]


def slab(masters: Masters, layers, y0: int, y1: int, width: int = WIDTH) -> bytearray:
    """Rows y0 to y1 of the layers laid over black in order (RGBA, opaque). Kept in `masters`: the windows share their strips and pieces."""
    key = (tuple(layers), y0, y1, width)
    if key not in masters.slabs:
        masters.slabs[key] = _slab(masters, layers, y0, y1, width)
    return masters.slabs[key]


def _slab(masters: Masters, layers, y0: int, y1: int, width: int) -> bytearray:
    out = bytearray(b"\x00\x00\x00\xff" * (width * (y1 - y0)))
    for part, left, top in layers:
        image = masters.get(part)
        for y in range(max(y0, top), min(y1, top + image.h)):
            for x in range(min(image.w, width - left)):
                s, t = ((y - top) * image.w + x) * 4, ((y - y0) * width + left + x) * 4
                a = image.data[s + 3]
                if a == 255:
                    out[t:t + 3] = image.data[s:s + 3]
                elif a:
                    for c in range(3):
                        out[t + c] = (image.data[s + c] * a + out[t + c] * (255 - a) + 127) // 255
    return out


def clear_columns(name: str, join: str, width: int) -> list[int]:
    """The units at a join where the original's art shows its wood."""
    covered = COVERED.get(name, {}).get(join, ())
    return [x for x in range(width) if not any(x0 <= x < x1 for x0, x1 in covered)]


class Originals:
    """The original's window arts at their own size, laid as the kit lays its backgrounds."""

    def __init__(self, frames: Path):
        self.frames, self.cache = frames, {}
        self.arts = {part["id"]: part["source_arts"][0] for part in json.loads(KIT.read_text(encoding="utf-8"))["parts"] if part.get("source_arts")}
        self.arts["backdrop.readingdesk"] = DESK_ART

    def art(self, part: str) -> pngio.Image:
        number = self.arts.get(part)
        if number not in self.cache:
            found = sorted(self.frames.glob(f"{number}-*/f0.png")) if number else []
            if len(found) != 1:
                raise SeamError(f"{part}: {len(found)} original pictures of art {number} in {self.frames}")
            self.cache[number] = pngio.read(found[0])
        return self.cache[number]

    def light(self, layers, y0: int, y1: int, columns: list[int]) -> float:
        """The mean luma of the units in rows y0 to y1 of the window."""
        seen = {}
        for part, left, top in layers:
            image, x0, top = self.art(part), round(left / K), round(top / K)
            for y in range(max(y0, top), min(y1, top + image.h)):
                for x in columns:
                    if 0 <= x - x0 < image.w:
                        at = ((y - top) * image.w + x - x0) * 4
                        share = image.data[at + 3] / 255                    # a cover's art is clear outside its shape: what lies under it shows
                        seen[x, y] = luma(image.data[at:at + 3]) * share + seen.get((x, y), 0.0) * (1 - share)
        return sum(seen.values()) / len(seen)


def luma(rgb) -> float:
    return 0.299 * rgb[0] + 0.587 * rgb[1] + 0.114 * rgb[2]


def wood_light(window: bytearray, last: bool, columns: list[int], width: int = WIDTH) -> float:
    """The mean luma of the kit's outermost EDGE_UNITS units in those columns."""
    rows, edge = len(window) // (width * 4), round(EDGE_UNITS * K)
    lines = range(rows - edge, rows) if last else range(edge)
    spans = [(round(x * K), round((x + 1) * K)) for x in columns]
    values = [luma(window[at:at + 3]) for y in lines for x0, x1 in spans for at in range((y * width + x0) * 4, (y * width + min(x1, width)) * 4, 4)]
    return sum(values) / len(values)


def measure_join(above: bytearray, below: bytearray, ground_below: bool, original: float, columns: list[int], width: int = WIDTH) -> dict:
    rows = len(above) // (width * 4)
    image = pngio.Image(width, rows + len(below) // (width * 4), above + below)
    ratio = surface_metrics.join_seam(image, "y", rows)
    values = surface_metrics.luma(image)
    row = [sum(values[y * width:(y + 1) * width]) / width for y in range(image.h)]
    ground = row[rows + EDGE_ROWS:] if ground_below else row[:rows - EDGE_ROWS]
    peak = max(row[rows - EDGE_ROWS:rows + EDGE_ROWS])
    wood = wood_light(below if ground_below else above, not ground_below, columns, width) / original
    return {"wood": round(wood, 2), "passed": abs(wood - 1) <= WOOD_BOUND + 1e-9, "ratio": round(ratio, 2),
            "edge_luma": round(peak, 1), "edge_over_ground": round(peak - sum(ground) / len(ground), 1)}


def measure(screen: Screen, masters: Masters, originals: Originals, bare: bool = False) -> dict:
    result, jobs = plan(screen, masters, originals, bare)
    return {**result, **{join: measure_join(*job) for join, job in jobs.items()}}


def plan(screen: Screen, masters: Masters, originals: Originals, bare: bool = False) -> tuple[dict, dict[str, tuple]]:
    """The window's row without its joins, and the arguments of `measure_join` for each join (none when a master is missing)."""
    top, bottom = (screen.top[:1], screen.bottom[:1]) if bare else (screen.top, screen.bottom)
    missing = sorted({part for part, _, _ in (*top, *screen.window, *bottom) if not masters.has(part)})
    if missing:
        return {"window": screen.name, "missing": missing}, {}
    head, foot = slab(masters, screen.window, 0, BAND), slab(masters, screen.window, WINDOW_H - BAND, WINDOW_H)
    units, height = round(WIDTH / K), round(WINDOW_H / K)
    upper, lower = clear_columns(screen.name, "top", units), clear_columns(screen.name, "bottom", units)
    return {"window": screen.name}, {
        "top": (slab(masters, top, TOP_H - BAND, TOP_H), head, True, originals.light(screen.window, 0, EDGE_UNITS, upper), upper),
        "bottom": (foot, slab(masters, bottom, 0, BAND), False, originals.light(screen.window, height - EDGE_UNITS, height, lower), lower)}


def measure_all(rows: list[Screen], masters: Masters, originals: Originals, bare: bool = False) -> list[dict]:
    with ProcessPoolExecutor(WORKERS) as pool:
        masters.load((part for s in rows for part, _, _ in (*s.top, *s.window, *s.bottom)), pool)
        plans = [plan(s, masters, originals, bare) for s in rows]
        waiting = [(result, {join: pool.submit(measure_join, *job) for join, job in jobs.items()}) for result, jobs in plans]
        return [{**result, **{join: job.result() for join, job in jobs.items()}} for result, jobs in waiting]


def lines(results: list[dict]) -> list[str]:
    out = [f"| Window | Join | Wood against the original | Gate 1 +- {WOOD_BOUND} | Seam ratio | Edge luma (over the ground) |", "| --- | --- | --- | --- | --- | --- |"]
    for r in results:
        if "missing" in r:
            out.append(f"| {r['window']} | - | - | not measured: no master of {', '.join(r['missing'])} | - | - |")
            continue
        for join in ("top", "bottom"):
            j = r[join]
            out.append(f"| {r['window']} | {join} | {j['wood']:.2f} | {'pass' if j['passed'] else 'FAIL'} | {j['ratio']:.2f} | {j['edge_luma']:.0f} ({j['edge_over_ground']:+.0f}) |")
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--masters", type=Path, default=None, help="default: local/steamwoven-ui/masters of the main checkout")
    parser.add_argument("--originals", type=Path, default=None, help="default: local/steamwoven-ui/census/frames of the main checkout")
    parser.add_argument("--bare", action="store_true", help="the strips without their hardware layers")
    parser.add_argument("--json", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.masters is None or args.originals is None:
        from tools.steamwoven_ui.shared import fit
        args.masters = args.masters or fit.default_local_root() / "masters"
        args.originals = args.originals or fit.default_local_root() / "census" / "frames"
    masters = Masters(args.masters)
    results = measure_all(screens(COMPOSER.read_text(encoding="utf-8")), masters, Originals(args.originals), args.bare)
    print("\n".join(lines(results)))
    if args.json:
        args.json.write_text(json.dumps({"wood_bound": WOOD_BOUND, "bare": args.bare, "windows": results}, indent=2) + "\n", encoding="utf-8")
    joins = [(r["window"], j) for r in results if "missing" not in r for j in ("top", "bottom") if not r[j]["passed"]]
    measured = sum("missing" not in r for r in results)
    print(f"SEAMS {'NONE' if not measured else 'FAIL' if joins else 'PASS'}: {measured} windows measured, {len(joins)} joins off the original by more than {WOOD_BOUND}, {len(results) - measured} windows without masters")
    return 2 if not measured else 1 if joins else 0


if __name__ == "__main__":
    raise SystemExit(main())
