"""ARC-UI-4263: where the kit draws a button's symbol against the symbol of the original art (TRD SWI-VER-10). Used by `centring_check.py --symbols`; needs numpy, scipy and Pillow (the private venv of `schematic.py`).

A symbol layer (`glyph.<name>`, `glyph.<name>_lit`) of `button_kit`, `round_kit` and `disc_kit` is made by rule from the original's own cells, in their colours, so the two can be laid over each other. The offset of a drawn symbol is the
sum of three figures in original units, kit minus original:

* place: the middle of the rectangle the game draws the layer in minus the middle of the original art's (the capture, as for a face; the symbol's own place in the layer counts when the two sizes differ);
* paint: where the symbol lies in its full size layer (`x1`) against the layer the kit's rule makes anew from the original's frames (`rule_layer`), pixel by pixel (`layer_shift`). That the rule itself puts the symbol where the original
  has it is read on the original's cells (`symbol_shift`): the layer is laid over the frame's own empty plate (the template the kit tool cuts the symbol with), each cell takes the mean of the texture area it covers, and the shift with the least
  mean absolute difference over the symbol's cells (and two round them) is the answer. The rule's smooth outline round the flat cells alone moves that reading by up to 0.04 unit, so it only has to be within the limit and is no part of the sum;
* step: `layer_shift` between the full size layer as the bake reduces it (`bake.resample`) and the layer of the baked step the capture was drawn with, so a step baked off its place is seen.

`BOUND_UNITS` is what the unit tests pin on synthetic symbols with a known shift, each axis (both readings). A fit whose mean difference is above `ERROR_LIMIT` is no measurement (another symbol, a redrawn one) and gives an error, never a number.
"""
from __future__ import annotations

import math
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

import numpy as np
from scipy import ndimage as ndi

from tools.steamwoven_ui.kit import bake
from tools.steamwoven_ui.controls import button_kit, disc_kit, round_kit
from tools.steamwoven_ui.checks import centring_check, tab_render_check
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.sheet import sheet_tab_signs
from tools.steamwoven_ui.strips import strip_details

FULL_STEP = "x1"
BOUND_UNITS = 0.01
SIGN_LIMIT = 0.45                                     # units, ARC-UI-5889: the four signs of the bottom strip are drawn outlines under their own light, so their reading on the original's cells is looser (0.23 to 0.39 as built)
FINE = 4                 # `finer`
ERROR_LIMIT = 6.0        # mean absolute difference, 0 to 255: the rule's symbols read 1.7 to 3.4 against their frames
REACH = 0.6              # units: how far a shift is looked for; a minimum on the border is an error
SEEN_ALPHA = 8           # a layer with no pixel above this is an empty layer: the symbol is in the plate
# The three sheet tabs stand on the socket of the ring, not on the art's rectangle, and their symbol keeps its place against the dome (TRD "Sheet tab rings", ARC-UI-4488): the drawn symbol is to stand there, not on the original's.
TAB_STAND = (tab_render_check.SOCKET_SHIFT[0] + tab_render_check.GLYPH_SHIFT[0], tab_render_check.SOCKET_SHIFT[1] + tab_render_check.GLYPH_SHIFT[1])
NOT_DRAWN = "(layer)"
# The covers of the doll's empty slots (ARC-UI-5480, `SteamwovenKitTable.SlotCovers`): whole redrawn silhouettes over the background, no symbol over a face.
SLOT_COVERS = frozenset(f"glyph.cvr_{name}" for name in ("helmet", "boot", "gauntlet", "armor", "medalion", "ring1", "ring2", "shield", "weapon"))
# The world map's markers (ARC-UI-3338, `SteamwovenKitTable.MapMarkers`): whole redrawn pictures that move with the map; their places are asked by the kit smoke.
MAP_MARKERS = frozenset(f"glyph.mm_{name}" for name in ("chest", "note", "ques", "skull", "loc", "wayp", "locnew", "cross"))


class SymbolError(ValueError):
    pass


@dataclass(frozen=True)
class Symbol:
    """A symbol layer and the original it is measured against."""
    glyph: str
    arts: tuple[int, ...]       # the arts whose rectangle the button takes without the kit
    folder: str                 # the original's frame 0 in the census
    kind: str                   # `square`, `round` or a disc family's key: which empty plate and which cells
    wired: bool = True          # False: the viewer draws the button from the original although the kit holds the part (the disc buttons), so only the layer is measured
    stand: tuple[float, float] = (0.0, 0.0)     # units: where the symbol is to stand off the original's by the owner's decision (the sheet tabs)


def symbols() -> dict[str, Symbol]:
    """Every symbol layer made by rule from the original's cells, from the tables of the tools that make them."""
    out = []
    for b in button_kit.BUTTONS:
        out += [Symbol(f"glyph.{b.name}", (b.art,), b.folder, "square"), Symbol(f"glyph.{b.name}_lit", (b.on_art,), b.on_folder, "square")]
    out += [Symbol(f"glyph.{b.name}", (b.art,), b.folder, "round", stand=TAB_STAND if b in round_kit.SKILL_BUTTONS else (0.0, 0.0)) for b in round_kit.ALL_ROUND]
    for family in disc_kit.FAMILIES:
        out += [Symbol(f"glyph.{d.name}", (d.art, *([int(d.twin.split("-")[0])] if d.twin else [])), d.folder, family.key, False) for d in family.members]
    return {s.glyph: s for s in out}


def array(image: pngio.Image) -> np.ndarray:
    return np.frombuffer(bytes(image.data), np.uint8).reshape(image.h, image.w, 4).astype(np.float64)


@lru_cache(maxsize=None)
def original(frames: Path, symbol: Symbol) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """(the original frame, its empty plate, the cells a symbol may take) of a symbol, RGBA cells."""
    if symbol.kind == "square":
        frame, plate = button_kit.read_frame(frames, symbol.folder, 0), button_kit.plate_template([button_kit.read_frame(frames, b.folder, 0) for b in button_kit.BUTTONS])
        n, rim = button_kit.UNITS, button_kit.RIM
        own = np.zeros((n, n), dtype=bool)
        own[rim:n - rim, rim:n - rim] = True
    elif symbol.kind == "round":
        n = round_kit.ROUND_UNITS
        frame, plate = round_kit.read_frame(frames, symbol.folder, 0, n), round_kit.round_template([round_kit.read_frame(frames, b.folder, 0, n) for b in round_kit.ROUND_BUTTONS])
        ys, xs = np.mgrid[0:n, 0:n]
        own = np.hypot(xs - n // 2, ys - n // 2) <= round_kit.OWN_RADIUS
    else:
        family = disc_kit.family(symbol.kind)
        frame, plate = disc_kit.read_frame(frames, family, symbol.folder, 0), disc_kit.vote_template(family, disc_kit.plate_frames(frames, family))
        ys, xs = np.mgrid[0:frame.h, 0:frame.w]
        own = np.hypot(xs + 0.5 - family.centre[0], ys + 0.5 - family.centre[1]) <= family.radius
    cells = array(frame)
    return cells, array(plate), own & (cells[..., 3] > 0)


def finer(layer: np.ndarray) -> np.ndarray:
    """The layer on a grid `FINE` times as fine, by a cubic spline: a texel is 0.28 unit wide, and taken as flat it moves the answer by up to 0.024 unit with the place of the symbol's edges on the texels; so read, by 0.007."""
    places = [(np.arange(side * FINE) + 0.5) / FINE - 0.5 for side in layer.shape[:2]]
    grid = np.meshgrid(*places, indexing="ij")
    return np.dstack([ndi.map_coordinates(layer[..., k], grid, order=3, mode="nearest") for k in range(layer.shape[2])])


def summed(layer: np.ndarray) -> np.ndarray:
    """The running sums of a layer over its rows and columns, what `cell_means` reads."""
    total = np.zeros((layer.shape[0] + 1, layer.shape[1] + 1, layer.shape[2]))
    total[1:, 1:] = layer.cumsum(0).cumsum(1)
    return total


@lru_cache(maxsize=None)
def rule_layer(frames: Path, symbol: Symbol) -> np.ndarray:
    """The layer the kit's rule makes of the original's frames, at the master size."""
    name = symbol.glyph.removeprefix("glyph.")
    if symbol.kind == "square":
        template = button_kit.plate_template([button_kit.read_frame(frames, b.folder, 0) for b in button_kit.BUTTONS])
        return array(button_kit.render_part(button_kit.read_frame(frames, symbol.folder, 0), template, name.endswith("_lit"), False, "crisp", halo=True))     # a lit symbol has its glow (`button_kit.button_layers`)
    if name in strip_details.SIGNS:                   # ARC-UI-5889: the bottom strip's four signs are drawn outlines, at a place of their own on the dome (`strip_details.SIGN_SHIFT`)
        return strip_details.sign_layer(frames.parents[1], name, 0) * (1, 1, 1, 255)
    if name in sheet_tab_signs.TABS:                  # ARC-UI-5961: the sheet tabs' signs, made the same way
        return sheet_tab_signs.sign(frames.parents[1], name, 0) * (1, 1, 1, 255)
    if symbol.kind == "round":
        return array(round_kit.round_parts(frames, None, {name})[symbol.glyph])
    return array(disc_kit.family_parts(frames, disc_kit.family(symbol.kind), None, {name})[symbol.glyph])


def cell_means(total: np.ndarray, columns: np.ndarray, rows: np.ndarray, size: tuple[int, int], shift: tuple[float, float]) -> np.ndarray:
    """The exact mean over each cell (the given run of columns and of rows) of the layer of `total` (`summed`) drawn over `size` (columns, rows) cells and moved by `shift` cells; what falls outside the layer is transparent."""
    h, w = total.shape[0] - 1, total.shape[1] - 1

    def along(table: np.ndarray, cells: np.ndarray, moved: float, texels: float) -> np.ndarray:
        places = np.clip((np.append(cells, cells[-1] + 1) - moved) * texels, 0, len(table) - 1)
        low = np.minimum(places.astype(int), len(table) - 2)
        part = (places - low)[:, None, None]
        return np.diff(table[low] * (1 - part) + table[low + 1] * part, axis=0)

    down = along(total, rows, shift[1], h / size[1])
    return along(down.transpose(1, 0, 2), columns, shift[0], w / size[0]).transpose(1, 0, 2) * (size[0] * size[1] / (w * h))


def laid_shift(layer: np.ndarray, under: np.ndarray, seen: np.ndarray, own: np.ndarray, unit: float = 1.0, squares: bool = False) -> tuple[float, float, float]:
    """(x, y, mean difference): the shift in original units (`unit` cells of `seen` each), within `REACH`, at which `layer` (straight RGBA) over `under` gives `seen` best. With `squares` the least mean square decides and not the least mean
    absolute difference: right for two copies of one picture (the absolute one is drawn to the shifts at which the grids agree, a quarter of a shift of 0.06), wrong for a picture against flat cells, whose edges are outliers."""
    total = summed(finer(tab_render_check.premultiplied(layer)))
    size = (seen.shape[1], seen.shape[0])
    covered = cell_means(total, np.arange(size[0]), np.arange(size[1]), size, (0.0, 0.0))[..., 3] > SEEN_ALPHA
    if covered.sum() < 9:
        raise SymbolError("the symbol covers fewer than 9 cells")
    mask = ndi.binary_dilation(covered, iterations=2) & own
    if mask.sum() < 9:
        raise SymbolError("the symbol covers fewer than 9 of the cells it may take")
    rows, columns = (np.arange(np.nonzero(mask.any(axis))[0][0], np.nonzero(mask.any(axis))[0][-1] + 1) for axis in (1, 0))
    part = np.ix_(rows, columns)
    mask, under, seen = mask[part], under[part][..., :3], seen[part][..., :3]
    weight = mask[..., None] / (3.0 * mask.sum())

    def off(x: float, y: float) -> np.ndarray:
        drawn = cell_means(total, columns, rows, size, (x * unit, y * unit))
        return np.abs(drawn[..., :3] + under * (1 - drawn[..., 3:] / 255.0) - seen)

    def cost(x: float, y: float) -> float:
        rest = off(x, y)
        return float(((rest * rest if squares else rest) * weight).sum())

    steps = round(REACH / 0.1)
    best = min((cost(x * 0.1, y * 0.1), x * 0.1, y * 0.1) for x in range(-steps, steps + 1) for y in range(-steps, steps + 1))
    if max(abs(best[1]), abs(best[2])) >= steps * 0.1 - 1e-9:
        raise SymbolError(f"no place of the symbol within {REACH:g} units fits")
    for step in (0.02, 0.004):
        _, x0, y0 = best
        best = min([best, *((cost(x0 + i * step, y0 + j * step), x0 + i * step, y0 + j * step) for i in range(-5, 6) for j in range(-5, 6))])
    return best[1], best[2], float((off(best[1], best[2]) * weight).sum())


def symbol_shift(layer: np.ndarray, plate: np.ndarray, frame: np.ndarray, own: np.ndarray) -> tuple[float, float]:
    """Where the symbol of the full size `layer` lies against the original `frame`'s, kit minus original, in units."""
    x, y, error = laid_shift(layer, plate, frame, own)
    if error > ERROR_LIMIT:
        raise SymbolError(f"the layer does not look like the original's symbol (mean difference {error:.1f}, limit {ERROR_LIMIT:g})")
    return -x, -y


def layer_shift(one: np.ndarray, other: np.ndarray, units: int) -> tuple[float, float]:
    """Where the symbol of the layer `other` lies against that of `one`, other minus one, in units (`units` across): the same symbol on the same grid."""
    if one.shape != other.shape:
        raise SymbolError(f"the two layers are not of one size ({one.shape[1]}x{one.shape[0]}, {other.shape[1]}x{other.shape[0]})")
    if np.array_equal(one, other):
        return 0.0, 0.0
    ground = np.full(other.shape, 60.0)
    solid = tab_render_check.over(np.dstack([ground[..., :3], np.full(other.shape[:2], 255.0)]), other)
    x, y, error = laid_shift(one, ground, solid, np.ones(other.shape[:2], dtype=bool), other.shape[1] / units, squares=True)
    if error > ERROR_LIMIT:
        raise SymbolError(f"the two layers do not hold the same symbol (mean difference {error:.1f}, limit {ERROR_LIMIT:g})")
    return x, y


def reduced(full: Path, step: str) -> np.ndarray:
    """The full size layer as the bake makes it at `step`."""
    return array(bake.resample(pngio.read(full), step))


def middle(layer: np.ndarray) -> tuple[float, float] | None:
    """The alpha's centre as shares of the layer, None for an empty layer."""
    alpha = layer[..., 3]
    if alpha.max() <= SEEN_ALPHA:
        return None
    y, x = ndi.center_of_mass(alpha)
    return (x + 0.5) / alpha.shape[1], (y + 0.5) / alpha.shape[0]


def paint(kit_root: Path, step: str, symbol: Symbol, frames: Path) -> tuple[tuple[float, float], tuple[float, float], tuple[int, int]]:
    """((x, y) of paint + step in units, the symbol's middle as shares of the layer, the art's size in units)."""
    layers = {}
    for name in (FULL_STEP, step):
        path = kit_root / name / f"{symbol.glyph}.png"
        if not path.is_file():
            raise SymbolError(f"{path.name} is not in {name}")
        layers[name] = tab_render_check.read(path)
    full, at_step = layers[FULL_STEP], layers[step]
    centre = middle(at_step)
    if centre is None or middle(full) is None:
        raise SymbolError("the layer is empty")
    frame, plate, own = original(frames, symbol)
    units = frame.shape[1], frame.shape[0]
    rule = rule_layer(frames, symbol)
    zero = symbol_shift(rule, plate, frame, own)
    if math.hypot(*zero) > (SIGN_LIMIT if symbol.glyph.removeprefix("glyph.") in (*strip_details.SIGNS, *sheet_tab_signs.TABS) else centring_check.LIMIT):
        raise SymbolError(f"the kit's rule itself puts the symbol ({zero[0]:+.3f}, {zero[1]:+.3f}) units off the original's")
    painted, baked = layer_shift(rule, full, units[0]), layer_shift(reduced(kit_root / FULL_STEP / f"{symbol.glyph}.png", step), at_step, units[0])
    return (painted[0] + baked[0], painted[1] + baked[1]), centre, units


def rows(captures: list[dict], kit_root: Path, frames: Path, table: dict[str, Symbol] | None = None) -> list[centring_check.Row]:
    """The worst instance of every (window, symbol, size) of the captures; a symbol no capture draws is measured by its layer alone, at each step of the captures (window `(layer)`)."""
    table = symbols() if table is None else table
    painted: dict[tuple[str, str], tuple | str] = {}

    def paint_of(step: str, symbol: Symbol) -> tuple | str:
        if (step, symbol.glyph) not in painted:
            try:
                painted[step, symbol.glyph] = paint(kit_root, step, symbol, frames)
            except (SymbolError, OSError, ValueError, button_kit.ButtonError, round_kit.RoundError, disc_kit.DiscError) as error:
                painted[step, symbol.glyph] = str(error)
        return painted[step, symbol.glyph]

    empty: dict[tuple[str, str], bool] = {}

    def is_empty(step: str, glyph: str) -> bool:
        if (step, glyph) not in empty:
            path = kit_root / step / f"{glyph}.png"
            empty[step, glyph] = path.is_file() and middle(tab_render_check.read(path)) is None
        return empty[step, glyph]

    worst: dict[tuple[str, str, str], centring_check.Row] = {}
    count: dict[tuple[str, str, str], int] = {}

    def keep(row: centring_check.Row) -> None:
        key = row.window, row.part, row.size
        count[key] = count.get(key, 0) + 1
        if key not in worst or row.distance > worst[key].distance:
            worst[key] = row

    seen: set[str] = set()
    for capture in captures:
        window, step, size = capture["window"], capture["step"], f"{capture['size'][0]}x{capture['size'][1]}"
        used = set()
        for element in capture["kit"]:
            glyph = element["label"]
            if not glyph.startswith("glyph.") or glyph in SLOT_COVERS or glyph in MAP_MARKERS:
                continue
            symbol = table.get(glyph)
            if symbol is None:
                if not is_empty(step, glyph):      # an empty layer: the symbol is in the plate (a by-hand check, TRD SWI-VER-10)
                    keep(centring_check.Row(window, glyph, "symbol", size, None, None, "a symbol layer the measure does not know: name it in `symbols`"))
                continue
            seen.add(glyph)
            kit = centring_check._rect(element)
            place = next((r for art in symbol.arts if (r := centring_check.reference(art, kit, capture["art"])) is not None), None)
            if place is None:
                keep(centring_check.Row(window, glyph, "symbol", size, None, None, f"no reference: art {'/'.join(map(str, symbol.arts))} is not drawn at its place without the kit"))
                continue
            used.add(place)
            found = paint_of(step, symbol)
            if isinstance(found, str):
                keep(centring_check.Row(window, glyph, "symbol", size, None, None, found))
                continue
            (x, y), (cx, cy), units = found
            ppu = place.w / units[0], place.h / units[1]
            stood = ((kit.x + cx * kit.w - place.x - cx * place.w) / ppu[0] - symbol.stand[0], (kit.y + cy * kit.h - place.y - cy * place.h) / ppu[1] - symbol.stand[1])
            keep(centring_check.Row(window, glyph, "symbol", size, (stood[0] + x, stood[1] + y), stood))
        drawn = {element["label"] for element in capture["kit"]}
        for glyph in centring_check.expected_parts(window):
            if glyph in table and glyph not in drawn:
                keep(centring_check.Row(window, glyph, "missing", size, None, None, "the window is captured for it, but the kit does not draw it there"))
        wanted = {f"art {art}": symbol for symbol in table.values() if symbol.wired for art in symbol.arts}
        for element in capture["art"]:
            symbol = wanted.get(element["label"].split(" #")[0])
            if symbol is not None and centring_check._rect(element) not in used:
                used.add(centring_check._rect(element))
                keep(centring_check.Row(window, symbol.glyph, "missing", size, None, None, f"{element['label']} is drawn with no kit but no {symbol.glyph} stands over it"))
    for step in sorted({capture["step"] for capture in captures}):
        for glyph in sorted(set(table) - seen):
            found = paint_of(step, table[glyph])
            keep(centring_check.Row(NOT_DRAWN, glyph, "symbol", step, None, None, found) if isinstance(found, str) else centring_check.Row(NOT_DRAWN, glyph, "symbol", step, found[0], (0.0, 0.0)))
    return [centring_check.Row(r.window, r.part, r.state, r.size, r.offset, r.placement, r.note, count[key]) for key, r in sorted(worst.items())]


def table_text(found: list[centring_check.Row]) -> str:
    def pair(value: tuple[float, float] | None) -> str:
        return "-" if value is None else f"{value[0]:+.3f}, {value[1]:+.3f}"

    lines = ["", f"# Symbols over button faces (limit {centring_check.LIMIT} original units, measured to {BOUND_UNITS} an axis)", "",
             f"{len(found)} rows (window, symbol, size), {sum(not r.passed for r in found)} fail. Window `{NOT_DRAWN}`: no capture draws the symbol, its layer alone is measured (the size is the step).", "",
             "| window | symbol | size | n | offset x, y | placement x, y | result |", "|---|---|---|---|---|---|---|"]
    lines += [f"| {r.window} | {r.part} | {r.size} | {r.count} | {pair(r.offset)} | {pair(r.placement)} | {'pass' if r.passed else 'FAIL'}{' - ' + r.note if r.note else ''} |" for r in found]
    return "\n".join(lines) + "\n"
