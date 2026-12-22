"""ARC-DEV-3495: copy the evidence of a macOS hang into a new dated folder on the Desktop.

Copies the `.WindowServer-*.ips`, `panic-full-*.panic` and `ResetCounter-*` reports of `/Library/Logs/DiagnosticReports`, the
game logs and a unified log slice (the last hours, by default 3). It only reads the sources and writes into a NEW folder
`~/Desktop/hang-reports-YYYY-MM-DD-HHMMSS`; it never overwrites, moves or deletes anything. A source that is missing or
unreadable is named in `COPY-REPORT.txt` and does not stop the rest.

Double-click `tools/local_dev/Copy hang reports.command` or run `python3 -B tools/local_dev/copy_hang_reports.py [--hours N]`.
How to read the copies: docs/workflow/mac-crash-forensics.md (`python3 -B tools/local_dev/windowserver_report.py FILE`).
"""
from __future__ import annotations

import argparse
from datetime import datetime
from pathlib import Path
import shutil
import subprocess
import sys

SYSTEM_REPORTS = Path("/Library/Logs/DiagnosticReports")
REPORT_PATTERNS = (".WindowServer-*.ips", "panic-full-*.panic", "ResetCounter-*")
# The packaged game's user folder and the viewer's own (Godot's default) user folder, relative to the home folder.
GAME_LOG_DIRS = (
    ("game", "Library/Application Support/Arcanum Steamwoven Game/logs"),
    ("viewer", "Library/Application Support/Godot/app_userdata/Arcanum Terrain Viewer/logs"),
)
LOG_PREDICATE = 'process == "WindowServer" OR process == "runningboardd" OR process == "launchservicesd" OR process == "launchd" OR process CONTAINS "Arcanum"'


def unique_folder(desktop: Path, now: datetime) -> Path:
    """A new folder that does not exist yet: the dated name, with -2, -3 ... when the second is taken."""
    base = desktop / f"hang-reports-{now:%Y-%m-%d-%H%M%S}"
    candidate, n = base, 1
    while candidate.exists():
        n += 1
        candidate = Path(f"{base}-{n}")
    candidate.mkdir(parents=True)
    return candidate


def create_new(target: Path, name: str):
    """Open `target/name` for writing with exclusive creation (a taken name gets .2, .3 ...); never truncates a file."""
    n = 1
    while True:
        dest = target / (name if n == 1 else f"{name}.{n}")
        try:
            return dest, open(dest, "xb")
        except FileExistsError:
            n += 1


def copy_files(sources: list[Path], target: Path, notes: list[str]) -> int:
    """Copy each file to a newly created name in target; an existing name is never replaced."""
    target.mkdir(parents=True, exist_ok=True)
    copied = 0
    for source in sources:
        try:
            with open(source, "rb") as reader:
                dest, writer = create_new(target, source.name)
                with writer:
                    shutil.copyfileobj(reader, writer)
            shutil.copystat(source, dest)
            copied += 1
        except OSError as error:
            notes.append(f"NOT COPIED {source}: {error.strerror or error}")
    return copied


def find_reports(system_dir: Path) -> list[Path]:
    found: list[Path] = []
    for pattern in REPORT_PATTERNS:
        found.extend(sorted(p for p in system_dir.glob(pattern) if p.is_file()))
    return found


def log_slice(hours: int, target: Path, notes: list[str], runner=subprocess.run) -> bool:
    """Write `log show --last Nh` of the system processes to unified-log-slice.txt; True when it was written."""
    try:
        result = runner(["/usr/bin/log", "show", "--last", f"{hours}h", "--style", "compact", "--info", "--predicate", LOG_PREDICATE],
                        capture_output=True, text=True, timeout=600)
        if result.returncode != 0 and not result.stdout:
            notes.append(f"NO LOG SLICE: log show exited {result.returncode}: {result.stderr.strip()[:200]}")
            return False
        dest, writer = create_new(target, "unified-log-slice.txt")
        with writer:
            writer.write(result.stdout.encode("utf-8", "replace"))
    except (OSError, subprocess.SubprocessError) as error:
        notes.append(f"NO LOG SLICE: {error}")
        return False
    if result.returncode != 0:
        notes.append(f"log show exited {result.returncode} (partial slice): {result.stderr.strip()[:200]}")
    return True


def run_with_report(home: Path, desktop: Path, hours: int, system_dir: Path = SYSTEM_REPORTS, now: datetime | None = None, runner=subprocess.run) -> tuple[Path, str]:
    target = unique_folder(desktop, now or datetime.now())
    notes: list[str] = []
    reports = find_reports(system_dir) if system_dir.is_dir() else []
    if not reports:
        notes.append(f"no WindowServer, panic or ResetCounter report in {system_dir}")
    counts = {"system reports": copy_files(reports, target / "reports", notes)}
    for label, relative in GAME_LOG_DIRS:
        folder = home / relative
        logs = sorted(p for p in folder.glob("*") if p.is_file()) if folder.is_dir() else []
        if not logs:
            notes.append(f"no {label} logs in {folder}")
        counts[f"{label} logs"] = copy_files(logs, target / f"{label}-logs", notes)
    counts["log slice"] = int(log_slice(hours, target, notes, runner))
    lines = [f"Hang evidence copied {now or datetime.now():%Y-%m-%d %H:%M:%S}; nothing was changed or deleted at the sources."]
    lines += [f"{name}: {count}" for name, count in counts.items()] + notes
    text = "\n".join(lines) + "\n"
    dest, writer = create_new(target, "COPY-REPORT.txt")
    with writer:
        writer.write(text.encode("utf-8"))
    return target, text


def run(*args, **kwargs) -> Path:
    return run_with_report(*args, **kwargs)[0]


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--hours", type=int, default=3, help="unified log slice length in hours (default 3)")
    args = parser.parse_args(argv)
    target, text = run_with_report(Path.home(), Path.home() / "Desktop", args.hours)
    print(f"Copied to {target}")
    print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
