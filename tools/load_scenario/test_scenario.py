"""The reading and the comparison of the load scenario (ARC-DEV-5905)."""
import contextlib
import io
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from tools.load_scenario import scenario

LOG = """PERF phase travel begin hero=1
PERF SUMMARY travel s=60,0 frames=33892 fps=564,8 frame[avg=1,77 p50=1,71 p95=2,20 p99=3,30 max=108,5] n>8.3=1 n>16.7=1 n>40=1 n>100=0 unfocused=0 walks=1/0
PERF SUMMARY travel cpu[avg=0,62 p50=0,38 p95=1,73 p99=2,87 max=108,4] over5.5=0,1%
PERF SUMMARY travel gc/s=0,5/0,2/0,07 gcPauseMs/s=6,9 allocMiB/s=152 allocKiB/frame=276,18 video=1MiB
PERF travel t=1 fps=98 pacing=180/180
PERF travel t=2 fps=181 pacing=180/250
PERF travel t=3 fps=571 pacing=180/295
PERF travel t=4 fps=560 pacing=180/295
PERF done
"""


class LoadScenarioTests(unittest.TestCase):
    def test_a_log_with_decimal_commas_gives_the_measures_of_each_phase(self):
        self.assertEqual({"travel": {"fps": 564.8, "median ms": 1.71, "p95 ms": 2.2, "p99 ms": 3.3, "over 40 ms": 1, "over 100 ms": 0, "cpu ms": 0.62, "KiB/frame": 276.18}}, scenario.measures(LOG))

    def test_every_side_runs_once_a_round_and_each_starts_equally_often(self):
        turns = scenario.turns(["base", "control", "new"], 6)
        self.assertTrue(all(sorted(turn) == ["base", "control", "new"] for turn in turns))
        self.assertEqual({"base": 2, "control": 2, "new": 2}, {side: [turn[0] for turn in turns].count(side) for side in ("base", "control", "new")})

    def test_no_side_always_follows_the_same_one(self):
        followers = {(turn[at], turn[at + 1]) for turn in scenario.turns(["base", "control", "new"], 6) for at in range(2)}
        self.assertEqual(6, len(followers))

    def test_a_log_that_is_no_whole_measurement_is_refused(self):
        self.assertIsNone(scenario.refusal(LOG))
        self.assertIn("did not reach its end", scenario.refusal(LOG.replace("PERF done", "")))
        self.assertIn("without focus in 900", scenario.refusal(LOG.replace("unfocused=0", "unfocused=900")))
        self.assertIn("travel KiB/frame", scenario.refusal(LOG.replace("allocMiB/s=152 allocKiB/frame=276,18", "0,0ARC-DEV-367 perf light-anim")))
        self.assertIn("did not reach its end", scenario.refusal(""))

    def test_a_run_held_at_the_rate_of_the_display_is_refused(self):
        capped = LOG.replace("fps=571 ", "fps=180 ")
        self.assertIn("travel was held at the display's 180", scenario.refusal(capped))
        stand = "PERF phase stand begin hero=1\nPERF stand t=1 fps={} pacing=60/60\n"
        self.assertIn("travel was held at the display's 180", scenario.held(stand.format(335) + capped))
        self.assertIn("stand was held", scenario.held(stand.format(180) + LOG), "the hero stands: the game itself aims lower")
        self.assertIsNone(scenario.held(stand.format(335) + LOG))

    def test_a_run_that_cannot_show_a_ceiling_is_refused(self):
        self.assertIn("rate is not known", scenario.held("PERF phase stand begin hero=1\nPERF stand t=1 fps=180 pacing=60/60\n"))
        self.assertIn("no frame rate by the second in travel", scenario.refusal("\n".join(line for line in LOG.splitlines() if " t=" not in line)))
        self.assertIn("ran twice", scenario.held(LOG + LOG))
        self.assertIn("no frame rate by the second in stand", scenario.held("PERF phase stand begin hero=1\n" + LOG))

    def test_a_block_whose_warm_up_was_held_stops_at_once(self):
        def play(work, side, name, *_):
            (work / f"{side}-{name}.log").write_text(LOG.replace("fps=571 ", "fps=180 "))
            return "held"
        with tempfile.TemporaryDirectory() as folder, mock.patch.object(scenario, "play", play), self.assertRaisesRegex(SystemExit, "after its warm-up"):
            scenario.run(Path(folder), ["base", "new"], 1, "travel:1", "slot0014")

    def test_the_table_judges_only_whole_equal_rounds(self):
        with tempfile.TemporaryDirectory() as folder:
            work = Path(folder)
            for name in ("base-1", "base-2", "new-1"):
                (work / f"{name}.log").write_text(LOG)
            with self.assertRaisesRegex(SystemExit, "same rounds"):
                scenario.table(work, ["base", "new"])
            (work / "new-2.log").write_text("")
            with self.assertRaisesRegex(SystemExit, "new-2"):
                scenario.table(work, ["base", "new"])
            (work / "new-2.log").write_text(LOG)
            with contextlib.redirect_stdout(io.StringIO()) as out:
                scenario.table(work, ["base", "new"])
            self.assertEqual(5, out.getvalue().count("within the limit"))
            self.assertIn("| travel | 2 | new | 564.8 | 1.71 | 2.2 | 3.3 | 1 | 0 | 276.18 |", out.getvalue(), "every run stands there by itself")
            with self.assertRaisesRegex(SystemExit, "earlier block"):
                scenario.run(work, ["base", "new"], 1, "travel:1", "slot0014")

    def test_a_difference_is_taken_inside_each_round(self):
        mean, error = scenario.difference([100, 200, 300], [103, 206, 309])
        self.assertAlmostEqual(3, mean)
        self.assertAlmostEqual(0, error)

    def test_the_limit_is_judged_only_when_the_error_allows_it(self):
        self.assertEqual("over the limit", scenario.verdict("median ms", 3.5, 1))
        self.assertEqual("within the limit", scenario.verdict("median ms", 0.5, 1))
        self.assertEqual("not decided: more rounds", scenario.verdict("median ms", 2.5, 1))
        self.assertEqual("over the limit", scenario.verdict("fps", -3.5, 1))
        self.assertEqual("within the limit", scenario.verdict("fps", 3.5, 1))

    def test_the_load_beside_a_run_leaves_the_game_out(self):
        self.assertEqual([184.5, 4.5, 93784.5], [scenario.seconds(t) for t in ("3:04.50", "0:04.50", "1-02:03:04.50")])
        before, now = {7: (10, "game"), 8: (1, "x")}, {7: (14, "game"), 8: (2, "x"), 9: (3, "new")}
        self.assertEqual([(150, 9, "new"), (50, 8, "x")], scenario.loads(before, now, 2, {7}))
        self.assertIn(scenario.os.getpid(), scenario.processes())

    def test_a_process_busy_for_more_than_five_seconds_disturbs_a_run(self):
        def looks(*cpus, name="x"):
            return [(2.6 * at, 2.6, [(cpu, 8, name)]) for at, cpu in enumerate(cpus, 1)]
        self.assertEqual((70, "x"), scenario.disturber(looks(0, 60, 70, 0, 0), 60))
        self.assertIsNone(scenario.disturber(looks(60, 0, 60, 0, 60), 60), "never two looks on end")
        self.assertIsNone(scenario.disturber(looks(90, 90, 90, 0, 0, 0, 0), 9), "before the measured phase")
        self.assertIsNone(scenario.disturber(looks(90, 90, 90, name="WindowServer"), 60), "it shows the game's own frames")
        self.assertEqual(25, scenario.disturber(looks(0, 22, 25, 0, name="mds_stores"), 60)[0], "a job of the system has the lower limit")
        self.assertIsNone(scenario.disturber(looks(18, 19, 19, name="backupd"), 60))
        self.assertIsNone(scenario.disturber(looks(30, 30, 30), 60), "another process under 50 %")
        self.assertEqual(24, scenario.jobs([(12, 1, "mdworker_shared"), (12, 2, "XProtectBridgeService"), (40, 3, "x")]))
        self.assertEqual(80, scenario.measured("walk:20,travel:60"))

    def test_a_marked_run_is_repeated_once_after_the_last_round(self):
        calls = []

        def play(work, side, name, *_):
            calls.append(f"{side}-{name}")
            return "disturbed" if (side, name) in (("new", "1"), ("base", "2"), ("base", "2r")) else None
        with tempfile.TemporaryDirectory() as folder, mock.patch.multiple(scenario, play=play, locked=lambda: False), mock.patch.object(scenario.time, "sleep"), \
                contextlib.redirect_stdout(io.StringIO()) as out:
            self.assertEqual(1, scenario.run(Path(folder), ["base", "new"], 2, "travel:1", "slot0014"))
            self.assertEqual(["base-warm", "base-1", "new-1", "new-2", "base-2", "new-1r", "base-2r"], calls)
            self.assertIn("without a clean run: base-2\n", out.getvalue())
            calls.clear()
            scenario.run(Path(folder), ["base", "new"], 2, "travel:1", "slot0014", minutes=-1)
            self.assertNotIn("new-1r", calls)

    def test_the_table_shows_every_run_and_judges_the_repeat(self):
        with tempfile.TemporaryDirectory() as folder:
            work = Path(folder)
            slow = LOG.replace("fps=564,8", "fps=300,0")
            for name, text in {"base-1": LOG, "base-2": LOG, "base-3": LOG, "new-1": LOG, "new-2": slow, "new-2r": LOG, "new-3": slow, "new-3r": slow}.items():
                (work / f"{name}.log").write_text(text)
            for name in ("new-2", "new-3", "new-3r"):
                (work / f"{name}.mark").write_text("another process")
            with contextlib.redirect_stdout(io.StringIO()) as out:
                scenario.table(work, ["base", "new"])
        shown, judged, as_run = out.getvalue().split("Difference from base")
        self.assertEqual(3, shown.count("another process"))
        self.assertIn("| travel | 2r | new | 564.8 |", shown)
        self.assertIn("| travel | fps | new | 2 | +0.0 % +- 0.0 | within the limit |", judged)
        self.assertIn("| travel | fps | new | 3 | -31.3 %", as_run)

    def test_six_rounds_of_four_sides_are_even(self):
        turns = scenario.turns(["first", "base", "control", "new"], 6)
        self.assertEqual({9}, {sum(turn.index(side) for turn in turns) for side in turns[0]}, "the same mean place")
        followers = [(turn[at], turn[at + 1]) for turn in turns for at in range(3)]
        self.assertEqual({1, 2}, {followers.count((a, b)) for a in turns[0] for b in turns[0] if a != b})

    def test_the_measured_commit_cannot_write_into_the_shared_kit(self):
        from tools.local_dev import package
        self.assertEqual(package.KIT_TOOL.as_posix(), scenario.KIT_TOOL, "the package skips the kit of a commit without this file")
        who = {f"GIT_{role}_{what}": "test" for role in ("AUTHOR", "COMMITTER") for what in ("NAME", "EMAIL")}  # a machine of GitHub has no identity
        with tempfile.TemporaryDirectory() as folder, mock.patch.dict("os.environ", who):
            made = scenario.scaffolded("HEAD", Path(folder) / "index")
        changed = scenario.git("diff", "--name-status", "--no-renames", "HEAD", made).splitlines()
        self.assertIn(f"D\t{scenario.KIT_TOOL}", changed)
        self.assertEqual(4, len(changed), changed)

    def test_the_measuring_code_needs_exactly_one_place(self):
        self.assertEqual("a X c", scenario.replaced("a b c", "b", "X"))
        for text in ("a c", "b b"):
            with self.assertRaises(SystemExit):
                scenario.replaced(text, "b", "X")


if __name__ == "__main__":
    unittest.main()
