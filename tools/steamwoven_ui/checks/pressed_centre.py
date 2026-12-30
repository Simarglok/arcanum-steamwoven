"""ARC-UI-4453: the dome of a held (pressed) round bar button against the opening of its ring, read in the rendered frame.

Used by `centring_check.py CAPTURES --kit BAKED --pressed` (private venv of `schematic.py`: numpy, scipy, Pillow). The kit smoke with `ARC_STEAMWOVEN_CENTRING` holds each of the play screen's six ringed buttons (the top strip's two, art 137, and the
bottom strip's four, arts 470 to 473) down and the new character screen's two (Back 323 and Next 321, ARC-UI-5553; files `new-character-*`) and writes `CAPTURES/pressed/play-WxH.json` (the kit parts drawn there while held, viewport px) and one crop of the frame a button. Per button:

* the face (plate, symbol and the `_pressed` layer, as the game lays them) is compared with the picture, where no pixel of the ring reaches, at every whole pixel within `REACH` of its place (it is laid between px on its ring, ARC-UI-5869, and a dark ball
  has too little contrast to be read finer); the ring is fitted by `tab_render_check.register` on its opaque pixels outside the face's disc (the bars lay the face over the ring's inner edge). So both are where they really stand, not where the layout puts them. A face that does not look pressed in the picture, or fits it no better without the `_pressed` layer, is a failure, not a figure;
* the dome is the one the ring rows use (`centring_check._face_fit` of the plate), moved by what the `_pressed` layer moves the face's outline (its alpha circle). The light of a pressed ball changes (dark upper left, lit brass lower right), so
  `visible_dome` cannot be read on the pressed face itself: it follows the light by 0.6 unit while the ball stands still;
* Back and Next have no layers: each state is a whole face, so the pressed face alone is compared with the picture, and the dome is moved by what the painted face stands off the original's pressed face in the art (`PRESSED_FACE`), not by the outline;
  their face is placed finer than a px, and the button's soft shadow, which lies over the ring, is taken off the picture before the ring is found (`_unshaded`);
* Back and Next are laid on their ring, so what the picture shows of that, the ring's opening minus the middle of the pressed face's cut, has to be within `LIMIT` with no pixel-grid exception (`RingRow.laid`, ARC-UI-5966); the painted reading keeps it;
* the row is the ring's opening (`centring_check.opening`) minus that dome, under the ring rows' limit (`LIMIT` units, or half a device pixel an axis: the pixel grid).
"""
from __future__ import annotations

import json
import math
from pathlib import Path

import numpy as np

from tools.steamwoven_ui.menus import big_button_kit
from tools.steamwoven_ui.checks import centring_check, socket_check, tab_render_check
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.sheet import school_kit

BUTTONS = {"play": (137, 137, 470, 471, 472, 473), "new-character": (321, 323)}   # what the capture of a window holds: the arts of the held buttons
REACH = 2              # px round its place in which the face is looked for
# ARC-UI-5553: where the painted face of the ORIGINAL's pressed frame reads (`big_button_kit.face_circle`, units of the art), the same for Back and Next. Its idle frame reads 28.51, 28.04, the socket the plates are cut on: the light of the
# pressed ball moves the reading by -0.07, -0.18 while the ball stands still, so a kit face is judged by how far its reading is from this one.
PRESSED_FACE = {321: (28.44, 27.86), 323: (28.44, 27.86)}
CLEAR = 8              # ring alpha (0 to 255) up to which a pixel shows the face alone


def _texture(folder: Path, name: str) -> np.ndarray:
    path = folder / f"{name}.png"
    if not path.is_file():
        raise tab_render_check.TabRenderError(f"{path.name} is not in {folder.name}")
    return tab_render_check.read(path)


def _image(texture: np.ndarray) -> pngio.Image:
    return pngio.Image(texture.shape[1], texture.shape[0], bytearray(np.clip(np.rint(texture), 0, 255).astype(np.uint8).tobytes()))


def _unshaded(picture: np.ndarray, plate: socket_check.Socketed, place: tuple[float, float], size: tuple[float, float]) -> np.ndarray:
    """ARC-UI-5553: the picture without the soft shadow that the game's round-part layer (`AreaKitRoundParts.Shader`, mode 1) lays under a round button and so over the ring's brass, which it darkens at the lower right."""
    ys, xs = np.mgrid[0:picture.shape[0], 0:picture.shape[1]]
    x = (xs + 0.5 - place[0]) / size[0] * plate.units[0] - plate.circle.cx
    y = (ys + 0.5 - place[1]) / size[1] * plate.units[1] - plate.circle.cy
    shadow = school_kit.shadow_of(plate.circle)
    moved = np.hypot(x - shadow.offset, y - shadow.offset) - plate.circle.cut
    alpha = shadow.strength / (1.0 + np.exp(1.702 * moved / shadow.sigma))
    out = picture.copy()
    out[..., :3] = np.where((np.hypot(x, y) > plate.circle.cut + plate.units[0] / size[0])[..., None], out[..., :3] / (1.0 - alpha[..., None]), out[..., :3])
    return out


def _measure(entry: dict, picture: np.ndarray, folder: Path, plate: socket_check.Socketed, ring_name: str) -> tuple[tuple[float, float], tuple[float, float], tuple[float, float] | None]:
    """(opening - pressed dome in original units, the same in device px, opening - the middle of the pressed face's cut in original units: whole faces only) of one held button."""
    error = tab_render_check.TabRenderError
    ox, oy = entry["corner"]
    units = {e["label"]: centring_check._rect(e) for e in entry["kit"]}
    elements = dict(units)      # a ring's corner is whole px as laid; a face is drawn between px (the bars': `centring_check.SEATED_PLATES`)
    down = plate.name + "_pressed"
    if not plate.overlay and down in elements:      # the state is a whole face, drawn alone at its unsnapped place: its rectangle is the plate's
        elements[down] = units[down]
        units[plate.name], elements[plate.name] = units[down], elements[down]
    for name in (plate.name, down, ring_name):
        if name not in elements:
            raise error(f"{name} is not drawn while the button is held")
    rect, ring_rect = elements[plate.name], elements[ring_name]
    ring = _texture(folder, ring_name)
    face, over = _texture(folder, plate.name), _texture(folder, down)
    symbols = [(_texture(folder, name), (at.x - rect.x, at.y - rect.y)) for name, at in elements.items() if name.startswith("glyph.")]
    idle = [(face, (0.0, 0.0)), *symbols]
    pressed = [*idle, (over, (elements[down].x - rect.x, elements[down].y - rect.y))] if plate.overlay else [(over, (0.0, 0.0))]

    strict, relative = ring_name in centring_check.STRICT_RINGS, ring_name in centring_check.RELATIVE_RINGS
    hole = centring_check.opening(_image(ring), strict, relative, pocket_only=ring_name in centring_check.POCKET_RINGS)
    if hole is None:
        raise error(f"{ring_name} opening unreadable")
    # Inside the circle round the opening that no pixel of the ring (its soft shadow too) reaches, and inside the face at every place tried, the picture is the face alone.
    h, w = ring.shape[:2]
    ys, xs = np.nonzero(ring[..., 3] > CLEAR)
    clear = float(np.hypot((xs + 0.5 - hole[0] * w) / w * ring_rect.w, (ys + 0.5 - hole[1] * h) / h * ring_rect.h).min()) - 1.0 - REACH
    middle = ring_rect.x + hole[0] * ring_rect.w, ring_rect.y + hole[1] * ring_rect.h

    def inside(u: np.ndarray, v: np.ndarray) -> np.ndarray:
        x, y = rect.x + u * rect.w, rect.y + v * rect.h
        return (np.hypot(x - middle[0], y - middle[1]) <= clear) & (np.hypot(x - centre[0], y - centre[1]) <= radius - 1.5 - REACH)

    before = centring_check.face_circle(_image(face))
    after = centring_check.face_circle(_image(tab_render_check.over(face, over) if plate.overlay else over)) if face.shape == over.shape else None
    dome = centring_check._face_fit(folder.name, plate.name, "idle", _image(face))
    if dome is None or before is None or after is None:
        raise error(f"dome unreadable: {plate.name}")
    centre = rect.x + before[0] / face.shape[1] * rect.w, rect.y + before[1] / face.shape[0] * rect.h
    radius = before[2] / face.shape[1] * rect.w
    cover = max(before[2], after[2]) / face.shape[1] * rect.w      # the pressed layer may reach over the ring's inner side (the top strip's, ARC-UI-5869)
    moved = after[0] - before[0], after[1] - before[1]      # px of the texture: how far the pressed look moves the dome
    if plate.art in PRESSED_FACE:
        scale, wanted = face.shape[1] / plate.units[0], PRESSED_FACE[plate.art]
        try:
            x, y, _, _ = big_button_kit.face_circle(_image(over), scale, (before[0] / scale, before[1] / scale))
        except big_button_kit.BigButtonError as failure:
            raise error(f"painted face unreadable: {down}: {failure}") from failure
        moved = (x - wanted[0]) * scale, (y - wanted[1]) * scale

    ys, xs = np.mgrid[0:picture.shape[0], 0:picture.shape[1]]
    seen = inside((xs + 0.5 + ox - rect.x) / rect.w, (ys + 0.5 + oy - rect.y) / rect.h)
    xs, ys = xs[seen], ys[seen]

    def difference(layers: list, dx: float, dy: float) -> float:
        out = np.zeros((len(xs), 4))
        for layer, shift in layers:
            top = tab_render_check.sampled(layer, (rect.x - ox + shift[0] + dx, rect.y - oy + shift[1] + dy), (rect.w, rect.h), xs, ys)
            top[:, :3] *= top[:, 3:4] / 255.0          # the GPU filters these textures with straight alpha
            out = top + out * (1 - top[:, 3:4] / 255.0)
        return float(np.abs(picture[ys, xs, :3] - out[:, :3]).mean())

    if plate.overlay:
        places = [(float(dx), float(dy)) for dx in range(-REACH, REACH + 1) for dy in range(-REACH, REACH + 1)]
    else:      # the face and its sign have the contrast to be read finer than a px, and the round-part layer does draw it between px
        at = tab_render_check.register(picture, pressed, (rect.w, rect.h), (rect.x - ox, rect.y - oy), inside, straight=True)
        places = [(at.x - rect.x + ox, at.y - rect.y + oy)]
    off, dx, dy = min((difference(pressed, *at), *at) for at in places)
    unpressed = min(difference(idle, *at) for at in places)
    if off > tab_render_check.ERROR_LIMIT:
        raise error(f"the pressed face does not look like this kit's in the picture (mean difference {off:.1f}, limit {tab_render_check.ERROR_LIMIT})")
    if unpressed <= off:
        raise error(f"the picture shows the idle face (mean difference {unpressed:.1f}, with the pressed layer {off:.1f})")

    def outside(u: np.ndarray, v: np.ndarray) -> np.ndarray:
        return np.hypot(ring_rect.x + u * ring_rect.w - centre[0] - dx, ring_rect.y + v * ring_rect.h - centre[1] - dy) >= radius + 1.5

    if plate.circle is not None:
        picture = _unshaded(picture, plate, (rect.x - ox + dx, rect.y - oy + dy), (rect.w, rect.h))
    if cover > radius + 0.5:
        # ARC-UI-5869: the pressed part covers the ring but for a hair, so the ring counts where it is laid (whole px); `top_round_measure.py` reads both in the picture, the ring from the idle one.
        ring_x, ring_y = ring_rect.x - ox, ring_rect.y - oy
    else:
        ring_found = tab_render_check.register(picture, [(ring, (0.0, 0.0))], (ring_rect.w, ring_rect.h), (ring_rect.x - ox, ring_rect.y - oy), outside, straight=True)
        if ring_found.error > tab_render_check.ERROR_LIMIT:
            raise error(f"{ring_name} does not look like this kit's in the picture (mean difference {ring_found.error:.1f}, limit {tab_render_check.ERROR_LIMIT})")
        ring_x, ring_y = ring_found.x, ring_found.y
    found = rect.x - ox + dx, rect.y - oy + dy
    dome_at = found[0] + (dome[0] + moved[0]) / face.shape[1] * rect.w, found[1] + (dome[1] + moved[1]) / face.shape[0] * rect.h
    px = ring_x + hole[0] * ring_rect.w - dome_at[0], ring_y + hole[1] * ring_rect.h - dome_at[1]
    per_unit = units[plate.name].w / plate.units[0], units[plate.name].h / plate.units[1]
    laid = None
    if not plate.overlay:
        laid = ((ring_x + hole[0] * ring_rect.w - found[0] - after[0] / over.shape[1] * rect.w) / per_unit[0], (ring_y + hole[1] * ring_rect.h - found[1] - after[1] / over.shape[0] * rect.h) / per_unit[1])
    return (px[0] / per_unit[0], px[1] / per_unit[1]), px, laid


def rows(captures: Path, kit_root: Path, parts: dict[str, socket_check.Socketed] | None = None, sizes: tuple[str, ...] = centring_check.SIZES) -> list[centring_check.RingRow]:
    """One row a held button and size; a size, button or picture that is not there is a failed row."""
    parts = parts if parts is not None else {part.name: part for part in socket_check.socketed()}
    out = []
    for window, wanted in BUTTONS.items():
        for size in sizes:
            path = captures / "pressed" / f"{window}-{size}.json"
            try:
                capture = json.loads(path.read_text(encoding="utf-8"))
                entries = capture["buttons"]
                folder = kit_root / capture["step"]
                if capture["schema"] != 1 or sorted(entry["art"] for entry in entries) != sorted(wanted):
                    raise ValueError("schema 1 with the held buttons of arts " + ", ".join(map(str, wanted)) + " was expected")
            except (OSError, ValueError, KeyError, TypeError) as error:
                out.append(centring_check.RingRow(window, "pressed", 0, size, None, None, None, f"no capture of the held buttons: {path.name}: {error}"))
                continue
            for entry in entries:
                art = entry["art"]
                ring = next(name for name, arts in centring_check.RINGS.items() if art in arts)
                plate = next(part for part in parts.values() if part.art == art)
                state = f"pressed {entry['button']}"
                try:
                    units, px, laid = _measure(entry, tab_render_check.read(captures / "pressed" / entry["picture"]), folder, plate, ring)
                    out.append(centring_check.RingRow(window, ring, art, size, units, px, None, state=state, laid=laid))
                except (tab_render_check.TabRenderError, OSError, KeyError) as error:
                    out.append(centring_check.RingRow(window, ring, art, size, None, None, None, str(error), state=state))
    return out


def table_text(found: list[centring_check.RingRow]) -> str:
    def pair(value: tuple[float, float] | None, digits: int) -> str:
        return "-" if value is None else f"{value[0]:+.{digits}f}, {value[1]:+.{digits}f}"

    lines = ["", f"# Held buttons in the rendered frame (limit {centring_check.LIMIT} original units, or half a device pixel on each axis: the pixel grid)", "",
             f"{len(found)} rows (button, size), {sum(not r.passed for r in found)} fail, {sum(r.grid for r in found)} inside the pixel grid only.", "",
             "| window | button | art | ring | size | opening - pressed dome x, y (units) | in device px | opening - the face as laid x, y (units) | result |", "|---|---|---|---|---|---|---|---|---|"]
    lines += [f"| {r.window} | {r.state or '-'} | {r.art or '-'} | {r.part} | {r.size} | {pair(r.offset, 3)} | {pair(r.pixels, 2)} | {pair(r.laid, 3)} | {r.result}{' - ' + r.note if r.note else ''} |" for r in found]
    return "\n".join(lines) + "\n"
