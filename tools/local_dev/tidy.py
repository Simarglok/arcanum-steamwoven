"""ARC-DEV-4427, ARC-DEV-4541: list or remove the regenerable git-ignored caches of one worktree.

Dry run by default. Removed with --apply, each only when git reports it ignored, it holds no tracked file and it lies
inside the worktree: .NET build outputs (bin/, obj/ beside a project file), Godot .godot/ beside a project.godot,
__pycache__/ and .pytest_cache/, the worktree-local tool folders a command rebuilds (REGENERABLE_PATHS) and
.claude/settings.json when byte-identical to the main checkout's copy. Every other ignored path is reported with its size
as "blocks Orca cleanup" (--strict: exit 1). Never the main checkout; never artifacts/, research-private/, toolkit/,
.worktrees/ or the rest of local/.

ARC-DEV-5128 adds two modes that act on shared data and run from any worktree (rules T1-T5 in docs/workflow/local-data.md):
tidy_task removes the main checkout's local/steamwoven-ui/work/<TASK>/ of a finished task and tidy_scratch removes the Claude
scratch folders of workspaces that no longer exist. Both are dry runs without apply, and both refuse instead of guessing.
"""
from __future__ import annotations

import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import time

from tools.local_dev import protected_data
from tools.steamwoven_ui import image_archive

TARGET_NAMES = {"bin", "obj"}
PROTECTED_TOP = {"artifacts", "local", "research-private", "toolkit", ".worktrees", ".git", ".claude"}
# Never searched at any depth: other sessions' worktrees, virtualenvs, package folders.
SKIP_DIRS = {".git", ".claude", ".worktrees", ".venv", "venv", "node_modules", "artifacts", "local", "research-private", "toolkit"}
PROJECT_SUFFIXES = (".csproj", ".fsproj", ".vbproj", ".sln")


# Worktree-local tool environments the launcher recreates on use: exact path -> the command that recreates it.
REGENERABLE_PATHS = {
    "local/original-oracle/venv": "./arcanum oracle ... (tools/original-oracle/oracle.py rebuilds it from its lock)",
    "local/hd-font/venv": "python3 tools/hd_font/hd_font.py ... (rebuilds it from its lock)",
    "local/ffmpeg": "./arcanum run --kind dotnet -- python3 -B tools/local_dev/ffmpeg_build.py build (from its pinned archives)",
}
# The file that shows a REGENERABLE_PATHS folder is the tool's own; a virtual environment has pyvenv.cfg.
MARKERS = {"local/ffmpeg": "made-by-ffmpeg_build.txt"}
CACHE_NAMES = {"__pycache__": "python bytecode (recreated by any python run)", ".pytest_cache": "pytest cache"}
SETTINGS = ".claude/settings.json"


class TidyError(Exception):
    pass


def _git(root: Path, *args: str) -> str:
    done = subprocess.run(["git", "-C", str(root), *args], capture_output=True, text=True)
    if done.returncode != 0:
        raise TidyError(f"git {' '.join(args)} failed: {done.stderr.strip()}")
    return done.stdout


def worktree_root(path: Path) -> Path:
    return Path(_git(path, "rev-parse", "--show-toplevel").strip()).resolve()


def is_main_checkout(root: Path) -> bool:
    git_dir = Path(_git(root, "rev-parse", "--path-format=absolute", "--git-dir").strip()).resolve()
    common = Path(_git(root, "rev-parse", "--path-format=absolute", "--git-common-dir").strip()).resolve()
    return git_dir == common


def _walk_for_targets(root: Path, directory: Path, found: set[Path]) -> None:
    for entry in sorted(directory.iterdir()):
        if entry.is_symlink() or not entry.is_dir():
            continue
        if entry.name in TARGET_NAMES:
            # inside a collapsed ignored parent only a project's own build output counts, not e.g. a virtualenv's bin
            if any(sibling.name.endswith(PROJECT_SUFFIXES) for sibling in directory.iterdir()):
                found.add(entry)
        elif entry.name not in SKIP_DIRS:
            _walk_for_targets(root, entry, found)


def candidates(root: Path) -> list[Path]:
    """bin/ and obj/ directories git reports as ignored, without tracked files, outside the protected folders."""
    out = _git(root, "status", "--ignored", "--porcelain=v1", "-z")
    found: set[Path] = set()
    for item in out.split("\0"):
        if not item.startswith("!! "):
            continue
        rel = item[3:]
        if not rel.endswith("/"):
            continue
        path = root / rel.rstrip("/")
        if Path(rel).parts[0] in PROTECTED_TOP or path.is_symlink() or not path.is_dir():
            continue
        if path.name in TARGET_NAMES:
            found.add(path)
        else:  # an ignored parent collapsed by git: look inside it for build outputs
            _walk_for_targets(root, path, found)
    result = []
    for path in sorted(found):
        rel = path.relative_to(root).as_posix()
        if Path(rel).parts[0] in PROTECTED_TOP or not path.resolve().is_relative_to(root):
            continue
        if _git(root, "ls-files", "--", rel).strip():
            continue  # a tracked file lives inside
        if subprocess.run(["git", "-C", str(root), "check-ignore", "-q", "--", rel + "/"]).returncode != 0:
            continue
        result.append(path)
    # a nested bin/obj inside another candidate goes with it
    return [p for p in result if not any(q != p and q in p.parents for q in result)]


def size_of(path: Path) -> int:
    total = 0
    for base, _, files in os.walk(path):
        for name in files:
            try:
                total += os.lstat(os.path.join(base, name)).st_size
            except OSError:
                pass
    return total


def _ignored_entries(root: Path) -> list[str]:
    out = _git(root, "status", "--ignored", "--porcelain=v1", "-z")
    return [item[3:] for item in out.split("\0") if item.startswith("!! ")]


def _is_ignored_untracked(root: Path, rel: str) -> bool:
    if _git(root, "ls-files", "--", rel).strip():
        return False
    return subprocess.run(["git", "-C", str(root), "check-ignore", "-q", "--", rel], capture_output=True).returncode == 0


def _walk_named(directory: Path, found: dict[Path, str]) -> None:
    for entry in sorted(directory.iterdir()):
        if entry.is_symlink() or not entry.is_dir():
            continue
        if entry.name in CACHE_NAMES:
            found[entry] = CACHE_NAMES[entry.name]
        elif entry.name == ".godot" and (directory / "project.godot").is_file():
            found[entry] = "Godot import cache (recreated by a Godot import or run)"
        elif entry.name in SKIP_DIRS:
            continue
        else:
            _walk_named(entry, found)


def regenerable(root: Path) -> dict[Path, str]:
    """Ignored regenerable directories of the worktree -> what recreates them."""
    found: dict[Path, str] = {path: "dotnet build (recreated by a restore/build)" for path in candidates(root)}
    for rel in _ignored_entries(root):
        if not rel.endswith("/"):
            continue
        path = root / rel.rstrip("/")
        if Path(rel).parts[0] in PROTECTED_TOP or path.is_symlink() or not path.is_dir():
            continue
        if path.name in CACHE_NAMES:
            found[path] = CACHE_NAMES[path.name]
        elif path.name == ".godot" and (path.parent / "project.godot").is_file():
            found[path] = "Godot import cache (recreated by a Godot import or run)"
        elif path.name not in SKIP_DIRS:
            _walk_named(path, found)
    for rel, how in REGENERABLE_PATHS.items():
        path = root / rel
        if path.is_dir() and not path.is_symlink() and (path / MARKERS.get(rel, "pyvenv.cfg")).is_file() and _is_ignored_untracked(root, rel + "/"):
            found[path] = how
    result = []
    for path in sorted(found):
        rel = path.relative_to(root).as_posix()
        if not path.resolve().is_relative_to(root) or (Path(rel).parts[0] in PROTECTED_TOP and rel not in REGENERABLE_PATHS):
            continue
        if not _is_ignored_untracked(root, rel + "/"):
            continue
        result.append(path)
    result = [p for p in result if not any(q != p and q in p.parents for q in result)]
    return {p: found[p] for p in result}


def main_checkout_of(root: Path) -> Path:
    common = Path(_git(root, "rev-parse", "--path-format=absolute", "--git-common-dir").strip()).resolve()
    return common.parent


def settings_copy(root: Path) -> tuple[Path | None, str]:
    """(path to remove or None, report line or '') for the worktree's .claude/settings.json."""
    mine = root / SETTINGS
    if not mine.is_file() or mine.is_symlink() or not _is_ignored_untracked(root, SETTINGS):
        return None, ""
    theirs = main_checkout_of(root) / SETTINGS
    try:
        same = theirs.is_file() and theirs.read_bytes() == mine.read_bytes()
    except OSError:
        same = False
    if same:
        return mine, ""
    return None, f"{SETTINGS} differs from the main checkout's copy (or it has none): not removed, blocks Orca cleanup"


def leftovers(root: Path, planned: list[Path]) -> list[tuple[str, int]]:
    """Ignored paths that stay after the planned removals, as (path, size)."""
    out = _git(root, "ls-files", "-z", "--others", "--ignored", "--exclude-standard")
    files = [root / f for f in out.split("\0") if f]
    files = [f for f in files if not any(f == p or p in f.parents for p in planned)]
    result = []
    for rel in _ignored_entries(root):
        base = root / rel.rstrip("/")
        mine = [f for f in files if f == base or base in f.parents]
        if not mine:
            continue
        total = 0
        for f in mine:
            try:
                total += os.lstat(f).st_size
            except OSError:
                pass
        result.append((rel, total))
    return result


def tidy(start: Path, apply: bool, strict: bool = False) -> tuple[int, list[str]]:
    """Return (exit code, lines to print)."""
    root = worktree_root(start)
    if is_main_checkout(root):
        return 2, [f"REFUSED: {root} is the owner's main checkout; tidy runs only in a task worktree."]
    found = regenerable(root)
    lines, total = [], 0
    planned = list(found)
    for path, how in found.items():
        size = size_of(path)
        total += size
        lines.append(f"{'removed' if apply else 'would remove'} {path.relative_to(root).as_posix()}/ ({size / 1e6:.1f} MB; {how})")
    settings, note = settings_copy(root)
    if settings is not None:
        lines.append(f"{'removed' if apply else 'would remove'} {SETTINGS} (byte-identical to the main checkout's copy; /arc-task step 4 copies it)")
        planned.append(settings)
        total += settings.stat().st_size
    elif note:
        lines.append(note)
    left = leftovers(root, planned)
    if apply:
        try:
            for path in found:
                shutil.rmtree(path)
            if settings is not None:
                settings.unlink()
        except OSError as error:
            raise TidyError(f"removal failed: {error}") from error
    verb = "removed" if apply else "would remove"
    lines.append(f"TIDY {verb} {len(found) + (settings is not None)} paths, {total / 1e6:.1f} MB" + ("" if apply else " (dry run; --apply removes)"))
    for rel, size in left:
        lines.append(f"blocks Orca cleanup: {rel} ({size / 1e6:.1f} MB) git-ignored, not regenerable by tidy; resolve or name it in the report")
    return (1 if strict and left else 0), lines


# ---- ARC-DEV-5128: a finished task's work folder and orphan Claude scratch folders -------------------------------------

WORK_REL = "local/steamwoven-ui/work"
ARCHIVE_REL = "local/steamwoven-ui/archive"
MASTERS_REL = "local/steamwoven-ui/masters"
KEEP_PREFIXES = ("backup",)
ITEM_MASTER = re.compile(r"^(?:[a-z]-)?(?:inventory|paper)-\d+(?:-p[0-3])?(?:-[0-9a-f]{8})?\.png$")  # as hd_pack.py items-plan reads them
# ARC-DEV-6644: the same with a free word before or after (`paper-161-bands.png`). It only tells an item picture from a part of the
# kit, whose place is the shared masters/; that the picture is kept is proved by its content. No kit part has such a name.
ITEM_FREE_NAME = re.compile(r"^(?:[a-z]+-)?(?:inventory|paper)-\d+(?:-[0-9A-Za-z]+)*\.png$")
CANDIDATE_PREFIXES = ("masters", "baked")  # a task's own candidate set (ARC-DEV-5388)
SHOWN_REFUSALS = 20
IMAGE_SUFFIXES = {".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".tif", ".tiff"}
TASK_NAME = re.compile(r"[A-Za-z0-9][A-Za-z0-9._-]*")
RECENT_SECONDS = 24 * 3600


def open_paths() -> set[str] | None:
    """Every path any process holds open (files, cwd, mmaps), from one lsof run; None when lsof cannot answer."""
    try:
        done = subprocess.run(["lsof", "-n", "-w", "-Fn"], capture_output=True, encoding="utf-8", errors="surrogateescape", timeout=120,
                              env={**os.environ, "LC_ALL": "en_US.UTF-8"})  # a C locale escapes non-ASCII names
    except (OSError, subprocess.SubprocessError):
        return None
    if done.returncode not in (0, 1) or not done.stdout:  # 1 = some entries unreadable, normal; anything else (a signal is negative) is a failed run
        return None
    return {line[1:] for line in done.stdout.splitlines() if line.startswith("n")}


def _held(path: Path, held: set[str]) -> str | None:
    prefix = str(path)
    for name in held:
        if name == prefix or name.startswith(prefix + os.sep):
            return name
    return None


def _walk_files(path: Path):
    for base, dirs, files in os.walk(path):
        for name in files:
            yield Path(base) / name


def _archive_holds_image(main: Path, archive: Path, target: Path) -> bool:
    """archive/<TASK>/ is a plain folder outside the folder to delete and holds a regular image file."""
    if any(item.is_symlink() for item in (main / ARCHIVE_REL, archive)) or not archive.is_dir():
        return False
    real = archive.resolve()
    if real == target.resolve() or target.resolve() in real.parents or real in target.resolve().parents:
        return False
    return any(f.suffix.lower() in IMAGE_SUFFIXES and f.is_file() and not f.is_symlink() for f in _walk_files(archive))


def _sha256(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest() if hasattr(hashlib, "file_digest") else hashlib.sha256(stream.read()).hexdigest()


def _plain_file(path: Path) -> bool:
    return path.is_file() and not path.is_symlink()


def _same_file(path: Path, other: Path) -> bool:
    return _plain_file(other) and _sha256(path) == _sha256(other)


def _shared_masters(main: Path) -> dict[str, str]:
    """Content hash -> name of every picture of the shared masters/; empty when the folder is not a plain one."""
    root = main / MASTERS_REL
    if root.is_symlink() or not root.is_dir():
        return {}
    return {_sha256(f): f.relative_to(root).as_posix() for f in _walk_files(root) if f.suffix.lower() in IMAGE_SUFFIXES and _plain_file(f)}


class _Archive:
    """What the image archive proves about a picture by its content (ARC-DEV-5388, ARC-UI-6090). A row counts only while its
    file, a plain one inside its own task's folder, still has the registered content; files are hashed when asked for.

    A pipeline row (a file the pipeline may rewrite) says what the task accepted, and never that a file is kept.
    `intermediate` proves nothing: at the merge a task marks everything that is not final so, a forgotten master too."""

    def __init__(self, main: Path, task: str) -> None:
        self.root, self.task = main / ARCHIVE_REL, task
        self.rows: dict[str, list[dict]] = {}
        self.known: dict[Path, bool] = {}
        try:
            lines = [] if self.root.is_symlink() else (self.root / "registry.jsonl").read_text(encoding="utf-8").splitlines()
            rows = [json.loads(line) for line in lines if line.strip()]
        except (OSError, ValueError):
            rows = []
        for row in rows:
            if isinstance(row, dict) and all(isinstance(row.get(key), str) for key in ("task", "file", "sha256")):
                self.rows.setdefault(row["sha256"], []).append(row)

    def holds(self, row: dict) -> bool:
        if row.get("location", "archive") != "archive":
            return False
        home, stored = self.root / row["task"], self.root / row["task"] / row["file"]
        if stored not in self.known:
            self.known[stored] = (not home.is_symlink() and _plain_file(stored) and home.resolve() in stored.resolve().parents
                                  and _sha256(stored) == row["sha256"])
        return self.known[stored]

    def _replacement(self, row: dict) -> tuple[bool, str]:
        """(the later task's accepted picture is there, what to say) of an accepted row."""
        by = row.get("replaced_by")
        if not (isinstance(by, dict) and isinstance(by.get("task"), str) and isinstance(by.get("part"), str)):
            return False, "is accepted (final) in the task's archive and not in the shared masters/: install it, or note the later task that replaced it (image_archive.py replaced)"
        new = [r for rows in self.rows.values() for r in rows if r["task"] == by["task"] != self.task and r.get("status") == "final"
               and r["sha256"] != row["sha256"] and image_archive.shows_part(r, by["part"])]
        if any(self.holds(r) for r in new):
            return True, f"the task's archive holds it as accepted, and {by['task']} replaced it"
        return False, f"is noted as replaced by {by['task']}, whose archive holds no accepted picture of {by['part']}"

    def judge(self, digest: str) -> tuple[bool, str]:
        """(the picture is kept, why); (False, "") when the archive says nothing about it.

        The task's own accepted picture passes only when a later task replaced it or it is the master of an item picture (its
        place is the HD pack, filled from the archive, ARC-UI-6297); its own rejected one passes; else a
        copy of another task's picture passes when that task's archive holds it as final or rejected and this task never
        archived it: it is not this task's result, and nothing is lost with the copy."""
        rows = self.rows.get(digest, [])
        own = [row for row in rows if row["task"] == self.task]
        accepted = [row for row in own if row.get("status") == "final"]
        if accepted:
            if not any(self.holds(row) for row in accepted):
                return False, "is accepted (final) by the task, and no file of its archive holds it as final (missing, changed or never added)"
            items = [name for row in accepted if row.get("kind") == "master" and ITEM_FREE_NAME.match(name := Path(row["file"]).name) and self.holds(row)]
            if any(ITEM_MASTER.match(name) for name in items):
                return True, "the task's archive holds it as an accepted item picture; the HD pack takes it from there"
            if items:
                return True, f"the task's archive holds it as an accepted item picture under the free name {items[0]}; hd_pack.py items-plan does not read that name"
            answers = [self._replacement(row) for row in accepted if self.holds(row)]
            return next((a for a in answers if a[0]), next((a for a in answers if "noted" in a[1]), answers[0]))
        if any(row.get("status") == "rejected" and self.holds(row) for row in own):
            return True, "the task's archive holds it as rejected"
        for status in () if own else ("final", "rejected"):
            for row in sorted(rows, key=lambda r: (r["task"], r["file"])):
                if row["task"] != self.task and row.get("status") == status and self.holds(row):
                    return True, f"a copy of a picture of {row['task']}, whose archive holds it as {status}"
        return False, ""


def _manifest_parts(folder: Path) -> dict[str, dict] | None:
    """File name -> part row of a baked step folder's manifest.json; None when it is no manifest of bake.py."""
    try:
        parts = json.loads((folder / "manifest.json").read_text(encoding="utf-8"))["parts"]
        rows = {f"{part['id']}.png": part for part in parts}
        good = all(isinstance(p["sha256"], str) and isinstance(p["master"]["sha256"], str) and isinstance(p.get("step_picture_sha256", ""), str) for p in parts)
    except (OSError, ValueError, KeyError, TypeError):
        return None
    return rows if good else None


def judge_candidates(main: Path, task: str, target: Path, sets: list[Path]) -> tuple[list[str], list[str]]:
    """ARC-DEV-5388: (why the candidate sets of a task may not go, the pictures that go without being in the shared masters/).
    No refusal means nothing accepted would be lost.

    Compared by content, never by name. A master passes when the shared masters/ holds it, or when the task's archive
    holds it as rejected, or as accepted and replaced by a later task, or when it is a copy of a picture another task's
    archive holds as final or rejected (_Archive.judge). A baked picture passes when it is the one its step manifest names and its
    master (and step picture) passes. Any other file is not recognised and refuses."""
    shared = _shared_masters(main)
    names = set(shared.values())
    archive = _Archive(main, task)
    problems: list[str] = []
    notes: dict[str, str] = {}
    missing: set[str] = set()

    def judge(digest: str, rel: str, name: str) -> None:
        if digest in shared or digest in notes or digest in missing:
            return
        kept, reason = archive.judge(digest)
        if kept:
            notes[digest] = f"{rel} goes: {reason}"
            return
        missing.add(digest)
        if reason:
            problems.append(f"{rel} {reason}")
            return
        why = f"differs from {MASTERS_REL}/{name}" if name in names else f"is not in {MASTERS_REL}/"
        problems.append(f"{rel} {why}")

    for folder in sorted(sets, key=lambda item: (item.name.lower().startswith("baked"), item)):  # masters first: they carry the plain names
        rel_folder = folder.relative_to(target).as_posix()
        if folder.is_symlink():
            problems.append(f"{rel_folder} is a symlink: not recognised")
            continue
        baked = folder.name.lower().startswith("baked")
        manifests: dict[Path, dict[str, dict] | None] = {}
        for base, dirs, files in os.walk(folder):
            here = Path(base)
            problems += [f"{(here / d).relative_to(target).as_posix()} is a symlink: not recognised" for d in sorted(dirs) if (here / d).is_symlink()]
            dirs.sort()
            for name in sorted(files):
                path = here / name
                rel = path.relative_to(target).as_posix()
                if not _plain_file(path):
                    problems.append(f"{rel} is not a plain file: not recognised")
                elif name == ".DS_Store":
                    continue
                elif baked:
                    if here not in manifests:
                        manifests[here] = _manifest_parts(here)
                    rows = manifests[here]
                    if rows is not None and name == "manifest.json":
                        continue
                    part = (rows or {}).get(name)
                    if part is None or part["sha256"] != _sha256(path):
                        problems.append(f"{rel} is not a picture its manifest.json names: not recognised")
                        continue
                    judge(part["master"]["sha256"], f"the master of {rel}", name)
                    if "step_picture_sha256" in part:
                        judge(part["step_picture_sha256"], f"the step picture of {rel}", f"steps/{here.name}/{name}")
                elif path.suffix.lower() in IMAGE_SUFFIXES:
                    judge(_sha256(path), rel, path.relative_to(folder).as_posix())
                elif name == "metrics.json" and any(ITEM_MASTER.match(other) for other in files):
                    continue  # item_batch.py writes these numbers again from the pictures
                elif not (path.suffix == ".json" and here.parent.name == "steps" and _plain_file(path.with_suffix(".png"))):
                    problems.append(f"{rel} is not a picture of a kit set: not recognised")
                elif _sha256(path.with_suffix(".png")) in shared and not _same_file(path, main / MASTERS_REL / "steps" / here.name / name):
                    problems.append(f"{rel}, the record of a shared step picture, is not {MASTERS_REL}/steps/{here.name}/{name}")
    if len(problems) > SHOWN_REFUSALS:
        problems[SHOWN_REFUSALS:] = [f"... and {len(problems) - SHOWN_REFUSALS} more"]
    if problems:
        problems.append("what to do with a named picture: docs/ui/steamwoven-hd-playbook.md, 'The candidate set after the merge'")
    return problems, list(notes.values())


def _candidate_sets(target: Path) -> list[Path]:
    """The outermost masters*/baked* folders at any depth of a task folder."""
    found = []
    for base, dirs, _ in os.walk(target):
        sets = [d for d in dirs if d.lower().startswith(CANDIDATE_PREFIXES)]
        found += [Path(base, d) for d in sets]
        dirs[:] = [d for d in dirs if d not in sets]
    return sorted(found)


def tidy_task(start: Path, task: str, apply: bool, strict: bool = False, held: set[str] | None | bool = False) -> tuple[int, list[str]]:
    """T1: remove the main checkout's local/steamwoven-ui/work/<TASK>/ of a finished task. Refuses when it is or holds protected
    data (ARC-DEV-6941; a list that cannot be used raises ProtectedDataError), a file is open, a
    backup* folder or file is inside, a masters*/baked* candidate set is not safe to delete (judge_candidates), or images are
    inside and archive/<TASK>/ is missing or empty."""
    protected = protected_data.load()
    if not TASK_NAME.fullmatch(task):
        return 2, [f"REFUSED: {task!r} is not a task folder name"]
    main = main_checkout_of(worktree_root(start))
    work = main / WORK_REL
    target = work / task
    if not target.exists() and not target.is_symlink():
        return 0, [f"TIDY task {task}: no {WORK_REL}/{task}/, nothing to remove"]
    # every step down from the main checkout is a real folder, so the resolved path is the plain one
    chain = [main / "local", main / "local/steamwoven-ui", work, target]
    if any(item.is_symlink() for item in chain) or not target.is_dir() or target.resolve() != main.resolve() / WORK_REL / task:
        return 1 if strict else 0, [f"REFUSED task {task}: {WORK_REL}/{task} is not a plain folder of work/ (a symlink on the way or no folder)"]
    rel_target = target.relative_to(main / "local").as_posix()
    refusals = protected.reasons(main / "local", rel_target)
    keep = sorted(
        Path(base, d).relative_to(target).as_posix() + ("/" if d in dirs else "")
        for base, dirs, files in os.walk(target) for d in dirs + files if d.lower().startswith(KEEP_PREFIXES))
    for rel in keep:
        refusals.append(f"holds {rel} (a backup is never deleted): move it to local/steamwoven-ui/backup-pre-{task}/ first")
    sets = _candidate_sets(target)
    problems, notes = judge_candidates(main, task, target, sets) if sets else ([], [])
    refusals += problems
    has_images = any(f.suffix.lower() in IMAGE_SUFFIXES for f in _walk_files(target))
    archive = main / ARCHIVE_REL / task
    if has_images and not _archive_holds_image(main, archive, target):
        refusals.append(f"holds images and {ARCHIVE_REL}/{task}/ is missing or holds no image of its own: archive them first (tools/steamwoven_ui/image_archive.py)")
    open_set = open_paths() if held is False else held
    if open_set is None:
        refusals.append("lsof cannot say which files are open: not removed")
    else:
        hit = _held(target, open_set)
        if hit:
            refusals.append(f"a file is open: {Path(hit).relative_to(target).as_posix() if hit != str(target) else '.'}")
    size = size_of(target)
    why = [f"candidate set {item.relative_to(target).as_posix()}/ ({size_of(item) / 1e6:.1f} MB) {'goes' if not apply else 'went'} too: every "
           f"accepted picture is in {MASTERS_REL}/ or kept in the archive" for item in sets] + notes
    if not refusals:  # again, last before the removal: the checks above can take minutes
        refusals = protected.reasons(main / "local", rel_target)
    if refusals:
        lines = [f"REFUSED task {task} ({size / 1e6:.1f} MB stays): {item}" for item in refusals]
        return (1 if strict else 0), lines
    if apply:
        try:
            shutil.rmtree(target)
        except OSError as error:
            raise TidyError(f"removal failed: {error}") from error
    verb = "removed" if apply else "would remove"
    return 0, why + [f"TIDY task {task} {verb} {WORK_REL}/{task}/, {size / 1e6:.1f} MB freed" + ("" if apply else " (dry run; --apply removes)")]


def scratch_name(path: str) -> str:
    """The Claude scratch folder name of a working directory: every non-alphanumeric UTF-16 unit becomes '-'."""
    return "".join(c if (c.isascii() and c.isalnum()) else "-" * (2 if ord(c) > 0xFFFF else 1) for c in path)


def live_scratch_names(start: Path) -> set[str]:
    """Names of every existing worktree of this repository, every Orca workspace beside it and the current directory."""
    root = worktree_root(start)
    paths = {str(start.resolve()), str(Path.cwd().resolve()), str(root), str(main_checkout_of(root))}
    for line in _git(root, "worktree", "list", "--porcelain").splitlines():
        if line.startswith("worktree "):
            paths.add(line[len("worktree "):])
    # Orca keeps the workspaces of one repository side by side: a live sibling is a live session
    if root.parent.is_dir():
        paths.update(str(p) for p in root.parent.iterdir() if p.is_dir())
    # ... and so are the workspaces of the other repositories Orca keeps beside this one (<workspaces>/<repo>/<workspace>)
    for workspaces in {root.parent.parent, Path.home() / "orca" / "workspaces"}:
        if workspaces.name == "workspaces" and workspaces.is_dir():
            for repo in workspaces.iterdir():
                if repo.is_dir():
                    paths.update(str(p) for p in repo.iterdir() if p.is_dir())
    return {scratch_name(p) for p in paths if Path(p).is_dir()}


def scratch_scope(start: Path) -> tuple[set[str], set[str]]:
    """(dashed names a scratch folder of THIS repository can start with, dashed names of existing neighbours that are not).

    The scope is its Orca workspace root (<workspaces>/<repo>/), every worktree of it and its main checkout. The dashed
    form is ambiguous ('.../arcanum-steamwoven-lab/ws' and '.../arcanum-steamwoven/lab-ws' give one name), so an existing
    sibling folder of a scope root (another repository's workspace folder) claims its names first. A removed project's
    folder cannot be told apart and stays a known limit."""
    root = worktree_root(start)
    main = main_checkout_of(root)
    roots = {str(root), str(main), str(Path.home() / "orca" / "workspaces" / main.name)}
    for line in _git(root, "worktree", "list", "--porcelain").splitlines():
        if line.startswith("worktree "):
            roots.add(line[len("worktree "):])
    if root.parent.parent.name == "workspaces":
        roots.add(str(root.parent))
    mine = {scratch_name(p) for p in roots}
    neighbours = set()
    for p in roots:
        parent = Path(p).parent
        if parent.is_dir() and parent != parent.parent:
            neighbours.update(scratch_name(str(q)) for q in parent.iterdir() if q.is_dir())
    return mine, neighbours - mine


def _in_scope(name: str, scope: tuple[set[str], set[str]]) -> bool:
    mine, neighbours = scope
    hit = [item for item in mine if name == item or name.startswith(item + "-")]
    if not hit:
        return False
    longest = max(len(item) for item in hit)
    # a longer existing neighbour (another repository's folder) that also prefixes the name owns it
    return not any(name == n or name.startswith(n + "-") and len(n) > longest for n in neighbours)


def _is_live(name: str, live: set[str]) -> bool:
    # a session started in a subfolder of a live workspace has the workspace name plus the subfolder
    return any(name == item or name.startswith(item + "-") for item in live)


def _scratch_hold(entry: Path, now: float, open_set: set[str]) -> str:
    """Why a scratch folder must stay ('' when nothing holds it)."""
    newest = 0.0
    for f in _walk_files(entry):
        try:
            newest = max(newest, os.lstat(f).st_mtime)
        except OSError:
            pass
    if newest and now - newest < RECENT_SECONDS:
        return "a file changed in the last 24 hours"
    return "a file is open" if _held(entry, open_set) else ""


def tidy_scratch(start: Path, apply: bool, base: Path | None = None, now: float | None = None,
                 held: set[str] | None | bool = False) -> tuple[int, list[str]]:
    """T3: the Claude scratch folders under /private/tmp/claude-<uid>/ of this repository's workspaces that no longer exist."""
    base = base if base is not None else Path("/private/tmp") / f"claude-{os.getuid()}"
    if not re.fullmatch(r"claude-\d+", base.name):
        return 2, [f"REFUSED: {base} is not a claude-<uid> scratch root"]
    if not base.is_dir() or base.is_symlink():
        return 0, [f"TIDY scratch: no {base.name}/, nothing to remove"]
    now = time.time() if now is None else now
    live = live_scratch_names(start)
    scope = scratch_scope(start)
    open_set = open_paths() if held is False else held
    lines, orphans, total = [], [], 0
    if open_set is None:
        return 1, ["REFUSED scratch: lsof cannot say which files are open: nothing removed"]
    for entry in sorted(base.iterdir()):
        if entry.is_symlink() or not entry.is_dir():
            continue
        if not entry.name.startswith("-"):  # a session folder is a path with '-' for '/'; anything else is not ours
            lines.append(f"skipped {entry.name} (not named after a workspace path: not a session folder, left for the owner)")
            continue
        if not _in_scope(entry.name, scope):  # another project's workspace, Orca's own folder, any other path (ARC-DEV-5137)
            lines.append(f"skipped {entry.name} (not a workspace or worktree path of this repository)")
            continue
        if _is_live(entry.name, live):
            continue
        reason = _scratch_hold(entry, now, open_set)
        if reason:
            lines.append(f"skipped {entry.name} ({reason})")
        else:
            size = size_of(entry)
            total += size
            orphans.append(entry)
            lines.append(f"{'removed' if apply else 'would remove'} {entry.name}/ ({size / 1e6:.1f} MB)")
    gone = 0
    if apply:
        try:
            for entry in orphans:
                # the state may have changed since the listing: look again, with a fresh lsof, right before deleting
                fresh = open_paths() if held is False else held
                reason = "lsof failed" if fresh is None else _scratch_hold(entry, time.time() if now is None else now, fresh)
                if reason:
                    lines.append(f"kept {entry.name} ({reason} just before removal)")
                    continue
                shutil.rmtree(entry)
                gone += 1
        except OSError as error:
            raise TidyError(f"removal failed: {error}") from error
    verb = "removed" if apply else "would remove"
    lines.append(f"TIDY scratch {verb} {gone if apply else len(orphans)} folders, {total / 1e6:.1f} MB" + ("" if apply else " (dry run; --apply removes)"))
    return 0, lines
