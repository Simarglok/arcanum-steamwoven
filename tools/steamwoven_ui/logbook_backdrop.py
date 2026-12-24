"""ARC-UI-2930 (batch BD-C): the logbook's window background and its page frame, with no kit part in them.

    python3 -B tools/steamwoven_ui/logbook_backdrop.py build [--previous DIR] [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/logbook_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, three masters and `logbook.json`:

- `backdrop.logbooks_side` (art 264, 594 x 1440 px) and `backdrop.book_main` (art 260, 2286 x 1440 px): crops of ONE plane of the window zone. Its wood is the wood of the masters before this
  task (owner decision 2026-12-24: that wood, with the original's broad figure and tone, stays; `--previous` names their folder, by default `backup-pre-ARC-UI-2930/masters`, before the install
  `masters`; both files are pinned by hash), where it is the generated wood of batch `surface-3100-logbook` in the original's tone. In the places that wood had been spoiled (`SPOILED`: blurred
  dark red remnants of the original's cloth along the strips and beside the book) and round the lens (the old soft ring shadow and a dark red smear, #4388) the same generated picture is laid
  again at the tone of the wood around it (`TONE`), so the grain runs on. Where that picture has its own ring the wood comes from just outside it. The lens is plain wood.
- On it lies the book of the HD pack's frame of art 260 (pack first, #3206), its pages brought to the original's mean colour, exactly on the cover's rectangle; its cast shadow is the wood's own.
- `sheet.book_quests` (art 261, 2022 x 1278 px): the pack's frame of the red cloth cover every tab lays round the pages, scaled to the master, the stray grey line at its left
  edge and the ochre speck in its lower left corner covered with the cloth beside it; its hole is the original's.

Arts 259, 262 and 263 are not made: no window of the game draws them (census status `unused`; the logbook's panel draw 0x53F490 is called with art 261 only).

No original or derived pixel is in git: this file holds the rule and the places. Same inputs give the same bytes.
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
import schematic_surface as ss  # noqa: E402

K = 3.6                                          # master px per unit
PACK_K = 4                                       # the HD pack's px per unit
ZONE = fb.ZONE
SIDE_PX = 594                                    # the side panel's 165 units
BOOK_X = 165                                     # the book art's corner, window units
PIECES = {"backdrop.logbooks_side": (0, 0, SIDE_PX, 1440), "backdrop.book_main": (SIDE_PX, 0, 2286, 1440)}
FRAME = "sheet.book_quests"
FRAME_UNITS = (561, 355)
FRAME_PX = (2022, 1278)
FRAME_STRAY = 5                                  # pack px: a grey line runs down the pack frame's left edge, where the original has cloth; the cloth beside it is mirrored over it
PACK_PANELS = "interface/logbook/panels"
# --- places in units of art 260 (635 x 400), measured on the original -------------------------------------------------------------------------------------------------------------
COVER = (7, 23, 568, 378)                        # the cover's rectangle; the page frame 261 lies exactly on it
PAGES = ((50, 40, 270, 360), (295, 40, 520, 360))   # clear parchment of the left and the right page: the tone's measure
# --- the wood (master px on the window zone) ---------------------------------------------------------------------------------------------------------------------------------------------
PREVIOUS_SHA = {"backdrop.logbooks_side": "47897a3ba0c3021b1d4c2ad609e1ae6a270ded2f37ddce100a97ed329978c87e", "backdrop.book_main": "3898cbfb407c26f6e1b974440217f4fc68820cffb1b0c5bb8f32103022798c83"}
GENERATED = "outbox/surface-3100-logbook/window.png"   # method A's picture the wood was made from
GENERATED_SHA = "2c845ea6ddb21e3b6ca121f8aebdadc315db20158e8073f2951ed63bf0365c8c"
GENERATED_DOWN = 2                               # px: the picture stands this much lower than the masters (correlation 0.988 there)
TONE = ((0.9777, 7.307), (0.9508, 7.518), (0.9040, 7.991))   # per channel gain and offset, generated -> the masters' wood (least squares on the clear wood, mean error 1.1 levels)
# x0, y0, x1, y1: where the generated wood is laid again; the picture's own note tabs (x below 2680 from y 940, 2490 to 2684 at the bottom) and the gap in its cast shadow (y 300 to 600) are left out,
# and the last 8 rows keep the masters' lean to the strip
SPOILED = ((330, 0, 2880, 95), (600, 1340, 2492, 1432), (2620, 60, 2760, 300), (2636, 600, 2760, 790), (2648, 780, 2760, 960), (2684, 940, 2760, 1432))
FEATHER = 8
LENS = (250.2, 243.0)                            # the lens's centre
LENS_REACH = 270                                 # the old soft shadow ends inside this radius
LENS_OPEN = 163                                  # under the round view and the ring part: wood from below, so no picture shows
RING_PART = 171                                  # the ring part's outer radius: what lies inside it is covered
RING_BAND = (188, 4)                             # the generated picture's own ring and its shadow end inside this radius, this much farther straight below
RING_FEATHER = 9
RING_SECTORS = 16                                # the band inside is filled sector by sector with wood moved, not turned, from just outside it, so the grain stays level
RING_MOVES = (24, 96, 6)                         # px: least and greatest move tried and the step of the search
FRINGE = 4                                       # rows above the cover that still hold its old cloth ...
FRINGE_STEP = 14                                 # ... take the wood this much farther out
CORNER = (2472, 2660, 14)                        # below the cover's right end, where the picture could not be laid: x from, x to, rows with old cloth, taken from as many rows farther down


class LogbookError(Exception):
    """An input that cannot be used."""


def box_mask(box: tuple[int, int, int, int], shape: tuple[int, int] = (ZONE[1], ZONE[0]), feather: int = FEATHER) -> np.ndarray:
    """1 inside the box, falling to 0 at its edges over `feather` px, but not at an edge that is the zone's own."""
    def ramp(length: int, low: int, high: int) -> np.ndarray:
        at = np.arange(length) + 0.5
        up = np.ones(length) if low <= 0 else np.clip((at - low) / feather, 0, 1)
        return np.minimum(up, np.ones(length) if high >= length else np.clip((high - at) / feather, 0, 1))
    return np.minimum(ramp(shape[0], box[1], box[3])[:, None], ramp(shape[1], box[0], box[2])[None, :])


def ring_band(dx: np.ndarray, dy: np.ndarray) -> np.ndarray:
    return RING_BAND[0] + RING_BAND[1] * np.clip(dy / np.maximum(np.hypot(dx, dy), 1e-6), 0, 1)


def without_ring(wood: np.ndarray) -> np.ndarray:
    """The generated wood round the lens with the picture's own ring replaced by wood moved from just outside it: for each sector the move whose wood fits best where the two meet."""
    size = LENS_REACH
    y0, x0, y1, x1 = max(0, int(LENS[1]) - size), max(0, int(LENS[0]) - size), int(LENS[1]) + size, int(LENS[0]) + size
    yy, xx = np.mgrid[y0:y1, x0:x1]
    dx, dy = xx + 0.5 - LENS[0], yy + 0.5 - LENS[1]
    distance, band = np.hypot(dx, dy), ring_band(dx, dy)
    turn = (np.arctan2(dy, dx) / (2 * np.pi) % 1.0) * RING_SECTORS
    soft = ndi.gaussian_filter(wood[:y1 + 100, :x1 + 100], (1, 1, 0))
    least, most, step = RING_MOVES
    moves = [(my, mx) for my in range(-most, most + 1, step) for mx in range(-most, most + 1, step) if least <= np.hypot(mx, my) <= most]
    filled, total = np.zeros(wood[y0:y1, x0:x1].shape), np.zeros(distance.shape)
    for sector in range(RING_SECTORS):
        away = np.abs((turn - sector + RING_SECTORS / 2) % RING_SECTORS - RING_SECTORS / 2)
        weight = np.clip(1.0 - away, 0, 1) * ((distance > LENS_OPEN - 4) & (distance < band + RING_FEATHER + 1))
        rows, columns = np.nonzero(weight)
        rim = distance[rows, columns] >= band[rows, columns]
        best = None
        for my, mx in moves:
            sy, sx = rows + y0 + my, columns + x0 + mx
            if sy.min() < 0 or sx.min() < 0 or sy.max() >= soft.shape[0] or sx.max() >= soft.shape[1]:
                continue
            ex, ey = sx + 0.5 - LENS[0], sy + 0.5 - LENS[1]
            if (np.hypot(ex, ey) < ring_band(ex, ey))[distance[rows, columns] > RING_PART].any():      # what the ring part leaves in sight never comes from the picture's ring
                continue
            misfit = np.abs(soft[sy[rim], sx[rim]] - soft[rows[rim] + y0, columns[rim] + x0]).mean()
            if best is None or misfit < best[0]:
                best = (misfit, sy, sx)
        if best is None:
            raise LogbookError(f"no clean wood beside the ring for sector {sector}")
        filled[rows, columns] += wood[best[1], best[2]] * weight[rows, columns][:, None]
        total[rows, columns] += weight[rows, columns]
    share = np.clip((band + RING_FEATHER - distance) / RING_FEATHER, 0, 1) * (total > 0)
    out = wood.copy()
    out[y0:y1, x0:x1] = wood[y0:y1, x0:x1] * (1 - share[..., None]) + filled / np.maximum(total, 1e-6)[..., None] * share[..., None]
    return out


def mend_wood(previous: np.ndarray, generated: np.ndarray) -> np.ndarray:
    """The masters' wood with the spoiled places and the lens laid again from the generated picture (`generated` at the zone's size, in its own tone)."""
    fresh = np.concatenate([generated[GENERATED_DOWN:], generated[-GENERATED_DOWN:]], 0) * np.array([g for g, _ in TONE]) + np.array([o for _, o in TONE])
    mask = np.maximum.reduce([box_mask(box, previous.shape[:2]) for box in SPOILED])
    out = previous * (1 - mask[..., None]) + fresh * mask[..., None]
    yy, xx = np.mgrid[0:previous.shape[0], 0:previous.shape[1]]
    distance = np.hypot(xx + 0.5 - LENS[0], yy + 0.5 - LENS[1])
    lens = np.clip((LENS_REACH - distance) / FEATHER, 0, 1)[..., None]
    out = out * (1 - lens) + without_ring(fresh) * lens
    opening = np.clip((LENS_OPEN - distance) / 4, 0, 1)[..., None]
    out = out * (1 - opening) + np.roll(out, -2 * LENS_OPEN - 100, 0) * opening
    mended = out.copy()
    top, bottom = int(COVER[1] * K), int(np.ceil(COVER[3] * K))
    left, right = int((COVER[0] + BOOK_X) * K) - FEATHER, int((COVER[2] + BOOK_X) * K) + 1
    for step in range(-1, 2 * FRINGE):                                                     # rows outward from the cover's top edge: whole up to FRINGE, fading over as many again
        weight, row = min(1.0, 2 - (step + 1) / FRINGE), top - 1 - step
        out[row, left:right] = out[row, left:right] * (1 - weight) + mended[row - FRINGE_STEP, left:right] * weight
    x0, x1, rows = CORNER
    corner = box_mask((x0, bottom - 1 - FEATHER, x1, bottom - 1 + rows + FEATHER // 2), out.shape[:2])[..., None]
    out = out * (1 - corner) + np.roll(mended, -rows, 0) * corner
    return np.clip(out, 0, 255)


def cover_mask(shape: tuple[int, int] = (ZONE[1], ZONE[0]), scale: float = K) -> np.ndarray:
    """The coverage of the book on the window zone: the cover's rectangle, exact at the pixel's share."""
    x0, y0, x1, y1 = ((COVER[0] + BOOK_X) * scale, COVER[1] * scale, (COVER[2] + BOOK_X) * scale, COVER[3] * scale)
    column = np.clip(np.minimum(np.arange(shape[1]) + 1, x1) - np.maximum(np.arange(shape[1]), x0), 0, 1)
    row = np.clip(np.minimum(np.arange(shape[0]) + 1, y1) - np.maximum(np.arange(shape[0]), y0), 0, 1)
    return row[:, None] * column[None, :]


def page_mean(image: np.ndarray, scale: float) -> np.ndarray:
    return np.mean([image[int(y0 * scale):int(y1 * scale), int(x0 * scale):int(x1 * scale)].mean((0, 1)) for x0, y0, x1, y1 in PAGES], 0)


def fit_pages(book: np.ndarray, original: np.ndarray) -> tuple[np.ndarray, list[float]]:
    """The pack's book with its pages at the original's mean colour: one gain a channel for the whole book, so nothing inside it changes against the rest."""
    gain = page_mean(original, 1) / np.maximum(page_mean(book, PACK_K), 1e-6)
    return np.clip(book * gain, 0, 255), [round(float(g), 4) for g in gain]


def scale_to(array: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    """Area-true scaling down of RGB, or of RGBA with the colour weighted by its alpha."""
    planes = array if array.shape[2] == 3 else np.dstack([array[..., :3] * (array[..., 3:] / 255), array[..., 3]])
    out = np.dstack([np.asarray(Image.fromarray(planes[..., c].astype(np.float32), "F").resize(size, Image.BOX if array.shape[1] == size[0] else Image.HAMMING), float)
                     for c in range(planes.shape[2])])
    if array.shape[2] == 4:
        out[..., :3] = np.where(out[..., 3:] > 0.5, out[..., :3] / np.maximum(out[..., 3:] / 255, 1e-6), 0)
    return np.clip(np.rint(out), 0, 255)


def original_book(local_root: Path) -> np.ndarray:
    """The original's art 260, RGB at one pixel a unit."""
    path = local_root / "census" / "frames" / "260-Book_Main" / "f0.png"
    if not path.is_file():
        raise LogbookError(f"{path} not found")
    art = Image.open(path).convert("RGB")
    if art.size != (635, 400):
        raise LogbookError(f"{path}: {art.size}, not (635, 400)")
    return np.asarray(art, float)


def pack_frame(pack_dir: Path, name: str, units: tuple[int, int], mode: str) -> np.ndarray:
    path = pack_dir / PACK_PANELS / f"{name}-f000.png"
    if not path.is_file():
        raise LogbookError(f"{path} not found")
    image = Image.open(path).convert(mode)
    if image.size != (units[0] * PACK_K, units[1] * PACK_K):
        raise LogbookError(f"{path}: {image.size}, not {PACK_K} px per unit of {units}")
    return np.asarray(image, float)


FRAME_CORNER = (8, 12)                            # pack px (rows, columns): an ochre speck in the frame's lower left corner; the cloth above it is mirrored over it


def clean_frame(frame: np.ndarray) -> np.ndarray:
    out = frame.copy()
    out[:, :FRAME_STRAY] = frame[:, FRAME_STRAY:2 * FRAME_STRAY][:, ::-1]
    rows, columns = FRAME_CORNER
    out[-rows:, :columns] = out[-2 * rows:-rows, :columns][::-1]
    return out


def lean_to_top_strip(wood: np.ndarray, strips: np.ndarray) -> np.ndarray:
    """The first rows lean to the top strip's last one, as the family's other backgrounds do (the masters before met it with a step of 4 times the wood's own, SWI-VER-5); the last rows do already."""
    out = wood.copy()
    for i, share in enumerate(fb.EDGE_RAMP):
        out[i] = wood[i] * (1 - share) + strips[ss.SCREEN_ZONE[0] - 1] * share
    return out


def compose(wood: np.ndarray, book: np.ndarray) -> np.ndarray:
    """The book (at the master's size) on its cover's rectangle over the wood."""
    cover = cover_mask(wood.shape[:2])[..., None]
    placed = wood.copy()
    placed[:, SIDE_PX:] = book
    return np.clip(np.rint(wood * (1 - cover) + placed * cover), 0, 255)


def pinned(path: Path, sha: str) -> Image.Image:
    if not path.is_file():
        raise LogbookError(f"{path} not found")
    if ss.sha256(path) != sha:
        raise LogbookError(f"{path} is not the picture this rule was measured on (sha256 {sha[:12]}...)")
    return Image.open(path).convert("RGB")


def build(local_root: Path, pack_dir: Path, previous: Path, out: Path) -> dict:
    old = np.concatenate([np.asarray(pinned(previous / f"{ident}.png", PREVIOUS_SHA[ident]), float) for ident in PIECES], 1)
    generated = np.asarray(pinned(local_root / GENERATED, GENERATED_SHA).resize(ZONE, Image.LANCZOS), float)
    book, gain = fit_pages(pack_frame(pack_dir, "book_main", (635, 400), "RGB"), original_book(local_root))
    strips = ss.kit_screen(local_root)
    zone = compose(lean_to_top_strip(mend_wood(old, generated), strips), scale_to(book, (2286, 1440)))
    seams = {"now": ss.seams_in(strips, old), "after": ss.seams_in(strips, zone)}
    out.mkdir(parents=True, exist_ok=True)
    images = {ident: fb.crop_piece(zone, *place) for ident, place in PIECES.items()}
    images[FRAME] = scale_to(clean_frame(pack_frame(pack_dir, "book_quests", FRAME_UNITS, "RGBA")), FRAME_PX)
    files = {}
    for ident, image in images.items():
        rgba = image if image.shape[2] == 4 else np.dstack([image, np.full(image.shape[:2], 255.0)])
        Image.fromarray(rgba.astype(np.uint8), "RGBA").save(out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
    record = {"schema": "steamwoven-logbook-backdrop/2", "previous_sha256": PREVIOUS_SHA, "generated_sha256": GENERATED_SHA, "page_gain": gain, "seams": seams, "seam_target": fb.SEAM_TARGET,
              "seams_pass": max(seams["after"].values()) <= fb.SEAM_TARGET, "outputs": files}
    (out / "logbook.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    import test_logbook_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_logbook_backdrop))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    for name in ("--out", "--local-root", "--pack", "--previous"):
        b.add_argument(name, type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-2930" / "candidate"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    pack = args.pack or Path.home() / "Library" / "Application Support" / "Arcanum Steamwoven Game" / "hd-packs" / "interface-redraw-4x"
    kept = root / "backup-pre-ARC-UI-2930" / "masters"
    previous = args.previous or (kept if kept.is_dir() else root / "masters")
    try:
        record = build(root, pack, previous, out)
    except (LogbookError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"logbook_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("page_gain", "seams", "seams_pass")}, indent=1))
    return 0 if record["seams_pass"] else 1


if __name__ == "__main__":
    sys.exit(main())
