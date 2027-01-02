"""ARC-DEV-061: the shared smoke runner, `./arcanum smoke`, so threads stop writing their own scratch smoke scripts.

The rule is docs/workflow/toolchain.md#smoke-runner-arc-dev-061 and the scope docs/workflow/tasks.md#smoke-scope. A run
builds the viewer from this checkout (dotnet, through the launch queue), imports its project once when it was never
imported, then runs each smoke as its own quiet `window` run of the queue with a start check on the viewer's
`ARC-DEV-059 viewer start` line for the intended mode, map and smoke. Each smoke gets its own settings folder (the
viewer's *_TEST_PATH files) and an environment without the owner's opt-in variables (DAT_ROOT, ARC_*, ARCANUM_*, the
settings paths), so neither the owner's files nor another smoke's leak into it. A failed smoke does not stop the
chain: every step runs and the summary names each one; a failed build or import, or a stopped run, stops it.

ARC-DEV-063: PASS means every requested stage ran. A smoke passes only when its log holds each requested stage's own
PASS line (a stage the viewer skips, silently or with a NONE/SKIP line, fails it); a stage that needs a hero gets
AUTO_HERO when no --hero is given; a stage the viewer runs only without `map` gets its own run when both are asked for.
"""
from __future__ import annotations

import argparse
import dataclasses
from dataclasses import dataclass
import functools
import json
import os
from pathlib import Path
import re
import shutil
import sys
import threading
from typing import Callable, Mapping, Sequence

from . import bar_windows, config, focus_guard, launch, log_watchdog, red_flag, run_log, run_queue, smoke_history, smoke_pair, smoke_zones, start_check, temp_folders

ROOT = Path(__file__).resolve().parents[2]
VIEWER = Path("tools/terrain-viewer/Godot")
SOLUTION = VIEWER / "Arcanum.TerrainViewer.Tools.sln"
STAGES_SOURCE = VIEWER / "TerrainViewerAreaMapStreamSmokeParts.cs"
DEFAULT_GODOT = "/Applications/Godot_mono.app/Contents/MacOS/Godot"
MAIN_MAP = "Arcanum1-024-fixed"
# The Crash Site smoke: the viewer's pinned Crash Site exterior regression (area mode without --area-map), with the
# ARC-WORLD-009 cave input so it also walks into the cave and back; the hero is the one the lanes' runs used.
CRASH_SITE_TASK = "ARC-WORLD-009"
CRASH_SITE_HERO = "dwarf-male"
# The full map smoke chain (before every ./arcanum package and once a day on main): the Crash Site smoke, then the whole
# map battery (every stage the viewer runs without ARC_AREA_MAP_SMOKE_ONLY) on the main map at the Crash Site, at the town
# and at the generated wilderness sector the map battery is documented at, and on a whole interior map.
FULL_CHAIN: tuple[tuple[str, str, str, str | None], ...] = (
    ("main", MAIN_MAP, "human-male", None),
    ("town", MAIN_MAP, "human-male", "1409,1314"),
    ("wild", MAIN_MAP, "human-male", "1384,239"),
    # ARC-RENDER-036: the elf-female, as the elf-male's wielded boomerang (1-3 normal damage) never gets past a container's
    # damage threshold, so the junk pile stage could not break one on the ruins.
    ("ruins", "elven ruins", "elf-female", None),
)
# The viewer's settings files an automated run may be pointed at (ViewerStoragePaths and the stores that read them).
SETTINGS = ("ALWAYS_RUN", "AUDIO_VOLUMES", "GAME_SETTINGS", "LAUNCHER_SETTINGS",
            "WORLD_DIAGNOSTIC_SETTINGS", "WORLD_DIAGNOSTIC_ZOOM")
STAGES_ENV = "ARC_AREA_MAP_SMOKE_ONLY"


def settings_file(name: str) -> str:
    """The file a smoke's settings variable names: a settings file (arcanum.cfg format, ARC-UI-1130) for the player's settings, the
    JSON of the WORLD diagnostic's own preferences for the diagnostic's."""
    return name.lower() + (".json" if name.startswith("WORLD_DIAGNOSTIC") else ".cfg")


# ARC-DEV-395: the stages that check a sample unless --all (the viewer reads ALL_ENV: docs/workflow/toolchain.md#smoke-runner-arc-dev-061).
# ARC-DEV-3116: `slides` is one of them: it ends each installed movie by the key skip after its checks, and plays every movie to its end with --all
# (the complete run and the daily build always do).
SAMPLED_STAGES = frozenset({"container-click", "slides"})  # ARC-DEV-4490: `walk` is a stub always, its whole route a headless test
ALL_ENV = "ARC_SMOKE_ALL"
# ARC-RENDER-3107: `--env ARC_SMOKE_MODULE=Vormantown` runs a map smoke on another module of the installation (the launcher reads it; the viewer gets --module).
MODULE_ENV = "ARC_SMOKE_MODULE"
# The owner's opt-in data, smoke and settings variables never reach a smoke (as in the player package); the queue's stay.
DROPPED_PREFIXES = ("ARC_", "ARCANUM_", "DAT_ROOT", "LAUNCHER_SETTINGS_", "WORLD_DIAGNOSTIC_", "ALWAYS_RUN_",
                    "AUDIO_VOLUMES_", "GAME_SETTINGS_")
KEPT_VARIABLES = frozenset({run_queue.TICKET_ENV, run_queue.KIND_ENV})
STOPPED = 128  # an exit at or above it is a stopped run (128+N), which ends the chain
NAME = re.compile(r"^[A-Z][A-Z0-9_]*$")
RESERVED = frozenset({"PATH", "DOTNET_ROOT", "HOME", "GODOT", "__GODOT_SHELL_ENV_SET"})  # the canonical start's own
BATTERY_MINUTES = 60.0  # a whole map battery (no stage list) runs about 2 minutes; the queue's window default is 30
# ARC-DEV-390: the seconds each step declares to the launch queue, which puts a short run ahead of a long one that arrived a
# little before it (run_queue.ORDER_WEIGHT). Measured for the smoke speed diagnosis (ARC-DEV-384, deleted; see docs/workflow/toolchain.md): a run with no
# stage worth naming is its map load (5 to 13 s with start and exit, ARC-DEV-7091) plus 0-2 s per cheap stage; the whole map battery
# 25 s (declared with room for a loaded Mac); the self-test 24 s with a window and 12 s headless; the Crash Site smoke 98 s;
# a project import 3 s warm; a viewer build 12 s warm, 45 s cold. The stages that stand out add their own time: `walk`
# (a stub of a few seconds since ARC-DEV-4490; its 525 s whole route is a headless test) and `container-click` on the town 675 s in full, and about a fifth of that as a sample (ARC-DEV-395:
# the default; the sampled figures are estimates, not measured); `census` is a windowed sample of three maps since ARC-DEV-4416 (the
# catalogue itself runs headless in AreaMapCensusRealDataTests) and takes 12 s (measured), so it is no slow stage.
SLIDES_SKIP_SECONDS = 90.0  # ARC-DEV-3116: `slides` with the movies ended by the key skip (measured 89 s; about 232 s with every movie played to its end)
RUN_SECONDS = 15.0  # a viewer run with no stage on top of it
STAGE_SECONDS = 1.5  # each cheap stage: the mean of the 98 stages of up to 6 s (journal of 2027-01-01)
BATTERY_SECONDS = 60.0  # the whole map battery with its load
CRASH_SITE_SECONDS = 110.0
SELF_TEST_SECONDS = {"window": 30.0, "quick": 15.0}
BUILD_SECONDS, IMPORT_SECONDS = 30.0, 5.0
IMPORT_MINUTES = 30.0  # a first import of a new checkout is not the warm 3 s (the limit the headless run had)
SLOW_STAGES = {"container-click": 700.0, "soak": 420.0, "soak-moves": 420.0, "slides": 260.0, "talk-teleport": 45.0,
               "bar": 26.0, "map": 35.0, "pad": 65.0, "pad-choice": 25.0, "pad-slots": 35.0, "pad-start": 40.0, "pad-turn": 35.0, "press-key": 20.0}  # in full (--all); `soak` and `soak-moves` at their default 6 minutes (ARC-DEV-1398)
# ARC-DEV-5513: `talk-teleport` measured 60 s; the other stages of its group take less than STAGE_SECONDS, the whole group 73 s
SAMPLED_SLOW_SECONDS = {"container-click": 60.0, "slides": SLIDES_SKIP_SECONDS}  # as the sample they run by default


def estimate(stages: Sequence[str], full: bool = False) -> float:
    """ARC-DEV-390: the seconds a viewer run of these stages is expected to take (() is the whole map battery), the
    estimate the queue orders it by; `full` is a run with --all, whose sampled stages run in full. Declared, not measured
    per run: a wrong one only costs its run a different place in the queue."""
    if not stages:
        return BATTERY_SECONDS
    slow = SLOW_STAGES if full else {**SLOW_STAGES, **SAMPLED_SLOW_SECONDS}
    return RUN_SECONDS + sum(slow.get(stage, STAGE_SECONDS) for stage in stages)


WATCHDOG_FAIL = 4  # a smoke that exited 0 whose log hits a fail rule of the log watchdog (ARC-DEV-4150)
STAGE_NOT_RUN = 3  # a smoke that exited 0 without the PASS line of a requested stage (ARC-DEV-063)
# The lists of stages below hold one stage per line, so two branches that each add one merge without a conflict (ARC-DEV-5896): a new
# stage goes beside the one it is most like, never simply at the end, and into the sets by the alphabet; the viewer's MapSmokeStageNames
# gives the order the stages are planned in.
# ARC-DEV-063: the line each map smoke stage prints when it ran and passed (the viewer's own markers, checked against its
# sources by the tests). A whole map battery (no stage list) must show the map and resources stages; its other stages
# depend on the map (a whole map has no window to stream, only the start map opens the world map).
STAGE_PASS = {
    "map": "ARC-RENDER-017 native-smoke map PASS",
    "resources": "ARC-RENDER-007 resources reload PASS",
    "transfer": "ARC-WORLD-031 native-smoke transfer PASS",
    "roundtrip": "ARC-RENDER-024 native-smoke round-trip PASS",
    "stream": "ARC-RENDER-024 native-smoke stream PASS",
    "worldmap": "ARC-UI-048 native-smoke worldmap PASS",
    "worldmap-interior": "ARC-UI-6348 native-smoke worldmap-interior PASS",
    "walk": "ARC-WORLD-042 native-smoke walk PASS",
    "census": "ARC-RENDER-027 native-smoke census PASS",
    "cast": "ARC-MAGIC-015 native-smoke cast PASS",
    "turn-based": "ARC-COMBAT-020 native-smoke turn-based PASS",
    "knockdown": "ARC-COMBAT-021 native-smoke knockdown PASS",
    "ranged": "ARC-COMBAT-015 native-smoke ranged PASS",
    "container": "ARC-WORLD-101 native-smoke container PASS",
    "junk": "ARC-WORLD-063 native-smoke junk-pile PASS",
    "barter": "ARC-UI-050 native-smoke barter PASS",
    "menu": "ARC-UI-011 native-smoke main menu PASS",
    "scene": "ARC-UI-012 native-smoke scene flow PASS",
    "options": "ARC-UI-013 native-smoke options PASS",
    "plants": "ARC-WORLD-081 native-smoke plants PASS",
    "bar": "ARC-UI-018 native-smoke bar PASS",
    "ai": "ARC-WORLD-092 native-smoke ai PASS",
    "ai-turn-based": "ARC-WORLD-095 native-smoke ai-turn-based PASS",
    "foe-begins": "foe-begins native-smoke PASS",
    "ai-follower": "ARC-WORLD-115 native-smoke ai-follower PASS",
    "premade": "ARC-WORLD-114 native-smoke premade PASS",
    "life": "ARC-UI-020 native-smoke life PASS",
    "floaters": "ARC-UI-021 native-smoke floaters PASS",
    "death": "ARC-UI-026 native-smoke death PASS",
    "slides": "ARC-RENDER-1879 native-smoke slides PASS",
    "pickpocket": "ARC-SKILLS-010 native-smoke pickpocket PASS",
    "loot-worn": "ARC-DEV-202 native-smoke loot-worn PASS",
    "inv-arrange": "ARC-DEV-339 native-smoke inv-arrange PASS",
    "loot-room": "ARC-DEV-333 native-smoke loot-room PASS",
    "wreck": "ARC-SCRIPT-046 wreck smoke PASS",
    "altar": "ARC-SCRIPT-052 altar smoke PASS",
    "debug-travel": "ARC-DEV-050 native-smoke debug-travel PASS",
    "report": "ARC-DEV-051 native-smoke bug report PASS",
    "hover": "ARC-UI-057 native-smoke hover-window PASS",
    "dead-window": "ARC-COMBAT-024 native-smoke dead-window PASS",
    "inv-ui": "ARC-DEV-111 native-smoke inv-ui PASS",
    "follower-home": "ARC-WORLD-3118 native-smoke visitor-barter PASS",
    "follower-far": "ARC-DEV-170 native-smoke follower-far PASS",
    "teleport-follow": "ARC-MAGIC-1147 native-smoke teleport-follow PASS",
    "talk-teleport": "ARC-WORLD-2261 native-smoke talk-teleport PASS",
    "follow-town": "ARC-WORLD-037 native-smoke follow PASS",
    "npc-roof": "ARC-WORLD-2792 native-smoke npc-roof PASS",
    "npc-tile": "ARC-DEV-206 native-smoke npc-tile PASS",
    "npc-wander": "ARC-AI-1313 native-smoke npc-wander PASS",
    "door-close": "ARC-DEV-138 native-smoke door-close PASS",
    "stick-door": "native-smoke stick-door PASS",
    "stick-door-inside": "native-smoke stick-door-inside PASS",
    "tile-ghost": "ARC-DEV-298 native-smoke tile-ghost PASS",
    "surround": "ARC-RENDER-3179 native-smoke surround PASS",
    "container-click": "ARC-DEV-299 native-smoke container-click PASS",
    "fire-order": "ARC-DEV-203 native-smoke fire-order PASS",
    "indoor-fade": "ARC-DEV-203 native-smoke indoor-fade PASS",
    "roof-walls": "ARC-RENDER-6486 native-smoke roof-walls PASS",
    "critter-fall": "ARC-DEV-248 native-smoke critter-fall PASS",
    "raised-body": "ARC-COMBAT-6909 native-smoke raised-body PASS",
    "disintegrate": "ARC-MAGIC-5821 native-smoke disintegrate PASS",
    "fidget": "ARC-COMBAT-3979 native-smoke fidget PASS",
    "stun-stand": "ARC-COMBAT-5605 native-smoke stun-stand PASS",
    "guard-witness": "ARC-AI-2113 native-smoke guard-witness PASS",
    "companion-click": "ARC-DEV-263 native-smoke companion-click PASS",
    "sheet-cycle": "ARC-UI-3364 native-smoke sheet-cycle PASS",
    "sheet-tabs": "ARC-UI-4560 native-smoke sheet-tabs PASS",
    "please-move": "ARC-AI-1315 native-smoke please-move PASS",
    "walked-offset": "ARC-RENDER-5144 native-smoke walked-offset PASS",
    "wading": "ARC-WORLD-6282 native-smoke wading PASS",
    "npc-cast": "ARC-MAGIC-5760 native-smoke npc-cast PASS",
    "npc-shot": "ARC-DEV-282 native-smoke npc-shot PASS",
    "npc-throw": "ARC-DEV-1762 native-smoke npc-throw PASS",
    "placement-census": "ARC-DEV-308 native-smoke placement-census PASS",
    "inv-carry": "ARC-DEV-305 native-smoke inv-carry PASS",
    "take-return": "ARC-WORLD-3122 native-smoke take-return PASS",
    "fallen-place": "ARC-WORLD-6786 native-smoke fallen-place PASS",
    "outside-light": "ARC-RENDER-6805 native-smoke outside-light PASS",
    "waiting-inventory": "ARC-WORLD-6874 native-smoke waiting-inventory PASS",
    "hold-hero": "ARC-DEV-304 native-smoke hold-hero PASS",
    "hd-text": "ARC-UI-4283 native-smoke hd-text PASS",
    "interface-fonts": "ARC-UI-6533 native-smoke interface-fonts PASS",
    "pad": "ARC-GPAD-6639 native-smoke pad PASS",
    "pad-map": "native-smoke pad-map PASS",
    "pad-town": "native-smoke pad-town PASS",
    "stick-walk": "native-smoke stick-walk PASS",
    "direct-warm": "ARC-RENDER-3095 native-smoke direct-warm PASS",
    "sleep": "ARC-WORLD-1160 native-smoke sleep PASS",
    "bed": "ARC-WORLD-1162 native-smoke bed PASS",
    "bed-blow": "ARC-COMBAT-2167 native-smoke bed-blow PASS",
    "created-scenery": "ARC-DEV-347 native-smoke created-scenery PASS",
    "object-art": "ARC-SCRIPT-1735 native-smoke object-art PASS",
    "created-critter": "ARC-DEV-370 native-smoke created-critter PASS",
    "script-critters": "ARC-DEV-371 native-smoke script-critters PASS",
    "script-eye-candy": "ARC-SCRIPT-1592 native-smoke script-eye-candy PASS",
    "scenery-use": "ARC-SCRIPT-3930 native-smoke scenery-use PASS",
    "door-talk": "ARC-SCRIPT-3934 native-smoke door-talk PASS",
    "press-key": "native-smoke press-key PASS",
    "pad-choice": "native-smoke pad-choice PASS",
    "pad-slots": "native-smoke pad-slots PASS",
    "pad-start": "native-smoke pad-start PASS",
    "start-screen": "native-smoke start-screen PASS",
    "pad-turn": "native-smoke pad-turn PASS",
    "pad-covered": "native-smoke pad-covered PASS",
    "pad-target": "native-smoke pad-target PASS",
    "pad-target-menu": "native-smoke pad-target-menu PASS",
    "press-ladder": "native-smoke press-ladder PASS",
    "weapon-hit": "ARC-RENDER-1990 native-smoke weapon-hit PASS",
    "encounters": "ARC-WORLD-1159 native-smoke encounters PASS",
    "worn-light": "ARC-DEV-335 native-smoke worn-light PASS",
    "critter-light": "ARC-DEV-353 native-smoke critter-light PASS",
    "eye-light": "ARC-MAGIC-1229 native-smoke eye-light PASS",
    "summon-flash": "ARC-DEV-352 native-smoke summon-flash PASS",
    "summon-wall": "ARC-DEV-352 native-smoke summon-wall PASS",
    "summon-undead": "ARC-MAGIC-053 native-smoke summon-undead PASS",
    "tech-craft": "ARC-DEV-362 native-smoke tech-craft PASS",
    "tech-products": "ARC-MAGIC-051 native-smoke tech-products PASS",
    "item-aim": "ARC-DEV-365 native-smoke item-aim PASS",
    "disarm": "ARC-SKILLS-1156 native-smoke disarm PASS",
    "eat-food": "ARC-DEV-1591 native-smoke eat-food PASS",
    "slot-use": "ARC-UI-6588 native-smoke slot-use PASS",
    "launcher": "ARC-UI-014 native-smoke launcher PASS",
    "perf": "ARC-DEV-367 native-smoke perf PASS",
    "soak": "ARC-DEV-1398 native-smoke soak PASS",
    "soak-moves": "ARC-DEV-3845 native-smoke soak-moves PASS",
    "relight": "ARC-RES-1978 native-smoke relight PASS",
    "movies": "ARC-RENDER-1170 native-smoke movies PASS",
    "movement": "ARC-MAGIC-036 native-smoke movement PASS",
    "trait-body": "ARC-MAGIC-046 native-smoke trait-body PASS",
    "weapon-art": "ARC-RENDER-1544 native-smoke weapon-art PASS",
    "body-styles": "ARC-MAGIC-045 native-smoke body-styles PASS",
    "object-shadows": "ARC-RENDER-6237 native-smoke object-shadows PASS",
    "perf-menu": "ARC-DEV-367 native-smoke perf-menu PASS",
}
# ARC-DEV-1556: a stage whose own PASS line is not the whole check: the lines that must also be in the log. `transfer` reports the
# carried companion after its own PASS line (a NONE line of the follow smoke there means no companion was carried), so the stage
# counts as run only with both. (ARC-DEV-4527: the visitor's checks and the led NPC's are headless quest scenarios.)
STAGE_ALSO_PASS = {
    "ai-follower": ("round-walk native-smoke PASS",),
    "follow-town": ("ARC-WORLD-5873 native-smoke joiner-place PASS", "ARC-COMBAT-6228 native-smoke fallen-home PASS", "ARC-COMBAT-6497 native-smoke raised-home PASS", "ARC-COMBAT-6500 native-smoke refused-raise PASS", "ARC-AI-6761 native-smoke dominated-speaker PASS"),
    "transfer": (
        "ARC-WORLD-037 native-smoke carry PASS",
        "ARC-WORLD-5873 native-smoke joiner-place PASS",
        "ARC-WORLD-6380 native-smoke casting-companion PASS",
        "ARC-DEV-5816 native-smoke hero-offset-map PASS",
    ),
    "follower-home": (
        "ARC-COMBAT-5673 native-smoke visitor-stun PASS",
        "ARC-WORLD-5729 native-smoke visitor-body PASS",
        "ARC-RENDER-5716 native-smoke visitor-worn PASS",
        "ARC-RENDER-5731 native-smoke visitor-light PASS",
        "ARC-RENDER-5735 native-smoke visitor-eye-candy PASS",
        "ARC-RENDER-5871 native-smoke visitor-facing PASS",
        "ARC-RENDER-5886 native-smoke companion-readers-home PASS",
        "ARC-RENDER-5886 native-smoke companion-readers-away PASS",
        "ARC-RENDER-5795 native-smoke fallen-light PASS",
        "ARC-WORLD-5730 native-smoke visitor-steal PASS",
        "ARC-WORLD-5810 native-smoke visitor-item PASS",
        "ARC-WORLD-5877 native-smoke visitor-known PASS",
        "ARC-RENDER-5824 native-smoke visitor-pool PASS",
    ),
    "stream": (
        "ARC-MAGIC-5467 native-smoke lasting-eye-candy PASS stage=stream",
    ),
    "worldmap": (
        "native-smoke teleport-music PASS",
    ),
    "roundtrip": (
        "ARC-MAGIC-5467 native-smoke lasting-eye-candy PASS stage=roundtrip",
    ),
    "report": (
        "ARC-DEV-2190 native-smoke owner-qa PASS",
        "ARC-DEV-3389 native-smoke perf-overlay PASS",
    ),
    "walked-offset": (
        "ARC-RENDER-5382 native-smoke walked-eye-candy PASS",
        "ARC-RENDER-5383 native-smoke walked-footstep PASS",
        "ARC-RENDER-5421 native-smoke walked-hero-eye-candy PASS",
        "ARC-RENDER-6433 native-smoke eye-candy-order PASS",
        "ARC-RENDER-5551 native-smoke interrupted-push PASS",
        "ARC-RENDER-5593 native-smoke interrupted-hero-push PASS",
        "ARC-WORLD-5697 native-smoke hero-offset-save PASS",
        "ARC-RENDER-5680 native-smoke walked-light PASS",
    ),
    "launcher": (
        "ARC-UI-6538 native-smoke launcher effects PASS",
        "ARC-UI-6532 native-smoke launcher fonts PASS",
        "ARC-UI-011 native-smoke main menu PASS",
    ),
}
BATTERY_STAGES = ("map", "resources")
# The stages a hero must play: without a session hero the viewer skips them (the AI stages silently). The map battery
# plays the hero's stages too (cast, turn-based, ranged, container, junk ...). `transfer` is one (ARC-DEV-1547): the follow smoke's
# attack click and line of fire need a hero while the stage's own PASS line comes without one, so only a hero runs it whole; STAGE_ALSO_PASS requires the carry's line (ARC-DEV-1556).
HERO_STAGES = frozenset({
    "ai",
    "ai-follower",
    "ai-turn-based",
    "barter",
    "bed",
    "bed-blow",
    "body-styles",
    "cast",
    "companion-click",
    "container",
    "container-click",
    "created-critter",
    "created-scenery",
    "critter-fall",
    "critter-light",
    "dead-window",
    "direct-warm",
    "disarm",
    "disintegrate",
    "door-close",
    "door-talk",
    "eat-food",
    "encounters",
    "eye-light",
    "fallen-place",
    "fidget",
    "fire-order",
    "floaters",
    "foe-begins",
    "follow-town",
    "follower-far",
    "follower-home",
    "guard-witness",
    "hold-hero",
    "hover",
    "indoor-fade",
    "inv-arrange",
    "inv-carry",
    "inv-ui",
    "item-aim",
    "junk",
    "knockdown",
    "life",
    "loot-room",
    "loot-worn",
    "map",
    "movement",
    "movies",
    "npc-cast",
    "npc-roof",
    "npc-shot",
    "npc-throw",
    "npc-tile",
    "npc-wander",
    "object-art",
    "object-shadows",
    "outside-light",
    "pad",
    "pad-choice",
    "pad-covered",
    "pad-map",
    "pad-slots",
    "pad-target",
    "pad-target-menu",
    "pad-town",
    "pad-turn",
    "perf",
    "pickpocket",
    "placement-census",
    "please-move",
    "premade",
    "press-key",
    "press-ladder",
    "raised-body",
    "ranged",
    "relight",
    "roof-walls",
    "roundtrip",
    "scenery-use",
    "script-critters",
    "script-eye-candy",
    "sheet-cycle",
    "sheet-tabs",
    "sleep",
    "slot-use",
    "soak",
    "soak-moves",
    "stick-door",
    "stick-door-inside",
    "stick-walk",
    "stream",
    "stun-stand",
    "summon-flash",
    "summon-undead",
    "summon-wall",
    "take-return",
    "talk-teleport",
    "tech-craft",
    "tech-products",
    "teleport-follow",
    "tile-ghost",
    "trait-body",
    "transfer",
    "turn-based",
    "wading",
    "waiting-inventory",
    "walked-offset",
    "weapon-art",
    "weapon-hit",
    "worldmap",
    "worldmap-interior",
    "worn-light",
})
AUTO_HERO = "human-male"  # the full chain's hero on the main map; a map of the chain gets its own (elven ruins: elf-female)
# ARC-DEV-3447: `launcher` opens the launcher screen of a start without inputs: the viewer gets no input arguments, only `--native-smoke
# --launcher`, so it finds the game folder as a player's first start does (a fresh settings file in the step's own folder). Its Play
# starts the main map with the main menu, where the `menu` stage then runs, so the step shows that Play really started the game.
LAUNCHER = "launcher"
LAUNCHER_THEN = ("menu",)
LAUNCHER_START = "^ARC-UI-014 launcher open reason=Requested "
# The stages the viewer runs only when `map` is not in the list (its else branch), and those of them the map battery runs
# as well (the tests read both from TerrainViewerNativeSmoke.cs).
ALONE_STAGES = frozenset({
    "ai",
    "ai-follower",
    "ai-turn-based",
    "altar",
    "bar",
    "barter",
    "bed",
    "bed-blow",
    "body-styles",
    "companion-click",
    "container-click",
    "created-critter",
    "created-scenery",
    "critter-fall",
    "critter-light",
    "death",
    "direct-warm",
    "disarm",
    "disintegrate",
    "door-talk",
    "eat-food",
    "encounters",
    "eye-light",
    "fidget",
    "fire-order",
    "floaters",
    "foe-begins",
    "guard-witness",
    "hd-text",
    "hold-hero",
    "indoor-fade",
    "interface-fonts",
    "inv-arrange",
    "inv-ui",
    "item-aim",
    "life",
    "loot-room",
    "loot-worn",
    "menu",
    "movement",
    "npc-cast",
    "npc-roof",
    "npc-tile",
    "npc-wander",
    "object-art",
    "object-shadows",
    "options",
    "pad",
    "pad-choice",
    "pad-covered",
    "pad-map",
    "pad-slots",
    "pad-start",
    "pad-target",
    "pad-target-menu",
    "pad-turn",
    "perf",
    "perf-menu",
    "pickpocket",
    "placement-census",
    "plants",
    "please-move",
    "premade",
    "press-key",
    "press-ladder",
    "raised-body",
    "relight",
    "roof-walls",
    "scene",
    "scenery-use",
    "script-critters",
    "script-eye-candy",
    "sheet-cycle",
    "sheet-tabs",
    "sleep",
    "slides",
    "slot-use",
    "soak",
    "soak-moves",
    "start-screen",
    "stick-door",
    "stick-door-inside",
    "stun-stand",
    "summon-flash",
    "summon-undead",
    "summon-wall",
    "surround",
    "tech-craft",
    "tech-products",
    "tile-ghost",
    "trait-body",
    "wading",
    "walked-offset",
    "weapon-art",
    "weapon-hit",
    "worldmap-interior",
    "worn-light",
    "wreck",
})
# ARC-DEV-5513: stages that leave the first window (`dead-window` with the hero dead, `stick-walk` by a window move) and are dispatched among the LATE ones, which move the
# window themselves (`dead-window` prints NONE after `stream`) or need a living hero (`worldmap`): never in one process with those. Beside
# `map` they go with the ALONE_STAGES, else into a process of their own.
AWAY_STAGES = frozenset({
    "dead-window",
    "stick-walk",
    "teleport-follow",
})
LATE_STAGES = frozenset({
    "census",
    "follower-home",
    "movies",
    "npc-shot",
    "npc-throw",
    "roundtrip",
    "stream",
    "transfer",
    "walk",
    "worldmap",
})
BATTERY_ALSO = frozenset({
    "cast",
    "container",
    "door-close",
    "hover",
    "junk",
    "knockdown",
    "ranged",
    "report",
    "turn-based",
})
# ARC-DEV-3836: the HD readbacks of the menu windows (ARC-DEV-2293) are opt-in switches of the menu stage, so no ordinary run sets
# them. The complete run (the daily) runs the menu stage once more with them when the player's installed HD pack is on this
# machine, and the step passes only when the log holds the line each HD part prints at its end, so a switch the viewer stopped
# reading cannot pass as a Legacy menu smoke.
HD_STEP = "menu-hd"
HD_PACK = ("Library", "Application Support", "Arcanum Steamwoven Game", "hd-packs", "interface-redraw-4x")  # under HOME
HD_PACK_ENV = "ARC_HD_PACK"
HD_SWITCHES = ("ARC_AREA_PREMADE_HD_VERIFY", "ARC_SAVE_HD_VERIFY", "ARC_AREA_NEWCHAR_HD_VERIFY")
HD_PROOFS = ("ARC-DEV-2293 native-smoke premade browser HD PASS", "ARC-UI-115 native-smoke save/load HD PASS Save part=art",
             "ARC-UI-115 native-smoke save/load HD PASS Load part=art", "ARC-UI-115 native-smoke save/load HD PASS Load part=info",
             "ARC-UI-2865 native creation portrait HD PASS")
HD_SKIPPED = "SMOKE HD readbacks SKIPPED"  # the daily report copies the line (daily.parse_smoke)
SKIP_LINE = re.compile(r"native-smoke .* (NONE|SKIP|NO-EXIT|NO-TARGET|SAME-MAP-ONLY)\b")

# ARC-DEV-391: the configuration each stage runs in. A viewer process fixes its map, start sector, hero, main menu and debug
# mode at launch, so only stages with the same configuration can share a process. The table (read by `--stages` to group the
# stages into the fewest processes, and to refuse a stage given the wrong configuration before anything waits for the
# queue) is the one place that says "this stage runs on this configuration"; the evidence is the stage's own NONE/SKIP
# lines and the smoke speed diagnosis (ARC-DEV-384, deleted; the result is in docs/workflow/toolchain.md). The hero is HERO_STAGES.
TOWN = "1409,1314"  # the town sector
WILD = "1384,239"  # the generated wilderness sector (`plants`)
FARKHUS = "1450,1323"  # the shack of Farkhus (`npc-roof`)
SHRINE = "1452,1291"  # Virgil's altar sector (`altar`, `npc-tile`)
FIRE = "1410,1315"  # the town's brick fireplaces (`fire-order`), inside the window of TOWN too
DOORS = "972,1025"  # start-map doors whose use script talks (`door-talk`)
SCENERY = "969,1025"  # a start-map scenery whose use script talks (`scenery-use`)
CAVE = "crash site cave"
RUINS = "elven ruins"
SEWERS = "tarant sewers-02"  # a container with two items (`junk`) and a ladder (`press-ladder`)
LIGHT_MAP = "tulla interior - battle - conveyance"  # an NPC there carries a light (`critter-light`; NONE on the main map, town, ruins, cave)
GUARD_MAP = "tarant-city hall downstairs"  # guards and notify NPCs within 10 tiles of containers and doors (`guard-witness`)
MINES = "bmc"  # the Black Mountain Clan mines: bodies the map data holds dead that can be raised (`raised-body`)
INN = "roseborough inn2"  # shut doors that are not locked (`stick-door-inside`)
SCENE_MAP = "crematorium-lev 1"  # a map that is not the start map: `scene` offers a new game only there


@dataclass(frozen=True)
class StageNeeds:
    """What one stage needs. `map` and `sector` are the default configuration a stage run alone gets (`sector` None: the
    Crash Site start, no --sector; a sector only matters on the main map, a window around it); the `only_*` fields say
    that anything else fails the stage (a NONE or SKIP line), so a request that names another configuration is refused;
    without them the configuration was only observed, and another one is not refused."""
    map: str = MAIN_MAP
    sector: str | None = None
    only_map: bool = False
    only_sector: bool = False
    also_sectors: tuple[str | None, ...] = ()  # other start sectors the stage passes in, besides `sector`
    not_maps: tuple[str, ...] = ()  # maps it fails on
    menu: bool = False  # runs from the main menu (--main-menu, no hero)
    debug: bool = False  # needs the viewer's debug mode (ARC-DEV-050), --debug-mode (ARC-WORLD-120)
    own: bool = False  # its own process: it ends the session, starts from the main menu, measures a fresh process or runs long
    portable: bool = False  # passes in any configuration, so it rides in a process that exists anyway
    part: str = ""  # ARC-DEV-7091: the process of its configuration it goes to; only to divide a long process by time, so that two run at once

    def takes_map(self, name: str) -> bool:
        return name.casefold() not in (other.casefold() for other in self.not_maps) and \
            (not self.only_map or name.casefold() == self.map.casefold())

    def takes_sector(self, map_name: str, sector: str | None) -> bool:
        return map_name.casefold() != MAIN_MAP.casefold() or not self.only_sector \
            or sector in (self.sector, *self.also_sectors)

    def wants(self) -> str:
        sector = f"sector {self.sector}" if self.sector else "the start sector (no --sector)"
        where = (f"map {self.map}" if self.only_map else f"a map other than {', '.join(self.not_maps)} (such as {self.map})"
                 if self.not_maps else "a map where it finds its target")
        return where + (f" at {sector}" if self.only_sector else "") + (" from the main menu" if self.menu else "")


def normal_sector(value: str | None) -> str | None:
    """`X,Y` as the launcher reads it (integers), so 01409,1314 is the town sector."""
    try:
        return ",".join(str(int(part)) for part in value.split(",")) if value else value
    except ValueError:
        return value


def _needs(**fields) -> StageNeeds:
    return StageNeeds(**fields)


_MAIN_ONLY = dict(only_map=True)
PAD_PART = "pad"  # ARC-DEV-7091: the long stages of the start window, about half the time of what runs there apart from `map`
_MENU = dict(menu=True, only_map=True, only_sector=True, own=True)
_BOTH = dict(only_sector=True, also_sectors=(None, TOWN))  # the transfer block: the Crash Site start or the town
STAGE_NEEDS: dict[str, StageNeeds] = {
    "launcher": _needs(**_MENU),  # no inputs at all: its own process by nature (ARC-DEV-3447)
    "map": _needs(portable=True),
    "resources": _needs(portable=True),
    "transfer": _needs(**_MAIN_ONLY, **_BOTH),
    "roundtrip": _needs(**_MAIN_ONLY, **_BOTH),
    "follower-home": _needs(**_MAIN_ONLY, **_BOTH),
    "stream": _needs(**_MAIN_ONLY),
    "worldmap": _needs(**_MAIN_ONLY),
    "worldmap-interior": _needs(map=LIGHT_MAP, not_maps=(MAIN_MAP, CAVE, SCENE_MAP)),  # a map with an area and no town map; after `critter-light`, as its Teleportation pick ends on the start map
    "walk": _needs(**_MAIN_ONLY, only_sector=True, own=True),  # a stub of a few seconds (ARC-DEV-4490); fails off the main map
    "census": _needs(own=True),  # every map of the catalogue in turn
    "cast": _needs(),
    "turn-based": _needs(),
    "knockdown": _needs(portable=True),
    "ranged": _needs(),
    "container": _needs(),
    "junk": _needs(map=SEWERS),  # the main map has no container with two items (NONE); the sewers and the elven ruins have (ARC-DEV-396)
    "barter": _needs(),
    "menu": _needs(**_MENU),
    "options": _needs(**_MENU),
    "bar": _needs(**_MENU),
    "death": _needs(**_MENU),
    "slides": _needs(**_MENU),
    "start-screen": _needs(**_MENU),  # every frame from the start to the first main menu
    "pad-start": _needs(**_MENU),  # the way from the main menu to the first step with a simulated pad alone, then the hero's death
    "perf-menu": _needs(**_MENU),
    "scene": _needs(map=SCENE_MAP, not_maps=(MAIN_MAP,), menu=True, own=True),
    "plants": _needs(**_MAIN_ONLY, sector=WILD, only_sector=True),
    "ai": _needs(),
    "ai-turn-based": _needs(),
    "foe-begins": _needs(),  # nobody presses R: the foe in sight begins the round (ARC-COMBAT-6641)
    "ai-follower": _needs(**_MAIN_ONLY),
    "premade": _needs(**_MAIN_ONLY),
    "life": _needs(),
    "floaters": _needs(),
    "pickpocket": _needs(),
    "loot-worn": _needs(),
    "loot-room": _needs(),
    "inv-arrange": _needs(portable=True),
    "inv-ui": _needs(),
    "wreck": _needs(**_MAIN_ONLY, only_sector=True),
    "altar": _needs(**_MAIN_ONLY, sector=SHRINE, only_sector=True),
    "debug-travel": _needs(debug=True),
    "report": _needs(portable=True),
    "hover": _needs(),
    "door-close": _needs(sector=TOWN, only_sector=True),
    "stick-door": _needs(sector=TOWN, only_sector=True),  # the gamepad's stick at a door of the town; places the hero and walks a few steps
    "stick-door-inside": _needs(map=INN, not_maps=(MAIN_MAP, SCENE_MAP, LIGHT_MAP)),  # the same at a door of an interior
    "dead-window": _needs(**_MAIN_ONLY, only_sector=True),  # ends with the hero dead in a moved window; NONE after `stream` (the viewer runs it after the cheap stages, ARC-DEV-5513)
    "follower-far": _needs(**_MAIN_ONLY, debug=True),
    "teleport-follow": _needs(**_MAIN_ONLY),
    "talk-teleport": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # moves the hero to K'na Tha and back (ARC-WORLD-2261)
    "follow-town": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # the follow smoke of `transfer` with the town's NPC and view (ARC-DEV-6265); the last of the town group
    "npc-roof": _needs(**_MAIN_ONLY, sector=FARKHUS, only_sector=True, own=True),
    "npc-tile": _needs(**_MAIN_ONLY, sector=SHRINE, only_sector=True),
    "npc-wander": _needs(**_MAIN_ONLY, sector=SHRINE, only_sector=True),
    "tile-ghost": _needs(map=CAVE, only_map=True),
    "surround": _needs(map=CAVE),  # ARC-RENDER-3179: the water around the cave's one sector; SKIP on a map with no neighbour to generate
    "container-click": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True, own=True),  # ~675 s
    "press-key": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # every kind of target in one window; kills one NPC
    "pad-choice": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # the choice of a target with a simulated pad and with the mouse; casts and throws
    "pad-turn": _needs(part=PAD_PART),  # a whole turn-based fight with a simulated pad, in both rule modes, normal and fast; heals who fell
    "pad-slots": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # the ten slots and the last actions with a simulated pad; casts, prowls, drinks potions
    "pad-target": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # the same targets with a simulated pad; kills one NPC
    "pad-target-menu": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # the menu of a target there; traps a chest, attacks one NPC
    "pad-town": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),  # the map of the town with a simulated pad; walks a few steps
    "stick-walk": _needs(**_MAIN_ONLY),  # the left stick held through the bushes and over a window move; leaves the hero far away
    "press-ladder": _needs(map=SEWERS),  # an exit that is a ladder
    "door-talk": _needs(**_MAIN_ONLY, sector=DOORS, only_sector=True, own=True),  # ARC-SCRIPT-3934: ends with the conversation closed and the hero moved
    "scenery-use": _needs(**_MAIN_ONLY, sector=SCENERY, only_sector=True, own=True),  # ARC-SCRIPT-3930: ends with the conversation closed and the hero moved
    "fire-order": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True, also_sectors=(FIRE,)),
    "indoor-fade": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),
    "roof-walls": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True),
    "critter-fall": _needs(),
    "disintegrate": _needs(),  # ARC-MAGIC-5821: destroys an NPC of the map with its things
    "fidget": _needs(**_MAIN_ONLY),  # ARC-COMBAT-3979: gives the hero a Wine run and ends other critters' runs
    "guard-witness": _needs(map=GUARD_MAP, only_map=True, own=True),  # ARC-AI-2113: a blow on an object beside a guard; the witness reaction changes the NPC
    "companion-click": _needs(),
    "sheet-cycle": _needs(sector=TOWN),
    "sheet-tabs": _needs(portable=True),
    "npc-shot": _needs(sector=TOWN),
    "npc-throw": _needs(sector=TOWN),
    "please-move": _needs(),
    "placement-census": _needs(),  # passes after the other AI stages (ARC-DEV-1187: baseline loads at the stage boundaries, a companion is no NPC row)
    "fallen-place": _needs(debug=True),  # creatures the AI walked die, uses the cave exit and back (ARC-WORLD-6786)
    "outside-light": _needs(debug=True),  # two landings far from the start and a load each (ARC-RENDER-6805)
    "waiting-inventory": _needs(debug=True),  # a creature made in the frame of the cave exit keeps its goods, and the game is saved in the cave (ARC-WORLD-6874)
    "take-return": _needs(debug=True),  # takes ground items at the Crash Site, uses the cave exit and back (ARC-WORLD-3122)
    "inv-carry": _needs(debug=True),  # a dead body with an item; NONE at the Crash Site was seen
    "hold-hero": _needs(),
    "movement": _needs(),
    "sleep": _needs(sector=WILD),  # moves the clock by days; the wilderness sector has no town map (the sleep window, not the wait window)
    "pad": _needs(**_MAIN_ONLY, part=PAD_PART),  # the windows of the interface need a container, a trader, a book and a talker near the start
    "interface-fonts": _needs(),  # no hero: the installed texts and the HD fonts of the eight places (ARC-UI-6533)
    "hd-text": _needs(),  # no hero: the installed texts and the HD text font (ARC-UI-4283)
    "direct-warm": _needs(**_MAIN_ONLY, own=True),  # ARC-RENDER-3095: resizes the window; SKIP without --env ARC_HD_PACK=...
    "pad-covered": _needs(map=CAVE, only_map=True),  # foes behind a companion and behind the walls of the cave, with a simulated pad; a made critter joins the hero and goes
    "bed-blow": _needs(map=CAVE, only_map=True),  # ARC-COMBAT-2167: a cave NPC seated in a bed, the hero's blow on it; moves the clock
    "bed": _needs(map=CAVE, only_map=True),  # the cave's one scripted bed: the sleep window through it, kind-2 heal; moves the clock
    "created-scenery": _needs(portable=True),
    "object-art": _needs(portable=True),
    "created-critter": _needs(portable=True),
    "stun-stand": _needs(portable=True),
    "script-critters": _needs(**_MAIN_ONLY),
    "script-eye-candy": _needs(**_MAIN_ONLY),
    "weapon-hit": _needs(**_MAIN_ONLY),
    "pad-map": _needs(sector=WILD),  # travels over the land with a simulated pad; starts again on the first window after `encounters`
    "encounters": _needs(sector=WILD),  # moves the clock by days and ends with the hero landed elsewhere; the wilderness sector has no named area or town map
    "worn-light": _needs(),
    "raised-body": _needs(map=MINES),  # raises, kills and loads: F8 replaces the session
    "relight": _needs(map=CAVE),
    "critter-light": _needs(map=LIGHT_MAP),
    "npc-cast": _needs(),
    "walked-offset": _needs(map=SCENE_MAP),
    "wading": _needs(sector=TOWN),  # the lake of the town; also on a sewer map
    "eye-light": _needs(),
    "summon-flash": _needs(portable=True),
    "summon-wall": _needs(portable=True),
    "summon-undead": _needs(portable=True),
    "tech-craft": _needs(map=CAVE, only_map=True),  # needs the cave's bullets; F8 replaces the session
    "tech-products": _needs(map=CAVE, only_map=True),  # a living NPC of the cave for the poison; F8 replaces the session
    "item-aim": _needs(sector=TOWN),
    "disarm": _needs(),
    "eat-food": _needs(),
    "slot-use": _needs(),
    "movies": _needs(),
    "trait-body": _needs(),
    "weapon-art": _needs(),
    "body-styles": _needs(),
    "object-shadows": _needs(sector=TOWN),  # a lamp near the start; also on the other lit maps
    "perf": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True, own=True),  # needs a map exit in the window
    "soak-moves": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True, own=True),  # ARC-DEV-3845: the soak's window moves alone, the AI host on, no map unload
    "soak": _needs(**_MAIN_ONLY, sector=TOWN, only_sector=True, own=True),  # ARC-DEV-1398: windows, quick save/load and map exits in a loop; needs a map exit in the window
}
# The stages that run from the main menu (--main-menu, which starts without a hero).
MENU_STAGES = frozenset(stage for stage, needs in STAGE_NEEDS.items() if needs.menu)
# The stages that need the viewer's debug mode: their run gets --debug-mode.
DEBUG_STAGES = frozenset(stage for stage, needs in STAGE_NEEDS.items() if needs.debug)
KNOWN_FAILURES = Path(__file__).with_name("smoke_known_failures.json")
KNOWN_STAGE = re.compile(r"^[a-z][a-z0-9-]*$")
KNOWN_TASK = re.compile(r"^(ARC-[A-Z]+-\d{3,}|unassigned)$")


@dataclass(frozen=True)
class Step:
    """One queued run of a smoke: its name in the summary, queue kind, command and start line (None: the default)."""
    name: str
    kind: str
    command: tuple[str, ...]
    expect: str | None = None
    gate: bool = False  # a failure stops the chain (the build, the import)
    settings: str | None = None  # the step's own settings folder under the run's folder
    timeout: float | None = None  # minutes; None: the queue's default for the kind
    requires: tuple[str, ...] = ()  # the map smoke stages whose PASS line the log must hold (ARC-DEV-063)
    again: Callable[[str], "Step"] | None = None  # ARC-DEV-396: one stage of this step as a step of its own (--retry)
    estimate: float | None = None  # ARC-DEV-390: the seconds the step is expected to take (None: its kind's default)
    custom: bool = False  # ARC-DEV-2223: the run was pinned (--map, --hero, --sector, --main-menu, --env, --no-config-check): it does not count for the PR floor
    proofs: tuple[str, ...] = ()  # ARC-DEV-3836: more lines the log of a run that exited 0 must hold
    skipped: str | None = None  # ARC-DEV-3836: set on the plan's first step: a check the run leaves out, said again after the summary


def map_stages() -> tuple[str, ...]:
    """The stage names ARC_AREA_MAP_SMOKE_ONLY accepts, read from the viewer (MapSmokeStageNames), so a typo fails here
    before its run waits for the queue."""
    text = (ROOT / STAGES_SOURCE).read_text(encoding="utf-8")
    found = re.search(r"MapSmokeStageNames\s*=\s*\[([^\]]*)\]", text)
    if found is None:
        raise ValueError(f"cannot read the map smoke stages from {STAGES_SOURCE}")
    return tuple(re.findall(r'"([^"]+)"', found.group(1)))


def parse_stages(value: str | None, known: Sequence[str]) -> tuple[str, ...]:
    if value is None:
        return ()
    stages = tuple(dict.fromkeys(item.strip() for item in value.split(",") if item.strip()))
    unknown = [stage for stage in stages if stage not in known]
    if not stages or unknown:
        raise ValueError("unknown map smoke stage " + ", ".join(unknown or [repr(value)]) + " (known: " + ", ".join(known) + ")")
    return stages


def parse_env(items: Sequence[str]) -> tuple[tuple[str, str], ...]:
    pairs = []
    for item in items:
        name, separator, value = item.partition("=")
        if not separator or not NAME.match(name) or name in RESERVED or name == STAGES_ENV or name.endswith("_TEST_PATH"):
            raise ValueError(f"--env takes NAME=VALUE with an upper-case NAME other than {STAGES_ENV}, the settings "
                             f"paths and {', '.join(sorted(RESERVED))}, got {item!r}")
        pairs.append((name, value))
    return tuple(pairs)


def start_line(map_name: str | None, main_menu: bool = False) -> str:
    """The viewer's ARC-DEV-059 start line for this smoke: the intended mode, map (- for the pinned exterior) and smoke."""
    return (f"^ARC-DEV-059 viewer start mode=area map={re.escape(map_name or '-')} "
            f"main-menu={main_menu} smoke=True$")


# ARC-DEV-5513: a smoke lives for seconds, so the JIT's profiling tier (code compiled an extra time to count its branches) costs more than
# the faster code it leads to gives back; without it the load to the first stage is shorter. No smoke's result depends on it.
JIT_SETTING = "DOTNET_TieredPGO=0"


# ARC-DEV-6400: where a smoke's viewer makes its temporary files (ViewerAutomatedStorage.cs): the run removes them, also after a viewer it killed.
VIEWER_TEMP_ENV, VIEWER_TEMP = "ARCANUM_VIEWER_TEMP", "viewer-temp"


def godot_command(godot: str, prefs: Path, viewer: Sequence[str], environ: Mapping[str, str], *,
                  stages: Sequence[str] = (), extra: Sequence[tuple[str, str]] = (), headless: bool = False) -> tuple[str, ...]:
    """`env` that drops the owner's variables and sets the smoke's own, then Godot on the source project
    (godot_canonical: the sentinel, the pinned SDK and a plain PATH). ARC-DEV-403: a window run also loads the focus
    guard when the plan carries it (focus_guard.carry), so its window never takes the focus."""
    sdk = run_queue.pinned_sdk(dict(environ))
    dropped = sorted(key for key in environ if key.startswith(DROPPED_PREFIXES) and key not in KEPT_VARIABLES
                     and key != focus_guard.CARRIER)
    settings = [f"{name}_TEST_PATH={prefs / settings_file(name)}" for name in SETTINGS]
    return ("env", *(part for key in dropped for part in ("-u", key)), "__GODOT_SHELL_ENV_SET=1", f"DOTNET_ROOT={sdk}",
            f"PATH={sdk}:/usr/bin:/bin:/usr/sbin:/sbin", JIT_SETTING, *(() if headless else focus_guard.insert_arguments(focus_guard.reads(environ))),
            *settings, f"{VIEWER_TEMP_ENV}={prefs.parent / VIEWER_TEMP}", *([f"{STAGES_ENV}={','.join(stages)}"] if stages else []), *(f"{name}={value}" for name, value in extra),
            godot, *(["--headless"] if headless else []), "--path", str(VIEWER), "--", *viewer)


def build_steps(environ: Mapping[str, str], godot: str, *, build: bool, imported: bool) -> list[Step]:
    steps = []
    if build:
        steps.append(Step("build", "dotnet", ("sh", "-c", f"dotnet restore {SOLUTION} --locked-mode -v q && "
                                                          f"dotnet build {SOLUTION} --no-restore -v q --nologo"), gate=True,
                          estimate=BUILD_SECONDS))
    if not imported:
        sdk = run_queue.pinned_sdk(dict(environ))
        # ARC-DEV-390: a quick run (beside the Godot slot, not in it): importing this checkout's own project folder
        steps.append(Step("import", "quick", ("env", "__GODOT_SHELL_ENV_SET=1", f"DOTNET_ROOT={sdk}",
                                                 f"PATH={sdk}:/usr/bin:/bin:/usr/sbin:/sbin", godot, "--headless",
                                                 "--path", str(VIEWER), "--import"), gate=True, estimate=IMPORT_SECONDS,
                          timeout=IMPORT_MINUTES))
    return steps


def crash_site_step(inputs: dict, conf: dict, prefs_root: Path, environ: Mapping[str, str], godot: str, hero: str,
                    extra: Sequence[tuple[str, str]] = ()) -> Step:
    viewer = ["--native-smoke", *launch.terrain_arguments(inputs, "area", task=CRASH_SITE_TASK, hero=hero,
                                                            verified=launch.verified_roles(conf))]
    return Step("crash-site", "window", godot_command(godot, prefs_root / "crash-site", viewer, environ, extra=extra),
                start_line(None), settings="crash-site", estimate=CRASH_SITE_SECONDS)


SOAK_STAGE_MINUTES = "ARC_SOAK_STAGE_MINUTES"
SOAK_DEFAULT_MINUTES = 6
SOAK_TAIL_MINUTES = 15.0  # the loads, the last cycle and the exit on top of the stage's own minutes


def soak_timeout(stages: Sequence[str], extra: Sequence[tuple[str, str]]) -> float | None:
    """ARC-DEV-1398: the `soak` and `soak-moves` (ARC-DEV-3845) stages run ARC_SOAK_STAGE_MINUTES (6 by default, `--env` changes it), so its viewer run may last
    longer than the queue's window default (30 minutes) once `--env` raises the length; every other stage list keeps the default (None). An unreadable value leaves the
    default: the viewer refuses it by itself."""
    if "soak" not in stages and "soak-moves" not in stages:
        return None
    value = dict(extra).get(SOAK_STAGE_MINUTES)
    try:
        minutes = float(int(value)) if value is not None else float(SOAK_DEFAULT_MINUTES)
    except ValueError:
        return None
    return minutes + SOAK_TAIL_MINUTES


def soak_estimate(stages: Sequence[str], extra: Sequence[tuple[str, str]], base: float) -> float:
    """ARC-DEV-1398: the declared seconds of a run with `soak` follow its minutes (`--env ARC_SOAK_STAGE_MINUTES`); other runs keep `base`."""
    timeout = soak_timeout(stages, extra)
    return base if timeout is None else max(base, (timeout - SOAK_TAIL_MINUTES) * 60.0 + RUN_SECONDS)


def map_step(name: str, inputs: dict, prefs_root: Path, environ: Mapping[str, str], godot: str, map_name: str, *,
             hero: str | None, sector: str | None, stages: Sequence[str] = (), main_menu: bool = False,
             extra: Sequence[tuple[str, str]] = ()) -> Step:
    launcher = LAUNCHER in stages
    if launcher:
        viewer, shown_stages, expect = ["--native-smoke", "--launcher"], tuple(dict.fromkeys((*stages, *LAUNCHER_THEN))), LAUNCHER_START
    else:
        viewer = ["--native-smoke", *launch.map_arguments(inputs, map_name, hero=hero, sector=sector, main_menu=main_menu,
                                                          debug_mode=any(stage in DEBUG_STAGES for stage in stages),
                                                          module=dict(extra).get(MODULE_ENV))]
        shown_stages, expect = stages, start_line(map_name, main_menu)
    windows = bar_windows.chosen(extra)  # a capture of chosen windows asks for its own line and for no stage
    return Step(name, "window", godot_command(godot, prefs_root / name, viewer, environ, stages=shown_stages, extra=extra),
                expect, settings=name, timeout=soak_timeout(stages, extra) if stages else BATTERY_MINUTES,
                requires=() if windows else tuple(stages) or BATTERY_STAGES, proofs=(bar_windows.DONE,) if windows else (),
                estimate=soak_estimate(stages, extra, estimate(stages, full=any(name == ALL_ENV for name, _ in extra))))


@dataclass(frozen=True)
class Config:
    """What one viewer process fixes at launch: its map, start sector (main map only), main menu and debug mode."""
    map: str
    sector: str | None
    menu: bool = False
    debug: bool = False
    part: str = ""  # StageNeeds.part: no launch option, only which of the processes with these options

    def label(self) -> str:
        labels = {None: "main", TOWN: "town", WILD: "wild", SHRINE: "shrine", FIRE: "fire"}
        if self.map == MAIN_MAP:
            base = labels.get(self.sector) or "s" + re.sub(r"[^0-9a-z]+", "x", self.sector)
        else:
            base = re.sub(r"[^a-z0-9]+", "-", self.map.lower()).strip("-") or "map"
        return base + ("-menu" if self.menu else "") + ("-debug" if self.debug else "") + (f"-{self.part}" if self.part else "")

    def describe(self) -> str:
        return ", ".join([f"map {self.map}", *([f"sector {self.sector}"] if self.sector else []),
                          *(["main menu"] if self.menu else []), *(["debug mode"] if self.debug else [])])


@dataclass(frozen=True)
class Pins:
    """What the request itself fixes (--map or the map of `map NAME`, --sector, --main-menu); the rest is the table's."""
    map: str | None = None
    sector: str | None = None
    menu: bool = False


@dataclass(frozen=True)
class Run:
    """One viewer process: its step name, configuration, stage list (() the whole map battery) and hero."""
    name: str
    config: Config
    stages: tuple[str, ...]
    hero: str | None


def refused(wanted: Sequence[str], pins: Pins, *, battery: bool = False, checked: bool = True) -> list[str]:
    """Why the request cannot run, before anything waits for the queue: --main-menu starts without a hero or a session,
    and (when `checked`) a stage that only passes in another map or start sector than the one the request fixes."""
    problems = []
    if pins.menu:
        heroes = [stage for stage in wanted if stage in HERO_STAGES and stage not in MENU_STAGES]
        others = [stage for stage in wanted if stage not in HERO_STAGES and stage not in MENU_STAGES]
        if heroes:
            problems.append(f"{'the whole map battery' if battery else 'stage ' + ', '.join(heroes)} needs a hero, "
                            "and --main-menu starts without one: run it in a smoke of its own")
        if others and checked:
            problems.append(f"stage {', '.join(others)} needs a session, and --main-menu starts without one: run it in a "
                            "smoke of its own")
    if LAUNCHER in wanted and not checked and (pins.map or pins.sector):  # ARC-DEV-3447: never dropped without a word
        problems.append(f"stage {LAUNCHER} takes no map or --sector: the viewer gets no input arguments")
    if not checked:
        return problems
    for stage in wanted:
        needs = STAGE_NEEDS[stage]
        map_name = pins.map or needs.map
        if not needs.takes_map(map_name):
            problems.append(f"stage {stage} does not run on map {map_name}: it needs {needs.wants()}")
        elif pins.sector is not None and not needs.takes_sector(map_name, pins.sector):
            problems.append(f"stage {stage} does not run at --sector {pins.sector}: it needs {needs.wants()}")
    return problems


def stage_config(needs: StageNeeds, pins: Pins) -> Config:
    """The configuration a stage runs in: what the request fixes, else the stage's own default."""
    map_name = pins.map or needs.map
    sector = pins.sector if pins.sector is not None else (needs.sector if map_name.casefold() == MAIN_MAP.casefold() else None)
    return Config(map_name, sector, needs.menu or pins.menu, needs.debug, needs.part)


def grouped(wanted: Sequence[str], pins: Pins) -> list[tuple[Config, list[str], bool]]:
    """The stages in the fewest processes: one per configuration, in order of first appearance, with a process of its own
    for each stage that must have one; a portable stage rides in a process that exists on its own map (and a sector it
    passes in), as long as that one is no menu or debug process; the portable stages come after the others."""
    groups: list[tuple[Config, list[str], bool]] = []
    portable = []
    for stage in wanted:
        needs = STAGE_NEEDS[stage]
        config = stage_config(needs, pins)
        if needs.own:
            groups.append((config, [stage], True))
        elif needs.portable:
            portable.append((stage, needs, config))
        else:
            found = next((members for other, members, own in groups if not own and other == config), None)
            if found is None:
                groups.append((config, [stage], False))
            else:
                found.append(stage)
    # ARC-DEV-5513: `launcher` ends with the `menu` stage in its own process (LAUNCHER_THEN), so `menu` asked for beside it is that one
    launcher = next((members for _, members, _ in groups if members == [LAUNCHER]), None)
    if launcher is not None:
        for then in LAUNCHER_THEN:
            if any(members == [then] for _, members, _ in groups):
                groups = [group for group in groups if group[1] != [then]]
                launcher.append(then)
    for stage, needs, config in portable:
        found = next((members for other, members, own in groups if not own and not other.menu and not other.debug and not other.part
                      and other.map == config.map and needs.takes_sector(other.map, other.sector)), None)
        if found is None:
            groups.append((config, [stage], False))
        else:
            found.append(stage)
    for _, members, _ in groups:
        members.sort(key=wanted.index)  # the request's order inside a process
    return groups


def map_runs(base: str, stages: Sequence[str], pins: Pins, hero: str | None, say: Callable[[str], None], *,
             checked: bool = True) -> list[Run]:
    """ARC-DEV-391 and ARC-DEV-063: the viewer runs in which every requested stage runs (the whole map battery for no
    stage list). The stages are grouped by the configuration each one needs (STAGE_NEEDS) into the fewest processes; a
    request that fixes another configuration than a stage needs is refused here. A stage that needs a hero gets the
    full chain's hero of its map, else AUTO_HERO, when none is given; the stages the viewer runs only without `map` get a
    run of their own when `map` is asked for as well."""
    wanted = tuple(stages) or ("map",)
    problems = refused(wanted, pins, battery=not stages, checked=checked)
    if problems:
        raise ValueError("; ".join(problems) + ("" if not checked else " (the stage table is STAGE_NEEDS in "
                         "tools/local_dev/smoke.py; --no-config-check runs the request as given)"))
    parts: list[tuple[Config, tuple[str, ...], bool, bool]] = []
    for config, members, own in grouped(wanted, pins):
        apart = () if own else ALONE_STAGES | AWAY_STAGES if "map" in members else AWAY_STAGES if LATE_STAGES.intersection(members) else ()
        alone = tuple(stage for stage in members if stage in apart)
        if alone:
            parts.append((config, tuple(stage for stage in members if stage not in apart), own, False))
            parts.append((config, alone, own, True))
        else:
            parts.append((config, tuple(members), own, False))
    configs = {config for config, _, _, _ in parts}
    runs = []
    for config, members, own, alone in parts:
        needs = [stage for stage in members if stage in HERO_STAGES and not config.menu]
        run_hero = hero if not config.menu or pins.menu else None
        if needs and run_hero is None:
            run_hero = next((chain_hero for _, chain_map, chain_hero, _ in FULL_CHAIN if chain_map == config.map), AUTO_HERO)
            say(f"SMOKE hero {run_hero} (auto): {', '.join(needs)} need a hero; --hero picks another")
        label = "-".join([*([config.label()] if len(configs) > 1 else []), *(members if own else ()),
                          *(["alone"] if alone else [])])
        runs.append(Run(f"{base}-{label}" if label else base, config, tuple(members) if stages else (), run_hero))
        if alone:
            others = "map" if "map" in wanted else "the stages that move the window"
            say(f"SMOKE run {runs[-1].name} for {', '.join(members)}: they run only apart from {others}")
        elif len(parts) > 1:
            say(f"SMOKE run {runs[-1].name} on {config.describe()}: {', '.join(members)}")
    return runs


def installed_pack(environ: Mapping[str, str]) -> Path | None:
    """The player's installed HD pack, None without one."""
    home = environ.get("HOME")
    pack = Path(home, *HD_PACK) if home else None
    return pack if pack is not None and (pack / "manifest.json").is_file() else None


def pinned_run(args: argparse.Namespace) -> bool:
    """ARC-DEV-2223: whether the request fixes what the default run chooses (a map, hero, sector, main menu, extra variables,
    no configuration check, or a `map NAME` / crash-site run): such a run is not the run of the stage the floor asks for."""
    return bool(getattr(args, "map", None) or getattr(args, "hero", None) or getattr(args, "sector", None)
                or getattr(args, "main_menu", False) or getattr(args, "env", None) or getattr(args, "no_config_check", False)
                or getattr(args, "name", None) or getattr(args, "windows", None))


def plan(args: argparse.Namespace, conf: dict, prefs_root: Path, environ: Mapping[str, str], imported: bool,
         say: Callable[[str], None] = lambda line: print(line, flush=True), focus_lib: Path | None = None) -> list[Step]:
    """Every step of this smoke run, in order (each marked `custom` when the request pinned it, see pinned_run)."""
    steps = plan_steps(args, conf, prefs_root, environ, imported, say, focus_lib)
    return [dataclasses.replace(step, custom=True) for step in steps] if pinned_run(args) else steps


def plan_steps(args: argparse.Namespace, conf: dict, prefs_root: Path, environ: Mapping[str, str], imported: bool,
               say: Callable[[str], None], focus_lib: Path | None) -> list[Step]:
    """Every step of this smoke run, in order. `focus_lib` is the built focus guard the window steps load (ARC-DEV-403)."""
    environ = focus_guard.carry(dict(environ), focus_lib)
    godot = environ.get("GODOT") or DEFAULT_GODOT
    inputs = conf.get("inputs", {})
    extra = bar_windows.variables(getattr(args, "windows", None), parse_env(getattr(args, "env", None) or ()), getattr(args, "stages", None),
                                  bool(getattr(args, "zones", None) or getattr(args, "auto", False)), installed_pack(environ))
    checked = not getattr(args, "no_config_check", False)
    wants_all = getattr(args, "all", False)
    steps = build_steps(environ, godot, build=not args.no_build, imported=imported)

    skipped: str | None = None

    def marked() -> list[Step]:
        return [dataclasses.replace(steps[0], skipped=skipped), *steps[1:]] if skipped else steps

    asked = getattr(args, "retry", None)

    def retry() -> bool:  # the nightly run (and the complete zone) retries, a PR run does not unless asked
        return (args.target == "complete" or smoke_zones.COMPLETE in getattr(args, "zones_chosen", ())) if asked is None else asked

    def stage_steps(base: str, stages: Sequence[str], pins: Pins, env: Sequence[tuple[str, str]] | None = None) -> None:
        def one(run: Run, name: str, members: Sequence[str]) -> Step:
            return map_step(name, inputs, prefs_root, environ, godot, run.config.map, hero=run.hero,
                            sector=run.config.sector, stages=members, main_menu=run.config.menu,
                            extra=extra if env is None else env)

        def alone(run: Run, stage: str) -> Step:
            step = one(run, f"{run.name}-retry-{stage}", (stage,))
            if step.settings:
                (prefs_root / step.settings).mkdir(exist_ok=True)  # made now: the run's folders were made before it started
            return step

        for run in map_runs(base, stages, pins, getattr(args, "hero", None), say, checked=checked):
            step = one(run, run.name, run.stages)
            steps.append(dataclasses.replace(step, again=lambda stage, run=run: alone(run, stage))
                         if retry() and len(run.stages) > 1 else step)

    def hd_readbacks() -> None:
        nonlocal skipped
        pack = installed_pack(environ)
        if pack is None:
            skipped = f"{HD_SKIPPED}: no HD pack (no manifest.json in ~/{'/'.join(HD_PACK)})"
            say(skipped)
            return
        stage_steps(HD_STEP, ("menu",), Pins(), (*extra, (HD_PACK_ENV, str(pack)), *((name, "1") for name in HD_SWITCHES)))
        # custom: another configuration than the stage's own, so it is not the menu stage of a PR's floor (smoke_verify)
        steps[-1] = dataclasses.replace(steps[-1], name=HD_STEP, proofs=HD_PROOFS, custom=True, again=None)

    def self_test(headless: bool) -> Step:
        # ARC-DEV-390: the headless self-test has no window and ends in seconds: a quick run beside the Godot slot
        kind = "quick" if headless else "window"
        return Step("self-test", kind, godot_command(godot, prefs_root / "self-test", ["--self-test"], environ, extra=extra, headless=headless),
                    settings="self-test", estimate=SELF_TEST_SECONDS[kind])

    if args.target == "self-test":
        steps.append(self_test(args.headless))
        return steps
    if args.target == HD_STEP:
        hd_readbacks()
        return [] if skipped else steps
    if args.target == "full":
        steps.append(crash_site_step(inputs, conf, prefs_root, environ, godot, CRASH_SITE_HERO))
        steps.extend(map_step(name, inputs, prefs_root, environ, godot, map_name, hero=hero, sector=sector)
                     for name, map_name, hero, sector in FULL_CHAIN)
        return steps
    if args.target == "crash-site":
        steps.append(crash_site_step(inputs, conf, prefs_root, environ, godot, args.hero or CRASH_SITE_HERO, extra))
        return steps
    known = map_stages()
    stages = parse_stages(getattr(args, "stages", None), known)
    if LAUNCHER in stages and dict(extra).get(MODULE_ENV):
        raise ValueError(f"stage {LAUNCHER} takes no {MODULE_ENV}: the viewer gets no input arguments")

    def complete_chain() -> None:
        steps.append(crash_site_step(inputs, conf, prefs_root, environ, godot, CRASH_SITE_HERO))
        steps.extend(map_step(name, inputs, prefs_root, environ, godot, map_name, hero=hero, sector=sector)
                     for name, map_name, hero, sector in FULL_CHAIN)
        # ARC-DEV-395: the complete run is the one that vouches for everything, so its sampled stages run in full.
        stage_steps("stages", smoke_zones.complete_stages(known), Pins(), (*extra, (ALL_ENV, "1")))
        hd_readbacks()

    if args.target == "complete":
        complete_chain()
        return marked()
    if args.target == "pr" and getattr(args, "missing", False):
        from . import smoke_verify  # it imports this module too

        if not args.auto or wants_all or args.zones or args.stages or args.crash_site or pinned_run(args):
            raise ValueError("--missing goes with --auto and picks the units itself: no --stages, --zones, --crash-site, --all or pinned configuration")
        units = smoke_verify.units_to_run(args.base or "origin/main", say)
        kinds = {unit.kind for unit in units}
        if not units:
            return []  # every unit still has its passing run: not even the build
        if smoke_verify.CRASH_SITE_STEP in kinds:
            steps.append(crash_site_step(inputs, conf, prefs_root, environ, godot, CRASH_SITE_HERO))
        stages = tuple(unit.name for unit in units if unit.kind == smoke_verify.STAGE)
        if stages:
            stage_steps("stages", stages, Pins())
        if smoke_verify.SELF_TEST in kinds:
            steps.append(self_test(headless=False))
        return steps
    if args.target == "pr":
        prepared = len(steps)
        zones = smoke_zones.parse_zones(getattr(args, "zones", None))
        if getattr(args, "auto", False):
            base = getattr(args, "base", None) or "origin/main"
            mark, files = smoke_zones.changed_files(base)
            selection = smoke_zones.select_zones(files, lambda path: smoke_zones.changed_lines(mark, path),
                                                 lambda path: smoke_zones.source_text(path, mark))
            for line in smoke_zones.describe(selection, mark, base):
                say(line)
            # ARC-DEV-2223: a PR takes `complete` as core + Crash Site (the floor smoke_verify checks); `--zones complete` by hand
            # still runs it all
            zones = tuple(dict.fromkeys((*zones, *selection.pr_zones)))
            if selection.click_walk:  # the mandatory click and walk rule: the `map` stage here, `self-test` its own command
                stages = tuple(dict.fromkeys((*stages, "map")))
            if not zones and not stages and not args.crash_site:
                return []  # no smoke covers the diff: nothing to run, not even the build
        pinned = args.map is not None or args.hero or args.sector or args.main_menu or extra
        if zones and pinned and (not stages or smoke_zones.COMPLETE in zones):
            raise ValueError("--map, --hero, --sector, --main-menu and --env go with --stages, not with the zones (the "
                             "zones run on the configuration each stage needs; add --stages for the pinned ones)")
        args.zones_chosen = zones
        if smoke_zones.COMPLETE in zones:
            complete_chain()
            return marked()
        if args.crash_site or smoke_zones.CRASH_SITE in zones:
            steps.append(crash_site_step(inputs, conf, prefs_root, environ, godot, CRASH_SITE_HERO))
        zoned = smoke_zones.stages_of(zones, known)
        if wants_all:
            # ARC-DEV-395: the sampled stages of this run (named or of a zone) run in full.
            if SAMPLED_STAGES & {*zoned, *stages}:
                extra = (*extra, (ALL_ENV, "1"))
            elif getattr(args, "auto", False):
                say(f"SMOKE --all ignored: no {' or '.join(sorted(SAMPLED_STAGES))} run is selected")
            else:
                raise ValueError(f"--all goes with a run of {' or '.join(sorted(SAMPLED_STAGES))} (--stages or the zone of the same name)")
        if pinned and zoned:  # the pins hold for the named stages only, the zones' stages keep their own configurations
            stage_steps("zones", tuple(stage for stage in zoned if stage not in stages), Pins())
        else:
            stages = tuple(dict.fromkeys((*zoned, *stages)))
        if stages:
            stage_steps("stages", stages, Pins(args.map, normal_sector(args.sector), args.main_menu))
        elif pinned:
            raise ValueError("--map, --hero, --sector, --main-menu and --env go with --stages (the touched stages)")
        if len(steps) == prepared:
            raise ValueError("nothing to run: give --stages (the touched stages) or --crash-site")
        return steps
    if wants_all:
        if not SAMPLED_STAGES & set(stages):
            raise ValueError(f"--all goes with --stages naming {' or '.join(sorted(SAMPLED_STAGES))} (the sampled stages)")
        extra = (*extra, (ALL_ENV, "1"))
    stage_steps("map", stages, Pins(args.name, normal_sector(args.sector), args.main_menu))
    return steps


def shown(command: Sequence[str]) -> str:
    return " ".join(part if part and not re.search(r"[\s'\"\\$`]", part) else "'" + part.replace("'", "'\\''") + "'"
                    for part in command)


def log_watchdog_hits(log: Path | None) -> list[log_watchdog.Hit]:
    """ARC-DEV-4150: the watchdog's hits over a step's log; none without a readable log (the step's own checks say that)."""
    try:
        return log_watchdog.check_file(log) if log is not None else []
    except OSError:
        return []


def fence_timeouts(hits: Sequence[log_watchdog.Hit]) -> list[log_watchdog.Hit]:
    """ARC-DEV-6725: the failing hits for the engine's fence timeouts: no stage of such a process counts as passed."""
    return [hit for hit in hits if hit.rule == log_watchdog.FENCE_TIMEOUT and hit.severity == log_watchdog.FAIL]


def only_fence_timeouts(code: int, log: Path | None) -> bool:
    """ARC-DEV-6725: whether a step passed but for the engine's fence timeouts, its only failing hits in the watchdog."""
    return code == WATCHDOG_FAIL and {hit.rule for hit in log_watchdog_hits(log) if hit.severity == log_watchdog.FAIL} == {log_watchdog.FENCE_TIMEOUT}


def run_log_crash(log: Path) -> bool:
    """ARC-DEV-2412: whether the step's log ends in the finalizer-thread crash of Godot's .NET runtime."""
    try:
        return run_log.engine_finalizer_crash(log.read_text(errors="replace").splitlines())
    except OSError:
        return False


def failure_reason(code: int, log: Path | None, missing: Sequence[str] = (), skips: Sequence[str] = ()) -> list[str]:
    """ARC-DEV-3170: why a step failed, in at most run_log.EXCERPT_LINES short lines: the stages without a PASS line of a
    run that exited 0 (with the viewer's NONE/SKIP reasons), else the log's failure lines, after a line naming a timeout
    or a failed start (the log's own lines may not show either)."""
    if missing:
        lines = [f"stages not run: {', '.join(missing)}", *skips]
        return [run_log.excerpt_line(line) for line in lines[:run_log.EXCERPT_LINES]]
    try:
        text = log.read_text(encoding="utf-8", errors="replace") if log is not None else ""
    except OSError:
        text = ""
    found = run_log.failure_excerpt(text.splitlines()) or ["no log to read"]
    ended = {run_queue.TIMEOUT_EXIT: "the step timed out", start_check.FAILED_START_EXIT: "the run did not start"}.get(code)
    return found if ended is None else [f"{ended} (exit {code})", *found][:run_log.EXCERPT_LINES]


def stages_after_failure(log: Path | None, stages: Sequence[str]) -> str | None:
    """ARC-DEV-5513: for a failed process of several stages, the stage it stopped in (the last one the viewer timed, when its PASS
    line is missing) and the stages that never ran after it: those are not passed. None for one stage or a finished list."""
    missing = stages_not_run(log, stages)[0]
    if len(stages) < 2 or not missing:
        return None
    ended = list(smoke_history.stage_times(log))
    stopped = ended[-1] if ended and ended[-1] in missing else None
    rest = [stage for stage in missing if stage != stopped]
    parts = [f"stopped in stage {stopped}"] if stopped else ["the stage it stopped in is not known"]
    return "; ".join([*parts, *([f"not run: {', '.join(rest)}"] if rest else [])])


def lines_not_printed(log: Path | None, lines: Sequence[str]) -> list[str]:
    """The lines the log lacks (all of them without a readable log)."""
    try:
        text = log.read_text(encoding="utf-8", errors="replace") if log is not None else ""
    except OSError:
        text = ""
    return [line for line in lines if line not in text]


def stages_not_run(log: Path | None, stages: Sequence[str]) -> tuple[list[str], list[str]]:
    """The requested stages whose PASS line (or an also-required line, STAGE_ALSO_PASS) the log lacks, and up to three NONE/SKIP lines of the log (the viewer's
    reasons), those with a missing stage's task code first."""
    try:
        text = log.read_text(encoding="utf-8", errors="replace") if log is not None else ""
    except OSError:
        text = ""
    missing = [stage for stage in stages if any(line not in text for line in (STAGE_PASS[stage], *STAGE_ALSO_PASS.get(stage, ())))]
    codes = tuple(line.split()[0] + " " for stage in missing for line in (STAGE_PASS[stage], *STAGE_ALSO_PASS.get(stage, ())))
    skips = [run_log.excerpt_line(line) for line in text.splitlines() if missing and SKIP_LINE.search(line)]
    return missing, sorted(skips, key=lambda line: not line.startswith(codes))[:3]


@dataclass(frozen=True)
class KnownFailure:
    """ARC-DEV-391: a failure seen on clean `origin/main`: the stage ("crash-site" for the Crash Site smoke), the line its
    log holds when it fails this way (a regex), the task that owns it and the day it was recorded."""
    stage: str
    symptom: re.Pattern[str]
    task: str
    since: str


def parse_known_failures(raw: object) -> tuple[KnownFailure, ...]:
    """The entries of smoke_known_failures.json; a malformed one raises ValueError (the tests read the file with this)."""
    if not isinstance(raw, list):
        raise ValueError("the known failures file holds a list of entries")
    entries = []
    for item in raw:
        if not isinstance(item, dict) or set(item) != {"stage", "symptom", "task", "since"} \
                or not all(isinstance(value, str) and value for value in item.values()):
            raise ValueError(f"a known failure has exactly the text fields stage, symptom, task, since: {item!r}")
        if item["stage"] != "crash-site" and item["stage"] not in STAGE_PASS:
            raise ValueError(f"known failure of an unknown stage {item['stage']!r}")
        if not KNOWN_TASK.match(item["task"]) or not re.match(r"^\d{4}-\d{2}-\d{2}$", item["since"]):
            raise ValueError(f"a known failure names its task (ARC-TYPE-NNN or unassigned) and its day: {item!r}")
        try:
            symptom = re.compile(item["symptom"])
        except re.error as error:
            raise ValueError(f"a known failure's symptom is not a regular expression: {item['symptom']!r} ({error})") from error
        entries.append(KnownFailure(item["stage"], symptom, item["task"], item["since"]))
    return tuple(entries)


def load_known_failures(path: Path = KNOWN_FAILURES) -> tuple[KnownFailure, ...]:
    """The known failures on main; none when the file is missing or malformed (a smoke must never fail on it)."""
    try:
        return parse_known_failures(json.loads(path.read_text(encoding="utf-8")))
    except (OSError, ValueError):
        return ()


def known_on_main(known: Sequence[KnownFailure], step: Step, log: Path | None) -> tuple[list[KnownFailure], list[str]]:
    """For a failed step: the known failures its log shows (the stage did not pass and its symptom line is there), and
    the requested stages that did not pass for another reason (or none shown)."""
    try:
        text = log.read_text(encoding="utf-8", errors="replace") if log is not None else ""
    except OSError:
        text = ""
    failing = stages_not_run(log, step.requires)[0] if step.requires else ["crash-site"] if step.name == "crash-site" else []
    # the whole battery stops at its first failing stage, so the stages after the known one cannot have run: the rest follows it
    battery = step.requires == BATTERY_STAGES
    hits = [entry for entry in known if (entry.stage in failing or battery and entry.stage in BATTERY_ALSO)
            and entry.symptom.search(text)]
    return hits, [] if battery and hits else [stage for stage in failing if stage not in {entry.stage for entry in hits}]


def sleep_warning(log: Path | None) -> str | None:
    """ARC-DEV-3777: the sleep warning the queue appended to a step's log (run_queue), else None."""
    if log is None:
        return None
    try:
        lines = log.read_text(errors="replace").splitlines()
    except OSError:
        return None
    for line in reversed(lines):
        if line.startswith("ARCANUM_QUEUE ") and " WARNING sleep:" in line:
            return line[line.index("WARNING sleep:"):]
    return None


def waits_run_out(log: Path | None) -> list[str]:
    """ARC-DEV-7091: the waits of a step's log that only their bound ended (`FILE:LINE after N ms`, SmokeWaiting), each once."""
    if log is None:
        return []
    try:
        return list(dict.fromkeys(re.findall(r"^ARC-DEV-7091 wait ran out (\S+ after \d+ ms)$", log.read_text(errors="replace"), re.MULTILINE)))
    except OSError:
        return []


def execute(steps: Sequence[Step], runner: Callable[..., int] = run_queue.run,
            say: Callable[[str], None] = lambda line: print(line, flush=True),
            known: Sequence[KnownFailure] | None = None, pair: smoke_pair.Pair | None = None) -> int:
    """Run the steps through the queue (each quiet, start checked); 0 when every one passed and printed the PASS line
    of each stage it was asked for. A failed step whose log shows a failure listed in smoke_known_failures.json says so
    (known on main, not this PR); it still fails, and the exit code is the same. With `pair` (ARC-DEV-5512) the steps after the
    build and the import run up to two at once, the longest first; every step is checked and reported by the same code."""
    known = load_known_failures() if known is None else known
    results: list[tuple[str, int]] = []
    only_known: list[str] = []
    reasons_by_step: dict[str, list[str]] = {}  # ARC-DEV-3170: why each failed step failed, for the last line
    timed: list[dict] = []  # ARC-DEV-399: the stage and queue times of each step that ran, for the summary
    idle: list[tuple[str, str]] = []  # ARC-DEV-7091: (step, wait) of each wait that nothing but its bound ended
    slept: list[tuple[str, str]] = []  # ARC-DEV-3777: (step, warning) of each step run that overlapped sleep or dark wake
    watched: list[tuple[str, log_watchdog.Hit]] = []  # ARC-DEV-4150: (step, hit) of each log watchdog hit, for the summary

    def run_one(step: Step, runner: Callable[..., int]) -> tuple[int, Path | None]:
        say(f"SMOKE step {step.name} kind={step.kind}")
        if step.kind == "window":  # ARC-DEV-2272: the queue holds a window run while the owner plays; say so where the smoke is read
            playing = run_queue.playing_state()
            if playing is not None:
                say(f"SMOKE waiting: owner is playing ({run_queue.playing_text(playing)}); the window starts when it ends: "
                    + run_queue.playing_hint(playing))
        before = smoke_history.work_tree()  # ARC-DEV-2223: the files the step starts on (an edit while it waits or runs is not covered)
        check = start_check.for_run(step.kind, step.expect, None, step.command)
        logs: list[Path] = []
        code = runner(step.kind, list(step.command), label=f"smoke {step.name}", timeout=step.timeout, quiet=True,
                      start=check, log_sink=logs.append, estimate=step.estimate)
        idle.extend((step.name, wait) for wait in waits_run_out(logs[-1] if logs else None))
        warning = sleep_warning(logs[-1] if logs else None)
        if warning is not None:
            slept.append((step.name, warning))
        unproven: tuple[list[str], list[str]] = ([], [])
        if code == 0 and step.requires:
            missing, reasons = stages_not_run(logs[-1] if logs else None, step.requires)
            if missing:
                unproven = (missing, reasons)
                say(f"  FAIL exit={STAGE_NOT_RUN} stages not run: {', '.join(missing)} "
                    f"(no PASS line in {logs[-1] if logs else 'the log'})")
                for reason in reasons:
                    say(f"  viewer: {reason}")
                code = STAGE_NOT_RUN
        absent: list[str] = []
        if code == 0 and step.proofs:
            absent = lines_not_printed(logs[-1] if logs else None, step.proofs)
            if absent:
                say(f"  FAIL exit={STAGE_NOT_RUN} not proven: no line {', '.join(map(repr, absent))} in {logs[-1] if logs else 'the log'}")
                code = STAGE_NOT_RUN
        hits = log_watchdog_hits(logs[-1] if logs else None)  # ARC-DEV-4150: warn hits are named, a fail hit fails a passed step
        watched.extend((step.name, hit) for hit in hits)
        for hit in hits:
            say(f"  watchdog: {hit.format()}")
        if code == 0 and log_watchdog.failing(hits):
            code = WATCHDOG_FAIL
        why = failure_reason(code, logs[-1] if logs else None, *unproven) if code != 0 else []
        if code == WATCHDOG_FAIL:
            why = [run_log.excerpt_line(f"log watchdog: {hit.rule} x{hit.count}") for hit in hits if hit.severity == log_watchdog.FAIL][:run_log.EXCERPT_LINES]
        if absent and not unproven[0]:
            why = [run_log.excerpt_line(f"lines not printed: {', '.join(absent)}")]
        if 0 != code < STOPPED and step.requires and not unproven[0]:
            stopped = stages_after_failure(logs[-1] if logs else None, step.requires)
            if stopped:
                say(f"  {step.name}: {stopped}")
                why = [run_log.excerpt_line(stopped), *why][:run_log.EXCERPT_LINES]
        fenced = fence_timeouts(hits)
        if fenced and code != WATCHDOG_FAIL:  # a stage failed too: the fence timeouts may be its cause
            why = [*(run_log.excerpt_line(f"log watchdog: {hit.rule} x{hit.count}") for hit in fenced), *why][:run_log.EXCERPT_LINES]
        if why:
            reasons_by_step[step.name] = why
        else:
            reasons_by_step.pop(step.name, None)
        known_only = False
        if known and 0 != code < STOPPED and not step.gate and not fenced:
            hits, others = known_on_main(known, step, logs[-1] if logs else None)
            if hits:
                say("  known on main, not this PR: " + ", ".join(f"{entry.stage} ({entry.task}, since {entry.since})"
                                                                 for entry in hits))
                if others:
                    say(f"  not run for another reason: {', '.join(others)}")
                else:
                    only_known.append(step.name)
                    known_only = True
        try:  # ARC-DEV-399: what the step ran and each stage's time, into the queue folder; never changes the result
            record = smoke_history.entry_of(step.name, step.kind, step.requires, code, logs[-1] if logs else None,
                                            tree=lambda: before)
            if record is not None:
                record["custom"] = step.custom  # ARC-DEV-2223: what smoke_verify needs to tell the default run from a pinned one
                record["knownOnly"] = known_only
                if warning is not None:  # ARC-DEV-3777
                    record["sleep"] = warning
                if why:  # ARC-DEV-3170: the log is removed after 200 newer runs, this line stays
                    record["failure"] = why
                if code not in (0, WATCHDOG_FAIL) and step.requires and not fenced:  # a watchdog failure credits no stage (ARC-DEV-4150); the stages a failed process still passed before it stopped (smoke_verify credits them)
                    missing = stages_not_run(logs[-1] if logs else None, step.requires)[0]
                    record["passed"] = [stage for stage in step.requires if stage not in missing]

                smoke_history.append(record)
                timed.append(record)
        except Exception as error:  # noqa: BLE001 - a record must never fail the smoke, whatever a history line held
            say(f"  note: the stage times of {step.name} were not recorded: {error}")
        results.append((step.name, code))
        return code, logs[-1] if logs else None

    order_dependent: dict[str, list[str]] = {}  # ARC-DEV-396: a failed group whose every unfinished stage passed alone
    engine_retried: list[tuple[str, str, int, int]] = []  # ARC-DEV-2412, ARC-DEV-6725: (step, what the engine did, first exit, exit of the one more run)
    place: dict[str, int] = {}  # the plan's place of each step that ran, a retry's is its step's
    done: set[int] = set()

    def finish(index: int, step: Step, runner: Callable[..., int] = runner) -> bool:
        """Run one step of the plan with its retries; False when the chain ends here."""
        def run_step(step: Step) -> tuple[int, Path | None]:
            place[step.name] = index
            return run_one(step, runner)
        code, log = run_step(step)
        done.add(index)
        # ARC-DEV-2412: a step that died in the finalizer thread of Godot's .NET runtime (an engine crash under load, none of
        # its stages failed) runs once more; the summary names it, and a second crash is a failure like any other.
        # ARC-DEV-6725: so does a step that passed but for fence timeouts (a loaded GPU may cause one; a defect of ours causes them again).
        crashed_twice = False
        engine: str | None = None
        if 0 != code < STOPPED and code != run_queue.TIMEOUT_EXIT and log is not None and run_log_crash(log):
            engine = "engine crash: {} died in Godot's finalizer thread (exit={}, ARC-DEV-2412)"
            say(f"  {step.name}: Godot crashed in a type's Finalize on the .NET finalizer thread (ARC-DEV-2412, exit={code}); running the step once more")
        elif only_fence_timeouts(code, log):
            engine = "fence timeout: {} drew on after the engine stopped waiting for the GPU (exit={}, ARC-DEV-6725)"
            say(f"  {step.name}: the engine stopped waiting for the GPU (ARC-DEV-6725, exit={code}); running the step once more")
        if engine is not None:
            results.remove((step.name, code))  # the first run's result is replaced by the second's (its record stays in the history and the times)
            if step.name in only_known:
                only_known.remove(step.name)
            first = code
            code, log = run_step(step)
            engine_retried.append((step.name, engine, first, code))
            crashed_twice = code != 0 and log is not None and run_log_crash(log)  # a second crash is the step's result: no per-stage retry hides it as order dependence
        if code >= STOPPED or (code != 0 and step.gate):
            return False
        # ARC-DEV-396: a smoke process ends at its first failing stage, so the stages after it never ran, and a stage that
        # passes alone may fail only after the others (state it leaves behind). The unfinished stages run one to a process.
        if code == start_check.FAILED_START_EXIT and step.again is not None:
            say("  not retried one to a process: the viewer did not start, which says nothing about its stages")
        elif code != 0 and step.again is not None and not crashed_twice:
            unfinished = stages_not_run(log, step.requires)[0]
            if unfinished:
                say(f"  retrying {len(unfinished)} unfinished stage(s) one to a process: {', '.join(unfinished)}")
            alone_failed = False
            for stage in unfinished:
                retry_code, _ = run_step(step.again(stage))
                if retry_code >= STOPPED:
                    code = retry_code
                    break
                alone_failed = alone_failed or retry_code != 0
                say(f"  {stage}: " + (f"passes alone, so it fails only after the other stages of {step.name}"
                                if retry_code == 0 else f"fails alone too (exit {retry_code})"))
            if code >= STOPPED:
                return False
            # a timeout is not a sign of order: the hung stage would pass alone only by luck (and the retry is not counted then)
            # ARC-DEV-6725: nor are fence timeouts: the stages that passed in that process cannot be trusted
            if unfinished and not alone_failed and code != run_queue.TIMEOUT_EXIT and not fence_timeouts(log_watchdog_hits(log)):
                order_dependent[step.name] = list(unfinished)
        return True

    plan_order = list(enumerate(steps))
    gates = [item for item in plan_order if pair is None or item[1].kind != "window"]
    if all(finish(index, step) for index, step in gates) and pair is not None:
        run_two(pair, [item for item in plan_order if item[1].kind == "window"], lambda index, step: finish(index, step, pair))
    results.sort(key=lambda result: place[result[0]])  # stable: a step's retries stay behind it
    slept.sort(key=lambda item: place[item[0]])
    idle.sort(key=lambda item: place[item[0]])
    watched.sort(key=lambda item: place[item[0]])
    engine_retried.sort(key=lambda item: place[item[0]])
    timed.sort(key=lambda record: place[record["step"]])
    width = max(len(name) for name, _ in results) if results else 0
    say("SMOKE summary")
    for name, code in results:
        say(f"  {name:<{width}}  {'ORDER' if name in order_dependent else 'PASS' if code == 0 else 'FAIL'} exit={code}")
    for name, engine, first, again_code in engine_retried:  # ARC-DEV-2412, ARC-DEV-6725: said in the summary, never hidden
        say(f"  {engine.format(name, first)} and ran once more: "
            + ("PASS" if again_code == 0 else f"FAIL exit={again_code}"))
    for name, wait in idle:
        say(f"  {name}: a wait ran out: {wait} (what it waited for never came; the stage went on)")
    for name, warning in slept:  # ARC-DEV-3777: said in the summary, it qualifies the step's result and times
        say(f"  sleep: {name}: {warning}")
    for name, hit in watched:  # ARC-DEV-4150: said in the summary, a warn hit qualifies a PASS
        say(f"  watchdog: {name}: {hit.format()}")
    for step in steps:  # ARC-DEV-3836: what this run left out, so a PASS is not read as covering it
        if step.skipped:
            say(f"  {step.skipped}")
    for name, stages in order_dependent.items():  # a warning, not a failure: every stage passed alone (owner decision 2026-11-12)
        say(f"  order-dependent: {name} (fails only after other stages of its process; each of {', '.join(stages)} passes alone)")
    skipped = [step.name for index, step in enumerate(steps) if index not in done]
    if skipped:
        say("  not run: " + ", ".join(skipped))
    if timed:
        say("SMOKE times (queue wait, run time, each stage; the history is smoke-stages.jsonl in the queue folder)")
        for record in timed:
            for line in smoke_history.table(record):
                say(line)
    failed = [name for name, code in results if code != 0 and name not in order_dependent]
    only_known = [name for name in only_known if name not in order_dependent]
    if only_known:
        say("  only known failures on main (not this PR): " + ", ".join(only_known))
    blamed = failed[0] if failed else None  # ARC-DEV-3170: the last line alone says why, so a filtered output keeps it
    say(f"SMOKE {'PASS' if not failed and not skipped else 'FAIL'} {len(results) - len(failed)} of {len(results) + len(skipped)} steps passed"
        + (f" ({len(order_dependent)} order-dependent, each stage passes alone)" if order_dependent else "")
        + (f" ({len(only_known)} of the {len(failed)} failed with only known failures on main)" if only_known else "")
        + (f" (WARNING sleep: {len(slept)} step run(s) overlapped sleep or dark wake, see the sleep lines)" if slept else "")
        + (f" - {blamed}: {' | '.join(reasons_by_step[blamed])}" if blamed in reasons_by_step else ""))
    stopped = [code for _, code in results if code >= STOPPED]
    return stopped[0] if stopped else (1 if failed or skipped else 0)


def next_step(waiting: Sequence[tuple[int, Step]], hand: int, heavy_wanted: Callable[[], bool] = lambda: False) -> tuple[int, Step]:
    """The step a hand of a two-step run takes: the longest one. The queue runs one heavy step at a time and never a heavy one as
    the second (run_queue._second_blocker), so hand 0 takes the heavy ones first and hand 1 leaves them until nothing else is left.
    While another checkout uses the heavy lane, hand 0 takes short steps too, as long as enough of them stay to run beside the heavy
    ones: more than twice their declared seconds, as short steps end in about half of what they declare."""
    def seconds(item: tuple[int, Step]) -> float:
        return item[1].estimate or 0.0
    heavy = [item for item in waiting if seconds(item) > run_queue.HEAVY_SECONDS]
    short = [item for item in waiting if seconds(item) <= run_queue.HEAVY_SECONDS]
    first = heavy if hand == 0 else short
    if hand == 0 and heavy and sum(map(seconds, short)) > 2 * sum(map(seconds, heavy)) and heavy_wanted():
        first = short
    return min(first or waiting, key=lambda item: (-seconds(item), item[0]))


def run_two(pair: smoke_pair.Pair, waiting: list[tuple[int, Step]], finish: Callable[[int, Step], bool]) -> None:
    """Two hands take the waiting steps until none is left or one of them says that the chain ends."""
    lock = threading.Lock()

    def work(hand: int) -> None:
        if hand > 0:
            pair.queued.wait()  # the first hand's step is queued first: a long one may not start as the second step
        while True:
            with lock:
                if not waiting:
                    return
                item = next_step(waiting, hand, run_queue.heavy_wanted)
                waiting.remove(item)
            if not finish(*item):
                with lock:
                    waiting.clear()
                return

    if waiting:
        smoke_pair.drive(pair, work, min(2, len(waiting)))


def steps_at_once(args: argparse.Namespace) -> int:
    """ARC-DEV-5512: 2 for a plain `smoke pr`; 1 with --one-at-a-time or the setting of the whole Mac (./arcanum queue
    --set-smoke-steps 1), for the rolling smoke (--low-priority), and with --env (a capture file named there would be written
    by two viewers at once) or --take-focus."""
    if args.target != "pr" or any(getattr(args, name, None) for name in ("one_at_a_time", "low_priority", "env", "take_focus")):
        return 1
    return run_queue.smoke_steps()


def focus_guard_target(args: argparse.Namespace, prefs_root: Path) -> Path | None:
    """ARC-DEV-403: where the focus guard library of this run goes (in the run's settings folder), None when this run does
    not use one (--take-focus, off macOS)."""
    if getattr(args, "take_focus", False) or not focus_guard.supported():
        return None
    return prefs_root / "focus-guard" / focus_guard.LIBRARY


def focus_guard_library(steps: Sequence[Step], target: Path | None,
                        build: Callable[[Path], tuple[Path | None, str]] | None = None,
                        say: Callable[[str], None] = lambda line: print(line, flush=True)) -> Path | None:
    """The focus guard library the window smokes load: built at `target` when some step is a window run, None (with a
    note: the smoke windows then take the focus as before) when it cannot be built. Nothing is built for a run with no
    window step."""
    if target is None or not any(step.kind == "window" for step in steps):
        return None
    library, why = (build or focus_guard.build)(target)
    if library is None:
        say(f"SMOKE note: {why}; the smoke windows may take the focus")
    return library


def red_on_main_note(args: argparse.Namespace) -> str | None:
    """ARC-DEV-2226: the flag of ./arcanum main-smoke, printed by a PR run (`smoke pr`) while main's rolling smoke is red."""
    if getattr(args, "target", None) != "pr":
        return None
    flag = red_flag.read()
    return red_flag.text(flag) if flag else None


def run(args: argparse.Namespace) -> int:
    if args.target == "verify-pr":  # ARC-DEV-2223: reads git and the journal; no smoke, no queue place
        from . import smoke_verify
        return smoke_verify.run(args)
    if args.target == "viewer-tests":  # ARC-DEV-4303: the terrain viewer unit tests, recorded for verify-pr
        from . import viewer_tests
        return viewer_tests.run(args)
    if args.target in ("root-tests", "mac-tests", "tooling-tests"):  # ARC-DEV-5855, ARC-DEV-5856: checks of the Mac, recorded for verify-pr
        from . import root_tests
        return root_tests.run(args)
    if args.target == "github-tests":  # ARC-DEV-5855: waits for the run of HEAD on GitHub
        from . import github_tests
        return github_tests.run(args)
    if args.target == "data-checks":  # ARC-DEV-5365: the quest and dialog checks on the installed data
        from . import data_checks
        return data_checks.run(args)
    note = red_on_main_note(args)
    if note:
        print(note, flush=True)
    code = run_smoke(args)
    if note and code != 0:
        print(note, flush=True)  # again after a failure, where the summary is read
    return code


KEPT_SETTINGS = "arcanum-smoke-kept"  # --keep-settings; its user removes it


def run_smoke(args: argparse.Namespace) -> int:
    environ = dict(os.environ)
    if environ.get(run_queue.TICKET_ENV):
        raise ValueError("run ./arcanum smoke on its own, not inside ./arcanum run: each smoke takes its own place in "
                         "the queue and checks its own start")
    with temp_folders.stoppable():  # ARC-DEV-6400: a stopped run removes its folder too
        prefs_root = temp_folders.make(temp_folders.SMOKE)
        try:
            return _run_smoke(args, environ, prefs_root)
        finally:
            shutil.rmtree(prefs_root, ignore_errors=True)


def _run_smoke(args: argparse.Namespace, environ: dict[str, str], prefs_root: Path) -> int:
    target = focus_guard_target(args, prefs_root)
    if getattr(args, "take_focus", False):
        os.environ[run_queue.TAKE_FOCUS_ENV] = "1"  # ARC-DEV-4491: the queue adds no guard to these windows either
    conf, imported = config.load_config(), (ROOT / VIEWER / ".godot").is_dir()
    steps = plan(args, conf, prefs_root, environ, imported=imported, focus_lib=target)
    if not steps and args.target == HD_STEP:
        return 0  # the plan said why: no HD pack (HD_SKIPPED)
    if not steps:
        print("SMOKE PASS nothing to run: " + ("no smoke unit of this diff is missing or stale" if getattr(args, "missing", False)
                                               else "no smoke zone covers this diff"), flush=True)
        return 0
    zones = getattr(args, "zones_chosen", ())
    if args.dry_run:
        for step in steps:
            print(f"{step.name} [{step.kind}] {shown(step.command)}")
            if step.expect:
                print(f"  start line: {step.expect}")
        return 0
    godot = environ.get("GODOT") or DEFAULT_GODOT
    if not os.access(godot, os.X_OK):
        raise ValueError(f"no Godot at {godot} (set GODOT)")
    if target is not None and focus_guard_library(steps, target) is None:
        # not built (no window step, or it failed with a note): plan again without the guard
        steps = plan(args, conf, prefs_root, environ, imported=imported, say=lambda line: None, focus_lib=None)
    os.chdir(ROOT)  # the steps name the viewer project and solution relative to the checkout
    for step in steps:
        if step.settings:
            (prefs_root / step.settings).mkdir()
    (prefs_root / VIEWER_TEMP).mkdir()
    print(f"SMOKE settings folder {prefs_root}", flush=True)
    how: dict = {}
    if getattr(args, "low_priority", False):
        how["runner"] = functools.partial(run_queue.run, priority=run_queue.LOW)
    elif steps_at_once(args) == 2:
        how["pair"] = smoke_pair.Pair(lambda line: print(line, flush=True))
    code = execute(steps, **how)
    if zones:
        print(f"SMOKE zones: {', '.join(zones)}", flush=True)  # the PR report names them
    if args.keep_settings:
        shutil.rmtree(prefs_root / VIEWER_TEMP, ignore_errors=True)
        kept = prefs_root.with_name(prefs_root.name.replace(temp_folders.SMOKE, KEPT_SETTINGS, 1))
        prefs_root.rename(kept)  # a name no clean-up takes
        print(f"SMOKE settings folder kept: {kept}", flush=True)
    else:
        print(f"SMOKE settings folder removed: {prefs_root}", flush=True)
    return code


def configure(command: argparse.ArgumentParser) -> None:
    """The `./arcanum smoke` arguments."""
    targets = command.add_subparsers(dest="target", required=True)

    def common(parser: argparse.ArgumentParser) -> None:
        parser.add_argument("--no-build", action="store_true", help="skip the viewer build (dotnet restore and build of "
                            "the viewer solution); only when this checkout's viewer is already built from its sources")
        parser.add_argument("--keep-settings", action="store_true", help="keep the smokes' settings folders (removed "
                            "otherwise, also after a failure)")
        parser.add_argument("--dry-run", action="store_true", help="print each step's command and start line; run nothing")
        parser.add_argument("--no-config-check", action="store_true", help="do not refuse a stage given a map or sector it "
                            "does not pass in (STAGE_NEEDS); the stages are still grouped by configuration")
        parser.add_argument("--take-focus", action="store_true", help="let the smoke windows take the focus as before "
                            "(by default they are background-only on macOS, never active; ARC-DEV-403)")
        parser.add_argument("--low-priority", action="store_true", help="queue every step behind the ordinary runs "
                            "(./arcanum main-smoke uses it, ARC-DEV-2226; a PR run never needs it)")

    def map_options(parser: argparse.ArgumentParser) -> None:
        parser.add_argument("--hero", choices=launch.PREMADE_HEROES, help="start as this pre-made hero")
        parser.add_argument("--sector", help="X,Y: open the map at this sector")
        parser.add_argument("--main-menu", action="store_true", help="open the main menu first (not with --hero)")
        parser.add_argument("--env", action="append", metavar="NAME=VALUE",
                            help="one more variable for the viewer (a capture or probe switch); repeatable")
        parser.add_argument("--all", action="store_true", help="the sampled stages in full: container-click clicks every "
                            "container (default: a sample, a fifth to a third of the time)")

    stages = "comma list of map smoke stages (ARC_AREA_MAP_SMOKE_ONLY; the viewer's MapSmokeStageNames)"
    pr = targets.add_parser("pr", help="the per-PR scope: only the map smoke stages the change touches or is directly "
                           "related to (--stages), and the Crash Site smoke only when related (--crash-site)")
    pr.add_argument("--stages", help=stages)
    pr.add_argument("--windows", metavar="NAME,...", help="with --stages bar: only the pictures of these windows of the Steamwoven look (inventory, loot, "
                    "barter ...; an unknown name lists them all), not the stage: it needs --env ARC_AREA_BAR_CAPTURE=PREFIX and never counts for verify-pr")
    pr.add_argument("--zones", help="comma list of smoke zones to run (" + ", ".join(smoke_zones.CHOICES) + "; "
                    "docs/workflow/toolchain.md#smoke-zones-arc-dev-396), with or without --stages")
    pr.add_argument("--auto", action="store_true", help="pick the zones from the diff against the merge base with --base: "
                    "prints each zone and the files that chose it; a diff no zone covers runs nothing")
    pr.add_argument("--missing", action="store_true", help="with --auto: only the units verify-pr would still name as missing or stale "
                    "for this checkout, the windowed self-test included; none left: nothing starts")
    pr.add_argument("--base", help="the ref --auto diffs against (default origin/main; fetch it first)")
    retry = argparse.BooleanOptionalAction
    pr.add_argument("--retry", action=retry, default=None, help="after a failed stage process, run its unfinished stages one to "
                    "a process, so no stage after the failing one goes unchecked and a stage that fails only after the "
                    "others is named (default: off for pr, on for complete)")
    pr.add_argument("--map", help=f"the map the stages run on (default: the map each stage needs, {MAIN_MAP} for most)")
    pr.add_argument("--one-at-a-time", action="store_true", help="run the steps one after another as before ARC-DEV-5512 (by "
                    "default up to two at once; ./arcanum queue --set-smoke-steps 1 does it for every checkout)")
    map_options(pr)
    pr.add_argument("--crash-site", action="store_true", help="also the Crash Site smoke first, when the change is related "
                    "to it (the pinned exterior, the cave, their inputs)")
    common(pr)
    full = targets.add_parser("full", help="the full map smoke chain: the Crash Site smoke, then the whole map battery "
                              "on the main map at the Crash Site, the town and the wilderness, and on elven ruins")
    common(full)
    complete = targets.add_parser("complete", help="the nightly run (./arcanum daily): the full chain, then every stage the "
                                  "viewer accepts, grouped by configuration; core plus all heavy zones")
    complete.add_argument("--retry", action=retry, default=None, help="retry the unfinished stages of a failed process one to a "
                          "process (default on)")
    common(complete)
    hd = targets.add_parser(HD_STEP, help="the complete run's HD step alone (ARC-DEV-3836): the menu stage with the three HD verify "
                            "switches on the installed HD pack; without a pack it says the HD readbacks were skipped")
    common(hd)
    one = targets.add_parser("map", help="one map's smoke: every default stage, or --stages")
    one.add_argument("name", help='the map folder name, e.g. "crash site cave" or Arcanum1-024-fixed')
    one.add_argument("--stages", help=stages)
    map_options(one)
    common(one)
    crash = targets.add_parser("crash-site", help="the Crash Site smoke alone: the pinned exterior regression with the "
                               "cave (area mode without --area-map)")
    crash.add_argument("--hero", choices=launch.PREMADE_HEROES, help=f"the pre-made hero (default {CRASH_SITE_HERO})")
    crash.add_argument("--env", action="append", metavar="NAME=VALUE", help="one more variable for the viewer; repeatable")
    common(crash)
    verify = targets.add_parser("verify-pr", help="the pre-merge check (ARC-DEV-2223): every smoke stage `pr --auto` selects for "
                                "the diff against --base (and the self-test and the map stage for click or walk changes) has a "
                                "passing run of this checkout on the files as they are; runs no smoke, exit 1 when one is missing")
    verify.add_argument("--base", help="the ref the diff is taken against (default origin/main; fetch it first)")
    targets.add_parser("viewer-tests", help="the unit tests of the client's code (World, Presentation and tool test projects, no real data, about 2 min) "
                       "through the dotnet queue, recorded so verify-pr can require them for a diff that touches Arcanum.World, "
                       "Arcanum.Session or the viewer (ARC-DEV-4303)")
    targets.add_parser("github-tests", help="wait for GitHub's run of the root .NET, viewer and tooling tests, the self-tests and docs_check for exactly HEAD (push it "
                       "first) and print its result; one blocking command that keeps the merge turn; exit 1 when it is not green (ARC-DEV-5855)")
    targets.add_parser("root-tests", help="the root solution's .NET tests (no real data) on the Mac through the dotnet queue, recorded so verify-pr "
                       "takes them when GitHub gives no answer (ARC-DEV-5855)")
    targets.add_parser("mac-tests", help="the tooling tests that need macOS or this Mac, through the dotnet queue, recorded; verify-pr requires them "
                       "on the files that merge (ARC-DEV-5856)")
    targets.add_parser("tooling-tests", help="every tooling test, the dat probe and the oracle self-tests on the Mac, recorded so verify-pr takes them when "
                       "GitHub gives no answer (ARC-DEV-5856)")
    targets.add_parser("data-checks", help="the generated quest and dialog checks and the headless quest scenarios on the installed game's data "
                       "(ARC-DEV-5365) through the dotnet queue; without an installed game it says NOT RUN and exits 3, never a pass; "
                       "run by ./arcanum daily")
    test = targets.add_parser("self-test", help="the viewer's synthetic --self-test (no game data)")
    test.add_argument("--headless", action="store_true", help="Godot --headless (default: with a window)")
    test.add_argument("--env", action="append", metavar="NAME=VALUE", help="one more variable for the viewer; repeatable")
    common(test)
