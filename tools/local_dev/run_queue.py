"""ARC-DEV-033: one FIFO launch queue for the Godot runs, exports and dotnet runs of every worktree on this Mac.

The rule is docs/workflow/toolchain.md#launch-queue-arc-dev-033. Every Godot run (window, headless, export) takes the
single Godot slot in arrival order; an export also runs quiet: once it is next for the slot, new dotnet runs wait and
running ones finish first. dotnet runs share DOTNET_SLOTS places (ARC-DEV-300): they run side by side with Godot
runs, wait only for an export and for a free dotnet place, and leave no build servers behind (BUILD_ENVIRONMENT,
shutdown_build_servers). ARC-DEV-390: the Godot slot is no longer strictly first come first served: every run declares
how long it expects to take, and a run counts as having arrived ORDER_WEIGHT of its estimates later than it did, so a
12 s run is not queued behind a 10 minute run that arrived a minute before it, while no run is passed by runs that arrive
after that delay; ARC-DEV-400: the Godot slot is three lanes (one heavy lane for a run declared longer than HEAVY_SECONDS,
SHORT_LANES short lanes; an export runs alone, and ARCANUM_QUEUE_LANES=0 returns to one slot); and a `quick` run (a project import, a headless self-test: short Godot runs with no window) takes a
place of its own beside the Godot slot, as a dotnet run does. ARC-DEV-3443: a `solo` run (a frame-time measurement)
runs alone, with no Godot and no dotnet run beside it. ARC-DEV-6113: the waiting runs of the checkout that holds the merge
turn go before those of the others (turn_priority). There is no daemon. Each ticket is a file in the queue folder
whose flock its wrapper (and, for Godot kinds, the command it started) holds for its whole life, so the kernel frees the place of a run that crashed
or was killed; a waiter checks the queue every POLL_SECONDS, so the next run starts within that of the last one ending.
"""
from __future__ import annotations

import ctypes
from datetime import datetime
import errno
import fcntl
import hashlib
import json
import math
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
import threading
import time
from typing import Any, Callable, Sequence

from . import config, crash_report, focus_guard, memory_state, menubar, run_log, sdk as sdk_folder, sleep_state, start_check, temp_folders

SCHEMA = "arcanum-run-queue-v1"
KINDS = ("window", "headless", "export", "dotnet", "quick", "solo")
GODOT_KINDS = frozenset({"window", "headless", "export", "solo"})
HOLD_KINDS = GODOT_KINDS | {"quick"}  # the kinds whose command is Godot and holds the ticket lock
SIDE_KINDS = frozenset({"dotnet", "quick"})  # the runs beside the Godot slot: they wait only for an export and a place of their kind
# Minutes a run may hold its place; --timeout replaces it, 0 means no limit (the owner's own viewer launches).
DEFAULT_TIMEOUT_MINUTES = {"window": 30.0, "headless": 30.0, "export": 180.0, "dotnet": 45.0, "quick": 30.0, "solo": 60.0}
# ARC-DEV-390: `quick` runs (Godot without a window that ends by itself in seconds: the project import, the headless self-test)
# that may run at once; they wait only for an export, never for the Godot slot. The pinned Godot of each checkout is its
# own project folder, so two of them never write the same `.godot` folder.
QUICK_SLOTS = 2
# ARC-DEV-300: dotnet runs that may run at once. Every dotnet process of a run costs 50-950 MB; on 2026-11-08 about
# 150 orphaned MSBuild nodes and compiler servers of many lanes exhausted the Mac's memory and froze it.
DOTNET_SLOTS = 2
# ARC-DEV-390: the seconds a run is expected to take when its caller declares none (a smoke declares its own, see
# smoke.estimate), and how many estimates later than its arrival a run counts in the queue order.
DEFAULT_ESTIMATE_SECONDS = {"window": 60.0, "headless": 60.0, "export": 300.0, "dotnet": 60.0, "quick": 15.0, "solo": 180.0}
ORDER_WEIGHT = 3.0
MAX_ESTIMATE_SECONDS = 86400.0  # a day: a longer declaration is capped, so no run puts itself last for ever
# ARC-DEV-300: no build server may outlive its run: no reused MSBuild worker nodes, no MSBuild server, no shared
# Roslyn compiler (VBCSCompiler, about 1 GB and shared by every worktree).
BUILD_ENVIRONMENT = {"MSBUILDDISABLENODEREUSE": "1", "DOTNET_CLI_USE_MSBUILD_SERVER": "0", "UseSharedCompilation": "false"}
SHUTDOWN_SECONDS = 60.0
SHUTDOWN_ENV = "ARCANUM_QUEUE_BUILD_SERVER_SHUTDOWN"  # "0" turns the shutdown off: tests only, never touch real build servers
# ARC-DEV-3945: "0" starts no sleep watch of its own, so a test's runs do not read the machine's power state: tests only.
SLEEP_WATCH_ENV = "ARCANUM_QUEUE_SLEEP_WATCH"
POLL_SECONDS = 0.25
# ARC-DEV-400: the Godot slot as lanes. A window or headless run declared longer than HEAVY_SECONDS takes the one heavy
# lane, a shorter one a short lane (DEFAULT_SHORT_LANES of them); an export runs alone, and a run of the rollback
# (ARCANUM_QUEUE_LANES=0) or of a wrapper from before the lanes does too. Lanes never share a checkout's project folder.
LANES_ENV = "ARCANUM_QUEUE_LANES"  # the number of short lanes; 0 (or off, or anything unreadable) is the old single slot
DEFAULT_SHORT_LANES = 2
MAX_SHORT_LANES = 8
HEAVY_SECONDS = 90.0
HEAVY, SHORT, EXPORT, SINGLE, SOLO = "heavy", "short", "export", "single", "solo"
EXCLUSIVE_LANES = frozenset({EXPORT, SINGLE, SOLO})
# ARC-DEV-400: a run that ended with one of these was stopped on purpose (SIGHUP, SIGINT, SIGTERM of its wrapper): not red.
STOP_SIGNALS = (signal.SIGHUP, signal.SIGINT, signal.SIGTERM)
STOPPED_EXITS = frozenset({128 + signal.SIGHUP, 128 + signal.SIGINT, 128 + signal.SIGTERM})
KILL_GRACE_SECONDS = 10.0
# ARC-DEV-3767: SIGKILL ends a process at once; this only bounds the wait for one the system cannot end (an
# uninterruptible one, or one nobody reaps), so a stop never holds the queue for ever.
KILLED_WAIT_SECONDS = 30.0
# A stopping run whose command ended this long past its limit is dropped without a signal: after hours or a reboot its
# group's number may be someone else's.
STALE_STOP_SECONDS = 3600.0
GROUP_POLL_SECONDS = 0.05
# ARC-DEV-3774: what a command that ended by itself left in its group gets this long to end on its own before it is stopped.
LINGER_SECONDS = 2.0
TIMEOUT_EXIT = 124
UNGUARDED_EXIT = 118  # ARC-DEV-7082: a window run whose command drops the focus guard; the command did not start
MISSING_SDK_EXIT = 120  # ARC-DEV-3775: the pinned .NET SDK is not installed; the command did not start
LOW_MEMORY_EXIT = 121  # ARC-DEV-3681: --strict-memory refused a solo run on low memory; its command did not start
FRONT, NORMAL, LOW = 0, 1, 2  # ticket priority: FRONT for the owner's ./arcanum area|world|map launches and ./arcanum package (ARC-DEV-400); LOW for ./arcanum main-smoke (ARC-DEV-2226): every ordinary run goes first
TURN_STEP = 0.5  # ARC-DEV-6113: a waiting run of the merge turn's holder goes this much before its own priority: after the owner's (FRONT), before every ordinary run
LAST = 3  # ARC-DEV-5512: a waiting second step of a smoke run, behind every other run, so none (of an older wrapper either) ever waits for it
MERGE_TURN_FILE, MERGE_TURN_SCHEMA = "merge-turn.json", "arcanum-merge-turn-v1"  # written by merge_turn.py, read here for the order
TICKET_ENV, KIND_ENV = "ARCANUM_QUEUE_TICKET", "ARCANUM_QUEUE_KIND"
MAX_LABEL, MAX_COMMAND = 120, 400


def folder() -> Path:
    return config.home() / "run-queue"


def say(message: str) -> None:
    print(f"ARCANUM_QUEUE {message}", file=sys.stderr, flush=True)


# ARC-DEV-1344: the pause is a ticket nobody can read. A locked ticket file a wrapper cannot read (another version's format)
# counts as a running export, which blocks everything (tickets() below, and the same rule since ARC-DEV-033), so the pause
# is one such file held by a small `lockf` process: every wrapper of every checkout, old ones too, waits behind it, and the
# runs already running finish. Resume removes the file; the holder notices within a second and ends, and a crash of the
# holder (or a reboot) frees the lock, so a pause never outlives the machine's processes.
PAUSE_NAME = "t-pause.json"
PAUSE_SCHEMA = "arcanum-run-queue-pause-v1"  # not SCHEMA: that is what makes the ticket unreadable to the queue
LOCKF = "/usr/bin/lockf"
HOLDER_SCRIPT = 'while [ -e "$0" ] || [ -e "$1" ]; do sleep 1; done'  # $0 the file being made, $1 its final name (a rename keeps one)


def pause_file() -> Path:
    return folder() / PAUSE_NAME


def holder_command(hidden: Path, final: Path) -> list[str]:
    return [LOCKF, "-k", str(hidden), "/bin/sh", "-c", HOLDER_SCRIPT, str(hidden), str(final)]


def pause_state() -> dict[str, Any] | None:
    """The pause ticket's content ({"since": epoch seconds, "by": who}) while the queue is paused, else None. A pause
    file nobody holds is stale (the queue removes it like any dead ticket), so it does not pause."""
    path = pause_file()
    if not _locked(path):
        return None
    try:
        value = json.loads(path.read_text())
    except (OSError, ValueError):
        return {}
    return value if isinstance(value, dict) else {}


def set_paused(on: bool, by: str = "cli") -> bool:
    """Pause or resume; True when the state changed. While paused no waiting run starts (running runs finish, nested runs
    are not queued): a waiter checks the queue every POLL_SECONDS, so a resume starts the next run within that. Raises
    OSError when the holder cannot be started."""
    base = _open_folder()
    path = base / PAUSE_NAME
    if not on:
        was = pause_state() is not None
        path.unlink(missing_ok=True)  # also a stale file nobody holds
        return was
    if pause_state() is not None:
        return False
    hidden = base / f".pause-{os.getpid()}"  # visible to the queue only once it is locked, like any ticket
    hidden.write_text(json.dumps({"schema": PAUSE_SCHEMA, "since": time.time(), "by": by}))
    os.chmod(hidden, 0o600)
    holder = subprocess.Popen(holder_command(hidden, path), start_new_session=True, stdin=subprocess.DEVNULL,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, close_fds=True)
    try:
        deadline = time.monotonic() + 5.0
        while not _locked(hidden):
            if holder.poll() is not None or time.monotonic() > deadline:
                raise OSError("the pause could not be held (is /usr/bin/lockf there?)")
            time.sleep(0.02)
        os.replace(hidden, path)
    except BaseException:  # never leave a holder looping on a file nobody will name (it ends when the file is gone)
        hidden.unlink(missing_ok=True)
        if holder.poll() is None:
            holder.kill()
            holder.wait()
        raise
    holder.returncode = 0  # it outlives this process on purpose: no "still running" warning when the Popen object goes
    return True


# ARC-DEV-2272: the "owner is playing" mode. While it is on, no ordinary `window` run starts (smoke stages, lab runs, an ad-hoc
# `./arcanum run --kind window`: Godot needs the focus, and a smoke window takes it from the packaged game) and no solo run
# (ARC-DEV-3443) starts; headless, quick and dotnet runs go on. The owner's own launches (priority FRONT: area|world|map, package) are not held; runs already holding a
# window finish. It is one valid ticket (`t-playing.json`, seq 0, kind window, lane single, already started) held by the same kind
# of `lockf` process as the pause. A wrapper of this version holds back only the window and solo runs behind it (blocker()); a wrapper of
# before ARC-DEV-2272 reads it as a running exclusive Godot run, so it holds back every Godot run (window, headless, export) but not dotnet or quick
# runs, the same way, until that checkout merges main. The holder ends by itself at the deadline (an expiry nobody has to enforce),
# so a forgotten switch cannot hold the queue for ever; the lock goes with the holder, a crash or a reboot also ends the mode.
PLAYING_NAME = "t-playing.json"
DEFAULT_PLAYING_MINUTES = 240.0  # the manual mode ends by itself after this unless --for says otherwise (0: no limit)
NO_DEADLINE = 99999999999  # seconds since the epoch: the holder's "never" (year 5138)
PLAYING_HOLDER_SCRIPT = ('while { [ -e "$0" ] || [ -e "$1" ]; } && [ "$(date +%s)" -lt "$2" ]; do sleep 5; done')  # $2 the deadline


def playing_file() -> Path:
    return folder() / PLAYING_NAME


# ARC-DEV-2291: the automatic mode. While a process of the packaged game runs (its executable under a game root: by default
# `artifacts/packages/macos` and, ARC-DEV-3379, `artifacts/packages/macos-profiling` of the main checkout, the folders
# `./arcanum package mac [--profiling]` installs into), the queue treats the mode as
# on and releases it when the game quits. It is the same synthetic playing ticket as the manual one, made in memory by tickets()
# (no file, no holder process: the game's own process is the state), so every reader (the wait loop, the status, the smoke, `daily`,
# `main-smoke`) sees one rule. The check reads the process table through libproc (proc_listpids, proc_pidpath), spawns nothing, and
# is cached for GAME_CACHE_SECONDS per process. The manual switch and its limit stay for a game started from another path; a manual
# ticket beside a running game counts once. Off where libproc is missing, under ARCANUM_LOCAL_HOME (the tests' own queue folder:
# a game of the owner must not reach a test) unless GAME_ROOTS_ENV names the roots, and with AUTO_PLAYING_ENV=0 (this process only).
AUTO_PLAYING_ENV = "ARCANUM_QUEUE_AUTO_PLAYING"  # 0/off/no/false: this process does not read the game as the playing mode
GAME_ROOTS_ENV = "ARCANUM_QUEUE_GAME_ROOTS"  # folders (os.pathsep list) whose programs are the packaged game; tests, other installs
GAME_CACHE_SECONDS = 2.0
PROC_ALL_PIDS = 1
PROC_PIDPATHINFO_MAXSIZE = 4096
_GAME_CACHE: dict[str, Any] = {"at": None, "key": None, "since": None}
_OFF_VALUES = frozenset({"0", "off", "no", "false"})


def _main_checkout(root: Path) -> Path:
    """The main checkout of a checkout or worktree (`artifacts/` lives there), read from the `.git` file and its `commondir`; no
    process is run. A folder this cannot read counts as its own main checkout."""
    try:
        dot = root / ".git"
        if dot.is_dir():
            return root
        text = dot.read_text().strip()
        if text.startswith("gitdir:"):
            git_dir = root / text[len("gitdir:"):].strip()  # an absolute path replaces the checkout's
            common = (git_dir / (git_dir / "commondir").read_text().strip()).resolve()
            return common.parent
    except (OSError, ValueError):
        pass
    return root


def game_roots(environment: dict[str, str] | None = None) -> list[str]:
    """The folders whose programs count as the packaged game (resolved, no trailing slash); empty when the automatic mode is off."""
    environment = os.environ if environment is None else environment
    if environment.get(AUTO_PLAYING_ENV, "").strip().lower() in _OFF_VALUES or _LIBPROC is None:
        return []
    named = environment.get(GAME_ROOTS_ENV)
    if named is None and environment.get("ARCANUM_LOCAL_HOME"):
        return []
    if named is not None:
        folders = [Path(part) for part in named.split(os.pathsep) if part]
    else:
        packages = _main_checkout(Path(__file__).resolve().parents[2]) / "artifacts" / "packages"
        folders = [packages / "macos", packages / "macos-profiling"]
    return [str(Path(os.path.realpath(item))).rstrip("/") for item in folders]


def _process_started(pid: int) -> int | None:
    """The start time (epoch seconds) of a process through proc_pidinfo, None when it cannot be read."""
    info = _ProcBsdInfo()
    size = _LIBPROC.proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, ctypes.byref(info), ctypes.sizeof(info))
    return int(info.pbi_start_tvsec) if size == ctypes.sizeof(info) and info.pbi_pid == pid and info.pbi_start_tvsec else None


def find_game(roots: Sequence[str]) -> float | None:
    """The start time of the oldest process whose program is under one of the roots, None when none runs (or none can be listed)."""
    if not roots or _LIBPROC is None:
        return None
    wanted = tuple(root + "/" for root in roots)
    count = _LIBPROC.proc_listpids(PROC_ALL_PIDS, 0, None, 0)
    if count <= 0:
        return None
    pids = (ctypes.c_int * (count // ctypes.sizeof(ctypes.c_int) + 64))()  # room for the processes started since the size call
    got = _LIBPROC.proc_listpids(PROC_ALL_PIDS, 0, pids, ctypes.sizeof(pids))
    path = ctypes.create_string_buffer(PROC_PIDPATHINFO_MAXSIZE)
    started: list[int] = []
    for pid in pids[:max(0, got) // ctypes.sizeof(ctypes.c_int)]:
        if pid <= 0:
            continue
        length = _LIBPROC.proc_pidpath(pid, path, PROC_PIDPATHINFO_MAXSIZE)
        if length > 0 and path.raw[:length].decode("utf-8", "surrogateescape").startswith(wanted):
            moment = _process_started(pid)
            started.append(moment if moment is not None else int(time.time()))
    return float(min(started)) if started else None


def game_running_since() -> float | None:
    """When the packaged game started, None when it does not run (or the automatic mode is off). Cached for GAME_CACHE_SECONDS."""
    roots = game_roots()
    if not roots:
        return None
    now = time.monotonic()
    if _GAME_CACHE["key"] == roots and _GAME_CACHE["at"] is not None and now - _GAME_CACHE["at"] < GAME_CACHE_SECONDS:
        return _GAME_CACHE["since"]
    try:
        since = find_game(roots)
    except (OSError, ValueError, ctypes.ArgumentError):  # the process table could not be read: not playing
        since = None
    _GAME_CACHE.update(at=now, key=roots, since=since)
    return since


def game_ticket(now: float | None = None) -> dict[str, Any] | None:
    """The automatic playing ticket (in memory only) while the packaged game runs, else None."""
    since = game_running_since()
    if since is None:
        return None
    now = time.time() if now is None else now
    return {"schema": SCHEMA, "seq": 0, "kind": "window", "lane": SINGLE, "label": "owner is playing", "priority": FRONT,
            "command": "packaged game running", "enqueuedAt": now, "startedAt": now, "playing": True, "auto": True,
            "since": since, "until": None, "by": "game"}


def manual_playing_state() -> dict[str, Any] | None:
    """The manual playing ticket ({"since", "until" (epoch seconds or None), "by"}) while the switch is on, else None. A file nobody
    holds, or one past its deadline, is stale and does not count."""
    path = playing_file()
    if not _locked(path):
        return None
    ticket = _read_json(path)
    if ticket is None or not ticket.get("playing"):
        return None
    until = ticket.get("until")
    if isinstance(until, (int, float)) and not isinstance(until, bool) and until <= time.time():
        return None
    return ticket


def playing_state() -> dict[str, Any] | None:
    """The playing ticket while the mode is on, else None: the manual switch's, or (ARC-DEV-2291) the automatic one of a running
    packaged game."""
    return manual_playing_state() or game_ticket()


def playing_hint(ticket: dict[str, Any] | None = None) -> str:
    """What ends the mode, for the lines that say a window run waits for it."""
    return "quit the game" if ticket is not None and ticket.get("auto") else "./arcanum queue --not-playing"


def playing_text(ticket: dict[str, Any], now: float | None = None) -> str:
    """How long the mode has lasted and when it ends, for the waiting lines and ./arcanum queue."""
    now = time.time() if now is None else now
    since, until = ticket.get("since"), ticket.get("until")
    auto = bool(ticket.get("auto"))
    def span(seconds: float) -> str:
        seconds = max(0, math.ceil(seconds))
        return f"{seconds // 3600}h{seconds % 3600 // 60:02d}m" if seconds >= 3600 else _age(seconds)

    parts = []
    if isinstance(since, (int, float)):
        parts.append(f"game running for {span(now - since)}" if auto else f"for {span(now - since)}")
    elif auto:
        parts.append("game running")
    if auto:  # it ends with the game: no limit to name
        return ", ".join(parts)
    parts.append(f"ends in {span(until - now)}" if isinstance(until, (int, float)) and not isinstance(until, bool)
                 else "no time limit")
    return ", ".join(parts)


def set_playing(on: bool, minutes: float = DEFAULT_PLAYING_MINUTES, by: str = "cli") -> bool:
    """Turn the owner-is-playing mode on or off; True when the state changed. Turning it on again replaces the limit (the
    mode is renewed, True). `minutes` 0 is no limit. Raises OSError when the holder cannot be started."""
    base = _open_folder()
    path = base / PLAYING_NAME
    if not on:
        was = manual_playing_state() is not None
        path.unlink(missing_ok=True)  # also a stale file nobody holds
        return was
    if not math.isfinite(minutes) or minutes < 0:
        raise ValueError("the playing limit must be 0 (no limit) or a positive number of minutes")
    now = time.time()
    until = now + minutes * 60 if minutes > 0 else None
    hidden = base / f".playing-{os.getpid()}"  # visible to the queue only once it is locked and complete, like any ticket
    hidden.write_text("{}")
    os.chmod(hidden, 0o600)
    deadline = str(int(until)) if until is not None else str(NO_DEADLINE)
    holder = subprocess.Popen([LOCKF, "-k", str(hidden), "/bin/sh", "-c", PLAYING_HOLDER_SCRIPT, str(hidden), str(path), deadline],
                              start_new_session=True, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                              stderr=subprocess.DEVNULL, close_fds=True)
    try:
        limit = time.monotonic() + 5.0
        while not _locked(hidden):
            if holder.poll() is not None or time.monotonic() > limit:
                raise OSError("the playing mode could not be held (is /usr/bin/lockf there?)")
            time.sleep(0.02)
        ticket = {"schema": SCHEMA, "seq": 0, "kind": "window", "lane": SINGLE, "label": "owner is playing", "priority": FRONT,
                  "command": "owner is playing", "cwd": os.getcwd(), "checkout": os.getcwd(), "pid": holder.pid,
                  "pidStart": _process_start(holder.pid), "timeoutMinutes": 0, "estimateSeconds": 0, "enqueuedAt": now,
                  "startedAt": now, "childPid": None, "childStart": None, "playing": True, "since": now, "until": until,
                  "by": by}
        hidden.write_text(json.dumps(ticket, sort_keys=True))
        os.replace(hidden, path)  # a renewal replaces the earlier ticket; its holder ends when its file is gone and its deadline passed
    except BaseException:  # never leave a holder looping on a file nobody will name (it ends when the file is gone)
        hidden.unlink(missing_ok=True)
        if holder.poll() is None:
            holder.kill()
            holder.wait()
        raise
    holder.returncode = 0  # it outlives this process on purpose
    return True


def is_playing(ticket: dict[str, Any], now: float | None = None) -> bool:
    """True for the live playing ticket of a mode that has not reached its deadline (its holder may take a few seconds more to end)."""
    if not ticket.get("playing"):
        return False
    until = ticket.get("until")
    return not (isinstance(until, (int, float)) and not isinstance(until, bool) and until <= (time.time() if now is None else now))


def held_by_playing(ticket: dict[str, Any]) -> bool:
    """True for a run the mode holds back: an ordinary window or solo run (the owner's own launches, priority FRONT, are
    not held). A measurement beside the game would be spoiled and its window would take the focus (ARC-DEV-3443)."""
    return ((ticket.get("kind") == "window" or bool(ticket.get("solo"))) and ticket.get("priority", NORMAL) != FRONT
            and not ticket.get("playing"))


def _open_folder() -> Path:
    path = folder()
    path.mkdir(mode=0o700, parents=True, exist_ok=True)
    if path.is_symlink() or not path.is_dir():
        raise ValueError(f"the launch queue folder {path} must be a real folder")
    return path


# ARC-DEV-3824: the descriptor of the queue lock each thread has open. A signal handler's exception can land after the
# lock was taken in `__enter__`, or before `__exit__` released it, where no `with` or `finally` gets to it.
_HELD = threading.local()


def _release_queue_lock() -> None:
    """Give up the queue lock this thread has open, if any. Safe to interrupt at any point and to call again: the
    descriptor is forgotten before it is closed, so a remembered one is never another file's."""
    fd = getattr(_HELD, "fd", None)
    if fd is None:
        return
    fcntl.flock(fd, fcntl.LOCK_UN)
    _HELD.fd = None
    os.close(fd)


class _QueueLock:
    """The short lock under which tickets are numbered, admitted and pruned. Never nested: one this thread still has
    open when it takes the lock again was left by an interrupted holder and is released first, instead of this process
    waiting for itself for ever with the whole queue behind it (ARC-DEV-3824)."""

    def __enter__(self) -> "_QueueLock":
        _release_queue_lock()
        fd = os.open(_open_folder() / "queue.lock", os.O_RDWR | os.O_CREAT | os.O_CLOEXEC | os.O_NOFOLLOW, 0o600)
        try:
            _HELD.fd = fd  # remembered before it is locked: there is no moment with a lock nobody can find
            fcntl.flock(fd, fcntl.LOCK_EX)
        except BaseException:
            _release_queue_lock()
            raise
        return self

    def __exit__(self, *_: object) -> None:
        _release_queue_lock()


def _read_json(path: Path, schema: str = SCHEMA) -> dict[str, Any] | None:
    try:
        value = json.loads(path.read_text())
    except (OSError, ValueError):
        return None
    return value if isinstance(value, dict) and value.get("schema") == schema and isinstance(value.get("seq"), int) else None


_START_CACHE: dict[int, tuple[float, str | None]] = {}
UNKNOWN = "?"  # the start time could not be read: never read as "gone"
# The same start-time text in every lane, whatever the caller's locale or time zone.
_PS_ENVIRONMENT = {"LC_ALL": "C", "TZ": "UTC", "PATH": "/bin:/usr/bin"}
PS_CACHE_SECONDS = 30.0  # the spawning fallback is cached longer: a start time never changes while the pid lives
PROC_PIDTBSDINFO = 3  # proc_pidinfo flavor of struct proc_bsdinfo (sys/proc_info.h)


class _ProcBsdInfo(ctypes.Structure):
    """struct proc_bsdinfo of macOS (sys/proc_info.h, 136 bytes); only the start time is read."""
    _fields_ = [("pbi_flags", ctypes.c_uint32), ("pbi_status", ctypes.c_uint32), ("pbi_xstatus", ctypes.c_uint32),
                ("pbi_pid", ctypes.c_uint32), ("pbi_ppid", ctypes.c_uint32), ("pbi_uid", ctypes.c_uint32),
                ("pbi_gid", ctypes.c_uint32), ("pbi_ruid", ctypes.c_uint32), ("pbi_rgid", ctypes.c_uint32),
                ("pbi_svuid", ctypes.c_uint32), ("pbi_svgid", ctypes.c_uint32), ("rfu_1", ctypes.c_uint32),
                ("pbi_comm", ctypes.c_char * 16), ("pbi_name", ctypes.c_char * 32), ("pbi_nfiles", ctypes.c_uint32),
                ("pbi_pgid", ctypes.c_uint32), ("pbi_pjobc", ctypes.c_uint32), ("e_tdev", ctypes.c_uint32),
                ("e_tpgid", ctypes.c_uint32), ("pbi_nice", ctypes.c_int32), ("pbi_start_tvsec", ctypes.c_uint64),
                ("pbi_start_tvusec", ctypes.c_uint64)]


def _load_libproc() -> Any:
    """The macOS libproc with proc_pidinfo typed, or None where it is not there (the ps fallback then answers)."""
    if sys.platform != "darwin" or ctypes.sizeof(_ProcBsdInfo) != 136:
        return None
    try:
        lib = ctypes.CDLL("/usr/lib/libproc.dylib", use_errno=True)
        lib.proc_pidinfo.argtypes = [ctypes.c_int, ctypes.c_int, ctypes.c_uint64, ctypes.c_void_p, ctypes.c_int]
        lib.proc_pidinfo.restype = ctypes.c_int
        lib.proc_listpids.argtypes = [ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p, ctypes.c_int]  # ARC-DEV-2291
        lib.proc_listpids.restype = ctypes.c_int
        lib.proc_pidpath.argtypes = [ctypes.c_int, ctypes.c_void_p, ctypes.c_uint32]
        lib.proc_pidpath.restype = ctypes.c_int
    except (OSError, AttributeError):
        return None
    return lib


_LIBPROC = _load_libproc()


_DAYS = ("Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun")
_MONTHS = ("Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec")


def _start_text(seconds: int) -> str:
    """The text `ps -o lstart=` prints in the C locale and UTC (`Thu Nov 12 17:07:19 2026`, day padded by a space)."""
    moment = time.gmtime(seconds)  # fixed English names: strftime would follow a locale the importing process set
    return (f"{_DAYS[moment.tm_wday]} {_MONTHS[moment.tm_mon - 1]} {moment.tm_mday:2d} "
            f"{moment.tm_hour:02d}:{moment.tm_min:02d}:{moment.tm_sec:02d} {moment.tm_year}")


def _process_start_libproc(pid: int) -> str | None:
    """The start time through proc_pidinfo, no process spawned: None when the pid is gone, UNKNOWN when the kernel
    would not tell (another user's process)."""
    info = _ProcBsdInfo()
    ctypes.set_errno(0)
    size = _LIBPROC.proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, ctypes.byref(info), ctypes.sizeof(info))
    if size == ctypes.sizeof(info) and info.pbi_pid == pid and info.pbi_start_tvsec:
        return _start_text(int(info.pbi_start_tvsec))
    return None if ctypes.get_errno() == errno.ESRCH else UNKNOWN


def _process_start(pid: int) -> str | None:
    """The process's start time as `ps -o lstart` prints it in the C locale and UTC; None when the process is gone,
    UNKNOWN when it could not be read. ARC-DEV-1401: read through libproc, so the queue spawns no process; only where
    libproc is missing does `ps` answer, cached for PS_CACHE_SECONDS."""
    if _LIBPROC is not None:
        return _process_start_libproc(pid)
    cached = _START_CACHE.get(pid)
    if cached and time.monotonic() - cached[0] < PS_CACHE_SECONDS:
        return cached[1]
    try:
        completed = subprocess.run(["ps", "-o", "lstart=", "-p", str(pid)], capture_output=True, text=True, timeout=5,
                                   env=_PS_ENVIRONMENT)
    except (OSError, subprocess.SubprocessError):
        return UNKNOWN
    value = completed.stdout.strip() or (None if completed.returncode == 1 else UNKNOWN)
    if value is not UNKNOWN:
        if len(_START_CACHE) > 256:
            _START_CACHE.clear()
        _START_CACHE[pid] = (time.monotonic(), value)
    return value


def _alive(pid: Any, start: Any) -> bool:
    if not isinstance(pid, int) or pid <= 0:
        return False
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        pass
    if start is None or start == UNKNOWN:
        return True
    now = _process_start(pid)
    return now == UNKNOWN or now == start


def _locked(path: Path) -> bool:
    """True while someone holds the flock on path."""
    try:
        fd = os.open(path, os.O_RDONLY | os.O_CLOEXEC | os.O_NOFOLLOW)
    except OSError:
        return False
    try:
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        return False
    except OSError as error:
        if error.errno not in (errno.EWOULDBLOCK, errno.EAGAIN):
            raise
        return True
    finally:
        os.close(fd)


GROUP_SCHEMA = "arcanum-run-queue-group-v1"


def _group_file(seq: int, pgid: int) -> Path:
    return folder() / f"g-{seq:012d}-{pgid}.json"


def _save_group(path: Path, record: dict[str, Any]) -> None:
    hidden = path.parent / f".group-{os.getpid()}"
    hidden.write_text(json.dumps(record, sort_keys=True))
    os.replace(hidden, path)


def register_group(pgid: int, seconds: float) -> Path | None:
    """ARC-DEV-4079: a process of a queued run that starts a command in a session of its own (a gamepad export gate)
    names that group beside the run's ticket, with its own pid as the group's owner and the `seconds` it gives the
    command. Should the owner end without `release_group`, the queue ends the group before the run's place is free
    (`_end_orphans`). A record of its own, since only the run's wrapper writes the ticket. None outside a queue run."""
    value = os.environ.get(TICKET_ENV, "")
    if not (value.isascii() and value.isdigit()) or not (folder() / f"t-{int(value):012d}.json").exists():
        return None
    path = _group_file(int(value), pgid)
    _save_group(path, {"schema": GROUP_SCHEMA, "seq": int(value), "pgid": pgid, "start": _process_start(pgid),
                       "owner": os.getpid(), "ownerStart": _process_start(os.getpid()), "deadline": time.time() + seconds})
    return path


def release_group(path: Path | None) -> None:
    """The owner of a registered group saw all of it end."""
    if path is not None:
        _unlink(path)


def _orphans(seq: Any) -> list[tuple[Path, dict[str, Any], bool]]:
    """The registered groups of a run whose owner has ended while members are left: file, record and whether the group's
    leader is still the command that was registered. A record of a group that is gone is removed by `_end_orphans`."""
    if not isinstance(seq, int):
        return []
    result = []
    for path in sorted(folder().glob(f"g-{seq:012d}-*.json")):
        record = _read_json(path, GROUP_SCHEMA)
        if record is None or _alive(record.get("owner"), record.get("ownerStart")):
            continue
        pgid, start = record.get("pgid"), record.get("start")
        leader = start not in (None, UNKNOWN) and _alive(pgid, start)  # without a start time a reused pid would pass
        if leader or _left_behind(pgid):
            result.append((path, record, leader))
        else:
            result.append((path, {**record, "pgid": None}, False))
    return result


def _end_orphans(seq: Any, now: float) -> bool:
    """ARC-DEV-4079: nobody enforces the budget of a registered group whose owner has ended, so it is stopped at once:
    SIGTERM, SIGKILL KILL_GRACE_SECONDS later. True while a group still holds its run's place; one that is left
    KILLED_WAIT_SECONDS after the first SIGKILL is given up with a note. A group whose leader has ended is dropped
    without a signal STALE_STOP_SECONDS after a stop of it began, or past its budget when none did: after that long its
    number may be someone else's.
    Call under the queue lock, or as the run's own wrapper (waiters leave the groups of a live wrapper alone)."""
    held = False
    for path, record, leader in _orphans(seq):
        pgid, since, deadline = record.get("pgid"), record.get("stopAt"), record.get("deadline")
        aged = deadline if since is None else since
        stale = not leader and isinstance(aged, (int, float)) and now - aged >= STALE_STOP_SECONDS
        if pgid is None or stale:
            _unlink(path)
            continue
        if since is None:
            say(f"note: ticket={seq} stopping process group {pgid}, left by a process that ended without stopping it")
            record["stopAt"] = since = now
        if now - since < KILL_GRACE_SECONDS:
            _signal_started_group(pgid, signal.SIGTERM)
        elif now - record.setdefault("killedAt", now) < KILLED_WAIT_SECONDS:
            _signal_started_group(pgid, signal.SIGKILL)
        else:
            say(f"note: gave up on process group {pgid}, still there after SIGKILL")
            _unlink(path)
            continue
        try:
            _save_group(path, record)
        except OSError as error:  # without the marks the schedule cannot advance
            say(f"note: the stop of process group {pgid} was not saved, killing it: {error}")
            _signal_started_group(pgid, signal.SIGKILL)
        held = True
    return held


def _live(path: Path, ticket: dict[str, Any]) -> bool:
    """A ticket is live while its flock is held by its wrapper or its command. A lock held only by some descendant
    that outlived both (a build server that inherited the descriptor) does not keep a place. The exception is a run
    being stopped, by its wrapper (`_record_stop`) or a waiter (`_expired`): it keeps its place, lock or no lock, while
    its command or any member of the command's group is left (ARC-DEV-3767, ARC-DEV-3783), and a run that left a group
    registered with `register_group` without its owner (ARC-DEV-4079)."""
    if any(record["pgid"] is not None for _, record, _ in _orphans(ticket.get("seq"))):
        return True
    if ticket.get("stopping"):
        start = ticket.get("childStart")  # without a start time a reused pid would pass for the command
        if _left_behind(ticket.get("childPid")) or (start not in (None, UNKNOWN) and _alive(ticket.get("childPid"), start)):
            return True
    if not _locked(path):
        return False
    return _alive(ticket.get("pid"), ticket.get("pidStart")) or _alive(ticket.get("childPid"), ticket.get("childStart"))


def _expired(ticket: dict[str, Any], now: float) -> bool:
    """A run whose wrapper was killed has nobody to stop it: once its limit has passed, or at once when the wrapper was
    killed during a stop it had begun (`stopAt`, ARC-DEV-3783), a waiter stops its command's process group (SIGTERM,
    then SIGKILL KILL_GRACE_SECONDS after the stop began, else after the limit). The run is dropped when no member of the group is
    left, or KILLED_WAIT_SECONDS after a waiter's first SIGKILL. Marks the ticket `stopping` when it signals and
    `killedAt` at that SIGKILL, for the caller to save: the command itself may end on SIGTERM while another member of
    its group does not (ARC-DEV-3767)."""
    minutes, started, child = ticket.get("timeoutMinutes"), ticket.get("startedAt"), ticket.get("childPid")
    if not started or not isinstance(child, int) or child <= 0:
        return False
    due = ticket.get("stopAt")  # a stop the wrapper began counts from there, also long past the limit (after a sleep)
    if not isinstance(due, (int, float)):
        due = started + minutes * 60 if isinstance(minutes, (int, float)) and minutes > 0 else None
    if due is None or _alive(ticket.get("pid"), ticket.get("pidStart")):
        return False
    late = now - due
    if late < 0:
        return False
    number = signal.SIGKILL if late >= KILL_GRACE_SECONDS else signal.SIGTERM
    if _alive(child, ticket.get("childStart")):
        _signal_group(child, number)
        ticket["stopping"] = True
    elif ticket.get("stopping") and late < STALE_STOP_SECONDS and _left_behind(child):
        if number == signal.SIGKILL:  # SIGTERM reached the whole group while its leader lived: only SIGKILL is left
            _signal_started_group(child, number)
    else:
        return number == signal.SIGKILL
    if number != signal.SIGKILL:
        return False  # signalled is not ended: a later look finds what is left
    if now - ticket.setdefault("killedAt", now) < KILLED_WAIT_SECONDS:
        return False
    say(f"note: dropped a run whose process group {child} is still there after SIGKILL")
    return True


def _signal_started_group(pid: int, number: int) -> bool:
    """Signal (0: only look) the process group of a command the queue started with `start_new_session`, also after that
    leader has ended: the group's id stays taken while any member lives, so it names nothing else (ARC-DEV-2280). Never
    the queue's own group. False when no member is left. The gamepad export gates use it for the group of the command
    they start the same way (ARC-DEV-4051)."""
    if not isinstance(pid, int) or pid <= 1 or pid == os.getpgrp():
        return False
    try:
        os.killpg(pid, number)
    except ProcessLookupError:
        return False
    except PermissionError:  # macOS: the members left are not reaped yet
        pass
    return True


def _left_behind(pid: Any) -> bool:
    """Whether members are left of the group that the ended command `pid` led. A process now at `pid` means the group
    is gone and the number is someone else's (a pid is not reused while a group of that id has a member)."""
    if not isinstance(pid, int) or pid <= 1:
        return False
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return _signal_started_group(pid, 0)
    except PermissionError:
        pass
    return False


def _write_back(path: Path, ticket: dict[str, Any]) -> None:
    """Save a ticket whose wrapper is gone. Call under the queue lock; the same file, so its lock holders keep it."""
    try:
        fd = os.open(path, os.O_WRONLY | os.O_CLOEXEC | os.O_NOFOLLOW)
    except FileNotFoundError:
        return
    try:
        _write(fd, ticket)
    finally:
        os.close(fd)


def _unlink(path: Path) -> None:
    try:
        path.unlink()
    except FileNotFoundError:
        pass


def tickets(prune: bool = True) -> list[tuple[Path, dict[str, Any]]]:
    """Live tickets in queue order (priority, then arrival). Call under the queue lock. A locked ticket this version
    cannot read (another version's format) is never removed and counts as a running export, which blocks everything."""
    result = []
    now = time.time()
    base = _open_folder()
    for path in sorted(base.glob("t-*.json")):
        ticket = _read_json(path)
        if ticket is None:
            if _locked(path):
                seq = path.stem[2:]
                result.append((path, {"schema": SCHEMA, "seq": int(seq) if seq.isascii() and seq.isdigit() else 0,
                                      "kind": "export", "label": "unreadable ticket", "startedAt": now, "enqueuedAt": now,
                                      "priority": FRONT, **({"paused": True} if path.name == PAUSE_NAME else {})}))
            elif prune:
                _unlink(path)
        else:
            marks = (ticket.get("stopping"), ticket.get("killedAt"))
            holds = _live(path, ticket) and not (prune and _expired(ticket, now))
            if prune and not _alive(ticket.get("pid"), ticket.get("pidStart")):  # a live wrapper ends them itself
                holds = _end_orphans(ticket.get("seq"), now) or holds
            if holds:
                if (ticket.get("stopping"), ticket.get("killedAt")) != marks:
                    _write_back(path, ticket)
                if ticket.get("solo"):  # ARC-DEV-3443: the exclusive run it is, whatever it is published as (_wait_turn)
                    ticket["kind"] = "export"
                result.append((path, ticket))
            elif prune and not (_locked(path) and _alive(ticket.get("pid"), ticket.get("pidStart"))):
                _unlink(path)
    if prune:
        for path in base.glob(".new-*"):
            if not _locked(path):
                _unlink(path)
        for path in base.glob("g-*.json"):  # ARC-DEV-4079: a group record goes with its run's ticket
            if not (base / f"t-{path.name[2:14]}.json").exists():
                _unlink(path)
        for pattern in (".counter-*", ".history-*", ".settings-*", ".playing-*", ".group-*"):  # left by a process interrupted mid-replace (a killed --playing leaves its holder looping on its file: removing it ends the holder)
            for path in base.glob(pattern):
                try:
                    if now - path.stat().st_mtime > 60:
                        _unlink(path)
                except FileNotFoundError:
                    pass
    order = order_of([item for _, item in result])
    result.sort(key=lambda item: order(item[1]))
    if not any(is_playing(item, now) for _, item in result):  # ARC-DEV-2291: a running packaged game is the mode, unless the switch already is
        game = game_ticket(now)
        if game is not None:
            result.insert(0, (playing_file(), game))
    return result


def estimate_of(ticket: dict[str, Any]) -> float:
    """The seconds a ticket declared (a ticket of an older wrapper declared none: its kind's default)."""
    value = ticket.get("estimateSeconds")
    if isinstance(value, (int, float)) and not isinstance(value, bool) and value >= 0:
        return float(value)
    return DEFAULT_ESTIMATE_SECONDS.get(ticket.get("kind", ""), DEFAULT_ESTIMATE_SECONDS["window"])


def checkout_of(ticket: dict[str, Any]) -> str | None:
    """The checkout a run belongs to (the folder holding `.git` above the folder it was queued from, else that folder):
    two runs of one checkout share its Godot project folder and its `.godot` import. A ticket of an older wrapper has none."""
    value = ticket.get("checkout")
    return value if isinstance(value, str) and value else ticket.get("cwd")


def checkout_busy(checkout: str) -> bool:
    """Whether the checkout (its real path) has a queued or running ticket. Under the queue lock."""
    return any(os.path.realpath(checkout_of(ticket) or "/") == checkout for _, ticket in tickets()
               if not ticket.get("paused") and not ticket.get("playing"))


def _find_checkout(path: str) -> str:
    here = Path(path)
    for folder_ in (here, *here.parents):
        if (folder_ / ".git").exists():
            return str(folder_)
    return path


def _key(ticket: dict[str, Any]) -> tuple[float, float, int]:
    """The queue order (ARC-DEV-390): the owner's launches first, then by the arrival time plus ORDER_WEIGHT of the run's
    estimates, then by number. The key is read from the ticket alone, so every waiter computes the same order; it changes
    only when the run's own wrapper rewrites its ticket (turn_priority, a second step that becomes the first);
    a run is passed only by runs whose own delayed arrival is earlier than its, so it is never passed by a run that
    arrives more than ORDER_WEIGHT x its estimate after it, and none waits for ever."""
    return (ticket.get("priority", NORMAL), ticket.get("enqueuedAt", 0.0) + ORDER_WEIGHT * estimate_of(ticket),
            ticket["seq"])


def _arrival_key(ticket: dict[str, Any]) -> tuple[float, float, int]:
    """The order of a wrapper from before ARC-DEV-390: by number only (the middle part is constant)."""
    return ticket.get("priority", NORMAL), 0.0, ticket["seq"]


def order_of(live: Sequence[dict[str, Any]]) -> Callable[[dict[str, Any]], tuple[float, float, int]]:
    """The key function for the waiting runs among `live`. A waiting ticket with no `estimateSeconds` comes from a wrapper
    of the old code (another checkout that has not merged ARC-DEV-390 yet), which waits for every smaller number; ordering
    by length while one is queued could make a new and an old waiter wait for each other for ever (new A passed by a
    shorter B, old B behind the smaller number A), so while any such ticket waits everyone orders by number, as before."""
    if any(not ticket.get("startedAt") and "estimateSeconds" not in ticket for ticket in live):
        return _arrival_key
    return _key


def turn_holder() -> str | None:
    """The checkout (its real path) that holds the merge turn (merge_turn.py), or None. A file nobody can read holds no turn."""
    try:
        value = json.loads((folder() / MERGE_TURN_FILE).read_text())
    except (OSError, ValueError):
        return None
    holder = value.get("holder") if isinstance(value, dict) and value.get("schema") == MERGE_TURN_SCHEMA else None
    checkout = holder.get("checkout") if isinstance(holder, dict) else None
    return checkout if isinstance(checkout, str) and checkout else None


def of_checkout(ticket: dict[str, Any], checkout: str | None) -> bool:
    return checkout is not None and os.path.realpath(checkout_of(ticket) or "/") == checkout


def goes_first(ticket: dict[str, Any]) -> bool:
    """Whether the ticket carries the place of the merge turn's holder."""
    return ticket.get("priority") in (NORMAL - TURN_STEP, LAST - TURN_STEP)


def turn_priority(mine: dict[str, Any], base: float, live: Sequence[dict[str, Any]], holder: str | None) -> float:
    """ARC-DEV-6113: the priority of a waiting run whose own is `base`: TURN_STEP earlier while its checkout holds the merge turn.
    Only the run's own wrapper decides this and writes it into its ticket, and every wrapper, an older one too, orders by the
    tickets: were it worked out from the turn by each reader, a new and an old one could wait for each other for ever.
    It stays at `base` behind
    - a run of its own checkout queued before it and earlier in the order that has not moved forward (yet, or never: its wrapper
      is older), to keep their order; one queued later never takes back a place already given;
    - for a Godot run, an exclusive run (solo, export, one of the single-slot rollback) whose own delayed arrival (_key) came before this run was queued: each
      such run is passed only by what is queued in that fixed time, so no row of merges pushes it back without end."""
    if base not in (NORMAL, LAST) or not of_checkout(mine, holder):
        return base
    order, plain = order_of(live), {**mine, "priority": base}
    playing = any(is_playing(item) for item in live)
    for item in live:
        if item["seq"] == mine["seq"] or item.get("startedAt"):
            continue
        if of_checkout(item, holder):
            if (item["seq"] < mine["seq"] and item.get("priority", NORMAL) == base and (item["kind"] == "dotnet") == (mine["kind"] == "dotnet")
                    and order(item) < order(plain)):
                return base
        elif (mine["kind"] in GODOT_KINDS and lane_of(item) in EXCLUSIVE_LANES and item.get("priority", NORMAL) == NORMAL
              and not (playing and held_by_playing(item)) and _key(item)[1] < mine.get("enqueuedAt", 0.0)):
            return base
    return base - TURN_STEP


_LANE_NOTE = [False]
SETTINGS_FILE = "settings.json"  # ARC-DEV-1353: the owner's caps, in the queue folder: {"shortLanes": 0..8, "maxLoad": number}


def read_settings() -> dict[str, Any]:
    """The owner's caps from the queue folder (./arcanum queue --set-lanes / --set-max-load); {} when none or unreadable.
    Read only: it never creates the folder. Every wrapper reads it, so one setting caps every thread's runs."""
    try:
        value = json.loads((folder() / SETTINGS_FILE).read_text())
    except (OSError, ValueError):
        return {}
    return value if isinstance(value, dict) else {}


def write_settings(changes: dict[str, Any]) -> dict[str, Any]:
    """Merge the changes into the settings file (a value of None removes the key); the write is atomic."""
    with _QueueLock():
        settings = read_settings()
        for key, value in changes.items():
            if value is None:
                settings.pop(key, None)
            else:
                settings[key] = value
        path = _open_folder() / SETTINGS_FILE
        temp = path.parent / f".settings-{os.getpid()}"
        temp.write_text(json.dumps(settings, sort_keys=True))
        os.replace(temp, path)
    return settings


def _whole_lanes(value: Any) -> int | None:
    if isinstance(value, int) and not isinstance(value, bool) and 0 <= value <= MAX_SHORT_LANES:
        return value
    return None


def lanes_setting(environment: dict[str, str] | None = None) -> tuple[int, str]:
    """The number of short lanes and where it comes from: LANES_ENV (this wrapper's environment), else the owner's file,
    else DEFAULT_SHORT_LANES. 0 is the rollback (one Godot slot); an unreadable variable is read as the rollback, with a
    note once. The file is read only for the real environment (environment=None): a given mapping is a test's."""
    value = (os.environ if environment is None else environment).get(LANES_ENV)
    if value is None or not value.strip():
        stored = _whole_lanes(read_settings().get("shortLanes")) if environment is None else None
        return (DEFAULT_SHORT_LANES, "default") if stored is None else (stored, "settings file")
    text = value.strip().lower()
    if text == "off":
        return 0, "environment"
    if text.isascii() and text.isdigit() and int(text) <= MAX_SHORT_LANES:
        return int(text), "environment"
    if not _LANE_NOTE[0]:
        _LANE_NOTE[0] = True
        say(f"note: {LANES_ENV}={value!r} is not a number from 0 to {MAX_SHORT_LANES}; using one Godot slot")
    return 0, "environment"


def short_lanes(environment: dict[str, str] | None = None) -> int:
    """The number of short Godot lanes (see lanes_setting)."""
    return lanes_setting(environment)[0]


def max_load() -> float | None:
    """The owner's load guard (a one-minute load average), None when none is set."""
    value = read_settings().get("maxLoad")
    if isinstance(value, (int, float)) and not isinstance(value, bool):
        try:
            limit = float(value)
        except OverflowError:  # a hand-edited, absurdly large integer
            return None
        return limit if 0 < limit < math.inf else None
    return None


def too_loaded(peers: int, load: float | None = None) -> float | None:
    """The limit a run that is next for its place must wait for: the load guard, when another Godot run is already running
    and the one-minute load is above it. A lone run (no peer) always starts, so nothing waits for ever."""
    limit = max_load()
    if limit is None or peers <= 0:
        return None
    current = _load() if load is None else load
    return limit if current is not None and current > limit else None


def lane_for(kind: str, estimate: float, lanes: int | None = None) -> str | None:
    """The lane a new run takes: None for a run beside the Godot slot (`dotnet`, `quick`)."""
    if kind not in GODOT_KINDS:
        return None
    if kind in ("export", "solo"):
        return kind
    if (short_lanes() if lanes is None else lanes) <= 0:
        return SINGLE
    return HEAVY if estimate > HEAVY_SECONDS else SHORT


def lane_of(ticket: dict[str, Any]) -> str | None:
    """The lane of a ticket. A ticket with no lane comes from a wrapper from before ARC-DEV-400, which counts on running
    alone: it takes the whole Godot slot (an export always does)."""
    if ticket.get("kind") not in GODOT_KINDS:
        return None
    if ticket.get("solo"):
        return SOLO
    lane = ticket.get("lane")
    if ticket["kind"] == "export":
        return EXPORT
    return lane if lane in (HEAVY, SHORT, SINGLE) else SINGLE


def nature_of(ticket: dict[str, Any]) -> str | None:
    """The lane a run's declared length gives it. `lane` is the place it holds, which differs only for a run started beside a
    second step (place_for), and is what a wrapper from before ARC-DEV-5512 counts."""
    nature = ticket.get("nature")
    return nature if nature in (HEAVY, SHORT) else lane_of(ticket)


def paired(one: dict[str, Any], other: dict[str, Any]) -> bool:
    """Two steps of one `./arcanum smoke pr` (ARC-DEV-5512): the only runs of one checkout that may open its project folder at once."""
    return bool(one.get("pair")) and one.get("pair") == other.get("pair")


def shares_project(one: dict[str, Any], other: dict[str, Any]) -> bool:
    """Two runs of one checkout that may not run at once."""
    checkout = checkout_of(one)
    return checkout is not None and checkout_of(other) == checkout and not paired(one, other)


def smoke_steps() -> int:
    """How many steps a smoke run may have at once: 2, or 1 when the queue folder's settings say so (./arcanum queue --set-smoke-steps 1)."""
    return 1 if read_settings().get("smokeSteps") == 1 else 2


def place_for(mine: dict[str, Any], live: Sequence[dict[str, Any]]) -> str | None:
    """The free place a lane run takes, None when all are taken. A second step prefers the heavy place, any other run the place of
    its own lane; the published places never pass the short lanes plus one heavy, so the Mac's limit holds for old wrappers too."""
    taken = [lane_of(ticket) for ticket in live if ticket["seq"] != mine["seq"] and ticket.get("startedAt")]
    first = HEAVY if mine.get("second") else nature_of(mine)
    for place in (first, SHORT if first == HEAVY else HEAVY):
        if taken.count(place) < (1 if place == HEAVY else max(1, short_lanes())):
            return place
    return None


def _second_blocker(mine: dict[str, Any], running: Sequence[dict[str, Any]], ahead: Sequence[dict[str, Any]]) -> dict[str, Any] | None:
    """ARC-DEV-5512: what a second step waits for. It only ever takes a place that is over: one second step on the whole Mac, a short
    one, started when no other run could use the place and one more place stays free after it, so the next run of another checkout
    starts at once, as it would without it. `ahead` holds every other waiting run (LAST)."""
    godot = [ticket for ticket in running if ticket["kind"] in GODOT_KINDS]
    waiting = [ticket for ticket in ahead if ticket["kind"] in GODOT_KINDS]
    # an export or solo run that waits holds it back when it would hold back this step queued the ordinary way (the first step passes
    # the others too, ARC-DEV-390)
    waiting = [ticket for ticket in waiting if lane_of(ticket) not in EXCLUSIVE_LANES or _key(ticket) < _key({**mine, "priority": mine["priority"] - LAST + NORMAL})]
    for ticket in [*godot, *waiting]:
        if lane_of(ticket) in EXCLUSIVE_LANES or shares_project(mine, ticket):
            return ticket
    first = next((ticket for ticket in [*godot, *waiting] if paired(mine, ticket) and not ticket.get("second")), None)
    if first is not None and (nature_of(mine) == HEAVY or smoke_steps() < 2):
        return first  # it starts when the first step ends and it becomes the first one (_wait_turn)
    for ticket in godot:
        if ticket.get("second"):
            return ticket
    heavy = any(nature_of(ticket) == HEAVY for ticket in godot)
    for ticket in waiting:
        held = any(shares_project(ticket, other) for other in godot)
        if ticket.get("second"):
            if nature_of(ticket) != HEAVY:
                return ticket  # second steps of several checkouts take turns
        elif not held and not (heavy and nature_of(ticket) == HEAVY):
            return ticket
    return godot[0] if len(godot) >= max(1, short_lanes()) else None


def blocker(mine: dict[str, Any], live: Sequence[dict[str, Any]]) -> dict[str, Any] | None:
    """The ticket this one waits for, or None when it may start now (the admission rule)."""
    now = time.time()
    playing = next((ticket for ticket in live if is_playing(ticket, now)), None)  # ARC-DEV-2272: window and solo runs only
    live = [ticket for ticket in live if not ticket.get("playing")]
    if playing is not None and held_by_playing(mine) and not mine.get("startedAt"):
        return playing
    others = [ticket for ticket in live if ticket["seq"] != mine["seq"]]
    running = [ticket for ticket in others if ticket.get("startedAt")]
    order = order_of(live)
    # a run the mode holds back fills no place: the headless, quick and dotnet runs behind it go on
    ahead = [ticket for ticket in others if not ticket.get("startedAt") and order(ticket) < order(mine)
             and not (playing is not None and held_by_playing(ticket))]
    mine_checkout = checkout_of(mine)
    if mine["kind"] in GODOT_KINDS:
        # a quick run of the same checkout (its project folder) goes before a Godot run that is later in the order, and
        # while it runs holds that checkout: a window run there would open the project in the middle of its import
        for ticket in running + ahead:
            if ticket["kind"] == "quick" and mine_checkout is not None and checkout_of(ticket) == mine_checkout:
                return ticket
        godot = [ticket for ticket in running + ahead if ticket["kind"] in GODOT_KINDS]
        lane = nature_of(mine)
        if mine.get("second") and lane not in EXCLUSIVE_LANES:
            return _second_blocker(mine, running, ahead)
        if lane in EXCLUSIVE_LANES:
            # an export (or a run of the rollback, or of an old wrapper) runs alone: it waits for every Godot run of every
            # lane that is running or earlier in the order
            if godot:
                return godot[0]
            if mine["kind"] == "export":
                return next((ticket for ticket in running if ticket["kind"] in SIDE_KINDS), None)
            return None
        # a lane run waits for an exclusive run that is running or earlier in the order (an export is passed only by runs
        # that arrive well before it), and for a run of its own checkout (a project folder is opened by one run at a time)
        for ticket in godot:
            if lane_of(ticket) in EXCLUSIVE_LANES:
                return ticket
        for ticket in godot:
            if shares_project(mine, ticket):
                return ticket
        # then for a free place of its lane: the running runs of the lane and those of it ahead fill its places; a run
        # ahead that waits only for the checkout of another run of the lane fills none
        holders, before = [], []
        for ticket in godot:  # the running runs first, then the runs ahead in order, of every lane
            held = not ticket.get("startedAt") and any(shares_project(ticket, other) for other in before)
            if nature_of(ticket) == lane and not held and not ticket.get("second"):
                holders.append(ticket)
            before.append(ticket)
        slots = 1 if lane == HEAVY else max(1, short_lanes())
        if len(holders) >= slots:
            return holders[len(holders) - slots]
        if place_for(mine, live) is None:  # ARC-DEV-5512: a second step holds the place this run would have had
            return next((ticket for ticket in running if ticket.get("second")), godot[0])
        return None
    # dotnet and quick runs wait for a running export or one that is draining (next for the Godot slot), then for a free
    # place of their own kind: the running runs of the kind and those of it ahead fill its slots (ARC-DEV-300, 390).
    for ticket in running:
        if ticket["kind"] == "export":
            return ticket
    for ticket in others:
        if ticket["kind"] == "export" and not ticket.get("startedAt"):
            waits_for = blocker(ticket, [*live, *([playing] if playing is not None else [])])  # the mode still holds the windows ahead of it
            # draining: the export waits for nothing, or only for a side run that is already running (a quick run of its
            # own checkout that is still queued is not that: it would wait for the export in turn)
            if waits_for is None or (waits_for["kind"] in SIDE_KINDS and waits_for.get("startedAt")):
                return ticket
    if mine["kind"] == "quick" and mine_checkout is not None:
        # the same project folder is never imported or run twice at once: wait for a Godot or quick run of this checkout
        for ticket in running + ahead:
            if ticket["kind"] in GODOT_KINDS | {"quick"} and checkout_of(ticket) == mine_checkout:
                return ticket
    slots = DOTNET_SLOTS if mine["kind"] == "dotnet" else QUICK_SLOTS
    holders = [ticket for ticket in running + ahead if ticket["kind"] == mine["kind"]]
    if mine["kind"] == "quick":
        # a quick run held back by a run of its own checkout fills no place (it does not start before that run ends): it
        # must not keep another checkout's import waiting behind a long window run
        busy = {checkout_of(ticket) for ticket in running if ticket["kind"] in GODOT_KINDS | {"quick"}} - {None}
        holders = [ticket for ticket in holders if ticket.get("startedAt") or checkout_of(ticket) not in busy]
    if len(holders) >= slots:
        return holders[len(holders) - slots]  # the one whose end frees the place this run takes
    return None


TASK_CODE = re.compile(r"ARC-[A-Z]+-[0-9]+")


def checkout_branch(checkout: str | None) -> str | None:
    """The branch a checkout (a worktree too: its `.git` is a file naming its git folder) has now, from its HEAD file; None when
    detached or unreadable. No process is run."""
    if not checkout:
        return None
    try:
        dot = Path(checkout) / ".git"
        git_dir = dot
        if dot.is_file():
            text = dot.read_text().strip()
            if not text.startswith("gitdir:"):
                return None
            git_dir = Path(checkout) / text[len("gitdir:"):].strip()  # an absolute path replaces the checkout's
        head = (git_dir / "HEAD").read_text().strip()
    except (OSError, ValueError):  # unreadable, binary (UnicodeDecodeError) or a NUL in the path
        return None
    return head[len("ref: refs/heads/"):] if head.startswith("ref: refs/heads/") else None


def task_code(ticket: dict[str, Any]) -> str | None:
    """The task code (ARC-<TYPE>-<issue>) a run belongs to: in its label, else in the branch its checkout has now (a
    ticket of any wrapper version carries a label and a checkout, so none needs a new field)."""
    found = TASK_CODE.search(str(ticket.get("label") or ""))
    if found:
        return found.group()
    found = TASK_CODE.search(checkout_branch(checkout_of(ticket)) or "")
    return found.group() if found else None


def kind_of(ticket: dict[str, Any]) -> str:
    """The kind a run was queued as: a `solo` ticket carries another one for older wrappers (_enqueue)."""
    return SOLO if ticket.get("solo") else ticket["kind"]


def _describe(ticket: dict[str, Any], holder: str | None = None) -> str:
    """One run in words; `holder`: the checkout whose runs are marked as those of the merge turn, moved forward or not."""
    if ticket.get("paused"):
        return "queue PAUSED (./arcanum queue --resume)"
    if ticket.get("playing"):
        return (f"owner playing ({playing_text(ticket)}; no window or solo run starts, headless/quick/dotnet go on; "
                f"{playing_hint(ticket)})")
    lane = None if ticket.get("solo") else nature_of(ticket)
    code = task_code(ticket)
    return (f"#{ticket['seq']} {kind_of(ticket)}{'/' + lane if lane else ''}{' second-step' if ticket.get('second') else ''} {Path(ticket.get('cwd', '?')).name}"
            f"{' ' + code if code else ''}{' merge-turn' if goes_first(ticket) or of_checkout(ticket, holder) else ''} \"{ticket.get('label', '')}\"")


def _write(fd: int, ticket: dict[str, Any]) -> None:
    # Write over the old text first, padded with spaces to the old length: a ticket never shrinks (a held solo run goes
    # from lane `solo` to `short` and back, a byte each way), so the file holds complete JSON at every moment, also for
    # a reader without the queue lock (the menu-bar app) and if this process is killed between the two calls.
    data = json.dumps(ticket, sort_keys=True).encode()
    data = data.ljust(os.fstat(fd).st_size)
    os.pwrite(fd, data, 0)
    os.ftruncate(fd, len(data))


HISTORY_BYTES, HISTORY_KEEP = 2_000_000, 5000


def _history(entry: dict[str, Any]) -> None:
    path = _open_folder() / "history.jsonl"
    with _QueueLock():
        fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_APPEND | os.O_CLOEXEC | os.O_NOFOLLOW, 0o600)
        try:
            os.write(fd, (json.dumps(entry, sort_keys=True) + "\n").encode())
        finally:
            os.close(fd)
        if path.stat().st_size > HISTORY_BYTES:  # keep the newest runs only
            kept = path.read_text(errors="replace").splitlines()[-HISTORY_KEEP:]
            hidden = path.parent / f".history-{os.getpid()}"
            hidden.write_text("\n".join(kept) + "\n")
            os.chmod(hidden, 0o600)
            os.replace(hidden, path)


def _enqueue(kind: str, label: str, command: Sequence[str], priority: int, timeout: float,
             estimate: float, published: Callable[[], None] | None = None,
             pair: str | None = None) -> tuple[int, Path, dict[str, Any]]:
    """Publish a ticket (`pair`: see run). `published` (ARC-DEV-3762) is called at the moment the ticket becomes visible, with the stop
    signals blocked, so a signal comes either before it (nothing to give up) or after it (recorded by the caller)."""
    with _QueueLock():
        base = _open_folder()
        counter = base / "counter"
        try:
            last = int(counter.read_text().strip() or "0")
        except (FileNotFoundError, ValueError):
            last = 0
        existing = [int(path.stem[2:]) for path in base.glob("t-*.json") if path.stem[2:].isascii() and path.stem[2:].isdigit()]
        seq = max([last, *existing]) + 1
        hidden_counter = base / f".counter-{os.getpid()}"
        hidden_counter.write_text(f"{seq}\n")
        os.replace(hidden_counter, counter)
        # ARC-DEV-3443: a solo run is published as an export, which every older wrapper already runs alone and holds
        # its Godot, quick and dotnet runs behind; "solo" tells this version apart
        ticket = {"schema": SCHEMA, "seq": seq, "kind": "export" if kind == SOLO else kind,
                  "label": label[:MAX_LABEL], "priority": priority,
                  "command": " ".join(command)[:MAX_COMMAND], "cwd": os.getcwd(), "checkout": _find_checkout(os.getcwd()),
                  "pid": os.getpid(),
                  "pidStart": _process_start(os.getpid()), "timeoutMinutes": timeout, "estimateSeconds": estimate,
                  "enqueuedAt": time.time(),
                  "startedAt": None, "childPid": None, "childStart": None}
        if kind == SOLO:
            ticket["solo"] = True
        lane = lane_for(kind, estimate)
        if lane is not None:
            ticket["lane"] = lane  # ARC-DEV-400: what the other wrappers read; a ticket with none is a single-slot run
        if pair is not None:
            ticket["pair"] = pair
            if _is_second(ticket, [item for _, item in tickets(prune=False)]):
                ticket.update({"second": True, "priority": LAST})
        hidden = base / f".new-{seq}-{os.getpid()}"
        fd = os.open(hidden, os.O_RDWR | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        fcntl.flock(fd, fcntl.LOCK_EX)
        _write(fd, ticket)
        path = base / f"t-{seq:012d}.json"
        blocked = signal.pthread_sigmask(signal.SIG_BLOCK, [])  # the old mask first: this call changes nothing
        try:
            signal.pthread_sigmask(signal.SIG_BLOCK, STOP_SIGNALS)
            os.rename(hidden, path)  # visible only once it is locked and complete
            if published is not None:
                published()
        finally:
            signal.pthread_sigmask(signal.SIG_SETMASK, blocked)
    return fd, path, ticket


def heavy_wanted() -> bool:
    """Whether a run of the heavy lane runs or waits now, so another one would have to wait."""
    with _QueueLock():
        return any(ticket["kind"] in GODOT_KINDS and nature_of(ticket) == HEAVY for _, ticket in tickets(prune=False))


def _is_second(ticket: dict[str, Any], live: Sequence[dict[str, Any]]) -> bool:
    """Whether another step of this ticket's smoke run is its first one: one queued or running that is not a second step, else the
    waiting one that becomes it, a long one before a short one (it may not start as a second step), then the one queued earlier."""
    others = [item for item in live if item["seq"] != ticket["seq"] and paired(item, ticket)]
    if any(not item.get("second") for item in others):
        return True
    turn = lambda item: (nature_of(item) != HEAVY, item["seq"])  # noqa: E731
    return any(not item.get("startedAt") and turn(item) < turn(ticket) for item in others)


def open_log(seq: int, kind: str) -> Path:
    """run_log.open_log told which tickets are queued or running (ARC-DEV-3818); under the queue lock, so a run cannot
    appear between that reading and the removals."""
    with _QueueLock():
        return run_log.open_log(seq, kind, [item["seq"] for _, item in tickets(prune=False)])


def _peers(live: Sequence[dict[str, Any]], own_seq: int) -> int:
    """The other runs of Godot (any lane, quick runs too) that are running now."""
    return sum(1 for item in live if item["seq"] != own_seq and item.get("startedAt") and item["kind"] in HOLD_KINDS
               and not item.get("paused") and not item.get("playing"))


def _load() -> float | None:
    """The one-minute load average, None when the system gives none."""
    try:
        return round(os.getloadavg()[0], 1)
    except (OSError, AttributeError):
        return None


def _peers_now(own_seq: int) -> int | None:
    try:
        with _QueueLock():
            return _peers([item for _, item in tickets(prune=False)], own_seq)
    except (OSError, ValueError):
        return None


def _wait_turn(fd: int, ticket: dict[str, Any], sleep: Callable[[float], None], priority: int = NORMAL) -> None:
    last = None
    published = (ticket["kind"], ticket.get("lane"), ticket["priority"])
    while True:
        with _QueueLock():
            live = [item for _, item in tickets()]
            if ticket.get("second") and not _is_second(ticket, live):
                # ARC-DEV-5512: the first step ended before this one started: this is now the checkout's one step, queued now, as
                # it would have been without a second one
                del ticket["second"]
                ticket.update({"priority": priority, "enqueuedAt": time.time()})
                published = None
            ticket["priority"] = turn_priority(ticket, LAST if ticket.get("second") else priority, live, turn_holder())
            shape = (ticket["kind"], ticket.get("lane"), ticket["priority"])
            if ticket.get("solo") and any(is_playing(item) for item in live):
                # ARC-DEV-3443: an older wrapper holds only window runs in the playing mode; as a waiting export a held
                # solo run would keep its Godot and dotnet runs waiting until the owner stops playing. The short lane:
                # a wrapper that cannot see the mode (before ARC-DEV-2291) counts one short place, not the whole slot.
                shape = ("window", SHORT, ticket["priority"])
            if shape != published:  # the text changes length; _write pads, so a lock-free reader never sees a cut file
                _write(fd, {**ticket, "kind": shape[0], **({"lane": shape[1]} if shape[1] is not None else {})})
                published = shape
                live = [ticket if item["seq"] == ticket["seq"] else item for item in live]
            waiting_for = blocker(ticket, live)
            # the guard holds the runs with a window or headless (GODOT_KINDS) behind running ones of those kinds only: a
            # `quick` run (an import, a self-test) never waits for a long viewer window because of the load
            limit = None
            if waiting_for is None and ticket["kind"] in GODOT_KINDS:
                limit = too_loaded(sum(1 for item in live if item["seq"] != ticket["seq"] and item.get("startedAt")
                                       and item["kind"] in GODOT_KINDS and not item.get("playing")))
            if waiting_for is None and limit is None:
                place = place_for(ticket, live) if lane_of(ticket) in (HEAVY, SHORT) and ticket["kind"] in GODOT_KINDS else None
                if place is not None and place != ticket["lane"]:
                    ticket.update({"nature": ticket["lane"], "lane": place})
                ticket["startedAt"] = time.time()
                if ticket["kind"] in HOLD_KINDS:  # ARC-DEV-400: the conditions it starts under, for the lane accounting
                    ticket["peers"] = _peers(live, ticket["seq"])
                    ticket["loadStart"] = _load()
                _write(fd, ticket)
                return
        order = order_of(live)
        position = sum(1 for item in live if not item.get("startedAt") and order(item) < order(ticket))
        state = (waiting_for["seq"] if waiting_for else ("load", limit), position)
        if state != last:
            if waiting_for is None:  # ARC-DEV-1353: its turn has come, but the machine is busier than the owner's guard
                say(f"queued ticket={ticket['seq']} kind={kind_of(ticket)} ahead={position} waiting-for=load below {limit:g} "
                    f"(now {_load()}; ./arcanum queue --set-max-load off removes the guard)")
            else:
                say(f"queued ticket={ticket['seq']} kind={kind_of(ticket)} ahead={position} waiting-for={_describe(waiting_for)}")
            last = state
        sleep(POLL_SECONDS)


# Which nested kinds a running parent's place already covers: an export (a solo run too, read as one) covers everything,
# a Godot run covers Godot runs, quick runs and dotnet runs (no export can drain while it holds the slot), a quick run
# covers quick runs, a dotnet run covers dotnet runs.
COVERS = {"export": frozenset(KINDS), "window": frozenset({"window", "headless", "dotnet", "quick"}),
          "headless": frozenset({"window", "headless", "dotnet", "quick"}), "dotnet": frozenset({"dotnet"}),
          "quick": frozenset({"quick"})}


def nested(kind: str) -> bool:
    """True inside a run whose place covers this kind (./arcanum run -- ./arcanum map ...): run directly, no new
    ticket. A kind the parent does not cover would wait for its own parent, so it is refused."""
    value = os.environ.get(TICKET_ENV, "")
    if not (value.isascii() and value.isdigit()):
        return False
    with _QueueLock():
        parent = next((item for _, item in tickets(prune=False) if item["seq"] == int(value) and item.get("startedAt")), None)
    if parent is None:
        return False
    if kind not in COVERS.get(parent["kind"], frozenset()):
        raise ValueError(f"a {kind} run inside a {parent['kind']} run (ticket {value}) would wait for its own parent; "
                         f"queue it on its own instead")
    return True


def pinned_sdk(environment: dict[str, str]) -> Path:
    """The .NET SDK folder of this checkout's global.json (ARC-DEV-3775, sdk.folder), or the caller's own DOTNET_ROOT."""
    return sdk_folder.folder(environment)


NEEDS_SDK = re.compile(r"\bdotnet\b|/Godot_mono\.app/")


def missing_sdk(command: Sequence[str], environment: dict[str, str]) -> str | None:
    """ARC-DEV-3775: the install line when the command starts dotnet or the Godot editor and the pinned SDK is not there. Without
    this it would find another SDK or runtime, or fail with an error that does not name the cause."""
    if not any(NEEDS_SDK.search(part) for part in command):
        return None
    try:
        return sdk_folder.problem(environment)
    except sdk_folder.SdkError as error:
        return str(error)


def put_sdk_first(environment: dict[str, str]) -> bool:
    """DOTNET_ROOT and the head of PATH become this checkout's SDK folder; False (nothing changed) when it is not installed."""
    sdk = pinned_sdk(environment)
    if not os.access(sdk / "dotnet", os.X_OK):
        return False
    rest = [item for item in environment.get("PATH", "").split(os.pathsep) if item and Path(item) != sdk]
    environment.update({"DOTNET_ROOT": str(sdk), "PATH": os.pathsep.join([str(sdk), *rest])})
    return True


def command_environment(kind: str, seq: int, base: dict[str, str] | None = None) -> dict[str, str]:
    """ARC-DEV-041: the environment of a queued command. Its ticket and kind (for nested runs); the pinned SDK first on
    PATH with DOTNET_ROOT set, so `dotnet` in any kind is the global.json SDK and never another one earlier on PATH
    (Homebrew's); PYTHONUNBUFFERED, so a Python command (the export endpoint, the validate tools) writes each line to the
    log as it prints it instead of when it exits. A missing pinned SDK leaves PATH as it is."""
    environment = dict(os.environ if base is None else base)
    environment.update({TICKET_ENV: str(seq), KIND_ENV: kind})
    environment.update(BUILD_ENVIRONMENT)  # ARC-DEV-300: every kind, a Godot run builds its C# project too
    environment.setdefault("PYTHONUNBUFFERED", "1")
    sdk = pinned_sdk(environment)
    if not put_sdk_first(environment) and kind == "dotnet":
        say(f"note: no pinned SDK at {sdk / 'dotnet'}; `dotnet` comes from PATH")
    return environment


# ARC-DEV-4491: every automated `window` and `solo` run loads the focus guard (docs/workflow/toolchain.md#smoke-windows-and-focus-arc-dev-403).
# `./arcanum smoke` already puts it into its Godot commands; any other window or solo run (an ad-hoc `run --kind window`, a lab, a probe,
# a capture script) gets it from the queue through the child's environment. The history line says which: field `focusGuard`.
TAKE_FOCUS_ENV = "ARCANUM_TAKE_FOCUS"  # 1: the run may take the focus (`run --take-focus`, `smoke --take-focus`)
UNGUARDED_STATES = ("replaced", "none", "sip")  # sip: the guard was set but a system program as the command drops it


def guard_library(*, build: Callable[..., tuple[Path | None, str]] = focus_guard.build) -> tuple[Path | None, str]:
    """The guard library the queue loads, built once per version of its source into the queue folder (a second of clang,
    to a private name, then renamed, so two runs starting together never read half a file)."""
    digest = hashlib.sha256(focus_guard.SOURCE.read_bytes()).hexdigest()[:10] if focus_guard.SOURCE.is_file() else "none"
    target = _open_folder() / "focus-guard" / f"{digest}-{focus_guard.LIBRARY}"
    if target.is_file():
        return target, ""
    private = target.with_name(f".{os.getpid()}-{focus_guard.LIBRARY}")
    try:
        built, why = build(private)
        if built is None:
            return None, why
        os.replace(private, target)
        return target, ""
    except OSError as error:
        return None, f"the focus guard could not be stored: {error}"
    finally:
        private.unlink(missing_ok=True)


def _entitled(binary: str) -> tuple[bool | None, str]:
    return focus_guard.entitlement_state(binary, _open_folder() / "focus-guard" / "entitlements.json")


def apply_focus_guard(kind: str, command: Sequence[str], priority: int, environment: dict[str, str], *,
                      platform: str = sys.platform, library: Callable[[], tuple[Path | None, str]] | None = None,
                      entitled: Callable[[str], tuple[bool | None, str]] | None = None) -> tuple[str | None, str]:
    """(state, note) for a window or solo run (None for any other kind), and the guard in `environment` when the queue adds
    it. States: `smoke` (the command carries the guard itself), `queue` (added here), `owner` (the owner's own launch),
    `take-focus`, `other-os`, and the unguarded ones: `replaced` (the command loads another library), `none` (the
    guard could not be built, or the Godot build lacks the dyld entitlement, ARC-DEV-4498; the note says why) and `sip` (set, but the command is a system program that drops it)."""
    if kind not in ("window", "solo"):
        return None, ""
    text = " ".join(command)
    carried = (f"{focus_guard.INSERT}=" in text and focus_guard.LIBRARY in text) \
        or focus_guard.LIBRARY in environment.get(focus_guard.INSERT, "")
    if not carried:
        if priority == FRONT:
            return "owner", ""
        if environment.get(TAKE_FOCUS_ENV) == "1":
            return "take-focus", ""
    if not focus_guard.supported(platform):
        return ("smoke", "") if carried else ("other-os", "")
    if not (carried and environment.get(TAKE_FOCUS_ENV) == "1"):  # ARC-DEV-4498: a Godot without the entitlement drops the guard
        binary = focus_guard.godot_binary(command, environment)
        if binary is not None:
            found, why = (entitled or _entitled)(binary)
            if found is False:
                return "none", why
    if carried:
        return "smoke", ""
    if f"{focus_guard.INSERT}=" in text:
        return "replaced", f"the command sets {focus_guard.INSERT} itself, so the focus guard is not loaded"
    path, why = (library or guard_library)()
    if path is None:
        return "none", why
    previous = environment.get(focus_guard.INSERT)
    environment[focus_guard.INSERT] = f"{path}:{previous}" if previous else str(path)
    if _system_program(command[0] if command else ""):
        return "sip", (f"{command[0]} is a system program: dyld drops {focus_guard.INSERT} when it starts one, so the guard "
                       "reaches a Godot below it only if the command sets it again (env X=... godot)")
    return "queue", ""


# ARC-DEV-7082: a run through the queue never opens in full screen: the client reads this mark (Arcanum.Presentation/ViewerFullscreen.cs) and
# stays in its window of 1280 x 800. Unlike DYLD_INSERT_LIBRARIES it passes through a shell script.
WINDOWED_ENV = "ARCANUM_WINDOWED_RUN"


def mark_windowed(environment: dict[str, str], priority: int, fullscreen: bool) -> None:
    """Set the mark for an agent's run; the owner's own launches (priority FRONT) and `run --fullscreen` go without it."""
    if fullscreen or priority == FRONT:
        environment.pop(WINDOWED_ENV, None)
    else:
        environment[WINDOWED_ENV] = "1"


def dropped_guard(kind: str, command: Sequence[str], environment: dict[str, str], *, platform: str = sys.platform) -> str | None:
    """ARC-DEV-7082: why `./arcanum run` refuses this window run: its command is a system program, which drops the focus guard. None when it may
    start: it carries its own library, may take the focus, or is no window run (a solo run through a script may open no window; it is listed)."""
    if kind != "window" or not focus_guard.supported(platform) or environment.get(TAKE_FOCUS_ENV) == "1" \
            or f"{focus_guard.INSERT}=" in " ".join(command) or not _system_program(command[0] if command else ""):
        return None
    return (f"{command[0]} drops the focus guard, so its window would take the owner's keyboard; make Godot, the packaged game or a script of a "
            "non-system python the command, with variables set before ./arcanum run (--allow-unguarded starts it as it is)")


SIP_FOLDERS = ("/bin/", "/sbin/", "/usr/bin/", "/usr/sbin/", "/System/")


def _system_program(name: str) -> bool:
    """A program of a folder System Integrity Protection guards (bash, sh, env, the system python): dyld removes the
    DYLD_* variables from its environment, so a guard set for it never reaches what it starts."""
    path = shutil.which(name) or name
    if path.startswith(SIP_FOLDERS):
        return True
    try:  # a script whose `#!` line names a system interpreter (/bin/bash, /usr/bin/env) is run through it
        with open(path, "rb") as handle:
            first = handle.readline(200)
    except OSError:
        return False
    return first.startswith(b"#!") and first[2:].decode("utf-8", "replace").strip().startswith(SIP_FOLDERS)


def entry_guard(entry: dict[str, Any]) -> str | None:
    """The guard state of a history entry: the field, or for an entry from before ARC-DEV-4491 what its command shows
    (unrecorded: not known to be guarded)."""
    if entry.get("kind") not in ("window", "solo"):
        return None
    if isinstance(entry.get("focusGuard"), str):
        return entry["focusGuard"]
    text = str(entry.get("command", ""))
    if f"{focus_guard.INSERT}=" in text and focus_guard.LIBRARY in text:
        return "smoke"
    return "owner" if str(entry.get("label", "")).startswith("owner ") else "unrecorded"


def unguarded_report(day: str | None = None) -> list[str]:
    """Lines for ./arcanum queue --unguarded [YYYY-MM-DD]: the window and solo runs of a day (default today) that were not
    guarded, by checkout and command, after the count of every state."""
    day = day or datetime.now().strftime("%Y-%m-%d")
    try:
        lines = (_open_folder() / "history.jsonl").read_text(errors="replace").splitlines()
    except FileNotFoundError:
        return ["no finished runs yet"]
    counts: dict[str, int] = {}
    found: dict[tuple[str, str, str], int] = {}
    for line in lines:
        try:
            entry = json.loads(line)
        except ValueError:
            continue
        state = entry_guard(entry) if isinstance(entry, dict) else None
        stamp = entry.get("startedAt") if isinstance(entry, dict) else None
        if state is None or not isinstance(stamp, (int, float)) or datetime.fromtimestamp(stamp).strftime("%Y-%m-%d") != day:
            continue
        counts[state] = counts.get(state, 0) + 1
        if state in (*UNGUARDED_STATES, "unrecorded"):
            key = (Path(str(entry.get("cwd", ""))).name or "?", state, str(entry.get("command", ""))[:110])
            found[key] = found.get(key, 0) + 1
    if not counts:
        return [f"{day}: no window or solo run"]
    out = [f"{day}: {sum(counts.values())} window/solo runs: " + ", ".join(f"{name} {counts[name]}" for name in sorted(counts))]
    bad = sum(found.values())
    out.append(f"unguarded: {bad}" + ("" if bad else " (none)"))
    out.extend(f"  {count}x {checkout} [{state}] {command}" for (checkout, state, command), count in sorted(found.items(), key=lambda item: -item[1]))
    return out


def own_temporary(kind: str, environment: dict[str, str]) -> Path | None:
    """ARC-DEV-6415: a `dotnet` run's own temporary folder, set in `environment`; the caller removes it when the command has ended. The .NET SDK
    leaves two empty folders there for each build and test. None for the other kinds, inside a run that has one, and when it cannot be made."""
    if kind != "dotnet" or temp_folders.PATTERNS[temp_folders.RUN].fullmatch(Path(environment.get("TMPDIR", "")).name):
        return None
    try:
        path = temp_folders.make(temp_folders.RUN)
    except OSError as error:
        say(f"note: no temporary folder of the run's own: {error}")
        return None
    temp_folders.isolate(environment, path)
    return path


def shutdown_build_servers(environment: dict[str, str], live: Sequence[dict[str, Any]], own_seq: int,
                           call: Callable[..., Any] = subprocess.run) -> str | None:
    """ARC-DEV-300: `dotnet build-server shutdown` with the pinned SDK of `environment` (never the first `dotnet` on the
    owner's PATH, which may be Homebrew's other SDK and fails against global.json), run from this repository's folder.
    It runs only when no other dotnet run holds a place, so it never stops the servers of a run in progress. Returns a
    note for the log when it did not succeed or was skipped for a missing SDK, else None. Never raises."""
    if environment.get(SHUTDOWN_ENV) == "0" or any(ticket["kind"] == "dotnet" and ticket["seq"] != own_seq for ticket in live):
        return None
    sdk = pinned_sdk(environment)
    dotnet = sdk / "dotnet"
    if not os.access(dotnet, os.X_OK):
        return f"build servers not shut down: no pinned SDK at {dotnet}"
    try:
        result = call([str(dotnet), "build-server", "shutdown"], env=environment, cwd=Path(__file__).resolve().parents[2],
                      stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True,
                      timeout=SHUTDOWN_SECONDS)
    except (OSError, subprocess.SubprocessError) as error:
        return f"build servers not shut down: {error}"
    if result.returncode != 0:
        first = (result.stderr or "").strip().splitlines()[:1]
        return f"build servers not shut down: exit {result.returncode} {first[0] if first else ''}".rstrip()
    return None


GUARDED_STATES = ("queue", "smoke")  # the guard is in the process (ARC-DEV-4491)


def solo_guard_note(kind: str, guard: str | None, command: Sequence[str] = ()) -> str:
    """ARC-DEV-4504: the line of a guarded solo run of a game window (the executable is a Godot or the packaged game, not
    headless), empty for any other. Observed: guarded fps stayed at 120-180 against 340-390 for the same run with the focus, so
    guarded fps and frame times are not comparable with a `--take-focus` run's (the cause was not isolated)."""
    if kind != "solo" or guard not in GUARDED_STATES:
        return ""
    name = Path(command[0]).name if command else ""  # the executable itself, as the guard's own process-name test
    if not name.startswith(("Godot", "Arcanum Steamwoven")) or "--headless" in command:
        return ""
    return ("focus guard loaded: guarded fps and frame times were not comparable with a --take-focus run's (120-180 against "
            "340-390 fps); --take-focus measures the foreground window but takes the focus for the run "
            "(docs/workflow/toolchain.md#solo-runs-arc-dev-3443)")


def memory_note(strict: bool, read: Callable[[], memory_state.MemoryState]) -> tuple[memory_state.MemoryState, list[str], bool]:
    """ARC-DEV-3681: the memory reading at the start of a solo run, the lines that say it (the state, then a warning
    when it is low) and whether `strict` refuses the run for it."""
    state = read()
    lines = [state.describe()]
    warning = state.warning()
    if warning is not None:
        lines.append(f"warning: {warning}")
    refused = strict and state.low
    if refused:
        lines.append(f"refused: --strict-memory, the command was not started (exit {LOW_MEMORY_EXIT})")
    return state, lines, refused


def run(kind: str, command: Sequence[str], *, label: str = "", timeout: float | None = None, priority: int = NORMAL,
        hold: Callable[[], None] | None = None, sleep: Callable[[float], None] = time.sleep, quiet: bool = False,
        start: start_check.StartCheck | None = None, log_sink: Callable[[Path], None] | None = None,
        estimate: float | None = None, strict_memory: bool = False,
        read_memory: Callable[[], memory_state.MemoryState] = memory_state.read,
        watch_sleep: Callable[[], sleep_state.Watch] | None = None, pair: str | None = None,
        fullscreen: bool = False, refuse_unguarded: bool = False) -> int:
    """Wait for this run's turn, run the command, give the place to the next run. Returns the command's exit code,
    TIMEOUT_EXIT when it ran out of time, or 128+N when this wrapper was stopped by signal N. `hold`, called after the
    command succeeded, keeps the place while something the command left running is still open (the detached viewer).
    `quiet` (ARC-DEV-037) writes the command's output to a log file and prints only PASS or FAIL with the first error
    (run_log.summary) on stdout; a nested run ignores it, its output goes wherever its parent's goes. `start`
    (ARC-DEV-059) watches a quiet run's log for its start line and stops a run that did not start (FAILED_START_EXIT);
    a nested or --verbose run is not checked. `log_sink` is told a quiet run's log file (ARC-DEV-063: the smoke runner
    reads its stages' PASS lines there). `estimate` (ARC-DEV-390) is the seconds the command is expected to take, for the
    queue order (the kind's default when None): a short run is not queued behind a long one that arrived a little
    before it. A `solo` run (ARC-DEV-3681) says the memory state when it starts, in its log and on its PASS/FAIL line,
    and warns when it is low; `strict_memory` then refuses it (LOW_MEMORY_EXIT). A run that overlapped system sleep or
    dark wake says so (ARC-DEV-3777, sleep_state.Watch): on its own line, on the PASS/FAIL line, in a quiet run's log
    and in the history; its exit code is unchanged. Runs with the same `pair` (the two steps one `./arcanum smoke pr` runs at
    once, ARC-DEV-5512) may share their checkout; the one queued while another of them lives is a second step (_second_blocker).
    The command gets the mark that keeps the game in a window unless `fullscreen`; `refuse_unguarded` (`./arcanum run`) refuses a window
    run whose command drops the focus guard (UNGUARDED_EXIT, ARC-DEV-7082); the smokes carry their own guard and do not ask for it."""
    if kind not in KINDS:
        raise ValueError(f"kind must be one of {', '.join(KINDS)}")
    if not command:
        raise ValueError("give the command after --")
    if strict_memory and kind != "solo":
        raise ValueError("--strict-memory goes with --kind solo")
    minutes = DEFAULT_TIMEOUT_MINUTES[kind] if timeout is None else timeout
    if minutes < 0:
        raise ValueError("--timeout must be 0 (no limit) or a positive number of minutes")
    seconds = DEFAULT_ESTIMATE_SECONDS[kind] if estimate is None else estimate
    if not math.isfinite(seconds) or seconds < 0:
        raise ValueError("--estimate must be a finite number of seconds, 0 or more")
    seconds = min(seconds, MAX_ESTIMATE_SECONDS)
    if refuse_unguarded and (dropped := dropped_guard(kind, command, dict(os.environ))) is not None:
        say(f"refused: {dropped}")
        return UNGUARDED_EXIT
    if (missing := missing_sdk(command, dict(os.environ))) is not None:
        say(f"refused: {missing}")
        return MISSING_SDK_EXIT
    if nested(kind):
        say(f"nested ticket={os.environ[TICKET_ENV]} (runs inside its place)")
        if kind == "solo":
            _, lines, refused = memory_note(strict_memory, read_memory)
            for line in lines:
                say(line)
            if refused:
                return LOW_MEMORY_EXIT
        environment = dict(os.environ)  # the parent's ticket, kind and window mark stay
        if fullscreen:
            mark_windowed(environment, priority, fullscreen)
        put_sdk_first(environment)  # ARC-DEV-3775: the parent may belong to a checkout that pins another major version
        temporary = own_temporary(kind, environment)
        try:
            code = subprocess.call(list(command), env=environment)
        finally:
            if temporary is not None:
                shutil.rmtree(temporary, ignore_errors=True)
        if code == 0 and hold is not None:
            hold()
        return code
    # ARC-DEV-3762: the handlers are in place before the ticket is visible. Until it is, the wrapper holds nothing and a
    # stop ends it at once; from then on a stop is only recorded, and the try below turns it into the history entry,
    # exit 128+N and the removed ticket.
    child: subprocess.Popen[bytes] | None = None
    over = False  # the command ended by itself, or its supervision already stopped its group
    stopped: list[int] = []
    critical = [True]  # while starting or stopping the command a signal is only recorded, never raised

    def stop(number: int, _frame: object) -> None:
        stopped.append(number)  # the command is signalled by _stop_group only, after the stop is in the ticket
        if not critical[0]:
            critical[0] = True  # a second signal must not interrupt the way to that stop
            raise KeyboardInterrupt

    def mark() -> None:
        _record_stop(fd, ticket)

    def ticket_is_visible() -> None:
        critical[0] = True

    previous = {number: signal.signal(number, stop) for number in STOP_SIGNALS}

    def restore() -> None:
        for number, handler in previous.items():
            signal.signal(number, signal.SIG_DFL if handler is None else handler)

    try:
        critical[0] = False  # the ticket does not exist yet: a stop ends the wrapper at once
        if stopped:  # one that was only recorded while the handlers were installed
            raise KeyboardInterrupt
        fd, path, ticket = _enqueue(kind, label, command, priority, minutes, seconds, ticket_is_visible, pair)
    except KeyboardInterrupt:  # a stop before the ticket existed: nothing to give up
        _release_queue_lock()
        restore()
        return 128 + (stopped[0] if stopped else signal.SIGINT)
    except BaseException:
        restore()
        if stopped:
            return 128 + stopped[0]
        raise
    log = None
    reason: list[str] = []
    exit_code = 1
    environment: dict[str, str] = {}
    temporary: Path | None = None  # ARC-DEV-6415: a dotnet run's own temporary folder
    guard: str | None = None  # ARC-DEV-4491: how the focus guard was loaded (window and solo runs)
    memory: memory_state.MemoryState | None = None
    refused = False
    watch: sleep_state.Watch | None = None
    slept: str | None = None
    try:
        menubar.ensure_running()  # (never raises) ARC-DEV-1344: the menu-bar view of the queue starts with the first run it shows
        if quiet:
            log = open_log(ticket["seq"], kind)
            say(f"log ticket={ticket['seq']} {log}")
            if log_sink is not None:
                log_sink(log)
        critical[0] = False
        if stopped:  # a stop that was only recorded until now
            raise KeyboardInterrupt
        _wait_turn(fd, ticket, sleep, priority)
        waited = ticket["startedAt"] - ticket["enqueuedAt"]
        say(f"start ticket={ticket['seq']} kind={kind} waited={waited:.0f}s")
        environment = command_environment(kind, ticket["seq"])
        mark_windowed(environment, priority, fullscreen)
        notes: list[str] = []
        guard, guard_note = apply_focus_guard(kind, command, priority, environment)  # ARC-DEV-4491
        if guard in UNGUARDED_STATES:
            say(f"ticket={ticket['seq']} focus guard NOT loaded ({guard}): {guard_note}; this window may take the focus")
        if kind == "solo":  # ARC-DEV-3681: read at the start of the run, not when it was queued
            memory, notes, refused = memory_note(strict_memory, read_memory)
            for line in notes:
                say(f"ticket={ticket['seq']} {line}")
            if not refused and (guard_line := solo_guard_note(kind, guard, command)):  # ARC-DEV-4504
                say(f"ticket={ticket['seq']} {guard_line}")
        # Godot kinds hand the ticket's lock to the command, so a run whose wrapper was killed keeps its place while
        # its command still runs (until its limit, see _expired); dotnet runs do not (their build servers would
        # inherit it).
        critical[0] = True
        output = None
        if log is not None:
            # O_APPEND: a writer the command left behind (a dotnet build server) cannot overwrite what is appended after it
            output = os.open(log, os.O_WRONLY | os.O_CREAT | os.O_TRUNC | os.O_APPEND | os.O_NOFOLLOW, 0o600)
        try:  # the child keeps its own copy of the descriptor, and writes after the lines written here
            if output is not None and notes:
                os.write(output, "".join(f"ARCANUM_QUEUE ticket={ticket['seq']} {line}\n" for line in notes).encode())
            if not refused:
                if watch_sleep is not None or os.environ.get(SLEEP_WATCH_ENV) != "0":
                    watch = _start_watch(watch_sleep or sleep_state.Watch, ticket["seq"])
                streams: dict[str, Any] = {} if output is None else {
                    "stdin": subprocess.DEVNULL, "stdout": output, "stderr": subprocess.STDOUT}
                child_environment = dict(environment)  # the shutdown of the build servers comes after the folder is gone
                temporary = own_temporary(kind, child_environment)
                child = subprocess.Popen(list(command), env=child_environment, start_new_session=True,
                                         pass_fds=(fd,) if kind in HOLD_KINDS else (), **streams)
        finally:
            if output is not None:
                os.close(output)
        if child is not None:  # still only recording signals: one raised inside the lock could leave it held for ever
            with _QueueLock():
                ticket["childPid"], ticket["childStart"] = child.pid, _process_start(child.pid)
                _write(fd, ticket)
        critical[0] = False
        if stopped:
            raise KeyboardInterrupt
        if child is None:
            exit_code = LOW_MEMORY_EXIT
        else:
            exit_code = _supervise(child, minutes, ticket["seq"], start if log is not None else None, log, reason, sleep, mark)
            _end_left_behind(child, ticket["seq"], mark)
            over = True
        if exit_code == 0 and hold is not None:
            hold()
        if exit_code == TIMEOUT_EXIT:
            say(f"timeout ticket={ticket['seq']} after {minutes:g} min; stopped its process group")
    except KeyboardInterrupt:
        critical[0] = True
        _release_queue_lock()  # ARC-DEV-3824: if the interrupt left it open, not held while the stop and the end go on
        reason.clear()  # a stopped wrapper's exit is the signal's, not a start check's
        if child is not None and not over:  # whether or not the command itself has ended on the signal already
            _stop_group(child, mark)
        exit_code = 128 + (stopped[0] if stopped else signal.SIGINT)
    except Exception:
        if not stopped:
            raise
        exit_code = 128 + stopped[0]  # a call that failed after a stop was recorded: the stop is the result
        if child is not None and not over:
            _stop_group(child, mark)
    finally:
        critical[0] = True
        # ARC-DEV-4079: before the place is given up, a group whose owner in this run ended without stopping it
        while _end_orphans(ticket["seq"], time.time()):
            time.sleep(GROUP_POLL_SECONDS)
        if temporary is not None:
            shutil.rmtree(temporary, ignore_errors=True)
        if watch is not None:  # while a stop is still only recorded: a slept run reads the power log, which takes seconds
            slept = _judge_sleep(watch, ticket, log)
        if stopped:  # ARC-DEV-3767: also one that was only recorded while this run was ending: the caller's chain stops
            exit_code = 128 + stopped[0]
        ended = time.time()
        if ticket.get("startedAt"):
            ran = ended - ticket["startedAt"]
            say(f"end ticket={ticket['seq']} exit={exit_code} ran={ran:.0f}s")
        entry = {"seq": ticket["seq"], "kind": kind, "label": ticket["label"], "cwd": ticket["cwd"],
                 "command": ticket["command"], "estimateSeconds": ticket["estimateSeconds"], "enqueuedAt": ticket["enqueuedAt"],
                 # a refused run's command never started, nor one of a solo run stopped before it (ARC-DEV-3701)
                 "startedAt": None if kind == "solo" and child is None else ticket.get("startedAt"),
                 "endedAt": ended, "exit": exit_code}
        if goes_first(ticket):  # ARC-DEV-6113: it went before the runs of the checkouts that were not merging
            entry["mergeTurn"] = True
        if entry["startedAt"] and kind in HOLD_KINDS:  # ARC-DEV-400: what a red run is compared by, per lane
            if ticket.get("second"):
                entry["second"] = True
            entry.update({"lane": ticket.get("nature") or ticket.get("lane", kind), "peersStart": ticket.get("peers"),
                          "peersEnd": _peers_now(ticket["seq"]), "loadStart": ticket.get("loadStart"), "loadEnd": _load()})
        if guard is not None:
            entry["focusGuard"] = guard
        if memory is not None:
            entry["memory"] = memory.describe()
        if slept is not None:
            entry["sleep"] = slept
        try:
            _history(entry)
            if log is not None:
                run_log.touch_log(log)  # while the ticket still protects it (ARC-DEV-3818)
            try:
                path.unlink()
            except FileNotFoundError:
                pass
            os.close(fd)
        finally:
            restore()  # last, and whatever went wrong above: until here a stop is only recorded
        if stopped:
            exit_code = 128 + stopped[0]
    if log is not None and ticket.get("startedAt"):
        lines = run_log.summary(log, exit_code, ended - ticket["startedAt"])
        if memory is not None:  # ARC-DEV-3681: the PASS/FAIL line says what the timings were measured with
            lines[0] += f" {memory.describe()}"
        if reason:  # ARC-DEV-059: why the start check failed the run, right under the FAIL line
            lines.insert(1, f"start check: {reason[0]}")
        _mark_slept(lines, slept)
        print("\n".join(lines), flush=True)
        if kind in HOLD_KINDS and child is not None:
            # ARC-DEV-2997: the place is free and the result printed, so this wait holds up no run and hides no result; a
            # Ctrl-C in it goes on to the caller, whose next step must not start
            report = _keep_crash_report(log, child.pid, exit_code, ticket["startedAt"], ended)
            if report is not None:
                print(report, flush=True)
    if kind == "dotnet" and ticket.get("startedAt"):
        # ARC-DEV-300: after the result is printed, so a slow shutdown delays nothing the caller reads; whatever goes
        # wrong here is a note, never a change of the command's exit code.
        try:
            with _QueueLock():
                live = [item for _, item in tickets()]
            note = shutdown_build_servers(environment or command_environment(kind, ticket["seq"]), live, ticket["seq"])
        except Exception as error:  # noqa: BLE001 - a cleanup step must not mask the run's result
            note = f"build servers not shut down: {error}"
        except KeyboardInterrupt:
            _release_queue_lock()  # ARC-DEV-3824: this run takes the lock no more, and its caller may live on
            note = "build server shutdown interrupted"
        if note:
            say(f"note: {note}")
    return exit_code


def _keep_crash_report(log: Path, child: int, exit_code: int, started: float, ended: float) -> str | None:
    """crash_report.keep, whose failure is a note and never changes the run's result."""
    try:
        return crash_report.keep(log, child, exit_code, started, ended)
    except Exception as error:  # noqa: BLE001 - keeping evidence must not mask the run's result
        return f"note: crash report not kept: {error}"


def _start_watch(watch: Callable[[], sleep_state.Watch], seq: int) -> sleep_state.Watch | None:
    try:
        return watch()
    except Exception as error:  # noqa: BLE001 - watching for sleep must never stop a run
        say(f"note: ticket={seq} is not watched for sleep: {error}")
        return None


def _judge_sleep(watch: sleep_state.Watch, ticket: dict[str, Any], log: Path | None) -> str | None:
    """ARC-DEV-3777: the sleep warning of a run that just ended, said at once and appended to a quiet run's log (where the
    smoke runner reads it), else None. Never raises and never changes the run's exit code."""
    try:
        line = watch.finish(datetime.fromtimestamp(ticket["startedAt"]).astimezone(), datetime.now().astimezone())
        if line is None:
            return None
        marked = f"ARCANUM_QUEUE ticket={ticket['seq']} {line}"
        say(f"ticket={ticket['seq']} {line}")
        if log is not None:
            with open(log, "a", encoding="utf-8") as handle:
                handle.write(f"\n{marked}\n")
        return line
    except Exception as error:  # noqa: BLE001
        say(f"note: ticket={ticket['seq']} whether it overlapped sleep is not known: {error}")
        return None


def _mark_slept(lines: list[str], slept: object) -> None:
    """The result lines of a run that overlapped sleep: a word on the PASS/FAIL line (a filtered output keeps it) and the
    warning under it."""
    if isinstance(slept, str):
        lines[0] += " WARNING-sleep"
        lines.insert(1, slept)


def wait_unlocked(path: Path) -> None:
    """Block until nobody holds the flock on path (the ordinary launcher's lock, which the viewer holds while open)."""
    try:
        fd = os.open(path, os.O_RDONLY | os.O_CLOEXEC | os.O_NOFOLLOW)
    except FileNotFoundError:
        return
    try:
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            say("holding the place while the viewer is open; close it to let the next run start")
            fcntl.flock(fd, fcntl.LOCK_EX)
        fcntl.flock(fd, fcntl.LOCK_UN)
    finally:
        os.close(fd)


def _signal_group(pid: int, number: int) -> None:
    """ARC-DEV-2280: signal only a process group that `pid` itself leads (every queue command starts with
    `start_new_session`, so its group id is its pid). A pid that is not a leader (a reused pid, or anything started
    outside the queue such as the game opened by `open`) or the queue's own group is never signalled."""
    if not isinstance(pid, int) or pid <= 1:
        return
    try:
        if os.getpgid(pid) != pid or pid == os.getpgrp():
            return
        os.killpg(pid, number)
    except (ProcessLookupError, PermissionError):
        pass


def _group_ended(child: subprocess.Popen[bytes], seconds: float) -> bool:
    """Wait up to `seconds` for the command and every other member of its process group to end."""
    deadline = time.monotonic() + seconds
    while True:
        if child.poll() is not None and not _signal_started_group(child.pid, 0):
            return True
        if time.monotonic() >= deadline:
            return False
        time.sleep(GROUP_POLL_SECONDS)


def _record_stop(fd: int, ticket: dict[str, Any]) -> None:
    """Say in the ticket that a stop of the command's group began, before its first signal: a wrapper killed during the
    stop leaves it to the next waiter to finish (`_expired`, ARC-DEV-3783). The command's pid is already in it."""
    ticket["stopping"] = True
    ticket.setdefault("stopAt", time.time())
    try:
        with _QueueLock():
            _write(fd, ticket)
    except OSError as error:  # the stop goes on
        say(f"note: the stop was not saved in the ticket: {error}")


def _stop_group(child: subprocess.Popen[bytes], mark: Callable[[], None] = lambda: None) -> None:
    """End the command's whole process group before its place is given up: SIGTERM, then SIGKILL for whatever is left
    after the grace, also when the command itself ended on SIGTERM (ARC-DEV-3767). A process that must outlive its run
    starts in a session of its own, as the launcher's detached viewer does. `mark` saves that the stop began."""
    mark()
    _signal_started_group(child.pid, signal.SIGTERM)
    if _group_ended(child, KILL_GRACE_SECONDS):
        return
    _signal_started_group(child.pid, signal.SIGKILL)
    child.wait()
    if not _group_ended(child, KILLED_WAIT_SECONDS):
        say(f"note: a member of process group {child.pid} is still there after SIGKILL")


def _end_left_behind(child: subprocess.Popen[bytes], seq: int, mark: Callable[[], None] = lambda: None) -> None:
    """ARC-DEV-3774: a command that ended by itself, above all one that died by a signal, may leave members of its group
    (MSBuild worker nodes, which join their build's group). They are stopped before the place is given up. Only the
    group this run started is signalled, so no other run's processes are."""
    if _group_ended(child, LINGER_SECONDS):
        return
    say(f"note: ticket={seq} stopping what the command left in its process group {child.pid}")
    _stop_group(child, mark)


def _await_end(child: subprocess.Popen[bytes], seconds: float | None) -> int:
    """`child.wait(seconds)` without CPython's pause after a KeyboardInterrupt (0.25 s of waiting for the child before
    it is raised), in which a wrapper then killed had neither recorded its stop nor signalled the command (ARC-DEV-3783)."""
    deadline = None if seconds is None else time.monotonic() + seconds
    while child.poll() is None:
        if deadline is not None and time.monotonic() >= deadline:
            raise subprocess.TimeoutExpired(child.args, seconds)
        time.sleep(GROUP_POLL_SECONDS)
    return child.returncode


def _supervise(child: subprocess.Popen[bytes], minutes: float, seq: int = 0, check: start_check.StartCheck | None = None,
               log: Path | None = None, reason: list[str] | None = None,
               sleep: Callable[[float], None] = time.sleep, mark: Callable[[], None] = lambda: None) -> int:
    began = time.monotonic()
    if check is not None and log is not None:
        code = _watch_start(child, minutes, seq, check, log, began, reason if reason is not None else [], sleep, mark)
        if code is not None:
            return code
    try:
        return _await_end(child, None if minutes <= 0 else max(0.0, minutes * 60 - (time.monotonic() - began)))
    except subprocess.TimeoutExpired:
        _stop_group(child, mark)
        return TIMEOUT_EXIT


def _watch_start(child: subprocess.Popen[bytes], minutes: float, seq: int, check: start_check.StartCheck, log: Path,
                 began: float, reason: list[str], sleep: Callable[[float], None],
                 mark: Callable[[], None] = lambda: None) -> int | None:
    """ARC-DEV-059: read the log as it fills until the start line. None once the command started or ended with 0
    (the caller collects its end); otherwise the exit code: the command's own when it ended non-zero before its start
    line, FAILED_START_EXIT when it was stopped, TIMEOUT_EXIT when its limit came first. A start line within the grace
    after a start failure line still counts as a start (the failure line was a harmless early line)."""
    limit = minutes * 60 if minutes > 0 else None
    offset, partial, failed_at, failure = 0, b"", None, ""
    while True:
        ended = child.poll() is not None  # before the read: everything an ended command printed is then in the file
        try:
            with open(log, "rb") as handle:
                handle.seek(offset)
                data = handle.read()
        except FileNotFoundError:
            data = b""
        offset += len(data)
        chunk = (partial + data).replace(b"\r", b"\n")  # a progress line rewritten with \r is a line too
        complete, _, partial = chunk.rpartition(b"\n")
        if ended or len(partial) > start_check.MAX_PARTIAL:  # the last line without \n, or one that never ends
            complete, partial = chunk, b""
        for line in complete.decode(errors="replace").splitlines():
            found = start_check.scan(check, [line])
            if found is not None and found[0] == "started":
                say(f"started ticket={seq} after={time.monotonic() - began:.0f}s line={start_check.cut(line)}")
                return None
            if found is not None and failed_at is None:
                failed_at, failure = time.monotonic(), start_check.cut(line)
                say(f"start-failed ticket={seq} line={failure}")
        now = time.monotonic()
        if ended:
            code = child.returncode
            if code == 0 and failed_at is None and not check.expected:
                say(f"note: ticket={seq} ended with 0 before a start line; its mode was not checked")
                return None
            reason.append(f"the command did not start: {failure}" if failed_at is not None else
                          f"the command ended before a start line ({check.describe()}); {start_check.REMEDY}")
            say(f"start-failed ticket={seq} {reason[0]}")
            return code if code != 0 else start_check.FAILED_START_EXIT
        if limit is not None and now - began >= limit:
            _stop_group(child, mark)
            return TIMEOUT_EXIT
        if failed_at is not None and now - failed_at >= start_check.GRACE_SECONDS:
            say(f"start-failed ticket={seq} stopped its process group")
            _stop_group(child, mark)
            reason.append(f"the command did not start: {failure}; stopped it")
            return start_check.FAILED_START_EXIT
        if failed_at is None and now - began >= check.seconds:
            say(f"start-failed ticket={seq} no start line within {check.seconds:g}s; stopped its process group")
            _stop_group(child, mark)
            reason.append(f"no start line within {check.seconds:g}s ({check.describe()}); stopped it; "
                          f"{start_check.REMEDY}")
            return start_check.FAILED_START_EXIT
        sleep(POLL_SECONDS)


def _age(seconds: float) -> str:
    seconds = max(0, int(seconds))
    return f"{seconds // 60}m{seconds % 60:02d}s"


def status(history: int = 0) -> list[str]:
    """Lines for ./arcanum queue: the runs holding a place, then the waiters in order; or the last finished runs."""
    if history:
        try:
            lines = (_open_folder() / "history.jsonl").read_text().splitlines()[-history:]
        except FileNotFoundError:
            return ["no finished runs yet"]
        result = []
        for line in lines:
            try:
                entry = json.loads(line)
            except ValueError:
                continue
            started, enq, end = entry.get("startedAt"), entry.get("enqueuedAt", 0), entry.get("endedAt", 0)
            waited = _age((started or end) - enq)
            ran = _age(end - started) if started else "-"
            stamp = time.strftime("%m-%d %H:%M", time.localtime(enq))
            result.append(f"{stamp} #{entry.get('seq')} {entry.get('kind')} waited={waited} ran={ran} exit={entry.get('exit')} "
                          f"{Path(entry.get('cwd', '?')).name}{' merge-turn' if entry.get('mergeTurn') else ''} \"{entry.get('label', '')}\"")
        return result
    with _QueueLock():
        live = [item for _, item in tickets()]
        holder = turn_holder()
    now = time.time()
    pause = next((ticket for ticket in live if ticket.get("paused")), None)
    playing = next((ticket for ticket in live if is_playing(ticket, now)), None)
    # the pause and the playing mode are tickets for the queue, not runs to list
    live = [ticket for ticket in live if not ticket.get("paused") and not ticket.get("playing")]
    result = []
    if playing is not None:  # ARC-DEV-2272
        result.append(f"PLAYING: the owner is playing, no window or solo run starts ({playing_text(playing, now)}); "
                      f"headless, quick and dotnet runs go on; {playing_hint(playing)}")
    if pause is not None:
        state = pause_state() or {}
        since = state.get("since")
        result.append("PAUSED: no waiting run starts" + (f" (for {_age(now - since)})" if isinstance(since, (int, float)) else "")
                      + "; running runs finish; ./arcanum queue --resume")
    if not live:
        return [*result, "queue empty"]
    for ticket in live:
        if ticket.get("startedAt"):
            result.append(f"running {_describe(ticket, holder)} for {_age(now - ticket['startedAt'])} pid={ticket.get('childPid')}")
    for ticket in live:
        if not ticket.get("startedAt"):
            waiting_for = blocker(ticket, [*live, *([pause] if pause is not None else []), *([playing] if playing is not None else [])])
            behind = ("" if waiting_for is None else " (paused)" if waiting_for.get("paused")
                      else " (owner playing)" if waiting_for.get("playing") else f" behind #{waiting_for['seq']}")
            result.append(f"waiting {_describe(ticket, holder)} for {_age(now - ticket['enqueuedAt'])}" + (behind or " (starting)"))
    return result


WAIT_POLL_SECONDS = 1.0  # a waiter only reads the ticket files (libproc, no process spawned: ARC-DEV-1401), so a second is cheap
WAIT_TIMEOUT_EXIT = 123  # ./arcanum queue --wait gave up waiting: the run is not stopped
WAIT_UNKNOWN_EXIT = 122  # ./arcanum queue --wait RUN_ID: no such run (not live, not in the history); a run's own 122/123 looks the same


def history_entry(seq: int) -> dict[str, Any] | None:
    """The history line of finished ticket seq, None when there is none (never run here, or cut from the history)."""
    try:
        lines = (_open_folder() / "history.jsonl").read_text(errors="replace").splitlines()
    except FileNotFoundError:
        return None
    for line in reversed(lines):
        try:
            entry = json.loads(line)
        except ValueError:
            continue
        if isinstance(entry, dict) and entry.get("seq") == seq:
            return entry
    return None


def _wait_lines(seq: int, entry: dict[str, Any]) -> list[str]:
    """The quiet-style result of a finished run: run_log.summary of its log (PASS/FAIL, first error), else one line."""
    code = entry.get("exit")
    code = code if isinstance(code, int) and not isinstance(code, bool) else 1
    started, ended = entry.get("startedAt"), entry.get("endedAt")
    ran = ended - started if isinstance(started, (int, float)) and isinstance(ended, (int, float)) else None
    logs = sorted(run_log.folder().glob(f"run-{seq:012d}-*.log"))
    if logs:
        lines = run_log.summary(logs[-1], code, ran)
    else:
        timing = f" ran={ran:.0f}s" if ran is not None else ""
        lines = [f"{'PASS' if code == 0 else 'FAIL'} exit={code}{timing} (no log: a --verbose run or the log was removed)"]
    if isinstance(entry.get("memory"), str):  # ARC-DEV-3681: a solo run's PASS/FAIL line keeps its memory state
        lines[0] += f" {entry['memory']}"
    lines[0] += f" ticket={seq} kind={entry.get('kind')} label=\"{entry.get('label', '')}\""
    _mark_slept(lines, entry.get("sleep"))
    return lines


def wait(seq: int | None = None, minutes: float = 0.0, *, sleep: Callable[[float], None] = time.sleep,
         clock: Callable[[], float] = time.monotonic) -> int:
    """ARC-DEV-1983: block until run `seq` (the ticket number `./arcanum queue` and the `ARCANUM_QUEUE log ticket=N`
    line show) has ended and return its exit code, printing its quiet-style result; seq None: until no run holds a place
    or waits (the pause is not a run). `minutes` > 0 limits the waiting: WAIT_TIMEOUT_EXIT, the run keeps going.
    WAIT_UNKNOWN_EXIT when the run is neither live nor in the history. The waiter holds no place, starts or stops no run of its own and spawns nothing; like every reader of the
    queue it drops dead tickets. Refused inside a queued run (a deadlock with the runs behind it)."""
    if os.environ.get(TICKET_ENV, "").isdigit():  # a run holds its place while it waits, so the runs behind it would wait for it
        raise ValueError("this command runs inside a queued run's place: waiting for the queue from there can deadlock "
                         "(the runs behind it wait for it); wait from outside the run")
    started = clock()
    last: Any = None
    while True:
        with _QueueLock():
            live = [item for _, item in tickets() if not item.get("paused") and not item.get("playing")]
        if seq is None:
            others = live
            if not others:
                print("queue empty", flush=True)
                return 0
            state: Any = (len(others), sum(1 for item in others if item.get("startedAt")))
            note = f"{state[1]} running, {len(others) - state[1]} waiting"
        else:
            mine = next((item for item in live if item["seq"] == seq), None)
            if mine is None:
                entry = history_entry(seq)
                if entry is None:
                    print(f"FAIL unknown ticket={seq}: not running or waiting, and not in the history (wrapper killed, or "
                          f"a number that was never given)", flush=True)
                    return WAIT_UNKNOWN_EXIT
                print("\n".join(_wait_lines(seq, entry)), flush=True)
                code = entry.get("exit")
                return code if isinstance(code, int) and not isinstance(code, bool) else 1
            state = bool(mine.get("startedAt"))
            note = _describe(mine) + (" running" if state else " waiting")
        if state != last:
            say(f"waiting {note}")
            last = state
        if minutes > 0 and clock() - started >= minutes * 60:
            what = "the queue" if seq is None else f"ticket {seq}"
            print(f"TIMEOUT exit={WAIT_TIMEOUT_EXIT} waited={clock() - started:.0f}s: {what} is not finished ({note}); "
                  f"nothing was stopped", flush=True)
            return WAIT_TIMEOUT_EXIT
        sleep(WAIT_POLL_SECONDS)


def settings_line() -> str:
    """The caps in force, for ./arcanum queue (ARC-DEV-1353): the short lanes (the heavy lane and an export come on top)."""
    lanes, source = lanes_setting()
    limit = max_load()
    guard = f"load guard {limit:g} (now {_load()})" if limit else "load guard off"
    most = "1 Godot run at a time" if lanes <= 0 else f"up to {lanes} short + 1 heavy Godot run at once"
    steps = "two smoke steps of a checkout at once" if smoke_steps() == 2 else "one smoke step of a checkout at a time"
    return f"limits: short lanes {lanes} from {source} ({most}); {guard}; {steps}"


def is_red(exit_code: Any) -> bool:
    """A finished run is red when it ended with a non-zero exit that is not its wrapper being stopped on purpose."""
    return isinstance(exit_code, int) and not isinstance(exit_code, bool) and exit_code != 0 and exit_code not in STOPPED_EXITS


def lane_of_entry(entry: dict[str, Any]) -> str:
    """The lane a history entry of a Godot run (window, headless, export) ran in. An entry from before ARC-DEV-400 has none: it is put in the lane its kind and
    declared length would take now, so the red rate of the old single slot is the baseline of each lane."""
    lane = entry.get("lane")
    if isinstance(lane, str) and lane:
        return lane
    kind = entry.get("kind", "?")
    if kind in ("window", "headless"):
        estimate = entry.get("estimateSeconds")
        longer = isinstance(estimate, (int, float)) and not isinstance(estimate, bool) and estimate > HEAVY_SECONDS
        return HEAVY if longer else SHORT
    return EXPORT if kind == "export" else str(kind)


def lane_accounting(entries: Sequence[dict[str, Any]]) -> dict[str, dict[str, Any]]:
    """ARC-DEV-400: per lane, the runs that started, how many were red, and the same split by whether another Godot run was
    running beside it at its start (`peersStart` above 0; an entry with none recorded is `unknown`). A run that never
    started (stopped while queued) is not counted."""
    lanes: dict[str, dict[str, Any]] = {}
    for entry in entries:
        if not entry.get("startedAt") or entry.get("kind") not in GODOT_KINDS:  # dotnet and quick runs have no lane
            continue
        row = lanes.setdefault(lane_of_entry(entry), {"runs": 0, "red": 0, "stopped": 0, "alone": [0, 0],
                                                       "beside": [0, 0], "unknown": [0, 0], "reds": []})
        red = is_red(entry.get("exit"))
        row["runs"] += 1
        row["red"] += red
        row["stopped"] += entry.get("exit") in STOPPED_EXITS
        peers = entry.get("peersStart")
        bucket = row["unknown"] if not isinstance(peers, int) else row["beside"] if peers > 0 else row["alone"]
        bucket[0] += 1
        bucket[1] += red
        if red:
            row["reds"].append(entry)
    return lanes


def _percent(part: int, whole: int) -> str:
    return f"{100 * part / whole:.1f}%" if whole else "-"


def _load_text(entry: dict[str, Any]) -> str:
    start, end = entry.get("loadStart"), entry.get("loadEnd")
    return "load " + "/".join(f"{value:g}" if isinstance(value, (int, float)) else "?" for value in (start, end))


def lane_report(history: int = 0, recent: int = 8) -> list[str]:
    """Lines for ./arcanum queue --lanes: per lane the runs and red runs (alone and beside other Godot runs), then the
    latest red runs with the conditions they ran under: other Godot runs at the start and the end, the load average
    at the start and the end, and the run's number (its log is `run-<number>-*` in the logs folder)."""
    try:
        lines = (_open_folder() / "history.jsonl").read_text(errors="replace").splitlines()
    except FileNotFoundError:
        return ["no finished runs yet"]
    entries = []
    for line in lines[-history:] if history else lines:
        try:
            entry = json.loads(line)
        except ValueError:
            continue
        if isinstance(entry, dict) and entry.get("kind") in GODOT_KINDS:  # a dotnet or quick run has no lane
            entries.append(entry)
    lanes = lane_accounting(entries)
    if not lanes:
        return ["no finished runs yet"]
    result = [f"lanes over the last {len(entries)} Godot runs (red = a non-zero exit that is not a stop; runs from before ARC-DEV-400 "
              f"are put in the lane they would take now, with no peer count)",
              f"{'lane':<10}{'runs':>6}{'red':>5}{'rate':>8}   alone (red/runs)   beside others   unknown"]
    for name in sorted(lanes):
        row = lanes[name]
        result.append(f"{name:<10}{row['runs']:>6}{row['red']:>5}{_percent(row['red'], row['runs']):>8}"
                      f"   {row['alone'][1]}/{row['alone'][0]:<15} {row['beside'][1]}/{row['beside'][0]:<13} "
                      f"{row['unknown'][1]}/{row['unknown'][0]}")
    reds = sorted((item for row in lanes.values() for item in row["reds"]), key=lambda item: item.get("endedAt", 0))[-recent:]
    for entry in reds:
        stamp = time.strftime("%m-%d %H:%M", time.localtime(entry.get("enqueuedAt", 0)))
        peers = f"{entry.get('peersStart', '?')}/{entry.get('peersEnd', '?')}"
        result.append(f"red {stamp} #{entry.get('seq')} {lane_of_entry(entry)} exit={entry.get('exit')} peers {peers} "
                      f"{_load_text(entry)} {Path(entry.get('cwd', '?')).name} \"{entry.get('label', '')}\"")
    return result
