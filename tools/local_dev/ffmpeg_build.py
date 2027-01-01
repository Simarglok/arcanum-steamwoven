#!/usr/bin/env python3
"""ARC-DEV-5787: build the project's own small LGPL FFmpeg, which decodes the original's Bink movies and nothing else.

    python3 -B tools/local_dev/ffmpeg_build.py build [--platform mac|win|linux|all] [--root DIR] [--jobs N]
    python3 -B tools/local_dev/ffmpeg_build.py check [--platform mac|win|linux|all] [--root DIR]
    python3 -B tools/local_dev/ffmpeg_build.py compare --movies DIR [--movies DIR ...] [--reference FFMPEG] [--root DIR]
    python3 -B tools/local_dev/ffmpeg_build.py store [--platform mac|win|linux|all]
    python3 -B tools/local_dev/ffmpeg_build.py configure-line

`build` is a queued load: `./arcanum run --kind dotnet -- python3 -B tools/local_dev/ffmpeg_build.py build`. It downloads the pinned FFmpeg
release (ffmpeg.org) and the pinned cross compiler, for Windows llvm-mingw (its GitHub release page), for Linux Zig (ziglang.org), into the ignored folder `local/ffmpeg`
(or `--root`, or ARCANUM_FFMPEG_ROOT), checks both SHA-256, and builds without a GPL, version 3 or non-free part and without an external
library. Nothing is installed and nothing here goes into git. A finished platform is the folder `out/mac` (arm64), `out/win` or `out/linux`: the two
programs, the exact source archive, the licence texts, SOURCE.txt and `build.json` (version, configure lines, SHA-256 of the source and of every
file). ARC-DEV-5788: the packages carry that folder whole; `stored` gives it to the package step from a folder of this machine outside every
worktree, checked by `verify_output`, and builds it only when it is not there. ARC-DEV-7039: the Linux programs are built on the Mac and on GitHub's
Linux alike, from the same pins. How to use it and what shipping asks for: docs/workflow/toolchain.md#own-ffmpeg-build-arc-dev-5787,
docs/research/bink-movies.md section 9.
"""
from __future__ import annotations

import argparse
from collections.abc import Callable, Iterable, Sequence
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import time

try:  # a module of the launcher, or run as a script
    from . import elf_file
except ImportError:
    import elf_file  # type: ignore[no-redef]

REPO = Path(__file__).resolve().parents[2]
ROOT_VARIABLE = "ARCANUM_FFMPEG_ROOT"
STORE_VARIABLE = "ARCANUM_FFMPEG_STORE"
STORE = Path(".local") / "share" / "arcanum-steamwoven-ffmpeg"  # in the home, beside the SDK folders
STORE_WORK = "build-"
MANIFEST = "build.json"
MANIFEST_FORMAT = 2
MARKER = "made-by-ffmpeg_build.txt"  # ./arcanum tidy removes the default folder only with this file in it
MAX_JOBS = 6
PROGRAM_SECONDS = 120


class BuildError(Exception):
    """A pin, build or check that did not hold; the message says which."""


@dataclass(frozen=True)
class Download:
    name: str
    url: str
    sha256: str
    top: str  # the one folder every path of the archive lies in


VERSION = "9.0.3"
SOURCE = Download(
    f"ffmpeg-{VERSION}.tar.xz", f"https://ffmpeg.org/releases/ffmpeg-{VERSION}.tar.xz",
    "ca9648b3add91f598ae8fecdddc18d8e58adc210efff22fd14a3ed39664aa7da", f"ffmpeg-{VERSION}")
# The release signing key (https://ffmpeg.org/download.html#releases). The archive above was checked against it when it was pinned; the script
# checks it again where gpg and that key are there.
SIGNING_KEY = "FCF986EA15E6E293A5644F10B4322F04D67658D8"
COMPILER_VERSION = "20261215"
COMPILER = Download(
    f"llvm-mingw-{COMPILER_VERSION}-ucrt-macos-universal.tar.xz",
    f"https://github.com/mstorsjo/llvm-mingw/releases/download/{COMPILER_VERSION}/llvm-mingw-{COMPILER_VERSION}-ucrt-macos-universal.tar.xz",
    "b4351e7d29b9b0a706802a29e9006b0c617e06608d8d781d521d463c783bf46c", f"llvm-mingw-{COMPILER_VERSION}-ucrt-macos-universal")

# ARC-DEV-7039: one Zig release, pinned for the two systems that build the Linux programs (https://ziglang.org/download/). The programs
# are linked with the C library musl of that Zig and need none of the system. (Against glibc 2.28 FFmpeg 9 does not compile: its configure finds
# the function sysctl, whose header newer glibc headers, Zig's too, no longer have.)
ZIG_VERSION = "0.17.1"
ZIG = {system: Download(f"zig-{name}-{ZIG_VERSION}.tar.xz", f"https://ziglang.org/download/{ZIG_VERSION}/zig-{name}-{ZIG_VERSION}.tar.xz", digest, f"zig-{name}-{ZIG_VERSION}")
       for system, name, digest in (("darwin", "aarch64-macos", "75f1bc7a1e9852f17ec9a0c1895f767c4ec56d46bc8a834920eece1d0359dd8d"),
                                    ("linux", "x86_64-linux", "3581863e3cbcfd0fce0efc682ce7e9e93da96668a977791d356a26d2a7e9b17a"))}

LICENSE_TEXT = "LGPL version 2.1 or later"
# The first line of each program's help tells the two apart (the linker merges the shorter name away).
PROGRAM_WORDS = {"ffmpeg": b"Universal media converter", "ffprobe": b"Simple multimedia streams analyzer"}
FORBIDDEN_OPTIONS = ("--enable-gpl", "--enable-nonfree", "--enable-version3")

# What FfmpegMovieSource asks for: read a .bik file, write raw RGBA frames and 16-bit PCM to a pipe.
COMPONENTS: dict[str, tuple[str, ...]] = {
    "demuxer": ("bink",), "decoder": ("bink", "binkaudio_dct", "binkaudio_rdft"), "encoder": ("pcm_s16le", "rawvideo"),
    "muxer": ("pcm_s16le", "rawvideo"), "protocol": ("file", "pipe"), "filter": ("aresample", "scale"),
}
# What the ffmpeg program itself selects on top (configure's ffmpeg_select): it builds its filter graphs from these.
SELECTED: dict[str, tuple[str, ...]] = {
    "filter": ("aformat", "anull", "atrim", "crop", "format", "hflip", "null", "rotate", "transpose", "trim", "vflip"),
}
KINDS = ("bsf", "decoder", "demuxer", "encoder", "filter", "hwaccel", "indev", "muxer", "outdev", "parser", "protocol")

# A fixed prefix: FFmpeg writes its prefix and its configure line into the programs, so no path of this machine may stand there.
COMMON_OPTIONS = (
    "--prefix=/usr/local", "--disable-everything", "--disable-autodetect", "--disable-doc", "--disable-network", "--disable-debug",
    "--disable-ffplay", "--disable-avdevice", "--enable-static", "--disable-shared",
    *(f"--enable-{kind}={','.join(names)}" for kind, names in COMPONENTS.items()),
)
MAC_MINIMUM = "13.0"  # the package's own minimum


@dataclass(frozen=True)
class Build:
    """One run of configure and make: one architecture of a platform."""
    arch: str
    options: tuple[str, ...]

    @property
    def configure(self) -> tuple[str, ...]:
        return COMMON_OPTIONS + self.options


@dataclass(frozen=True)
class Platform:
    name: str
    build: Build
    suffix: str
    strip: str

    @property
    def programs(self) -> tuple[str, str]:
        return "ffmpeg" + self.suffix, "ffprobe" + self.suffix


# No nasm on the Mac and none is installed for this: the x86-64 build uses the C and intrinsic code (--disable-x86asm).
PLATFORMS = {
    "mac": Platform("mac",  # Apple Silicon only, as the app is (ARC-DEV-5808)
        Build("arm64", ("--arch=arm64", "--cc=clang", "--enable-pthreads", f"--extra-cflags=-mmacosx-version-min={MAC_MINIMUM}",
                        f"--extra-ldflags=-mmacosx-version-min={MAC_MINIMUM}")),
    "", "strip"),
    "win": Platform("win",
        Build("x86_64", ("--enable-cross-compile", "--target-os=mingw32", "--arch=x86_64", "--cross-prefix=x86_64-w64-mingw32-", "--cc=x86_64-w64-mingw32-clang",
                         "--host-cc=/usr/bin/clang", "--disable-x86asm", "--disable-pthreads", "--enable-w32threads",
                         "--extra-ldflags=-static -Wl,--no-insert-timestamp")),
    ".exe", "x86_64-w64-mingw32-strip"),
    # The linker drops the symbols (-s), so nothing is left for a strip program that understands Linux files.
    "linux": Platform("linux",
        Build("x86_64", ("--enable-cross-compile", "--target-os=linux", "--arch=x86_64", "--cc=zig cc -target x86_64-linux-musl", "--ar=zig ar",
                         "--ranlib=zig ranlib", "--nm=zig nm", "--disable-stripping", "--host-cc=/usr/bin/cc", "--disable-x86asm", "--enable-pthreads", "--extra-ldflags=-static -s")),
    "", ""),
}
# DLLs every Windows 10 and 11 has. Another name in the import table (libunwind, winpthreads) would have to be shipped too.
WINDOWS_DLLS = frozenset({"advapi32.dll", "bcrypt.dll", "kernel32.dll", "ole32.dll", "psapi.dll", "shell32.dll", "user32.dll"})
UCRT_PREFIX = "api-ms-win-crt-"
SOURCE_LICENSES = ("COPYING.LGPLv2.1", "LICENSE.md")
LICENSE_SHA256 = {
    "COPYING.LGPLv2.1": "246041b6ecf9bc32d718a62c57877c78b5eb397b6467e74ed7ae2626ab189c30", "LICENSE.md": "2e1d16c72fd74e12063776371da757322f8b77589386532f4fd8634bde7de1af",
    "COPYING.MinGW-w64-runtime.txt": "1db8da07b436c68833c0673ffee3d9fcb2526047f3820b81661865dfedc79a1f",
    "LICENSE.llvm.txt": "8d85c1057d742e597985c7d4e6320b015a9139385cff4cbae06ffc0ebe89afee",
    "COPYRIGHT.musl.txt": "f9bc4423732350eb0b3f7ed7e91d530298476f8fec0c6c427a1c04ade22655af",
    "LICENSE.zig.txt": "5c537d6853e005298a285d508cff9ac7192cea23576c840d485b2b586a7ff177",
}
# The Windows and Linux programs hold a few statically linked parts of the compiler's runtime, whose notices go with them.
COMPILER_LICENSES: dict[str, dict[str, str]] = {
    "mac": {}, "linux": {"LICENSE": "LICENSE.zig.txt", "lib/libc/musl/COPYRIGHT": "COPYRIGHT.musl.txt"},
    "win": {"LICENSE.TXT": "LICENSE.llvm.txt", "x86_64-w64-mingw32/share/mingw32/COPYING.MinGW-w64-runtime.txt": "COPYING.MinGW-w64-runtime.txt"},
}


def compilers(name: str) -> tuple[Download, ...]:
    """The pinned compilers that may have built a platform's programs; none: the Mac's own."""
    return {"win": (COMPILER,), "linux": tuple(ZIG.values())}.get(name, ())


def compiler_here(name: str) -> Download | None:
    """The one this system builds them with."""
    return ZIG[sys.platform] if name == "linux" else next(iter(compilers(name)), None)


def default_root() -> Path:
    named = os.environ.get(ROOT_VARIABLE)
    return Path(named).expanduser().resolve() if named else REPO / "local" / "ffmpeg"


def checked_root(path: Path) -> Path:
    """The working folder, refused inside the work tree outside the ignored local/, and with a space (FFmpeg's configure cannot take one)."""
    resolved = path.expanduser().resolve()
    local = REPO / "local"
    if (resolved == REPO or REPO in resolved.parents) and local not in resolved.parents:
        raise BuildError(f"{path} is in the work tree outside local/: no source or binary goes near git")
    if any(character.isspace() for character in str(resolved)):
        raise BuildError(f"{path}: FFmpeg's configure needs a path without a space")
    return resolved


def claim_root(root: Path) -> None:
    """Marks the folder as this script's own before anything in it is replaced. A folder with something else in it is refused."""
    root.mkdir(parents=True, exist_ok=True)
    if not (root / MARKER).is_file() and any(root.iterdir()):
        raise BuildError(f"{root} is not empty and has no {MARKER}: name a new folder")
    (root / MARKER).write_text("Everything here comes back with tools/local_dev/ffmpeg_build.py build (docs/workflow/toolchain.md).\n", encoding="utf-8")


def configure_line(build: Build) -> str:
    """The options as FFmpeg's configure writes them into the programs: a value with another character than these is quoted."""
    def quoted(option: str) -> str:
        name, equals, value = option.partition("=")
        return f"{name}='{value}'" if re.search(r"[^A-Za-z0-9_/.+-]", value) else name + equals + value
    return " ".join(map(quoted, build.configure))


def configure_lines(platform: Platform) -> dict[str, str]:
    return {platform.build.arch: configure_line(platform.build)}


def sha256(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


# --- downloads and archives ------------------------------------------------------------------------------------------

def run(command: Sequence[str | Path], *, cwd: Path | None = None, env: dict[str, str] | None = None, log: Path | None = None, seconds: int = 1800) -> str:
    """Runs a program; its output goes to `log` when one is named. A failure raises with the end of the output."""
    text = [str(part) for part in command]
    try:
        done = subprocess.run(text, cwd=cwd, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=seconds)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise BuildError(f"{Path(text[0]).name} did not run to its end: {error}") from error
    output = done.stdout.decode("utf-8", "replace")
    if log is not None:
        log.write_text(output, encoding="utf-8")
    if done.returncode != 0:
        tail = "\n".join(output.splitlines()[-15:])
        raise BuildError(f"{Path(text[0]).name} failed with {done.returncode}{f' (log {log})' if log else ''}:\n{tail}")
    return output


def fetch(item: Download, folder: Path) -> Path:
    """The pinned file, downloaded when it is not there. A file with another SHA-256 is never used."""
    folder.mkdir(parents=True, exist_ok=True)
    path = folder / item.name
    if not path.exists():
        part = folder / (item.name + ".part")
        # The user's ~/.curlrc is not read (-q): the request carries nothing but the address.
        run(["/usr/bin/curl", "-q", "-fsSL", "--proto", "=https", "--proto-redir", "=https", "--retry", "2", "-o", part, item.url])
        found = sha256(part)
        if found != item.sha256:
            part.unlink()
            raise BuildError(f"{item.name}: SHA-256 {found}, pinned {item.sha256}; the download was dropped")
        part.replace(path)
    found = sha256(path)
    if found != item.sha256:
        raise BuildError(f"{path}: SHA-256 {found}, pinned {item.sha256}; remove the file to download it again")
    return path


def check_signature(archive: Path, folder: Path) -> str:
    """The release signature where gpg and FFmpeg's key are there; the pinned SHA-256 is the check that always runs."""
    gpg = shutil.which("gpg")
    if gpg is None:
        return "not checked in this build: no gpg here (the pinned SHA-256 was checked)"
    if subprocess.run([gpg, "--batch", "--list-keys", SIGNING_KEY], capture_output=True).returncode != 0:
        return f"not checked in this build: gpg has no key {SIGNING_KEY} (the pinned SHA-256 was checked)"
    signature = folder / (archive.name + ".asc")
    if not signature.exists():
        run(["/usr/bin/curl", "-q", "-fsSL", "--proto", "=https", "--proto-redir", "=https", "-o", signature, SOURCE.url + ".asc"])
    output = run([gpg, "--batch", "--status-fd", "1", "--verify", signature, archive])
    if not re.search(rf"^\[GNUPG:\] VALIDSIG .*\b{SIGNING_KEY}\b", output, re.M):
        raise BuildError(f"{archive.name}: the signature is not one of {SIGNING_KEY}")
    return f"good signature of {SIGNING_KEY}"


def check_members(members: Iterable[tarfile.TarInfo], top: str) -> None:
    """Every path lies in the archive's one folder, every link points into it, and there is nothing but files, folders and links."""
    for member in members:
        path = PurePosixPath(member.name)
        if path.is_absolute() or ".." in path.parts or not path.parts or path.parts[0] != top:
            raise BuildError(f"archive path outside {top}/: {member.name!r}")
        if member.issym() or member.islnk():
            link = PurePosixPath(member.linkname)
            depth = list(path.parts[:-1]) if member.issym() else []
            for part in link.parts:
                if part == "..":
                    if not depth:
                        break
                    depth.pop()
                elif part != ".":
                    depth.append(part)
            else:
                if not link.is_absolute() and depth and depth[0] == top:
                    continue
            raise BuildError(f"archive link outside {top}/: {member.name!r} -> {member.linkname!r}")
        if not (member.isreg() or member.isdir()):
            raise BuildError(f"archive holds a special file: {member.name!r}")


def unpack(item: Download, archive: Path, folder: Path, *, fresh: bool = False) -> Path:
    """Unpacks into a folder named by the archive's SHA-256. `fresh` replaces an earlier one: the programs must come from the very source
    that is published with them, not from a tree someone edited. Without it a finished folder is used again."""
    target = folder / item.sha256[:16]
    if fresh and target.exists():
        shutil.rmtree(target)  # a removal that fails ends the build: the old tree must not be used
    if not target.is_dir():
        part = folder / (item.sha256[:16] + ".part")
        shutil.rmtree(part, ignore_errors=True)
        part.mkdir(parents=True)
        with tarfile.open(archive) as tar:
            members = tar.getmembers()
            check_members(members, item.top)
            tar.extractall(part, members=members, filter="data")
        part.replace(target)
    return target / item.top


# --- the build -------------------------------------------------------------------------------------------------------

def build_environment(compiler: Path | None, temporary: Path) -> dict[str, str]:
    """Only the system's tools and the pinned compiler: no Homebrew folder, no caller's CFLAGS."""
    folders = ([str(compiler / "bin"), str(compiler)] if compiler else []) + ["/usr/bin", "/bin", "/usr/sbin", "/sbin"]
    return {"PATH": ":".join(folders), "HOME": str(temporary), "TMPDIR": str(temporary), "LC_ALL": "C"}


def enabled_components(header: str) -> dict[str, list[str]]:
    """The components of config_components.h that are on, by kind."""
    found: dict[str, list[str]] = {}
    for name in re.findall(r"^#define CONFIG_(\w+) 1$", header, re.M):
        stem, _, kind = name.lower().rpartition("_")
        if kind in KINDS:
            found.setdefault(kind, []).append(stem)
    return {kind: sorted(names) for kind, names in sorted(found.items())}


def expected_components() -> dict[str, list[str]]:
    return {kind: sorted(COMPONENTS.get(kind, ()) + SELECTED.get(kind, ())) for kind in sorted({*COMPONENTS, *SELECTED})}


def check_configuration(config: str, components: str) -> dict[str, list[str]]:
    """What configure decided: the licence, no GPL, version 3 or non-free part, and exactly the components asked for."""
    if f'#define FFMPEG_LICENSE "{LICENSE_TEXT}"' not in config:
        raise BuildError(f"configure did not choose {LICENSE_TEXT}")
    for name in ("GPL", "NONFREE", "VERSION3", "GPLV3", "LGPLV3"):
        if re.search(rf"^#define CONFIG_{name} 1$", config, re.M):
            raise BuildError(f"configure switched CONFIG_{name} on")
    found = enabled_components(components)
    if found != expected_components():
        raise BuildError(f"other components than asked for: {found}")
    return found


SOURCE_COMPILER = {"mac": "Apple clang", "win": f"{COMPILER.top} ({COMPILER.url})", "linux": f"Zig {ZIG_VERSION} (https://ziglang.org/download/)"}


def source_note(platform: Platform) -> str:
    lines = "\n".join(f"{arch}: configure {line}" for arch, line in configure_lines(platform).items())
    return (f"This software uses libraries from the FFmpeg project under the LGPLv2.1.\n\n"
            f"These programs are FFmpeg {VERSION}, unmodified, licensed under the GNU Lesser General Public License version 2.1 or later\n"
            f"(COPYING.LGPLv2.1). FFmpeg is a trademark of Fabrice Bellard; its authors own it, see https://ffmpeg.org/.\n"
            f"The game runs them as separate programs. You may examine, change and replace them.\n\n"
            f"Source archive: {SOURCE.name}, in this folder\nPublished at: {SOURCE.url}\nSHA-256: {SOURCE.sha256}\n\n"
            f"Configured in an empty folder beside the unpacked source, then `make {' '.join(platform.programs)}`:\n\n"
            f"{lines}\n\n"
            f"Compiler: {SOURCE_COMPILER[platform.name]}. The programs were then stripped of their symbols.\n")


def build_programs(platform: Platform, build: Build, work: Path, source: Path, env: dict[str, str], jobs: int) -> dict[str, list[str]]:
    """Configures, makes and strips one architecture into work/<arch>; returns its components."""
    objects, stripped = work / "objects" / build.arch, work / build.arch
    objects.mkdir(parents=True)
    stripped.mkdir()
    run([source / "configure", *build.configure], cwd=objects, env=env, log=work / f"configure-{build.arch}.log")
    components = check_configuration((objects / "config.h").read_text(encoding="utf-8"), (objects / "config_components.h").read_text(encoding="utf-8"))
    run(["make", f"-j{jobs}", *platform.programs], cwd=objects, env=env, log=work / f"make-{build.arch}.log")
    for program in platform.programs:
        shutil.copy2(objects / program, stripped / program)
        if platform.strip:
            run([platform.strip, *([] if platform.suffix else ["-x"]), stripped / program], env=env)
    return components


def build_platform(platform: Platform, root: Path, source: Path, archive: Path, compiler: Path | None, signature: str, jobs: int, say: Callable[[str], None]) -> Path:
    started = time.monotonic()
    work = root / "build" / platform.name
    shutil.rmtree(work, ignore_errors=True)
    temporary, incoming = work / "tmp", work / "out"
    temporary.mkdir(parents=True)
    incoming.mkdir()
    env = build_environment(compiler, temporary)
    components = build_programs(platform, platform.build, work, source, env, jobs)
    for program in platform.programs:
        shutil.copy2(work / platform.build.arch / program, incoming / program)
        if platform.name == "mac":
            # strip breaks the linker's ad-hoc signature, without which Apple silicon starts nothing. The package keeps this one.
            run(["/usr/bin/codesign", "--force", "--sign", "-", "--identifier", program, incoming / program], env=env)
    shutil.copyfile(archive, incoming / SOURCE.name)
    for name in SOURCE_LICENSES:
        shutil.copyfile(source / name, incoming / name)
    if compiler:
        for name, target in COMPILER_LICENSES[platform.name].items():
            shutil.copyfile(compiler / name, incoming / target)
    (incoming / "SOURCE.txt").write_text(source_note(platform), encoding="utf-8")
    pinned = compiler_here(platform.name)
    tool = f"Zig {run([compiler / 'zig', 'version'], env=env).strip()}" if platform.name == "linux" and compiler else \
        run([compiler / "bin" / "x86_64-w64-mingw32-clang" if compiler else "/usr/bin/clang", "--version"], env=env).splitlines()[0]
    manifest = {
        "format": MANIFEST_FORMAT, "platform": platform.name, "version": VERSION, "license": LICENSE_TEXT, "configure": configure_lines(platform),
        "source": {"name": SOURCE.name, "url": SOURCE.url, "sha256": SOURCE.sha256, "signature": signature},
        "compiler": {"version": tool.split(" (http")[0], **({"url": pinned.url, "sha256": pinned.sha256} if pinned else {})},
        "components": components, "programs": list(platform.programs),
        "files": {path.name: {"bytes": path.stat().st_size, "sha256": sha256(path)} for path in sorted(incoming.iterdir())},
    }
    (incoming / MANIFEST).write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    verify_output(incoming, platform.name)
    output = root / "out" / platform.name
    output.parent.mkdir(exist_ok=True)
    shutil.rmtree(output, ignore_errors=True)
    incoming.replace(output)
    shutil.rmtree(work / "objects")
    sizes = ", ".join(f"{name} {manifest['files'][name]['bytes'] / 1e6:.2f} MB" for name in platform.programs)
    say(f"{platform.name}: built in {time.monotonic() - started:.0f} s: {sizes}")
    return output


def build(names: Sequence[str], root: Path, jobs: int, say: Callable[[str], None] = print) -> None:
    if sys.platform != "darwin" and not (sys.platform == "linux" and list(names) == ["linux"]):
        raise BuildError("the build runs on the owner's Mac; only the Linux programs are also built on Linux")
    claim_root(root)
    downloads, unpacked = root / "downloads", root / "unpacked"
    needed = {name: item for name in names if (item := compiler_here(name))}
    wanted = [SOURCE, *needed.values()]
    with ThreadPoolExecutor(3) as pool:
        archives = list(pool.map(lambda item: fetch(item, downloads), wanted))
        signature = check_signature(archives[0], downloads)
        folders = list(pool.map(lambda pair: unpack(pair[0], pair[1], unpacked, fresh=pair[0] is SOURCE), zip(wanted, archives)))
        compiler = dict(zip(needed, folders[1:]))
        # The platforms side by side share the job count: configure is one process each.
        share = max(1, jobs // len(names))
        for done in [pool.submit(build_platform, PLATFORMS[name], root, folders[0], archives[0], compiler.get(name), signature, share, say) for name in names]:
            done.result()


# --- the machine's own copy, for the packages (ARC-DEV-5788) ---------------------------------------------------------

def store_folder() -> Path:
    named = os.environ.get(STORE_VARIABLE)
    return Path(named).expanduser().resolve() if named else Path.home() / STORE


def store_key(name: str) -> str:
    """The FFmpeg version and a digest of everything else that decides the output: the pins, the configure lines, the output's own layout.
    macOS and Windows share one key, Linux has its own, so a change for one does not build the others again."""
    shared = [other for other in PLATFORMS if (other == "linux") == (name == "linux")]
    decided = [MANIFEST_FORMAT, SOURCE.sha256, *(item.sha256 for other in shared for item in compilers(other)), *(source_note(PLATFORMS[other]) for other in shared)]
    return f"{VERSION}-{hashlib.sha256(json.dumps(decided).encode()).hexdigest()[:12]}"


def stored(name: str, say: Callable[[str], None] = print) -> tuple[Path, dict[str, object]]:
    """The finished platform folder of this machine and its manifest, checked by `verify_output` on every use. It is built, with a download,
    only when it is missing or damaged; a build that fails raises BuildError and leaves what was there."""
    store = store_folder()
    folder = store / store_key(name) / name
    try:
        return folder, verify_output(folder, name)
    except BuildError as error:
        say(f"{f'the stored build cannot be used ({error})' if folder.exists() else f'no stored build at {folder}'}: building FFmpeg {VERSION} for {name}")
    store.mkdir(parents=True, exist_ok=True)
    for left in store.glob(STORE_WORK + "*"):  # a run that was killed; a living one is minutes old
        if time.time() - left.stat().st_mtime > 24 * 3600:
            shutil.rmtree(left, ignore_errors=True)
    work = Path(tempfile.mkdtemp(prefix=STORE_WORK, dir=store))
    try:
        root = checked_root(work / "root")
        build([name], root, MAX_JOBS, say)
        folder.parent.mkdir(exist_ok=True)
        if folder.exists():
            folder.replace(work / "damaged")
        (root / "out" / name).replace(folder)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    return folder, verify_output(folder, name)


# --- checks of a finished output -------------------------------------------------------------------------------------

def pe_imports(data: bytes) -> tuple[int, int, list[str]]:
    """Machine, subsystem and imported DLL names of a 64-bit Windows program."""
    try:
        header = struct.unpack_from("<I", data, 0x3C)[0]
        if data[:2] != b"MZ" or data[header:header + 4] != b"PE\0\0":
            raise BuildError("not a Windows program")
        machine, count, _, _, _, optional_size, _ = struct.unpack_from("<HHIIIHH", data, header + 4)
        optional = header + 24
        if struct.unpack_from("<H", data, optional)[0] != 0x20B:
            raise BuildError("not a 64-bit Windows program")
        subsystem = struct.unpack_from("<H", data, optional + 68)[0]
        sections = [struct.unpack_from("<8xIIII", data, optional + optional_size + 40 * index) for index in range(count)]

        def offset(address: int) -> int:
            for virtual_size, virtual, raw_size, raw in sections:
                if virtual <= address < virtual + min(max(virtual_size, 1), raw_size):
                    return address - virtual + raw
            raise BuildError(f"address 0x{address:X} lies in no section")

        directories = struct.unpack_from("<I", data, optional + 108)[0]
        names: list[str] = []
        table = struct.unpack_from("<I", data, optional + 120)[0] if directories > 1 else 0
        if directories > 13 and struct.unpack_from("<I", data, optional + 112 + 13 * 8)[0]:
            raise BuildError("the program has delay-loaded imports, which this check does not read")
        while table:
            descriptor = struct.unpack_from("<IIIII", data, offset(table + 20 * len(names)))
            if not any(descriptor):
                break
            start = offset(descriptor[3])
            names.append(data[start:data.index(b"\0", start)].decode("ascii"))
        return machine, subsystem, names
    except (struct.error, ValueError) as error:
        raise BuildError(f"damaged Windows program: {error}") from error


def check_windows_program(data: bytes) -> list[str]:
    machine, subsystem, names = pe_imports(data)
    if machine != 0x8664 or subsystem != 3:
        raise BuildError(f"machine 0x{machine:X}, subsystem {subsystem}: not an x64 console program")
    foreign = [name for name in names if name.lower() not in WINDOWS_DLLS and not name.lower().startswith(UCRT_PREFIX)]
    if foreign or not names:
        raise BuildError(f"imports outside the system: {foreign or 'no import table'}")
    return names


def check_mac_program(path: Path) -> None:
    if (archs := run(["/usr/bin/lipo", "-archs", path]).split()) != ["arm64"]:
        raise BuildError(f"{path.name}: architectures {archs}")
    if (minimum := re.search(r"^\s*minos (\S+)", run(["/usr/bin/otool", "-l", path]), re.M)) is None or minimum[1] != MAC_MINIMUM:
        raise BuildError(f"{path.name}: another minimum macOS than {MAC_MINIMUM}")
    libraries = [line.split()[0] for line in run(["/usr/bin/otool", "-L", path]).splitlines()[1:] if line.strip()]
    foreign = [name for name in libraries if not name.startswith(("/usr/lib/", "/System/Library/"))]
    if foreign or not libraries:
        raise BuildError(f"{path.name}: libraries outside the system: {foreign or 'none listed'}")
    run(["/usr/bin/codesign", "--verify", "--strict", path])
    text = " ".join(run([path, "-L"], seconds=PROGRAM_SECONDS).split())
    if "GNU Lesser General Public License" not in text or "either version 2.1 of the License, or (at your option) any later version" not in text:
        raise BuildError(f"{path.name} -L does not say {LICENSE_TEXT}")


def check_linux_program(data: bytes) -> None:
    try:
        elf = elf_file.read(data)
    except elf_file.ElfError as error:
        raise BuildError(str(error)) from error
    if not elf.program or elf.machine != elf_file.X86_64 or elf.interpreter or elf.libraries or elf.versions:
        raise BuildError(f"not an x86-64 program that needs no library: machine {elf.machine}, interpreter {elf.interpreter}, libraries {', '.join(elf.libraries) or 'none'}")


def verify_output(folder: Path, name: str) -> dict[str, object]:
    """The manifest of a finished platform folder, after every check of it: the pins of this script, the files, the programs."""
    platform = PLATFORMS[name]
    try:
        manifest = json.loads((folder / MANIFEST).read_text(encoding="utf-8"))
        files = {str(key): (row["bytes"], row["sha256"]) for key, row in manifest["files"].items()}
        pinned = (manifest["format"], manifest["platform"], manifest["version"], manifest["license"], manifest["configure"], manifest["source"]["sha256"],
                  manifest["components"], manifest["programs"])
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
        raise BuildError(f"{folder}: no usable {MANIFEST}: {error}") from error
    if pinned != (MANIFEST_FORMAT, name, VERSION, LICENSE_TEXT, configure_lines(platform), SOURCE.sha256, expected_components(), list(platform.programs)):
        raise BuildError(f"{folder}: {MANIFEST} is of another build than this script makes")
    if compilers(name) and manifest.get("compiler", {}).get("sha256") not in [item.sha256 for item in compilers(name)]:
        raise BuildError(f"{folder}: built by another compiler than the pinned one")
    needed = {*platform.programs, *SOURCE_LICENSES, SOURCE.name, "SOURCE.txt", *COMPILER_LICENSES[name].values()}
    present = {path.name for path in folder.iterdir()} - {MANIFEST}
    if set(files) != needed or present != needed:
        raise BuildError(f"{folder}: files {sorted(present)}, expected {sorted(needed)}")
    for file, (size, digest) in files.items():
        if (folder / file).stat().st_size != size or sha256(folder / file) != digest:
            raise BuildError(f"{folder / file} is not the file of {MANIFEST}")
    if (folder / "SOURCE.txt").read_text(encoding="utf-8") != source_note(platform):
        raise BuildError(f"{folder}: SOURCE.txt is not the one of this script")
    if files[SOURCE.name][1] != SOURCE.sha256:
        raise BuildError(f"{folder / SOURCE.name} is not the pinned source archive")
    for file, digest in LICENSE_SHA256.items():
        if file in needed and files[file][1] != digest:
            raise BuildError(f"{folder / file} is not the licence text of the pinned archive")
    for program in platform.programs:
        data = (folder / program).read_bytes()
        if b"/Users/" in data or os.fsencode(Path.home()) in data:
            raise BuildError(f"{program} holds a path of this machine")
        if LICENSE_TEXT.encode() not in data or any(line.encode() + b"\0" not in data for line in configure_lines(platform).values()) or any(option.encode() in data for option in FORBIDDEN_OPTIONS):
            raise BuildError(f"{program}: its licence or configure text is not that of this script")
        if [words for words in PROGRAM_WORDS.values() if words in data] != [PROGRAM_WORDS[Path(program).stem]] or VERSION.encode() + b"\0" not in data:
            raise BuildError(f"{program} is another program or another version than FFmpeg {VERSION}")
        try:
            check_windows_program(data) if name == "win" else check_linux_program(data) if name == "linux" else check_mac_program(folder / program)
        except BuildError as error:
            raise BuildError(f"{program}: {error}") from error
    return manifest


# --- comparison on the player's own movies ---------------------------------------------------------------------------

def probe(ffprobe: Path, movie: Path) -> tuple[tuple[object, ...], int, int]:
    """The header fields FfmpegMovieSource reads, the frame's bytes and the number of sound tracks."""
    text = subprocess.run([ffprobe, "-v", "error", "-print_format", "json", "-show_streams", "-show_format", movie], capture_output=True, check=True, timeout=PROGRAM_SECONDS).stdout
    document = json.loads(text)
    streams = document["streams"]
    video = next(stream for stream in streams if stream["codec_type"] == "video")
    fields = tuple(tuple(stream.get(key) for key in ("codec_type", "codec_name", "width", "height", "avg_frame_rate", "r_frame_rate", "nb_frames", "duration",
                                                     "sample_rate", "channels")) for stream in streams)
    return (*fields, document["format"].get("duration")), video["width"] * video["height"] * 4, sum(stream["codec_type"] == "audio" for stream in streams)


def video_arguments(ffmpeg: Path, movie: Path) -> list[str | Path]:
    return [ffmpeg, "-v", "error", "-nostdin", "-i", movie, "-map", "0:v:0", "-f", "rawvideo", "-pix_fmt", "rgba", "-"]


def audio_arguments(ffmpeg: Path, movie: Path, track: int) -> list[str | Path]:
    return [ffmpeg, "-v", "error", "-nostdin", "-i", movie, "-map", f"0:a:{track}", "-fs", str(256 * 1024 * 1024), "-f", "s16le", "-ar", "44100", "-ac", "2", "-"]


def hashes(command: Sequence[str | Path], size: int) -> list[bytes]:
    """One SHA-256 per `size` bytes of the program's output."""
    found: list[bytes] = []
    with subprocess.Popen([str(part) for part in command], stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL) as process:
        assert process.stdout is not None
        while block := process.stdout.read(size):
            found.append(hashlib.sha256(block).digest())
    if process.returncode != 0 or not found:
        raise BuildError(f"a decoder ended with {process.returncode} after {len(found)} blocks")
    return found


def compare(movies: Sequence[Path], own: Path, reference: Path, say: Callable[[str], None] = print) -> bool:
    """Decodes every movie with both programs as the game does. Prints verdicts and counts only: no name, hash, frame or sound."""
    def one(movie: Path) -> tuple[bool, bool, bool, int, int]:
        ours, theirs = probe(own.with_name("ffprobe"), movie), probe(reference.with_name("ffprobe"), movie)
        frames = [hashes(video_arguments(program, movie), ours[1]) for program in (own, reference)]
        sounds = [[hashes(audio_arguments(program, movie, track), 1 << 20) for track in range(ours[2])] for program in (own, reference)]
        return ours == theirs, frames[0] == frames[1], sounds[0] == sounds[1], len(frames[0]), ours[2]

    with ThreadPoolExecutor(3) as pool:
        rows = list(pool.map(one, movies))
    for index, (header, frames, sounds, count, tracks) in enumerate(rows, 1):
        words = " ".join(f"{label} {'same' if same else 'DIFFERENT'}" for label, same in (("header", header), ("frames", frames), ("sound", sounds)))
        say(f"movie {index} of {len(rows)}: {words} ({count} frames, {tracks} sound tracks)")
    longest = movies[max(range(len(rows)), key=lambda index: rows[index][3])]
    count = max(row[3] for row in rows)
    for label, program in (("own", own), ("reference", reference)):
        started = time.monotonic()
        subprocess.run([str(part) for part in video_arguments(program, longest)], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, check=True, timeout=PROGRAM_SECONDS)
        spent = time.monotonic() - started
        say(f"longest movie, {label} program: {count} frames in {spent:.2f} s, {count / spent:.0f} frames a second")
    return all(row[0] and row[1] and row[2] for row in rows)


def main(arguments: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Build and check the project's own small LGPL FFmpeg.")
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "check", "compare", "store", "configure-line"):
        command = commands.add_parser(name)
        if name not in ("store", "configure-line"):
            command.add_argument("--root", type=Path, default=default_root(), help="working folder (default local/ffmpeg of this checkout)")
        if name in ("build", "check", "store"):
            command.add_argument("--platform", choices=(*PLATFORMS, "all"), default="all")
        if name == "build":
            command.add_argument("--jobs", type=int, choices=range(1, MAX_JOBS + 1), default=MAX_JOBS)
        if name == "compare":
            command.add_argument("--movies", type=Path, action="append", required=True, help="a folder with .bik files of the player's own game")
            command.add_argument("--reference", type=Path, default=Path("/opt/homebrew/bin/ffmpeg"))
    options = parser.parse_args(arguments)
    try:
        if options.command == "configure-line":
            for platform in PLATFORMS.values():
                for arch, line in configure_lines(platform).items():
                    print(f"{platform.name} {arch}: configure {line}")
            return 0
        if options.command == "store":
            for name in PLATFORMS if options.platform == "all" else [options.platform]:
                print(f"{name}: checked: {stored(name)[0]}")
            return 0
        root = checked_root(options.root)
        if options.command == "compare":
            movies = sorted(path for folder in options.movies for path in folder.iterdir() if path.suffix.lower() == ".bik")
            if not movies:
                raise BuildError("no .bik file in the named folders")
            same = compare(movies, root / "out" / "mac" / "ffmpeg", options.reference)
            print("COMPARE " + ("PASS" if same else "FAIL"))
            return 0 if same else 1
        names = list(PLATFORMS) if options.platform == "all" else [options.platform]
        if options.command == "build":
            build(names, root, options.jobs)
        for name in names:
            manifest = verify_output(root / "out" / name, name)
            print(f"{name}: FFmpeg {manifest['version']}, {manifest['license']}, checked: {root / 'out' / name}")
        return 0
    except (BuildError, OSError, subprocess.SubprocessError, tarfile.TarError) as error:
        print(f"FAIL {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
