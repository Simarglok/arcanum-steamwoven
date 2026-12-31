"""ARC-DEV-5841: the merge turn (tools/local_dev/merge_turn.py): arrival order, the return, a silent holder, two at once."""
from __future__ import annotations

from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

from tools.local_dev import merge_turn, run_queue
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

REPO = Path(__file__).resolve().parents[2]
TAKE = "import sys; sys.path.insert(0, sys.argv[1]); from tools.local_dev import merge_turn; sys.exit(merge_turn.take(sys.argv[2]))"


class MergeTurnTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.base = Path(os.path.realpath(self.temp.name))
        env = patch.dict(os.environ, {"ARCANUM_LOCAL_HOME": str(self.base / "home")})
        env.start()
        self.addCleanup(env.stop)
        os.environ.pop(run_queue.TICKET_ENV, None)  # the root checks run this file inside a queued run
        self.lanes = {}
        for name in ("a", "b", "c"):
            lane = self.base / f"lane-{name}"
            (lane / ".git").mkdir(parents=True)
            (lane / ".git" / "HEAD").write_text(f"ref: refs/heads/ARC-DEV-{ord(name)}-x\n")
            self.lanes[name] = str(lane)
        self.said: list[str] = []

    def quiet(self, call, *args, **options):
        output = io.StringIO()
        with redirect_stdout(output):
            result = call(*args, **options)
        return result, output.getvalue()

    def take(self, name: str, **options) -> int:
        return self.quiet(merge_turn.take, self.lanes[name], say=self.said.append, **options)[0]

    def back(self, name: str) -> str:
        return self.quiet(merge_turn.give_back, self.lanes[name])[1]

    def start(self, name: str) -> subprocess.Popen:
        child = subprocess.Popen([sys.executable, "-B", "-c", TAKE, str(REPO), self.lanes[name]],
                                 stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.addCleanup(self.end, child)
        return child

    @staticmethod
    def end(child: subprocess.Popen) -> None:
        if child.poll() is None:
            child.kill()
        child.wait()

    def state(self) -> dict:
        with run_queue._QueueLock():
            return merge_turn._load()

    def edit(self, change) -> None:
        with run_queue._QueueLock():
            state = merge_turn._load()
            change(state)
            merge_turn._save(state)

    def holder(self) -> str | None:
        holder = self.state()["holder"]
        return holder["checkout"] if holder else None

    def line(self) -> list[str]:
        return [item["checkout"] for item in self.state()["waiting"]]

    def until(self, check) -> None:
        deadline = time.monotonic() + HANG_GUARD_SECONDS
        while not check():
            self.assertLess(time.monotonic(), deadline, "it never happened")
            time.sleep(0.02)

    def silence(self, seconds: float) -> None:
        """The holder was silent for `seconds` while a waiter watched."""
        self.edit(lambda state: state["holder"].update(seen=time.time() - seconds, looked=time.time()))

    def refuse(self, name: str, *files: str) -> str | None:
        return merge_turn.refusal(files or ("a.py",), self.lanes[name])[0]

    def test_the_turn_goes_round_in_arrival_order_and_a_waiter_wakes_at_the_return(self) -> None:
        self.assertEqual(self.take("a"), 0)
        self.assertEqual(self.take("a"), 0)  # asking again keeps it
        second = self.start("b")
        self.until(lambda: self.line() == [self.lanes["b"]])
        third = self.start("c")
        self.until(lambda: self.line() == [self.lanes["b"], self.lanes["c"]])
        shown = "\n".join(merge_turn.status(self.lanes["a"]))
        self.assertIn("held by ARC-DEV-97 (lane-a) [this checkout]", shown)
        self.assertLess(shown.index("waiting 1. ARC-DEV-98"), shown.index("waiting 2. ARC-DEV-99"))
        self.assertIn("given back; held by ARC-DEV-98 (lane-b)", self.back("a"))
        self.assertEqual(second.wait(HANG_GUARD_SECONDS), 0)
        self.assertIsNone(third.poll())
        self.back("b")
        self.assertEqual(third.wait(HANG_GUARD_SECONDS), 0)
        self.assertIn("free", self.back("c"))
        self.assertEqual(merge_turn.status(self.lanes["a"]), ["merge turn: free"])

    def test_two_checkouts_asking_at_once_get_it_one_after_the_other(self) -> None:
        children = {name: self.start(name) for name in ("a", "b")}
        self.until(lambda: self.holder() is not None and len(self.line()) == 1)
        first = next(name for name, lane in self.lanes.items() if lane == self.holder())
        other = "b" if first == "a" else "a"
        self.assertEqual(children[first].wait(HANG_GUARD_SECONDS), 0)
        self.assertIsNone(children[other].poll())
        self.back(first)
        self.assertEqual(children[other].wait(HANG_GUARD_SECONDS), 0)
        self.assertEqual(self.holder(), self.lanes[other])

    def test_a_silent_holder_loses_the_turn_and_is_told(self) -> None:
        self.take("a")
        self.silence(merge_turn.SILENT_SECONDS - 60)
        self.assertIsNotNone(self.refuse("b"))
        self.assertEqual(self.holder(), self.lanes["a"])
        self.silence(merge_turn.SILENT_SECONDS + 60)
        self.take("b")
        self.assertEqual(self.holder(), self.lanes["b"])
        self.assertIn("this checkout lost the merge turn", self.refuse("a") or "")
        self.assertIn("lost the merge turn", merge_turn.status(self.lanes["a"])[0])
        self.back("b")
        self.assertIn("now it is free", self.refuse("a") or "")  # main may have moved: it takes the turn again
        self.take("a")
        self.assertIn("lost the merge turn", self.said[-1])
        self.assertIsNone(self.refuse("a"))

    def test_a_silent_holder_keeps_a_turn_nobody_asks_for(self) -> None:
        self.take("a")
        self.silence(merge_turn.SILENT_SECONDS * 3)
        self.assertIn("silent for", merge_turn.status(self.lanes["b"])[0])
        self.assertEqual(self.holder(), self.lanes["a"])  # looking takes it from nobody
        self.assertIsNone(self.refuse("a"))
        self.assertIsNotNone(self.refuse("b"))  # and its own command was a sign of life

    def test_silence_nobody_watched_does_not_count(self) -> None:
        self.take("a")  # its run may have been killed a second ago, with no line in the history
        past = time.time() - merge_turn.SILENT_SECONDS * 3
        self.edit(lambda state: state["holder"].update(seen=past, looked=past))
        self.assertIsNotNone(self.refuse("b"))  # the first look starts the silence
        self.assertEqual(self.holder(), self.lanes["a"])
        self.assertGreater(self.state()["holder"]["seen"], past)
        self.silence(merge_turn.SILENT_SECONDS + 1)
        self.assertIsNone(self.refuse("b"))

    def test_a_pass_that_changes_nothing_writes_nothing(self) -> None:
        self.take("a")
        before = merge_turn.path().stat().st_ino
        for _ in range(3):
            self.assertIsNotNone(self.refuse("b"))
        self.assertEqual(merge_turn.path().stat().st_ino, before)

    def test_a_queued_run_or_one_that_just_ended_keeps_the_turn(self) -> None:
        self.take("a")
        with patch.object(run_queue, "tickets", return_value=[(Path("t"), {"seq": 1, "checkout": self.lanes["a"]})]):
            self.silence(merge_turn.SILENT_SECONDS * 2)
            self.assertIsNotNone(self.refuse("b"))
            self.assertEqual(self.holder(), self.lanes["a"])
        self.silence(merge_turn.SILENT_SECONDS * 2)
        history = run_queue.folder() / "history.jsonl"
        history.write_text(json.dumps({"cwd": self.lanes["a"], "endedAt": time.time() - 60}) + "\n")
        self.assertIsNotNone(self.refuse("b"))
        self.assertEqual(self.holder(), self.lanes["a"])
        self.silence(merge_turn.SILENT_SECONDS * 2)
        history.write_text(json.dumps({"cwd": self.lanes["b"], "endedAt": time.time()}) + "\n")  # another lane's run is no sign
        self.assertIsNone(self.refuse("b"))
        self.assertIsNone(self.holder())

    def test_the_sleep_of_the_mac_is_not_silence(self) -> None:
        self.take("a")
        self.silence(merge_turn.SILENT_SECONDS * 5)
        self.edit(lambda state: state.update(offset=state["offset"] - merge_turn.SILENT_SECONDS * 5))
        self.assertIsNotNone(self.refuse("b"))
        self.assertEqual(self.holder(), self.lanes["a"])

    def test_a_waiter_that_was_cut_off_keeps_its_place_but_holds_nobody_up(self) -> None:
        self.take("a")
        second = self.start("b")
        self.until(lambda: self.line() == [self.lanes["b"]])
        third = self.start("c")
        self.until(lambda: len(self.line()) == 2)
        self.end(second)
        self.assertIn("its command ended", "\n".join(merge_turn.status(self.lanes["a"])))
        again = self.start("b")
        self.until(lambda: self.state()["waiting"][0]["pid"] == again.pid)
        self.assertEqual(self.line(), [self.lanes["b"], self.lanes["c"]])
        self.end(again)
        self.back("a")
        self.assertEqual(third.wait(HANG_GUARD_SECONDS), 0)  # the free turn does not wait for a dead command
        self.assertEqual(self.line(), [self.lanes["b"]])
        self.edit(lambda state: state["waiting"][0].update(seen=time.time() - merge_turn.SILENT_SECONDS - 1))
        self.refuse("c")
        self.assertEqual(self.line(), [])

    def test_a_return_takes_a_waiting_checkout_out_of_the_line(self) -> None:
        self.take("a")
        child = self.start("b")
        self.until(lambda: self.line() == [self.lanes["b"]])
        self.assertIn("left the line", self.back("b"))
        self.assertEqual(child.wait(HANG_GUARD_SECONDS), 1)
        self.assertEqual(self.line(), [])
        self.assertIn("not held by this checkout; held by ARC-DEV-97", self.back("b"))

    def test_verify_refuses_only_another_holder_and_never_a_document(self) -> None:
        self.assertIsNone(self.refuse("b"))  # free: a lane that does not take the turn yet works as before
        self.take("a")
        self.assertIn("held by ARC-DEV-97 (lane-a)", self.refuse("b") or "")
        self.assertIsNone(self.refuse("b", "NOTES.md"))
        self.assertIsNotNone(self.refuse("b", "NOTES.md", "x.py"))
        self.assertIsNone(self.refuse("a"))

    def test_the_file_is_no_ticket_for_the_queue_and_a_broken_one_holds_nobody(self) -> None:
        self.take("a")
        with run_queue._QueueLock():
            self.assertEqual([item for _, item in run_queue.tickets() if not item.get("playing")], [])
        self.assertTrue(merge_turn.path().exists())
        merge_turn.path().write_text("{")
        self.assertEqual(self.take("b"), 0)

    def test_it_is_refused_inside_a_queued_run(self) -> None:
        with patch.dict(os.environ, {run_queue.TICKET_ENV: "7"}), self.assertRaises(ValueError):
            self.take("a")

    def test_the_launcher_has_the_command(self) -> None:
        done = subprocess.run([sys.executable, "-B", str(REPO / "arcanum"), "merge-turn"], capture_output=True, text=True, timeout=HANG_GUARD_SECONDS)
        self.assertEqual((done.returncode, done.stdout.strip()), (0, "merge turn: free"), done.stderr)


if __name__ == "__main__":
    unittest.main()
