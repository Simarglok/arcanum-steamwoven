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
- `QuestCompanions` (ARC-SCRIPT-4298): the followers' bodies. It binds the group of the shown map (`AreaCompanionGroup`: the map's own companion speakers, the visitors' bodies read from their home data through
  `AreaHomeDirectory`), admits each to the conversation host and drives it every frame after the hero. A changed set of companions (Doc joining) builds the AI host again, as the viewer's `AreaAiHostNow` does. The
  drive of the group (`AreaCompanionFrame.Drive`), its loyalty pass (`AreaCompanionFrame.Loyalty`), the AI host's follower adapter (`AreaAiFollowers`) and the doors a walker's steps cross
  (`AreaPortalSteps`: the hero's walk and a follower's step) are **shared with the viewer**, lifted out of it into Arcanum.World by ARC-SCRIPT-4298 (the viewer calls them too; its smoke stages cover them).
  `QuestWorld` also wires the portals and the door host, the hero's tile scripts and the script hooks a fight needs (`QuestWorldHooks.cs`).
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
| The robbery fight (ARC-SCRIPT-4298) | #4145, ledger VR1-VR5, DOC1: the hero passes the bank's doors and steps on the tile of script 1303 (flag 2124: the robbery has begun, before script 1301's timer botches the quest); the three robbers (heartbeat 1310, dying script 1323) come | `tile-script pc 90248,84177`, `danger-hook 1324` (enter combat), `first-hit 1324 robber` (Virgil's AI tick runs and he attacks a robber), three `dying robber 1323`, `flag 2108 set` |
| After the fight | #4145: Virgil follows the hero and a talk click on him opens his dialog | `dialog-open 1324` |

Not in this slice (follow-ups under #4147): the heartbeat talk and Doc's
walk home in both rule modes (#4165, [#4299](https://github.com/Simarglok/arcanum-steamwoven/issues/4299)), the herbalist's dialog 1040 (#4187, [#4300](https://github.com/Simarglok/arcanum-steamwoven/issues/4300)) and the halfling #4146 (#4294).
The Doc Roberts steps before the robbery used to end at his post (90218, 84155), which is where script 1342 sends him after the first talk; without the NPC tile scripts the kit never ran script 1654, which is
what moves him on to the bank front in the viewer (the owner's play of 2026-12-05 had the hero talk to him there).

Each fix was reverted locally, one at a time, and the scenario failed on exactly its step: #4142 by reversing the `AreaCombat.Facts(entity)` change of PR #4152 (ARC-SCRIPT-4298: with it reversed the robbery fight step fails too, Virgil never hits a robber: his AI tick is dropped), #4143 by making `AreaTalkPresentation`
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
- **Companion bodies.** `QuestCompanions` follows `BindAreaCompanions` (`TerrainViewerCompanions.cs`) for the group's templates only: no led map NPCs (Dominate Will, `LedMapNpcTemplates`), no created critters, no
  frame adoption or portraits, no `AreaRemovedObjects` / `AreaCritterDeadNow` / `AiMoversOverlay` / `StepTrap` / `ProwlingTraining` callbacks of the group (a follower never meets a trap, a destroyed object or an AI mover on its
  way), no missed-level steps, no record of the group at a map change. The follower's tile scripts follow `RunCompanionTileScripts` without the scripted conversation and the traps. `QuestHero` times every step as a walk (the
  viewer asks `StepGait()`), and the step of #4142 covers a companion with a life record only (the one point of damage `AddCompanion` gives it), not an undamaged one. `AddCompanion` records the follower's placement beside the
  hero, as `RecordAreaCompanions` would. The #4144 step still places the hero on the way out, not a companion.
- **Doors.** The kit's door host has no sounds, no trap meeting (`AreaTrapsNow`), no turn-based action points (`HeroUse` always allows), no lockpick or hero click (`TryAreaPortalUse`: a closed door opens by the step that
  crosses it, `AreaPortalSteps.OpenCrossed`); the use script runs without the awards, printed lines, hero teleport or scripted conversation of `DoorUseScriptStops`.
- **Script hooks.** `QuestWorldHooks.cs` calls the use-script host as `AiHeartbeat`, `AiCombatScript`, `DyingGoesOn` and `RunDangerHook` do (`TerrainViewerAi.cs`), without their refusal logs, the heartbeat conversation,
  the awards, printed lines and creations of a run, and the dying script's kill notice cast name (`ScriptCodeOfCast`). The script world has a script's attack, animation, reaction, sight and hearing and kill wired to the AI host
  and the session; the other delegates of `AreaScriptWorld` the viewer wires (about fifty in all) are not wired, so a script action that needs one is not applied (the run's refusal names it).
- **Hero tile scripts.** `QuestWorld.RunHeroTileScripts` follows the viewer's map entry pass (`TerrainViewerAreaMapTransfer.cs`, `NoteMapEntries`) for tile scripts only: no jump point, no sector script, no follower new-sector run,
  no teleport the run may queue, no printed lines, no scripted conversation.
- **The fight.** The hero does not fight in the kit (no attack request, no spell): it only walks and is hit, so its session hero is sturdy (`QuestSession`: strength, constitution and dexterity 16). The fight step compares the
  first hit of each pair (`first-hit`), the dying scripts and the flag, not the blows, whose number depends on dice and timing.
- **Talk refusals.** `QuestTalk` has no can-speak test: a follower in a combat focus that the original refuses (the #4145 talk refusal) is not caught by the "Virgil can be talked to" step; the step covers that the companion is a
  speaker of the conversation host that the hero can walk to and talk to.
- **Clock and session.** A synthetic clock profile and an invented half-elf hero; frames are 50 ms of host time with the frame step's clocks.
