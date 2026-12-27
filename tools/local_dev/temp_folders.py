"""ARC-DEV-6400: the project's own entries in the user's temporary folder ($TMPDIR): made so that they go, and cleared when they stayed.

Who made what lay there on 2026-12-27 (252,000 entries):

- `arcanum_nofocus-<hex>`: clang, four empty folders per build of the focus guard (`focus_guard.build`, a universal library);
- `arc-steamwoven-kit-*`, `arc-dev-408-*` and the other `arc-*`: the smokes of the viewer, when it quit or was killed before its `finally`;
- `arcanum-smoke-*`: `./arcanum smoke`, which kept the settings folder of every failed run, and of one that was stopped;
- `arcanum-test-home-*`: `run_tests.py` and `own_home.use()`, stopped by a signal.
- folders named by six random characters (SDK 10) or a GUID (SDK 8): the .NET SDK, two empty ones for each `dotnet build` and `dotnet test`
  (ARC-DEV-6415). `isolate` gives such a command a folder of its run.

A folder made by `make` carries the process id of its maker. Python removes it at the end, also after SIGHUP, SIGINT and SIGTERM (`stoppable`);
after a SIGKILL the next `make` of the same kind removes it, since its maker is dead (RUN only after a day: its command may live on). `sweep` (`./arcanum tidy --temp`) clears the rest by exact
names (docs/workflow/local-data.md#our-entries-in-the-temporary-folder-arc-dev-6400).
"""
from __future__ import annotations

from collections import Counter
from collections.abc import Callable, Iterator
from concurrent.futures import ThreadPoolExecutor
import contextlib
import os
from pathlib import Path
import re
import shutil
import signal
import stat
import subprocess
import tempfile
import threading
import time

SMOKE, TEST_HOME, CLANG, RUN = "arcanum-smoke", "arcanum-test-home", "arcanum-clang", "arcanum-run"
KINDS = (SMOKE, TEST_HOME, CLANG, RUN)
IDLE_SECONDS = 24 * 3600.0
STOP_SIGNALS = (signal.SIGHUP, signal.SIGINT, signal.SIGTERM)
_PYTHON = r"[a-z0-9_]{8}"  # tempfile's random part
_DOTNET = r"[A-Za-z0-9]{6}"  # Directory.CreateTempSubdirectory's
# What the viewer's smokes and self-tests put before the random part until ARC-DEV-6400 (now all of it is in arcanum-viewer-automated-*).
VIEWER_PREFIXES = """
arc-dev-111 arc-dev-1398 arc-dev-308 arc-dev-317 arc-dev-321 arc-dev-362 arc-dev-367 arc-dev-408 arc-hd-layers arc-hd-selftest arc-hd-smoke arc-hd-world
arc-magic-051 arc-magic-1280 arc-movies-smoke arc-render-3002-selftest arc-render-3079-selftest arc-render-3095-selftest arc-render-3106-selftest
arc-render-5716 arc-render-5871 arc-script-3613 arc-script-3618 arc-script-3630 arc-sheet-tabs-kit arc-sheet-tabs-kit-lacking arc-ui-006-app
arc-ui-006-save arc-ui-006-selftest arc-ui-006-smoke arc-ui-006-store arc-ui-006-world arc-ui-010 arc-ui-011 arc-ui-012 arc-ui-013 arc-ui-014
arc-ui-014-smoke arc-ui-028 arc-ui-040-store arc-ui-089-selftest arc-ui-2865-selftest arc-ui-6180-selftest arc-world-011 arc-world-038 arc-world-5697
""".split()
CLANG_FILES = frozenset(f"arcanum_nofocus-{arch}.{end}" for arch in ("arm64", "x86_64") for end in ("o", "out"))  # what a killed clang leaves in its folder
# Kind -> the whole name; group `pid`, where there is one, is the process that made it.
PATTERNS: dict[str, re.Pattern[str]] = {
    "arcanum_nofocus": re.compile(r"arcanum_nofocus-[0-9a-f]{6}"),
    "arc-steamwoven-kit": re.compile(rf"arc-steamwoven-kit-(?:[A-Za-z0-9_.]+-)*{_DOTNET}"),
    "arc-* of the viewer's smokes": re.compile(rf"(?:{'|'.join(map(re.escape, VIEWER_PREFIXES))})-{_DOTNET}"),
    "arcanum-viewer-automated": re.compile(r"arcanum-viewer-automated-(?P<pid>\d+)-[0-9a-f]{32}"),
    SMOKE: re.compile(rf"arcanum-smoke-(?:(?P<pid>\d+)-)?{_PYTHON}"),
    TEST_HOME: re.compile(rf"arcanum-test-home-(?:(?P<pid>\d+)-)?{_PYTHON}"),
    CLANG: re.compile(rf"arcanum-clang-(?P<pid>\d+)-{_PYTHON}"),
    RUN: re.compile(rf"arcanum-run-(?P<pid>\d+)-{_PYTHON}"),
}


def alive(pid: int) -> bool:
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except (PermissionError, OverflowError):
        pass
    return True


def _own_folder(path: Path) -> bool:
    """A real folder of this user, no link."""
    try:
        info = os.lstat(path)
    except OSError:
        return False
    return stat.S_ISDIR(info.st_mode) and info.st_uid == os.getuid()


def _young(path: Path) -> bool:
    """Changed in the last day. The command of a killed `./arcanum run` lives on without it and still uses the folder of its run."""
    try:
        return time.time() - os.lstat(path).st_mtime < IDLE_SECONDS
    except OSError:
        return True


def clear_dead(kind: str, base: Path) -> None:
    """Remove the folders of `kind` whose name carries the id of a process that is gone; a name without one is left to `sweep`."""
    try:
        names = os.listdir(base)
    except OSError:
        return
    for name in names:
        match = PATTERNS[kind].fullmatch(name) if name.startswith(kind) else None
        if match and match["pid"] and not alive(int(match["pid"])) and _own_folder(base / name) and not (kind == RUN and _young(base / name)):
            shutil.rmtree(base / name, ignore_errors=True)


def make(kind: str, base: Path | None = None) -> Path:
    """A new folder of one of KINDS, named after this process, after the folders of dead processes of the kind are gone."""
    if kind not in KINDS:
        raise ValueError(f"unknown kind of temporary folder: {kind}")
    base = Path(tempfile.gettempdir()) if base is None else base
    clear_dead(kind, base)
    return Path(tempfile.mkdtemp(prefix=f"{kind}-{os.getpid()}-", dir=base))


@contextlib.contextmanager
def folder(kind: str, base: Path | None = None) -> Iterator[Path]:
    """`make`, removed at the end."""
    path = make(kind, base)
    try:
        yield path
    finally:
        shutil.rmtree(path, ignore_errors=True)


def isolate(environment: dict[str, str], path: Path) -> None:
    """ARC-DEV-6415: a command with this environment keeps its temporary files in `path`, which its caller removes. NuGet's locks stay where every
    other run has them: they guard the package folder all runs share."""
    outer = environment.get("TMPDIR") or tempfile.gettempdir()
    environment.setdefault("NUGET_SCRATCH", str(Path(outer) / "NuGetScratch"))
    environment["TMPDIR"] = str(path)


@contextlib.contextmanager
def stoppable(before: Callable[[int], None] = lambda number: None) -> Iterator[None]:
    """Turn SIGHUP, SIGINT and SIGTERM into SystemExit(128 + signal) in the main thread, so that every `finally` runs; `before` is called first.
    A second signal while the clean-up runs is ignored. In another thread nothing changes."""
    if threading.current_thread() is not threading.main_thread():
        yield
        return
    stopped: list[int] = []

    def stop(number: int, _frame: object) -> None:
        if not stopped:
            stopped.append(number)
            before(number)
            raise SystemExit(128 + number)

    previous = {number: signal.signal(number, stop) for number in STOP_SIGNALS}
    try:
        yield
    finally:
        for number, handler in previous.items():
            signal.signal(number, signal.SIG_DFL if handler is None else handler)


def command_lines() -> str | None:
    """Every process's command line; None when ps does not answer."""
    try:
        done = subprocess.run(["ps", "-axww", "-o", "command="], capture_output=True, encoding="utf-8", errors="surrogateescape", timeout=60)
    except (OSError, subprocess.SubprocessError):
        return None
    return done.stdout if done.returncode == 0 and done.stdout else None


def _newest(path: Path) -> tuple[float, int]:
    """(the last change below the folder, bytes of its files); an unreadable part raises OSError."""
    def fail(error: OSError) -> None:
        raise error
    newest, size = os.lstat(path).st_mtime, 0
    for top, folders, files in os.walk(path, onerror=fail):
        for name in folders + files:
            info = os.lstat(os.path.join(top, name))
            newest = max(newest, info.st_mtime)
            size += info.st_size if stat.S_ISREG(info.st_mode) else 0
    return newest, size


def _hold(kind: str, path: Path, match: re.Match[str], now: float, in_use: set[str], commands: set[str]) -> tuple[str, int]:
    """(why the entry stays, '' when nothing holds it; its bytes)."""
    if not _own_folder(path):
        return "no plain folder of this user", 0
    if (pid := match.groupdict().get("pid")) and alive(int(pid)):
        return "its process lives", 0
    if not pid and kind != "arcanum_nofocus" and re.fullmatch(r"[a-z]+", path.name.rsplit("-", 1)[1]):
        return "ends in a word, so maybe named by hand", 0
    if path.name in in_use:
        return "a process has it open", 0
    if path.name in commands:
        return "a running command names it", 0
    try:
        newest, size = _newest(path)
    except OSError as error:
        return f"cannot be read ({error.strerror})", 0
    if now - newest < IDLE_SECONDS:
        return "changed in the last 24 hours", size
    if kind == "arcanum_nofocus" and not CLANG_FILES.issuperset(os.listdir(path)):
        return "holds a file that is not clang's", size
    return "", size


def sweep(base: Path, apply: bool, open_paths: Callable[[], set[str] | None], *, now: float | None = None,
          commands: Callable[[], str | None] = command_lines) -> tuple[int, list[str]]:
    """`./arcanum tidy --temp`: list, or remove with `apply`, our own stale folders directly in `base`; (exit code, lines). Counts, never names,
    except of what cannot be removed. Refuses when lsof or ps does not answer."""
    base = base.resolve()
    held, running = open_paths(), commands()
    if held is None or running is None:
        return 1, [f"REFUSED temp: {'lsof' if held is None else 'ps'} does not answer, so nobody can say what is in use: nothing removed"]
    prefix = str(base) + os.sep
    in_use = {name[len(prefix):].split(os.sep, 1)[0] for name in held if name.startswith(prefix)}
    words = set(re.findall(r"[A-Za-z0-9_.-]+", running))  # every path part of every command
    names = os.listdir(base)
    count, size, stays = Counter[str](), Counter[str](), Counter[tuple[str, str]]()
    failed: list[str] = []
    now = time.time() if now is None else now
    ours = [(kind, match) for name in names for kind, pattern in PATTERNS.items() if (match := pattern.fullmatch(name))]

    def one(item: tuple[str, re.Match[str]]) -> tuple[str, str, int, str]:
        """(kind, why it stays, bytes, the failure); looks, and right after that removes."""
        kind, match = item
        path = base / match[0]
        reason, held_bytes = _hold(kind, path, match, now, in_use, words)
        if apply and not reason:
            try:
                shutil.rmtree(path)
            except OSError as error:
                return kind, "", 0, f"FAILED {path.name}: {error.strerror}"
        return kind, reason, held_bytes, ""

    with ThreadPoolExecutor(8) as pool:  # one by one 250,000 entries take minutes
        for kind, reason, held_bytes, failure in pool.map(one, ours):
            if failure:
                failed.append(failure)
            elif reason:
                stays[kind, reason] += 1
            else:
                count[kind] += 1
                size[kind] += held_bytes
    verb = "removed" if apply else "would remove"
    lines = [f"{verb} {count[kind]} {kind} ({size[kind] / 1e6:.1f} MB)" for kind in PATTERNS if count[kind]]
    lines += [f"kept {number} {kind}: {reason}" for (kind, reason), number in sorted(stays.items())]
    lines += failed
    lines.append(f"TIDY temp {verb} {count.total()} of {len(names)} entries of {base}, {size.total() / 1e6:.1f} MB" + ("" if apply else " (dry run; --apply removes)"))
    return (1 if failed else 0), lines
