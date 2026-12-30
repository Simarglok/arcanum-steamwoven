"""ARC-UI-4224: the symbols of the 28 round school buttons, drawn by hand over the pixels of the ORIGINAL's own frames, in original units (one unit is one pixel of the original; x right, y down).

Where a tab's 24 x 24 pixels leave a college's sign open (the small ring of Conveyance, the forks of Temporal, the ball of Phantasm) its form is read from the original's larger 32 x 32 spell icons of the same college.
`SYMBOLS` also holds the place and the half axes of the highlight. Its order seeds the wear of the rings (`school_draw`): add new names at the end. Private venv of `schematic.py` (numpy, scipy, Pillow).
"""
from __future__ import annotations

from collections.abc import Callable
from typing import NamedTuple

import numpy as np
from PIL import Image, ImageDraw
from scipy.interpolate import CubicSpline

FINE = 16       # samples a unit
SUB = 2         # the mask is drawn this much finer still and averaged


def spline(points, closed: bool = False, steps: int = 24) -> np.ndarray:
    p = np.array(points, float)
    if closed:
        p = np.vstack([p, p[:1]])
    at = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T) ** 0.5)]
    return CubicSpline(at, p, bc_type="periodic" if closed else "natural")(np.linspace(0, at[-1], steps * len(p)))


class Pen:
    """Draws on a mask of `width` x `height` units; `level` 255 is the full colour of the symbol."""

    def __init__(self, width: int, height: int):
        self.size = (width, height)
        self.image = Image.new("L", (width * FINE * SUB, height * FINE * SUB))
        self.draw = ImageDraw.Draw(self.image)

    def mask(self) -> np.ndarray:
        """The coverage 0..1, `FINE` samples a unit."""
        return np.asarray(self.image).reshape(self.size[1] * FINE, SUB, self.size[0] * FINE, SUB).mean((1, 3)) / 255

    def fill(self, points, level: int = 255, smooth: bool = False) -> None:
        self.draw.polygon([tuple(v * FINE * SUB) for v in (spline(points, True) if smooth else np.array(points, float))], fill=level)

    def _band(self, path: np.ndarray, width: float) -> None:
        way = np.gradient(path, axis=0)
        way /= np.maximum(np.hypot(*way.T), 1e-6)[:, None]
        across = np.c_[-way[:, 1], way[:, 0]]
        half = width / 2
        for a, b, n in zip(path[:-1], path[1:], across):
            self.draw.polygon([tuple(v * FINE * SUB) for v in (a + n * half, b + n * half, b - n * half, a - n * half)], fill=255)

    def curve(self, points, width: float) -> None:
        """A smooth stroke through the points with round ends."""
        path = spline(points)
        self._band(path, width)
        for x, y in path[2:-2]:
            self.draw.ellipse([(x - width / 2) * FINE * SUB, (y - width / 2) * FINE * SUB, (x + width / 2) * FINE * SUB, (y + width / 2) * FINE * SUB], fill=255)

    def line(self, points, width: float) -> None:
        """A straight stroke with flat ends."""
        p = np.array(points, float)
        self._band(np.vstack([np.linspace(a, b, 60) for a, b in zip(p[:-1], p[1:])]), width)

    def disc(self, x: float, y: float, r: float, level: int = 255, ry: float | None = None) -> None:
        ry = ry or r
        self.draw.ellipse([(x - r) * FINE * SUB, (y - ry) * FINE * SUB, (x + r) * FINE * SUB, (y + ry) * FINE * SUB], fill=level)

    def gear(self, x: float, y: float, r: float, tip: float, teeth: int, turn: float, half: float, hole: float) -> None:
        self.disc(x, y, r)
        o = np.array([x, y])
        for k in range(teeth):
            a = np.radians(turn + k * 360 / teeth)
            u = np.array([np.cos(a), np.sin(a)])
            v = np.array([-u[1], u[0]])
            self.fill([o + u * (r - 0.8) + v * half * 1.3, o + u * tip + v * half, o + u * tip - v * half, o + u * (r - 0.8) - v * half * 1.3])
        self.disc(x, y, hole, 0)


class Symbol(NamedTuple):
    draw: Callable[[Pen], None]
    light: tuple[float, float]        # the highlight's middle
    light_axes: tuple[float, float]   # its half axes, along and across the slope of 45 degrees


def water(pen: Pen) -> None:
    pen.curve([(7.7, 7.6), (8.4, 8.9), (9.3, 11), (10.3, 11.6), (11.5, 10.2), (12.3, 8), (13.5, 6.5), (14.8, 7.2), (15.6, 9.2), (16.7, 11.1), (18.1, 12.4)], 1.25)
    pen.curve([(5.4, 13), (6.6, 12.5), (7.5, 13.6), (8.5, 16), (9.8, 17.5), (11.1, 16), (12.1, 13.5), (13.3, 12.5), (14.5, 13.5), (15.5, 16), (16.6, 17.3),
         (18.1, 17.8)], 1.25)


def nature(pen: Pen) -> None:
    for q in ([(11.5, 13.2), (8.4, 12.4)], [(11.5, 13.2), (15, 12.4)], [(11.5, 12), (8.8, 9.7)], [(11.5, 12), (14.6, 9.8)], [(11.5, 11.4),
         (10.0, 7.6)], [(11.5, 11.4), (13.5, 7.6)]):
        a, b = np.array(q)
        v = (b - a) / np.hypot(*b - a)
        m = np.array([-v[1], v[0]]) * 0.42
        pen.fill([a + m, b + m * 0.7, b - m * 0.7, a - m], 140)
    pen.fill([(11.0, 11), (12.0, 11), (12.05, 20.1), (10.95, 20.1)])
    for x, y, rx, ry in ((9.75, 7.0, 1.15, 1.2), (13.85, 6.95, 1.45, 1.15), (8.2, 9.4, 1.6, 0.85), (15.35, 9.55, 1.75, 0.95),
         (7.55, 12.35, 1.75, 0.85), (16.2, 12.35, 1.75, 0.85)):
        for dx, dy, k in ((-0.52, 0.12, 0.7), (0.54, 0.1, 0.68), (0.02, -0.24, 0.84), (0.08, 0.3, 0.62)):
            pen.disc(x + dx * rx, y + dy * ry, k * rx, ry=k * ry)


def fire(pen: Pen) -> None:
    pen.fill([(11, 5.9), (13, 5.9), (13, 17.1), (11, 17.1)])
    pen.fill([(7, 11), (17, 11), (17, 12), (7, 12)])
    pen.fill([(10, 14), (14, 14), (14, 15), (10, 15)])
    pen.fill([(9.0, 6.9), (10, 7.1), (8.5, 11.2), (7, 11.6)])
    pen.fill([(15, 6.9), (14, 7.1), (15.5, 11.2), (17, 11.6)])


def divination(pen: Pen) -> None:
    pen.fill([(8.8, 7.0), (11, 7.15), (14.4, 7.25), (16.2, 6.6), (17.6, 6.0), (17.9, 6.9), (16, 7.9), (14.6, 8.7), (12.9, 10), (11.4, 11.2), (10.6, 12.6),
         (8.9, 13.2), (9.4, 11.6), (10.6, 10.2), (12.2, 8.9), (13, 8.1), (11, 8.0), (8.9, 7.9)])
    a = np.linspace(0, 2 * np.pi, 90)[:-1]
    o = np.c_[12.6 + 4.5 * np.cos(a), 15.4 + 3.65 * np.sin(a)]
    i = np.c_[12.65 + 2.75 * np.cos(a), 15.45 + 2.35 * np.sin(a)]
    pen.fill(o)
    pen.fill(i, 0)
    pen.fill([(5.9, 14.4), (8.4, 13.3), (8.5, 14.0), (6.1, 15.0)], 150)


def thieving(pen: Pen) -> None:
    pen.fill([(6.8, 13.6), (8.8, 14.9), (12, 15.1), (15.5, 14.7), (17.8, 13.9), (19.5, 12.8), (21.5, 11.4), (24.7, 10.8), (25.3, 12.2), (25.2, 15.5), (24.6, 18.2),
         (23.4, 20.3), (21, 21), (18.5, 20.8), (16.6, 19.6), (15.3, 17.9), (14.3, 17.3), (13.5, 18), (13, 19.8), (11.8, 21.5), (10, 21.6), (8.3, 20.2),
         (7.3, 17.6)], smooth=True)
    pen.fill([(9, 15.9), (10.4, 16.3), (12.2, 17.3), (12.5, 18.2), (11.7, 19.7), (10.2, 19.6), (9.1, 18.2)], 0, smooth=True)
    pen.fill([(16.4, 17.9), (17.3, 16.4), (19, 15), (20.8, 14), (22, 14.3), (22.2, 16), (21.6, 17.7), (20.3, 18.7), (18.3, 19.1), (16.9, 18.8)], 0, smooth=True)


def gunsmithy(pen: Pen) -> None:
    pen.fill([(23.1, 7.2), (23.2, 6.75), (24.0, 6.5), (24.5, 6.9), (25.4, 6.8), (25.75, 8.1), (24.9, 8.5), (23.4, 9.1), (20.9, 10.15), (19.3, 10.95), (18.6, 11.5),
         (18.25, 12.2), (18.15, 14.2), (17.7, 15.1), (17.0, 15.25), (15.35, 15.25), (14.95, 16.0), (14.9, 17.5), (13.5, 17.75), (12.9, 18.3), (12.0, 17.7),
         (12.6, 16.9), (13.0, 16), (12.9, 15.1), (12.3, 14.7), (11.1, 14.9), (11.0, 14.3), (11.9, 13.7), (11.8, 13.2), (11.1, 13.1), (10.65, 12.6), (10.7, 12.0),
         (11.2, 11.7), (11.5, 12.2), (12.2, 11.8), (13.0, 12.05), (13.9, 11.3), (16, 10.3), (18, 9.4), (20.5, 8.3)])
    pen.curve([(14.7, 17.3), (16, 17.85), (17.2, 17.2), (17.65, 16), (17.45, 14.9)], 0.62)
    pen.curve([(16.15, 15.1), (15.95, 16), (15.35, 16.5)], 0.5)
    pen.disc(9.15, 15.35, 0.5)
    pen.curve([(11.9, 14.5), (10.3, 15.1), (9.3, 16.0), (8.7, 17.3), (8.4, 19.5), (8.3, 22), (8.1, 23.9)], 0.95)
    pen.curve([(8.1, 24.0), (9.5, 24.6), (11.5, 24.6), (12.9, 24.0)], 0.9)
    pen.curve([(12.9, 24), (12.4, 22.6), (12.4, 20), (12.5, 18.2), (13.4, 17.2)], 1.0)


def conveyance(pen: Pen) -> None:
    pen.disc(8.75, 5.75, 1.75, 150, 1.8)
    pen.disc(8.75, 5.75, 1.15, 0, 1.2)
    pen.disc(14, 15.5, 3.1, ry=3.55)
    pen.disc(14, 15.5, 2.05, 0, 2.5)
    pen.line([(9.5, 6.9), (13.6, 14.6)], 1.0)
    pen.line([(9.1, 11.5), (13.0, 9.3)], 0.6)
    pen.fill([(12.5, 14.0), (14.5, 13.3), (14.75, 16.6)])


def air(pen: Pen) -> None:
    pen.curve([(12.5, 6.0), (12.45, 7.6), (11.2, 8.5), (9.9, 9.9), (8.6, 11.5), (7.4, 13.2)], 0.95)
    pen.curve([(11.3, 8.5), (9, 8.6), (7.4, 9.4), (6.5, 11), (6.4, 13), (7.2, 14.8), (9.2, 16), (11.4, 16.1), (13.4, 15.1), (14.9, 13.6), (15.5, 12), (15.1, 10.4),
         (13.8, 9.1), (12.6, 8.1)], 1.15)
    pen.curve([(6.7, 11.8), (6.95, 13.5), (8.4, 15.3), (10.8, 15.85), (13, 15.2)], 1.65)
    pen.fill([(13.4, 8.0), (19.2, 8.0), (19.6, 9.0), (19.3, 10.8), (18.2, 11.1), (17.3, 10.3), (16.5, 11.0), (15.7, 10.4), (15.2, 9.3), (13.6, 9.1)])


def force(pen: Pen) -> None:
    pen.fill([(10, 6.9), (12, 6.9), (12, 14), (10, 14)])
    pen.fill([(8.3, 8.05), (16, 8.05), (16, 9.05), (8.3, 9.05)])
    pen.curve([(12.0, 12.3), (13.2, 11.5), (14.6, 11.4), (15.45, 12.4), (15.55, 14.2), (15.0, 16.0), (13.8, 17.6), (12.3, 18.9)], 1.15)


def meta(pen: Pen) -> None:
    pen.fill([(9.05, 5.2), (10.95, 5.2), (11.0, 7.2), (11.0, 15.4), (10.2, 16.2), (10.1, 18), (8.2, 18), (6.8, 17.6), (5.9, 16.1), (7.4, 16.6), (8.6, 16.4), (9.0, 15.4)])
    pen.fill([(6, 10), (11, 10), (11, 12), (6, 12)])
    pen.fill([(10.5, 10), (15.5, 10), (15.5, 11), (10.5, 11)])
    pen.line([(10.5, 14.2), (12.6, 16.4)], 1.1)
    pen.fill([(15, 5), (16, 5), (16, 15.6), (16.6, 16.7), (18.2, 17.1), (18.1, 18), (15.6, 18), (14.9, 16.8), (14.3, 18), (11.8, 18), (12.3, 16.4), (13.6, 15.6),
         (14.6, 14.2), (15, 12.4)])


def morph(pen: Pen) -> None:
    pen.curve([(6.1, 16.5), (7.5, 16.5), (8.4, 15.8), (8.55, 14), (8.5, 11), (8.5, 8.0)], 0.95)
    pen.curve([(8.5, 8.2), (8.9, 7.0), (10.1, 6.5)], 0.6)
    pen.curve([(10, 6.5), (11.4, 6.6), (12.35, 7.6), (12.5, 9.5), (12.5, 13), (12.5, 16.9)], 1.0)
    pen.curve([(12.7, 7.6), (13.3, 6.8), (14.2, 6.5)], 0.6)
    pen.curve([(14, 6.5), (15.4, 6.6), (16.35, 7.6), (16.5, 9.5), (16.5, 13), (16.55, 15.2), (17.2, 16.3), (18.7, 16.4)], 1.05)
    pen.line([(10.1, 14.5), (15, 14.5)], 1.0)


def phantasm(pen: Pen) -> None:
    pen.curve([(7.0, 8.6), (8.8, 8.5), (10.2, 9.3), (11.2, 10.7), (11.55, 12.5), (11.2, 14), (10.2, 15.4), (8.8, 16.5), (7.5, 16.4), (7.2, 15.2)], 0.95)
    pen.disc(8.2, 16.1, 0.85)
    pen.line([(8.9, 12.5), (14.8, 12.6)], 0.95)
    pen.disc(16.3, 12.7, 1.85)
    pen.disc(15.65, 12.55, 0.7, 0)


def earth(pen: Pen) -> None:
    pen.curve([(7.5, 16.6), (6.7, 14.6), (6.5, 12.6), (7.2, 10.4), (8.7, 8.9), (11, 8.15), (13.3, 8.3), (15.1, 9.3), (16.4, 11.1), (17.2, 13.1), (17.1, 14.8),
         (16.0, 16.4)], 1.05)
    pen.curve([(7.4, 15.6), (8.6, 15.2), (9.6, 14.2), (10.6, 13.2), (12, 12.7), (13.3, 13.4), (14.3, 14.7), (15.4, 16.1)], 1.05)
    pen.fill([(12.7, 17.0), (13.9, 15.9), (14.2, 14.2), (16.0, 15.0), (17.2, 15.0), (16.4, 17.0)])
    pen.fill([(16.8, 13.3), (18.6, 13.2), (17.2, 15.4)])


def mental(pen: Pen) -> None:
    pen.curve([(9.0, 6.7), (10.2, 5.7), (11.8, 5.35), (13.5, 5.9), (14.8, 7.2), (15.5, 9.2), (15.2, 11.4), (14.2, 12.8), (12.4, 13.5), (10.6, 13.1), (9.3, 11.7),
         (8.5, 10), (8.4, 8.2), (9.0, 6.7)], 1.0)
    pen.curve([(7.9, 16.4), (8.8, 15.1), (10.3, 14.2), (12.0, 13.9), (13.8, 14.2), (15.3, 15.2), (16.3, 16.7)], 0.95)


def black_necromancy(pen: Pen) -> None:
    pen.curve([(14.4, 8.0), (14.5, 7.2), (13.7, 6.2), (12.4, 5.7), (11.1, 6.0), (10.3, 7.2), (10.25, 8.8), (10.9, 10.2), (12.1, 11.0)], 0.95)
    pen.fill([(12, 10.6), (13, 10.8), (13, 19), (12, 19)])
    pen.fill([(10, 15), (15, 15), (15, 16.2), (10, 16.4)])


def white_necromancy(pen: Pen) -> None:
    pen.fill([(12, 6), (13, 6), (13, 14.1), (12, 14.1)])
    pen.fill([(10, 8), (15, 8), (15, 9.15), (10, 9.15)])
    pen.curve([(12.5, 13.3), (13.7, 14.0), (14.5, 15.1), (14.6, 16.6), (13.9, 17.9), (12.5, 18.5), (11.1, 18.2), (10.4, 17.2), (10.2, 16.0)], 1.05)


def summoning(pen: Pen) -> None:
    pen.fill([(12, 6), (13, 6), (13, 14), (13.4, 16), (14.1, 17), (14.1, 19), (12, 19)])
    pen.line([(12.3, 6.6), (10.5, 8.6), (9.0, 10.3), (8.0, 11.4)], 1.0)
    pen.curve([(5.0, 10.5), (6.8, 11.1), (9.2, 11.7), (12.4, 12.1), (15.4, 11.6), (17.3, 11.1), (19, 10.7)], 1.3)


def temporal(pen: Pen) -> None:
    pen.line([(15.1, 9.0), (9.0, 15.2)], 1.25)
    pen.line([(9.1, 8.9), (15.6, 15.2)], 1.25)
    for q in ([(15.5, 6.9), (15.45, 8.3), (14.9, 9.2), (16.1, 9.0), (17.5, 9.6)], [(9.5, 7.0), (9.6, 8.2), (9.2, 9.0), (8.2, 9.0), (6.9, 9.5)], [(7.0, 15.0),
         (8.2, 15.3), (9.1, 15.0), (9.3, 16.2), (9.4, 17.8)], [(17.6, 15.1), (16.6, 15.3), (15.5, 15.0), (15.2, 16.3), (14.4, 17.7)]):
        pen.curve(q, 0.8)


def combat(pen: Pen) -> None:
    pen.fill([(10.1, 9.0), (21.0, 9.0), (21.0, 10.6), (19.8, 11.4), (17.6, 13.0), (14.0, 16.0), (12.1, 17.6), (10.6, 18.1), (10.1, 16.2)])
    pen.fill([(22, 13.0), (22, 17.6), (21.3, 20), (19.8, 21.9), (18.0, 23.4), (16.2, 24.4), (14.3, 23.5), (12.7, 22.1), (11.8, 20.6), (14.2, 18.9), (17.4, 16.0),
         (20.0, 13.9)])


def social(pen: Pen) -> None:
    pen.fill([(13.0, 8.7), (14.6, 7.7), (17.6, 7.15), (20.4, 7.4), (23, 8.2), (22.95, 10), (22.3, 13.6), (22.0, 17.1), (19.6, 17.8), (16.4, 17.9), (13.2, 17.2)])
    pen.fill([(15.0, 9.8), (16.0, 9.6), (16.05, 17.9), (15.1, 17.8)], 95)
    pen.fill([(9.9, 19.3), (10.6, 18.2), (12.2, 18.1), (13.2, 19.0), (14.6, 20.0), (17.5, 20.3), (20.6, 20.0), (22.2, 19.1), (24, 18.8), (25, 19.4), (24.9, 20.8),
         (24, 22.2), (22.6, 23.3), (21, 23.8), (17.6, 23.9), (14.2, 23.8), (12.6, 23.2), (11.2, 22.1), (10.1, 20.8)], smooth=True)


def technological(pen: Pen) -> None:
    pen.gear(15.6, 15.7, 5.7, 7.75, 8, -20, 1.25, 1.6)


def anatomical(pen: Pen) -> None:
    pen.fill([(9.8, 11), (23, 11), (22.9, 12), (21.6, 12.9), (20.8, 14.2), (20.5, 19), (20.4, 20.6), (21.2, 22.1), (21.4, 24), (10, 24), (10, 22.1), (10.9, 21),
         (11, 14), (10.6, 12.9), (9.8, 12.1)])
    pen.fill([(17.6, 11.2), (18.9, 9.6), (20.0, 8.4), (20.0, 7.3), (20.8, 6.9), (22, 7.2), (22, 8.3), (21.1, 8.9), (20.2, 10), (19.6, 11.2)])


def chemistry(pen: Pen) -> None:
    pen.fill([(13.9, 6.6), (17.1, 6.6), (17.05, 11.5), (17.6, 13.9), (18.8, 16.5), (20.2, 19), (21, 21), (20.8, 22.6), (19.6, 23.3), (11.6, 23.3), (10.1, 22.5),
         (10, 21), (10.8, 18.8), (12.1, 16), (13.3, 13), (13.9, 11.3)])


def electrical(pen: Pen) -> None:
    pen.fill([(24.8, 7.6), (22.9, 12), (20.3, 16.2), (18.2, 20.2), (17, 20), (16.3, 17.7), (15.2, 16.8), (13.6, 18), (12, 20.1), (10.5, 22), (7.8, 24.8), (10, 20.4),
         (11.4, 17.9), (13, 15), (14.5, 12.3), (15.3, 11.5), (16.7, 12.1), (18.3, 14.0), (20.2, 12.3), (22.4, 10)])


def explosives(pen: Pen) -> None:
    pen.disc(16.05, 18.55, 5.85)
    pen.fill([(13.9, 11.9), (17.4, 11.9), (17.8, 14.2), (13.5, 14.2)])
    for q in np.linspace(0, 1, 14):
        x, y = (15.8 + 1.3 * q ** 1.6, 11.9 - 4.6 * q)
        pen.fill([(x - 0.33, y - 0.2), (x + 0.33, y - 0.2), (x + 0.33, y + 0.2), (x - 0.33, y + 0.2)], 165)
    pen.fill([(16.1, 6.4), (17.3, 5.8), (18.4, 6.3), (19.2, 7.1), (18.6, 8.1), (17.3, 8.2), (16.5, 7.7)], 165, smooth=True)


def mechanical(pen: Pen) -> None:
    pen.gear(13.1, 11.4, 3.15, 4.75, 8, -65, 0.62, 1.05)
    pen.gear(19.3, 17.8, 3.3, 4.85, 8, -5, 0.64, 1.0)


def smithy(pen: Pen) -> None:
    pen.fill([(9.0, 11), (18.8, 11), (19.4, 12), (25, 12), (24.4, 13.1), (22.6, 14.2), (20.2, 15.0), (18.6, 15.9), (17.4, 17), (17.3, 17.9), (17.9, 18.8), (20, 19.4),
         (20.1, 21), (10, 21), (10, 20), (12.1, 19.3), (13.1, 18.3), (13.1, 17.1), (12, 16.1), (10, 15.4), (8.1, 14.9), (8, 13), (8.0, 11.1)])


def therapeutics(pen: Pen) -> None:
    pen.line([(16, 9.0), (16, 24.6)], 0.85)
    pen.disc(16, 9.2, 0.8)
    y = np.linspace(13, 22.9, 60)
    amp = np.where(y < 19.2, 2.35, 1.6) * np.abs(np.sin(np.pi * np.where(y < 19.2, (y - 13) / 6.2, (y - 19.2) / 3.7)))
    for s in (1, -1):
        sg = np.where(y < 19.2, s, -s)
        pen.line(np.c_[16 + sg * amp, y], 1.05)
    w = [(16.4, 14.2), (16.9, 11.6), (17.9, 9.2), (20.4, 9.0), (22.4, 9.9), (24.9, 11), (24.8, 12.2), (24.0, 13.0), (21.4, 12.9), (19.4, 13.3), (17.8, 14.3)]
    pen.fill(w)
    pen.fill([(32 - a, b) for a, b in w])


SYMBOLS: dict[str, Symbol] = {
    "s_water": Symbol(water, (7.0, 7.0), (1.55, 1.0)),
    "s_nature": Symbol(nature, (7.2, 7.0), (1.6, 1.05)),
    "s_fire": Symbol(fire, (7.4, 7.2), (1.45, 0.95)),
    "s_divination": Symbol(divination, (7.4, 7.0), (1.6, 1.1)),
    "thieving_but": Symbol(thieving, (10.2, 9.6), (1.85, 1.2)),
    "gunsmithy_but": Symbol(gunsmithy, (9.3, 8.9), (2.2, 1.45)),
    "s_conveyance": Symbol(conveyance, (7.0, 7.1), (1.55, 1.0)),
    "s_air": Symbol(air, (7.3, 7.2), (1.55, 1.0)),
    "s_forc": Symbol(force, (7.0, 6.9), (1.55, 1.0)),
    "s_meta": Symbol(meta, (6.95, 6.95), (1.55, 1.0)),
    "s_morph": Symbol(morph, (7.35, 7.2), (1.55, 1.0)),
    "s_phantasm": Symbol(phantasm, (6.9, 6.9), (1.55, 1.0)),
    "s_earth": Symbol(earth, (6.9, 6.9), (1.55, 1.0)),
    "s_mental": Symbol(mental, (6.7, 6.9), (1.55, 1.0)),
    "s_evilnecro": Symbol(black_necromancy, (7.1, 6.9), (1.55, 1.0)),
    "s_goodnecro": Symbol(white_necromancy, (7.25, 7.05), (1.55, 1.0)),
    "s_summoning": Symbol(summoning, (6.9, 6.9), (1.55, 1.0)),
    "s_temporal": Symbol(temporal, (6.95, 6.95), (1.55, 1.0)),
    "combat_but": Symbol(combat, (9.9, 10.1), (1.95, 1.28)),
    "social_but": Symbol(social, (11.2, 9.5), (1.95, 1.28)),
    "technological_but": Symbol(technological, (9.7, 9.6), (1.95, 1.28)),
    "anatomical_but": Symbol(anatomical, (9.5, 9.0), (1.95, 1.28)),
    "chemistry_but": Symbol(chemistry, (9.4, 8.8), (1.95, 1.28)),
    "electrical_but": Symbol(electrical, (10.4, 8.9), (1.95, 1.28)),
    "explosives_but": Symbol(explosives, (9.6, 8.9), (1.95, 1.28)),
    "mechanical_but": Symbol(mechanical, (9.6, 8.9), (1.95, 1.28)),
    "smithy_but": Symbol(smithy, (9.6, 9.1), (1.95, 1.28)),
    "therapeutics_but": Symbol(therapeutics, (9.6, 9.0), (1.95, 1.28)),
}
