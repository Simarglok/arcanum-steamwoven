"""ARC-DEV-7039: the files, the archive and the README of the Linux package, and the parts of GitHub's start check that need no container."""
from __future__ import annotations

from contextlib import redirect_stderr
import io
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest import mock
import zlib

from tools.local_dev import linux_export, linux_package, linux_start, package, release_check
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS
from tools.local_dev.test_elf_file import elf

DATA = f"data_Arcanum.TerrainViewer_{linux_package.DATA_SYSTEM}"


def export(product: Path) -> None:
    """What Godot's export and package.py leave: programs without the executable bit, as a disk may have lost it."""
    (product / DATA).mkdir(parents=True)
    (product / "ffmpeg").mkdir()
    (product / linux_package.EXECUTABLE).write_bytes(elf(("libc.so.6",), ("GLIBC_2.28",), interpreter="/lib64/ld-linux-x86-64.so.2"))
    (product / linux_package.PACK).write_bytes(b"GDPC" + package.FEATURE.encode())
    for name in linux_package.ASSEMBLIES:
        (product / DATA / name).write_bytes(elf(("libc.so.6",), ("GLIBC_2.27",)) if name.endswith(".so") else b"MZ")
    (product / DATA / "libcoreclrtraceptprovider.so").write_bytes(elf(("liblttng-ust.so.0",)))
    (product / DATA / "libmscordbi.so").write_bytes(elf(("libcoreclr.so",)))
    (product / "ffmpeg" / "ffmpeg").write_bytes(elf(program=True))
    (product / "README.txt").write_text("text")


class LinuxPackageTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.product = self.root / linux_package.NAME
        export(self.product)

    def test_the_export_is_known_by_its_files(self) -> None:
        linux_package.check_export(self.product, package.FEATURE.encode())
        for path, data, error in ((self.product / linux_package.EXECUTABLE, elf(program=True, machine=183), "no x86-64"), (self.product / linux_package.PACK, b"GDPC", "feature"),
                                  (self.product / DATA / "libcoreclr.so", None, "lacks libcoreclr.so")):
            whole = path.read_bytes()
            path.write_bytes(data) if data is not None else path.unlink()
            with self.assertRaisesRegex(linux_package.LinuxError, error):
                linux_package.check_export(self.product, package.FEATURE.encode())
            path.write_bytes(whole)

    def test_every_native_file_is_held_to_the_steam_runtime(self) -> None:
        self.assertEqual(linux_package.check_native(self.product), "native files 6, x86-64, C library 2.28 or later (Steam Runtime 3 has 2.31)")
        for name, data, error in (("libnew.so", elf(("libc.so.6",), ("GLIBC_2.38",)), "libnew.so needs GLIBC 2.38"), ("libother.so", elf(("liblttng-ust.so.0",)), "libother.so needs the library"),
                                  ("libbroken.so", b"\x7fELF", "damaged|not a 64-bit")):
            (self.product / DATA / name).write_bytes(data)
            with self.assertRaisesRegex(linux_package.LinuxError, error):
                linux_package.check_native(self.product)
            (self.product / DATA / name).unlink()

    def test_the_archive_makes_the_programs_executable_and_names_nobody(self) -> None:
        archives = [self.root / name for name in ("one.tar.gz", "two.tar.gz")]
        for archive in archives:
            linux_package.write_archive(self.product, archive, 1_800_000_000)
        self.assertEqual(archives[0].read_bytes(), archives[1].read_bytes())
        with tarfile.open(archives[0]) as tar:
            members = tar.getmembers()
        self.assertEqual({member.name.split("/")[0] for member in members}, {linux_package.NAME})
        self.assertEqual(sorted(member.name.split("/", 1)[1] for member in members if member.isfile() and member.mode == 0o755), [linux_package.EXECUTABLE, "ffmpeg/ffmpeg"])
        self.assertEqual({(member.uid, member.gid, member.uname, member.gname, member.mtime) for member in members}, {(0, 0, "", "", 1_800_000_000)})
        self.assertEqual({member.mode for member in members if member.isdir()}, {0o755})
        (self.product / "link").symlink_to("README.txt")
        with self.assertRaisesRegex(linux_package.LinuxError, "link"):
            linux_package.write_archive(self.product, archives[0], 0)

    def test_the_readme_is_the_marked_part_of_the_player_instruction(self) -> None:
        text = linux_package.readme((package.ROOT / package.INSTRUCTION).read_text(encoding="utf-8"))
        self.assertTrue(text.startswith("Arcanum Steamwoven for SteamOS and Linux") and text.isascii())
        for needed in (linux_package.EXECUTABLE, package.LINUX.installed, f"~/.local/share/{package.USER_FOLDER}", "$XDG_DATA_HOME"):
            self.assertIn(needed, text)
        with self.assertRaises(package.mac_image.ImageError):
            linux_package.readme("no marks")

    def test_the_home_folder_of_githubs_machine_names_nobody_but_is_not_in_our_files(self) -> None:
        with mock.patch.object(release_check.Path, "home", return_value=Path("/home/runner")), mock.patch.object(release_check.pwd, "getpwuid", return_value=mock.Mock(pw_dir="/home/runner", pw_gecos="")):
            identity = release_check.Identity.of_this_machine(package.ROOT)
        self.assertNotIn("/home/runner", identity.secrets)
        self.assertEqual(release_check.personal(b"/home/runner/x", False, identity), [])
        self.assertEqual(release_check.personal(b"/home/runner/x", True, identity), ["a home path"])

    def test_daily_and_release_take_it_as_an_extra(self) -> None:  # ARC-DEV-7041
        self.assertNotIn("linux", package.PLATFORMS)
        self.assertEqual(list(package.EXTRAS), ["linux"])
        self.assertEqual(package.TARGETS["linux"].executable, linux_package.EXECUTABLE)


def screen(width: int, height: int, pixel, depth: int = 24) -> bytes:
    """An X11 window dump as Xvfb writes it."""
    header = [0] * 25
    header[0], header[1], header[2], header[3], header[4], header[5], header[11], header[12], header[19] = 104, 7, 2, depth, width, height, 32, width * 4 + 8, 2
    rows = b"".join(b"".join(bytes(reversed(pixel(x, y))) + b"\0" for x in range(width)) + bytes(8) for y in range(height))
    return struct.pack(">25I", *header) + b"xvf\0" + bytes(24) + rows


class InstallerTests(unittest.TestCase):
    """ARC-DEV-7041: install.sh itself, run by sh in a made-up home folder; only `uname` and `id` are replaced, as this Mac is no Linux."""

    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.home = self.root / "home of a player"
        self.home.mkdir()
        self.user = self.home / ".local" / "share" / package.USER_FOLDER
        (self.user / "saves").mkdir(parents=True)
        (self.user / "saves" / "slot1.json").write_text("my save")
        self.target = self.home / "Games" / linux_package.NAME
        self.entry = self.home / ".local" / "share" / "applications" / "arcanum-steamwoven.desktop"
        self.programs = self.root / "bin"
        self.programs.mkdir()
        self.fake("uname", '[ "$1" = -s ] && echo Linux || echo x86_64')
        self.fake("id", "echo 1000")
        self.unpacked = self.build("one")

    def fake(self, name: str, body: str) -> None:
        (self.programs / name).write_text(f"#!/bin/sh\n{body}\n")
        (self.programs / name).chmod(0o755)

    def build(self, text: str) -> Path:
        product = self.root / text / linux_package.NAME
        export(product)
        (product / linux_package.PACK).write_text(text)
        (product / "licences").mkdir()
        (product / "BUILD.txt").write_text(text)
        linux_package.add_installer(package.ROOT, product)
        linux_package.check_installer(product)
        return product

    def run_it(self, folder: Path, *arguments: str, code: int = 0, **environment: str) -> str:
        done = subprocess.run(["sh", str(folder / "install.sh"), *arguments], capture_output=True, text=True, check=False, cwd=self.root, timeout=HANG_GUARD_SECONDS,
                              env={"HOME": str(self.home), "PATH": f"{self.programs}:/usr/bin:/bin", **environment})
        self.assertEqual((done.returncode, done.stderr), (code, ""), done.stdout)
        self.assertEqual((self.user / "saves" / "slot1.json").read_text(), "my save")
        return done.stdout

    def held(self) -> set[str]:
        return {path.name for path in self.target.iterdir()}

    def test_it_installs_with_a_menu_entry_and_runs_again_with_a_newer_build(self) -> None:
        whole = {path.name for path in self.unpacked.iterdir()}
        self.assertIn(str(self.target), self.run_it(self.unpacked))
        self.assertEqual(self.held(), whole)
        self.assertTrue(os.access(self.target / linux_package.EXECUTABLE, os.X_OK))
        entry = self.entry.read_text()
        for line in ("[Desktop Entry]", "Type=Application", f'Exec="{self.target}/{linux_package.EXECUTABLE}"', f"Icon={self.target}/icon.png", "Terminal=false"):
            self.assertIn(line, entry.splitlines())
        (self.target / "my notes.txt").write_text("mine")
        previous = self.target / "Arcanum Steamwoven previous build"  # what the launcher's update leaves
        export(previous)
        newer = self.build("two")
        (newer / "ffmpeg" / "ffmpeg").rename(newer / "ffmpeg" / "other")
        for _ in range(2):
            self.run_it(newer)
            self.assertEqual(self.held(), whole | {"my notes.txt", previous.name})
            self.assertEqual((self.target / linux_package.PACK).read_text(), "two")
            self.assertEqual([path.name for path in (self.target / "ffmpeg").iterdir()], ["other"])  # exchanged, not laid over
            self.assertEqual([path.name for path in self.target.parent.iterdir()], [self.target.name])
        self.entry.unlink()
        self.run_it(self.target)  # the installed copy repairs its menu entry
        self.assertTrue(self.entry.is_file())
        self.assertEqual((self.target / linux_package.PACK).read_text(), "two")

    def test_it_takes_all_of_it_away_and_nothing_of_the_player(self) -> None:
        other = self.entry.parent / "other.desktop"
        for own_file in (False, True):
            self.run_it(self.unpacked)
            other.write_text("x")
            export(self.target / "Arcanum Steamwoven previous build")
            (self.target / ".arcanum-steamwoven-update" / "new").mkdir(parents=True)
            if own_file:
                (self.target / "my notes.txt").write_text("mine")
            said = self.run_it(self.target, "--remove")
            self.assertIn("saves, settings and bug reports are still in", said)
            self.assertEqual([path.name for path in self.entry.parent.iterdir()], ["other.desktop"])
            if own_file:
                self.assertEqual(self.held(), {"my notes.txt"})
                self.assertIn("were left in", said)
            else:
                self.assertFalse(self.target.parent.exists())
        self.assertTrue((self.unpacked / linux_package.EXECUTABLE).is_file())
        self.run_it(self.unpacked, "--remove")  # once more is no failure

    def test_the_data_folder_of_the_player_is_followed(self) -> None:
        data = self.root / "data"
        self.assertIn(f"{data}/{package.USER_FOLDER}", [self.run_it(self.unpacked, XDG_DATA_HOME=str(data)), self.run_it(self.unpacked, "--remove", XDG_DATA_HOME=str(data))][1])
        self.run_it(self.unpacked, XDG_DATA_HOME="relative")
        self.assertTrue(self.entry.is_file())

    def test_a_step_that_fails_puts_the_old_build_back(self) -> None:
        self.run_it(self.unpacked)
        before = {path.relative_to(self.target): path.read_bytes() for path in self.target.rglob("*") if path.is_file()}
        newer = self.build("two")
        # The move number N fails, for every N; a copy that fails is the full disk. The ones that put back go through.
        for program, count in (("cp", 9), ("mv", 19)):
            for number in (1, 2, count // 2, count // 2 + 1, count):
                counter = self.root / "counter"
                counter.write_text("0")
                self.fake(program, f'n=$(($(cat "{counter}") + 1)); echo $n > "{counter}"; [ $n != {number} ] || exit 1; exec /bin/{program} "$@"')
                said = self.run_it(newer, code=1)
                self.assertRegex(said, "Nothing was changed|the one before is back")
                self.assertEqual({path.relative_to(self.target): path.read_bytes() for path in self.target.rglob("*") if path.is_file()}, before, (program, number))
                self.assertEqual([path.name for path in self.target.parent.iterdir()], [self.target.name])
            (self.programs / program).unlink()
        self.run_it(newer)
        self.assertEqual((self.target / linux_package.PACK).read_text(), "two")

    def test_a_run_that_was_killed_in_the_exchange_loses_no_old_build(self) -> None:
        files = lambda: {path.relative_to(self.target): path.read_bytes() for path in self.target.rglob("*") if path.is_file()}
        self.run_it(self.unpacked)
        before, newer, counter = files(), self.build("two"), self.root / "counter"
        for number in (1, 2, 8, 9, 10, 14, 18, 19):
            counter.write_text("0")
            above = "$(ps -o ppid= -p $PPID) " if number < 19 else ""  # the entries are moved in a subshell of install.sh; the last move is its own, and above it is this test
            self.fake("mv", f'n=$(($(cat "{counter}") + 1)); echo $n > "{counter}"; [ $n != {number} ] || {{ kill -KILL {above}$PPID; exit 1; }}; exec /bin/mv "$@"')
            subprocess.run(["sh", str(newer / "install.sh")], capture_output=True, check=False, cwd=self.root, timeout=HANG_GUARD_SECONDS, env={"HOME": str(self.home), "PATH": f"{self.programs}:/usr/bin:/bin"})
            self.assertTrue((self.target.parent / ".arcanum-steamwoven-install").is_dir(), f"killed at {number}")
            (self.programs / "mv").unlink()
            self.fake("cp", "exit 1")
            self.assertIn("Nothing was changed", self.run_it(newer, code=1))
            self.assertEqual(files(), before, number)
            (self.programs / "cp").unlink()
        self.run_it(newer)
        self.assertEqual((self.target / linux_package.PACK).read_text(), "two")

    def test_a_run_that_was_killed_while_it_tidied_up_keeps_the_new_build(self) -> None:
        self.run_it(self.unpacked)
        newer, work, counter = self.build("two"), self.target.parent / ".arcanum-steamwoven-install", self.root / "counter"
        counter.write_text("0")
        self.fake("rm", f'n=$(($(cat "{counter}") + 1)); echo $n > "{counter}"; [ $n != 2 ] || {{ /bin/rm "{work}"/*/"{linux_package.PACK}"; kill -KILL $PPID; exit 1; }}; exec /bin/rm "$@"')
        subprocess.run(["sh", str(newer / "install.sh")], capture_output=True, check=False, cwd=self.root, timeout=HANG_GUARD_SECONDS, env={"HOME": str(self.home), "PATH": f"{self.programs}:/usr/bin:/bin"})
        (self.programs / "rm").unlink()
        self.assertTrue((work / "done" / "BUILD.txt").is_file() and not (work / "done" / linux_package.PACK).exists())
        for folder in (self.target, newer):
            self.run_it(folder)
            self.assertEqual({(self.target / name).read_text() for name in (linux_package.PACK, "BUILD.txt")}, {"two"})
        self.assertFalse(work.exists())

    def test_what_it_refuses_changes_nothing(self) -> None:
        (self.unpacked / "icon.png").rename(self.root / "icon.png")
        self.assertIn("does not hold the whole game", self.run_it(self.unpacked, code=1))
        (self.root / "icon.png").rename(self.unpacked / "icon.png")
        self.assertIn("Use:", self.run_it(self.unpacked, "--delete", code=1))
        self.fake("id", "echo 0")
        self.assertIn("without sudo", self.run_it(self.unpacked, code=1))
        self.fake("id", "echo 1000")
        self.fake("uname", "echo Linux")
        self.assertIn("x86-64 processor", self.run_it(self.unpacked, code=1))
        self.fake("uname", '[ "$1" = -s ] && echo Linux || echo x86_64')
        self.assertFalse((self.home / "Games").exists())
        elsewhere = self.root / "elsewhere"
        elsewhere.mkdir()
        self.target.parent.mkdir()
        self.target.symlink_to(elsewhere)
        for arguments in ((), ("--remove",)):
            self.assertIn("is a link", self.run_it(self.unpacked, *arguments, code=1))
        self.assertEqual(list(elsewhere.iterdir()), [])
        self.assertFalse(self.entry.exists())

    @unittest.skipUnless(sys.platform == "linux", "needs /proc")
    def test_a_running_game_is_not_exchanged(self) -> None:
        self.run_it(self.unpacked)
        program = self.target / linux_package.EXECUTABLE
        shutil.copyfile(shutil.which("bash"), program)  # one that runs under another name; the sleep of a new Ubuntu does not
        program.chmod(0o755)
        game = subprocess.Popen([str(program), "-c", "echo ready; read line"], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        try:
            self.assertEqual(game.stdout.readline(), b"ready\n")
            for arguments in ((), ("--remove",)):
                self.assertIn("The game is running", self.run_it(self.unpacked, *arguments, code=1))
        finally:
            game.kill()
            game.communicate()
        self.run_it(self.unpacked, "--remove")

    def test_its_list_is_what_the_package_holds(self) -> None:
        (self.unpacked / "new file").write_text("x")
        with self.assertRaisesRegex(linux_package.LinuxError, "not what the package holds: new file"):
            linux_package.check_installer(self.unpacked)


class LinuxStartTests(unittest.TestCase):
    def test_the_screen_becomes_a_picture(self) -> None:
        width, height, pixels = linux_start.picture(screen(3, 2, lambda x, y: (x, y, 9)))
        self.assertEqual((width, height, pixels), (3, 2, bytes([0, 0, 9, 1, 0, 9, 2, 0, 9, 0, 1, 9, 1, 1, 9, 2, 1, 9])))
        image = linux_start.png(width, height, pixels)
        self.assertEqual((image[:8], struct.unpack(">II", image[16:24])), (b"\x89PNG\r\n\x1a\n", (3, 2)))
        self.assertEqual(zlib.decompress(image[41:-16])[:10], b"\0" + pixels[:9])
        for bad in (screen(3, 2, lambda x, y: (0, 0, 0), depth=8), screen(3, 2, lambda x, y: (0, 0, 0))[:-30]):
            with self.assertRaises(ValueError):
                linux_start.picture(bad)

    def test_an_empty_screen_is_no_picture(self) -> None:
        self.assertFalse(linux_start.drawn(bytes(300_000)))
        self.assertTrue(linux_start.drawn(bytes(range(256)) * 1000))

    def test_a_lost_library_is_named_and_the_tracer_is_not(self) -> None:
        listing = ("FILE /g/libcoreclrtraceptprovider.so\n\tliblttng-ust.so.0 => not found\n\tlibc.so.6 => /lib/libc.so.6 (0x1)\n"
                   "FILE /g/libx.so\n\tlibicu.so.74 => not found\n\t/g/libx.so: /lib/libc.so.6: version `GLIBC_2.38' not found (required by /g/libx.so)\n")
        self.assertEqual(linux_start.missing_libraries(listing), ["libx.so needs libicu.so.74", "libx.so needs /g/libx.so:"])

    def test_both_refuse_another_machine(self) -> None:
        with redirect_stderr(io.StringIO()), mock.patch("sys.platform", "darwin"):
            self.assertEqual((linux_export.main(), linux_start.main()), (2, 2))

    def test_the_build_sees_only_the_pinned_sdk(self) -> None:
        with tempfile.TemporaryDirectory() as name:
            machine = Path(name) / "machine"
            for file in ("dotnet", "sdk/10.0.405/a", "sdk/11.0.101/a", "host/fxr/10.0.16/a", "host/fxr/11.0.1/a", "shared/Microsoft.NETCore.App/10.0.16/a", "shared/Microsoft.NETCore.App/11.0.1/a",
                         "sdk/10.0.100/a", "packs/Microsoft.NETCore.App.Ref/10.0.16/a", "packs/Microsoft.NETCore.App.Ref/11.0.1/a", "sdk-manifests/a"):
                (machine / file).parent.mkdir(parents=True, exist_ok=True)
                (machine / file).touch()
            own = linux_export.own_sdk(machine, "10.0.405", Path(name) / "own")
            self.assertEqual(sorted(path.relative_to(own).as_posix() for path in own.rglob("*") if path.is_file()),
                             ["dotnet", "host/fxr/10.0.16/a", "packs/Microsoft.NETCore.App.Ref/10.0.16/a", "sdk-manifests/a", "sdk/10.0.405/a", "shared/Microsoft.NETCore.App/10.0.16/a"])

    def test_only_the_templates_of_an_x86_64_linux_are_unpacked(self) -> None:
        names = ["templates/version.txt", "templates/linux_release.x86_64", "templates/linux_debug.x86_64", "templates/linux_release.arm64", "templates/macos.zip"]
        self.assertEqual(linux_export.templates_wanted(names), names[:3])


if __name__ == "__main__":
    unittest.main()
