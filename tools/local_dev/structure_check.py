"""Finds what a pull request adds against docs/architecture/code-structure.md and a test of one commit cannot see: a new comment that
begins with a task code, and a raised line of the baseline `code-structure.tsv`. `./arcanum smoke verify-pr` runs it (ARC-DEV-5912).
"""
from __future__ import annotations

from collections import Counter, defaultdict
from collections.abc import Mapping
from pathlib import Path
import re

from . import smoke_history

BASELINE = "tests/Arcanum.Session.Tests/Architecture/code-structure.tsv"
CODE = r"\(?(ARC-[A-Z]+-\d+|#\d+)\b"
OPENING = r"<(?:summary|remarks|param|typeparam|returns|value|para|exception|example|item|term|description)\b[^>/]*>"
# A comment on a line of its own or after code; the text may stand behind an opening tag such as <summary>.
LEAD = re.compile(rf"(?P<code>^|^.*?\s)(?:///?|/\*+)\s*(?P<tag>{OPENING}\s*)*" + CODE)
OPEN_COMMENT = re.compile(rf"^\s*//+(?!/)\s*(?!\s|(?:{OPENING}\s*)+$)(?!.*</\w+>\s*$)\S")
NEVER_EXCHANGED = ("lines", "files", "long-file")


def lead(line: str) -> tuple[str, bool] | None:
    """The task code a comment of this line begins with, and whether the comment surely begins here (behind an opening tag or after code)."""
    found = LEAD.match(line)
    if not found or found["code"].count('"') % 2:  # inside a string
        return None
    return found[3], bool(found["tag"] or found["code"].strip())


def comments(diff: str, text_of) -> list[str]:
    """The added comment lines that begin with a task code. `diff` is a `git diff -U0` of C# files, `text_of(path)` the new text of one.
    For each removed line that began with a code, one added line with the same code is that old text, moved or edited; a line that goes on with
    the sentence above is no beginning."""
    old, added, path, at = Counter(), [], "", 0
    for line in diff.splitlines():
        if line.startswith("+++ "):
            path = line[6:].rstrip("\t")
        elif line.startswith("@@"):
            at = int(re.search(r"\+(\d+)", line)[1])
        elif line.startswith("-") and not line.startswith("--- "):
            if found := lead(line[1:]):
                old[found[0]] += 1
        elif line.startswith("+"):
            if found := lead(line[1:]):
                added.append((path, at, *found))
            at += 1
    out = []
    for path, at, code, begins in added:
        if not begins and at > 1 and OPEN_COMMENT.match(text_of(path).split("\n")[at - 2]):
            continue
        if old[code] > 0:
            old[code] -= 1
            continue
        out.append(f"{path}:{at}: the comment begins with {code}: say first what the code does, the code of the task last or only in the commit")
    return out


def read(text: str) -> dict[tuple[str, str], tuple[int, str]]:
    rows: dict[tuple[str, str], tuple[int, str]] = {}
    for line in text.splitlines():
        if line and not line.startswith("#"):
            rule, name, count, *reason = line.split("\t")
            rows[rule, name] = int(count), reason[0] if reason else ""
    return rows


def raised(before: str, now: str, moved: Mapping[str, str] | None = None) -> list[str]:
    """What the baseline lets stand beyond the one before. A new name is a rename while the rule's sum does not grow; a line with a new reason is allowed.
    A `long-file` line follows its file when `moved` (old path -> new path, both from `src/`) says that git sees a rename."""
    names = {old.removeprefix("src/"): new.removeprefix("src/") for old, new in (moved or {}).items()}
    old = {(rule, names.get(name, name) if rule == "long-file" else name): row for (rule, name), row in read(before).items()}
    new = read(now)
    if not old:
        return []
    allowed = {key for key, (_, reason) in new.items() if reason and old.get(key, (0, ""))[1] != reason}
    out, sums = [], defaultdict(lambda: [0, 0])
    for side, rows in enumerate((old, new)):
        for (rule, name), (count, _) in rows.items():
            if (rule, name) not in allowed:
                sums[rule][side] += count
    for rule, (was, is_now) in sums.items():
        if rule not in NEVER_EXCHANGED and is_now > was:
            more = [name for (r, name), (count, _) in new.items() if r == rule and (r, name) not in allowed and count > old.get((r, name), (0, ""))[0]]
            out.append(f"{BASELINE}: {rule} was {was} in all and is {is_now} ({', '.join(more[:5])}): the baseline only falls")
    for (rule, name), (count, _) in new.items():
        was = old.get((rule, name), (0, ""))[0]
        if rule in NEVER_EXCHANGED and count > was and (rule, name) not in allowed:
            out.append(f"{BASELINE}: {rule} {name} was {was} and is {count}: the baseline only falls")
    return out


def renames(mark: str, root: Path) -> dict[str, str]:
    """Old path -> new path of every C# file that git sees as renamed between the commit `mark` and the working files."""
    fields = smoke_history.git_text("diff", "--name-status", "-z", "-M", "--diff-filter=R", mark, "--", "*.cs", root=root).split("\0")
    return dict(zip(fields[1::3], fields[2::3]))


def faults(mark: str, root: Path | None = None) -> list[str]:
    """Both checks for the working files against the commit `mark`, the merge base."""
    root = root or smoke_history.ROOT
    diff = smoke_history.git_text("-c", "core.quotePath=false", "diff", "-U0", "-M", "--no-color", "--no-ext-diff", mark, "--", "*.cs", root=root)
    out = comments(diff, lambda path: (root / path).read_text(encoding="utf-8-sig"))
    now = root / BASELINE
    if smoke_history.git_text("ls-tree", "--name-only", mark, "--", BASELINE, root=root).strip():
        before = smoke_history.git_text("show", f"{mark}:{BASELINE}", root=root)
        out += raised(before, now.read_text(encoding="utf-8"), renames(mark, root)) if now.is_file() else [f"{BASELINE} is gone"]
    return out
