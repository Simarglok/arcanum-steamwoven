"""How long a test of this folder waits for something that must happen before it fails: a guard against a hang, never a measure.

One constant for all of them: a process that starts in a tenth of a second took more than 3 on a loaded Mac, and the night build of
2026-12-31 was lost to such a wait. A passing test never waits this long, so the length costs nothing. A time that is itself what a
test checks (a limit the program must keep) is a number in that test, with a comment that says so.

Such a short limit must not hold the start of a process either. `started_popen` lets a program under test begin its limit only once
its command has made a gate file, `started` is how a Python command makes it, and `GATED_LIMIT` does the same for an `./arcanum run`.
"""
from __future__ import annotations

from collections.abc import Callable
from pathlib import Path
import subprocess
import time

HANG_GUARD_SECONDS = 60.0
# The arguments of `sys.executable` before the script of a wrapper process whose limits are gated: "-c", GATED_LIMIT, repository, gate
GATED_LIMIT = ("import runpy, sys; sys.path.insert(0, sys.argv.pop(1)); from tools.local_dev import hang_guard, run_queue\n"
               "gate, supervise = sys.argv.pop(1), run_queue._supervise\n"
               "def gated(child, *args, **options):\n"
               "    hang_guard.await_gate(child, gate)\n"
               "    return supervise(child, *args, **options)\n"
               "run_queue._supervise = gated; sys.argv.pop(0); runpy.run_path(sys.argv[0], run_name='__main__')")


def started(gate: Path | str) -> str:
    """The Python statement with which a command says that it runs. What it printed (and flushed) before is there when the limit begins."""
    return f"open({str(gate)!r}, 'w').close()"


def await_gate(child: subprocess.Popen, gate: Path | str) -> None:
    """Return once `gate` exists or `child` has ended; after the hang guard too, and the limit of the test then ends the child."""
    deadline = time.monotonic() + HANG_GUARD_SECONDS
    while not Path(gate).exists() and child.poll() is None and time.monotonic() < deadline:
        time.sleep(0.01)


def started_popen(gate: Path | str) -> Callable[..., subprocess.Popen]:
    """A `subprocess.Popen` for `patch.object` that returns only once its command has made `gate`: a limit counted from its return
    holds no process start."""
    popen = subprocess.Popen

    def start(*args, **options) -> subprocess.Popen:
        child = popen(*args, **options)
        await_gate(child, gate)
        return child
    return start
