"""ARC-UI-5981: the four small olive plates: minus and plus of the quantity pane (arts 804, 805) and the follower page arrows (827, 828).

    PY -B tools/steamwoven_ui/inventory/olive_plate.py build --out DIR [--local-root DIR] [--scale master|pack]     # PY: the private venv of schematic.py (numpy, scipy, Pillow)
    PY -B tools/steamwoven_ui/inventory/olive_plate.py compare DIR [--local-root DIR]

`build` writes the twelve plates (idle, `_pressed`, `_hover`) at the kit's master size into DIR, a folder of the ignored local root; the empty `glyph.` layers stay those of `small_kit.py`.
`--scale pack` writes them at the HD pack's 4 px a unit instead, for a preview through a copy of the pack: the quantity pane draws 804 and 805 from the pack, not yet from the kit.
`compare` prints every plate, brought down to the original's cells, beside the original: the face, the four edges and the sign, and the sign's centre.

A plate is plain and raised: a light line one unit wide at the left and top, a dark one at the right and bottom, no pins. Pressed it is sunk: the original's shadow bands at the left and top, no light line.
The colours of face and edges are the original's own, read broadly along each edge; the grain of the metal is that of the Codex sheet `ol` (#3323), read from its bare plate.
The plus and minus lie in the metal: a dark wall at the upper left, a lit lip at the lower right. The triangles are the original's flat paint (`small_kit.fit_wedge`); at rest the grain shows through a little.

No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass, replace
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

SAMPLES = 8                                      # each pixel is the mean of 8 x 8 points: even edges
SHEET = "small-sheets/ol.png"
GRAIN_BOX = (76, 252, 510, 412)                  # px of the sheet: bare plate under the minus sign, no pin and no bevel in it
GRAIN_SCALE = 13.3                               # sheet px a unit
GRAIN_BROAD = 7.0                                # px of the plate: light and dark broader than this is left out of the grain
SOFT = 0.22                                      # units: half the width over which an edge line ends
CORNER = 0.9                                     # units: the radius of the plate's corners
STATES = {"": 0, "_pressed": 1, "_hover": 2}
DARK = (3.0, 3.0, 0.0)                           # beyond a rounded corner


@dataclass(frozen=True)
class Plate:
    name: str
    folder: str
    units: tuple[int, int]
    master: tuple[int, int]
    bars: tuple                                  # the sign's bars at rest: x0, y0, x1, y1 in units; () = the triangle of the original's frame
    bands: tuple[int, ...]                       # pressed: how far, in units, each shadow band at the left and top reaches


# the signs keep the kit's size (#3323: 5.96 x 1.1 and 5.4 x 5.3); their centre is the original's, (6.5, 4.5)
MINUS = ((3.52, 3.95, 9.48, 5.05),)
PLUS = ((3.8, 3.95, 9.2, 5.05), (5.95, 1.8, 7.05, 7.2))
PLATES = (
    Plate("oldchar_minus", "804-OldChar_Minus", (13, 10), (48, 36), MINUS, (3,)),
    Plate("oldchar_plus", "805-OldChar_Plus", (13, 10), (48, 36), PLUS, (3,)),
    Plate("followercycleleft", "827-FollowerCycleLeft", (12, 19), (42, 66), (), (1, 2)),
    Plate("followercycleright", "828-FollowerCycleRight", (12, 19), (42, 66), (), (1, 2)),
)


def points(p: Plate):
    """The sample points of a plate, in units."""
    x = (np.arange(p.master[0] * SAMPLES) + 0.5) * p.units[0] / (p.master[0] * SAMPLES)
    y = (np.arange(p.master[1] * SAMPLES) + 0.5) * p.units[1] / (p.master[1] * SAMPLES)
    return np.meshgrid(x, y)


def reduced(plane: np.ndarray) -> np.ndarray:
    h, w = plane.shape[0] // SAMPLES, plane.shape[1] // SAMPLES
    return plane.reshape(h, SAMPLES, w, SAMPLES, -1).mean((1, 3))


def ramp(value: np.ndarray) -> np.ndarray:
    """1 where `value` (units) is well above 0, 0 well below, a soft step between."""
    t = np.clip(value / (2 * SOFT) + 0.5, 0, 1)
    return t * t * (3 - 2 * t)


def lit_cells(art: np.ndarray, p: Plate) -> np.ndarray:
    """The original's cells of the sign: red for a triangle, grey or white for plus and minus (the plate is olive)."""
    if p.bars:
        return art.min(-1) >= 90
    return art[..., 0] - art[..., 1] >= 40


def grain(sheet: np.ndarray, p: Plate) -> np.ndarray:
    """The metal's fine light and dark as a factor round 1, at the master size; turned over its diagonal for a tall plate, so its light stays at the upper left."""
    x0, y0, x1, y1 = GRAIN_BOX
    luma = sheet[y0:y1, x0:x1].mean(-1)
    if p.master[1] > p.master[0]:
        luma = luma.T
    w, h = (round(v * GRAIN_SCALE) for v in p.units)
    if luma.shape[0] < h or luma.shape[1] < w:
        raise ValueError(f"the bare plate of the sheet is smaller than {w} x {h}")
    small = np.asarray(Image.fromarray(luma[:h, :w].astype(np.float32), "F").resize(p.master, Image.LANCZOS)).astype(float)
    return np.clip(small / ndi.gaussian_filter(small, GRAIN_BROAD, mode="nearest"), 0.6, 1.6)


def along(line: np.ndarray, at: np.ndarray, sigma: float) -> np.ndarray:
    """The original's colours along one edge, read broadly, at the positions `at` (units)."""
    soft = ndi.gaussian_filter1d(line, sigma, axis=0, mode="nearest")
    middle = np.arange(len(line)) + 0.5
    return np.stack([np.interp(at, middle, soft[:, c]) for c in range(3)], -1)


def face_rows(art: np.ndarray, p: Plate, first: int) -> np.ndarray:
    """The face's colour of every row: the median of its cells beside the sign, its shadow and the bands."""
    away = ndi.binary_dilation(lit_cells(art, p), np.ones((3, 3), bool), iterations=1)
    keep = np.zeros(away.shape, bool)
    keep[first:-1, first:-1] = ~away[first:-1, first:-1]
    rows = [np.median(art[y][keep[y]], 0) if keep[y].any() else None for y in range(len(art))]
    known = [y for y, r in enumerate(rows) if r is not None]
    return np.array([rows[min(known, key=lambda k: abs(k - y))] for y in range(len(art))])


def ground(art: np.ndarray, p: Plate, state: str) -> np.ndarray:
    """The bare plate at the sample points, without its grain."""
    xx, yy = points(p)
    w, h = p.units
    near = np.minimum(xx, yy)                    # how far from the left or top edge
    pressed = state == "_pressed"
    out = along(face_rows(art, p, p.bands[-1] if pressed else 1), yy, 1.5)
    if pressed:
        for depth in reversed(p.bands):          # the innermost first, a darker one over it
            cells = np.concatenate([art[depth - 1, depth:-1], art[depth:-1, depth - 1]])
            out += (np.median(cells, 0) - out) * ramp(depth - near)[..., None]
    else:
        top, left = along(art[0, 1:-1], xx - 1, 0.8), along(art[1:-1, 0], yy - 1, 0.8)
        # the two lines meet at the corner's diagonal
        line = left + (top - left) * ramp(xx - yy)[..., None]
        out += (line - out) * ramp(1.0 - near)[..., None]
    bottom, right = along(art[-1, 1:-1], xx - 1, 0.8), along(art[1:-1, -1], yy - 1, 0.8)
    far = np.minimum(w - xx, h - yy)
    line = right + (bottom - right) * ramp((w - xx) - (h - yy))[..., None]
    out += (line - out) * ramp(1.0 - far)[..., None]
    if pressed and len(p.bands) > 1:             # the arrows' outer band runs the full length of the top and the left: it lies over the ends of the dark lines
        out += (np.median(np.concatenate([art[0], art[:, 0]]), 0) - out) * ramp(p.bands[0] - near)[..., None]
    # the corners are round
    dx, dy = np.maximum(CORNER - np.minimum(xx, w - xx), 0), np.maximum(CORNER - np.minimum(yy, h - yy), 0)
    return out + (np.array(DARK) - out) * (np.hypot(dx, dy) > CORNER)[..., None]


def bar_cover(bars, p: Plate, dx: float = 0.0, dy: float = 0.0) -> np.ndarray:
    xx, yy = points(p)
    held = np.zeros(xx.shape, bool)
    for x0, y0, x1, y1 in bars:
        held |= (xx >= x0 + dx) & (xx < x1 + dx) & (yy >= y0 + dy) & (yy < y1 + dy)
    return reduced(held.astype(float))[..., 0]


def barred(plate: np.ndarray, art: np.ndarray, p: Plate, state: str) -> np.ndarray:
    """The plus or minus in the metal: the dark wall above and left of it, the lit lip below and right, then the sign in the original's colour."""
    down = 1.0 if state == "_pressed" else 0.0   # the original's pressed sign is one cell lower
    px = p.master[0] / p.units[0]
    cells = lit_cells(art, p)
    lip_cells = ndi.binary_dilation(cells, np.array([[0, 0, 0], [0, 1, 1], [0, 1, 1]], bool)) & ~cells
    lip_colour = np.percentile(art[lip_cells], 75, axis=0)
    wall_colour = art[1:-1, 1:-1].reshape(-1, 3).min(0)
    cover = bar_cover(p.bars, p, 0, down)
    lip = np.maximum(ndi.gaussian_filter(bar_cover(p.bars, p, 0.75, down + 0.75), 0.22 * px) - cover, 0)
    # the wall's shade, full beside the sign, gone one unit from it
    wall = np.maximum(ndi.gaussian_filter(np.maximum(bar_cover(p.bars, p, -0.55, down - 0.8), bar_cover(p.bars, p, 0.2, down - 0.8)), 0.24 * px) - cover, 0)
    plate = plate + (lip_colour - plate) * np.clip(lip, 0, 1)[..., None]
    plate = plate + (wall_colour - plate) * np.clip(wall * (1 - lip), 0, 1)[..., None]
    return plate + (np.median(art[cells], 0) - plate) * cover[..., None]


def wedged(plate: np.ndarray, art: np.ndarray, p: Plate, texture: np.ndarray, state: str) -> np.ndarray:
    """The triangle of the frame, straight-edged (the kit's own fit), as paint on the metal."""
    from tools.steamwoven_ui.controls import small_kit
    rgba = np.dstack([art, np.full(art.shape[:2], 255.0)]).astype(np.uint8)
    layer = small_kit.wedge_layer(small_kit.fit_wedge(small_kit.Image(*p.units, bytearray(rgba.tobytes()))), p.units, p.master)
    data = np.frombuffer(bytes(layer.data), np.uint8).reshape(p.master[1], p.master[0], 4).astype(float)
    colour = np.median(art[lit_cells(art, p)], 0)
    paint = colour * (1 + (texture - 1) * (0.6 if state == "" else 0.0))[..., None]
    return plate + (paint - plate) * (data[..., 3:] / 255)


def drawn(art: np.ndarray, p: Plate, state: str, sheet: np.ndarray) -> np.ndarray:
    """One plate, RGB."""
    texture = grain(sheet, p)
    plate = reduced(ground(art, p, state)) * texture[..., None]
    plate = barred(plate, art, p, state) if p.bars else wedged(plate, art, p, texture, state)
    return np.clip(np.rint(plate), 0, 255).astype(np.uint8)


def art_frame(root: Path, p: Plate, state: str) -> np.ndarray:
    return np.asarray(Image.open(root / "census" / "frames" / p.folder / f"f{STATES[state]}.png").convert("RGB")).astype(float)


def compose(root: Path, scale: str = "master") -> dict[str, np.ndarray]:
    plates = PLATES if scale == "master" else [replace(p, master=(p.units[0] * 4, p.units[1] * 4)) for p in PLATES]
    sheet = np.asarray(Image.open(root / SHEET).convert("RGB")).astype(float)
    return {f"plate.{p.name}{state}": drawn(art_frame(root, p, state), p, state, sheet) for p in plates for state in STATES}


def differences(image: np.ndarray, art: np.ndarray, p: Plate, state: str) -> dict:
    """The plate at the original's cells beside the original: mean colours of its regions (original, plate) and the centre of the sign (original, plate; units)."""
    small = np.asarray(Image.fromarray(image).resize(p.units, Image.BOX)).astype(float)
    cells = lit_cells(art, p)
    face = ~ndi.binary_dilation(cells, np.ones((3, 3), bool))
    first = p.bands[-1] if state == "_pressed" else 1
    face[:first], face[-1:], face[:, :first], face[:, -1:] = False, False, False, False
    parts = {"top": np.s_[0, 2:-2], "left": np.s_[2:-2, 0], "bottom": np.s_[-1, 2:-2], "right": np.s_[2:-2, -1], "face": face}
    out = {name: tuple(np.rint(a[at].reshape(-1, 3).mean(0)).astype(int).tolist() for a in (art, small)) for name, at in parts.items()}

    def centre(a: np.ndarray, kind: np.ndarray) -> tuple[float, float]:
        yy, xx = np.nonzero(kind)
        return tuple(round(float((v + 0.5).mean()) * p.units[i] / a.shape[1 - i], 2) for i, v in enumerate((xx, yy)))
    own = image.astype(float)
    out["sign"] = tuple(np.rint(np.median(a[k], 0)).astype(int).tolist() for a, k in ((art, cells), (own, lit_cells(own, p))))
    out["centre"] = (centre(art, cells), centre(own, lit_cells(own, p)))
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("command", choices=("build", "compare"))
    parser.add_argument("folder", nargs="?", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--local-root", type=Path)
    parser.add_argument("--scale", choices=("master", "pack"), default="master")
    args = parser.parse_args(argv)
    root = args.local_root or prompt_library.default_local_root()
    folder = args.out or args.folder
    if folder is None:
        parser.error("a folder is needed (build --out DIR, or compare DIR)")
    if args.command == "build":
        if root.resolve() not in folder.resolve().parents:
            parser.error(f"--out must lie in the ignored {root}")
        folder.mkdir(parents=True, exist_ok=True)
        for ident, image in compose(root, args.scale).items():
            Image.fromarray(image).convert("RGBA").save(folder / f"{ident}.png")
            print(ident, image.shape[1], image.shape[0])
        return 0
    for p in PLATES:
        for state in STATES:
            image = np.asarray(Image.open(folder / f"plate.{p.name}{state}.png").convert("RGB"))
            print(f"{p.name}{state}", differences(image, art_frame(root, p, state), p, state))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
