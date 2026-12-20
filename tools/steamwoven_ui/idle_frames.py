#!/usr/bin/env python3
"""Makes the kit smoke's faces frames of a baked kit at the three verification sizes and prints the `idle_centre` table (ARC-UI-5044).

One queued smoke run per size (`./arcanum smoke pr --stages bar`, the launch queue; never two Godot runs at once). The kit variant writes both the `-kit` and
the `-own` pictures (`ARC_STEAMWOVEN_VARIANTS=kit,own` aborts the smoke, so it is not set). The kit's look step is `SteamwovenGrid.StepFor`: x2-3 at 2560x1440,
x1-2 at 1920x1080 and at 1024x768. The `*faces-previous*` and `*faces-next*` files of each size are copied to `FRAMES/TAG-WxH/`, then `idle_centre.measure` reads them.

    python3 -B tools/steamwoven_ui/idle_frames.py --kit BAKED_FOLDER --pack INTERFACE_HD_PACK --out WORK_FOLDER [--tag now] [--sizes 2560x1440,...]

`--kit` defaults to `$ARC_STEAMWOVEN_KIT` and `--pack` to `$ARC_HD_PACK`; no path is kept in git. Frames and captures stay in `--out` (a local, ignored folder), never in the
repository. A candidate kit is baked first with `kit_install.py --masters COPY --out WORK/baked-X`. `--table-only` skips the smoke and reads `OUT/frames` again;
`--dry-run` prints the commands. A smoke failure after the faces frames were written is a warning, not an exit; exit 0 when every reading is made.
"""

from __future__ import annotations

import argparse
import os
import shutil
import subprocess
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import idle_centre
else:
    from . import idle_centre

REPO = Path(__file__).resolve().parents[2]
STEP = {"2560x1440": "x2-3", "1920x1080": "x1-2", "1024x768": "x1-2"}     # SteamwovenGrid.StepFor at each size
SIDES = ("previous", "next")


def smoke_command(kit: Path, pack: Path, size: str, capture_prefix: Path) -> list[str]:
    """The queued smoke run of one size."""
    env = {"ARC_AREA_BAR_STEAMWOVEN": "1", "ARC_HD_PACK": str(pack), "ARC_STEAMWOVEN_VARIANTS": "kit", "ARC_STEAMWOVEN_SIZES": size,
           "ARC_STEAMWOVEN_KIT": str(kit), "ARC_STEAMWOVEN_KIT_LOOK": str(kit / STEP[size]), "ARC_AREA_BAR_CAPTURE": str(capture_prefix)}
    cmd = [str(REPO / "arcanum"), "smoke", "pr", "--stages", "bar"]
    for name, value in env.items():
        cmd += ["--env", f"{name}={value}"]
    return cmd


def collect(capture_dir: Path, frames_dir: Path) -> int:
    """Copies the faces-previous and faces-next pictures of one capture folder into the frames folder; returns how many."""
    frames_dir.mkdir(parents=True, exist_ok=True)
    n = 0
    for side in SIDES:
        for f in sorted(capture_dir.glob(f"*faces-{side}-*.png")):
            shutil.copy2(f, frames_dir / f.name)
            n += 1
    return n


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("--kit", type=Path, default=os.environ.get("ARC_STEAMWOVEN_KIT"), help="baked kit folder (default $ARC_STEAMWOVEN_KIT)")
    p.add_argument("--pack", type=Path, default=os.environ.get("ARC_HD_PACK"), help="interface HD pack folder (default $ARC_HD_PACK)")
    p.add_argument("--out", type=Path, required=True, help="work folder for captures and frames (local, not in git)")
    p.add_argument("--tag", default="now", help="name of the run in the frames folder")
    p.add_argument("--sizes", default=",".join(idle_centre.SIZES))
    p.add_argument("--table-only", action="store_true")
    p.add_argument("--dry-run", action="store_true")
    a = p.parse_args(argv)
    sizes = a.sizes.split(",")
    unknown = [s for s in sizes if s not in STEP]
    if unknown:
        p.error(f"unknown size {unknown}: use {','.join(STEP)}")
    out = a.out.resolve()
    frames = out / "frames"
    if not a.table_only:
        if not a.kit or not a.pack:
            p.error("--kit and --pack are needed (or ARC_STEAMWOVEN_KIT and ARC_HD_PACK)")
        kit, pack = Path(a.kit).resolve(), Path(a.pack).resolve()
        for size in sizes:
            if not (kit / STEP[size]).is_dir():
                p.error(f"{kit / STEP[size]} is not a folder: not a baked kit")
            cap = out / f"cap-{a.tag}-{size}"
            cmd = smoke_command(kit, pack, size, cap / "c")
            print("+", " ".join(cmd), flush=True)
            if a.dry_run:
                continue
            cap.mkdir(parents=True, exist_ok=True)
            for old in cap.glob("*faces-*.png"):      # a failed run must not leave an earlier run's frames to be read
                old.unlink()
            shutil.rmtree(frames / f"{a.tag}-{size}", ignore_errors=True)
            failed = subprocess.run(cmd, cwd=REPO).returncode != 0
            if collect(cap, frames / f"{a.tag}-{size}") == 0:
                print(f"smoke bar {'FAILED' if failed else 'wrote'} at {size} and no faces frames are in {cap}", file=sys.stderr)
                return 1
            if failed:   # the faces page is written before the stage's later checks; a failure of those (e.g. #4575) does not spoil the frames, but is said
                print(f"WARNING: smoke bar FAILED at {size} after its faces frames were written; read the smoke log for the failing check", file=sys.stderr)
    if a.dry_run:
        return 0
    rows = idle_centre.measure(frames, sizes=tuple(sizes))
    print(idle_centre.table(rows))
    return 1 if any("error" in r for r in rows) else 0


if __name__ == "__main__":
    raise SystemExit(main())
