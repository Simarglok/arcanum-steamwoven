"""The owner's HD as one file for other devices: makes the archive and puts it into the cloud folders (docs/workflow/hd-pack.md, "The HD archive").

    ./arcanum hd-archive --out FILE [--dry-run]     write the archive of the installed HD pack, its fonts and the baked kit
    ./arcanum hd-archive --publish [--dry-run]      make it once and put it into every target of the local settings file, its description beside it
    ./arcanum hd-archive --status                   the date of each target's archive, whether it is the installed HD, and its upload
    ./arcanum hd-archive --build                    only make the small form and say what is in it
    --form small|png                                which form of the HD goes in: the WebP form for other devices (small_form.py) or the PNG files as they
                                                    are; without it the "form" of the settings file, else png

The pack and the kit are only read, under the locks their installs take, and every file is read and hashed once. The format is described in
docs/formats/hd-pack.md, "Archive of the installed HD". The settings file and what the last run put where lie in the ignored `local/hd-archive/` of the
main checkout; the output names a target by its name only, never by its path, because the path may hold an account. (ARC-DEV-6660)
In Google Drive the two files are written over in place: a replaced or deleted file would go to the Drive's trash and fill it. (ARC-DEV-6759)
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor
import contextlib
import ctypes
import fcntl
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import stat
import struct
import sys
import time
import zipfile
import zlib

from tools.hd_pack import hd_pack, pack_fonts, small_form
from tools.hd_pack.hd_pack import PackError
from tools.steamwoven_ui.kit import kit_install
from tools.steamwoven_ui.codex import prompt_library
from tools.steamwoven_ui.kit.kit_copies import InstallError

KIND, LIST_KIND, SETTINGS_KIND = "arcanum-steamwoven-hd-archive", "arcanum-steamwoven-hd-archive-files", "arcanum-steamwoven-hd-archive-targets"
HEAD, LIST = "steamwoven-hd.json", "steamwoven-hd-files.json"  # the first two entries
FILE_NAME = "steamwoven-hd.zip"  # the one name in every target
PACKS, KIT = small_form.PACKS, "steamwoven-ui/baked"  # where the two folders lie in the game's user folder, and so in the archive
PART_NAME = f".{FILE_NAME}.tmp"  # the copy in the making, in the target's own folder
NOTE_NAME, NOTE_KIND = HEAD, "arcanum-steamwoven-hd-archive-note"  # the description beside the archive, for a device that has the archive only in the cloud
NOTE_PART = f".{NOTE_NAME}.tmp"
FORMS = ("png", "small")
STEPS = ("x1", "x1-2", "x1-3", "x2-3")
MAX_FILES, MAX_BYTES = 200_000, 16 * 1024 ** 3  # the reader's limits
MAX_HEAD = 64 * 1024
SEGMENT = re.compile(r"[a-z0-9_-]+(\.[a-z0-9_-]+)*")
DEVICE = re.compile(r"(con|prn|aux|nul|com[0-9]|lpt[0-9])")
EMPTY = "0" * 64
BATCH = 256
SPARE = 256 * 1024 ** 2  # free space kept beside a copy
LOCK_WAIT_S = 900.0
DATALESS = 0x40000000  # SF_DATALESS: the file provider keeps the content in the cloud only


def default_settings() -> Path:
    return prompt_library.main_checkout() / "local" / "hd-archive" / "targets.json"


def default_kit() -> Path:
    return prompt_library.default_local_root() / "baked"


def why(error: OSError) -> str:
    """The reason without the path: the path of a cloud folder names the account."""
    return error.strerror or type(error).__name__


# ---- what goes in ------------------------------------------------------------------------------

def portable(rel: str) -> bool:
    """A path that means the same file on macOS and Windows: the pack's own rule, with capitals allowed (`INDEX.md`)."""
    parts = rel.lower().split("/")
    return rel.isascii() and len(rel) <= 200 and len(parts) <= 8 and all(
        len(part) <= 64 and SEGMENT.fullmatch(part) and not DEVICE.fullmatch(part.split(".")[0]) for part in parts)


class Sources:
    """The installed pack and the baked kit: their files, and what their own manifests say of them."""

    schema = 1  # of the archive's description

    def __init__(self, pack: Path, kit: Path):
        self.pack, self.kit = pack, kit
        hd_pack.guard_installed(pack, allow_symlink=False)
        problems, info = hd_pack.verify(pack, deep=False)
        if problems:
            raise PackError(f"the installed pack is damaged ({problems[0]}; {len(problems)} problems); no archive was made")
        self.pack_id, self.manifest_sha = info["id"], info["manifestSha256"]
        if pack.name != self.pack_id:
            raise PackError(f"the pack folder is named {pack.name}, not {self.pack_id} as its manifest says")
        manifest, _ = hd_pack.load_manifest(pack)
        self.expected = {f"{PACKS}/{self.pack_id}/{e['file']}": e["sha256"] for e in manifest["entries"]}
        self.expected[f"{PACKS}/{self.pack_id}/manifest.json"] = self.manifest_sha
        fonts = pack / pack_fonts.LIST
        self.fonts_sha = hd_pack.sha256(fonts) if fonts.is_file() else None
        self.kit_parts: set[str] = set()
        self.kit_manifests: dict[str, tuple[str, dict]] = {}
        self.steps = {step: self._kit_step(step) for step in STEPS}
        self.manifests = {f"{PACKS}/{self.pack_id}/manifest.json", *(name for name, _ in self.kit_manifests.values())}
        self.stats = self.snapshot()
        self.check_names()

    def check_names(self) -> None:
        seen: dict[str, str] = {}
        for name in self.stats:
            rel = name.split("/", 2)[2]
            if not portable(rel):
                raise PackError(f"{name}: a name another device cannot hold; no archive was made")
            if other := seen.get(name.lower()):
                raise PackError(f"{name} and {other} differ only in capitals; no archive was made")
            seen[name.lower()] = name
        self.bytes = sum(size for size, _ in self.stats.values())
        if len(self.stats) > MAX_FILES or self.bytes > MAX_BYTES:
            raise PackError(f"{len(self.stats)} files of {self.bytes} bytes are more than the launcher takes ({MAX_FILES}, {MAX_BYTES})")

    def _kit_step(self, step: str) -> str:
        folder = self.kit / step
        try:
            raw = (folder / "manifest.json").read_bytes()
            manifest = json.loads(raw)
            if manifest.get("schema") != 1:
                raise PackError(f"the baked kit's {step} is of version {manifest.get('schema')}; the archive is made from the PNG kit, version 1")
            parts = {part["id"]: part["sha256"] for part in manifest["parts"]}
        except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
            raise PackError(f"the baked kit has no readable set {step} ({type(error).__name__}); no archive was made") from error
        if links := hd_pack.symlinks_in(folder):
            raise PackError(f"the baked kit's {step} holds a symbolic link ({links[0]}); no archive was made")
        if missing := [part for part in parts if not (folder / f"{part}.png").is_file()]:
            raise PackError(f"the baked kit's {step} lacks {missing[0]} ({len(missing)} parts); no archive was made")
        listed = {f"{KIT}/{step}/{part}.png": digest for part, digest in parts.items()}
        self.expected.update(listed)
        self.kit_parts.update(listed)
        self.kit_manifests[step] = (f"{KIT}/{step}/manifest.json", manifest)
        self.expected[f"{KIT}/{step}/manifest.json"] = digest = hashlib.sha256(raw).hexdigest()
        return digest

    def snapshot(self) -> dict[str, tuple[int, int]]:
        """Archive name -> size and time of every file, in the order of the archive."""
        found = {f"{PACKS}/{self.pack_id}/{rel}": row for rel, row in hd_pack.snapshot(self.pack).items() if rel != ".hd-pack.lock"}
        for step in STEPS:
            found.update({f"{KIT}/{step}/{rel}": row for rel, row in hd_pack.snapshot(self.kit / step).items()})
        return dict(sorted(found.items()))

    def path(self, name: str) -> Path:
        pack = f"{PACKS}/{self.pack_id}/"
        return self.pack / name[len(pack):] if name.startswith(pack) else self.kit / name[len(KIT) + 1:]

    def stamp(self, form: str) -> str:
        """Changes with any file's name, size or time and with the form; a run that finds the same one has nothing to read."""
        settings = small_form.Encoder().stamp() if form == "small" else []
        return hashlib.sha256(json.dumps([self.stats, *settings] if settings else self.stats).encode()).hexdigest()

    def load(self, name: str) -> bytes:
        return self.path(name).read_bytes()

    def read(self, name: str) -> tuple[str, bytes, str]:
        data = self.load(name)
        digest = hashlib.sha256(data).hexdigest()
        if len(data) != self.stats[name][0]:
            raise PackError(f"{name} changed while it was read; no archive was made")
        if self.expected.get(name, digest) != digest:
            raise PackError(f"{name} is not the file its manifest names; no archive was made")
        return name, data, digest

    def contents(self):
        """Every file once, in order, read and hashed by several threads."""
        names = list(self.stats)
        with ThreadPoolExecutor(8) as pool:
            for start in range(0, len(names), BATCH):
                yield from pool.map(self.read, names[start:start + BATCH])

    def unchanged(self) -> None:
        if self.snapshot() != self.stats:
            raise PackError("the pack or the kit changed meanwhile; no archive was made, run the command again")

    def listing(self, digests: dict[str, str]) -> bytes:
        """The list of files; without digests of the same length, so its place can be kept at the head of the archive."""
        rows = [{"file": name, "bytes": size, "sha256": digests.get(name, EMPTY)} for name, (size, _) in self.stats.items()]
        return json.dumps({"schema": 1, "kind": LIST_KIND, "files": rows}, separators=(",", ":")).encode()

    def head(self, created: str, listing: bytes, digest: str) -> bytes:
        kit = hashlib.sha256("".join(f"{step} {sha}\n" for step, sha in self.steps.items()).encode()).hexdigest()
        return json.dumps({
            "schema": self.schema, "kind": KIND, "createdUtc": created,
            "pack": {"id": self.pack_id, "manifestSha256": self.manifest_sha, "fontsSha256": self.fonts_sha},
            "kit": {"sha256": kit, "steps": [{"step": step, "manifestSha256": sha} for step, sha in self.steps.items()]},
            "files": {"list": LIST, "listBytes": len(listing), "listSha256": digest, "count": len(self.stats), "bytes": self.bytes},
        }, indent=1).encode()


class Small(Sources):
    """The small form of the same pack and kit, as the writer of the archive takes it."""

    schema = 2

    def __init__(self, source: Sources, form: small_form.Form):
        self.source, self.files = source, form.files
        self.pack_id, self.fonts_sha, self.manifest_sha, self.steps = source.pack_id, source.fonts_sha, form.manifest_sha, form.steps
        self.stats = {name: (size, 0) for name, (_, size, _) in sorted(form.files.items())}
        self.expected = {name: digest for name, (_, _, digest) in form.files.items() if digest}
        self.check_names()

    def load(self, name: str) -> bytes:
        where = self.files[name][0]
        return where if isinstance(where, bytes) else where.read_bytes()

    def unchanged(self) -> None:
        self.source.unchanged()

    def content(self) -> str:
        """The hash of the list of files; only what no manifest names is read."""
        return hashlib.sha256(self.listing({name: self.expected.get(name) or self.read(name)[2] for name in self.stats})).hexdigest()


def store_of(settings: Path) -> Path:
    return settings.parent / "small"


@contextlib.contextmanager
def source_locks(pack: Path, kit: Path):
    """Holds the locks of the pack's and the kit's installs, so neither is changed meanwhile; waits for an install that is running."""
    limit = time.monotonic() + LOCK_WAIT_S
    lock = hd_pack.Lock(pack.parent)
    while True:
        try:
            lock.__enter__()
            break
        except PackError:
            if time.monotonic() >= limit:
                raise
            time.sleep(1.0)
    try:
        with kit_install.kit_lock(kit.parent, LOCK_WAIT_S):
            yield
    finally:
        lock.__exit__()


# ---- the archive -------------------------------------------------------------------------------

def _entry(name: str, when: time.struct_time) -> zipfile.ZipInfo:
    info = zipfile.ZipInfo(name, when[:6])
    info.external_attr = (stat.S_IFREG | 0o644) << 16
    return info


def _patch(archive: zipfile.ZipFile, info: zipfile.ZipInfo, data: bytes) -> None:
    """Writes the final content over an entry of the same length; the central directory, written at the end, takes the new check sum."""
    if len(data) != info.file_size:
        raise PackError(f"{info.filename} changed its length; no archive was made")
    info.CRC = zlib.crc32(data)
    archive.fp.seek(info.header_offset)
    archive.fp.write(info.FileHeader())
    archive.fp.write(data)


def write_archive(sources: Sources, target: Path) -> dict:
    """Writes the archive to `target` (a new file) and returns its description. The two descriptions stand first: their place is kept with empty hashes,
    which are filled in when every file has been read."""
    now = time.gmtime()
    created = time.strftime("%Y-%m-%dT%H:%M:%SZ", now)
    empty = sources.listing({})
    digests: dict[str, str] = {}
    try:
        with zipfile.ZipFile(target, "x", zipfile.ZIP_STORED) as archive:
            head, listing = _entry(HEAD, now), _entry(LIST, now)
            archive.writestr(head, sources.head(created, empty, EMPTY))
            archive.writestr(listing, empty)
            for name, data, digest in sources.contents():
                digests[name] = digest
                archive.writestr(_entry(name, now), data)
            sources.unchanged()
            final = sources.listing(digests)
            described = sources.head(created, final, hashlib.sha256(final).hexdigest())
            _patch(archive, head, described)
            _patch(archive, listing, final)
        with open(target, "rb") as file:
            os.fsync(file.fileno())
    except FileExistsError:
        raise
    except BaseException:
        target.unlink(missing_ok=True)
        raise
    return json.loads(described)


def read_head(path: Path) -> dict | None:
    """The description of an archive, from its first kilobytes; None for a file this command did not write."""
    with open(path, "rb") as file:
        raw = file.read(MAX_HEAD)
    if len(raw) < 30 or raw[:4] != b"PK\x03\x04":
        return None
    method, size, name, extra = *struct.unpack("<8xH", raw[:10]), *struct.unpack("<IHH", raw[22:30])
    start = 30 + name + extra
    if method != 0 or raw[30:30 + name] != HEAD.encode() or start + size > len(raw):
        return None
    try:
        head = json.loads(raw[start:start + size])
        if head["kind"] != KIND or head["schema"] not in (1, 2):
            return None
        str(head["createdUtc"]), str(head["files"]["listSha256"])
        return head
    except (ValueError, KeyError, TypeError):
        return None


# ---- the targets -------------------------------------------------------------------------------

def form_of(a) -> str:
    """The form the command line names, else the settings file, else the PNG files: the small one only after somebody chose it."""
    if a.form:
        return a.form
    try:
        form = json.loads(a.settings.read_text(encoding="utf-8")).get("form", FORMS[0])
    except (OSError, ValueError, AttributeError):  # `load_targets` says what is wrong with it
        return FORMS[0]
    if form not in FORMS:
        raise PackError(f"the settings file {a.settings.name} names the form {form!r}; it is one of {', '.join(FORMS)}")
    return form


def load_targets(settings: Path) -> list[tuple[str, Path]]:
    try:
        data = json.loads(settings.read_text(encoding="utf-8"))
    except FileNotFoundError:
        raise PackError(f"no settings file {settings.name} in local/hd-archive of the main checkout (docs/workflow/hd-pack.md says what it holds)") from None
    except (OSError, ValueError) as error:
        raise PackError(f"the settings file {settings.name} does not read ({type(error).__name__})") from None
    try:
        if data["kind"] != SETTINGS_KIND or data["schema"] != 1:
            raise ValueError
        targets = [(row["name"], Path(row["folder"]).expanduser()) for row in data["targets"]]
        if not targets or len({name for name, _ in targets}) != len(targets) or any(not isinstance(name, str) or not name or not folder.is_absolute() for name, folder in targets):
            raise ValueError
    except (ValueError, KeyError, TypeError):
        raise PackError(f"the settings file {settings.name} is not a list of targets with a name and an absolute folder") from None
    return targets


def load_state(settings: Path) -> dict:
    """Target name -> what the last run put there; a lost or broken file only makes the next run copy again."""
    try:
        data = json.loads((settings.parent / "state.json").read_text(encoding="utf-8"))
        rows = data.items() if isinstance(data, dict) else ()
        return {name: row for name, row in rows if isinstance(row, dict) and all(isinstance(row.get(key), str) for key in ("created", "stamp", "content")) and isinstance(row.get("file"), list)}
    except (OSError, ValueError):
        return {}


def file_mark(path: Path) -> list[int] | None:
    """Size and second of the archive in a target; a cloud folder may round the time below a second."""
    try:
        found = path.lstat()
    except OSError:
        return None
    return [found.st_size, int(found.st_mtime)] if stat.S_ISREG(found.st_mode) else None


def holds(folder: Path, row: dict | None) -> bool:
    """The target still has the file the row speaks of."""
    return row is not None and file_mark(folder / FILE_NAME) == row["file"]


def refusal(folder: Path, size: int) -> str | None:
    """Why a target cannot take an archive of this size, or None. Its folder may be missing, the one that holds it may not."""
    try:
        if not folder.parent.is_dir():
            return "the cloud folder is not on this Mac"
        if folder.exists() and not folder.is_dir():
            return "the target is not a folder"
        old = folder / FILE_NAME
        if os.path.lexists(old) and not stat.S_ISREG(old.lstat().st_mode):
            return f"{FILE_NAME} there is not a plain file"
        left = None if in_google_drive(folder) else file_mark(folder / PART_NAME)  # what an interrupted run left here goes before the copy
        free = shutil.disk_usage(folder if folder.is_dir() else folder.parent).free + (left[0] if left else 0)
        return f"not enough free space ({free / 1e9:.1f} GB, {(size + SPARE) / 1e9:.1f} GB needed)" if free < size + SPARE else None
    except OSError as error:
        return why(error)


def in_google_drive(folder: Path) -> bool:
    """The folder lies in the disk of Google Drive for desktop, where a file that another one replaces can go to the Drive's trash."""
    parts = folder.resolve().parts
    return any(above == "CloudStorage" and part.startswith("GoogleDrive-") for above, part in zip(parts, parts[1:]))


def write_over(path: Path, source, digest: str) -> None:
    """Writes the content into the file that is there, so it stays the same item of the Drive, and reads it again. Nothing is renamed or deleted.
    Until everything else is written, and after a failure, the first bytes are zeros: a half-written file has no description and is no archive."""
    first = source.read(MAX_HEAD)
    with os.fdopen(os.open(path, os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o644), "r+b") as file:
        def begin(data: bytes) -> None:
            file.seek(0)
            file.write(data)
            file.flush()
            os.fsync(file.fileno())
        try:
            begin(bytes(len(first)))
            shutil.copyfileobj(source, file, 8 * 1024 ** 2)
            file.truncate()
            file.flush()
            os.fsync(file.fileno())  # all of it is on the disk before the first bytes are
            begin(first)
            if hd_pack.sha256(path) != digest:
                raise PackError("the written file differs from what was to be written")
        except BaseException:
            with contextlib.suppress(OSError):
                begin(bytes(len(first)))
            raise


def blank_note(folder: Path) -> None:
    """Zeros over the old description, in place: a device that sees only the description must not offer an archive that is being written over."""
    with contextlib.suppress(FileNotFoundError), os.fdopen(os.open(folder / NOTE_NAME, os.O_RDWR | os.O_NOFOLLOW), "r+b") as file:
        file.write(bytes(min(os.fstat(file.fileno()).st_size, MAX_HEAD)))
        file.flush()
        os.fsync(file.fileno())


def put(archive: Path, digest: str, folder: Path) -> list[int]:
    """Copies the archive beside the old one, reads the copy again and only then puts it in its place; in Google Drive writes it over the old one."""
    folder.mkdir(exist_ok=True)
    if in_google_drive(folder):
        blank_note(folder)
        with open(archive, "rb") as source:
            write_over(folder / FILE_NAME, source, digest)
    else:
        put_beside(archive, digest, folder)
    mark = file_mark(folder / FILE_NAME)
    if mark is None:
        raise PackError("the copy is gone")
    return mark


def put_beside(archive: Path, digest: str, folder: Path) -> None:
    fresh = folder / PART_NAME  # this command's own name: what an interrupted run left is replaced
    try:
        fresh.unlink(missing_ok=True)
        shutil.copyfile(archive, fresh)
        with open(fresh, "rb") as file:
            os.fsync(file.fileno())
        if hd_pack.sha256(fresh) != digest:
            raise PackError("the copy differs from the archive")
        os.replace(fresh, folder / FILE_NAME)
    except BaseException:
        with contextlib.suppress(OSError):
            fresh.unlink(missing_ok=True)
        raise


def fitting_note(folder: Path, known: dict) -> bool:
    """The description beside the archive speaks of the archive that lies there; `known` has its date and content."""
    path = folder / NOTE_NAME
    try:
        if not stat.S_ISREG(path.lstat().st_mode) or path.stat().st_size > MAX_HEAD:
            return False
        note = json.loads(path.read_bytes())
        head, archive = note["description"], note["archive"]
        return (note["schema"], note["kind"], archive["file"], archive["bytes"], head["schema"] in (1, 2), head["kind"], head["createdUtc"], head["files"]["listSha256"]) == (
            1, NOTE_KIND, FILE_NAME, (folder / FILE_NAME).stat().st_size, True, KIND, known["created"], known["content"])
    except (OSError, ValueError, KeyError, TypeError):
        return False


def put_note(folder: Path) -> None:
    """Writes the description beside the archive, from the archive that lies there; the archive itself is not touched."""
    archive, path, fresh = folder / FILE_NAME, folder / NOTE_NAME, folder / NOTE_PART
    if getattr(archive.stat(), "st_flags", 0) & DATALESS:
        raise PackError("this Mac holds the archive only in the cloud")
    if os.path.lexists(path) and not stat.S_ISREG(path.lstat().st_mode):
        raise PackError(f"{NOTE_NAME} there is not a plain file")
    if (head := read_head(archive)) is None:
        raise PackError("the archive there has no description")
    note = {"schema": 1, "kind": NOTE_KIND, "archive": {"file": FILE_NAME, "bytes": archive.stat().st_size}, "description": head}
    data = json.dumps(note, indent=1).encode()
    if in_google_drive(folder):
        write_over(path, io.BytesIO(data), hashlib.sha256(data).hexdigest())
        return
    try:
        fresh.unlink(missing_ok=True)
        with open(fresh, "xb") as file:
            file.write(data)
            file.flush()
            os.fsync(file.fileno())
        os.replace(fresh, path)
    except BaseException:
        with contextlib.suppress(OSError):
            fresh.unlink(missing_ok=True)
        raise


def serve_note(name: str, folder: Path, row: dict, dry_run: bool = False) -> bool:
    """Puts the description beside an archive that is in its place, unless it is there; False when it could not."""
    if fitting_note(folder, row):
        return True
    if dry_run:
        print(f"{name}: would get {NOTE_NAME}")
        return True
    try:
        put_note(folder)
    except (OSError, PackError) as error:
        print(f"FAIL {name}: no {NOTE_NAME} beside the archive: {why(error) if isinstance(error, OSError) else error}")
        return False
    print(f"{name}: {NOTE_NAME} is beside the archive")
    return True


@contextlib.contextmanager
def one_run(settings: Path):
    settings.parent.mkdir(parents=True, exist_ok=True)
    with open(settings.parent / "publish.lock", "a") as handle:
        try:
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise PackError("another run is publishing the archive; wait for it") from None
        yield


# ---- the commands ------------------------------------------------------------------------------

def made(a, form: str, sources: Sources) -> Sources:
    """What goes into the archive: the sources themselves, or their small form, which is brought up to date first."""
    if form == "png":
        return sources
    small, report = small_form.build(sources, store_of(a.settings))
    small_form.print_report(report)
    return Small(sources, small)


def cmd_build(a) -> int:
    if a.dry_run or a.form == "png":
        raise PackError("--build makes the small form and has no other choice")
    with one_run(a.settings), source_locks(a.installed, a.kit):
        sources = Sources(a.installed, a.kit)
        small = made(a, "small", sources)
        sources.unchanged()
    print(f"PASS hd-archive build: {describe(small)}")
    return 0


def describe(sources: Sources) -> str:
    return f"{len(sources.stats)} files, {sources.bytes / 1e9:.2f} GB, pack {sources.manifest_sha[:12]}, fonts {(sources.fonts_sha or 'none')[:12]}"


def cmd_out(a) -> int:
    out = a.out.expanduser().resolve()
    if os.path.lexists(out):
        raise PackError(f"{out} exists; name a new file")
    if not out.parent.is_dir():
        raise PackError(f"{out.parent} is no folder")
    if any(guarded.resolve() in out.parents for guarded in (a.installed.parent, a.kit)):
        raise PackError("the archive may not lie in the pack's or the kit's folder")
    form = form_of(a)
    if a.dry_run:
        sources = Sources(a.installed, a.kit)
        print(f"DRY-RUN: would write {out} as the form {form} from {describe(sources)}; nothing changed")
        return 0
    started = time.monotonic()
    fresh = out.with_name(f".{out.name}.{os.getpid()}.part")
    try:
        with one_run(a.settings) if form == "small" else contextlib.nullcontext(), source_locks(a.installed, a.kit):
            sources = made(a, form, Sources(a.installed, a.kit))
            if refused := refusal(out.parent, sources.bytes):
                raise PackError(refused)
            write_archive(sources, fresh)
        if os.path.lexists(out):
            raise PackError(f"{out} appeared meanwhile; nothing was replaced")
        os.replace(fresh, out)
    finally:
        fresh.unlink(missing_ok=True)
    print(f"PASS hd-archive: {out}, {describe(sources)}, {out.stat().st_size} bytes, {time.monotonic() - started:.0f} s")
    return 0


def cmd_publish(a) -> int:
    targets, started = load_targets(a.settings), time.monotonic()
    if a.dry_run:
        return publish(a, targets, load_state(a.settings), started)
    with one_run(a.settings):
        return publish(a, targets, load_state(a.settings), started)


def expected_size(a, form: str, sources: Sources) -> int:
    """The bytes the archive needs; before the small form is made, those of its last build."""
    if form == "small" and a.dry_run:
        with contextlib.suppress(OSError, ValueError, KeyError, TypeError):
            return int(json.loads((store_of(a.settings) / "build.json").read_bytes())["bytes"])
    return sources.bytes


def publish(a, targets: list[tuple[str, Path]], state: dict, started: float) -> int:
    built = a.settings.parent / f"{FILE_NAME}.part"
    failed = 0
    try:
        with contextlib.nullcontext() if a.dry_run else source_locks(a.installed, a.kit):
            form, sources = form_of(a), Sources(a.installed, a.kit)
            stamp, todo = sources.stamp(form), []
            for name, folder in targets:
                if holds(folder, state.get(name)) and state[name].get("stamp") == stamp:
                    print(f"{name}: up to date, the archive of {state[name]['created']} is the installed HD")
                    failed += not serve_note(name, folder, state[name], a.dry_run)
                else:
                    todo.append((name, folder))
            if todo and not a.dry_run:
                sources = made(a, form, sources)
            size = expected_size(a, form, sources)
            for name, folder in list(todo):
                if refused := refusal(folder, size):
                    failed += 1
                    print(f"FAIL {name}: {refused}")
                    todo.remove((name, folder))
            if a.dry_run:
                for name, folder in todo:
                    print(f"{name}: would {'replace' if (folder / FILE_NAME).exists() else 'get'} {FILE_NAME} and {NOTE_NAME}")
                print(f"DRY-RUN: form {form} of {describe(sources)}; nothing changed")
                return 1 if failed else 0
            if todo:
                built.unlink(missing_ok=True)  # an interrupted run's
                if refused := refusal(built.parent, sources.bytes):
                    raise PackError(f"no archive was made: {refused}")
                head = write_archive(sources, built)
        if todo:
            digest, content = hd_pack.sha256(built), head["files"]["listSha256"]
            print(f"archive: {describe(sources)}, {built.stat().st_size} bytes, sha256 {digest[:12]}, {time.monotonic() - started:.0f} s")
        for name, folder in todo:
            if in_google_drive(folder) and (left := [part for part in (PART_NAME, NOTE_PART) if os.path.lexists(folder / part)]):
                print(f"{name}: {', '.join(left)} of an older version of this command lies there and takes space; delete it by hand and then in the trash of the Drive")
            begun = time.monotonic()
            row = state.get(name)
            if holds(folder, row) and row.get("content") == content:
                row["stamp"] = stamp
                print(f"{name}: up to date, the archive of {row['created']} holds the same files")
            else:
                over = in_google_drive(folder)
                if over and state.pop(name, None):  # from here on the old archive is given up; without its row the next run writes again
                    with contextlib.suppress(OSError):
                        hd_pack.atomic_write(a.settings.parent / "state.json", json.dumps(state, indent=1).encode())
                try:
                    mark = put(built, digest, folder)
                except (OSError, PackError) as error:
                    failed += 1
                    print(f"FAIL {name}: {why(error) if isinstance(error, OSError) else error}; {'the archive there may be unfinished, run --publish again' if over else 'the old archive stays'}")
                    continue
                state[name] = {"created": head["createdUtc"], "stamp": stamp, "content": content, "file": mark, "form": form}
                print(f"{name}: {FILE_NAME} of {head['createdUtc']} is there, compared by its hash, {time.monotonic() - begun:.0f} s")
            served = serve_note(name, folder, state[name])  # after the archive: until then the old description names another size
            try:
                hd_pack.atomic_write(a.settings.parent / "state.json", json.dumps(state, indent=1).encode())
            except OSError as error:  # the target has its archive; only the next run does not know it
                served = False
                print(f"FAIL {name}: its state could not be noted ({why(error)}), the next run copies again")
            failed += not served
    finally:
        if not a.dry_run:
            built.unlink(missing_ok=True)
    print(f"{'FAIL' if failed else 'PASS'} hd-archive publish: {len(targets) - failed} of {len(targets)} targets done, {time.monotonic() - started:.0f} s")
    return 1 if failed else 0


CLOUD_KEYS = ("kCFURLIsUbiquitousItemKey", "kCFURLUbiquitousItemIsUploadedKey", "kCFURLUbiquitousItemIsUploadingKey")


def cloud_flags(path: Path) -> list[bool | None]:
    """What macOS knows of a file under CLOUD_KEYS, asked of CoreFoundation; None for what it does not say."""
    core = ctypes.CDLL("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")
    reference = ctypes.c_void_p
    core.CFURLCreateFromFileSystemRepresentation.restype = reference
    core.CFURLCreateFromFileSystemRepresentation.argtypes = [reference, ctypes.c_char_p, ctypes.c_long, ctypes.c_ubyte]
    core.CFURLCopyResourcePropertyForKey.restype = ctypes.c_ubyte
    core.CFURLCopyResourcePropertyForKey.argtypes = [reference, reference, ctypes.POINTER(reference), reference]
    core.CFBooleanGetValue.restype, core.CFBooleanGetValue.argtypes = ctypes.c_ubyte, [reference]
    core.CFRelease.restype, core.CFRelease.argtypes = None, [reference]
    raw = os.fsencode(path)
    url = core.CFURLCreateFromFileSystemRepresentation(None, raw, len(raw), 0)
    if not url:
        return [None] * len(CLOUD_KEYS)
    try:
        flags: list[bool | None] = []
        for key in CLOUD_KEYS:
            value = reference()
            known = core.CFURLCopyResourcePropertyForKey(url, reference.in_dll(core, key), ctypes.byref(value), None) and value.value
            flags.append(bool(core.CFBooleanGetValue(value)) if known else None)
            if known:
                core.CFRelease(value)
        return flags
    finally:
        core.CFRelease(url)


def upload_state(path: Path) -> str:
    """What macOS says of the upload of a file in a cloud folder."""
    try:
        cloud, uploaded, uploading = cloud_flags(path)
    except (OSError, AttributeError, ValueError):  # no macOS
        return "upload unknown"
    if not cloud:
        return "upload unknown (not a cloud file for macOS)"
    return "uploaded" if uploaded else "uploading" if uploading else "not uploaded yet"


class Contents:
    """The hash of the file list each form of the installed HD has, found out only when it is asked for."""

    def __init__(self, a, sources: Sources):
        self.a, self.sources, self.known, self.why = a, sources, {}, None

    def of(self, form: str) -> str | None:
        if form not in self.known:
            self.known[form] = None
            if form == "png":
                self.known[form] = hashlib.sha256(self.sources.listing({file: digest for file, _, digest in self.sources.contents()})).hexdigest()
            else:
                try:
                    small = small_form.known(self.sources, store_of(self.a.settings))
                    if small is None:
                        self.why = "the small form of the installed HD is not built here"
                    else:
                        self.known[form] = Small(self.sources, small).content()
                except (PackError, KeyError, TypeError) as error:
                    self.why = str(error) if isinstance(error, PackError) else "the manifest does not say the size of a picture"
        return self.known[form]

    def verdict(self, content: str, form: str, held: str) -> str:
        """`held` is the form of the archive there; a target served before there were two has none noted and holds the PNG files."""
        if content == self.of(form):
            return "the installed HD"
        other = FORMS[1 - FORMS.index(form)]
        if content == self.of(other):
            return f"the installed HD, but as the form {other}, run --publish"
        return f"not known whether it is the installed HD ({self.why})" if held == "small" and self.why else "NOT the installed HD, run --publish"


def cmd_status(a) -> int:
    targets, state, form = load_targets(a.settings), load_state(a.settings), form_of(a)
    sources = Sources(a.installed, a.kit)
    contents = Contents(a, sources)
    try:
        stamp = sources.stamp(form)
    except PackError:  # no cwebp: only the contents tell
        stamp = None
    print(f"installed HD: {describe(sources)}; the form to publish: {form}")
    for name, folder in targets:
        path, row = folder / FILE_NAME, state.get(name)
        try:
            if file_mark(path) is None:
                print(f"{name}: no archive" if folder.parent.is_dir() else f"{name}: the cloud folder is not on this Mac")
                continue
            known = row if holds(folder, row) else None
            if known is None:
                if getattr(path.stat(), "st_flags", 0) & DATALESS:
                    print(f"{name}: an archive that this Mac holds only in the cloud and this command did not put there; not read")
                    continue
                if (head := read_head(path)) is None:
                    print(f"{name}: a file that this command did not make, {upload_state(path)}")
                    continue
                known = {"created": head["createdUtc"], "content": head["files"]["listSha256"], "form": FORMS[head["schema"] - 1]}
            # when the times differ, or the archive came from elsewhere, only the content tells
            same = "the installed HD" if stamp and known.get("stamp") == stamp else contents.verdict(known["content"], form, known.get("form", "png"))
            print(f"{name}: archive of {known['created']}, {same}, {upload_state(path)}; {NOTE_NAME} {'fits it' if fitting_note(folder, known) else 'is missing or of another archive, run --publish'}")
        except OSError as error:
            print(f"{name}: {why(error)}")
    return 0


def configure(command: argparse.ArgumentParser) -> None:
    what = command.add_mutually_exclusive_group(required=True)
    what.add_argument("--out", type=Path, metavar="FILE", help="write the archive to this new file")
    what.add_argument("--publish", action="store_true", help="make the archive once and put it into every target of the settings file that has not the installed HD yet")
    what.add_argument("--status", action="store_true", help="the date of each target's archive, whether it is the installed HD, and its upload")
    what.add_argument("--build", action="store_true", help="only make the small form in local/hd-archive/small and say what is in it")
    command.add_argument("--form", choices=FORMS, help="small: WebP for other devices; png: the files as they are (default: \"form\" of the settings file, else png)")
    command.add_argument("--dry-run", action="store_true", help="with --out or --publish: say what would be written and change nothing")
    command.add_argument("--installed", type=Path, default=hd_pack.DEFAULT_INSTALLED, help="the pack folder (default: the installed pack)")
    command.add_argument("--kit", type=Path, help="the folder of the baked sets (default: local/steamwoven-ui/baked of the main checkout)")
    command.add_argument("--settings", type=Path, help="the targets (default: local/hd-archive/targets.json of the main checkout); the state lies beside it")


def run(a) -> int:
    try:
        a.kit, a.settings = a.kit or default_kit(), a.settings or default_settings()
        return (cmd_out if a.out else cmd_publish if a.publish else cmd_build if a.build else cmd_status)(a)
    except (PackError, InstallError, pack_fonts.FontRefused) as error:
        print(f"FAIL hd-archive: {error}", file=sys.stderr)
    except OSError as error:
        print(f"FAIL hd-archive: {why(error)}", file=sys.stderr)
    return 1
