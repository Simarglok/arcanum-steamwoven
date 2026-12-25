"""ARC-UI-5674: the world map's lower brass cover `hardware.nav_cvr` (art 217), the upper half of the bracket whose lower half is in `backdrop.mapmain`.

    python3 -B tools/steamwoven_ui/map_cover.py build [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/map_cover.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, `hardware.nav_cvr.png` (744 x 126 px, 3.6 px a unit, its corner at the art's place (294, 341) of the window) and `cover.json`.

Both halves are one piece of metal: the brass is the HD pack's frame of art 138 (never the pack's own frame of art 217, which is other brass with a pale band over its lowest rows), at the same move (`map_backdrop.BRACKET_MOVE`) and brought to the original's light by the same rule (`map_backdrop.followed`). The outline is geometry fitted to art 217's own (`COLLAR`, `SHOULDER`, `CAPS`), because the pack's is ragged there: brass just inside the outline runs out to it, and the edge itself takes the art's own colours (`map_backdrop.edge_paint`). At the lowest units the light goes over into the lower half's, so nothing changes at row 376. Art 217 casts no shadow on the map, so the part has none.

No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import family_backdrop as fb  # noqa: E402
import map_backdrop as mb  # noqa: E402
import reading_backdrop as rb  # noqa: E402

IDENT = "hardware.nav_cvr"
ART = "217-Nav_Cvr"
AT = (294, 341)                                  # AreaWorldMapArtLayout.CoverAt
ART_SIZE = (207, 35)                             # units
SIZE = (744, 126)                                # the master, px (207 units on the kit's 6 px grid)
SAMPLES = 4                                      # each master pixel is the mean of 4 x 4 points of the outline
# The outline, window units, fitted to art 217's coverage (least error of the whole mask).
COLLAR = (397.02, 369.66, 28.36)                 # the dark collar behind the ring
HOLE = (mb.BRACKET_HOLE[0] + mb.BRACKET_MOVE[0], mb.BRACKET_HOLE[1] + mb.BRACKET_MOVE[1], mb.BRACKET_HOLE[2])   # the lower half's opening; the fit gave (397.50, 369.59), 20.5
SHOULDER = (333.56, 350.97, 461.2, 400.0, 18.06, 10.59)      # the plate behind: box and the corner's two radii
CAPS = ((297.98, 359.94, 364.14, 391.5, 15.5, 15.5), (429.44, 359.94, 496.41, 391.5, 15.5, 15.5))
# Where the pack's brass is clean (its own units): the same shapes, this far inside its ragged outline.
INSIDE = 0.9
DEEP = (3.6, 3.0, 1.3)                          # units: how deep from the outline the edge is painted in the art's own colours: the plate behind, the collar, the capsules
EDGE = (0.7, 0.24, 1.8)                     # units: how softly that ends, and the reach of each colour across and along the edge
RAGGED = 0.45                                    # units: the art's pixels nearer the outline than this are mixed with an old map
GRAIN = 0.035                                    # the edge's grain, the share of its light
SMOOTH = (1.0, 0.45)                             # the plate behind is smooth in the art: of the pack's detail finer than this (units) there stays this share
LIT = (150.0, 60.0, 0.45, 3)                     # the highlights: from this light of the art's on they are brought to the art's own, whole after so much more; the correction's softness, units; its rounds
JOIN = 5.0                                       # units above row 376 over which the light goes over into the lower half's


def rounded(xx: np.ndarray, yy: np.ndarray, box) -> np.ndarray:
    """Inside a box whose corners are quarter ellipses."""
    x0, y0, x1, y1, rx, ry = box
    dx, dy = xx - np.clip(xx, x0 + rx, x1 - rx), yy - np.clip(yy, y0 + ry, y1 - ry)
    return (dx / rx) ** 2 + (dy / ry) ** 2 <= 1


def outline(xx: np.ndarray, yy: np.ndarray, grow: float = 0.0) -> np.ndarray:
    """The whole bracket's outline, without its opening; `grow` moves every edge out by so many units."""
    def wider(box):
        x0, y0, x1, y1, rx, ry = box
        return (x0 - grow, y0 - grow, x1 + grow, y1 + grow, rx + grow, ry + grow)
    inside = np.hypot(xx - COLLAR[0], yy - COLLAR[1]) <= COLLAR[2] + grow
    for box in (SHOULDER, *CAPS):
        inside |= rounded(xx, yy, wider(box))
    return inside & (np.hypot(xx - HOLE[0], yy - HOLE[1]) > HOLE[2] - grow)


def window_cover() -> tuple[np.ndarray, np.ndarray]:
    """The outline's coverage over the window plane (2880 x 1440 px) and each pixel's depth inside its outer edge, units."""
    height, width = mb.ss.ZONE[1], mb.ss.ZONE[0]
    out, depth = np.zeros((height, width)), np.zeros((height, width))
    x0, x1, y0, y1 = 285 * 18 // 5, 510 * 18 // 5, 336 * 18 // 5, 1420
    axis = [(np.arange((b - a) * SAMPLES) + 0.5) / SAMPLES / mb.K + a / mb.K for a, b in ((x0, x1), (y0, y1))]
    xx, yy = np.meshgrid(*axis)

    def small(plane):
        return plane.reshape(y1 - y0, SAMPLES, x1 - x0, SAMPLES).mean((1, 3))
    inside = outline(xx, yy)
    out[y0:y1, x0:x1] = small(inside)
    filled = inside | (np.hypot(xx - HOLE[0], yy - HOLE[1]) <= HOLE[2] + 0.1)
    depth[y0:y1, x0:x1] = small(ndi.distance_transform_edt(filled) / SAMPLES / mb.K)
    return out, depth


def clean(shape: tuple[int, int], x0: int, y0: int) -> np.ndarray:
    """Where the pack's frame shows brass alone: inside its ring, its two capsules, the plate."""
    yy, xx = (np.mgrid[0:shape[0], 0:shape[1]] + 0.5) / mb.PACK_K
    xx, yy = xx + x0 / mb.PACK_K, yy + y0 / mb.PACK_K
    dx, dy = mb.BRACKET_MOVE
    x, y, r = mb.BRACKET_RING
    out = np.hypot(xx - x, yy - y) <= r - INSIDE / 2
    for cap in mb.BRACKET_CAPS:
        out |= rounded(xx, yy, (cap[0] + INSIDE, cap[1] + INSIDE, cap[2] - INSIDE, cap[3] - INSIDE, 15.5 - INSIDE, 15.5 - INSIDE))
    a, b, c, d, rx, ry = SHOULDER
    out |= rounded(xx + dx, yy + dy, (a + INSIDE, b + INSIDE, c - INSIDE, d, rx - INSIDE, ry - INSIDE)) & (yy < 388)
    return out & mb.ring_whole(shape, x0, y0)


def target(frame_art: np.ndarray, cover_art: np.ndarray, depth: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """What the original shows there, art 217 over art 138; the pixels that are metal well inside the outline (its rim is mixed with a map that is no longer there); each pixel's depth."""
    out = frame_art.copy()
    x, y = AT
    held = cover_art[..., 3] > 0
    out[y:y + ART_SIZE[1], x:x + ART_SIZE[0]][held] = cover_art[..., :3][held]
    yy, xx = np.mgrid[0:mb.UNITS[1], 0:mb.UNITS[0]] + 0.5
    deep = np.asarray(Image.fromarray(depth.astype(np.float32), "F").resize(mb.UNITS, Image.BOX), float)
    solid = (deep > RAGGED) & (np.hypot(xx - HOLE[0], yy - HOLE[1]) > HOLE[2] + 0.4) & (yy < 390)
    return out, solid, deep


def compose(frame: np.ndarray, frame_art: np.ndarray, cover_art: np.ndarray) -> np.ndarray:
    """The cover's master, RGBA 0 to 255. `frame` the pack's 3200 x 1600 RGBA of art 138, the arts at their own size (`cover_art` RGBA)."""
    part, x0, y0 = mb.crop(frame[..., :3], mb.BRACKET)
    painted = mb.run_out(mb.healed(part), clean(part.shape[:2], x0, y0).astype(float))
    here = mb.Place(mb.BRACKET, mb.BRACKET[:2], (mb.BRACKET[0] + mb.BRACKET_MOVE[0], mb.BRACKET[1] + mb.BRACKET_MOVE[1]), (1.0, 1.0))
    laid = mb.lay(painted, np.ones(part.shape[:2]), x0, y0, here)[..., :3]
    cover, depth = window_cover()
    laid = smoothed(laid)
    laid = np.dstack([laid * cover[..., None], cover])
    wanted, solid, deep = target(frame_art, cover_art, depth)
    whole = mb.followed(laid, wanted, solid, mb.BRACKET_SOFT)
    whole = joined(whole, laid, frame_art)

    # The outline's edge: the art's own light and colours along it, in place of the pack's, whose edge lies elsewhere and is ragged.
    soft, across, along = EDGE
    yy, xx = (np.mgrid[0:cover.shape[0], 0:cover.shape[1]] + 0.5) / mb.K
    on_cap = np.logical_or.reduce([rounded(xx, yy, box) for box in CAPS])
    reach = np.where(on_cap, DEEP[2], np.where(np.hypot(xx - COLLAR[0], yy - COLLAR[1]) <= COLLAR[2], DEEP[1], DEEP[0]))
    band = np.clip((reach - depth) / soft + 0.5, 0, 1) * (cover > 0)
    band[round(mb.VIEW[3] * mb.K) + 4:] = 0
    edge = mb.edge_paint(wanted, solid, deep, depth, band > 0, across, along)
    noise = ndi.gaussian_filter(np.random.default_rng(5674).normal(size=cover.shape), 0.8)
    edge = np.clip(edge * (1 + GRAIN * noise / noise.std())[..., None], 0, 255) * cover[..., None]
    whole[..., :3] = whole[..., :3] * (1 - band[..., None]) + edge * band[..., None]
    whole = highlighted(whole, wanted, solid)
    rim = mb.rim_layer(wanted, *HOLE, above=True)
    pins = mb.pin_layer(wanted)
    for layer in (rim, pins):
        whole = whole * (1 - layer[..., 3:]) + layer
    return cut(whole, AT[0] * mb.K, AT[1] * mb.K)


def highlighted(whole: np.ndarray, wanted: np.ndarray, solid: np.ndarray) -> np.ndarray:
    """The bright glints of the ring and the capsules as light as the art's: what is missing at the art's size is added, softened, where the art is bright."""
    start, span, soft, rounds = LIT
    share = np.clip((wanted @ mb.LUMA - start) / span, 0, 1) * solid
    rows = (np.arange(whole.shape[0]) + 0.5) / mb.K
    fade = np.clip((mb.VIEW[3] - rows) / JOIN, 0, 1)[:, None]
    out = whole.copy()
    for _ in range(rounds):
        for c in range(3):
            now = np.asarray(Image.fromarray(out[..., c].astype(np.float32), "F").resize(mb.UNITS, Image.BOX), float)
            miss = Image.fromarray(((wanted[..., c] - now) * share).astype(np.float32), "F").resize(mb.ss.ZONE, Image.BICUBIC)
            out[..., c] = np.clip(out[..., c] + ndi.gaussian_filter(np.asarray(miss, float), soft * mb.K) * fade * whole[..., 3], 0, 255 * whole[..., 3])
    return out


def smoothed(laid: np.ndarray) -> np.ndarray:
    """The plate behind the capsules without the pack's scratches, which the art does not have."""
    yy, xx = (np.mgrid[0:laid.shape[0], 0:laid.shape[1]] + 0.5) / mb.K
    plate = rounded(xx, yy, SHOULDER) & (np.hypot(xx - COLLAR[0], yy - COLLAR[1]) > COLLAR[2] + 0.5) & (yy < mb.VIEW[3])
    for box in CAPS:
        plate &= ~rounded(xx, yy, (box[0] - 0.5, box[1] - 0.5, box[2] + 0.5, box[3], 16, 16))
    size, share = SMOOTH
    weight = ndi.gaussian_filter(plate.astype(float), size * mb.K)
    fade = np.clip((mb.VIEW[3] - yy) / JOIN, 0, 1) * ndi.gaussian_filter(plate.astype(float), 1.0) * plate
    out = laid.copy()
    for c in range(3):
        mean = ndi.gaussian_filter(laid[..., c] * plate, size * mb.K) / np.maximum(weight, 1e-6)
        out[..., c] += (mean - laid[..., c]) * (1 - share) * fade
    return out


def joined(whole: np.ndarray, laid: np.ndarray, frame_art: np.ndarray) -> np.ndarray:
    """The lower half took its light from the art's rows below 376 alone; the cover's lowest units go over into that light."""
    lower = laid.copy()
    lower[:round((mb.VIEW[3] - 0.5) * mb.K)] = 0
    rows, seam = (np.arange(whole.shape[0]) + 0.5) / mb.K, round(mb.VIEW[3] * mb.K)
    base = mb.followed(lower, frame_art, np.ones(frame_art.shape[:2], bool), mb.BRACKET_SOFT)
    near = np.clip(1 - (mb.VIEW[3] - rows) / JOIN, 0, 1)
    near = (near * near * (3 - 2 * near))[:, None]
    out = whole.copy()
    for c in range(3):
        a, b = (ndi.gaussian_filter1d(p[seam:seam + 3, :, c].mean(0), 2.0) for p in (base, whole))
        ratio = np.clip((a + 1) / (b + 1), 0.7, 1.4)
        out[..., c] = np.minimum(whole[..., c] * (1 + (ratio[None] - 1) * near), 255 * whole[..., 3])
    return out


def cut(plane: np.ndarray, left: float, top: float) -> np.ndarray:
    """The part's own canvas out of the window plane, moved by the fraction of a pixel its corner has there; straight alpha."""
    dx, dy = left - int(left), top - int(top)
    x, y = int(left), int(top)
    block = plane[y:y + SIZE[1] + 1, x:x + SIZE[0] + 1]
    block = block[:-1] * (1 - dy) + block[1:] * dy
    block = block[:, :-1] * (1 - dx) + block[:, 1:] * dx
    alpha = block[..., 3:]
    colour = np.where(alpha > 1e-4, block[..., :3] / np.maximum(alpha, 1e-4), 0)
    return np.dstack([np.clip(np.rint(colour), 0, 255), np.rint(np.clip(alpha, 0, 1) * 255)])


def build(local_root: Path, pack_dir: Path, out: Path) -> dict:
    frames = local_root / "census" / "frames"
    frame_art = mb.rgba(frames / mb.ART / "f0.png", mb.UNITS)[..., :3]
    cover_art = mb.rgba(frames / ART / "f0.png", ART_SIZE)
    frame = mb.rgba(pack_dir / mb.PACK_FRAME, (mb.UNITS[0] * mb.PACK_K, mb.UNITS[1] * mb.PACK_K))
    image = compose(frame, frame_art, cover_art)
    out.mkdir(parents=True, exist_ok=True)
    path = out / f"{IDENT}.png"
    Image.fromarray(image.astype(np.uint8), "RGBA").save(path)
    record = {"schema": "steamwoven-map-cover/1", "size": list(SIZE), "outputs": {IDENT: hashlib.sha256(path.read_bytes()).hexdigest()}}
    (out / "cover.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    import test_map_cover
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_map_cover))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    for name in ("--out", "--local-root", "--pack"):
        b.add_argument(name, type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-5674" / "candidate"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    pack = args.pack or Path.home() / "Library" / "Application Support" / "Arcanum Steamwoven Game" / "hd-packs" / "interface-redraw-4x"
    try:
        record = build(root, pack, out)
    except (mb.MapError, fb.FamilyError) as error:
        print(f"map_cover: {error}", file=sys.stderr)
        return 2
    print(json.dumps(record, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
