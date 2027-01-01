"""ARC-DEV-6656: exports the player's Windows game on GitHub's Windows machine, for windows_window.py.

    python3 -B tools/local_dev/windows_export.py

The step before it (.github/workflows/daily.yml) has fetched Godot and its export templates into RUNNER_TEMP and checked their hashes.
The preset, the icon and the text fonts are the package's. package.py itself cannot run there (it needs macOS), so its names are repeated here
and test_windows_window.py compares them.
"""
from __future__ import annotations

import os
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.local_dev import pad_kit, text_fonts  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
PROJECT, PRESET = Path("src/Arcanum.Godot"), "Windows package"
ICON, PROJECT_ICON = Path("assets/app-icon/steamwoven-icon-1024.png"), "app-icon.png"
GAME = ROOT / "artifacts" / "windows-export" / "Arcanum Steamwoven.exe"
IMPORT_SECONDS, EXPORT_SECONDS = 300, 720
# Without the first two a compiler or build server outlives the export, holds its output open and the step never ends.
QUIET_BUILD = {"UseSharedCompilation": "false", "MSBUILDDISABLENODEREUSE": "1"}


def templates_wanted(names: list[str]) -> list[str]:
    """The files of the template archive an x86_64 Windows export reads; the archive holds every system's."""
    return [name for name in names if name == "templates/version.txt" or name.startswith("templates/windows_") and "_x86_64" in name]


def unpack(temp: Path, templates: Path) -> Path:
    """Godot and the templates where Godot looks for them; the path of the console Godot."""
    with zipfile.ZipFile(temp / "godot.zip") as archive:
        archive.extractall(temp / "godot")
    with zipfile.ZipFile(temp / "templates.zip") as archive:
        archive.extractall(temp / "templates", templates_wanted(archive.namelist()))
    source = temp / "templates" / "templates"
    version = (source / "version.txt").read_text(encoding="utf-8").strip()
    shutil.copytree(source, templates / version, dirs_exist_ok=True)
    return next((temp / "godot").glob("*/*_console.exe"))


def step(name: str, command: list[str], seconds: int, log: Path) -> None:
    """Runs into a file, not a pipe: a process that stays would keep a pipe open."""
    print(f"windows_export: {name}", flush=True)
    with log.open("wb") as output:
        try:
            code: int | str = subprocess.run(command, stdout=output, stderr=subprocess.STDOUT, env={**os.environ, **QUIET_BUILD}, timeout=seconds, check=False).returncode
        except subprocess.TimeoutExpired:
            code = f"none, stopped after {seconds} s"
    if code != 0:
        print("\n".join(log.read_text(encoding="utf-8", errors="replace").splitlines()[-40:]))
        raise SystemExit(f"windows_export: FAIL {name}: exit code {code}")


def main() -> int:
    if sys.platform != "win32" or "RUNNER_TEMP" not in os.environ:
        print("windows_export: FAIL it runs only on GitHub's Windows machine; the Mac builds with ./arcanum package win", file=sys.stderr)
        return 2
    temp = Path(os.environ["RUNNER_TEMP"])
    godot = unpack(temp, Path(os.environ["APPDATA"]) / "Godot" / "export_templates")
    project = ROOT / PROJECT
    shutil.copyfile(ROOT / ICON, project / PROJECT_ICON)
    text_fonts.place(ROOT, project)
    pad_kit.place(ROOT, project)
    GAME.parent.mkdir(parents=True, exist_ok=True)
    step("import", [str(godot), "--headless", "--path", str(project), "--import"], IMPORT_SECONDS, temp / "import.log")
    step("export", [str(godot), "--headless", "--path", str(project), "--export-release", PRESET, str(GAME)], EXPORT_SECONDS, temp / "export.log")
    if not GAME.is_file():
        raise SystemExit("windows_export: FAIL the export ended without an error and without a game")
    print("windows_export: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
