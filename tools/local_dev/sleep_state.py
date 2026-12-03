"""ARC-DEV-3739: whether a long run of the Mac overlapped system sleep, and the power assertion held against it.

The 2026-12-02 daily ran its smoke while the lid was closed on battery: macOS was asleep and woke only for short dark
wakes, in which window runs hardly advanced and the audio device took no samples. `./arcanum daily` holds a
`caffeinate` assertion while it runs, which holds off idle sleep (and, on AC power, system sleep) but not the sleep of
a closed lid on battery, so it also reads macOS's power log at its end and says in its report when the run overlapped
sleep or dark wake. Reading and holding change no power setting. The rule is
docs/workflow/packaging.md#daily-package-build-arc-dev-062.

ARC-DEV-3777: every other queued run (`./arcanum run`, each smoke step) is marked the same way. A read of the whole power
log costs seconds, so a run is watched with cheap readings (Watch) and the log is read only when they show something.
The rule is docs/workflow/toolchain.md#sleep-during-a-queued-run-arc-dev-3777.
"""
from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime
import re
import subprocess
import threading
import time
from typing import Any, Callable

LOG_COMMAND = ("/usr/bin/pmset", "-g", "log")
STATE_COMMAND = ("/usr/bin/pmset", "-g", "systemstate")  # instant, unlike the log
STATE_PREFIX = "Current System Capabilities are:"
STATE_SECONDS = 10.0
SAMPLE_SECONDS = 30.0  # how often a watched run asks whether the Mac is fully awake
SLEPT_SECONDS = 1.0  # the two clocks are read one after the other: anything below this is no sleep
# caffeinate holds its assertions as long as its utility runs; `cat` ends when the pipe to it closes, which release()
# does and which the kernel does when the holder dies, so no signal is sent and nothing outlives the run.
HOLD_COMMAND = ("/usr/bin/caffeinate", "-i", "-s", "/bin/cat")
HELD = ("power assertion held (caffeinate -i -s): no idle sleep, on AC power no system sleep; a closed lid on battery "
        "still sleeps")
READ_SECONDS = 60.0  # a week's log reads in a few seconds
RELEASE_SECONDS = 10.0
AWAKE, DARK, ASLEEP = "awake", "dark wake", "asleep"
LINE = re.compile(r"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d [+-]\d{4}) ([^\t]*)\t?(.*)$")


@dataclass(frozen=True)
class Transition:
    at: datetime
    before: str | None  # the state this line says the Mac left, when it says one
    state: str


@dataclass(frozen=True)
class Overlap:
    """What the power log says of one run. `unknown` is why it cannot say that the run did not sleep."""
    asleep_seconds: int = 0
    dark_seconds: int = 0
    first: datetime | None = None  # when the run was first not fully awake
    run_seconds: int = 0
    unknown: str | None = None

    @property
    def slept(self) -> bool:
        return self.first is not None

    def line(self) -> str:
        """The report's line."""
        if self.slept:
            assert self.first is not None
            return (f"WARNING sleep: this run overlapped system sleep from {self.first:%Y-%m-%d %H:%M:%S %z}: asleep "
                    f"{self.asleep_seconds} s, in dark wake {self.dark_seconds} s of {self.run_seconds} s; its results "
                    "and timings cannot be trusted")
        if self.unknown:
            return f"WARNING sleep: unknown whether this run overlapped system sleep: {self.unknown}"
        return "sleep: none during this run (macOS power log)"


def transition(line: str) -> Transition | None:
    """The change of the Mac's power state in one line of `pmset -g log`, else None."""
    found = LINE.match(line)
    if not found:
        return None
    domain, message = found.group(2).strip(), found.group(3)
    if domain == "Sleep":
        before, state = None, DARK if message.startswith("Entering DarkWake") else ASLEEP
    elif domain == "DarkWake":
        before, state = ASLEEP, DARK
    elif domain == "Wake":
        before, state = DARK if message.startswith("DarkWake to FullWake") else ASLEEP, AWAKE
    elif domain == "Start":  # powerd started: the Mac booted
        before, state = None, AWAKE
    else:
        return None
    try:
        at = datetime.strptime(found.group(1), "%Y-%m-%d %H:%M:%S %z")
    except ValueError:
        return None
    return Transition(at, before, state)


def assess(log: str, start: datetime, end: datetime) -> Overlap:
    """How long between `start` and `end` (aware times) the power log has the Mac asleep or in dark wake. A log that does
    not reach back to `start` is unknown unless it shows sleep within the run."""
    start, end = start.replace(microsecond=0), end.replace(microsecond=0)  # the log counts whole seconds
    run = max(0, int((end - start).total_seconds()))
    earliest: datetime | None = None
    changes: list[Transition] = []
    for line in log.splitlines():
        if earliest is None:
            found = LINE.match(line)
            if found:
                try:
                    earliest = datetime.strptime(found.group(1), "%Y-%m-%d %H:%M:%S %z")
                except ValueError:
                    pass
        change = transition(line)
        if change:
            changes.append(change)
    if earliest is None:
        return Overlap(run_seconds=run, unknown="the power log holds no dated line")
    changes.sort(key=lambda change: change.at)  # stable: lines of one second keep the log's order
    state: str | None = None
    within: list[Transition] = []
    for change in changes:
        if change.at <= start:
            state = change.state
        elif change.at <= end:
            within.append(change)
    if state is None:  # no change before the run: the first one in it may say what it left
        state = (within[0].before if within else None) or AWAKE
    spent = {ASLEEP: 0, DARK: 0, AWAKE: 0}
    first = start if state != AWAKE else None
    since = start
    for change in within:
        spent[state] += int((change.at - since).total_seconds())
        state, since = change.state, change.at
        if first is None and state != AWAKE:
            first = change.at
    spent[state] += int((end - since).total_seconds())
    unknown = "the power log does not reach back to the run's start" if first is None and earliest > start else None
    return Overlap(spent[ASLEEP], spent[DARK], first, run, unknown)


def read_log(call: Callable[..., Any] = subprocess.run) -> str | None:
    """The Mac's power log, or None when it cannot be read. Never raises."""
    try:
        result = call(list(LOG_COMMAND), stdin=subprocess.DEVNULL, capture_output=True, text=True, errors="replace",
                      timeout=READ_SECONDS)
    except (OSError, subprocess.SubprocessError):
        return None
    return result.stdout if result.returncode == 0 else None


def overlap(start: datetime, end: datetime, read: Callable[[], str | None] | None = None) -> Overlap:
    log = (read or read_log)()
    if log is None:
        return Overlap(run_seconds=max(0, int((end - start).total_seconds())), unknown="pmset -g log could not be read")
    return assess(log, start, end)


class Assertion:
    """The held assertion, or why none is held."""

    def __init__(self, child: Any, line: str) -> None:
        self.child, self.line = child, line

    def release(self) -> None:
        """Close the pipe, so the holder ends; one that does not end in time still ends when this process does."""
        if self.child is None:
            return
        child, self.child = self.child, None
        try:
            child.stdin.close()
            child.wait(RELEASE_SECONDS)
        except (OSError, subprocess.SubprocessError):
            pass


def hold(start: Callable[..., Any] = subprocess.Popen) -> Assertion:
    """Hold the assertion until release(). Never raises: a run without it goes on and the report says so."""
    try:
        # Its own session: a Ctrl+C in the terminal must not drop the assertion while the run still stops its step.
        child = start(list(HOLD_COMMAND), stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                      start_new_session=True)
    except OSError as error:
        return Assertion(None, f"WARNING power assertion NOT held: {error}")
    return Assertion(child, HELD)


def slept_clock() -> float | None:
    """Seconds the Mac has been asleep since it booted: the clock that counts through sleep less the one that stops.
    None where Python has no such pair (not macOS)."""
    try:
        return time.clock_gettime(time.CLOCK_MONOTONIC_RAW) - time.clock_gettime(time.CLOCK_UPTIME_RAW)
    except (AttributeError, OSError):
        return None


def fully_awake(call: Callable[..., Any] = subprocess.run) -> bool | None:
    """Whether the Mac is fully awake now (a dark wake has no graphics), None when it cannot be asked. Never raises."""
    try:
        result = call(list(STATE_COMMAND), stdin=subprocess.DEVNULL, capture_output=True, text=True, errors="replace",
                      timeout=STATE_SECONDS)
    except (OSError, subprocess.SubprocessError):
        return None
    if result.returncode != 0:
        return None
    for line in result.stdout.splitlines():
        if line.startswith(STATE_PREFIX):
            return "Graphics" in line[len(STATE_PREFIX):].split()
    return None


class Watch:
    """Cheap readings over one run, from its construction to finish(): the sleep clock at both ends, and whether the Mac
    is fully awake at both ends and every SAMPLE_SECONDS between (a dark wake the Mac never slept in)."""

    def __init__(self, clock: Callable[[], float | None] | None = None,
                 awake: Callable[[], bool | None] | None = None, interval: float = SAMPLE_SECONDS) -> None:
        self.clock, self.awake = clock or slept_clock, awake or fully_awake
        self.dark = False
        self.began = self.clock()
        self.done = threading.Event()
        self._sample()
        self.thread = threading.Thread(target=self._run, args=(interval,), daemon=True)
        self.thread.start()

    def _sample(self) -> None:
        if self.awake() is False:
            self.dark = True

    def _run(self, interval: float) -> None:
        while not self.done.wait(interval):
            self._sample()

    def finish(self, start: datetime, end: datetime, read: Callable[[], str | None] | None = None) -> str | None:
        """The warning line of the run between `start` and `end`, None when nothing says it overlapped sleep or dark
        wake. The power log is read only when the readings show something."""
        self.done.set()
        self.thread.join(STATE_SECONDS)
        self._sample()
        ended = self.clock()
        slept = 0.0 if self.began is None or ended is None else ended - self.began
        if slept < SLEPT_SECONDS and not self.dark:
            return None
        found = overlap(start, end, read)
        if found.slept:
            return found.line()
        if slept >= SLEPT_SECONDS:
            return (f"WARNING sleep: the Mac's clocks say it slept {slept:.0f} s during this run (the power log: "
                    f"{found.unknown or 'shows none'}); its results and timings cannot be trusted")
        return found.line() if found.unknown else None
