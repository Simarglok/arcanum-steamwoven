"""ARC-DEV-7088: the runs each task still needs to be accepted, for `./arcanum queue` and the menu-bar app.

The rule is docs/workflow/toolchain.md#what-each-task-still-needs-arc-dev-7088. A task is a worktree of this repository on a branch with a task
code and changes against main. What it needs is told by its own checkout's code (task_runs_probe.py); this file adds what the launch queue, the
merge turn, the issue and the Orca card say, and keeps the answers in `tasks.json` of the queue folder. An answer is asked again only when the
worktree's files, main or its journal entries change. One refresh runs at a time, and nobody waits for it: the menu reads the file.

    python3 -B -m tools.local_dev.task_runs refresh     work it out anew and write the file (what the app and the queue start)
"""
from __future__ import annotations

from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
from typing import Any, Callable, Iterable, Mapping, Sequence

from . import github_tests, menubar, merge_turn, run_queue, smoke_history

SCHEMA = "arcanum-task-runs-v1"
FILE = "tasks.json"  # no name of a ticket (`t-*.json`), so no queue reads it as one
MARK = "merged-by-another.json"  # in the worktree's own git folder, so it goes with the worktree
ROOT = Path(__file__).resolve().parents[2]
PROBE = Path(__file__).with_name("task_runs_probe.py")
MAIN = "refs/remotes/origin/main"
PROBE_SECONDS, GIT_SECONDS = 60.0, 20.0
PROBES_AT_ONCE, GITHUB_AT_ONCE = 4, 4  # a probe of GitHub only waits for the network
GITHUB_AGAIN_SECONDS = 120.0  # a check with no pass yet is asked again after this long
ISSUE_SECONDS = 600.0  # the title and the state of an issue are read again after this long
RETRY_SECONDS = 300.0  # a worktree that could not be read is tried again after this long
STALE_SECONDS = 60.0  # `./arcanum queue` starts a refresh when the file is older
TITLE = 44
MEMBER = " " * 8  # before a task that stands below the one that joins it
# A task's branch: with the owner's prefix only when the code is in capitals, since Orca names the review worktrees Simarglok/arc-...
BRANCH = re.compile(r"^(?:arc|ARC)-[A-Za-z]+-\d+|/ARC-[A-Z]+-\d+")
CODE = re.compile(r"ARC-[A-Z]+-\d+", re.IGNORECASE)
JOINED = re.compile(r"-(?:train|group|stack)$")  # the names of docs/workflow/tasks.md#groups-and-stacks-of-game-tasks
Git = Callable[..., str]


def path() -> Path:
    return run_queue.folder() / FILE


def git(checkout: Path | str, *arguments: str) -> str:
    done = subprocess.run(("git", "--no-optional-locks", "-C", str(checkout), *arguments), capture_output=True, text=True, errors="replace",
                          stdin=subprocess.DEVNULL, check=False, timeout=GIT_SECONDS)
    if done.returncode != 0:
        raise ValueError(f"git {arguments[0]}: {(done.stderr.strip() or 'failed').splitlines()[0][:120]}")
    return done.stdout


@dataclass(frozen=True)
class Worktree:
    path: str
    head: str
    branch: str

    @property
    def code(self) -> str:
        return CODE.search(self.branch).group().upper()


def worktrees(root: Path = ROOT, read: Git = git) -> tuple[list[Worktree], dict[str, set[str]]]:
    """The worktrees on a task's branch, and the heads of the review worktrees by task code."""
    found, reviews = [], {}
    for block in read(root, "worktree", "list", "--porcelain").split("\n\n"):
        fields = dict(line.partition(" ")[::2] for line in block.splitlines())
        name, branch = fields.get("worktree", ""), fields.get("branch", "").removeprefix("refs/heads/")
        if "prunable" in fields or not fields.get("HEAD"):
            continue
        folder = Path(name).name
        if "review" in branch.lower() or "review" in folder.lower():
            if code := CODE.search(branch) or CODE.search(folder):
                reviews.setdefault(code.group().upper(), set()).add(fields["HEAD"])
        elif BRANCH.search(branch):
            found.append(Worktree(name, fields["HEAD"], branch))
    return found, reviews


def files_key(tree: Worktree, main: str, read: Git = git) -> tuple[str, bool]:
    """A key that changes with HEAD, main and every changed file of the worktree: what the probe's answer depends on, without reading the
    files. And whether the worktree has files that are not committed."""
    digest = hashlib.sha256(f"{tree.head} {main}".encode())
    status = read(tree.path, "status", "--porcelain", "-z", "--no-renames", "--untracked-files=all")
    digest.update(status.encode())
    for entry in filter(None, status.split("\0")):
        try:
            info = os.lstat(Path(tree.path) / entry[3:])
            digest.update(f"{info.st_mtime_ns} {info.st_size}".encode())
        except OSError:
            pass  # deleted: its status line says so
    return digest.hexdigest(), bool(status)


def probe(tree: str, *arguments: str) -> dict[str, Any]:
    """The worktree's own answer; a ValueError with a short word when it has none."""
    try:
        done = subprocess.run((sys.executable, "-B", str(PROBE), *arguments), cwd=tree, capture_output=True, text=True, errors="replace",
                              stdin=subprocess.DEVNULL, check=False, timeout=PROBE_SECONDS)
        if done.returncode == 0:
            return json.loads(done.stdout.splitlines()[-1])
        why = done.stderr.strip().splitlines()[-1] if done.stderr.strip() else f"exit {done.returncode}"
    except subprocess.TimeoutExpired:
        why = f"no answer in {PROBE_SECONDS:.0f} s"
    except (OSError, ValueError, IndexError) as error:
        why = str(error)
    raise ValueError(why[:120])


def read_issue(code: str) -> dict[str, Any]:
    done = subprocess.run(("gh", "issue", "view", code.rsplit("-", 1)[1], "--json", "title,state,labels"), cwd=ROOT, capture_output=True,
                          text=True, stdin=subprocess.DEVNULL, check=False, timeout=PROBE_SECONDS)
    if done.returncode != 0:
        raise ValueError((done.stderr.strip() or "gh failed").splitlines()[0][:120])
    value = json.loads(done.stdout)
    return {"title": value["title"], "state": value["state"], "labels": [label["name"] for label in value["labels"]]}


def read_cards() -> dict[str, str]:
    """path -> the status of the Orca card. None of them without Orca."""
    try:
        done = subprocess.run(("orca", "worktree", "list", "--json"), capture_output=True, text=True, stdin=subprocess.DEVNULL, check=False,
                              timeout=GIT_SECONDS)
        rows = json.loads(done.stdout)["result"]["worktrees"]
        return {row["path"]: "completed" if row.get("isArchived") else str(row.get("workspaceStatus") or "") for row in rows}
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired):
        return {}


def mark_path(checkout: Path | str) -> Path:
    return Path(git(checkout, "rev-parse", "--path-format=absolute", "--git-dir").strip()) / MARK


def set_mark(on: bool, checkout: Path | str = ROOT) -> None:
    """`./arcanum queue --with-group` and `--alone`: whether a joining worker runs the full set for this checkout."""
    mark = mark_path(checkout)
    if on:
        mark.write_text(json.dumps({"schema": SCHEMA, "since": time.time()}))
    else:
        mark.unlink(missing_ok=True)


def joiners(trees: Sequence[Worktree], ready: Callable[[Worktree], bool], main: str, read: Git = git) -> dict[str, str]:
    """path -> the code of the task that has merged this one's head into its branch (a group or a train). No joiner is a branch that only
    starts from this head or from a joined branch, nor one still being written that merged it because it needs it (not `ready`)."""
    joined: dict[str, tuple[int, str]] = {}
    for tree in trees:
        if not (ready(tree) or JOINED.search(tree.branch)):
            continue
        made = read(tree.path, "log", "-g", "--format=%H", f"refs/heads/{tree.branch}", "--").split()[-1:]  # the commit the branch was made from
        merged = set(read(tree.path, "rev-list", tree.head, f"^{main}", *(f"^{commit}" for commit in made)).split())
        merged -= set(read(tree.path, "rev-list", "--first-parent", f"{main}..{tree.head}").split())
        for other in trees:
            if other.code != tree.code and other.head in merged:
                joined[other.path] = min(joined.get(other.path, (len(merged), tree.code)), (len(merged), tree.code))
    return {name: code for name, (_, code) in joined.items()}


def step_seconds(entries: Iterable[Mapping[str, Any]]) -> dict[str, float]:
    """How long the newest passing run of each step took, in any checkout."""
    return {str(entry["step"]): float(entry["ranSeconds"]) for entry in entries
            if entry.get("exit") == 0 and not entry.get("custom") and isinstance(entry.get("ranSeconds"), (int, float))
            and not (entry.get("step") == "self-test" and entry.get("kind") != "window")}


def with_queue(runs: Sequence[Mapping[str, Any]], tickets: Sequence[Mapping[str, Any]], now: float) -> list[dict[str, Any]]:
    """The runs with what the queue does now: `running` or `waiting` over every state but `passed`, and the seconds left. A smoke whose
    stages all need one configuration is called `stages` alone, so that name means the first unfinished run of stages."""
    result = [dict(run) for run in runs]
    for ticket in tickets:
        name = str(ticket.get("label") or "").removeprefix("smoke ")
        open_runs = [run for run in result if run["state"] not in ("passed", "running", "waiting")]
        run = next((run for run in open_runs if run["name"] == name), None) or (
            next((run for run in open_runs if run["name"].startswith("stages")), None) if name == "stages" else None)
        if run is None:
            continue
        run["state"] = "running" if ticket.get("startedAt") else "waiting"
        if ticket.get("startedAt"):
            run["seconds"] = max(0.0, run["seconds"] - (now - ticket["startedAt"]))
    return result


WRITING = "writing"


def stage_of(tree: Worktree, turn: Mapping[str, Any], card: str, reviewed: bool) -> str:
    here = os.path.realpath(tree.path)
    holder = turn.get("holder")
    if holder and holder["checkout"] == here:
        return "final checks"
    place = next((index for index, item in enumerate(turn.get("waiting") or (), 1) if item["checkout"] == here), 0)
    if place:
        return f"waiting for the merge turn, place {place}"
    return "review" if reviewed or card == "in-review" else WRITING


WORDS = (("running", "running"), ("waiting", "waiting"), ("failed", "failed"), ("again", "to repeat"), ("todo", "to come"))


def duration(seconds: float) -> str:
    minutes = max(1, round(seconds / 60)) if seconds > 0 else 0
    return f"{minutes // 60}h{minutes % 60:02d}m" if minutes >= 60 else f"{minutes}m"


def counts(runs: Sequence[Mapping[str, Any]]) -> str:
    states = [run["state"] for run in runs]
    return ", ".join([f"{states.count('passed')} of {len(states)} passed", *(f"{states.count(state)} {word}" for state, word in WORDS if state in states)])


def github_text(checks: Mapping[str, str]) -> str:
    if not checks:
        return ""
    failed = list(checks.values()).count("failed")
    return f"GitHub {list(checks.values()).count('passed')} of {len(checks)}" + (f", {failed} failed" if failed else "")


def clip(text: str, limit: int = TITLE) -> str:
    return text if len(text) <= limit else text[:limit - 1].rstrip() + "…"


def shown(task: Mapping[str, Any], tickets: Sequence[Mapping[str, Any]], now: float) -> tuple[dict[str, str], float]:
    """One line of the list with its tooltip, and the seconds the Mac still needs for it."""
    mine = [ticket for ticket in tickets if run_queue.of_checkout(ticket, os.path.realpath(task["path"]))]
    runs = with_queue(task["runs"], mine, now)
    left = sum(run["seconds"] for run in runs if run["state"] != "passed")
    parts = [f"{task['code']}  {clip(task['title'])}"]
    if task["with"]:  # its runs stand in the line of the task that joins it
        group = task["with"] == MARK
        return {"text": ("" if group else MEMBER) + f"{parts[0]}  ·  {task['stage']}, merges with {'its group' if group else 'it'}",
                "tip": f"{task['path']}\nmerges with {'its group' if group else task['with']}, which runs the full set"}, 0.0
    if task["error"]:
        return {"text": "  ·  ".join([*parts, task["stage"], "cannot be read"]), "tip": f"{task['path']}\n{task['error']}"}, 0.0
    if task["docsOnly"]:
        parts += [task["stage"], "documents only, no runs"]
    else:
        parts += [task["stage"], counts(runs), f"{duration(left)} left" if left else "all runs passed"]
    words = {"passed": "passed", **dict(WORDS)}
    tip = [task["path"], *(f"{words[run['state']]}: {run['name']}" for run in runs), *(f"GitHub {words[state]}: {name}" for name, state in task["checks"].items())]
    return {"text": "  ·  ".join(filter(None, [*parts, github_text(task["checks"])])), "tip": "\n".join(tip)}, left


def listing(tasks: Sequence[Mapping[str, Any]], tickets: Sequence[Mapping[str, Any]], now: float) -> dict[str, Any]:
    rows = [shown(task, tickets, now) for task in tasks]
    total = sum(left for _, left in rows)
    return {"header": f"Tasks: {len(rows)}" + (f"  ·  runs left for the Mac: {duration(total)}, one after another" if total else "  ·  no runs left for the Mac"),
            "lines": [line for line, _ in rows]}


def live_tickets() -> list[dict[str, Any]]:
    with run_queue._QueueLock():
        return [ticket for _, ticket in run_queue.tickets() if not ticket.get("paused") and not ticket.get("playing")]


def load() -> dict[str, Any]:
    try:
        value = json.loads(path().read_text())
    except (OSError, ValueError):
        return {}
    return value if isinstance(value, dict) and value.get("schema") == SCHEMA else {}


def save(value: Mapping[str, Any]) -> None:
    """Under the lock of the refresh."""
    hidden = path().with_name(f".{FILE}.new")
    hidden.write_text(json.dumps(value, sort_keys=True))
    os.chmod(hidden, 0o600)
    os.replace(hidden, path())


def turn_state() -> dict[str, Any]:
    with run_queue._QueueLock():
        return merge_turn._load()  # a look: it is not settled and not saved


@dataclass(frozen=True)
class Sources:
    """Where a refresh reads; the tests give made-up ones."""
    root: Path = ROOT
    read: Git = git
    ask: Callable[..., dict[str, Any]] = probe
    issue: Callable[[str], dict[str, Any]] = read_issue
    cards: Callable[[], dict[str, str]] = read_cards
    tickets: Callable[[], list[dict[str, Any]]] = live_tickets
    turn: Callable[[], dict[str, Any]] = turn_state
    entries: Callable[[], list[Mapping[str, Any]]] = lambda: smoke_history.recent(smoke_history.FILE_KEEP)


def collect(before: Mapping[str, Any], sources: Sources = Sources(), now: float | None = None, github: bool = True) -> dict[str, Any]:
    """The whole list, without a question to GitHub's checks when `github` is off. `before` is the last one: its kept answers (`kept`, by worktree; `issues`, by code) stand while nothing changed."""
    now = time.time() if now is None else now
    trees, reviews = worktrees(sources.root, sources.read)
    main = sources.read(sources.root, "rev-parse", MAIN).strip()
    entries, tickets, turn, cards = sources.entries(), sources.tickets(), sources.turn(), sources.cards()
    newest = {str(entry.get("checkout")): entry.get("seq") for entry in entries}  # the last entry of each checkout stays
    took = step_seconds(entries)

    def issue(code: str) -> dict[str, Any]:
        old = (before.get("issues") or {}).get(code)
        if old and now - old["at"] < ISSUE_SECONDS:
            return old
        try:
            return {**sources.issue(code), "at": now}
        except (ValueError, KeyError, OSError, subprocess.TimeoutExpired):
            return {**(old or {"title": "", "state": "", "labels": []}), "at": now}

    unfinished: dict[str, bool] = {}

    def local(tree: Worktree) -> dict[str, Any]:
        old = (before.get("kept") or {}).get(tree.path) or {}
        key = ""
        try:
            files, dirty = files_key(tree, main, sources.read)
            unfinished[tree.path] = dirty
            key = f"{files} {newest.get(Path(tree.path).name)}"
            if old.get("key") == key and (not old["error"] or now - old["at"] < RETRY_SECONDS):
                return old
            return {"key": key, "at": now, "error": "", "answer": sources.ask(tree.path), "github": old.get("github") or {}}
        except (ValueError, OSError, subprocess.TimeoutExpired) as error:
            return {"key": key, "at": now, "error": str(error)[:120] or "no answer", "answer": old.get("answer"), "github": old.get("github") or {}}

    def checks(tree: Worktree, kept: dict[str, Any]) -> dict[str, Any]:
        """GitHub's answer for these files; a check that passed is not asked again."""
        files, old = kept["key"].split(" ")[0], kept["github"]
        known = old.get("checks") or {} if old.get("files") == files else {}
        passed = [name for name, state in known.items() if state == "passed"]
        if known and (len(passed) == len(known) or now - old["at"] < GITHUB_AGAIN_SECONDS):
            return old
        try:
            return {"files": files, "at": now, "checks": {**known, **sources.ask(tree.path, "github", *passed)}}
        except ValueError:
            return {"files": files, "at": now, "checks": known}

    with ThreadPoolExecutor(PROBES_AT_ONCE) as pool:
        issues = dict(zip(codes := sorted({tree.code for tree in trees}), pool.map(issue, codes)))

        def wanted(tree: Worktree) -> bool:
            """Neither finished nor parked."""
            known = issues[tree.code]
            return known["state"] != "CLOSED" and "status:blocked" not in known["labels"] and cards.get(tree.path) != "completed"

        trees = [tree for tree in trees if wanted(tree)]
        kept = dict(zip((tree.path for tree in trees), pool.map(local, trees)))
    trees = [tree for tree in trees if kept[tree.path]["error"] or kept[tree.path]["answer"]["files"]]
    with ThreadPoolExecutor(GITHUB_AT_ONCE) as pool:
        asked = [tree for tree in trees if github and not kept[tree.path]["error"] and not kept[tree.path]["answer"]["docsOnly"]]
        for tree, answer in zip(asked, pool.map(lambda tree: checks(tree, kept[tree.path]), asked)):
            kept[tree.path] = {**kept[tree.path], "github": answer}
    stages = {tree.path: stage_of(tree, turn, cards.get(tree.path, ""), tree.head in reviews.get(tree.code, ())) for tree in trees}
    try:
        joined = joiners(trees, lambda tree: stages[tree.path] != WRITING, main, sources.read)
    except (ValueError, OSError, subprocess.TimeoutExpired):
        joined = {}

    def in_line(tree: Worktree) -> bool:
        here = os.path.realpath(tree.path)
        return any(item and item["checkout"] == here for item in (turn.get("holder"), *(turn.get("waiting") or ())))

    def order(tree: Worktree) -> tuple[bool, int, int]:
        """Of two worktrees of one task the one in the merge line counts, then the one in the queue, then the one that ran last."""
        here = os.path.realpath(tree.path)
        return in_line(tree), sum(run_queue.of_checkout(ticket, here) for ticket in tickets), newest.get(Path(tree.path).name) or 0

    best: dict[str, Worktree] = {}
    for tree in trees:
        if tree.code not in best or order(tree) > order(best[tree.code]):
            best[tree.code] = tree
    tasks = []
    for code, tree in best.items():
        facts = kept[tree.path]
        answer, error = facts["answer"] or {}, facts["error"]
        said = facts["github"].get("checks") or {}
        stands = answer.get("checks") or {}
        joiner = joined.get(tree.path, "")
        if not joiner and not in_line(tree):
            try:
                joiner = MARK if mark_exists(tree, sources.read) else ""
            except (ValueError, OSError, subprocess.TimeoutExpired):
                pass
        tasks.append({"code": code, "path": tree.path, "error": error, "with": joiner,
                      "title": re.sub(r"^ARC-[A-Z]+(-\d+)?: *", "", issues[code]["title"]) or tree.branch, "docsOnly": bool(answer.get("docsOnly")),
                      "stage": stages[tree.path],
                      "runs": [{**run, "seconds": took.get(run["name"], run["seconds"])} for run in answer.get("runs") or ()],
                      "checks": {name: "passed" if stands.get(name) == "passed" and said.get(name) != "failed" else said.get(name, "todo")
                                 for name in github_tests.JOBS if name in stands or name in said}})
    places = [os.path.realpath(item["checkout"]) for item in (turn.get("holder"), *(turn.get("waiting") or ())) if item]
    tasks.sort(key=lambda task: (places.index(here) if (here := os.path.realpath(task["path"])) in places else len(places),
                                 task["stage"] != "review", int(task["code"].rsplit("-", 1)[1])))
    by_code = {task["code"]: task for task in tasks}
    for task in tasks:  # a train that another one has merged: all ride with the last one
        while (above := by_code.get(task["with"])) and above["with"] in by_code:
            task["with"] = above["with"]
        if above:
            task["stage"] = WRITING if unfinished.get(task["path"]) else "ready"  # its reviewed head is in the other branch
    tasks = [one for task in tasks if task["with"] not in by_code for one in (task, *(other for other in tasks if other["with"] == task["code"]))]
    return {"schema": SCHEMA, "at": now, "tasks": tasks, "kept": kept, "issues": issues, **listing(tasks, tickets, now)}


def mark_exists(tree: Worktree, read: Git = git) -> bool:
    return (Path(read(tree.path, "rev-parse", "--path-format=absolute", "--git-dir").strip()) / MARK).is_file()


def refresh(sources: Sources = Sources()) -> bool:
    """Work the list out and write it; False when another refresh is at work."""
    run_queue._open_folder()
    fd = os.open(run_queue.folder() / ".tasks.lock", os.O_RDWR | os.O_CREAT | os.O_CLOEXEC | os.O_NOFOLLOW, 0o600)
    try:
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            return False
        before = load()
        if not before:  # the first list: GitHub's job logs take a while, the runs of the Mac need not wait for them
            save(before := collect(before, sources, github=False))
        save(collect(before, sources))
        return True
    finally:
        os.close(fd)


def start_refresh(spawn: Callable[..., Any] = subprocess.Popen) -> bool:
    """A refresh in the background. Like the app it is not started under a test's own home (menubar.enabled)."""
    if not menubar.enabled():
        return False
    try:
        spawn([sys.executable, "-B", "-m", "tools.local_dev.task_runs", "refresh"], cwd=ROOT, start_new_session=True,
              stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, close_fds=True)
        return True
    except OSError:
        return False


def status(now: float | None = None) -> list[str]:
    """For `./arcanum queue`: the kept list with what the queue does at this moment. It never waits; an old list starts a refresh."""
    now = time.time() if now is None else now
    value = load()
    started = now - value.get("at", 0.0) > STALE_SECONDS and start_refresh()
    if not value:
        return ["Tasks: being worked out, ask again in a minute"] if started else []
    seen = listing(value["tasks"], live_tickets(), now)
    old = now - value["at"]
    return [seen["header"] + (f" (worked out {run_queue._age(old)} ago{', again now' if started else ''})" if old > STALE_SECONDS else ""),
            *(f"  {line['text']}" for line in seen["lines"])]


def main(arguments: Sequence[str]) -> int:
    if list(arguments) != ["refresh"]:
        print("usage: python3 -B -m tools.local_dev.task_runs refresh", file=sys.stderr)
        return 2
    os.nice(10)
    refresh()
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
