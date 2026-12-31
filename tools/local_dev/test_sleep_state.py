"""ARC-DEV-3739: the sleep verdict of a run from a synthetic `pmset -g log`, and the held assertion with fake children."""
from __future__ import annotations

from datetime import datetime, timedelta, timezone
import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import unittest
from unittest import mock

from tools.local_dev import daily, run_queue, smoke, sleep_state
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

ZONE = timezone(timedelta(hours=4))


def at(clock: str) -> datetime:
    return datetime.fromisoformat(f"2026-12-02T{clock}").replace(tzinfo=ZONE)


def line(clock: str, domain: str, message: str) -> str:
    return f"2026-12-02 {clock} +0400 {domain:<20}\t{message}\t          \n"


def log(*lines: str) -> str:
    return "PM ASL data store: /var/log/powermanagement\n" + "".join(lines)


EARLIER = line("01:00:00", "Wake", "Wake from Deep Idle [CDNVA] : due to lid Using AC")
# The shape of the 2026-12-02 night: the lid closed on battery, then dark wakes only.
NIGHT = (line("04:00:00", "Sleep", "Entering Sleep state due to 'Clamshell Sleep':TCPKeepAlive=active Using Batt 600 secs"),
         line("04:10:00", "DarkWake", "DarkWake from Deep Idle [CDNP] : due to rtc/SleepService Using BATT 180 secs"),
         line("04:13:00", "Sleep", "Entering Sleep state due to 'Sleep Service Back to Sleep' Using Batt 1020 secs"),
         line("04:30:00", "DarkWake", "DarkWake from Deep Idle [CDNP] : due to rtc/Maintenance Using BATT"),
         line("04:31:00", "Wake", "DarkWake to FullWake from Deep Idle [CDNVA] : due to HID Activity Using BATT"))
NOISE = (line("04:05:00", "Wake Requests", "[process=dasd request=SleepService deltaSecs=951]"),
         line("04:06:00", "Assertions", "PID 352(powerd) Summary ExternalMedia 07:28:28"),
         line("04:07:00", "com.apple.sleepservices.sessionStarted", "SleepService: window begins"))


class AssessTests(unittest.TestCase):
    def assess(self, text: str, start: str, end: str) -> sleep_state.Overlap:
        return sleep_state.assess(text, at(start), at(end))

    def test_a_run_across_the_night_counts_sleep_and_dark_wake_apart(self) -> None:
        found = self.assess(log(EARLIER, *NIGHT[:2], *NOISE, *NIGHT[2:]), "03:50:00", "04:40:00")
        self.assertTrue(found.slept)
        self.assertEqual((found.asleep_seconds, found.dark_seconds, found.run_seconds), (600 + 1020, 180 + 60, 3000))
        self.assertEqual(found.first, at("04:00:00"))
        self.assertIn("WARNING sleep: this run overlapped system sleep from 2026-12-02 04:00:00 +0400", found.line())
        self.assertIn("cannot be trusted", found.line())

    def test_a_run_started_in_a_dark_wake_is_marked_without_any_later_line(self) -> None:
        found = self.assess(log(EARLIER, *NIGHT[:2]), "04:11:00", "04:12:00")
        self.assertEqual((found.slept, found.dark_seconds, found.asleep_seconds, found.first), (True, 60, 0, at("04:11:00")))

    def test_awake_runs_before_and_after_the_night_are_clean(self) -> None:
        for start, end in (("02:00:00", "03:59:59"), ("04:31:00", "05:00:00")):
            found = self.assess(log(EARLIER, *NOISE, *NIGHT), start, end)
            self.assertEqual((found.slept, found.unknown), (False, None), (start, end))
            self.assertEqual(found.line(), "sleep: none during this run (macOS power log)")

    def test_sleep_that_began_in_the_runs_last_second_and_a_short_dark_wake_state_count(self) -> None:
        self.assertTrue(self.assess(log(EARLIER, NIGHT[0]), "03:00:00", "04:00:00").slept)
        dozing = line("02:00:00", "Sleep", "Entering DarkWake state due to 'Software Sleep pid=1':TCPKeepAlive=active")
        found = self.assess(log(EARLIER, dozing), "01:30:00", "02:00:10")
        self.assertEqual((found.dark_seconds, found.asleep_seconds), (10, 0))

    def test_a_log_without_the_start_uses_what_the_first_change_left(self) -> None:
        found = self.assess(log(NIGHT[4]), "04:00:00", "05:00:00")
        self.assertEqual((found.slept, found.dark_seconds, found.first), (True, 31 * 60, at("04:00:00")))
        woke = line("04:20:00", "Wake", "Wake from Deep Idle [CDNVA] : due to lid")
        self.assertEqual(self.assess(log(woke), "04:00:00", "05:00:00").asleep_seconds, 20 * 60)

    def test_a_log_that_does_not_reach_back_or_holds_nothing_is_unknown_not_clean(self) -> None:
        short = self.assess(log(NOISE[1]), "04:00:00", "05:00:00")
        self.assertEqual((short.slept, "does not reach back" in (short.unknown or "")), (False, True))
        self.assertIn("unknown whether", short.line())
        self.assertIn("no dated line", self.assess("", "04:00:00", "05:00:00").unknown or "")

    def test_an_unreadable_log_is_unknown(self) -> None:
        found = sleep_state.overlap(at("04:00:00"), at("05:00:00"), lambda: None)
        self.assertEqual((found.slept, found.run_seconds), (False, 3600))
        self.assertIn("could not be read", found.line())

    def test_read_log_never_raises(self) -> None:
        done = mock.Mock(return_value=subprocess.CompletedProcess([], 0, stdout=EARLIER))
        self.assertEqual(sleep_state.read_log(done), EARLIER)
        self.assertEqual(done.call_args.args[0], ["/usr/bin/pmset", "-g", "log"])
        self.assertIsNone(sleep_state.read_log(mock.Mock(return_value=subprocess.CompletedProcess([], 1, stdout=""))))
        for error in (OSError("missing"), subprocess.TimeoutExpired("pmset", 1)):
            self.assertIsNone(sleep_state.read_log(mock.Mock(side_effect=error)))


class HoldTests(unittest.TestCase):
    def test_the_assertion_lasts_until_release_closes_the_holders_pipe(self) -> None:
        commands = []

        def start(command, **options):
            commands.append((command, options["start_new_session"]))
            return subprocess.Popen(["/bin/cat"], **options)  # the utility alone: no real assertion in a test
        held = sleep_state.hold(start)
        child = held.child
        self.assertEqual(commands, [(["/usr/bin/caffeinate", "-i", "-s", "/bin/cat"], True)])
        self.assertIsNone(child.poll())
        held.release()
        held.release()
        self.assertEqual(child.returncode, 0)
        self.assertIn("a closed lid on battery still sleeps", held.line)

    def test_a_missing_caffeinate_is_said_and_the_run_goes_on(self) -> None:
        held = sleep_state.hold(mock.Mock(side_effect=FileNotFoundError("caffeinate")))
        self.assertIn("WARNING power assertion NOT held", held.line)
        held.release()


def state(capabilities: str, code: int = 0) -> mock.Mock:
    text = f"Current System Capabilities are: {capabilities} \nCurrent Power State: 4\n"
    return mock.Mock(return_value=subprocess.CompletedProcess([], code, stdout=text))


class ReadingTests(unittest.TestCase):
    def test_a_dark_wake_has_no_graphics_and_an_unreadable_state_is_unknown(self) -> None:
        self.assertIs(sleep_state.fully_awake(state("CPU Graphics Audio Network")), True)
        self.assertIs(sleep_state.fully_awake(state("CPU Disk Network")), False)
        self.assertIsNone(sleep_state.fully_awake(state("CPU Graphics", code=1)))
        self.assertIsNone(sleep_state.fully_awake(mock.Mock(side_effect=FileNotFoundError("pmset"))))
        self.assertIsNone(sleep_state.fully_awake(mock.Mock(return_value=subprocess.CompletedProcess([], 0, stdout="x"))))

    @unittest.skipUnless(sys.platform == "darwin", "macOS clocks")
    def test_the_sleep_clock_stands_while_the_mac_is_awake(self) -> None:
        first, second = sleep_state.slept_clock(), sleep_state.slept_clock()
        assert first is not None and second is not None
        self.assertLess(abs(second - first), sleep_state.SLEPT_SECONDS)


class WatchTests(unittest.TestCase):
    def watch(self, clocks: tuple[float | None, float | None], awake: bool | None, text: str | None,
              run: tuple[str, str] = ("03:50:00", "04:40:00")) -> tuple[str | None, int]:
        readings = iter(clocks)
        read = mock.Mock(return_value=text)
        watch = sleep_state.Watch(clock=lambda: next(readings), awake=lambda: awake, interval=3600)
        return watch.finish(at(run[0]), at(run[1]), read), read.call_count

    def test_a_run_with_no_sleep_clock_and_awake_samples_never_reads_the_log(self) -> None:
        self.assertEqual(self.watch((100.0, 100.01), True, log(EARLIER, *NIGHT)), (None, 0))
        self.assertEqual(self.watch((None, None), None, log(EARLIER, *NIGHT)), (None, 0))

    def test_a_clock_that_slept_gives_the_logs_verdict(self) -> None:
        line_, reads = self.watch((100.0, 1800.0), True, log(EARLIER, *NIGHT))
        self.assertEqual(reads, 1)
        self.assertIn("WARNING sleep: this run overlapped system sleep from 2026-12-02 04:00:00 +0400", line_ or "")

    def test_a_clock_that_slept_warns_even_when_the_log_cannot_say(self) -> None:
        for text, why in ((None, "could not be read"), (log(EARLIER), "shows none")):
            line_, _ = self.watch((100.0, 160.0), True, text)
            self.assertIn("WARNING sleep: the Mac's clocks say it slept 60 s", line_ or "")
            self.assertIn(why, line_ or "")

    def test_a_dark_sample_alone_trusts_a_clean_log_and_says_unknown(self) -> None:
        self.assertIn("in dark wake 60 s", self.watch((5.0, 5.0), False, log(EARLIER, *NIGHT[:2]),
                                                      ("04:11:00", "04:12:00"))[0] or "")
        self.assertEqual(self.watch((5.0, 5.0), False, log(EARLIER)), (None, 1))
        self.assertIn("unknown whether", self.watch((5.0, 5.0), False, None)[0] or "")

    def test_a_dark_wake_between_the_ends_is_seen_by_a_sample(self) -> None:
        seen = threading.Event()
        answers = iter((True, False))

        def awake() -> bool:
            answer = next(answers, True)
            if not answer:
                seen.set()
            return answer

        watch = sleep_state.Watch(clock=lambda: 0.0, awake=awake, interval=0.01)
        self.assertTrue(seen.wait(HANG_GUARD_SECONDS))
        self.assertIsNotNone(watch.finish(at("04:00:00"), at("05:00:00"), lambda: None))


WARNING = "WARNING sleep: this run overlapped system sleep from 2026-12-02 04:00:00 +0400: its results cannot be trusted"


class Slept:
    def finish(self, start: datetime, end: datetime) -> str:
        return WARNING


class QueuedRunTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        env = mock.patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temporary.name) / "home")})
        env.start()
        self.addCleanup(env.stop)
        os.environ.pop(run_queue.TICKET_ENV, None)
        os.environ.pop(run_queue.SLEEP_WATCH_ENV, None)
        for target, name in ((run_queue.menubar, "ensure_running"), (run_queue, "say")):
            patched = mock.patch.object(target, name)
            patched.start()
            self.addCleanup(patched.stop)

    def run_quiet(self, watch: object, code: str = "pass") -> tuple[int, str, Path]:
        logs: list[Path] = []
        with mock.patch("sys.stdout", new_callable=io.StringIO) as out:
            result = run_queue.run("quick", [sys.executable, "-c", code], quiet=True, log_sink=logs.append,
                                   watch_sleep=lambda: watch)
        return result, out.getvalue(), logs[0]

    def test_a_slept_run_is_marked_in_its_result_log_history_and_wait(self) -> None:
        code, out, path = self.run_quiet(Slept(), "raise SystemExit(3)")
        self.assertEqual(code, 3)  # the mark changes no exit code
        first, second = out.splitlines()[:2]
        self.assertIn("FAIL exit=3", first)
        self.assertTrue(first.endswith(" WARNING-sleep"), first)
        self.assertEqual(second, WARNING)
        self.assertEqual(smoke.sleep_warning(path), WARNING)
        entry = run_queue.history_entry(1)
        assert entry is not None
        self.assertEqual(entry["sleep"], WARNING)
        waited = run_queue._wait_lines(1, entry)
        self.assertIn("WARNING-sleep", waited[0])
        self.assertEqual(waited[1], WARNING)

    def test_the_commands_log_descriptor_appends_so_a_left_over_writer_cannot_overwrite_the_warning(self) -> None:
        code, _, path = self.run_quiet(Slept(), "import fcntl, os; print(bool(fcntl.fcntl(1, fcntl.F_GETFL) & os.O_APPEND))")
        self.assertEqual((code, "True" in path.read_text().splitlines()), (0, True))
        self.assertEqual(smoke.sleep_warning(path), WARNING)

    def test_a_clean_run_and_a_broken_watch_say_nothing(self) -> None:
        clean = mock.Mock(finish=mock.Mock(return_value=None))
        broken = mock.Mock(finish=mock.Mock(side_effect=RuntimeError("clock")))
        for watch in (clean, broken):
            code, out, path = self.run_quiet(watch)
            self.assertEqual((code, "sleep" in out, smoke.sleep_warning(path)), (0, False, None))

    def test_a_run_is_watched_unless_a_test_turns_the_watch_off(self) -> None:  # ARC-DEV-3945
        slept = mock.Mock(return_value=Slept())  # never the real Watch: this Mac's power state is not read
        with mock.patch.object(run_queue.sleep_state, "Watch", slept), mock.patch("sys.stdout", new_callable=io.StringIO):
            for value, watched in ((None, 1), ("1", 1), ("0", 0)):
                slept.reset_mock()
                with mock.patch.dict(os.environ, {} if value is None else {run_queue.SLEEP_WATCH_ENV: value}):
                    run_queue.run("quick", [sys.executable, "-c", "pass"], quiet=True)
                self.assertEqual(slept.call_count, watched, value)
        with mock.patch.dict(os.environ, {run_queue.SLEEP_WATCH_ENV: "0"}):  # an injected watch is still asked
            self.assertIn("WARNING-sleep", self.run_quiet(Slept())[1])


class SmokeChainTests(unittest.TestCase):
    def test_the_summary_and_the_last_line_name_the_slept_steps_and_daily_still_reads_it(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        slept, clean = Path(temporary.name) / "slept.log", Path(temporary.name) / "clean.log"
        slept.write_text(f"x\nARCANUM_QUEUE ticket=4 {WARNING}\n")
        clean.write_text("x\n")

        def runner(kind, command, *, log_sink, **rest) -> int:
            log_sink(slept if command[0] == "a" else clean)
            return 0

        lines: list[str] = []
        with mock.patch.object(smoke.smoke_history, "append"), mock.patch.object(smoke.smoke_history, "work_tree"):
            smoke.execute([smoke.Step("one", "quick", ("a",)), smoke.Step("two", "quick", ("b",))], runner, lines.append, [])
        self.assertIn(f"  sleep: one: {WARNING}", lines)
        self.assertEqual(sum("sleep: two" in item for item in lines), 0)
        self.assertTrue(lines[-1].startswith("SMOKE PASS 2 of 2"), lines[-1])
        self.assertIn("(WARNING sleep: 1 step run(s)", lines[-1])
        self.assertEqual(daily.parse_smoke("\n".join(lines), 0).passed, ["one", "two"])


if __name__ == "__main__":
    unittest.main()
