"""ARC-DEV-6167: the topic folders of tools/steamwoven_ui are those of docs/ui/steamwoven-tool-folders.md, and every module in them loads.

It runs in the private venv of schematic.py (VENV_MODULES of run_tests.py): a module that lacks a library fails here by name, it is never skipped."""
from __future__ import annotations

import ast
from collections import Counter
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import unittest

from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT / "tools" / "steamwoven_ui"
PAGE = ROOT / "docs" / "ui" / "steamwoven-tool-folders.md"
# image_archive.py: every line of work calls it, not only the interface, and running tasks and AGENTS.md name its path (coordinator's decision, ARC-DEV-6167)
FLAT = {"__init__.py", "image_archive.py"}
# tests that are not named after a module beside them: test -> what they test
OTHER_TESTS = {"schematics/test_schematic_tool.py": "schematics/schematic.py", "shared/test_image_archive.py": "image_archive.py",
               "shared/test_registry_split.py": "image_archive.py"}
PACKAGE = "tools.steamwoven_ui"
FILES = sorted(UI.rglob("*.py"))
MODULES = [path for path in FILES if not path.name.startswith("test_") and path.name != "__init__.py"]


def name_of(path: Path) -> str:
    return path.relative_to(UI).as_posix()


def dotted(path: Path) -> str:
    return ".".join(path.relative_to(ROOT).with_suffix("").parts)


def wrong_imports(source: str, inside: bool = True) -> list[str]:
    """The imports and mock.patch targets of a file that name a tool of the folder in any other way than by its full, existing name."""
    names, wrong = {path.stem for path in FILES} - {"__init__"}, []
    for node in ast.walk(ast.parse(source)):
        if isinstance(node, ast.Import):
            wrong += [alias.name for alias in node.names if alias.name in names or alias.name.startswith(PACKAGE + ".") and not (ROOT / (alias.name.replace(".", "/") + ".py")).is_file()]
        elif isinstance(node, ast.ImportFrom):
            module = node.module or ""
            if node.level and inside or not node.level and module in names:
                wrong.append("." * node.level + module)
            elif module == PACKAGE or module.startswith(PACKAGE + "."):
                place = ROOT / module.replace(".", "/")
                if not place.with_suffix(".py").is_file():
                    wrong += [f"{module}.{alias.name}" for alias in node.names if not (place / f"{alias.name}.py").is_file()]
        elif isinstance(node, ast.Call) and ast.unparse(node.func).endswith("patch") and node.args and isinstance(node.args[0], ast.Constant):
            wrong += [target for target in [str(node.args[0].value)] if target.split(".")[0] in names]
    return wrong


class UiToolFolderTests(unittest.TestCase):
    def test_only_the_named_files_lie_flat(self) -> None:
        self.assertEqual(FLAT, {path.name for path in UI.glob("*.py")}, f"a tool lies in a topic folder: {PAGE.relative_to(ROOT)}")

    def test_the_folders_are_those_of_the_page(self) -> None:
        table = PAGE.read_text(encoding="utf-8").split("## The folders")[1].split("\n## ")[0]
        rows = re.findall(r"^\| `(\w+)` \|", table, re.MULTILINE)
        counts = Counter(name_of(path).rpartition("/")[0] for path in MODULES)
        del counts[""]
        self.assertEqual(sorted(rows), sorted(counts))
        self.assertEqual({}, {folder: count for folder, count in counts.items() if count < 3}, "a folder needs three modules")

    def test_each_module_is_in_one_folder_and_its_test_beside_it(self) -> None:
        self.assertEqual([], [name for name, count in Counter(path.name for path in FILES).items() if count > 1])
        here = {name_of(path) for path in FILES}
        tests = [name for name in sorted(here) if name.rpartition("/")[2].startswith("test_")]
        self.assertEqual([], [name for name in tests if OTHER_TESTS.get(name, name.replace("/test_", "/")) not in here])

    def test_every_import_names_a_tool_by_its_full_name(self) -> None:
        sample = f"import pngio\nfrom .shared import pngio\nfrom {PACKAGE} import pngio, image_archive\nmock.patch('pngio.read')\n"
        self.assertEqual({"pngio", ".shared", f"{PACKAGE}.pngio", "pngio.read"}, set(wrong_imports(sample)))
        found = {}
        for path in sorted((ROOT / "tools").rglob("*.py")):
            source = path.read_text(encoding="utf-8")
            if (UI in path.parents or "steamwoven_ui" in source) and (wrong := wrong_imports(source, UI in path.parents)):
                found[path.relative_to(ROOT).as_posix()] = wrong
        self.assertEqual({}, found)

    def test_a_script_finds_the_repository_before_it_imports_a_tool(self) -> None:
        late = []
        for path in MODULES:
            source = path.read_text(encoding="utf-8")
            imported = [node.lineno for node in ast.walk(ast.parse(source)) if isinstance(node, ast.ImportFrom) and (node.module or "").startswith(PACKAGE)]
            if '__name__ == "__main__"' in source and imported and "sys.path.insert(0, str(" not in "\n".join(source.splitlines()[:min(imported)]):
                late.append(name_of(path))
        self.assertEqual([], late)

    def test_every_module_loads(self) -> None:
        load = ("import importlib, sys\nsys.path.insert(0, sys.argv[1])\nfor name in sys.argv[2:]:\n    try:\n        importlib.import_module(name)\n"
                "    except Exception as error:\n        print(f'{name}: {type(error).__name__}: {error}')")
        with tempfile.TemporaryDirectory() as folder:
            run = subprocess.run([sys.executable, "-B", "-c", load, str(ROOT), *map(dotted, MODULES)], cwd=folder, capture_output=True, text=True, timeout=2 * HANG_GUARD_SECONDS)
        self.assertEqual("", run.stdout, "\n" + run.stdout)
        self.assertEqual(0, run.returncode, run.stderr[-300:])


if __name__ == "__main__":
    unittest.main()
