"""ARC-DEV-6953: the real size of the working data and its weekly report (docs/workflow/local-data.md#weekly-report-arc-dev-6953).

`./arcanum local-audit --real` prints the inventory with what deleting each folder would free. `--weekly`, which `./arcanum daily`
runs, also compares it with the last report, estimates what the retention rules let go and warns when the disk is short. It removes
and moves nothing; the weekly report writes only its own two files into local/data-report/. The estimates read no picture: they are
upper bounds, and the clean-up commands themselves decide.
"""
from __future__ import annotations

from collections.abc import Callable, Iterable
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, field
from datetime import date
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import time

from tools.local_dev import disk_blocks, folder_names, local_audit, local_sweep, protected_data, task_cleanup, tidy, trash_cleanup

FOLDER = "data-report"  # below local/
VERSION = 1
EVERY_DAYS = 7
CHANGES = 5
FREE_LIMIT = 80 * 10 ** 9
NAMED = 15  # folders a printed report names for each command; the saved one names all
HOMES = ("~/.claude", "~/.codex")  # the owner's own tools: their sizes only, no file of them is opened
SNAPSHOT = re.compile(r"^com\.apple\.TimeMachine\.(\d{4}-\d\d-\d\d)-\d{6}", re.MULTILINE)
NOT_SEEN = ("not seen: blocks shared in part: a clone that was changed later counts as shared whole, or as not shared at all when its beginning was changed, so "
            "a number can be too small or too large; local Time Machine snapshots hold deleted space until they "
            "expire; hard links and clones outside these folders count as outside")
NO_TASK = "ARC-DEV-0000"  # no such issue: a folder that names no task has no archive folder either
Real = dict[Path, int | None]


class ReportError(Exception):
    pass


# ---- the numbers ---------------------------------------------------------------------------------------------------------------

@dataclass
class Facts:
    """Everything the report measured."""
    rows: tuple[list[local_audit.Row], list[local_audit.Row] | None, list[local_audit.Row]]
    blocks: disk_blocks.Scan
    real: Real
    free: int
    homes: dict[str, int | None]
    snapshots: list[str] | None  # their days, the oldest first
    git: dict[str, int] | None


def _answer(command: list[str]) -> str | None:
    try:
        done = subprocess.run(command, capture_output=True, text=True, errors="replace", timeout=120, env={**os.environ, "LC_ALL": "C"})
    except (OSError, subprocess.SubprocessError):
        return None
    return done.stdout if done.returncode == 0 else None


def snapshots() -> list[str] | None:
    """The days of the local Time Machine snapshots; None when nobody can say."""
    text = _answer(["tmutil", "listlocalsnapshots", "/"])
    return None if text is None else sorted(SNAPSHOT.findall(text))


def git_numbers(main: Path) -> dict[str, int] | None:
    """The local branches, those of them that are merged into origin/main, and the loose objects."""
    branches = _answer(["git", "-C", str(main), "for-each-ref", "--format=%(refname)", "refs/heads"])
    merged = _answer(["git", "-C", str(main), "for-each-ref", "--format=%(refname)", "--merged", "origin/main", "refs/heads"])
    objects = _answer(["git", "-C", str(main), "count-objects", "-v"])
    if branches is None or merged is None or objects is None:
        return None
    try:
        counted = dict(line.split(": ", 1) for line in objects.splitlines())
        return {"branches": len(branches.splitlines()), "merged": len(merged.splitlines()),
                "loose": int(counted["count"]), "loose_bytes": int(counted["size"]) * 1024}
    except (ValueError, KeyError):
        return None


def _rows(facts_rows: tuple[list[local_audit.Row], list[local_audit.Row] | None, list[local_audit.Row]]) -> Iterable[tuple[str, local_audit.Row]]:
    """Every row with its name in the saved numbers."""
    local, split, outside = facts_rows
    yield from ((f"local/{row.path.name}", row) for row in local)
    yield from ((f"local/{local_audit.SPLIT}/{row.path.name}", row) for row in split or ())
    yield from ((row.name.removesuffix(" (link)"), row) for row in outside)


def _closed(usage: local_audit.Usage) -> bool:
    return bool(usage.unreadable and not usage.size)


def measure(main: Path, home: Path, rules: local_audit.Rules, now: float) -> Facts:
    rows = local_audit.audit(main, home, rules, now)
    asked = [row.path for name, row in _rows(rows) if not any(name == place or name.startswith(place + "/") for place in HOMES)]
    blocks = disk_blocks.scan(asked)
    alone = [path for path in asked if not path.is_symlink()]  # deleting a link frees nothing of its target
    answers = disk_blocks.freed(blocks, {path: [path] for path in alone})
    homes = {}
    for place in HOMES:
        usage = local_audit.measure(home / place[2:], now) if (home / place[2:]).exists() else local_audit.Usage(0, 0, 0.0, 0)
        homes[place] = None if _closed(usage) else usage.size
    return Facts(rows, blocks, answers, shutil.disk_usage(main).free, homes, snapshots(), git_numbers(main))


def _gb(value: int | None) -> str:
    return "unknown" if value is None else f"{value / 1e9:.2f} GB"


def summary(facts: Facts) -> list[str]:
    days, git = facts.snapshots, facts.git
    notes = [f"{count} {what}" for count, what in ((facts.blocks.unclear, "files did not show their blocks and count as not shared"),
                                                   (facts.blocks.unreadable, "files or folders could not be read")) if count]
    return [
        f"free on the disk: {_gb(facts.free)}",
        f"the folders of the tables, without {' and '.join(HOMES)}, take {_gb(disk_blocks.taken(facts.blocks))}, shared blocks counted once" + "".join(f"; {note}" for note in notes),
        "; ".join(f"{place} {_gb(size)}" for place, size in facts.homes.items()) + " (as du)",
        "local Time Machine snapshots: " + ("unknown" if days is None else f"{len(days)}, the oldest of {days[0]}: deleted space comes back when they expire" if days else "none"),
        "git: unknown" if git is None else
        f"git: {git['merged']} of {git['branches']} local branches are merged into origin/main; {git['loose']} loose objects, {_gb(git['loose_bytes'])}",
    ]


def real_report(facts: Facts) -> list[str]:
    """`local-audit --real`."""
    return [*local_audit.tables(facts.rows, facts.real), *summary(facts), NOT_SEEN, local_audit.NOTES[1]]


# ---- what the rules would let go --------------------------------------------------------------------------------------------------

@dataclass
class Offer:
    """What one clean-up command may let go; `problem` says why nobody can tell."""
    command: str
    note: str
    names: dict[str, list[Path]] = field(default_factory=dict)  # the folders, from local/ on, with what goes of each
    problem: str = ""


def _sweep_offer(main: Path, rules: local_audit.Rules, world: local_sweep.World, now: float) -> Offer:
    moves = local_sweep.make_plan(main, rules, world, now).moves
    return Offer("./arcanum local-sweep", "moves to the trash, which gives the space back 14 days later",
                 {f"local/{move.item.rel}": [main / "local" / move.item.rel] for move in moves})


def _tasks_offer(main: Path, world: local_sweep.World, now: float) -> Offer:
    """The folders of closed tasks that `tidy --task` would not refuse whole. Which files of them stay, only their content tells."""
    offer = Offer("./arcanum tidy --task TASK", "at most: files whose content is nowhere else stay")
    search = task_cleanup.Search(main, NO_TASK, world, Path(), Path(), now)  # for its registry; the task is set for each folder
    folders = []
    for parent in (f"{local_sweep.UI}/work", *(f"{local_sweep.UI}/{name}" for name in task_cleanup.BATCHES), task_cleanup.PACK_OUT):
        for name in local_sweep._names(search.local / parent):
            mine, others = task_cleanup.owners(name, world.issues)
            if parent.rpartition("/")[2] in task_cleanup.BATCHES:
                mine = mine | search.batch_owners.get(name.casefold(), set())
            if mine and not any(number not in world.issues or world.issues[number].open for number in mine | others):
                folders.append((f"{parent}/{name}", tuple(sorted(mine | others))))
    tracked = world.tracked({needle for rel, issues in folders for needle in task_cleanup._item(rel, issues).needles})
    for rel, issues in folders:
        search.task = folder_names.task_code(rel.rpartition("/")[2]) or NO_TASK
        if not task_cleanup._whole(search, rel, issues, tracked, read=False):
            offer.names[f"local/{rel}"] = [search.local / rel]
    return offer


def _trash_offer(main: Path, now: float) -> Offer:
    """The files whose time in the trash is over. Whether the image registry knows one, only its content tells."""
    offer = Offer("./arcanum tidy --trash", "at most: files the image registry does not know stay")
    local = main / "local"
    trash = trash_cleanup.Trash(local, Path(), now, lambda: None)
    if local.is_symlink() or trash.root.is_symlink() or not trash.root.is_dir():
        return offer
    rows, today, names = trash_cleanup.read_rows(trash.root / trash_cleanup.MANIFEST), date.fromtimestamp(now), offer.names
    for path in tidy._walk_files(trash.root):
        rel = path.relative_to(trash.root).as_posix()
        covering = trash_cleanup._covering(rel, rows)
        if (not covering or (due := max(row.due for row in covering)) > today or trash._came_later(path, due) or trash._protected(rel, covering)
                or task_cleanup._stamp(path) is None):
            continue
        names.setdefault(f"local/{trash_cleanup.TRASH}/{max((row.to for row in covering), key=len)}", []).append(path)
    return offer


def offers(main: Path, rules: local_audit.Rules, now: float, gather: Callable[[Path, bool], local_sweep.World] = local_sweep.gather) -> list[Offer]:
    """One offer for each command; a source that does not answer is the problem of its offers, never a zero."""
    errors = (local_sweep.SweepError, local_audit.AuditError, tidy.TidyError, protected_data.ProtectedDataError, OSError)
    found: list[Offer] = []
    world: local_sweep.World | str
    try:
        world = gather(main, False)
    except errors as error:
        world = str(error)

    def known() -> local_sweep.World:
        if isinstance(world, str):
            raise local_sweep.SweepError(world)
        return world

    for command, ask in (("./arcanum local-sweep", lambda: _sweep_offer(main, rules, known(), now)),
                         ("./arcanum tidy --task TASK", lambda: _tasks_offer(main, known(), now)),
                         ("./arcanum tidy --trash", lambda: _trash_offer(main, now))):
        try:
            found.append(ask())
        except errors as error:
            found.append(Offer(command, "", problem=str(error)))
    return found


def offer_lines(found: list[Offer], blocks: disk_blocks.Scan, named: int | None) -> list[str]:
    """The sizes of the offers and, the largest first, up to `named` folders of each (None: all)."""
    sets: dict[tuple[str, str], list[Path]] = {("", ""): []}  # everything, one command, one folder of it
    for offer in found:
        whole = sets[offer.command, ""] = [path for paths in offer.names.values() for path in paths]
        sets["", ""] += whole
        sets |= {(offer.command, name): paths for name, paths in offer.names.items()}
    sizes = disk_blocks.freed(blocks, sets)
    lines = []
    for offer in found:
        if offer.problem:
            lines.append(f"{offer.command}: unknown, {offer.problem}")
            continue
        lines.append(f"{offer.command}: {_gb(sizes[offer.command, ''])} in {len(offer.names)} places ({offer.note})")
        order = sorted(offer.names, key=lambda name: (-(sizes[offer.command, name] or 0), name))[:named]
        lines += [f"    {_gb(sizes[offer.command, name])}  {name}" for name in order]
        if order and len(offer.names) > len(order):
            lines.append(f"    and {len(offer.names) - len(order)} more")
    missing = ", without the unknown ones" if any(offer.problem for offer in found) else ""
    lines.append(f"all of them together: {_gb(sizes['', ''])}{missing}; not counted: ./arcanum tidy --kit-copies, ./arcanum clean, hd_pack.py backups prune")
    return lines


# ---- the last report ---------------------------------------------------------------------------------------------------------------

def numbers(facts: Facts, day: date) -> dict:
    """What the next report compares with. Names from local/ or ~ on, no path of this machine."""
    return {"version": VERSION, "day": day.isoformat(), "free": facts.free, "taken": disk_blocks.taken(facts.blocks), "homes": facts.homes,
            "snapshots": facts.snapshots, "git": facts.git,
            "rows": {name: [None if _closed(row.usage) else row.usage.size, facts.real.get(row.path)] for name, row in _rows(facts.rows)}}


def _valid(data: object) -> bool:
    def size(value: object) -> bool:
        return value is None or type(value) is int
    return (isinstance(data, dict) and data.get("version") == VERSION and size(data.get("free")) and size(data.get("taken")) and isinstance(data.get("rows"), dict)
            and all(isinstance(pair, list) and len(pair) == 2 and all(map(size, pair)) for pair in data["rows"].values()))


def last_report(folder: Path, today: date) -> tuple[date, dict] | None:
    """The newest usable numbers up to today. A file that cannot be used is passed over."""
    try:
        names = sorted((path.name for path in folder.iterdir()), reverse=True)
    except FileNotFoundError:
        return None
    except OSError as error:
        raise ReportError(f"local/{FOLDER} cannot be read ({error.strerror})") from error
    for name in names:
        try:
            day = date.fromisoformat(name.removesuffix(".json")) if re.fullmatch(r"\d{4}-\d\d-\d\d\.json", name) else None
            if day is None or day > today:
                continue
            data = json.loads((folder / name).read_text(encoding="utf-8"))
        except (OSError, ValueError):
            continue
        if _valid(data):
            return day, data
    return None


def _own(rows: dict[str, list[int | None]]) -> dict[str, list[int | None]]:
    """A folder with rows of its own inside it counts without them, so nothing is told twice."""
    result = {}
    for name, pair in rows.items():
        inner = [other for other in rows if other.startswith(name + "/")]
        inner = [other for other in inner if not any(other.startswith(between + "/") for between in inner)]
        rest = [None if value is None or any(rows[other][side] is None for other in inner) else value - sum(rows[other][side] or 0 for other in inner)
                for side, value in enumerate(pair)]
        result[name + (" (the rest of it)" if inner else "")] = rest
    return result


def changes(before: dict[str, list[int | None]], after: dict[str, list[int | None]]) -> list[tuple[int, str]]:
    """(bytes, folder), the largest first. A change is the smaller one of the two sizes: a clone adds to the du size of its folder and takes
    the other copy's blocks out of what that one frees, but neither folder grew."""
    found = []
    old, new = _own(before), _own(after)
    for name in old.keys() | new.keys():
        (size, real), (size_now, real_now) = old.get(name, [0, 0]), new.get(name, [0, 0])
        if size is None or size_now is None:
            continue  # it could not be read one of the two times
        step = size_now - size
        if real is not None and real_now is not None:
            other = real_now - real
            step = 0 if step * other <= 0 else min(step, other, key=abs)
        if step:
            found.append((step, name))
    return sorted(found, key=lambda item: (-abs(item[0]), item[1]))


def change_lines(last: tuple[date, dict] | None, now: dict) -> list[str]:
    if last is None:
        return ["no earlier report to compare with"]
    day, before = last
    found = changes(before["rows"], now["rows"])
    lines = [f"the largest changes since {day}:" if found else f"no folder changed since {day}"]
    lines += [f"    {step / 1e9:+.2f} GB  {name}" for step, name in found[:CHANGES]]
    for title, key in (("all folders together", "taken"), ("free on the disk", "free")):
        if before[key] is not None and now[key] is not None:
            lines.append(f"    {(now[key] - before[key]) / 1e9:+.2f} GB  {title}")
    return lines


# ---- the weekly report ----------------------------------------------------------------------------------------------------------------

def _save(folder: Path, name: str, text: str) -> None:
    part = folder / f".{name}.part"
    part.write_text(text, encoding="utf-8")
    os.replace(part, folder / name)


def weekly(main: Path, home: Path, rules: local_audit.Rules, now: float, dry_run: bool = False,
           gather: Callable[[Path, bool], local_sweep.World] = local_sweep.gather) -> list[str]:
    """Makes the report when the last one is a week old and returns what to print. A dry run makes it on any day and saves nothing."""
    main = main.resolve()
    local, today = main / "local", date.fromtimestamp(now)
    folder = local / FOLDER
    if local.is_symlink() or not local.is_dir() or folder.is_symlink():
        raise ReportError(f"local/ or local/{FOLDER} is a link, or there is no local/")
    last = last_report(folder, today)
    if last and not dry_run and (today - last[0]).days < EVERY_DAYS:
        return [f"DATA-REPORT not due: the last one is of {last[0]}, one is made every {EVERY_DAYS} days"]
    with ThreadPoolExecutor(1) as pool:  # GitHub, git and lsof answer while the folders are measured
        waiting = pool.submit(offers, main, rules, now, gather)
        facts = measure(main, home, rules, now)
        found = waiting.result()
    saved = numbers(facts, today)
    short = facts.free < FREE_LIMIT
    head = [f"DATA-REPORT {today}"]
    if short:
        head.append(f"WARNING: only {_gb(facts.free)} of the disk are free, less than {FREE_LIMIT // 10 ** 9} GB; below are the folders the rules would let go")
    body = [*summary(facts), *change_lines(last, saved), "what the rules would let go (nothing was removed or moved):"]
    lines = [*head, *body, *offer_lines(found, facts.blocks, NAMED if short else 0)]
    if dry_run:
        return [*lines, "dry run: the numbers were not saved"]
    try:
        folder.mkdir(exist_ok=True)
        _save(folder, f"{today}.md", "\n".join([*head, *body, *offer_lines(found, facts.blocks, None), "", *local_audit.tables(facts.rows, facts.real), NOT_SEEN]) + "\n")
        _save(folder, f"{today}.json", json.dumps(saved, indent=1) + "\n")  # last: it says that the report was made
    except OSError as error:
        raise ReportError(f"local/{FOLDER} cannot be written ({error.strerror})") from error
    return [*lines, f"with all tables: local/{FOLDER}/{today}.md"]


def command(main: Path, home: Path, weekly_report: bool, dry_run: bool) -> tuple[int, list[str]]:
    """`./arcanum local-audit --real` and `--weekly`: (exit code, lines)."""
    try:
        rules, now = local_audit.load_rules(), time.time()
        return 0, weekly(main, home, rules, now, dry_run) if weekly_report else real_report(measure(main.resolve(), home, rules, now))
    except (ReportError, local_audit.AuditError, OSError) as error:
        return 1, [f"DATA-REPORT FAIL: {error}"]
