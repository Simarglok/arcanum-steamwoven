"""ARC-DEV-062: the daily package build, `./arcanum daily`: one command from a fresh origin/main to the player packages.

Fetches origin main and stops at once (SKIP) when both player packages were already made by it from that commit (their
BUILD.txt), unless --force. Otherwise it checks the commit out into a fresh detached worktree in a temporary folder (never
the owner's checkout or working tree), and from there runs the commit's own commands: the root checks (AGENTS.md: the
solution's restore, build and tests through the launch queue, the dat probe and oracle self-tests, the tools/local_dev
unit tests, docs_check, the headless smoke self-test and the quest and dialog checks on the installed data, ARC-DEV-5365), the complete map smoke
run (`./arcanum smoke complete`), the universal ARC-DEV-015 export gates in a second fresh worktree (ARC-DEV-3648: gates
only, nothing registered; ARC-DEV-3805: a gate that fails while the owner played is not held against the commit), then `./arcanum package mac`, `win` and, after them, `linux` of that same commit, each told the chain's result
for its BUILD.txt. The profiling package is not built here: after packaging, a WARNING line says when it holds
neither that commit nor a later one (ARC-DEV-3478). Owner decision 2026-10-29: any failure blocks the packages; a failed check, smoke or export gate ends the day
with no package and the report names each failed step with its run log and first error, so a fix thread can start; the
package is built by the first day after the fix. ARC-DEV-2224 (owner 2026-11-15): the smoke runs even when the root checks
failed or timed out (a red or slow check hid a day of smoke); both results are reported, the timeout of a step with its
cause (queue wait or run time), and either one still blocks the packages. ARC-DEV-6398: once the packages for macOS and Windows are installed (ARC-DEV-7041: the one for
Linux may fail, be stopped by its time limit or be missing; the report warns and the others go out),
`./arcanum release --daily` publishes them on GitHub; a publication that failed is tried again by the next run, whatever that run builds. The report and each step's whole output go to
artifacts/packages/logs/daily/ in the main checkout;
nothing else under artifacts/packages is written here (the packages' bug reports are never touched). ARC-DEV-3739: a
run holds a power assertion against sleep, and its report says when it overlapped sleep or dark wake all the same
(sleep_state); a red run that did is not recorded as the commit's failure, so the next day runs it again. The rule:
docs/workflow/packaging.md#daily-package-build-arc-dev-062.
"""
from __future__ import annotations

import argparse
import contextlib
from dataclasses import dataclass, field
from datetime import datetime, timezone
import fcntl
import os
from pathlib import Path
import plistlib
import re
import shlex
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time
from typing import IO, Callable, Iterator, Sequence

from . import data_checks, github_tests, package, run_queue, sleep_state, smoke, viewer_tests

DOTNET_CHECKS = ('dotnet restore Arcanum.Steamwoven.sln --locked-mode && dotnet build --no-restore && '
                 'dotnet test --no-build --filter "TestCategory!=RealData"')
# The owner's opt-in data and settings variables (DAT_ROOT, ARC_*, ARCANUM_*) would turn on real-data tests in the root
# checks; they stay synthetic, as in the PR checks. The launcher's home (the queue and its configuration) is kept.
CHECKS_KEPT = frozenset({"ARCANUM_LOCAL_HOME", "ARCANUM_ORACLE_VENV"})
# The oracle self-test installs its locked Unicorn into this venv when it has none; a fresh worktree has no local/, so
# the run reuses the main checkout's venv (a cache of the lock's wheels) instead of installing from the network each day.
ORACLE_VENV = Path("local/original-oracle/venv")
CHECK_MINUTES = 30.0  # the unqueued self-tests; the queued steps have the queue's limits
# ARC-DEV-2243: from SIGTERM to SIGKILL of a stopped step; longer than a queue wrapper's own grace for its command.
STOP_GRACE_SECONDS = run_queue.KILL_GRACE_SECONDS + 20.0
KILLED_WAIT_SECONDS = 30.0  # for the members of a SIGKILLed group to be reaped
STOP_POLL_SECONDS = 0.05
STOP_SIGNALS = (signal.SIGINT, signal.SIGTERM, signal.SIGHUP, signal.SIGQUIT)
# ARC-DEV-3769: from launchd's SIGTERM to its SIGKILL of a stopped agent: a step that needs the whole of its stop
# (stop_step), then the removal of the command's worktrees and of the agent's own.
EXIT_SECONDS = int(STOP_GRACE_SECONDS + KILLED_WAIT_SECONDS) + 120
LABEL = "com.arcanum.steamwoven.daily"
HOUR = 3  # the local hour the daily's agent starts at
TEMP_PREFIX = "arcanum-daily-"
# The smoke steps that are not smokes: the chain's viewer build and project import (the import is left out when the
# self-test step before it passed, ARC-DEV-2237). Their failure means the commit does not build as a viewer, so no package
# is made from it.
SMOKE_GATES = ("build", "import")
SUMMARY_LINE = re.compile(r"^\s+(\S+)\s+(PASS|FAIL|ORDER) exit=(\d+)$")  # ORDER: ARC-DEV-396, a group that fails only after other stages
LOCK = "arcanum-daily.lock"
EXPORT_GATES = "export-gates"  # ARC-DEV-3648
EXPORT_SCRIPT = "tools/terrain-viewer/Godot/tools/validate-macos.sh"
PLAYING_POLL_SECONDS = 5.0  # ARC-DEV-3805: how often the playing mode is read while the export step waits or runs
DAILY_RAN = re.compile(r"^map-smoke PASS\b", re.MULTILINE)  # BUILD.txt of a package that ./arcanum daily made
CONTEXT_LINES = 8  # of a failed step's first error (or of its last lines) in the report; its headers are always kept
HEADERS = ("FAIL exit=", "first error at line", "last error (line", "no error line found", "the command printed nothing")
FAILED_COMMIT = "failed commit "  # the report line of a commit that failed its checks or smoke (not a stop or a package)
EXTRA_PACKAGE_MINUTES = 120.0  # ARC-DEV-7041: with its wait in the queue; a package that hangs must not hold the release of the others
RELEASE_MINUTES = 120.0  # ARC-DEV-6398: the check of both packages and their upload
PASS, FAIL = 0, 1

Runner = Callable[[Sequence[str], Path, dict[str, str], Path, float | None], int]


@dataclass(frozen=True)
class Step:
    name: str
    command: tuple[str, ...]
    environment: str = "full"  # "full": the caller's; "checks": without the owner's opt-in variables
    minutes: float | None = None  # a limit for a step outside the queue


@dataclass
class SmokeResult:
    code: int
    passed: list[str] = field(default_factory=list)
    failed: list[str] = field(default_factory=list)
    not_run: list[str] = field(default_factory=list)
    order_steps: list[str] = field(default_factory=list)  # the steps the summary shows as ORDER
    skipped: list[str] = field(default_factory=list)  # ARC-DEV-3836: checks the chain says it left out (no HD pack)
    order_dependent: list[str] = field(default_factory=list)  # ARC-DEV-396: steps that failed only after other stages (each passed alone)
    details: dict[str, list[str]] = field(default_factory=dict)  # each step's own lines (its run's PASS/FAIL, first error)

    @property
    def failure(self) -> str | None:
        """Why no package may be made from this chain, or None when every step passed."""
        if self.code >= smoke.STOPPED:
            return f"the smoke chain was stopped (exit {self.code})"
        gates = [name for name in self.failed if name in SMOKE_GATES]
        if gates:
            return "the smoke chain's viewer " + " and ".join(gates) + " failed"
        if not self.passed and not self.failed and not self.order_steps:
            return f"the smoke chain printed no summary (exit {self.code})"
        if self.failed or self.not_run or self.code:
            return ("smoke failed: " + (", ".join(self.failed) or f"exit {self.code}")
                    + (f" (not run {', '.join(self.not_run)})" if self.not_run else ""))
        return None

    def line(self) -> str:
        """BUILD.txt's map-smoke line of a passing chain: the smokes that ran."""
        return ("PASS (" + ", ".join(name for name in self.passed if name not in SMOKE_GATES) + ")"
                + (f" order-dependent ({', '.join(self.order_steps)})" if self.order_steps else ""))


def say(message: str) -> None:
    print(f"DAILY {message}", flush=True)


def parse_smoke(text: str, code: int) -> SmokeResult:
    """The `./arcanum smoke` summary: each step's PASS or FAIL line and the `not run:` line."""
    result = SmokeResult(code)
    lines = text.splitlines()
    name = None
    for line in lines:
        if line.startswith("SMOKE step "):
            name = line.split()[2]
            result.details[name] = []
        elif line.startswith("SMOKE "):
            name = None
        elif name is not None and line.strip() and not line.startswith("ARCANUM_QUEUE "):
            result.details[name].append(line.rstrip())
    try:
        start = max(index for index, line in enumerate(lines) if line.strip() == "SMOKE summary") + 1
    except ValueError:
        return result
    for line in lines[start:]:
        found = SUMMARY_LINE.match(line)
        if found:
            if found.group(2) == "ORDER":
                result.order_steps.append(found.group(1))
            else:
                (result.passed if found.group(2) == "PASS" else result.failed).append(found.group(1))
        elif line.strip().startswith(smoke.HD_SKIPPED):
            result.skipped.append(line.strip())
        elif line.strip().startswith("order-dependent:"):
            result.order_dependent.append(line.split(":", 1)[1].strip())
        elif line.strip().startswith("not run:"):
            result.not_run = [name.strip() for name in line.split(":", 1)[1].split(",") if name.strip()]
    return result


def checks_environment(environ: dict[str, str]) -> dict[str, str]:
    return {key: value for key, value in environ.items()
            if key in CHECKS_KEPT or key in smoke.KEPT_VARIABLES or not key.startswith(smoke.DROPPED_PREFIXES)}


def packaged_commit(folder: Path) -> str | None:
    """The commit in a platform's BUILD.txt when ./arcanum daily made that package (its map-smoke line holds the chain's
    PASS or FAIL), else None: a package made by hand (map-smoke NOT RUN) never had the chain, so the day builds again."""
    try:
        text = (folder / "BUILD.txt").read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError):
        return None
    found = re.search(r"^commit ([0-9a-f]{40})$", text, re.MULTILINE)
    return found.group(1) if found and DAILY_RAN.search(text) else None


def failed_attempt(logs: Path) -> str | None:
    """The commit the last daily run found failing its root checks or smoke chain (its report), else None. A stopped
    run, a failed package or a worktree that could not be made is not the commit's failure, so the next day retries it."""
    try:
        text = (logs / "report.txt").read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError):
        return None
    found = re.search(rf"^{FAILED_COMMIT}([0-9a-f]{{40}})$", text, re.MULTILINE)
    return found.group(1) if found else None


def failure_lines(lines: Sequence[str]) -> list[str]:
    """What the report shows of a failed step: from a quiet run's summary (run_log.summary: FAIL with its log, the first
    error with context, the last error) the headers and at most CONTEXT_LINES lines after each; else its last lines."""
    start = next((index for index, line in enumerate(lines) if line.lstrip().startswith("FAIL exit=")), None)
    if start is None:
        return [line for line in lines if line.strip()][-CONTEXT_LINES:]
    shown, budget = [], 0
    body = lines[start:]
    for index, line in enumerate(body):
        if line.startswith(HEADERS) or line.lstrip().startswith("FAIL exit="):
            shown.append(line)
            budget = CONTEXT_LINES
            if line.startswith("no error line found"):  # the useful part of a plain tail is its end
                shown.extend(body[index + 1:][-CONTEXT_LINES:])
                break
        elif budget > 0:
            shown.append(line)
            budget -= 1
    return shown


QUEUE_START = re.compile(r"^ARCANUM_QUEUE start ticket=(\d+) kind=\S+ waited=(\d+)s", re.MULTILINE)
QUEUE_TIMEOUT = re.compile(r"^ARCANUM_QUEUE timeout ticket=(\d+) after (\S+) min", re.MULTILINE)
OWN_TIMEOUT = re.compile(r"^daily: stopped after (\S+) minutes", re.MULTILINE)


def timeout_reason(text: str) -> str:
    """ARC-DEV-2224: which limit a step's timeout exit was, from its own log: the launch queue's `timeout ... after N min`
    line with the `start ... waited=` line of the same ticket (the run time ran out after the queue wait was over; the
    smoke chain's log holds many runs, so the last timeout and its own ticket are taken), or the daily's own limit of an
    unqueued step. A timeout exit with no queue line says only that: the cause is not in the log."""
    own = OWN_TIMEOUT.search(text)
    if own:
        return f"TIMEOUT: run time, the daily's own limit of {own.group(1)} minutes for this step"
    limits = QUEUE_TIMEOUT.findall(text)
    starts = {ticket: waited for ticket, waited in QUEUE_START.findall(text)}
    if limits:
        ticket, minutes = limits[-1]
        waited = f" (it waited {starts[ticket]} s in the queue first)" if ticket in starts else ""
        return f"TIMEOUT: run time, the queue's limit of {minutes} minutes for ticket {ticket} after it started{waited}"
    if starts:
        return "TIMEOUT: the queue run started (waited " + ", ".join(f"{w} s" for w in starts.values()) + "); its limit is not in the log"
    return "TIMEOUT: cause unknown, the log has no queue start or timeout line (queue wait cannot be told from run time)"


def check_steps(python: str) -> list[Step]:
    """The root checks (AGENTS.md, Implementation and evidence), run in the fresh checkout; dotnet through the launch
    queue. The headless self-test comes after them (ARC-DEV-2237): the smoke command takes its own places in the queue
    (the viewer build, the import and the self-test), so it cannot be part of the dotnet run, and the smoke chain after it
    does not run the self-test."""
    return [
        Step("dotnet", ("./arcanum", "run", "--kind", "dotnet", "--label", "daily root checks", "--", "sh", "-c", DOTNET_CHECKS),
             "checks"),
        Step("dat-probe", (python, "-B", "tools/research/dat_probe.py", "--self-test"), "checks", CHECK_MINUTES),
        Step("oracle", (python, "-B", "tools/original-oracle/oracle.py", "--self-test"), "checks", CHECK_MINUTES),
        Step("local-dev", (python, "-B", "tools/local_dev/run_tests.py"), "checks", CHECK_MINUTES),
        Step("docs-check", (python, "-B", "tools/docs_check.py"), "checks", CHECK_MINUTES),
        Step("self-test", ("./arcanum", "smoke", "self-test", "--headless"), "checks"),
    ]


def data_step() -> Step:
    """ARC-DEV-5365: the quest and dialog checks on the installed data, which the command finds itself. Too long for a PR, so
    it is a check of the daily only and not one of the root checks of AGENTS.md."""
    return Step(data_checks.STEP, ("./arcanum", "smoke", data_checks.STEP), "checks")


def viewer_step() -> Step:
    """ARC-DEV-5855: the viewer tests on the Mac. For a merge GitHub runs them on Linux, and the tool code's tests are not in the solution."""
    return Step(viewer_tests.STEP, ("./arcanum", "smoke", viewer_tests.STEP), "checks")


def smoke_step() -> Step:
    return Step("smoke", ("./arcanum", "smoke", "complete"))  # ARC-DEV-396: every stage, not the batteries only


def export_step(gates: Path, temporary: Path) -> Step:
    """ARC-DEV-3648: every gate of the universal ARC-DEV-015 export into `gates` (a folder that does not exist yet),
    registering nothing. `temporary` is its TMPDIR, nested below the system's as a real export's is (one gate depended
    on that depth)."""
    return Step(EXPORT_GATES, ("./arcanum", "run", "--kind", "export", "--label", "daily export gates", "--", "/usr/bin/env",
                               f"ARCANUM_TERRAIN_GATES_DIR={gates}", f"TMPDIR={temporary}", "/bin/sh", EXPORT_SCRIPT),
                "checks")


def keep_evidence(gates: Path, kept: Path) -> bool:
    """The gates' own logs, out of the temporary folder that holds them and the exported app. False when there are none."""
    logs = [path for path in sorted((gates / "evidence").glob("*.log")) if path.is_file() and not path.is_symlink()]
    if logs:
        kept.mkdir(parents=True, exist_ok=True)
        for path in logs:
            shutil.copyfile(path, kept / path.name)
    return bool(logs)


def package_step(platform: str, commit: str, map_smoke: str) -> Step:
    return Step(f"package-{platform}", ("./arcanum", "package", platform, "--ref", commit, "--no-fetch", "--map-smoke", map_smoke,
                                        "--hold-while-playing"),  # ARC-DEV-3949
                minutes=EXTRA_PACKAGE_MINUTES if platform in package.EXTRAS else None)


def release_step() -> Step:
    """ARC-DEV-6398: the installed packages as a GitHub prerelease; one that is already published is no failure."""
    return Step("release", ("./arcanum", "release", "--daily"), minutes=RELEASE_MINUTES)


def _signal_step(child: subprocess.Popen[bytes], number: int) -> bool:
    """Signal (0: only look) the process group that `child` leads, started here with `start_new_session`; its id stays
    taken while any member lives, so it names nothing else (ARC-DEV-2280). False when the group is gone."""
    try:
        os.killpg(child.pid, number)
    except ProcessLookupError:
        return False
    except PermissionError:  # macOS: the members left are not reaped yet
        pass
    return True


def _group_ended(child: subprocess.Popen[bytes], seconds: float) -> bool:
    """Wait up to `seconds` for the step and every other member of its process group to end."""
    deadline = time.monotonic() + seconds
    while True:
        if child.poll() is not None and not _signal_step(child, 0):
            return True
        if time.monotonic() >= deadline:
            return False
        time.sleep(STOP_POLL_SECONDS)


@contextlib.contextmanager
def _signals_held(handler: Callable[[int, object], None] | signal.Handlers) -> Iterator[None]:
    previous = {number: signal.signal(number, handler) for number in STOP_SIGNALS}
    try:
        yield
    finally:
        for number, old in previous.items():
            signal.signal(number, old)


@contextlib.contextmanager
def stops_deferred() -> Iterator[None]:
    """A stop signal that arrives inside the block is raised only when the block has ended."""
    pending: list[int] = []
    try:
        with _signals_held(lambda number, _frame: pending.append(number)):
            yield
    finally:
        for number in pending:
            signal.raise_signal(number)


def stop_step(child: subprocess.Popen[bytes], pending: list[int]) -> bool:
    """ARC-DEV-2243: end a step's whole process group: SIGTERM, on which a launch-queue wrapper in it stops its own
    command (a group of its own, which a signal to this one does not reach) and gives up its place; what is left after the
    grace gets SIGKILL. A stop signal that arrives meanwhile does not cut this short; it is only added to `pending`.
    True when SIGKILL was needed."""
    with _signals_held(lambda number, _frame: pending.append(number)):
        _signal_step(child, signal.SIGTERM)
        if _group_ended(child, STOP_GRACE_SECONDS):
            return False
        _signal_step(child, signal.SIGKILL)
        _group_ended(child, KILLED_WAIT_SECONDS)
        return True


def wait_step(child: subprocess.Popen[bytes], seconds: float | None) -> int:
    return child.wait(seconds)


def start_step(command: Sequence[str], cwd: Path, environment: dict[str, str], handle: IO[bytes],
               started: list[subprocess.Popen[bytes]]) -> None:
    """Start the step as the leader of its own process group, into `started`. A stop signal that arrives while it starts
    is raised only once the step is there to be stopped."""
    with stops_deferred():
        started.append(subprocess.Popen(list(command), cwd=cwd, env=environment, stdin=subprocess.DEVNULL,
                                        stdout=handle, stderr=subprocess.STDOUT, start_new_session=True))


def run_logged(command: Sequence[str], cwd: Path, environment: dict[str, str], log: Path, minutes: float | None) -> int:
    """The step's whole output into its log (the steps' own quiet lines stay there too); its exit code. A step that ran
    out of time, or whose caller is being stopped, is gone with its process group before this returns or raises, so
    nothing of it still runs when the worktree is removed (ARC-DEV-2243)."""
    with log.open("wb") as handle:
        started: list[subprocess.Popen[bytes]] = []
        ended = killed = timed_out = False
        pending: list[int] = []
        try:
            try:
                start_step(command, cwd, environment, handle, started)
                wait = None if minutes is None else minutes * 60
                code = wait_step(started[0], wait)
                ended = True
                return code
            except subprocess.TimeoutExpired:
                timed_out = True
            except OSError as error:
                if started:
                    raise
                handle.write(f"daily: could not start {command[0]}: {error}\n".encode())
                return 127
        finally:
            if started and not ended:
                killed = stop_step(started[0], pending)
        handle.write(f"\ndaily: stopped after {minutes:g} minutes\n".encode())
        if killed:
            handle.write(b"daily: the step did not end on SIGTERM; its process group got SIGKILL\n")
        if timed_out:  # the first stop of the run came during a timed-out step's stop: it still stops the run; on the
            for number in pending:  # other path a stop is already unwinding and a repeat is dropped
                signal.raise_signal(number)
        return run_queue.TIMEOUT_EXIT


@contextlib.contextmanager
def playing_watch() -> Iterator[threading.Event]:
    """ARC-DEV-3805: the event is set when the playing mode was on at a read of this block: at its start, every
    PLAYING_POLL_SECONDS inside it (so a game quit before the block ends still counts) and at its end."""
    seen, done = threading.Event(), threading.Event()

    def read() -> None:
        if run_queue.playing_state() is not None:
            seen.set()

    def watch() -> None:
        while not seen.is_set() and not done.wait(PLAYING_POLL_SECONDS):
            read()

    watcher = threading.Thread(target=watch, daemon=True)
    try:
        read()
        # The thread keeps the stop signals blocked: one delivered to it would not wake the main thread's wait for the step.
        previous = signal.pthread_sigmask(signal.SIG_BLOCK, STOP_SIGNALS)
        try:
            watcher.start()
        finally:
            signal.pthread_sigmask(signal.SIG_SETMASK, previous)
        yield seen
    finally:
        done.set()
        if watcher.ident is not None:
            watcher.join()
        read()


class Daily:
    """One run: its steps in order, each result into the report."""

    def __init__(self, checkout: Path, logs: Path, environ: dict[str, str], runner: Runner) -> None:
        self.checkout, self.logs, self.environ, self.runner = checkout, logs, environ, runner
        self.report: list[str] = []

    def note(self, line: str) -> None:
        self.report.append(line)
        say(line)

    def run(self, step: Step, cwd: Path | None = None) -> tuple[int, str]:
        log = self.logs / f"{step.name}.log"
        environment = checks_environment(self.environ) if step.environment == "checks" else dict(self.environ)
        say(f"step {step.name}")
        code = self.runner(step.command, cwd or self.checkout, environment, log, step.minutes)
        text = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
        held = step.name.startswith("package-") and code == package.HELD_EXIT  # ARC-DEV-3949: not installed, no failure
        self.note(f"{step.name} {'PASS' if code == 0 else 'HELD owner is playing' if held else 'FAIL'} exit={code} log={log}")
        if code == run_queue.TIMEOUT_EXIT:
            self.note(f"  {timeout_reason(text)}")
        lines = [line for line in text.splitlines() if line.startswith(data_checks.PREFIX)] if step.name == data_checks.STEP else []
        for line in lines:  # ARC-DEV-5365: every finding, and the known failures of a passing run too
            self.note(f"  {line}")
        if code != 0 and not held and step.name != "smoke" and not lines:  # the smoke chain's failures are shown per smoke
            for line in failure_lines([line for line in text.splitlines() if not line.startswith("ARCANUM_QUEUE ")]):
                self.note(f"  {line}")
        return code, text


    def publish(self, cwd: Path | None = None) -> bool:
        """ARC-DEV-6398: the release step, with its own result line in the report."""
        code, text = self.run(release_step(), cwd)
        for line in [line for line in text.splitlines() if line.startswith(("RELEASE WARNING", "RELEASE PASS", "RELEASE NOTHING"))]:
            self.note(line)
        return code == 0


def data_report_step() -> Step:
    """ARC-DEV-6953: the weekly report of the working data; the command itself knows whether one is due."""
    return Step("data-report", ("./arcanum", "local-audit", "--weekly"), minutes=CHECK_MINUTES)


def data_report(output: Path, environ: dict[str, str], runner: Runner) -> None:
    """Runs after the day's build, whatever it ended with, and never changes its result: a failed report is a warning. Its lines go under the
    day's report."""
    if run_queue.playing_state() is not None:  # it reads the whole working data; the next daily makes it
        return
    step, logs = data_report_step(), output / "logs" / "daily"
    log = logs / f"{step.name}.log"
    try:
        if logs.is_symlink():
            raise OSError(f"{logs} is a link")
        logs.mkdir(parents=True, exist_ok=True)
        code = runner(step.command, package.ROOT, dict(environ), log, step.minutes)
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines() if log.is_file() else []
        if code != 0:
            lines = [f"WARNING: no weekly data report (exit {code}, log {log}); the day's result stands", *(f"  {line}" for line in lines[-3:])]
        for line in lines:
            say(line)
        with (logs / "report.txt").open("a", encoding="utf-8") as report:
            report.write("".join(f"{line}\n" for line in lines))
    except (OSError, package.PackageError) as error:  # also a stop signal: the build is over, and the runner has ended the step
        say(f"WARNING: no weekly data report ({error}); the day's result stands")


def waiting_release(output: Path) -> bool:
    """Whether both installed packages are the daily's own and of one commit, so that they may be published (the release step knows whether they are)."""
    commits = {packaged_commit(output / platform.folder) for platform in package.PLATFORMS.values()}
    return len(commits) == 1 and None not in commits and run_queue.playing_state() is None


def publish_waiting(output: Path, environ: dict[str, str], runner: Runner, now: Callable[[], datetime]) -> bool:
    """ARC-DEV-6398: a day that builds nothing repeats a publication that failed; its lines go under the last report. True: nothing is open."""
    if not waiting_release(output):
        return True
    logs = output / "logs" / "daily"
    logs.mkdir(parents=True, exist_ok=True)
    day = Daily(package.ROOT, logs, environ, runner)
    day.note(f"later run {now().strftime('%Y-%m-%dT%H:%M:%SZ')}: no build, only the publication")
    published = day.publish()
    with (logs / "report.txt").open("a", encoding="utf-8") as report:
        report.write("\n".join(day.report) + "\n")
    return published


def remove_stale(root: Path, temporary: Path, prefix: str = TEMP_PREFIX) -> list[Path]:
    """The temporary folders an earlier daily run left (killed, or --keep-work), with their worktree registrations; only
    called under the lock, so no running day owns them."""
    removed = []
    listed = package.git(root, "worktree", "list", "--porcelain").splitlines()
    for path in (Path(line[len("worktree "):]) for line in listed if line.startswith("worktree ")):
        if path.parent.name.startswith(prefix) and path.parent.parent == temporary:
            try:
                package.git(root, "worktree", "remove", "--force", str(path))
            except package.PackageError as error:  # a locked one: its folder still goes below, git prunes the rest later
                say(f"note: {error}")
    for folder in sorted(temporary.glob(prefix + "*")):
        if folder.is_dir() and not folder.is_symlink():
            shutil.rmtree(folder, ignore_errors=True)
            removed.append(folder)
    return removed


def daily(*, root: Path, output: Path, fetch: bool, force: bool, keep_work: bool, dry_run: bool,
          runner: Runner = run_logged, environ: dict[str, str] | None = None,
          now: Callable[[], datetime] = lambda: datetime.now(timezone.utc)) -> int:
    environ = dict(os.environ if environ is None else environ)
    if environ.get(run_queue.TICKET_ENV):
        raise package.PackageError("run ./arcanum daily on its own, not inside ./arcanum run: its steps take their own "
                                   "places in the queue")
    if fetch:
        say("fetch origin main")
        package.git(root, "fetch", "origin", "main")
    commit, date = package.resolve(root, "origin/main")
    if not dry_run:  # ARC-DEV-5856: what GitHub runs for main once a day (Windows, macOS); named on every day, also one without a build
        on_github = github_tests.daily_lines()
        for line in on_github:
            say(line)
    folders = {key: output / platform.folder for key, platform in package.PLATFORMS.items()}
    current = {key: packaged_commit(folder) for key, folder in folders.items()}
    say(f"origin/main {commit} ({date}); packaged by daily: "
        + ", ".join(f"{key} {(value or 'none')[:10]}" for key, value in current.items()))
    if not force and all(value == commit for value in current.values()):
        say(f"SKIP no new commits since the last daily package ({commit[:10]}); --force builds it again")
        return PASS if dry_run or publish_waiting(output, environ, runner, now) else FAIL
    if not force and failed_attempt(output / "logs" / "daily") == commit:
        say(f"SKIP the last daily run already failed on {commit[:10]} (report {output / 'logs' / 'daily' / 'report.txt'}); "
            "the fix's commit builds, --force tries this one again")
        if not dry_run:
            publish_waiting(output, environ, runner, now)
        return FAIL  # the packages are not at main and main still fails
    python = sys.executable
    environ.setdefault("ARCANUM_ORACLE_VENV", str(root / ORACLE_VENV))
    playing = run_queue.playing_state()  # ARC-DEV-2272: its smoke and package map smoke open windows; --force does not override the owner
    if playing is not None and not dry_run:
        say(f"SKIP owner is playing ({run_queue.playing_text(playing)}): the day's smoke opens windows, so it was not run and "
            f"nothing is recorded; it builds when the mode has ended ({run_queue.playing_hint(playing)})")
        return PASS
    if dry_run:
        for step in [*check_steps(python), viewer_step(), data_step(), smoke_step(), export_step(Path("<new folder>"), Path("<temporary folder>")),
                     *(package_step(key, commit, "<map smoke result>") for key in package.TARGETS), release_step(), data_report_step()]:
            print(f"{step.name} [{step.environment} environment] {smoke.shown(step.command)}")
        say(f"dry run: would check out {commit[:10]} into a fresh worktree and run the steps above there; logs and "
            f"report in {output / 'logs' / 'daily'}")
        return PASS
    logs = output / "logs" / "daily"
    if logs.is_symlink() or logs.exists() and not logs.is_dir():
        raise package.PackageError(f"{logs} must be a real folder")
    if logs.exists():
        shutil.rmtree(logs)
    logs.mkdir(parents=True)
    # Resolved, as package.py: a locked restore given the /var link path of the temporary folder refuses (NU1004).
    temporary = Path(tempfile.gettempdir()).resolve()
    for folder in remove_stale(root, temporary):
        say(f"removed the leftover {folder}")
    work = Path(tempfile.mkdtemp(prefix=TEMP_PREFIX, dir=temporary))
    checkout = work / "checkout"
    day = Daily(checkout, logs, environ, runner)
    started = now()
    day.note(f"daily package build {started.strftime('%Y-%m-%dT%H:%M:%SZ')} commit {commit} ({date})")
    code = FAIL
    added: list[Path] = []
    assertion = None
    judged: sleep_state.Overlap | None = None  # one reading decides a red run and is the one the report shows
    try:
        assertion = sleep_state.hold()
        day.note(assertion.line)
        # ARC-DEV-3784: a checkout that started ends before a stop unwinds: cut off, the git that writes its files would go
        # on while the folder is removed.
        with stops_deferred():
            package.git(root, "worktree", "add", "--detach", str(checkout), commit)
            added.append(checkout)
        day.note(f"checkout {checkout}")
        day.report += on_github
        codes = {step.name: day.run(step)[0] for step in [*check_steps(python), viewer_step(), data_step()]}
        failed = [name for name, value in codes.items() if value != 0]
        if any(value >= smoke.STOPPED for value in codes.values()):
            # A check that was stopped (a signal, not a red or slow check) says the day was cut short: no smoke is started.
            day.note(f"RESULT FAIL root checks failed ({', '.join(failed)}): a check was stopped, so no smoke and no package")
            return code
        if codes["self-test"] != 0:
            # ARC-DEV-2237: the smoke chain skips the project import when the project's .godot folder exists, and a build
            # or import the red self-test step cut off may have left half of one; without it the chain imports itself.
            shutil.rmtree(checkout / smoke.VIEWER / ".godot", ignore_errors=True)
        # ARC-DEV-2224: red or timed-out root checks do not hide the smoke; it runs, both results are reported, and either
        # one blocks the package.
        smoke_code, text = day.run(smoke_step())
        result = parse_smoke(text, smoke_code)
        day.note("smoke summary: passed " + (", ".join(result.passed) or "none") + "; failed " + (", ".join(result.failed) or "none")
                 + (f"; not run {', '.join(result.not_run)}" if result.not_run else ""))
        for entry in result.skipped:  # ARC-DEV-3836: said in the report, never hidden behind a PASS
            day.note(entry)
        for entry in result.order_dependent:  # a warning for a fix thread, not a failure (owner decision 2026-11-12)
            day.note(f"smoke order-dependent (no package is blocked by it): {entry}")
        failure = result.failure
        if failure:
            # Without a summary (the chain was cut off) the step that was running is the one to show.
            shown = result.failed or list(result.details)[-1:]
            for name in shown:
                day.note(f"failed smoke {name}:")
                for detail in failure_lines(result.details.get(name, [])):
                    day.note(f"  {detail}")
        export_code = unrun = None
        playing = played = False
        if smoke_code < smoke.STOPPED:
            # ARC-DEV-3648: its own fresh checkout, as an export wants a clean tree whatever the steps above left; it runs
            # after a red check or smoke too, so one day reports everything. Two of its gates open windows and the queue
            # does not hold an export for the playing mode, so the mode is read again here and watched over the step.
            export_checkout, gates, scratch = work / "export-checkout", work / "export-gates", work / "export-tmp"
            playing = run_queue.playing_state() is not None
            if playing:
                unrun = "owner is playing"
            else:
                try:
                    with stops_deferred():
                        package.git(root, "worktree", "add", "--detach", str(export_checkout), commit)
                        added.append(export_checkout)
                except package.PackageError as error:
                    if str(error).startswith("stopped by signal"):
                        raise
                    unrun = f"its worktree could not be made: {error}"
            if unrun is None:
                scratch.mkdir()
                try:
                    with playing_watch() as seen:
                        export_code = day.run(export_step(gates, scratch), export_checkout)[0]
                    played = seen.is_set()
                finally:
                    try:
                        if keep_evidence(gates, logs / EXPORT_GATES):
                            day.note(f"export gate logs {logs / EXPORT_GATES}")
                    except OSError as error:  # the step's own result and run log stand
                        day.note(f"export gate logs could not be kept: {error}")
            else:
                day.note(f"{EXPORT_GATES} NOT RUN {unrun}")
        export_red = export_code not in (None, 0)
        export_stopped = export_red and export_code >= smoke.STOPPED
        # ARC-DEV-3805: a gate that failed while the owner played beside its windows is not the commit's failure.
        excused = export_red and not export_stopped and played
        if excused:
            day.note("export gates failure not recorded against the commit: the owner was playing while they waited or ran")
        if (failed or (failure and smoke_code < smoke.STOPPED and result.failed)
                or (export_red and not export_stopped and not excused)):
            judged = sleep_state.overlap(started, now())
            if judged.slept:  # ARC-DEV-3739: such a result is not held against the commit
                day.note("failure not recorded against the commit: the run overlapped sleep, so the next daily runs it again")
            else:
                day.note(f"{FAILED_COMMIT}{commit}")  # a failing commit (not a stopped or cut-off chain), once
        if (playing or excused) and not failed and not failure:
            gated = "failed while the owner played" if excused else "were not run"
            day.note(f"RESULT SKIP owner is playing: the export gates {gated}, so no package; no result is recorded "
                     "against the commit and the next daily builds it")
            return PASS
        if failed or failure or export_red or unrun:
            parts = ([f"root checks failed ({', '.join(failed)})"] if failed else []) + ([failure] if failure else [])
            if export_red:
                parts.append("the export gates were stopped" if export_stopped else "the export gates failed")
            if unrun:
                parts.append("the export gates did not run")
            outcome = " and ".join(parts) + ("" if failure else "; smoke passed")
            day.note(f"RESULT FAIL {outcome}: no package (only green checks, smoke and export gates package; the packages "
                     "stay at their last commit)")
            if smoke_code < smoke.STOPPED and not export_stopped and waiting_release(output):
                day.publish()  # ARC-DEV-6398: the green packages of an earlier day, when their upload failed
            return code
        line = result.line()
        day.note(f"map-smoke {line}")
        packaged, held, failed = [], [], []
        for key in package.PLATFORMS:
            # ARC-DEV-3949: a package replaces the build the owner may be playing from, so the mode is read before each step
            # and the builder reads it again right before its native smoke starts the app (ARC-DEV-4053) and before the replacement.
            if run_queue.playing_state() is not None:
                day.note(f"package-{key} NOT RUN owner is playing")
                held.append(key)
                continue
            value = day.run(package_step(key, commit, line))[0]
            (packaged if value == 0 else held if value == package.HELD_EXIT else failed).append(key)
        stale = package.stale_profiling(root, output, commit) if packaged else None
        if stale:  # ARC-DEV-3478: the step's own line stays in its log; the report and stdout say it
            day.note(stale)
        if failed:
            day.note(f"RESULT FAIL package {', '.join(failed)} failed" + (f" (installed: {', '.join(packaged)})" if packaged else "")
                     + (f" (not replaced while the owner played: {', '.join(held)})" if held else ""))
        elif held:
            code = PASS
            day.note(f"RESULT SKIP owner is playing: package {', '.join(held)} not replaced"
                     + (f" (installed: {', '.join(packaged)})" if packaged else "")
                     + "; no result is recorded against the commit and the next daily builds it")
        else:
            # ARC-DEV-7041: only now, so nothing of these packages can hold up or spoil the ones above.
            built = [key for key in package.EXTRAS if run_queue.playing_state() is None and day.run(package_step(key, commit, line))[0] == 0]
            without = [key for key in package.EXTRAS if key not in built]
            if without:
                day.note(f"WARNING no package {', '.join(without)} of this commit: the release goes out without it")
            made = f"packaged {commit[:10]} for {', '.join([*packaged, *built])}" + (f", WITHOUT {', '.join(without)}" if without else "")
            if day.publish():
                code = PASS
                day.note(f"RESULT PASS {made}")
            else:
                day.note(f"RESULT FAIL release failed: {made}; these are installed, and the next daily publishes them")
        return code
    except package.PackageError as error:
        day.note(f"RESULT {'STOPPED' if str(error).startswith('stopped by signal') else 'FAIL'} {error}")
        return FAIL
    finally:
        # A second stop while cleaning up must not leave the worktree behind (the next day removes it anyway).
        held = {number: signal.signal(number, signal.SIG_IGN) for number in STOP_SIGNALS}
        try:
            if keep_work:
                say(f"work kept at {work} (the next daily run removes it)")
            else:
                for path in added:
                    try:
                        package.git(root, "worktree", "remove", "--force", str(path))
                    except package.PackageError as error:
                        say(f"note: {error}")
                shutil.rmtree(work, ignore_errors=True)
            # ARC-DEV-3784: after the removals, as reading the power log may take a long while and a launchd stop has a limit.
            slept = (judged or sleep_state.overlap(started, now())).line()
            day.report.insert(1, slept)  # right under the header: it qualifies every result below
            say(slept)
            if assertion is not None:
                assertion.release()
            (logs / "report.txt").write_text("\n".join(day.report) + "\n", encoding="utf-8")
            say(f"report {logs / 'report.txt'}")
        finally:
            for number, handler in held.items():
                signal.signal(number, handler)


def lock(root: Path) -> int:
    """One daily run at a time per repository: an exclusive lock in its git folder, held until the process ends."""
    path = Path(package.git(root, "rev-parse", "--path-format=absolute", "--git-common-dir")) / LOCK
    handle = os.open(path, os.O_RDWR | os.O_CREAT, 0o600)
    try:
        fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError as error:
        os.close(handle)
        raise package.PackageError("another ./arcanum daily is running") from error
    return handle


def agent_script(root: Path, command: str) -> str:
    """The zsh script of a launchd agent that runs `./arcanum COMMAND` from its own fresh worktree of origin/main.
    launchd's stop signals only this shell (ARC-DEV-3769), so the fetch and the command run as background children the
    shell passes the stop on to and waits for; the shell then removes its own worktree. The checkout stays in the
    foreground, so a stop waits for it: a signal to `git worktree add` alone would leave the git that writes the files
    running while the folder is removed."""
    return (
        'stop=0; child=; W=; code=0; '
        'trap \'stop=1; [ -n "$child" ] && kill -TERM "$child" 2>/dev/null\' TERM HUP INT QUIT; '
        # run a step: not at all once stopped; INT and QUIT as in the foreground (a background child would ignore them);
        # a wait that a trapped signal cut short is taken up again until the child has ended
        'step() { [ $stop = 0 ] || return 143; (trap - INT QUIT; exec "$@") & child=$!; '
        '[ $stop = 0 ] || kill -TERM $child 2>/dev/null; '
        'wait $child; code=$?; while kill -0 $child 2>/dev/null; do wait $child; code=$?; done; child=; return $code; }; '
        f'REPO={shlex.quote(str(root))}; step git -C "$REPO" fetch origin main -q || '
        f'{{ [ $stop = 0 ] || echo "{command} agent: stopped during the fetch"; exit 1; }}; '
        'W=$(mktemp -d "${TMPDIR:-/tmp}/arcanum-launch.XXXXXX") || exit 1; '
        'if git -C "$REPO" worktree add --detach -q "$W/wt" origin/main; then '
        f'cd "$W/wt" && step /usr/bin/caffeinate -i ./arcanum {command}; code=$?; else code=1; fi; '
        'cd /; [ -e "$W/wt" ] && git -C "$REPO" worktree remove --force "$W/wt"; rm -rf "$W"; '
        f'if [ $stop = 1 ]; then if [ -e "$W" ]; then echo "{command} agent: stopped, could not remove $W"; '
        f'else echo "{command} agent: stopped, its worktree is removed"; fi; fi; exit $code')


def agent_plist(root: Path, environ: dict[str, str], *, label: str, command: str, schedule: dict[str, object]) -> bytes:
    """The launchd agent that runs `./arcanum COMMAND` on `schedule`: from a fresh worktree of origin/main, so the command
    itself is never stale, under caffeinate; it logs to ~/Library/Logs/arcanum-COMMAND.log."""
    log = str(Path.home() / f"Library/Logs/arcanum-{command}.log")
    return plistlib.dumps({
        "Label": label,
        "ProgramArguments": ["/bin/zsh", "-c", agent_script(root, command)],
        **schedule,
        "ExitTimeOut": EXIT_SECONDS,
        "EnvironmentVariables": {"PATH": environ.get("PATH", "/usr/local/bin:/opt/homebrew/bin:/usr/bin:/bin"), "HOME": str(Path.home())},
        "StandardOutPath": log,
        "StandardErrorPath": log,
        "RunAtLoad": False,
    })


def launchd_plist(root: Path, environ: dict[str, str]) -> bytes:
    """The daily's launchd agent, every day at HOUR:00 (ARC-DEV-3784)."""
    return agent_plist(root, environ, label=LABEL, command="daily", schedule={"StartCalendarInterval": {"Hour": HOUR, "Minute": 0}})


def configure(command: argparse.ArgumentParser) -> None:
    """The `./arcanum daily` arguments."""
    command.add_argument("--force", action="store_true", help="build even when both packages were made by daily from origin/main")
    command.add_argument("--no-fetch", action="store_true", help="use origin/main as it is, without fetching it first")
    command.add_argument("--keep-work", action="store_true", help="keep the temporary worktree for a look (until the next daily run)")
    command.add_argument("--dry-run", action="store_true", help="fetch, say whether it would build and print the steps; "
                         "run nothing else")
    command.add_argument("--print-launchd", action="store_true", help=f"print the launchd agent (every day at {HOUR:02d}:00) "
                         "for ~/Library/LaunchAgents/" + LABEL + ".plist and exit; the owner loads it")


def run(args: argparse.Namespace) -> int:
    if args.print_launchd:
        sys.stdout.write(launchd_plist(package.main_checkout(), dict(os.environ)).decode("utf-8"))
        return PASS

    stops: list[int] = []

    def stopped(number: int, _frame: object) -> None:
        stops.append(number)
        for other in (signal.SIGTERM, signal.SIGHUP, signal.SIGQUIT):  # once: a second stop must not cut the cleanup short
            signal.signal(other, signal.SIG_IGN)
        raise package.PackageError(f"stopped by signal {number}")
    # A stop (SIGTERM, SIGHUP, SIGQUIT) unwinds like an error, so the step and the temporary worktree go (ARC-DEV-2243:
    # a step is outside the terminal's process group, so it ends only because this command stops it).
    for number in (signal.SIGTERM, signal.SIGHUP, signal.SIGQUIT):
        signal.signal(number, stopped)
    try:
        root = package.main_checkout()
        handle = lock(root) if not args.dry_run else None
        try:
            output = root / "artifacts" / "packages"
            try:
                return daily(root=root, output=output, fetch=not args.no_fetch, force=args.force, keep_work=args.keep_work, dry_run=args.dry_run)
            except KeyboardInterrupt:
                stops.append(signal.SIGINT)
                raise
            finally:  # also after a day that could not start, such as one without a network: the disk fills all the same
                if not args.dry_run and not stops:
                    data_report(output, dict(os.environ), run_logged)
        finally:
            if handle is not None:
                os.close(handle)
    except package.PackageError as error:
        print(f"DAILY FAIL {error}", file=sys.stderr)
        return FAIL
