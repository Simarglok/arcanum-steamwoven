"""The small form of the HD, for other devices: the installed PNG pack and the baked kit as WebP (docs/workflow/hd-pack.md, "The small form").

Large backdrops, schematics and maps are lossy where nobody sees it (`LIMIT`), everything else is lossless with exactly the pixels of its PNG; equal files of the
pack go in once. The PNG pack and the kit are only read. The store beside the archive's settings holds the encoded pictures, each under its own SHA-256, and
`pictures.json`, which says which source under which settings gave which one: an unchanged picture is never encoded again. Nothing but the store is written;
what no picture uses any more goes from it at the end of a build. Used by `hd_archive.py`. (ARC-DEV-7069)
"""
from __future__ import annotations

from collections import Counter
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
from pathlib import Path
import shutil
import signal
import struct
import subprocess
import tempfile
import time

from tools.hd_pack import hd_pack, layout
from tools.hd_pack.hd_pack import PackError
from tools.steamwoven_ui.schematics import schematic

ENCODER = Path(__file__).with_name("small_encode.py")
LOSSLESS = ["-lossless", "-exact", "-q", "75", "-m", "4"]
LOSSY = ["-q", "95", "-m", "4", "-sharp_yuv", "-alpha_q", "100", "-exact"]
LIMIT = 5.0  # of 255: the worst 8 x 8 block at the game's scale
MIN_AREA = 600 * 600  # a smaller picture stays lossless
LOSSY_FOLDERS = ("panels", "schematics", "maps")  # interface/<screen>/<one of these>/: backdrops, schematics, the world map; never town tiles, buttons, items, fonts, portraits
LOSSY_LOOSE = ("main-menu-16x9.png", "splash/")  # the pictures outside the manifest
PACKS = "hd-packs"  # the folder of the packs in the archive
UNITS, SCREEN = 600, 1440  # the game's height in units, and the screen's in pixels at which a loss is judged
MEASURE = 1  # raise it when small_encode.worst_block changes
LEFT_OUT = (*layout.INDEX_FILES, layout.MAP_FILE)  # only the tools of the PNG pack read them, and they name its files
FORM = 1  # raise it when `Form` or the choice in `Plan` changes what goes in
SAVE_EVERY = 5000
SPARE = 256 * 1024 ** 2  # free space kept beside the store


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


class Encoder:
    """`cwebp` of this Mac with the settings of the form."""

    def __init__(self):
        tool = shutil.which("cwebp")
        if tool is None:
            raise PackError("cwebp is not installed, and the small form is made with it: brew install webp")
        try:
            self.version = subprocess.run([tool, "-version"], capture_output=True, text=True, check=True).stdout.split()[0]
        except (OSError, subprocess.CalledProcessError, IndexError) as error:
            raise PackError(f"cwebp does not say its version ({type(error).__name__})") from None
        self.tool = tool
        self.settings = {"cwebp": self.version, "lossless": LOSSLESS, "lossy": LOSSY, "limit": LIMIT, "measure": MEASURE}
        self.lossless_key = digest(json.dumps([self.version, LOSSLESS]).encode())[:12]
        self.lossy_key = digest(json.dumps(self.settings).encode())[:12]

    def stamp(self) -> list:
        """All that decides the form besides the sources; more than the keys, so a change of the choice encodes only what it must."""
        return [self.settings, FORM, MIN_AREA, LOSSY_FOLDERS, LOSSY_LOOSE, UNITS, SCREEN, LEFT_OUT]

    def key(self, source: str, lossy: bool, scale: float) -> str:
        return f"{source}-{self.lossy_key}-{scale:.4f}" if lossy else f"{source}-{self.lossless_key}"

    def run(self, jobs: list[tuple], out: Path):
        """Encodes `(path, sha256, lossy allowed, scale)` and yields one row for each, in order."""
        with tempfile.TemporaryDirectory(prefix="steamwoven-small-form-") as folder:
            plan = Path(folder) / "jobs.json"
            plan.write_text(json.dumps({"tool": self.tool, "out": str(out), "lossless": LOSSLESS, "lossy": LOSSY, "limit": LIMIT, "jobs": jobs}))
            with open(Path(folder) / "errors", "w+") as errors:
                process = subprocess.Popen([str(schematic.venv_python()), "-I", "-B", str(ENCODER), str(plan)], stdout=subprocess.PIPE, stderr=errors, text=True,
                                           start_new_session=True)  # so its workers can be stopped with it
                try:
                    for line in process.stdout:
                        yield json.loads(line)
                    if process.wait():
                        errors.seek(0)
                        raise PackError(f"the small form was not made: {(errors.read().strip().splitlines() or ['the encoder failed'])[-1]}")
                finally:
                    if process.poll() is None:
                        os.killpg(process.pid, signal.SIGKILL)
                    process.wait()
                    process.stdout.close()


class Store:
    """`<folder>/pictures/<2 hex>/<sha256>.webp` and the rows that say where each came from."""

    def __init__(self, folder: Path):
        self.folder, self.pictures, self.index = folder, folder / "pictures", folder / "pictures.json"
        try:
            rows = json.loads(self.index.read_bytes())
            self.rows = rows if isinstance(rows, dict) else {}
        except (OSError, ValueError):
            self.rows = {}  # a lost list only costs another encoding

    def path(self, row: dict) -> Path:
        return self.pictures / row["file"][:2] / f"{row['file']}.webp"

    def whole(self, row: dict) -> bool:
        try:
            return hd_pack.sha256(self.path(row)) == row["file"]
        except OSError:
            return False

    def save(self) -> None:
        hd_pack.atomic_write(self.index, json.dumps(self.rows, separators=(",", ":")).encode())

    def prune(self, used: set[str]) -> int:
        """Removes what no picture of this build uses; only files this store named itself."""
        self.rows = {key: row for key, row in self.rows.items() if key in used}
        self.save()
        keep, gone = {row["file"] for row in self.rows.values()}, 0
        for path in self.pictures.glob("??/*"):  # with the temporary files of a killed run
            if path.suffix != ".webp" or path.stem not in keep:
                path.unlink()
                gone += 1
        return gone


class Plan:
    """Which picture of the sources goes into the form, and how. `sources` is the `hd_archive.Sources` of the PNG pack and kit."""

    def __init__(self, sources, encoder: Encoder):
        self.sources, self.encoder = sources, encoder
        self.pack_root = f"{PACKS}/{sources.pack_id}/"
        self.manifest, _ = hd_pack.load_manifest(sources.pack)
        listed = {self.pack_root + entry["file"]: entry for entry in self.manifest["entries"]}
        self.jobs: dict[str, tuple] = {}  # archive name of the PNG -> (path, sha256, lossy allowed, scale)
        self.plain: list[str] = []  # files that go in as they are
        for name in sources.stats:
            rel = name.removeprefix(self.pack_root)
            if name in listed:
                entry = listed[name]
                area = entry["legacy"]["width"] * entry["legacy"]["height"] * self.manifest["scale"] ** 2
                folders = entry["file"].split("/")
                lossy = area >= MIN_AREA and entry["kind"] != hd_pack.TOWN_KIND and len(folders) > 3 and folders[0] == "interface" and folders[2] in LOSSY_FOLDERS
                self.jobs[name] = (str(sources.path(name)), entry["sha256"], lossy, SCREEN / UNITS / self.manifest["scale"])
            elif name.startswith(self.pack_root) and rel.endswith(".png") and rel.startswith(LOSSY_LOOSE):
                path = sources.path(name)
                head = path.read_bytes()[:24]
                width, height = struct.unpack(">II", head[16:24]) if len(head) == 24 else (0, 0)
                self.jobs[name] = (str(path), hd_pack.sha256(path), width * height >= MIN_AREA, min(1.0, SCREEN / max(1, height)))
            elif not name.startswith(self.pack_root) and name in sources.kit_parts:
                self.jobs[name] = (str(sources.path(name)), sources.expected[name], False, 1.0)
            elif rel not in LEFT_OUT and name not in sources.manifests:
                self.plain.append(name)
        self.keys = {name: encoder.key(*job[1:]) for name, job in self.jobs.items()}


class Form:
    """The finished small form: archive name -> where its bytes are. The manifests are made here and hold no date, so the same HD gives the same form."""

    def __init__(self, plan: Plan, rows: dict[str, dict], store: Store):
        sources, self.files = plan.sources, {}  # name -> (path or bytes, size, sha256 or None)
        self.kinds, self.shared = Counter(), 0
        first: dict[tuple, str] = {}
        entries = []
        for entry in plan.manifest["entries"]:
            row = rows[plan.keys[plan.pack_root + entry["file"]]]
            same = (row["file"], entry["legacy"]["width"], entry["legacy"]["height"])
            if same in first:
                self.shared += 1
            else:
                first[same] = entry["file"].removesuffix(".png") + ".webp"
                self._picture(plan.pack_root + first[same], row, store)
            entries.append({**entry, "file": first[same], "sha256": row["file"], "bytes": row["bytes"]})
        self.manifest_sha = self._made(plan.pack_root + "manifest.json", {**plan.manifest, "schema": 2, "entries": entries})
        for name in plan.jobs:
            if name.startswith(plan.pack_root) and name not in sources.expected:
                self._picture(name.removesuffix(".png") + ".webp", rows[plan.keys[name]], store)
        self.steps = {}
        for step, (name, manifest) in sources.kit_manifests.items():
            parts = []
            for part in manifest["parts"]:
                source = name.removesuffix("manifest.json") + part["id"] + ".png"
                row = rows[plan.keys[source]]
                self._picture(source.removesuffix(".png") + ".webp", row, store)
                parts.append({**part, "format": "webp", "sha256": row["file"], "bytes": row["bytes"]})
            self.steps[step] = self._made(name, {**manifest, "schema": 2, "parts": parts,
                                                 "set_sha256": digest(json.dumps(parts, sort_keys=True, separators=(",", ":")).encode())})
        for name in plan.plain:
            self.files[name] = (sources.path(name), sources.stats[name][0], sources.expected.get(name))

    def _picture(self, name: str, row: dict, store: Store) -> None:
        if name in self.files:
            raise PackError(f"two pictures would be {name}; no small form was made")
        self.kinds[row["kind"]] += 1
        self.files[name] = (store.path(row), row["bytes"], row["file"])

    def _made(self, name: str, content: dict) -> str:
        data = json.dumps(content, separators=(",", ":")).encode()
        self.files[name] = (data, len(data), digest(data))
        return self.files[name][2]


def known(sources, folder: Path) -> Form | None:
    """The form of the installed HD when every picture of it was encoded before; nothing is encoded or written."""
    plan, store = Plan(sources, Encoder()), Store(folder)
    return Form(plan, store.rows, store) if all(key in store.rows for key in plan.keys.values()) else None


def build(sources, folder: Path) -> tuple[Form, dict]:
    """Encodes what is new, checks what is there and returns the form and the report, which also lies in the store as `build.json`."""
    started, encoder = time.monotonic(), Encoder()
    plan, store = Plan(sources, encoder), Store(folder)
    store.pictures.mkdir(parents=True, exist_ok=True)
    wanted = {plan.keys[name]: job for name, job in plan.jobs.items()}
    there = [key for key in wanted if key in store.rows]
    with ThreadPoolExecutor(8) as pool:
        whole = {key for key, good in zip(there, pool.map(lambda key: store.whole(store.rows[key]), there)) if good}
    todo = [(key, job) for key, job in wanted.items() if key not in whole]
    if todo:
        needed = sum(Path(job[0]).stat().st_size for _, job in todo) + SPARE
        if (free := shutil.disk_usage(folder).free) < needed:
            raise PackError(f"not enough free space for the small form ({free / 1e9:.1f} GB, {needed / 1e9:.1f} GB needed)")
        print(f"small form: {len(todo)} of {len(wanted)} pictures to encode", flush=True)
        for key, _ in todo:
            store.rows.pop(key, None)
        try:
            for count, ((key, _), row) in enumerate(zip(todo, encoder.run([job for _, job in todo], store.pictures), strict=True), 1):
                store.rows[key] = row
                if count % SAVE_EVERY == 0:
                    store.save()
                    print(f"small form: {count} encoded, {time.monotonic() - started:.0f} s", flush=True)
        finally:
            store.save()  # an interrupted build goes on from here
    form = Form(plan, store.rows, store)
    removed = store.prune(set(wanted))
    report = summary(plan, store.rows, form)
    report.update(createdUtc=time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), settings=encoder.settings, sourceManifestSha256=sources.manifest_sha,
                  encoded=len(todo), removed=removed, seconds=round(time.monotonic() - started, 1))
    hd_pack.atomic_write(folder / "build.json", json.dumps(report, indent=1).encode())
    return form, report


def group_of(plan: Plan, name: str) -> str:
    if not name.startswith(plan.pack_root):
        return "kit"
    parts = name.removeprefix(plan.pack_root).split("/")
    return parts[1] if parts[0] == "interface" and len(parts) > 2 else "other pictures"


def summary(plan: Plan, rows: dict[str, dict], form: Form) -> dict:
    """What the form holds: for each group its files and bytes before and after, the kinds, and the large pictures by their worst block."""
    groups: dict[str, Counter] = {}
    large: dict[str, list] = {"lossy": [], "lossless": []}
    for name, key in plan.keys.items():
        row, group = rows[key], groups.setdefault(group_of(plan, name), Counter())
        group["sources"] += 1
        group["pngBytes"] += plan.sources.stats[name][0]
        if "error" in row:
            large[row["kind"]].append({"file": name.removeprefix(plan.pack_root), **{key: row[key] for key in ("error", "sourceBytes", "losslessBytes", "lossyBytes")}})
    for name, (source, size, _) in form.files.items():
        if name.endswith(".webp"):
            group = groups[group_of(plan, name)]
            group["files"] += 1
            group["bytes"] += size
    for rest in large.values():
        rest.sort(key=lambda row: (-row["error"], row["file"]))
    return {"files": len(form.files), "bytes": sum(size for _, size, _ in form.files.values()), "sourceFiles": len(plan.sources.stats), "sourceBytes": plan.sources.bytes,
            "kinds": dict(form.kinds), "shared": form.shared, "groups": {name: dict(row) for name, row in sorted(groups.items(), key=lambda item: -item[1]["pngBytes"])},
            "lossy": large["lossy"], "keptLossless": large["lossless"]}


def print_report(report: dict) -> None:
    kinds = report["kinds"]
    print(f"small form: {report['files']} files, {report['bytes'] / 1e9:.2f} GB instead of {report['sourceFiles']} files, {report['sourceBytes'] / 1e9:.2f} GB; "
          f"{kinds.get('lossless', 0)} lossless, {kinds.get('lossy', 0)} lossy, {report['shared']} pictures share a file of another; "
          f"{report['encoded']} encoded, {report['removed']} old ones removed, cwebp {report['settings']['cwebp']}, {report['seconds']:.0f} s")
    for name, row in report["groups"].items():
        print(f"  {name}: {row['sources']} PNG of {row['pngBytes'] / 1e6:.1f} MB, {row.get('files', 0)} WebP of {row.get('bytes', 0) / 1e6:.1f} MB")
    for title, rows in (("worst lossy pictures", report["lossy"]), ("large pictures kept lossless", report["keptLossless"])):
        if rows:
            print(f"  {title} ({len(rows)}), worst block of 255: " + ", ".join(f"{row['file']} {row['error']:.1f}" for row in rows[:8]))
