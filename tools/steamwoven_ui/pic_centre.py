#!/usr/bin/env python3
"""ARC-UI-3306: where the item of a Codex picture sits against the original's, in original units.

The picture and the original frame are both put at the master size, turned to a blurred gradient-magnitude map (the edges of the item, not the parchment's mottling) and
cross-correlated over whole-pixel shifts; the peak, refined by a parabola, is the shift that would put the picture's item on the original's. A whole frame's centroid
says nothing for an icon (the parchment fills it), this does. `PIC_SHIFT` in `small_kit.py` holds the shifts that were applied; run this on the built masters and every
residual must be within 0.05 units. `self-test` plants a known shift and reads it back.

    schematic-venv/bin/python tools/steamwoven_ui/pic_centre.py measure --masters DIR [--local-root DIR]
    schematic-venv/bin/python tools/steamwoven_ui/pic_centre.py self-test

Needs numpy (the ignored `local/steamwoven-ui/schematic-venv`) and ImageMagick. Nothing is written.
"""
from __future__ import annotations

import argparse
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
try:
    import numpy as np
except ImportError:  # the system python has none
    np = None  # type: ignore[assignment]
try:
    from . import prompt_library, small_kit
except ImportError:
    sys.path.insert(0, str(HERE))
    import prompt_library  # type: ignore
    import small_kit  # type: ignore

LIMIT = 0.05


def load(path: Path, size: tuple[int, int], flt: str = "triangle"):
    raw = subprocess.run(["magick", str(path), "-background", "black", "-alpha", "remove", "-filter", flt, "-resize", f"{size[0]}x{size[1]}!", "-depth", "8", "rgb:-"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.uint8).reshape(size[1], size[0], 3).astype(float)


def _blur(a, s: float):
    r = int(3 * s)
    k = np.exp(-np.arange(-r, r + 1) ** 2 / (2 * s * s))
    k /= k.sum()
    a = np.apply_along_axis(lambda m: np.convolve(np.pad(m, r, mode="edge"), k, "valid"), 0, a)
    return np.apply_along_axis(lambda m: np.convolve(np.pad(m, r, mode="edge"), k, "valid"), 1, a)


def gradient_map(rgb, sigma: float = 1.5):
    lum = _blur(rgb @ np.array([0.2126, 0.7152, 0.0722]), sigma)
    gy, gx = np.gradient(lum)
    return np.hypot(gx, gy)


def align_shift(original, picture, margin: int, reach: int = 14) -> tuple[float, float, float]:
    """(dx, dy, ncc) in px: moving `picture` by (dx, dy) puts its edges on the original's."""
    h, w = original.shape
    a = original[margin + reach:h - margin - reach, margin + reach:w - margin - reach]
    a = a - a.mean()
    scores = {}
    for dy in range(-reach, reach + 1):
        for dx in range(-reach, reach + 1):
            b = picture[margin + reach - dy:h - margin - reach - dy, margin + reach - dx:w - margin - reach - dx]
            b = b - b.mean()
            scores[(dx, dy)] = float((a * b).sum() / np.sqrt((a * a).sum() * (b * b).sum()))
    dx, dy = max(scores, key=scores.get)
    best = scores[(dx, dy)]

    def peak(f0: float, f1: float, f2: float) -> float:
        d = f0 - 2 * f1 + f2
        return 0.0 if d == 0 else 0.5 * (f0 - f2) / d
    return (dx + peak(scores.get((dx - 1, dy), best), best, scores.get((dx + 1, dy), best)),
            dy + peak(scores.get((dx, dy - 1), best), best, scores.get((dx, dy + 1), best)), best)


def margin_of(b: small_kit.Small) -> int:
    return 10 if b.name.startswith("total") else 4 if b.name == "trap_button" else 30


def measure(masters: Path, local_root: Path) -> int:
    bad = missing = 0
    names = {part.stem for part in masters.glob("*.png")}
    for b in (*small_kit.PICS, *small_kit.ICONS):
        for state, number in b.frames.items():
            ident = small_kit.idle_part(b) if state == "idle" else f"plate.{b.name}_{state}"
            if ident not in names:
                missing += 1
                continue
            original = gradient_map(load(local_root / "census" / "frames" / b.folder / f"f{number}.png", b.master, "point"))
            picture = gradient_map(load(masters / f"{ident}.png", b.master))
            dx, dy, ncc = align_shift(original, picture, margin_of(b))
            ux, uy = dx * b.units[0] / b.master[0], dy * b.units[1] / b.master[1]
            ok = max(abs(ux), abs(uy)) <= LIMIT
            bad += 0 if ok else 1
            print(f"{b.name:18s}{state:8s} item offset (u) dx {ux:+.2f} dy {uy:+.2f}  ncc {ncc:.2f}  {'ok' if ok else 'OVER'}")
    seen = sum(len(b.frames) for b in (*small_kit.PICS, *small_kit.ICONS)) - missing
    bad += 0 if seen else 1   # a folder without any picture proves nothing
    print(f"PIC CENTRE {'PASS' if not bad else 'FAIL'} (limit {LIMIT} u; {seen} looks measured, {missing} not in the folder)")
    return 0 if not bad else 1


def self_test() -> int:
    rng = np.random.default_rng(3)
    base = _blur(rng.random((120, 120)) * 255, 3.0)
    img = np.stack([base] * 3, -1)
    moved = np.roll(img, (4, -3), (0, 1))
    dx, dy, _ = align_shift(gradient_map(img), gradient_map(moved), 10)
    assert abs(dx - 3) < 0.15 and abs(dy + 4) < 0.15, (dx, dy)   # moving `moved` by (3, -4) returns it
    print("PIC CENTRE self-test PASS")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    m = sub.add_parser("measure")
    m.add_argument("--masters", type=Path, required=True)
    m.add_argument("--local-root", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if np is None:
        print("PIC CENTRE needs numpy (use local/steamwoven-ui/schematic-venv/bin/python)")
        return 2
    if args.command == "self-test":
        return self_test()
    return measure(args.masters, args.local_root or prompt_library.default_local_root())


if __name__ == "__main__":
    sys.exit(main())
