"""ARC-DEV-033: the launch queue runs Godot runs one at a time in arrival order, quiets the Mac for an export and frees
the place of a run that crashed, was killed or ran out of time."""
from __future__ import annotations

import fcntl
import json
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest.mock import patch

from tools.local_dev import run_queue, sleep_state
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

REPO = Path(__file__).resolve().parents[2]
ARCANUM = REPO / "arcanum"
# ARC-DEV-3701: a wrapper process of a solo run reads a synthetic memory state, never the machine's
SYNTHETIC_MEMORY = ("import runpy, sys; sys.path.insert(0, sys.argv.pop(1)); from tools.local_dev import memory_state; "
                    "memory_state.MEMORY_PRESSURE_COMMAND = ('/bin/echo', 'System-wide memory free percentage: 72%'); "
                    "memory_state.PRESSURE_LEVEL_COMMAND = ('/bin/echo', '1'); "
                    "sys.argv.pop(0); runpy.run_path(sys.argv[0], run_name='__main__')")
# ARC-DEV-1633: a wrapper process whose own run limit is gated, so a test never races the limit against a process start
GATED_LIMIT = ("import os, runpy, sys, time; sys.path.insert(0, sys.argv.pop(1)); from tools.local_dev import run_queue; "
               "gate = sys.argv.pop(1); supervise = run_queue._supervise\n"
               "def gated(child, *args, **options):\n"
               "    while not os.path.exists(gate) and child.poll() is None: time.sleep(0.02)\n"
               "    return supervise(child, *args, **options)\n"
               "run_queue._supervise = gated; sys.argv.pop(0); runpy.run_path(sys.argv[0], run_name='__main__')")
# ARC-DEV-3783: a wrapper process in which CPython's pause of an interrupted `Popen.wait` lasts for ever, so a wrapper
# that waited for its command that way would never get to its stop
LONG_INTERRUPT_PAUSE = ("import runpy, subprocess, sys; sys.path.insert(0, sys.argv.pop(1)); init = subprocess.Popen.__init__\n"
                        "def patched(self, *args, **options):\n"
                        "    init(self, *args, **options); self._sigint_wait_secs = 600\n"
                        "subprocess.Popen.__init__ = patched; sys.argv.pop(0); runpy.run_path(sys.argv[0], run_name='__main__')")
# ARC-DEV-3824: a wrapper process that gets SIGTERM, once, as soon as a flock of the queue lock with its first argument
# returns while the run's own handler is installed
SIGNAL_IN_QUEUE_LOCK = ("import fcntl, os, runpy, signal, sys; sys.path.insert(0, sys.argv.pop(1)); real = fcntl.flock\n"
                        "fired = []\n"
                        "def patched(fd, operation):\n"
                        "    real(fd, operation)\n"
                        "    lock = os.path.join(os.environ['ARCANUM_LOCAL_HOME'], 'run-queue', 'queue.lock')\n"
                        "    if (not fired and operation == fcntl.LOCK_EX and os.fstat(fd).st_ino == os.stat(lock).st_ino\n"
                        "            and getattr(signal.getsignal(signal.SIGTERM), '__name__', '') == 'stop'):\n"
                        "        fired.append(fd); signal.raise_signal(signal.SIGTERM)\n"
                        "fcntl.flock = patched; sys.argv.pop(0); runpy.run_path(sys.argv[0], run_name='__main__')")


def ticket(seq: int, kind: str, started: bool = False, priority: int = run_queue.NORMAL, at: float | None = None,
           estimate: float | None = None, cwd: str | None = None, lane: str | None = None) -> dict:
    """A ticket; `at` is its arrival time (default: its number, so equal estimates keep the arrival order)."""
    result = {"seq": seq, "kind": kind, "startedAt": 1.0 if started else None, "priority": priority,
              "enqueuedAt": float(seq) if at is None else at}
    if estimate is not None:
        result["estimateSeconds"] = estimate
    if cwd is not None:
        result["cwd"] = cwd  # a ticket of the tests has no `.git` above its folder: the checkout is the folder
    if lane is not None:
        result["lane"] = lane  # none: a ticket of a wrapper from before ARC-DEV-400, which runs alone
    return result


def solo_ticket(seq: int, started: bool = False, **fields) -> dict:
    """A solo ticket as tickets() reads it (ARC-DEV-3443)."""
    return {**ticket(seq, "export", started=started, lane=run_queue.SOLO, **fields), "solo": True}


class AdmissionRuleTests(unittest.TestCase):
    def setUp(self) -> None:  # ARC-DEV-1353: a settings file of the owner's real queue folder must not reach the test
        self.temp = tempfile.TemporaryDirectory()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        self.env.start()
        os.environ.pop(run_queue.LANES_ENV, None)

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def test_godot_kinds_share_one_slot_in_arrival_order(self) -> None:
        live = [ticket(1, "headless", started=True), ticket(2, "window"), ticket(3, "export")]
        self.assertEqual(run_queue.blocker(live[1], live)["seq"], 1)
        self.assertEqual(run_queue.blocker(live[2], live)["seq"], 1)
        self.assertIsNone(run_queue.blocker(live[1], live[1:]))
        self.assertEqual(run_queue.blocker(live[2], live[1:])["seq"], 2)

    # ARC-DEV-2272: the owner-is-playing mode
    def playing_ticket(self, until: float | None = None) -> dict:
        return {**ticket(0, "window", started=True, priority=run_queue.FRONT, lane=run_queue.SINGLE), "playing": True,
                "since": time.time(), "until": until}

    def test_playing_holds_ordinary_window_runs_only(self) -> None:
        playing = self.playing_ticket()
        window, headless, export = ticket(5, "window"), ticket(6, "headless"), ticket(7, "export")
        for item in (ticket(8, "dotnet"), ticket(9, "quick")):
            self.assertIsNone(run_queue.blocker(item, [playing, item]), item["kind"])
        self.assertIs(run_queue.blocker(window, [playing, window]), playing)
        self.assertIsNone(run_queue.blocker(headless, [playing, headless]))  # a run with no window goes on
        self.assertIsNone(run_queue.blocker(export, [playing, export]))
        self.assertIsNone(run_queue.blocker(window, [window]))  # no mode: unchanged
        owner = ticket(4, "window", priority=run_queue.FRONT)  # ./arcanum area|world|map and package
        self.assertIsNone(run_queue.blocker(owner, [playing, owner]))
        low = ticket(3, "window", priority=run_queue.LOW)  # main-smoke
        self.assertIs(run_queue.blocker(low, [playing, low]), playing)

    def test_a_window_run_the_mode_holds_does_not_block_the_runs_behind_it(self) -> None:
        playing = self.playing_ticket()
        live = [playing, ticket(5, "window", at=1.0), ticket(6, "headless", at=2.0), ticket(7, "window", at=3.0)]
        self.assertIsNone(run_queue.blocker(live[2], live))  # the held window ahead of it fills no Godot place
        self.assertIs(run_queue.blocker(live[3], live), playing)

    def test_the_mode_does_not_count_as_a_running_godot_run(self) -> None:
        playing = self.playing_ticket()
        self.assertEqual(run_queue._peers([playing, ticket(5, "window")], 5), 0)  # no peer for the lane accounting or the load guard
        self.assertIn("owner playing", run_queue._describe(playing))
        self.assertIn("--not-playing", run_queue._describe(playing))

    def test_an_expired_mode_holds_nothing(self) -> None:
        window = ticket(5, "window")
        gone = self.playing_ticket(until=time.time() - 1)  # its holder takes a few seconds more to end
        self.assertIsNone(run_queue.blocker(window, [gone, window]))
        self.assertIsNotNone(run_queue.blocker(window, [self.playing_ticket(until=time.time() + 3600), window]))

    def test_the_playing_ticket_reads_as_a_running_exclusive_godot_run_to_a_wrapper_of_before_the_mode(self) -> None:
        # the contract that binds the wrappers of other checkouts: a readable ticket of this schema, started, a Godot kind,
        # in the exclusive single lane; those wrappers do not know the flag, so every Godot run waits behind it
        playing = self.playing_ticket()
        self.assertIn(playing["kind"], run_queue.GODOT_KINDS)
        self.assertEqual(run_queue.lane_of(playing), run_queue.SINGLE)
        self.assertIn(run_queue.SINGLE, run_queue.EXCLUSIVE_LANES)
        self.assertTrue(playing["startedAt"])

    def test_the_mode_still_holds_the_windows_ahead_of_an_export_when_dotnet_runs_check_the_drain(self) -> None:
        playing = self.playing_ticket()
        base = [ticket(1, "dotnet", started=True), ticket(3, "export", at=2.0), ticket(4, "dotnet", at=3.0)]
        without = [item for item in base]
        self.assertEqual(run_queue.blocker(base[2], without)["seq"], 3)  # the export is draining: the dotnet run waits for it
        held = [playing, *base, ticket(2, "window", at=1.0)]  # a window the mode holds, ahead of the export
        self.assertEqual(run_queue.blocker(held[3], held)["seq"], 3)  # it does not hide the drain
        self.assertEqual(run_queue.blocker(held[-1], held)["seq"], 0)

    def test_playing_text_names_the_time_and_the_end(self) -> None:
        now = 1_000_000.0
        self.assertEqual(run_queue.playing_text({"since": now - 90, "until": now + 7500}, now), "for 1m30s, ends in 2h05m")
        self.assertEqual(run_queue.playing_text({"since": now - 5, "until": None}, now), "for 0m05s, no time limit")

    def test_dotnet_runs_alongside_godot_and_each_other(self) -> None:
        live = [ticket(1, "window", started=True), ticket(2, "dotnet", started=True), ticket(3, "dotnet")]
        self.assertIsNone(run_queue.blocker(live[2], live))

    def test_dotnet_runs_fill_the_dotnet_places_in_arrival_order(self) -> None:
        # ARC-DEV-300: DOTNET_SLOTS places; a Godot run never counts against them.
        live = [ticket(1, "dotnet", started=True), ticket(2, "window", started=True), ticket(3, "dotnet", started=True),
                ticket(4, "dotnet"), ticket(5, "dotnet")]
        self.assertEqual(run_queue.DOTNET_SLOTS, 2)
        self.assertEqual(run_queue.blocker(live[3], live)["seq"], 1)  # the oldest running run frees the first place
        self.assertEqual(run_queue.blocker(live[4], live)["seq"], 3)
        self.assertIsNone(run_queue.blocker(live[3], [live[1], live[2], live[3]]))  # seq 1 ended: a place is free
        self.assertEqual(run_queue.blocker(live[4], [live[1], live[2], live[3], live[4]])["seq"], 3)

    def test_an_export_waits_for_running_dotnet_and_blocks_new_dotnet_only_once_it_is_next(self) -> None:
        live = [ticket(1, "dotnet", started=True), ticket(2, "export"), ticket(3, "dotnet")]
        self.assertEqual(run_queue.blocker(live[1], live)["seq"], 1)
        self.assertEqual(run_queue.blocker(live[2], live)["seq"], 2)
        waiting = [ticket(1, "window", started=True), ticket(2, "export"), ticket(3, "dotnet")]
        self.assertIsNone(run_queue.blocker(waiting[2], waiting))  # the export still waits for the Godot slot
        running = [ticket(2, "export", started=True), ticket(3, "dotnet")]
        self.assertEqual(run_queue.blocker(running[1], running)["seq"], 2)

    def test_the_owners_launch_goes_first_but_after_the_running_one(self) -> None:
        live = [ticket(1, "window", started=True), ticket(2, "window"), ticket(3, "window", priority=run_queue.FRONT)]
        self.assertEqual(run_queue.blocker(live[2], live)["seq"], 1)
        self.assertEqual(run_queue.blocker(live[1], live[1:])["seq"], 3)


def lane_ticket(seq: int, kind: str = "window", lane: str | None = None, started: bool = False, estimate: float = 20.0,
                cwd: str | None = None, at: float | None = None) -> dict:
    """A ticket of a wrapper with lanes; the lane defaults to what its length gives."""
    return ticket(seq, kind, started=started, estimate=estimate, cwd=cwd or f"/work/{seq}", at=at,
                  lane=lane or run_queue.lane_for(kind, estimate, 2))


class LaneTests(unittest.TestCase):
    """ARC-DEV-400: the Godot slot as one heavy lane and two short lanes; an export, a rollback run and a run of an old
    wrapper run alone; two runs of one checkout never run at once."""

    def setUp(self) -> None:  # ARC-DEV-1353: a settings file of the owner's real queue folder must not reach the test
        self.temp = tempfile.TemporaryDirectory()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        self.env.start()
        os.environ.pop(run_queue.LANES_ENV, None)

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def waits_for(self, live: list[dict], seq: int) -> int | None:
        mine = next(item for item in live if item["seq"] == seq)
        found = run_queue.blocker(mine, live)
        return None if found is None else found["seq"]

    def test_a_run_takes_the_lane_its_declared_length_gives(self) -> None:
        self.assertEqual(run_queue.lane_for("window", 20.0, 2), "short")
        self.assertEqual(run_queue.lane_for("window", run_queue.HEAVY_SECONDS, 2), "short")
        self.assertEqual(run_queue.lane_for("headless", run_queue.HEAVY_SECONDS + 1, 2), "heavy")
        self.assertEqual(run_queue.lane_for("export", 5.0, 2), "export")
        self.assertEqual(run_queue.lane_for("window", 20.0, 0), "single")
        self.assertEqual(run_queue.lane_for("export", 5.0, 0), "export")
        self.assertIsNone(run_queue.lane_for("dotnet", 20.0, 2))
        self.assertIsNone(run_queue.lane_for("quick", 20.0, 2))

    def test_the_rollback_variable_sets_the_number_of_short_lanes(self) -> None:
        for value, lanes in ((None, 2), ("", 2), ("2", 2), ("3", 3), ("0", 0), ("off", 0), (" OFF ", 0), ("9", 0), ("-1", 0),
                             ("two", 0)):
            environment = {} if value is None else {run_queue.LANES_ENV: value}
            with patch.object(run_queue, "_LANE_NOTE", [True]):  # the note is printed once: not in the test output
                self.assertEqual(run_queue.short_lanes(environment), lanes, value)

    def test_a_heavy_run_and_two_short_runs_run_side_by_side_and_the_next_of_each_lane_waits(self) -> None:
        live = [lane_ticket(1, estimate=200.0, started=True), lane_ticket(2, started=True), lane_ticket(3, started=True),
                lane_ticket(4, estimate=300.0), lane_ticket(5), lane_ticket(6)]
        self.assertEqual(self.waits_for(live, 4), 1)  # one heavy lane
        self.assertEqual(self.waits_for(live, 5), 2)  # the oldest running short run frees the first short place
        self.assertEqual(self.waits_for(live, 6), 3)
        self.assertIsNone(self.waits_for(live[:3], 2))
        self.assertIsNone(self.waits_for([lane_ticket(1, estimate=200.0, started=True), lane_ticket(2)], 2))
        self.assertIsNone(self.waits_for([lane_ticket(1, started=True), lane_ticket(2, estimate=200.0)], 2))

    def test_a_short_run_does_not_wait_for_the_heavy_lane_nor_the_reverse(self) -> None:
        heavy = [lane_ticket(1, estimate=500.0, started=True), lane_ticket(2, estimate=500.0), lane_ticket(3)]
        self.assertEqual(self.waits_for(heavy, 2), 1)
        self.assertIsNone(self.waits_for(heavy, 3))

    def test_the_short_places_follow_the_number_of_lanes(self) -> None:
        live = [lane_ticket(1, started=True), lane_ticket(2, started=True), lane_ticket(4)]
        self.assertEqual(self.waits_for(live, 4), 1)  # two short places, both taken
        with patch.dict(os.environ, {run_queue.LANES_ENV: "3"}):
            self.assertIsNone(self.waits_for(live, 4))  # a third place is free
            full = [lane_ticket(1, started=True), lane_ticket(2, started=True), lane_ticket(3, started=True), lane_ticket(4)]
            self.assertEqual(self.waits_for(full, 4), 1)

    def test_two_runs_of_one_checkout_never_run_at_once_in_any_lane(self) -> None:
        live = [lane_ticket(1, estimate=200.0, started=True, cwd="/work/a"), lane_ticket(2, cwd="/work/a"),
                lane_ticket(3, cwd="/work/b")]
        self.assertEqual(self.waits_for(live, 2), 1)
        self.assertIsNone(self.waits_for(live, 3))

    def test_a_run_held_back_by_its_checkout_fills_no_place_of_another_checkouts_run(self) -> None:
        # a (short, running) and b (short, running) hold both short places; c waits for the place of a
        live = [lane_ticket(1, started=True, cwd="/work/a"), lane_ticket(2, started=True, cwd="/work/b"),
                lane_ticket(3, estimate=200.0, started=True, cwd="/work/c"), lane_ticket(4, cwd="/work/c"),
                lane_ticket(5, cwd="/work/d")]
        self.assertEqual(self.waits_for(live, 4), 3)  # its own checkout's heavy run, whatever the places
        # d: the short places are full (a, b); c's second run (4) waits for c's heavy run and fills none, so d is next after a
        self.assertEqual(self.waits_for(live, 5), 1)
        free = [lane_ticket(1, started=True, cwd="/work/a"), lane_ticket(3, estimate=200.0, started=True, cwd="/work/c"),
                lane_ticket(4, cwd="/work/c"), lane_ticket(5, cwd="/work/d")]
        self.assertIsNone(self.waits_for(free, 5))  # one short place is free and 4, held by c, does not take it

    def test_an_export_runs_alone_and_waits_for_every_lane(self) -> None:
        live = [lane_ticket(1, estimate=200.0, started=True), lane_ticket(2, started=True), lane_ticket(3, "export"),
                lane_ticket(4, at=100000.0), lane_ticket(5, estimate=200.0, at=100000.0)]
        self.assertEqual(self.waits_for(live, 3), 1)
        self.assertEqual(self.waits_for(live, 4), 3)  # a run that arrives well after an export waits for it
        self.assertEqual(self.waits_for(live, 5), 3)
        self.assertIsNone(self.waits_for([lane_ticket(3, "export")], 3))
        running = [lane_ticket(3, "export", started=True), lane_ticket(4)]
        self.assertEqual(self.waits_for(running, 4), 3)
        two = [lane_ticket(2, started=True), lane_ticket(3, "export", started=True)]
        self.assertEqual(run_queue.blocker(two[1], two)["seq"], 2)  # (never admitted together; the rule is symmetric)

    def test_a_front_export_waits_only_for_the_runs_that_hold_a_place(self) -> None:
        # ARC-DEV-400: `./arcanum package` queues its export at the front, so no smoke that arrives before it passes it
        export = lane_ticket(9, "export", at=500.0, estimate=300.0)
        export["priority"] = run_queue.FRONT
        live = [lane_ticket(1, started=True, at=1.0), lane_ticket(2, estimate=5.0, at=490.0, lane="short"),
                lane_ticket(3, estimate=5.0, at=495.0, lane="short"), export]
        self.assertEqual(run_queue.blocker(export, live)["seq"], 1)  # only the running run
        self.assertEqual(run_queue.blocker(live[1], live)["seq"], 9)  # a smoke queued earlier now waits for it
        self.assertIsNone(run_queue.blocker(export, [export]))
        self.assertIsNone(run_queue.blocker(export, [lane_ticket(1, kind="dotnet", started=True), export][1:]))

    def test_an_export_waits_for_the_runs_ahead_of_it_and_for_running_side_runs(self) -> None:
        live = [lane_ticket(1, estimate=5.0), lane_ticket(2, "export", estimate=5.0), lane_ticket(3, "dotnet", started=True)]
        self.assertIsNone(self.waits_for(live[:1], 1))
        self.assertEqual(self.waits_for(live, 2), 1)
        self.assertEqual(self.waits_for([live[1], live[2]], 2), 3)

    def test_a_rollback_run_and_a_run_of_an_old_wrapper_run_alone(self) -> None:
        for alone in (lane_ticket(1, lane="single", started=True), ticket(1, "window", started=True)):
            live = [alone, lane_ticket(2, cwd="/work/2")]
            self.assertEqual(self.waits_for(live, 2), 1)
        live = [lane_ticket(1, started=True), lane_ticket(2, lane="single", cwd="/work/2")]
        self.assertEqual(self.waits_for(live, 2), 1)
        live = [lane_ticket(1, lane="single", started=True), lane_ticket(2, lane="single", cwd="/work/2")]
        self.assertEqual(self.waits_for(live, 2), 1)

    def test_a_quick_run_of_the_same_checkout_still_goes_before_a_later_lane_run(self) -> None:
        live = [ticket(1, "quick", started=True, cwd="/work/a"), lane_ticket(2, cwd="/work/a"), lane_ticket(3, cwd="/work/b")]
        self.assertEqual(self.waits_for(live, 2), 1)
        self.assertIsNone(self.waits_for(live, 3))

    def test_the_queue_never_stalls_whatever_arrives(self) -> None:
        # a model of the queue: random runs in every kind and lane arrive; whenever nothing runs, some waiter may start
        import random
        for seed in range(60):
            rng = random.Random(seed)
            live, seq = [], 0
            for step in range(120):
                if rng.random() < 0.55 and len([item for item in live if not item.get("startedAt")]) < 10:
                    seq += 1
                    kind = rng.choice(["window", "window", "headless", "export", "quick", "dotnet", "solo"])
                    estimate = rng.choice([5.0, 20.0, 60.0, 120.0, 600.0])
                    lane = None if rng.random() < 0.1 and kind != "quick" else run_queue.lane_for(kind, estimate, rng.choice([2, 2, 0]))
                    item = ticket(seq, kind, estimate=estimate, cwd=f"/work/{rng.randint(1, 3)}", lane=lane,
                                  at=float(step) + rng.random())
                    if kind == "solo":
                        item.update({"kind": "export", "solo": True, "lane": run_queue.SOLO})
                    live.append(item)
                waiting = [item for item in live if not item.get("startedAt")]
                startable = [item for item in waiting if run_queue.blocker(item, live) is None]
                if waiting and not any(item.get("startedAt") for item in live):
                    self.assertTrue(startable, f"seed {seed} step {step}: nothing can start")
                for item in startable[:rng.randint(0, len(startable))]:
                    if run_queue.blocker(item, live) is None:  # admitted one at a time, as under the queue lock
                        item["startedAt"] = 1.0
                running = [item for item in live if item.get("startedAt")]
                for item in rng.sample(running, rng.randint(0, len(running))):
                    live.remove(item)
            if any(item.get("startedAt") and item.get("solo") for item in live):
                self.assertEqual(sum(1 for item in live if item.get("startedAt")), 1, f"seed {seed}: a solo run is not alone")
            running = [item for item in live if item.get("startedAt") and item["kind"] in run_queue.GODOT_KINDS]
            for name, cap in (("heavy", 1), ("short", 2)):
                self.assertLessEqual(sum(1 for item in running if run_queue.lane_of(item) == name and item.get("lane") != "single"), cap)
            checkouts = [run_queue.checkout_of(item) for item in running]
            self.assertEqual(len(checkouts), len(set(checkouts)), f"seed {seed}: two runs of one checkout")
            for first in live:  # the admitted set holds the rules: at most one heavy, the short places, exports and old runs alone
                if first.get("startedAt") and run_queue.lane_of(first) in run_queue.EXCLUSIVE_LANES and first["kind"] in run_queue.GODOT_KINDS:
                    others = [item for item in live if item.get("startedAt") and item is not first and item["kind"] in run_queue.GODOT_KINDS]
                    self.assertEqual(others, [], f"seed {seed}: {first} runs beside {others}")


class SoloKindTests(unittest.TestCase):
    """ARC-DEV-3443: a `solo` run (a frame-time measurement) runs alone: no Godot and no dotnet run beside it."""

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        self.env.start()
        os.environ.pop(run_queue.LANES_ENV, None)

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def test_it_has_its_own_lane_limit_and_estimate(self) -> None:
        self.assertIn("solo", run_queue.KINDS)
        self.assertEqual(run_queue.DEFAULT_TIMEOUT_MINUTES["solo"], 60.0)
        self.assertEqual(run_queue.DEFAULT_ESTIMATE_SECONDS["solo"], 180.0)
        for lanes in (0, 2):
            self.assertEqual(run_queue.lane_for("solo", 5.0, lanes), run_queue.SOLO)
        self.assertEqual(run_queue.lane_of(solo_ticket(1)), run_queue.SOLO)
        self.assertEqual(run_queue.lane_of_entry({"kind": "solo", "lane": "solo"}), run_queue.SOLO)
        self.assertEqual(run_queue.kind_of(solo_ticket(1)), "solo")
        self.assertIn("#1 solo ", run_queue._describe(solo_ticket(1)))

    def test_it_waits_for_every_running_run(self) -> None:
        for kind in ("window", "headless", "export", "dotnet", "quick"):
            running = ticket(1, kind, started=True, cwd="/work/a", lane=run_queue.lane_for(kind, 20.0, 2))
            mine = solo_ticket(2, cwd="/work/b")
            self.assertIs(run_queue.blocker(mine, [running, mine]), running, kind)

    def test_nothing_starts_beside_it(self) -> None:
        running = solo_ticket(1, started=True, cwd="/work/a")
        for kind in run_queue.KINDS:
            other = (solo_ticket(2, cwd="/work/b") if kind == "solo" else
                     ticket(2, kind, cwd="/work/b", lane=run_queue.lane_for(kind, 20.0, 2)))
            self.assertIs(run_queue.blocker(other, [running, other]), running, kind)

    def test_once_it_is_next_new_dotnet_and_quick_runs_wait_for_it(self) -> None:
        older = ticket(1, "dotnet", started=True)
        mine = solo_ticket(2)
        for kind in ("dotnet", "quick"):
            newer = ticket(3, kind)
            self.assertIs(run_queue.blocker(newer, [older, mine, newer]), mine, kind)

    def test_the_playing_mode_holds_it_and_the_runs_behind_it_go_on(self) -> None:
        playing = {**ticket(0, "window", started=True, priority=run_queue.FRONT, lane=run_queue.SINGLE), "playing": True,
                   "since": time.time(), "until": None}
        mine = solo_ticket(1)
        self.assertIs(run_queue.blocker(mine, [playing, mine]), playing)
        for kind in ("headless", "dotnet", "quick"):
            behind = ticket(2, kind, at=100000.0, lane=run_queue.lane_for(kind, 20.0, 2))
            self.assertIsNone(run_queue.blocker(behind, [playing, mine, behind]), kind)

    def test_as_published_it_reads_as_an_exclusive_run_to_a_wrapper_without_the_kind(self) -> None:
        # the contract with the wrappers of other checkouts, which ignore "solo": a waiting or running ticket is an export,
        # and while the owner plays a short window run, the one kind they hold then
        fd, path, mine = run_queue._enqueue("solo", "m", ["true"], run_queue.NORMAL, 60.0, 180.0)
        try:
            published = json.loads(path.read_text())
            self.assertEqual((published["kind"], published["solo"]), ("export", True))
            old = {key: value for key, value in published.items() if key != "solo"}
            self.assertEqual(run_queue.lane_of(old), run_queue.EXPORT)
            # held, and read by a wrapper that cannot see the mode: it takes one short place, not the whole slot
            held = {**old, "kind": "window", "lane": run_queue.SHORT, "cwd": "/work/a", "checkout": "/work/a"}
            behind = ticket(held["seq"] + 1, "headless", at=held["enqueuedAt"] + 100000.0, cwd="/work/b",
                            lane=run_queue.SHORT)
            self.assertIsNone(run_queue.blocker(behind, [held, behind]))
            self.assertEqual(mine["kind"], "export")
        finally:
            path.unlink()
            os.close(fd)

    def test_a_rewrite_never_shrinks_the_ticket_file(self) -> None:
        # ARC-DEV-3449: a lock-free reader (the menu-bar app) must never see a cut or short file
        fd, path, mine = run_queue._enqueue("solo", "m", ["true"], run_queue.NORMAL, 60.0, 180.0)
        try:
            before = path.stat().st_size
            run_queue._write(fd, {**mine, "kind": "window", "lane": run_queue.SHORT})
            self.assertGreaterEqual(path.stat().st_size, before)
            self.assertEqual(json.loads(path.read_text())["lane"], run_queue.SHORT)
            run_queue._write(fd, mine)
            self.assertGreaterEqual(path.stat().st_size, before)
            self.assertEqual(json.loads(path.read_text())["kind"], "export")
        finally:
            path.unlink()
            os.close(fd)

    def test_it_covers_every_nested_run(self) -> None:
        fd, path, mine = run_queue._enqueue("solo", "m", ["true"], run_queue.NORMAL, 60.0, 180.0)
        try:
            mine["startedAt"] = time.time()
            run_queue._write(fd, mine)
            with patch.dict(os.environ, {run_queue.TICKET_ENV: str(mine["seq"])}):
                for kind in run_queue.KINDS:
                    self.assertTrue(run_queue.nested(kind), kind)
        finally:
            path.unlink()
            os.close(fd)


class LaneAccountingTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        self.env.start()

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def entry(self, seq: int, exit_code: int, lane: str | None = "short", peers: int | None = 0, **fields) -> dict:
        result = {"seq": seq, "kind": "window", "label": f"run {seq}", "cwd": "/work/a", "estimateSeconds": 20.0,
                  "enqueuedAt": 1000.0 + seq, "startedAt": 1001.0 + seq, "endedAt": 1010.0 + seq, "exit": exit_code}
        if lane is not None:
            result["lane"] = lane
        if peers is not None:
            result.update({"peersStart": peers, "peersEnd": peers, "loadStart": 12.5, "loadEnd": 37.0})
        result.update(fields)
        return result

    def test_a_stop_is_not_red_and_every_other_non_zero_exit_is(self) -> None:
        self.assertFalse(run_queue.is_red(0))
        for stopped in (129, 130, 143):
            self.assertFalse(run_queue.is_red(stopped), stopped)
        for red in (1, 3, 124, 125, 139, 245):
            self.assertTrue(run_queue.is_red(red), red)
        self.assertFalse(run_queue.is_red(None))
        self.assertFalse(run_queue.is_red(True))

    def test_an_entry_from_before_the_lanes_goes_to_the_lane_its_length_would_take(self) -> None:
        old = {"kind": "window", "estimateSeconds": 540.0}
        self.assertEqual(run_queue.lane_of_entry(old), "heavy")
        self.assertEqual(run_queue.lane_of_entry({"kind": "headless", "estimateSeconds": 30.0}), "short")
        self.assertEqual(run_queue.lane_of_entry({"kind": "export"}), "export")
        self.assertEqual(run_queue.lane_of_entry({"kind": "window", "lane": "single"}), "single")

    def test_the_accounting_counts_red_runs_alone_and_beside_others(self) -> None:
        entries = [self.entry(1, 0), self.entry(2, 1), self.entry(3, 0, peers=2), self.entry(4, 1, peers=1),
                   self.entry(5, 1, peers=1), self.entry(6, 0, lane="heavy", peers=None), self.entry(7, 130),
                   self.entry(8, 1, peers=0, startedAt=None)]
        entries += [self.entry(20, 1, lane=None, kind="dotnet"), self.entry(21, 1, lane="quick", kind="quick")]
        lanes = run_queue.lane_accounting(entries)
        self.assertEqual(sorted(lanes), ["heavy", "short"])  # dotnet and quick runs have no lane
        self.assertEqual((lanes["short"]["runs"], lanes["short"]["red"], lanes["short"]["stopped"]), (6, 3, 1))
        self.assertEqual((lanes["short"]["alone"], lanes["short"]["beside"]), ([3, 1], [3, 2]))
        self.assertEqual(lanes["heavy"]["unknown"], [1, 0])

    def test_the_report_lists_the_lanes_and_the_latest_red_runs_with_their_conditions(self) -> None:
        self.assertEqual(run_queue.lane_report(), ["no finished runs yet"])
        folder = run_queue._open_folder()
        (folder / "history.jsonl").write_text("\n".join(json.dumps(item) for item in [
            self.entry(1, 0), self.entry(2, 1, peers=2)]) + "\nnot json\n" + json.dumps(self.entry(3, 0, lane="heavy", peers=0)) + "\n")
        lines = run_queue.lane_report()
        text = "\n".join(lines)
        self.assertIn("lanes over the last 3 Godot runs", lines[0])
        self.assertRegex(lines[2], r"^heavy +1 +0 +0.0%")
        self.assertRegex(lines[3], r"^short +2 +1 +50.0%")
        self.assertIn("red ", text)
        self.assertIn("#2 short exit=1 peers 2/2 load 12.5/37", text)
        self.assertEqual(len(run_queue.lane_report(history=1)), 3)  # the last run only: one lane, no red run

    def test_a_finished_run_records_its_lane_peers_and_load(self) -> None:
        with patch.dict(os.environ, {run_queue.SHUTDOWN_ENV: "0"}):
            os.environ.pop(run_queue.TICKET_ENV, None)
            self.assertEqual(run_queue.run("window", [sys.executable, "-c", "pass"], estimate=500.0), 0)
            self.assertEqual(run_queue.run("window", [sys.executable, "-c", "raise SystemExit(3)"], estimate=20.0), 3)
            self.assertEqual(run_queue.run("dotnet", [sys.executable, "-c", "pass"]), 0)
        entries = [json.loads(line) for line in (run_queue.folder() / "history.jsonl").read_text().splitlines()]
        self.assertEqual([item["lane"] for item in entries[:2]], ["heavy", "short"])
        self.assertEqual([item["peersStart"] for item in entries[:2]], [0, 0])
        self.assertEqual([item["peersEnd"] for item in entries[:2]], [0, 0])
        self.assertIn("loadStart", entries[0])
        self.assertNotIn("lane", entries[2])  # a dotnet run has none


class OwnerCapTests(unittest.TestCase):
    """ARC-DEV-1353: the owner's caps live in the queue folder, so one setting caps the runs of every thread."""

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(Path(self.temp.name) / "home")})
        self.env.start()
        os.environ.pop(run_queue.LANES_ENV, None)

    def tearDown(self) -> None:
        self.env.stop()
        self.temp.cleanup()

    def test_no_file_means_the_default_and_reading_creates_nothing(self) -> None:
        self.assertEqual(run_queue.lanes_setting(), (run_queue.DEFAULT_SHORT_LANES, "default"))
        self.assertIsNone(run_queue.max_load())
        self.assertFalse(run_queue.folder().exists())

    def test_the_file_sets_the_lanes_for_every_wrapper_and_default_removes_it(self) -> None:
        run_queue.write_settings({"shortLanes": 1})
        self.assertEqual(run_queue.lanes_setting(), (1, "settings file"))
        self.assertEqual(run_queue.lane_for("window", 200.0), "heavy")
        run_queue.write_settings({"shortLanes": 0})
        self.assertEqual(run_queue.lane_for("window", 20.0), "single")  # one Godot run at a time
        run_queue.write_settings({"shortLanes": None})
        self.assertEqual(run_queue.lanes_setting(), (run_queue.DEFAULT_SHORT_LANES, "default"))

    def test_the_variable_wins_over_the_file_and_a_given_mapping_never_reads_the_file(self) -> None:
        run_queue.write_settings({"shortLanes": 1})
        with patch.dict(os.environ, {run_queue.LANES_ENV: "3"}):
            self.assertEqual(run_queue.lanes_setting(), (3, "environment"))
        self.assertEqual(run_queue.short_lanes({}), run_queue.DEFAULT_SHORT_LANES)

    def test_an_unreadable_or_out_of_range_file_value_is_ignored(self) -> None:
        for text in ("not json", "[]", '{"shortLanes": 99}', '{"shortLanes": "2"}', '{"shortLanes": true}', '{"maxLoad": -1}',
                     '{"maxLoad": "x"}'):
            (run_queue._open_folder() / run_queue.SETTINGS_FILE).write_text(text)
            self.assertEqual(run_queue.lanes_setting(), (run_queue.DEFAULT_SHORT_LANES, "default"), text)
            self.assertIsNone(run_queue.max_load(), text)

    def test_the_load_guard_holds_a_run_only_while_another_godot_run_runs_and_the_load_is_above_it(self) -> None:
        self.assertIsNone(run_queue.too_loaded(2, 99.0))  # no guard set
        run_queue.write_settings({"maxLoad": 12.0})
        self.assertEqual(run_queue.too_loaded(1, 13.0), 12.0)
        self.assertIsNone(run_queue.too_loaded(1, 12.0))
        self.assertIsNone(run_queue.too_loaded(0, 99.0))  # a lone run always starts
        with patch.object(run_queue, "_load", return_value=None):
            self.assertIsNone(run_queue.too_loaded(1))  # the system gives no load figure: no guard
        with patch.object(run_queue, "_load", return_value=40.0):
            self.assertEqual(run_queue.too_loaded(1), 12.0)  # no figure given: it reads the system's
        run_queue.write_settings({"maxLoad": None})
        self.assertIsNone(run_queue.too_loaded(1, 99.0))
        (run_queue._open_folder() / run_queue.SETTINGS_FILE).write_text('{"maxLoad": 1' + "0" * 400 + "}")
        self.assertIsNone(run_queue.max_load())  # too large for a float: no guard, no crash

    def test_the_status_line_names_the_caps_and_their_source(self) -> None:
        run_queue.write_settings({"shortLanes": 1, "maxLoad": 10})
        self.assertIn("short lanes 1 from settings file", run_queue.settings_line())
        self.assertIn("load guard 10", run_queue.settings_line())

    def test_the_command_sets_and_clears_the_caps(self) -> None:
        environment = {**os.environ}
        def run(*args: str) -> subprocess.CompletedProcess:
            return subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", *args], capture_output=True, text=True,
                                  env=environment, cwd=REPO, timeout=HANG_GUARD_SECONDS)
        done = run("--set-lanes", "1", "--set-max-load", "12")
        self.assertEqual(done.returncode, 0, done.stderr)
        self.assertEqual(json.loads((run_queue.folder() / run_queue.SETTINGS_FILE).read_text()), {"maxLoad": 12.0, "shortLanes": 1})
        self.assertIn("short lanes 1 from settings file", done.stdout)
        self.assertNotEqual(run("--set-lanes", "9").returncode, 0)
        self.assertNotEqual(run("--set-max-load", "0").returncode, 0)
        self.assertNotEqual(run("--set-max-load", "1_0").returncode, 0)
        self.assertNotEqual(run("--set-lanes", "1", "--history", "3").returncode, 0)
        self.assertEqual(run("--set-lanes", "default", "--set-max-load", "off").returncode, 0)
        self.assertEqual(json.loads((run_queue.folder() / run_queue.SETTINGS_FILE).read_text()), {})


class OrderTests(unittest.TestCase):
    """ARC-DEV-390: a short run is not queued behind a long one that arrived a little before it, and no run waits for ever.
    The lists hold waiting tickets only (a running Godot run blocks every waiter, whatever the order)."""

    def test_a_short_run_passes_a_long_run_that_arrived_before_it(self) -> None:
        long_run, short_run = ticket(2, "window", at=100.0, estimate=600.0), ticket(3, "window", at=110.0, estimate=20.0)
        live = [long_run, short_run]
        self.assertEqual(run_queue.blocker(long_run, live)["seq"], 3)  # the long run waits for the short one
        self.assertIsNone(run_queue.blocker(short_run, live))
        self.assertEqual([item["seq"] for item in sorted(live, key=run_queue._key)], [3, 2])
        running = ticket(1, "window", started=True)
        self.assertEqual(run_queue.blocker(short_run, [running, *live])["seq"], 1)

    def test_a_long_run_is_passed_only_by_runs_that_arrive_within_its_delay(self) -> None:
        delay = run_queue.ORDER_WEIGHT * 600.0
        long_run = ticket(2, "window", at=100.0, estimate=600.0)
        in_time = ticket(3, "window", at=100.0 + delay - run_queue.ORDER_WEIGHT * 20.0 - 1, estimate=20.0)
        too_late = ticket(4, "window", at=100.0 + delay + 1, estimate=1.0)
        self.assertEqual(run_queue.blocker(long_run, [long_run, in_time])["seq"], 3)  # arrived in time to pass it
        self.assertEqual(run_queue.blocker(too_late, [long_run, too_late])["seq"], 2)  # too late: the long run is first
        self.assertIsNone(run_queue.blocker(long_run, [long_run, too_late]))

    def test_equal_estimates_keep_the_arrival_order_and_the_owners_launch_still_goes_first(self) -> None:
        first, second = ticket(2, "window", at=5.0, estimate=30.0), ticket(3, "window", at=6.0, estimate=30.0)
        owner = ticket(4, "window", at=900.0, estimate=9000.0, priority=run_queue.FRONT)
        self.assertEqual(run_queue.blocker(second, [first, second])["seq"], 2)
        self.assertIsNone(run_queue.blocker(first, [first, second]))
        self.assertEqual(run_queue.blocker(first, [first, second, owner])["seq"], 4)  # FRONT first however long it is
        self.assertIsNone(run_queue.blocker(owner, [first, second, owner]))

    def test_a_ticket_without_an_estimate_counts_by_its_kinds_default(self) -> None:
        old = {"seq": 9, "kind": "dotnet", "startedAt": None, "enqueuedAt": 10.0}
        self.assertEqual(run_queue.estimate_of(old), run_queue.DEFAULT_ESTIMATE_SECONDS["dotnet"])
        self.assertEqual(run_queue.estimate_of({**old, "estimateSeconds": -3}), run_queue.DEFAULT_ESTIMATE_SECONDS["dotnet"])
        self.assertEqual(run_queue.estimate_of({**old, "estimateSeconds": True}), run_queue.DEFAULT_ESTIMATE_SECONDS["dotnet"])
        self.assertEqual(run_queue.estimate_of({**old, "estimateSeconds": 0}), 0.0)
        self.assertEqual(run_queue._key(old)[1], 10.0 + run_queue.ORDER_WEIGHT * run_queue.DEFAULT_ESTIMATE_SECONDS["dotnet"])


    def test_while_a_ticket_of_an_older_wrapper_waits_everyone_orders_by_number(self) -> None:
        # a wrapper from before ARC-DEV-390 (no estimate) waits for every smaller number: ordering the others by length
        # would let a new run wait for an older-numbered one that waits for it (A passed by B, B behind A for ever)
        a = ticket(4, "window", at=100.0, estimate=600.0)
        b = ticket(6, "window", at=110.0, estimate=20.0)
        old = ticket(5, "window")
        del old["enqueuedAt"]
        self.assertEqual(run_queue.blocker(a, [a, b])["seq"], 6)  # by length alone: b first
        live = [a, old, b]
        self.assertIsNone(run_queue.blocker(a, live))  # with the old ticket waiting: by number, a is first
        self.assertEqual(run_queue.blocker(old, live)["seq"], 4)
        self.assertEqual(run_queue.blocker(b, live)["seq"], 4)  # behind both, the first of them
        self.assertEqual([item["seq"] for _, item in self.sorted(live)], [4, 5, 6])
        running_old = [a, b, {**old, "startedAt": 1.0}]
        self.assertEqual(run_queue.blocker(a, running_old)["seq"], 5)  # a running old ticket blocks, but orders nothing
        self.assertEqual(run_queue.order_of(running_old), run_queue._key)

    def sorted(self, live):
        order = run_queue.order_of(live)
        return [(None, item) for item in sorted(live, key=order)]

    def test_an_estimate_is_capped_and_a_non_finite_one_refused(self) -> None:
        for bad in (float("inf"), float("nan"), -1.0):
            with self.assertRaisesRegex(ValueError, "--estimate"):
                run_queue.run("dotnet", ["true"], estimate=bad)


class QuickKindTests(unittest.TestCase):
    """ARC-DEV-390: a `quick` run (project import, headless self-test) takes a place beside the Godot slot."""

    def test_a_quick_run_does_not_wait_for_the_godot_slot_nor_does_it_hold_it(self) -> None:
        live = [ticket(1, "window", started=True), ticket(2, "window"), ticket(3, "quick")]
        self.assertIsNone(run_queue.blocker(live[2], live))
        running = [ticket(1, "quick", started=True), ticket(2, "window")]
        self.assertIsNone(run_queue.blocker(running[1], running))

    def test_quick_runs_fill_their_own_places_in_arrival_order(self) -> None:
        self.assertEqual(run_queue.QUICK_SLOTS, 2)
        live = [ticket(1, "quick", started=True), ticket(2, "dotnet", started=True), ticket(3, "quick", started=True),
                ticket(4, "quick"), ticket(5, "quick")]
        self.assertEqual(run_queue.blocker(live[3], live)["seq"], 1)  # a dotnet run takes no quick place
        self.assertEqual(run_queue.blocker(live[4], live)["seq"], 3)
        self.assertIsNone(run_queue.blocker(live[3], live[1:]))

    def test_an_export_waits_for_a_running_quick_run_and_a_quick_run_waits_for_a_running_or_draining_export(self) -> None:
        live = [ticket(1, "quick", started=True), ticket(2, "export")]
        self.assertEqual(run_queue.blocker(live[1], live)["seq"], 1)
        running = [ticket(1, "export", started=True), ticket(2, "quick")]
        self.assertEqual(run_queue.blocker(running[1], running)["seq"], 1)
        draining = [ticket(1, "quick", started=True), ticket(2, "export"), ticket(3, "quick")]
        self.assertEqual(run_queue.blocker(draining[2], draining)["seq"], 2)  # the export is next for the slot: no new quick run
        waiting = [ticket(1, "window", started=True), ticket(2, "export"), ticket(3, "quick")]
        self.assertIsNone(run_queue.blocker(waiting[2], waiting))  # the export still waits for the Godot slot

    def test_a_checkouts_project_folder_is_never_imported_or_run_twice_at_once(self) -> None:
        # two sessions in one checkout, an import and a window run (or two imports) of the same project folder: one at a time
        first, second = ticket(1, "quick", started=True, cwd="/a"), ticket(2, "quick", cwd="/a")
        other = ticket(3, "quick", cwd="/b")
        self.assertEqual(run_queue.blocker(second, [first, second, other])["seq"], 1)
        self.assertIsNone(run_queue.blocker(other, [first, other]))  # another checkout's folder: its own place
        window_running = ticket(4, "window", started=True, cwd="/a")
        self.assertEqual(run_queue.blocker(ticket(5, "quick", cwd="/a"), [window_running])["seq"], 4)
        self.assertIsNone(run_queue.blocker(ticket(6, "quick", cwd="/b"), [window_running]))
        self.assertEqual(run_queue.blocker(ticket(7, "window", cwd="/a"), [first])["seq"], 1)  # the window waits for that import
        self.assertIsNone(run_queue.blocker(ticket(8, "window", cwd="/b"), [first]))

    def test_an_export_and_a_queued_quick_run_of_one_checkout_do_not_wait_for_each_other(self) -> None:
        quick, export = ticket(1, "quick", cwd="/a"), ticket(2, "export", cwd="/a")
        self.assertEqual(run_queue.blocker(export, [quick, export])["seq"], 1)  # the quick run goes first (same project folder)
        self.assertIsNone(run_queue.blocker(quick, [quick, export]))  # and it is not held by the export that waits for it
        elsewhere = ticket(3, "quick", cwd="/b")
        self.assertEqual(run_queue.blocker(elsewhere, [elsewhere, export])["seq"], 2)  # another checkout's: the export is draining
        holder = ticket(6, "window", started=True, cwd="/z")
        self.assertIsNone(run_queue.blocker(elsewhere, [holder, elsewhere, export]))  # the export still waits for the slot
        running = ticket(4, "quick", started=True, cwd="/c")
        self.assertEqual(run_queue.blocker(ticket(5, "quick", cwd="/d"), [running, export])["seq"], 2)  # draining: the export is next

    def test_a_quick_run_held_back_by_its_own_checkout_does_not_hold_up_another_checkouts(self) -> None:
        window = ticket(1, "window", started=True, cwd="/a")
        waiting_a1, waiting_a2 = ticket(2, "quick", cwd="/a"), ticket(3, "quick", cwd="/a")
        other = ticket(4, "quick", cwd="/b")
        live = [window, waiting_a1, waiting_a2, other]
        self.assertEqual(run_queue.blocker(waiting_a2, live)["seq"], 1)
        self.assertIsNone(run_queue.blocker(other, live))  # /b's import starts at once, behind nothing of /a's
        # the checkout's own quick run goes before a later Godot run of that checkout, so a chain of windows cannot hold it back
        later_window = ticket(5, "window", cwd="/a")
        self.assertEqual(run_queue.blocker(later_window, [waiting_a1, later_window])["seq"], 2)
        self.assertIsNone(run_queue.blocker(ticket(6, "window", cwd="/b"), [waiting_a1]))

    def test_the_checkout_is_the_folder_with_git_above_the_queued_one(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder).resolve()
            (root / "repo" / "tools" / "x").mkdir(parents=True)
            (root / "repo" / ".git").write_text("gitdir: elsewhere\n")  # a worktree has a .git file
            (root / "plain").mkdir()
            self.assertEqual(run_queue._find_checkout(str(root / "repo" / "tools" / "x")), str(root / "repo"))
            self.assertEqual(run_queue._find_checkout(str(root / "plain")), str(root / "plain"))
        self.assertEqual(run_queue.checkout_of({"checkout": "/r", "cwd": "/r/x"}), "/r")
        self.assertEqual(run_queue.checkout_of({"cwd": "/r/x"}), "/r/x")  # a ticket of an older wrapper

    def test_the_default_limit_of_a_quick_run_is_the_headless_runs(self) -> None:
        self.assertEqual(run_queue.DEFAULT_TIMEOUT_MINUTES["quick"], run_queue.DEFAULT_TIMEOUT_MINUTES["headless"])

    def test_a_quick_run_can_nest_in_a_godot_run_but_not_in_a_dotnet_run(self) -> None:
        for parent in ("window", "headless", "export", "quick"):
            self.assertIn("quick", run_queue.COVERS[parent])
        self.assertNotIn("quick", run_queue.COVERS["dotnet"])


class BuildServerTests(unittest.TestCase):
    """ARC-DEV-300: no dotnet build server outlives its run, and `dotnet build-server shutdown` uses the pinned SDK."""

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.sdk = Path(self.temp.name) / "sdk"
        self.sdk.mkdir()
        (self.sdk / "dotnet").write_text("#!/bin/sh\n")
        (self.sdk / "dotnet").chmod(0o755)
        self.environment = {"DOTNET_ROOT": str(self.sdk), "PATH": "/usr/bin:/bin"}
        self.calls: list[tuple] = []

    def tearDown(self) -> None:
        self.temp.cleanup()

    def call(self, code: int = 0, stderr: str = ""):
        def fake(argv, **options):
            self.calls.append((argv, options))
            return subprocess.CompletedProcess(argv, code, "", stderr)
        return fake

    def test_every_kind_gets_the_no_build_server_environment(self) -> None:
        for kind in run_queue.KINDS:
            environment = run_queue.command_environment(kind, 7, {"UseSharedCompilation": "true", "PATH": "/usr/bin"})
            for name, value in run_queue.BUILD_ENVIRONMENT.items():
                self.assertEqual(environment[name], value, (kind, name))

    def test_shutdown_runs_the_pinned_sdk_from_the_repository(self) -> None:
        environment = run_queue.command_environment("dotnet", 7, self.environment)
        self.assertIsNone(run_queue.shutdown_build_servers(environment, [ticket(7, "dotnet")], 7, self.call()))
        argv, options = self.calls[0]
        self.assertEqual(argv, [str(self.sdk / "dotnet"), "build-server", "shutdown"])
        self.assertEqual(options["cwd"], REPO)
        self.assertEqual(options["env"]["DOTNET_ROOT"], str(self.sdk))

    def test_shutdown_waits_while_another_dotnet_run_holds_a_place(self) -> None:
        live = [ticket(6, "dotnet", started=True), ticket(7, "dotnet"), ticket(8, "window", started=True)]
        self.assertIsNone(run_queue.shutdown_build_servers(self.environment, live[:1], 7, self.call()))
        self.assertEqual(self.calls, [])
        self.assertIsNone(run_queue.shutdown_build_servers(self.environment, live[2:], 7, self.call()))
        self.assertEqual(len(self.calls), 1)  # a Godot run does not hold it back

    def test_shutdown_can_be_switched_off_for_tests(self) -> None:
        environment = {**self.environment, run_queue.SHUTDOWN_ENV: "0"}
        self.assertIsNone(run_queue.shutdown_build_servers(environment, [], 7, self.call()))
        self.assertEqual(self.calls, [])

    def test_a_missing_pinned_sdk_a_failure_and_an_error_are_notes_not_exceptions(self) -> None:
        missing = {"DOTNET_ROOT": str(self.sdk / "nowhere"), "PATH": "/usr/bin:/bin"}
        self.assertIn("no pinned SDK", run_queue.shutdown_build_servers(missing, [], 7, self.call()))
        note = run_queue.shutdown_build_servers(self.environment, [], 7, self.call(1, "A compatible .NET SDK was not found.\nmore"))
        self.assertEqual(note, "build servers not shut down: exit 1 A compatible .NET SDK was not found.")

        def broken(argv, **options):
            raise subprocess.TimeoutExpired(argv, 60)
        self.assertIn("not shut down", run_queue.shutdown_build_servers(self.environment, [], 7, broken))


class ProcessStartTests(unittest.TestCase):
    """ARC-DEV-1401: the process start time of a ticket is read without spawning `ps`."""

    def ps_start(self, pid: int) -> str:
        return subprocess.run(["ps", "-o", "lstart=", "-p", str(pid)], capture_output=True, text=True,
                              env=run_queue._PS_ENVIRONMENT).stdout.strip()

    @unittest.skipUnless(sys.platform == "darwin", "libproc is macOS only")
    def test_libproc_text_equals_ps(self) -> None:
        self.assertIsNotNone(run_queue._LIBPROC)
        self.assertEqual(run_queue._process_start(os.getpid()), self.ps_start(os.getpid()))
        child = subprocess.Popen(["sleep", "30"])
        try:
            self.assertEqual(run_queue._process_start(child.pid), self.ps_start(child.pid))
        finally:
            child.kill()
            child.wait()

    @unittest.skipUnless(sys.platform == "darwin", "libproc is macOS only")
    def test_no_process_is_spawned(self) -> None:
        with patch.object(subprocess, "run", side_effect=AssertionError("spawned")), \
                patch.object(subprocess, "Popen", side_effect=AssertionError("spawned")):
            start = run_queue._process_start(os.getpid())
            self.assertRegex(start, r"^\w{3} \w{3} [ \d]\d \d\d:\d\d:\d\d \d{4}$")
            self.assertTrue(run_queue._alive(os.getpid(), start))
            self.assertFalse(run_queue._alive(os.getpid(), "Mon Jan  1 00:00:00 2001"))  # a reused pid
            self.assertTrue(run_queue._alive(os.getpid(), run_queue.UNKNOWN))

    @unittest.skipUnless(sys.platform == "darwin", "libproc is macOS only")
    def test_gone_process_is_none(self) -> None:
        child = subprocess.Popen(["true"])
        child.wait()
        self.assertIsNone(run_queue._process_start(child.pid))
        self.assertFalse(run_queue._alive(child.pid, "Thu Nov 12 17:07:19 2026"))

    @unittest.skipUnless(sys.platform == "darwin" and os.geteuid() != 0, "libproc is macOS only; root may read launchd")
    def test_another_users_process_is_unknown_not_gone(self) -> None:
        self.assertEqual(run_queue._process_start(1), run_queue.UNKNOWN)  # launchd: root's, the kernel refuses

    def test_start_text_ignores_the_locale(self) -> None:
        self.assertEqual(run_queue._start_text(1794503239), "Thu Nov 12 17:07:19 2026")
        self.assertEqual(run_queue._start_text(1794503239 - 10 * 86400 + 3600 * 7), "Tue Nov  3 00:07:19 2026")

    def test_fallback_asks_ps_and_caches(self) -> None:
        run_queue._START_CACHE.clear()
        answer = subprocess.CompletedProcess([], 0, stdout="Thu Nov 12 17:07:19 2026\n", stderr="")
        with patch.object(run_queue, "_LIBPROC", None), patch.object(subprocess, "run", return_value=answer) as run:
            self.assertEqual(run_queue._process_start(424242), "Thu Nov 12 17:07:19 2026")
            self.assertEqual(run_queue._process_start(424242), "Thu Nov 12 17:07:19 2026")
        self.assertEqual(run.call_count, 1)
        run_queue._START_CACHE.clear()


class TaskCodeTests(unittest.TestCase):
    """ARC-DEV-1408: the task code of a run, from its label or the branch its checkout has now."""

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()

    def tearDown(self) -> None:
        self.temp.cleanup()

    def checkout(self, name: str, head: str, *, worktree: bool = False) -> str:
        path = self.root / name
        git = self.root / f"{name}-gitdir" if worktree else path / ".git"
        git.mkdir(parents=True)
        path.mkdir(exist_ok=True)
        (git / "HEAD").write_text(head + "\n")
        if worktree:  # a worktree's .git is a file naming its git folder
            (path / ".git").write_text(f"gitdir: {git}\n")
        return str(path)

    def test_the_label_wins_over_the_branch(self) -> None:
        checkout = self.checkout("a", "ref: refs/heads/ARC-DEV-1403-pause")
        self.assertEqual(run_queue.task_code({"label": "ARC-AI-1315 registry test", "checkout": checkout}), "ARC-AI-1315")

    def test_the_branch_of_a_plain_checkout_and_of_a_worktree(self) -> None:
        plain = self.checkout("plain", "ref: refs/heads/ARC-DEV-1403-pause")
        tree = self.checkout("tree", "ref: refs/heads/ARC-UI-1357-hud", worktree=True)
        self.assertEqual(run_queue.task_code({"label": "smoke stages", "checkout": plain}), "ARC-DEV-1403")
        self.assertEqual(run_queue.task_code({"label": "", "checkout": tree}), "ARC-UI-1357")
        self.assertEqual(run_queue.task_code({"checkout": tree, "cwd": str(Path(tree) / "sub")}), "ARC-UI-1357")  # a ticket of an old wrapper

    def test_no_code_when_there_is_none_or_it_cannot_be_read(self) -> None:
        self.assertIsNone(run_queue.task_code({"label": "x", "checkout": self.checkout("c", "ref: refs/heads/claude/project-thread-74wi5u")}))
        self.assertIsNone(run_queue.task_code({"label": "x", "checkout": self.checkout("d", "0123456789abcdef")}))  # detached HEAD
        self.assertIsNone(run_queue.task_code({"label": "x", "checkout": str(self.root / "missing")}))
        self.assertIsNone(run_queue.task_code({"checkout": None, "cwd": None}))
        binary = Path(self.checkout("b", "x")) / ".git" / "HEAD"
        binary.write_bytes(b"\xff\xfe\x00")  # not text: never an error in a wait loop or in ./arcanum queue
        self.assertIsNone(run_queue.task_code({"label": "x", "checkout": str(binary.parent.parent)}))
        self.assertIsNone(run_queue.task_code({"label": "x", "checkout": "/tmp/a\x00b"}))

    def test_describe_shows_the_code(self) -> None:
        checkout = self.checkout("e", "ref: refs/heads/ARC-DEV-1408-code")
        text = run_queue._describe({"seq": 3, "kind": "quick", "label": "t", "cwd": checkout, "checkout": checkout})
        self.assertEqual(text, '#3 quick e ARC-DEV-1408 "t"')


def build_game(root: Path, folder: str = "game") -> Path:
    """A program `<root>/<folder>/Arcanum Steamwoven.app/Contents/MacOS/Arcanum Steamwoven` that sleeps (ARC-DEV-2291): compiled
    with the Mac's clang (a copy of a system binary or of Python is killed or re-executed from elsewhere); skips without one."""
    clang = shutil.which("clang")
    if clang is None:
        raise unittest.SkipTest("no clang to build a stand-in game")
    program = root / folder / "Arcanum Steamwoven.app" / "Contents" / "MacOS" / "Arcanum Steamwoven"
    program.parent.mkdir(parents=True)
    source = root / f"{folder}.c"
    source.write_text("#include <unistd.h>\nint main(void) { sleep(120); return 0; }\n")
    done = subprocess.run([clang, "-o", str(program), str(source)], capture_output=True, text=True)
    if done.returncode != 0:
        raise unittest.SkipTest(f"clang failed: {done.stderr.strip()[:200]}")
    return program


class GameDetectionTests(unittest.TestCase):
    """ARC-DEV-2291: the automatic playing mode reads the packaged game's process through libproc."""
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.root / "home")})
        self.env.start()
        for name in (run_queue.AUTO_PLAYING_ENV, run_queue.GAME_ROOTS_ENV):
            os.environ.pop(name, None)
        self.games: list[subprocess.Popen] = []

    def tearDown(self) -> None:
        for game in self.games:
            game.kill()
            game.wait()
        self.env.stop()
        self.temp.cleanup()

    def start_game(self, folder: str = "game") -> subprocess.Popen:
        game = subprocess.Popen([str(build_game(self.root, folder))], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.games.append(game)
        time.sleep(0.3)
        self.assertIsNone(game.poll(), "the stand-in game did not stay up")
        return game

    @unittest.skipIf(run_queue._LIBPROC is None, "libproc is macOS only")
    def test_a_process_under_a_root_is_the_game_and_ends_with_it(self) -> None:
        roots = [str(self.root / "game")]
        self.assertIsNone(run_queue.find_game(roots))
        before = time.time()
        game = self.start_game()
        since = run_queue.find_game(roots)
        self.assertIsNotNone(since)
        self.assertAlmostEqual(since, before, delta=10)
        self.assertIsNone(run_queue.find_game([str(self.root / "other")]))  # another folder is not the game
        self.assertIsNone(run_queue.find_game([str(self.root / "gam")]))  # a prefix of a name is not a folder of it
        game.kill()
        game.wait()
        self.assertIsNone(run_queue.find_game(roots))

    def test_the_roots_default_to_the_main_checkouts_package_folder_and_the_mode_can_be_turned_off(self) -> None:
        if run_queue._LIBPROC is None:
            self.assertEqual(run_queue.game_roots({}), [])
            return
        self.assertEqual(run_queue.game_roots({"ARCANUM_LOCAL_HOME": "x"}), [])  # under ARCANUM_LOCAL_HOME nothing is read unless roots are named
        env = {run_queue.GAME_ROOTS_ENV: os.pathsep.join([str(self.root / "a"), str(self.root / "b") + "/"])}
        self.assertEqual(run_queue.game_roots(env), [str(self.root / "a"), str(self.root / "b")])
        self.assertEqual(run_queue.game_roots({**env, run_queue.AUTO_PLAYING_ENV: "off"}), [])
        self.assertEqual(run_queue.game_roots({**env, run_queue.AUTO_PLAYING_ENV: "0"}), [])
        default = run_queue.game_roots({"HOME": "x"})  # the real default
        self.assertEqual(len(default), 2)  # ARC-DEV-3379: the profiling package counts too (the owner measuring)
        self.assertTrue(default[0].endswith("/artifacts/packages/macos"), default)
        self.assertTrue(default[1].endswith("/artifacts/packages/macos-profiling"), default)

    def test_the_main_checkout_of_a_worktree_is_read_from_its_git_file(self) -> None:
        main = self.root / "main"
        (main / ".git" / "worktrees" / "w").mkdir(parents=True)
        (main / ".git" / "worktrees" / "w" / "commondir").write_text("../..\n")
        work = self.root / "main" / ".claude" / "worktrees" / "w"
        work.mkdir(parents=True)
        (work / ".git").write_text(f"gitdir: {main / '.git' / 'worktrees' / 'w'}\n")
        self.assertEqual(run_queue._main_checkout(work), main.resolve())
        self.assertEqual(run_queue._main_checkout(main), main)
        self.assertEqual(run_queue._main_checkout(self.root / "nowhere"), self.root / "nowhere")  # unreadable: itself

    @unittest.skipIf(run_queue._LIBPROC is None, "libproc is macOS only")
    def test_the_game_is_the_playing_ticket_in_memory_and_holds_window_runs_only(self) -> None:
        os.environ[run_queue.GAME_ROOTS_ENV] = str(self.root / "game")
        run_queue._GAME_CACHE.update(at=None)
        self.assertIsNone(run_queue.playing_state())
        self.start_game()
        run_queue._GAME_CACHE.update(at=None)
        state = run_queue.playing_state()
        self.assertTrue(state["playing"] and state["auto"], state)
        self.assertIsNone(state["until"])
        self.assertIn("game running for", run_queue.playing_text(state))
        self.assertNotIn("--not-playing", run_queue.playing_hint(state))
        self.assertEqual(run_queue.playing_hint({"playing": True}), "./arcanum queue --not-playing")
        with run_queue._QueueLock():
            live = [item for _, item in run_queue.tickets()]
        self.assertEqual([item["seq"] for item in live if item.get("playing")], [0])  # one, first, nothing written
        self.assertFalse(run_queue.playing_file().exists())
        window, headless = ticket(5, "window"), ticket(6, "headless")
        self.assertTrue(run_queue.blocker(window, [*live, window]).get("auto"))
        self.assertIsNone(run_queue.blocker(headless, [*live, headless]))
        self.assertIn("quit the game", run_queue._describe(state))
        self.assertIn("quit the game", run_queue.status()[0])
        self.assertFalse(run_queue.set_playing(False))  # the switch does not end the automatic mode
        self.assertIsNotNone(run_queue.playing_state())

    @unittest.skipIf(run_queue._LIBPROC is None, "libproc is macOS only")
    def test_a_manual_switch_beside_a_running_game_counts_once(self) -> None:
        os.environ[run_queue.GAME_ROOTS_ENV] = str(self.root / "game")
        self.start_game()
        run_queue._GAME_CACHE.update(at=None)
        run_queue.set_playing(True, 60.0, "test")
        try:
            self.assertFalse(run_queue.playing_state().get("auto"))  # the switch is the mode, with its limit
            with run_queue._QueueLock():
                live = [item for _, item in run_queue.tickets()]
            self.assertEqual(sum(1 for item in live if item.get("playing")), 1)
        finally:
            run_queue.set_playing(False)
        run_queue._GAME_CACHE.update(at=None)
        self.assertTrue(run_queue.playing_state().get("auto"))  # the game still holds it after the switch ends

    @unittest.skipIf(run_queue._LIBPROC is None, "libproc is macOS only")
    def test_the_answer_is_cached_for_a_moment(self) -> None:
        os.environ[run_queue.GAME_ROOTS_ENV] = str(self.root / "game")
        run_queue._GAME_CACHE.update(at=None)
        with patch.object(run_queue, "find_game", return_value=None) as scan:
            for _ in range(5):
                self.assertIsNone(run_queue.game_running_since())
            self.assertEqual(scan.call_count, 1)
            run_queue._GAME_CACHE.update(at=time.monotonic() - run_queue.GAME_CACHE_SECONDS - 1)
            run_queue.game_running_since()
            self.assertEqual(scan.call_count, 2)

    @unittest.skipIf(run_queue._LIBPROC is None, "libproc is macOS only")
    def test_the_command_says_that_the_game_keeps_the_mode_on_after_the_switch_ends(self) -> None:
        os.environ[run_queue.GAME_ROOTS_ENV] = str(self.root / "game")
        self.start_game()
        done = subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", "--not-playing"], capture_output=True, text=True,
                              cwd=REPO, timeout=HANG_GUARD_SECONDS)
        self.assertEqual(done.returncode, 0, done.stderr)
        self.assertIn("was not playing", done.stdout)
        self.assertIn("the packaged game is running: window and solo runs still wait until it quits", done.stdout)
        self.assertIn("PLAYING", done.stdout)  # the queue listing follows
        self.assertIn("quit the game", done.stdout)

    def test_a_failed_scan_is_not_playing(self) -> None:
        os.environ[run_queue.GAME_ROOTS_ENV] = str(self.root / "game")
        run_queue._GAME_CACHE.update(at=None)
        with patch.object(run_queue, "_LIBPROC", object()), patch.object(run_queue, "find_game", side_effect=OSError("no")):
            self.assertIsNone(run_queue.game_running_since())


class ExpiryTests(unittest.TestCase):
    def schedule(self, steps, **marked) -> None:
        """The stop's schedule on given times: a real orphan's test cannot bound it on a loaded Mac (ARC-DEV-1633).
        A step is (seconds after the limit, leader alive, other members left, signals sent, the run is dropped)."""
        orphan = {"startedAt": 1000.0, "timeoutMinutes": 1.0, "childPid": 4242, "childStart": "child", "pid": 4141,
                  "pidStart": "wrapper", **marked}
        for late, leader, left, signals, expired in steps:
            sent: list[int] = []
            with patch.object(run_queue, "_alive", lambda pid, start: leader and pid == 4242), \
                    patch.object(run_queue, "_left_behind", lambda pid: not leader and left), \
                    patch.object(run_queue, "_signal_group", lambda pid, number: sent.append(number)), \
                    patch.object(run_queue, "_signal_started_group", lambda pid, number: sent.append(number)):
                self.assertEqual((run_queue._expired(orphan, 1060.0 + late), sent), (expired, signals), (late, leader, left))

    def test_an_orphan_gets_sigterm_at_its_limit_and_sigkill_after_the_grace_and_keeps_its_place_until_it_ends(self) -> None:
        grace = run_queue.KILL_GRACE_SECONDS
        self.schedule(((-0.1, True, False, [], False), (0.0, True, False, [signal.SIGTERM], False),
                       (grace - 0.1, True, False, [signal.SIGTERM], False), (grace, True, False, [signal.SIGKILL], False),
                       (grace + 0.25, False, False, [], True)))

    def test_an_orphan_whose_leader_ended_keeps_its_place_until_the_rest_of_its_group_is_gone(self) -> None:  # ARC-DEV-3767
        grace = run_queue.KILL_GRACE_SECONDS
        self.schedule(((0.25, False, True, [], False), (grace, False, True, [signal.SIGKILL], False),
                       (grace + 0.25, False, False, [], True)), stopping=True)

    def test_an_orphan_that_survives_sigkill_does_not_hold_the_queue_for_ever(self) -> None:  # ARC-DEV-3767
        grace, wait = run_queue.KILL_GRACE_SECONDS, run_queue.KILLED_WAIT_SECONDS
        for leader in (True, False):  # the command itself, or a member it left behind
            self.schedule(((grace, leader, not leader, [signal.SIGKILL], False),
                           (grace + wait - 0.1, leader, not leader, [signal.SIGKILL], False),
                           (grace + wait, leader, not leader, [signal.SIGKILL], True)), stopping=True)

    def test_a_long_stale_stopping_ticket_is_dropped_without_a_signal(self) -> None:  # ARC-DEV-3767
        self.schedule(((run_queue.STALE_STOP_SECONDS, False, True, [], True),), stopping=True)

    def test_a_stop_its_wrapper_began_is_finished_before_the_limit_or_without_one(self) -> None:  # ARC-DEV-3783
        grace = run_queue.KILL_GRACE_SECONDS
        for minutes in (30.0, 0):  # the stop began 50 s before the schedule's zero, the limit of 1 min above
            stop = {"stopping": True, "stopAt": 1010.0, "timeoutMinutes": minutes}
            self.schedule(((-50.0, True, False, [signal.SIGTERM], False),
                           (-50.0 + grace, True, False, [signal.SIGKILL], False),
                           (-50.0 + grace + 0.25, False, False, [], True)), **stop)
            self.schedule(((-49.0, False, True, [], False), (-50.0 + grace, False, True, [signal.SIGKILL], False)), **stop)
        late = 2 * run_queue.STALE_STOP_SECONDS  # a stop begun long past the limit (after a sleep) keeps its grace
        self.schedule(((late, True, False, [signal.SIGTERM], False), (late + 1, False, True, [], False),
                       (late + grace, False, True, [signal.SIGKILL], False)), stopping=True, stopAt=1060.0 + late)


class StopGroupTests(unittest.TestCase):
    def test_a_member_that_ignores_sigterm_is_killed_after_its_leader_ended(self) -> None:  # ARC-DEV-3767
        with tempfile.TemporaryDirectory() as temp:
            ready = Path(temp) / "ready"
            leader = subprocess.Popen(["sh", "-c", f"(trap '' TERM; : > '{ready}'; exec sleep 600) & wait"],
                                      start_new_session=True)
            self.addCleanup(run_queue._signal_started_group, leader.pid, signal.SIGKILL)
            guard = time.monotonic() + HANG_GUARD_SECONDS
            while not ready.exists():
                self.assertLess(time.monotonic(), guard, "the member did not start")
                time.sleep(0.02)
            with patch.object(run_queue, "KILL_GRACE_SECONDS", 0.5):
                run_queue._stop_group(leader)
            self.assertEqual(leader.returncode, -signal.SIGTERM)  # the leader did not need SIGKILL
            with self.assertRaises(ProcessLookupError):  # and nothing of its group is left, not merely signalled
                os.killpg(leader.pid, 0)


class QueueLockInterruptTests(unittest.TestCase):
    """ARC-DEV-3824: an exception a signal handler raises, at any instruction of taking, holding or giving up the queue
    lock, leaves no lock this process would wait for. A trace function raises it, at each instruction in turn."""

    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": self.temp.name, run_queue.SHUTDOWN_ENV: "0"})
        env.start()
        self.addCleanup(env.stop)
        os.environ.pop(run_queue.TICKET_ENV, None)

        def hung(*_: object) -> None:
            raise AssertionError("the process waits for a queue lock it holds itself")

        previous = signal.signal(signal.SIGALRM, hung)
        self.addCleanup(signal.signal, signal.SIGALRM, previous)
        self.addCleanup(signal.alarm, 0)
        self.guard()

    def guard(self) -> None:
        """Fail, instead of hanging the suite, when what follows waits for the lock for ever."""
        signal.alarm(int(HANG_GUARD_SECONDS))

    def assert_free(self) -> None:
        fd = os.open(run_queue.folder() / "queue.lock", os.O_RDWR)
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)  # raises while anyone holds it
        finally:
            os.close(fd)

    def interrupted_at(self, instruction: int) -> bool:
        """Take and give up the lock, raising KeyboardInterrupt before the given instruction of that; False when there
        are fewer instructions."""
        def use() -> None:
            with run_queue._QueueLock():
                pass

        codes = {use.__code__, run_queue._QueueLock.__enter__.__code__, run_queue._QueueLock.__exit__.__code__,
                 run_queue._release_queue_lock.__code__}
        seen = [0]

        def trace(frame, event, _arg):
            if frame.f_code not in codes:
                return None
            frame.f_trace_opcodes = True
            if event == "opcode":
                seen[0] += 1
                if seen[0] == instruction:
                    raise KeyboardInterrupt
            return trace

        previous = sys.gettrace()
        sys.settrace(trace)
        try:
            use()
        except KeyboardInterrupt:
            return True
        finally:
            sys.settrace(previous)
        return False

    def test_the_lock_can_be_taken_again_after_an_interrupt_at_any_instruction(self) -> None:
        run_queue._open_folder()
        instruction = 1
        while self.interrupted_at(instruction):
            self.guard()
            with run_queue._QueueLock():  # the process that was interrupted, taking it again
                pass
            self.assert_free()
            instruction += 1
        self.assertGreater(instruction, 30, "the trace did not reach the lock's instructions")

    def test_an_interrupt_once_the_lock_is_taken_releases_it_at_once(self) -> None:
        real = fcntl.flock

        def interrupted(fd: int, operation: int) -> None:
            real(fd, operation)
            if operation == fcntl.LOCK_EX:
                raise KeyboardInterrupt

        with patch.object(fcntl, "flock", interrupted), self.assertRaises(KeyboardInterrupt):
            with run_queue._QueueLock():
                pass
        self.assert_free()  # for every other user of the queue, not only for this process's next take

    def test_a_dotnet_run_interrupted_after_its_end_returns_without_the_lock(self) -> None:
        real_history, real_exit = run_queue._history, run_queue._QueueLock.__exit__
        ended: list[bool] = []
        landed: list[bool] = []

        def history(entry: dict) -> None:
            real_history(entry)
            ended.append(True)

        def leave(lock, *args) -> None:
            if ended and not landed:  # the look at the queue before the build server shutdown
                landed.append(True)
                raise KeyboardInterrupt  # at the entry of __exit__: the lock is still held
            real_exit(lock, *args)

        with patch.object(run_queue, "_history", history), patch.object(run_queue._QueueLock, "__exit__", leave):
            self.assertEqual(run_queue.run("dotnet", [sys.executable, "-c", "pass"]), 0)
        self.assertEqual(landed, [True])
        self.assert_free()


class OrphanGroupTests(unittest.TestCase):
    """ARC-DEV-4079: a registered group whose owner ended is stopped by the queue."""

    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": temp.name, run_queue.TICKET_ENV: "7"})
        env.start()
        self.addCleanup(env.stop)
        run_queue._open_folder()

    def record(self, **changed) -> Path:
        path = run_queue._group_file(7, 4242)
        run_queue._save_group(path, {"schema": run_queue.GROUP_SCHEMA, "seq": 7, "pgid": 4242, "start": "leader",
                                     "owner": 4141, "ownerStart": "owner", "deadline": 1000.0, **changed})
        return path

    def look(self, at: float, *, owner: bool = False, leader: bool = True, left: bool = False) -> tuple[bool, list[int]]:
        sent: list[int] = []
        with patch.object(run_queue, "_alive", lambda pid, start: owner if pid == 4141 else leader), \
                patch.object(run_queue, "_left_behind", lambda pid: left), \
                patch.object(run_queue, "_signal_started_group", lambda pid, number: sent.append(number)):
            return run_queue._end_orphans(7, at), sent

    def test_a_group_is_left_to_its_living_owner(self) -> None:
        path = self.record()
        self.assertEqual(self.look(10 * run_queue.STALE_STOP_SECONDS, owner=True), (False, []))
        self.assertTrue(path.exists())

    def test_an_orphan_gets_sigterm_at_once_sigkill_after_the_grace_and_is_given_up_in_the_end(self) -> None:
        path = self.record()
        grace, wait = run_queue.KILL_GRACE_SECONDS, run_queue.KILLED_WAIT_SECONDS
        self.assertEqual(self.look(500.0), (True, [signal.SIGTERM]))  # before its deadline: nobody enforces it now
        self.assertEqual(self.look(500.0 + grace, leader=False, left=True), (True, [signal.SIGKILL]))
        self.assertEqual(self.look(500.0 + grace + wait, leader=False, left=True), (False, []))
        self.assertFalse(path.exists())

    def test_a_group_that_is_gone_or_a_long_stale_leaderless_one_is_dropped_without_a_signal(self) -> None:
        for at, left, marks in ((500.0, False, {}), (1000.0 + run_queue.STALE_STOP_SECONDS, True, {}),
                                (500.0 + run_queue.STALE_STOP_SECONDS, True, {"stopAt": 500.0})):  # a stop long abandoned
            path = self.record(**marks)
            self.assertEqual(self.look(at, leader=False, left=left), (False, []))
            self.assertFalse(path.exists())

    def test_nothing_is_registered_without_a_ticket_and_a_record_without_one_is_removed(self) -> None:
        self.assertIsNone(run_queue.register_group(os.getpid(), 1.0))
        path = self.record()
        with run_queue._QueueLock():
            run_queue.tickets()
        self.assertFalse(path.exists())


class OwnTemporaryTests(unittest.TestCase):
    """ARC-DEV-6415: what the .NET SDK leaves in the temporary folder goes with the dotnet run."""

    LEAVE = "import os, sys; t = os.environ['TMPDIR']; os.mkdir(t + '/aB3xY9'); open(sys.argv[1], 'a').write(t + '|' + os.environ.get('NUGET_SCRATCH', '') + '\\n')"

    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.base = self.root / "T"
        self.base.mkdir()
        self.note = self.root / "note"
        environment = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.root / "home"), run_queue.SHUTDOWN_ENV: "0", "TMPDIR": str(self.base)})
        environment.start()
        self.addCleanup(environment.stop)
        for name in (run_queue.TICKET_ENV, run_queue.KIND_ENV, "NUGET_SCRATCH"):
            os.environ.pop(name, None)

    WRAP = "import sys; from tools.local_dev import run_queue; sys.exit(run_queue.run(sys.argv[1], [sys.executable, *sys.argv[2:]]))"

    def run_it(self, kind: str, code: str) -> int:
        """In a process of its own: Python reads TMPDIR once."""
        return subprocess.run([sys.executable, "-B", "-c", self.WRAP,
                               kind, "-c", code, str(self.note)], cwd=REPO, stdout=subprocess.DEVNULL).returncode

    def test_a_dotnet_run_leaves_nothing_also_when_it_fails(self) -> None:
        for code, exit_code in ((self.LEAVE, 0), (self.LEAVE + "; sys.exit(3)", 3)):
            self.assertEqual(self.run_it("dotnet", code), exit_code)
            self.assertEqual(os.listdir(self.base), [])
        used, scratch = self.note.read_text().splitlines()[0].split("|")
        self.assertEqual(Path(used).parent, self.base)
        self.assertEqual(Path(scratch), self.base / "NuGetScratch", "NuGet's locks are shared with the other runs")

    def test_a_stopped_run_leaves_nothing(self) -> None:
        code = self.LEAVE + "; import time; time.sleep(120)"  # longer than the hang guard
        wrapper = subprocess.Popen([sys.executable, "-B", "-c", self.WRAP, "dotnet", "-c", code, str(self.note)], cwd=REPO, stdout=subprocess.DEVNULL)
        self.addCleanup(wrapper.kill)
        deadline = time.time() + HANG_GUARD_SECONDS
        while not self.note.exists() and time.time() < deadline:
            time.sleep(0.05)
        self.assertEqual(len(os.listdir(self.base)), 1)
        wrapper.terminate()
        self.assertEqual(wrapper.wait(HANG_GUARD_SECONDS), 128 + signal.SIGTERM)
        self.assertEqual(os.listdir(self.base), [])

    def test_a_dotnet_run_inside_another_run_has_its_own_folder_too(self) -> None:
        inner = f"import subprocess, sys; sys.exit(subprocess.call([sys.executable, '-B', '-c', {self.WRAP!r}, 'dotnet', '-c', {self.LEAVE!r}, sys.argv[1]]))"
        done = subprocess.run([sys.executable, "-B", "-c", self.WRAP, "headless", "-c", inner, str(self.note)], cwd=REPO, capture_output=True, text=True)
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        self.assertIn("nested ticket=", done.stdout + done.stderr)
        self.assertNotEqual(self.note.read_text().split("|")[0], str(self.base))
        self.assertEqual(os.listdir(self.base), [])

    def test_a_killed_runs_folder_stays_for_a_day(self) -> None:
        gone = subprocess.Popen([sys.executable, "-c", ""])
        gone.wait()
        left = self.base / f"arcanum-run-{gone.pid}-i8kk90o_"
        left.mkdir()
        self.assertEqual(self.run_it("dotnet", self.LEAVE), 0)
        self.assertTrue(left.exists(), "its command may live on")
        os.utime(left, (1, 1))
        self.assertEqual(self.run_it("dotnet", self.LEAVE), 0)
        self.assertFalse(left.exists())

    def test_another_kind_keeps_the_temporary_folder_it_was_given(self) -> None:
        self.assertEqual(self.run_it("quick", self.LEAVE), 0)
        self.assertEqual(os.listdir(self.base), ["aB3xY9"])


class QueueRunTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.log = self.root / "events.log"
        self.env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.root / "home"),
                                           run_queue.SHUTDOWN_ENV: "0"})
        self.env.start()
        os.environ.pop(run_queue.TICKET_ENV, None)
        self.processes: list[subprocess.Popen] = []

    def tearDown(self) -> None:
        try:
            self.stop_processes()
        finally:
            self.env.stop()
            self.temp.cleanup()

    def stop_processes(self) -> None:
        """End what the test started, commands included, before its folder is removed (ARC-DEV-3090). SIGTERM, because a
        stopped wrapper stops its command's group and waits for it; a killed one leaves the command running, and it then
        wrote its log into the folder while the folder was being removed (OSError 66, Directory not empty)."""
        for process in self.processes:
            if process.poll() is None:
                process.terminate()
        stuck = []
        for process in self.processes:
            try:
                process.wait(run_queue.KILL_GRACE_SECONDS + HANG_GUARD_SECONDS)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
                stuck.append(process.args)
        self.assertEqual(stuck, [], "did not end after SIGTERM, so their commands may still run")

    def queued(self, kind: str, name: str, seconds: float, *, timeout: str | None = None,
               estimate: float | None = None, cwd: Path | None = None) -> subprocess.Popen:
        code = (f"import time; open({str(self.log)!r}, 'a').write('start {name} %f\\n' % time.time()); "
                f"{self.ticket_note(name)}time.sleep({seconds}); "
                f"open({str(self.log)!r}, 'a').write('end {name} %f\\n' % time.time())")
        return self.wrapper(kind, name, [sys.executable, "-c", code], timeout=timeout, estimate=estimate, cwd=cwd)

    def ticket_note(self, name: str) -> str:
        """Code for a command to log `turn`, when its wrapper took its place (read from its own ticket): an order check on
        it leaves out the process start of the command, which took seconds on a loaded Mac (ARC-DEV-2257)."""
        ticket = str(run_queue.folder())
        return (f"import json, os; t = None\n"
                f"for _ in range(100):\n"
                f"    try: t = json.load(open(os.path.join({ticket!r}, 't-%012d.json' % int(os.environ[{run_queue.TICKET_ENV!r}]))))\n"
                f"    except (OSError, ValueError): time.sleep(0.02)\n"
                f"    else: break\n"
                f"open({str(self.log)!r}, 'a').write('turn {name} %f\\n' % t['startedAt'])\n")

    def held(self, kind: str, name: str, *, cwd: Path | None = None, environment: dict | None = None,
             estimate: float | None = None, until_file: str = "release") -> subprocess.Popen:
        """A run that holds its place until `release()` (of its `until_file`), so a test's overlap and order do not depend
        on how fast the machine starts the next wrapper (a loaded Mac took seconds, which broke fixed run lengths). It also
        ends when the test's folder is gone, and after ten minutes if nothing ever ends the test."""
        code = (f"import os, time; open({str(self.log)!r}, 'a').write('start {name} %f\\n' % time.time()); "
                f"{self.ticket_note(name)}"
                f"deadline = time.time() + 600\n"
                f"while (not os.path.exists({str(self.root / until_file)!r}) and os.path.isdir({str(self.root)!r}) "
                f"and time.time() < deadline): time.sleep(0.05)\n"
                f"open({str(self.log)!r}, 'a').write('end {name} %f\\n' % time.time())")
        return self.wrapper(kind, name, [sys.executable, "-c", code], cwd=cwd, environment=environment, estimate=estimate)

    def release(self, until_file: str = "release") -> None:
        (self.root / until_file).write_text("go")

    def started(self, *names: str) -> None:
        self.until(lambda: self.log.exists() and all(f"start {name} " in self.log.read_text() for name in names))

    def said(self, name: str, text: str) -> None:
        """Wait until the wrapper of `name` has written `text` to its stderr. A `queued ticket=` line also means that it
        handles the stop signals now: its ticket is visible a little before that."""
        path = self.root / f"{name}.stderr"
        self.until(lambda: text in path.read_text())

    def live(self) -> list[dict]:
        with run_queue._QueueLock():
            return [item for _, item in run_queue.tickets(prune=False)]

    def runs(self) -> list[dict]:
        """The live tickets of runs: the pause (a ticket the queue counts as a running export) and the playing mode are not."""
        return [item for item in self.live() if not item.get("paused") and not item.get("playing")]

    def wrapper(self, kind: str, name: str, command: list[str], *, timeout: str | None = None,
                environment: dict | None = None, estimate: float | None = None, cwd: Path | None = None,
                limit_gate: Path | None = None, preamble: str | None = None) -> subprocess.Popen:
        before = len(self.live())
        program = ["-c", SYNTHETIC_MEMORY, str(REPO)] if kind == "solo" else []
        if preamble is not None:
            program = ["-c", preamble, str(REPO)]
        if limit_gate is not None:  # the wrapper's own limit starts only once this file exists
            program = ["-c", GATED_LIMIT, str(REPO), str(limit_gate)]
        argv = [sys.executable, "-B", *program, str(ARCANUM), "run", "--kind", kind, "--label", name, "--start-within", "0",
                *(["--timeout", timeout] if timeout else []), *(["--estimate", str(estimate)] if estimate is not None else []),
                "--", *command]
        with open(self.root / f"{name}.stderr", "wb") as stderr:
            process = subprocess.Popen(argv, stdout=subprocess.DEVNULL, stderr=stderr, cwd=cwd,
                                       env={**os.environ, **(environment or {})})
        self.processes.append(process)
        self.until(lambda: len(self.live()) > before or process.poll() is not None)
        return process

    def until(self, condition, limit: float = HANG_GUARD_SECONDS) -> None:
        deadline = time.monotonic() + limit
        while not condition():
            self.assertLess(time.monotonic(), deadline, "condition not reached")
            time.sleep(0.05)

    def events(self) -> dict[str, float]:
        result = {}
        for line in self.log.read_text().splitlines():
            what, name, at = line.split()
            result[f"{what} {name}"] = float(at)
        return result

    def finish(self) -> None:
        for process in self.processes:
            process.wait(HANG_GUARD_SECONDS)

    def test_godot_runs_start_one_at_a_time_in_arrival_order(self) -> None:
        self.held("window", "a")  # held until the others are queued: a fixed length ran out on a loaded Mac (ARC-DEV-2254)
        self.started("a")
        names = ["b", "c", "d", "e"]
        for index, name in enumerate(names):
            self.queued("headless" if index % 2 else "window", name, 0.3)
        self.release()
        self.finish()
        found = self.events()
        order = sorted(["a", *names], key=lambda name: found[f"start {name}"])
        self.assertEqual(order, ["a", *names])
        for earlier, later in zip(order, order[1:]):
            self.assertGreaterEqual(found[f"turn {later}"], found[f"end {earlier}"])  # one at a time

    def test_a_waiting_run_takes_a_freed_place_at_its_next_poll(self) -> None:
        # no gaps between runs: a waiter sleeps the poll interval each time, never a growing lock-retry back-off. Counted in
        # polls, not seconds: how long a loaded Mac takes to wake a process is not the queue's doing (ARC-DEV-1633)
        def waiting(label: str) -> tuple:
            return run_queue._enqueue("window", label, ["true"], run_queue.NORMAL, 0.0, 60.0)
        fd, path, holder = waiting("holder")
        run_queue._wait_turn(fd, holder, lambda _: self.fail("the first run waits for nothing"))
        mine_fd, mine_path, mine = waiting("mine")
        sleeps: list[float] = []

        def sleep(seconds: float) -> None:
            sleeps.append(seconds)
            self.assertLessEqual(len(sleeps), 20, "did not take the freed place at its next poll")
            if len(sleeps) == 20:
                path.unlink()
                os.close(fd)
        try:
            run_queue._wait_turn(mine_fd, mine, sleep)
        finally:
            mine_path.unlink()
            os.close(mine_fd)
        self.assertEqual(sleeps, [run_queue.POLL_SECONDS] * 20)

    def test_a_short_run_that_arrived_later_starts_before_a_long_one_and_the_ticket_keeps_the_estimate(self) -> None:
        self.held("window", "running")
        self.started("running")
        self.queued("window", "long", 0.2, estimate=600.0)
        self.queued("window", "short", 0.2, estimate=5.0)
        self.until(lambda: len(self.live()) == 3)
        self.assertEqual(sorted(item.get("estimateSeconds") for item in self.live() if item["label"] != "running"), [5.0, 600.0])
        self.release()
        self.finish()
        found = self.events()
        self.assertLess(found["start short"], found["start long"])
        self.assertGreaterEqual(found["start short"], found["end running"])

    def test_a_quick_run_starts_while_a_godot_run_holds_the_slot(self) -> None:
        other = self.root / "other-checkout"  # a quick run of the same checkout waits for its Godot run (same project folder)
        other.mkdir()
        self.held("window", "w")
        self.started("w")
        self.queued("quick", "q", 0.2, cwd=other)
        self.until(lambda: "end q " in self.log.read_text())  # q ends while w still holds the slot
        self.release()
        self.finish()
        found = self.events()
        self.assertLess(found["end q"], found["end w"])

    def test_a_huge_estimate_is_capped_so_a_run_cannot_put_itself_last_for_ever(self) -> None:
        self.held("window", "running")
        self.started("running")
        self.queued("window", "huge", 0.1, estimate=1e12)
        self.until(lambda: len(self.live()) == 2)
        waiting = next(item for item in self.live() if item["label"] == "huge")
        self.assertEqual(waiting["estimateSeconds"], run_queue.MAX_ESTIMATE_SECONDS)
        self.release()
        self.finish()

    def test_an_estimate_must_not_be_negative(self) -> None:
        with self.assertRaisesRegex(ValueError, "--estimate"):
            run_queue.run("dotnet", ["true"], estimate=-1.0)

    def test_dotnet_runs_alongside_a_godot_run(self) -> None:
        self.held("window", "w")
        self.started("w")
        self.queued("dotnet", "d", 0.2)
        self.until(lambda: "end d " in self.log.read_text())  # d ends while w still holds the slot
        self.release()
        self.finish()
        found = self.events()
        self.assertLess(found["end d"], found["end w"])

    def test_a_third_dotnet_run_waits_for_a_free_dotnet_place(self) -> None:
        self.held("dotnet", "a")
        self.held("dotnet", "b")
        self.started("a", "b")  # two places: a and b overlap, held until released
        self.queued("dotnet", "c", 0.2)
        time.sleep(1.0)
        self.assertNotIn("start c ", self.log.read_text())  # both places are taken
        self.release()
        self.finish()
        found = self.events()
        self.assertLess(found["start b"], found["end a"])
        self.assertGreaterEqual(found["start c"], min(found["end a"], found["end b"]))

    def test_an_export_runs_quiet_after_running_dotnet_and_before_newer_dotnet(self) -> None:
        self.held("dotnet", "old")
        self.started("old")
        self.queued("export", "x", 0.5)
        self.queued("dotnet", "new", 0.2)
        self.release()
        self.finish()
        found = self.events()
        self.assertGreaterEqual(found["start x"], found["end old"])
        self.assertGreaterEqual(found["start new"], found["end x"])

    # ARC-DEV-3443: the solo kind with real wrappers
    def published(self, label: str) -> dict:
        """A ticket as it is on disk, which is what a wrapper of another checkout reads."""
        for path in run_queue.folder().glob("t-*.json"):
            try:
                found = json.loads(path.read_text())
            except (OSError, ValueError):
                continue
            if found.get("label") == label:
                return found
        return {}

    def test_a_solo_run_waits_for_running_godot_and_dotnet_runs_and_nothing_runs_beside_it(self) -> None:
        self.held("window", "w")
        self.held("dotnet", "d")
        self.started("w", "d")
        solo = self.held("solo", "s", until_file="release-s")
        time.sleep(1.0)
        self.assertNotIn("start s ", self.log.read_text())
        self.release()
        self.started("s")
        ticket_ = self.published("s")
        self.assertEqual((ticket_["kind"], ticket_["lane"], ticket_["timeoutMinutes"]), ("export", "solo", 60.0))
        for kind in ("dotnet", "quick", "headless", "window"):
            self.queued(kind, f"after-{kind}", 0.1)
        time.sleep(1.0)  # several polls beside the running solo run
        self.assertNotIn("start after-", self.log.read_text())
        self.release("release-s")
        self.finish()
        found = self.events()
        self.assertEqual(solo.returncode, 0)
        self.assertGreaterEqual(found["start s"], max(found["end w"], found["end d"]))
        for kind in ("dotnet", "quick", "headless", "window"):
            self.assertGreaterEqual(found[f"turn after-{kind}"], found["end s"], kind)
        entry = next(item for item in map(json.loads, (run_queue.folder() / "history.jsonl").read_text().splitlines())
                     if item["label"] == "s")
        self.assertEqual((entry["kind"], entry["lane"]), ("solo", "solo"))
        self.assertEqual(entry["memory"], "memory free=72% pressure=normal")  # the synthetic reading

    def test_the_playing_mode_holds_a_solo_run_and_it_is_published_as_a_window_run_meanwhile(self) -> None:
        self.held("window", "w")
        self.started("w")
        run_queue.set_playing(True, 60.0, "test")
        try:
            solo = self.queued("solo", "s", 0.1)
            self.until(lambda: self.published("s").get("kind") == "window")
            self.assertEqual(self.published("s")["lane"], "short")
            self.queued("dotnet", "d", 0.1)
            self.until(lambda: "end d " in self.log.read_text())  # not held back by the held solo run
            self.assertNotIn("start s ", self.log.read_text())
            lines = run_queue.status()
            self.assertTrue(any(line.startswith("waiting #") and " solo " in line and line.endswith("(owner playing)")
                                for line in lines), lines)
        finally:
            run_queue.set_playing(False)
        self.until(lambda: self.published("s").get("kind") == "export")  # the mode is over, "w" still runs
        self.assertEqual(self.published("s")["lane"], "solo")
        self.assertNotIn("start s ", self.log.read_text())
        self.release()
        self.finish()
        self.assertEqual(solo.returncode, 0)
        self.assertGreaterEqual(self.events()["start s"], self.events()["end w"])

    def shell_wait(self, until_file: str) -> str:
        """Shell code that waits for `release(until_file)`; it also ends when the test's folder is gone."""
        return f"while [ -d '{self.root}' ] && [ ! -e '{self.root / until_file}' ]; do sleep 0.05; done"

    def gone(self, pid: int) -> bool:
        return subprocess.run(["ps", "-p", str(pid)], capture_output=True).returncode != 0

    def test_a_killed_wrapper_frees_the_place_when_its_command_ends_even_if_a_descendant_kept_the_lock(self) -> None:
        # The command leaves a background process that inherits the ticket's descriptor and outlives it: it ends only on
        # `release("release-descendant")`, after the next run has had its turn (ARC-DEV-1633: no run lengths to outrun).
        pid_file = self.root / "descendant.pid"
        code = (f"({self.shell_wait('release-descendant')}) & echo $! > '{pid_file}.new'; mv '{pid_file}.new' '{pid_file}'; "
                f"{self.shell_wait('release')}")
        first = self.wrapper("window", "crash", ["sh", "-c", code])
        # the wrapper must have recorded its command: killed before that, nothing keeps its ticket live
        self.until(lambda: pid_file.exists() and any(item.get("childPid") for item in self.live()))
        os.kill(first.pid, signal.SIGKILL)
        first.wait()
        self.queued("window", "next", 0.1)
        self.said("next", "queued ticket=")  # behind the command the killed wrapper left running
        time.sleep(1.0)  # several polls: it stays out while that command runs
        self.assertNotIn("start next ", self.log.read_text() if self.log.exists() else "")
        self.release()
        self.finish()
        self.assertIn("end next", self.events())
        self.assertFalse(self.gone(int(pid_file.read_text())), "the descendant ended before the next run did")
        self.release("release-descendant")

    def test_a_run_out_of_time_has_its_process_group_stopped(self) -> None:
        pid_file = self.root / "bg.pid"  # the limit starts once the command has written it (ARC-DEV-1633)
        process = self.wrapper("headless", "slow", ["sh", "-c", f"sleep 120 & echo $! > '{pid_file}.new'; "
                                                    f"mv '{pid_file}.new' '{pid_file}'; wait"],
                               timeout="0.01", limit_gate=pid_file)
        self.assertEqual(process.wait(HANG_GUARD_SECONDS), run_queue.TIMEOUT_EXIT)
        background = int(pid_file.read_text())
        self.until(lambda: self.gone(background))
        self.assertEqual(run_queue.tickets(), [])

    def stubborn(self) -> tuple[list[str], Path]:
        """A command whose leader ends on SIGTERM while a member of its group ignores it; the member's pid file."""
        pid_file = self.root / "stubborn.pid"
        member = f"(trap '' TERM; : > '{self.root / 'ignoring'}'; {self.shell_wait('release-member')})"
        code = (f"{member} & echo $! > '{pid_file}.new'; while [ ! -e '{self.root / 'ignoring'}' ]; do sleep 0.05; done; "
                f"mv '{pid_file}.new' '{pid_file}'; wait")
        return ["sh", "-c", code], pid_file

    def gate_command(self, deaf: bool) -> tuple[list[str], Path]:
        """A gamepad export gate runner whose command (the leader of the gate's group) waits for ever, ignoring SIGTERM
        when `deaf`; the file of that leader's pid."""
        pid_file, evidence = self.root / "gate.pid", self.root / "evidence"
        evidence.mkdir()
        trap = "trap '' TERM; " if deaf else ""
        code = f"{trap}echo $$ > '{pid_file}.new'; mv '{pid_file}.new' '{pid_file}'; {self.shell_wait('release-gate')}"
        return [sys.executable, "-B", "-m", "tools.local_dev.gamepad_export_gates", "--evidence", str(evidence),
                "--head", "a" * 40, "--log", "sdk-info.log", "--", "sh", "-c", code], pid_file

    def registered_gate(self, pid_file: Path) -> tuple[int, int]:
        """The pids of the gate's command and of its runner, once the group is registered."""
        folder = run_queue.folder()
        self.until(lambda: pid_file.exists() and any(folder.glob("g-*.json")))
        record = json.loads(next(folder.glob("g-*.json")).read_text())
        member = int(pid_file.read_text())
        self.assertEqual(record["pgid"], member)
        self.addCleanup(run_queue._signal_started_group, member, signal.SIGKILL)
        return member, record["owner"]

    def after_gate(self, member: int) -> str:
        """Queue the next run; what it saw of the gate's group when it started."""
        seen = self.root / "seen"
        code = (f"import os\ntry: os.killpg({member}, 0); found = 'alive'\n"
                f"except ProcessLookupError: found = 'gone'\nopen({str(seen)!r}, 'w').write(found)")
        self.wrapper("window", "after", [sys.executable, "-c", code])
        self.finish()
        return seen.read_text()

    def test_a_gate_runner_killed_with_sigkill_leaves_its_group_to_its_runs_wrapper(self) -> None:  # ARC-DEV-4079
        command, pid_file = self.gate_command(deaf=True)
        first = self.wrapper("export", "gates", ["sh", "-c", '"$@"; true', "sh", *command], cwd=REPO)
        member, runner = self.registered_gate(pid_file)
        os.kill(runner, signal.SIGKILL)
        self.assertEqual(self.after_gate(member), "gone")
        self.assertEqual(first.returncode, 0)
        self.assertEqual(list(run_queue.folder().glob("g-*.json")), [])

    def test_a_gate_group_whose_wrapper_and_runner_were_killed_is_ended_by_the_next_waiter(self) -> None:  # ARC-DEV-4079
        command, pid_file = self.gate_command(deaf=False)
        first = self.wrapper("export", "gates", command, cwd=REPO)
        member, runner = self.registered_gate(pid_file)
        self.until(lambda: any(item.get("childPid") == runner for item in self.live()))
        first.kill()
        first.wait()
        os.kill(runner, signal.SIGKILL)  # as `_expired` kills the export's group: the runner gets no SIGTERM to handle
        self.until(lambda: self.gone(runner))
        self.assertEqual(len(self.runs()), 1, "the run gave up its place while its gate's group lived")
        self.assertEqual(self.after_gate(member), "gone")
        self.assertEqual(list(run_queue.folder().glob("g-*.json")), [])

    def test_a_command_that_dies_by_a_signal_leaves_nothing_of_its_group_running(self) -> None:  # ARC-DEV-3774
        # The synthetic child tree: a build (the group's leader) with two worker nodes, one of them deaf to SIGTERM.
        # The leader dies by SIGKILL: for a crash signal macOS writes a report and shows a dialog over the owner's game.
        pid_file, ready = self.root / "nodes.pid", self.root / "ignoring"
        node = self.shell_wait("release-nodes")
        code = (f"({node}) & a=$!; (trap '' TERM; : > '{ready}'; {node}) & b=$!; "
                f"while [ ! -e '{ready}' ]; do sleep 0.05; done; echo $a $b > '{pid_file}'; kill -KILL $$")
        bystander = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(120)"], start_new_session=True)
        self.addCleanup(bystander.wait)
        self.addCleanup(bystander.kill)
        process = self.wrapper("dotnet", "signalled", ["sh", "-c", code])
        self.assertNotEqual(process.wait(HANG_GUARD_SECONDS), 0)
        for member in map(int, pid_file.read_text().split()):
            self.assertTrue(self.gone(member), member)
        self.assertIsNone(bystander.poll())
        self.assertEqual(run_queue.tickets(), [])

    def test_a_stopped_run_gives_up_its_place_only_when_its_whole_group_has_ended(self) -> None:  # ARC-DEV-3767
        command, pid_file = self.stubborn()
        first = self.wrapper("window", "stubborn", command)
        self.until(pid_file.exists)
        self.queued("window", "next", 0.1)
        self.said("next", "queued ticket=")
        first.send_signal(signal.SIGTERM)
        self.assertEqual(first.wait(HANG_GUARD_SECONDS), 128 + signal.SIGTERM)
        self.assertTrue(self.gone(int(pid_file.read_text())), "the wrapper ended before its command's group did")
        self.finish()
        self.assertIn("end next", self.events())

    def test_an_orphan_out_of_time_keeps_its_place_until_its_whole_group_has_ended(self) -> None:  # ARC-DEV-3767
        command, pid_file = self.stubborn()
        first = self.wrapper("window", "orphan", command, timeout="0.01", limit_gate=self.root / "never")
        self.until(lambda: pid_file.exists() and any(item.get("childPid") for item in self.live()))
        child = next(item["childPid"] for item in self.live())
        self.addCleanup(run_queue._signal_started_group, child, signal.SIGKILL)
        os.kill(first.pid, signal.SIGKILL)
        first.wait()
        member = int(pid_file.read_text())
        self.queued("window", "after", 0.1)
        self.finish()  # the member would wait for ever: `after` ran because the waiter killed it
        self.assertIn("end after", self.events())
        self.assertTrue(self.gone(member), "the next run started beside a member of the stopped one")

    def kill_during_grace(self, kind: str, command: list[str], member_file: Path) -> None:
        """Stop a wrapper, kill it while it waits for its group, and let the next run's waiter finish the stop."""
        first = self.wrapper(kind, "stopped", command)  # its limit is the kind's default: far past the guard
        self.until(lambda: member_file.exists() and any(item.get("childPid") for item in self.live()))
        child, member = next(item["childPid"] for item in self.live()), int(member_file.read_text())
        self.addCleanup(run_queue._signal_started_group, child, signal.SIGKILL)
        first.send_signal(signal.SIGTERM)
        self.until(lambda: any(item.get("stopping") for item in self.live()))
        first.kill()
        self.assertEqual(first.wait(HANG_GUARD_SECONDS), -signal.SIGKILL)  # killed in the grace, not after it
        self.assertFalse(self.gone(member), "the member ended before the wrapper was killed")
        self.queued(kind, "after", 0.1)
        self.finish()  # the member would wait for ever
        self.assertTrue(self.gone(member), "the next run started beside a member of the stopped one")

    def test_a_wrapper_killed_during_its_stop_leaves_the_stop_to_the_next_waiter(self) -> None:  # ARC-DEV-3783
        command, pid_file = self.stubborn()
        self.kill_during_grace("window", command, pid_file)
        self.assertEqual(run_queue.tickets(), [])

    def test_a_dotnet_wrapper_killed_during_its_stop_leaves_a_command_that_ignores_sigterm_to_a_waiter(self) -> None:
        # ARC-DEV-3783: a dotnet command does not hold the ticket's lock, and here it is the command itself that stays
        pid_file = self.root / "deaf.pid"
        code = f"trap '' TERM; echo $$ > '{pid_file}.new'; mv '{pid_file}.new' '{pid_file}'; {self.shell_wait('release')}"
        self.held("dotnet", "other")  # the other of the two dotnet places: `after` can only take the stopped run's
        self.assertEqual(run_queue.DOTNET_SLOTS, 2)
        self.started("other")
        first = self.wrapper("dotnet", "stopped", ["sh", "-c", code])
        self.until(lambda: pid_file.exists() and sum(1 for item in self.live() if item.get("childPid")) == 2)
        member = int(pid_file.read_text())
        self.addCleanup(run_queue._signal_started_group, member, signal.SIGKILL)
        first.send_signal(signal.SIGTERM)
        self.until(lambda: any(item.get("stopping") for item in self.live()))
        first.kill()
        self.assertEqual(first.wait(HANG_GUARD_SECONDS), -signal.SIGKILL)
        self.queued("dotnet", "after", 0.1)
        self.until(lambda: self.log.read_text().count("end after ") == 1)  # `other` still holds its place
        self.assertTrue(self.gone(member), "the next run started beside the command being stopped")
        self.release()
        self.finish()

    def test_a_stop_reaches_the_command_without_the_pause_of_an_interrupted_wait(self) -> None:  # ARC-DEV-3783
        ready = self.root / "ready"
        first = self.wrapper("window", "paused", ["sh", "-c", f": > '{ready}'; exec sleep 600"], preamble=LONG_INTERRUPT_PAUSE)
        self.until(lambda: ready.exists() and any(item.get("childPid") for item in self.live()))
        child = next(item["childPid"] for item in self.live())
        self.addCleanup(run_queue._signal_started_group, child, signal.SIGKILL)
        time.sleep(0.5)  # the wrapper is in its wait for the command
        first.send_signal(signal.SIGTERM)
        self.assertEqual(first.wait(HANG_GUARD_SECONDS), 128 + signal.SIGTERM)
        self.assertTrue(self.gone(child))

    def test_a_stop_recorded_while_the_run_is_ending_is_honoured(self) -> None:  # ARC-DEV-3767
        real = signal.signal
        landed: list[int] = []

        def restoring(number: int, handler):
            if not landed and getattr(signal.getsignal(number), "__name__", "") == "stop" \
                    and getattr(handler, "__name__", "") != "stop":
                landed.append(number)
                signal.raise_signal(signal.SIGTERM)  # reaches the run's own handler: it is not restored yet
            return real(number, handler)

        with patch.object(signal, "signal", restoring):
            code = run_queue.run("window", [sys.executable, "-c", "pass"])
        self.assertEqual((len(landed), code), (1, 128 + signal.SIGTERM))
        self.assertEqual(self.runs(), [])

    def test_a_stop_right_after_the_ticket_appears_is_recorded(self) -> None:  # ARC-DEV-3762
        seen: list[int] = []

        def after_enqueue() -> None:  # the first thing run does once its ticket is visible
            seen.append(len(self.runs()))
            signal.raise_signal(signal.SIGTERM)

        originals = {number: signal.getsignal(number) for number in run_queue.STOP_SIGNALS}
        with patch.object(run_queue.menubar, "ensure_running", after_enqueue):
            code = run_queue.run("window", [sys.executable, "-c", "pass"])
        self.assertEqual({number: signal.getsignal(number) for number in run_queue.STOP_SIGNALS}, originals)
        self.assertEqual((seen, code), ([1], 128 + signal.SIGTERM))  # the ticket was visible when the signal came
        self.assertEqual(self.runs(), [])
        entries = [json.loads(line) for line in (run_queue.folder() / "history.jsonl").read_text().splitlines()]
        self.assertEqual([item["exit"] for item in entries], [128 + signal.SIGTERM])
        self.assertIsNone(entries[0]["startedAt"])  # its command never started

    def handlers(self) -> dict[int, object]:
        return {number: signal.getsignal(number) for number in run_queue.STOP_SIGNALS}

    def test_a_stop_before_the_ticket_exists_does_not_wait_for_the_queue_lock(self) -> None:  # ARC-DEV-3762
        held, release = threading.Event(), threading.Event()

        def holder() -> None:  # another session keeps queue.lock
            with run_queue._QueueLock():
                held.set()
                release.wait(HANG_GUARD_SECONDS)

        thread = threading.Thread(target=holder)
        thread.start()
        self.assertTrue(held.wait(HANG_GUARD_SECONDS))
        guard = threading.Timer(HANG_GUARD_SECONDS, release.set)  # only so a regression ends instead of hanging
        guard.start()
        def send_when_installed() -> None:  # the run's handlers, not the default action, must meet the signal
            deadline = time.monotonic() + HANG_GUARD_SECONDS
            while getattr(signal.getsignal(signal.SIGTERM), "__name__", "") != "stop" and time.monotonic() < deadline:
                release.wait(0.001)
            signal.pthread_kill(threading.main_thread().ident, signal.SIGTERM)  # the thread that waits in flock

        signaller = threading.Thread(target=send_when_installed)
        originals = self.handlers()
        try:
            signaller.start()
            code = run_queue.run("window", [sys.executable, "-c", "pass"])
            self.assertTrue(not release.is_set(), "the stop waited for the lock")
        finally:
            release.set()
            guard.cancel()
            thread.join()
            signaller.join()
        self.assertEqual((code, self.handlers()), (128 + signal.SIGTERM, originals))
        self.assertEqual(self.runs(), [])

    def test_a_failing_log_sink_gives_the_place_up_and_restores_the_handlers(self) -> None:  # ARC-DEV-3762
        originals = self.handlers()

        def sink(_log: Path) -> None:
            raise OSError("sink failed")

        with self.assertRaises(OSError):
            run_queue.run("window", [sys.executable, "-c", "pass"], quiet=True, log_sink=sink)
        self.assertEqual((self.handlers(), self.runs()), (originals, []))

    def test_a_stop_recorded_before_a_failing_supervision_ends_the_command(self) -> None:  # ARC-DEV-3762
        pidfile = self.root / "child.pid"
        code_text = f"import os,time; open({str(pidfile)!r}, 'w').write(str(os.getpid())); time.sleep(600)"

        def failing(*_args, **_kwargs) -> int:
            deadline = time.monotonic() + HANG_GUARD_SECONDS
            while not (pidfile.exists() and pidfile.read_text()) and time.monotonic() < deadline:
                threading.Event().wait(0.01)
            signal.raise_signal(signal.SIGHUP)  # recorded only: the command is started
            raise OSError("supervision failed")

        with patch.object(run_queue, "_supervise", failing):
            code = run_queue.run("window", [sys.executable, "-c", code_text])
        self.assertEqual((code, self.runs()), (128 + signal.SIGHUP, []))
        with self.assertRaises(ProcessLookupError):
            os.kill(int(pidfile.read_text()), 0)  # its group was stopped, not left running

    def test_a_failing_enqueue_restores_the_handlers(self) -> None:  # ARC-DEV-3762
        originals = self.handlers()
        with patch.object(run_queue, "_enqueue", side_effect=OSError("no queue")), self.assertRaises(OSError):
            run_queue.run("window", [sys.executable, "-c", "pass"])
        self.assertEqual(self.handlers(), originals)

    def test_a_stop_recorded_before_a_failing_call_is_the_result(self) -> None:  # ARC-DEV-3762
        originals = self.handlers()

        def failing(_seq: int, _kind: str) -> Path:
            signal.raise_signal(signal.SIGHUP)  # recorded only: the ticket exists
            raise OSError("log failed")

        with patch.object(run_queue, "open_log", failing):
            code = run_queue.run("window", [sys.executable, "-c", "pass"], quiet=True)
        self.assertEqual((code, self.handlers(), self.runs()), (128 + signal.SIGHUP, originals, []))
        entries = [json.loads(line) for line in (run_queue.folder() / "history.jsonl").read_text().splitlines()]
        self.assertEqual([item["exit"] for item in entries], [128 + signal.SIGHUP])

    def test_a_finished_run_gives_up_its_place_without_waiting(self) -> None:  # ARC-DEV-3764
        events: list[str] = []
        real_supervise, real_unlink, real_sleep = run_queue._supervise, Path.unlink, time.sleep
        # ARC-DEV-5534: the sleep watch asks pmset at the end of a run. A loaded Mac collects it late, after its output is
        # closed, and subprocess then polls for it with the same time.sleep: this stand-in is always that late
        late_helper = ("/bin/sh", "-c", "exec >&- 2>&-; sleep 0.1")

        def supervise(*args, **kwargs):
            code = real_supervise(*args, **kwargs)
            events.append("command ended")
            return code

        def unlink(path: Path, *args, **kwargs):
            if path.name.startswith("t-"):
                events.append("ticket removed")
            return real_unlink(path, *args, **kwargs)

        def slept(seconds: float) -> None:
            if sys._getframe(1).f_globals["__name__"] == "subprocess":  # the wait for a helper, no pause of the queue's own
                real_sleep(seconds)
            else:
                events.append(f"sleep {seconds}")

        with patch.object(run_queue, "_supervise", supervise), patch.object(Path, "unlink", unlink), \
                patch.object(sleep_state, "STATE_COMMAND", late_helper), \
                patch.object(run_queue.time, "sleep", slept):
            code = run_queue.run("window", [sys.executable, "-c", "pass"], sleep=slept)
        self.assertEqual(code, 0)
        self.assertEqual(events[events.index("command ended"):], ["command ended", "ticket removed"])  # no wait between
        self.assertEqual(self.runs(), [])

    def test_a_stop_that_lands_inside_the_queue_lock_ends_the_wrapper(self) -> None:  # ARC-DEV-3824
        # not through self.wrapper: that looks at the queue, under the lock a deadlocked wrapper holds
        argv = [sys.executable, "-B", "-c", SIGNAL_IN_QUEUE_LOCK, str(REPO), str(ARCANUM), "run", "--kind", "window",
                "--start-within", "0", "--", sys.executable, "-c", "pass"]
        try:  # subprocess.run kills a wrapper that is still there at the guard
            result = subprocess.run(argv, capture_output=True, text=True, timeout=HANG_GUARD_SECONDS)
        except subprocess.TimeoutExpired:
            self.fail("the wrapper waits for the queue lock it holds")
        self.assertEqual(result.returncode, 128 + signal.SIGTERM, result.stderr)
        self.assertNotIn("start ticket=", result.stderr)  # the signal landed while it waited for its turn
        self.assertEqual(self.runs(), [])

    def test_a_stopped_waiter_leaves_the_queue(self) -> None:
        self.held("window", "a")
        self.started("a")
        waiter = self.queued("window", "gone", 0.1)
        self.queued("window", "b", 0.1)
        self.said("gone", "queued ticket=")  # a signal right after the ticket appears would still kill it outright
        waiter.send_signal(signal.SIGTERM)
        self.assertEqual(waiter.wait(HANG_GUARD_SECONDS), 128 + signal.SIGTERM)
        self.release()
        self.finish()  # b would wait for ever behind a ticket the stopped waiter left
        found = self.events()
        self.assertNotIn("start gone", found)
        self.assertGreaterEqual(found["start b"], found["end a"])

    def test_a_nested_run_uses_its_parents_place(self) -> None:
        inner = f"{sys.executable} -B {ARCANUM} run --kind window -- {sys.executable} -c pass"
        process = self.wrapper("window", "outer", ["sh", "-c", inner])
        self.assertEqual(process.wait(HANG_GUARD_SECONDS), 0)

    def test_a_nested_kind_the_parent_does_not_cover_is_refused(self) -> None:
        for outer, inner_kind in (("dotnet", "window"), ("window", "export")):
            inner = f"{sys.executable} -B {ARCANUM} run --kind {inner_kind} -- {sys.executable} -c pass"
            process = self.wrapper(outer, f"{outer}-{inner_kind}", ["sh", "-c", inner])
            self.assertEqual(process.wait(HANG_GUARD_SECONDS), 2, (outer, inner_kind))  # the inner ./arcanum refuses with exit 2

    def test_lanes_with_another_locale_and_time_zone_see_the_same_holder(self) -> None:
        self.held("window", "ru", environment={"LC_ALL": "ru_RU.UTF-8", "LANG": "ru_RU.UTF-8", "TZ": "Asia/Tokyo"})
        self.started("ru")
        with patch.dict(os.environ, {"LC_ALL": "C", "TZ": "UTC"}):
            self.assertTrue(run_queue.status()[0].startswith("running #"), run_queue.status())
        self.assertEqual(len(self.live()), 1)
        self.release()
        self.finish()

    def test_an_orphaned_godot_command_is_stopped_after_its_limit(self) -> None:
        # the first wrapper never enforces its limit itself, so however late it is killed the limit is left to the waiter
        first = self.wrapper("window", "orphan", ["sleep", "600"], timeout="0.01", limit_gate=self.root / "never")
        self.until(lambda: any(item.get("childPid") for item in self.live()))
        child = next(item["childPid"] for item in self.live())
        self.addCleanup(run_queue._signal_group, child, signal.SIGKILL)  # nothing else would end it if the test failed
        os.kill(first.pid, signal.SIGKILL)
        first.wait()
        self.queued("window", "after", 0.1)
        self.finish()  # the command would sleep far past the guard: `after` ran because the waiter stopped it
        self.assertIn("end after", self.events())
        self.until(lambda: self.gone(child))

    def test_numbering_survives_a_lost_counter(self) -> None:
        self.held("window", "a")
        self.started("a")
        (run_queue.folder() / "counter").write_text("")
        self.queued("window", "b", 0.1)
        self.assertEqual(sorted(item["seq"] for item in self.live()), [1, 2])
        self.release()
        self.finish()

    def folder(self, name: str) -> Path:
        path = self.root / name
        path.mkdir(exist_ok=True)
        return path

    def test_runs_of_different_checkouts_share_the_lanes_and_the_third_short_run_waits(self) -> None:
        # ARC-DEV-400: two short lanes and one heavy lane, side by side; the places of a lane are taken in order
        self.held("window", "a", cwd=self.folder("a"))
        self.started("a")
        self.held("window", "b", cwd=self.folder("b"))
        self.started("b")  # beside a, held until released
        self.queued("window", "c", 0.2, cwd=self.folder("c"))
        self.queued("window", "heavy", 0.2, cwd=self.folder("d"), estimate=500.0)
        self.until(lambda: "end heavy " in self.log.read_text())  # the heavy lane runs while a and b hold both short places
        self.assertNotIn("start c ", self.log.read_text())
        self.release()
        self.finish()
        found = self.events()
        self.assertLess(found["start b"], found["end a"])  # beside a
        self.assertLess(found["start heavy"], found["end a"])  # the heavy lane is its own
        self.assertGreaterEqual(found["start c"], min(found["end a"], found["end b"]))  # no third short place
        entries = [json.loads(line) for line in (run_queue.folder() / "history.jsonl").read_text().splitlines()]
        by_label = {item["label"]: item for item in entries}
        self.assertEqual(by_label["heavy"]["lane"], "heavy")
        self.assertEqual({by_label[name]["lane"] for name in "abc"}, {"short"})
        self.assertGreaterEqual(max(by_label[name]["peersStart"] for name in ("b", "heavy")), 1)

    def test_two_runs_of_one_checkout_do_not_run_at_once(self) -> None:
        folder = self.folder("same")
        self.held("window", "a", cwd=folder)
        self.started("a")
        self.queued("window", "b", 0.2, cwd=folder, estimate=500.0)
        self.release()
        self.finish()
        found = self.events()
        self.assertGreaterEqual(found["start b"], found["end a"])

    def test_the_rollback_variable_returns_to_one_godot_slot(self) -> None:
        off = {run_queue.LANES_ENV: "0"}
        self.held("window", "a", environment=off, cwd=self.folder("a"))
        self.started("a")
        self.queued("window", "b", 0.2, cwd=self.folder("b"))  # a wrapper with lanes: it still waits for the single-slot run
        self.release()
        self.finish()
        found = self.events()
        self.assertGreaterEqual(found["start b"], found["end a"])
        entries = [json.loads(line) for line in (run_queue.folder() / "history.jsonl").read_text().splitlines()]
        self.assertEqual({item["label"]: item["lane"] for item in entries}, {"a": "single", "b": "short"})

    def test_an_export_waits_for_the_running_lanes_and_runs_alone(self) -> None:
        self.held("window", "a", cwd=self.folder("a"))
        self.held("window", "heavy", cwd=self.folder("b"), estimate=500.0)
        self.started("a", "heavy")
        self.queued("export", "export", 0.3, cwd=self.folder("c"))
        self.release()
        self.finish()
        found = self.events()
        self.assertGreaterEqual(found["start export"], max(found["end a"], found["end heavy"]))

    def test_status_names_the_holder_and_the_waiters(self) -> None:
        self.held("window", "holder")
        self.started("holder")
        self.queued("window", "waiter", 0.1)
        lines = run_queue.status()
        self.assertTrue(lines[0].startswith("running #") and '"holder"' in lines[0], lines)
        self.assertTrue(lines[1].startswith("waiting #") and '"waiter"' in lines[1] and "behind #" in lines[1], lines)
        self.release()
        self.finish()
        history = run_queue.status(history=5)
        self.assertEqual(len(history), 2)
        self.assertIn("exit=0", history[0])

    def test_a_paused_queue_starts_no_waiting_run_until_resume(self) -> None:
        self.assertTrue(run_queue.set_paused(True, "test"))
        self.assertFalse(run_queue.set_paused(True, "test"))  # already set
        self.assertEqual(run_queue.pause_state()["by"], "test")
        process = self.queued("dotnet", "a", 0.1)
        self.until(lambda: len(self.runs()) == 1)
        time.sleep(1.5)  # several polls: it neither starts nor leaves
        self.assertIsNone(process.poll())
        self.assertFalse(self.log.exists())
        self.assertIsNone(self.runs()[0]["startedAt"])
        lines = run_queue.status()
        self.assertTrue(lines[0].startswith("PAUSED") and "--resume" in lines[0], lines)
        self.assertTrue(lines[1].startswith("waiting #") and lines[1].endswith("(paused)"), lines)
        self.assertTrue(run_queue.set_paused(False))
        self.assertFalse(run_queue.set_paused(False))
        self.finish()
        self.assertIn("end a", self.events())
        self.assertFalse(any(line.startswith("PAUSED") for line in run_queue.status()))

    def test_pause_lets_the_running_run_finish_and_holds_the_next(self) -> None:
        self.held("window", "a")
        self.started("a")
        run_queue.set_paused(True, "test")
        self.queued("window", "b", 0.1)
        self.until(lambda: any(item.get("startedAt") is None for item in self.runs()))
        self.release()
        self.until(lambda: "end a" in self.log.read_text())
        time.sleep(1.5)  # a gap far over the poll: b still waits for the resume
        self.assertNotIn("start b", self.log.read_text())
        run_queue.set_paused(False)
        self.finish()
        found = self.events()
        self.assertGreaterEqual(found["start b"], found["end a"])

    def test_the_pause_is_a_held_ticket_no_wrapper_can_read(self) -> None:
        # the contract that makes the pause bind wrappers of every version (ARC-DEV-033 counts a held unreadable ticket as a
        # running export): the file is not a ticket of this schema, it is locked, and the queue lists it as a running export
        run_queue.set_paused(True, "test")
        try:
            path = run_queue.pause_file()
            self.assertIsNone(run_queue._read_json(path))
            self.assertTrue(run_queue._locked(path))
            with run_queue._QueueLock():
                live = [item for _, item in run_queue.tickets(prune=True)]
            self.assertEqual([(item["kind"], item.get("paused")) for item in live], [("export", True)])
            self.assertIn("PAUSED", run_queue._describe(live[0]))
            other = {"seq": 7, "kind": "quick", "enqueuedAt": time.time(), "estimateSeconds": 15}
            self.assertEqual(run_queue.blocker(other, [*live, other])["paused"], True)
        finally:
            run_queue.set_paused(False)
        self.assertFalse(run_queue.pause_file().exists())

    def test_a_pause_nobody_holds_is_stale_and_does_not_pause(self) -> None:
        run_queue._open_folder()
        run_queue.pause_file().write_text('{"schema": "x"}')
        self.assertIsNone(run_queue.pause_state())
        with run_queue._QueueLock():
            self.assertEqual(run_queue.tickets(prune=True), [])
        self.assertFalse(run_queue.pause_file().exists())  # pruned like any dead ticket

    def test_a_nested_run_is_not_held_by_the_pause(self) -> None:
        inner = (f"while [ ! -e {self.root / 'release'} ]; do sleep 0.05; done; "
                 f"{sys.executable} -B {ARCANUM} run --kind window -- {sys.executable} -c pass")  # the nested run starts only on release
        process = self.wrapper("window", "outer", ["sh", "-c", inner])
        self.until(lambda: len(self.runs()) == 1 and self.runs()[0].get("startedAt"))
        run_queue.set_paused(True, "test")
        self.release()
        try:
            self.assertEqual(process.wait(HANG_GUARD_SECONDS), 0)  # a run holding a place keeps working: its nested run is not queued
        finally:
            run_queue.set_paused(False)

    # ARC-DEV-2272: the owner-is-playing mode with real wrappers
    def test_playing_holds_window_runs_while_headless_quick_and_dotnet_runs_go_on(self) -> None:
        self.assertTrue(run_queue.set_playing(True, 60.0, "test"))
        try:
            self.assertEqual(run_queue.playing_state()["by"], "test")
            window = self.queued("window", "w", 0.1)
            self.until(lambda: len(self.runs()) == 1)
            for kind in ("headless", "quick", "dotnet"):
                self.queued(kind, kind[0], 0.1)
            self.started("h", "q", "d")  # the runs without a window start and run, with the window run queued first
            time.sleep(1.5)  # several polls: the window run neither starts nor leaves
            self.assertNotIn("start w ", self.log.read_text())
            self.assertIsNone(window.poll())
            lines = run_queue.status()
            self.assertTrue(lines[0].startswith("PLAYING") and "--not-playing" in lines[0], lines)
            self.assertTrue(any(line.startswith("waiting #") and line.endswith("(owner playing)") for line in lines), lines)
        finally:
            self.assertTrue(run_queue.set_playing(False))
        self.finish()
        self.assertIn("end w", self.events())
        self.assertFalse(run_queue.playing_file().exists())
        self.assertFalse(any(line.startswith("PLAYING") for line in run_queue.status()))

    def test_a_waiting_window_run_says_the_owner_is_playing_and_starts_when_the_mode_ends(self) -> None:
        run_queue.set_playing(True, 60.0, "test")
        try:
            process = self.queued("window", "w", 0.1)
            self.said("w", "waiting-for=owner playing")  # it has looked at the queue while the mode was on (ARC-DEV-1633)
            self.assertIsNone(process.poll())
        finally:
            run_queue.set_playing(False)
        self.finish()
        stderr = (self.root / "w.stderr").read_text()
        self.assertEqual(process.returncode, 0, stderr)
        self.assertIn("./arcanum queue --not-playing", stderr)
        self.assertIn("end w", self.events())

    def test_the_mode_ends_by_itself_at_its_limit(self) -> None:
        run_queue.set_playing(True, 60.0, "test")
        process = self.queued("window", "w", 0.1)
        self.said("w", "waiting-for=owner playing")  # held first, so a slow start cannot miss the short limit below
        run_queue.set_playing(True, 0.04, "test")  # renewed: 2.4 s
        state = json.loads(run_queue.playing_file().read_text())  # as written: the limit may pass before it is read
        self.finish()  # starts once the limit has passed, nobody ended the mode
        self.assertEqual(process.returncode, 0)
        self.assertIn("end w", self.events())
        self.assertGreaterEqual(self.events()["start w"], state["until"] - 1.0)  # not before the limit
        self.assertIsNone(run_queue.playing_state())

    def test_a_window_run_already_holding_its_place_finishes_when_the_mode_starts(self) -> None:
        running = self.held("window", "a")
        self.started("a")
        run_queue.set_playing(True, 60.0, "test")
        try:
            self.release()
            self.assertEqual(running.wait(HANG_GUARD_SECONDS), 0)
        finally:
            run_queue.set_playing(False)

    def test_playing_again_renews_the_limit_and_ending_it_twice_is_harmless(self) -> None:
        run_queue.set_playing(True, 10.0, "test")
        first = run_queue.playing_state()["until"]
        self.assertTrue(run_queue.set_playing(True, 0, "test"))  # no limit
        try:
            state = run_queue.playing_state()
            self.assertIsNone(state["until"])
            self.assertGreater(first, state["since"])
            self.assertIn("no time limit", run_queue.playing_text(state))
        finally:
            self.assertTrue(run_queue.set_playing(False))
        self.assertFalse(run_queue.set_playing(False))
        with self.assertRaises(ValueError):
            run_queue.set_playing(True, -1)

    def test_a_playing_file_nobody_holds_is_stale(self) -> None:
        run_queue._open_folder()
        run_queue.playing_file().write_text(json.dumps({"schema": run_queue.SCHEMA, "seq": 0, "kind": "window", "playing": True}))
        self.assertIsNone(run_queue.playing_state())
        with run_queue._QueueLock():
            self.assertEqual(run_queue.tickets(prune=True), [])
        self.assertFalse(run_queue.playing_file().exists())

    @unittest.skipIf(run_queue._LIBPROC is None, "libproc is macOS only")
    def test_a_running_game_holds_window_runs_by_itself_and_releases_them_when_it_quits(self) -> None:
        """ARC-DEV-2291 acceptance: with the game running a queued window run waits (headless/quick/dotnet never do); when the game
        quits the window run starts within a minute."""
        program = build_game(self.root)
        os.environ[run_queue.GAME_ROOTS_ENV] = str(self.root / "game")  # the wrappers inherit it
        game = subprocess.Popen([str(program)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.processes.append(game)
        time.sleep(0.3)
        self.assertIsNone(game.poll(), "the stand-in game did not stay up")
        window = self.queued("window", "w", 0.1)
        self.until(lambda: len(self.runs()) == 1)
        for kind in ("headless", "quick", "dotnet"):
            self.queued(kind, kind[0], 0.1)
        self.started("h", "q", "d")  # the runs without a window go on
        time.sleep(1.5)
        self.assertNotIn("start w ", self.log.read_text())
        self.assertIsNone(window.poll())
        lines = run_queue.status()
        self.assertTrue(lines[0].startswith("PLAYING") and "quit the game" in lines[0], lines)
        self.assertTrue(any(line.startswith("waiting #") and line.endswith("(owner playing)") for line in lines), lines)
        self.assertFalse(run_queue.playing_file().exists())  # nothing was written for the mode
        game.kill()
        game.wait()
        self.finish()  # the cache (2 s) and the poll are all it waits for
        self.assertIn("end w", self.events())
        run_queue._GAME_CACHE.update(at=None)  # this process read the game a moment ago
        self.assertFalse(any(line.startswith("PLAYING") for line in run_queue.status()))

    def test_the_command_turns_the_mode_on_and_off_and_refuses_bad_combinations(self) -> None:
        def run(*args: str) -> subprocess.CompletedProcess:
            return subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", *args], capture_output=True, text=True,
                                  cwd=REPO, timeout=HANG_GUARD_SECONDS)
        try:
            asked = time.time()
            on = run("--playing", "--for", "30m")
            took = time.time() - asked
            self.assertEqual(on.returncode, 0, on.stderr)
            self.assertIn("no window run starts", on.stdout)
            minutes, seconds = map(int, re.search(r"ends in (\d+)m(\d\d)s", on.stdout).groups())
            self.assertTrue(1800 - took - 1 <= minutes * 60 + seconds <= 1800, (minutes, seconds, took))
            self.assertIn("PLAYING", on.stdout)  # the queue listing follows
            state = run_queue.playing_state()
            self.assertAlmostEqual(state["until"] - state["since"], 1800, delta=2)
        finally:
            off = run("--not-playing")
        self.assertEqual(off.returncode, 0, off.stderr)
        self.assertIn("window and solo runs start again", off.stdout)
        self.assertIsNone(run_queue.playing_state())
        self.assertIn("was not playing", run("--not-playing").stdout)
        self.assertEqual(run("--for", "1h").returncode, 2)  # --for goes with --playing
        self.assertEqual(run("--not-playing", "--for", "1h").returncode, 2)
        self.assertEqual(run("--pause", "--for", "5").returncode, 2)
        self.assertFalse(run_queue.pause_file().exists())  # refused before the pause was set
        self.assertEqual(run("--wait", "--playing").returncode, 2)
        self.assertNotEqual(run("--playing", "--pause").returncode, 0)  # one of the two
        self.assertNotEqual(run("--playing", "--for", "soon").returncode, 0)
        self.assertIsNone(run_queue.playing_state())
        self.assertFalse(run_queue.pause_file().exists())

    def test_wait_ignores_the_playing_mode(self) -> None:
        run_queue.set_playing(True, 60.0, "test")
        try:
            done = subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", "--wait"], capture_output=True, text=True,
                                  cwd=REPO, timeout=HANG_GUARD_SECONDS)
            self.assertEqual((done.returncode, done.stdout.strip()), (0, "queue empty"))
        finally:
            run_queue.set_playing(False)

    def waiter(self, *args: str) -> subprocess.Popen:
        return subprocess.Popen([sys.executable, "-B", str(ARCANUM), "queue", *args], stdout=subprocess.PIPE,
                                stderr=subprocess.PIPE, text=True, cwd=REPO)

    def test_wait_blocks_until_the_run_ends_and_exits_with_its_status(self) -> None:  # ARC-DEV-1983
        code = (f"import os, sys, time\n"
                f"while not os.path.exists({str(self.root / 'release')!r}): time.sleep(0.05)\n"
                f"sys.exit(3)")
        self.wrapper("window", "exits-three", [sys.executable, "-c", code])
        seq = self.runs()[0]["seq"]
        waiting = self.waiter("--wait", str(seq))
        self.processes.append(waiting)
        time.sleep(1.5)
        self.assertIsNone(waiting.poll(), "the waiter returned while the run was still going")
        self.release()
        out, err = waiting.communicate(timeout=HANG_GUARD_SECONDS)
        self.assertEqual(waiting.returncode, 3, out + err)
        self.assertIn("FAIL exit=3", out)
        self.assertIn(f"ticket={seq}", out)
        self.assertIn("log=", out)
        again = self.waiter("--wait", str(seq))  # a finished run answers from the history at once
        self.processes.append(again)
        out, _ = again.communicate(timeout=HANG_GUARD_SECONDS)
        self.assertEqual(again.returncode, 3, out)

    def test_wait_for_a_passing_run_prints_pass_and_exits_zero(self) -> None:
        run = self.held("quick", "passes")
        seq = self.runs()[0]["seq"]
        threading.Timer(1.0, self.release).start()
        done = subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", "--wait", str(seq)], capture_output=True, text=True,
                              cwd=REPO, timeout=HANG_GUARD_SECONDS)
        run.wait(HANG_GUARD_SECONDS)
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        self.assertTrue(done.stdout.startswith("PASS exit=0"), done.stdout)

    def test_wait_without_an_id_waits_until_the_queue_is_empty(self) -> None:
        self.held("window", "a")
        self.held("dotnet", "b")
        waiting = self.waiter("--wait")
        self.processes.append(waiting)
        time.sleep(1.5)
        self.assertIsNone(waiting.poll())
        self.release()
        out, err = waiting.communicate(timeout=HANG_GUARD_SECONDS)
        self.assertEqual(waiting.returncode, 0, out + err)
        self.assertIn("queue empty", out)
        self.assertEqual(self.runs(), [])
        done = subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", "--all"], capture_output=True, text=True,
                              cwd=REPO, timeout=HANG_GUARD_SECONDS)
        self.assertEqual((done.returncode, done.stdout.strip()), (0, "queue empty"))

    def test_wait_ignores_the_pause(self) -> None:
        run_queue.set_paused(True, "test")
        try:
            done = subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", "--wait"], capture_output=True, text=True,
                                  cwd=REPO, timeout=HANG_GUARD_SECONDS)
            self.assertEqual((done.returncode, done.stdout.strip()), (0, "queue empty"))
        finally:
            run_queue.set_paused(False)

    def test_wait_times_out_with_its_own_exit_code_and_leaves_the_run_alone(self) -> None:
        run = self.held("window", "slow")
        seq = self.runs()[0]["seq"]
        done = subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", "--wait", str(seq), "--timeout", "0.01"],
                              capture_output=True, text=True, cwd=REPO, timeout=HANG_GUARD_SECONDS)
        self.assertEqual(done.returncode, run_queue.WAIT_TIMEOUT_EXIT, done.stdout + done.stderr)
        self.assertIn("TIMEOUT", done.stdout)
        self.assertNotIn(done.returncode, (0, run_queue.TIMEOUT_EXIT, run_queue.WAIT_UNKNOWN_EXIT))
        self.assertIsNone(run.poll())  # the run is not stopped
        self.assertEqual([item["seq"] for item in self.runs()], [seq])
        self.release()
        self.assertEqual(run.wait(HANG_GUARD_SECONDS), 0)

    def test_wait_for_an_unknown_run_and_bad_arguments(self) -> None:
        def run(*args: str) -> subprocess.CompletedProcess:
            return subprocess.run([sys.executable, "-B", str(ARCANUM), "queue", *args], capture_output=True, text=True,
                                  cwd=REPO, timeout=HANG_GUARD_SECONDS)
        self.assertEqual(run("--wait", "424242").returncode, run_queue.WAIT_UNKNOWN_EXIT)
        self.assertNotEqual(run("--wait", "abc").returncode, 0)
        self.assertNotEqual(run("--wait", "0").returncode, 0)
        self.assertEqual(run("--timeout", "5").returncode, 2)  # --timeout without --wait
        self.assertEqual(run("--wait", "--pause").returncode, 2)
        self.assertEqual(run("--all", "--wait", "5").returncode, 2)
        self.assertFalse(run_queue.pause_file().exists())

    def test_stopping_a_tests_runs_ends_their_commands_before_its_folder_is_removed(self) -> None:  # ARC-DEV-3090
        self.held("window", "running")
        self.until(lambda: any(item.get("childPid") for item in self.live()))
        child = next(item["childPid"] for item in self.live())
        self.queued("window", "waiting", 0.1)
        self.stop_processes()  # no release: the held command ends only by being stopped
        with self.assertRaises(ProcessLookupError):  # its wrapper waited for it, so it is gone, not merely signalled
            os.kill(child, 0)
        self.assertEqual(self.runs(), [])

    def test_a_waiter_spawns_no_process_and_is_refused_inside_a_run(self) -> None:
        self.held("window", "watched")
        seq = self.runs()[0]["seq"]
        with patch.object(subprocess, "run", side_effect=AssertionError("spawned")), \
                patch.object(subprocess, "Popen", side_effect=AssertionError("spawned")), \
                patch("builtins.print"):
            self.assertEqual(run_queue.wait(seq, 0.0001, sleep=lambda _: None), run_queue.WAIT_TIMEOUT_EXIT)
        with patch.dict(os.environ, {run_queue.TICKET_ENV: str(seq)}):  # inside a queued run: refused, any target
            for target in (seq, None, seq + 1):
                with self.assertRaises(ValueError):
                    run_queue.wait(target)


if __name__ == "__main__":
    unittest.main()
