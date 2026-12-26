"""ARC-UI-4480: the Codex batch of schematic records (TRD "Schematic record constructor (ARC-UI-3152)"): the prompt with its reference roles, the inbox folder the runner
reads. Run through `schematic.py` (`inbox`); everything is written below the ignored `local/steamwoven-ui` only."""
from __future__ import annotations

import json
import shutil
from pathlib import Path

from PIL import Image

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
