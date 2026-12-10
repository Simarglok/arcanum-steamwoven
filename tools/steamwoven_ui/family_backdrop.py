"""ARC-UI-2928: the window backgrounds of the inventory family (census BD-A: inventory, loot, barter, steal, identify and repair) as bare wood.

    python3 -B tools/steamwoven_ui/family_backdrop.py build --wood WOOD.png [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/family_backdrop.py self-test

Run both with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, the eight BD-A masters and `family.json`:

- One plane of 2880 x 1440 px (the window zone) from ONE generated wood (method A, batch `ARC-UI-2928-wood`; the family keeps one wood, SWI-BDR-4): its Lab mean and lightness
  spread are fitted to the wood of the inventory screen's own art (the tone check's wood mask of `ctx-inventory`), its outermost 4 px lean to the HUD strips' adjacent rows (the
  seam ratios with the kit's strips are in the record), and no shadow of the lens ring is baked in (`RING_SHADOW`; the ring itself is `hardware.lens_ring`, #3296).
- The background carries NO kit part: no socket, grid, doll corner frame, slot cover, pit, counter field or button (#3207, #3342, #3360, #3338, #3358, #3474); under them is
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
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import schematic_surface as ss  # noqa: E402

ZONE = ss.ZONE                      # 2880 x 1440 px
K = ss.K                            # master px per unit
SCREEN_TOP = 150                    # the zone's first row in the 2880 x 2160 screen master (strip 150 px)
LEFT = 1290                         # SWI-BDR-5: the left half's width
# the lens of the family's windows (AreaKitLens, corner (11, 8)): the centre in zone px, the open and the ring's outer radius (surface_compose `lens_holes` of ctx-inventory)
LENS_CENTRE = (199.8, 339.0 - SCREEN_TOP)
LENS_OPEN, LENS_RING = 159.0, 171.0
SHADOW_DX = SHADOW_DY = 13          # the shared soft shadow of a disc (surface_compose, #3101): down and right
SHADOW_SIGMA = 16.0
SHADOW_STRENGTH = 0.7
RING_SHADOW = False                 # the background carries no socket detail (look review 2026-12-10): the ring's cast shadow is not baked into the wood (the ring part's canvas holds 6 px beyond the ring, so no shadow comes with it)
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
SCREEN = "ctx-inventory"


class FamilyError(Exception):
    """An input that cannot be used."""


def ring_shadow(shape: tuple[int, int]) -> np.ndarray:
    """The multiplier (1 = no shadow) of the soft shadow the lens ring part casts on the wood: the ring's outer disc shifted down and right, blurred, scaled; none inside the opening."""
    yy, xx = np.mgrid[0:shape[0], 0:shape[1]]
    disc = ((xx + 0.5 - LENS_CENTRE[0] - SHADOW_DX) ** 2 + (yy + 0.5 - LENS_CENTRE[1] - SHADOW_DY) ** 2 <= LENS_RING ** 2).astype(float)
    factor = 1.0 - SHADOW_STRENGTH * ndi.gaussian_filter(disc, SHADOW_SIGMA)
    inside = np.clip(LENS_OPEN - np.hypot(xx + 0.5 - LENS_CENTRE[0], yy + 0.5 - LENS_CENTRE[1]), 0.0, 1.0)     # the open circle is plain wood: the ring casts no shadow into its own opening
    return factor * (1 - inside) + inside


def ramp_edges(surface: np.ndarray, strips: np.ndarray) -> np.ndarray:
    """The outermost rows of the zone lean to the strip row beyond the join (EDGE_RAMP), so the strips' own edge lines meet the wood without a step (SWI-VER-5)."""
    out = surface.copy()
    for i, share in enumerate(EDGE_RAMP):
        out[i] = surface[i] * (1 - share) + strips[ss.SCREEN_ZONE[0] - 1] * share
        out[-1 - i] = surface[-1 - i] * (1 - share) + strips[ss.SCREEN_ZONE[1]] * share
    return out


def plane_of(wood: Image.Image, target: dict, strips: np.ndarray) -> tuple[np.ndarray, dict]:
    """The fitted, edge-leaned plane with the lens ring's shadow, and the numbers."""
    if abs(wood.width / wood.height / (ZONE[0] / ZONE[1]) - 1) > 0.01:
        raise FamilyError(f"the wood is {wood.width} x {wood.height}, not 2:1")
    plane = np.asarray(wood.convert("RGB").resize(ZONE, Image.LANCZOS), float)
    fitted = ss.fit_wood(plane, target)
    shadowed = fitted * ring_shadow(fitted.shape[:2])[..., None] if RING_SHADOW else fitted
    out = np.clip(np.rint(ramp_edges(shadowed, strips)), 0, 255)
    seams = ss.seams_in(strips, out)
    far = np.ones(out.shape[:2], bool)
    yy, xx = np.mgrid[0:ZONE[1], 0:ZONE[0]]
    far &= (xx - LENS_CENTRE[0]) ** 2 + (yy - LENS_CENTRE[1]) ** 2 > (LENS_RING + 4 * SHADOW_SIGMA + SHADOW_DX * 1.5) ** 2
    return out, {"result_wood": ss.wood_stats(out, far), "seams": seams, "seam_target": SEAM_TARGET, "seams_pass": max(seams.values()) <= SEAM_TARGET}


def crop_piece(plane: np.ndarray, x0: int, y0: int, width: int, height: int) -> np.ndarray:
    """A piece of the plane; rows or columns that fall past the plane (a cover drawn at a rounded unit place) repeat the last one."""
    out = plane[y0:y0 + height, x0:x0 + width]
    if out.shape[0] < height:
        out = np.concatenate([out, np.repeat(out[-1:], height - out.shape[0], 0)], 0)
    if out.shape[1] < width:
        out = np.concatenate([out, np.repeat(out[:, -1:], width - out.shape[1], 1)], 1)
    return out


def original_wood_target(local_root: Path) -> tuple[dict, np.ndarray]:
    """The wood of the original inventory screen (the tone check's wood class) and the screen (for the strips' rows)."""
    refs = local_root / "refs"
    screen_path, mask_path = refs / "ctx-inventory-master-2880x2160.png", refs / "ctx-inventory-wood-mask-2880x2160.png"
    for path in (screen_path, mask_path):
        if not path.is_file():
            raise FamilyError(f"{path} not found")
    screen = np.asarray(Image.open(screen_path).convert("RGB"), float)
    mask = np.asarray(Image.open(mask_path).convert("L")) > 127
    zone = slice(SCREEN_TOP, SCREEN_TOP + ZONE[1])
    return ss.wood_stats(screen[zone], mask[zone]), screen


def save_rgba(array: np.ndarray, path: Path) -> None:
    rgba = np.dstack([array, np.full(array.shape[:2], 255.0)])
    Image.fromarray(rgba.astype(np.uint8), "RGBA").save(path)


def tone_report(plane: np.ndarray, local_root: Path, screen: np.ndarray, work: Path) -> dict:
    """The project's tone check (`tone_check.py`, the screen's wood class) of the original screen with its wood replaced by the plane where the wood mask says wood."""
    import tone_check
    mask = np.asarray(Image.open(local_root / "refs" / "ctx-inventory-wood-mask-2880x2160.png").convert("L"), float) / 255
    zone = slice(SCREEN_TOP, SCREEN_TOP + ZONE[1])
    out = screen.copy()
    out[zone] = screen[zone] * (1 - mask[zone][..., None]) + plane * mask[zone][..., None]
    work.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.clip(np.rint(out), 0, 255).astype(np.uint8)).save(work / "tone-screen.png")
    report = tone_check.compare_screen_files(SCREEN, local_root / "refs" / "ctx-inventory-master-2880x2160.png", work / "tone-screen.png")
    return {"pass": bool(report["pass"]), "failed": report.get("failed", []), "regions": {k: {"pass": v["pass"], "values": v["values"]} for k, v in report["regions"].items()}}


def build(wood: Path, local_root: Path, out: Path) -> dict:
    if not wood.is_file():
        raise FamilyError(f"{wood} not found")
    target, screen = original_wood_target(local_root)
    plane, numbers = plane_of(Image.open(wood), target, ss.kit_screen(local_root))
    out.mkdir(parents=True, exist_ok=True)
    numbers["tone"] = tone_report(plane, local_root, screen, out.parent / "tone")
    files = {}
    for ident, (x0, y0, width, height) in PIECES.items():
        save_rgba(crop_piece(plane, x0, y0, width, height), out / f"{ident}.png")
        files[ident] = hashlib.sha256((out / f"{ident}.png").read_bytes()).hexdigest()
    record = {"schema": "steamwoven-family-backdrop/1", "wood_sha256": ss.sha256(wood), "original_wood": target, **numbers, "pieces": {k: list(v) for k, v in PIECES.items()}, "outputs": files}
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
    b.add_argument("--wood", type=Path, required=True)
    b.add_argument("--out", type=Path)
    b.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or default_local_root()
    out = args.out or root / "work" / "ARC-UI-2928" / "masters"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    try:
        record = build(args.wood, root, out)
    except (FamilyError, ss.SurfaceError) as error:
        print(f"family_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({k: record[k] for k in ("original_wood", "result_wood", "seams", "seams_pass")} | {"tone_pass": record["tone"]["pass"], "tone_wood": record["tone"]["regions"].get("wood")}, indent=1))
    return 0 if record["seams_pass"] and record["tone"]["pass"] else 1


if __name__ == "__main__":
    sys.exit(main())
