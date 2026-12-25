"""The reading and the comparison of the load scenario (ARC-DEV-5905)."""
import unittest

from tools.load_scenario import scenario

LOG = """PERF SUMMARY travel s=60,0 frames=33892 fps=564,8 frame[avg=1,77 p50=1,71 p95=2,20 p99=3,30 max=108,5] n>8.3=1
PERF SUMMARY travel cpu[avg=0,62 p50=0,38 p95=1,73 p99=2,87 max=108,4] over5.5=0,1%
PERF SUMMARY travel gc/s=0,5/0,2/0,07 gcPauseMs/s=6,9 allocMiB/s=152 allocKiB/frame=276,18 video=1MiB
PERF travel t=1 fps=9
"""


class LoadScenarioTests(unittest.TestCase):
    def test_a_log_with_decimal_commas_gives_the_measures_of_each_phase(self):
        self.assertEqual({"travel": {"fps": 564.8, "median ms": 1.71, "p95 ms": 2.2, "cpu ms": 0.62, "KiB/frame": 276.18}}, scenario.measures(LOG))

    def test_every_side_runs_once_a_round_and_each_starts_equally_often(self):
        turns = scenario.turns(["base", "control", "new"], 6)
        self.assertTrue(all(sorted(turn) == ["base", "control", "new"] for turn in turns))
        self.assertEqual({"base": 2, "control": 2, "new": 2}, {side: [turn[0] for turn in turns].count(side) for side in ("base", "control", "new")})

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

    def test_the_measuring_code_needs_exactly_one_place(self):
        self.assertEqual("a X c", scenario.replaced("a b c", "b", "X"))
        for text in ("a c", "b b"):
            with self.assertRaises(SystemExit):
                scenario.replaced(text, "b", "X")


if __name__ == "__main__":
    unittest.main()
