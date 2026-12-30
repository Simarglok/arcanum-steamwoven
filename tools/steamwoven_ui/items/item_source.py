"""ARC-UI-6177: what the item tools read: the list of pictures (the census table of #6176) and, from the player's installed game at run time only, the pictures themselves and
everything else that shows the same item. Run through `item_batch.py`."""
from __future__ import annotations

import json
import re
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np
from PIL import Image

from tools.steamwoven_ui.schematics import schematic_items

UI_TOOLS = Path(__file__).resolve().parents[1]
SETS = ("inventory", "paper")
NEEDED = ("number", "set", "file", "kind")
MAKES = ("draw", "size", "recolour", "same", "none")
KIT = UI_TOOLS / "kit.json"


class SourceError(Exception):
    pass


@dataclass(frozen=True)
class Row:
    """One picture of the list; `make` says how it is made, `master` from which other (`set:number`)."""
    set: str
    number: int
    file: str
    kind: str
    group: str = ""
    make: str = "draw"
    master: str = ""
    palettes: tuple[int, ...] = (0,)
    name: str = ""

    @property
    def ident(self) -> str:
        return f"{self.set}:{self.number}"

    @property
    def stem(self) -> str:
        return f"{self.set}-{self.number}"


def read_list(path: Path) -> list[Row]:
    """The census table: tab-separated, the columns by name, `-` is empty. Only `number`, `set`, `file` and `kind` are needed."""
    lines = path.read_text(encoding="utf-8").splitlines()
    if not lines:
        raise SourceError(f"{path}: empty")
    head = lines[0].split("\t")
    missing = [name for name in NEEDED if name not in head]
    if missing:
        raise SourceError(f"{path}: no column {', '.join(missing)}")
    rows, seen = [], set()
    for at, line in enumerate(lines[1:], 2):
        if not line.strip():
            continue
        cells = line.split("\t")
        if len(cells) != len(head):
            raise SourceError(f"{path}:{at}: {len(cells)} cells, the header has {len(head)}")
        cell = {name: "" if value.strip() == "-" else value.strip() for name, value in zip(head, cells)}
        try:
            palettes = tuple(int(p) for p in (cell.get("palettes_used") or "0").split(","))
            number = int(cell["number"])
        except ValueError as error:
            raise SourceError(f"{path}:{at}: {error}") from error
        row = Row(cell["set"], number, cell["file"], cell["kind"], cell.get("group", ""), cell.get("make") or "draw", cell.get("master", ""), palettes,
                  re.sub(r"^\d+ ", "", (cell.get("items") or "").split(";")[0]).strip())
        if row.set not in SETS or row.make not in MAKES or not all(0 <= p <= 3 for p in palettes):
            raise SourceError(f"{path}:{at}: set {row.set!r}, make {row.make!r}, palettes {palettes}")
        if row.make in ("size", "recolour", "same") and not re.fullmatch(r"(inventory|paper):\d+", row.master):
            raise SourceError(f"{path}:{at}: make {row.make} needs a master set:number, not {row.master!r}")
        if row.ident in seen:
            raise SourceError(f"{path}:{at}: {row.ident} is named twice")
        seen.add(row.ident)
        rows.append(row)
    return rows


def choose(rows: list[Row], only: str | None = None, group: str | None = None) -> list[Row]:
    """The rows named by `set:number,...` in that order, or those of one group."""
    if only:
        known = {row.ident: row for row in rows}
        wanted = [part.strip() for part in only.split(",") if part.strip()]
        lost = [name for name in wanted if name not in known]
        if lost or len(set(wanted)) != len(wanted):
            raise SourceError(f"not in the list, or named twice: {', '.join(lost or wanted)}")
        return [known[name] for name in wanted]
    if group:
        found = [row for row in rows if row.group == group]
        if not found:
            raise SourceError(f"no row of group {group!r}")
        return found
    return rows


@dataclass
class Pictures:
    """The installed game's item pictures by set and number, and the other pictures of the same item."""
    game: schematic_items.Game
    local_root: Path
    other_items: frozenset[int] = frozenset()             # workshop drawings that show another item than the one they make: no reference
    _bases: dict[int, list[int]] | None = field(default=None)

    def picture(self, file: str, palette: int = 0) -> Image.Image:
        return self.game.picture(file, palette)

    def bases(self, number: int) -> list[int]:
        """The items (prototype number - 20) whose inventory art has this number."""
        if self._bases is None:
            self._bases = {}
            for proto, path in self.game._files.items():
                try:
                    key = schematic_items.art_key(schematic_items.prototype_arts(path.read_bytes())[1])
                except schematic_items.ItemError:
                    continue
                if key is not None:
                    self._bases.setdefault(key, []).append(proto - schematic_items.PROTOTYPE_OFFSET)
        return self._bases.get(number, [])

    def drawing(self, number: int) -> tuple[str, Image.Image] | None:
        """("drawing", the accepted HD schematic drawing) or ("record", the game's own) of a schematic that makes the item."""
        bases = set(self.bases(number))
        for art, record in sorted(self.game.records.items()):
            if art in self.other_items or not bases.intersection(record["product_ids"]):
                continue
            for part in json.loads(KIT.read_text(encoding="utf-8"))["parts"]:
                if part["id"].startswith("picture.") and str(art) in part.get("source_arts", []) and part.get("status") == "master":
                    path = self.local_root / "masters" / f"{part['id']}.png"
                    if path.is_file():
                        with Image.open(path) as image:
                            return "drawing", image.convert("RGBA")
            frames = sorted((self.local_root / "census" / "frames").glob(f"{art}-*/f0.png"))
            if len(frames) == 1:
                with Image.open(frames[0]) as image:
                    return "record", image.convert("RGBA")
        return None

    def shared(self, table: str, file: str) -> bool:
        """Whether a picture stands for several items (most ground pictures do): then it says nothing about this one. The sizes of one garment count as one."""
        own = lambda number: re.sub(r"_[sml]\.art$", ".art", (self.game.tables["inventory"].get(number) or str(number)).lower())
        return len({own(number) for number, name in self.game.tables[table].items() if name.lower() == file.lower()}) > 1

    def details(self, row: Row, accepted: Path | None = None) -> list[tuple[str, Image.Image]]:
        """(role, picture) of everything else that shows the item, the best first; a picture that only repeats another one is left out."""
        found: list[tuple[str, Image.Image]] = []
        other = "paper" if row.set == "inventory" else "inventory"
        if accepted is not None and (accepted / f"{other}-{row.number}.png").is_file():
            with Image.open(accepted / f"{other}-{row.number}.png") as image:
                found.append(("accepted", image.convert("RGBA")))
        drawn = self.drawing(row.number)
        if drawn is not None:
            found.append(drawn)
        seen = [np.asarray(self.picture(row.file, 0))]
        names = {row.file.lower()}
        for role, table in (("worn" if row.set == "inventory" else "inventory", other), ("schematic-item", "schematic"), ("ground", "ground")):
            file = self.game.tables[table].get(row.number)
            if not file or file.lower() in names or not re.fullmatch(r"[^/\\:]+\.art", file, re.I):
                continue
            if role == "ground" and self.shared(table, file):
                continue
            names.add(file.lower())
            try:
                picture = self.picture(file, row.palettes[0])
                plain = np.asarray(self.picture(file, 0))
            except (schematic_items.ItemError, ValueError):
                continue                                  # a table may name a file the game does not have
            if any(plain.shape == known.shape and (plain == known).all() for known in seen):
                continue
            if role == "ground" and picture.width * picture.height <= seen[0].shape[0] * seen[0].shape[1]:
                continue                                  # smaller than the picture itself: it shows less, and mostly another view
            seen.append(plain)
            found.append((role, picture))
        return found
