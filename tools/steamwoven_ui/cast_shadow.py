"""The cast shadow of a thing that lies on the desk, as the original paints it: light from the upper left, the shadow down and right (ARC-UI-2931, ARC-UI-5833). Used by `reading_backdrop.py`,
`logbook_backdrop.py` and `sheet_backdrop.py`; needs numpy, scipy and Pillow (the private venv of `schematic.py`)."""
from __future__ import annotations

from dataclasses import dataclass

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi


@dataclass(frozen=True)
class Shadow:
    """The original's cast shadow: the outline moved along (dx, dy) and everything it sweeps, or an own polygon (units of the art); how dark (0..1) and how soft (units)."""
    dark: float
    soft: float
    move: tuple[float, float] = (0.0, 0.0)
    polygon: tuple[tuple[float, float], ...] = ()


# The open book's shadow in the logbook and in the reading window (window units, the same in arts 260 and 477 over the bare plank, `plank.py`): a narrow strip at the cover's lower left and
# upper right corner that widens in a curve to 17 units right of the cover and 21 below it. ARC-UI-5833.
BOOK_OUTLINE = ((174, 372), (175, 378.5), (180, 380.6), (200, 381.8), (208, 382.6), (213, 384.5), (221, 389), (232, 395), (238, 398), (244, 398.9), (750.5, 398.9), (750.5, 96), (749.5, 89), (747, 81),
                (742, 67), (739, 60), (737.7, 54), (737.2, 32), (736, 28), (732, 27))


def book_outline(left: float) -> tuple[tuple[float, float], ...]:
    """The outline for an art whose left edge stands at window x `left`."""
    return tuple((x - left, y) for x, y in BOOK_OUTLINE)


def polygon_cover(polygon, scale: float, shape: tuple[int, int]) -> np.ndarray:
    """The coverage of a polygon, anti-aliased by drawing it four times as large."""
    picture = Image.new("L", (shape[1] * 4, shape[0] * 4))
    ImageDraw.Draw(picture).polygon([(x * scale * 4, y * scale * 4) for x, y in polygon], fill=255)
    return np.asarray(picture.resize((shape[1], shape[0]), Image.BOX), float) / 255


def shadow_of(cover: np.ndarray, shadows: tuple[Shadow, ...], scale: float) -> np.ndarray:
    """How dark (0..1) the shadows make the desk; the darkest of them counts at each place."""
    out = np.zeros(cover.shape)
    for shadow in shadows:
        if shadow.polygon:
            cast = polygon_cover(shadow.polygon, scale, cover.shape)
        else:
            steps = max(1, int(np.ceil(max(abs(v) for v in shadow.move) * scale / 2)))
            cast = np.zeros(cover.shape)
            for i in range(steps + 1):
                dx, dy = (round(v * scale * i / steps) for v in shadow.move)
                cast[max(dy, 0):, max(dx, 0):] = np.maximum(cast[max(dy, 0):, max(dx, 0):], cover[:cover.shape[0] - dy, :cover.shape[1] - dx])
        out = np.maximum(out, shadow.dark * ndi.gaussian_filter(cast, shadow.soft * scale, mode="nearest"))
    return out
