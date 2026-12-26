"""ARC-UI-2931 (batch BD-D, first slice): the reading window's bare desk and the six sheets that lie on it, with no kit part in them.

    python3 -B tools/steamwoven_ui/reading_backdrop.py build [--out DIR] [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/reading_backdrop.py shade SHEET.png --out SHADED.png [--local-root DIR]
    python3 -B tools/steamwoven_ui/reading_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, eight masters and `reading.json`:

- `backdrop.writensidebar` (art 494, 474 x 1440 px) and `backdrop.readingdesk` (2406 x 1440 px): crops of ONE plane of the window zone, the original's own plank (`plank.py`, ARC-UI-5833),
  its own light kept to the last row (ARC-UI-5925). The side bar lies under the upper strip's shade; the desk does not (ARC-UI-5964): twelve of the seventeen arts that lie on it show the wood
  without it. The five that have it (477, 487, 633, 816, 817) bring it in their own sheet (`strip_shade`). The desk's own pictures of the baked steps go to `steps/`
  (`desk_pictures`). No lens ring and no shadow of one is in it. The original has no art of the bare desk: it is painted into every sheet's art.
- `sheet.bookbackground` (art 477), `.newsbackground` (487), `.notebackground` (489), `.telebackground` (491), `.stone_plaque` (633) and `.vendnewsback` (817), 2406 x 1440 px each (the
  art's 668 x 400 units): the sheet of the HD pack's frame (pack first, #3206) cut from the pack's own desk, in the original's tone (its slow light and stains included, `TONE_REACH`), and under it the shadow the original has there
  (measured against the original's desk, which repeats every 189 rows) as black with alpha. Everything else is clear, so the one desk shows under each of them.

The original's own rules, boxes and seal of the newspapers and the telegram stay (they are in its art); the game draws every text. No original or derived pixel is in git: this file holds the
rule and the places. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(1, str(Path(__file__).resolve().parents[2]))
import family_backdrop as fb  # noqa: E402
import logbook_backdrop as lb  # noqa: E402
import plank as pk  # noqa: E402
import schematic_surface as ss  # noqa: E402
from cast_shadow import Shadow, book_outline, pages_shade, polygon_cover, shadow_of  # noqa: E402
from cover_foot import Foot, even_foot  # noqa: E402

PACK_K = 4                                       # the HD pack's px per unit
UNITS = (668, 400)                               # a sheet's art
SIDE_PX = 474                                    # the side bar's 132 units on the 6 px grid (kit.json)
SHEET_PX = (2406, 1440)
DESK = "backdrop.readingdesk"
PIECES = {"backdrop.writensidebar": (0, 0, SIDE_PX, 1440), DESK: (SIDE_PX, 0, SHEET_PX[0], 1440)}


@dataclass(frozen=True)
class Sheet:
    art: int
    frame: str                                   # the census frame's folder
    pack: str                                    # the pack's file below interface/
    clear: tuple[int, int, int, int]             # units: clear paper, where the record measures the tone
    shadows: tuple[Shadow, ...]
    box: tuple[float, float, float, float] | None = None   # units: a straight-edged object darker than or close to the wood is cut by its rectangle, not by its light
    corner: float = 0.0                          # its corners' radius, units
    floors: tuple[tuple[float, float, float, float], ...] = ()   # units: dim parts of a paper that is cut by its light (a shaded end, a dark corner, a rule that meets a tear), added to the cut
    stack: tuple[tuple[float, float], ...] = ()  # units: the pages under a newspaper's right edge, too shaded to be cut by light: their outline, whole
    fall: tuple[float, float, float, float] | None = None   # units and share: right of x the stack darkens from y0 to y1 to this share of its light, the original's black gap under the curl
    strip: bool = False                          # the upper strip shades the desk round this art's object (`strip_shade`)
    move: tuple[int, int] = (0, 0)               # pack px: the object of the pack's frame is laid this much farther right and down, onto the original's place
    pages: tuple[float, float] | None = None     # units: the cover's corner of an open book, whose pages cast a shadow on its flaps (ARC-UI-5838)
    flaps: tuple[Foot, ...] = ()                 # the flaps of that cover, where the pack's weave has joins and stretched threads (`cover_foot`, ARC-UI-6055, ARC-UI-6100)


# The green cover's flaps: whole weave in these rows. The folds of the corners and the spine's drawing below its upper edge stay the pack's; a piece overlaps the cloth beside the spine by `cover_foot.JOIN`.
FLAP_CLOTH = ((80.0, 129.0), (134.0, 278.0), (387.0, 590.0))
GREEN_FOOT = Foot(clean=(367.6, 375.9), end=378.0, rims=(((46.0, 283.0), FLAP_CLOTH), ((361.0, 592.0), FLAP_CLOTH)), joins=((71.5, 78.0), (130.8, 133.2), (382.6, 384.6)), lent=FLAP_CLOTH)
UPPER_CLOTH, SIDE_CLOTH = ((50.0, 278.0), (362.0, 584.0)), ((40.0, 360.0),)
GREEN_RIMS = (Foot(clean=(31.8, 25.4), end=22.9, rims=(((46.0, 281.0), UPPER_CLOTH), ((357.6, 596.0), UPPER_CLOTH)), side="upper", dyed=True),
              Foot(clean=(49.0, 42.6), end=39.9, rims=(((34.0, 370.5), SIDE_CLOTH),), side="left", dyed=True),
              Foot(clean=(593.6, 598.0), end=600.2, rims=(((37.0, 364.0), SIDE_CLOTH),), side="right", dyed=True),
              Foot(clean=(29.4, 25.4), end=22.9, rims=(((286.0, 330.0), ((285.0, 331.0),)),), side="upper", dyed=True, fade=(313.0, 330.0)))      # the dark left part of the spine's top; from 313 on the original is light too


# The newspapers curl at the lower right: their shadow is a polygon read off the original (ratio 0.72 of the desk), with a narrow dark one where the paper touches it.
NEWS_SHADOW = (Shadow(0.29, 1.2, polygon=((600, 46), (616, 54), (622, 100), (627, 180), (633, 245), (645, 318), (648, 350), (641, 376), (624, 392), (600, 402), (72, 402), (42, 374))),
               Shadow(0.45, 1.6, (2.5, 2.5)))
PAPER_SHADOW = (Shadow(0.52, 0.8, (5.5, 5.5)),)
SHEETS = {
    "sheet.bookbackground": Sheet(477, "477-BookBackground", "logbook/panels/bookbackground", (80, 60, 200, 340), (Shadow(0.52, 0.7, polygon=book_outline(132)),), box=(40.4, 23.4, 599.6, 377.4), corner=3.0, strip=True, move=(8, -6), pages=(40, 23), flaps=(GREEN_FOOT, *GREEN_RIMS)),
    "sheet.newsbackground": Sheet(487, "487-NewsBackground", "barter-loot/panels/newsbackground", (60, 110, 180, 330), NEWS_SHADOW, floors=((39.7, 300, 600.5, 378.6),),
                                  stack=((598, 50), (609.7, 50), (609.4, 85), (608.4, 152), (607.3, 202), (606, 275), (604.4, 376), (598, 376)), fall=(601.6, 225, 345, 0.12), strip=True),
    "sheet.notebackground": Sheet(489, "489-NoteBackground", "logbook/panels/notebackground", (200, 60, 440, 340), PAPER_SHADOW, floors=((187.7, 26.5, 220, 50),)),
    "sheet.telebackground": Sheet(491, "491-TeleBackground", "barter-loot/panels/telebackground", (190, 150, 440, 340), PAPER_SHADOW),
    "sheet.stone_plaque": Sheet(633, "633-Stone_Plaque", "menus/panels/stone_plaque", (150, 40, 520, 360), (Shadow(0.45, 4.0, (6.0, 6.0)),), box=(83.8, 17.0, 619.4, 385.5), corner=0.5, strip=True),
    "sheet.vendnewsback": Sheet(817, "817-vendnewsback", "barter-loot/panels/vendnewsback", (60, 110, 180, 330), NEWS_SHADOW,
                                floors=((39.7, 300, 600.5, 378.6), (64.5, 35.6, 580.5, 39.2)),
                                stack=((598, 50), (609.2, 50), (609.4, 135), (607.7, 218), (606, 305), (604.4, 376), (598, 376)), fall=(601.2, 225, 345, 0.12), strip=True),
}
LIGHT = (72.0, 104.0)                            # pack luma: wood below, paper above; between them the cut's own edge
TONE_REACH = 25.0                                # units: how softly the tone follows the original's own light and stains over the sheet
TONE_EDGE = 3                                    # units: the sheet's rim is left out of the tone's measure
EDGE_IN = 0.6                                    # units: the paper's outermost ring takes the colour from this much farther in, so no wood of the pack stays in it


class ReadingError(Exception):
    """An input that cannot be used."""


def box_cover(box, corner: float, scale: float, shape: tuple[int, int]) -> np.ndarray:
    """The coverage (0..1) of a rectangle with round corners, one pixel of edge."""
    x0, y0, x1, y1 = (v * scale for v in box)
    yy, xx = np.mgrid[0:shape[0], 0:shape[1]] + 0.5
    r = corner * scale
    qx, qy = np.abs(xx - (x0 + x1) / 2) - (x1 - x0) / 2 + r, np.abs(yy - (y0 + y1) / 2) - (y1 - y0) / 2 + r
    away = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r
    return np.clip(0.5 - away, 0, 1)


def paper_cover(frame: np.ndarray, floors=(), stack=()) -> np.ndarray:
    """The coverage of a light sheet on dark wood: by its luma at the edge, whole inside (rules and stains do not open it), the largest piece alone."""
    luma = frame @ np.array([0.299, 0.587, 0.114])
    soft = np.clip((luma - LIGHT[0]) / (LIGHT[1] - LIGHT[0]), 0, 1)
    for floor in floors:
        soft = np.maximum(soft, box_cover(floor, 0, PACK_K, soft.shape))
    if stack:
        soft = np.maximum(soft, polygon_cover(stack, PACK_K, soft.shape))
    body = ndi.binary_opening(soft > 0.5, iterations=2)
    labels, count = ndi.label(body)
    if not count:
        raise ReadingError("no light sheet found in the pack's frame")
    body = labels == 1 + int(np.argmax(ndi.sum_labels(body, labels, range(1, count + 1))))
    body = ndi.binary_fill_holes(body)
    core = ndi.binary_erosion(body, iterations=3)
    return np.where(core, 1.0, soft * ndi.binary_dilation(body, iterations=2))


def clean_edge(frame: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """The colours of the outermost ring taken from the nearest pixel inside it."""
    inside = ndi.binary_erosion(cover > 0.99, iterations=max(1, round(EDGE_IN * PACK_K)))
    rows, columns = ndi.distance_transform_edt(~inside, return_distances=False, return_indices=True)
    return frame[rows, columns]


def region_mean(image: np.ndarray, box, scale: int) -> np.ndarray:
    x0, y0, x1, y1 = (v * scale for v in box)
    return image[y0:y1, x0:x1].reshape(-1, image.shape[2]).mean(0)


def fall_of(fall: tuple[float, float, float, float], shape: tuple[int, int]) -> np.ndarray:
    """The light left (1 = all) right of x, falling smoothly from y0 to y1 to the given share."""
    x, y0, y1, share = fall
    down = np.clip(((np.arange(shape[0]) + 0.5) / PACK_K - y0) / (y1 - y0), 0, 1)
    across = np.clip((np.arange(shape[1]) + 0.5) / PACK_K - x + 0.5, 0, 1)
    return 1 - (1 - share) * (down * down * (3 - 2 * down))[:, None] * across[None, :]


def tone_field(frame: np.ndarray, original: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """Gain per place and channel, original over pack, both blurred by TONE_REACH over the sheet alone; at the pack's scale."""
    height, width = original.shape[:2]
    small = frame.reshape(height, PACK_K, width, PACK_K, 3).mean((1, 3))
    body = ndi.binary_erosion(cover.reshape(height, PACK_K, width, PACK_K).min((1, 3)) > 0.99, iterations=TONE_EDGE)
    if not body.any():
        raise ReadingError("the sheet is too small for its tone to be measured")
    rows, columns = ndi.distance_transform_edt(~body, return_distances=False, return_indices=True)

    def soft(image: np.ndarray) -> np.ndarray:
        weight = np.maximum(ndi.gaussian_filter(body.astype(float), TONE_REACH), 1e-6)
        return np.dstack([(ndi.gaussian_filter(image[..., c] * body, TONE_REACH) / weight)[rows, columns] for c in range(3)])

    gain = soft(original) / np.maximum(soft(small), 1e-6)
    return np.dstack([np.asarray(Image.fromarray(gain[..., c].astype(np.float32), "F").resize((width * PACK_K, height * PACK_K), Image.BILINEAR), float) for c in range(3)])


def cut_sheet(sheet: Sheet, frame: np.ndarray, original: np.ndarray) -> tuple[np.ndarray, dict]:
    """RGBA at the pack's scale: the sheet in the original's tone over its shadow."""
    if any(sheet.move):
        frame = np.roll(frame, sheet.move, (1, 0))
    cover = box_cover(sheet.box, sheet.corner, PACK_K, frame.shape[:2]) if sheet.box else paper_cover(frame, sheet.floors, sheet.stack)
    cloth, tone = clean_edge(frame, cover), tone_field(frame, original, cover)
    colour = np.clip(cloth * tone, 0, 255)
    if sheet.fall:
        colour *= fall_of(sheet.fall, cover.shape)[..., None]
    if sheet.pages:
        shade = pages_shade(colour, sheet.pages, PACK_K)[..., None]      # measured before the flap's weave is mended, so nothing outside the flaps moves
        for flap in sheet.flaps:
            cloth = even_foot(cloth, flap, PACK_K)
        colour = np.clip(cloth * tone, 0, 255) * shade
    dark = shadow_of(cover, sheet.shadows, PACK_K)
    alpha = cover + (1 - cover) * dark
    rgb = colour * (cover / np.maximum(alpha, 1e-6))[..., None]

    def means(image: np.ndarray, scale: int) -> list[float]:
        return [round(float(v), 1) for v in region_mean(image, sheet.clear, scale)]

    return np.dstack([rgb, alpha * 255]), {"art": sheet.art, "clear_mean": {"original": means(original, 1), "pack": means(frame, PACK_K), "master": means(colour, PACK_K)}, "cover_units": [round(v / PACK_K, 2) for v in cover_box(cover)]}


def cover_box(cover: np.ndarray) -> tuple[int, int, int, int]:
    rows, columns = np.nonzero((cover > 0.5).any(1))[0], np.nonzero((cover > 0.5).any(0))[0]
    return int(columns[0]), int(rows[0]), int(columns[-1]) + 1, int(rows[-1]) + 1


def picture(path: Path, size: tuple[int, int], mode: str = "RGB") -> np.ndarray:
    if not path.is_file():
        raise ReadingError(f"{path} not found")
    image = Image.open(path).convert(mode)
    if image.size != size:
        raise ReadingError(f"{path}: {image.size}, not {size}")
    return np.asarray(image, float)


def strip_shade(image: np.ndarray) -> np.ndarray:
    """The upper strip's shade (`plank.TOP_SHADE`) as black under everything a finished sheet holds (RGBA, any scale): the desk round the object darkens, a cast shadow there deepens by the same share,
    the object itself stays as it is. Lay it once: a second time would shade the desk twice."""
    rows = (np.arange(image.shape[0]) + 0.5) * UNITS[1] / image.shape[0] - 0.5
    dark = 1 - np.interp(rows, *zip(*pk.TOP_SHADE))[:, None]
    own = image[..., 3] / 255
    alpha = own + (1 - own) * dark
    out = np.dstack([image[..., :3] * (own / np.maximum(alpha, 1e-6))[..., None], alpha * 255])
    return np.where((dark > 0)[..., None], np.clip(np.rint(out), 0, 255), image)


def desk_pictures(wood: np.ndarray, own_steps: bool) -> tuple[np.ndarray, dict[str, np.ndarray]]:
    """The desk (RGB) and its own pictures of the baked steps. The window lays the desk from px 474 (unit 131.67) and a sheet from unit 132, so one column of the desk stays open between the side bar and
    a sheet; it takes the side bar's shade, else the shade of a sheet that brings it breaks there in a light line. The column is the first one of the master and of
    the steps x2-3 and x1-2 whatever they average, so they get their own picture. A window below 1920 x 1080 scales x1-2 and there the sheet covers the column: under a shaded sheet it is one
    pixel darker by a third at 1024 x 768, until the game lays both from one pixel."""
    shaded = pk.shaded(wood)
    desk = wood.copy()
    desk[:, 0] = shaded[:, 0]
    if not own_steps:
        return desk, {}
    from tools.steamwoven_ui import bake, pngio

    def baked(image: np.ndarray, step: str) -> np.ndarray:
        rgba = np.dstack([np.clip(np.rint(image), 0, 255), np.full(image.shape[:2], 255.0)]).astype(np.uint8)
        small = bake.resample(pngio.Image(rgba.shape[1], rgba.shape[0], bytearray(rgba.tobytes())), step)
        return np.frombuffer(bytes(small.data), np.uint8).reshape(small.h, small.w, 4)

    steps = {step: baked(wood, step).copy() for step in ("x2-3", "x1-2", "x1-3")}
    for step in ("x2-3", "x1-2"):
        steps[step][:, :1] = baked(shaded[:, :6], step)[:, :1]
    return desk, steps


def original_art(local_root: Path, folder: str) -> np.ndarray:
    return picture(local_root / "census" / "frames" / folder / "f0.png", UNITS)


def build(local_root: Path, pack_dir: Path, out: Path, own_steps: bool = False) -> dict:
    bare = pk.bare_plank(local_root)
    wood = pk.load(local_root, bare)
    strips = ss.kit_screen(local_root)
    plane, _ = fb.plank_plane(wood, strips)
    desk, steps = desk_pictures(wood[:, SIDE_PX:], own_steps)
    plane[:, SIDE_PX:] = np.clip(np.rint(desk), 0, 255)                                       # the desk: without the strip's shade
    numbers = {"seams": ss.seams_in(strips, plane)}
    images = {ident: np.dstack([fb.crop_piece(plane, *place), np.full((place[3], place[2]), 255.0)]) for ident, place in PIECES.items()}
    cuts = {}
    for ident, sheet in SHEETS.items():
        frame = picture(pack_dir / "interface" / f"{sheet.pack}-f000.png", (UNITS[0] * PACK_K, UNITS[1] * PACK_K))
        cut, cuts[ident] = cut_sheet(sheet, frame, original_art(local_root, sheet.frame))
        images[ident] = strip_shade(lb.scale_to(cut, SHEET_PX)) if sheet.strip else lb.scale_to(cut, SHEET_PX)
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    for ident, image in images.items():
        Image.fromarray(image.astype(np.uint8), "RGBA").save(out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
    for step, image in steps.items():
        from tools.steamwoven_ui import bake, pngio
        bake.write_step_picture(out, step, DESK, pngio.Image(image.shape[1], image.shape[0], bytearray(image.tobytes())), files[DESK])
    record = {"schema": "steamwoven-reading-backdrop/1", "likeness": {"original": pk.likeness(bare, bare), "plank": pk.likeness(wood, bare)}, **numbers, "sheets": cuts, "outputs": files}
    (out / "reading.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    import test_reading_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_reading_backdrop))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    for name in ("--out", "--local-root", "--pack"):
        b.add_argument(name, type=Path)
    shade = sub.add_parser("shade")               # a finished sheet whose art has the upper strip's shade
    shade.add_argument("sheet", type=Path)
    shade.add_argument("--out", type=Path, required=True)
    shade.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-5833" / "candidate"
    if root.resolve() not in out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    if args.command == "shade":
        try:
            sheet = picture(args.sheet, SHEET_PX, "RGBA")
        except ReadingError as error:
            print(f"reading_backdrop: {error}", file=sys.stderr)
            return 2
        out.parent.mkdir(parents=True, exist_ok=True)
        Image.fromarray(strip_shade(sheet).astype(np.uint8), "RGBA").save(out)
        return 0
    pack = args.pack or Path.home() / "Library" / "Application Support" / "Arcanum Steamwoven Game" / "hd-packs" / "interface-redraw-4x"
    try:
        record = build(root, pack, out, own_steps=True)
    except (ReadingError, pk.PlankError, lb.LogbookError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"reading_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("likeness", "seams", "sheets")}, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
