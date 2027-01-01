"""ARC-DEV-5808: what makes the macOS package Apple Silicon only, and its compressed disk image (used by package.py).

- `arm_template`: Godot ships one export template with a universal program and refuses to export one architecture from it, so the
  package's own copy of the template holds the arm64 half only and an Info.plist that names no other processor.
- `check_arm64`: no file of the finished app holds code of another processor (Mach-O files, and .NET assemblies by their PE header).
- `readme`: the README of the image, taken from the marked part of the player instruction, so the text has one source.
- `make` and `check`: the image with the app, a link to Applications and the README. It is mounted
  only at folders of the caller, without a Finder window; after it is made it is verified, mounted read-only, compared file by file with the app and unmounted, also after a failure.
Docs: docs/workflow/packaging.md#the-macos-disk-image-arc-dev-5808.
"""
from __future__ import annotations

from contextlib import contextmanager
import hashlib
import os
from pathlib import Path
import re
import signal
import stat
import struct
import subprocess
import threading
import time
from typing import Callable, Iterator
import zipfile

LINK, LINK_TARGET = "Applications", "/Applications"
README = "README.txt"
README_START, README_END = "<!-- disk-image-readme:start -->", "<!-- disk-image-readme:end -->"
# Chosen by measurement (packaging.md): LZMA, which macOS opens since 10.15; the app itself asks for 13.
FORMAT = "ULMO"
HDIUTIL = "/usr/bin/hdiutil"
DETACH_TRIES = 10
DETACH_SECONDS = 30

TEMPLATE_APP = "macos_template.app"
# What the template's Info.plist says of Intel: exactly these lines go.
PLIST_INTEL = (re.compile(rb"[ \t]*<string>x86_64</string>\r?\n"),
               re.compile(rb"[ \t]*<key>x86_64</key>\r?\n[ \t]*<string>\$min_version_x86_64</string>\r?\n"))

CPU_ARM64 = 0x0100000C
MACHO_THIN = {b"\xcf\xfa\xed\xfe": "<", b"\xfe\xed\xfa\xcf": ">", b"\xce\xfa\xed\xfe": "<", b"\xfe\xed\xfa\xce": ">"}
MACHO_FAT = {b"\xca\xfe\xba\xbe", b"\xbe\xba\xfe\xca", b"\xca\xfe\xba\xbf", b"\xbf\xba\xfe\xca"}
# The machine field of a .NET assembly: IL only, arm64, and arm64 precompiled for macOS (.NET marks the system by an XOR of 0x4644).
PE_MACHINES = {0x014C, 0xAA64, 0xAA64 ^ 0x4644}

Step = Callable[[str, list[str]], str]  # (log name, command) -> its output; raises on a failure


class ImageError(Exception):
    pass


# --- Apple Silicon only ----------------------------------------------------------------------------------------------

def arm_template(template: Path, target: Path, kind: str, work: Path) -> None:
    """Writes `target`, a copy of Godot's macOS export template with the `kind` (release or debug) program for arm64 only."""
    program = f"{TEMPLATE_APP}/Contents/MacOS/godot_macos_{kind}"
    work.mkdir(parents=True, exist_ok=True)
    whole, thin = work / f"{kind}.universal", work / f"{kind}.arm64"
    try:
        with zipfile.ZipFile(template) as source, zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED, compresslevel=1) as output:
            for item in source.infolist():
                if item.filename.startswith(f"{TEMPLATE_APP}/Contents/MacOS/godot_"):
                    continue
                data = source.read(item)
                if item.filename == f"{TEMPLATE_APP}/Contents/Info.plist":
                    for pattern in PLIST_INTEL:
                        data, count = pattern.subn(b"", data)
                        if count != 1:
                            raise ImageError(f"the Info.plist of {template} is not the known one: x86_64 stands there another way")
                output.writestr(item, data)
            info = source.getinfo(f"{program}.universal")
            whole.write_bytes(source.read(info))
            subprocess.run(["/usr/bin/lipo", str(whole), "-thin", "arm64", "-output", str(thin)], check=True, capture_output=True, text=True)
            arm = zipfile.ZipInfo(f"{program}.arm64", info.date_time)
            arm.external_attr, arm.compress_type, arm.create_system = info.external_attr, zipfile.ZIP_DEFLATED, info.create_system
            output.writestr(arm, thin.read_bytes())
    except (OSError, KeyError, zipfile.BadZipFile, subprocess.CalledProcessError) as error:
        raise ImageError(f"no arm64 export template from {template}: {getattr(error, 'stderr', '') or error}".strip()) from error
    finally:
        whole.unlink(missing_ok=True)
        thin.unlink(missing_ok=True)


def foreign_code(path: Path) -> str | None:
    """What a file holds of another processor than arm64, or None."""
    with path.open("rb") as stream:
        head = stream.read(64)
        if head[:4] in MACHO_FAT:
            return "a program for several processors"
        if head[:4] in MACHO_THIN:
            cpu = struct.unpack_from(MACHO_THIN[head[:4]] + "I", head, 4)[0] if len(head) >= 8 else 0
            return None if cpu == CPU_ARM64 else f"code of another processor (0x{cpu:X})"
        if head[:2] == b"MZ" and len(head) == 64:
            stream.seek(struct.unpack_from("<I", head, 0x3C)[0])
            header = stream.read(6)
            if header[:4] == b"PE\0\0" and len(header) == 6 and (machine := struct.unpack_from("<H", header, 4)[0]) not in PE_MACHINES:
                return f"a .NET assembly compiled for another processor (0x{machine:X})"
    return None


def check_arm64(app: Path) -> None:
    """No file in the app holds code of another processor, no .NET data folder is another processor's, and the Info.plist names none."""
    foreign = [f"{path.relative_to(app)}: {what}" for path in sorted(app.rglob("*"))
               if path.is_file() and not path.is_symlink() and (what := foreign_code(path))]
    foreign += [str(path.relative_to(app)) for path in sorted(app.rglob("data_*_macos_*")) if path.is_dir() and not path.name.endswith("_macos_arm64")]
    plist = app / "Contents" / "Info.plist"
    if plist.is_file() and b"x86_64" in plist.read_bytes():
        foreign.append("Contents/Info.plist names x86_64")
    if foreign:
        raise ImageError(f"the app is not Apple Silicon only, {len(foreign)} parts: {'; '.join(foreign[:5])}")


# --- the README of the image -----------------------------------------------------------------------------------------

def readme(instruction: str) -> str:
    """The image's README: the marked part of the player instruction (docs/player/alpha-build.md) as plain text. Only ASCII, so that
    TextEdit shows it right whatever encoding it guesses."""
    return marked_text(instruction, README_START, README_END, "disk image", "Arcanum Steamwoven for macOS: how to open it")


def marked_text(instruction: str, start: str, end: str, what: str, title: str) -> str:
    if instruction.count(start) != 1 or instruction.count(end) != 1:
        raise ImageError(f"the player instruction has no part marked for the {what}'s README")
    text = instruction.split(start, 1)[1].split(end, 1)[0].strip()
    text = re.sub(r"^#+ .*\n+", "", text)  # the section's own heading; the file has its title
    text = re.sub(r"\[([^\]]+)\]\(([^)]+)\)", r"\1 (\2)", text)
    text = text.replace("**", "").replace("`", "")
    text = f"{title}\n{'=' * len(title)}\n\n{text}\n"
    if not text.isascii():
        raise ImageError(f"the README of the {what} must be plain ASCII, it holds {sorted({c for c in text if not c.isascii()})}")
    return text


# --- the image -------------------------------------------------------------------------------------------------------

def make(app: Path, text: str, image: Path, work: Path, step: Step) -> None:
    """Writes `image` with the app, the link and the README, through a writable image mounted at a folder of `work`. Not with
    `hdiutil create -srcfolder`, which mounts a volume of its own in /Volumes, nor with `makehybrid`, which gives every file Finder
    information, so that the app's signature is no longer valid."""
    plain, mount = work / "plain.dmg", work / "mount"
    work.mkdir(parents=True)
    megabytes = sum(path.lstat().st_size // 1024 + 8 for path in app.rglob("*")) // 1024 * 11 // 10 + 20
    step("image-create", [HDIUTIL, "create", "-size", f"{megabytes}m", "-fs", "HFS+", "-volname", app.stem, str(plain)])
    with mounted(plain, mount, "image-fill", step):
        step("image-copy", ["/bin/cp", "-Rp", str(app), str(mount / app.name)])
        (mount / LINK).symlink_to(LINK_TARGET)
        (mount / README).write_text(text, encoding="ascii")
    step("image-compress", [HDIUTIL, "convert", str(plain), "-format", FORMAT, "-o", str(image)])
    plain.unlink()


def files(folder: Path) -> dict[str, tuple[object, ...]]:
    """Every entry under the folder: a link with its target, a folder, or a file with its mode and SHA-256."""
    found: dict[str, tuple[object, ...]] = {}
    for path in folder.rglob("*"):
        mode = path.lstat().st_mode
        name = path.relative_to(folder).as_posix()
        if stat.S_ISLNK(mode):
            found[name] = ("link", os.readlink(path))
        elif stat.S_ISDIR(mode):
            found[name] = ("folder",)
        else:
            with path.open("rb") as stream:
                found[name] = ("file", stat.S_IMODE(mode), hashlib.file_digest(stream, "sha256").hexdigest())
    return found


@contextmanager
def stops_held() -> Iterator[list[int]]:
    """Gives the stop signals that arrive inside the block; they are raised when it has ended. Only the main thread gets signals."""
    pending: list[int] = []
    if threading.current_thread() is not threading.main_thread():
        yield pending
        return
    before = {number: signal.signal(number, lambda number, _frame: pending.append(number)) for number in (signal.SIGTERM, signal.SIGHUP, signal.SIGINT)}
    try:
        yield pending
    finally:
        for number, handler in before.items():
            signal.signal(number, handler)
        for number in pending:
            signal.raise_signal(number)


def unmount(mount: Path, force: bool = False, sleep: Callable[[float], None] = time.sleep) -> None:
    """Unmounts exactly this folder. The volume may be busy for a moment (an indexer), so it is tried again, the last times by force. A stop
    does not cut it short: from then on it is forced, as after a failure (`force`), since the launch queue kills a stopped run after 10 s."""
    with stops_held() as stops:
        for attempt in range(DETACH_TRIES):
            if not os.path.ismount(mount):
                return
            forced = force or bool(stops) or attempt >= DETACH_TRIES // 2
            try:  # a session of its own: a stop of this process group does not end it half-way
                subprocess.run([HDIUTIL, "detach", *(["-force"] if forced else []), str(mount)], capture_output=True, start_new_session=True, timeout=DETACH_SECONDS)
            except subprocess.TimeoutExpired:
                pass
            if os.path.ismount(mount) and not stops:
                sleep(0.5)
        if os.path.ismount(mount):
            raise ImageError(f"the disk image is still mounted at {mount}: unmount it with `hdiutil detach`")


@contextmanager
def mounted(image: Path, mount: Path, name: str, step: Step, *options: str) -> Iterator[None]:
    """The image at exactly this new folder, without a Finder window; unmounted at the end, also after a failure or a stop."""
    mount.mkdir(parents=True)
    failed = True
    try:
        step(name, [HDIUTIL, "attach", *options, "-nobrowse", "-noautoopen", "-mountpoint", str(mount), str(image)])
        if not os.path.ismount(mount):
            raise ImageError(f"the disk image was not mounted at {mount}")
        yield
        failed = False
    finally:
        unmount(mount, force=failed)


def check(image: Path, app: Path, text: str, mount: Path, step: Step) -> None:
    """The image is whole, and what it holds is the app, file by file and with a valid signature, the link and the README."""
    step("image-verify", [HDIUTIL, "verify", str(image)])
    with mounted(image, mount, "image-mount", step, "-readonly"):
        names = {path.name for path in mount.iterdir() if not path.name.startswith(".")}
        if names != {app.name, LINK, README}:
            raise ImageError(f"the disk image holds {sorted(names)}")
        if not (mount / LINK).is_symlink() or os.readlink(mount / LINK) != LINK_TARGET:
            raise ImageError(f"{LINK} in the disk image is not the link to {LINK_TARGET}")
        if (mount / README).read_bytes() != text.encode("ascii"):
            raise ImageError(f"{README} in the disk image is another text")
        ours, theirs = files(app), files(mount / app.name)
        if ours != theirs:
            different = sorted(name for name in ours.keys() | theirs.keys() if ours.get(name) != theirs.get(name))
            raise ImageError(f"the app in the disk image differs in {len(different)} files: {', '.join(different[:5])}")
        step("image-codesign", ["/usr/bin/codesign", "--verify", "--deep", "--strict", str(mount / app.name)])
