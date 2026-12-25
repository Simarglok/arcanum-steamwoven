"""ARC-UI-3189: the seam ratio (TRD SWI-VER-5) of the interface strips against the window backgrounds they stand beside in the game.

    python3 -B tools/steamwoven_ui/strip_seams.py [--masters DIR] [--bare] [--json OUT.json]

For every kit window (`SteamwovenKitTable.Windows`) and two-strip screen (`Screens`) this lays the strip masters with their hardware layers above and
below the window's own background masters (150 + 1440 + 570 rows, SWI-LAY-10) and measures `surface_metrics.join_seam` at both joins. The layouts are read
from `SteamwovenKitComposer.cs`, so a window wired there is measured without a change here. A window whose background or strip has no master is listed as
missing, never passed over in silence. `--bare` leaves the hardware layers out.

GATE 1.5 is the kit's requirement (SWI-VER-5): a join above it fails. TARGET 1.8 is the owner's softer condition for the strips of method A (SWI-GEN-5,
condition 4: not worse than the original's 1.82 and 1.73): a failing join at or below it is marked `within 1.8`, and it still fails the gate.

`edge` is the light line the owner sees at a join: the mean luma of the brightest row within EDGE_ROWS of it, and that row less the ground of the
background beside it. It is the bevel of the strip's own art (the original has it too), a number to compare and not a gate.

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

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import pngio, surface_metrics  # noqa: E402

COMPOSER = ROOT / "src" / "Arcanum.Presentation" / "SteamwovenKitComposer.cs"
GATE, TARGET = 1.5, 1.8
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
# Accepted backgrounds the viewer does not name yet (#3034 wires them); the composer's own row replaces this one.
WAITING = {"Reading": (("backdrop.writensidebar", 0, 0), ("backdrop.readingdesk", 474, 0))}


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
    for name, pieces in WAITING.items():
        windows.setdefault(name, pieces)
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


def measure_join(above: bytearray, below: bytearray, ground_below: bool, width: int = WIDTH) -> dict:
    rows = len(above) // (width * 4)
    image = pngio.Image(width, rows + len(below) // (width * 4), above + below)
    ratio = surface_metrics.join_seam(image, "y", rows)
    values = surface_metrics.luma(image)
    row = [sum(values[y * width:(y + 1) * width]) / width for y in range(image.h)]
    ground = row[rows + EDGE_ROWS:] if ground_below else row[:rows - EDGE_ROWS]
    peak = max(row[rows - EDGE_ROWS:rows + EDGE_ROWS])
    return {"ratio": round(ratio, 2), "passed": ratio <= GATE, "within_target": ratio <= TARGET,
            "edge_luma": round(peak, 1), "edge_over_ground": round(peak - sum(ground) / len(ground), 1)}


def measure(screen: Screen, masters: Masters, bare: bool = False) -> dict:
    result, jobs = plan(screen, masters, bare)
    return {**result, **{join: measure_join(*job) for join, job in jobs.items()}}


def plan(screen: Screen, masters: Masters, bare: bool = False) -> tuple[dict, dict[str, tuple]]:
    """The window's row without its joins, and the arguments of `measure_join` for each join (none when a master is missing)."""
    top, bottom = (screen.top[:1], screen.bottom[:1]) if bare else (screen.top, screen.bottom)
    missing = sorted({part for part, _, _ in (*top, *screen.window, *bottom) if not masters.has(part)})
    if missing:
        return {"window": screen.name, "missing": missing}, {}
    head, foot = slab(masters, screen.window, 0, BAND), slab(masters, screen.window, WINDOW_H - BAND, WINDOW_H)
    return {"window": screen.name}, {"top": (slab(masters, top, TOP_H - BAND, TOP_H), head, True), "bottom": (foot, slab(masters, bottom, 0, BAND), False)}


def measure_all(rows: list[Screen], masters: Masters, bare: bool = False) -> list[dict]:
    with ProcessPoolExecutor(WORKERS) as pool:
        masters.load((part for s in rows for part, _, _ in (*s.top, *s.window, *s.bottom)), pool)
        plans = [plan(s, masters, bare) for s in rows]
        waiting = [(result, {join: pool.submit(measure_join, *job) for join, job in jobs.items()}) for result, jobs in plans]
        return [{**result, **{join: job.result() for join, job in jobs.items()}} for result, jobs in waiting]


def lines(results: list[dict]) -> list[str]:
    out = ["| Window | Join | Seam ratio | Gate 1.5 | Edge luma (over the ground) |", "| --- | --- | --- | --- | --- |"]
    for r in results:
        if "missing" in r:
            out.append(f"| {r['window']} | - | - | not measured: no master of {', '.join(r['missing'])} | - |")
            continue
        for join in ("top", "bottom"):
            j = r[join]
            verdict = "pass" if j["passed"] else "FAIL (within 1.8)" if j["within_target"] else "FAIL"
            out.append(f"| {r['window']} | {join} | {j['ratio']:.2f} | {verdict} | {j['edge_luma']:.0f} ({j['edge_over_ground']:+.0f}) |")
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--masters", type=Path, default=None, help="default: local/steamwoven-ui/masters of the main checkout")
    parser.add_argument("--bare", action="store_true", help="the strips without their hardware layers")
    parser.add_argument("--json", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.masters is None:
        from tools.steamwoven_ui import fit
        args.masters = fit.default_local_root() / "masters"
    masters = Masters(args.masters)
    results = measure_all(screens(COMPOSER.read_text(encoding="utf-8")), masters, args.bare)
    print("\n".join(lines(results)))
    if args.json:
        args.json.write_text(json.dumps({"gate": GATE, "target": TARGET, "bare": args.bare, "windows": results}, indent=2) + "\n", encoding="utf-8")
    joins = [(r["window"], j) for r in results if "missing" not in r for j in ("top", "bottom") if not r[j]["passed"]]
    measured = sum("missing" not in r for r in results)
    print(f"SEAMS {'NONE' if not measured else 'FAIL' if joins else 'PASS'}: {measured} windows measured, {len(joins)} joins over {GATE}, {len(results) - measured} windows without masters")
    return 2 if not measured else 1 if joins else 0


if __name__ == "__main__":
    raise SystemExit(main())
