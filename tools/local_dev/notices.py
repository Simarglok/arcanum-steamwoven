"""ARC-DEV-6525: every product of others that the repository pins has its row in THIRD-PARTY-NOTICES.md; `tools/docs_check.py` reports what is missing.

Read without the network: the font folders of `assets/fonts/`, the NuGet packages and SDKs of the projects, `global.json`, the locked Python packages, the two
downloads of the FFmpeg build, the fonts `item_lettering.py` fetches and the actions of the GitHub workflows. A row is `| **Name version** ... |` with seven
filled cells. A program that is only installed on a machine has no pin, so its row is kept by hand.
"""
from __future__ import annotations

from pathlib import Path
import re
from typing import Iterable

PAGE = "THIRD-PARTY-NOTICES.md"
FONTS = "assets/fonts/"
FFMPEG, ITEM_FONTS = "tools/local_dev/ffmpeg_build.py", "tools/steamwoven_ui/items/item_lettering.py"
CELLS = 7  # product, author, source, licence, used for, where it lies, limits
RESTRICTED, FALLBACK = "NON-COMMERCIAL ONLY", "Fallback:"
COMMENT = re.compile(r"(?s)<!--.*?-->")
PACKAGE = re.compile(r"<(?:PackageReference|PackageVersion|PackageDownload|GlobalPackageReference)\b[^>]*>")
SDK = re.compile(r"""\bSdk\s*=\s*["']([\w.]+)/([\w.-]+)["']""")
LOCKED = re.compile(r"(?m)^([A-Za-z0-9][\w.-]*)==([\w.!+-]+)")
ACTION = re.compile(r"(?m)^\s*(?:-\s*)?uses:\s*([\w.-]+/[\w./-]+)@(\S+)(?:\s*#\s*v?(\S+))?")


def attribute(tag: str, name: str) -> str | None:
    found = re.search(rf"""\b{name}\s*=\s*["']([^"']*)["']""", tag)
    return found[1] if found else None


def pinned(files: Iterable[str], root: Path) -> set[tuple[str, str, str]]:
    """(name, version or "", the file that names it) of every product the check knows how to find."""
    found: set[tuple[str, str, str]] = set()
    for file in files:
        name = file.rsplit("/", 1)[-1]
        projects = file.endswith((".csproj", ".props", ".targets"))
        workflow = file.startswith(".github/") and file.endswith((".yml", ".yaml"))
        if not (projects or workflow or file in ("global.json", FFMPEG, ITEM_FONTS) or name.endswith("requirements.lock")):
            continue
        try:
            text = (root / file).read_text(encoding="utf-8")
        except FileNotFoundError:  # deleted in the working tree, still in the index
            continue
        rows: list[tuple[str, str]] = []
        if projects:
            text = COMMENT.sub("", text)
            for tag in PACKAGE.findall(text):
                package = attribute(tag, "Include") or attribute(tag, "Update")
                if package:
                    rows.append((package, attribute(tag, "Version") or attribute(tag, "VersionOverride") or ""))
            rows += SDK.findall(text)
        elif workflow:
            rows += [(action, version or pin) for action, pin, version in ACTION.findall(text)]
        elif file == "global.json":
            rows += [(".NET SDK", version) for version in re.findall(r'"version"\s*:\s*"([^"]+)"', text)]
        elif file == FFMPEG:
            rows += [("FFmpeg", version) for version in re.findall(r'(?m)^VERSION = "([^"]+)"', text)]
            rows += [("llvm-mingw", version) for version in re.findall(r'(?m)^COMPILER_VERSION = "([^"]+)"', text)]
            rows += [("Zig", version) for version in re.findall(r'(?m)^ZIG_VERSION = "([^"]+)"', text)]
        elif file == ITEM_FONTS:
            rows += [(place, "") for place in re.findall(r'"((?:ofl|apache|cc0|ufl)/[\w-]+/)"', text)]
        else:
            rows += LOCKED.findall(text)
        found |= {(package, version, file) for package, version in rows}
    return found


def problems_of(present: Iterable[str], root: Path) -> list[str]:
    files = sorted(present)
    page = root / PAGE
    if not page.is_file():
        return [f"{PAGE}: notice: the page is missing"]
    problems: list[str] = []
    rows: list[str] = []
    products: set[str] = set()
    text = re.sub(r"(?ms)^```.*?^```", lambda block: "\n" * block[0].count("\n"), page.read_text(encoding="utf-8"))
    for number, line in enumerate(text.splitlines(), 1):
        if not (start := re.match(r"\| *\*\*(.+?)\*\*", line)):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) != CELLS or not all(cells):
            problems.append(f"{PAGE}:{number}: notice: the row of {start[1]} needs {CELLS} filled cells")
        if RESTRICTED in line and FALLBACK not in line:
            problems.append(f"{PAGE}:{number}: notice: {start[1]} is {RESTRICTED} and names no '{FALLBACK}'")
        rows.append(line)
        products.add(start[1].lower())
    fonts = {re.sub(r"/.*", "/", file[len(FONTS):]) for file in files if file.startswith(FONTS)}  # a folder, or a file that lies in none
    problems += [f"{PAGE}: notice: the font {FONTS}{font} has no row" for font in sorted(fonts) if not any(f"{FONTS}{font}" in row for row in rows)]
    for name, version, file in sorted(pinned(files, root)):
        if name.endswith("/"):  # a font's place at Google Fonts
            known = any(f"`{name}`" in row for row in rows)
        elif version:
            known = f"{name} {version}".lower() in products
        else:
            known = any(product.rpartition(" ")[0] == name.lower() for product in products)
        if not known:
            problems.append(f"{PAGE}: notice: {f'{name} {version}'.strip()} ({file}) has no row")
    return problems
