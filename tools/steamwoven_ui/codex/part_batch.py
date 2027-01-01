"""ARC-DEV-3075: a part batch (plate, glyph, state sheets) from a description file, without a hand script.

`prompt_library.py inbox` builds only the library's own batches. A production batch of parts is described in one JSON file: each part has an id, a kind
(a library `kind-*` prompt), a note, a master size and its references; a reference is a picture cut from original frames (crop, nearest upscale, several
frames side by side as the cells of one sheet) or a file of the local folder (a material cut-out). This tool cuts them, composes each part's prompt
(common rules, the kind prompt, the part id, note and size) and writes the inbox `inbox/<batch>/` with `batch.json` and `README.txt`, ready for
`codex_batch.py run`. It sends nothing. Paths are relative to the local root (`local/steamwoven-ui/` of the main checkout) and stay inside it; images stay
under the ignored `local/` (SWI-PRV-1). Standard library only, on `pngio`.

    python3 -B tools/steamwoven_ui/codex/part_batch.py check DESC.json [--local-root DIR]    (the description, the kinds, the sizes and every source file)
    python3 -B tools/steamwoven_ui/codex/part_batch.py build DESC.json [--local-root DIR]    (the inbox, written fresh: a rebuild gives the same bytes)
    python3 -B tools/steamwoven_ui/codex/part_batch.py self-test

Description (`tools/steamwoven_ui/prompts/batches/*.json` for those kept in git; text only, no pictures):

    {"batch": NAME, "after": null,
     "parts": [{"id": "plate-round-button", "kind": "plate", "note": "...", "size": [1560, 780],      "title": optional, "prompt": optional kind prompt id,
                "references": [{"slot": "original", "name": "original-idle-pressed",
                                "cells": [{"file": "census/frames/470-Combat_Button/f0.png", "crop": [x, y, w, h], "scale": 4}, ...], "gap": 4},
                               {"slot": "sheet", "name": "sheet-round-button-gear", "file": "material-sheet/cutouts/round-button-gear.png"}]}]}

A cell has `file`, optional `crop` [x, y, w, h] and one of `scale` (whole number, nearest) or `to` [w, h] (nearest); a reference with `file` and no `cells` is
one cell. Cells sit side by side, centred vertically, `gap` pixels apart (default 0), on a transparent ground.
"""
from __future__ import annotations

import argparse
import json
import re
import shutil
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.local_dev import folder_names
from tools.steamwoven_ui.shared import pngio
from tools.steamwoven_ui.codex import prompt_library as lib

NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9_-]*$")
KEYS_PART = {"id", "kind", "note", "size", "title", "prompt", "references"}
KEYS_REF = {"slot", "name", "file", "cells", "gap"}
KEYS_CELL = {"file", "crop", "scale", "to"}
MAX_SIDE = 16384


class PartBatchError(ValueError):
    pass


def inside(local_root: Path, relative: str) -> Path:
    if not isinstance(relative, str) or not relative or Path(relative).is_absolute():
        raise PartBatchError(f"path {relative!r} must be relative to the local root")
    path = (local_root / relative).resolve()
    if local_root.resolve() not in path.parents:
        raise PartBatchError(f"path {relative!r} leaves the local root")
    return path


def int_list(value, count: int, what: str) -> list[int]:
    if not isinstance(value, list) or len(value) != count or not all(isinstance(v, int) and not isinstance(v, bool) and v >= 0 for v in value):
        raise PartBatchError(f"{what} must be {count} whole numbers, not negative")
    return value


def cells_of(ref: dict, where: str) -> list[dict]:
    if ("file" in ref) == ("cells" in ref):
        raise PartBatchError(f"{where}: give either `file` or `cells`")
    cells = [{"file": ref["file"]}] if "file" in ref else ref["cells"]
    if not isinstance(cells, list) or not cells:
        raise PartBatchError(f"{where}: `cells` must be a non-empty list")
    for index, cell in enumerate(cells):
        if not isinstance(cell, dict) or set(cell) - KEYS_CELL or "file" not in cell:
            raise PartBatchError(f"{where} cell {index}: a cell has `file` and optionally crop, scale or to")
        if "scale" in cell and "to" in cell:
            raise PartBatchError(f"{where} cell {index}: `scale` and `to` are exclusive")
        if "crop" in cell:
            int_list(cell["crop"], 4, f"{where} cell {index} crop")
        if "to" in cell:
            int_list(cell["to"], 2, f"{where} cell {index} to")
            if not all(cell["to"]):
                raise PartBatchError(f"{where} cell {index}: `to` must not be zero")
        if "scale" in cell and (not isinstance(cell["scale"], int) or isinstance(cell["scale"], bool) or not 1 <= cell["scale"] <= 64):
            raise PartBatchError(f"{where} cell {index}: `scale` is a whole number from 1 to 64")
    return cells


def validate(description: dict, library: dict) -> list[str]:
    """Problems of the description itself (no files read); an empty list is a good description."""
    problems: list[str] = []
    if not NAME.match(str(description.get("batch", ""))):
        problems.append("batch: a plain name (letters, digits, - and _) is required")
    parts = description.get("parts")
    if not isinstance(parts, list) or not parts:
        return problems + ["parts: a non-empty list is required"]
    prompts = {p["id"]: p for p in library["prompts"]}
    seen: set[str] = set()
    for index, part in enumerate(parts):
        where = f"part {index}"
        try:
            if not isinstance(part, dict) or set(part) - KEYS_PART:
                raise PartBatchError(f"{where}: unknown or missing keys (allowed {sorted(KEYS_PART)})")
            ident = part.get("id", "")
            where = f"part {ident or index}"
            if not NAME.match(str(ident)):
                raise PartBatchError(f"{where}: `id` must be a plain name")
            if ident in seen:
                raise PartBatchError(f"{where}: duplicate id")
            seen.add(ident)
            if not part.get("kind"):
                raise PartBatchError(f"{where}: `kind` is required")
            prompt_id = part.get("prompt") or f"kind-{part['kind']}"
            entry = prompts.get(prompt_id)
            if entry is None or entry.get("group") != "kind":
                raise PartBatchError(f"{where}: `{prompt_id}` is no kind prompt of the library")
            if part["kind"] != entry["kind"]:
                raise PartBatchError(f"{where}: kind {part['kind']} does not match prompt {prompt_id} (kind {entry['kind']})")
            if not isinstance(part.get("note"), str) or not part["note"].strip():
                raise PartBatchError(f"{where}: `note` is required")
            width, height = int_list(part.get("size"), 2, f"{where} size")
            if not (width and height) or width % lib.MASTER_GRID or height % lib.MASTER_GRID or max(width, height) > MAX_SIDE:
                raise PartBatchError(f"{where}: size {width} x {height} must be a multiple of {lib.MASTER_GRID} px, at most {MAX_SIDE}")
            slots = set(entry.get("references", []))
            names: set[str] = set()
            for ref in part.get("references", []):
                if not isinstance(ref, dict) or set(ref) - KEYS_REF:
                    raise PartBatchError(f"{where}: a reference has {sorted(KEYS_REF)}")
                if ref.get("slot") not in library["reference_slots"]:
                    raise PartBatchError(f"{where}: unknown reference slot {ref.get('slot')!r}")
                if ref["slot"] not in slots:
                    raise PartBatchError(f"{where}: prompt {prompt_id} lists the slots {sorted(slots)}, not {ref['slot']}")
                name = ref.get("name", "")
                if not NAME.match(str(name)) or name in names:
                    raise PartBatchError(f"{where}: reference `name` must be a unique plain name")
                names.add(name)
                if "gap" in ref and (not isinstance(ref["gap"], int) or isinstance(ref["gap"], bool) or not 0 <= ref["gap"] <= 1024):
                    raise PartBatchError(f"{where}: `gap` is a whole number from 0 to 1024")
                cells_of(ref, f"{where} reference {name}")
        except PartBatchError as error:
            problems.append(str(error))
    return problems


def nearest(image: pngio.Image, width: int, height: int) -> pngio.Image:
    out = bytearray(width * height * 4)
    for y in range(height):
        sy = min(image.h - 1, int((y + 0.5) * image.h / height))
        for x in range(width):
            sx = min(image.w - 1, int((x + 0.5) * image.w / width))
            out[(y * width + x) * 4:(y * width + x) * 4 + 4] = image.data[(sy * image.w + sx) * 4:(sy * image.w + sx) * 4 + 4]
    return pngio.Image(width, height, out)


def cut_cell(local_root: Path, cell: dict, where: str) -> pngio.Image:
    path = inside(local_root, cell["file"])
    if not path.is_file():
        raise FileNotFoundError(f"{where}: missing {cell['file']}")
    image = pngio.read(path)
    if "crop" in cell:
        x, y, w, h = cell["crop"]
        if not (w and h) or x + w > image.w or y + h > image.h:
            raise PartBatchError(f"{where}: crop {cell['crop']} lies outside {cell['file']} ({image.w} x {image.h})")
        image = image.crop(x, y, w, h)
    if "scale" in cell:
        size = (image.w * cell["scale"], image.h * cell["scale"])
    else:
        size = tuple(cell.get("to", (image.w, image.h)))
    if max(size) > MAX_SIDE:  # checked before the output is allocated
        raise PartBatchError(f"{where}: the cell would be {size[0]} x {size[1]}, over {MAX_SIDE}")
    return nearest(image, *size) if size != (image.w, image.h) else image


def lay_out(cells: list[pngio.Image], gap: int) -> pngio.Image:
    if len(cells) == 1:
        return cells[0]
    width = sum(c.w for c in cells) + gap * (len(cells) - 1)
    height = max(c.h for c in cells)
    if width > MAX_SIDE:
        raise PartBatchError(f"the sheet is {width} wide, over {MAX_SIDE}")
    sheet = pngio.Image.blank(width, height)
    x = 0
    for cell in cells:
        top = (height - cell.h) // 2
        for row in range(cell.h):
            start = ((top + row) * width + x) * 4
            sheet.data[start:start + cell.w * 4] = cell.data[row * cell.w * 4:(row + 1) * cell.w * 4]
        x += cell.w + gap
    return sheet


def build(description: dict, local_root: Path, library: dict | None = None, prompts_dir: Path = lib.PROMPTS) -> dict:
    """Write `inbox/<batch>/` fresh from the description; returns {"inbox", "items"}. Nothing is sent anywhere."""
    library = library or lib.load(prompts_dir)
    problems = validate(description, library)
    if problems:
        raise PartBatchError("; ".join(problems))
    batch = description["batch"]
    # cut everything first into a scratch folder beside the inbox, so a missing source leaves an earlier inbox untouched
    inbox = local_root / "inbox" / batch
    if why := folder_names.refusal(inbox):
        raise PartBatchError(why)
    inbox.parent.mkdir(parents=True, exist_ok=True)
    stage = Path(tempfile.mkdtemp(prefix=f".{batch}-", dir=inbox.parent))
    try:
        (stage / "prompts").mkdir()
        items = []
        for part in description["parts"]:
            ident = part["id"]
            entry = next(p for p in library["prompts"] if p["id"] == (part.get("prompt") or f"kind-{part['kind']}"))
            width, height = part["size"]
            text = lib.compose(library, entry["id"], {"part_id": ident, "part_note": part["note"].strip(), "width": str(width), "height": str(height)}, prompts_dir)
            (stage / "prompts" / f"{ident}.txt").write_text(text, encoding="utf-8")
            refs = []
            for ref in part.get("references", []):
                where = f"{ident} reference {ref['name']}"
                cells = [cut_cell(local_root, cell, where) for cell in cells_of(ref, where)]
                target = stage / "refs" / ident
                target.mkdir(parents=True, exist_ok=True)
                file = target / f"{ref['name']}.png"
                pngio.write(file, lay_out(cells, ref.get("gap", 0)))
                refs.append({"slot": ref["slot"], "file": f"refs/{ident}/{file.name}", "sha256": lib.sha256_file(file)})
            items.append({"id": ident, "title": part.get("title") or f"{ident}: {part['kind']}", "prompt_file": f"prompts/{ident}.txt",
                          "prompt_sha256": lib.sha256_text(text), "size": [width, height], "references": refs, "outbox_file": f"outbox/{batch}/{ident}.png"})
        lib.write_batch_files(stage, batch, description.get("after"), items, local_root)
        if inbox.exists():
            shutil.rmtree(inbox)
        stage.chmod(0o755)  # mkdtemp makes it owner-only; the inboxes of prompt_library are not
        stage.rename(inbox)
    except BaseException:
        shutil.rmtree(stage, ignore_errors=True)
        raise
    return {"inbox": str(inbox), "items": len(items)}


def check(description: dict, local_root: Path, library: dict | None = None) -> list[str]:
    """The description's problems plus every source file that is missing or a crop that does not fit (reads the frames, writes nothing)."""
    library = library or lib.load()
    problems = validate(description, library)
    if problems:
        return problems
    for part in description["parts"]:
        for ref in part.get("references", []):
            where = f"{part['id']} reference {ref['name']}"
            try:
                for cell in cells_of(ref, where):
                    cut_cell(local_root, cell, where)
            except (PartBatchError, FileNotFoundError, pngio.PngError) as error:
                problems.append(str(error))
    return problems


def self_test() -> int:
    library = lib.load()
    good = {"batch": "t", "parts": [{"id": "p1", "kind": "plate", "note": "n", "size": [12, 6], "references": [{"slot": "original", "name": "o", "file": "a.png"}]}]}
    assert validate(good, library) == [], validate(good, library)
    bad = json.loads(json.dumps(good))
    bad["parts"][0]["size"] = [13, 6]
    assert validate(bad, library), "size off the grid must fail"
    print("PART BATCH self-test PASS")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("self-test")
    for name in ("check", "build"):
        cmd = sub.add_parser(name)
        cmd.add_argument("description", type=Path)
        cmd.add_argument("--local-root", type=Path)
    args = parser.parse_args(argv)
    if args.command == "self-test":
        return self_test()
    try:
        description = json.loads(args.description.read_text(encoding="utf-8"))
        local = args.local_root or lib.default_local_root()
        if args.command == "check":
            problems = check(description, local)
            for problem in problems:
                print(f"PROBLEM {problem}")
            print(f"PART BATCH check {'FAIL' if problems else 'PASS'}: {len(description.get('parts', []))} parts")
            return 1 if problems else 0
        info = build(description, local)
        print(f"INBOX {info['inbox']}: {info['items']} items (nothing sent; run codex_batch.py run {description['batch']} --dry-run first)")
        return 0
    except (PartBatchError, KeyError, FileNotFoundError, OSError, ValueError, pngio.PngError) as error:
        print(f"PART BATCH FAIL: {error}")
        return 1


if __name__ == "__main__":
    sys.exit(main())
