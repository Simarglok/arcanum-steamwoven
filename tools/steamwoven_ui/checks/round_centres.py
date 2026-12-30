"""ARC-UI-4287: where the kit's round parts are drawn against their sockets, read from rendered frames (TRD SWI-VER-13).

    python3 -B tools/steamwoven_ui/checks/round_centres.py FOLDER [--before FOLDER] [--sizes WxH,...] [--out TABLE.md]

`FOLDER` holds the JSON files the kit smoke wrote with `ARC_STEAMWOVEN_ROUND_CENTRES` (one per window and size). For each round part it has the centre of a synthetic ring drawn through the part's own node less the centre of the same ring
drawn at the socket by the item that holds the socket, the same for the part's shadow, and `proof`: how far a ring moved by a known quarter of a device pixel was read from where it went. A row fails when its part or its shadow stands more
than `LIMIT` original units off on either axis (`CAUSED` holds the named exceptions), or its proof is worse than `RESOLUTION`. The run fails too when an art of the round-part table (`AreaKitRoundParts`) is in no window at one of the sizes, unless `UNSEEN` names why.
Exit 0 = pass, 1 = failed, 2 = an input could not be used.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
TABLE = ROOT / "src/Arcanum.Presentation/AreaKitRoundParts.cs"
LIMIT, RESOLUTION = 0.05, 0.02
SIZES = ("2560x1440", "1920x1080")
# Table entries written by name in the source, not by number.
NAMED = {"AreaMenuArtLayout.LessArt": 667, "AreaMenuArtLayout.MoreArt": 668, "AreaSchematicWindowLayout.ListTabArt": 6, "AreaSchematicWindowLayout.AssembleArt": 357}
UNSEEN = {147: "plate.mmb_ques is drawn by no view (TRD SWI-VER-10)"}

# A place whose offset has a cause and is left, by art and size: up to so many units, and why.
CAUSED = {(808, "1024x768"): (0.25, "Take all stands on bare wood, no socket; the joint of the two background pieces is rounded by 0.3 device px at this size")}


class InputError(ValueError):
    pass


def table_arts(text: str) -> set[int]:
    """The arts of the round-part table in the source."""
    body = text.split("Dictionary<int, Part> Parts = new()", 1)
    if len(body) != 2:
        raise InputError("the round-part table was not found")
    names = re.findall(r"^\s*\[([\w.]+)\] = new", body[1].split("};", 1)[0], re.M)
    unknown = [name for name in names if not name.isdigit() and name not in NAMED]
    if unknown or not names:
        raise InputError(f"round parts with no known art number: {unknown}")
    return {int(name) if name.isdigit() else NAMED[name] for name in names}


def read(folder: Path) -> list[dict]:
    rows = []
    for path in sorted(folder.glob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        if data.get("schema") != 1:
            raise InputError(f"{path.name}: unknown schema")
        size = "x".join(str(side) for side in data["size"])
        rows += [{**part, "window": data["window"], "size": size} for part in data["parts"]]
    if not rows:
        raise InputError(f"no round part was read in {folder}")
    return rows


def worst(pair: list[float]) -> float:
    return max(abs(value) for value in pair)


def faults(rows: list[dict], arts: set[int], sizes: tuple[str, ...]) -> list[str]:
    found = []
    for row in rows:
        name = f"{row['size']} {row['window']} art {row['art']}"
        limit = CAUSED.get((row["art"], row["size"]), (LIMIT, ""))[0]
        if worst(row["offset"]) > limit:
            found.append(f"{name}: the part is off its socket by {row['offset'][0]:+.3f}, {row['offset'][1]:+.3f}")
        # A part without a shadow holds the same numbers (its shadow node is read all the same).
        if worst(row["shadow"]) > limit:
            found.append(f"{name}: the shadow is off by {row['shadow'][0]:+.3f}, {row['shadow'][1]:+.3f}")
        if worst(row["proof"]) > RESOLUTION:
            found.append(f"{name}: the reading is not good to {RESOLUTION} units")
    for size in sizes:
        seen = {row["art"] for row in rows if row["size"] == size}
        found += [f"{size}: art {art} was not read" for art in sorted(arts - seen - UNSEEN.keys())]
    return found


def markdown(rows: list[dict], before: list[dict]) -> str:
    def key(row: dict) -> tuple:
        return row["size"], row["window"], row["view"], row["index"], row["art"]
    old = {key(row): row for row in before}
    lines = ["| Size | Window | Art | Socket on | Before x, y | Now x, y | Shadow x, y |", "| --- | --- | --- | --- | --- | --- | --- |"]
    for row in sorted(rows, key=key):
        was = old.get(key(row))
        shown = f"{was['offset'][0]:+.3f}, {was['offset'][1]:+.3f}" if was else "-"
        lines.append(f"| {row['size']} | {row['window']} | {row['art']} | {row['ground']} | {shown} | {row['offset'][0]:+.3f}, {row['offset'][1]:+.3f} | {row['shadow'][0]:+.3f}, {row['shadow'][1]:+.3f} |")
    return "\n".join(lines) + "\n"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("folder", type=Path)
    parser.add_argument("--before", type=Path)
    parser.add_argument("--sizes", default=",".join(SIZES))
    parser.add_argument("--out", type=Path)
    args = parser.parse_args(argv)
    try:
        rows = read(args.folder)
        table = markdown(rows, read(args.before) if args.before else [])
        found = faults(rows, table_arts(TABLE.read_text(encoding="utf-8")), tuple(args.sizes.split(",")))
    except (InputError, OSError, KeyError, json.JSONDecodeError) as error:
        print(f"round_centres: {error}", file=sys.stderr)
        return 2
    if args.out:
        args.out.write_text(table, encoding="utf-8")
    for line in found:
        print("FAIL " + line)
    for row in rows:
        if worst(row["offset"]) > LIMIT and (cause := CAUSED.get((row["art"], row["size"]))):
            print(f"NOTE {row['size']} {row['window']} art {row['art']}: {row['offset'][0]:+.3f}, {row['offset'][1]:+.3f}: {cause[1]}")
    print(f"round_centres: {len(rows)} readings, worst part {max(worst(row['offset']) for row in rows):.3f}, worst shadow {max(worst(row['shadow']) for row in rows):.3f}, "
          f"worst proof {max(worst(row['proof']) for row in rows):.3f} units, {'FAIL' if found else 'PASS'}")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
