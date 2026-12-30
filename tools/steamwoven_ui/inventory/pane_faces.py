"""ARC-UI-5993: clean faces of OK, Cancel and the arrow of the quantity pane (arts 33, 32, 299), by rule from the original's own pictures, nothing generated.

    PY -B tools/steamwoven_ui/inventory/pane_faces.py --out DIR [--local-root DIR]          # PY: the private venv of schematic.py (numpy, scipy, Pillow)

Writes the HD pack's nine frames `done_big-f000..2`, `cncl_big-f000..2` (152 x 148 px) and `sm_rightarrow-f000..2` (92 x 92 px; 0 idle, 1 pressed, 2 hover), and the kit's `plate.sm_rightarrow`, `_pressed`, `_hover` (84 x 84 px).
The game draws OK and Cancel from the pack (also as Delete of the save window and on the map note's pane, arts 202 and 203 are the same files) and the arrow from the kit.

- A face is the dome with its sign and nothing of the ring: the ring belongs to the picture below (`iron_panes.py`, art 298), and the face is one circle about that ring's middle.
- The save window's background (art 745) has a hole where the original leaves a quarter of the Delete button's ring to art 32: the clean Cancel needs the kit's `hardware.delete_ring` drawn there by the game first (see the TRD).
- The dome is the original's, turned about its middle (`menu_backdrop.dome_face`); the signs of OK and Cancel are those of the kit (`menu_backdrop.SIGNS`), the arrow is the original's cells as even squares in a straight outline (TRD rule E).
- The frame of arts 32 and 33 ends 16.65 units left of the middle and the socket is 18.1 wide, so the circle ends there at the frame's edge: there the face passes softly into the socket's own black.

Local art in, local art out; no original or derived pixel is in git. Same inputs give the same bytes.
"""
from __future__ import annotations

import argparse
import dataclasses
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.controls import disc_kit  # noqa: E402
from tools.steamwoven_ui.menus import menu_backdrop as mb  # noqa: E402

BIG_AT, BIG_RADIUS, BIG_PX = (16.65, 17.20), 18.0, (152, 148)       # units of arts 32 and 33: the middle of the pane's ring (iron_panes.ROUNDS less the button's place) and the reach of the dome's black
EDGE = 1.4                                          # units: that soft passage
SMALL_AT, SMALL_RADIUS, SMALL_UNITS = (11.55, 11.40), 10.9, (23, 23)
SMALL_SIZES = {"pack": (92, 92), "kit": (84, 84)}
STATES = {0: "", 1: "_pressed", 2: "_hover"}
ARROW = ((7.0, 9.0), (13.0, 9.0), (13.0, 7.0), (18.0, 11.5), (13.0, 16.0), (13.0, 14.0), (7.0, 14.0))      # units, on the original's cells
# the arrow by frame: its dark and its light edge, read from the original's cells, and the share of red light round it
STATE_LOOK = {0: ((19, 17, 8), (55, 52, 25), 0.0), 1: ((90, 17, 8), (123, 52, 25), 0.48), 2: ((43, 17, 8), (86, 52, 25), 0.24)}
BARE = 10.1                                         # units from the middle: beyond it the brass's cells begin to mix in
GLOSS = 0.10                                        # the share given back to the arrow's small highlight, which the turning takes down
LAMP_REACH = 5.6                                    # units: how far the lit lamp's glow of OK reaches, as in the original
HALO, HALO_SOFT = (183, 0, 14), 0.8                 # its colour and how far it falls off, units


def big_family() -> disc_kit.Family:
    """The dome as the original paints it: its gloss turns about `disc_kit`'s middle, 0.9 units from the ring's."""
    return dataclasses.replace(disc_kit.family("crescent-big"), master=BIG_PX)


def in_socket(face: np.ndarray) -> np.ndarray:
    """The dome on the black of its socket, cut to one circle about the ring's middle: the dome's shaded side ends in black before that."""
    rows, columns = np.mgrid[:BIG_PX[1], :BIG_PX[0]] + 0.5
    k = BIG_PX[0] / 38
    cover = np.clip((BIG_RADIUS - np.hypot(columns / k - BIG_AT[0], rows / k - BIG_AT[1])) * k + 0.5, 0, 1)
    cover *= np.clip(columns / k / EDGE, 0, 1) * np.clip(rows / k / EDGE, 0, 1)       # where the frame ends before the circle the face passes softly into the socket's own black
    return np.dstack([face[..., :3] * face[..., 3:] / 255, cover * 255])


def small_family(size: tuple[int, int]) -> disc_kit.Family:
    """The arrow's dome reaches the brass: `dome_face` would end it in a black well, so it gets a wider circle and `arrow_faces` cuts it."""
    return disc_kit.Family("arrow", "", SMALL_UNITS, size, SMALL_AT, SMALL_RADIUS + mb.FACE_WELL + 1, SMALL_UNITS, ())


def bare_dome(art: np.ndarray) -> np.ndarray:
    """The arrow's dome alone. A cell under the arrow, its edges or its glow takes the mean of the calm dome beside it (the highlight is no calm dome); a cell the brass reaches takes the dome's own colour just inside it."""
    x, y = np.arange(art.shape[1]) + 0.5, np.arange(art.shape[0])[:, None] + 0.5
    dx, dy = x - SMALL_AT[0], y - SMALL_AT[1]
    far = np.hypot(dx, dy)
    hidden = (x > 5) & (x < 19.5) & (y > 5.5) & (y < 17.5) & (far < 7.6) & ~((art[..., :3] @ mb.LUMA > 40) & (np.ptp(art[..., :2], axis=2) < 12))
    calm = ~hidden & (far < SMALL_RADIUS - 2) & (art[..., :3] @ mb.LUMA < 40)
    share = ndi.gaussian_filter(calm.astype(float), 1.5) + 1e-9
    out = art.copy()
    out[..., :3][hidden] = np.dstack([ndi.gaussian_filter(np.where(calm, art[..., c], 0), 1.5) / share for c in range(3)])[hidden]
    inner = np.minimum(1, BARE / np.maximum(far, 1e-6))
    at = [SMALL_AT[1] + dy * inner - 0.5, SMALL_AT[0] + dx * inner - 0.5]
    out[..., :3] = np.where((far > BARE)[..., None], np.dstack([ndi.map_coordinates(out[..., c], at, order=1) for c in range(3)]), out[..., :3])
    return out


def arrow_sign(fam: disc_kit.Family, dark: tuple, light: tuple) -> np.ndarray:
    """The arrow sunk into the dome: its dark edge toward the light, its light edge away from it; `arrow_cells` lies over its inside."""
    ink = mb.Inks(((0, 0, 0), (0, 0, 0)), (0, 0, 0), ((0, 0, 0), (0, 0, 0)), (dark, dark), (light, light))
    return mb.sign(fam, (ARROW, (0, 0, 1), (0, 0, 0), ink), 0, False)


def halo(fam: disc_kit.Family, share: float) -> np.ndarray:
    """The red light round the lit arrow."""
    whole = arrow_sign(fam, (0, 0, 0), (0, 0, 0))[..., 3] > 127
    far = ndi.distance_transform_edt(~whole) * fam.units[0] / fam.master[0]
    rows, columns = np.mgrid[:fam.master[1], :fam.master[0]] + 0.5
    inside = np.clip(SMALL_RADIUS - 1 - np.hypot(columns * fam.units[0] / fam.master[0] - SMALL_AT[0], rows * fam.units[1] / fam.master[1] - SMALL_AT[1]), 0, 1)
    return np.dstack([np.broadcast_to(np.array(HALO, float), (*far.shape, 3)), 255 * share * np.exp(-(far / HALO_SOFT) ** 2 / 2) * inside])


def arrow_cells(art: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    """The arrow's straight outline with the original's own cells inside as even squares (TRD rule E); a corner the original leaves out takes the nearest cell of the same kind."""
    fine = mb.SIGN_FINE
    y, x = np.mgrid[:SMALL_UNITS[1], :SMALL_UNITS[0]]
    held = (x >= 7) & (x < 18) & (art[..., 0] > 100) & (art[..., 0] - art[..., 1] > 90) & (((y >= 9) & (y < 14)) | (np.abs(y - 11) + x <= 17) & (x >= 13))
    table = np.zeros((*held.shape, 3))
    for kind in (0, 1):
        same = (x + y) % 2 == kind
        near = ndi.distance_transform_edt(~(held & same), return_distances=False, return_indices=True)
        table[same] = art[..., :3][tuple(near)][same]
    rows, columns = np.mgrid[:size[1] * fine, :size[0] * fine] + 0.5
    colour = table[(rows * SMALL_UNITS[1] / size[1] / fine).astype(int), (columns * SMALL_UNITS[0] / size[0] / fine).astype(int)]
    shape = Image.new("L", (size[0] * fine, size[1] * fine))
    ImageDraw.Draw(shape).polygon([(px * size[0] * fine / SMALL_UNITS[0], py * size[1] * fine / SMALL_UNITS[1]) for px, py in ARROW], fill=255)
    cover = np.asarray(shape.resize(size, Image.BOX), float)
    whole = colour.reshape(size[1], fine, size[0], fine, 3).mean((1, 3))
    return np.dstack([whole, cover])


def big_faces(local_root: Path, name: str) -> dict[int, np.ndarray]:
    fam, frames = big_family(), local_root / "census" / "frames"
    idle = mb.dome_face(fam, mb.array(disc_kit.vote_template(fam, disc_kit.plate_frames(frames, fam))))
    down = mb.dome_face(fam, np.median([mb.array(disc_kit.read_frame(frames, fam, m.folder, 1)) for m in fam.members], axis=0))
    shape, sinks = mb.SIGNS[name]
    if name == "done_big":
        shape = (shape[0], (*shape[1][:2], LAMP_REACH), *shape[2:])
    idle, down = in_socket(idle), in_socket(down)
    # The pack's reader refuses a frame with a pixel more than one original pixel outside the original's own outline (rule `masked`, docs/formats/hd-pack.md): a few black ones at the lower right go.
    held = ndi.binary_dilation(mb.array(disc_kit.read_frame(frames, fam, fam.members[0].folder, 0))[..., 3] > 127, np.ones((3, 3))).repeat(4, 0).repeat(4, 1)
    idle[..., 3] *= held
    down[..., 3] *= held
    # The pressed frame's middle is the median of three lit signs, no dome: there the dome at rest stands.
    rows, columns = np.mgrid[:BIG_PX[1], :BIG_PX[0]] + 0.5
    outer = np.clip((np.hypot(columns * fam.units[0] / BIG_PX[0] - fam.centre[0], rows * fam.units[1] / BIG_PX[1] - fam.centre[1]) - 0.55 * fam.radius) / 2, 0, 1)[..., None]
    down[..., :3] = np.minimum(idle[..., :3], idle[..., :3] * (1 - outer) + down[..., :3] * outer)
    return {0: mb.over(idle, mb.sign(fam, shape, 0, False)), 1: mb.over(down, mb.sign(fam, shape, sinks, True)), 2: mb.over(idle, mb.sign(fam, shape, 0, True))}


def arrow_faces(local_root: Path, size: tuple[int, int]) -> dict[int, np.ndarray]:
    fam, out = small_family(size), {}
    folder = local_root / "census" / "frames" / "299-Sm_RightArrow"
    for state, (dark, bright, light) in STATE_LOOK.items():
        art = np.asarray(Image.open(folder / f"f{state}.png").convert("RGBA"), float)
        if art.shape[:2] != SMALL_UNITS:
            raise mb.MenuError(f"{folder.name}/f{state}.png is not {SMALL_UNITS}")
        face = mb.dome_face(fam, bare_dome(art))
        rows, columns = np.mgrid[:size[1], :size[0]] + 0.5
        k = size[0] / SMALL_UNITS[0]
        face[..., 3] = 255 * np.clip((SMALL_RADIUS - np.hypot(columns / k - SMALL_AT[0], rows / k - SMALL_AT[1])) * k + 0.5, 0, 1)
        shine = face[..., :3] @ mb.LUMA
        face[..., :3] = np.clip(face[..., :3] * (1 + GLOSS * np.clip((shine - 90) / 60, 0, 1))[..., None], 0, 255)
        if light:
            face = mb.over(face, halo(fam, light))
        out[state] = mb.over(mb.over(face, arrow_sign(fam, dark, bright)), arrow_cells(art, size))
    return out


def pack_plan(out: Path, names: dict[str, str]) -> None:
    """The importer's plan (docs/formats/hd-pack.md) for the pack frames in `out`: each face with its own alpha as mask."""
    items = []
    for name, art in names.items():
        for state in range(3):
            Image.open(out / f"{name}-f{state:03d}.png").getchannel("A").save(out / f"{name}-f{state:03d}-mask.png")
        items.append({"mode": "ready", "lock": False, "images": [f"{name}-f{state:03d}.png" for state in range(3)],
                      "tiles": [{"art": art, "frame": state, "alphaMask": f"{name}-f{state:03d}-mask.png"} for state in range(3)]})
    plan = {"schema": 1, "kind": "arcanum-steamwoven-hd-interface-plan", "packId": "interface-redraw-4x", "scale": 4, "items": items}
    (out / "plan.json").write_text(json.dumps(plan, indent=2) + "\n", encoding="utf-8")


def into_staging(out: Path, staging: Path) -> None:
    """Puts the frames as they are over the importer's in a staging pack: the importer cuts a face to the original's outline cell by cell, which shows as steps at its edge; the reader allows one original pixel more.
    Then `hd_pack.py refresh --installed STAGING` takes them into its manifest."""
    entries = json.loads((staging / "manifest.json").read_text(encoding="utf-8"))["entries"]
    for path in sorted(out.glob("*-f00?.png")):
        name, state = path.stem.rsplit("-f", 1)
        found = [e["file"] for e in entries if Path(e["file"]).name.startswith(f"{name}-f{int(state)}-")]
        if len(found) != 1:
            raise mb.MenuError(f"{staging} holds {len(found)} entries of {path.name}, not one")
        (staging / found[0]).write_bytes(path.read_bytes())


def build(local_root: Path, out: Path) -> dict:
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    pack = {name: big_faces(local_root, name) for name in ("done_big", "cncl_big")}
    pack["sm_rightarrow"] = arrow_faces(local_root, SMALL_SIZES["pack"])
    for name, faces in pack.items():
        for state, face in faces.items():
            files[f"{name}-f{state:03d}"] = mb.save(face, out / f"{name}-f{state:03d}.png")
    pack_plan(out, {"done_big": "done_big.art", "cncl_big": "cncl_big.art", "sm_rightarrow": "Sm_RightArrow.art"})
    for state, face in arrow_faces(local_root, SMALL_SIZES["kit"]).items():
        files[f"plate.sm_rightarrow{STATES[state]}"] = mb.save(face, out / f"plate.sm_rightarrow{STATES[state]}.png")
    return {"tool": "pane_faces.py", "files": files}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--local-root", type=Path, default=None)
    parser.add_argument("--staging", type=Path, default=None, help="a staging pack built from DIR/plan.json (hd_pack.py stage): lay the frames of --out into it and stop")
    args = parser.parse_args(argv)
    if args.staging is not None:
        into_staging(args.out, args.staging)
        print(f"PANE FACES laid into {args.staging}; next: hd_pack.py refresh")
        return 0
    if args.local_root is None:
        from tools.steamwoven_ui.shared import fit
        args.local_root = fit.default_local_root()
    record = build(args.local_root, args.out)
    (args.out / "pane_faces.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
    print(f"PANE FACES in {args.out}: {', '.join(record['files'])}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
