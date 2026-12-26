#!/usr/bin/env python3
"""ARC-UI-4224: the brass ring and the dome painted into the round school buttons (`school_kit`'s 28 arts), measured against the button's circle.

    python3 -B tools/steamwoven_ui/school_align.py measure [--masters DIR] [--only NAME,...] [--limit UNITS] [--local-root DIR]

Finds the ring's inner edge (gold against the dark groove round the dome) and the dome's own edge in every direction and prints their centres against the circle, their radii and how far they leave a true circle, in original units:
of finished masters (`--masters`; with `--limit` an offset above it fails), or of the old HD pack's frames. The three states count one by one for the ring, together for the dome (one state alone shows its edge too weakly).
Standard library only. Exit 0 = done, 1 = an offset above `--limit`, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import cmath
import math
import sys
from concurrent.futures import ProcessPoolExecutor
from dataclasses import dataclass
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
ORDER = 5                 # harmonics kept of an edge's course (the ring of a frame waves slowly; anything finer is a pit or a streak of the brass)
STRAY = 0.1               # units: a direction further from the smooth course is a streak the search ran along; it is held at this distance
STRAY_TURNS = 8
BLUR = 0.225              # units: the radial blur of the signal
DOME_BLUR = 0.12          # units: the same for the dome's edge, a finer step
GROOVE = (0.1, 1.0)       # units under the gold's edge: where the dome's edge is looked for
GROOVE_DEPTH = 0.6        # units: the usual depth of the dome's edge under the gold's
GROOVE_PULL = 0.3         # the score a unit away from that depth costs: where the dome is black it has no step of colour, and its edge keeps the usual depth
GROOVE_LEAST = 0.2        # units: the least width of the groove once the courses are smoothed
BEND = 0.4                # the cost, per frame, of a step of the edge between neighbouring directions: a course does not leave the ring's edge for a streak beside it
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
