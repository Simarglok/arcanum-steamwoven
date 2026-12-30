"""ARC-UI-5869: the top strip's round button (art 137: Fate Points and Sleep) and its ring, made from the original's own picture.

    PY -B tools/steamwoven_ui/strips/top_round_build.py [--local-root DIR] --out DIR          # PY: the private venv of schematic.py (numpy, Pillow)

Three masters: `hardware.hud_top_ring` (108 x 108, the ring alone), `plate.lilgrnbut` (84 x 84, the dome alone, no rim of its own) and `plate.lilgrnbut_pressed` (84 x 84, what a press changes: the dome darkens, the ring's inner edge lights up).

One canvas middle, one scale. Both parts are 3.6 master px a unit and round about the middle of their own canvas, so the dome is concentric with the ring when the middles meet; the viewer lays the dome on the ring as it is drawn
(`SteamwovenKitComposer.RingedFace`), and 54 - 42 = 12 master px is whole at the steps 2/3, 1/2 and 1/3. Before, the dome had a brown rim of its own over the ring (a second contour, thick at the lower right) and each part was rounded by itself.

The picture. The original's button is about 22 px wide, so it is read as samples about the fitted centre of its circles (`CENTRE`, both edges of the Sleep ring agree within 0.05 unit; the Fate Points ring is the same but for a brass one pixel wider on the
right) and each master pixel is the mean of the samples near it (`near`): along the radius narrowly, along the arc widely, so the steps of the original's pixels go and its light stays: bright at the top and the upper left, dark at the lower right.
The dome and the ring are read apart, so the edge between them is sharp. Reads and writes local files only; no picture is in git.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

PER_UNIT = 3.6
RING_SIDE, PLATE_SIDE = 108, 84
SLEEP = (605, 9)                    # units: the corner of the Sleep button in the strip art 185
CENTRE = (10.55, 10.37)             # units from the button's corner: the middle of the original's dome and ring (circles fitted to the brass's inner and outer edge at half its colour)
OPENING, OUTER = 10.85, 13.1        # units: the dome's radius and the ring's outer edge
PRESSED_REACH = 11.5                # units: the pressed part's radius (its canvas ends at 11.67; the original's art 137 ends there too)
BRASS = (10.75, 13.35)              # units: the samples the ring is made of: the brass with the dark line at both its edges, which seats it in the iron
PEAK = 0.17                         # the share given back to the highlight
UNDER = 1.2                         # units: how far the ring's dark inner side reaches under the dome
SHADOW, SHADOW_AT = 0.85, np.radians(65.0)   # its strength beside the ring and its direction (y down)
SHADOW_END = 14.3                   # units: the ring's soft shadow on the iron ends here (inside the 15 unit half canvas)
ALONG = 1.8                         # units: how far along the arc the brass is averaged; at 1.3 the dark step at the original's bottom made the ring look pointed there
GRAIN = 0.06                        # the standard deviation of the brass's grain, a share of its brightness
SOFT = 0.5 / PER_UNIT               # units: half the width of an edge


def read(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGBA")).astype(float)


def original(frames: Path) -> tuple[np.ndarray, np.ndarray]:
    """The strip's piece round the Sleep button with the idle and the pressed button drawn in: two RGB pictures whose pixel (0, 0) is `PAD` units left of and above the button's corner."""
    strip = read(frames / "185-IntTop/f0.png")
    x, y = SLEEP
    piece = strip[y - PAD:y + 23 + PAD, x - PAD:x + 23 + PAD, :3]
    out = []
    for state in (0, 1):
        button, view = read(frames / f"137-lilgrnbut/f{state}.png"), piece.copy()
        inside = view[PAD:PAD + 23, PAD:PAD + 23]
        solid = button[..., 3] > 128
        inside[solid] = button[solid][:, :3]
        out.append(view)
    return out[0], out[1]


PAD = 6


def polar(side: int, per_unit: float, centre: tuple[float, float]) -> tuple[np.ndarray, np.ndarray]:
    """Radius (units) and angle (radians, y down) of each pixel's middle of a square picture about `centre` (px)."""
    y, x = np.mgrid[0:side, 0:side] + 0.5
    return np.hypot(x - centre[0], y - centre[1]) / per_unit, np.arctan2(y - centre[1], x - centre[0])


def near(radius: np.ndarray, angle: np.ndarray, picture: np.ndarray, lo: float, hi: float, across: float, along: float) -> np.ndarray:
    """The colour at each (radius, angle): the weighted mean of the original's pixels whose middles lie at `lo` to `hi` units, a gauss of `across` units along the radius and of `along` units along the arc."""
    r, a = polar(picture.shape[0], 1.0, (PAD + CENTRE[0], PAD + CENTRE[1]))
    use = (r >= lo) & (r <= hi)
    r, a, colour = r[use], a[use], picture[use]
    at = np.clip(radius, lo, hi).ravel()
    out = np.empty((at.size, 3))
    for start in range(0, at.size, 4096):
        q, t = at[start:start + 4096, None], angle.ravel()[start:start + 4096, None]
        turn = np.abs((t - a + np.pi) % (2 * np.pi) - np.pi) * np.sqrt(np.maximum(q * r, 0.0))
        weight = np.exp(-((q - r) / across) ** 2 / 2 - (turn / along) ** 2 / 2) + 1e-30
        out[start:start + 4096] = weight @ colour / weight.sum(1, keepdims=True)
    return out.reshape(*radius.shape, 3)


def within(radius: np.ndarray, edge: float) -> np.ndarray:
    """The cover of a disc of `edge` units: 1 inside, 0 outside, a pixel wide ramp."""
    return np.clip((edge - radius) / (2 * SOFT) + 0.5, 0.0, 1.0)


def dome(picture: np.ndarray, radius: np.ndarray, angle: np.ndarray) -> np.ndarray:
    """The ball. The mean of the samples takes about a sixth off the peak of its narrow highlight, which is given back (`PEAK`)."""
    colour = near(radius, angle, picture, 0.0, 10.3, 0.36, 0.6)
    bright = colour.max(axis=2, keepdims=True)
    top = picture[polar(picture.shape[0], 1.0, (PAD + CENTRE[0], PAD + CENTRE[1]))[0] < 10.0].max()
    return colour * (1 + PEAK * np.clip((bright - 0.35 * top) / (0.5 * top), 0.0, 1.0))


def grain(side: int) -> np.ndarray:
    """A fine worked surface for the brass, a factor about 1: the original's brass is no even fill (its pixels stand 10 to 15 per cent off the smooth light), and enlarged by means alone it looks like plastic. Always the same picture."""
    noise = np.random.default_rng(5869).normal(size=(side, side))
    soft = sum(np.roll(noise, (dy, dx), (0, 1)) * weight for dy, dx, weight in ((0, 0, 1.0), (0, 1, 0.6), (0, -1, 0.6), (1, 0, 0.6), (-1, 0, 0.6), (1, 1, 0.35), (-1, -1, 0.35), (1, -1, 0.35), (-1, 1, 0.35)))
    return 1 + GRAIN * soft / soft.std()


def ring(idle: np.ndarray, radius: np.ndarray, angle: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """The ring's colour and alpha: the brass, its dark inner side under the dome and the soft shadow it throws to the lower right."""
    brass = near(radius, angle, idle, BRASS[0], BRASS[1], 0.30, ALONG) * grain(len(radius))[..., None]
    cover = within(radius, OUTER) * within(-radius, -(OPENING - UNDER))
    # The ring lies in the iron: below and right of it the original's iron is dark for about a unit (luma 20 to 34 against 45), darkest nearly straight below; at the upper left it goes over into the iron with no line.
    side = np.clip(np.cos(angle - SHADOW_AT), 0.0, 1.0)
    shade = SHADOW * side * np.clip((SHADOW_END - radius) / (SHADOW_END - OUTER), 0.0, 1.0) * (radius > OPENING)
    alpha = cover + (1 - cover) * shade
    return brass * (cover / np.maximum(alpha, 1e-6))[..., None], alpha


def picture_of(colour: np.ndarray, alpha: np.ndarray) -> Image.Image:
    data = np.concatenate([np.clip(colour, 0, 255), np.clip(alpha, 0, 1)[..., None] * 255], axis=2)
    data[alpha <= 0] = 0
    return Image.fromarray(np.rint(data).astype(np.uint8), "RGBA")


def build(frames: Path) -> dict[str, Image.Image]:
    idle, pressed = original(frames)
    radius, angle = polar(RING_SIDE, PER_UNIT, (RING_SIDE / 2,) * 2)
    ring_colour, ring_alpha = ring(idle, radius, angle)
    out = {"hardware.hud_top_ring": picture_of(ring_colour, ring_alpha)}
    radius, angle = polar(PLATE_SIDE, PER_UNIT, (PLATE_SIDE / 2,) * 2)
    face = within(radius, OPENING)
    out["plate.lilgrnbut"] = picture_of(dome(idle, radius, angle), face)
    # A press: the whole dome of the pressed frame, and round it the ring's inner side with the light it takes at the lower right (a line of single pixels in the original, whose means lose a third). The part is a whole disc (its colour is the ring's own where nothing changes), so its middle is the dome's.
    lit = 1.5 * (near(radius, angle, pressed, BRASS[0], BRASS[1], 0.30, 1.3) - near(radius, angle, idle, BRASS[0], BRASS[1], 0.30, 1.3)) + near(radius, angle, idle, BRASS[0], BRASS[1], 0.30, ALONG)
    at = (RING_SIDE - PLATE_SIDE) // 2
    lit = lit * grain(RING_SIDE)[at:-at, at:-at, None]      # the ring's own grain at the same place
    alpha = within(radius, PRESSED_REACH)
    colour = dome(pressed, radius, angle) * face[..., None] + lit * (1 - face)[..., None]
    out["plate.lilgrnbut_pressed"] = picture_of(colour, alpha)
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args(argv)
    frames = (args.local_root or prompt_library.default_local_root()) / "census/frames"
    try:
        parts = build(frames)
    except OSError as error:
        print(f"TOP ROUND input: {error}", file=sys.stderr)
        return 2
    args.out.mkdir(parents=True, exist_ok=True)
    for name, image in parts.items():
        image.save(args.out / f"{name}.png")
        print(f"TOP ROUND wrote {name} {image.width}x{image.height}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
