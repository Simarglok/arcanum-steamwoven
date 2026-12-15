"""ARC-DEV-4597: line up frame spikes, collections, memory and Godot errors from a game log.

Two inputs, read only, nothing written but the report on stdout:

- the resource line every run prints each 30 s (`ARC-DEV-1398 resources ...`, in `logs/godot.log`, in a Ctrl+B report's
  `log.txt` and as the `Resources` row of its `report.md`): `resources` lists the windows, flags the frame-time windows at or
  over `--spike-ms`, the gen1/gen2 counts that did not move inside such a window, and the Metal texture counter that
  underflowed (2^43 MiB, #3333) so its value is never read as memory;
- the measurement log of the ARC-DEV-4597 local scaffold (`ARC_CORR_LOG`, lines `HH:MM:SS.fff T [phase] KIND k=v ...`, its
  format in docs/research/perf-correlation-4597.md) and, beside it, the game log with the scaffold's slow-plan lines:
  `corr` sums the spikes per phase (what the frame spent: the game's update, the rest of the frame, collection pauses), the
  heaviest update sections, the allocation types, the slow NPC route plans next to each spike, the Godot errors per phase and
  the managed and process memory at the checkpoints after a forced full collection.

    python3 -B tools/local_dev/perf_correlate.py resources LOG_OR_REPORT_DIR... [--spike-ms 200]
    python3 -B tools/local_dev/perf_correlate.py corr CORR_LOG [--game-log GODOT_LOG] [--spike-ms 200]
"""
from __future__ import annotations

import argparse
from collections import Counter, defaultdict
from dataclasses import dataclass, field
from pathlib import Path
import re
import statistics
import sys

RESOURCE_PREFIX = "ARC-DEV-1398 resources"
# Godot's texture monitor on Metal: an unsigned underflow printed as 2^43 MiB (#3333).
INVALID_TEXTURE_MIB = 8796093022208.0
PAIR = re.compile(r"(\w+)=(\S+)")
CORR_LINE = re.compile(r"^(\d\d:\d\d:\d\d\.\d{3}) (\S+) \[([^\]]*)\] (\S+)(.*)$")
PLAN_LINE = re.compile(r"ARC-DEV-4597 corr plan (.*)$")


def pairs(text: str) -> dict[str, str]:
    return {key: value for key, value in PAIR.findall(text)}


def mib(value: str) -> float | None:
    try:
        return float(value.removesuffix("MiB"))
    except ValueError:
        return None


def seconds(clock: str) -> float:
    hours, minutes, rest = clock.split(":")
    return int(hours) * 3600 + int(minutes) * 60 + float(rest)


@dataclass(frozen=True)
class ResourceWindow:
    t: int
    fps: float
    frame_avg: float
    frame_p95: float
    frame_max: float
    gc: tuple[int, int, int]
    gc_live: float | None
    working_set: float | None
    texture_invalid: bool
    source: str = ""


def parse_resource_line(line: str) -> ResourceWindow | None:
    if RESOURCE_PREFIX not in line:
        return None
    values = pairs(line[line.index(RESOURCE_PREFIX):])
    try:
        t = int(values["t"].removesuffix("s"))
        frames = [float(part) for part in values.get("frameMs", "?").split("/")] if values.get("frameMs", "?") != "?" else [0.0, 0.0, 0.0]
        gc = tuple(int(part) for part in values["gc"].split("/"))
    except (KeyError, ValueError):
        return None
    if len(frames) != 3 or len(gc) != 3:
        return None
    return ResourceWindow(t, float(values.get("fps", "0")), frames[0], frames[1], frames[2], gc,  # type: ignore[arg-type]
                          mib(values.get("gcLive", "")), mib(values.get("workingSet", "")),
                          mib(values.get("texture", "")) == INVALID_TEXTURE_MIB)


def resource_windows(paths: list[Path]) -> list[ResourceWindow]:
    """The windows of the given logs or report folders, in time order. A window that a report folder's `report.md` and
    `log.txt` both hold (or two overlapping reports of one session) is kept once: the same reading is the same line."""
    found: dict[tuple, ResourceWindow] = {}
    for path in paths:
        files = (sorted(path.glob("*/report.md")) + sorted(path.glob("*/log.txt")) + sorted(path.glob("report.md"))
                 + sorted(path.glob("log.txt")) + sorted(path.glob("godot*.log"))) if path.is_dir() else [path]
        for file in files:
            for line in file.read_text(encoding="utf-8", errors="replace").splitlines():
                if (window := parse_resource_line(line)) is not None:
                    key = (window.t, window.gc, window.gc_live, window.working_set, window.frame_max)
                    found.setdefault(key, ResourceWindow(**{**window.__dict__, "source": str(file)}))
    return sorted(found.values(), key=lambda window: (window.t, window.gc))


def resources_report(windows: list[ResourceWindow], spike_ms: float) -> list[str]:
    out = [f"windows={len(windows)} spike-ms={spike_ms:g}"]
    if any(window.texture_invalid for window in windows):
        out.append("texture counter: 2^43 MiB in some windows (Metal underflow, #3333): not a memory reading")
    for index, window in enumerate(windows):
        flag = "SPIKE" if window.frame_max >= spike_ms else ""
        quiet = ""
        # Counts are compared only with the window just before (about 30 s earlier) of the same process: the latest
        # earlier window whose counts are none higher (a window of another session may share its t).
        previous = next((earlier for earlier in reversed(windows[:index]) if 0 < window.t - earlier.t <= 35
                         and all(window.gc[i] >= earlier.gc[i] for i in range(3))), None)
        if flag and previous is not None:
            moved = [window.gc[i] - previous.gc[i] for i in range(3)]
            quiet = f" gcDelta={moved[0]}/{moved[1]}/{moved[2]}" + (" (no gen1/gen2 in the window)" if moved[1] == 0 and moved[2] == 0 else "")
        out.append(f"t={window.t}s fps={window.fps:g} frameMs={window.frame_avg:g}/{window.frame_p95:g}/{window.frame_max:g} "
                   f"gcLive={window.gc_live if window.gc_live is not None else '?'} workingSet={window.working_set if window.working_set is not None else '?'}"
                   f"{' ' + flag if flag else ''}{quiet}")
    spikes = [window for window in windows if window.frame_max >= spike_ms]
    out.append(f"summary: {len(spikes)} of {len(windows)} windows at or over {spike_ms:g} ms"
               + (f", max {max(window.frame_max for window in spikes):g} ms" if spikes else ""))
    return out


@dataclass
class Phase:
    name: str
    start: float
    end: float = 0.0
    spikes: list[dict[str, str]] = field(default_factory=list)
    errors: Counter = field(default_factory=Counter)


@dataclass
class CorrRun:
    phases: list[Phase]
    checkpoints: list[tuple[str, dict[str, str]]]
    alloc: list[tuple[float, str]]
    plans: list[tuple[float, dict[str, str]]]


def parse_corr(lines: list[str], game_lines: list[str]) -> CorrRun:
    phases: list[Phase] = []
    checkpoints: list[tuple[str, dict[str, str]]] = []
    alloc: list[tuple[float, str]] = []
    plans: list[tuple[float, dict[str, str]]] = []

    def phase_for(name: str, at: float) -> Phase:
        if not phases or phases[-1].name != name:
            if phases:
                phases[-1].end = at
            phases.append(Phase(name, at))
        return phases[-1]

    for line in lines:
        match = CORR_LINE.match(line.rstrip("\n"))
        if not match:
            continue
        clock, _, phase_name, kind, rest = match.groups()
        at = seconds(clock)
        phase = phase_for(phase_name, at)
        phase.end = at
        if kind == "SPIKE":
            values = pairs(rest.split(" marks:")[0])
            values["at"] = clock
            values["marks"] = rest.split(" marks:")[1].strip() if " marks:" in rest else ""
            phase.spikes.append(values)
        elif kind == "GODOT-ERROR":
            values = pairs(rest)
            phase.errors[values.get("fn", "?")] += 1
        elif kind == "CHECKPOINT":
            name, _, tail = rest.strip().partition(" ")
            checkpoints.append((name, pairs(tail)))
        elif kind == "ALLOC-TYPES":
            alloc.append((at, rest.strip()))
    for line in game_lines:
        if match := PLAN_LINE.search(line):
            values = pairs(match.group(1))
            if "utc" in values:
                plans.append((seconds(values["utc"]), values))
    return CorrRun(phases, checkpoints, alloc, plans)


def corr_report(run: CorrRun, spike_ms: float) -> list[str]:
    out = []
    marks_total: Counter = Counter()
    for phase in run.phases:
        big = [s for s in phase.spikes if float(s.get("ms", 0)) >= spike_ms]
        spans = [float(s["ms"]) for s in big]
        game = sum(1 for s in big if float(s.get("proc", 0)) >= 0.5 * float(s["ms"]))
        paused = sum(1 for s in big if float(s.get("gcPause", 0)) >= 0.5 * float(s["ms"]))
        out.append(f"phase {phase.name}: {phase.end - phase.start:.0f}s spikes>={spike_ms:g}ms={len(big)}"
                   + (f" median={statistics.median(spans):.0f} max={max(spans):.0f} in-game-update={game} gc-pause-dominated={paused}" if big else "")
                   + (" errors=" + ",".join(f"{k}:{v}" for k, v in phase.errors.items()) if phase.errors else ""))
        for spike in big:
            for name, ms in re.findall(r"(\w+)=([\d.]+)ms", spike["marks"]):
                marks_total[name] += float(ms)
    if marks_total:
        out.append("update sections inside the spikes (ms summed): " + " ".join(f"{k}={v:.0f}" for k, v in marks_total.most_common(6)))
    spikes = [(seconds(s["at"]), s) for p in run.phases for s in p.spikes if float(s.get("ms", 0)) >= spike_ms]
    if run.plans and spikes:
        # A plan line is printed when the plan ends, inside the frame; the spike line comes at the next frame's start. So a
        # plan belongs to the first spike at or after it, within 1.5 s; each plan counts once.
        matched: Counter = Counter()
        starts = sorted(at for at, _ in spikes)
        hit: set[float] = set()
        for t, plan in run.plans:
            if float(plan.get("ms", 0)) < spike_ms / 2:
                continue
            following = next((at for at in starts if 0 <= at - t <= 1.5), None)
            if following is None:
                continue
            hit.add(following)
            matched[(plan.get("id", "?"), plan.get("kind", "?"), plan.get("to", "?"), plan.get("found", "?"))] += 1
        out.append(f"slow plans before spikes: {sum(matched.values())} plans before {len(hit)} of {len(spikes)} spikes:")
        out.extend(f"  {count}x id={key[0]} kind={key[1]} to={key[2]} found={key[3]}" for key, count in matched.most_common(8))
    for _, text in run.alloc[:3]:
        out.append("allocation types: " + text[:300])
    if run.checkpoints:
        first = run.checkpoints[0][1]
        out.append("checkpoints (after a forced full collection; delta to the first):")
        for name, values in run.checkpoints:
            def d(key: str) -> str:
                try:
                    return f"{float(values[key]):.0f}({float(values[key]) - float(first[key]):+.0f})"
                except (KeyError, ValueError):
                    return "?"
            out.append(f"  {name}: gcLive={d('gcLive')} footprint={d('footprint')} resident={d('resident')} video={d('video')}"
                       f" objects={values.get('objects', '?')} resources={values.get('resources', '?')} nodes={values.get('nodes', '?')}")
    return out


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    resources = sub.add_parser("resources")
    resources.add_argument("paths", nargs="+", type=Path)
    resources.add_argument("--spike-ms", type=float, default=200)
    corr = sub.add_parser("corr")
    corr.add_argument("log", type=Path)
    corr.add_argument("--game-log", type=Path)
    corr.add_argument("--spike-ms", type=float, default=200)
    args = parser.parse_args(argv)
    if args.command == "resources":
        lines = resources_report(resource_windows(args.paths), args.spike_ms)
    else:
        game = args.game_log.read_text(encoding="utf-8", errors="replace").splitlines() if args.game_log else []
        lines = corr_report(parse_corr(args.log.read_text(encoding="utf-8", errors="replace").splitlines(), game), args.spike_ms)
    print("\n".join(lines))
    return 0


if __name__ == "__main__":
    sys.exit(main())
