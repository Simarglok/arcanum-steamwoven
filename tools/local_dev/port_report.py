"""ARC-DEV-5900: `./arcanum port-report` says how much a class, or a planned cut of a large class, reaches back into the classes around it.

    ./arcanum port-report                       every line of tools/il-compare/ports.tsv, measured on HEAD
    ./arcanum port-report Arcanum.TerrainViewer.ViewerFallenBodies  one of them
    ./arcanum port-report --plan FILE           a list of your own, to try another cut

One commit is taken from git and built in the launch queue; the measuring is tools/il-compare (Ports.cs). The rules: docs/workflow/port-report.md.
"""
from __future__ import annotations

import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from typing import Callable

from . import il_compare, package, run_queue, sdk

ROOT = Path(__file__).resolve().parents[2]
PLAN = "tools/il-compare/ports.tsv"
NOT_MEASURED = 2
# $0 dotnet, $1 the checkout with the tool, $2 the work folder, $3 the built assemblies, then the plan and the names.
SCRIPT = f"""cd "$2/head" && "$0" build {il_compare.PROJECT} -c Debug -m -v q --nologo "-p:PathMap=$2/head=/_/" -p:RunAnalyzers=false -p:RestoreLockedMode=true || exit 2
cd "$1" && "$0" build tools/il-compare/Arcanum.IlCompare.csproj -c Release -v q --nologo || exit 2
dotnet="$0"; tool="$1/tools/il-compare/bin/Release/net10.0/Arcanum.IlCompare.dll"; work="$2"; built="$3"; plan="$4"; shift 4
"$dotnet" "$tool" ports "$built" "$plan" "$work/head/src" "$@" > "$work/report.txt"; code=$?
cat "$work/report.txt"; exit $code"""


def configure(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("name", nargs="*", help=f"lines of the list to measure (default: all of {PLAN})")
    parser.add_argument("--ref", default="HEAD", help="the commit to measure (default HEAD; uncommitted changes are not measured)")
    parser.add_argument("--plan", type=Path, metavar="FILE", help=f"another list than {PLAN}")


def report(args: argparse.Namespace, root: Path = ROOT, runner: Callable[..., int] = run_queue.run,
           say: Callable[[str], None] = lambda line: print(line, flush=True)) -> int:
    plan = (args.plan or root / PLAN).resolve()
    if not plan.is_file():
        raise ValueError(f"no list {plan}")
    known = [line.split("\t")[1] for line in plan.read_text(encoding="utf-8").splitlines() if "\t" in line and line[0] != "#" and not line.startswith(("core\t", "view\t"))]
    if unknown := [name for name in args.name if name not in known]:
        raise ValueError(f"{plan.name} has no line for {', '.join(unknown)}; it has {', '.join(known)}")
    commit, _ = package.resolve(root, args.ref)
    if args.ref == "HEAD" and package.git(root, "status", "--porcelain", "--untracked-files=no"):
        say("note: this checkout has uncommitted changes; they are not measured")
    version = sdk.parse_version(package.git(root, "show", f"{commit}:global.json"), f"global.json of {commit[:10]}")
    dotnet = os.environ.get("DOTNET") or str(sdk.folder(version=version) / "dotnet")
    work = Path(tempfile.mkdtemp(prefix="arcanum-port-report-")).resolve()
    logs: list[Path] = []
    try:
        package.extract(root, commit, work / "head")
        built = work / "head" / il_compare.VIEWER / ".godot" / "mono" / "temp" / "bin" / "Debug"
        code = runner("dotnet", ["/bin/sh", "-c", SCRIPT, dotnet, str(root), str(work), str(built), str(plan), *args.name], label="port-report", quiet=True, log_sink=logs.append)
        written = work / "report.txt"
        lines = written.read_text(encoding="utf-8").splitlines() if written.is_file() else []
    finally:
        shutil.rmtree(work, ignore_errors=True)
    if code or not lines:
        say(f"port-report NOT MEASURED: a build or the tool did not finish (exit {code}){f'; {logs[-1]}' if logs else ''}")
        return code or NOT_MEASURED
    say(f"port-report of {commit[:10]}")
    for line in lines:
        say(line)
    return 0


def run(args: argparse.Namespace) -> int:
    try:
        return report(args)
    except (package.PackageError, sdk.SdkError, OSError, subprocess.CalledProcessError) as error:
        raise ValueError(str(error)) from error
