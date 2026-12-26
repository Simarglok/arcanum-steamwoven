"""ARC-UI-6102: the iron plate of the character sheet's three pages (skills, technology, spells), drawn anew after the original's arts 29, 30 and 31.

The original gives the drawing: where the light worn patches lie, their tone and that of the dark ground, the bright worn edge at the top and left, the engraved cells. None of its pixels is enlarged as such:

1. `clean_plates` takes the bare plate out of the three arts at their own size (the skills and technology pages share one plate, so each covers what the other hides) and closes what is left with the plate's own texture;
2. `draw` makes the full-size plate: the art's tone field is read through a fine ragged displacement and split again into its two tones, so a patch ends in a crisp worn edge and not in steps or a blur; the patches
   get a low relief lit from the upper left and the metal a fine grain;
3. `edge` draws the plate's rim along an even rounded outline with the original's brightness along it; `cells` the engraved lines.

`sheet_backdrop.py` lays the accepted machinery, brass and blue strip over it. No pixel is in this file. Same inputs give the same bytes.
"""
from __future__ import annotations

from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

import iron_fill

K = 3.6
SIZE = (235, 325)
ARTS = {"skills": "29-Skills_Window", "technology": "30-Disciplines_Window", "spells": "31-char_spells"}
LUMA = np.array([0.299, 0.587, 0.114])
PANEL_ROWS = (63, 129, 195, 261)                 # the skills page's machinery panels: x 12..225, 56 units high, their brass foot (x 50..189) 5 units lower
FOOT = ((51.35, 56.1, 60.95), (182.4, 187.0, 60.95), (55.0, 183.5, 59.95))   # the foot in the accepted master: its two posts and the plates between them (left, right, bottom under the panel's top row)
SKILL_WELLS = ((37.0, 33.5), (92.0, 33.5), (147.0, 33.5), (201.0, 33.5))
TECH_WELLS = ((25.5, 23.5), (51.5, 45.5), (79.5, 23.5), (105.5, 45.5), (133.5, 23.5), (160.0, 45.5), (188.5, 23.5), (215.5, 45.5))   # the painted shadow discs, radius 16
SPECKS = ((21.5, 17.5), (75.5, 17.5), (129.5, 17.5), (185.5, 17.5), (17.0, 61.5))    # single black and brass pixels of the arts
SPELL_WELLS = tuple((x + 12.0, 26.8) for x in (13, 38, 63, 88, 113, 138, 162, 187)) + tuple((x + 12.0, 51.8) for x in (25, 50, 75, 100, 124, 149, 174, 199))
STRIP = (7, 63, 232, 95)                         # the technology page's blue strip with its frame
TECH_CELLS = tuple((8, y, 40, min(y + 32, 323)) for y in (96, 129, 162, 195, 228, 261, 294))      # left, top (dark lines), right, bottom (light lines), one unit wide
SPELL_CELLS = tuple((16, y, 52, y + 36) for y in (81, 129, 176, 224, 271))              # the same, two units wide
TECH_CELL_TONE = 0.76                            # the technology page's cells are a sunk, darker ground
RIGHT = {"skills": 234.0, "technology": 234.0, "spells": 233.0}                         # the plate's outer edges in the art
BOTTOM = 324.5
CORNER = 3.0

# The black pits under the buttons: the button always covers them; they mark its place for `page_sockets.py`. For the skill groups and technologies that is the original's (the button's corner + its circle's centre,
# `AreaKitRoundParts.Parts`); the colleges stay where the viewer's `PageSockets` has them (the tool's fit, so a pit may lie up to 0.03 off the number), within 0.5 units of theirs.
SKILL_PITS = ((37.05, 33.15), (91.45, 33.0), (146.8, 33.1), (200.65, 33.2))
TECH_PITS = ((23.8, 22.05), (49.4, 43.95), (77.6, 22.1), (103.8, 42.95), (131.6, 22.0), (158.05, 43.9), (186.9, 22.0), (213.55, 43.9))
PIT = 12.5                                       # hidden also where the viewer's PageSockets still put these buttons, up to 1.7 units off (their drawn radius is 14.9 to 15.3)
SPELL_PITS = ((25.01, 26.84), (49.97, 26.83), (74.95, 26.85), (99.96, 26.82), (124.95, 26.84), (149.98, 26.85), (173.94, 26.85), (198.99, 26.85),
              (37.03, 51.83), (62.02, 51.83), (86.98, 51.83), (111.98, 51.83), (135.94, 51.81), (160.94, 51.79), (185.94, 51.83), (210.97, 51.82))
SPELL_PIT = 10.5                                 # the college buttons' drawn radius is 11.7 and more


def art(local_root: Path, page: str) -> np.ndarray:
    image = Image.open(local_root / "census" / "frames" / ARTS[page] / "f0.png").convert("RGB")
    if image.size != SIZE:
        raise ValueError(f"{ARTS[page]}: {image.size}, not {SIZE}")
    return np.asarray(image, float)


def _discs(shape, wells, radius) -> np.ndarray:
    yy, xx = np.mgrid[:shape[0], :shape[1]] + 0.5
    out = np.zeros(shape, bool)
    for x, y in wells:
        out |= np.hypot(xx - x, yy - y) < radius
    return out


def _lines(shape, cells, width) -> np.ndarray:
    out = np.zeros(shape, bool)
    for x0, y0, x1, y1 in cells:
        out[y0:y1, x0:x1] = True
        out[y0 + width:y1 - width, x0 + width:x1 - width] = False
    return out


def clean_plates(arts: dict[str, np.ndarray]) -> dict[str, np.ndarray]:
    """The three bare plates at the arts' size, without buttons, panels, strip, lines and their shadows. The outer three units are the inner plate's, mirrored: the rim is drawn apart."""
    shape = (SIZE[1], SIZE[0])
    skills, tech, spells = arts["skills"].copy(), arts["technology"].copy(), arts["spells"]
    hidden_s = _discs(shape, SKILL_WELLS, 20.5)
    for y in PANEL_ROWS:
        hidden_s[y - 1:y + 57, 11:226] = True
        hidden_s[y + 50:y + 62, 50:190] = True
        skills[y + 62:y + 64, 50:190] /= np.array([0.66, 0.84])[:, None, None]          # the foot's shadow
        skills[y + 56:y + 62, 3:234] /= 0.87                                                 # the panel's own faint one
    specks = _discs(shape, SPECKS, 1.6)
    hidden_s |= specks
    hidden_t = specks | _discs(shape, TECH_WELLS, 19.5) | _lines(shape, TECH_CELLS, 1)
    hidden_t[STRIP[1]:STRIP[3], STRIP[0]:STRIP[2]] = True
    for x0, y0, x1, y1 in TECH_CELLS:
        tech[y0 + 1:min(y1 - 1, SIZE[1]), x0 + 1:x1 - 1] /= TECH_CELL_TONE
    head = np.mgrid[:shape[0], :shape[1]][0] < 61                                        # both pages show the same plate above their panels
    use_t = hidden_s & ~hidden_t
    use_s = hidden_t & ~hidden_s & head
    joined_s = np.where(use_t[..., None], tech, skills)
    joined_t = np.where(use_s[..., None], skills, tech)
    out = {}
    for page, image, hole in (("skills", joined_s, hidden_s & hidden_t), ("technology", joined_t, hidden_t & ~use_s),
                              ("spells", spells, _discs(shape, SPELL_WELLS, 13.2) | _lines(shape, SPELL_CELLS, 2))):
        right = int(RIGHT[page])
        inner, inner_hole = image[3:SIZE[1] - 1, 3:right], hole[3:SIZE[1] - 1, 3:right]
        pad = ((12, 12), (12, 12))
        padded = np.pad(inner, (*pad, (0, 0)), mode="reflect")
        padded_hole = np.zeros(padded.shape[:2], bool)
        padded_hole[12:-12, 12:-12] = inner_hole
        source = ~np.pad(inner_hole, pad, mode="reflect")
        filled = iron_fill.fill(padded, padded_hole, source, half=4, tries=300, seed=6102)
        out[page] = filled[9:9 + SIZE[1], 9:9 + SIZE[0]]
    return out


def noise(shape, sigma: float, rng: np.random.Generator) -> np.ndarray:
    """Even noise of one grain size (pixels), mean 0, deviation 1."""
    field = ndi.gaussian_filter(rng.standard_normal(shape), sigma, mode="wrap")
    return (field - field.mean()) / field.std()


def _grid(shape) -> tuple[np.ndarray, np.ndarray]:
    yy, xx = np.mgrid[:shape[0], :shape[1]]
    return (yy + 0.5) / K, (xx + 0.5) / K


def _step(value: np.ndarray, low, high) -> np.ndarray:
    t = np.clip((value - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


def draw(plate: np.ndarray, *, seed: int, relief: float = 1.2, grain: float = 1.3) -> np.ndarray:
    """The full-size plate (RGB floats) after the bare plate of the art's size."""
    shape = (round(plate.shape[0] * K), round(plate.shape[1] * K))
    rng = np.random.default_rng(seed)
    yy, xx = _grid(shape)
    lum = plate @ LUMA
    # the two tones round every place: the ground and the worn patch
    mean = ndi.gaussian_filter(lum, 3.0)
    above = np.maximum(lum - mean, 0)
    share = ndi.gaussian_filter((lum > mean).astype(float), 3.0)
    light = mean + ndi.gaussian_filter(above, 3.0) / np.maximum(share, 0.08)
    dark = mean - ndi.gaussian_filter(np.maximum(mean - lum, 0), 3.0) / np.maximum(1 - share, 0.08)
    # the drawing, read through a ragged displacement (units)
    wobble = [0.55 * noise(shape, 2.6, rng) + 0.40 * noise(shape, 1.2, rng) for _ in range(2)]
    at = lambda field, order=1, dy=0.0, dx=0.0: ndi.map_coordinates(field, [yy + dy - 0.5, xx + dx - 0.5], order=order, mode="nearest")
    drawn = at(ndi.gaussian_filter(lum, 0.45), 3, *(0.55 * w for w in wobble))
    lo, hi = at(dark), at(light)
    span = np.maximum(hi - lo, 1e-3)
    t = (drawn - lo) / span + 0.10 * noise(shape, 1.0, rng)
    patch = _step(t, 0.38, 0.64)
    tone = lo + span * patch + np.maximum(t - 1, 0) * span * 0.85 + np.minimum(t, 0) * span * 0.7
    # low relief: the worn patch stands a little proud of the ground, light from the upper left
    height = ndi.gaussian_filter(patch, 0.7) + 0.10 * noise(shape, 1.6, rng)
    slope = np.roll(height, (-1, -1), (0, 1)) - np.roll(height, (1, 1), (0, 1))
    tone = tone + relief * np.clip(slope, -0.6, 0.6) * (3.0 + 0.55 * span)
    fine = 0.55 * noise(shape, 0.6, rng) + 0.45 * noise(shape, 1.1, rng)
    tone = tone * (1 + grain * (0.045 + 0.02 * patch) * fine)
    pits = noise(shape, 0.9, rng)
    tone = tone * (1 - 0.10 * grain * _step(pits, 2.5, 3.3))
    # the tone at the art's own scale is the art's: corrected broadly only (three units), never pixel by pixel
    small = np.asarray(Image.fromarray(tone.astype(np.float32), "F").resize((plate.shape[1], plate.shape[0]), Image.BOX), float)
    tone = tone * at(ndi.gaussian_filter(lum, 3.0) / np.maximum(ndi.gaussian_filter(small, 3.0), 1.0))
    tint = np.stack([at(ndi.gaussian_filter(plate[..., c], 1.6) / np.maximum(ndi.gaussian_filter(lum, 1.6), 1.0)) for c in range(3)], -1)
    return tone[..., None] * tint


def edge(plate: np.ndarray, original: np.ndarray, page: str, *, seed: int) -> np.ndarray:
    """The rim: an even rounded outline, black outside; the bright worn band at the top and left with the art's brightness along it, a plain dark end at the right and bottom."""
    shape = plate.shape[:2]
    rng = np.random.default_rng(seed)
    yy, xx = _grid(shape)
    right, r = RIGHT[page], CORNER
    qx, qy = np.abs(xx - right / 2) - (right / 2 - r), np.abs(yy - BOTTOM / 2) - (BOTTOM / 2 - r)
    inside = r - (np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0))      # units inside the outline
    lum = original @ LUMA
    rag = 0.07 * noise(shape, 2.6, rng) + 0.05 * noise(shape, 1.0, rng)
    along_x = ndi.gaussian_filter1d(lum[:3], 0.5, axis=1)
    along_y = ndi.gaussian_filter1d(lum[:, :3], 0.5, axis=0)
    pick = lambda line, at: np.interp(at + 3 * rag, np.arange(len(line)) + 0.5, line)
    d = inside + rag
    top = _step(xx - yy, -0.6, 0.6)
    bands_t = [pick(along_x[i], np.clip(xx, 3, right - 3)) for i in range(3)]
    bands_l = [pick(along_y[:, i], np.clip(yy, 3, BOTTOM - 3)) for i in range(3)]
    ground = plate @ LUMA
    soft = 0.22
    t_line = bands_t[0] + (bands_t[1] - bands_t[0]) * _step(d, 1 - soft, 1 + soft) + (bands_t[2] - bands_t[1]) * _step(d, 2 - soft, 2 + 2 * soft)
    l_line = bands_l[0] + (bands_l[1] - bands_l[0]) * _step(d, 1 - soft, 1 + soft) + (bands_l[2] - bands_l[1]) * _step(d, 2 - soft, 2 + 2 * soft)
    rim = top * t_line + (1 - top) * l_line
    lit = 1 - _step(d, 2.7, 3.3)
    lit = lit * (1 - _step(xx, right - 4.5, right - 2.0)) * (1 - _step(yy, BOTTOM - 4.5, BOTTOM - 2.5))   # the band ends before the two far corners, whose rounding is dark
    lum_out = ground * (1 - lit) + rim * (1 + 0.05 * noise(shape, 0.8, rng)) * lit
    colour = plate / np.maximum(ground, 1.0)[..., None] * (1 - lit[..., None]) + np.array([0.995, 0.985, 1.03]) * lit[..., None]
    end = 0.55 + 0.45 * _step(inside, 0.0, 1.1)                                                 # the unlit edge turns away
    far = 1 - np.clip(lit, 0, 1)
    out = lum_out[..., None] * colour * (end * far + (1 - far))[..., None]
    return out * np.clip(inside * K + 0.5, 0, 1)[..., None]


def cells(plate: np.ndarray, boxes, width: float, *, sunk: float = 1.0, dark: float = 0.52, light: float = 1.62) -> np.ndarray:
    """The engraved frames: a dark line at the top and left, a light one at the bottom and right, mitred at the corners; `sunk` darkens the ground inside."""
    yy, xx = _grid(plate.shape[:2])
    cover = lambda *box: _cover(yy, xx, *box)
    gain = np.ones(plate.shape[:2])
    for x0, y0, x1, y1 in boxes:
        whole, inner = cover(x0, y0, x1, y1), cover(x0 + width, y0 + width, x1 - width, y1 - width)
        line = np.clip(whole - inner, 0, 1)
        upper = np.clip((((x1 - xx) / (x1 - x0)) - ((yy - y0) / (y1 - y0))) * (x1 - x0) * K / 1.4 + 0.5, 0, 1)
        deep = np.clip(np.minimum(np.minimum(xx - x0, x1 - xx), np.minimum(yy - y0, y1 - yy)) / width, 0, 1)
        shade = upper * (dark + 0.12 * (1 - deep)) + (1 - upper) * (light - 0.18 * np.abs(deep - 0.4))
        gain = gain * (1 - line + line * shade) * (1 - inner + inner * sunk)
    return plate * gain[..., None]


def _cover(yy, xx, x0: float, y0: float, x1: float, y1: float) -> np.ndarray:
    """A rectangle in units, its edges one pixel soft."""
    return np.clip((xx - x0) * K + 0.5, 0, 1) * np.clip((x1 - xx) * K + 0.5, 0, 1) * np.clip((yy - y0) * K + 0.5, 0, 1) * np.clip((y1 - yy) * K + 0.5, 0, 1)


def panels(page: np.ndarray) -> np.ndarray:
    """The alpha of the skills page's four machinery panels in the accepted master: the brass frame's rectangle by its four fitted sides and the foot under it."""
    shape = page.shape[:2]
    yy, xx = _grid(shape)
    brass = ((page[..., 0] - page[..., 2]) > 28) & (page[..., 0] > 70)
    px = lambda units: int(round(units * K))
    alpha = np.zeros(shape)
    for y in PANEL_ROWS:
        def first(rows, cols, axis, back):
            block = brass[px(rows[0]):px(rows[1]), px(cols[0]):px(cols[1])].mean(axis) > 0.45
            hits = np.nonzero(block)[0]
            if len(hits) == 0:
                raise ValueError(f"no brass frame of the panel at row {y} near units {rows} x {cols}")
            return (rows, cols)[1 - axis][0] + ((hits.max() + 1) if back else hits.min()) / K
        top, bottom = first((y - 2, y + 3), (20, 200), 1, False), first((y + 53, y + 58), (18, 46), 1, True)
        left, right = first((y + 8, y + 50), (10, 15), 0, False), first((y + 8, y + 50), (221, 228), 0, True)
        qx, qy = np.abs(xx - (left + right) / 2) - (right - left) / 2 + 0.8, np.abs(yy - (top + bottom) / 2) - (bottom - top) / 2 + 0.8
        gap = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - 0.8
        alpha = np.maximum(alpha, np.clip(0.5 - gap * K, 0, 1))
        for x0, x1, low in FOOT:
            alpha = np.maximum(alpha, _cover(yy, xx, x0, y + 50, x1, y + low))
    return alpha


def strip(page: np.ndarray) -> np.ndarray:
    """The alpha of the technology page's blue strip in the accepted master: the rectangle of its brass frame, without the waves over it."""
    return _cover(*_grid(page.shape[:2]), 8.2, 63.55, 230.2, 95.1)


def lay(plate: np.ndarray, page: np.ndarray, alpha: np.ndarray, *, shadow: float) -> np.ndarray:
    """The accepted parts of `page` on the new plate, with the original's short shadow to the lower right under them."""
    moved = lambda dx, dy, sigma: ndi.gaussian_filter(ndi.shift(alpha, (dy * K, dx * K), order=1), sigma * K)
    under = plate * (1 - shadow * moved(0.8, 2.0, 0.6))[..., None] * (1 - 0.13 * moved(1.0, 4.0, 1.6))[..., None]
    return under * (1 - alpha[..., None]) + page * alpha[..., None]


def pits(plate: np.ndarray, places, radius: float) -> np.ndarray:
    yy, xx = _grid(plate.shape[:2])
    for x, y in places:
        plate = plate * np.clip((np.hypot(xx - x, yy - y) - radius) * K + 0.5, 0, 1)[..., None]
    return plate


def build(local_root: Path, accepted: dict[str, np.ndarray], *, relief: float = 1.2, grain: float = 1.3) -> dict[str, np.ndarray]:
    """The three pages (RGB floats, 846 x 1170). `accepted` holds the pages the machinery (`skills`) and the blue strip (`technology`) are taken from."""
    arts = {page: art(local_root, page) for page in ARTS}
    out = {}
    for i, (page, plate) in enumerate(clean_plates(arts).items()):
        full = edge(draw(plate, seed=10 + i, relief=relief, grain=grain), arts[page], page, seed=20 + i)
        if page == "skills":
            full = pits(lay(full, accepted[page], panels(accepted[page]), shadow=0.62), SKILL_PITS, PIT)
        elif page == "technology":
            full = pits(lay(cells(full, TECH_CELLS, 1, sunk=TECH_CELL_TONE), accepted[page], strip(accepted[page]), shadow=0.0), TECH_PITS, PIT)
        else:
            full = pits(cells(full, SPELL_CELLS, 2), SPELL_PITS, SPELL_PIT)
        out[page] = np.clip(np.rint(full), 0, 255)
    return out
