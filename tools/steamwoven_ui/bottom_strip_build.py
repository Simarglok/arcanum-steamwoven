"""ARC-UI-5836: the board of the play screen's bottom strip rebuilt from the original's own picture (art 184), by rule, nothing generated.

    python3 -B tools/steamwoven_ui/bottom_strip_build.py --out DIR [--local-root DIR]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). The way of the accepted top strip (`top_strip_build.py`, #3189): the measure is the original.

- wood: every field of the strip (the two panels, the bar behind the slots, each slot's well, the two hollow squares) keeps the original's own figure, shadows and light, enlarged within
  the field so that nothing runs over an edge, and between the original's pixels stands the fibre of a drawn wood as strong as the original's own grain there;
- where a part of the strip lies (columns, rings, brackets, dials, slot frames: layers of their own) the wood goes on under it, carried on from the wood round it;
- straight edges (the upper edge, the bevels of the read-out and of the hollow squares, the panels' inner sides) keep the original's pixel rows, sharp across and even along;
- the two curves: a smooth line through the original's stairs; what lies across it is read along it and drawn along it (`top_strip_build.curve_colours`).

The four round openings are the original's circles. Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import top_strip_build as ts  # noqa: E402

UNITS = (800, 159)
SIZE = (2880, 570)
KX, KY = SIZE[0] / UNITS[0], SIZE[1] / UNITS[1]
LUMA = ts.LUMA
FIGURE_SOFT, OWN = (0.72, 1.08), 0.55                 # as on the top strip
HOLES = ((105.83, 35.78), (712.83, 34.78), (668.83, 72.78), (712.83, 117.78))   # units: the centres of the round openings of art 184
HOLE_R = 19.67
RING = (0.6, 0.0, 24.8)                               # the original's ring stands 0.6 unit right of its opening; its outer radius
# The panels' boundary at the two curves, (y, x) in units, read from the original's stairs; above it runs straight up, below it turns along y = 48.
LEFT_CURVE = ((22.0, 153.0), (25.5, 153.2), (28.5, 153.9), (31.0, 154.7), (33.5, 156.0), (35.5, 157.2), (36.5, 158.0), (38.5, 159.4), (39.5, 160.4), (40.5, 161.3), (41.5, 162.3), (42.5, 163.5), (43.5, 165.0), (44.5, 166.6),
              (45.5, 168.6), (46.5, 171.2), (47.4, 174.5), (47.9, 178.0))
RIGHT_CURVE = ((22.0, 649.0), (25.5, 648.9), (28.5, 648.5), (31.0, 647.9), (32.5, 647.2), (34.5, 646.2), (36.5, 644.8), (37.5, 644.0), (38.5, 643.0), (39.5, 642.0), (40.5, 641.0), (41.5, 640.0), (42.5, 638.8), (43.5, 637.6),
               (44.5, 636.0), (45.5, 634.4), (46.5, 632.0), (47.4, 628.8), (47.9, 625.0))
FLOOR = 48                                            # the panels' boundary under the curves
SIDE = (183, 618)                                     # ... and beside the message window
BAR_END = 45                                          # the bar behind the slots ends, the black of the message window begins
SLOTS = (196, 235, 274, 313, 352, 416, 454, 493, 532, 571)   # units: the bright left column of each slot's frame (rows 2 to 36)
SLOT = (36, 2, 35)                                    # the frame's width, its first row and its height; the well lies in columns 2 to 32, rows 4 to 34 of the strip


class StripError(ts.StripError):
    pass


def stepped(rows: np.ndarray, scale: float, count: int, start: float, step: float = 1.6) -> np.ndarray:
    """Rows of the original's pixels at master pixels: each keeps its whole width, the first and the last too, with a step of `step` master px between two."""
    at = (np.arange(count) + 0.5) / scale + start - 0.5
    low = np.floor(at).astype(int)
    share = np.clip((at - low - 0.5) * scale / step + 0.5, 0, 1)[:, None]
    last = len(rows) - 1
    return rows[np.clip(low, 0, last)] * (1 - share) + rows[np.clip(low + 1, 0, last)] * share


def crisp(image: np.ndarray, size: tuple[int, int] = SIZE, start: tuple[float, float] = (0, 0), scale: tuple[float, float] = (KX, KY), step: float = 1.6) -> np.ndarray:
    """Enlarged with each pixel kept whole; `start` is the pixel at the result's corner."""
    planes = image[..., None] if image.ndim == 2 else image
    h, w, c = planes.shape
    out = stepped(planes.reshape(h, -1).astype(float), scale[1], size[1], start[1], step).reshape(size[1], w, c).transpose(1, 0, 2)
    out = stepped(out.reshape(w, -1), scale[0], size[0], start[0], step).reshape(size[0], size[1], c).transpose(1, 0, 2)
    return out[..., 0] if image.ndim == 2 else out


def curve(points, x_straight: float, x_end: float) -> np.ndarray:
    """The boundary as a polyline each 0.1 unit: straight down, the quarter curve softly through the read points, then level to `x_end`."""
    p = [(y, x_straight) for y in range(-8, 21, 2)] + list(points) + [(FLOOR, x) for x in np.linspace(points[-1][1], x_end, 6)[1:]]
    p = np.array(p, float)[:, ::-1]
    steps = np.concatenate(([0], np.cumsum(np.hypot(*np.diff(p, axis=0).T))))
    s = np.arange(0, steps[-1], 0.1)
    line = np.column_stack((np.interp(s, steps, p[:, 0]), np.interp(s, steps, p[:, 1])))
    return ndi.gaussian_filter1d(line, 16, axis=0, mode="nearest")


def beyond(line: np.ndarray, x: np.ndarray, y: np.ndarray, left: bool) -> tuple[np.ndarray, np.ndarray]:
    """(place along the line in units, signed distance from it: the panel's side positive)."""
    s, d = np.empty(x.shape), np.empty(x.shape)
    for i in range(0, x.size, 4000):
        gap = np.hypot(x.ravel()[i:i + 4000, None] - line[:, 0], y.ravel()[i:i + 4000, None] - line[:, 1])
        s.ravel()[i:i + 4000], d.ravel()[i:i + 4000] = gap.argmin(1) * 0.1, gap.min(1)
    edge = np.interp(y, line[:, 1], line[:, 0])
    panel = ((x < edge) if left else (x > edge)) | (y > FLOOR)
    return s, np.where(panel, d, -d)


# ---- the fields and the edges, units

def box(x0, y0, x1, y1) -> np.ndarray:
    out = np.zeros(UNITS[::-1], bool)
    out[y0:y1, x0:x1] = True
    return out


def fields(lines: dict) -> dict[str, np.ndarray]:
    """The strip's fields of wood; an edge is drawn over their borders."""
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    left = ((gx < np.interp(gy, lines["left"][:, 1], lines["left"][:, 0])) & (gy < FLOOR)) | ((gy > FLOOR) & (gx < SIDE[0]))
    right = ((gx > np.interp(gy, lines["right"][:, 1], lines["right"][:, 0])) & (gy < FLOOR)) | ((gy > FLOOR) & (gx > SIDE[1]))
    out = {"left": left & (gy > 5), "right": right & (gy > 5)}
    for i, (x0, x1) in enumerate(((69, 101), (114, 146))):
        out[f"hollow{i}"] = box(x0, 107, x1, 139)
        out["left"] &= ~box(x0 - 4, 103, x1 + 4, 143)
    out["left"] &= ~box(57, 65, 160, 96)
    out["bar"] = ~left & ~right & (gy > 2) & (gy < BAR_END) & (gx > 153) & (gx < 649)
    for i, x in enumerate(SLOTS):
        out[f"well{i}"] = box(x, 2, x + SLOT[0], 37)       # the well's wood and shadow run on under the frame, a layer of its own
        out["bar"] &= ~box(x, 2, x + SLOT[0], 37)
    return out


# The edges (x0, y0, x1, y1, along): pixels kept whole across, softened along ("x" or "y"); where two cross the original's own pixel stands.
EDGES = [(0, 0, 153, 5, "x"), (650, 0, 800, 5, "x"), (153, 0, 650, 2, "x"),
         (56, 65, 161, 69, "x"), (56, 92, 161, 97, "x"), (57, 64, 61, 97, "y"), (156, 65, 161, 97, "y"),
         (183, 49, 187, 159, "y"), (613, 49, 619, 159, "y")]
for _x in (65, 110):
    EDGES += [(_x, 103, _x + 41, 107, "x"), (_x, 139, _x + 41, 144, "x"), (_x, 103, _x + 4, 144, "y"), (_x + 36, 103, _x + 41, 144, "y")]
SQUARES = ((65, 103, 106, 144), (110, 103, 151, 144))   # the frames of the two hollow squares; their lines are one unit thin
LINE_STEP = 0.5                                       # master px between two of their pixels, so that a thin line outlives the baked steps
LINE_GAIN = (0.12, 0.35)                              # how much farther each stands from its two neighbours: the columns, the rows
# Parts that are layers of their own (units: x0, y0, x1, y1); the wood goes on under them.
PARTS = ((20, 2, 38, 14), (10, 12, 47, 24), (8, 20, 49, 133), (2, 102, 12, 113), (46, 34, 56, 42), (46, 66, 56, 75), (4, 130, 54, 155),
         (758, 2, 777, 14), (749, 12, 786, 24), (748, 20, 788, 133), (742, 54, 751, 62), (785, 33, 798, 41), (785, 107, 798, 116), (743, 130, 796, 155),
         (164, 56, 192, 147), (608, 56, 637, 149), (161, 15, 167, 27), (637, 14, 643, 26), (387, 5, 417, 38), (205, 40, 596, 50))
SLOT_PART, SLOT_HOLE = (138, 144), (11.4, 15.2, 111.6, 110.6)   # master px: the frame's part and its opening (x, y, width, height), where the original has it when the viewer lays the part's 69, 73 on the middle of the slot's picture
SLOT_BRUSHED = 0.05
SLOT_WEAR = 0.7                                       # how much of one slot's own speckled brass is left over the even line
# Four parts as they were before this rule, with pieces of the old strip painted into them: the slot frames in the dial and the wires, a patch of wood round the plates of the brackets.
NEIGHBOURS = {"hardware.hud_dial": ("archive/ARC-UI-5836/master/hud-dial-source.png", "18dfaf276feb6aa6021a2521f19e6cad59bfab0bea7806921e12f3e8985df601"),
              "hardware.hud_cylinder": ("archive/ARC-UI-5836/master/hud-cylinder-source.png", "b3ae75c3cdff4ec7403a5b30cc2f59d0ffb1b0ded835f98f95a2a245b0ea3065"),
              "hardware.hud_cylinder_r": ("archive/ARC-UI-5836/master/hud-cylinder-r-source.png", "4514815cd72eeadfc0d0a4921f2eba2093f2750201f9187e1b489296cf65a1bb"),
              "hardware.hud_wires": ("archive/ARC-UI-5836/master/hud-wires-source.png", "cf74350517ed88eebb5aa9ea1e257ec7e137f02d3f186f443e44f93632ca7632")}
# The left bracket's own outline where the wood lay round it (master px): the spike (row, half its width) about x 31.5, and the round ends of its two plates (middle and radius).
SPIKE_X, SPIKE = 31.5, ((1.5, 0.4), (6, 2.6), (12, 4.4), (18, 6.4), (22, 8.2), (25, 7.8), (28, 5.2), (31, 6.2), (34.5, 8.2), (37.5, 6.8), (39.5, 6.2), (46, 8.4), (53, 11), (56, 12))
PLATES = ((65.0, 34.0, 24.4), (63.5, 296.5, 22.8))
DIAL_MIDDLE, DIAL_CLEAN = (72.5, 72.0), (39, 58)        # master px; degrees from the level: the dial's steel without the strip or a clamp
ROUND = ((180.0, 20.5, 20.3), (623.6, 20.5, 20.3))     # the dial and the lamp: middle and radius, units
AROUND = 13                                           # units round a part whose wood is carried on under it
WELL = (2, 4, 33, 35)                                 # the well inside a slot's frame, from the frame's left column and the strip's top


def original(local_root: Path) -> np.ndarray:
    found = sorted((local_root / "census" / "frames").glob("184-*/f0.png"))
    if not found:
        raise StripError(f"no frame of art 184 in {local_root / 'census' / 'frames'}")
    image = Image.open(found[0]).convert("RGBA")
    if image.size != UNITS:
        raise StripError(f"art 184 is {image.size}, not {UNITS}")
    return np.asarray(image).astype(float)


def fine_wood(path: Path) -> np.ndarray:
    image = Image.open(path).convert("RGB")
    drawn = np.asarray(image.resize((round(SIZE[0] * ts.STRETCH), 1440), Image.LANCZOS), float)[600:600 + SIZE[1], :SIZE[0]] @ LUMA
    return drawn - ndi.gaussian_filter(drawn, (5.0, 10.0))


def even_fibre(fine: np.ndarray) -> np.ndarray:
    """The fibre with the same strength everywhere."""
    return fine / np.maximum(np.sqrt(ndi.gaussian_filter(fine ** 2, 22)), 0.5)


def enlarge(bare: np.ndarray, known: np.ndarray, fine: np.ndarray) -> np.ndarray:
    """`top_strip_build.enlarge` at this strip's size."""
    figure = ts.spread(bare, known, FIGURE_SOFT)
    grain = np.where(known[..., None], bare - figure, 0)
    power = ndi.gaussian_filter((grain @ LUMA) ** 2, 5) / np.maximum(ndi.gaussian_filter(known.astype(float), 5), 0.05)
    strength = ts.resized(np.sqrt(power), SIZE)
    base = ts.resized(figure, SIZE)
    return base * (1 + fine * strength / np.maximum(base @ LUMA, 6))[..., None] + OWN * ts.resized(grain, SIZE)


def straight(art: np.ndarray, covered: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """(the edges' colours, where they lie), units; what a part hides of an edge is the edge beside the part."""
    total, count = np.zeros_like(art), np.zeros(art.shape[:2])
    for x0, y0, x1, y1, way in EDGES:
        axis = 1 if way == "x" else 0
        seen = (~covered[y0:y1, x0:x1]).astype(float)[..., None]
        colour, weight = art[y0:y1, x0:x1] * seen, seen
        line, near = 0, 0
        for soft, trust in ((4.0, 1.0), (30.0, 0.02)):             # far under a part only the slow mean of the edge is left
            line = line + trust * ndi.gaussian_filter1d(colour, soft, axis=axis, mode="nearest")
            near = near + trust * ndi.gaussian_filter1d(weight, soft, axis=axis, mode="nearest")
        line = line / np.maximum(near, 1e-12)
        total[y0:y1, x0:x1] += line
        count[y0:y1, x0:x1] += 1
    crossing = (count > 1) & ~covered
    return np.where(crossing[..., None], art, total / np.maximum(count, 1)[..., None]), count > 0


def thin_lines(edges: np.ndarray, on_edge: np.ndarray, colour: np.ndarray) -> np.ndarray:
    """The squares' frames with their thin lines set off from the pixels beside them; everything else as it was."""
    seen = np.where(on_edge[..., None], edges, colour)
    out, count = seen.copy(), np.zeros(on_edge.shape)
    for x0, y0, x1, y1, _ in EDGES:
        count[y0:y1, x0:x1] += 1
    for x0, y0, x1, y1, way in EDGES:
        if any(x0 >= a and y0 >= b and x1 <= c and y1 <= d for a, b, c, d in SQUARES):
            axis = 0 if way == "x" else 1
            beside = (np.roll(seen, 1, axis) + np.roll(seen, -1, axis)) / 2
            out[y0:y1, x0:x1] += (LINE_GAIN[1 - axis] * (seen - beside))[y0:y1, x0:x1]
    return np.where(count[..., None] > 1, seen, out).clip(0, 255)   # a corner's own pixels carry both lines already


def carried_on(colour: np.ndarray, known: np.ndarray, field: np.ndarray) -> np.ndarray:
    """The field with its wood carried on under each part, from the wood round that part (`top_strip_build.under_parts`)."""
    out = colour.copy()
    label, count = ndi.label(ndi.binary_dilation(field & ~known, iterations=2))
    for rows, columns in ndi.find_objects(label):
        at = (slice(max(rows.start - AROUND, 0), rows.stop + AROUND), slice(max(columns.start - AROUND, 0), columns.stop + AROUND))
        todo = (field & ~known)[at]
        for reach in (3, 2, 1):                                    # the bar behind the slots is too narrow for a wide surround
            if (ndi.minimum_filter(known[at].astype(int), 2 * reach + 1, mode="constant") > 0).sum() >= 50:
                out[at] = np.where(todo[..., None], ts.under_parts(out[at], known[at], todo, reach), out[at])
                break
        else:
            raise StripError(f"no clean wood round the part at {columns.start}, {rows.start}")
    return out


def softly_on(colour: np.ndarray, known: np.ndarray) -> np.ndarray:
    """The unknown pixels from the known ones round them, the farther the softer (the bar shows too little clean wood round its two dials to carry a figure on)."""
    total, near = 0, 0
    for soft in (0.8, 2.0, 5.0, 12.0, 40.0):
        trust = soft ** -4
        total = total + trust * np.dstack([ndi.gaussian_filter(colour[..., c] * known, soft) for c in range(3)])
        near = near + trust * ndi.gaussian_filter(known.astype(float), soft)
    return np.where(known[..., None], colour, total / np.maximum(near, 1e-30)[..., None])


def field_wood(task) -> np.ndarray:
    colour, field, known, fine, way = task
    if way == "bar":
        return enlarge(softly_on(colour, known), np.ones_like(known), fine)
    if way == "well":
        return enlarge(colour, field, fine)
    return enlarge(carried_on(colour, known, field) if way == "panel" else colour, field, fine)


def under_frame(colour: np.ndarray, slot: int) -> np.ndarray:
    """The strip with a slot's well laid on under the slot's frame: its first and last clean pixels."""
    out, x = colour.copy(), SLOTS[slot]
    ys, xs = np.clip(np.arange(2, 37), WELL[1], WELL[3] - 1), np.clip(np.arange(36), WELL[0], WELL[2] - 1)
    out[2:37, x:x + 36] = colour[np.ix_(ys, xs + x)]
    return out


def strip_plane(art: np.ndarray, fine: np.ndarray) -> tuple[np.ndarray, dict]:
    colour = art[..., :3]
    lines = {"left": curve(LEFT_CURVE, 153.0, 183.0), "right": curve(RIGHT_CURVE, 649.0, 618.0)}
    where = fields(lines)
    gy, gx = np.mgrid[0:UNITS[1], 0:UNITS[0]] + 0.5
    covered = np.zeros(UNITS[::-1], bool)
    for part in PARTS:
        covered |= box(*part)
    for x, y in HOLES:
        covered |= np.hypot(gx - x - RING[0], gy - y - RING[1]) < RING[2] + 0.6
    for x, y, r in ROUND:
        covered |= np.hypot(gx - x, gy - y) < r
    edges, on_edge = straight(colour, covered)
    fine = even_fibre(fine)
    lined = np.zeros(SIZE[::-1], bool)                             # master px of the two squares' frames, one unit more on each side
    for x0, y0, x1, y1 in SQUARES:
        lined[round((y0 - 1) * KY):round((y1 + 1) * KY), round((x0 - 1) * KX):round((x1 + 1) * KX)] = True

    def drawn(units: np.ndarray, sharp: np.ndarray | None = None) -> np.ndarray:
        soft, hard = crisp(units), crisp(units if sharp is None else sharp, step=LINE_STEP)
        return np.where(lined if units.ndim == 2 else lined[..., None], hard, soft)

    plane = drawn(softly_on(colour, ~covered))
    # the black of the message window keeps its colour, even
    window = box(187, BAR_END, 613, 159)
    even = ts.resized(ts.spread(colour, window & ~covered & ~box(187, 40, 613, 52), 2.0), SIZE)
    mask = crisp(window.astype(float))[..., None]
    plane = plane * (1 - mask) + even * mask
    tasks = []
    for name, field in where.items():
        well = name.startswith("well")
        known = field if well else field & ~covered & ~on_edge
        tasks.append((under_frame(colour, int(name[4:])) if well else colour, field, known, fine, "panel" if name in lines else name.rstrip("0123456789")))
    with ProcessPoolExecutor(min(6, os.cpu_count() or 1)) as pool:
        for field, wood in zip(where.values(), pool.map(field_wood, tasks)):
            mask = drawn(field.astype(float))[..., None]
            plane = plane * (1 - mask) + wood * mask
    mask = drawn(on_edge.astype(float))[..., None]
    fibre = (1 + 0.05 * fine)[..., None]
    plane = plane * (1 - mask) + drawn(edges, thin_lines(edges, on_edge, colour)) * fibre * mask
    my, mx = np.mgrid[0:SIZE[1], 0:SIZE[0]]
    ux, uy = (mx + 0.5) / KX, (my + 0.5) / KY
    for name, line in lines.items():
        left = name == "left"
        u0, u1 = (145, 183) if left else (618, 657)
        near = ~covered & (gx > u0) & (gx < u1) & (gy > 5) & (gy < FLOOR + 6)
        s0, d0 = beyond(line, gx[near], gy[near], left)
        keep = (d0 > -9) & (d0 < 3)
        s0, d0, c0 = s0[keep], d0[keep], colour[near][keep]
        c0_, c1_ = round(u0 * KX), round(u1 * KX)
        r1 = round((FLOOR + 5) * KY)
        s, d = beyond(line, ux[:r1, c0_:c1_], uy[:r1, c0_:c1_], left)
        read = np.zeros((s.size, 3))
        for i in range(0, s.size, 2000):
            w = np.exp(-0.5 * ((s.ravel()[i:i + 2000, None] - s0) / 1.5) ** 2 - 0.5 * ((d.ravel()[i:i + 2000, None] - d0) / 0.30) ** 2) + 1e-30
            read[i:i + 2000] = (w @ c0) / w.sum(1, keepdims=True)
        read = read.reshape(*s.shape, 3)
        share = np.clip((d + 7.0) / 1.5, 0, 1) * np.clip((2.2 - d) / 1.2, 0, 1) * np.clip((uy[:r1, c0_:c1_] - 5) * KY + 0.5, 0, 1)
        part = plane[:r1, c0_:c1_]
        part[:] = part * (1 - share[..., None]) + read * fibre[:r1, c0_:c1_] * share[..., None]
    return np.clip(plane, 0, 255), {name: [round(float(v), 2) for v in (line[:, 0].min(), line[:, 0].max())] for name, line in lines.items()}


def slot_frame(colour: np.ndarray) -> np.ndarray:
    """The brass frame of one slot (`hardware.hud_slot`, 138 x 144 px RGBA): the mean of the first five of the original (the others stand a part of a unit off), each side even along, each pixel row kept whole."""
    width, top, height = SLOT
    mean = np.mean([colour[top:top + height, x:x + width] for x in SLOTS[:5]], axis=0)
    wide, high = 31, 31                                   # units of the opening
    before = (WELL[0], WELL[1] - top)                     # the frame's columns and rows before it
    across, down = ndi.gaussian_filter1d(mean, 2.5, axis=1, mode="nearest"), ndi.gaussian_filter1d(mean, 2.5, axis=0, mode="nearest")
    ys, xs = np.mgrid[0:height, 0:width]
    own = colour[top:top + height, SLOTS[1]:SLOTS[1] + width]
    across, down = (even + SLOT_WEAR * (ndi.gaussian_filter1d(own, 0.5, axis=axis, mode="nearest") - ndi.gaussian_filter1d(own, 2.5, axis=axis, mode="nearest")) for even, axis in ((across, 1), (down, 0)))
    side = (xs < before[0]) | (xs >= before[0] + wide)
    level = (ys < before[1]) | (ys >= before[1] + high)
    whole = np.where((side & level)[..., None], mean, np.where(side[..., None], down, across))
    w, h = SLOT_PART
    scale = (SLOT_HOLE[2] / wide, SLOT_HOLE[3] / high)
    at_x, at_y = before[0] - SLOT_HOLE[0] / scale[0], before[1] - SLOT_HOLE[1] / scale[1]     # the frame's unit at the part's first pixel
    out = crisp(whole, SLOT_PART, (at_x, at_y), scale)
    ux, uy = (np.arange(w) + 0.5) / scale[0] + at_x, (np.arange(h) + 0.5) / scale[1] + at_y

    def lit(v, a, b, k):
        return np.clip((v - a) * k + 0.5, 0, 1) * np.clip((b - v) * k + 0.5, 0, 1)

    cover = lit(uy, 0, height, scale[1])[:, None] * lit(ux, 0, width, scale[0])[None]
    hole = lit(uy, before[1], before[1] + high, scale[1])[:, None] * lit(ux, before[0], before[0] + wide, scale[0])[None]
    grain = np.random.default_rng(5836).normal(size=(h, w))
    levels, uprights = ndi.gaussian_filter(grain, (0.6, 7)), ndi.gaussian_filter(grain, (7, 0.6))     # the brushed brass runs along each side
    fine = np.where(((ux < before[0]) | (ux >= before[0] + wide))[None], uprights / uprights.std(), levels / levels.std())
    return np.dstack((np.clip(out * (1 + SLOT_BRUSHED * fine)[..., None], 0, 255), 255 * cover * (1 - hole)))


def without_old_pieces(name: str, part: np.ndarray) -> np.ndarray:
    """The dial, the wires or a bracket (RGBA, master px) without the pieces of the old strip in it."""
    out = part.copy()
    if name == "hardware.hud_dial":
        ys, xs = np.mgrid[30:112, 118:135].astype(float)
        dx, dy = xs + 0.5 - DIAL_MIDDLE[0], ys + 0.5 - DIAL_MIDDLE[1]
        far, angle = np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
        first, last = DIAL_CLEAN                          # the dial is round: what the strip hides is laid over with the steel of the clean arcs above and below it, their nearer ends first
        away = last - np.clip(np.abs(angle) / first, 0, 1) * (last - first)
        steel = []
        for side in (-1, 1):
            way = np.radians(np.where(np.abs(angle) > first, np.abs(angle), away)) * side
            at = (DIAL_MIDDLE[1] + far * np.sin(way) - 0.5, DIAL_MIDDLE[0] + far * np.cos(way) - 0.5)
            steel.append(np.dstack([ndi.map_coordinates(part[..., c], at, order=1, mode="nearest") for c in range(3)]))
        lower = np.clip(angle / 30 + 0.5, 0, 1)[..., None]
        share = np.clip((xs - 118) / 3, 0, 1)[..., None]
        out[30:112, 118:135, :3] = part[30:112, 118:135, :3] * (1 - share) + (steel[0] * (1 - lower) + steel[1] * lower) * share
        out[:, 135:, 3] = 0
        return out
    if name.startswith("hardware.hud_cylinder"):
        ys, xs = np.mgrid[0:part.shape[0], 0:part.shape[1]] + 0.5
        if name.endswith("_r"):
            xs = part.shape[1] + 0.5 - xs
        spike = np.interp(ys, *zip(*SPIKE)) - np.abs(xs - SPIKE_X)
        keep = np.ones(part.shape[:2])
        for (cx, cy, r), rows in zip(PLATES, ((0, 56), (297, 324))):
            plate = np.where(xs < cx, r - np.hypot(xs - cx, ys - cy), r - np.abs(ys - cy))
            inside = np.maximum(plate, spike if rows[0] == 0 else 42 - xs)
            here = (ys > rows[0]) & (ys < rows[1])
            keep[here] = np.clip(inside + 0.5, 0, 1)[here]
        out[..., 3] *= keep
        return out
    x = np.arange(part.shape[1])
    out[..., :3] = part[:, np.clip(np.where(x < 15, 30 - x, np.where(x > 99, 198 - x, x)), 0, part.shape[1] - 1), :3]     # the wires run on to the frames beside them
    out[..., 3] = 255
    out[:, :5, 3] = out[:, 106:, 3] = 0                   # units 388 to 416
    out[:, :, 3] *= np.clip((np.arange(part.shape[0]) - 17) / 7, 0, 1)[:, None]
    out[127:, :, 3] = 0                  # above and below them the bar's own wood
    return out


def openings() -> np.ndarray:
    my, mx = np.mgrid[0:SIZE[1], 0:SIZE[0]]
    alpha = np.full(SIZE[::-1], 1.0)
    for x, y in HOLES:
        alpha = np.minimum(alpha, np.clip(np.hypot((mx + 0.5) / KX - x, (my + 0.5) / KY - y) * KX - HOLE_R * KX + 0.5, 0, 1))
    return alpha


def build(local_root: Path, out: Path) -> dict:
    drawn = local_root / ts.WOOD
    if not drawn.is_file() or ts.sha256(drawn) != ts.WOOD_SHA:
        raise StripError(f"{drawn} is not the picture this rule was measured on")
    art = original(local_root)
    plane, curves = strip_plane(art, fine_wood(drawn))
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    pictures = {"board.intbotom": np.dstack((plane, openings() * 255)), "hardware.hud_slot": slot_frame(art[..., :3])}
    for name, (file, digest) in NEIGHBOURS.items():
        if not (local_root / file).is_file() or ts.sha256(local_root / file) != digest:
            raise StripError(f"{local_root / file} is not the picture this rule was made for")
        pictures[name] = without_old_pieces(name, np.asarray(Image.open(local_root / file).convert("RGBA")).astype(float))
    for name, picture in pictures.items():
        picture = np.rint(picture).clip(0, 255).astype(np.uint8)
        picture[picture[..., 3] == 0] = 0
        path = out / f"{name}.png"
        Image.fromarray(picture, "RGBA").save(path)
        files[name] = hashlib.sha256(path.read_bytes()).hexdigest()
    return {"tool": "bottom_strip_build.py", "curves": curves, "files": files}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.local_root is None:
        import fit
        args.local_root = fit.default_local_root()
    record = build(args.local_root, args.out)
    (args.out / "bottom_strip.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    print(f"BOTTOM STRIP board in {args.out}, curves {record['curves']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
