"""ARC-DEV-4150: the log watchdog.

Rules over a run log (a smoke stage's log or the owner's `godot.log` / a Ctrl+B report's `log.txt`) that flag script and world
patterns pointing to a defect, which were visible in the owner's log of 2026-12-05 but found only by hand (#4146: a destroyed
NPC's heartbeat ran 1,034 times; #4145: 13 refused talks). A line is read as written by the viewer, with or without the report's
timestamp prefix; a rule reads only the lines whose format it names, so a log without them has no hit.

Each rule has a threshold and a severity: `fail` (a smoke stage that hits it fails) or `warn` (named, never fails). The severity
of a rule that hits on clean main is lowered to `warn` in WARN_ONLY, with the issue, until the defect is fixed.

Limits: a rule sees only what the log prints. A heartbeat is logged only when it changes object states; a log that holds a
save load may show an object destroyed before the load and alive after it (the object-destroyed memory is reset at a process
start line, `ARC-DEV-047 build`, and at a built AI host line, `ARC-WORLD-092 ai-host map=`, not at a load).

Most rules are shared with the game's session counters (RULES, from the rules file). The game's counters see only the game's own
lines, so a rule over the engine's errors is a log rule (LOG_RULES): it lives here alone, and the rules file does not name it.
"""
from __future__ import annotations

import argparse
import json
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
import re
import subprocess
import sys
from typing import Callable, Iterable, Sequence

FAIL, WARN = "fail", "warn"
MAX_LINES_SHOWN = 3  # the first lines of a hit shown in its report line

RULES_FILE = Path(__file__).with_name("log_watchdog_rules.json")  # ARC-DEV-4315: shared with the viewer's session counters
_SPEC = json.loads(RULES_FILE.read_text(encoding="utf-8"))
MAX_WIDTH = _SPEC["maxWidth"]
DESTROYED, HEARTBEAT, REFUSED_TALK, CONVERSATION_OPENED, HOST_ERROR, PROCESS_START = (
    re.compile(_SPEC["patterns"][name]["regex"]) for name in ("destroyed", "heartbeat", "refusedTalk", "conversationOpened", "hostError", "processStart"))
# A new world (PROCESS_START): a process start, or a built AI host (a smoke process runs many stages, each in a fresh world where an
# object a script killed in the stage before is alive again; an owner log builds one at each map entry).
STATE_DESTRUCTIVE = tuple(_SPEC["destructiveChanges"])  # the changes whose repeat for one object is a defect (a toggle may repeat)


@dataclass(frozen=True)
class Hit:
    """One rule's finding: its name, severity, how many times the pattern occurred, and the first lines (numbers) that show it."""
    rule: str
    severity: str
    count: int
    what: str
    lines: tuple[int, ...]
    note: str = ""  # a hit read from a report's whole-session section: its first and last time, no log lines

    def format(self) -> str:
        if not self.lines and self.note:
            return f"{self.severity.upper()} {self.rule} x{self.count}: {self.what} ({self.note})"
        shown = ",".join(str(n) for n in self.lines[:MAX_LINES_SHOWN])
        return f"{self.severity.upper()} {self.rule} x{self.count}: {self.what} (log lines {shown}{',...' if len(self.lines) > MAX_LINES_SHOWN else ''})"


@dataclass(frozen=True)
class Rule:
    name: str
    severity: str
    threshold: int
    check: Callable[[Sequence[str], int, str], list[Hit]]
    doc: str


def _short(text: str) -> str:
    return text if len(text) <= MAX_WIDTH else text[:MAX_WIDTH - 3] + "..."


def heartbeat_after_destroy(lines: Sequence[str], threshold: int, severity: str) -> list[Hit]:
    """Rule `heartbeat-after-destroy` (fail, threshold 2): an object's heartbeat lines after its `object-destroyed` line.
    The heartbeat that asked for the destroy is logged right after the destroy line (one allowed), so a hit needs at least
    `threshold` = 2 heartbeat lines for one object after its destroy line. #4146 had 1,034."""
    destroyed: dict[str, int] = {}
    later: dict[str, list[int]] = {}
    for number, line in enumerate(lines, 1):
        if PROCESS_START.search(line):
            destroyed.clear()
            later.clear()
        elif (m := DESTROYED.search(line)):
            destroyed.setdefault(m.group(1), number)
        elif (m := HEARTBEAT.search(line)) and m.group(1) in destroyed:
            later.setdefault(m.group(1), []).append(number)
    return [Hit("heartbeat-after-destroy", severity, len(found),
                f"heartbeat of {obj[:24]}... ran {len(found)} times after its object-destroyed line {destroyed[obj]}",
                tuple(found))
            for obj, found in later.items() if len(found) >= threshold]


def repeated_destroy(lines: Sequence[str], threshold: int, severity: str) -> list[Hit]:
    """Rule `repeated-destroy` (fail, threshold 3): one object destroyed or killed again and again: the same object in
    `threshold` = 3 or more `object-destroyed` lines, or the same heartbeat (one NPC, same asker) asking the same Destroy or
    Kill of the same object in 3 or more heartbeat state lists. Different NPCs killing one target are not a repeat (three
    attackers of the 2026-12-05 log each asked to kill one critter)."""
    found: dict[tuple[str, str, str], list[int]] = {}
    for number, line in enumerate(lines, 1):
        if PROCESS_START.search(line):
            found.clear()
        elif (m := DESTROYED.search(line)):
            found.setdefault(("object-destroyed", "", m.group(1)), []).append(number)
        elif (m := HEARTBEAT.search(line)):
            for state in m.group(4).split(","):
                change, _, obj = state.partition(":")
                if change in STATE_DESTRUCTIVE and obj:
                    found.setdefault((change, m.group(1), obj), []).append(number)
    return [Hit("repeated-destroy", severity, len(numbers), f"{what} asked {len(numbers)} times for {obj[:24]}..." + (f" by {asker[:24]}..." if asker else ""),
                tuple(numbers))
            for (what, asker, obj), numbers in found.items() if len(numbers) >= threshold]


def repeated_refused_talk(lines: Sequence[str], threshold: int, severity: str) -> list[Hit]:
    """Rule `repeated-refused-talk` (warn, threshold 3): the same refusal reason of a dialog start for the same script in
    `threshold` = 3 or more lines (#4145: 13 refused talks on one follower). A warning: a smoke that tests a refusal asks for
    one or two, and a player may click a refused NPC more than once."""
    found: dict[tuple[str, str], list[int]] = {}
    for number, line in enumerate(lines, 1):
        if (m := REFUSED_TALK.search(line)):
            found.setdefault((m.group(1), m.group(2) or "-"), []).append(number)
    return [Hit("repeated-refused-talk", severity, len(numbers), f"dialog start refused {len(numbers)} times ({_short(reason)}) for script {script}",
                tuple(numbers))
            for (reason, script), numbers in found.items() if len(numbers) >= threshold]


def dialog_without_node(lines: Sequence[str], threshold: int, severity: str) -> list[Hit]:
    """Rule `dialog-without-node` (fail, threshold 1): a dialog window opened (the `conversation status=... phase=` line the
    viewer prints after it opens one) for a run whose conversation had ended or failed before it showed any node (phase Ended
    or Failed) with the status Started (another status is the viewer's own error panel): the player sees an empty window. The line is
    also printed when the window could not open (not seen in real logs). A start that shows nothing prints an empty phase and is not a hit."""
    found = [(n, m) for n, line in enumerate(lines, 1) if (m := CONVERSATION_OPENED.search(line)) and m.group(1) == "Started" and m.group(3) in ("Ended", "Failed")]
    if len(found) < threshold:
        return []
    return [Hit("dialog-without-node", severity, len(found), f"dialog window opened with phase {m.group(3)} ({_short(m.group(2))})", (n,))
            for n, m in found]


def swallowed_host_error(lines: Sequence[str], threshold: int, severity: str) -> list[Hit]:
    """Rule `swallowed-host-error` (warn, threshold 1): the session caught an error of its host (a script, a sink, a notice) and went on
    with its usual answer for that, so the player sees "the script did nothing" (#5903). One hit per hook, place in the session, kind of error
    and method that threw. A warning: a host may refuse by throwing; whether it is a defect is read from the log lines (they hold the message)."""
    found: dict[tuple[str, ...], list[int]] = {}
    for number, line in enumerate(lines, 1):
        if (m := HOST_ERROR.search(line)):
            found.setdefault(m.groups(), []).append(number)
    return [Hit("swallowed-host-error", severity, len(numbers), _short(f"{error} at {at} caught {len(numbers)} times (hook {hook} in {caller})"), tuple(numbers))
            for (hook, caller, error, at), numbers in found.items() if len(numbers) >= threshold]


FENCE_TIMEOUT = "engine-fence-timeout"
_FENCE = re.compile(r"ERROR: timeout waiting for fence")


def engine_fence_timeout(lines: Sequence[str], threshold: int, severity: str) -> list[Hit]:
    """Rule `engine-fence-timeout` (fail, threshold 1): Godot's Metal driver stopped waiting for the GPU and went on (#6725). It then
    writes over uploads the GPU has not read, so no picture or texture after the first such line can be trusted (#6722: torn ground)."""
    found = tuple(n for n, line in enumerate(lines, 1) if _FENCE.search(line))
    return [Hit(FENCE_TIMEOUT, severity, len(found), "timeout waiting for fence: pictures and textures after the first line cannot be trusted",
                found)] if len(found) >= threshold else []


_CHECKS: dict[str, Callable[[Sequence[str], int, str], list[Hit]]] = {
    "heartbeat-after-destroy": heartbeat_after_destroy, "repeated-destroy": repeated_destroy,
    "repeated-refused-talk": repeated_refused_talk, "dialog-without-node": dialog_without_node,
    "swallowed-host-error": swallowed_host_error}
# Severity, threshold and doc of each rule come from the shared rules file; the check of each is the function above.
RULES: tuple[Rule, ...] = tuple(Rule(r["name"], r["severity"], r["threshold"], _CHECKS[r["name"]], r["doc"]) for r in _SPEC["rules"])
# The rules only a log file can answer (ARC-DEV-6725): the engine's own errors, which the game's session counters do not see.
LOG_RULES: tuple[Rule, ...] = (
    Rule(FENCE_TIMEOUT, FAIL, 1, engine_fence_timeout, "the GPU was not waited for, what is drawn after it cannot be trusted (#6725)"),)
ALL_RULES = RULES + LOG_RULES
# Rules lowered from fail to warn because a stage hits them on clean main: rule name -> issue (empty at the start).
WARN_ONLY: dict[str, str] = {}


def check(lines: Iterable[str], rules: Sequence[Rule] = ALL_RULES, warn_only: dict[str, str] | None = None) -> list[Hit]:
    """The hits of every rule over the log's lines, in the rules' order."""
    warn_only = WARN_ONLY if warn_only is None else warn_only
    text = list(lines)
    # A host error's message is free text and may quote another line: such a line counts for its own rule only.
    others = ["" if HOST_ERROR.search(line) else line for line in text]
    hits: list[Hit] = []
    for rule in rules:
        severity = WARN if rule.name in warn_only else rule.severity
        hits.extend(rule.check(text if rule.check is swallowed_host_error else others, rule.threshold, severity))
    return hits


def check_file(path: Path, rules: Sequence[Rule] = ALL_RULES) -> list[Hit]:
    """The hits of a log file; an unreadable log raises OSError (a smoke step without a log has no file to pass)."""
    return check(path.read_text(encoding="utf-8", errors="replace").splitlines(), rules)


REPORT_SECTION = "## Log watchdog (whole session)"  # the heading the viewer writes into report.md (BugReportWriter.Markdown)
_CELL_SPLIT = re.compile(r"(?<!\\)\|")


def report_section_hits(report: str, warn_only: dict[str, str] | None = None) -> list[Hit] | None:
    """ARC-DEV-4315: the hits the game counted over the whole session and wrote into a report's `report.md`, or None for a report
    without the section (an older build). A clean session has the section with no table rows (an empty list). A row is
    `| rule | severity | count | subject | first UTC | last UTC |`; the rule's severity is the one in force now (WARN_ONLY)."""
    warn_only = WARN_ONLY if warn_only is None else warn_only
    lines = report.splitlines()
    if REPORT_SECTION not in lines:
        return None
    hits: list[Hit] = []
    for line in lines[lines.index(REPORT_SECTION) + 1:]:
        if line.startswith("## "):
            break
        if not line.startswith("|"):
            continue
        cells = [cell.strip().replace("\\|", "|").replace("\\\\", "\\") for cell in _CELL_SPLIT.split(line.strip().strip("|"))]
        if len(cells) != 6 or not cells[2].isdigit():  # the header and its rule line
            continue
        rule, severity, count, subject, first, last = cells
        hits.append(Hit(rule, WARN if rule in warn_only else severity, int(count), subject, (), f"whole session, first {first}, last {last}"))
    return hits


def combine(section: list[Hit] | None, window: list[Hit]) -> list[Hit]:
    """The whole-session hits of a report, then the hits of the log slice for the rules the section does not name (the slice is
    a part of the session: a rule the section counts is not counted twice)."""
    if section is None:
        return window
    named = {hit.rule for hit in section}
    return section + [hit for hit in window if hit.rule not in named]


def failing(hits: Sequence[Hit]) -> bool:
    return any(hit.severity == FAIL for hit in hits)


def summary(hits: Sequence[Hit]) -> list[str]:
    """One line per hit, then the totals line; `WATCHDOG clean` for no hit."""
    if not hits:
        return ["WATCHDOG clean"]
    counts = Counter(hit.rule for hit in hits)
    return [hit.format() for hit in hits] + [
        f"WATCHDOG {'FAIL' if failing(hits) else 'WARN'} " + ", ".join(f"{name}={n}" for name, n in counts.items())]


def configure(command: argparse.ArgumentParser) -> None:
    command.add_argument("log", nargs="*", help="a log to read (the owner's godot.log or a report's log.txt); default: the newest "
                         "report of the installed player build")
    command.add_argument("--rules", action="store_true", help="list the rules with their threshold and severity and stop")


def newest_report_log() -> Path | None:
    """The newest archived Ctrl+B report log of the macOS player package, if any."""
    for checkout in (Path(__file__).resolve().parents[2], _main_checkout()):  # a worktree has no artifacts/: the main checkout's
        root = checkout / "artifacts" / "packages" / "macos" / "reports" / "archive" if checkout else None
        logs = sorted(root.glob("*/log.txt")) if root is not None and root.is_dir() else []
        if logs:
            return logs[-1]
    return None


def _main_checkout() -> Path | None:
    """The first worktree of `git worktree list`, the owner's main checkout."""
    try:
        out = subprocess.run(["git", "-C", str(Path(__file__).resolve().parent), "worktree", "list", "--porcelain"],
                             capture_output=True, text=True, timeout=20).stdout
    except (OSError, subprocess.SubprocessError):
        return None
    first = out.split("\n", 1)[0]
    return Path(first.removeprefix("worktree ")) if first.startswith("worktree ") else None


def run(args: argparse.Namespace) -> int:
    if args.rules:
        for rule in ALL_RULES:
            print(f"{WARN if rule.name in WARN_ONLY else rule.severity:<4} {rule.name} threshold={rule.threshold}: {rule.doc}")
        return 0
    default = newest_report_log()
    paths = [(Path(p) / "report.md" if Path(p).is_dir() else Path(p)) for p in args.log] or ([default] if default else [])  # a report folder reads as its report.md
    if not paths:
        print("WATCHDOG no log given and no report found", file=sys.stderr)
        return 2
    unreadable = [path for path in paths if not path.is_file()]  # a report.md without a log.txt is read as its section alone
    if unreadable:
        print("WATCHDOG cannot read " + ", ".join(map(str, unreadable)), file=sys.stderr)
        return 2
    code = 0
    for path in paths:
        report = path if path.name == "report.md" else path.with_name("report.md")
        log = path if path.name != "report.md" else path.with_name("log.txt")
        section = report_section_hits(report.read_text(encoding="utf-8", errors="replace")) if report.is_file() else None
        hits = combine(section, check_file(log) if log.is_file() else [])
        if section is not None and (m := re.search(r"\((\d+) keys did not fit the bounded tables\)", report.read_text(encoding="utf-8", errors="replace"))):
            print(f"WATCHDOG {path}: {m.group(1)} keys or lines did not fit the game's counters: the counts may be too low")
        print(f"WATCHDOG {path}" + (" (whole-session section of the report)" if section is not None else ""))
        for line in summary(hits):
            print("  " + line)
        code = max(code, 1 if failing(hits) else 0)
    return code
