"""ARC-UI-5921: the sky of the top strip's clock window as one Victorian fresco: the day strip (art 207) and the eight night pieces with the moon (arts 208 to 215) without a visible join.

    python3 -B tools/steamwoven_ui/strips/clock_fresco.py --out DIR [--local-root DIR] [--check]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). The game shows day | night | day in a circle, so there are two joins. Both are painted, not levelled:

- the owner's day picture (variant B2, 2026-12-25) stays as it is, but for the outer EDGE units at each end;
- the night and both joins are one Codex picture (batch ARC-UI-5921-night, `night`): its row 1 runs from the evening over the join to the hills behind the house, its row 2 from there over the
  other join to the morning. Where the picture meets the day, the change runs along the line on which the two differ least, a few units inside the day, never on the join;
- sky: its slow colour is the original's own, one course through the night and both joins into the day picture's colour; the plaster grain is the day's;
- hills, house and stars: the picture's figures, their slow colour the original's;
- moons: the second picture of the batch (`moons`), each disc laid on the original's by the best match, its slow light and colour the original's. The ground is the same picture for all eight.

`--check` measures the joins at the three window sizes (`steps`): one shift of light or colour over the join, and the mean change over it against the usual change between the columns beside it.
It measures the cuts between the masters only; the lines inside the day and the night on which the painted pictures meet are judged by eye.
Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.shared import fit  # noqa: E402

K = 10                                                 # working px of a unit
DAY, NIGHT, HIGH = 384, 128, 29                        # units
DAY_SIZE, NIGHT_SIZE = (1380, 102), (462, 102)         # px of the kit's masters
EDGE = 34                                              # units of the day at each end that may change
LUMA = np.array([0.299, 0.587, 0.114])
INPUTS = {                                             # local pictures this rule was measured on
    "day": ("archive/ARC-UI-5835/master/fresco-full.png", "325a63d9e2bdf2c7405cd67927cb535dfa0630e15a69345ac791875dd68e8def"),
    "day_master": ("archive/ARC-UI-5835/master/day-strip-b2.png", "c0901d3cf2626cc2ead71eaf55383038801e57c84519348d6bba6c5535674cf6"),
    "night": ("outbox/ARC-UI-5921-night/night.png", "b1924ee7a9e0d859a9a694a77b514baa8a94a2344a1ca28efd28489f83c9eede"),
    "moons": ("outbox/ARC-UI-5921-night/moons.png", "8acb4632dca20ffa426f3b1a71fb355a0d9394ab783283c12479d6155d2a9b53"),
    "crescents": ("outbox/ARC-UI-5921-crescents/crescents.png", "375ce124cbb7e103bd67d8d3bce572c300dba4b377c7325cf2f0ec821677f8c3"),
}
ROWS = ((-72, 72), (48, 192))                          # units of the picture's rows, 0 is the start of the night
ROW_AT, ROW_SIZE = (48, 40, 327), (1440, 290)          # px: left, top, step
CUTS = ((-14.0, -3.0), (140.5, 154.0))                 # units: where the night picture meets the day
CELL, MOON_K = (384, 512), 14                          # px of a moon's cell, px of a unit in it
MOON_AT = (65, 65, 65, 65, 62.3, 65.3, 55.5)           # units: the middle of the cell on the piece
HORN = 16.0                                            # px of a cell: how far past its middle the lower horn of a crescent reaches (the original's)
GRAIN = 75.0                                           # the light whose grain the night sky gets
NOSE = (167, 256, 17)                                  # px of a cell: the tip of the painted nose and how much further the original's reaches
JAW = ((-1.0, None), (0.6, None), (2.4, -3.4), (4.0, -3.5), (5.0, -3.3), (6.0, -2.6), (6.6, -1.8), (7.2, -0.5), (7.8, 0.6), (8.4, 1.0), (9.0, 0.9), (9.8, None))
"""Units from the middle of the disc: rows of the waning crescent below the nose and where the original's inner edge stands (None: the painted one). The outer edge stays the circle."""
HILLS = ((9, 0), (12, 1.2), (16, 1.2), (18, 0.6), (21, 0.4), (22.5, 0), (109, 0), (112, -1.3), (114, -0.8), (122, -0.9), (125, 0))
"""Units of the night: how much higher the original's outline stands than the painted one."""
ROOF = (23, 46, 17, 26)                                # units: left, right, top, bottom of the house's roofs
WINDOWS = {"2560x1440": 2.4, "1920x1080": 1.8, "1024x768": 1.28}


class FrescoError(Exception):
    pass


def resized(a: np.ndarray, size: tuple[int, int], how=Image.BICUBIC, box=None) -> np.ndarray:
    planes = a[..., None] if a.ndim == 2 else a
    out = np.dstack([np.asarray(Image.fromarray(planes[..., c].astype(np.float32), "F").resize(size, how, box=box), float) for c in range(planes.shape[2])])
    return out[..., 0] if a.ndim == 2 else out


def soft(a: np.ndarray, sigma) -> np.ndarray:
    return ndi.gaussian_filter(a, sigma, mode="nearest") if a.ndim == 2 else np.dstack([ndi.gaussian_filter(a[..., c], sigma, mode="nearest") for c in range(a.shape[2])])


def smooth(x: np.ndarray, a: float, b: float) -> np.ndarray:
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def cheapest(cost: np.ndarray) -> np.ndarray:
    """For each row the column of the cheapest path from top to bottom, at most two columns a row."""
    total = cost.copy()
    for y in range(1, len(total)):
        wide = np.pad(total[y - 1], 2, constant_values=1e18)
        total[y] += np.min([wide[k:k + total.shape[1]] for k in range(5)], axis=0)
    path = np.zeros(len(total), int)
    path[-1] = total[-1].argmin()
    for y in range(len(total) - 2, -1, -1):
        low = max(0, path[y + 1] - 2)
        path[y] = low + total[y, low:path[y + 1] + 3].argmin()
    return path


def joined(left: np.ndarray, right: np.ndarray, first: int, last: int, width: float = 6.0) -> np.ndarray:
    """`left` up to the line between the columns `first` and `last` on which the two differ least, `right` from it on."""
    cost = soft(((left - right)[:, first:last] ** 2).sum(-1), 2) + 1
    path = cheapest(cost) + first
    share = np.clip((np.arange(left.shape[1])[None] - path[:, None]) / width + 0.5, 0, 1)[..., None]
    return left * (1 - share) + right * share


def sky_share(picture: np.ndarray, reach: float = 24.0) -> np.ndarray:
    """1 in the sky, 0 in hills, house and stars: what is close to its column's own sky colour and hangs together with the upper edge."""
    fine = soft(picture, 1.5)
    top = np.stack([ndi.percentile_filter(ndi.median_filter(fine[8:90, :, c].mean(0), 5), 25, size=161, mode="nearest") for c in range(3)], -1)
    top = soft(top[None], (0, 25))
    light = np.maximum(top @ LUMA, 8)
    away = np.sqrt(((fine - top) ** 2).sum(-1))
    near = away < np.clip(reach + 0.18 * light, reach, 60)
    near = ndi.binary_opening(np.pad(near, 12, mode="edge"), iterations=2)[12:-12, 12:-12]
    names, _ = ndi.label(near)
    sizes = np.bincount(names.ravel())
    keep = [n for n in np.unique(names[:40]) if n and sizes[n] > 4000]
    sky = np.isin(names, keep)
    sky = ndi.binary_erosion(np.pad(sky, 4, mode="edge"), iterations=1)[4:-4, 4:-4]
    return ndi.gaussian_filter(sky.astype(float), 1.0, mode="nearest")


def slow_match(picture: np.ndarray, original: np.ndarray, weight: np.ndarray, sigma) -> np.ndarray:
    """`picture` with the original's slow colour, read and changed only where `weight` is."""
    size = (original.shape[1], original.shape[0])
    w = resized(weight, size, Image.BOX)
    w = np.where(w > 0.5, w, 0)
    miss = (original - resized(picture, size, Image.BOX)) * w[..., None]
    miss = soft(miss, sigma) / np.maximum(soft(w, sigma), 0.05)[..., None]
    return picture + resized(miss, (picture.shape[1], picture.shape[0]))


def plaster(shape: tuple[int, int], light: np.ndarray) -> np.ndarray:
    """The day sky's grain: slow washes and a fine relief lit from the upper left."""
    dice = np.random.default_rng(5921)

    def noise(sigma):
        v = ndi.gaussian_filter(dice.standard_normal(shape), sigma, mode="wrap")
        return v / v.std()
    wash = 0.030 * noise((26, 45)) + 0.022 * noise((9, 13))
    body = noise(2.2) + 0.7 * noise(1.1)
    relief = body - ndi.shift(body, (1.6, 1.6), order=1, mode="wrap")
    return light * wash + relief * np.sqrt(light / 140) * 4.2


def cracks(shape: tuple[int, int], starts) -> np.ndarray:
    """Hairline cracks from the upper edge, each with one short branch, as in the day."""
    page = Image.new("L", (shape[1] * 2, shape[0] * 2), 0)
    pen = ImageDraw.Draw(page)
    dice = np.random.default_rng(1870)
    for x, count in starts:
        y, way, line = 0.0, 1.4, [(x * 2, 0)]
        for step in range(count):
            way += dice.normal(0, 0.33) + 0.12 * (1.4 - way)
            x, y = x + 9 * np.cos(way), y + 9 * np.sin(way)
            line.append((x * 2, y * 2))
            if step == count // 2:
                a, b, turn, branch = x, y, way + dice.choice((-1, 1)) * 0.9, [(x * 2, y * 2)]
                for _ in range(5):
                    turn += dice.normal(0, 0.3)
                    a, b = a + 8 * np.cos(turn), b + 8 * np.sin(turn)
                    branch.append((a * 2, b * 2))
                pen.line(branch, fill=120, width=2)
        pen.line(line, fill=200, width=3)
    return np.asarray(page.resize((shape[1], shape[0]), Image.BOX)).astype(float) / 255


def panorama(day: np.ndarray, night: np.ndarray, art_day: np.ndarray, art_night: np.ndarray) -> np.ndarray:
    """The whole circle at K px a unit, the day first. The day's own px stay outside its EDGE units."""
    near = 72
    rows = [resized(night[ROW_AT[1] + ROW_AT[2] * i + 2:ROW_AT[1] + ROW_AT[2] * i + 288, ROW_AT[0] + 2:ROW_AT[0] + ROW_SIZE[0] - 2], ROW_SIZE) for i in range(2)]
    original = np.hstack([art_day[:, -near:], art_night, art_day[:, :near]])
    wide = (near * 2 + NIGHT) * K
    units = (np.arange(wide) + 0.5) / K - near
    old = np.hstack([day[:, -near * K:], np.zeros((HIGH * K, NIGHT * K, 3)), day[:, :near * K]])

    # one picture of the two rows: only hills meet between them
    a, b = np.zeros((HIGH * K, wide, 3)), np.zeros((HIGH * K, wide, 3))
    a[:, :ROW_SIZE[0]], b[:, (ROWS[1][0] + near) * K:(ROWS[1][0] + near) * K + ROW_SIZE[0]] = rows
    new = joined(a, b, (ROWS[1][0] + near) * K + 10, (ROWS[0][1] + near) * K - 10)

    new = outline(new, units)
    share = sky_share(new)
    figures = 1 - share
    old_share = np.hstack([sky_share(day[:, -near * K:]), np.ones((HIGH * K, NIGHT * K)), sky_share(day[:, :near * K])])

    # the sky's slow colour along the circle: the original's in the night, the day picture's own further in
    course = np.stack([np.median(original[:9, max(0, x - 4):x + 5].reshape(-1, 3), axis=0) for x in range(original.shape[1])])
    columns = np.arange(original.shape[1]) - near + 0.5
    starry = (columns > NIGHT) & (columns < NIGHT + 15)  # the star just past the join: its light is not the sky's
    for c in range(3):
        course[starry, c] = np.interp(columns[starry], columns[~starry], course[~starry, c])
    course = ndi.gaussian_filter1d(course, 5, axis=0, mode="nearest")
    course = np.stack([np.interp(units, np.arange(-near, NIGHT + near) + 0.5, course[:, c]) for c in range(3)], -1)[None]
    weight = old_share[..., None] + 1e-4
    own = soft(old * weight, (60, 40)) / soft(np.repeat(weight, 3, -1), (60, 40))
    inside = np.maximum(-units, units - NIGHT)          # units into the day
    to_own = smooth(inside, 4, EDGE - 2)[None, :, None]
    target = course * (1 - to_own) + own * to_own
    light = (target @ LUMA)
    # the night's plaster shows as clearly as in the original's black sky, rising from the joins inwards
    night = smooth(np.minimum(units, NIGHT - units), -4, 10)[None]
    ground = target + plaster(light.shape, light + (GRAIN - light).clip(0) * night)[..., None]

    # figures over the new sky
    new = roofs(slow_match(new, original, figures, (2.5, 3.5)), original, near)
    drawn = new * figures[..., None] + ground * share[..., None]
    crack = cracks(light.shape, (((near + 30.5) * K, 9), ((near + 92) * K, 12))) * share
    drawn = drawn * (1 - 0.6 * crack[..., None]) + ndi.shift(crack, (2, 2), order=1)[..., None] * np.array([26, 24, 22])

    # the day's sky takes the same course at its ends; its grain and figures stay
    change = (target - own) * old_share[..., None] * (inside > 0)[None, :, None]
    kept = old + change
    out = joined(kept, drawn, round((CUTS[0][0] + near) * K), round((CUTS[0][1] + near) * K), 10)
    back = joined(drawn, kept, round((CUTS[1][0] + near) * K), round((CUTS[1][1] + near) * K), 10)
    half = wide // 2
    out[:, half:] = back[:, half:]
    out = out.clip(0, 255)

    whole = np.hstack([day, np.zeros((HIGH * K, NIGHT * K, 3))])
    whole[:, :EDGE * K] = out[:, (near + NIGHT) * K:(near + NIGHT + EDGE) * K]
    whole[:, (DAY - EDGE) * K:] = out[:, (near - EDGE) * K:(near + NIGHT) * K]
    return whole


def jaw(cell: np.ndarray) -> np.ndarray:
    """The rows below the nose stretched sideways to the original's jaw, chin and lower limb."""
    body = (cell @ LUMA) > 14
    out = cell.copy()
    rows = np.array([256 + y * MOON_K for y, _ in JAW])
    spans = []
    for y in range(int(rows[0]), int(rows[-1]) + 1):
        own = np.nonzero(body[y])[0]
        if len(own):
            spans.append((y, own[0], own[-1] + 1))
    ys, left, right = (np.array(v, float) for v in zip(*spans))
    left, right = soft(left[None], (0, 4))[0], soft(right[None], (0, 4))[0]
    marks = [192 + edge * MOON_K if edge is not None else np.interp(at, ys, right) for (_, edge), at in zip(JAW, rows)]
    want = right + np.interp(ys, rows, np.array(marks) - np.interp(rows, ys, right))
    xs = np.arange(cell.shape[1]) + 0.5
    for y, start, end, new in zip(ys.astype(int), left, right, want):
        source = start + (xs - start) * (end - start) / max(new - start, 1)
        for c in range(3):
            out[y, :, c] = np.interp(source, xs, cell[y, :, c])
    return out


def outline(picture: np.ndarray, units: np.ndarray) -> np.ndarray:
    """The night's hills moved up or down to the original's outline; the sky above and the lower edge stay."""
    lift = np.interp(units, [u for u, _ in HILLS], [v for _, v in HILLS])
    lift = ndi.gaussian_filter1d(lift, 8) * K
    ys, xs = np.mgrid[:picture.shape[0], :picture.shape[1]].astype(float)
    high = ys / K
    weight = smooth(high, 14.5, 17) * (1 - smooth(high, 20.5, HIGH))
    return np.dstack([ndi.map_coordinates(picture[..., c], [ys + lift[None] * weight, xs], order=1, mode="nearest") for c in range(3)])


def roofs(picture: np.ndarray, original: np.ndarray, near: int) -> np.ndarray:
    """The roofs at the original's mean colour: they are too small for the hills' slow match."""
    left, right, top, bottom = ROOF
    area = (slice(top * K, bottom * K), slice((left + near) * K, (right + near) * K))
    part = picture[area]
    red = soft(((part[..., 0] - part[..., 2] > 12) & (part @ LUMA > 40)).astype(float), 1.5)
    cells = resized(red, (right - left, bottom - top), Image.BOX)
    pure = cells > 0.85
    if pure.sum() < 4:
        return picture
    own = resized(part, (right - left, bottom - top), Image.BOX)[pure].mean(0)
    gain = original[top:bottom, left + near:right + near][pure].mean(0) / own
    out = picture.copy()
    out[area] = part * (1 + red[..., None] * (np.clip(gain, 0.7, 1.3) - 1))
    return out


def crescent(sheet: np.ndarray, right: bool) -> np.ndarray:
    """A crescent of the two-moon sheet as a moon's cell, its lower horn ending in a rounded tip HORN px past the middle."""
    half = sheet[:, 768:] if right else sheet[:, :768]
    cell = resized(half, CELL, Image.BOX)
    if right:
        cell = cell[:, ::-1]
    ys, xs = np.mgrid[:CELL[1], :CELL[0]].astype(float)
    pull = NOSE[2] * np.exp(-((ys - NOSE[1]) / 24) ** 2) * smooth(xs, NOSE[0] - 45, NOSE[0] + NOSE[2])
    cell = np.dstack([ndi.map_coordinates(cell[..., c], [ys, xs - pull], order=1, mode="nearest") for c in range(3)])
    body = (cell @ LUMA) > 14
    middle, ys = CELL[0] // 2, np.arange(CELL[1])
    round_ = 13.0                                      # px: the tip's rounding
    share = np.ones(body.shape)
    for x in range(round(middle + HORN - round_), CELL[0]):
        rows = np.nonzero(body[300:, x])[0] + 300
        reach = 1 - ((x - (middle + HORN - round_)) / round_) ** 2
        if len(rows) == 0 or reach <= 0:
            share[256:, x] = 0
            continue
        mid, thick = (rows[0] + rows[-1]) / 2, (rows[-1] - rows[0] + 1) / 2 * reach ** 0.5
        share[300:, x] = np.clip(thick + 0.5 - np.abs(ys[300:] - mid), 0, 1)
    cell = jaw(cell * share[..., None])
    return cell[:, ::-1] if right else cell


def disc(cell: np.ndarray, art: np.ndarray, at: float) -> tuple[np.ndarray, np.ndarray, dict]:
    """One moon on the night piece at K px a unit: its picture and its share, laid on the original's moon by the best match."""
    light = cell @ LUMA
    body = ndi.binary_fill_holes(light > 14)
    names, _ = ndi.label(body)
    body = names == np.bincount(names[names > 0]).argmax()
    share = np.clip(ndi.gaussian_filter(body.astype(float), 1.2) * 2 - 0.9, 0, 1)
    seen = art @ LUMA
    area = (slice(0, 23), slice(46, 86))
    spread = (cell * share[..., None])

    def laid(scale, x, y):
        """Cell px of a working px: the cell's middle comes to (x, y) units."""
        step = MOON_K / K / scale
        matrix, move = np.array([step, step]), np.array([256 - y * K * step, 192 - x * K * step])
        size = (HIGH * K, NIGHT * K)
        planes = [ndi.affine_transform(ndi.gaussian_filter(p, 0.35 * step), matrix, move, size, order=1) for p in (*np.moveaxis(spread, -1, 0), share)]
        return np.dstack(planes[:3]), planes[3]

    def small(scale, x, y):
        ys, xs = np.mgrid[0:23, 46:86] + 0.5
        step = MOON_K / scale
        return ndi.map_coordinates(coarse, [256 + (ys - y) * step, 192 + (xs - x) * step], order=1)
    coarse = ndi.uniform_filter(light * share, MOON_K)
    want = np.maximum(seen[area] - 12, 0)
    best = None
    for grid in ((1.0, 0.0, 0.0, 0.04, 0.5), (None, None, None, 0.01, 0.12), (None, None, None, 0.004, 0.04)):
        s0, x0, y0 = (grid[0], at, 8.85) if best is None else best[1]
        for s in s0 + np.arange(-2, 3) * grid[3]:
            for x in x0 + np.arange(-4, 5) * grid[4]:
                for y in y0 + np.arange(-4, 5) * grid[4]:
                    have = small(s, x, y)
                    gain = (have * want).sum() / max((have * have).sum(), 1)
                    miss = ((have * gain - want) ** 2).mean()
                    if best is None or miss < best[0]:
                        best = (miss, (s, x, y))
    s, x, y = best[1]
    picture, cover = laid(s, x, y)
    picture = picture / np.maximum(cover, 1e-3)[..., None]
    matched = slow_match(picture, art, (cover > 0.98).astype(float), (1.6, 1.6))
    return matched.clip(0, 255), cover, {"scale": round(float(s), 3), "middle": [round(float(x), 2), round(float(y), 2)], "miss": round(float(best[0]) ** 0.5, 1)}


def crisp(a: np.ndarray, amount: float = 0.5) -> np.ndarray:
    return a + amount * (a - soft(a, 1.3))


def masters(whole: np.ndarray, moons: list[tuple[np.ndarray, np.ndarray]], day_master: np.ndarray) -> dict[str, np.ndarray]:
    """The nine masters. Each is cut from the circle with the neighbour's px beside it, so filters read across the joins as if there were none."""
    pad = 20
    circle = np.hstack([whole[:, -pad * K:], whole, whole[:, :pad * K]])

    def cut(picture, start, units, size):
        margin = 24                                    # px beside the piece, so that sharpening too reads the neighbour
        reach = margin * units / size[0]
        box = ((start - reach + pad) * K, 0, (start + units + reach + pad) * K, HIGH * K)
        return crisp(resized(picture, (size[0] + 2 * margin, size[1]), Image.LANCZOS, box))[:, margin:-margin]
    day = cut(circle, 0, DAY, DAY_SIZE)
    at = (np.arange(DAY_SIZE[0]) + 0.5) * DAY / DAY_SIZE[0]
    kept = smooth(np.minimum(at, DAY - at), EDGE - 3, EDGE - 0.2)[None, :, None]
    day = np.rint(day.clip(0, 255)) * (1 - kept) + day_master * kept      # the accepted day, to the byte from EDGE units in
    out = {"gauge.clk_timestrip": day}
    for n in range(8):
        picture = circle.copy()
        if n:
            face, cover = moons[n - 1]
            area = (slice(None), slice((DAY + pad) * K, (DAY + NIGHT + pad) * K))
            picture[area] = picture[area] * (1 - cover[..., None]) + face * cover[..., None]
        out[f"gauge.clk_moon{n + 1}"] = cut(picture, DAY, NIGHT, NIGHT_SIZE)
    return {k: np.dstack([np.rint(v.clip(0, 255)), np.full(v.shape[:2], 255)]).astype(np.uint8) for k, v in out.items()}


def shown(day: np.ndarray, night: np.ndarray, scale: float) -> np.ndarray:
    """Day | night | day at a window's scale, each piece brought to its place on its own, as a viewer does."""
    at = [round(u * scale) for u in (0, DAY, DAY + NIGHT, 2 * DAY + NIGHT)]
    high = round(HIGH * scale)
    return np.hstack([resized(p[..., :3].astype(float), (at[i + 1] - at[i], high), Image.BOX if p.shape[1] / (at[i + 1] - at[i]) > 1 else Image.BILINEAR) for i, p in enumerate((day, night, day))])


def steps(day: np.ndarray, night: np.ndarray, scale: float, beside: float = 6.0) -> list[dict]:
    """For both joins: `step`, the largest median signed change of a colour channel over the join (an edge shows as one shift of most rows), and the mean change of light and of colour over it against the
    usual change (the median) between the columns up to `beside` units away on each side."""
    row = shown(day, night, scale)
    reach = round(beside * scale)
    found = []
    for name, u in (("day-night", DAY), ("night-day", DAY + NIGHT)):
        x = round(u * scale)
        part = row[:, x - reach - 1:x + reach + 1]
        change = np.diff(part @ LUMA, axis=1)
        light, colour = np.abs(change).mean(0), np.sqrt((np.diff(part, axis=1) ** 2).sum(-1)).mean(0)
        rest = np.arange(len(light)) != reach
        found.append({"join": name, "step": float(np.abs(np.median(part[:, reach + 1] - part[:, reach], axis=0)).max()), "light": light[reach], "light_beside": np.median(light[rest]),
                      "colour": colour[reach], "colour_beside": np.median(colour[rest])})
    return found


STEP, MORE = 1.0, 1.3                                  # levels of a channel; how far a join's change may pass the usual one


def check(parts: dict[str, np.ndarray]) -> tuple[list[str], bool]:
    lines, good = [], True
    for window, scale in WINDOWS.items():
        for n in range(1, 9):
            for s in steps(parts["gauge.clk_timestrip"], parts[f"gauge.clk_moon{n}"], scale):
                ok = s["step"] <= STEP and s["light"] <= MORE * s["light_beside"] and s["colour"] <= MORE * s["colour_beside"]
                good &= bool(ok)
                lines.append(f"{window} moon{n} {s['join']}: step {s['step']:.2f}, light {s['light']:.2f} (beside {s['light_beside']:.2f}), colour {s['colour']:.2f} "
                             f"(beside {s['colour_beside']:.2f}) {'ok' if ok else 'STEP'}")
    return lines, good


def loaded(root: Path, name: str) -> np.ndarray:
    path, digest = root / INPUTS[name][0], INPUTS[name][1]
    if not path.is_file() or (digest and hashlib.sha256(path.read_bytes()).hexdigest() != digest):
        raise FrescoError(f"{path} is not the picture this rule was measured on")
    return np.asarray(Image.open(path).convert("RGB")).astype(float)


def art(root: Path, number: int) -> np.ndarray:
    found = sorted((root / "census" / "frames").glob(f"{number}-*/f0.png"))
    if not found:
        raise FrescoError(f"no frame of art {number}")
    return np.asarray(Image.open(found[0]).convert("RGB")).astype(float)


def build(root: Path) -> tuple[dict[str, np.ndarray], list[dict]]:
    arts = [art(root, 207 + n) for n in range(9)]
    whole = panorama(loaded(root, "day"), loaded(root, "night"), arts[0], arts[1])
    sheet, thin = loaded(root, "moons"), loaded(root, "crescents")
    moons, places = [], []
    for n in range(7):
        x, y = n % 4 * CELL[0], n // 4 * CELL[1]
        cell = crescent(thin, n == 6) if n in (3, 6) else sheet[y:y + CELL[1], x:x + CELL[0]]
        face, cover, place = disc(cell, arts[n + 2], MOON_AT[n])
        moons.append((face, cover))
        places.append({"part": f"gauge.clk_moon{n + 2}", **place})
    return masters(whole, moons, loaded(root, "day_master")), places


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path)
    parser.add_argument("--check", action="store_true", help="measure the joins; exit 1 when one shows a step")
    args = parser.parse_args(argv)
    root = args.local_root or fit.default_local_root()
    try:
        parts, places = build(root)
    except FrescoError as error:
        print(f"CLOCK-FRESCO failed: {error}")
        return 2
    args.out.mkdir(parents=True, exist_ok=True)
    for name, picture in parts.items():
        Image.fromarray(picture).save(args.out / f"{name}.png", optimize=True)
    print("\n".join(json.dumps(p) for p in places))
    print(f"CLOCK-FRESCO {len(parts)} parts in {args.out}")
    if args.check:
        lines, good = check(parts)
        print("\n".join(lines))
        print("JOINS ok" if good else "JOINS show a step")
        return 0 if good else 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
