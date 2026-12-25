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


# The shadow that the open book's block of pages casts on the cover's lower and right flap (units from the cover's upper left corner, the same in arts 260, 261 and 477): it starts at the pages' lower left and upper right corner
# and widens over the flap. ARC-UI-5838.
PAGES = (12.6, 12.0, 552.6, 343.9)               # the block of pages in the cover
COVER = (561.0, 355.0)
PAGES_OUTLINE = ((15, 343), (15.6, 346.5), (17.5, 348), (20.5, 349.5), (26, 351.3), (31, 353), (34.5, 356), (562, 356), (562, 29.5), (559, 26), (556.6, 21.5), (555.2, 17), (552, 14.5), (552, 343))
PAGES_LIGHT = 0.33                               # of the cloth's own light is left in it (0.36, 0.32 and 0.32 in the three arts)
PAGES_SOFT = 0.35                                # units: the edge
LIT_CLOTH = (3.0, 40.0, 10.0, 330.0)             # the left flap: cloth with no shadow on it
FLAPS = ((60, 225), (330, 540), (60, 335))       # where the light across the lower flap (columns, twice) and across the right one (rows) is measured
FLAP_REACH = 0.3                                 # units: how softly that light is taken


def pages_shade(picture: np.ndarray, corner: tuple[float, float], scale: float) -> np.ndarray:
    """The light (0..1) the pages leave on the cover of an open book, `corner` its upper left corner in the picture (units). The picture's own weaker shadow is taken into account: across each flap the cloth comes to `PAGES_LIGHT` of the
    lit cloth, whatever its light was, and is never made brighter; its weave keeps its contrast."""
    height, width = picture.shape[:2]
    luma = picture[..., :3] @ np.array([0.299, 0.587, 0.114])
    x0, y0 = (round(v * scale) for v in corner)
    size = (round(COVER[1] * scale), round(COVER[0] * scale))
    view = luma[y0:y0 + size[0], x0:x0 + size[1]]

    def cut(left: float, right: float, top: float, bottom: float) -> np.ndarray:
        return view[round(top * scale):round(bottom * scale), round(left * scale):round(right * scale)]

    want = PAGES_LIGHT * cut(LIT_CLOTH[0], LIT_CLOTH[2], LIT_CLOTH[1], LIT_CLOTH[3]).mean()
    down = np.mean([cut(a, b, 0, COVER[1] + 1).mean(1) for a, b in FLAPS[:2]], 0)
    across = cut(0, COVER[0] + 1, *FLAPS[2]).mean(0)
    rows, columns = (np.clip(want / np.maximum(ndi.gaussian_filter1d(line, FLAP_REACH * scale, mode="nearest"), 1e-6), 0, 1) for line in (down, across))
    yy, xx = ((np.arange(n) + 0.5) / scale for n in size)
    beside = np.clip((xx[None, :] - PAGES[2]) / (COVER[0] - PAGES[2]) - (yy[:, None] - PAGES[3]) / (COVER[1] - PAGES[3]) + 0.5, 0, 1)      # 1 on the right flap, 0 on the lower one, mixed at the corner
    left = rows[:, None] * (1 - beside) + columns[None, :] * beside
    cast = ndi.gaussian_filter(polygon_cover(PAGES_OUTLINE, scale, size), PAGES_SOFT * scale, mode="nearest")
    cloth = 1 - np.clip((PAGES[2] - xx) * scale + 0.5, 0, 1)[None, :] * np.clip((PAGES[3] - yy) * scale + 0.5, 0, 1)[:, None]
    out = np.ones((height, width))
    out[y0:y0 + size[0], x0:x0 + size[1]] = 1 - (1 - left) * cast * cloth
    return out
