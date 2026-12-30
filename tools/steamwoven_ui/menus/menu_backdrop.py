"""ARC-UI-2934: the window backgrounds of the two-strip menu screens (census BD-G: save and load, pre-made characters, new character, race, portrait and name), the save preview's cover and the socket rings.

    python3 -B tools/steamwoven_ui/menus/menu_backdrop.py inputs --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/menus/menu_backdrop.py build [--out DIR] [--shown DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/menus/menu_backdrop.py buttons --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/menus/menu_backdrop.py self-test

Run with the private venv of `schematic.py` (numpy, scipy, Pillow). Everything is written only into an ignored `local/` folder.

The original is the measure: every fitting (brass frames, black fields, knot band, bars, lugs) is the original's own, at its own place, in high resolution, on the original's one plank (`plank.py`).

- `inputs` writes the original's arts at one pixel a unit, cleaned: art 748 is laid into the hole of art 745 (so the frame of the preview is one picture and its two halves meet), and no lens, ring or
  dome is left in (`CLEANED`). Two runs of Real-ESRGAN over these pictures (`realesrgan-ncnn-vulkan -s 4`, models `realesrgan-x4plus` and `realesrgan-x4plus-anime`) are pinned by hash (`ENLARGED`).
- `build` takes the fittings from the enlarged pictures, half and half, and corrects them toward the original's tone. The wood is the plank; the shadows on it are the original's own, measured as the
  light the art leaves on the plank (`shade_of`). So nothing of the wood is enlarged art, and each shadow has the original's place, shape and depth.
- `hardware.saveshotcover` (art 748) is a cut of the same picture as `backdrop.saveloadbackground`; the oval is open.
- The rings of the sockets are parts of their own (`RINGS`; owner decision 2026-12-11: no ring in a background), round by construction: the original's ring, turned about its fitted middle. `--shown`
  writes the backgrounds once more with the rings (and the kit's lens ring over a black lens) at their places, for a look at the window as it will be when the viewer draws the rings; those files are never masters.

- The brass has the kit's common wear (`brass.py`, SWI-KIT-9) and keeps the original's mean light and dark colours (`brass_toned`).
- Where no art shows the plank bare, the plank is made up; there a window takes the grain of its own art (`own_figure`).
- The buttons in the sockets, arts 32, 283 and 284 (`FACES`): a clean dome, the symbol and the states; the piece of ring painted into those arts is left out.

No original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.inventory import family_backdrop as fb  # noqa: E402
from tools.steamwoven_ui.materials.brass import worn  # noqa: E402
from tools.steamwoven_ui.controls import disc_kit  # noqa: E402
from tools.steamwoven_ui.materials import plank  # noqa: E402
from tools.steamwoven_ui.schematics import schematic_surface as ss  # noqa: E402

K, UNITS, ZONE, LUMA = plank.K, plank.UNITS, plank.ZONE, plank.LUMA
FRAMES = {322: "322-CharRace_Base", 333: "333-PortName_Base", 745: "745-SaveLoadBackground", 765: "765-CreateCharacterBase", 766: "766-PreGenCharacterBase"}
MASTERS = {322: "backdrop.charrace_base", 333: "backdrop.portname_base", 745: "backdrop.saveloadbackground", 765: "backdrop.createcharacterbase", 766: "backdrop.pregencharacterbase"}
COVER, COVER_FRAME, COVER_AT, COVER_UNITS, COVER_PX = "hardware.saveshotcover", "748-SaveShotCover", (281, 55), (468, 300), (1686, 1080)
LENS = (128.5, 54.5, 50.0)                       # art 745's lens: middle and the radius its ring and shadow reach, units
LENS_RING = ("hardware.lens_ring", 128.39, 53.45)     # the kit's ring and the middle of the original's, fitted on art 745
SPECK = (766, 193, 770, 197)                    # x0, y0, x1, y1: a stray light pixel on the preview frame's right clasp in art 745
MOUTH = 1.2                                      # units: how far a socket's black reaches under its ring


class MenuError(Exception):
    """An input that cannot be used."""


@dataclass(frozen=True)
class Ring:
    """A socket's ring in an art: its middle and the radius of its bright ridge, units."""
    part: str
    art: int
    x: float
    y: float
    radius: float


DELETE, PORTRAIT, CHOICE, BAR = "hardware.delete_ring", "hardware.portrait_ring", "hardware.choice_ring", "hardware.bar_ring"
# Fitted on the arts at one pixel a unit: `radius` is the inner edge of the brass, where the socket's black ends. The eight rings of 16.40 agree within 0.03 units, and so do the six of 11.50.
RINGS = (Ring(DELETE, 745, 131.61, 372.10, 18.47),
         Ring(PORTRAIT, 765, 57.29, 91.07, 16.40), Ring(PORTRAIT, 765, 259.29, 91.08, 16.40), Ring(PORTRAIT, 766, 57.27, 91.06, 16.40), Ring(PORTRAIT, 766, 259.27, 91.06, 16.40),
         Ring(CHOICE, 322, 221.29, 344.06, 16.40), Ring(CHOICE, 322, 301.29, 344.07, 16.40), Ring(CHOICE, 333, 594.29, 339.07, 16.40), Ring(CHOICE, 333, 687.29, 339.06, 16.40),
         Ring(BAR, 765, 52.42, 250.20, 11.50), Ring(BAR, 765, 266.44, 251.22, 11.50), Ring(BAR, 765, 52.42, 300.20, 11.50), Ring(BAR, 765, 266.44, 301.22, 11.50),
         Ring(BAR, 765, 52.42, 351.21, 11.50), Ring(BAR, 765, 266.44, 351.22, 11.50))
# the ring parts made here: the ring they are taken from, the reach of the brass and of the shadow beyond the inner edge (units)
RING_PARTS = {DELETE: (RINGS[0], 2.4, 8.0), PORTRAIT: (RINGS[3], 1.9, 5.0), CHOICE: (RINGS[7], 2.1, 9.0), BAR: (RINGS[9], 1.7, 2.5)}
TOUCH = {DELETE: 2.0}                             # units: see `ring_part` (ARC-UI-5932)
FACES = ("big_grn_l", "big_grn_r", "cncl_big", "done_big", "cler_big")     # the buttons in these sockets and in those of the bottom strip's panes (arts 298 and 200, ARC-UI-5932): `plate.<name>`, remade without the piece of ring painted into arts 283, 284, 32, 33 and 201
# The signs, units of the button's frame, read from the original's pixels: the outline, the lit sign's glow (middle and reach) and brighter red, and how far the sign sinks when pressed.
ARROW = ((8.0, 15.5), (15.0, 8.5), (15.0, 12.0), (22.0, 12.0), (22.0, 19.0), (15.0, 19.0), (15.0, 22.5))
BAR_LONG, BAR_WIDE = 5.75, 1.9                   # half the length and half the width of a bar of the cross along each axis
CROSS = tuple((17.5 + x, 17.5 + y) for x, y in (
    (-BAR_LONG + BAR_WIDE, -BAR_LONG - BAR_WIDE), (0, -2 * BAR_WIDE), (BAR_LONG - BAR_WIDE, -BAR_LONG - BAR_WIDE), (BAR_LONG + BAR_WIDE, -BAR_LONG + BAR_WIDE), (2 * BAR_WIDE, 0),
    (BAR_LONG + BAR_WIDE, BAR_LONG - BAR_WIDE), (BAR_LONG - BAR_WIDE, BAR_LONG + BAR_WIDE), (0, 2 * BAR_WIDE), (-BAR_LONG + BAR_WIDE, BAR_LONG + BAR_WIDE),
    (-BAR_LONG - BAR_WIDE, BAR_LONG - BAR_WIDE), (-2 * BAR_WIDE, 0), (-BAR_LONG - BAR_WIDE, -BAR_LONG + BAR_WIDE)))
SIGN_EDGE, SIGN_MESH, SIGN_FINE = (0.35, 0.65), 0.75, 8     # units: how far the dark and the light edge reach, the mesh's step; the drawing's own scale


@dataclass(frozen=True)
class Inks:
    """A sign's colours, read from the original's pixels: two at rest (of the mean of the original's two), the lit sign's darker one (the brighter is in `SIGNS`), its glow in the middle, and the dark and the light edge at rest and lit."""
    rest: tuple
    lit: tuple
    glow: tuple
    dark: tuple
    light: tuple


RED = Inks(((118, 0, 24), (154, 0, 31)), (152, 0, 20), ((190, 70, 84), (255, 160, 160)), ((5, 3, 0), (58, 0, 0)), ((108, 104, 72), (160, 92, 73)))
GREEN = Inks(((10, 61, 11), (17, 84, 17)), (20, 74, 18), ((96, 134, 80), (166, 222, 142)), ((5, 5, 0), (12, 34, 6)), ((92, 98, 62), (56, 92, 40)))
YELLOW = Inks(((78, 75, 0), (94, 90, 0)), (78, 75, 0), ((86, 82, 0), (156, 150, 0)), ((5, 5, 0), (14, 13, 0)), ((75, 77, 44), (75, 80, 36)))


def arc(x: float, y: float, radius: float, start: float, end: float) -> tuple:
    """The points of an arc, degrees, y down."""
    return tuple((x + radius * np.cos(t), y + radius * np.sin(t)) for t in np.radians(np.linspace(start, end, max(3, int(abs(end - start) / 5)))))


BUTTON = arc(16.5, 17.5, 6.7, 0, 355)                                       # Done: a round lamp; lit it is half a unit wider
# Clear: the arrow turned back, traced along the outline of the sign of art 201 (its outer curve, its inner curve, the head) and laid on that sign's middle (ARC-UI-6169)
BENT = ((11.44, 16.15), (12.67, 14.77), (14.07, 13.54), (15.61, 12.52), (17.21, 11.7), (18.9, 11.06), (20.69, 10.83), (22.45, 11.28), (24.02, 12.27), (25.27, 13.65), (25.97, 15.36), (26.08, 17.21), (25.82, 19.05), (25.21, 20.8), (24.3, 22.42), (23.33, 24.0), (22.34, 25.57), (21.31, 27.1), (18.86, 24.0), (19.76, 22.86), (20.62, 21.7), (21.37, 20.47), (21.91, 19.14), (22.2, 17.76), (22.23, 16.3), (21.56, 15.1), (20.1, 14.83), (18.65, 15.18), (17.3, 15.75), (16.06, 16.52), (14.95, 17.43), (13.91, 18.4), (17.46, 21.92), (7.99, 21.92), (7.99, 12.57))
SIGNS = {"big_grn_l": ((ARROW, (15.5, 15.5, 4.6), (255, 0, 0)), 0.0), "big_grn_r": ((tuple((31.0 - x, y) for x, y in ARROW), (15.5, 15.5, 4.6), (255, 59, 59)), 0.0), "cncl_big": ((CROSS, (17.5, 17.5, 5.2), (255, 0, 0)), 1.0),
         "done_big": ((BUTTON, (16.5, 17.5, 7.2), (46, 112, 15), GREEN, 0.5), 1.0), "cler_big": ((BENT, (17.0, 17.5, 9.0), (130, 125, 0), YELLOW), 1.0)}
FACE_LIGHT, FACE_SOFT, FACE_WELL = 4.0, 0.12, 0.6   # degrees round the dome; units along the radius; units: the black rim of the face
RING_LIGHT = 7.0                                 # degrees: the ring's light is smoothed this much round it
BARS = (30, 226, 292, 384)                       # x0, y0, x1, y1: the three lower bars; art 766 has them without the domes and rings of art 765
# Rivets, as the art and the middle and radius in units: too small for the enlarger, so each is a round dome whose light is fitted to the original's own pixels.
RIVETS = {745: ((103.95, 356.0, 2.8), (103.95, 387.0, 2.8), (158.95, 357.0, 2.8), (158.95, 388.0, 2.8)),
          765: ((85.8, 76.0, 2.8), (85.8, 108.0, 2.8), (233.8, 74.0, 2.8), (233.8, 106.0, 2.8), (317.6, 17.3, 1.7), (769.9, 17.3, 1.7), (317.6, 150.5, 1.7), (769.9, 150.5, 1.7)),
          322: ((508.3, 14.9, 1.8), (620.3, 15.2, 1.8), (540.3, 15.7, 3.0), (549.6, 15.8, 4.2), (581.6, 15.9, 4.2), (590.6, 15.6, 3.0), (431.6, 16.4, 1.7), (698.9, 16.4, 1.7))}
RIVETS[766] = RIVETS[765]
# Plain trims two units wide, x0, y0, x1, y1: the enlarger draws them too thin, so they are laid as the original has them, each line of its pixels at its full width.
TRIMS = {745: ((31, 109, 230, 111), (31, 343, 230, 345), (31, 109, 33, 345), (209, 109, 211, 345), (228, 109, 230, 345)),
         322: ((164, 24, 363, 26), (164, 241, 363, 243), (164, 24, 166, 243), (342, 24, 344, 243), (361, 24, 363, 243)),
         333: ((135, 36, 488, 38), (135, 368, 488, 370), (135, 36, 137, 370), (467, 36, 469, 370), (486, 36, 488, 370),
               (572, 52, 704, 54), (572, 182, 704, 184), (572, 52, 574, 184), (702, 52, 704, 184))}
# Straight runs of the wider frames and bars, x0, y0, x1, y1: the enlarged picture is smoothed along them, so their edges are straight.
STRAIGHTS = {766: ((346, 11, 748, 22), (340, 130, 758, 140), (346, 145, 748, 156), (340, 377, 758, 387), (317, 62, 326, 106), (771, 62, 782, 106), (317, 197, 326, 350), (771, 197, 782, 350),
                   (91, 28, 102, 60), (91, 122, 102, 152), (224, 28, 236, 60), (224, 122, 236, 152), (104, 20, 222, 31), (104, 149, 222, 160),
                   (60, 176, 270, 212), (60, 232, 270, 268), (60, 283, 270, 318), (60, 333, 270, 368)),
             322: ((434, 62, 441, 345), (699, 62, 706, 345)), 333: ((548, 207, 745, 240),)}
STRAIGHTS[765] = STRAIGHTS[766]
# The curled corners of the frames: between their two thin strokes the picture is the enlarged one, or the plank would cut a stroke.
SCROLLS = {766: ((306, 6, 352, 62), (742, 6, 790, 62), (306, 100, 352, 200), (742, 100, 790, 200), (306, 345, 352, 392), (742, 345, 790, 392)), 322: ((424, 2, 480, 70), (662, 2, 716, 70), (424, 335, 480, 396), (662, 335, 716, 396))}
SCROLLS[765] = SCROLLS[766]
CELL, JOIN = 6, 24                                 # units: the cell in which the wood's colour is measured, and the rows beside each strip left out
OWN_SOFT = 4.0                                    # px: how softly a window's own figure passes into the plank
SCROLL_GAP = 7                                    # units: the widest gap closed there
WHOLE = {333: ((469, 38, 486, 368),), 322: ((197, 263, 326, 322),)}      # no plank in a shadow, whatever the colour says: the slate of the slider's track, the black field
CRISP = (1.8, 5, 1.1)                            # px of the softness taken out, px of the neighbours, how much of it
FLOW_WIDE, FLOW_STEPS, FLOW_EDGE = 6.0, 14, 40.0  # px: how wide the direction of a line is measured; steps of 2 px to each side along it; the slope (Sobel, luma) from which a place is a line
STRAIGHT_SOFT = 14.0                             # px along the run
PICTURES = {333: ((573, 266, 612, 310), (668, 266, 712, 310))}      # the two paper pictures: held closer to the original's pixels, so the face stays the original's
# the pictures the enlarger made from `inputs`: name and look -> sha256
ENLARGED: dict[str, str] = {
    "322-line": "aaf7f0cd96988d20b8298706a0e961764d186b7fc7a23626c585c2bd784ff7f3",
    "322-photo": "37280b92027a8069e90fee74ff34326931850c8d898dff4222de121420768295",
    "333-line": "d464eb83f379dae9ba1f078ae9e83598ce70b55913bfb2d34a2e32bd371f550f",
    "333-photo": "2934e46798598ccf7a0b4b91ac4aadc61d14725c78be74e45d4371e65dbf386b",
    "333-rings-line": "06b58f8c7f97d55941e8eacc00ea3f9159f7bf1ba65172989fbe880215e46a6b",
    "333-rings-photo": "9095c0978a02664e3e9bdabfd41f95c65cf29327f8a56a2eaa0239e12ea16ed4",
    "745-line": "226426303c2396af62fafee9dd7d9db4b909bfe8e01162e7d7e4237dc4dd5d1e",
    "745-photo": "3c204a3ef8bc0378da85bea913134bb37cffc13a94c77b7289ee8940ac679def",
    "745-rings-line": "c86fbb3f87707190b556f6db428660232e06fa4ba269a92f109f5bb16d762647",
    "745-rings-photo": "3ab75bdf0ff643664e11246b17ddf1fc2a34d2fd1af97f9026488df266753179",
    "765-line": "a022a27b5b6cd3f1f41e7aeab427b445395fb5fcfda707aa2d7085323b261a08",
    "765-photo": "58cb255ba12c2ff53373ca29b74ba328df9a4210e81d1b95197a9bed459ce110",
    "765-rings-line": "ffeb7939eb8a98e336a20f5c4453cee51460db176c3c37fc397da4742b8b9707",
    "765-rings-photo": "de27dcd1e068f7ebecaed399e48ff9cf503542214ba225b65de08f84d141f125",
    "766-line": "653eb3dda72818a0feacf37500ad5c33c1c3dc9de11d197af1ec7adc705c8bb7",
    "766-photo": "8272d853ebf4ffd454b330b478c997599ab0a095a6b16835bd35d3e2baeeeee2",
    "766-rings-line": "dbc1df734f8d979aa979c184b78ee2c413936c0197900a13f37e37d27fb134d0",
    "766-rings-photo": "071235afc585c2bdf5d276d069b02f6fbdf1cfdb8aaba1ac68bef9bf9c67880d",
    "oval-line": "c9ad7a0665b840bffa87a5e46514e4f32a1bfa2160b16a0c487537e2a0c523d2",
    "oval-photo": "2c63b7f7773a6cd8a8465abb480b3598a2a453a888af5f9004b1c22435279250",
}
ENLARGED_FOLDER = "outbox/ARC-UI-2934-menus"
MODELS = {"photo": "realesrgan-x4plus", "line": "realesrgan-x4plus-anime"}


def frame(local_root: Path, name: str) -> np.ndarray:
    path = local_root / "census" / "frames" / name / "f0.png"
    if not path.is_file():
        raise MenuError(f"{path} not found")
    return np.asarray(Image.open(path).convert("RGBA"), float)


def with_rings(local_root: Path, number: int) -> np.ndarray:
    """The art with its rings; the lower right quarter of the Delete button's ring is in the button's own art 32."""
    whole = opened(frame(local_root, FRAMES[number]))
    if number == 745:
        button = frame(local_root, "32-cncl_big")
        there = button[..., 3] > 127
        whole[355:355 + there.shape[0], 115:115 + there.shape[1]][there] = button[there][:, :3]
    return whole


def distance(shape: tuple[int, int], x: float, y: float, scale: float = 1.0) -> np.ndarray:
    """How far each pixel's middle lies from the point (x, y), in units; `scale` is px a unit."""
    yy, xx = np.mgrid[0:shape[0], 0:shape[1]]
    return np.hypot((xx + 0.5) / scale - x, (yy + 0.5) / scale - y)


def opened(art: np.ndarray) -> np.ndarray:
    """The art's colours, its holes black."""
    return art[..., :3] * (art[..., 3:] > 127)


def shade_rows() -> np.ndarray:
    rows = np.arange(UNITS[1]) + 0.0
    return np.interp(rows, *zip(*plank.TOP_SHADE))[:, None, None]


def without_ring(image: np.ndarray, art: np.ndarray, bare: np.ndarray, ring: Ring) -> np.ndarray:
    """The unit picture with a black socket and, round it, the ground without the ring: plain plank on the wood; on a brass lug the brass beside the ring."""
    out, far = image.copy(), distance(image.shape[:2], ring.x, ring.y)
    if ring.part == PORTRAIT:
        yy, xx = np.nonzero(far < ring.radius + 4.4)
        turn = np.arctan2(yy + 0.5 - ring.y, xx + 0.5 - ring.x)
        reach = ring.radius + 5.0
        for c in range(3):
            soft = ndi.gaussian_filter(image[..., c], 0.8)
            out[yy, xx, c] = ndi.map_coordinates(soft, [ring.y - 0.5 + reach * np.sin(turn), ring.x - 0.5 + reach * np.cos(turn)], order=1)
    else:
        near = (far < ring.radius + 9.0) & (art[..., 3] > 127)
        out[near] = bare[near]
    out[far < ring.radius + MOUTH] = 0
    return out


def cleaned(local_root: Path, bare: np.ndarray) -> dict[int, np.ndarray]:
    """The arts without lens, domes and rings, art 748 in art 745's hole; one pixel a unit."""
    arts = {number: frame(local_root, name) for number, name in FRAMES.items()}
    cover = frame(local_root, COVER_FRAME)
    out = {number: opened(art) for number, art in arts.items()}
    (x, y), (width, height) = COVER_AT, COVER_UNITS
    out[745][y:y + height, x:x + width] = opened(cover)
    lens = distance(bare.shape[:2], LENS[0], LENS[1]) < LENS[2]
    out[745][lens] = (bare * shade_rows())[lens]
    x0, y0, x1, y1 = SPECK
    out[745][y0:y1, x0:x1] = np.median(out[745][y0 - 2:y1 + 2, x0 - 2:x1 + 2].reshape(-1, 3), axis=0)
    x0, y0, x1, y1 = BARS
    out[765][y0:y1, x0:x1] = out[766][y0:y1, x0:x1]
    for ring in RINGS:
        if ring.part != BAR:
            out[ring.art] = without_ring(out[ring.art], arts[ring.art], bare, ring)
    return out


def fittings(clean: np.ndarray, bare: np.ndarray, runs=(), scrolls=(), whole=()) -> np.ndarray:
    """1 where the unit picture shows something else than the plank in a shadow: a shadow takes the same share of each colour, brass does not, and a black field leaves nothing."""
    soft, ground = (np.dstack([ndi.gaussian_filter(image[..., c], 0.6) for c in range(3)]) for image in (clean, bare))
    share = (soft + 1.0) / (ground + 1.0)
    light = (soft @ LUMA + 1.0) / (ground @ LUMA + 1.0)
    brass = (share[..., 0] - share[..., 2] > 0.20 * np.maximum(light, 0.45)) | (light > 1.30)
    found = brass | (light < 0.13)
    found |= (light < 0.22) & (np.ptp(share, axis=2) > 0.4 * light)     # a nearly black field with a colour of its own (arts 322, 333)
    found = ndi.binary_opening(found, np.ones((2, 2)))
    labels, count = ndi.label(found, np.ones((3, 3)))
    sizes = ndi.sum_labels(found, labels, np.arange(count + 1))
    found &= sizes[labels] >= 12
    for x0, y0, x1, y1 in runs:                  # along a straight run a rim is whole: its darkest places have the wood's own colour
        axis = 1 if x1 - x0 > y1 - y0 else 0
        found[y0:y1, x0:x1] |= found[y0:y1, x0:x1].mean(axis, keepdims=True) > 0.5
    for x0, y0, x1, y1 in scrolls:
        found[y0:y1, x0:x1] |= ndi.binary_closing(found[y0:y1, x0:x1], np.ones((SCROLL_GAP, SCROLL_GAP)))
    for x0, y0, x1, y1 in whole:
        found[y0:y1, x0:x1] = True
    return found


def fittings_of(number: int, clean: np.ndarray, bare: np.ndarray) -> np.ndarray:
    return fittings(clean, bare, STRAIGHTS.get(number, ()), SCROLLS.get(number, ()), WHOLE.get(number, ()))


def shade_of(clean: np.ndarray, bare: np.ndarray, found: np.ndarray) -> np.ndarray:
    """The light the art leaves on the plank, one number a unit; under the fittings it is carried on from beside them."""
    weight = (~ndi.binary_dilation(found, np.ones((3, 3)))).astype(float)
    def spread(sigma: float) -> tuple[np.ndarray, np.ndarray]:
        part, whole = ndi.gaussian_filter((clean @ LUMA) * weight, sigma), ndi.gaussian_filter((bare @ LUMA) * weight, sigma)
        return part / np.maximum(whole, 1e-6), ndi.gaussian_filter(weight, sigma)
    out, known = spread(0.9)
    for sigma in (2.0, 5.0, 15.0):
        wide, more = spread(sigma)
        share = np.clip(known / 0.25, 0, 1)
        out, known = out * share + wide * (1 - share), np.maximum(known, more)
    lit = np.median(out[(weight > 0) & (out > 0.9)])        # the art's own palette: its unshaded wood is the plank's
    return np.clip(out / lit, 0, 1.0)


def enlarged(local_root: Path, name: str, size: tuple[int, int]) -> np.ndarray:
    """The mean of the two Real-ESRGAN pictures of a cleaned art at the master's size."""
    total = np.zeros((size[1], size[0], 3))
    for look in MODELS:
        path = local_root / ENLARGED_FOLDER / f"{name}-{look}.png"
        if not path.is_file():
            raise MenuError(f"{path} not found (menu_backdrop.py inputs, then Real-ESRGAN)")
        if hashlib.sha256(path.read_bytes()).hexdigest() != ENLARGED.get(path.stem):
            raise MenuError(f"{path} is not the picture this rule was measured on")
        total += plank.resized(np.asarray(Image.open(path).convert("RGB"), float), size, Image.LANCZOS) / len(MODELS)
    return total


def toned(image: np.ndarray, clean: np.ndarray, rounds: int = 3) -> np.ndarray:
    """The enlarged picture corrected until, at the original's size, its tone is the original's; the correction is soft, so no pixel step or palette dither comes back."""
    for _ in range(rounds):
        miss = clean - plank.at_original_size(image)
        miss = np.dstack([ndi.gaussian_filter(miss[..., c], 0.8) for c in range(3)])
        image = np.clip(image + plank.resized(miss, ZONE), 0, 255)
    return image


def dome(image: np.ndarray, clean: np.ndarray, x: float, y: float, radius: float) -> None:
    """Puts a round rivet into the enlarged picture: a smooth light over the disc and one highlight at the upper left, fitted to the original's pixels."""
    side, px = 20, 72                            # 5 units are 18 px: a patch on that step has whole pixels at both sizes
    x0, y0 = (min(max(int((at - 7) // 5) * 5, 0), limit - side) for at, limit in ((x, clean.shape[1]), (y, clean.shape[0])))
    left, top = round(x0 * K), round(y0 * K)
    yy, xx = np.mgrid[0:px, 0:px]
    u, v = ((xx + left + 0.5) / K - x) / radius, ((yy + top + 0.5) / K - y) / radius
    far = np.hypot(u, v)
    disc = np.clip((1 - far) * radius * K + 0.5, 0, 1)
    shine = np.exp(-((u + 0.38) ** 2 + (v + 0.42) ** 2) / (2 * 0.24 ** 2))
    parts = (np.ones_like(u), u, v, shine) + ((far ** 2, u * v) if radius > 2.5 else ())      # a small one has too few pixels for a rim of its own
    basis = np.dstack([part * disc for part in parts])
    patch = np.s_[top:top + px, left:left + px]
    ground = image[patch] * (1 - disc[..., None])
    size = (side, side)
    shapes = plank.resized(basis, size, Image.BOX).reshape(-1, basis.shape[2])
    want = (clean[y0:y0 + side, x0:x0 + side] - plank.resized(ground, size, Image.BOX)).reshape(-1, 3)
    near = shapes[:, 0] > 0.3
    hold = np.diag([0.02] * basis.shape[2])
    weights = np.linalg.solve(shapes[near].T @ shapes[near] + hold, shapes[near].T @ want[near])
    image[patch] = np.clip(ground + basis @ weights, 0, 255)


def trimmed(image: np.ndarray, cover: np.ndarray, clean: np.ndarray, boxes) -> None:
    """Lays the plain trims: across a trim the original's pixels at their full width, along it their light without steps."""
    for x0, y0, x1, y1 in boxes:
        along = 1 if x1 - x0 > y1 - y0 else 0
        run = ndi.gaussian_filter1d(clean[y0:y1, x0:x1], 1.5, axis=along, mode="nearest")
        left, top, right, bottom = (round(v * K) for v in (x0, y0, x1, y1))
        yy, xx = (np.arange(top, bottom) + 0.5) / K - y0, (np.arange(left, right) + 0.5) / K - x0
        at = (yy - 0.5, np.floor(xx)) if along == 0 else (np.floor(yy), xx - 0.5)
        grid = np.meshgrid(np.clip(at[0], 0, y1 - y0 - 1), np.clip(at[1], 0, x1 - x0 - 1), indexing="ij")
        image[top:bottom, left:right] = np.dstack([ndi.map_coordinates(run[..., c], grid, order=1, mode="nearest") for c in range(3)])
        cover[top:bottom, left:right] = 1


def flowed(image: np.ndarray, where: np.ndarray) -> np.ndarray:
    """The picture smoothed along its own lines (never across them): the original's pixel steps, which the enlarger leaves as breaks in a thin light line, go, and the drawing stays."""
    light = ndi.gaussian_filter(image @ LUMA, 1.5)
    dy, dx = ndi.sobel(light, 0), ndi.sobel(light, 1)
    xx, yy, xy = (ndi.gaussian_filter(part, FLOW_WIDE) for part in (dx * dx, dy * dy, dx * dy))
    apart = np.hypot(xx - yy, 2 * xy)
    straight = np.clip(apart / np.maximum(xx + yy, 1.0), 0, 1) ** 2 * np.clip(np.sqrt(apart) / FLOW_EDGE, 0, 1)      # the flat brass keeps its cloudy grain
    turn = 0.5 * np.arctan2(2 * xy, xx - yy) + np.pi / 2
    twice = np.dstack([np.cos(2 * turn), np.sin(2 * turn)])
    rows, columns = np.nonzero(where & (light > 1.0))
    start = image[rows, columns]
    total, weight = start.copy(), np.ones(len(rows))
    first = turn[rows, columns]
    for side in (0.0, np.pi):
        y, x, way = rows.astype(float), columns.astype(float), first + side
        for step in range(1, FLOW_STEPS + 1):
            y, x = y + 2 * np.sin(way), x + 2 * np.cos(way)
            share = np.exp(-0.5 * (step / (FLOW_STEPS / 2)) ** 2)
            total += share * np.stack([ndi.map_coordinates(image[..., c], [y, x], order=1, mode="nearest") for c in range(3)], 1)
            weight += share
            near = twice[np.clip(np.rint(y).astype(int), 0, image.shape[0] - 1), np.clip(np.rint(x).astype(int), 0, image.shape[1] - 1)]
            ahead = 0.5 * np.arctan2(near[:, 1], near[:, 0])
            way = np.where(np.cos(ahead - way) < 0, ahead + np.pi, ahead)
    share = straight[rows, columns][:, None]
    out = image.copy()
    out[rows, columns] = start * (1 - share) + total / weight[:, None] * share
    return out


def crisp(picture: np.ndarray) -> np.ndarray:
    """The edges of the fittings as sharp as new material: the original's softness goes, and no edge gets a halo, because no pixel leaves the range of its neighbours."""
    low, high = (kind(picture, (CRISP[1], CRISP[1], 1)) for kind in (ndi.minimum_filter, ndi.maximum_filter))
    soft = np.dstack([ndi.gaussian_filter(picture[..., c], CRISP[0]) for c in range(3)])
    return np.clip(picture + CRISP[2] * (picture - soft), low, high)


def metal_of(picture: np.ndarray, cover: np.ndarray) -> np.ndarray:
    """0..1: the brass of the fittings, told from wood, slate and black fields by its colour; its white glints lie inside it."""
    soft = np.dstack([ndi.gaussian_filter(picture[..., c], 1.5) for c in range(3)])
    warm = np.clip(((soft[..., 0] - soft[..., 2]) / np.maximum(soft[..., 0], 1) - 0.44) / 0.10, 0, 1) * np.clip((soft @ LUMA - 18) / 14, 0, 1)
    glint = np.clip((soft @ LUMA - 110) / 25, 0, 1)
    return ndi.gaussian_filter(ndi.grey_closing(np.maximum(warm, glint), (5, 5)), 0.6) * cover


def straightened(image: np.ndarray, boxes) -> None:
    for x0, y0, x1, y1 in boxes:
        axis = 1 if x1 - x0 > y1 - y0 else 0
        place = np.s_[round(y0 * K):round(y1 * K), round(x0 * K):round(x1 * K)]
        length = image[place].shape[axis]
        at = np.arange(length) + 0.5
        share = np.clip(np.minimum(at, length - at) / 20, 0, 1)
        share = share[None, :, None] if axis else share[:, None, None]
        image[place] = image[place] * (1 - share) + ndi.gaussian_filter1d(image[place], STRAIGHT_SOFT, axis=axis, mode="nearest") * share


def mended(ground: np.ndarray, clean: np.ndarray, found: np.ndarray) -> np.ndarray:
    """The wood in its shadows, with the art's own figure where the plank has another one (the few places no bare art showed when the plank was put together)."""
    miss = (clean - plank.at_original_size(ground)) * ~ndi.binary_dilation(found, np.ones((3, 3)))[..., None]
    apart = np.abs(ndi.gaussian_filter(miss @ LUMA, 1.3))
    share = ndi.gaussian_filter(ndi.binary_dilation(apart > 6.0, np.ones((3, 5))).astype(float), 1.0)
    miss = plank.resized(miss * share[..., None], ZONE)
    return ground + np.dstack([ndi.gaussian_filter(miss[..., c], plank.SMOOTH) for c in range(3)])


def unseen(local_root: Path) -> np.ndarray:
    """1 where no art of the plank's rule shows the wood bare: the plank is made up there, and its figure can end at a straight cut."""
    known = np.zeros(UNITS[::-1], bool)
    for number, (name, (x, cut, clear)) in enumerate(plank.CLEAR.items()):
        art = ~np.isnan(plank.window_art(local_root / "census" / "frames" / name / "f0.png", x, cut, clear)[..., 0])
        if number >= plank.MEASURE:
            art[:plank.SHADED_ROWS] = False
        known |= art
    return ~known


def fibres(local_root: Path) -> np.ndarray:
    """The plank's fine detail alone, as `plank.load` lays it."""
    crop = (round(plank.FIBRE_CROP[0] * K), round((plank.FIBRE_CROP[2] - plank.FIBRE_CROP[1]) * K))
    return plank.fibre(*(plank.resized(np.asarray(plank.detail_picture(local_root, name), float), crop, Image.LANCZOS) for name in ("fibre-left", "fibre-right")))


def own_figure(ground: np.ndarray, picture: np.ndarray, detail: np.ndarray, clean: np.ndarray, found: np.ndarray, where: np.ndarray) -> np.ndarray:
    """The wood with this window's own figure at `where`: its enlarged art under the plank's fine detail, corrected to the art as the plank is to the plank."""
    wood = ~ndi.binary_dilation(found, np.ones((3, 3)))
    mine = picture * (1 - plank.FIBRE_SHARE) + detail * plank.FIBRE_SHARE
    for _ in range(plank.ROUNDS):
        miss = plank.resized((clean - plank.at_original_size(mine)) * wood[..., None], ZONE)
        mine = mine + np.dstack([ndi.gaussian_filter(miss[..., c], plank.SMOOTH) for c in range(3)])
    share = ndi.gaussian_filter(plank.resized(ndi.binary_dilation(where, np.ones((3, 3))).astype(float)[..., None], ZONE, Image.NEAREST)[..., 0], OWN_SOFT)[..., None]
    return ground * (1 - share) + mine * share


def cells(image: np.ndarray) -> np.ndarray:
    """Means over cells of `CELL` units: the wood's tones without its grain."""
    rows, columns = image.shape[0] // CELL, image.shape[1] // CELL
    return image[:rows * CELL, :columns * CELL].reshape(rows, CELL, columns, CELL, -1).mean((1, 3))


def bare_cells(found: np.ndarray) -> np.ndarray:
    """The cells that show wood only, clear of the fittings and of the joins with the strips."""
    wood = ~ndi.binary_dilation(found, np.ones((3, 3)))
    wood[:JOIN], wood[-JOIN:] = False, False
    return cells(wood[..., None].astype(float))[..., 0] == 1


def quarters(clean: np.ndarray, found: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The darkest and the lightest quarter of the original's bare wood, as cells."""
    where, tone = bare_cells(found), cells(clean) @ LUMA
    low, high = np.percentile(tone[where], (25, 75))
    return where & (tone <= low), where & (tone >= high)


def tinted(wood: np.ndarray, light: np.ndarray, clean: np.ndarray, found: np.ndarray, rounds: int = 3) -> np.ndarray:
    """The plank with a gain and an offset a colour, so that its dark and its light grain have the original's colours in this window; a shadow scales both, so it stays as deep."""
    dark, bright = quarters(clean, found)
    goal, shade = cells(clean), cells(plank.at_original_size(light))[..., 0]
    for _ in range(rounds):
        now = cells(plank.at_original_size(np.clip(mended(wood * light, clean, found), 0, 255)))
        both = np.zeros((2, 3))
        for c in range(3):
            system = [[now[q][:, c].mean(), shade[q].mean()] for q in (dark, bright)]
            both[:, c] = np.linalg.solve(system, [goal[q][:, c].mean() for q in (dark, bright)])
        wood = wood * both[0] + both[1]
    return wood


def brass_halves(clean: np.ndarray, found: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The darker and the lighter brass of the original, as units."""
    light = clean @ LUMA
    where = ndi.binary_erosion(found) & (light > 30)
    low, high = np.percentile(light[where], (35, 65))
    return where & (light < low), where & (light > high)


def brass_toned(picture: np.ndarray, metal: np.ndarray, clean: np.ndarray, found: np.ndarray, rounds: int = 3) -> np.ndarray:
    """The brass with a gain and an offset a colour, so that its dark and its light parts keep the original's mean colours under the common wear."""
    halves = brass_halves(clean, found)
    for _ in range(rounds):
        now = plank.at_original_size(picture)
        both = np.zeros((2, 3))
        for c in range(3):
            both[:, c] = np.linalg.solve([[now[q][:, c].mean(), 1.0] for q in halves], [clean[q][:, c].mean() for q in halves])
        picture = np.clip(picture + metal[..., None] * (picture * both[0] + both[1] - picture), 0, 255)
    return picture


def window(number: int, clean: np.ndarray, bare: np.ndarray, wood: np.ndarray, art: np.ndarray, detail: np.ndarray, made_up: np.ndarray) -> np.ndarray:
    """One background on the master's grid: the plank in the original's shadows, the fittings over it."""
    found = fittings_of(number, clean, bare)
    light = plank.resized(shade_of(clean, bare, found)[..., None], ZONE)
    cover = ndi.gaussian_filter(plank.resized(ndi.binary_dilation(found, np.ones((3, 3))).astype(float)[..., None], ZONE, Image.NEAREST)[..., 0], 1.6)
    picture = toned(art, clean)
    ground = own_figure(mended(tinted(wood, light, clean, found) * light, clean, found), picture, detail * light, clean, found, made_up)
    picture = flowed(picture, cover > 0)
    straightened(picture, STRAIGHTS.get(number, ()))
    for x0, y0, x1, y1 in PICTURES.get(number, ()):
        place = np.s_[round(y0 * K):round(y1 * K), round(x0 * K):round(x1 * K)]
        picture[place] = (picture * 0.25 + plank.resized(clean, ZONE) * 0.75)[place]
    picture = crisp(picture)
    trimmed(picture, cover, clean, TRIMS.get(number, ()))
    metal, brass = metal_of(picture, cover), found.copy()
    for x0, y0, x1, y1 in PICTURES.get(number, ()):
        metal[round(y0 * K):round(y1 * K), round(x0 * K):round(x1 * K)] = 0
        brass[y0:y1, x0:x1] = False
    for x0, y0, x1, y1 in WHOLE.get(number, ()):
        brass[y0:y1, x0:x1] = False
    picture = brass_toned(worn(picture, metal), metal, clean, brass)
    for x, y, radius in RIVETS.get(number, ()):
        dome(picture, clean, x, y, radius)
    plane = np.clip(ground * (1 - cover[..., None]) + picture * cover[..., None], 0, 255)
    for x0, y0, x1, y1 in FIELDS.get(number, ()):
        plane[round(y0 * K):round(y1 * K), round(x0 * K):round(x1 * K)] = 0
    return plane


FIELDS = {322: ((197, 263, 326, 322),)}          # plain black fields, laid with straight edges


def strips(local_root: Path) -> np.ndarray:
    """The two strips of the menu screens where the screen lays them, black between (as `schematic_surface.kit_screen` for the play strips): today's masters on purpose, for the seam ratios only."""
    out = np.zeros((2160, ZONE[0], 3))
    for name, top, height in (("board.charcreatetopbar", 0, ss.SCREEN_ZONE[0]), ("board.charcreatebottombar", ss.SCREEN_ZONE[1], 2160 - ss.SCREEN_ZONE[1])):
        path = local_root / "masters" / f"{name}.png"
        if not path.is_file():
            raise MenuError(f"{path} not found")
        out[top:top + height] = np.asarray(Image.open(path).convert("RGB").resize((ZONE[0], height), Image.BILINEAR), float)
    return out


def ring_part(ring: Ring, width: float, reach: float, whole: np.ndarray, clean: np.ndarray | None, picture: np.ndarray, touch: float = 0.0) -> np.ndarray:
    """The ring alone, RGBA at the master's scale, its middle in the middle of the canvas: the enlarged original's ring turned about its middle, so it is round, and the shadow it casts as black (none without `clean`, the ground).
    `touch`: units beyond the brass in which the shadow is as deep as it gets there: the brass's own pixel steps hide its beginning in the original, which left a light slit between ring and shadow."""
    side = int(np.ceil(2 * (ring.radius + reach) * K / 6)) * 6
    far = distance((side, side), side / 2 / K, side / 2 / K, K)
    yy, xx = np.mgrid[0:side, 0:side]
    turn = np.arctan2(yy + 0.5 - side / 2, xx + 0.5 - side / 2)
    steps, turns = np.arange(ring.radius - 2, ring.radius + reach + 1, 0.1), np.arange(720) * np.pi / 360
    def unrolled(image: np.ndarray, scale: float) -> np.ndarray:
        at = [(ring.y + steps[:, None] * np.sin(turns)) * scale - 0.5, (ring.x + steps[:, None] * np.cos(turns)) * scale - 0.5]
        return np.dstack([ndi.gaussian_filter1d(ndi.map_coordinates(image[..., c], at, order=1), RING_LIGHT * 2, axis=1, mode="wrap") for c in range(3)])
    def rolled(polar: np.ndarray) -> np.ndarray:
        at = [np.clip((far - steps[0]) / 0.1, 0, len(steps) - 1), (turn % (2 * np.pi)) / np.pi * 360]
        return np.dstack([ndi.map_coordinates(polar[..., c], at, order=1, mode="grid-wrap") for c in range(polar.shape[2])])
    colour = rolled(unrolled(picture, K))
    edge = 0.5 / K
    metal = np.clip((far - ring.radius) / (2 * edge) + 0.5, 0, 1) * np.clip((ring.radius + width - far) / (2 * edge) + 0.5, 0, 1)
    colour = worn(colour, metal, at=(round(ring.x * K - side / 2), round(ring.y * K - side / 2)))
    ground = np.maximum(unrolled(whole if clean is None else clean, 1.0) @ LUMA, 1.0)
    dark = np.clip(1 - (unrolled(whole, 1.0) @ LUMA) / ground, 0, 1)[..., None]
    dark[steps < ring.radius + width] = dark[np.searchsorted(steps, ring.radius + width)]
    if touch:
        near = (steps >= ring.radius + width) & (steps <= ring.radius + width + touch)
        dark[near] = np.maximum.accumulate(dark[near][::-1], axis=0)[::-1]
        dark[steps < ring.radius + width] = dark[np.argmax(near)]
    dark *= np.clip((ring.radius + reach - steps) / 1.5, 0, 1)[:, None, None]
    shadow = rolled(dark)[..., 0] * (far > ring.radius)
    alpha = metal + shadow * (1 - metal)
    return np.dstack([colour * (metal / np.maximum(alpha, 1e-6))[..., None], alpha * 255])


def array(image) -> np.ndarray:
    return np.frombuffer(bytes(image.data), np.uint8).reshape(image.h, image.w, 4).astype(float)


def dome_face(fam: disc_kit.Family, plate: np.ndarray) -> np.ndarray:
    """The clean dome on the plate's canvas, RGBA: the original's empty plate turned about the dome's middle, so its gloss is one smooth arc and its shaded side sinks into the black of the socket."""
    colour = plate[..., :3] * (plate[..., 3:] > 0)
    (width, height), (x, y) = fam.master, fam.centre
    rows, columns = np.mgrid[:height, :width]
    dx, dy = (columns + 0.5) * fam.units[0] / width - x, (rows + 0.5) * fam.units[1] / height - y
    far, turn = np.hypot(dx, dy), np.arctan2(dy, dx) % (2 * np.pi)
    steps, turns = np.arange(0, fam.radius + 0.5, 0.1), np.arange(720) * np.pi / 360
    at = [y + steps[:, None] * np.sin(turns) - 0.5, x + steps[:, None] * np.cos(turns) - 0.5]
    polar = np.dstack([ndi.map_coordinates(colour[..., c], at, order=1, mode="nearest") for c in range(3)])
    even = np.dstack([ndi.gaussian_filter1d(polar[..., c], FACE_LIGHT * 2, axis=1, mode="wrap") for c in range(3)])
    middle = polar[steps < 1].mean((0, 1))
    even = middle + (even - middle) * np.clip(steps / 3, 0, 1)[:, None, None]
    even = ndi.gaussian_filter1d(even, FACE_SOFT * 10, axis=0, mode="nearest")
    light, most = even @ LUMA, (colour[np.hypot(*(np.mgrid[:fam.units[1], :fam.units[0]] + 0.5 - np.array([y, x])[:, None, None])) < fam.radius - 1.5] @ LUMA).max()
    if light.max() > 60:                         # the gloss is as bright as the original's, which the smoothing round the dome took down
        peak = np.unravel_index(light.argmax(), light.shape)
        lift = np.clip((light - 45) / (light.max() - 45), 0, 1) ** 1.5 * (most - light.max())
        even = np.clip(even + lift[..., None] * even[peak] / light.max(), 0, 255)
    even = ndi.gaussian_filter1d(even, 0.1, axis=0, mode="nearest") * np.clip((fam.radius - FACE_WELL - steps) / 1.0, 0, 1)[:, None, None]
    face = np.dstack([ndi.map_coordinates(even[..., c], [far * 10, turn / np.pi * 360], order=1, mode="grid-wrap") for c in range(3)])
    return np.dstack([face, np.clip((fam.radius - far) * width / fam.units[0] + 0.5, 0, 1) * 255])


def sign(fam: disc_kit.Family, shape: tuple, down: float, lit: bool) -> np.ndarray:
    """A sign sunk into the dome, RGBA on the plate's canvas, `down` units lower than idle: straight sides, one dark edge toward the light, one light edge away from it, the original's colours in a soft fine mesh."""
    (width, height), (units_x, units_y) = fam.master, fam.units
    points, glow, bright, *more = shape          # more: its inks (red without), how much wider it is lit, units
    inks, wider = more[0] if more else RED, more[1] if lit and len(more) > 1 else 0.0
    if wider:
        points = tuple((x + (x - glow[0]) / np.hypot(x - glow[0], y - glow[1]) * wider, y + (y - glow[1]) / np.hypot(x - glow[0], y - glow[1]) * wider) for x, y in points)
    def cover(dx: float, dy: float) -> np.ndarray:
        big = Image.new("L", (width * SIGN_FINE, height * SIGN_FINE))
        ImageDraw.Draw(big).polygon([((x + dx) * width / units_x * SIGN_FINE, (y + dy + down) * height / units_y * SIGN_FINE) for x, y in points], fill=255)
        return np.asarray(big.resize((width, height), Image.BOX), float) / 255
    face, dark, light = cover(0, 0), cover(-SIGN_EDGE[0], -SIGN_EDGE[1]), cover(*SIGN_EDGE)
    rows, columns = np.mgrid[:height, :width] + 0.5
    x, y = columns * units_x / width - 0.5, rows * units_y / height - 0.5 - down
    mesh = np.clip(0.5 + 0.8 * np.cos(np.pi * x / SIGN_MESH) * np.cos(np.pi * y / SIGN_MESH), 0, 1)[..., None]
    low, high = (np.array(colour, float) for colour in ((inks.lit, bright) if lit else inks.rest))
    colour = low + (high - low) * mesh
    if lit:                                      # the original's glow in the middle of the lit sign
        near = np.clip(1 - np.hypot(x + 0.5 - glow[0], y + 0.5 - glow[1]) / glow[2], 0, 1)[..., None]
        colour = colour * (1 - near) + (np.array(inks.glow[0]) + (np.array(inks.glow[1]) - inks.glow[0]) * mesh) * near
    out = np.zeros((height, width, 4))
    for ink, part in ((np.array(inks.light[lit], float), light), (np.array(inks.dark[lit], float), dark), (colour, face)):
        alpha = part + out[..., 3] * (1 - part)
        out[..., :3] = (ink * part[..., None] + out[..., :3] * (out[..., 3] * (1 - part))[..., None]) / np.maximum(alpha, 1e-6)[..., None]
        out[..., 3] = alpha
    return out * (1, 1, 1, 255)


def over(under: np.ndarray, layer: np.ndarray) -> np.ndarray:
    a, b = under[..., 3:] / 255, layer[..., 3:] / 255
    alpha = b + a * (1 - b)
    return np.dstack([(layer[..., :3] * b + under[..., :3] * a * (1 - b)) / np.maximum(alpha, 1e-6), alpha * 255])


def pressed_part(fam: disc_kit.Family, idle: np.ndarray, down: np.ndarray, rest: np.ndarray, low: np.ndarray, sinks: float) -> np.ndarray:
    """The overlay of a pressed button: the gloss goes out, the lit sign `low` lies over it, and where the sign sinks the sign at rest is hidden."""
    rows, columns = np.mgrid[:fam.master[1], :fam.master[0]]
    far = np.hypot((columns + 0.5) * fam.units[0] / fam.master[0] - fam.centre[0], (rows + 0.5) * fam.units[1] / fam.master[1] - fam.centre[1])
    dim = np.clip(1 - (down[..., :3] @ LUMA + 2) / (idle[..., :3] @ LUMA + 2), 0, 1) * np.clip((far - 0.5 * fam.radius) / 2, 0, 1) * idle[..., 3]      # the middle is the sign's
    pressed = np.dstack([np.zeros((*dim.shape, 3)), dim])
    if sinks:                                    # the dome's own colour hides the sign at rest where the sunk one does not cover it
        pressed = over(pressed, np.dstack([idle[..., :3], np.clip(ndi.maximum_filter(rest[..., 3], 3) * 1.2, 0, 255)]))
    return over(pressed, low)


def button_parts(local_root: Path, name: str) -> dict[str, np.ndarray]:
    """The face, the sign and the two states of a button, with no piece of the socket's ring in any of them."""
    fam, _ = disc_kit.owner_of(name)
    frames = local_root / "census" / "frames"
    idle = dome_face(fam, array(disc_kit.vote_template(fam, disc_kit.plate_frames(frames, fam))))
    down = dome_face(fam, np.median([array(disc_kit.read_frame(frames, fam, m.folder, 1)) for m in fam.members], axis=0))
    shape, sinks = SIGNS[name]
    rest, lit, low = sign(fam, shape, 0, False), sign(fam, shape, 0, True), sign(fam, shape, sinks, True)
    return {f"plate.{name}": idle, f"glyph.{name}": rest, f"plate.{name}_hover": lit, f"plate.{name}_pressed": pressed_part(fam, idle, down, rest, low, sinks)}


def ring_of(local_root: Path, name: str, clean: dict[int, np.ndarray]) -> np.ndarray:
    """A ring part from its art."""
    ring, width, reach = RING_PARTS[name]
    whole = with_rings(local_root, ring.art)
    picture = toned(enlarged(local_root, f"{ring.art}-rings", ZONE), whole)
    return ring_part(ring, width, reach, whole, clean[ring.art] if name != BAR else None, picture, TOUCH.get(name, 0.0))


def build_buttons(local_root: Path, out: Path, names=FACES) -> dict[str, str]:
    """The parts of the buttons alone, with the hash of each file."""
    return {ident: save(layer, out / f"{ident}.png") for name in names for ident, layer in button_parts(local_root, name).items()}


def laid(ground: np.ndarray, part: np.ndarray, x: float, y: float) -> np.ndarray:
    """The part (RGBA, master px) with its middle at the unit point (x, y)."""
    out, (height, width) = ground.copy(), part.shape[:2]
    left, top = x * K - width / 2, y * K - height / 2
    x0, y0 = int(np.floor(left)), int(np.floor(top))
    padded = np.pad(part, ((1, 1), (1, 1), (0, 0)))
    clear = np.dstack([padded[..., :3] * padded[..., 3:] / 255, padded[..., 3:]])
    moved = np.dstack([ndi.shift(clear[..., c], (top - y0, left - x0), order=1) for c in range(4)])
    place = np.s_[y0 - 1:y0 + height + 1, x0 - 1:x0 + width + 1]
    out[place] = out[place] * (1 - moved[..., 3:] / 255) + moved[..., :3]
    return out


def cover_part(plane: np.ndarray, look: np.ndarray) -> np.ndarray:
    """Art 748 as a part: the preview's piece of the plane, the oval open. `look` is the enlarged picture of the oval (white = frame)."""
    (x, y), (width, height) = COVER_AT, COVER_UNITS
    box = (x * K, y * K, (x + width) * K, (y + height) * K)
    alpha = np.clip((look - 64) / 127, 0, 1)
    colour = np.where(alpha[..., None] > 0.02, plane / np.maximum(alpha[..., None], 0.25), 0)
    clear = np.dstack([np.clip(colour, 0, 255) * alpha[..., None], alpha * 255])
    cut = np.dstack([np.asarray(Image.fromarray(clear[..., c].astype(np.float32), "F").resize(COVER_PX, Image.BICUBIC, box=box), float) for c in range(4)])
    return np.dstack([np.clip(cut[..., :3] / np.maximum(cut[..., 3:] / 255, 1e-3), 0, 255), np.clip(cut[..., 3], 0, 255)])


def save(image: np.ndarray, path: Path) -> str:
    if image.shape[2] == 3:
        image = np.dstack([image, np.full(image.shape[:2], 255.0)])
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.clip(np.rint(image), 0, 255).astype(np.uint8), "RGBA").save(path)
    return hashlib.sha256(path.read_bytes()).hexdigest()


def oval(local_root: Path) -> np.ndarray:
    """White where art 748 or the ground round it covers the preview, black where the preview shows; one pixel a unit, on the whole window."""
    mask = np.full((UNITS[1], UNITS[0]), 255.0)
    (x, y), (width, height) = COVER_AT, COVER_UNITS
    mask[y:y + height, x:x + width] = frame(local_root, COVER_FRAME)[..., 3]
    return np.repeat(mask[..., None], 3, 2)


def inputs(local_root: Path, out: Path) -> None:
    bare = plank.bare_plank(local_root)
    whole = {f"{number}": image for number, image in cleaned(local_root, bare).items()} | {f"{n}-rings": with_rings(local_root, n) for n in sorted({ring.art for ring, _, _ in RING_PARTS.values()})} | {"oval": oval(local_root)}
    out.mkdir(parents=True, exist_ok=True)
    for name, image in whole.items():
        Image.fromarray(np.clip(np.rint(image), 0, 255).astype(np.uint8)).save(out / f"{name}.png")


def build(local_root: Path, out: Path, shown: Path | None) -> dict:
    bare = plank.bare_plank(local_root)
    wood, clean, edge = plank.load(local_root, bare), cleaned(local_root, bare), strips(local_root)
    record: dict = {"schema": "steamwoven-menu-backdrop/1", "outputs": {}, "seams": {}, "likeness": {}}
    rings, detail, made_up = {}, fibres(local_root), unseen(local_root)
    for name in RING_PARTS:
        rings[name] = ring_of(local_root, name, clean)
        record["outputs"][name] = save(rings[name], out / f"{name}.png")
    record["outputs"].update(build_buttons(local_root, out))
    for number, name in MASTERS.items():
        plane = window(number, clean[number], bare, wood, enlarged(local_root, f"{number}", ZONE), detail, made_up)
        if number == 745:
            record["outputs"][COVER] = save(cover_part(plane, enlarged(local_root, "oval", ZONE)[..., 0]), out / f"{COVER}.png")
        plane = np.clip(np.rint(plane), 0, 255)            # the wood keeps its own light to the last row, as the original's (ARC-UI-5925, ARC-UI-5988)
        record["seams"][name] = ss.seams_in(edge, plane)
        found = fittings_of(number, clean[number], bare) & (clean[number] @ LUMA > 30)       # the brass, not the black fields
        record["likeness"][name] = {"original": plank.likeness(clean[number], clean[number], found), "result": plank.likeness(plane, clean[number], found)}
        record["outputs"][name] = save(plane, out / f"{name}.png")
        if shown:
            for ring in RINGS:
                if ring.art == number and ring.part in rings:
                    plane = laid(plane, rings[ring.part], ring.x, ring.y)
            lens = local_root / "masters" / f"{LENS_RING[0]}.png"
            if number == 745:
                if not lens.is_file():
                    raise MenuError(f"the lens ring for the shown picture is missing: {lens.name}")
                rows, columns = np.mgrid[:plane.shape[0], :plane.shape[1]]
                plane = np.where((np.hypot((columns + .5) / K - LENS_RING[1], (rows + .5) / K - LENS_RING[2]) < 46)[..., None], 0, plane)       # the black of the lens reaches under its ring
                plane = laid(plane, np.asarray(Image.open(lens).convert("RGBA"), float), *LENS_RING[1:])
            save(plane, shown / f"{name}.png")
    (out / "menu.json").write_text(json.dumps(record, indent=1) + "\n")
    return record


def self_test() -> int:
    import unittest
    from tools.steamwoven_ui.menus import test_menu_backdrop
    result = unittest.TextTestRunner(verbosity=1).run(unittest.defaultTestLoader.loadTestsFromModule(test_menu_backdrop))
    return 0 if result.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("inputs", "build", "buttons"):
        command = sub.add_parser(name)
        command.add_argument("--out", type=Path, required=name != "build")
        command.add_argument("--local-root", type=Path)
        if name == "build":
            command.add_argument("--shown", type=Path)
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    root = args.local_root or fb.default_local_root()
    out = args.out or root / "work" / "ARC-UI-2934" / "masters"
    shown = getattr(args, "shown", None)
    if any(root.resolve() not in path.resolve().parents for path in (out, shown) if path):
        print("the output must lie below the ignored local/steamwoven-ui folder", file=sys.stderr)
        return 2
    try:
        if args.command == "inputs":
            inputs(root, out)
            return 0
        if args.command == "buttons":
            build_buttons(root, out)
            save(ring_of(root, DELETE, cleaned(root, plank.bare_plank(root))), out / f"{DELETE}.png")
            return 0
        record = build(root, out, shown)
    except (MenuError, plank.PlankError, fb.FamilyError, ss.SurfaceError) as error:
        print(f"menu_backdrop: {error}", file=sys.stderr)
        return 2
    print(json.dumps({key: record[key] for key in ("seams", "likeness")}, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
