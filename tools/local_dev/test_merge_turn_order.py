"""ARC-DEV-6113: the waiting runs of the checkout that holds the merge turn go first in the launch queue (run_queue.turn_priority)."""
from __future__ import annotations

from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import random
import tempfile
import time
import unittest
from unittest.mock import patch

from tools.local_dev import merge_turn, run_queue
from tools.local_dev.test_run_queue import solo_ticket, ticket

HOLDER = "/work/holder"


def run(seq: int, cwd: str, kind: str = "window", estimate: float = 60.0, **fields) -> dict:
    lane = fields.pop("lane", run_queue.lane_for(kind, estimate, 2))
    return ticket(seq, kind, cwd=cwd, estimate=estimate, lane=lane, **fields)


def look(live: list[dict], holder: str | None = HOLDER) -> None:
    """One look of every waiting run at the queue, the last arrival first: the worst order for the rule."""
    for item in sorted(live, key=lambda item: -item["seq"]):
        if not item.get("startedAt") and not item.get("old"):
            item["priority"] = run_queue.turn_priority(item, item.setdefault("own", item["priority"]), live, holder)


class QueueFolderTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(os.path.realpath(temp.name))
        env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.base / "home")})
        env.start()
        self.addCleanup(env.stop)
        for name in (run_queue.LANES_ENV, run_queue.TICKET_ENV):
            os.environ.pop(name, None)

    def waits_for(self, item: dict, live: list[dict]) -> int | None:
        found = run_queue.blocker(item, live)
        return None if found is None else found["seq"]


class TurnOrderTests(QueueFolderTests):
    def order(self, live: list[dict]) -> list[int]:
        return [item["seq"] for item in sorted(live, key=run_queue.order_of(live))]

    def test_the_holders_runs_go_first_among_several_checkouts_and_keep_their_own_order(self) -> None:
        live = [run(1, "/work/a"), run(2, "/work/b"), run(3, HOLDER, estimate=600.0), run(4, "/work/c", estimate=5.0),
                run(5, HOLDER), run(6, HOLDER)]
        self.assertEqual(self.order(live), [4, 1, 2, 5, 6, 3])
        for _ in range(3):
            look(live)
        self.assertEqual(self.order(live), [5, 6, 3, 4, 1, 2])
        look(live, "/work/b")  # the turn went on: the former holder's runs are ordinary again
        self.assertEqual(self.order(live), [2, 4, 1, 5, 6, 3])
        look(live, None)
        self.assertEqual(self.order(live), [4, 1, 2, 5, 6, 3])

    def test_the_owners_launch_and_package_stay_first_and_the_low_runs_stay_behind(self) -> None:
        live = [run(1, HOLDER), run(2, HOLDER, priority=run_queue.LOW), run(3, "/work/a"),
                run(4, "/work/owner", priority=run_queue.FRONT), run(5, HOLDER, priority=run_queue.FRONT)]
        look(live)
        self.assertEqual(self.order(live), [4, 5, 1, 3, 2])

    def test_a_free_place_goes_to_the_holder_and_a_running_run_is_not_stopped(self) -> None:
        for kind, places in (("window", 2), ("dotnet", run_queue.DOTNET_SLOTS), ("quick", run_queue.QUICK_SLOTS)):
            live = [run(seq, f"/work/{seq}", kind, started=seq < places) for seq in range(places + 1)]
            mine = run(9, HOLDER, kind)
            live.append(mine)
            other = live[places]
            with patch.object(run_queue, "short_lanes", return_value=2):
                self.assertIsNotNone(self.waits_for(mine, live), kind)
                look(live)
                running = [item for item in live if item["startedAt"]]
                self.assertEqual(len(running), places, kind)
                self.assertIn(self.waits_for(mine, live), [item["seq"] for item in running], kind)
                live.remove(running[0])  # one place is free
                self.assertIsNone(self.waits_for(mine, live), kind)
                self.assertIsNotNone(self.waits_for(other, live), kind)

    def test_a_later_run_waits_until_an_earlier_one_of_its_checkout_has_moved_forward(self) -> None:
        first, later, other = run(1, HOLDER), run(3, HOLDER), run(2, "/work/a")
        live = [first, other, later]
        self.assertEqual(run_queue.turn_priority(later, run_queue.NORMAL, live, HOLDER), run_queue.NORMAL)
        first["priority"] = run_queue.turn_priority(first, run_queue.NORMAL, live, HOLDER)
        self.assertTrue(run_queue.goes_first(first))
        self.assertLess(run_queue.turn_priority(later, run_queue.NORMAL, live, HOLDER), run_queue.NORMAL)

    def test_a_later_shorter_run_a_solo_run_holds_back_does_not_take_the_place_of_an_earlier_one(self) -> None:
        live = [solo_ticket(1, at=0.0, cwd="/work/a", estimate=180.0), run(9, "/work/b", estimate=600.0, at=400.0),
                run(10, HOLDER, estimate=600.0, at=500.0)]
        look(live)
        self.assertEqual(self.order(live), [10, 1, 9])
        live.append(run(11, HOLDER, at=600.0))
        for _ in range(3):
            look(live)
        self.assertEqual(self.order(live), [10, 1, 11, 9])

    def test_a_second_step_of_the_holder_goes_before_other_second_steps_only(self) -> None:
        mine = run(5, HOLDER, priority=run_queue.LAST)
        live = [run(1, "/work/a", priority=run_queue.LAST), run(2, "/work/b", priority=run_queue.LOW), mine]
        look(live)
        self.assertEqual(self.order(live), [2, 5, 1])

    def test_a_running_solo_run_has_nothing_beside_it(self) -> None:
        mine = run(2, HOLDER)
        live = [solo_ticket(1, started=True, cwd="/work/a", estimate=180.0), mine]
        look(live)
        self.assertTrue(run_queue.goes_first(mine))
        self.assertEqual(self.waits_for(mine, live), 1)

    def test_a_waiting_solo_run_is_passed_only_by_the_holders_runs_of_a_fixed_time(self) -> None:
        delay = run_queue.ORDER_WEIGHT * 180.0
        for exclusive in (solo_ticket(1, at=1000.0, cwd="/work/a", estimate=180.0), run(1, "/work/a", "export", 180.0, at=1000.0)):
            early, late = run(2, HOLDER, at=1000.0 + delay - 1.0), run(3, HOLDER, at=1000.0 + delay + 1.0)
            side = run(4, HOLDER, "dotnet", at=1000.0 + delay + 2.0)
            live = [exclusive, early, late, side]
            for _ in range(3):
                look(live)
            self.assertEqual([run_queue.goes_first(item) for item in live], [False, True, False, True])
            self.assertEqual(self.waits_for(exclusive, live), 2)
            live.remove(early)
            self.assertIsNone(self.waits_for(exclusive, live))
            self.assertEqual(self.waits_for(late, live), 1)
            exclusive["startedAt"] = 1.0  # once it runs, the holder's next run is first behind it
            look(live)
            self.assertTrue(run_queue.goes_first(late))
            self.assertEqual(self.waits_for(late, live), 1)

    def test_an_endless_row_of_the_holders_runs_does_not_keep_a_solo_run_waiting(self) -> None:
        solo = solo_ticket(1, at=0.0, cwd="/work/a", estimate=30.0)
        live, seq = [solo, run(2, HOLDER, at=0.0, started=True)], 2
        for step in range(1, 100):  # every 20 s one run of the holder ends and two more are queued
            for _ in range(2):
                seq += 1
                live.append(run(seq, HOLDER, estimate=20.0, at=20.0 * step))
            live = [item for item in live if not item["startedAt"]]
            for _ in range(2):
                look(live)
            if run_queue.blocker(solo, live) is None:
                break
            next(item for item in sorted(live, key=run_queue.order_of(live)) if run_queue.blocker(item, live) is None)["startedAt"] = 1.0
        else:
            self.fail("the solo run never started")

    def test_a_solo_run_the_playing_mode_holds_does_not_hold_the_holder(self) -> None:
        solo, mine = solo_ticket(1, at=0.0, cwd="/work/a", estimate=1.0), run(2, HOLDER, "headless", at=1000.0)
        playing = {"schema": run_queue.SCHEMA, "seq": 0, "kind": "window", "priority": run_queue.FRONT, "startedAt": 1.0,
                   "playing": True, "until": time.time() + 600.0}
        self.assertTrue(run_queue.is_playing(playing))
        look(live := [solo, mine])
        self.assertFalse(run_queue.goes_first(mine))
        look(live := [playing, *live])
        self.assertTrue(run_queue.goes_first(mine))
        self.assertIsNone(self.waits_for(mine, live))

    def test_the_queue_never_stalls_with_older_wrappers_that_do_not_know_the_turn(self) -> None:
        for seed in range(60):
            rng = random.Random(seed)
            live, seq, holder = [], 0, None
            for step in range(100):
                if rng.random() < 0.1:
                    holder = rng.choice([None, "/work/1", "/work/2", "/work/3"])
                if rng.random() < 0.6 and sum(1 for item in live if not item["startedAt"]) < 9:
                    seq += 1
                    kind = rng.choice(["window", "window", "headless", "export", "quick", "dotnet"])
                    live.append({**run(seq, f"/work/{rng.randint(1, 4)}", kind, rng.choice([5.0, 60.0, 600.0]), at=30.0 * step),
                                 "old": rng.random() < 0.3})
                for _ in range(rng.randint(0, 2)):  # the tickets are often behind the turn
                    look(live, holder)
                waiting = [item for item in live if not item["startedAt"]]
                startable = [item for item in waiting if run_queue.blocker(item, live) is None]
                if waiting and len(waiting) == len(live):
                    self.assertTrue(startable, f"seed {seed} step {step}: nothing can start")
                for item in startable[:rng.randint(0, 3)]:
                    if run_queue.blocker(item, live) is None:
                        item["startedAt"] = 1.0
                live = [item for item in live if not item["startedAt"] or rng.random() < 0.5]


class TurnTicketTests(QueueFolderTests):
    """The wrapper's own part: tickets in a queue folder and the real turn file."""

    def setUp(self) -> None:
        super().setUp()
        self.lanes = {}
        for name in ("a", "b"):
            lane = self.base / f"lane-{name}"
            (lane / ".git").mkdir(parents=True)
            self.lanes[name] = str(lane)

    def quiet(self, call, name: str) -> None:
        with redirect_stdout(io.StringIO()):
            self.assertEqual(call(self.lanes[name]), 0)

    def enqueue(self, name: str, kind: str = "window") -> tuple[int, Path, dict]:
        with patch.object(os, "getcwd", return_value=self.lanes[name]):
            fd, path, mine = run_queue._enqueue(kind, name, ["true"], run_queue.NORMAL, 0.0, 600.0)

        def end() -> None:
            path.unlink(missing_ok=True)
            os.close(fd)
        self.addCleanup(end)
        return fd, path, mine

    def test_a_run_queued_before_the_turn_moves_forward_and_back_and_the_list_marks_it(self) -> None:
        running = self.enqueue("b")
        run_queue._wait_turn(running[0], running[2], lambda _: self.fail("the first run waits for nothing"))
        other, mine = self.enqueue("b"), self.enqueue("a")
        read = lambda: json.loads(mine[1].read_text())["priority"]  # noqa: E731
        seen, marked = [], []

        def sleep(_: float) -> None:
            seen.append(read())
            waiting = [line for line in run_queue.status() if line.startswith("waiting")]
            marked.append([" merge-turn " in line for line in waiting])
            if len(seen) == 1:
                self.quiet(merge_turn.take, "a")
            elif len(seen) == 2:
                self.quiet(merge_turn.give_back, "a")
            elif len(seen) == 3:
                self.quiet(merge_turn.take, "a")
            elif len(seen) == 4:  # the place gets free: the run of the turn starts, not the one queued before it
                running[1].unlink()
            else:
                self.fail("the holder's run did not take the free place")
        run_queue._wait_turn(mine[0], mine[2], sleep)
        first = run_queue.NORMAL - run_queue.TURN_STEP
        self.assertEqual(seen, [run_queue.NORMAL, first, run_queue.NORMAL, first])
        self.assertEqual(marked, [[False, False], [True, False], [False, False], [True, False]])
        self.assertIsNone(json.loads(other[1].read_text())["startedAt"])
        self.assertTrue(any(line.startswith("running") and " merge-turn " in line for line in run_queue.status()))

    def test_a_lost_turn_makes_its_runs_ordinary(self) -> None:
        self.quiet(merge_turn.take, "a")
        self.assertEqual(run_queue.turn_holder(), self.lanes["a"])
        with run_queue._QueueLock():
            state = merge_turn._load()
            state["holder"]["seen"] = time.time() - merge_turn.SILENT_SECONDS - 1.0
            state["holder"]["looked"] = time.time()
            merge_turn._save(state)
        self.quiet(merge_turn.take, "b")
        self.assertEqual(run_queue.turn_holder(), self.lanes["b"])

    def test_a_turn_file_nobody_can_read_holds_no_turn(self) -> None:
        self.assertIsNone(run_queue.turn_holder())
        run_queue._open_folder()
        for text in ("", "[]", "{}", '{"schema": "other", "holder": {"checkout": "/x"}}',
                     '{"schema": "arcanum-merge-turn-v1", "holder": {"checkout": 3}}', '{"schema": "arcanum-merge-turn-v1", "holder": null}'):
            merge_turn.path().write_text(text)
            self.assertIsNone(run_queue.turn_holder(), text)
        merge_turn.path().write_bytes(b"\xff\xfe")
        self.assertIsNone(run_queue.turn_holder())

    def test_a_solo_run_keeps_its_place_in_the_playing_shape(self) -> None:
        self.quiet(merge_turn.take, "a")
        fd, path, mine = self.enqueue("a", "solo")
        playing = {"schema": run_queue.SCHEMA, "seq": 0, "kind": "window", "priority": run_queue.FRONT, "startedAt": 1.0,
                   "playing": True, "until": time.time() + 600.0}
        real, on = run_queue.tickets, [True]
        shapes = []

        def sleep(_: float) -> None:
            shapes.append(json.loads(path.read_text()))
            on[0] = False
        with patch.object(run_queue, "tickets", lambda *a, **k: [*([(path, playing)] if on[0] else []), *real(*a, **k)]):
            run_queue._wait_turn(fd, mine, sleep)
        first = run_queue.NORMAL - run_queue.TURN_STEP
        self.assertEqual([(item["kind"], item["lane"], item["priority"]) for item in shapes], [("window", run_queue.SHORT, first)])
        ended = json.loads(path.read_text())
        self.assertEqual((ended["kind"], ended["lane"], ended["priority"]), ("export", run_queue.SOLO, first))


if __name__ == "__main__":
    unittest.main()
