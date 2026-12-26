"""The source files under a folder, its subfolders included: what a check that reads the sources of a project lists them with.

A list of one level (`folder.glob("*.cs")`) misses a file as soon as it lies in a topic folder (docs/architecture/source-folders.md),
and the check stays green (ARC-DEV-5895).
"""
from __future__ import annotations

from fnmatch import fnmatchcase
import os
from pathlib import Path

BUILT = frozenset({"bin", "obj", ".godot"})  # what a build or Godot writes beside the sources


def source_files(folder: Path, pattern: str = "*.cs") -> list[Path]:
    """The files under `folder` at any depth whose name fits `pattern`, sorted, without build output."""
    found = []
    for base, folders, names in os.walk(folder):
        folders[:] = [name for name in folders if name not in BUILT]
        found += [Path(base, name) for name in names if fnmatchcase(name, pattern)]
    return sorted(found)
