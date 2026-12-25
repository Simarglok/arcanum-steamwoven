"""The window backgrounds of the inventory family (census BD-A: inventory, loot, barter, steal, identify and repair) as bare wood: the original's own plank (ARC-UI-2928, wood ARC-UI-5847).

    python3 -B tools/steamwoven_ui/family_backdrop.py build [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/family_backdrop.py self-test

Run both with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, the eight BD-A masters and `family.json`:

- One plane of 2880 x 1440 px (the window zone): the plank the original paints into all these arts (`plank.py`; one wood for all such windows, owner 2026-12-25) under the upper strip's shade, its
  outermost rows leaning to the HUD strips' adjacent rows (the seam ratios with the kit's strips are in the record).
- Each art paints the plank in a palette of its own, up to 11 levels lighter in green and blue (greyer) than the reading window's. The drawing and its fine detail are the shared ones; each piece takes the tone of its own art
  (`ARTS`), the dark figure and the light ground each with its own shift, and leads over to its neighbour's where two pieces meet (`MEETS`).
- The background carries NO kit part and no part's shadow: no socket, grid, doll corner frame, slot cover, pit, counter field or button (#3207, #3342, #3360, #3338, #3358, #3474); under them is
  the wood. The lens is a plain stretch of wood the viewer opens (`AreaKitLens`).
- The eight masters are cut from that plane: `backdrop.pdoll`, `.loot`, `.barter` and `.barter_follower` (the left 1290 px), `backdrop.inventor` (the right 1590 px) and the three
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
# Each piece has the tone its own art paints the plank in (`plank.art_tone`): id -> (art folder, the unit of the window where its wood lies)
ARTS = {
    "backdrop.pdoll": ("223-PDoll", (0, 0)),
    "backdrop.loot": ("234-Loot", (0, 0)),
    "backdrop.barter": ("235-Barter", (0, 0)),
    "backdrop.barter_follower": ("825-Barter_Follower", (0, 0)),
    "backdrop.inventor": ("221-Inventor", (358, 0)),
    "backdrop.barter_pd": ("337-Barter_PD", (0, 157)),
    "backdrop.loot_pd": ("349-Loot_PD", (0, 134)),
    "backdrop.pd_cover4inven": ("341-PD_Cover4Inven", (358, 0)),    # its plank is painted for 358, though the cover is drawn at 361
}
# The arts' tones differ by up to 6 levels, a step the original shows where two pieces meet. Here a piece leads over to the tone of the piece beside or under it at these edges, so no step is seen.
MEETS = {
    "backdrop.pdoll": (("right", "backdrop.inventor"),),
    "backdrop.loot": (("right", "backdrop.inventor"),),
    "backdrop.barter": (("right", "backdrop.inventor"),),
    "backdrop.barter_follower": (("right", "backdrop.inventor"),),
    "backdrop.barter_pd": (("top", "backdrop.barter"), ("right", "backdrop.inventor")),
    "backdrop.loot_pd": (("top", "backdrop.loot"), ("right", "backdrop.inventor")),
    "backdrop.pd_cover4inven": (("left", "backdrop.inventor"), ("right", "backdrop.inventor")),
}
LEAD = 144                          # px (40 units) over which it does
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


def tone_field(ident: str, tones: dict[str, np.ndarray]) -> np.ndarray:
    """The tone of a piece at each of its px (height x width x 2 x 3): its own art's, leading over to its neighbours' at the edges of `MEETS`."""
    _, _, width, height = PIECES[ident]
    field = np.broadcast_to(tones[ident], (height, width, 2, 3))
    for edge, other in MEETS.get(ident, ()):
        length = height if edge == "top" else width
        at = np.arange(length) if edge != "right" else np.arange(length)[::-1]
        own = np.clip(at / LEAD, 0, 1)
        own = own * own * (3 - 2 * own)
        own = own[:, None, None, None] if edge == "top" else own[None, :, None, None]
        field = tones[other] * (1 - own) + field * own
    return field


def save_rgba(array: np.ndarray, path: Path) -> None:
    rgba = np.dstack([array, np.full(array.shape[:2], 255.0)])
    Image.fromarray(rgba.astype(np.uint8), "RGBA").save(path)


def build(local_root: Path, out: Path) -> dict:
    import plank as pk                            # plank.py takes this module's zone
    bare = pk.bare_plank(local_root)
    wood, strips = pk.load(local_root, bare), ss.kit_screen(local_root)
    tones = {}
    for ident, (name, (x, y)) in ARTS.items():
        path = local_root / "census" / "frames" / name / "f0.png"
        if not path.is_file():
            raise FamilyError(f"{path} not found")
        tones[ident] = pk.art_tone(np.asarray(Image.open(path).convert("RGB"), float), bare, x, y)
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    numbers = {"seams": {}, "seam_target": SEAM_TARGET, "seams_pass": True}
    for ident, (x0, y0, width, height) in PIECES.items():
        tone = np.empty((ZONE[1], ZONE[0], 2, 3), np.float32)
        tone[:] = tones[ident]
        field = tone_field(ident, tones)[:ZONE[1] - y0, :ZONE[0] - x0]
        tone[y0:y0 + field.shape[0], x0:x0 + field.shape[1]] = field
        plane, joins = plank_plane(pk.in_tone(wood, tone), strips)
        numbers["seams"][ident], numbers["seams_pass"] = joins["seams"], numbers["seams_pass"] and joins["seams_pass"]
        save_rgba(crop_piece(plane, x0, y0, width, height), out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
    record = {"schema": "steamwoven-family-backdrop/3", "likeness": {"original": pk.likeness(bare, bare), "plank": pk.likeness(wood, bare)}, "tones": {k: np.round(v, 4).tolist() for k, v in tones.items()}, **numbers,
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
