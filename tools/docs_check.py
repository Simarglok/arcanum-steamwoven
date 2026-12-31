#!/usr/bin/env python3
"""Documentation link check (ARC-DEV-406).

Checks the tracked Markdown and the paths that code, tests and tables name, so a moved or deleted page is found by a
check and not by a reader:

    python3 -B tools/docs_check.py                # the repository (tracked and new files, from git)
    python3 -B tools/docs_check.py --self-test    # synthetic tree, no git

Findings (each is an error, the exit code is 1 when there is one):

* ``link``    a relative Markdown link or reference definition whose target file does not exist.
* ``anchor``  a link to ``file#anchor`` (or ``#anchor``) whose heading does not exist in the target.
* ``path``    a ``docs/...`` path named in a code, test, script or table file, or in backticks in a page, that does not
              exist (a path with a placeholder such as ``<area>`` or ``*`` is skipped).
* ``source``  a source file (``src/``, ``tests/``, ``tools/`` or ``experiments/`` and a suffix of SOURCE_PATH) named in any of those files
              that does not exist, neither from the root nor from a folder above the naming file; a permalink to a commit is not read.
              KNOWN_MISSING_SOURCES lists what a page may still name (ARC-DEV-5904).
* ``orphan``  a page under ``docs/`` that no other page links to and no code file names (a path in backticks does not
              count as a link). A task file of the owner's checks, the coverage matrix or the ledger counts as linked when its folder is.
* ``owner``   a row of the owner's checks (``docs/project/owner-recheck-list.md`` and the task files in
              ``docs/project/owner-rechecks/``) with a bad step id, a missing column or an unknown status, a task file
              with another task's name, or a new section in the closed list (the parser is ``tools/local_dev/owner_checks.py``, ARC-DEV-2186).
* ``record`` a page of the coverage matrix (``docs/requirements/coverage/``) or a task file of the ledger
              (``docs/research/ledger/``) not in its form, a requirement without its page, or a new row in an area file of
              the ledger (ARC-DEV-6036).
* ``conflict`` a line of a page that starts with a merge-conflict marker (``<<<<<<<`` or ``>>>>>>>`` plus a space or the
              line end), outside fenced code (ARC-DEV-3220).
* ``empty``   a page under ``docs/`` that has no text: 0 bytes or only white space (ARC-DEV-6508).
* ``stale``   an entry of ``KNOWN_ORPHANS`` that no longer exists or is no longer an orphan, or of ``KNOWN_MISSING_SOURCES`` that
              counts more than the page names.
* ``root-checks`` the root check block of ``AGENTS.md`` or of ``docs/workflow/toolchain.md`` is missing or differs from
              the commands of the daily build (``check_steps`` in ``tools/local_dev/daily.py``, ARC-DEV-3821; importing
              it needs Python 3.10+).
* ``instructions``, ``where`` a path or command that the instructions of the agents name, or a file that the page "where is what" names, and
              nobody has (``tools/local_dev/docs_instructions.py``, ARC-DEV-5911).
* ``notice`` a font folder, package reference or pinned tool without its row in THIRD-PARTY-NOTICES.md, or an incomplete row
              (``tools/local_dev/notices.py``, ARC-DEV-6525).
* ``reconstruction`` a line of a page that names the source reconstruction the project does not use; the root test
              ``NoTrackedFileNamesTheReconstruction`` refuses it in every tracked file, by the same list
              (``tools/reconstruction_names.json``, ARC-DEV-6831).
* ``rules``   a switch of the registry in ``docs/world/rule-modes.md`` without its line on the player's page
              ``docs/player/rule-differences.md``, a switch that page names and the registry does not have, or a number there used twice (ARC-DEV-6976).
* ``one-file`` AGENTS.md above its size limit, or a CLAUDE.md or CLAUDE.local.md that would hide it (the same module, ARC-DEV-6171).

Links inside fenced code blocks and inline code are examples, not links.
"""
from __future__ import annotations

import argparse
from collections import Counter
import importlib.util
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
from urllib.parse import unquote

# ``](target)``, with an optional ``<...>`` target and an optional title; the text before it may wrap over lines
INLINE_LINK = re.compile(r"\]\(\s*(?:<([^>\n]+)>|([^)\s]+))(?:\s+(?:\"[^\"]*\"|'[^']*'))?\s*\)")
REFERENCE_DEFINITION = re.compile(r"^ {0,3}\[[^\]\n]+\]:\s*(?:<([^>\n]+)>|(\S+))", re.MULTILINE)
HEADING = re.compile(r"^ {0,3}(#{1,6})\s+(.*?)\s*#*\s*$")
HTML_ID = re.compile(r"""<a\s[^>]*?(?:id|name)=["']([^"']+)["']""", re.IGNORECASE)
INLINE_CODE = re.compile(r"(`+)(?:(?!\1).)+?\1", re.DOTALL)
DOC_PATH = re.compile(r"(?<![A-Za-z0-9_./-])((?:\.\./)*docs/[A-Za-z0-9_./-]*[A-Za-z0-9_-]\.(?:md|csv|json|tsv))")
SOURCE_PATH = re.compile(r"(?<![A-Za-z0-9_./*<>-])((?:\.\./)*(?:src|tests|tools|experiments)/[A-Za-z0-9_./-]*[A-Za-z0-9_-]\.(?:csproj|cs|py|sh|tscn))\b")
CODE_SUFFIXES = (".cs", ".py", ".sh", ".csproj", ".props", ".json", ".csv", ".yml", ".yaml", ".md")
SKIP_PATH_PREFIXES = ("docs/verification/receipts/",)
# pages that may have no inbound link (none now); a stale entry is a finding
KNOWN_ORPHANS: tuple[str, ...] = ()
# (page, source path) -> how often the page names a file that is gone: reports of what was found or removed then. The numbers only fall:
# a page that names a file less often lowers its line, and a new page names files that exist.
KNOWN_MISSING_SOURCES: dict[tuple[str, str], int] = {
    ("docs/architecture/disputed-code-adr.md", "tools/steamwoven_ui/image_rescue.py"): 2,
    ("docs/rendering/hd-pack-4x3-audit.md", "tools/terrain-viewer/Core/InterfaceChrome.cs"): 1,
    ("docs/requirements/story-social-ai.md", "src/Arcanum.Scripting/Dialog/DialogOperationParser.cs"): 1,
    ("docs/requirements/story-social-ai.md", "tests/Arcanum.Scripting.Tests/Dialog/DialogTransitionRuntimeTests.cs"): 1,
    ("docs/research/dead-code-audit-2026-11-26.md", "tools/area_motion_oracle.py"): 1,
    ("docs/research/dead-code-audit-2026-11-26.md", "tools/area_owner_seam_oracle.py"): 1,
    ("docs/research/dead-code-audit-2026-11-26.md", "tools/steamwoven_ui/image_rescue.py"): 1,
    ("tools/load_scenario/scenario.py", "tools/steamwoven_ui/kit_install.py"): 1,  # the tool's place in the old commits it packs
}
# files whose docs/ paths are synthetic test data, not references
SYNTHETIC_PATH_FILES = ("tools/local_dev/test_smoke_zones.py", "tools/docs_check.py", "tools/local_dev/docs_instructions.py")


OWNER_LIST = "docs/project/owner-recheck-list.md"
OWNER_FOLDER = "docs/project/owner-rechecks"
COVERAGE_FOLDER = "docs/requirements/coverage"
LEDGER_FOLDER = "docs/research/ledger"
RULE_REGISTRY, RULE_PAGE = "docs/world/rule-modes.md", "docs/player/rule-differences.md"
CAUSES_FOLDER = "docs/workflow/completability-causes"
TASK_FILE_FOLDERS = (OWNER_FOLDER, COVERAGE_FOLDER, LEDGER_FOLDER, CAUSES_FOLDER)
COVERAGE_STATUSES = ("Implemented", "Partial — in the viewer", "Partial — no host", "Researched", "Not started")
COVERAGE_HEADINGS = ("## Implemented", "## Left", "## Documents")
# headings and table lines in the area files of the ledger; a task's rows go into its own file. The number is exact: a change that
# removes such a line lowers it, so that no room is left for a new one
LEDGER_AREA_LINES = 8155
CONFLICT_MARKER = re.compile(r"^(?:<{7}|>{7})(?: |$)")
OWNER_PARSER = Path(__file__).resolve().parent / "local_dev" / "owner_checks.py"
RECONSTRUCTION_NAMES = Path(__file__).resolve().parent / "reconstruction_names.json"
RECONSTRUCTION_TEST = Path(__file__).resolve().parents[1] / "tests/Arcanum.Session.Tests/Verification/FunctionRegistryTests.cs"
# the pages that hold a copy of the root check block, each with the text its ```sh block follows in the same section
ROOT_CHECK_BLOCKS = {"AGENTS.md": r"accepted task's checks and the root checks",
                     "docs/workflow/toolchain.md": r"(?m)^## Root solution synthetic checks$"}


def owner_check_problems(pages: dict[str, str]) -> list[str]:
    """What the shared parser cannot read in the owner's checks (repository path -> text), as ``page:line: owner: message``."""
    spec = importlib.util.spec_from_file_location("owner_checks_for_docs_check", OWNER_PARSER)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module      # the parser's dataclasses look their module up here
    try:
        spec.loader.exec_module(module)
    finally:
        sys.modules.pop(spec.name, None)
    return [f"{problem.path}:{problem.line}: owner: {problem.message}" for problem in module.parse_pages(pages).problems]


def coverage_problems(pages: dict[str, str]) -> list[str]:
    """What is not in the form of docs/requirements/coverage.md#sections (repository path -> text)."""
    registered = {code: page for page, text in pages.items() if Path(page).parent.as_posix() == "docs/requirements"
                  for code in re.findall(r"(?m)^### (FR-[A-Z]+-\d+)\b", text)}
    problems = [f"{page}: record: {code} has no page in {COVERAGE_FOLDER}" for code, page in sorted(registered.items())
                if f"{COVERAGE_FOLDER}/{code}.md" not in pages]
    for page, text in pages.items():
        name = Path(page).name
        if Path(page).parent.as_posix() != COVERAGE_FOLDER:
            continue
        if f"docs/requirements/{name}" in registered.values():        # the page that lists the requirements of an area
            problems += [f"{page}:{number}: record: statuses and rows stand on the requirements' own pages"
                         for number, line in enumerate(strip_code(text).split("\n"), 1) if "|" in line or line.startswith("Status:")]
            continue
        named = re.fullmatch(r"(FR-[A-Z]+-\d+)(?:\.(ARC-[A-Z]+-\d+))?\.md", name)
        if named is None or named[1] not in registered:
            problems.append(f"{page}:1: record: the name is not a requirement's code, or that and a task code")
            continue
        lines = text.rstrip("\n").split("\n")
        title = f"# [{named[1]}]({named[1]}.md), {named[2]}" if named[2] else f"# [{named[1]}]("
        if not (lines[0] == title if named[2] else lines[0].startswith(title)):
            problems.append(f"{page}:1: record: the page starts with {title}")
        statuses = [line.removeprefix("Status: ") for line in lines if line.startswith("Status:")]
        if named[2] and statuses:
            problems.append(f"{page}: record: the status stands on {named[1]}.md only")
        if not named[2] and (len(statuses) != 1 or statuses[0] not in COVERAGE_STATUSES):
            problems.append(f"{page}: record: the page has one line 'Status: ' with a status of the scale")
        headings = [line for line in lines if line.startswith("## ")]
        if headings != [h for h in COVERAGE_HEADINGS if h in headings or not named[2]]:
            problems.append(f"{page}: record: the headings are {', '.join(COVERAGE_HEADINGS)}")
        problems += [f"{page}:{number}: record: a blank line stands between two statements"
                     for number, (above, line) in enumerate(zip(lines, lines[1:]), 2) if above.strip() and line.strip()]
    return problems


def ledger_problems(pages: dict[str, str], area_lines: int) -> list[str]:
    """Task files not in the form of docs/research/original-verification-ledger.md#areas, and growth of the area files."""
    problems, held = [], 0
    for page, text in pages.items():
        if Path(page).parent.as_posix() != LEDGER_FOLDER:
            continue
        # any pipe outside code: Markdown takes a table row without the outer pipes and without spaces too
        rows = [(number, line) for number, line in enumerate(strip_code(text).split("\n"), 1) if "|" in line or line.startswith("## ")]
        named = re.fullmatch(r"ARC-[A-Z]+-(\d+)", Path(page).stem)
        if named is None:
            held += len(rows)
            continue
        seen: set[str] = set()
        for number, line in rows:
            row = re.match(r"\s*\|?\s*([A-Za-z]+\d+(?:-\d+)?)\s*\|", line)
            if row and (row[1] in seen or not re.fullmatch(rf"R{named[1]}-\d+", row[1])):
                problems.append(f"{page}:{number}: record: a row ID here is R{named[1]}-1, R{named[1]}-2 and on, each once")
            seen |= {row[1]} if row else set()
    if held < area_lines:
        problems.append(f"{LEDGER_FOLDER}: record: lower LEDGER_AREA_LINES in tools/docs_check.py to {held}, the lines the area files hold")
    if held > area_lines:
        problems.append(f"{LEDGER_FOLDER}: record: the area files hold {held - area_lines} new heading or table lines; "
                        "a task's rows go into its own file, ARC-TYPE-NNN.md")
    return problems


def rule_problems(pages: dict[str, str]) -> list[str]:
    """Where the registry of the rule modes and the player's page differ. The registry names a switch in the third cell of the table
    under ``## Registry``, the page in the last cell of its numbered lines."""
    if RULE_REGISTRY not in pages:
        return []
    table = pages[RULE_REGISTRY].partition("\n## Registry\n")[2].partition("\n| Domain | Profile | Switch |")[2].split("\n\n")[0]
    switches = re.findall(r"^\|[^|]*\|[^|]*\| *`(\w+)` *\|", table, re.MULTILINE)
    if not switches:
        return [f"{RULE_REGISTRY}: rules: the table of the switches was not found"]
    problems, numbers, named = [], set(), set()
    for number, line in enumerate(pages.get(RULE_PAGE, "").split("\n"), 1):
        if row := re.match(r"\| *(\d+) *\|.*\|([^|]*)\| *$", line):
            if row[1] in numbers:
                problems.append(f"{RULE_PAGE}:{number}: rules: the number {row[1]} is used twice")
            numbers.add(row[1])
            held = re.findall(r"`(\w+)`", row[2])
            named.update(held)
            problems += [f"{RULE_PAGE}:{number}: rules: {name} is not in the registry of {RULE_REGISTRY}" for name in held if name not in switches]
    return problems + [f"{RULE_PAGE}: rules: {name} of {RULE_REGISTRY} has no line" for name in switches if name not in named]


def import_from_repository() -> None:
    """Lets `from tools...` find this checkout."""
    repo = str(Path(__file__).resolve().parents[1])
    if repo not in sys.path:
        sys.path.append(repo)


def daily_root_checks() -> list[str]:
    """The commands of the daily build's root check steps, one per line of a root check block."""
    import_from_repository()
    from tools.local_dev import daily
    steps = daily.check_steps("python3")
    run = [step.command[-1] if step.name == "dotnet" else " ".join(step.command) for step in steps]
    return [command.strip() for line in run for command in line.split("&&")]


def root_check_problems(pages: dict[str, str]) -> list[str]:
    """Where a copy of the root check block and the daily's steps differ, as ``page: root-checks: message``; the order
    does not matter. ``"$DOTNET"`` stands for ``dotnet``, and the solution name after ``build`` and ``test`` may be left
    out."""
    def normal(command: str) -> str:
        command = command.strip().replace('"$DOTNET"', "dotnet")
        return re.sub(r"^dotnet (build|test) Arcanum\.Steamwoven\.sln\b", r"dotnet \1", command)

    wanted = Counter(map(normal, daily_root_checks()))
    problems = []
    for page, anchor in ROOT_CHECK_BLOCKS.items():
        found = re.search(anchor, pages.get(page, ""))
        section = pages[page][found.end():].split("\n## ")[0] if found else ""
        block = re.search(r"```sh\n(.*?)```", section, re.DOTALL)
        if block is None:
            problems.append(f"{page}: root-checks: the root check block is missing")
            continue
        held = Counter(normal(command) for line in block.group(1).splitlines() if line.strip()
                       for command in line.split("&&"))
        problems += [f"{page}: root-checks: the daily does not run: {command}" for command in (held - wanted).elements()]
        problems += [f"{page}: root-checks: the block lacks what the daily runs: {command}"
                     for command in (wanted - held).elements()]
    return problems


def reconstruction_problems(pages: dict[str, str]) -> list[str]:
    """The lines of the pages that the root test NoTrackedFileNamesTheReconstruction refuses, fenced code included."""
    listed = json.loads(RECONSTRUCTION_NAMES.read_text(encoding="utf-8"))
    names, allowed = re.compile("|".join(listed["names"])), listed["allowed"]
    keyword = re.compile(allowed["keyword"])
    problems = []
    for page, text in pages.items():
        for number, line in enumerate(text.split("\n"), 1):
            found = list(names.finditer(line))
            if found and not (page == allowed["file"] and all(keyword.match(line, match.start()) for match in found)):
                problems.append(f"{page}:{number}: reconstruction: the line names the source reconstruction the project does not use; "
                                "cite the executable address instead")
    return problems


def repository_files(root: Path) -> list[str]:
    out = subprocess.run(["git", "-C", str(root), "ls-files", "--cached", "--others", "--exclude-standard"],
                         capture_output=True, text=True, check=True).stdout
    return sorted({line for line in out.splitlines() if line and (root / line).is_file()})


def walk_files(root: Path) -> list[str]:
    found = []
    for base, _dirs, names in os.walk(root):
        for name in names:
            found.append(os.path.relpath(os.path.join(base, name), root).replace(os.sep, "/"))
    return sorted(found)


def strip_fences(text: str) -> str:
    """Blank the fenced code blocks, keeping every line break, so a link written as an example is not a link."""
    out, fence = [], ""
    for line in text.split("\n"):
        stripped = line.lstrip()
        opener = re.match(r"(`{3,}|~{3,})", stripped)
        if fence:
            if opener and opener.group(1)[0] == fence[0] and len(opener.group(1)) >= len(fence) and stripped.strip() == opener.group(1):
                fence = ""
            out.append("")
        elif opener:
            fence = opener.group(1)
            out.append("")
        else:
            out.append(line)
    return "\n".join(out)


def strip_code(text: str) -> str:
    """Blank the fenced blocks and the inline code too, keeping the line numbers."""
    return INLINE_CODE.sub(lambda match: re.sub(r"[^\n]", " ", match.group(0)), strip_fences(text))


def slug(heading: str) -> str:
    """GitHub's anchor of a heading: lower case, no punctuation but ``-`` and ``_``, spaces to ``-``."""
    text = re.sub(r"`", "", heading)
    text = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"<[^>]+>", "", text)
    text = text.lower().strip()
    text = re.sub(r"[^\w\- ]", "", text, flags=re.UNICODE)
    return text.replace(" ", "-")


def anchors_of(text: str) -> set[str]:
    anchors: set[str] = set()
    seen: dict[str, int] = {}
    for line in strip_fences(text).split("\n"):
        match = HEADING.match(line)
        if match:
            base = slug(match.group(2))
            count = seen.get(base, 0)
            seen[base] = count + 1
            anchors.add(base if count == 0 else f"{base}-{count}")
        for html_id in HTML_ID.findall(line):
            anchors.add(html_id)
    return anchors


def link_targets(body: str) -> list[tuple[int, str]]:
    """Every link target of the page text (inline links, images and reference definitions) with its line number."""
    found = []
    for pattern in (INLINE_LINK, REFERENCE_DEFINITION):
        for match in pattern.finditer(body):
            target = match.group(1) or match.group(2)
            if pattern is REFERENCE_DEFINITION and not re.search(r"[./#]", target):
                continue  # prose such as "[name]: running unless ...", not a definition of a path
            found.append((body.count("\n", 0, match.start()) + 1, target))
    return found


def source_problems(present: set[str], texts: dict[str, str], known: dict[tuple[str, str], int]) -> list[str]:
    """The source files that `texts` name and nobody has, past the counts of `known`; the Python tests name invented ones."""
    missing: dict[tuple[str, str], list[int]] = {}
    for f, text in texts.items():
        if f in SYNTHETIC_PATH_FILES or f.startswith(SKIP_PATH_PREFIXES) or (Path(f).name.startswith("test_") and f.endswith(".py")):
            continue
        folders = [parent.as_posix() for parent in Path(f).parents]
        for number, line in enumerate(text.split("\n"), 1):
            for named in SOURCE_PATH.findall(line):
                path = re.sub(r"^(?:\.\./)+", "", named)
                if path not in present and not any(os.path.normpath(f"{folder}/{named}") in present for folder in folders):
                    missing.setdefault((f, path), []).append(number)
    problems = [f"{f}:{number}: source: {path} does not exist" for (f, path), numbers in missing.items() if len(numbers) > known.get((f, path), 0)
                for number in numbers]
    return problems + [f"{f}: stale: KNOWN_MISSING_SOURCES counts {count} of {path}, the page names it {len(missing.get((f, path), ()))} times"
                       for (f, path), count in known.items() if len(missing.get((f, path), ())) < count]


def check(root: Path, files: list[str], known_orphans: tuple[str, ...] | None = None) -> list[str]:
    known = KNOWN_ORPHANS if known_orphans is None else known_orphans
    present = set(files)
    dirs: set[str] = set()
    for f in files:
        for parent in Path(f).parents:
            dirs.add(parent.as_posix())
    pages = [f for f in files if f.endswith(".md")]
    texts: dict[str, str] = {}
    for f in files:
        if f.endswith(CODE_SUFFIXES) or f == "arcanum":
            try:
                texts[f] = (root / f).read_text(encoding="utf-8", errors="replace")
            except OSError:
                pass
    anchor_cache: dict[str, set[str]] = {}
    problems: list[str] = []
    inbound: dict[str, int] = {}
    named_by_code: set[str] = set()

    def anchors(path: str) -> set[str]:
        if path not in anchor_cache:
            anchor_cache[path] = anchors_of(texts.get(path, ""))
        return anchor_cache[path]

    owner_pages = {page: texts[page] for page in pages
                   if page in texts and (page == OWNER_LIST or page.startswith(OWNER_FOLDER + "/"))}
    if owner_pages:
        problems.extend(owner_check_problems(owner_pages))

    records = {page: texts[page] for page in pages if page in texts}
    problems += reconstruction_problems(records) + rule_problems(records)
    problems += coverage_problems(records) + ledger_problems(records, LEDGER_AREA_LINES if known_orphans is None else 0)

    problems += [f"{page}: empty: the page has no text" for page in pages
                 if page.startswith("docs/") and page in texts and not texts[page].strip()]
    for page in pages:
        for number, line in enumerate(strip_fences(texts.get(page, "")).split("\n"), 1):
            if CONFLICT_MARKER.match(line):
                problems.append(f"{page}:{number}: conflict: merge-conflict marker left in the page")
        body = strip_code(texts.get(page, ""))
        base = Path(page).parent
        for number, target in link_targets(body):
            if re.match(r"^(?:[a-z][a-z0-9+.-]*:|//)", target):
                continue
            path, _, anchor = target.partition("#")
            path = unquote(path.split("?", 1)[0])
            if path == "":
                resolved = page
            else:
                resolved = os.path.normpath((base / path).as_posix()).replace(os.sep, "/")
                if resolved not in present and resolved not in dirs:
                    problems.append(f"{page}:{number}: link: {target} -> {resolved} does not exist")
                    continue
            if resolved != page:
                inbound[resolved] = inbound.get(resolved, 0) + 1
            if anchor and resolved.endswith(".md") and resolved in present:
                wanted = unquote(anchor)
                if wanted not in anchors(resolved) and wanted.lower() not in anchors(resolved):
                    problems.append(f"{page}:{number}: anchor: {target} -> no heading '{anchor}' in {resolved}")
        # a path named in backticks or prose (not a link) must exist too
        prose = INLINE_LINK.sub("", texts.get(page, ""))
        for number, line in enumerate(prose.split("\n"), 1):
            for named in DOC_PATH.findall(line):
                _check_named(problems, present, dirs, f"{page}:{number}", named)

    for f, text in texts.items():
        if f.endswith(".md") or f in SYNTHETIC_PATH_FILES:
            continue
        for number, line in enumerate(text.split("\n"), 1):
            for named in DOC_PATH.findall(line):
                _check_named(problems, present, dirs, f"{f}:{number}", named)
                named_by_code.add(re.sub(r"^(?:\.\./)+", "", named))

    for page in pages:
        if not page.startswith("docs/") or page == "docs/README.md":
            continue
        folder = Path(page).parent.as_posix()
        in_linked_folder = folder in TASK_FILE_FOLDERS and folder in inbound
        orphan = inbound.get(page, 0) == 0 and page not in named_by_code and not in_linked_folder
        if orphan and page not in known:
            problems.append(f"{page}: orphan: no page links to it")
        if not orphan and page in known:
            problems.append(f"{page}: stale: it is in KNOWN_ORPHANS but is linked")
    for page in known:
        if page not in present:
            problems.append(f"{page}: stale: it is in KNOWN_ORPHANS but does not exist")
    if "AGENTS.md" in present:  # the synthetic trees of the self-test have no agent rules
        problems += root_check_problems(texts)
    if "arcanum" in present:    # nor a launcher
        import_from_repository()
        from tools.local_dev import docs_instructions, notices
        problems += notices.problems_of(present, root)
        problems += docs_instructions.problems_of(present, texts, docs_instructions.launcher_parser(root))
    problems += source_problems(present, texts, KNOWN_MISSING_SOURCES if known_orphans is None else {})
    return problems


def _check_named(problems: list[str], present: set[str], dirs: set[str], where: str, named: str) -> None:
    path = re.sub(r"^(?:\.\./)+", "", named)
    if path.startswith(SKIP_PATH_PREFIXES) or "*" in path:
        return
    if path not in present and path not in dirs:
        problems.append(f"{where}: path: {named} does not exist")


def _write(root: Path, tree: dict[str, str]) -> None:
    for name, text in tree.items():
        (root / name).parent.mkdir(parents=True, exist_ok=True)
        (root / name).write_text(text, encoding="utf-8")


def self_test() -> int:
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        _write(root, {
            "docs/README.md": ("# Index\n\n[a](a.md) and [b section](b.md#second-part) and [same](#index)\n"
                               "and a [wrapped\nlink text](c.md#a-title-with-code-and-link-1) and ![img](img.png) and\n"
                               "[![badge](img.png)](d.md) and [ref][r] and [angle](<e f.md>) and [enc](e%20f.md)\n\n"
                               "[r]: a.md\n"),
            "docs/a.md": "# A\n\nSee `docs/b.md` and [back](README.md).\n\n```\n[not a link](missing.md)\n```\n"
                         "~~~\n```\n[still not](missing.md)\n```\n~~~\n`[inline](missing.md)` and `docs/*.md` and docs/<area>.md\n",
            "docs/b.md": "# B\n\n## Second part\n\n## Second part\n\n[dup](#second-part-1)\n",
            "docs/c.md": "# C\n\n## A `title` with [code](d.md) and link, 1\n",
            "docs/d.md": "# D\n",
            "docs/e f.md": "# E\n",
            "docs/img.png": "",
            "tools/x.py": "# docs/a.md is cited by code\n",
            "docs/named.md": "# Named only by code\n",
            "tools/y.py": "NAMED = '../docs/named.md'\n",
        })
        found = check(root, walk_files(root), ())
        if found:
            print("self-test: clean tree reported problems:")
            print("\n".join(found))
            return 1
        # every finding kind, and the edge cases, must be found
        _write(root, {
            "docs/README.md": ("# Index\n\n[a](a.md) [b](b.md#nope) [gone](gone.md) [dup](b.md#second-part-2)\n"
                               "[wrapped\ntext](gone2.md) [![i](img.png)](gone3.md)\n\n[r]: gone4.md\n"),
            "docs/a.md": "# A\n\nSee `docs/missing.md` and `docs/<area>.md`.\n",
            "docs/b.md": "# B\n",
            "docs/orphan.md": "# Orphan\n",
            "tools/x.py": "# docs/also-missing.md\n",
        })
        found = check(root, walk_files(root), ())
        text = "\n".join(found)
        wanted = ["link: gone.md", "anchor: b.md#nope", "anchor: b.md#second-part-2", "link: gone2.md", "link: gone3.md",
                  "link: gone4.md", "path: docs/missing.md", "docs/orphan.md: orphan", "path: docs/also-missing.md"]
        missing = [k for k in wanted if k not in text]
        if missing or "<area>" in text:
            print("self-test: expected findings missing or wrong:", missing)
            print(text)
            return 1
        text = "\n".join(check(root, walk_files(root), ("docs/orphan.md", "docs/gone-entry.md", "docs/b.md")))
        if "docs/orphan.md: orphan" in text or "docs/gone-entry.md: stale" not in text or "docs/b.md: stale" not in text:
            print("self-test: KNOWN_ORPHANS handling is wrong:")
            print(text)
            return 1
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        _write(root, {"docs/README.md": "# Index\n\n[m](m.md)\n",
                      "docs/m.md": "# M\n\n<<<<<<< HEAD\nx\n=======\ny\n>>>>>>> origin/main\n\n```\n<<<<<<< HEAD\n```\n"})
        found = [line for line in check(root, walk_files(root), ()) if ": conflict:" in line]
        if [line.split(": conflict:")[0] for line in found] != ["docs/m.md:3", "docs/m.md:7"]:
            print("self-test: conflict markers wrong:", found)
            return 1
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        _write(root, {"docs/README.md": "# Index\n\n[e](empty.md) [b](sub/blank.md) [f](full.md)\n", "docs/empty.md": "",
                      "docs/sub/blank.md": " \n\t\n", "docs/full.md": "x\n", "tools/empty.md": ""})
        found = check(root, walk_files(root), ())
        if [line.split(": empty:")[0] for line in found] != ["docs/empty.md", "docs/sub/blank.md"]:
            print("self-test: empty pages are wrong:", found)
            return 1
    texts = {"docs/a.md": "`src/A/X.cs` [x](../src/A/X.cs) src/A/Gone.cs:12 src/A/Gone.cs tools/lab.py\nhttps://host/blob/0123abc/src/A/Old.cs src/A/*.cs\n",
             "experiments/lab/README.md": "tools/run.sh tools/none.sh\n", "tools/test_x.py": "src/Invented.cs\n"}
    found = source_problems({"src/A/X.cs", "experiments/lab/tools/run.sh", *texts}, texts, {("docs/a.md", "src/A/Gone.cs"): 2, ("docs/a.md", "src/A/X.cs"): 1})
    if [line.split(" does not")[0].split(" of ")[0] for line in found] != [
            "docs/a.md:1: source: tools/lab.py", "experiments/lab/README.md:1: source: tools/none.sh", "docs/a.md: stale: KNOWN_MISSING_SOURCES counts 1"]:
        print("self-test: missing source files are wrong:", found)
        return 1
    if len(source_problems({"docs/a.md"}, {"docs/a.md": "src/A/Gone.cs src/A/Gone.cs"}, {("docs/a.md", "src/A/Gone.cs"): 1})) != 2:
        print("self-test: a page may name a missing file more often than its line counts")
        return 1
    good_list = ("## ARC-DEV-1 — x\n\n| # | Step | Expected | Status |\n| --- | --- | --- | --- |\n"
                 "| 1 | A. | B. | open |\n| 2 | C. | D. | same (note) |\n")
    if owner_check_problems({OWNER_LIST: good_list}):
        print("self-test: a clean owner list reported problems")
        return 1
    bad_list = good_list + "| x | A. | B. | open |\n| 3 | A. |  | open |\n| 4 | A. | B. | done |\n"
    found = owner_check_problems({OWNER_LIST: bad_list})
    if [line.split(": owner:")[0] for line in found] != [f"{OWNER_LIST}:{n}" for n in (7, 8, 9)]:
        print("self-test: owner list findings are wrong:", found)
        return 1
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        _write(root, {OWNER_LIST: bad_list, "docs/README.md": "# Index\n\n[l](project/owner-recheck-list.md)\n"})
        if sum(": owner:" in line for line in check(root, walk_files(root), ())) != 3:
            print("self-test: check() does not report the owner list")
            return 1
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        task = good_list.replace("ARC-DEV-1", "ARC-DEV-2")
        _write(root, {OWNER_LIST: good_list, f"{OWNER_FOLDER}/README.md": "# Checks\n", f"{OWNER_FOLDER}/ARC-DEV-2.md": task,
                      "docs/README.md": "# Index\n\n[l](project/owner-recheck-list.md) [f](project/owner-rechecks/)\n"})
        if check(root, walk_files(root), ()):
            print("self-test: a clean task file reported problems:", check(root, walk_files(root), ()))
            return 1
        _write(root, {f"{OWNER_FOLDER}/ARC-DEV-3.md": task,
                      "docs/README.md": "# Index\n\n[l](project/owner-recheck-list.md)\n"})
        text = "\n".join(check(root, walk_files(root), ()))
        if f"{OWNER_FOLDER}/ARC-DEV-3.md:1: owner:" not in text or f"{OWNER_FOLDER}/ARC-DEV-2.md: orphan" not in text:
            print("self-test: task file findings are wrong:", text)
            return 1
    register, page = "docs/requirements/world.md", f"{COVERAGE_FOLDER}/FR-WORLD-001"
    good = {register: "# World\n\n### FR-WORLD-001 — Maps\n", f"{COVERAGE_FOLDER}/world.md": "# World\n\n- a\n- b\n",
            f"{page}.md": "# [FR-WORLD-001](../world.md) — Maps\n\nStatus: Implemented\n\n## Implemented\n\nA.\n\nB.\n\n"
                          "## Left\n\nNone.\n\n## Documents\n",
            f"{page}.ARC-DEV-1.md": "# [FR-WORLD-001](FR-WORLD-001.md), ARC-DEV-1\n\nC.\n\n## Left\n\nD.\n"}
    main_page, task_page = good[f"{page}.md"], good[f"{page}.ARC-DEV-1.md"]
    faults = [({register: good[register] + "\n### FR-WORLD-002 — More\n"}, "FR-WORLD-002 has no page"),
              ({f"{COVERAGE_FOLDER}/FR-WORLD-009.md": main_page}, "name is not"),
              ({f"{COVERAGE_FOLDER}/ARC-DEV-1.md": task_page}, "name is not"),
              ({f"{COVERAGE_FOLDER}/notes.md": "# Notes\n"}, "name is not"),
              ({f"{COVERAGE_FOLDER}/world.md": "# World\n\nStatus: Implemented\n"}, ":3: record: statuses and rows"),
              ({f"{COVERAGE_FOLDER}/world.md": "# World\n\nFR-WORLD-001|Implemented\n"}, ":3: record: statuses and rows"),
              ({"docs/requirements/review.md": "# Review\n", f"{COVERAGE_FOLDER}/review.md": "# Review\n"}, "name is not"),
              ({f"{page}.ARC-DEV-2.md": task_page}, "starts with"),
              ({f"{page}.ARC-DEV-1.md": task_page + "\nStatus: Implemented\n"}, "status stands on"),
              ({f"{page}.md": main_page.replace("Implemented\n\n##", "Done\n\n##", 1)}, "one line 'Status: '"),
              ({f"{page}.md": main_page.replace("## Left", "## Missing")}, "headings are"),
              ({f"{page}.md": main_page.replace("A.\n\nB.", "A.\nB.")}, ":8: record: a blank line")]
    if coverage_problems(good):
        print("self-test: clean coverage pages reported problems:", coverage_problems(good))
        return 1
    for change, expected in faults:
        found = coverage_problems(good | change)
        if len(found) != 1 or expected not in found[0]:
            print(f"self-test: coverage fault '{expected}' gives:", found)
            return 1
    area, task = f"{LEDGER_FOLDER}/scripts.md", f"{LEDGER_FOLDER}/ARC-DEV-7.md"
    ledger = {area: "# S\n\n## A\n\n| ID | X |\n| --- | --- |\n| A1 | x |\n", task: "# T\n\n| ID | X |\n| --- | --- |\n| R7-1 | x |\n"}
    if ledger_problems(ledger, 4) or any(len(ledger_problems(change, 4)) != 1 for change in (
            ledger | {area: ledger[area] + "|A2|y|\n"}, ledger | {area: ledger[area] + "A2|y\n"}, ledger | {area: ledger[area].replace("| A1 | x |\n", "")})):
        print("self-test: the line count of the ledger's area files is wrong")
        return 1
    if [line.split(": record:")[0] for line in ledger_problems(ledger | {task: ledger[task] + "|A2 | x |\n| R71-1 | x |\nR7-1|x\n\n| Kind | n |\n| two | 2 |\n"}, 4)] != [f"{task}:{n}" for n in (6, 7, 8)]:
        print("self-test: the row IDs of a ledger task file are wrong")
        return 1
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        _write(root, good | {task: ledger[task], area: "# S\n", "docs/README.md": "# I\n\n[w](requirements/world.md) [a](requirements/coverage/world.md) "
                             "[c](requirements/coverage/) [l](research/ledger/) [s](research/ledger/scripts.md)\n"})
        if check(root, walk_files(root), ()):
            print("self-test: clean record files reported problems:", check(root, walk_files(root), ()))
            return 1
        _write(root, {task: ledger[task] + "| A2 | x |\n", f"{page}.ARC-DEV-2.md": task_page})
        if sum(": record:" in line for line in check(root, walk_files(root), ())) != 2:
            print("self-test: check() does not report the record files")
            return 1
    rules = {RULE_REGISTRY: "# R\n\n[p](../player/rule-differences.md)\n\n## Registry\n\n| Domain | Profile | Switch | ID |\n| --- | --- | --- | --- |\n"
             "| A | `P` | `One` | x `Other` |\n| A | `P` | `Two` | x |\n| A | `P` | `Three` | x |\n\n| Note | `P` | `Later` | x |\n",
             RULE_PAGE: "# D\n\n| No. | Original | Switch |\n| --- | --- | --- |\n| 1 | a | `One` |\n| 2 | b `c` | `Two`, `Three` |\n| 3 | d | #7 |\n",
             "docs/README.md": "# I\n\n[r](world/rule-modes.md)\n"}
    for change, wanted in (({}, []), ({RULE_PAGE: rules[RULE_PAGE].replace(", `Three`", "")}, ["Three of"]),
                           ({RULE_PAGE: rules[RULE_PAGE].replace("#7", "`Gone`")}, ["Gone is not"]),
                           ({RULE_PAGE: rules[RULE_PAGE].replace("| 3 |", "| 1 |")}, ["number 1 is used twice"]),
                           ({RULE_REGISTRY: rules[RULE_REGISTRY].replace("| Domain |", "| Area |")}, ["was not found"])):
        with tempfile.TemporaryDirectory() as tmp:
            _write(Path(tmp), rules | change)
            found = check(Path(tmp), walk_files(Path(tmp)), ())
        if len(found) != len(wanted) or any(": rules: " not in line or part not in line for line, part in zip(found, wanted)):
            print("self-test: the comparison of the rule differences is wrong:", found)
            return 1
    short = "C" + "E"  # the same lines as in FunctionRegistryTests.TheListRefusesEachNameAndAllowsTheKeywordInItsPage
    refused = ["see Arcanum-" + "ce", "commit a7ff41" + "b0", f"as {short} does", f"{short}_name", "[text][" + "ce]", f"`{short}:2`"]
    study = "docs/research/dialog-evidence.md"
    named = {"docs/a.md": "\n".join([*refused, "ONCE", f"X{short}", f"{short}2", "ce"]),
             study: f"`{short}:2` and `{short}:2`\n`{short}:2` and {short}\n"}
    wanted = [f"docs/a.md:{number}" for number in range(1, len(refused) + 1)] + [f"{study}:2"]
    with tempfile.TemporaryDirectory() as tmp:
        _write(Path(tmp), named)
        found = [line.split(": reconstruction:")[0] for line in check(Path(tmp), walk_files(Path(tmp)), ()) if ": reconstruction:" in line]
    if found != wanted:
        print("self-test: the lines that name the reconstruction are wrong:", found)
        return 1
    if RECONSTRUCTION_NAMES.name not in RECONSTRUCTION_TEST.read_text(encoding="utf-8"):
        print(f"self-test: {RECONSTRUCTION_TEST.name} no longer reads {RECONSTRUCTION_NAMES.name}")
        return 1
    if slug("A `title` with [code](x.md) and link, 1") != "a-title-with-code-and-link-1":
        print("self-test: slug")
        return 1
    import_from_repository()
    from tools.local_dev import docs_instructions
    if wrong := docs_instructions.self_test():
        print("self-test: the instructions of the agents or where-is-what:", *wrong, sep="\n")
        return 1
    print("docs_check self-test passed")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--self-test", action="store_true", help="run on a synthetic tree")
    parser.add_argument("--root", default=None, help="repository root (default: the parent of tools/)")
    args = parser.parse_args()
    if args.self_test:
        return self_test()
    root = Path(args.root).resolve() if args.root else Path(__file__).resolve().parents[1]
    problems = check(root, repository_files(root))
    for problem in problems:
        print(problem)
    print(f"docs_check: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
