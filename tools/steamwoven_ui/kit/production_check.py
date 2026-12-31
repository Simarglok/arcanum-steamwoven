"""ARC-UI-6869: is the kit's production finished? Text and numbers only, no pixels.

    python3 -B tools/steamwoven_ui/kit/production_check.py

Two tables of docs/ui answer it, and this check holds them against the census and `kit.json`:
- `steamwoven-kit-accepted.tsv`: every census art of B-HARDWARE, B-BUTTONS and B-SCHEMATIC with its accepted part, the issues and PRs that
  hold the owner's acceptance and its place in the local image archive;
- `steamwoven-kit-not-made.tsv`: every part no kit picture is made for: `elsewhere` (drawn by another accepted way), `not needed`, or `gap`.
It fails when an art of these batches has neither, when a part without a picture has no verdict, when a `gap` names no issue, and when a row
says something the census or the manifest does not. A new part starts as `planned` and fails here until it is made or has its verdict.
"""
from __future__ import annotations

import csv
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[3]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui.kit import census  # noqa: E402

ACCEPTED = ROOT / "docs" / "ui" / "steamwoven-kit-accepted.tsv"
NOT_MADE = ROOT / "docs" / "ui" / "steamwoven-kit-not-made.tsv"
BATCHES = ("B-HARDWARE", "B-BUTTONS", "B-SCHEMATIC")
MADE = ("master", "baked")
WAYS = {"elsewhere": ("HD pack", "original", "kit", "code"), "not needed": ("none",), "gap": ("HD pack", "original", "none")}
NOT_MADE_VERDICTS = ("elsewhere", "not needed")  # the part's status in kit.json is `not-made`; a gap stays `planned`
NUMBERS = re.compile(r"^#\d+( #\d+)*$")
PLACE = re.compile(r"^ARC-UI-\d+/final/[^/]*$")


def load(path: Path) -> dict[str, dict[str, str]]:
    """The rows by their first column; a second row of one key is kept under `key (twice)` so the check names it."""
    rows: dict[str, dict[str, str]] = {}
    with open(path, newline="", encoding="utf-8") as handle:
        for row in csv.DictReader(handle, delimiter="\t"):
            key = next(iter(row.values()))
            rows[key if key not in rows else f"{key} (twice)"] = row
    return rows


def check(arts: list[census.CensusArt], parts: list[dict], accepted: dict[str, dict], not_made: dict[str, dict]) -> list[str]:
    errors: list[str] = []
    part_of = {art: part for part in parts for art in part["source_arts"]}
    wanted = {art.ident: art for art in arts if art.batch in BATCHES}
    for ident, art in wanted.items():
        row, part = accepted.get(ident), part_of.get(ident)
        if row is None:
            if part is None or part["id"] not in not_made:
                errors.append(f"art {ident} ({art.name}): neither an accepted part nor a verdict")
            continue
        if part is None or row["part"] != part["id"] or (row["name"], row["batch"]) != (art.name, art.batch):
            errors.append(f"art {ident} ({art.name}): its row names {row['part']} in {row['batch']}, the kit has {part and part['id']} in {art.batch}")
        elif part["status"] not in MADE:
            errors.append(f"art {ident} ({art.name}): listed as accepted, but {part['id']} is {part['status']}")
        if not NUMBERS.match(row["issues"]) or not NUMBERS.match(row["prs"]) or not PLACE.match(row["archive"]):
            errors.append(f"art {ident} ({art.name}): the acceptance needs its issues, PRs and archive place")
    errors += [f"accepted row {ident}: no such art in {', '.join(BATCHES)}" for ident in accepted if ident not in wanted]
    by_id = {part["id"]: part for part in parts}
    for part in parts:
        row = not_made.get(part["id"])
        if part["status"] in MADE:
            if row is not None:
                errors.append(f"part {part['id']}: is {part['status']} and has a verdict of a part that is not made")
            continue
        if row is None:
            errors.append(f"part {part['id']}: is {part['status']} and has no verdict")
            continue
        if row["verdict"] not in WAYS or row["drawn_from"] not in WAYS[row["verdict"]] or not NUMBERS.match(row["issue"]) or not row["why"]:
            errors.append(f"part {part['id']}: a verdict is one of {', '.join(WAYS)} with where it is drawn from, an issue and the reason")
        status = "planned" if row["verdict"] == "gap" else "not-made"
        if part["status"] != status:
            errors.append(f"part {part['id']}: verdict {row['verdict']!r} is status {status}, found {part['status']}")
        if row["arts"] != (" ".join(part["source_arts"]) or "-") or row["batch"] != (part["batch"] or "-"):
            errors.append(f"part {part['id']}: its row's arts or batch are not the manifest's")
    errors += [f"verdict row {ident}: no such part" for ident in not_made if ident not in by_id]
    return errors


def main() -> int:
    from tools.steamwoven_ui.kit import kit_check  # noqa: PLC0415  (build_kit reads the tables through this module)
    accepted, not_made = load(ACCEPTED), load(NOT_MADE)
    errors = check(census.load_arts(), kit_check.load_manifest()["parts"], accepted, not_made)
    for line in errors[:60]:
        print(line)
    count = {verdict: sum(row["verdict"] == verdict for row in not_made.values()) for verdict in WAYS}
    print(f"KIT PRODUCTION {'FAIL: ' + str(len(errors)) + ' problem(s); ' if errors else 'PASS: '}{len(accepted)} arts accepted, "
          + ", ".join(f"{count[verdict]} {verdict}" for verdict in WAYS))
    return 1 if errors else 0


if __name__ == "__main__":
    raise SystemExit(main())
