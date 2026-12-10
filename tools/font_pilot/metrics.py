"""Measures of a text face (ARC-UI-4246): pure numpy, no file access, used on synthetic masks by the tests.

Every face is reduced to the same thing: per character a coverage mask on a common fine grid (`SUPER` cells per original
pixel), with the pen at column `pad` and the baseline at row `baseline`, and an advance in original pixels.
"""
from __future__ import annotations

from dataclasses import dataclass

import numpy as np

SUPER = 32  # grid cells per original pixel
THRESHOLD = 0.5
BASELINE_LETTERS = "ABDEFHIKLMNPRTXhiklmnrxz"  # flat feet: no descender, no round overshoot
XHEIGHT_LETTERS = "mnruvwxz"
CAP_LETTERS = "BDEFHIKLMNPRT"
STEM_LETTERS = "hilmnu"  # straight sides: an evenly spaced face gives these pairs nearly equal gaps


@dataclass(frozen=True)
class Glyph:
    mask: np.ndarray  # bool, rows x columns
    pad: int  # column of the pen position
    baseline: int  # row of the baseline


def make_glyph(coverage: np.ndarray, pad: int, baseline: int) -> Glyph:
    return Glyph(coverage >= THRESHOLD, pad, baseline)


def edges(glyph: Glyph, rows: tuple[float, float] | None = None) -> tuple[float, float, float, float] | None:
    """(left, right, top, bottom) of the ink in original pixels, from the pen and the baseline (up is negative).
    `rows` limits the search to a band given in original pixels from the baseline."""
    mask = glyph.mask
    first = 0
    if rows is not None:
        first = max(0, glyph.baseline + int(round(rows[0] * SUPER)))
        mask = mask[first:max(first, glyph.baseline + int(round(rows[1] * SUPER)))]
    ys, xs = np.nonzero(mask)
    if not len(xs):
        return None
    return ((xs.min() - glyph.pad) / SUPER, (xs.max() + 1 - glyph.pad) / SUPER,
            (ys.min() + first - glyph.baseline) / SUPER, (ys.max() + 1 + first - glyph.baseline) / SUPER)


def spread(values: list[float]) -> tuple[float, float]:
    """(max - min, standard deviation); zeros for fewer than two values."""
    if len(values) < 2:
        return 0.0, 0.0
    array = np.asarray(values, dtype=float)
    return float(array.max() - array.min()), float(array.std())


def x_height(glyphs: dict[str, Glyph]) -> float:
    tops = [-found[2] for letter in XHEIGHT_LETTERS if letter in glyphs and (found := edges(glyphs[letter]))]
    return float(np.median(tops)) if tops else 0.0


def pair_gap(left: Glyph, right: Glyph, advance: float, band: tuple[float, float]) -> float | None:
    """White space between two glyphs inside a horizontal band (serifs lie outside it)."""
    a, b = edges(left, band), edges(right, band)
    return None if a is None or b is None else advance - a[1] + b[0]


def gap_band(height: float) -> tuple[float, float]:
    return -0.7 * height, -0.3 * height


@dataclass(frozen=True)
class Report:
    baseline_range: float
    baseline_sd: float
    xtop_range: float
    xtop_sd: float
    cap_range: float
    cap_sd: float
    gap_range: float
    gap_sd: float
    x_height: float


def measure(glyphs: dict[str, Glyph], advance) -> Report:
    """`advance(a, b)` is the pen step from character a to a following b, in original pixels."""
    def values(letters: str, index: int) -> list[float]:
        return [found[index] for letter in letters if letter in glyphs and (found := edges(glyphs[letter]))]

    height = x_height(glyphs)
    band = gap_band(height)
    gaps = [gap for a in STEM_LETTERS for b in STEM_LETTERS if a in glyphs and b in glyphs
            and (gap := pair_gap(glyphs[a], glyphs[b], advance(a, b), band)) is not None]
    return Report(*spread(values(BASELINE_LETTERS, 3)), *spread(values(XHEIGHT_LETTERS, 2)),
                  *spread(values(CAP_LETTERS, 2)), *spread(gaps), height)


def gap_error(glyphs: dict[str, Glyph], advance, reference: dict[str, Glyph], reference_advance, text: str) -> float:
    """Root mean square difference, over the letter pairs of `text`, between a face's gaps and the reference's."""
    band = gap_band(x_height(reference))
    squares = []
    for a, b in zip(text, text[1:]):
        if not (a.isalpha() and b.isalpha() and a in glyphs and b in glyphs and a in reference and b in reference):
            continue
        mine = pair_gap(glyphs[a], glyphs[b], advance(a, b), band)
        theirs = pair_gap(reference[a], reference[b], reference_advance(a, b), band)
        if mine is not None and theirs is not None:
            squares.append((mine - theirs) ** 2)
    return float(np.sqrt(np.mean(squares))) if squares else 0.0


def wrap(text: str, width: float, advance_of) -> list[str]:
    """Greedy word wrap with per-character advances; a single word wider than the line stays on its own line."""
    lines: list[str] = []
    line = ""
    for word in text.split():
        candidate = f"{line} {word}" if line else word
        if line and sum(advance_of(ch) for ch in candidate) > width:
            lines.append(line)
            line = word
        else:
            line = candidate
    if line:
        lines.append(line)
    return lines


def fit_size(original_width: float, candidate_width_per_unit: float) -> float:
    """The em size (original pixels) at which the candidate sets the corpus as wide as the original does."""
    if original_width <= 0 or candidate_width_per_unit <= 0:
        raise ValueError("widths must be positive")
    return original_width / candidate_width_per_unit
