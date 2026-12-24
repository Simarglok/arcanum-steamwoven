"""ARC-DEV-2997: the macOS crash report of a Godot run that a signal ended, kept beside the run's log.

macOS writes `~/Library/Logs/DiagnosticReports/NAME-DATE.ips` some seconds after the process is gone, and nothing in the
run's own output says which report is whose. The wrapper finds it by the process the run started and copies it to
`run-SEQ-KIND.ips` in the run-logs folder; run_log.open_log removes it together with the log. A report holds machine
details (user id, paths, device model): it stays local, never in git, an issue or a PR.
"""
from __future__ import annotations

from datetime import datetime
import json
import os
from pathlib import Path
import time
from typing import Any, Callable

from . import run_log

WAIT_SECONDS = 15.0  # the report of 2026-12-24 came 5 s after the end
POLL_SECONDS = 0.5
MAX_BYTES = 16 * 1024 * 1024  # a report is about 70 KB to 1 MB
CLOCK_SLACK = 2.0


def folder() -> Path:
    return Path.home() / "Library" / "Logs" / "DiagnosticReports"


def _time(value: Any) -> float | None:
    """`2026-12-24 08:04:30.5221 +0400` as seconds since the epoch."""
    try:
        moment, zone = str(value).rsplit(" ", 1)
        whole, _, fraction = moment.partition(".")
        seconds = datetime.strptime(f"{whole} {zone}", "%Y-%m-%d %H:%M:%S %z").timestamp()
        return seconds + (float(f"0.{fraction}") if fraction else 0.0)
    except ValueError:
        return None


def _is_of(report: bytes, child: int, started: float, ended: float) -> bool:
    """True when the report is of the process the run started (the command itself, or its child when that is a shell),
    captured while the run lived: a pid alone can be used again."""
    try:
        _, _, body = report.decode("utf-8", errors="replace").partition("\n")
        data = json.loads(body)
    except ValueError:  # not whole yet, or another format
        return False
    if not isinstance(data, dict) or child not in (data.get("pid"), data.get("parentPid")):
        return False
    captured = _time(data.get("captureTime"))
    return captured is not None and started - CLOCK_SLACK <= captured <= ended + CLOCK_SLACK


def _find(source: Path, child: int, started: float, ended: float, seen: set[tuple[str, int, int]]) -> bytes | None:
    for path in sorted(source.glob("*.ips")):
        try:
            if path.is_symlink() or not path.is_file():
                continue
            info = path.stat()
            key = (path.name, info.st_mtime_ns, info.st_size)
            if key in seen or info.st_mtime < started - CLOCK_SLACK or info.st_size > MAX_BYTES:
                continue
            seen.add(key)  # read once per state: a report still being written has another time or size on the next look
            report = path.read_bytes()
        except OSError:
            continue
        if _is_of(report, child, started, ended):
            return report
    return None


def keep(log: Path, child: int, exit_code: int, started: float, ended: float, *, source: Path | None = None,
         wait: float = WAIT_SECONDS, sleep: Callable[[float], None] = time.sleep,
         clock: Callable[[], float] = time.monotonic) -> str | None:
    """Copies the run's report beside its log and returns the summary's line on it; None when no crash signal ended the
    run or this machine keeps no reports. Called after the run gave its queue place up: it may wait `wait` seconds."""
    source = folder() if source is None else source
    if not run_log.is_crash_exit(exit_code) or not source.is_dir():
        return None
    seen: set[tuple[str, int, int]] = set()
    limit = clock() + wait
    while (report := _find(source, child, started, ended, seen)) is None:
        if clock() >= limit:
            return f"note: no macOS crash report of this run in {source} after {wait:g} s"
        sleep(POLL_SECONDS)
    target = log.with_suffix(".ips")
    descriptor = os.open(target, os.O_WRONLY | os.O_CREAT | os.O_TRUNC | os.O_NOFOLLOW, 0o600)
    with os.fdopen(descriptor, "wb") as file:
        file.write(report)
    return f"crash report: {target} (local only: it holds machine details)"
