"""ARC-DEV-5861: the Markdown files that a test reads, so that a diff of one is not docs-only (docs/workflow/tasks.md#review-publication-and-merge).

- C#: found in the source of `tests/` at each call. A file counts when a string literal there names it, whole or as the last arguments of a
  `Path.Combine`. `unnamed` finds the literals this cannot follow (`"*.md"`, `$"{x}.md"`); a test holds that there are none.
- Python: the names alone say too little, since many tooling tests use the path of a real page as invented data. So `TOOLING` is a list, and
  run_tests.py runs each module through this file, which notes every Markdown file of the repository the process opens and fails the
  module when the list lacks one:

    python3 -B -m tools.local_dev.markdown_reads MODULE_OR_TEST...

Not seen: a file that a program started by a test opens, and the two modules run_tests.py starts by a command of their own (hd_font, hostfxr).
Not counted: a test that reads every tracked file, whatever its name (EXEMPT, and FunctionRegistryTests.NoTrackedFileNamesTheReconstruction).
"""
from __future__ import annotations

from collections.abc import Iterable, Iterator, Sequence
import os
from pathlib import Path
import re
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
# File, or folder with its last slash -> a module that reads it.
TOOLING = {
    "THIRD-PARTY-NOTICES.md": "tools.hd_pack.test_pack_fonts",
    "assets/fonts/": "tools.local_dev.test_package",
    "docs/architecture/source-folders.md": "tools.local_dev.test_move_sources",
    "docs/player/alpha-build.md": "tools.local_dev.test_mac_image",
    "docs/research/area-inventory.md": "tools.local_dev.test_launcher_sync",
    "docs/research/dat-evidence.md": "tools.local_dev.test_launcher_sync",
    "docs/research/original-executable-check.md": "tools.local_dev.test_launcher_sync",
    "docs/ui/steamwoven-interface-census.md": "tools.steamwoven_ui.kit.test_kit_check",
    "docs/ui/steamwoven-interface-trd.md": "tools.steamwoven_ui.codex.test_prompt_library",
    "docs/ui/steamwoven-tool-folders.md": "tools.local_dev.test_ui_tool_folders",
    "docs/workflow/local-development.md": "tools.local_dev.test_launcher_sync",
    "docs/workflow/toolchain.md": "tools.local_dev.test_launcher_sync",
}
EVERY = "*"
# (module, file) -> why this read does not make the file's diff more than docs-only.
EXEMPT = {
    ("tools.local_dev.test_daily", "AGENTS.md"): "docs_check.py, which every docs-only PR runs, makes the same comparison",
    ("tools.local_dev.test_gamepad_export_gates", EVERY): "it hashes every tracked file and expects nothing of the text",
}
UNTRACKED = ("local/", "artifacts/")
_LITERALS = re.compile(r'"[^"\n]*"(?:\s*,\s*"[^"\n]*")*')
_COMMENT = re.compile(r"^\s*//.*$", re.MULTILINE)


def _listed(name: str) -> str | None:
    return next((module for path, module in TOOLING.items() if name == path or path.endswith("/") and name.startswith(path)), None)


def _sources(root: Path) -> Iterator[tuple[str, str]]:
    for path in sorted((root / "tests").rglob("*.cs")):
        if not {"bin", "obj"} & set(path.relative_to(root).parts):
            yield path.relative_to(root).as_posix(), _COMMENT.sub("", path.read_text(encoding="utf-8-sig"))


def _names(text: str) -> Iterator[str]:
    """Each literal that ends in .md, alone and joined with the literals before it in the same argument list."""
    for run in _LITERALS.finditer(text):
        parts = re.findall(r'"([^"\n]*)"', run[0])
        for end, part in enumerate(parts):
            if part.endswith(".md"):
                yield from ("/".join(parts[start:end + 1]) for start in range(end + 1))


def readers(files: Iterable[str], root: Path = ROOT) -> dict[str, str]:
    """The Markdown files of a diff that a test reads, each with one test file or module that does."""
    pages = [name for name in files if name.endswith(".md")]
    found = {name: module for name in pages if (module := _listed(name))}
    if set(pages) <= set(found):
        return found
    for source, text in _sources(root):
        for named in set(_names(text)):
            for page in pages:
                if page == named or page.endswith(f"/{named}"):
                    found.setdefault(page, source)
    return found


def unnamed(root: Path = ROOT) -> list[str]:
    """The C# test literals that stand for Markdown files `readers` cannot name."""
    return [f"{source}: {literal}" for source, text in _sources(root) for literal in re.findall(r'"[^"\n]*"', text)
            if re.search(r'(?:^"|[*?}])\.md"$', literal)]


def unlisted(opened: Iterable[str], names: Sequence[str]) -> list[str]:
    """The Markdown files the tests `names` opened that neither TOOLING nor EXEMPT holds."""
    def exempt(page: str) -> bool:
        return any(file in (page, EVERY) and all(name == module or name.startswith(f"{module}.") for name in names) for module, file in EXEMPT)
    return sorted(page for page in set(opened) if not _listed(page) and not exempt(page))


def record(opened: set[str], root: Path = ROOT) -> None:
    """Notes from now on every Markdown file under `root` that this process opens to read."""
    prefix = f"{root}{os.sep}"

    def hook(event: str, args: tuple[object, ...]) -> None:
        if event != "open" or not isinstance(args[0], (str, bytes)):
            return
        name, mode = os.fsdecode(args[0]), args[1]
        if not name.endswith(".md") or isinstance(mode, str) and not set("r+") & set(mode):
            return
        path = os.path.abspath(name)
        if path.startswith(prefix) and not path[len(prefix):].startswith(UNTRACKED):
            opened.add(Path(path[len(prefix):]).as_posix())
    sys.addaudithook(hook)


def main(names: Sequence[str]) -> int:
    opened: set[str] = set()
    record(opened)
    passed = unittest.main(module=None, argv=["python -m unittest", *names], exit=False).result.wasSuccessful()
    missing = unlisted(opened, names)
    for page in missing:
        print(f"{page} is read by this test and not in TOOLING of tools/local_dev/markdown_reads.py: its diff would merge as docs-only", file=sys.stderr)
    return 0 if passed and not missing else 1


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
