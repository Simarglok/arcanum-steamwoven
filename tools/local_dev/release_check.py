"""ARC-DEV-6398: what is inside a package before it is published (used by release.py): only the known files, no path or address of a person,
the licence texts, FFmpeg as pinned, and the commit its BUILD.txt names. Every finding stops the publication.

- `read_product`: the package opened the way a player gets it: the disk image mounted read-only, the zip or the .tar.gz unpacked into a new folder.
- `check_product`: its findings, each one line without the found text itself (a finding is written to a log).
The list of files is a list of what may be there, so a file of the original game, an HD pack, a save or a report is a finding wherever it lies.
Docs: docs/workflow/packaging.md#publishing-on-github-arc-dev-6398.
"""
from __future__ import annotations

from contextlib import contextmanager
from dataclasses import dataclass
import os
from pathlib import Path, PurePosixPath
import pwd
import re
import shutil
import stat
import struct
import subprocess
import tarfile
from typing import Iterator, Mapping
import zipfile
import zlib

from . import ffmpeg_build, licences, linux_package, mac_image, package

APP = f"{package.PLAYER_NAME}.app"
HDIUTIL_SECONDS = 600
UNPACKED_LIMIT = 2 << 30  # bytes of an unpacked zip
# The files of the .NET data folder: the project's own, the libraries, the runtime.
OWN_ASSEMBLY = r"Arcanum\.[A-Za-z.]+\.(?:dll|pdb)|Arcanum\.TerrainViewer\.(?:deps|runtimeconfig)\.json"
RUNTIME = (r"(?:System|Microsoft)(?:\.[A-Za-z0-9]+)*\.dll|GodotSharp\.dll|ICSharpCode\.SharpZipLib\.dll|WindowsBase\.dll|mscorlib\.dll|netstandard\.dll|"
           r"createdump(?:\.exe)?|lib[A-Za-z.]+\.dylib|"
           r"(?:clretwrc|clrgc|clrgcexp|clrjit|coreclr|hostfxr|hostpolicy|mscordaccore|mscordaccore_amd64_amd64_[0-9.]+|mscordbi|mscorrc|msquic)\.dll")
FFMPEG = r"ffmpeg(?:\.exe)?|ffprobe(?:\.exe)?|ffmpeg-[0-9.]+\.tar\.xz|COPYING\.[A-Za-z0-9.-]+|COPYRIGHT\.musl\.txt|LICENSE\.(?:llvm\.txt|zig\.txt|md)|SOURCE\.txt|build\.json"
FONT_LICENCES = tuple(name for _, name in package.text_font_files() if name.endswith("-OFL.txt"))
NAME = re.escape(package.PLAYER_NAME)


def _files(key: str, own: str, engine: str, resources: str) -> tuple[re.Pattern[str], re.Pattern[str]]:
    """The product's own files and those of others, as two patterns over a path inside it."""
    data = resources + r"data_Arcanum\.TerrainViewer_" + package.DATA_FOLDERS[key][0] + "/"
    licence = "|".join(re.escape(name) for name in (*licences.needed(key), *FONT_LICENCES))
    runtime = RUNTIME + (r"|lib[A-Za-z.]+\.so" if key == "linux" else "")
    return (re.compile(rf"{own}|{data}(?:{OWN_ASSEMBLY})"),
            re.compile(rf"{engine}|{data}(?:{runtime})|{resources}ffmpeg/(?:{FFMPEG})|{resources}licences/(?:{licence})"))


FILES = {
    "mac": _files("mac", rf"Contents/Info\.plist|Contents/PkgInfo|Contents/_CodeSignature/CodeResources|Contents/Resources/{NAME}\.pck",
                  rf"Contents/MacOS/{NAME}|Contents/Resources/(?:icon\.icns|Assets\.car|PrivacyInfo\.xcprivacy)", "Contents/Resources/"),
    "win": _files("win", rf"{NAME}\.pck", rf"{NAME}\.exe", ""),
    # ARC-DEV-7039: package.py and linux_start.py run the check too.
    "linux": _files("linux", rf"{NAME}\.pck|BUILD\.txt|README\.txt|install\.sh|icon\.png", rf"{NAME}\.x86_64", ""),
}
FONTS = {f"{package.TEXT_FONT_TARGET}/{name}" for _, name in package.text_font_files()}
# What Godot packs of the game project: the scene, the scripts' names, the icon, the splash, the fonts, the kit of the gamepad. No other picture is part of it.
PACKED = re.compile(r"\.godot/exported/[0-9]+/export-[0-9a-f]{32}-[A-Za-z0-9_]+\.scn|\.godot/(?:global_script_class_cache\.cfg|uid_cache\.bin)|"
                    r"\.godot/imported/app-icon\.png-[0-9a-f]{32}\.ctex|app-icon\.png(?:\.import)?|ProjectArt/splash\.png|packages\.lock\.json|project\.binary|"
                    rf"{package.pad_kit.TARGET}/(?:{package.pad_kit.NAMES.pattern}){re.escape(package.pad_kit.PACKED)}|"
                    r"[A-Za-z0-9_./-]+\.(?:cs|cs\.uid|tscn\.remap|gdshader|gdshader\.uid)")
FONT_MAGIC = (b"\0\1\0\0", b"OTTO", b"true")
ORIGINAL = {".dat", ".art", ".sec", ".mob", ".scr", ".dlg", ".mes", ".pro", ".prp", ".ter", ".tdf", ".fac", ".bik", ".gsi", ".tfa", ".tfai", ".tfaf", ".jmp", ".hdr", ".wav", ".mp3"}

# In any file: a home folder that is not of GitHub's build machine (Godot and .NET are built there). In the project's own: any home folder.
FOREIGN_HOME = r"/Users/(?!runner\b)[A-Za-z0-9_.-]+"
ANY_HOME = r"/(?:Users|home)/[A-Za-z0-9_.-]+|[A-Za-z]:[\\/]{1,2}Users[\\/]{1,2}[A-Za-z0-9_.-]+"
# A made-up address in machine code has no real top domain, so only the common ones count.
# The search starts at the @, so it is quick over machine code; one letter before it is enough.
MAIL = re.compile(rb"@(?<=[A-Za-z0-9._%+-]@)(?:[A-Za-z0-9-]{1,63}\.){1,6}"
                  rb"(?:com|org|net|io|dev|me|ru|de|uk|fr|eu|us|edu|gov|info|app|gg|co|su|by|ua|kz)(?![A-Za-z0-9-])", re.IGNORECASE)


# ARC-DEV-7039: the home folder of GitHub's Linux machine, where linux_export.py runs the check, and where Godot was built: it names no person.
BUILD_MACHINE = "/home/runner"


@dataclass(frozen=True)
class Identity:
    """What names the person of this Mac; read when needed, never written."""
    secrets: tuple[str, ...]

    @classmethod
    def of_this_machine(cls, root: Path) -> Identity:
        done = subprocess.run(["git", "-C", str(root), "config", "user.email"], capture_output=True, text=True, check=False)
        person = pwd.getpwuid(os.getuid())
        name = person.pw_gecos.split(",")[0].strip()
        found = [str(Path.home()), person.pw_dir, done.stdout.strip(), name if " " in name else ""]
        return cls(tuple(sorted({text for text in found if len(text) > 4 and text != BUILD_MACHINE})))


FOREIGN_HOME_BYTES, ANY_HOME_BYTES = re.compile(FOREIGN_HOME.encode()), re.compile(ANY_HOME.encode())


def personal(data: bytes, own: bool, identity: Identity) -> list[str]:
    """The kinds of personal text in the bytes, as one-byte text or UTF-16; never the text itself."""
    kinds = set()
    for view in (data, data.replace(b"\0", b"")):
        lowered = view.lower()
        if any(secret.lower().encode() in lowered for secret in identity.secrets):
            kinds.add("the home folder, name or address of this Mac's user")
        if (ANY_HOME_BYTES if own else FOREIGN_HOME_BYTES).search(view):
            kinds.add("a home path")
        if own and MAIL.search(view):
            kinds.add("an e-mail address")
    return sorted(kinds)


def unknown(path: str) -> str:
    suffix = PurePosixPath(path).suffix.lower()
    return f"{path}: " + ("a file of the original game's kind" if suffix in ORIGINAL else "no known file of a package")


def packed_files(pack: bytes) -> dict[str, bytes]:
    """The files of a Godot 4 pack (format 3, unencrypted): path -> content. ValueError: not such a pack."""
    try:
        magic, version, _, _, _, flags = struct.unpack_from("<4s5I", pack)
        if magic != b"GDPC" or version not in (3, 4) or flags & 1:
            raise ValueError("not a readable Godot pack")
        base, at = struct.unpack_from("<QQ", pack, 24)
        count, at = struct.unpack_from("<I", pack, at)[0], at + 4
        found = {}
        for _ in range(count):
            length = struct.unpack_from("<I", pack, at)[0]
            name = pack[at + 4:at + 4 + length].rstrip(b"\0").decode("utf-8")
            at += 4 + length
            offset, size = struct.unpack_from("<QQ", pack, at)
            at += 36  # both numbers, the MD5 and the flags
            if name in found or at > len(pack) or base + offset + size > len(pack):
                raise ValueError(f"a bad entry {name!r}")
            found[name] = pack[base + offset:base + offset + size]
        return found
    except struct.error as error:
        raise ValueError(f"a cut-off Godot pack: {error}") from error


def check_pack(path: str, pack: bytes, identity: Identity) -> list[str]:
    try:
        files = packed_files(pack)
    except ValueError as error:
        return [f"{path}: {error}"]
    found = []
    for name, content in files.items():
        name = name.removeprefix("res://")
        if name in FONTS:
            if name.endswith(".bin") and not content.startswith(FONT_MAGIC):
                found.append(f"{path} > {name}: no font")
        elif not PACKED.fullmatch(name):
            found.append(f"{path} > {unknown(name)}")
        elif name.endswith(f".png{package.pad_kit.PACKED}") and not content.startswith(b"\x89PNG"):
            found.append(f"{path} > {name}: no picture")
        found += [f"{path} > {name}: {kind}" for kind in personal(content, name not in FONTS, identity)]
    return found


def check_product(product: Path, key: str, commit: str, identity: Identity) -> list[str]:
    """Every reason not to publish the product (the .app, or the unpacked folder of the .exe) of `commit`."""
    own, others = FILES[key]
    found: list[str] = []
    for folder, folders, names in os.walk(product):
        for name in sorted((*folders, *names)):
            path = Path(folder) / name
            relative = path.relative_to(product).as_posix()
            mode = path.lstat().st_mode
            if stat.S_ISDIR(mode):
                continue
            if not stat.S_ISREG(mode):
                found.append(f"{relative}: a link or special file")
                continue
            is_own = own.fullmatch(relative) is not None
            if not is_own and others.fullmatch(relative) is None:
                found.append(unknown(relative))
            data = path.read_bytes()
            if relative.endswith(f"{package.PLAYER_NAME}.pck"):
                found += check_pack(relative, data, identity)
            elif not relative.endswith(".tar.xz"):  # compressed; verify_output compares it with its pinned SHA-256
                found += [f"{relative}: {kind}" for kind in personal(data, is_own, identity)]
    found += [f"licence text {name} is missing" for name in licences.absent(product / licences.FOLDERS[key], key)]
    try:
        ffmpeg_build.verify_output(product / package.MOVIE_FOLDERS[key], key)
    except (ffmpeg_build.BuildError, OSError) as error:
        found.append(f"FFmpeg: {error}")
    assemblies = [path for path in product.rglob("Arcanum.TerrainViewer.dll") if path.is_file()]
    if len(assemblies) != 1 or commit.encode() not in assemblies[0].read_bytes():
        found.append(f"the game inside is not the build of {commit[:10]} that BUILD.txt names")
    return found


def _hdiutil(name: str, command: list[str]) -> str:
    done = subprocess.run(command, capture_output=True, text=True, errors="replace", check=False, timeout=HDIUTIL_SECONDS)
    if done.returncode != 0:
        raise mac_image.ImageError(f"{name}: {done.stderr.strip()[-300:]}")
    return done.stdout


def unpack(archive: Path, folder: Path) -> list[str]:
    """Unpacks the zip into the new folder; the findings (and nothing unpacked) when a name leads out of its top folder."""
    with zipfile.ZipFile(archive) as handle:
        rows = handle.infolist()
        top = package.PLAYER_NAME
        bad = [row.filename for row in rows if PurePosixPath(row.filename).parts[:1] != (top,) or ".." in PurePosixPath(row.filename).parts
               or "\\" in row.orig_filename or stat.S_ISLNK(row.external_attr >> 16)]
        if bad or len({row.filename for row in rows}) != len(rows):
            return [f"{name}: outside the folder {top}, or a link" for name in bad] or ["the zip holds a name twice"]
        if sum(row.file_size for row in rows) > UNPACKED_LIMIT:
            return ["the zip unpacks to more than 2 GB"]
        handle.extractall(folder)
    return []


def untar(archive: Path, folder: Path) -> list[str]:
    """The same for the .tar.gz; a link or special file is a finding too, as is a program that could not be started. Nothing is unpacked before all names were read."""
    top = package.PLAYER_NAME
    with tarfile.open(archive, "r:gz") as handle:
        rows, size = [], 0
        for row in handle:
            rows.append(row)
            size += row.size
            if size > UNPACKED_LIMIT:
                return ["the archive unpacks to more than 2 GB"]
        names = [PurePosixPath(row.name) for row in rows]
        bad = [row.name for row, name in zip(rows, names) if name.parts[:1] != (top,) or ".." in name.parts or "\\" in row.name or not (row.isreg() or row.isdir())]
        if bad or len(set(names)) != len(rows):
            return [f"{name}: outside the folder {top}, or a link" for name in bad] or ["the archive holds a name twice"]
        closed = [f"{name}: no program that starts after unpacking" for name in (linux_package.EXECUTABLE, linux_package.INSTALLER)
                  if not any(row.name == f"{top}/{name}" and row.mode & 0o100 for row in rows)]
        folder.mkdir()
        handle.extractall(folder, filter="data")
    return closed


@contextmanager
def read_product(archive: Path, key: str, work: Path) -> Iterator[tuple[Path, list[str]]]:
    """The product inside the published file, and what is wrong around it; `work` is a folder of the caller."""
    if key != "mac":
        folder = work / "unpacked"
        found = (unpack if key == "win" else untar)(archive, folder)
        yield folder / package.PLAYER_NAME, found
        return
    mount = work / "mount"
    with mac_image.mounted(archive, mount, "mount", _hdiutil, "-readonly"):
        names = {path.name for path in mount.iterdir()}
        folder = work / "copied"  # read once in order: small reads from the compressed image are slow
        folder.mkdir()
        for name in (APP, mac_image.README):
            if (mount / name).is_dir():
                shutil.copytree(mount / name, folder / name, symlinks=True)
            elif (mount / name).is_file():
                shutil.copyfile(mount / name, folder / name)
        yield folder / APP, [unknown(name) for name in sorted(names - {APP, mac_image.LINK, mac_image.README})]


def check_file(archive: Path, key: str, commit: str, work: Path, identity: Identity) -> list[str]:
    """The findings of one package file as a player downloads it."""
    try:
        with read_product(archive, key, work) as (product, found):
            if not product.is_dir():
                return [*found, f"no {product.name} inside"]
            readme = product.parent / mac_image.README
            if key == "mac" and readme.is_file():
                found = found + [f"{mac_image.README}: {kind}" for kind in personal(readme.read_bytes(), True, identity)]
            return found + check_product(product, key, commit, identity)
    except (mac_image.ImageError, OSError, zipfile.BadZipFile, tarfile.TarError, EOFError, zlib.error, RuntimeError, subprocess.SubprocessError) as error:
        return [f"cannot be read: {error}"]


def check_text(texts: Mapping[str, str], identity: Identity) -> list[str]:
    """The findings of the release's own texts."""
    return [f"{name}: {kind}" for name, text in texts.items() for kind in personal(text.encode(), True, identity)]
