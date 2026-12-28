"""Finds what a pull request adds against docs/architecture/code-structure.md and a test of one commit cannot see: a new comment that
begins with a task code, and a raised line of the baseline `code-structure.tsv`. It also counts the sizes the baseline limits, as the C#
tests do but without a build. `./arcanum smoke verify-pr` runs it (ARC-DEV-5912), and
`python3 -B -m tools.local_dev.structure_check [BASE]` runs it alone (ARC-DEV-6474).
"""
from __future__ import annotations

from collections import Counter, defaultdict
from pathlib import Path
import re
import sys

from . import smoke_history

BASELINE = "tests/Arcanum.Session.Tests/Architecture/code-structure.tsv"
CODE = r"\(?(ARC-[A-Z]+-\d+|#\d+)\b"
OPENING = r"<(?:summary|remarks|param|typeparam|returns|value|para|exception|example|item|term|description)\b[^>/]*>"
# A comment on a line of its own or after code; the text may stand behind an opening tag such as <summary>.
LEAD = re.compile(rf"(?P<code>^|^.*?\s)(?:///?|/\*+)\s*(?P<tag>{OPENING}\s*)*" + CODE)
OPEN_COMMENT = re.compile(rf"^\s*//+(?!/)\s*(?!\s|(?:{OPENING}\s*)+$)(?!.*</\w+>\s*$)\S")
NEVER_EXCHANGED = ("lines", "files", "long-file")
# The two large classes with their namespaces, and the length of a long file: Owner, App and LongFile of Measures.cs.
LARGE = (("Arcanum.Session", "GameSessionOwner"), ("Arcanum.TerrainViewer", "TerrainViewerApp"))
LONG_FILE = 1000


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
            if (rule, name) not in rows or int(count) < rows[rule, name][0]:  # a merge may keep a line twice: the lower one counts
                rows[rule, name] = int(count), reason[0] if reason else ""
    return rows


def raised(before: str, now: str) -> list[str]:
    """What the baseline lets stand beyond the one before. A new name is a rename while the rule's sum does not grow; a line with a new reason is allowed."""
    old, new = read(before), read(now)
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


def sources(root: Path) -> list[tuple[str, bytes]]:
    """Every C# file of the game as `project/file name` with its bytes: the files CodeStructureTests reads."""
    out = []
    for project in sorted(path.parent for path in (root / "src").glob("*/*.csproj")):
        for path in sorted(project.rglob("*.cs")):
            if path.relative_to(project).parts[0] not in ("obj", "bin", ".godot"):
                out.append((f"{project.name}/{path.name}", path.read_bytes().removeprefix(b"\xef\xbb\xbf")))
    adapter = root / "src/Arcanum.Input.Godot/GodotInputAdapter.cs"  # the client compiles this one file of another folder
    return out + ([(f"Arcanum.Godot/{adapter.name}", adapter.read_bytes())] if adapter.is_file() else [])


def sizes(root: Path) -> tuple[Counter, dict[str, int]]:
    """The rows `lines`, `files` and `long-file` as Measures.cs counts them (a line is a line feed, the parts of a class are whole files),
    and the lines of each long file."""
    found, long = Counter(), {}
    declares = {name: (re.compile(rf"^\s*namespace\s+{re.escape(space)}\s*[;{{]".encode(), re.M),
                       re.compile(rf"^\s*(?:\[[^\]\n]*\]\s*)*(?:(?:public|internal|sealed|abstract|static|unsafe|partial)\s+)*class\s+{name}\b".encode(), re.M))
                for space, name in LARGE}
    for key, text in sources(root):
        count = text.count(b"\n")
        if count > LONG_FILE:
            found["long-file", key] += 1
            long[key] = max(count, long.get(key, 0))
        for name, (space, begins) in declares.items():
            if name.encode() in text and space.search(text) and begins.search(text):
                found["lines", name] += count
                found["files", name] += 1
    return found, long


def over(root: Path) -> list[str]:
    """What is larger than the baseline lets it be: CodeStructureTests says MORE, or TWICE for a line that a merge kept from both sides."""
    text = (root / BASELINE).read_text(encoding="utf-8")
    limits, (found, long) = read(text), sizes(root)
    names = Counter(tuple(line.split("\t")[:2]) for line in text.splitlines() if line and not line.startswith("#"))
    out = [f"{BASELINE}: {rule} {name} stands there twice: run the update of docs/architecture/code-structure.md" for (rule, name), count in names.items() if count > 1]
    out += [f"{name} is not in the source: change LARGE here and Measures.cs with the class" for _, name in LARGE if not found["files", name]]
    for (rule, name), count in found.items():
        limit = limits.get((rule, name), (0, ""))[0]
        if count <= limit:
            continue
        if rule == "long-file":
            out.append(f"{name} has {long[name]} lines, allowed {LONG_FILE}: split it by topic")
        else:
            out.append(f"{name} has {count} {rule}, allowed {limit}: put new behaviour into a class of its own")
    return out


def left(root: Path) -> str:
    """How many lines each large class may still take."""
    limits, (found, _) = read((root / BASELINE).read_text(encoding="utf-8")), sizes(root)
    return ", ".join(f"{name} {limits.get(('lines', name), (0, ''))[0] - found['lines', name]}" for _, name in LARGE)


def faults(mark: str, root: Path | None = None) -> list[str]:
    """All checks for the working files; the comments and the raised lines against the commit `mark`, the merge base."""
    root = root or smoke_history.ROOT
    diff = smoke_history.git_text("-c", "core.quotePath=false", "diff", "-U0", "-M", "--no-color", "--no-ext-diff", mark, "--", "*.cs", root=root)
    out = comments(diff, lambda path: (root / path).read_text(encoding="utf-8-sig"))
    now = root / BASELINE
    if smoke_history.git_text("ls-tree", "--name-only", mark, "--", BASELINE, root=root).strip():
        before = smoke_history.git_text("show", f"{mark}:{BASELINE}", root=root)
        out += raised(before, now.read_text(encoding="utf-8")) if now.is_file() else [f"{BASELINE} is gone"]
    return out + (over(root) if now.is_file() else [])


def main(args: list[str]) -> int:
    from . import smoke_zones
    try:
        found = faults(smoke_zones.changed_files(args[0] if args else "origin/main")[0])
    except (ValueError, OSError) as error:
        print(f"STRUCTURE FAIL: {error}")
        return 2
    for fault in found:
        print(f"STRUCTURE {fault}")
    print(f"STRUCTURE FAIL: {len(found)} fault(s) against docs/architecture/code-structure.md" if found
          else f"STRUCTURE ok, lines left: {left(smoke_history.ROOT)}")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
