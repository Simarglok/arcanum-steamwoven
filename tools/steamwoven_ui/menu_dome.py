"""ARC-UI-4481: the two round buttons of the menu strips, NextBut 321 and BackBut 323, built from the ORIGINAL's own frames.

In the original the two arts are one dome with two signs, so here they are one computed dome as well: the same circle, rim, highlight and black gap at both buttons and in every state. The old HD pack redrew the pair at two sizes
with two different rims (its NextBut has a wide dull rim with gold dots, which filled the black gap to the ring at the left), so its frames are not used for them.

How a part is made (`parts`, all numbers in original units of the 61 x 61 art, light from the upper left as the original has it):

* the rim: the original's pixels of the dome read as a polar map (radius, angle) with a kernel that is narrow across the rim and long along it, so the steps of the original's pixels leave an even circle; the face inside it: a smooth
  field of the same pixels, the sign left out; both arts' frames feed one map. The face ends on the circle FACE by an analytic edge, then black to the cut;
* the pressed state: the original lays the ring's shadow over the upper left of the dome, up to the circle SHADE; the dome there is the pressed frames' own field on each side of that circle, and the circle's edge is analytic;
* the lit sign (hover, pressed): the step between light and dark cells is CELL_STEP times the original's (ARC-UI-5974), because the fine check loses that much on the way to the screen; a light cell keeps its hue and stops at full brightness. The bake's third (x1-3, a 1024 x 768 window) has 1.2 px for a cell, where a stronger step only shows as patches,
  so `big_button_kit.py` writes that step's own picture with the original's step;
* the sign: a straight-edged arrow (ARROWS) with the original's cells of one unit; the light and the dark cells are two separate smooth fields of the original's own light and dark cells; a dark line at the edges turned to the light and a
  light line at the ones turned away from it, where the original has them; pressed, the sign stands one unit lower.

Standard library only; used by `big_button_kit.py`, which writes the parts and their records.
"""
from __future__ import annotations

import math

try:
    from . import pngio
except ImportError:  # run as a script's sibling
    import pngio  # type: ignore

Image = pngio.Image
Colour = tuple[float, float, float]
SIZE = 61
CENTRE = (28.50, 28.05)
FACE = 26.63                    # the radius of the dome's face (the same fit as `big_button_kit.OLIVE_FACE`)
PRESS = 1.0                     # units the pressed sign stands lower
SHADE = (40.5, 40.0, 30.0)      # the edge of the ring's shadow on the pressed dome: a circle (centre x, y, radius), lit inside
SHADE_SOFT = 0.9                # units the shadow's edge takes
RIM_FROM, RIM_FULL = 20.5, 22.5     # the face's field fades into the rim's polar map between these radii
STEP_R, STEP_A = 0.1, 2.0       # the polar map's grid: units, degrees
SIGMA_R, SIGMA_A = 0.27, 6.0    # its kernel
RIM_PASSES = 5                  # corrections of the map by what its own pixels lack against the original's: one kernel alone dims the narrow highlight by a quarter
FIELD_SIGMA = 1.4               # units: the face's smooth field
CELL_SIGMA = 0.75               # units: the sign's fields; narrow, so the shadow under the arrow's upper edges stays in the first rows of cells
FIELD_TO = 21.0                 # units: pixels further out belong to the rim and do not feed the face's field
CELL_STEP = {"hover": 1.5, "pressed": 1.5}       # the lit states' step between the light and the dark cells, over the original's
DARK_FLOOR = 0.4                # the least share of its brightness a dark cell keeps: a lit sign has no black cells in the original
LIGHT_SHARE = 0.35              # the light cells' share of the added step: the bake and the screen mix the cells in linear light, which lifts the mean of a stronger check; with this share the lit sign's mean colour on the screen is the original's
SIGN_MARGIN = 2.0               # units round the sign that do not feed the dome's field

# The arrows, idle: the outline (clockwise on the screen), and per edge (from vertex i to i + 1) the line outside it: "dark" (turned to the light), "light" (turned away), and on the two edges along the light's own direction a faint "glint" or "shade" (dashes of single pixels in the original, here an even line of their mean).
ARROWS: dict[str, tuple[tuple[tuple[float, float], ...], tuple[str, ...]]] = {
    "nextbut": (((13, 22), (33, 22), (33, 13.5), (48, 28.5), (33, 43.5), (33, 35), (13, 35)), ("dark", "dark", "glint", "light", "dark", "light", "dark")),
    "backbut": (((11, 28.5), (26, 13.5), (26, 22), (46, 22), (46, 35), (26, 35), (26, 43.5)), ("dark", "light", "dark", "light", "light", "light", "shade")),
}
LINES: dict[str, Colour] = {"dark": (10.0, 10.0, 1.5), "light": (81.0, 77.0, 10.5), "glint": (50.0, 47.0, 7.0), "shade": (35.0, 33.0, 4.0)}
LINE_WIDTH = 1.0


def _pixels(frame: Image) -> list[list[Colour]]:
    return [[tuple(float(v) for v in frame.data[(y * frame.w + x) * 4:(y * frame.w + x) * 4 + 3]) for x in range(frame.w)] for y in range(frame.h)]  # type: ignore[misc]


def arrow(name: str, state: str) -> tuple[tuple[tuple[float, float], ...], tuple[str, ...]]:
    points, lines = ARROWS[name]
    down = PRESS if state == "pressed" else 0.0
    return tuple((x, y + down) for x, y in points), lines


def _segment(px: float, py: float, a: tuple[float, float], b: tuple[float, float]) -> float:
    dx, dy = b[0] - a[0], b[1] - a[1]
    t = min(1.0, max(0.0, ((px - a[0]) * dx + (py - a[1]) * dy) / (dx * dx + dy * dy)))
    return math.hypot(px - a[0] - t * dx, py - a[1] - t * dy)


def distance(px: float, py: float, points: tuple[tuple[float, float], ...]) -> float:
    """The signed distance (units) to the outline, negative inside."""
    inside = False
    best = 1e9
    for i, a in enumerate(points):
        b = points[(i + 1) % len(points)]
        best = min(best, _segment(px, py, a, b))
        if (a[1] > py) != (b[1] > py) and px < (b[0] - a[0]) * (py - a[1]) / (b[1] - a[1]) + a[0]:
            inside = not inside
    return -best if inside else best


def _smooth(t: float) -> float:
    t = min(1.0, max(0.0, t))
    return t * t * (3.0 - 2.0 * t)


def _field(samples: list[tuple[float, float, Colour]], sigma: float) -> list[list[Colour]]:
    """A smooth field on the grid of the original's pixel centres: the samples' Gaussian mean; where there are none near (under the sign) the wide means say it (each wider kernel weighs only where the narrower ones found little)."""
    merged: dict[tuple[float, float], list[float]] = {}
    for x, y, c in samples:      # both arts give the same places: one entry each
        entry = merged.setdefault((x, y), [0.0, 0.0, 0.0, 0.0])
        for k in range(3):
            entry[k] += c[k]
        entry[3] += 1.0
    weights = [sum(floor * math.exp(-d / (2 * wide * wide)) for wide, floor in ((sigma, 1.0), (3 * sigma, 0.05), (6 * sigma, 0.001))) for d in range(2 * SIZE * SIZE)]
    points = [(int(x), int(y), *entry) for (x, y), entry in merged.items()]
    out: list[list[Colour]] = []
    for y in range(SIZE):
        row: list[Colour] = []
        for x in range(SIZE):
            red = green = blue = total = 0.0
            for sx, sy, r, g, b, n in points:
                w = weights[(sx - x) * (sx - x) + (sy - y) * (sy - y)]
                red += w * r
                green += w * g
                blue += w * b
                total += w * n
            row.append((red / total, green / total, blue / total) if total else (0.0, 0.0, 0.0))
        out.append(row)
    return out


def _at(field: list[list[Colour]], u: float, v: float) -> Colour:
    x, y = min(max(u - 0.5, 0.0), SIZE - 1.001), min(max(v - 0.5, 0.0), SIZE - 1.001)
    i, j = int(x), int(y)
    fx, fy = x - i, y - j
    a, b, c, d = field[j][i], field[j][i + 1], field[j + 1][i], field[j + 1][i + 1]
    return tuple((a[k] * (1 - fx) + b[k] * fx) * (1 - fy) + (c[k] * (1 - fx) + d[k] * fx) * fy for k in range(3))  # type: ignore[return-value]


def _splat(samples: list[tuple[float, float, Colour]]) -> list[list[Colour]]:
    """The kernel mean of the samples: [radius step][angle step] -> colour."""
    nr, na = int(FACE / STEP_R) + 4, int(360 / STEP_A)
    acc = [[[0.0, 0.0, 0.0, 0.0] for _ in range(na)] for _ in range(nr)]
    reach_r, reach_a = int(4 * SIGMA_R / STEP_R), int(3 * SIGMA_A / STEP_A)
    for x, y, c in samples:
        r = math.hypot(x - CENTRE[0], y - CENTRE[1])
        if not RIM_FROM - 2 <= r <= FACE + 0.2:
            continue
        a = math.degrees(math.atan2(y - CENTRE[1], x - CENTRE[0])) % 360
        ir, ia = int(round(r / STEP_R)), int(round(a / STEP_A))
        for i in range(max(0, ir - reach_r), min(nr, ir + reach_r + 1)):
            wr = math.exp(-((i * STEP_R - r) / SIGMA_R) ** 2 / 2)
            for j in range(ia - reach_a, ia + reach_a + 1):
                w = wr * math.exp(-((j * STEP_A - a) / SIGMA_A) ** 2 / 2)
                cell = acc[i][j % na]
                for k in range(3):
                    cell[k] += w * c[k]
                cell[3] += w
    return [[(c[0] / c[3], c[1] / c[3], c[2] / c[3]) if c[3] > 1e-9 else (0.0, 0.0, 0.0) for c in row] for row in acc]


def _polar(samples: list[tuple[float, float, Colour]]) -> list[list[Colour]]:
    """The rim's polar map. RIM_PASSES times the map is read back as pixels of the original (their mean over a pixel, black outside the face) and what they lack is added through the same kernel."""
    merged: dict[tuple[float, float], list[Colour]] = {}
    for x, y, c in samples:
        if RIM_FROM - 1 <= math.hypot(x - CENTRE[0], y - CENTRE[1]) <= FACE - 0.4:       # beyond it a pixel is mostly the black gap
            merged.setdefault((x, y), []).append(c)
    pixels = [(x, y, tuple(sum(c[k] for c in cs) / len(cs) for k in range(3))) for (x, y), cs in merged.items()]
    table = _splat(pixels)  # type: ignore[arg-type]
    inside = []
    for x, y, _ in pixels:
        places = []
        for dx in (-0.375, -0.125, 0.125, 0.375):
            for dy in (-0.375, -0.125, 0.125, 0.375):
                r = math.hypot(x + dx - CENTRE[0], y + dy - CENTRE[1])
                if r <= FACE:
                    places.append((r, math.degrees(math.atan2(y + dy - CENTRE[1], x + dx - CENTRE[0]))))
        inside.append(places)
    for _ in range(RIM_PASSES):
        lacks = []
        for (x, y, c), places in zip(pixels, inside):
            read = [_polar_at(table, r, a) for r, a in places]
            lacks.append((x, y, tuple(c[k] - sum(v[k] for v in read) / 16 for k in range(3))))
        more = _splat(lacks)  # type: ignore[arg-type]
        table = [[tuple(min(255.0, max(0.0, a[k] + b[k])) for k in range(3)) for a, b in zip(row, extra)] for row, extra in zip(table, more)]  # type: ignore[misc]
    return table


def _polar_at(table: list[list[Colour]], r: float, angle: float) -> Colour:
    na = len(table[0])
    x, y = min(r / STEP_R, len(table) - 1.001), (angle % 360) / STEP_A
    i, j = int(x), int(y)
    fx, fy = x - i, y - j
    a, b, c, d = table[i][j % na], table[i + 1][j % na], table[i][(j + 1) % na], table[i + 1][(j + 1) % na]
    return tuple((a[k] * (1 - fx) + b[k] * fx) * (1 - fy) + (c[k] * (1 - fx) + d[k] * fx) * fy for k in range(3))  # type: ignore[return-value]


def _dome_samples(frames: dict[str, Image], state: str) -> list[tuple[float, float, Colour]]:
    """The pixels of the dome in the state's frame of both arts, without the sign and what is near it."""
    out = []
    for name, frame in frames.items():
        points, _ = arrow(name, state)
        px = _pixels(frame)
        for y in range(SIZE):
            for x in range(SIZE):
                if math.hypot(x + 0.5 - CENTRE[0], y + 0.5 - CENTRE[1]) <= FACE + 0.2 and distance(x + 0.5, y + 0.5, points) > SIGN_MARGIN:
                    out.append((x + 0.5, y + 0.5, px[y][x]))
    return out


class Dome:
    """The dome of one state, fed by the frames of both arts."""

    def __init__(self, frames: dict[str, Image], state: str):
        samples = _dome_samples(frames, state)
        if state == "pressed":       # the two sides of the shadow's edge are read apart, so the edge stays an edge
            groups = [[s for s in samples if side * (math.hypot(s[0] - SHADE[0], s[1] - SHADE[1]) - SHADE[2]) > 0.8] for side in (-1, 1)]
        else:
            groups = [samples]
        self.sides = [(_field([s for s in g if math.hypot(s[0] - CENTRE[0], s[1] - CENTRE[1]) <= FIELD_TO], FIELD_SIGMA), _polar(g)) for g in groups]

    def _side(self, side: int, u: float, v: float, r: float, angle: float) -> Colour:
        field, polar = self.sides[side]
        t = _smooth((r - RIM_FROM) / (RIM_FULL - RIM_FROM))
        if t <= 0:
            return _at(field, u, v)
        rim = _polar_at(polar, r, angle)
        if t >= 1:
            return rim
        face = _at(field, u, v)
        return tuple(face[k] * (1 - t) + rim[k] * t for k in range(3))  # type: ignore[return-value]

    def at(self, u: float, v: float) -> Colour:
        r = math.hypot(u - CENTRE[0], v - CENTRE[1])
        angle = math.degrees(math.atan2(v - CENTRE[1], u - CENTRE[0]))
        if len(self.sides) == 1:
            return self._side(0, u, v, r, angle)
        t = _smooth((math.hypot(u - SHADE[0], v - SHADE[1]) - SHADE[2]) / SHADE_SOFT + 0.5)
        if t <= 0:
            return self._side(0, u, v, r, angle)
        if t >= 1:
            return self._side(1, u, v, r, angle)
        a, b = self._side(0, u, v, r, angle), self._side(1, u, v, r, angle)
        return tuple(a[k] * (1 - t) + b[k] * t for k in range(3))  # type: ignore[return-value]


def deepened(light: Colour, dark: Colour, gain: float) -> tuple[Colour, Colour]:
    """The two colours with the step between them up to `gain` times as large. Each is only scaled, all channels by one factor, so its hue stays: the light one takes LIGHT_SHARE of the added step, up to full brightness, the dark one the rest, down to DARK_FLOOR of itself."""
    lead = light.index(max(light))       # the sign's own channel: the step is measured there
    high, low = light[lead], dark[lead]
    more = (gain - 1.0) * (high - low)
    if more <= 0 or low <= 0:
        return light, dark
    lift = min(LIGHT_SHARE * more, 255.0 - high)
    up = 1.0 + lift / high
    down = max(DARK_FLOOR, 1.0 - (more - lift) / low)
    return tuple(c * up for c in light), tuple(c * down for c in dark)  # type: ignore[return-value]


def _cells(frame: Image, name: str, state: str, gain: float = 1.0) -> tuple[list[list[Colour]], list[list[Colour]]]:
    """The smooth fields of the sign's light and dark cells (light: x + y odd in the idle frames; the cells move with the pressed sign)."""
    points, _ = arrow(name, state)
    px = _pixels(frame)
    down = int(PRESS) if state == "pressed" else 0
    light, dark = [], []
    for y in range(SIZE):
        for x in range(SIZE):
            if distance(x + 0.5, y + 0.5, points) < -0.4:
                (light if (x + y - down) % 2 else dark).append((x + 0.5, y + 0.5, px[y][x]))
    fields = _field(light, CELL_SIGMA), _field(dark, CELL_SIGMA)
    if gain == 1.0:
        return fields
    pairs = [[deepened(a, b, gain) for a, b in zip(*rows)] for rows in zip(*fields)]
    return [[p[0] for p in row] for row in pairs], [[p[1] for p in row] for row in pairs]


def _wave(position: float, width: float) -> float:
    """The mean over `width` of the wave that is +1 in even cells and -1 in odd ones."""
    def integral(t: float) -> float:
        t %= 2.0
        return t if t <= 1.0 else 2.0 - t
    return (integral(position + width / 2) - integral(position - width / 2)) / width


def _over(base: Colour, top: Colour, cover: float) -> Colour:
    return tuple(base[k] + (top[k] - base[k]) * cover for k in range(3))  # type: ignore[return-value]


def _outer(a: tuple[float, float], b: tuple[float, float], c: tuple[float, float]) -> bool:
    """Whether the outline turns outwards (a convex corner) at `b`."""
    return (b[0] - a[0]) * (c[1] - b[1]) - (b[1] - a[1]) * (c[0] - b[0]) > 0


def render(dome: Dome, frame: Image, name: str, state: str, master: tuple[int, int], alpha, gain: float = 1.0) -> Image:
    """One part: `alpha(i, j)` gives the round cut's coverage of a master pixel."""
    points, lines = arrow(name, state)
    light, dark = _cells(frame, name, state, gain)
    unit = SIZE / master[0]
    down = PRESS if state == "pressed" else 0.0
    edges = [(points[i], points[(i + 1) % len(points)], kind) for i, kind in enumerate(lines)]
    normals = []
    for a, b, kind in edges:     # outwards: the outline runs clockwise on the screen
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        width = LINE_WIDTH if a[0] == b[0] or a[1] == b[1] else LINE_WIDTH * math.sqrt(0.5)      # the original's slanted lines are a stair of single pixels
        joined = [edge for edge in edges if edge[2] == kind]
        before = width if any(edge[1] == a and _outer(edge[0], a, b) for edge in joined) else 0.0     # two lines of one kind meet round an outer corner
        after = width if any(edge[0] == b and _outer(a, b, edge[1]) for edge in joined) else 0.0
        normals.append((a, b, kind, (b[1] - a[1]) / length, -(b[0] - a[0]) / length, length, width, before, after))
    out = Image(master[0], master[1], bytearray(master[0] * master[1] * 4))
    for j in range(master[1]):
        for i in range(master[0]):
            u, v = (i + 0.5) * unit, (j + 0.5) * unit
            r = math.hypot(u - CENTRE[0], v - CENTRE[1])
            cover = alpha(i, j)
            face = min(1.0, max(0.0, (FACE - r) / unit + 0.5))
            colour: Colour = (0.0, 0.0, 0.0)
            if face > 0:
                colour = tuple(c * face for c in dome.at(u, v))  # type: ignore[assignment]
                sd = distance(u, v, points)
                if sd < 1.5 * LINE_WIDTH + unit:
                    for want in ("glint", "shade", "light", "dark"):       # the stronger line lies over the weaker one at a corner
                        best = 0.0
                        for a, b, kind, nx, ny, length, width, before, after in normals:
                            if kind != want:
                                continue
                            off = (u - a[0]) * nx + (v - a[1]) * ny
                            along = ((u - a[0]) * (b[0] - a[0]) + (v - a[1]) * (b[1] - a[1])) / length
                            over = max(-along - before, along - length - after)
                            best = max(best, min(1.0, max(0.0, (width - off) / unit + 0.5)) * min(1.0, max(0.0, off / unit + 0.5)) * min(1.0, max(0.0, 0.5 - over / unit)))
                        if best > 0:
                            colour = _over(colour, LINES[want], best)
                    inside = min(1.0, max(0.0, 0.5 - sd / unit))
                    if inside > 0:
                        wave = _wave(u, unit) * _wave(v - down, unit)       # +1 where x + y is even: the dark cells
                        a, b = _at(light, u, v), _at(dark, u, v)
                        colour = _over(colour, _over(a, b, (1 + wave) / 2), inside)
            o = (j * master[0] + i) * 4
            for k in range(3):
                out.data[o + k] = min(255, max(0, int(round(colour[k]))))
            out.data[o + 3] = int(round(255 * cover))
    return out


def parts(name: str, frames: dict[str, dict[str, Image]], master: tuple[int, int], alpha, steps: dict[str, float] | None = None) -> dict[str, Image]:
    """{state: the part} of `name`; `frames`: {art name: {state: the original's frame}} of BOTH arts; `steps`: the lit states' cell step (None: CELL_STEP)."""
    if set(frames) != set(ARROWS) or any(frame.w != SIZE or frame.h != SIZE for states in frames.values() for frame in states.values()):
        raise ValueError(f"the dome needs the {SIZE} x {SIZE} frames of {sorted(ARROWS)}")
    steps = CELL_STEP if steps is None else steps
    out = {}
    for state in frames[name]:
        dome = Dome({art: states[state] for art, states in frames.items()}, state)
        out[state] = render(dome, frames[name][state], name, state, master, alpha, steps.get(state, 1.0))
    return out
