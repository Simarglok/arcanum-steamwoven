"""ARC-UI-4488: where the sheet tabs' dome and ring really stand in a game render (a screenshot of the kit smoke), by template matching.

    python3 -B tools/steamwoven_ui/tab_render_check.py CAPTURE.png --masters DIR --size 2560x1440 [--tab 34 | --all] [--state idle|hover|pressed] [--json OUT.json]

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). A capture is a screenshot of the viewer at a verification size with the kit's parts drawn (the kit smoke's `ARC_AREA_BAR_CAPTURE` pictures, a real render: the engine
places the window and the parts on whole device pixels, which a layout number cannot say). For each tab the face (plate, symbol and the overlay of the state, 39 units) and the ring (`hardware.sheet_tab_ring`, 55 x 53 units) are matched against
the picture: the master is sampled at the scale the part is drawn at and moved in quarter pixels, then in twentieths, around where the layout puts it; the score is the mean absolute difference over the part's own opaque pixels (the face inside the
ring's opening only, the ring's band only, so the layers hide nothing from each other). The result is the drawn rectangle of each part, from which the centre of the dome (the face's middle) and of the ring's opening (the circle fitted to the inner edge of
its brass, `SteamwovenKitTable.SheetTabRingOpeningX/Y`) in device px follow; their difference in original units is the number the TRD asks for (at most 0.05 unit, or half a device pixel, the pixel grid's residual). Local files only.
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

TABS = {34: ("char_common_skills", 527.0, 11.0), 35: ("char_tech_skills", 595.0, 11.0), 36: ("char_spells_skills", 663.0, 11.0)}
SOCKET_SHIFT = (0.5, 0.0)          # the dome's centre minus the art's middle, original units (SteamwovenKitTable.SheetTabRings)
TAB_UNITS = 39.0
GLYPH_SHIFT = (-0.33, -0.28)       # units: the glyph's shift from the face's corner (SteamwovenKitTable.SheetTabGlyphShiftX/Y)
RING_UNITS = (55.0, 53.0)
RING_OPENING = (98.62, 96.41)      # master px in the 198 x 192 ring (SteamwovenKitTable.SheetTabRingOpeningX/Y)
RING_MASTER = (198, 192)
FACE_MASTER = 138
FACE_RADIUS = 17.0                 # units: the part of the face inside the ring's opening that the ring hides nothing of


@dataclass(frozen=True)
class Found:
    x: float
    y: float
    error: float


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


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("capture", type=Path)
    parser.add_argument("--masters", type=Path, required=True)
    parser.add_argument("--size", required=True)
    parser.add_argument("--tab", type=int, choices=sorted(TABS), action="append")
    parser.add_argument("--state", default="idle", choices=("idle", "hover", "pressed"))
    parser.add_argument("--json", type=Path)
    args = parser.parse_args(argv)
    width, height = (int(part) for part in args.size.split("x"))
    rows = [measure(args.capture, args.masters, (width, height), art, args.state) for art in (args.tab or sorted(TABS))]
    for row in rows:
        print(f"tab {row['art']} {row['state']:7} {row['size']}: ring opening - dome = ({row['offset_units'][0]:+.3f}, {row['offset_units'][1]:+.3f}) units = ({row['offset_px'][0]:+.2f}, {row['offset_px'][1]:+.2f}) px; "
              f"match error face {row['face_error']:.1f} ring {row['ring_error']:.1f}")
    if args.json:
        args.json.write_text(json.dumps(rows))
    return 0


if __name__ == "__main__":
    sys.exit(main())
