#!/usr/bin/env python3
"""Compares frame time and allocations of two commits in the player's build, in turn on one day (ARC-DEV-5905).

    scenario.py build COMMIT WORK/base      the measuring code on COMMIT as a local commit, and its export (queued)
    scenario.py settings                    a user folder of its own, cloned from the player's
    ./arcanum run --kind solo --take-focus --fullscreen --timeout 60 --estimate 1800 --start-within 0 -- \\
        python3 -B tools/load_scenario/scenario.py run WORK base control new --rounds 6
    scenario.py table WORK base control new
    scenario.py settings --delete

`control` is a copy of the base package (cp -cR WORK/base WORK/control): what it differs from the base by is the noise of the day.
Every round runs each side once, in turning order, after one whole run that is not counted. A run that something disturbed (`marked`) is marked as soon as
it ends, by this script and before its numbers are shown, and is repeated once after the last round; the table shows every run. The page is docs/verification/split-baselines.md.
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
SAMPLE, BUSY, BUSY_FOR = 2.6, 50, 5  # a look at the other processes every 2.6 s; over 50 % of a core for more than 5 s disturbs a run
DRAWING = ("WindowServer", "kernel_task")  # they work for the game's own frames: in the load, but no disturbance
JOBS = ("backupd", "xprotect", "mds", "mdworker", "mdbulkimport", "mdwrite", "corespotlight", "managedcorespotlight", "spotlight")  # Time Machine, XProtect, Spotlight
JOBS_BUSY = 20  # percent of a core for all JOBS together: they also load the disk, and Spotlight spreads its work over short processes
# Its place now and before ARC-DEV-6167. Left out of the local commit: packing a commit from before ARC-DEV-6220 would bake ITS kit list into the shared kit
KIT_TOOLS = ("tools/steamwoven_ui/kit/kit_install.py", "tools/steamwoven_ui/kit_install.py")
PHASES = "travel:60"
IDLE_AIM = 60  # frames a second the game aims at when nothing moves (FramePacingPolicy); it aims at the display's rate otherwise
SMALLER_IS_BETTER = ("median ms", "p95 ms", "cpu ms", "KiB/frame")
MEASURES = ("fps", *SMALLER_IS_BETTER)
SHOWN = ("fps", "median ms", "p95 ms", "p99 ms", "over 40 ms", "over 100 ms", "KiB/frame")  # of each single run; only MEASURES are judged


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
    git("update-index", "--force-remove", *KIT_TOOLS, env=environment)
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


def processes():
    """{pid: (seconds of processor time so far, name)} of every process now."""
    rows = subprocess.run(["ps", "-A", "-o", "pid=", "-o", "time=", "-o", "comm="], capture_output=True, text=True, env={**os.environ, "LC_ALL": "C"}).stdout.splitlines()
    return {int(row[0]): (seconds(row[1]), Path(row[2]).name) for line in rows if len(row := line.split(None, 2)) == 3}


def seconds(text):
    """The seconds of `1-02:03:04.50`, `123:04.50` or `0:04.50`."""
    days, _, clock = text.rpartition("-")
    total = 0.0
    for part in clock.split(":"):
        total = 60 * total + float(part)
    return total + 86400 * int(days or 0)


def loads(before, now, span, own):
    """[(percent of a core, pid, name)] of all other processes between two looks, the busiest first."""
    return sorted(((100 * (used - before.get(pid, (0, ""))[0]) / span, pid, name) for pid, (used, name) in now.items() if pid not in own), reverse=True)


def jobs(rows):
    """The percent of a core that the system's own background jobs (JOBS) take together."""
    return sum(cpu for cpu, _, name in rows if name.lower().startswith(JOBS))


def disturber(samples, last):
    """(percent, name) of a process that took over BUSY % of a core for more than BUSY_FOR seconds on end within the last `last` seconds, or None.
    The JOBS count together as one process, with JOBS_BUSY as their limit.
    A sample is (time, seconds since the one before it, loads)."""
    since = {}
    for at, span, rows in samples:
        if at - span < samples[-1][0] - last:
            continue
        busy = {pid: (cpu, name) for cpu, pid, name in rows if cpu > BUSY and name not in DRAWING}
        if (together := jobs(rows)) > JOBS_BUSY:
            busy["jobs"] = (together, "backup, XProtect and Spotlight together")
        since = {pid: since.get(pid, 0) + span for pid in busy}
        if long := [busy[pid] for pid, length in since.items() if length > BUSY_FOR]:
            return max(long)
    return None


def play(work, side, name, phases, slot):
    """One start of the game. Returns why the run is marked (also in `SIDE-NAME.mark`), or None for a clean one. The load of the other processes goes into
    `SIDE-NAME.load` as numbers only; their names are on the screen alone."""
    app, = (work / side).glob("macos/*.app/Contents/MacOS/*")
    written = SUPPORT / OWN / "logs/godot.log"
    written.unlink(missing_ok=True)
    environment = {**os.environ, "ARC_PERF_AUTOLOAD": slot, "ARC_PERF_SCRIPT": phases, "ARC_PERF_PROBE": "1", "ARC_PERF_UNCAPPED": "1"}
    log, begun, samples = work / f"{side}-{name}.log", time.monotonic(), []
    with log.with_suffix(".out").open("w") as out, log.with_suffix(".load").open("w") as load:
        load.write("second  all others %  over 5 %  busiest %  drawing %  backup, XProtect, Spotlight %\n")
        game = subprocess.Popen([str(app), "--render-thread", "separate", "--audio-driver", "Dummy", "--", "--skip-startup-movies", "--render-thread-restart"],
                                env=environment, stdout=out, stderr=subprocess.STDOUT)
        before, then = processes(), time.monotonic()
        while True:
            try:
                game.wait(SAMPLE)
                break
            except subprocess.TimeoutExpired:
                now, at = processes(), time.monotonic()
                rows = loads(before, now, at - then, {game.pid, os.getpid()})
                samples.append((at, at - then, rows))
                before, then = now, at
                rest = [row for row in rows if row[2] not in DRAWING]
                load.write(f"{at - begun:6.0f} {sum(row[0] for row in rest):13.0f} {sum(row[0] > 5 for row in rest):9} {rest[0][0]:10.0f} {sum(row[0] for row in rows if row[2] in DRAWING):10.0f} {jobs(rows):29.0f}\n")
                if len(samples) % 8 == 0:
                    print(f"  {side}-{name} beside it: " + ", ".join(f"{cpu:.0f} {name_}" for cpu, _, name_ in rows[:4]), flush=True)
                if at - begun > 600:
                    game.kill()
    # The game's own log, not its output: there another thread's line can cut a line of numbers.
    if written.exists():
        shutil.copy(written, log)
    why = marked(game.returncode, log.read_text(errors="replace") if log.exists() else "")
    if why is None and samples and (busy := disturber(samples, measured(phases) + 10)):
        why = f"{'the background jobs of the system' if busy[1].startswith('backup,') else 'another process'} took {busy[0]:.0f} % of a core for more than {BUSY_FOR} s"
        print(f"  {side}-{name}: it was {busy[1]}", flush=True)
    if why:
        log.with_suffix(".mark").write_text(why)
    print(f"RUN {side}-{name} exit={game.returncode} {'MARKED: ' + why if why else 'clean'} load={os.getloadavg()[0]:.1f}", flush=True)
    return why


def measured(phases):
    """The seconds of all phases of `walk:20,travel:60`: they are the end of a run, the start of the game before them is not measured."""
    return sum(float(phase.split(":")[1]) for phase in phases.split(","))


def marked(code, text):
    return f"the game ended with {code}" if code else refusal(text)


def turns(sides, rounds):
    """The sides of each round. An even number of sides: as many rounds as sides hold each side once in every place and each side once right after each other
    one; the rounds left over are an order and its reverse, so that the mean place stays the same. An odd number: another side starts each time, and every
    second group of rounds goes backwards, so that no side always follows the same one."""
    count = len(sides)
    if count % 2:
        return [[sides[(turn + (at if turn // count % 2 == 0 else -at)) % count] for at in range(count)] for turn in range(rounds)]
    first = [(at + 1) // 2 if at % 2 else -(at // 2) for at in range(count)]
    square = [[sides[(turn + step) % count] for step in first] for turn in range(count)]
    whole = rounds // count * count
    return [square[turn % count] for turn in range(whole)] + [square[turn // 2][::-1] if turn % 2 else square[turn // 2] for turn in range(rounds - whole)]


def run(work, sides, rounds, phases, slot, minutes=60):
    if os.environ.get("ARCANUM_WINDOWED_RUN"):  # a build from before the mark would ignore it, and the two would be measured in windows of different size
        raise SystemExit("the queue keeps this run's game in a window: start it with ./arcanum run --kind solo --take-focus --fullscreen")
    if old := sorted(p.name for side in sides for p in work.glob(f"{side}-*.log")):
        raise SystemExit(f"{work} holds the logs of an earlier block ({', '.join(old[:3])} ...): take another folder or move them away")
    begun = time.monotonic()
    play(work, sides[0], "warm", phases, slot)
    warm = work / f"{sides[0]}-warm.log"
    if warm.exists() and (why := held(warm.read_text(errors="replace"))):
        raise SystemExit(f"the block stops after its warm-up: {why}")

    def one(side, name):
        if locked():
            raise SystemExit("the screen is locked")
        time.sleep(10)
        return play(work, side, name, phases, slot)
    again = [(side, number) for number, order in enumerate(turns(sides, rounds), 1) for side in order if one(side, str(number))]
    left = []
    for side, number in again:
        late = time.monotonic() - begun > 60 * minutes
        if late:
            print(f"NOT REPEATED {side}-{number}: the block has had its {minutes} minutes", flush=True)
        if late or one(side, f"{number}r"):
            left.append(f"{side}-{number}")
    print(f"BLOCK {(time.monotonic() - begun) / 60:.0f} minutes, {len(again)} marked, without a clean run: {', '.join(left) or 'none'}", flush=True)
    return 1 if left else 0


def held(text):
    """Why the display and not the game set the pace of a phase, or None. The game aims at the display's rate while the hero walks and prints that aim with the
    frames of every second; without a limit it runs well past it, and no two seconds are alike. Half of a phase's seconds at that rate are a ceiling."""
    seconds = re.findall(r"PERF (\S+) t=\d+ fps=(\d+) pacing=(\d+)/", text)
    rate = max((int(aim) for _, _, aim in seconds), default=0)
    phases = re.findall(r"PERF phase (\S+) begin", text)
    if len(set(phases)) < len(phases):
        return "a phase ran twice, and its lines cannot be told apart"
    for phase in phases:
        paces = [int(fps) for name, fps, _ in seconds if name == phase]
        if not paces:
            return f"no frame rate by the second in {phase}"
        if rate <= IDLE_AIM:
            return f"the display's rate is not known: the game never aimed above {IDLE_AIM}, as it does when the hero walks with the window in focus"
        if 2 * sum(abs(fps - rate) <= 0.01 * rate for fps in paces) >= len(paces):
            return f"{phase} was held at the display's {rate} frames a second: look for a system dialog or another window over the game"
    return None


def refusal(text):
    """Why a log is no measurement, or None: every phase reported whole, to the end, with the window in focus."""
    phases = re.findall(r"PERF phase (\S+) begin", text)
    if "PERF done" not in text or not phases:
        return "the run did not reach its end"
    if lost := [int(n) for n in re.findall(r"PERF SUMMARY .* unfocused=(\d+)", text) if int(n)]:
        return f"the window was without focus in {sum(lost)} frames"
    if why := held(text):
        return why
    found = measures(text)
    missing = [f"{phase} {name}" for phase in phases for name in MEASURES if name not in found.get(phase, {})]
    return f"no value for {', '.join(missing)}" if missing else None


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
            for name, pattern in (("p99 ms", r" p99=([\d.]+)"), ("over 40 ms", r" n>40=(\d+)"), ("over 100 ms", r" n>100=(\d+)")):
                if more := re.search(pattern, line):
                    row[name] = float(more[1])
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
    logs = {side: {p.stem.rsplit("-", 1)[1]: p.read_text(errors="replace") for p in work.glob(f"{side}-[0-9]*.log")} for side in sides}
    marks = {(side, at): p.read_text() for side in sides for at in logs[side] if (p := work / f"{side}-{at}.mark").exists()}
    rounds = sorted((at for at in logs[sides[0]] if not at.endswith("r")), key=int)
    if len(rounds) < 2 or any({at for at in logs[side] if not at.endswith("r")} != set(rounds) for side in sides):
        raise SystemExit(f"each side needs the same rounds, at least two: { {s: sorted(r) for s, r in logs.items()} }")
    bad = [f"{side}-{at}: {why}" for side in sides for at in logs[side] if (side, at) not in marks and (why := refusal(logs[side][at]))]
    if bad:
        raise SystemExit("not judged, run the block again: " + "; ".join(bad))
    values = {side: {at: measures(text) for at, text in logs[side].items()} for side in sides}
    phases = sorted({phase for runs in values.values() for run in runs.values() for phase in run})
    print(f"| Phase | Round | Side | {' | '.join(SHOWN)} | Marked |\n|{' --- |' * (4 + len(SHOWN))}")
    for phase in phases:
        for at in [*rounds, *(f"{at}r" for at in rounds)]:
            for side in sides:
                if at in values[side]:
                    row = values[side][at].get(phase, {})
                    print(f"| {phase} | {at} | {side} | " + " | ".join(f"{row[name]:g}" if name in row else "-" for name in SHOWN) + f" | {marks.get((side, at), '')} |")
    clean = {side: {at: next((values[side][run] for run in (at, f"{at}r") if run in values[side] and (side, run) not in marks), None) for at in rounds} for side in sides}
    compare("Every run that something disturbed replaced by its repeat; a round without a clean run of both sides is left out", clean, phases)
    if marks:
        compare("As run, without the repeats: not judged by the limit, only to compare", {side: {at: values[side][at] for at in rounds} for side in sides}, phases)


def compare(title, runs, phases):
    """The table of the sides against the first one, from {side: {round: measures or None}}."""
    first, *others = runs
    print(f"\n{title}.\n\n| Phase | Measure | Side | Rounds | Difference from {first} | Limit 2 % |\n| --- | --- | --- | --- | --- | --- |")
    for phase in phases:
        for name in MEASURES:
            for side in others:
                pairs = [(b[phase][name], o[phase][name]) for at in runs[first] if (b := runs[first][at]) and (o := runs[side][at])
                         and name in b.get(phase, {}) and name in o.get(phase, {})]
                if len(pairs) < 2:
                    print(f"| {phase} | {name} | {side} | {len(pairs)} | - | not decided: more rounds |")
                    continue
                mean, error = difference(*zip(*pairs))
                print(f"| {phase} | {name} | {side} | {len(pairs)} | {mean:+.1f} % +- {error:.1f} | {verdict(name, mean, error)} |")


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
            one.add_argument("--minutes", type=int, default=60, help="no repeat of a marked run starts later than this")
    args = parser.parse_args()
    if args.command == "build":
        raise SystemExit(build(args.commit, args.folder))
    if args.command == "settings":
        settings(args.delete)
    elif args.command == "run":
        raise SystemExit(run(args.work.resolve(), args.sides, args.rounds, args.phases, args.slot, args.minutes))
    else:
        table(args.work, args.sides)


if __name__ == "__main__":
    main()
