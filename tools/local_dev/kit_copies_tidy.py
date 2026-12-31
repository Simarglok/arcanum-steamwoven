"""ARC-DEV-6405: `./arcanum tidy --kit-copies` lists, and with --apply removes, old copies of the shared Steamwoven kit.

The rule is docs/workflow/local-data.md#copies-of-the-shared-kit-arc-dev-6405 (owner decision 2026-12-27): the last three full copies stay, and
the copy of one run stays 14 days. A copy is told by its content, not only by its name: before ARC-DEV-6405 a full copy was called
`backup-pre-<TASK>` too. Of a copy that goes, a master or record whose content is neither in the kit, nor in the image archive, nor in a copy that
stays is named and left where it is, as is every file that is no part of the kit's layout. A copy that is or holds protected data
(ARC-DEV-6941, protected_data.json) stays whole.
"""
from __future__ import annotations

from collections.abc import Iterable
from dataclasses import dataclass, field
import os
from pathlib import Path
import re
import time

from tools.local_dev import protected_data, tidy
from tools.steamwoven_ui.kit import bake, kit_copies, kit_install

KEPT_FULL = 3
PARTIAL_DAYS = 14
NAME = re.compile(r"backup-(?:pre|full)-[A-Za-z0-9._-]*[A-Za-z0-9]")
# Top-level files of a copy that only describe it; they go with the last file they describe.
NOTES = re.compile(r"copy\.json|[A-Za-z0-9._-]+\.sha(?:256)?|backup-check\.txt")
FULL, PARTIAL, OTHER = "full copy", "copy of one run", "of another shape"


@dataclass
class Copy:
    path: Path
    files: list[str]  # below the folder
    made: float
    size: int
    kind: str
    why: str = ""  # why it stays
    keep: dict[str, str] = field(default_factory=dict)  # of a copy that goes: the files that stay, with the reason


def _is_kit_file(name: str) -> bool:
    top = name.split("/", 1)[0]
    return "/" in name and (top in ("masters", "baked") or top == "provenance" or top.startswith("provenance-"))


def _is_full(path: Path, files: set[str]) -> bool:
    """Every file the copy's own list names, or (made by a task before ARC-DEV-6405) every baked picture of all four manifests and the masters of most of them."""
    listed = None
    if kit_copies.FULL_NAME.fullmatch(path.name):
        listed = kit_copies.read_hashes(path / kit_copies.FULL_HASHES)
        return bool(listed) and listed.keys() <= files
    ids: set[str] = set()
    for step in bake.STEPS:
        manifest = bake.read_manifest(path / "baked" / step)
        if manifest is None or not manifest["parts"]:
            return False
        here = {part["id"] for part in manifest["parts"]}
        if any(f"baked/{step}/{part_id}.png" not in files for part_id in here):
            return False
        ids |= here
    return sum(f"masters/{part_id}.png" in files for part_id in ids) * 10 >= len(ids) * 9


def _protected(path: Path, protected: protected_data.ProtectedData) -> str:
    """Why the copy stays whole: it is or holds protected data; '' when it does not."""
    local = path.parents[1]
    return "; ".join(protected.reasons(local, path.relative_to(local).as_posix()))


def read_copy(path: Path, protected: protected_data.ProtectedData) -> Copy:
    files, made, size, odd = [], getattr(path.lstat(), "st_birthtime", 0.0), 0, ""
    def fail(error: OSError) -> None:
        raise error
    for top, folders, names in os.walk(path, onerror=fail):
        for name in folders + names:
            item = Path(top, name)
            info = item.lstat()
            if item.is_symlink():
                odd = f"holds a link, {item.relative_to(path)}"
            elif name in names:
                files.append(item.relative_to(path).as_posix())
                made, size = max(made, info.st_mtime), size + info.st_size
    found = set(files)
    kind = FULL if _is_full(path, found) else PARTIAL if any(_is_kit_file(name) for name in files) else OTHER
    copy = Copy(path, sorted(files), made or path.lstat().st_mtime, size, kind, odd)
    if held := _protected(path, protected):
        copy.why = held
    elif kit_copies.FULL_NAME.fullmatch(path.name) and kind != FULL:
        copy.why = "a full copy that is not complete: look at it"
    elif kind == OTHER:
        copy.why = copy.why or "no copy of the kit's folders"
    return copy


def named_in_tracked_files(root: Path) -> set[str]:
    """The copies a tracked file of origin/main reads or names (a tool with a pinned input); the tests' made-up names count too."""
    return set(NAME.findall(tidy._git(tidy.worktree_root(root), "grep", "-hIE", r"backup-(pre|full)-", "origin/main")))


def _hashes(path: Path, names: Iterable[str]) -> dict[str, str]:
    names = list(names)
    return {name: digest for name, digest in zip(names, kit_copies.hash_files([path / name for name in names])) if digest}


def _judge(copy: Copy, known: set[str], archive: tidy._Archive) -> None:
    """Fill `copy.keep`; the content of a file that stays is added to `known`, so an older copy need not keep it too."""
    def elsewhere(digest: str) -> bool:
        return digest in known or any(row["file"].startswith("final/") and archive.holds(row) for row in archive.rows.get(digest, []))  # local-sweep moves the rest of an archive folder away
    masters = _hashes(copy.path, (name for name in copy.files if _is_kit_file(name) and not name.startswith("baked/")))
    for name, digest in masters.items():
        if not elsewhere(digest):
            copy.keep[name] = "a master" if name.startswith("masters/") and name.endswith(".png") else "a record"
            known.add(digest)
    rows = {f"baked/{step}/{part['id']}.png": [part["master"]["sha256"], *filter(None, [part.get("step_picture_sha256")])] for step in bake.STEPS
            if (manifest := bake.read_manifest(copy.path / "baked" / step)) for part in manifest["parts"]}
    baked = [name for name in copy.files if name.startswith("baked/")]
    manifests = {f"baked/{step}/manifest.json" for step in bake.STEPS}
    unproven = [name for name in baked if name not in manifests and not (name in rows and all(map(elsewhere, rows[name])))]  # made again from its master, or from its own step picture
    for name, digest in _hashes(copy.path, unproven).items():
        if not elsewhere(digest):
            copy.keep[name] = "a baked picture whose master is not known"
            known.add(digest)
    for name in copy.files:
        if not _is_kit_file(name) and not ("/" not in name and NOTES.fullmatch(name)):
            copy.keep[name] = "no file of the kit"
    if copy.keep:
        copy.keep.update({name: "describes the copy" for name in copy.files if "/" not in name and NOTES.fullmatch(name)})


def plan(root: Path, copies: list[Copy], now: float, named: set[str], open_set: set[str]) -> list[Copy]:
    """Decide in place which copies stay (`why`) and what stays of the others (`keep`); the ones that go, newest first."""
    copies.sort(key=lambda copy: copy.made, reverse=True)
    full = [copy for copy in copies if copy.kind == FULL and not copy.why]
    for place, copy in enumerate(full[:KEPT_FULL], 1):
        copy.why = f"full copy {place} of the last {KEPT_FULL}"
    for copy in copies:
        if copy.why:
            continue
        if copy.kind == PARTIAL and now - copy.made < PARTIAL_DAYS * 86400:
            copy.why = f"younger than {PARTIAL_DAYS} days"
        elif copy.path.name in named:
            copy.why = "a tracked file names it"
        elif held := tidy._held(copy.path, open_set):
            copy.why = f"in use: {held}"
    going = [copy for copy in copies if not copy.why]
    if going:
        known = set(kit_copies.tree(root).values())
        for copy in copies:
            if copy.why:
                known.update(_hashes(copy.path, copy.files).values())
        archive = tidy._Archive(root.parents[1], "")
        for copy in going:
            _judge(copy, known, archive)
    return going


def _remove(copy: Copy) -> None:
    """Remove the files that were judged, then the empty folders; a file that came since stays, and so does its folder."""
    for name in copy.files:
        if name not in copy.keep:
            (copy.path / name).unlink()
    for top, _, _ in os.walk(copy.path, topdown=False):
        if not os.listdir(top):
            os.rmdir(top)


def tidy_kit_copies(start: Path, apply: bool, *, now: float | None = None, open_paths=tidy.open_paths, named: set[str] | None = None) -> tuple[int, list[str]]:
    """(exit code, lines). The dry run takes no lock; --apply decides and removes under the kit's lock, so no install runs meanwhile."""
    protected = protected_data.load()  # a list that cannot be used raises: nothing is looked at
    root = tidy.main_checkout_of(tidy.worktree_root(start)) / "local" / "steamwoven-ui"
    if not root.is_dir() or root.is_symlink():
        return 0, ["TIDY kit copies: no local/steamwoven-ui/, nothing to remove"]
    if not apply:
        return _run(start, root, False, now, open_paths, named, protected)
    try:
        with kit_install.kit_lock(root):
            return _run(start, root, True, now, open_paths, named, protected)
    except kit_copies.InstallError as error:
        return 1, [f"REFUSED kit copies: {error}"]


def _run(start: Path, root: Path, apply: bool, now: float | None, open_paths, named: set[str] | None,
         protected: protected_data.ProtectedData) -> tuple[int, list[str]]:
    now = time.time() if now is None else now
    open_set = open_paths()
    if open_set is None:
        return 1, ["REFUSED kit copies: lsof cannot say which files are open: nothing removed"]
    lines, copies = [], []
    for path in sorted(root.glob("backup-*")):
        if path.is_symlink() or not path.is_dir() or not NAME.fullmatch(path.name):
            lines.append(f"skipped {path.name} (not named like a copy of the kit)")
            continue
        try:
            copies.append(read_copy(path, protected))
        except (OSError, kit_copies.InstallError) as error:
            lines.append(f"skipped {path.name} (cannot be read: {error})")
    going = plan(root, copies, now, named_in_tracked_files(start) if named is None else named, open_set)
    freed, whole, failed = 0, 0, 0
    for copy in copies:
        head = f"{copy.path.name}/ ({copy.kind} of {time.strftime('%Y-%m-%d %H:%M', time.localtime(copy.made))}, {copy.size / 1e6:.1f} MB)"
        if copy.why:
            lines.append(f"kept {head}: {copy.why}")
            continue
        goes = [name for name in copy.files if name not in copy.keep]
        if not goes:
            lines.append(f"kept {head}: only files that exist nowhere else are left in it")
            continue
        size = sum((copy.path / name).lstat().st_size for name in goes)
        if apply:
            fresh = open_paths()  # looked at again right before the removal
            held = "lsof failed" if fresh is None else tidy._held(copy.path, fresh)
            try:
                if held:
                    raise OSError(f"in use: {held}")
                if held := _protected(copy.path, protected):
                    raise OSError(held)
                _remove(copy)
            except OSError as error:
                failed += 1
                lines.append(f"FAILED {head}: {error}")
                continue
        freed += size
        whole += not copy.keep
        verb = "removed" if apply else "would remove"
        lines.append(f"{verb} {head}" + (f": {len(goes)} files, {size / 1e6:.1f} MB; {len(copy.keep)} files stay" if copy.keep else ""))
        lines += [f"    stays {name} ({why})" for name, why in sorted(copy.keep.items()) if why != "describes the copy"]
    lines.append(f"TIDY kit copies {'removed' if apply else 'would remove'} {whole} of {len(copies)} copies whole and {len(going) - whole - failed} but for the files named, {freed / 1e6:.1f} MB"
                 + (f"; {failed} FAILED" if failed else "") + ("" if apply else " (dry run; --apply removes)") + "; copies made as clones free less")
    return (1 if failed else 0), lines
