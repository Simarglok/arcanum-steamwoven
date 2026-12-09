# Headless quest scenarios (ARC-SCRIPT-4149, epic #4147)

A scenario drives a quest chain on the player's installed data through the viewer's own hosts, without a window, over game time, and compares the key events with an expected list. The point is to catch
the trigger-timing and effect defects of the owner's play check of epic #3523 (#4142-#4146, #4165, #4187) before a human plays. Opt-in like the other real-data checks: `DAT_ROOT` = the installed game
folder; without it the test is inconclusive. Game text never enters git: expectations are ids (dialog script, line, response and cell numbers).

Run (the Shrouded Hills chain takes about 15 s plus the build):

```sh
DAT_ROOT=/Applications/Arcanum ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.TerrainViewer.Tests \
  --filter "FullyQualifiedName~QuestScenarioShroudedHillsRealDataTests" -v q --nologo --logger "console;verbosity=detailed"
```

## Parts (`tools/terrain-viewer/Core/Scenario/`, Godot-free)

- `QuestWorld`: loads the shown map with the viewer's load operation (`AreaLoadOperation`), builds the hosts the viewer builds over it (inventory, combat, script use, conversation, AI) and the frame driver
  (`AreaFrameDriver` with the AI frame participant and the goal-step router). `AddCompanion` joins a follower of another window of the main map (Virgil), `Arrive` runs the followers' new-sector scripts.
- `QuestHero` (headless twin of the viewer's hero adapter, see below) and `QuestTalk` (the dialog flow without its window).
- `QuestActions`: what the hero does, each through the viewer's request path: `TalkTo` is an `ObjectClickRequest` and `WalkTo` a `WalkRequest` applied by `HeroRequestHost`, which starts the goal runs of
  `AreaHeroRunsHost` (the hero walks to the speaker on the table and the talk goal asks for the dialog); `Converse` chooses replies by response id as the dialog panel does; `Wait`/`WaitUntil` spend host frames
  of 50 ms. `Place` is the one set-up action (the viewer smokes' `AreaSmokePlace`): it stands the hero where the chain needs it.
- `QuestRunner`: steps (`QuestStep`: an action and the events it must leave, in order) compared by `QuestRunner.Compare`. A kind written `!kind` must not appear in the step. A step that meets a defect on
  main carries `KnownDefect` (the issue number) and must then still differ; a step that starts to match fails until the marker is removed.
- Shared with the viewer, not copied: the talk request's decision what to show (`AreaTalkPresentation`, ARC-SCRIPT-4143: a script that skips default opens no window), the line ids of floats
  (`AreaScriptFloat.Script`/`Line`), and every rule of the hosts above.

## Shrouded Hills (`QuestScenarioShroudedHillsRealDataTests`)

| Step | Defect it was built from | Events (ids) |
| --- | --- | --- |
| Entering the town with Virgil | #4142 (his first-visit line was dropped by the combat host's life-fact lookup, fixed with #4145) | `new-sector` of script 1324 (his script 1568, no teleport), then `said 1324` line 1324:380 |
| Walking to Doc Roberts and talking | the talk request path | `dialog-open 1280` |
| First talk to the agreement, the hero standing on the only way out of the house | #4144 | replies 2, 53, 58, 64, 79, 91, 98, 113; the talk resumes script 1280 at lines 32 and 30 |
| Doc leaves the house at once | #4144 (script walks plan past living critters as the original, SW1/DW3 in the scripts ledger) | `at 1280` beyond 4 cells of his house cell within 300 frames |
| A second talk while he walks | #4143 | `said 1280` line 1280:193, `dialog-none ScriptEnded`, no `dialog-open` |
| Doc reaches the bank front | ARC-SCRIPT-4293: the tile script 1654 on his house-exit tiles (run for an NPC that steps on it, ledger TR3) walks him to the front and writes both standpoints there | `at 1280` within 1 cell of (90240, 84183) within 900 frames |
| The hero talks to him there | the robbery talk opens only when Doc stands within one tile of the front (script 1280 line 6) | `dialog-open 1280`, no `said 1280` |
| The robbery talk, script 1280 lines 16-21 | ledger DOC1 | replies 153 and 266, the talk resumes at lines 16 and 21; quest 1060 Accepted; Doc follows the hero (`leader 1280 pc`) |

Not in this slice (follow-ups under #4147): the companion bodies and the robbery fight with Virgil (#4145, [#4298](https://github.com/Simarglok/arcanum-steamwoven/issues/4298)), the heartbeat talk and Doc's
walk home in both rule modes (#4165, [#4299](https://github.com/Simarglok/arcanum-steamwoven/issues/4299)), the herbalist's dialog 1040 (#4187, [#4300](https://github.com/Simarglok/arcanum-steamwoven/issues/4300)) and the halfling #4146 (#4294).
The Doc Roberts steps before the robbery used to end at his post (90218, 84155), which is where script 1342 sends him after the first talk; without the NPC tile scripts the kit never ran script 1654, which is
what moves him on to the bank front in the viewer (the owner's play of 2026-12-05 had the hero talk to him there).

Each fix was reverted locally, one at a time, and the scenario failed on exactly its step: #4142 by reversing the `AreaCombat.Facts(entity)` change of PR #4152, #4143 by making `AreaTalkPresentation`
show a window for `ScriptEnded`, #4144 by dropping the `ScriptWalk` flag of the script walk and the Steamwoven fall back of `MayPassWithoutWayAround` (the step "Doc leaves the house at once" fails: he stands still).
The reverts are never committed.

## Where the headless twin can drift from the viewer

The viewer implements `IHeroActions` (`ViewerHeroActions`, `TerrainViewerHeroRequests.cs`) and `IAreaHeroRunsViewer` (`ViewerHeroRuns`, `TerrainViewerHeroRuns.cs`) over its application object; `QuestHero` supplies
the same things (feet, positions, targets) and decides nothing. A change to either side must be checked against the other until ARC-SCRIPT-4292 moves the viewer's adapter and composition into
Arcanum.World and retires the twin. The places:

- **Feet.** The viewer's world frame (`AdvanceWorldGrid`) runs about twenty `Process*` passes (attack, spells, doors, round, knock-down ...) around the route drive; `QuestHero.Frame` runs only the route
  drive and writes the hero's location. The hero's occupancy overlay of moving NPCs (`AreaPcOccupancy`) is not wired, so an NPC never blocks the hero's step.
- **Facts and click facts.** `Facts()` and `ClickFacts()` answer for a hero that is always active and out of combat mode; the viewer reads doors, attack, spells and the settings. `Options()` has always-run off.
- **Targets.** `ObjectTarget` and `ApproachTile` know speakers only (the viewer also doors, inventory targets, pick pocket victims and item aims); the approach cell is picked as the viewer picks it for a speaker.
- **Talk.** `QuestTalk` follows `TerrainViewerConversation` (`BeginConversation`, `PresentTalkStart`, `FinishConversation` with the script resume) without the refusals (`startRefused`, `greetingRefused`), the
  companion admission, the voice, the bubbles, the hero's turn to the speaker and the barter, schematic, map and sheet window ends.
- **NPC tile scripts.** `QuestWorld.RunNpcTileScripts` follows the viewer's `RunNpcTilePending` (`TerrainViewerAi.cs`): the entered-cell notices of the AI host run the shown map's tile script for the NPC through
  `AreaMapTransfers.EnterByCritter` (the runner is wired as `StartMapTransfers` wires `CritterTileRunner`). It has no refusal log, no award of experience (`Awarded`), no scripted conversation a run asks for, no budget of 64 runs a frame, no arrival notices of a map open (`_arrivalTilePending`, `TakeTeleportedMarks`) and no
  companion body (a follower of the group enters tiles through `RunCompanionTileScripts`, not here); the notices wait while a conversation is open, as the viewer's do.
- **World wiring.** `AreaScriptWorld` has the delegates a scenario needs (hero cell, critter cell, script walk, map area, companions); the viewer wires about fifty. The AI scene has the NPCs, the hero cell,
  the companions and the table only. A follower added by `AddCompanion` gets one point of damage so that it has a life record (as the #4142 test did).
- **Companion bodies.** A follower of another window (Virgil) has no body on the shown map: the #4144 step places the hero on the way out, not a companion, which the owner's play check had (a companion body is
  a follow-up with the bank robbery fight, #4298). `QuestHero` times every step as a walk (the viewer asks `StepGait()`), and the step of #4142 covers a companion with a life record only (the one point of damage `AddCompanion`
  gives it), not an undamaged one.
- **Clock and session.** A synthetic clock profile and an invented half-elf hero; frames are 50 ms of host time with the frame step's clocks.
