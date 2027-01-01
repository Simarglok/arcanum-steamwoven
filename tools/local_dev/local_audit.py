"""ARC-DEV-4430: the read-only inventory of the untracked project data (docs/workflow/local-data.md).

Prints one table row for every top-level entry of the main checkout's local/ and local/steamwoven-ui/ and for the places
outside the checkout the rules file names: size on disk, bytes of files written in the last 30 days, last write and the
class from local_audit_rules.json. Reads directory entries and file metadata only; it opens no file of the audited
folders and never writes, moves or deletes. A folder that cannot be read is counted in its row, never skipped silently.
"""
from __future__ import annotations

from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from fnmatch import fnmatchcase
import json
import os
from pathlib import Path
import stat
import time

RULES_PATH = Path(__file__).with_name("local_audit_rules.json")
CLASSES = ("in use", "keep", "legacy")
UNCLASSIFIED = "unclassified"
RECENT_DAYS = 30
SPLIT = "steamwoven-ui"  # the one folder of local/ with its own table
IGNORED_NAMES = {".DS_Store"}
OUTSIDE_TITLE = "Outside the checkout (a parent row includes its listed sub-folders)"
NOTES = ("size as du: allocated blocks; APFS clones count in full in every copy, so deleting a folder can free less",
         "read-only report: nothing was written, moved or deleted")
WORKERS = 4  # directory scans at once: metadata reads only, few enough to leave the disk to a running game


class AuditError(Exception):
    pass


@dataclass(frozen=True)
class Rule:
    pattern: str
    kind: str
    why: str


@dataclass(frozen=True)
class Rules:
    local: tuple[Rule, ...]
    outside: tuple[Rule, ...]
    outside_places: tuple[str, ...]


@dataclass(frozen=True)
class Usage:
    size: int
    recent: int
    last_write: float
    unreadable: int


@dataclass(frozen=True)
class Row:
    name: str
    usage: Usage
    kind: str
    why: str
    path: Path = Path()


def load_rules(path: Path = RULES_PATH) -> Rules:
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        parts = {}
        for part in ("local", "outside"):
            parts[part] = tuple(Rule(item["pattern"], item["class"], item["why"]) for item in data[part])
        places = tuple(data["outside_places"])
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise AuditError(f"rules file {path.name}: {type(error).__name__}: {error}") from error
    for rule in parts["local"] + parts["outside"]:
        if not all(isinstance(value, str) and value for value in (rule.pattern, rule.kind, rule.why)):
            raise AuditError(f"rules file {path.name}: a rule needs a pattern, a class and a why: {rule}")
        if rule.kind not in CLASSES:
            raise AuditError(f"rules file {path.name}: {rule.pattern}: class {rule.kind!r} is none of {', '.join(CLASSES)}")
    for place in places:
        if not isinstance(place, str) or not place.startswith("~/") or ".." in place.split("/"):
            raise AuditError(f"rules file {path.name}: an outside place must start with ~/: {place!r}")
    return Rules(parts["local"], parts["outside"], places)


def classify(name: str, rules: tuple[Rule, ...]) -> tuple[str, str]:
    for rule in rules:
        if fnmatchcase(name, rule.pattern):
            return rule.kind, rule.why
    return UNCLASSIFIED, "no rule in local_audit_rules.json"


def measure(path: Path, now: float) -> Usage:
    """Disk use as du counts it (allocated blocks, a hard link once). Follows a link given as the path, none below it."""
    since = now - RECENT_DAYS * 86400
    until = now + 86400  # a file written while the audit runs counts; a date in the future is no growth
    size = recent = unreadable = 0
    last = 0.0
    seen: set[tuple[int, int]] = set()
    try:
        top = os.stat(path)
    except OSError:
        return Usage(0, 0, 0.0, 1)
    if not stat.S_ISDIR(top.st_mode):
        used = top.st_blocks * 512
        return Usage(used, used if since <= top.st_mtime <= until else 0, top.st_mtime, 0)
    pending = [str(path)]
    while pending:
        try:
            with os.scandir(pending.pop()) as found:
                entries = list(found)
        except OSError:
            unreadable += 1
            continue
        for entry in entries:
            try:
                if entry.is_dir(follow_symlinks=False):
                    pending.append(entry.path)
                    continue
                info = entry.stat(follow_symlinks=False)
            except FileNotFoundError:
                continue  # removed by its owner while the audit runs
            except OSError:
                unreadable += 1
                continue
            if info.st_nlink > 1:
                if (info.st_dev, info.st_ino) in seen:
                    continue
                seen.add((info.st_dev, info.st_ino))
            used = info.st_blocks * 512
            size += used
            if since <= info.st_mtime <= until:
                recent += used
            if entry.name not in IGNORED_NAMES:
                last = max(last, info.st_mtime)
    return Usage(size, recent, last or top.st_mtime, unreadable)


def _entries(folder: Path) -> list[Path]:
    """The top-level entries of a folder; a missing folder is a normal state and has none."""
    try:
        return sorted(entry for entry in folder.iterdir() if entry.name not in IGNORED_NAMES)
    except FileNotFoundError:
        return []
    except OSError as error:
        raise AuditError(f"cannot list {folder.name}/: {error.strerror}") from error


def _outside(home: Path, places: tuple[str, ...]) -> list[tuple[str, Path]]:
    found: dict[str, Path] = {}
    for place in places:
        for path in home.glob(place[2:]):
            found["~/" + path.relative_to(home).as_posix()] = path
        if _closed(home, place[2:]):  # glob shows a place it may not look at as missing
            found.setdefault(place, home / place[2:])
    return sorted(found.items())


def _closed(home: Path, place: str) -> bool:
    """Whether macOS or the file modes hide if the place exists. A missing place is not closed."""
    path = home
    try:
        for part in place.split("/"):
            if any(sign in part for sign in "*?["):
                with os.scandir(path):
                    return False
            path = path / part
            os.stat(path)
    except (FileNotFoundError, NotADirectoryError):
        return False
    except OSError:
        return True
    return False


def audit(main: Path, home: Path, rules: Rules, now: float) -> tuple[list[Row], list[Row] | None, list[Row]]:
    """The rows of local/, of local/steamwoven-ui/ (None: it cannot be listed) and of the outside places."""
    local = main / "local"
    try:
        split = [(path.name, path) for path in _entries(local / SPLIT)]
    except AuditError:  # keep the other tables; its row in local/ is marked unreadable
        split = None
    groups = [
        ([(path.name, path) for path in _entries(local)], rules.local, ""),
        (split or [], rules.local, SPLIT + "/"),
        (_outside(home, rules.outside_places), rules.outside, ""),
    ]
    result = _measure_groups(groups, now)
    return result[0], None if split is None else result[1], result[2]


def _measure_groups(groups: list[tuple[list[tuple[str, Path]], tuple[Rule, ...], str]], now: float) -> list[list[Row]]:
    result = []
    with ThreadPoolExecutor(WORKERS) as pool:
        waiting = [[(name, path, pool.submit(measure, path, now)) for name, path in items] for items, _, _ in groups]
        for (_, group_rules, prefix), items in zip(groups, waiting):
            rows = []
            for name, path, usage in items:
                kind, why = classify(prefix + name, group_rules)
                rows.append(Row(name + (" (link)" if path.is_symlink() else ""), usage.result(), kind, why, path))
            result.append(rows)
    return result


def _gb(value: int) -> str:
    return f"{value / 1e9:.2f}"


def _real(value: int | None) -> str:
    return "unknown" if value is None else _gb(value)


def _table(title: str, rows: list[Row] | None, total: bool, real: dict[Path, int | None] | None = None) -> list[str]:
    """With `real`, one column more: what deleting the folder would free; a row that is not in it was not asked."""
    lines = [f"## {title}", ""]
    if rows is None:
        return lines + ["WARNING: this folder cannot be listed; its entries are missing here", ""]
    if not rows:
        return lines + ["nothing here", ""]
    extra = "" if real is None else " Deleting frees, GB |"
    lines += [f"| Folder | Size as du, GB |{extra} 30 d, GB | Last write | Class | Why |", "| --- | --- | --- | --- | --- | --- |" + (" --- |" if extra else "")]
    for row in rows:
        used = row.usage
        why = row.why + (f"; {used.unreadable} unreadable, size incomplete" if used.unreadable else "")
        day = time.strftime("%Y-%m-%d", time.localtime(used.last_write)) if used.last_write else "unknown"
        name = row.name.replace("|", "\\|")
        closed = used.unreadable and not used.size  # nothing could be read: 0.00 would be a false size
        size, recent = ("unreadable",) * 2 if closed else (_gb(used.size), _gb(used.recent))
        free = "" if real is None else f" {'unreadable' if closed else _real(real[row.path]) if row.path in real else 'only a link' if row.path.is_symlink() else 'not asked'} |"
        lines.append(f"| `{name}` | {size} |{free} {recent} | {day} | {row.kind} | {why} |")
    if total:
        lines.append(f"| total | {_gb(sum(r.usage.size for r in rows))} |{' |' if extra else ''} {_gb(sum(r.usage.recent for r in rows))} | | | |")
    return lines + [""]


def report(main: Path, home: Path, rules: Rules, now: float) -> list[str]:
    return tables(audit(main, home, rules, now)) + list(NOTES)


def tables(rows: tuple[list[Row], list[Row] | None, list[Row]], real: dict[Path, int | None] | None = None) -> list[str]:
    local, split, outside = rows
    lines = _table("local/", local, True, real) + _table(f"local/{SPLIT}/", split, True, real)
    lines += _table(OUTSIDE_TITLE, outside, False, real)
    unknown = [r.name for r in local if r.kind == UNCLASSIFIED]
    unknown += [f"{SPLIT}/{r.name}" for r in split or () if r.kind == UNCLASSIFIED]
    unknown += [r.name for r in outside if r.kind == UNCLASSIFIED]
    lines.append(f"unclassified: {len(unknown)}" + (f" ({', '.join(unknown)})" if unknown else ""))
    return lines


def outside_report(home: Path, rules: Rules, now: float) -> list[str]:
    """ARC-DEV-4435: the monthly report of rule R9, the places outside the checkout alone."""
    rows = _measure_groups([(_outside(home, rules.outside_places), rules.outside, "")], now)[0]
    return _table(OUTSIDE_TITLE, rows, False) + list(NOTES)
