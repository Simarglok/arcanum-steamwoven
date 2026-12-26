"""What the instructions of the agents and the page "where is what" may name; `tools/docs_check.py` reports it.

``instructions`` a tracked path or an ``./arcanum`` command, action or option that does not exist, named in CLAUDE.md, AGENTS.md, .claude/,
                 docs/workflow/ or docs/architecture/where-is-what.md. A ``*`` or ``<placeholder>`` has to fit at least one file or folder;
                 a command is read in code only, up to ``--``. LOCAL_PATHS lists what is ignored by git and may be named.
``where``        a name in the page that is not the name of exactly one file in src/, or more than WHERE_ROWS rows.
"""
from __future__ import annotations

import argparse
import importlib.machinery
import importlib.util
from pathlib import Path
import re

WHERE = "docs/architecture/where-is-what.md"
WHERE_ROWS = 60
LOCAL_PATHS = (".claude/settings.json", ".claude/settings.local.json", ".claude/worktrees")
CODE = re.compile(r"(?ms)^ *```.*?^ *```|(?<!`)(`+)(?!`).+?(?<!`)\1(?!`)")
COMMAND = re.compile(r"\./arcanum((?:[ \t]+|[ \t]*\\?\n[ \t]*)[^`#;&|()\n]+)")


def is_instruction(path: str) -> bool:
    return path in ("CLAUDE.md", "AGENTS.md", WHERE) or path.endswith(".md") and path.startswith((".claude/", "docs/workflow/"))


def path_problems(page: str, text: str, present: set[str]) -> list[str]:
    folders = {parent.as_posix() for path in present for parent in Path(path).parents} - {"."}
    roots = "|".join(sorted(re.escape(folder) for folder in folders if "/" not in folder))
    named = re.compile(rf"(?<![\w./~$*<>{{}}-])(?:\.\./)*((?:{roots})/(?:<[^>\n]*>|[\w.*/+@-])*)")
    problems = []
    for number, line in enumerate(re.sub(r"\]\([^)\s]*\)", "]", text).split("\n"), 1):       # a link's target is checked as a link
        for path in named.findall(line):
            path = path.rstrip("./")
            if path in present or path in folders or any(path == local or path.startswith(local + "/") for local in LOCAL_PATHS):
                continue
            parts = re.split(r"(\*\*/|\*+|<[^>]*>)", path)
            pattern = "".join({"**/": "(?:.*/)?", "**": ".*"}.get(part, "[^/]*") if i % 2 else re.escape(part) for i, part in enumerate(parts))
            pattern += "(?: .*)?" if len(parts) == 1 else ""            # a file name with spaces is cut at the first one
            if not any(re.fullmatch(pattern, known) for known in (present | folders)):
                problems.append(f"{page}:{number}: instructions: {path} does not exist")
    return problems


def command_problems(page: str, text: str, launcher: argparse.ArgumentParser) -> list[str]:
    problems = []
    for code in CODE.finditer(text):
        for command in COMMAND.finditer(code[0]):
            number = text.count("\n", 0, code.start() + command.start()) + 1
            chain, said = [launcher], "./arcanum"
            for word in command[1].replace("\\", " ").split():
                word = word.strip("[]\"',.:")
                if word == "--" or not re.fullmatch(r"-{0,2}[a-z][a-z-]*(=.*)?", word):
                    if word == "--":
                        break
                    continue            # a value or a placeholder
                if word.startswith("-"):
                    if not any(word.split("=")[0] in parser._option_string_actions for parser in chain):
                        problems.append(f"{page}:{number}: instructions: {said} has no option {word}")
                    continue
                places = [action for action in chain[-1]._actions if not action.option_strings and action.choices]
                if not places or len(chain) > 1 and said.count(" ") >= len(chain):
                    continue
                if word not in places[0].choices:
                    problems.append(f"{page}:{number}: instructions: {said} {word} does not exist")
                    break
                said += f" {word}"
                if isinstance(places[0].choices, dict):
                    chain.append(places[0].choices[word])
    return problems


def where_problems(text: str, present: set[str]) -> list[str]:
    files: dict[str, int] = {}
    for path in present:
        if path.startswith("src/") and path.endswith(".cs"):
            files[Path(path).stem] = files.get(Path(path).stem, 0) + 1
    problems, rows = [], 0
    for number, line in enumerate(text.split("\n"), 1):
        row = line.startswith("| ") and not line.startswith(("| Behaviour |", "| ---"))
        rows += row
        for name in re.findall(r"`([^`]+)`", line):
            prefix = name.removesuffix("...").removesuffix("*")
            if prefix != name and re.fullmatch(r"\w+", prefix):
                if not any(known.startswith(prefix) for known in files):
                    problems.append(f"{WHERE}:{number}: where: no file in src/ begins with {prefix}")
            elif (row or re.fullmatch(r"(?:[A-Z]+[a-z0-9]+){2,}", name)) and files.get(name) != 1:
                problems.append(f"{WHERE}:{number}: where: {files.get(name, 0)} files in src/ are named {name}.cs, not one")
    if rows > WHERE_ROWS:
        problems.append(f"{WHERE}: where: {rows} rows, at most {WHERE_ROWS}")
    return problems


def launcher_parser(root: Path) -> argparse.ArgumentParser:
    """The parser of the project's launcher, so that the commands are not listed a second time."""
    loader = importlib.machinery.SourceFileLoader("arcanum_for_docs_check", str(root / "arcanum"))
    module = importlib.util.module_from_spec(importlib.util.spec_from_loader(loader.name, loader))
    loader.exec_module(module)
    return module.parser()


def problems_of(present: set[str], texts: dict[str, str], launcher: argparse.ArgumentParser) -> list[str]:
    problems = where_problems(texts[WHERE], present) if WHERE in texts else [f"{WHERE}: where: the page is missing"]
    for page in sorted(filter(is_instruction, texts)):
        problems += path_problems(page, texts[page], present) + command_problems(page, texts[page], launcher)
    return problems


def self_test() -> list[str]:
    """What a planted fault of each kind should have reported and did not."""
    launcher = argparse.ArgumentParser()
    commands = launcher.add_subparsers()
    commands.add_parser("run").add_argument("--kind")
    commands.add_parser("turn").add_argument("action", nargs="?", choices=("take", "return"))
    smoke = commands.add_parser("smoke").add_subparsers()
    smoke.add_parser("pr").add_argument("--auto", action="store_true")
    smoke.add_parser("map").add_argument("name")
    present = {"AGENTS.md", WHERE, "src/A/Ai/Host.cs", "src/A/HostRules.cs", "src/B/HostRules.cs", "src/A/HostSlot.cs", "tools/x.py", ".claude/a.md"}
    good = {WHERE: "`Rules`, `Host...`, `src/**/<name>.cs`\n\n| Behaviour | Host |\n| --- | --- |\n| walking | `HostSlot`, `Host` |\n",
            "AGENTS.md": "`tools/x.py`, src/A/Ai/, `src/*/Host*.cs`, src/<project>/HostRules.cs. ~/tools/gone.py local/tools/gone.py `.claude/settings.json`\n"
                         "`./arcanum run --kind solo -- gone --none`, `./arcanum turn take`, `./arcanum smoke pr --auto`, `./arcanum smoke map gone`,\n"
                         "./arcanum prose is not read\n\n```sh\n./arcanum smoke pr \\\n  --auto   # gone\n```\n"}
    faults = [("AGENTS.md", "tools/gone.py", "AGENTS.md:1: instructions: tools/gone.py"), (".claude/a.md", "`src/Gone/`", "src/Gone does not"),
              ("docs/workflow/a.md", "src/*/Gone*.cs", "src/*/Gone*.cs does not"), ("CLAUDE.md", "tests/<x>/a.cs tools/<x>/a.cs", "tools/<x>/a.cs does not"),
              ("AGENTS.md", "`./arcanum gone`", "./arcanum gone does not"), ("AGENTS.md", "\n```sh\n./arcanum smoke gone\n```", ":3: instructions: ./arcanum smoke gone"),
              ("AGENTS.md", "`./arcanum turn gone`", "./arcanum turn gone does not"), ("AGENTS.md", "`./arcanum smoke pr --gone`", "./arcanum smoke pr has no option --gone"),
              (WHERE, "| a | `Gone` |", "0 files in src/ are named Gone.cs"), (WHERE, "| a | `HostRules` |", "2 files in src/"),
              (WHERE, "`HostGone`", "0 files"), (WHERE, "`Gone...`", "begins with Gone"), (WHERE, "| a | b |\n" * (WHERE_ROWS + 1), "61 rows, at most 60")]
    wrong = [f"clean pages: {line}" for line in problems_of(present, good, launcher)]
    for page, text, expected in faults:
        found = problems_of(present, good | {page: text}, launcher)
        if len(found) != 1 or expected not in found[0]:
            wrong.append(f"'{expected}' gives {found}")
    if len(problems_of(present, {"AGENTS.md": ""}, launcher)) != 1:
        wrong.append("a missing page is not reported")
    return wrong
