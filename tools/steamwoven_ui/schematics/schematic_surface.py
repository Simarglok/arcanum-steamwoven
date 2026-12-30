"""ARC-UI-2933: the schematic window's background layers (TRD "Schematic record constructor (ARC-UI-3152)", layers 1 and 3).

    python3 -B tools/steamwoven_ui/schematics/schematic.py surface --wood WOOD.png --paper PAPER.png [--tone original|accepted] [--out DIR] [--local-root DIR]

Writes, only into an ignored `local/` folder:

- `backdrop.schematic_base.png` (2880 x 1440; since ARC-UI-5833 the kit's own is made by `schematic.py plank` from the original's plank, `plank_background`): the generated wood alone, its Lab mean and lightness spread fitted to the wood of the window's own art 365; the outermost
  4 px at the top and bottom lean to the HUD strips' adjacent rows; the seam ratios with the kit's strips are in `surface.json`. No part is in it.
- `fixture.schem_paper.png` (1920 x 1374, at the window's 193, 6): the generated blank sheet without a ruling, its low frequencies fitted to the original page, cut by
  the alpha of the accepted `fixture.schem_page` of #3474 (`pinned_source.py`; outline and cast shadow), with that part's two component boxes and bracket put back.
- `grid.schematic.png` (same box): the ruling as a layer of its own that is SUBTRACTED: RGB = the levels taken away (a smooth field fitted to the original's lines),
  alpha = the line's coverage. `result = max(0, below - RGB * alpha / 255)`.
- `preview.schem_page.png`: sheet minus grid, what the page looks like without a record; for look captures only, never a kit part.
- `surface.json`: hashes of the inputs and outputs and the measured numbers.

The two layers also carry the discipline tabs' cast shadow of art 365 (ARC-UI-4352, `tab_shadow`); `schematic.py tab-shadow --masters DIR --out DIR` puts it into accepted masters
without the generator's inputs.

Needs numpy, scipy and Pillow (the private venv of `schematic.py`).
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

from tools.steamwoven_ui.shared import pinned_source
from tools.steamwoven_ui.schematics import schematic_run, tab_kit

K = 3.6                                        # master px per unit
ZONE = (2880, 1440)
PAGE_AT = (193, 6)                             # fixture.schem_page's corner, window units
PAGE_MASTER = (1920, 1374)
RECORD = (240, 146, 535, 371)                  # the record picture's hole, units (x0, y0, x1, y1)
BOXES = ((576, 178, 681, 251), (576, 274, 681, 347))   # the two component boxes with their frames, units
BRACKET = (540, 204, 577, 312)                 # the bracket from the record to the boxes, with its stem toward the record, units
GRID_X = tuple(227 + 32 * k for k in range(15))    # the ruled columns and rows of art 365, window units; each line is 1 unit wide
GRID_Y = tuple(22 + 32 * k for k in range(12))
SHEET_EXTENT = (200, 15, 707, 380)             # the page of art 365, units
# the parts art 365 paints (lens, list sockets and gears, wide button, page, tabs): their rectangles are left out when the wood is measured
NOT_WOOD = ((40, 12, 150, 126), (26, 132, 180, 322), (28, 308, 172, 394), (188, 0, 742, 392))
BOX_FRAME = 5                                  # units: a component box's double frame
SCREEN_ZONE = (148, 1588)                      # the window zone's rows of the 2880 x 2160 screen
EDGE_RAMP = (0.75, 0.5, 0.3, 0.15)             # the share of the neighbouring strip row in the zone's outermost 4 px (1 unit), from the join inward
SEAM_TARGET = 1.5                              # SWI-VER-5, the kit's joins
TONE_SIGMA = 10.0                              # units: the sheet's low frequencies are the original's
LUMA = np.array([0.299, 0.587, 0.114])


# ARC-UI-4352: the cast shadow of the eight discipline tabs, which art 365 paints into the window around them (right of the tabs and in the 5 unit gaps). The tabs' outline (tab_kit)
# open to the left (the page's rail runs on), shifted right and down and blurred; offsets in units, strength the share of the light taken away. Fitted to art 365.
TAB_AT = (707, 17, 45)                         # the first tab's corner and the pitch, window units (AreaSchematicWindowLayout.DisciplineTab)
TAB_SHADOW = (8.0, 6.0, 1.0, 0.25)             # dx, dy, sigma, strength
RAIL_END = TAB_AT[0] + tab_kit.LEFT_STRIP_U    # x, units: the tab part paints the page's rail up to here; beyond it the wood shows
PAGE_FADE = (14, 17, 386, 389)                 # y, units: the page's own cast shadow beyond the rail gives way to the tabs' shadow over this column (ARC-UI-4807: down to y 386, the shadow's own end below the page's corner)
PAGE_FADE_4352 = (14, 17, 377, 380)            # the column's rows before ARC-UI-4807: masters shaded then keep a dark column right of the rail's lower end, below y 380
FIELD = 8                                      # samples per unit of the shadow field
FIELD_X = (680, 770)


class SurfaceError(Exception):
    """An input that cannot be used."""


def tab_field() -> np.ndarray:
    """The shadow (0 to strength) on a grid of FIELD samples per unit, rows from y 0 to 400 units, columns over FIELD_X."""
    dx, dy, sigma, strength = TAB_SHADOW
    x = FIELD_X[0] + (np.arange((FIELD_X[1] - FIELD_X[0]) * FIELD) + 0.5) / FIELD
    y = (np.arange(400 * FIELD) + 0.5) / FIELD
    mask = np.zeros((len(y), len(x)), bool)
    xr = x - TAB_AT[0] - dx
    bottom = np.minimum(tab_kit.UNITS[1], tab_kit.DIAG[0] + tab_kit.DIAG[1] * xr)
    for tab in range(8):
        yr = (y - TAB_AT[1] - TAB_AT[2] * tab - dy)[:, None]
        mask |= (xr <= tab_kit.RIGHT_U) & (yr >= tab_kit.TOP_U) & (yr <= bottom)
    return ndi.gaussian_filter(mask.astype(float), sigma * FIELD) * strength


def part_field() -> np.ndarray:
    """The shadow the eight tab parts themselves lay (black, under their paper) on the same grid as `tab_field`."""
    face = np.asarray(tab_kit.shadow_alpha(), float)
    x = FIELD_X[0] + (np.arange((FIELD_X[1] - FIELD_X[0]) * FIELD) + 0.5) / FIELD
    y = (np.arange(400 * FIELD) + 0.5) / FIELD
    out = np.zeros((len(y), len(x)))
    for tab in range(8):
        column = (x - TAB_AT[0] + tab_kit.EXT_U) * tab_kit.PPU_X - 0.5
        row = (y - TAB_AT[1] - TAB_AT[2] * tab + tab_kit.V_EXT_U) * tab_kit.PPU_Y - 0.5
        out = np.maximum(out, ndi.map_coordinates(face, np.meshgrid(row, column, indexing="ij"), order=1, mode="constant"))
    return out


def sample(field: np.ndarray, shape: tuple[int, int], at: tuple[int, int] = (0, 0)) -> np.ndarray:
    """`field` at the pixel centres of a K px per unit image whose corner is at `at` (window units)."""
    x = at[0] + (np.arange(shape[1]) + 0.5) / K
    y = at[1] + (np.arange(shape[0]) + 0.5) / K
    rows, columns = np.meshgrid(y * FIELD - 0.5, (x - FIELD_X[0]) * FIELD - 0.5, indexing="ij")
    return ndi.map_coordinates(field, [rows, columns], order=1, mode="constant")


def sheet_shadow(sheet: np.ndarray, fade: tuple[int, int, int, int] = PAGE_FADE) -> np.ndarray:
    """How much of each sheet pixel `tab_shadow` clears, 0..1: the dark pixels right of the rail, over the rows of `fade` (`PAGE_FADE`)."""
    height, width = sheet.shape[:2]
    x = PAGE_AT[0] + (np.arange(width) + 0.5) / K
    y = PAGE_AT[1] + (np.arange(height) + 0.5) / K
    wx = np.clip((x - (RAIL_END - 0.5)) / 0.5, 0, 1)
    wy = np.clip(np.minimum((y - fade[0]) / (fade[1] - fade[0]), (fade[3] - y) / (fade[3] - fade[2])), 0, 1)
    return (sheet[..., :3] @ LUMA < 60) * wx[None, :] * wy[:, None]


def tab_shadow(surface: np.ndarray, sheet: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """(the background with the tabs' cast shadow, the page sheet without its own shadow beyond the rail). The background darkens so that, under the tab parts' own shadow,
    the two together take `tab_field` of the light; the sheet's dark pixels right of the rail (its own cast shadow and the dark rim at its edge, of any alpha) go, else they lie over this as a second, stronger one."""
    target, parts = tab_field(), part_field()
    share = sample(np.clip(1 - (1 - target) / np.maximum(1 - parts, 1e-3), 0, 1), surface.shape[:2])
    shaded = surface.copy()
    shaded[..., :3] = np.rint(surface[..., :3] * (1 - share[..., None]))
    page = sheet.copy()
    page[..., 3] = np.rint(sheet[..., 3] * (1 - sheet_shadow(sheet)))
    return shaded, page


def shade_masters(masters: Path, out: Path) -> dict:
    """`tab_shadow` on an accepted background and sheet. Masters that carry it already are refused, read from the sheet's pixels: a shaded one has no dark pixel left where the
    shadow is cleared in full, and a second pass would darken the background twice."""
    names = ("backdrop.schematic_base.png", "fixture.schem_paper.png")
    paths = [masters / name for name in names]
    for path in paths:
        if not path.is_file():
            raise SurfaceError(f"{path} not found")
    if out.resolve() == masters.resolve():
        raise SurfaceError("the output folder must not be the masters folder")
    arrays = [np.asarray(Image.open(path).convert("RGBA"), float) for path in paths]
    if not np.any((sheet_shadow(arrays[1], PAGE_FADE_4352) >= 1) & (arrays[1][..., 3] > 0)):
        raise SurfaceError(f"{paths[1]} already carries the tabs' shadow")
    results = tab_shadow(*arrays)
    out.mkdir(parents=True, exist_ok=True)
    for name, array in zip(names, results):
        save(array, out / name)
    record = {"schema": "steamwoven-schematic-tab-shadow/1", "shadow": list(TAB_SHADOW), "inputs": {p.name: sha256(p) for p in paths},
              "outputs": {name: sha256(out / name) for name in names}}
    (out / "tab_shadow.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def clear_page_tail(masters: Path, out: Path) -> dict:
    """ARC-UI-4807: the page's own cast shadow below y 380, right of the rail's end, in a sheet that `shade_masters` (ARC-UI-4352) already shaded. Only the sheet changes (the
    background's shadow is in it already and stays): the dark pixels there go as `PAGE_FADE` says, the ones of the first pass's fade-out (y 377 to 380) the rest of the way.
    A sheet whose tail is clear already is refused."""
    path = masters / "fixture.schem_paper.png"
    if not path.is_file():
        raise SurfaceError(f"{path} not found")
    if out.resolve() == masters.resolve():
        raise SurfaceError("the output folder must not be the masters folder")
    sheet = np.asarray(Image.open(path).convert("RGBA"), float)
    old, new = sheet_shadow(sheet, PAGE_FADE_4352), sheet_shadow(sheet)
    if np.any((old >= 1) & (sheet[..., 3] > 0)):
        raise SurfaceError(f"{path} is not shaded by the first pass (tab-shadow) yet")
    if not np.any((new >= 1) & (old < 1) & (sheet[..., 3] > 0)):
        raise SurfaceError(f"{path} has no shadow left below the rail's lower end to clear")
    page = sheet.copy()
    page[..., 3] = np.rint(sheet[..., 3] * np.where(old < 1, (1 - new) / np.maximum(1 - old, 1e-6), 1.0))
    out.mkdir(parents=True, exist_ok=True)
    save(page, out / path.name)
    record = {"schema": "steamwoven-schematic-page-tail/1", "fade": list(PAGE_FADE), "inputs": {path.name: sha256(path)}, "outputs": {path.name: sha256(out / path.name)}}
    (out / "page_tail.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def to_lab(rgb: np.ndarray) -> np.ndarray:
    c = rgb / 255
    c = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    xyz = c @ np.array([[0.4124, 0.2126, 0.0193], [0.3576, 0.7152, 0.1192], [0.1805, 0.0722, 0.9505]]) / np.array([0.95047, 1.0, 1.08883])
    f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)


def from_lab(lab: np.ndarray) -> np.ndarray:
    fy = (lab[..., 0] + 16) / 116
    f = np.stack([fy + lab[..., 1] / 500, fy, fy - lab[..., 2] / 200], -1)
    xyz = np.where(f ** 3 > 0.008856, f ** 3, (f - 16 / 116) / 7.787) * np.array([0.95047, 1.0, 1.08883])
    c = np.clip(xyz @ np.array([[3.2406, -0.9689, 0.0557], [-1.5372, 1.8758, -0.2040], [-0.4986, 0.0415, 1.0570]]), 0, 1)
    return 255 * np.where(c <= 0.0031308, 12.92 * c, 1.055 * c ** (1 / 2.4) - 0.055)


def unit_mask(shape: tuple[int, int], rects, at=(0, 0), scale: float = 1.0) -> np.ndarray:
    """True inside the rectangles (window units) on a plane whose corner is `at` (units) with `scale` px per unit."""
    out = np.zeros(shape, bool)
    for x0, y0, x1, y1 in rects:
        left, top = max(round((x0 - at[0]) * scale), 0), max(round((y0 - at[1]) * scale), 0)
        out[top:max(round((y1 - at[1]) * scale), 0), left:max(round((x1 - at[0]) * scale), 0)] = True
    return out


def wood_stats(rgb: np.ndarray, mask: np.ndarray) -> dict:
    lab = to_lab(rgb)[mask]
    return {"L_mean": float(lab[:, 0].mean()), "L_std": float(lab[:, 0].std()), "a_mean": float(lab[:, 1].mean()), "b_mean": float(lab[:, 2].mean()),
            "rgb_mean": [round(float(v), 2) for v in rgb[mask].mean(0)]}


def fit_wood(wood: np.ndarray, target: dict) -> np.ndarray:
    """Shift and scale L and shift a, b so the whole surface has the original wood's mean colour and lightness spread."""
    lab = to_lab(wood)
    own = {"L": (lab[..., 0].mean(), lab[..., 0].std()), "a": lab[..., 1].mean(), "b": lab[..., 2].mean()}
    gain = target["L_std"] / max(own["L"][1], 1e-6)
    lab[..., 0] = np.clip(target["L_mean"] + (lab[..., 0] - own["L"][0]) * gain, 0, 100)
    lab[..., 1] += target["a_mean"] - own["a"]
    lab[..., 2] += target["b_mean"] - own["b"]
    return from_lab(lab)


def seam_ratio(image: np.ndarray, row: int, band: int = 8) -> float:
    """The step across a horizontal join over the mean step between neighbouring rows near it (the measure of `surface_metrics.join_seam`)."""
    def step(i: int) -> float:
        return float(np.abs(image[i] - image[i + 1]).mean())
    inside = np.mean([step(i) for i in range(row - band, row - 1)] + [step(i) for i in range(row, row + band)])
    return step(row - 1) / float(inside) if inside else 1.0


def ramp_edges(surface: np.ndarray, strips: np.ndarray) -> np.ndarray:
    """The outermost unit of the zone leans to the strip row beyond the join, so the strips' own edge lines meet the wood without a step (SWI-VER-5)."""
    out = surface.copy()
    for i, share in enumerate(EDGE_RAMP):
        out[i] = surface[i] * (1 - share) + strips[SCREEN_ZONE[0] - 1] * share
        out[-1 - i] = surface[-1 - i] * (1 - share) + strips[SCREEN_ZONE[1]] * share
    return out


def kit_screen(local_root: Path) -> np.ndarray:
    """The two HUD strip masters as the game places them (the strips' 41 and 159 units: 148 and 572 px), black between.

    Today's masters on purpose (ARC-UI-6101): the window backgrounds are laid between these strips, and the seam ratios measured with them must be those of the strips the game shows. The backgrounds keep
    their own light to the last row (ARC-UI-5925), so no pixel of theirs comes from here; only the wood of `surface`, which is no kit part since ARC-UI-5833, still leans to the strips."""
    out = np.zeros((2160, 2880, 3))
    for name, top, height in (("board.inttop", 0, SCREEN_ZONE[0]), ("board.intbotom", SCREEN_ZONE[1], 2160 - SCREEN_ZONE[1])):
        path = local_root / "masters" / f"{name}.png"
        if not path.is_file():
            raise SurfaceError(f"{path} not found")
        out[top:top + height] = np.asarray(Image.open(path).convert("RGB").resize((2880, height), Image.BILINEAR), float)
    return out


def seams_in(screen: np.ndarray, zone: np.ndarray) -> dict:
    placed = screen.copy()
    placed[SCREEN_ZONE[0]:SCREEN_ZONE[1]] = zone
    return {f"y={row}": round(seam_ratio(placed, row), 3) for row in SCREEN_ZONE}


def backdrop(wood: Image.Image, window: np.ndarray, window_alpha: np.ndarray, strips: np.ndarray) -> tuple[np.ndarray, dict]:
    if abs(wood.width / wood.height / (ZONE[0] / ZONE[1]) - 1) > 0.01:
        raise SurfaceError(f"the wood is {wood.width} x {wood.height}, not 2:1")
    plane = np.asarray(wood.convert("RGB").resize(ZONE, Image.LANCZOS), float)
    mask = (window_alpha > 250) & ~unit_mask(window.shape[:2], NOT_WOOD)
    original = wood_stats(window, mask)
    out = np.clip(np.rint(ramp_edges(fit_wood(plane, original), strips)), 0, 255)
    seams = seams_in(strips, out)
    return out, {"original_wood": original, "result_wood": wood_stats(out, np.ones(out.shape[:2], bool)),
                 "seams": seams, "seam_target": SEAM_TARGET, "seams_pass": max(seams.values()) <= SEAM_TARGET}


def plank_background(local_root: Path, out: Path) -> dict:
    """ARC-UI-5833: `backdrop.schematic_base` of the original's own plank (`plank.py`) under the upper strip's shade, its own light kept to the last row (ARC-UI-5925), with the tabs' cast shadow of `tab_shadow`."""
    from tools.steamwoven_ui.materials import plank
    strips = kit_screen(local_root)
    zone = np.clip(np.rint(plank.shaded(plank.load(local_root))), 0, 255)
    seams = seams_in(strips, zone)
    shaded, _page = tab_shadow(np.dstack([zone, np.full(zone.shape[:2], 255.0)]), np.zeros((PAGE_MASTER[1], PAGE_MASTER[0], 4)))
    out.mkdir(parents=True, exist_ok=True)
    path = out / "backdrop.schematic_base.png"
    save(shaded, path)
    record = {"schema": "steamwoven-schematic-plank/1", "seams": seams, "outputs": {path.name: sha256(path)}}
    (out / "schematic_plank.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def lowpass(values: np.ndarray, mask: np.ndarray, sigma: float) -> np.ndarray:
    """Gaussian of the masked pixels only (normalised), per channel; where no sample is near, the nearest sampled value."""
    weight = ndi.gaussian_filter(mask.astype(float), sigma)
    out = np.stack([ndi.gaussian_filter(values[..., c] * mask, sigma) for c in range(values.shape[-1])], -1) / np.maximum(weight, 1e-9)[..., None]
    far = weight < 0.02
    if far.any():
        nearest = ndi.distance_transform_edt(far, return_distances=False, return_indices=True)
        out = out[nearest[0], nearest[1]]
    return out


def line_mask(shape: tuple[int, int]) -> np.ndarray:
    """The ruled pixels of the window art (units) and one unit each side."""
    out = np.zeros(shape, bool)
    for x in GRID_X:
        out[:, x - 1:x + 2] = True
    for y in GRID_Y:
        out[y - 1:y + 2, :] = True
    return out


def inner(box, by: int = BOX_FRAME) -> tuple[int, int, int, int]:
    return box[0] + by, box[1] + by, box[2] - by, box[3] - by


def sheet_tone(page: np.ndarray) -> np.ndarray:
    """The original page's low frequencies (no lines, frames or bracket) over the whole window, at 1 px per unit; inside a component box, the box's own."""
    inside = unit_mask(page.shape[:2], [SHEET_EXTENT]) & (page @ LUMA > 90)
    inside &= ~line_mask(page.shape[:2]) & ~unit_mask(page.shape[:2], BOXES + (BRACKET,))
    tone = lowpass(page, inside, TONE_SIGMA)
    for box in BOXES:
        own = unit_mask(page.shape[:2], [inner(box)])
        tone[unit_mask(page.shape[:2], [box])] = lowpass(page, own, TONE_SIGMA / 2)[unit_mask(page.shape[:2], [box])]
    return tone


def paper(generated: Image.Image, accepted: np.ndarray, page: np.ndarray, tone_of: str = "original") -> tuple[np.ndarray, np.ndarray, dict]:
    """(the sheet RGBA, the mask of its paper pixels, numbers)."""
    width, height = PAGE_MASTER
    if abs(generated.width / generated.height / (width / height) - 1) > 0.01:
        raise SurfaceError(f"the paper is {generated.width} x {generated.height}, not {width}:{height}")
    if accepted.shape != (height, width, 4):
        raise SurfaceError(f"the accepted page part is {accepted.shape[1]} x {accepted.shape[0]}, not {width} x {height}")
    drawn = np.asarray(generated.convert("RGB").resize(PAGE_MASTER, Image.LANCZOS), float)
    key = (drawn[..., 2] > drawn[..., 1] + 3) & (drawn[..., 0] > 100)    # parchment is always redder than blue and green above blue; any pink is the ground's blend
    valid = ~ndi.binary_dilation(key, iterations=3)
    nearest = ndi.distance_transform_edt(~valid, return_distances=False, return_indices=True)
    drawn = drawn[nearest[0], nearest[1]]
    hole = unit_mask((height, width), [RECORD], PAGE_AT, K)
    hole = ndi.binary_dilation(hole, iterations=14)      # the pack frame's pale rim round the record's hole goes with it
    colour, alpha = accepted[..., :3].astype(float), accepted[..., 3].astype(float)
    sheet = ((alpha >= 250) & (colour @ LUMA > 70)) | hole
    sheet = ndi.binary_opening(sheet, iterations=1) | hole
    # tone: the low frequencies of the original page (or, for the alternative, of the accepted part), the generated sheet's own fibres
    tone = sheet_tone(page)
    ys = np.clip((np.arange(height) + 0.5) / K + PAGE_AT[1] - 0.5, 0, page.shape[0] - 1)
    xs = np.clip((np.arange(width) + 0.5) / K + PAGE_AT[0] - 0.5, 0, page.shape[1] - 1)
    grid = np.meshgrid(ys, xs, indexing="ij")
    original = np.stack([ndi.map_coordinates(tone[..., c], grid, order=1) for c in range(3)], -1)
    boxed = unit_mask((height, width), BOXES + (BRACKET,), PAGE_AT, K)
    if tone_of == "original":
        target = original
    else:
        # the accepted part's tone as a smooth difference from the original's (fitted outside the hole, so it carries into it)
        samples = sheet & ~hole & ~boxed & (colour @ LUMA > 120)
        gy, gx = np.mgrid[0:height, 0:width]
        basis = _basis(gx / K + PAGE_AT[0], gy / K + PAGE_AT[1])[..., :6]
        shift = np.linalg.lstsq(basis[samples][::7], (lowpass(colour, samples, 3 * K) - original)[samples][::7], rcond=None)[0]
        target = np.clip(original + basis @ shift, 0, 255)
    own = lowpass(drawn, sheet, TONE_SIGMA * K)
    fitted = np.clip(drawn + target - own, 0, 255)
    rgb = np.where(sheet[..., None], fitted, colour)
    # the component frames and the bracket: the accepted part's own golden strokes (far less blue than the paper beside them) over the new sheet
    golden = np.clip((ndi.median_filter(colour[..., 2], 41) - colour[..., 2] - 12) / 40, 0, 1)
    around = unit_mask((height, width), [BRACKET], PAGE_AT, K)
    thick = ndi.binary_opening((golden > 0.6) & around, structure=np.ones((7, 7)))   # the ruling is thinner than the bracket
    stroke = golden * around * ndi.binary_dilation(thick, iterations=2)
    for box in BOXES:
        ring = unit_mask((height, width), [box], PAGE_AT, K) & ~unit_mask((height, width), [inner(box)], PAGE_AT, K)
        stroke = np.maximum(stroke, golden * ring)
    rgb = rgb * (1 - stroke[..., None]) + colour * stroke[..., None]
    out = np.dstack([np.clip(np.rint(rgb), 0, 255), alpha])
    plain = sheet & ~boxed
    numbers = {"tone": tone_of, "sheet_rgb_mean": [round(float(v), 2) for v in out[..., :3][plain].mean(0)],
               "original_rgb_mean": [round(float(v), 2) for v in original[plain].mean(0)],
               "target_error_levels": [round(float(v), 2) for v in np.abs(lowpass(out[..., :3], plain, TONE_SIGMA * K) - target)[plain].mean(0)]}
    return out, sheet, numbers


def _basis(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    x0, y0, x1, y1 = SHEET_EXTENT
    u, v = (x - x0) / (x1 - x0), (y - y0) / (y1 - y0)
    return np.stack([np.ones_like(u), u, v, u * u, v * v, u * v, u ** 3, v ** 3, u * u * v, u * v * v, u ** 4, v ** 4], -1)


def fit_drop(page: np.ndarray) -> tuple[np.ndarray, int]:
    """The levels the original's lines take away, as a smooth field of the page position (least squares, outliers dropped twice)."""
    skip = unit_mask(page.shape[:2], BOXES + (BRACKET,)) | ~unit_mask(page.shape[:2], [SHEET_EXTENT])
    places, drops = [], []
    light = page @ LUMA > 90
    for x in GRID_X:
        for y in range(SHEET_EXTENT[1], SHEET_EXTENT[3]):
            if any(abs(y - line) <= 2 for line in GRID_Y) or skip[y, x] or not (light[y, x - 3] and light[y, x + 3]):
                continue
            places.append((x, y))
            drops.append((page[y, x - 3] + page[y, x + 3]) / 2 - page[y, x])
    for y in GRID_Y:
        for x in range(SHEET_EXTENT[0] + 3, SHEET_EXTENT[2] - 3):
            if any(abs(x - line) <= 2 for line in GRID_X) or skip[y, x] or not (light[y - 3, x] and light[y + 3, x]):
                continue
            places.append((x, y))
            drops.append((page[y - 3, x] + page[y + 3, x]) / 2 - page[y, x])
    places, drops = np.array(places, float), np.array(drops, float)
    keep = np.ones(len(drops), bool)
    for _ in range(3):
        basis = _basis(places[:, 0], places[:, 1])
        fit = np.linalg.lstsq(basis[keep], drops[keep], rcond=None)[0]
        error = np.abs(basis @ fit - drops).max(1)
        keep = error < max(np.percentile(error, 90), 20)
    return fit, len(drops)


def coverage(count: int, origin: float, lines: tuple[int, ...]) -> np.ndarray:
    """The share of each master pixel (1 / K units wide) the 1-unit lines cover."""
    low = origin + np.arange(count) / K
    total = np.zeros(count)
    for line in lines:
        total += np.clip(np.minimum(low + 1 / K, line + 1) - np.maximum(low, line), 0, None) * K
    return np.clip(total, 0, 1)


def grid_layer(page: np.ndarray, sheet: np.ndarray) -> tuple[np.ndarray, dict]:
    width, height = PAGE_MASTER
    fit, samples = fit_drop(page)
    xs = PAGE_AT[0] + (np.arange(width) + 0.5) / K
    ys = PAGE_AT[1] + (np.arange(height) + 0.5) / K
    x, y = np.meshgrid(xs, ys)
    x0, y0, x1, y1 = SHEET_EXTENT
    drop = np.clip(_basis(np.clip(x, x0, x1), np.clip(y, y0, y1)) @ fit, 0, 255)
    cover = 1 - (1 - coverage(width, PAGE_AT[0], GRID_X))[None, :] * (1 - coverage(height, PAGE_AT[1], GRID_Y))[:, None]
    inside = ndi.binary_erosion(sheet, iterations=2) & unit_mask((height, width), [SHEET_EXTENT], PAGE_AT, K)
    inside &= ~unit_mask((height, width), BOXES, PAGE_AT, K)
    layer = np.dstack([np.rint(drop), np.rint(cover * inside * 255)])
    return layer, {"line_samples": samples, "columns": len(GRID_X), "rows": len(GRID_Y),
                   "drop_at_centre": [round(float(v), 1) for v in drop[height // 2, width // 2]]}


def subtract(sheet: np.ndarray, grid: np.ndarray) -> np.ndarray:
    """What the subtracting layer shows over the sheet; alpha stays the sheet's."""
    rgb = np.clip(sheet[..., :3] - grid[..., :3] * grid[..., 3:4] / 255, 0, 255)
    return np.dstack([np.rint(rgb), sheet[..., 3]])


def save(array: np.ndarray, path: Path) -> None:
    if array.shape[-1] == 3:                           # a kit master is RGBA (SWI-KIT-2)
        array = np.dstack([array, np.full(array.shape[:2], 255.0)])
    Image.fromarray(array.astype(np.uint8), "RGBA").save(path)


def build(wood: Path, drawn_paper: Path, local_root: Path, out: Path, tone_of: str = "original") -> dict:
    accepted = pinned_source.path(local_root, tab_kit.PAGE_SOURCE, SurfaceError)
    for path in (wood, drawn_paper):
        if not path.is_file():
            raise SurfaceError(f"{path} not found")
    template, window, _ = schematic_run.common_page(local_root, schematic_run.schematic_arts())
    window = window.astype(float)
    frame = np.asarray(Image.open(schematic_run.frame_path(local_root, schematic_run.WINDOW_ART)).convert("RGBA"), float)
    page = window.copy()
    page[RECORD[1]:RECORD[3], RECORD[0]:RECORD[2]] = template
    surface, wood_numbers = backdrop(Image.open(wood), window, frame[..., 3], kit_screen(local_root))
    sheet, sheet_mask, paper_numbers = paper(Image.open(drawn_paper), np.asarray(Image.open(accepted).convert("RGBA")), page, tone_of)
    grid, grid_numbers = grid_layer(page, sheet_mask)
    surface, sheet = tab_shadow(surface, sheet)
    out.mkdir(parents=True, exist_ok=True)
    files = {"backdrop.schematic_base.png": surface, "fixture.schem_paper.png": sheet, "grid.schematic.png": grid,
             "preview.schem_page.png": subtract(sheet, grid)}
    for name, array in files.items():
        save(array, out / name)
    record = {"schema": "steamwoven-schematic-surface/1",
              "inputs": {p.name: sha256(p) for p in (wood, drawn_paper, accepted)},
              "outputs": {name: sha256(out / name) for name in files},
              "wood": wood_numbers, "paper": paper_numbers, "grid": grid_numbers}
    (out / "surface.json").write_text(json.dumps(record, indent=1) + "\n")
    return record
