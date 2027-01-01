"""ARC-DEV-7039: the reader of Linux programs and libraries, on files made here."""
from __future__ import annotations

import struct
import unittest

from tools.local_dev import elf_file


def elf(libraries: tuple[str, ...] = (), versions: tuple[str, ...] = (), *, program: bool = False, interpreter: str | None = None, machine: int = 62) -> bytes:
    """A 64-bit Linux file with one loaded part over the whole file: header, program table, strings, version needs, dynamic section."""
    strings, places = bytearray(b"\0"), {}
    for text in (*libraries, *versions, *([interpreter] if interpreter else [])):
        places[text] = len(strings)
        strings += text.encode() + b"\0"
    base, start = 0x10000, 64 + 56 * 3
    needs = b""
    if versions:
        rows = b"".join(struct.pack("<IHHII", 0, 0, 2, places[text], 16 if text != versions[-1] else 0) for text in versions)
        needs = struct.pack("<HHIII", 1, len(versions), places[libraries[0]], 16, 0) + rows
    dynamic = [(1, places[name]) for name in libraries]
    if libraries:
        dynamic += [(5, base + start), *([(0x6FFFFFFE, base + start + len(strings)), (0x6FFFFFFF, 1)] if versions else []), (0, 0)]
    section = b"".join(struct.pack("<QQ", *entry) for entry in dynamic)
    at = start + len(strings) + len(needs)
    size = at + len(section)
    table = [(1, 0, base, size), (2, at, base + at, len(section)) if section else (0, 0, 0, 0),
             (3, start + places[interpreter], base, len(interpreter) + 1) if interpreter else (0, 0, 0, 0)]
    header = struct.pack("<4s12sHHIQQQIHHHHHH", b"\x7fELF", b"\2\1\1" + bytes(9), 2 if program else 3, machine, 1, 0, 64, 0, 0, 64, 56, len(table), 0, 0, 0)
    return header + b"".join(struct.pack("<IIQQQQQQ", kind, 4, offset, address, address, length, length, 8) for kind, offset, address, length in table) + bytes(strings) + needs + section


class ElfTests(unittest.TestCase):
    def test_a_library_names_what_it_needs(self) -> None:
        found = elf_file.read(elf(("libc.so.6", "libm.so.6"), ("GLIBC_2.4", "GLIBC_2.17", "GLIBCXX_3.4.21")))
        self.assertEqual((found.libraries, found.program, found.newest("GLIBC"), found.newest("GLIBCXX"), found.newest("GCC")), (("libc.so.6", "libm.so.6"), False, (2, 17), (3, 4, 21), None))
        self.assertEqual(elf_file.faults(found), [])

    def test_a_program_is_told_from_a_library(self) -> None:
        self.assertTrue(elf_file.read(elf(program=True)).program)
        self.assertEqual(elf_file.read(elf(("libc.so.6",), interpreter="/lib64/ld-linux-x86-64.so.2")).interpreter, "/lib64/ld-linux-x86-64.so.2")

    def test_what_the_systems_of_the_package_lack_is_a_fault(self) -> None:
        for data, fault in ((elf(("libc.so.6",), ("GLIBC_2.32",)), "needs GLIBC 2.32, newer than 2.31"), (elf(("libstdc++.so.6",), ("GLIBCXX_3.4.29",)), "needs GLIBCXX 3.4.29, newer than 3.4.28"),
                            (elf(("libc.so.6",), ("GLIBC_2.17", "GLIBC_ABI_DT_RELR")), "needs GLIBC_ABI_DT_RELR, which is no numbered version"),
                            (elf(("libicuuc.so.74",)), "needs the library libicuuc.so.74"), (elf(machine=183), "machine 183, not x86-64")):
            self.assertEqual(elf_file.faults(elf_file.read(data)), [fault])

    def test_a_damaged_file_is_an_error_and_never_a_pass(self) -> None:
        whole = elf(("libc.so.6",), ("GLIBC_2.4",))
        many = whole.replace(struct.pack("<QQ", 0x6FFFFFFF, 1), struct.pack("<QQ", 0x6FFFFFFF, 1 << 60))
        far = whole[:32] + b"\xff" * 8 + whole[40:]
        empty = whole[:56] + bytes(2) + whole[58:]
        self.assertTrue(whole not in (many, far, empty))
        for bad in (many, far, empty, b"", b"MZ" + bytes(200), whole[:70], whole[:-20], whole.replace(struct.pack("<Q", 0x10000 + 64 + 56 * 3), struct.pack("<Q", 1 << 40)), b"\x7fELF\1\1" + bytes(200)):
            with self.assertRaises(elf_file.ElfError):
                elf_file.read(bad)


if __name__ == "__main__":
    unittest.main()
