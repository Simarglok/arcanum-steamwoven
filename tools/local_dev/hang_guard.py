"""How long a test of this folder waits for something that must happen before it fails: a guard against a hang, never a measure.

One constant for all of them: a process that starts in a tenth of a second took more than 3 on a loaded Mac, and the night build of
2026-12-31 was lost to such a wait. A passing test never waits this long, so the length costs nothing. A time that is itself what a
test checks (a limit the program must keep) is a number in that test, with a comment that says so.
"""
from __future__ import annotations

HANG_GUARD_SECONDS = 60.0
