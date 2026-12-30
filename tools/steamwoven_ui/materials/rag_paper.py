"""ARC-UI-5793: the paper of the kit's maps, by rule: rag paper of the early 19th century as real sheets show it, new and matt (owner choice "V1", 2026-12-26).

A field of short fibres felted in every direction, the finer the stronger, over a loose cloud of thicker and thinner pulp, with little light from the side (bumps of 5 to 10 px read as leather); now and then
a dark hair or a speck of rag. No mould lines and no repeat. The maps 566, 626, 763, 764 and 806 were made with it by local scripts; no tool imports it. The reference photographs were only looked at; no pixel of them is used.

    light = 1 + 0.044 * grain(shape, seed)                       # multiply the paper's colour by it
    colour *= 1 - flecks(shape, seed)[..., None] * FLECK_TONE

numpy and scipy; the same shape and seed give the same field.
"""
from __future__ import annotations

import numpy as np
from scipy import ndimage as ndi

STRENGTH = 0.044                                 # the grain's share of the paper's light on the accepted map 626
FLECK_TONE = np.array([0.75, 0.9, 1.0])          # a hair darkens blue more than red: it is brown
FIBRES = ((3, 1.0, 1.0, 1.0), (7, 1.0, 0.8, 0.3), (16, 1.1, 0.55, 0.04))   # length and width in px, weight, share of the places a fibre starts at
ANGLES = 14
LIE = 0.25                                       # how much more fibres lie along the sheet than across
TOOTH, CLOUD, OVERALL = 0.35, 0.28, 1.15         # the light from the upper left, the pulp's thickness, the whole


def fibre(rng: np.random.Generator, length: float, angle: float, width: float) -> np.ndarray:
    """One softly bent fibre, of unit energy."""
    reach = int(length / 2 + 3)
    y, x = np.mgrid[-reach:reach + 1, -reach:reach + 1].astype(float)
    along = x * np.cos(angle) + y * np.sin(angle)
    across = -x * np.sin(angle) + y * np.cos(angle) + rng.uniform(-1, 1) * along * along / length * 0.9
    line = np.clip(width / 2 + 0.5 - np.abs(across), 0, 1) * np.clip(length / 2 + 0.5 - np.abs(along), 0, 1)
    line = ndi.gaussian_filter(line, 0.5)                                                      # a fibre exactly along the pixels would draw a comb
    return line / np.sqrt((line ** 2).sum())


def _laid(field: np.ndarray, kernel: np.ndarray) -> np.ndarray:
    whole = np.zeros(field.shape)
    reach = kernel.shape[0] // 2
    whole[:2 * reach + 1, :2 * reach + 1] = kernel
    return np.fft.rfft2(field) * np.fft.rfft2(np.roll(whole, (-reach, -reach), (0, 1)))


def felt(shape: tuple[int, int], rng: np.random.Generator) -> np.ndarray:
    total = 0
    for length, width, weight, share in FIBRES:
        for step in range(ANGLES):
            angle = np.pi * (step + rng.random()) / ANGLES
            starts = rng.normal(size=shape) * (rng.random(shape) < share) / np.sqrt(share)
            total = total + weight * (1 + LIE * np.cos(2 * angle)) * _laid(starts, fibre(rng, length * rng.uniform(0.7, 1.3), angle, width))
    field = np.fft.irfft2(total, shape)
    return field / field.std()


def grain(shape: tuple[int, int], seed: int) -> np.ndarray:
    """The paper's light and dark, about 1 for one standard step."""
    rng = np.random.default_rng(seed)
    field = felt(shape, rng)
    side = np.gradient(field, axis=0) * 0.75 + np.gradient(field, axis=1) * 0.66

    def pulp(size: tuple[int, int]) -> np.ndarray:
        cloud = ndi.gaussian_filter(rng.normal(size=shape), size)
        return cloud / cloud.std()

    return (field * 0.85 + TOOTH * side / side.std() + CLOUD * (0.6 * pulp((5, 9)) + 0.7 * pulp((11, 18)))) * OVERALL


def flecks(shape: tuple[int, int], seed: int, hairs: int = 230, specks: int = 520) -> np.ndarray:
    """Dark hairs and specks of rag: the share (0..1) by which each pixel is darker."""
    rng = np.random.default_rng(seed + 1)
    out = np.zeros(shape)
    for _ in range(hairs):
        steps = rng.integers(10, 34)
        turn = rng.uniform(0, 2 * np.pi) + np.cumsum(rng.normal(0, 0.07, steps) + rng.normal(0, 0.05))
        y = rng.uniform(5, shape[0] - 5) + np.cumsum(np.sin(turn)) * 0.6
        x = rng.uniform(5, shape[1] - 5) + np.cumsum(np.cos(turn)) * 0.6
        dark = rng.uniform(0.10, 0.30)
        inside = (y > 1) & (y < shape[0] - 2) & (x > 1) & (x < shape[1] - 2)
        y, x = y[inside], x[inside]
        row, column = y.astype(int), x.astype(int)
        fy, fx = y - row, x - column
        for down, right, share in ((0, 0, (1 - fy) * (1 - fx)), (0, 1, (1 - fy) * fx), (1, 0, fy * (1 - fx)), (1, 1, fy * fx)):
            np.maximum.at(out, (row + down, column + right), share * dark)
    for _ in range(specks):
        row, column = rng.integers(3, shape[0] - 3), rng.integers(3, shape[1] - 3)
        radius = rng.choice((0.6, 0.9, 1.3), p=(0.55, 0.35, 0.1))
        spot = np.clip(radius + 0.5 - np.hypot(*np.mgrid[-2:3, -2:3]), 0, 1) * rng.uniform(0.12, 0.4)
        near = np.s_[row - 2:row + 3, column - 2:column + 3]
        out[near] = np.maximum(out[near], spot)
    return out
