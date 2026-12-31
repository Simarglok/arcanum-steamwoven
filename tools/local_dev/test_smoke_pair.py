"""ARC-DEV-5512: two steps of one `./arcanum smoke pr` at once - what the queue admits, the order, the stop, the way back."""
from __future__ import annotations

import argparse
import contextlib
import io
import itertools
import json
import os
from pathlib import Path
import random
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

from tools.local_dev import run_queue, smoke, smoke_pair
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

LONG = run_queue.HEAVY_SECONDS + 30


def run(seq: int, checkout: str, estimate: float = 20.0, started: bool = False, kind: str = "window", pair: str | None = None,
        second: bool = False, **more) -> dict:
    lane = run_queue.lane_for(kind, estimate, 3)
    item = {"seq": seq, "kind": "export" if kind == "solo" else kind, "startedAt": 1.0 if started else None,
            "priority": run_queue.LAST if second else run_queue.NORMAL, "enqueuedAt": float(seq), "estimateSeconds": estimate,
            "cwd": f"/work/{checkout}", **({"lane": lane} if lane else {}), **({"solo": True} if kind == "solo" else {}),
            **({"pair": pair} if pair else {}), **({"second": True} if second else {}), **more}
    return item


def admit(item: dict, live: list[dict]) -> bool:
    """What _wait_turn does under the queue lock: take a place when nothing is in the way."""
    if run_queue.blocker(item, live) is not None:
        return False
    if run_queue.lane_of(item) in (run_queue.HEAVY, run_queue.SHORT):
        place = run_queue.place_for(item, live)
        if place != item["lane"]:
            item.update({"nature": item["lane"], "lane": place})
    item["startedAt"] = 1.0
    return True


class QueueCase(unittest.TestCase):
    lanes = "3"

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.root / "home"), run_queue.LANES_ENV: self.lanes,
                                           run_queue.SHUTDOWN_ENV: "0", run_queue.SLEEP_WATCH_ENV: "0", run_queue.TAKE_FOCUS_ENV: "1"})
        self.env.start()
        os.environ.pop(run_queue.TICKET_ENV, None)

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def waits_for(self, item: dict, *others: dict) -> int | None:
        found = run_queue.blocker(item, [*others, item])
        return None if found is None else found["seq"]


class SecondStepTests(QueueCase):
    """The admission rule (run_queue._second_blocker)."""

    def test_a_second_step_starts_beside_its_first_one_and_only_in_the_same_smoke_run(self) -> None:
        first = run(1, "a", started=True, pair="p")
        self.assertIsNone(self.waits_for(run(2, "a", pair="p", second=True), first))
        self.assertEqual(self.waits_for(run(2, "a", pair="q"), first), 1)  # another smoke of the checkout
        self.assertEqual(self.waits_for(run(2, "a"), first), 1)  # an ad-hoc run of the checkout
        self.assertEqual(self.waits_for(run(2, "a", pair="p", second=True), {**first, "pair": "q"}), 1)

    def test_a_long_second_step_waits_for_the_first_one(self) -> None:
        self.assertEqual(self.waits_for(run(2, "a", LONG, pair="p", second=True), run(1, "a", started=True, pair="p")), 1)

    def test_one_second_step_runs_on_the_whole_mac(self) -> None:
        live = [run(1, "a", started=True, pair="p"), run(2, "a", started=True, pair="p", second=True, lane="heavy", nature="short")]
        self.assertEqual(self.waits_for(run(4, "b", pair="q", second=True), *live), 2)

    def test_it_leaves_a_place_free_and_lets_every_waiting_run_go_first(self) -> None:
        first, second = run(1, "a", started=True, pair="p"), run(9, "a", pair="p", second=True)
        self.assertIsNone(self.waits_for(second, first, run(2, "b", started=True)))
        self.assertIsNotNone(self.waits_for(second, first, run(2, "b", started=True), run(3, "c", started=True)))
        self.assertEqual(self.waits_for(second, first, run(4, "b")), 4)  # it could start: it goes first, however late it came
        self.assertEqual(self.waits_for(second, first, run(4, "b", LONG)), 4)
        self.assertEqual(self.waits_for(second, first, run(4, "b", kind="export")), 4)
        self.assertEqual(self.waits_for(second, first, run(4, "b", kind="solo")), 4)
        # an export that lets this checkout's next step pass (it arrived shortly before and is long) lets the second step pass too
        self.assertIsNone(self.waits_for(second, first, run(4, "b", 300.0, kind="export")))
        self.assertEqual(self.waits_for(second, first, run(4, "b", 300.0, kind="export", priority=run_queue.FRONT)), 4)
        # a run that could not start anyway (the heavy place is taken, its own checkout runs) holds nothing back
        self.assertIsNone(self.waits_for(second, first, run(2, "b", LONG, started=True), run(4, "c", LONG)))
        self.assertIsNone(self.waits_for(second, first, run(2, "b", started=True), run(4, "b")))

    def test_nothing_waits_for_a_waiting_second_step(self) -> None:
        second = run(1, "a", pair="p", second=True)
        first = run(2, "a", started=True, pair="p")
        for kind in ("window", "headless"):
            self.assertIsNone(self.waits_for(run(3, "b", kind=kind), second, first), kind)
        for kind in ("export", "solo"):
            self.assertEqual(self.waits_for(run(3, "b", kind=kind), second, first), 2, kind)

    def test_with_two_full_sets_and_a_single_step_the_single_step_starts_as_soon_as_without_second_steps(self) -> None:  # AC3
        cases = 0
        for lengths in itertools.product((20.0, LONG), repeat=4):
            one, beside, other, single = lengths
            live = [run(1, "a", one, started=True, pair="p")]
            step = run(2, "a", beside, pair="p", second=True)
            if not admit(step, [*live, step]):
                continue
            with_second, without = [*live, step], list(live)
            for item in (run(3, "b", other, pair="q"), run(4, "c", single)):
                now, before = dict(item), dict(item)
                with_second.append(now)
                without.append(before)
                self.assertEqual(admit(now, with_second), admit(before, without), (lengths, item["seq"]))
                cases += 1
        self.assertEqual(cases, 16)

    def test_the_published_places_keep_the_macs_limit_for_a_wrapper_that_does_not_know_second_steps(self) -> None:
        live = [run(1, "a", started=True, pair="p")]
        for item in (run(2, "a", pair="p", second=True), run(3, "b", LONG), run(4, "c"), run(5, "d")):
            live.append(item)
            admit(item, live)
        running = [item for item in live if item["startedAt"]]
        self.assertEqual([item["seq"] for item in running], [1, 2, 3, 4])  # the long run took a short place beside the second step
        self.assertEqual(sorted(item["lane"] for item in running), ["heavy", "short", "short", "short"])
        self.assertEqual([run_queue.nature_of(item) for item in running], ["short", "short", "heavy", "short"])
        self.assertEqual(self.waits_for(run(6, "e", LONG), *running), 3)  # still one heavy run

    def test_the_owners_setting_turns_second_steps_off(self) -> None:
        first, second = run(1, "a", started=True, pair="p"), run(2, "a", pair="p", second=True)
        run_queue.write_settings({"smokeSteps": 1})
        self.assertEqual(self.waits_for(second, first), 1)
        self.assertIn("one smoke step of a checkout at a time", run_queue.settings_line())
        run_queue.write_settings({"smokeSteps": None})
        self.assertIsNone(self.waits_for(second, first))

    def test_a_waiting_long_step_becomes_the_first_one_before_a_step_queued_after_it(self) -> None:
        long, short = run(2, "a", LONG, pair="p", second=True), run(3, "a", pair="p")
        self.assertTrue(run_queue._is_second(short, [long, short]))  # the first step just ended: the new step does not pass the long one
        self.assertFalse(run_queue._is_second(long, [long, {**short, "second": True}]))
        self.assertFalse(run_queue._is_second(short, [run(2, "a", started=True, pair="p", second=True), short]))
        self.assertTrue(run_queue._is_second(long, [run(1, "a", started=True, pair="p"), long]))

    def test_the_playing_mode_holds_a_second_step(self) -> None:
        playing = {**run(0, "x", started=True, lane="single"), "playing": True, "since": time.time(), "until": None}
        self.assertEqual(self.waits_for(run(2, "a", pair="p", second=True), playing, run(1, "a", started=True, pair="p")), 0)

    def test_random_arrivals_never_stall_and_keep_every_limit(self) -> None:
        for seed in range(60):
            rng, live, seq = random.Random(seed), [], 0
            for step in range(120):
                if rng.random() < 0.6 and sum(not item["startedAt"] for item in live) < 10:
                    seq += 1
                    kind = rng.choice(["window"] * 6 + ["headless", "export", "quick", "dotnet", "solo"])
                    checkout = rng.choice("abcd")
                    pair = f"pair-{checkout}" if kind == "window" and rng.random() < 0.8 else None
                    if pair is None or sum(item.get("pair") == pair for item in live) < 2:
                        item = run(seq, checkout, rng.choice([5.0, 20.0, 60.0, 120.0]), kind=kind, pair=pair)
                        if pair and run_queue._is_second(item, live):
                            item.update({"second": True, "priority": run_queue.LAST})
                        live.append(item)
                for item in live:
                    if not item["startedAt"] and item.get("second") and not run_queue._is_second(item, live):
                        del item["second"]
                        item.update({"priority": run_queue.NORMAL, "enqueuedAt": float(seq)})
                waiting = [item for item in live if not item["startedAt"]]
                if waiting and len(waiting) == len(live):
                    self.assertTrue(any(run_queue.blocker(item, live) is None for item in waiting), f"seed {seed} step {step}: stall")
                for item in rng.sample(waiting, rng.randint(0, len(waiting))):
                    admit(item, live)
                godot = [item for item in live if item["startedAt"] and item["kind"] in run_queue.GODOT_KINDS]
                note = f"seed {seed} step {step}"
                if any(run_queue.lane_of(item) in run_queue.EXCLUSIVE_LANES for item in godot):
                    self.assertEqual(len(godot), 1, note)
                self.assertLessEqual(sum(item.get("lane") == "short" for item in godot), 3, note)
                self.assertLessEqual(sum(item.get("lane") == "heavy" for item in godot), 1, note)
                self.assertLessEqual(sum(run_queue.nature_of(item) == "heavy" for item in godot), 1, note)
                self.assertLessEqual(sum(bool(item.get("second")) for item in godot), 1, note)
                for one, other in itertools.combinations(godot, 2):
                    self.assertFalse(run_queue.shares_project(one, other), note)
                running = [item for item in live if item["startedAt"]]
                for item in rng.sample(running, rng.randint(0, len(running))):
                    live.remove(item)


class OrderTests(unittest.TestCase):
    def step(self, name: str, seconds: float) -> smoke.Step:
        return smoke.Step(name, "window", ("true",), estimate=seconds)

    def test_the_longest_step_goes_first_and_the_long_ones_go_to_the_first_hand(self) -> None:
        waiting = list(enumerate([self.step("b", 23), self.step("a", 65), self.step("slides", 110), self.step("alone", 125), self.step("c", 23)]))
        taken = []
        for hand in (0, 1, 0, 1, 1):
            item = smoke.next_step(waiting, hand)
            waiting.remove(item)
            taken.append(item[1].name)
        self.assertEqual(taken, ["alone", "a", "slides", "b", "c"])
        self.assertEqual(smoke.next_step([(0, self.step("alone", 125))], 1)[1].name, "alone")

    def test_while_the_heavy_lane_is_in_use_the_first_hand_takes_short_steps_as_long_as_enough_stay(self) -> None:
        steps = [self.step("alone", 125), *(self.step(f"s{n}", 60 + n) for n in range(5))]
        for count, wanted, name in ((5, True, "s4"), (5, False, "alone"), (4, True, "alone"), (0, True, "alone")):
            self.assertEqual(smoke.next_step(list(enumerate(steps[:count + 1])), 0, lambda wanted=wanted: wanted)[1].name, name)

    def order(self, wanted) -> list[str]:
        """The steps in the order two hands take them in turn; `wanted(n)`: whether the heavy lane is in use at the n-th choice."""
        steps = [self.step("alone", 125), self.step("slides", 110), *(self.step(f"s{n:02}", 20 + n) for n in range(30))]
        waiting, taken = list(enumerate(steps)), []
        while waiting:
            count = len(taken)
            item = smoke.next_step(waiting, count % 2, lambda: wanted(count))
            waiting.remove(item)
            taken.append(item[1].name)
        return taken

    def test_a_long_step_is_never_put_off_for_ever_and_the_same_steps_run_in_either_order(self) -> None:
        free, busy, freed = self.order(lambda n: False), self.order(lambda n: True), self.order(lambda n: n < 4)
        self.assertEqual((free[0], free[2]), ("alone", "slides"))
        self.assertEqual((freed[4], freed[6]), ("alone", "slides"))  # the first hand's next choices once the heavy lane is free
        self.assertNotIn("alone", busy[:4])
        self.assertLess(busy.index("alone"), len(busy) - 5)  # the lane is never free: they still go, beside short steps that are left
        self.assertLess(busy.index("alone"), busy.index("slides"))
        only = [(0, self.step("slides", 110)), (1, self.step("alone", 125))]  # only long steps left
        for hand in (0, 1):
            self.assertEqual(smoke.next_step(only, hand, lambda: True)[1].name, "alone")
        for other in (busy, freed):
            self.assertEqual(sorted(other), sorted(free))
            self.assertEqual(len(other), 32)

    def test_only_a_plain_pr_run_has_two_steps(self) -> None:
        parser = argparse.ArgumentParser()
        smoke.configure(parser)
        with patch.object(run_queue, "smoke_steps", return_value=2):
            self.assertEqual(smoke.steps_at_once(parser.parse_args(["pr", "--auto"])), 2)
            for argv in (["pr", "--auto", "--one-at-a-time"], ["pr", "--zones", "core", "--low-priority"], ["complete"], ["full"],
                         ["pr", "--stages", "map", "--env", "ARC_X=1"], ["pr", "--auto", "--take-focus"], ["self-test"]):
                self.assertEqual(smoke.steps_at_once(parser.parse_args(argv)), 1, argv)
        with patch.object(run_queue, "smoke_steps", return_value=1):
            self.assertEqual(smoke.steps_at_once(parser.parse_args(["pr", "--auto"])), 1)


class PairRunTests(QueueCase):
    """The whole way with small commands: smoke.execute, the workers, the real queue in a private folder."""

    def step(self, name: str, seconds: float, code: int = 0, estimate: float = 20.0, beside: tuple[str, ...] = ()) -> smoke.Step:
        """A command that writes its start and its end. With `beside` it first holds until one of those steps has written its start,
        however slowly that one starts; when none does within the hang guard it writes `alone`: the steps ran one at a time."""
        events = str(self.root / "events")
        program = (f"import sys, time; print('go', flush=True); f = open({events!r}, 'a', buffering=1)\n"
                   f"f.write('start {name} %f\\n' % time.time()); limit = time.monotonic() + {HANG_GUARD_SECONDS}\n"
                   f"met = lambda: any(line.split()[:2] == ['start', other] for line in open({events!r}) for other in {beside!r})\n"
                   f"while {bool(beside)} and not met():\n"
                   f"    if time.monotonic() > limit: f.write('alone {name} %f\\n' % time.time()); break\n"
                   f"    time.sleep(0.02)\n"
                   f"time.sleep({seconds}); f.write('end {name} %f\\n' % time.time()); f.close()\n"
                   f"print('broken {name}' if {code} else 'fine'); sys.exit({code})")
        return smoke.Step(name, "window", (sys.executable, "-c", program), expect="^go", estimate=estimate)

    def events(self) -> dict[str, dict[str, float]]:
        found: dict[str, dict[str, float]] = {}
        with contextlib.suppress(FileNotFoundError):
            for line in (self.root / "events").read_text().splitlines():
                what, name, at = line.split()
                found.setdefault(name, {})[what] = float(at)
        return found

    def turns(self) -> list[dict]:
        """The ended runs in the order in which the queue gave them their turn."""
        lines = (run_queue.folder() / "history.jsonl").read_text().splitlines()
        return sorted((json.loads(line) for line in lines), key=lambda entry: entry["startedAt"])

    def test_two_steps_overlap_never_three_and_a_failure_is_named_as_in_a_serial_run(self) -> None:
        steps = [self.step("one", 1.0, estimate=21), self.step("two", 1.0, code=3, estimate=40, beside=("three",)),
                 self.step("three", 1.0, estimate=30, beside=("two",))]
        said: list[str] = []
        with patch.object(smoke.smoke_history, "work_tree", return_value="tree"):
            code = smoke.execute(steps, say=said.append, known=(), pair=smoke_pair.Pair(said.append))
        events = self.events()
        self.assertEqual(code, 1, said)
        self.assertEqual(sorted(events), ["one", "three", "two"])
        self.assertEqual([name for name in events if "alone" in events[name]], [])  # "two" and "three" each saw the other one start
        turns = self.turns()
        self.assertEqual([entry["label"] for entry in turns], ["smoke two", "smoke three", "smoke one"])
        self.assertGreaterEqual(turns[2]["startedAt"], min(entry["endedAt"] for entry in turns[:2]))  # the shortest is last, never a third
        summary = said[said.index("SMOKE summary") + 1:]
        self.assertEqual([line.split()[:2] for line in summary[:3]], [["one", "PASS"], ["two", "FAIL"], ["three", "PASS"]])  # the plan's order
        self.assertRegex(summary[-1], r"^SMOKE FAIL 2 of 3 steps passed - two: ")
        self.assertTrue(any(line.startswith("[two] FAIL exit=3") for line in said), said)
        self.assertFalse(any(smoke_pair.RESULT in line for line in said))
        self.assertTrue(any(entry.get("second") for entry in turns))
        self.assertEqual({entry["step"]: entry["exit"] for entry in smoke.smoke_history.recent(9)}, {"one": 0, "two": 3, "three": 0})

    def test_a_crashed_viewer_is_a_failure_and_not_a_stop(self) -> None:
        # SIGKILL and not os.abort(): for a crash signal macOS writes a report and shows a dialog over the owner's game.
        program = "import os, signal; print('go', flush=True); os.kill(os.getpid(), signal.SIGKILL)"
        crash = smoke.Step("crash", "window", (sys.executable, "-c", program), expect="^go", estimate=50.0)
        said: list[str] = []
        with patch.object(smoke.smoke_history, "work_tree", return_value="tree"):
            code = smoke.execute([crash, *(self.step(name, 0.1) for name in ("one", "two", "three"))], say=said.append, known=(),
                                 pair=smoke_pair.Pair(said.append))
        self.assertEqual(code, 1, said)
        self.assertEqual(sorted(self.events()), ["one", "three", "two"])
        self.assertIn("  crash  FAIL exit=-9", said)
        self.assertFalse(any("not run" in line for line in said))

    def test_the_long_steps_run_first_beside_the_short_ones(self) -> None:
        short = tuple(f"short{n}" for n in range(4))
        steps = [*(self.step(name, 0.4) for name in short), self.step("long1", 0.8, estimate=LONG, beside=short),
                 self.step("long2", 0.8, estimate=LONG)]
        with patch.object(smoke.smoke_history, "work_tree", return_value="tree"):
            self.assertEqual(smoke.execute(steps, say=lambda line: None, known=(), pair=smoke_pair.Pair(lambda line: None)), 0)
        self.assertNotIn("alone", self.events()["long1"])  # a short step started while it ran
        turns = self.turns()
        self.assertEqual(turns[0]["label"], "smoke long1")
        self.assertFalse(any(entry.get("second") for entry in turns if "long" in entry["label"]))

    def test_a_step_that_waits_as_second_becomes_the_first_when_the_first_ends(self) -> None:
        run_queue.write_settings({"smokeSteps": 1})
        with patch.object(smoke.smoke_history, "work_tree", return_value="tree"):
            code = smoke.execute([self.step("one", 0.5), self.step("two", 0.1)], say=lambda line: None, known=(),
                                 pair=smoke_pair.Pair(lambda line: None))
        events = self.events()
        self.assertEqual(code, 0)
        first, last = sorted(events.values(), key=lambda item: item["start"])
        self.assertGreaterEqual(last["start"], first["end"])

    def driver(self) -> subprocess.Popen:
        """A smoke of three long steps in a process of its own; returns when two of them run."""
        parts = [self.step(name, 2 * HANG_GUARD_SECONDS) for name in ("one", "two", "three")]
        program = ("import sys\nfrom unittest.mock import patch\nfrom tools.local_dev import smoke, smoke_pair\n"
                   f"steps = [smoke.Step(n, 'window', c, expect='^go', estimate=20.0) for n, c in {[(s.name, s.command) for s in parts]!r}]\n"
                   "say = lambda line: print(line, flush=True)\n"
                   "with patch.object(smoke.smoke_history, 'work_tree', return_value='tree'):\n"
                   "    sys.exit(smoke.execute(steps, say=say, known=(), pair=smoke_pair.Pair(say)))\n")
        child = subprocess.Popen([sys.executable, "-B", "-c", program], cwd=smoke.ROOT, stdout=subprocess.PIPE,
                                 stderr=subprocess.STDOUT, text=True)
        self.addCleanup(lambda: child.poll() is None and child.kill())
        self.until(lambda: len(self.events()) == 2, "two steps to run")
        return child

    def until(self, done, what: str, seconds: float = HANG_GUARD_SECONDS) -> None:
        limit = time.monotonic() + seconds
        while not done():
            self.assertLess(time.monotonic(), limit, f"waited too long for {what}")
            time.sleep(0.05)

    def live(self) -> list[dict]:
        with run_queue._QueueLock():
            return [item for _, item in run_queue.tickets()]

    def test_a_stop_ends_both_steps_and_starts_no_other(self) -> None:
        child = self.driver()
        pids = [item["childPid"] for item in self.live()]
        child.send_signal(signal.SIGTERM)
        out, _ = child.communicate(timeout=HANG_GUARD_SECONDS)
        self.assertEqual(child.returncode, 128 + signal.SIGTERM, out)
        self.assertEqual(self.live(), [])
        for pid in pids:
            self.assertFalse(run_queue._alive(pid, None) and self.exists(pid), pid)
        self.assertEqual(len(self.events()), 2)
        self.assertIn("not run: ", out)

    def exists(self, pid: int) -> bool:
        with contextlib.suppress(ProcessLookupError):
            os.kill(pid, 0)
            return True
        return False

    def test_a_worker_whose_smoke_is_gone_stops_its_own_wait(self) -> None:
        with self.assertRaises(KeyboardInterrupt):
            smoke_pair.watched_sleep(os.getppid() + 1, lambda seconds: None)(0.1)
        slept: list[float] = []
        smoke_pair.watched_sleep(os.getppid(), slept.append)(0.1)
        self.assertEqual(slept, [0.1])


if __name__ == "__main__":
    unittest.main()
