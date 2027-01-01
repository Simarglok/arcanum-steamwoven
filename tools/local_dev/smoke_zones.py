"""ARC-DEV-396: smoke zones (option A of the smoke speed diagnosis, see docs/workflow/toolchain.md): a core zone, heavy zones with
triggers, and a complete run.

A zone is a set of map smoke stages (and, for `crash-site`, the Crash Site smoke) that a change can break together.
`core` holds every cheap stage, so the runner (smoke.py, ARC-DEV-391) groups it into 23 viewer processes by
configuration (ARC-DEV-5513). The heavy zones are the stages that cost minutes each (`walk`, `container-click`) and the three-map `census` sample and the Crash
Site smoke; they run only when a changed file names them. `complete` is the nightly run (`./arcanum smoke complete`, what
`./arcanum daily` runs): the whole map batteries and the Crash Site smoke of `full`, then every stage the viewer accepts,
so no stage goes unprotected.

`./arcanum smoke pr --auto` reads the diff against the merge base with `origin/main` and picks the zones through TRIGGERS.
At a PR a `complete` selection runs `core` + the Crash Site smoke (PR_COMPLETE, ARC-DEV-2223); `./arcanum smoke verify-pr` checks before a merge
that the selection has a passing run.
The table is a safe miss when it lacks a row: a changed file that no rule names selects `complete`, and so does a file of
the shared data, save schema, render or shared UI code. A file that no smoke can cover (documents, unit tests, research and
packaging tools) selects nothing, and a diff of such files runs no smoke and says so.

A row that names a file also holds when the file lies in a subfolder of the row's folder. A file split out of another one names it in a
comment line, `// smoke zones: as src/Arcanum.Godot/Maps/TerrainViewerArea.cs`, and then also selects what that file selects (ARC-DEV-5895); a
file with several origins has a line for each. test_zone_origins.py fails for a client or session file that was split out and lacks the line.
"""
from __future__ import annotations

from dataclasses import dataclass
import os
from pathlib import Path
from fnmatch import fnmatchcase
import re
import subprocess
from typing import Callable, Iterable, Sequence

from .source_files import source_files

ROOT = Path(__file__).resolve().parents[2]
CORE, WALK, CONTAINER_CLICK, CRASH_SITE, CENSUS, SOAK, DIRECT_WARM, COMPLETE = ("core", "walk", "container-click", "crash-site", "census",
                                                                 "soak", "direct-warm", "complete")


@dataclass(frozen=True)
class Zone:
    """One zone: its name, what it covers, the stages it runs (None for `core`: every stage no heavy zone holds) and
    whether it runs the Crash Site smoke."""
    name: str
    summary: str
    stages: tuple[str, ...] | None = None
    crash_site: bool = False


ZONES: dict[str, Zone] = {zone.name: zone for zone in (
    Zone(CORE, "every cheap stage, grouped into a few processes by configuration"),
    Zone(WALK, "the walk over the main map's window moves (a stub of about 5 seconds, the first window move drawn; the whole route is the headless QuestScenarioWindowWalkRealDataTests, ARC-DEV-4490)", stages=("walk",)),
    Zone(CONTAINER_CLICK, "containers of the town window clicked as the player does (a sample of 3 containers, under a minute; every container with --all: about 10 minutes; the open rules of every container are the headless QuestScenarioContainerRealDataTests)",
         stages=("container-click",)),
    Zone(CRASH_SITE, "the Crash Site smoke: the pinned exterior and the cave", crash_site=True),
    Zone(CENSUS, "a windowed sample of three maps (the main map, the Crash Site cave, K'na Tha) opened in turn for texture and art preparation and frame stalls; the whole catalogue runs headless in AreaMapCensusRealDataTests (ARC-DEV-4416)", stages=("census",)),
    Zone(SOAK, "the leak soak: windows, quick save and load and map exits in a loop for ARC_SOAK_STAGE_MINUTES (6 by default), the "
               "resource counters watched for growth (ARC-DEV-1398), and its window moves alone with the AI host on (ARC-DEV-3845); only on request, "
               "never part of a PR or the complete run", stages=("soak", "soak-moves")),
    Zone(DIRECT_WARM, "the copies of the direct HD frames made ahead, on the player's pack (`--env ARC_HD_PACK=...`; ARC-RENDER-3095); only on request, "
                      "the headless self-test checks the same rules on a synthetic pack", stages=("direct-warm",)),
)}
HEAVY = tuple(name for name in ZONES if name != CORE)
CHOICES = (*ZONES, COMPLETE)
# ARC-DEV-2223: what a PR must run when `--auto` selects `complete` (a wide diff, or a file no row names): the Crash Site
# smoke and `core`. The heavy zones and the map batteries of the complete run are the daily
# build's (`--zones complete` still runs all of it by hand).
PR_COMPLETE = (CORE, CRASH_SITE)
# The batteries of the full chain already vouch for these two stages, so the complete run does not list them again.
IN_BATTERIES = frozenset({"map", "resources"})
# ARC-DEV-1398: a zone that runs only when named (`--zones soak`, or `--stages soak`): a diff never selects it, `complete` leaves it out (the
# daily build must not grow by minutes of a leak check whose limits are tuned by hand).
ON_REQUEST = frozenset({SOAK, DIRECT_WARM})  # the second needs an HD pack, which an ordinary run is not given


def zone_stages(name: str, known: Sequence[str]) -> tuple[str, ...]:
    """The stages of one zone; `core` is every stage of `known` (the viewer's MapSmokeStageNames) no heavy zone holds, so a
    stage the viewer gains lands in `core` until a heavy zone claims it."""
    if name == CORE:
        heavy = {stage for zone in ZONES.values() for stage in zone.stages or ()}
        return tuple(stage for stage in known if stage not in heavy)
    return ZONES[name].stages or ()


def complete_stages(known: Sequence[str]) -> tuple[str, ...]:
    """Every stage the complete run lists after its batteries: all of them but the two the batteries vouch for, the core
    stages first and the heavy zones' last."""
    return tuple(stage for name in ZONES if name not in ON_REQUEST for stage in zone_stages(name, known) if stage not in IN_BATTERIES)


def stages_of(zones: Sequence[str], known: Sequence[str]) -> tuple[str, ...]:
    """The stages of the chosen zones (all of them for `complete`), the core stages first."""
    return tuple(dict.fromkeys(stage for name in ZONES if name in zones or (COMPLETE in zones and name not in ON_REQUEST)
                               for stage in zone_stages(name, known)))


# Path patterns (fnmatch on the repository-relative path with `/`; `*` also crosses `/`; a trailing `/` is a whole folder)
# and the zones a changed file selects. A file takes the union of every rule it matches; an empty zone list says that no
# smoke covers the file; a file no rule matches selects `complete`.
_NONE: tuple[str, ...] = ()
_ALL = (COMPLETE,)
_V = "tools/terrain-viewer/Godot/"  # the tool project: smoke, probes, self-test, HD review
_C = "src/Arcanum.Godot/"  # the game client (ARC-DEV-4710)
TRIGGERS: tuple[tuple[str, tuple[str, ...], str], ...] = (
    # no smoke covers these
    ("docs/", _NONE, "documents"), ("*.md", _NONE, "documents"), ("tests/", _NONE, "unit tests"),
    ("experiments/", _NONE, "labs"), (".gitattributes", _NONE, "repository settings"),
    (".gitignore", _NONE, "repository settings"),
    (".github/", _NONE, "issue forms and the workflows on GitHub (ARC-DEV-5845)"),
    (".worktreeinclude", _NONE, "files copied into a new worktree"), ("LICENSE", _NONE, "licence"),
    ("icon.png", _NONE, "the project's icon in Orca, read by nothing else (ARC-DEV-6105)"),
    ("assets/steam-library/", _NONE, "pictures for a Steam library, read by no game code until the launcher of #7043 (ARC-UI-7042)"),
    ("assets/readme/", _NONE, "pictures of the README, read by no game code (ARC-DEV-7056)"),
    ("tools/research/", _NONE, "research probes"), ("tools/hd_pack/", _NONE, "HD pack tool"),
    ("tools/hd-interface-import/", _NONE, "HD import tool"), ("tools/hd_font/", _NONE, "font tool"),
    ("tools/font_pilot/", _NONE, "font trial tool"),
    ("tools/code_questions/", _NONE, "questions of the code-finding baseline"),
    ("tools/load_scenario/", _NONE, "frame time comparison of two commits"),
    ("tools/steamwoven_ui/", _NONE, "Steamwoven kit tools"),
    ("tools/pad_kit/", _NONE, "the tool that draws the gamepad's kit"),
    ("tools/pad_prototype/", _NONE, "the page for the gamepad's look and handling, read by no game code (ARC-DEV-7081)"),
    ("tools/original-oracle/", _NONE, "oracle"), ("tools/terrain-inspect/", _NONE, "inspect tool"), ("tools/il-compare/", _NONE, "comparison of compiled code"), ("tools/input/", _NONE, "input evidence summary"),
    ("tools/local_dev/*", _NONE, "launcher tooling"), ("tools/menubar/", _NONE, "queue menu-bar app (ARC-DEV-1344)"),
    ("tools/docs_check.py", _NONE, "documentation check"), ("tools/reconstruction_names.json", _NONE, "list of the documentation check and a root test"), ("*.uid", _NONE, "Godot ids"),
    (_V + "tools/", _NONE, "viewer export and validation scripts"),
    (_V + "HdReview/", _NONE, "the HD review viewer (a debug mode, no smoke)"),
    # the runner itself: one zone proves it still runs
    ("tools/local_dev/smoke*", (CORE,), "smoke runner"), ("tools/local_dev/launch.py", (CORE,), "viewer arguments"),
    ("tools/local_dev/run_queue.py", (CORE,), "queue"), ("tools/local_dev/start_check.py", (CORE,), "start check"),
    ("tools/local_dev/sdk.py", (CORE,), "SDK folder"),
    ("tools/local_dev/config.py", (CORE,), "inputs"), ("arcanum", (CORE,), "launcher script"), ("tools/arcanum-local", (CORE,), "launcher"),
    ("src/Arcanum.Executable/", (CORE,), "the executable interpreter (Session reads prototypes through it at every start)"),
    ("src/Arcanum.Input.Godot/", (CORE,), "the input adapter the viewer compiles"),
    ("tests/Arcanum.World.Tests/*Fixture.cs", (CORE,), "fixtures the viewer compiles"),
    # the cheap stages: ordinary game and viewer code
    ("src/Arcanum.Simulation/", (CORE,), "simulation"), ("src/Arcanum.Session/", (CORE,), "session"),
    ("src/Arcanum.World/", (CORE,), "world"), ("src/Arcanum.Scripting/", (CORE,), "scripting"),
    ("src/Arcanum.Input/", (CORE,), "input"), (_V + "*.cs", (CORE,), "viewer tools"), (_C + "*.cs", (CORE,), "viewer"), ("tools/terrain-viewer/Core/", (CORE,), "viewer tool code"),
    # ARC-DEV-4426: the client models and the quest kit sit in the root of Presentation; its subfolders are shared by every screen
    ("src/Arcanum.Presentation/*", (CORE,), "client models"),
    ("assets/pad-kit/", (CORE,), "the parts of the gamepad interface"),
    # shared code every stage draws or loads through
    ("src/Arcanum.Data/", _ALL, "shared data readers"), ("src/Arcanum.Presentation/Animation/", _ALL, "shared presentation"), ("src/Arcanum.Presentation/Audio/", _ALL, "shared presentation"), ("src/Arcanum.Presentation/Display/", _ALL, "shared presentation"),
    ("src/Arcanum.Presentation/Hud/", _ALL, "shared presentation"), ("src/Arcanum.Presentation/Movies/", _ALL, "shared presentation"), ("src/Arcanum.Presentation/Steamwoven/", _ALL, "shared presentation"),
    ("src/Arcanum.Session/Saves/GameSaveLibrary.cs", _ALL, "save schema"), ("src/Arcanum.Session/*/GameSessionSnapshot*", _ALL, "save schema"),
    ("src/Arcanum.Session/Saves/GameSessionSaveSlot.cs", _ALL, "save schema"),
    (_C + "*/TerrainCanvas*", _ALL, "shared render"), (_C + "Rendering/TerrainCameraController.cs", _ALL, "shared render"),
    (_C + "Rendering/TerrainTextureCache.cs", _ALL, "shared render"), (_C + "Rendering/AreaChunkTextureCache.cs", _ALL, "shared render"),
    (_C + "Rendering/AreaDrawItem.cs", _ALL, "shared render"),     ("src/Arcanum.World/Clock/AreaFrameDriver.cs", _ALL, "shared render"), ("src/Arcanum.Presentation/CameraPolicy.cs", _ALL, "shared render"),
    ("src/Arcanum.Presentation/FramePacingPolicy.cs", _ALL, "shared render"),
    ("src/Arcanum.Presentation/AreaVisibilityIndex.cs", _ALL, "shared render"),
    ("src/Arcanum.Presentation/AreaSlotAssignment.cs", _ALL, "shared render"), ("src/Arcanum.Presentation/AreaCarriedTexels.cs", _ALL, "shared render"),
    ("src/Arcanum.Presentation/AreaPanelArt.cs", _ALL, "shared UI"), ("src/Arcanum.Presentation/AreaTextFonts.cs", _ALL, "shared UI"),
    (_C + "Interface/AreaTextFonts.cs", _ALL, "shared UI"), ("src/Arcanum.Presentation/AreaInterfaceWindows.cs", _ALL, "shared UI"),
    ("assets/fonts/", _ALL, "shared UI"), ("src/Arcanum.Presentation/AreaHdFontPlaces.cs", _ALL, "shared UI"),
    ("src/Arcanum.Presentation/ViewerStoragePaths.cs", _ALL, "viewer settings paths"),
    ("*.csproj", _ALL, "project"), ("*.sln", _ALL, "project"), ("*.props", _ALL, "build settings"), ("*.targets", _ALL, "build settings"),
    ("*.rsp", _ALL, "build settings"), ("global.json", _ALL, "SDK pin"), ("*packages*.lock.json", _ALL, "packages"),
    ("*.tscn", _ALL, "scene"), (_V + "project.godot", _ALL, "Godot project"), (_V + "export_presets.cfg", _ALL, "export"),
    (_C + "project.godot", _ALL, "Godot project"), (_C + "export_presets.cfg", _ALL, "export"),
    # walk: window moves, walk and path code, the loader
    (_V + "TerrainViewerAreaMapWalkSmoke.cs", (WALK,), "walk stage"),     (_C + "Maps/TerrainViewerAreaMap.cs", (WALK,), "map window"), (_C + "Maps/TerrainViewerAreaMapVault.cs", (WALK,), "map window"),
    (_C + "Goals/TerrainViewerHeroRequests.cs", (WALK,), "hero walk requests"), (_C + "Goals/TerrainViewerHeroRuns.cs", (WALK,), "hero walk runs"),
    (_C + "Movement/TerrainViewerHeroLocation.cs", (WALK,), "hero location"),
    ("src/Arcanum.World/Items/AreaInventoryApproach.cs", (CORE, WALK, CONTAINER_CLICK), "loot and pickup approach"), (_C + "Input/TerrainViewerStickWalk.cs", (WALK,), "held walk"),
    (_C + "TerrainViewerWorld.cs", (WALK,), "world loop"),
    (_C + "Maps/TerrainViewerAreaMapStream.cs", (WALK,), "window moves"),
    ("src/Arcanum.Simulation/Navigation/", (WALK,), "paths"), ("src/Arcanum.Simulation/Movement/", (WALK,), "movement"),
    ("src/Arcanum.Simulation/Residency/", (WALK,), "sector residency"),
    ("src/Arcanum.Simulation/Ai/ExecutorHeroWalkGoals.cs", (WALK,), "hero walk goals"),
    ("src/Arcanum.Simulation/Party/CompanionFollow.cs", (WALK,), "follow routes"),
    (_C + "Movement/TerrainViewerMovement.cs", (WALK,), "movement"), (_C + "Animation/ViewerBodies.cs", (WALK,), "body moves"),
    (_C + "ChangeOfPlace/TerrainViewerAreaMapTransfer.cs", (WALK,), "window transfers"),
    ("src/Arcanum.World/Clock/AreaRealSteps.cs", (WALK,), "steps"), ("src/Arcanum.World/Animation/AreaBodyMoves.cs", (WALK,), "body moves"),
    ("src/Arcanum.World/Ai/AreaAiMovers.cs", (WALK,), "movers"), ("src/Arcanum.Simulation/Travel/", (WALK,), "travel routes"),
    ("src/Arcanum.Simulation/Ai/NpcRouteRules.cs", (WALK,), "NPC routes"),
    ("src/Arcanum.Session/ChangeOfPlace/GameSessionTransfer.cs", (WALK,), "transfers"), ("src/Arcanum.Session/ChangeOfPlace/GameSessionChangeOfPlaceMovers.cs", (WALK,), "movers"),
    ("src/Arcanum.World/*/AreaRoute*", (WALK,), "routes"), ("src/Arcanum.World/*/AreaResiden*", (WALK,), "residency"),
    ("src/Arcanum.World/*/AreaMapLoad*", (WALK,), "window load"), ("src/Arcanum.World/*/AreaLoad*", (WALK,), "window load"),
    ("src/Arcanum.World/ChangeOfPlace/AreaMapTransfers.cs", (WALK,), "window transfers"), ("src/Arcanum.World/ChangeOfPlace/AreaMapChange.cs", (WALK, CRASH_SITE), "map change decisions (ARC-DEV-4418)"), ("src/Arcanum.World/*/Terrain*", (WALK,), "terrain loader"),
    ("src/Arcanum.World/Maps/AreaMapStreamPolicy.cs", (WALK,), "window move policy (ARC-DEV-4445)"), ("src/Arcanum.World/Navigation/AreaWindowRouteSteer.cs", (WALK,), "route steering (ARC-DEV-4445)"),
    ("src/Arcanum.World/Residency/SectorTerrain.cs", (WALK,), "sector terrain"), ("src/Arcanum.World/Residency/LoadedSectorChart.cs", (WALK,), "sector chart"),
    ("src/Arcanum.World/Residency/AreaSectorChart.cs", (WALK,), "sector chart"), ("src/Arcanum.World/Goals/HeroRequests.cs", (WALK,), "hero requests"),
    ("src/Arcanum.World/Goals/GoalStepper.cs", (WALK,), "goal stepping"), ("src/Arcanum.World/Maps/MapResidentRows.cs", (WALK,), "resident rows"),
    ("src/Arcanum.Session/Residency/GameSessionResidency.cs", (WALK,), "residency"), ("src/Arcanum.Session/*/GameSessionSector*", (WALK,), "sectors"),
    ("src/Arcanum.Session/Movement/GameSessionCells.cs", (WALK,), "cells"), ("src/Arcanum.Session/Clock/GameSessionRealSteps.cs", (WALK,), "steps"),
    # container-click: picking, clicks on containers, roofs, locks
    (_V + "TerrainViewerContainerClickSmoke.cs", (CONTAINER_CLICK,), "container-click stage"),
    (_C + "Items/TerrainViewerAreaContainerLoot.cs", (CONTAINER_CLICK,), "container loot"),
    (_V + "TerrainViewerContainerLootSmoke.cs", (CONTAINER_CLICK,), "container loot"),
    (_C + "Rendering/TerrainViewerAreaRoofs.cs", (CONTAINER_CLICK,), "roofs"), (_C + "Interface/TerrainViewerAreaHover.cs", (CONTAINER_CLICK,), "hover and picking"),
    (_C + "Interface/ViewerCursor.cs", (CONTAINER_CLICK,), "cursor"), (_C + "Goals/TerrainViewerHeroUse.cs", (CONTAINER_CLICK,), "use clicks"),
    ("src/Arcanum.World/Interface/AreaObjectPress.cs", (CONTAINER_CLICK,), "the press on an object"),
    ("src/Arcanum.World/Interface/AreaCellPicking.cs", (CONTAINER_CLICK,), "cell picking"), ("src/Arcanum.World/*/AreaHover*", (CONTAINER_CLICK,), "hover"),
    ("src/Arcanum.World/Items/AreaContainerLoot.cs", (CONTAINER_CLICK,), "container loot"),
    ("src/Arcanum.World/Locks/AreaLockpicks.cs", (CONTAINER_CLICK,), "locks"), ("src/Arcanum.Simulation/Locks/", (CONTAINER_CLICK,), "locks"),
    ("src/Arcanum.Session/Locks/GameSessionLocks.cs", (CONTAINER_CLICK,), "locks"), ("src/Arcanum.Session/Locks/LockKeySearch.cs", (CONTAINER_CLICK,), "locks"), ("src/Arcanum.Session/Skills/GameSessionPickLock.cs", (CONTAINER_CLICK,), "locks"),
    # crash-site: the pinned exterior, the cave, their inputs
    ("src/Arcanum.World/Maps/CrashSiteProfile.cs", (CRASH_SITE,), "Crash Site profile"),
    ("src/Arcanum.World/ChangeOfPlace/AreaTransition.cs", (CRASH_SITE,), "map transitions"), ("src/Arcanum.World/Locks/AreaPortals.cs", (CRASH_SITE,), "portals"),
    ("src/Arcanum.World/Maps/AreaStartMapAreas.cs", (CRASH_SITE,), "start areas"), ("src/Arcanum.World/ChangeOfPlace/AreaNewGameStart.cs", (CRASH_SITE,), "new game start"),
    ("src/Arcanum.World/*/Terrain*", (CRASH_SITE,), "terrain loader"), ("src/Arcanum.World/*/AreaMapLoad*", (CRASH_SITE,), "map load"),
    (_C + "Maps/TerrainViewerArea.cs", (CRASH_SITE,), "area mode"), (_C + "ChangeOfPlace/TerrainViewerAreaTransition.cs", (CRASH_SITE,), "transitions"),
    (_C + "Locks/TerrainViewerAreaPortals.cs", (CRASH_SITE,), "portals"), (_V + "TerrainViewerAreaPortalSmoke.cs", (CRASH_SITE,), "portals"),
    (_C + "ChangeOfPlace/TerrainViewerTeleport.cs", (CRASH_SITE,), "teleport"), (_C + "ChangeOfPlace/TerrainViewerChangeOfPlace.cs", (CRASH_SITE,), "change of place"),
    # census: the catalogue and the map readers
    # ARC-DEV-4425: members that moved out of files with their own rows keep what those selected
    (_V + "TerrainViewerAppSmokeParts.cs", _ALL, "the client's start smoke members"),
    (_C + "Diagnostics/TerrainViewerToolSeams.cs", (WALK, CENSUS), "walk and census seams"),
    (_V + "TerrainViewerAreaMapCensus.cs", (CENSUS,), "census stage"), ("src/Arcanum.World/Maps/AreaMapRecords.cs", (CENSUS,), "map records"),
    ("src/Arcanum.World/Maps/WholeMapMobileRows.cs", (CENSUS,), "whole-map rows"), ("src/Arcanum.World/Maps/MapResidentRows.cs", (CENSUS,), "map rows"),
    ("src/Arcanum.World/Maps/AreaStartMapAreas.cs", (CENSUS,), "map catalogue"),
)


# Two viewer files that every new smoke stage touches (its name in MapSmokeStageNames, its dispatch line) also hold shared
# logic: the viewer's start and stage dispatch, and the window moves. They select `core`; only a change to a line that is
# more than such a registration adds the zones here (always, when the diff's lines cannot be read).
REGISTRATIONS: dict[str, tuple[re.Pattern[str], tuple[str, ...]]] = {
    # the client's start and load path: any code line selects the shared zones (its dispatch lines are in the tool app's file)
    _C + "TerrainViewerApp.cs": (re.compile(r"^\s*$|^\s*//"), (COMPLETE,)),
    _V + "TerrainViewerNativeSmoke.cs": (re.compile(r"^\s*$|^\s*//|^[\s}{]*(else )?if \((\w+ is not null && )?(Stage\(|only\??\.Contains\()\"[a-z0-9-]+\"\)( == true)?\) *[{]? *await \w+\([^;]*\);"),
                                 (COMPLETE,)),
    _V + "TerrainViewerAreaMapStreamSmokeParts.cs": (re.compile(r"^\s*$|MapSmokeStageNames\s*=\s*\[|^\s*\"[a-z0-9-]+\",\s*$"), (WALK,)),
}


def pattern_matches(pattern: str, path: str) -> bool:
    """A trailing `/` names a whole folder; otherwise fnmatch with `*` crossing `/`. A source file also fits by its name when it lies in a
    subfolder of the pattern's folder, so a row holds after its file moves into a topic folder."""
    if pattern.endswith("/"):
        return path.startswith(pattern)
    folder, slash, name = pattern.rpartition("/")
    return fnmatchcase(path, pattern) or (bool(slash) and path.endswith(".cs") and path.startswith(folder + slash)
                                          and fnmatchcase(path.rpartition("/")[2], name))


ORIGIN = re.compile(r"^[ \t]*// smoke zones: as (\S+\.cs)[ \t]*\r?$", re.M)
Text = Callable[[str], "str | None"]


def located(path: str) -> list[str]:
    """`path` and, when it is not there, the files of its name in the subfolders of its project."""
    if (ROOT / path).is_file():
        return [path]
    home = _V if path.startswith(_V) else "/".join(path.split("/")[:2])
    return [path, *(found.relative_to(ROOT).as_posix() for found in source_files(ROOT / home, path.rpartition("/")[2]))]


def source_text(path: str, mark: str = "") -> str | None:
    """The text of a source file as it is now, or as it was in the commit `mark` when the diff deletes it; None without either."""
    if (ROOT / path).is_file():
        return (ROOT / path).read_text(encoding="utf-8-sig", errors="replace")
    try:
        return git_output("show", f"{mark}:{path}") if mark else None
    except ValueError:
        return None


def origins(path: str, text: Text = source_text) -> list[str]:
    """The file itself and every file whose zones it takes: the ones its ORIGIN lines name and, for XSmokeParts.cs of the tool
    project (ARC-DEV-4425), the X.cs of the client (ARC-DEV-4710) or of the tool project; and theirs in turn."""
    found = [path]
    for each in found:  # grows while it is read
        more = [near for name in ORIGIN.findall(text(each) or "") for near in located(name)] if each.endswith(".cs") else []
        if each.startswith(_V) and each.endswith("SmokeParts.cs") and each not in REGISTRATIONS:
            name = each[len(_V):-len("SmokeParts.cs")].rpartition("/")[2] + ".cs"
            more += [_V + name, *located(_C + name)]
        found += [other for other in dict.fromkeys(more) if other not in found]
    return found


def zones_of(path: str, lines: Callable[[str], Sequence[str]] | None = None, text: Text = source_text) -> set[str] | None:
    """The zones one changed file selects (empty: no smoke covers it), None when no row names it or an origin of it."""
    sources = origins(path, text)
    rows = [(pattern, zones) for pattern, zones, _ in TRIGGERS if any(pattern_matches(pattern, source) for source in sources)]
    if not rows:
        return None
    vetoed = any(not zones for _, zones in rows)  # a `none` row beats the generic rows (`*.csproj`, ...)
    chosen = {zone for pattern, zones in rows if not (vetoed and pattern.startswith("*")) for zone in zones}
    for registered, (plain, extra) in REGISTRATIONS.items():
        if any(pattern_matches(registered, source) for source in sources):
            changed = lines(path) if lines is not None else None
            if changed is None or any(not plain.search(line) for line in changed):
                chosen |= set(extra)
    return chosen


@dataclass(frozen=True)
class Selection:
    """What a diff selects: the zones (in ZONES order; `complete` stands for all of them), the files that selected each
    zone and the files no smoke covers."""
    zones: tuple[str, ...]
    because: dict[str, tuple[str, ...]]
    uncovered: tuple[str, ...]
    files: int
    unmapped: tuple[str, ...] = ()  # ARC-DEV-2223: the files no row names (each selects `complete`, a safe miss)
    click_walk: tuple[str, ...] = ()  # ARC-DEV-2223: the files of click and walk handling (the `walk` and `container-click` rows)

    @property
    def complete(self) -> bool:
        return COMPLETE in self.zones

    @property
    def pr_zones(self) -> tuple[str, ...]:
        """The zones a PR must run (the floor of `--auto`): the chosen ones, with `complete` taken as PR_COMPLETE."""
        return PR_COMPLETE if self.complete else self.zones


def select_zones(paths: Iterable[str], lines: Callable[[str], Sequence[str]] | None = None, text: Text = source_text) -> Selection:
    """The zones the changed files select: the union over files of the rules each matches; a file that matches no rule
    selects `complete` (a missing row is a safe miss); a file whose only rules say `none` is uncovered. `lines` gives the
    changed lines of a file (REGISTRATIONS); without it such a file selects its extra zones as well. `text` gives a file's text (ORIGIN)."""
    paths = sorted(set(path.strip().replace("\\", "/") for path in paths if path.strip()))
    because: dict[str, list[str]] = {}
    uncovered, unmapped = [], []
    for path in paths:
        chosen = zones_of(path, lines, text)
        if chosen is None:
            unmapped.append(path)
            chosen = {COMPLETE}
        if not chosen:
            uncovered.append(path)
        for zone in chosen:
            because.setdefault(zone, []).append(path)
    click_walk = tuple(sorted(set(because.get(WALK, ())) | set(because.get(CONTAINER_CLICK, ()))))
    if COMPLETE in because:
        return Selection((COMPLETE,), {zone: tuple(files) for zone, files in because.items()}, tuple(uncovered), len(paths),
                         tuple(unmapped), click_walk)
    zones = tuple(name for name in ZONES if name in because)
    return Selection(zones, {name: tuple(because[name]) for name in zones}, tuple(uncovered), len(paths), tuple(unmapped),
                     click_walk)


def git_output(*args: str) -> str:
    done = subprocess.run(("git", "-C", str(ROOT), *args), capture_output=True, text=True, check=False,
                          env={**os.environ, "GIT_WORK_TREE": str(ROOT)})  # ARC-DEV-3831: never a shared core.worktree
    if done.returncode != 0:
        raise ValueError(f"git {' '.join(args)} failed: {done.stderr.strip() or done.stdout.strip()}")
    return done.stdout


def changed_files(base: str = "origin/main", git: Callable[..., str] = git_output) -> tuple[str, tuple[str, ...]]:
    """The merge base with `base` and the files changed since it: committed, staged, unstaged and untracked. `git` is the
    output of a git command (tests give a fake)."""
    mark = git("merge-base", base, "HEAD").strip()
    names = git("diff", "--name-only", "--no-renames", mark).splitlines() + \
        git("ls-files", "--others", "--exclude-standard").splitlines()
    return mark, tuple(sorted(set(name.strip() for name in names if name.strip())))


def changed_lines(mark: str, path: str, git: Callable[..., str] = git_output) -> list[str]:
    """The added and removed lines of one file since `mark`."""
    return [line[1:] for line in git("diff", "-U0", "--no-renames", mark, "--", path).splitlines()
            if line[:1] in "+-" and not line.startswith(("+++", "---"))]


def describe(selection: Selection, mark: str, base: str) -> list[str]:
    """The lines `--auto` prints: the base, each chosen zone with the files that chose it, and the files no smoke covers."""
    lines = [f"SMOKE auto: {selection.files} changed files since {base} ({mark[:10] or 'unknown'})"]
    if not selection.zones:
        lines.append("SMOKE auto: no smoke zone covers this diff (" + (", ".join(selection.uncovered[:3]) or "no changes")
                     + (", ..." if len(selection.uncovered) > 3 else "") + "): nothing to run")
    for name in selection.zones:
        files = selection.because.get(name, ())
        lines.append(f"SMOKE auto: zone {name}" + (f" because of {', '.join(files[:3])}"
                     + (f" and {len(files) - 3} more" if len(files) > 3 else "") if files else ""))
    if selection.unmapped:
        lines.append(f"SMOKE auto: {len(selection.unmapped)} file(s) no zone row names, so `complete` is selected (fail closed): "
                     + ", ".join(selection.unmapped[:5]) + (f" and {len(selection.unmapped) - 5} more" if len(selection.unmapped) > 5 else "")
                     + "; add a row to TRIGGERS in tools/local_dev/smoke_zones.py")
    if selection.complete:
        lines.append(f"SMOKE auto: a PR runs {' + '.join(PR_COMPLETE)} for `complete` (the Crash Site smoke and every cheap stage); "
                     "the heavy zones and batteries are the daily build's, core on main is the rolling main smoke's")
    if selection.click_walk:
        lines.append(f"SMOKE auto: click or walk handling changed ({', '.join(selection.click_walk[:3])}"
                     + (f" and {len(selection.click_walk) - 3} more" if len(selection.click_walk) > 3 else "")
                     + "): `smoke pr --stages map` and `smoke self-test` are mandatory too")
    if selection.uncovered and selection.zones:
        lines.append(f"SMOKE auto: not covered by any zone: {len(selection.uncovered)} files (documents, tests, tools)")
    return lines


def parse_zones(value: str | None) -> tuple[str, ...]:
    """`--zones core,walk`: known zone names, in the order given, `complete` standing alone for all of them."""
    if value is None:
        return ()
    zones = tuple(dict.fromkeys(item.strip() for item in value.split(",") if item.strip()))
    unknown = [zone for zone in zones if zone not in CHOICES]
    if not zones or unknown:
        raise ValueError("unknown smoke zone " + ", ".join(unknown or [repr(value)]) + " (known: " + ", ".join(CHOICES) + ")")
    return (COMPLETE,) if COMPLETE in zones else zones
