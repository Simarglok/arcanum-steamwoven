"""ARC-DEV-5808: the arm64 template, the search for Intel parts, the README and the disk image (a small real one, on the Mac)."""
from __future__ import annotations

import os
from pathlib import Path
import signal
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest import mock
import zipfile

from tools.local_dev import mac_image, package
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

PLIST = (b"<array>\n\t<string>arm64</string>\n\t<string>x86_64</string>\n</array>\n<dict>\n\t<key>arm64</key>\n\t<string>$min_version_arm64</string>\n"
         b"\t<key>x86_64</key>\n\t<string>$min_version_x86_64</string>\n</dict>\n")


def macho(cpu: int) -> bytes:
    return b"\xcf\xfa\xed\xfe" + struct.pack("<I", cpu) + bytes(56)


def assembly(machine: int) -> bytes:
    return b"MZ" + bytes(0x3A) + struct.pack("<I", 0x40) + b"PE\0\0" + struct.pack("<H", machine) + bytes(8)


class Case(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()


class ArchitectureTests(Case):
    def test_only_arm64_code_passes(self) -> None:
        app = self.root / "x.app"
        data = app / "Contents/Resources/data_Game_macos_arm64"
        data.mkdir(parents=True)
        for name, content in (("a.dylib", macho(0x0100000C)), ("il.dll", assembly(0x014C)), ("r2r.dll", assembly(0xAA64 ^ 0x4644)), ("text.json", b"{}"), ("empty", b"")):
            (data / name).write_bytes(content)
        (app / "Contents/Info.plist").write_bytes(b"arm64")
        mac_image.check_arm64(app)
        for name, content in (("intel.dylib", macho(0x01000007)), ("fat", b"\xca\xfe\xba\xbe" + bytes(60)), ("fat64", b"\xca\xfe\xba\xbf" + bytes(60)),
                              ("r2r-intel.dll", assembly(0x8664 ^ 0x4644)), ("win.dll", assembly(0x8664))):
            (data / name).write_bytes(content)
            with self.subTest(name), self.assertRaisesRegex(mac_image.ImageError, f"1 parts: Contents/Resources/data_Game_macos_arm64/{name}"):
                mac_image.check_arm64(app)
            (data / name).unlink()
        other = app / "Contents/Resources/data_Game_macos_x86_64"
        other.mkdir()
        with self.assertRaisesRegex(mac_image.ImageError, "data_Game_macos_x86_64"):
            mac_image.check_arm64(app)
        other.rmdir()
        (app / "Contents/Info.plist").write_bytes(b"x86_64")
        with self.assertRaisesRegex(mac_image.ImageError, "Info.plist names x86_64"):
            mac_image.check_arm64(app)

    def template(self, plist: bytes = PLIST) -> Path:
        path = self.root / "macos.zip"
        with zipfile.ZipFile(path, "w") as archive:
            archive.writestr("macos_template.app/Contents/Info.plist", plist)
            archive.writestr("macos_template.app/Contents/Resources/icon.icns", b"icon")
            for kind in ("debug", "release"):
                program = zipfile.ZipInfo(f"macos_template.app/Contents/MacOS/godot_macos_{kind}.universal")
                program.external_attr = 0o100755 << 16
                archive.writestr(program, kind.encode())
        return path

    def test_the_template_keeps_one_program_and_names_no_intel(self) -> None:
        def lipo(command, **_options):
            self.assertEqual((command[0], command[2:5]), ("/usr/bin/lipo", ["-thin", "arm64", "-output"]))
            Path(command[5]).write_bytes(b"thin " + Path(command[1]).read_bytes())
        target = self.root / "arm.zip"
        with mock.patch.object(mac_image.subprocess, "run", lipo):
            mac_image.arm_template(self.template(), target, "debug", self.root / "work")
            with zipfile.ZipFile(target) as archive:
                programs = [item for item in archive.infolist() if "/MacOS/" in item.filename]
                self.assertEqual([item.filename for item in programs], ["macos_template.app/Contents/MacOS/godot_macos_debug.arm64"])
                self.assertEqual(programs[0].external_attr >> 16, 0o100755)
                self.assertEqual(archive.read(programs[0]), b"thin debug")
                plist = archive.read("macos_template.app/Contents/Info.plist")
            self.assertNotIn(b"x86_64", plist)
            self.assertEqual(plist.count(b"arm64"), 3)
            self.assertEqual(list((self.root / "work").iterdir()), [])
            with self.assertRaisesRegex(mac_image.ImageError, "not the known one"):
                mac_image.arm_template(self.template(b"other"), target, "debug", self.root / "work")
        with self.assertRaisesRegex(mac_image.ImageError, "no arm64 export template"):
            mac_image.arm_template(self.root / "none.zip", target, "debug", self.root / "work")


class ReadmeTests(unittest.TestCase):
    def test_the_players_instruction_is_the_source_and_says_what_a_player_needs(self) -> None:
        text = mac_image.readme((package.ROOT / package.INSTRUCTION).read_text(encoding="utf-8"))
        for words in ("Apple Silicon", "Intel", "onto Applications", "click Done", "System Settings", "Privacy & Security", "Open Anyway", "once for each new version",
                      "macOS 27", "https://support.apple.com/"):
            self.assertIn(words, text)
        for mark in ("**", "`", "<!--", "]("):
            self.assertNotIn(mark, text)
        for bad in ("terminal", "xattr", "spctl", "codesign", "sudo", "anywhere", "gatekeeper"):
            self.assertNotIn(bad, text.lower())
        positions = [text.index(words) for words in ("onto Applications", "click Done", "System Settings", "Privacy & Security", "Click Open Anyway")]
        self.assertEqual(positions, sorted(positions))

    def test_a_text_without_the_marks_or_with_other_characters_is_refused(self) -> None:
        start, end = mac_image.README_START, mac_image.README_END
        for text, error in (("x", "no part marked"), (f"{start}{start}x{end}", "no part marked"), (f"{start}a \N{RIGHTWARDS ARROW} b{end}", "plain ASCII")):
            with self.assertRaisesRegex(mac_image.ImageError, error):
                mac_image.readme(text)


@unittest.skipUnless(sys.platform == "darwin", "hdiutil is macOS's")
class ImageTests(Case):
    def setUp(self) -> None:
        super().setUp()
        self.app = self.root / "Small Game.app"
        (self.app / "Contents/MacOS").mkdir(parents=True)
        (self.app / "Contents/MacOS/Small Game").write_text("#!/bin/sh\n")
        (self.app / "Contents/MacOS/Small Game").chmod(0o755)
        (self.app / "Contents/Resources").mkdir()
        (self.app / "Contents/Resources/link").symlink_to("../MacOS")
        (self.app / "Contents/Info.plist").write_text('<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleExecutable</key>'
                                                      '<string>Small Game</string><key>CFBundleIdentifier</key><string>org.example.small</string></dict></plist>')
        subprocess.run(["/usr/bin/codesign", "--force", "--sign", "-", str(self.app)], check=True, capture_output=True)
        self.image, self.mount = self.root / "Small.dmg", self.root / "mount"
        self.steps: list[str] = []
        self.failing: str | None = None

    def step(self, name: str, command: list[str]) -> str:
        self.steps.append(name)
        if name == self.failing:
            raise package.PackageError(f"step {name} FAILED")
        done = subprocess.run(command, capture_output=True, text=True, timeout=HANG_GUARD_SECONDS)
        self.assertEqual(done.returncode, 0, done.stderr)
        return done.stdout

    def test_a_real_image_is_made_checked_and_unmounted_also_after_a_failure(self) -> None:
        mac_image.make(self.app, "text\n", self.image, self.root / "work", self.step)
        self.assertEqual(sorted(path.name for path in (self.root / "work").iterdir()), ["mount"], "the uncompressed image goes")
        self.assertFalse(os.path.ismount(self.root / "work" / "mount"))

        def check(app: Path = self.app, text: str = "text\n") -> None:
            try:
                mac_image.check(self.image, app, text, self.mount, self.step)
            finally:
                self.assertFalse(os.path.ismount(self.mount))
                if self.mount.exists():
                    self.mount.rmdir()  # empty: nothing is mounted there
        check()
        self.assertEqual(self.steps[-3:], ["image-verify", "image-mount", "image-codesign"])
        self.failing = "image-codesign"
        with self.assertRaisesRegex(package.PackageError, "image-codesign"):
            check()
        self.failing = None
        with self.assertRaisesRegex(mac_image.ImageError, "another text"):
            check(text="other\n")
        (self.app / "Contents/MacOS/Small Game").chmod(0o644)
        (self.app / "Contents/new").write_text("x")
        with self.assertRaisesRegex(mac_image.ImageError, "differs in 2 files: Contents/MacOS/Small Game, Contents/new"):
            check()

    def test_a_failed_copy_leaves_no_volume(self) -> None:
        self.failing = "image-copy"
        with self.assertRaisesRegex(package.PackageError, "image-copy"):
            mac_image.make(self.app, "text\n", self.image, self.root / "work", self.step)
        self.assertFalse(os.path.ismount(self.root / "work" / "mount"))
        self.assertFalse(self.image.exists())

    def test_a_stop_while_a_busy_volume_is_unmounted_still_unmounts_it(self) -> None:
        mac_image.make(self.app, "text\n", self.image, self.root / "work", self.step)

        class Stopped(Exception):
            pass

        def stop(_number, _frame) -> None:
            raise Stopped
        before = signal.signal(signal.SIGTERM, stop)
        self.addCleanup(signal.signal, signal.SIGTERM, before)
        real, forced = subprocess.run, []

        def run(command, **options):
            forced.append("-force" in command)
            if len(forced) == 1:
                signal.raise_signal(signal.SIGTERM)
            return real(command, **options)
        held = None
        try:
            with self.assertRaises(Stopped), mac_image.mounted(self.image, self.mount, "image-mount", self.step, "-readonly"):
                held = (self.mount / mac_image.README).open()  # busy: an ordinary detach fails
                patch = mock.patch.object(mac_image.subprocess, "run", run)
                patch.start()
                self.addCleanup(patch.stop)
        finally:
            if held is not None:
                held.close()
        self.assertFalse(os.path.ismount(self.mount))
        self.assertEqual(forced, [False, True])
        self.assertIs(signal.getsignal(signal.SIGTERM), stop)

    def test_a_volume_that_stays_mounted_is_an_error_after_a_forced_try(self) -> None:
        tried: list[list[str]] = []
        with mock.patch.object(mac_image.os.path, "ismount", return_value=True), \
                mock.patch.object(mac_image.subprocess, "run", lambda command, **_options: tried.append(command)), \
                self.assertRaisesRegex(mac_image.ImageError, "still mounted at"):
            mac_image.unmount(self.mount, sleep=lambda _seconds: None)
        self.assertEqual({command[-1] for command in tried}, {str(self.mount)})
        self.assertEqual(["-force" in command for command in tried], [False] * 5 + [True] * 5)


if __name__ == "__main__":
    unittest.main()
