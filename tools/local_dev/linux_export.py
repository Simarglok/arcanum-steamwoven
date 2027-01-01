"""ARC-DEV-7039: builds the Linux package on GitHub's Linux machine with package.py itself, for linux_start.py.

    python3 -B tools/local_dev/linux_export.py

The step before it (.github/workflows/daily.yml) has fetched Godot and its export templates into RUNNER_TEMP and checked their hashes. The
package is that of the checked-out commit, made as `./arcanum package linux` makes it on the Mac; it goes into artifacts/linux-export.
"""
from __future__ import annotations

import os
from pathlib import Path
import shutil
import sys
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.local_dev import package, sdk  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "artifacts" / "linux-export"
ARCHIVE = OUTPUT / package.LINUX.folder / package.LINUX.installed
REPORT = ROOT / "artifacts" / "linux-start"
GODOT = "Godot_v4.7.2-stable_mono_linux.x86_64"


def templates_wanted(names: list[str]) -> list[str]:
    """The files of the template archive an x86-64 Linux export reads; the archive holds every system's."""
    return [name for name in names if name == "templates/version.txt" or name.startswith("templates/linux_") and name.endswith(".x86_64")]


def unpack(temp: Path, templates: Path) -> Path:
    """Godot and the templates where Godot looks for them; the path of Godot."""
    with zipfile.ZipFile(temp / "godot.zip") as archive:
        archive.extractall(temp / "godot")
    with zipfile.ZipFile(temp / "templates.zip") as archive:
        archive.extractall(temp / "templates", templates_wanted(archive.namelist()))
    source = temp / "templates" / "templates"
    version = (source / "version.txt").read_text(encoding="utf-8").strip()
    shutil.copytree(source, templates / version, dirs_exist_ok=True)
    godot = next((temp / "godot").glob(f"*/{GODOT}"))
    godot.chmod(0o755)
    return godot


def own_sdk(machine: Path, version: str, target: Path) -> Path:
    """The pinned SDK alone, in the folder it has on the Mac. The runner keeps several versions in one folder, of which Godot starts the newest."""
    major = version.split(".")[0]
    wanted = [machine / "sdk" / version, *machine.glob(f"host/fxr/{major}.*"), *machine.glob(f"shared/Microsoft.NETCore.App/{major}.*"), *machine.glob("sdk-manifests")]
    for folder in wanted:
        shutil.copytree(folder, target / folder.relative_to(machine), symlinks=True)
    shutil.copy2(machine / "dotnet", target / "dotnet")
    return target


def main() -> int:
    if sys.platform != "linux" or "RUNNER_TEMP" not in os.environ:
        print("linux_export: FAIL it runs only on GitHub's Linux machine; the Mac builds with ./arcanum package linux", file=sys.stderr)
        return 2
    package.GODOT = unpack(Path(os.environ["RUNNER_TEMP"]), Path.home() / ".local" / "share" / "godot" / "export_templates")
    version = sdk.pinned_version()
    os.environ["DOTNET_ROOT"] = str(own_sdk(Path(os.environ["DOTNET_ROOT"]), version, sdk.standard_folder(version)))
    code = package.main(["linux", "--ref", "HEAD", "--no-fetch", "--output", str(OUTPUT)])
    REPORT.mkdir(parents=True, exist_ok=True)  # kept with the report of linux_start.py, also when the build failed
    for log in (OUTPUT / "logs" / package.LINUX.folder).glob("*.log"):
        shutil.copyfile(log, REPORT / f"build-{log.name}")
    if code == 0 and not ARCHIVE.is_file():
        raise SystemExit("linux_export: FAIL the builder ended without an error and without an archive")
    print(f"linux_export: {'PASS' if code == 0 else 'FAIL'}")
    return code


if __name__ == "__main__":
    raise SystemExit(main())
