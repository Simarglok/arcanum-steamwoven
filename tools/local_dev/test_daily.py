"""ARC-DEV-062: ./arcanum daily skips an already packaged main, runs the root checks, the smoke chain and both packages from
a fresh worktree of origin/main, and makes no package when anything failed; fake runner, synthetic git repo."""
from __future__ import annotations

from contextlib import redirect_stdout
from datetime import datetime, timezone
import io
import os
import re
from pathlib import Path
import runpy
import signal
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from typing import Callable
from unittest import mock

from tools import docs_check
from tools.local_dev import daily, package, run_queue, smoke
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

REPO = Path(__file__).resolve().parents[2]
SMOKE_PASS = """SMOKE settings folder /tmp/arcanum-smoke-x
SMOKE step build kind=dotnet
PASS exit=0 ran=20s lines=10 log=/q/run-1-dotnet.log
SMOKE step crash-site kind=window
PASS exit=0 ran=94s lines=900 log=/q/run-2-window.log
SMOKE summary
  build       PASS exit=0
  crash-site  PASS exit=0
  main        PASS exit=0
  town        PASS exit=0
SMOKE PASS 4 of 4 steps passed
"""
SMOKE_FAIL = """SMOKE step build kind=dotnet
PASS exit=0 ran=20s lines=10 log=/q/run-1-dotnet.log
SMOKE step town kind=window
ARCANUM_QUEUE start ticket=4 kind=window waited=0s
FAIL exit=1 ran=60s lines=700 log=/q/run-4-window.log
first error at line 650 of 700 (1 error line(s)):
  ARC-RENDER smoke FAIL stage=Upload code=RenderFailure
SMOKE step ruins kind=window
FAIL exit=125 ran=60s lines=3 log=/q/run-5-window.log
SMOKE summary
  build       PASS exit=0
  crash-site  PASS exit=0
  main        PASS exit=0
  town        FAIL exit=1
  ruins       FAIL exit=125
SMOKE FAIL 3 of 5 steps passed
SMOKE settings folder kept: /tmp/arcanum-smoke-x
"""
AWAKE_LOG = "2026-10-28 09:00:00 +0000 Wake                \tWake from Deep Idle [CDNVA] : due to lid\n"
# The daily of 2026-10-29 04:00 UTC started while the lid was closed on battery: only dark wakes until the morning.
DARK_LOG = ("2026-10-29 03:00:00 +0000 Sleep               \tEntering Sleep state due to 'Clamshell Sleep' Using Batt\n"
            "2026-10-29 03:30:00 +0000 DarkWake            \tDarkWake from Deep Idle [CDNP] : due to rtc/SleepService\n")
SMOKE_BUILD_FAIL = """SMOKE summary
  build  FAIL exit=1
  not run: import, crash-site, main
SMOKE FAIL 0 of 4 steps passed
"""


class SmokeSummaryTests(unittest.TestCase):
    def test_a_passing_chain_names_its_smokes(self) -> None:
        result = daily.parse_smoke(SMOKE_PASS, 0)
        self.assertEqual((result.passed, result.failed, result.not_run), (["build", "crash-site", "main", "town"], [], []))
        self.assertIsNone(result.failure)
        self.assertEqual(result.line(), "PASS (crash-site, main, town)")

    def test_hd_readbacks_the_chain_left_out_are_kept_for_the_report(self) -> None:
        skipped = f"{smoke.HD_SKIPPED}: no HD pack"
        text = SMOKE_PASS.replace("SMOKE PASS 4 of 4", f"  {skipped}\nSMOKE PASS 4 of 4")
        result = daily.parse_smoke(f"{skipped}\n{text}", 0)
        self.assertEqual(result.skipped, [skipped])
        self.assertIsNone(result.failure)  # a machine without a pack still packages
        self.assertEqual(daily.parse_smoke(SMOKE_PASS, 0).skipped, [])

    def test_failed_smokes_block_and_keep_each_steps_run_log_and_first_error(self) -> None:
        result = daily.parse_smoke(SMOKE_FAIL, 1)
        self.assertEqual(result.failed, ["town", "ruins"])
        self.assertEqual(result.failure, "smoke failed: town, ruins")
        self.assertEqual(result.details["town"], ["FAIL exit=1 ran=60s lines=700 log=/q/run-4-window.log",
                                                  "first error at line 650 of 700 (1 error line(s)):",
                                                  "  ARC-RENDER smoke FAIL stage=Upload code=RenderFailure"])
        self.assertEqual(result.details["ruins"], ["FAIL exit=125 ran=60s lines=3 log=/q/run-5-window.log"])

    def test_a_failed_viewer_build_a_stopped_chain_or_no_summary_blocks(self) -> None:
        result = daily.parse_smoke(SMOKE_BUILD_FAIL, 1)
        self.assertEqual(result.not_run, ["import", "crash-site", "main"])
        self.assertIn("viewer build failed", result.failure or "")
        self.assertIn("stopped", daily.parse_smoke(SMOKE_PASS, 130).failure or "")
        self.assertIn("no summary", daily.parse_smoke("Traceback ...\n", 1).failure or "")
        self.assertIn("smoke failed: exit 1", daily.parse_smoke(SMOKE_PASS, 1).failure or "")


class FailureLinesTests(unittest.TestCase):
    def test_the_headers_stay_and_only_the_context_is_cut(self) -> None:
        context = [f"  context {number}" for number in range(40)]
        lines = ["noise", "FAIL exit=1 ran=60s lines=900 log=/q/run-4-window.log",
                 "first error at line 10 of 900 (2 error line(s)):", *context,
                 "last error (line 890): ARC smoke FAIL stage=Upload code=RenderFailure"]
        shown = daily.failure_lines(lines)
        self.assertEqual(shown[:2], lines[1:3])
        self.assertEqual(shown[2:2 + daily.CONTEXT_LINES], context[:daily.CONTEXT_LINES])
        self.assertEqual(shown[-1], lines[-1])
        self.assertEqual(len(shown), 3 + daily.CONTEXT_LINES)

    def test_a_plain_tail_shows_its_end_and_output_without_a_summary_its_last_lines(self) -> None:
        tail = [f"line {number}" for number in range(40)]
        shown = daily.failure_lines(["FAIL exit=1 ran=1s lines=40 log=/q/x.log", "no error line found; the last 40 lines:", *tail])
        self.assertEqual(shown[2:], tail[-daily.CONTEXT_LINES:])
        self.assertEqual(daily.failure_lines(["a", "", *tail]), tail[-daily.CONTEXT_LINES:])


class DailyTests(unittest.TestCase):
    def setUp(self) -> None:
        patched = mock.patch.object(daily.run_queue, "playing_state", return_value=None); patched.start(); self.addCleanup(patched.stop)  # ARC-DEV-2902: never the live owner-playing state (game process, real queue folder)
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name).resolve()
        self.repo = self.root / "repo"
        self.repo.mkdir()
        self.tmp = self.root / "tmp"
        self.tmp.mkdir()
        patched = mock.patch.object(daily.tempfile, "gettempdir", return_value=str(self.tmp)); patched.start(); self.addCleanup(patched.stop)
        environment = dict(os.environ, GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t",
                           GIT_COMMITTER_DATE="2026-10-29T12:00:00Z", GIT_AUTHOR_DATE="2026-10-29T12:00:00Z")

        def git(*arguments: str) -> None:
            subprocess.run(["git", *arguments], cwd=self.repo, check=True, capture_output=True, env=environment)
        git("init", "-q", "-b", "main")
        (self.repo / "tracked.txt").write_text("x\n")
        git("add", "tracked.txt"); git("commit", "-qm", "c")
        git("update-ref", "refs/remotes/origin/main", "HEAD")
        self.commit = subprocess.check_output(["git", "-C", str(self.repo), "rev-parse", "HEAD"], text=True).strip()
        self.output = self.repo / "artifacts" / "packages"
        reports = self.output / "macos" / "reports"
        reports.mkdir(parents=True)
        (reports / "bug-1.txt").write_text("player report\n")
        self.environ = {"HOME": str(self.root), "PATH": "/usr/bin:/bin", "DAT_ROOT": "/game", "ARC_HD_PACK": "/hd",
                        "ARCANUM_EXE": "/exe", "ARCANUM_LOCAL_HOME": "/home/arcanum", "DlgKeep": "1"}
        self.calls: list[tuple[str, tuple[str, ...], Path, dict[str, str], float | None]] = []
        self.codes: dict[str, int] = {}
        self.smoke_text = SMOKE_PASS
        self.installs = False  # whether a passing package step writes its BUILD.txt
        self.texts: dict[str, str] = {}
        quiet = mock.patch.object(daily, "say"); quiet.start(); self.addCleanup(quiet.stop)
        windows = mock.patch.object(daily.github_tests, "daily_lines", return_value=["windows-tests PASS commit w", "macos-tooling-tests PASS commit w"]); windows.start(); self.addCleanup(windows.stop)
        self.power_log: str | None = AWAKE_LOG  # ARC-DEV-3739: never the live power log or a real assertion
        self.released = 0
        for name, fake in (("read_log", lambda: self.power_log), ("hold", self.hold)):
            patched = mock.patch.object(daily.sleep_state, name, fake); patched.start(); self.addCleanup(patched.stop)

    def hold(self) -> object:
        def release() -> None:
            self.released += 1
        return mock.Mock(line=daily.sleep_state.HELD, release=release)

    def tearDown(self) -> None:
        self.temporary.cleanup()

    def runner(self, command, cwd, environment, log, minutes) -> int:
        name = log.stem
        self.calls.append((name, tuple(command), cwd, environment, minutes))
        if cwd != package.ROOT or name != "release":  # ARC-DEV-6398: a day without a build publishes from the running checkout
            self.assertTrue((cwd / "tracked.txt").is_file(), "each step runs in the fresh checkout of the commit")
        if name in ("package-mac", "package-win") and self.codes.get(name, 0) == 0 and self.installs:
            self.write_build({"package-mac": "macos", "package-win": "windows"}[name], self.commit)
        log.write_text(self.smoke_text if name == "smoke" else self.texts.get(name, f"{name} output\n"))
        if self.codes.get(name) == -1:
            raise package.PackageError("stopped by signal 15")
        return self.codes.get(name, 0)

    def run_daily(self, **options) -> int:
        settings = {"fetch": False, "force": False, "keep_work": False, "dry_run": False}
        settings.update(options)
        return daily.daily(root=self.repo, output=self.output, runner=self.runner, environ=self.environ,
                           now=lambda: datetime(2026, 10, 29, 4, 0, tzinfo=timezone.utc), **settings)

    def names(self) -> list[str]:
        return [name for name, *_ in self.calls]

    def report(self) -> str:
        return (self.output / "logs" / "daily" / "report.txt").read_text()

    def worktrees(self) -> int:
        listed = subprocess.check_output(["git", "-C", str(self.repo), "worktree", "list", "--porcelain"], text=True)
        return listed.count("worktree ")

    def write_build(self, folder: str, commit: str, map_smoke: str = "PASS (crash-site, main)") -> None:
        (self.output / folder).mkdir(parents=True, exist_ok=True)
        (self.output / folder / "BUILD.txt").write_text(f"commit {commit}\ndate 2026-10-29\nproduct x\nsmoke PASS\n"
                                                        f"map-smoke {map_smoke}\n")

    def test_the_report_names_the_last_scheduled_run_on_github(self) -> None:  # ARC-DEV-5856
        self.run_daily()
        self.assertIn("\nwindows-tests PASS commit w\nmacos-tooling-tests PASS commit w\n", self.report())

    def test_main_already_packaged_by_daily_on_both_platforms_is_skipped(self) -> None:
        self.write_build("macos", self.commit)
        self.write_build("windows", self.commit)
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertEqual(self.names(), ["release"])  # ARC-DEV-6398: it publishes them, or finds them published
        self.assertFalse((self.output / "logs" / "daily" / "dotnet.log").exists())

    def test_a_failed_publication_keeps_the_packages_and_the_next_day_repeats_it(self) -> None:  # ARC-DEV-6398
        self.installs, self.codes["release"] = True, 1
        self.texts["release"] = "RELEASE FAIL gh release create: no network\n"
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("RESULT FAIL release failed: packaged", self.report())
        self.assertIn("no network", self.report())
        self.assertNotIn("failed commit", self.report())
        self.assertEqual(daily.packaged_commit(self.output / "windows"), self.commit)
        self.calls.clear()
        self.assertEqual(self.run_daily(), daily.FAIL)  # still no network: said again, nothing built
        self.assertEqual(self.names(), ["release"])
        self.codes["release"], self.texts["release"] = 0, "RELEASE PASS published nightly-2026-10-30 https://x\n"
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertIn("RELEASE PASS published nightly-2026-10-30", self.report())
        self.assertIn("RESULT FAIL release failed", self.report())  # the report of the build stays above it

    def test_a_failed_linux_package_holds_nothing_back_and_is_told(self) -> None:  # ARC-DEV-7041
        self.installs = True
        for code in (1, package.HELD_EXIT, daily.run_queue.TIMEOUT_EXIT):
            self.codes = {"package-linux": code}
            self.assertEqual(self.run_daily(force=True), daily.PASS, code)
            self.assertEqual(self.names()[-4:], ["package-mac", "package-win", "package-linux", "release"])
            self.assertIn("WARNING no package linux of this commit: the release goes out without it", self.report())
            self.assertIn(f"RESULT PASS packaged {self.commit[:10]} for mac, win, WITHOUT linux", self.report())
            self.assertNotIn("failed commit", self.report())
            self.calls.clear()
        self.assertEqual(self.run_daily(), daily.PASS)  # the day is done: no build again for the one that failed
        self.assertEqual(self.names(), ["release"])
        limits = {name: daily.package_step(name, "c", "x").minutes for name in package.TARGETS}
        self.assertEqual(limits, {"mac": None, "win": None, "linux": daily.EXTRA_PACKAGE_MINUTES}, "one that hangs is stopped")
        self.calls.clear()
        self.codes, self.texts["release"] = {}, "RELEASE WARNING the linux package is left out, the others go on: x\nRELEASE PASS published t\n"
        self.assertEqual(self.run_daily(force=True), daily.PASS)
        self.assertIn("RELEASE WARNING the linux package is left out", self.report())
        self.assertIn("for mac, win, linux", self.report())

    def test_the_linux_package_is_not_tried_after_a_failed_one(self) -> None:  # ARC-DEV-7041
        self.codes = {"package-win": 1}
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertNotIn("package-linux", self.names())

    def test_only_a_green_day_with_both_packages_publishes(self) -> None:  # ARC-DEV-6398
        for name, code in (("dotnet", 1), ("smoke", 1), ("export-gates", 1), ("package-win", 1), ("package-win", package.HELD_EXIT)):
            self.codes = {name: code}
            self.run_daily(force=True)
            self.assertNotIn("release", self.names(), name)
            self.calls.clear()

    def test_a_red_day_repeats_the_publication_of_the_last_green_packages_only(self) -> None:  # ARC-DEV-6398
        self.write_build("macos", "1" * 40)
        self.write_build("windows", "1" * 40)
        self.codes["dotnet"] = 1
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.names()[-1], "release")
        self.assertNotIn("package-mac", self.names())
        self.calls.clear()
        self.assertEqual(self.run_daily(), daily.FAIL)  # the same red commit: no build, the publication again
        self.assertEqual(self.names(), ["release"])
        self.calls.clear()
        self.write_build("windows", "1" * 40, package.MAP_SMOKE_NOT_RUN)  # one made by hand
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.names(), [])
        self.write_build("windows", "2" * 40)  # of two commits
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.names(), [])
        self.write_build("windows", "1" * 40)
        for name in ("smoke", "export-gates"):  # a day that was stopped publishes nothing either
            self.codes = {name: 143}
            self.assertEqual(self.run_daily(force=True), daily.FAIL)
            self.assertNotIn("release", self.names(), name)
            self.calls.clear()
        self.codes = {"dotnet": 1}
        self.run_daily(force=True)
        self.calls.clear()
        with mock.patch.object(daily.run_queue, "playing_state", return_value={"since": 1.0, "until": None}):
            self.write_build("windows", "1" * 40)
            self.run_daily()
        self.assertEqual(self.names(), [])  # no upload beside a game

    def test_the_owner_playing_skips_the_day_even_with_force_and_records_nothing(self) -> None:  # ARC-DEV-2272
        with mock.patch.object(daily.run_queue, "playing_state", return_value={"since": 1.0, "until": None}):
            self.assertEqual(self.run_daily(force=True), daily.PASS)
            self.assertEqual(self.calls, [])
            self.assertFalse((self.output / "logs" / "daily").exists())  # no report: a skip is not a result
            self.assertEqual(self.run_daily(dry_run=True), daily.PASS)  # a dry run only lists the steps
        self.assertEqual(self.run_daily(), daily.PASS)  # the mode over: the day runs
        self.assertEqual(len(self.names()), 14)

    def test_one_platform_behind_a_package_made_by_hand_or_force_builds_again(self) -> None:
        self.write_build("macos", self.commit)
        self.write_build("windows", "0" * 40)
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertEqual(len(self.names()), 14)
        self.calls.clear()
        self.write_build("windows", self.commit, package.MAP_SMOKE_NOT_RUN)
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertEqual(len(self.names()), 14)
        self.calls.clear()
        self.write_build("windows", self.commit)
        self.assertEqual(self.run_daily(force=True), daily.PASS)
        self.assertEqual(len(self.names()), 14)

    def test_an_order_dependent_group_is_parsed_and_does_not_fail_the_chain(self) -> None:
        text = ("SMOKE summary\n  main          PASS exit=0\n  stages-main   ORDER exit=1\n"
                "  order-dependent: stages-main (fails only after other stages of its process; each of ai passes alone)\n"
                "SMOKE PASS 2 of 2 steps passed (1 order-dependent, each stage passes alone)\n")
        result = daily.parse_smoke(text, 0)
        self.assertEqual((result.passed, result.failed, result.failure), (["main"], [], None))
        self.assertEqual(result.order_steps, ["stages-main"])
        self.assertEqual(result.line(), "PASS (main) order-dependent (stages-main)")
        self.assertEqual(len(result.order_dependent), 1)

    def test_a_passing_day_checks_smokes_and_packages_the_same_commit_in_a_removed_worktree(self) -> None:
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertEqual(self.names(), ["dotnet", "dat-probe", "oracle", "local-dev", "docs-check", "self-test", "viewer-tests", "data-checks", "smoke", "export-gates",
                                        "package-mac", "package-win", "package-linux", "release"])
        commands = {name: command for name, command, *_ in self.calls}
        self.assertEqual(commands["dotnet"][:4], ("./arcanum", "run", "--kind", "dotnet"))
        self.assertIn("--locked-mode", commands["dotnet"][-1])
        self.assertIn('--filter "TestCategory!=RealData"', commands["dotnet"][-1])
        self.assertEqual(commands["smoke"], ("./arcanum", "smoke", "complete"))
        self.assertEqual(commands["package-mac"], ("./arcanum", "package", "mac", "--ref", self.commit, "--no-fetch",
                                                   "--map-smoke", "PASS (crash-site, main, town)", "--hold-while-playing"))
        self.assertEqual(commands["package-win"][2], "win")
        self.assertEqual(commands["local-dev"][1:], ("-B", "tools/local_dev/run_tests.py"))
        self.assertEqual(commands["self-test"], ("./arcanum", "smoke", "self-test", "--headless"))
        minutes = {name: limit for name, *_, limit in self.calls}
        self.assertEqual((minutes["dat-probe"], minutes["oracle"], minutes["smoke"]), (daily.CHECK_MINUTES, daily.CHECK_MINUTES, None))
        self.assertEqual((minutes["local-dev"], minutes["self-test"]), (daily.CHECK_MINUTES, None),
                         "the self-test takes its own places in the queue, whose limits hold")
        checkouts = {name: cwd for name, _, cwd, _, _ in self.calls}
        export = checkouts.pop("export-gates")  # ARC-DEV-3648: a second fresh worktree, clean whatever the steps left
        checkout = set(checkouts.values())
        self.assertEqual(len(checkout), 1)
        self.assertNotIn(export, checkout)
        self.assertEqual(export.parent, next(iter(checkout)).parent)
        self.assertFalse(export.parent.exists(), "the temporary worktrees are removed")
        self.assertEqual(self.worktrees(), 1)
        self.assertEqual(list(self.tmp.iterdir()), [])
        self.assertIn(f"commit {self.commit}", self.report())
        self.assertIn("RESULT PASS packaged", self.report())
        self.assertEqual((self.output / "macos" / "reports" / "bug-1.txt").read_text(), "player report\n")

    def test_a_stale_profiling_package_is_named_in_the_report_and_does_not_fail_the_day(self) -> None:  # ARC-DEV-3478
        self.write_build("macos-profiling", "1" * 40)
        (self.output / "macos-profiling" / package.PROFILING.installed).mkdir()
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertNotIn("package-profiling", self.names())
        lines = self.report().splitlines()
        self.assertIn("./arcanum package mac --profiling", lines[-4])
        self.assertIn("main 1111111111", lines[-4])
        self.assertTrue(lines[-1].startswith("RESULT PASS"))
        self.codes.update({"package-mac": 1, "package-win": 1})
        self.run_daily(force=True)
        self.assertNotIn("profiling", self.report(), "nothing was packaged, so there is nothing to be behind")

    def test_the_root_checks_run_without_the_owners_opt_in_variables_and_with_the_oracle_venv(self) -> None:
        self.run_daily()
        environments = {name: environment for name, _, _, environment, _ in self.calls}
        for name in ("dotnet", "dat-probe", "oracle", "local-dev", "docs-check", "self-test", "viewer-tests", "data-checks"):
            self.assertNotIn("DAT_ROOT", environments[name])
            self.assertNotIn("ARC_HD_PACK", environments[name])
            self.assertNotIn("ARCANUM_EXE", environments[name])
            self.assertEqual(environments[name]["ARCANUM_LOCAL_HOME"], "/home/arcanum")
        self.assertEqual(environments["oracle"]["ARCANUM_ORACLE_VENV"], str(self.repo / daily.ORACLE_VENV))
        self.assertEqual(environments["smoke"]["DAT_ROOT"], "/game", "the smoke runner drops them for the viewer itself")

    def test_failed_root_checks_still_run_the_smoke_and_block_the_packages(self) -> None:
        self.codes["oracle"] = self.codes["dotnet"] = 1
        self.texts["dotnet"] = ("ARCANUM_QUEUE start ticket=9 kind=dotnet waited=0s\nFAIL exit=1 ran=30s lines=80 log=/q/run-9-dotnet.log\n"
                                "first error at line 70 of 80 (1 error line(s)):\n  error CS1002: ; expected\n")
        self.texts["oracle"] = "oracle: installing the locked Unicorn failed (network or an unsupported platform)\n"
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.names(), ["dotnet", "dat-probe", "oracle", "local-dev", "docs-check", "self-test", "viewer-tests", "data-checks", "smoke", "export-gates"])
        report = self.report()
        self.assertIn("RESULT FAIL root checks failed (dotnet, oracle); smoke passed: no package", report)
        self.assertIn("smoke PASS exit=0", report)
        self.assertIn("smoke summary: passed build, crash-site, main, town", report)
        self.assertIn("  FAIL exit=1 ran=30s lines=80 log=/q/run-9-dotnet.log\n", report)
        self.assertIn("    error CS1002: ; expected\n", report)
        self.assertIn("  oracle: installing the locked Unicorn failed", report)
        self.assertNotIn("ARCANUM_QUEUE", report)
        self.assertEqual(report.count(f"failed commit {self.commit}"), 1)
        self.assertEqual(self.worktrees(), 1)

    def test_the_data_checks_show_their_findings_and_known_failures_in_the_report(self) -> None:  # ARC-DEV-5365
        self.texts["data-checks"] = "noise\nDATA-CHECKS KNOWN A.B: ARC-WORLD-1 (since 2026-12-23)\nDATA-CHECKS PASS 9 of 10 tests passed\n"
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertEqual({name: command for name, command, *_ in self.calls}["data-checks"], ("./arcanum", "smoke", "data-checks"))
        self.assertIn("  DATA-CHECKS KNOWN A.B: ARC-WORLD-1", self.report())
        self.codes["data-checks"] = 1
        self.texts["data-checks"] = "FAIL exit=1 ran=9s lines=40 log=/q/run-7-dotnet.log\nDATA-CHECKS FINDING C.D: lost 7:3\n"
        self.assertEqual(self.run_daily(force=True), daily.FAIL)
        self.assertIn("RESULT FAIL root checks failed (data-checks)", self.report())
        self.assertIn("  DATA-CHECKS FINDING C.D: lost 7:3", self.report())
        self.assertNotIn("package-mac", self.names()[-1:])

    def test_red_launcher_tests_or_self_test_alone_make_no_package(self) -> None:  # ARC-DEV-2237
        for name, text in (("local-dev", "LOCAL_DEV TESTS FAIL: 1/2 modules in 1s; failed: tools.local_dev.test_x\n"),
                           ("self-test", "FAIL exit=1 ran=9s lines=40 log=/q/run-7-quick.log\n")):
            with self.subTest(name):
                self.calls.clear()
                self.codes, self.texts = {name: 1}, {name: text}
                self.assertEqual(self.run_daily(force=True), daily.FAIL)
                self.assertIn("smoke", self.names())
                self.assertNotIn("package-mac", self.names())
                report = self.report()
                self.assertIn(f"RESULT FAIL root checks failed ({name}); smoke passed: no package", report)
                self.assertIn(f"  {text}", report)

    def test_only_a_passing_self_test_leaves_its_project_import_to_the_smoke(self) -> None:  # ARC-DEV-2237
        for code in (0, 1):
            with self.subTest(code=code):
                found: list[bool] = []

                def runner(command, cwd, environment, log, minutes) -> int:
                    imported = cwd / smoke.VIEWER / ".godot"
                    if log.stem == "self-test":
                        (imported / "mono").mkdir(parents=True)
                    if log.stem == "smoke":
                        found.append(imported.exists())
                    return self.runner(command, cwd, environment, log, minutes)

                self.codes = {"self-test": code}
                daily.daily(root=self.repo, output=self.output, runner=runner, environ=self.environ, fetch=False, force=True,
                            keep_work=False, dry_run=False, now=lambda: datetime(2026, 10, 29, 4, 0, tzinfo=timezone.utc))
                self.assertEqual(found, [code == 0])

    def test_the_daily_runs_every_root_check_of_the_agent_rules(self) -> None:  # ARC-DEV-2237: the lists drifted apart
        pages = {page: (REPO / page).read_text(encoding="utf-8") for page in docs_check.ROOT_CHECK_BLOCKS}
        self.assertEqual(docs_check.root_check_problems(pages), [])

    def test_docs_check_fails_a_root_check_block_that_drifts_from_the_daily(self) -> None:  # ARC-DEV-3821: docs-only PRs
        pages = {page: (REPO / page).read_text(encoding="utf-8") for page in docs_check.ROOT_CHECK_BLOCKS}
        dropped = "python3 -B tools/research/dat_probe.py --self-test\n"
        for page, text in pages.items():
            self.assertIn(dropped, text)
            with tempfile.TemporaryDirectory() as tmp:
                for name, content in {**pages, page: text.replace(dropped, "python3 -B tools/added.py\n")}.items():
                    (Path(tmp) / name).parent.mkdir(parents=True, exist_ok=True)
                    (Path(tmp) / name).write_text(content, encoding="utf-8")
                found = [line for line in docs_check.check(Path(tmp), list(pages), ()) if ": root-checks: " in line]
            self.assertEqual(found, [f"{page}: root-checks: the daily does not run: python3 -B tools/added.py",
                                     f"{page}: root-checks: the block lacks what the daily runs: {dropped.strip()}"])
        self.assertEqual(docs_check.root_check_problems({}),
                         [f"{page}: root-checks: the root check block is missing" for page in docs_check.ROOT_CHECK_BLOCKS])

    def test_red_checks_and_a_failed_smoke_are_both_reported_and_no_package_is_made(self) -> None:
        self.codes["dotnet"] = 1
        self.smoke_text, self.codes["smoke"] = SMOKE_FAIL, 1
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.names(), ["dotnet", "dat-probe", "oracle", "local-dev", "docs-check", "self-test", "viewer-tests", "data-checks", "smoke", "export-gates"])
        report = self.report()
        self.assertIn("failed smoke town:", report)
        self.assertIn("RESULT FAIL root checks failed (dotnet) and smoke failed: town, ruins: no package", report)
        self.assertEqual(report.count("failed commit "), 1)

    def test_a_dotnet_timeout_does_not_hide_the_smoke_and_says_where_the_time_went(self) -> None:
        self.codes["dotnet"] = run_queue.TIMEOUT_EXIT
        self.texts["dotnet"] = ("ARCANUM_QUEUE start ticket=9 kind=dotnet waited=75s\n"
                                "ARCANUM_QUEUE timeout ticket=9 after 45 min; stopped its process group\n"
                                "ARCANUM_QUEUE end ticket=9 exit=124 ran=2700s\n")
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("smoke", self.names())
        self.assertNotIn("package-mac", self.names())
        report = self.report()
        self.assertIn("dotnet FAIL exit=124", report)
        self.assertIn("  TIMEOUT: run time, the queue's limit of 45 minutes for ticket 9 after it started (it waited 75 s in the queue first)\n", report)
        self.assertIn("RESULT FAIL root checks failed (dotnet); smoke passed: no package", report)
        self.assertEqual(report.count("failed commit "), 1)

    def test_the_timeout_reason_tells_queue_wait_from_run_time(self) -> None:
        self.assertIn("cause unknown", daily.timeout_reason("ARCANUM_QUEUE enqueued ticket=3\n"))
        self.assertIn("the daily's own limit of 30 minutes", daily.timeout_reason("daily: stopped after 30 minutes\n"))
        self.assertIn("started (waited 5 s)", daily.timeout_reason("ARCANUM_QUEUE start ticket=1 kind=dotnet waited=5s\n"))
        # a smoke chain log holds many runs: the last timeout is paired with the start of its own ticket
        chain = ("ARCANUM_QUEUE start ticket=1 kind=window waited=1s\nARCANUM_QUEUE start ticket=2 kind=window waited=40s\n"
                 "ARCANUM_QUEUE timeout ticket=2 after 30 min; stopped its process group\n")
        reason = daily.timeout_reason(chain)
        self.assertIn("30 minutes for ticket 2", reason)
        self.assertIn("waited 40 s", reason)

    def test_red_checks_then_a_stopped_smoke_still_mark_the_commit_once(self) -> None:
        self.codes["dotnet"] = 1
        self.smoke_text, self.codes["smoke"] = SMOKE_FAIL.split("SMOKE step ruins")[0], 143
        self.assertEqual(self.run_daily(), daily.FAIL)
        report = self.report()
        self.assertEqual(report.count(f"failed commit {self.commit}"), 1)
        self.assertIn("RESULT FAIL root checks failed (dotnet) and the smoke chain was stopped (exit 143): no package", report)
        self.assertNotIn("package-mac", self.names())

    def test_an_unqueued_steps_own_timeout_is_explained_in_the_report(self) -> None:
        self.codes["oracle"] = run_queue.TIMEOUT_EXIT
        self.texts["oracle"] = "\ndaily: stopped after 30 minutes\n"
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("  TIMEOUT: run time, the daily's own limit of 30 minutes for this step\n", self.report())
        self.assertEqual(self.report().count("failed commit "), 1)

    def test_a_stopped_check_ends_the_day_without_a_smoke(self) -> None:
        self.codes["dotnet"] = 143
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.names(), ["dotnet", "dat-probe", "oracle", "local-dev", "docs-check", "self-test", "viewer-tests", "data-checks"])
        report = self.report()
        self.assertIn("a check was stopped, so no smoke and no package", report)
        self.assertNotIn("failed commit", report)

    def test_a_dry_run_lists_the_smoke_after_the_checks(self) -> None:
        printed = io.StringIO()
        with redirect_stdout(printed):
            self.run_daily(dry_run=True)
        lines = [line.split()[0] for line in printed.getvalue().splitlines() if "environment]" in line]
        self.assertEqual(lines, ["dotnet", "dat-probe", "oracle", "local-dev", "docs-check", "self-test", "viewer-tests", "data-checks", "smoke", "export-gates", "package-mac",
                                 "package-win", "package-linux", "release", "data-report"])

    def test_failed_smokes_make_no_package_and_the_report_names_each_with_its_log(self) -> None:
        self.write_build("macos", "0" * 40)
        self.smoke_text, self.codes["smoke"] = SMOKE_FAIL, 1
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertNotIn("package-mac", self.names())
        report = self.report()
        self.assertIn("failed smoke town:\n  FAIL exit=1 ran=60s lines=700 log=/q/run-4-window.log\n", report)
        self.assertIn("stage=Upload code=RenderFailure", report)
        self.assertIn("failed smoke ruins:\n  FAIL exit=125", report)
        self.assertIn("RESULT FAIL smoke failed: town, ruins: no package", report)
        self.assertIn(f"commit {'0' * 40}", (self.output / "macos" / "BUILD.txt").read_text())
        # The same commit is not tried again every day; the fix's commit (or --force) is.
        self.calls.clear()
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.calls, [])
        self.assertEqual(self.run_daily(force=True), daily.FAIL)
        self.assertIn("smoke", self.names())

    def test_a_failed_viewer_build_of_the_chain_makes_no_package(self) -> None:
        self.smoke_text, self.codes["smoke"] = SMOKE_BUILD_FAIL, 1
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertNotIn("package-mac", self.names())
        self.assertIn("viewer build failed: no package", self.report())

    def test_the_export_gates_run_without_registration_and_a_failing_gate_fails_the_day(self) -> None:  # ARC-DEV-3648
        def exporting(command, cwd, environment, log, minutes) -> int:
            code = self.runner(command, cwd, environment, log, minutes)
            if log.stem == daily.EXPORT_GATES:
                gates = Path(next(word for word in command if word.startswith("ARCANUM_TERRAIN_GATES_DIR=")).split("=", 1)[1])
                (gates / "evidence").mkdir(parents=True)
                (gates / "evidence" / "tests.log").write_text("Failed: 34\n")
            return code
        self.write_build("macos", "0" * 40)
        self.codes[daily.EXPORT_GATES] = 1
        self.texts[daily.EXPORT_GATES] = ("FAIL exit=1 ran=90s lines=40 log=/q/run-9-export.log\n"
                                          "first error at line 30 of 40 (1 error line(s)):\n"
                                          "  validate-macos: step tests.log FAILED exit=1 log=/x/tests.log\n")
        self.assertEqual(daily.daily(root=self.repo, output=self.output, runner=exporting, environ=self.environ, fetch=False,
                                     force=False, keep_work=False, dry_run=False,
                                     now=lambda: datetime(2026, 10, 29, 4, 0, tzinfo=timezone.utc)), daily.FAIL)
        self.assertEqual(self.names()[-2:], ["smoke", "export-gates"], "no package after a failed gate")
        _, command, _, environment, _ = self.calls[-1]
        self.assertEqual(command[:4], ("./arcanum", "run", "--kind", "export"))
        self.assertEqual(command[-2:], ("/bin/sh", daily.EXPORT_SCRIPT))
        self.assertNotIn("DAT_ROOT", environment)
        report = self.report()
        self.assertIn("export-gates FAIL exit=1", report)
        self.assertIn("validate-macos: step tests.log FAILED", report)
        self.assertIn("RESULT FAIL the export gates failed; smoke passed: no package", report)
        self.assertEqual(report.count(f"failed commit {self.commit}"), 1)
        self.assertIn(f"commit {'0' * 40}", (self.output / "macos" / "BUILD.txt").read_text())
        self.assertEqual((self.output / "logs" / "daily" / "export-gates" / "tests.log").read_text(), "Failed: 34\n")
        self.assertEqual(self.worktrees(), 1)
        self.assertEqual(list(self.tmp.iterdir()), [])

    def test_a_stopped_export_blocks_the_packages_and_a_stopped_smoke_runs_no_export(self) -> None:  # ARC-DEV-3648
        self.codes[daily.EXPORT_GATES] = 143
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("RESULT FAIL the export gates were stopped; smoke passed: no package", self.report())
        self.assertNotIn("failed commit", self.report())
        self.assertNotIn("package-mac", self.names())
        self.calls.clear()
        self.codes["smoke"] = 143
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertNotIn(daily.EXPORT_GATES, self.names())

    def test_the_owner_playing_before_the_export_gates_skips_them_and_records_nothing(self) -> None:  # ARC-DEV-3648
        states = [None, {"since": 1.0, "until": None}]
        with mock.patch.object(daily.run_queue, "playing_state", side_effect=lambda: states.pop(0)):
            self.assertEqual(self.run_daily(), daily.PASS)
        self.assertEqual(self.names()[-1], "smoke")
        self.assertIn("export-gates NOT RUN owner is playing", self.report())
        self.assertIn("RESULT SKIP owner is playing", self.report())
        self.assertNotIn("failed commit", self.report())
        self.calls.clear()
        self.smoke_text, self.codes["smoke"] = SMOKE_FAIL, 1  # a red smoke stays a red day
        states = [None, {"since": 1.0, "until": None}]
        with mock.patch.object(daily.run_queue, "playing_state", side_effect=lambda: states.pop(0)):
            self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("RESULT FAIL smoke failed: town, ruins and the export gates did not run: no package", self.report())
        self.assertEqual(self.report().count("failed commit "), 1)

    def run_with_a_game_during_the_export(self, *, quits: bool, force: bool = False) -> int:  # ARC-DEV-3805
        game: list[dict] = []
        read_while_on = threading.Event()

        def state():
            if not game:
                return None
            if threading.current_thread() is not threading.main_thread():
                read_while_on.set()
            return game[0]

        def exporting(command, cwd, environment, log, minutes) -> int:
            if log.stem == daily.EXPORT_GATES:
                game.append({"since": 1.0, "until": None})
                if quits:  # on and off again inside the step: only a read during it can see this game
                    self.assertTrue(read_while_on.wait(HANG_GUARD_SECONDS), "the mode is read while the step runs")
                    game.clear()
            return self.runner(command, cwd, environment, log, minutes)
        with mock.patch.object(daily.run_queue, "playing_state", side_effect=state), \
                mock.patch.object(daily, "PLAYING_POLL_SECONDS", 0.01 if quits else 3600.0):
            return daily.daily(root=self.repo, output=self.output, runner=exporting, environ=self.environ, fetch=False,
                               force=force, keep_work=False, dry_run=False,
                               now=lambda: datetime(2026, 10, 29, 4, 0, tzinfo=timezone.utc))

    def test_an_export_that_fails_after_the_owner_started_playing_is_not_recorded(self) -> None:  # ARC-DEV-3805
        for quits in (True, False):  # quit before the step ended; still playing when it ended
            with self.subTest(quits=quits):
                self.calls.clear()
                self.codes[daily.EXPORT_GATES] = 1
                self.assertEqual(self.run_with_a_game_during_the_export(quits=quits), daily.PASS)
                self.assertEqual(self.names()[-1], daily.EXPORT_GATES, "no package")
                report = self.report()
                self.assertIn("export-gates FAIL exit=1", report)
                self.assertIn("export gates failure not recorded against the commit", report)
                self.assertIn("RESULT SKIP owner is playing: the export gates failed while the owner played", report)
                self.assertNotIn("failed commit ", report)

    def test_a_game_during_the_export_excuses_only_the_gates(self) -> None:  # ARC-DEV-3805
        self.smoke_text, self.codes["smoke"], self.codes[daily.EXPORT_GATES] = SMOKE_FAIL, 1, 1
        self.assertEqual(self.run_with_a_game_during_the_export(quits=False), daily.FAIL)
        self.assertIn("RESULT FAIL smoke failed: town, ruins and the export gates failed: no package", self.report())
        self.assertEqual(self.report().count("failed commit "), 1, "the red smoke is still the commit's")
        self.calls.clear()
        self.smoke_text, self.codes = SMOKE_PASS, {}
        self.assertEqual(self.run_with_a_game_during_the_export(quits=True, force=True), daily.PASS)
        self.assertIn("package-mac", self.names(), "green gates package once the game was quit")
        self.assertIn("RESULT PASS packaged", self.report())

    def test_a_game_still_running_after_green_gates_holds_both_packages(self) -> None:  # ARC-DEV-3949
        self.assertEqual(self.run_with_a_game_during_the_export(quits=False), daily.PASS)
        self.assertEqual(self.names()[-1], daily.EXPORT_GATES, "no package step")
        report = self.report()
        self.assertIn("package-mac NOT RUN owner is playing", report)
        self.assertIn("package-win NOT RUN owner is playing", report)
        self.assertIn("RESULT SKIP owner is playing: package mac, win not replaced", report)
        self.assertNotIn("failed commit ", report)

    def test_a_package_held_by_the_builder_is_a_skip_not_a_failure(self) -> None:  # ARC-DEV-3949
        self.codes["package-mac"] = package.HELD_EXIT
        self.assertEqual(self.run_daily(), daily.PASS)
        self.assertIn("--hold-while-playing", next(call for name, call, *_ in self.calls if name == "package-mac"))
        report = self.report()
        self.assertIn(f"package-mac HELD owner is playing exit={package.HELD_EXIT}", report)
        self.assertIn("RESULT SKIP owner is playing: package mac not replaced (installed: win)", report)
        self.assertNotIn("failed commit ", report)
        self.codes["package-win"] = 1
        self.assertEqual(self.run_daily(force=True), daily.FAIL)
        self.assertIn("RESULT FAIL package win failed (not replaced while the owner played: mac)", self.report())

    def test_the_playing_watcher_leaves_the_stop_signals_to_the_main_thread(self) -> None:  # ARC-DEV-3805
        masks: list[set] = []
        read = threading.Event()

        def state():
            if threading.current_thread() is not threading.main_thread():
                masks.append(signal.pthread_sigmask(signal.SIG_BLOCK, []))
                read.set()
            return None
        before = signal.pthread_sigmask(signal.SIG_BLOCK, [])
        with mock.patch.object(daily.run_queue, "playing_state", side_effect=state), \
                mock.patch.object(daily, "PLAYING_POLL_SECONDS", 0.01):
            with daily.playing_watch() as seen:
                self.assertTrue(read.wait(HANG_GUARD_SECONDS))
        self.assertFalse(seen.is_set())
        self.assertLessEqual(set(daily.STOP_SIGNALS), masks[0])
        self.assertEqual(signal.pthread_sigmask(signal.SIG_BLOCK, []), before)

    def test_an_export_worktree_that_cannot_be_made_or_logs_that_cannot_be_kept_keep_the_result(self) -> None:  # ARC-DEV-3648
        real = package.git

        def refuse(root, *arguments):
            if arguments[:2] == ("worktree", "add") and "export-checkout" in arguments[3]:
                raise package.PackageError("git worktree add failed: disk full")
            return real(root, *arguments)
        with mock.patch.object(package, "git", side_effect=refuse):
            self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("export-gates NOT RUN its worktree could not be made", self.report())
        self.assertIn("RESULT FAIL the export gates did not run; smoke passed: no package", self.report())
        self.assertNotIn("failed commit", self.report())
        self.codes[daily.EXPORT_GATES] = 1
        with mock.patch.object(daily, "keep_evidence", side_effect=OSError("disk full")):
            self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("export gate logs could not be kept: disk full", self.report())
        self.assertIn("RESULT FAIL the export gates failed; smoke passed: no package", self.report())

    def test_a_failed_package_is_a_failed_day_and_the_other_platform_still_runs(self) -> None:
        self.codes["package-mac"] = 1
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(self.names()[-2:], ["package-mac", "package-win"])
        self.assertIn("RESULT FAIL package mac failed (installed: win)", self.report())

    def test_a_cut_off_chain_shows_the_running_smoke_and_is_tried_again(self) -> None:
        self.smoke_text = SMOKE_FAIL.split("SMOKE step ruins")[0]
        self.codes["smoke"] = 143
        self.assertEqual(self.run_daily(), daily.FAIL)
        report = self.report()
        self.assertIn("failed smoke town:\n  FAIL exit=1", report)
        self.assertIn("RESULT FAIL the smoke chain was stopped (exit 143)", report)
        self.assertNotIn("failed commit", report)
        self.calls.clear()
        self.smoke_text, self.codes["smoke"] = SMOKE_PASS, 0
        self.assertEqual(self.run_daily(), daily.PASS)

    def test_a_stop_mid_run_or_a_failed_worktree_still_cleans_up_and_reports(self) -> None:
        self.codes["smoke"] = -1
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("RESULT STOPPED stopped by signal 15", self.report())
        self.assertNotIn("failed commit", self.report())
        self.assertEqual(self.worktrees(), 1)
        self.assertEqual(list(self.tmp.iterdir()), [])
        self.calls.clear()
        real = package.git

        def refuse(root, *arguments):
            if arguments[:2] == ("worktree", "add"):
                raise package.PackageError("git worktree add failed: disk full")
            return real(root, *arguments)
        with mock.patch.object(package, "git", side_effect=refuse):
            self.assertEqual(self.run_daily(force=True), daily.FAIL)
        self.assertEqual(self.calls, [])
        self.assertIn("RESULT FAIL git worktree add failed", self.report())
        self.assertEqual(list(self.tmp.iterdir()), [])

    def test_a_stop_during_either_checkout_waits_for_it(self) -> None:  # ARC-DEV-3784
        def stopped(number, _frame):
            raise package.PackageError(f"stopped by signal {number}")
        previous = signal.signal(signal.SIGTERM, stopped)
        self.addCleanup(signal.signal, signal.SIGTERM, previous)
        real = package.git
        for held, steps in (("checkout", []), ("export-checkout", ["dotnet", "dat-probe", "oracle", "local-dev", "docs-check", "self-test", "viewer-tests", "data-checks", "smoke"])):
            with self.subTest(held):
                finished: list[bool] = []
                self.calls.clear()

                def git(root, *arguments):
                    if arguments[:2] != ("worktree", "add") or Path(arguments[3]).name != held:
                        return real(root, *arguments)
                    signal.raise_signal(signal.SIGTERM)
                    result = real(root, *arguments)
                    finished.append(True)
                    return result
                with mock.patch.object(package, "git", git):
                    self.assertEqual(self.run_daily(force=True), daily.FAIL)
                self.assertEqual(finished, [True], "the checkout was not cut off")
                self.assertEqual(self.names(), steps, "no step starts after a stop")
                self.assertIn("RESULT STOPPED stopped by signal 15", self.report())
                self.assertEqual(self.worktrees(), 1)
                self.assertEqual(list(self.tmp.iterdir()), [], "the temporary folder is removed")

    def test_a_stopped_day_removes_its_worktrees_before_it_reads_the_power_log(self) -> None:  # ARC-DEV-3784
        seen: list[tuple[int, int]] = []

        def read() -> str:
            seen.append((self.worktrees(), len(list(self.tmp.iterdir()))))
            return AWAKE_LOG
        self.codes["smoke"] = -1
        with mock.patch.object(daily.sleep_state, "read_log", read):
            self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertEqual(seen, [(1, 0)])
        self.assertEqual(self.report().splitlines()[1], "sleep: none during this run (macOS power log)")

    def test_an_awake_day_holds_the_assertion_and_says_it_did_not_sleep(self) -> None:  # ARC-DEV-3739
        self.assertEqual(self.run_daily(), daily.PASS)
        lines = self.report().splitlines()
        self.assertEqual(lines[1:3], ["sleep: none during this run (macOS power log)", daily.sleep_state.HELD])
        self.assertEqual(self.released, 1)
        self.codes["smoke"] = -1
        self.run_daily(force=True)
        self.assertEqual(self.released, 2, "a stopped day releases it too")

    def test_a_day_that_overlapped_sleep_is_marked_and_a_green_one_still_packages(self) -> None:  # ARC-DEV-3739
        self.power_log = DARK_LOG
        self.assertEqual(self.run_daily(), daily.PASS)
        lines = self.report().splitlines()
        self.assertTrue(lines[1].startswith("WARNING sleep: this run overlapped system sleep"), lines[1])
        self.assertTrue(lines[-1].startswith("RESULT PASS"))

    def test_a_red_day_that_overlapped_sleep_is_not_held_against_the_commit(self) -> None:  # ARC-DEV-3739
        self.power_log = DARK_LOG
        self.smoke_text, self.codes["smoke"] = SMOKE_FAIL, 1
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("failure not recorded against the commit", self.report())
        self.assertNotIn("failed commit", self.report())
        self.assertFalse(any(name.startswith("package") for name in self.names()), "a red day still packages nothing")
        reads = mock.Mock(side_effect=[DARK_LOG, None])
        with mock.patch.object(daily.sleep_state, "read_log", reads):
            self.run_daily(force=True)
        self.assertEqual(reads.call_count, 1, "one reading decides and is shown")
        self.assertIn("WARNING sleep: this run overlapped", self.report())
        self.calls.clear()
        self.power_log = None  # an unreadable log excuses nothing
        self.assertEqual(self.run_daily(), daily.FAIL)
        self.assertIn("smoke", self.names(), "the same commit is run again")
        self.assertIn(f"failed commit {self.commit}", self.report())
        self.assertIn("unknown whether this run overlapped system sleep", self.report())

    def test_a_kept_or_killed_days_worktree_is_removed_by_the_next_day(self) -> None:
        self.assertEqual(self.run_daily(keep_work=True), daily.PASS)
        self.assertEqual(self.worktrees(), 3)  # the main one and the two of the day
        (self.tmp / "other-tool").mkdir()
        self.calls.clear()
        self.assertEqual(self.run_daily(force=True), daily.PASS)
        self.assertEqual(self.worktrees(), 1)
        self.assertEqual([path.name for path in self.tmp.iterdir()], ["other-tool"])

    def test_a_dry_run_runs_nothing_and_a_nested_run_is_refused(self) -> None:
        printed = io.StringIO()
        with redirect_stdout(printed):
            self.assertEqual(self.run_daily(dry_run=True), daily.PASS)
        self.assertIn(f"package-mac [full environment] ./arcanum package mac --ref {self.commit}", printed.getvalue())
        self.assertEqual(self.calls, [])
        self.assertFalse((self.output / "logs" / "daily").exists())
        self.environ[run_queue.TICKET_ENV] = "7"
        with self.assertRaisesRegex(package.PackageError, "not inside ./arcanum run"):
            self.run_daily()

    def test_a_second_daily_run_is_refused_while_one_holds_the_lock(self) -> None:
        handle = daily.lock(self.repo)
        try:
            with self.assertRaisesRegex(package.PackageError, "another ./arcanum daily is running"):
                daily.lock(self.repo)
        finally:
            os.close(handle)
        os.close(daily.lock(self.repo))


# A fake step for run_logged. `sleeper` writes its pid and sleeps; `wrapper` is a real launch-queue run of it, so the
# sleeper has a process group of its own, as a smoke's viewer has; `leader` ends on SIGTERM while its child, a member of
# the step's group that ignores SIGTERM, would go on.
FAKE_STEP = """
import os, signal, subprocess, sys, time
mode, ready, repo = sys.argv[1:4]
if mode == "wrapper":
    sys.path.insert(0, repo)
    from tools.local_dev import run_queue
    raise SystemExit(run_queue.run("quick", [sys.executable, "-B", __file__, "sleeper", ready, repo]))
if mode == "leader":
    subprocess.Popen([sys.executable, "-B", __file__, "deaf", ready, repo]).wait()
if mode == "deaf":
    signal.signal(signal.SIGTERM, signal.SIG_IGN)
with open(ready + ".part", "w") as handle:
    handle.write(str(os.getpid()))
os.replace(ready + ".part", ready)
time.sleep(600)
"""


class StepProcessTests(unittest.TestCase):
    """ARC-DEV-2243: a step that ran out of time, or whose caller is stopped, leaves nothing running behind."""

    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.script, self.ready, self.log = self.folder / "step.py", self.folder / "ready", self.folder / "step.log"
        self.script.write_text(FAKE_STEP, encoding="utf-8")
        home = mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.folder / "home")})
        home.start()
        self.addCleanup(home.stop)
        for name in (run_queue.TICKET_ENV, run_queue.KIND_ENV, run_queue.LANES_ENV):  # these tests may run inside the queue
            os.environ.pop(name, None)
        self.addCleanup(self.kill_leftover)

    def kill_leftover(self) -> None:
        if self.ready.is_file():
            try:
                os.kill(int(self.ready.read_text()), signal.SIGKILL)
            except ProcessLookupError:
                pass

    def command(self, mode: str) -> list[str]:
        return [sys.executable, "-B", str(self.script), mode, str(self.ready), str(REPO)]

    def wait_ready(self, child: subprocess.Popen[bytes]) -> None:
        deadline = time.monotonic() + 2 * HANG_GUARD_SECONDS
        while not self.ready.is_file():
            if child.poll() is not None or time.monotonic() > deadline:
                self.fail("the fake step did not get ready: " + self.log.read_text(errors="replace"))
            time.sleep(0.02)

    def run_until_ready(self, mode: str, then: Callable[[subprocess.Popen[bytes]], int]) -> int:
        def wait(child: subprocess.Popen[bytes], _seconds: float | None) -> int:
            self.wait_ready(child)
            return then(child)
        with mock.patch.object(daily, "wait_step", wait):
            return daily.run_logged(self.command(mode), self.folder, dict(os.environ), self.log, 30.0)

    def time_out(self, child: subprocess.Popen[bytes]) -> int:
        self.assertEqual(os.getpgid(child.pid), child.pid)  # the step leads the group that is signalled (ARC-DEV-2280)
        raise subprocess.TimeoutExpired(child.args, 1800)

    def assert_gone(self) -> None:
        with self.assertRaises(ProcessLookupError):
            os.kill(int(self.ready.read_text()), 0)

    def test_a_timed_out_queue_run_stops_its_command_and_leaves_the_queue(self) -> None:
        self.assertEqual(self.run_until_ready("wrapper", self.time_out), run_queue.TIMEOUT_EXIT)
        self.assert_gone()
        self.assertEqual(run_queue.tickets(), [])
        text = self.log.read_text()
        self.assertIn("ARCANUM_QUEUE end ", text)
        self.assertIn("daily: stopped after 30 minutes", text)
        self.assertNotIn("SIGKILL", text)

    def test_a_member_that_ignores_sigterm_is_killed_although_the_leader_ended(self) -> None:
        with mock.patch.object(daily, "STOP_GRACE_SECONDS", 0.5):
            self.assertEqual(self.run_until_ready("leader", self.time_out), run_queue.TIMEOUT_EXIT)
        self.assert_gone()
        self.assertIn("its process group got SIGKILL", self.log.read_text())

    def stop_handler(self) -> None:
        def stopped(number: int, _frame: object) -> None:
            raise package.PackageError(f"stopped by signal {number}")
        previous = signal.signal(signal.SIGTERM, stopped)
        self.addCleanup(signal.signal, signal.SIGTERM, previous)

    def test_a_stopped_caller_stops_the_step_before_it_unwinds(self) -> None:
        self.stop_handler()

        def stop(child: subprocess.Popen[bytes]) -> int:
            signal.raise_signal(signal.SIGTERM)
            return child.wait(HANG_GUARD_SECONDS)
        with self.assertRaisesRegex(package.PackageError, "stopped by signal"):
            self.run_until_ready("wrapper", stop)
        self.assert_gone()
        self.assertEqual(run_queue.tickets(), [])

    def test_a_first_stop_during_a_timed_out_steps_stop_still_stops_the_caller(self) -> None:
        self.stop_handler()
        real = daily.stop_step

        def stop_with_signal(child: subprocess.Popen[bytes], pending: list[int]) -> bool:
            send = daily._signal_step

            def signalled(step: subprocess.Popen[bytes], number: int) -> bool:
                if number == signal.SIGTERM:
                    signal.raise_signal(signal.SIGTERM)  # the owner's stop arrives while the step is being stopped
                return send(step, number)
            with mock.patch.object(daily, "_signal_step", signalled):
                return real(child, pending)
        with mock.patch.object(daily, "stop_step", stop_with_signal), \
                self.assertRaisesRegex(package.PackageError, "stopped by signal"):
            self.run_until_ready("wrapper", self.time_out)
        self.assert_gone()
        self.assertIn("daily: stopped after 30 minutes", self.log.read_text())

    def test_a_stop_while_the_step_starts_still_stops_it(self) -> None:
        self.stop_handler()
        started: list[subprocess.Popen[bytes]] = []
        real = subprocess.Popen

        def popen(*arguments: object, **options: object) -> subprocess.Popen[bytes]:
            started.append(real(*arguments, **options))
            self.wait_ready(started[0])
            signal.raise_signal(signal.SIGTERM)
            return started[0]
        with mock.patch.object(daily.subprocess, "Popen", popen), self.assertRaisesRegex(package.PackageError, "stopped by signal"):
            daily.run_logged(self.command("sleeper"), self.folder, dict(os.environ), self.log, None)
        self.assert_gone()

    def test_the_limit_ends_a_step_and_an_ended_step_keeps_its_exit(self) -> None:
        sleep = [sys.executable, "-c", "import time; time.sleep(600)"]
        self.assertEqual(daily.run_logged(sleep, self.folder, dict(os.environ), self.log, 0.002), run_queue.TIMEOUT_EXIT)
        self.assertIn("daily: stopped after 0.002 minutes", self.log.read_text())
        self.assertEqual(daily.run_logged([sys.executable, "-c", "raise SystemExit(3)"], self.folder, dict(os.environ),
                                          self.log, 30.0), 3)
        self.assertNotIn("daily:", self.log.read_text())
        self.assertEqual(daily.run_logged([str(self.folder / "no-such-tool")], self.folder, dict(os.environ), self.log, None), 127)


class LauncherTests(unittest.TestCase):
    def test_package_passes_the_map_smoke_result_to_the_builder(self) -> None:
        patched = mock.patch.object(package, "stale_profiling_after", return_value=None); patched.start(); self.addCleanup(patched.stop)
        project = runpy.run_path(str(REPO / "arcanum"), run_name="arcanum_module")
        args = project["parser"]().parse_args(["package", "mac", "--ref", "abc", "--no-fetch", "--map-smoke", "PASS (main)"])
        with mock.patch.object(run_queue, "run", return_value=0) as queued:
            self.assertEqual(args.func(args), 0)
        command = queued.call_args.args[1]
        self.assertEqual(command[-2:], ["--map-smoke", "PASS (main)"])
        self.assertEqual(queued.call_args.args[0], "export")
        held = project["parser"]().parse_args(["package", "mac", "--hold-while-playing"])  # ARC-DEV-3949: reaches the builder
        with mock.patch.object(run_queue, "run", return_value=package.HELD_EXIT) as queued:
            self.assertEqual(held.func(held), package.HELD_EXIT)
        self.assertEqual(queued.call_args.args[1][-1], "--hold-while-playing")
        # ARC-DEV-3379: --profiling reaches the builder (without it the player package would be replaced) and is mac only.
        for words, forwarded in ((["package", "mac", "--profiling"], True), (["package", "mac"], False)):
            args = project["parser"]().parse_args(words)
            with mock.patch.object(run_queue, "run", return_value=0) as queued:
                self.assertEqual(args.func(args), 0)
            self.assertEqual("--profiling" in queued.call_args.args[1], forwarded)
        # ARC-DEV-3856: a candidate build names its folder absolutely (the builder may run elsewhere) and does not take the queue's front.
        for words, folder, priority in ((["package", "win", "--candidate", "x"], str(Path("x").resolve()), run_queue.NORMAL),
                                        (["package", "win"], None, run_queue.FRONT)):
            args = project["parser"]().parse_args(words)
            with mock.patch.object(run_queue, "run", return_value=0) as queued:
                self.assertEqual(args.func(args), 0)
            command = queued.call_args.args[1]
            self.assertEqual(command[command.index("--candidate") + 1] if "--candidate" in command else None, folder)
            self.assertEqual(queued.call_args.kwargs["priority"], priority)
        # ARC-DEV-3478: after a successful player run the launcher itself prints the stale-profiling warning.
        for words, code, shown in ((["package", "mac"], 0, True), (["package", "win"], 0, True),
                                   (["package", "mac", "--profiling"], 0, False), (["package", "mac"], 1, False)):
            args = project["parser"]().parse_args(words)
            with mock.patch.object(run_queue, "run", return_value=code), \
                    mock.patch.object(package, "stale_profiling_after", return_value="WARNING behind"), \
                    redirect_stdout(io.StringIO()) as out:
                self.assertEqual(args.func(args), code)
            self.assertEqual(out.getvalue(), "package: WARNING behind\n" if shown else "")
        args = project["parser"]().parse_args(["package", "win", "--profiling"])
        with mock.patch.object(run_queue, "run", return_value=0) as queued, mock.patch("sys.stderr"):
            self.assertEqual(args.func(args), 2)
        queued.assert_not_called()
        args = project["parser"]().parse_args(["daily", "--dry-run", "--force", "--no-fetch", "--keep-work"])
        self.assertEqual((args.dry_run, args.force, args.no_fetch, args.keep_work), (True, True, True, True))


class DataReportTests(unittest.TestCase):
    """ARC-DEV-6953: the weekly data report runs after the day and never changes its result."""

    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.output = self.root / "artifacts/packages"
        self.report = self.output / "logs/daily/report.txt"
        self.playing = mock.patch.object(daily.run_queue, "playing_state", return_value=None).start()
        self.addCleanup(mock.patch.stopall)

    def make(self, code: int, text: str) -> str:
        def runner(command, cwd, environment, log, minutes) -> int:
            self.assertEqual((command, minutes), (("./arcanum", "local-audit", "--weekly"), daily.CHECK_MINUTES))
            log.write_text(text)
            return code
        with redirect_stdout(io.StringIO()):
            daily.data_report(self.output, {}, runner)
        return self.report.read_text()

    def test_its_lines_go_under_the_days_report(self) -> None:
        self.report.parent.mkdir(parents=True)
        self.report.write_text("RESULT PASS\n")
        self.assertEqual(self.make(0, "DATA-REPORT x\nWARNING: only 1 GB\n"), "RESULT PASS\nDATA-REPORT x\nWARNING: only 1 GB\n")

    def test_a_failed_report_is_a_warning(self) -> None:
        text = self.make(1, "a\nb\nc\nDATA-REPORT FAIL: x\n")
        self.assertTrue(text.startswith("WARNING: no weekly data report (exit 1, "))
        self.assertTrue(text.endswith("  DATA-REPORT FAIL: x\n"))

    def test_a_stop_or_an_error_is_a_warning_too(self) -> None:
        for error in (package.PackageError("stopped by signal 15"), OSError("disk full")):
            with redirect_stdout(io.StringIO()) as out:
                daily.data_report(self.output, {}, mock.Mock(side_effect=error))
            self.assertIn("WARNING: no weekly data report", out.getvalue())

    def test_it_waits_while_the_owner_plays(self) -> None:
        self.playing.return_value = {}
        runner = mock.Mock()
        daily.data_report(self.output, {}, runner)
        runner.assert_not_called()

    def test_the_command_keeps_the_days_exit_code_and_a_dry_run_makes_no_report(self) -> None:
        args = mock.Mock(print_launchd=False, no_fetch=True, force=False, keep_work=False)
        for dry_run, code in ((False, daily.FAIL), (False, daily.PASS), (True, daily.PASS)):
            handle = os.open(os.devnull, os.O_RDONLY)
            with mock.patch.object(daily.package, "main_checkout", return_value=self.root), mock.patch.object(daily, "lock", return_value=handle), \
                    mock.patch.object(daily, "daily", return_value=code), mock.patch.object(daily, "data_report") as made, mock.patch.object(daily.signal, "signal"):
                args.dry_run = dry_run
                self.assertEqual(daily.run(args), code)
            self.assertEqual(made.call_count, 0 if dry_run else 1)
            if dry_run:
                os.close(handle)

    def day(self, work: Callable[..., int]) -> tuple[int, int]:
        """(exit code, how many reports were made) of a run whose build is `work`."""
        args = mock.Mock(print_launchd=False, no_fetch=False, force=False, keep_work=False, dry_run=False)
        handle = os.open(os.devnull, os.O_RDONLY)
        before = {number: signal.getsignal(number) for number in daily.STOP_SIGNALS}
        try:
            with mock.patch.object(daily.package, "main_checkout", return_value=self.root), mock.patch.object(daily, "lock", return_value=handle), \
                    mock.patch.object(daily, "daily", side_effect=work), mock.patch.object(daily, "data_report") as made, mock.patch("sys.stderr"):
                return daily.run(args), made.call_count
        finally:
            for number, handler in before.items():
                signal.signal(number, handler)

    def test_a_day_that_could_not_start_makes_the_report(self) -> None:
        self.assertEqual(self.day(mock.Mock(side_effect=package.PackageError("git fetch: no network"))), (daily.FAIL, 1))

    def test_a_stopped_day_makes_none_whether_the_build_caught_the_stop_or_not(self) -> None:
        def caught(**_options) -> int:
            try:
                signal.raise_signal(signal.SIGTERM)
            except package.PackageError:
                return daily.FAIL
            return daily.PASS

        def raised(**_options) -> int:
            signal.raise_signal(signal.SIGTERM)
            return daily.PASS
        for work in (caught, raised):
            self.assertEqual(self.day(work), (daily.FAIL, 0))

    def test_a_link_in_place_of_the_logs_is_not_written_through(self) -> None:
        target = self.root / "elsewhere"
        target.mkdir()
        self.report.parent.parent.mkdir(parents=True)
        self.report.parent.symlink_to(target)
        runner = mock.Mock()
        with redirect_stdout(io.StringIO()) as out:
            daily.data_report(self.output, {}, runner)
        runner.assert_not_called()
        self.assertIn("is a link", out.getvalue())
        self.assertEqual([], list(target.iterdir()))


if __name__ == "__main__":
    unittest.main()
