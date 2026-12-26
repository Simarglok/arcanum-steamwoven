#!/usr/bin/env python3
"""Moves the source files of a project into the topic folders of docs/architecture/source-folders.csv and rewrites every place that
cites their paths (ARC-DEV-5904; the rule and the folders' meaning: docs/architecture/source-folders.md).

    python3 -B tools/local_dev/move_sources.py World             # one project: World, Session or Godot (the game client)
    python3 -B tools/local_dev/move_sources.py World --dry-run   # what it would do; the exit code is 1 when there is something

A second run changes nothing. After a merge conflict take the other side's files as they are, `git add` them and run it again (it
refuses while a file is unmerged): it moves only what is not in its folder yet and points every citation, old or new, at the file's folder. It changes no namespace and no type.

What is rewritten in every tracked text file: the path `Arcanum.World/Name.cs` in any form (with `src/` or `../` before it, without `.cs`, with
`.cs.uid`), a pattern `Arcanum.World/Name*`, which gets `*/` for the folder, a scene's `res://Name.cs` and the Python forms of
CONSTANT_PATH. A permalink or `COMMIT:path` keeps the path it had in that commit,
`Arcanum.World/Type#Method` names a type and gets no folder, and the list NAMES_ONLY names files without their folders.
"""
from __future__ import annotations

import argparse
from collections.abc import Iterable, Mapping
import csv
from fnmatch import fnmatchcase
import io
from pathlib import Path, PurePosixPath
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
MAP = "docs/architecture/source-folders.csv"
PROJECTS = ("World", "Session", "Godot")
AT_ROOT = "."
SORTED = "docs/verification/address-methods.csv"  # its test wants the rows in the order of file and member
NAMES_ONLY = "tests/Arcanum.Session.Tests/Architecture/code-structure.tsv"  # names a file as PROJECT/NAME without its folder, so a move leaves its lines valid
Rules = Mapping[str, tuple[tuple[str, str], ...]]  # project -> (name pattern, folder)

CITED = re.compile(r"(?P<head>\bArcanum\.(?P<project>World|Session|Godot)/)(?P<folder>(?:[A-Za-z]+|\*)/)?(?P<name>[A-Za-z_][A-Za-z0-9_.]*\*?)")
PINNED = re.compile(r"(?:(?:blob|tree)/[0-9a-f]{7,40}/|\b[0-9a-f]{7,40}:)(?:src/)?$")  # what stands before a path of a named commit
TYPE_MEMBER = re.compile(r"#[A-Za-z_]")  # `Arcanum.World/Type#Method` (the script call-site census) names a type, not a file: it has no folder
SCENE = re.compile(r"(?P<head>res://)(?P<folder>[A-Za-z]+/)?(?P<name>[A-Za-z_][A-Za-z0-9_.]*\.cs)\b")
CONSTANT_PATH = re.compile(r"(?P<head>(?:\b_C \+|\bPROJECT /|\b(?:CLIENT|client) [/+]|\"Arcanum\.Godot\" /) \")(?P<folder>(?:[A-Za-z]+|\*)/)?(?P<name>[A-Za-z_][A-Za-z0-9_.]*\*?)(?=\")")


class MoveError(Exception):
    pass


def read_rules(text: str) -> Rules:
    rules: dict[str, list[tuple[str, str]]] = {project: [] for project in PROJECTS}
    for row in csv.DictReader(io.StringIO(text)):
        project, pattern, folder = row["project"], row["files"], row["folder"]
        if project not in rules or not re.fullmatch(r"[A-Z][A-Za-z]*|\.", folder):
            raise MoveError(f"{MAP}: bad row {project},{pattern},{folder}")
        rules[project].append((pattern, folder))
    return {project: tuple(rows) for project, rows in rules.items()}


def rule_of(rules: Rules, project: str, name: str) -> tuple[str, str]:
    """The row of a file name: the pattern with the most characters besides `*`."""
    hits = [(len(pattern.replace("*", "")), pattern, folder) for pattern, folder in rules[project] if fnmatchcase(name, pattern)]
    if not hits:
        raise MoveError(f"{MAP} names no folder for {name} of Arcanum.{project}: add a row (the rule: docs/architecture/source-folders.md)")
    best = [hit for hit in hits if hit[0] == max(hits)[0]]
    if len(best) > 1:
        raise MoveError(f"{MAP}: {name} of Arcanum.{project} fits {' and '.join(pattern for _, pattern, _ in best)} equally")
    return best[0][1], best[0][2]


def places(rules: Rules, files: Iterable[str], project: str) -> dict[str, tuple[str, str]]:
    """File name without `.cs` -> (its path now, its path under the map), for every .cs file of a project."""
    home, found = f"src/Arcanum.{project}/", {}
    for path in files:
        if not path.startswith(home) or not path.endswith(".cs"):
            continue
        name = PurePosixPath(path).name
        folder = rule_of(rules, project, name)[1]
        if name[:-3] in found:
            raise MoveError(f"two files of Arcanum.{project} are named {name}: a citation could mean either")
        found[name[:-3]] = (path, home + ("" if folder == AT_ROOT else folder + "/") + name)
    return found


def rewrite(path: str, text: str, targets: Mapping[str, Mapping[str, str]]) -> str:
    """`text` of the file `path` with its citations pointing at `targets` (project -> file name without `.cs` -> folder)."""
    def cited(match: re.Match[str], project: str) -> str:
        known = targets.get(project)
        if known is None or PINNED.search(text, max(0, match.start() - 60), match.start()):
            return match[0]
        name = match["name"]
        if name.endswith("*"):
            folders = {folder for stem, folder in known.items() if fnmatchcase(stem, name)}
            if not folders or match["folder"]:
                return match[0]
            if AT_ROOT in folders and len(folders) > 1:
                raise MoveError(f"{path}: {match[0]} means files of the root and of folders; name them one by one")
            return match[0] if folders == {AT_ROOT} else f"{match['head']}*/{name}"
        stem = re.sub(r"\.cs(?:\.uid)?\.*$|\.+$", "", name)
        if stem not in known:
            return match[0]
        if stem == name and TYPE_MEMBER.match(text, match.end()):
            return match["head"] + name
        folder = known[stem]
        return match["head"] + ("" if folder == AT_ROOT else folder + "/") + name

    text = CITED.sub(lambda match: cited(match, match["project"]), text)
    if path.startswith("src/Arcanum.Godot/") and path.endswith(".tscn"):
        text = SCENE.sub(lambda match: cited(match, "Godot"), text)
    if path.startswith("tools/") and path.endswith(".py"):
        text = CONSTANT_PATH.sub(lambda match: cited(match, "Godot"), text)
    return text


def in_order(text: str) -> str:
    """The lines of the SORTED register by file and member, as its test compares them; another shape stays as it is."""
    header, *lines = text.splitlines(keepends=True)
    if header.split(",")[:2] != ["file", "member"]:
        return text
    if any(re.match(r"<{7}|={7}|>{7}", line) for line in lines):
        raise MoveError(f"{SORTED} holds merge-conflict markers: resolve them first")
    if lines and not lines[-1].endswith("\n"):
        lines[-1] += "\n"
    return "".join([header, *sorted(lines, key=lambda line: next(csv.reader([line]))[:2])])


def git(root: Path, *arguments: str) -> str:
    done = subprocess.run(("git", "-C", str(root), *arguments), capture_output=True, text=True, check=False)
    if done.returncode != 0:
        raise MoveError(f"git {arguments[0]} failed: {done.stderr.strip()}")
    return done.stdout


def run(root: Path, projects: Iterable[str], dry_run: bool = False) -> tuple[int, int]:
    """Moves the files and rewrites the citations of `projects`; the number of moved files (`.uid` files not counted) and of rewritten ones."""
    if unmerged := git(root, "diff", "--name-only", "--diff-filter=U").splitlines():
        raise MoveError(f"{unmerged[0]} is unmerged: resolve the conflict and git add it first")
    rules = read_rules((root / MAP).read_text(encoding="utf-8"))
    files = [name for name in git(root, "ls-files", "-z").split("\0") if name]
    found = {project: places(rules, files, project) for project in projects}
    targets = {project: {stem: PurePosixPath(new).parent.name if new.count("/") > 2 else AT_ROOT for stem, (_, new) in stems.items()}
               for project, stems in found.items()}
    tracked, moves, count = set(files), {}, 0
    for old, new in (pair for stems in found.values() for pair in stems.values() if pair[0] != pair[1]):
        count += 1
        for suffix in ("", ".uid"):
            if old + suffix in tracked:
                moves[old + suffix] = new + suffix
    taken = [new for new in moves.values() if (root / new).exists()]
    if taken:
        raise MoveError(f"{taken[0]} exists already")
    texts = {}
    for path in files:  # every text is read and rewritten in memory first, so an error leaves the tree as it was
        if path in (MAP, NAMES_ONLY) or not (root / path).is_file() or (root / path).is_symlink():
            continue
        try:
            text = (root / path).read_bytes().decode("utf-8")
        except UnicodeDecodeError:
            continue
        changed = rewrite(path, text, targets)
        if changed != text:
            changed = in_order(changed) if path == SORTED else changed
            texts[path] = changed
    if not dry_run:
        by_folder: dict[str, list[str]] = {}
        for old, new in moves.items():
            by_folder.setdefault(str(PurePosixPath(new).parent), []).append(old)
        for path, text in texts.items():
            (root / path).write_bytes(text.encode("utf-8"))
        for folder, olds in by_folder.items():
            (root / folder).mkdir(exist_ok=True)
            git(root, "mv", "--", *olds, folder + "/")
    return count, len(texts)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("project", nargs="+", choices=PROJECTS)
    parser.add_argument("--dry-run", action="store_true", help="count, change nothing")
    arguments = parser.parse_args(argv)
    try:
        moved, rewritten = run(ROOT, arguments.project, arguments.dry_run)
    except MoveError as error:
        print(f"move_sources: {error}", file=sys.stderr)
        return 2
    print(f"move_sources: {moved} source files {'to move' if arguments.dry_run else 'moved'}, citations in {rewritten} files "
          f"{'to rewrite' if arguments.dry_run else 'rewritten'}")
    return 1 if arguments.dry_run and (moved or rewritten) else 0


if __name__ == "__main__":
    sys.exit(main())
