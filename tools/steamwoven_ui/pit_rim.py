#!/usr/bin/env python3
"""ARC-UI-4615: the brass rim and the shadow of the item grids' pits, measured on the original's frames.

    python3 -B tools/steamwoven_ui/pit_rim.py list
    python3 -B tools/steamwoven_ui/pit_rim.py measure --frames CENSUS_FRAMES_DIR
    python3 -B tools/steamwoven_ui/pit_rim.py build --masters DIR --frames CENSUS_FRAMES_DIR [--out DIR] [--only ID,...]
    python3 -B tools/steamwoven_ui/pit_rim.py self-test

`window_parts.py` cuts the pits (`fixture.pack_pit`, `fixture.holder_pit_loot`, `fixture.holder_pit_barter`) from the player's old HD frames, whose brass rim is 3.1 units thick, grown outward from the original's
black ground, with a cast shadow lower right that the original does not have. The original's frames (arts 221, 234 and 235; `local/steamwoven-ui/census/frames/<art>-<name>/f0.png`) are read here, at their own
units, and the cut master is re-ruled to what they show:

  - **ground**: the pit's black ground is the original's rectangle (the first cell's top left to the last cell's far edge, read from the art: a dark region ringed by the rim); the HD master's own pixels
    inside it (the scroll chain) are kept, and its black fills the rest;
  - **rim**: 2 units thick outside that rectangle, as in the original, drawn from the old HD rim's profile squeezed to 2 units (its highlight and brass grain stay), then toned per side so that the mean colour
    of each side's band equals the original's and is flat across it (only the grain along the side stays; the top and left are dim, the bottom and right bright, as in the original's bevel);
  - **shadow**: only what the original shows: a uniform darkening, measured as the band below the bottom rim against the wood beside the pit, 6 units deep, none on the other sides.

Standard library only, on `pngio`. Same input gives the same bytes. No original or derived pixel is in git: this file holds the rule and the places.
"""
from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass
from pathlib import Path

try:
    from . import fixtures, image_archive, pngio
except ImportError:  # run as a script
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import fixtures  # type: ignore
    import image_archive  # type: ignore
    import pngio  # type: ignore

RIM = 2.0  # units: the original's brass rim (two pixels of its art)
SHADOW_ROWS = 6  # units below the bottom rim that the original's art holds (the art ends there)
SHADOW_SOFT = 1.0  # units over which the shadow's last row and its ends fade
MARGIN = 5  # units of wood beside the pit read as the shadow's reference
CORNER = 3  # units left out of a side's band at each end, where the bevel turns
GAIN_LIMITS = (0.4, 3.0)
INNER_LIP = 0.12  # share of the old rim, next to its ground, left out: the HD frame darkens the brass's last pixel there, the original's two pixels run to the black
GRAIN = 0.5  # how much of the old rim's brass grain along a side stays; none of its swing across the band does (ARC-UI-4620: the original's two pixels are flat, and the HD highlight, one of the two rows of the 2.56 px rim at 1024 x 768, read as a lighter rim)
GAIN_STEPS = 6  # depths the old rim's mean colour is read at for a side's gain

SIDES = ("left", "top", "right", "bottom")


@dataclass(frozen=True)
class Pit:
    ident: str
    frame: str  # the census folder of the original's art
    ground: tuple[int, int, int, int]  # x0, y0, x1, y1 in the art's units, x1 and y1 exclusive: the black inside the rim
    x: int  # the part's box in the art's units (window_parts.py)
    y: int
    width: int
    height: int


PITS = (
    Pit("fixture.pack_pit", "221-Inventor", (10, 8, 330, 392), 5, 3, 332, 396),
    Pit("fixture.holder_pit_loot", "234-Loot", (8, 136, 347, 392), 2, 130, 354, 270),
    Pit("fixture.holder_pit_barter", "235-Barter", (8, 168, 347, 392), 3, 163, 353, 236),
)
BY_ID = {pit.ident: pit for pit in PITS}


def luma(rgb) -> float:
    return (rgb[0] + rgb[1] + rgb[2]) / 3.0


def _mean(pixels: list[tuple[int, int, int, int]]) -> tuple[float, float, float]:
    n = max(len(pixels), 1)
    return tuple(sum(p[c] for p in pixels) / n for c in range(3))  # type: ignore[return-value]


# ---------------------------------------------------------------- what the original shows
def side_boxes(pit: Pit) -> dict[str, tuple[int, int, int, int]]:
    """The two-unit band of each side in the art's units (x0, y0, x1, y1; far edges exclusive), without the corners."""
    x0, y0, x1, y1 = pit.ground
    r = int(RIM)
    return {"left": (x0 - r, y0 + CORNER, x0, y1 - CORNER), "top": (x0 + CORNER, y0 - r, x1 - CORNER, y0),
            "right": (x1, y0 + CORNER, x1 + r, y1 - CORNER), "bottom": (x0 + CORNER, y1, x1 - CORNER, y1 + r)}


def box_pixels(image: pngio.Image, box: tuple[int, int, int, int]) -> list[tuple[int, int, int, int]]:
    return [image.pixel(x, y) for y in range(box[1], box[3]) for x in range(box[0], box[2])]


def read_original(pit: Pit, frames: Path) -> dict:
    """The original's numbers for a pit: the mean colour of each side's rim band, the darkening below the pit, and the check that its ground really is dark and ringed by brass."""
    image = pngio.read(frames / pit.frame / "f0.png")
    boxes = side_boxes(pit)
    rim = {side: _mean(box_pixels(image, box)) for side, box in boxes.items()}
    x0, y0, x1, y1 = pit.ground
    r = int(RIM)
    for side, mean in rim.items():
        if luma(mean) < 40 or mean[0] - mean[2] < 35:  # brass is dim at the top (about 55) but yellow; the wood beside it is grey-brown
            raise ValueError(f"{pit.ident}: the original's {side} rim at {boxes[side]} is not brass (mean {tuple(round(v) for v in mean)}): the table's ground rectangle is wrong")
    inside = _mean(box_pixels(image, (x0 + 4, y0 + 4, x0 + 28, y0 + 28)))
    if luma(inside) > 20:
        raise ValueError(f"{pit.ident}: the original's ground at its first cell is not dark")
    below = luma(_mean(box_pixels(image, (x0 - r + CORNER, y1 + r, x1 + r - CORNER, y1 + r + SHADOW_ROWS))))
    wood = luma(_mean(box_pixels(image, (x0 - r - MARGIN, y0, x0 - r - 1, y1)) + box_pixels(image, (x1 + r + 1, y0, x1 + r + MARGIN, y1))))
    return {"rim": rim, "wood": wood, "below": below, "darkening": min(max(1.0 - below / wood, 0.0), 1.0)}


# ---------------------------------------------------------------- the old master
@dataclass(frozen=True)
class OldRim:
    inner: dict[str, float]  # the master px where the old black ground begins on each side (a pixel edge)
    thick: dict[str, float]  # the old rim's thickness in px on each side


def _scan(master: pngio.Image, coords: list[tuple[int, int]]) -> tuple[int, int]:
    """First pixel of the opaque brass and the first of at least three black ones after it, along `coords` (outside in)."""
    first = None
    for i, (x, y) in enumerate(coords):
        p = master.pixel(x, y)
        if first is None:
            if p[3] > 200 and luma(p) > 60:
                first = i
        elif i - first > 3 and all(master.pixel(*coords[i + k])[3] > 200 and luma(master.pixel(*coords[i + k])) < 8 for k in range(min(3, len(coords) - i))):
            return first, i
    raise ValueError("no brass rim followed by a black ground along the scan: not a pit master")


def locate_old(master: pngio.Image) -> OldRim:
    w, h = master.w, master.h
    mx, my = w // 2 + w // 25, int(h * 0.45)
    left = _scan(master, [(x, my) for x in range(w)])
    right = _scan(master, [(x, my) for x in range(w - 1, -1, -1)])
    top = _scan(master, [(mx, y) for y in range(h)])
    bottom = _scan(master, [(mx, y) for y in range(h - 1, -1, -1)])
    inner = {"left": float(left[1]), "top": float(top[1]), "right": float(w - right[1]), "bottom": float(h - bottom[1])}
    thick = {"left": float(left[1] - left[0]), "top": float(top[1] - top[0]), "right": float(right[1] - right[0]), "bottom": float(bottom[1] - bottom[0])}
    return OldRim(inner, thick)


def sample(master: pngio.Image, x: float, y: float) -> tuple[float, float, float]:
    """Bilinear RGB at a continuous position (pixel i covers i .. i + 1), edges clamped."""
    fx, fy = x - 0.5, y - 0.5
    ix, iy = int(fx // 1), int(fy // 1)
    tx, ty = fx - ix, fy - iy
    out = [0.0, 0.0, 0.0]
    for dy, wy in ((0, 1 - ty), (1, ty)):
        for dx, wx in ((0, 1 - tx), (1, tx)):
            p = master.pixel(min(max(ix + dx, 0), master.w - 1), min(max(iy + dy, 0), master.h - 1))
            for c in range(3):
                out[c] += p[c] * wx * wy
    return out[0], out[1], out[2]


# ---------------------------------------------------------------- the new master
def overlap(lo: float, hi: float, a: float, b: float) -> float:
    return max(0.0, min(hi, b) - max(lo, a))


def build_pit(master: pngio.Image, pit: Pit, original: dict) -> pngio.Image:
    """The re-ruled master of a pit from its cut master and the original's numbers (`read_original`)."""
    w, h = master.w, master.h
    kx, ky = w / pit.width, h / pit.height
    old = locate_old(master)
    gx0, gy0, gx1, gy1 = ((pit.ground[0] - pit.x) * kx, (pit.ground[1] - pit.y) * ky, (pit.ground[2] - pit.x) * kx, (pit.ground[3] - pit.y) * ky)
    thick_new = {"left": RIM * kx, "right": RIM * kx, "top": RIM * ky, "bottom": RIM * ky}
    ox0, oy0, ox1, oy1 = gx0 - thick_new["left"], gy0 - thick_new["top"], gx1 + thick_new["right"], gy1 + thick_new["bottom"]
    scale_old = {s: old.thick[s] / thick_new[s] for s in SIDES}

    def old_position(side: str, d: float, along: float) -> tuple[float, float]:
        back = (INNER_LIP * old.thick[side]) + d * scale_old[side] * (1.0 - INNER_LIP)
        if side == "left":
            return old.inner["left"] - back, along
        if side == "right":
            return old.inner["right"] + back, along
        if side == "top":
            return along, old.inner["top"] - back
        return along, old.inner["bottom"] + back

    def raw_rim(side: str, d: float, x: float, y: float) -> tuple[float, float, float]:
        px, py = old_position(side, d, y if side in ("left", "right") else x)
        return sample(master, px, py)

    # the old rim's cross-section of each side (its mean colour at a depth over the whole side, measured at exactly the depths the new pixels read) and
    # the gain: the original's mean colour over the band, against the squeezed old profile's mean over the same stretch
    measured: dict[tuple[str, float], list[float]] = {}

    def cross_section(side: str, d: float) -> list[float]:
        """The side's mean colour at depth `d` (px from the ground), over the side without its corners."""
        key = (side, round(d, 6))
        if key not in measured:
            vertical = side in ("left", "right")
            lo, hi = ((gy0 + CORNER * ky, gy1 - CORNER * ky) if vertical else (gx0 + CORNER * kx, gx1 - CORNER * kx))
            total = [0.0, 0.0, 0.0]
            n = 0
            t = lo
            while t < hi:
                value = raw_rim(side, d, t, t)
                for c in range(3):
                    total[c] += value[c]
                n += 1
                t += 1.0
            measured[key] = [total[c] / n for c in range(3)]
        return measured[key]

    gain: dict[str, tuple[float, float, float]] = {}
    for side in SIDES:
        rows = [cross_section(side, (j + 0.5) / GAIN_STEPS * thick_new[side]) for j in range(GAIN_STEPS)]
        target = original["rim"][side]
        gain[side] = tuple(min(max(target[c] / max(sum(row[c] for row in rows) / len(rows), 1.0), GAIN_LIMITS[0]), GAIN_LIMITS[1]) for c in range(3))  # type: ignore[assignment]

    darkening = original["darkening"]
    shadow_h = SHADOW_ROWS * ky
    soft_y, soft_x = SHADOW_SOFT * ky, SHADOW_SOFT * kx
    data = bytearray(w * h * 4)
    for y in range(h):
        vy_in = overlap(y, y + 1, gy0, gy1)
        vy_out = overlap(y, y + 1, oy0, oy1)
        yc = y + 0.5
        for x in range(w):
            vx_in = overlap(x, x + 1, gx0, gx1)
            vx_out = overlap(x, x + 1, ox0, ox1)
            a_in, a_out = vx_in * vy_in, vx_out * vy_out
            xc = x + 0.5
            shadow = 0.0
            if a_out < 1.0 and yc > oy1 - 1 and yc < oy1 + shadow_h:
                fy = min(1.0, (oy1 + shadow_h - yc) / soft_y)
                fx = min(1.0, (xc - ox0) / soft_x, (ox1 - xc) / soft_x)
                shadow = darkening * max(0.0, fy) * max(0.0, fx)
            if a_out <= 0.0 and shadow <= 0.0:
                continue
            colour = [0.0, 0.0, 0.0]
            if a_out > 0.0:
                inner_rgb = [0.0, 0.0, 0.0]
                if a_in > 0.0 and old.inner["left"] <= xc < old.inner["right"] and old.inner["top"] <= yc < old.inner["bottom"]:
                    p = master.pixel(x, y)
                    inner_rgb = [float(p[0]), float(p[1]), float(p[2])]
                rim_a = a_out - a_in
                rim_rgb = [0.0, 0.0, 0.0]
                if rim_a > 1e-6:
                    dist = {"left": (gx0 - xc) / kx, "right": (xc - gx1) / kx, "top": (gy0 - yc) / ky, "bottom": (yc - gy1) / ky}
                    side = max(dist, key=dist.get)  # type: ignore[arg-type]
                    d_px = max(dist[side], 0.0) * (kx if side in ("left", "right") else ky)
                    d_px = min(d_px, thick_new[side] - 1e-3)
                    raw = raw_rim(side, d_px, xc, yc)
                    mean = cross_section(side, d_px)
                    target = original["rim"][side]
                    rim_rgb = [min(max(target[c] + GRAIN * (raw[c] - mean[c]) * gain[side][c], 0.0), 255.0) for c in range(3)]
                colour = [(a_in * inner_rgb[c] + rim_a * rim_rgb[c]) / a_out for c in range(3)]
            alpha = a_out + shadow * (1.0 - a_out)
            straight = [colour[c] * a_out / alpha for c in range(3)] if alpha > 0 else [0.0, 0.0, 0.0]
            i = (y * w + x) * 4
            data[i:i + 4] = bytes([int(round(min(max(v, 0.0), 255.0))) for v in straight] + [int(round(min(max(alpha, 0.0), 1.0) * 255))])
    return pngio.Image(w, h, data)


def measure_master(master: pngio.Image, pit: Pit) -> dict:
    """The numbers of a master in the art's units: each side's rim band mean, the thickness read by scanning, the shadow's alpha below."""
    kx, ky = master.w / pit.width, master.h / pit.height
    old = locate_old(master)
    out: dict = {"thick_units": {s: old.thick[s] / (kx if s in ("left", "right") else ky) for s in SIDES}, "rim": {}}
    x0, y0, x1, y1 = ((pit.ground[0] - pit.x) * kx, (pit.ground[1] - pit.y) * ky, (pit.ground[2] - pit.x) * kx, (pit.ground[3] - pit.y) * ky)
    r = RIM
    boxes = {"left": (x0 - r * kx, y0 + CORNER * ky, x0, y1 - CORNER * ky), "right": (x1, y0 + CORNER * ky, x1 + r * kx, y1 - CORNER * ky),
             "top": (x0 + CORNER * kx, y0 - r * ky, x1 - CORNER * kx, y0), "bottom": (x0 + CORNER * kx, y1, x1 - CORNER * kx, y1 + r * ky)}
    for side, (a, b, c, d) in boxes.items():
        pixels = [master.pixel(x, y) for y in range(int(b + 0.5), int(d + 0.5)) for x in range(int(a + 0.5), int(c + 0.5))]
        out["rim"][side] = _mean(pixels)
    ys = range(int((y1 + r * ky) + 1), min(master.h, int(y1 + r * ky + SHADOW_ROWS * ky - 2)))
    xs = range(int(x0 + 10 * kx), int(x1 - 10 * kx), 7)
    alphas = [master.pixel(x, y)[3] / 255.0 for y in ys for x in xs]
    out["shadow_below"] = sum(alphas) / max(len(alphas), 1)
    right_x = range(int(x1 + (r + 1) * kx), min(master.w, int(x1 + (r + 5) * kx)))
    mid_y = range(int(y0 + 20 * ky), int(y1 - 20 * ky), 9)
    out["shadow_right"] = sum(master.pixel(x, y)[3] for x in right_x for y in mid_y) / 255.0 / max(len(right_x) * len(mid_y), 1)
    return out


def edge_units(master: pngio.Image, pit: Pit) -> dict[str, tuple[float, float]]:
    """Where a master's rim begins and ends, in the art's units: per side (outer edge, inner edge), read at sub-pixel by the alpha coverage of the outer edge and the coverage of the last rim pixel against the black ground.
    The original's are the table's ground edge and that edge plus or minus `RIM`."""
    kx, ky = master.w / pit.width, master.h / pit.height
    w, h = master.w, master.h
    mx, my = w // 2 + w // 25, int(h * 0.45)
    lines = {"left": [(x, my) for x in range(w)], "right": [(x, my) for x in range(w - 1, -1, -1)],
             "top": [(mx, y) for y in range(h)], "bottom": [(mx, y) for y in range(h - 1, -1, -1)]}
    out = {}
    for side, coords in lines.items():
        alpha = [master.pixel(x, y)[3] / 255.0 for x, y in coords]
        light = [luma(master.pixel(x, y)) for x, y in coords]
        first = next(i for i, a in enumerate(alpha) if a >= 0.99)
        outer = first - (alpha[first - 1] if first > 0 else 0.0)
        k = next(i for i in range(first + 2, len(light)) if light[i] < 10.0)  # the first black pixel; the one before it holds the rim's last fraction
        inner = (k - 1) + min(max(light[k - 1] / max(light[k - 2], 1.0), 0.0), 1.0)
        scale, origin = (kx, pit.x) if side in ("left", "right") else (ky, pit.y)
        total = w if side in ("left", "right") else h
        if side in ("left", "top"):
            out[side] = (origin + outer / scale, origin + inner / scale)
        else:
            out[side] = (origin + (total - outer) / scale, origin + (total - inner) / scale)
    return out


def expected_edges(pit: Pit) -> dict[str, tuple[float, float]]:
    x0, y0, x1, y1 = pit.ground
    return {"left": (x0 - RIM, float(x0)), "top": (y0 - RIM, float(y0)), "right": (x1 + RIM, float(x1)), "bottom": (y1 + RIM, float(y1))}


def build(masters: Path, frames: Path, out: Path, only: set[str] | None = None) -> list[str]:
    out.mkdir(parents=True, exist_ok=True)
    done = []
    for pit in PITS:
        if only and pit.ident not in only:
            continue
        master = pngio.read(masters / f"{pit.ident}.png")
        if (master.w, master.h) != fixtures.BY_ID[pit.ident].master:
            raise ValueError(f"{pit.ident}: the cut master is {master.w} x {master.h}, the fixture's size is {fixtures.BY_ID[pit.ident].master}")
        pngio.write(out / f"{pit.ident}.png", build_pit(master, pit, read_original(pit, frames)))
        done.append(pit.ident)
    return done


# ---------------------------------------------------------------- self-test on a synthetic pit (no game pixel)
def _synthetic_master(width: int, height: int, thick: int, pit: Pit) -> pngio.Image:
    """An old-style pit master: a rim `thick` px thick round a black ground, a faint shadow outside it, a brass block (the chain) inside."""
    kx, ky = width / pit.width, height / pit.height
    gx0, gy0, gx1, gy1 = ((pit.ground[0] - pit.x) * kx + 3, (pit.ground[1] - pit.y) * ky + 3, (pit.ground[2] - pit.x) * kx - 3, (pit.ground[3] - pit.y) * ky - 3)
    image = pngio.Image.blank(width, height)
    for y in range(height):
        for x in range(width):
            inside = gx0 <= x < gx1 and gy0 <= y < gy1
            ring = gx0 - thick <= x < gx1 + thick and gy0 - thick <= y < gy1 + thick
            if inside:
                chain = gx1 - 30 <= x < gx1 - 20 and gy0 + 20 <= y < gy1 - 20
                rgba = (150, 110, 60, 255) if chain else (0, 0, 0, 255)
            elif ring:
                rgba = (90, 65, 35, 255)
            elif gx0 - thick - 5 <= x < gx1 + thick + 8 and gy0 - thick - 2 <= y < gy1 + thick + 8:
                rgba = (0, 0, 0, 60)
            else:
                rgba = (0, 0, 0, 0)
            image.data[(y * width + x) * 4:(y * width + x) * 4 + 4] = bytes(rgba)
    return image


def self_test() -> int:
    problems = []
    for pit in PITS:
        if pit.ident not in fixtures.BY_ID or not fixtures.BY_ID[pit.ident].cut:
            problems.append(f"{pit.ident}: not a cut fixture of the kit")
            continue
        x0, y0, x1, y1 = pit.ground
        r = int(RIM)
        if not (pit.x <= x0 - r and pit.y <= y0 - r and x1 + r <= pit.x + pit.width and y1 + r + SHADOW_ROWS <= pit.y + pit.height + 1):
            problems.append(f"{pit.ident}: the rim or its shadow leaves the part's box")
    pit = Pit("synthetic", "none", (10, 10, 70, 60), 4, 4, 80, 64)  # 8 px per unit: 640 x 512
    master = _synthetic_master(640, 512, 26, pit)
    original = {"rim": {"left": (120.0, 95.0, 50.0), "top": (125.0, 100.0, 50.0), "right": (156.0, 115.0, 66.0), "bottom": (160.0, 120.0, 70.0)}, "darkening": 0.12}
    new = build_pit(master, pit, original)
    again = build_pit(master, pit, original)
    if new.data != again.data:
        problems.append("not deterministic")
    got = measure_master(new, pit)
    for side in SIDES:
        if abs(got["thick_units"][side] - RIM) > 0.2:
            problems.append(f"the {side} rim is {got['thick_units'][side]:.2f} units thick, not {RIM}")
        for c in range(3):
            if abs(got["rim"][side][c] - original["rim"][side][c]) > 6.0:
                problems.append(f"the {side} rim's mean colour {tuple(round(v) for v in got['rim'][side])} is not the original's {original['rim'][side]}")
                break
    if abs(got["shadow_below"] - 0.12) > 0.03:
        problems.append(f"the shadow below is {got['shadow_below']:.3f}, not 0.12")
    if got["shadow_right"] > 0.01:
        problems.append("a shadow lies to the right of the pit")
    chain_x, chain_y = int((70 - 4) * 8 - 3 - 25), 256
    if new.pixel(chain_x, chain_y)[:3] != (150, 110, 60):
        problems.append("the chain inside the ground is not kept")
    if new.pixel(int((10 - 4) * 8 + 40), int((10 - 4) * 8 + 40))[:4] != (0, 0, 0, 255):
        problems.append("the ground is not pure black")
    if new.pixel(2, 2)[3] != 0:
        problems.append("the far corner is not see-through")
    for problem in problems:
        print("PIT RIM FAIL:", problem)
    if problems:
        return 1
    print(f"PIT RIM PASS: {len(PITS)} pits inside their boxes, a 26 px rim squeezed to {RIM} units and toned per side, shadow only below, chain kept, deterministic")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("list")
    measure = sub.add_parser("measure")
    measure.add_argument("--frames", type=Path, required=True, help="the census frames folder (`local/steamwoven-ui/census/frames`)")
    measure.add_argument("--masters", type=Path, default=None, help="also measure these masters")
    build_parser = sub.add_parser("build")
    build_parser.add_argument("--masters", type=Path, required=True, help="the cut masters (window_parts.py build)")
    build_parser.add_argument("--frames", type=Path, required=True, help="the census frames folder")
    build_parser.add_argument("--out", type=Path, default=None)
    build_parser.add_argument("--only", default="")
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "list":
        for pit in PITS:
            print(f"{pit.ident}  art folder {pit.frame}  ground {pit.ground}  box {pit.x}, {pit.y} {pit.width} x {pit.height}")
        return 0
    if args.command == "self-test":
        return self_test()
    if args.command == "measure":
        for pit in PITS:
            numbers = read_original(pit, args.frames)
            print(pit.ident, "original:", {k: ({s: tuple(round(v, 1) for v in m) for s, m in val.items()} if k == "rim" else round(val, 3)) for k, val in numbers.items()})
            if args.masters:
                got = measure_master(pngio.read(args.masters / f"{pit.ident}.png"), pit)
                print(pit.ident, "edges (outer, inner) offset from the original's, units:", {side: tuple(round(a - b, 3) for a, b in zip(pair, expected_edges(pit)[side])) for side, pair in edge_units(pngio.read(args.masters / f"{pit.ident}.png"), pit).items()})
                print(pit.ident, "master:", {k: ({s: tuple(round(v, 1) for v in m) for s, m in val.items()} if k == "rim" else {s: round(v, 2) for s, v in val.items()} if isinstance(val, dict) else round(val, 3)) for k, val in got.items()})
        return 0
    only = {item for item in args.only.split(",") if item}
    unknown = only - set(BY_ID)
    if unknown:
        print("unknown pit:", ", ".join(sorted(unknown)), file=sys.stderr)
        return 2
    out = args.out or fixtures.default_out()
    image_archive.warn_if_ephemeral(out, "pit_rim.py build")
    try:
        done = build(args.masters, args.frames, out, only or None)
    except (ValueError, pngio.PngError, OSError) as error:
        print("PIT RIM FAIL:", error, file=sys.stderr)
        return 2
    print("PIT RIM wrote", ", ".join(done))
    return 0


if __name__ == "__main__":
    sys.exit(main())
