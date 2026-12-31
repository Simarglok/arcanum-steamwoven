"""ARC-DEV-6950: `./arcanum tidy --trash` empties local/trash/ of the main checkout by age (rule R10 of docs/workflow/local-data.md).

The age is that of the file's row in MANIFEST.tsv, never the file's own date: 14 days after the row's day a file may go, but only when
the image registry knows its content (SHA-256). An accepted picture (`final`) goes only when a file outside the trash has the same
content. Every other file is named and stays: one without a row, an unknown one, a protected one (also by the place it came from), an
open one, a link. A dry run unless --apply; then each file is judged a second time right before it goes, and what went is listed in
local/tidy-lists/. The manifest is never changed: its rows are the record of the moves.
"""
from __future__ import annotations

from collections import Counter
from collections.abc import Callable
import contextlib
from dataclasses import dataclass, field
from datetime import date, timedelta
import fcntl
import os
from pathlib import Path
import re
import time

from tools.hd_pack import hd_pack
from tools.local_dev import local_sweep, protected_data, task_cleanup, tidy
from tools.local_dev.task_cleanup import Going
from tools.steamwoven_ui import image_archive

TRASH_DAYS = 14
TRASH, MANIFEST = local_sweep.TRASH, local_sweep.MANIFEST
NO_ROW = f"no row in {MANIFEST} covers it"
UNKNOWN = "the image registry does not know its content"
CAME_LATER = "it came to the trash after its row was written"
DRAFT = "a draft the image registry knows (R10)"
UNJUDGED = "known to the image registry, but nobody has judged it: status unknown (R10)"
LAST_FINAL = "an accepted picture (final) without a copy outside the trash"


@dataclass(frozen=True)
class Row:
    origin: str  # where it came from, from local/ on
    to: str  # below local/trash/
    due: date


@dataclass
class Plan:
    goes: dict[str, Going] = field(default_factory=dict)  # below local/trash/
    stays: dict[str, str] = field(default_factory=dict)
    waits: dict[str, date] = field(default_factory=dict)  # not due before this day
    rows: dict[str, list[Row]] = field(default_factory=dict)  # the rows that cover a file


def read_rows(manifest: Path) -> dict[str, list[Row]]:
    """The rows by their folded place in the trash. A row that cannot be understood stops the command: it might be a file's newest."""
    try:
        text = manifest.read_text(encoding="utf-8", errors="surrogateescape")
    except FileNotFoundError:
        return {}
    if text and not (text.startswith(local_sweep.HEADER) and text.endswith("\n")):
        raise tidy.TidyError(f"local/{TRASH}/{MANIFEST} has another header or a cut last row")
    rows: dict[str, list[Row]] = {}
    for number, line in enumerate(text.split("\n")[1:-1], 2):
        cells = line.split("\t")
        try:
            origin, to, day = cells[0], cells[1].removeprefix(f"local/{TRASH}/"), cells[5]
            if len(cells) != 6 or to == cells[1] or any(part in ("", ".", "..") for part in to.split("/")) or not re.fullmatch(r"\d{4}-\d\d-\d\d", day):
                raise ValueError
            row = Row(origin, to, date.fromisoformat(day) + timedelta(TRASH_DAYS))
        except (ValueError, IndexError, OverflowError):
            raise tidy.TidyError(f"line {number} of local/{TRASH}/{MANIFEST} is no row of a move") from None
        rows.setdefault(protected_data._fold(to), []).append(row)
    return rows


def _covering(rel: str, rows: dict[str, list[Row]]) -> list[Row]:
    """All rows of the file and of the folders above it. A place can be used twice, so the newest of them counts."""
    parts = protected_data._fold(rel).split("/")
    return [row for count in range(1, len(parts) + 1) for row in rows.get("/".join(parts[:count]), ())]


class Statuses:
    """What the image registry says of a content, read again when another session has written it."""

    def __init__(self, local: Path) -> None:
        self.local, self.path = local, local / local_sweep.UI / "archive/registry.jsonl"
        self.stamp: task_cleanup.Stamp | None = None
        self.known: dict[str, set[str]] = {}

    def of(self, digest: str) -> set[str]:
        stamp = task_cleanup._stamp(self.path)
        if stamp is None or stamp != self.stamp:
            rows = local_sweep.load_registry(self.local)
            if rows is None:
                raise tidy.TidyError("the image registry cannot be read")
            self.stamp, self.known = stamp, {}
            for row in rows:
                self.known.setdefault(row["sha256"], set()).add(row["status"])
        return self.known.get(digest, set())


class Trash:
    def __init__(self, local: Path, packs: Path, now: float, open_paths: Callable[[], set[str] | None]) -> None:
        self.local, self.root, self.packs, self.now = local, local / TRASH, packs, now
        self.protected = protected_data.load()
        self.open_files = task_cleanup._OpenFiles(open_paths)
        self.statuses = Statuses(local)

    def _copies(self) -> task_cleanup.Contents:
        ui = self.local / local_sweep.UI
        return task_cleanup.Contents([*((f"local/{local_sweep.UI}/{name}", ui / name) for name in ("masters", "baked", "masters-rejected", "archive")),
                                      *(("the installed HD pack", pack) for pack in task_cleanup.installed_packs(self.packs))])

    def _protected(self, rel: str, rows: list[Row]) -> str:
        """The list names places below local/, so the place the file came from counts as well as its name."""
        places = [f"{TRASH}/{rel}"]
        for row in rows:
            if row.origin.startswith("local/"):
                places.append("/".join([row.origin.removeprefix("local/"), *rel.split("/")[row.to.count("/") + 1:]]))
        return "; ".join(dict.fromkeys(reason for place in places for reason in self.protected.reasons(self.local, place)))

    def _came_later(self, path: Path, due: date) -> bool:
        """The system notes a move of a file as a change of its entry. More than a day after the row it is another file at an old place
        (a sweep over midnight is not). A file inside a moved folder keeps its older note."""
        try:
            changed = date.fromtimestamp(path.lstat().st_ctime)
        except OSError:
            return False  # gone or unreadable: the next checks name it
        return changed > due - timedelta(TRASH_DAYS - 1)

    def plan(self) -> Plan:
        plan = Plan()
        rows = read_rows(self.root / MANIFEST)
        today = date.fromtimestamp(self.now)
        copies: task_cleanup.Contents | None = None
        files: list[str] = []

        def unreadable(error: OSError) -> None:
            plan.stays[Path(error.filename).relative_to(self.root).as_posix() + "/"] = f"cannot be read ({error.strerror})"

        for base, folders, names in os.walk(self.root, onerror=unreadable):
            links = [name for name in folders if Path(base, name).is_symlink()]
            files += [Path(base, name).relative_to(self.root).as_posix() for name in links + names]
        for rel in sorted(files):
            if rel == MANIFEST:
                continue
            path, plan.rows[rel] = self.root / rel, _covering(rel, rows)
            if not plan.rows[rel]:
                plan.stays[rel] = NO_ROW
            elif (due := max(row.due for row in plan.rows[rel])) > today:
                plan.waits[rel] = due
            elif self._came_later(path, due):
                plan.stays[rel] = CAME_LATER
            elif reason := self._protected(rel, plan.rows[rel]):
                plan.stays[rel] = reason
            elif (stamp := task_cleanup._stamp(path)) is None:
                plan.stays[rel] = "a link or no plain file"
            elif reason := self.open_files.reason(path):
                plan.stays[rel] = reason
            else:
                try:
                    digest = tidy._sha256(path)
                except OSError as error:
                    plan.stays[rel] = f"cannot be read ({error.strerror})"
                    continue
                statuses = self.statuses.of(digest)
                if not statuses:
                    plan.stays[rel] = UNKNOWN
                elif "final" not in statuses:
                    plan.goes[rel] = Going(stamp, digest, UNJUDGED if statuses == {"unknown"} else DRAFT)
                else:
                    copies = copies or self._copies()
                    if found := copies.find(digest, stamp[1]):
                        plan.goes[rel] = Going(stamp, digest, f"its content is in {found[0]} (R10)", found[1])
                    else:
                        plan.stays[rel] = LAST_FINAL
        return plan

    def _again(self, rel: str, item: Going, rows: list[Row]) -> str:
        """Why a judged file stays after all; '' when everything that let it go still holds."""
        statuses = self.statuses.of(item.sha256)
        if not statuses:
            return UNKNOWN
        if "final" in statuses and item.kept_by is None:
            return "it was accepted (final) since it was judged"
        return self._protected(rel, rows) or self.open_files.reason(self.root / rel) or task_cleanup._changed(self.root, rel, item)

    def empty(self, plan: Plan) -> tuple[int, int, list[str]]:
        """(files removed, bytes, report lines); a line `kept` or `FAILED` is a file that did not go as planned."""
        count, freed, lines = 0, 0, []
        name = f"trash-{time.strftime('%Y%m%dT%H%M%S', time.localtime(self.now))}.tsv"
        listing = os.open(self.local / task_cleanup.LISTS / name, os.O_WRONLY | os.O_CREAT | os.O_APPEND | os.O_NOFOLLOW, 0o644)
        try:
            if os.fstat(listing).st_size == 0:
                local_sweep._add_row(listing, task_cleanup.LIST_HEAD)
            for rel, item in plan.goes.items():
                if reason := self._again(rel, item, plan.rows[rel]):
                    lines.append(f"kept local/{TRASH}/{rel}, just before the removal: {reason}")
                    continue
                path = self.root / rel
                cells = [f"local/{TRASH}/{rel}", str(item.stamp[1]), item.sha256, item.why]
                try:
                    task_cleanup._unlink(path, "\t".join(map(local_sweep._cell, cells)) + "\n", listing)
                except OSError as error:
                    lines.append(f"FAILED local/{TRASH}/{rel}: {error.strerror}")
                    continue
                count, freed = count + 1, freed + item.stamp[1]
                for folder in path.parents:
                    if folder == self.root:
                        break
                    try:
                        folder.rmdir()
                    except OSError:  # not empty
                        break
        finally:
            os.close(listing)
        return count, freed, [*lines, f"the list of the removed files: local/{task_cleanup.LISTS}/{name}"]


@contextlib.contextmanager
def _alone(local: Path):
    """No other clean-up and no move into the trash runs meanwhile."""
    lists, manifest = local / task_cleanup.LISTS, local / TRASH / MANIFEST
    if lists.is_symlink():
        raise tidy.TidyError(f"local/{task_cleanup.LISTS} is a link")
    lists.mkdir(exist_ok=True)
    with (lists / ".lock").open("a") as lock, manifest.open("rb") as moves:
        for held in (lock, moves):
            try:
                fcntl.flock(held, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except OSError as error:
                raise tidy.TidyError("another clean-up is running") from error
        yield


@contextlib.contextmanager
def _told():
    """A list that cannot be made or written is a message, no crash."""
    try:
        yield
    except OSError as error:
        raise tidy.TidyError(f"stopped, nothing more is removed: {error}") from error


def _report(plan: Plan) -> list[str]:
    groups: dict[str, list[int]] = {}
    for rel, item in plan.goes.items():
        groups.setdefault(max((row.to for row in plan.rows[rel]), key=len), []).append(item.stamp[1])
    lines = [f"delete local/{TRASH}/{to}: {len(sizes)} files, {task_cleanup._mb(sum(sizes))}" for to, sizes in groups.items()]
    lines += [f"    {count} files: {why}" for why, count in Counter(item.why for item in plan.goes.values()).most_common()]
    lines += [f"stays local/{TRASH}/{rel}: {why}" for rel, why in plan.stays.items()]
    if plan.waits:
        lines.append(f"{len(plan.waits)} files are not due; the first on {min(plan.waits.values())}, the last on {max(plan.waits.values())}")
    return lines


def tidy_trash(main: Path, apply: bool, *, now: float | None = None, packs: Path = hd_pack.DEFAULT_INSTALLED.parent,
               open_paths: Callable[[], set[str] | None] = tidy.open_paths) -> tuple[int, list[str]]:
    """(exit code, lines). 1: a file that was to go did not."""
    local = main.resolve() / "local"
    trash = Trash(local, packs, time.time() if now is None else now, open_paths)
    if local.is_symlink() or trash.root.is_symlink() or (trash.root / MANIFEST).is_symlink():
        raise tidy.TidyError(f"local/, local/{TRASH} or its manifest is a link")
    if not trash.root.is_dir():
        return 0, [f"TIDY trash: no local/{TRASH}/, nothing to remove"]
    if not apply:
        plan = trash.plan()
        count, freed, more = len(plan.goes), sum(item.stamp[1] for item in plan.goes.values()), []
    elif not (trash.root / MANIFEST).is_file():
        raise tidy.TidyError(f"local/{TRASH}/{MANIFEST} is missing, so no file has an age")
    else:
        with _alone(local), _told():
            # The rows of the moved images must say so before the files are gone: `image_archive.py verify` would call them lost.
            if problem := local_sweep._note_images(local, image_archive.BeforeMoves()):
                raise tidy.TidyError(problem)
            plan = trash.plan()
            count, freed, more = trash.empty(plan) if plan.goes else (0, 0, [])
    lines = _report(plan) + more
    lines.append(f"TIDY trash {'removed' if apply else 'would remove'} {count} files, {task_cleanup._mb(freed)}; {len(plan.stays)} files named that stay, "
                 f"{len(plan.waits)} not due" + ("" if apply else " (dry run; --apply removes)"))
    return (1 if count < len(plan.goes) else 0), lines
