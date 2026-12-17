"""ARC-DEV-3475: installs the accepted Steamwoven masters into the baked sets the game reads, and says what is missing.

    python3 -B tools/steamwoven_ui/kit_install.py [--masters DIR] [--out DIR] [--kit FILE] [--dry-run]

`./arcanum package` (and so `./arcanum daily`) runs it from the commit being packaged; defaults: `local/steamwoven-ui/masters` and `.../baked` of
the main checkout.

The accepted parts are the `kit.json` parts that have a master file, and those `kit.json` calls `master` or `baked` (but for the arts
`icon_rule.py` makes: they go into the HD pack, not the kit). The tool bakes what is missing or older than its master (`bake.py`, only those
parts) and then compares every step's set with that list: a part that is still missing or stale fails the run (exit 1) and is named. A PNG in
the masters folder that is not a `kit.json` part is warned about and left alone. With neither a masters folder nor a baked folder the machine
has no kit and the run says so and passes. `--dry-run` bakes nothing and only compares. The centring and edge check of the socketed masters (`socket_check.py`, ARC-DEV-4214) adds `WARN` lines and never fails the run.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.steamwoven_ui import bake  # noqa: E402
from tools.steamwoven_ui import prompt_library  # noqa: E402
from tools.steamwoven_ui import socket_check  # noqa: E402

HD_PACK_ART = "rule:icon_rule:"  # the provenance of a part whose frames go into the HD pack (`pack_plan.py`), never into the masters folder
INSTALLED = ("master", "baked")


def accepted_parts(parts: list[dict], masters: dict[str, Path]) -> list[str]:
    """The ids every baked set must hold (see the module doc)."""
    return sorted(part["id"] for part in parts
                  if part["id"] in masters or part.get("status") in INSTALLED and not str(part.get("provenance")).startswith(HD_PACK_ART))


def compare(ids: list[str], masters: dict[str, Path], out: Path, masters_dir: Path | None = None) -> tuple[dict[str, dict[str, list[str]]], list[str]]:
    """(missing: part id -> reason -> steps, ids whose master file is gone though every set holds them)."""
    missing: dict[str, dict[str, list[str]]] = {}
    hashes = {part_id: bake.sha256(masters[part_id].read_bytes()) for part_id in ids if part_id in masters}
    for step in bake.STEPS:
        directory = bake.set_dir(out, step)
        manifest = bake.read_manifest(directory)
        held = {part["id"]: part for part in manifest["parts"]} if manifest else {}
        for part_id in ids:
            part = held.get(part_id)
            if part is None:
                reason = "not baked" if part_id in masters else "no master file and not baked"
            else:
                try:
                    intact = bake.sha256((directory / f"{part_id}.png").read_bytes()) == part["sha256"]
                except OSError:
                    intact = False
                if not intact:
                    reason = "the baked file is missing or changed"
                elif part_id in masters and (part["master"]["sha256"] != hashes[part_id] or part.get("bake_version") != bake.BAKE_VERSION
                                             or masters_dir and part.get("step_picture_sha256") != bake.step_picture_hash(masters_dir, step, part_id)):
                    reason = "baked from an older master or bake"
                else:
                    continue
            missing.setdefault(part_id, {}).setdefault(reason, []).append(step)
    gone = [part_id for part_id in ids if part_id not in masters and part_id not in missing]
    return missing, gone


def socket_warnings(masters_dir: Path, ids: set[str]) -> tuple[str, list[str]]:
    """ARC-DEV-4214: (what the verdict line adds, warning lines) of the accepted masters' centres and edges (`socket_check.py`). A finding never fails the install: the game would lose the other parts' new masters over it; `kit_check.py` is the gate."""
    if not ids:
        return "", []
    try:
        report = socket_check.check_folder(masters_dir, ids)
    except Exception as error:  # noqa: BLE001  (a check that cannot run is said, and the install goes on)
        return "; centring and edges not checked (warned above)", [f"WARN centring and edges not checked: {error}"]
    flawed = len({f.part for f in report.findings})
    note = f"; {flawed} socketed part(s) fail the centring or edge check (warned above)" if flawed else ""
    return note, [f"WARN {finding.line()}" for finding in report.findings]


def install(masters_dir: Path, out: Path, kit: Path = bake.KIT, dry_run: bool = False) -> tuple[bool, list[str]]:
    """(passed, output lines); the last line is the verdict, and a failing one lists every missing part."""
    if not masters_dir.is_dir() and not out.is_dir():
        return True, [f"KIT install SKIP: no kit on this machine (neither {masters_dir} nor {out}); the game draws the HD pack's frames"]
    parts = json.loads(kit.read_text(encoding="utf-8"))["parts"]
    known = {part["id"] for part in parts}
    masters = bake.find_masters(masters_dir)
    lines = [f"WARN {masters[part_id]}: not a part of kit.json, not baked" for part_id in sorted(masters.keys() - known)]
    masters = {part_id: path for part_id, path in masters.items() if part_id in known}
    ids = accepted_parts(parts, masters)
    errors: list[str] = []
    baked = 0
    if masters and not dry_run:
        report = bake.bake(masters_dir, out, list(bake.STEPS), set(masters), kit=kit)
        baked = sum(1 for line in report.lines if not line.endswith(": unchanged"))
        lines += [line for line in report.lines if not line.endswith(": unchanged")]
        lines += [f"WARN {line}" for line in report.warnings]
        errors = report.errors
    missing, gone = compare(ids, masters, out, masters_dir)
    sockets_note, warnings = socket_warnings(masters_dir, set(masters))
    lines += warnings
    lines += [f"WARN {part_id}: its master file is gone, the baked copy stays" for part_id in gone]
    lines += [f"ERROR {line}" for line in errors]
    lines += [f"ERROR {part_id}: " + "; ".join(f"{reason} ({', '.join(steps)})" for reason, steps in reasons.items())
              for part_id, reasons in missing.items()]
    if missing:
        lines.append(f"KIT install FAIL: {len(missing)} of {len(ids)} accepted parts are missing from the baked sets: {', '.join(missing)}")
    elif errors:
        lines.append(f"KIT install FAIL: the bake reported {len(errors)} error(s), the first: {errors[0]}")
    else:
        lines.append(f"KIT install PASS: {len(ids)} accepted parts in each of {', '.join(bake.STEPS)} under {out}"
                     + (" (dry run)" if dry_run else f", {baked} step files baked now")
                     + sockets_note)
    return not (missing or errors), lines


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--masters", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--kit", type=Path, default=bake.KIT)
    parser.add_argument("--dry-run", action="store_true", help="bake nothing, only compare")
    args = parser.parse_args(argv)
    local = None if args.masters and args.out else prompt_library.default_local_root()
    passed, lines = install(args.masters or local / "masters", args.out or local / "baked", args.kit, args.dry_run)
    for line in lines:
        print(line)
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
