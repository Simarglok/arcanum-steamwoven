"""ARC-UI-5676: the schematic window's two component overlays, `hardware.schem_no_item` (art 830, red) and `hardware.schem_have_item` (art 831, green).

    python3 -B tools/steamwoven_ui/slot_overlay.py build [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/slot_overlay.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, the two masters (354 x 240 px, opaque) and `slot_overlay.json`.

What they are in the original: no light, glass or frame, but the parchment of the lower component box itself (art 365 at (579, 277)), dyed. The same spots lie at the same pixels; each colour is a plain function of the
paper's colour (`dye`). Both boxes get the same two pictures. They are opaque and lie under the item's picture; the box's lines are the window's.
So the masters are the kit's own sheet `fixture.schem_paper`, dyed by the same function: the fibres of a plain stretch of it (`FIBRES_AT`; the box itself holds leftovers of its lines) under the
arts' own light and dark spots over `BROAD` units.

`DRAWN` is the place inside the drawn box: the kit sheet's lines lie up to 0.4 units outside the arts' 99 x 67 rectangle at the right and the bottom, so the part is drawn a little larger (units, from the slot's corner).
No original or derived pixel is in git. Same inputs give the same bytes.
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

PARTS = {"hardware.schem_no_item": "830-Schem_NO_Item", "hardware.schem_have_item": "831-Schem_Have_Item"}
WINDOW = "365-Schematic_Base"
SHEET = "fixture.schem_paper"
SLOTS = ((579, 181), (579, 277))                 # AreaSchematicWindowLayout.Slot, window units
PAPER_OF = SLOTS[1]                              # the box whose paper the arts are
ART_SIZE = (99, 67)                              # units
SIZE = (354, 240)                                # the masters, px (the manifest's 6 px grid)
DRAWN = (0.0, 0.11, 99.41, 67.40)                # x0, y0, x1, y1 from the slot's corner, units: between the drawn lines (median of both boxes, `box_lines`)
FIBRES_AT = (400, 240)                           # window units: the corner of the plain stretch of the sheet (under the record's picture) that gives the fibres
BROAD = 1.2                                      # units (sigma): spots larger than this are the art's, finer grain is the kit paper's
# the fibres' strength: the red dye raises the paper's contrast (x1.6 in the arts), the green one lowers it (x0.56); a quiet sheet stays quiet, a pale one is not soft
GRAIN = {"hardware.schem_no_item": 0.7, "hardware.schem_have_item": 1.2}


def terms(rgb: np.ndarray) -> np.ndarray:
    """The dye's terms of a colour: constant, linear and square, 0 to 1."""
    c = rgb.reshape(-1, 3) / 255.0
    r, g, b = c.T
    return np.stack([np.ones_like(r), r, g, b, r * r, g * g, b * b, r * g, r * b, g * b], 1)


def dye(paper: np.ndarray, art: np.ndarray) -> np.ndarray:
    """The function that turns the paper's colour into the art's, by least squares over the art's pixels."""
    return np.linalg.lstsq(terms(paper), art.reshape(-1, 3), rcond=None)[0]


def dyed(rgb: np.ndarray, function: np.ndarray) -> np.ndarray:
    return (terms(rgb) @ function).reshape(rgb.shape)


def broad(plane: np.ndarray, sigma: tuple[float, float]) -> np.ndarray:
    return ndi.gaussian_filter(plane, (*sigma, 0), mode="nearest")


def fibres(sheet: np.ndarray) -> np.ndarray:
    """The kit sheet's plain stretch at the master's size."""
    x0, y0 = (FIBRES_AT[0] - ss.PAGE_AT[0]) * ss.K, (FIBRES_AT[1] - ss.PAGE_AT[1]) * ss.K
    box = (x0, y0, x0 + (DRAWN[2] - DRAWN[0]) * ss.K, y0 + (DRAWN[3] - DRAWN[1]) * ss.K)
    return np.dstack([np.asarray(Image.fromarray(sheet[..., c].astype(np.float32), "F").resize(SIZE, Image.BICUBIC, box=box), float) for c in range(3)])


def art_plane(art: np.ndarray) -> np.ndarray:
    """The art's broad spots over the drawn place, at the master's size."""
    scale = ((DRAWN[2] - DRAWN[0]) / SIZE[0], (DRAWN[3] - DRAWN[1]) / SIZE[1])
    yy, xx = np.mgrid[0:SIZE[1], 0:SIZE[0]] + 0.5
    at = (yy * scale[1] + DRAWN[1] - 0.5, xx * scale[0] + DRAWN[0] - 0.5)
    soft = broad(art, (BROAD, BROAD))
    return np.dstack([ndi.map_coordinates(soft[..., c], at, order=3, mode="nearest") for c in range(3)])


def compose(sheet: np.ndarray, window: np.ndarray, art: np.ndarray, grain: float) -> np.ndarray:
    """One master, RGB 0 to 255: `sheet` the kit's 1920 x 1374 sheet, `window` art 365 and `art` the overlay at their own size."""
    x, y = PAPER_OF
    own = window[y:y + ART_SIZE[1], x:x + ART_SIZE[0]]
    function = dye(own, art)
    sigma = (BROAD * SIZE[1] / (DRAWN[3] - DRAWN[1]), BROAD * SIZE[0] / (DRAWN[2] - DRAWN[0]))
    drawn, ground = fibres(sheet), art_plane(own)
    dyed_ground = dyed(ground, function)
    return np.clip(dyed(np.clip(ground + grain * (drawn - broad(drawn, sigma)), 0, 255), function) - dyed_ground + art_plane(art), 0, 255)


def box_lines(sheet: np.ndarray, slot: tuple[int, int]) -> tuple[float, float, float, float]:
    """Where the paper of a drawn box ends: x0, y0, x1, y1 from the slot's corner, units; the median place where the inner line has half its depth (blue)."""
    blue = sheet[..., 2]
    x0, y0 = (slot[0] - ss.PAGE_AT[0]) * ss.K, (slot[1] - ss.PAGE_AT[1]) * ss.K
    x1, y1 = x0 + ART_SIZE[0] * ss.K, y0 + ART_SIZE[1] * ss.K

    def walk(line: np.ndarray, start: float, step: int) -> float:
        base = np.median([line[int(start - step * k)] for k in range(4, 24)])
        low = min(line[int(start + step * k)] for k in range(-3, 6))
        half, i = (base + low) / 2, int(start - step * 6)
        while line[i] > half:
            i += step
        before, after = line[i - step], line[i]
        return i - step + (before - half) / (before - after) * step + 0.5 - start
    rows, columns = range(int(y0) + 12, int(y1) - 12), range(int(x0) + 12, int(x1) - 12)
    ends = (np.median([walk(blue[r], x0, -1) for r in rows]), np.median([walk(blue[:, c], y0, -1) for c in columns]),
            np.median([walk(blue[r], x1, 1) for r in rows]), np.median([walk(blue[:, c], y1, 1) for c in columns]))
    return tuple(float(e / ss.K + o) for e, o in zip(ends, (0, 0, *ART_SIZE)))


def likeness(master: np.ndarray, art: np.ndarray) -> dict:
    """The master brought to the art's size against the art: mean colours, spread and the agreement of the spots."""
    left, top = -DRAWN[0], -DRAWN[1]
    sx, sy = SIZE[0] / (DRAWN[2] - DRAWN[0]), SIZE[1] / (DRAWN[3] - DRAWN[1])
    box = (max(0.0, left * sx), max(0.0, top * sy), (left + ART_SIZE[0]) * sx, (top + ART_SIZE[1]) * sy)
    small = np.asarray(Image.fromarray(np.rint(master).astype(np.uint8)).resize(ART_SIZE, Image.BOX, box=box), float)
    a, b = small @ ss.LUMA, art @ ss.LUMA
    dark, light = b <= np.percentile(b, 10), b >= np.percentile(b, 90)

    def colour(plane, mask=None):
        return [round(float(v), 1) for v in (plane.mean((0, 1)) if mask is None else plane[mask].mean(0))]
    return {"mean": [colour(small), colour(art)], "dark_tenth": [colour(small, dark), colour(art, dark)], "light_tenth": [colour(small, light), colour(art, light)],
            "spread": [round(float(a.std()), 2), round(float(b.std()), 2)], "correlation": round(float(np.corrcoef(a.ravel(), b.ravel())[0, 1]), 3)}


def read(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGB"), float)


def build(local_root: Path, out: Path) -> dict:
    frames = local_root / "census" / "frames"
    sheet_path = local_root / "masters" / f"{SHEET}.png"
    sheet, window = read(sheet_path), read(frames / WINDOW / "f0.png")
    out.mkdir(parents=True, exist_ok=True)
    record = {"schema": "steamwoven-slot-overlay/1", "sheet_sha256": ss.sha256(sheet_path), "drawn": DRAWN, "boxes": [box_lines(sheet, slot) for slot in SLOTS], "parts": {}}
    for ident, name in PARTS.items():
        art = read(frames / name / "f0.png")
        master = compose(sheet, window, art, GRAIN[ident])
        target = out / f"{ident}.png"
        Image.fromarray(np.rint(master).astype(np.uint8)).convert("RGBA").save(target)
        record["parts"][ident] = {"sha256": hashlib.sha256(target.read_bytes()).hexdigest(), **likeness(master, art)}
    (out / "slot_overlay.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    import test_slot_overlay
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_slot_overlay))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    b = sub.add_parser("build")
    for name in ("--out", "--local-root"):
        b.add_argument(name, type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-5676" / "candidate"
    if root.resolve() not in out.resolve().parents:
        print("the output folder must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    try:
        record = build(root, out)
    except (OSError, fb.FamilyError) as error:
        print(f"slot_overlay: {error}", file=sys.stderr)
        return 2
    print(json.dumps(record, indent=1))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
