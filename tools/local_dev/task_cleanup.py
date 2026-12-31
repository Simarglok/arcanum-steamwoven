"""ARC-DEV-6949: `./arcanum tidy --task TASK` clears what a finished task left in every folder of the main checkout's local/.

It lists each place with its size, what would happen to it and why; only --apply changes anything. The rules are in
docs/workflow/local-data.md#what-a-finished-task-leaves-arc-dev-6949. In short: a file is deleted when its content (SHA-256) stays
in another place, or when it is a draft of a known kind that is made again; every other file is named and stays. The drafts of the
image archive, `composites/` and `local/<task folder>` are moved to local/trash/ by the rules of local-sweep. Copies of the kit
belong to `tidy --kit-copies`. A folder stays whole while an issue in its name is open, or somebody still names or uses it.

Right before the deletion the folder is judged again and each file must still have the size, date and content that were judged.
What was deleted is written to local/tidy-lists/.
"""
from __future__ import annotations

from collections import Counter
from collections.abc import Callable, Iterable
import contextlib
from dataclasses import dataclass, field, replace
import fcntl
import json
import os
from pathlib import Path
import re
import stat
import time

from tools.hd_pack import hd_pack
from tools.local_dev import local_audit, local_sweep, tidy
from tools.steamwoven_ui import image_archive

UI = local_sweep.UI
PACK_OUT = "res095/pack-out"
LISTS = "tidy-lists"
LIST_HEAD = "path\tbytes\tsha256\twhy\n"
BATCHES = ("outbox", "inbox", "codex-work")  # judged in this order: of equal files the first one stays
SWEEP_RULES = ("R4", "R5", "R8")
TASK = re.compile(r"ARC-[A-Z]+-(\d{4,})")
CODE = re.compile(r"(?<![A-Za-z0-9])ARC-[A-Z]+-(\d{4,})(?![A-Za-z0-9])", re.IGNORECASE)
BARE = re.compile(r"(?<![A-Za-z0-9])\d{4,}(?![A-Za-z0-9])")
# Numbers that are an issue only with a task code before them: a date in the name, a year, a picture or screen size.
DATE = re.compile(r"(?<!\d)20\d\d[-_.]\d\d(?:[-_.]\d\d)?(?!\d)")
NO_ISSUES = {*range(2020, 2040), 1024, 1080, 1152, 1200, 1280, 1366, 1440, 1536, 1600, 1680, 1920, 2048, 2160, 2560, 3072, 3200, 3440, 3840, 4096}
JUNK = ".DS_Store"
RUN_LOG = re.compile(r"(?:prompt|stderr)-.+\.txt|events-.+\.jsonl|result-.+\.json|summary\.json")  # codex_batch.py, in every run folder
RECORD = re.compile(r".+\.provenance(?:\..+)?\.json")
# What item_batch.py draws from the game's own files alone; `ORIGINAL 2` is the second item of a sheet.
GAME_SLOT = re.compile(r"(?:ORIGINAL|SOFT|WORN|INVENTORY|SCHEMATIC-ITEM|GROUND|RECORD)(?: \d+)?")
# T1 in work/: logs and measured numbers by name, and the captures, whose place is work/<TASK>/cap*. Another picture or text may be somebody's own.
CAPTURE = re.compile(r"cap[^/]*/.+\.png", re.IGNORECASE)
# The word ends a name without dots: `plate.log_but_hover.json` is the record of the logbook button.
WORK_DRAFT = re.compile(r".+\.(?:log|jsonl|pyc)|(?:[^.]*[-_])?(?:log|stdout|stderr|metrics|numbers|measured?|measurements|sizes|hashes)(?:[-_]?\d+)?\.(?:json|txt|tsv|csv)", re.IGNORECASE)
OPEN_FILES_AGE = 5.0  # seconds one answer of lsof is used during a deletion
Stamp = tuple[int, int, int]


def _stamp(path: Path) -> Stamp | None:
    """(inode, size, date) of a plain file, else None."""
    try:
        info = path.lstat()
    except OSError:
        return None
    return (info.st_ino, info.st_size, info.st_mtime_ns) if stat.S_ISREG(info.st_mode) else None


class Contents:
    """Finds a file with the same content below some folders. Only files of the same size are read, and each once."""

    def __init__(self, roots: Iterable[tuple[str, Path]]) -> None:
        self.sizes: dict[int, list[tuple[str, Path]]] = {}
        self.read: dict[Path, tuple[Stamp, str]] = {}
        for label, root in roots:
            if root.is_symlink() or not root.is_dir():
                continue
            for path in tidy._walk_files(root):
                if (stamp := _stamp(path)) and stamp[1]:  # an empty file proves nothing
                    self.sizes.setdefault(stamp[1], []).append((label, path))

    def find(self, digest: str, size: int) -> tuple[str, Path] | None:
        for label, path in self.sizes.get(size, ()):
            if self.holds(path, digest):
                return label, path
        return None

    def holds(self, path: Path, digest: str) -> bool:
        stamp = _stamp(path)
        if stamp is None:
            return False
        if path not in self.read or self.read[path][0] != stamp:
            try:
                self.read[path] = (stamp, tidy._sha256(path))
            except OSError:
                return False
        return self.read[path][1] == digest


@dataclass(frozen=True)
class Going:
    """A file that goes: what was judged, why, and the file that keeps its content (None: a draft that is made again)."""
    stamp: Stamp
    sha256: str
    why: str
    kept_by: Path | None = None
    last: bool = False  # it describes the other files, so it goes only when all of them went


@dataclass
class Place:
    rel: str  # below local/
    issues: tuple[int, ...] = ()  # all of them must be closed
    refused: list[str] = field(default_factory=list)  # nothing of it goes
    goes: dict[str, Going] = field(default_factory=dict)
    stays: dict[str, str] = field(default_factory=dict)
    notes: list[str] = field(default_factory=list)
    size: int = 0

    @property
    def freed(self) -> int:
        return sum(item.stamp[1] for item in self.goes.values())


@dataclass
class Survey:
    """Everything the command found out about one task."""
    places: list[Place] = field(default_factory=list)
    kept: list[tuple[str, str]] = field(default_factory=list)  # rel, the rule that keeps it here
    sweep: local_sweep.Plan = field(default_factory=local_sweep.Plan)


# ---- whose folder ----------------------------------------------------------------------------------------------------------

def owners(name: str, issues: dict[int, local_sweep.Issue]) -> tuple[set[int], set[int]]:
    """(the issues whose folder this is, further issues that hold it back) by its name.

    A task code decides. Without one a number that stands alone counts when there is such an issue and it is no date, year or usual size. Every other number of an
    issue, also one grown together with letters (`i9138b` is an item), makes nobody the owner but holds the folder while that issue is open."""
    codes = {int(number) for number in CODE.findall(name)}
    mine = codes or {int(number) for number in BARE.findall(DATE.sub("", name)) if int(number) in issues and int(number) not in NO_ISSUES}
    every = {int(number) for number in local_sweep.ISSUE_IN_NAME.findall(name)}
    return mine, {number for number in every - mine if number in issues and issues[number].open}


class Search:
    """The folders of one task and what is known about them."""

    def __init__(self, main: Path, task: str, world: local_sweep.World, packs: Path, backups: Path, now: float) -> None:
        self.main, self.local, self.task, self.world, self.now = main, main / "local", task, world, now
        self.packs, self.backups = packs, backups
        self.number = int(TASK.fullmatch(task)[1])
        self.registry = local_sweep.load_registry(self.local)
        self.batch_owners: dict[str, set[int]] = {}
        self.rows: dict[str, list[dict]] = {}  # rows that say "this file, where it is"
        for row in self.registry or ():
            if row.get("location") == "pipeline":
                self.rows.setdefault(row["file"].casefold(), []).append(row)
                folder, _, below = row["file"].partition("/")
                if folder in BATCHES and (found := local_sweep.TASK_CODE.fullmatch(row["task"])):
                    self.batch_owners.setdefault(below.split("/")[0].casefold(), set()).add(int(found[1]))

    def owned(self) -> tuple[list[tuple[str, tuple[int, ...]]], list[tuple[str, str]]]:
        """(the task's folders with the issues that must be closed, the folders that only may be the task's)."""
        found, unclear = [], []
        for folder in (f"{UI}/work", *(f"{UI}/{name}" for name in BATCHES), PACK_OUT):
            for name in local_sweep._names(self.local / folder):
                mine, others = owners(name, self.world.issues)
                if folder.rpartition("/")[2] in BATCHES:
                    mine = mine | self.batch_owners.get(name.casefold(), set())
                if self.number in mine:
                    found.append((f"{folder}/{name}", tuple(sorted(mine | others))))
                elif str(self.number) in local_sweep.ISSUE_IN_NAME.findall(name):
                    unclear.append((f"{folder}/{name}", "the number is in its name, but it is not clear that it is this task's"))
        return found, unclear

    def by_other_rules(self, handled: set[str]) -> list[tuple[str, str]]:
        """Folders of the task that this command never touches."""
        kept = []
        for parent in (self.local, *(self.local / name for name in local_sweep._names(self.local) if name not in (local_sweep.TRASH, LISTS))):
            if parent.is_symlink() or not parent.is_dir():
                continue
            for name in local_sweep._names(parent):
                rel = (parent / name).relative_to(self.local).as_posix()
                if rel in handled or self.number not in owners(name, self.world.issues)[0]:
                    continue
                if parent == self.local / UI and name.startswith("backup-"):
                    kept.append((rel, "a copy of the kit goes by ./arcanum tidy --kit-copies"))
                else:
                    kept.append((rel, "no rule of this command covers it"))
        for name in local_sweep._names(self.local / UI / "archive"):
            if self.number in owners(name, self.world.issues)[0] and (self.local / UI / "archive" / name / "final").is_dir():
                kept.append((f"{UI}/archive/{name}/final", "the owner's record (R3)"))
        return kept


# ---- which files go ----------------------------------------------------------------------------------------------------------

class Judge:
    """Decides file by file. `staying` is what this run leaves in the task's folders: one copy of a content is enough."""

    def __init__(self, search: Search, moving: Iterable[str]) -> None:
        ui = search.local / UI
        moved = [search.local / rel for rel in moving]
        self.search = search
        self.contents = Contents([("the shared kit", ui / "masters"), ("the shared kit", ui / "baked"), ("the shared kit", ui / "masters-rejected"),
                                  ("the image archive", ui / "archive"), *(("the installed HD pack", pack) for pack in installed_packs(search.packs))])
        for size, files in self.contents.sizes.items():  # what goes to the trash in the same run keeps nothing
            self.contents.sizes[size] = [(label, path) for label, path in files if not any(path == item or item in path.parents for item in moved)]
        self.staying: dict[str, Path] = {}
        self.redrawn: set[str] = set()  # contents that item_batch.py draws again from the game's files
        self._pack_copies: Contents | str | None = None

    def elsewhere(self, digest: str, size: int) -> tuple[str, Path] | None:
        if found := self.contents.find(digest, size):
            return found
        return ("a copy that stays in this task's folders", self.staying[digest]) if digest in self.staying else None

    def _registered(self, rel: str, digest: str) -> str:
        """Why a file the image registry lists at this very place stays; '' when it may go (its row is then dropped)."""
        rows = self.search.rows.get(rel.removeprefix(UI + "/").casefold(), [])
        if not rows:
            return ""
        if any(row["status"] == "final" for row in rows):
            return "the image registry lists it here as final"
        archive = self.search.local / UI / "archive"
        for row in self.search.registry or ():
            if row["sha256"] == digest and row.get("location", "archive") == "archive" and self.contents.holds(archive / row["task"] / row["file"], digest):
                return ""
        return "the image registry lists it here, and no archive file has its content"

    def place(self, rel: str, issues: tuple[int, ...]) -> Place:
        """The files of a folder; the caller has the reasons why all of it stays."""
        root = self.search.local / rel
        place = Place(rel, issues)
        files: dict[str, Path] = {}
        def fail(error: OSError) -> None:
            place.refused.append(f"cannot be read ({error.strerror})")
        for base, folders, names in os.walk(root, onerror=fail):
            folders.sort()
            for name in [*(item for item in folders if Path(base, item).is_symlink()), *names]:
                path = Path(base, name)
                files[path.relative_to(root).as_posix()] = path
        place.size = tidy.size_of(root)
        kind = rel.split("/")[-2]
        judge = {"work": self._work, "outbox": self._outbox, "inbox": self._inbox, "codex-work": self._codex_work, "pack-out": self._pack_out}[kind]
        plain, stamps = {}, {}
        for name, path in sorted(files.items()):
            if (stamp := _stamp(path)) is None:
                place.stays[name] = "a link or no plain file"
            else:
                try:
                    plain[name], stamps[name] = tidy._sha256(path), stamp
                except OSError as error:
                    place.refused.append(f"{name} cannot be read ({error.strerror})")
        judge(place, plain, stamps)
        for name in place.goes:
            if reason := self._registered(f"{rel}/{name}", plain[name]):
                place.stays[name] = reason
        if any(name not in place.goes or not place.goes[name].last for name in place.stays):
            place.stays |= {name: "describes the files that stay" for name, item in place.goes.items() if item.last and name not in place.stays}
        for name in place.stays:
            place.goes.pop(name, None)
            if name in plain:
                self.staying.setdefault(plain[name], root / name)
        return place

    def _proven(self, place: Place, name: str, digest: str, stamp: Stamp) -> bool:
        """The file goes because its content stays elsewhere."""
        if found := self.elsewhere(digest, stamp[1]):
            place.goes[name] = Going(stamp, digest, f"its content is in {found[0]}", found[1])
        return bool(found)

    def _unproven(self, place: Place, name: str, digest: str) -> None:
        """The file stays, and an equal one later in the run may go."""
        place.stays[name] = "its content is nowhere else"
        self.staying.setdefault(digest, self.search.local / place.rel / name)

    def _work(self, place: Place, files: dict[str, str], stamps: dict[str, Stamp]) -> None:
        sets = [item.relative_to(self.search.local / place.rel).as_posix() + "/" for item in tidy.candidate_sets(self.search.local / place.rel)]
        single = 0
        for name, digest in files.items():
            if any(name.startswith(item) for item in sets):
                place.goes[name] = Going(stamps[name], digest, "of a candidate set whose accepted pictures are kept (T1)")
            elif self._proven(place, name, digest, stamps[name]):
                continue
            elif CAPTURE.fullmatch(name):
                place.goes[name] = Going(stamps[name], digest, "a capture of the task (T1)")
                single += 1
            elif WORK_DRAFT.fullmatch(Path(name).name) or Path(name).name == JUNK:
                place.goes[name] = Going(stamps[name], digest, "a log or a list of measured numbers of the task (T1)")
            else:
                self._unproven(place, name, digest)
        if single:
            place.notes.append(f"{single} of the captures are nowhere else: T1 lets them go")

    def _outbox(self, place: Place, files: dict[str, str], stamps: dict[str, Stamp]) -> None:
        for name, digest in files.items():
            if Path(name).name == JUNK:
                place.goes[name] = Going(stamps[name], digest, "a file of the Finder")
            elif RECORD.fullmatch(Path(name).name):
                place.stays[name] = "the record of how a picture was made, or of a refusal"
            elif not self._proven(place, name, digest, stamps[name]):
                self._unproven(place, name, digest)

    def _batch(self, batch: str) -> tuple[dict[str, str], dict[str, str], bool]:
        """({picture of the inbox drawn from the game's files: its hash}, {prompt or list: ''}, is it a batch of item_batch.py)."""
        root = self.search.local / UI / "inbox" / batch
        try:
            items = json.loads((root / "batch.json").read_text(encoding="utf-8"))["items"]
            sheets = json.loads((root / "layout.json").read_text(encoding="utf-8"))["sheets"]
            drawn = {ref["file"]: ref["sha256"] for item in items for ref in item["references"] if GAME_SLOT.fullmatch(ref["slot"])}
            drawn |= {picture["original"]: picture["sha256"] for sheet in sheets for picture in sheet["pictures"]}
            texts = {item["prompt_file"]: item["prompt_sha256"] for item in items}
            return drawn, texts, True
        except (OSError, ValueError, KeyError, TypeError):
            return {}, {}, False

    def _refusal_kept(self, batch: str) -> bool:
        """A refused picture is taken up again from its inbox folder (batch_folder.refused_item)."""
        for path in (self.search.local / UI / "outbox" / batch).glob("*.json"):
            if not RECORD.fullmatch(path.name):
                continue
            try:
                if json.loads(path.read_text(encoding="utf-8"))["outcome"] == "ok":
                    continue
            except (OSError, ValueError, KeyError, TypeError):
                pass  # an older or unreadable record: it may be one
            return True
        return False

    def _inbox(self, place: Place, files: dict[str, str], stamps: dict[str, Stamp]) -> None:
        batch = place.rel.rpartition("/")[2]
        if self._refusal_kept(batch):
            place.refused.append("a record in outbox/ says that a picture of it was refused or failed, or does not say how it ended: it is repeated from here")
        drawn, texts, known = self._batch(batch)
        for name, digest in files.items():
            if Path(name).name == JUNK:
                place.goes[name] = Going(stamps[name], digest, "a file of the Finder")
            elif drawn.get(name) == digest:
                place.goes[name] = Going(stamps[name], digest, "item_batch.py draws it again from the game's files")
                if not place.refused:
                    self.redrawn.add(digest)
            elif known and (name in ("batch.json", "layout.json") or texts.get(name) == digest):
                place.goes[name] = Going(stamps[name], digest, "item_batch.py writes it again", last=True)
            elif not self._proven(place, name, digest, stamps[name]):
                self._unproven(place, name, digest)

    def _codex_work(self, place: Place, files: dict[str, str], stamps: dict[str, Stamp]) -> None:
        for name, digest in files.items():
            if Path(name).name == JUNK or name.count("/") == 1 and RUN_LOG.fullmatch(Path(name).name):
                place.goes[name] = Going(stamps[name], digest, "a log of the Codex run")
            elif digest in self.redrawn:
                place.goes[name] = Going(stamps[name], digest, "item_batch.py draws it again from the game's files")
            elif not self._proven(place, name, digest, stamps[name]):
                self._unproven(place, name, digest)

    def pack_copies(self) -> Contents | str:
        """The installed HD packs and the pack backups the retention rule (R7) keeps; a text when they cannot be told."""
        if self._pack_copies is None:
            try:
                roots = [("the installed HD pack", pack) for pack in installed_packs(self.search.packs)]
                if self.search.backups.is_dir() and not self.search.backups.is_symlink():
                    with hd_pack.open_folder(self.search.backups) as root_fd:
                        found, _ = hd_pack.prune_plan(self.search.backups, root_fd, hd_pack.installed_manifests(self.search.packs), self.search.now, False)
                    roots += [(f"the pack backup {item['path'].name}", item["path"]) for item in found if item["keep"]]
                self._pack_copies = Contents(roots)
            except (OSError, hd_pack.PackError) as error:
                self._pack_copies = f"the installed HD pack or its backups cannot be read ({error})"
        return self._pack_copies

    def _pack_out(self, place: Place, files: dict[str, str], stamps: dict[str, Stamp]) -> None:
        """All or nothing: a staged pack goes when every picture is installed or in a backup that stays."""
        copies = self.pack_copies()
        if isinstance(copies, str):
            place.refused.append(copies)
            return
        try:
            hd_pack.load_manifest(self.search.local / place.rel)
        except hd_pack.PackError:
            place.refused.append("holds no manifest of an HD pack")
        missing = []
        for name, digest in files.items():
            if name == "manifest.json" or re.fullmatch(r"recipe[A-Za-z0-9-]*\.json", name) or Path(name).name == JUNK:
                place.goes[name] = Going(stamps[name], digest, "hd_pack.py stage writes it again")
            elif name.lower().endswith(".png") and (found := copies.find(digest, stamps[name][1])):
                place.goes[name] = Going(stamps[name], digest, f"its content is in {found[0]}", found[1])
            else:
                missing.append(name)
        if missing or place.stays:
            shown = ", ".join([*missing, *place.stays][:5])
            place.refused.append(f"{len(missing) + len(place.stays)} of {len(files) + len(place.stays)} files are neither installed nor in a pack backup that stays: {shown}")


def installed_packs(packs: Path) -> list[Path]:
    if packs.is_symlink() or not packs.is_dir():
        return []
    return [item for item in sorted(packs.iterdir()) if item.is_dir() and not item.is_symlink()]


# ---- the plan ----------------------------------------------------------------------------------------------------------------

def _whole(search: Search, rel: str, issues: tuple[int, ...], tracked: str) -> list[str]:
    """Why nothing of this folder may go, whatever is in it."""
    if not local_sweep._plain(search.local, rel) or not (search.local / rel).is_dir():
        return ["is not a plain folder (a link on the way, or a file)"]
    reasons = search.world.protected.reasons(search.local, rel)
    for number in issues:
        state, _ = local_sweep._closed(replace(_item(rel, issues), issues=(number,)), search.world)
        if state:
            reasons.append(f"#{number} is open" if state == "open" else f"#{number} is no issue of this project, or older than the issue numbers")
    work = rel.startswith(f"{UI}/work/")  # the worker clears it at its end, while its review workspace is still there (T1)
    if named := local_sweep.named_by(_item(rel, issues), search.world, tracked, workspaces=not work):
        reasons.append(named)
    if work:
        try:
            reasons += _work_rules(search, rel)[0]
        except OSError as error:
            reasons.append(f"cannot be read ({error.strerror})")
    if search.registry is None and image_archive.has_registry(search.local / UI / "archive"):
        reasons.append("the image registry cannot be read")
    return reasons


def _work_rules(search: Search, rel: str) -> tuple[list[str], list[str]]:
    """What T1 says of a work folder; `work/<TASK>-idol` has the archive folder of its own name, else its task's."""
    name = rel.rpartition("/")[2]
    return tidy.work_refusals(search.main, search.local / rel, name if (search.local / UI / "archive" / name).is_dir() else search.task)


def _item(rel: str, issues: tuple[int, ...]) -> local_sweep.Item:
    """How a text names the folder. A bare task code is prose about the task, but a code with an ending (`ARC-UI-1234-a`) is the batch."""
    name = rel.rpartition("/")[2]
    if CODE.fullmatch(name):
        return local_sweep._item(rel, "T1", set(issues), rel)
    return local_sweep.Item(rel, "T1", issues, re.compile(rf"(?<![\w-]){re.escape(name)}(?![\w-])", re.IGNORECASE), (name,))


def _open_file(root: Path, held: set[str] | None) -> str:
    if held is None:
        return "lsof cannot say which files are open"
    hit = tidy._held(root, held)
    return f"a file is open: {Path(hit).relative_to(root).as_posix()}" if hit else ""


def survey(search: Search, rules: local_audit.Rules) -> Survey:
    found = Survey()
    owned, found.kept = search.owned()
    found.sweep = local_sweep.make_plan(search.main, rules, search.world, search.now, lambda item: item.rule in SWEEP_RULES and search.number in item.issues)
    tracked = search.world.tracked({needle for rel, issues in owned for needle in _item(rel, issues).needles})
    judge = Judge(search, [move.item.rel for move in found.sweep.moves])
    held = search.world.open_paths()
    whole = {rel: _whole(search, rel, issues, tracked) for rel, issues in owned}
    for rel, issues in sorted(owned, key=lambda pair: [f"{UI}/outbox", f"{UI}/inbox", f"{UI}/codex-work", f"{UI}/work", PACK_OUT].index(pair[0].rpartition("/")[0])):
        root = search.local / rel
        if not local_sweep._plain(search.local, rel) or not root.is_dir():
            found.places.append(Place(rel, issues, whole[rel]))
            continue
        place = judge.place(rel, issues)
        place.refused = whole[rel] + place.refused
        if busy := _open_file(root, held):
            place.refused.append(busy)
        if rel.startswith(f"{UI}/work/") and not place.refused:
            place.notes = _work_rules(search, rel)[1] + place.notes
        found.places.append(place)
    if any(tidy.candidate_sets(search.local / place.rel) for place in found.places if place.goes and not place.refused and place.rel.startswith(f"{UI}/work/")):
        waiting = [move for move in found.sweep.moves if move.item.rule == "R4"]  # these drafts may be what proves a set
        found.kept += [(move.item.rel, "R4 lets it go in the next run: this one removes a candidate set, which the archive may prove") for move in waiting]
        found.sweep.moves = [move for move in found.sweep.moves if move not in waiting]
    handled = {rel for rel, _ in owned} | {rel for rel, _ in found.kept}
    handled |= {move.item.rel for move in found.sweep.moves} | {rel for rel, _, _ in found.sweep.refused + found.sweep.later}
    found.kept += search.by_other_rules(handled)
    return found


# ---- the deletion ------------------------------------------------------------------------------------------------------------

class _OpenFiles:
    """lsof answers, asked again after a few seconds: one answer takes about as long as deleting thousands of files."""

    def __init__(self, ask: Callable[[], set[str] | None]) -> None:
        self.ask, self.at, self.held = ask, float("-inf"), None

    def reason(self, path: Path) -> str:
        if time.monotonic() - self.at > OPEN_FILES_AGE:
            self.held, self.at = self.ask(), time.monotonic()
        return "lsof cannot say which files are open" if self.held is None else "it is open" if str(path) in self.held else ""


def _changed(root: Path, name: str, item: Going) -> str:
    """Why a judged file does not go after all; '' when it is what was judged and its copy is still there."""
    path = root / name
    try:
        if not local_sweep._plain(root, name) or _stamp(path) != item.stamp or tidy._sha256(path) != item.sha256:
            return "changed since it was judged"
        if item.kept_by is not None:
            kept = _stamp(item.kept_by)
            if kept is None or kept[1] != item.stamp[1] or tidy._sha256(item.kept_by) != item.sha256:
                return "the copy that keeps its content is gone or changed"
    except OSError as error:
        return f"it or its copy cannot be read ({error.strerror})"
    return ""


def _unlink(path: Path, row: str, listing: int) -> None:
    """Row first, file second, and no stop request between them: no file goes that the list does not name."""
    with local_sweep._uninterrupted():
        length = os.fstat(listing).st_size
        try:
            local_sweep._add_row(listing, row)
        except OSError as error:
            with contextlib.suppress(OSError):
                os.ftruncate(listing, length)
            raise tidy.TidyError(f"the list of removed files cannot be written ({error.strerror}): stopped, {path.name} stays; run the command again") from error
        try:
            path.unlink()
        except OSError:
            os.ftruncate(listing, length)
            raise


def _delete(search: Search, place: Place, tracked: str, listing: int, open_files: _OpenFiles) -> tuple[int, int, list[str]]:
    """(files removed, bytes, what went wrong). The folder is judged again first; a file that came since stays, and so does its folder."""
    root = search.local / place.rel
    again = _whole(search, place.rel, place.issues, tracked)
    if busy := _open_file(root, search.world.open_paths()):
        again.append(busy)
    if not again and place.rel.startswith(PACK_OUT + "/"):  # all or nothing
        again = [f"{name}: {reason}" for name, item in place.goes.items() if (reason := _changed(root, name, item))][:5]
    if again:
        return 0, 0, [f"kept local/{place.rel}, just before the removal: {reason}" for reason in again]
    count, freed, problems = 0, 0, []
    for name, item in sorted(place.goes.items(), key=lambda pair: pair[1].last):
        path = root / name
        try:
            reason = "it describes a file that stays" if item.last and problems else open_files.reason(path) or _changed(root, name, item)
            if reason:
                problems.append(f"kept local/{place.rel}/{name}: {reason}")
                continue
            _unlink(path, "\t".join(map(local_sweep._cell, [f"local/{place.rel}/{name}", str(item.stamp[1]), item.sha256, item.why])) + "\n", listing)
        except OSError as error:
            problems.append(f"FAILED local/{place.rel}/{name}: {error.strerror}")
            continue
        count, freed = count + 1, freed + item.stamp[1]
    for base, _, _ in os.walk(root, topdown=False):
        with contextlib.suppress(OSError):  # not empty
            os.rmdir(base)
    return count, freed, problems


def _forget_rows(search: Search) -> tuple[list[str], bool]:
    """Drops the registry rows of batch files that are gone and that the archive holds, also those a stopped run left: (report lines, did it fail).
    A row that is final, or whose content the archive lacks, was not left by this command: it is told and stays."""
    archive = search.local / UI / "archive"
    gone = [row for rows in search.rows.values() for row in rows if row["file"].split("/")[0] in BATCHES and not image_archive.is_quarantined(row)
            and search.number in owners(row["file"].split("/")[1], search.world.issues)[0] | search.batch_owners.get(row["file"].split("/")[1].casefold(), set())
            and not os.path.lexists(search.local / UI / row["file"])]
    if not gone:
        return [], False
    lines: list[str] = []
    try:
        with image_archive.writing(archive) as registry:
            for task in sorted({row["task"] for row in gone}):
                names = []
                for row in gone:
                    if row["task"] == task:
                        try:
                            image_archive.plan_forget(registry, task, [row["file"]], pipeline=True)
                            names.append(row["file"])
                        except (KeyError, ValueError) as error:
                            lines.append(f"the registry row of a file that is gone stays: {error.args[0]}")
                if names:
                    image_archive.forget(registry, task, names, pipeline=True)
    except (OSError, ValueError, KeyError, TypeError) as error:
        return [*lines, f"FAILED to drop the registry rows of the removed files ({type(error).__name__}): run the command again"], True
    return lines, False


def _apply(search: Search, found: Survey) -> tuple[int, int, list[str], bool]:
    """(files removed, bytes, report lines, did something go wrong)."""
    lists = search.local / LISTS
    if lists.is_symlink():
        raise tidy.TidyError(f"local/{LISTS} is a link")
    lists.mkdir(exist_ok=True)
    going = [place for place in found.places if place.goes and not place.refused]
    tracked = search.world.tracked({needle for place in going for needle in _item(place.rel, place.issues).needles})
    count, freed, lines, wrong = 0, 0, [], False
    with (lists / ".lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as error:
            raise tidy.TidyError("another clean-up of a task is running") from error
        if going:
            name = f"{search.task}-{time.strftime('%Y%m%dT%H%M%S', time.localtime(search.now))}.tsv"
            listing = os.open(lists / name, os.O_WRONLY | os.O_CREAT | os.O_APPEND | os.O_NOFOLLOW, 0o644)
            try:
                if os.fstat(listing).st_size == 0:
                    local_sweep._add_row(listing, LIST_HEAD)
                open_files = _OpenFiles(search.world.open_paths)
                for place in going:
                    done, size, problems = _delete(search, place, tracked, listing, open_files)
                    count, freed, wrong = count + done, freed + size, wrong or bool(problems)
                    lines += problems
            finally:
                os.close(listing)
            lines.append(f"the list of the removed files: local/{LISTS}/{name}")
        more, failed = _forget_rows(search)
        lines, wrong = lines + more, wrong or failed
        if found.sweep.moves:
            moved, broken = local_sweep.move(search.main, found.sweep, search.world, search.now)
            lines, wrong = lines + moved, wrong or bool(broken)
    return count, freed, lines, wrong


# ---- the command -------------------------------------------------------------------------------------------------------------

def _mb(size: float) -> str:
    return f"{size / 1e6:.1f} MB"


def _report(search: Search, found: Survey) -> list[str]:
    lines = []
    for place in found.places:
        head = f"local/{place.rel}/ ({_mb(place.size)})"
        if place.refused:
            lines += [f"REFUSED {head}: {reason}" for reason in place.refused]
            continue
        if place.goes:
            lines.append(f"delete {head}: {'all of it' if not place.stays else f'{len(place.goes)} files, {_mb(place.freed)}; {len(place.stays)} files stay'}")
            lines += [f"    {count} files: {why}" for why, count in Counter(item.why for item in place.goes.values()).most_common()]
        else:
            lines.append(f"keep {head}: " + ("nothing in it may go" if place.stays else "an empty folder"))
        lines += [f"    {note}" for note in place.notes]
        named = {name: why for name, why in place.stays.items() if why == "its content is nowhere else" or not name.endswith((".json", ".txt"))}
        lines += [f"    stays {name}: {why}" for name, why in named.items()]
        lines += [f"    stay {count} files: {why}" for why, count in Counter(why for name, why in place.stays.items() if name not in named).items()]
    if not any(place.rel.startswith(f"{UI}/work/") for place in found.places):
        lines.append(f"no local/{UI}/work/{search.task}/, nothing to remove")
    lines += [f"move to the trash local/{move.item.rel} ({_mb(move.size)}): {move.item.rule}, {move.evidence}" for move in found.sweep.moves]
    lines += [f"REFUSED local/{rel}: {rule}, {reason}" for rel, rule, reason in found.sweep.refused]
    for rel, rule, due in found.sweep.later:
        when = f"not before {time.strftime('%Y-%m-%d', time.localtime(due))}" if due else "its task is open"
        lines.append(f"keep local/{rel} ({_mb(tidy.size_of(search.local / rel))}): {rule} lets it go to the trash, {when}")
    lines += [f"keep local/{rel} ({_mb(tidy.size_of(search.local / rel))}): {why}" for rel, why in found.kept]
    return lines


def without_own_workspace(world: local_sweep.World, root: Path) -> local_sweep.World:
    """The worker that finished the task runs the command in its own workspace, which carries the task's number."""
    own = {root.name, "refs/heads/" + tidy._git(root, "branch", "--show-current").strip()}
    return replace(world, workspaces=tuple(name for name in world.workspaces if name not in own))


def tidy_task(start: Path, task: str, apply: bool, strict: bool = False, *, world: local_sweep.World | None = None, now: float | None = None,
              packs: Path = hd_pack.DEFAULT_INSTALLED.parent, backups: Path = hd_pack.DEFAULT_BACKUPS, rules: local_audit.Rules | None = None) -> tuple[int, list[str]]:
    """(exit code, lines). 1: something went wrong during --apply, or with --strict a folder of work/ was refused. 2: no task code."""
    if not TASK.fullmatch(task):
        return 2, [f"REFUSED: {task!r} is no plain task code with an issue number (ARC-UI-1234, without an ending: the command takes all folders of the issue)"]
    root = tidy.worktree_root(start)
    main = tidy.main_checkout_of(root)
    if (main / "local").is_symlink():
        return 1, ["REFUSED: local/ is a link"]
    try:
        world = without_own_workspace(world or local_sweep.gather(main, apply), root)
        search = Search(main, task, world, packs, backups, time.time() if now is None else now)
        found = survey(search, rules or local_audit.load_rules())
        lines = _report(search, found)
        going = [place for place in found.places if place.goes and not place.refused]
        count, freed, wrong = sum(len(place.goes) for place in going), sum(place.freed for place in going), False
        moves = len(found.sweep.moves)
        if apply:
            count, freed, more, wrong = _apply(search, found)
            lines += more
            moves = sum(line.startswith("moved ") for line in more)
    except (local_sweep.SweepError, local_audit.AuditError) as error:
        raise tidy.TidyError(str(error)) from error
    refused = [place for place in found.places if place.refused]
    named = sum(why == "its content is nowhere else" for place in found.places if not place.refused for why in place.stays.values())
    lines.append(f"TIDY task {task} {'removed' if apply else 'would remove'} {count} files, {_mb(freed)}, and {'moved' if apply else 'would move'} {moves} paths to the trash; "
                 f"{len(refused)} folders refused, {named} files named that are nowhere else" + ("" if apply else " (dry run; --apply removes)"))
    stuck = any(place.rel.startswith(f"{UI}/work/") for place in refused)
    return (1 if wrong or strict and stuck else 0), lines
