"""ARC-DEV-5840: which `dotnet` runs of the launch queue are known to be short, and whether the memory lets one more start.

The queue (run_queue.py) gives one such run a place beside its two ordinary dotnet places. A run is known to be short
when its command is of a kind this module names (`kind_of_command`) and the queue's history holds enough finished runs of
that kind that were short (`is_short`). The estimate a caller declares is not read: most runs declare none. The rule is
docs/workflow/toolchain.md#dotnet-memory-limits-arc-dev-300.
"""
from __future__ import annotations

import ctypes
import json
import math
from pathlib import Path
import re
import shlex
import sys
from typing import Any, Callable, Iterable, Sequence

BUILD, TEST = "build", "test"
SHORT_SECONDS = 60.0  # a kind is short when SHORT_SHARE of its runs end within this; a run in the short place older than this counts as an ordinary one
SHORT_SHARE = 0.9
MIN_RUNS = 20  # fewer finished runs of a kind than this: its length is unknown
MAX_RUNS = 200  # the newest runs of a kind that are read
# The least free memory (`memory_pressure -Q`, percent) at which the short place opens, beside a normal pressure level.
MIN_FREE_PERCENT = 35
NORMAL_PRESSURE = 1  # kern.memorystatus_vm_pressure_level: 1 normal, 2 warning, 4 critical

SHELLS = frozenset({"sh", "bash", "zsh"})
SOLUTIONS = frozenset({".sln", ".slnx", ".slnf"})
SHELL_SCRIPT = re.compile(r"-[a-z]*c")
NAMED = re.compile(r"(?:^|[&(\s])(?:FullyQualifiedName|ClassName|Name)\s*[~=]")


def _parts(command: Sequence[str]) -> list[list[str]] | None:
    """The simple commands of a run: itself, or those a shell script given with `-c` joins with `&&` or `;`. None for
    anything else (a script file, a loop, a pipe, a redirection, a variable outside the program's own path)."""
    if len(command) == 3 and Path(command[0]).name in SHELLS and SHELL_SCRIPT.fullmatch(command[1]):
        if "\n" in command[2]:
            return None
        lexer = shlex.shlex(command[2], posix=True, punctuation_chars=True)
        lexer.whitespace_split, lexer.commenters = True, ""
        parts: list[list[str]] = [[]]
        try:
            for token in lexer:
                if token in ("&&", ";"):
                    parts.append([])
                elif not token.strip("();<>|&") or "`" in token or ("$" in token and parts[-1]):
                    return None
                else:
                    parts[-1].append(token)
        except ValueError:  # an open quote
            return None
        return parts[:-1] if len(parts) > 1 and not parts[-1] else parts
    return [list(command)]


def _narrow(arguments: Sequence[str]) -> bool:
    """`dotnet test` of one project with a filter that names tests in each of its alternatives (how many it matches is not
    known). A solution, or a folder that holds one, is not one project."""
    if not arguments or arguments[0].startswith("-") or Path(arguments[0]).suffix in SOLUTIONS:
        return False
    if any(path.suffix in SOLUTIONS for path in Path(arguments[0]).glob("*.sln*")):
        return False
    for index, argument in enumerate(arguments):
        name, equals, value = argument.partition("=")
        if name == "--filter":
            value = value if equals else (arguments[index + 1] if index + 1 < len(arguments) else "")
            return all(NAMED.search(alternative) for alternative in value.split("|"))
    return False


def kind_of_command(command: Sequence[str]) -> str | None:
    """BUILD for restores and builds only, TEST for one filtered test of one project (after builds or not), else None."""
    parts = _parts(command)
    if not parts:
        return None
    tests = 0
    for part in parts:
        if len(part) < 2 or Path(part[0]).name != "dotnet" or part[1] not in ("restore", "build", "test"):
            return None
        if part[1] == "test":
            tests += 1
            if tests > 1 or not _narrow(part[2:]):
                return None
    return TEST if tests else BUILD


def is_short(kind: str | None, lines: Iterable[str]) -> bool:
    """Whether the queue history (its lines, oldest first) shows the kind to be short. Only runs that succeeded count: a
    failed one ends early. An entry of an older wrapper names no kind and is not read, so the place opens once
    MIN_RUNS runs of the kind have ended."""
    if kind is None:
        return False
    seconds = []
    for line in lines:
        if '"dotnetKind"' not in line:
            continue
        try:
            entry = json.loads(line)
            if entry.get("dotnetKind") == kind and entry.get("exit") == 0 and entry.get("startedAt"):
                seconds.append(float(entry["endedAt"]) - float(entry["startedAt"]))
        except (ValueError, TypeError, KeyError, AttributeError):
            continue
    newest = sorted(seconds[-MAX_RUNS:])
    return len(newest) >= MIN_RUNS and newest[math.ceil(SHORT_SHARE * len(newest)) - 1] <= SHORT_SECONDS


def _sysctl(name: str) -> int | None:
    """One integer of sysctl, read in this process: the queue asks under its lock, four times a second."""
    if sys.platform != "darwin":
        return None
    value, size = ctypes.c_int(0), ctypes.c_size_t(ctypes.sizeof(ctypes.c_int))
    try:
        failed = ctypes.CDLL(None).sysctlbyname(name.encode(), ctypes.byref(value), ctypes.byref(size), None, ctypes.c_size_t(0))
    except (OSError, AttributeError):
        return None
    return value.value if failed == 0 and size.value == ctypes.sizeof(ctypes.c_int) else None


def memory_allows(read: Callable[[str], Any] = _sysctl) -> bool:
    """Whether one more run may start: the pressure level is normal and MIN_FREE_PERCENT is free. Unreadable: no."""
    level, free = read("kern.memorystatus_vm_pressure_level"), read("kern.memorystatus_level")
    return level == NORMAL_PRESSURE and free is not None and free >= MIN_FREE_PERCENT
