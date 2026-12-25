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
              count as a link). A task file of the owner's checks counts as linked when its folder is.
* ``owner``   a row of the owner's checks (``docs/project/owner-recheck-list.md`` and the task files in
              ``docs/project/owner-rechecks/``) with a bad step id, a missing column or an unknown status, a task file
              with another task's name, or a new section in the closed list (the parser is ``tools/local_dev/owner_checks.py``, ARC-DEV-2186).
* ``conflict`` a line of a page that starts with a merge-conflict marker (``<<<<<<<`` or ``>>>>>>>`` plus a space or the
              line end), outside fenced code (ARC-DEV-3220).
* ``stale``   an entry of ``KNOWN_ORPHANS`` that no longer exists or is no longer an orphan, or of ``KNOWN_MISSING_SOURCES`` that
              counts more than the page names.
* ``root-checks`` the root check block of ``AGENTS.md`` or of ``docs/workflow/toolchain.md`` is missing or differs from
              the commands of the daily build (``check_steps`` in ``tools/local_dev/daily.py``, ARC-DEV-3821; importing
              it needs Python 3.10+).

Links inside fenced code blocks and inline code are examples, not links.
"""
from __future__ import annotations

import argparse
from collections import Counter
import importlib.util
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
}
# files whose docs/ paths are synthetic test data, not references
SYNTHETIC_PATH_FILES = ("tools/local_dev/test_smoke_zones.py", "tools/docs_check.py")


OWNER_LIST = "docs/project/owner-recheck-list.md"
OWNER_FOLDER = "docs/project/owner-rechecks"
CONFLICT_MARKER = re.compile(r"^(?:<{7}|>{7})(?: |$)")
OWNER_PARSER = Path(__file__).resolve().parent / "local_dev" / "owner_checks.py"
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


def daily_root_checks() -> list[str]:
    """The commands of the daily build's root check steps, one per line of a root check block."""
    repo = str(Path(__file__).resolve().parents[1])
    if repo not in sys.path:
        sys.path.append(repo)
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
        in_linked_folder = Path(page).parent.as_posix() == OWNER_FOLDER and OWNER_FOLDER in inbound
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
    if slug("A `title` with [code](x.md) and link, 1") != "a-title-with-code-and-link-1":
        print("self-test: slug")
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
