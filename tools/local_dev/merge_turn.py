"""ARC-DEV-5841: the merge turn. Lanes merge one after another, so main does not move under a lane's final checks.

The rule is docs/workflow/tasks.md#merge-turn. A checkout takes the turn after its review passed and before its last merge
of `origin/main`, runs its final checks, merges and gives the turn back; the others wait in arrival order.

    ./arcanum merge-turn [status]    the holder, then who waits in order
    ./arcanum merge-turn take        block until this checkout holds the turn
    ./arcanum merge-turn return      give it back (after the merge, or when a check failed), or leave the line

One file, `merge-turn.json` in the launch queue's folder, holds the holder and the line for every checkout of the Mac. It is
read and replaced under the queue's own short lock (`run_queue._QueueLock`), and its name matches no pattern of the queue's
tickets, so an older checkout does not see it. There is no daemon: every command (and each pass of a waiter) first settles
the state. A holder is silent while its checkout has no queued or running ticket and gives no turn command; when somebody asks and the
silence passed SILENT_SECONDS, the turn goes to the first live waiter and the former holder is told at its next command.
"""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import time
from typing import Any, Callable, Sequence

from . import run_queue

SCHEMA = "arcanum-merge-turn-v1"
NAME = "merge-turn.json"
ROOT = Path(__file__).resolve().parents[2]
# Measured on the 63 merges of 2026-12-24/25 in the queue history: the longest silence between the last merge of main and
# the merge was 2.1 min (median 0.4, 95th percentile 1.2). Ten minutes is about five times the longest.
SILENT_SECONDS = 600.0
SEEN_SECONDS = 30.0  # a waiter refreshes the holder's last sign of life at most this often
CLOCK_STEP_SECONDS = 5.0
LOST_KEEP_SECONDS = 7 * 86400.0


def path() -> Path:
    return run_queue.folder() / NAME


def _load() -> dict[str, Any]:
    """The state; call under the queue lock. A file that is not this schema's JSON is an empty state: the replace below is
    atomic, so only a hand edit makes one, and a turn nobody can read must not hold every lane."""
    try:
        value = json.loads(path().read_text())
    except (FileNotFoundError, ValueError):
        value = None
    if not isinstance(value, dict) or value.get("schema") != SCHEMA:
        value = {}
    holder, waiting, lost = value.get("holder"), value.get("waiting"), value.get("lost")
    return {"schema": SCHEMA, "offset": value.get("offset"),
            "holder": holder if _entry(holder) else None,
            "waiting": [item for item in waiting if _entry(item)] if isinstance(waiting, list) else [],
            "lost": {key: item for key, item in lost.items() if isinstance(item, dict) and _number(item.get("at"))}
            if isinstance(lost, dict) else {}}


def _number(value: Any) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def _entry(value: Any) -> bool:
    return (isinstance(value, dict) and isinstance(value.get("checkout"), str) and _number(value.get("since"))
            and _number(value.get("seen")))


def _save(state: dict[str, Any]) -> None:
    hidden = run_queue.folder() / ".merge-turn.new"  # one name: only the lock's holder writes it, and a killed one leaves no litter
    hidden.write_text(json.dumps(state, sort_keys=True))
    os.chmod(hidden, 0o600)
    os.replace(hidden, path())


def name_of(checkout: str) -> str:
    """How a checkout is shown: the task code of its branch (else the branch), and its folder."""
    branch = run_queue.checkout_branch(checkout)
    code = run_queue.TASK_CODE.search(branch or "")
    title = code.group() if code else branch
    return f"{title} ({Path(checkout).name})" if title else Path(checkout).name


def _busy(checkout: str) -> bool:
    """Whether the checkout has a queued or running ticket. Under the queue lock."""
    return any(os.path.realpath(run_queue.checkout_of(ticket) or "/") == checkout for _, ticket in run_queue.tickets()
               if not ticket.get("paused") and not ticket.get("playing"))


def _last_end(checkout: str) -> float:
    """When the checkout's latest run ended, by the queue history; 0.0 when there is none."""
    try:
        lines = (run_queue.folder() / "history.jsonl").read_text(errors="replace").splitlines()
    except FileNotFoundError:
        return 0.0
    for line in reversed(lines):
        try:
            entry = json.loads(line)
        except ValueError:
            continue
        if isinstance(entry, dict) and _number(entry.get("endedAt")) \
                and os.path.realpath(run_queue._find_checkout(str(entry.get("cwd") or "/"))) == checkout:
            return float(entry["endedAt"])
    return 0.0


def _refresh(state: dict[str, Any], now: float) -> None:
    """Bring the holder's last sign of life up to date. Time the Mac slept is not silence: the difference between the wall
    clock and the monotonic clock (which stands still in sleep) moves then, and the silence starts again."""
    offset = now - time.monotonic()
    before, state["offset"] = state["offset"], offset
    holder = state["holder"]
    if holder is None:
        return
    if _number(before) and abs(offset - before) > CLOCK_STEP_SECONDS:
        holder["seen"] = now
    elif now - holder["seen"] >= SEEN_SECONDS:
        if _busy(holder["checkout"]):
            holder["seen"] = now
        elif now - holder["seen"] >= SILENT_SECONDS:
            holder["seen"] = min(now, max(holder["seen"], _last_end(holder["checkout"])))


def _waits(item: dict[str, Any]) -> bool:
    return run_queue._alive(item.get("pid"), item.get("pidStart"))


def settle(state: dict[str, Any], me: str, now: float) -> None:
    """One pass, under the queue lock, by a command of checkout `me`: refresh the holder, take the turn from a silent one, hand
    a free turn to the first live waiter. The holder's own command is a sign of life and never costs it the turn. A waiter
    whose process ended (a tool's time limit) keeps its place for SILENT_SECONDS, but no free turn waits for it."""
    _refresh(state, now)
    holder = state["holder"]
    for item in state["waiting"]:
        if _waits(item):
            if now - item["seen"] >= SEEN_SECONDS:
                item["seen"] = now
    state["waiting"] = [item for item in state["waiting"] if _waits(item) or now - item["seen"] < SILENT_SECONDS]
    state["lost"] = {key: item for key, item in state["lost"].items() if now - item["at"] < LOST_KEEP_SECONDS}
    if holder is not None and holder["checkout"] == me:
        holder["seen"] = now
    elif holder is not None and now - holder["seen"] >= SILENT_SECONDS:
        state["lost"][holder["checkout"]] = {"at": now, "silent": now - holder["seen"]}
        holder = state["holder"] = None
    if holder is None:
        first = next((item for item in state["waiting"] if _waits(item)), None)
        if first is not None:
            state["waiting"].remove(first)
            state["holder"] = {"checkout": first["checkout"], "since": now, "seen": now}
            state["lost"].pop(first["checkout"], None)


def _me(checkout: Path | str | None) -> str:
    return os.path.realpath(checkout or ROOT)


def lost_text(lost: dict[str, Any]) -> str:
    silent = lost.get("silent")
    return (f"this checkout lost the merge turn at {time.strftime('%H:%M', time.localtime(lost['at']))}: it had no queued or running "
            f"check and did not merge for {run_queue._age(silent if _number(silent) else SILENT_SECONDS)}; main may have moved since")


def take(checkout: Path | str | None = None, *, sleep: Callable[[float], None] = time.sleep,
         say: Callable[[str], None] = run_queue.say) -> int:
    """Block until this checkout holds the turn: 0. 1 when another command of the checkout took it out of the line."""
    if os.environ.get(run_queue.TICKET_ENV, "").isdigit():
        raise ValueError("this command runs inside a queued run's place: the holder's checks could wait for that place for ever; "
                         "take the merge turn outside the run")
    me, pid = _me(checkout), os.getpid()
    start = run_queue._process_start(pid)
    asked, last = False, None
    while True:
        with run_queue._QueueLock():
            now = time.time()
            state = _load()
            before = json.dumps(state, sort_keys=True)
            lost = state["lost"].get(me)
            mine = next((item for item in state["waiting"] if item["checkout"] == me), None)
            holds = state["holder"] is not None and state["holder"]["checkout"] == me
            left = asked and mine is None and not holds and lost is None
            if not left and not holds:
                if mine is None:
                    mine = {"checkout": me, "since": now, "seen": now, "pid": pid, "pidStart": start}
                    state["waiting"].append(mine)
                elif not _waits(mine):  # an earlier command of this checkout was cut off: its place is kept
                    mine.update({"pid": pid, "pidStart": start, "seen": now})
            settle(state, me, now)
            if json.dumps(state, sort_keys=True) != before:
                _save(state)
        if left:
            print("merge turn: this checkout left the line (./arcanum merge-turn return)", flush=True)
            return 1
        holder = state["holder"]
        if not asked and lost is not None:
            say(f"merge-turn note: {lost_text(lost)}")
        asked = True
        if holder is not None and holder["checkout"] == me:
            print(f"merge turn: held by this checkout since {time.strftime('%H:%M:%S', time.localtime(holder['since']))}. Merge a fresh "
                  "origin/main, run the final checks, merge the PR, then ./arcanum merge-turn return", flush=True)
            return 0
        ahead = next(index for index, item in enumerate(state["waiting"]) if item["checkout"] == me)
        shown = (holder["checkout"] if holder else None, ahead)
        if shown != last:
            say(f"merge-turn waiting ahead={ahead} held-by={name_of(holder['checkout']) if holder else 'nobody'}")
            last = shown
        sleep(run_queue.WAIT_POLL_SECONDS)


def give_back(checkout: Path | str | None = None) -> int:
    """Give the turn back, or leave the line. The next waiter has it when this returns."""
    me, now = _me(checkout), time.time()
    with run_queue._QueueLock():
        state = _load()
        held = state["holder"] is not None and state["holder"]["checkout"] == me
        waited = any(item["checkout"] == me for item in state["waiting"])
        lost = state["lost"].pop(me, None)
        if held:
            state["holder"] = None
        state["waiting"] = [item for item in state["waiting"] if item["checkout"] != me]
        settle(state, me, now)
        _save(state)
    if lost is not None:
        print(f"merge turn: {lost_text(lost)}", flush=True)
    text = "given back" if held else "left the line" if waited else "not held by this checkout"
    holder = state["holder"]
    print(f"merge turn: {text}; " + (f"held by {name_of(holder['checkout'])}" if holder else "free"), flush=True)
    return 0


def status(checkout: Path | str | None = None) -> list[str]:
    me, now = _me(checkout), time.time()
    with run_queue._QueueLock():
        state = _load()
        _refresh(state, now)  # shown, not saved: looking takes the turn from nobody and is no sign of life
    lines = [f"merge turn: {lost_text(state['lost'][me])}"] if me in state["lost"] else []
    holder = state["holder"]
    if holder is None:
        lines.append("merge turn: free")
    else:
        silent = now - holder["seen"]
        lines.append(f"held by {name_of(holder['checkout'])}{' [this checkout]' if holder['checkout'] == me else ''} for "
                     f"{run_queue._age(now - holder['since'])}"
                     + (f", silent for {run_queue._age(silent)} (the next one gets it after {run_queue._age(SILENT_SECONDS)})"
                        if silent >= 2 * SEEN_SECONDS else ""))
    for index, item in enumerate(state["waiting"], 1):
        lines.append(f"waiting {index}. {name_of(item['checkout'])}{' [this checkout]' if item['checkout'] == me else ''} for "
                     f"{run_queue._age(now - item['since'])}" + ("" if _waits(item) else " (its command ended; take again keeps the place)"))
    return lines


def refusal(files: Sequence[str], checkout: Path | str | None = None) -> tuple[str | None, str]:
    """For `smoke verify-pr`: why this checkout may not merge now (None: it may), and a line for the output. A docs-only
    diff (every file `*.md`) needs no turn. A free turn does not refuse, so a lane that does not use the turn yet works."""
    if all(name.endswith(".md") for name in files):
        return None, "merge turn: not needed (docs-only)"
    me, now = _me(checkout), time.time()
    with run_queue._QueueLock():
        state = _load()
        before = json.dumps(state, sort_keys=True)
        settle(state, me, now)
        if json.dumps(state, sort_keys=True) != before:
            _save(state)
    holder = state["holder"]
    if holder is not None and holder["checkout"] == me:
        return None, "merge turn: held by this checkout"
    text = f"held by {name_of(holder['checkout'])} for {run_queue._age(now - holder['since'])}" if holder else "free"
    if me in state["lost"]:
        why = f"{lost_text(state['lost'][me])}; now it is {text}"
    elif holder is not None:
        why = f"the merge turn is {text}"
    else:
        return None, "merge turn: free, not taken by this checkout (./arcanum merge-turn take before the last merge of origin/main)"
    return why, f"merge turn: {text}"


def configure(command: argparse.ArgumentParser) -> None:
    command.add_argument("action", nargs="?", choices=("status", "take", "return"), default="status",
                         help="status (default): the holder and who waits; take: block until this checkout holds the turn, in arrival "
                              "order; return: give it back after the merge or when a check failed, or leave the line")


def run(args: argparse.Namespace) -> int:
    try:
        if args.action == "take":
            return take()
        if args.action == "return":
            return give_back()
        for line in status():
            print(line)
        return 0
    except KeyboardInterrupt:
        return 130
