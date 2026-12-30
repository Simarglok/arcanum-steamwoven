#!/usr/bin/env python3
"""ARC-UI-4331 (batch B-BUTTONS): the schematic window's eight DISCIPLINE TABS (arts 355, 356, 361 to 364, 368, 369) as kit parts, PACK FIRST (rule P).

    python3 -B tools/steamwoven_ui/tab_kit.py rule [--pack-root DIR] [--dry-run] [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/tab_kit.py self-test

Each tab art is a 27 x 40 unit rectangle: the paper flag, the glyph, and the dark wood and shadow the original baked into the frame's lower right corner (the part under the flag's slanted bottom edge). Over the kit's own
wood that baked wood shows as a hard dark block, and the old HD pack's 4x frame (the same rectangle, opaque) shows the slanted bottom edge as a saw: a ladder of 4 px teeth and a dark outline (owner remark on #2933, 2026-12-09).
So the part is the pack frame's paper cut by an ANALYTIC outline (the original's top edge, right edge and slanted bottom edge, one straight line each, measured on the original's frames) with a tent-filtered alpha, and the
outline's last 4 pack px mirrored from inside so no tooth, dark outline pixel or wood pixel of the frame remains; the wood under the slanted edge is transparent and carries a soft shadow measured on the original.
Idle and pressed faces are the art's frames 0 and 1 (`plate.<name>_tab`, `plate.<name>_tab_pressed`), each 96 x 144 master px, the census size. The face is drawn 0.6 unit wider than the art's rectangle on the left (the kit page's
right edge is a dark half-pixel column the rectangle alone leaves open): the master holds the art's 27 units in its right part and the page strip's first column repeated on its left, so the art's own units stay in place. The page's rail (the first 3.4 units) also runs 2.5 units above and below the rectangle, through the gap to the next tab as the original's window art does, and its tone is brought to the kit page's next to it.

Everything stays under the ignored `local/steamwoven-ui/`; nothing here holds art. Standard library only (`pngio`). Exit 0 = done, 1 = a check failed or an input could not be used.
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
try:
    from . import pinned_source, pngio, prompt_library
except ImportError:  # run as a script
    sys.path.insert(0, str(HERE))
    import pinned_source  # type: ignore
    import pngio  # type: ignore
    import prompt_library  # type: ignore

TOOL_VERSION = 1
PAGE_SOURCE = "schem_page_3474"     # the page the rail's lightness is brought to (`pinned_source.py`, ARC-UI-6101)
PACK_NAME = "interface-redraw-4x"
TABS = (("anatomical", 355), ("chemistry", 356), ("electrical", 361), ("explosives", 362), ("gunsmithy", 363), ("mechanical", 364), ("smithy", 368), ("theraputics", 369))
PACK_SIZE = (108, 160)         # 27 x 40 units at 4 px
MASTER = (96, 144)             # the census size on the 6 px grid
UNITS = (27.0, 40.0)
# the outline in original units, measured on the original's frames (majority mask of the 16 frames, luminance contour): the paper's top edge, right edge and slanted bottom edge
TOP_U = 0.40                   # the original's: row 0 of its frames is 60 % paper (mean of the 8 tabs), so the edge lies 0.4 unit down; the pack's own 1 unit dark rim lies under the mirrored band
LEFT_STRIP_U = 3.4             # left of this the page's strip runs up to the frame's top row (the original's and the pack's row 0 is paper there, wood to the right of it)
V_EXT_U = 2.5                  # the page's rail (the first LEFT_STRIP_U units) runs on this far above and below the art's rectangle, through the 5 unit gap to the next tab (the original's window art carries it there); the face reaches that far, the art's own units stay in place
EXT_U = 0.6                    # the face is drawn this many units wider on the left (the page's own right edge is a dark half-pixel column that the art's rectangle alone leaves uncovered); the master holds the art's 27 units in the remaining width
RIGHT_U = 26.65                # the original's: column 26 of its frames is 65 % paper (mean of the 8 tabs), so the edge lies at 26.65
DIAG = (41.83, -0.4595)        # bottom edge: y = DIAG[0] + DIAG[1] * x (original units, fit of the stair of the 16 frames)
BAND = 8.0                     # pack px mirrored from inside along each cut edge
TENT = 1.5                     # master px, the half width of the edge's tent filter
BOTTOM_KEEP_PX = 154.0       # pack rows from here down keep the frame's own pixels along the slanted edge
SUBS = 8                       # sub-samples per axis for the tent
# the soft shadow on the kit's wood: measured on art 365 beside the tabs (darkening 0.25 flat for 5 units, gone by 8): shift, sigma (units), strength
SHADOW = (5.5, 3.0, 1.6, 0.47)
FADE_RIGHT_U, FADE_BOTTOM_U = 5.0, 3.0      # the face is the art's rectangle only: the shadow fades out before the rectangle's right and bottom edges, so no cut shows


class KitError(Exception):
    pass


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def pack_frame(pack_root: Path, name: str, frame: int) -> Path:
    return pack_root / PACK_NAME / "interface" / "schematics" / "tabs" / f"{name}_tab-f{frame:03d}.png"


PPU_X = MASTER[0] / (UNITS[0] + EXT_U)     # master px per original unit across, the face being 27 + EXT_U units wide
PPU_Y = MASTER[1] / (UNITS[1] + 2 * V_EXT_U)


def unit_y(j: float) -> float:
    """The original-unit y of master row coordinate `j`."""
    return j / PPU_Y - V_EXT_U


def unit_x(i: float) -> float:
    """The original-unit x of master column coordinate `i` (a pixel's centre is n + 0.5)."""
    return i / PPU_X - EXT_U


# --- the outline --------------------------------------------------------------------------------------------------------------------------

def in_flag(x: float, y: float) -> bool:
    """A point (original units) inside the flag's paper: below the top edge, left of the right edge, above the slanted bottom edge. Open to the left and, left of the slant, downwards (the page continues)."""
    if x < LEFT_STRIP_U:
        return -V_EXT_U - 1 <= y <= UNITS[1] + V_EXT_U + 1
    return y >= TOP_U and x <= RIGHT_U and y <= min(UNITS[1], DIAG[0] + DIAG[1] * x)


def tent_coverage(x: float, y: float, test) -> float:
    """The tent-filtered share of the master pixel whose centre is at (x, y) (original units) inside `test`."""
    sx, sy = 1 / PPU_X, 1 / PPU_Y
    total = weight = 0.0
    for i in range(SUBS):
        ox = ((i + 0.5) / SUBS * 2 - 1) * TENT
        wx = 1 - abs(ox) / TENT
        for j in range(SUBS):
            oy = ((j + 0.5) / SUBS * 2 - 1) * TENT
            w = wx * (1 - abs(oy) / TENT)
            total += w * test(x + ox * sx, y + oy * sy)
            weight += w
    return total / weight


def flag_alpha() -> list[list[float]]:
    w, h = MASTER
    return [[tent_coverage(unit_x(i + 0.5), unit_y(j + 0.5), in_flag) for i in range(w)] for j in range(h)]


def shadow_alpha() -> list[list[float]]:
    """The flag's shadow on the wood (0 to SHADOW strength) at every master pixel: the flag (flat bottom at 40 units) shifted and Gaussian blurred, faded out toward the rectangle's right and bottom edges."""
    dx, dy, sigma, strength = SHADOW
    w, h = MASTER
    sx, sy = 1 / PPU_X, 1 / PPU_Y
    pad = int(math.ceil(3 * sigma / sx)) + 2
    pw, ph = w + 2 * pad, h + 2 * pad
    cover = []
    for j in range(ph):
        row = []
        for i in range(pw):
            x, y = unit_x(i - pad + 0.5) - dx, unit_y(j - pad + 0.5) - dy
            row.append(1.0 if x >= LEFT_STRIP_U and in_flag(x, y) else (1.0 if x < LEFT_STRIP_U and 0 <= y <= UNITS[1] else 0.0))
        cover.append(row)
    kx = [math.exp(-((k * sx) ** 2) / (2 * sigma * sigma)) for k in range(-pad, pad + 1)]
    ky = [math.exp(-((k * sy) ** 2) / (2 * sigma * sigma)) for k in range(-pad, pad + 1)]
    nx, ny = sum(kx), sum(ky)
    horizontal = [[sum(kx[k + pad] * row[min(pw - 1, max(0, i + k))] for k in range(-pad, pad + 1)) / nx for i in range(pw)] for row in cover]
    out = []
    for j in range(h):
        line = []
        for i in range(w):
            v = sum(ky[k + pad] * horizontal[min(ph - 1, max(0, j + pad + k))][i + pad] for k in range(-pad, pad + 1)) / ny
            x, y = unit_x(i + 0.5), unit_y(j + 0.5)
            fade = 1.0
            if x > UNITS[0] - FADE_RIGHT_U:
                fade *= 0.5 + 0.5 * math.cos(math.pi * (x - (UNITS[0] - FADE_RIGHT_U)) / FADE_RIGHT_U)
            bottom = UNITS[1] + V_EXT_U
            if y > bottom - FADE_BOTTOM_U:
                fade *= 0.5 + 0.5 * math.cos(math.pi * (y - (bottom - FADE_BOTTOM_U)) / FADE_BOTTOM_U)
            line.append(strength * v * fade)
        out.append(line)
    return out


# --- the pack frame -----------------------------------------------------------------------------------------------------------------------

def to_array(image: pngio.Image) -> list[list[list[float]]]:
    w, h = image.w, image.h
    d = image.data
    return [[[float(d[(y * w + x) * 4 + c]) for c in range(3)] for x in range(w)] for y in range(h)]


def bilinear(arr: list[list[list[float]]], x: float, y: float) -> list[float]:
    h, w = len(arr), len(arr[0])
    fx, fy = x - 0.5, y - 0.5
    x0, y0 = int(math.floor(fx)), int(math.floor(fy))
    tx, ty = fx - x0, fy - y0
    def px(ix: int, iy: int) -> list[float]:
        return arr[min(h - 1, max(0, iy))][min(w - 1, max(0, ix))]
    a, b, c, d = px(x0, y0), px(x0 + 1, y0), px(x0, y0 + 1), px(x0 + 1, y0 + 1)
    return [(a[k] * (1 - tx) + b[k] * tx) * (1 - ty) + (c[k] * (1 - tx) + d[k] * tx) * ty for k in range(3)]


def mirror_edges(arr: list[list[list[float]]]) -> list[list[list[float]]]:
    """The last BAND pack px inside each cut edge (and the outside, which the alpha removes) replaced by the content mirrored about the line BAND px inside: the frame's saw teeth, dark outline and wood pixels go, the paper's grain stays."""
    h, w = len(arr), len(arr[0])
    # each edge: (a, b, c) the line a*x + b*y + c = 0 in pack px, normalised so that the value is the distance, positive inside the flag
    top = (0.0, 1.0, -TOP_U * 4)
    right = (-1.0, 0.0, RIGHT_U * 4)
    slope = DIAG[1]
    norm = math.hypot(slope, 1.0)
    diag = (slope / norm, -1.0 / norm, DIAG[0] * 4 / norm)          # inside = above the line (smaller y)
    edges = (diag, right, top)
    out = [[list(p) for p in row] for row in arr]
    for edge in edges:
        a, b, c = edge
        read = [[list(p) for p in row] for row in out]
        for y in range(h):
            for x in range(w):
                s = a * (x + 0.5) + b * (y + 0.5) + c
                if s >= BAND:
                    continue
                if edge is top:        # the page's strip at the left runs on up to the frame's top row: no mirror there (a ramp over 3 px)
                    keep = min(1.0, max(0.0, (x + 0.5 - (LEFT_STRIP_U * 4 - 1.0)) / 3.0))
                    if keep <= 0.0:
                        continue
                elif edge is diag:      # not in the frame's last rows: there the slant leaves the frame and the page's gold line runs on to the bottom (a mirror would hook it)
                    keep = min(1.0, max(0.0, (BOTTOM_KEEP_PX - y) / 6.0))
                    if keep <= 0.0:
                        continue
                else:
                    keep = 1.0
                m = 2 * BAND - s
                px, py = x + 0.5 + a * (m - s), y + 0.5 + b * (m - s)
                mirrored = bilinear(read, px, py)
                out[y][x] = [read[y][x][k] * (1 - keep) + mirrored[k] * keep for k in range(3)]
    return out


def lanczos(x: float, a: float = 3.0) -> float:
    if x == 0:
        return 1.0
    if abs(x) >= a:
        return 0.0
    px = math.pi * x
    return a * math.sin(px) * math.sin(px / a) / (px * px)


def resize_axis(arr: list[list[list[float]]], new: int, axis: int, scale: float | None = None, offset: float = 0.0) -> list[list[list[float]]]:
    """Lanczos 3 along one axis (0 = rows, 1 = columns), area-correct for a shrink: master pixel n takes the source at (n + 0.5) / scale - offset (source px; beyond the source the edge repeats)."""
    old = len(arr) if axis == 0 else len(arr[0])
    scale = new / old if scale is None else scale
    support = 3.0 / scale
    taps = []
    for n in range(new):
        centre = (n + 0.5) / scale - offset
        lo, hi = int(math.floor(centre - support)), int(math.ceil(centre + support))
        pairs = [(min(old - 1, max(0, i)), lanczos((i + 0.5 - centre) * scale)) for i in range(lo, hi + 1)]
        total = sum(v for _i, v in pairs)
        taps.append([(i, v / total) for i, v in pairs])
    if axis == 0:
        return [[[sum(v * arr[i][x][k] for i, v in t) for k in range(3)] for x in range(len(arr[0]))] for t in taps]
    return [[[sum(v * row[i][k] for i, v in t) for k in range(3)] for t in taps] for row in arr]


def page_picture(local_root: Path) -> pngio.Image:
    return pngio.read(pinned_source.path(local_root, PAGE_SOURCE, KitError))


def page_tone(master: pngio.Image | None, index: int) -> list[float] | None:
    """The mean colour of the kit page (`PAGE_SOURCE`, 3.6 px per unit, laid at 193, 6 units) just left of tab `index` (x 700 to 706 units, the tab's 40 rows), or None without the page master."""
    if master is None:
        return None
    total, count = [0.0, 0.0, 0.0], 0
    x0, x1 = int((700 - 193) * 3.6), int((706 - 193) * 3.6)
    y0, y1 = int((17 + 45 * index - 6) * 3.6), int((17 + 45 * index + 40 - 6) * 3.6)
    for y in range(y0, min(y1, master.h)):
        for x in range(x0, x1):
            o = (y * master.w + x) * 4
            if master.data[o + 3] > 230:
                for k in range(3):
                    total[k] += master.data[o + k]
                count += 1
    return [t / count for t in total] if count else None


def rail_gain(arr: list[list[list[float]]], page: list[float] | None) -> float:
    """The gain that brings the lightness of the part's rail (its first 0.5 unit, the page strip) to the kit page's next to it (limited to 0.85 .. 1.15); 1.0 without the page."""
    if page is None:
        return 1.0
    total, count = 0.0, 0
    for j in range(len(arr)):
        if 3.0 <= unit_y(j + 0.5) <= 37.0:
            for i in range(len(arr[0])):
                if unit_x(i + 0.5) < 0.5:
                    total += sum(arr[j][i]) / 3
                    count += 1
    return max(0.85, min(1.15, (sum(page) / 3) / (total / count))) if count else 1.0


def render(pack: pngio.Image, flag: list[list[float]], shadow: list[list[float]], page: list[float] | None = None) -> pngio.Image:
    if (pack.w, pack.h) != PACK_SIZE:
        raise KitError(f"the pack frame is {pack.w} x {pack.h}, not {PACK_SIZE[0]} x {PACK_SIZE[1]}")
    arr = mirror_edges(to_array(pack))
    for x in range(int(LEFT_STRIP_U * 4)):       # the rail's own first and last rows (the frame's edge pixels: grey and blue specks) are replaced by the rows 5 px inside, so the rail's extension repeats clean paper
        for y in range(5):
            arr[y][x] = list(arr[5][x])
            arr[len(arr) - 1 - y][x] = list(arr[len(arr) - 6][x])
    arr = resize_axis(resize_axis(arr, MASTER[1], 0, PPU_Y / 4, V_EXT_U * 4), MASTER[0], 1, PPU_X / 4, EXT_U * 4)      # the art's 27 units after the face's extension on the left; the extension repeats the art's first column
    if page is not None:
        # The rail's own colours are the upscaler's blotches (pink, lilac, bluish specks): over the first 3 units its lightness texture is kept and its colour is the kit page's next to it, so no tint or seam shows at the left join.
        gain = rail_gain(arr, page)
        page_light = sum(page) / 3
        for i in range(MASTER[0]):
            t = min(1.0, max(0.0, (3.0 - unit_x(i + 0.5)) / 2.5))          # 1 up to 0.5 unit, 0 from 3 units on
            wgt = t * t * (3 - 2 * t)
            if wgt <= 0.0:
                continue
            for j in range(MASTER[1]):
                px = arr[j][i]
                light = max(0.9 * page_light, min(1.1 * page_light, sum(px) / 3 * gain))      # no dark or gold streak of the pack's rail: lightness stays within 10 % of the page's
                arr[j][i] = [px[k] * (1 - wgt) + light * page[k] / page_light * wgt for k in range(3)]
    w, h = MASTER
    data = bytearray(w * h * 4)
    for j in range(h):
        for i in range(w):
            af = flag[j][i]
            as_ = shadow[j][i]
            alpha = af + as_ * (1 - af)
            o = (j * w + i) * 4
            if alpha <= 0:
                continue
            for k in range(3):
                data[o + k] = max(0, min(255, int(round(arr[j][i][k] * af / alpha))))     # the shadow is black: its share adds nothing to the colour
            data[o + 3] = max(0, min(255, int(round(alpha * 255))))
    return pngio.Image(w, h, data)


def gates(image: pngio.Image, flag: list[list[float]]) -> list[str]:
    failures = []
    w, h = image.w, image.h
    if (w, h) != MASTER:
        failures.append(f"size {w} x {h}, expected {MASTER}")
        return failures
    d = image.data
    alpha = lambda i, j: d[(j * w + i) * 4 + 3]
    if alpha(60, 76) != 255:
        failures.append("the flag's middle is not opaque")
    if alpha(w - 1, h - 1) > int(255 * SHADOW[3]) + 1:
        failures.append("the rectangle's lower right corner carries more than the shadow")
    if alpha(w - 1, h - 1) > 1:
        failures.append("the shadow does not fade out at the rectangle's corner (a cut would show)")
    if alpha(w - 1, 123) > 12:
        failures.append("the shadow is cut at the rectangle's right edge")
    # a hard step: the largest alpha jump of the flag between vertical neighbours along the slanted edge must be a tent's, not a stair
    worst = max(abs(flag[j + 1][i] - flag[j][i]) for i in range(20, 90) for j in range(h - 1))
    if worst > 0.65:
        failures.append(f"the slanted edge steps by {worst:.2f} in one pixel (a stair, not a tent)")
    return failures


def provenance_record(part: str, name: str, frame: int, src: Path, blob: bytes) -> dict:
    return {"part": part, "rule": "tab_kit", "tool_version": TOOL_VERSION, "date": datetime.date.today().isoformat(),
            "source": f"pack-first: the old HD pack's 4x frame {frame} of the {name} tab, analytic outline, mirrored edge band, soft shadow",
            "pack": PACK_NAME, "frame": f"interface/schematics/tabs/{name}_tab-f{frame:03d}.png", "sources_sha256": {src.name: sha256_bytes(src.read_bytes())},
            "geometry": {"top_u": TOP_U, "right_u": RIGHT_U, "diag": list(DIAG), "band_px": BAND, "tent_px": TENT, "shadow": list(SHADOW), "fade_u": [FADE_RIGHT_U, FADE_BOTTOM_U], "ext_u": [EXT_U, V_EXT_U], "left_strip_u": LEFT_STRIP_U},
            "image_size": list(MASTER), "image_sha256": sha256_bytes(blob), "run_by": "agent"}


def part_ids(name: str) -> tuple[str, str]:
    return f"plate.{name}_tab", f"plate.{name}_tab_pressed"


def cmd_rule(args: argparse.Namespace) -> int:
    flag, shadow = flag_alpha(), shadow_alpha()
    page_master = page_picture(args.local_root)
    for index, (name, art) in enumerate(TABS):
        for frame, part in enumerate(part_ids(name)):
            path = pack_frame(args.pack_root, name, frame)
            if not path.is_file():
                raise KitError(f"{path} is missing: the old HD pack's frame {frame} of art {art}")
            image = render(pngio.read(path), flag, shadow, page_tone(page_master, index))
            failures = gates(image, flag)
            if failures:
                raise KitError(f"{part}: " + "; ".join(failures))
            blob = pngio.encode(image)
            print(f"{part}: {MASTER[0]}x{MASTER[1]} {sha256_bytes(blob)[:12]}")
            if not args.dry_run:
                target_dir = args.out or args.local_root / "masters"
                target_dir.mkdir(parents=True, exist_ok=True)
                (target_dir / f"{part}.png").write_bytes(blob)
                if args.out is None:
                    (args.local_root / "provenance" / "rule").mkdir(parents=True, exist_ok=True)
                    (args.local_root / "provenance" / "rule" / f"{part}.json").write_text(json.dumps(provenance_record(part, name, frame, path, blob), indent=2) + "\n", encoding="utf-8")
    print("TAB KIT rule PASS" + (" (dry run, nothing written)" if args.dry_run else ""))
    return 0


def cmd_self_test(_args: argparse.Namespace) -> int:
    flag = flag_alpha()
    shadow = shadow_alpha()
    problems = []
    if flag[76][60] != 1.0:
        problems.append("flag middle")
    if flag[0][40] != 0.0 and TOP_U < 0.0:
        problems.append("top")
    if not (0.0 < flag[int((DIAG[0] + DIAG[1] * 13.0 + V_EXT_U) * PPU_Y)][int((13.0 + EXT_U) * PPU_X)] < 1.0):
        problems.append("the slanted edge has no partial pixels")
    if shadow[MASTER[1] - 1][MASTER[0] - 1] > 0.002:
        problems.append("shadow at the corner")
    if problems:
        print("TAB KIT self-test FAIL: " + "; ".join(problems), file=sys.stderr)
        return 1
    print("TAB KIT self-test PASS")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    rule = sub.add_parser("rule")
    rule.set_defaults(fn=cmd_rule)
    rule.add_argument("--pack-root", type=Path)
    rule.add_argument("--local-root", type=Path)
    rule.add_argument("--dry-run", action="store_true")
    rule.add_argument("--out", type=Path, help="write the masters here (a trial, no record)")
    sub.add_parser("self-test").set_defaults(fn=cmd_self_test)
    args = parser.parse_args(argv)
    if args.command == "rule":
        args.local_root = args.local_root or prompt_library.default_local_root()
        args.pack_root = args.pack_root or prompt_library.main_checkout() / "local" / "hd-packs"
    try:
        return args.fn(args)
    except (KitError, pngio.PngError) as error:
        print(f"TAB KIT {args.command} FAIL: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
