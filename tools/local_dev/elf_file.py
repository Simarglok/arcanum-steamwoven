"""ARC-DEV-7039: what a 64-bit Linux program or library asks of the system, read from its own dynamic section, and whether the systems of the
Linux package have it. Used by ffmpeg_build.py, package.py (through linux_package.py) and linux_start.py; the standard library only, so it
runs on the Mac. Docs: docs/workflow/packaging.md#the-linux-package-arc-dev-7039.
"""
from __future__ import annotations

from dataclasses import dataclass
import re
import struct

X86_64, ET_EXEC = 62, 2
PT_LOAD, PT_DYNAMIC, PT_INTERP = 1, 2, 3
DT_NEEDED, DT_STRTAB, DT_VERNEED, DT_VERNEEDNUM = 1, 5, 0x6FFFFFFE, 0x6FFFFFFF
# The newest symbol versions a native file may ask for: those of Steam Runtime 3 "sniper" (Debian 11), the older of the two systems;
# SteamOS 3 and Ubuntu 22.04 have newer ones.
NEWEST = {"GLIBC": (2, 31), "GLIBCXX": (3, 4, 28), "CXXABI": (1, 3, 12), "GCC": (10,)}
# Of every x86-64 Linux: the C library's own parts and the compiler's runtime (packages libc6, libgcc-s1, libstdc++6).
SYSTEM = frozenset("ld-linux-x86-64.so.2 libc.so.6 libdl.so.2 libm.so.6 libpthread.so.0 librt.so.1 libgcc_s.so.1 libstdc++.so.6".split())
MAX_LIBRARIES = 256  # with versions, of one file; a real one has under ten
VERSION = re.compile(r"([A-Z]+)_(\d+(?:\.\d+)*)")


class ElfError(ValueError):
    """Not a readable 64-bit Linux file."""


@dataclass(frozen=True)
class Elf:
    machine: int
    program: bool  # not a library
    interpreter: str | None  # the system's loader, which a program with libraries names
    libraries: tuple[str, ...]
    versions: tuple[str, ...]  # the symbol versions it asks for, e.g. GLIBC_2.17

    def newest(self, family: str) -> tuple[int, ...] | None:
        """The newest version of GLIBC (or another family of NEWEST) the file asks for; None: it asks for none."""
        found = [tuple(map(int, match[2].split("."))) for text in self.versions if (match := VERSION.fullmatch(text)) and match[1] == family]
        return max(found, default=None)


def is_elf(data: bytes) -> bool:
    return data[:4] == b"\x7fELF"


def read(data: bytes) -> Elf:
    try:
        if not is_elf(data) or data[4:6] != b"\2\1":
            raise ElfError("not a 64-bit Linux file")
        machine = struct.unpack_from("<H", data, 18)[0]
        table, size, count = struct.unpack_from("<Q", data, 32)[0], *struct.unpack_from("<HH", data, 54)
        # type, file offset, address, bytes in the file
        parts = [(row[0], row[2], row[3], row[5]) for row in (struct.unpack_from("<IIQQQQ", data, table + size * index) for index in range(count))]

        if not any(kind == PT_LOAD and length for kind, _, _, length in parts):
            raise ElfError("no part of the file is loaded")

        def place(address: int) -> int:
            for kind, offset, start, length in parts:
                if kind == PT_LOAD and start <= address < start + length:
                    return address - start + offset
            raise ElfError(f"address {address:#x} lies in no loaded part")

        def text(at: int) -> str:
            return data[at:data.index(b"\0", at)].decode("ascii")
        interpreter = next((text(offset) for kind, offset, _, _ in parts if kind == PT_INTERP), None)
        program = interpreter is not None or struct.unpack_from("<H", data, 16)[0] == ET_EXEC
        entries: list[tuple[int, int]] = []
        for kind, offset, _, length in parts:
            if kind == PT_DYNAMIC:
                entries = [struct.unpack_from("<QQ", data, at) for at in range(offset, offset + length, 16)]
        entries = entries[:next((index for index, entry in enumerate(entries) if entry[0] == 0), len(entries))]
        single = dict(entries)
        if not entries:
            return Elf(machine, program, interpreter, (), ())
        strings = place(single[DT_STRTAB])
        versions: list[str] = []
        at = place(single[DT_VERNEED]) if DT_VERNEED in single else 0
        if single.get(DT_VERNEEDNUM, 0) > MAX_LIBRARIES:
            raise ElfError(f"{single[DT_VERNEEDNUM]} libraries with versions")
        for _ in range(single.get(DT_VERNEEDNUM, 0)):
            _, rows, _, first, following = struct.unpack_from("<HHIII", data, at)
            row = at + first
            for _ in range(rows):
                name, step = struct.unpack_from("<II", data, row + 8)
                versions.append(text(strings + name))
                row += step
            at += following
        return Elf(machine, program, interpreter, tuple(text(strings + value) for tag, value in entries if tag == DT_NEEDED), tuple(sorted(set(versions))))
    except (struct.error, ValueError, KeyError, OverflowError) as error:
        raise error if isinstance(error, ElfError) else ElfError(f"damaged Linux file: {error!r}") from error


def faults(elf: Elf, allowed: frozenset[str] = SYSTEM) -> list[str]:
    """Why the file does not run on the systems of the package: another processor, a library outside `allowed`, a symbol newer than theirs."""
    found = [] if elf.machine == X86_64 else [f"machine {elf.machine}, not x86-64"]
    found += [f"needs the library {name}" for name in elf.libraries if name not in allowed]
    # GLIBC_ABI_DT_RELR (glibc 2.36) and the like: no number to compare, and an older loader refuses the file. GLIBC_PRIVATE belongs to one glibc alone.
    found += [f"needs {name}, which is no numbered version" for name in elf.versions if name.split("_")[0] in NEWEST and not VERSION.fullmatch(name)]
    for family, newest in NEWEST.items():
        asked = elf.newest(family)
        if asked is not None and asked > newest:
            found.append(f"needs {family} {'.'.join(map(str, asked))}, newer than {'.'.join(map(str, newest))}")
    return found
