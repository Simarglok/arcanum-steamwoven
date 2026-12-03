"""ARC-DEV-3739: the sleep verdict of a run from a synthetic `pmset -g log`, and the held assertion with fake children."""
from __future__ import annotations

from datetime import datetime, timedelta, timezone
import subprocess
import unittest
from unittest import mock

from tools.local_dev import sleep_state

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


if __name__ == "__main__":
    unittest.main()
