"""ARC-UI-6347: the key of a picture of another image service and the local repairs of it, before the schematic constructor (`schematic.py build`) cuts, fits and inks it.

The repairs of a record are data: the list `touch` in `prompts/schematic/other-service-touch.json`. Every place is a share of the picture's width and height, as in the request.

    {"do": "metal", "area": P, "axis": [A, B], "strength": S}   the marks along a tube run through: averaged along its axis (found between A and B degrees, + is clockwise), then thin strokes and pits
                                                                "run" (px, default 22) is how far the average reaches, "strokes" (0..1, default 1) how strong the new ones are
    {"do": "metal", "area": P, "strength": S}                   the same without an axis: fine grain is taken out, edges stay
    {"do": "engrave", "area": P, "top": [XY, XY], "bottom": [XY, XY], "lines": N}
                                                                a straight tube is ruled anew: its broad light and shade are the original picture's (`shade`), drawn with N pen lines
                                                                that run from the muzzle to the breech between the edges `top` and `bottom`, thicker where it is dark
    {"do": "soften", "area": P, "blur": PX}                     hard-edged islands of tone flow into each other; a fine speckle keeps the surface from being smooth
    {"do": "cover", "area": P, "light": L}                      a hole or a mark becomes surface: its tone runs in from the rim, L (0..1) brighter in the middle
    {"do": "tone", "area": P, "by": T, "below": L}              the area is made darker (T below 0) or lighter by a share, softly at its edge; `below`: only what is darker
                                                                than L (0..1), so that light parts in it stay
    {"do": "erase", "area": P}                                  a part that is too much becomes ground
    {"do": "copy", "area": P, "at": XY, "source": XY, "matrix": [[a, b], [c, d]], "keep": P, "raw": true}
                                                                the area is taken from round `source`: a step (x, y) from `at` is the step matrix * (x, y) there, in shares; or, for a
                                                                turned part, "scale": K (source px per px) and "turn": D degrees. `keep` stays as it was. `raw` takes it from the
                                                                picture as the service drew it, not as it is by then
    {"do": "disc", "at": XY, "radii": XY, "hub": XY, "source": XY, "source_radii": XY, "source_hub": XY, "raw": true}
                                                                a spoked disc seen from another side: rim on rim, hub on hub, every spoke stays straight
    {"do": "wear", "amount": S}                                 an even dark contour breaks, faint clouds and pits over the whole object

An area P is a polygon [[x, y], ...] or an ellipse {"centre": XY, "radii": XY, "inner": XY}, `inner` (optional) the radii of the hole of a ring. A repair joins its surroundings softly: nothing changes
more than about 2 units of the picture outside its area, except by `wear`. Only `cover`, `erase`, `copy` and `disc` change where the object is. Nothing here draws a part: what a repair paints comes from the picture itself, except the
shade of `engrave`, which is the original picture's. Same input, same output.
"""
from __future__ import annotations

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

SIZE = (1440, 1080)                      # working px: 4.8 per unit of the picture, more than the master's 3.6, so its edges are not the service's pixel steps
GREEN = (0, 255, 0)
GROUND_EXCESS = (0.08, 0.80)             # green above the other two channels, as a share of the ground's: from here a pixel is not all object, from there it is ground
EDGE_SOFTEN = 0.7                        # px: evens the steps a JPEG leaves in the edge
EDGE_BAND = (0.30, 0.90)                 # share of the matte that is empty and full after it: the cut moves inwards, off the darkened fringe
OWN_COLOUR = 0.6                         # a pixel at least this much object gives its own colour, the ground taken out; a paler one takes the nearest such pixel's
CRISP = (0.8, 1.3)                       # share and px: the strokes of 1152 x 864 px grow to the strength they have in the accepted drawings (fine detail 0.050), the same for every picture
FEATHER = 1.5                            # px: how softly a repair joins its surroundings
ENGRAVE_SHADE = (2.5, 0.45)              # units of the picture along and across a tube: the original's shade is evened this far, its paper grain goes
ENGRAVE_DEPTH = 0.40                     # light between a pen line and the gap beside it
CONTOUR = 4.0                            # px: the width of a drawn contour
PLACES = {"at", "source", "hub", "source_hub", "radii", "source_radii"}
TOOLS = {                                # repair -> the fields it needs, the fields it may have
    "metal": ({"area", "strength"}, {"axis", "run", "strokes"}), "soften": ({"area", "blur"}, set()),
    "engrave": ({"area", "top", "bottom", "lines"}, set()), "cover": ({"area"}, {"light"}), "tone": ({"area", "by"}, {"below"}), "erase": ({"area"}, set()),
    "copy": ({"area", "at", "source"}, {"matrix", "scale", "turn", "keep", "raw"}),
    "disc": ({"at", "radii", "hub", "source", "source_radii", "source_hub"}, {"raw"}), "wear": ({"amount"}, set())}


def check(touches: list[dict]) -> None:
    """Raise ValueError for a repair the module does not know or a place outside the picture."""
    def size(value, name):
        place(value, name)
        if not all(0 < float(v) for v in value):
            raise ValueError(f"touch {name}: radii {value} must be over 0")

    def place(value, name):
        if len(value) != 2 or not all(0 <= float(v) <= 1 for v in value):
            raise ValueError(f"touch {name}: {value} is not a place in the picture (shares 0..1)")

    for touch in touches:
        name = touch.get("do")
        fields = set(touch) - {"do", "why"}
        if name not in TOOLS or TOOLS[name][0] - fields or fields - TOOLS[name][0] - TOOLS[name][1] or ("matrix" in fields and fields & {"scale", "turn"}):
            raise ValueError(f"touch {name!r} with {sorted(fields)}: known are {sorted(TOOLS)}, each with its own fields")
        if name == "metal" and "axis" not in fields and fields & {"run", "strokes"}:
            raise ValueError("touch metal: run and strokes need an axis")
        for key in ("area", "keep"):
            if key in touch:
                area = touch[key]
                if isinstance(area, dict):
                    if not {"centre", "radii"} <= set(area) <= {"centre", "radii", "inner"}:
                        raise ValueError(f"touch {name}: an ellipse has centre, radii and perhaps inner, not {sorted(area)}")
                    place(area["centre"], name)
                    for part in set(area) - {"centre"}:
                        size(area[part], name)
                elif len(area) < 3:
                    raise ValueError(f"touch {name}: a polygon has at least three points")
                else:
                    for point in area:
                        place(point, name)
        for key in {"top", "bottom"} & fields:
            if len(touch[key]) != 2 or touch[key][0] == touch[key][1]:
                raise ValueError(f"touch {name}: {key} is an edge from one place to another")
            for point in touch[key]:
                place(point, name)
        if name == "engrave":
            top, bottom = (np.array(touch[key], float) for key in ("top", "bottom"))
            across = bottom - top
            if (top[1] - top[0]) @ (bottom[1] - bottom[0]) <= 0 or min(np.hypot(*side) for side in across) < 0.01 or across[0] @ across[1] <= 0:
                raise ValueError("touch engrave: top and bottom are two edges apart from each other, given in the same direction")
            if not isinstance(touch["lines"], int) or not 4 <= touch["lines"] <= 80:
                raise ValueError("touch engrave: lines is a whole number, 4..80")
        for key in PLACES & fields:
            (size if key.endswith("radii") else place)(touch[key], name)
        for hub, centre, radii in (("hub", "at", "radii"), ("source_hub", "source", "source_radii")):
            if hub in touch and np.hypot(*((np.array(touch[hub]) - touch[centre]) / touch[radii])) >= 0.95:
                raise ValueError(f"touch {name}: {hub} lies outside the rim")
        for key in ("strength", "light", "amount", "below", "strokes"):
            if key in touch and not 0 <= float(touch[key]) <= 1:
                raise ValueError(f"touch {name}: {key} {touch[key]} is not 0..1")
        if not 1 <= float(touch.get("run", 22)) <= 200 or not 1 <= float(touch.get("blur", 1)) <= 40:
            raise ValueError(f"touch {name}: run is 1..200 px, blur 1..40 px")
        if not -1 <= float(touch.get("by", 0)) <= 1:
            raise ValueError(f"touch {name}: by {touch['by']} is not -1..1")


def mask_of(area, shape: tuple[int, int]) -> np.ndarray:
    """The area's cover 0..1."""
    h, w = shape
    big = Image.new("L", (2 * w, 2 * h))
    draw = ImageDraw.Draw(big)
    if isinstance(area, dict):
        x, y = area["centre"]
        for (rx, ry), value in ((area["radii"], 255), (area.get("inner", (0, 0)), 0)):
            if rx:
                draw.ellipse([2 * (x - rx) * w, 2 * (y - ry) * h, 2 * (x + rx) * w, 2 * (y + ry) * h], fill=value)
    else:
        draw.polygon([(2 * x * w, 2 * y * h) for x, y in area], fill=255)
    return np.asarray(big.resize((w, h), Image.BOX), float) / 255


def key(picture: Image.Image) -> tuple[np.ndarray, np.ndarray]:
    """Colour (h, w, 3) and matte (h, w; 0..1) at `SIZE` of a picture on a flat green ground, whatever green it is. The colour is free of the ground, edge pixels included."""
    rgb = np.asarray(picture.convert("RGB").resize(SIZE, Image.LANCZOS), float)
    border = np.concatenate([rgb[:6].reshape(-1, 3), rgb[-6:].reshape(-1, 3), rgb[:, :6].reshape(-1, 3), rgb[:, -6:].reshape(-1, 3)])
    ground = np.median(border, axis=0)
    full = ground[1] - max(ground[0], ground[2])
    if full < 60:
        raise ValueError(f"the border of the picture ({ground[0]:.0f}, {ground[1]:.0f}, {ground[2]:.0f}) is not green: the background must be flat #00FF00")
    excess = (rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])) / full
    low, high = GROUND_EXCESS
    matte = 1 - np.clip((excess - low) / (high - low), 0, 1)
    if not (matte > 0.98).any():
        raise ValueError("the picture holds no object on its green ground")
    alpha = np.clip((ndi.gaussian_filter(matte, EDGE_SOFTEN) - EDGE_BAND[0]) / (EDGE_BAND[1] - EDGE_BAND[0]), 0, 1)
    own = matte >= OWN_COLOUR
    out = (rgb - ground * (1 - matte[..., None])) / np.maximum(matte, OWN_COLOUR)[..., None]    # what the object adds to the mix
    near = ndi.distance_transform_edt(~own, return_distances=False, return_indices=True)
    out = np.clip(out[near[0], near[1]], 0, 255)
    light = out.mean(-1)
    out = np.clip(out + (CRISP[0] * (light - ndi.gaussian_filter(light, CRISP[1])))[..., None], 0, 255)
    out[..., 1] = np.minimum(out[..., 1], np.maximum(out[..., 0], out[..., 2]))
    return out, alpha


def on_green(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    a = alpha[..., None]
    return Image.fromarray(np.clip(np.rint(rgb * a + np.array(GREEN, float) * (1 - a)), 0, 255).astype(np.uint8))


def _mean(values: np.ndarray, weight: np.ndarray, blur) -> np.ndarray:
    """`blur` over the weighted pixels only, per channel."""
    total = blur(weight) + 1e-3
    return np.stack([blur(values[..., c] * weight) / total for c in range(values.shape[2])], -1)


def _unit(noise: np.ndarray) -> np.ndarray:
    return noise / max(noise.std(), 1e-9)


def _pits(rng, where: np.ndarray, one_in: int, sigma) -> np.ndarray:
    points = np.argwhere(where)
    out = np.zeros(where.shape)
    if len(points):
        chosen = points[rng.choice(len(points), max(len(points) // one_in, 1), replace=False)]
        out[chosen[:, 0], chosen[:, 1]] = rng.uniform(0.4, 1, len(chosen))
        out = ndi.gaussian_filter(out, sigma)
        out /= out.max()
    return out


def _metal(rgb, alpha, touch, rng, raw):
    mask = mask_of(touch["area"], alpha.shape)
    inside = (mask > 0.5) & (alpha > 0.98)
    if not inside.any():
        raise ValueError("touch metal: the area holds no object")
    ys, xs = np.nonzero(inside)
    if "axis" in touch:
        cy, cx = ys.mean(), xs.mean()
        reach = int(np.hypot(np.ptp(ys), np.ptp(xs)) / 2) + 20
        v, u = np.mgrid[-reach:reach + 1, -reach:reach + 1].astype(float)

        def along(degrees, sigma, rgb):
            c, s = np.cos(np.radians(degrees)), np.sin(np.radians(degrees))
            at = [cy + u * s + v * c, cx + u * c - v * s]
            weight = ndi.map_coordinates(inside.astype(float), at, order=1)
            turned = np.stack([ndi.map_coordinates(rgb[..., i], at, order=1, mode="nearest") for i in range(rgb.shape[2])], -1)
            return _mean(turned, weight, lambda z: ndi.gaussian_filter1d(z, sigma, axis=1)), weight

        grey = rgb.mean(-1, keepdims=True)

        def sharp(degrees):                                          # along the true axis the bands of light stay sharpest
            smooth, weight = along(degrees, 40, grey)
            return float((np.diff(smooth.mean(-1), axis=0)[weight[1:] > 0.99] ** 2).mean())

        axis = max(np.arange(float(touch["axis"][0]), float(touch["axis"][1]) + 0.01, 0.5), key=sharp)
        surface, weight = along(axis, float(touch.get("run", 22)), rgb)
        thin = _unit(ndi.gaussian_filter(rng.normal(size=weight.shape), (0.7, 18)))
        gate = np.clip(_unit(ndi.gaussian_filter(rng.normal(size=weight.shape), (5, 30))) * 0.5 + 0.6, 0, 1.3)
        pits = _pits(rng, weight > 0.99, 900, (0.7, 1.3))
        surface = surface * (1 + float(touch.get("strokes", 1)) * (0.055 * thin * gate - 0.3 * pits))[..., None]
        c, s = np.cos(np.radians(axis)), np.sin(np.radians(axis))
        yy, xx = np.mgrid[:alpha.shape[0], :alpha.shape[1]].astype(float)
        back = [-(xx - cx) * s + (yy - cy) * c + reach, (xx - cx) * c + (yy - cy) * s + reach]
        surface = np.stack([ndi.map_coordinates(surface[..., i], back, order=1, mode="nearest") for i in range(3)], -1)
    else:
        y0, y1, x0, x1 = max(ys.min() - 20, 0), ys.max() + 21, max(xs.min() - 20, 0), xs.max() + 21
        surface = rgb.copy()
        part, solid = rgb[y0:y1, x0:x1], (alpha[y0:y1, x0:x1] > 0.98).astype(float)
        light = part.mean(-1)
        base = _mean(part, solid, lambda z: ndi.gaussian_filter(z, 1.0)).mean(-1)
        near = np.zeros_like(light)
        total = np.full_like(light, 1e-6)
        for dy in range(-6, 7):                                      # a joint bilateral mean: grain goes, rivets, bands and rims stay
            for dx in range(-6, 7):
                if dy * dy + dx * dx <= 36:
                    other, there = np.roll(light, (dy, dx), (0, 1)), np.roll(solid, (dy, dx), (0, 1))
                    weight = there * np.exp(-((np.roll(base, (dy, dx), (0, 1)) - base) / 22) ** 2 - (dy * dy + dx * dx) / 18)
                    near += other * weight
                    total += weight
        flat = near / total
        flat = np.where(total > 0.5, flat, light)
        pits = _pits(rng, inside[y0:y1, x0:x1], 700, 1.0)
        surface[y0:y1, x0:x1] = part * ((flat + 1) / (light + 1) * (1 - 0.25 * pits))[..., None]
    joined = ndi.gaussian_filter(ndi.binary_erosion(inside, iterations=2).astype(float), FEATHER) * inside
    f = (joined * float(touch["strength"]))[..., None]
    return rgb * (1 - f) + surface * f, alpha


def _engrave(rgb, alpha, touch, rng, raw, shade):
    if shade is None or not np.isfinite(shade).any():
        raise ValueError("touch engrave: needs the shade of the original picture")
    h, w = alpha.shape
    size = np.array([w, h], float)
    inside = (mask_of(touch["area"], alpha.shape) > 0.5) & (alpha > 0.98)
    if not inside.any():
        raise ValueError("touch engrave: the area holds no object")
    (a, b), (c, d) = (np.array(touch[k], float) * size for k in ("top", "bottom"))
    long, wide, lines = int(np.linalg.norm(b - a)), int(np.linalg.norm(c - a)), int(touch["lines"])
    # the tube laid flat: u 0..1 along it, v 0..1 from its top edge to its bottom edge; a little is added on every side
    pad = 0.12
    v, u = np.meshgrid(np.linspace(-pad, 1 + pad, 2 * wide), np.linspace(-pad, 1 + pad, long), indexing="ij")
    flat = (a + (b - a) * u[..., None]) * (1 - v[..., None]) + (c + (d - c) * u[..., None]) * v[..., None]
    grey = np.clip(shade, 0, 1)
    sy, sx = grey.shape[0] / h, grey.shape[1] / w

    def on_flat(z):
        return ndi.map_coordinates(z, [(flat[..., 1] + 0.5) * sy - 0.5, (flat[..., 0] + 0.5) * sx - 0.5], order=1, mode="nearest")

    tube = ndi.map_coordinates(inside.astype(float), [flat[..., 1], flat[..., 0]], order=1)
    known = on_flat(np.isfinite(shade).astype(float)) * tube
    unit = 1 / sx                                                    # px of one unit of the original
    blur = lambda z: ndi.gaussian_filter(z, (ENGRAVE_SHADE[1] * unit * 2, ENGRAVE_SHADE[0] * unit))
    tone = blur(on_flat(np.nan_to_num(grey)) * tube) / np.maximum(blur(known), 1e-3)
    # every line has a course, a pressure and breaks of its own
    index = v * lines
    wander = ndi.gaussian_filter1d(rng.normal(size=(lines * 3, long)), 60, axis=1)
    pressure = ndi.gaussian_filter1d(rng.normal(size=(lines * 3, long)), 9, axis=1)
    weight = rng.normal(size=(lines * 3, 1))
    wander, pressure = _unit(wander), _unit(pressure) + 0.8 * weight
    column = np.broadcast_to(np.arange(long), v.shape)
    row = np.clip(np.floor(index).astype(int) + lines, 0, lines * 3 - 1)
    off = np.abs(index - np.floor(index) - 0.5 - 0.13 * wander[row, column])    # from the middle of its line, in line steps
    ink = np.clip(1 - tone, 0, 1)
    half = np.clip(0.10 + 0.32 * ink + 0.075 * pressure[row, column], 0.0, 0.46)
    line = np.clip((half - off) / 0.16 + 0.5, 0, 1)
    # short slanting strokes across the lines, only in the shadows
    slant = (np.arange(long) / unit * 0.75 + index * 0.55)
    nick = np.clip((0.20 - np.abs(slant - np.floor(slant) - 0.5)) / 0.16 + 0.5, 0, 1) * np.clip(_unit(ndi.gaussian_filter(rng.normal(size=v.shape), (5, 12))) * 0.5 + 0.4, 0, 1)
    marks = line + 0.5 * nick * np.clip((ink - 0.45) / 0.3, 0, 1)
    even = lambda z: ndi.gaussian_filter(z, (1.2 * 2 * wide / lines, 8))
    marks = marks - even(marks)                                       # the strokes do not change the broad tone
    drawn = tone - ENGRAVE_DEPTH * marks * np.clip(ink / 0.45, 0.15, 1) * np.clip(tone / 0.30, 0.45, 1)
    # back to the picture: solve the two edges for (u, v) of every px
    yy, xx = np.nonzero(ndi.binary_dilation(inside, iterations=4))
    p = np.stack([xx, yy], -1).astype(float)
    s = np.full(len(p), 0.5)
    for _ in range(12):
        near, far = a + (c - a) * s[:, None], b + (d - b) * s[:, None]
        t = ((p - near) * (far - near)).sum(-1) / ((far - near) ** 2).sum(-1)
        upper, lower = a + (b - a) * t[:, None], c + (d - c) * t[:, None]
        s = ((p - upper) * (lower - upper)).sum(-1) / ((lower - upper) ** 2).sum(-1)
    back = [(s + pad) / (1 + 2 * pad) * (v.shape[0] - 1), (t + pad) / (1 + 2 * pad) * (v.shape[1] - 1)]
    light = np.zeros((h, w))
    light[yy, xx] = ndi.map_coordinates(drawn, back, order=1, mode="nearest")
    own = np.sort(rgb[inside].mean(-1)) / 255                        # the tones stay those of the drawing, so that the rest of it keeps its ink; only their places are new
    light[inside] = own[np.argsort(np.argsort(light[inside], kind="stable"), kind="stable")]
    light = np.where(inside, light, 0)
    hue = rgb[inside].mean(0) / max(rgb[inside].mean(), 1e-6)
    f = (ndi.gaussian_filter(ndi.binary_erosion(inside, iterations=1).astype(float), 0.8) * inside)[..., None]
    return rgb * (1 - f) + 255 * np.clip(light, 0, 1)[..., None] * hue * f, alpha


def _soften(rgb, alpha, touch, rng, raw):
    blur, solid = float(touch["blur"]), (alpha > 0.98).astype(float)
    smooth = _mean(rgb, solid, lambda z: ndi.gaussian_filter(z, blur))
    speckle = 0.6 * _unit(ndi.gaussian_filter(rng.normal(size=alpha.shape), 2.2)) + 0.5 * _unit(ndi.gaussian_filter(rng.normal(size=alpha.shape), 0.9))
    f = (ndi.gaussian_filter(mask_of(touch["area"], alpha.shape), 2 * FEATHER) * solid)[..., None]
    return rgb * (1 - f) + smooth * (1 + 0.16 * speckle)[..., None] * f, alpha


def _cover(rgb, alpha, touch, rng, raw):
    mask = mask_of(touch["area"], alpha.shape)
    hole = mask > 0.5
    ys, xs = np.nonzero(hole)
    cut = np.s_[max(ys.min() - 4, 0):ys.max() + 5, max(xs.min() - 4, 0):xs.max() + 5]
    inner, part = hole[cut], rgb[cut].copy()
    rim = ndi.binary_dilation(inner, iterations=2) & ~inner
    if (alpha[cut][rim] < 0.9).any():
        raise ValueError("touch cover: the area touches the ground; it must lie on the object with its whole rim")
    near = ndi.distance_transform_edt(inner, return_distances=False, return_indices=True)
    part = part[near[0], near[1]]
    for _ in range(3 * max(inner.shape)):                            # the tone of the rim runs in
        part[inner] = ndi.uniform_filter(part, (3, 3, 1))[inner]
    depth = ndi.distance_transform_edt(inner)
    part += (float(touch.get("light", 0)) * (depth / max(depth.max(), 1)) ** 0.7)[..., None] * (255 - part) * inner[..., None]
    grain = _unit(ndi.gaussian_filter(rng.normal(size=inner.shape), 0.8)) * 3.0
    out, matte = rgb.copy(), alpha.copy()
    soft = np.clip(ndi.gaussian_filter(inner.astype(float), 0.8), 0, 1)[..., None]
    out[cut] = out[cut] * (1 - soft) + (part + grain[..., None]) * soft
    matte[cut] = np.maximum(matte[cut], ndi.binary_dilation(inner, iterations=1))
    return out, matte


def _tone(rgb, alpha, touch, rng, raw):
    by = float(touch["by"])
    f = ndi.gaussian_filter(mask_of(touch["area"], alpha.shape), 2 * FEATHER) * abs(by)
    if "below" in touch:
        f = f * np.clip((float(touch["below"]) - rgb.mean(-1) / 255) / 0.12 + 0.5, 0, 1)
    f = f[..., None]
    return rgb * (1 - f) + (255 * f if by > 0 else 0), alpha


def _erase(rgb, alpha, touch, rng, raw):
    return rgb, alpha * (1 - mask_of(touch["area"], alpha.shape))


def _copy(rgb, alpha, touch, rng, raw):
    h, w = alpha.shape
    mask = mask_of(touch["area"], alpha.shape)
    if "keep" in touch:
        mask = mask * (1 - mask_of(touch["keep"], alpha.shape) * alpha)
    if "matrix" in touch:
        (a, b), (c, d) = touch["matrix"]
        b, c = b * w / h, c * h / w                                  # shares to px
    else:
        angle, scale = np.radians(float(touch.get("turn", 0))), float(touch.get("scale", 1))
        a, b, c, d = scale * np.cos(angle), -scale * np.sin(angle), scale * np.sin(angle), scale * np.cos(angle)
    yy, xx = np.mgrid[:h, :w].astype(float)
    dx, dy = xx - touch["at"][0] * w, yy - touch["at"][1] * h
    return _join(rgb, alpha, mask, *_sample(rgb, alpha, touch, raw, touch["source"][0] * w + a * dx + b * dy, touch["source"][1] * h + c * dx + d * dy))


def _disc(rgb, alpha, touch, rng, raw):
    h, w = alpha.shape
    size = np.array([w, h], float)
    yy, xx = np.mgrid[:h, :w].astype(float)
    at, radii, hub, source, source_radii, source_hub = (np.array(touch[k], float) for k in ("at", "radii", "hub", "source", "source_radii", "source_hub"))
    p = (np.stack([xx, yy], -1) / size - at) / radii                 # the rim is the unit circle, on both sides
    near, far = (hub - at) / radii, (source_hub - source) / source_radii
    step = p - near
    square = np.maximum((step ** 2).sum(-1), 1e-12)
    along = step @ near
    reach = (-along + np.sqrt(np.maximum(along ** 2 + square * (1 - near @ near), 0))) / square    # hub + reach * step is on the rim
    share = np.minimum(1 / np.maximum(reach, 1e-6), 1.2)[..., None]
    q = far + share * (near + reach[..., None] * step - far)
    spot = (q * source_radii + source) * size
    mask = mask_of({"centre": touch["at"], "radii": touch["radii"]}, alpha.shape)
    return _join(rgb, alpha, mask, *_sample(rgb, alpha, touch, raw, spot[..., 0], spot[..., 1]))


def _sample(rgb, alpha, touch, raw, x, y):
    """Colour and matte of the source picture at px (x, y)."""
    if touch.get("raw"):
        rgb, alpha = raw
    return np.stack([ndi.map_coordinates(rgb[..., i], [y, x], order=1, mode="nearest") for i in range(3)], -1), ndi.map_coordinates(alpha, [y, x], order=1)


def _join(rgb, alpha, mask, colour, matte):
    """The sampled picture in place of the old one under the mask."""
    soft = np.clip(ndi.gaussian_filter(mask, 0.6), 0, 1)
    out = alpha * (1 - soft) + matte * soft
    share = np.where(out > 1e-3, matte * soft / np.maximum(out, 1e-3), soft)[..., None]
    return rgb * (1 - share) + colour * share, out


def _wear(rgb, alpha, touch, rng, raw):
    amount, solid = float(touch["amount"]), alpha > 0.5
    shape = alpha.shape
    depth = ndi.distance_transform_edt(solid)
    line = np.clip(1 - depth / CONTOUR, 0, 1) * solid
    gaps = np.clip(0.5 - _unit(ndi.gaussian_filter(rng.normal(size=shape), 9)) * 0.5, 0, 1)
    inside = (depth > CONTOUR + 1).astype(float)
    beside = _mean(rgb, inside, lambda z: ndi.gaussian_filter(z, 5))
    have = np.clip(ndi.gaussian_filter(inside, 5) / 0.1, 0, 1)       # a wire has no inside: its line stays
    lighter = np.maximum(beside, rgb)                                # a pale rim stays too
    f = (np.clip(line * 1.6, 0, 1) * gaps * have * amount)[..., None]
    out = rgb * (1 - f) + lighter * f
    clouds = 0.6 * _unit(ndi.gaussian_filter(rng.normal(size=shape), 11)) + 0.5 * _unit(ndi.gaussian_filter(rng.normal(size=shape), 3.5))
    grain = _unit(ndi.gaussian_filter(rng.normal(size=shape), 0.9))
    pits = _pits(rng, depth > 3, 700, 1.1)
    shine = np.roll(pits, (1, 1), (0, 1))
    out = out * (1 + amount * (0.07 * clouds + 0.05 * grain - 0.35 * pits + 0.18 * shine) * solid)[..., None]
    return out, alpha


STEPS = {"metal": _metal, "engrave": _engrave, "soften": _soften, "cover": _cover, "tone": _tone, "erase": _erase, "copy": _copy, "disc": _disc, "wear": _wear}


def apply(rgb: np.ndarray, alpha: np.ndarray, touches: list[dict], seed: int, shade: np.ndarray | None = None) -> tuple[np.ndarray, np.ndarray]:
    """The repairs in their order, each with random marks of its own that depend only on the record and the place in the list. `shade`: the light (0..1) of
    the original picture, any size, NaN where it is not known; only `engrave` reads it."""
    check(touches)
    raw = rgb, alpha
    for number, touch in enumerate(touches):
        rgb, alpha = STEPS[touch["do"]](rgb, alpha, touch, np.random.default_rng([seed, number]), raw, *([shade] if touch["do"] == "engrave" else []))
        rgb = np.clip(rgb, 0, 255)
        rgb[..., 1] = np.minimum(rgb[..., 1], np.maximum(rgb[..., 0], rgb[..., 2]))
    return rgb, alpha


def drawing(picture: Image.Image, touches: list[dict], seed: int, shade: np.ndarray | None = None) -> Image.Image:
    """The picture of the service as the constructor takes it: 4:3 at `SIZE`, repaired, on pure green."""
    return on_green(*apply(*key(picture), touches, seed, shade))
