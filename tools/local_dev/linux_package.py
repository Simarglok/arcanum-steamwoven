"""ARC-DEV-7039: the Linux part of package.py: the checks of the export by its files, its README and the .tar.gz.

The folder is made on the Mac as on GitHub's Linux, so nothing here starts a program of it; linux_start.py does that on GitHub.
Docs: docs/workflow/packaging.md#the-linux-package-arc-dev-7039.
"""
from __future__ import annotations

import gzip
from pathlib import Path
import shutil
import tarfile

try:
    from . import elf_file, mac_image
except ImportError:
    import elf_file  # type: ignore[no-redef]
    import mac_image  # type: ignore[no-redef]

NAME = "Arcanum Steamwoven"
EXECUTABLE, PACK = f"{NAME}.x86_64", f"{NAME}.pck"
DATA_SYSTEM = "linuxbsd_x86_64"  # Godot's name of the system in data_*_<system>
ASSEMBLIES = ("Arcanum.TerrainViewer.dll", "GodotSharp.dll", "libcoreclr.so", "libhostfxr.so")
INSTALLER, ICON = "install.sh", "icon.png"
INSTALLER_SOURCE, ICON_SOURCE = Path("tools/local_dev/linux_install.sh"), Path("icon.png")  # in the packaged commit
README_START, README_END = "<!-- linux-readme:start -->", "<!-- linux-readme:end -->"
# .NET's bridge to the LTTng tracer: loaded only when LTTng tracing is switched on, and .NET goes on without it.
OPTIONAL = {"libcoreclrtraceptprovider.so": frozenset(("liblttng-ust.so.0", "liblttng-ust.so.1"))}


class LinuxError(Exception):
    pass


def readme(instruction: str) -> str:
    return mac_image.marked_text(instruction, README_START, README_END, "Linux archive", "Arcanum Steamwoven for SteamOS and Linux: how to start it")


def add_installer(source: Path, product: Path) -> None:
    """ARC-DEV-7041: install.sh and the icon of its menu entry, from the packaged commit."""
    for origin, name in ((INSTALLER_SOURCE, INSTALLER), (ICON_SOURCE, ICON)):
        if not (source / origin).is_file():
            raise LinuxError(f"the commit has no {origin}")
        shutil.copyfile(source / origin, product / name)


def check_installer(product: Path) -> None:
    """install.sh moves and deletes only the entries of its own list, so the list and the top of the finished folder must be the same."""
    text = (product / INSTALLER).read_text(encoding="utf-8")
    listed = set(text.partition("<<'LIST'\n")[2].partition("\nLIST\n")[0].splitlines())
    held = {path.name for path in product.iterdir()}
    if listed != held:
        raise LinuxError(f"the list in {INSTALLER_SOURCE} is not what the package holds: {', '.join(sorted(listed ^ held))}")


def native_files(product: Path) -> dict[str, elf_file.Elf]:
    """Every Linux program and library of the folder by its path in it."""
    found = {}
    for path in sorted(product.rglob("*")):
        if not path.is_file():
            continue
        with path.open("rb") as stream:
            if not elf_file.is_elf(stream.read(4)):
                continue
        name = path.relative_to(product).as_posix()
        try:
            found[name] = elf_file.read(path.read_bytes())
        except elf_file.ElfError as error:
            raise LinuxError(f"{name}: {error}") from error
    return found


def check_export(product: Path, feature: bytes) -> None:
    """What Godot wrote: the x86-64 program, the pack of the package feature beside it and the .NET folder with the game's assemblies."""
    program = native_files(product).get(EXECUTABLE)
    if program is None or not program.program or program.machine != elf_file.X86_64:
        raise LinuxError(f"the export has no x86-64 Linux program {EXECUTABLE}")
    pack = (product / PACK).read_bytes() if (product / PACK).is_file() else b""
    if pack[:4] != b"GDPC" or feature not in pack:
        raise LinuxError(f"{PACK} is no Godot pack exported with the feature {feature.decode()}")
    data = [path for path in product.glob(f"data_*_{DATA_SYSTEM}") if path.is_dir()]
    if len(data) != 1:
        raise LinuxError(f"the export has {len(data)} .NET data folders, not one data_*_{DATA_SYSTEM}")
    missing = [name for name in ASSEMBLIES if not (data[0] / name).is_file()]
    if missing:
        raise LinuxError(f"{data[0].name} lacks {', '.join(missing)}")


def check_native(product: Path) -> str:
    """Every native file runs with the C library of the Steam Runtime and needs only libraries of every system or of its own folder; the line for BUILD.txt."""
    files, found = native_files(product), []
    for name, elf in files.items():
        beside = {path.name for path in (product / name).parent.iterdir()}
        allowed = elf_file.SYSTEM | beside | OPTIONAL.get(Path(name).name, frozenset())
        found += [f"{name} {fault}" for fault in elf_file.faults(elf, frozenset(allowed))]
    if found:
        raise LinuxError("native files that do not run on SteamOS and in the Steam Runtime: " + "; ".join(found))
    newest = max((version for elf in files.values() if (version := elf.newest("GLIBC"))), default=(0,))
    return (f"native files {len(files)}, x86-64, C library {'.'.join(map(str, newest))} or later "
            f"(Steam Runtime 3 has {'.'.join(map(str, elf_file.NEWEST['GLIBC']))})")


def write_archive(folder: Path, archive: Path, seconds: int) -> None:
    """The folder as one .tar.gz, its name the top folder. Programs get the executable bit whatever the building disk kept; no user of the building
    computer and no time but the commit's is in it, so the same files give the same archive."""
    programs = {name for name, elf in native_files(folder).items() if elf.program} | {INSTALLER}

    def entry(path: Path) -> tarfile.TarInfo:
        relative = path.relative_to(folder)
        item = tarfile.TarInfo((Path(folder.name) / relative).as_posix())
        item.mtime = seconds
        if path.is_symlink() or not (path.is_file() or path.is_dir()):
            raise LinuxError(f"{relative}: a link or special file")
        if path.is_dir():
            item.type, item.mode = tarfile.DIRTYPE, 0o755
        else:
            item.size, item.mode = path.stat().st_size, 0o755 if relative.as_posix() in programs else 0o644
        return item
    with archive.open("wb") as raw, gzip.GzipFile(filename="", fileobj=raw, mode="wb", mtime=seconds) as packed, tarfile.open(fileobj=packed, mode="w", format=tarfile.PAX_FORMAT) as tar:
        for path in [folder, *sorted(folder.rglob("*"))]:
            item = entry(path)
            if item.isdir():
                tar.addfile(item)
            else:
                with path.open("rb") as stream:
                    tar.addfile(item, stream)
