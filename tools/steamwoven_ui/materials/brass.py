#!/usr/bin/env python3
"""The kit's common brass surface (ARC-UI-2934, owner 2026-12-25; TRD SWI-KIT-9): the wear every brass part shares, laid over a part's own form, light and tone.

    from tools.steamwoven_ui.materials import brass
    picture = brass.worn(picture, cover, at=(x, y))      # float RGB, 3.6 px a unit; cover 0..1: where the brass is; at: the picture's corner, px
    python3 -B tools/steamwoven_ui/materials/brass.py self-test

The measure is the brass the owner accepted: the bracket of `backdrop.mapmain` and the frame of `hardware.trap_rot`. The wear is made by rule, so no picture is needed: a soft unevenness of the metal, a fine
grain, small dark spots and fine scratches with a lit lip. It multiplies the light, so form and colour stay the part's own, and over any place of about `KEEP` px the part keeps its mean colour. An edge that
faces up or left gets a crisp, slightly broken light line (SWI-KIT-8). Parts of one window that meet give the same `at` origin, and the wear runs through. Same inputs give the same bytes.
Run with the private venv of `schematic.py` (numpy, scipy, Pillow).
"""
from __future__ import annotations

import sys
from functools import lru_cache

import numpy as np
from scipy import ndimage as ndi

LUMA = np.array([0.299, 0.587, 0.114])
TILE = 1440                                      # px: the wear repeats after this much (two units of a window lie 2 or 4 tiles apart)
SEED = 2934
BANDS = ((0.5, 0.016), (1.1, 0.052), (2.2, 0.062), (4.5, 0.062), (9.0, 0.076))     # softness in px, share of the light: near the bracket's own unevenness on each scale
SPOTS = (4200, (0.6, 1.8), (0.10, 0.36))         # how many on a tile, radius in px, depth
SCRATCHES = (9000, (4.0, 17.0), (0.05, 0.20))    # how many on a tile, length in px, depth
KEEP = 22.0                                      # px: over such a place the mean colour stays
HUE = (6.0, (0.012, 0.0, -0.050))                 # softness in px, share a colour: redder and paler patches of the metal
WIDTH = (4.5, 0.34, 0.78)                        # px; the strength of the wear on a trim two units wide and on a wide plate: a thin line with all of it looks speckled
EDGE = (1.2, 0.50)                               # px, share of the light: the lit line of an upper or left edge


def _noise(rng: np.random.Generator, soft: float) -> np.ndarray:
    field = ndi.gaussian_filter(rng.standard_normal((TILE, TILE)), soft, mode="wrap")
    return field / field.std()


@lru_cache(maxsize=1)
def wear() -> np.ndarray:
    """The tile of the wear: a factor on the light, about 1."""
    rng = np.random.default_rng(SEED)
    out = sum(share * _noise(rng, soft) for soft, share in BANDS)
    marks = np.zeros((TILE, TILE))
    number, radii, depths = SPOTS
    for x, y, r, d, long in zip(rng.uniform(0, TILE, number), rng.uniform(0, TILE, number), rng.uniform(*radii, number), rng.uniform(*depths, number), rng.uniform(1.0, 1.8, number)):
        near = int(r * long * 3) + 2
        rows, columns = np.arange(int(y) - near, int(y) + near + 1), np.arange(int(x) - near, int(x) + near + 1)
        spot = d * np.exp(-0.5 * (((columns[None] - x) / (r * long)) ** 2 + ((rows[:, None] - y) / r) ** 2) ** 1.5)
        place = np.ix_(rows % TILE, columns % TILE)
        marks[place] = np.minimum(marks[place], -spot)
    lines = np.zeros((TILE, TILE))
    number, lengths, depths = SCRATCHES
    for x, y, length, d, turn, bend in zip(rng.uniform(0, TILE, number), rng.uniform(0, TILE, number), rng.uniform(*lengths, number), rng.uniform(*depths, number),
                                           rng.uniform(0, np.pi, number), rng.normal(0, 0.03, number)):
        along = np.arange(0, length, 0.5)
        way = turn + bend * along
        px, py = x + np.cumsum(np.cos(way)) * 0.5, y + np.cumsum(np.sin(way)) * 0.5
        fade = d * np.clip(np.sin(np.pi * (along + 0.25) / length), 0, 1) ** 0.7
        np.maximum.at(lines, (np.floor(py).astype(int) % TILE, np.floor(px).astype(int) % TILE), fade)
    lines = ndi.gaussian_filter(lines, 0.55, mode="wrap") * 1.6
    lip = np.roll(lines, (1, 1), (0, 1))         # light from the upper left: a groove's far lip is lit
    return 1.0 + out + marks - lines + 1.1 * lip


@lru_cache(maxsize=1)
def patches() -> np.ndarray:
    return _noise(np.random.default_rng(SEED + 1), HUE[0])


def _placed(tile: np.ndarray, shape: tuple[int, int], at: tuple[int, int]) -> np.ndarray:
    return tile[np.ix_((np.arange(shape[0]) + at[1]) % TILE, (np.arange(shape[1]) + at[0]) % TILE)]


def field(shape: tuple[int, int], at: tuple[int, int] = (0, 0)) -> np.ndarray:
    return _placed(wear(), shape, at)


def lit_edge(cover: np.ndarray) -> np.ndarray:
    """0..1 along the edges of the brass that face up or left."""
    soft = ndi.gaussian_filter(cover, 0.5)
    return np.clip(1.6 * (soft - ndi.shift(soft, (EDGE[0], EDGE[0]), order=1, mode="nearest")), 0, 1)


def worn(image: np.ndarray, cover: np.ndarray, at: tuple[int, int] = (0, 0), strength: float = 1.0, edge: float = 1.0) -> np.ndarray:
    """The picture with the common wear on its brass."""
    cover = np.clip(np.asarray(cover, float), 0, 1)
    wide = np.clip((ndi.gaussian_filter(cover, WIDTH[0]) - 0.55) / 0.40, 0, 1)
    strength = strength * (WIDTH[1] + (WIDTH[2] - WIDTH[1]) * wide)
    surface = 1 + (field(cover.shape, at) - 1) * strength
    colour = 1 + (_placed(patches(), cover.shape, at) * strength)[..., None] * np.array(HUE[1])
    out = image * (1 + (surface[..., None] * colour - 1) * cover[..., None])
    out = out * (1 + edge * EDGE[1] * lit_edge(cover) * cover * np.clip(1 + 6 * (surface - 1), 0.2, 1.8))[..., None]
    weight = ndi.gaussian_filter(cover, KEEP) + 1e-6
    before, after = (np.dstack([ndi.gaussian_filter(picture[..., c] * cover, KEEP) for c in range(3)]) / weight[..., None] for picture in (image, out))
    share = np.clip((before + 1) / (after + 1), 0.8, 1.25)
    return np.clip(out * (1 + (share - 1) * cover[..., None]), 0, 255)


def self_test() -> int:
    rows, columns = np.mgrid[:200, :300]
    flat = np.full((200, 300, 3), (150.0, 112.0, 55.0))
    cover = ((columns > 40) & (columns < 260) & (rows > 40) & (rows < 160)).astype(float)
    done = worn(flat, cover)
    inside = cover > 0
    if not np.array_equal(done[~inside], flat[~inside]) or abs(done[inside].mean(0) - flat[inside].mean(0)).max() > 1.0 or not 0.03 < (done[inside] @ LUMA).std() / (flat[0, 0] @ LUMA) < 0.15:
        print("BRASS SELF-TEST FAIL")
        return 1
    print("BRASS SELF-TEST PASS")
    return 0


if __name__ == "__main__":
    sys.exit(self_test() if sys.argv[1:] == ["self-test"] else print(__doc__.split("\n\n")[1]) or 2)
