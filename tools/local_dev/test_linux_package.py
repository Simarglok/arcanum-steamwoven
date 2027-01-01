"""ARC-DEV-7039: the files, the archive and the README of the Linux package, and the parts of GitHub's start check that need no container."""
from __future__ import annotations

from contextlib import redirect_stderr
import io
from pathlib import Path
import struct
import tarfile
import tempfile
import unittest
from unittest import mock
import zlib

from tools.local_dev import linux_export, linux_package, linux_start, package, release_check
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

    def test_daily_and_release_do_not_take_it_yet(self) -> None:  # #7041
        self.assertNotIn("linux", package.PLATFORMS)
        self.assertEqual(package.TARGETS["linux"].executable, linux_package.EXECUTABLE)


def screen(width: int, height: int, pixel, depth: int = 24) -> bytes:
    """An X11 window dump as Xvfb writes it."""
    header = [0] * 25
    header[0], header[1], header[2], header[3], header[4], header[5], header[11], header[12], header[19] = 104, 7, 2, depth, width, height, 32, width * 4 + 8, 2
    rows = b"".join(b"".join(bytes(reversed(pixel(x, y))) + b"\0" for x in range(width)) + bytes(8) for y in range(height))
    return struct.pack(">25I", *header) + b"xvf\0" + bytes(24) + rows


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
