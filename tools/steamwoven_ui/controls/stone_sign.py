"""ARC-UI-3356: the lit signs of the small stone buttons by rule E: Add and Remove (arts 647, 648) and the follower panel's buttons (501, 502, 506 to 509).

    python3 -B tools/steamwoven_ui/controls/stone_sign.py build --out DIR [--local-root DIR] [--pack DIR] [--scale master|pack]
    python3 -B tools/steamwoven_ui/controls/stone_sign.py compare DIR [--local-root DIR]

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). `build` writes the fourteen plates into DIR, an ignored `local/` folder: at the kit's master size,
or (`--scale pack`) at the HD pack's 4 px a unit, for a preview in the game. `compare` prints the mean colours of the light cells, the dark cells and the stone, the original's beside each plate's, reduced to the original's cells.

A sign is a shape with straight edges (`PLUS`, `MINUS`, `UP`, `DOWN`), fitted to the original's cells, filled with the original's own cells as even squares, one a unit. It lies
sunk in the stone: the slot's shadow at its upper left, the lit lip at its lower right, both soft and short; the pressed Add and Remove glow instead, as their frames do.
The stone of 647 and 648 is the old HD pack's frame (the owner kept it, #3206), its old sign filled with stone of the same button and its broad colour the original's;
the stone of the panel's buttons is the accepted slab of art 568 (`small-sheets/plate-schem-slab.png`) with the original's own light and dark patches; the rivets of 501 and 502 are the old HD pack's,
the scroll arrows have none, as in the original.

No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402

SAMPLES = 8                                       # each pixel is the mean of 8 x 8 points: the edges of shape and cells are even
SLAB = ("small-sheets/plate-schem-slab.png", 35.0, (60, 60))   # the slab of art 568: px a unit it is read at, and the corner it is read from


def _arm() -> list[tuple[float, float]]:
    """One arm of the Add sign, pointing up from the centre: 3 units wide, flared to 5 one unit before its end."""
    return [(-1.5, -1.5), (-1.5, -5.2), (-2.5, -5.65), (-2.5, -6.35), (-1.5, -7.5), (1.5, -7.5), (2.5, -6.35), (2.5, -5.65), (1.5, -5.2)]


def _turned(points, quarter: int):
    for _ in range(quarter):
        points = [(-y, x) for x, y in points]
    return points


PLUS = [(15.5 + x, 15.5 + y) for q in range(4) for x, y in _turned(_arm(), q)]
MINUS = [(9.0, 14.0), (10.15, 13.0), (10.85, 13.0), (11.3, 14.0), (19.7, 14.0), (20.15, 13.0), (20.85, 13.0), (22.0, 14.0),
         (22.0, 17.0), (20.85, 18.0), (20.15, 18.0), (19.7, 17.0), (11.3, 17.0), (10.85, 18.0), (10.15, 18.0), (9.0, 17.0)]
UP = [(17.5, 3.0), (23.5, 9.0), (11.5, 9.0)]
DOWN = [(9.5, 4.0), (21.5, 4.0), (15.5, 10.0)]
UP_SHADE, DOWN_SHADE = ((-0.8, 0.0),), ((0.0, -0.8), (-0.35, 0.0))      # one slope in shadow; the shadow under the slot's upper edge


@dataclass(frozen=True)
class Button:
    name: str
    folder: str
    units: tuple[int, int]
    master: tuple[int, int]
    shape: tuple
    states: dict
    shade: tuple = ((-0.85, -0.85), (-0.85, 0.0), (0.0, -0.85))   # units: where the slot's shadow lies beside the shape
    rivets: str | None = None                     # the pack's folder of the frame the rivets are taken from
    screen: str | None = None                     # the pack's folder of the frames; None: the slab


BUTTONS = (
    Button("spelltech_add", "647-SpellTech_Add", (32, 32), (114, 114), tuple(PLUS), {"": 0, "_pressed": 1, "_hover": 2}, screen="interface/character-sheet/panels"),
    Button("spelltech_minus", "648-SpellTech_Minus", (32, 32), (114, 114), tuple(MINUS), {"": 0, "_pressed": 1, "_hover": 2}, screen="interface/character-sheet/buttons"),
    Button("follow_scroll_up", "506-Follow_Scroll_up", (33, 13), (120, 48), tuple(UP), {"": 0, "_pressed": 1}, UP_SHADE),
    Button("follow_scroll_up_off", "507-Follow_Scroll_up_OFF", (33, 13), (120, 48), tuple(UP), {"": 0}, UP_SHADE),
    Button("follow_scroll_dwn", "508-Follow_Scroll_dwn", (34, 13), (120, 48), tuple(DOWN), {"": 0, "_pressed": 1}, DOWN_SHADE),
    Button("followerarrow_dwn", "501-FollowerArrow_DWN", (67, 13), (240, 48), tuple((x + 17, y) for x, y in DOWN), {"": 0}, DOWN_SHADE, "interface/followers/buttons"),
    Button("followerarrow_up", "502-FollowerArrow_UP", (67, 13), (240, 48), tuple((x + 15, y + 1) for x, y in UP), {"": 0}, UP_SHADE, "interface/followers/buttons"),
    Button("follow_scroll_dwn_off", "509-Follow_Scroll_dwn_OFF", (34, 13), (120, 48), tuple(DOWN), {"": 0}, DOWN_SHADE),
)

RIVETS = ((6.1, 7.0), (59.3, 6.8))                # units: the middle of each rivet in the pack's frames of 501 and 502
RIVET = 2.55                                      # units: how far from its middle a rivet is taken


def grid(units, size, samples: int = SAMPLES):
    """The points of a picture of `size` px, in units, `samples` across each pixel."""
    x = (np.arange(size[0] * samples) + 0.5) * units[0] / (size[0] * samples)
    y = (np.arange(size[1] * samples) + 0.5) * units[1] / (size[1] * samples)
    return np.meshgrid(x, y)


def inside(shape, xx, yy) -> np.ndarray:
    """The points inside a polygon (even-odd rule)."""
    held = np.zeros(xx.shape, bool)
    for (x0, y0), (x1, y1) in zip(shape, tuple(shape[1:]) + (shape[0],)):
        if y0 != y1:
            held ^= ((y0 <= yy) != (y1 <= yy)) & (xx < x0 + (yy - y0) * (x1 - x0) / (y1 - y0))
    return held


def reduced(plane: np.ndarray, samples: int = SAMPLES) -> np.ndarray:
    h, w = plane.shape[0] // samples, plane.shape[1] // samples
    return plane.reshape(h, samples, w, samples, -1).mean((1, 3))


def coverage(shape, units, size, move=(0.0, 0.0)) -> np.ndarray:
    xx, yy = grid(units, size)
    return reduced(inside(shape, xx - move[0], yy - move[1]).astype(float))[..., 0]


def sign_cells(shape, units) -> np.ndarray:
    """The original's cells that belong to the sign: at least half of the cell lies in the shape."""
    return coverage(shape, units, units) >= 0.4999


def cell_colours(art: np.ndarray, cells: np.ndarray) -> np.ndarray:
    """The sign's colour at every cell: the original's own; a cell beside the sign takes the nearest sign cell of its own kind (light or dark), so the squares go on evenly to the slanted edge."""
    out = art.copy()
    yy, xx = np.indices(cells.shape)
    for kind in (0, 1):
        same = (xx + yy) % 2 == kind
        near = ndi.distance_transform_edt(~(cells & same), return_distances=False, return_indices=True)
        out[same] = art[near[0][same], near[1][same]]
    return out


def sign_picture(art: np.ndarray, shape, units, size) -> tuple[np.ndarray, np.ndarray]:
    """The sign's colour and coverage at `size`: whole cells, none resampled."""
    xx, yy = grid(units, size)
    colours = cell_colours(art, sign_cells(shape, units))[yy.astype(int), xx.astype(int)]
    held = inside(shape, xx, yy).astype(float)
    cover = reduced(held)[..., 0]
    colour = reduced(colours * held[..., None]) / np.maximum(cover, 1e-6)[..., None]
    return np.where(cover[..., None] > 0, colour, 0), cover


def blurred(plane: np.ndarray, sigma, weight: np.ndarray | None = None) -> np.ndarray:
    """A Gaussian over x and y; with `weight` only of the points that count."""
    sigma = (sigma, sigma) if np.isscalar(sigma) else sigma
    if weight is None:
        return np.dstack([ndi.gaussian_filter(plane[..., c], sigma, mode="nearest") for c in range(plane.shape[2])])
    held = np.maximum(ndi.gaussian_filter(weight.astype(float), sigma, mode="nearest"), 1e-6)
    return np.dstack([ndi.gaussian_filter(plane[..., c] * weight, sigma, mode="nearest") / held for c in range(plane.shape[2])])


def enlarged(plane: np.ndarray, size, how=Image.BICUBIC) -> np.ndarray:
    return np.dstack([np.asarray(Image.fromarray(plane[..., c].astype(np.float32), "F").resize(size, how)) for c in range(plane.shape[2])])


def broad(art: np.ndarray, away: np.ndarray, size, sigma: float) -> np.ndarray:
    """The original's broad colour at `size`, read without the cells of `away` (the sign and its shadow, the rim)."""
    return enlarged(blurred(art, sigma, ~away), size)


def laid(ground: np.ndarray, colour, alpha: np.ndarray) -> np.ndarray:
    return ground + (np.asarray(colour, float) - ground) * alpha[..., None]


def sunk(ground: np.ndarray, art: np.ndarray, b: Button, size, *, shadow: float, lip: float) -> np.ndarray:
    """The sign in its slot: the wall in shadow at the upper left, the lit lip at the lower right (its colour the original's own cells there), then the cells."""
    px = size[0] / b.units[0]
    cells = sign_cells(b.shape, b.units)
    colour, cover = sign_picture(art, b.shape, b.units, size)
    below = coverage(b.shape, b.units, size, (0.95, 0.95))
    below = ndi.gaussian_filter(below, 0.25 * px) * (1 - cover)
    beside = ~cells & (np.roll(cells, (0, 1), (0, 1)) | np.roll(cells, (1, 0), (0, 1)) | np.roll(cells, (1, 1), (0, 1)))
    lit = enlarged(blurred(art, 0.7, beside), size)
    ground = ground + (lit - ground) * (lip * below)[..., None]
    above = np.maximum.reduce([coverage(b.shape, b.units, size, move) for move in b.shade])
    above = ndi.gaussian_filter(above, 0.22 * px)
    ground = laid(ground, (8, 8, 8), shadow * above * (1 - np.clip(below * 1.2, 0, 1)))
    # the slot's wall throws a short shade on the sign's own upper left edge
    shade = 1 - 0.30 * np.clip(1 - ndi.gaussian_filter(coverage(b.shape, b.units, size, (0.35, 0.35)), 0.12 * px), 0, 1)
    return ground * (1 - cover[..., None]) + colour * shade[..., None] * cover[..., None]


def glowing(ground: np.ndarray, art: np.ndarray, b: Button, size) -> np.ndarray:
    """The pressed sign: its cells, and round it the red light the original's frame throws on the stone (what its red has over its green and blue, broad)."""
    cells = sign_cells(b.shape, b.units)
    colour, cover = sign_picture(art, b.shape, b.units, size)
    red = np.clip(art[..., 0] - art[..., 1:].mean(-1), 0, None) * ~cells
    light = enlarged(blurred(red[..., None], 0.55, ~cells), size)[..., 0]
    glow = ground + np.clip(light, 0, 255)[..., None] * np.array([1.0, 0.0, 0.0])
    return glow * (1 - cover[..., None]) + colour * cover[..., None]


# --- the stones -------------------------------------------------------------------------------------------------------------------------------

def mixed(under: np.ndarray, over: np.ndarray, box, units, size, soft: float) -> np.ndarray:
    """`over` laid on `under` inside a box (units) with a soft edge."""
    xx, yy = grid(units, size, 1)
    near = np.minimum(np.minimum(xx - box[0], box[2] - xx), np.minimum(yy - box[1], box[3] - yy))
    share = np.clip(near / soft + 0.5, 0, 1)[..., None]
    return under * (1 - share) + over * share


def moved(plane: np.ndarray, dx: float, dy: float, units, size) -> np.ndarray:
    return np.roll(plane, (round(dy * size[1] / units[1]), round(dx * size[0] / units[0])), (0, 1))


def bare_stones(add: np.ndarray, minus: np.ndarray, size) -> dict:
    """The pack's two idle buttons without their signs. Each takes the other's stone where its own sign lay; the middle, where both have one, is stone from above and below Remove's sign."""
    units = (32, 32)
    upper = mixed(minus, moved(minus, 0, 5.6, units, size), (7.2, 11.2, 24.4, 15.6), units, size, 1.0)
    clean_minus = mixed(upper, moved(minus, 0, -5.8, units, size), (7.2, 15.4, 24.4, 19.8), units, size, 1.0)
    clean_add = mixed(add, clean_minus, (6.8, 6.4, 25.0, 25.4), units, size, 1.6)
    return {"spelltech_add": clean_add, "spelltech_minus": clean_minus}


PANEL = (4.6, 4.6, 27.2, 27.2)                   # units: the sunk field of 647 and 648
GRAIN = 1.35                                     # the slab's fine relief is this much stronger: its own light and dark patches are taken out for the original's
WIDE_GRAIN = 1.6                                 # 501 and 502 read the slab at a smaller scale, which softens it
TONE = 2.4                                       # units: how broad the original's colour is laid on a stone


def clear_of(b: Button, grow: int) -> np.ndarray:
    return ndi.binary_dilation(sign_cells(b.shape, b.units), np.ones((3, 3), bool), iterations=grow)


def toned(stone: np.ndarray, art: np.ndarray, away: np.ndarray, size, units, sigma: float, strength: float = 1.0) -> np.ndarray:
    """The stone's own detail on the original's broad colour."""
    px = size[0] / units[0]
    want, have = broad(art, away, size, sigma), blurred(stone, sigma * px)
    return stone * np.clip((np.maximum(want, 1) / np.maximum(have, 1)), 0.2, 4) ** strength


def framed_pack(image: np.ndarray, units, size) -> np.ndarray:
    """The pack's frame without the pale line one pixel wide its enlarging left along the outer edge: there the original is black."""
    xx, yy = grid(units, size, 1)
    near = np.minimum(np.minimum(xx, units[0] - xx), np.minimum(yy, units[1] - yy))
    return image * np.clip((near - 0.7) / 0.3, 0, 1)[..., None] + 4.0 * np.clip(1 - (near - 0.7) / 0.3, 0, 1)[..., None]


def pack_stone(b: Button, state: str, frames: dict, arts: dict, size) -> np.ndarray:
    """647 and 648: the pack's rim (the pressed one of its own frame, hover the idle one, as in the original), the clean field of the idle one, both read as light only and given the original's broad colour (the pack's brown goes)."""
    bare = frames["bare"][b.name]
    stone = mixed(frames[b.name, state], bare, PANEL, b.units, size, 0.5) if state == "_pressed" else bare
    return toned(framed_pack(stone, b.units, size), arts[""], clear_of(b, 1), size, b.units, TONE) if state != "_pressed" else pressed_tone(stone, arts, b, size)


def pressed_tone(stone: np.ndarray, arts: dict, b: Button, size) -> np.ndarray:
    # the field keeps the idle button's colour (the red light is laid on it); the rim takes the pressed frame's, which the glow does not reach
    xx, yy = np.meshgrid(np.arange(b.units[0]) + 0.5, np.arange(b.units[1]) + 0.5)
    field = (xx > PANEL[0]) & (xx < PANEL[2]) & (yy > PANEL[1]) & (yy < PANEL[3])
    grey = arts["_pressed"][..., 1:].mean(-1, keepdims=True) * np.array([1.0, 0.97, 1.03])
    art = np.where(field[..., None], arts[""], grey)
    return toned(framed_pack(stone, b.units, size), art, clear_of(b, 1), size, b.units, TONE)


def slab_cut(slab: np.ndarray, units, size) -> np.ndarray:
    """The slab at `size`. A button wider than the slab takes two pieces of it, their soft join in the middle, under the sign."""
    scale, (x, y) = SLAB[1], SLAB[2]
    across = slab.shape[1] - 2 * x
    if units[0] * scale > across:                 # two pieces, each two units over the middle
        scale = min(scale, across / (units[0] / 2 + 2))
    wide = min(units[0], across / scale)

    def piece(top: int) -> np.ndarray:
        cut = slab[top:top + round(units[1] * scale), x:x + round(wide * scale)]
        return enlarged(cut, (round(size[0] * wide / units[0]), size[1]), Image.LANCZOS)
    left = piece(y)
    if left.shape[1] >= size[0]:
        return left
    right = piece(y + 500)
    share = np.clip((np.arange(size[0]) + 0.5 - size[0] / 2) / (3.0 * size[0] / units[0]) + 0.5, 0, 1)[None, :, None]
    first, second = np.zeros((size[1], size[0], 3)), np.zeros((size[1], size[0], 3))
    first[:, :left.shape[1]], second[:, -right.shape[1]:] = left, right
    return first * (1 - share) + second * share


def riveted(ground: np.ndarray, frame: np.ndarray, b: Button, size) -> np.ndarray:
    """The two rivets of the pack's frame on the stone, each with a short soft shadow to the lower right."""
    xx, yy = grid(b.units, size)
    px = size[0] / b.units[0]
    for x, y in RIVETS:
        shadow = ndi.gaussian_filter(reduced((np.hypot(xx - x - 0.6, yy - y - 0.6) < RIVET).astype(float))[..., 0], 0.45 * px)
        ground = laid(ground, (8, 8, 8), 0.6 * shadow)
        cover = reduced((np.hypot(xx - x, yy - y) < RIVET).astype(float))
        ground = ground * (1 - cover) + frame * cover
    return ground


def slab_stone(slab: np.ndarray, art: np.ndarray, b: Button, size, *, pressed: bool) -> np.ndarray:
    """The panel's buttons: the slab with the original's patches, a lit edge at the top and the left and the dark side at the right and, but for the wide one (501, 502), the bottom; pressed the dark side is at the top and the left too."""
    units = b.units
    stone = slab_cut(slab, units, size)
    away = clear_of(b, 1)
    if b.rivets:
        ux, uy = grid(units, units, 1)
        for x, y in RIVETS:
            away |= np.hypot(ux - x, uy - y) < RIVET + 1.4
    away[0], away[:, 0], away[:, -1] = True, True, True
    away[-1] |= not b.rivets                      # the wide button's stone goes on to its lower edge in the original; only its right side is black
    soft = blurred(stone, 0.8 * size[0] / units[0])
    stone = np.clip(toned(np.clip(soft + (stone - soft) * (WIDE_GRAIN if b.rivets else GRAIN), 1, 255), art, away, size, units, 1.1), 0, 255)
    xx, yy = grid(units, size, 1)
    left, top, right, bottom = xx, yy, units[0] - xx, units[1] - yy
    # the lit edge: the original's own colours along it, the slab's grain in it, its inner side soft
    grain = np.clip(stone.mean(-1) / np.maximum(blurred(stone, 1.0 * size[0] / units[0]).mean(-1), 1), 0.75, 1.3)
    top_light = enlarged(blurred(art[:1].repeat(units[1], 0), (0, 2.0)), size)
    left_light = enlarged(blurred(art[:, :1].repeat(units[0], 1), (2.0, 0)), size)
    if pressed:
        dark = np.maximum(np.clip((1.45 - top) / 0.7, 0, 1), np.clip((1.45 - left) / 0.7, 0, 1))
        stone = stone * (1 - dark[..., None])
    else:
        edge = np.where(top < left, np.clip((1.05 - top) / 0.45, 0, 1), np.clip((1.05 - left) / 0.45, 0, 1))
        colour = np.where((top < left)[..., None], top_light, left_light)
        stone = stone * (1 - edge[..., None]) + np.clip(colour * grain[..., None], 0, 235) * edge[..., None]
    side = np.clip((1.3 - right) / 0.6, 0, 1)
    if not b.rivets:
        side = np.maximum(side, np.clip((1.3 - bottom) / 0.6, 0, 1))
    return stone * (1 - side[..., None]) + 2.0 * side[..., None]


def art_frame(frames: Path, b: Button, number: int) -> np.ndarray:
    return np.asarray(Image.open(frames / b.folder / f"f{number}.png").convert("RGB")).astype(float)


def compose(local_root: Path, pack: Path, scale: str = "master") -> dict:
    """Every plate as an opaque RGB picture."""
    census = local_root / "census" / "frames"
    stones: dict = {}
    square = (114, 114) if scale == "master" else (128, 128)
    for b in BUTTONS:
        if b.screen:
            for state, number in ((s, n) for s, n in b.states.items() if s != "_hover"):
                stones[b.name, state] = np.asarray(Image.open(pack / b.screen / f"{b.name}-f{number:03d}.png").convert("L").convert("RGB").resize(square, Image.LANCZOS)).astype(float)
    stones["bare"] = bare_stones(stones["spelltech_add", ""], stones["spelltech_minus", ""], square)
    slab = np.asarray(Image.open(local_root / SLAB[0]).convert("RGB")).astype(float)
    out = {}
    for b in BUTTONS:
        size = b.master if scale == "master" else (b.units[0] * 4, b.units[1] * 4)
        arts = {state: art_frame(census, b, number) for state, number in b.states.items()}
        for state, art in arts.items():
            if b.screen:
                ground = pack_stone(b, state, stones, arts, size)
                image = glowing(ground, art, b, size) if state == "_pressed" else sunk(ground, art, b, size, shadow=0.95, lip=0.7)
            else:
                ground = slab_stone(slab, art, b, size, pressed=state == "_pressed")
                if b.rivets:
                    frame = Image.open(pack / b.rivets / f"{b.name}-f000.png").convert("RGB").resize(size, Image.LANCZOS)
                    ground = riveted(ground, np.asarray(frame).astype(float), b, size)
                image = sunk(ground, art, b, size, shadow=0.8, lip=1.0)
            out[f"plate.{b.name}{state}"] = np.clip(np.rint(image), 0, 255).astype(np.uint8)
    return out


def differences(image: np.ndarray, art: np.ndarray, b: Button) -> dict:
    """The plate reduced to the original's cells against the original: the mean colours of the light cells, the dark cells and the stone."""
    small = np.asarray(Image.fromarray(image).resize(b.units, Image.BOX)).astype(float)
    cells = sign_cells(b.shape, b.units)
    yy, xx = np.indices(cells.shape)
    kinds = [cells & ((xx + yy) % 2 == k) for k in (0, 1)]
    light, dark = sorted(kinds, key=lambda k: -art[k].mean())
    stone = ~clear_of(b, 1)
    stone[0], stone[-1], stone[:, 0], stone[:, -1] = False, False, False, False
    return {name: (art[k].mean(0).round().astype(int).tolist(), small[k].mean(0).round().astype(int).tolist()) for name, k in (("light", light), ("dark", dark), ("stone", stone))}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("command", choices=("build", "compare"))
    parser.add_argument("folder", nargs="?", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--local-root", type=Path)
    parser.add_argument("--pack", type=Path, default=Path.home() / "Library/Application Support/Arcanum Steamwoven Game/hd-packs/interface-redraw-4x")
    parser.add_argument("--scale", choices=("master", "pack"), default="master")
    args = parser.parse_args(argv)
    root = args.local_root or fb.default_local_root()
    folder = args.out or args.folder
    if folder is None:
        parser.error("a folder is needed (--out DIR, or compare DIR)")
    if args.command == "build":
        if root.resolve() not in folder.resolve().parents:
            parser.error(f"--out must lie in the ignored {root}")
        folder.mkdir(parents=True, exist_ok=True)
        for ident, image in compose(root, args.pack, args.scale).items():
            Image.fromarray(image).convert("RGBA").save(folder / f"{ident}.png")
            print(ident, image.shape[1], image.shape[0])
        return 0
    for b in BUTTONS:
        for state, number in b.states.items():
            image = np.asarray(Image.open(folder / f"plate.{b.name}{state}.png").convert("RGB"))
            print(f"{b.name}{state}", differences(image, art_frame(root / "census" / "frames", b, number), b))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
