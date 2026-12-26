"""ARC-UI-4480: the Codex batch of schematic records (TRD "Schematic record constructor (ARC-UI-3152)"): the prompt with its reference roles, the inbox folder the runner
reads, the folder of a refused record for another service, and local edits of an accepted drawing. Run through `schematic.py` (`inbox`, `refused`, `edit-check`); everything is written below the ignored `local/steamwoven-ui` only."""
from __future__ import annotations

import json
import re
import shutil
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

import pngio
import prompt_library
import schematic_core as core
import schematic_run
from schematic_core import InputError

FOLDER = prompt_library.PROMPTS / "schematic"
CANVAS = (1200, 900)                     # a reference: the picture enlarged 4 times with the generator's side padding (2.5 units, 10 px)


def load(folder: Path = FOLDER) -> dict:
    return json.loads((folder / "records.json").read_text(encoding="utf-8"))


def references_text(data: dict, record: dict, has_pack: bool) -> dict[str, str]:
    """The role lines of a record: the schematic always, the detail art, the sketch and the pack where the record has them, then its other pictures."""
    roles, extra = data["roles"], []
    if has_pack:
        extra.append(roles["pack"])
    extra += [e["text"] for e in record.get("extra_files", [])] + [record[k]["text"] for k in ("extra",) if record.get(k)]
    line = lambda name: f"{roles[name]}{' ' + record[name]['text'].strip() if record[name].get('text') else ''}\n" if record.get(name) else ""
    return {"detail_art": line("detail_art"), "schematic": roles["schematic"] + "\n", "sketch": line("sketch"), "extra": "".join(t.strip() + "\n" for t in extra)}


def compose(data: dict, art: int, has_pack: bool, folder: Path = FOLDER) -> str:
    """The full prompt of one record."""
    record = data["records"].get(str(art))
    if record is None:
        raise InputError(f"art {art} has no lines in {folder / 'records.json'}")
    variant = data["variants"]["pack" if has_pack else "original"]
    text = (folder / "record.txt").read_text(encoding="utf-8").format(
        subject=record["subject"], details=record["details"], priority=variant["priority"], style=variant["style"],
        **references_text(data, record, has_pack), **data["grounds"][record["ground"]])
    if not text.isascii():
        raise InputError(f"art {art}: the prompt is not plain ASCII")
    return text


def on_canvas(picture: Image.Image, smooth: bool = False) -> Image.Image:
    """A record-shaped picture on the generator's 4:3 canvas, its edge columns carried into the side padding."""
    big = picture.convert("RGB").resize((1180, 900), Image.LANCZOS if smooth else Image.NEAREST)
    out = Image.new("RGB", CANVAS)
    out.paste(big.crop((0, 0, 1, 900)).resize((10, 900)), (0, 0))
    out.paste(big.crop((1179, 0, 1180, 900)).resize((10, 900)), (1190, 0))
    out.paste(big, (10, 0))
    return out


def fitted(picture: Image.Image) -> Image.Image:
    """A picture of any shape inside the 4:3 canvas on white: small game art enlarged by a whole number, larger pictures scaled down, never stretched."""
    rgba = picture.convert("RGBA")
    scale = min(CANVAS[0] / rgba.width, CANVAS[1] / rgba.height)
    size = (rgba.width * int(scale), rgba.height * int(scale)) if scale >= 1 else (max(round(rgba.width * scale), 1), max(round(rgba.height * scale), 1))
    rgba = rgba.resize(size, Image.NEAREST if scale >= 1 else Image.LANCZOS)
    out = Image.new("RGBA", CANVAS, (255, 255, 255, 255))
    out.alpha_composite(rgba, ((CANVAS[0] - size[0]) // 2, (CANVAS[1] - size[1]) // 2))
    return out.convert("RGB")


def local_file(local_root: Path, text: str) -> Path:
    path = (local_root / text).resolve()
    if not path.is_relative_to(local_root.resolve()) or not path.is_file():
        raise InputError(f"reference {text} is not a file below {local_root}")
    return path


def reference_pictures(data: dict, art: int, local_root: Path, pack: Path) -> tuple[list[tuple[str, str, Image.Image]], bool]:
    """(slot, file name, picture) of every reference of a record in the prompt's order, and whether a pack frame is among them."""
    record = data["records"].get(str(art))
    if record is None:
        raise InputError(f"art {art} has no lines in records.json")
    frame = schematic_run.frame_path(local_root, art)
    found = None if record.get("no_pack") else schematic_run.pack_frame(pack, frame.parent.name.split("-", 1)[1])
    out = []
    if record.get("detail_art"):
        out.append(("DETAIL ART", "detail-art.png", fitted(Image.open(local_file(local_root, record["detail_art"]["path"])))))
    out.append(("SCHEMATIC", "original.png", on_canvas(Image.open(frame))))
    if record.get("sketch"):
        out.append(("SKETCH", "sketch.png", fitted(Image.open(local_file(local_root, record["sketch"]["path"])))))
    if found is not None:
        out.append(("PACK", "pack.png", on_canvas(found, smooth=True)))
    for extra in record.get("extra_files", []):
        out.append((extra["label"], "-".join(extra["label"].lower().split()) + ".png", fitted(Image.open(local_file(local_root, extra["path"])))))
    if record.get("extra"):
        out.append(("EXTRA", "extra.png", on_canvas(Image.open(schematic_run.frame_path(local_root, record["extra"]["art"])))))
    if record.get("extra2"):
        out.append(("EXTRA 2", "extra2.png", fitted(Image.open(schematic_run.frame_path(local_root, record["extra2"]["art"])).crop(tuple(record["extra2"]["box"])))))
    return out, found is not None


def check_batch_name(name: str) -> str:
    if not name or not name.replace("-", "").replace("_", "").replace(".", "").isalnum() or name.startswith("."):
        raise InputError(f"batch name {name!r}: letters, digits, '-', '_' and '.' only")
    return name


def write_item(root: Path, batch: str, item: str, title: str, text: str, pictures: list[tuple[str, str, Image.Image]]) -> dict:
    refs = root / "refs" / item
    refs.mkdir(parents=True)
    rows = []
    for slot, file, picture in pictures:
        if (refs / file).exists():
            raise InputError(f"{item}: two references are named {file}")
        picture.save(refs / file)
        rows.append({"slot": slot, "file": f"refs/{item}/{file}", "sha256": prompt_library.sha256_file(refs / file)})
    (root / "prompts").mkdir(exist_ok=True)
    (root / "prompts" / f"{item}.txt").write_text(text, encoding="utf-8")
    return {"id": item, "title": title, "prompt_file": f"prompts/{item}.txt", "prompt_sha256": prompt_library.sha256_text(text), "size": list(CANVAS),
            "references": rows, "outbox_file": f"outbox/{batch}/{item}.png"}


def write_batch(local_root: Path, batch: str, make) -> Path:
    """`make(root)` returns the items; the folder appears whole or not at all, and an existing batch is never touched."""
    check_batch_name(batch)
    root = local_root / "inbox" / batch
    for taken in (root, local_root / "outbox" / batch):
        if taken.exists():
            raise InputError(f"{taken} exists: choose another batch name")
    part = root.with_name(f".{batch}.part")
    if part.exists():
        raise InputError(f"{part} is left of a stopped run: look at it and remove it")
    part.mkdir(parents=True)
    try:
        items = make(part)
        (part / "batch.json").write_text(json.dumps({"batch": batch, "items": items}, indent=1) + "\n", encoding="utf-8")
        part.rename(root)
    except BaseException:
        shutil.rmtree(part)                              # made by this call only
        raise
    return root


def build_inbox(batch: str, arts: list[int], local_root: Path, pack: Path, folder: Path = FOLDER) -> Path:
    """`inbox/<batch>/`: per record the prompt and its references, and batch.json for `codex_batch.py run`."""
    data = load(folder)
    if not arts or len(set(arts)) != len(arts):
        raise InputError("give each art once, at least one")

    def make(root):
        items = []
        for art in arts:
            pictures, has_pack = reference_pictures(data, art, local_root, pack)
            items.append(write_item(root, batch, f"art-{art}", f"schematic record {art}", compose(data, art, has_pack, folder), pictures))
        return items

    return write_batch(local_root, batch, make)


# --- records a moderation refusal sets aside ------------------------------------------------------------------------------------------------

OTHER_SERVICE = Path("work") / "ARC-UI-2486" / "other-service"
MODERATION = re.compile(r"moderation|safety|polic(y|ies)|\b(illicit|violence)\b", re.I)    # Codex may tell it in Russian with the category alone in English
LIST_FILE, LIST_HEAD = "list.tsv", ("art", "name", "refused", "batches", "last_refusal", "answer")


def refusals(local_root: Path, art: int) -> list[dict]:
    """The records of the runner in which moderation refused this art, oldest first."""
    found = []
    for path in sorted((local_root / "outbox").glob(f"*/art-{art}.provenance*.json")):
        record = json.loads(path.read_text(encoding="utf-8"))
        if record.get("outcome") == "refused" and MODERATION.search(record.get("refusal_text") or record.get("detail") or ""):
            found.append(record)
    return sorted(found, key=lambda r: (r.get("run") or r.get("date") or "", r["batch"]))


def set_aside(art: int, local_root: Path, pack: Path, game=None, batch: str | None = None, named: tuple[int, ...] = ()) -> Path:
    """`other-service/<art>/`: everything another service needs for a record that Codex moderation refused, and its row in the common list. The original at 1x and 4x, the
    pack frame, the item's own pictures, the refused prompt word for word with its references, and Codex's answers. `batch` chooses which refused prompt (default: the last). Files put there by hand stay."""
    refused = refusals(local_root, art)
    chosen = [r for r in refused if batch in (None, r["batch"])]
    if not chosen:
        raise InputError(f"art {art}: no moderation refusal in {local_root / 'outbox'}" + (f"/{batch}" if batch else ""))
    last = chosen[-1]
    source = local_root / "inbox" / last["batch"]
    item = next((i for i in json.loads((source / "batch.json").read_text(encoding="utf-8"))["items"] if i["id"] == f"art-{art}"), None)
    if item is None:
        raise InputError(f"{source}/batch.json has no item art-{art}")
    prompt = (source / item["prompt_file"]).read_text(encoding="utf-8")
    if prompt_library.sha256_text(prompt) != last["prompt_sha256"]:
        raise InputError(f"{source / item['prompt_file']} is not the prompt that was refused (its hash differs)")
    frame = schematic_run.frame_path(local_root, art)
    name = frame.parent.name.split("-", 1)[1]
    root = local_root / OTHER_SERVICE
    folder = root / str(art)
    folder.mkdir(parents=True, exist_ok=True)
    with Image.open(frame) as picture:
        rgb = picture.convert("RGB")
    rgb.save(folder / "original-1x.png")
    rgb.resize((rgb.width * 4, rgb.height * 4), Image.NEAREST).save(folder / "original-4x.png")
    found = schematic_run.pack_frame(pack, name)
    if found is not None:
        found.save(folder / "pack.png")
    notes = [] if found is not None else ["no HD pack frame"]
    if game is None:
        notes.append("no item pictures: the installed game was not read")
    else:
        import schematic_items
        try:
            rows = game.listing(art, named)
            schematic_items.save_pictures(game, rows, folder)
            notes += schematic_items.describe(rows)
        except schematic_items.ItemError as error:
            notes.append(f"no item pictures: {error}")
    (folder / "refs").mkdir(exist_ok=True)
    for ref in item["references"]:
        shutil.copyfile(source / ref["file"], folder / "refs" / Path(ref["file"]).name)
    (folder / "prompt.txt").write_text(prompt, encoding="utf-8")
    answers = [f"{r['batch']} ({r.get('date')}): {r.get('refusal_text') or r.get('detail')}\n{r.get('codex_text') or ''}".strip() for r in refused]
    (folder / "codex-answer.txt").write_text("\n\n".join(answers) + "\n", encoding="utf-8")
    (folder / "contents.txt").write_text("\n".join([
        f"Schematic record {art} {name}: refused by Codex moderation, set aside for another service.",
        "original-1x.png, original-4x.png: the record picture. pack.png: the frame of today's HD pack. item-*.png: the game's pictures of the item and its ingredients.",
        "prompt.txt: the refused prompt, word for word; refs/: the references it was sent with. codex-answer.txt: every refusal.",
        f"Save the result here as result.png (4:3, flat ground), then: schematic.py build --record {art}=result.png", *notes]) + "\n", encoding="utf-8")
    newest = refused[-1]                 # the list tells the last refusal, whichever prompt `batch` chose
    answer = " ".join((newest.get("refusal_text") or newest.get("detail") or "").split())
    write_list(root / LIST_FILE, (str(art), name, str(len(refused)), ",".join(dict.fromkeys(r["batch"] for r in refused)), str(newest.get("date")), answer))
    return folder


def write_list(path: Path, row: tuple[str, ...]) -> None:
    """One row per art, sorted by number. An art's earlier row is replaced, but columns added to it by hand and lines that are no row (notes, at the end) stay."""
    rows, notes, added = {}, [], []
    if path.is_file():
        for line in path.read_text(encoding="utf-8").splitlines()[1:]:
            cells = line.split("\t")
            if cells[0].isdigit():
                rows[int(cells[0])] = line
            else:
                notes.append(line)
    if int(row[0]) in rows:
        added = rows[int(row[0])].split("\t")[len(LIST_HEAD):]
    rows[int(row[0])] = "\t".join([*(cell.replace("\t", " ") for cell in row), *added])
    part = path.with_name(path.name + ".part")
    part.write_text("\n".join(["\t".join(LIST_HEAD), *(rows[k] for k in sorted(rows)), *notes]) + "\n", encoding="utf-8")
    part.replace(path)


# --- local edits of an accepted drawing -----------------------------------------------------------------------------------------------------

def load_edit(path: Path) -> dict:
    """`{"change": TEXT, "allowed": [{"name", "box": [x0, y0, x1, y1], "claim": {"measure": "width|height|area", "ratio": R, "tolerance": T}}]}`: what a local edit may change
    (boxes in units of the 295 x 225 picture) and, where it says how much, the claim that is measured afterwards."""
    try:
        edit = json.loads(path.read_text(encoding="utf-8"))
        if not edit["change"].strip() or not edit["allowed"]:
            raise ValueError("it needs a change and at least one allowed part")
        for part in edit["allowed"]:
            x0, y0, x1, y1 = (int(v) for v in part["box"])
            if not part["name"].strip() or not (0 <= x0 < x1 <= core.UW and 0 <= y0 < y1 <= core.UH):
                raise ValueError(f"the box of {part['name']!r} is not inside {core.UW} x {core.UH}")
            claim = part.get("claim")
            if claim and (claim["measure"] not in ("width", "height", "area") or not float(claim["ratio"]) > 0 or not float(claim.get("tolerance", 0.1)) >= 0):
                raise ValueError(f"the claim of {part['name']!r} needs measure width, height or area, a ratio above 0 and a tolerance")
        return edit
    except (ValueError, KeyError, TypeError, AttributeError) as error:
        raise InputError(f"{path}: not an edit description ({error})") from error


def base_ground(rgb: Image.Image) -> str:
    """The key ground a base drawing stands on, read from its border: an accepted drawing may be older than the ground its record asks for now."""
    pixels = np.asarray(rgb.convert("RGB"))
    red, green, blue = np.median(np.concatenate([pixels[0], pixels[-1], pixels[:, 0], pixels[:, -1]]), axis=0)
    if green > 180 and max(red, blue) < 100:
        return "green"
    if min(red, blue) > 180 and green < 100:
        return "magenta"
    raise InputError(f"the border of the base picture ({red:.0f}, {green:.0f}, {blue:.0f}) is neither the green nor the magenta ground")


def compose_edit(data: dict, art: int, edit: dict, ground: str, folder: Path = FOLDER) -> str:
    if str(art) not in data["records"]:
        raise InputError(f"art {art} has no lines in {folder / 'records.json'}")
    percent = lambda v, whole: f"{100 * v / whole:.0f}"
    parts = "\n".join(f"- {p['name']}: from {percent(p['box'][0], core.UW)} to {percent(p['box'][2], core.UW)} percent of the picture width, "
                      f"from {percent(p['box'][1], core.UH)} to {percent(p['box'][3], core.UH)} percent of its height" for p in edit["allowed"])
    text = (folder / "edit.txt").read_text(encoding="utf-8").format(change=edit["change"].strip(), parts=parts, schematic=data["roles"]["schematic"], **data["grounds"][ground])
    if not text.isascii():
        raise InputError(f"art {art}: the edit prompt is not plain ASCII")
    return text


def build_edit_inbox(batch: str, art: int, base: Path, edit: dict, local_root: Path, folder: Path = FOLDER) -> Path:
    """The batch of one local edit: the BASE drawing (4:3, on its flat ground) and the schematic."""
    data = load(folder)
    with Image.open(base) as picture:
        rgb = picture.convert("RGB")
    if abs(rgb.width / rgb.height / (4 / 3) - 1) > core.ASPECT_TOLERANCE:
        raise InputError(f"the base picture is {rgb.width}x{rgb.height}, not 4:3")
    text = compose_edit(data, art, edit, base_ground(rgb), folder)
    with Image.open(schematic_run.frame_path(local_root, art)) as frame:
        original = on_canvas(frame)
    return write_batch(local_root, batch, lambda root: [write_item(root, batch, f"art-{art}", f"local edit of schematic record {art}", text, [("BASE", "base.png", rgb), ("SCHEMATIC", "original.png", original)])])


EDIT_LEVELS = 24                         # levels of luminance between two drawings that are a change, after both are brought to 295 x 225 x 2 (a generator redraws every pixel a little)
EDIT_MAX_OUTSIDE = 0.02                  # the most of the object that may change outside the allowed parts
EDIT_MAX_SPOT = 40                       # square units: the largest single changed place outside them (a small part lost or added is far under the share)
EDIT_SHIFT = 6                           # half units: the search for a common shift of the whole picture


def measure_edit(base: np.ndarray, result: np.ndarray, edit: dict) -> dict:
    """What a local edit changed. `base` and `result` are cut-outs of `core.cut` (float RGBA masters). A common shift is found and undone first; then the changed share of the
    object outside the allowed boxes, the changed share inside each box, and each claimed size: the object's extent inside the box after against before."""
    def small(rgba):
        alpha = rgba[..., 3:] / 255
        return core.box(rgba[..., :3] * alpha + 255 * (1 - alpha), 2 * core.UW, 2 * core.UH) @ core.LUMW, core.box(rgba[..., 3], 2 * core.UW, 2 * core.UH) > 127

    (before, was), (after, now) = small(base), small(result)
    soft = ndi.gaussian_filter(before, 1)
    inner = np.s_[EDIT_SHIFT:-EDIT_SHIFT, EDIT_SHIFT:-EDIT_SHIFT]
    allowed = np.zeros(before.shape, bool)
    for part in edit["allowed"]:
        x0, y0, x1, y1 = (2 * int(v) for v in part["box"])
        allowed[y0:y1, x0:x1] = True
    judged = ~allowed[inner]
    if not judged.any():
        judged = np.ones_like(judged)
    moved = lambda z, dx, dy: np.roll(z, (dy, dx), (0, 1))
    blurred = ndi.gaussian_filter(after, 1)
    shifts = [(dx, dy) for dx in range(-EDIT_SHIFT, EDIT_SHIFT + 1) for dy in range(-EDIT_SHIFT, EDIT_SHIFT + 1)]
    dx, dy = min(shifts, key=lambda s: (float(np.abs(moved(blurred, *s)[inner] - soft[inner])[judged].mean()), abs(s[0]) + abs(s[1])))
    changed = np.abs(moved(blurred, dx, dy) - soft) > EDIT_LEVELS
    now = moved(now, dx, dy)
    body = was | now
    outside = body & ~allowed
    share = float((changed & outside).sum() / max(outside.sum(), 1))
    failures = []
    if share > EDIT_MAX_OUTSIDE:
        failures.append(f"{share:.1%} of the object outside the allowed parts changed (limit {EDIT_MAX_OUTSIDE:.0%})")
    labels, _ = ndi.label(ndi.binary_opening(changed & outside, np.ones((3, 3))), np.ones((3, 3)))
    spots = np.bincount(labels.ravel())
    spots[0] = 0
    spot = float(spots.max()) / 4
    if spot > EDIT_MAX_SPOT:
        y, x = (int(v) // 2 for v in ndi.center_of_mass(labels == spots.argmax()))
        failures.append(f"one place outside the allowed parts changed by {spot:.0f} square units, about x {x} y {y} (limit {EDIT_MAX_SPOT})")
    if max(abs(dx), abs(dy)) == EDIT_SHIFT:
        failures.append("the whole picture moved to the end of the searched range: it was redrawn, not edited")
    parts = []
    for part in edit["allowed"]:
        x0, y0, x1, y1 = (2 * int(v) for v in part["box"])
        at = np.s_[y0:y1, x0:x1]
        size = lambda mask, measure: {"area": mask.sum() / 4, "width": np.ptp(np.flatnonzero(mask.any(0))) / 2 + 0.5 if mask.any() else 0, "height": np.ptp(np.flatnonzero(mask.any(1))) / 2 + 0.5 if mask.any() else 0}[measure]
        row = {"name": part["name"], "changed": round(float((changed & body)[at].sum() / max(body[at].sum(), 1)), 3)}
        if row["changed"] == 0:
            failures.append(f"{part['name']}: nothing changed")
        if part.get("claim"):
            claim = part["claim"]
            old, new = float(size(was[at], claim["measure"])), float(size(now[at], claim["measure"]))
            ratio = new / old if old else float("inf")
            row |= {"measure": claim["measure"], "before": round(old, 1), "after": round(new, 1), "ratio": round(ratio, 3) if old else None, "claimed": claim["ratio"]}
            if abs(ratio - claim["ratio"]) > claim.get("tolerance", 0.1):
                failures.append(f"{part['name']}: {claim['measure']} {old:.1f} to {new:.1f} units, {ratio:.2f} times; claimed {claim['ratio']}")
        parts.append(row)
    return {"shift": [-dx / 2, -dy / 2], "outside_changed": round(share, 4), "outside_spot": round(spot, 1), "parts": parts, "failures": failures}


def check_edit(base: Path, result: Path, edit: dict, key: str = "border") -> dict:
    cuts = []
    for path in (base, result):
        try:
            cuts.append(core.cut(pngio.read(path), key)[0])
        except pngio.PngError as error:
            raise InputError(f"{path}: {error}") from error
    return measure_edit(*cuts, edit)
