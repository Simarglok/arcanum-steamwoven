"""ARC-UI-6007: the wood of the menu screens' top strip, `board.charcreatetopbar` (art 336), without what was left drawn on it.

    python3 -B tools/steamwoven_ui/menus/menu_board_clean.py build --out DIR --plates DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/menus/menu_board_clean.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). It reads the board of ARC-UI-3260 from `<local root>/masters` or, once the new one is installed, from
`<local root>/backup-pre-ARC-UI-6007/masters`, and the wood it was made of (batch B-BOARD), all pinned by hash; it writes only below the ignored `local/steamwoven-ui`. `--plates` holds the two iron
plates of ARC-UI-5988: the light of the wood is measured with them in place.

What is taken away, and how:

- **Bands where the iron was cut out.** `hardware_build.py` filled the place of the old plates with mirrored rows; where the plates of today end earlier, flat bands, a tan and black dash and a doubled
  scratch show. There the drawn wood of B-BOARD comes back; where that has iron itself, the board's own quiet grain goes on.
- **The old right plate's dark on the wood.** The plate brings its own shadow, so within `BAND` units of it the wood takes the light of art 336, broadly (`relit`), never pixel by pixel.
- **Dots.** The compose step took single red and black pixels of the original's wood for brass and pasted them in, enlarged. There the drawn wood comes back too.

The foot (`FOOT`: the strip's black and navy line) and every other pixel stay. No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

BOARD = "board.charcreatetopbar"
K, WIDTH, HEIGHT, UNITS = 3.6, 2880, 150, (800, 41)          # master px a unit; the strip's rows are drawn over 41 units
FOOT = 144                                       # row: from here on the strip's dark line over the window
LUMA = np.array([0.299, 0.587, 0.114])
INPUTS = {"wood": ("work/B-BOARD/charcreate/a-board-charcreatetopbar.png", "2895986a3764"), "cut": ("work/B-HARDWARE/strips/board-charcreatetopbar-erase.png", "37c893ca283c"),
          "art": ("census/frames/336-CharCreateTopBar/f0.png", "3e2e4d7aac80")}
BOARD_HASH = "822bd5154fd2"
# the strip's parts and their places, px, as the game laid them when the board was made (since ARC-UI-5885 each rivet is its own part)
LAYERS = (("hardware.menu_plate_left", 0, 0), ("hardware.menu_plate_right", 1914, 0), ("hardware.hud_top_rivet", 846, 0), ("hardware.hud_top_rivet", 786, 108),
          ("hardware.hud_top_rivet", 1992, 0), ("hardware.hud_top_rivet", 2052, 114))
PLACE = (slice(0, 33), slice(1868, 1916))        # rows, columns: the wood left of the right plate's tip (x 519 to 532, y 0 to 9), relit too
FIELD = (520, 0, 532, 9)                         # x0, y0, x1, y1, units: the place of #6007, whose light must stay within 8 levels of the art's
BAND = 15                                        # units
MIDDLE = (1010, 1880)                            # columns with no iron
DOT, FOOT_DOT = 4, 12                            # levels a dot stands off the drawn wood, at least; in the last three rows, where the wood already fades to the foot
QUIET = (slice(30, 80), slice(1560, 1700))       # rows, columns: quiet grain of the board
TILE_AT = 1893                                   # column where that piece starts, so that its turn does not show at the plates
GRAIN = 1.7                                      # its strength where it stands for wood that was never drawn
GRAIN_RANGE = (0.82, 1.2)                        # no scratch of its own
LEVEL = 1.8                                      # px along the grain over which that grain is drawn out, so it runs level
SPOILT = 8                                       # px beside the right plate's iron where the drawn wood holds its glow and dark
BROAD = (6, 14)                                  # px down and along the grain
LIGHT, COLOUR = (1.2, 2.2), (3, 6)               # units of art 336 over which its light and its colour are compared
LIGHT_RANGE, COLOUR_RANGE = (0.7, 1.4), (0.96, 1.04)
ROUNDS = 5


class BoardError(Exception):
    """An input that cannot be used."""


def soft(image: np.ndarray, sigma, where: np.ndarray | None = None) -> np.ndarray:
    """The picture (rows x columns x channels) smoothed; with `where` only over those places."""
    if where is None:
        return np.dstack([ndi.gaussian_filter(image[..., i], sigma) for i in range(image.shape[2])])
    share = where.astype(float)
    return soft(image * share[..., None], sigma) / np.maximum(ndi.gaussian_filter(share, sigma), 1e-6)[..., None]


def laid(board: np.ndarray, parts: list) -> np.ndarray:
    """The board (RGB) with its parts (RGBA, x, y) over it."""
    out = board.copy()
    for part, x, y in parts:
        height = min(part.shape[0], out.shape[0] - y)
        place, alpha = np.s_[y:y + height, x:x + part.shape[1]], part[:height, :, 3:] / 255
        out[place] = out[place] * (1 - alpha) + part[:height, :, :3] * alpha
    return out


def cover_of(shape: tuple, parts: list) -> np.ndarray:
    """How much of the board its parts hide, their shadows included."""
    return 1 - (laid(np.full(shape, 255.0), parts) - laid(np.zeros(shape), parts)).max(2) / 255


def pasted(board: np.ndarray, wood: np.ndarray, cut: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The drawn wood in the board's tone, and how far each pixel of the board stands off it."""
    off = board - wood
    tone = np.dstack([ndi.median_filter(np.where(cut, 0, off[..., i]), (15, 41)) for i in range(3)])
    return wood + tone, np.abs(off - tone).max(2)


def toned(board: np.ndarray, wood: np.ndarray, trusted: np.ndarray) -> np.ndarray:
    """The drawn wood with the board's tone carried on from the trusted pixels into the places cut out."""
    share = ndi.gaussian_filter(trusted.astype(float), (8, 20))
    shift = soft(board - wood, (8, 20), trusted)
    return wood + np.where(share[..., None] > 1e-4, shift, np.median((board - wood)[trusted], 0))


def iron_of(wood: np.ndarray) -> np.ndarray:
    """Where the drawn wood shows iron or the black round it: grey, off the middle."""
    grey = ndi.gaussian_filter(wood[..., 0] - wood[..., 2], 2.0) < 7
    grey[:, MIDDLE[0]:MIDDLE[1]] = False
    grey = ndi.binary_dilation(ndi.binary_opening(grey, iterations=2), iterations=5)
    grey[FOOT - 1:] = grey[FOOT - 2]
    return grey


def regrown(wood: np.ndarray, iron: np.ndarray, right: np.ndarray) -> np.ndarray:
    """The drawn wood with the board's own quiet grain, at the light of the wood beside it, where the iron was."""
    quiet = wood[QUIET]
    share = quiet / np.maximum(np.dstack([ndi.gaussian_filter(quiet[..., i], BROAD, mode="reflect") for i in range(3)]), 1)
    rows, columns = np.arange(wood.shape[0]) % (2 * quiet.shape[0]), (np.arange(wood.shape[1]) - TILE_AT) % (2 * quiet.shape[1])
    rows, columns = np.minimum(rows, 2 * quiet.shape[0] - 1 - rows), np.minimum(columns, 2 * quiet.shape[1] - 1 - columns)
    grain = np.dstack([ndi.gaussian_filter1d(share[np.ix_(rows, columns)][..., i], LEVEL, axis=1) for i in range(3)])
    fill = soft(wood, BROAD, ~iron) * np.clip(1 + (grain - 1) * GRAIN, *GRAIN_RANGE)
    lead = [ndi.gaussian_filter(ndi.binary_dilation(iron, iterations=wide).astype(float), over) for wide, over in ((3, 2.5), (5, 3.5))]
    mix = np.where(iron, 1, np.where(right, lead[1], lead[0]))[..., None]
    return wood * (1 - mix) + fill * mix


def small(image: np.ndarray) -> np.ndarray:
    """The strip at one pixel a unit."""
    return np.dstack([np.asarray(Image.fromarray(image[..., i].astype(np.float32), "F").resize(UNITS, Image.BOX), float) for i in range(image.shape[2])])


def depth(mask: np.ndarray, hidden: np.ndarray) -> np.ndarray:
    """Units from each place of the mask to its edge; the strip's upper side and the hidden places are no edge."""
    above = ((20, 0), (0, 0))
    return ndi.distance_transform_edt(np.pad(mask | hidden, above, mode="edge"))[20:] / K


def wood_of(art: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """The units where both the art and the strip show wood: no iron, no black line, not the foot."""
    bare = (small(cover[..., None])[..., 0] < 0.6) & (art @ LUMA > 14) & (art[..., 2] < art[..., 0] - 4)
    bare[38:] = False
    return bare


def worst_field(board: np.ndarray, art: np.ndarray, parts: list, place: tuple = FIELD) -> float:
    """The largest difference in light from the art over every field of 4 x 4 units inside the place, the strip put together. Only wood counts: units of the plate's tip in a field are left out."""
    bare, off = wood_of(art, cover_of(board.shape, parts)), (small(laid(board, parts)) - art) @ LUMA
    x0, y0, x1, y1 = place
    fields = [np.s_[y:y + 4, x:x + 4] for y in range(y0, y1 - 3) for x in range(x0, x1 - 3)]
    return max(abs(off[field][bare[field]].mean()) for field in fields if bare[field].sum() >= 4)


def relit(board: np.ndarray, art: np.ndarray, parts: list, zone: np.ndarray, fresh: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """The board whose zone has, with the parts laid over it, the broad light of the art."""
    bare = wood_of(art, cover)
    hidden = cover > 0.6
    lead = np.where(fresh, np.maximum(np.clip(depth(zone, hidden) / 2.5, 0, 1), np.clip(depth(fresh, hidden) / 1.5, 0, 1)), np.clip(depth(zone, hidden) / 2.5, 0, 1))
    out, light, colour = board, np.ones(bare.shape), np.ones((*bare.shape, 3))

    def ratio(now: np.ndarray, sigma) -> np.ndarray:
        near = ndi.gaussian_filter(bare.astype(float), sigma)[..., None] > 0.02
        return np.where(near, soft(art, sigma, bare) / np.maximum(soft(now, sigma, bare), 1), 1)

    for _ in range(ROUNDS):
        now = small(laid(out, parts))
        lit = ratio(np.dstack([now @ LUMA] * 3), LIGHT) @ LUMA
        tint = ratio(now, COLOUR)
        tint = tint / (tint @ LUMA)[..., None]
        light, colour = np.clip(light * lit, *LIGHT_RANGE), np.clip(colour * tint, *COLOUR_RANGE)
        gain = light[..., None] * colour
        gain = np.dstack([np.asarray(Image.fromarray(gain[..., i].astype(np.float32), "F").resize(board.shape[1::-1], Image.BICUBIC), float) for i in range(3)])
        out = np.where(zone[..., None], board * (1 + (gain - 1) * lead[..., None]), board)
    return np.clip(out, 0, 255)


def cleaned(board: np.ndarray, wood: np.ndarray, cut: np.ndarray, art: np.ndarray, parts: list) -> tuple[np.ndarray, dict]:
    """The board (RGB) without its leftovers, and the masks of what changed."""
    cover = cover_of(board.shape, parts)
    seen, right, over = cover < 0.97, np.broadcast_to(np.arange(WIDTH) > WIDTH // 2, cut.shape), np.broadcast_to(np.arange(HEIGHT)[:, None] < FOOT, cut.shape)
    drawn, off = pasted(board, wood, cut)
    iron = iron_of(wood)
    fresh = (cut & ndi.binary_dilation(seen, iterations=5) | ndi.binary_dilation(iron, iterations=SPOILT + 11) & right & seen) & over
    zone = fresh | (ndi.distance_transform_edt(cover < 0.6) / K < BAND) & (np.arange(WIDTH) > MIDDLE[1]) & seen & over
    zone[PLACE] = True
    least = np.where(np.arange(HEIGHT)[:, None] < FOOT - 3, DOT, FOOT_DOT)
    lighter = ((drawn - board) @ LUMA > 0) | (np.arange(HEIGHT)[:, None] < FOOT - 3)      # at the foot a dot is dark; the drawn wood's own dark there stays out
    dots = ndi.binary_dilation((off > least) & lighter & ~cut & over) & lighter & ~cut & (cover < 0.5) & over
    iron = np.where(right, ndi.binary_dilation(iron, iterations=SPOILT), iron)
    source = regrown(toned(board, wood, ~cut & (off < 3)), iron, right)
    out = np.where(dots[..., None], drawn, board)
    out = relit(np.where(fresh[..., None], source, out), art, parts, zone, fresh, cover)
    return np.where((zone | dots)[..., None], np.rint(out), board), {"zone": zone, "dots": dots & ~zone}


def picture(path: Path, pinned: str | None, mode: str) -> np.ndarray:
    if not path.is_file() or pinned and not hashlib.sha256(path.read_bytes()).hexdigest().startswith(pinned):
        raise BoardError(f"missing or another picture: {path.parent.name}/{path.name}")
    return np.asarray(Image.open(path).convert(mode), float)


def old_board(local_root: Path) -> np.ndarray:
    for folder in (local_root / "backup-pre-ARC-UI-6007" / "masters", local_root / "masters"):
        try:
            return picture(folder / f"{BOARD}.png", BOARD_HASH, "RGBA")
        except BoardError:
            continue
    raise BoardError(f"the board of ARC-UI-3260 is not there: {BOARD}.png")


def parts_of(local_root: Path, plates: Path) -> list:
    return [(picture((plates if "plate" in name else local_root / "masters") / f"{name}.png", None, "RGBA"), x, y) for name, x, y in LAYERS]


def build(local_root: Path, plates: Path, out: Path) -> dict:
    board = old_board(local_root)
    wood, cut, art = (picture(local_root / INPUTS[name][0], INPUTS[name][1], mode) for name, mode in (("wood", "RGB"), ("cut", "L"), ("art", "RGB")))
    parts = parts_of(local_root, plates)
    result, masks = cleaned(board[..., :3], wood, cut > 127, art, parts)
    out.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.dstack([result, board[..., 3]]).astype(np.uint8), "RGBA").save(out / f"{BOARD}.png")
    changed = (result != board[..., :3]).any(2)
    return {"changed": int(changed.sum()), "in the zones at the plates": int((changed & masks["zone"]).sum()), "in dots": int((changed & masks["dots"]).sum()),
            "dots": int(ndi.label(masks["dots"], np.ones((3, 3)))[1]), "elsewhere": int((changed & ~masks["zone"] & ~masks["dots"]).sum()),
            "worst field of wood at the right tip, levels": round(float(worst_field(result, art, parts)), 2)}


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.menus import test_menu_board_clean
    return 0 if unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_menu_board_clean)).wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    command = sub.add_parser("build")
    command.add_argument("--out", type=Path, required=True)
    command.add_argument("--plates", type=Path, required=True)
    command.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or prompt_library.default_local_root()
    if root.resolve() not in args.out.resolve().parents:
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    try:
        print(build(root, args.plates, args.out))
    except BoardError as error:
        print(f"menu_board_clean: {error}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
