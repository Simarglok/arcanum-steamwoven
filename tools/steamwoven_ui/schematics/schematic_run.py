"""ARC-UI-4229: `schematic.py build`: read the player's record pictures, run the constructor, write the layers, the numbers and the review sheets (into `local/` only)."""
from __future__ import annotations

import json
import time
from pathlib import Path

import numpy as np
from PIL import Image

from tools.steamwoven_ui.kit import census
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.schematics import schematic_core as core, schematic_context, schematic_sheet as sheet
from tools.steamwoven_ui.schematics.schematic_core import InputError

DEFAULT_PACK = Path.home() / "Library/Application Support/Arcanum Steamwoven Game/hd-packs/interface-redraw-4x"
WINDOW_ART = 365
RECORDS = Path(__file__).resolve().parents[1] / "prompts" / "schematic" / "records.json"
MIN_RECORDS = 20                         # fewer records cannot show what is common to them


def load_rgb(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGB"), float)


def frame_path(local_root: Path, art: int, name: str | None = None) -> Path:
    """The census frame of an interface art: `census/frames/<art>-<name>/f0.png`."""
    frames = local_root / "census" / "frames"
    found = sorted(frames.glob(f"{art}-{name or '*'}/f0.png"))
    if len(found) != 1:
        raise InputError(f"art {art}: {len(found)} census frames under {frames} (the player's census frames are needed)")
    return found[0]


def schematic_arts(path: Path = census.CENSUS_TSV) -> dict[int, str]:
    """Art number -> name of every 295 x 225 record picture of batch B-SCHEMATIC."""
    return {int(a.ident): a.name for a in census.load_arts(path)
            if a.batch == "B-SCHEMATIC" and a.size == (core.UW, core.UH) and a.ident.isdigit()}


def common_page(local_root: Path, arts: dict[int, str]) -> tuple[np.ndarray, np.ndarray, int]:
    """P from the record pictures and the schematic window art."""
    pictures = []
    for art, name in sorted(arts.items()):
        pictures.append(load_rgb(frame_path(local_root, art, name)))
        if pictures[-1].shape != (core.UH, core.UW, 3):
            raise InputError(f"art {art}: the frame is not {core.UW}x{core.UH}")
    if len(pictures) < MIN_RECORDS:
        raise InputError(f"only {len(pictures)} record pictures: at least {MIN_RECORDS} are needed to rebuild the paper and grid")
    return core.template_of(np.stack(pictures)), load_rgb(frame_path(local_root, WINDOW_ART)), len(pictures)


def load_regions(path: Path = RECORDS) -> dict[int, list[dict]]:
    """Art number -> region boxes: of the prompt library's records.json, or of a file {"ART": [{"name", "box"}]}."""
    try:
        data = json.loads(Path(path).read_text(encoding="utf-8"))
        rows = {art: r.get("regions", []) for art, r in data["records"].items()} if "records" in data else data
        for boxes in rows.values():
            for region in boxes:
                if not str(region["name"]).strip() or len([int(v) for v in region["box"]]) != 4:
                    raise ValueError("a region is a name and a box of four numbers")
        return {int(art): boxes for art, boxes in rows.items() if boxes}
    except (ValueError, KeyError, TypeError, AttributeError) as error:
        raise InputError(f"{path}: not a region list ({error})") from error


def pack_frame(pack: Path, name: str) -> Image.Image | None:
    found = sorted(pack.glob(f"interface/schematics/*/{name.lower().replace('.', '_')}-f000.png"))
    return Image.open(found[0]).convert("RGBA") if found else None


def build_record(art: int, drawing: Path, picture: np.ndarray, template: np.ndarray, page: core.Page, key: str, ground: str = "key", regions: list[dict] | None = None) -> dict:
    """The whole constructor on one record; returns the arrays and the numbers."""
    try:
        source = pngio.read(drawing)
    except pngio.PngError as error:
        raise InputError(f"{drawing}: {error}") from error
    parchment = None
    if ground == "parchment":
        source, parchment = core.key_parchment(source)
        key = "#{:02X}{:02X}{:02X}".format(*core.PARCHMENT_KEY)
    mask, opened = core.read_shape(picture, template, art in core.OWN_PAPER)
    cutout, report = core.cut(source, key)
    plain, _ = core.cut(source, key, despill=False)     # only for the 4x edge sheet: what the despill changed
    fitted = core.register(cutout, core.original_ink(picture, template), mask, opened)
    params = (fitted["sx"], fitted["sy"], fitted["tx"], fitted["ty"])
    cutout, plain = core.warp(cutout, params), core.warp(plain, params)
    ring = core.MIRRORED_RINGS.get(art)
    if ring:                                            # after the fit: the region is in units of the picture
        cutout, plain = core.mirror_rows(cutout, ring), core.mirror_rows(plain, ring)
    toned = mask | (opened & (core.box(cutout[..., 3], core.UW, core.UH) > 127))      # open paper the drawing paints is a pale part of its tone; a real opening is not
    ink, colour = core.recolour(cutout, picture, template, toned, art in core.FLAT_EMBLEMS, core.GAIN_BOUNDS.get(art, core.BROAD_GAIN), core.TAIL_FLOOR.get(art, 0.0))
    layer = core.multiply_layer(ink, cutout)
    canvas = page.compose(layer)
    shape = core.measure(cutout, picture, template, mask, page.record(canvas), opened)
    failures = [f"cut: {g}" for g in report["gates"]]
    if not fitted["within_bounds"]:
        failures.append(f"fit: needs scale {fitted['sx']}, {fitted['sy']} and shift {fitted['tx']}, {fitted['ty']}, outside "
                        f"{core.MAX_SCALE:.0%} / {core.MAX_SHIFT:g} units: generate again")
    failures += [f"shape: {f}" for f in shape.pop("failures")]
    numbers = {"fit": fitted, "shape": shape, "recolour": colour, "mirrored_ring": ring,
               "cut": {k: report[k] for k in ("key", "despill", "spill", "halo_final", "specks_removed_px", "pockets") if k in report},
               "parchment": parchment, "regions": core.region_table(mask, opened, core.box(cutout[..., 3], core.UW, core.UH) > 127, regions or []),
               "failures": failures}
    return {"cutout": np.clip(np.rint(cutout), 0, 255).astype(np.uint8), "plain": np.clip(np.rint(plain), 0, 255).astype(np.uint8),
            "ink": layer, "rect": np.rint(page.rectangle(canvas)).astype(np.uint8), "preview": np.rint(page.record(canvas)).astype(np.uint8), "numbers": numbers}


def build(records: list[tuple[int, Path]], local_root: Path, out: Path, pack: Path, key: str, notes: dict[int, str] | None = None, context: dict[int, dict] | None = None, decide: dict[int, str] | None = None, changed: frozenset = frozenset(),
          ground: str = "key", regions: dict[int, list[dict]] | None = None) -> int:
    arts = schematic_arts()
    for art, drawing in records:
        if art not in arts:
            raise InputError(f"art {art} is not a {core.UW}x{core.UH} picture of batch B-SCHEMATIC")
        if not drawing.is_file():
            raise InputError(f"drawing {drawing} not found")
    template, window, used = common_page(local_root, arts)
    page = core.Page(window, template)
    out.mkdir(parents=True, exist_ok=True)
    Image.fromarray(template.astype(np.uint8)).save(out / "paper-and-grid.png")
    results, refused, written, failed = [], {}, 0, 0
    for art, drawing in records:
        started = time.monotonic()
        folder = out / str(art)
        try:
            picture = load_rgb(frame_path(local_root, art, arts[art]))
            made = build_record(art, drawing, picture, template, page, key, ground, (regions or {}).get(art))
        except (InputError, OSError) as error:        # one bad input does not stop the others
            refused[str(art)] = {"name": arts[art], "drawing": drawing.name, "failures": [f"not built: {error}"]}
            failed += 1
            print(f"{art} {arts[art]}: FAIL (not built)\n    {error}", flush=True)
            continue
        made.update(art=art, name=arts[art], picture=picture, pack=pack_frame(pack, arts[art]), drawing=drawing.name,
                    note=" ".join(filter(None, [core.RING_NOTE if art in core.MIRRORED_RINGS else None, (notes or {}).get(art)])) or None,
                    context=schematic_context.text_of(context, art) if context and art in context else None)
        folder.mkdir(exist_ok=True)
        Image.fromarray(made["cutout"], "RGBA").save(folder / "cutout.png")
        Image.fromarray(made["ink"], "RGB").save(folder / "ink.png")
        Image.fromarray(made["preview"]).save(folder / "preview.png")
        written += sheet.write_record_sheets(made, out / "sheets", (decide or {}).get(art))
        for large in ("cutout", "plain", "ink", "preview"):
            del made[large]                           # a batch of every record must not hold them all
        failures = made["numbers"]["failures"]
        failed += bool(failures)
        print(f"{art} {arts[art]}: {'FAIL' if failures else 'PASS'} ({time.monotonic() - started:.0f} s)", flush=True)
        if made["numbers"]["mirrored_ring"]:
            print(f"    mirrored by rule: {core.MIRRORED_RINGS[art]}")
        for reason in failures:
            print(f"    {reason}")
        results.append(made)
    built = {str(r["art"]): {"name": r["name"], "drawing": r["drawing"], "note": r["note"], **r["numbers"]} for r in results}
    metrics = {"template_records": used, "bounds": core.BOUNDS, "records": {**built, **refused}}
    (out / "metrics.json").write_text(json.dumps(metrics, indent=1) + "\n")
    written += sheet.write_overviews(results, out / "sheets", changed)
    print(f"wrote {len(results)} of {len(records)} records, metrics.json and {written} sheets into {out}")
    return 1 if failed else 0
