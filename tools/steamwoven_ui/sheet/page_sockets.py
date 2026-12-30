"""ARC-UI-3182: the centres of the black sockets in the character sheet's page masters, for the kit faces of the pages' round buttons.

    python3 -B tools/steamwoven_ui/sheet/page_sockets.py --masters DIR [--check]

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). The three page masters (`sheet.skills_window`, `sheet.disciplines_window`, `sheet.char_spells`, 846 x 1170 px, 3.6 px a unit)
carry a black disc under each round button of the page (`page_plate.py`, always hidden by the button). Its centre is found by a least squares fit of a disc with a soft edge (`sockets`). The viewer puts each kit face there
(`AreaKitRoundParts.PageSockets`). Against the centre of the original's dome in the part table (`AreaKitRoundParts.Parts`) it lies within 0.06 units on the skill groups and technologies (302 to 313), within 0.5 on the colleges. The
tool prints the table in the units of the page (top left of the page = 0, 0); `--check` compares it with the table in the source (tolerance 0.02 unit) and fails when a master changed.
No pixel of a master is in this file or in git: the numbers are.
"""
from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

K = 3.6
SRC = Path(__file__).resolve().parents[3] / "src" / "Arcanum.Presentation" / "AreaKitRoundParts.cs"
# art -> (master, the button's top left in page units, the table's dome centre in the art's units, the art size)
SKILL_TABS = [(21, 17), (75, 17), (129, 17), (185, 17)]
DISCIPLINE_TABS = [(8, 7), (34, 29), (61, 7), (88, 28), (116, 7), (142, 29), (171, 7), (198, 29)]
TAB_ROW_ONE = [13, 38, 63, 88, 113, 138, 162, 187]
TAB_ROW_TWO = [25, 50, 75, 100, 124, 149, 174, 199]
COLLEGE_ARTS = [11, 44, 38, 92, 50, 86, 56, 98, 62, 68, 74, 104, 110, 80, 116, 122]
DOME = {  # the part table's centres (AreaKitRoundParts.Parts), units from the art's corner
    302: (16.05, 16.15), 303: (16.45, 16.0), 304: (17.8, 16.1), 305: (15.65, 16.2),
    306: (15.8, 15.05), 307: (15.4, 14.95), 308: (16.6, 15.1), 309: (15.8, 14.95), 310: (15.6, 15.0), 311: (16.05, 14.9), 312: (15.9, 15.0), 313: (15.55, 14.9),
    11: (12.1, 11.8), 44: (12.1, 11.85), 38: (12.4, 11.9), 92: (11.85, 11.75), 50: (12.05, 11.8), 86: (11.75, 11.85), 56: (11.8, 11.75), 98: (11.5, 11.8),
    62: (11.8, 11.85), 68: (12.45, 11.85), 74: (11.8, 11.75), 104: (12.0, 11.85), 110: (12.25, 11.85), 80: (11.75, 11.75), 116: (11.7, 11.9), 122: (11.85, 11.8),
}


def places() -> dict[int, tuple[str, float, float]]:
    out: dict[int, tuple[str, float, float]] = {}
    for i, (x, y) in enumerate(SKILL_TABS):
        out[302 + i] = ("sheet.skills_window", x + DOME[302 + i][0], y + DOME[302 + i][1])
    for i, (x, y) in enumerate(DISCIPLINE_TABS):
        out[306 + i] = ("sheet.disciplines_window", x + DOME[306 + i][0], y + DOME[306 + i][1])
    for c, art in enumerate(COLLEGE_ARTS):
        x, y = (TAB_ROW_ONE[c], 15) if c < 8 else (TAB_ROW_TWO[c - 8], 40)
        out[art] = ("sheet.char_spells", x + DOME[art][0], y + DOME[art][1])
    return out


def fit(xs: np.ndarray, ys: np.ndarray) -> tuple[float, float, float]:
    a = np.c_[2 * xs, 2 * ys, np.ones(len(xs))]
    c = np.linalg.lstsq(a, xs ** 2 + ys ** 2, rcond=None)[0]
    return float(c[0]), float(c[1]), float(np.sqrt(c[2] + c[0] ** 2 + c[1] ** 2))


def sockets(masters: Path) -> dict[int, tuple[float, float, float]]:
    """Per socket: a disc model (dark inside, the iron's brightness outside, the edge a logistic step of width w) fitted by least squares to the page's luminance inside 18 units of the table's centre (a neighbour's socket lies farther
    than that): the centre does not depend on a threshold or on how soft the edge is."""
    from scipy.optimize import least_squares

    pages: dict[str, np.ndarray] = {}
    result: dict[int, tuple[float, float, float]] = {}
    for art, (name, cx, cy) in places().items():
        if name not in pages:
            im = np.asarray(Image.open(masters / f"{name}.png").convert("RGBA")).astype(float)
            pages[name] = im[..., :3] @ np.array([.299, .587, .114])
        lum = pages[name]
        x0, y0 = int((cx - 18) * K), int((cy - 18) * K)
        x1, y1 = int((cx + 18) * K), int((cy + 18) * K)
        sub = lum[max(0, y0):y1, max(0, x0):x1]
        yy, xx = np.mgrid[max(0, y0):max(0, y0) + sub.shape[0], max(0, x0):max(0, x0) + sub.shape[1]]
        inside = np.hypot(xx - cx * K, yy - cy * K) < 18 * K

        def model(p):
            fx, fy, r, w, dark, bright = p
            d = np.hypot(xx - fx, yy - fy)
            return dark + (bright - dark) / (1 + np.exp(np.clip(-(d - r) / max(w, .3), -50, 50)))

        fit0 = [cx * K, cy * K, 14 * K, 2.0, float(np.percentile(sub, 5)), float(np.percentile(sub, 90))]
        sol = least_squares(lambda p: ((model(p) - sub) * inside).ravel(), fit0, loss="soft_l1", f_scale=15)
        fx, fy, r = sol.x[:3]
        result[art] = ((fx + .5) / K, (fy + .5) / K, r / K)
    return result


def source_table() -> dict[int, tuple[float, float]]:
    text = SRC.read_text(encoding="utf-8")
    block = text[text.index("PageSockets = new()"):]
    return {int(a): (float(x), float(y)) for a, x, y in re.findall(r"\[(\d+)\] = \(([\d.]+)f, ([\d.]+)f\)", block[:block.index("};")])}


TAB_FIELD = (748, 15, 795, 60)      # the ground round the schematics tab's well, sheet units
TAB_MIDDLE = (770.0, 37.0)          # the middle of the tab's rectangle, 32 x 32 units at (754, 21)
WELL_BLACK = 6                      # sum of the channels: the well is flat black; the dark grain of the wood beside it reaches 20 to 40 (ARC-DEV-6109)
WELL_SIDE = (30.0, 40.0)            # units: what the well may measure on either side (34.7 on the installed master)
WELL_FILL = 0.7                     # least share of its box a whole well covers (a round one 0.79)


class WellError(Exception):
    pass


def tab_568(masters: Path) -> tuple[float, float]:
    """The shift of the schematics tab's face (art 568, 32 x 32 units at (754, 21), the face fills its rectangle) that puts its centre in the well of `backdrop.char_maint`: well centre less the rectangle's centre.
    The well is the largest connected black area of `TAB_FIELD` (a dark spot of the wood beside it is another one), its centre the mean of its pixels. An area that is not of the well's size is an error, not a place."""
    bd = np.asarray(Image.open(masters / "backdrop.char_maint.png").convert("RGB")).astype(float)
    left, top, right, bottom = (int(v * K) for v in TAB_FIELD)      # whole px: the corner of the field is counted in px, not taken as its round number of units
    spots, count = ndi.label(bd[top:bottom, left:right].sum(2) < WELL_BLACK)
    if not count:
        raise WellError("no black well under the schemes tab")
    ys, xs = np.where(spots == 1 + int(np.argmax(np.bincount(spots.ravel())[1:])))
    sides = (np.ptp(xs) + 1) / K, (np.ptp(ys) + 1) / K
    if not all(WELL_SIDE[0] <= side <= WELL_SIDE[1] for side in sides):
        raise WellError(f"the largest black area under the schemes tab is {sides[0]:.1f} x {sides[1]:.1f} units, the well {WELL_SIDE[0]:g} to {WELL_SIDE[1]:g}")
    if len(xs) < WELL_FILL * (np.ptp(xs) + 1) * (np.ptp(ys) + 1):
        raise WellError("the largest black area under the schemes tab is no whole well: something is drawn in it")
    return float((left + xs.mean() + .5) / K - TAB_MIDDLE[0]), float((top + ys.mean() + .5) / K - TAB_MIDDLE[1])


def tab_finding(tab: tuple[float, float], view: str) -> str | None:
    """What is wrong with the shift in the viewer's source `view`, with the line it should hold; None when it is the well's within 0.02 units."""
    m = re.search(r"SchemesTabFaceShift = new\((-?[\d.]+)f, (-?[\d.]+)f\)", view)
    if m and all(abs(float(own) - want) <= .02 for own, want in zip(m.groups(), tab)):
        return None
    off = f", {np.hypot(float(m[1]) - tab[0], float(m[2]) - tab[1]):.2f} units off" if m else ""
    return f"MISMATCH schemes tab shift: source {m.groups() if m else None}{off}; the line for the code: SchemesTabFaceShift = new({tab[0]:.2f}f, {tab[1]:.2f}f);"


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--masters", required=True)
    ap.add_argument("--check", action="store_true")
    args = ap.parse_args(argv)
    found = sockets(Path(args.masters))
    tab, wrong = None, None
    try:
        tab = tab_568(Path(args.masters))
    except WellError as error:         # the other sockets are still compared or printed
        wrong = f"schemes tab: {error}"
    if not args.check:
        print(f"        // {wrong}" if tab is None else f"        // schemes tab 568 face shift: ({tab[0]:.2f}f, {tab[1]:.2f}f)")
        for art in sorted(found):
            x, y, r = found[art]
            print(f"        [{art}] = ({x:.2f}f, {y:.2f}f),  // radius {r:.2f}")
        return 1 if wrong else 0
    table = source_table()
    bad = [art for art in found if art not in table or abs(table[art][0] - found[art][0]) > .02 or abs(table[art][1] - found[art][1]) > .02]
    for art in bad:
        print(f"MISMATCH art {art}: source {table.get(art)} master ({found[art][0]:.2f}, {found[art][1]:.2f})")
    view = (Path(__file__).resolve().parents[3] / "src" / "Arcanum.Godot" / "Character/AreaCharacterSheetArtView.cs").read_text(encoding="utf-8")
    wrong = wrong or tab_finding(tab, view)
    if wrong:
        print(wrong)
    print("page sockets: " + ("FAIL" if bad or wrong else f"OK ({len(found)} sockets, schemes tab shift)"))
    return 1 if bad or wrong else 0


if __name__ == "__main__":
    sys.exit(main())
