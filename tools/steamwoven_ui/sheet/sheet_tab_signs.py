"""ARC-UI-5961: the signs of the character sheet's three round tabs (arts 34, 35, 36) by rule E, at rest, under the pointer and pressed.

    python3 -B tools/steamwoven_ui/sheet/sheet_tab_signs.py build --masters DIR --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/sheet/sheet_tab_signs.py measure DIR [--local-root DIR]

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). `build` writes nine layers into DIR (an ignored `local/` folder): the glyph and the hover and pressed overlays of each tab.
`measure` prints the share of the original's light and dark contrast each lit sign keeps, reduced to the original's cells, beside the bottom strip's.

Arts 35 and 36 are the same pictures as 471 and 473, so their gear and sigil are drawn as the bottom strip's (`strip_details.py`, ARC-UI-5889). The shield with the key over it (34) is drawn here,
from its own frames: the shield's two pieces first, then the key, whose dark edge falls on them. Colours are the original's, in its own cells, inside a smooth outline.

The dome's picture (`plate.char_*`) is not changed. The glyph stays where it was; the lit sign lies exactly over it (the game shifts the glyph layer by `GLYPH_SHIFT`, the overlays not at all).
What the pressed overlay darkens on the dome (ARC-UI-4404, ARC-UI-4956) is kept pixel by pixel beyond the sign and carried on evenly under it.

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import os
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.strips import strip_details as sd  # noqa: E402
from tools.steamwoven_ui.checks.tab_render_check import GLYPH_SHIFT  # noqa: E402

FACE, S = sd.FACE, sd.S
SHIELD_TOP = [(11.0, 9.0), (30.0, 9.0), (30.0, 17.0), (18.9, 17.0), (17.6, 15.6), (15.9, 14.2), (13.7, 13.3), (11.0, 13.0)]
SHIELD_FOOT = [(17.6, 22.8), (27.0, 22.8), (27.9, 25.0), (29.4, 26.3), (28.7, 27.7), (26.2, 30.1), (23.6, 32.5), (20.7, 34.0), (18.9, 33.3), (16.0, 30.9), (13.8, 28.4), (12.3, 26.3), (15.2, 24.9), (16.7, 23.7)]


def shield_key() -> list:
    head = [(10.9 + 5.95 * np.cos(a), 19.75 + 5.3 * np.sin(a)) for a in np.radians(np.arange(42, 336, 6))]
    return head + [(17.4, 18.0), (36.0, 18.0), (36.0, 20.6), (35.3, 21.6), (35.1, 25.7), (33.0, 25.7), (33.0, 21.2), (31.2, 21.2), (31.0, 25.0), (28.9, 25.0), (28.7, 21.2), (17.0, 21.0), (15.9, 21.8)]


# tab -> (art, its pieces from the ground up: outlines, holes, how much colour marks a cell of the idle sign)
TABS = {
    "char_common_skills": (34, (((SHIELD_TOP, SHIELD_FOOT), (), 40), ((shield_key(),), (sd.circle(8.55, 20.45, 1.5),), 30))),
    "char_tech_skills": (35, ((tuple(sd.SIGNS["schematics_button"][1]), tuple(sd.SIGNS["schematics_button"][2]), 40),)),
    "char_spells_skills": (36, ((tuple(sd.SIGNS["spells_button"][1]), (), 40),)),
}
# the pressed overlays from before this tool (ARC-UI-4956), sha256: the dome's shade is read from them, never from the tool's own last output
SHADE_FROM = {
    "char_common_skills": "90be027793fee446ff6daabd225132e4a6737c64665992ae49fd7904f3b6720b",
    "char_tech_skills": "f11c2b8383dd5748a07dfe6e7d1b55904459ee414a2bcf59846e271ff06c13aa",
    "char_spells_skills": "7d243db2069a7c15014feaff13885d12f8da9fa7abd1cb2ece673810f7a6c36e",
}
TWINS = {"char_tech_skills": "schematics_button", "char_spells_skills": "spells_button"}


class SignError(ValueError):
    pass


def outline(piece, shift=(0.0, 0.0), size: int = FACE, scale: float = S) -> np.ndarray:
    return sd.cover(list(piece[0]), list(piece[1]), size, scale, shift, corner=(0, 0))


def own_cells(piece, idle: np.ndarray) -> np.ndarray:
    """The cells of the original that are the sign's own: read on the idle frame, because the hottest lit cells are white and have no colour to tell them by."""
    return (outline(piece, size=39, scale=1.0) > 0.6) & (np.ptp(idle[..., :3], axis=2) > piece[2])


def cell_colour(frame: np.ndarray, own: np.ndarray, shift) -> np.ndarray:
    """The original's two colours in its own cells, enlarged."""
    ys, xs = np.mgrid[:39, :39]
    py, px = (np.mgrid[:FACE, :FACE] + 0.5) / S
    ux, uy = px - shift[0], py - shift[1]
    planes = []
    for odd in (0, 1):
        known = (own & ((xs + ys) % 2 == odd)).astype(float)
        weight = ndi.gaussian_filter(known, 0.8) + 1e-3 * ndi.gaussian_filter(known, 3) + 1e-9
        plane = [(ndi.gaussian_filter(frame[..., c] * known, 0.8) + 1e-3 * ndi.gaussian_filter(frame[..., c] * known, 3)) / weight for c in range(3)]
        planes.append(np.dstack([ndi.map_coordinates(p, (uy - 0.5, ux - 0.5), order=1, mode="nearest") for p in plane]))
    mesh = np.clip(0.5 + sd.MESH * 0.5 * np.cos(np.pi * (ux - 0.5)) * np.cos(np.pi * (uy - 0.5)), 0, 1)[..., None]
    return planes[0] * mesh + planes[1] * (1 - mesh)


def sign(local_root: Path, name: str, state: int, shift=(0.0, 0.0)) -> np.ndarray:
    """One sign sunk into the dome (RGBA, alpha 0..1): a dark edge toward the light, a light one away from it, then the cells."""
    art, pieces = TABS[name]
    idle, frame = sd.button_frame(local_root, art, 0), sd.button_frame(local_root, art, state)
    out = np.zeros((FACE, FACE, 4))
    for piece in pieces:
        light, dark = (outline(piece, (shift[0] + move, shift[1] + move)) for move in (sd.EDGE, -sd.EDGE))
        out = sd.over(out, sd.flat(sd.EDGE_DARK[:3], ndi.gaussian_filter(dark, 0.9) * sd.EDGE_DARK[3]))
        out = sd.over(out, sd.flat(sd.EDGE_LIGHT[:3], ndi.gaussian_filter(light, 0.6) * sd.EDGE_LIGHT[3]))
        out = sd.over(out, np.dstack([cell_colour(frame, own_cells(piece, idle), shift), outline(piece, shift)]))
    return out


def ground_shade(name: str, old: np.ndarray, plate: np.ndarray) -> np.ndarray:
    """What the old pressed overlay takes from the dome, without its sign: its own pixels beyond the sign, under it the shade around carried on."""
    luma = lambda image: image[..., :3] @ sd.bs.LUMA
    alpha = old[..., 3] / 255
    share = (luma(old) * alpha + luma(plate) * (1 - alpha) + 1) / (luma(plate) + 1)
    near = np.max([outline(p, GLYPH_SHIFT) for p in TABS[name][1]], axis=0)
    near = ndi.maximum_filter(near, footprint=np.hypot(*np.mgrid[-9:10, -9:10]) <= 9) > 0.02
    free = (~near & (plate[..., 3] > 250)).astype(float)
    filled = sum(w * ndi.gaussian_filter(share * free, s) for s, w in ((3, 1), (9, 1e-2), (24, 1e-4))) / (sum(w * ndi.gaussian_filter(free, s) for s, w in ((3, 1), (9, 1e-2), (24, 1e-4))) + 1e-12)
    under = sd.flat((0, 0, 0), np.clip(1 - filled, 0, 1))
    keep = ndi.gaussian_filter((~near).astype(float), 1.2) * ~near
    kept = np.dstack([old[..., :3], alpha])
    mix = kept[..., 3] * keep + under[..., 3] * (1 - keep)
    colour = (kept[..., :3] * (kept[..., 3] * keep)[..., None]) / np.maximum(mix, 1e-6)[..., None]
    return np.dstack([colour, mix])


def build(local_root: Path, masters: Path) -> dict[str, np.ndarray]:
    parts = {}
    for name in TABS:
        source = masters / f"plate.{name}_pressed.png"
        if hashlib.sha256(source.read_bytes()).hexdigest() != SHADE_FROM[name]:
            raise SignError(f"{source} is not the pressed overlay of ARC-UI-4956 the shade is read from; give --masters the set from before ARC-UI-5961")
        plate, old = (np.asarray(Image.open(masters / f"plate.{name}{end}.png").convert("RGBA"), float) for end in ("", "_pressed"))
        parts[f"glyph.{name}"] = sign(local_root, name, 0)
        parts[f"plate.{name}_hover"] = sign(local_root, name, 2, GLYPH_SHIFT)
        parts[f"plate.{name}_pressed"] = sd.over(ground_shade(name, old, plate), sign(local_root, name, 1, GLYPH_SHIFT))
    out = {}
    for ident, part in parts.items():
        done = np.rint(part * (1, 1, 1, 255)).clip(0, 255).astype(np.uint8)
        done[done[..., 3] == 0] = 0
        out[ident] = done
    return out


def contrast(cells: np.ndarray, own: np.ndarray) -> float:
    """The mean luma difference between the light and the dark cells of a sign."""
    ys, xs = np.mgrid[:39, :39]
    odd, value = (xs + ys) % 2 == 1, cells[..., :3] @ sd.bs.LUMA
    return abs(float(value[own & odd].mean() - value[own & ~odd].mean()))


def on_cells(layers, shift) -> np.ndarray:
    """Layers over each other, reduced to the original's cells with the sign moved back to its place there."""
    out = np.zeros((FACE, FACE, 4))
    for layer in layers:
        out = sd.over(out, layer * (1, 1, 1, 1 / 255))
    fine = (np.arange(39 * 12) + 0.5) / 12
    at = np.meshgrid((fine + shift[1]) * S - 0.5, (fine + shift[0]) * S - 0.5, indexing="ij")
    big = np.dstack([ndi.map_coordinates(out[..., c] * out[..., 3], at, order=1, mode="nearest") for c in range(3)])
    return big.reshape(39, 12, 39, 12, 3).mean((1, 3))


def write(parts: dict[str, np.ndarray], folder: Path, local_root: Path, source: Path) -> None:
    """Into a folder of its own in the ignored `local_root`, never into the shared masters, a baked set, a backup or `source` (the masters read), and never through a link."""
    here, root = folder.resolve(), local_root.resolve()
    kept = [p for p in (root / "masters", root / "baked", source, *root.glob("backup-*")) if p.exists()]
    held = [p for p in (here, *here.parents) if p.exists()]          # by identity: a disk may not tell `Masters` from `masters`
    first = here.relative_to(root).parts[0].casefold() if root in here.parents else ""
    if not first or first in ("masters", "baked") or first.startswith("backup-") or any(p.samefile(k) for p in held for k in kept):
        raise SignError(f"{folder} must be a folder of its own in the ignored {local_root}, not the masters read, the shared masters, a baked set or a backup")
    here.mkdir(parents=True, exist_ok=True)
    for ident, part in parts.items():
        fresh = here / f"{ident}.png.new"
        fresh.unlink(missing_ok=True)
        Image.fromarray(part, "RGBA").save(fresh, "PNG")
        os.replace(fresh, here / f"{ident}.png")      # a link is replaced, not followed


def measure(local_root: Path, folder: Path, masters: Path) -> list[tuple[str, float]]:
    """(layer, the share of the original's contrast it keeps) for the lit signs of the tabs and of their twins on the bottom strip."""
    def read(ident, own_layer=False):
        path = folder / f"{ident}.png"
        if own_layer and not path.is_file():
            raise SignError(f"{path} is missing: a candidate folder holds the glyph and both overlays of every tab")
        return np.asarray(Image.open(path if path.is_file() else masters / f"{ident}.png").convert("RGBA"), float)
    rows = []
    for name, (art, pieces) in TABS.items():
        idle = sd.button_frame(local_root, art, 0)
        own = np.any([own_cells(p, idle) for p in pieces], axis=0)
        for end, state in (("_hover", 2), ("_pressed", 1)):
            goal = contrast(sd.button_frame(local_root, art, state), own)
            under = ndi.shift(read(f"glyph.{name}", True), (GLYPH_SHIFT[1] * S, GLYPH_SHIFT[0] * S, 0), order=1)   # as the game lays it
            rows.append((f"plate.{name}{end}", contrast(on_cells((read(f"plate.{name}"), under, read(f"plate.{name}{end}", True)), GLYPH_SHIFT), own) / goal))
            if twin := TWINS.get(name):
                place = tuple(ring - dome + shift for ring, dome, shift in zip(sd.RING, sd.DOME, sd.SIGN_SHIFT.get(twin, (0.0, 0.0))))
                rows.append((f"plate.{twin}{end}", contrast(on_cells([read(f"{part}.{twin}{tail}") for part, tail in (("plate", ""), ("glyph", ""), ("plate", end))], place), own) / goal))
    return rows


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("command", choices=("build", "measure"))
    parser.add_argument("folder", nargs="?", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--masters", type=Path, help="build: the set from before ARC-UI-5961 (required), whose domes and pressed shade are read; measure: where the domes and the strip's parts are (the shared masters when none)")
    parser.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    masters, folder = args.masters or args.local_root / "masters", args.out or args.folder
    if folder is None:
        parser.error("a folder is needed (build --out DIR, measure DIR)")
    try:
        return run(args, folder, masters)
    except SignError as error:
        parser.error(str(error))


def run(args: argparse.Namespace, folder: Path, masters: Path) -> int:
    if args.command == "measure":
        for ident, share in measure(args.local_root, folder, masters):
            print(f"{ident} {share:.0%}")
        return 0
    if args.masters is None:
        raise SignError("build needs --masters, the set from before ARC-UI-5961")
    parts = build(args.local_root, masters)
    write(parts, folder, args.local_root, masters)
    print(f"SHEET TAB SIGNS {len(parts)} layers in {folder}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
