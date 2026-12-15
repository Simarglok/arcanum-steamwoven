# ARC-WORLD-4599 navigation triage: corpse detours in combat and goal 7 walks to held tiles

This is the evidence record for two movement reports, read together in one diagnostic pass:

- #4594: in combat the hero walks around dead NPCs.
- #4161: NPC routine and wander walks of goal 7 have no second path request to a held tile. Its field case is the Dernholm guards of #4587 and PR #4593.

The record uses identifiers only. No original text, saves, logs or screenshots are included. Production fixes are not part of this task: each confirmed cause has a handoff below.

## Inputs, build and limits

| | |
| --- | --- |
| Triage checkout | main `eccd61252`, which includes #4617 / PR #4630, the AI host's occupancy overlay kept per plan |
| Original | retail 1.0.7.4 `Arcanum.exe`, read from the exports in `research-private/` (decompiled C and disassembly). One reader, so F1; no oracle run |
| Synthetic checks | `tests/Arcanum.TerrainViewer.Tests/NavigationTriage4599Tests.cs`: 10 tests on invented maps, no original data |
| Real-data check | `DernholmGuardTests` of #4587 (opt-in `RealData`, needs `DAT_ROOT`), run again on `eccd61252`: 5 of 5 pass |
| #4594 inputs | The owner's report has no save and does not name a combat mode, so the case is rebuilt on an invented map |

```sh
./arcanum run --kind dotnet -- dotnet test tests/Arcanum.TerrainViewer.Tests -v q --nologo \
  --filter "FullyQualifiedName~NavigationTriage4599Tests" --logger "console;verbosity=minimal"   # 10 of 10 pass
DAT_ROOT=/Applications/Arcanum ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.TerrainViewer.Tests -v q --nologo \
  --filter "FullyQualifiedName~DernholmGuardTests" --logger "console;verbosity=minimal"          # 5 of 5 pass
```

**The tests pin what the code does today.** A test whose name ends in `_today` describes a cause listed below. The fix for that cause must change the assertion that names it.

**Limits:**

- No packaged-game replay, and no screen pick.
- Click-through on a body (#1937) is excluded by construction. The click tests hand the route a ground cell beyond the body, not an object pick.
- How the original turns a click on or over a corpse into a pick was not read.
- No test runs a turn-based round. The claim that a round plans the same as real time rests on reading the route source, which takes no round input.

## Map: source issue to classification

| Source | Classification | Confidence | Canonical issue |
| --- | --- | --- | --- |
| #4594 hero detours around dead NPCs in combat | Independent cause, reconstruction slip: the occupancy overlay has no life-state filter | High: the code, the synthetic repro and the executable agree | #4594 (reused) |
| #4161 goal 7 walks to a held tile | Independent cause, reconstruction slip, as filed: the second request is limited to script walks | High: the code, the synthetic and real-data repro and the executable agree | #4161 (reused) |

**Not duplicates.** The two reports share no cause:

- **#4594** fails on middle steps.
  - It happens only while critters block the plan, which is the mover's combat mode.
  - It fails at the overlay that both the planner and the step admission read.
- **#4161** fails at the destination.
  - It happens in both rule modes, in or out of combat.
  - It fails at the retry decision in the goal 7 node.
  - Its held tiles in the field case are beds, which are static objects, not critters.

Fixing either one leaves the other's repro unchanged.

## AC1: #4594, a ground click beyond an intermediate tile

The fixture is `AreaCritterPassTests.Steps()`: open ground with an NPC record on (12,10). The hero is on (10,10) and the click is on (14,10). The route source and the grid session are wired as the viewer wires them (`TerrainViewerWorld.RouteSourceFor`, `DiagnosticGridActor`):

- Critters pass the plan unless the hero is in combat mode.
- The dead test is `AreaCritterDeadNow`.
- The session admits each step with the same overlay.

| Case (combat mode) | Planned cells | Executed | Original |
| --- | --- | --- | --- |
| Empty tile (record removed) | Straight line through (12,10), 4 steps | Arrives, 4 steps | Same |
| Living hostile NPC on (12,10) | Around (12,10), 4 steps (diagonal detour on open ground) | Arrives, 4 steps | Same: a living critter refuses the step (LR12) |
| The same NPC dead in place before the plan | **The living NPC's detour**, cell for cell | Arrives, 4 steps | Straight across the body |
| An NPC that moved there and died | Around (12,10) | Arrives | Straight across the body |
| Plan across the body, admission in combat mode | Through (12,10) | **Refused** at the step onto it (`ROUTE_STEP_DENIED`); the hero stops on (11,10) | Admitted |
| The same, with LR12's middle-step pass for that step | Through (12,10) | Arrives, 4 steps | Admitted |

**Real time and a turn-based round plan alike.** The route source reads only three things: the overlay, the combat-mode answer and the dead test. No round state is read.

**Where a round differs.**

- **Admission.** The Original rule's middle-step pass applies there (LR12, `MiddleStepPassesCritters`). That pass only matters for a plan that already crosses the body.
- **Cost.**
  - On this open fixture the detour takes no extra step, so its action-point cost is the same.
  - Where the body stands in a one-tile gap, the detour costs extra steps, or there is no path at all.

**Outside combat mode** critters pass the plan and the admission, so a corpse is crossed there today.

**The original** (exe reading, F1):

- The search 0x41F9F0 and the straight attempt 0x41F840 test every step through the tile test 0x43FE00.
- The traversal mode comes from 0x41F570. That mode has bit 4 only with request flag 0x10.
- 0x43FE00 lists the stepped-onto tile with mask 0x3801F. Destroyed and switched-off objects are not listed (FC2), but dead critters are.
- **Critter branch** (0x4403F7–0x44042C):
  - With bit 4 set, the critter is skipped.
  - Otherwise 0x45D8D0 is asked.
    - Dead (hit points ≤ 0) falls through to a tail that acts only in mode 0x8, which a path request never sets.
    - Alive goes to the blocker store and refuses the step.
- **No cost.** No critter adds cost; the search adds +90 only for a trap the mover avoids and +50 only for a window piece.
- **The destination gate** of 0x41F3C0 (mask 0x1800C) skips a dead PC or NPC.
- **The step test 0x425760** (run flag 0x400, LR4) uses the same 0x43FE00 branch. Its mode never has bit 4, so a living critter is refused there and a dead one is skipped.
- **LR12's word "living" is therefore established**, at 0x44041C / 0x440426, not inferred.

## AC2: #4161, the routine NPC to a held and a free destination

**The repro.** The fixture is `AreaAiRouteTests.Open`: an open 32 × 32 map with the NPC on (10,20). The destination (15,20) is held, either by the hero or by a static bed object as in #4587. It runs in both rule modes.

| Case | Request | Stopping cell | Original |
| --- | --- | --- | --- |
| Routine walk (`OrderWalk`, goal 7, not a script's) to the held tile | One request; no path; `NoPath` and the run ends | **(10,20)**: the NPC does not move | (14,20), one step short (second request, flag 1) |
| Script walk (`ScriptWalk`, goal 7 with `ScriptWalk`) to the held tile | Two requests (ARC-SCRIPT-4159) | (14,20) | (14,20) |
| Routine walk to a free tile past a bed on (12,20) | One request, found around the bed | (15,20) | (15,20) |

**The real-data leg.** `DernholmGuardTests` replays the six paused walkers of #4587 on the installed data. With NPC passages the exact plan fails for the five bed targets. Removing only the target bed restores each path, and `PlanApproach` ends one cell away. The test still passes on `eccd61252`, so #4617 changed nothing here.

**The cause.** `ExecutorRules.RunToTileNode` asks the second request only when `request.Scripted` (`src/Arcanum.Simulation/Ai/ExecutorRules.cs`, the `StopsShort` retry).

**Destination handling against intermediate steps.**

- The failing step is the destination: the bed tile itself.
- Intermediate steps are tested alike in the first and the second request.
- A blocker on a middle tile is walked around (third row of the table).

**The original** (exe reading, F1):

- **Two requests.** 0x427730 asks request flag 0 and then, with no path, flag 1, both through 0x425BF0 with second argument 1. It has no caller-specific branch.
- **The only branches:**
  - the global 0x62AC6C;
  - run flag 0x4000, which skips the first request;
  - a refusal by 0x425BF0.
- **What flag 1 skips.** It skips the destination gate of 0x41F3C0 (flags & 0x41) and the tile test for the step onto the target only. The search returns one step fewer. Middle steps are tested normally, and in combat living critters still refuse them.
- **The starters.** 0x4AD1B0 → 0x4341C0 starts goal 7 for the waypoint and standpoint steps, with no planner input of the caller's.
- **The wanders.** The wander starters 0x435E60 and 0x436040 start goals 65 and 66, not goal 7. Whether those goals' node tables push goal 7 was not read. The port's wander node replaces itself with goal 7, so its walk takes the same node.

## AC3: occupancy source, life-state filter and retry decision

| | Hero click (#4594) | NPC goal 7 walk (#4161) |
| --- | --- | --- |
| Planner | `HeroAdapter.PlanWalk` → `RouteFollower.PlanWalk` → `RoutePlanner` over `AreaRouteSource` | `ExecutorRules.RunToTileNode` → `AreaAiHost.PlanPath` / `PlanRoute` → `RoutePlanner` over `AreaRouteSource` |
| Occupancy source | `AreaPcOverlay.Pc()`: the companions, the AI movers' moved records and `Held()` cells, the switched-on NPCs, the removed set | `AreaAiHost.OccupancyOnce` → `Occupancy()` (#4617): the moved records, the hero's cell, the other movers' cells and the companions, switched-on NPCs and removed objects, kept per plan on a stamp (session version, movers' version, hero cell, companions) |
| Life-state filter on planned steps | **None.** `AreaOccupancyRules.Overlay` blocks a T0 PC/NPC record unless it is moved, and blocks every `Occupied` cell. `AreaAiMovers.Held()` yields dead movers too | **None**, for the same reasons. It does not matter for #4161's beds, but an NPC in combat mode also walks around corpses |
| Life-state filter elsewhere | `AreaRouteSource.StepEntersCritter` (LR5 segment end) reads `dead`; the step admission (`AreaGridSession.Advance`) has none | `StepEntersCritter` reads `DeadRecord` |
| Retry decision | `RouteFollower`: a refused step stops or replans per `RefusedStepEndsWalk` (LR5); far click per LR4 | `RunToTileNode`: the second request only for script walks (**#4161**); the Steamwoven corridor (`FarWalk`) for script and own-standpoint walks |

**The ledger rows against the entry points.**

- **LR5** holds: `HeroAdapter.StepBlocked` asks `StepEntersCritter` for a segment's last step, which skips the dead.
- **LR12**:
  - **The plan:** the planned step in combat mode is the port's gap. The ledger row's "living" is right, but the port blocks the dead too.
  - **The walk:** after the plan, the middle-step pass is `HeroAdapter.BeginStep` → `GiveStep(..., MiddleStepPassesCritters)`.
- **WS14** holds for the starter (`OrderWalk` → `StartRouteWalk`, goal 7). Its sentence "tries the path with request flag 0 and then with flag 1" is the original's. The port does that only for script walks.
- The known scope of #4161 is unchanged: the hero's detour has a separate cause.

## AC5: handoffs

### #4594: a life-state filter in the occupancy overlay (reused issue)

**Done by ARC-WORLD-4594** as bounded below; the `_today` corpse assertions of `NavigationTriage4599Tests` are inverted and the exe reading of the critter branch and the destination gate is F2 ([LR12](ledger/world.md)). Where the AC1 bullets say "bit 4" they mean the mode value 0x4.

- **Bounded fix.** A dead PC or NPC does not block a planned or admitted step, in both rule modes: in the original a corpse never blocks.
  - In `AreaOccupancyRules.Overlay` (or the overlay builders), a T0 PC/NPC record that the session reads as dead counts as moved.
  - `AreaAiMovers.Held()` and its users leave out dead movers. These users are `AreaPcOverlay.WithAiMovers`, `AreaPcOverlay.AiMoversMoved` and `AreaAiHost.Occupancy`.
  - The living-critter rule and every other blocker stay as they are, and the destination gate (DC2) skips the dead too.
- **Cache stamps.**
  - `AreaPcOverlay._pcMovers` is keyed by `Movers.Version`, which a death does not change.
  - `AreaAiHost.OccupancyOnce` is keyed by the session version; check that a death moves it.
  - A filter on held cells therefore needs a life stamp in both.
- **Components:** Arcanum.World (`AreaOccupancy.cs`, `AreaPcOverlay.cs`, `AreaAiMovers.cs`, `AreaAiHost.cs`). Viewer wiring only if the dead test has to be passed in.
- **Regression checks:**
  - Invert the `_today` assertions of the corpse tests in `NavigationTriage4599Tests`. The dead NPC is then crossed on the straight line, both in place and after it moved, and the admission takes the step.
  - Keep `AreaCritterPassTests`, `AreaAiRoute*` and the `combat` / `map` smoke stages.
  - The click and walk handling runs `./arcanum smoke pr --stages map` and `./arcanum smoke self-test`.
- **Dependencies:** none. #4625 (step evidence allocation) touches the same overlay path, so merge order matters only for conflicts.

### #4161: the second request for every goal 7 / 55 walk (reused issue)

**Done by ARC-WORLD-4161** as bounded below; the `_today` routine assertion of `NavigationTriage4599Tests` is inverted and the test renamed. `DernholmGuardTests` checks the planner, whose answers did not change: the exact request fails on the bed and the second one ends beside it.

- **Bounded fix.**
  - In `ExecutorRules.RunToTileNode`, ask the `StopsShort` request for every goal 7 and 55 run, not only script walks. Goal 4 keeps its single planner.
  - Correct the comment on the wander node, which says that the world folds in the second request.
  - Keep the Steamwoven corridor rule (`FarWalk`) as it is for script and own-standpoint walks.
- **Components:** Arcanum.Simulation (walk goal nodes). Arcanum.World only if `PlanRoute`'s `StopsShort` branch needs a change.
- **Regression checks:**
  - Invert the routine row of `The_routine_walk_to_a_held_tile_does_not_move_today_and_the_script_walk_stops_one_short`: the routine NPC ends on (14,20) in both rule modes.
  - Then update the #4587 `DernholmGuardTests` expectations for the five bed targets.
  - `AreaAiRouteTests` (the script walk tests of ARC-SCRIPT-4159).
- **Dependencies:** none.
- **Open:**
  - the node tables of goals 65 and 66 in the original;
  - where run flag 0x4000 is set.

### Next discriminating checks for what stays open

- **A save from the owner's combat**, if the fix does not end the report. Check whether the body was a T0 record, killed in place, or an AI mover that had moved; both paths are covered by the fix above.
- **A second reader or an oracle run of 0x43FE00** to raise the corpse reading from F1 to F2.
