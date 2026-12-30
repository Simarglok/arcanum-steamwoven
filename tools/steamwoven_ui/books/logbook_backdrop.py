"""ARC-UI-2930 (batch BD-C): the logbook's window background and its page frame, with no kit part in them.

    python3 -B tools/steamwoven_ui/books/logbook_backdrop.py build [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/books/logbook_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, three masters and `logbook.json`:

- `backdrop.logbooks_side` (art 264, 594 x 1440 px) and `backdrop.book_main` (art 260, 2286 x 1440 px): crops of ONE plane of the window zone, the original's own plank (`plank.py`, ARC-UI-5833;
  owner decision 2026-12-25: one wood for these windows) under the upper strip's shade. The lens is plain wood.
- On it lies the book of the HD pack's frame of art 260 (pack first, #3206), its pages brought to the original's mean colour, exactly on the cover's rectangle; its cast shadow is the original's, measured against the plank (`BOOK_SHADOW`).
- `sheet.book_quests` (art 261, 2022 x 1278 px): the pack's frame of the red cloth cover every tab lays round the pages, scaled to the master, the stray grey line at its left
  edge and the ochre speck in its lower left corner covered with the cloth beside it, the cloth at the original's mean colour; its hole is the original's. The spine's head and foot
  and the page edges round the hole are the black book's under it (`red_cover.py`, ARC-UI-5978): the pack's drawing has rivets, pegs and a brass wire there, the original a headband and pages.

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

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402
from tools.steamwoven_ui.materials import plank as pk  # noqa: E402
from tools.steamwoven_ui.books import red_cover as rc  # noqa: E402
from tools.steamwoven_ui.schematics import schematic_surface as ss  # noqa: E402
from tools.steamwoven_ui.materials.cast_shadow import Shadow, book_outline, pages_shade, shadow_of  # noqa: E402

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
BOOK_SHADOW = (Shadow(0.56, 0.7, polygon=book_outline(0)),)   # of art 260 over the bare plank: 0.44 of its light


class LogbookError(Exception):
    """An input that cannot be used."""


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


def original_art(local_root: Path, folder: str, units: tuple[int, int], mode: str) -> np.ndarray:
    """An art of the original at one pixel a unit."""
    path = local_root / "census" / "frames" / folder / "f0.png"
    if not path.is_file():
        raise LogbookError(f"{path} not found")
    art = Image.open(path).convert(mode)
    if art.size != units:
        raise LogbookError(f"{path}: {art.size}, not {units}")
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


def desk(plank: np.ndarray) -> np.ndarray:
    """The plank with the book's cast shadow under the upper strip's shade, its own light kept to the last row (ARC-UI-5925)."""
    dark = shadow_of(cover_mask(plank.shape[:2]), BOOK_SHADOW, K)
    return pk.shaded(plank) * (1 - dark[..., None])


def compose(wood: np.ndarray, book: np.ndarray) -> np.ndarray:
    """The book (at the master's size) on its cover's rectangle over the wood."""
    cover = cover_mask(wood.shape[:2])[..., None]
    placed = wood.copy()
    placed[:, SIDE_PX:] = book
    return np.clip(np.rint(wood * (1 - cover) + placed * cover), 0, 255)


def build(local_root: Path, pack_dir: Path, out: Path) -> dict:
    book, gain = fit_pages(pack_frame(pack_dir, "book_main", (635, 400), "RGB"), original_art(local_root, "260-Book_Main", (635, 400), "RGB"))
    book = book * pages_shade(book, COVER[:2], PACK_K)[..., None]
    strips = ss.kit_screen(local_root)
    zone = compose(desk(pk.load(local_root)), scale_to(book, (2286, 1440)))
    seams = ss.seams_in(strips, zone)
    out.mkdir(parents=True, exist_ok=True)
    images = {ident: fb.crop_piece(zone, *place) for ident, place in PIECES.items()}
    frame = clean_frame(pack_frame(pack_dir, "book_quests", FRAME_UNITS, "RGBA"))
    red = original_art(local_root, "261-Book_Quests", FRAME_UNITS, "RGBA")
    cloth = rc.without_wire(rc.without_smears(frame[..., :3], PACK_K), PACK_K) * rc.cloth_tone(frame, red, PACK_K)
    cloth *= pages_shade(cloth, (0, 0), PACK_K)[..., None]
    x, y = COVER[0] * PACK_K, COVER[1] * PACK_K
    frame = rc.compose(frame, cloth, book[y:y + frame.shape[0], x:x + frame.shape[1]], red, PACK_K)
    images[FRAME] = scale_to(frame, FRAME_PX)
    files = {}
    for ident, image in images.items():
        rgba = image if image.shape[2] == 4 else np.dstack([image, np.full(image.shape[:2], 255.0)])
        Image.fromarray(rgba.astype(np.uint8), "RGBA").save(out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
    record = {"schema": "steamwoven-logbook-backdrop/3", "page_gain": gain, "seams": seams, "outputs": files}
    (out / "logbook.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.books import test_logbook_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_logbook_backdrop))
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
    out = args.out or root / "work" / "ARC-UI-5833" / "candidate"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    pack = args.pack or Path.home() / "Library" / "Application Support" / "Arcanum Steamwoven Game" / "hd-packs" / "interface-redraw-4x"
    try:
        record = build(root, pack, out)
    except (LogbookError, pk.PlankError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"logbook_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("page_gain", "seams")}, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
