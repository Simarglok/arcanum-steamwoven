"""What the instructions of the agents and the page "where is what" may name; `tools/docs_check.py` reports it.

``instructions`` a tracked path or an ``./arcanum`` command, action or option that does not exist, named in AGENTS.md, .claude/,
                 docs/workflow/ or docs/architecture/where-is-what.md. A ``*`` or ``<placeholder>`` has to fit at least one file or folder;
                 a command is read in code only, up to ``--``. LOCAL_PATHS lists what is ignored by git and may be named.
``one-file``     AGENTS.md with more than AGENTS_BYTES bytes, or a CLAUDE.md or CLAUDE.local.md in any folder: Codex cuts project instructions at
                 32 KiB, and Claude Code does not read AGENTS.md by itself when one of the other two lies in the
                 session's folder or above it. Neither name is in .gitignore, so that an untracked one is found too (ARC-DEV-6171).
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
AGENTS_BYTES = 28_000               # below the 32,768 of Codex (project_doc_max_bytes), which counts the user's own AGENTS.md too
HIDES_AGENTS = ("CLAUDE.md", "CLAUDE.local.md")
LOCAL_PATHS = (".claude/settings.json", ".claude/settings.local.json", ".claude/worktrees")
CODE = re.compile(r"(?ms)^ *```.*?^ *```|(?<!`)(`+)(?!`).+?(?<!`)\1(?!`)")
WORD = re.compile(r"""(?:<[^>]*>|"[^"]*"|'[^']*'|\S)+""")        # a placeholder or a quoted name with spaces is one word
COMMAND = re.compile(r"\./arcanum(?=\s)((?:<[^>`\n]*>|\|(?=\S)|[^`#;&|()\n])+)")


def is_instruction(path: str) -> bool:
    return path in ("AGENTS.md", WHERE) or path.endswith(".md") and path.startswith((".claude/", "docs/workflow/"))


def path_problems(page: str, text: str, present: set[str]) -> list[str]:
    folders = {parent.as_posix() for path in present for parent in Path(path).parents} - {"."}
    roots = "|".join(sorted(re.escape(folder) for folder in folders if "/" not in folder))
    named = re.compile(rf"(?<![\w./~$*<>{{}}-])(?:\.\.?/)*((?:{roots})/(?:<[^>\n]*>|[\w.*/+@-])*)")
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


def command_faults(words: list[str], parser: argparse.ArgumentParser, above: dict | None = None, said: str = "./arcanum") -> list[str]:
    """Reads the words after `./arcanum` as the launcher would; a word in capitals or in brackets is a placeholder and fits."""
    options = (above or {}) | parser._option_string_actions
    places = [action for action in parser._actions if not action.option_strings]
    value_of = None
    for number, word in enumerate(words, 1):
        if word == "--":
            break
        if word.startswith("-") and word.strip("-"):
            name, equals, _ = word.partition("=")
            if name not in options:
                return [f"{said} has no option {name}"]
            value_of = None if equals or options[name].nargs == 0 else options[name]
            continue
        action, value_of = value_of, None
        if action is None:
            if not places:
                return [f"{said} takes no {word}"] if re.fullmatch(r"[a-z][a-z0-9-]*", word) else []
            action = places[0] if places[0].nargs in ("*", "+", argparse.REMAINDER) else places.pop(0)
        if action.nargs == argparse.REMAINDER:
            break
        named = [part for part in word.split("|") if re.fullmatch(r"[a-z][a-z0-9-]*", part)]
        if action.choices and (wrong := [part for part in named if part not in action.choices]):
            return [f"{said} {part} does not exist" for part in wrong]
        if isinstance(action, argparse._SubParsersAction):              # each of `pr|map` reads the rest for itself
            return [fault for part in named for fault in command_faults(words[number:], action.choices[part], options, f"{said} {part}")]
    return []


def command_problems(page: str, text: str, launcher: argparse.ArgumentParser) -> list[str]:
    problems = []
    for code in CODE.finditer(text):
        lines = code[0].replace("\\\n", "  ")           # as long as before, so that the places in the text stay
        for command in COMMAND.finditer(lines if lines.lstrip().startswith("```") else lines.replace("\n", " ")):
            number = text.count("\n", 0, code.start() + command.start()) + 1
            words = [word.strip("[]\"',.:") or word for word in WORD.findall(re.sub(", +", ",", command[1]))]        # a list wrapped after its comma is one word
            problems += [f"{page}:{number}: instructions: {fault}" for fault in command_faults(words, launcher)]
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


def one_file_problems(present: set[str], agents: str) -> list[str]:
    problems = [f"{path}: one-file: AGENTS.md is the one file of agent instructions, and a Claude Code session in or below the folder of this file does not read it; move the text there"
                for path in sorted(present) if Path(path).name in HIDES_AGENTS]
    if (size := len(agents.encode())) > AGENTS_BYTES:
        problems.append(f"AGENTS.md: one-file: {size} bytes, at most {AGENTS_BYTES}: Codex cuts project instructions at 32768 bytes "
                        "(project_doc_max_bytes); move detail to a linked page")
    return problems


def launcher_parser(root: Path) -> argparse.ArgumentParser:
    """The parser of the project's launcher, so that the commands are not listed a second time."""
    loader = importlib.machinery.SourceFileLoader("arcanum_for_docs_check", str(root / "arcanum"))
    module = importlib.util.module_from_spec(importlib.util.spec_from_loader(loader.name, loader))
    loader.exec_module(module)
    return module.parser()


def problems_of(present: set[str], texts: dict[str, str], launcher: argparse.ArgumentParser) -> list[str]:
    problems = where_problems(texts[WHERE], present) if WHERE in texts else [f"{WHERE}: where: the page is missing"]
    problems += one_file_problems(present, texts.get("AGENTS.md", ""))
    for page in sorted(filter(is_instruction, texts)):
        problems += path_problems(page, texts[page], present) + command_problems(page, texts[page], launcher)
    return problems


def self_test() -> list[str]:
    """What a planted fault of each kind should have reported and did not."""
    launcher = argparse.ArgumentParser()
    commands = launcher.add_subparsers()
    commands.add_parser("run").add_argument("--kind")
    turn = commands.add_parser("turn")
    turn.add_argument("action", nargs="?", choices=("take", "return"))
    turn.add_argument("state", nargs="?", choices=("on", "off"))
    turn.add_argument("--ref")
    smoke = commands.add_parser("smoke").add_subparsers()
    smoke.add_parser("pr").add_argument("--auto", action="store_true")
    smoke.add_parser("map").add_argument("name")
    present = {"AGENTS.md", WHERE, "src/A/Ai/Host.cs", "src/A/HostRules.cs", "src/B/HostRules.cs", "src/A/HostSlot.cs", "tools/x.py", ".claude/a.md"}
    good = {WHERE: "`Rules`, `Host...`, `src/**/<name>.cs`\n\n| Behaviour | Host |\n| --- | --- |\n| walking | `HostSlot`, `Host` |\n",
            "AGENTS.md": "`tools/x.py`, src/A/Ai/, `src/*/Host*.cs`, src/<project>/HostRules.cs. ~/tools/gone.py local/tools/gone.py `.claude/settings.json`\n"
                         "`./arcanum run --kind <a (b) word> -- gone --none`, `./arcanum turn --ref main take`, `./arcanum turn take|return on`, `./arcanum run --kind a,\n b -- gone`, `./arcanum turn ACTION`, `./arcanum smoke pr|<stage>`, `./arcanum smoke\n<stage> --any`, `./tools/x.py`, `./arcanum smoke pr --auto`, `./arcanum smoke map gone`, `./arcanum smoke map \"gone site cave\"`,\n"
                         "./arcanum prose is not read\n\n```sh\n./arcanum smoke pr \\\n  --auto   # gone\n```\n"}
    faults = [("AGENTS.md", "tools/gone.py", "AGENTS.md:1: instructions: tools/gone.py"), (".claude/a.md", "`src/Gone/`", "src/Gone does not"),
              ("docs/workflow/a.md", "src/*/Gone*.cs", "src/*/Gone*.cs does not"), (".claude/rules/a.md", "tests/<x>/a.cs tools/<x>/a.cs", "tools/<x>/a.cs does not"),
              ("AGENTS.md", "`./arcanum gone`", "./arcanum gone does not"), ("AGENTS.md", "\n```sh\n./arcanum smoke gone\n```", ":3: instructions: ./arcanum smoke gone"),
              ("AGENTS.md", "`./arcanum turn gone`", "./arcanum turn gone does not"), ("AGENTS.md", "`./arcanum smoke pr --gone`", "./arcanum smoke pr has no option --gone"),
              ("AGENTS.md", "```sh\n./arcanum smoke pr \\\n  --gone\n```", ":2: instructions: ./arcanum smoke pr has no option --gone"),
              ("AGENTS.md", "`./arcanum smoke pr2`", "pr2 does not"), ("AGENTS.md", "`./arcanum smoke pr --auto2`", "no option --auto2"),
              ("AGENTS.md", "`./arcanum turn take gone`", "gone does not"), ("AGENTS.md", "`./arcanum turn take|gone`", "gone does not"),
              ("AGENTS.md", "`./arcanum smoke pr gone`", "takes no gone"), ("AGENTS.md", "\n`./arcanum turn\n  gone`", ":2: instructions: ./arcanum turn gone does not"),
              ("AGENTS.md", "`./arcanum smoke pr|<stage> --gone`", "smoke pr has no option --gone"), ("AGENTS.md", "`./arcanum smoke pr|map NAME --auto`", "smoke map has no option --auto"),
              ("AGENTS.md", "`./tools/gone.py`", "tools/gone.py does not"),
              ("AGENTS.md", "\u00e9" * (AGENTS_BYTES // 2) + "x", "28001 bytes, at most 28000: Codex cuts project instructions at 32768 bytes"),
              (WHERE, "| a | `Gone` |", "0 files in src/ are named Gone.cs"), (WHERE, "| a | `HostRules` |", "2 files in src/"),
              (WHERE, "`HostGone`", "0 files"), (WHERE, "`Gone...`", "begins with Gone"), (WHERE, "| a | b |\n" * (WHERE_ROWS + 1), "61 rows, at most 60")]
    wrong = [f"clean pages: {line}" for line in problems_of(present, good, launcher)]
    for page, text, expected in faults:
        found = problems_of(present, good | {page: text}, launcher)
        if len(found) != 1 or expected not in found[0]:
            wrong.append(f"'{expected}' gives {found}")
    if found := problems_of(present, good | {"AGENTS.md": "x" * AGENTS_BYTES}, launcher):
        wrong.append(f"AGENTS.md of the largest size gives {[line[:200] for line in found]}")
    for path in ("CLAUDE.md", ".claude/CLAUDE.md", "src/A/CLAUDE.local.md"):
        found = problems_of(present | {path}, good, launcher)
        if len(found) != 1 or not found[0].startswith(f"{path}: one-file: AGENTS.md is the one file"):
            wrong.append(f"{path} gives {found}")
    if len(problems_of(present, {"AGENTS.md": ""}, launcher)) != 1:
        wrong.append("a missing page is not reported")
    return wrong
