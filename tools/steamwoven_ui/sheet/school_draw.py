#!/usr/bin/env python3
"""ARC-UI-4224: the 16 college tabs and 12 skill-school buttons drawn from the ORIGINAL's own frames (owner decision 2026-12-26, "C"; it replaces the old HD pack's frames of ARC-UI-3204).

    python3 -B tools/steamwoven_ui/sheet/school_draw.py build --out DIR [--only NAME,...] [--local-root DIR]      (plate.<name>, _hover, _pressed; records/)
    python3 -B tools/steamwoven_ui/sheet/school_draw.py check [--masters DIR] [--only NAME,...] [--local-root DIR]   (the masters, by default the kit's, are what this tool draws)

No pack frame and no generated picture is used. Per button and state, from the census frame of that state:

* the glass is a smooth field through the original's cells that are free of the symbol and the highlight; the highlight is one small ellipse at the original's place (light from the upper left) in the original's brightest colour;
* the symbol is drawn by hand over the original's pixels (`school_symbols`) and takes the original's colour;
* the ring is a true circle on the button's own circle (`school_kit.circle_of`) with one cross-section all round; its colour and lightness follow the original's by direction, the wear is the kit's common brass (`brass`) with a few nicks;
* the dark line where the ring meets the glass is as deep as the original's by direction; the four skill groups, whose original line is even, get one depth all round;
* the alpha is `school_kit`'s analytic cut, so the socket and the run-time shadow fit as before.

`school_align.py measure --masters DIR --limit 0.05` checks that the rings are centred. The empty `glyph.<name>` layers stay `school_kit`'s. `build` never writes into the shared kit: masters are installed after the owner's OK.
Private venv of `schematic.py` (numpy, scipy, Pillow). Exit 0 = done, 1 = a master differs, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.interpolate import RBFInterpolator
from scipy.ndimage import gaussian_filter, gaussian_filter1d, map_coordinates

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.sheet import school_kit  # noqa: E402
from tools.steamwoven_ui.sheet.school_symbols import FINE, SYMBOLS, Pen  # noqa: E402

TOOL_VERSION = 1
LUMA = np.array([0.299, 0.587, 0.114])
SUFFIX = {"idle": "", "hover": "_hover", "pressed": "_pressed"}
SKILL_GROUPS = ("combat_but", "thieving_but", "social_but", "technological_but")   # their original ring is one pixel wide, the others' nearly two
DARKEST = 70.0                                                     # the ring is never darker than this: under it the brass is lost against the glass
DARKEST_OF = {"s_nature": 88, "electrical_but": 114, "s_temporal": 90, "s_forc": 86}    # rings with a side as dark as their own glass
FIRM_LIP = ("electrical_but", "s_temporal", "gunsmithy_but", "s_nature", "s_forc", "s_morph")   # lit glass as bright as the ring: a firmer line between them
HUE = np.array([1.24, 0.96, 0.50]) / (np.array([1.24, 0.96, 0.50]) @ LUMA)      # the kit's brass at luma 1
BANDS = ((0.15, 6), (-0.75, 6), (-1.6, 5), (-2.5, 4), (-3.6, 0))    # units from the ring's radius, harmonics of the colour by direction in the band that starts there
WORKERS = 4                                                        # the Mac is shared: never one process per core


def _luma(values: np.ndarray) -> np.ndarray:
    return np.maximum(values @ LUMA, 1)[..., None]


def _cells(fine: np.ndarray) -> np.ndarray:
    """The mean of every original pixel of a picture with `FINE` samples a unit."""
    h, w = fine.shape[0] // FINE, fine.shape[1] // FINE
    return fine.reshape((h, FINE, w, FINE) + fine.shape[2:]).mean((1, 3))


def _step(a: float, b: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def _round(values: np.ndarray, r: float, circle: school_kit.Circle) -> np.ndarray:
    """A picture of original pixels read on a circle of the radius `r`, one value a degree."""
    a = np.arange(360) * np.pi / 180
    return map_coordinates(values, [circle.cy + r * np.sin(a) - 0.5, circle.cx + r * np.cos(a) - 0.5], order=1, mode="nearest")


def _by_direction(values: np.ndarray, turn: np.ndarray) -> np.ndarray:
    return np.interp(turn % (2 * np.pi), np.arange(361) * np.pi / 180, np.r_[values, values[:1]])[..., None]


def _ring_light(frame: np.ndarray, circle: school_kit.Circle, turn: np.ndarray) -> np.ndarray:
    """The ring's brightest original pixel by direction, slightly smoothed."""
    best = np.max([_round(frame @ LUMA, r, circle) for r in np.arange(circle.radius - 1.5, circle.radius - 0.2, 0.2)], 0)
    return _by_direction(gaussian_filter1d(best, 6, mode="wrap"), turn)


def _marks(turn: np.ndarray, r: np.ndarray, radius: float, seed: int) -> np.ndarray:
    """Small wear across the ring: soft patches and a few nicks, uneven in place, length, slant and depth."""
    rng = np.random.default_rng(seed)
    patches = gaussian_filter(rng.standard_normal((24, 1440)), (1.6, 7), mode="wrap")
    patches = 0.45 * patches / patches.std()
    degrees = (turn % (2 * np.pi)) * 180 / np.pi
    out = map_coordinates(patches, [(r - (radius - 2)) * 8, degrees * 4], order=1, mode="wrap")
    for _ in range(26):
        at, width, depth, middle, half, slant = rng.uniform(0, 360), rng.uniform(0.5, 1.5), rng.uniform(0.8, 2.6), rng.uniform(-1.4, 0.1), rng.uniform(0.25, 0.8), rng.uniform(-3, 3)
        across = r - radius - middle
        along = (degrees - at - slant * across + 180) % 360 - 180
        fade = np.exp(-(across / half) ** 4)
        out = out - depth * np.exp(-(along / width) ** 2) * fade + 0.45 * depth * np.exp(-((along - 1.9 * width) / width) ** 2) * fade
    return out


def _ring_colours(frame: np.ndarray, opaque: np.ndarray, circle: school_kit.Circle, r: np.ndarray, turn: np.ndarray, cell_r: np.ndarray) -> list[np.ndarray]:
    """The original's colour by direction (low harmonics) in the bands of the ring from the outside in: gold, its inner half, the groove."""
    radius = circle.radius
    waves = [np.ones_like(turn)] + [f(k * turn) for k in range(1, 7) for f in (np.cos, np.sin)]
    columns, damp = [], []
    for (high, order), (low, _) in zip(BANDS[:-1], BANDS[1:]):
        inside = ((r <= radius + high) & (r > radius + low)).astype(float)
        columns += [_cells(inside * wave) for wave in waves[:2 * order + 1]]
        damp += [0.01] + [0.05 * k for k in range(1, order + 1) for _ in (0, 1)]
    used = (cell_r < radius + 0.15) & (cell_r > radius - 3.4) & (_cells((r < radius + 0.15).astype(float)) > 0.6) & opaque
    a = np.stack([column[used] for column in columns], 1)
    found = np.linalg.solve(a.T @ a + np.diag(damp), a.T @ frame[used])
    bands, first = [], 0
    for _, order in BANDS[:3]:
        bands.append(np.clip(np.stack(waves[:2 * order + 1], -1) @ found[first:first + 2 * order + 1], 1, 255))
        first += 2 * order + 1
    return bands


def _brass(name: str, frame: np.ndarray, circle: school_kit.Circle, turn: np.ndarray, bands: list[np.ndarray]) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Gold, inner half and groove with one cross-section all round: the light runs along the ring, its edges stay where they are in every direction."""
    college, thin = name.startswith("s_"), name in SKILL_GROUPS
    gold, half, groove = bands
    swap = np.clip((_luma(half) - _luma(gold)) / 25 + 0.5, 0, 1)
    gold = gold * (1 - swap) + half * swap
    light = _ring_light(frame, circle, turn)
    mean = float(light.mean())
    light = np.clip(mean * (light / mean) ** 1.65, DARKEST_OF.get(name, DARKEST), 250)
    greenish = gold[..., 1].mean() > gold[..., 0].mean()      # the pressed mask's ring is green in the original: no common brass there
    share = 0.5 * (1 - (_step(85, 140, light) if college else 0.3 * _step(85, 140, light))) * (not greenish)
    gold = light * ((1 - share) * gold / _luma(gold) + share * HUE)
    usual = np.median(groove, (0, 1))
    usual = usual / (usual @ LUMA)
    warm = np.clip((groove[..., :1] - groove[..., 1:2]) / 12 + 0.5, 0, 1)     # brass read into the groove: back to the groove's usual colour
    groove = groove * (1 - 0.8 * warm) + _luma(groove) * usual * 0.8 * warm
    most, less = (0.45, 0.13) if name == "s_nature" else (0.8, 0.42)
    groove = groove * np.minimum(1, (most - less * warm) * _luma(gold) / _luma(groove))
    return gold, gold * (0.62 if thin else 0.80), groove


def _glass(name: str, frame: np.ndarray, circle: school_kit.Circle, symbol: np.ndarray, away: np.ndarray, cell_r: np.ndarray, symbol_colour: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The dome without symbol and highlight: a smooth field through the original's free cells."""
    college, thin = name.startswith("s_"), name in SKILL_GROUPS
    rows, columns = np.mgrid[0:circle.height, 0:circle.width] + 0.5
    free = (cell_r < circle.radius - (3.0 if thin else 2.4)) & (symbol < 0.3) & (away > 2.0)
    if name == "s_divination":        # the faint stroke at the loop's left
        free &= ~((abs(columns - 7) < 1.6) & (abs(rows - 14.3) < 0.8))
    cover = symbol[free]
    value = (frame[free] - cover[:, None] * symbol_colour) / (1 - cover[:, None])
    place = np.c_[columns[free], rows[free]]
    off = (value - RBFInterpolator(place, value, smoothing=60, kernel="thin_plate_spline")(place)) @ LUMA
    keep = (off > -9) | (cover < 0.01) & (off > -22)          # cells the symbol darkens although its mask says free
    place, value = place[keep], np.clip(value[keep], 0, 255)
    field = RBFInterpolator(place, value, smoothing=4 if college else 30 if name == "smithy_but" else 7, kernel="thin_plate_spline")
    grid = np.mgrid[0:circle.height * 2 + 1, 0:circle.width * 2 + 1] / 2
    dx, dy = grid[1].ravel() - circle.cx, grid[0].ravel() - circle.cy
    held = np.minimum(1, (circle.radius - 2.9) / np.maximum(np.hypot(dx, dy), 0.1))     # under the ring the glass keeps the colour of its edge
    coarse = field(np.c_[circle.cx + dx * held, circle.cy + dy * held]).reshape(grid.shape[1:] + (3,))
    dome = np.stack([map_coordinates(coarse[..., i], [y * 2, x * 2], order=3, mode="nearest") for i in range(3)], -1)
    least = np.percentile(value, 1, axis=0)
    return np.clip(dome, np.minimum(least, least.mean() + 4), 255)


def _groove(name: str, state: str, picture: np.ndarray, frame: np.ndarray, circle: school_kit.Circle, turn: np.ndarray, r: np.ndarray, start: float, end: float, glass: np.ndarray) -> np.ndarray:
    """The dark line inside the ring only as deep as in the original."""
    radii = np.arange(circle.radius - 3.0, circle.radius - 1.2, 0.15)

    def darkest(cells: np.ndarray) -> np.ndarray:
        return gaussian_filter1d(np.min([_round(cells @ LUMA, q, circle) for q in radii], 0), 7, mode="wrap")

    want = darkest(frame)
    if name in SKILL_GROUPS:          # one even line all round, as deep as the original's is on the whole
        beside = np.mean([_round(frame @ LUMA, circle.radius - q, circle) for q in (3.9, 3.4)], 0)
        depth = float(np.clip(0.6 * np.median(want / np.maximum(beside, 1)), 0.3, 1))
        inside = (1 - _step(start + 0.02, end, r))[..., None]
        return picture * (1 - inside) + glass * (1 - (1 - depth) * _step(start - 0.85, start - 0.3, r))[..., None] * inside
    lip, wider = (0.95, 0.12) if state != "idle" and name in FIRM_LIP else (0.85, 0)
    inside = 1 - _step(start + 0.02, end, r)
    darken = (_step(start - 1.5, start - 0.35, r) * inside)[..., None]
    lift = (_step(circle.radius - 3.2, circle.radius - 3.0, r) * (1 - lip * _step(start - 0.42 - wider, start - 0.16 - wider, r)) * inside)[..., None]
    beside = np.mean([_round(_cells(glass) @ LUMA, q, circle) for q in radii[:5]], 0)
    for _ in range(3):
        have = darkest(_cells(picture))
        up = np.clip((want - have) / np.maximum(beside - have, 8), 0, 0.8)
        down = np.clip(want / np.maximum(have, 1), 0.6, 1)
        picture = picture + (glass - picture) * _by_direction(up, turn) * lift
        picture = picture * (1 - (1 - _by_direction(down, turn)) * darken)
    return picture


def draw(name: str, state: str, original: np.ndarray, circle: school_kit.Circle, master: tuple[int, int]) -> Image.Image:
    """The master of one state from the original's frame (rows x columns x RGBA, 0..255)."""
    sign, order = SYMBOLS[name], list(SYMBOLS).index(name)
    college, radius = name.startswith("s_"), circle.radius
    opaque, frame = original[..., 3] > 0, original[..., :3].astype(float)
    rows, columns = np.mgrid[0:circle.height * FINE, 0:circle.width * FINE]
    x, y = (columns + 0.5) / FINE, (rows + 0.5) / FINE
    r, turn = np.hypot(x - circle.cx, y - circle.cy), np.arctan2(y - circle.cy, x - circle.cx)
    pen = Pen(circle.width, circle.height)
    sign.draw(pen)
    mask = pen.mask()
    symbol, cell_r = _cells(mask), _cells(r)
    cell_y, cell_x = np.mgrid[0:circle.height, 0:circle.width] + 0.5

    gold, half, groove = _brass(name, frame, circle, turn, _ring_colours(frame, opaque, circle, r, turn, cell_r))

    # the highlight's ellipse on the slope of 45 degrees: `away` is 1 on its edge
    a = -0.25 * np.pi
    u = (x - sign.light[0]) * np.cos(a) + (y - sign.light[1]) * np.sin(a)
    v = -(x - sign.light[0]) * np.sin(a) + (y - sign.light[1]) * np.cos(a)
    away = np.sqrt((u / sign.light_axes[0]) ** 2 + (v / sign.light_axes[1]) ** 2)
    cell_away = _cells(away)

    full = symbol > 0.85
    if full.sum() < 8:                # a thin sign has few full cells: its ten fullest
        full = symbol >= np.sort(symbol.ravel())[-10]
    dark = np.percentile(frame[full], 30, axis=0)
    dome = _glass(name, frame, circle, symbol, cell_away, cell_r, dark, x, y)
    plane = np.c_[np.ones(full.sum()), cell_x[full] - circle.cx, cell_y[full] - circle.cy]     # the symbol's colour: a gentle plane through its full cells
    slope = np.linalg.solve(plane.T @ plane + np.diag([0.01, 900, 900]), plane.T @ np.minimum(frame[full], dark + 14))
    ink = np.clip(slope[0] + (x - circle.cx)[..., None] * slope[1] + (y - circle.cy)[..., None] * slope[2], 0, 255)
    if not college:
        ink = np.minimum(ink, dome * 0.5 + 3)

    lit = (cell_away < 0.9) & (symbol < 0.3)
    peak = frame[lit].max(0) if lit.any() else np.array([255.0, 255.0, 255.0])
    glow = np.exp(-(np.maximum(away - 0.8, 0) / 0.75) ** 2)
    near = (cell_away > 1.1) & (cell_away < 2.0) & (symbol < 0.2)
    halo = np.clip(np.median((frame - _cells(dome))[near], 0) / max(np.median(_cells(glow)[near]), 0.1), 0, 80) if near.any() else np.zeros(3)
    if name == "s_divination" and state != "idle":
        halo = halo * 0.35
    out = dome + glow[..., None] * halo
    out = out * (1 - mask[..., None]) + (ink + glow[..., None] * halo * 0.35) * mask[..., None]
    spot = ((1 - _step(0.55, 1.3, away)) * (1 - 0.75 * mask))[..., None]
    out = out * (1 - spot) + peak * spot
    glass = out.copy()

    # the ring over the glass, its radii mapped so that the whole ring stays inside the cut
    ring_r = np.where(r > radius - 3.0, radius - 3.0 + (r - (radius - 3.0)) * (3.0 / (circle.cut - 0.3 - radius + 3.0)), r)
    start, end = (radius - 1.34, radius - 1.12) if name in SKILL_GROUPS else (radius - 1.54, radius - 1.34)     # the gold's inner edge
    outer = _step(radius - 1.15 - 0.15, radius - 0.3 + 0.05, ring_r)[..., None]
    metal = _step(start, end, ring_r)[..., None]
    ring = (gold * outer + half * (1 - outer)) * metal + groove * (1 - metal)
    laid = _step(radius - 3.1, radius - 2.2, ring_r)[..., None]
    out = out * (1 - laid) + ring * laid
    out = out * (1 - 0.62 * np.exp(-((ring_r - (start - 0.08)) / 0.17) ** 2)[..., None] * (ring_r < end)[..., None] * (1 - metal))
    least = np.percentile(frame[(cell_r < radius - 1.6) & (cell_r > radius - 3)], 4, axis=0)
    out = np.maximum(out, np.minimum(least, least.mean() + 3) * laid * (1 - metal))
    out = _groove(name, state, out, frame, circle, turn, ring_r, start, end, glass)
    section = np.interp(ring_r, [start, (start + end) / 2, radius - 0.62, radius - 0.45, radius + 0.1, radius + 0.4], [0.92, 0.92, 1.18, 1.18, 0.80, 0.70])
    out = out * (1 + (section - 1)[..., None] * metal)
    out = np.clip(out * (1 + 0.11 * np.clip(_marks(turn, ring_r, radius, order), -2.6, 1.5)[..., None] * metal), 0, 255)
    band = (cell_r > end + 0.35) & (cell_r < radius - 0.1)
    for _ in range(3):                # the ring's mean lightness is the original's
        gain = np.clip((frame @ LUMA)[band].mean() / (_cells(out) @ LUMA)[band].mean(), 0.4, 1.6)
        out = np.clip(out * (1 + (gain - 1) * metal), 0, 255)

    picture = np.asarray(Image.fromarray(out.astype("uint8")).resize(master, Image.LANCZOS)).astype(float)
    cover = np.asarray(Image.fromarray((metal[..., 0] * 255).astype("uint8")).resize(master, Image.LANCZOS)).astype(float) / 255
    picture = brass.worn(picture, cover, (150 * order + 40, 90 * order + 20), 1.9, 0.3)
    alpha = np.array(school_kit.coverage_rows(circle, master)) * 255
    return Image.fromarray(np.dstack([picture, alpha]).clip(0, 255).round().astype("uint8"))


def original_frame(local_root: Path, tab: school_kit.Tab, state: str) -> np.ndarray:
    with Image.open(local_root / f"census/frames/{tab.folder}/f{school_kit.STATE_FRAMES[state]}.png") as picture:
        return np.asarray(picture.convert("RGBA"))


def record_of(local_root: Path, ident: str, name: str, state: str, image: Path) -> dict:
    """The provenance record of a master (SWI-GEN-6): no generator, the rule, and the hash of the original's frame."""
    tab = school_kit.tab_named(name)
    circle, master = school_kit.circle_of(tab), list(school_kit.master_of(name))
    source = f"census/frames/{tab.folder}/f{school_kit.STATE_FRAMES[state]}.png"
    return {"part": ident, "rule": "school_draw", "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(), "source": "original",
            "sources": {source: {"sha256": hashlib.sha256((local_root / source).read_bytes()).hexdigest()}}, "empty": False,
            "parameters": {"circle_units": {"cx": circle.cx, "cy": circle.cy, "radius": circle.radius, "art_size": [circle.width, circle.height]}, "master": master},
            "image_sha256": hashlib.sha256(image.read_bytes()).hexdigest(), "image_size": master, "run_by": "agent"}


def _job(job: tuple[str, str, str]) -> tuple[str, Image.Image]:
    root, name, state = job
    tab = school_kit.tab_named(name)
    return f"plate.{name}{SUFFIX[state]}", draw(name, state, original_frame(Path(root), tab, state), school_kit.circle_of(tab), school_kit.master_of(name))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for command in ("build", "check"):
        s = sub.add_parser(command)
        s.add_argument("--only")
        s.add_argument("--local-root", type=Path)
        if command == "build":
            s.add_argument("--out", type=Path, required=True)
        else:
            s.add_argument("--masters", type=Path)
    args = parser.parse_args(argv)
    try:
        root = args.local_root or prompt_library.default_local_root()
        if args.command == "build" and args.out.resolve() == (root / "masters").resolve():
            raise ValueError("build does not write into the shared kit; build into another folder and install the accepted masters")
        jobs = [(str(root), tab.name, state) for tab in school_kit.selected(args) for state in SUFFIX]
        with ProcessPoolExecutor(WORKERS) as pool:
            made = list(pool.map(_job, jobs))
        if args.command == "build":
            (args.out / "records").mkdir(parents=True, exist_ok=True)
            for (_, name, state), (ident, image) in zip(jobs, made):
                path = args.out / f"{ident}.png"
                image.save(path)
                (args.out / "records" / f"{ident}.json").write_text(json.dumps(record_of(root, ident, name, state, path), indent=2) + "\n", encoding="utf-8")
            print(f"SCHOOL DRAW build PASS ({len(made)} masters written to {args.out})")
            return 0
        other = []
        for ident, image in made:
            with Image.open((args.masters or root / "masters") / f"{ident}.png") as there:
                if there.size != image.size or np.abs(np.asarray(there.convert("RGBA")).astype(int) - np.asarray(image).astype(int)).max() > 1:
                    other.append(ident)
    except (school_kit.SchoolError, OSError, ValueError) as error:
        print(f"SCHOOL DRAW FAIL: {error}")
        return 2
    print("SCHOOL DRAW check " + (f"FAIL: {len(other)} of {len(made)} masters differ: {', '.join(other)}" if other else f"PASS ({len(made)} masters)"))
    return 1 if other else 0


if __name__ == "__main__":
    sys.exit(main())
