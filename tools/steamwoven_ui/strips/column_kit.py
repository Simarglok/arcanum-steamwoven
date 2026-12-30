"""ARC-UI-5836: the housings of the health and the fatigue column (`hardware.hud_vial`, `hardware.hud_vial_r`) from the original's own pictures of them (art 184).

    python3 -B tools/steamwoven_ui/strips/column_kit.py --out DIR [--local-root DIR]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). In the original the two are the same column, lit from the upper left both times, not mirrored: 739 units apart, each with
nozzles of its own (health: two at the right, one low at the left; fatigue: one at the left, two at the right).

- outline and fine detail: one Codex picture (batch ARC-UI-5836-columns, pinned by hash) drawn over the original's pixels at the original's places;
- light and colour: the picture is relit until, brought down to the original's size, it has the original's light: hot glints at the left, the dark shade right of the middle, the dark upper
  nozzle of the fatigue column;
- glass: not from the picture. It is the original's own: its strip's wood seen through it, its grey light band and its dark right side, enlarged as the board's wood is.

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.strips import bottom_strip_build as bs, top_strip_build as ts  # noqa: E402

PICTURE = "outbox/ARC-UI-5836-columns/columns.png"
PICTURE_SHA = "097def248353a9c897d1392db3a10b52a38da4623169d9811d33f540937bccb6"
SHEET = (128, 160)                                    # units: the sheet that was drawn over
K = 3.6                                               # master px per unit
PART = (204, 558)                                     # px: the part's canvas
# part -> (the part's corner on the strip in px, the strip's x where the column's own x 0 lies, the column's x 0 on the sheet), units but for the corner
COLUMNS = {"hardware.hud_vial": ((0, 6), 0, 2), "hardware.hud_vial_r": ((2664, 6), 739, 66)}
SHEET_TOP = 2                                         # units: the strip's y 0 on the sheet
GLASS = (14, 31, 42, 119)                             # units, in the column's own place
GLASS_FIBRE = 0.35                                    # behind glass the wood's fibre is fainter
RELIGHT = ((2.2, 2), (1.1, 3), (0.7, 2))              # softness in units and passes
GAIN = (0.25, 3.5)
RAILS, RAIL_ROWS = ((9.5, 14), (42, 48)), (32, 117)    # units: the columns beside the glass, whose light is the original's column by column


def keyed(picture: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """(colour without the magenta ground, cover 0..1)."""
    red, green, blue = (picture[..., c] for c in range(3))
    magenta = np.clip((np.minimum(red, blue) - green) / 255, 0, 1)
    cover = np.clip((0.86 - magenta) / 0.72, 0, 1)
    solid = cover > 0.98
    rows, columns = ndi.distance_transform_edt(~ndi.binary_erosion(solid, iterations=2), return_distances=False, return_indices=True)
    colour = np.where(ndi.binary_erosion(solid, iterations=2)[..., None], picture, picture[rows, columns])     # the rim takes the metal's colour, not the ground's
    return colour, cover


def cut(image: np.ndarray, corner: tuple[float, float], size: tuple[int, int]) -> np.ndarray:
    """A piece of the sheet's picture, its corner in the sheet's units, at the master's size."""
    kx, ky = image.shape[1] / SHEET[0], image.shape[0] / SHEET[1]
    planes = image[..., None] if image.ndim == 2 else image
    box = (corner[0] * kx, corner[1] * ky, (corner[0] + size[0] / K) * kx, (corner[1] + size[1] / K) * ky)
    pad = 40                                          # the right column's canvas reaches past the sheet by less than a unit
    out = []
    for c in range(planes.shape[2]):
        plane = Image.fromarray(np.pad(planes[..., c], pad, mode="edge").astype(np.float32), "F")
        out.append(np.asarray(plane.resize(size, Image.LANCZOS, box=tuple(v + pad for v in box)), float))
    return out[0] if image.ndim == 2 else np.dstack(out)


def relit(colour: np.ndarray, cover: np.ndarray, aim: np.ndarray, seen: np.ndarray) -> np.ndarray:
    """The drawn part under the original's light. `aim` is the original on the part's canvas (each pixel a block), `seen` where it shows the part."""
    out = np.clip(colour, 0, 255)
    both = np.minimum(cover, seen)
    for soft, passes in RELIGHT:
        weight = ndi.gaussian_filter(both, soft * K)
        want = np.dstack([ndi.gaussian_filter(aim[..., c] * both, soft * K) for c in range(3)])
        for _ in range(passes):
            have = np.dstack([ndi.gaussian_filter(out[..., c] * both, soft * K) for c in range(3)])
            gain = np.where((weight > 0.02)[..., None], (want + 2 * weight[..., None]) / (have + 2 * weight[..., None] + 1e-9), 1)
            out = np.clip(out * np.clip(gain, *GAIN), 0, 255)
    return out


def housing(picture: np.ndarray, board: np.ndarray, art: np.ndarray, glass: np.ndarray, part: str) -> np.ndarray:
    (left, top), strip_x, sheet_x = COLUMNS[part]
    colour, cover = keyed(picture)
    corner = (left / K - strip_x + sheet_x, top / K + SHEET_TOP)
    drawn, alpha = np.clip(cut(colour, corner, PART), 0, 255), np.clip(cut(cover, corner, PART), 0, 1)
    ux, uy = (np.arange(PART[0]) + 0.5 + left) / K, (np.arange(PART[1]) + 0.5 + top) / K
    xs, ys = np.minimum(ux.astype(int), bs.UNITS[0] - 1), np.minimum(uy.astype(int), bs.UNITS[1] - 1)
    aim = art[np.ix_(ys, xs)]
    bare = board[np.ix_(ys, xs)]
    seen = np.clip((np.abs(aim - bare).max(2) - 6) / 8, 0, 1)            # where the original shows the column, not the strip's wood
    inner = ndi.gaussian_filter(alpha, 4) > 0.9
    out = relit(drawn, alpha, aim, np.maximum(seen, inner))
    x0, y0, x1, y1 = GLASS
    x0, x1 = x0 + strip_x, x1 + strip_x
    for a, b in RAILS:
        rows, columns = (uy > RAIL_ROWS[0]) & (uy < RAIL_ROWS[1]), (ux > a + strip_x) & (ux < b + strip_x)
        at = np.ix_(rows, columns)
        both = np.minimum(alpha, np.maximum(seen, inner))[at][..., None] + 1e-6
        want, have = (ndi.gaussian_filter(v[at] * both, (1.2 * K, 0.4, 0)) / ndi.gaussian_filter(both, (1.2 * K, 0.4, 0)) for v in (aim, out))
        out[at] = np.clip(out[at] * np.clip((want + 2) / (have + 2), *GAIN), 0, 255)
    # No colour the original has not there: a channel's gain may not turn a dark groove blue or green.
    near = np.dstack([ndi.gaussian_filter(aim[..., c], 1.0 * K) for c in range(3)]) + 2
    for c in (1, 2):
        out[..., c] = np.minimum(out[..., c], (out[..., 0] + 2) * near[..., c] / near[..., 0] * 1.08 + 2)

    def lit(v, a, b):
        return np.clip((v - a) * K + 0.5, 0, 1) * np.clip((b - v) * K + 0.5, 0, 1)

    share = (lit(uy, y0, y1)[:, None] * lit(ux, x0, x1)[None])[..., None]
    out = out * (1 - share) + glass * share
    picture = np.rint(np.dstack((out, alpha * 255))).clip(0, 255).astype(np.uint8)
    picture[picture[..., 3] == 0] = 0
    return picture


def glass_plane(art: np.ndarray, fine: np.ndarray, part: str) -> np.ndarray:
    """The original's glass with the wood behind it, on the part's canvas."""
    (left, top), strip_x, _ = COLUMNS[part]
    x0, y0, x1, y1 = GLASS
    known = bs.box(x0 + strip_x, y0, x1 + strip_x, y1)
    # The band of light is one profile down the whole glass; only what is left when it is taken out is wood.
    pane = art[y0:y1, x0 + strip_x:x1 + strip_x]
    band = np.median(pane, axis=0)
    shade = band @ ts.LUMA
    level = np.median(shade)
    wood = art.copy()
    wood[y0:y1, x0 + strip_x:x1 + strip_x] = pane / np.maximum(shade, 8)[:, None] * level
    at_x = np.clip((np.arange(bs.SIZE[0]) + 0.5) / bs.KX - 0.5 - (x0 + strip_x), 0, x1 - x0 - 1)
    whole = bs.enlarge(wood, known, fine * GLASS_FIBRE) / level * np.interp(at_x, np.arange(x1 - x0), np.maximum(shade, 8))[None, :, None]
    x = (np.arange(PART[0]) + 0.5 + left) / K * bs.KX - 0.5
    y = (np.arange(PART[1]) + 0.5 + top) / K * bs.KY - 0.5
    at = np.meshgrid(y, x, indexing="ij")
    return np.dstack([ndi.map_coordinates(whole[..., c], at, order=1, mode="nearest") for c in range(3)])


def build(local_root: Path, out: Path) -> dict:
    source, drawn = local_root / PICTURE, local_root / ts.WOOD
    for path, digest in ((source, PICTURE_SHA), (drawn, ts.WOOD_SHA)):
        if not path.is_file() or ts.sha256(path) != digest:
            raise bs.StripError(f"{path} is not the picture this rule was measured on")
    picture = np.asarray(Image.open(source).convert("RGB"), float)
    art = bs.original(local_root)[..., :3]
    fine = bs.even_fibre(bs.fine_wood(drawn))
    path = out / "board.intbotom.png"
    if not path.is_file():
        raise bs.StripError(f"no {path}: run bottom_strip_build.py with the same --out first")
    board = np.asarray(Image.open(path).convert("RGB").resize(bs.UNITS, Image.BOX), float)
    files = {}
    for part in COLUMNS:
        Image.fromarray(housing(picture, board, art, glass_plane(art, fine, part), part), "RGBA").save(out / f"{part}.png")
        files[part] = ts.sha256(out / f"{part}.png")
    return {"tool": "column_kit.py", "files": files}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True, help="the folder that holds the new board.intbotom.png")
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    record = build(args.local_root, args.out)
    (args.out / "columns.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    print(f"COLUMNS {len(record['files'])} parts in {args.out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
