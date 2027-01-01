"""ARC-DEV-6953: how much space deleting a folder would free, when APFS clones share their blocks (docs/workflow/local-data.md).

Two files with the same physical first block are clones, so their space comes back only when all of them go. macOS also says how many
clones a file has, which shows a clone outside the scanned folders. Opens files to ask for the block, never reads their content and
never writes. Off macOS and off APFS the answer is None, "unknown". Not seen: blocks shared in part (a clone
changed later counts as shared whole, or as not shared at all when its first block was changed) and local snapshots, which hold deleted
space until they expire.
"""
from __future__ import annotations

from collections.abc import Collection, Hashable, Iterable, Mapping
import ctypes
from dataclasses import dataclass, field
import os
from pathlib import Path
import stat
import struct
import sys
from typing import NamedTuple, TypeVar

F_LOG2PHYS_EXT = 65  # <sys/fcntl.h>
LOG2PHYS = struct.Struct("=Iqq")  # flags, contiguous bytes, offset: in the file when asked, on the disk in the answer
# getattrlist(2): five attribute groups, of which the last one (forkattr) names the extended attributes
CLONE_ATTRIBUTES = struct.pack("=HHIIIII", 5, 0, 0, 0, 0, 0, 0x100 | 0x1000)  # ATTR_CMNEXT_CLONEID, ATTR_CMNEXT_CLONE_REFCNT
CLONE_ANSWER = struct.Struct("=IQI")  # length of the answer, clone id, files with this id
CLONE_OPTIONS = 0x1 | 0x20  # FSOPT_NOFOLLOW, FSOPT_ATTR_CMN_EXTENDED
STATFS_TYPE = 72  # offset of f_fstypename in struct statfs
Label = TypeVar("Label", bound=Hashable)


class File(NamedTuple):
    path: str
    size: int  # allocated bytes
    node: tuple[int, int]
    links: int
    key: tuple | None  # files with the same key share their blocks; None: nobody can say
    clone: int
    clones: int  # how many files have this clone id, wherever they are


@dataclass
class Scan:
    files: list[File] = field(default_factory=list)
    unclear: int = 0  # files on APFS whose first block could not be told: counted as shared with nobody
    unreadable: int = 0  # folders and files that could not be looked at


def filesystem(path: str) -> str:
    """The type of the file system that holds the path, '' when this is no macOS or it does not say."""
    if sys.platform != "darwin":
        return ""
    libc = ctypes.CDLL(None)
    call = getattr(libc, "statfs$INODE64", None) or libc.statfs
    answer = ctypes.create_string_buffer(4096)
    return ctypes.string_at(ctypes.addressof(answer) + STATFS_TYPE).decode("ascii", "replace") if call(os.fsencode(path), answer) == 0 else ""


def first_block(path: str) -> int | None:
    """Where on the disk the file begins; None when the system does not say (a compressed file, no permission)."""
    import fcntl  # not on Windows
    try:
        handle = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    except OSError:
        return None
    try:
        place = LOG2PHYS.unpack(fcntl.fcntl(handle, F_LOG2PHYS_EXT, LOG2PHYS.pack(0, 1, 0)))[2]
    except OSError:
        return None
    finally:
        os.close(handle)
    return place if place > 0 else None


def clone_count(path: str) -> tuple[int, int]:
    """(clone id, how many files have it); (0, 1) when the system does not say."""
    answer = ctypes.create_string_buffer(64)
    call = ctypes.CDLL(None).getattrlist
    if call(os.fsencode(path), CLONE_ATTRIBUTES, answer, ctypes.c_size_t(len(answer)), ctypes.c_ulong(CLONE_OPTIONS)) != 0:
        return 0, 1
    length, clone, clones = CLONE_ANSWER.unpack_from(answer.raw)
    return (clone, clones) if length == CLONE_ANSWER.size and clone else (0, 1)


def outermost(roots: Iterable[Path]) -> list[str]:
    """The real places of the roots, without those that lie in another one."""
    places = sorted({os.path.realpath(root) for root in roots})
    return [place for place in places if not any(str(above) in places for above in Path(place).parents)]


def scan(roots: Iterable[Path]) -> Scan:
    """Every plain file below the roots that takes space. A root may be a link; links below it are not followed."""
    found = Scan()
    apfs: dict[int, bool] = {}

    def add(path: str, info: os.stat_result) -> None:
        if not stat.S_ISREG(info.st_mode) or not info.st_blocks:  # a file that is only in iCloud takes no space either
            return
        if info.st_dev not in apfs:
            apfs[info.st_dev] = filesystem(path) == "apfs"
        node, key, clone, clones = (info.st_dev, info.st_ino), None, 0, 1
        if apfs[info.st_dev]:
            block = first_block(path)
            clone, clones = clone_count(path)
            key = ("node", *node) if block is None else ("block", info.st_dev, block)
            found.unclear += block is None
        found.files.append(File(path, info.st_blocks * 512, node, info.st_nlink, key, clone, clones))

    for root in outermost(roots):
        try:
            info = os.lstat(root)
        except FileNotFoundError:
            continue
        except OSError:
            found.unreadable += 1
            continue
        add(root, info)
        pending = [root] if stat.S_ISDIR(info.st_mode) else []
        while pending:
            try:
                with os.scandir(pending.pop()) as entries:
                    for entry in entries:
                        try:
                            if entry.is_dir(follow_symlinks=False):
                                pending.append(entry.path)
                            else:
                                add(entry.path, entry.stat(follow_symlinks=False))
                        except FileNotFoundError:
                            continue  # removed by its owner meanwhile
                        except OSError:
                            found.unreadable += 1
            except FileNotFoundError:
                continue
            except OSError:
                found.unreadable += 1
    return found


def _groups(found: Scan) -> dict[tuple, list[File]]:
    groups: dict[tuple, list[File]] = {}
    for file in found.files:
        if file.key is not None:
            groups.setdefault(file.key, []).append(file)
    return groups


def taken(found: Scan) -> int | None:
    """The space of all scanned files, shared blocks counted once."""
    if any(file.key is None for file in found.files):
        return None
    return sum(max(file.size for file in group) for group in _groups(found).values())


def _shared_outside(group: list[File]) -> bool:
    """Whether a hard link or a clone of one of these files is none of them."""
    names: dict[tuple[int, int], int] = {}
    clones: dict[int, set[tuple[int, int]]] = {}
    for file in group:
        names[file.node] = names.get(file.node, 0) + 1
        clones.setdefault(file.clone, set()).add(file.node)
    return any(names[file.node] < file.links or len(clones[file.clone]) < file.clones for file in group)


def freed(found: Scan, sets: Mapping[Label, Collection[Path]]) -> dict[Label, int | None]:
    """For each named set of files and folders: the bytes that come back when exactly this set is deleted. None: unknown.

    Every path must lie below a root of the scan. Files whose blocks another file outside the set also holds do not count."""
    named: dict[str, set[Label]] = {}
    for label, paths in sets.items():
        for path in paths:
            named.setdefault(os.path.realpath(path), set()).add(label)
    folders: dict[str, frozenset[Label]] = {}

    def labels(path: str) -> frozenset[Label]:
        """The sets that hold the folder."""
        if path not in folders:
            above = os.path.dirname(path)
            folders[path] = (labels(above) if above != path else frozenset()) | named.get(path, set())
        return folders[path]

    def holders(path: str) -> frozenset[Label]:
        above = labels(os.path.dirname(path))
        return above | named[path] if path in named else above

    result: dict[Label, int | None] = dict.fromkeys(sets, 0)
    for file in found.files:
        if file.key is None:
            for label in holders(file.path):
                result[label] = None
    for group in _groups(found).values():
        common = frozenset.intersection(*(holders(file.path) for file in group))
        if common and not _shared_outside(group):
            size = max(file.size for file in group)
            for label in common:
                if (before := result[label]) is not None:
                    result[label] = before + size
    return result
