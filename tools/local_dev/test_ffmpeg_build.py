"""ARC-DEV-5787: the pins, archive checks and output checks of ffmpeg_build.py, on synthetic files (no download, no build, no movie)."""
from __future__ import annotations

import contextlib
from dataclasses import replace
import hashlib
import io
import json
from pathlib import Path
import re
import struct
import tarfile
import tempfile
import unittest
from unittest import mock

from tools.local_dev import ffmpeg_build as fb
from tools.local_dev import tidy
from tools.local_dev.test_elf_file import elf


def pe(dlls: list[str], machine: int = 0x8664, subsystem: int = 3, delayed: int = 0) -> bytes:
    """A minimal PE32+ image: one section at address 0x1000 that holds the import table."""
    names, body = b"", bytearray(20 * (len(dlls) + 1))
    for index, dll in enumerate(dlls):
        struct.pack_into("<IIIII", body, 20 * index, 1, 0, 0, 0x1000 + len(body) + len(names), 1)
        names += dll.encode() + b"\0"
    body += names
    optional = bytearray(112 + 16 * 8)
    struct.pack_into("<H", optional, 0, 0x20B)
    struct.pack_into("<H", optional, 68, subsystem)
    struct.pack_into("<I", optional, 108, 16)
    struct.pack_into("<II", optional, 120, 0x1000, len(body))
    struct.pack_into("<I", optional, 112 + 13 * 8, delayed)
    dos = bytearray(0x40)
    dos[:2] = b"MZ"
    struct.pack_into("<I", dos, 0x3C, 0x40)
    head = bytes(dos) + b"PE\0\0" + struct.pack("<HHIIIHH", machine, 1, 0, 0, 0, len(optional), 0) + bytes(optional)
    head += struct.pack("<8sIIII", b".rdata", len(body), 0x1000, len(body), 0x400) + bytes(16)
    return head.ljust(0x400, b"\0") + bytes(body)


def member(name: str, kind: bytes = tarfile.REGTYPE, link: str = "") -> tarfile.TarInfo:
    info = tarfile.TarInfo(name)
    info.type, info.linkname = kind, link
    return info


class ConfigureTests(unittest.TestCase):
    def test_no_platform_asks_for_a_gpl_nonfree_or_version3_part_or_a_library(self):
        for build in (platform.build for platform in fb.PLATFORMS.values()):
            line = fb.configure_line(build)
            for option in (*fb.FORBIDDEN_OPTIONS, "--enable-lib"):
                self.assertNotIn(option, line)
            for option in ("--disable-everything", "--disable-autodetect", "--disable-network", "--disable-doc"):
                self.assertIn(option, build.configure)
            self.assertNotIn("/Users/", line)

    def test_the_mac_programs_are_for_apple_silicon_only(self):  # ARC-DEV-5808
        self.assertEqual(list(fb.configure_lines(fb.PLATFORMS["mac"])), ["arm64"])
        answers = {"-archs": "arm64", "-l": "    minos 13.0\n", "-L": f"x:\n /usr/lib/libSystem.B.dylib (x)\n",
                   "own": "GNU Lesser General Public License either version 2.1 of the License, or (at your option) any later version"}

        def run(command, **_options) -> str:
            tool = Path(command[0]).name
            return "" if tool == "codesign" else answers["own" if tool == "ffmpeg" else command[1]]
        with mock.patch.object(fb, "run", run):
            fb.check_mac_program(Path("/x/ffmpeg"))
            for key, bad, error in (("-archs", "x86_64 arm64", "architectures"), ("-l", "    minos 12.0\n", "minimum macOS"),
                                    ("-L", "x:\n /opt/lib/a.dylib (x)\n", "outside the system"), ("own", "GPL", "does not say")):
                with mock.patch.dict(answers, {key: bad}), self.assertRaisesRegex(fb.BuildError, error):
                    fb.check_mac_program(Path("/x/ffmpeg"))

    def test_the_formats_the_game_asks_for_are_the_ones_built(self):
        source = (fb.REPO / "src/Arcanum.Presentation/Movies/FfmpegMovieSource.cs").read_text(encoding="utf-8")
        formats = set(re.findall(r'"-f", "(\w+)"', source))
        self.assertEqual(formats, {"rawvideo", "s16le"})
        for call in ('"-v", "error", "-nostdin", "-i", path, "-map", "0:v:0", "-f", "rawvideo", "-pix_fmt", "rgba", "-"', '"-f", "s16le", "-ar", "44100", "-ac", "2", "-"',
                     '"-v", "error", "-print_format", "json", "-show_streams", "-show_format", path'):
            self.assertTrue(call in source, "the game's arguments changed: change `compare` and COMPONENTS with them")

    def test_the_documents_hold_the_same_configure_lines_and_pins(self):
        text = (fb.REPO / "docs/workflow/toolchain.md").read_text(encoding="utf-8")
        for platform in fb.PLATFORMS.values():
            for arch, line in fb.configure_lines(platform).items():
                self.assertTrue(f"{platform.name} {arch}: configure {line}\n" in text, f"toolchain.md lacks the {platform.name} {arch} configure line")
        for pin in (fb.SOURCE.sha256, fb.COMPILER.sha256):
            self.assertTrue(pin in text, f"toolchain.md lacks {pin}")

    def test_what_configure_decided_is_checked(self):
        config = f'#define FFMPEG_LICENSE "{fb.LICENSE_TEXT}"\n#define CONFIG_GPL 0\n'
        lines = [f"#define CONFIG_{name}_{kind} 1".upper().replace("#DEFINE", "#define") for kind, names in fb.expected_components().items() for name in names]
        components = "\n".join(lines + ["#define CONFIG_H264_DECODER 0"]) + "\n"
        self.assertEqual(fb.check_configuration(config, components), fb.expected_components())
        for bad_config, bad_components in ((config.replace("CONFIG_GPL 0", "CONFIG_GPL 1"), components), (config.replace("LGPL", "GPL"), components),
                                           (config + "#define CONFIG_VERSION3 1\n", components), (config, components + "#define CONFIG_H264_DECODER 1\n"),
                                           (config, components.replace("CONFIG_BINK_DEMUXER 1", "CONFIG_BINK_DEMUXER 0"))):
            with self.assertRaises(fb.BuildError):
                fb.check_configuration(bad_config, bad_components)


class ArchiveTests(unittest.TestCase):
    def test_paths_and_links_stay_in_the_archives_own_folder(self):
        fb.check_members([member("top", tarfile.DIRTYPE), member("top/a"), member("top/b/include", tarfile.SYMTYPE, "../c/include"),
                          member("top/d", tarfile.SYMTYPE, "a"), member("top/e", tarfile.LNKTYPE, "top/a")], "top")
        for bad in (member("other/a"), member("/top/a"), member("top/../a"), member("top/x", tarfile.SYMTYPE, "../../a"), member("top/x", tarfile.SYMTYPE, "/etc/hosts"),
                    member("top/x", tarfile.SYMTYPE, "../other"), member("top/x", tarfile.LNKTYPE, "a"), member("top/x", tarfile.FIFOTYPE), member("top/x", tarfile.CHRTYPE)):
            with self.assertRaises(fb.BuildError, msg=f"{bad.name} -> {bad.linkname}"):
                fb.check_members([bad], "top")

    def test_a_file_with_another_checksum_is_refused_and_a_bad_download_dropped(self):
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            item = fb.Download("a.tar.xz", "https://example.invalid/a.tar.xz", hashlib.sha256(b"good").hexdigest(), "a")
            (folder / "a.tar.xz").write_bytes(b"bad")
            with self.assertRaisesRegex(fb.BuildError, "pinned"):
                fb.fetch(item, folder)
            (folder / "a.tar.xz").unlink()

            def download(command, **_):
                Path(command[command.index("-o") + 1]).write_bytes(content)
                return ""
            content = b"bad"
            with mock.patch.object(fb, "run", download), self.assertRaisesRegex(fb.BuildError, "dropped"):
                fb.fetch(item, folder)
            self.assertEqual(list(folder.iterdir()), [])
            content = b"good"
            with mock.patch.object(fb, "run", download):
                self.assertEqual(fb.fetch(item, folder).read_bytes(), b"good")

    def test_the_source_is_unpacked_afresh_so_an_edited_tree_is_never_built(self):
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            with tarfile.open(folder / "a.tar.xz", "w:xz") as tar:
                info = member("a/file.c")
                info.size = 4
                tar.addfile(info, io.BytesIO(b"good"))
            item = fb.Download("a.tar.xz", "", "0" * 64, "a")
            file = fb.unpack(item, folder / "a.tar.xz", folder / "unpacked") / "file.c"
            file.write_bytes(b"edit")
            self.assertEqual((fb.unpack(item, folder / "a.tar.xz", folder / "unpacked", fresh=True) / "file.c").read_bytes(), b"good")
            with mock.patch.object(fb.shutil, "rmtree", side_effect=PermissionError), self.assertRaises(PermissionError):
                fb.unpack(item, folder / "a.tar.xz", folder / "unpacked", fresh=True)

    def test_a_folder_with_something_else_in_it_is_not_taken(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name) / "new"
            fb.claim_root(root)
            (root / "out").mkdir()
            fb.claim_root(root)
            (root / fb.MARKER).unlink()
            with self.assertRaisesRegex(fb.BuildError, "not empty"):
                fb.claim_root(root)

    def test_tidy_knows_the_folder_by_the_file_the_build_writes(self):
        self.assertEqual(tidy.MARKERS["local/ffmpeg"], fb.MARKER)

    def test_the_working_folder_stays_out_of_the_work_tree(self):
        for bad in (fb.REPO, fb.REPO / "tools" / "x", fb.REPO / "local", Path("/tmp/with space")):
            with self.assertRaises(fb.BuildError):
                fb.checked_root(bad)
        self.assertEqual(fb.checked_root(fb.REPO / "local" / "ffmpeg"), fb.REPO / "local" / "ffmpeg")


class ProgramTests(unittest.TestCase):
    def test_the_windows_header_and_imports_are_read(self):
        self.assertEqual(fb.check_windows_program(pe(["KERNEL32.dll", "api-ms-win-crt-stdio-l1-1-0.dll"])), ["KERNEL32.dll", "api-ms-win-crt-stdio-l1-1-0.dll"])
        for bad in (pe(["KERNEL32.dll", "libunwind.dll"]), pe(["KERNEL32.dll"], machine=0x14C), pe(["KERNEL32.dll"], subsystem=2), pe([]), pe(["KERNEL32.dll"], delayed=0x1000),
                    pe(["KERNEL32.dll"])[:0x100], b"MZ", b"\x7fELF" + bytes(200)):
            with self.assertRaises(fb.BuildError):
                fb.check_windows_program(bad)

    def test_a_linux_program_needs_no_library(self):  # ARC-DEV-7039
        fb.check_linux_program(elf(program=True))
        for bad in (elf(), elf(program=True, machine=183), elf(program=True, libraries=("libc.so.6",)), elf(interpreter="/lib64/ld-linux-x86-64.so.2"), elf(program=True)[:80], b"MZ"):
            with self.assertRaises(fb.BuildError):
                fb.check_linux_program(bad)

    def words(self, program: str) -> bytes:
        return b"\0".join((b"", fb.LICENSE_TEXT.encode(), fb.configure_lines(fb.PLATFORMS["win"])["x86_64"].encode(), fb.VERSION.encode(), fb.PROGRAM_WORDS[Path(program).stem], b""))

    def output(self, folder: Path) -> None:
        platform = fb.PLATFORMS["win"]
        for program in platform.programs:
            (folder / program).write_bytes(pe(["KERNEL32.dll"]) + self.words(program))
        for name in (*fb.SOURCE_LICENSES, *fb.COMPILER_LICENSES["win"].values()):
            (folder / name).write_text(name)
        (folder / "SOURCE.txt").write_text(fb.source_note(platform))
        (folder / fb.SOURCE.name).write_bytes(b"source")
        self.manifest(folder)

    def manifest(self, folder: Path, **changes) -> None:
        platform = fb.PLATFORMS["win"]
        document = {"format": fb.MANIFEST_FORMAT, "platform": "win", "version": fb.VERSION, "license": fb.LICENSE_TEXT, "configure": fb.configure_lines(platform),
                    "source": {"sha256": fb.SOURCE.sha256}, "compiler": {"sha256": fb.COMPILER.sha256}, "components": fb.expected_components(), "programs": list(platform.programs),
                    "files": {path.name: {"bytes": path.stat().st_size, "sha256": fb.sha256(path)} for path in folder.iterdir() if path.name != fb.MANIFEST}}
        (folder / fb.MANIFEST).write_text(json.dumps(document | changes))

    def test_an_output_folder_is_accepted_only_whole_and_of_this_build(self):
        texts = {name: hashlib.sha256(name.encode()).hexdigest() for name in fb.LICENSE_SHA256}
        source = replace(fb.SOURCE, sha256=hashlib.sha256(b"source").hexdigest())
        with mock.patch.object(fb, "LICENSE_SHA256", texts), mock.patch.object(fb, "SOURCE", source), tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            self.output(folder)
            self.assertEqual(fb.verify_output(folder, "win")["version"], fb.VERSION)
            for change in ({"version": "1.0"}, {"configure": "--enable-gpl"}, {"source": {"sha256": "0"}}, {"compiler": {}}, {"files": {}}, {"format": 1}, {"files": None}):
                self.manifest(folder, **change)
                with self.assertRaises(fb.BuildError, msg=str(change)):
                    fb.verify_output(folder, "win")
            self.manifest(folder)
            (folder / "extra.dll").write_bytes(b"x")
            with self.assertRaisesRegex(fb.BuildError, "expected"):
                fb.verify_output(folder, "win")
            (folder / "extra.dll").unlink()
            program = folder / "ffmpeg.exe"
            whole = program.read_bytes()
            program.write_bytes(whole[:-1] + b"?")
            with self.assertRaisesRegex(fb.BuildError, "is not the file"):
                fb.verify_output(folder, "win")
            for bad in (whole + b"/Users/someone/x", whole + b"--enable-gpl", whole.replace(b"LGPL", b"GPLx"), whole.replace(*fb.PROGRAM_WORDS.values()),
                        whole.replace(fb.VERSION.encode() + b"\0", b"9.0.2\0"), whole.replace(b"--enable-w32threads", b"--enable-w32threads --enable-decoder=h264")):
                program.write_bytes(bad)
                self.manifest(folder)
                with self.assertRaises(fb.BuildError):
                    fb.verify_output(folder, "win")
            program.write_bytes(whole)
            for file in ("SOURCE.txt", "COPYING.LGPLv2.1", source.name):
                text = (folder / file).read_bytes()
                (folder / file).write_bytes(b"")
                self.manifest(folder)
                with self.assertRaises(fb.BuildError, msg=file):
                    fb.verify_output(folder, "win")
                (folder / file).write_bytes(text)
            self.manifest(folder)
            fb.verify_output(folder, "win")
            program.unlink()
            with self.assertRaises(fb.BuildError):
                fb.verify_output(folder, "win")

    def test_a_missing_build_fails_the_check_command(self):
        with tempfile.TemporaryDirectory() as name, contextlib.redirect_stderr(io.StringIO()) as errors:
            self.assertEqual(fb.main(["check", "--root", str(Path(name).resolve() / "none")]), 1)
        self.assertIn("no usable build.json", errors.getvalue())


class StoreTests(unittest.TestCase):  # ARC-DEV-5788
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.store = Path(temporary.name).resolve() / "store"
        self.built: list[str] = []
        for patch in (mock.patch.dict(fb.os.environ, {fb.STORE_VARIABLE: str(self.store)}), mock.patch.object(fb, "build", self.build),
                      mock.patch.object(fb, "verify_output", self.verify)):
            patch.start()
            self.addCleanup(patch.stop)

    def build(self, names, root, _jobs, _say) -> None:
        self.built += names
        for name in names:
            (root / "out" / name).mkdir(parents=True)
            (root / "out" / name / "whole").touch()

    def verify(self, folder, _name) -> dict[str, object]:
        if not (folder / "whole").is_file():
            raise fb.BuildError("not whole")
        return {"version": fb.VERSION}

    def get(self) -> Path:
        return fb.stored("win", lambda _line: None)[0]

    def test_it_is_built_once_and_again_only_when_it_is_damaged(self):
        folder = self.get()
        self.assertEqual(folder, self.store / fb.store_key("win") / "win")
        self.assertEqual((self.get(), self.built), (folder, ["win"]))
        (folder / "whole").unlink()
        self.get()
        self.assertEqual(self.built, ["win", "win"])
        self.assertEqual([path.name for path in self.store.iterdir()], [fb.store_key("win")])  # no work folder stays

    def test_a_build_that_fails_leaves_no_folder(self):
        with mock.patch.object(fb, "build", side_effect=fb.BuildError("no network")), self.assertRaisesRegex(fb.BuildError, "no network"):
            self.get()
        self.assertEqual(list(self.store.iterdir()), [])

    def test_another_pin_or_configure_line_is_another_folder(self):
        key = fb.store_key("win")
        self.assertTrue(key.startswith(fb.VERSION + "-"))
        with mock.patch.object(fb, "SOURCE", replace(fb.SOURCE, sha256="0" * 64)):
            self.assertNotEqual(fb.store_key("win"), key)
        with mock.patch.object(fb, "COMMON_OPTIONS", (*fb.COMMON_OPTIONS, "--enable-x")):
            self.assertNotEqual(fb.store_key("win"), key)

    def test_linux_has_a_key_of_its_own(self):  # ARC-DEV-7039: another Zig does not build the programs of the other two again
        keys = {name: fb.store_key(name) for name in fb.PLATFORMS}
        self.assertEqual(keys["mac"], keys["win"])
        with mock.patch.object(fb, "ZIG", {name: replace(item, sha256="0" * 64) for name, item in fb.ZIG.items()}):
            self.assertEqual([name for name in keys if fb.store_key(name) != keys[name]], ["linux"])

    def test_the_standard_folder_is_in_the_home_outside_every_worktree(self):
        with mock.patch.dict(fb.os.environ):
            del fb.os.environ[fb.STORE_VARIABLE]
            self.assertEqual(fb.store_folder(), Path.home() / ".local/share/arcanum-steamwoven-ffmpeg")


class CompareTests(unittest.TestCase):
    def test_the_verdict_names_a_difference_and_no_file(self):
        header = (("video",), 16, 1)
        for different in (False, True):
            lines: list[str] = []

            def decode(command, _size):
                return [b"b" if different and "own" in str(command[0]) and "0:a:0" in command else b"a"] * 3
            with mock.patch.object(fb, "probe", lambda *_: header), mock.patch.object(fb, "hashes", decode), mock.patch.object(fb.subprocess, "run"):
                self.assertEqual(fb.compare([Path("/x/secret.bik")], Path("/own/ffmpeg"), Path("/ref/ffmpeg"), lines.append), not different)
            self.assertEqual("DIFFERENT" in lines[0], different)
            self.assertNotIn("secret", "".join(lines))


if __name__ == "__main__":
    unittest.main()
