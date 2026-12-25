"""ARC-DEV-5937: marked workspaces follow origin/main. A coordinator sits on a detached commit and changes no code; without this it
reads old code and old rules between its own refreshes.

    ./arcanum follow-main [status]   the marked workspaces: how far behind, the last move, why one stayed, whether the rules changed
    ./arcanum follow-main on|off     mark or unmark the workspace this runs in
    ./arcanum follow-main sync       fetch main once and move every marked workspace; `merge-turn return` starts it in the background

The mark is a file in the workspace's own git folder (`.git/worktrees/NAME/follow-main.json`), so it goes with the workspace. It also
keeps the last move, why the last sync did not move the workspace, and the commit at which its session last asked. It is read and
replaced under the launch queue's short lock. A workspace moves only when nothing can be lost and nothing runs in it (`_why_stay`);
git itself refuses to overwrite an untracked or ignored file. The rule is docs/workflow/orca.md#a-workspace-that-follows-main.
"""
from __future__ import annotations

import argparse
import fcntl
import json
import os
from pathlib import Path
import subprocess
import sys
import time
from typing import Any, Iterator

from . import run_queue

SCHEMA = "arcanum-follow-main-v1"
NAME = "follow-main.json"
ROOT = Path(__file__).resolve().parents[2]
MAIN = "refs/remotes/origin/main"
RULES = ("AGENTS.md", "CLAUDE.md", "docs/workflow", ".claude")
GIT_SECONDS = 120.0
FETCH_TRIES = 3  # another checkout may fetch at the same moment and hold the ref
FETCH_PAUSE_SECONDS = 2.0


def _git(checkout: Path, *arguments: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(["git", "--no-optional-locks", "-C", str(checkout), *arguments], capture_output=True, text=True, errors="replace",
                          stdin=subprocess.DEVNULL, check=False, timeout=GIT_SECONDS, env={**os.environ, "GIT_TERMINAL_PROMPT": "0"})


def _read(checkout: Path, *arguments: str) -> str:
    done = _git(checkout, *arguments)
    if done.returncode != 0:
        raise ValueError(f"git {arguments[0]} failed in {checkout}: {_first_line(done.stderr)}")
    return done.stdout.strip()


def _first_line(text: str) -> str:
    return next((line.strip() for line in text.splitlines() if line.strip()), "no message")[:200]


def _common(checkout: Path) -> Path:
    """The git folder every worktree of the repository shares."""
    return Path(_read(checkout, "rev-parse", "--path-format=absolute", "--git-common-dir"))


def _load(mark: Path) -> dict[str, Any] | None:
    try:
        value = json.loads(mark.read_text())
    except (OSError, ValueError):
        return None
    return value if isinstance(value, dict) and value.get("schema") == SCHEMA else None


def _save(mark: Path, state: dict[str, Any]) -> None:
    """Under the queue lock."""
    hidden = mark.with_name(f".{NAME}.new")
    hidden.write_text(json.dumps(state, sort_keys=True))
    os.replace(hidden, mark)


def _update(mark: Path, **changes: Any) -> None:
    """Under the queue lock. A workspace unmarked in the meantime stays unmarked."""
    state = _load(mark)
    if state is not None:
        _save(mark, {**state, **changes})


def _workspace_of(folder: Path) -> Path | None:
    """The workspace whose git folder is `folder`; None when it is gone (its folder was deleted, or now belongs to another)."""
    try:
        dot = folder / (folder / "gitdir").read_text().strip()  # an absolute path replaces the folder
        back = dot.read_text().strip()
        if back.startswith("gitdir:") and os.path.realpath(dot.parent / back[len("gitdir:"):].strip()) == os.path.realpath(folder):
            return Path(os.path.realpath(dot.parent))
    except (OSError, ValueError):
        pass
    return None


def marked(common: Path) -> Iterator[tuple[Path, Path]]:
    """(workspace, its mark) of every marked workspace; the mark of a gone one is removed."""
    for mark in sorted(common.glob(f"worktrees/*/{NAME}")):
        workspace = _workspace_of(mark.parent)
        if workspace is None:
            mark.unlink(missing_ok=True)
        elif _load(mark) is not None:
            yield workspace, mark


def _command_of(program: str, arguments: str) -> str | None:
    """How to name a process that is a launcher, dotnet, Godot or project tool command; None for every other one. It goes by the program
    and its script, never by the whole line: the command line of an agent holds its prompt, and that names all of them."""
    name = os.path.basename(program)
    if name == "dotnet" or name.lower().startswith("godot"):
        return name
    if not name.lower().startswith("python"):
        return None
    words = (arguments[len(program):] if arguments.startswith(program) else arguments.partition(" ")[2]).split()
    while words and words[0].startswith("-") and words[0] != "-m":
        if words[0] == "-c":
            return None
        del words[:2 if words[0] in ("-X", "-W") else 1]
    module = words[:1] == ["-m"]
    if module:
        del words[0]
    if not words or "follow-main" in words[1:2]:  # this command: another sync that waits for its turn
        return None
    script = os.path.basename(words[0])
    if script in ("arcanum", "arcanum-local") or module and script in ("unittest", "pytest") or words[0].startswith("tools.") or "/tools/" in f"/{words[0]}":
        return " ".join([script, *words[1:3]])
    return None


def _table(*arguments: str) -> dict[int, str]:
    done = subprocess.run(["ps", *arguments], capture_output=True, text=True, errors="replace", check=False, timeout=GIT_SECONDS)
    rows = (line.strip().partition(" ") for line in done.stdout.splitlines())
    return {int(pid): text.strip() for pid, _, text in rows if pid.isdigit()}


def _folders(pids: list[int]) -> dict[int, str]:
    """The working directory of each process that lives and tells it."""
    if Path("/proc/self/cwd").exists():
        found = {}
        for pid in pids:
            try:
                found[pid] = os.readlink(f"/proc/{pid}/cwd")
            except OSError:
                pass
        return found
    done = subprocess.run(["lsof", "-n", "-w", "-a", "-d", "cwd", "-p", ",".join(map(str, pids)), "-Fpn"], capture_output=True, text=True,
                          errors="replace", check=False, timeout=GIT_SECONDS)
    found, pid = {}, 0
    for line in done.stdout.splitlines():
        if line.startswith("p"):
            pid = int(line[1:])
        elif line.startswith("n"):
            found[pid] = line[1:]
    return found


def _lives(pid: int) -> bool:
    try:
        os.kill(pid, 0)
    except OSError:  # gone, or another user's
        return False
    return True


def _runs_in(workspace: Path) -> str | None:
    """The launcher, dotnet, Godot or tool command that runs in the workspace. The launch queue knows only the runs that have a ticket: a
    smoke between two of its tickets, or a test started by hand, is found here. What cannot be read counts as running."""
    programs = _table("-axww", "-o", "pid=,comm=")
    if os.getpid() not in programs:
        return "unknown: ps gave no list"
    programs = {pid: program for pid, program in programs.items() if pid != os.getpid() and _command_of(program, "x arcanum")}
    if not programs:
        return None
    pids = sorted(programs)
    lines = _table("-ww", "-o", "pid=,args=", "-p", ",".join(map(str, pids)))
    commands = {pid: (command, lines[pid]) for pid in pids if pid in lines and (command := _command_of(programs[pid], lines[pid]))}
    folders = _folders(sorted(commands)) if commands else {}
    inside = f"{workspace}{os.sep}"
    for pid, (command, line) in commands.items():
        if inside in line or f"{os.path.realpath(folders[pid]) if pid in folders else ''}{os.sep}".startswith(inside):
            return f"{command} (process {pid})"
        if pid not in folders and _lives(pid):
            return f"unknown: the folder of {command} (process {pid}) cannot be read"
    return None


def _why_stay(workspace: Path, folder: Path, head: str, target: str) -> str | None:
    """Why the workspace (its git folder is `folder`) is not moved from `head` to `target`; None when it may be. `_move` looks at the queue, the branch and the commit once more."""
    branch = run_queue.checkout_branch(str(workspace))
    if branch is not None:
        return f"it is on the branch {branch}"
    if _git(workspace, "merge-base", "--is-ancestor", head, target).returncode != 0:
        return f"its commit {head[:9]} is not in origin/main"
    if (folder / "BISECT_LOG").exists():  # git itself refuses during a merge or a rebase, not here
        return "a git bisect runs in it"
    changed = _read(workspace, "status", "--porcelain", "--untracked-files=no").splitlines()
    if changed:
        return f"changed tracked files: {changed[0].split(maxsplit=1)[-1]}" + (f" and {len(changed) - 1} more" if len(changed) > 1 else "")
    running = _runs_in(workspace)
    return f"a command runs in it: {running}" if running else None


def _move(workspace: Path, mark: Path, target: str) -> str:
    """Move one workspace, or keep why not. The result as a line."""
    head = _read(workspace, "rev-parse", "HEAD")
    why = None if head == target else _why_stay(workspace, mark.parent, head, target)
    with run_queue._QueueLock():  # no run gets a ticket between the last look and the move, which takes a fraction of a second
        if _load(mark) is None:
            return "no longer marked"
        if why is None and head != target:
            branch = run_queue.checkout_branch(str(workspace))
            if run_queue.checkout_busy(str(workspace)):
                why = "a run of it is in the launch queue"
            elif branch is not None:
                why = f"it is on the branch {branch}"
            elif _read(workspace, "rev-parse", "HEAD") != head:
                why = "its commit changed during the sync"
            else:
                done = _git(workspace, "switch", "--quiet", "--no-overwrite-ignore", "--detach", target)
                if done.returncode != 0:
                    why = f"git refused: {_first_line(done.stderr)}"
        now = time.time()
        if why is not None:
            _update(mark, stayed={"why": why, "at": now})
            return f"not moved: {why}"
        if head == target:
            _update(mark, stayed=None)
            return "up to date"
        _update(mark, stayed=None, moved={"from": head, "to": target, "at": now})
    return f"moved {head[:9]} -> {target[:9]}"


def _fetch(checkout: Path) -> str | None:
    """Fetch main; what went wrong, None when nothing."""
    for attempt in range(FETCH_TRIES):
        if attempt:
            time.sleep(FETCH_PAUSE_SECONDS)
        try:
            done = _git(checkout, "fetch", "--quiet", "--no-tags", "--no-write-fetch-head", "--no-auto-maintenance", "origin",
                        f"+refs/heads/main:{MAIN}")
        except subprocess.TimeoutExpired:
            return "no answer"
        if done.returncode == 0:
            return None
    return _first_line(done.stderr)


def sync(checkout: Path = ROOT) -> list[str]:
    """Fetch main once and move every marked workspace. Two syncs run one after another: the later one may see a newer main."""
    common = _common(checkout)
    with open(common / "follow-main.lock", "w") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        found = list(marked(common))
        if not found:
            return ["follow-main: no marked workspace"]
        failed = _fetch(common)
        target = _read(common, "rev-parse", MAIN)
        lines = []
        for workspace, mark in found:
            try:
                if failed is None:
                    result = _move(workspace, mark, target)
                else:
                    result = f"not moved: the fetch of main failed: {failed}"
                    with run_queue._QueueLock():
                        _update(mark, stayed={"why": f"the fetch of main failed: {failed}", "at": time.time()})
            except (OSError, ValueError, subprocess.SubprocessError) as error:  # one workspace never stops the others
                result = f"not moved: {_first_line(str(error))}"
                with run_queue._QueueLock():
                    if mark.parent.is_dir():
                        _update(mark, stayed={"why": _first_line(str(error)), "at": time.time()})
            lines.append(f"{workspace.name}: {result}")
        return lines


def start_sync(checkout: Path = ROOT, *, spawn: Any = subprocess.Popen) -> bool:
    """Start `sync` in the background when a workspace is marked; whether it was started. Never raises: the caller's result does not
    depend on it."""
    try:
        if not any(marked(_common(checkout))):
            return False
        spawn([sys.executable, "-B", str(checkout / "arcanum"), "follow-main", "sync"], cwd="/", start_new_session=True,
              stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, close_fds=True)
        return True
    except Exception:  # noqa: BLE001 - see above
        return False


def _own_mark(checkout: Path) -> Path:
    folder = Path(_read(checkout, "rev-parse", "--absolute-git-dir"))
    if folder.resolve() == _common(checkout).resolve():
        raise ValueError("this is the main checkout, not a workspace: it is never moved")
    return folder / NAME


def switch_on(checkout: Path = ROOT) -> str:
    mark = _own_mark(checkout)
    branch = run_queue.checkout_branch(str(checkout))
    if branch is not None:
        raise ValueError(f"this workspace is on the branch {branch}; only a detached one follows main: git switch --detach origin/main")
    head = _read(checkout, "rev-parse", "HEAD")
    with run_queue._QueueLock():
        if _load(mark) is not None:
            return "follow-main: already on for this workspace"
        _save(mark, {"schema": SCHEMA, "seen": head, "moved": None, "stayed": None})
    return "follow-main: on; this workspace moves to origin/main after every `merge-turn return` of any checkout"


def switch_off(checkout: Path = ROOT) -> str:
    mark = _own_mark(checkout)
    with run_queue._QueueLock():
        was = mark.exists()
        mark.unlink(missing_ok=True)
    return "follow-main: off for this workspace" if was else "follow-main: this workspace was not marked"


def _clock(at: float) -> str:
    return time.strftime("%Y-%m-%d %H:%M", time.localtime(at))


def _rules_line(workspace: Path, seen: str, head: str) -> str:
    done = _git(workspace, "diff", "--quiet", seen, head, "--", *RULES)
    if done.returncode == 0:
        return "rules: unchanged since its session last asked"
    span = f"git diff {seen[:12]}..{head[:12]} -- {' '.join(RULES)}"
    return f"rules CHANGED since its session last asked, read: {span}" if done.returncode == 1 else f"rules: cannot compare ({span})"


def status(checkout: Path = ROOT) -> list[str]:
    """The list. Only the workspace that asks has seen its rules then; a look from another one marks nothing."""
    me, lines, own = Path(os.path.realpath(checkout)), [], False
    for workspace, mark in marked(_common(checkout)):
        state = _load(mark)
        if state is None:
            continue
        head, target = _read(workspace, "rev-parse", "HEAD"), _read(workspace, "rev-parse", MAIN)
        behind = int(_read(workspace, "rev-list", "--count", "--first-parent", f"{head}..{target}"))
        lines.append(f"{workspace.name}{' [this workspace]' if workspace == me else ''}: at {head[:9]}, "
                     + (f"{behind} merge{'s' if behind != 1 else ''} behind origin/main" if behind else "not behind origin/main"))
        moved, stayed = state.get("moved"), state.get("stayed")
        if stayed and head != target:
            lines.append(f"  not moved at {_clock(stayed['at'])}: {stayed['why']}")
        lines.append(f"  last move: {moved['from'][:9]} -> {moved['to'][:9]} at {_clock(moved['at'])}" if moved else "  last move: none yet")
        lines.append(f"  {_rules_line(workspace, state['seen'], head)}")
        if workspace == me:
            own = True
            with run_queue._QueueLock():
                _update(mark, seen=head)
    if not own:
        lines.append("this workspace is not marked" + ("" if lines else ", nor is any other") + " (./arcanum follow-main on)")
    return lines


def configure(command: argparse.ArgumentParser) -> None:
    command.add_argument("action", nargs="?", choices=("status", "on", "off", "sync"), default="status",
                         help="status (default): the marked workspaces, how far behind, the last move, why one stayed and whether the rules "
                              "changed; on, off: mark or unmark this workspace; sync: fetch main and move the marked ones now")


def run(args: argparse.Namespace) -> int:
    if args.action == "on":
        print(switch_on())
    elif args.action == "off":
        print(switch_off())
    else:
        print("\n".join(sync() if args.action == "sync" else status()))
    return 0
