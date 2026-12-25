"""ARC-UI-5889: the small parts of the play screen's bottom strip after the original (art 184, the button arts 470 to 473, the lamp arts 182 and 183).

    python3 -B tools/steamwoven_ui/strip_details.py build --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/strip_details.py batch [--local-root DIR]            (writes the Codex batch the picture came from)

(with the private venv of `schematic.py`: numpy, scipy, Pillow). The measure is the original; every part is lit from the upper left (SWI-KIT-8) and none is a mirror.

- the four round buttons: the dome is read along its circles from the four buttons' frames, so it is round and has its thin gloss; a sign is a drawn outline sunk into the dome, with the
  original's two colours in its own cells; hover and pressed are the same sign lit and the dome darkened as the original's;
- the lamps under the slots, their caps, pins and screws and the wires: drawn by rule at the original's own places in the original's tone. All ten stand in the dial's part: one repeated part
  on the runtime's 6 px grid can neither stand there nor leave out the pins after the fifth and the tenth;
- the two brackets, the dial and the lamp's housing: one Codex picture (batch ARC-UI-5889-details, pinned by hash) drawn over the original's pixels gives outline and detail, the original
  gives place, light and colour, taken broadly; brass has the kit's common wear (`brass.py`);
- the lamp's glass: the original's reds in its fine cells, a round edge, soft bent light.

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bottom_strip_build as bs  # noqa: E402
import brass  # noqa: E402
import column_kit as ck  # noqa: E402

BATCH = "ARC-UI-5889-details"
SHEET, ZOOM = (112, 96), 12                           # units, px a unit
# part -> (its corner in the strip, its corner on the sheet, its size), units
CELLS = {"left": ((160, 54), (0, 0), (34, 96)), "right": ((605, 54), (34, 0), (34, 96)), "dial": ((160, 0), (70, 3), (38, 41)), "lamp": ((605, 0), (70, 50), (38, 41))}
LENS = (623.0, 21.0, 6.7)                             # the lamp's lens (arts 182, 183): middle and radius, units in the strip


def sixteenths(*points):
    return [(x / 16, y / 16) for x, y in points]


def shapes(name: str) -> list:
    """The outline of a part read from the original at 16x (brackets) and 24x (dial and lamp): polygons, and circles as (x, y, r); units in the part's cell."""
    def rect(x0, y0, x1, y1, k=16):
        return [(x0 / k, y0 / k), (x1 / k, y0 / k), (x1 / k, y1 / k), (x0 / k, y1 / k)]
    if name in ("left", "right"):
        m = 0 if name == "left" else 206               # the right finial and cylinder stand this much farther right (sixteenths)
        top = [(176, 48), (192, 48), (194, 120), (208, 130), (206, 170), (194, 200), (212, 260), (212, 300), (222, 320), (224, 368), (160, 368), (160, 350), (128, 304), (128, 290), (160, 240), (174, 200), (160, 170), (160, 130), (174, 120)]
        out = [sixteenths(*((x + m, y) for x, y in top))]
        if name == "left":
            low = [(144, 1184), (240, 1184), (236, 1250), (208, 1300), (208, 1340), (196, 1376), (174, 1376), (162, 1340), (170, 1300), (144, 1250)]
            out += [sixteenths(*low), rect(128, 368, 256, 400), rect(96, 400, 400, 464), rect(80, 464, 256, 688), rect(96, 688, 256, 864), rect(80, 864, 256, 1072), rect(256, 464, 400, 1072), rect(96, 1072, 400, 1136),
                    rect(128, 1136, 256, 1184), rect(272, 1136, 400, 1168), rect(304, 250, 368, 400), rect(304, 1160, 368, 1260), rect(432, 272, 480, 1248)]
            for y in (168, 1352):
                out += [(328 / 16, y / 16, 6.5), rect(328, y - 104, 496, y + 104)]
        else:
            low = [(336, 1184), (446, 1184), (446, 1240), (416, 1300), (416, 1440), (402, 1504), (386, 1504), (368, 1440), (368, 1300), (336, 1240)]
            out += [sixteenths(*low), rect(320, 368, 464, 400), rect(176, 368, 304, 464), rect(288, 400, 480, 464), rect(176, 464, 288, 1072), rect(288, 464, 496, 688), rect(288, 688, 480, 864), rect(288, 864, 496, 1072),
                    rect(176, 1072, 304, 1168), rect(304, 1072, 480, 1136), rect(320, 1136, 464, 1184), rect(96, 272, 144, 1248)]
            for y in (168, 1352):
                out += [(250 / 16, y / 16, 6.5), rect(80, y - 104, 250, y + 104)]
        return out
    if name == "dial":
        return [(20.0, 20.6, 16.4), rect(344, 48, 432, 150, 24), rect(480, 48, 600, 150, 24), rect(340, 744, 432, 846, 24), rect(480, 744, 600, 846, 24), rect(24, 360, 146, 456, 24), rect(24, 504, 146, 624, 24)]
    return [(18.25, 20.6, 16.4), rect(288, 48, 386, 150, 24), rect(432, 48, 528, 146, 24), rect(288, 790, 386, 890, 24), rect(744, 384, 888, 602, 24)]


def mask(name: str, k: int = 1) -> np.ndarray:
    """0..1, `k` px a unit: where the original shows the part."""
    w, h = CELLS[name][2]
    fine = 8 if k == 1 else 4
    picture = Image.new("L", (w * k * fine, h * k * fine), 0)
    draw = ImageDraw.Draw(picture)
    s = k * fine
    for shape in shapes(name):
        if isinstance(shape, tuple):
            x, y, r = shape
            draw.ellipse([(x - r) * s, (y - r) * s, (x + r) * s, (y + r) * s], fill=255)
        else:
            draw.polygon([(x * s, y * s) for x, y in shape], fill=255)
    return np.asarray(picture, float).reshape(h * k, fine, w * k, fine).mean((1, 3)) / 255


def sheet(art: np.ndarray) -> np.ndarray:
    """The four parts of the original on magenta, one px a unit; the lens is a black hole."""
    out = np.zeros((SHEET[1], SHEET[0], 3)) + (255, 0, 255)
    for name, ((x, y), (sx, sy), (w, h)) in CELLS.items():
        cell = art[y:y + h, x:x + w, :3].copy()
        if name == "lamp":
            gy, gx = np.mgrid[0:h, 0:w] + 0.5
            cell[np.hypot(gx + x - LENS[0], gy + y - LENS[1]) < LENS[2]] = 6
        part = mask(name)[:cell.shape[0], :cell.shape[1]] > 0.4
        out[sy:sy + cell.shape[0], sx:sx + cell.shape[1]][part] = cell[part]
    return out


PROMPT = """Redraw the attached picture in high resolution. It shows four small metal fittings from an old 1990s style steam fantasy game interface on a flat pure magenta background (#FF00FF). The first attachment shows the exact pixels enlarged twelve times; the second shows the same picture smoothed. Both show the same thing. Your picture is the same picture, not a new design.

Keep exactly the same canvas, 1344 x 1152, with the four fittings at exactly the same places, with the same outlines, widths and heights as in the attachment.

The four fittings:
1. Left: an upright bracket. At its right a thin flat grey steel rail between two flat steel plates; each plate is square at the right and round at the left and holds one round domed brass screw with a cross slot. At its left a wide glass tube in two broad knurled brass sleeves, one above and one below the bare glass, between bright polished steel collars, with a slender turned brass spike on top and a small dark brass spike below. Between them a thin second glass tube with two small plain brass sleeves whose right edge is a bright yellow brass strip, and a thin steel rod up to the upper plate and down to the lower plate. Both glass tubes glow with one soft white vertical light band. The lower plate and the lower spike lie in shade, much darker than the upper ones.
2. Middle: the partner bracket, standing the other way round: the steel rail and the plates (square at the left, round at the right) are at its left, the wide glass tube with knurled brass sleeves at its right, the thin tube with two very bright yellow brass sleeves between them. There is no steel rod here. Its light does not come from the other side: it is not a mirror picture of the first.
3. Upper right: a round dark steel dial: an open outer steel ring, held by paired small rounded steel clamps at the top, at the bottom and at the left only (none at the right); inside, a dark black gap at the upper right and the lower left, a dark radially ribbed steel disc, and in the middle a black round recess with a low steel screw head with a cross slot.
4. Lower right: a round lamp housing: a thin dark steel ring with a pair of small steel clamps at the top, one small clamp at the lower left and one hinge clamp at the right; inside it a polished steel dome made of wedge segments with thin dark joints, almost white and shining at its upper left, black at its lower right with one soft bluish reflection at the right; in the middle a round flat black hole, empty.

Light: one light from the upper left for all four. Every steel and brass cylinder has its brightest glint left of its middle and dark brown or black shade at its right. Colours as in the attachment: rich yellow gold brass with near-white hot glints, neutral grey steel, strong contrast; not dull, not beige, not matte.

Add only what the pixels cannot show: clean crisp edges, perfectly round rings, straight sides, fine knurling, machining marks, fine scratches, small dark spots, real metal and glass. The steps of the pixels are not a shape. Painted realistic game art, sharp, no blur, no pixel blocks, no black outline round the fittings, no added ornament, no text, no shadow and no glow on the magenta. The background stays one flat magenta #FF00FF with a hard clean edge at the metal.
"""


def write_batch(local_root: Path) -> Path:
    folder = local_root / "inbox" / BATCH
    if folder.exists():
        raise bs.StripError(f"{folder} exists")
    (folder / "prompts").mkdir(parents=True)
    (folder / "refs").mkdir()
    units = sheet(bs.original(local_root)).round().astype(np.uint8)
    size = (SHEET[0] * ZOOM, SHEET[1] * ZOOM)
    Image.fromarray(units).resize(size, Image.NEAREST).save(folder / "refs/original-pixels.png")
    Image.fromarray(units).resize(size, Image.BICUBIC).save(folder / "refs/original-smooth.png")
    (folder / "prompts/details.txt").write_text(PROMPT, encoding="ascii")

    def digest(name):
        return hashlib.sha256((folder / name).read_bytes()).hexdigest()

    batch = {"batch": BATCH, "items": [{"id": "details", "title": "Brackets, dial and lamp housing of the bottom strip", "prompt_file": "prompts/details.txt", "prompt_sha256": digest("prompts/details.txt"), "size": list(size),
             "references": [{"slot": slot, "file": f"refs/{slot}.png", "sha256": digest(f"refs/{slot}.png")} for slot in ("original-pixels", "original-smooth")], "outbox_file": f"outbox/{BATCH}/details.png"}]}
    (folder / "batch.json").write_text(json.dumps(batch, indent=1), encoding="utf-8")
    return folder


# ---- the four round buttons (arts 470 to 473), by rule from the original's own frames

FACE = 138                                            # master px of the 39-unit frame, as the runtime's table has it
S = FACE / 39
DOME = (19.83, 19.78, 19.36)                          # the frame's circle: middle and the radius of the face, units; the middle goes to the middle of the part
FINE = 6
MESH = 2.0                                            # how hard the sign's cells are
EDGE = 0.85                                           # units: the light and the dark edge of a sunk sign stand this far out, down right and up left
EDGE_LIGHT, EDGE_DARK = (92, 92, 76, 0.80), (13, 12, 3, 0.75)
FRAMES = {"": 0, "_pressed": 1, "_hover": 2}


def spline(points, rounds: int = 3):
    """A closed outline with its corners rounded (Chaikin)."""
    p = np.array(points, float)
    for _ in range(rounds):
        q = np.roll(p, -1, 0)
        p = np.stack((0.75 * p + 0.25 * q, 0.25 * p + 0.75 * q), 1).reshape(-1, 2)
    return [tuple(v) for v in p]


def gear():
    out = []
    for tooth in range(9):
        middle = -90 + 40 * tooth
        for r, a in ((10.1, -20), (10.4, -13), (12.0, -9.0), (13.8, -5.2), (14.1, 0), (13.8, 5.2), (12.0, 9.0), (10.4, 13)):
            angle = np.radians(middle + a)
            out.append((19.55 + r * np.cos(angle), 20.0 + r * np.sin(angle)))
    return spline(out, 2)


def sigil():
    arc = [(20.3 + 13.1 * np.cos(a), 19.9 + 13.1 * np.sin(a)) for a in np.radians(np.arange(-58, 40, 6))]
    half = [(16.1, 19.9), (18.1, 17.0), (18.9, 14.6), (18.7, 12.7), (17.3, 12.1), (16.0, 12.1), (14.6, 11.3), (14.4, 9.4), (15.1, 7.5), (16.8, 6.5), (19.7, 6.0), (23.6, 6.9), *arc,
            (29.5, 29.1), (29.7, 26.9), (30.6, 23.8), (30.9, 20.6), (30.4, 17.3), (28.7, 14.4), (26.0, 12.3), (24.0, 11.9), (22.7, 12.7), (22.1, 14.6), (22.6, 16.9)]
    return spline(half + [(40.6 - x, 39.8 - y) for x, y in half], 2)


def circle(x, y, r, n=72):
    return [(x + r * np.cos(a), y + r * np.sin(a)) for a in np.linspace(0, 2 * np.pi, n, endpoint=False)]


def key():
    head = [(11.05 + 6.7 * np.cos(a), 19.7 + 6.5 * np.sin(a)) for a in np.radians(np.arange(40, 337, 6))]
    return head + [(18.0, 17.0), (36.0, 17.0), (36.3, 18.4), (35.6, 20.6), (34.9, 22.4), (34.2, 25.0), (32.0, 25.0), (31.9, 21.9), (29.3, 21.9), (29.0, 25.0), (26.1, 25.0), (25.5, 22.4), (24.6, 22.0), (19.6, 22.0), (18.2, 22.6), (17.0, 23.5)]


# sign -> (its outlines, the holes in it), units of the frame
SIGNS = {
    "combat_button": (470, [[(11, 9), (29.8, 9), (29.8, 9.2), (11.3, 24.0), (11, 24.0)],
                            [(30, 14.3), (30, 26.3), (29.4, 28.4), (28.1, 30.4), (26.2, 32.2), (23.8, 33.5), (21.2, 34.0), (18.8, 33.0), (16.4, 31.0), (14.4, 28.9), (13.2, 27.2)]], []),
    "schematics_button": (471, [gear()], [circle(19.55, 20.0, 4.6)]),
    "skills_button": (472, [key()], [circle(8.8, 20.3, 1.55)]),
    "spells_button": (473, [sigil()], []),
}

SIGN_SHIFT = {"combat_button": 0.25, "schematics_button": 0.35}      # units to the right: the game lays the middle of the art, not of the dome, on the ring; these two signs stood 0.4 and 0.5 left of the original's


def button_frame(local_root: Path, number: int, state: int) -> np.ndarray:
    return np.asarray(Image.open(next((local_root / "census" / "frames").glob(f"{number}-*/f{state}.png"))).convert("RGBA"), float)


def cover(outlines, holes, size: int = FACE, scale: float = S, shift=(0.0, 0.0), corner=(DOME[0] - 19.5, DOME[1] - 19.5)) -> np.ndarray:
    big = Image.new("L", (size * FINE, size * FINE))
    draw = ImageDraw.Draw(big)
    for ink, group in ((255, outlines), (0, holes)):
        for points in group:
            draw.polygon([((x - corner[0] + shift[0]) * scale * FINE, (y - corner[1] + shift[1]) * scale * FINE) for x, y in points], fill=ink)
    return np.asarray(big, float).reshape(size, FINE, size, FINE).mean((1, 3)) / 255


def units_of_face() -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.mgrid[:FACE, :FACE] + 0.5
    return xs / S + DOME[0] - 19.5, ys / S + DOME[1] - 19.5


def dome(local_root: Path, state: int) -> np.ndarray:
    """The dome as the four buttons' frames of a state show it beside their signs, read along its circles (float RGB, no edge)."""
    gy, gx = np.mgrid[:39, :39] + 0.5
    samples = []
    for number, outlines, holes in SIGNS.values():
        frame = button_frame(local_root, number, state)
        sign = cover(outlines, holes, 39, 1.0, corner=(0, 0))
        free = (ndi.maximum_filter(sign, 3) < 0.05) & (frame[..., 3] > 0)
        samples.append(np.column_stack((gx[free], gy[free], frame[free][:, :3])))
    samples = np.vstack(samples)
    sx, sy = samples[:, 0] - DOME[0], samples[:, 1] - DOME[1]
    sr, sa = np.hypot(sx, sy), np.arctan2(sy, sx)

    def read(x, y, values):
        out = np.empty((x.size, 3))
        r, a = np.hypot(x, y), np.arctan2(y, x)
        for i in range(0, x.size, 1500):
            j = slice(i, i + 1500)
            far = (sx - x[j, None]) ** 2 + (sy - y[j, None]) ** 2
            turn = (sa - a[j, None] + np.pi) % (2 * np.pi) - np.pi
            along, across = turn * np.minimum(sr, r[j, None]), sr - r[j, None]
            w = np.exp(-0.5 * (across / 0.36) ** 2 - 0.5 * (along / 1.7) ** 2) + 2e-3 * np.exp(-0.5 * far / 1.5 ** 2) + 1e-7 * np.exp(-0.5 * far / 5.0 ** 2) + 1e-30
            out[j] = (w @ values) / w.sum(1, keepdims=True)
        return out

    ux, uy = units_of_face()
    x, y = (ux - DOME[0]).ravel(), (uy - DOME[1]).ravel()
    colour = samples[:, 2:]
    out, left = read(x, y, colour), colour - read(sx, sy, colour)
    for _ in range(3):                                # what the reading softened, the thin gloss first of all, is given back
        out, left = out + read(x, y, left), left - read(sx, sy, left)
    return np.clip(out.reshape(FACE, FACE, 3), 2, 255)


def over(under: np.ndarray, layer: np.ndarray) -> np.ndarray:
    a, b = under[..., 3:], layer[..., 3:]
    alpha = b + a * (1 - b)
    return np.dstack([(layer[..., :3] * b + under[..., :3] * a * (1 - b)) / np.maximum(alpha, 1e-6), alpha])


def flat(colour, alpha: np.ndarray) -> np.ndarray:
    return np.dstack([np.broadcast_to(np.array(colour, float), (*alpha.shape, 3)), alpha])


def sign_layer(local_root: Path, name: str, state: int) -> np.ndarray:
    """A sign sunk into the dome: clean outline, the original's two colours in its own cells, a dark edge toward the light and a light one away from it (RGBA, alpha 0..1)."""
    number, outlines, holes = SIGNS[name]
    frame = button_frame(local_root, number, state)
    move = SIGN_SHIFT.get(name, 0.0)
    face, whole = cover(outlines, holes, shift=(move, 0)), cover(outlines, holes, 39, 1.0, corner=(0, 0))
    ys, xs = np.mgrid[:39, :39]
    inside = (whole > 0.6) & (np.ptp(frame[..., :3], axis=2) > (34 if name == "skills_button" else 40))        # the sign's own pixels, none of its grey edge
    ux, uy = units_of_face()
    planes = []
    for odd in (0, 1):
        known = inside & ((xs + ys) % 2 == odd)
        weight = ndi.gaussian_filter(known.astype(float), 0.8) + 1e-3 * ndi.gaussian_filter(known.astype(float), 3) + 1e-9
        plane = [(ndi.gaussian_filter(frame[..., c] * known, 0.8) + 1e-3 * ndi.gaussian_filter(frame[..., c] * known, 3)) / weight for c in range(3)]
        planes.append(np.dstack([ndi.map_coordinates(p, (uy - 0.5, ux - 0.5 - move), order=1, mode="nearest") for p in plane]))
    mesh = np.clip(0.5 + MESH * 0.5 * np.cos(np.pi * (ux - 0.5 - move)) * np.cos(np.pi * (uy - 0.5)), 0, 1)[..., None]
    colour = planes[0] * mesh + planes[1] * (1 - mesh)
    light, dark = cover(outlines, holes, shift=(EDGE + move, EDGE)), cover(outlines, holes, shift=(move - EDGE, -EDGE))
    if name == "combat_button":
        light = light * (ux < 30.1 + move)                   # the shield's straight right side has no light edge
    out = flat(EDGE_DARK[:3], ndi.gaussian_filter(dark, 0.9) * EDGE_DARK[3])
    out = over(out, flat(EDGE_LIGHT[:3], ndi.gaussian_filter(light, 0.6) * EDGE_LIGHT[3]))
    return over(out, np.dstack([colour, face]))


def buttons(local_root: Path) -> dict[str, np.ndarray]:
    ux, uy = units_of_face()
    round_ = np.clip((DOME[2] - np.hypot(ux - DOME[0], uy - DOME[1])) * S + 0.5, 0, 1)
    idle, pressed = dome(local_root, 0), dome(local_root, 1)
    grain = ndi.gaussian_filter(np.random.default_rng(5889).normal(size=(FACE, FACE)), 0.7)
    plate = np.dstack([idle * (1 + 0.012 * grain / grain.std())[..., None], round_ * 255])
    dim = np.clip(1 - (pressed @ bs.LUMA + 1) / (idle @ bs.LUMA + 1), 0, 1) * round_
    parts = {}
    for name in SIGNS:
        parts[f"plate.{name}"] = plate
        for ending, state in FRAMES.items():
            layer = sign_layer(local_root, name, state)
            if ending == "_pressed":
                layer = over(flat((0, 0, 0), dim), layer)
            layer[..., 3] *= round_
            parts[f"glyph.{name}" if not ending else f"plate.{name}{ending}"] = layer * (1, 1, 1, 255)
    return parts


# ---- the strip of lamps under the slots and the wires, by rule on the original's places

KX = KY = 3.6                                         # master px a unit: so the game lays the layers; only the board (570 px) is stretched to its 159 units
HEADS = ((217, 221.7), (236.8, 241), (256, 260.4), (275.2, 279.7), (295, 299), (315, 319), (334.3, 338.8), (354, 358), (373.3, 377.8), (393, 397), (407, 411), (428, 432), (446, 450), (466, 470), (484.5, 489), (505, 509), (523.4, 528), (544, 548), (562.4, 567), (583, 587))
PINS = (244, 248, 252, 282, 286.4, 291, 322, 326, 330, 360, 364, 369, 434, 438, 443, 473, 477, 481, 511, 515, 520, 550, 554, 558.5)
SCREWS = ((211, 215), (588, 592))
ROW = dict(head=(40.1, 44.2), tube=(41.05, 45.0), pin=(41.1, 46.7), screw=(44.1, 48.1))
RODS = (7.75, 11.9, 19.55, 31.6)                       # the middles of the four rods between the fifth and the sixth slot
WIRE = ((386, 23.3), (390, 23.2), (392.5, 23.9), (395.5, 24.5), (398, 23.6), (399.6, 21.9), (401.5, 21.3), (403.2, 20.4), (404.6, 18.7), (406.5, 16.6), (408.3, 15.3), (409.7, 14.4), (410.8, 14.3), (412.2, 15.5), (413.7, 16.9), (415, 17.6), (417, 17.8))


TUBE_GAP = 1.2                                        # units of dark between the left cap and its tube, as in the original
TUBE_EDGE = (66, 19, 19)                              # the dark red above and below a tube's stripe


class Plane:
    """A clear canvas with its corner on the strip (master px), painted in units of the strip."""

    def __init__(self, corner, size):
        self.out = np.zeros((size[1], size[0], 4))
        self.x = (np.arange(size[0]) + 0.5 + corner[0]) / KX
        self.y = (np.arange(size[1]) + 0.5 + corner[1]) / KY

    def aim(self, art, soft, seen=None):
        """The original's colours at the canvas' pixels, read softly from the pixels `seen`."""
        seen = np.ones(art.shape[:2]) if seen is None else seen.astype(float)
        weight = ndi.gaussian_filter(seen, soft) + 1e-9
        at = np.meshgrid(self.y - 0.5, self.x - 0.5, indexing="ij")
        return np.dstack([ndi.map_coordinates(ndi.gaussian_filter(art[..., c] * seen, soft) / weight, at, order=1, mode="nearest") for c in range(3)])

    def box(self, x0, x1, y0, y1, r):
        """Distance inside a box with round corners, master px."""
        dx = np.abs(self.x - (x0 + x1) / 2)[None] - (x1 - x0) / 2 + r
        dy = np.abs(self.y - (y0 + y1) / 2)[:, None] - (y1 - y0) / 2 + r
        return (r - np.hypot(np.maximum(dx, 0), np.maximum(dy, 0)) - np.minimum(np.maximum(dx, dy), 0)) * KX

    def put(self, colour, alpha, shade=0.0, drop=(0.7, 0.8), soft=0.45):
        if shade:
            cast = ndi.shift(ndi.gaussian_filter(alpha, soft * KX), (drop[1] * KY, drop[0] * KX), order=1)
            self.out = over(self.out, flat((0, 0, 0), np.clip(cast * shade, 0, 1)))
        self.out = over(self.out, np.dstack([np.clip(colour, 0, 255), alpha]))


def steel(plane: Plane, aim: np.ndarray, inside: np.ndarray, grain: np.ndarray, wide: float = 2.2) -> np.ndarray:
    """A small steel piece: the original's tone, a lit bevel at the upper left, a dark one at the lower right."""
    gy, gx = np.gradient(ndi.gaussian_filter(inside, 0.8))
    edge = np.clip(1 - inside / wide, 0, 1)
    lit = (gx + gy) / np.maximum(np.hypot(gx, gy), 0.3) / 1.414
    return aim * (1 + 0.55 * edge * lit + 0.05 * grain)[..., None]


def lamps(plane: Plane, art: np.ndarray, grain: np.ndarray) -> None:
    """The ten tubes between their steel caps, the pins and the two screws."""
    y0, y1 = ROW["tube"]
    for (a, left), (right, b) in zip(HEADS[::2], HEADS[1::2]):
        left += TUBE_GAP
        inside = plane.box(left - 0.2, right + 0.5, y0, y1, 0.4)
        rows = np.arange(41, 44)
        line = ndi.gaussian_filter1d(art[rows, int(left) + 2:int(right) - 1].mean(0), 2.5, axis=0, mode="nearest")
        across = np.interp(plane.x, np.linspace(left + 1, right - 1, len(line)), np.arange(len(line)))
        mean = np.dstack([np.interp(across, np.arange(len(line)), line[:, c]) for c in range(3)])
        v = (plane.y - (y0 + y1) / 2) / ((y1 - y0) / 2)
        core = np.interp(np.abs(v + 0.02), (0, 0.42, 0.62, 1), (1, 1, 0, 0))[:, None, None]       # a pale stripe between two dark red edges
        glint = (0.30 * np.exp(-((v + 0.22) / 0.16) ** 2))[:, None, None]
        round_ = np.interp(v, (-1, -0.75, 0.5, 1), (0.75, 1.1, 1.0, 0.75))[:, None, None]
        ends = np.clip(np.minimum(plane.x - left, right - plane.x) / 1.2, 0, 1)[None, :, None] * 0.35 + 0.65
        tube = ((mean * core * (1 + glint) + np.array(TUBE_EDGE) * (1 - core)) * round_ * (1 + 0.04 * grain)[..., None]) * ends
        plane.put(tube, np.clip(inside + 0.5, 0, 1), 0.7)
    pieces = [(x0, x1, *ROW["head"], 0.95) for x0, x1 in HEADS] + [(x0, x1, *ROW["screw"], 1.7) for x0, x1 in SCREWS]
    for x0, x1, t, b, r in pieces:
        seen = np.zeros(art.shape[:2])
        seen[round(t):round(b), round(x0 + 0.2):round(x1 - 0.1)] = 1
        inside = plane.box(x0, x1, t, b, r)
        dx, dy = (plane.x - (x0 + x1) / 2)[None] / (x1 - x0) * 2, (plane.y - (t + b) / 2)[:, None] / (b - t) * 2
        bulge = 1.02 - 0.33 * (dx + dy) + 0.32 * np.exp(-((dx + 0.42) ** 2 + (dy + 0.42) ** 2) / 0.10) - 0.12       # a polished head: light falls off to the lower right, one small glint
        tone = plane.aim(art, 1.4, seen) * np.clip(bulge, 0.35, 2)[..., None]
        plane.put(steel(plane, tone, inside, 0.3 * grain, 1.8), np.clip(inside + 0.5, 0, 1), 0.85)
    for x in PINS:
        seen = np.zeros(art.shape[:2])
        seen[41:47, int(x)] = 1
        inside = plane.box(int(x) - 0.05, int(x) + 1.05, *ROW["pin"], 0.5)
        plane.put(steel(plane, plane.aim(art, 0.5, seen), inside, grain, 1.6), np.clip(inside + 0.5, 0, 1) * np.clip((47.2 - plane.y) / 1.6, 0, 1)[:, None], 0.75, (0.7, 0.35), 0.3)


def wires(art: np.ndarray, fibre: np.ndarray) -> np.ndarray:
    """`hardware.hud_wires`: the four rods and the thin red and green wire on the bar's own wood."""
    plane = Plane((1392, 0), (114, 144))
    grain = ndi.gaussian_filter(np.random.default_rng(58891).normal(size=(144, 114)), (0.5, 3))
    grain /= grain.std()
    seen = np.zeros(art.shape[:2])                    # the bar's dark wood behind them: the original's rows without rods and wire
    seen[3:39, 388:416] = 1
    for y in RODS:
        seen[int(y - 0.6):int(y + 0.6) + 1] = 0
    seen[np.ptp(art, axis=2) > 24] = 0
    rows = np.array([ndi.gaussian_filter1d(art[..., c] * seen, 6, axis=1) for c in range(3)]).transpose(1, 2, 0) / (ndi.gaussian_filter1d(seen, 6, axis=1) + 1e-9)[..., None]
    known = np.nonzero(seen[:, 388:416].any(1))[0]
    at = np.interp(plane.x - 0.5, np.arange(388, 416), np.arange(388, 416))
    lines = np.array([[np.interp(at, np.arange(388, 416), rows[r, 388:416, c]) for c in range(3)] for r in known]).transpose(0, 2, 1)
    wood = np.array([[np.interp(plane.y - 0.5, known, lines[:, i, c]) for c in range(3)] for i in range(114)]).transpose(2, 0, 1)
    fade = np.clip((plane.y - 3) / 1.5, 0, 1) * np.clip((39 - plane.y) / 2.5, 0, 1)
    plane.put(wood * (1 + 0.16 * fibre[:144, 1392:1506])[..., None], np.repeat(fade[:, None], 114, 1))
    way = np.array(spline(WIRE, 0), float)
    dense = np.column_stack([np.interp(np.linspace(0, 1, 900), np.linspace(0, 1, len(way)), way[:, i]) for i in range(2)])
    dense = ndi.gaussian_filter1d(dense, 14, axis=0, mode="nearest")
    gx, gy = np.meshgrid(plane.x, plane.y)
    gap = np.stack([np.hypot(gx - x, gy - y) for x, y in dense])
    near, far = gap.argmin(0), gap.min(0)
    side = (gy - dense[near, 1]) * 0.8 + (gx - dense[near, 0]) * 0.3
    along = np.array([art[int(np.clip(y, 0, 39)), int(np.clip(x, 388, 415))] for x, y in dense])
    brightest = np.array([max((art[int(y) + d, int(np.clip(x, 388, 415))] for d in (-1, 0, 1)), key=lambda p: p.max() - p.min()) for x, y in dense])
    colour = ndi.gaussian_filter1d((along + 2 * brightest) / 3, 16, axis=0, mode="nearest")
    red = np.clip((409.8 - dense[:, 0]) / 1.5, 0, 1)[:, None]
    tint = red * (1.55, 0.62, 0.55) + (1 - red) * (0.95, 1.45, 0.6)
    plane.put((colour * tint * 0.80)[near] * np.clip(1.05 - 0.9 * side / 0.6, 0.35, 1.9)[..., None], np.clip((0.52 - far) * KX + 0.5, 0, 1), 0.8, (0.4, 0.9), 0.35)
    for y in RODS:
        row = int(y)
        line = ndi.gaussian_filter1d(art[row, 386:418].astype(float), 1.1, axis=0, mode="nearest")
        tone = np.dstack([np.interp(plane.x - 0.5, np.arange(388, 416), line[2:30, c]) for c in range(3)])
        v = (plane.y - y) / 0.72
        body = np.interp(v, (-1, -0.45, 0.1, 0.6, 1), (0.75, 1.55, 1.0, 0.5, 0.25))[:, None, None]
        plane.put(np.repeat(tone, 144, 0) * body * (1 + 0.06 * grain)[..., None], np.repeat(np.clip((0.72 - np.abs(plane.y - y)) * KY + 0.5, 0, 1)[:, None], 114, 1), 0.8, (0.2, 0.9), 0.35)
    ends = np.clip((plane.x - 387.6) * KX, 0, 1) * np.clip((416.4 - plane.x) * KX, 0, 1)
    plane.out[..., 3] *= ends[None]
    return plane.out * (1, 1, 1, 255)


# ---- the brackets, the dial and the lamp's housing: one Codex picture for outline and detail, the original for place, light and colour

PICTURE = f"outbox/{BATCH}/details.png"
PICTURE_SHA = "bff36c1d0457c2de9e2da10af78180f2e04d60a4769bbf8a2c808dca0a81d951"
RELIGHT = ((2.4, 2), (1.2, 2), (0.75, 1))                        # softness in units and passes: the tone is taken broadly, no pixel of the original shows
GAIN = (0.30, 3.2)
LAMP_SHIFT = (1.51, 0.83)                             # units: where the game still puts the lens against the original's place (SteamwovenKitTable.LampSocketX/Y, #5941); the housing goes with it until the code has the original's place
LAMP_SOCKET = (64.23, 72.58)                          # master px in the housing's canvas: the same constants
CANVAS = {"left": ((588, 204), (108, 330)), "right": ((2190, 204), (108, 330)), "dial": ((576, 0), (1566, 180)), "lamp": ((2184, 6), (138, 144))}
SHADE = {"left": (0.75, (1.3, 1.3), 0.7), "right": (0.75, (1.3, 1.3), 0.7), "dial": (0.92, (0.9, 1.3), 0.7), "lamp": (0.80, (0.9, 1.1), 0.7)}


DIAL_AT, DIAL_RIBS = (1093.5, 285.5), (76, 160)       # px in the picture: the dial's middle and the reach of its ribs
DIAL_GAPS = ((-124, -72, 96), (-78, -18, 80), (108, 166, -102))        # degrees: from, to, and how far off lie the clean ribs that go there
DIAL_CLAMP = ((1097, 1148), 421, 415, 455)            # px: its columns, its top as drawn and as wanted, the row from which it stays
CRISP = 0.45                                          # how much of the finest detail the small size takes back


def whole_dial(picture: np.ndarray) -> np.ndarray:
    """The picture with ribs in the two black gaps of the dial: what is black there in the original is the ring's shadow on them, and the relighting lays it."""
    out = picture.copy()
    (cx, cy), reach = DIAL_AT, DIAL_RIBS[1] + 6
    y0, x0 = int(cy - reach), int(cx - reach)
    ys, xs = np.mgrid[y0:int(cy + reach), x0:int(cx + reach)]
    r, turn = np.hypot(xs - cx, ys - cy), np.degrees(np.arctan2(ys - cy, xs - cx))
    ring = np.clip((r - DIAL_RIBS[0]) / 4, 0, 1) * np.clip((DIAL_RIBS[1] - r) / 3, 0, 1)
    for first, last, off in DIAL_GAPS:
        way = np.radians(turn + off)
        ribs = np.dstack([ndi.map_coordinates(picture[..., c], (cy + r * np.sin(way), cx + r * np.cos(way)), order=1) for c in range(3)])
        share = (ring * np.clip((turn - first) / 5, 0, 1) * np.clip((last - turn) / 5, 0, 1))[..., None]
        clamp = np.zeros(r.shape, bool)                # the clamps stand over the ribs
        for ax, ay, bx, by in ((1012, 55, 1077, 142), (1085, 55, 1152, 142), (1018, 408, 1080, 492), (1090, 408, 1152, 492), (855, 212, 948, 352)):
            clamp |= (xs > ax) & (xs < bx) & (ys > ay) & (ys < by)
        share = share * ~clamp[..., None]
        part = out[y0:y0 + r.shape[0], x0:x0 + r.shape[1]]
        part[:] = part * (1 - share) + ribs * share
    low, high, foot = DIAL_CLAMP[1:]                  # the lower right clamp was drawn a little short: its top goes level with its neighbour's
    rows = foot - (foot - np.arange(high, foot)) * (foot - low) / (foot - high)
    columns = slice(*DIAL_CLAMP[0])
    out[high:foot, columns] = np.dstack([ndi.map_coordinates(picture[:, columns, c], np.meshgrid(rows, np.arange(columns.stop - columns.start), indexing="ij"), order=1) for c in range(3)])
    return out


def bounds(alpha: np.ndarray) -> tuple[float, float, float, float]:
    """The box of a cover, to a part of a pixel."""
    def ends(line):
        on = np.nonzero(line > 0.5)[0]
        return float(on[0]), float(on[-1] + 1)
    (x0, x1), (y0, y1) = ends(ndi.gaussian_filter1d(alpha, 0.6, axis=0).max(0)), ends(ndi.gaussian_filter1d(alpha, 0.6, axis=1).max(1))
    return x0, y0, x1, y1


def housing(picture: np.ndarray, art: np.ndarray, name: str, plane: Plane, shift=(0.0, 0.0)) -> dict:
    (left, top), (sx, sy), (w, h) = CELLS[name]
    k = (picture.shape[1] / SHEET[0], picture.shape[0] / SHEET[1])
    cell = picture[round(sy * k[1]):round((sy + h) * k[1]), round(sx * k[0]):round((sx + w) * k[0])]
    colour, alpha = ck.keyed(cell)
    drawn, shape = bounds(alpha), bounds(mask(name, 8))
    drawn, shape = [drawn[0] / k[0], drawn[1] / k[1], drawn[2] / k[0], drawn[3] / k[1]], [v / 8 for v in shape]
    gx, gy = (drawn[2] - drawn[0]) / (shape[2] - shape[0]), (drawn[3] - drawn[1]) / (shape[3] - shape[1])      # the drawn part is laid on the original's box
    ux, uy = plane.x - left - shift[0], plane.y - top - shift[1]
    at = np.meshgrid(((uy - shape[1]) * gy + drawn[1]) * k[1] - 0.5, ((ux - shape[0]) * gx + drawn[0]) * k[0] - 0.5, indexing="ij")
    blur = 0.42 * k[0] / KX - 0.35                    # the sheet has 12 px a unit, the part 3.6
    colour = np.dstack([ndi.map_coordinates(ndi.gaussian_filter(colour[..., c], blur), at, order=1, mode="nearest") for c in range(3)])
    alpha = ndi.map_coordinates(ndi.gaussian_filter(alpha, blur), at, order=1, mode="constant")
    ys, xs = np.clip((uy + top).astype(int), 0, bs.UNITS[1] - 1), np.clip((ux + left).astype(int), 0, bs.UNITS[0] - 1)
    aim = art[np.ix_(ys, xs)]
    seen = mask(name)
    inside = (uy >= 0) & (uy < h), (ux >= 0) & (ux < w)
    seen = np.where(np.outer(*inside), seen[np.ix_(np.clip(uy.astype(int), 0, h - 1), np.clip(ux.astype(int), 0, w - 1))], 0)
    if name == "lamp":
        far = np.hypot(ux[None] + left - LENS[0], uy[:, None] + top - LENS[1])
        seen = seen * (far > LENS[2] + 0.3)
    out = np.clip(colour, 0, 255)
    both = np.minimum(alpha, seen)
    for soft, passes in RELIGHT:
        weight = ndi.gaussian_filter(both, soft * KX)
        want = np.dstack([ndi.gaussian_filter(aim[..., c] * both, soft * KX) for c in range(3)])
        for _ in range(passes):
            have = np.dstack([ndi.gaussian_filter(out[..., c] * both, soft * KX) for c in range(3)])
            gain = np.where((weight > 0.02)[..., None], (want + 2 * weight[..., None]) / (have + 2 * weight[..., None] + 1e-9), 1)
            out = np.clip(out * np.clip(gain, *GAIN), 0, 255)
    near = np.dstack([ndi.gaussian_filter(aim[..., c] * both, KX) for c in range(3)]) + 2
    for c in (1, 2):                                  # no colour the original has not there: a gain may not turn a dark groove or a rim blue
        out[..., c] = np.where(both > 0.3, np.minimum(out[..., c], (out[..., 0] + 2) * near[..., c] / near[..., 0] * 1.10 + 2), out[..., c])
    out = np.clip(out + CRISP * (out - np.dstack([ndi.gaussian_filter(out[..., c], 0.9) for c in range(3)])) * (ndi.minimum_filter(alpha, 3) > 0.98)[..., None], 0, 255)
    yellow = np.clip((out[..., 0] - out[..., 2] - 18) / 30, 0, 1) * alpha
    out = brass.worn(out, ndi.gaussian_filter(yellow, 0.7), at=(round(plane.x[0] * KX), round(plane.y[0] * KY)), strength=0.7, edge=0.5)
    shade, drop, soft = SHADE[name]
    plane.put(out, alpha, shade, drop, soft)
    return {"drawn": [round(v, 2) for v in drawn], "original": [round(v, 2) for v in shape], "scale": [round(gx, 3), round(gy, 3)]}


def lens(local_root: Path, number: int) -> np.ndarray:
    """The round red glass of the lamp (art 182 unlit, 183 lit): the original's two reds in its fine cells, a round edge and the soft bent light of glass at the upper left."""
    size, middle, radius = 48, (6.5, 6.6), 6.45
    frame = button_frame(local_root, number, 0)
    ys, xs = np.mgrid[:frame.shape[0], :frame.shape[1]]
    far = np.hypot(xs + 0.5 - middle[0], ys + 0.5 - middle[1])
    known = (far < 6.2) & (frame[..., 0] - frame[..., 1] > 12)
    py, px = (np.mgrid[:size, :size] + 0.5 - size / 2) / 3.6
    r = np.hypot(px, py)
    rings = np.arange(0, 7, 0.5)
    planes = []
    for odd in (0, 1):
        here = known & ((xs + ys) % 2 == odd)
        line = np.array([np.average(frame[here][:, :3], axis=0, weights=np.exp(-0.5 * ((far[here] - v) / 0.6) ** 2) + 1e-9) for v in rings])
        planes.append(np.dstack([np.interp(r, rings, line[:, c]) for c in range(3)]))
    cells = np.clip(0.5 + 0.7 * np.cos(np.pi * (px + middle[0] - 0.5)) * np.cos(np.pi * (py + middle[1] - 0.5)), 0, 1)[..., None]
    colour = planes[0] * cells + planes[1] * (1 - cells)
    turn = np.degrees(np.arctan2(py, px))
    bend = np.exp(-0.5 * ((r - 4.7) / 0.55) ** 2) * np.exp(-0.5 * (((turn + 135 + 180) % 360 - 180) / 26) ** 2)
    low = np.exp(-0.5 * ((r - 5.3) / 0.6) ** 2) * np.exp(-0.5 * (((turn - 45 + 180) % 360 - 180) / 34) ** 2)
    lit = 1.0 if number == 183 else 0.85
    colour = colour * (1 - 0.55 * np.clip((r - 5.2) / 1.3, 0, 1) ** 1.5)[..., None] + lit * (bend[..., None] * (120, 88, 84) + low[..., None] * (60, 14, 14))
    return np.dstack([np.clip(colour, 0, 255), np.clip((radius - r) * 3.6 + 0.5, 0, 1) * 255])


def build(local_root: Path, out: Path) -> dict:
    source = local_root / PICTURE
    if not source.is_file() or hashlib.sha256(source.read_bytes()).hexdigest() != PICTURE_SHA:
        raise bs.StripError(f"{source} is not the picture this rule was measured on")
    picture = whole_dial(np.asarray(Image.open(source).convert("RGB")).astype(float))
    art = bs.original(local_root)[..., :3]
    parts, places = buttons(local_root), {}
    for name, part in (("left", "hud_cylinder"), ("right", "hud_cylinder_r"), ("dial", "hud_dial"), ("lamp", "hud_gem")):
        plane = Plane(*CANVAS[name])
        if name == "dial":
            grain = ndi.gaussian_filter(np.random.default_rng(58892).normal(size=plane.out.shape[:2]), 0.6)
            lamps(plane, art, grain / grain.std())
        places[part] = housing(picture, art, name, plane, LAMP_SHIFT if name == "lamp" else (0.0, 0.0))
        parts[f"hardware.{part}"] = plane.out * (1, 1, 1, 255)
    parts["hardware.hud_wires"] = wires(art, bs.even_fibre(bs.fine_wood(local_root / bs.ts.WOOD)))
    parts["hardware.hud_rail"] = np.zeros((48, 144, 4))    # every unit of the rail stands in the dial's part, at its own place
    parts["plate.hktshoff"], parts["plate.hktshon"] = lens(local_root, 182), lens(local_root, 183)
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    for name, part in sorted(parts.items()):
        part = np.rint(part).clip(0, 255).astype(np.uint8)
        part[part[..., 3] == 0] = 0
        path = out / f"{name}.png"
        Image.fromarray(part, "RGBA").save(path)
        files[name] = hashlib.sha256(path.read_bytes()).hexdigest()
    return {"tool": "strip_details.py", "places": places, "files": files}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("command", choices=("batch", "build"))
    parser.add_argument("--out", type=Path)
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.local_root is None:
        import fit
        args.local_root = fit.default_local_root()
    if args.command == "batch":
        print(write_batch(args.local_root))
        return 0
    if args.out is None:
        parser.error("build needs --out")
    record = build(args.local_root, args.out)
    (args.out / "strip_details.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    print(f"STRIP DETAILS {len(record['files'])} parts in {args.out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
