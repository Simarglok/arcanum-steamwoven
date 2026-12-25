#!/usr/bin/env python3
"""The owner check list parser (ARC-DEV-2186, slice 1 of the owner QA epic #2185).

One reader of the owner's checks, which are the list ``docs/project/owner-recheck-list.md`` and one file per task,
``ARC-TYPE-NNN.md``, in ``docs/project/owner-rechecks/`` (so two branches that each add a check never touch one file): the ``./arcanum qa`` page, the status write-back, the Ctrl+B
report tag and the in-game overlay all take their steps from here, so a malformed row can never reach them. The format
is written down in the rules of the list itself and in ``docs/workflow/owner-checks.md``; the short form is:

* a section is a ``## ARC-TYPE-NNN — title`` heading followed by a table ``| # | Step | Expected ... | Status |``;
* a step id is the section code, ``#`` and the row number: ``ARC-TYPE-NNN#k`` (the ``#`` cell holds ``k``);
* a status is ``open``, ``same``, ``differs`` or ``cannot-test``, optionally followed by a note in ``(...)`` or ``[...]``.

The parser is stdlib only and never writes: it reads the files of a checkout or of a git ref. Run it directly::

    python3 -B -m tools.local_dev.owner_checks                      # the checks in this checkout: summary and problems
    python3 -B -m tools.local_dev.owner_checks --ref origin/main    # the checks as they are on that ref
    python3 -B -m tools.local_dev.owner_checks --json               # the steps as JSON (for a C# or page reader)
    python3 -B -m tools.local_dev.owner_checks --self-test

The exit code is 1 when the list has a problem.
"""
from __future__ import annotations

import argparse
from dataclasses import asdict, dataclass, field, replace
import json
from pathlib import Path
import re
import subprocess
import sys

LIST_PATH = "docs/project/owner-recheck-list.md"
FOLDER = "docs/project/owner-rechecks"      # one file per task: ARC-TYPE-NNN.md; its README.md holds no checks
# a section of the list with a later date in its heading belongs in a file of the folder; branches older than the
# folder have until then to merge
LIST_CLOSED = "2026-12-27"
STATUSES = ("open", "same", "differs", "cannot-test")
STEP_ID = re.compile(r"^(ARC-([A-Z]+)-(\d+))#([1-9]\d*)$")
TASK_FILE = re.compile(r"^(ARC-[A-Z]+-\d+)\.md$")
DATE = re.compile(r"\b\d{4}-\d{2}-\d{2}\b")
SECTION_CODE = re.compile(r"^(ARC-[A-Z]+-\d+)(?=\s|$)")
# the status word, then nothing or a note that starts with ( or [ (a space may come before it)
STATUS = re.compile(r"^(" + "|".join(STATUSES) + r")(?:\s*([(\[].*))?$", re.DOTALL)
COLUMNS = ("#", "Step", "Expected", "Status")


@dataclass(frozen=True)
class Step:
    id: str          # ARC-TYPE-NNN#k
    code: str        # ARC-TYPE-NNN
    type: str        # TYPE
    task: int        # NNN
    number: int      # k
    step: str
    expected: str
    status: str      # open | same | differs | cannot-test
    note: str        # the text after the status word, "" when there is none (for example "(owner 2026-11-12)")
    line: int        # 1-based line of the row in the file
    section_title: str
    section_line: int
    path: str = LIST_PATH   # the file the row is in


@dataclass(frozen=True)
class Section:
    code: str
    title: str       # the heading text after "## "
    line: int
    steps: tuple[Step, ...] = ()


@dataclass(frozen=True)
class Problem:
    line: int
    message: str
    path: str = LIST_PATH

    def format(self, path: str | None = None) -> str:
        return f"{path or self.path}:{self.line}: {self.message}"


@dataclass
class Parsed:
    sections: list[Section] = field(default_factory=list)
    problems: list[Problem] = field(default_factory=list)

    @property
    def steps(self) -> list[Step]:
        return [step for section in self.sections for step in section.steps]

    def by_id(self) -> dict[str, Step]:
        return {step.id: step for step in self.steps}


def parse_step_id(text: str) -> tuple[str, str, int, int] | None:
    """``ARC-TYPE-NNN#k`` -> (code, type, task number, row number); None when the text is not a step id."""
    match = STEP_ID.match(text.strip())
    return (match.group(1), match.group(2), int(match.group(3)), int(match.group(4))) if match else None


def split_row(line: str) -> list[str] | None:
    """The cells of a table row (``\\|`` is a literal pipe); None when the line is not a row."""
    text = line.strip()
    if not text.startswith("|"):
        return None
    if text.endswith("|") and not text.endswith("\\|"):
        text = text[:-1]
    cells, current, escaped = [], [], False
    for char in text[1:]:
        if escaped:
            current.append("|" if char == "|" else "\\" + char)
            escaped = False
        elif char == "\\":
            escaped = True
        elif char == "|":
            cells.append("".join(current).strip())
            current = []
        else:
            current.append(char)
    if escaped:
        current.append("\\")
    cells.append("".join(current).strip())
    return cells


def _is_separator(cells: list[str]) -> bool:
    return bool(cells) and all(re.fullmatch(r":?-{3,}:?", cell) for cell in cells)


def _is_header(cells: list[str]) -> bool:
    return (len(cells) == 4 and cells[0] == COLUMNS[0] and cells[1] == COLUMNS[1]
            and cells[2].startswith(COLUMNS[2]) and cells[3] == COLUMNS[3])


def parse(text: str) -> Parsed:
    """Read the text of one file; every row that cannot be read is a Problem with its 1-based line number."""
    result = Parsed()
    lines = text.split("\n")
    code = title = ""
    section_line = 0
    steps: list[Step] = []
    seen: dict[int, int] = {}
    seen_by_code: dict[str, dict[int, int]] = {}   # row numbers per task code, over the whole file
    state = "none"       # none | header | rows  (inside a section: before / after the table header)
    fence = ""

    def close() -> None:
        nonlocal steps
        if code:
            result.sections.append(Section(code, title, section_line, tuple(steps)))
        steps = []

    for index, raw in enumerate(lines, 1):
        stripped = raw.lstrip()
        opener = re.match(r"(`{3,}|~{3,})", stripped)
        if fence:
            if opener and opener.group(1)[0] == fence[0] and len(opener.group(1)) >= len(fence):
                fence = ""
            continue
        if opener:
            fence = opener.group(1)
            state = "none"
            continue
        heading = re.match(r"^##\s+(.*?)\s*$", raw)
        if heading and not raw.startswith("###"):
            close()
            title = heading.group(1)
            section_line = index
            match = SECTION_CODE.match(title)
            code = match.group(1) if match else ""
            seen = seen_by_code.setdefault(code, {}) if code else {}
            state = "none"
            continue
        cells = split_row(raw)
        if cells is None:
            state = "none"           # a table ends at the first line that is not a row; a row after it needs its own header
            continue
        if not code:
            # a table row outside a coded section
            if not _is_separator(cells):
                result.problems.append(Problem(index, "table row outside a section whose heading starts with a task code ARC-TYPE-NNN"))
            continue
        if _is_header(cells):
            state = "header"
            continue
        if _is_separator(cells):
            if state == "header":
                state = "rows"
            else:
                result.problems.append(Problem(index, "table separator without a step table header (# | Step | Expected | Status)"))
            continue
        if state != "rows":
            result.problems.append(Problem(index, "table row without the step table header (# | Step | Expected | Status) and separator before it"))
            continue
        step = _read_row(cells, index, code, title, section_line, seen, result.problems)
        if step is not None:
            steps.append(step)
    close()
    return result


def _read_row(cells: list[str], line: int, code: str, title: str, section_line: int, seen: dict[int, int],
              problems: list[Problem]) -> Step | None:
    if len(cells) != 4:
        problems.append(Problem(line, f"row has {len(cells)} columns, expected 4 (# | Step | Expected | Status); a pipe in a cell is written \\|"))
        return None
    number_cell, step_text, expected, status_cell = cells
    ok = True
    number = 0
    if re.fullmatch(r"[1-9]\d*", number_cell):
        number = int(number_cell)
    else:
        parsed = parse_step_id(number_cell)
        if parsed is not None and parsed[0] == code:
            number = parsed[3]
        else:
            ok = False
            problems.append(Problem(line, f"bad step id: '{number_cell}' (the # cell is the row number k, giving {code}#k)"))
    if ok and number in seen:
        ok = False
        problems.append(Problem(line, f"step id {code}#{number} repeats the row at line {seen[number]}"))
    if not step_text:
        ok = False
        problems.append(Problem(line, "missing Step text"))
    if not expected:
        ok = False
        problems.append(Problem(line, "missing Expected text"))
    status_match = STATUS.match(status_cell)
    if status_match is None:
        ok = False
        problems.append(Problem(line, f"unknown status: '{status_cell}' (one of {', '.join(STATUSES)}, then an optional note in (...) or [...])"))
    if not ok:
        return None
    seen[number] = line
    _, kind, task, _ = STEP_ID.match(f"{code}#1").groups()  # the section code always has the ARC-TYPE-NNN shape
    return Step(f"{code}#{number}", code, kind, int(task), number, step_text, expected, status_match.group(1),
                (status_match.group(2) or "").strip(), line, title, section_line)


def parse_file(path: str | Path) -> Parsed:
    return parse(Path(path).read_text(encoding="utf-8"))


def is_check_page(path: str) -> bool:
    """Whether the repository path is one the owner's checks are read from (the list, or a page of the folder)."""
    folder, _, name = path.rpartition("/")
    return path == LIST_PATH or (folder == FOLDER and name.endswith(".md") and name != "README.md")


def parse_pages(pages: dict[str, str]) -> Parsed:
    """The checks of every page (repository path -> text) as one: the list first, then the task files by the date in
    their heading and the task number, so the newest is last."""
    result = Parsed()
    listed = parse(pages.get(LIST_PATH, ""))
    for section in listed.sections:
        dates = DATE.findall(section.title)
        if dates and max(dates) > LIST_CLOSED:
            listed.problems.append(Problem(section.line, f"a new section goes into its own file {FOLDER}/{section.code}.md, not into this list"))
    read: list[tuple[tuple[str, int, str], str, Parsed]] = [(("", 0, ""), LIST_PATH, listed)]
    for path, text in pages.items():
        if path == LIST_PATH or not is_check_page(path):
            continue
        parsed = parse(text)
        name = TASK_FILE.match(path.rpartition("/")[2])
        if name is None:
            parsed.problems.append(Problem(1, "the file name is not a task code: ARC-TYPE-NNN.md"))
        elif not parsed.sections:
            parsed.problems.append(Problem(1, f"no section '## {name.group(1)} — title'"))
        elif not parsed.steps and not parsed.problems:
            parsed.problems.append(Problem(1, "no step table (# | Step | Expected | Status), so the owner would not see the check"))
        for section in parsed.sections:
            if name is not None and section.code != name.group(1):
                parsed.problems.append(Problem(section.line, f"section {section.code} in the file of {name.group(1)}"))
        dates = [date for section in parsed.sections for date in DATE.findall(section.title)]
        read.append(((max(dates, default="9999"), int(name.group(1).rsplit("-", 1)[1]) if name else 0, path), path, parsed))
    first: dict[str, Step] = {}
    for _, path, parsed in sorted(read, key=lambda item: item[0]):
        result.problems += [replace(problem, path=path) for problem in parsed.problems]
        for section in parsed.sections:
            steps = []
            for step in section.steps:
                step = replace(step, path=path)
                if step.id in first:
                    seen = first[step.id]
                    result.problems.append(Problem(step.line, f"step id {step.id} repeats the row at {seen.path}:{seen.line}", path))
                    continue
                first[step.id] = step
                steps.append(step)
            result.sections.append(replace(section, steps=tuple(steps)))
    return result


def read_checkout(repo: str | Path) -> dict[str, str]:
    """The pages of the checks in a checkout; an OSError when it has no list."""
    root = Path(repo)
    pages = {LIST_PATH: (root / LIST_PATH).read_text(encoding="utf-8")}
    for file in sorted((root / FOLDER).glob("*.md")):
        if is_check_page(f"{FOLDER}/{file.name}"):
            pages[f"{FOLDER}/{file.name}"] = file.read_text(encoding="utf-8")
    return pages


def read_ref(ref: str, path: str = LIST_PATH, repo: str | Path | None = None) -> str:
    """The text of one file as ``git show REF:PATH`` gives it; nothing in the checkout is touched."""
    command = ["git"] + (["-C", str(repo)] if repo else []) + ["show", f"{ref}:{path}"]
    done = subprocess.run(command, capture_output=True, text=True, encoding="utf-8")
    if done.returncode != 0:
        raise RuntimeError(f"git show {ref}:{path} failed: {done.stderr.strip()}")
    return done.stdout


def read_ref_pages(ref: str, repo: str | Path | None = None) -> dict[str, str]:
    """The pages of the checks as they are on a ref; a RuntimeError when it has no list. A ref older than the folder
    gives the list alone."""
    git = ["git"] + (["-C", str(repo)] if repo else [])
    # one commit for both commands: a fetch between them may move the ref
    named = subprocess.run(git + ["rev-parse", "--verify", "--quiet", f"{ref}^{{commit}}"], capture_output=True, text=True)
    if named.returncode != 0:
        raise RuntimeError(f"{ref} is not a commit of this repository")
    commit = named.stdout.strip()
    pages = {LIST_PATH: read_ref(commit, LIST_PATH, repo)}
    listed = subprocess.run(git + ["ls-tree", "--full-tree", "-z", commit, f"{FOLDER}/"], capture_output=True, text=True, encoding="utf-8")
    if listed.returncode != 0:
        raise RuntimeError(f"git ls-tree {ref} {FOLDER}/ failed: {listed.stderr.strip()}")
    blobs = []
    for entry in filter(None, listed.stdout.split("\0")):
        meta, _, path = entry.partition("\t")
        if meta.split()[1] == "blob" and is_check_page(path):
            blobs.append((meta.split()[2], path))
    if blobs:       # one process for all files
        done = subprocess.run(git + ["cat-file", "--batch"], input="".join(f"{blob}\n" for blob, _ in blobs).encode(), capture_output=True)
        data, at = done.stdout, 0
        for _, path in blobs:
            end = data.find(b"\n", at)
            header = data[at:end].split()
            if done.returncode != 0 or end < 0 or len(header) != 3:
                raise RuntimeError(f"git cat-file of {ref}:{path} failed: {done.stderr.decode(errors='replace').strip()}")
            size = int(header[2])
            try:
                pages[path] = data[end + 1:end + 1 + size].decode("utf-8")
            except UnicodeDecodeError as error:
                raise RuntimeError(f"{ref}:{path} is not UTF-8: {error}") from error
            at = end + 1 + size + 1
    return pages


def parse_ref(ref: str, path: str | None = None, repo: str | Path | None = None) -> Parsed:
    """The checks of the list and the folder on a ref, or of one file when a path is given."""
    return parse_pages(read_ref_pages(ref, repo)) if path is None else parse(read_ref(ref, path, repo))


def to_json(parsed: Parsed) -> str:
    """Steps and problems as JSON; the keys are the field names of Step and Problem."""
    return json.dumps({"steps": [asdict(step) for step in parsed.steps],
                       "problems": [asdict(problem) for problem in parsed.problems]}, indent=1, ensure_ascii=False)


def summary(parsed: Parsed) -> str:
    counts = {status: sum(1 for step in parsed.steps if step.status == status) for status in STATUSES}
    parts = ", ".join(f"{count} {status}" for status, count in counts.items() if count)
    return f"{len(parsed.sections)} sections, {len(parsed.steps)} steps ({parts or 'none'}), {len(parsed.problems)} problem(s)"


def _self_test() -> int:
    import unittest
    from tools.local_dev import test_owner_checks
    suite = unittest.defaultTestLoader.loadTestsFromModule(test_owner_checks)
    outcome = unittest.TextTestRunner(verbosity=0).run(suite)
    return 0 if outcome.wasSuccessful() else 1


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--file", help="read this file alone (default: the list and the folder of this checkout)")
    source.add_argument("--ref", help="read the list and the folder as they are on a git ref, for example origin/main")
    parser.add_argument("--path", help="read this repository path alone (with --ref)")
    parser.add_argument("--json", action="store_true", help="print the steps and problems as JSON")
    parser.add_argument("--self-test", action="store_true", help="run the unit tests")
    args = parser.parse_args(argv)
    if args.self_test:
        return _self_test()
    repo = Path(__file__).resolve().parents[2]
    shown = args.file or (f"{args.ref}:{args.path}" if args.ref and args.path else None)
    try:
        parsed = parse_ref(args.ref, args.path, repo) if args.ref else parse_file(args.file) if args.file else parse_pages(read_checkout(repo))
    except (OSError, RuntimeError) as error:
        print(f"owner_checks: {error}", file=sys.stderr)
        return 2
    if args.json:
        print(to_json(parsed))
    else:
        for problem in parsed.problems:
            print(problem.format(shown))
        print(f"owner_checks: {summary(parsed)}")
    return 1 if parsed.problems else 0


if __name__ == "__main__":
    sys.exit(main())
