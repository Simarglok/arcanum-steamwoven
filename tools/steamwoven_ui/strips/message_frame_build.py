"""ARC-UI-5834: the frame of the bottom strip's message window (art 354 `DialogueWindow`) rebuilt from the original's own picture, by rule, nothing generated.

    python3 -B tools/steamwoven_ui/strips/message_frame_build.py --out DIR [--local-root DIR]

(with the private venv of `schematic.py`: numpy, scipy, Pillow). Writes `hardware.dialoguewindow` (1476 x 384 px, the kit's master) and `dialoguewindow-f000` (1640 x 428 px, the same frame for the HD pack,
whose own frame holds two frames, one inside a blurred copy of the other), and `hardware.menu_window` (ARC-UI-6003): the menu screens' strip (art 335) has the same frame painted in, 196 units right and 51 down,
and this is it, with the colours of that art, moved inside its picture (`SHIFT`) because the game lays the picture 1.0 unit left and 0.8 above that place. The measure is the original:

- place: the brass is five units wide on every side, its field 389 x 91 units (`FIELD`), square inside and round outside;
- brass: across a side the original's five tones, read from the outer edge inward, joined to one moulding with clear lines; along a side its slow changes of light. The four sides meet in a mitre. Over it
  lies the kit's common wear (`brass.py`), and it keeps the original's mean colour;
- iron: the forged iron of the quantity pane (`iron_panes.forged`, ARC-UI-5994), so the panes and the frames of both strips are one metal
  (the menu strip's since ARC-UI-6091);
- light from the upper left (SWI-KIT-8): the original's black pixels under the brass and at the right end are a short soft shadow, no outline (L3).

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.materials import brass  # noqa: E402
from tools.steamwoven_ui.strips import top_strip_build as ts  # noqa: E402

ART, UNITS = "354-*/f0.png", (410, 107)
SIZES = {"hardware.dialoguewindow": (1476, 384), "dialoguewindow-f000": (1640, 428)}
PACK = "dialoguewindow-f000"
MENU, MENU_ART, MENU_AT = "hardware.menu_window", "335-*/f0.png", (196, 51)     # the part, the strip its frame is painted in, and where (units)
MENU_UNITS = (800, 159)
MENU_LAID = (702, 180)                                # master px of the strip's 2880 x 570: where the game lays the part (`SteamwovenKitComposer.MenuBottomLayers`)
SHIFT = (4, 3)                                        # master px: from there to the original's place, within 0.2 unit
OUTER = (5.0, 3.0, 404.0, 104.0)                      # units: the brass's outer edge (x0, y0, x1, y1)
WIDE = 5                                              # units: the brass
FIELD = (10.0, 8.0, 399.0, 99.0)                      # units: the black field
CLEAR = 2                                             # units beyond a corner where the side's own colours start
GLINT = (6.6, 4.9, 1.5, 0.75)                         # units, share: the white glint on the lit corner (x, y, reach, strength)
WEAR = 0.75                                           # of the common wear: the moulding's lines are one unit wide and stay lines
ROUND = 2.6                                           # units: the radius of the brass's outer corners
CORNER = 1.2                                          # units: the radius of the plate's one open corner, the upper left
BLACK = np.array([4.0, 0.0, 8.0])                     # the original's field
STEP = 0.32                                           # units: from one tone of the moulding to the next
MITRE = 0.35                                          # units: the softness of the mitre
SLOW = 1.2                                            # units: the softness along a side
FOOT = (0.55, 0.88)                                   # units, share: softness and depth of the shadow under and right of the brass
END = 408.2                                           # units: the plate's right end; the rest is its shadow
EDGE = 0.15                                           # of the common lit edge line: the original's moulding has its own, one unit inside the edge
LEMON, LESS = 0.86, 0.5                               # green over red: what lies above goes half way back, towards the kit's common brass (SWI-KIT-9)
AGED = (1.0, 1.22, 1.5)                               # a worn or dark spot of the brass is browner, not greener, as the original's dark brass is
LIP = {"top": 3, "left": 2}                           # units: the plate's lit upper and left edge, straight lines with worn bright pieces
LIP_SLOW, LIP_GRAIN = 0.45, 0.55                      # units along the lip; the share of the iron's grain on it
FOOT_IRON = np.array([25.0, 24.0, 25.0])              # the row of iron that shows under the brass
SS = 3                                                # samples a pixel each way


class FrameError(RuntimeError):
    pass


def original(local_root: Path) -> np.ndarray:
    found = sorted((local_root / "census" / "frames").glob(ART))
    if not found:
        raise FrameError(f"no frame of art 354 in {local_root / 'census' / 'frames'}")
    image = Image.open(found[0]).convert("RGBA")
    if image.size != UNITS:
        raise FrameError(f"art 354 is {image.size}, not {UNITS}")
    return np.asarray(image).astype(float)


def menu_original(local_root: Path) -> np.ndarray:
    """The frame as the menu strip shows it, as a picture like art 354's: the strip's black in the open corner is clear."""
    found = sorted((local_root / "census" / "frames").glob(MENU_ART))
    if not found:
        raise FrameError(f"no frame of art 335 in {local_root / 'census' / 'frames'}")
    image = Image.open(found[0]).convert("RGBA")
    if image.size != MENU_UNITS:
        raise FrameError(f"art 335 is {image.size}, not {MENU_UNITS}")
    left, top = MENU_AT
    art = np.asarray(image).astype(float)[top:top + UNITS[1], left:left + UNITS[0]].copy()
    art[0, 0, 3] = 0
    return art


def moved(picture: np.ndarray) -> np.ndarray:
    """The menu strip's part: the frame `SHIFT` px right and down. What leaves the picture is the black at its right end and foot; what comes in is clear, and the board is black there."""
    right, down = SHIFT
    out = np.zeros_like(picture)
    out[down:, right:] = picture[:-down, :-right]
    return out


def sides(art: np.ndarray) -> dict[str, np.ndarray]:
    """Per side the five tones from the outer edge inward: (5, length, 3), softened along the side; a corner's own pixels are the side's a little farther on: a dark step pixel stands in the inner corner of the original."""
    x0, y0, x1, y1 = (int(v) for v in OUTER)
    rgb = art[..., :3]
    cut = {"top": rgb[y0:y0 + WIDE], "bottom": rgb[y1 - WIDE:y1][::-1], "left": rgb[:, x0:x0 + WIDE].transpose(1, 0, 2), "right": rgb[:, x1 - WIDE:x1][:, ::-1].transpose(1, 0, 2)}
    out = {}
    for name, strip in cut.items():
        first, last = (x0, x1) if name in ("top", "bottom") else (y0, y1)
        strip = strip.copy()
        near, far = first + WIDE + CLEAR, last - WIDE - CLEAR
        strip[:, :near], strip[:, far:] = strip[:, near:near + 1], strip[:, far - 1:far]
        out[name] = np.dstack([ndi.gaussian_filter1d(strip[..., c], SLOW, axis=1, mode="nearest") for c in range(3)])
    return out


def moulding(strip: np.ndarray, depth: np.ndarray, at: np.ndarray) -> np.ndarray:
    """The side's colour at `depth` units from the outer edge and `at` units along it: each tone holds its unit, with a short even step to the next."""
    last = strip.shape[0] - 1
    place = np.clip(depth - 0.5, 0, last)
    low = np.minimum(np.floor(place).astype(int), last - 1)
    share = np.clip((place - low - 0.5) / STEP + 0.5, 0, 1)
    share = share * share * (3 - 2 * share)
    along = np.clip(at - 0.5, 0, strip.shape[1] - 1)
    return np.stack([ndi.map_coordinates(strip[..., c], [low, along], order=1, mode="nearest") * (1 - share)
                     + ndi.map_coordinates(strip[..., c], [low + 1, along], order=1, mode="nearest") * share for c in range(3)], -1)


def rounded(x: np.ndarray, y: np.ndarray, box: tuple, radius: float) -> np.ndarray:
    """How far inside a rounded rectangle a point lies, units (negative outside)."""
    dx, dy = np.abs(x - (box[0] + box[2]) / 2) - (box[2] - box[0]) / 2 + radius, np.abs(y - (box[1] + box[3]) / 2) - (box[3] - box[1]) / 2 + radius
    return radius - np.hypot(np.maximum(dx, 0), np.maximum(dy, 0)) - np.minimum(np.maximum(dx, dy), 0)


def boxed(image: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    return ts.resized(image, size, Image.BOX)


def lips(iron: np.ndarray, art: np.ndarray, x: np.ndarray, y: np.ndarray, grain: np.ndarray) -> np.ndarray:
    """The plate's lit upper and left edge laid on the iron; `grain` has a deviation of one."""
    for name, wide in LIP.items():
        lines = art[:wide + 1, :, :3] if name == "top" else art[:, :wide + 1, :3].transpose(1, 0, 2)
        lines = np.dstack([ndi.gaussian_filter1d(lines[..., c], LIP_SLOW, axis=1, mode="nearest") for c in range(3)])
        across, along = (y, x) if name == "top" else (x, y)
        lit = moulding(lines, across, along) * (1 + LIP_GRAIN * 0.12 * grain)[..., None]
        share = np.clip((wide - across) / 0.6 + 0.5, 0, 1) * (1 if name == "top" else np.clip(along - x, 0, 1))
        iron = iron * (1 - share[..., None]) + lit * share[..., None]
    return iron


def frame(art: np.ndarray, iron_fine: np.ndarray, size: tuple[int, int], forge: np.ndarray | None = None) -> np.ndarray:
    """The whole part, RGBA float, at `size` px. With `forge`, the relief of `iron_panes.relief`, its iron is that of the quantity pane."""
    kx, ky = size[0] / UNITS[0], size[1] / UNITS[1]
    ys, xs = np.mgrid[:size[1] * SS, :size[0] * SS]
    x, y = (xs + 0.5) / (kx * SS), (ys + 0.5) / (ky * SS)
    depth = rounded(x, y, OUTER, ROUND)
    away = {"left": x - OUTER[0], "right": OUTER[2] - x, "top": y - OUTER[1], "bottom": OUTER[3] - y}
    near = np.minimum.reduce(list(away.values()))
    weight = {name: np.clip(0.5 - (d - near) / (2 * MITRE), 0, 1) + 1e-9 for name, d in away.items()}
    total = sum(weight.values())
    tone = np.zeros((*x.shape, 3))
    for name, strip in sides(art).items():
        tone += moulding(strip, depth, x if name in ("top", "bottom") else y) * (weight[name] / total)[..., None]
    metal = np.clip(depth * kx * SS + 0.5, 0, 1)
    inside = np.clip(np.minimum.reduce([x - FIELD[0], FIELD[2] - x, y - FIELD[1], FIELD[3] - y]) * kx * SS + 0.5, 0, 1)
    metal, inside = boxed(metal, size), boxed(inside, size)
    tone = boxed(tone, size)

    # the iron: what the brass covers and its shadow at the foot are carried on from the iron beside them
    gy, gx = np.mgrid[:UNITS[1], :UNITS[0]]
    known = (art[..., 3] > 0) & ((gx < OUTER[0]) | (gx >= OUTER[2]) | (gy < OUTER[1])) & (gx < 408) & (gy != 105)
    grain = iron_fine[:size[1], :size[0]]
    if forge is None:
        iron = ts.sharp_iron(art[..., :3], known, grain, size)
    else:
        from tools.steamwoven_ui.strips import iron_panes  # noqa: PLC0415  (it imports this module)
        iron = iron_panes.forged(iron_panes.calm(art, known)[..., :3], known, forge, size, iron_panes.FORGE_AT)
    x, y = np.broadcast_arrays((np.arange(size[0]) + 0.5) / kx, ((np.arange(size[1]) + 0.5) / ky)[:, None])
    grain = np.clip(grain / grain.std(), -2.5, 2.5)
    iron = lips(iron, art, x, y, grain)
    low = np.clip((y - OUTER[3]) / 0.6 + 0.5, 0, 1) * np.clip((x - OUTER[0] + 0.5) / 2, 0, 1) * np.clip((OUTER[2] - x) / 2 + 0.5, 0, 1)
    iron = iron * (1 - low[..., None]) + FOOT_IRON * (1 + 0.12 * grain[..., None]) * low[..., None]
    soft, dark = FOOT
    shade = dark * np.clip(1 - (y - OUTER[3]) / 1.4, 0, 1) * (y > OUTER[3] - 1) * np.clip((x - OUTER[0]) / 3, 0, 1) * np.clip((OUTER[2] - x) / 3 + 0.5, 0, 1)
    shade = ndi.gaussian_filter(shade, soft * kx / 2)
    ends = np.clip((x - END) / 0.9 + 0.5, 0, 1) + np.clip((y - 105.9) / 0.9 + 0.5, 0, 1)
    shade = np.maximum(shade, 0.95 * np.clip(ends, 0, 1))
    iron = iron * (1 - shade[..., None]) + BLACK * shade[..., None]

    cover = np.clip(metal - inside, 0, 1)
    laid = brass.worn(tone, cover, at=(0, 0), strength=WEAR, edge=EDGE)
    change = (laid @ ts.LUMA + 1) / (tone @ ts.LUMA + 1)
    laid = toned(tone * change[..., None] ** np.array(AGED), art)
    deep = np.clip(2 * (laid[..., 0] - laid[..., 2]) / np.maximum(laid[..., 0], 1), 0, 1)      # a white glint stays white
    laid[..., 1] -= LESS * deep * np.maximum(laid[..., 1] - LEMON * laid[..., 0], 0)
    glint = GLINT[3] * np.exp(-((x - GLINT[0]) ** 2 + (y - GLINT[1]) ** 2) / GLINT[2] ** 2) * np.clip(laid @ ts.LUMA / 190 - 0.35, 0, 1)
    laid = laid + (255 - laid) * glint[..., None]
    picture = iron * (1 - metal[..., None]) + laid * metal[..., None]
    picture = picture * (1 - inside[..., None]) + BLACK * inside[..., None]
    corner = np.where((x < CORNER) & (y < CORNER), CORNER - np.hypot(CORNER - x, CORNER - y), CORNER)
    return np.dstack((picture, 255 * np.clip(corner * kx + 0.5, 0, 1)))


def toned(picture: np.ndarray, art: np.ndarray) -> np.ndarray:
    """The brass with one gain a colour, so that it keeps the original's mean colour."""
    gy, gx = np.mgrid[:UNITS[1], :UNITS[0]]
    x0, y0, x1, y1 = OUTER
    band = (gx >= x0) & (gx < x1) & (gy >= y0) & (gy < y1) & ~((gx >= FIELD[0]) & (gx < FIELD[2]) & (gy >= FIELD[1]) & (gy < FIELD[3]))
    return np.clip(picture * (art[band][:, :3].mean(0) / boxed(picture, UNITS)[band].mean(0)), 0, 255)


def with_originals_alpha(picture: np.ndarray, art: np.ndarray) -> np.ndarray:
    """The pack's frame: the game refuses one whose alpha is not the original's, pixel for pixel, so what the rounded corner opens beyond that is the strip's black."""
    k = picture.shape[0] // UNITS[1]
    alpha = np.repeat(np.repeat(art[..., 3], k, 0), k, 1)
    share = picture[..., 3:] / 255.0
    return np.dstack((np.rint(picture[..., :3] * share + BLACK * (1 - share)), alpha)).astype(np.uint8)


def build(local_root: Path, out: Path) -> dict:
    from tools.steamwoven_ui.strips import iron_panes  # noqa: PLC0415  (it imports this module)
    source = local_root / ts.IRON
    if not source.is_file() or ts.sha256(source) != ts.IRON_SHA:
        raise FrameError(f"{source} is not the iron this rule was measured on")
    art, menu = original(local_root), menu_original(local_root)
    fine = ts.fine_iron(ts.rgba(source, (ts.PLATE_W, ts.SIZE[1])))
    fine = ts.even_grain(fine, (max(h for _, h in SIZES.values()), max(w for w, _ in SIZES.values())))
    forge = iron_panes.pack_relief(local_root)
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    for name, size in SIZES.items():
        picture = np.rint(frame(art, fine, size, forge)).clip(0, 255).astype(np.uint8)
        if name == PACK:
            picture = with_originals_alpha(picture, art)
        picture[picture[..., 3] == 0] = 0
        path = out / f"{name}.png"
        Image.fromarray(picture, "RGBA").save(path)
        files[name] = hashlib.sha256(path.read_bytes()).hexdigest()
    picture = moved(np.rint(frame(menu, fine, SIZES["hardware.dialoguewindow"], forge)).clip(0, 255).astype(np.uint8))
    picture[picture[..., 3] == 0] = 0
    path = out / f"{MENU}.png"
    Image.fromarray(picture, "RGBA").save(path)
    files[MENU] = hashlib.sha256(path.read_bytes()).hexdigest()
    return {"tool": "message_frame_build.py", "field": FIELD, "files": files}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    args = parser.parse_args(argv)
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    record = build(args.local_root, args.out)
    (args.out / "message_frame.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    print(f"MESSAGE FRAME in {args.out}, field {record['field']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
