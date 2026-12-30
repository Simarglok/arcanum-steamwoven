"""ARC-UI-4488, ARC-UI-4559: where the sheet tabs' dome and ring really stand in a game render (a screenshot of the kit smoke), by template matching.

    python3 -B tools/steamwoven_ui/checks/tab_render_check.py CAPTURE.png --masters DIR --size 2560x1440 [--tab 34 | --all] [--state idle|hover|pressed] [--json OUT.json]

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). A capture is a screenshot of the viewer at a verification size with the kit's parts drawn (the kit smoke's `ARC_AREA_BAR_CAPTURE` pictures, a real render: the engine
places the window and the parts on whole device pixels, which a layout number cannot say). For each tab the face (plate, symbol and the overlay of the state, 39 units) and the ring (`hardware.sheet_tab_ring`, 55 x 53 units) are matched against
the picture: the master is sampled at the scale the part is drawn at and moved in quarter pixels, then in twentieths, around where the layout puts it; the score is the mean absolute difference over the part's own opaque pixels (the face inside the
ring's opening only, the ring's band only, so the layers hide nothing from each other). The result is the drawn rectangle of each part, from which the centre of the dome (the face's middle) and of the ring's opening (the circle fitted to the inner edge of
its brass, `SteamwovenKitTable.SheetTabRingOpeningX/Y`) in device px follow; their difference in original units is the number the TRD asks for (at most 0.05 unit, or half a device pixel, the pixel grid's residual). Local files only.

`--kit BAKED` (ARC-UI-4559) is the exact way, for a claim of 0.05 unit (the way above resolves about 0.1 px, 0.04 to 0.14 unit): `measure_layers` fits the face and the ring by least squares with the engine's own drawing model on the textures the picture was drawn with
(`BAKED/<step>/`), the ring with its size free, and reads the ring's opening on its master between the pixels (`brass_circle`). `BOUND_UNITS` an axis is the error of the measuring for a round brass edge; what "the opening" is stays a rule: on the real ring, whose
brass is no perfect circle, other rules (half of the peak, trimmed outliers, the outer piece) stand up to 0.2 unit away. Compare only numbers read by one rule. `--original` reads the ring the original paints by the same rule.
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Callable

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.checks import centring_check  # noqa: E402
from tools.steamwoven_ui.shared import pngio  # noqa: E402
from tools.steamwoven_ui.checks.idle_frames import STEP  # noqa: E402

TABS = {34: ("char_common_skills", 527.0, 11.0), 35: ("char_tech_skills", 595.0, 11.0), 36: ("char_spells_skills", 663.0, 11.0)}
SOCKET_SHIFT = (0.5, 0.0)          # the dome's centre minus the art's middle, original units (SteamwovenKitTable.SheetTabRings)
TAB_UNITS = 39.0
GLYPH_SHIFT = (-0.49, -0.53)       # units: the glyph's shift from the face's corner (SteamwovenKitTable.SheetTabGlyphShiftX/Y)
RING_UNITS = (55.0, 53.0)
RING_OPENING = (98.62, 96.41)      # master px in the 198 x 192 ring (SteamwovenKitTable.SheetTabRingOpeningX/Y)
RING_MASTER = (198, 192)
FACE_MASTER = 138
FACE_RADIUS = 17.0                 # units: the part of the face inside the ring's opening that the ring hides nothing of

BRASS_REACH = 22.6                 # units: the inner piece of the brass peaks inside this (`sheet_tab_kit.WIDTH_INNER_PEAK`)
SOCKET_CENTRE = (547.0, 30.5)      # units: the first tab's socket in art 22, the others 68 units on (`sheet_tab_kit.SOCKETS`)
# ARC-UI-4559: the stated bound of `measure_layers` in original units, each axis: what the unit test pins on synthetic frames of the three sizes (worst of 40 random frames a size: 0.010).
BOUND_UNITS = 0.02
ORIGINAL_BOUND_UNITS = 0.03     # the same for `opening_original`: that ring is read at one px a unit, whose pixel phase alone adds up to 0.017 (worst 0.0195)
# The largest mean difference (0 to 255) between a layer's model and the picture: a right layer reads 0.2 to 0.4 on a real frame, another state's face 3 and more, so above it the picture is not what was asked for and no figure is given.
ERROR_LIMIT = 1.5


@dataclass(frozen=True)
class Found:
    x: float
    y: float
    error: float
    sigma: float = math.nan      # px: the fit's own standard error (`register`)
    size: tuple[float, float] | None = None


class TabRenderError(ValueError):
    pass


def read(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGBA"), dtype=np.float64)


def over(base: np.ndarray, top: np.ndarray) -> np.ndarray:
    """`top` over `base` (straight alpha, 0 to 255), both RGBA of one size."""
    a, b = top[..., 3:4] / 255.0, base[..., 3:4] / 255.0
    out_a = a + b * (1 - a)
    colour = (top[..., :3] * a + base[..., :3] * b * (1 - a)) / np.maximum(out_a, 1e-9)
    return np.concatenate([colour, out_a * 255.0], axis=2)


def shifted(layer: np.ndarray, dx: float, dy: float) -> np.ndarray:
    """`layer` (RGBA) moved by (dx, dy) px, bilinear; what falls out is transparent."""
    return np.stack([ndi.shift(layer[..., k], (dy, dx), order=1, mode="constant", cval=0.0) for k in range(4)], axis=2)


def face(masters: Path, name: str, state: str) -> np.ndarray:
    glyph = read(masters / f"glyph.{name}.png")
    k = FACE_MASTER / TAB_UNITS
    layers = [read(masters / f"plate.{name}.png"), shifted(glyph, GLYPH_SHIFT[0] * k, GLYPH_SHIFT[1] * k)]
    if state != "idle":
        layers.append(read(masters / f"plate.{name}_{state}.png"))
    out = layers[0]
    for layer in layers[1:]:
        out = over(out, layer)
    return out


def match(capture: np.ndarray, master: np.ndarray, size: tuple[float, float], guess: tuple[float, float], mask: np.ndarray, reach: float = 5.0) -> Found:
    """The device-px top left (x, y) at which `master`, drawn `size` px wide and high, matches `capture` best over `mask` (a boolean image of the master's size)."""
    h, w = master.shape[:2]
    ys, xs = np.nonzero(mask)
    cx, cy = xs + 0.5, ys + 0.5
    colours = master[ys, xs, :3]
    sx, sy = size[0] / w, size[1] / h
    planes = [capture[..., k] for k in range(3)]

    def score(x: float, y: float) -> float:
        coords = [y + cy * sy - 0.5, x + cx * sx - 0.5]
        return float(np.mean([np.abs(ndi.map_coordinates(planes[k], coords, order=1, prefilter=False, mode="nearest") - colours[:, k]).mean() for k in range(3)]))

    best = None
    for dy in np.arange(-reach, reach + 1e-9, 0.5):
        for dx in np.arange(-reach, reach + 1e-9, 0.5):
            s = score(guess[0] + dx, guess[1] + dy)
            if best is None or s < best[0]:
                best = (s, guess[0] + dx, guess[1] + dy)
    assert best is not None
    for _ in range(2):
        s0, bx, by = best
        step = 0.25 if _ == 0 else 0.05
        for dy in np.arange(-0.5, 0.5 + 1e-9, step):
            for dx in np.arange(-0.5, 0.5 + 1e-9, step):
                s = score(bx + dx, by + dy)
                if s < best[0]:
                    best = (s, bx + dx, by + dy)
    return Found(best[1], best[2], best[0])


def sampled(layer: np.ndarray, place: tuple[float, float], size: tuple[float, float], xs: np.ndarray, ys: np.ndarray) -> np.ndarray:
    """`layer` (premultiplied RGBA) as the engine draws it into the rectangle at `place` of `size` px: its colours at the middles of the device pixels (`xs`, `ys`), bilinear in the texture, the border texel repeated and nothing outside the rectangle."""
    h, w = layer.shape[:2]
    u, v = (xs + 0.5 - place[0]) / size[0] * w, (ys + 0.5 - place[1]) / size[1] * h
    out = np.stack([ndi.map_coordinates(layer[..., k], [v - 0.5, u - 0.5], order=1, prefilter=False, mode="nearest") for k in range(4)], axis=1)
    out[(u < 0) | (u > w) | (v < 0) | (v > h)] = 0.0
    return out


def premultiplied(layer: np.ndarray) -> np.ndarray:
    return np.concatenate([layer[..., :3] * layer[..., 3:4] / 255.0, layer[..., 3:4]], axis=2)


def register(capture: np.ndarray, layers: list[tuple[np.ndarray, tuple[float, float]]], size: tuple[float, float], guess: tuple[float, float], region: Callable[[np.ndarray, np.ndarray], np.ndarray], free_size: bool = False, straight: bool = False) -> Found:
    """ARC-UI-4559: the device-px top left (with `free_size` also the width and height) of a part by least squares on the picture's own pixels.

    `layers` are the textures the game draws one over another in one rectangle of `size` px (bottom first, straight alpha), each with its shift in px from the rectangle's corner. The model of a device pixel is the engine's own (`sampled`, then over), so the
    picture is never resampled: the resampling, and not the pixel grid, is what limits `match`. `region(u, v)` says which places of the part (0 to 1 of its width and height) are read. Gauss-Newton from `guess`, which has to be within about a pixel; pixels off
    by more than three times the median error count less. A fit that does not settle, runs off by more than two px or has too little to hold on to is a `TabRenderError`. `error` is the mean absolute difference (0 to 255), `sigma` the fit's own standard
    error of the place in px. `straight` filters a layer's colours without their alpha, as the GPU does with these textures: it matters where a symbol's cells change colour under a partial alpha.
    """
    planes = [(layer if straight else premultiplied(layer), shift) for layer, shift in layers]
    x0, y0 = math.floor(guess[0]) - 3, math.floor(guess[1]) - 3
    ys, xs = np.mgrid[y0:y0 + math.ceil(size[1]) + 7, x0:x0 + math.ceil(size[0]) + 7]
    keep = (xs >= 0) & (ys >= 0) & (xs < capture.shape[1]) & (ys < capture.shape[0]) & region((xs + 0.5 - guess[0]) / size[0], (ys + 0.5 - guess[1]) / size[1])
    xs, ys = xs[keep], ys[keep]
    p = np.array([*guess, *size] if free_size else guess, dtype=np.float64)

    def model(q: np.ndarray) -> np.ndarray:
        drawn = (float(q[2]), float(q[3])) if free_size else size
        out = np.zeros((len(xs), 4))
        for layer, shift in planes:
            top = sampled(layer, (q[0] + shift[0], q[1] + shift[1]), drawn, xs, ys)
            if straight:
                top[:, :3] *= top[:, 3:4] / 255.0
            out = top + out * (1 - top[:, 3:4] / 255.0)
        return out

    solid = model(p)[:, 3] >= 250          # what lies under a half transparent pixel is not known
    xs, ys = xs[solid], ys[solid]
    if len(xs) < 50:
        raise TabRenderError(f"only {len(xs)} opaque pixels of the part to read near ({guess[0]:.1f}, {guess[1]:.1f})")
    seen = capture[ys, xs, :3]
    h = 0.02
    for _ in range(60):
        rest = (seen - model(p)[:, :3]).ravel()
        slope = np.stack([(model(p + h * e) - model(p - h * e))[:, :3].ravel() for e in np.eye(len(p))], axis=1) / (2 * h)
        limit = max(3 * float(np.median(np.abs(rest))), 1.0)
        weight = np.minimum(1.0, limit / np.maximum(np.abs(rest), 1e-9))
        normal = slope.T @ (slope * weight[:, None])
        if np.linalg.eigvalsh(normal)[0] < 1.0:
            raise TabRenderError("the part has no contrast to hold on to")
        step = np.linalg.solve(normal, slope.T @ (rest * weight))
        length = float(np.linalg.norm(step))
        p = p + step * min(1.0, 0.5 / max(length, 1e-9))
        if np.abs(p[:2] - guess).max() > 2.0 or (free_size and np.abs(p[2:] - size).max() > 4.0):
            raise TabRenderError(f"the fit ran away from ({guess[0]:.1f}, {guess[1]:.1f})")
        if length < 1e-3:
            break
    else:
        raise TabRenderError("the fit did not settle in 60 steps")
    rest = (seen - model(p)[:, :3]).ravel()
    sigma = math.sqrt(float((weight * rest * rest).sum()) / max(len(rest) - len(p), 1) * float(np.linalg.inv(normal).diagonal()[:2].max()))
    return Found(float(p[0]), float(p[1]), float(np.abs(rest).mean()), sigma, (float(p[2]), float(p[3])) if free_size else size)


def brass_circle(image: np.ndarray, seed: tuple[float, float], per_unit: float) -> tuple[float, float, float]:
    """ARC-UI-4559: the circle (x, y, r in the image's px) through the inner edge of a ring's brass, read between the pixels.

    On 360 rays: from the darkest point of the gap (18.4 to 20.6 units) outwards, the place where the brightness first reaches the middle between that point's and the ray's brightest one out to `BRASS_REACH` units (the inner piece of the brass).
    `centring_check.relative_inner_fit` reads whole pixels and half the peak alone, which on a ring lit from one side moves the circle by up to 0.034 unit an axis on a synthetic master; this is within 0.01 on a master and 0.02 on a picture of one px a unit.
    """
    plane = image[..., :3] @ np.array([0.299, 0.587, 0.114])
    clear = image[..., 3] < 250 if image.shape[2] == 4 else np.zeros(plane.shape, dtype=bool)      # the opening and its soft edge are no part of the gap
    radii = np.arange(18.0, BRASS_REACH + 0.01, 0.02)
    gap = (radii >= 18.4) & (radii <= 20.6)
    x, y, r = seed[0], seed[1], 0.0
    for _ in range(4):
        points = []
        for angle in np.arange(360) * math.tau / 360:
            coords = [y + math.sin(angle) * radii * per_unit - 0.5, x + math.cos(angle) * radii * per_unit - 0.5]
            line = ndi.map_coordinates(plane, coords, order=1, mode="nearest")
            dark = np.where(gap & (ndi.map_coordinates(clear.astype(np.float64), coords, order=1, mode="nearest") < 1e-6), line, np.inf)
            start = int(np.argmin(dark))
            if not math.isfinite(dark[start]):
                continue
            peak = float(line[start:].max())
            if peak - line[start] < 8:
                continue
            at = start + int(np.argmax(line[start:] >= (peak + line[start]) / 2))
            points.append((x + math.cos(angle) * radii[at] * per_unit, y + math.sin(angle) * radii[at] * per_unit))
        fit = centring_check.circle_fit(points) if len(points) >= 270 else None
        if fit is None:
            raise TabRenderError(f"only {len(points)} of 360 rays meet the ring's brass")
        x, y, r = fit
    return x, y, r


def geometry(size: tuple[int, int]) -> tuple[float, float, float]:
    """The unit scale and the nominal top left of the sheet's window zone at a verification size (`s = min(W/800, H/600)`, centred, below the top strip's 41 units)."""
    scale = min(size[0] / 800.0, size[1] / 600.0)
    return scale, (size[0] - 800 * scale) / 2.0, round(41 * scale)


def measure(capture_path: Path, masters: Path, size: tuple[int, int], art: int, state: str, others: str = "idle") -> dict:
    """The face and the ring of tab `art` in `state` in the picture: rectangles, centres and the ring's opening minus the dome, in units and device px."""
    capture = read(capture_path)
    scale, ox, oy = geometry(size)
    name, ax, ay = TABS[art]
    dome = (ax + TAB_UNITS / 2 + SOCKET_SHIFT[0], ay + TAB_UNITS / 2 + SOCKET_SHIFT[1])
    plate = face(masters, name, state)
    ring = read(masters / "hardware.sheet_tab_ring.png")
    # the face: its opaque pixels inside the ring's opening
    yy, xx = np.mgrid[0:FACE_MASTER, 0:FACE_MASTER]
    inside = np.hypot(xx + 0.5 - FACE_MASTER / 2, yy + 0.5 - FACE_MASTER / 2) <= FACE_RADIUS / TAB_UNITS * FACE_MASTER
    face_size = (TAB_UNITS * scale, TAB_UNITS * scale)
    face_guess = (ox + (dome[0] - TAB_UNITS / 2) * scale, oy + (dome[1] - TAB_UNITS / 2) * scale)
    found_face = match(capture, plate, face_size, face_guess, inside & (plate[..., 3] >= 250))
    # the ring: its opaque band (alpha 250 and more), the part of it the face never reaches
    # the game trims the ring's size so its opening is on the dome (SteamwovenKitTable.SheetTabPlace): corner on whole pixels, size from the opening
    fraction = (RING_OPENING[0] / RING_MASTER[0], RING_OPENING[1] / RING_MASTER[1])
    dome_guess = (face_guess[0] + face_size[0] / 2, face_guess[1] + face_size[1] / 2)
    corner = (math.floor(dome_guess[0] - fraction[0] * RING_UNITS[0] * scale + 0.5), math.floor(dome_guess[1] - fraction[1] * RING_UNITS[1] * scale + 0.5))
    ring_size = ((dome_guess[0] - corner[0]) / fraction[0], (dome_guess[1] - corner[1]) / fraction[1])
    ring_guess = (float(corner[0]), float(corner[1]))
    found_ring = match(capture, ring, ring_size, ring_guess, ring[..., 3] >= 250)
    dome_px = (found_face.x + face_size[0] / 2, found_face.y + face_size[1] / 2)
    open_px = (found_ring.x + RING_OPENING[0] / RING_MASTER[0] * ring_size[0], found_ring.y + RING_OPENING[1] / RING_MASTER[1] * ring_size[1])
    off_px = (open_px[0] - dome_px[0], open_px[1] - dome_px[1])
    return {"art": art, "state": state, "size": f"{size[0]}x{size[1]}", "scale": scale, "face_error": found_face.error, "ring_error": found_ring.error,
            "dome_px": dome_px, "opening_px": open_px, "offset_px": off_px, "offset_units": (off_px[0] / scale, off_px[1] / scale),
            "face_minus_layout_px": (found_face.x - face_guess[0], found_face.y - face_guess[1]), "ring_minus_layout_px": (found_ring.x - ring_guess[0], found_ring.y - ring_guess[1])}


def measure_layers(capture_path: Path, masters: Path, baked: Path, size: tuple[int, int], art: int, state: str, original: Path | None = None) -> dict:
    """ARC-UI-4559: as `measure`, to `BOUND_UNITS`: each layer registered on the texture the game draws (`baked`, the kit folder with its steps), the ring with its size free, and the ring's opening read on its master between the pixels (`brass_circle`).

    * `opening_dome`: the ring's opening minus the dome (the middle of the face, where `sheet_tab_kit.py to-socket` lays the visible dome; `plate_dome` says how far the plate's own `visible_dome` is from it, a whole-pixel reading that is no part of the bound);
    * `opening_socket`: the opening minus the socket of record (547.0 + 68 k, 30.5 units of the window);
    * `placement`: the same minus the socket for the point the composer takes as the opening (`RING_OPENING`), what the drawing adds on its own;
    * `opening_original` (with `original`, art 22's frame): the opening minus the brass circle of the ring the original paints there, both read by the same rule.
    """
    capture = read(capture_path)
    if capture.shape[:2] != (size[1], size[0]):
        raise TabRenderError(f"{capture_path.name} is {capture.shape[1]}x{capture.shape[0]}, not {size[0]}x{size[1]}")
    step = baked / STEP[f"{size[0]}x{size[1]}"]
    scale, ox, oy = geometry(size)
    name, ax, ay = TABS[art]
    socket = (SOCKET_CENTRE[0] + ax - TABS[34][1], SOCKET_CENTRE[1])
    dome = (ox + (ax + TAB_UNITS / 2 + SOCKET_SHIFT[0]) * scale, oy + (ay + TAB_UNITS / 2 + SOCKET_SHIFT[1]) * scale)
    side = TAB_UNITS * scale
    glyph_shift = (GLYPH_SHIFT[0] * scale, GLYPH_SHIFT[1] * scale)
    layers = [(read(step / f"plate.{name}.png"), (0.0, 0.0)), (read(step / f"glyph.{name}.png"), glyph_shift)]
    if state != "idle":
        layers.append((read(step / f"plate.{name}_{state}.png"), (0.0, 0.0)))
    face_found = register(capture, layers, (side, side), (dome[0] - side / 2, dome[1] - side / 2), lambda u, v: np.hypot(u - 0.5, v - 0.5) <= FACE_RADIUS / TAB_UNITS)
    fraction = (RING_OPENING[0] / RING_MASTER[0], RING_OPENING[1] / RING_MASTER[1])
    ring_size = (RING_UNITS[0] * scale, RING_UNITS[1] * scale)
    ring_found = register(capture, [(read(step / "hardware.sheet_tab_ring.png"), (0.0, 0.0))], ring_size, (dome[0] - fraction[0] * ring_size[0], dome[1] - fraction[1] * ring_size[1]), lambda u, v: np.ones_like(u, dtype=bool), free_size=True)
    for what, found in (("face", face_found), ("ring", ring_found)):
        if found.error > ERROR_LIMIT:
            raise TabRenderError(f"the {what} of tab {art} does not look like {state} of this kit in {capture_path.name} (mean difference {found.error:.1f}, limit {ERROR_LIMIT}): another state, kit or size")
    circle = brass_circle(read(masters / "hardware.sheet_tab_ring.png"), RING_OPENING, RING_MASTER[0] / RING_UNITS[0])

    def units(point: tuple[float, float]) -> tuple[float, float]:
        return (point[0] - ox) / scale, (point[1] - oy) / scale

    def less(one: tuple[float, float], other: tuple[float, float]) -> tuple[float, float]:
        return one[0] - other[0], one[1] - other[1]

    def in_ring(x: float, y: float) -> tuple[float, float]:
        return units((ring_found.x + x / RING_MASTER[0] * ring_found.size[0], ring_found.y + y / RING_MASTER[1] * ring_found.size[1]))

    opening, middle = in_ring(circle[0], circle[1]), units((face_found.x + side / 2, face_found.y + side / 2))
    seen = centring_check.visible_dome(pngio.read(masters / f"plate.{name}.png"))
    row = {"art": art, "state": state, "size": f"{size[0]}x{size[1]}", "scale": scale, "opening_dome": less(opening, middle), "opening_socket": less(opening, socket), "dome_socket": less(middle, socket), "placement": less(in_ring(*RING_OPENING), socket),
           "plate_dome": None if seen is None else ((seen[0] / FACE_MASTER - 0.5) * TAB_UNITS, (seen[1] / FACE_MASTER - 0.5) * TAB_UNITS), "ring_size_units": (ring_found.size[0] / scale, ring_found.size[1] / scale),
           "face_error": face_found.error, "ring_error": ring_found.error, "sigma_units": max(face_found.sigma, ring_found.sigma) / scale}
    if original is not None:
        painted = brass_circle(read(original), socket, 1.0)
        row["opening_original"] = less(opening, painted[:2])
    return row


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("capture", type=Path)
    parser.add_argument("--masters", type=Path, required=True)
    parser.add_argument("--size", required=True)
    parser.add_argument("--tab", type=int, choices=sorted(TABS), action="append")
    parser.add_argument("--state", default="idle", choices=("idle", "hover", "pressed"))
    parser.add_argument("--kit", type=Path, help="the baked kit folder the picture was drawn with: the layers are registered on its textures (`measure_layers`)")
    parser.add_argument("--original", type=Path, help="with --kit: the original's window art 22 (census/frames/22-char_maint/f0.png), whose painted ring is read too")
    parser.add_argument("--json", type=Path)
    args = parser.parse_args(argv)
    width, height = (int(part) for part in args.size.split("x"))
    if args.original and not args.kit:
        parser.error("--original needs --kit")
    if args.kit:
        if args.size not in STEP:
            parser.error(f"--kit reads the verification sizes only: {', '.join(STEP)}")
        try:
            layered = [measure_layers(args.capture, args.masters, args.kit, (width, height), art, args.state, args.original) for art in (args.tab or sorted(TABS))]
        except TabRenderError as error:
            print(f"error: {error}", file=sys.stderr)
            return 2
        for row in layered:
            print(f"tab {row['art']} {row['state']:7} {row['size']}, units, +-{BOUND_UNITS} (original's ring +-{ORIGINAL_BOUND_UNITS}): " + "; ".join(f"{label} ({row[key][0]:+.3f}, {row[key][1]:+.3f})" for label, key in (
                ("opening - dome", "opening_dome"), ("opening - socket", "opening_socket"), ("dome - socket", "dome_socket"), ("placement", "placement"), ("opening - original's ring", "opening_original"), ("plate's visible dome", "plate_dome")) if row.get(key)) +
                f"; error face {row['face_error']:.1f} ring {row['ring_error']:.1f} sigma {row['sigma_units']:.4f}")
        if args.json:
            args.json.write_text(json.dumps(layered))
        return 0
    rows = [measure(args.capture, args.masters, (width, height), art, args.state) for art in (args.tab or sorted(TABS))]
    for row in rows:
        print(f"tab {row['art']} {row['state']:7} {row['size']}: ring opening - dome = ({row['offset_units'][0]:+.3f}, {row['offset_units'][1]:+.3f}) units = ({row['offset_px'][0]:+.2f}, {row['offset_px'][1]:+.2f}) px; "
              f"match error face {row['face_error']:.1f} ring {row['ring_error']:.1f}")
    if args.json:
        args.json.write_text(json.dumps(rows))
    return 0


if __name__ == "__main__":
    sys.exit(main())
