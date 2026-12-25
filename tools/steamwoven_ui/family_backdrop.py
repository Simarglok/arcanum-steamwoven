"""The window backgrounds of the inventory family (census BD-A: inventory, loot, barter, steal, identify and repair) as bare wood: the original's own plank (ARC-UI-2928, wood ARC-UI-5847).

    python3 -B tools/steamwoven_ui/family_backdrop.py build [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/family_backdrop.py self-test

Run both with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, the eight BD-A masters and `family.json`:

- One plane of 2880 x 1440 px (the window zone): the plank the original paints into all these arts (`plank.py`; one wood for all such windows, owner 2026-12-25) under the upper strip's shade, its
  outermost rows leaning to the HUD strips' adjacent rows (the seam ratios with the kit's strips are in the record).
- The background carries NO kit part and no part's shadow: no socket, grid, doll corner frame, slot cover, pit, counter field or button (#3207, #3342, #3360, #3338, #3358, #3474); under them is
  the wood. The lens is a plain stretch of wood the viewer opens (`AreaKitLens`).
- The eight masters are crops of that plane: `backdrop.pdoll`, `.loot`, `.barter` and `.barter_follower` (the left 1290 px), `backdrop.inventor` (the right 1590 px) and the three
  covers the windows lay over them, at the places where the viewer draws them (`backdrop.barter_pd` at unit y 157, `backdrop.loot_pd` at 134, `backdrop.pd_cover4inven` at unit x 361),
  so a cover shows the same wood as the piece under it and no edge.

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

sys.path.insert(0, str(Path(__file__).resolve().parent))
import schematic_surface as ss  # noqa: E402

ZONE = ss.ZONE                      # 2880 x 1440 px
K = ss.K                            # master px per unit
LEFT = 1290                         # SWI-BDR-5: the left half's width
# id -> (x0, y0, width, height) on the plane in master px; a cover is cut where the viewer draws it (AreaLootArtLayout.DollView, AreaHeroDollToggle.Cover, the barter doll at y 157)
PIECES = {
    "backdrop.pdoll": (0, 0, LEFT, 1440),
    "backdrop.loot": (0, 0, LEFT, 1440),
    "backdrop.barter": (0, 0, LEFT, 1440),
    "backdrop.barter_follower": (0, 0, LEFT, 1440),
    "backdrop.inventor": (LEFT, 0, 1590, 1440),
    "backdrop.barter_pd": (0, round(157 * K), LEFT, 876),
    "backdrop.loot_pd": (0, round(134 * K), LEFT, 960),
    "backdrop.pd_cover4inven": (round(361 * K), 0, 1230, 1440),
}
SEAM_TARGET = ss.SEAM_TARGET
# the share of the neighbouring strip's row in the zone's outermost 8 px (2.2 units), from the join inward: the original's own rows under the top strip darken over about 6 px, and the
# schematic's 4 px ramp leaves the top join at 1.73 here (the gate is 1.5)
EDGE_RAMP = (0.9, 0.75, 0.6, 0.45, 0.3, 0.2, 0.1, 0.05)


class FamilyError(Exception):
    """An input that cannot be used."""


def ramp_edges(surface: np.ndarray, strips: np.ndarray) -> np.ndarray:
    """The outermost rows of the zone lean to the strip row beyond the join (EDGE_RAMP), so the strips' own edge lines meet the wood without a step (SWI-VER-5)."""
    out = surface.copy()
    for i, share in enumerate(EDGE_RAMP):
        out[i] = surface[i] * (1 - share) + strips[ss.SCREEN_ZONE[0] - 1] * share
        out[-1 - i] = surface[-1 - i] * (1 - share) + strips[ss.SCREEN_ZONE[1]] * share
    return out


def plank_plane(plank: np.ndarray, strips: np.ndarray, shade=None) -> tuple[np.ndarray, dict]:
    """The original's plank (`plank.load`) under the upper strip's shade, its outermost rows leaning to the strips, and the numbers of the joins (ARC-UI-5847); `shade` is
    an art's own light by row where it differs from `plank.TOP_SHADE`."""
    import plank as pk                            # plank.py takes this module's zone
    out = np.clip(np.rint(ramp_edges(pk.shaded(plank, shade or pk.TOP_SHADE), strips)), 0, 255)
    seams = ss.seams_in(strips, out)
    return out, {"seams": seams, "seam_target": SEAM_TARGET, "seams_pass": max(seams.values()) <= SEAM_TARGET}


def crop_piece(plane: np.ndarray, x0: int, y0: int, width: int, height: int) -> np.ndarray:
    """A piece of the plane; rows or columns that fall past the plane (a cover drawn at a rounded unit place) repeat the last one."""
    out = plane[y0:y0 + height, x0:x0 + width]
    if out.shape[0] < height:
        out = np.concatenate([out, np.repeat(out[-1:], height - out.shape[0], 0)], 0)
    if out.shape[1] < width:
        out = np.concatenate([out, np.repeat(out[:, -1:], width - out.shape[1], 1)], 1)
    return out


def save_rgba(array: np.ndarray, path: Path) -> None:
    rgba = np.dstack([array, np.full(array.shape[:2], 255.0)])
    Image.fromarray(rgba.astype(np.uint8), "RGBA").save(path)


def build(local_root: Path, out: Path) -> dict:
    import plank as pk                            # plank.py takes this module's zone
    bare = pk.bare_plank(local_root)
    wood = pk.load(local_root, bare)
    plane, numbers = plank_plane(wood, ss.kit_screen(local_root))
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    for ident, (x0, y0, width, height) in PIECES.items():
        save_rgba(crop_piece(plane, x0, y0, width, height), out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
    record = {"schema": "steamwoven-family-backdrop/2", "likeness": {"original": pk.likeness(bare, bare), "plank": pk.likeness(wood, bare)}, **numbers,
              "pieces": {k: list(v) for k, v in PIECES.items()}, "outputs": files}
    (out / "family.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    import test_family_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_family_backdrop))
    return 0 if result.wasSuccessful() else 1


def default_local_root() -> Path:
    here = Path(__file__).resolve()
    for parent in here.parents:
        if (parent / ".git").exists():
            # a worktree's own .git is a file: the main checkout holds the local folder
            git = parent / ".git"
            if git.is_file():
                common = git.read_text().split("gitdir:")[1].strip().split("/.git/")[0]
                return Path(common) / "local" / "steamwoven-ui"
            return parent / "local" / "steamwoven-ui"
    raise FamilyError("no checkout found")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    b.add_argument("--out", type=Path)
    b.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or default_local_root()
    out = args.out or root / "work" / "ARC-UI-5847" / "masters"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    import plank as pk                            # as a script this module is not the one plank.py takes its error from
    try:
        record = build(root, out)
    except (FamilyError, pk.PlankError, ss.SurfaceError) as error:
        print(f"family_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("likeness", "seams", "seams_pass")}, indent=1))
    return 0 if record["seams_pass"] else 1


if __name__ == "__main__":
    sys.exit(main())
