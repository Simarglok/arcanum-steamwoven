"""The red cloth cover round the logbook's pages (art 261) made one book with the black one under it (art 260): the foot and the head of its spine, the page edges round its hole and the tone of its cloth (ARC-UI-5978).

The HD pack's own drawing of art 261 invents a leather plate with rivets, steel pegs and a brass wire round the hole. The original has there what art 260 has: the woven headband under a plain spine, and a sliver of the pages.
So the cloth stays the pack's, and those places are taken from the pack's drawing of art 260 at the same units, in the light and colour of the original's art 261. Used by `logbook_backdrop.py`; needs numpy and scipy."""
from __future__ import annotations

import numpy as np
from scipy import ndimage as ndi

LUMA = np.array([0.299, 0.587, 0.114])
LIT = (3, 330, 2, 11)                            # rows and columns, units: the left flap, cloth with no shadow on it, where the cloth's tone is taken
PAGES = (12.0, 12.0, 552.6, 343.9)               # the block of pages: left, top, right, bottom
SEARCH = 1.2                                     # units: how far from it the drawn edge of the pages may lie
SMOOTH = 2.0                                     # units: the drawn edge is followed this softly along the page
CORNER = 6.0                                     # units: so near a corner the drawn edge is lost in the shade, and the edge beside it goes on straight
CONTACT = {"top": 2.4, "left": 1.1, "foot": 1.1, "right": 1.1}      # units of cloth beside the pages where the pack draws the wire's dark line and smears; the cloth beyond is laid over it
SPINE = (243.6, 317.2)                           # columns the spine's cloth covers, from the groove on its left to the weave on its right
SMEARS = ((0.0, 356.0, 314.0, 320.6, 6.6), (5.0, 13.0, 463.0, 482.0, 19.5))      # rows and columns where the pack's weave is smeared, and how far right of it the weave stands that is laid there
SMEAR_SOFT = 0.8                                 # units: the ends of such a patch
SLACK = 1.6                                      # units: how much further the weave may be shifted, out or along, so that its threads run on
SPINE_SOFT = 0.8                                 # units: its ends
HEADS = {"top": ((-1.0, 12.9), (7.6, 12.9)), "foot": ((342.9, 356.0), (342.9, 347.1))}      # rows of the spine beyond the pages, and of the headband in them
CLEAR = (1, 11, 344, 354)                        # rows of the original between which its spine is cloth or headband: the outermost row is the desk's brown, the middle is pages
WARP = ((-1.0, 2.0, 7.9, 11.5, 12.9), (-1.0, 2.0, 6.3, 10.9, 12.9))      # rows of the head: the original's, and where the drawing has them (its headband is taller)
BAND = (250.8, 310.6)                            # columns of the headband
SHIFT = 0.4                                      # units: the drawn beads stand this much left of the original's
LAST_BEAD = ((304.4, 311.8), 5.0)                # the pack draws a dash in place of the last bead: the bead `5.0` units left of it is laid there
CLOTH_DETAIL, BEAD_DETAIL = 0.5, 0.9            # how much of the drawing's own contrast stays: art 260's spine is scuffed, art 261's is plain
TONE, BEAD_TONE, HUE = 0.9, 2.5, 5.0             # units: how softly the original's light on the cloth and on the headband, and its colour, are followed


def cloth_tone(frame: np.ndarray, original: np.ndarray, scale: float) -> np.ndarray:
    """One gain a channel that brings the lit cloth to the original's mean colour."""
    y0, y1, x0, x1 = LIT
    cut = frame[round(y0 * scale):round(y1 * scale), round(x0 * scale):round(x1 * scale), :3]
    return original[y0:y1, x0:x1, :3].mean((0, 1)) / np.maximum(cut.mean((0, 1)), 1e-6)


def soften(picture: np.ndarray, weight: np.ndarray, sigma: float) -> np.ndarray:
    """A blur that takes only what the weight counts."""
    under = np.maximum(ndi.gaussian_filter(weight, sigma, mode="nearest"), 1e-4)
    return np.dstack([ndi.gaussian_filter(picture[..., c] * weight, sigma, mode="nearest") / under for c in range(picture.shape[2])])


def grown(original: np.ndarray, weight: np.ndarray, tone: float, shape: tuple[int, int], scale: float) -> np.ndarray:
    """The original's soft light of the weighted pixels at the pack's size."""
    light, hue = soften(original, weight, tone), soften(original, weight, HUE)
    low = hue * ((light @ LUMA) / np.maximum(hue @ LUMA, 1e-6))[..., None]
    yy, xx = np.mgrid[0:shape[0], 0:shape[1]]
    at = [(yy + 0.5) / scale - 0.5, (xx + 0.5) / scale - 0.5]
    return np.dstack([ndi.map_coordinates(low[..., c], at, order=1, mode="nearest") for c in range(3)])


def box(rows: tuple[float, float], columns: tuple[float, float], shape: tuple[int, int], scale: float, soft: float = 0.0) -> np.ndarray:
    """1 inside the rectangle, 0 outside, its left and right end `soft` units wide."""
    y, x = ((np.arange(n) + 0.5) / scale for n in shape)
    width = max(soft, 1 / scale)
    across = np.clip((x - columns[0]) / width + 0.5, 0, 1) * np.clip((columns[1] - x) / width + 0.5, 0, 1)
    down = np.clip((y - rows[0]) * scale + 0.5, 0, 1) * np.clip((rows[1] - y) * scale + 0.5, 0, 1)
    return down[:, None] * across[None, :]


def page_edges(book: np.ndarray, scale: float) -> dict[str, np.ndarray]:
    """Where the pages of the drawn book end, units, for each column (top, foot) and each row (left, right): the place where the light is half way between the page and the cloth."""
    luma = book[..., :3] @ LUMA
    left, top, right, bottom = PAGES
    out = {}
    for name, lines, at, inward in (("top", luma, top, 1), ("foot", luma, bottom, -1), ("left", luma.T, left, 1), ("right", luma.T, right, -1)):
        first, last = round((at - SEARCH) * scale), min(round((at + SEARCH) * scale), lines.shape[0])
        view = lines[first:last] if inward > 0 else lines[first:last][::-1]
        reach = max(2, round(0.5 * scale))
        half = (np.median(view[:reach], 0) + np.median(view[-reach:], 0)) / 2
        steps = np.argmax(view > half, 0)                                              # the first page pixel, coming from the cloth
        edge = (first + steps if inward > 0 else last - steps) / scale
        ends = (left, right) if name in ("top", "foot") else (top, bottom)
        a, b = round((ends[0] + CORNER) * scale), round((ends[1] - CORNER) * scale)
        edge = np.concatenate([np.full(a, np.median(edge[a:a + round(CORNER * scale)])), edge[a:b], np.full(len(edge) - b, np.median(edge[b - round(CORNER * scale):b]))])
        edge = ndi.gaussian_filter1d(ndi.median_filter(edge.astype(float), round(SMOOTH * scale) * 2 + 1, mode="nearest"), SMOOTH * scale / 2, mode="nearest")
        out[name] = edge
    return out


def pages_cover(edges: dict[str, np.ndarray], shape: tuple[int, int], scale: float) -> np.ndarray:
    """The coverage of the pages inside those edges."""
    y, x = ((np.arange(n) + 0.5) / scale for n in shape)
    return (np.clip((y[:, None] - edges["top"][None, :]) * scale + 0.5, 0, 1) * np.clip((edges["foot"][None, :] - y[:, None]) * scale + 0.5, 0, 1)
            * np.clip((x[None, :] - edges["left"][:, None]) * scale + 0.5, 0, 1) * np.clip((edges["right"][:, None] - x[None, :]) * scale + 0.5, 0, 1))


def without_smears(cloth: np.ndarray, scale: float) -> np.ndarray:
    """The weave right of each smeared place laid over it, at the light the place has."""
    out = cloth.copy()
    for top, bottom, left, right, step in SMEARS:
        move = round(step * scale)
        lent = np.concatenate([cloth[:, move:], cloth[:, -move:]], 1)
        place = box((top, bottom), (left, right), cloth.shape[:2], scale, SMEAR_SOFT)[..., None]
        out = out * (1 - place) + lent * place
    return out


def without_wire(cloth: np.ndarray, scale: float) -> np.ndarray:
    """The cloth beside the hole laid over the wire and its dark line, on every side: shifted, not mirrored, by the step at which its threads fit the cloth it joins best."""
    out = cloth.copy()
    left, top, right, bottom = PAGES
    slack = round(SLACK * scale)
    for name, at, way, ends in (("top", top, -1, (left, right)), ("left", left, -1, (top, bottom)), ("foot", bottom, 1, (left, right)), ("right", right, 1, (top, bottom))):
        view = out if name in ("top", "foot") else out.swapaxes(0, 1)
        view = view if way < 0 else view[::-1]                                         # now the cloth lies before the line and the pages after it
        line = round(at * scale if way < 0 else view.shape[0] - at * scale) - round(CONTACT[name] * scale)
        a, b = (round(v * scale) for v in (ends[0] - CONTACT[name], ends[1] + CONTACT[name]))
        wide = round((CONTACT[name] + 0.6) * scale)
        known = view[line - slack:line, a:b] @ LUMA
        best = min(((np.square(known - view[line - slack - step:line - step, a + side:b + side] @ LUMA).mean(), step, side)
                    for step in range(wide, min(wide + slack, line - slack) + 1) for side in range(-slack, slack + 1)))
        _, step, side = best
        view[line:line + wide, a:b] = view[line - step:line - step + wide, a + side:b + side].copy()
    return out


def spine(cloth: np.ndarray, book: np.ndarray, original: np.ndarray, scale: float) -> np.ndarray:
    """The spine's cloth and the headband of the black book, in the original's light and colour of the red one, laid into the cloth."""
    out, shape = cloth.copy(), cloth.shape[:2]
    drawn = book[..., :3].copy()
    head = np.arange(round(HEADS["top"][0][1] * scale))
    source = np.interp((head + 0.5) / scale, *WARP) * scale - 0.5
    drawn[:len(head)] = np.dstack([ndi.map_coordinates(book[..., c], np.meshgrid(source, np.arange(shape[1]) - SHIFT * scale, indexing="ij"), order=1, mode="nearest") for c in range(3)])
    (first, last), step = LAST_BEAD
    a, b, move = round(first * scale), round(last * scale), round(step * scale)
    for _, rows in HEADS.values():
        r0, r1 = round(rows[0] * scale), round(rows[1] * scale)
        drawn[r0:r1, a:b] = drawn[r0:r1, a - move:b - move]
    luma = (drawn @ LUMA)[..., None]
    opaque = original[..., 3] > 0
    for rows, band in HEADS.values():
        rows_1, columns_1 = np.arange(original.shape[0]) + 0.5, np.arange(original.shape[1]) + 0.5
        beads_1 = ((rows_1 > band[0]) & (rows_1 < band[1]))[:, None] & ((columns_1 > BAND[0]) & (columns_1 < BAND[1]))[None, :]
        part_1 = ((rows_1 > rows[0]) & (rows_1 < rows[1]) & (((rows_1 > CLEAR[0]) & (rows_1 < CLEAR[1])) | ((rows_1 > CLEAR[2]) & (rows_1 < CLEAR[3]))))[:, None] & opaque
        beads = ndi.gaussian_filter1d(box(band, BAND, shape, scale, 0.5), 0.15 * scale, axis=0, mode="nearest")
        part = box(rows, (0, shape[1] / scale), shape, scale)
        painted = np.zeros_like(out)
        band_1 = part_1 & beads_1
        for share, kind_1, tone, detail in ((part * (1 - beads), part_1 & ~beads_1, TONE, CLOTH_DETAIL), (beads, band_1, BEAD_TONE, BEAD_DETAIL)):
            light = grown(original[..., :3], kind_1.astype(float), tone, shape, scale)
            weave = (np.maximum(luma, 1) / np.maximum(soften(luma, share, tone * scale), 1)) ** detail
            level = soften(weave, share, tone * scale)
            kind = light * weave / np.maximum(level, 1e-3)
            if kind_1 is band_1:                                                       # the drawing's dark contact with the pages must not darken the whole band
                r0, r1 = (round(v * scale) for v in (np.flatnonzero(kind_1.any(1))[[0, -1]] + (0, 1)))
                c0, c1 = (round(v * scale) for v in (np.flatnonzero(kind_1.any(0))[[0, -1]] + (0, 1)))
                kind *= original[..., :3][kind_1].mean() / max(kind[r0:r1, c0:c1].mean(), 1e-3)
            painted += kind * share[..., None]
        place = box(rows, SPINE, shape, scale, SPINE_SOFT)[..., None]
        out = out * (1 - place) + np.clip(painted, 0, 255) * place
    return out


def compose(frame: np.ndarray, cloth: np.ndarray, book: np.ndarray, original: np.ndarray, scale: float) -> np.ndarray:
    """The red cover: `frame` gives the opening (its alpha), `cloth` the shaded red cloth, `book` the shaded drawing of the black book cut to the cover, `original` art 261 (RGBA, one pixel a unit)."""
    pages = pages_cover(page_edges(book, scale), frame.shape[:2], scale)[..., None]
    red = spine(cloth, book, original, scale)
    return np.dstack([np.clip(red * (1 - pages) + book[..., :3] * pages, 0, 255), frame[..., 3]])
