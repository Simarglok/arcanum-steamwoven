"""ARC-DEV-4427, ARC-DEV-4541: list or remove the regenerable git-ignored caches of one worktree.

Dry run by default. Removed with --apply, each only when git reports it ignored, it holds no tracked file and it lies
inside the worktree: .NET build outputs (bin/, obj/ beside a project file), Godot .godot/ beside a project.godot,
__pycache__/ and .pytest_cache/, the two worktree-local tool virtual environments (REGENERABLE_PATHS) and
.claude/settings.json when byte-identical to the main checkout's copy. Every other ignored path is reported with its size
as "blocks Orca cleanup" (--strict: exit 1). Never the main checkout; never artifacts/, research-private/, toolkit/,
.worktrees/ or the rest of local/.
"""
from __future__ import annotations

import os
from pathlib import Path
import shutil
import subprocess

TARGET_NAMES = {"bin", "obj"}
PROTECTED_TOP = {"artifacts", "local", "research-private", "toolkit", ".worktrees", ".git", ".claude"}
# Never searched at any depth: other sessions' worktrees, virtualenvs, package folders.
SKIP_DIRS = {".git", ".claude", ".worktrees", ".venv", "venv", "node_modules", "artifacts", "local", "research-private", "toolkit"}
PROJECT_SUFFIXES = (".csproj", ".fsproj", ".vbproj", ".sln")


# Worktree-local tool environments the launcher recreates on use: exact path -> the command that recreates it.
REGENERABLE_PATHS = {
    "local/original-oracle/venv": "./arcanum oracle ... (tools/original-oracle/oracle.py rebuilds it from its lock)",
    "local/hd-font/venv": "python3 tools/hd_font/hd_font.py ... (rebuilds it from its lock)",
}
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
        if path.is_dir() and not path.is_symlink() and (path / "pyvenv.cfg").is_file() and _is_ignored_untracked(root, rel + "/"):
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
