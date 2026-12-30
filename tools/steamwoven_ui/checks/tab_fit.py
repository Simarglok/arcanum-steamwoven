"""ARC-UI-4488: the sheet tabs' centring in real kit renders, measured two ways and against the original drawn by the game's own scale.

    python3 -B tools/steamwoven_ui/checks/tab_fit.py --captures DIR --prefix c-hud-steamwoven-kit-2560x1440 --masters DIR --size 2560x1440 [--local-root DIR] [--json OUT.json]

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Per tab (34, 35, 36) and state (idle, hover, pressed), in original units:

* ring vs socket: the ring part's opening (template match, `tab_render_check.measure`) minus the socket the original paints its ring in (547.0 + 68 k, 30.5; art 22 fitted by the ring's dark gap, as for the bottom strip's rings) - the figure of AC3;
* ring edge vs original: a circle fitted to the ring's inner brass edge (the half rise of each ray's brightness, 360 rays) in the render minus the same fit on the original's art drawn at the same scale and place (nearest, as the game draws it). Secondary: the original drawn by nearest has the pixel grid's phase of its place (up to half a device pixel, 0.2 unit at 2560x1440, different for each tab) and a fit of a blocky ring is biased by it, so this column scatters by about 0.1 unit between tabs and is no reference to 0.05;
* dome vs socket: the face (plate, glyph and overlay) matched in the render, its middle minus the socket;
* glyph vs dome: the glyph layer alone matched in the render, where it lies against the dome minus where the original has it against its dome (the plates' visible dome is in the middle of the canvas (the alpha circle is off it by the plate move), the original's at 19.83 x 19.78, so the game shifts the glyph by `SheetTabGlyphShiftX/Y`);
* pressed / hover shift: the picture's translation, in the render and in the original, from idle (central 14 units, quarter-pixel search refined to a twentieth).
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.checks import tab_render_check as trc  # noqa: E402

STATES = ("idle", "hover", "pressed")
FRAME = {"idle": 0, "pressed": 1, "hover": 2}           # the original art's frame order
FOLDERS = {34: "34-char_Common_Skills", 35: "35-char_Tech_Skills", 36: "36-char_Spells_Skills"}
SOCKET = {34: (547.0, 30.5), 35: (615.0, 30.5), 36: (683.0, 30.5)}   # the socket the original paints its ring in (art 22, fitted by the ring's dark gap, as for the bottom strip's rings)


def luma(rgb: np.ndarray) -> np.ndarray:
    return 0.299 * rgb[..., 0] + 0.587 * rgb[..., 1] + 0.114 * rgb[..., 2]


def circle(points: np.ndarray) -> tuple[float, float, float]:
    x, y = points[:, 0], points[:, 1]
    a, b = np.c_[2 * x, 2 * y, np.ones(len(x))], x * x + y * y
    for _ in range(4):
        sol = np.linalg.lstsq(a, b, rcond=None)[0]
        cx, cy = sol[0], sol[1]
        r = math.sqrt(sol[2] + cx * cx + cy * cy)
        d = np.abs(np.hypot(x - cx, y - cy) - r)
        keep = d <= max(np.percentile(d, 80), 1e-3) * 1.5
        if keep.sum() < 20:
            break
        a, b, x, y = a[keep], b[keep], x[keep], y[keep]
    return cx, cy, r


def edge_fit(image: np.ndarray, seed: tuple[float, float], scale: float, rays: int = 360) -> tuple[float, float, float]:
    """The circle (x, y, r in units) through the ring's inner brass edge, around `seed` (device px of `image`): per ray the half rise from the dark gap (18 to 20.8 units) to the brightest point out to 24.5 units."""
    plane = luma(image)
    radii = np.arange(15.0, 25.5, 0.05)
    centre, points = seed, []
    for _ in range(2):
        points = []
        for k in range(rays):
            angle = k * 2 * math.pi / rays
            xs = centre[0] + math.cos(angle) * radii * scale - 0.5
            ys = centre[1] + math.sin(angle) * radii * scale - 0.5
            p = ndi.gaussian_filter1d(ndi.map_coordinates(plane, [ys, xs], order=1, mode="nearest"), 2)
            gap = np.where((radii >= 18.0) & (radii <= 20.8))[0]
            i0 = gap[np.argmin(p[gap])]
            band = np.where((radii > radii[i0]) & (radii <= 24.5))[0]
            i1 = band[np.argmax(p[band])]
            if p[i1] - p[i0] < 8:
                continue
            half = (p[i0] + p[i1]) / 2
            j = i0
            while j < i1 and p[j] < half:
                j += 1
            rad = radii[j - 1] + (half - p[j - 1]) / (p[j] - p[j - 1] + 1e-9) * (radii[j] - radii[j - 1])
            points.append((centre[0] + math.cos(angle) * rad * scale, centre[1] + math.sin(angle) * rad * scale))
        fit = circle(np.array(points))
        centre = (fit[0], fit[1])
    return fit[0], fit[1], fit[2] / scale


def shift(base: np.ndarray, other: np.ndarray, centre: tuple[float, float], scale: float, units: float = 14.0) -> tuple[float, float]:
    """The translation in device px that carries `base` onto `other` over the disc of `units` about `centre`."""
    ys, xs = np.mgrid[0:base.shape[0], 0:base.shape[1]]
    mask = np.hypot(xs + 0.5 - centre[0], ys + 0.5 - centre[1]) <= units * scale
    index = np.nonzero(mask)
    planes = [other[..., k] for k in range(3)]

    def score(dx: float, dy: float) -> float:
        coords = [index[0] + dy, index[1] + dx]
        return float(np.mean([np.abs(ndi.map_coordinates(planes[k], coords, order=1, mode="nearest") - base[..., k][index]).mean() for k in range(3)]))

    best = (math.inf, 0.0, 0.0)
    for step, span in ((0.25, 1.5), (0.05, 0.25)):
        cx, cy = (best[1], best[2]) if math.isfinite(best[0]) else (0.0, 0.0)
        for dy in np.arange(cy - span, cy + span + 1e-9, step):
            for dx in np.arange(cx - span, cx + span + 1e-9, step):
                s = score(dx, dy)
                if s < best[0]:
                    best = (s, dx, dy)
    return best[1], best[2]


def original_render(local: Path, size: tuple[int, int], states: dict[int, str]) -> np.ndarray:
    """The original's window art (art 22 with the three tab frames) at the kit's scale, nearest, placed on a canvas of the verification size (the window's top left at the game's origin)."""
    scale, ox, oy = trc.geometry(size)
    art = Image.open(local / "census/frames/22-char_maint/f0.png").convert("RGBA")
    for number, folder in FOLDERS.items():
        art.alpha_composite(Image.open(local / "census/frames" / folder / f"f{FRAME[states.get(number, 'idle')]}.png").convert("RGBA"), (int(trc.TABS[number][1]), int(trc.TABS[number][2])))
    big = art.convert("RGB").resize((round(art.width * scale), round(art.height * scale)), Image.NEAREST)
    canvas = Image.new("RGB", size, (0, 0, 0))
    canvas.paste(big, (round(ox), round(oy)))
    return np.asarray(canvas, dtype=np.float64)


def rows(captures: Path, prefix: str, masters: Path, size: tuple[int, int], local: Path) -> list[dict]:
    scale, ox, oy = trc.geometry(size)
    sock = {n: (ox + SOCKET[n][0] * scale, oy + SOCKET[n][1] * scale) for n in SOCKET}
    out = []
    idle_new = trc.read(captures / f"{prefix}-faces-tabs-idle-kit.png")[..., :3]
    idle_old = original_render(local, size, {})
    for number in sorted(SOCKET):
        name = trc.TABS[number][0]
        glyph = trc.read(masters / f"glyph.{name}.png")
        for state in STATES:
            path = captures / (f"{prefix}-faces-tabs-idle-kit.png" if state == "idle" else f"{prefix}-faces-tab{number}-{state}-kit.png")
            new = trc.read(path)[..., :3]
            old = original_render(local, size, {} if state == "idle" else {number: state})
            m = trc.measure(path, masters, size, number, state)
            ring_vs_socket = ((m["opening_px"][0] - sock[number][0]) / scale, (m["opening_px"][1] - sock[number][1]) / scale)
            dome_vs_socket = ((m["dome_px"][0] - sock[number][0]) / scale, (m["dome_px"][1] - sock[number][1]) / scale)
            ne, oe = edge_fit(new, sock[number], scale), edge_fit(old, sock[number], scale)
            # the glyph alone, matched where the shifted glyph should lie; the original keeps the glyph's place against its dome, which the game restores by the shift
            gshift = (trc.GLYPH_SHIFT[0] * scale, trc.GLYPH_SHIFT[1] * scale)
            gm = trc.match(trc.read(path), glyph, (trc.TAB_UNITS * scale,) * 2, (m["dome_px"][0] - trc.TAB_UNITS * scale / 2 + gshift[0], m["dome_px"][1] - trc.TAB_UNITS * scale / 2 + gshift[1]), glyph[..., 3] >= 250, reach=1.5)
            glyph_vs_dome = ((gm.x + trc.TAB_UNITS * scale / 2 - m["dome_px"][0] - gshift[0]) / scale, (gm.y + trc.TAB_UNITS * scale / 2 - m["dome_px"][1] - gshift[1]) / scale)
            row = {"art": number, "state": state, "size": f"{size[0]}x{size[1]}", "ring_vs_socket": ring_vs_socket, "dome_vs_socket": dome_vs_socket,
                   "edge_new_minus_original": ((ne[0] - oe[0]) / scale, (ne[1] - oe[1]) / scale), "edge_radius": (ne[2], oe[2]),
                   "edge_new_vs_socket": ((ne[0] - sock[number][0]) / scale, (ne[1] - sock[number][1]) / scale), "edge_original_vs_socket": ((oe[0] - sock[number][0]) / scale, (oe[1] - sock[number][1]) / scale), "glyph_vs_dome": glyph_vs_dome}
            if state != "idle":
                s_new = shift(idle_new, new, sock[number], scale)
                s_old = shift(idle_old, old, sock[number], scale)
                row["shift_new"] = (s_new[0] / scale, s_new[1] / scale)
                row["shift_original"] = (s_old[0] / scale, s_old[1] / scale)
            out.append(row)
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--captures", type=Path, required=True)
    parser.add_argument("--prefix", required=True)
    parser.add_argument("--masters", type=Path, required=True)
    parser.add_argument("--size", required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--json", type=Path)
    args = parser.parse_args(argv)
    width, height = (int(part) for part in args.size.split("x"))
    table = rows(args.captures, args.prefix, args.masters, (width, height), args.local_root or prompt_library.default_local_root())
    f = lambda p: f"({p[0]:+.3f}, {p[1]:+.3f})"  # noqa: E731
    for r in table:
        print(f"tab {r['art']} {r['state']:7} ring-socket {f(r['ring_vs_socket'])} edge-orig {f(r['edge_new_minus_original'])} dome-socket {f(r['dome_vs_socket'])} glyph-dome {f(r['glyph_vs_dome'])}" +
              (f" shift new {f(r['shift_new'])} orig {f(r['shift_original'])}" if "shift_new" in r else ""))
    if args.json:
        args.json.write_text(json.dumps(table))
    return 0


if __name__ == "__main__":
    sys.exit(main())
