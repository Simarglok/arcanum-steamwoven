"""The folder of an image batch, shared by the tools that prepare one (`schematic_batch.py`, `item_batch.py`; ARC-UI-4480, ARC-UI-6177): prompts, references and `batch.json`
for `codex_batch.py`, the moderation refusals its records hold, and the list of what was set aside for another service. Everything lies below the ignored `local/steamwoven-ui`."""
from __future__ import annotations

import json
import re
import shutil
from pathlib import Path

from tools.local_dev import folder_names
from tools.steamwoven_ui.codex import prompt_library

# Codex may tell it in Russian, with the category alone in English (ARC-UI-4241) or with no English word at all (ARC-UI-6339): "the safety system / filter", "moderation".
MODERATION = re.compile(r"moderation|safety|polic(y|ies)|\b(illicit|violence)\b|(\u0441\u0438\u0441\u0442\u0435\u043c|\u0444\u0438\u043b\u044c\u0442\u0440)\w*\s+\u0431\u0435\u0437\u043e\u043f\u0430\u0441\u043d\u043e\u0441\u0442\u0438|\u043c\u043e\u0434\u0435\u0440\u0430\u0446\u0438", re.I)


class BatchError(Exception):
    pass


def check_batch_name(name: str, error=BatchError) -> str:
    if not name or not name.replace("-", "").replace("_", "").replace(".", "").isalnum() or name.startswith("."):
        raise error(f"batch name {name!r}: letters, digits, '-', '_' and '.' only")
    return name


def write_item(root: Path, batch: str, item: str, title: str, text: str, pictures: list[tuple], size: tuple[int, int], error=BatchError) -> dict:
    """The prompt and the references ((slot, file name, picture) each) of one item, and its row of `batch.json`."""
    refs = root / "refs" / item
    refs.mkdir(parents=True)
    rows = []
    for slot, file, picture in pictures:
        if (refs / file).exists():
            raise error(f"{item}: two references are named {file}")
        picture.save(refs / file)
        rows.append({"slot": slot, "file": f"refs/{item}/{file}", "sha256": prompt_library.sha256_file(refs / file)})
    (root / "prompts").mkdir(exist_ok=True)
    (root / "prompts" / f"{item}.txt").write_text(text, encoding="utf-8")
    return {"id": item, "title": title, "prompt_file": f"prompts/{item}.txt", "prompt_sha256": prompt_library.sha256_text(text), "size": list(size),
            "references": rows, "outbox_file": f"outbox/{batch}/{item}.png"}


def write_batch(local_root: Path, batch: str, make, hold: str | None = None, error=BatchError) -> Path:
    """`make(root)` returns the items; the folder appears whole or not at all, and an existing batch is never touched. With `hold` (the reason) `codex_batch.py run` refuses
    the batch until the line is taken out of `batch.json`."""
    check_batch_name(batch, error)
    root = local_root / "inbox" / batch
    for taken in (root, local_root / "outbox" / batch):
        if taken.exists():
            raise error(f"{taken} exists: choose another batch name")
    if why := folder_names.refusal(root):
        raise error(why)
    part = root.with_name(f".{batch}.part")
    if part.exists():
        raise error(f"{part} is left of a stopped run: look at it and remove it")
    part.mkdir(parents=True)
    try:
        items = make(part)
        (part / "batch.json").write_text(json.dumps({"batch": batch, **({"hold": hold} if hold else {}), "items": items}, indent=1) + "\n", encoding="utf-8")
        part.rename(root)
    except BaseException:
        shutil.rmtree(part)                              # made by this call only
        raise
    return root


def refusals(local_root: Path, item: str) -> list[dict]:
    """The records of the runner in which moderation refused the item of this name, oldest first."""
    found = []
    for path in sorted((local_root / "outbox").glob(f"*/{item}.provenance*.json")):
        record = json.loads(path.read_text(encoding="utf-8"))
        if record.get("outcome") == "refused" and MODERATION.search(record.get("refusal_text") or record.get("detail") or ""):
            found.append(record)
    return sorted(found, key=lambda r: (r.get("run") or r.get("date") or "", r["batch"]))


def refused_item(local_root: Path, record: dict, item: str, error=BatchError) -> tuple[Path, dict, str]:
    """(the batch folder, the item's row, the prompt word for word) of a refusal; the prompt must be the one that was sent."""
    source = local_root / "inbox" / record["batch"]
    row = next((i for i in json.loads((source / "batch.json").read_text(encoding="utf-8"))["items"] if i["id"] == item), None)
    if row is None:
        raise error(f"{source}/batch.json has no item {item}")
    prompt = (source / row["prompt_file"]).read_text(encoding="utf-8")
    if prompt_library.sha256_text(prompt) != record["prompt_sha256"]:
        raise error(f"{source / row['prompt_file']} is not the prompt that was refused (its hash differs)")
    return source, row, prompt


def write_refusal(folder: Path, source: Path, row: dict, prompt: str, refused: list[dict]) -> str:
    """The refused prompt with its references and every answer of Codex into `folder`; returns the last answer in one line."""
    (folder / "refs").mkdir(exist_ok=True)
    for ref in row["references"]:
        shutil.copyfile(source / ref["file"], folder / "refs" / Path(ref["file"]).name)
    (folder / "prompt.txt").write_text(prompt, encoding="utf-8")
    answers = [f"{r['batch']} ({r.get('date')}): {r.get('refusal_text') or r.get('detail')}\n{r.get('codex_text') or ''}".strip() for r in refused]
    (folder / "codex-answer.txt").write_text("\n\n".join(answers) + "\n", encoding="utf-8")
    return " ".join((refused[-1].get("refusal_text") or refused[-1].get("detail") or "").split())


def write_list(path: Path, head: tuple[str, ...], row: tuple[str, ...], key: str = r"\d+") -> None:
    """One row per key (the first cell), sorted, numbers by value. A key's earlier row is replaced, but columns added to it by hand stay, and so do lines whose first
    cell is no key (the pattern `key`): notes, at the end."""
    rows, notes, added = {}, [], []
    if path.is_file():
        for line in path.read_text(encoding="utf-8").splitlines()[1:]:
            cells = line.split("\t")
            if re.fullmatch(key, cells[0]):
                rows[cells[0]] = line
            else:
                notes.append(line)
    if row[0] in rows:
        added = rows[row[0]].split("\t")[len(head):]
    rows[row[0]] = "\t".join([*(cell.replace("\t", " ") for cell in row), *added])
    order = sorted(rows, key=lambda k: (0, int(k), "") if k.isdigit() else (1, 0, k))
    part = path.with_name(path.name + ".part")
    part.write_text("\n".join(["\t".join(head), *(rows[k] for k in order), *notes]) + "\n", encoding="utf-8")
    part.replace(path)
