"""ARC-UI-2486: the context of a schematic record (its in-game description, ingredients and recipe chain), read from the player's installed game at run time
only, for the review sheets. Nothing read here is stored in the repository; without the game the sheets say "context unavailable"."""
from __future__ import annotations

import re
import sys
from pathlib import Path

PLACEHOLDER = re.compile(r"Component \d+")   # the game's own placeholder names of unnamed items
UNAVAILABLE = "context unavailable (no readable game data)"
DESCRIPTION_CHARS = 330          # the description is cut to this with "..."; the ingredients are never cut
BLOCK_STRIDE = 10                # the key distance between two blocks of the schematic table (seen on the installed table, see parse)
CHAIN_DEPTH = 3
SAME_RECORD = {513: 592}         # the boost-all-stats picture is drawn for the table record that names art 592 (one kit part holds both)


def _id(text: str) -> int | None:
    head = text.split()[:1]
    return int(head[0]) if head and head[0].isdigit() else None


def parse(rules: dict[int, str], texts: dict[int, str], names: dict[int, str]) -> dict[int, dict]:
    """Records by art number from the 7-line blocks of the schematic table: name id, description id, art, two ingredient lists, product, quantity."""
    out: dict[int, dict] = {}
    for n in sorted(rules):
        # blocks start at a multiple of 10 (the installed table's keys are 2000-2006, 2010-2016, ...: seven lines of ten); this is read from the table, not
        # from a format document, so a block that does not start there or lacks a line is skipped, never guessed
        if n % BLOCK_STRIDE or not all(n + i in rules for i in range(7)):
            continue
        ids = [_id(rules[n + i]) for i in (0, 1, 2)]
        if None in ids or ids[2] not in range(1, 100000) or ids[0] not in texts:
            continue
        pick = lambda i: [b for b in (_id(p) for p in rules[n + i].split()) if b is not None]
        out.setdefault(ids[2], {
            "name": texts[ids[0]], "description": texts.get(ids[1], ""),
            "parts": [[names.get(b, f"item {b}") for b in pick(3)], [names.get(b, f"item {b}") for b in pick(4)]],
            "product": [names.get(b, f"item {b}") for b in pick(5)][:1], "product_ids": pick(5)[:1],
            "part_ids": [pick(3), pick(4)], "quantity": rules[n + 6].strip()})
    return out


def chain(records: dict[int, dict], art: int, seen: frozenset = frozenset(), depth: int = CHAIN_DEPTH) -> list[str]:
    """Each ingredient with, when another record makes it, what that record is made of (bounded depth, no cycles)."""
    made = {tuple(r["product_ids"]): k for k, r in records.items() if r["product_ids"]}
    parts = []
    for group, ids in zip(records[art]["parts"], records[art]["part_ids"]):
        named = [g for g in group if not PLACEHOLDER.fullmatch(g)]
        label = " or ".join(named) if named else "components not named"
        maker = next((made[(b,)] for b in ids if (b,) in made), None)
        if maker is not None and maker not in seen and depth > 1:
            inner = chain(records, maker, seen | {art}, depth - 1)
            label += f" [made from {'; '.join(dict.fromkeys(inner))}]"
        parts.append(label)
    return parts


def text_of(records: dict[int, dict], art: int) -> str:
    r = records.get(art)
    if r is None:
        return UNAVAILABLE
    desc = " ".join(r["description"].split())
    if len(desc) > DESCRIPTION_CHARS:
        desc = desc[:DESCRIPTION_CHARS].rsplit(" ", 1)[0] + "..."
    return f"{desc} INGREDIENTS: {'; '.join(chain(records, art))}. MAKES: {r['quantity']} x {', '.join(r['product']) or '?'}."


def load(game_dir: Path | None) -> dict[int, dict]:
    """Every record's context from the installed game, or {} when it cannot be read (never an error: the sheets still build)."""
    if game_dir is None:
        return {}
    hd_font = str(Path(__file__).resolve().parents[1] / "hd_font")
    sys.path.insert(0, hd_font)
    try:
        import artfont
        content = artfont.Content(artfont.discover_sources(Path(game_dir)))
        read = lambda p: artfont.parse_mes(content.find(p)[0])
        records = parse(read("rules/schematic.mes"), read("mes/schematic_text.mes"), read("mes/description.mes"))
        return records | {art: records[other] for art, other in SAME_RECORD.items() if other in records}
    except Exception as error:      # noqa: BLE001 - any unreadable install falls back to "context unavailable", but says why
        print(f"schematic context: {type(error).__name__} while reading the game data; the sheets say \"context unavailable\"", file=sys.stderr)
        return {}
    finally:
        if hd_font in sys.path:
            sys.path.remove(hd_font)
