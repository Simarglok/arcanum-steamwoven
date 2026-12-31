"""ARC-DEV-4431: moves outdated local data into local/trash/ (rules R4, R5, R6 and R8 of docs/workflow/local-data.md).

Dry run by default. --apply renames each listed path to local/trash/<same relative path> and adds one row to
local/trash/MANIFEST.tsv; the image registry then notes the rows of moved images. A rename never copies and never leaves the disk; the sweep deletes nothing (`./arcanum tidy --trash` empties the trash, R10). The end of a
task is the closing of its GitHub issue; a period runs from the later of that and the newest write below the path.
A path stays when it is or holds protected data (ARC-DEV-6941, protected_data.json), is open in a process, named by an open issue, an open workspace or a tracked file, or cannot be
judged. work/<TASK> and pack-out/ are not handled here: `./arcanum tidy --task` removes a task's (T1, which replaced R1). Their folders without a task are only listed.
"""
from __future__ import annotations

from concurrent.futures import ThreadPoolExecutor
import contextlib
import ctypes
from dataclasses import dataclass, field
from datetime import datetime
import errno
import fcntl
import json
import os
from pathlib import Path
import re
import signal
import subprocess
import time
from typing import Callable

from tools.local_dev import folder_names, local_audit, protected_data, tidy
from tools.steamwoven_ui import image_archive

DAY = 86400
UI = "steamwoven-ui"
TRASH = "trash"
MANIFEST = "MANIFEST.tsv"
HEADER = image_archive.TRASH_HEADER
RULE_DAYS = {"R4": 14, "R5": 14, "R6": 14, "R8": 14}
PACK_OUT = "res095/pack-out"
TASK_CODE = re.compile(r"ARC-[A-Z]+-(\d+)(?:-[A-Za-z0-9]+)?")
TASK_FOLDER = re.compile(r"(?:arc-[a-z]+-(\d+)(?:-.*)?|res(\d{4,}))", re.IGNORECASE)
CODES_ARE_ISSUES_SINCE = "2026-11-12"  # an older code is no issue number (docs/workflow/task-naming.md)
# The inventory lists every folder it once saw, the audit rules only class them and the protected list is checked by itself: none reads the data.
NOT_READERS = ("docs/workflow/local-data.md", "tools/local_dev/local_audit_rules.json", "tools/local_dev/protected_data.json")
RENAME_EXCL = 0x4  # <sys/stdio.h> of macOS


class SweepError(Exception):
    pass


@dataclass(frozen=True)
class Issue:
    open: bool
    closed: float
    created: str


@dataclass(frozen=True)
class Item:
    rel: str  # below local/
    rule: str
    issues: tuple[int, ...]
    named: re.Pattern[str]  # how a text names this path
    needles: tuple[str, ...]  # fixed strings, one of which every such text holds


@dataclass
class World:
    """What the checks know about everything outside the folders themselves."""
    issues: dict[int, Issue]
    open_issue_texts: dict[int, str]
    workspaces: tuple[str, ...]  # folder and branch name of every existing worktree
    tracked: Callable[[set[str]], str]  # the lines of tracked files that hold one of the needles
    open_paths: Callable[[], set[str] | None] = tidy.open_paths
    protected: protected_data.ProtectedData = field(default_factory=protected_data.load)  # raises when the list cannot be used


@dataclass(frozen=True)
class Move:
    item: Item
    size: int
    evidence: str


@dataclass
class Plan:
    moves: list[Move] = field(default_factory=list)
    refused: list[tuple[str, str, str]] = field(default_factory=list)  # rel, rule, reason
    unknown: list[str] = field(default_factory=list)
    later: list[tuple[str, str, float]] = field(default_factory=list)  # rel, rule, when its period ends (0: its task is open)

    @property
    def waiting(self) -> int:
        return len(self.later)


# ---- the facts outside the folders --------------------------------------------------------------------------------------

def _run(command: list[str], ok: tuple[int, ...] = (0,), text: str | None = None) -> str:
    try:
        done = subprocess.run(command, capture_output=True, text=True, errors="replace", timeout=180, input=text)
    except (OSError, subprocess.SubprocessError) as error:
        raise SweepError(f"{command[0]}: {type(error).__name__}") from error
    if done.returncode not in ok:
        raise SweepError(f"{' '.join(command[:3])} exit {done.returncode}: {done.stderr.strip()[:200]}")
    return done.stdout


def _issues(state: str, fields: str) -> list[dict]:
    remote = "Simarglok/arcanum-steamwoven"
    try:
        return json.loads(_run(["gh", "issue", "list", "-R", remote, "--state", state, "--limit", "100000", "--json", fields]))
    except ValueError as error:
        raise SweepError(f"gh issue list: {error}") from error


def _worktree_names(root: Path) -> tuple[str, ...]:
    names: list[str] = []
    for block in _run(["git", "-C", str(root), "worktree", "list", "--porcelain"]).split("\n\n")[1:]:  # first: the main checkout
        lines = dict(line.split(" ", 1) for line in block.splitlines() if " " in line)
        path = Path(lines.get("worktree", ""))
        if path.name and path.is_dir():
            names += [path.name, lines.get("branch", "")]
    return tuple(name for name in names if name)


def gather(root: Path, fetch: bool) -> World:
    """GitHub, git and lsof answers; a source that does not answer stops the sweep, it is never taken as "nothing"."""
    if fetch:
        _run(["git", "-C", str(root), "fetch", "-q", "origin", "main"])
    with ThreadPoolExecutor(2) as pool:
        waiting = pool.submit(_issues, "all", "number,state,closedAt,createdAt")
        texts = {i["number"]: "\n".join([i["title"], i["body"] or "", *(c["body"] or "" for c in i["comments"])])
                 for i in _issues("open", "number,title,body,comments")}
        issues = {i["number"]: Issue(i["state"] != "CLOSED", _stamp(i["closedAt"]), i["createdAt"][:10]) for i in waiting.result()}

    def tracked(needles: set[str]) -> str:
        excluded = [f":(exclude){path}" for path in NOT_READERS]
        return _run(["git", "-C", str(root), "grep", "-h", "-I", "-i", "-F", "-f", "-", "origin/main", "--", ".", *excluded],
                    ok=(0, 1), text="\n".join(sorted(needles)) + "\n") if needles else ""

    return World(issues, texts, _worktree_names(root), tracked)


def _stamp(value: str | None) -> float:
    return datetime.fromisoformat(value.replace("Z", "+00:00")).timestamp() if value else 0.0


# ---- candidates -----------------------------------------------------------------------------------------------------------

def _item(rel: str, rule: str, issues: set[int], subject: str) -> Item:
    """`subject` is the folder a text names: archive/<TASK> for a part of it, else the path itself."""
    parent, _, name = subject.rpartition("/")
    if TASK_CODE.fullmatch(name):  # a bare task code is prose about the task; only a path or a quoted name means the folder
        needles = (f"{parent.rpartition('/')[2]}/{name}", f'"{name}"', f"'{name}'")
        # archive/<TASK>/final/ stays, so naming it holds nothing back
        after = r"(?!/final(?:[/\s`\"'),;]|$))" if rule == "R4" else ""
        pattern = rf"{re.escape(needles[0])}(?![\w-]){after}|[\"']{re.escape(name)}[\"']"
    else:
        needles = (name,)
        pattern = rf"(?<![\w-]){re.escape(name)}(?![\w-])"
    return Item(rel, rule, tuple(sorted(issues)), re.compile(pattern, re.IGNORECASE), needles)  # the disk ignores case


def _names(folder: Path) -> list[str]:
    try:
        return sorted(entry.name for entry in folder.iterdir() if entry.name not in local_audit.IGNORED_NAMES)
    except FileNotFoundError:
        return []
    except OSError as error:
        raise SweepError(f"cannot list {folder.name}/: {error.strerror}") from error


def load_registry(local: Path) -> list[dict] | None:
    """The rows of the image archive (tools/steamwoven_ui/image_archive.py, its only writer); None: not readable."""
    try:
        with (local / UI / "archive/registry.jsonl").open(encoding="utf-8") as lines:
            rows = [json.loads(line) for line in lines if line.strip()]
        for row in rows:
            row["task"], row["file"], row["status"], row["sha256"]
        return rows
    except (OSError, ValueError, KeyError, TypeError):
        return None


def candidates(local: Path, rules: local_audit.Rules, registry: list[dict] | None, known: dict[int, Issue]) -> tuple[list[Item], list[str]]:
    """Every path the rules can name, and the ones whose task nobody can tell."""
    items: list[Item] = []
    unknown: list[str] = []
    for name in _names(local):
        found = TASK_FOLDER.fullmatch(name)
        kind = local_audit.classify(name, rules.local)[0]
        if found and kind not in ("in use", "keep") and (local / name).is_dir():
            items.append(_item(name, "R8", {int(found[1] or found[2])}, name))
    for folder, rule in (("archive", "R4"), ("composites", "R5")):
        for name in _names(local / UI / folder):
            rel = f"{UI}/{folder}/{name}"
            found = TASK_CODE.fullmatch(name)
            if not found:
                if (local / rel).is_dir():
                    unknown.append(rel)
                continue
            issues = {int(found[1])}
            if rule == "R5" or (local / rel).is_symlink() or not (local / rel).is_dir():
                items.append(_item(rel, rule, issues, rel))
                continue
            items += [_item(f"{rel}/{part}", rule, issues, rel) for part in _names(local / rel) if part.lower() != "final"]
    owners: dict[str, set[int]] = {}
    for row in registry or ():
        found = TASK_CODE.fullmatch(row["task"])
        if row.get("location") == "pipeline" and found:
            folder, _, below = row["file"].partition("/")
            if folder in folder_names.BATCHES:  # one batch has the same name in all three
                owners.setdefault(below.split("/")[0].casefold(), set()).add(int(found[1]))
    for folder in folder_names.BATCHES:
        for name in _names(local / UI / folder):
            rel = f"{UI}/{folder}/{name}"
            mine, others = folder_names.owners(name, known)
            if mine := mine | owners.get(name.casefold(), set()):
                items.append(_item(rel, "R6", mine | {number for number in others if known[number].open}, rel))
            else:
                unknown.append(rel)
    for folder in (f"{UI}/work", PACK_OUT):  # nothing of these is moved here: `tidy --task` clears a task's, and only this list shows the others
        for name in _names(local / folder):
            if (local / folder / name).is_dir() and name not in folder_names.STANDING and not folder_names.owners(name, known)[0]:
                unknown.append(f"{folder}/{name}")
    return items, unknown


def only_accepted_copies(local: Path, registry: list[dict] | None) -> set[str]:
    """Files marked `final` that have no copy in a final/ folder: moving one would take the owner record (R3)."""
    rows = [row for row in registry or () if row["status"] == "final"]
    archive = local / UI / "archive"
    kept = {(row["task"], row["sha256"]) for row in rows if row.get("location") != "pipeline"
            and row["file"].casefold().startswith("final/") and (archive / row["task"] / row["file"]).is_file()}
    return {(f"{UI}/{row['file']}" if row.get("location") == "pipeline" else f"{UI}/archive/{row['task']}/{row['file']}").casefold()
            for row in rows if row.get("location") == "pipeline" or (row["task"], row["sha256"]) not in kept}


# ---- the checks ------------------------------------------------------------------------------------------------------------

def _ancestors(paths: set[str]) -> set[str]:
    found: set[str] = set()
    for path in paths:
        path = path.casefold()  # the disk ignores case
        while path and path not in found:
            found.add(path)
            path = path.rpartition("/")[0]
    return found


def _plain(local: Path, rel: str) -> bool:
    """Every step from local/ down is a real entry, no link."""
    path = local
    if path.is_symlink():
        return False
    for part in rel.split("/"):
        path = path / part
        if path.is_symlink() or not path.exists():
            return False
    return True


def _closed(item: Item, world: World) -> tuple[str, float]:
    """(why the task is not known to be over, when the last of its issues closed)."""
    last = 0.0
    for number in item.issues:
        issue = world.issues.get(number)
        if issue is None or issue.created < CODES_ARE_ISSUES_SINCE:
            return "unknown", 0.0
        if issue.open or not issue.closed:
            return "open", 0.0
        last = max(last, issue.closed)
    return "", last


def named_by(item: Item, world: World, tracked: str, workspaces: bool = True) -> str:
    """Who still names the path: an open issue, an open workspace (when asked) or a tracked file; '' when nobody does."""
    for number, text in world.open_issue_texts.items():
        if item.named.search(text):
            return f"open issue #{number} names it"
    for name in world.workspaces if workspaces else ():
        if item.named.search(name) or any(re.search(rf"(?<!\d){number}(?!\d)", name) for number in item.issues):
            return f"open workspace {name}"
    return "a tracked file on origin/main names it" if item.named.search(tracked) else ""


def _refusal(item: Item, local: Path, world: World, tracked: str, accepted: set[str], registry: bool) -> str:
    if not _plain(local, item.rel):
        return "a link is on the way or the path itself is one"
    if held := world.protected.reasons(local, item.rel):
        return "; ".join(held)
    if item.rel.startswith(UI + "/") and not registry:
        return "the image registry cannot be read"
    if named := named_by(item, world, tracked):
        return named
    for path in accepted:
        if (path + "/").startswith(item.rel.casefold() + "/"):
            return "holds the only copy of an image marked final (R3)"
    if item.rule == "R5" and not tidy._archive_holds_image(local.parent, local / UI / "archive" / item.rel.rpartition("/")[2], local / item.rel):
        return "archive/<TASK>/ holds no image: the archive copy is the record (R5)"
    return ""


def make_plan(main: Path, rules: local_audit.Rules, world: World, now: float, only: Callable[[Item], bool] | None = None) -> Plan:
    """What the rules let go; with `only`, of the paths it picks (`./arcanum tidy --task` asks for one task's)."""
    local = main / "local"
    plan = Plan()
    if local.is_symlink():
        raise SweepError("local/ is a link")
    registry = load_registry(local)
    items, unknown = candidates(local, rules, registry, world.issues)
    if only is None:
        plan.unknown = unknown
    else:
        items = [item for item in items if only(item)]
    over: list[tuple[Item, float]] = []
    for item in items:
        state, closed = _closed(item, world)
        if state == "unknown":
            plan.unknown.append(item.rel)
        elif state == "open" or now - closed < RULE_DAYS[item.rule] * DAY:
            plan.later.append((item.rel, item.rule, closed and closed + RULE_DAYS[item.rule] * DAY))
        else:
            over.append((item, closed))
    tracked = world.tracked({needle for item, _ in over for needle in item.needles})
    accepted = only_accepted_copies(local, registry)
    free = []
    for item, closed in over:
        reason = _refusal(item, local, world, tracked, accepted, registry is not None)
        if reason:
            plan.refused.append((item.rel, item.rule, reason))
        else:
            free.append((item, closed))
    with ThreadPoolExecutor(local_audit.WORKERS) as pool:
        usages = list(pool.map(lambda entry: local_audit.measure(local / entry[0].rel, now), free))
    held = world.open_paths()  # last, so it is as fresh as the answer can be
    if held is None:
        raise SweepError("lsof cannot say which files are open")
    busy = _ancestors(held)
    for (item, closed), usage in zip(free, usages):
        if usage.unreadable:
            plan.refused.append((item.rel, item.rule, "not every file in it can be read"))
        elif str(local / item.rel).casefold() in busy:
            plan.refused.append((item.rel, item.rule, "a process has it open"))
        elif now - usage.last_write < RULE_DAYS[item.rule] * DAY:
            plan.later.append((item.rel, item.rule, usage.last_write + RULE_DAYS[item.rule] * DAY))
        else:
            numbers = ", ".join(f"#{number}" for number in item.issues)
            day = time.strftime("%Y-%m-%d", time.localtime(closed))
            plan.moves.append(Move(item, usage.size, f"{numbers} closed {day}; no reader found"))
    return plan


# ---- the moves -------------------------------------------------------------------------------------------------------------

def _target(local: Path, rel: str) -> Path:
    """A free path below local/trash/, its parent made; an earlier move of the same path keeps its place."""
    parent = local
    for part in [TRASH, *rel.split("/")[:-1]]:
        parent = parent / part
        if parent.is_symlink():
            raise SweepError(f"local/{parent.relative_to(local).as_posix()} is a link")
        parent.mkdir(exist_ok=True)
    name = rel.rpartition("/")[2]
    target, count = parent / name, 1
    while os.path.lexists(target):
        count += 1
        target = parent / f"{name}~{count}"
    return target


def _rename(source: Path, target: Path) -> None:
    """A rename that never replaces an existing path and never leaves the disk (macOS renamex_np)."""
    call = getattr(ctypes.CDLL(None, use_errno=True), "renamex_np", None)
    if call is None:
        raise OSError(errno.ENOTSUP, "no exclusive rename on this system")
    call.argtypes, call.restype = (ctypes.c_char_p, ctypes.c_char_p, ctypes.c_uint), ctypes.c_int
    if call(os.fsencode(source), os.fsencode(target), RENAME_EXCL) != 0:
        code = ctypes.get_errno()
        raise OSError(code, os.strerror(code))


@contextlib.contextmanager
def _uninterrupted():
    """Ctrl-C and a stop request wait until a move has its row."""
    before = signal.pthread_sigmask(signal.SIG_BLOCK, {signal.SIGINT, signal.SIGTERM})
    try:
        yield
    finally:
        signal.pthread_sigmask(signal.SIG_SETMASK, before)


def _add_row(manifest: int, row: str) -> None:
    data = row.encode("utf-8", "surrogateescape")
    if os.write(manifest, data) != len(data):
        raise OSError(errno.ENOSPC, "short write")
    os.fsync(manifest)


def _undo(manifest: int, length: int, row: str, source: Path, target: Path, rel: str, to: str) -> str:
    """After a failed row: the path goes back and the row goes away; a path made anew at the old place keeps both."""
    try:
        _rename(target, source)
    except OSError as error:
        try:
            os.ftruncate(manifest, length)
            _add_row(manifest, row)
        except OSError:
            pass  # the message names the place
        return f"local/{rel} could not go back ({error.strerror}) and is at local/{to}"
    try:
        os.ftruncate(manifest, length)
    except OSError:
        return f"local/{rel} is back in place, but its row may still be in the manifest"
    return f"local/{rel} is back in place"


def _cell(value: str) -> str:
    return re.sub(r"[\t\r\n]", " ", value)


def apply_moves(main: Path, plan: Plan, world: World, now: float) -> tuple[list[str], int]:
    """Renames each planned path; returns the report lines and how many moves failed."""
    local = main / "local"
    trash = local / TRASH
    if not plan.moves:
        return [], 0
    if trash.is_symlink() or (trash / MANIFEST).is_symlink():
        raise SweepError("local/trash or its manifest is a link")
    trash.mkdir(exist_ok=True)
    lines, failed = [], 0
    manifest = os.open(trash / MANIFEST, os.O_RDWR | os.O_CREAT | os.O_APPEND | os.O_NOFOLLOW, 0o644)
    try:
        try:
            fcntl.flock(manifest, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as error:
            raise SweepError("another sweep is running") from error
        length = os.fstat(manifest).st_size
        if length == 0:
            _add_row(manifest, HEADER)
        elif os.pread(manifest, len(HEADER), 0) != HEADER.encode() or os.pread(manifest, 1, length - 1) != b"\n":
            raise SweepError(f"local/trash/{MANIFEST} has another header or a cut last row")
        for move in plan.moves:
            rel = move.item.rel
            source = local / rel
            usage = local_audit.measure(source, now)
            held = world.open_paths()  # after the slow measurement and for every move: the state may have changed
            if held is None:
                raise SweepError("lsof cannot say which files are open; the moves so far are in the manifest")
            if (not _plain(local, rel) or usage.unreadable or str(source).casefold() in _ancestors(held)
                    or now - usage.last_write < RULE_DAYS[move.item.rule] * DAY):
                lines.append(f"kept local/{rel}: changed or opened just before the move")
                continue
            if protected := world.protected.reasons(local, rel):
                lines.append(f"kept local/{rel}: {'; '.join(protected)}")
                continue
            with _uninterrupted():
                try:
                    target = _target(local, rel)
                    _rename(source, target)
                except (OSError, SweepError) as error:
                    failed += 1
                    lines.append(f"FAILED local/{rel}: {getattr(error, 'strerror', None) or error}")
                    continue
                to = target.relative_to(local).as_posix()
                day = time.strftime("%Y-%m-%d", time.localtime(now))
                row = "\t".join(map(_cell, [f"local/{rel}", f"local/{to}", str(usage.size), move.item.rule, move.evidence, day])) + "\n"
                length = os.fstat(manifest).st_size
                try:
                    _add_row(manifest, row)
                except OSError as error:
                    raise SweepError(f"the manifest cannot be written ({error.strerror}); {_undo(manifest, length, row, source, target, rel, to)}") from error
                lines.append(f"moved local/{rel} -> local/{to}")
    except OSError as error:
        raise SweepError(f"local/trash/{MANIFEST}: {error.strerror}") from error
    finally:
        os.close(manifest)
    return lines, failed


def _before_moves(local: Path) -> image_archive.BeforeMoves:
    if load_registry(local) is None:
        return image_archive.BeforeMoves()
    try:
        return image_archive.before_moves(image_archive.Registry(local / UI / "archive"))
    except (OSError, ValueError):  # a manifest that is no evidence: apply_moves refuses it with its own message
        return image_archive.BeforeMoves()


def _note_images(local: Path, before: image_archive.BeforeMoves) -> str:
    """Has the image registry note which of its files the manifest says are in the trash; returns why it could not."""
    if load_registry(local) is None:
        return ""  # no archive, or an unreadable one: then no kit path moved
    try:
        archive = local / UI / "archive"
        if image_archive.note_quarantined(image_archive.Registry(archive), before) == (0, 0):
            return ""  # nothing to write: the registry and its lock stay untouched
        with image_archive.writing(archive) as registry:
            image_archive.note_quarantined(registry, before)
    except (OSError, ValueError, KeyError, TypeError) as error:
        return f"FAILED to note the moved images ({type(error).__name__}): run tools/steamwoven_ui/image_archive.py quarantine"
    return ""


def move(main: Path, plan: Plan, world: World, now: float) -> tuple[list[str], int]:
    """The moves of the plan and the registry's notes on the moved images: (report lines, how many steps failed)."""
    before = _before_moves(main / "local")
    try:
        lines, failed = apply_moves(main, plan, world, now)
    except SweepError as error:
        problem = _note_images(main / "local", before)  # the moves before the stop count too
        raise SweepError(f"{error}; {problem}" if problem else str(error)) from error
    problem = _note_images(main / "local", before)
    return (lines + [problem], failed + 1) if problem else (lines, failed)


def sweep(main: Path, rules: local_audit.Rules, world: World, now: float, apply: bool) -> tuple[int, list[str]]:
    main = main.resolve()
    plan = make_plan(main, rules, world, now)
    lines = [f"{move.size / 1e6:10.1f} MB  {move.item.rule}  local/{move.item.rel}  ({move.evidence})" for move in plan.moves]
    lines += [f"REFUSED  {rule}  local/{rel}: {reason}" for rel, rule, reason in plan.refused]
    lines += [f"no known task, left for the owner: local/{rel}" for rel in plan.unknown]
    total = sum(move.size for move in plan.moves) / 1e9
    summary = f"LOCAL-SWEEP {len(plan.moves)} moves, {total:.2f} GB; {len(plan.refused)} refused, {plan.waiting} not due, {len(plan.unknown)} without a known task"
    if not apply:
        return 0, lines + [summary + " (dry run: nothing was moved; --apply moves into local/trash/)"]
    moved, failed = move(main, plan, world, now)
    done = sum(line.startswith("moved ") for line in moved)
    broken = sum(line.startswith("FAILED local/") for line in moved)
    return (1 if failed else 0), lines + moved + [f"{summary}; moved {done}, failed {broken}; nothing was deleted"]
