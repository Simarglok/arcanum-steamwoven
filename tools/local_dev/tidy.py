"""ARC-DEV-4427: list or remove the git-ignored .NET build outputs (bin/ and obj/) of one worktree.

Dry run by default. Only directories named bin or obj that git reports as ignored, hold no tracked file and lie
inside the worktree are removed. Never the main checkout, never artifacts/, local/, research-private/, toolkit/ or .worktrees/.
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


def tidy(start: Path, apply: bool) -> tuple[int, list[str]]:
    """Return (exit code, lines to print)."""
    root = worktree_root(start)
    if is_main_checkout(root):
        return 2, [f"REFUSED: {root} is the owner's main checkout; tidy runs only in a task worktree."]
    found = candidates(root)
    lines, total = [], 0
    for path in found:
        size = size_of(path)
        total += size
        lines.append(f"{'removed' if apply else 'would remove'} {path.relative_to(root).as_posix()}/ ({size / 1e6:.1f} MB)")
        if apply:
            shutil.rmtree(path)
    verb = "removed" if apply else "would remove"
    lines.append(f"TIDY {verb} {len(found)} directories, {total / 1e6:.1f} MB" + ("" if apply else " (dry run; --apply removes)"))
    return 0, lines
