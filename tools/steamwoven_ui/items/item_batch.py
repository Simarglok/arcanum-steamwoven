"""ARC-UI-6177: HD pictures of the inventory items, from a list to the owner's sheet (docs/ui/item-picture-recipe.md).

    python3 -B tools/steamwoven_ui/items/item_batch.py inbox --list LIST.tsv --batch NAME [--only SET:N,... | --group G] [--accepted DIR] [--hold REASON] [--local-root DIR]
    python3 -B tools/steamwoven_ui/items/item_batch.py build --batch NAME [--only SHEET,...] [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/items/item_batch.py variants --list LIST.tsv --masters DIR [--only SET:N,... | --group G] [--local-root DIR]
    python3 -B tools/steamwoven_ui/items/item_batch.py sizes [--part N/M]
    python3 -B tools/steamwoven_ui/items/item_batch.py sheet --list LIST.tsv --masters DIR --only SET:N[:PALETTE],... --out SHEET.png [--decide TEXT]
    python3 -B tools/steamwoven_ui/items/item_batch.py refused --batch NAME [--only SHEET,...]
    python3 -B tools/steamwoven_ui/items/item_batch.py twin --list LIST.tsv --only SET:N,... --accepted DIR --out DIR
    python3 -B tools/steamwoven_ui/items/item_batch.py edge --list LIST.tsv --only SET:N,... --masters DIR [--out DIR]
    python3 -B tools/steamwoven_ui/items/item_batch.py study [--part N/M]
    python3 -B tools/steamwoven_ui/items/item_batch.py self-test

`LIST.tsv` is the census table of the item pictures (#6176) or any table with its columns `number`, `set`, `file`, `kind`. `inbox` writes `inbox/<batch>/` for `codex_batch.py run`: only
rows of `make` = `draw`; small items share a picture. `build` cuts the results into masters (4 px a unit, exactly the original's frame) with numbers and failed checks in `metrics.json`;
`variants` makes the rows `recolour` and `size`, the further palettes too, from masters; `sizes` measures which sizes of the game's garments a rule can make; `refused` sets what moderation
refused aside at once; `twin` makes such a picture from the accepted other view of the same item where both originals are one drawing (`item_twin.py`);
`edge` measures the steps the HD pack's import would leave in a master's edge and with `--out` brings the edge inside by a smooth shift (`item_edge.py`). Everything is written below the ignored `local/` only. Exit 0 = all passed, 1 = something failed a check (it is still written), 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import sys
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.local_dev import folder_names  # noqa: E402
from tools.steamwoven_ui.codex import batch_folder, prompt_library  # noqa: E402
from tools.steamwoven_ui.schematics import schematic  # noqa: E402

PROMPTS = prompt_library.PROMPTS / "item"
ASIDE = Path("work") / "ARC-UI-6175" / "other-service"
ASIDE_HEAD = ("picture", "name", "refused", "batches", "last_refusal", "answer")
DETAILS_ALONE, DETAILS_SHARED = 4, 1     # reference pictures of the same item besides the ORIGINAL
GAME = Path("/Applications/Arcanum")


def words(folder: Path = PROMPTS) -> dict:
    return json.loads((folder / "words.json").read_text(encoding="utf-8"))


def kind_words(data: dict, kind: str) -> dict:
    found = data["kinds"].get(kind)
    if found is None:
        raise ValueError(f"kind {kind!r} has no words: add it to 'kinds' in {PROMPTS / 'words.json'}")
    return found


def item_words(data: dict, row) -> dict:
    return data["items"].get(f"{row.set}:{row.file}".lower(), {})


def ring_sample(side: int = 768) -> "Image.Image":
    """A piece of mail drawn by rule, whole round rings that pass through their neighbours: words alone gave the painter's knitted loops (#6219)."""
    import numpy as np
    from PIL import Image
    radius, wire, across, down = 28.0, 6.0, 63, 31.5
    yy, xx = np.mgrid[0:side, 0:side].astype(float)
    rng = np.random.default_rng(3)
    out, top = np.full((side, side, 3), 14.0), np.full((side, side), -np.inf)
    for row in range(-2, int(side / down) + 3):
        for column in range(-2, side // across + 3):
            x, y = xx - column * across - row % 2 * across / 2 - rng.normal(0, 1), yy - row * down - rng.normal(0, 1)
            away = np.hypot(x, y)
            u = (away - radius) / wire
            thick = np.sqrt(np.clip(1 - u * u, 0, 1))
            height = thick * wire + (0.42 if row % 2 else -0.42) * x                         # neighbouring rows lean to opposite sides
            light = np.clip(-(0.55 * x + 0.65 * y) * u / np.maximum(away, 1) + 0.55 * thick, 0, 1)
            seen = (np.abs(u) < 1) & (height > top)
            out[seen], top[seen] = (30 + 150 * light + 75 * light ** 8)[seen][:, None], height[seen]
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8))


def is_mail(data: dict, row) -> bool:
    """Whether the item shows mail: the list `mail` of words.json, by the table's number. The census kind says too much (nets and a jacket of straps) and too little (gloves)."""
    return row.number in data["mail"]


def subject(data: dict, row) -> str:
    own = item_words(data, row).get("subject")
    if own:
        return own
    if not row.name:
        raise ValueError(f"{row.ident} {row.file}: no name in the list and no subject in words.json; an item is named before it is drawn")
    view = "as it is worn" if row.set == "paper" else "as it lies in the inventory"
    return f"{row.name} ({row.kind.replace('-', ' ')}), {view}"


def text_rule(data: dict, rows: list) -> str:
    """The rule about writing: none at all, or, for items whose original shows some, their own line ('blank' = its place stays empty, item_lettering.py sets the words)."""
    own = [(n, item_words(data, row).get("text")) for n, row in enumerate(rows, 1)]
    if not any(line for _, line in own):
        return data["no_text"]
    lines = [(n, data["blank"] if line == "blank" else line or data["no_text"]) for n, line in own]
    return lines[0][1] if len(rows) == 1 else "\n".join(f"CELL {n}: {line}" for n, line in lines)


def compose(data: dict, rows: list, key: str, canvas: tuple[int, int], grid: tuple[int, int], roles: list[tuple[int, str, str]], folder: Path = PROMPTS) -> str:
    """The prompt of a sheet. `roles`: (cell from 1, role, file name) of the detail references in their order."""
    cell = lambda n: f"CELL {n}" if len(rows) > 1 else "the item"
    what = "Paint one item." if len(rows) == 1 else (
        f"Paint {len(rows)} separate items on one picture, in {grid[0]} columns and {grid[1]} rows; the cells are counted from the upper left, row by row.")
    lines = []
    for n, row in enumerate(rows, 1):
        details = item_words(data, row).get("details")
        lines.append(f"{'ITEM' if len(rows) == 1 else f'CELL {n}'}: {subject(data, row)}." + (f" Keep: {details}" if details else "")
                     + f" Surface: {data['surfaces']['mail' if is_mail(data, row) else item_words(data, row).get('surface') or kind_words(data, row.kind)['surface']]}")
    references = [data["roles"]["original"], data["roles"]["soft"]] + [(f"For {cell(n)}: " if len(rows) > 1 else "") + data["roles"][role] + f" (file {file})" for n, role, file in roles]
    names = {(1448, 1086): "4:3", (1254, 1254): "1:1", (1536, 1024): "3:2", (1086, 1448): "3:4", (1024, 1536): "2:3"}
    text = (folder / "picture.txt").read_text(encoding="utf-8").format(
        what=what, references="\n".join(references), items="\n\n".join(lines), aspect=names[canvas],
        grid_rule="" if len(rows) == 1 else " Each item stays in the middle of its own cell; wide empty ground lies between the items and no item, strap or cord reaches into another cell. Draw no lines between the cells.",
        text_rule=text_rule(data, rows), **data["grounds"][key])
    if not text.isascii():
        raise ValueError(f"{', '.join(r.ident for r in rows)}: the prompt is not plain ASCII")
    return text


def plan(rows: list, originals: dict, data: dict) -> list[dict]:
    """The sheets: a large item, and every item moderation may refuse, has a picture of its own; small ones of one ground share one, up to the fullest grid all of them allow."""
    from tools.steamwoven_ui.items import item_core as core
    sheets, small = [], {}
    for row in rows:
        original = originals[row.ident]
        size = (original.shape[1], original.shape[0])
        key = item_words(data, row).get("ground") or core.choose_ground(original)[0]
        entry = {"row": row, "size": size, "key": key, "clash": core.key_clash(original)[key]}
        grid = None if kind_words(data, row.kind).get("alone") or item_words(data, row).get("alone") else core.grid_for(size)
        if grid is None:
            sheets.append({"key": key, "entries": [entry]})
        else:
            small.setdefault(key, []).append(entry | {"grid": grid[0] * grid[1]})
    for key, entries in small.items():
        while entries:
            taken = entries[:1]
            for entry in entries[1:]:
                if len(taken) < min([entry["grid"], *(e["grid"] for e in taken)]):
                    taken.append(entry)
            entries = [e for e in entries if e not in taken]
            sheets.append({"key": key, "entries": taken})
    for sheet in sheets:
        count = len(sheet["entries"])
        sizes = [e["size"] for e in sheet["entries"]]
        sheet["grid"] = (1, 1) if count == 1 else next(g for g in core.GRIDS if g[0] * g[1] >= count)
        sheet["canvas"] = core.GRID_CANVAS if count > 1 else max(core.CANVASES, key=lambda c: (round(core.best_scale(sizes[0], c), 1), c == core.GRID_CANVAS))
        sheet["places"] = core.place(sizes, sheet["grid"], sheet["canvas"])
    return sheets


def own_details(data: dict, row, found: list) -> list:
    """The references without a workshop window picture that shows another item (`workshop_pictures_of_other_items`: item picture numbers)."""
    return [pair for pair in found if pair[0] != "schematic-item" or row.number not in data.get("workshop_pictures_of_other_items", [])]


def build_inbox(batch: str, rows: list, pictures, local_root: Path, accepted: Path | None = None, hold: str | None = None, folder: Path = PROMPTS, say=print) -> Path:
    from tools.steamwoven_ui.items import item_core as core
    from tools.steamwoven_ui.schematics import schematic_batch
    data = words(folder)
    if not rows:
        raise ValueError("no row to draw")
    originals = {row.ident: core.rgba(pictures.picture(row.file, row.palettes[0])) for row in rows}
    sheets = plan(rows, originals, data)

    def make(root: Path) -> list[dict]:
        items, layout = [], []
        (root / "originals").mkdir()
        for sheet in sheets:
            entries = sheet["entries"]
            members = [e["row"] for e in entries]
            name = members[0].stem if len(members) == 1 else f"sheet-{members[0].stem}-x{len(members)}"
            shape = core.compose_sheet([originals[r.ident] for r in members], sheet["places"], sheet["key"], sheet["canvas"])
            soft = core.compose_sheet([originals[r.ident] for r in members], sheet["places"], sheet["key"], sheet["canvas"], soft=True)
            references, roles = [("ORIGINAL", "original.png", shape), ("SOFT", "soft.png", soft)], []
            for n, row in enumerate(members, 1):
                for role, picture in own_details(data, row, pictures.details(row, accepted))[:DETAILS_ALONE if len(members) == 1 else DETAILS_SHARED]:
                    file = f"cell{n}-{role}.png" if len(members) > 1 else f"{role}.png"
                    references.append((f"{role.upper()} {n}" if len(members) > 1 else role.upper(), file, schematic_batch.fitted(picture)))
                    roles.append((n, role, file))
                if is_mail(data, row):
                    file = f"cell{n}-rings.png" if len(members) > 1 else "rings.png"
                    references.append((f"RINGS {n}" if len(members) > 1 else "RINGS", file, ring_sample()))
                    roles.append((n, "rings", file))
            title = "; ".join(f"{r.ident} {r.name or r.file}" for r in members)
            items.append(batch_folder.write_item(root, batch, name, title, compose(data, members, sheet["key"], sheet["canvas"], sheet["grid"], roles, folder), references, sheet["canvas"]))
            for entry, at in zip(entries, sheet["places"]):
                row = entry["row"]
                core.image(originals[row.ident]).save(root / "originals" / f"{row.stem}.png")
                if entry["clash"] > core.KEY_CLASH:
                    say(f"WARNING {row.ident} {row.file}: {entry['clash']:.0%} of it leans to the {sheet['key']} ground, and more to the other: look at its edges")
            layout.append({"id": name, "canvas": list(sheet["canvas"]), "key": sheet["key"], "grid": list(sheet["grid"]), "pictures": [
                {"set": r.set, "number": r.number, "file": r.file, "palette": r.palettes[0], "kind": r.kind, "mail": is_mail(data, r), "name": r.name, "size": list(e["size"]), **at,
                 "original": f"originals/{r.stem}.png", "sha256": prompt_library.sha256_file(root / "originals" / f"{r.stem}.png")} for r, e, at in zip(members, entries, sheet["places"])]})
            say(f"{name}: {len(members)} item(s), {sheet['canvas'][0]}x{sheet['canvas'][1]}, {sheet['key']}, {min(p['scale'] for p in sheet['places'])} px a unit, {len(references)} references")
        (root / "layout.json").write_text(json.dumps({"batch": batch, "sheets": layout}, indent=1) + "\n", encoding="utf-8")
        return items

    return batch_folder.write_batch(local_root, batch, make, hold)


def build_folder(local_root: Path, batch: str) -> Path:
    """Where `build` puts the pictures of a batch without `--out`: the task's folder; what an old batch has in work/item-pictures/ goes on there."""
    old = local_root / "work" / "item-pictures" / batch_folder.check_batch_name(batch)
    task = folder_names.task_code(batch)
    return old if old.exists() or task is None else local_root / "work" / task / "item-pictures" / batch


def read_layout(local_root: Path, batch: str, only: str | None = None) -> tuple[Path, list[dict]]:
    root = local_root / "inbox" / batch_folder.check_batch_name(batch)
    if not (root / "layout.json").is_file():
        raise ValueError(f"no {root / 'layout.json'}: not a batch of this tool")
    sheets = json.loads((root / "layout.json").read_text(encoding="utf-8"))["sheets"]
    if only:
        wanted = only.split(",")
        lost = set(wanted) - {s["id"] for s in sheets}
        if lost:
            raise ValueError(f"{batch} has no {', '.join(sorted(lost))}")
        sheets = [s for s in sheets if s["id"] in wanted]
    return root, sheets


def stem_of(picture: dict) -> str:
    return f"{picture['set']}-{picture['number']}"


def read_metrics(folder: Path) -> dict:
    path = folder / "metrics.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.is_file() else {}


def write_metrics(out: Path, new: dict) -> None:
    """`metrics.json` of a folder of masters: the entries of this run replace their earlier ones, the others stay."""
    path = out / "metrics.json"
    known = read_metrics(out)
    part = path.with_name("metrics.json.part")
    part.write_text(json.dumps(dict(sorted((known | new).items())), indent=1) + "\n", encoding="utf-8")
    part.replace(path)


def build(batch: str, local_root: Path, out: Path, only: str | None = None, say=print, inside: bool = False) -> int:
    """Every result of the batch into masters. A sheet without a result is named, never skipped quietly."""
    from PIL import Image
    from tools.steamwoven_ui.items import item_core as core
    root, sheets = read_layout(local_root, batch, only)
    out.mkdir(parents=True, exist_ok=True)
    metrics, failed = {}, 0
    known = read_metrics(out)

    def lost(at: dict, sheet: dict, why: str, seen: bool) -> None:
        """A picture without a new master. An older one may lie in the folder: its numbers must not say that this result passed."""
        stem = stem_of(at)
        if seen or known.get(stem, {}).get("batch", batch) == batch:
            metrics[stem] = {"file": at["file"], "palette": at["palette"], "made": "drawn", "batch": batch, "sheet": sheet["id"], "failures": [why]}

    for sheet in sheets:
        result = local_root / "outbox" / batch / f"{sheet['id']}.png"
        if not result.is_file():
            refused = [r for r in batch_folder.refusals(local_root, sheet["id"]) if r["batch"] == batch]
            why = "REFUSED by moderation: set it aside with 'refused', no second attempt" if refused else "no result in the outbox"
            say(f"{sheet['id']}: {why}")
            for at in sheet["pictures"]:
                lost(at, sheet, why, False)
            failed += 1
            continue
        canvas = tuple(sheet["canvas"])
        try:
            with Image.open(result) as picture:
                alone = core.cut_apart(picture, sheet["pictures"], canvas)
        except (core.ItemPictureError, OSError) as error:
            say(f"{sheet['id']}: FAILED: {error}")
            for at in sheet["pictures"]:
                lost(at, sheet, f"not cut: {error}", True)
            failed += 1
            continue
        for at, picture in zip(sheet["pictures"], alone):
            stem = stem_of(at)
            source = root / at["original"]
            if prompt_library.sha256_file(source) != at["sha256"]:
                raise ValueError(f"{source} is not the picture the batch was made from")
            with Image.open(source) as small:
                original = core.rgba(small)
            try:
                master, report = core.make_master(picture, at, original, canvas, sheet["key"], inside)
            except core.ItemPictureError as error:
                say(f"{stem} {at['file']}: FAILED: {error}")
                lost(at, sheet, f"no master: {error}", True)
                failed += 1
                continue
            core.image(master).save(out / f"{stem}.png")
            metrics[stem] = {"file": at["file"], "palette": at["palette"], "made": "drawn", "batch": batch, "sheet": sheet["id"], "source_sha256": prompt_library.sha256_file(result), **report}
            failed += bool(report["failures"])
            say(f"{stem} {at['file']}: " + ("ok" if not report["failures"] else "FAILED: " + "; ".join(report["failures"]))
                + f" (overlap {report['overlap']}, outline {report['outline_p95']}, colour {report['colour']}, detail {report['detail_ratio']}{', cast taken off ' + format(report['cast'], '.0%') if report['cast'] else ''})")
    write_metrics(out, metrics)
    return failed


def make_variants(rows: list, chosen: list, pictures, masters: Path, say=print) -> int:
    """Rows `size` and `recolour`, and the further palettes of every row that has a master: `<set>-<number>[-p<palette>].png` in the folder of the masters. What is made from a
    master that failed fails too: a rule repairs nothing."""
    from PIL import Image
    from tools.steamwoven_ui.items import item_core as core
    known = {row.ident: row for row in rows}
    metrics, failed, made = read_metrics(masters), 0, 0
    new = {}

    def steps(row) -> int:
        """How many rules lie between the row and a drawing: a master may itself be made from another, which is made first."""
        seen = set()
        while row is not None and row.make in ("size", "recolour") and row.ident not in seen:
            seen.add(row.ident)
            row = known.get(row.master)
        return len(seen)

    def make(stem, row, palette, parent, how, rule):
        """`rule(base master, the parent's original, the own original)` gives (picture, report)."""
        nonlocal failed, made
        entry = {"file": row.file, "palette": palette, "made": how}
        path = masters / f"{parent.stem}.png" if parent is not None else None
        if path is None or not path.is_file():
            entry["failures"] = [f"no master of {row.master if parent is None else parent.ident}"]
        else:
            with Image.open(path) as image:
                base = core.rgba(image)
            try:
                picture, report = rule(base, core.rgba(pictures.picture(parent.file, parent.palettes[0])), core.rgba(pictures.picture(row.file, palette)))
                core.image(picture).save(masters / f"{stem}.png")
                made += 1
                entry |= report
            except core.ItemPictureError as error:
                entry["failures"] = [f"draw it on its own: {error}"]
            of_parent = metrics.get(parent.stem, {}).get("failures", ["no numbers"])
            entry["failures"] = entry["failures"] + [f"its master {parent.stem}: {text}" for text in of_parent]
        metrics[stem] = new[stem] = entry
        failed += bool(entry["failures"])
        numbers = {k: v for k, v in entry.items() if k not in ("failures", "file", "palette", "made")}
        say(f"{stem} {row.file} ({how}): " + ("ok" if not entry["failures"] else "FAILED: " + "; ".join(entry["failures"])) + f" {numbers}")

    def by_palette(base, small, own, others=()):
        picture = core.recolour(base, small, own, others)
        return picture, core.check_recolour(picture, own, base, small)

    def by_size(base, small, own):
        how = core.find_size(small, own)
        picture = core.make_size(base, own, how)
        return picture, core.check_size(picture, own, how)

    for row in sorted(chosen, key=steps):
        if row.make in ("same", "none"):
            continue
        if row.make in ("size", "recolour"):
            make(row.stem, row, row.palettes[0], known.get(row.master), f"{row.make} of {row.master.replace(':', '-')}", by_size if row.make == "size" else by_palette)
        others = tuple(core.rgba(pictures.picture(row.file, p)) for p in row.palettes[1:])
        for palette in row.palettes[1:]:
            if pictures.picture(row.file, palette).tobytes() == pictures.picture(row.file, row.palettes[0]).tobytes():
                say(f"{row.stem} palette {palette}: the same picture, nothing to make")
            else:
                make(f"{row.stem}-p{palette}", row, palette, row, f"palette of {row.stem}", lambda *a, others=others: by_palette(*a, others))
    if new:
        write_metrics(masters, new)
    same = sum(row.make == "same" for row in chosen)
    say(f"item variants: {made} made, {failed} failed" + (f"; {same} rows are the same picture as their master, nothing to make" if same else ""))
    return failed


def make_twins(chosen: list, pictures, accepted: Path, out: Path, say=print) -> int:
    """`<set>-<number>.png` from the accepted master of the item's other view, one row after the other. Where the two originals are two drawings no picture is
    written, and one of an earlier run is taken away; a picture this command did not make is never touched."""
    from PIL import Image
    from tools.steamwoven_ui.items import item_core as core, item_twin
    if out.resolve() == accepted.resolve():
        raise ValueError(f"--out is the folder of the accepted masters, {accepted}: give another")
    earlier = read_metrics(out)
    foreign = [row.stem for row in chosen if (out / f"{row.stem}.png").exists() and not earlier.get(row.stem, {}).get("made", "").startswith("twin of ")]
    if foreign:
        raise ValueError(f"{out} holds {', '.join(foreign)}, not made by this command: give another --out")
    new, failed = {}, 0
    for row in chosen:
        other = "paper" if row.set == "inventory" else "inventory"
        file, path = pictures.game.tables[other].get(row.number), accepted / f"{other}-{row.number}.png"
        entry = {"file": row.file, "palette": row.palettes[0], "made": f"twin of {other}-{row.number}"}
        (out / f"{row.stem}.png").unlink(missing_ok=True)
        if not file or not path.is_file():
            entry["failures"] = [f"no accepted {path}"]
        else:
            with Image.open(path) as image:
                master = core.rgba(image)
            twin, wanted = core.rgba(pictures.picture(file, 0)), core.rgba(pictures.picture(row.file, row.palettes[0]))
            if master.shape[:2] != (twin.shape[0] * core.K, twin.shape[1] * core.K):
                entry["failures"] = [f"{path}: {master.shape[1]}x{master.shape[0]}, not {core.K} times {twin.shape[1]}x{twin.shape[0]}"]
            else:
                matrix = item_twin.fit(twin, wanted)
                measured = item_twin.measure(twin, wanted, matrix)
                entry |= {"turn": measured["numbers"], "failures": [f"another drawing, not a twin: {text}" for text in measured["gates"]]}
            if not entry["failures"]:
                picture, result = item_twin.make(master, core.K, matrix, wanted)
                out.mkdir(parents=True, exist_ok=True)
                core.image(picture).save(out / f"{row.stem}.png")
                entry |= {**result["numbers"], "failures": result["gates"]}
        new[row.stem] = entry
        failed += bool(entry["failures"])
        numbers = {k: v for k, v in entry.items() if k not in ("failures", "file", "palette", "made")}
        say(f"{row.stem} {row.file} ({entry['made']}): " + ("ok" if not entry["failures"] else "FAILED: " + "; ".join(entry["failures"])) + f" {numbers}")
    out.mkdir(parents=True, exist_ok=True)
    write_metrics(out, new)
    say(f"item twin: {len(chosen) - failed} made, {failed} failed")
    return failed


def fit_edges(chosen: list, pictures, masters: Path, out: Path | None, reach: float | None = None, say=print) -> int:
    """What the HD pack's import would clear from each master (every palette of the row that has one), and with `out` the master with its edge brought inside, checked like any other."""
    from PIL import Image
    from tools.steamwoven_ui.items import item_core as core, item_edge
    if out is not None and out.resolve() == masters.resolve():
        raise ValueError(f"--out is the folder of the accepted masters, {masters}: give another")
    failed = 0
    for row in chosen:
        for palette in row.palettes:
            stem = row.stem + (f"-p{palette}" if palette != row.palettes[0] else "")
            path = masters / f"{stem}.png"
            if not path.is_file():
                if palette == row.palettes[0]:
                    raise ValueError(f"no master {path}")
                continue
            original = core.rgba(pictures.picture(row.file, palette))
            with Image.open(path) as image:
                master = core.rgba(image).astype("uint8")
            if master.shape[:2] != (original.shape[0] * core.K, original.shape[1] * core.K):
                raise ValueError(f"{path}: {master.shape[1]}x{master.shape[0]}, not {core.K} times {original.shape[1]}x{original.shape[0]}")
            was = item_edge.steps(master, item_edge.imported(master, original))
            bad = [f"a step of {was['step']} pixels"] if was["step"] >= core.K else []
            say(f"{stem} {row.file}: {was}" + (" FAILED: " + bad[0] if bad else ""))
            if out is not None:
                made, moved = item_edge.fit(master, original, (reach,) if reach else item_edge.REACH)
                now = item_edge.steps(made, item_edge.imported(made, original))
                bad = core.check(made.astype(float), original)["gates"] + ([f"a step of {now['step']} pixels"] if now["step"] >= core.K else [])
                bad += [f"the surface is squeezed to {moved['fold']}"] if moved["fold"] < item_edge.SQUEEZED else []
                out.mkdir(parents=True, exist_ok=True)
                core.image(made).save(out / f"{stem}.png")
                say(f"  fitted: {now} {moved} " + ("ok" if not bad else "FAILED: " + "; ".join(bad)))
            failed += bool(bad)
    return failed


def size_survey(pictures, part: int = 0, parts: int = 1, say=print) -> int:
    """Which smaller size of a garment (`_L`, `_M`, `_S`) a rule makes from which larger one: tab-separated, measured on the originals themselves."""
    from tools.steamwoven_ui.items import item_core as core
    from tools.steamwoven_ui.schematics import schematic_items
    pairs = {}
    for place in ("inventory", "paper"):
        names = {name.lower(): name for name in pictures.game.tables[place].values()}
        for stem in sorted({name[:-6] for name in names if re.search(r"_[sml]\.art$", name)}):
            held = [names[f"{stem}_{s}.art"] for s in "lms" if f"{stem}_{s}.art" in names]
            for n, base in enumerate(held):
                pairs |= {(base, other): place for other in held[n + 1:] if (base, other) not in pairs}      # one file may serve both sets
    pairs = [(place, *pair) for pair, place in pairs.items()]
    good = 0
    for place, base, other in pairs[part::parts]:
        try:
            a, b = core.rgba(pictures.picture(base, 0)), core.rgba(pictures.picture(other, 0))
            how = core.find_size(a, b)
            report = core.check_size(core.make_size(core.enlarged(a, core.K), b, how), b, how)
        except (core.ItemPictureError, schematic_items.ItemError) as error:
            report = {"failures": [str(error)]}
        good += not report["failures"]
        say("\t".join([place, base, other, "rule" if not report["failures"] else "draw", *(str(report.get(k, "-")) for k in ("mirror", "scale", "match", "cover", "colour", "outline_p95"))]))
    say(f"item sizes: a rule makes {good} of {len(pairs[part::parts])}")
    return 0


def with_palettes(rows: list, only: str) -> list[tuple]:
    """(row, palette) of `SET:N` or `SET:N:PALETTE`, in the order given."""
    from tools.steamwoven_ui.items import item_source
    out = []
    for name in (part.strip() for part in only.split(",") if part.strip()):
        match = re.fullmatch(r"([a-z]+:\d+)(?::([0-3]))?", name)
        if not match:
            raise ValueError(f"{name!r}: give SET:N or SET:N:PALETTE")
        row = item_source.choose(rows, match[1])[0]
        palette = int(match[2]) if match[2] else row.palettes[0]
        if palette not in row.palettes:
            raise ValueError(f"{row.ident} does not use palette {palette}")
        out.append((row, palette))
    return out


def owner_sheet(rows: list, pictures, masters: Path, local_root: Path, out: Path, decide: str, notes: dict | None = None) -> None:
    from PIL import Image
    from tools.steamwoven_ui.items import item_core as core, item_sheet
    metrics = read_metrics(masters)
    items = []
    for row, palette in rows:
        stem = row.stem if palette == row.palettes[0] else f"{row.stem}-p{palette}"
        path = masters / f"{stem}.png"
        if not path.is_file():
            raise ValueError(f"no {path}")
        with Image.open(path) as image:
            master = core.rgba(image)
        label = f"{row.name or row.file} ({'worn' if row.set == 'paper' else 'inventory'} {row.number}{'' if palette == row.palettes[0] else f', palette {palette}'})"
        items.append({"name": label, "original": core.rgba(pictures.picture(row.file, palette)), "master": master, "note": (notes or {}).get(stem, ""), "failures": metrics.get(stem, {}).get("failures", ["no numbers"])})
    out.parent.mkdir(parents=True, exist_ok=True)
    item_sheet.owner_sheet(items, local_root, decide).save(out)


def set_aside(batch: str, local_root: Path, only: str | None = None, say=print) -> int:
    """Every picture of a refused sheet into its own folder for another service, and its row in the common list. No second attempt, no other wording (owner decision 2026-12-26)."""
    import shutil
    root, sheets = read_layout(local_root, batch, only)
    done = 0
    for sheet in sheets:
        refused = batch_folder.refusals(local_root, sheet["id"])
        here = [r for r in refused if r["batch"] == batch]
        if not here:
            if only:
                raise ValueError(f"{sheet['id']}: no moderation refusal in the outbox of {batch}")
            continue
        source, row, prompt = batch_folder.refused_item(local_root, here[-1], sheet["id"], ValueError)
        for at in sheet["pictures"]:
            folder = local_root / ASIDE / stem_of(at)
            folder.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(root / at["original"], folder / "original-1x.png")
            answer = batch_folder.write_refusal(folder, source, row, prompt, here)
            x, y, w, h = at["box"]
            (folder / "contents.txt").write_text("\n".join([
                f"Item picture {stem_of(at)} {at['file']} {at['name']}: refused by Codex moderation (sheet {sheet['id']} of {batch}), set aside for another service.",
                "original-1x.png: the game's picture. prompt.txt: the refused prompt, word for word; refs/: the references it was sent with. codex-answer.txt: every refusal.",
                f"In refs/original.png ({sheet['canvas'][0]}x{sheet['canvas'][1]}) the item stands at x {x}, y {y}, {w}x{h}, on the {sheet['key']} ground.",
                f"Save a result of the same aspect and place as {local_root / 'outbox' / batch / (sheet['id'] + '.png')}, then: item_batch.py build --batch {batch} --only {sheet['id']}"]) + "\n", encoding="utf-8")
            batch_folder.write_list(local_root / ASIDE / "list.tsv", ASIDE_HEAD, (stem_of(at), at["name"] or at["file"], str(len(here)), ",".join(dict.fromkeys(r["batch"] for r in here)), str(here[-1].get("date")), answer), r"(inventory|paper)-\d+")
            say(f"item refused: wrote {folder}")
            done += 1
    say(f"item refused: {done} picture(s) set aside")
    return 0


def part_of(text: str) -> tuple[int, int]:
    match = re.fullmatch(r"(\d+)/(\d+)", text)
    if not match or not 1 <= int(match[1]) <= int(match[2]):
        raise ValueError(f"--part {text!r}: give N/M")
    return int(match[1]) - 1, int(match[2])


def parser() -> argparse.ArgumentParser:
    top = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = top.add_subparsers(dest="command", required=True)
    add = {name: sub.add_parser(name) for name in ("inbox", "build", "variants", "sizes", "sheet", "refused", "twin", "edge", "study", "self-test")}
    for name in ("inbox", "variants", "sheet", "twin", "edge"):
        add[name].add_argument("--list", required=True, help="the table of the pictures")
        add[name].add_argument("--only", required=name in ("sheet", "twin", "edge"), help="SET:N,SET:N (inventory or paper, the table's number)")
    for name in ("inbox", "variants"):
        add[name].add_argument("--group", help="the rows of one group")
    for name in ("inbox", "build", "refused"):
        add[name].add_argument("--batch", required=True, help="the batch's name, with the task number")
    for name in ("build", "refused"):
        add[name].add_argument("--only", help="SHEET,SHEET: ids of batch.json")
    add["inbox"].add_argument("--accepted", help="a folder of accepted masters: the item's other view is shown to the painter")
    add["inbox"].add_argument("--hold", help="the reason why the batch may not run yet")
    add["build"].add_argument("--inside", action="store_true", help="a point or knob that runs over the frame by a rim's width is drawn whole inside it")
    add["build"].add_argument("--out", help="default: <local root>/work/<TASK of the batch>/item-pictures/<batch>")
    for name in ("variants", "sheet"):
        add[name].add_argument("--masters", required=True)
    add["sheet"].add_argument("--out", required=True)
    add["twin"].add_argument("--accepted", required=True, help="a folder of accepted masters that holds the item's other view")
    add["twin"].add_argument("--out", required=True, help="the folder of the new masters")
    add["edge"].add_argument("--masters", required=True, help="the folder of the accepted masters; it is only read")
    add["edge"].add_argument("--out", help="the folder of the fitted masters; without it the edges are only measured")
    add["edge"].add_argument("--reach", type=float, help="the least width of the pull in master pixels, wider for a long even edge (default: 7, more where the surface would be squeezed)")
    add["sheet"].add_argument("--decide", default="DECIDE: is each NEW picture the same item as the ORIGINAL, crisp and painted, with no part added or lost?")
    add["sheet"].add_argument("--notes", help="a JSON file {\"inventory-4001\": \"one line under the item: how the new picture differs\"}")
    for name in ("sizes", "study"):
        add[name].add_argument("--part", default="1/1", help="N/M: every M-th case from the N-th")
    for name in ("inbox", "build", "variants", "sizes", "sheet", "refused", "twin", "edge"):
        add[name].add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
    for name in ("inbox", "variants", "sizes", "sheet", "twin", "edge"):
        add[name].add_argument("--game-root", default=str(GAME), help=f"the player's installed game (default: {GAME})")
    return top


def run(args: argparse.Namespace) -> int:
    from tools.steamwoven_ui.items import item_source
    from tools.steamwoven_ui.schematics import schematic_items
    if args.command == "study":
        from tools.steamwoven_ui.items import item_study
        rows = item_study.study(*part_of(args.part), say=lambda row: print(json.dumps(row), flush=True))
        print(f"item study: {len(rows)} cases")
        return 0
    local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
    pictures = item_source.Pictures(schematic_items.Game(Path(args.game_root).expanduser()), local_root, frozenset(words()["drawings_of_other_items"])) if hasattr(args, "game_root") else None
    if args.command == "sizes":
        return size_survey(pictures, *part_of(args.part), say=lambda line: print(line, flush=True))
    root = schematic.checked_out_dir(local_root)
    if args.command == "build":
        return int(build(args.batch, root, schematic.checked_out_dir(Path(args.out) if args.out else build_folder(root, args.batch)), args.only, inside=args.inside) > 0)
    if args.command == "refused":
        return set_aside(args.batch, root, args.only)
    rows = item_source.read_list(Path(args.list).expanduser())
    masters = schematic.checked_out_dir(Path(args.masters)) if hasattr(args, "masters") else None
    if args.command == "sheet":
        owner_sheet(with_palettes(rows, args.only), pictures, masters, root, schematic.checked_out_dir(Path(args.out)), args.decide,
                    json.loads(Path(args.notes).read_text(encoding="utf-8")) if args.notes else None)
        print(f"item sheet: wrote {args.out}")
        return 0
    chosen = item_source.choose(rows, args.only, getattr(args, "group", None))
    if args.command == "twin":
        return int(make_twins(chosen, pictures, Path(args.accepted).expanduser(), schematic.checked_out_dir(Path(args.out))) > 0)
    if args.command == "edge":
        return int(fit_edges(chosen, pictures, masters, schematic.checked_out_dir(Path(args.out)) if args.out else None, args.reach) > 0)
    if args.command == "inbox":
        drawn = [row for row in chosen if row.make == "draw"]
        if args.only and len(drawn) != len(chosen):
            raise ValueError("not to be drawn: " + ", ".join(f"{r.ident} ({r.make})" for r in chosen if r.make != "draw"))
        made = build_inbox(args.batch, drawn, pictures, root, Path(args.accepted).expanduser() if args.accepted else None, args.hold)
        print(f"item inbox: wrote {made}, {len(drawn)} pictures to draw" + (", ON HOLD" if args.hold else ""))
        return 0
    return int(make_variants(rows, chosen, pictures, masters) > 0)


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    args = parser().parse_args(argv)
    if not os.environ.get(schematic.IN_VENV):
        python = schematic.venv_python()
        os.execve(str(python), [str(python), "-B", str(Path(__file__).resolve()), *argv], dict(os.environ, **{schematic.IN_VENV: "1"}))
    if args.command == "self-test":
        suite = unittest.defaultTestLoader.discover(str(HERE), pattern="test_item_*.py", top_level_dir=str(HERE))
        result = unittest.TextTestRunner(verbosity=1).run(suite)
        return 0 if result.wasSuccessful() and result.testsRun else 1
    from tools.steamwoven_ui.items import item_core, item_source
    from tools.steamwoven_ui.schematics import schematic_items
    try:
        return run(args)
    except (ValueError, OSError, KeyError, batch_folder.BatchError, item_core.ItemPictureError, item_source.SourceError, schematic_items.ItemError) as error:
        print(f"item: {type(error).__name__}: {error}" if isinstance(error, KeyError) else f"item: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
