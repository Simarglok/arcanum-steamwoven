"""ARC-DEV-047/ARC-DEV-048: the package command's steps, checks and install, with a fake runner on a synthetic git repository."""
from __future__ import annotations

import hashlib
import io
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest import mock
import zipfile

from tools.local_dev import daily, focus_guard, licences, linux_package, mac_image, own_home, package, run_queue

from tools.local_dev.test_linux_package import export as linux_export_files

own_home.use()  # ARC-DEV-5658: never the machine's playing mode, queue or settings


METAL = "Metal 4.0 - Forward Mobile - Using Device #0: Apple - Apple M4 Pro (Apple9)\n"


class PackageTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        self.repo = self.root / "repo"
        self.repo.mkdir()
        environment = dict(os.environ, GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t",
                           GIT_COMMITTER_DATE="2026-10-28T12:00:00Z", GIT_AUTHOR_DATE="2026-10-28T12:00:00Z")

        def git(*arguments: str) -> None:
            subprocess.run(["git", *arguments], cwd=self.repo, check=True, capture_output=True, env=environment)
        git("init", "-q", "-b", "main")
        (self.repo / package.INSTRUCTION).parent.mkdir(parents=True)
        self.instruction = f"instruction\n{mac_image.README_START}\nDrag **it**.\n{mac_image.README_END}\n{linux_package.README_START}\nUnpack **it**.\n{linux_package.README_END}\n"
        (self.repo / package.INSTRUCTION).write_text(self.instruction)
        presets = self.repo / package.PROJECT / "export_presets.cfg"
        presets.parent.mkdir(parents=True)
        presets.write_text((package.ROOT / package.PROJECT / "export_presets.cfg").read_text())
        (self.repo / "untracked-later.txt").write_text("x")
        (self.repo / "global.json").write_text('{"sdk": {"version": "10.0.405"}}')
        for name in ("LICENSE", "THIRD-PARTY-NOTICES.md"):  # ARC-DEV-6398
            (self.repo / name).write_text(f"{name} of the commit\n")
        for name in ("osx-arm64", "win-x64", "linux-x64"):  # the runtime packs an export restores
            pack = self.root / ".nuget" / "packages" / f"{package.RUNTIME}.Runtime.{name}".lower() / "10.0.16"
            pack.mkdir(parents=True)
            for text in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
                (pack / text).write_text(f"{name} {text}\n")
        self.libraries = {"GodotSharp/4.7.2": "package", "SharpZipLib/1.4.2": "package"}
        installer = (linux_package.INSTALLER_SOURCE, linux_package.ICON_SOURCE)  # ARC-DEV-7041
        for origin in installer:
            (self.repo / origin).parent.mkdir(parents=True, exist_ok=True)
            (self.repo / origin).write_bytes((package.ROOT / origin).read_bytes())
        git("add", *map(str, installer), str(package.INSTRUCTION), str(package.PROJECT), "global.json", "LICENSE", "THIRD-PARTY-NOTICES.md"); git("commit", "-qm", "c")
        self.commit = subprocess.check_output(["git", "-C", str(self.repo), "rev-parse", "HEAD"], text=True).strip()
        self.base = {"DOTNET_ROOT": "/sdk", "PATH": "/opt/homebrew/bin:/usr/bin", "HOME": str(self.root), "DAT_ROOT": "/d",
                     "ARC_AREA_MAP_SMOKE_ONLY": "walk", "ARCANUM_HD_PACK": "x", "ARCANUM_QUEUE_TICKET": "7",
                     "LAUNCHER_SETTINGS_TEST_PATH": "/p", "WORLD_DIAGNOSTIC_ZOOM_TEST_PATH": "/z"}
        self.calls: list[tuple[list[str], dict[str, str]]] = []
        self.actool, self.assets = 0, True  # ARC-DEV-3472: `xcrun --find actool`'s exit code; whether actool writes Assets.car
        self.icon_layers: dict[str, bytes] = {}
        self.export_text = "dotnet /sdk/dotnet publish ... SDK 10.0.405\n"
        self.smoke_text = ""
        self.signature = "Signature=adhoc\n"
        self.entitlements = ('Executable=/x\n<?xml version="1.0"?><plist><dict><key>com.apple.security.cs.allow-jit</key><true/>'
                             '<key>com.apple.security.get-task-allow</key><true/></dict></plist>\n')
        self.runtimes = {"macos_arm64": "10.0.16", "windows_x86_64": "10.0.16", "linuxbsd_x86_64": "10.0.16"}
        self.worktree: Path | None = None  # where a candidate run is called from (None: the main checkout)
        self.lost: tuple[str, str] | None = None  # (architecture, file) the export loses
        self.windows = {"machine": 0x8664, "subsystem": 2, "name": package.PLAYER_NAME, "description": "Arcanum Steamwoven alpha",
                        "pack": b"GDPC", "feature": package.FEATURE, "assemblies": package.WINDOWS_ASSEMBLIES, "data": 1}
        # ARC-DEV-5788: a stored FFmpeg of one file; the real checks of a whole one are test_ffmpeg_build's.
        self.programs = self.root / "programs"
        self.programs.mkdir()
        (self.programs / "ffmpeg").write_text("program")
        for name, fake in (("stored", lambda key, _say: (self.programs, {})), ("verify_output", self.verify_programs)):
            patch = mock.patch.object(package.ffmpeg_build, name, fake); patch.start(); self.addCleanup(patch.stop)
        # ARC-DEV-5808: no template and no image of this Mac; the real ones are test_mac_image's.
        self.architectures, self.image_error = "arm64\n", None
        self.templates: list[str] = []
        for name, fake in (("arm_template", self.arm_template), ("make", self.make_image), ("check", self.check_image)):
            patch = mock.patch.object(package.mac_image, name, fake); patch.start(); self.addCleanup(patch.stop)
        quiet = mock.patch.object(package, "say"); quiet.start(); self.addCleanup(quiet.stop)

    def tearDown(self) -> None:
        self.temporary.cleanup()

    def verify_programs(self, folder: Path, key: str) -> dict[str, object]:
        self.assertEqual(folder.name, "ffmpeg")
        if not (folder / "ffmpeg").is_file() or (folder / "ffmpeg").read_text() != "program":
            raise package.ffmpeg_build.BuildError("not the pinned build")
        return {"version": "9", "license": "LGPL", "configure": {"arm64": "--x"}, "programs": ["ffmpeg"], "source": {"name": "s.tar.xz"},
                "files": {"ffmpeg": {"sha256": "aa"}, "s.tar.xz": {"sha256": "bb"}}}

    def arm_template(self, _template: Path, target: Path, kind: str, _work: Path) -> None:
        target.write_text("template")
        self.templates.append(kind)

    def make_image(self, app: Path, text: str, image: Path, _work: Path, _step) -> None:
        self.assertTrue((app / "Contents/Resources/ffmpeg").is_dir(), "the finished app")
        image.write_text(text)

    def check_image(self, image: Path, _app: Path, text: str, _mount: Path, _step) -> None:
        self.assertEqual(image.read_text(), text)
        if self.image_error is not None:
            raise self.image_error

    def runner(self, command, cwd, environment, log, minutes) -> int:
        command = list(command)
        self.calls.append((command, environment))
        if command[1:2] == ["restore"]:
            self.source_files = sorted(path.name for path in cwd.rglob("*") if path.is_file())
            icon = cwd / package.PROJECT / package.PROJECT_ICON  # at the first step: the import and the export find it
            self.project_icon = icon.read_bytes() if icon.is_file() else None
        text = ""
        if "--export-release" in command and command[-2] == "Windows package":
            self.write_windows_export(Path(command[-1]))
            text = self.export_text
        elif "--export-release" in command and command[-2] == "Linux package":  # ARC-DEV-7039
            product = Path(command[-1]).parent
            product.rmdir()
            linux_export_files(product)
            (product / "ffmpeg" / "ffmpeg").unlink()
            (product / "ffmpeg").rmdir()
            self.write_runtime(product / "data_Arcanum.TerrainViewer_linuxbsd_x86_64", "linuxbsd_x86_64")
            text = self.export_text
        elif "--export-release" in command or "--export-debug" in command:
            product = Path(command[-1])
            platform = package.PROFILING if "--export-debug" in command else package.PLATFORMS["mac"]
            executable = product / platform.executable
            self.project = (cwd / package.PROJECT / "project.godot")
            self.project_text = self.project.read_text() if self.project.is_file() else ""
            self.presets_text = (cwd / package.PROJECT / "export_presets.cfg").read_text()
            executable.parent.mkdir(parents=True)
            executable.write_text("#!/bin/sh\n"); executable.chmod(0o755)
            for name in package.DATA_FOLDERS["mac"]:
                if name in self.runtimes:
                    self.write_runtime(product / "Contents" / "Resources" / f"data_Arcanum.TerrainViewer_{name}", name)
            (product / "Contents/Info.plist").write_bytes(plistlib.dumps({"CFBundleIconFile": "icon.icns", "CFBundleName": "x"}))
            text = self.export_text
        elif command[:3] == ["/usr/bin/xcrun", "--find", "actool"]:
            log.write_text("xcrun: error: unable to find utility\n" if self.actool else "/x/actool\n")
            return self.actool
        elif command[:2] == ["/usr/bin/xcrun", "actool"]:
            self.icon_layers = {path.name: path.read_bytes() for path in (Path(command[2]) / "Assets").iterdir()}
            if self.assets:
                (Path(command[command.index("--compile") + 1]) / "Assets.car").write_bytes(b"compiled")
            text = "actool notice\n"
        elif "--script" in command and command[command.index("--script") + 1].endswith(licences.SCRIPT.name):
            for path in command[-2:]:
                Path(path).write_text("Godot text\n")
        elif command[0] == "/usr/bin/lipo":
            text = self.architectures
        elif command[:2] == ["/usr/bin/codesign", "-d"] and "--entitlements" in command:
            text = self.entitlements
        elif command[:2] == ["/usr/bin/codesign", "-d"]:
            text = self.signature
        elif "--native-smoke" in command:
            text = self.smoke_text
        log.write_text(text)
        return 0

    def write_runtime(self, data: Path, name: str) -> None:
        """The .NET part of a data folder as a self-contained publish writes it: runtimeconfig.json, deps.json and the listed files."""
        data.mkdir(parents=True, exist_ok=True)
        version, rid = self.runtimes[name], {"macos_arm64": "osx-arm64", "windows_x86_64": "win-x64", "linuxbsd_x86_64": "linux-x64"}[name]
        pack = {"runtime": {"System.Runtime.dll": {}}, "native": {"coreclr": {}}}
        (data / "Arcanum.TerrainViewer.runtimeconfig.json").write_text(json.dumps(
            {"runtimeOptions": {"includedFrameworks": [{"name": package.RUNTIME, "version": version}]}}))
        (data / "Arcanum.TerrainViewer.deps.json").write_text(json.dumps({"targets": {"net": {}, "net/rid": {
            "Arcanum.TerrainViewer/1.0.0": {"runtime": {"Arcanum.TerrainViewer.dll": {}}},
            f"runtimepack.{package.RUNTIME}.Runtime.{rid}/{version}": pack}}, "libraries": {
                f"runtimepack.{package.RUNTIME}.Runtime.{rid}/{version}": {"type": "runtimepack"}, "Arcanum.Data/1.0.0": {"type": "project"},
                **{library: {"type": kind} for library, kind in self.libraries.items()}}}))
        for file in ("System.Runtime.dll", "coreclr", "Arcanum.TerrainViewer.dll"):
            if self.lost != (name, file):
                (data / file).write_bytes(b"x")

    def write_windows_export(self, executable: Path) -> None:
        """What Godot's Windows export writes beside the given .exe: a PE header, the .pck and the .NET data folder."""
        header = bytearray(0x40 + 24 + 70)
        header[:2] = b"MZ"
        struct.pack_into("<I", header, 0x3C, 0x40)
        header[0x40:0x44] = b"PE\0\0"
        struct.pack_into("<H", header, 0x44, self.windows["machine"])
        struct.pack_into("<H", header, 0x40 + 24, 0x20B)
        struct.pack_into("<H", header, 0x40 + 24 + 68, self.windows["subsystem"])
        strings = "VS_VERSION_INFO\0FileDescription\0" + self.windows["description"] + "\0ProductName\0\0" + self.windows["name"] + "\0"
        executable.write_bytes(bytes(header) + strings.encode("utf-16-le"))
        executable.with_suffix(".pck").write_bytes(self.windows["pack"] + self.windows["feature"].encode())
        for number in range(self.windows["data"]):
            data = executable.parent / f"data_Arcanum.TerrainViewer{number or ''}_windows_x86_64"
            data.mkdir()
            for name in self.windows["assemblies"]:
                (data / name).write_bytes(b"x")
            self.write_runtime(data, "windows_x86_64")

    def run_package(self, smoke_folder: Path | None = None, platform: str = "mac", **options) -> Path:
        with mock.patch.object(package, "game_folder", return_value=smoke_folder):
            return package.package(package.TARGETS[platform], root=self.repo, output=self.root / "out", ref="HEAD", fetch=False,
                                   smoke=True, keep_work=False, runner=self.runner, base=self.base, **options)

    def test_steps_build_from_the_archive_with_the_pinned_toolchain_and_stamp(self) -> None:
        installed = self.run_package()
        names = [Path(command[0]).name for command, _ in self.calls]
        self.assertEqual(names, ["dotnet", "dotnet", "Godot", "Godot", "Godot", "codesign", "codesign", "codesign", "lipo"])
        export = self.calls[3][0]
        self.assertIn("macOS package", export)
        self.assertEqual(self.source_files, ["LICENSE", "THIRD-PARTY-NOTICES.md", "alpha-build.md", "export_presets.cfg", "global.json", "icon.png", "linux_install.sh"])  # the commit's tracked files only
        environment = self.calls[0][1]
        self.assertEqual(environment["ArcanumPackageCommit"], self.commit)
        self.assertRegex(environment["TMPDIR"], r"/arcanum-package-[^/]+/tmp$", "ARC-DEV-6415: what the SDK leaves goes with the work folder")
        self.assertEqual(Path(environment["NUGET_SCRATCH"]).name, "NuGetScratch")
        self.assertEqual(environment["ArcanumPackageDate"], "2026-10-28")
        self.assertEqual(environment["ArcanumPackageTime"], "2026-10-28T12:00:00Z")
        self.assertEqual(environment["PATH"].split(os.pathsep)[0], "/sdk")
        self.assertNotIn("/opt/homebrew/bin", environment["PATH"])
        self.assertEqual(environment["__GODOT_SHELL_ENV_SET"], "1")
        self.assertEqual(environment["ARCANUM_QUEUE_TICKET"], "7")
        for dropped in ("DAT_ROOT", "ARC_AREA_MAP_SMOKE_ONLY", "ARCANUM_HD_PACK", "LAUNCHER_SETTINGS_TEST_PATH", "WORLD_DIAGNOSTIC_ZOOM_TEST_PATH"):
            self.assertNotIn(dropped, environment)
        self.assertEqual(installed, self.root / "out" / "macos" / "Arcanum Steamwoven.app")
        self.assertTrue((installed / package.PLATFORMS["mac"].executable).is_file())
        build = (self.root / "out" / "macos" / "BUILD.txt").read_text()
        self.assertIn(f"commit {self.commit}", build)
        self.assertIn("smoke SKIPPED", build)
        self.assertIn(f"map-smoke {package.MAP_SMOKE_NOT_RUN}\n", build)
        self.assertEqual((self.root / "out" / "macos" / "README.md").read_text(), self.instruction)
        self.assertFalse(Path(export[export.index("--path") + 1]).parents[len(package.PROJECT.parts)].exists())  # the work folder is removed

    def test_both_packages_carry_the_stored_ffmpeg_and_build_txt_names_it(self) -> None:  # ARC-DEV-5788
        installed = self.run_package()
        self.assertEqual((installed / "Contents/Resources/ffmpeg/ffmpeg").read_text(), "program")
        names = [command[1:3] for command, _ in self.calls if command[0] == "/usr/bin/codesign"]
        self.assertEqual(names, [["--force", "--sign"], ["--verify", "--deep"], ["-d", "--verbose=2"]])  # signed after the folder came in
        with zipfile.ZipFile(self.run_package(platform="win")) as archive:
            self.assertIn("Arcanum Steamwoven/ffmpeg/ffmpeg", archive.namelist())
        for folder in ("macos", "windows"):
            build = (self.root / "out" / folder / "BUILD.txt").read_text()
            for line in ("ffmpeg 9 (LGPL) in ", "ffmpeg configure arm64: --x\n", "ffmpeg sha256 ffmpeg aa\n", "ffmpeg sha256 s.tar.xz bb\n"):
                self.assertIn(line, build)

    def test_both_packages_carry_every_licence_text(self) -> None:  # ARC-DEV-6398
        folder = self.run_package() / licences.FOLDERS["mac"]
        self.assertEqual(licences.absent(folder, "mac"), [])
        self.assertFalse((folder / licences.DOTNET_LIBRARY).exists())  # ARC-DEV-6529: Windows only
        self.assertEqual((folder / licences.OWN).read_text(), "LICENSE of the commit\n")
        self.assertEqual((folder / licences.DOTNET_NOTICES).read_text(), "osx-arm64 THIRD-PARTY-NOTICES.TXT\n")
        names = [Path(command[0]).name for command, _ in self.calls]
        self.assertLess(names.index("Godot", 4), names.index("codesign"))  # inside before the signature
        with zipfile.ZipFile(self.run_package(platform="win")) as archive:
            for name in licences.needed("win"):
                self.assertTrue(archive.read(f"Arcanum Steamwoven/licences/{name}").strip(), name)
            self.assertEqual(archive.read(f"Arcanum Steamwoven/licences/{licences.DOTNET}"), b"win-x64 LICENSE.TXT\n")
            terms = archive.read(f"Arcanum Steamwoven/licences/{licences.DOTNET_LIBRARY}").decode("utf-8")
        for part in (*licences.DOTNET_LIBRARY_FILES, licences.DOTNET_LIBRARY_PAGE, "MICROSOFT SOFTWARE LICENSE TERMS", "DISTRIBUTABLE CODE"):  # ARC-DEV-6529
            self.assertIn(part, terms)

    def test_a_library_or_a_runtime_without_its_licence_makes_no_package(self) -> None:  # ARC-DEV-6398
        self.libraries["Unknown.Library/1.0.0"] = "package"
        with self.assertRaisesRegex(package.PackageError, "no licence text for the NuGet libraries Unknown.Library"):
            self.run_package()
        del self.libraries["Unknown.Library/1.0.0"]
        (self.root / ".nuget" / "packages" / f"{package.RUNTIME}.Runtime.win-x64".lower() / "10.0.16" / "LICENSE.TXT").unlink()
        with self.assertRaisesRegex(package.PackageError, "a licence text is missing"):
            self.run_package(platform="win")
        self.assertFalse((self.root / "out" / "macos").exists() or (self.root / "out" / "windows").exists())

    def test_a_font_that_may_not_be_passed_on_makes_no_package(self) -> None:  # ARC-UI-6531
        font = b"synthetic restricted font"
        row = {"file": "fonts/a.ttf", "from": "a.ttf", "sha256": hashlib.sha256(font).hexdigest(), "bytes": len(font)}
        listed = self.root / "restricted.json"
        listed.write_text(json.dumps({"schema": 1, "kind": package.pack_fonts.KIND, "fonts": [
            {"arts": [1], **row, "name": "a", "version": "1", "author": "a", "source": "https://example.org", "terms": "a", "termsFiles": []}]}))
        (self.programs / "renamed.bin").write_bytes(font)  # it reaches the product, not the source
        with mock.patch.object(package.pack_fonts, "RESTRICTED", listed):
            for platform in ("mac", "win"):
                with self.assertRaisesRegex(package.PackageError, "renamed.bin is a font that may not be passed on"):
                    self.run_package(platform=platform)
            self.calls.clear()
            (self.repo / "docs-font.bin").write_bytes(font)
            for command in (["add", "docs-font.bin"], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "a font by mistake"]):
                subprocess.run(["git", *command], cwd=self.repo, check=True, capture_output=True)
            with self.assertRaisesRegex(package.PackageError, "docs-font.bin is a font that may not be passed on"):
                self.run_package()
        self.assertEqual(self.calls, [])  # before the long build
        self.assertFalse((self.root / "out" / "macos").exists() or (self.root / "out" / "windows").exists())

    def test_a_package_without_the_pinned_ffmpeg_is_not_made(self) -> None:  # ARC-DEV-5788
        for platform in ("mac", "win"):
            for change in (lambda: (self.programs / "ffmpeg").write_text("another"), lambda: (self.programs / "ffmpeg").unlink()):
                change()
                with self.assertRaisesRegex(package.PackageError, "missing or another build"):
                    self.run_package(platform=platform)
                (self.programs / "ffmpeg").write_text("program")
            self.calls.clear()
            with mock.patch.object(package.ffmpeg_build, "stored", side_effect=package.ffmpeg_build.BuildError("no network")), \
                    self.assertRaisesRegex(package.PackageError, "would play no movie: no network"):
                self.run_package(platform=platform)
            self.assertEqual(self.calls, [])  # before the long build
        self.assertFalse((self.root / "out" / "macos").exists() or (self.root / "out" / "windows").exists())

    def test_the_client_looks_in_the_folders_the_package_fills(self) -> None:  # ARC-DEV-5788
        text = (package.ROOT / "src/Arcanum.Presentation/Movies/FfmpegMovieSource.cs").read_text(encoding="utf-8")
        self.assertIn('"Contents", "Resources", "ffmpeg"', text)
        self.assertTrue(package.checks_movie(package.ROOT))
        self.assertFalse(package.checks_movie(self.root))  # an older commit
        line = f"ARC-DEV-047 build Arcanum Steamwoven alpha · main {self.commit[:10]} user=/x/{package.USER_FOLDER}\n" + "\n".join(package.SMOKE_PASS)
        package.check_smoke_log(line, self.commit)
        with self.assertRaisesRegex(package.PackageError, "movie PASS"):
            package.check_smoke_log(line, self.commit, movie=True)
        package.check_smoke_log(line + "\n" + package.MOVIE_PASS, self.commit, movie=True)

    def test_a_second_build_keeps_the_first_as_previous(self) -> None:
        self.run_package()
        first = self.root / "out" / "macos" / "Arcanum Steamwoven.app" / "marker"
        first.write_text("first")
        self.run_package()
        self.assertFalse(first.exists())
        self.assertEqual((self.root / "out" / "macos" / "previous" / "Arcanum Steamwoven.app" / "marker").read_text(), "first")
        self.assertTrue((self.root / "out" / "macos" / "previous" / "BUILD.txt").is_file())
        self.assertTrue((self.root / "out" / "macos" / "previous" / "README.md").is_file())
        self.assertEqual(sorted(path.name for path in (self.root / "out" / "macos").iterdir()),
                         ["Arcanum Steamwoven macOS Apple Silicon.dmg", "Arcanum Steamwoven.app", "BUILD.txt", "README.md", "previous"])
        self.assertTrue((self.root / "out" / "macos" / "previous" / "Arcanum Steamwoven macOS Apple Silicon.dmg").is_file())

    def test_a_build_is_not_replaced_while_the_owner_plays_when_asked_to_hold(self) -> None:  # ARC-DEV-3949
        self.run_package()
        folder = self.root / "out" / "macos"
        (folder / "Arcanum Steamwoven.app" / "marker").write_text("played")
        build = (folder / "BUILD.txt").read_text()
        listed = sorted(path.name for path in folder.iterdir())
        with mock.patch.object(package, "owner_playing", return_value="game running"):
            with self.assertRaisesRegex(package.PackageHeld, "game running"):
                self.run_package(hold_while_playing=True)
            self.assertEqual((folder / "Arcanum Steamwoven.app" / "marker").read_text(), "played")
            self.assertEqual((folder / "BUILD.txt").read_text(), build)
            self.assertEqual(sorted(path.name for path in folder.iterdir()), listed, "no previous/, no .incoming-")
            self.run_package()  # the owner's own package run replaces as before
        self.assertTrue((folder / "previous" / "Arcanum Steamwoven.app" / "marker").is_file())
        with mock.patch.object(package, "owner_playing", return_value=None):
            self.run_package(hold_while_playing=True)
        self.assertFalse((folder / "Arcanum Steamwoven.app" / "marker").exists())

    def test_the_exported_app_is_not_started_while_the_owner_plays_when_asked_to_hold(self) -> None:  # ARC-DEV-4053
        passes = METAL + "ARC-DEV-4710 start check launcher PASS\nARC-DEV-4710 start check main menu PASS\n"
        self.smoke_text = (f"ARC-DEV-047 build Arcanum Steamwoven alpha · main {self.commit[:10]} · 2026-10-28 "
                           f"user=/u/{package.USER_FOLDER}\n" + passes)
        flags = list(daily.package_step("mac", self.commit, "PASS").command[3:])  # what `./arcanum daily` asks of the builder
        options = vars(package.parser().parse_args(["mac", *flags]))
        asked = options["hold_while_playing"]

        def playing() -> str | None:  # the game starts during the build, after daily's own read before the step
            return "game running" if any("--export-release" in command for command, _ in self.calls) else None

        with mock.patch.object(package, "owner_playing", side_effect=playing):
            with self.assertRaisesRegex(package.PackageHeld, "did not start the exported app.*game running"):
                self.run_package(smoke_folder=self.root, hold_while_playing=asked)
            self.assertFalse([command for command, _ in self.calls if "--native-smoke" in command])
            self.assertFalse((self.root / "out" / "macos").exists())
            self.run_package(smoke_folder=self.root)  # the owner's own package run smokes and installs as before
        self.assertIn("--native-smoke", self.calls[-1][0])
        self.calls.clear()
        with mock.patch.object(package, "owner_playing", return_value=None):
            self.run_package(smoke_folder=self.root, hold_while_playing=asked)
        self.assertIn("--native-smoke", self.calls[-1][0])

    def test_the_builder_run_as_a_script_reads_the_manual_playing_switch_and_exits_held(self) -> None:  # ARC-DEV-3949
        with mock.patch.object(package, "package", side_effect=package.PackageHeld("held")) as built, \
                mock.patch.object(package, "main_checkout", return_value=self.repo), mock.patch("sys.stderr", io.StringIO()):
            self.assertEqual(package.main(["mac", "--hold-while-playing"]), package.HELD_EXIT)
        self.assertTrue(built.call_args.kwargs["hold_while_playing"])
        script = ("import runpy, sys; sys.path[0] = sys.argv[1]; "
                  "module = runpy.run_path(sys.argv[1] + '/package.py'); print(module['owner_playing']())")
        environment = dict(os.environ, ARCANUM_LOCAL_HOME=str(self.root / "home"))
        environment.pop("ARCANUM_QUEUE_GAME_ROOTS", None)

        def read() -> str:
            result = subprocess.run([sys.executable, "-B", "-c", script, str(Path(package.__file__).parent)], cwd=self.root,
                                    env=environment, capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            return result.stdout.strip()
        self.assertEqual(read(), "None")
        with mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.root / "home")}):  # never the owner's switch
            self.assertTrue(run_queue.set_playing(True, 5.0, "test"))
            try:
                self.assertNotEqual(read(), "None")
            finally:
                run_queue.set_playing(False)

    def test_the_daily_build_records_the_map_smoke_chain_in_build_txt(self) -> None:
        self.run_package(map_smoke="FAIL town; passed main (log /l/smoke.log)")
        self.assertIn("map-smoke FAIL town; passed main (log /l/smoke.log)\n", (self.root / "out" / "macos" / "BUILD.txt").read_text())
        with self.assertRaisesRegex(package.PackageError, "one line"):
            self.run_package(map_smoke="PASS\ncommit 0")

    def test_an_export_without_the_pinned_sdk_is_refused_and_nothing_installed(self) -> None:
        self.export_text = "dotnet /opt/homebrew/bin/dotnet publish 8.0.131\n"
        with self.assertRaisesRegex(package.PackageError, "pinned SDK"):
            self.run_package()
        self.assertFalse((self.root / "out" / "macos").exists())

    def test_build_txt_names_the_runtime_of_every_architecture(self) -> None:  # ARC-DEV-3856
        self.run_package()
        self.run_package(platform="win")
        self.assertIn("runtime .NET 10.0.16 (macos_arm64)\n", (self.root / "out" / "macos" / "BUILD.txt").read_text())
        self.assertIn("runtime .NET 10.0.16 (windows_x86_64)\n", (self.root / "out" / "windows" / "BUILD.txt").read_text())

    def test_an_export_with_a_wrong_or_incomplete_runtime_is_refused(self) -> None:  # ARC-DEV-3856
        good = dict(self.runtimes)
        for platform, change, lost, error in (
                ("mac", {"macos_arm64": "8.0.31"}, None, "not one runtime of the pinned SDK 10.0.405"),
                ("win", {"windows_x86_64": "8.0.31"}, None, "not one runtime"),
                ("win", {}, ("windows_x86_64", "System.Runtime.dll"), "lacks 1 files of its deps.json: System.Runtime.dll"),
                ("mac", {}, ("macos_arm64", "coreclr"), "macos_arm64 lacks 1 files")):
            self.runtimes, self.lost = {**good, **change}, lost
            with self.subTest(error=error, platform=platform), self.assertRaisesRegex(package.PackageError, error):
                self.run_package(platform=platform)
        self.runtimes, self.lost = {}, None
        with self.assertRaisesRegex(package.PackageError, "0 .NET data folders data_\\*_macos_arm64"):
            self.run_package()
        self.assertFalse((self.root / "out" / "macos").exists())

    def run_candidate(self, folder: Path, platform: str = "mac") -> int:
        """`package.py PLATFORM --candidate FOLDER` as the launcher runs it, in the synthetic repository."""
        real = package.package

        def build(*arguments, **options):
            return real(*arguments, **{**options, "runner": self.runner, "base": self.base})
        with mock.patch.object(package, "game_folder", return_value=self.root), mock.patch.object(package, "package", side_effect=build), \
                mock.patch.object(package, "main_checkout", return_value=self.repo), mock.patch("sys.stderr", io.StringIO()) as self.errors, \
                mock.patch.object(package, "ROOT", self.worktree or self.repo), mock.patch.object(package.signal, "signal"), mock.patch.object(focus_guard, "supported", return_value=False):
            return package.main([platform, "--ref", "HEAD", "--no-fetch", "--candidate", str(folder)])

    def test_a_candidate_build_writes_nothing_into_the_players_places(self) -> None:  # ARC-DEV-3856
        self.commit_viewer_files()
        head = subprocess.check_output(["git", "-C", str(self.repo), "rev-parse", "HEAD"], text=True).strip()
        self.smoke_text = (f"ARC-DEV-047 build Arcanum Steamwoven alpha · main {head[:10]} · 2026-10-28 user=/u/{package.CANDIDATE_USER_FOLDER}\n"
                           + METAL + "ARC-DEV-4710 start check launcher PASS\nARC-DEV-4710 start check main menu PASS\n")
        player = self.repo / "artifacts" / "packages" / "macos" / "Arcanum Steamwoven.app" / "marker"
        player.parent.mkdir(parents=True)
        player.write_text("player")
        with mock.patch.object(package, "owner_playing", return_value=None):
            self.assertEqual(self.run_candidate(self.root / "scratch"), 0, self.errors.getvalue())
        self.assertIn('config/custom_user_dir_name.steamwoven_package="Arcanum Steamwoven Candidate"\n', self.project_text)
        self.assertIn('config/name.steamwoven_package="Arcanum Steamwoven"\n', self.project_text)
        command, environment = self.calls[-1]
        self.assertIn("--native-smoke", command)
        self.assertTrue(self.project_text.endswith("\n[arcanum]\n\ncandidate=true\n"))  # else the client's map cache is the player's
        build = (self.root / "scratch" / "macos" / "BUILD.txt").read_text()
        self.assertIn(package.CANDIDATE_NOTE, build)
        self.assertIn("own user folder Arcanum Steamwoven Candidate", build)
        self.assertEqual([str(path.relative_to(self.repo)) for path in (self.repo / "artifacts").rglob("*") if path.is_file()],
                         ["artifacts/packages/macos/Arcanum Steamwoven.app/marker"])
        with mock.patch.object(package, "owner_playing", return_value="game running"):
            self.assertEqual(self.run_candidate(self.root / "scratch"), package.HELD_EXIT)

    def test_the_ref_of_a_candidate_is_read_in_the_callers_worktree(self) -> None:  # ARC-DEV-3856
        self.commit_viewer_files()
        self.worktree = self.root / "lane"
        for arguments in (["worktree", "add", "-q", "--detach", str(self.worktree)],
                          ["-C", str(self.worktree), "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "lane", "--allow-empty"]):
            subprocess.run(["git", *arguments], cwd=self.repo, check=True, capture_output=True)
        lane = subprocess.check_output(["git", "-C", str(self.worktree), "rev-parse", "HEAD"], text=True).strip()
        with mock.patch.object(package, "owner_playing", return_value=None):
            self.assertEqual(self.run_candidate(self.root / "scratch", "win"), 0, self.errors.getvalue())
        self.assertIn(f"commit {lane}\n", (self.root / "scratch" / "windows" / "BUILD.txt").read_text())

    def test_a_commit_whose_client_does_not_know_candidates_is_refused(self) -> None:  # ARC-DEV-3856
        self.commit_viewer_files(client="// an older client\n")
        self.assertEqual(self.run_candidate(self.root / "scratch"), 1)
        self.assertIn("map cache in the player's folder", self.errors.getvalue())
        self.assertEqual(self.calls, [])

    def test_a_candidate_folder_in_or_around_the_players_builds_is_refused(self) -> None:  # ARC-DEV-3856
        packages = self.repo / "artifacts" / "packages"
        packages.mkdir(parents=True)
        link = self.root / "link"
        link.symlink_to(packages)
        support = Path.home() / "Library" / "Application Support"
        for folder in (packages, packages / "macos", self.repo / "artifacts", self.repo, link, link / "x", self.repo / "local" / "steamwoven-ui" / "baked",
                       support, support / package.USER_FOLDER, support / package.PLAYER_NAME / "x", support / package.PROFILING_NAME):
            self.assertEqual(self.run_candidate(folder), 1, folder)
            self.assertIn("name a scratch folder", self.errors.getvalue())
        self.assertEqual((self.calls, list(packages.iterdir())), ([], []))
        for option in ("--profiling", "--output=x"):
            with mock.patch("sys.stderr", io.StringIO()), self.assertRaises(SystemExit):
                package.main(["mac", "--candidate", "x", option])

    def test_the_macos_exports_take_the_arm64_half_of_godots_template(self) -> None:  # ARC-DEV-5808
        presets = (package.ROOT / package.PROJECT / "export_presets.cfg").read_text()
        self.assertEqual(presets.count('binary_format/architecture="arm64"\n'), 2)
        self.assertNotIn("macos_version_x86_64", presets)
        self.commit_viewer_files()
        for build, preset, kind in ((self.run_package, "macOS package", "release"), (self.run_profiling, "macOS profiling", "debug")):
            build()
            before, *after = self.presets_text.split(f'custom_template/{kind}="/')
            self.assertEqual((len(after), self.templates[-1]), (1, kind))
            self.assertTrue(before.rsplit("\nname=", 1)[1].startswith(f'"{preset}"'), "the template of its own preset only")
        self.templates.clear()
        self.run_package(platform="win")
        self.assertEqual(self.templates, [])

    def test_a_commit_with_a_universal_preset_is_refused_before_the_build(self) -> None:  # ARC-DEV-5808
        presets = (package.ROOT / package.PROJECT / "export_presets.cfg").read_text()
        self.commit_viewer_files(presets=presets.replace('binary_format/architecture="arm64"\n', "", 1))
        with self.assertRaisesRegex(package.PackageError, "'macOS package' is not for Apple Silicon only.*worktree"):
            self.run_package()
        self.assertEqual(self.calls, [])

    def test_an_app_with_an_intel_part_is_refused(self) -> None:  # ARC-DEV-5808
        self.architectures = "x86_64 arm64\n"
        with self.assertRaisesRegex(package.PackageError, "lipo -archs says 'x86_64 arm64'"):
            self.run_package()
        self.architectures = "arm64\n"
        (self.programs / "ffprobe").write_bytes(b"\xcf\xfa\xed\xfe" + struct.pack("<I", 0x01000007) + bytes(56))
        with self.assertRaisesRegex(package.PackageError, "Apple Silicon only, 1 parts: Contents/Resources/ffmpeg/ffprobe"):
            self.run_package()
        self.assertFalse((self.root / "out" / "macos").exists())

    def test_the_disk_image_is_installed_beside_the_app_with_the_instructions_readme(self) -> None:  # ARC-DEV-5808
        folder = self.run_package().parent
        self.assertTrue((folder / "Arcanum Steamwoven macOS Apple Silicon.dmg").read_text().endswith("\nDrag it.\n"))
        self.assertIn("product Arcanum Steamwoven.app\n", (folder / "BUILD.txt").read_text())
        self.assertIn(f"image Arcanum Steamwoven macOS Apple Silicon.dmg ({mac_image.FORMAT}, ", (folder / "BUILD.txt").read_text())
        self.commit_viewer_files()
        self.assertEqual([path.name for path in self.run_profiling().parent.glob("*.dmg")], [])  # never handed on

    def test_a_failed_image_leaves_the_last_packages_as_they_were(self) -> None:  # ARC-DEV-5808
        folder = self.run_package().parent
        (folder / "Arcanum Steamwoven.app" / "marker").write_text("last")

        def state() -> dict[str, bytes]:
            return {str(path.relative_to(folder)): path.read_bytes() for path in folder.rglob("*") if path.is_file()}
        before = state()
        for error in (mac_image.ImageError("still mounted"), OSError("disk full"), package.PackageError("step image-verify FAILED")):
            self.image_error = error
            with self.assertRaisesRegex(package.PackageError, str(error)):
                self.run_package()
            self.assertEqual(state(), before)
        self.image_error = None
        moves = iter([None, OSError("no space")])
        real = package.shutil.move

        def move(*arguments):
            if (error := next(moves)) is not None:
                raise error
            return real(*arguments)
        with mock.patch.object(package.shutil, "move", move), self.assertRaisesRegex(package.PackageError, "no space"):
            self.run_package()
        self.assertEqual(state(), before, "the app's .incoming- goes too")

    def test_nothing_is_deleted_under_an_image_that_stays_mounted(self) -> None:  # ARC-DEV-5808
        self.image_error = mac_image.ImageError("still mounted")
        works: list[Path] = []
        real = package.tempfile.mkdtemp

        def mkdtemp(**options) -> str:
            works.append(Path(real(dir=self.root, **options)).resolve())
            return str(works[-1])
        with mock.patch.object(package.tempfile, "mkdtemp", mkdtemp), mock.patch.object(package.os.path, "ismount", lambda path: Path(path).name == "mount"), \
                mock.patch.object(package, "say") as said, self.assertRaisesRegex(package.PackageError, "still mounted"):
            self.run_package()
        self.assertTrue((works[0] / "source").is_dir())
        self.assertIn("WARNING a disk image is still mounted", said.call_args.args[0])

    def test_an_instruction_without_the_marked_part_is_refused_before_the_build(self) -> None:  # ARC-DEV-5808
        (self.repo / package.INSTRUCTION).write_text("instruction\n")
        subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qam", "old"], cwd=self.repo, check=True)
        with self.assertRaisesRegex(package.PackageError, "no part marked"):
            self.run_package()
        self.assertEqual(self.calls, [])

    def test_a_bundle_that_is_not_ad_hoc_signed_is_refused(self) -> None:
        self.signature = "Signature=size=9000\n"
        with self.assertRaisesRegex(package.PackageError, "ad-hoc"):
            self.run_package()

    def test_the_smoke_needs_the_package_line_its_own_user_folder_and_both_passes(self) -> None:
        line = f"ARC-DEV-047 build Arcanum Steamwoven alpha · main {self.commit[:10]} · 2026-10-28 user=/Users/p/Library/Application Support/"
        passes = METAL + "ARC-DEV-4710 start check launcher PASS\nARC-DEV-4710 start check main menu PASS\n"
        self.smoke_text = line + "Arcanum Steamwoven Game\n" + passes
        with mock.patch.object(focus_guard, "supported", return_value=True), \
                mock.patch.object(focus_guard, "build", return_value=(Path("/x") / focus_guard.LIBRARY, "")):
            self.run_package(smoke_folder=self.root)
        self.assertIn("smoke PASS", (self.root / "out" / "macos" / "BUILD.txt").read_text())
        smoke_command, smoke_environment = self.calls[-1]
        self.assertEqual(smoke_command[1], "--log-file")  # ARC-DEV-2285: not the player's godot.log
        self.assertEqual(smoke_command[3:], ["--", "--native-smoke"])
        self.assertNotIn("ARC_AREA_MAP_SMOKE_ONLY", smoke_environment)
        self.assertTrue(smoke_environment["LAUNCHER_SETTINGS_TEST_PATH"].endswith("launcher.cfg"))
        # ARC-DEV-4491: the exported app's window gets the focus guard on macOS, unless the run may take the focus
        self.assertIn(focus_guard.LIBRARY, smoke_environment.get(focus_guard.INSERT, ""))
        for text, error in ((line + "Godot/app_userdata/Arcanum Terrain Viewer\n" + passes, "user folder"),
                            (line.replace("alpha · main", "alpha · main x") + "Arcanum Steamwoven Game\n" + passes, "package of"),
                            (line + "Arcanum Steamwoven Game\nARC-DEV-4710 start check launcher PASS\n", "main menu PASS")):
            self.smoke_text = text
            with self.assertRaisesRegex(package.PackageError, error):
                self.run_package(smoke_folder=self.root)

    def test_the_smoke_prints_the_renderer_line_and_refuses_an_opengl_fallback(self) -> None:  # ARC-DEV-3345
        line = f"ARC-DEV-047 build Arcanum Steamwoven alpha · main {self.commit[:10]} · 2026-10-28 user=/u/{package.USER_FOLDER}\n"
        passes = "ARC-DEV-4710 start check launcher PASS\nARC-DEV-4710 start check main menu PASS\n"
        self.smoke_text = line + METAL + passes
        with mock.patch.object(package, "say") as said:
            self.run_package(smoke_folder=self.root)
        self.assertIn("renderer Metal 4.0 - Forward Mobile", " ".join(str(call.args[0]) for call in said.call_args_list))
        for text, error in ((line + "OpenGL API 4.1 Metal - 89.4 - Compatibility - Using Device: Apple\n" + passes, "Metal Forward Mobile"),
                            (line + "Metal 4.0 - Forward+ - Using Device #0: Apple\n" + passes, "Metal Forward Mobile"),
                            (line + passes, "no renderer line")):
            self.smoke_text = text
            with self.assertRaisesRegex(package.PackageError, error):
                self.run_package(smoke_folder=self.root)

    def commit_viewer_files(self, presets: str | None = None, project: str | None = None,
                            icon: bytes | None = b"synthetic icon", client: str | None = None) -> None:
        """The repository's own export presets and project.godot (or the given text) committed into the synthetic one, with a
        synthetic app icon (None: a commit without the icon file)."""
        folder = self.repo / package.PROJECT
        folder.mkdir(parents=True, exist_ok=True)
        (folder / "export_presets.cfg").write_text(presets if presets is not None else
                                                   (package.ROOT / package.PROJECT / "export_presets.cfg").read_text())
        (self.repo / package.CANDIDATE_READER).write_text(client if client is not None else (package.ROOT / package.CANDIDATE_READER).read_text())
        (folder / "project.godot").write_text(project if project is not None else
                                              (package.ROOT / package.PROJECT / "project.godot").read_text())
        (self.repo / package.PROFILING_INSTRUCTION).parent.mkdir(parents=True, exist_ok=True)
        (self.repo / package.PROFILING_INSTRUCTION).write_text("profiling page\n")
        (self.repo / package.APP_ICON).unlink(missing_ok=True)
        if icon is not None:
            (self.repo / package.APP_ICON).parent.mkdir(parents=True, exist_ok=True)
            (self.repo / package.APP_ICON).write_bytes(icon)
        for arguments in (["add", "-A"], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "viewer", "--allow-empty"]):
            subprocess.run(["git", *arguments], cwd=self.repo, check=True, capture_output=True)

    def run_profiling(self, smoke_folder: Path | None = None) -> Path:
        with mock.patch.object(package, "game_folder", return_value=smoke_folder):
            return package.package(package.PROFILING, root=self.repo, output=self.root / "out", ref="HEAD", fetch=False,
                                   smoke=True, keep_work=False, runner=self.runner, base=self.base)

    def test_the_profiling_package_is_a_debug_export_under_its_own_name_beside_the_player_package(self) -> None:
        self.commit_viewer_files()
        player = self.run_package()
        player_build = (self.root / "out" / "macos" / "BUILD.txt").read_text()
        marker = player / "marker"; marker.write_text("player")
        self.assertIn('config/name.steamwoven_package="Arcanum Steamwoven"\n', self.project_text)  # the player's names stay
        self.assertNotIn("ArcanumProfiling", self.calls[0][1])
        self.assertNotIn("profiling", player_build)
        self.calls.clear()
        installed = self.run_profiling()
        export, environment = self.calls[3]
        self.assertEqual(export[-3:-1], ["--export-debug", "macOS profiling"])
        self.assertNotIn("--export-release", export)
        self.assertEqual(environment["ArcanumProfiling"], "true")
        self.assertIn('config/name.steamwoven_package="Arcanum Steamwoven Profiling"\n', self.project_text)
        self.assertIn('config/custom_user_dir_name.steamwoven_package="Arcanum Steamwoven Profiling"\n', self.project_text)
        self.assertEqual([Path(command[0]).name for command, _ in self.calls],
                         ["dotnet", "dotnet", "Godot", "Godot", "Godot", "codesign", "codesign", "codesign", "codesign", "lipo"])
        self.assertEqual(installed, self.root / "out" / "macos-profiling" / "Arcanum Steamwoven Profiling.app")
        self.assertTrue((installed / "Contents/MacOS/Arcanum Steamwoven Profiling").is_file())
        build = (self.root / "out" / "macos-profiling" / "BUILD.txt").read_text()
        self.assertIn("product Arcanum Steamwoven Profiling.app", build)
        self.assertIn("never distributed", build)
        self.assertEqual((self.root / "out" / "macos-profiling" / "README.md").read_text(), "profiling page\n")
        self.assertEqual(marker.read_text(), "player")  # the player package is neither replaced nor rotated
        self.assertEqual((self.root / "out" / "macos" / "BUILD.txt").read_text(), player_build)
        self.assertFalse((self.root / "out" / "macos" / "previous").exists())

    def test_every_package_export_gets_the_committed_app_icon_where_the_project_names_it(self) -> None:
        self.commit_viewer_files()
        (self.repo / package.APP_ICON).write_bytes(b"uncommitted icon")
        for build in (self.run_package, self.run_profiling, lambda: self.run_package(platform="win")):
            self.project_icon = None
            build()
            self.assertEqual(self.project_icon, b"synthetic icon")  # the commit's picture, not the working tree's
        self.assertFalse((self.repo / package.PROJECT / package.PROJECT_ICON).exists())  # only the extracted copy has it

    def test_a_commit_that_names_the_app_icon_without_the_file_is_refused(self) -> None:
        self.commit_viewer_files(icon=None)
        for platform in ("mac", "win"):
            with self.assertRaisesRegex(package.PackageError, "no assets/app-icon/steamwoven-icon-1024.png"):
                self.run_package(platform=platform)
        self.assertEqual(self.calls, [])

    def test_a_commit_from_before_the_app_icon_still_builds_without_one(self) -> None:
        for picture in (None, b"synthetic icon"):  # without the file, and with the file that no setting names yet
            self.commit_viewer_files(project='[application]\n', icon=picture)
            self.run_package()
            self.assertIsNone(self.project_icon)

    def commit_mac_icon(self) -> None:
        assets = self.repo / package.MAC_ICON / "Assets"
        assets.mkdir(parents=True)
        (assets / "tile.png").write_bytes(b"tile")
        (assets.parent / "icon.json").write_text("{}")
        self.commit_viewer_files()

    def test_the_mac_packages_carry_the_compiled_icon_beside_the_icns_and_are_signed_after_it(self) -> None:  # ARC-DEV-3472
        self.commit_mac_icon()
        for build in (self.run_package, self.run_profiling):
            self.calls.clear()
            app = build()
            self.assertEqual((app / "Contents/Resources/Assets.car").read_bytes(), b"compiled")
            self.assertEqual(plistlib.loads((app / "Contents/Info.plist").read_bytes()),
                             {"CFBundleIconFile": "icon.icns", "CFBundleName": "x", "CFBundleIconName": "AppIcon"})
            self.assertEqual(self.icon_layers, {"tile.png": b"tile", "wheel.png": b"synthetic icon"})
            commands = [command for command, _ in self.calls]
            self.assertEqual(commands[0], ["/usr/bin/xcrun", "--find", "actool"])  # before the long build
            compiled = next(number for number, command in enumerate(commands) if command[:2] == ["/usr/bin/xcrun", "actool"])
            for option, value in (("--app-icon", "AppIcon"), ("--platform", "macosx"), ("--minimum-deployment-target", "13.0")):
                self.assertEqual(commands[compiled][commands[compiled].index(option) + 1], value)
            self.assertLess(compiled, next(number for number, command in enumerate(commands) if command[0] == "/usr/bin/codesign"))
        self.assertFalse((self.repo / package.MAC_ICON / "Assets" / package.MAC_ICON_WHEEL).exists())  # only the temporary copy

    def test_a_mac_package_without_actool_or_its_result_fails_and_installs_nothing(self) -> None:  # ARC-DEV-3472
        self.commit_mac_icon()
        self.actool = 72
        with self.assertRaisesRegex(package.PackageError, "actool is missing: the macOS icon needs Xcode 26(.|\n)*unable to find utility"):
            self.run_package()
        self.assertEqual(len(self.calls), 1)
        self.actool, self.assets = 0, False
        with self.assertRaisesRegex(package.PackageError, "made no Assets.car(.|\n)*actool notice"):
            self.run_package()
        self.assertFalse((self.root / "out" / "macos").exists())

    def test_windows_and_older_commits_need_no_actool(self) -> None:  # ARC-DEV-3472
        self.actool = 72
        self.commit_viewer_files()
        self.assertFalse((self.run_package() / "Contents/Resources/Assets.car").exists())
        self.commit_mac_icon()
        self.run_package(platform="win")
        self.assertNotIn("/usr/bin/xcrun", [command[0] for command, _ in self.calls])

    def test_the_repositorys_mac_icon_names_exactly_its_tiles_and_the_wheel(self) -> None:  # ARC-DEV-3468
        folder = package.ROOT / package.MAC_ICON
        text = (folder / "icon.json").read_text()
        json.loads(text)
        tiles = {path.name for path in (folder / "Assets").iterdir()}
        self.assertEqual(tiles, {"tile-iron.png", "tile-parchment.png"})
        self.assertEqual(set(re.findall(r'"([^"]+\.png)"', text)), tiles | {package.MAC_ICON_WHEEL})

    def test_the_repository_names_its_own_app_icon_for_every_package_preset(self) -> None:
        project = (package.ROOT / package.PROJECT / "project.godot").read_text()
        self.assertEqual(project.splitlines().count(package.ICON_SETTING), 1)
        self.assertEqual((package.ROOT / package.APP_ICON).read_bytes()[:8], b"\x89PNG\r\n\x1a\n")
        presets = (package.ROOT / package.PROJECT / "export_presets.cfg").read_text()
        # A preset's own icon would override the project's setting.
        self.assertNotRegex(presets, r'application/(icon|liquid_glass_icon)="[^"]')

    def test_both_projects_show_the_project_icon_and_the_same_splash(self) -> None:  # ARC-DEV-3467
        projects = [package.ROOT / package.PROJECT, package.ROOT / "tools/terrain-viewer/Godot"]
        for project in projects:
            lines = (project / "project.godot").read_text().splitlines()
            for line in ('config/icon="res://ProjectArt/icon.png"', 'boot_splash/image="res://ProjectArt/splash.png"',
                         "boot_splash/bg_color=Color(0.06, 0.05, 0.04, 1)"):
                self.assertEqual(lines.count(line), 1, line)
            self.assertTrue((project / "ProjectArt/.gdignore").is_file())
        icon, splash = ([(project / "ProjectArt" / name).read_bytes() for project in projects] for name in ("icon.png", "splash.png"))
        self.assertEqual(icon, [(package.ROOT / "icon.png").read_bytes()] * 2)
        self.assertEqual(splash[0], splash[1])
        self.assertEqual(struct.unpack(">II", splash[0][16:24]), (1600, 1600))

    def test_the_package_keeps_many_logs_in_its_own_user_folder(self) -> None:
        """ARC-DEV-2285: the package has its own user folder (no smoke viewer writes there) and Godot's default of five logs
        is raised for it, so the log of an incident survives many launches."""
        project = (package.ROOT / package.PROJECT / "project.godot").read_text()
        self.assertEqual(project.count('config/custom_user_dir_name.steamwoven_package="Arcanum Steamwoven Game"\n'), 1)
        self.assertEqual(project.count("file_logging/max_log_files.steamwoven_package=100\n"), 1)

    def test_every_text_font_and_its_licence_are_placed_together_in_the_extracted_project(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder)
            for path, _ in package.text_font_files():
                (source / path).parent.mkdir(parents=True, exist_ok=True)
                (source / path).write_bytes(path.name.encode())
            package.place_text_font(source)
            target = source / package.PROJECT / package.TEXT_FONT_TARGET
            self.assertEqual({file.name for file in target.iterdir()}, {shipped for _, shipped in package.text_font_files()})
            self.assertEqual(len(list(target.iterdir())), len(package.TEXT_FONTS) + len({font for font, _, _ in package.TEXT_FONTS}))
            (source / package.TEXT_FONT_ROOT / "yrsa" / "OFL.txt").unlink()  # a font must not ship without its licence
            with self.assertRaisesRegex(package.PackageError, "licence and the font ship together"):
                package.place_text_font(source)

    def test_a_commit_with_only_some_font_folders_places_those(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder)
            place = source / package.TEXT_FONT_ROOT / "alegreya"
            place.mkdir(parents=True)
            (place / "Alegreya[wght].ttf").write_bytes(b"f"); (place / "OFL.txt").write_bytes(b"l")
            package.place_text_font(source)
            target = source / package.PROJECT / package.TEXT_FONT_TARGET
            self.assertEqual({file.name for file in target.iterdir()}, {"alegreya-wght.bin", "alegreya-OFL.txt"})

    def test_the_committed_fonts_and_licences_are_the_files_candidates_json_names(self) -> None:
        import hashlib, json
        data = json.loads((package.ROOT / "tools/font_pilot/candidates.json").read_text())
        for candidate in data["candidates"]:
            folder = package.ROOT / package.TEXT_FONT_ROOT / candidate["id"]
            self.assertEqual(hashlib.sha256((folder / Path(candidate["path"]).name).read_bytes()).hexdigest(), candidate["sha256"], candidate["id"])
            self.assertEqual(hashlib.sha256((folder / "OFL.txt").read_bytes()).hexdigest(), candidate["license_sha256"], candidate["id"])
        folders = {name: font for font, name, _ in package.TEXT_FONTS}
        for candidate in data["interface_candidates"]:  # ARC-UI-6554: every one is a variant of a place
            name = Path(candidate["path"]).name
            folder = package.ROOT / package.TEXT_FONT_ROOT / folders.pop(name)
            readme = (folder / "README.md").read_text()
            for file, digest in ((name, candidate["sha256"]), ("OFL.txt", candidate["license_sha256"])):
                self.assertEqual(hashlib.sha256((folder / file).read_bytes()).hexdigest(), digest, candidate["id"])
                self.assertIn(f"| `{file}` | `{digest}` |", readme, candidate["id"])
        self.assertEqual(sorted(folders.values()), sorted([
            "alegreya", "gentium", "grenze", "yrsa",  # the general text's own
            "anton", "besley", "courierprime", "gelasio", "leaguegothic", "manufacturingconsent", "marckscript", "smythe"]))  # the writings of the gamepad

    def test_a_commit_without_the_font_folder_places_nothing(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            package.place_text_font(Path(folder))
            self.assertFalse((Path(folder) / package.PROJECT / package.TEXT_FONT_TARGET).exists())

    def test_the_repository_exports_the_text_font_folder_in_every_package_preset(self) -> None:
        for project in (package.PROJECT, Path("tools/terrain-viewer/Godot")):  # the packages (mac, win, profiling, linux) and the export gates' build
            presets = (package.ROOT / project / "export_presets.cfg").read_text()
            self.assertEqual(presets.count("include_filter="), 4 if project == package.PROJECT else 1)
            self.assertEqual(presets.count(f'include_filter="{package.TEXT_FONT_TARGET}/*,{package.pad_kit.TARGET}/*"'), presets.count("include_filter="), project)
        for _, _, name in package.TEXT_FONTS:
            self.assertFalse(name.endswith((".ttf", ".otf")))  # a font extension would be imported and not exported as a file

    def test_the_export_gates_place_the_same_fonts_before_the_export_and_remove_them(self) -> None:
        """ARC-DEV-6587: without them the gates' exported self-test offers no text font, which no player's package does."""
        script = (package.ROOT / "tools/terrain-viewer/Godot/tools/validate-macos.sh").read_text()
        command = '"$candidate_root/tools/local_dev/text_fonts.py" "$candidate_root" tools/terrain-viewer/Godot\n'
        self.assertEqual(script.count(command), 1)
        self.assertLess(script.index("run_log source-graphical.log"), script.index(command))
        self.assertLess(script.index(command), script.index("run_log export.log"))
        for target in (package.TEXT_FONT_TARGET, package.pad_kit.TARGET):
            self.assertIn(f"clean -f -d -q -- tools/terrain-viewer/Godot/{target}\n", script)
        tool = package.ROOT / "tools/local_dev/text_fonts.py"
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder)
            shutil.copytree(package.ROOT / package.TEXT_FONT_ROOT, source / package.TEXT_FONT_ROOT)
            run = lambda: subprocess.run([sys.executable, "-B", str(tool), folder, "viewer"], capture_output=True, text=True)
            self.assertEqual(run().returncode, 0)
            self.assertEqual({file.name for file in (source / "viewer" / package.TEXT_FONT_TARGET).iterdir()}, {shipped for _, shipped in package.text_font_files()})
            self.assertFalse((source / "viewer" / package.pad_kit.TARGET).exists())  # a commit without a kit
            (source / package.pad_kit.ROOT).mkdir()
            (source / package.pad_kit.ROOT / "parts.json").write_text("{}")
            self.assertEqual(run().returncode, 0)
            self.assertTrue((source / "viewer" / package.pad_kit.TARGET / "parts.json.bin").is_file())
            (source / package.TEXT_FONT_ROOT / "yrsa" / "OFL.txt").unlink()
            failed = run()
            self.assertEqual(failed.returncode, 1)
            self.assertIn("licence and the font ship together", failed.stderr)

    def test_the_package_holds_the_kit_of_the_gamepad_under_names_Godot_does_not_import(self) -> None:
        kit = package.pad_kit
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder)
            package.place_pad_kit(source)  # a commit without one
            self.assertFalse((source / package.PROJECT).exists())
            shutil.copytree(package.ROOT / kit.ROOT, source / kit.ROOT)
            package.place_pad_kit(source)
            placed = source / package.PROJECT / kit.TARGET
            names = {path.relative_to(placed).as_posix() for path in placed.rglob("*") if path.is_file()}
            self.assertEqual(names, {path.as_posix() + kit.PACKED for path in kit.files(package.ROOT)})
            self.assertLess({"parts.json.bin", "style/base.json.bin", "themes/wood/theme.json.bin", "themes/glass/plate.png.bin"}, names)
            (source / kit.ROOT / "themes/wood/hero.art").write_bytes(b"x")
            with self.assertRaisesRegex(package.PackageError, "hero.art is no file"):
                package.place_pad_kit(source)
        reader = (package.ROOT / "src/Arcanum.Godot/Pad/PadKitFiles.cs").read_text()
        self.assertIn(f'PackageFolder = "{kit.TARGET}", Packed = "{kit.PACKED}"', reader)
        script = (package.ROOT / "tools/local_dev/windows_export.py").read_text()
        self.assertIn("    pad_kit.place(ROOT, project)\n", script)

    def test_the_repository_holds_every_packaged_font_with_its_licence_and_the_viewer_names_the_same_files(self) -> None:
        for path, _ in package.text_font_files():
            self.assertTrue((package.ROOT / path).is_file(), path)
        spec = (package.ROOT / "src/Arcanum.Presentation/AreaHdTextFontSpec.cs").read_text()
        import re
        rows = re.findall(r'new\(HdTextFontChoice\.\w+, "(\w+)", "([^"]+)", "([^"]+)"', spec)
        places = (package.ROOT / "src/Arcanum.Presentation/AreaHdFontPlaces.cs").read_text()
        places += (package.ROOT / "src/Arcanum.Presentation/Pad/PadLetters.cs").read_text()
        rows += re.findall(r'AreaHdFontFile \w+ \{ get; \} = new\("(\w+)", "([^"]+)", "([^"]+)"', places)  # ARC-UI-6533: the fonts of the interface's places
        self.assertEqual(sorted(set(rows)), sorted(package.TEXT_FONTS))  # Cantora One is in both lists

    def test_the_callers_shell_cannot_turn_a_player_build_into_a_profiling_one(self) -> None:
        self.base["ArcanumProfiling"] = "true"
        self.run_package()
        self.assertTrue(all("ArcanumProfiling" not in environment for _, environment in self.calls))

    def test_the_profiling_package_without_the_debug_entitlement_is_refused(self) -> None:
        self.commit_viewer_files()
        for text in ("<plist><dict><key>com.apple.security.cs.allow-jit</key><true/></dict></plist>",
                     "<plist><dict><key>com.apple.security.get-task-allow</key><false/></dict></plist>"):
            self.entitlements = text
            with self.assertRaisesRegex(package.PackageError, "get-task-allow"):
                self.run_profiling()
        self.assertFalse((self.root / "out" / "macos-profiling").exists())

    def test_the_profiling_package_needs_its_preset_and_the_package_name_settings(self) -> None:
        self.commit_viewer_files(presets='[preset.0]\nname="macOS package"\n')
        with self.assertRaisesRegex(package.PackageError, "older than the profiling package"):
            self.run_profiling()  # a commit from before ARC-DEV-3379 has no such preset
        self.commit_viewer_files(project='[application]\nconfig/name.steamwoven_package="Other"\n')
        with self.assertRaisesRegex(package.PackageError, "exactly once"):
            self.run_profiling()
        self.assertEqual(self.calls, [])

    def test_the_profiling_smoke_expects_its_own_user_folder(self) -> None:
        self.commit_viewer_files()
        head = subprocess.check_output(["git", "-C", str(self.repo), "rev-parse", "HEAD"], text=True).strip()
        line = f"ARC-DEV-047 build Arcanum Steamwoven alpha · main {head[:10]} · 2026-10-28 user=/Users/p/Library/Application Support/"
        passes = METAL + "ARC-DEV-4710 start check launcher PASS\nARC-DEV-4710 start check main menu PASS\n"
        self.smoke_text = line + "Arcanum Steamwoven Game\n" + passes
        with self.assertRaisesRegex(package.PackageError, "user folder"):
            self.run_profiling(smoke_folder=self.root)
        self.smoke_text = line + "Arcanum Steamwoven Profiling\n" + passes
        self.run_profiling(smoke_folder=self.root)
        self.assertIn("own user folder Arcanum Steamwoven Profiling", (self.root / "out" / "macos-profiling" / "BUILD.txt").read_text())

    def test_a_profiling_package_behind_the_packaged_commit_is_named_with_the_rebuild_command(self) -> None:  # ARC-DEV-3478
        def commit(message: str) -> str:
            subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", message, "--allow-empty"],
                           cwd=self.repo, check=True, capture_output=True)
            return subprocess.check_output(["git", "-C", str(self.repo), "rev-parse", "HEAD"], text=True).strip()
        old, new = self.commit, commit("next")
        output = self.repo / "artifacts" / "packages"
        profiling = output / package.PROFILING.folder

        def write(folder: Path, held: str) -> None:
            folder.mkdir(parents=True, exist_ok=True)
            (folder / "BUILD.txt").write_text(f"commit {held}\ndate 2026-10-28\n")
        self.assertIsNone(package.stale_profiling(self.repo, output, new), "none installed")
        write(profiling, old)
        self.assertIsNone(package.stale_profiling(self.repo, output, new), "a BUILD.txt without the app is not installed")
        (profiling / package.PROFILING.installed).mkdir()
        warning = package.stale_profiling(self.repo, output, new)
        for words in (f"main {old[:10]}", f"packaged {new[:10]}", "./arcanum package mac --profiling"):
            self.assertIn(words, warning)
        for held, packaged in ((new, new), (new, old)):  # current, and newer than what was packaged
            write(profiling, held)
            self.assertIsNone(package.stale_profiling(self.repo, output, packaged))
        write(profiling, "0" * 40)  # a commit the repository does not have
        self.assertIn("main 0000000000", package.stale_profiling(self.repo, output, new))
        (profiling / "BUILD.txt").unlink()
        self.assertIn("an unknown commit", package.stale_profiling(self.repo, output, new))
        # After a player run the commit is the one in that platform's BUILD.txt; without one there is nothing to compare.
        write(profiling, old)
        mac = package.PLATFORMS["mac"]
        self.assertIsNone(package.stale_profiling_after(self.repo, mac))
        write(output / mac.folder, new)
        self.assertIn(f"packaged {new[:10]}", package.stale_profiling_after(self.repo, mac))
        self.assertIsNone(package.stale_profiling_after(self.root / "no-repository", mac))

    def test_the_builders_option_selects_the_profiling_package(self) -> None:
        for words, platform in ((["mac", "--profiling"], package.PROFILING), (["mac"], package.PLATFORMS["mac"]),
                                (["win"], package.PLATFORMS["win"])):
            with mock.patch.object(package, "package") as built, mock.patch.object(package, "main_checkout", return_value=self.repo), \
                    mock.patch.object(package.signal, "signal"):
                self.assertEqual(package.main(words), 0)
            self.assertIs(built.call_args.args[0], platform)

    def test_profiling_is_for_mac_only(self) -> None:
        with mock.patch("sys.stderr", new_callable=io.StringIO) as output, self.assertRaises(SystemExit) as stopped:
            package.main(["win", "--profiling"])
        self.assertEqual(stopped.exception.code, 2)
        self.assertIn("mac only", output.getvalue())

    def test_the_windows_build_is_checked_by_its_files_zipped_and_installed(self) -> None:
        installed = self.run_package(smoke_folder=self.root, platform="win")
        self.assertEqual([Path(command[0]).name for command, _ in self.calls], ["dotnet", "dotnet", "Godot", "Godot", "Godot"])  # no signing, no smoke
        export = self.calls[3][0]
        self.assertEqual(export[-2:-1], ["Windows package"])
        self.assertEqual(Path(export[-1]).name, "Arcanum Steamwoven.exe")
        self.assertEqual(installed, self.root / "out" / "windows" / "Arcanum Steamwoven Windows x64.zip")
        with zipfile.ZipFile(installed) as archive:
            names = sorted(archive.namelist())
        self.assertTrue(all(name.startswith("Arcanum Steamwoven/") for name in names))
        self.assertIn("Arcanum Steamwoven/Arcanum Steamwoven.exe", names)
        self.assertIn("Arcanum Steamwoven/Arcanum Steamwoven.pck", names)
        self.assertIn("Arcanum Steamwoven/data_Arcanum.TerrainViewer_windows_x86_64/coreclr.dll", names)
        build = (self.root / "out" / "windows" / "BUILD.txt").read_text()
        self.assertIn(f"commit {self.commit}", build)
        self.assertIn("product Arcanum Steamwoven Windows x64.zip", build)
        self.assertIn("smoke NOT RUN", build)
        self.calls.clear()
        self.run_package(platform="win")
        self.assertEqual(sorted(path.name for path in (self.root / "out" / "windows").iterdir()),
                         ["Arcanum Steamwoven Windows x64.zip", "BUILD.txt", "README.md", "previous"])
        self.assertTrue((self.root / "out" / "windows" / "previous" / "Arcanum Steamwoven Windows x64.zip").is_file())

    def test_the_linux_build_is_checked_packed_with_its_texts_and_installed(self) -> None:  # ARC-DEV-7039
        findings: list[str] = []
        from tools.local_dev import release_check
        with mock.patch.object(release_check, "check_product", side_effect=lambda *_: findings) as checked:
            installed = self.run_package(smoke_folder=self.root, platform="linux")
            self.assertEqual([Path(command[0]).name for command, _ in self.calls], ["dotnet", "dotnet", "Godot", "Godot", "Godot"])  # no signing, no smoke
            self.assertEqual(Path(self.calls[3][0][-1]).name, "Arcanum Steamwoven.x86_64")
            self.assertEqual(installed, self.root / "out" / "linux" / "Arcanum Steamwoven Linux x86_64.tar.gz")
            self.assertEqual(checked.call_args.args[1:3], ("linux", self.commit))
            with tarfile.open(installed) as archive:
                texts = {name: archive.extractfile(f"Arcanum Steamwoven/{name}").read().decode() for name in ("BUILD.txt", "README.txt", "licences/dotnet-LICENSE.txt", "ffmpeg/ffmpeg")}
                modes = {member.name.split("/", 1)[1]: member.mode for member in archive.getmembers() if member.isfile()}
            self.assertEqual((modes["Arcanum Steamwoven.x86_64"], modes["install.sh"], modes["Arcanum Steamwoven.pck"], modes["icon.png"]), (0o755, 0o755, 0o644, 0o644))
            self.assertIn("Unpack it.", texts["README.txt"])
            self.assertEqual(texts["licences/dotnet-LICENSE.txt"], "linux-x64 LICENSE.TXT\n")
            beside = (self.root / "out" / "linux" / "BUILD.txt").read_text()
            for text in (texts["BUILD.txt"], beside):
                for line in (f"commit {self.commit}", "smoke NOT RUN", "runtime .NET 10.0.16 (linuxbsd_x86_64)", "native files ", "ffmpeg sha256 ffmpeg aa"):
                    self.assertIn(line, text)
            findings.append("save.gsi: a file of the original game's kind")
            with self.assertRaisesRegex(package.PackageError, "may not be passed on: save.gsi"):
                self.run_package(platform="linux")
            self.assertTrue(installed.is_file())

    def test_a_commit_without_the_installer_is_refused_before_the_build(self) -> None:  # ARC-DEV-7041
        (self.repo / linux_package.INSTALLER_SOURCE).unlink()
        subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qam", "older"], cwd=self.repo, check=True, capture_output=True)
        with self.assertRaisesRegex(package.PackageError, "older than ARC-DEV-7041"):
            self.run_package(platform="linux")
        self.assertEqual(self.calls, [])

    def test_a_commit_without_the_linux_preset_is_refused_before_the_build(self) -> None:  # ARC-DEV-7039
        self.commit_viewer_files(presets='name="macOS package"\n')
        with self.assertRaisesRegex(package.PackageError, "older than ARC-DEV-7039"):
            self.run_package(platform="linux")
        self.assertEqual(self.calls, [])

    def test_a_windows_export_with_a_wrong_file_is_refused_and_nothing_installed(self) -> None:
        good = dict(self.windows)
        for change, error in (({"machine": 0x14C}, "x86-64 GUI"), ({"subsystem": 3}, "x86-64 GUI"),
                              ({"name": "Godot Engine"}, "product name"), ({"pack": b"PK\3\4"}, "Godot pack"),
                              ({"feature": "standard"}, "feature"), ({"assemblies": ("GodotSharp.dll",)}, "lacks"),
                              ({"data": 0}, "0 .NET data"), ({"data": 2}, "2 .NET data")):
            self.windows = dict(good, **change)
            with self.assertRaisesRegex(package.PackageError, error):
                self.run_package(platform="win")
            self.assertFalse((self.root / "out" / "windows").exists())

    def test_a_package_leaves_the_hd_kit_alone(self) -> None:  # ARC-DEV-6220: the kit is installed by its own command
        tool = self.repo / "tools" / "steamwoven_ui" / "kit" / "kit_install.py"
        tool.parent.mkdir(parents=True)
        tool.write_text("# stub\n")
        for arguments in (["add", str(tool)], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "kit tool"]):
            subprocess.run(["git", *arguments], cwd=self.repo, check=True, capture_output=True)
        self.run_package()
        self.assertTrue(self.calls)
        self.assertFalse([call for call, _ in self.calls if "steamwoven" in " ".join(call[1:]).replace("Arcanum Steamwoven", "").replace("Arcanum.Steamwoven", "")])
        self.assertFalse((self.repo / "local").exists())

    def test_a_failed_step_names_its_log(self) -> None:
        def failing(command, cwd, environment, log, minutes) -> int:
            log.write_text("error CS0001: broken\n")
            return 1
        with self.assertRaisesRegex(package.PackageError, r"step restore FAILED exit=1 log=.*restore\.log\nerror CS0001"):
            package.package(package.PLATFORMS["mac"], root=self.repo, output=self.root / "out", ref="HEAD", fetch=False, smoke=False,
                            keep_work=False, runner=failing, base=self.base)

    def test_a_command_that_cannot_start_is_a_failed_step(self) -> None:
        log = self.root / "missing.log"
        self.assertEqual(package.run_logged([str(self.root / "no-such-tool")], self.root, {}, log, None), 127)
        self.assertIn("could not start", log.read_text())

    def test_a_ref_that_is_not_a_commit_is_refused(self) -> None:
        with self.assertRaises(package.PackageError):
            package.resolve(self.repo, "no-such-branch")


if __name__ == "__main__":
    unittest.main()
