# Headless quest scenarios (ARC-SCRIPT-4149, epic #4147)

A scenario drives a quest chain on the player's installed data through the viewer's own hosts, without a window, over game time, and compares the key events with an expected list. The point is to catch
the trigger-timing and effect defects of the owner's play check of epic #3523 (#4142-#4146, #4165, #4187) before a human plays. Opt-in like the other real-data checks: `DAT_ROOT` = the installed game
folder; without it the test is inconclusive. Game text never enters git: expectations are ids (dialog script, line, response and cell numbers).

The inventory that sizes the epic's layers (quests, dialog files, scenes, main story chain, risk ranking) is [quest, dialog and scene inventory](../research/quest-dialog-scene-inventory.md) (ARC-RES-4342).
All scenarios run every day with `./arcanum smoke data-checks` ([the regular run](completability-checks.md#the-regular-run-arc-dev-5365), ARC-DEV-5365).
The checks generated from that data, without playing (quest states, the walk of every dialog response), are [completability checks](completability-checks.md) (ARC-SCRIPT-5362, ARC-SCRIPT-5363).

Run (the Shrouded Hills chain takes about 15 s plus the build):

```sh
DAT_ROOT=/Applications/Arcanum ./arcanum run --kind dotnet -- dotnet test tests/Arcanum.Presentation.Tests \
  --filter "FullyQualifiedName~QuestScenarioShroudedHillsRealDataTests" -v q --nologo --logger "console;verbosity=detailed"
```

## Parts (`src/Arcanum.Presentation/Scenario/`, Godot-free)

- `QuestWorld`: loads the shown map with the viewer's load operation (`AreaLoadOperation`), builds the hosts the viewer builds over it (the wiring between them is the shared `WorldAssembly`) (inventory, combat, script use, conversation, AI) and the frame driver
  (`AreaFrameDriver` with the AI frame participant and the goal-step router). `AddCompanion` joins a follower of another window of the main map (Virgil), `Arrive` runs the followers' new-sector scripts.
- **Companion bodies (ARC-SCRIPT-4298, ARC-SCRIPT-4328, slice 3c).** The followers' bodies are the shared `AreaCompanionBodies` (Arcanum.World): the group built over the session (`Bind`: the templates, each carried
  companion's list attached, the callbacks of the group read the narrow `ICompanionBodiesLive`), the visitors' bodies read from their home data (`VisitorsHere`, `Included`) and the drive of the group with its loyalty pass (`Drive`, over
  `AreaCompanionFrame`). The viewer's live side is `TerrainViewerApp.CompanionLive` (the AI host, object targets, doors, inventory host), the kit's `QuestWorld.CompanionLive` (`QuestWorldCompanions.cs`: neutral answers).
  The kit admits each companion to the conversation host and regroups the kept AI host when the set of companions changes (Doc joining), as the viewer's `AreaAiHostNow` does. The AI host's follower adapter (`AreaAiFollowers`) and the
  doors a walker's steps cross (`AreaPortalSteps`) are shared too. `QuestWorld` also wires the portals and the door host, the hero's tile scripts and the script hooks a fight needs (`QuestWorldHooks.cs`).
- Heartbeat talk (ARC-SCRIPT-4299): the AI host's heartbeat runs the NPC's script (`QuestWorld.AiHeartbeat`); a talk it asks for waits as the viewer's `_heartbeatDialog` and opens as a scripted start
  (`QuestDialogLive.RequestScripted`, the viewer's `BeginScriptedConversation`) after the frame. A dialog end binds the companion group again and the AI host follows with the next frame (`QuestWorld.CompanionsChanged`,
  as the viewer's `FinishConversation` and `AreaAiHostNow`). Outside a dialog the kit asks each frame, as the viewer does, which
  created critters are in the party (`AreaCompanionTemplate.CreatedPartyEntities`): one that joins, leaves, dies or is destroyed changes the group and the AI host in that frame (`QuestScenarioCreatedCompanionRealDataTests`, ARC-AI-6481). So do a map NPC
  without a dialog that the hero leads now (`AreaLedMapNpcBodies.Entities`: a Dominate Will cast, a script's join) and a companion that a script destroyed (`AreaCompanionGroup.HoldsDestroyed`;
  `QuestScenarioLedCompanionRealDataTests`, ARC-AI-6528); one that left and joins again does too, as the compared `AreaLedMapNpcBodies.Signature` holds each one's standing (ARC-AI-6676). A dialog NPC that joins or leaves outside a dialog does as well (`QuestScenarioSpokenFollowerRealDataTests`, ARC-AI-6761); while a dialog is open its join waits for the dialog's end, which builds the group. Both the kit and the viewer ask `AreaLedMapNpcBodies.Changed` each frame, which looks no further while the party did not change (`GameSessionOwner.PartyRevision`). A companion that died leaves the group in the next frame, lying where it died, and one the group left out as dead comes back when it is raised on the shown map, also while a dialog is open
  (`AreaCompanionBodies.DeathsChanged`, which the viewer asks too; ARC-AI-6675). `UseRules(RuleMode)` switches the session's rule mode, `PlaceNpc` stands an NPC on a cell (set-ups).
- `QuestHeroLive` (the kit's live side of the shared hero adapter `HeroAdapter`, see below) and `QuestDialogLive` (the kit's live side of the shared dialog flow `AreaDialogFlow`, see below: a conversation held without a window).
- Heartbeat watch, quest set-up and save and load (ARC-SCRIPT-4294, `QuestWorldSave.cs`): `WatchHeartbeat(script)` logs each run of a heartbeat script as a `heartbeat-run` event (only watched scripts: a heartbeat runs every
  few frames) and names its NPC by the script; `ProbeDestroyed` and `ProbeAiTick` record whether the session holds the NPC destroyed and whether it still holds its AI tick; `QuestActions.SetQuest` writes a quest state through the session
  (a set-up). `QuestWorld.SaveAndLoad()` goes through the **real** quick save and quick load of the session (`AreaQuickSave.Save` / `Load`: snapshot codec and `GameSessionOwner.Restore`, in a temporary folder) and keeps the world: it moves its
  hosts to the loaded session as the viewer's load does (ARC-SCRIPT-4351); the log, the frames and the watched heartbeats go on.
  How the kit loads: `QuestWorld.SaveAndLoad` writes and reads the session with the viewer's own `AreaQuickSave` (the codec and the restore are not copied) and **keeps the world** over the loaded session, as the viewer's
  load keeps its hosts: `WorldAssembly.ReplaceSession` (the viewer's `AdoptLoaded` refusals first, nothing changes on a refusal; the inventory attach and the dialog host's `Rebind`; then the world's own rebinding; then `ReleaseReplaced`, which drops
  the hooks set on the replaced session and disposes it, the end of the viewer's `ReplaceAreaSession` too; the replaced AI host is dropped without retiring, as the viewer drops it). The combat host reads the world's session at each use and keeps its caches by weak reference; the hosts that
  take the session in their constructors (the use-script host, the frame driver, the door host and the hero's passages, the hero's live side) are built over the loaded session again, as the viewer builds its use-script host, door host and frame
  driver afresh for a new session; the AI host is built on the next `StartAi` (the viewer's on its next frame), and the residency, the overlay, the followers' group, the pending tile-script passes, the heartbeat talks and the hits seen are
  forgotten with the replaced session. The hero stands at its saved cell. Host state the viewer would carry across the load (a pending heartbeat talk, the hover and overlay hosts) is not carried; a save is refused as the session refuses it (held work settles
  first, as `SettleScriptWorkForSave` does for the AI host's queues only: no pick-pocket, lockpick or item-use pending, no bar lights, no hero's cast). The map's rows, steps and chart are the ones the world opened with (the viewer's load of its own map keeps them too; a hero who left the opening window is not covered: the load does not reopen the map at the saved cell); the other maps' carried records are not part of it. The queued transfer and the refusal record are cleared at the load, the hero's time restarts at the world's frame count.
  A test (`A_load_keeps_the_world_and_leaves_no_host_holding_the_replaced_session`, opt-in) checks that the replaced session is collectable after the load and after the AI host's start (the viewer's smoke check RETIRED_GENERATION_ALIVE).

- `QuestActions`: what the hero does, each through the viewer's request path: `TalkTo` is an `ObjectClickRequest` and `WalkTo` a `WalkRequest` applied by `HeroRequestHost`, which starts the goal runs of
  `AreaHeroRunsHost` (the hero walks to the speaker on the table and the talk goal asks for the dialog); `Converse` chooses replies by response id as the dialog panel does; `Wait`/`WaitUntil` spend host frames
  of 50 ms. `Place` is the one set-up action (the viewer smokes' `AreaSmokePlace`): it stands the hero where the chain needs it.
- `QuestAfterDeath` (ARC-SCRIPT-6925): the dead, their spirits and their raise. `Slay(entity, killer)` (the hero, an NPC or nobody) and `SlayByScript` run the dying script; `CallSpirit` and `Raise` are the hero's own casts (56, 64) by the
  shared casting goal, tried from another cell without a line of fire and cast again when resisted, so no scenario hangs on that roll; `Ask` gives what a talk brings (`QuestHeard`: a window at a node, a line, a greeting, nothing). Set-ups: `MakeCaster(level)` (over a
  pre-made hero: `Open(..., premade: "human-male")`, then `UseSpells`), `SetFlag`, `SetVariable`, `RaiseStory`, `WakeUp` (the first heartbeat, which shows some people at a stage of the story), `IsOff`, `JoinWillingly`, `AgreeWith`, `FillParty`, `SendAway`.
  `NpcsAct = false` keeps the people near out of the scene; `Raise` lets them act until the raised one can speak.
- A scenario in which a body the map's data holds dead is raised and then has to act, or in which sectors load and unload, calls `UseResidency()` before `StartAi`. Without it the kit has no sector cache, and such a body
  gets no AI tick until a load; the client always has the cache, so that is no fault of the game (#6930).
- `QuestFightEnd` (ARC-SCRIPT-6926): `EndFight` kills the beasts and thugs near the hero first: a hit breaks a cast, and foes left standing kill the raised one again.
- The kit answers a script's `get stat` of an NPC and opens the talk an NPC's step on a tile starts, as the client does (ARC-SCRIPT-6926); the scenarios of the raised, the unheard and the refused are in
  [its ledger page](../research/ledger/ARC-SCRIPT-6926.md).
- `QuestRunner`: steps (`QuestStep`: an action and the events it must leave, in order) compared by `QuestRunner.Compare`. A kind written `!kind` must not appear in the step. A step that meets a defect on
  main carries `KnownDefect` (the issue number) and must then still differ; a step that starts to match fails until the marker is removed.
- Shared with the viewer, not copied: the talk request's decision what to show (`AreaTalkPresentation`, ARC-SCRIPT-4143: a script that skips default opens no window), the line ids of floats
  (`AreaScriptFloat.Script`/`Line`), the can-speak test of the talk start (`AreaCanSpeak`, ARC-SCRIPT-4308: `AreaDialogFlow` passes it as the start's and the greeting's refusal for both, so a follower stuck in a
  combat focus refuses the talk silently here too; ARC-SCRIPT-4327 brought the viewer's other start refusals into the kit: the hero's death, a second open dialog and the combat-mode leave, answered by `QuestDialogLive`: a kit hero is never down; blows put it into combat mode, where its walk goes round living critters as the viewer's does, ARC-GPAD-6705), the door steps and follower adapter of the frame (`AreaPortalSteps`, `AreaAiFollowers`, `AreaCompanionFrame`; unit tests in `AreaLiftedPartsTests`), and every rule of the hosts above.

**A scenario may not depend on the luck of the rolls (ARC-WORLD-5416).** All rules draw from one session generator, so a rule that rolls once more or walks another path changes every later fight, wander and hit.
Eight scenarios turned red in December 2026 with the game right:

| Change | Scenarios | Why the expectation was wrong |
| --- | --- | --- |
| ARC-AI-1444, the second wander try (WG3) | the three Shrouded Hills runs | luck: whether the robbers kill the kit's hero, who does not fight, and who strikes first |
| ARC-AI-4024, the 1 in 100 pickup roll | the AI cast pass, the hero's arrow, the barrel walk | luck: where the NPC walked between two compared casts, a target that leaves the arrow's line, cave critters that kill the hero |
| ARC-AI-1351, the step apart (TS9) | the follower's back off | a rule, not luck: a follower on its leader's tile starts a please-move run |
| ARC-WORLD-4162, a retargeted walk plans again | the route NPCs over a load | a rule, not luck: a saved walk goes on after the load and may end its step within the frames the test waited |

So a step that is about scripts keeps the hero whole in a fight and does not fix the order of blows, and a step that measures a route has no living enemies. In the AI cast pass both casters start from fixed cells; for the hero's cast the
NPC stands out of the area, because an area spell spares its own caster only. A tolerance names the one transition the rule allows (the next cell of the saved path), never a distance.
`QuestWorld.NpcsAct = false` holds the AI frame pass only: queued AI ticks and running goals go on. To check a new scenario, run it with several seeds (`Session.RestoreRandom(new(seed, 0))` before `StartAi`, not committed).

The Shrouded Hills chain keeps its seeds in the test (#6730): `The_Shrouded_Hills_chain_runs_with_any_rolls` runs it with seeds 0 to 15, and every one must pass with the check that Virgil strikes a robber. One seed alone:
`--filter "Name~seed 04"`. The two seeds that were red named defects of the game, not of the test:

| Seed | What happened | Cause |
| --- | --- | --- |
| 8 | Virgil struck nobody, because the robbery never began: Doc refused the first talk | #6739: a beast behind the wall of his house was after him, he answered it (`AttackImpossible`, a combat focus without end), and a combat focus refuses every talk ([ledger](../research/ledger/ARC-AI-6739.md)) |
| 4 | Virgil fought, and after the last robber's death a town guard (script 1934) attacked him: Virgil died, the guards and Doc went for the hero, the payment talk was refused | #6772: a townsman (script 1823) saw Virgil strike a robber, fled from him and surrendered to him; the guard, of one origin with the townsman, took the one he ran from as his foe (`ScanStep.AllyHelp`). In Steamwoven he no longer does ([ledger](../research/ledger/ARC-AI-6772.md) R6772-4). The original does so: `With_a_frightened_townsman_the_guards_of_the_original_turn_on_Virgil` keeps that side |

Seed 0 named no defect: since ARC-AI-7007 a robber knocks Virgil out in the fight with these rolls, and he still lay there when the last step talked to him. For a Virgil who is down the step now waits until he is up and follows again.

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
| The robbery fight (ARC-SCRIPT-4298) | #4145, ledger VR1-VR5, DOC1: the hero passes the bank's doors and steps on the tile of script 1303 (flag 2124: the robbery has begun, before script 1301's timer botches the quest); the three robbers (heartbeat 1310, dying script 1323) come | `tile-script pc 90248,84177`, `danger-hook 1324` (enter combat; since ARC-SCRIPT-4325 the hero's steps meet the AI movers, the companions and the removed objects as the viewer's do, and only this first hook comes: before it, a second and a third one came between the robbers' deaths; the place of those follows the combat timing; with the followers' own answers kept neutral and only the hero's overlay wired the same two hooks were missing, so the hero's side is the cause; the viewer's own run of the fight was not compared), three `dying robber 1323`, `flag 2108 set`; `first-hit 1324 robber` (Virgil's AI tick runs and he attacks a robber) at any place in the fight, the hero kept whole (ARC-WORLD-5416: both are luck of the rolls) |
| Doc's heartbeat opens the payment talk | ARC-SCRIPT-4299, ledger DOC2: the flag set, his heartbeat (script 1759) disbands him and asks for the talk (script 1280 line 2, node 186) | `heartbeat-talk 1280` line 1280:2, `dialog-open 1280` (since ARC-SCRIPT-6729 with a `dialog-waits 1280` between: he lets go of the last robber first) |
| Original: the payment talk is lost, a click opens it (ARC-SCRIPT-6729) | ledger R6729-2 to R6729-4, a separate run with the Original rules from the fight on | `heartbeat-talk 1280`, `dialog-none 1280 DialogStartRefused`; after the click the reply 187 is offered |
| The payment talk and the walk to the clinic | ledger DOC2, DOC3: the talk's end resumes line 22 and its walk (a disbanded companion body takes it) | replies 187 and 192, `script-walk 1280` to 90218,84155 started, `leader 1280 none` |
| Steamwoven: Doc reaches his day post (ARC-AI-4580) | The report's payment cell (90248,84179) in a separate run and the #4165 far-walk edge (90250,84179) in the full chain | Free body settled exactly at (90218,84155) within 1,200 frames, then a fresh `standpoint AtStandpoint` within 400 frames with both the AI and the body at that cell |
| Original: Doc stays | DOC4 (`FarNpcWalkDoesNotStart`): the same, after `UseRules(Original)` (second test, rules taken from the payment talk on): the search refuses the axis offset of 32 | `at 1280` beyond 31 of 90218,84155 |
| Original: the sector is dropped and loaded again (ARC-SCRIPT-4310) | DOC5, RL8, RL17: the hero's view pans away (`PanView`, ten views four sectors apart, more than the cache's 16 slots) and Doc's sector is dropped; after more than 3,000 ms the view returns, the sector loads and folds with the wake-up marker, and Doc's first tick runs the forced standpoint step of a disbanded companion body, which relocates him to the clinic tile | `sector 1410,1315` loaded, dropped, loaded; `fold 1410,1315` marked; `at 1280` within 1 of 90218,84155 |
| The edge of the far-walk rule (ARC-SCRIPT-4310) | DOC4, DOC6: Doc put one tile nearer (31 in x) and a script's walk (`WalkNpc`) to the clinic tile: both modes plan it. Steamwoven arrives; Original's walk is one planned run that ends part way, so the step checks that Doc left his cell (within 30 of the tile) | `at 1280` within 1 (Steamwoven) or within 30 (Original) of 90218,84155 |
| After the fight | #4145: Virgil follows the hero and a talk click on him opens his dialog; the talk asks the can-speak test, so with the #4145 fix reverted (its AreaCombat.cs hunk reversed locally) the step fails with no event (ARC-SCRIPT-4308) | `dialog-open 1324` |

**What counts as arrival after payment (#4580, FR-AI-001).** The earlier check accepted a neighbor. This post is intermediate on the outward trip, but after the fight script 1280 walks Doc there
and sets his day standpoint there (lines 22–23, [DOC2](../research/ledger/scripts.md)). His night standpoint still points to the bank front (90240,84183).
The house (90208,84148) is the template origin recorded as `npc.home` by `AreaCompanionPlacement.Edits`. It does not select the schedule.
`QuestWorld.CellOf` reads the companion grid's committed cell even when he is free. The test waits for the step to settle, clears the previous route trace and advances frames until
the AI decides again. At this daytime decision [the standpoint rule](../../src/Arcanum.Simulation/Ai/NpcRouteRules.cs) accepts the post. This checks neither a later night transition nor a return inside the house.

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
| After a save and a load | `SaveAndLoad()`: still destroyed; the world's AI host is built again (it schedules a tick for him, which is dropped when due) and runs 1200 frames | `destroyed 2749 yes`, no `heartbeat-run 2749` |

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
| After a save and a load | `SaveAndLoad()`, the world's AI host is started again and runs 1200 frames | `destroyed 1338 yes`, no `heartbeat-run 1338` |

Set-up: none. The NPC is reached as the game does (the chain's own talk click and a walk away); the heartbeat changes itself, and the destroy needs only the hero's distance. `WatchHeartbeat(script, startsAs)` (the kit, `QuestWorldSave.cs`) names an NPC whose heartbeat
changes during the run by the script it starts with, and the watched script is the one logged.

Reverted locally (never committed): the same revert as for 2749 (`EndAiTicksOfDestroyed` removes no tick, and the due-event drop of a destroyed object in `GameSessionOwner.cs` is off): the destroy step fails on `ai-tick 1338 pending`, the step after it and
the step after the load fail with a `heartbeat-run 1338` on every tick (190 runs before the load, 147 after it).

Each fix was reverted locally, one at a time, and the scenario failed on exactly its step: #4142 by reversing the `AreaCombat.Facts(entity)` change of PR #4152 (ARC-SCRIPT-4298: with it reversed the robbery fight step fails too, Virgil never hits a robber: his AI tick is dropped), #4143 by making `AreaTalkPresentation`
show a window for `ScriptEnded`, #4144 by dropping the `ScriptWalk` flag of the script walk and the Steamwoven fall back of `MayPassWithoutWayAround` (the step "Doc leaves the house at once" fails: he stands still).
The reverts are never committed. ARC-SCRIPT-4299: the Steamwoven walk step fails with the long-walk rule of PR #4235 reversed (`FarNpcWalkDoesNotStart` read as always set: Doc ends at 90250,84179, where he was stood), and the payment step
fails with the disbanded body's script walk reversed (DOC3: `ScriptWalk` answers "a follower walks by the party's drive"). ARC-SCRIPT-4310: with `AreaAiHost.RunStandpoints` made empty (no forced standpoint step) the reload step fails with Doc standing at 90250,84179 after his sector folded.

## Map change (`QuestScenarioMapChangeRealDataTests`, ARC-DEV-4418, viewer rules slice S2a)

The hero's change of map runs in the kit through the same decisions as the viewer's: `AreaMapChange` (`Arcanum.World`) holds the transfer facts of a move list, the followers the group has no body for, the hosts of the session's change of place
(`ChangeHost`, `ArrivalHost`, `HomecomingHost`), the request and ping (`Submit`), an NPC's ping (`ProcessNpc`), the open's teleported marks (`TakeTeleportedMarks`) and the queue of a script's hero teleport; the host's live side is the
narrow `IMapChangeLive` (the viewer's `MapChangeLive`, the kit's `QuestWorld.MapLive`). `QuestWorld.ApplyTransfer()` takes the pending transfer as the viewer's frame pass does (the session's request and process, the destination opened over the same
session, the arrival resumed, the marks taken) and returns the destination's world; `PingNpcChange()` is the frame's NPC ping. The kit does not model the fade, the windows closing, the window stream or the drawing.

Only `follower-home` is cut by this slice (its homecoming and return trip are the third test; the stage keeps the visitor's barter window). The first two tests are the headless game-state twin of `talk-teleport` and `roundtrip`, which stay windowed for now (their window and menu parts: #4447; the window centre is asserted since ARC-DEV-4446: `QuestWorld.WindowCentre`); the third test also covers the return trip.

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `A_script_teleport_takes_the_hero_to_another_map_and_back` | `talk-teleport` (TT20) | scripts 2591 and 2595 run as deferred calls queue a script transfer to another map; the hero stands on its arrival cell, no transfer is left pending, the session has the hero there |
| `An_exit_used_on_the_main_map_leads_out_and_an_exit_there_leads_back` | `roundtrip` | the use of an exit, then of an exit back; the session is the one carried; the arrival cells; the other map is shown whole and the main map's arrival lies in the centre sector of its window (ARC-DEV-4446; the stage keeps the drawn window) |
| `A_released_follower_carried_to_another_map_goes_home_by_the_frames_ping` | `follower-home` | a visitor carried by the exit gets its teleport map and no mark; released, the forced pass asks for its change of place and the ping carries it out; its mark waits on the home map and the hero's return notifies it |

## Light of a dominated NPC on another map (`QuestScenarioDominatedLightRealDataTests`, ARC-RENDER-5795)

An NPC of a cave with a saved light is taken by the hero's Dominate Will (cast as a script casts it, with no resistance, by a pre-made hero whose willpower a made-up effect raises), follows through the exit to a map of
another number and stands there with its own light: the light level of its cell, with a black ambient, is higher with the light than without. No pixel is drawn.

## Body of a companion on another map (`QuestScenarioFallenCompanionRealDataTests`, ARC-WORLD-5729)

A companion of the main map is taken through an exit and dies there. Its body is a loot target with its own list after the death, a loot in part, a save and load, and the map left and entered again; the home map has no second body of it; raised, it holds what was left. A game day after its second death the body is gone and its items lie on its tile once, through a save, a load and a way home and back (ARC-WORLD-5752). The second test does the same for the one joinable companion that holds keys and picks its visible key up. The drawn body is the last part of the windowed stage `follower-home`.

## Companions after their death (`QuestScenarioCompanionsAfterDeathRealDataTests`, ARC-SCRIPT-6925)

One test over a table of 35 rows (in both rule modes Virgil's three states, ARC-SCRIPT-6934, and Magnus, Raven, Waromon, Dante and Torian Kel, ARC-SCRIPT-6935, and Loghaire, ARC-SCRIPT-6933; the others under Steamwoven): every companion with words of its own after death joins, dies, is called, raised, left behind and taken back; heard lines, followers, dialog scripts, quests, flags and ending slides are compared
([results](../research/ledger/ARC-SCRIPT-6925.md)). A new row is one line of ids. A second test plays Virgil's fight and a save and load between the raise and the talk, and a death under the Original rules with the talk under Steamwoven.

## The Void by a kill (`QuestScenarioVoidByKillRealDataTests`, ARC-SCRIPT-6932)

The hero, his spell or a companion kills Kan Hua or his counterpart, in real time and in turns, and the hero arrives in the Void ([results](../research/ledger/ARC-SCRIPT-6932.md)). `ApplyTransfer` ends the fight as the viewer does.

## Keys of a companion (`QuestScenarioFollowerKeysRealDataTests`, ARC-WORLD-5755)

The one joinable companion that holds keys (dialog 1066) joins the hero in its own window of the main map: its four always locked doors and its locked chest refuse the hero alone, open with it in the party, refuse again after it left, and the chest opens at the hero's click when it is back. The hero's own key list stays empty.

## Window walk (`QuestScenarioWindowWalkRealDataTests`, ARC-DEV-4445, viewer rules slice S2b-1)

The hero's walk over the main map's windows runs in the kit through the viewer's own decisions. `AreaMapStreamPolicy` (`Arcanum.World`) holds when a window moves (`Decide`: the actor `StreamMargin` = 16 cells beyond the centre sector; a failed sector waits for the centre
sector), the move given up when the loaded window no longer holds the actor (`Admits`) and the goal a move hands on (`HandOnGoal`); the viewer's `ProcessAreaMapStream` and `StreamMapWindowAsync` call it. `AreaWindowRouteSteer` (`Arcanum.World`) is the steering along a
route planned over the windows (`AreaMapWalk.Plan`): the progress count and the follower's next target, used by the native walk stage too. `QuestWindowWalk` (kit) is the walker: one session, a grid actor and a route follower per window, the window load
(`AreaLoadOperation`), `AreaMapGoalHandOff.Resume` on each move; a load runs in one go and the actor walks `MeanwhileFrames` = 1 frame meanwhile (the stage's frame a second of load). The one test walks the stage's former sample (701 route cells, 11 moves, about 19 s with the
9 s plan) and asserts what the stage asserted without a window: the follower never stops, at most 6 steps a frame, the session holds the actor at every frame end, each move stands the actor on its cell inside the new core, no centre repeats, the session is one, no move is given up,
the goal is reached. Not modelled: the drawn window and the camera (the windowed `walk` stub, first window move, 4 s), the load running in the background while the viewer draws, panels that hold a move (`StreamHeld`). The whole route to the town sector (88 sectors, 71 moves) is the second test (`The_hero_walks_the_full_route_to_the_town_through_every_window_move`, about 99 s with the plan, ARC-DEV-4490); the windowed stage never walks it, `--all` included.

The window state itself (centre, failed sector, far goal, move count) is `AreaMapWindow` and the life of the map's AI host across moves (`Decide`: build, rebind or keep; `SurvivesUnbind`) is `AreaAiHostSlot`, both in `Arcanum.World` and used by the
viewer and the kit alike (ARC-DEV-4446, slice S2c). `QuestWorld.StreamWindow(map, sector)` is the viewer's published move for a world with an AI host: the session is carried, the host is rebound to the new window's scene (not built again) and drives the new world's frames; the hero stands on the walkable tile nearest the
sector's middle (the walk is `QuestWindowWalk`'s). `A_window_move_keeps_the_maps_ai_host_and_the_session` is the game-state half of the smoke stage `stream`: out one sector west and back from the new-game start, each move centred on the hero, one session, the same host with one build and one rebind per move. The windowed stage keeps one mid-walk move: drawn, song playing on, view kept, cursor handed over again.

## Random encounters and the debug travel (`QuestScenarioEncountersRealDataTests`, `QuestScenarioDebugTravelRealDataTests`, ARC-DEV-4448, viewer rules slice S2e)

The Random Encounters event and the world map's debug Teleport run in the kit through the viewer's own decisions. `AreaEncounterSites.At` (`Arcanum.World`, over the narrow `IEncounterSiteLive`) is the place of a roll: not the start map or the hero in a named area is no roll,
the world-map marker while the party travels with the map open, else the hero's tile. `AreaEncounterAftermath` (`Arcanum.World`, over `IEncounterAftermathLive`) is what a fired roll does: the made critters' goods are queued, an open world map closes (a journey ends in a landing
where the marker stands) and its opener is refused for 4,000 real milliseconds (`Locked`), else an open rest window closes; it holds the count of fired rolls and the last notice (the viewer's `_encountersFired` and `_lastEncounterNotice` were these). The kit gives
`QuestWorld.EnableEncounters(tables)` (the event's host over the world's `AreaEventWorld`), `OpenWorldMap`/`CloseWorldMap`/`JourneyStep` (the world's `AreaWorldMap`, the clock jump of the journey; while it runs the hero is switched off for the AI gate, as in the viewer), `RestWindowOpen`, `Aftermath`, `Landing`, the created critters handed to the
record resolver and the AI host as the viewer's `SyncCreatedCritters` does, and `MoveWindowToSector` / `Open(sector:)` (the window around a sector with no arrival tile: the debug Teleport's landing).

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `Four_forced_rolls_make_critters_close_the_windows_and_a_journey_roll_lands_at_the_marker` | `encounters` (ARC-WORLD-1159) | on the wilderness sector, with a synthetic table of one row of three module critters: the event armed 300 to 700 game minutes ahead; (1) a forced roll makes the critters on the ring spots, the session holds exactly them, the row's use count rose, the event re-armed, the AI host holds them and their goods are queued; (2) with the rest window open the roll takes the rest chance and the window closes; (3) with the world map open it closes and its opener is locked for 4,000 ms, which run out; (4) a journey's roll falls at the first step at the marker (not the hero's tile), the landing is there within 64 tiles with the session carried, and the landing window's AI host holds the critters |
| `Teleport_to_the_farthest_area_lands_there_without_discovery_or_time_and_the_far_save_moves_the_window_back` | `debug-travel` (ARC-DEV-050, ARC-WORLD-120) | `AreaWorldMap.Teleport` on the farthest placed area lands the start map around it with the session carried, within 64 tiles, no area discovered, under one game hour; the save made before lies beyond the window and its load opens the window around the saved cell with the actor there |

Windowed stubs: `encounters` keeps the roll with the world map panel open (the panel closes, W is refused with message 602, the goods of the made critters are taken: 7.1 s to 0.5 s); the 4,000 ms lock running out and the opener opening after it are the model's (`Locked`), not run in the window. `debug-travel` keeps the debug mark of
a save's location, the Ctrl+Shift+F10 toggle, the panel's area list and Teleport button, and the load's hand-off (4.1 s to 2.7 s). Covered only by the model and the kit, no window: the viewer's own landing of a journey's roll (`LandJourneyAtMarker` into `LandWorldMap`: the panel closed, the load's hand-off, no travel step pending) is not run by any stage now, the kit opens the landing window with `MoveWindow`. The rest window's closing is the model's with a flag; the viewer's closer (`EndSleep`) is not run by the stub.

## Items across windows and maps (`QuestScenarioInventoryRealDataTests`, ARC-DEV-4456, viewer rules slice S1c)

The hero's items across a window move, a quick save and load, a map change and a load into another window run in the kit through the host's own decisions: `AreaInventoryHost.Hidden` (taken, destroyed, switched off and piled
objects: the call the viewer's per-frame sync makes), `Target`, `View`, `Wearable`, `UseFacts`, `Loot`, `PickUp`, `AreaDropMap.Now` (the viewer's drop map composition) and `AreaInventoryCarry` (the record maps, the held
items' rows and the unread list one host hands to the next, as the viewer's `UnbindAreaInventory`/`BindAreaInventory` do). The kit gives `QuestWorld.MoveWindow` (the debug travel's Teleport: the same session over another window,
with the carry), `QuickSave`/`LoadInto` (F7, and F8 into another window with a new host that is handed no rows), `Hidden()`, `DropMap()` and `MapInventory()`; `Open` now builds the host with the prototype facts a made item is read
from, as the viewer's does. The window's drawing, the pick, the use icon opening the reading window and the Take all button stay in the windowed stubs.

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `The_heros_items_and_worn_slots_are_unchanged_across_a_window_move_a_save_and_a_map_change` | `inv-carry` (ARC-DEV-305, ARC-DEV-314, ARC-DEV-336, ARC-DEV-354) | the multiset of (prototype, units, place) of the hero's items, the worn slots, the window's list and text of every held item (a catalogue-less text: no hover names), the made item's wear facts and the note's use facts are unchanged after the window move, the quick load, the other map, the quick load there, the way back and a load into another window (the note's row read by identity) |
| `Taken_and_looted_items_stay_hidden_and_no_pickup_target_across_map_changes_and_window_moves` | `take-return` (ARC-WORLD-3122) | up to three taken ground items and three looted holder items (one given on to a living NPC) stay in the taken set, hidden, no pickup target and off the session's ground after two exits out and back and a window move away and back; an item not taken is still a target |

## Quick slot use (`QuestScenarioSlotUseRealDataTests`, ARC-UI-6588)

The use of a quick slot's item runs the inventory window's own `AreaItemAimHost.UseInHand` with the window closed. The key, the click and the slot's count are the windowed stage `slot-use`.

| Test | Observation |
| --- | --- |
| `A_healing_potion_on_a_slot_heals_the_hero_with_the_window_closed` | the first installed healing potion with Shift heals the hurt hero and is gone |
| `A_use_that_needs_a_target_opens_its_choice_and_the_pack_is_opened_for_a_target_in_it` | a trap device opens its cursor over the game view; a scroll for an item of the pack opens the window under its cursor in Steamwoven only (R6588-3) |
| `A_use_in_a_round_costs_four_points_once_and_waits_for_the_hero_s_turn` | 4 action points once; on another's turn the window's refusal, except a click under Original, which costs nobody (R6588-2) |

## Item aiming (`QuestScenarioItemAimRealDataTests`, ARC-DEV-4455, viewer rules slice S1b)

The item cursor, the use goals 39 and 41, the trap devices and the healing kit run in the kit through the viewer's own class: `AreaItemAimHost` (`Arcanum.World`, over the narrow `IItemAimLive`) holds the cursor's open (`Open`: the mask IA3, the begin IA4), the pick of a target (`PickAt`, `Press`), the apply (`Apply`: the use at once or goal 39 or 41, IA8, IA9), the use at once (`Use`, with `HeroUse`, the hero's item use world of 0x462CC0, also the inventory window's), the trap devices (`PlaceTrapDeviceUse`: a timed bomb or a script trap, ARC-WORLD-124 and 125), the healing kit aimed at a critter (`HealCritter`, ARC-UI-1127) and the use goals' cells and asks (`ObjectCell`, `Approach`, `TileApproach`, `AskUse`, `AskUseOnTile`, `ProcessPending`). The viewer's live side is `ViewerItemAimLive` (`TerrainViewerItemAiming.cs`: the pixel pick, mode 16, the inventory window, the status line); the kit's is `QuestItemAimLive` (`QuestWorldItemAim.cs`) over `QuestWorld.ItemAim`, `Caster` (the shown map's cast host built over the world's hosts), `Give(prototype)`, `Held()`, `TargetCells` and `LockpickAsked`. The kit's hero ports (`QuestHeroLive`) carry the item goals, a container named by a "inv:" target string and the lock pick goal's ask. `world.StartAi()` first: the frame routes the hero's goal steps from there, as the viewer's frame does.

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `The_item_cursor_picks_a_tile_and_an_NPC_and_the_script_trap_the_bomb_and_their_refusals_run` | `item-aim` steps 1 to 5 (ARC-DEV-365, ARC-WORLD-124, ARC-WORLD-125) | the use icon on a script trap device (15100) opens the cursor with the mask object or tile and closes the window, a right click cancels and the device stays; a pick of a tile three to eight cells away starts goal 41, the hero walks next to it and the device arms a marker or is refused; the apply on the nearest NPC starts goal 39 and the use is refused with `mes\trap.mes` line 2, the device staying; a timed bomb (15154) on the tile is placed (marker file 4067, one fuse) and when the game clock moves by the fuse the record's cast starts and the marker is gone; two script traps on a free tile: the first arms a marker of 26000..26007 carrying its script, the second is refused with line 3 and stays |
| `Explosions_damage_a_laid_trap_until_it_goes_off_with_no_victim_and_is_gone` | none (ARC-TECHNOLOGY-5471) | a laid script trap (marker file 26021, 100 hit points) takes Fireflash (22) and stays armed; dynamite (176) breaks it: its script runs with no triggerer and no victim, and the marker is gone |
| `A_healing_kit_aimed_at_a_hurt_NPC_walks_the_hero_next_to_it_and_the_session_heals_it` | `item-aim` step 6 (ARC-UI-1127, E8-g) | the first installed healing item with the target flag and no script, used on an NPC hurt by 10: goal 39 walks, the session's heal runs and a successful heal never lowers the hit points |
| `Lockpicks_on_the_nearest_locked_container_walk_the_hero_to_it_and_the_session_picks_its_lock` | `item-aim` step 7 (ARC-UI-1127; added to the issue's list because it was 20.6 s of the stage's 24.4 s, ARC-DEV-4455) | lockpicks (15101) on the nearest locked container with no unlock script: goal 33 walks the hero next to it, the pick is asked for and the session's pick on its lock answers, the open attempt following it |

The windowed stage `item-aim` stays as a stub (24.4 s to 0.6 s): the use icon opens the cursor with mode 16 on the stack and the window closed, a right click cancels it, a pixel press on a tile starts goal 41 or 39 (the pick from the screen), then the Identify answers (the NPC's read-only sheet, the container's contents window in mode 4, the item windows). Covered by neither the kit nor a stage now: the viewer's `PickContainer` composition (the container pick's light level at its cell, the guards' witnesses, the HUD line: the kit calls `AreaContainerLoot.Pick` with full light), the cursor's inventory-target path (`ItemAimInventoryPick`, still run by the `inv-target` stage), and the heal's window re-render. The thrown timed bomb is not here (no stage throws it); a thrown item's flight is the projectile host (#4515).

The stage `doc-bank` (ARC-SCRIPT-4144) is retired: its observation (Doc leaves the house with the hero on the only way out of it and reaches the bank by the first talk alone) is the Shrouded Hills scenario's steps
"#4144 Doc leaves the house at once" and "Doc reaches the bank front". `creature-item` is headless since ARC-DEV-4552 (below).

## Hero throw (`QuestScenarioCreatureItemRealDataTests`, ARC-DEV-4552, viewer rules slice S3)

The hero's side of the projectiles left the viewer: `AreaProjectileFlights` (`src/Arcanum.World/Combat/AreaProjectileHero.cs`) holds the throw of the held item (`ThrowHeroItem`, `HeroThrowStruck`, `LaunchHeroThrow`, `ResolveHeroThrow`), the flight of the hero's shot (`FlyHeroShot`), its strike (`HeroStrike`) and the response to a returned boomerang; `AreaHeroAttackRequests.Critter` (`AreaHeroAttacks.cs`) builds the hero's attack on a critter for the melee swing and the strike alike. The hosts answer `IHeroAttackLive` (the hit and taking-damage scripts, the light, the drop map, and what a hit, throw or response leaves on the screen). The kit throws through the hero's goal 37 (`QuestWorld.ThrowItem`, `QuestWorldThrows.cs`), runs the thrown item's script and binds a follower it made as a companion (`AreaCompanionTemplate.ForCreatedParty`, the viewer's own).

The windowed stage `creature-item` is retired (median 3.8 s of window time). The scenario asserts its observations: the pet thrown at a tile lands on the hit point, becomes the script's critter following the hero with a location notification, is run by the AI host as a follower with a body template of its own and walks back to the hero; the aggressor thrown at an NPC's tile becomes a critter that raises the attack event on that NPC. The one drawing assertion (a companion critter is drawn by one moving command) moved into the windowed `created-critter` stage. Not hosted by the kit: the light (always full) and the hero's own attack goal; the hit, armour and taking-damage hooks are the shared ones (ARC-DEV-4751).

## A thrown grenade (`QuestScenarioGrenadeRealDataTests`, ARC-DEV-4754, viewer rules slice S3)

The windowed stage `grenade` (ARC-DEV-249, B14, SM12) is retired. The scenario asserts its observations on "crash site cave": the hero takes a map grenade with the attacks-a-location trigger, throws it through goal 37 at the tile of a living NPC that has another within two cells; the flight's end item event starts the spell (`AreaProjectileFlights.FireShotEnd`, over the kit's cast host of `UseSpells`), the spell reaches one of the two NPCs and the grenade is gone. Where the grenade lands is not judged. The viewer's cursor throw of a grenade stays windowed in `tech-products`.

## NPC throw (`QuestScenarioNpcThrowRealDataTests`, ARC-DEV-4515, viewer rules slice S3b)

The projectile rules left the viewer: `AreaProjectileFlights` (`src/Arcanum.World/Combat/AreaProjectileFlights.cs`, over the narrow `IProjectileLive`) holds the launches of an NPC's arrow, bullet and thrown item (`AiLaunchShot`, `AiLaunchShotAtObject`, `AiLaunchThrown`), the tile left (`CrossTile`: 0x4B2870), the strike of an NPC's shot (`Strike`, `NpcShotOnObject`), the ends of a flight with the thrown item's landing and the weapon's scripts (`EndProjectile`, `EndOnTile`, `RunShotEndScripts`, `FireShotEnd`), the boomerang's turn and return (`TurnBack`, `StruckEnd`, `BoomerangReturned`) and the line-of-fire map's assembly (`AreaLineOfFireNow`). The viewer (`TerrainViewerProjectiles.cs`, `ProjectileLive`) and the kit (`QuestWorldProjectiles.cs`, `KitProjectileLive`) are its two host programs; a trap's shot stays the viewer's (the hero's side followed in ARC-DEV-4552, below).

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `A_free_NPC_throws_its_lent_dagger_which_flies_lands_and_hurts_by_the_decided_check` | `npc-throw` (ARC-DEV-1762, ARC-COMBAT-2425, ARC-COMBAT-2523) | a free NPC of the town sector whose worn weapon is a seed item is lent the installed throwing dagger's fields (prototype 6072), the hero stands four to six cells away and the NPC is told of the hero's attack: the throw launches as a projectile (the dagger gone from the NPC's hand, hidden on its cell while it flies), the flight ends with nothing struck by name, the dagger lies on the ground where it landed without decay, no shot is left, a hit lands on the hero's tile and hurts nobody, a miss lands within its scatter |

The windowed stage `npc-throw` stays as a stub of one throw (13.2 s to 1.3 s): the viewer's own wiring of an NPC's throw (the ports the AI scene gets) and the dagger drawn again where it landed.

Limits of the kit's side: no cast host for a shot's end item event (a thrown item with a spell fires nothing), no weapon eye-candy list (every flight has the default pace of four steps a tick), no hero shot, no trap's shot, no floaters, status line or drawn bodies, and an NPC's object hit (`NpcObjectHit`) is noted and asks the guard witnesses (ARC-DEV-4751).

## NPC shot (`QuestScenarioNpcShotRealDataTests`, ARC-DEV-4550, viewer rules slice S3 remainder)

The twin of the game-state half of `npc-shot`, over the same `AreaProjectileFlights`: a real archer of the town sector (worn weapon with a projectile art, no lent weapon).

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `An_archers_arrows_fly_end_and_hurt_the_hero_only_by_a_decided_hit` | `npc-shot` (ARC-DEV-282, ARC-COMBAT-1766) | shot after shot until a decided hit and a decided miss were both judged: each flight ends with no shot left, an end without a strike asks the bow's end points at most once (archer, hero), a hit that reaches the hero damages it, a miss hurts nobody it was aimed at |
| `A_missed_arrow_strikes_the_object_that_stops_its_way` | `npc-shot` object leg (ARC-COMBAT-1140) | a session-decided miss flies past its destination and damages the door, container or scenery that stops its line of fire |
| `An_NPCs_boomerang_turns_once_and_comes_back_to_the_thrower` | `npc-shot` boomerang leg (ARC-COMBAT-3848) | the archer's weapon takes an installed boomerang's fields: it stays in the hand, turns once toward the thrower's tile, no other throw while it is away, the thrower answers the return |

The windowed stage `npc-shot` stays as a stub of one shot: the viewer's own wiring of an NPC's arrow, the arrow drawn in flight, and its strike on the hero with its sound (the roll is pinned to a hit; ARC-DEV-6450).

## Companion carry (`QuestScenarioCompanionCarryRealDataTests`, ARC-DEV-4527, viewer rules slice S2f)

The game-state halves of `transfer`, `follower-far` and `teleport-follow`, over the installed game (ids only). `QuestWorld.JoinSpeaker` and `JoinLedNpc` join a follower where it stands (the led NPC's body is the viewer's `AreaLedMapNpcBodies`); `Land` is the viewer's `AreaMapChange.Land` followed by the window around the landing with the followers stood on it; `CastTeleport` casts Teleportation and picks with `AreaSpellTeleport.Pick`. The kit's record source reads a companion's window around its own stored cell, as the viewer's does (B52).

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `Transfer_carries_the_follower_who_talks_gives_fights_and_keeps_its_body_on_the_other_map` | `transfer` | follow range after the join; F7/F8 on the map; the carry to the cave; the visitor's talk over its home map, gift with the home origin, and fight next to it with the AI on; the body and record read from the home map after a load; the led NPC carried and sent home; F8 back to the main map |
| `Follower_far_is_carried_by_the_debug_teleport_and_back_by_the_quick_load` | `follower-far` | both followers in the party, in range and with life values after the debug Teleport's landing and after F7/F8 there |
| `Teleport_follow_lands_the_hero_and_the_follower_on_the_picked_areas_own_tile_and_takes_the_fatigue` | `teleport-follow` | the cast asks the teleport mode, the pick lands on the known area, the hero (and the session) stands on the area's own tile, fatigue is not given back, both followers carried |

The windowed stages keep: the join through a conversation, the follower order's interface mode, the attack click and the line of fire on a companion, the drawn body and portrait bars (after the landing and after F8), the click transfer, the load screens, the fade frames, the jump point and the teleport window's missing Travel button.

## Hero knockdown (`QuestScenarioHeroKnockdownRealDataTests`, ARC-DEV-4516, viewer rules slice S3 remainder)

The twin of the game-state half of `knockdown`, over the same `AreaHeroKnockdownHost` (the viewer's `ViewerKnockdownLive`, the kit's `QuestKnockdownLive`). `QuestWorld.StartKnockdown` gives the hero its knockdown with the
installed ARTs of its body (a monster body's on a second call); the AI host, started with `StartAi`, plays the stun.

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `A_knocked_out_hero_falls_takes_no_walk_and_gets_up_when_the_recovery_comes` | `knockdown` (ARC-COMBAT-021) | the fatigue packet drops the hero over several frames to the fall's last frame, a walk request starts nothing, the recovery event brings it round, it gets up and walks again |
| `A_stun_interrupts_the_walk_a_played_stun_lasts_its_animation_and_a_knock_down_drops_a_conscious_hero` | ARC-DEV-187, ARC-COMBAT-1741, ARC-DEV-189 | the stun goal interrupts a walk; a played stun of the hero and of a near NPC lasts at least the original's schedule; goal 62 lives while the fall plays and the hero gets up |
| `A_killed_hero_plays_the_dying_animation_its_blow_names_and_a_lying_one_keeps_its_fall` | ARC-COMBAT-1793 | head, torso, leg and plain kills play the dying animation goal 31 names; a knocked-out hero keeps its fall |
| `A_hero_in_a_monster_body_plays_its_stun_and_deaths_with_that_bodys_arts` | ARC-COMBAT-1865 | the same stun and deaths with a monster body's own ARTs |
| `A_hero_felled_on_anothers_subturn_stands_at_once_in_Original_and_gets_up_on_his_own_in_Steamwoven` | ARC-COMBAT-6878 | a round with four hostile creatures: the hero's knock-down on one's subturn ends standing and unpaid in Original, in a get-up of 5 action points on his own subturn in Steamwoven |
| `In_real_time_a_felled_hero_waits_and_a_paralysed_one_stands_at_once_in_Original_only` | ARC-COMBAT-6880 | outside a round the get-up after a knock-down begins 200 ms after the fall in Original, and a hero paralysed in the fall stands then with no animation; in Steamwoven it begins at once, and a paralysed hero lies until he can act |
| `A_stun_on_a_hero_in_his_fall_is_lost_at_once_in_Original_only` | ARC-COMBAT-6881 | in Original a stun in the fall of a conscious knock-down ends at its first step and the hero stands with no get-up, and one in the 200 ms after the fall plays on him standing; in Steamwoven it lasts its plays while he lies, and he gets up after it |

The windowed stage `knockdown` stays as a stub: the fall and get-up drawn, the status line, and the viewer's own press and stick gates for a lying hero. The viewer's swap of the drawn body to a monster body is not
observed by this stage any more.

## Turn-based round and combat mode (`QuestScenarioTurnBasedRealDataTests`, ARC-DEV-4726, viewer rules slice S3 remainder)

The twin of the game-state half of `turn-based`, over the same `AreaHeroCombatHost` (the viewer's `ViewerCombatLive`, the kit's `QuestCombatLive`). `QuestWorld.StartRound` (before `StartAi`) gives the hero its combat mode and round host;
with `NpcsAct` false the round has no AI host, as an automated viewer run, so an NPC's subturn ends at once. The scenario stands in Shrouded Hills.

| Test | Twin of (game-state half) | Observation |
| --- | --- | --- |
| `A_right_release_keeps_combat_mode_while_walking_leaves_it_standing_never_enters_it_and_ends_prowling` | ARC-COMBAT-022, ARC-DEV-145 | R enters combat mode; a right release of a walking hero keeps it, interrupts the walk and turns the hero; of a standing one leaves it and turns; it never enters it and ends prowling |
| `A_round_charges_the_walk_and_the_attack_passes_the_turn_and_ends_with_the_setting_or_the_combat_mode` | ARC-COMBAT-020 | Space sets without a round; R begins round 1; a walk step costs 2; E passes the turn, a press on an NPC's subturn is ignored, round 2 comes a game second later; the attack hover next to an NPC stores the attack's cost alone (from further off the steps are added); an attack charges its cost; a walk overexerts once and is refused, passing the turn; Space ends the round and the fatigue recovers; a right release on a new round's subturn ends it with combat mode |

The windowed stage `turn-based` stays as a stub of what is drawn: the action-point lamps, the turn-order list, the walk preview in the lamps, the art panel, the compact gauge and the end-turn button. Its walk preview goes through the viewer's hover, so it also fails without the viewer's call of `AreaHeroCombatHost.PreviewHover` (ARC-DEV-4800, the composition the scenario calls for the attack hover). ARC-DEV-4809: the viewer passes that call the hovered object's map row, and the composition chooses the cell it stands on (`AreaLiveCell`, also the viewer's and the kit's live cell); the scenario moves the NPC off its map-data cell and asserts the preview's distance. It also starts
one attack and reads the action points: the viewer's own attack-start charge (`BeginAttackAnimation`) is Godot animation code that no headless test runs.

## Barrel routes (`QuestScenarioRouteBarrelRealDataTests`, ARC-DEV-4551, viewer rules slice S3 remainder)

Replaces the windowed stage `route-barrel` (ARC-DEV-247, B43, B44). In the Crash Site cave the hero's click (`QuestWorld.ClickContainer`: the click rules, the use goal 81, the walk, the loot open at the frame's safe point)
goes to each of three barrels from up to eight start cells. Every committed cell is checked: neighbours, each step Open over the hero's route source, no exit tile; the walk ends within reach, is at most two steps
longer than the shortest Open route to a free cell next to the barrel (a cell with a living critter is no goal, ledger DC2) and the loot opens. About 20 s plus the build. The AI host is on (it steps the hero's goals).

Not here: the pick of the barrel by its pixels and the drawn window (the windowed `container-click` stage). B44 (the room beyond the cave's walls) was answered in [open bugs](../research/open-bugs.md).

## Save flow and the opening talk (`QuestScenarioSavedRunsRealDataTests`, `QuestScenarioSaveResumeRealDataTests`, `QuestScenarioOpeningTalkRealDataTests`, ARC-DEV-4423, viewer rules slice S7a)

The headless twins of the retired windowed stages `saved-runs`, `save-resume` and `opening`. The quick save and load are the real ones (`QuestWorld.QuickSave`, then `QuestWorld.Load`, so a scenario plays on between F7 and F8); the maintained spell
is started as the smokes start it (`QuestSaveSpell`). The viewer and the kit refuse a save for the same held work (`AreaQuickSave.HostWaiting`), and the viewer's busy refusal is `AreaQuickSave.Busy`.

| Test | Retired stage | What it asserts |
| --- | --- | --- |
| NPC runs and a maintained spell | `saved-runs` | every saved goal run is back under its handle, the spell's run, slot and queued tick, and the tick fires after the load |
| The hero's walk | `saved-runs` | saved mid-way with its replan flag; the loaded walk ends where the live one did |
| The hero's talk | `saved-runs` | a far Shift talk walks nowhere; the talk saved on its approach opens with the same speaker |
| A running animal and a spell | `save-resume` | saved in mid-step: the animal stands on its saved cell, keeps its run and danger and runs on at the hero |
| The opening talk | `opening` | the heartbeat opens the talk once, hands over the item and removes itself |

## Where the headless twin can drift from the viewer

**Shared assembly (ARC-SCRIPT-4292, slice 1, epic #4147).** The wiring of the world hosts that the kit used to copy is now written once in `Arcanum.World` (`WorldAssembly`, `AreaFrameDriver` moved there from the former viewer Core)
and both the viewer and `QuestWorld` call it: the combat host over the inventory, the two links of the shown map's use host (the talk's `QueryHost`, the inventory's `ShownScripts`), the portals and the door host with the AI-host
hooks (`Doors`) and the hero's passages, the AI host's NPC roster (`AiRoster`), its death notice (`BindKillNotice`), a script's kill (`KillByScript`, `CanKillByScript`, with the companion-or-map combat read `ScriptNpcBuild`) and the
script world's AI-forwarding hooks (`ScriptAi`: walk, animation, reaction, sight, hearing, standard reaction). **Twins gone:** the kit's copies of those eight pieces (its own door host wiring, roster loop, kill lambdas, AI hooks, kill notice
and links); the kit's kill read now asks for a companion by identity as the viewer's does. **Tile-script passes (ARC-SCRIPT-4322, slice 3a):** the hero's map entry pass (`MapEntryPass`: the jump point, the tile's script, the sector's script, the followers' new-sector scripts), the NPC notices (`NpcTileScripts`, a carried companion named by its home map) and a following companion's tile scripts (`CompanionTileScripts`) are written once in `Arcanum.World`; the viewer's live side is `ViewerTileScriptLive` (`TerrainViewerTileScripts.cs`), the kit's `KitTileScripts` (it enters the hero's tiles as tile-script-only entries and notes what ran, with no printed line, scripted conversation or transfer of its own). `QuestWorld`'s three entry passes are one call each into them. What the kit's live side still lacks of the viewer's: the refusal log, the award of experience (`Awarded`), the scripted conversation a run asks for, the arrival notices of a map open and the printed lines. Arrival notices of the viewer now pass the 256 cap of `NpcTileScripts` too. **Dialog flow (ARC-SCRIPT-4327, slice 3b):** `QuestTalk` is deleted; the start of a talk request (`BeginConversation`, with the talk goal's point 9 before the refusals and the dead-NPC talk), what it presents (`PresentTalkStart`), a scripted start, the heartbeat's talk and the finish with the script resume and the companion rebind (`FinishConversation`) are one class in `Arcanum.World`, `AreaDialogFlow`, over the narrow `IDialogFlowLive` (the windows, the voice, the bubbles, the window ends of a barter, schematic, map, sheet and item service, the live reads). The viewer's live side is `ViewerDialogLive` (`TerrainViewerDialogLive.cs`), the kit's `QuestDialogLive`. The kit now has the refusals it did not model: the second dialog (a talk asked while one is open runs the can-speak interrupt and nothing else, as the viewer's) and the hero-down and combat-leave tests (always free in the kit), and the dead-NPC talk of a talk goal. **AI host, script hooks and load adoption (ARC-SCRIPT-4323, slice 4, the last):** the NPC script hooks (the heartbeat and first-heartbeat, the start- and end-combat, dying and danger scripts, a portal's unlock script and a door's use script) are one class in `Arcanum.World`, `AreaScriptHooks`, over the narrow `IScriptHooksLive` (the use host, the NPC rows, what a run's awards, printed lines and traces do); the viewer's live side is `ViewerScriptHooksLive`, the kit's `QuestScriptHooksLive` (`QuestWorldHooks.cs` keeps only the one-line calls). The AI host's scene core (the door world, passages, the hero's cell, the companions and followers, the follow check, the overlay's removed and switched-on objects, the parameter table, the timing, the heartbeat and combat scripts, the NPC sheet) is `AreaAiAssembly.Shared` over `IAiSceneLive`, and the host's build (the host with the session's death notice bound; each side sets its own ends and schedules the first ticks) is `AreaAiAssembly.Host`; the viewer adds its own providers with `with`, and the kit's scene now has the overlay's `Removed`/`IsRemoved`/`SwitchedOn` as the viewer's. The load's adoption (the inventory attach and the dialog host's rebind, both refusals checked before anything changes) is `WorldAssembly.AdoptLoaded`, which the viewer's load and the kit's open call. **The twin list is empty** (ARC-SCRIPT-4351, the last twin: the load, see "Save and load" below); what still differs is listed below as a scenario's own choices and as parts the kit does not have.
**Hero adapter (ARC-SCRIPT-4321, slice 2):** `QuestHero` is deleted; the hero's request port and its runs' port are one class in `Arcanum.World`, `HeroAdapter` (`IHeroActions` and `IAreaHeroRunsViewer`: the feet, the starts of the hero's goals, the facing turn, the approach cell picking `ApproachCell`), over the narrow `IHeroLive` (the session, the route and the grid actor, the settings, the hero's state, the cancels of the viewer's own approaches) and `IHeroPorts` (the attack, cast, target, door and body-state ports only a live side knows). The viewer's live side is `ViewerHeroLive`/`ViewerHeroPorts` (`TerrainViewerHeroRequests.cs`, `TerrainViewerHeroRuns.cs`), the kit's `QuestHeroLive`. The drift list below still applies to the rest.

The hero's feet, requests and turn are shared (`HeroAdapter`); what a live side supplies differs, and a change to either live side (`ViewerHeroLive`/`ViewerHeroPorts`, `QuestHeroLive`) must be checked against the other. The places:

- **Feet.** The route follower, its steps given by the table, the plan, the step block and the facing turn are the shared adapter's. What stays different is the frame around them: the viewer's world frame (`AdvanceWorldGrid`) runs about twenty `Process*` passes (attack, spells, doors, round, knock-down ...) around the route drive; `QuestHeroLive.Frame` runs only the route
  drive and writes the hero's location. The hero's occupancy overlay of moving NPCs, the companions, the removed and the switched-on objects is the shared `AreaPcOverlay` of Arcanum.World (ARC-SCRIPT-4325: the grid actor's `AreaOccupancy` and the route source's death state read it in the kit as in the viewer; the live sides supply the hosts through `IPcOccupancyLive`); the gait is always a walk (the viewer asks `StepGait()`).
- **Facts and click facts.** `Facts()` is the shared adapter's; the kit's live side answers for a hero that is always active, out of combat mode (rounds still gate it as in the viewer: the area mode is on), with no spell goal, no stick and no attack; the viewer reads doors, attack, spells and the settings. `ClickFacts()` is the live side's (the kit knows speakers only). `Options()` has always-run off.
- **Targets.** `ObjectTarget` knows speakers only in the kit (the viewer also doors, inventory targets, pick pocket victims and item aims); the approach cell is picked by the shared `HeroAdapter.ApproachCell`, as the viewer picks it for any object.
- **World wiring.** The script world is an empty map's (`AreaScriptEmptyWorld`) with the connections a scenario needs (hero cell, critter cell, script walk, map area, companions, the life step); the viewer has to supply all 52 of `AreaScriptWorld`. The AI scene is an empty map's (`AreaAiEmptyScene`) with the shared part (`AreaAiAssembly.Shared`) and what the kit plays; it lacks some of the viewer's own providers (windows, casting, projectiles, light, beds, NPC pickups and thief scripts). A follower added by `AddCompanion` gets one point of damage so that it has a life record (as the #4142 test did).
- **Companion bodies (drift left after ARC-SCRIPT-4328).** The kit builds the led map NPCs as the viewer does (`AreaLedMapNpcBodies`, ARC-DEV-4527) but has no created critters (their templates are the viewer's), no frame adoption or portraits, no record of the group
  at a map change, no missed-level steps; its live side answers no trap spotting for a follower (the destroyed objects, the dead critters and the AI movers come from the shared overlay, ARC-SCRIPT-4325). `QuestHeroLive` times every step as a walk (the viewer asks `StepGait()`), and the step of #4142 covers a companion with a life record only (the one
  point of damage `AddCompanion` gives it), not an undamaged one. `AddCompanion` records the follower's placement beside the hero, as `RecordAreaCompanions` would. The #4144 step still places the hero on the way out, not a companion.
- **Item aiming (ARC-DEV-4455).** The kit's cast host has no line of fire, no AI movers (the NPCs stand on their stored cells unless the AI host is up and walks them; the group's companions stand on their live cells and join by identity as in the viewer, ARC-MAGIC-4644), no violence filter, summon, teleport or social hosts, and a combat world of the hero alone; the kit runs no item use script (`QuestItemAimLive.ItemUseScript` stops a use whose facts name one), no turn-based action points (`ChargeAction` always allows), no trap spotting, and posts no message of a refused pick (`PostNoTarget` answers the message number). The viewer's `ViewerItemAimLive` reads the real ones.
- **Doors.** The kit's door host has no sounds, no trap meeting (`AreaTrapsNow`), no lockpick or hero click (`TryAreaPortalUse`: a closed door on the hero's way is opened by
  his walk's own goal 11); the use script runs without the awards, printed lines or hero teleport of `DoorUseScriptStops`; the conversation it asks for opens as a heartbeat's does.
- **Script hooks.** The hooks themselves are the shared `AreaScriptHooks` (ARC-SCRIPT-4323); the kit's live side (`QuestScriptHooksLive`) takes no awards, printed lines or creations of a run, no refusal log, `CastCode` names a door, container or trap by its session entity as the viewer's `ScriptCodeOfCast` does, the hooks' trace lines are kept in `HookTraces`, the guard witnesses of an NPC's strike or the hero's shot on an object are asked and listed in `GuardWitnessAsks` (not those of spell or script damage on an object, nor of a lock spell; the hero's armour wear is read without kit durability), the AI scene, the session and the cast host run the fight and item hooks of ARC-DEV-4746 (ARC-DEV-4751), and it notes events instead (`heartbeat-run`, `heartbeat-talk`, `dying`, `danger-hook`, `door-script`); a door's use script takes no hero teleport or printed line in the kit. The script world has a script's attack, animation, reaction, sight and hearing and kill wired to the AI host
  and the session; a script's damage, heals, kill, vitals and transform percentages are the shared `AreaScriptCritterWrites` (ARC-DEV-4751, over the cast host, built when first needed); the other delegates of `AreaScriptWorld` the viewer wires (about fifty in all) are not wired, so a script action that needs one is not applied (the run's refusal names it).
- **The fight.** The hero does not fight in the kit (no attack request, no spell): it only walks and is hit, so its session hero is sturdy (`QuestSession`: strength, constitution and dexterity 16). The fight step compares the
  first hit of each pair (`first-hit`), the dying scripts and the flag, not the blows, whose number depends on dice and timing.
- **Heartbeat talk (ARC-SCRIPT-4299, ARC-SCRIPT-4327).** The pending talk and its opening are the shared flow's (`AreaDialogFlow.OpenHeartbeatConversation`: the shown-map, open-conversation, panel and combat-gate tests); the kit's live side answers no panel and no held combat mode. The viewer logs the refusals and the kit's `QuestWorld.AiHeartbeat` only queues a talk while no conversation is open (the viewer's enqueue logs once per NPC).
- **Dialog end and the group (ARC-SCRIPT-4299).** `QuestWorld.CompanionsChanged` follows `FinishConversation` (`RecordAreaCompanions("dialog")`, `BindAreaCompanions`) for the group only; the AI host is kept and takes the group on the next frame (`QuestWorld.RegroupAi`, `AreaAiHost.Regroup`), where the
  viewer does it on the host's next use (`Reroster` is the viewer's alone). The group is no longer bound every frame (driving the group binds it only when the created critters in the party changed; `StartAi` and `AddCompanion` bind it and leave the AI host as it is), so a companion added after the AI host was built is not run by it until a dialog ends. It does not test `PartyWired` or call the group's `Refresh`. The other places the viewer binds the group again (map entry, a destroyed companion, a led map NPC: #6528) are not run.
- **Set-ups of the payment steps.** The kit's follower has had his opening talk before the chain (`AddCompanion` runs his heartbeat once and drops its talk, ledger TG6); the hero's session has no gold and the payment talk takes none (reply 187's action
  is an item hand-over, `in -n`, that needs the item script host: `AreaInventoryHost` gets the script content and `ShownScripts` here as the viewer gives them); the AI host gets the NPC sheet of the viewer (`AreaFollowerSheet`) because a hurt
  Doc heals himself (a heal needs the sheet; without it the failed attempt repeats and the script walk never runs). Doc is stood on the cell of the owner's save (90250,84179: 32 in x and 24 in y from the clinic, read from its log; the save is not read by the kit) by `PlaceNpc` while the talk is open.
- **The herbalist (ARC-SCRIPT-4300).** Nothing new was lifted: the click, the door crossing and the talk are the paths above. The kit adds `QuestWorld.Open(..., intelligence)` (the hero's intelligence picks the dialog's reply set), the `refused` event
  (the shared refusal record's entries while a world is open, which clears the record at the open), the set-up `QuestActions.GiveItem` (the viewer's items come from other quests and shops) and `ShopContainer` (the container within ten cells of the NPC that lists wares, as the opt-in shop
  test finds it). The hero talks from the cell the kit's approach picks for a speaker (as the viewer's), and a barter or another window the dialog's replies could open is not opened (the viewer's window ends, `ViewerDialogLive.WindowEnd`, are not in the kit's `QuestDialogLive`).
- **The halfling's walk (ARC-SCRIPT-4294).** The click on him (`TalkTo(1278)`) leaves the hero at 90235,84178 with no talk opened in 1200 frames; the plain walk (`WalkTo`) to the cell beside him arrives one cell short of the one named (90239,84189 for 90239,84190).
  Still open after ARC-SCRIPT-4325: with the hero's occupancy overlay wired the click on him still opens no talk, so the overlay was not the cause; the viewer's own click was not tried, so whether it is a kit-only gap (the kit picks the approach cell as for a speaker) is not known; the scenario walks to the cell beside him and clicks from there.
- **Original mode.** The world is built with Steamwoven rules; the Original test switches the session's rules after the Steamwoven-only steps (the walk out of the house, SW1/DW3). The sector reload of the original (DOC5) is run (ARC-SCRIPT-4310): the world opens the shown map's residency and sector cache as the viewer's AI host build does (`UseResidency`, before `StartAi`; `AreaResidency.Open`) and each frame touches the hero's view square (`AreaResidency.TouchView`, the call the viewer's per-frame touch also makes). With the cache (both rule modes) the robbery fight's kill order differs by one danger hook (the robbers die one after the other: the NPCs' first ticks of the arrival fold shift the frames). Drift: the kit's hero cannot walk across the map in a scenario, so `PanView` touches the view square of a far cell instead of the hero's (the hero stays where he is for the AI host's distance gate); the chart of loaded sectors the viewer builds from the cache is not built.
- **Clock and session.** A synthetic clock profile and an invented half-elf hero; frames are 50 ms of host time with the frame step's clocks.

## AI casts and reactions (ARC-DEV-4420, viewer rules slice S4)

`UseSpells()` before `StartAi()` gives the world a cast host wired as the viewer's (`AreaSpellCasterHost`), its missiles (`AreaSpellLaunch`) and the NPCs' cast eye candy timing (`AreaCastEyeCandy`); `HeroCast` starts the hero's run and
gives it the casting goal shared with the viewer (`AreaHeroCastGoals`, ARC-DEV-4421), which plays on the goal table as frames are spent (`HeroCasting`, `HeroCastGoalEnds`; the cast log is not posted, so a hero's spell damage runs no object break steps or guard witnesses). The taking-damage, raise and use scripts are the shared hooks (ARC-DEV-4751). Not wired: effect rules, trap shots, the combat world's critter scan and facts, drawing.

A spell whose components all name item triggers (the Wine record) applies nothing from a script's cast, which carries no trigger: its run ends in the first frame, in the kit as in the viewer (ARC-DEV-4787). Cast it as the game does, by using its item (`Give`, then `ItemAim.AskUse`).

| Scenario | Retired windowed stage | Asserts |
| --- | --- | --- |
| `QuestScenarioAiReactRealDataTests` (town) | `ai-react` | an aggressive missile spell from range: COMBAT_FOCUS on the hero at the hit, the immediate AI pass, the reaction within 10 s of game time, the witnesses' FLEE |
| `QuestScenarioScriptHooksRealDataTests` (town) | none (the hooks have no stage) | a lock spell near a guard calls the guard witnesses; a witness runs its catching-thief script through the AI scene's hook |
| `QuestScenarioAiCastRealDataTests` (Crash Site) | `ai-cast` | an NPC caster chooses and plays a spell, casts a missile spell that flies from it and arrives, script casts with and without a caster, a script's damage, heal, object and ground-item damage, a healing potion drunk at the heal step, and a casting goal saved in its play that launches the same missile after a quick load (ARC-DEV-4765) |
| `QuestScenarioNpcCastEyeCandyRealDataTests` (Crash Site) | - (stage `npc-cast` sees the draw) | the cast eye candy of a map NPC, a companion and a created critter shows exactly while its casting goal plays: to its last frame, cut, by death, two casters at once, over a save; records 207 and 208 play theirs as an overlay run (ARC-MAGIC-5760) |
| `QuestScenarioKerghanCastRealDataTests` (castle map of the Void) | - (stage `npc-cast` sees the draw) | Kerghan's second form gets its two scrolls from its heartbeat script and casts them in both rule modes with the clip of its own ART: the release on the action frame, one facing through the clip, no cast that hangs, a load inside the clip, his 0 hit points inside it (ledger R6284) |
| `QuestScenarioKerghanFormsRealDataTests` (castle map of the Void) | - (stage `npc-cast` sees the third form drawn) | Kerghan's fight in both rule modes, from his talk 1105: the second form, damage without an attacker, the third form on his tile at 50 hit points, back to the second and again to the third, his death by the falchion, the movies and the end of the game, with no script refused; the Vendigroth device ends the game on the third form only (ledger R6309) |
| `QuestScenarioNullAttackerRealDataTests` (Bates' mansion, Stonecutter clan) | - | in both rule modes a script's damage, a burning scenery and a created fire, a trap, a spell without a caster and poison each hurt a critter whose taking-damage script asks for the attacker (3014, 3087), and a script's kill kills two people whose dying scripts ask for the killer (1037, 1480), each with a kill notice (ledger R6335) |
| `QuestScenarioAiCastPassRealDataTests` (Crash Site) | `ai-cast-pass` | every AI-list spell cast by an NPC settles, and the hero's cast through its casting goal, which ends for every spell, the release within two frames of the action frame (ARC-DEV-4421); no run or missile left; BEGIN refusals explained; maintained spells keep run and slot; the Resurrect pairs run with a stood-in dead ally and the hero's cast raises it (ARC-MAGIC-2657) |

## Spell ends and a radius spell (ARC-DEV-4421, viewer rules slice S5)

| Scenario | Retired windowed stage | Asserts |
| --- | --- | --- |
| `QuestScenarioSpellEndRealDataTests` (Crash Site) | `spell-end` | an NPC's death, and its knock-out after it is raised and casts again, end its run within ten frames and take its eye candy off the hero |
| `QuestScenarioCastMultiRealDataTests` (elven ruins) | `cast-multi` | a radius spell with a missile cast from a lent item at one of three animals hits each animal it reaches once, with one effect each, at least two of them; the hero's casting goal ends. The pane, cursor and click stay in the windowed `cast` stage |

## Spell stat effects and body spells (ARC-DEV-4766, viewer rules slice S5)

The missiles' lifecycle (launch, restore, ends), the holds a spell writes and the hero's equipment around a monster body are the shared `AreaSpellMissiles`, `AreaSpellHolds` and `AreaTraitEquipment` (`Arcanum.World`), used by the viewer and the kit.

| Scenario | Retired windowed stage | Asserts |
| --- | --- | --- |
| `QuestScenarioSpellEffectsRealDataTests` (Crash Site) | `spell-effects` | spells 30 and 77 on the hero and 46 and 76 on an NPC add their effects, move the watched stat and a forced END brings every value back |
| `QuestScenarioTraitRulesRealDataTests` (Crash Site) | none (the rule part of `trait-body`, whose drawn bodies stay windowed) | the polymorph flag on the click facts and the throw refusal, Body of Air refusing an attack with line 25, the four elemental bodies taking the worn items off and choosing them again in both END orders |

The stages `summon-flash`, `summon-wall`, `summon-undead` and `created-scenery` stay windowed: they prove the drawn pieces and bodies, the eye candy and scenery animation that time them and the hover pick, none of which the kit runs (0.1 to 0.2 s each).

## The hero's casts (ARC-DEV-4773, viewer rules slice S5)

The game state of the windowed stage `cast`, over the Crash Site and the casting goal shared with the viewer (`AreaHeroCastGoals`). The kit's hero learns no spell: the cast host takes a cast of any spell, and the pane, which offers only the known ones, stays windowed.

| Scenario | Retired part of `cast` | What it asserts |
| --- | --- | --- |
| `QuestScenarioCastRealDataTests` | the hero's turn, the eye candy's timing, the fatigue, damage or resist, the queued cast | a damaging spell (cast twice, the second queued) and a missile spell: the turn, release and end waits at the cast eye candy's action and last frame, each cast paying once, the cast eye candy and its light on the hero while the goal plays and from the saved frame after a load (ARC-MAGIC-6289), the NPC items in the cast host's lookup and item triggers, the missile's one leg |
| (same class) | the script cast by the PC, the weapon's charge | a free script cast plays the same goal and pays nothing; a weapon's spell pays a charge and no fatigue |
| (same class) | the missile and the casts saved and loaded (goal nodes 2 and 3) | each ends after the load as the live one |

`cast` stays windowed for the pane, cursor, click, drawn eye candy and missile, the weapon pane, keys, the inventory-item cast and the maintain and hotkey bars.

## AI objects and route NPCs (ARC-DEV-4733, viewer rules slice S4)

The objects an NPC can fight are read by the shared `AreaAiObjects` (object facts with the busted state, and the object its attack strikes), over the cast host's map (`UseSpells`); `NpcObjectStrikes` lists every NPC strike on an object or a wall.

| Scenario | Retired windowed stage | Asserts |
| --- | --- | --- |
| `QuestScenarioNpcObjectRealDataTests` (town) | `npc-object` | the object's attack event gives a free NPC COMBAT_FOCUS on a scenery or container; its strikes damage it until it breaks; the focus and the attack goal on it are dropped; the hero is not struck |
| `QuestScenarioNpcResidentRealDataTests` (town, `UseResidency`) | `npc-resident` | a route NPC starts a walk and moves three cells in 90 s of game time; after a quick save and load every recorded NPC stands on its saved cell |
| `QuestScenarioAiFightRealDataTests` (Crash Site) | `ai` (ARC-DEV-4742) | a press on an NPC enters combat mode only once its first run attacks the hero; told of the hero's attack the animal walks up and bites; its place is session state; in combat mode it fidgets and uses a skill; the hero strikes it; it and the hero are knocked back; it backs off. The windowed `ai` stage keeps the drawn walk and attack frames, the pick of the moving body, the hover and click on the walked body, the status line, the combat-exit inputs, the pushed ground item and the view's hold on a pushed hero |
| `QuestScenarioAiFollowerRealDataTests` (Crash Site, Virgil) | `ai-follower` (ARC-DEV-4742) | the follower heals the hurt hero with an item, fights the hero's victim, backs off and attacks on order with its acknowledgement, says the near-death line for a hit and a burn step, is cursed into a free NPC the host keeps and can push; a led NPC without a dialog follows. The windowed `ai-follower` stage keeps the drawn attack frames |
| `QuestScenarioAttackCornerRealDataTests` (Crash Site, Virgil; Shrouded Hills) | none | diagonally beside his target Virgil strikes and casts past a thing on the side tile in both rule modes; at a house corner an NPC steps to a free cell and strikes under Steamwoven and stands under Original |
| `QuestScenarioFidgetRealDataTests` (Crash Site; the auto-animator in sector 1695,1317) | `fidget` (ARC-DEV-4743) | the right release of a walking hero in combat mode holds a fidget facing the pointer and the next release leaves combat mode; the timed chain's event falls due within 4 s and lists; an NPC's picked play runs to its last frame; combat mode holds an NPC's fidget and ends it; a Wine drinker hero plays the stunned art, saved and loaded mid-play, and asks its fidget sound; an auto-animator's held run loops |

The fidgets of the kit (`QuestWorld.StartFidget`, ARC-DEV-4743): the chain arms in every frame, the stand ARTs time the plays (`AreaBodyMoveArt.FidgetStand`, the viewer's choice), the hero's fidget nodes and idle restarts run over the AI
host and the right release is `AreaRightRelease`. Differences from the viewer: the fidget cells are centred on the hero's tile (the viewer's on the view's middle, where the camera holds the hero); the kit's hero draws no wielded weapon, so
its combat stand is the bare hands'; an NPC only re-wielded (not walked, not in combat mode) times its play with its own stand; the kit plays no eye candy, so a Wine run is over at its first frame and the scenario picks the hero at once; drawing the stand frames and the stunned pose stays in the windowed `fidget` stub.

## Script stages and NPC doors (ARC-DEV-4734, viewer rules slice S4)

| Retired stage | Scenario | Observation |
| --- | --- | --- |
| `npc-door` | `QuestScenarioNpcDoorRealDataTests` (town sector 1409,1314) | an NPC ordered across a closed openable door, then across a door locked to the hero: opener goals, the door's own run, open at the step, arrival, door open |
| `script-triggers` | `QuestScenarioScriptTriggersRealDataTests` (start map) | admitted tile scripts for the hero and an NPC and admitted written items' use scripts run, none refused; the opening talk is `QuestScenarioOpeningTalkRealDataTests` |
| `script-kill-pc` | `QuestScenarioScriptKillPcRealDataTests` (start map) | altar script 2151 kills the hero, its scheduled call raises and blesses it before the death event; no death cover |

The kit wires what these need and the viewer shares: a script's cast (`WorldAssembly.ScriptCast`; the hero's goes to `HeroCast`, without the casting goal's timing) and add blessing / add curse (`AreaLogbook.BlessingEffect`).

## Talks (ARC-DEV-4422, viewer rules slice S6)

| Scenario | Retired windowed stage | Asserts |
| --- | --- | --- |
| `QuestScenarioTalkRealDataTests` (Crash Site), healer | `healer-talk` | a dialog start by click and by script is refused for a dead hero (the NPC's walk untouched), then for a fighting NPC (can-speak 2, the hero stays in combat mode); with a talk open the second start still ends the walk; the leaderless healer's price is paid and its cast (not free) heals the hero with the talk open; as a follower it casts at once, free of charge |
| `QuestScenarioTalkRealDataTests` (Crash Site), spirit | `spirit-talk` | the talk walk whose target dies reaches the body and opens no window; the corpse's click loots; under spell 56 the click talks (its own dialog with the death-speech script flag, else the default greeting line); when the spell ends it loots again |
| `QuestScenarioHostileTalkRealDataTests` (Thieves Cave) | none (ARC-AI-5477) | the giver of quest 1157, kill-on-sight by its faction (its will-KOS script vetoes that for some heroes), answers a human and a half-orc hero with the race line and no dialog; a dwarf and a halfling talk |

The kit answers the dialog's hero-down and combat-mode questions from the session (`QuestDialogLive`), names the talk partner to the AI host and hands the healer replies the AI host. Click facts for a body and for a dead speaker are the shared `AreaHeroClickFacts`; `QuestWorld.ClickBody` is the viewer's click on a picked body. The greeting's bubble over a corpse is drawing (`TextBubblesTests`).

## Spirits of the story NPCs (`QuestScenarioStorySpiritsRealDataTests`, ARC-SCRIPT-6924)

The called spirits of 18 town and story NPCs, each at its stage of the story: first line, every reply on the way with what it changes, second call. The table is in the [ledger](../research/ledger/ARC-SCRIPT-6924.md). `CalledSpiritScene` (tests) is the hero beside one
NPC over [`QuestAfterDeath`](#parts-srcarcanumpresentationscenario-godot-free): `Talk` is a real click on the body, `Say` gives `reply>node [changes]`, where the changes are the difference of the session, so an effect nobody expected fails too. For these scenes the kit opens the talk a deferred
script call asks for and stops a spell by a script (action 130), as the viewer does.

## Mastery of a college (`QuestScenarioTullaMasteryRealDataTests`, ARC-SCRIPT-6942)

The test in Tulla for each of the sixteen colleges, from the talk with the master over the portal and the test map to the mastery; the table is in the [ledger](../research/ledger/ARC-SCRIPT-6942.md). `TullaMastery` (tests) finds the way itself: it walks what the
hero can reach, takes keys, steps on jump points and opens doors by a spell until the end tile is in reach; only the stones of Conveyance and the hole of Morph are written out. For it the kit got a transfer to a place of the shown window
(`ApplyTransfer` moves the hero and the followers and returns the same world), `TakeJump` (the hero stands on a jump point and takes it; the kit's steps run tile scripts only), the push of a spell (the caster's knockback event starts the slide, as in the
viewer) and the script of a used scenery.
