# Game rules still in the Godot viewer, and a plan to move them out (ARC-RES-4343)

Research only: no code moves. Issue [#4343](https://github.com/Simarglok/arcanum-steamwoven/issues/4343), parent epic
[#3543](https://github.com/Simarglok/arcanum-steamwoven/issues/3543). It continues [MIG15](../architecture/world-hosts.md) (the Core
hosts into `Arcanum.World`) and the #4292 refactor (`WorldAssembly`, `AreaFrameDriver`, `HeroAdapter`, `AreaDialogFlow`,
`AreaCompanionBodies`, `AreaPcOverlay`, `AreaScriptHooks`, `AreaAiAssembly`).

**Inventoried commit: `5450f7117` (`origin/main`, 2026-12-10).** The script-engine lane (#4395, #4396, #4397, #4094) changes
`Arcanum.Scripting`, `Arcanum.World` and `Arcanum.Session` item-script code while this is read; rows that name those files may
shift. Line counts are `wc -l` of `*.cs` files (`.uid` files not counted).

**Method and its limits.** Eight sweeps over `tools/terrain-viewer/Godot` (by file-name order, about 15k lines each) and two over
`tools/terrain-viewer/Core` (about 10k each) read class and method signatures and short ranges, not whole files. File totals are
exact. **Rule-line figures are estimates** (rough, from method ranges); "rule" here means *a decision about game behaviour that
could run without Godot*, including thin glue that decides (which refusal, which branch) and then calls a Godot-free host. Method
names below are the ones the sweeps named; the first step of each slice is to re-read its rows at the then-current main.

## 1. What the viewer is made of

| Part | Files | Lines | Of which smoke stages, probes, self-tests | Rule or decision (estimate) | Drawing, window, input, kit, glue |
|---|---:|---:|---:|---:|---:|
| `tools/terrain-viewer/Godot` | 520 | 119 804 | about 53 700 (45 %) | about 8 800 listed by the sweeps, up to about 10 000 with the small unlisted ones (7-8 %) | about 57 300 (48 %) |
| `tools/terrain-viewer/Core` (Godot-free) | 133 | 19 656 | headless quest kit 1 256, QA and tools 2 867 | about 400 (2 %) | layout, art, HD kit, glue, text |
| `src/Arcanum.Godot` (HD review viewer stub) | 13 | 3 774 | — | none | own project, not the game |

Findings that shape the plan:

1. **Almost half of the viewer's Godot code is smoke.** Rules are 7-8 %. The windowed smoke time is therefore not mostly "rules in the
   viewer": most stages drive the viewer as a black box. Moving a rule out helps a stage only when the stage can then be rewritten as a
   headless test over the hosts (the quest kit does this already for `QuestWorld`).
2. **What is left is mostly decision glue over Godot-free hosts**, not engines: `TerrainViewerAi.cs` forwards script hooks,
   `TerrainViewerAttack.cs` gates clicks, `AreaInventory.cs` chooses outcomes and messages. The lift is "move the decision and its
   facts record into `Arcanum.Session` or `Arcanum.World`, leave a call".
3. **`Core` is nearly clean after MIG15**: one pure rule (`AreaHeroWeaponLoss`, 25 lines) and about 375 rule-like lines (town notes and
   waypoints, weapon speed, calendar, `HeroSave`, open-refusals).
4. **`Arcanum.Godot` is not the game**: it is the HD-review viewer, its own project with its own Godot scene (ADR below).

### 1.1 Parts marked "drawing, window, input, kit" (they stay)

| System | Files (Godot unless noted) | Lines | Class |
|---|---|---:|---|
| Smoke stages, probes, self-tests, capture, soak | `*Smoke.cs`, `*Test.cs`, `SelfTest`, `SmokeStage*`, `Soak`, fixtures; plus about 800 smoke lines embedded in `Companions`, `CreatedCritters`, `CreatedObjects`, `App`, `Area`, `OwnerQa` | about 53 700 | smoke (stays; shrinks with the slices) |
| Drawing primitives and art views | `AreaArt*`, `*ArtView`, `AreaDrawItem`, chunk and texture caches, `TerrainCanvas*`, `TerrainTextureCache`, HUD views, overlays, `Relight`, eye candy and body drawing | about 20 000 | drawing |
| Windows and panels | `*Panel.cs`, `AreaGameBarPanel`, `LauncherPanel`, QA and bug-report panels, `AreaMainMenuPanel` (windows only; their decisions are in 2) | about 11 500 | window |
| Input | `World.cs` key dispatch (about 210), `AreaInventoryGridArea` press handlers (about 240), camera, controllers, edge scroll, held mouse, stick | about 2 300 | input |
| HD kit and art loading | `AreaKit*`, `SteamwovenKit*`, `InterfaceHd`, `HdOptimizedStore`, `*Art.cs`, `WornBody`, hero body art; Core `HdFrame*`, `Hd*Pack*`, `SteamwovenKit*`, `HeroBodyArt` | about 7 000 | kit |
| Audio playback, launcher, settings stores, platform | `Audio*`, `ViewerAudioBackend`, `LauncherPanel*`, `GameFolder`, `ViewerSettings*`, `MetalHud`, `HiddenWindowDrawKeeper` | about 3 500 | glue (process, IO, platform) |
| Layout geometry (Core) | `SteamwovenHud`, `SteamwovenWindowZone`, `AreaWorldMapArt`, `CameraPolicy`, `AreaUiScale`, bar and panel layouts | about 3 800 | layout; could move to `Arcanum.Presentation` but owns no game rule (no value to the smoke goal) |
| Headless quest kit (Core/Scenario) | `QuestWorld`, `QuestActions`, `QuestHeroLive`, `QuestDialogLive` … | 1 256 | kit; the tool every slice below tests through |
| QA, telemetry, bug report, diagnostics | `OwnerQa`, `BugReport`, `SessionWatchdog`, `PerfOverlay`, `DiagnosticGridActor` | about 2 900 | tool |

Figures in this table are rounded sums of the sweeps' per-file classes. They do not add up to the totals of the first table: about
13 000 lines are mixed files whose non-rule part the sweeps counted as glue, window or drawing, and the sweeps classed some files
differently at the edges (for example embedded smoke code).

## 2. Inventory of rule or decision parts, by system

`Lines` is the file's size; `Rule` the estimated rule-bearing part. Target projects: **World** (`Arcanum.World`, runtime hosts),
**Session** (`Arcanum.Session`, the one session owner and its decisions), **Pres** (`Arcanum.Presentation`, window models and text
decisions), or **Godot** (stays, with the reason). Names are `Godot/TerrainViewer<name>.cs` unless a path is given.

### 2.1 Map change, travel, transitions

| File | Lines | Rule | Methods holding the decision | Target |
|---|---:|---:|---|---|
| `ChangeOfPlace` | 364 | 230 | `RequestMapChange`, `SubmitMapChange`, `ProcessNpcChangeOfPlace`, `MapListedNow`, `RefuseLanding`, `RefuseMapChange`, `ResumeMapChange`, `PlaceArrival`, `BodylessArrivals`, `LandingHost` | Session |
| `AreaTransition` | 541 | 110 | `ProcessAreaTransition`, `UseApproach`, `ApproachCell`, `NewSessionSeed`, `NewSessionThrowsGamblingRoll` | Session (camera and ambient rebind stay) |
| `AreaMapTransfer` | 857 | 150 | `StartMapTransfers`, `TryAreaMapUse`, `UsableFrom`, `DescribeMapUse`, `EventRun`, `NoteScriptCreations`, `QueueCreationNotice`, `TakeTeleportedMarks` | Session / World |
| `AreaMapStream` | 561 | 40 | `Beyond`, `ProcessAreaMapStream`, `StreamHeld` (when to re-window around the actor) | World (window policy; async load stays) |
| `TransitionScreen`, `Teleport*`, `Movement` | 175, 227, 127 | 25, 5, 90 | `RunTransitionStep`, `EndSpellRunsLeavingMap`, `SaveGoesBeforeTeleport`, `TakeRandomMovement`, `RelocateNpcAlongPath`, `RelocateHeroAlongPath` | Session |
| `LedMapNpcs` | 73 | 55 | `LedMapNpcEntities`, `LedMapNpcTemplates`, `SyncLedMapNpcCompanions` | Session |
| `AreaWorldMap` | 638 | 40 | `RevealWalkedTownMapCell`, `RecordTownNotes` | Session |
| Core `AreaTownNotes`, `AreaTownWaypoints` | 174 | 110 | note capacity and flag rules, waypoint caps and path-test refusals | World (note list), Session (waypoints) |

### 2.2 Items, inventory, containers, barter

| File | Lines | Rule | Methods | Target |
|---|---:|---:|---|---|
| `AreaInventory` | 825 | 330 | `HealCritter`, `ArmLockpick`, `RepairItem`, `WearItem`, `TakeOffItem`, `ActOnInventoryTarget`, `TryAreaInventoryClick`, reach checks | Session (outcome to message), Pres (click reach) |
| `AreaItemUse` | 233 | 190 | `UseHeroItem` gate and refusal texts, `UseNotReady`, `StepText`, `DropToGround`, `DropRefusal`, `HeroItemUse` adapter | Session |
| `AreaHeroDollMoves` | 322 | 125 | `TakeWearFromHolder`, `WearHeroItem`, `GiveToHolder`, `BarterWearDrop` | Session |
| `AreaContainerLoot`, `AreaContainerPick` | 257 | 140 | `OpenContainerContents`, `OpenBody`, `LootUseScript`, `ContainerUnlockScript`, `PickContainer`, `AiPickLockTarget` | Session |
| `AreaQuantity`, `AreaInventoryPanel` | 183, 633 | 100, 55 | `MoveQuantity`, `TakeStackFromBody`, `DropStackToGround`, `DropGoldToGround`; the quantity prompt sequencing | Session / Pres |
| `AreaBarter`, `AreaItemService`, `AreaShopBarter` | 461, 172, 244 | 120, 50, 70 | `Trade`, `BarterModel`, `BarterDrop`, `BarterGambleEntered`, `OpenItemService`, `OpenShopSession` | Session |
| `ItemAiming`, `Hotkeys`, `HotkeyHover` | 285, 243, 189 | 130, 140, 100 | `ItemAimUse`, `ApplyItemAim`, `ActivateHotkey`, `ActivateItemHotkey`, `WearFromHotkey`, `ExamineAllows`, `DescribeItem` | Pres / Session |
| `HeroUse`, `GroundItems`, `AreaReading` | 160, 284, 253 | 90, 50, 35 | `StartUseClick`, `ProcessUsePending`, `ApplyUse`; `HeldItemBroke`, `ItemBreakMayDestroy`; `ReadItem` | Session |
| `AreaDisarm`, `Traps`, `AreaPickPocket` | 95, 223, 276 | 70, 75, 80 | `PerformDisarm`, `HeroTrapWalkCheck`, `NoteTrapSteps`, `RunCompanionTraps`, `StartPickPocket`, `ProcessPickPocketPending` | Session / World |
| Core `AreaItemWindowLines`, `AreaHeroWeaponLoss` | 243, 25 | 12, 25 | `WeaponSpeed` (next to `EquipmentRules.AdjustMagic`), `TookStruckWeapon` | World |

### 2.3 Combat, hero state, throwing, stealth

| File | Lines | Rule | Methods | Target |
|---|---:|---:|---|---|
| `Attack` | 1 489 | 420 | `AttackCritterClick`, `AreaObjectAttackClick`, `RunObjectAttackHit`, `FinishObjectHit`, `HeroStunned`, `HeroAttacksBack`, `HeroAttackApproachTile`, `StrikeBlocker`, `StrikeWall`, `HitCritter`, `FinishCritterHit`, `SyncAreaAwards`, `LevelAreaFollowers`, `ApplyMissedAreaLevels` | Session, with the hero attack goal state machine in World |
| `HeldThrow` | 635 | 240 | `PerformHeroThrow`, `TryDefaultThrow*`, `BeginThrowSwing`, `RestoredThrow`, `HeldThrowStruck` | Session (cursor stays) |
| `CombatMode`, `AutoSwitch`, `TurnBased` | 203, 61, 311 | 70, 60, 150 | `ToggleCombatMode`, `ObserveCombatRunSteps`, `LeaveCombatMode*`, `HeroWieldBest`, `HeroStepCharge`, `ChargeHeroAction`, `ProcessTurnBasedRound`, `RunTurnBasedStep` | Session |
| `HeroKnockdown`, `HeroDeath`, `Stealth`, `StickWalk` | 166, 429, 39, 82 | 110, 70, 8, 40 | `ProcessHeroKnockdown`, `HeroMayGetUp`, `AnswerHeroDeath`, `StartCredits`, `DeadHeroSave`, `StealthAllowsRun`, `ApplyStickWalk` | Session; stick intent to Pres |
| `Projectiles` | 971 | 600 | `CrossTile`, `TurnBack`, `BoomerangReturned`, `Strike`, `NpcShotOnObject`, `StruckEnd`, `RunShotEndScripts`, `FireShotEnd`, `AiLaunchShot`, `AiFlyShot`, `AiLaunchThrown` | World (next to the projectile host); draw and sound stay |
| `SceneryAnimation` | 186 | 50 | `EndDestroyedObjectRuns`, `InterruptBrokenObjectRuns`, `RetryPendingRunEnds`, `DropDestroyedSceneryLoops` | World (`AreaSceneryHost`) |

### 2.4 Spells and scripts

| File | Lines | Rule | Methods | Target |
|---|---:|---:|---|---|
| `SpellCast` | 1 064 | 600 | `HeroBeginCast`, `HeroCastActionFrame`, `HeroReleaseCast`, `ReleaseSpellGoal`, `EndSpellGoal`, `StartQueuedSpellGoal`, `ActivateSpell`, `SpellTargetApply`, `CastSpell`, `CastByScriptAsHero`, `RefuseSpellGoal` | Session (cast goal and queue; `SessionSpellCaster` exists); target-mode state to Pres |
| `SpellMissiles`, `SpellHolds`, `Trait`, `ThrownItems` | 278, 43, 69, 66 | 120, 35, 35, 45 | `LaunchSpellMissile`, `ProcessSpellMissiles`, `TakeHoldEvent`, `HeroHolds`, `StripHeroItems`, `ChooseHeroItems`, `RunThrownItemScript` | World / Session |
| `Ai` | 1 196 | 600 | script veto and hooks: `AiCatchingThief`, `AiWillKos`, `DamageByScript`, `ScriptDamageAftermath`, `TakingDamageGoesOn`, `RunArmourScripts`, `RunHitScripts`, `RaiseGoesOn`, `RunItemDropScript`; kill, heal, vitals by script; `ProcessAreaAi` dispatch; `AiHit`, `AiThrow`, `AiCastReleased`; `BuildAiScene` | Session (script decisions), World (dispatch) |
| `GuardWitnesses`, `Encounters` (`AreaEncounters`) | 80, 85 | 75, 35 | `WitnessesOf*`, `AiGuardCatchingThief`, `HandleEncounterNotices` | Session |

### 2.5 Companions, dialog, created objects

| File | Lines | Rule | Methods | Target |
|---|---:|---:|---|---|
| `Companions` | 802 | 230 | `TransferFacts`, `BodylessFollowers`, `DriveAreaCompanions`, `ReportCompanionLoyalty`, `SpeakerPresent` (about 420 more lines are smoke) | World (`AreaCompanions`) / Session |
| `CompanionOrders`, `FollowerComments`, `FollowerSkills` | 413, 111, 106 | 120, 90, 60 | `IssueAreaOrder`, `FollowerMenuChosen`, `TryPendingOrder`, `SayFollowerLine`, `HandOverLockpick`, `DisarmByFollower` | Session (menu to Pres) |
| `Conversation` | 486 | 150 | `TryAreaTalk`, `CancelTalkApproach`, `RequestTalkDialog`, `ProcessConversationEnd`, `AdmitCompanion`, `NearestTalkable` | World (`AreaDialogFlow` is already there) |
| `AreaConversationPanel`, `OrderLine` | 648, 180 | 45, 40 | `ChooseToken`, `ShowNpcLine`, `IsWindowEnd`; `AcceptOrderLine`, `HeroSpeechState`, `SleepFilter` | Pres |
| `CreatedCritters` | 527 | 190 | `SyncCreatedCritters`, `QueueCreatedInventory`, `DrainEncounterDestroys`, `SyncCreatedCompanions` (about 255 more lines are smoke) | World |

### 2.6 Time, light, sleep, saves, menus, windows, messages

| File | Lines | Rule | Methods | Target |
|---|---:|---:|---|---|
| `AreaLighting` | 707 | 170 | `TickAreaClock` ordering (sleep, encounters, hour change, rest dark), `NpcCarriedLights`, `TickUnlitFrame` | Session (tick order), World (carried light) |
| `AreaSleep`, Core `AreaGameClock` | 363, 203 | 90, 15 | `BedScriptAnswer`, `ApplyBedUse`, `RestFacts`, `CombatExitFacts`, `RestJump`; moon phase and calendar arithmetic | Session; World clock |
| `AreaQuickSave`, `AreaSaveList` (Core and Godot), `AreaOptions` | 664, 495, 217 | 75, 25, 90 | `SettleScriptWorkForSave`, `QuickBusyReason`, `HeroSave`, `Summary`, `ApplyOptionChange` | Session |
| `AreaMainMenu`, `AreaEarlyMenu`, `AreaCreationEditor`, `AreaFate` | 1 167, 405, 327, 164 | 350, 120, 60, 40 | `StartNewGame`, `NewGameRefusal`, `BeginSceneFlow`, `MainMenuCommand`, `DeferMenuCommand`, `LoadSaveSceneFlowAsync`, `ToggleFate` | Session (start and scene-flow state machine as a pure flow) |
| `InterfaceModes`, `AreaGameBar`, `LevelMessages`, `Movies` | 347, 307, 264, 321 | 70, 120, 110, 60 | `WindowCanOpen`, `WindowRefusedForHero`, `RunBarButton`, `BarWindow`, `ShowLevelUps`, `FlushItemRefusalMessages`, `MovieRefusal`, `MovieTable` | Pres |
| `AreaHover`, `AreaHoverWindow`, `AreaCombatHud`, `AreaFloaters` | 345, 233, 161, 354 | 160, 60, 70, 110 | `HoverAction`, `PressPickSpared`, `HoverCritterFacts`, `RefreshCombatHud`, `Float*`, `TickCasterDamage` | Pres (`HoverAction` as a pure function over facts) |
| `World.cs` click and grid advance | 1 430 | 150 + 190 | `WorldRouteClick`, `WorldRouteClickMode0`, `AdvanceWorldGrid`, `PublishWorldAdvance` | Pres (click to intent), Session (advance) |
| `SoundCallers` | 209 | 40 | `AiAlertedSound`, `PlayNpcFidgetBark`, `PlayNpcAttackBark` | Pres |

About 1 000 more rule-like lines are small (a method or two each: logbook and fate-window refusals, schematic open-refusals,
`AreaHoverWindow` alignment bands, `StatLines`, `WeaponBar` toggle, `MapNoteEntry`, `AreaRoofs` follow, `Gait`, `BarLights`) and are not
listed row by row; each slice's first step re-reads the files of its system and lists them.

**Stays in Godot, with the reason.** Click and key reading, picking, cameras (input); drawing of bodies, effects, art; window
placement; HD kit and art loading; audio playback; launcher, process and IO; async load and swap. None owns a game decision.

## 3. Smoke stages and their time

Source: the run queue's `smoke-stages.jsonl` (the stage-time lines of ARC-DEV-399) read from the main checkout's queue folder
(read only). Median of recorded runs, `n` runs. The stage times add up to about **1 350 s (22.5 min)** over 112 stages; each viewer
process adds about 6 s outside the stages and the complete run starts about twenty of them. Three stages are about half of it:
`container-click` 333 s (n=9), `walk` 209 s (n=16), `census` 114 s (n=9).

| Stage | Median s | Stage | Median s | Stage | Median s |
|---|---:|---|---:|---|---:|
| container-click | 332 | death | 30 | encounters | 6.9 |
| walk | 209 | item-aim | 22 | follower-home | 6.5 |
| census | 114 | inv-carry | 13 | saved-runs | 6.5 |
| slides | 89 | npc-throw | 13 | transfer | 5.7 |
| map | 85 | movies | 10 | npc-shot | 5.7 |
| npc-door | 75 | relight | 9 | scene | 5.6 |
| talk-teleport | 71 | take-return | 8 | worldmap | 5.4 |
| bar | 47 | report | 8 | ai-cast | 5.3 |
| ai-cast-pass | 37 | resources | 7.6 | the other 86 stages | under 5 each |

What a stage proves decides whether it can go headless. A stage that reads pixels, plays media or checks the window (`slides`, `movies`,
`map` pixel samples, `relight`, `hd-text`, `perf`, `resources`, `menu` art, `worldmap` drawing, `report`) stays windowed: about 250 s of
the 1 350. A stage that drives game state through the viewer and then reads game state back is a candidate.

## 4. Migration plan

Order is by windowed time freed per slice, then by risk. Each slice is one bounded PR (or two) in the Definition of Ready sense: at
most three components, moves decisions behind a narrow `I…Live` or facts record (the MIG15 recipe), and adds the headless scenario
or unit test that replaces the stage. A stage is **retired** only when its headless test asserts the same observation; a smoke that
also proves drawing is kept as a one-assertion windowed stub or left in the `complete` run. The stage-to-slice mapping is from stage
names and the sweeps' notes; each slice's first step confirms it by reading the stage.

| Slice | Content | Target | Stages that become headless (median s) | Freed s | Risk |
|---|---|---|---|---:|---|
| **S0** | Census without the viewer: open every catalogue map through `AreaLoadOperation` and `WorldAssembly` in the quest kit; no rule moves | kit, `tests/Arcanum.TerrainViewer.Tests` (opt-in real data) | `census` 114 | 114 | Load failures in texture or art preparation are not seen; keep a windowed sample (3 maps) |
| **S1** | Container, inventory, item use, loot, barter, doll and hotkey flow (2.2) | Session + Pres | `container-click` 332 (sample is about 120 s of it), `item-aim` 22, `inv-carry` 13, `take-return` 8, `doc-bank` 2.8, `creature-item` 2.9, `inv-ui` 1.4, and about ten stages under 1 s each (`inv-arrange`, `loot-room`, `loot-worn`, `container`, `barter`, `junk`, `disarm`, `pickpocket`, `altar`, `plants`) | about 385 | Largest. Click as the player does includes picking: the headless version drives `ObjectClickRequest`; the pick itself keeps one windowed sample |
| **S2** | Map change, homecoming, transfer, stream window policy (2.1) | Session + World | `talk-teleport` 71, `teleport-follow` 4.7, `follower-home` 6.5, `follower-far` 4.9, `transfer` 5.7, `stream` 4.8, `roundtrip` 1.9, `debug-travel` 4.1, `encounters` 6.9, `walk` 209 (the route through window moves) | about 120 plus about 150 of `walk` | `walk` mixes routing with drawing the moved window; headless covers the move decisions and the route, not the drawing. The `AreaTransition` seed and companion-carry rules are original-behaviour code (`Arcanum.exe` read first) |
| **S3** | Hero attack, combat mode, throw, knockdown, death, stealth, traps, turn-based (2.3) | Session + World | `death` 30, `npc-throw` 13, `npc-shot` 5.7, `knockdown` 4.2, `ranged` 1.6, `turn-based`, `ai-turn-based`, `weapon-hit`, `critter-fall`, `grenade`, `route-barrel` 4.5, `scene` (death part) | about 70 | Changes original-game mechanics: Opus review ([review model](../workflow/tasks.md#review-model)), oracle runs where the function has one |
| **S4** | AI script hooks and damage, guard witnesses, scenery runs, projectiles (2.3, 2.4) | Session + World | `ai-cast-pass` 37, `ai-react` 4.1, `npc-object` 3.6, `npc-door` 75 (counted in full; only its door part is rule), `script-kill-pc` 1.9, `script-triggers` 1.3, `ai`, `ai-follower`, `npc-resident` 2.2, `fidget` 4.8 | about 130 | Overlaps the script-engine lane's files (`Arcanum.Scripting`/`World` item scripts): start after #4395-#4397 merge |
| **S5** | Spell cast goal and queue, missiles, holds, traits (2.4) | Session + World | `cast` 3.4, `ai-cast` 5.3, `cast-multi`, `spell-end` 2.4, `spell-effects`, `trait-body` 3.6 (art part stays), `summon-*`, `created-scenery` | about 20 | Spell mechanics are original behaviour; small time gain, do after S3 |
| **S6** | Companions, orders, dialog flow, created critters (2.5) | World + Session | `companion-click` 2.3, `kerghan-talk` 1.4, `healer-talk` 1.3, `spirit-talk`, `created-critter`, `script-critters` | about 10 | Largest part already runs in the quest kit (#4298, #4328); mostly deleting smoke duplicates |
| **S7** | Menus, new game and save flow, options, game-bar button rules, interface modes (2.6) | Session + Pres | `bar` 47, `menu` 3.9, `saved-runs` 6.5, `save-resume`, `options`, `opening`, `premade` | about 60 | `bar` and `menu` also read pixels; headless covers the button decision tables, the windowed stub keeps one drawing check |
| **S8** | Time, light, sleep and rest tick order; messages, hover and floater decisions, movies table (2.6) | Session + Pres | `sleep`, `bed`, `bed-blow`, `hover`, `floaters`, `life`, `level-up` messages | about 5 | Low; do last or fold into the others |

Freed windowed time if every slice lands, as a soft upper bound (a stage may keep a one-assertion windowed stub, and about 280 s of it is `walk`, `bar` and `npc-door`, which also read drawing and may stay partly windowed): about 1 050 s of
1 350 s (78 %), mostly from S0, S1, S2 (walk) and S4; the remaining 250 s are the drawing stages of section 3. S0 and S1 alone free
about 500 s (37 %) and S0 needs no rule move. Every slice also removes the smoke code it retires (up to about 20 k lines
of the 53 k in total).

**S2 status (ARC-DEV-4418, PR for slice S2a).** The stage reading found the plan's mapping too coarse: `talk-teleport` (71 s) is mostly the hero's teleport under every window and menu (inventory, barter, loot, Esc, options, save and load lists), which is the viewer's
interface stack, so it stays windowed; `roundtrip`, `stream` and `walk` prove the window centre and the drawn window, `debug-travel` and `encounters` drive the world-map panel, `teleport-follow` and `follower-far` check portraits and drawn bodies, and the
fade half of `transfer` counts black frames. Slice S2a moves the map-change decisions (`ChangeOfPlace` hosts, transfer facts, NPC ping, teleported marks) into `Arcanum.World` (`AreaMapChange`), gives the kit `QuestWorld.ApplyTransfer`, adds headless twins of the game-state half of
`talk-teleport` and `roundtrip` (the stages stay windowed, #4446 and #4447), replaces `follower-home` with a headless test and cuts the windowed stage to the visitor's barter window. The rest of S2 is split into the issues listed under #4415.

**S2 status, slice S2b-1 (ARC-DEV-4445).** The `walk` figure of 209 s is the full route of the complete run (`--all`, 9 runs on 2026-12-10); a PR run walked a sample of 10 moves in 33 s. S2b-1 moves the window-move decisions (`AreaMapStreamPolicy`) and the route steering (`AreaWindowRouteSteer`) into `Arcanum.World`, walks the sample headless (`QuestScenarioWindowWalkRealDataTests`, 19 s) and cuts the windowed stage to one drawn window move (33 s to 4 s). **Slice S2b-2 (ARC-DEV-4490):** the full route (88 sectors, 71 moves) is a second headless test (about 99 s with the plan) and the windowed `walk` is the one-move stub in every run, `--all` and complete included; about 209 s freed from each complete/daily run.

**S2 status, slice S2c (ARC-DEV-4446).** The window state (`AreaMapWindow`) and the rule of the AI host's life across window moves (`AreaAiHostSlot`) move into `Arcanum.World`; the kit's `QuestWorld.StreamWindow` rebinds the standing host, and headless tests assert the arrival in the window centre, one build with a rebind per move and the carried session. `stream` walks to one window move instead of three and keeps the drawn, sound, view and cursor checks; `roundtrip` keeps the trip and the drawn window (its two loads are what it costs).

**S2 status, slice S2d (ARC-DEV-4447).** The decision table of the hero's script teleport against the interface (what closes or stays on a same-map or other-map move, in which order, what the ping waits under, what the Esc menu and save list carry across the load) moves into `Arcanum.World/ChangeOfPlace/AreaHeroTeleportInterface`, tested headless for every window and menu kind (`AreaHeroTeleportInterfaceTests`); the viewer's `LeaveInterfaceForHeroTeleport`, `ScriptTeleportHeld`, `CarryMenuSurfacesAcrossLoad` and `NoteTeleportUnderSaveList` call it. `talk-teleport` runs the inventory window (barter and loot dropped: the closers of those two in the real viewer and their panels' put-back are covered only by the model's table, the viewer wiring `CloseForHeroTeleport` is proved for the inventory only) and the options screen over another map (the Esc menu carried and restored); the save window now takes a same-map teleport only (its carried-across-load restore path, with the rows kept and the preview at the save of another map, and the load of a save made on another map are no longer run). The stage ran about 70 s before and about 34 s after (the dialog teleports, one window, the Esc menu on another map, the question waits, the save and the load that drops a waiting teleport stay).

**S2 status, slice S2e (ARC-DEV-4448).** `encounters` and `debug-travel` go headless: the place of a roll (`AreaEncounterSites`) and what a fired roll does to the windows (`AreaEncounterAftermath`, with the count of fired rolls, the last notice and the world map's 4,000 ms lock) move into `Arcanum.World`; the kit runs the event, the journey and the debug Teleport's landing (`QuestScenarioEncountersRealDataTests`, `QuestScenarioDebugTravelRealDataTests`, [quest scenarios](../workflow/quest-scenarios.md)). The windowed `encounters` is 0.5 s (7.1 s before), `debug-travel` 2.7 s (4.1 s before): about 8 s freed. The companion part (`transfer`, `follower-far`, `teleport-follow`, about 8 s) is filed as #4527.

**S2 status, slice S2f (ARC-DEV-4527).** The companion part of `transfer`, `follower-far` and `teleport-follow` goes headless: the world map's landing (`AreaMapChange.Land`), the teleport mode's pick (`AreaSpellTeleport.Pick`) and the bodies of the led map NPCs (`AreaLedMapNpcBodies`) move into `Arcanum.World`, and `QuestScenarioCompanionCarryRealDataTests` ([quest scenarios](../workflow/quest-scenarios.md)) asserts the carry, the visitor's talk, gift, fight and body read, the led NPC and the quick loads. The windowed stages keep the drawing, the viewer's click and portrait paths, the fade frames, the load screens and the Travel button: about 5 s freed (`transfer` 5.6 to 3.5 s, `follower-far` 5.2 to 3.4 s, `teleport-follow` 5.0 to 3.6 s).

**S3 status (ARC-DEV-4419, slice S3a: `death`).** The stage reading found that the death state machine (`AreaHeroDeath`, `Arcanum.World`) already had 17 headless tests, so the windowed `death` stage (30.1 s median) was the game state around it plus the drawing. The game-state half is now the opt-in `QuestScenarioHeroDeathRealDataTests` (`DAT_ROOT`; the quest kit's `QuestDeathHost` over the world's session, the installed slide table and picture bytes, real saves in a temporary library, the real quick load): the 5 s count, the default slide with its 800 × 600 picture and voice, the box offering this hero's save although another hero's is newer (the choice is `AreaSaveList.DeadHeroSave`, called by the viewer's death host and by the test), Yes loading a living hero, the loaded hero dying again, and the Original setting's decision to reset without a box on Escape (the reset's effects and the Escape key's mapping stay the viewer's, covered by the `slides` stage and the key tests). The stage stays as a stub of one death (14.7 s on 2026-12-11, 15.4 s freed): the fall animation, the picture and box drawn, Yes lit and clicked, the sounds and the cover's frozen frame. Measured on clean main the same day: `knockdown` 5.9 s, `ranged` 2.3 s and `turn-based` 1.1 s pass (the earlier "failed runs only" note was stale). `critter-fall` (1.3 s), `ai-turn-based`, `grenade` and `weapon-hit` (0.2-0.3 s each) stay windowed: too little time to repay a move. The rest of S3 is filed: (a) the projectile host to World with `npc-throw` 13.2 s, `npc-shot` 5.9 s and `route-barrel` 4.6 s headless (about 23 s) is [#4515](https://github.com/Simarglok/arcanum-steamwoven/issues/4515); (b) `knockdown`, `ranged`, `turn-based` headless (about 9 s) is [#4516](https://github.com/Simarglok/arcanum-steamwoven/issues/4516).

**S3 status (ARC-DEV-4515, slice S3b: the projectile host, `npc-throw`).** The projectile rules (the launches of an NPC's arrow, bullet and thrown item, the tile left, the strike of an NPC's shot, the ends of a flight with the thrown item's landing and the weapon's scripts, the boomerang's turn and return, the line-of-fire assembly) moved from `TerrainViewerProjectiles.cs` (971 to 522 lines) into `AreaProjectileFlights` and `AreaLineOfFireNow` (`Arcanum.World`, over the narrow `IProjectileLive`); the viewer (`ProjectileLive`) and the kit (`KitProjectileLive`) are the host programs, the hero's own strike and its boomerang response stay the viewer's (`HeroStrike`). `npc-throw` (13.2 s median) is now the opt-in `QuestScenarioNpcThrowRealDataTests` (`DAT_ROOT`) plus a windowed stub of one throw (1.3 s). The stage reading found `route-barrel` is no projectile stage at all (the hero's walk to a barrel and the loot window; its game state is the route and the container reach), so it is not part of this slice, and `npc-shot` (6.2 s) and `creature-item` (3.6 s: its throw is the hero's, which the kit has no attack for) stay windowed (issues #4550 `npc-shot`, #4551 `route-barrel`, #4552 the hero's side of the host with `creature-item`, `grenade` and `ranged`).

**S3 status (ARC-DEV-4550: `npc-shot`).** The game state of `npc-shot` (the hit and miss shots of a real archer, the bow's end scripts, the arrow that strikes the object stopping its way, the NPC's boomerang) is now the opt-in `QuestScenarioNpcShotRealDataTests` (`DAT_ROOT`, about 10 s) over the kit; the windowed stage is a stub of one arrow launched, drawn and ended.

**S3 status (ARC-DEV-4551: `route-barrel`).** What the hero's click and goals make of an inventory target (its class for the click rules, the goal's cell and use range, the approach cell, an item's stand tile) moved out of `TerrainViewerHeroRuns.cs` and `TerrainViewerHeroRequests.cs` into `AreaInventoryApproach` (`Arcanum.World`), which the kit calls too; the kit's hero now walks to a clicked container and opens it (`QuestWorld.ClickContainer`), and its steps pass living critters as the viewer's do. The stage is retired for the opt-in `QuestScenarioRouteBarrelRealDataTests`; no windowed stub, since the viewer's use port and safe point are driven by `container-click`, which still picks by pixels.

**S3 status (ARC-DEV-4516: `knockdown`).** The knockdown machine (`AreaHeroKnockdown`) was already in `Arcanum.World`; its drive over the session (rebase, dying animation, forced fall, stun and fidget poses, the turn-based get-up charge, the
stun goal's end) moved out of the viewer into `AreaHeroKnockdownHost` (over `IHeroKnockdownLive`, live sides in the viewer and the kit). The game state is the opt-in `QuestScenarioHeroKnockdownRealDataTests` (`DAT_ROOT`, four tests, about 15 s); the
windowed stage is a stub (5.9 s median -> 0.4 s). `ranged` and `turn-based` are not part of it (`ranged` is [#4725](https://github.com/Simarglok/arcanum-steamwoven/issues/4725), blocked by #4552; `turn-based` is below).

**S3 status (ARC-DEV-4726: `turn-based`).** The decisions of `TerrainViewerTurnBased.cs` and `TerrainViewerCombatMode.cs` (the turn-based toggle, E, the round's frame and event, the step, action and attack charges, the pending cost, the
combat-mode toggle, the right release, the leaves for a dialog, the world map and a map change, the combat-run charge) are `AreaHeroCombatHost`'s (over `IHeroCombatLive`, live sides in the viewer and the kit), the round's scan and
facts `AreaRoundScan`'s and the weapon auto switch's conditions `AreaHeroAutoSwitch`'s (all `Arcanum.World`). The game state is the opt-in `QuestScenarioTurnBasedRealDataTests` (`DAT_ROOT`, about 10 s); the windowed stage is a stub of the drawn combat interface. ARC-DEV-4800: the hover's action-point preview is `AreaHeroCombatHost.PreviewHover` (asserted headless next to an NPC; ARC-DEV-4809: it takes the hovered object's row and measures to where it stands, `AreaLiveCell`, asserted with a moved NPC), and the stub also reads one attack's charge, since the viewer's attack start is Godot code.

**S3 status (ARC-DEV-4552: the hero's side, `creature-item`).** The hero's held throw, shot flight, strike and returned-boomerang response are `AreaProjectileFlights`' (`AreaProjectileHero.cs`), and the quest kit throws through goal 37. `creature-item` is headless (`QuestScenarioCreatureItemRealDataTests`, median 3.8 s freed); its drawn-companion assertion moved into `created-critter`. Still windowed: `grenade` and `ranged` (#4725, unblocked by this).

**S3 status (ARC-DEV-4725: `ranged`, first slice).** What the hero's blow strikes on the ranged path (the line of fire to the aimed object and what its blocker is) is `AreaHeroStrikes`' (`Arcanum.World`), called by the viewer and the kit.
The stage's critical-hit and line-of-fire parts are the opt-in `QuestScenarioHeroStrikeRealDataTests` (`DAT_ROOT`); the stage keeps the object attack (with the Shift and wall legs) and the ranged shot, both waiting for the hero's attack goal and hit outside the viewer.

**S3 status (ARC-DEV-4762: `ranged`, shot legs).** The hero's attack on a critter runs in the kit (`QuestWorld.AttackCritter`, `LentMissileArt`, the pre-made hero through `QuestWorld.Open(premade:)`), and a restored session's flights are joined by `AreaProjectileFlights.Adopt`, called by the viewer and the kit. The shot, approach, projectile, saved-flight and expert-bow legs are the opt-in `QuestScenarioHeroShotRealDataTests` (`DAT_ROOT`); the windowed expert leg had asserted nothing (the pre-made hero holds no unspent point). Still windowed in `ranged`: the drawn arrow, the trap's shot, the throws, the boomerang and the throws from the cursor.

**S3 status (ARC-DEV-4774: `ranged`, trap shot and boomerang).** A trap's missile is `AreaProjectileFlights.LaunchTrapShot` (moved from the viewer; the projectile port names the cast map, `CastMap`), the hero's response attack is `AreaHeroAttackBack.Respond`, called by the viewer and the kit (`QuestWorld.FireTrapShot`, the kit's `HeroAttacksBack` port and `HeroAutoAttack`). Both legs are in `QuestScenarioHeroShotRealDataTests`. The stage keeps a drawing check of the boomerang's throw ART. Still windowed in `ranged`: the drawn arrow, the boomerang's ART, the throws and the throws from the cursor.

**S3 status (ARC-DEV-4777: `ranged`, default throws and cursor throws).** Which item and tile the attack of a "default throws" weapon throws (the click on a critter or an object, the attack starter) is `AreaDefaultThrow`, and the refusals of a press with a held item are `AreaProjectileFlights.ThrowStartRefusal`, both called by the viewer and the kit (`QuestWorld.ThrowItem`, `HeroAttacksBack`, `LentThrowWeight`); the flight's pace per weapon is `AreaProjectileFlights.FlightSteps`. The legs are in `QuestScenarioDefaultThrowRealDataTests`. The stage keeps the drawn arrow, the boomerang's throw ART and one cursor throw (the inventory lift and put back, the cursor art, the weapon's swing effect, the thrown item not drawn in flight and drawn where it lands).

**S3 status (ARC-DEV-4754: `grenade`).** The stage is retired for the opt-in `QuestScenarioGrenadeRealDataTests` (`DAT_ROOT`, about 5 s); no rule moved (the end item event and the kit's cast host were already shared, ARC-DEV-4774). `ranged` keeps its windowed part (#4725).

**S1 status (ARC-DEV-4417, slice S1a).** The stage reading found the plan's S1 estimate too coarse. `container-click` is 332 s for a sample of 8, almost all of it the pick (pixel search, hover, roof, the walk to the container); its game-state half already lived in `AreaContainerLoot` and the viewer only wired its two script callbacks. S1a moves that wiring into `Arcanum.World` (`AreaContainerOpening`, `IContainerOpeningLive`), gives the kit `QuestWorld.Containers/Admits/OpenContainer`, adds the headless `QuestScenarioContainerRealDataTests` over every container of the town window, and cuts the windowed sample to 3 (about 40 s). The other listed stages add up to about 55 s (`item-aim` 23, `inv-carry` 13, `take-return` 8, the rest under 3 each); the short ones (`inv-arrange`, `loot-room`, `loot-worn`, `container`, `inv-ui`) check button art frames and stay windowed. `item-aim` is #4455, `inv-carry`, `take-return`, `doc-bank` and `creature-item` are #4456.

**S1 status (ARC-DEV-4456, slice S1c).** The stage reading found the four stages' game state already in `Arcanum.World` hosts (`AreaInventoryHost`: `Taken`, `Target`, `View`, `Wearable`, `UseFacts`, `HeldRows`), with three viewer-side compositions left: the hidden set (taken, destroyed, switched off, piled; now `AreaInventoryHost.Hidden`), the drop map (`AreaDropMap.Now`) and what one inventory host hands to the next at a map change (`AreaInventoryCarry`). The opt-in `QuestScenarioInventoryRealDataTests` (`DAT_ROOT`, about 18 s and 13 s) run `inv-carry` (the items and worn slots across a window move, the quick save and load, the temple map and back, and a load into another window) and `take-return` (taken, looted and given items hidden across two exits and a window move) over the kit (`QuestWorld.MoveWindow`, `QuickSave`, `LoadInto`, `Hidden`, `DropMap`). Windowed time (median of the last 15 runs, 2026-12-11): `inv-carry` 12.8 s -> 2.8 s (a stub of the take, the wear and one window move with the window's list and text), `take-return` 7.8 s -> 2.5 s (a stub of one exit and back with the drawn set), `doc-bank` 2.9 s -> retired (its observation is the Shrouded Hills scenario's "Doc leaves the house" and "Doc reaches the bank front" steps), 18.2 s freed. `creature-item` (2.9 s) stays windowed: its throw is the viewer's held-throw and projectile host (#4515 moves it); a headless twin follows that move.

**S1 status (ARC-DEV-4455, slice S1b).** The stage reading (instrumented run, 24.4 s) found steps 1 to 6 of `item-aim` (the cursor, the use goals on a tile and an NPC, the script trap and the bomb, the healing kit) were only 3.3 s of it; the lockpicks on a container (step 7, goal 33: a long walk to the nearest locked container) were 20.6 s, so with the coordinator's approval the slice took step 7 too. The decisions of the item cursor moved into `AreaItemAimHost` (`Arcanum.World`, over `IItemAimLive`; the viewer's `ViewerItemAimLive` and the kit's `QuestItemAimLive` are its live sides) and the opt-in `QuestScenarioItemAimRealDataTests` (`DAT_ROOT`, three tests, about 32 s in all) run the stage's game state headless. Windowed time: `item-aim` 24.4 s -> 0.6 s (a stub of the mode-16 cursor, one pixel press, the Identify sheet and the contents and item windows), about 23.8 s freed. Not covered any more: the viewer's `PickContainer` composition (light at the container's cell, the guards' witnesses; the kit picks with full light). See [quest scenarios](../workflow/quest-scenarios.md#item-aiming-questscenarioitemaimrealdatatests-arc-dev-4455-viewer-rules-slice-s1b).

**Why this order.** S0 and S1 are the best value: the three heaviest stages are census and container-click (both nightly) and walk;
S0 has no risk to rules. S2 comes next because `walk`, `talk-teleport` and the transfer stages are the next largest and the map-change
rules are already mostly hosted in the session (`ChangeOfPlace` is the highest-value file in the sweep). S3 and S5 change original
mechanics and are small in time, so they follow once the pattern is proven. S4 waits for the script-engine lane to finish its
changes in the same files.

**Common risks.**

- *The same behaviour in two places.* Until a slice is finished the viewer and the headless test must call the same decision; each
  slice keeps the old stage until the headless test asserts the same observation, then deletes it in the same PR.
- *Parallel lanes.* S1, S2 and S4 touch files other lanes edit (`AreaInventory`, `ChangeOfPlace`, `Ai`); MIG15's lesson applies: slice by type
  closure, not by file name, and merge a fresh `origin/main` before each PR.
- *Original behaviour.* A rule that implements an original function keeps its `[OriginalFunction]` attribute and receipts when moved;
  nothing is re-read unless the slice changes behaviour.
- *Smoke selection table.* `tools/local_dev/smoke_zones.py` maps changed paths to zones; moving files changes which zones a diff
  selects, so each slice updates the table and the `verify-pr` expectations (`test_launcher_sync.py` must pass).
- *Quest kit drift.* The kit builds the hosts the viewer builds (`WorldAssembly`); a rule moved behind a viewer-only adapter would be
  absent in the kit. A slice moves the rule and the adapter's facts record together.
- *Estimates.* Rule-line figures and the stage mapping are from signatures and short reads; a slice may find less (or a stage that checks
  pixels) and says so in its PR.

**S7 status, slice S7a (ARC-DEV-4423).** Medians of the last 15 passing runs are far under the plan's figures (`bar` 6.0 s, `saved-runs` 7.3, `menu` 3.9, `options` 1.0, `opening` 1.0, `save-resume` 0.4, `premade` 0.3: about 20 s, not 60).
`saved-runs`, `save-resume` and `opening` are headless now ([quest scenarios](../workflow/quest-scenarios.md); the `opening` observation stayed inside `script-triggers` until ARC-DEV-4734 retired that stage), and the save-flow decisions (busy, held host work) are `AreaQuickSave.Busy` and `HostWaiting` in `Arcanum.World`. About 8.7 s freed per run of all three. `premade` stays windowed: it also proves the switched-off NPC is not drawn and the killed ones are drawn fallen, and takes 0.3 s. The bar, menu, options, new-game and interface-mode decisions are the next slice.

**S7 status, slice S7b (ARC-DEV-4737).** The remaining decisions are in `Arcanum.Presentation`, called by the viewer and by
the tables of `AreaViewerRulesTests`: `AreaGameBarRules` (bars played and shown, window, combat, skills, spells, fate and sleep
buttons), `AreaInterfaceRules` (panels outside the stack, dropped targets, programmatic open, keys and right press over an open
window), `AreaOptionChange` (range check and setter of an option change) and `AreaNewGameRules` (start scene, its map, scene-flow
refusals). `bar` (6.0 s), `menu` (3.9 s) and `options` (1.0 s) stay windowed whole (owner-coordinator decision 2026-12-17): they
prove drawing and input through the engine's GUI and keys (button frames and pixels, slider arrows, the menu's windows and the
start scene behind new game, editor and shop), and cutting them to one drawing check would need large headless twins for at most
8 s. No windowed time freed; `premade` stays as in S7a.

**S4 status, first slice (ARC-DEV-4420, the AI cast group).** The stage reading found that `ai-cast-pass` and `ai-react` need a whole cast host, so the slice moves its wiring (`AreaSpellCasterHost`, with the placement of the cast map's rows and the
orphan eye-candy callbacks), the missile launch (`AreaSpellLaunch`) and the choice of cast eye-candy clips (`AreaCastEyeCandy`) into `Arcanum.World`, gives the quest kit a cast host and replaces both stages with headless scenarios
(median 50.3 s and 4.3 s of recorded runs freed, about 55 s). The hero's casting goal and its queue stay in the viewer (S5): the headless hero leg uses the cast host's entry points. The AI stages left (#4733) and the script and door part (#4734) are filed.

**S4 status, second slice (ARC-DEV-4733, AI objects and route NPCs).** `npc-object` and `npc-resident` are headless now ([quest scenarios](../workflow/quest-scenarios.md)); the object facts and the object an NPC strikes moved into `AreaAiObjects` in `Arcanum.World`,
and route NPCs needed no move (the AI host already decides). Medians 3.7 s and 2.4 s freed. `ai`, `ai-follower` (#4742) and `fidget` (#4743) are filed as follow-ups: they also check drawn frames and poses, so each keeps a windowed stub.

**S4 status, fidget (ARC-DEV-4743).** The state of the `fidget` stage is headless now ([quest scenarios](../workflow/quest-scenarios.md)): the chain, the AI host's picks and nodes were already in `Arcanum.World`; the right release's composition
(`AreaRightRelease`), the fidget cells around a view's middle, the stand ART that times a play (`AreaBodyMoveArt.FidgetStand`) and the hero's sound fields (`SessionSoundCues.Hero`) moved out of the viewer. A stub stage keeps the drawn stand
frames and stunned pose.

**S4 status, third slice (ARC-DEV-4734, script stages and NPC doors).** `script-kill-pc`, `script-triggers` and `npc-door` are headless now ([quest scenarios](../workflow/quest-scenarios.md)); the door and use-script rules were already in `Arcanum.World`, and only the script-cast routing (`WorldAssembly.ScriptCast`) and the blessing effect (`AreaLogbook.BlessingEffect`) moved. The script hooks and damage, guard witnesses, scenery run ends and projectiles of 2.3 and 2.4 are still in the viewer (#4746, #4747).

**S4 status, fourth slice (ARC-DEV-4746, fight and item script hooks, guard witnesses).** The thief, will-KOS, item use and drop, taking-damage, armour, hit, raise, use and leader-killing script hooks are the shared `AreaScriptHooks` (`AreaScriptHooksCombat.cs`), and which act on a portal, container or scenery calls the guard witnesses (with what mode and loudness) is `AreaGuardWitnesses`, both in `Arcanum.World` with headless tests; no windowed stage was retired (these hooks have none of their own). Script damage, heals, kill and vitals followed in the fifth slice.

**S4 status, fifth slice (ARC-DEV-4751, script writes on a critter).** A script's damage and its aftermath (armour wear, a follower's near-death line), the heals of hit points, fatigue and poison, the kill, the vitals and the transform percentages are `AreaScriptCritterWrites` in `Arcanum.World` with headless tests (`AreaScriptCritterWritesTests`); the quest kit runs them and the hooks of the fourth slice (`QuestScenarioScriptHooksRealDataTests`). No windowed stage was retired (the smoke stages that write through them also draw).

**S4 status, sixth slice (ARC-DEV-4742, AI fight and follower stages).** The game state of `ai` and `ai-follower` is headless ([quest scenarios](../workflow/quest-scenarios.md)); the attacker click (`AreaHeroAttackerClick`) and the followers' barks (`AreaFollowerSpeech`) moved into `Arcanum.World`, the hero's pushed step (`AreaHeroPush`) into `Arcanum.Presentation`. Both stages stay as drawing stubs.

**S4 status, seventh slice (ARC-DEV-4747, scenery run ends and the rest of the projectile rules).** Which goal runs a destroy or a break of an object ends, and the retry of a refused end, is `AreaObjectRunEnds`;
a destroyed scenery's loop on a host built again and a respawned one's restart are `AreaSceneryHost.DropDestroyed` and `RestartRespawned`. The launches, the strike, the turn back and the shot-end
scripts had left the viewer in earlier slices; what was left of its projectile host is in `Arcanum.World` too: the host of a session (`AreaProjectileFlights.HostFor`, `HoldsRestoredFlights`), where a row
stands (`LiveCellOf`), the projectile art and the flight of the hero's shot (`AreaDefaultThrow.MissileArt`, `AreaHeroBlows.ShotFlight`), the throw of a default throw (`AreaDefaultThrow.OfGoal`) and the
loudness of the hero's weapon (`AreaInventoryHost.HeroWeaponNoise`). The viewer and the quest kit call the same code. The viewer keeps the drawn bodies and what follows an NPC's shot on the screen. No windowed
stage is retired, no windowed time freed.

**S8 status, slice S8a (ARC-DEV-4424, sleep and clock order).** The stage mapping: `sleep`, `bed` and `bed-blow` read the rest and the bed, `hover`, `floaters`,
`life` and the level-up messages (inside `map`) the messages and hover decisions, which are #4749. The sleep and rest order (open decision, bed script and seat, press, hour
steps, stop) is `AreaRestFlow` over `IAreaRestLive`, and the order of a frame's clock work is `AreaClockOrder` over `IAreaClockLive`, both in `Arcanum.World`, called by the
viewer and by `AreaRestFlowTests`. The three stages stay windowed whole: `sleep` (0.7 s) proves the window's art, buttons, sounds, fade cover and the keys of other windows
over it; `bed` (0.2 s) the installed cave's bed scripts, the hover and click targets and the occupied bed's drawn frame; `bed-blow` (0.8 s) the Alt-click, the pick and the
frames of the blow. No windowed time freed.

**S8 status, slice S8b (ARC-DEV-4749, hover, floater, message and movie decisions).** The hover action and the press's pick sparing are
`AreaHoverDecision` and `AreaPickSparing`, the order of the hero's message entries (encumbrance, blessings, refused items, level-ups)
is `AreaHeroMessages` and the movie refusal `AreaMovieRules`, all in `Arcanum.World`; who floaters and bubbles are over and the order a
frame makes them is `AreaFloaterDecisions` in `Arcanum.Presentation`. The viewer calls them through narrow `I…Live` interfaces and
headless tests answer the same interfaces. No stage is retired, no windowed time freed: `hover` (1.2 s) proves the drawn-pixel pick,
the tooltip, the cursor shape and the highlight; `floaters` (0.5 s) the drawn lines' places, fade and factor and the laid-out bubbles;
`life` (1.2 s) is the drawn gauges and life bars, which none of these decisions touch; the level-up messages inside `map` the drawn
message window and its sound.

**S6 status (ARC-DEV-4422).** Stage reading: `healer-talk` and `spirit-talk` check game state only and are now the headless `QuestScenarioTalkRealDataTests`; their click facts for a body or a dead speaker moved to `Arcanum.World/Goals/AreaHeroClickFacts` and the dialog's combat-mode leave to `AreaDialogCombatLeave`. `companion-click` stays windowed whole: it proves GUI input (button releases over a portrait and a body, typed keys of the order line, pointer hover). `created-critter` stays: most of it proves drawing and picking (body command, frames, pick over pixels, walk frame). `script-critters` stays: it asserts the viewer's save settle of the queued inventories, tile notices and teleport. `kerghan-talk` waited for the script vitals of the kit (#4751) and is now headless too (ARC-DEV-4758): the kit's script world also answers the script's critter prototype, queues a made critter's inventory and hands a transformed one to the AI host.

**S5 status, first slice (ARC-DEV-4421).** Stage reading: the hero's casting goal and its queue were viewer code (`TerrainViewerSpellCast.cs`), so the kit cast past them; they are now `AreaHeroCastGoals` (`Arcanum.World`, over the narrow `IHeroCastLive`;
the viewer's `ViewerHeroCastLive`, the kit's `QuestHeroCastLive`), and the AI cast pass casts every spell of the AI lists through it. `spell-end` checks only session and cast-log state, and `cast-multi` a multi-target hit whose pane and click the `cast` stage also drives, so both are
now headless with no windowed stub (medians 2.6 s and 1.0 s freed). `ai-cast` (also asserts the script damage moved by #4751) and `cast` (pane, keys, cursor, queue, saves) are #4765; the missile, hold and trait rules, `spell-effects`, `trait-body`, `summon-*` and
`created-scenery` are #4766.

**S5 status, second slice (ARC-DEV-4765).** `ai-cast` (6.0 s median of 95 recorded passes) is headless: `QuestScenarioAiCastRealDataTests` asserts its observations over the kit, which now records the AI host's cast notices and how each missile ended. Not carried
over: the status line's `AI:` text (the `ai` stage asserts it) and the NPC missile drawn (the hero's missile drawn by the same code is asserted by `cast`). The game-state half of `cast` is left for a later slice.

**S5 status, third slice (ARC-DEV-4766).** The missile lifecycle (with the adoption of restored missiles, which #4773 needs), the hold rules and the hero's body-spell equipment are `AreaSpellMissiles`, `AreaSpellHolds` and `AreaTraitEquipment` in
`Arcanum.World`; the kit uses them (and the viewer's effect definitions) too. `spell-effects` is headless (`QuestScenarioSpellEffectsRealDataTests`), and so is the rule part of `trait-body` (`QuestScenarioTraitRulesRealDataTests`), whose drawn bodies and line 25
stay windowed. `summon-flash`, `summon-wall`, `summon-undead` and `created-scenery` stay windowed whole: they prove drawn objects, the eye candy and scenery animation that time them and the hover pick, and cost 0.1 to 0.2 s each.

**S5 status, fourth slice (ARC-DEV-4773).** The game state of `cast` is headless (`QuestScenarioCastRealDataTests`, [quest scenarios](../workflow/quest-scenarios.md)) over the casting goal and missiles already shared, so no rule moved.
`cast` stays as a drawing and input stub (pane, cursor, click, drawn eye candy and missile, weapon pane, keys, inventory-item cast, maintain and hotkey bars). Timed alone, 3.8 s before and 2.9, 3.0 and 3.5 s after (median 3.0): about 0.8 s freed.

## 5. ADR: where the game client lives (decided 2026-12-10)

**Status: DECIDED by the owner on 2026-12-10** ([#4409](https://github.com/Simarglok/arcanum-steamwoven/issues/4409)): option B, move
after S0-S2 in one quiet `git mv` step, debug modes in a thin separate tool project, names unchanged until the move, Core fold after.
The decision and the answers to the four questions are the row
[Where the game client lives](../architecture/decisions.md) in `docs/architecture/decisions.md`. The text below is the proposal as
it was put to the owner.

*Facts.* The packaged game is the export of `tools/terrain-viewer/Godot` (520 files, 119.8k lines; 45 % of it smoke and probes, which
the player never runs). `src/Arcanum.Godot` (3.8k lines) is the HD review viewer with its own project, scene and export presets;
`smoke_zones.py` says no smoke covers it. `tools/terrain-viewer/Core` (19.7k lines) is the viewer's Godot-free part; the test
project `tests/Arcanum.TerrainViewer.Tests` is outside the root solution and is only required by `verify-pr` for diffs that touch
World, Session or the viewer.

*Options.*

- **A. Leave as is.** The client stays in `tools/terrain-viewer`. No churn. The game keeps living under `tools/`, outside the root
  solution, with its checks outside the root check set.
- **B. Move the client into `src/Arcanum.Godot`, debug modes kept as tools (recommended, in two steps).** Step 1 (after S0-S2 have moved the
  decisions out): game code (windows, drawing, input, HD kit, hosts' adapters) becomes `src/Arcanum.Godot`; the root solution builds it;
  smoke stages, probes, self-tests, the QA overlay and the diagnostic modes stay under `tools/terrain-viewer` as a thin Godot project
  that references `Arcanum.Godot`, so the player's export contains no smoke code. Step 2: `Arcanum.TerrainViewer.Core` folds into
  `Arcanum.World`, `Arcanum.Presentation` or `Arcanum.Godot` by the type closure of its rows (about 400 rule-like lines go in
  the slices). The existing HD review viewer becomes a debug mode of the same client.
- **C. Move everything at once, now.** One mass `git mv` of 520 files and 133 files. Cheapest in calendar time, highest risk: every
  parallel lane conflicts, the launcher (`GAME_ROLES`, `MODE_ROLES`, `ROLE_FLAGS`), `smoke_zones.py`, packaging and the export presets change in the
  same PR, and no behaviour is verified between steps.

*Recommendation (the owner may differ).* **B**, in order: slices S0-S2 first (they remove the churn-heavy rule files from the viewer),
then a single quiet-window move of the game code (steps are `git mv` only, no behaviour change), then a follow-up for the Core fold.
Reasons: the client is the product, `src/` is where products live, the root check set would build it, and the player's export would
no longer carry smoke code.

*Questions for the owner.* (1) A, B or C. (2) If B: move after S2 (recommended) or immediately. (3) Whether the debug modes
stay in one Godot project with the client behind a switch or become the separate tool project of B. (4) Naming: the exported
application and the Godot project keep the name `Arcanum.TerrainViewer` until the move.

*Consequences of B to check when accepted.* Export presets and `./arcanum package` paths, `tools/local_dev/launch.py` roles and
flags, `smoke_zones.py` triggers, `.worktreeinclude`, the Godot `.uid` files, documentation links (`docs_check.py`), and the
locked-mode restore files (`packages.lock.json`) of both projects.

## 6. Not decided here

Nothing in this document changes behaviour or moves code. The owner accepted the plan on 2026-12-10 (section 5): the slices are filed
as issues under epic [#4415](https://github.com/Simarglok/arcanum-steamwoven/issues/4415) (#4416-#4424, the client move #4425, the
Core fold #4426), numbered by GitHub.
