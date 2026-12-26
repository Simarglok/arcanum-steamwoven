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
            return False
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

    def test_the_load_beside_a_run_counts_every_other_process(self):
        listing = "  7  90.0 /a/game\n  8  12.5 /b/some tool\n  9   5.0 /c/x\n 10   0.5 /c/y\n"
        self.assertEqual("18 % in all, 1 over 5 %: 12.5 some tool, 5.0 x, 0.5 y", scenario.others(7, listing))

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
