"""ARC-UI-6531: the list of the player's own font files in a local HD pack (docs/formats/hd-pack.md#font-files-arc-ui-6531).

Pure standard library; reads and checks, writes nothing: `hd_pack.py fonts-install` does the writing. A list, its paths and
the font files are untrusted. A font is never parsed by a font library here: only its table directory is looked at. Every
refusal is a FontRefused with one of REASONS; the game's reader (HdPackFonts) names the same cases.

restricted_fonts.json beside this file is the source list of the owner's three fonts whose terms give no right to pass
them on (ARC-UI-6519). It holds names, hashes and terms, never a font. `carried` finds their files in a folder by content:
the test over the tracked files and the package builder use it.
"""
from __future__ import annotations

import hashlib
import json
import os
from pathlib import Path
import re
import stat
import struct

FOLDER = "fonts/"
LIST = "fonts/fonts.json"
KIND = "arcanum-steamwoven-hd-pack-fonts"
RESTRICTED = Path(__file__).resolve().parent / "restricted_fonts.json"
MAX_LIST, MAX_FONT, MAX_TERMS = 256 * 1024, 8 * 1024 * 1024, 1024 * 1024
MAX_FONTS, MAX_ARTS, MAX_TERMS_FILES = 32, 16, 8
FONT_TYPES, TERMS_TYPES = (".ttf", ".otf"), (".txt", ".html")
REASONS = ("BadList", "BadPath", "Link", "Missing", "TooLarge", "SizeMismatch", "HashMismatch", "NotAFont")

SEGMENT = re.compile(r"[a-z0-9_-]+(\.[a-z0-9_-]+)*")  # the pack's own path rule (HdPackPath)
DEVICE = re.compile(r"con|prn|aux|nul|com[0-9]|lpt[0-9]")
FROM_SEGMENT = re.compile(r"[A-Za-z0-9_-][A-Za-z0-9 _.()-]*")  # a downloaded file keeps its own name
DIGEST = re.compile(r"[0-9a-f]{64}")
SOURCE = re.compile(r"https://[!-~]{1,292}")


class FontRefused(Exception):
    def __init__(self, reason: str, detail: str):
        assert reason in REASONS
        super().__init__(f"{reason}: {detail}")
        self.reason = reason


def pack_path(rel, types: tuple[str, ...]) -> str:
    ok = isinstance(rel, str) and len(rel) <= 200 and rel.startswith(FOLDER) and rel.endswith(types)
    parts = rel.split("/") if ok else []
    if not ok or len(parts) > 8 or any(len(p) > 64 or not SEGMENT.fullmatch(p) or DEVICE.fullmatch(p.split(".")[0]) for p in parts):
        raise FontRefused("BadPath", f"{rel!r} is not a lowercase path under {FOLDER} ending in {' or '.join(types)}")
    return rel


def from_path(rel) -> str:
    parts = rel.split("/") if isinstance(rel, str) and len(rel) <= 200 else []
    if not parts or any(not FROM_SEGMENT.fullmatch(p) or p.endswith((".", " ")) for p in parts):
        raise FontRefused("BadPath", f"{rel!r} is not a plain relative path inside the folder")
    return rel


def read_file(root: Path, rel: str, limit: int) -> bytes:
    """The bytes of a regular file below root; no part of the way may be a link, and nothing but a regular file is opened for reading."""
    try:
        fd = os.open(root, os.O_RDONLY | os.O_DIRECTORY)
    except OSError as e:
        raise FontRefused("Missing", f"{root} is not a folder that opens ({e.strerror})") from e
    try:
        parts = rel.split("/")
        for i, part in enumerate(parts):
            last = i == len(parts) - 1
            try:
                st = os.stat(part, dir_fd=fd, follow_symlinks=False)
                if stat.S_ISLNK(st.st_mode):
                    raise FontRefused("Link", f"{rel}: {part} is a symbolic link")
                if not (stat.S_ISREG if last else stat.S_ISDIR)(st.st_mode):
                    raise FontRefused("Missing", f"{rel} is not a plain file")
                new = os.open(part, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK | (0 if last else os.O_DIRECTORY), dir_fd=fd)
            except FileNotFoundError as e:
                raise FontRefused("Missing", f"{rel} is not there") from e
            except OSError as e:
                raise FontRefused("Missing", f"{rel} cannot be opened ({e.strerror})") from e
            os.close(fd)
            fd = new
        with os.fdopen(os.dup(fd), "rb") as f:
            data = f.read(limit + 1)
    finally:
        os.close(fd)
    if len(data) > limit:
        raise FontRefused("TooLarge", f"{rel} is larger than {limit} bytes")
    return data


def sfnt_problem(data: bytes) -> str | None:
    """None for a single TrueType or OpenType font whose tables all lie inside the file; the same rules as HdPackFonts.IsFont."""
    if len(data) < 12 or data[:4] not in (b"\x00\x01\x00\x00", b"true", b"OTTO"):
        return "no TrueType or OpenType header"
    count = struct.unpack(">H", data[4:6])[0]
    start = 12 + 16 * count
    if not 1 <= count <= 64 or start > len(data):
        return "a broken table directory"
    tables = {}
    for i in range(count):
        tag, _, offset, length = struct.unpack(">4sIII", data[12 + 16 * i:28 + 16 * i])
        if tag in tables or offset < start or offset + length > len(data):
            return "a table outside the file or named twice"
        tables[tag] = (offset, length)
    if not all(t in tables for t in (b"cmap", b"head", b"hhea", b"hmtx", b"maxp")) \
            or not (b"glyf" in tables and b"loca" in tables or b"CFF " in tables or b"CFF2" in tables):
        return "a needed table is missing"
    offset, length = tables[b"head"]
    if length < 54 or data[offset + 12:offset + 16] != b"\x5f\x0f\x3c\xf5":
        return "a broken head table"
    return None


def _object(value, where: str, names: set[str]) -> dict:
    if not isinstance(value, dict) or set(value) != names:
        raise FontRefused("BadList", f"{where} must have exactly {', '.join(sorted(names))}")
    return value


def _unique(pairs: list) -> dict:
    out = dict(pairs)
    if len(out) != len(pairs):
        raise FontRefused("BadList", "a property is named twice")
    return out


def _integer(text: str) -> int:
    if text == "-0":  # the game's reader takes no such number
        raise FontRefused("BadList", "-0 is not an integer")
    return int(text)


def _text(value, where: str, limit: int) -> None:
    if not isinstance(value, str) or not 1 <= len(value) <= limit or not all(" " <= c <= "~" for c in value) or value != value.strip():
        raise FontRefused("BadList", f"{where} must be 1..{limit} printable ASCII characters")


def _file(value: dict, where: str, types: tuple[str, ...], limit: int, source: bool) -> None:
    pack_path(value["file"], types)
    if source:
        from_path(value["from"])
    if not isinstance(value["sha256"], str) or not DIGEST.fullmatch(value["sha256"]):
        raise FontRefused("BadList", f"{where}.sha256 is not a lowercase SHA-256")
    if type(value["bytes"]) is not int or value["bytes"] < 1:
        raise FontRefused("BadList", f"{where}.bytes is not a positive integer")
    if value["bytes"] > limit:
        raise FontRefused("TooLarge", f"{where} names {value['bytes']} bytes, more than {limit}")


def parse(raw: bytes, source: bool = False) -> list[dict]:
    """The checked entries of a pack's fonts.json, or with source=True of a source list, whose files also name where they are taken from."""
    if len(raw) > MAX_LIST:
        raise FontRefused("TooLarge", f"the font list is larger than {MAX_LIST} bytes")
    try:
        data = json.loads(raw.decode("utf-8"), object_pairs_hook=_unique, parse_int=_integer)
    except (ValueError, RecursionError) as e:
        raise FontRefused("BadList", f"not JSON ({e})") from e
    _object(data, "the list", {"schema", "kind", "fonts"})
    if type(data["schema"]) is not int or data["schema"] != 1 or data["kind"] != KIND:
        raise FontRefused("BadList", f"not a font list ({KIND}, schema 1)")
    fonts = data["fonts"]
    if not isinstance(fonts, list) or len(fonts) > MAX_FONTS:
        raise FontRefused("BadList", f"fonts must be a list of at most {MAX_FONTS}")
    extra = {"from"} if source else set()
    arts, files = set(), {LIST}
    for i, font in enumerate(fonts):
        where = f"fonts[{i}]"
        _object(font, where, {"arts", "file", "sha256", "bytes", "name", "version", "author", "source", "terms", "termsFiles"} | extra)
        own = font["arts"]
        if not isinstance(own, list) or not 1 <= len(own) <= MAX_ARTS or any(type(a) is not int or not 0 <= a <= 65535 for a in own):
            raise FontRefused("BadList", f"{where}.arts must be 1..{MAX_ARTS} interface art numbers")
        for art in own:
            if art in arts:
                raise FontRefused("BadList", f"art {art} has two fonts")
            arts.add(art)
        for name, limit in (("name", 128), ("version", 128), ("author", 200), ("terms", 1000)):
            _text(font[name], f"{where}.{name}", limit)
        if not isinstance(font["source"], str) or not SOURCE.fullmatch(font["source"]):
            raise FontRefused("BadList", f"{where}.source is not an https address")
        if not isinstance(font["termsFiles"], list) or len(font["termsFiles"]) > MAX_TERMS_FILES:
            raise FontRefused("BadList", f"{where}.termsFiles must be a list of at most {MAX_TERMS_FILES}")
        _file(font, where, FONT_TYPES, MAX_FONT, source)
        for j, terms in enumerate(font["termsFiles"]):
            _file(_object(terms, f"{where}.termsFiles[{j}]", {"file", "sha256", "bytes"} | extra), f"{where}.termsFiles[{j}]", TERMS_TYPES, MAX_TERMS, source)
        for item in (font, *font["termsFiles"]):
            if item["file"] in files:
                raise FontRefused("BadList", f"{item['file']} is named twice")
            files.add(item["file"])
    return fonts


def files_of(font: dict) -> list[tuple[dict, int, bool]]:
    """(the file's own row, its size limit, whether it is the font) of an entry: the font, then its terms."""
    return [(font, MAX_FONT, True)] + [(t, MAX_TERMS, False) for t in font["termsFiles"]]


def checked(root: Path, rel: str, row: dict, limit: int, is_font: bool) -> bytes:
    """The bytes of one listed file after every check."""
    data = read_file(root, rel, limit)
    if len(data) != row["bytes"]:
        raise FontRefused("SizeMismatch", f"{rel} has {len(data)} bytes, not {row['bytes']}")
    if hashlib.sha256(data).hexdigest() != row["sha256"]:
        raise FontRefused("HashMismatch", f"{rel} has another SHA-256")
    problem = sfnt_problem(data) if is_font else None
    if problem:
        raise FontRefused("NotAFont", f"{rel}: {problem}")
    return data


def pack_entry(font: dict) -> dict:
    """A source entry as the pack keeps it: without where the files were taken from."""
    return {**{k: v for k, v in font.items() if k != "from"}, "termsFiles": [{k: v for k, v in t.items() if k != "from"} for t in font["termsFiles"]]}


def list_bytes(fonts: list[dict]) -> bytes:
    return (json.dumps({"schema": 1, "kind": KIND, "fonts": fonts}, indent=1) + "\n").encode()


def installed(pack: Path) -> list[dict] | None:
    """The pack's font list, None when the pack has none."""
    try:
        return parse(read_file(pack, LIST, MAX_LIST))
    except FontRefused as e:
        if e.reason == "Missing" and not os.path.lexists(pack / LIST):
            return None
        raise


def problems(pack: Path) -> tuple[list[str], list[dict]]:
    """What is wrong with the pack's fonts (every file is read), and the entries of a readable list."""
    try:
        fonts = installed(pack)
    except FontRefused as e:
        return [f"{LIST}: {e}"], []
    found = []
    for font in fonts or []:
        for row, limit, is_font in files_of(font):
            try:
                checked(pack, row["file"], row, limit, is_font)
            except FontRefused as e:
                found.append(f"font file {e}")
    return found, fonts or []


def carried(root: Path, files) -> list[str]:
    """Those of the files (paths below root) that are one of the restricted fonts, by size and SHA-256; a link is not followed."""
    rows = [row for font in parse(RESTRICTED.read_bytes(), source=True) for row, _, is_font in files_of(font) if is_font]
    sizes, digests = {r["bytes"] for r in rows}, {r["sha256"] for r in rows}
    found = []
    for rel in files:
        path = root / rel
        if path.is_symlink() or not path.is_file() or path.stat().st_size not in sizes:
            continue
        if hashlib.sha256(path.read_bytes()).hexdigest() in digests:
            found.append(str(rel))
    return found
