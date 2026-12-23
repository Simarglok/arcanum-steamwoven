"""ARC-DEV-5512: two steps of one `./arcanum smoke pr` at once.

`run_queue.run` owns the signals of its process, so each step runs in a worker process of its own (`python -m
tools.local_dev.smoke_pair`), which takes its own place in the launch queue and prints as before; its lines come back with
the step's name in front. The queue decides whether the second step may start (run_queue._second_blocker): this module only
offers it. A stop of the smoke is passed to the workers it started, by process id, and each worker stops its own run; a
worker whose smoke is gone (killed) stops while it waits for its turn; a viewer that already runs ends by itself. The rule is docs/workflow/toolchain.md#two-steps-at-once-arc-dev-5512.
"""
from __future__ import annotations

import json
import os
from pathlib import Path
import re
import signal
import subprocess
import sys
import threading
import time
from typing import Any, Callable, Sequence

from . import run_queue, start_check

ROOT = Path(__file__).resolve().parents[2]
RESULT = "ARCANUM_SMOKE_WORKER_LOG "  # the worker's line that names its log, not shown
EXIT = "ARCANUM_SMOKE_WORKER_EXIT "  # its last line: the run's exact exit code (a process status cannot say -6, a crashed viewer)
WORKER = (sys.executable, "-B", "-m", "tools.local_dev.smoke_pair")


class Pair:
    """Runs steps in worker processes. Used as the `runner` of smoke.execute from two threads."""

    def __init__(self, say: Callable[[str], None], worker: Sequence[str] = WORKER) -> None:
        self.say, self.worker = say, tuple(worker)
        self.name = f"{os.getpid()}-{time.time():.3f}"
        self.stopped: int | None = None
        self.queued = threading.Event()  # the first step has its ticket (or will never get one)
        self._children: dict[int, subprocess.Popen[str]] = {}
        self._lock = threading.RLock()  # the signal handler runs in the main thread, which may hold it

    def __call__(self, kind: str, command: Sequence[str], *, label: str, timeout: float | None, quiet: bool,
                 start: start_check.StartCheck | None, log_sink: Callable[[Path], None], estimate: float | None = None) -> int:
        request = {"kind": kind, "command": list(command), "label": label, "timeout": timeout, "quiet": quiet,
                   "estimate": estimate, "pair": self.name, "parent": os.getpid(),
                   "start": None if start is None else {"start": start.start.pattern, "failure": start.failure.pattern,
                                                        "seconds": start.seconds, "expected": start.expected}}
        with self._lock:
            if self.stopped is not None:
                self.queued.set()
                return 128 + self.stopped
            child = subprocess.Popen([*self.worker, json.dumps(request)], cwd=ROOT, stdin=subprocess.DEVNULL,
                                     stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace")
            self._children[child.pid] = child
        if self.stopped is not None:  # a stop between the check and the table: stop() did not see this worker
            self._signal(child, self.stopped)
        exact: int | None = None
        assert child.stdout is not None
        with child.stdout:
            for line in child.stdout:
                line = line.rstrip("\n")
                if line.startswith(RESULT):
                    log_sink(Path(line[len(RESULT):]))
                    self.queued.set()
                elif line.startswith(EXIT):
                    exact = int(line[len(EXIT):])
                else:
                    self.say(f"[{label.removeprefix('smoke ')}] {line}")
        code = child.wait()
        self.queued.set()
        with self._lock:
            del self._children[child.pid]
        if self.stopped is not None:
            return 128 + self.stopped
        if exact is not None:
            return exact
        return code if code >= 0 else 128 - code  # a worker that was killed itself: a stopped run

    @staticmethod
    def _signal(child: subprocess.Popen[str], number: int) -> None:
        try:
            child.send_signal(number)  # by process id, and never to one that was already waited for
        except ProcessLookupError:
            pass

    def stop(self, number: int) -> None:
        """Pass a stop to every worker (once: a second signal must not cut their clean-up short)."""
        if self.stopped is not None:
            return
        self.stopped = number
        self.queued.set()
        for child in list(self._children.values()):
            self._signal(child, number)


def drive(pair: Pair, work: Callable[[int], None], hands: int = 2) -> None:
    """Run `work(hand)` in `hands` threads and wait for them, passing a stop signal to the workers meanwhile."""
    errors: list[BaseException] = []

    def hand(number: int) -> None:
        try:
            work(number)
        except BaseException as error:  # noqa: BLE001 - raised again below, in the main thread
            errors.append(error)
            pair.stop(signal.SIGTERM)

    previous = {number: signal.signal(number, lambda got, _frame: pair.stop(got)) for number in run_queue.STOP_SIGNALS}
    try:
        threads = [threading.Thread(target=hand, args=(number,), name=f"smoke-hand-{number}") for number in range(hands)]
        for thread in threads:
            thread.start()
        for thread in threads:
            while thread.is_alive():
                thread.join(0.2)
    finally:
        for number, handler in previous.items():
            signal.signal(number, signal.SIG_DFL if handler is None else handler)
    if errors:
        raise errors[0]


def watched_sleep(parent: int, sleep: Callable[[float], None] = time.sleep) -> Callable[[float], None]:
    """The queue's sleep of a worker: when the smoke that started it is gone, the worker's run is stopped like with Ctrl-C."""
    def wait(seconds: float) -> None:
        if os.getppid() != parent:
            raise KeyboardInterrupt
        sleep(seconds)
    return wait


def main(argv: Sequence[str]) -> int:
    request: dict[str, Any] = json.loads(argv[0])
    given = request["start"]
    check = None if given is None else start_check.StartCheck(re.compile(given["start"]), re.compile(given["failure"]),
                                                              given["seconds"], given["expected"])
    code = run_queue.run(request["kind"], request["command"], label=request["label"], timeout=request["timeout"],
                         quiet=request["quiet"], start=check, estimate=request["estimate"], pair=request["pair"],
                         sleep=watched_sleep(request["parent"]), log_sink=lambda log: print(f"{RESULT}{log}", flush=True))
    print(f"{EXIT}{code}", flush=True)
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
