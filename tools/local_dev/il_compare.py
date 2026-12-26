"""ARC-DEV-5899: `./arcanum il-compare` proves that a change only moves code: it builds two commits and compares every method body.

    ./arcanum il-compare                            HEAD with its merge base with origin/main
    ./arcanum il-compare --base REF --head REF      two commits; the same one twice checks the comparison itself
    ./arcanum il-compare --move-map FILE            members that moved to another class are compared with their origin

Both commits are taken from git (never from the working tree) into a temporary folder and built in one run of the launch queue, with one
SDK, one configuration and one path map, so that their folders leave no trace. The comparison is tools/il-compare. A Godot script that
moved (a rename git sees between the two commits) must carry the new res:// path. It also pins the client's order of calls (ORDER), what
its resets write (RESETS) and every event subscription. The rules: docs/workflow/il-compare.md.
"""
from __future__ import annotations

import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from typing import Callable
from xml.sax.saxutils import quoteattr

from . import package, run_queue, sdk

ROOT = Path(__file__).resolve().parents[2]
VIEWER = "tools/terrain-viewer/Godot"  # the tool project: it references the client, and through it all game code
PROJECT = f"{VIEWER}/Arcanum.TerrainViewer.Tools.csproj"
SCRIPT_FOLDERS = ("src/Arcanum.Godot/", f"{VIEWER}/")  # res:// of each Godot project
REQUIRED = ("Arcanum.Session", "Arcanum.World", "Arcanum.Presentation", "Arcanum.TerrainViewer", "Arcanum.TerrainViewer.Core", "Arcanum.TerrainViewer.Tools")
CONFIGURATIONS = ("Debug", "ExportRelease")
# The methods of the client whose steps keep their order, and of them those that must go on to reset the same fields.
CLIENT = "Arcanum.TerrainViewer.TerrainViewerApp"
RESETS = tuple(f"{CLIENT}.{name}" for name in ("ClearReadyMetrics", "StopAreaTransitions", "ReplaceAreaSession", "_ExitTree"))
ORDER = (*(f"{CLIENT}.{name}" for name in ("ProcessViewerFrame", "AdvanceWorldGrid", "_Ready")), *RESETS)
SHOWN_LINES = 60
PASS, DIFFERENT, NOT_COMPARED = 0, 1, 2
# $0 dotnet, $1 the checkout with the comparison, $2 the work folder, then the comparison's arguments. The report also goes to the run's log.
SCRIPT = """cd "$2/head" && "$0" msbuild "$2/both.proj" -t:Restore -m -v:q -nologo && "$0" msbuild "$2/both.proj" -t:Build -m -v:q -nologo || exit 2
cd "$1" && "$0" build tools/il-compare/Arcanum.IlCompare.csproj -c Release -v q --nologo || exit 2
work="$2"; tool="$1/tools/il-compare/bin/Release/net10.0/Arcanum.IlCompare.dll"; dotnet="$0"; shift 2
"$dotnet" "$tool" "$@" > "$work/report.txt"; code=$?
cat "$work/report.txt"; exit $code"""


def configure(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--base", metavar="REF", help="the commit before the change (default: the merge base of the head and origin/main)")
    parser.add_argument("--head", metavar="REF", default="HEAD", help="the commit after it (default HEAD; uncommitted changes are never compared)")
    parser.add_argument("--configuration", choices=CONFIGURATIONS, default=CONFIGURATIONS[0],
                        help="Debug (default) keeps every assertion; ExportRelease is the optimized code the player gets")
    parser.add_argument("--move-map", type=Path, metavar="FILE", help="what moved to another class: type|member|same<tab>OLD<tab>NEW per line")
    parser.add_argument("--script-map", type=Path, metavar="FILE", help="more moved Godot scripts than git sees as renames: OLD<tab>NEW res:// path per line")


def moved_scripts(root: Path, base: str, head: str) -> dict[str, str]:
    """The old and the new res:// path of every script that git sees as renamed inside its Godot project."""
    fields = subprocess.run(["git", "-C", str(root), "diff", "-M", "-l100000", "--diff-filter=R", "--name-status", "-z", base, head, "--", *SCRIPT_FOLDERS],
                            check=True, capture_output=True, text=True).stdout.split("\0")
    moved = {}
    for old, new in zip(fields[1::3], fields[2::3]):
        for folder in SCRIPT_FOLDERS:
            if old.startswith(folder) and new.startswith(folder) and new.endswith(".cs"):
                moved[f"res://{old[len(folder):]}"] = f"res://{new[len(folder):]}"
    return moved


def both_project(work: Path, configuration: str) -> str:
    """One MSBuild project that builds both sides at once with one set of worker nodes. Analyzers write no code; the path map gives both one source path."""
    sides = "\n".join(f"    <Side Include={quoteattr(str(work / side / PROJECT))} AdditionalProperties={quoteattr(f'PathMap={work / side}=/_/')} />" for side in ("base", "head"))
    return f"""<Project>
  <ItemGroup>
{sides}
  </ItemGroup>
  <Target Name="Restore"><MSBuild Projects="@(Side)" Targets="Restore" Properties="RestoreLockedMode=true" BuildInParallel="true" /></Target>
  <Target Name="Build"><MSBuild Projects="@(Side)" Targets="Build" Properties="Configuration={configuration};RunAnalyzers=false" BuildInParallel="true" /></Target>
</Project>
"""


def compare(args: argparse.Namespace, root: Path = ROOT, runner: Callable[..., int] = run_queue.run,
            say: Callable[[str], None] = lambda line: print(line, flush=True)) -> int:
    head, _ = package.resolve(root, args.head)
    base, _ = package.resolve(root, args.base or package.git(root, "merge-base", "origin/main", head))
    if base == head and not args.base:
        raise ValueError("the branch has no commit of its own; name two commits with --base and --head")
    if args.head == "HEAD" and package.git(root, "status", "--porcelain", "--untracked-files=no"):
        say("note: this checkout has uncommitted changes; they are not compared")
    versions = {commit: sdk.parse_version(package.git(root, "show", f"{commit}:global.json"), f"global.json of {commit[:10]}") for commit in (base, head)}
    if len(set(versions.values())) > 1:
        raise ValueError(f"the two commits pin different SDKs ({versions[base]}, {versions[head]}): their compilers write different code")
    scripts = moved_scripts(root, base, head)
    if args.script_map:
        scripts.update(line.split("\t", 1) for line in args.script_map.read_text(encoding="utf-8").splitlines() if line)
    if args.move_map and not args.move_map.is_file():
        raise ValueError(f"no move map {args.move_map}")
    say(f"il-compare base {base[:10]} head {head[:10]} {args.configuration}, {len(scripts)} moved Godot scripts")
    work = Path(tempfile.mkdtemp(prefix="arcanum-il-compare-")).resolve()
    logs: list[Path] = []
    try:
        for side, commit in (("base", base), ("head", head)):
            package.extract(root, commit, work / side)
        (work / "both.proj").write_text(both_project(work, args.configuration), encoding="utf-8")
        (work / "scripts.tsv").write_text("".join(f"{old}\t{new}\n" for old, new in sorted(scripts.items())), encoding="utf-8")
        built = [str(work / side / VIEWER / ".godot" / "mono" / "temp" / "bin" / args.configuration) for side in ("base", "head")]
        dotnet = os.environ.get("DOTNET") or str(sdk.folder(version=versions[head]) / "dotnet")
        code = runner("dotnet", ["/bin/sh", "-c", SCRIPT, dotnet, str(root), str(work), *built, "--script-map", str(work / "scripts.tsv"), "--require", ",".join(REQUIRED),
                                 "--order", ",".join(ORDER), "--resets", ",".join(RESETS), *(["--move-map", str(args.move_map.resolve())] if args.move_map else [])],
                      label="il-compare", quiet=True, log_sink=logs.append)
        report = work / "report.txt"
        lines = report.read_text(encoding="utf-8").splitlines() if report.is_file() else []
    finally:
        shutil.rmtree(work, ignore_errors=True)
    where = f"; the whole report: {logs[-1]}" if logs else ""
    verdict = lines[-1] if lines else ""
    if (code, verdict[:15]) not in ((PASS, "il-compare PASS"), (DIFFERENT, "il-compare FAIL")):
        say(f"il-compare NOT COMPARED: a build or the comparison did not finish (exit {code}){where}")
        return code if code > DIFFERENT else NOT_COMPARED
    shown = [line for line in lines[:-1] if not line.startswith("same ") and (args.move_map or line.startswith("  pins: ") or (code == DIFFERENT) != line.startswith("  tolerated"))]
    for line in shown[:SHOWN_LINES]:
        say(line)
    if len(shown) > SHOWN_LINES:
        say(f"... {len(shown) - SHOWN_LINES} more lines")
    say(f"{verdict}{where}")
    return code


def run(args: argparse.Namespace) -> int:
    try:
        return compare(args)
    except (package.PackageError, sdk.SdkError, OSError, subprocess.CalledProcessError) as error:
        raise ValueError(str(error)) from error
