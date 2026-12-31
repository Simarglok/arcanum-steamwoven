#!/usr/bin/env python3
"""Per-task image archive of the main checkout (ARC-DEV-3277).

Every image a task produces (raw Codex outputs, collages, fitted masters, composites, screenshots) is kept under
`local/steamwoven-ui/archive/<TASK>/` of the MAIN checkout (never a worktree: removing a worktree must lose nothing),
the accepted version also under `<TASK>/final/`, and each file has one row in `archive/registry.jsonl`
(task, file, kind, status, sources, hash, size, date). Nothing here is committed: the images are derived from the
player's own data (SWI-PRV-1). Standard library only.
A pipeline file that stays where the batch pipeline wrote it (outbox, codex-work, masters) gets a row with
`location: pipeline` (`pipeline`) instead of a copy. This tool is the registry's only writer.
`remove` and `retask` repair rows under the wrong task (ARC-DEV-3440), archive rows only; both take a row with the
`final/` copy of its content (`superseded/` files are history and stay), and check every named file before they change the first one.
`remove` deletes only what another task holds in an archive file of its own (a pipeline row or a file reached through a link does not count), a `final` row only if held as `final`.
A `retask` that was stopped or failed part way is completed by running the same command again (ARC-DEV-3653).
`replaced` notes on an accepted (`final`) picture that a later task's accepted picture took its place in the shared kit; the row stays
`final` (ARC-UI-6090). `close` closes a row whose registered bytes are gone for good, with the reason (ARC-UI-5952).
`split` (ARC-DEV-6952) puts the rows of quarantined and closed files, the history, into `registry-history.jsonl` beside the rows of the other
files, `registry-files.jsonl`; a write that changes no history leaves that file alone. `registry.jsonl` then holds only a text that says so: a
tool older than the split cannot read it and stops before it changes anything. A registry that is not split works as before.
Parallel sessions share the registry: its writers (`add`, `mark`, `replaced`, `scan`, `pipeline`, `remove`, `retask`, `forget`, `close`, `quarantine`, `split`) take turns
(`registry.lock`), and a write applies only what its session added, changed or removed to the rows on disk, where
another session's newer status stays (ARC-DEV-3439).

    image_archive.py dir ARC-UI-3040                 # create and print the task folder (use it as --out of any tool)
    image_archive.py add ARC-UI-3040 A.png B.png --kind composite [--status unknown] [--note TEXT]
    image_archive.py mark ARC-UI-3040 composite/A.png final    # status change; `final` also copies into final/
    image_archive.py mark ARC-UI-3040 composite/A.png intermediate    # leaving `final` moves the copy to superseded/
    image_archive.py scan [TASK] [--kind K]          # register files copied into archive/<TASK>/ by hand
    image_archive.py pipeline ARC-UI-3040 PATH... [--status S] [--note TEXT]    # register pipeline files in place
    image_archive.py mark ARC-UI-3040 masters/a.png intermediate --pipeline --note TEXT    # a pipeline row; no file is touched
    image_archive.py remove ARC-UI-3040 composite/A.png ... [--dry-run]    # delete rows and files another task also holds
    image_archive.py retask ARC-UI-3040 composite/A.png ... --to ARC-UI-3041 [--dry-run]    # move rows and files to a task
    image_archive.py forget ARC-UI-3040 composite/A.png ... [--pipeline] [--dry-run]    # drop a stale row (file moved or rewritten by hand); no file is touched
    image_archive.py replaced ARC-UI-3040 master/plate.a.png ... --by ARC-UI-3041 [--part plate.a] [--dry-run]    # an accepted master a later task replaced
    image_archive.py close ARC-UI-3040 composite/A.png --reason TEXT [--dry-run]    # a row whose bytes no file holds any more; no file is touched
    image_archive.py show ARC-UI-3040 composite/A.png    # open a saved image as an Orca tab of the main checkout's workspace
    image_archive.py index [TASK]                    # counts per task, kind and status
    image_archive.py quarantine                      # note the rows whose files `./arcanum local-sweep` moved to local/trash/, clear those that are back
    image_archive.py split [--apply]                 # history rows into a file of their own; without --apply it only counts
    image_archive.py verify                          # every row's file exists and still has its hash; a noted move is counted, not missing
"""
from __future__ import annotations

import argparse
import contextlib
import copy
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from datetime import date, datetime
from pathlib import Path
from typing import NamedTuple

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402

KINDS = ("raw-codex", "collage", "master", "composite", "screenshot", "reference", "unknown")
SHEET_KINDS = ("collage", "composite", "screenshot", "reference")  # pictures that show parts and are none
STATUSES = ("final", "rejected", "intermediate", "unknown")
NEW_KINDS = tuple(k for k in KINDS if k != "unknown")  # the CLI takes no new row of an unknown kind
PIPELINE_STATUSES = tuple(s for s in STATUSES if s != "unknown")  # a pipeline row is never unknown, neither new nor marked
IMAGE_EXTS = (".png", ".jpg", ".jpeg", ".webp", ".gif")
TASK_RE = re.compile(r"(ARC-[A-Z]+-\d+(?:-[A-Za-z0-9]+)?|_unsorted/(?!\.+$)[A-Za-z0-9._-]+)")
FINAL_DIR = "final"
SUPERSEDED_DIR = "superseded"
REGISTRY_NAME = "registry.jsonl"
FILES_NAME = "registry-files.jsonl"  # of a split registry: the rows of files that exist (every row that is no history)
HISTORY_NAME = "registry-history.jsonl"  # of a split registry: the rows of quarantined and closed files
PENDING_NAME = "registry-pending.json"  # of a split registry: a write that changes both files, until both are written
SPLIT_MARK = "The image registry is split into two files (ARC-DEV-6952)"  # `registry.jsonl` starts with it; no JSON, so an older tool stops
SPLIT_TEXT = f"""{SPLIT_MARK}.
{FILES_NAME}: the rows of files that exist. {HISTORY_NAME}: the rows of quarantined and closed files.
A tool that stops at this file is older than the split: merge a fresh origin/main into its working copy.
Do not delete or change this file; tools/steamwoven_ui/image_archive.py is the only writer.
"""
SCAN_NOTE = "found in the folder by scan"
MOVING = "retask_moving"  # basis key of a row whose move started: the task and path `retask` is taking its file to
PIPELINE_FOLDERS = ("masters", "outbox", "codex-work")  # under local/steamwoven-ui: images registered where they are
QUARANTINED = "quarantined"  # row key: where and when local-sweep moved the file, and the content it stood for; None: the file is back
REPLACED = "replaced_by"  # row key of an accepted picture: the later task and the part whose accepted picture took its place; None: not any more
CLOSED = "closed"  # row key of a row whose registered bytes are gone: date, reason and the content its file has now (None: no file); None: open again
TRASH_MANIFEST = "trash/MANIFEST.tsv"  # under local/: one row per move, written by tools/local_dev/local_sweep.py
TRASH_HEADER = "from\tto\tsize_bytes\trule\tevidence\tdate\n"  # its first line, the sweep's HEADER
ORCA_TIMEOUT_S = 30
RETRY_RE = re.compile(r"-(attempt\d+|prewood|v\d+)$")  # an outbox batch folder of a set-aside attempt


def archive_root(local_root: Path | None = None) -> Path:
    """`local/steamwoven-ui/archive` of the main checkout (a worktree has no `local/` of its own)."""
    return (local_root or prompt_library.default_local_root()) / "archive"


def check_task(task: str) -> str:
    if not isinstance(task, str) or not TASK_RE.fullmatch(task):
        raise ValueError(f"task {task!r} is not ARC-<TYPE>-<number> or _unsorted/<bucket>")
    return task


def task_dir(task: str, *, create: bool = True, root: Path | None = None) -> Path:
    path = (root or archive_root()) / check_task(task)
    if create:
        path.mkdir(parents=True, exist_ok=True)
    return path


def is_copy(rel: str) -> bool:
    """A row under `final/` or `superseded/` is a copy of an accepted file, not the original."""
    return rel.split("/", 1)[0] in (FINAL_DIR, SUPERSEDED_DIR)


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def image_size(path: Path) -> list[int] | None:
    """[width, height] of a PNG (header only); None for any other format."""
    try:
        return list(prompt_library.png_size(path))
    except (ValueError, OSError):
        return None


def clone_copy(src: Path, dst: Path) -> None:
    """Copy `src` to `dst` (copy-on-write clone on APFS, a plain copy elsewhere); never moves or alters `src`."""
    dst.parent.mkdir(parents=True, exist_ok=True)
    part = dst.with_name(dst.name + f".part{os.getpid()}")  # an interrupted copy leaves no half file under the real name
    try:
        done = subprocess.run(["cp", "-c", "-p", str(src), str(part)], capture_output=True) if sys.platform == "darwin" else None
        if done is None or done.returncode != 0:
            shutil.copy2(src, part)
        os.replace(part, dst)
    finally:
        part.unlink(missing_ok=True)


# ---------------------------------------------------------------- the registry

@contextlib.contextmanager
def _lock(root: Path):
    """Hold `registry.lock` of `root`: one writer at a time. Not re-entrant."""
    root.mkdir(parents=True, exist_ok=True)
    with (root / "registry.lock").open("a") as lock:
        try:
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX)
        except ImportError:  # no flock (Windows): single writer assumed
            pass
        yield


@contextlib.contextmanager
def writing(root: Path | None = None):
    """A freshly loaded registry that no other writer touches until it is saved (also after an error), so a row
    and the files it moves are read and changed in one step. There is no unlocked `save`."""
    root = root or archive_root()
    with _lock(root):
        registry = Registry(root)
        try:
            yield registry
        finally:
            registry._write()


def is_quarantined(row: dict) -> bool:
    """The row notes a move of the content it stands for (a new file under the same name is another content)."""
    note = row.get(QUARANTINED)
    return bool(note) and note["sha256"] == row["sha256"]


def is_history(row: dict) -> bool:
    """The row's file went to the quarantine or its bytes are gone: a split registry keeps it in the history."""
    return is_quarantined(row) or bool(row.get(CLOSED))


def has_registry(root: Path) -> bool:
    """There is a registry, readable or not."""
    return any(os.path.lexists(root / name) for name in (REGISTRY_NAME, FILES_NAME, HISTORY_NAME))


def _parse(text: str) -> list[dict]:
    return [json.loads(line) for line in text.splitlines() if line.strip()]


def _body(rows) -> str:
    return "".join(json.dumps(row, sort_keys=True, ensure_ascii=False) + "\n" for row in sorted(rows, key=Registry.key))


def _replace_file(path: Path, body: str | bytes) -> None:
    """`path` holds all of `body` or, after a stop, what it held before."""
    part = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    try:
        with part.open("wb") as out:
            out.write(body.encode("utf-8") if isinstance(body, str) else body)
            out.flush()
            os.fsync(out.fileno())
        os.replace(part, path)
    finally:
        part.unlink(missing_ok=True)


def _is_split(root: Path) -> bool:
    """`registry.jsonl` holds the text of a split registry. Without it the two files are no registry and nobody may start a new one."""
    try:
        with (root / REGISTRY_NAME).open("rb") as registry:
            head = registry.read(len(SPLIT_MARK))
        left = [] if head.strip() else [name for name in (FILES_NAME, HISTORY_NAME) if (root / name).is_file() and (root / name).stat().st_size]
        if left:
            raise ValueError(f"{root / REGISTRY_NAME} is empty, but {' and '.join(left)} hold rows: put the text back that says the registry is split")
        return head == SPLIT_MARK.encode()
    except FileNotFoundError:
        left = [name for name in (FILES_NAME, HISTORY_NAME) if (root / name).exists()]
        if left:
            raise ValueError(f"{root / REGISTRY_NAME} is gone, but {' and '.join(left)} are there: put the file back that says the registry is split") from None
        return False


class Stored(NamedTuple):
    rows: list[dict]
    split: bool = False
    history: frozenset[tuple[str, str, str]] = frozenset()  # the keys of the rows that the history file holds
    pending: bool = False  # a write of both files was stopped; `rows` has what it was writing


def _stored_now(root: Path) -> Stored | None:
    if not _is_split(root):
        path = root / REGISTRY_NAME
        return Stored(_parse(path.read_text(encoding="utf-8"))) if path.is_file() else None
    files, history = (_parse((root / name).read_text(encoding="utf-8")) for name in (FILES_NAME, HISTORY_NAME))
    pending = None
    with contextlib.suppress(FileNotFoundError):
        pending = json.loads((root / PENDING_NAME).read_text(encoding="utf-8"))
    changed = {tuple(key) for key in pending["drop"]} | {Registry.key(row) for row in pending["put"]} if pending else set()
    rows = {Registry.key(row): row for row in pending["put"]} if pending else {}
    for row in [*files, *history]:
        key = Registry.key(row)
        if key in changed:
            continue
        if key in rows:
            raise ValueError(f"the split registry has two rows of {row['task']}/{row['file']}")
        rows[key] = row
    return Stored([rows[key] for key in sorted(rows)], True, frozenset(map(Registry.key, history)), pending is not None)


def signature(root: Path) -> tuple:
    """Changes with every write of the registry, split or not: each one puts a new file in the place of the old one. A tool that keeps
    rows for longer compares it, never the state of one file: `registry.jsonl` of a split registry stays the same for good."""
    found = []
    for name in (REGISTRY_NAME, FILES_NAME, HISTORY_NAME, PENDING_NAME):
        try:
            st = (root / name).stat()
            found.append((st.st_ino, st.st_size, st.st_mtime_ns))
        except OSError:
            found.append(None)
    return tuple(found)


def _stored(root: Path) -> tuple[Stored | None, tuple]:
    """What the registry holds (None: there is none) with its signature. A reader takes no lock, so it reads again when a write came between."""
    for _ in range(100):
        before = signature(root)
        try:
            stored = _stored_now(root)
        except (OSError, ValueError):
            if signature(root) == before:
                raise
            continue
        if signature(root) == before:
            return stored, before
    raise ValueError(f"the registry in {root} was rewritten again and again while it was read; run the command again")


def read_rows(root: Path) -> list[dict]:
    """Every row of the registry, split or not, for the tools that only read it. Raises OSError, ValueError, KeyError, TypeError or
    AttributeError when there is none or it cannot be read; never a part of the rows."""
    stored, _ = _stored(root)
    if stored is None:
        raise FileNotFoundError(f"there is no {root / REGISTRY_NAME}")
    return stored.rows


class Registry:
    """The rows of the registry, keyed by (location, task, file); of a split one the rows of both files."""

    def __init__(self, root: Path | None = None) -> None:
        self.root = root or archive_root()
        self.path = self.root / REGISTRY_NAME
        self.seen: tuple = ()  # the registry's signature when it was last read or written
        self.stored: Stored | None = None  # and where its rows lay
        self.loaded = self._read() or {}  # the rows as last read or written: what this session changed is the difference
        self.rows: dict[tuple[str, str, str], dict] = copy.deepcopy(self.loaded)
        self.put_keys: set[tuple[str, str, str]] = set()  # written by `put`, ours even when equal to the loaded row
        self.removed: set[tuple[str, str, str]] = set()  # rows this session took away

    def _read(self) -> dict[tuple[str, str, str], dict] | None:
        """The rows on disk; None when there is no registry file."""
        stored, self.seen = _stored(self.root)
        self.stored = stored and stored._replace(rows=[])
        return None if stored is None else {self.key(row): row for row in stored.rows}

    @staticmethod
    def key(row: dict) -> tuple[str, str, str]:
        return (row.get("location", "archive"), row["task"], row["file"])

    def by_hash(self, task: str, digest: str) -> dict | None:
        for row in self.rows.values():
            if row["task"] == task and row["sha256"] == digest and row.get("location", "archive") == "archive" and not is_copy(row["file"]):
                stored = self.root / task / row["file"]
                if not stored.is_file() or sha256_file(stored) == digest:  # a file rewritten in place no longer holds this content
                    return row
        return None

    def put(self, row: dict) -> dict:
        self.rows[self.key(row)] = row
        self.put_keys.add(self.key(row))
        self.removed.discard(self.key(row))
        return row

    def drop(self, row: dict) -> None:
        self.rows.pop(self.key(row), None)
        self.put_keys.discard(self.key(row))
        self.removed.add(self.key(row))

    def _has_file(self, row: dict) -> bool:
        base = self.root.parent if row.get("location") == "pipeline" else self.root / row["task"]
        return (base / row["file"]).exists()

    def _merged(self, disk: dict) -> dict:
        """`disk` with this session's removals, additions and changed fields applied; everything else stays as on disk."""
        merged = {key: row for key, row in disk.items() if key not in self.removed}
        for key, mine in self.rows.items():
            base, theirs = self.loaded.get(key), merged.get(key)
            if mine == base and key not in self.put_keys:
                continue  # not ours: disk decides, also when another session removed the row
            if theirs is None:
                if base is None or self._has_file(mine):  # a row another session removed comes back only with its file
                    merged[key] = mine
                continue
            changed = {f: v for f, v in mine.items() if base is None or v != base.get(f)}
            if base is None:  # both added the row: ours only gives a status the one on disk lacks
                newer = theirs["status"] != "unknown" or mine["status"] == "unknown"
            else:
                newer = (theirs["status"], theirs["note"]) != (base["status"], base["note"])
            if newer:  # a status set on disk since we loaded is never replaced
                changed.pop("status", None)
                changed.pop("note", None)
            if "sources" in changed and mine["sha256"] == theirs["sha256"] and (base is None or theirs["sources"] != base["sources"]):
                changed["sources"] = sorted(set(theirs["sources"]) | set(mine["sources"]))
            merged[key] = {**theirs, **changed}
        return merged

    def _write(self) -> None:
        """Apply this session's changes to the rows on disk. Only `writing()` calls it, under the lock; there is no
        public save, so no caller can write unlocked from a stale load (ARC-DEV-3500)."""
        self.root.mkdir(parents=True, exist_ok=True)
        disk = self.loaded if signature(self.root) == self.seen else self._read()  # unchanged since: the loaded rows are the ones on disk
        disk = self.loaded if disk is None else disk
        merged = self._merged(disk)
        if self.stored is not None and self.stored.split:
            self._write_split(disk, merged)
        else:
            _replace_file(self.path, _body(merged.values()))
            self.stored = Stored([])
        self.seen = signature(self.root)
        for key in [k for k in self.rows if k not in merged]:
            del self.rows[key]
        for key, row in merged.items():
            held = self.rows.setdefault(key, row)
            if held != row:  # updated in place: a caller may still hold the row
                held.clear()
                held.update(row)
        self.loaded = copy.deepcopy(self.rows)
        self.put_keys.clear()
        self.removed.clear()

    def _write_split(self, disk: dict, merged: dict) -> None:
        """Write the file or files whose rows changed. When both do, `registry-pending.json` holds the change until both are written:
        a reader sees all of it or nothing, and the next write finishes a stopped one."""
        if self.stored.pending:
            _write_both(self.root, disk)
        history = {key for key, row in merged.items() if is_history(row)}
        changed = {key for key in disk.keys() | merged.keys() if disk.get(key) != merged.get(key)}
        lay = {key for key, row in disk.items() if is_history(row)} if self.stored.pending else self.stored.history
        moved = history ^ lay
        touched = changed | moved
        in_history = bool(moved) or any(key in history for key in changed)
        in_files = bool(moved) or any(key in merged and key not in history or key in disk and not is_history(disk[key]) for key in changed)
        if in_history and in_files:
            pending = {"put": [merged[key] for key in sorted(touched) if key in merged], "drop": [list(key) for key in sorted(touched) if key not in merged]}
            _replace_file(self.root / PENDING_NAME, json.dumps(pending, ensure_ascii=False))
            _write_both(self.root, merged)
        elif in_history or in_files:
            _replace_file(self.root / (HISTORY_NAME if in_history else FILES_NAME), _body(row for key, row in merged.items() if (key in history) == in_history))
        self.stored = Stored([], True, frozenset(history))


def _write_both(root: Path, rows: dict[tuple[str, str, str], dict]) -> None:
    """Write both files of a split registry, whose pending change is then done."""
    _replace_file(root / FILES_NAME, _body(row for row in rows.values() if not is_history(row)))
    _replace_file(root / HISTORY_NAME, _body(row for row in rows.values() if is_history(row)))
    (root / PENDING_NAME).unlink(missing_ok=True)


# ------------------------------------------------------- the split (ARC-DEV-6952)

class SplitReport(NamedTuple):
    before: list[dict]
    files: list[dict]
    history: list[dict]
    done: bool  # the registry was split before this run
    copy: Path | None = None  # the old registry, kept
    aside: tuple[Path, ...] = ()  # files of an earlier split with rows the registry has not or has otherwise


def _spare(path: Path) -> Path:
    """`path`, or the first numbered name beside it that nothing has."""
    found, n = path, 1
    while os.path.lexists(found):
        n += 1
        found = path.with_name(f"{path.stem}-{n}{path.suffix}")
    return found


def _keep_copy(root: Path, body: bytes) -> Path:
    """The old registry in `registry-backups/` beside the archive; the copy a stopped run left is used again. Never overwrites a file."""
    path = root.parent / "registry-backups/registry.before-split.jsonl"
    path.parent.mkdir(exist_ok=True)
    for held in sorted(path.parent.glob(f"{path.stem}*{path.suffix}")):
        if held.is_file() and held.read_bytes() == body:
            return held
    path = _spare(path)
    _replace_file(path, body)
    if path.read_bytes() != body:
        raise ValueError(f"{path} is not the registry it was copied from; nothing is split")
    return path


def _set_aside(root: Path, rows: dict[tuple[str, str, str], dict]) -> list[Path]:
    """Rename the files of an earlier split that hold a row the registry has not or has otherwise; those a stopped run left are written again."""
    aside = []
    for name in (FILES_NAME, HISTORY_NAME, PENDING_NAME):
        path = root / name
        if not os.path.lexists(path):
            continue
        try:
            spare = name != PENDING_NAME and all(rows.get(Registry.key(row)) == row for row in _parse(path.read_text(encoding="utf-8")))
        except (OSError, ValueError, KeyError, TypeError, AttributeError):
            spare = False
        if not spare:
            target = _spare(path.with_name(f"{path.stem}.left{path.suffix}"))
            os.rename(path, target)
            aside.append(target)
    return aside


def split(root: Path, *, apply: bool = False) -> SplitReport:
    """Split the registry of `root`; without `apply` only read it. The lock is held for the whole step. `registry.jsonl` stays the
    registry until both files are written, read back and equal to it; then the text takes its place in one step. A run
    stopped before that is done again from the start, one stopped after it finds the split done."""
    with _lock(root) if apply else contextlib.nullcontext():
        stored, _ = _stored(root)
        if stored is None:
            raise ValueError(f"there is no registry in {root}")
        rows = {Registry.key(row): row for row in stored.rows}
        if len(rows) != len(stored.rows):
            raise ValueError(f"the registry has {len(stored.rows) - len(rows)} rows of a file that has another row; nothing is split")
        files, history = ([row for row in stored.rows if is_history(row) == past] for past in (False, True))
        if stored.split or not apply:
            if stored.pending and apply:
                _write_both(root, rows)
            return SplitReport(stored.rows, files, history, stored.split)
        body = (root / REGISTRY_NAME).read_bytes()
        if _parse(body.decode("utf-8")) != stored.rows:
            raise ValueError("the registry changed while it was read; nothing is split")
        kept = _keep_copy(root, body)
        aside = _set_aside(root, rows)
        _write_both(root, rows)
        files, history = (_parse((root / name).read_text(encoding="utf-8")) for name in (FILES_NAME, HISTORY_NAME))
        after = {Registry.key(row): row for row in [*files, *history]}
        if after != rows or len(files) + len(history) != len(rows):
            raise ValueError("the two files do not hold the rows of the registry; it stays as it was")
        if (root / REGISTRY_NAME).read_bytes() != body:
            raise ValueError("the registry was changed by a tool that takes no lock; it stays as it is")
        _replace_file(root / REGISTRY_NAME, SPLIT_TEXT)
        return SplitReport(stored.rows, files, history, False, kept, tuple(aside))


def _row(task, rel, kind, status, sources, digest, size_bytes, size, mtime, note, basis, location="archive"):
    if kind not in KINDS:
        raise ValueError(f"kind {kind!r} not in {KINDS}")
    if status not in STATUSES:
        raise ValueError(f"status {status!r} not in {STATUSES}")
    return {
        "task": task, "file": rel, "location": location, "kind": kind, "status": status,
        "sources": sorted(set(sources)), "sha256": digest, "bytes": size_bytes, "size": size,
        "date": datetime.fromtimestamp(mtime).date().isoformat(), "registered": date.today().isoformat(),
        "note": note, "basis": basis,
    }


def add_file(registry: Registry, task: str, src: Path, *, kind: str, status: str = "unknown", note: str = "",
             subdir: str = "", basis: dict | None = None, name: str | None = None) -> dict:
    """Copy `src` into `archive/<task>/<kind>/[subdir/]name` and register it. The same content added twice to one
    task adds the extra source to the existing row; a different file with a taken name gets the hash in its name."""
    check_task(task)
    digest = sha256_file(src)
    existing = registry.by_hash(task, digest)
    if existing is not None:
        existing["sources"] = sorted(set(existing["sources"]) | {str(src)})
        stored = registry.root / task / existing["file"]
        if not stored.is_file():
            clone_copy(src, stored)
        if existing.get(CLOSED):  # its bytes are back
            existing[CLOSED] = None
        if existing.get(QUARANTINED):
            existing[QUARANTINED] = None
        if kind != "unknown" and existing["kind"] == "unknown":
            existing["kind"] = kind
        if status != "unknown":
            mark(registry, task, existing["file"], status)
        return existing
    folder = Path(kind) / subdir if subdir else Path(kind)
    rel = folder / (name or src.name)
    target = _free_name(registry.root / task / folder, rel.name, digest)
    rel = folder / target.name
    clone_copy(src, target)
    st = src.stat()
    row = registry.put(_row(task, rel.as_posix(), kind, status, [str(src)], digest, st.st_size, image_size(src), st.st_mtime, note, basis or {}))
    if status != "unknown":  # `final` copies into final/; another status retires a `final/` copy of the same content
        mark(registry, task, row["file"], status)
    return row


def _free_name(folder: Path, name: str, digest: str) -> Path:
    """A path in `folder` that no file has yet: `name`, then with the hash, then with the hash and a number."""
    stem, suffix = Path(name).stem, Path(name).suffix
    candidate, n = folder / name, 1
    while candidate.exists():
        extra = digest[:8] if n == 1 else f"{digest[:8]}-{n}"
        candidate, n = folder / f"{stem}-{extra}{suffix}", n + 1
    return candidate


def _originals(registry: Registry, task: str, digest: str) -> list[dict]:
    return [r for (location, t, rel), r in registry.rows.items()
            if location == "archive" and t == task and r["sha256"] == digest and not is_copy(rel)]


def _final_copies(registry: Registry, task: str, digest: str) -> list[dict]:
    return [r for (location, t, rel), r in sorted(registry.rows.items())
            if location == "archive" and t == task and r["sha256"] == digest and rel.startswith(FINAL_DIR + "/")]


def _retire_copy(registry: Registry, copy: dict, status: str, note: str) -> dict:
    """Move one `final/` file to `<task>/superseded/` (never deleted) and re-key its row; a missing file only loses its row."""
    status = "intermediate" if status == "unknown" else status  # no one can mark a superseded copy of a marked original
    tdir = registry.root / copy["task"]
    src = tdir / copy["file"]
    if not src.is_file():
        registry.drop(copy)
        return dict(copy, status=status, note=note)
    target = _free_name(tdir / SUPERSEDED_DIR, src.name, copy["sha256"])
    target.parent.mkdir(parents=True, exist_ok=True)
    os.replace(src, target)
    registry.drop(copy)  # only after the move: a failed move keeps the row
    return registry.put(dict(copy, file=target.relative_to(tdir).as_posix(), status=status, note=note))


def _put_in_final(registry: Registry, row: dict) -> str:
    """The `final/` path that holds the row's registered bytes, copying them there if none does. Never overwrites a file
    with other bytes, and refuses an original that changed since it was registered."""
    tdir, digest = registry.root / row["task"], row["sha256"]
    for copy in _final_copies(registry, row["task"], digest):  # an earlier mark, or the same bytes under another name
        held = tdir / copy["file"]
        if held.is_file() and sha256_file(held) == digest:
            return copy["file"]
    src = tdir / row["file"]
    if sha256_file(src) != digest:
        raise ValueError(f"{row['file']} changed since it was registered; `add` the new file under its own name")
    target = tdir / FINAL_DIR / Path(row["file"]).name
    if target.exists() and sha256_file(target) != digest:  # another accepted file of the same name
        target = _free_name(target.parent, target.name, digest)
    if not target.exists():
        clone_copy(src, target)
    return target.relative_to(tdir).as_posix()


def mark(registry: Registry, task: str, rel: str, status: str, note: str | None = None) -> dict:
    """Change a row's status (and its note when given). `final` also puts a copy in `<task>/final/` and registers it;
    any other status moves that copy to `<task>/superseded/`, unless another file of the same content stays `final`,
    so `final/` holds what is accepted now. A `final/` file with no original row is marked by its own path."""
    row = registry.rows.get(("archive", task, rel))
    if row is None:
        raise KeyError(f"{task}/{rel} is not in the registry")
    if status not in STATUSES:
        raise ValueError(f"status {status!r} not in {STATUSES}")
    if is_copy(rel):
        originals = _originals(registry, task, row["sha256"])
        if originals or status == "final":
            hint = f": {originals[0]['file']}" if originals else " (add the file again to accept it)"
            raise ValueError(f"{rel} is a copy in {rel.split('/', 1)[0]}/; mark the original row{hint}")
        note = row["note"] if note is None else note
        if rel.startswith(FINAL_DIR + "/"):
            return _retire_copy(registry, row, status, note)
        row["status"], row["note"] = status, note  # a superseded file with no original stays where it is
        return row
    final_rel = _put_in_final(registry, row) if status == "final" else None  # first: a refusal leaves the row as it was
    row["status"] = status
    if note is not None:
        row["note"] = note
    if status != "final" and row.get(REPLACED):  # no longer accepted: nothing of it was replaced
        row[REPLACED] = None
    if final_rel is not None:
        src = registry.root / task / rel
        registry.put(dict(row, file=final_rel, sources=[str(src)], registered=date.today().isoformat()))
    elif not any(r["status"] == "final" for r in _originals(registry, task, row["sha256"])):
        for copy in _final_copies(registry, task, row["sha256"]):
            _retire_copy(registry, copy, status, row["note"])
    return row


def mark_pipeline(registry: Registry, task: str, rel: str, status: str, note: str | None = None) -> dict:
    """Change the status (and the note when given) of the pipeline row of `task` at `rel`, a path under
    `local/steamwoven-ui`. Only the row changes: no file is copied or moved, `final` included, and a `final/` copy
    that `add` made has its own archive row (`mark`)."""
    row = registry.rows.get(("pipeline", task, rel))
    if row is None:
        owners = sorted(t for location, t, file in registry.rows if location == "pipeline" and file == rel)
        hint = f"; its row belongs to {', '.join(owners)}" if owners else ""
        raise KeyError(f"{task} has no pipeline row {rel}{hint}")
    if status not in PIPELINE_STATUSES:
        raise ValueError(f"status {status!r} not in {PIPELINE_STATUSES}")
    row["status"] = status
    if note is not None:
        row["note"] = note
    return row


# ------------------------------------------------------- rows under the wrong task

def _row_path(registry: Registry, row: dict) -> Path:
    return (registry.root.parent if row.get("location") == "pipeline" else registry.root / row["task"]) / row["file"]


def _holds(registry: Registry, row: dict) -> bool:
    """The row's file exists and still has the registered bytes."""
    path = _row_path(registry, row)
    return path.is_file() and sha256_file(path) == row["sha256"]


def _named_row(registry: Registry, task: str, rel: str) -> dict:
    """The archive row of `task` at `rel` that `remove` or `retask` may take: not a copy that has an original row."""
    row = registry.rows.get(("archive", task, rel))
    if row is None:
        raise KeyError(f"{task}/{rel} is not in the registry")
    if is_copy(rel):
        originals = _originals(registry, task, row["sha256"])
        if originals:
            raise ValueError(f"{rel} is a copy in {rel.split('/', 1)[0]}/; name the original row: {originals[0]['file']}")
    return row


def _prune(registry: Registry, folder: Path) -> None:
    """Drop the folders under the archive root that a removed or moved file left empty."""
    while folder != registry.root and registry.root in folder.parents:
        try:
            folder.rmdir()
        except OSError:  # not empty
            return
        folder = folder.parent


def _shadow(registry: Registry) -> Registry:
    """The rows as a batch will leave them, for planning it: `put` and `drop` on it touch neither `registry` nor a file."""
    shadow = copy.copy(registry)
    shadow.rows, shadow.put_keys, shadow.removed = dict(registry.rows), set(), set()
    return shadow


def _through_link(registry: Registry, row: dict) -> bool:
    """The archive row's file, or a folder on its way below the archive root, is a symbolic link."""
    path = registry.root
    for part in Path(row["task"], row["file"]).parts:
        path /= part
        if path.is_symlink():
            return True
    return False


def _holder(registry: Registry, task: str, digest: str, doomed: list[dict], *, final: bool) -> dict | None:
    """An archive row of another task (`final` when asked) whose own file, reached through no link and not the same file
    as a doomed one, has the bytes. A pipeline row does not count: the pipeline rewrites its files."""
    gone = [p for p in (_row_path(registry, r) for r in doomed) if p.exists()]
    for (location, t, _), r in sorted(registry.rows.items()):
        if location != "archive" or t == task or r["sha256"] != digest or (final and r["status"] != "final"):
            continue
        path = _row_path(registry, r)
        if _holds(registry, r) and not _through_link(registry, r) and not any(os.path.samefile(path, p) for p in gone):
            return r
    return None


def _plan_removal(registry: Registry, task: str, rel: str, earlier: list[dict]) -> tuple[list[dict], dict]:
    """The rows `remove` deletes for one named file and their holder; `earlier`: the rows the batch deletes before it."""
    row = _named_row(registry, task, rel)
    digest = row["sha256"]
    doomed, others = [row], []
    if not is_copy(rel):
        others = [r for r in _originals(registry, task, digest) if r["file"] != rel]
        if not any(r["status"] == "final" for r in others):  # `final/` holds only what another row still accepts
            doomed += _final_copies(registry, task, digest)
    accepted = any(r["status"] == "final" for r in doomed) and not any(r["status"] == "final" for r in others)
    holder = _holder(registry, task, digest, earlier + doomed, final=accepted)
    if holder is None:
        what = "as `final`, which this row is" if accepted else "in an archive file of its own"
        raise ValueError(f"{task}/{rel}: no other task holds this content {what}; nothing is removed")
    for r in doomed:
        if _row_path(registry, r).is_file() and not _holds(registry, r):
            raise ValueError(f"{task}/{r['file']} changed since it was registered; nothing is removed")
    return doomed, holder


def plan_remove(registry: Registry, task: str, rels: list[str]) -> list[tuple[list[dict], dict]]:
    """Per named file, the rows `remove` would delete and the row of another task that keeps the content, each file
    planned on what the ones before it leave; changes nothing. Refuses content no other task holds in the archive (a
    `final` row: as `final`), and a file that changed since it was registered (its new bytes are held nowhere else)."""
    shadow, plan, earlier = _shadow(registry), [], []
    for rel in dict.fromkeys(rels):
        doomed, holder = _plan_removal(shadow, task, rel, earlier)
        earlier += doomed
        for row in doomed:
            shadow.drop(row)
        plan.append((doomed, holder))
    return plan


def remove(registry: Registry, task: str, rels: list[str]) -> list[tuple[list[dict], dict]]:
    """Delete the archive rows of `task` at `rels` with their files and `final/` copies, as `plan_remove` lists them.
    All are checked first; the registry is written after each named file. Call it inside `writing`."""
    plan = plan_remove(registry, task, rels)
    for doomed, _ in plan:
        for row in reversed(doomed):  # copies first: a failure leaves the named row to run again
            path = _row_path(registry, row)
            path.unlink(missing_ok=True)
            registry.drop(row)  # only after the file: a failed delete keeps the row
            _prune(registry, path.parent)
        registry._write()
    return plan


def _plan_forget(registry: Registry, task: str, rel: str, location: str, earlier: list[dict]) -> tuple[dict, dict]:
    """The stale row `forget` drops for one named file and the row that still holds its bytes."""
    row = registry.rows.get((location, task, rel))
    if row is None:
        raise KeyError(f"{task}/{rel} is not in the registry as a {location} row")
    if row.get("kind") == "directory":
        raise ValueError(f"{task}/{rel} is a folder row; nothing is forgotten")
    if row["status"] == "final":
        raise ValueError(f"{task}/{rel} is `final`; nothing is forgotten")
    if _holds(registry, row):
        raise ValueError(f"{task}/{rel} is not stale: its file exists with the registered bytes; nothing is forgotten")
    skip = {Registry.key(r) for r in earlier} | {Registry.key(row)}
    for key, r in sorted(registry.rows.items()):
        if key in skip or key[0] != "archive" or r["sha256"] != row["sha256"] or r.get("kind") == "directory":
            continue
        if _holds(registry, r) and not _through_link(registry, r):
            return row, r
    raise ValueError(f"{task}/{rel}: no other archive row holds its bytes (register the moved file first: `scan`); nothing is forgotten")


def plan_forget(registry: Registry, task: str, rels: list[str], *, pipeline: bool = False) -> list[tuple[dict, dict]]:
    """Per named file, the stale row `forget` would drop (its file is gone or rewritten) and the archive row that still
    holds its bytes; changes nothing. Refuses a row that is not stale, a `final` row and bytes held nowhere else."""
    plan: list[tuple[dict, dict]] = []
    for rel in dict.fromkeys(rels):
        plan.append(_plan_forget(registry, task, rel, "pipeline" if pipeline else "archive", [r for r, _ in plan]))
    return plan


def forget(registry: Registry, task: str, rels: list[str], *, pipeline: bool = False) -> list[tuple[dict, dict]]:
    """Drop the stale rows named by `plan_forget` (rows only: no file is deleted, moved or changed). Call it inside `writing`."""
    plan = plan_forget(registry, task, rels, pipeline=pipeline)
    for row, _ in plan:
        registry.drop(row)
    registry._write()
    return plan


def shows_part(row: dict, part: str) -> bool:
    """The row is a picture of the kit part itself: named after it, with or without a suffix `-...` (`plate.a-B.png`), and no sheet or capture."""
    path = Path(row["file"])
    return path.suffix == ".png" and (path.stem == part or path.stem.startswith(part + "-")) and row.get("kind") not in SHEET_KINDS


def accepted_picture(registry: Registry, task: str, part: str, but: str) -> dict | None:
    """The `final` archive row of `task` for the kit part whose own file still has its bytes, other than the content `but`."""
    for (location, t, rel), row in sorted(registry.rows.items()):
        if (location == "archive" and t == task and row["status"] == "final" and row["sha256"] != but and shows_part(row, part)
                and _holds(registry, row) and not _through_link(registry, row)):
            return row
    return None


def replaced(registry: Registry, task: str, rels: list[str], by: str, part: str | None = None) -> list[tuple[dict, dict]]:
    """ARC-UI-6090: note on accepted rows of `task` that the later task `by` replaced the part, whose accepted picture its archive holds.
    The rows stay `final` and no file is touched. All are checked first; returns each row with the picture that replaced it.
    `part` is the kit part's id when the file is not named after it."""
    check_task(by)
    if by == task:
        raise ValueError(f"{by} is the same task; name the later one")
    if part is not None and len(set(rels)) != 1:
        raise ValueError("--part names the part of one file; run the command once per file")
    plan = []
    for rel in dict.fromkeys(rels):
        row = _named_row(registry, task, rel)
        ident = part or Path(rel).stem
        if row["status"] != "final":
            raise ValueError(f"{task}/{rel} is `{row['status']}`, not `final`; only an accepted picture is noted as replaced")
        if not _holds(registry, row):
            raise ValueError(f"{task}/{rel} is missing or changed since it was registered; nothing is noted")
        new = accepted_picture(registry, by, ident, row["sha256"])
        if new is None:
            raise ValueError(f"the archive of {by} holds no other `final` picture of {ident} (--part gives another part id); nothing is noted")
        plan.append((row, new, ident))
    for row, _, ident in plan:
        row[REPLACED] = {"task": by, "part": ident}
    return [(row, new) for row, new, _ in plan]


def _bytes_somewhere(registry: Registry, row: dict) -> str | None:
    """A file below the archive root, registered or not, that has the row's registered bytes (compared by size first)."""
    for base, _, names in os.walk(registry.root):
        for name in names:
            path = Path(base, name)
            if not path.is_symlink() and path.stat().st_size == row["bytes"] and sha256_file(path) == row["sha256"]:
                return path.relative_to(registry.root).as_posix()
    return None


def close(registry: Registry, task: str, rel: str, reason: str, *, dry_run: bool = False) -> dict:
    """ARC-UI-5952: close the archive row whose registered bytes no file holds any more. The row stays, with the reason and the content
    its file has now, so `verify` passes it and still names a later change. No file is touched. Refuses a `final` row, a row whose bytes
    still exist (`forget` or `scan` is the repair then) and a file whose present content no other row records."""
    if not reason.strip():
        raise ValueError("a row is closed with a reason")
    row = registry.rows.get(("archive", task, rel))
    if row is None:
        raise KeyError(f"{task}/{rel} is not in the registry as an archive row")
    if row.get("kind") == "directory" or is_quarantined(row):
        raise ValueError(f"{task}/{rel} is a folder row or was moved by the local sweep; nothing is closed")
    if row["status"] == "final":
        raise ValueError(f"{task}/{rel} is `final`; an accepted picture is not written off, nothing is closed")
    held = _bytes_somewhere(registry, row)
    if held is not None:
        raise ValueError(f"{task}/{rel}: its registered bytes still exist in {held} (`forget` drops a row another row holds, `scan` registers a file); nothing is closed")
    path, now = _row_path(registry, row), None
    if path.is_file():
        now = sha256_file(path)
        others = [r for key, r in registry.rows.items() if key[0] == "archive" and r is not row and r["sha256"] == now]
        if not any(_holds(registry, r) and not _through_link(registry, r) for r in others):
            raise ValueError(f"{task}/{rel}: no other row records what the file holds now, and closing would leave it unnamed (`add` it first); nothing is closed")
    if not dry_run:
        row[CLOSED] = {"date": date.today().isoformat(), "reason": reason.strip(), "sha256": now}
    return row


def _free_rel(registry: Registry, task: str, rel: str, digest: str) -> str:
    """`rel` in `task`, or with the hash in its name: a path that neither a file nor a row has."""
    path, n = Path(rel), 0
    candidate = path.as_posix()
    while (registry.root / task / candidate).exists() or ("archive", task, candidate) in registry.rows:
        n += 1
        extra = digest[:8] if n == 1 else f"{digest[:8]}-{n}"
        candidate = (path.parent / f"{path.stem}-{extra}{path.suffix}").as_posix()
    return candidate


def _renames(candidate: str, rel: str, digest: str) -> bool:
    """`candidate` is a path `_free_rel` gives `rel`."""
    path, other = Path(rel), Path(candidate)
    extra = rf"(-{digest[:8]}(-\d+)?)?"
    return (other.parent, other.suffix) == (path.parent, path.suffix) and re.fullmatch(re.escape(path.stem) + extra, other.stem) is not None


def _arrived(registry: Registry, to: str, row: dict) -> str | None:
    """The path in `to` where a stopped `retask` left the file of `row`, which is gone from its own path: a file under a
    name the move gives it, with the row's bytes and no row of its own."""
    folder = (registry.root / to / row["file"]).parent
    if os.path.lexists(_row_path(registry, row)) or not folder.is_dir():
        return None
    found = [(Path(row["file"]).parent / p.name).as_posix() for p in folder.iterdir() if p.is_file() and not p.is_symlink()]
    for rel in sorted(found, key=lambda f: (len(f), f), reverse=True):  # the move took the first free name: try the last first
        if _renames(rel, row["file"], row["sha256"]) and ("archive", to, rel) not in registry.rows \
                and sha256_file(registry.root / to / rel) == row["sha256"]:
            return rel
    return None


def _scan_status(rel: str) -> str:
    """The status `scan` gives a file at `rel`."""
    return {FINAL_DIR: "final", SUPERSEDED_DIR: "intermediate"}.get(rel.split("/", 1)[0], "unknown")


def _as_scanned(registry: Registry, row: dict) -> bool:
    """The row is as `scan` registered it: nobody added a source, a status or a note since."""
    return (row["note"], row["status"], row["sources"]) == (SCAN_NOTE, _scan_status(row["file"]), [str(_row_path(registry, row))])


def _noted_arrival(registry: Registry, to: str, row: dict) -> str | None:
    """The path in `to` that a stopped `retask` noted on `row` and took its file to, gone from its own path; the path may
    have a row only as a later `scan` left it."""
    noted = row["basis"].get(MOVING)
    if not noted or noted["task"] != to or os.path.lexists(_row_path(registry, row)):
        return None
    path = registry.root / to / noted["file"]
    there = registry.rows.get(("archive", to, noted["file"]))
    if path.is_symlink() or not path.is_file() or sha256_file(path) != row["sha256"]:
        return None
    return noted["file"] if there is None or _as_scanned(registry, there) else None


def _moved_before(registry: Registry, task: str, rel: str, to: str) -> bool:
    """`task` has neither a row nor a file at `rel`, and `to` holds a file an earlier `retask` moved from there."""
    if ("archive", task, rel) in registry.rows or os.path.lexists(registry.root / task / rel):
        return False
    return any(location == "archive" and t == to and r["basis"].get("retask_from") == task
               and _renames(f, rel, r["sha256"]) and _holds(registry, r)
               for (location, t, f), r in registry.rows.items())


def _plan_move(registry: Registry, task: str, rel: str, to: str) -> list[tuple[dict, dict]]:
    if _moved_before(registry, task, rel, to):  # a rerun of a batch that stopped at a later file
        return []
    row = _named_row(registry, task, rel)
    digest = row["sha256"]
    moving = [row]
    if not is_copy(rel):
        if len(_originals(registry, task, digest)) > 1:
            raise ValueError(f"{task} has another row with the content of {rel}; `remove` or move that one first")
        moving += _final_copies(registry, task, digest)
    held = _originals(registry, to, digest)
    if _noted_arrival(registry, to, row):  # a `scan` since the stop registered files, among them the moved one
        held = [r for r in held if not _as_scanned(registry, r)]
    if held and not is_copy(rel):
        raise ValueError(f"{to} already holds the content of {task}/{rel} as {held[0]['file']}; `remove` the row instead")
    pairs: list[tuple[dict, dict]] = []
    for r in moving:  # the original first: its copies name its new path
        arrived = None if _holds(registry, r) else _noted_arrival(registry, to, r) or _arrived(registry, to, r)
        if arrived is None and not _holds(registry, r):
            raise ValueError(f"{task}/{r['file']} is missing or changed since it was registered; nothing is moved")
        renamed = {str(_row_path(registry, old)): str(_row_path(registry, new)) for old, new in pairs}
        new = dict(r, task=to, file=arrived or _free_rel(registry, to, r["file"], digest), sources=sorted({renamed.get(s, s) for s in r["sources"]}),
                   basis={**{k: v for k, v in r["basis"].items() if k != MOVING}, "task_basis": "retask", "retask_from": task})
        registry.drop(r)
        pairs.append((r, registry.put(new)))
    return pairs


def plan_retask(registry: Registry, task: str, rels: list[str], to: str) -> list[list[tuple[dict, dict]]]:
    """Per named file, the (old row, new row) pairs `retask` would move; none for a file an earlier run moved to `to`.
    Changes nothing."""
    if check_task(to) == task:
        raise ValueError(f"{', '.join(rels)}: already a row of {task}")
    shadow = _shadow(registry)
    return [_plan_move(shadow, task, rel, to) for rel in dict.fromkeys(rels)]


def retask(registry: Registry, task: str, rels: list[str], to: str) -> list[list[tuple[dict, dict]]]:
    """Move the archive rows of `task` at `rels`, with their files and `final/` copies, to the task `to`: same path inside
    the task folder unless it is taken, same kind, status and note; `basis` records the move. All are checked first.
    Before the files of a named file move, its rows are written with the paths they go to, and they are re-keyed only
    once all have moved, so the same command completes a run that stopped or failed in between, also after a `scan` of
    `to` registered the moved files. The registry is written after each named file. Call it inside `writing`."""
    plan = plan_retask(registry, task, rels, to)
    for pairs in plan:
        for old, new in pairs:
            registry.put(dict(old, basis={**old["basis"], MOVING: {"task": to, "file": new["file"]}}))
        if pairs:
            registry._write()
        for old, new in pairs:
            src, target = _row_path(registry, old), _row_path(registry, new)
            if not os.path.lexists(src) and _holds(registry, new):
                continue  # a stopped run already moved this one
            if target.exists():
                raise ValueError(f"{to}/{new['file']} appeared since it was checked")
            target.parent.mkdir(parents=True, exist_ok=True)
            os.replace(src, target)
        for old, new in reversed(pairs):  # only after every move of the named file; its own row last, so a rerun still finds it
            registry.drop(old)
            registry.put(new)
        for old, _ in pairs:
            _prune(registry, _row_path(registry, old).parent)
        registry._write()
    return plan


def saved_file(task: str, rel: str, root: Path | None = None) -> Path:
    """The absolute path of an existing file inside the task folder; nothing outside it is named."""
    folder = task_dir(task, create=False, root=root).resolve()
    path = (folder / rel).resolve()
    if not path.is_relative_to(folder) or not path.is_file():
        raise ValueError(f"{task} has no file {rel!r}")
    return path


def open_in_orca(path: Path) -> str | None:
    """Open `path` as a tab of the main checkout's Orca workspace, never taking the owner's view (no `--focus`).
    Returns None when Orca took it, else why it did not; the caller still has the path to give."""
    command = ["orca", "file", "open", str(path), "--worktree", f"path:{prompt_library.main_checkout()}"]
    try:
        done = subprocess.run(command, capture_output=True, text=True, errors="replace", timeout=ORCA_TIMEOUT_S)
    except FileNotFoundError:
        return "no `orca` command"
    except (OSError, subprocess.SubprocessError) as error:
        return str(error)
    if done.returncode == 0:
        return None
    said = (done.stderr.strip() or done.stdout.strip()).splitlines()
    return f"`orca file open` exited {done.returncode}" + (f": {said[0][:200]}" if said else "")


def guess_kind(path: str) -> str:
    """Kind from the path and file name (a heuristic; rows record `kind_basis: heuristic`)."""
    low = path.lower()
    name = low.rsplit("/", 1)[-1]
    if "generated_images" in low or "/codex-work/" in low or "/outbox/" in low:
        return "raw-codex"
    if "/masters/" in low:
        return "master"
    if re.search(r"(shot|screen|capture|smoke|frame|ingame|in-game|viewer|(^|[/_-])cap([/_-]|\.))", low):
        return "screenshot"
    if re.search(r"(sheet|collage|contact|montage|mosaic|grid)", name):
        return "collage"
    if re.search(r"(before|after|cmp|compare|composite|(^|[_-])vs([_-]|\.)|variant|ctx|row|-all|_all|final)", name):
        return "composite"
    return "unknown"


def scan(registry: Registry, task: str | None = None, *, kind: str | None = None, skipped: list[str] | None = None) -> int:
    """Register files that were put into `archive/<task>/` by hand (not through `add`): kind from the folder name
    or the heuristic, else `kind`; status `final` inside `final/`, else `unknown`. A file none of them gives a kind
    to is not registered and is listed in `skipped`. Returns the number of new rows."""
    new = 0
    for tdir in sorted(p for p in registry.root.glob("*") if p.is_dir()) + sorted(registry.root.glob("_unsorted/*")):
        rel_task = tdir.relative_to(registry.root).as_posix()
        if rel_task == "_unsorted" or (task and rel_task != task) or not TASK_RE.fullmatch(rel_task):
            continue
        for path in sorted(tdir.rglob("*")):
            if not path.is_file() or path.suffix.lower() not in IMAGE_EXTS:
                continue
            rel = path.relative_to(tdir).as_posix()
            if ("archive", rel_task, rel) in registry.rows:
                continue
            first = rel.split("/", 1)[0]
            found = first if first in KINDS else guess_kind(rel)
            basis = "folder" if first in KINDS else "heuristic"
            if found == "unknown" and kind:
                found, basis = kind, "given"
            if found == "unknown":
                if skipped is not None:
                    skipped.append(f"{rel_task}/{rel}")
                continue
            st = path.stat()
            registry.put(_row(rel_task, rel, found, _scan_status(rel), [str(path)], sha256_file(path),
                              st.st_size, image_size(path), st.st_mtime, SCAN_NOTE, {"kind_basis": basis}))
            new += 1
    return new


# ------------------------------------------------------- files local-sweep moved away

class BeforeMoves(NamedTuple):
    in_place: frozenset[tuple[str, str, str]] = frozenset()  # the rows whose file is where it belongs
    trashed: frozenset[str] = frozenset()  # the destinations that earlier moves hold


def _trash_moves(local: Path) -> dict[str, list[tuple[Path, str, str]]]:
    """The moves of the sweep's manifest: old path (the disk ignores case) -> (new path, its name in the manifest, date)."""
    path = local / TRASH_MANIFEST
    if path.is_symlink() or path.parent.is_symlink():
        raise ValueError(f"local/{TRASH_MANIFEST} is reached through a link; nothing is noted")
    try:
        text = path.read_text(encoding="utf-8", errors="surrogateescape")
    except FileNotFoundError:  # no move yet, or the owner took local/trash/ away
        return {}
    if text and not (text.startswith(TRASH_HEADER) and text.endswith("\n")):
        raise ValueError(f"local/{TRASH_MANIFEST} has another header or a cut last row; nothing is noted")
    moves: dict[str, list[tuple[Path, str, str]]] = {}
    for line in text.split("\n")[1:]:
        cells = line.split("\t")
        if len(cells) == 6 and cells[1].startswith("local/trash/") and ".." not in cells[1].split("/"):
            moves.setdefault(cells[0].casefold(), []).append((local / cells[1].removeprefix("local/"), cells[1], cells[5]))
    return moves


def _moved_to(row: dict, rel: str, moves: dict[str, list[tuple[Path, str, str]]], trashed: frozenset[str] | None) -> dict | None:
    """The note for a row whose file (`rel`, from local/ on) lies in the trash; None when it is not there.
    `trashed`: for a row that had its file right before this sweep, the moves that were older than it; else None."""
    parts = rel.split("/")
    rewritten = None
    for cut in range(len(parts), 0, -1):
        below = parts[cut:]
        for target, name, day in reversed(moves.get("/".join(parts[:cut]).casefold(), [])):
            path = target.joinpath(*below)
            if not path.is_file():
                continue
            note = {"to": "/".join([name, *below]), "date": day, "sha256": row["sha256"]}
            if sha256_file(path) == row["sha256"]:
                return note
            # A pipeline row is a snapshot: the pipeline may have rewritten the file before the move. A row registered on
            # the day of the move or later may stand for a newer file: only its own bytes count, unless this sweep saw
            # its file in place and made the move.
            if row.get("location") == "pipeline" and (row["registered"] < day or trashed is not None and name not in trashed):
                rewritten = rewritten or note
    return rewritten


def before_moves(registry: Registry) -> BeforeMoves:
    """What the sweep reads right before its moves."""
    earlier = _trash_moves(registry.root.parent.parent)
    return BeforeMoves(frozenset(key for key, row in registry.rows.items() if _row_path(registry, row).is_file()),
                       frozenset(name for moves in earlier.values() for target, name, _ in moves if os.path.lexists(target)))


def note_quarantined(registry: Registry, before: BeforeMoves = BeforeMoves()) -> tuple[int, int]:
    """Note on each row that its missing file lies in local/trash/, so `verify` knows it after the trash and its
    manifest left the checkout; clear the note of a file that is back. A file found in neither place gets no note.
    `before`: the sweep's `before_moves`. Returns (rows noted, notes cleared). Call it inside `writing`."""
    ui = registry.root.parent
    moves = _trash_moves(ui.parent)
    noted = back = 0
    for key, row in registry.rows.items():
        if row.get("kind") == "directory":
            continue
        path = _row_path(registry, row)
        if path.is_file():
            if row.get(QUARANTINED):
                row[QUARANTINED] = None  # not removed: a merge keeps a key that one side lacks
                back += 1
        elif moves and not is_quarantined(row):
            note = _moved_to(row, f"local/{path.relative_to(ui.parent).as_posix()}", moves, before.trashed if key in before.in_place else None)
            if note:
                row[QUARANTINED] = note
                noted += 1
    return noted, back


# ------------------------------------------------------- pipeline files (in place)

def _fit_sources(ui: Path) -> set[str]:
    """Hashes of the images that the fit records (`provenance/fit/*.json`) name as the source of a master."""
    found: set[str] = set()
    for record in sorted((ui / "provenance/fit").glob("*.json")):
        try:
            sha = json.loads(record.read_text(encoding="utf-8"))["source"]["sha256"]
        except (OSError, ValueError, KeyError, TypeError):
            continue
        if isinstance(sha, str):
            found.add(sha)
    return found


def _pipeline_images(ui: Path, given: Path) -> list[Path]:
    """The images at or under `given`, as paths below `ui`; refuses a path outside the pipeline's folders."""
    path = given.resolve()
    try:
        parts = path.relative_to(ui).parts
    except ValueError:
        parts = ()
    if not parts or parts[0] not in PIPELINE_FOLDERS:
        raise ValueError(f"{given} is not under {', '.join(PIPELINE_FOLDERS)} of {ui}")
    if not path.exists():
        raise ValueError(f"{given} does not exist")
    files = [path] if path.is_file() else sorted(path.rglob("*"))
    return [p for p in files if p.is_file() and not p.is_symlink() and p.suffix.lower() in IMAGE_EXTS]


def register_pipeline(registry: Registry, task: str, paths: list[Path], *, status: str | None = None, note: str = "") -> tuple[list[dict], int]:
    """Give the pipeline images at `paths` (files or folders) a `location: pipeline` row of `task`, without copying
    them. A file that already has such a row, of any task, is left exactly as it is. Without `status`: a master is
    `final` when it has a fit record, else `intermediate`; a raw Codex output is `rejected` in an outbox folder of a
    set-aside attempt that no fit record uses, else `intermediate`. Returns the new rows and the number left alone."""
    check_task(task)
    if status is not None and status not in PIPELINE_STATUSES:
        raise ValueError(f"status {status!r} not in {PIPELINE_STATUSES}")
    ui = registry.root.parent.resolve()
    images = [p for given in paths for p in _pipeline_images(ui, Path(given))]  # all paths are checked before any row
    sources = _fit_sources(ui)
    held = {r["file"] for r in registry.rows.values() if r.get("location") == "pipeline"}
    added: list[dict] = []
    left = 0
    for path in images:
        rel = path.relative_to(ui)
        if rel.as_posix() in held:
            left += 1
            continue
        held.add(rel.as_posix())
        digest = sha256_file(path)
        folder = rel.parts[0]
        if folder == "masters":
            kind, found = "master", "final" if (ui / "provenance/fit" / f"{path.stem}.json").is_file() else "intermediate"
        else:
            set_aside = folder == "outbox" and len(rel.parts) > 2 and RETRY_RE.search(rel.parts[1])
            kind, found = "raw-codex", "rejected" if set_aside and digest not in sources else "intermediate"
        st = path.stat()
        added.append(registry.put(_row(task, rel.as_posix(), kind, status or found, [str(path)], digest, st.st_size, image_size(path),
                                       st.st_mtime, note, {"task_basis": "given"}, location="pipeline")))
    return added, left


# --------------------------------------------------------------- the out-path guard

def ephemeral_kind(path: Path, main: Path | None = None) -> str | None:
    """"worktree" when `path` lies in a git worktree other than the main checkout, "temp" in a temp folder, else None."""
    main = (main or prompt_library.main_checkout()).resolve()
    resolved = Path(os.path.abspath(path)).resolve()
    if resolved == main or main in resolved.parents:
        inside_worktree = any(part == "worktrees" and parent == ".claude" for parent, part in zip(resolved.parts, resolved.parts[1:])) \
            or ".worktrees" in resolved.parts
        return "worktree" if inside_worktree else None
    temps = {Path(tempfile.gettempdir()).resolve(), Path("/tmp").resolve(), Path("/var/folders").resolve()}
    if any(t == resolved or t in resolved.parents for t in temps):
        return "temp"
    try:
        top = subprocess.run(["git", "rev-parse", "--show-toplevel"], cwd=resolved if resolved.is_dir() else resolved.parent,
                             capture_output=True, text=True).stdout.strip()
    except OSError:
        top = ""
    if top and Path(top).resolve() != main:
        return "worktree"
    return None


def warn_if_ephemeral(path: Path | str | None, tool: str, *, stream=None) -> str | None:
    """Print a warning when `path` (an --out/--work folder) is inside a worktree or a temp folder, where the images
    are lost with the worktree or the OS clean-up. Returns the kind, never refuses: the images of a task still
    have to be copied with `image_archive.py add` before they are posted."""
    if path is None:
        return None
    try:
        kind = ephemeral_kind(Path(path))
    except (OSError, subprocess.SubprocessError):
        return None
    if kind and os.environ.get("ARC_IMAGE_ARCHIVE_QUIET") != "1":  # the opt-out is for tests that compare stderr
        where = "a git worktree" if kind == "worktree" else "a temp folder"
        print(f"WARNING {tool}: {path} is inside {where}; it is lost when the worktree is removed or the OS cleans up. "
              f"Save the task's images with `python3 -B tools/steamwoven_ui/image_archive.py add <TASK> FILE... --kind KIND` "
              f"(archive/<TASK>/ of the main checkout) before posting them.", file=stream or sys.stderr)
    return kind


# ------------------------------------------------------------------------- CLI

def cmd_dir(args) -> int:
    print(task_dir(args.task))
    return 0


def cmd_add(args) -> int:
    with writing() as reg:  # a later file may fail after an earlier one moved a copy: the registry still records it
        for name in args.files:
            src = Path(name)
            if not src.is_file() or src.suffix.lower() not in IMAGE_EXTS:
                print(f"skip {src}: not an image file", file=sys.stderr)
                continue
            row = add_file(reg, args.task, src, kind=args.kind, status=args.status, note=args.note)
            print(f"{row['task']}/{row['file']}  {row['status']}  {row['sha256'][:12]}")
    return 0


def cmd_mark(args) -> int:
    with writing() as reg:
        row = (mark_pipeline if args.pipeline else mark)(reg, args.task, args.file, args.status, args.note)
    name = f"{row['task']}  {row['file']}  (pipeline)" if args.pipeline else f"{row['task']}/{row['file']}"
    print(f"{name} -> {row['status']}")
    return 0


def cmd_remove(args) -> int:
    if args.dry_run:
        reg = Registry()
        done = plan_remove(reg, args.task, args.files)
    else:
        with writing() as reg:
            done = remove(reg, args.task, args.files)
    word = "would remove" if args.dry_run else "removed"
    for doomed, holder in done:
        for row in doomed:
            print(f"{word} {row['task']}/{row['file']}  held by {holder['task']}  {holder['file']}")
    print(f"remove: {word} {sum(len(d) for d, _ in done)} rows")
    return 0


def cmd_forget(args) -> int:
    if args.dry_run:
        done = plan_forget(Registry(), args.task, args.files, pipeline=args.pipeline)
    else:
        with writing() as reg:
            done = forget(reg, args.task, args.files, pipeline=args.pipeline)
    word = "would forget" if args.dry_run else "forgot"
    for row, holder in done:
        print(f"{word} {row['task']}/{row['file']}  bytes held by {holder['task']}/{holder['file']}")
    print(f"forget: {word} {len(done)} rows, no file touched")
    return 0


def cmd_replaced(args) -> int:
    with (contextlib.nullcontext(Registry()) if args.dry_run else writing()) as reg:
        if args.dry_run:
            reg.rows = copy.deepcopy(reg.rows)
        for row, new in replaced(reg, args.task, args.files, args.by, args.part):
            print(f"{'would note' if args.dry_run else 'noted'} {row['task']}/{row['file']}: accepted, replaced by {new['task']}/{new['file']}")
    return 0


def cmd_close(args) -> int:
    with (contextlib.nullcontext(Registry()) if args.dry_run else writing()) as reg:
        row = close(reg, args.task, args.file, args.reason, dry_run=args.dry_run)
        print(f"{'would close' if args.dry_run else 'closed'} {row['task']}/{row['file']}: {args.reason}")
    return 0


def cmd_retask(args) -> int:
    if args.dry_run:
        done = plan_retask(Registry(), args.task, args.files, args.to)
    else:
        with writing() as reg:
            done = retask(reg, args.task, args.files, args.to)
    word = "would move" if args.dry_run else "moved"
    for rel, moved in zip(dict.fromkeys(args.files), done):
        if not moved:
            print(f"already in {args.to}: {args.task}/{rel}")
        for old, new in moved:
            print(f"{word} {old['task']}/{old['file']} -> {new['task']}/{new['file']}")
    print(f"retask: {word} {sum(len(m) for m in done)} rows")
    return 0


def cmd_show(args) -> int:
    path = saved_file(args.task, args.file)
    why = open_in_orca(path)
    print(path)
    print("opened as an Orca tab of the main checkout's workspace" if why is None else f"not opened in Orca ({why}); give the path above")
    return 0


def cmd_index(args) -> int:
    reg = Registry()
    counts: dict[tuple, int] = {}
    for row in reg.rows.values():
        if args.task and row["task"] != args.task:
            continue
        key = (row["task"], row["kind"], row["status"])
        counts[key] = counts.get(key, 0) + 1
    for (task, kind, status), n in sorted(counts.items()):
        print(f"{task:28} {kind:11} {status:12} {n}")
    print(f"rows {sum(counts.values())}")
    return 0


def cmd_scan(args) -> int:
    skipped: list[str] = []
    with writing() as reg:
        n = scan(reg, args.task, kind=args.kind, skipped=skipped)
    for name in skipped:
        print(f"NO KIND {name}: not registered; name it with `scan <TASK> --kind KIND` or `add`", file=sys.stderr)
    print(f"scan: {n} new rows")
    return 1 if skipped else 0


def cmd_pipeline(args) -> int:
    with writing() as reg:
        added, left = register_pipeline(reg, args.task, [Path(p) for p in args.paths], status=args.status, note=args.note)
    for row in added:
        print(f"{row['task']}  {row['file']}  {row['status']}  {row['sha256'][:12]}")
    print(f"pipeline: {len(added)} new rows, {left} already registered and left as they are")
    return 0


def cmd_quarantine(args) -> int:
    with writing() as reg:
        noted, back = note_quarantined(reg)
    print(f"quarantine: {noted} rows noted as moved, {back} back in place")
    return 0


def _count(rows: list[dict], *keys: str) -> dict[tuple, int]:
    counts: dict[tuple, int] = {}
    for row in rows:
        key = tuple(row.get(k, "archive") for k in keys)
        counts[key] = counts.get(key, 0) + 1
    return counts


def cmd_split(args) -> int:
    root = archive_root()
    report = split(root, apply=args.apply)
    after = [*report.files, *report.history]
    print(f"{'location':9} {'status':12} {'before':>7} {'files':>7} {'history':>8} {'after':>7}")
    parts = [_count(rows, "location", "status") for rows in (report.before, report.files, report.history, after)]
    for key in sorted(parts[0].keys() | parts[3].keys()):
        before, files, history, total = (part.get(key, 0) for part in parts)
        print(f"{key[0]:9} {key[1]:12} {before:7} {files:7} {history:8} {total:7}" + ("" if before == total else "  DIFFERS"))
    print(f"{'all':22} {len(report.before):7} {len(report.files):7} {len(report.history):8} {len(after):7}")
    tasks, now = (_count(rows, "task", "status") for rows in (report.before, after))
    differ = sorted({key[0] for key in tasks.keys() | now.keys() if tasks.get(key) != now.get(key)})
    print(f"tasks: {len({key[0] for key in tasks})} compared by status, {len(differ)} differ" + (f": {', '.join(differ)}" if differ else ""))
    if report.copy:
        print(f"the old registry is kept: {report.copy}")
    for path in report.aside:
        print(f"set aside, it holds rows the registry has not or has otherwise: {path}")
    for path in sorted(root.glob(f"{REGISTRY_NAME}.bak*")):
        print(f"old copy no tool reads, the owner decides: {path.name}  {path.stat().st_size} bytes")
    state = "was split before" if report.done else "done" if args.apply else "dry run, nothing is changed (--apply splits)"
    print(f"split: {state}")
    return 1 if differ else 0


def cmd_verify(args) -> int:
    reg = Registry()
    bad = moved = closed = 0
    for row in reg.rows.values():
        base = reg.root.parent if row.get("location") == "pipeline" else reg.root / row["task"]
        path = base / row["file"]
        if row.get("kind") == "directory":
            continue
        if row.get(CLOSED) and (sha256_file(path) if path.is_file() else None) in (row[CLOSED]["sha256"], row["sha256"]):
            closed += 1
            continue
        if not path.is_file():
            if is_quarantined(row):
                moved += 1
                continue
            print(f"MISSING {row['task']}/{row['file']}")
            bad += 1
            continue
        if is_quarantined(row):
            print(f"NOTE back in place, run `quarantine` to clear its note: {row['task']}/{row['file']}")
        if sha256_file(path) != row["sha256"]:
            if row.get("location") == "pipeline":  # the pipeline rewrites its own files (a re-fit, a re-bake): the row is a snapshot
                print(f"NOTE rewritten in place since registered: {row['file']}")
                continue
            print(f"CHANGED {row['task']}/{row['file']}")
            bad += 1
    print(f"verify {'FAIL' if bad else 'PASS'}: {len(reg.rows)} rows, {bad} problems, {moved} quarantined" + (f", {closed} closed" if closed else ""))
    return 1 if bad else 0


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = p.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("dir", help="create and print archive/<TASK>/")
    s.add_argument("task")
    s.set_defaults(func=cmd_dir)
    s = sub.add_parser("add", help="copy images into the task archive and register them")
    s.add_argument("task")
    s.add_argument("files", nargs="+")
    s.add_argument("--kind", choices=NEW_KINDS, required=True)
    s.add_argument("--status", choices=STATUSES, default="unknown")
    s.add_argument("--note", default="")
    s.set_defaults(func=cmd_add)
    s = sub.add_parser("mark", help="set the status of an archived file (final copies it into final/, any other status moves that copy to superseded/) "
                                    "or, with --pipeline, of a pipeline row (no file is touched)")
    s.add_argument("task")
    s.add_argument("file", help="path inside the task folder, e.g. composite/A.png; with --pipeline the row's path under local/steamwoven-ui, e.g. masters/a.png")
    s.add_argument("status", choices=STATUSES)
    s.add_argument("--note", default=None, help="replace the row's note (why: 'matches kit master <id>', 'owner rejected variant B')")
    s.add_argument("--pipeline", action="store_true", help="mark the task's `location: pipeline` row; no `unknown`")
    s.set_defaults(func=cmd_mark)
    s = sub.add_parser("remove", help="delete archive rows, their files and final/ copies, whose content another task also holds")
    s.add_argument("task")
    s.add_argument("files", nargs="+", help="paths inside the task folder")
    s.add_argument("--dry-run", action="store_true", help="check and list, change nothing")
    s.set_defaults(func=cmd_remove)
    s = sub.add_parser("retask", help="move archive rows, their files and final/ copies, to another task")
    s.add_argument("task")
    s.add_argument("files", nargs="+", help="paths inside the task folder")
    s.add_argument("--to", required=True, metavar="TASK")
    s.add_argument("--dry-run", action="store_true", help="check and list, change nothing")
    s.set_defaults(func=cmd_retask)
    s = sub.add_parser("forget", help="drop stale rows (the file was moved or rewritten by hand) whose bytes another row holds; no file is touched")
    s.add_argument("task")
    s.add_argument("files", nargs="+", help="paths inside the task folder (with --pipeline the row's path under local/steamwoven-ui)")
    s.add_argument("--pipeline", action="store_true", help="the task's `location: pipeline` rows")
    s.add_argument("--dry-run", action="store_true", help="check and list, change nothing")
    s.set_defaults(func=cmd_forget)
    s = sub.add_parser("replaced", help="note on accepted rows that a later task's accepted picture replaced the part in the shared kit; the rows stay final")
    s.add_argument("task")
    s.add_argument("files", nargs="+", help="paths inside the task folder, e.g. master/plate.a.png")
    s.add_argument("--by", required=True, metavar="TASK", help="the later task; its archive holds a final picture of the part")
    s.add_argument("--part", help="the kit part's id when the file is not named after it (one file)")
    s.add_argument("--dry-run", action="store_true", help="check and list, change nothing")
    s.set_defaults(func=cmd_replaced)
    s = sub.add_parser("close", help="close a row whose registered bytes no file holds any more (overwritten in place); no file is touched")
    s.add_argument("task")
    s.add_argument("file", help="path inside the task folder")
    s.add_argument("--reason", required=True, help="stays in the registry")
    s.add_argument("--dry-run", action="store_true", help="check, change nothing")
    s.set_defaults(func=cmd_close)
    s = sub.add_parser("quarantine", help="note the rows whose files `./arcanum local-sweep` moved to local/trash/ and clear the note of files "
                                          "that are back; the sweep runs it itself, run it after a restore; no file is touched")
    s.set_defaults(func=cmd_quarantine)
    s = sub.add_parser("show", help="open a saved image as an Orca tab of the main checkout's workspace; without Orca only print its path")
    s.add_argument("task")
    s.add_argument("file", help="path inside the task folder, e.g. composite/A.png")
    s.set_defaults(func=cmd_show)
    s = sub.add_parser("index", help="counts per task, kind and status")
    s.add_argument("task", nargs="?")
    s.set_defaults(func=cmd_index)
    s = sub.add_parser("scan", help="register files put into archive/<TASK>/ by hand")
    s.add_argument("task", nargs="?")
    s.add_argument("--kind", choices=NEW_KINDS, help="kind for the files neither the folder nor the name gives one to")
    s.set_defaults(func=cmd_scan)
    s = sub.add_parser("pipeline", help="register pipeline images in place (masters, outbox, codex-work); existing rows stay as they are")
    s.add_argument("task")
    s.add_argument("paths", nargs="+", help="files or folders under masters/, outbox/ or codex-work/ of local/steamwoven-ui")
    s.add_argument("--status", choices=PIPELINE_STATUSES, help="status of every new row (default: from the folder and the fit records)")
    s.add_argument("--note", default="")
    s.set_defaults(func=cmd_pipeline)
    s = sub.add_parser("split", help="put the rows of quarantined and closed files into a history file of their own; without --apply only count")
    s.add_argument("--apply", action="store_true", help="split; run it again after a stop")
    s.set_defaults(func=cmd_split)
    s = sub.add_parser("verify", help="every registered file exists and has its hash")
    s.set_defaults(func=cmd_verify)
    return p


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    try:
        return args.func(args)
    except (ValueError, KeyError, OSError) as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
