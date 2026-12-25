#!/usr/bin/env python3
"""Compares frame time and allocations of two commits in the player's build, in turn on one day (ARC-DEV-5905).

    scenario.py build COMMIT WORK/base      the measuring code on COMMIT as a local commit, and its export (queued)
    scenario.py settings                    a user folder of its own, cloned from the player's
    ./arcanum run --kind solo --take-focus --timeout 60 --estimate 1800 --start-within 0 -- \\
        python3 -B tools/load_scenario/scenario.py run WORK base control new --rounds 6
    scenario.py table WORK base control new
    scenario.py settings --delete

`control` is a copy of the base package (cp -cR WORK/base WORK/control): what it differs from the base by is the noise of the day.
Every round runs each side once, in turning order, after one whole run that is not counted. The page is docs/verification/split-baselines.md.
"""
import argparse
import json
import os
import re
import shutil
import statistics
import subprocess
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SUPPORT = Path.home() / "Library/Application Support"
PLAYER, OWN = "Arcanum Steamwoven Game", "Arcanum Steamwoven Perf5905"
APP, PROJECT = "TerrainViewerApp.cs", "src/Arcanum.Godot/project.godot"
SCAFFOLD = PROJECT.replace("project.godot", "TerrainViewerPerfRun.cs")  # exists only in the local commit
PHASES = "travel:60"
SMALLER_IS_BETTER = ("median ms", "p95 ms", "cpu ms", "KiB/frame")


def git(*args, **options):
    return subprocess.run(["git", *args], check=True, capture_output=True, text=True, cwd=ROOT, **options).stdout.strip()


def replaced(text, old, new):
    if text.count(old) != 1:
        raise SystemExit(f"the measuring code has no single place for: {old.strip()}")
    return text.replace(old, new)


def scaffolded(commit, index):
    """The local commit with the measuring code on `commit`; the client's main file is found by its name, wherever it lies."""
    commit = git("rev-parse", commit + "^{commit}")
    app = [p for p in git("ls-tree", "-r", "--name-only", commit, "src/Arcanum.Godot").splitlines() if p.endswith("/" + APP)]
    if len(app) != 1:
        raise SystemExit(f"{len(app)} files named {APP}")

    def read(path):
        return subprocess.run(["git", "show", f"{commit}:{path}"], check=True, capture_output=True, cwd=ROOT).stdout.decode()
    frame = "        ProbeFrame(delta);\n        PaceFrames();\n"
    files = {
        SCAFFOLD: (Path(__file__).parent / "measuring-code.txt").read_text(),
        app[0]: replaced(read(app[0]), frame, "        ProbeFrame(delta);\n        PerfRunTick();\n        PaceFrames();\n        PerfAfterPace();\n"),
        PROJECT: replaced(read(PROJECT), f'"{PLAYER}"', f'"{OWN}"'),
    }
    environment = {**os.environ, "GIT_INDEX_FILE": str(index)}
    git("read-tree", commit, env=environment)
    for path, text in files.items():
        blob = git("hash-object", "-w", "--stdin", input=text)
        git("update-index", "--add", "--cacheinfo", f"100644,{blob},{path}", env=environment)
    tree = git("write-tree", env=environment)
    Path(index).unlink()
    return git("commit-tree", tree, "-p", commit, "-m", f"TEMPORARY load scenario on {commit}, never push")


def build(commit, folder):
    folder = Path(folder).resolve()
    folder.parent.mkdir(parents=True, exist_ok=True)
    made = scaffolded(commit, folder.parent / "index")
    print("commit with the measuring code", made, flush=True)
    return subprocess.run(["./arcanum", "run", "--kind", "export", "--label", "load scenario package", "--", "python3", "-B", "tools/local_dev/package.py",
                           "mac", "--ref", made, "--no-fetch", "--no-smoke", "--output", str(folder)], cwd=ROOT).returncode


def settings(delete):
    own = SUPPORT / OWN
    if own.exists():
        shutil.rmtree(own)
    if delete:
        return
    subprocess.run(["cp", "-cRp", str(SUPPORT / PLAYER), str(own)], check=True)
    lines = (own / "arcanum.cfg").read_text().splitlines(True)
    for at, line in enumerate(lines):
        if line.startswith("launcher="):
            launcher = json.loads(line[len("launcher="):])
            launcher["showAtStart"], launcher["display"]["window"] = False, "fullscreen"
            lines[at] = "launcher=" + json.dumps(launcher, separators=(",", ":"), ensure_ascii=False) + "\n"
    (own / "arcanum.cfg").write_text("".join(lines))


def locked():
    return "CGSSessionScreenIsLocked" in subprocess.run(["ioreg", "-n", "Root", "-d1"], capture_output=True, text=True).stdout


def others(own):
    """The three busiest other processes now, as `percent name`."""
    rows = [r.split(None, 2) for r in subprocess.run(["ps", "-Aro", "pid=,%cpu=,comm="], capture_output=True, text=True).stdout.splitlines()[:6]]
    return ", ".join(f"{r[1]} {Path(r[2]).name}" for r in rows if len(r) == 3 and int(r[0]) != own)[:160]


def play(work, side, name, phases, slot):
    """One start of the game; True when it reported every phase. A line with the busiest other processes comes every 20 seconds."""
    app, = (work / side).glob("macos/*.app/Contents/MacOS/*")
    environment = {**os.environ, "ARC_PERF_AUTOLOAD": slot, "ARC_PERF_SCRIPT": phases, "ARC_PERF_PROBE": "1", "ARC_PERF_UNCAPPED": "1"}
    log, end = work / f"{side}-{name}.log", time.monotonic() + 600
    with log.open("w") as out:
        game = subprocess.Popen([str(app), "--render-thread", "separate", "--audio-driver", "Dummy", "--", "--skip-startup-movies", "--render-thread-restart"],
                                env=environment, stdout=out, stderr=subprocess.STDOUT)
        while True:
            try:
                game.wait(20)
                break
            except subprocess.TimeoutExpired:
                print(f"  {side}-{name} beside it: {others(game.pid)}", flush=True)
                if time.monotonic() > end:
                    game.kill()
    done = game.returncode == 0 and "PERF done" in log.read_text(errors="replace")
    print(f"RUN {side}-{name} exit={game.returncode} done={done} load={os.getloadavg()[0]:.1f}", flush=True)
    return done


def turns(sides, rounds):
    """The sides of each round, starting with another one each time."""
    return [[sides[(at + turn) % len(sides)] for at in range(len(sides))] for turn in range(rounds)]


def run(work, sides, rounds, phases, slot):
    good = play(work, sides[0], "warm", phases, slot)
    for number, order in enumerate(turns(sides, rounds), 1):
        for side in order:
            if locked():
                raise SystemExit("the screen is locked")
            time.sleep(10)
            good = play(work, side, str(number), phases, slot) and good
    return 0 if good else 1


def measures(text):
    """{phase: {measure: value}} of one log; the game prints decimals with the system's comma."""
    found = {}
    for line in re.sub(r"(\d),(\d)", r"\1.\2", text).splitlines():
        head = re.search(r"PERF SUMMARY (\S+) ", line)
        if not head:
            continue
        row = found.setdefault(head[1], {})
        if m := re.search(r" fps=([\d.]+) frame\[avg=\S+ p50=([\d.]+) p95=([\d.]+)", line):
            row.update({"fps": float(m[1]), "median ms": float(m[2]), "p95 ms": float(m[3])})
        if m := re.search(r" cpu\[avg=([\d.]+)", line):
            row["cpu ms"] = float(m[1])
        if m := re.search(r"allocKiB/frame=([\d.]+)", line):
            row["KiB/frame"] = float(m[1])
    return found


def difference(base, other):
    """Mean difference of the rounds in percent of the base, and twice its standard error."""
    percent = [100 * (o - b) / b for b, o in zip(base, other)]
    return statistics.mean(percent), 2 * statistics.stdev(percent) / len(percent) ** 0.5


def verdict(name, mean, error, limit=2.0):
    worse = mean if name in SMALLER_IS_BETTER else -mean
    return "over the limit" if worse - error > limit else "within the limit" if worse + error <= limit else "not decided: more rounds"


def table(work, sides):
    runs = {side: [measures(p.read_text(errors="replace")) for p in sorted(work.glob(f"{side}-[0-9]*.log"), key=lambda p: int(p.stem.rsplit("-", 1)[1]))] for side in sides}
    counts = {len(r) for r in runs.values()}
    if len(counts) != 1 or min(counts) < 2:
        raise SystemExit(f"each side needs the same number of rounds, at least two: { {s: len(r) for s, r in runs.items()} }")
    print("| Phase | Measure | Side | Difference from the base | Limit 2 % |\n| --- | --- | --- | --- | --- |")
    for phase, first in runs[sides[0]][0].items():
        for name in first:
            for side in sides[1:]:
                mean, error = difference(*([r[phase][name] for r in runs[s]] for s in (sides[0], side)))
                print(f"| {phase} | {name} | {side} | {mean:+.1f} % +- {error:.1f} | {verdict(name, mean, error)} |")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    one = commands.add_parser("build")
    one.add_argument("commit")
    one.add_argument("folder")
    commands.add_parser("settings").add_argument("--delete", action="store_true")
    for name in ("run", "table"):
        one = commands.add_parser(name)
        one.add_argument("work", type=Path)
        one.add_argument("sides", nargs="+")
        if name == "run":
            one.add_argument("--rounds", type=int, default=6)
            one.add_argument("--phases", default=PHASES)
            one.add_argument("--slot", default="slot0014")
    args = parser.parse_args()
    if args.command == "build":
        raise SystemExit(build(args.commit, args.folder))
    if args.command == "settings":
        settings(args.delete)
    elif args.command == "run":
        raise SystemExit(run(args.work.resolve(), args.sides, args.rounds, args.phases, args.slot))
    else:
        table(args.work, args.sides)


if __name__ == "__main__":
    main()
