"""ARC-DEV-6951: whose a working folder of local/ is, by its name; and no tool makes one whose name does not say it.

`owners` is the one rule for old and new names (`./arcanum local-sweep`, `./arcanum tidy --task`). `refusal` is asked by every tool
that makes a folder in WORKING or `pack-out/`: a new name holds a task code (`ARC-UI-6951-buttons`), an existing folder goes on as it is.
Standard library only; docs/workflow/local-data.md#names-of-working-folders-arc-dev-6951.
"""
from __future__ import annotations

from collections.abc import Collection
from pathlib import Path
import re

BATCHES = ("inbox", "outbox", "codex-work")  # one batch has the same name in all three
WORKING = (*BATCHES, "work")  # below local/steamwoven-ui/
PACK_OUT = "pack-out"  # below local/, the staging builds of the HD pack
STANDING = {"interface-redraw-4x"}  # the staging build of the pack itself (docs/workflow/hd-pack.md), of no single task
CODE = re.compile(r"(?<![A-Za-z0-9])ARC-[A-Z]+-(\d{4,})(?![A-Za-z0-9])", re.IGNORECASE)
BARE = re.compile(r"(?<![A-Za-z0-9])\d{4,}(?![A-Za-z0-9])")
ISSUE_IN_NAME = re.compile(r"(?<!\d)\d{4,}(?!\d)")
# Numbers that are an issue only with a task code before them: a date in the name, a year, a picture or screen size.
DATE = re.compile(r"(?<!\d)20\d\d[-_.]\d\d(?:[-_.]\d\d)?(?!\d)")
NO_ISSUES = {*range(2020, 2040), 1024, 1080, 1152, 1200, 1280, 1366, 1440, 1536, 1600, 1680, 1920, 2048, 2160, 2560, 3072, 3200, 3440, 3840, 4096}


def owners(name: str, issues: Collection[int]) -> tuple[set[int], set[int]]:
    """(the issues whose folder this is, every other number of an issue in the name).

    A task code decides. Without one a number that stands alone counts when there is such an issue and it is no date, year or usual size. A further number,
    also one grown together with letters (`i9138b` is an item), makes nobody the owner; the callers let it hold the folder while that issue is open."""
    mine = {int(number) for number in CODE.findall(name)}
    mine = mine or {int(number) for number in BARE.findall(DATE.sub("", name)) if int(number) in issues and int(number) not in NO_ISSUES}
    return mine, {int(number) for number in ISSUE_IN_NAME.findall(name) if int(number) in issues} - mine


def task_code(name: str) -> str | None:
    """The first task code in the name, as `ARC-UI-6951`."""
    found = CODE.search(name)
    return found[0].upper() if found else None


def staging_name(pack_id: str) -> str:
    """The folder a printed `stage` command names for a pack: the pack's id, with the place of a task code when it has none."""
    return pack_id if pack_id in STANDING or task_code(pack_id) else f"{pack_id}-ARC-UI-NNNN"


def refusal(folder: Path, exists: bool | None = None) -> str:
    """Why this working folder may not be made; '' when it may. An existing one goes on; `exists` is the caller's own answer to that."""
    if task_code(folder.name) or folder.name in STANDING and folder.parent.name == PACK_OUT or (folder.exists() if exists is None else exists):
        return ""
    return (f"{folder.parent.name}/{folder.name} is a new working folder without a task: put the task code into its name, such as ARC-UI-NNNN-{folder.name} "
            "(docs/workflow/local-data.md, Names of working folders)")
