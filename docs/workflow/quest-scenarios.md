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

- `QuestWorld`: loads the shown map with the viewer's load operation (`AreaLoadOperation`), builds the hosts the viewer builds over it (the wiring between them is the shared `WorldAssembly`) (inventory, combat, script use, conversation, AI) and the frame driver
  (`AreaFrameDriver` with the AI frame participant and the goal-step router). `AddCompanion` joins a follower of another window of the main map (Virgil), `Arrive` runs the followers' new-sector scripts.
- **Companion bodies (ARC-SCRIPT-4298, ARC-SCRIPT-4328, slice 3c).** The followers' bodies are the shared `AreaCompanionBodies` (Arcanum.World): the group built over the session (`Bind`: the templates, each carried
  companion's list attached, the callbacks of the group read the narrow `ICompanionBodiesLive`), the visitors' bodies read from their home data (`VisitorsHere`, `Included`) and the drive of the group with its loyalty pass (`Drive`, over
  `AreaCompanionFrame`). The viewer's live side is `TerrainViewerApp.CompanionLive` (the AI host, object targets, doors, inventory host), the kit's `QuestWorld.CompanionLive` (`QuestWorldCompanions.cs`: neutral answers).
  The kit admits each companion to the conversation host and builds the AI host again when the set of companions changes (Doc joining), as the viewer's `AreaAiHostNow` does. The AI host's follower adapter (`AreaAiFollowers`) and the
  doors a walker's steps cross (`AreaPortalSteps`) are shared too. `QuestWorld` also wires the portals and the door host, the hero's tile scripts and the script hooks a fight needs (`QuestWorldHooks.cs`).
- Heartbeat talk (ARC-SCRIPT-4299): the AI host's heartbeat runs the NPC's script (`QuestWorld.AiHeartbeat`); a talk it asks for waits as the viewer's `_heartbeatDialog` and opens as a scripted start
  (`QuestDialogLive.RequestScripted`, the viewer's `BeginScriptedConversation`) after the frame. A dialog end binds the companion group again and the AI host follows with the next frame (`QuestWorld.CompanionsChanged`,
  as the viewer's `FinishConversation` and `AreaAiHostNow`). `UseRules(RuleMode)` switches the session's rule mode, `PlaceNpc` stands an NPC on a cell (set-ups).
- `QuestHeroLive` (the kit's live side of the shared hero adapter `HeroAdapter`, see below) and `QuestDialogLive` (the kit's live side of the shared dialog flow `AreaDialogFlow`, see below: a conversation held without a window).
- Heartbeat watch, quest set-up and save and load (ARC-SCRIPT-4294, `QuestWorldSave.cs`): `WatchHeartbeat(script)` logs each run of a heartbeat script as a `heartbeat-run` event (only watched scripts: a heartbeat runs every
  few frames) and names its NPC by the script; `ProbeDestroyed` and `ProbeAiTick` record whether the session holds the NPC destroyed and whether it still holds its AI tick; `QuestActions.SetQuest` writes a quest state through the session
  (a set-up). `QuestWorld.SaveAndLoad()` goes through the **real** quick save and quick load of the session (`AreaQuickSave.Save` / `Load`: snapshot codec and `GameSessionOwner.Restore`, in a temporary folder) and returns a new world built over
  the loaded session at the hero's saved cell (`QuestWorld.Open(..., loaded:)`); the old world is not used again.
- `QuestActions`: what the hero does, each through the viewer's request path: `TalkTo` is an `ObjectClickRequest` and `WalkTo` a `WalkRequest` applied by `HeroRequestHost`, which starts the goal runs of
  `AreaHeroRunsHost` (the hero walks to the speaker on the table and the talk goal asks for the dialog); `Converse` chooses replies by response id as the dialog panel does; `Wait`/`WaitUntil` spend host frames
  of 50 ms. `Place` is the one set-up action (the viewer smokes' `AreaSmokePlace`): it stands the hero where the chain needs it.
- `QuestRunner`: steps (`QuestStep`: an action and the events it must leave, in order) compared by `QuestRunner.Compare`. A kind written `!kind` must not appear in the step. A step that meets a defect on
  main carries `KnownDefect` (the issue number) and must then still differ; a step that starts to match fails until the marker is removed.
- Shared with the viewer, not copied: the talk request's decision what to show (`AreaTalkPresentation`, ARC-SCRIPT-4143: a script that skips default opens no window), the line ids of floats
  (`AreaScriptFloat.Script`/`Line`), the can-speak test of the talk start (`AreaCanSpeak`, ARC-SCRIPT-4308: `AreaDialogFlow` passes it as the start's and the greeting's refusal for both, so a follower stuck in a
  combat focus refuses the talk silently here too; ARC-SCRIPT-4327 brought the viewer's other start refusals into the kit: the hero's death, a second open dialog and the combat-mode leave, answered by `QuestDialogLive`: a kit hero is never down and has no combat mode), the door steps and follower adapter of the frame (`AreaPortalSteps`, `AreaAiFollowers`, `AreaCompanionFrame`; unit tests in `AreaLiftedPartsTests`), and every rule of the hosts above.

## Shrouded Hills (`QuestScenarioShroudedHillsRealDataTests`)

| Step | Defect it was built from | Events (ids) |
| --- | --- | --- |
| Entering the town with Virgil | #4142 (his first-visit line was dropped by the combat host's life-fact lookup, fixed with #4145) | `new-sector` of script 1324 (his script 1568, no teleport), then `said 1324` line 1324:380 |
| A heartbeat talk on the way to Doc | ARC-SCRIPT-4299, ledger TG6: another NPC's heartbeat (script 1329) calls its dialog once the hero is near; the click's walk goes on | `heartbeat-talk 1329` line 1329:4, `dialog-open 1329`, replies 2, 14, 18, 39 |
| Walking to Doc Roberts and talking | the talk request path | `dialog-open 1280` |
| First talk to the agreement, the hero standing on the only way out of the house | #4144 | replies 2, 53, 58, 64, 79, 91, 98, 113; the talk resumes script 1280 at lines 32 and 30 |
| Doc leaves the house at once | #4144 (script walks plan past living critters as the original, SW1/DW3 in the scripts ledger) | `at 1280` beyond 4 cells of his house cell within 300 frames |
| A second talk while he walks | #4143 | `said 1280` line 1280:193, `dialog-none ScriptEnded`, no `dialog-open` |
| Doc reaches the bank front | ARC-SCRIPT-4293: the tile script 1654 on his house-exit tiles (run for an NPC that steps on it, ledger TR3) walks him to the front and writes both standpoints there | `at 1280` within 1 cell of (90240, 84183) within 900 frames |
| The hero talks to him there | the robbery talk opens only when Doc stands within one tile of the front (script 1280 line 6) | `dialog-open 1280`, no `said 1280` |
| The robbery talk, script 1280 lines 16-21 | ledger DOC1 | replies 153 and 266, the talk resumes at lines 16 and 21; quest 1060 Accepted; Doc follows the hero (`leader 1280 pc`) |
| The robbery fight (ARC-SCRIPT-4298) | #4145, ledger VR1-VR5, DOC1: the hero passes the bank's doors and steps on the tile of script 1303 (flag 2124: the robbery has begun, before script 1301's timer botches the quest); the three robbers (heartbeat 1310, dying script 1323) come | `tile-script pc 90248,84177`, `danger-hook 1324` (enter combat; since ARC-SCRIPT-4325 the hero's steps meet the AI movers, the companions and the removed objects as the viewer's do, and only this first hook comes: before it, a second and a third one came between the robbers' deaths; the place of those follows the combat timing, which the hero's blocked steps shift), `first-hit 1324 robber` (Virgil's AI tick runs and he attacks a robber), three `dying robber 1323`, `flag 2108 set` |
| Doc's heartbeat opens the payment talk | ARC-SCRIPT-4299, ledger DOC2: the flag set, his heartbeat (script 1759) disbands him and asks for the talk (script 1280 line 2, node 186) | `heartbeat-talk 1280` line 1280:2, `dialog-open 1280` |
| The payment talk and the walk to the clinic | ledger DOC2, DOC3: the talk's end resumes line 22 and its walk (a disbanded companion body takes it) | replies 187 and 192, `script-walk 1280` to 90218,84155 started, `leader 1280 none` |
| Steamwoven: Doc walks home | #4165, DOC6: Doc is stood where the owner's save had him, 32 tiles in x and 24 in y from the clinic (90250,84179), and the far walk goes along the long-route corridor | `at 1280` within 1 of 90218,84155 |
| Original: Doc stays | DOC4 (`FarNpcWalkDoesNotStart`): the same, after `UseRules(Original)` (second test, rules taken from the payment talk on): the search refuses the axis offset of 32 | `at 1280` beyond 31 of 90218,84155 |
| Original: the sector is dropped and loaded again (ARC-SCRIPT-4310) | DOC5, RL8, RL17: the hero's view pans away (`PanView`, ten views four sectors apart, more than the cache's 16 slots) and Doc's sector is dropped; after more than 3,000 ms the view returns, the sector loads and folds with the wake-up marker, and Doc's first tick runs the forced standpoint step of a disbanded companion body, which relocates him to the clinic tile | `sector 1410,1315` loaded, dropped, loaded; `fold 1410,1315` marked; `at 1280` within 1 of 90218,84155 |
| The edge of the far-walk rule (ARC-SCRIPT-4310) | DOC4, DOC6: Doc put one tile nearer (31 in x) and a script's walk (`WalkNpc`) to the clinic tile: both modes plan it. Steamwoven arrives; Original's walk is one planned run that ends part way, so the step checks that Doc left his cell (within 30 of the tile) | `at 1280` within 1 (Steamwoven) or within 30 (Original) of 90218,84155 |
| After the fight | #4145: Virgil follows the hero and a talk click on him opens his dialog; the talk asks the can-speak test, so with the #4145 fix reverted (its AreaCombat.cs hunk reversed locally) the step fails with no event (ARC-SCRIPT-4308) | `dialog-open 1324` |

Not in this slice: the halfling of #4146 (scripts 2749 and 1338 are the scenario below) and the herbalist's dialog 1040 (#4187, also below).
The Doc Roberts steps before the robbery used to end at his post (90218, 84155), which is where script 1342 sends him after the first talk; without the NPC tile scripts the kit never ran script 1654, which is
what moves him on to the bank front in the viewer (the owner's play of 2026-12-05 had the hero talk to him there).

## The herbalist's talk (`QuestScenarioHerbalistRealDataTests`, ARC-SCRIPT-4300)

The talk of owner reports 2026-12-06 19-31-08, 19-45-55 and 19-47-40 (#4187), on the same shown map and the same kit as the chain above, four worlds (one per way of handing over the items). The hero starts where the chain does, 22 cells
south of him, and walks to him through the shop's doors (`door-open` runs of the portals) by the talk click; the replies are the real path of the dialog, not a set-up of the quest state.

| Step | What it covers | Events (ids) |
| --- | --- | --- |
| The click on him | the hero walks through the shop's door and stands beside him (one cell); the talk opens | `dialog-open 1040`, `hero-beside 1040 within 1` |
| The first talk | the replies that accept quest 1037: the hub's replies 2, 17, 33, 105 (set lf10), 205 and 354 (node 357 sets lf13), exit 358 (lf18, quest accepted); the low-intelligence hero's replies 6, 408, 419, 425, 441, 446, 453 | replies, `dialog-end 1040`, `quest 1037 Accepted` |
| Set-up: the quest items | Bessie's shoe (name 5606) and the camera (name 5607) come from other quests the kit does not reach: they are created for the hero (`QuestActions.GiveItem`, as `AreaDialogShopStockRealDataTests` does) | `item-given` |
| The second talk and the hand-over | the hub reply 37 (camera, line 8), 38 (shoe, line 16), 39 and node 374's reply 375 (both, camera first, line 8) and, for the low-intelligence hero, reply 422 (both at once, line 24): the hero hands the item over, the script resumes, `TransferNamedItem` moves it from him into his shop container, the follow-up node opens and the quest completes | `resumed 1040 line 8\|16\|24 Started`, `dialog-open 1040`, no `refused` (a refusal shows its reason: script, line, command, as the log and the bug report do, #4217), the item `stock` and the other one still with the hero, `quest 1037 Completed`, the exit's resume (line 15 or 23) |

## The halfling's heartbeat (`QuestScenarioHalflingRealDataTests`, ARC-SCRIPT-4294)

The owner's play check of 2026-12-05 (#4146): an NPC whose heartbeat destroys it kept running that heartbeat, 746 asks of script 2749 and 288 of script 1338 in one session. The NPC with heartbeat 2749 (and dying script 2072) is a placed halfling of the
shown town window at 90239,84192, whose dialog is script 1278 and whose quest is 1059. The heartbeat's line 0 asks whether quest 1059 is Botched; if so line 1 destroys the NPC. Same shown map and kit as above, one world, then one world built over
the saved and loaded session.

| Step | What it covers | Events (ids) |
| --- | --- | --- |
| The hero walks beside him, talks and accepts quest 1059 | the walk request (the click's own walk does not reach him in the kit, see the drift list) and the replies 2, 31, 48, 52, 58, 61, 73 (the quest is mentioned), 86 (accepted), 91 | `dialog-open 1278`, the replies, `dialog-end 1278`, `quest 1059 Accepted`, `destroyed 2749 no` |
| Set-up: the quest is botched, his own heartbeat destroys him | `QuestActions.SetQuest` writes Botched through the session; the next tick runs the heartbeat once, it destroys him, the destroy takes his AI tick | `quest-set 1059 Botched`, `heartbeat-run 2749`, `destroyed 2749 yes`, `ai-tick 2749 none` |
| No heartbeat again in the same run | 1200 frames (60 s of host time) | no `heartbeat-run 2749`, `destroyed 2749 yes`, `ai-tick 2749 none` |
| After a save and a load | `SaveAndLoad()`: still destroyed; the new world's AI host is built (it schedules a tick for him, which is dropped when due) and runs 1200 frames | `destroyed 2749 yes`, no `heartbeat-run 2749` |

The set-up and why: the quest is botched by a call, not by the script that botches it. The only script that writes Botched for quest 1059 is his dying script 2072, so he would be dead, and a dead NPC has no heartbeat (the near test of the AI tick,
0x4AD420, asks that it is alive), so the destroy of the owner's log cannot come from a dead one; how the owner's run botched the quest with him alive is not known (the log has no line for it). The step covers what #4146 fixed: the destroy by the NPC's own heartbeat,
its AI tick and the dropped due tick, in the same run and after a load. Script 1338 is the second block below.

Reverted locally (never committed): the #4146 fix is reverted in `GameSessionAi.cs` (`EndAiTicksOfDestroyed` removes no tick) and the due-event drop of the destroyed object (`GameSessionOwner.cs`, ARC-SCRIPT-4154, which would drop the stale tick too) is off.
Then the step "his own heartbeat destroys him" fails on `ai-tick 2749 pending` (the destroyed NPC keeps its tick), and the two steps after it fail with a `heartbeat-run 2749` on every tick (60 s of frames in the run, again after the load).

Reverted locally (never committed): PR #4222 (`TransferNamedItem`, `GameSessionScriptItems.cs`): all four hand-over steps fail with `refused 1040 ... transfer item between ... neither the hero, is not modelled`, `resumed ... ScriptEffectsRejected`, the item still with him and the
quest `Accepted`; the steps before them pass.

### The NPC with heartbeat 1338 (ARC-SCRIPT-4312)

Where it stands (AC1, read from the owner's report 2026-12-05 21-12-57 and the installed data): script 1338 is **not attached in the map data**. The NPC is a placed NPC of the shown Shrouded Hills window (mobile object, prototype 17190, the
window's cell around 90219,84164) whose **first heartbeat is script 1330** (point 19) and whose dialog is script 1329, the greeting that opens on the way to Doc Roberts (step "a heartbeat talk on the way to Doc" above). The heartbeat 1330 calls the
dialog 1329 (line 4 of 1329) once the hero is near, and its line 11 changes the NPC's own script to 1338 (action 6, "change this script"); the session then holds the attachment as the object field `scr19.script` = 1338, which is why the earlier scans of the map data
found none. Script 1338 reads the scroll distance to the player in its first lines and destroys the NPC (line 6, action 68) when the hero is far. The log of the owner's play shows the destroy at 17:11:07, the hero walking at 90238,84176 and the NPC (its saved place) at
90219,84164, 7 s after the heartbeat talk's fidget. (The earlier instance scan of #4294 looked for an attachment of 1338; the scenario finds the NPC by its first script, `WatchHeartbeat(1338, startsAs: 1330)`.)

| Step | What it covers | Events (ids) |
| --- | --- | --- |
| The hero walks towards Doc, the NPC asks for its greeting | the click on Doc walks past the NPC; its heartbeat 1330 asks for the talk 1329:4, the replies 2, 14, 18, 39 end it, and the heartbeat is now 1338 | `heartbeat-talk 1338` 1329:4, `dialog-open 1329`, the replies, `dialog-end 1329`, `destroyed 1338 no` |
| The hero walks away, the heartbeat destroys the NPC | `WalkTo` the bank side (90238,84176, where the owner was); the heartbeat 1338 runs on its ticks (the kit's runs: about 40) until the hero is far, then destroys it; the destroy takes its AI tick | `destroyed 1338 yes`, `ai-tick 1338 none` |
| No heartbeat again in the same run | 1200 frames | no `heartbeat-run 1338`, `destroyed 1338 yes`, `ai-tick 1338 none` |
| After a save and a load | `SaveAndLoad()`, the new world's AI host runs 1200 frames | `destroyed 1338 yes`, no `heartbeat-run 1338` |

Set-up: none. The NPC is reached as the game does (the chain's own talk click and a walk away); the heartbeat changes itself, and the destroy needs only the hero's distance. `WatchHeartbeat(script, startsAs)` (the kit, `QuestWorldSave.cs`) names an NPC whose heartbeat
changes during the run by the script it starts with, and the watched script is the one logged.

Reverted locally (never committed): the same revert as for 2749 (`EndAiTicksOfDestroyed` removes no tick, and the due-event drop of a destroyed object in `GameSessionOwner.cs` is off): the destroy step fails on `ai-tick 1338 pending`, the step after it and
the step after the load fail with a `heartbeat-run 1338` on every tick (190 runs before the load, 147 after it).

Each fix was reverted locally, one at a time, and the scenario failed on exactly its step: #4142 by reversing the `AreaCombat.Facts(entity)` change of PR #4152 (ARC-SCRIPT-4298: with it reversed the robbery fight step fails too, Virgil never hits a robber: his AI tick is dropped), #4143 by making `AreaTalkPresentation`
show a window for `ScriptEnded`, #4144 by dropping the `ScriptWalk` flag of the script walk and the Steamwoven fall back of `MayPassWithoutWayAround` (the step "Doc leaves the house at once" fails: he stands still).
The reverts are never committed. ARC-SCRIPT-4299: the Steamwoven walk step fails with the long-walk rule of PR #4235 reversed (`FarNpcWalkDoesNotStart` read as always set: Doc ends at 90250,84179, where he was stood), and the payment step
fails with the disbanded body's script walk reversed (DOC3: `ScriptWalk` answers "a follower walks by the party's drive"). ARC-SCRIPT-4310: with `AreaAiHost.RunStandpoints` made empty (no forced standpoint step) the reload step fails with Doc standing at 90250,84179 after his sector folded.

## Where the headless twin can drift from the viewer

**Shared assembly (ARC-SCRIPT-4292, slice 1, epic #4147).** The wiring of the world hosts that the kit used to copy is now written once in `Arcanum.World` (`WorldAssembly`, `AreaFrameDriver` moved there from the viewer's Core)
and both the viewer and `QuestWorld` call it: the combat host over the inventory, the two links of the shown map's use host (the talk's `QueryHost`, the inventory's `ShownScripts`), the portals and the door host with the AI-host
hooks (`Doors`) and the hero's passages, the AI host's NPC roster (`AiRoster`), its death notice (`BindKillNotice`), a script's kill (`KillByScript`, `CanKillByScript`, with the companion-or-map combat read `ScriptNpcBuild`) and the
script world's AI-forwarding hooks (`ScriptAi`: walk, animation, reaction, sight, hearing, standard reaction). **Twins gone:** the kit's copies of those eight pieces (its own door host wiring, roster loop, kill lambdas, AI hooks, kill notice
and links); the kit's kill read now asks for a companion by identity as the viewer's does. **Tile-script passes (ARC-SCRIPT-4322, slice 3a):** the hero's map entry pass (`MapEntryPass`: the jump point, the tile's script, the sector's script, the followers' new-sector scripts), the NPC notices (`NpcTileScripts`, a carried companion named by its home map) and a following companion's tile scripts (`CompanionTileScripts`) are written once in `Arcanum.World`; the viewer's live side is `ViewerTileScriptLive` (`TerrainViewerTileScripts.cs`), the kit's `KitTileScripts` (it enters the hero's tiles as tile-script-only entries and notes what ran, with no printed line, scripted conversation or transfer of its own). `QuestWorld`'s three entry passes are one call each into them. What the kit's live side still lacks of the viewer's: the refusal log, the award of experience (`Awarded`), the scripted conversation a run asks for, the arrival notices of a map open and the printed lines. Arrival notices of the viewer now pass the 256 cap of `NpcTileScripts` too. **Dialog flow (ARC-SCRIPT-4327, slice 3b):** `QuestTalk` is deleted; the start of a talk request (`BeginConversation`, with the talk goal's point 9 before the refusals and the dead-NPC talk), what it presents (`PresentTalkStart`), a scripted start, the heartbeat's talk and the finish with the script resume and the companion rebind (`FinishConversation`) are one class in `Arcanum.World`, `AreaDialogFlow`, over the narrow `IDialogFlowLive` (the windows, the voice, the bubbles, the window ends of a barter, schematic, map, sheet and item service, the live reads). The viewer's live side is `ViewerDialogLive` (`TerrainViewerDialogLive.cs`), the kit's `QuestDialogLive`. The kit now has the refusals it did not model: the second dialog (a talk asked while one is open runs the can-speak interrupt and nothing else, as the viewer's) and the hero-down and combat-leave tests (always free in the kit), and the dead-NPC talk of a talk goal. **Twins that remain** (each a slice of the same refactor, issues under #4147): the companion bodies (`QuestCompanions`), the script hooks of `QuestWorldHooks.cs`, and the composition that is not wiring (the load and the lifecycle of the AI host build
and its scene, `StartAi`/`BuildAi`). **Hero adapter (ARC-SCRIPT-4321, slice 2):** `QuestHero` is deleted; the hero's request port and its runs' port are one class in `Arcanum.World`, `HeroAdapter` (`IHeroActions` and `IAreaHeroRunsViewer`: the feet, the starts of the hero's goals, the facing turn, the approach cell picking `ApproachCell`), over the narrow `IHeroLive` (the session, the route and the grid actor, the settings, the hero's state, the cancels of the viewer's own approaches) and `IHeroPorts` (the attack, cast, target, door and body-state ports only a live side knows). The viewer's live side is `ViewerHeroLive`/`ViewerHeroPorts` (`TerrainViewerHeroRequests.cs`, `TerrainViewerHeroRuns.cs`), the kit's `QuestHeroLive`. The drift list below still applies to the rest.

The hero's feet, requests and turn are shared (`HeroAdapter`); what a live side supplies differs, and a change to either live side (`ViewerHeroLive`/`ViewerHeroPorts`, `QuestHeroLive`) must be checked against the other. The places:

- **Feet.** The route follower, its steps given by the table, the plan, the step block and the facing turn are the shared adapter's. What stays different is the frame around them: the viewer's world frame (`AdvanceWorldGrid`) runs about twenty `Process*` passes (attack, spells, doors, round, knock-down ...) around the route drive; `QuestHeroLive.Frame` runs only the route
  drive and writes the hero's location. The hero's occupancy overlay of moving NPCs, the companions, the removed and the switched-on objects is the shared `AreaPcOverlay` of Arcanum.World (ARC-SCRIPT-4325: the grid actor's `AreaOccupancy` and the route source's death state read it in the kit as in the viewer; the live sides supply the hosts through `IPcOccupancyLive`); the gait is always a walk (the viewer asks `StepGait()`).
- **Facts and click facts.** `Facts()` is the shared adapter's; the kit's live side answers for a hero that is always active, out of combat mode (rounds still gate it as in the viewer: the area mode is on), with no spell goal, no stick and no attack; the viewer reads doors, attack, spells and the settings. `ClickFacts()` is the live side's (the kit knows speakers only). `Options()` has always-run off.
- **Targets.** `ObjectTarget` knows speakers only in the kit (the viewer also doors, inventory targets, pick pocket victims and item aims); the approach cell is picked by the shared `HeroAdapter.ApproachCell`, as the viewer picks it for any object.
- **World wiring.** `AreaScriptWorld` has the delegates a scenario needs (hero cell, critter cell, script walk, map area, companions); the viewer wires about fifty. The AI scene has the NPCs, the hero cell,
  the companions and the table only. A follower added by `AddCompanion` gets one point of damage so that it has a life record (as the #4142 test did).
- **Companion bodies (drift left after ARC-SCRIPT-4328).** The kit has no led map NPCs (Dominate Will, `LedMapNpcTemplates`) and no created critters (their templates are the viewer's), no frame adoption or portraits, no record of the group
  at a map change, no missed-level steps; its live side answers no trap spotting for a follower (the destroyed objects, the dead critters and the AI movers come from the shared overlay, ARC-SCRIPT-4325). `QuestHeroLive` times every step as a walk (the viewer asks `StepGait()`), and the step of #4142 covers a companion with a life record only (the one
  point of damage `AddCompanion` gives it), not an undamaged one. `AddCompanion` records the follower's placement beside the hero, as `RecordAreaCompanions` would. The #4144 step still places the hero on the way out, not a companion.
- **Doors.** The kit's door host has no sounds, no trap meeting (`AreaTrapsNow`), no turn-based action points (`HeroUse` always allows), no lockpick or hero click (`TryAreaPortalUse`: a closed door opens by the step that
  crosses it, `AreaPortalSteps.OpenCrossed`); the use script runs without the awards, printed lines, hero teleport or scripted conversation of `DoorUseScriptStops`.
- **Script hooks.** `QuestWorldHooks.cs` calls the use-script host as `AiHeartbeat`, `AiCombatScript`, `DyingGoesOn` and `RunDangerHook` do (`TerrainViewerAi.cs`), without their refusal logs, the heartbeat conversation,
  the awards, printed lines and creations of a run, and the dying script's kill notice cast name (`ScriptCodeOfCast`). The script world has a script's attack, animation, reaction, sight and hearing and kill wired to the AI host
  and the session; the other delegates of `AreaScriptWorld` the viewer wires (about fifty in all) are not wired, so a script action that needs one is not applied (the run's refusal names it).
- **The fight.** The hero does not fight in the kit (no attack request, no spell): it only walks and is hit, so its session hero is sturdy (`QuestSession`: strength, constitution and dexterity 16). The fight step compares the
  first hit of each pair (`first-hit`), the dying scripts and the flag, not the blows, whose number depends on dice and timing.
- **Heartbeat talk (ARC-SCRIPT-4299, ARC-SCRIPT-4327).** The pending talk and its opening are the shared flow's (`AreaDialogFlow.OpenHeartbeatConversation`: the shown-map, open-conversation, panel and combat-gate tests); the kit's live side answers no panel and no held combat mode. The viewer logs the refusals and the kit's `QuestWorld.AiHeartbeat` only queues a talk while no conversation is open (the viewer's enqueue logs once per NPC).
- **Dialog end and the group (ARC-SCRIPT-4299).** `QuestWorld.CompanionsChanged` follows `FinishConversation` (`RecordAreaCompanions("dialog")`, `BindAreaCompanions`) for the group only; the AI host is built again on the next frame, where the
  viewer builds it on its next use. The group is no longer bound every frame (driving the group does not bind; `StartAi` and `AddCompanion` bind it and leave the AI host as it is), so a companion added after the AI host was built is not run by it until a dialog ends. It does not test `PartyWired` or call the group's `Refresh`. The other places the viewer binds the group again (map entry, a destroyed companion, a led map NPC, a created critter) are not run.
- **Set-ups of the payment steps.** The kit's follower has had his opening talk before the chain (`AddCompanion` runs his heartbeat once and drops its talk, ledger TG6); the hero's session has no gold and the payment talk takes none (reply 187's action
  is an item hand-over, `in -n`, that needs the item script host: `AreaInventoryHost` gets the script content and `ShownScripts` here as the viewer gives them); the AI host gets the NPC sheet of the viewer (`AreaFollowerSheet`) because a hurt
  Doc heals himself (a heal needs the sheet; without it the failed attempt repeats and the script walk never runs). Doc is stood on the cell of the owner's save (90250,84179: 32 in x and 24 in y from the clinic, read from its log; the save is not read by the kit) by `PlaceNpc` while the talk is open.
- **The herbalist (ARC-SCRIPT-4300).** Nothing new was lifted: the click, the door crossing and the talk are the paths above. The kit adds `QuestWorld.Open(..., intelligence)` (the hero's intelligence picks the dialog's reply set), the `refused` event
  (the shared refusal record's entries while a world is open, which clears the record at the open), the set-up `QuestActions.GiveItem` (the viewer's items come from other quests and shops) and `ShopContainer` (the container within ten cells of the NPC that lists wares, as the opt-in shop
  test finds it). The hero talks from the cell the kit's approach picks for a speaker (as the viewer's), and a barter or another window the dialog's replies could open is not opened (the viewer's window ends, `ViewerDialogLive.WindowEnd`, are not in the kit's `QuestDialogLive`).
- **Save and load (ARC-SCRIPT-4294).** `QuestWorld.SaveAndLoad` writes and reads the session with the viewer's own `AreaQuickSave` (the codec and the restore are not copied), but what the viewer does around a load is a twin here: it keeps its hosts and
  rebinds them to the loaded session (`AdoptLoadedSession`, `ReplaceAreaSession`: the inventory attach, the dialog host's `Rebind`, a new use-script host, the AI host built on its next frame), while the kit opens a **whole new world** (new hosts, a new
  frame driver, a new log) over the loaded session at the hero's saved cell and builds the AI host when the scenario asks (`StartAi`). Host state the viewer would carry across the load (a pending heartbeat talk, the hover and overlay hosts) is not
  carried; a save is refused as the session refuses it (held work settles first, as `SettleScriptWorkForSave` does for the AI host's queues only: no pick-pocket, lockpick or item-use pending, no bar lights, no hero's cast). The load takes the map's
  rows again from the game folder; the other maps' carried records are not part of it. The AI scene has no `Removed`/`IsRemoved` set (the viewer's `AreaRemovedObjects`), so the new host schedules a tick even for a destroyed NPC; the session drops it
  when due (the #4155 guard), which is what the step after the load covers.
- **The halfling's walk (ARC-SCRIPT-4294).** The click on him (`TalkTo(1278)`) leaves the hero at 90235,84178 with no talk opened in 1200 frames; the plain walk (`WalkTo`) to the cell beside him arrives one cell short of the one named (90239,84189 for 90239,84190).
  Still open after ARC-SCRIPT-4325: with the hero's occupancy overlay wired the click on him still opens no talk, so the overlay was not the cause; the viewer's own click was not tried, so whether it is a kit-only gap (the kit picks the approach cell as for a speaker) is not known; the scenario walks to the cell beside him and clicks from there.
- **Original mode.** The world is built with Steamwoven rules; the Original test switches the session's rules after the Steamwoven-only steps (the walk out of the house, SW1/DW3). The sector reload of the original (DOC5) is run (ARC-SCRIPT-4310): the world opens the shown map's residency and sector cache as the viewer's AI host build does (`UseResidency`, before `StartAi`; `AreaResidency.Open`) and each frame touches the hero's view square (`AreaResidency.TouchView`, the call the viewer's per-frame touch also makes). With the cache (both rule modes) the robbery fight's kill order differs by one danger hook (the robbers die one after the other: the NPCs' first ticks of the arrival fold shift the frames). Drift: the kit's hero cannot walk across the map in a scenario, so `PanView` touches the view square of a far cell instead of the hero's (the hero stays where he is for the AI host's distance gate); the chart of loaded sectors the viewer builds from the cache is not built.
- **Clock and session.** A synthetic clock profile and an invented half-elf hero; frames are 50 ms of host time with the frame step's clocks.
