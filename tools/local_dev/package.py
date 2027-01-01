"""ARC-DEV-047/ARC-DEV-048: the packaged alpha build for a player (`./arcanum package mac|win|linux`).

Builds the game (the terrain viewer project, which starts at the launcher and the original main menu without inputs) from
one commit of origin/main, never from the working tree: `git fetch origin main`, `git archive` of that commit into a fresh
temporary folder, a locked restore and build, a Godot import and a release export with the package preset (its own player
name and user folder, ad-hoc signature), then checks of the bundle and, when the game folder is found, a native smoke of
the launcher and the main menu on the exported app (macOS; the Windows build cannot start on the Mac, so it gets file checks
and is zipped). Only a build that passed every step replaces
`artifacts/packages/<platform>/` in the main checkout; the build before it is kept in `previous/`. The developer build
registry (artifacts/world-builds) and the checkout's own files are not touched. Docs: docs/workflow/packaging.md.

ARC-DEV-3379: `package mac --profiling` builds the profiling package for the owner's own measurements, never distributed:
the same commit and the same precompiled game code, exported with the debug template (so the Godot editor's remote
debugger can attach) and the get-task-allow entitlement (so Instruments needs no password), under its own app name,
bundle id and user folder, into `artifacts/packages/macos-profiling/`. The player package is not touched.
ARC-DEV-3478: no other package run rebuilds it, so a player package run (and `./arcanum daily`) ends with a WARNING and the
rebuild command when the installed profiling package holds neither the commit it packaged nor a later one.

ARC-DEV-3949: with --hold-while-playing (`./arcanum daily`) the playing mode is read right before the installed build would
be replaced; while it is on, nothing is replaced and the run ends with HELD_EXIT. ARC-DEV-4053: it is also read right before
the native smoke starts the exported app; while it is on, the app is not started and the run ends the same way.

ARC-DEV-5788: every package carries the project's own FFmpeg (ffmpeg_build.py) as a separate program with its licence texts and source archive,
from this machine's stored build. Without it, or with another build in the package, nothing is installed: a player's package never lacks the movies silently.

ARC-DEV-5808: the macOS packages are Apple Silicon only, and the player's one also comes as a compressed disk image (mac_image.py), installed
beside its .app by the same run. An image that cannot be made, checked or unmounted installs nothing.

ARC-DEV-6398: every package holds the licence texts that publishing it needs (licences.py); without one of them nothing is installed.
ARC-DEV-7039: `package linux` makes the .tar.gz for SteamOS and other x86-64 Linux systems (linux_package.py). GitHub's job linux-start runs this same
builder on Linux (linux_export.py) and starts what it made. `./arcanum daily` and `./arcanum release` take it after the two others, and a failure of it holds neither back (ARC-DEV-7041).
ARC-DEV-3472: the macOS packages also hold the app icon as Assets.car, compiled by Xcode's actool from AppIcon.icon.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass, replace
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import signal
import struct
import subprocess
import sys
import tarfile
import tempfile
from typing import Callable, Sequence
from xml.parsers.expat import ExpatError
import zipfile

try:  # imported by the launcher modules, or run as a script (python3 package.py)
    from . import ffmpeg_build, focus_guard, licences, linux_package, mac_image, pad_kit, sdk as sdk_folder, temp_folders, text_fonts
except ImportError:
    import ffmpeg_build  # type: ignore[no-redef]
    import focus_guard  # type: ignore[no-redef]
    import licences  # type: ignore[no-redef]
    import linux_package  # type: ignore[no-redef]
    import mac_image  # type: ignore[no-redef]
    import sdk as sdk_folder  # type: ignore[no-redef]
    import temp_folders  # type: ignore[no-redef]
    import pad_kit  # type: ignore[no-redef]
    import text_fonts  # type: ignore[no-redef]
try:
    from tools.hd_pack import pack_fonts
except ImportError:
    sys.path.append(str(Path(__file__).resolve().parents[2]))
    from tools.hd_pack import pack_fonts

ROOT = Path(__file__).resolve().parents[2]
# ARC-DEV-4710: the package is exported from the game client's own project; the tool project (tools/terrain-viewer/Godot, with the
# smoke and probes) references it and is never exported for the player.
PROJECT = Path("src/Arcanum.Godot")
SOLUTION = PROJECT / "Arcanum.TerrainViewer.sln"
GODOT = Path("/Applications/Godot_mono.app/Contents/MacOS/Godot")
# ARC-DEV-5808: Godot's macOS export template, of which the package takes the arm64 half.
MAC_TEMPLATE = Path.home() / "Library/Application Support/Godot/export_templates/4.7.2.stable.mono/macos.zip"
FEATURE = "steamwoven_package"
PLAYER_NAME = "Arcanum Steamwoven"
USER_FOLDER = "Arcanum Steamwoven Game"
INSTRUCTION = Path("docs/player/alpha-build.md")
STEAMOS_PAGE = Path("docs/player/steamos.md")
# ARC-DEV-3457: the one committed app icon, and the name it takes inside the extracted viewer project, where the
# package feature's config/icon names it (res:// cannot reach assets/); Godot converts it to the bundle's and the .exe's icon.
APP_ICON = Path("assets/app-icon/steamwoven-icon-1024.png")
PROJECT_ICON = "app-icon.png"
# ARC-DEV-3472: the Icon Composer document of the macOS packages (the tiles of ARC-DEV-3468); its wheel layer is APP_ICON, copied
# in at build time. actool compiles it into Assets.car, which macOS 26 and later show in the system's icon styles.
MAC_ICON = Path("assets/app-icon/AppIcon.icon")
MAC_ICON_WHEEL = "wheel.png"
MAC_ICON_MINIMUM = "13.0"  # the oldest macOS of the package; actool then adds plain pictures for the systems before 26
# The HD text fonts of the package: text_fonts.py, which the export gates use too (ARC-DEV-6587).
TEXT_FONTS, TEXT_FONT_ROOT, TEXT_FONT_TARGET, text_font_files = text_fonts.TEXT_FONTS, text_fonts.ROOT, text_fonts.TARGET, text_fonts.files
ICON_SETTING = f'config/icon.{FEATURE}="res://{PROJECT_ICON}"'
# ARC-DEV-3379: the profiling package's own app name and user folder (the same words) and the page installed beside it.
PROFILING_NAME = "Arcanum Steamwoven Profiling"
PROFILING_INSTRUCTION = Path("docs/workflow/mac-performance-monitoring.md")
# ARC-DEV-3856: a candidate build (--candidate FOLDER) keeps everything it writes out of the player's places: this user folder,
# the map cache in it too (the client reads CANDIDATE_SETTING; its default is the player's folder whatever its user folder is).
CANDIDATE_USER_FOLDER = "Arcanum Steamwoven Candidate"
CANDIDATE_SETTING = "arcanum/candidate"
CANDIDATE_READER = PROJECT / "TerrainViewerApp.cs"
CANDIDATE_NOTE = f"candidate build for a check, not the player's: its user folder is {CANDIDATE_USER_FOLDER}"
DEBUG_ENTITLEMENT = "com.apple.security.get-task-allow"
# The game's own answer to --native-smoke: a start check of the launcher and the main menu (TerrainViewerStartCheck.cs).
SMOKE_PASS = ("ARC-DEV-4710 start check launcher PASS", "ARC-DEV-4710 start check main menu PASS")
# ARC-DEV-5788: the FFmpeg folder inside the product (FfmpegLocator.PackageFolder names the same two), and the start check's line that the
# packaged programs opened an installed movie, asked of every commit whose start check has it.
MOVIE_FOLDERS = {"mac": Path("Contents/Resources/ffmpeg"), "win": Path("ffmpeg"), "linux": Path("ffmpeg")}
MOVIE_PASS = "ARC-DEV-5788 start check movie PASS"
START_CHECK = "TerrainViewerStartCheck.cs"  # in the folder of its topic, or in PROJECT itself in an older commit
RENDERER_LINE = re.compile(r"^(?:Metal|OpenGL|Vulkan|D3D)\S*.*$", re.MULTILINE)  # Godot's renderer banner, e.g. "Metal 4.0 - Forward Mobile - ..."
SMOKE_MINUTES = 10.0
IMAGE_MINUTES = 10.0  # each step of the disk image
HELD_EXIT = 119  # ARC-DEV-3949/4053: not installed because the owner was playing; no failure of the commit
DROPPED_PREFIXES = ("ARC_", "ARCANUM_", "DAT_ROOT", "LAUNCHER_SETTINGS_", "WORLD_DIAGNOSTIC_")
BOTTLES = 32  # GameFolderLocator.MaxBottles
KEPT_VARIABLES = frozenset({"ARCANUM_QUEUE_TICKET", "ARCANUM_QUEUE_KIND"})
# ARC-DEV-062: BUILD.txt's map-smoke line when the full map smoke chain did not run before this package (`./arcanum daily`
# runs it and passes its result with --map-smoke).
MAP_SMOKE_NOT_RUN = "NOT RUN (./arcanum package alone; ./arcanum daily runs the full map smoke chain first)"


@dataclass(frozen=True)
class Platform:
    key: str
    preset: str
    folder: str
    product: str  # what the export writes: the .app bundle, or the folder of the .exe
    executable: str  # inside the product
    installed: str  # what lands in artifacts/packages/<folder>: the bundle itself, or the zip of the folder
    export: str = "--export-release"
    user_folder: str = USER_FOLDER
    instruction: Path = INSTRUCTION
    profiling: bool = False
    candidate: bool = False
    image: str | None = None  # ARC-DEV-5808: the disk image installed beside the bundle

    @property
    def products(self) -> tuple[str, ...]:
        """Everything a run installs into the platform's folder beside BUILD.txt and README.md."""
        return (self.installed, *([self.image] if self.image else []))

    def export_target(self, product: Path) -> Path:
        """The path given to the export: the bundle on macOS, the .exe (beside it the .pck and data folder) on Windows, the .x86_64 on Linux."""
        return product if self.key == "mac" else product / self.executable


PLATFORMS = {
    "mac": Platform("mac", "macOS package", "macos", f"{PLAYER_NAME}.app", f"Contents/MacOS/{PLAYER_NAME}", f"{PLAYER_NAME}.app",
                    image=f"{PLAYER_NAME} macOS Apple Silicon.dmg"),
    "win": Platform("win", "Windows package", "windows", PLAYER_NAME, f"{PLAYER_NAME}.exe", f"{PLAYER_NAME} Windows x64.zip"),
}
# ARC-DEV-7039, ARC-DEV-7041: PLATFORMS is what a day must build and a release must have. A platform of EXTRAS comes after them: without it the day and the release go on.
LINUX = Platform("linux", "Linux package", "linux", PLAYER_NAME, linux_package.EXECUTABLE, f"{PLAYER_NAME} Linux x86_64.tar.gz")
EXTRAS = {"linux": LINUX}
TARGETS = {**PLATFORMS, **EXTRAS}
# Not in PLATFORMS: it is not a platform of the command (`mac --profiling` selects it), and `daily` never builds it.
PROFILING = Platform("mac", "macOS profiling", "macos-profiling", f"{PROFILING_NAME}.app", f"Contents/MacOS/{PROFILING_NAME}",
                     f"{PROFILING_NAME}.app", export="--export-debug", user_folder=PROFILING_NAME,
                     instruction=PROFILING_INSTRUCTION, profiling=True)
# The architectures whose .NET data folder each product must hold: data_*_<name>.
DATA_FOLDERS = {"mac": ("macos_arm64",), "win": ("windows_x86_64",), "linux": (linux_package.DATA_SYSTEM,)}
RUNTIME = "Microsoft.NETCore.App"
WINDOWS_ASSEMBLIES = ("Arcanum.TerrainViewer.dll", "GodotSharp.dll", "coreclr.dll", "hostfxr.dll")


class PackageError(Exception):
    pass


class PackageHeld(PackageError):
    """ARC-DEV-3949/4053: the installed build was left in place because the owner was playing."""


def owner_playing() -> str | None:
    """What the playing mode says while it is on (manual switch or running packaged game), else None."""
    if not __package__ and str(ROOT) not in sys.path:  # run as a script (`./arcanum package`)
        sys.path.insert(0, str(ROOT))
    from tools.local_dev import run_queue
    ticket = run_queue.playing_state()
    return None if ticket is None else run_queue.playing_text(ticket)


def say(message: str) -> None:
    print(f"package: {message}", flush=True)


def git(root: Path, *arguments: str) -> str:
    try:
        return subprocess.run(["git", "-C", str(root), *arguments], check=True, capture_output=True, text=True).stdout.strip()
    except (OSError, subprocess.CalledProcessError) as error:
        raise PackageError(f"git {' '.join(arguments)} failed: {getattr(error, 'stderr', '') or error}".strip()) from error


def resolve(root: Path, ref: str) -> tuple[str, str]:
    """The full commit of `ref` and its commit date (YYYY-MM-DD)."""
    commit = git(root, "rev-parse", "--verify", f"{ref}^{{commit}}")
    if not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise PackageError(f"{ref} does not name a commit")
    return commit, git(root, "show", "-s", "--format=%cs", commit)


def commit_time(root: Path, commit: str) -> str:
    """The commit's time in UTC (2026-12-28T01:02:03Z), by which the launcher tells the newer of two builds (ARC-DEV-6399)."""
    return datetime.fromtimestamp(int(git(root, "show", "-s", "--format=%ct", commit)), timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def pinned_sdk(root: Path, commit: str) -> str:
    """The SDK version the packaged commit's own global.json pins (ARC-DEV-3775: not this checkout's, which may differ)."""
    try:
        return sdk_folder.parse_version(git(root, "show", f"{commit}:global.json"), f"{commit[:10]}:global.json")
    except sdk_folder.SdkError as error:
        raise PackageError(str(error)) from error


def dotnet_root(environment: dict[str, str]) -> Path:
    """The SDK folder of a build_environment."""
    return Path(environment["DOTNET_ROOT"])


def build_environment(base: dict[str, str], commit: str, date: str, version: str, profiling: bool = False, time: str = "") -> dict[str, str]:
    """The canonical toolchain (docs/workflow/toolchain.md: the pinned SDK first, the Godot shell sentinel) and the
    commit stamp the viewer project reads as MSBuild properties (ViewerBuildInfo)."""
    sdk = sdk_folder.folder(base, version=version)
    # The owner's opt-in data, smoke and settings variables (DAT_ROOT, ARC_*, ARCANUM_* HD and data selections,
    # LAUNCHER_SETTINGS_TEST_PATH, WORLD_DIAGNOSTIC_*) must not reach the build or its smoke; the queue's own stay.
    environment = {key: value for key, value in base.items()
                   if key in KEPT_VARIABLES or not key.startswith(DROPPED_PREFIXES)}
    environment.update({"DOTNET_ROOT": str(sdk), "PATH": os.pathsep.join([str(sdk), "/usr/bin", "/bin", "/usr/sbin", "/sbin"]),
                        "__GODOT_SHELL_ENV_SET": "1", "ArcanumPackageCommit": commit, "ArcanumPackageDate": date, "ArcanumPackageTime": time})
    # MSBuild reads it as a property: the debug export of the profiling package compiles the game as the release export does
    # (Directory.Build.props, the viewer project). Never taken from the caller's shell.
    environment.pop("ArcanumProfiling", None)
    if profiling:
        environment["ArcanumProfiling"] = "true"
    return environment


def steps(platform: Platform, source: Path, product: Path, environment: dict[str, str]) -> list[tuple[str, list[str]]]:
    """The build steps: (log name, command), run in `source`."""
    dotnet = str(dotnet_root(environment) / "dotnet")
    project = str(source / PROJECT)
    target = platform.export_target(product)
    return [
        ("restore", [dotnet, "restore", str(source / SOLUTION), "--locked-mode"]),
        ("build", [dotnet, "build", str(source / SOLUTION), "--no-restore"]),
        ("import", [str(GODOT), "--headless", "--path", project, "--import"]),
        ("export", [str(GODOT), "--verbose", "--headless", "--path", project, platform.export, platform.preset, str(target)]),
    ]


def check_tools(environment: dict[str, str], version: str) -> None:
    """The canonical SDK and Godot exist before anything runs (as validate-macos.sh checks)."""
    missing = sdk_folder.problem(environment, version=version)
    if missing is not None:
        raise PackageError(missing)
    if not os.access(GODOT, os.X_OK):
        raise PackageError(f"{GODOT} is missing: Godot 4.7.2 .NET is needed (toolchain.md)")


def check_export_log(text: str, environment: dict[str, str], version: str) -> None:
    """The editor's build bridge used the pinned SDK (toolchain.md: a direct build alone does not prove it)."""
    if str(dotnet_root(environment) / "dotnet") not in text or version not in text:
        raise PackageError(f"the export did not use the pinned SDK {version} at {dotnet_root(environment)}")


def rename_project(source: Path, names: Sequence[tuple[str, str, str]], what: str) -> None:
    """Gives the build of `what` its own names: each (setting, the player's value, the new value) is rewritten in the
    extracted project.godot (not the checkout's)."""
    project = source / PROJECT / "project.godot"
    try:
        text = project.read_text(encoding="utf-8")
    except OSError as error:
        raise PackageError(f"the commit has no readable {PROJECT / 'project.godot'}") from error
    for setting, name, own in names:
        line = f'{setting}.{FEATURE}="{name}"\n'
        if text.count(line) != 1:
            raise PackageError(f"project.godot does not set {line.strip()} exactly once: the {what} package cannot take its own name")
        text = text.replace(line, f'{setting}.{FEATURE}="{own}"\n')
    project.write_text(text, encoding="utf-8")


def rename_for_profiling(source: Path) -> None:
    """The profiling package's own app name and user folder: both presets share the package feature, so the game behaves as the
    player's; only these two settings differ."""
    rename_project(source, (("config/name", PLAYER_NAME, PROFILING_NAME), ("config/custom_user_dir_name", USER_FOLDER, PROFILING_NAME)),
                   "profiling")


def mark_candidate(source: Path, user_folder: str) -> None:
    """The candidate's own user folder, and the setting that keeps the client's map cache in it. A commit whose client does not
    read the setting would write into the player's folder, so it is refused."""
    rename_project(source, (("config/custom_user_dir_name", USER_FOLDER, user_folder),), "candidate")
    reader = source / CANDIDATE_READER
    if not reader.is_file() or f'"{CANDIDATE_SETTING}"' not in reader.read_text(encoding="utf-8"):
        raise PackageError("this commit's client does not know a candidate build: it would keep its map cache in the player's folder")
    section, key = CANDIDATE_SETTING.split("/")
    with (source / PROJECT / "project.godot").open("a", encoding="utf-8") as project:
        project.write(f"\n[{section}]\n\n{key}=true\n")


def place_app_icon(source: Path) -> None:
    """The commit's app icon, copied into the extracted viewer project (never into the checkout). A commit whose
    project.godot names no package icon is older than it and keeps Godot's."""
    project = source / PROJECT / "project.godot"
    if not project.is_file() or ICON_SETTING not in project.read_text(encoding="utf-8").splitlines():
        return
    icon = source / APP_ICON
    if not icon.is_file():
        raise PackageError(f"project.godot names the app icon, but the commit has no {APP_ICON}")
    shutil.copyfile(icon, source / PROJECT / PROJECT_ICON)


def find_actool(source: Path, environment: dict[str, str], logs: Path, runner: Runner) -> bool:
    """ARC-DEV-3472, before the long build: whether the commit has the macOS icon document, and then that Xcode's actool is there."""
    if not (source / MAC_ICON).is_dir():
        say(f"note: the commit has no {MAC_ICON} (older than ARC-DEV-3472): the app has only Godot's .icns")
        return False
    try:
        step("find-actool", ["/usr/bin/xcrun", "--find", "actool"], source, environment, logs, runner)
    except PackageError as error:
        raise PackageError(f"actool is missing: the macOS icon needs Xcode 26 or later, chosen with xcode-select (packaging.md)\n{error}") from error
    return True


def add_mac_icon(product: Path, source: Path, work: Path, environment: dict[str, str], logs: Path, runner: Runner) -> None:
    """ARC-DEV-3472: Assets.car and its name in Info.plist, before the app is signed. Godot's .icns and its key stay."""
    icon, compiled = work / "icon" / MAC_ICON.name, work / "icon" / "compiled"
    try:
        shutil.copytree(source / MAC_ICON, icon)
        shutil.copyfile(source / APP_ICON, icon / "Assets" / MAC_ICON_WHEEL)
        compiled.mkdir()
        text = step("actool", ["/usr/bin/xcrun", "actool", str(icon), "--compile", str(compiled), "--app-icon", MAC_ICON.stem,
                               "--output-partial-info-plist", str(work / "icon" / "partial.plist"), "--platform", "macosx",
                               "--target-device", "mac", "--minimum-deployment-target", MAC_ICON_MINIMUM, "--errors", "--warnings",
                               "--output-format", "human-readable-text"], source, environment, logs, runner, IMAGE_MINUTES)
        assets = compiled / "Assets.car"
        if not assets.is_file():
            raise PackageError("\n".join(["actool made no Assets.car: the macOS icon needs Xcode 26 or later", *text.splitlines()[-20:]]))
        shutil.copyfile(assets, product / "Contents" / "Resources" / assets.name)
        plist = product / "Contents" / "Info.plist"
        values = plistlib.loads(plist.read_bytes())
        if not values.get("CFBundleIconFile"):
            raise PackageError("the export's Info.plist names no .icns (CFBundleIconFile), the icon of the older systems")
        values["CFBundleIconName"] = MAC_ICON.stem
        plist.write_bytes(plistlib.dumps(values, sort_keys=False))
    except (OSError, plistlib.InvalidFileException, ExpatError) as error:
        raise PackageError(f"no macOS icon: {error}") from error


def place_text_font(source: Path) -> None:
    """The commit's HD text fonts and their OFL licences, copied into the extracted viewer project (text_fonts.place)."""
    try:
        text_fonts.place(source, PROJECT)
    except text_fonts.TextFontError as error:
        raise PackageError(str(error)) from error


def place_pad_kit(source: Path) -> None:
    """The commit's kit of the gamepad interface, copied into the extracted viewer project (pad_kit.place)."""
    try:
        pad_kit.place(source, PROJECT)
    except pad_kit.PadKitError as error:
        raise PackageError(str(error)) from error


def refuse_restricted_fonts(folder: Path) -> None:
    """ARC-UI-6531: no file of the folder is one of the fonts that may not be passed on (tools/hd_pack/restricted_fonts.json), whatever its name."""
    found = pack_fonts.carried(folder, sorted(path.relative_to(folder) for path in folder.rglob("*")))
    if found:
        raise PackageError(f"{found[0]} is a font that may not be passed on: it belongs only to the player's local HD pack")


def use_arm_template(platform: Platform, source: Path, work: Path) -> None:
    """ARC-DEV-5808: names the arm64 half of Godot's template in the extracted preset. A commit from before the Apple Silicon package
    has a universal preset and is refused: its own builder makes that package."""
    presets = source / PROJECT / "export_presets.cfg"
    text = presets.read_text(encoding="utf-8") if presets.is_file() else ""
    start = text.find(f'name="{platform.preset}"\n')
    end = text.find("\n[preset.", text.find(".options]", start) + 1) if start >= 0 else -1
    section = text[start:end if end >= 0 else len(text)] if start >= 0 else ""
    kind = "debug" if platform.profiling else "release"
    line = f'custom_template/{kind}=""\n'
    if 'binary_format/architecture="arm64"\n' not in section or section.count(line) != 1:
        raise PackageError(f"this commit's preset {platform.preset!r} is not for Apple Silicon only: it is older than ARC-DEV-5808; "
                           "build it with its own ./arcanum in a worktree of it")
    template = work / "template" / "macos.zip"
    template.parent.mkdir()
    try:
        mac_image.arm_template(MAC_TEMPLATE, template, kind, work / "template")
    except mac_image.ImageError as error:
        raise PackageError(str(error)) from error
    changed = section.replace(line, f'custom_template/{kind}="{template}"\n')
    presets.write_text(text.replace(section, changed), encoding="utf-8")


def renderer_line(text: str) -> str | None:
    """The first renderer banner line of a game log (None: no line)."""
    match = RENDERER_LINE.search(text)
    return match.group(0).strip() if match else None


def check_renderer(text: str) -> str:
    """ARC-DEV-3345: the macOS game runs on Metal, Forward Mobile; a silent fallback to OpenGL would void the Metal A/B."""
    line = renderer_line(text)
    if line is None:
        raise PackageError("the smoke log has no renderer line (expected 'Metal ... - Forward Mobile')")
    if not line.startswith("Metal") or "Forward Mobile" not in line:
        raise PackageError(f"the app did not run on Metal Forward Mobile: renderer line {line!r}")
    return line


def movie_programs(key: str) -> Path:
    """This machine's stored FFmpeg of the platform, built when it is missing. A failure fails the package."""
    try:
        return ffmpeg_build.stored(key, say)[0]
    except (ffmpeg_build.BuildError, OSError, subprocess.SubprocessError, tarfile.TarError) as error:
        raise PackageError(f"no FFmpeg for the {key} package, which would play no movie: {error}") from error


def check_movie_programs(platform: Platform, product: Path) -> list[str]:
    """The FFmpeg inside the product is whole and the build this commit pins; its version, configure lines and SHA-256 for BUILD.txt."""
    try:
        manifest = ffmpeg_build.verify_output(product / MOVIE_FOLDERS[platform.key], platform.key)
    except (ffmpeg_build.BuildError, OSError) as error:
        raise PackageError(f"the package's FFmpeg is missing or another build: {error}") from error
    return [f"ffmpeg {manifest['version']} ({manifest['license']}) in {MOVIE_FOLDERS[platform.key]}",
            *(f"ffmpeg configure {arch}: {line}" for arch, line in manifest["configure"].items()),
            *(f"ffmpeg sha256 {name} {manifest['files'][name]['sha256']}" for name in (*manifest["programs"], manifest["source"]["name"]))]


def checks_movie(source: Path) -> bool:
    """Whether the commit's start check opens a movie with the packaged programs (an older commit's does not)."""
    return any(MOVIE_PASS in check.read_text(encoding="utf-8") for check in (source / PROJECT).rglob(START_CHECK))


def check_smoke_log(text: str, commit: str, user_folder: str = USER_FOLDER, movie: bool = False) -> None:
    """The exported app started as the packaged build of `commit`, in its own user folder, and passed the menu (and, with `movie`, opened
    an installed movie with the packaged programs)."""
    marker = f"ARC-DEV-047 build {PLAYER_NAME} alpha · main {commit[:10]}"
    if marker not in text:
        raise PackageError(f"the app did not report itself as the package of {commit[:10]}")
    line = next(line for line in text.splitlines() if marker in line)
    folder = line.split(" user=", 1)[1].rstrip("/\\") if " user=" in line else ""
    if Path(folder).name != user_folder:
        raise PackageError(f"the app's user folder is {folder!r}, not its own {user_folder!r}")
    for needed in (*SMOKE_PASS, *([MOVIE_PASS] if movie else [])):
        if needed not in text:
            raise PackageError(f"the native smoke did not print {needed!r}")


def check_windows(product: Path) -> None:
    """The Windows export, which cannot start on the Mac, by its files: an x86-64 GUI executable carrying the player name in
    its version resource, the .pck of the package feature beside it and the .NET data folder with the game's assemblies."""
    executable = product / f"{PLAYER_NAME}.exe"
    try:
        head = executable.read_bytes()
    except OSError as error:
        raise PackageError(f"the export has no {executable.name}") from error
    offset = struct.unpack_from("<I", head, 0x3C)[0] if len(head) >= 0x40 and head[:2] == b"MZ" else -1
    if offset < 0 or len(head) < offset + 24 + 70 or head[offset:offset + 4] != b"PE\0\0":
        raise PackageError(f"{executable.name} is not a Windows executable")
    machine = struct.unpack_from("<H", head, offset + 4)[0]
    magic, subsystem = struct.unpack_from("<H", head, offset + 24)[0], struct.unpack_from("<H", head, offset + 24 + 68)[0]
    if machine != 0x8664 or magic != 0x20B or subsystem != 2:
        raise PackageError(f"{executable.name} is not an x86-64 GUI executable (machine {machine:#x}, subsystem {subsystem})")
    # The ProductName entry of the version resource: the key, its terminator and up to one padding word, then the value.
    version = head.find("VS_VERSION_INFO".encode("utf-16-le"))
    entry = re.escape("ProductName".encode("utf-16-le")) + b"\0\0(?:\0\0)?" + re.escape(PLAYER_NAME.encode("utf-16-le")) + b"\0\0"
    if version < 0 or not re.search(entry, head[version:version + 4096]):
        raise PackageError(f"{executable.name} does not carry the product name {PLAYER_NAME!r} (modify_resources)")
    pck = product / f"{PLAYER_NAME}.pck"
    pack = pck.read_bytes() if pck.is_file() else b""
    if pack[:4] != b"GDPC":
        raise PackageError(f"the export has no Godot pack {pck.name}")
    if FEATURE.encode() not in pack:
        raise PackageError(f"{pck.name} was not exported with the feature {FEATURE}")
    data = [path for path in product.glob("data_*_windows_x86_64") if path.is_dir()]
    if len(data) != 1:
        raise PackageError(f"the export has {len(data)} .NET data folders, not one data_*_windows_x86_64")
    missing = [name for name in WINDOWS_ASSEMBLIES if not any(data[0].rglob(name))]
    if missing:
        raise PackageError(f"{data[0].name} lacks {', '.join(missing)}")


def linux_readme(source: Path, platform: Platform) -> str:
    """The README.txt of the Linux archive, and that the commit has the Linux preset, both before the long build."""
    presets = source / PROJECT / "export_presets.cfg"
    if not presets.is_file() or f'name="{platform.preset}"' not in presets.read_text(encoding="utf-8"):
        raise PackageError(f"this commit has no export preset {platform.preset!r}: it is older than ARC-DEV-7039")
    if not (source / linux_package.INSTALLER_SOURCE).is_file():
        raise PackageError(f"this commit has no {linux_package.INSTALLER_SOURCE}: it is older than ARC-DEV-7041")
    try:
        return linux_package.readme((source / platform.instruction).read_text(encoding="utf-8"))
    except (mac_image.ImageError, OSError) as error:
        raise PackageError(str(error)) from error


def check_linux(product: Path) -> None:
    try:
        linux_package.check_export(product, FEATURE.encode())
    except (linux_package.LinuxError, OSError) as error:
        raise PackageError(str(error)) from error


def add_installer(source: Path, product: Path) -> None:
    try:
        linux_package.add_installer(source, product)
    except (linux_package.LinuxError, OSError) as error:
        raise PackageError(str(error)) from error


def check_native(product: Path) -> str:
    try:
        return linux_package.check_native(product)
    except (linux_package.LinuxError, OSError) as error:
        raise PackageError(str(error)) from error


def check_runtime(platform: Platform, product: Path, version: str) -> str:
    """ARC-DEV-3856: the .NET runtime inside the export, for BUILD.txt. Every architecture's data folder holds the same runtime, of the
    major version of the pinned SDK `version`, and every file its own deps.json lists, so a build that cannot start here
    (Windows) is known to carry a complete runtime."""
    found: dict[str, str] = {}
    for name in DATA_FOLDERS[platform.key]:
        folders = [path for path in product.rglob(f"data_*_{name}") if path.is_dir()]
        if len(folders) != 1:
            raise PackageError(f"the export has {len(folders)} .NET data folders data_*_{name}, not one")
        data = folders[0]
        try:
            options = json.loads((data / "Arcanum.TerrainViewer.runtimeconfig.json").read_text(encoding="utf-8"))["runtimeOptions"]
            runtime = [row["version"] for row in options["includedFrameworks"] if row["name"] == RUNTIME]
            targets = json.loads((data / "Arcanum.TerrainViewer.deps.json").read_text(encoding="utf-8"))["targets"]
            packs = {library.split("/", 1)[1]: rows for target in targets.values() for library, rows in target.items()
                     if library.startswith(f"runtimepack.{RUNTIME}.Runtime.")}
            files = [Path(file).name for target in targets.values() for rows in target.values()
                     for kind in ("runtime", "native") for file in rows.get(kind, {})]
        except (OSError, ValueError, KeyError, IndexError, TypeError, AttributeError) as error:
            raise PackageError(f"{data.name} does not say which .NET runtime it holds: {error!r}") from error
        if len(runtime) != 1 or list(packs) != runtime or not packs[runtime[0]].get("native"):
            raise PackageError(f"{data.name} is not self-contained: runtime {runtime}, runtime pack {list(packs)}")
        missing = sorted({file for file in files if not (data / file).is_file()})
        if missing:
            raise PackageError(f"{data.name} lacks {len(missing)} files of its deps.json: {', '.join(missing[:5])}")
        found[name] = runtime[0]
    versions = set(found.values())
    if len(versions) != 1 or next(iter(versions)).split(".")[0] != version.split(".")[0]:
        raise PackageError(f"the export holds .NET {found}, not one runtime of the pinned SDK {version}")
    return f"runtime .NET {next(iter(versions))} ({', '.join(found)})"


def check_apple_silicon(product: Path, architectures: str) -> None:
    """ARC-DEV-5808: the app says arm64 to `lipo -archs`, and no file in it holds code of another processor."""
    if architectures.split() != ["arm64"]:
        raise PackageError(f"the app is not Apple Silicon only: lipo -archs says {architectures.strip()!r}")
    try:
        mac_image.check_arm64(product)
    except (mac_image.ImageError, OSError) as error:
        raise PackageError(str(error)) from error


def image_readme(instruction: Path) -> str:
    try:
        return mac_image.readme(instruction.read_text(encoding="utf-8"))
    except (mac_image.ImageError, OSError) as error:
        raise PackageError(str(error)) from error


def disk_image(platform: Platform, product: Path, text: str, work: Path, source: Path, environment: dict[str, str], logs: Path,
               runner: Runner) -> Path:
    """ARC-DEV-5808: the checked disk image of the finished app, in the temporary folder. A failure installs nothing."""
    assert platform.image is not None
    image = product.parent / platform.image

    def run(name: str, command: list[str]) -> str:
        return step(name, command, source, environment, logs, runner, IMAGE_MINUTES)
    try:
        mac_image.make(product, text, image, work / "image", run)
        mac_image.check(image, product, text, work / "mount", run)
    except (mac_image.ImageError, OSError) as error:
        raise PackageError(f"no disk image: {error}") from error
    return image


def add_licences(platform: Platform, product: Path, source: Path, work: Path, environment: dict[str, str], logs: Path, runner: Runner) -> None:
    """ARC-DEV-6398: the licence texts inside the product, before it is signed or zipped."""
    data = next(path for path in product.rglob(f"data_*_{DATA_FOLDERS[platform.key][0]}") if path.is_dir())  # check_runtime found exactly one
    fonts = tuple((path, name) for path, name in text_font_files() if name.endswith("-OFL.txt"))
    try:
        licences.write(product, platform.key, data, source, GODOT, work, environment, fonts,
                       lambda name, command: step(name, command, source, environment, logs, runner, IMAGE_MINUTES))
    except licences.LicenceError as error:
        raise PackageError(str(error)) from error


def zip_folder(folder: Path, archive: Path) -> None:
    """The folder as one zip (its name the zip's top folder), the file a player copies to the Windows PC."""
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as handle:
        for path in sorted(folder.rglob("*")):
            handle.write(path, Path(folder.name) / path.relative_to(folder))


def linux_archive(product: Path, archive: Path, commit: str, build: str, stamp: str) -> None:
    """ARC-DEV-7039: the finished folder with its BUILD.txt and README.txt, checked as a published package is, as one .tar.gz."""
    if not __package__ and str(ROOT) not in sys.path:  # run as a script (`./arcanum package`)
        sys.path.insert(0, str(ROOT))
    from tools.local_dev import release_check
    try:
        (product / "BUILD.txt").write_text(build, encoding="utf-8")
        linux_package.check_installer(product)
        found = release_check.check_product(product, "linux", commit, release_check.Identity.of_this_machine(ROOT))
        if found:
            raise PackageError("the package may not be passed on: " + "; ".join(found[:5]))
        linux_package.write_archive(product, archive, int(datetime.strptime(stamp, "%Y-%m-%dT%H:%M:%S%z").timestamp()))
    except (linux_package.LinuxError, OSError) as error:
        raise PackageError(f"no Linux archive: {error}") from error


Runner = Callable[[Sequence[str], Path, dict[str, str], Path, float | None], int]


def run_logged(command: Sequence[str], cwd: Path, environment: dict[str, str], log: Path, minutes: float | None) -> int:
    with log.open("wb") as handle:
        try:
            return subprocess.run(list(command), cwd=cwd, env=environment, stdout=handle, stderr=subprocess.STDOUT,
                                  timeout=None if minutes is None else minutes * 60).returncode
        except subprocess.TimeoutExpired:
            handle.write(f"\npackage: stopped after {minutes:g} minutes\n".encode())
            return 124
        except OSError as error:
            handle.write(f"package: could not start {command[0]}: {error}\n".encode())
            return 127


def step(name: str, command: Sequence[str], cwd: Path, environment: dict[str, str], logs: Path, runner: Runner,
         minutes: float | None = None) -> str:
    say(f"step {name}")
    log = logs / f"{name}.log"
    code = runner(command, cwd, environment, log, minutes)
    if code != 0:
        tail = log.read_text(encoding="utf-8", errors="replace").splitlines()[-20:] if log.is_file() else []
        raise PackageError("\n".join([f"step {name} FAILED exit={code} log={log}", *tail]))
    return log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""


def extract(root: Path, commit: str, source: Path) -> None:
    """The commit's tracked files only (git archive), so nothing untracked or uncommitted can enter a package."""
    source.mkdir(parents=True)
    try:
        archive = subprocess.Popen(["git", "-C", str(root), "archive", "--format=tar", commit], stdout=subprocess.PIPE)
        unpack = subprocess.run(["tar", "-x", "-f", "-", "-C", str(source)], stdin=archive.stdout)
    except OSError as error:
        raise PackageError(f"could not extract {commit[:10]}: {error}") from error
    assert archive.stdout is not None
    archive.stdout.close()
    if archive.wait() != 0 or unpack.returncode != 0:
        raise PackageError(f"could not extract {commit[:10]}")


def game_folder() -> Path | None:
    """A folder the smoke's first start detects (GameFolderLocator's macOS candidates: the fixed folders, then the GOG
    folders in CrossOver bottles), or None to skip the smoke."""
    bottles = Path.home() / "Library" / "Application Support" / "CrossOver" / "Bottles"
    crossover = [bottle / "drive_c" / Path(*folder) for bottle in (sorted(bottles.iterdir())[:BOTTLES] if bottles.is_dir() else [])
                 for folder in (("GOG Games", "Arcanum"), ("Program Files (x86)", "GOG Galaxy", "Games", "Arcanum"))]
    for candidate in (Path("/Applications/Arcanum"), Path.home() / "Applications" / "Arcanum", *crossover):
        if (candidate / "modules" / "Arcanum.dat").is_file():
            return candidate
    return None


def remove(path: Path) -> None:
    if path.is_dir() and not path.is_symlink():
        shutil.rmtree(path)
    else:
        path.unlink()


def build_text(commit: str, date: str, product: str, smoke: str, map_smoke: str, notes: Sequence[str]) -> str:
    """The content of BUILD.txt."""
    return f"commit {commit}\ndate {date}\nproduct {product}\nsmoke {smoke}\nmap-smoke {map_smoke}\n" + "".join(f"{note}\n" for note in notes)


def install(built: Path | Sequence[Path], destination: Path, commit: str, date: str, smoke: str, instruction: Path,
            map_smoke: str = MAP_SMOKE_NOT_RUN, notes: Sequence[str] = (),
            held: Callable[[], str | None] | None = None) -> Path:
    """Replace destination/<product> (a bundle or a zip, and with several paths what belongs to the first) by `built`; the build it replaces moves to destination/previous/ with its BUILD.txt and
    README.md. The new build is first moved next to its place (the copy across volumes, the step that can fail on a full
    disk), so the current build is rotated only once the new one is complete on the same volume. `held` (ARC-DEV-3949) is asked
    after that copy, right before the rotation: when it gives a reason, nothing is replaced and PackageHeld is raised."""
    destination.mkdir(parents=True, exist_ok=True)
    products = [built] if isinstance(built, Path) else list(built)
    incoming = [destination / f".incoming-{product.name}" for product in products]
    try:
        for product, place in zip(products, incoming):
            if place.exists():
                remove(place)
            shutil.move(str(product), str(place))
        reason = held() if held is not None else None
        if reason is not None:
            raise PackageHeld(f"not installed into {destination}: the owner is playing ({reason}); the installed build stays")
    except BaseException:  # a full disk, a stop or a hold: no part of the new build stays
        for place in incoming:
            if place.exists():
                remove(place)
        raise
    old = [destination / product.name for product in products if (destination / product.name).exists()]
    if old:
        previous = destination / "previous"
        if previous.exists():
            shutil.rmtree(previous)
        previous.mkdir()
        for current in (*old, destination / "BUILD.txt", destination / "README.md"):
            if current.exists():
                current.rename(previous / current.name)
    for product, place in zip(products, incoming):
        place.rename(destination / product.name)
    (destination / "BUILD.txt").write_text(build_text(commit, date, products[0].name, smoke, map_smoke, notes), encoding="utf-8")
    if instruction.is_file():
        shutil.copyfile(instruction, destination / "README.md")
    return destination / products[0].name


def package(platform: Platform, *, root: Path, output: Path, ref: str, fetch: bool, smoke: bool, keep_work: bool,
            runner: Runner = run_logged, base: dict[str, str] | None = None, map_smoke: str = MAP_SMOKE_NOT_RUN,
            hold_while_playing: bool = False) -> Path:
    if not map_smoke.strip() or any(character in map_smoke for character in "\r\n"):
        raise PackageError("--map-smoke takes one line of text")
    if fetch:
        say("fetch origin main")
        git(root, "fetch", "origin", "main")
    commit, date = resolve(root, ref)
    say(f"commit {commit} ({date}) from {ref}")
    version = pinned_sdk(root, commit)
    environment = build_environment(dict(os.environ if base is None else base), commit, date, version, platform.profiling, commit_time(root, commit))
    if runner is run_logged:
        check_tools(environment, version)
    output.mkdir(parents=True, exist_ok=True)
    logs = output / "logs" / platform.folder
    if logs.exists():
        shutil.rmtree(logs)
    logs.mkdir(parents=True)
    # Resolved: on macOS the temporary folder is under the /var -> /private/var link, and a locked restore given the link path
    # compares the referenced projects' lock entries by their resolved paths and refuses (NU1004 "Current dependencies: None").
    work = Path(tempfile.mkdtemp(prefix="arcanum-package-")).resolve()
    say(f"work {work} logs {logs}")
    try:
        environment = dict(environment)
        (work / "tmp").mkdir()
        temp_folders.isolate(environment, work / "tmp")  # ARC-DEV-6415: the .NET SDK leaves empty folders there, also in Godot's own build
        source = work / "source"
        extract(root, commit, source)
        if platform.profiling:
            # A commit from before the profiling package has no preset for it, and its debug export would be unoptimized.
            presets = source / PROJECT / "export_presets.cfg"
            if not presets.is_file() or f'name="{platform.preset}"' not in presets.read_text(encoding="utf-8"):
                raise PackageError(f"{commit[:10]} has no export preset {platform.preset!r}: it is older than the profiling package")
            rename_for_profiling(source)
        if platform.candidate:
            mark_candidate(source, platform.user_folder)
        if platform.key == "mac":
            use_arm_template(platform, source, work)
        linux_text = linux_readme(source, platform) if platform.key == "linux" else ""
        image_text = image_readme(source / platform.instruction) if platform.image else ""  # before the long build
        place_app_icon(source)
        mac_icon = platform.key == "mac" and find_actool(source, environment, logs, runner)
        place_text_font(source)
        place_pad_kit(source)
        refuse_restricted_fonts(source)  # what the export packs into the .pck comes from here
        programs = movie_programs(platform.key)  # before the build too
        product = work / "out" / platform.product
        platform.export_target(product).parent.mkdir(parents=True)  # Godot refuses a Windows export path whose folder is missing
        for name, command in steps(platform, source, product, environment):
            text = step(name, command, source, environment, logs, runner)
            if name == "export":
                check_export_log(text, environment, version)
        executable = product / platform.executable
        if platform.key == "win":
            check_windows(product)
        elif platform.key == "linux":
            check_linux(product)
        elif not os.access(executable, os.X_OK):
            raise PackageError(f"the export has no executable {platform.executable}")
        runtime = check_runtime(platform, product, version)
        say(runtime)
        shutil.copytree(programs, product / MOVIE_FOLDERS[platform.key])
        add_licences(platform, product, source, work, environment, logs, runner)
        refuse_restricted_fonts(product)
        if mac_icon:
            add_mac_icon(product, source, work, environment, logs, runner)
        if platform.key == "mac":
            # The added folder is sealed as Godot sealed the .NET folder beside it: the same ad-hoc signature, name and entitlements.
            step("codesign-app", ["/usr/bin/codesign", "--force", "--sign", "-", "--preserve-metadata=identifier,entitlements,flags,runtime", str(product)],
                 source, environment, logs, runner)
        movies = check_movie_programs(platform, product)
        say(movies[0])
        if platform.key == "mac":
            step("codesign-verify", ["/usr/bin/codesign", "--verify", "--deep", "--strict", "--verbose=2", str(product)],
                 source, environment, logs, runner)
            details = step("codesign-details", ["/usr/bin/codesign", "-d", "--verbose=2", str(product)], source, environment, logs, runner)
            if "Signature=adhoc" not in details:
                raise PackageError("the bundle is not ad-hoc signed")
            if platform.profiling:
                entitlements = step("codesign-entitlements", ["/usr/bin/codesign", "-d", "--entitlements", "-", "--xml", str(product)],
                                    source, environment, logs, runner)
                if not re.search(f"<key>{re.escape(DEBUG_ENTITLEMENT)}</key>\\s*<true/>", entitlements):
                    raise PackageError(f"the bundle lacks the entitlement {DEBUG_ENTITLEMENT}")
            check_apple_silicon(product, step("lipo", ["/usr/bin/lipo", "-archs", str(executable)], source, environment, logs, runner))
        native = ""
        if platform.key == "linux":
            native = check_native(product)
            say(native)
            (product / "README.txt").write_text(linux_text, encoding="ascii")
            add_installer(source, product)
        folder = game_folder() if smoke and platform.key == "mac" else None
        if platform.key == "win":
            smoked = "NOT RUN (a Windows build cannot start on the Mac: file checks only)"
            say(f"smoke {smoked}")
        elif platform.key == "linux":
            smoked = "NOT RUN (file checks only; the job linux-start of .github/workflows/daily.yml builds and starts a commit's package)"
            say(f"smoke {smoked}")
        elif folder is None:
            smoked = "SKIPPED (" + ("--no-smoke" if not smoke else "no game in /Applications/Arcanum, ~/Applications/Arcanum or a CrossOver bottle") + ")"
            say(f"smoke {smoked}")
        else:
            # An automated run keeps its settings and saves in an isolated folder (ViewerStoragePaths); the launcher file is
            # a fresh one, so the launcher detects the game folder as a player's first start would.
            smoke_environment = dict(environment, LAUNCHER_SETTINGS_TEST_PATH=str(work / "launcher.cfg"))
            # ARC-DEV-4053: the build before it may have taken minutes; the app is not started beside a game of the owner.
            reason = owner_playing() if hold_while_playing else None
            if reason is not None:
                raise PackageHeld(f"the native smoke did not start the exported app: the owner is playing ({reason}); nothing "
                                  f"is installed into {output / platform.folder}")
            # ARC-DEV-4491: the exported app opens a real window too, so it gets the focus guard like every smoke window.
            if smoke_environment.get("ARCANUM_TAKE_FOCUS") != "1" and focus_guard.supported():
                library, why = focus_guard.build(work / "focus-guard" / focus_guard.LIBRARY)
                if library is None:
                    say(f"note: {why}; the native smoke window may take the focus")
                else:
                    smoke_environment[focus_guard.INSERT] = str(library)
            # ARC-DEV-2285: the smoke's own engine log, so it does not rotate the player's godot.log in the user folder.
            text = step("smoke-menu", [str(executable), "--log-file", str(work / "smoke-godot.log"), "--", "--native-smoke"], source, smoke_environment, logs, runner, SMOKE_MINUTES)
            check_smoke_log(text, commit, platform.user_folder, checks_movie(source))
            say(f"renderer {check_renderer(text)}")
            smoked = f"PASS (launcher and main menu, own user folder {platform.user_folder})"
            say(f"smoke {smoked}")
        more = [*([native] if native else []), *([CANDIDATE_NOTE] if platform.candidate else [])]
        if platform.installed != platform.product:
            say(f"zip {platform.installed}")
            built = product.parent / platform.installed
            if platform.key == "linux":
                linux_archive(product, built, commit, build_text(commit, date, platform.installed, smoked, map_smoke, [runtime, *movies, *more]),
                              commit_time(root, commit))
            else:
                zip_folder(product, built)
            product = built
        products = [product]
        if platform.image:
            products.append(disk_image(platform, product, image_text, work, source, environment, logs, runner))
            movies = [f"image {platform.image} ({mac_image.FORMAT}, {products[1].stat().st_size / 1e6:.0f} MB)", *movies]
            say(movies[0])
        try:
            notes = [runtime, *movies, *more]
            notes += (["profiling debug export with get-task-allow: for this Mac's own measurements, never distributed"]
                     if platform.profiling else [])
            installed = install(products, output / platform.folder, commit, date, smoked, source / platform.instruction, map_smoke, notes,
                                owner_playing if hold_while_playing else None)
        except OSError as error:
            raise PackageError(f"could not install into {output / platform.folder}: {error}") from error
        say(f"PASS {installed} (main {commit[:10]}, {date}, smoke {smoked.split(' (', 1)[0]})")
        return installed
    finally:
        mounted = [place for place in (work / "image" / "mount", work / "mount") if os.path.ismount(place)]
        if keep_work:
            say(f"work kept at {work}")
        elif mounted:  # nothing is deleted under a mounted volume
            say(f"WARNING a disk image is still mounted at {mounted[0]}: unmount it with `hdiutil detach`, then remove {work}")
        else:
            shutil.rmtree(work, ignore_errors=True)


def main_checkout(root: Path = ROOT) -> Path:
    return Path(git(root, "rev-parse", "--path-format=absolute", "--git-common-dir")).parent


def candidate_output(folder: Path, root: Path) -> Path:
    """The folder a candidate build is installed into: a caller's own, never the main checkout's artifacts or local data, a user folder of
    the game or the launcher, nor a folder inside or around one of them."""
    output = folder.expanduser().resolve()
    support = Path.home() / "Library" / "Application Support"
    for place in (root / "artifacts", root / "local", support / USER_FOLDER, support / PLAYER_NAME, support / PROFILING_NAME):
        kept = place.resolve()
        same = kept.exists() and any(path.exists() and path.samefile(kept) for path in (output, *output.parents))  # another letter case too
        if same or output == kept or kept in output.parents or output in kept.parents:
            raise PackageError(f"--candidate {output} is, holds or is inside {kept}; name a scratch folder")
    return output


def built_commit(folder: Path) -> str | None:
    """The commit in a package folder's BUILD.txt, or None when there is no readable one."""
    try:
        text = (folder / "BUILD.txt").read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError):
        return None
    found = re.search(r"^commit ([0-9a-f]{40})$", text, re.MULTILINE)
    return found.group(1) if found else None


def stale_profiling(root: Path, output: Path, commit: str) -> str | None:
    """ARC-DEV-3478: what a package run of `commit` says when the installed profiling package holds neither that commit
    nor a later one that contains it; None when it does, or when none is installed."""
    folder = output / PROFILING.folder
    if not (folder / PROFILING.installed).is_dir():
        return None
    held = built_commit(folder)
    if held == commit:
        return None
    if held is not None:
        try:
            git(root, "merge-base", "--is-ancestor", commit, held)
            return None  # it is newer than the packaged commit
        except PackageError:
            pass  # older, another branch's, or a commit this repository no longer has
    return (f"WARNING the profiling package is out of date: it holds {f'main {held[:10]}' if held else 'an unknown commit'}, "
            f"not the packaged {commit[:10]}; before measuring rebuild it: ./arcanum package mac --profiling")


def stale_profiling_after(checkout: Path, platform: Platform) -> str | None:
    """`stale_profiling` after a player package run from `checkout`, for the commit that run installed (its BUILD.txt)."""
    try:
        root = main_checkout(checkout)
        output = root / "artifacts" / "packages"
        commit = built_commit(output / platform.folder)
        return stale_profiling(root, output, commit) if commit else None
    except (OSError, PackageError):  # a note only: it never turns an installed package into a failed run
        return None


PROFILING_HELP = ("mac only (ARC-DEV-3379): the profiling package for Instruments and the Godot remote debugger, a debug export "
                  "with get-task-allow under its own name and user folder, into packages/macos-profiling; never distribute it")


CANDIDATE_HELP = ("ARC-DEV-3856: a build for a check: everything goes into this scratch folder, never into artifacts/, and the app uses its own user "
                  f"folder '{CANDIDATE_USER_FOLDER}'; holds while the owner plays")


def parser() -> argparse.ArgumentParser:
    result = argparse.ArgumentParser(prog="package", description="Build the packaged alpha from a commit of origin/main.")
    result.add_argument("platform", choices=sorted(TARGETS))
    result.add_argument("--profiling", action="store_true", help=PROFILING_HELP)
    result.add_argument("--ref", default="origin/main", help="the commit to package (default origin/main, after a fetch)")
    result.add_argument("--no-fetch", action="store_true", help="do not fetch origin main first")
    result.add_argument("--no-smoke", action="store_true", help="skip the launcher and main menu smoke on the exported app")
    result.add_argument("--keep-work", action="store_true", help="keep the temporary source and export folder")
    result.add_argument("--output", type=Path, help="default: artifacts/packages in the main checkout")
    result.add_argument("--candidate", type=Path, metavar="FOLDER", help=CANDIDATE_HELP)
    result.add_argument("--map-smoke", default=MAP_SMOKE_NOT_RUN, metavar="TEXT",
                        help="the full map smoke chain's result for BUILD.txt's map-smoke line (ARC-DEV-062: ./arcanum daily)")
    result.add_argument("--hold-while-playing", action="store_true", help="replace nothing while the owner plays, and exit "
                        f"{HELD_EXIT} (ARC-DEV-3949: ./arcanum daily)")
    return result


def main(argv: Sequence[str] | None = None) -> int:
    command = parser()
    args = command.parse_args(argv)
    if args.profiling and args.platform != "mac":
        command.error("--profiling is for mac only")
    if args.candidate and (args.profiling or args.output):
        command.error("--candidate goes with neither --profiling nor --output")

    def stopped(number: int, _frame: object) -> None:
        raise PackageError(f"stopped by signal {number}")
    # A queue timeout or stop (SIGTERM, SIGHUP) unwinds like an error, so the temporary folder is removed.
    for number in (signal.SIGTERM, signal.SIGHUP):
        signal.signal(number, stopped)
    try:
        root = main_checkout()
        output = args.output or root / "artifacts" / "packages"
        platform = PROFILING if args.profiling else TARGETS[args.platform]
        if args.candidate:
            output = candidate_output(args.candidate, root)
            platform = replace(platform, user_folder=CANDIDATE_USER_FOLDER, candidate=True)
            root = ROOT  # --ref is the caller's: HEAD is this worktree's commit, not the main checkout's
        package(platform, root=root, output=output, ref=args.ref, fetch=not args.no_fetch,
                smoke=not args.no_smoke, keep_work=args.keep_work, map_smoke=args.map_smoke, hold_while_playing=args.hold_while_playing or args.candidate is not None)
    except PackageHeld as held:
        print(f"package: HELD {held}", file=sys.stderr)
        return HELD_EXIT
    except PackageError as error:
        print(f"package: FAIL {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
