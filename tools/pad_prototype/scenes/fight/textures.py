"""The two pictures of our own beside this file: `wear.png` (the worn finish, 256 units, repeats) and `coals.png` (one cell of the style 30).

Drawn from seeded noise alone; no picture is a source. Needs Pillow, NumPy and SciPy. Usage: python3 tools/pad_prototype/scenes/fight/textures.py [OUT FOLDER]
"""
from __future__ import annotations

from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

SEED, SIZE = 7030, 512


def _noise(rng: np.random.Generator, across: int, down: int) -> np.ndarray:
    """Noise that repeats: a ring of random values, blown up."""
    values = np.pad(rng.normal(size=(down, across)), 4, mode="wrap")
    big = ndimage.zoom(values, (SIZE / down, SIZE / across), order=3)
    y, x = round(4 * SIZE / down), round(4 * SIZE / across)
    return big[y:y + SIZE, x:x + SIZE]


def wear(rng: np.random.Generator) -> Image.Image:
    rough = sum(_noise(rng, round(256 * .16 * 2 ** o), round(256 * .26 * 2 ** o)) * .5 ** o for o in range(3))
    rough = (rough - rough.mean()) / rough.std()
    alpha = np.clip(3.4 * (.5 + .125 * rough) - 1.05, 0, 1)
    return Image.fromarray(np.dstack([np.full((SIZE, SIZE, 3), 255), alpha * 255]).astype("uint8"), "RGBA")


def coals(rng: np.random.Generator) -> Image.Image:
    picture = Image.new("RGBA", (960, 480))  # one cell of 80 x 40 units, drawn at three times its 4 pixels a unit
    draw = ImageDraw.Draw(picture)
    for _ in range(52):
        p, q = rng.random(2)
        u, v = (p + q - 1) * 40, (p - q) * 20
        if rng.random() > .24 and abs(u) / 40 + abs(v) / 20 < .72:
            continue
        x, y, rx, ry = (u + 40) * 12, (v + 20) * 12, (.45 + rng.random() * 1.45) * 12, (.4 + rng.random() * .68) * 12
        colour = (255, 207, 118) if rng.random() > .72 else (255, 106, 53)
        draw.ellipse([x - rx, y - ry, x + rx, y + ry], fill=colour + (int(255 * (.4 + .55 * rng.random())),))
    return picture.resize((320, 160), Image.LANCZOS)


if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).parent
    source = np.random.default_rng(SEED)
    wear(source).save(out / "wear.png")
    coals(source).save(out / "coals.png")
