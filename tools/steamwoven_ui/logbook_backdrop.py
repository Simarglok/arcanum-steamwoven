"""ARC-UI-2930 (batch BD-C): the logbook's window background and its page frame, with no kit part in them.

    python3 -B tools/steamwoven_ui/logbook_backdrop.py build [--out DIR] [--local-root DIR] [--pack DIR] [--wood WOOD.png]
    python3 -B tools/steamwoven_ui/logbook_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, three masters and `logbook.json`:

- `backdrop.logbooks_side` (art 264, 594 x 1440 px) and `backdrop.book_main` (art 260, 2286 x 1440 px): crops of ONE plane of the window zone, so no join shows between them. The plane
  is the family's one generated wood (the Codex wood of batch `ARC-UI-2928-wood`, SWI-BDR-4), fitted to the wood of the original's two arts (`schematic_surface.fit_wood`); on it the
  book's hard cast shadow by rule (`SHADOW_OUTLINE`, `SHADOW_LEVEL`, measured on art 260) and the book itself from the HD pack's frame of art 260 (pack first, #3206), its pages brought to
  the original's mean colour. The lens is plain wood: no ring, no ring shadow (the ring part casts its own, #4388) and no picture in the opening. No tab, arrow or text is in it.
- `sheet.book_quests` (art 261, 2022 x 1278 px): the pack's frame of the red cloth cover every tab lays round the pages, scaled to the master, the stray grey line at its left
  edge and the ochre speck in its lower left corner covered with the cloth beside it; its hole is the original's.

Arts 259, 262 and 263 are not made: no window of the game draws them (census: no window row; the logbook's panel draw 0x53F490 passes art 261 only).

No original or derived pixel is in git: this file holds the rule and the places. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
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
# the outline of the cover's cast shadow on the wood (light from the top left); it runs out of the window at the bottom
SHADOW_OUTLINE = ((10, 370), (12, 380.5), (28, 381.5), (47, 387), (78, 401), (585.5, 401), (585.5, 92), (581, 75), (575, 61), (573, 50), (571, 28), (560, 28))
SHADOW_LEVEL = 0.43                              # the wood's light left in the shadow (the original: 22 of 50 levels)
SHADOW_SIGMA = 0.45                              # units: the original's edge is one unit wide
# clear wood, window units: everything but the lens, the book with its shadow and the outermost rows
NOT_WOOD = ((0, 0, 130, 125), (165, 18, 755, 400), (0, 0, 800, 5), (0, 395, 800, 400))


class LogbookError(Exception):
    """An input that cannot be used."""


def shadow(shape: tuple[int, int] = (ZONE[1], ZONE[0]), scale: float = K) -> np.ndarray:
    """The multiplier (1 = no shadow) of the cover's cast shadow on the window zone."""
    over = 4
    left = int((BOOK_X) * scale)
    small = Image.new("L", ((shape[1] - left) * over // 2, shape[0] * over // 2), 0)      # half size, four samples a side in the end
    points = [((x + BOOK_X) * scale - left, y * scale) for x, y in SHADOW_OUTLINE]
    ImageDraw.Draw(small).polygon([(x * over / 2, y * over / 2) for x, y in points], fill=255)
    cover = np.zeros(shape)
    cover[:, left:] = np.asarray(small.resize((shape[1] - left, shape[0]), Image.BOX), float) / 255
    cover = ndi.gaussian_filter(cover, SHADOW_SIGMA * scale, mode="nearest")
    return 1.0 - (1.0 - SHADOW_LEVEL) * cover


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


def original_window(local_root: Path) -> tuple[np.ndarray, np.ndarray]:
    """The original's window (264 beside 260) and art 260 alone, RGB at one pixel a unit."""
    parts = []
    for name, size in (("264-LogBooks_Side", (165, 400)), ("260-Book_Main", (635, 400))):
        path = local_root / "census" / "frames" / name / "f0.png"
        if not path.is_file():
            raise LogbookError(f"{path} not found")
        art = Image.open(path).convert("RGB")
        if art.size != size:
            raise LogbookError(f"{path}: {art.size}, not {size}")
        parts.append(np.asarray(art, float))
    return np.concatenate(parts, 1), parts[1]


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


def compose(plane: np.ndarray, book: np.ndarray) -> np.ndarray:
    """The book (at the master's size, on the zone) over its shadow on the wood."""
    ground = plane * shadow(plane.shape[:2])[..., None]
    cover = cover_mask(plane.shape[:2])[..., None]
    placed = ground.copy()
    placed[:, SIDE_PX:] = book
    return np.clip(np.rint(ground * (1 - cover) + placed * cover), 0, 255)


def build(local_root: Path, pack_dir: Path, wood: Path, out: Path) -> dict:
    if not wood.is_file():
        raise LogbookError(f"{wood} not found")
    window, art = original_window(local_root)
    target = ss.wood_stats(window, ~ss.unit_mask(window.shape[:2], NOT_WOOD))
    strips = ss.kit_screen(local_root)
    image = Image.open(wood).convert("RGB")
    if abs(image.width / image.height / (ZONE[0] / ZONE[1]) - 1) > 0.01:
        raise LogbookError(f"the wood is {image.width} x {image.height}, not 2:1")
    plane = ss.fit_wood(np.asarray(image.resize(ZONE, Image.LANCZOS), float), target)
    book, gain = fit_pages(pack_frame(pack_dir, "book_main", (635, 400), "RGB"), art)
    # the outermost rows lean to the strips after the shadow is laid, as the original's do (its last rows under the shadow are light again)
    zone = np.clip(np.rint(fb.ramp_edges(compose(plane, scale_to(book, (2286, 1440))), strips)), 0, 255)
    seams = ss.seams_in(strips, zone)
    numbers = {"result_wood": ss.wood_stats(zone, ~ss.unit_mask(zone.shape[:2], NOT_WOOD, scale=K)), "seams": seams, "seam_target": fb.SEAM_TARGET, "seams_pass": max(seams.values()) <= fb.SEAM_TARGET}
    out.mkdir(parents=True, exist_ok=True)
    images = {ident: fb.crop_piece(zone, *place) for ident, place in PIECES.items()}
    images[FRAME] = scale_to(clean_frame(pack_frame(pack_dir, "book_quests", FRAME_UNITS, "RGBA")), FRAME_PX)
    files = {}
    for ident, image in images.items():
        rgba = image if image.shape[2] == 4 else np.dstack([image, np.full(image.shape[:2], 255.0)])
        Image.fromarray(rgba.astype(np.uint8), "RGBA").save(out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
    record = {"schema": "steamwoven-logbook-backdrop/1", "wood_sha256": ss.sha256(wood), "original_wood": target, "page_gain": gain, **numbers, "outputs": files}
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
    for name in ("--out", "--local-root", "--pack", "--wood"):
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
    wood = args.wood or root / "outbox" / "ARC-UI-2928-wood" / "bd-inventory-wood.png"
    try:
        record = build(root, pack, wood, out)
    except (LogbookError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"logbook_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("original_wood", "result_wood", "page_gain", "seams", "seams_pass")}, indent=1))
    return 0 if record["seams_pass"] else 1


if __name__ == "__main__":
    sys.exit(main())
