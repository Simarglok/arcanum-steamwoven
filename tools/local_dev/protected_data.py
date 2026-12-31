"""ARC-DEV-6941: the one list of working data that no clean-up command removes or moves (protected_data.json).

Protected are an entry of the list, everything below it, and the folder that holds it from going whole. A list that is missing,
broken or empty raises, and the command that asked refuses its whole run; a folder that cannot be read counts as holding protected
data. Rule and owner's word: docs/workflow/local-data.md#protected-working-data-arc-dev-6941.
"""
from __future__ import annotations

from dataclasses import dataclass
import json
import os
from pathlib import Path
import stat
import unicodedata

LIST_PATH = Path(__file__).with_name("protected_data.json")


class ProtectedDataError(Exception):
    pass


def _fold(text: str) -> str:
    return unicodedata.normalize("NFC", text).casefold()  # the disk ignores case and the form of an accent


@dataclass(frozen=True)
class ProtectedData:
    names: dict[str, str]  # folded name -> why
    paths: dict[str, str]  # folded path below local/ -> why

    def _why(self, rel: str) -> str:
        """Why this path itself, or a folder above it, is protected; '' when it is not."""
        parts = _fold(rel).split("/")
        for count in range(1, len(parts) + 1):
            why = self.names.get(parts[count - 1]) or self.paths.get("/".join(parts[:count]))
            if why:
                return why
        return ""

    def missing(self, local: Path) -> list[str]:
        """A line for each listed path that is not there: moved, or written with a slip, it is protected no more."""
        return [f"WARNING: protected_data.json names local/{rel}, which is not there: moved data is protected no more, tell the owner"
                for rel in self.paths if not os.path.lexists(local / rel)]

    def reasons(self, local: Path, rel: str) -> list[str]:
        """Why local/<rel> may not go: it is protected, or the outermost protected entries in it. Empty: nothing protected.

        Links are not followed: removing or moving one leaves its target alone."""
        if why := self._why(rel):
            return [f"is protected ({why})"]
        top = local / rel
        try:
            if not stat.S_ISDIR(top.lstat().st_mode):
                return []
        except FileNotFoundError:
            return []
        except OSError as error:
            return [f"cannot be read, so it may hold protected data ({error.strerror})"]
        found: list[str] = []

        def unreadable(error: OSError) -> None:
            found.append(f"holds {Path(error.filename).relative_to(top).as_posix()}, which cannot be read and may be protected ({error.strerror})")

        for base, folders, files in os.walk(top, onerror=unreadable):
            inside = Path(base).relative_to(top)
            for name in sorted(folders + files):
                item = (inside / name).as_posix()
                if why := self._why(f"{rel}/{item}"):
                    found.append(f"holds {item}{'/' if name in folders else ''}, which is protected ({why})")
                    if name in folders:
                        folders.remove(name)
        return sorted(found)


def _object(pairs: list[tuple[str, object]]) -> dict[str, object]:
    if len({key for key, _ in pairs}) != len(pairs):
        raise ValueError("a key stands twice")
    return dict(pairs)


def _entries(rows: object, key: str) -> dict[str, str]:
    if not isinstance(rows, list) or not rows:
        raise ValueError(f"no {key}s in it")
    found: dict[str, str] = {}
    for row in rows:
        if not isinstance(row, dict) or set(row) != {key, "why"} or not all(isinstance(value, str) and value.strip() == value != "" for value in row.values()):
            raise ValueError(f"an entry needs exactly a {key} and a why: {row}")
        value = row[key]
        parts = value.split("/")
        if (any(part in ("", ".", "..") or part.strip() != part for part in parts) or not value.isprintable() or "\\" in value or "*" in value
                or (key == "name" and len(parts) != 1) or _fold(parts[0]) in ("local", "~")):  # such an entry would protect nothing
            raise ValueError(f"not a plain {key} below local/: {value!r}")
        if _fold(value) in found:
            raise ValueError(f"{value!r} stands twice")
        found[_fold(value)] = row["why"]
    return found


def load(path: Path | None = None) -> ProtectedData:
    path = LIST_PATH if path is None else path
    try:
        data = json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=_object)
        if not isinstance(data, dict) or set(data) != {"comment", "names", "paths"}:
            raise ValueError("it needs exactly comment, names and paths")
        return ProtectedData(_entries(data["names"], "name"), _entries(data["paths"], "path"))
    except (OSError, ValueError, RecursionError) as error:
        raise ProtectedDataError(f"the list of protected data {path.name} cannot be used, so nothing is removed or moved: {error}") from error
