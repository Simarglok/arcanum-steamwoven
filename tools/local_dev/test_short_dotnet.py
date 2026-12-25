"""ARC-DEV-5840: the place for one short dotnet run beside the two ordinary ones (short_dotnet.py, run_queue.takes_short_place)."""
from __future__ import annotations

import json
import os
from pathlib import Path
import random
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools.local_dev import own_home, run_queue, short_dotnet, smoke

own_home.use()
NOW = 1_000_000.0
FILTER = "FullyQualifiedName~Walk"


def dotnet(seq: int, *, started: float | None = None, short: bool = False, place: bool = False, at: float | None = None,
           estimate: float | None = 60.0, priority: int = run_queue.NORMAL) -> dict:
    """A dotnet ticket; `started` is how many seconds before NOW it started, `place` whether it did in the short place."""
    ticket = {"seq": seq, "kind": "dotnet", "priority": priority, "enqueuedAt": NOW - 1000 + seq if at is None else at,
              "startedAt": None if started is None else NOW - started}
    if estimate is not None:
        ticket["estimateSeconds"] = estimate
    return {**ticket, **({"short": True} if short else {}), **({"shortPlace": True} if place else {})}


def old_starts(mine: dict, live: list[dict]) -> bool:
    """The dotnet rule of a wrapper from before this place: every running dotnet run fills one of the two places."""
    order = run_queue.order_of(live)
    return sum(1 for item in live if item["seq"] != mine["seq"] and (item.get("startedAt") or order(item) < order(mine))) < 2


class CommandKindTests(unittest.TestCase):
    def kind(self, *command: str) -> str | None:
        return short_dotnet.kind_of_command(command)

    def test_builds_and_restores_are_a_build(self) -> None:
        self.assertEqual(self.kind("dotnet", "build", "Arcanum.Steamwoven.sln", "-v", "q"), "build")
        self.assertEqual(self.kind("/sdk/dotnet", "restore"), "build")
        self.assertEqual(self.kind("sh", "-c", "dotnet restore A.sln --locked-mode && dotnet build A.sln --no-restore"), "build")
        self.assertEqual(self.kind("/bin/bash", "-ec", "$DOTNET_ROOT/dotnet build A.csproj;"), "build")

    def test_the_smoke_build_step_is_a_build(self) -> None:
        step, = smoke.build_steps({}, "godot", build=True, imported=True)
        self.assertEqual(short_dotnet.kind_of_command(step.command), "build")

    def test_a_filtered_test_of_one_project_is_a_test(self) -> None:
        self.assertEqual(self.kind("dotnet", "test", "tests/A", "--no-build", "--filter", FILTER), "test")
        self.assertEqual(self.kind("dotnet", "test", "tests/A", f"--filter=TestCategory!=RealData&({FILTER}|ClassName=B)"), "test")
        self.assertEqual(self.kind("sh", "-c", f'dotnet build tests/A && dotnet test tests/A --filter "{FILTER}|Name=x" '
                                               '--logger "console;verbosity=minimal"'), "test")

    def test_a_test_of_a_solution_is_of_no_kind(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(self.kind("dotnet", "test", folder, "--filter", FILTER), "test")
            (Path(folder) / "All.sln").touch()
            self.assertIsNone(self.kind("dotnet", "test", folder, "--filter", FILTER))
        self.assertIsNone(self.kind("dotnet", "test", "A.slnf", "--filter", FILTER))

    def test_any_other_command_is_of_no_kind(self) -> None:
        for command in (("dotnet", "test", "tests/A"), ("dotnet", "test", "tests/A", "--filter", "TestCategory!=RealData"),
                        ("dotnet", "test", "A.sln", "--filter", FILTER), ("dotnet", "test", "--no-build", "--filter", FILTER),
                        ("dotnet", "test", "tests/A", "--filter", f"{FILTER}|TestCategory!=RealData"),
                        ("dotnet", "test", "tests/A", "--filter"), ("dotnet", "publish", "A"), ("dotnet",), ("bash", "root.sh"),
                        ("python3", "run_tests.py"), ("env", "DAT_ROOT=/game", "dotnet", "build"), (),
                        ("sh", "-c", f"dotnet test tests/A --filter {FILTER}; dotnet test tests/B --filter {FILTER}"),
                        ("sh", "-c", "dotnet build A & dotnet build B"), ("sh", "-c", "dotnet build A || true"),
                        ("sh", "-c", 'for p in "$@"; do dotnet build "$p"; done', "x"), ("sh", "-c", "dotnet build $P"),
                        ("sh", "-c", "dotnet build A\npython3 long.py"), ("sh", "-c", "dotnet build 'A"), ("sh", "-c", ""),
                        ("sh", "-c", "dotnet build `x`"), ("sh", "-c", "dotnet build A && python3 long.py")):
            self.assertIsNone(short_dotnet.kind_of_command(command), command)


class HistoryTests(unittest.TestCase):
    def line(self, seconds: float, kind: str | None = "build", code: int = 0) -> str:
        return json.dumps({"kind": "dotnet", "startedAt": 5.0, "endedAt": 5.0 + seconds, "exit": code,
                           **({"dotnetKind": kind} if kind else {})})

    def test_a_kind_is_short_by_its_measured_runs(self) -> None:
        self.assertTrue(short_dotnet.is_short("build", [self.line(20)] * 20))
        self.assertTrue(short_dotnet.is_short("build", [self.line(20)] * 18 + [self.line(300)] * 2))
        self.assertFalse(short_dotnet.is_short("build", [self.line(20)] * 17 + [self.line(300)] * 3))

    def test_an_unknown_length_is_never_short(self) -> None:
        for lines in ([], [self.line(20)] * 19, [self.line(20, "test")] * 50, [self.line(20, None)] * 50,
                      [self.line(1, code=1)] * 50, ['{"dotnetKind": "build"', '"dotnetKind"', '{"dotnetKind": "build", "exit": 0, "startedAt": 1}'] * 20):
            self.assertFalse(short_dotnet.is_short("build", lines))
        self.assertFalse(short_dotnet.is_short(None, [self.line(20, None)] * 50))

    def test_only_the_newest_runs_count(self) -> None:
        self.assertFalse(short_dotnet.is_short("build", [self.line(20)] * 300 + [self.line(300)] * 200))
        self.assertTrue(short_dotnet.is_short("build", [self.line(300)] * 300 + [self.line(20)] * 200))


class MemoryTests(unittest.TestCase):
    def allows(self, level: int | None, free: int | None) -> bool:
        return short_dotnet.memory_allows({"kern.memorystatus_vm_pressure_level": level, "kern.memorystatus_level": free}.get)

    def test_the_place_needs_normal_pressure_and_free_memory(self) -> None:
        limit = short_dotnet.MIN_FREE_PERCENT
        self.assertTrue(self.allows(1, limit))
        for level, free in ((1, limit - 1), (2, 90), (4, 90), (None, 90), (1, None)):
            self.assertFalse(self.allows(level, free), (level, free))

    @unittest.skipUnless(sys.platform == "darwin", "sysctl of macOS")
    def test_the_two_values_can_be_read_here(self) -> None:
        self.assertIn(short_dotnet._sysctl("kern.memorystatus_vm_pressure_level"), (1, 2, 4))
        self.assertIn(short_dotnet._sysctl("kern.memorystatus_level"), range(101))
        self.assertIsNone(short_dotnet._sysctl("kern.no_such_value"))


class ShortPlaceTests(unittest.TestCase):
    def setUp(self) -> None:
        self.memory = True
        for patcher in (patch.object(run_queue.time, "time", lambda: NOW),
                        patch.object(short_dotnet, "memory_allows", lambda: self.memory)):
            patcher.start()
            self.addCleanup(patcher.stop)

    def starts(self, mine: dict, *others: dict) -> str | None:
        """`ordinary` or `short` when the run may start now, None when it waits."""
        live = [*others, mine]
        waiting_for = run_queue.blocker(mine, live)
        return "ordinary" if waiting_for is None else "short" if run_queue.takes_short_place(mine, live, waiting_for) else None

    def test_a_short_run_starts_beside_two_ordinary_ones(self) -> None:
        both = [dotnet(1, started=9), dotnet(2, started=9)]
        self.assertEqual(self.starts(dotnet(9, short=True), *both, dotnet(3)), "short")
        self.assertIsNone(self.starts(dotnet(9), *both))
        self.assertEqual(self.starts(dotnet(9, short=True), both[0]), "ordinary")

    def test_with_an_ordinary_place_free_a_short_run_waits_its_turn(self) -> None:
        self.assertIsNone(self.starts(dotnet(9, short=True), dotnet(1, started=9), dotnet(3)))

    def test_one_run_holds_the_place_and_the_first_in_the_order_gets_it(self) -> None:
        both = [dotnet(1, started=9), dotnet(2, started=9)]
        self.assertIsNone(self.starts(dotnet(9, short=True), *both, dotnet(3, started=5, short=True, place=True)))
        self.assertIsNone(self.starts(dotnet(9, short=True), *both, dotnet(3, short=True)))
        self.assertEqual(self.starts(dotnet(3, short=True), *both, dotnet(9, short=True)), "short")

    def test_the_run_in_the_place_fills_no_ordinary_place(self) -> None:
        self.assertEqual(self.starts(dotnet(9), dotnet(1, started=9), dotnet(3, started=5, place=True)), "ordinary")

    def test_a_run_that_turns_out_long_counts_as_an_ordinary_one(self) -> None:
        limit = short_dotnet.SHORT_SECONDS
        long = dotnet(3, started=limit, short=True, place=True)
        self.assertIsNone(self.starts(dotnet(9), dotnet(1, started=90), long))  # no third long run
        self.assertIsNone(self.starts(dotnet(9, short=True), dotnet(1, started=90), dotnet(2, started=90), long))  # nor a fourth run
        self.assertIsNone(self.starts(dotnet(9, short=True), dotnet(1, started=90), long))  # the place stays closed until it ends
        self.assertEqual(self.starts(dotnet(9), dotnet(1, started=90), {**long, "startedAt": NOW - limit + 1}), "ordinary")

    def test_the_place_is_closed_on_low_memory_and_while_the_owner_plays(self) -> None:
        both = [dotnet(1, started=9), dotnet(2, started=9)]
        playing = {"seq": 0, "kind": "window", "lane": run_queue.SINGLE, "startedAt": 1.0, "priority": run_queue.FRONT, "enqueuedAt": 0.0,
                   "playing": True, "since": 1.0, "until": None}
        self.assertIsNone(self.starts(dotnet(9, short=True), *both, playing))
        self.memory = False
        self.assertIsNone(self.starts(dotnet(9, short=True), *both))
        self.assertEqual(self.starts(dotnet(9, short=True), both[0]), "ordinary")  # only the extra place reads the memory

    def test_the_place_is_closed_for_an_export(self) -> None:
        both = [dotnet(1, started=9), dotnet(2, started=9)]
        for started in (None, NOW - 5):
            export = {"seq": 3, "kind": "export", "lane": run_queue.EXPORT, "priority": run_queue.NORMAL, "enqueuedAt": NOW - 990, "startedAt": started}
            self.assertIsNone(self.starts(dotnet(9, short=True), *both, export))  # draining (it waits only for running dotnet runs), or running

    def test_the_ticket_names_the_kind_and_the_history_decides(self) -> None:
        with tempfile.TemporaryDirectory() as home, patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": home}):
            command = ("dotnet", "build", "A.sln")
            self.assertEqual(run_queue._dotnet_kind("dotnet", command), {"dotnetKind": "build"})  # no history yet
            history = run_queue.folder() / "history.jsonl"
            history.parent.mkdir(parents=True)
            history.write_text((json.dumps({"dotnetKind": "build", "exit": 0, "startedAt": 1.0, "endedAt": 20.0}) + "\n") * 20)
            self.assertEqual(run_queue._dotnet_kind("dotnet", command), {"dotnetKind": "build", "short": True})
            self.assertEqual(run_queue._dotnet_kind("dotnet", ("bash", "root.sh")), {})
            self.assertEqual(run_queue._dotnet_kind("window", command), {})
            with patch.object(short_dotnet, "is_short", side_effect=RuntimeError("x")), patch.object(run_queue, "say"):
                self.assertEqual(run_queue._dotnet_kind("dotnet", command), {})


class MixedWrappersTests(unittest.TestCase):
    """AC4: random days with wrappers from before this place beside the new ones, in steps of a second."""

    def day(self, seed: int, old_share: float) -> None:
        dice = random.Random(seed)
        clock = [NOW]
        waiting, running, ends, started, old, history = [], [], {}, {}, set(), []
        plan = sorted((NOW + dice.uniform(0, 1500), seq) for seq in range(1, 61))
        with patch.object(run_queue.time, "time", lambda: clock[0]), patch.object(short_dotnet, "memory_allows", lambda: True):
            while plan or waiting or running:
                clock[0] += 1
                self.assertLess(clock[0], NOW + 20000, "a run starves")
                running = [item for item in running if ends[item["seq"]] > clock[0]]
                while plan and plan[0][0] <= clock[0]:
                    at, seq = plan.pop(0)
                    short = dice.random() < 0.5
                    waiting.append(dotnet(seq, at=at, short=short, estimate=dice.choice((30.0, 60.0, 250.0))))
                    ends[seq] = dice.choice((5, 20, 50, 200)) if short else dice.randint(20, 300)  # some turn out long
                    if dice.random() < old_share:
                        old.add(seq)
                        waiting[-1].pop("short", None)
                for mine in dice.sample(waiting, len(waiting)):  # the wrappers look in any order
                    live = [*running, *waiting]
                    if mine["seq"] in old:
                        if not old_starts(mine, live):
                            continue
                    else:
                        waiting_for = run_queue.blocker(mine, live)
                        if waiting_for is not None:
                            if not run_queue.takes_short_place(mine, live, waiting_for):
                                continue
                            mine["shortPlace"] = True
                    ordinary = [item for item in running if not run_queue.in_short_place(item, clock[0])]
                    self.assertLessEqual(len(running), 2, "more than three at once")
                    if mine.get("shortPlace"):
                        self.assertEqual(len(ordinary), 2)
                    else:
                        self.assertLess(len(ordinary), 2)
                        order = run_queue.order_of(live)
                        passed = [item for item in waiting if order(item) < order(mine)]
                        self.assertLessEqual(len(passed), 1 - len(ordinary), "an ordinary place taken out of the order")
                    waiting.remove(mine)
                    mine["startedAt"] = clock[0]
                    ends[mine["seq"]] += clock[0]
                    running.append(mine)
                    history.append(mine)
        self.assertEqual(len(history), 60)

    def test_an_older_wrapper_waits_for_one_short_run_at_most(self) -> None:
        for seconds in (20, 50, 70, 200):  # what the runs of the steady flow of short ones really take
            with self.subTest(seconds=seconds):
                clock, mine = [NOW], dotnet(3, at=NOW)
                running = [dotnet(1, started=0), dotnet(2, started=0)]
                ends, flow = {1: NOW + 100, 2: NOW + 250}, [dotnet(seq, at=NOW + 1, short=True) for seq in range(4, 44)]
                with patch.object(run_queue.time, "time", lambda: clock[0]), patch.object(short_dotnet, "memory_allows", lambda: True):
                    while not old_starts(mine, [*running, mine, *flow]):
                        clock[0] += 1
                        running = [item for item in running if ends[item["seq"]] > clock[0]]
                        for item in list(flow):
                            live = [*running, mine, *flow]
                            waiting_for = run_queue.blocker(item, live)
                            if waiting_for is None or run_queue.takes_short_place(item, live, waiting_for):
                                self.assertIsNotNone(waiting_for, "it passed the older wrapper to an ordinary place")
                                flow.remove(item)
                                running.append({**item, "startedAt": clock[0], "shortPlace": True})
                                ends[item["seq"]] = clock[0] + seconds
                # the first ordinary run ends after 100 s; the short run beside it then is the only one it still waits for
                self.assertLessEqual(clock[0] - NOW, 100 + seconds)

    def test_every_run_starts_in_order_and_never_more_than_three_run(self) -> None:
        for seed in range(4):
            for old_share in (0.0, 0.4, 1.0):
                with self.subTest(seed=seed, old_share=old_share):
                    self.day(seed, old_share)


if __name__ == "__main__":
    unittest.main()
