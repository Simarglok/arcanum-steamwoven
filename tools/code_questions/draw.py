#!/usr/bin/env python3
"""Draws the merged tasks from which the code-finding questions are written (ARC-DEV-5905).

The rule, fixed before anybody read a task:
1. Population: first-parent merges of the baseline commit in the 30 days before the end date whose
   subject carries a game code (ARC-DEV and ARC-RES are left out: tools and research decide no behaviour).
2. Area: a merge belongs to an area when it adds lines to C# files of that area which still exist at the
   baseline commit; with several areas it belongs to the one with the most added lines.
3. Order: inside an area by sha256("<seed>:<PR number>").
The questions take the merges of each area from the top of this list. A merge is passed over only for a
reason written down in questions.json (`skipped`).
"""
import argparse
import hashlib
import json
import re
import subprocess

# A file of Arcanum.World lies in a topic folder; in a commit from before the move it lies in the project's root.
AREAS = {
    "session": r"src/Arcanum\.Session/.*\.cs$",
    "client": r"src/Arcanum\.Godot/.*\.cs$",
    "ai": r"src/Arcanum\.World/(?:\w+/)?AreaAi[^/]*\.cs$",
    "scripts": r"src/Arcanum\.World/(?:\w+/)?(?:(Area|Scr)[^/]*Script|Scr)[^/]*\.cs$",
}
CODE = re.compile(r"ARC-(?!DEV\b|RES\b)[A-Z]+-\d+")


def git(*args):
    return subprocess.run(["git", *args], check=True, capture_output=True, text=True).stdout


def area_of(added):
    """The area with the most added lines ({path: lines}), or None."""
    totals = {area: sum(n for path, n in added.items() if re.match(pattern, path)) for area, pattern in AREAS.items()}
    best = max(totals, key=totals.get)
    return best if totals[best] else None


def order(seed, number):
    return hashlib.sha256(f"{seed}:{number}".encode()).hexdigest()


def paths_now(present):
    """(project, file name) -> its path in the commit, for the names a project has once: a merge from before a file's move names the old path."""
    found = {}
    for path in present:
        found.setdefault((path.split("/")[1], path.rsplit("/", 1)[-1]), []).append(path)
    return {key: paths[0] for key, paths in found.items() if len(paths) == 1}


def draw(commit, since, until, seed):
    present = set(git("ls-tree", "-r", "--name-only", commit, "src").splitlines())
    moved = paths_now(present)
    log = git("log", "--first-parent", "-m", "--no-renames", "--numstat", f"--since={since}", f"--until={until}", "--format=@%H\t%s", commit)
    drawn = {area: [] for area in AREAS}
    for block in log.split("@")[1:]:
        head, *rows = block.splitlines()
        sha, subject = head.split("\t", 1)
        pull, code = re.search(r"#(\d+)", subject), CODE.search(subject)
        if not pull or not code:
            continue
        added = {}
        for row in rows:
            cells = row.split("\t")
            if len(cells) != 3 or not cells[0].isdigit() or not cells[2].startswith("src/"):
                continue
            path = cells[2] if cells[2] in present else moved.get((cells[2].split("/")[1], cells[2].rsplit("/", 1)[-1]))
            if path:
                added[path] = added.get(path, 0) + int(cells[0])
        area = area_of(added)
        if area:
            files = sorted((p for p in added if re.match(AREAS[area], p)), key=lambda p: -added[p])
            drawn[area].append({"pr": int(pull[1]), "code": code[0], "merge": sha[:9], "files": files[:3]})
    for rows in drawn.values():
        rows.sort(key=lambda r: order(seed, r["pr"]))
    return drawn


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--commit", required=True)
    parser.add_argument("--since", required=True, help="with time and zone, 2026-11-25T00:00:00+04:00")
    parser.add_argument("--until", required=True)
    parser.add_argument("--seed", default="ARC-DEV-5905")
    parser.add_argument("--top", type=int, default=12)
    args = parser.parse_args()
    drawn = draw(args.commit, args.since, args.until, args.seed)
    for area, rows in drawn.items():
        print(f"{area}: {len(rows)} merges")
        for row in rows[: args.top]:
            print("  " + json.dumps(row))


if __name__ == "__main__":
    main()
