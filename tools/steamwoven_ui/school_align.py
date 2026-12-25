#!/usr/bin/env python3
"""ARC-UI-4224: the brass ring and the dome painted into the round school buttons (`school_kit`), measured and brought onto the button's circle.

    python3 -B tools/steamwoven_ui/school_align.py measure [--masters DIR] [--only NAME,...] [--limit UNITS]

The pack frames of the college tabs and the skill-school buttons are cut to a true circle, but the ring painted in them waves by up to about half a unit and its inner edge has another centre than the circle.
`measure` finds the ring's inner edge (gold against the dark groove round the dome) and the dome's own edge in every direction and prints their centres against the circle, their radii and how far they leave a true circle, in original units: of the pack
frames, or of finished masters (`--masters`; with `--limit` an offset above it fails). `aligned_states` draws the frames again with both edges true circles on the button's centre:

* inside `RIGID` of the dome's radius nothing moves: the symbol and the highlight stay to the pixel where the frame has them, which is where the original has them;
* from there to the dome's edge the picture is moved along the radius, more and more, until the edge is round;
* the dark groove, from the dome's edge to the gold's, and the ring's band, from there to its outer edge, are laid evenly between the round edges and the cut.

Colours are the frame's own (one cubic resampling); one factor per button keeps the ring's mean lightness. One set of edges serves the three states, so nothing moves when the button is pointed at or pressed. Standard library only.
Exit 0 = done, 1 = an offset above `--limit`, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import cmath
import math
import sys
from concurrent.futures import ProcessPoolExecutor
from dataclasses import dataclass, replace
from pathlib import Path

HERE = Path(__file__).resolve().parent
try:
    from . import pngio, prompt_library, school_kit
except ImportError:  # run as a script
    sys.path.insert(0, str(HERE))
    import pngio  # type: ignore
    import prompt_library  # type: ignore
    import school_kit  # type: ignore

Image = pngio.Image
ANGLES = 360
FINE = 3                  # steps on either side of the path the edge's middle is taken over
STEP = 0.05               # units: the radial step the edges are looked for with
INNER_REACH = (3.6, 0.2)  # units inside the ring's gold radius: where the inner edge is looked for
OUTER_REACH = 0.8         # units: the ring is at least this wide
NOTCH = 5                 # directions to either side over which the nearest dark step of the ring's outer edge holds the course back
NEAR_EDGE = 0.35          # units inside the outer edge's course from which a dark step counts as the edge's
DIM = 0.4                 # brass under this share of the ring's mean is a dark step, not brass
OUTER_LIMIT = 1.2         # units outside the gold radius: where the outer edge is looked for at most
ORDER = 5                 # harmonics kept of an edge's course (the ring of a frame waves slowly; anything finer is a pit or a streak of the brass)
STRAY = 0.1               # units: a direction further from the smooth course is a streak the search ran along; it is held at this distance
STRAY_TURNS = 8
BLUR = 0.225              # units: the radial blur of the signal
DOME_BLUR = 0.12          # units: the same for the dome's edge, a finer step
GROOVE = (0.1, 1.0)       # units under the gold's edge: where the dome's edge is looked for
GROOVE_DEPTH = 0.6        # units: the usual depth of the dome's edge under the gold's
GROOVE_PULL = 0.3         # the score a unit away from that depth costs: where the dome is black it has no step of colour, and its edge keeps the usual depth
GROOVE_LEAST = 0.2        # units: the least width of the groove once the courses are smoothed
CORRECTION = 0.15         # units: the most one correction moves an edge
BEND = 0.4                # the cost, per frame, of a step of the edge between neighbouring directions: a course does not leave the ring's edge for a streak beside it
RIGID = 0.70              # share of the dome's radius inside which nothing moves
SQUEEZE = (0.5, 1.3)      # the band of the frame laid over the ring, in shares of the ring's width
SUPER = 2                 # samples per master pixel and axis
WAVES = 2                 # corrections of an edge's whole course by the part drawn with it
CENTRINGS = 1             # further corrections, of the edges' centres alone
WORKERS = 4               # the Mac is shared: never one process per core


@dataclass(frozen=True)
class Edge:
    radii: tuple[float, ...]      # units from the circle's centre, one per direction (0 = right, clockwise on the screen), smoothed
    @property
    def radius(self) -> float:
        return sum(self.radii) / len(self.radii)

    @property
    def offset(self) -> tuple[float, float]:
        """The centre of the edge against the circle's (the first harmonic)."""
        n = len(self.radii)
        return (2 / n * sum(r * math.cos(2 * math.pi * k / n) for k, r in enumerate(self.radii)), 2 / n * sum(r * math.sin(2 * math.pi * k / n) for k, r in enumerate(self.radii)))

    @property
    def unround(self) -> float:
        """The greatest distance of the edge from the true circle on its own centre."""
        n, (dx, dy), mean = len(self.radii), self.offset, self.radius
        return max(abs(r - mean - dx * math.cos(2 * math.pi * k / n) - dy * math.sin(2 * math.pi * k / n)) for k, r in enumerate(self.radii))


def _harmonics(values: list[float], order: int) -> list[float]:
    n = len(values)
    turns = [[cmath.exp(-2j * math.pi * k * i / n) for i in range(n)] for k in range(order + 1)]
    terms = [sum(v * turn for v, turn in zip(values, turns[k])) / n for k in range(order + 1)]
    return [terms[0].real + 2 * sum((terms[k] * turns[k][i].conjugate()).real for k in range(1, order + 1)) for i in range(n)]


def smoothed(values: list[float], order: int = ORDER) -> tuple[float, ...]:
    """The slow course of an edge; places where the search left it (a dark streak in the brass) pull it little."""
    course = _harmonics(values, order)
    for _ in range(STRAY_TURNS):
        course = _harmonics([max(c - STRAY, min(c + STRAY, v)) for v, c in zip(values, course)], order)
    return tuple(course)


def _signals(frame: Image) -> tuple[list[float], list[float]]:
    """Per pixel how much it looks like lit brass: for the inner edge (lightness + warmth) and for the outer one (mostly warmth: the ground outside may be grey)."""
    inner, outer = [], []
    for k in range(0, len(frame.data), 4):
        r, g, b, a = frame.data[k:k + 4]
        light, warm = 0.299 * r + 0.587 * g + 0.114 * b, min(r, g) - b
        inner.append((light + warm) * a / 255)
        outer.append((0.5 * light + warm) * a / 255)
    return inner, outer


def _polar(values: list[float], w: int, h: int, circle: school_kit.Circle, radii: list[float], blur: float = BLUR) -> list[list[float]]:
    """`values` along each direction (bilinear), blurred along the radius: [direction][radius]."""
    ux, uy = w / circle.width, h / circle.height
    reach = int(3 * blur / STEP)
    kernel = [math.exp(-0.5 * (i * STEP / blur) ** 2) for i in range(-reach, reach + 1)]
    total = sum(kernel)
    out = []
    for n in range(ANGLES):
        c, s = math.cos(2 * math.pi * n / ANGLES), math.sin(2 * math.pi * n / ANGLES)
        line = []
        for r in radii:
            x, y = (circle.cx + r * c) * ux - 0.5, (circle.cy + r * s) * uy - 0.5
            x, y = max(0.0, min(w - 1.001, x)), max(0.0, min(h - 1.001, y))
            i, j = int(x), int(y)
            fx, fy, k = x - i, y - j, j * w + i
            line.append((values[k] * (1 - fx) + values[k + 1] * fx) * (1 - fy) + (values[k + w] * (1 - fx) + values[k + w + 1] * fx) * fy)
        last = len(line) - 1
        out.append([sum(kernel[i + reach] * line[max(0, min(last, m + i))] for i in range(-reach, reach + 1)) / total for m in range(len(line))])
    return out


def _path(score: list[list[float]], frames: int) -> list[int]:
    """The closed course round the button with the greatest score (dynamic programming; the second pass starts where the first one ends)."""
    size, bend = len(score[0]), BEND * frames

    def run(start: int | None) -> list[int]:
        best = [v if start is None or i == start else -1e9 for i, v in enumerate(score[0])]
        back = []
        for line in score[1:]:
            came, now = [], []
            for i in range(size):
                top, source = -1e18, i
                for j in range(max(0, i - 2), min(size, i + 3)):
                    v = best[j] - bend * abs(i - j)
                    if v > top:
                        top, source = v, j
                came.append(source)
                now.append(top + line[i])
            back.append(came)
            best = now
        ends = range(size) if start is None else range(max(0, start - 2), min(size, start + 3))
        at = max(ends, key=lambda i: best[i])
        path = [at]
        for came in reversed(back):
            at = came[at]
            path.append(at)
        return path[::-1]
    first = run(None)
    return run((first[0] + first[-1]) // 2)


def _summed(scores: list[list[list[float]]]) -> list[list[float]]:
    return [[sum(values) for values in zip(*rows)] for rows in zip(*scores)]


def _course(score: list[list[float]], radii: list[float], frames: int) -> list[float]:
    """The course's radii, finer than the search's step: in each direction the middle of the score within `FINE` steps of the path."""
    out = []
    for line, m in zip(score, _path(score, frames)):
        near = range(max(0, m - FINE), min(len(line), m + FINE + 1))
        weight = sum(max(0.0, line[i]) for i in near)
        out.append(sum(max(0.0, line[i]) * radii[i] for i in near) / weight if weight > 0 else radii[m])
    return out


def _brass_score(lines: list[list[float]], radii: list[float], sign: int, allowed) -> list[list[float]]:
    """How steeply the brass changes along the radius (`sign` 1 = brass outside, -1 = brass inside), each direction judged against its own brightest brass."""
    peaks = [max(line) for line in lines]
    n = len(lines)
    weights = [math.exp(-0.5 * (k / 12) ** 2) for k in range(-36, 37)]
    total = sum(weights)
    score = []
    for i, line in enumerate(lines):
        local = max(1.0, sum(peaks[(i + k - 36) % n] * weight for k, weight in enumerate(weights)) / total)
        score.append([max(0.0, sign * (line[min(m + 1, len(line) - 1)] - line[max(m - 1, 0)]) / (2 * STEP) / local) if allowed(i, radii[m]) else -5.0 for m in range(len(line))])
    return score


def inner_edge(frames: list[Image], circle: school_kit.Circle) -> Edge:
    """The gold's inner edge, one course for all `frames` (the states of a button show one ring)."""
    radii = [circle.radius - INNER_REACH[0] + STEP * i for i in range(int((INNER_REACH[0] - INNER_REACH[1]) / STEP) + 1)]
    scores = [_brass_score(_polar(_signals(frame)[0], frame.w, frame.h, circle, radii), radii, 1, lambda i, r: True) for frame in frames]
    return Edge(smoothed(_course(_summed(scores), radii, len(frames))))


def _dome_score(frame: Image, circle: school_kit.Circle, inner: Edge, radii: list[float]) -> list[list[float]]:
    light, warm = [], []
    for k in range(0, len(frame.data), 4):
        r, g, b, a = frame.data[k:k + 4]
        light.append((0.299 * r + 0.587 * g + 0.114 * b) * a / 255)
        warm.append((min(r, g) - b) * a / 255)
    lights, warms = (_polar(v, frame.w, frame.h, circle, radii, DOME_BLUR) for v in (light, warm))
    score = []
    for i in range(ANGLES):
        lit, tint, row = lights[i], warms[i], []
        bright = max(1.0, max(lit))
        for m, r in enumerate(radii):
            deep = inner.radii[i] - r
            if not GROOVE[0] <= deep <= GROOVE[1]:
                row.append(-5.0)
                continue
            low, high = max(m - 1, 0), min(m + 1, len(radii) - 1)
            rise, change = (lit[low] - lit[high]) / (2 * STEP), (tint[high] - tint[low]) / (2 * STEP)
            row.append(max(0.0, rise + max(0.0, change)) / bright - GROOVE_PULL * abs(deep - GROOVE_DEPTH))   # the gold's own fading (light and warmth fall together) counts for nothing
        score.append(row)
    return score


def dome_edge(frames: list[Image], circle: school_kit.Circle, inner: Edge) -> Edge:
    """The dome's own edge: under the gold of the lit upper arc the ring has a dark brown bevel, and the dome's colour starts inside it. Where the dome is black (lower right) there is no such step and the course keeps its usual depth."""
    radii = [circle.radius - INNER_REACH[0] + STEP * i for i in range(int((INNER_REACH[0] + 0.4) / STEP) + 1)]
    course = smoothed(_course(_summed([_dome_score(frame, circle, inner, radii) for frame in frames]), radii, len(frames)))
    return Edge(tuple(min(d, gold - GROOVE_LEAST) for d, gold in zip(course, inner.radii)))


def frame_reach(circle: school_kit.Circle, n: int) -> float:
    """How far the art's rectangle reaches from the circle's centre in the direction `n` (less half a source pixel's worth)."""
    c, s = math.cos(2 * math.pi * n / ANGLES), math.sin(2 * math.pi * n / ANGLES)
    across = (circle.width - circle.cx if c > 0 else circle.cx) / max(abs(c), 1e-9)
    down = (circle.height - circle.cy if s > 0 else circle.cy) / max(abs(s), 1e-9)
    return min(across, down) - 0.15


def outer_edge(frames: list[Image], circle: school_kit.Circle, inner: Edge) -> Edge:
    """The ring's outer edge (brass against what is outside it), never beyond the frame nor over the dark steps the frame's own edge has there."""
    radii = [circle.radius - 2.4 + STEP * i for i in range(int((2.4 + OUTER_LIMIT) / STEP) + 1)]
    sharp = [_polar(_signals(frame)[1], frame.w, frame.h, circle, radii, STEP) for frame in frames]
    scores = [_brass_score(_polar(_signals(frame)[1], frame.w, frame.h, circle, radii), radii, -1, lambda i, r: r >= inner.radii[i] + OUTER_REACH) for frame in frames]
    course = smoothed([min(r, frame_reach(circle, i)) for i, r in enumerate(_course(_summed(scores), radii, len(frames)))])
    solid = [min(_solid(lines[i], radii, inner.radii[i], course[i] - NEAR_EDGE) for lines in sharp) for i in range(ANGLES)]
    near = [min(solid[(i + k) % ANGLES] for k in range(-NOTCH, NOTCH + 1)) for i in range(ANGLES)]
    held = [min(c, n - STEP) for c, n in zip(course, near)]
    return Edge(tuple(sum(held[(i + k) % ANGLES] for k in range(-NOTCH, NOTCH + 1)) / (2 * NOTCH + 1) for i in range(ANGLES)))


def _solid(line: list[float], radii: list[float], gold: float, least: float) -> float:
    """How far out the brass of one direction is unbroken: the first radius from `least` on (a pit further in belongs to the brass) where it falls under `DIM` of the ring's mean."""
    band = [v for v, r in zip(line, radii) if gold + 0.1 <= r <= gold + 0.7]
    floor = DIM * sum(band) / len(band)
    for v, r in zip(line, radii):
        if r > max(least, gold + 0.5) and v < floor:
            return r
    return radii[-1]


def _cubic(t: float) -> tuple[float, float, float, float]:
    """Catmull-Rom weights."""
    return (-0.5 * t + t * t - 0.5 * t ** 3, 1 - 2.5 * t * t + 1.5 * t ** 3, 0.5 * t + 2 * t * t - 1.5 * t ** 3, -0.5 * t * t + 0.5 * t ** 3)


@dataclass(frozen=True)
class Courses:
    """The three edges of a button's picture, one set for its three states."""
    dome: Edge
    inner: Edge
    outer: Edge


def courses(frames: list[Image], circle: school_kit.Circle) -> Courses:
    inner = inner_edge(frames, circle)
    return Courses(dome_edge(frames, circle, inner), inner, outer_edge(frames, circle, inner))


def _between(radii: tuple[float, ...], i: int, f: float) -> float:
    return radii[i] * (1 - f) + radii[(i + 1) % ANGLES] * f


def aligned_part(frame: Image, circle: school_kit.Circle, master: tuple[int, int], found: Courses, dome: float, ring: float, draft: bool = False) -> Image:
    """`frame` (opaque a little beyond the circle) at the master's size with the dome's edge and the gold's inner edge true circles of the radii `dome` and `ring` on the circle's centre, cut by the analytic alpha.
    A `draft` holds the ring's surroundings alone, one sample a pixel: enough to find the edges in."""
    samples = 1 if draft else SUPER
    hollow = circle.radius - INNER_REACH[0] - 4 * BLUR if draft else -1.0
    mx, my, ux, uy = master[0] / circle.width, master[1] / circle.height, frame.w / circle.width, frame.h / circle.height
    rigid, band, groove = RIGID * dome, circle.cut - ring, ring - dome
    data, w, h = frame.data, frame.w, frame.h
    out = Image(master[0], master[1], bytearray(master[0] * master[1] * 4))
    for py, row in enumerate(school_kit.coverage_rows(circle, master)):
        for px, cover in enumerate(row):
            if cover <= 0.0 or math.hypot((px + 0.5) / mx - circle.cx, (py + 0.5) / my - circle.cy) < hollow:
                continue
            red = green = blue = weight = 0.0
            for sub in range(samples * samples):
                x, y = (px + (sub % samples + 0.5) / samples) / mx - circle.cx, (py + (sub // samples + 0.5) / samples) / my - circle.cy
                r = math.hypot(x, y)
                if r <= rigid:
                    sx, sy = x, y
                else:
                    c, s = x / r, y / r
                    at = math.atan2(y, x) / (2 * math.pi) * ANGLES % ANGLES
                    i, f = int(at) % ANGLES, at - int(at)
                    start = _between(found.dome.radii, i, f)
                    if r < dome:
                        t = (r - rigid) / (dome - rigid)
                        t = t * t * (3 - 2 * t)
                        sx, sy = x + t * (start - dome) * c, y + t * (start - dome) * s
                    else:
                        gold = _between(found.inner.radii, i, f)
                        if r < ring:
                            far = start + (r - dome) / groove * (gold - start)
                        else:
                            share = max(SQUEEZE[0], min(SQUEEZE[1], (_between(found.outer.radii, i, f) - gold) / band))
                            far = gold + min(r - ring, band) * share
                        sx, sy = far * c, far * s
                fx, fy = (circle.cx + sx) * ux - 0.5, (circle.cy + sy) * uy - 0.5
                ix, iy = math.floor(fx), math.floor(fy)
                across, down = _cubic(fx - ix), _cubic(fy - iy)
                for m in range(4):
                    line = max(0, min(h - 1, iy + m - 1)) * w
                    for n in range(4):
                        k = (line + max(0, min(w - 1, ix + n - 1))) * 4
                        a = across[n] * down[m] * data[k + 3]
                        red += data[k] * a
                        green += data[k + 1] * a
                        blue += data[k + 2] * a
                        weight += a
            if weight <= 0:
                raise school_kit.SchoolError(f"no opaque colour under the master pixel {px},{py}")
            o = (py * master[0] + px) * 4
            out.data[o:o + 4] = bytes((*(max(0, min(255, round(v / weight))) for v in (red, green, blue)), round(255 * cover)))
    return out


def _held(step: float) -> float:
    return max(-CORRECTION, min(CORRECTION, step))


def _shift_course(offset: tuple[float, float]) -> list[float]:
    return [offset[0] * math.cos(2 * math.pi * i / ANGLES) + offset[1] * math.sin(2 * math.pi * i / ANGLES) for i in range(ANGLES)]


def aligned_states(frames: dict[str, Image], circle: school_kit.Circle, master: tuple[int, int]) -> dict[str, Image]:
    """The button's states brought onto the circle by one set of courses, so nothing moves between them. The courses found in the drawn parts (the finest waves were smoothed away in the first ones) correct the first ones `WAVES` times, and their centres `CENTRINGS` times more."""
    found = courses(list(frames.values()), circle)
    dome, ring = found.dome.radius, found.inner.radius
    opaque = {state: school_kit.filled(frame, replace(circle, trim=OUTER_LIMIT)) for state, frame in frames.items()}   # a frame transparent in places inside the circle lends its nearest brass
    for turn in range(WAVES + CENTRINGS):
        drafts = [aligned_part(frame, circle, master, found, dome, ring, draft=True) for frame in opaque.values()]
        inner = inner_edge(drafts, circle)
        left = dome_edge(drafts, circle, inner)
        if turn < WAVES:   # the whole course, wave by wave
            off_gold, off_dome = [_held(e - ring) for e in inner.radii], [_held(e - dome) for e in left.radii]
        else:   # only the centre
            off_gold, off_dome = _shift_course(inner.offset), _shift_course(left.offset)
        gold = tuple(r + e for r, e in zip(found.inner.radii, off_gold))
        found = Courses(Edge(tuple(min(r + e, g - GROOVE_LEAST) for r, e, g in zip(found.dome.radii, off_dome, gold))), Edge(gold), found.outer)
    out = {state: aligned_part(frame, circle, master, found, dome, ring) for state, frame in opaque.items()}
    idle = next(iter(frames))
    gain = _band_light(school_kit.round_part(opaque[idle], circle, master), circle, ring) / _band_light(out[idle], circle, ring)
    for part in out.values():
        _toned(part, circle, dome, ring, gain)
    return out


def _band_light(part: Image, circle: school_kit.Circle, ring: float) -> float:
    """The mean lightness of the ring's band."""
    total = weight = 0.0
    for k in range(part.w * part.h):
        if ring <= math.hypot((k % part.w + 0.5) * circle.width / part.w - circle.cx, (k // part.w + 0.5) * circle.height / part.h - circle.cy) <= circle.cut:
            r, g, b, a = part.data[k * 4:k * 4 + 4]
            total += (0.299 * r + 0.587 * g + 0.114 * b) * a
            weight += a
    return total / weight


def _toned(part: Image, circle: school_kit.Circle, dome: float, ring: float, gain: float) -> None:
    """One factor on the whole ring, fading out over the groove: laid evenly, the ring lost the frame's dark nicks and its highlights fill more of it, and its mean tone must stay the frame's."""
    for k in range(part.w * part.h):
        r = math.hypot((k % part.w + 0.5) * circle.width / part.w - circle.cx, (k // part.w + 0.5) * circle.height / part.h - circle.cy)
        if r > dome and part.data[k * 4 + 3]:
            factor = 1 + (gain - 1) * min(1.0, (r - dome) / (ring - dome))
            part.data[k * 4:k * 4 + 3] = bytes(min(255, round(v * factor)) for v in part.data[k * 4:k * 4 + 3])


def _measure(job: tuple[str, str, str | None]) -> tuple[str, list[tuple[str, Edge]]]:
    """Per state the gold's edge, and the dome's edge of all three together (one state alone shows it too weakly)."""
    name, local_root, masters = job
    tab, root = school_kit.tab_named(name), Path(local_root)
    circle, frames = school_kit.circle_of(tab), {}
    for state in school_kit.STATE_FRAMES:
        if masters is None:
            frames[state] = school_kit.state_frame(root.resolve().parent, tab, state, root)[0]
        else:
            frames[state] = pngio.read(Path(masters) / f"plate.{name}{'' if state == 'idle' else '_' + state}.png")
    every = list(frames.values())
    dome = dome_edge(every, circle, inner_edge(every, circle))
    return name, [(f"ring {state}", inner_edge([frame], circle)) for state, frame in frames.items()] + [("dome", dome)]


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    m = sub.add_parser("measure")
    m.add_argument("--masters", type=Path)
    m.add_argument("--only")
    m.add_argument("--limit", type=float)
    m.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    try:
        root = args.local_root or prompt_library.default_local_root()
        jobs = [(t.name, str(root), str(args.masters) if args.masters else None) for t in school_kit.selected(args)]
        with ProcessPoolExecutor(WORKERS) as pool:
            results = list(pool.map(_measure, jobs))
    except (school_kit.SchoolError, pngio.PngError, OSError, ValueError) as error:
        print(f"SCHOOL ALIGN FAIL: {error}")
        return 2
    worst, bad = 0.0, 0
    for name, rows in results:
        for what, edge in rows:
            dx, dy = edge.offset
            off = math.hypot(dx, dy)
            worst, bad = max(worst, off), bad + (args.limit is not None and off > args.limit)
            print(f"{name:18s} {what:12s} offset {dx:+.3f} {dy:+.3f} = {off:.3f}  radius {edge.radius:.3f}  out of round {edge.unround:.3f}")
    print(f"SCHOOL ALIGN measure {'FAIL' if bad else 'PASS'}: {len(results)} buttons, greatest offset {worst:.3f} units" + (f", {bad} edge(s) above {args.limit}" if bad else ""))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
