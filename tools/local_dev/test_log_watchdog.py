"""ARC-DEV-4150: the log watchdog rules on synthetic logs shaped like the owner's log of 2026-12-05 (no game text)."""
from __future__ import annotations

import io
import json
import re
from contextlib import redirect_stdout
from pathlib import Path
import tempfile
import unittest
from unittest import mock

from tools.local_dev import log_watchdog, own_home, smoke

own_home.use()  # ARC-DEV-5658: never the machine's playing mode, queue or settings

OBJ = "oid:" + "a1" * 32
OTHER = "oid:" + "b2" * 32
STAMP = "2026-12-05T17:11:06.145Z -110.864 s log   "


def destroyed(obj: str = OBJ) -> str:
    return f"{STAMP}ARC-SCRIPT-2514 object-destroyed object={obj} runs-ended=False spell-runs-told=True"


def heartbeat(npc: str = OBJ, states: str | None = None, script: int = 2749) -> str:
    return f"{STAMP}ARC-WORLD-114 heartbeat npc={npc} point=19 script={script} outcome=RunDefault states={states or f'Destroy:{npc}'}"


def refused(script: int = 1324, answer: int = 2) -> str:
    return f"{STAMP}ARC-UI-2030 dialog start refused: can-speak answer={answer} script={script}"


def opened(phase: str) -> str:
    return f"{STAMP}ARC-SCRIPT-005 conversation status=Started detail=script 9 SCR line 3 -> DLG node 1 phase={phase}"


FENCE = "ERROR: timeout waiting for fence"  # the engine's own line, never stamped


def names(lines: list[str]) -> list[tuple[str, str]]:
    return [(hit.rule, hit.severity) for hit in log_watchdog.check(lines, warn_only={})]


class RuleTests(unittest.TestCase):
    def test_a_clean_log_has_no_hit(self):
        lines = [destroyed(), heartbeat(), heartbeat(OTHER, "ToggleOff:" + OTHER), refused(), refused(), opened("AwaitingSelection"),
                 f"{STAMP}ARC-SCRIPT-005 conversation status=Started detail=x phase="]
        self.assertEqual(names(lines), [])
        self.assertEqual(log_watchdog.summary([]), ["WATCHDOG clean"])

    def test_the_heartbeat_of_a_destroyed_object_is_a_failure(self):  # #4146
        lines = [destroyed()] + [heartbeat() for _ in range(40)]
        hits = log_watchdog.check(lines, warn_only={})
        self.assertIn(("heartbeat-after-destroy", "fail"), [(h.rule, h.severity) for h in hits])
        self.assertEqual(next(h for h in hits if h.rule == "heartbeat-after-destroy").count, 40)
        self.assertTrue(log_watchdog.failing(hits))

    def test_the_destroying_heartbeat_itself_and_another_object_are_not_a_hit(self):
        self.assertEqual(names([destroyed(), heartbeat()]), [])
        self.assertEqual(names([destroyed(), heartbeat(OTHER), heartbeat(OTHER)]), [])
        self.assertEqual(names([heartbeat(), heartbeat(), destroyed()]), [])

    def test_a_process_start_forgets_the_destroyed_objects(self):
        start = f"{STAMP}ARC-DEV-047 build abc user=/x"
        self.assertEqual(names([destroyed(), start, heartbeat(), heartbeat()]), [])

    def test_a_built_ai_host_is_a_fresh_world(self):
        # a smoke process runs many stages: the stage's world has the object alive again, its script kills it again
        host = f"{STAMP}ARC-WORLD-092 ai-host map=1 npcs=66 companions=2 ticks-refused=0 table=True"
        self.assertEqual(names([heartbeat(), host] * 6), [])
        self.assertEqual(names([destroyed(), host, heartbeat(), heartbeat()]), [])

    def test_the_same_destroy_asked_again_and_again_is_a_failure(self):
        self.assertEqual(names([heartbeat(), heartbeat()]), [])
        self.assertIn(("repeated-destroy", "fail"), names([heartbeat() for _ in range(3)]))
        self.assertIn(("repeated-destroy", "fail"), names([destroyed() for _ in range(3)]))

    def test_other_askers_killing_one_target_are_not_a_repeat(self):
        lines = [heartbeat(npc, f"Kill:{OTHER},Attack:{npc}", 1310) for npc in (OBJ, "oid:c3", "oid:d4", "oid:e5")]
        self.assertEqual([n for n in names(lines) if n[0] == "repeated-destroy"], [])
        again = [heartbeat(OBJ, f"Kill:{OTHER}", 1310) for _ in range(3)]
        self.assertIn(("repeated-destroy", "fail"), names(again))

    def test_repeated_refused_talks_warn(self):  # #4145
        self.assertEqual(names([refused(), refused()]), [])
        hits = log_watchdog.check([refused() for _ in range(13)], warn_only={})
        self.assertEqual([(h.rule, h.severity, h.count) for h in hits], [("repeated-refused-talk", "warn", 13)])
        self.assertFalse(log_watchdog.failing(hits))
        self.assertEqual(names([refused(1), refused(2), refused(3), refused(1, 3)]), [])  # different scripts or reasons

    def test_a_dialog_window_for_an_ended_run_is_a_failure(self):
        self.assertIn(("dialog-without-node", "fail"), names([opened("Ended")]))
        self.assertIn(("dialog-without-node", "fail"), names([opened("Failed")]))
        self.assertEqual(names([opened("Failed").replace("status=Started", "status=Failed")]), [])
        self.assertEqual(names([opened("AwaitingSelection"), opened("AtFrontier")]), [])

    def test_a_swallowed_host_error_warns_once_per_place_and_fails_nothing(self):
        def line(hook="DropScript", item=7):
            return f"{STAMP}ARC-DEV-5903 host-error hook={hook} in=Ask error=InvalidOperationException at=Host.Drop message=no row of item {item}"
        hits = log_watchdog.check([line(), line(item=8), line("DyingScript")], warn_only={})
        self.assertEqual([(h.rule, h.severity, h.count) for h in hits], [("swallowed-host-error", "warn", 2), ("swallowed-host-error", "warn", 1)])
        self.assertIn("InvalidOperationException at Host.Drop caught 2 times (hook DropScript in Ask) (log lines 1,2)", hits[0].format())
        self.assertFalse(log_watchdog.failing(hits))

    def test_the_log_is_read_with_or_without_the_report_stamp(self):
        bare = [line.removeprefix(STAMP) for line in [destroyed(), heartbeat(), heartbeat()]]
        self.assertIn(("heartbeat-after-destroy", "fail"), names(bare))

    def test_warn_only_lowers_a_failing_rule(self):
        hits = log_watchdog.check([opened("Ended")], warn_only={"dialog-without-node": "#1"})
        self.assertEqual([(h.rule, h.severity) for h in hits], [("dialog-without-node", "warn")])
        self.assertFalse(log_watchdog.failing(hits))

    def test_a_fence_timeout_of_the_engine_is_a_failure_named_once(self):  # #6725
        hits = log_watchdog.check([opened("AwaitingSelection")] + [FENCE, "   at: some_engine_function (drivers/x.mm:1)"] * 16, warn_only={})
        self.assertEqual([(h.rule, h.severity, h.count, h.lines[0]) for h in hits], [("engine-fence-timeout", "fail", 16, 2)])
        self.assertEqual(names([f"\x1b[1;31m{FENCE}\x1b[0m"]), [("engine-fence-timeout", "fail")])
        self.assertEqual(names(["ARC-UI-050 barter open merchant=m fence=False", "ERROR: Attempted to free invalid ID: 1"]), [])

    def test_every_rule_states_its_threshold_and_severity_in_its_docstring(self):
        for rule in log_watchdog.ALL_RULES:
            self.assertIn(f"({rule.severity}, threshold {rule.threshold})", rule.check.__doc__)


class SharedRulesTests(unittest.TestCase):
    """ARC-DEV-4315: the rules file and the synthetic sessions the viewer's SessionWatchdog is tested on (SessionWatchdogTests.cs)."""
    def test_the_shared_sessions_are_judged_as_the_game_expects(self):
        sessions = json.loads((Path(log_watchdog.__file__).with_name("log_watchdog_vectors.json")).read_text())["sessions"]
        self.assertGreaterEqual(len(sessions), 8)
        for session in sessions:
            got = sorted({(h.rule, h.severity, h.count) for h in log_watchdog.check(session["lines"], warn_only={})})
            expected = sorted((e["rule"], e["severity"], e["count"]) for e in session["expect"])
            self.assertEqual(got, expected, session["name"])

    def test_a_rule_over_engine_errors_stays_out_of_the_file_the_game_reads(self):  # #6725: its counters never see such a line
        self.assertFalse({r.name for r in log_watchdog.LOG_RULES} & {r["name"] for r in log_watchdog._SPEC["rules"]})

    def test_every_rule_of_the_file_has_a_check_and_every_pattern_its_prefilter(self):
        self.assertEqual([r.name for r in log_watchdog.RULES], [r["name"] for r in log_watchdog._SPEC["rules"]])
        for name, pattern in log_watchdog._SPEC["patterns"].items():
            self.assertTrue(pattern["contains"], name)
        for session in json.loads(Path(log_watchdog.__file__).with_name("log_watchdog_vectors.json").read_text())["sessions"]:
            for line in session["lines"]:  # a line a pattern matches holds one of its prefilter literals (the game matches only those)
                for name, pattern in log_watchdog._SPEC["patterns"].items():
                    if re.search(pattern["regex"], line):
                        self.assertTrue(any(lit in line for lit in pattern["contains"]), (name, line))


SECTION = """# Bug report 2026-12-09 12:00:00

## Game state when the report key was pressed

| | |
| --- | --- |
| Build | x |

## Log watchdog (whole session)

The log watchdog's rules counted over all 9120 log lines since the game started. 2 hit(s).

| Rule | Severity | Count | Subject | First (UTC) | Last (UTC) |
| --- | --- | ---: | --- | --- | --- |
| heartbeat-after-destroy | fail | 1034 | heartbeat of oid:a1a1a1a1a1a1a1a1a1a1... ran 1034 times after its object-destroyed line | 2026-12-05T17:11:06.145Z | 2026-12-05T17:40:01.000Z |
| repeated-refused-talk | warn | 13 | dialog start refused 13 times (a \\| b) for script 1324 | 2026-12-05T17:12:00.000Z | 2026-12-05T17:13:00.000Z |

## Files
"""


class ReportSectionTests(unittest.TestCase):
    def test_the_section_rows_are_read_as_hits(self):  # the row text is the one SessionWatchdogTests expects from the viewer
        hits = log_watchdog.report_section_hits(SECTION, warn_only={})
        self.assertEqual([(h.rule, h.severity, h.count) for h in hits], [("heartbeat-after-destroy", "fail", 1034), ("repeated-refused-talk", "warn", 13)])
        self.assertIn("(a | b)", hits[1].what)
        self.assertIn("whole session, first 2026-12-05T17:11:06.145Z", hits[0].format())

    def test_a_clean_section_is_no_hit_and_no_section_is_none(self):
        self.assertEqual(log_watchdog.report_section_hits("## Log watchdog (whole session)\n\nNo hit.\n\n## Files\n"), [])
        self.assertIsNone(log_watchdog.report_section_hits("# Bug report\n\n## Files\n"))

    def test_warn_only_lowers_a_section_hit(self):
        hits = log_watchdog.report_section_hits(SECTION, warn_only={"heartbeat-after-destroy": "#1"})
        self.assertEqual(hits[0].severity, "warn")

    def run_on(self, report: str | None, lines: list[str], as_folder: bool = False, log_name: str = "log.txt") -> tuple[int, str]:
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "log.txt").write_text("\n".join(lines))
            if report is not None:
                (Path(folder) / "report.md").write_text(report)
            out = io.StringIO()
            with redirect_stdout(out):
                code = log_watchdog.run(mock.Mock(log=[folder if as_folder else str(Path(folder) / log_name)], rules=False))
        return code, out.getvalue()

    def test_a_report_taken_late_fails_on_its_section_though_the_log_slice_is_clean(self):  # AC1/AC2 of #4315
        for as_folder in (False, True):
            code, out = self.run_on(SECTION, ["nothing in the last 120 s"], as_folder)
            self.assertEqual(code, 1)
            self.assertIn("whole-session section", out)
            self.assertIn("FAIL heartbeat-after-destroy x1034", out)

    def test_a_report_without_a_section_is_read_from_its_log_and_a_slice_hit_is_not_counted_twice(self):
        code, out = self.run_on("# Bug report\n", [destroyed()] + [heartbeat() for _ in range(3)])
        self.assertEqual(code, 1)
        self.assertNotIn("whole-session", out)
        code, out = self.run_on(SECTION, [destroyed()] + [heartbeat() for _ in range(3)])
        self.assertEqual(out.count("heartbeat-after-destroy x"), 1)
        self.assertIn("x1034", out)
        self.assertIn("repeated-destroy x", out)  # a rule the section does not name still reads the slice


class CommandTests(unittest.TestCase):
    def run_on(self, lines: list[str]) -> tuple[int, str]:
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "log.txt"
            path.write_text("\n".join(lines))
            out = io.StringIO()
            with redirect_stdout(out):
                code = log_watchdog.run(mock.Mock(log=[str(path)], rules=False))
        return code, out.getvalue()

    def test_the_command_exits_one_on_a_fail_rule_and_zero_on_a_warning(self):
        code, out = self.run_on([destroyed()] + [heartbeat() for _ in range(5)])
        self.assertEqual(code, 1)
        self.assertIn("WATCHDOG FAIL", out)
        code, out = self.run_on([refused() for _ in range(4)])
        self.assertEqual(code, 0)
        self.assertIn("WATCHDOG WARN repeated-refused-talk=1", out)
        self.assertEqual(self.run_on(["nothing"])[0], 0)

    def test_the_rules_list_names_every_rule(self):
        out = io.StringIO()
        with redirect_stdout(out):
            self.assertEqual(log_watchdog.run(mock.Mock(log=[], rules=True)), 0)
        for rule in log_watchdog.ALL_RULES:
            self.assertIn(rule.name, out.getvalue())


class SmokeTests(unittest.TestCase):
    def setUp(self):
        self.records: list[dict] = []

    def execute(self, lines: list[str], requires: tuple[str, ...] = (), pass_line: str = "",
                second: list[str] | None = None) -> tuple[int, list[str]]:
        """Run one step whose log holds `lines`; a step run once more logs `second` (the same lines when it is None)."""
        self.runs = 0
        said: list[str] = []
        with tempfile.TemporaryDirectory() as folder:
            def runner(kind, command, **options):
                self.runs += 1
                log = Path(folder) / f"run-{self.runs:012d}-window.log"
                log.write_text("\n".join((lines if self.runs == 1 or second is None else second) + ([pass_line] if pass_line else [])))
                options["log_sink"](log)
                return 0

            step = smoke.Step(name="core", kind="headless", command=("true",), timeout=1.0, requires=requires)
            with mock.patch.object(smoke.smoke_history, "append", side_effect=self.records.append):
                code = smoke.execute([step], runner=runner, say=said.append, known=())
        return code, said

    def test_a_fail_hit_fails_the_stage_and_is_named_in_the_summary(self):
        code, said = self.execute([destroyed()] + [heartbeat() for _ in range(5)])
        self.assertEqual(code, 1)
        self.assertTrue(any("watchdog: core: FAIL heartbeat-after-destroy" in line for line in said))
        self.assertTrue(said[-1].startswith("SMOKE FAIL"))
        self.assertIn("log watchdog: heartbeat-after-destroy", said[-1])

    def test_a_watchdog_failure_credits_no_stage_to_verify_pr(self):
        stage = next(iter(smoke.STAGE_PASS))
        code, said = self.execute([destroyed()] + [heartbeat() for _ in range(5)], (stage,), smoke.STAGE_PASS[stage])
        self.assertEqual(code, 1)
        record = self.records[-1]
        self.assertEqual(record["exit"], smoke.WATCHDOG_FAIL)
        self.assertNotIn("passed", record)

    def test_a_missing_stage_stays_exit_three_with_a_watchdog_hit(self):
        stage = next(iter(smoke.STAGE_PASS))
        self.execute([destroyed()] + [heartbeat() for _ in range(5)], (stage,))
        self.assertEqual(self.records[-1]["exit"], smoke.STAGE_NOT_RUN)

    def test_fence_timeouts_in_both_runs_fail_the_step(self):  # AC1 of #6725
        code, said = self.execute([FENCE] * 16)
        self.assertEqual((code, self.runs), (1, 2))
        self.assertEqual([record["exit"] for record in self.records], [smoke.WATCHDOG_FAIL] * 2)
        self.assertIn("log watchdog: engine-fence-timeout x16", said[-1])
        self.assertTrue(any("ran once more: FAIL exit=4" in line for line in said))

    def test_a_fence_timeout_that_does_not_come_again_passes_and_is_named(self):
        code, said = self.execute([FENCE], second=["clean"])
        self.assertEqual((code, self.runs), (0, 2))
        self.assertTrue(any("fence timeout: core" in line and line.endswith("ran once more: PASS") for line in said))
        self.assertTrue(any("watchdog: core: FAIL engine-fence-timeout x1" in line for line in said))

    def test_fence_timeouts_beside_a_failed_stage_credit_nothing_and_are_no_order_dependence(self):
        first, last = list(smoke.STAGE_PASS)[:2]
        for fence in ([], [FENCE] * 16):  # without the fence timeouts the same run credits a stage and is order-dependent
            with self.subTest(fence=bool(fence)), tempfile.TemporaryDirectory() as folder:
                self.records.clear()
                said: list[str] = []
                texts = iter([[*fence, smoke.STAGE_PASS[first]], [smoke.STAGE_PASS[last]]])

                def runner(kind, command, **options):
                    log = Path(folder) / f"run-{len(self.records) + 1:012d}-window.log"
                    log.write_text("\n".join(next(texts)))
                    options["log_sink"](log)
                    return 0

                step = smoke.Step(name="group", kind="headless", command=("true",), timeout=1.0, requires=(first, last),
                                  again=lambda stage: smoke.Step(name="alone", kind="headless", command=("true",), timeout=1.0, requires=(stage,)))
                with mock.patch.object(smoke.smoke_history, "append", side_effect=self.records.append):
                    code = smoke.execute([step], runner=runner, say=said.append, known=())
                self.assertEqual(code, 1 if fence else 0)
                self.assertEqual(self.records[0].get("passed"), None if fence else [first])
                self.assertEqual("log watchdog: engine-fence-timeout x16" in said[-1], bool(fence))

    def test_another_watchdog_failure_is_not_run_again(self):
        self.execute([FENCE, destroyed()] + [heartbeat() for _ in range(5)])
        self.assertEqual(self.runs, 1)
        self.assertEqual(self.execute(["clean"])[0], 0)
        self.assertEqual(self.runs, 1)

    def test_a_warn_hit_is_named_and_passes(self):
        code, said = self.execute([refused() for _ in range(4)])
        self.assertEqual(code, 0)
        self.assertTrue(any("watchdog: core: WARN repeated-refused-talk" in line for line in said))
        self.assertTrue(said[-1].startswith("SMOKE PASS"))


if __name__ == "__main__":
    unittest.main()
