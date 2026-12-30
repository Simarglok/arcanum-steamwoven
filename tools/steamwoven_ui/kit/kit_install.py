"""ARC-DEV-3475: installs the accepted Steamwoven masters into the baked sets the game reads, and says what is missing.

    python3 -B tools/steamwoven_ui/kit_install.py [--masters DIR] [--out DIR] [--kit FILE] [--dry-run]

The HD task or group that installed accepted masters runs it after its merge (playbook, "Running an HD task in Orca"); no package or daily build
does (ARC-DEV-6220). Defaults: `local/steamwoven-ui/masters` and `.../baked` of the main checkout.

The accepted parts are the `kit.json` parts that have a master file, and those `kit.json` calls `master` or `baked` (but for the arts
`icon_rule.py` makes: they go into the HD pack, not the kit). The tool bakes what is missing or older than its master (`bake.py`, only those
parts) and then compares every step's set with that list: a part that is still missing or stale fails the run (exit 1) and is named. A PNG in
the masters folder that is not a `kit.json` part is warned about and left alone. With neither a masters folder nor a baked folder the machine
has no kit and the run says so and passes. `--dry-run` bakes nothing and only compares. The centring and edge check of the socketed masters (`socket_check.py`, ARC-DEV-4214) adds `WARN` lines and never fails the run.

ARC-UI-6065: a task installs its accepted parts into the shared kit only with these two commands (playbook, "Running an HD task in Orca"):

    kit_install.py hashes --parts ID,ID > EXPECT.json        # when the candidates are measured: what the kit holds of these parts now
    kit_install.py parts TASK --from DIR --parts ID,ID --expect EXPECT.json [--timeout 900] [--drop-step-pictures] [--dry-run]

DIR is laid out like the kit's `masters/` (`ID.png`, and `steps/STEP/ID.png` with its `.json`); `DIR/provenance/<kind>/ID.json` go to the kit's
`provenance/`. The run waits for the lock `work/kit-install.lock` (the one `/usr/bin/lockf` takes), checks the candidates, stops before the
first write when a part is no longer what EXPECT.json says, copies the kit (below), writes, bakes these parts only and compares every file of the kit before and after: a changed file that is not of the list is a failure and
is named. A failed bake puts the task's own files back. `--root` names another kit (a copy). The plain run above takes the same lock when it
writes the shared kit.

ARC-DEV-6405: every one of these runs first copies what it replaces to `backup-pre-TASK/` (`-2`, `-3` for a later round; `backup-pre-bake-DATE`
for the plain run) and notes what it adds, and the first one of a day copies the whole kit to `backup-full-DATE/` (`kit_copies.py`); without
these copies it writes nothing. One command puts the kit back as it was before a run:

    kit_install.py restore backup-pre-TASK [--dry-run]

`kit_install.py full-copy` makes the full copy of the day alone, with no install; when today's is there it is compared with its own hashes.
"""
from __future__ import annotations

import argparse
import contextlib
import fcntl
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import bake  # noqa: E402
from tools.steamwoven_ui import image_archive  # noqa: E402
from tools.steamwoven_ui import kit_copies  # noqa: E402
from tools.steamwoven_ui import kit_guard  # noqa: E402
from tools.steamwoven_ui.kit_copies import InstallError, file_hash, tree  # noqa: E402
from tools.steamwoven_ui import prompt_library  # noqa: E402
from tools.steamwoven_ui import socket_check  # noqa: E402

HD_PACK_ART = "rule:icon_rule:"  # the provenance of a part whose frames go into the HD pack (`pack_plan.py`), never into the masters folder
INSTALLED = ("master", "baked")
LOCK = Path("work/kit-install.lock")  # under the kit root
LOCK_WAIT_S = 900.0
RESTORE_WAIT_S = 60.0  # for a bake.py run by hand, which takes only the bake's own lock

def _caller_holding(path: Path) -> int | None:
    """The process this one was started from that has the lock file open (a `lockf` around this command); None when there is none or it cannot be told."""
    try:
        parents = {int(pid): int(parent) for pid, parent in (line.split() for line in
                   subprocess.run(["ps", "-axo", "pid=,ppid="], capture_output=True, text=True, timeout=20).stdout.splitlines())}
        openers = {int(pid) for pid in subprocess.run(["lsof", "-t", "--", str(path)], capture_output=True, text=True, timeout=20).stdout.split()}
    except (OSError, ValueError, subprocess.SubprocessError):
        return None
    pid = parents.get(os.getpid(), 0)
    while pid > 1:
        if pid in openers:
            return pid
        pid = parents.get(pid, 0)
    return None


@contextlib.contextmanager
def kit_lock(root: Path, timeout: float = LOCK_WAIT_S):
    """Hold the kit's install lock, a flock(2) lock as `/usr/bin/lockf` takes it; InstallError after `timeout` seconds of waiting,
    and at once when the command that started this one holds it: that wait would never end."""
    path = root / LOCK
    path.parent.mkdir(parents=True, exist_ok=True)
    limit = time.monotonic() + timeout
    asked = False
    while True:
        handle = open(path, "a")
        try:
            while True:
                try:
                    fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
                    break
                except BlockingIOError:
                    if not asked and (caller := _caller_holding(path)):
                        raise InstallError(f"this command runs inside a lock on {path} that its own caller holds (process {caller}, a lockf around it); "
                                           "nothing written. Run it without the lockf: it takes the lock itself") from None
                    asked = True
                    if time.monotonic() >= limit:
                        raise InstallError(f"another install holds {path} for {timeout:.0f} s; nothing written, run the command again "
                                           "(and never inside a lock on that file)") from None
                    time.sleep(0.2)
            try:
                current = os.path.samestat(os.fstat(handle.fileno()), os.stat(path))
            except FileNotFoundError:
                current = False
            if current:
                with kit_guard.writing():
                    yield
                return
        finally:
            handle.close()  # frees the lock; a lockf without -k removed the file while this run waited: take the new one


def part_files(root: Path, part_id: str) -> list[str]:
    """The files under `masters/` that make up a part, whether or not they exist, as paths below the kit root."""
    masters = root / "masters"
    return [f"masters/{part_id}.png"] + [path.relative_to(root).as_posix() for step in bake.STEPS for path in bake.step_picture_paths(masters, step, part_id)]


def part_hashes(root: Path, ids: list[str]) -> dict[str, dict[str, str]]:
    """Part id -> the content hashes of its files in the kit; a new part has none."""
    return {part_id: {name: digest for name in part_files(root, part_id) if (digest := file_hash(root / name))} for part_id in ids}


def _manifest_rows(root: Path) -> dict[tuple[str, str], dict]:
    manifests = {step: bake.read_manifest(bake.set_dir(root / "baked", step)) for step in bake.STEPS}
    return {(step, part["id"]): part for step, manifest in manifests.items() if manifest for part in manifest["parts"]}


def _candidate_files(source: Path, ids: list[str]) -> dict[str, bytes]:
    """Path below the kit root -> the content that goes there, read once: what is checked is what is installed."""
    found: dict[str, bytes] = {}
    for part_id in ids:
        for name in part_files(source, part_id):
            path = source / Path(name).relative_to("masters")
            if path.is_file():
                found[name] = path.read_bytes()
        if f"masters/{part_id}.png" not in found:
            raise InstallError(f"{part_id}: no {source / (part_id + '.png')}; nothing written")
        for kind in sorted(path for path in (source / "provenance").glob("*") if path.is_dir()):
            if (kind / f"{part_id}.json").is_file():
                found[f"provenance/{kind.name}/{part_id}.json"] = (kind / f"{part_id}.json").read_bytes()
    return found


def _check_candidates(files: dict[str, bytes], ids: list[str], kit: Path) -> None:
    """Bake the candidates into a throw-away folder: whatever the bake would refuse stops the run before the kit is touched."""
    with tempfile.TemporaryDirectory() as scratch:
        masters = Path(scratch, "masters")
        for name, data in files.items():
            if name.startswith("masters/"):
                target = Path(scratch, name)
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(data)
        report = bake.bake(masters, Path(scratch, "baked"), list(bake.STEPS), set(ids), kit=kit)
    if report.errors:
        raise InstallError("the candidates do not bake, nothing written: " + "; ".join(report.errors))


def _restore_rows(root: Path, step: str, ids: list[str], rows: dict[tuple[str, str], dict]) -> None:
    """Put the old rows of the parts into the step's manifest as it is now: a bake of other parts may have written it since."""
    limit = time.monotonic() + RESTORE_WAIT_S
    while True:
        try:
            with bake.Lock(root / "baked"):
                directory = bake.set_dir(root / "baked", step)
                manifest = bake.read_manifest(directory)
                if manifest is None:
                    raise OSError(f"no valid manifest in {directory}")
                parts = [part for part in manifest["parts"] if part["id"] not in ids] + [rows[step, part_id] for part_id in ids if (step, part_id) in rows]
                parts.sort(key=lambda part: part["id"])
                if parts != manifest["parts"]:
                    bake._write_atomic(directory / "manifest.json", bake.manifest_bytes(step, parts))
                return
        except RuntimeError:  # another bake is running
            if time.monotonic() >= limit:
                raise
            time.sleep(0.2)


def _restore(root: Path, backup: Path, before: dict[str, str], names: list[str], ids: list[str], rows: dict[tuple[str, str], dict]) -> list[str]:
    """Put the task's own files and manifest rows back; goes on after an error and returns what is not as it was."""
    failed = []
    for name in names:
        try:
            if file_hash(root / name) == before.get(name):
                continue
            if name in before:
                bake._write_atomic(root / name, (backup / name).read_bytes())
            else:
                (root / name).unlink(missing_ok=True)
        except OSError as error:
            failed.append(f"{name} ({error})")
    for step in bake.STEPS:
        name = f"baked/{step}/manifest.json"
        try:
            if file_hash(root / name) == before.get(name):
                continue
            _restore_rows(root, step, ids, rows)
        except (OSError, RuntimeError) as error:
            failed.append(f"{name} ({error})")
    return failed


def install_parts(root: Path, task: str, source: Path, ids: list[str], expected: dict[str, dict[str, str]], *, kit: Path = bake.KIT,
                  timeout: float = LOCK_WAIT_S, drop_step_pictures: bool = False, dry_run: bool = False) -> list[str]:
    """ARC-UI-6065: install the parts `ids` of the folder `source` into the kit at `root` (see the module doc); the output lines, or
    InstallError. `expected` is `part_hashes` of the kit as the candidates were made from it."""
    image_archive.check_task(task)
    ids = sorted(set(ids))
    if not ids:
        raise InstallError("no parts named")
    if bad := [part_id for part_id in ids if not bake.valid_id(part_id)]:
        raise InstallError(f"not part ids: {', '.join(bad)}")
    if unknown := [part_id for part_id in ids if part_id not in expected]:
        raise InstallError(f"no expected hashes of {', '.join(unknown)} (`kit_install.py hashes`, taken when the candidate was made); nothing written")
    if not (root / "masters").is_dir() or not (root / "baked").is_dir():
        raise InstallError(f"{root} is no kit (no masters/ or baked/)")
    files = _candidate_files(source, ids)
    _check_candidates(files, ids, kit)
    with kit_lock(root, timeout):
        now = part_hashes(root, ids)
        if moved := [part_id for part_id in ids if now[part_id] != expected[part_id]]:
            raise InstallError(f"changed in the kit since the expected hashes were taken, nothing written: {', '.join(moved)}")
        dropped = [name for part_id in ids for name in now[part_id] if name not in files]
        if dropped and not drop_step_pictures:
            raise InstallError(f"the kit holds step pictures of the old master and {source} has no new ones, nothing written: {', '.join(dropped)} "
                               "(make them, or --drop-step-pictures bakes the steps from the new master)")
        if dry_run:
            return [f"would write {name}" for name in files] + [f"would remove {name}" for name in dropped] + [f"KIT parts PASS: {len(ids)} parts can be installed (dry run)"]
        before, rows = tree(root), _manifest_rows(root)
        manifests = [f"baked/{step}/manifest.json" for step in bake.STEPS]
        own = sorted({*files, *dropped, *(f"baked/{step}/{part_id}.png" for step in bake.STEPS for part_id in ids)})
        full = kit_copies.daily_full_copy(root, before)
        backup = kit_copies.partial_copy(root, task, before, own + manifests)
        try:
            for name, data in files.items():
                bake._write_atomic(root / name, data)
            for name in dropped:
                (root / name).unlink()
            report = bake.bake(root / "masters", root / "baked", list(bake.STEPS), set(ids), kit=kit)
            if report.errors:
                raise InstallError("the bake failed: " + "; ".join(report.errors))
        except BaseException as error:
            failed = _restore(root, backup, before, own, ids, rows)
            if failed:
                raise InstallError(f"{error}; THE KIT IS HALF INSTALLED, not put back: {'; '.join(failed)}. The old files are in {backup}") from error
            if isinstance(error, (InstallError, OSError)):
                raise InstallError(f"{error}; the task's files are back as they were (backup {backup.name})") from error
            raise
        after, new_rows = tree(root), _manifest_rows(root)
        changed = sorted(name for name in before.keys() | after.keys() if before.get(name) != after.get(name))
        kit_copies.write_hashes(backup / kit_copies.AFTER_HASHES, after)
        foreign = [name for name in changed if name not in own and name not in manifests]
        foreign += [f"baked/{step}/manifest.json: the row of {part_id}" for step, part_id in sorted(rows.keys() | new_rows.keys())
                    if part_id not in ids and rows.get((step, part_id)) != new_rows.get((step, part_id))]
        wrong = [name for name, data in files.items() if after.get(name) != bake.sha256(data)]
        missing, _ = compare(ids, bake.find_masters(root / "masters", set(ids)), root / "baked", root / "masters")
        lines = [f"changed {name}" for name in changed] + [f"WARN {line}" for line in report.warnings] + [f"backup {backup}"]
        lines += [f"full copy of the day {root / full}"] if full else []
        lines += [f"ERROR changed and not on the list: {name}" for name in foreign] + [f"ERROR not the candidate: {name}" for name in wrong]
        lines += [f"ERROR not baked: {part_id}" for part_id in missing]
        if foreign or wrong or missing:
            raise InstallError("\n".join(lines + [f"KIT parts FAIL: {len(foreign)} files of others changed, {len(wrong)} files and {len(missing)} parts of the list are not in place; the backup is kept"]))
        return lines + [f"KIT parts PASS: {len(ids)} parts installed, {len(changed)} files changed, all of the list"]


def _copied_state(folder: Path, now: dict[str, str]) -> tuple[dict[str, str], dict[str, str] | None, list[str]]:
    """(the hashes the kit had before, the hashes after that run or None, the files that run touched) of a copy; InstallError when it cannot tell."""
    full = kit_copies.read_hashes(folder / kit_copies.FULL_HASHES)
    if full is not None:
        return full, None, sorted(name for name in full.keys() | now.keys() if full.get(name) != now.get(name))
    before, after = (kit_copies.read_hashes(folder / name) for name in (kit_copies.BEFORE_HASHES, kit_copies.AFTER_HASHES))
    if before is None:
        raise InstallError(f"{folder.name} has no {kit_copies.BEFORE_HASHES}: nobody recorded what the kit was; nothing written")
    if after is not None:  # also what a copy from before ARC-DEV-6405 holds
        return before, after, sorted(name for name in before.keys() | after.keys() if before.get(name) != after.get(name))
    touched = sorted(set(_meant(folder)))
    if not touched:
        raise InstallError(f"{folder.name} says neither what its run changed ({kit_copies.AFTER_HASHES}) nor what it meant to ({kit_copies.RECORD}); nothing written")
    if strangers := sorted(name for name in before.keys() | now.keys() if name not in touched and before.get(name) != now.get(name)):
        raise InstallError(f"the run of {folder.name} was killed and others wrote since, nothing written: {', '.join(strangers[:5])}")
    return before, None, touched


def _meant(folder: Path) -> list[str]:
    """What the run of a copy meant to write (its `copy.json`): a part baked again to the same picture has a new row and no changed file."""
    try:
        record = json.loads((folder / kit_copies.RECORD).read_text(encoding="utf-8"))
        return [*record["replaced"], *record["added"]]
    except (OSError, ValueError, KeyError, TypeError):
        return []


def _part_ids(names: list[str]) -> list[str]:
    """The parts whose master, step picture or baked picture is among the kit paths `names`."""
    found = set()
    for path in (Path(name) for name in names if name.endswith(".png")):
        skip = 1 if path.parts[0] == "masters" and path.parts[1] != "steps" else 3 if path.parts[0] == "masters" else 2 if path.parts[0] == "baked" else 0
        if skip:
            found.add(Path(*path.parts[skip:]).with_suffix("").as_posix())
    return sorted(found)


def restore_copy(root: Path, name: str, *, timeout: float = LOCK_WAIT_S, dry_run: bool = False) -> list[str]:
    """ARC-DEV-6405: put the kit back as it was before the run that made the copy `name`; the output lines, or InstallError. A file that is
    neither as that run left it nor as it was before stops it: a later run changed it. The kit as it is now is copied first, like before any write."""
    folder = root / name
    if Path(name).name != name or not name.startswith("backup-") or not folder.is_dir() or folder.is_symlink():
        raise InstallError(f"{name}: no copy of the kit in {root}")
    manifests = [f"baked/{step}/manifest.json" for step in bake.STEPS]
    with kit_lock(root, timeout):
        now = tree(root)
        before, after, touched = _copied_state(folder, now)
        names = [path for path in touched if now.get(path) != before.get(path)]
        # a manifest nobody wrote since goes back whole; one that also holds rows of parts installed since gets only this run's rows back
        mixed = [path for path in names if path in manifests and path in before and after is not None and now.get(path) != after.get(path)]
        own = [path for path in names if path not in mixed]
        if after is not None and (moved := [path for path in own if now.get(path) != after.get(path)]):
            raise InstallError(f"changed in the kit since the run of {name}, nothing written: {', '.join(moved)}")
        if lost := [path for path in own if path in before and file_hash(folder / path) != before[path]]:
            raise InstallError(f"{name} does not hold the old file, nothing written: {', '.join(lost)}")
        if not names:
            return [f"KIT restore PASS: the kit is as it was before {name}, nothing to do"]
        plan = [f"{'put back' if path in before else 'remove'} {path}" for path in names]
        if dry_run:
            return [f"would {line}" for line in plan] + [f"KIT restore PASS: {len(names)} files (dry run)"]
        ids, old_rows, rows = _part_ids([*touched, *_meant(folder)]), _manifest_rows(folder), _manifest_rows(root)
        if after is not None:  # a part a later run changed keeps that run's row: this run only baked it again to the same picture, or the check above had stopped
            ids = sorted(set(ids) - set(_part_ids([path for path in now.keys() | after.keys() if now.get(path) != after.get(path)])))
        full = kit_copies.daily_full_copy(root, now)
        own_copy = kit_copies.partial_copy(root, f"restore-{name.removeprefix('backup-').removeprefix('pre-')}", now, sorted({*own, *manifests}))
        failed = _restore(root, folder, before, own, ids, old_rows)
        done, done_rows = tree(root), _manifest_rows(root)
        failed += [path for path in own if done.get(path) != before.get(path)] if not failed else []
        failed += [f"{path}: the row of {part_id}" for path in mixed for step in [Path(path).parts[1]] for part_id in ids if done_rows.get((step, part_id)) != old_rows.get((step, part_id))]
        if failed:
            back = _restore(root, own_copy, now, own, ids, rows)
            raise InstallError(f"not put back: {'; '.join(failed)}; " + (f"THE KIT IS HALF RESTORED: {'; '.join(back)}. " if back else "the kit is as it was. ") + f"Its files are in {own_copy}")
        kit_copies.write_hashes(own_copy / kit_copies.AFTER_HASHES, done)
    lines = plan + [f"backup {own_copy}"] + ([f"full copy of the day {root / full}"] if full else [])
    return lines + [f"KIT restore PASS: {len(names)} files as they were before {name}"]


def full_copy(root: Path, *, timeout: float = LOCK_WAIT_S) -> list[str]:
    """The full copy of the day without an install, under the lock; today's, when it is there, is read again and compared with its `kit.sha`."""
    if not (root / "masters").is_dir() or not (root / "baked").is_dir():
        raise InstallError(f"{root} is no kit (no masters/ or baked/)")
    with kit_lock(root, timeout):
        now = tree(root)
        if made := kit_copies.daily_full_copy(root, now):
            return [f"KIT full-copy PASS: {root / made} made, {len(now)} files equal to the kit by their hashes"]
        folder = root / f"backup-full-{time.strftime('%Y-%m-%d')}"
        if tree(folder) != kit_copies.read_hashes(folder / kit_copies.FULL_HASHES):
            raise InstallError(f"{folder} is there and differs from its own {kit_copies.FULL_HASHES}: look at it")
        return [f"KIT full-copy PASS: {folder} is there already and is whole"]


def install_shared(root: Path, masters_dir: Path, kit: Path = bake.KIT) -> tuple[bool, list[str]]:
    """The plain run on the shared kit at `root`: `install`, with the copies of what it will bake made first; nothing is copied when nothing is baked."""
    with kit_lock(root):
        touched: list[str] = []
        known = {part["id"] for part in json.loads(kit.read_text(encoding="utf-8"))["parts"]}
        masters = set(bake.find_masters(masters_dir)) & known
        if masters:
            plan = bake.bake(masters_dir, root / "baked", list(bake.STEPS), masters, dry_run=True, kit=kit)
            touched = [f"baked/{step}/{part_id}.png" for step, part_id in (line.split(":")[0].split(" ", 1) for line in plan.lines if not line.endswith(": unchanged"))]
            touched += [f"baked/{step}/manifest.json" for step, part_id in _manifest_rows(root) if not (root / f"baked/{step}/{part_id}.png").is_file()]
        if not touched:
            return install(masters_dir, root / "baked", kit)
        before = tree(root)
        full = kit_copies.daily_full_copy(root, before)
        copy = kit_copies.partial_copy(root, f"bake-{time.strftime('%Y-%m-%d')}", before, sorted({*touched, *(f"baked/{step}/manifest.json" for step in bake.STEPS)}))
        try:
            passed, lines = install(masters_dir, root / "baked", kit)
        finally:
            kit_copies.write_hashes(copy / kit_copies.AFTER_HASHES, tree(root))
        return passed, [f"backup {copy}"] + ([f"full copy of the day {root / full}"] if full else []) + lines


def accepted_parts(parts: list[dict], masters: dict[str, Path]) -> list[str]:
    """The ids every baked set must hold (see the module doc)."""
    return sorted(part["id"] for part in parts
                  if part["id"] in masters or part.get("status") in INSTALLED and not str(part.get("provenance")).startswith(HD_PACK_ART))


def compare(ids: list[str], masters: dict[str, Path], out: Path, masters_dir: Path | None = None) -> tuple[dict[str, dict[str, list[str]]], list[str]]:
    """(missing: part id -> reason -> steps, ids whose master file is gone though every set holds them)."""
    missing: dict[str, dict[str, list[str]]] = {}
    hashes = {part_id: bake.sha256(masters[part_id].read_bytes()) for part_id in ids if part_id in masters}
    for step in bake.STEPS:
        directory = bake.set_dir(out, step)
        manifest = bake.read_manifest(directory)
        held = {part["id"]: part for part in manifest["parts"]} if manifest else {}
        for part_id in ids:
            part = held.get(part_id)
            if part is None:
                reason = "not baked" if part_id in masters else "no master file and not baked"
            else:
                try:
                    intact = bake.sha256((directory / f"{part_id}.png").read_bytes()) == part["sha256"]
                except OSError:
                    intact = False
                if not intact:
                    reason = "the baked file is missing or changed"
                elif part_id in masters and (part["master"]["sha256"] != hashes[part_id] or part.get("bake_version") != bake.BAKE_VERSION
                                             or masters_dir and part.get("step_picture_sha256") != bake.step_picture_hash(masters_dir, step, part_id)):
                    reason = "baked from an older master or bake"
                else:
                    continue
            missing.setdefault(part_id, {}).setdefault(reason, []).append(step)
    gone = [part_id for part_id in ids if part_id not in masters and part_id not in missing]
    return missing, gone


def socket_warnings(masters_dir: Path, ids: set[str]) -> tuple[str, list[str]]:
    """ARC-DEV-4214: (what the verdict line adds, warning lines) of the accepted masters' centres and edges (`socket_check.py`). A finding never fails the install: the game would lose the other parts' new masters over it; `kit_check.py` is the gate."""
    if not ids:
        return "", []
    try:
        report = socket_check.check_folder(masters_dir, ids)
    except Exception as error:  # noqa: BLE001  (a check that cannot run is said, and the install goes on)
        return "; centring and edges not checked (warned above)", [f"WARN centring and edges not checked: {error}"]
    flawed = len({f.part for f in report.findings})
    note = f"; {flawed} socketed part(s) fail the centring or edge check (warned above)" if flawed else ""
    return note, [f"WARN {finding.line()}" for finding in report.findings]


def install(masters_dir: Path, out: Path, kit: Path = bake.KIT, dry_run: bool = False) -> tuple[bool, list[str]]:
    """(passed, output lines); the last line is the verdict, and a failing one lists every missing part."""
    if not masters_dir.is_dir() and not out.is_dir():
        return True, [f"KIT install SKIP: no kit on this machine (neither {masters_dir} nor {out}); the game draws the HD pack's frames"]
    parts = json.loads(kit.read_text(encoding="utf-8"))["parts"]
    known = {part["id"] for part in parts}
    masters = bake.find_masters(masters_dir)
    lines = [f"WARN {masters[part_id]}: not a part of kit.json, not baked" for part_id in sorted(masters.keys() - known)]
    masters = {part_id: path for part_id, path in masters.items() if part_id in known}
    ids = accepted_parts(parts, masters)
    errors: list[str] = []
    baked = 0
    if masters and not dry_run:
        report = bake.bake(masters_dir, out, list(bake.STEPS), set(masters), kit=kit)
        baked = sum(1 for line in report.lines if not line.endswith(": unchanged"))
        lines += [line for line in report.lines if not line.endswith(": unchanged")]
        lines += [f"WARN {line}" for line in report.warnings]
        errors = report.errors
    missing, gone = compare(ids, masters, out, masters_dir)
    sockets_note, warnings = socket_warnings(masters_dir, set(masters))
    lines += warnings
    lines += [f"WARN {part_id}: its master file is gone, the baked copy stays" for part_id in gone]
    lines += [f"ERROR {line}" for line in errors]
    lines += [f"ERROR {part_id}: " + "; ".join(f"{reason} ({', '.join(steps)})" for reason, steps in reasons.items())
              for part_id, reasons in missing.items()]
    if missing:
        lines.append(f"KIT install FAIL: {len(missing)} of {len(ids)} accepted parts are missing from the baked sets: {', '.join(missing)}")
    elif errors:
        lines.append(f"KIT install FAIL: the bake reported {len(errors)} error(s), the first: {errors[0]}")
    else:
        lines.append(f"KIT install PASS: {len(ids)} accepted parts in each of {', '.join(bake.STEPS)} under {out}"
                     + (" (dry run)" if dry_run else f", {baked} step files baked now")
                     + sockets_note)
    return not (missing or errors), lines


def _parts_main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(prog="kit_install.py", description="ARC-UI-6065: install named parts of a task into the shared kit.")
    commands = parser.add_subparsers(dest="command", required=True)
    hashes = commands.add_parser("hashes", help="print the content hashes of the parts in the kit (JSON for --expect)")
    parts = commands.add_parser("parts", help="install the parts under the kit's lock, with a backup and a comparison of the whole kit")
    parts.add_argument("task")
    parts.add_argument("--from", dest="source", type=Path, required=True, metavar="DIR", help="the accepted masters, laid out like the kit's masters/")
    parts.add_argument("--expect", type=Path, required=True, metavar="FILE", help="what `hashes` printed when the candidates were made")
    parts.add_argument("--drop-step-pictures", action="store_true", help="remove the old master's step pictures that have no new ones")
    parts.add_argument("--dry-run", action="store_true", help="check everything, write nothing")
    restore = commands.add_parser("restore", help="put the kit back as it was before the run that made a copy")
    restore.add_argument("copy", metavar="backup-pre-NAME")
    restore.add_argument("--dry-run", action="store_true", help="check everything and list the files, write nothing")
    full = commands.add_parser("full-copy", help="make the full copy of the day now, with no install")
    for command in (hashes, parts):
        command.add_argument("--parts", required=True, metavar="ID,ID")
        command.add_argument("--kit", type=Path, default=bake.KIT)
    for command in (hashes, parts, restore, full):
        command.add_argument("--root", type=Path, help="another kit folder, e.g. a copy (default: the main checkout's local/steamwoven-ui)")
        command.add_argument("--timeout", type=float, default=LOCK_WAIT_S, help="seconds to wait for the lock (default 900)")
    args = parser.parse_args(argv)
    root = args.root or prompt_library.default_local_root()
    try:
        if args.command == "restore":
            print("\n".join(restore_copy(root, args.copy, timeout=args.timeout, dry_run=args.dry_run)))
            return 0
        if args.command == "full-copy":
            print("\n".join(full_copy(root, timeout=args.timeout)))
            return 0
        ids = [part_id.strip() for part_id in args.parts.split(",") if part_id.strip()]
        if args.command == "hashes":
            with kit_lock(root, args.timeout):
                print(json.dumps(part_hashes(root, ids), indent=1, sort_keys=True))
            return 0
        lines = install_parts(root, args.task, args.source, ids, json.loads(args.expect.read_text(encoding="utf-8")), kit=args.kit,
                              timeout=args.timeout, drop_step_pictures=args.drop_step_pictures, dry_run=args.dry_run)
    except (InstallError, OSError, ValueError) as error:
        text = str(error)
        verdict = f"KIT {'parts' if args.command == 'hashes' else args.command} FAIL"
        print(text if verdict in text else f"{verdict}: {text}", file=sys.stderr if args.command == "hashes" else sys.stdout)
        return 1
    print("\n".join(lines))
    return 0


def main(argv: list[str] | None = None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    if argv and argv[0] in ("hashes", "parts", "restore", "full-copy"):
        return _parts_main(argv)
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--masters", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--kit", type=Path, default=bake.KIT)
    parser.add_argument("--dry-run", action="store_true", help="bake nothing, only compare")
    args = parser.parse_args(argv)
    local = prompt_library.default_local_root()
    masters, out = args.masters or local / "masters", args.out or local / "baked"
    shared = not args.dry_run and (out.is_dir() or masters.is_dir()) and out.resolve() == (local / "baked").resolve()
    try:
        passed, lines = install_shared(local, masters, args.kit) if shared else install(masters, out, args.kit, args.dry_run)
    except InstallError as error:
        passed, lines = False, [f"KIT install FAIL: {error}"]
    for line in lines:
        print(line)
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
