# Documentation index

Pages are grouped below by kind: project (status, plans, decisions), development (workflow and tooling), formats and world contracts, rendering, input and scripting, research evidence, and player-facing pages. Start with [current status](project/status.md), [vision](project/vision.md), the [missing systems plan](project/missing-systems-plan.md) and [toolchain](workflow/toolchain.md). Research documents retain historical claims and evidence boundaries; linked implementation pages describe current APIs. Active tasks come from the owner ([task workflow](workflow/tasks.md)).

## Project

- [Project status and component catalogue](project/status.md)
- [Project vision](project/vision.md)
- [Missing systems: map and work plan](project/missing-systems-plan.md)
- [Open bugs register (B01-B54)](research/open-bugs.md)
- [Function audit against the original: state and plan](research/function-audit-plan.md)
- [Full-game functional requirements and bounded implementation coverage (draft)](requirements/README.md)
- [Architecture direction](architecture/decisions.md)
- [Where is what: from behaviour to code](architecture/where-is-what.md)
- [Topic folders of the source projects](architecture/source-folders.md)
- [Stage 2 of the code structure: the cuts inside the limits and the state to close first](architecture/stage-2-cuts.md)
- [The checkpoint at the end of stage 2: frame time, reading cost, sizes and the stop rule](architecture/stage-2-checkpoint.md)
- [Rules of the code structure and the numbers that only fall](architecture/code-structure.md)
- [Arcanum.Data: API, limits and commands](project/components/Arcanum.Data.md)
- [Arcanum.Executable: the x86 interpreter of the player's Arcanum.exe](project/components/Arcanum.Executable.md)
- [Arcanum.Godot viewer: shared-toolchain commands and known limits](project/components/Arcanum.Godot.md)

## Development

- [Toolchain and verification entry points](workflow/toolchain.md)
- [Private local diagnostic launch and build retention](workflow/local-development.md); [which builds may be deleted](workflow/build-retention.md); [local project data: in use vs legacy, quarantine, retention](workflow/local-data.md)
- [Packaged builds: prerequisites, commands, daily build](workflow/packaging.md)
- [Task workflow](workflow/tasks.md) and [task naming](workflow/task-naming.md)
- [Smoke stability baseline](workflow/smoke-stability.md)
- [Original executable check](research/original-executable-check.md): how original behaviour and bugs of the original game are classified, and the function oracle (emulating single functions of the executable)
- [Original oracle and reconstruction removal (ARC-RES-051)](research/original-oracle-research.md): trial results, tools and plan for checking Steamwoven against the executable and removing the source reconstruction
- [Cost of the safe rendering thread on macOS Metal (ARC-DEV-4700)](research/render-thread-cost-4700.md): frame times and memory growth of the safe and separate rendering threads in the packaged game
- [What the inventory key costs (ARC-UI-3422)](research/inventory-key-cost-3422.md): what the 14 ms repeated and 28 ms first open are made of, and the trim: repeated open 19.8 to 11.9 ms median in three package runs per side, captures pixel-equal.
- [Blocking gen2 collections on macOS (ARC-RENDER-3421)](research/gen2-blocking-collections-3421.md): three package runs per collector: the server collector's longest blocking gen2 pause is 5.2 ms, the workstation's 15.6 ms
- [Native memory in play on the safe rendering thread (ARC-DEV-4715)](research/native-memory-safe-thread-4715.md): two 21-minute package runs; the growth levels off idle and in the walk and scroll loop.
- [Prototype extraction (ARC-RES-085)](research/prototype-extraction.md): how the original builds its prototype files at its first start, and how Steamwoven builds them from the player's own executable on an installation the original never ran
- [Arcanum.Data](project/components/Arcanum.Data.md)
- [Arcanum.Godot viewer](project/components/Arcanum.Godot.md)

## Formats and world

- [ART: evidence-bounded one-frame decoder subset](formats/art.md)
- [DAT container: evidence-bounded R1 note](formats/dat.md)
- [Bounded DLG reader](formats/dlg-reader.md)
- [Bounded map and sector notes](formats/maps.md)
- [HD pack and recipe format](formats/hd-pack.md)
- [Our own prototypes](formats/own-prototypes.md)
- [Content packs of the community: format 1, a proposal; nothing reads it yet](formats/content-pack.md)
- [Bounded static-object loader](world/static-object-loader.md)
- [Terrain loader](world/terrain-loader.md)
- [Bounded terrain obstruction components](world/terrain-obstruction-components.md)
- [Bounded static-obstruction components](world/static-obstruction-components.md)
- [Area traversal contract: coverage, disposition, readiness gate](world/area-traversal-contract.md)
- [Grid movement runtime and policies P1–P8](world/grid-movement-runtime.md)
- [Bounded production cardinal traversal assessment](world/cardinal-traversal-assessment.md)
- [Click-to-move route (ARC-WORLD-007: core and LMB in area)](world/click-route-runtime.md)

## Rendering, input and scripting

- [Terrain, static, actor and world diagnostic viewer (ARC-RENDER-003/004/005)](rendering/terrain-viewer.md)
- [Bounded actor visual contract — original-runtime parity NOT READY](rendering/actor-visual-contract.md)
- [ARC-INPUT-001 diagnostic palette and WORLD keyboard/mouse route](input/diagnostic-palette.md)
- [Crash Site day/night ambient and cave lighting (ARC-RENDER-010, ARC-RENDER-012)](rendering/area-lighting.md)
- [Actor anchor and original wall fade (ARC-RENDER-011)](rendering/terrain-viewer.md#actor-anchor-and-wall-fade-arc-render-011)
- [ARC-RENDER-008 passability overlay](rendering/passability-overlay.md)
- [HD presentation contract: scaled crop, Legacy anchors, per-frame fallback, toggle (ARC-RENDER-013)](rendering/hd-presentation-contract.md)
- [HD interface art: U1/U2 methods and rules](rendering/hd-interface-art.md)
- [HD pack gap census: interface arts, fonts, portraits and bitmaps the installed pack still lacks (ARC-RES-2946)](rendering/hd-pack-gap-census.md)
- [HD pack quality audit of icons and pictures per category: spells, icons, schematics, cursors, portraits, with a recommended source each (ARC-RES-3144)](rendering/hd-pack-picture-quality-audit.md)
- [HD item pictures: the recipe of a group, the batch tool, what a rule makes, the pilot on hold (ARC-UI-6177)](ui/item-picture-recipe.md)
- [HD world map and town maps: town-map tiles are a pure render, world-map x4 upscale compared (ARC-RES-2992)](rendering/hd-world-town-map.md)
- [HD pack audit against the 4:3 composition: verdicts per kind, sampling at fractional scale, the main-menu plate, kit master scale (ARC-RES-2949)](rendering/hd-pack-4x3-audit.md)
- [HD upscale methods at 2×: AI vs pixel-art scalers, alpha, palette slots, terrain seams, licences (ARC-RES-033) — research only](rendering/hd-upscale-research.md)
- [HD item pictures: the census of the inventory and worn pictures and their drawing groups (ARC-RES-6176)](ui/item-pictures.md)
- [Original look of the inventory, loot, character, logbook and world-map windows (ARC-UI-051: plan; inventory done; ARC-UI-052: loot done; ARC-UI-065: steal done)](ui/original-windows.md)
- [ARC-UI-001 display/UI validation](input/display-ui-validation.md)
- [Gamepad prototype evidence](input/gamepad-prototype.md)
- [Gamepad interface concept](ui/console-interface/README.md): references, rules and the inventory of our screens (ARC-GPAD-6418)
- [The new look in pictures](player/new-look.md): the page for players behind the README, with its pictures in `assets/readme/` (ARC-DEV-7056)
- [Pictures for a Steam library](ui/steam-library-pictures.md): the owner's choice, sizes, file names and the rule for pictures from the player's own game (ARC-UI-7042)
- [Synthetic movement study](input/gamepad-movement-study.md)
- [Bounded local-pathfinding study](input/arcanum-pathfinding-study.md)

## Research evidence

- [ART decoder specification record](research/art-decoder-spec.md)
- [ART research evidence record](research/art-evidence.md)
- [Actor visual evidence and anchor readiness gap (ARC-RES-009)](research/actor-visual-evidence.md)
- [Actor world-anchor placement evidence (ARC-RES-010)](research/actor-placement-evidence.md)
- [Crash Site sector framing: R3 correction](research/crash-site-framing.md)
- [Crash Site selected-sector objects](research/crash-site-objects.md)
- [Crash Site terrain identifier resolution (ARC-RES-004)](research/crash-site-terrain-resolution.md)
- [Selected Crash Site sector passability evidence (ARC-RES-011)](research/sector-passability-evidence.md)
- [Static-obstruction evidence (ARC-RES-012)](research/static-obstruction-evidence.md)
- [DAT R1 evidence record](research/dat-evidence.md)
- [ARC-RES-005 dialogue evidence record](research/dialog-evidence.md)
- [ARC-SCRIPT-4601 dialog triage: bank guard, herbalist, Gladys and Archibald](research/dialog-triage-4601.md)
- [ARC-SCRIPT-4600 dialog triage: Vollinger recruitment and nested final-line transfers](research/dialog-triage-4600.md)
- [ARC-MAGIC-4598 spell triage: the player's spell 60 at Virgil and Virgil's own heal](research/spell-triage-4598.md)
- [ARC-WORLD-4599 navigation triage: corpse detours in combat and goal 7 walks to held tiles](research/nav-triage-4599.md)
- [Research method and R1 boundary](research/method.md)
- [Dead code and leftovers of old iterations (ARC-RES-3381)](research/dead-code-audit-2026-11-26.md): evidence table, owner questions and the removal issues under #3377
- [Game rules still in the Godot viewer and a plan to move them out (ARC-RES-4343)](research/viewer-rules-inventory.md): inventory by system with line counts, target projects, sliced plan with the smoke stages each slice makes headless, ADR proposal on the client's location
- [Crash Site scenery placement and overlap (ARC-RES-008)](research/scenery-placement.md)
- [The inventory paper doll: body, layer order, places (ARC-UI-4410)](research/paper-doll-layers.md)

## Player

- [Alpha install and first start](player/alpha-build.md)
- [Hotkeys](player/hotkeys.md)
- [How the two sets of rules differ](player/rule-differences.md): every difference between Original and Steamwoven, in plain words

## Standalone labs

- [Display UI lab](../experiments/display-ui-lab/README.md)
- [Gamepad lab](../experiments/gamepad-lab/README.md)
- [Contributor guidance](../CONTRIBUTING.md)
