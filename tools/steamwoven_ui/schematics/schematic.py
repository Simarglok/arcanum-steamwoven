"""ARC-UI-4229: the schematic record constructor (TRD "Schematic record constructor (ARC-UI-3152)").

    python3 -B tools/steamwoven_ui/schematics/schematic.py build --record ART=DRAWING.png [--record ...] [--out DIR] [--local-root DIR] [--pack DIR] [--key border|#RRGGBB] [--ground key|parchment] [--regions FILE] [--note ART=TEXT ...]
    python3 -B tools/steamwoven_ui/schematics/schematic.py plank --out DIR [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic.py tab-shadow --masters DIR --out DIR
    python3 -B tools/steamwoven_ui/schematics/schematic.py page-tail --masters DIR --out DIR
    python3 -B tools/steamwoven_ui/schematics/schematic.py surface --wood WOOD.png --paper PAPER.png [--tone original|accepted] [--out DIR] [--local-root DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic.py inbox --batch NAME (--arts ART,ART | --edit-base ART=BASE.png --edit EDIT.json) [--local-root DIR] [--pack DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic.py edit-check --base BASE.png --result RESULT.png --edit EDIT.json
    python3 -B tools/steamwoven_ui/schematics/schematic.py refused --arts ART,ART [--batch NAME]
    python3 -B tools/steamwoven_ui/schematics/schematic.py items --arts ART,ART [--out DIR]
    python3 -B tools/steamwoven_ui/schematics/schematic.py self-test

`build` takes the generated drawing of each record (a painted object on a flat key ground, magenta or green, 4:3 over the picture plus 2.5 units on each side) and writes,
only into an ignored `local/` folder: per record the cut-out (`<art>/cutout.png`), the ink layer (`<art>/ink.png`, a multiply layer, white = nothing) and a preview, plus
`metrics.json` and the review sheets (`sheets/`). Exit 0 = every record passes every gate, 1 = a record failed one (everything is still written, with the reason), 2 = an
input could not be used. numpy, scipy and Pillow run in a private venv from `schematic.requirements.lock`, made on first use.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import unittest
import venv
from pathlib import Path

HERE = Path(__file__).resolve().parent
UI_TOOLS = HERE.parent
REPO = UI_TOOLS.parents[1]
LOCK = UI_TOOLS / "schematic.requirements.lock"
IN_VENV = "ARCANUM_SCHEMATIC_IN_VENV"

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tools.steamwoven_ui.codex import prompt_library  # noqa: E402
from tools.steamwoven_ui.shared import venv_guard  # noqa: E402
from tools.steamwoven_ui.schematics import schematic_context  # noqa: E402


def _deps_ready() -> bool:
    try:
        import numpy, scipy, PIL  # noqa: F401
    except ImportError:
        return False
    return True


def venv_path(data: bytes | None = None) -> Path:
    """The venv of the lock `data`: `ARCANUM_SCHEMATIC_VENV` (a relative one anchored to the repository, so every caller sees one path), else
    `<main checkout>/local/steamwoven-ui/schematic-venvs/<lock hash>` (ARC-DEV-4808)."""
    override = os.environ.get("ARCANUM_SCHEMATIC_VENV")
    if override:
        return REPO / override  # an absolute override stays itself
    return venv_guard.hashed_venv(prompt_library.default_local_root() / "schematic-venvs", LOCK.read_bytes() if data is None else data)


def venv_python() -> Path:
    """The interpreter of the private venv, made from the lock when absent (atomically, under the venv's lock file; never replaced)."""
    data = LOCK.read_bytes()  # once: the path, the stamp and the installed packages all come from these bytes
    return venv_guard.ensure_venv(venv_path(data), data, "schematic", override=bool(os.environ.get("ARCANUM_SCHEMATIC_VENV")))


def ensure_venv(argv: list[str]) -> None:
    """Continue inside the private venv with the locked dependencies, else make it from the lock and re-run there. The host's own packages are never used."""
    if os.environ.get(IN_VENV):
        if _deps_ready():
            return
        raise SystemExit(f"schematic: the locked dependencies are not importable in {sys.prefix}")
    python = venv_python()
    os.execve(str(python), [str(python), "-B", str(Path(__file__).resolve()), *argv], dict(os.environ, **{IN_VENV: "1"}))


def checked_out_dir(path: Path) -> Path:
    """The output folder must lie below `<checkout>/local/` (a checkout is a folder holding `.git`; `local/` is ignored): everything written is made from the player's data."""
    resolved = path.expanduser().resolve()
    parts = resolved.parts
    for index, part in enumerate(parts[:-1]):
        if part == "local" and (Path(*parts[:index]) / ".git").exists():
            return resolved
    raise ValueError(f"--out {path} is not inside a checkout's ignored local/ folder")


def parse_record(text: str) -> tuple[int, Path]:
    art, sep, path = text.partition("=")
    if not sep or not art.isdigit() or not path:
        raise ValueError(f"--record {text!r}: give ART=DRAWING.png")
    return int(art), Path(path).expanduser()


def parse_arts(text: str) -> set[int]:
    """`ART,ART`: art numbers, an empty text is none."""
    out = set()
    for part in text.split(","):
        if part.strip():
            if not part.strip().isdigit():
                raise ValueError(f"{text!r}: give ART,ART")
            out.add(int(part))
    return out


def parse_note(text: str) -> tuple[int, str]:
    art, sep, note = text.partition("=")
    if not sep or not art.isdigit() or not note.strip():
        raise ValueError(f"--note {text!r}: give ART=TEXT")
    return int(art), note.strip()


def parse_item(text: str) -> tuple[int, tuple[int, ...]]:
    art, _, bases = text.partition("=")
    if not art.isdigit() or not bases or not all(b.strip().isdigit() for b in bases.split(",")):
        raise ValueError(f"--item {text!r}: give ART=BASE[,BASE]")
    return int(art), tuple(int(b) for b in bases.split(","))


def surface_command(args: argparse.Namespace) -> int:
    from tools.steamwoven_ui.schematics import schematic_run, schematic_surface
    try:
        local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
        out = checked_out_dir(Path(args.out) if args.out else local_root / "work" / "schematic-surface")
        record = schematic_surface.build(Path(args.wood), Path(args.paper), local_root, out, args.tone)
    except (ValueError, OSError, schematic_run.InputError, schematic_surface.SurfaceError) as error:
        print(f"schematic: {error}", file=sys.stderr)
        return 2
    print(json.dumps({key: record[key] for key in ("wood", "paper", "grid")}))
    print(f"schematic surface: wrote {out}")
    return 0 if record["wood"]["seams_pass"] else 1


def plank_command(args: argparse.Namespace) -> int:
    from tools.steamwoven_ui.materials import plank
    from tools.steamwoven_ui.schematics import schematic_surface
    try:
        local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
        record = schematic_surface.plank_background(local_root, checked_out_dir(Path(args.out)))
    except (ValueError, OSError, plank.PlankError, schematic_surface.SurfaceError) as error:
        print(f"schematic: {error}", file=sys.stderr)
        return 2
    print(json.dumps(record))
    return 0


def tab_shadow_command(args: argparse.Namespace) -> int:
    from tools.steamwoven_ui.schematics import schematic_surface
    try:
        out = checked_out_dir(Path(args.out))
        record = schematic_surface.shade_masters(Path(args.masters), out)
    except (ValueError, OSError, KeyError, schematic_surface.SurfaceError) as error:
        print(f"schematic: {error}", file=sys.stderr)
        return 2
    print(f"schematic tab-shadow: wrote {out} {record['outputs']}")
    return 0


def page_tail_command(args: argparse.Namespace) -> int:
    from tools.steamwoven_ui.schematics import schematic_surface
    try:
        out = checked_out_dir(Path(args.out))
        record = schematic_surface.clear_page_tail(Path(args.masters), out)
    except (ValueError, OSError, KeyError, schematic_surface.SurfaceError) as error:
        print(f"schematic: {error}", file=sys.stderr)
        return 2
    print(f"schematic page-tail: wrote {out} {record['outputs']}")
    return 0


def batch_command(args: argparse.Namespace) -> int:
    """`inbox`, `refused`, `edit-check` and `items`."""
    from tools.steamwoven_ui.schematics import schematic_batch, schematic_items, schematic_run
    try:
        local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
        game_root = Path(args.game_root).expanduser() if getattr(args, "game_root", None) else Path("/Applications/Arcanum")
        pack = Path(args.pack).expanduser() if getattr(args, "pack", None) else schematic_run.DEFAULT_PACK
        named = dict(parse_item(text) for text in getattr(args, "item", []))
        if args.command == "inbox":
            root = checked_out_dir(local_root)
            if bool(args.edit_base) != bool(args.edit):
                raise ValueError("--edit-base and --edit go together")
            if args.edit_base:
                art, base = parse_record(args.edit_base)
                made = schematic_batch.build_edit_inbox(args.batch, art, base, schematic_batch.load_edit(Path(args.edit).expanduser()), root)
            else:
                made = schematic_batch.build_inbox(args.batch, sorted(parse_arts(args.arts or "")), root, pack)
            print(f"schematic inbox: wrote {made}")
        elif args.command == "edit-check":
            report = schematic_batch.check_edit(Path(args.base).expanduser(), Path(args.result).expanduser(), schematic_batch.load_edit(Path(args.edit).expanduser()), args.key)
            print(json.dumps(report, indent=1))
            return 1 if report["failures"] else 0
        elif args.command == "refused":
            root = checked_out_dir(local_root)
            try:
                game = schematic_items.Game(game_root)
            except (schematic_items.ItemError, ValueError, OSError) as error:
                game = None
                print(f"schematic refused: no item pictures: {error}", file=sys.stderr)
            for art in sorted(parse_arts(args.arts)):
                print(f"schematic refused: wrote {schematic_batch.set_aside(art, root, pack, game, args.batch, named.get(art, ()))}")
        else:
            from PIL import Image
            out = checked_out_dir(Path(args.out) if args.out else local_root / "work" / "schematic-items")
            game = schematic_items.Game(game_root)
            missing = 0
            for art in sorted(parse_arts(args.arts)):
                try:
                    rows = game.listing(art, named.get(art, ()))
                except schematic_items.ItemError as error:          # the other arts are still listed
                    print(error)
                    missing += 1
                    continue
                print("\n".join([f"art {art}", *(f"  {line}" for line in schematic_items.describe(rows))]))
                (out / str(art)).mkdir(parents=True, exist_ok=True)
                schematic_items.save_pictures(game, rows, out / str(art))
                with Image.open(schematic_run.frame_path(local_root, art)) as original:
                    schematic_items.sheet(game, art, original, rows).save(out / f"{art}-items-x4.png")
            print(f"schematic items: wrote {out}")
            return 1 if missing else 0
    except (ValueError, OSError, KeyError, schematic_items.ItemError, schematic_run.InputError) as error:
        print(f"schematic: {error}", file=sys.stderr)
        return 2
    return 0


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    build = sub.add_parser("build")
    build.add_argument("--record", action="append", required=True, help="ART=DRAWING.png (repeat per record)")
    build.add_argument("--out", help="default: <local root>/work/schematic while that old folder exists; else give <local root>/work/<TASK>/...")
    build.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui (census frames)")
    build.add_argument("--pack", help="an installed HD pack folder, only for the review sheets (default: the player's installed one, if present)")
    build.add_argument("--key", default="border", help="the drawing's ground: border (default) or #RRGGBB")
    build.add_argument("--ground", choices=("key", "parchment"), default="key", help="what the object is drawn on: the flat key colour (default) or parchment, whose silhouette is taken from the paper's colour")
    build.add_argument("--regions", help="a JSON file {\"ART\": [{\"name\", \"box\": [x0, y0, x1, y1]}]} for the region tables (default: the records' own in prompts/schematic/records.json)")
    build.add_argument("--note", action="append", default=[], help="ART=TEXT: a known deviation of a record, written on its sheets and the overview")
    build.add_argument("--decide", action="append", default=[], help="ART=TEXT: the FIRST LINE of that record's sheets, what the owner must decide (default: reference only, nothing to decide); the list pages always say reference")
    build.add_argument("--changed", default="", help="ART,ART: the records the list pages label CHANGED THIS ROUND (no other row label)")
    build.add_argument("--game-root", help="the player's installed game, read at run time for the sheets' context column (default: /Applications/Arcanum if present)")
    surface = sub.add_parser("surface", help="the window's background layers (ARC-UI-2933, schematic_surface.py)")
    surface.add_argument("--wood", required=True, help="the generated bare wood, 2:1")
    surface.add_argument("--paper", required=True, help="the generated blank sheet on a magenta ground")
    surface.add_argument("--tone", choices=("original", "accepted"), default="original", help="the sheet's tone: the original page (default) or the accepted fixture.schem_page")
    surface.add_argument("--out", help="default: <local root>/work/schematic-surface while that old folder exists; else give <local root>/work/<TASK>/...")
    surface.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
    wood = sub.add_parser("plank", help="the window's background of the original's own plank (ARC-UI-5833, plank.py)")
    wood.add_argument("--out", required=True, help="an ignored local folder")
    wood.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
    shadow = sub.add_parser("tab-shadow", help="the discipline tabs' cast shadow into accepted background and page masters (ARC-UI-4352)")
    shadow.add_argument("--masters", required=True, help="the folder with the accepted backdrop.schematic_base.png and fixture.schem_paper.png, not yet shaded")
    shadow.add_argument("--out", required=True, help="an ignored local folder")
    tail = sub.add_parser("page-tail", help="the page's own shadow below the rail's lower end out of an already shaded page master (ARC-UI-4807)")
    tail.add_argument("--masters", required=True, help="the folder with the fixture.schem_paper.png that tab-shadow shaded")
    tail.add_argument("--out", required=True, help="an ignored local folder")
    inbox = sub.add_parser("inbox", help="the Codex batch of records: prompts with their reference roles, for codex_batch.py run (schematic_batch.py)")
    inbox.add_argument("--batch", required=True, help="the new batch's name, with the task number")
    inbox.add_argument("--arts", help="ART,ART")
    inbox.add_argument("--edit-base", help="ART=BASE.png: a local edit of this accepted drawing instead of new drawings; with --edit")
    inbox.add_argument("--edit", help="the edit description (JSON: change, allowed parts with boxes, claims; schematic_batch.load_edit)")
    inbox.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
    inbox.add_argument("--pack", help="an installed HD pack folder (default: the player's installed one)")
    check = sub.add_parser("edit-check", help="what a local edit changed: outside the allowed parts, inside them, and each claimed size")
    check.add_argument("--base", required=True)
    check.add_argument("--result", required=True)
    check.add_argument("--edit", required=True)
    check.add_argument("--key", default="border", help="the ground of both drawings: border (default) or #RRGGBB")
    check.add_argument("--local-root", help=argparse.SUPPRESS)
    refused = sub.add_parser("refused", help="set records that Codex moderation refused aside for another service: folder and common list (owner decision 2026-12-26)")
    refused.add_argument("--arts", required=True, help="ART,ART")
    refused.add_argument("--batch", help="take the prompt of this batch's refusal (default: the last one)")
    items = sub.add_parser("items", help="the game's own pictures of what a schematic makes and of its ingredients, 4x beside the original (schematic_items.py)")
    items.add_argument("--arts", required=True, help="ART,ART")
    items.add_argument("--out", help="default: <local root>/work/schematic-items while that old folder exists; else give <local root>/work/<TASK>/...")
    for command in (refused, items):
        command.add_argument("--local-root", help="default: the main checkout's local/steamwoven-ui")
        command.add_argument("--game-root", help="the player's installed game (default: /Applications/Arcanum)")
        command.add_argument("--item", action="append", default=[], help="ART=BASE[,BASE]: the items of a picture the installed game has no schematic for")
    refused.add_argument("--pack", help="an installed HD pack folder (default: the player's installed one)")
    sub.add_parser("self-test")
    args = parser.parse_args(argv)
    ensure_venv(argv)
    if args.command == "self-test":
        suite = unittest.defaultTestLoader.discover(str(HERE), pattern="test_schematic*.py", top_level_dir=str(HERE))
        result = unittest.TextTestRunner(verbosity=1).run(suite)
        return 0 if result.wasSuccessful() and result.testsRun else 1
    if args.command == "surface":
        return surface_command(args)
    if args.command == "plank":
        return plank_command(args)
    if args.command == "tab-shadow":
        return tab_shadow_command(args)
    if args.command == "page-tail":
        return page_tail_command(args)
    if args.command in ("inbox", "refused", "edit-check", "items"):
        return batch_command(args)
    from tools.steamwoven_ui.schematics import schematic_run
    try:
        local_root = Path(args.local_root).expanduser() if args.local_root else prompt_library.default_local_root()
        out = checked_out_dir(Path(args.out) if args.out else local_root / "work" / "schematic")
        records = [parse_record(r) for r in args.record]
        if len({art for art, _ in records}) != len(records):
            raise ValueError("--record names an art twice")
        notes = dict(parse_note(n) for n in args.note)
        if set(notes) - {art for art, _ in records}:
            raise ValueError("--note names an art no --record builds")
        decide = dict(parse_note(d) for d in args.decide)
        if set(decide) - {art for art, _ in records}:
            raise ValueError("--decide names an art no --record builds")
        changed = parse_arts(args.changed)
        if changed - {art for art, _ in records}:
            raise ValueError("--changed names an art no --record builds")
        pack = Path(args.pack).expanduser() if args.pack else schematic_run.DEFAULT_PACK
        game = Path(args.game_root).expanduser() if args.game_root else Path("/Applications/Arcanum")
        return schematic_run.build(records, local_root, out, pack, args.key, notes, schematic_context.load(game if game.is_dir() else None), decide, frozenset(changed),
                                   args.ground, schematic_run.load_regions(Path(args.regions).expanduser() if args.regions else schematic_run.RECORDS))
    except (ValueError, OSError, schematic_run.InputError) as error:
        print(f"schematic: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
