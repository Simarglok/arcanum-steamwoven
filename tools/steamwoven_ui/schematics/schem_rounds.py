#!/usr/bin/env python3
"""The round brass of the schematic window (ARC-UI-5743, ARC-UI-5742; TRD SWI-KIT-8 and 9): the list tab (art 6, two states) and the bar of the assemble button (`fixture.schem_channel`).

    PY=local/steamwoven-ui/schematic-venv/bin/python
    $PY -B tools/steamwoven_ui/schematics/schem_rounds.py build --local-root DIR --out DIR        (the five masters)
    $PY -B tools/steamwoven_ui/schematics/schem_rounds.py check --local-root DIR --masters DIR    (circles, centres and tone against the original, a table)

Both are made from the original's own pixels, read in the window as it is put together (art 365 with arts 6 and 357 in their places). A brass edge is unrolled along its own line (round a circle, along the bar's
outline) and smoothed only along it, so a step of one pixel leaves no trace and the light keeps its place; outlines are analytic, and the surface is the common wear of `brass.py`.

  - **tab**: the ring is the original's, a whole circle of 18.4 units; it runs over the edge of the art, so the face has a unit more on every side (ARC-UI-5956). The dome is the
    accepted one of #3269 (`outbox` picture, `ring_button_kit.py`); pressed, the ring's shadow lies on it as in the original: dark at the upper left up to a round edge, the lens below it at its own colour.
  - **dome**: art 357 stays the pack-first dome of #3269 and #3365; only its rim is the original's own, turned round the middle, for the pack's is jagged there.
  - **bar**: a plate with round ends under a cup, three round holes a little narrower than the dome and the wells that stand in them, so no black shows at a rim; one soft short shadow to the lower right.

No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import brass  # noqa: E402

LUMA = brass.LUMA
IDENTS = ("plate.bgrn_but", "plate.bgrn_but_pressed", "fixture.schem_channel", "plate.combinebutt", "plate.combinebutt_pressed")
FINE = 3                                         # the drawing's pixels per master pixel, one way
TURNS = 1440                                     # samples round a circle


class RoundsError(Exception):
    """An input that cannot be used."""


@dataclass(frozen=True)
class Circle:
    x: float
    y: float
    radius: float


# Window units (art 365). TAB_AT and the others are the places of AreaSchematicWindowLayout.
TAB_ART_AT = (29, 160)
TAB_AT, TAB_UNITS, TAB_MASTER = (28, 159), (39, 38), (138, 138)      # the face has a unit more than the art on every side (ARC-UI-5956)
TAB_RING = Circle(47.2, 177.95, 18.37)           # the original's ring, fitted on the window: middle and outer edge
TAB_WIDTH = 2.6                                  # its brass, with the darkened edges
TAB = Circle(19.2, 18.95, 18.4)                  # the master's, units of its own canvas: the original's circle, as the viewer cuts it (AreaKitRoundParts, art 6)
TAB_LIGHT = 6.0                                  # degrees: smoothing round the ring
LENS = (6.3, 7.3, 14.7)                          # pressed: the lit lens' circle, units from the tab's middle, and its radius
# the ring's metal by its light, read from the gold pixels of the original's ring: its stray grey pixels at the upper left are no brass
METAL = ((0, (0, 0, 0)), (45, (62, 40, 16)), (82, (103, 77, 31)), (113, (140, 110, 49)), (155, (190, 152, 75)), (200, (226, 200, 122)), (240, (252, 241, 190)))
GLIMMER = np.array((34.0, 33.0, 22.0))           # pressed: what is left of the gloss, at its brightest
BAR_AT, BAR_UNITS, BAR_MASTER = (33, 315), (137, 70), (492, 252)
DOME = Circle(101.5, 349.5, 25.0)                # the holes: the middles of the parts, each radius under its part's (25.36, 10.95, 11.0)
ASSEMBLE_AT, ASSEMBLE_UNITS, ASSEMBLE_MASTER = (76, 324), (51, 51), (186, 186)
RIM = ((21.6, 23.2), (20.0, 21.8))                               # radii of the assemble dome, units: from the kit's face to the turned rim, at rest and pressed
WELLS = (Circle(54.0, 349.0, 10.6), Circle(148.85, 348.97, 10.6))


def smooth(value):
    value = np.clip(value, 0, 1)
    return value * value * (3 - 2 * value)


def frame(local_root: Path, name: str) -> Image.Image:
    path = local_root / "census" / "frames" / name
    if not path.is_file():
        raise RoundsError(f"{path} not found")
    return Image.open(path).convert("RGBA")


def scene(local_root: Path, down: int) -> np.ndarray:
    """The original's window with the tab, float RGB."""
    window = frame(local_root, "365-Schematic_Base/f0.png")
    window.alpha_composite(frame(local_root, f"6-bgrn_but/f{down}.png"), TAB_ART_AT)
    return np.asarray(window.convert("RGB"), float)


def bare(local_root: Path) -> np.ndarray:
    """The original's window alone; a hole takes the colour of the nearest pixel, so nothing black runs into the brass."""
    window = np.asarray(frame(local_root, "365-Schematic_Base/f0.png"), float)
    at = ndi.distance_transform_edt(window[..., 3] < 128, return_distances=False, return_indices=True)
    return window[..., :3][tuple(at)]


def sample(image: np.ndarray, x: np.ndarray, y: np.ndarray, order: int = 3) -> np.ndarray:
    return np.clip(np.dstack([ndi.map_coordinates(image[..., c], [y - 0.5, x - 0.5], order=order, mode="nearest") for c in range(3)]), 0, 255)


def grid(units: tuple[int, int], master: tuple[int, int], at: tuple[float, float]) -> tuple[np.ndarray, np.ndarray]:
    """The middle of every fine pixel, units."""
    rows, columns = np.mgrid[:master[1] * FINE, :master[0] * FINE] + 0.5
    return at[0] + columns * units[0] / master[0] / FINE, at[1] + rows * units[1] / master[1] / FINE


def boxed(image: np.ndarray) -> np.ndarray:
    height, width = image.shape[0] // FINE, image.shape[1] // FINE
    return image.reshape(height, FINE, width, FINE, -1).mean((1, 3)).squeeze()


def crisped(polar: np.ndarray, steps: np.ndarray, amount: float) -> np.ndarray:
    """Takes out the softness one original pixel leaves across a line."""
    soft = ndi.gaussian_filter1d(polar, 0.8 / (steps[1] - steps[0]), axis=0, mode="nearest")
    return np.clip(polar + amount * (polar - soft), 0, 255)


def turned(image: np.ndarray, circle: Circle, low: float, high: float, light: float, amount: float, x: np.ndarray, y: np.ndarray, far: np.ndarray) -> np.ndarray:
    """The brass round a circle: the original's between the radii `low` and `high`, smoothed `light` degrees round it, laid at the radii `far` of a drawing in the same turn (x, y from the drawing's own middle)."""
    steps, turns = np.linspace(low, high, 65), np.arange(TURNS) * 2 * np.pi / TURNS
    polar = sample(image, circle.x + steps[:, None] * np.cos(turns), circle.y + steps[:, None] * np.sin(turns))
    polar = crisped(ndi.gaussian_filter1d(polar, light * TURNS / 360, axis=1, mode="wrap"), steps, amount)
    at = [np.clip((far - low) / (high - low) * 64, 0, 64), (np.arctan2(y, x) % (2 * np.pi)) / (2 * np.pi) * TURNS]
    return np.dstack([ndi.map_coordinates(polar[..., c], at, order=1, mode="grid-wrap") for c in range(3)])


# ---------------------------------------------------------------- the tab

def dome_of(local_root: Path, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The accepted dome of #3269, from the picture of its Codex batch (its idle face): RGB at the places (x, y), units from its middle."""
    from tools.steamwoven_ui.shared import pngio  # noqa: E401
    from tools.steamwoven_ui.controls import ring_button_kit as kit  # noqa: E401
    from tools.steamwoven_ui.sheet import school_kit  # noqa: E401
    button = kit.coverage()["plate.bgrn_but"]
    picture = kit.codex_dirs(local_root)[1] / f"{kit.codex_item(button, 'idle')}.png"
    if not picture.is_file():
        raise RoundsError(f"{picture} not found")
    circle, side = button.circles[0], TAB_MASTER[0] * FINE
    face = school_kit.round_part(kit.placed_art(pngio.read(picture), button), circle, (side, side))
    face = np.frombuffer(bytes(face.data), np.uint8).reshape(side, side, 4)[..., :3].astype(float)
    at = [(y + circle.cy) * side / circle.height - 0.5, (x + circle.cx) * side / circle.width - 0.5]
    return np.dstack([ndi.map_coordinates(face[..., c], at, order=1, mode="nearest") for c in range(3)])


def tab(local_root: Path, down: int) -> np.ndarray:
    x, y = grid(TAB_UNITS, TAB_MASTER, (0, 0))
    x, y = x - TAB.x, y - TAB.y
    far, fine = np.hypot(x, y), TAB_UNITS[0] / TAB_MASTER[0] / FINE
    out = TAB_RING.radius
    ring = turned(scene(local_root, down), TAB_RING, out - TAB_WIDTH + 0.25, out - 0.05, TAB_LIGHT, 0.9, x, y, far + out - TAB.radius)
    inner = TAB.radius - TAB_WIDTH
    across = np.clip((far - inner) / TAB_WIDTH, 0, 1) * 2 - 1                 # -1 the inner edge, 1 the outer one
    facing = -(x + y) / np.maximum(far, 1e-6) / np.sqrt(2)                    # 1 at the upper left
    ring *= (0.96 + 0.16 * facing * across - 0.24 * across ** 2)[..., None]
    ring *= (1 - down * 0.09 * smooth(-facing / 0.6))[..., None]              # the lines taken crisp stand brighter than one pixel of the original there
    metal = np.clip((far - inner) / fine + 0.5, 0, 1)
    dome = dome_of(local_root, x, y)
    if down:
        dome = shaded(dome, x, y)
    dome *= smooth((inner + 0.1 - far) / 1.3)[..., None]
    picture = boxed(dome * (1 - metal[..., None]) + ring * metal[..., None])
    cover = boxed(metal[..., None])
    picture = brass.worn(picture, cover, at=(40, 60), strength=1.5, edge=0.15)
    metal = np.dstack([np.interp(picture @ LUMA, *zip(*((level, colour[c]) for level, colour in METAL))) for c in range(3)])
    picture = picture * (1 - cover[..., None]) + metal * cover[..., None]
    return np.dstack([picture, 255 * boxed(np.clip((TAB.radius - far) / fine + 0.5, 0, 1)[..., None])])


def shaded(dome: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The pressed dome: the gloss goes down to a grey glimmer, the ring's shadow lies on the upper left."""
    light = dome @ LUMA
    dim = np.minimum(light, 21) / np.maximum(light, 1)
    grey = dome * dim[..., None] + np.clip((light - 30) / 190, 0, 1)[..., None] * GLIMMER
    glow = np.clip((light - 30) / 60, 0, 1)[..., None]
    lens = smooth((LENS[2] - np.hypot(x - LENS[0], y - LENS[1])) / 0.9 + 0.5)
    return grey * np.maximum(0.50 + 0.50 * lens[..., None], glow)


# ---------------------------------------------------------------- the bar

PLATE_Y, PLATE_R = 348.6, 15.45                  # the plate's middle line and the radius of its ends
PLATE_X = (53.0, 148.9)
CUP_R = 29.4                                     # the cup's outer edge


def plate_distance(x: np.ndarray, y: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Units inside the plate's edge (negative outside), and the outline's outward direction."""
    dx, dy = x - np.clip(x, *PLATE_X), y - PLATE_Y
    far = np.maximum(np.hypot(dx, dy), 1e-6)
    return PLATE_R - far, dx / far, dy / far


def plate(image: np.ndarray, x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """The plate's brass: a quiet face, its rolled edge along the outline, the countersunk rims of the wells."""
    wide = np.zeros((*x.shape, 3))
    rows, columns = np.mgrid[:image.shape[0], :image.shape[1]] + 0.5
    inside, _, _ = plate_distance(columns, rows)
    known = (inside > 2.0) & (np.hypot(columns - DOME.x, rows - DOME.y) > CUP_R + 0.8)
    for well in WELLS:
        known &= np.hypot(columns - well.x, rows - well.y) > 13.2
    weight = sum(ndi.gaussian_filter(known.astype(float), s) * w for s, w in ((1.1, 1.0), (4.0, 0.02))) + 1e-9
    face = np.dstack([sum(ndi.gaussian_filter(image[..., c] * known, s) * w for s, w in ((1.1, 1.0), (4.0, 0.02))) / weight for c in range(3)])
    wide = sample(face, x, y, 1)
    for well in WELLS:                           # the rim's own light runs out into the face
        far = np.hypot(x - well.x, y - well.y)
        rim = turned(image, well, 11.1, 13.6, 9.0, 0.9, x - well.x, y - well.y, far)
        # the socket's dark edge stays at the upper left only: elsewhere the picture in the well has a dark wall of its own, and two make a double ring
        facing = -(x - well.x + y - well.y) / np.maximum(far, 1e-6) / np.sqrt(2)
        low = np.maximum(1, 0.95 * (wide @ LUMA) / np.maximum(rim @ LUMA, 1)) - 1
        rim = rim * (1 + low * smooth((0.75 - facing) / 0.35))[..., None]
        share = smooth((13.9 - far) / 1.6)[..., None]
        wide = wide * (1 - share) + rim * share
    # the edge: read at its depth under the outline, smoothed along it
    depth, nx, ny = plate_distance(x, y)
    depths = np.linspace(0.35, 3.2, 40)
    ends = np.pi * PLATE_R
    straight = PLATE_X[1] - PLATE_X[0]
    whole = 2 * straight + 2 * ends
    count = 2400
    along = np.arange(count) * whole / count
    # outline: top left to right, right end, bottom right to left, left end
    def outline(s):
        px, py, ox, oy = (np.zeros_like(s) for _ in range(4))
        a = s < straight
        px[a], oy[a] = PLATE_X[0] + s[a], -1
        b = (s >= straight) & (s < straight + ends)
        turn = (s[b] - straight) / PLATE_R - np.pi / 2
        px[b], ox[b], oy[b] = PLATE_X[1], np.cos(turn), np.sin(turn)
        c = (s >= straight + ends) & (s < 2 * straight + ends)
        px[c], oy[c] = PLATE_X[1] - (s[c] - straight - ends), 1
        d = s >= 2 * straight + ends
        turn = (s[d] - 2 * straight - ends) / PLATE_R + np.pi / 2
        px[d], ox[d], oy[d] = PLATE_X[0], np.cos(turn), np.sin(turn)
        return px, py + PLATE_Y, ox, oy
    px, py, ox, oy = outline(along)
    sx, sy = px + (PLATE_R - depths[:, None]) * ox, py + (PLATE_R - depths[:, None]) * oy
    seen = (np.hypot(sx - DOME.x, sy - DOME.y) > CUP_R + 0.8).astype(float)
    rolled = sample(image, sx, sy)
    soft = 1.8 / whole * count
    weight = ndi.gaussian_filter1d(seen, soft, axis=1, mode="wrap") + 1e-3
    rolled = np.dstack([ndi.gaussian_filter1d(rolled[..., c] * seen, soft, axis=1, mode="wrap") / weight for c in range(3)])
    rolled = crisped(rolled, depths, 0.9)
    s = np.where(np.abs(nx) < 1e-9, np.where(ny < 0, x - PLATE_X[0], straight + ends + PLATE_X[1] - x), 0.0)
    turn = np.arctan2(ny, nx)
    s = np.where(nx > 1e-9, straight + (turn + np.pi / 2) * PLATE_R, s)
    s = np.where(nx < -1e-9, 2 * straight + ends + ((turn - np.pi / 2) % (2 * np.pi)) * PLATE_R, s)
    at = [np.clip((depth - depths[0]) / (depths[-1] - depths[0]) * (len(depths) - 1), 0, len(depths) - 1), s / whole * count]
    edge = np.dstack([ndi.map_coordinates(rolled[..., c], at, order=1, mode="grid-wrap") for c in range(3)])
    share = smooth((2.9 - depth) / 1.2)[..., None]
    return wide * (1 - share) + edge * share


def bar(local_root: Path) -> np.ndarray:
    image = bare(local_root)
    x, y = grid(BAR_UNITS, BAR_MASTER, BAR_AT)
    fine = BAR_UNITS[0] / BAR_MASTER[0] / FINE
    depth, _, _ = plate_distance(x, y)
    far = np.hypot(x - DOME.x, y - DOME.y)
    under = np.clip(depth / fine + 0.5, 0, 1)
    cup = np.clip((CUP_R - far) / fine + 0.5, 0, 1)
    metal = np.maximum(under, cup)
    picture = plate(image, x, y)
    ring = turned(image, DOME, 25.9, CUP_R - 0.4, 3.0, 1.0, x - DOME.x, y - DOME.y, far)
    picture = picture * (1 - cup[..., None]) + ring * cup[..., None]
    hole = np.clip((DOME.radius - far) / fine + 0.5, 0, 1)
    for well in WELLS:
        hole = np.maximum(hole, np.clip((well.radius - np.hypot(x - well.x, y - well.y)) / fine + 0.5, 0, 1))
    solid = metal * (1 - hole)
    cover, whole = boxed(solid[..., None]), boxed(metal[..., None])
    colour = boxed(picture * solid[..., None]) / np.maximum(cover, 1e-6)[..., None]
    colour = brass.worn(colour * (cover > 0)[..., None], cover, at=(520, 410), edge=0.35)
    light = colour @ LUMA                        # a light line stays a yellow brass line, narrow at its brightest; the deepest groove is not quite black
    colour *= (np.minimum(light, 205 + 0.55 * (light - 205)) / np.maximum(light, 1))[..., None]
    colour[..., 1:] = np.minimum(colour[..., 1:], np.array((0.95, 0.72)) * colour[..., :1])
    colour = np.maximum(colour, np.array((11.0, 8.0, 4.0)) * (cover > 0)[..., None])
    unit = BAR_MASTER[0] / BAR_UNITS[0]
    # the plate's shadow is the original's dark strip, softly ended; the cup's is weak
    clear = np.ones(whole.shape)
    for shape, share, side, down, soft in ((under, 0.80, 0.4, 0.8, 0.7), (cup, 0.42, 0.7, 0.8, 0.9), (metal, 0.22, 1.8, 2.4, 1.6)):
        clear *= 1 - share * ndi.gaussian_filter(ndi.shift(boxed(shape[..., None]), (down * unit, side * unit), order=1), soft * unit)
    shadow = (1 - clear) * (1 - whole)
    alpha = cover + shadow                       # the holes are empty: the parts in them are wider
    return np.dstack([colour * (cover / np.maximum(alpha, 1e-6))[..., None], alpha * 255])


def assemble_dome(local_root: Path, down: int) -> np.ndarray:
    """The dome of art 357 as `ring_button_kit.py` makes it, with an even rim: the original's own rim turned about the middle, where the pack's frame has a jagged one."""
    from tools.steamwoven_ui.controls import ring_button_kit as kit  # noqa: E401
    from tools.steamwoven_ui.sheet import school_kit  # noqa: E401
    window = Image.fromarray(np.uint8(bare(local_root))).convert("RGBA")
    window.alpha_composite(frame(local_root, f"357-CombineButt/f{down}.png"), ASSEMBLE_AT)
    button = kit.DOME
    part = kit.cut(kit.smoothed(kit.pack_frame(school_kit.pack_local(local_root), button, "pressed" if down else "idle")[0], button.circles[0]), button.circles, ASSEMBLE_MASTER)
    part = np.frombuffer(bytes(part.data), np.uint8).reshape(part.h, part.w, 4).astype(float)
    x, y = grid(ASSEMBLE_UNITS, ASSEMBLE_MASTER, ASSEMBLE_AT)
    x, y = x - DOME.x, y - DOME.y
    far = np.hypot(x, y)
    rim = boxed(turned(np.asarray(window.convert("RGB"), float), DOME, 19.5, 25.3, 5.0, 0.6, x, y, far))
    share = smooth((boxed(far[..., None]) - RIM[down][0]) / (RIM[down][1] - RIM[down][0]))[..., None]
    return np.dstack([part[..., :3] * (1 - share) + rim * share, part[..., 3]])


def masters(local_root: Path) -> dict[str, np.ndarray]:
    return {"plate.bgrn_but": tab(local_root, 0), "plate.bgrn_but_pressed": tab(local_root, 1), "fixture.schem_channel": bar(local_root),
            "plate.combinebutt": assemble_dome(local_root, 0), "plate.combinebutt_pressed": assemble_dome(local_root, 1)}


def circle_of(edge_x: np.ndarray, edge_y: np.ndarray) -> tuple[float, float, float]:
    found = np.linalg.lstsq(np.c_[2 * edge_x, 2 * edge_y, np.ones(len(edge_x))], edge_x ** 2 + edge_y ** 2, rcond=None)[0]
    return found[0], found[1], float(np.sqrt(found[2] + found[0] ** 2 + found[1] ** 2))


def rim_of(alpha: np.ndarray, units: tuple[int, int], x: float, y: float, low: float, high: float) -> tuple[float, float, float, float]:
    """The circle fitted to where `alpha` passes one half, going out from (x, y) units; and the largest distance of a point from it."""
    turns, steps = np.arange(720) * np.pi / 360, np.arange(low, high, 0.02)
    kx, ky = alpha.shape[1] / units[0], alpha.shape[0] / units[1]
    line = ndi.map_coordinates(alpha, [(y + steps[:, None] * np.sin(turns)) * ky - 0.5, (x + steps[:, None] * np.cos(turns)) * kx - 0.5], order=1, mode="grid-constant") / 255
    first = steps[np.argmax((line >= 0.5) != (line[0] >= 0.5), axis=0)]
    px, py = x + first * np.cos(turns), y + first * np.sin(turns)
    cx, cy, radius = circle_of(px, py)
    return cx, cy, radius, float(np.abs(np.hypot(px - cx, py - cy) - radius).max())


def small(image: np.ndarray, units: tuple[int, int]) -> np.ndarray:
    """A master brought down to the art's own pixels, RGB over black."""
    return np.asarray(Image.fromarray(np.uint8(np.clip(image[..., :3] * image[..., 3:] / 255, 0, 255))).resize(units, Image.BOX), float)


def check(local_root: Path, found: dict[str, np.ndarray]) -> list[str]:
    """The problems; the numbers are printed."""
    problems = []
    def held(name: str, value: float, most: float) -> None:
        if not value <= most:
            problems.append(f"{name}: {value:.3f}, at most {most}")
    for ident in ("plate.bgrn_but", "plate.bgrn_but_pressed"):
        x, y, radius, off = rim_of(found[ident][..., 3], TAB_UNITS, TAB.x, TAB.y, 15.0, 19.5)
        print(f"{ident}: circle {x:.2f}, {y:.2f} radius {radius:.2f}, off the circle by at most {off:.3f}")
        held(f"{ident} middle", np.hypot(x - TAB.x, y - TAB.y), 0.05)
        held(f"{ident} roundness", off, 0.08)
    for name, part, radius_of_part in (("dome", DOME, 25.36), ("left well", WELLS[0], 10.95), ("right well", WELLS[1], 11.0)):
        x, y, radius, off = rim_of(found["fixture.schem_channel"][..., 3], BAR_UNITS, part.x - BAR_AT[0], part.y - BAR_AT[1], part.radius - 3, part.radius + 2)
        x, y = x + BAR_AT[0], y + BAR_AT[1]
        print(f"hole of the {name}: {x:.2f}, {y:.2f} radius {radius:.2f} (its part {radius_of_part}), off the circle by at most {off:.3f}")
        held(f"{name} middle", np.hypot(x - part.x, y - part.y), 0.05)
        held(f"{name} roundness", off, 0.08)
        held(f"{name} hole against its part", radius, radius_of_part)
    # tone: the same places in the original and in the master at the original's size
    rows, columns = np.mgrid[:400, :800] + 0.5
    turn = np.degrees(np.arctan2(rows - TAB_RING.y, columns - TAB_RING.x)) % 360
    far = np.hypot(rows - TAB_RING.y, columns - TAB_RING.x)
    band = (far > 16.4) & (far < 17.9)
    places = {"ring": band, "ring, upper left": band & (abs(turn - 225) < 40), "ring, lower right": band & (abs(turn - 45) < 40)}
    for down, ident in enumerate(("plate.bgrn_but", "plate.bgrn_but_pressed")):
        old, new = scene(local_root, down), np.zeros((400, 800, 3))
        new[TAB_AT[1]:TAB_AT[1] + TAB_UNITS[1], TAB_AT[0]:TAB_AT[0] + TAB_UNITS[0]] = small(found[ident], TAB_UNITS)
        dx, dy = columns - TAB_RING.x, rows - TAB_RING.y
        lens = np.hypot(dx - LENS[0], dy - LENS[1])
        spots = {**places, "dome, lens": (lens < 12) & (far < 11), "dome, crescent": (lens > 16.5) & (far < 10)}
        for name, where in spots.items():
            if not down and name == "dome, crescent":
                continue                         # at rest the gloss lies there
            a, b = old[where].mean(0), new[where].mean(0)
            print(f"{ident} {name}: original {np.round(a)}, new {np.round(b)}")
            held(f"{ident} {name}, light against the original", abs(b @ LUMA / (a @ LUMA) - 1) * 100 if a @ LUMA > 40 else abs(b @ LUMA - a @ LUMA) * 3, 15)
    old, new = bare(local_root), np.zeros((400, 800, 3))
    new[BAR_AT[1]:BAR_AT[1] + BAR_UNITS[1], BAR_AT[0]:BAR_AT[0] + BAR_UNITS[0]] = small(found["fixture.schem_channel"], BAR_UNITS)
    depth, _, _ = plate_distance(columns, rows)
    cup = np.hypot(columns - DOME.x, rows - DOME.y)
    solid = (depth > 0.7) & (cup > CUP_R + 0.7)
    for well in WELLS:
        solid &= np.hypot(columns - well.x, rows - well.y) > 11.3
    around = np.degrees(np.arctan2(rows - DOME.y, columns - DOME.x)) % 360
    band = (cup > 26.2) & (cup < CUP_R - 0.7)
    for name, where in {"plate, left": solid & (columns < DOME.x), "plate, right": solid & (columns > DOME.x), "cup, upper left": band & (abs(around - 225) < 45),
                        "cup, lower right": band & (abs(around - 45) < 45)}.items():
        a, b = old[where].mean(0), new[where].mean(0)
        print(f"fixture.schem_channel {name}: original {np.round(a)}, new {np.round(b)}")
        held(f"bar {name}, light against the original", abs(b @ LUMA / (a @ LUMA) - 1) * 100, 15)
    rim = (cup > 22.5) & (cup < 24.5)
    for down, ident in enumerate(IDENTS[3:]):
        x, y, radius, off = rim_of(found[ident][..., 3], ASSEMBLE_UNITS, 25.5, 25.5, 20.0, 25.5)
        print(f"{ident}: circle {x:.2f}, {y:.2f} radius {radius:.2f}, off the circle by at most {off:.3f}")
        held(f"{ident} middle", np.hypot(x - 25.5, y - 25.5), 0.05)
        held(f"{ident} roundness", off, 0.25)     # under a master pixel: the circle reaches the canvas's last pixel (the alpha of #3269; the viewer cuts at 25.4)
        new = np.zeros((400, 800, 3))
        window = frame(local_root, "365-Schematic_Base/f0.png")
        window.alpha_composite(frame(local_root, f"357-CombineButt/f{down}.png"), ASSEMBLE_AT)
        old = np.asarray(window.convert("RGB"), float)
        new[ASSEMBLE_AT[1]:ASSEMBLE_AT[1] + 51, ASSEMBLE_AT[0]:ASSEMBLE_AT[0] + 51] = small(found[ident], ASSEMBLE_UNITS)
        a, b = old[rim].mean(0), new[rim].mean(0)
        print(f"{ident} rim: original {np.round(a)}, new {np.round(b)}")
        held(f"{ident} rim, light against the original", abs(b @ LUMA - a @ LUMA), 6)
    return problems


def read(path: Path) -> np.ndarray:
    if not path.is_file():
        raise RoundsError(f"{path} not found")
    return np.asarray(Image.open(path).convert("RGBA"), float)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("command", choices=("build", "check"))
    parser.add_argument("--local-root", type=Path, required=True)
    parser.add_argument("--out", type=Path, help="build: where the masters go, never the shared masters/")
    parser.add_argument("--masters", type=Path, help="check: the folder with the masters")
    args = parser.parse_args(argv)
    try:
        if args.command == "build":
            if args.out is None or args.out.resolve() == (args.local_root / "masters").resolve():
                raise RoundsError("--out DIR, a folder of the task (the shared masters are placed after the owner's OK)")
            args.out.mkdir(parents=True, exist_ok=True)
            for name, image in masters(args.local_root).items():
                Image.fromarray(np.clip(np.round(image), 0, 255).astype(np.uint8), "RGBA").save(args.out / f"{name}.png")
                print(args.out / f"{name}.png")
            return 0
        if args.masters is None:
            raise RoundsError("--masters DIR")
        problems = check(args.local_root, {name: read(args.masters / f"{name}.png") for name in IDENTS})
    except RoundsError as error:
        print(f"SCHEM ROUNDS: {error}")
        return 2
    for line in problems:
        print(f"PROBLEM {line}")
    print(f"SCHEM ROUNDS check {'FAIL' if problems else 'PASS'}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
