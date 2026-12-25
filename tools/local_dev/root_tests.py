"""ARC-DEV-5855, ARC-DEV-5856: the checks of the Mac that `smoke verify-pr` reads, each run through the launch queue and recorded.

    ./arcanum smoke mac-tests       every merge: the tooling tests that stay on the Mac (tooling_places.MAC_ONLY)
    ./arcanum smoke root-tests      only when GitHub gives no answer: the root solution's .NET tests
    ./arcanum smoke tooling-tests   only when GitHub gives no answer: every tooling test, the dat probe and the oracle self-tests

For a merge GitHub runs the rest (github_tests.py). A run writes a line into the journal of the smoke steps, as `smoke viewer-tests` does,
and fails when a part it must run gave no result. The rule is docs/workflow/toolchain.md#tests-on-github-arc-dev-5855.
"""
from __future__ import annotations

import argparse
from pathlib import Path
import sys
from typing import Callable

from . import github_compare, github_tests, run_queue, smoke_history, tooling_places, viewer_tests

STEP, MAC_TESTS, TOOLING_TESTS = github_tests.ROOT_TESTS, "mac-tests", "tooling-tests"
SOLUTION = "Arcanum.Steamwoven.sln"


def command(step: str = STEP) -> list[str]:
    if step == MAC_TESTS:
        return [sys.executable, "-B", "tools/local_dev/run_tests.py", "--on", tooling_places.MAC]
    if step == TOOLING_TESTS:
        script = ('"$0" -B tools/research/dat_probe.py --self-test && "$0" -B tools/original-oracle/oracle.py --self-test && '
                  f'"$0" -B tools/local_dev/run_tests.py --on {tooling_places.ALL}')
        return ["/bin/sh", "-c", script, sys.executable]
    script = (f'"$0" restore {SOLUTION} --locked-mode -v q && "$0" build {SOLUTION} --no-restore -v q --nologo && '
              f'"$0" test {SOLUTION} --no-build --filter "{viewer_tests.FILTER}" -v q --nologo --logger "console;verbosity=minimal"')
    return ["/bin/sh", "-c", script, viewer_tests.dotnet()]


def complete(log: Path | None, step: str = STEP) -> str | None:
    """What a green run's log lacks, or None."""
    try:
        text = log.read_text(encoding="utf-8", errors="replace") if log else ""
    except OSError:
        text = ""
    if step == STEP:
        return "; ".join(github_tests.missing_results(github_compare.counts(text), github_tests.projects(STEP))) or None
    places = (tooling_places.MAC,) if step == MAC_TESTS else tuple(tooling_places.PLACES)
    return "; ".join(github_tests.missing_modules(text, [name for place in places for name in github_tests.wanted_results(place)])) or None


def run(args: argparse.Namespace, runner: Callable[..., int] = run_queue.run) -> int:
    step = getattr(args, "target", STEP)
    return viewer_tests.execute(runner, step=step, command=command(step), judge=lambda log: complete(log, step))
