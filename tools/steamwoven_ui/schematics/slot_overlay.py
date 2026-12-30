"""ARC-UI-5676: the schematic window's two component overlays, `hardware.schem_no_item` (art 830, red) and `hardware.schem_have_item` (art 831, green).

    python3 -B tools/steamwoven_ui/schematics/slot_overlay.py build [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/slot_overlay.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Writes, only into an ignored `local/` folder, the two masters (354 x 240 px, opaque) and `slot_overlay.json`.

What they are in the original: no light, glass or frame, but the parchment of the lower component box itself (art 365 at (579, 277)), dyed: the same spots lie at the same pixels. Both boxes get the
same two pictures. They are opaque and lie under the item's picture; the box's lines are the window's.
So a master is the art's own specks and spots, each at its place and in its colour, drawn at the master's resolution: the edges between the art's pixels are bent irregularly and kept crisp
(`specks`), as dye that settled into paper, with thin paper fibres over them (`fibres`). Neither the kit sheet's fibres (short curls the dye makes visible) nor the old pack's frames (ripple) are used.

`DRAWN` is the place inside the drawn box: the kit sheet's lines lie up to 0.4 units outside the arts' 99 x 67 rectangle at the right and the bottom, so the part is drawn a little larger (units, from the slot's corner).
The kit sheet (`fixture.schem_paper`) is read as it is today, on purpose: only to report where the drawn boxes end (`boxes`), so `DRAWN` can be checked against a new sheet; no pixel comes from it (ARC-UI-6101).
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

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402
from tools.steamwoven_ui.schematics import schematic_surface as ss  # noqa: E402

PARTS = {"hardware.schem_no_item": "830-Schem_NO_Item", "hardware.schem_have_item": "831-Schem_Have_Item"}
SHEET = "fixture.schem_paper"
SLOTS = ((579, 181), (579, 277))                 # AreaSchematicWindowLayout.Slot, window units
ART_SIZE = (99, 67)                              # units
SIZE = (354, 240)                                # the masters, px (the manifest's 6 px grid)
DRAWN = (0.0, 0.11, 99.41, 67.40)                # x0, y0, x1, y1 from the slot's corner, units: between the drawn lines (median of both boxes, `box_lines`)
BROAD = 1.2                                      # units (sigma): the spots `SPREAD` leaves alone
SAMPLES = 3                                      # each master pixel is the mean of 3 x 3 points
BEND = 0.35                                      # units: how far the edges of the specks are bent
BENDS = ((0.7, 0.55), (0.22, 0.5), (0.09, 0.3))  # the bends' sizes (sigma, units) and shares
CRISP = 1.5                                      # the edge between two of the art's pixels takes 1 / CRISP of a pixel
SPREAD = 1.4                                     # the specks' strength: gives back the spread of light the bent edges and the fibres take
FIBRES = (700, 3.0, 11.0)                        # how many, the shortest and the longest, units
FIBRE_COLOUR = {"hardware.schem_no_item": (0.1, 2.4, 2.5), "hardware.schem_have_item": (1.0, 0.9, 2.0)}   # levels a fibre of the usual strength takes or gives, RGB
SEED = 5676


def broad(plane: np.ndarray, sigma: tuple[float, float]) -> np.ndarray:
    return ndi.gaussian_filter(plane, (*sigma, 0), mode="nearest")


def noise(rng: np.random.Generator, sigma: float, shape: tuple[int, int]) -> np.ndarray:
    plane = ndi.gaussian_filter(rng.normal(size=shape), sigma, mode="wrap")
    return plane / plane.std()


def specks(art: np.ndarray) -> np.ndarray:
    """The art's own pixels as specks with crisp, irregular edges, at the master's size."""
    rng, height, width = np.random.default_rng(SEED), SIZE[1] * SAMPLES, SIZE[0] * SAMPLES
    across, down = width / (DRAWN[2] - DRAWN[0]), height / (DRAWN[3] - DRAWN[1])          # points a unit
    yy, xx = np.mgrid[0:height, 0:width] + 0.5

    def bent(plane):
        return plane + BEND * sum(share * noise(rng, size * across, (height, width)) for size, share in BENDS)

    def pair(at, count):
        at = np.clip(at, 0, count - 1.001)
        low = at.astype(int)
        t = np.clip((at - low - 0.5) * CRISP + 0.5, 0, 1)
        return low, (t * t * (3 - 2 * t))[..., None]
    (i, s), (j, t) = pair(bent(xx / across + DRAWN[0] - 0.5), art.shape[1]), pair(bent(yy / down + DRAWN[1] - 0.5), art.shape[0])
    out = (art[j, i] * (1 - s) + art[j, i + 1] * s) * (1 - t) + (art[j + 1, i] * (1 - s) + art[j + 1, i + 1] * s) * t
    return out.reshape(SIZE[1], SAMPLES, SIZE[0], SAMPLES, 3).mean((1, 3))


def fibres() -> np.ndarray:
    """Thin paper fibres by rule, lighter and darker, in every direction: mean near 0, scaled to a spread of 1 and then cut at 3."""
    rng, height, width = np.random.default_rng(SEED + 1), SIZE[1] * 2, SIZE[0] * 2
    unit, out = width / (DRAWN[2] - DRAWN[0]), np.zeros((SIZE[1] * 2, SIZE[0] * 2))
    count, shortest, longest = FIBRES
    for _ in range(count):
        n = int(rng.uniform(shortest, longest) * unit)
        angle = rng.uniform(0, np.pi) + rng.normal(0, 0.5) / n * np.arange(n) + np.cumsum(rng.normal(0, 0.012, n))
        x = rng.uniform(-9 * unit, width + 9 * unit) + np.cumsum(np.cos(angle))
        y = rng.uniform(-9 * unit, height + 9 * unit) + np.cumsum(np.sin(angle))
        value = rng.uniform(0.3, 1) * (1 if rng.random() < 0.55 else -1) * np.sin(np.linspace(0, np.pi, n)) ** 0.5
        inside = (x > 1) & (x < width - 2) & (y > 1) & (y < height - 2)
        x, y, value = x[inside], y[inside], value[inside]
        i, j = x.astype(int), y.astype(int)
        fx, fy = x - i, y - j
        for dx, wx in ((0, 1 - fx), (1, fx)):
            for dy, wy in ((0, 1 - fy), (1, fy)):
                np.add.at(out, (j + dy, i + dx), value * wx * wy)
    out = ndi.gaussian_filter(out, 0.7).reshape(SIZE[1], 2, SIZE[0], 2).mean((1, 3))
    return np.clip(out / out.std(), -3, 3)


def art_plane(art: np.ndarray) -> np.ndarray:
    """The art's broad spots over the drawn place, at the master's size."""
    scale = ((DRAWN[2] - DRAWN[0]) / SIZE[0], (DRAWN[3] - DRAWN[1]) / SIZE[1])
    yy, xx = np.mgrid[0:SIZE[1], 0:SIZE[0]] + 0.5
    at = (yy * scale[1] + DRAWN[1] - 0.5, xx * scale[0] + DRAWN[0] - 0.5)
    soft = broad(art, (BROAD, BROAD))
    return np.dstack([ndi.map_coordinates(soft[..., c], at, order=3, mode="nearest") for c in range(3)])


def compose(art: np.ndarray, colour: tuple[float, float, float]) -> np.ndarray:
    """One master, RGB 0 to 255, from the overlay's art at its own size."""
    spots = art_plane(art)
    return np.clip(spots + SPREAD * (specks(art) - spots) + fibres()[..., None] * np.array(colour), 0, 255)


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
    sheet = read(sheet_path)
    out.mkdir(parents=True, exist_ok=True)
    record = {"schema": "steamwoven-slot-overlay/1", "sheet_sha256": ss.sha256(sheet_path), "drawn": DRAWN, "boxes": [box_lines(sheet, slot) for slot in SLOTS], "parts": {}}
    for ident, name in PARTS.items():
        art = read(frames / name / "f0.png")
        master = compose(art, FIBRE_COLOUR[ident])
        target = out / f"{ident}.png"
        Image.fromarray(np.rint(master).astype(np.uint8)).convert("RGBA").save(target)
        record["parts"][ident] = {"sha256": hashlib.sha256(target.read_bytes()).hexdigest(), **likeness(master, art)}
    (out / "slot_overlay.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.schematics import test_slot_overlay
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
