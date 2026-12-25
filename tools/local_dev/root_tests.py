"""ARC-DEV-5855: `./arcanum smoke root-tests`, the root solution's .NET tests on the Mac, recorded for `smoke verify-pr`.

For a merge GitHub runs them (github_tests.py). This is the same restore, build and test through the launch queue for the time GitHub gives
no answer. It writes a line into the journal of the smoke steps, as `smoke viewer-tests` does, and fails when a test project under tests/
gave no result. The rule is docs/workflow/toolchain.md#tests-on-github-arc-dev-5855.
"""
from __future__ import annotations

import argparse
from pathlib import Path
from typing import Callable

from . import github_compare, github_tests, run_queue, smoke_history, viewer_tests

STEP = github_tests.ROOT_TESTS
SOLUTION = "Arcanum.Steamwoven.sln"


def command() -> list[str]:
    script = (f'"$0" restore {SOLUTION} --locked-mode -v q && "$0" build {SOLUTION} --no-restore -v q --nologo && '
              f'"$0" test {SOLUTION} --no-build --filter "{viewer_tests.FILTER}" -v q --nologo --logger "console;verbosity=minimal"')
    return ["/bin/sh", "-c", script, viewer_tests.dotnet()]


def complete(log: Path | None) -> str | None:
    """What a green run's log lacks, or None."""
    try:
        text = log.read_text(encoding="utf-8", errors="replace") if log else ""
    except OSError:
        text = ""
    return "; ".join(github_tests.missing_results(github_compare.counts(text), github_tests.projects(STEP))) or None


def run(_: argparse.Namespace, runner: Callable[..., int] = run_queue.run) -> int:
    return viewer_tests.execute(runner, step=STEP, command=command(), judge=complete)
