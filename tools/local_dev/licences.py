"""ARC-DEV-6398: the licence texts inside every package (used by package.py): the project's own, Godot's with its third-party notices,
.NET's (on Windows also Microsoft's .NET Library License, ARC-DEV-6529), those of the NuGet libraries the package ships and those of the HD text fonts. FFmpeg's lie beside its programs (ARC-DEV-5788).

Each text comes from what is really shipped: Godot's from the engine that exports, .NET's from the runtime pack whose version the export's
deps.json names. A NuGet library without a known text fails the package, so a new dependency cannot ship without its licence.
Docs: docs/workflow/packaging.md#licence-texts-arc-dev-6398.
"""
from __future__ import annotations

import json
import os
from pathlib import Path
import shutil
from typing import Callable

ROOT = Path(__file__).resolve().parents[2]
FOLDERS = {"mac": Path("Contents/Resources/licences"), "win": Path("licences"), "linux": Path("licences")}
OWN, NOTICES = "Arcanum-Steamwoven-LICENSE.txt", "THIRD-PARTY-NOTICES.md"
GODOT, GODOT_NOTICES = "Godot-LICENSE.txt", "Godot-THIRD-PARTY-NOTICES.txt"
DOTNET, DOTNET_NOTICES = "dotnet-LICENSE.txt", "dotnet-THIRD-PARTY-NOTICES.txt"
LIBRARIES_FOLDER = Path("assets/licences")
# The NuGet libraries a package may ship: library -> its text in LIBRARIES_FOLDER (None: Godot's own licence covers it).
LIBRARIES: dict[str, str | None] = {"GodotSharp": None, "SharpZipLib": "SharpZipLib-LICENSE.txt"}
# ARC-DEV-6529: Microsoft puts these runtime files of the Windows package under its .NET Library License, not MIT.
DOTNET_LIBRARY, DOTNET_LIBRARY_PAGE = "dotnet-library-LICENSE.txt", "https://dotnet.microsoft.com/dotnet_library_license.htm"
DOTNET_LIBRARY_FILES = ("coreclr.dll", "Microsoft.DiaSymReader.Native.amd64.dll")
NEEDED = (OWN, NOTICES, GODOT, GODOT_NOTICES, DOTNET, DOTNET_NOTICES, *(text for text in LIBRARIES.values() if text))
ONLY = {"mac": (), "win": (DOTNET_LIBRARY,), "linux": ()}  # the texts of one system's package
SCRIPT = Path(__file__).with_name("licences.gd")
RUNTIME_PACK = "runtimepack."

Step = Callable[[str, list[str]], str]  # (log name, command) -> its output; raises on a failure


class LicenceError(Exception):
    pass


def shipped(data: Path) -> tuple[str, str, list[str]]:
    """What the export's own deps.json says it holds: the .NET runtime pack, its version and the NuGet libraries."""
    try:
        names = json.loads((data / "Arcanum.TerrainViewer.deps.json").read_text(encoding="utf-8"))["libraries"]
        pairs = [(*name.split("/", 1), row["type"]) for name, row in names.items()]
        packs = [(name[len(RUNTIME_PACK):], version) for name, version, kind in pairs if kind == "runtimepack"]
        libraries = sorted(name for name, _, kind in pairs if kind == "package")
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
        raise LicenceError(f"{data.name} does not say which libraries it holds: {error!r}") from error
    if len(packs) != 1:
        raise LicenceError(f"{data.name} names {len(packs)} .NET runtime packs, not one")
    return (*packs[0], libraries)


def write(product: Path, key: str, data: Path, source: Path, godot: Path, work: Path, environment: dict[str, str],
          fonts: tuple[tuple[Path, str], ...], step: Step) -> Path:
    """Fills the product's licence folder; `source` is the packaged commit's tree, `fonts` its (font licence, name) pairs."""
    pack, version, libraries = shipped(data)
    unknown = [name for name in libraries if name not in LIBRARIES]
    if unknown:
        raise LicenceError(f"no licence text for the NuGet libraries {', '.join(unknown)}: add each to {LIBRARIES_FOLDER} and licences.LIBRARIES")
    packages = Path(environment.get("NUGET_PACKAGES") or Path(environment.get("HOME") or Path.home()) / ".nuget/packages")
    runtime = packages / pack.lower() / version
    target = product / FOLDERS[key]
    target.mkdir(parents=True)
    empty = work / "licences-project"
    empty.mkdir(parents=True)
    (empty / "project.godot").write_text("config_version=5\n", encoding="utf-8")
    shutil.copyfile(SCRIPT, empty / SCRIPT.name)
    copies = [(source / "LICENSE", OWN), (source / "THIRD-PARTY-NOTICES.md", NOTICES), (runtime / "LICENSE.TXT", DOTNET),
              (runtime / "THIRD-PARTY-NOTICES.TXT", DOTNET_NOTICES),
              *((ROOT / LIBRARIES_FOLDER / text, text) for text in (*LIBRARIES.values(), *ONLY[key]) if text),
              *((source / path, name) for path, name in fonts if (source / path).is_file())]
    try:
        for path, name in copies:
            shutil.copyfile(path, target / name)
    except OSError as error:
        raise LicenceError(f"a licence text is missing: {error}") from error
    step("licences", [str(godot), "--headless", "--path", str(empty), "--script", str(empty / SCRIPT.name), "--",
                      str(target / GODOT), str(target / GODOT_NOTICES)])
    missing = absent(target, key)
    if missing:
        raise LicenceError(f"the package lacks the licence texts {', '.join(missing)}")
    for path in target.iterdir():
        os.chmod(path, 0o644)
    return target


def needed(key: str) -> tuple[str, ...]:
    return (*NEEDED, *ONLY[key])


def absent(folder: Path, key: str) -> list[str]:
    """The needed texts a package's licence folder lacks (or holds empty)."""
    return [name for name in needed(key) if not (folder / name).is_file() or not (folder / name).read_text(encoding="utf-8", errors="replace").strip()]
