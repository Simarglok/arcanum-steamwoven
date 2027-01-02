# Where is what: from behaviour to code

Look here first for one plain word of the behaviour (door, spell, script), open the files of its row, and only then search wider. Each name is a source file, `src/**/<name>.cs`.
The first file of a cell is the entry. A large class is split into files with the same beginning, one topic each: list
`src/**/AreaAiHost*.cs` and take the topic. The columns, and where most of their files lie:

- **Formula**: numbers and conditions without any state (`Arcanum.Simulation`, for scripts and talk `Arcanum.Scripting`).
- **State**: what the game remembers and the one place that changes it (`Arcanum.Session`; most `GameSession*` files are parts of the class `GameSessionOwner`; the save format and reading a save back are classes of their own).
- **Host**: reads the map, asks the formula and the state, and carries out the answer in the running world (`Arcanum.World`).
- **Window**: drawing, sound and input (`Arcanum.Godot`; its models without Godot are in `Arcanum.Presentation`).
- **Contract**: the page that says how it has to behave.

What lies in which folder: [topic folders](source-folders.md). What new code may do: [rules of the code structure](code-structure.md).
With an address of the original, search it in [`functions.csv`](../verification/functions.csv).

## What the names mean

- `Rules`: functions without state. A `Host` or the session asks them.
- `Profile`: the settings a rule is asked with, mostly the Original and the Steamwoven choice (`ItemRuleProfile`); `CrashSiteProfile` holds bounds of a map.
- `Host`: connects rules and state with a map that is shown or played without a screen.
- `View`: draws; it decides nothing about the game. `Panel` is the window around it.
- `Domain` (and `Story`): a closed part of the session's state that only its own methods change; [how one is cut out](code-structure.md#a-class-cut-out-of-the-session).
- `Area...`: about the shown map or its windows; `TerrainViewer...`: a part of the client's app. Both names are history, not a topic.
- `...AtLine`: the effect lands at its place in the original's order, between the steps of a script or a move.
- *kit* means three things: `SteamwovenKit`, `AreaKit...` are the parts HD windows are built of; the *quest kit* (`QuestWorld`) plays
  quests without a screen; the *opening kit* (`OpeningKitRules`) is what a new hero owns.
- *PC* and *hero* are the same person: `PC` in what is told of the original, `Hero` in our code. All others are `Npc`; a *critter* is either.

## The table

A row names where to begin, not every file. A row that sends you to the wrong place is corrected in the PR that found it; at most 60 rows.
`tools/docs_check.py` fails when a file or a page named here does not exist.

### The game as a whole

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| The running game: one change at a time, revision, limits, random numbers, start and end of a session | `OriginalRandom` | `SessionCore`, `GameSessionOwner`, `GameSessionRandom` | `WorldAssembly` | - | [game-session-runtime](../world/game-session-runtime.md) |
| A frame of the client: what happens in which order, what the scene shows | `FrameClocks` | `GameSessionFrameClocks` | `AreaFrameDriver`, `FrameStep` | `TerrainViewerApp`, `TerrainViewerWorld`, `ViewerScene` (game, map, mode and rules for the parts of the client) | [clocks-frame](clocks-frame.md) |
| Original or Steamwoven rules, balance options, difficulty (rule modes) | `RuleOptions`, `ItemRuleProfile`, `CombatAnomalyProfile`, `MagicAnomalyProfile` | `GameRules`, `InterfaceRuleProfile` | `AreaOptionsPage` | `TerrainViewerAreaOptions` | [rule-modes](../world/rule-modes.md) |
| Game time, sleeping and waiting | `ClockCalendar`, `GameTimeFlow` | `GameSessionFrameClocks` | `AreaRest`, `AreaRestFlow` | `TerrainViewerAreaSleep`, `AreaSleepView` | [sleep-window-runtime](../world/sleep-window-runtime.md) |
| Something happens after a time (event queue) | `GameEventQueue`, `GameEventRegistry` | `GameSessionEvents` | `AreaEvents` | - | [game-event-queue-runtime](../world/game-event-queue-runtime.md) |
| Saving and loading a game; reading old saves | - | `SessionRestore`, `GameSessionSnapshotCodec`, `GameSessionSnapshotUpgrade`, `GameSaveLibrary` | `AreaQuickSave`, `AreaSaveLaunch` | `TerrainViewerAreaQuickSave` | [game-session-runtime](../world/game-session-runtime.md) |
| The save and load window | - | `GameSaveLibrary` | - | `TerrainViewerAreaSaveList`, `AreaSaveListPanel`, `AreaSaveListArtView`, `AreaSaveList` | [original-windows](../ui/original-windows.md) |

### Maps, places and light

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| Reading a map and its objects; which part of it is loaded, what a left sector remembers | `SectorCacheRules` | `GameSessionMapChanges`, `GameSessionSectorHistory` | `AreaMapLoadOperation`, `AreaMapRecords`, `AreaMapStreamPolicy`, `AreaResidency` | `TerrainViewerAreaMap`, `TerrainViewerAreaMapStream` | [record-resolver](../world/record-resolver.md) |
| Going to another map: hero, followers, script teleports | `ChangeOfPlaceRules`, `TransferMoveListRules` | `GameSessionChangeOfPlace`, `GameSessionTransfer` | `AreaChangeOfPlace`, `AreaMapTransfers` | `TerrainViewerChangeOfPlace`, `TerrainViewerAreaMapTransfer` | [change-of-place](change-of-place.md) |
| World map, town maps, random encounters | `WorldTravelRules`, `EncounterRules` | `GameSessionAreas`, `GameSessionEncounters`, `GameSessionTownMaps` | `AreaWorldMap`, `AreaEncounterHost`, `TownSectorDiscovery` (a walk into a town) | `TerrainViewerAreaWorldMap`, `AreaWorldMapPanel`, `ViewerTownWalk` | [world-map-travel-runtime](../world/world-map-travel-runtime.md) |
| Day, night, lamps and glows | - | - | `NightScenery` (Data: which lamps glow only at night), `AreaAmbient`, `AreaLocalLighting`, `AreaEyeCandyLights`, `AreaOutsideLights` (creatures from outside the window), `AreaDarkCreatures` (creatures that are gone), `AreaObjectShadows` (the shadows under critters; their pictures: `ObjectShadowArt`, Data) | `TerrainViewerAreaLighting`, `TerrainViewerAreaLocalLighting`, `ViewerObjectShadows`, `ViewerWispGlow` | [area-lighting](../rendering/area-lighting.md) |
| Drawing ground, walls and roofs; what a wall or roof hides | - | - | `AreaDrawLayers` (the order), `AreaTerrainChunks`, `AreaWallCheck`, `AreaRoofCover`, `AreaRoofWalls` | `TerrainCanvas`, `TerrainCanvasArea`, `TerrainCanvasMarks`, `TerrainViewerAreaRoofs`, `TerrainViewerAreaWalls` | [roofs](../rendering/roofs.md) |
| Objects made, changed or destroyed while playing; prototypes of our own that the original lacks; a creature that explodes at its death | - | `GameSessionCreatedObjects`, `GameSessionObjectLifecycle`, `ObjectFlagDomain`, `SessionSpellCasterDeathCharges` | `AreaCreatedCritters`, `AreaKnownObjects`, `AreaObjectBreakHost`, `AreaDeathCharges`; the table `OwnPrototypes` | `TerrainViewerCreatedObjects`, `TerrainViewerCreatedCritters` | [object-directory](object-directory.md), [own-prototypes](../formats/own-prototypes.md) |

### Walking

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| A click, a key or the held stick becomes an action of the hero (walk, use, talk, attack); a press on an object by its key, and what it would do | `HeroClickRules`, `HeroInputRules`, `HeldWay` | `GameSessionGoals` | `AreaObjectPress`, `HeroRequests`, `HeroAdapter`, `AreaHeroRunsHost`, `HeldStickWalk`, `StickCourse` (the line of the stick), `HeroGlide` (the drawn body off the middle of its tile), `StickSilence` (the stick after an order) | `TerrainViewerHeroRequests`, `TerrainViewerHeroRuns`, `TerrainViewerStickWalk` | [goal-table](goal-table.md), [gait-runtime](../world/gait-runtime.md#the-held-stick-arc-gpad-6790) |
| Finding a way and walking it: route, steps, pace; drawing the bodies that stand and walk (weapon in hand, worn armour, monster shape, hidden or shrunk) | `RoutePlanner`, `RouteFollower`, `NearRoute`, `ImmediatePathWalk` | `GameSessionCells` | `AreaRouteSource`, `AreaRouteApproachPlanner`, `WalkPaces`, `AreaBodyMoves`, `AreaCritterArtFiles`, `AreaOutsideBodies` (a creature whose first cell is outside the window) | `TerrainViewerMovement`, `TerrainViewerGait`, `ViewerBodies`, `ViewerBodiesWorn`, `ViewerBodiesWornCompanion`, `ViewerBodiesTrait`, `ViewerBodiesOutside`, `ViewerBodiesStyles` | [click-route-runtime](../world/click-route-runtime.md), [gait-runtime](../world/gait-runtime.md) |
| Who stands where and is in the way of others | `TileSharerRules` | `GameSessionNpcPlacement` | `AreaOccupancy`, `AreaPcOverlay` (for the hero), `AreaAiHostOccupancy` (for NPCs), `AreaLiveCell` | `TerrainViewerHeroLocation` | [click-route-runtime](../world/click-route-runtime.md) |
| Doors and locks: open, close, lock | `LockRules`, `ExecutorDoorGoals` | `GameSessionLocks`, `GameSessionKeys` | `AreaDoorHost`, `AreaPortals`, `AreaPortalSteps`, `StickDoorPush` (the gamepad's stick at a door), `HeldPressTraps` (a trap noticed while the button is held), `AreaAiHostCritters` | `TerrainViewerAreaPortals` | [lock-state-runtime](../world/lock-state-runtime.md) |

### Characters

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| Stats and what changes them (effects) | `CharacterStatRules`, `CharacterStatsOwner`, `EffectModifiers` | `GameSessionHero`, `GameSessionEffects`, `GameSessionNpcEffects`, `EffectDomain`, the hero here and now `HeroStatDomain` | `AreaScriptNpcStats` | - | [character-stats-runtime](../world/character-stats-runtime.md) |
| Experience, levels, character points, automatic level-ups | `ExperienceRules`, `CharacterPointRules`, `AutoLevelRules` | `GameSessionExperience`, `GameSessionPoints`, `GameSessionAdvancement` | `AreaAdvancement` | `TerrainViewerLevelMessages` | [experience-runtime](../world/experience-runtime.md) |
| Character sheet: its pages, buttons and lists | - | - | `AreaCharacterSheet`, `AreaSkillsPage`, `AreaSpellsPage`, `AreaSchemesPage` | `TerrainViewerAreaSheet`, `AreaCharacterSheetArtView`, `AreaCharacterSheetPageView`, `AreaCharacterSheetSpellsView`, `AreaCharacterSheetSchemesView` | [terrain-viewer](../rendering/terrain-viewer.md) |
| A new character: race, background, opening kit | `CharacterCreationRules`, `OpeningKitRules` | `GameSessionBackground` | `AreaNewCharacter`, `AreaCreationEditor`, `AreaOpeningShop` | `TerrainViewerAreaCreationEditor`, `AreaNewCharacterArtView` | [terrain-viewer](../rendering/terrain-viewer.md) |
| Weight carried and what it does | `CarryRules` | `CarryDomain`, `GameSessionEncumbrance`, `GameSessionNpcEncumbrance`, `GameSessionNpcLoad` | - | - | [inventory-runtime](../world/inventory-runtime.md) |
| What people think of the hero: reaction, reputation | `ReactionRules`, `ReputationRules` | `GameSessionReaction`, `GameSessionReputation` | `AreaReactionFacts`, `AreaReputations` | - | [npc-reaction-runtime](../world/npc-reaction-runtime.md) |

### Combat

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| Whether a blow hits and what it does (hit, damage, critical) | `AttackRules`, `AttackResolver`, `CriticalEffects` | `GameSessionAttack`, `GameSessionCritical` | `AreaCombat` | - | [attack-resolver-runtime](../world/attack-resolver-runtime.md) |
| The hero attacks; line of fire | `RealTimeCombatRules`, `LineOfFireRules` | `GameSessionAttack`, `GameSessionAmmo` | `AreaHeroAttacks`, `AreaHeroBlows`, `AreaLineOfFire` | `TerrainViewerAttack` | [hero-attack-runtime](../world/hero-attack-runtime.md) |
| Turn-based rounds, action points | `TurnBasedRules` | `GameSessionCombat`, `GameSessionRoundCallback`, `CombatDomain`, `HeroTurnForecast` (a turn played ahead) | `AreaCombatRound`, `AreaHeroCombatHost`, `AreaRoundScan`, `AreaAiHostFoeBegins`, `PadTurn` (the plan of a turn) | `TerrainViewerTurnBased`, `AreaCombatHud` | [turn-based-round-runtime](../world/turn-based-round-runtime.md) |
| Shots and throws; the script of a thrown item; a talk turns the creature back into its item | `ThrowRules`, `ProjectileRules` | `FlightDomain` (what is in the air), `GameSessionHeroThrow` | `AreaProjectileHost`, `AreaHeldThrow`, `AreaThrownItemScripts`, `AreaUseScriptHostItemRuns`, `AreaUseScriptHostCreatureItems` | `ViewerCursorItem` (the item on the game cursor), `ViewerHeroThrow`, `TerrainViewerProjectiles`, `TerrainViewerThrownItems` | [goal-table](goal-table.md) |
| Wounds, falling down, dying | `LifeRules`, `DyingAnimationRules`, `KnockbackRules` | `GameSessionLife`, `GameSessionCritterStates` | `AreaHeroDeath`, `AreaHeroKnockdown`, `AreaKnockbackHost` | `ViewerFallenBodies`, `TerrainViewerHeroDeath` | [life-state-runtime](../world/life-state-runtime.md) |
| What is left of the dead: blood, bodies | `BloodPoolRules`, `BodyDecayRules` | `GameSessionBloodPools`, `RaisedPools`, `GameSessionBodyDecay` | `AreaFallenPoses`, `AreaBodyFacing` | `TerrainViewerBloodPools` | [hero-attack-runtime](../world/hero-attack-runtime.md) |

### Items

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| Items in the grid: take, move, stack, give | `InventoryArrangeRules` | `InventoryDomain`, `GameSessionInventory`, `GameSessionHolderGrid`, `GameSessionNpcTransfer` | `AreaInventoryHost`, `AreaInventoryDrag`, `AreaExchangeForecast` (whether a thing can change hands) | `TerrainViewerAreaInventory`, `ViewerHeroItems` (wear, take off, repair, what an item tells), `AreaInventoryPanel` | [inventory-runtime](../world/inventory-runtime.md) |
| Items on the ground: drops, piles, what an owner leaves behind | `DropPlacementRules`, `JunkPileRules`, `StackMergeRules` | `DropPlacement`, `MapPileDecay`, `GameSessionHeroDrop`, `GameSessionDestroyDrop`, `GameSessionJunkPiles` | `AreaDropMap` | `TerrainViewerGroundItems` | [inventory-runtime](../world/inventory-runtime.md) |
| Wearing and wielding, choosing the best weapon | `EquipmentRules`, `EquipmentChoice` | `GameSessionEquipment`, `GameSessionEquipBest`, `GameSessionNpcWear`, `GameSessionNpcWieldScripts` | `AreaHeroDollToggle`, `AreaHeroAutoSwitch`, `AreaAiHostItems` | `TerrainViewerAreaHeroDollMoves` | [equipment-runtime](../world/equipment-runtime.md) |
| Using an item, also on a target | `ExecutorItemTileUse` | `GameSessionItemScripts`, `SessionItemTileUse` | `AreaItemUse`, `AreaItemAiming` | `TerrainViewerAreaItemUse`, `TerrainViewerItemAiming` | [goal-table](goal-table.md) |
| Looting containers and the dead | - | `InventoryDomain.Holders`, `GameSessionGeneratedOnce` | `AreaContainerLoot`, `AreaContainerOpening`, `AreaLootMoves`, `AreaLootArt` | `TerrainViewerAreaContainerLoot` | [inventory-runtime](../world/inventory-runtime.md) |
| Trade and gambling: prices, shops, new stock, bets | `TradeRules`, `RestockRules`, `GamblingRules` | `GameSessionBarter`, `RestockDomain` (the event), `RestockPlans`, `GameSessionRestock` (the regeneration), `BarterTrades` (buying and selling), `GambleDomain` (the bets), `HolderStocks` (what a holder has) | `AreaBarter`, `AreaRestock`, `AreaShopMerchant` | `TerrainViewerAreaBarter`, `AreaBarterPanel`, `ViewerShopItems` (what a thing in the opening shop tells); on the gamepad `ViewerPadTrade` with `PadTradePage` | [barter-runtime](../world/barter-runtime.md) |
| Wear, breaking and repair of items | `ItemDurabilityRules`, `CombatWearRules`, `ItemServiceRules` | `GameSessionDurability`, `GameSessionRepair`, `DurabilityDomain` | `AreaItemService` | `TerrainViewerAreaItemService`; on the gamepad `ViewerPadService` with `PadServicePage` | [item-durability-runtime](../world/item-durability-runtime.md) |
| Schematics and assembling, tech degrees | `SchematicAssemblyRules`, `TechDegreeRules` | `GameSessionAssembly`, `GameSessionSchematics`, `GameSessionTechnology` | `AreaSchematicData` | `TerrainViewerAreaSchematics`, `AreaSchematicsPanel` | [schematic-assembly-runtime](../world/schematic-assembly-runtime.md) |

### Magic and skills

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| Casting a spell: cost, target, missile | `SpellCostRules`, `SpellTargetRules`, `SpellMissileRules` | `SessionSpellCaster`, `GameSessionMagic`, `FlightDomain` | `AreaHeroCastGoals`, `AreaSpellCasting`, `AreaSpellDataReader`, `AreaMissileHost` | `TerrainViewerSpellCast`, `TerrainViewerSpellMissiles` | [spell-cast-host](../world/spell-cast-host.md) |
| A spell keeps running, ends or is dispelled; maintain bar | `SpellRunRules`, `SpellRunSystem`, `MaintainBarRules` | `SpellRunDomain`, `SessionSpellCasterDispel`, `SessionSpellCasterUpkeep` (what they take a minute and how long the fatigue lasts) | `AreaSpellHolds` | `ViewerMaintainBar` | [spell-run-rules](../world/spell-run-rules.md) |
| What a spell does to its target; resistance; what it tells before the cast (`SpellAmountForecast`; `SpellAmountText` has the words) | `SpellResistanceRules`, `SpellDamageRules`, `SpellAmountRules`, `SpellEffectRules`, `SpellTargetStage` | `SessionSpellCaster`, `SessionSpellCasterChances`, `SessionSpellCasterComponents`, `SessionSpellCasterDamageSteps`, `SessionSpellCasterEffects` | `AreaSpellSocial`, `AreaTraitEquipment` | `TerrainViewerSummon`, `TerrainViewerTrait` | [spell-cast-host](../world/spell-cast-host.md) |
| Visual effects (eye candy) | `SpellEyeCandyRules`, `HitGoreRules` | `SessionSpellCaster` | `AreaEyeCandyHost`, `AreaEyeCandyPlaces`, `AreaCastEyeCandy`, `AreaBodyStand`, `AreaOverlayPartRules` (`AreaWading`: who stands and what lies in water, `AreaFlatBodies`: how a flat body lies there), `AreaPartOrder` (under and over the bodies) | `ViewerEyeCandy`, `ViewerEyeCandyLight` (its light) | [goal-table](goal-table.md) |
| Skills: heal, pick pocket, pick lock, prowl; the chance of an action before it is made; the body's skill clip; an Educator hero teaches | `SkillCheckRules`, `ActionChanceRules`, `HealRules`, `PickPocketRules`, `PickLockRules`, `StealthRules`, `ActionClip`, `EducatorRules` | `ActionChances`, `GameSessionHeal`, `GameSessionPickPocket`, `GameSessionPickLock`, `GameSessionStealth`, `FollowerTeaching` | `AreaPickPocket`, `AreaSkillLines` (how it ended is told), `AreaLockpicks`, `AreaEducator` | `TerrainViewerSkillBar`, `TerrainViewerStealth`, `ViewerFollowerSkills` (hero or better follower), `HeroSkillClip`; on the gamepad `ViewerPadPocket` with `PadPocketPage` | [skill-check-runtime](../world/skill-check-runtime.md) |
| Traps: find, disarm, lay, set off | `TrapRules`, `TrapDeviceRules` | `GameSessionTraps`, `GameSessionTrapDevices`, `SessionSpellCasterTraps` | `AreaTraps`, `AreaTrapShooters`, `HeldPressTraps` (a trap noticed while the button is held) | `TerrainViewerTraps`, `TerrainViewerAreaDisarm` | [trap-state-runtime](../world/trap-state-runtime.md) |

### What NPCs do

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| Which NPCs the AI runs, and when each has its turn | `SchedulerRules` | `GameSessionAi` | `AreaAiHost`, `AreaAiMovers`, `AreaAiHostRoster`, `AreaAiHostSlot`, `AreaAiHostSchedule`, `AreaAiHostFollowerTicks` | `TerrainViewerAi` | [ai-scheduler](../world/ai-scheduler.md) |
| An NPC's chosen action step by step (goal run); its body's clip | `ExecutorRules`, `ExecutorActionGoals`, `GoalRunTable` | `GameSessionGoals`, `GameSessionExecutor` | `AreaAiHostRuns`, `AreaAiHostActionClips`, `GoalStepper` | `ViewerBodies` | [ai-executor](../world/ai-executor.md) |
| Friend or enemy, flight, witnesses | `HostilityRules`, `DangerRules`, `MoraleRules`, `GuardWitnessRules` | `GameSessionHostility`, `GameSessionDanger`, `GameSessionMorale` | `AreaAiHostDanger`, `AreaAiHostStruck`, `AreaAiHostPerception`, `AreaGuardWitnesses` | `TerrainViewerGuardWitnesses` | [ai-hostility](../world/ai-hostility.md) |
| An NPC in a fight: weapon, spells, help | `SupportRules`, `ActionLists`, `AiAttackSwing` | `GameSessionSupport`, `GameSessionNpcAttack`, `SessionSpellCasterAi` | `AreaAiHostAttack`, `AreaAiHostSupport`, `AreaAiHostCasting`, `AreaAiHostThrows` | - | [ai-support](../world/ai-support.md) |
| An NPC outside a fight: idling, daily places, beds, picking things up | `GroundRules`, `NpcRouteRules`, `TimedFidgetRules` | `GameSessionNpcPickup`, `GameSessionNpcBed`, `GameSessionNpcRouteState` | `AreaAiHostRuns`, `AreaAiHostGround`, `AreaAiHostRoutes`, `AreaAiHostBeds`, `AreaTimedFidget` | `TerrainViewerTimedFidget` | [ai-host](../world/ai-host.md) |
| Followers: join, leave, orders, loyalty | `FollowerRules`, `FollowConsentRules`, `CompanionOrderRules`, `CompanionLoyaltyRules` | `GameSessionParty`, `FollowerArrays` (who is in the party now, the dead left out), `RaisedFollowers`, `GameSessionFollowers`, `GameSessionOrders`, `GameSessionLoyalty` | `AreaCompanions`, `AreaCompanionsBeyond` (one outside the loaded window), `AreaCompanionRoster`, `AreaCompanionOrders`, `AreaOrderVoice` (every order as the hero says it) | `TerrainViewerCompanions`, `TerrainViewerCompanionOrders`; on the gamepad `ViewerPadCompanions` with `PadCompanionsPage` | [party-runtime](../world/party-runtime.md) |

### Talk, scripts and story

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| A conversation: lines, replies and what a reply does | `DialogConversation` | `SessionDialogPartyPort`, `SessionDialogQuestPort` | `AreaConversation`, `AreaDialogFlow`, `AreaTalkView` (where the view goes when a talk starts), `AreaWaitingTalks` (a script's talk refused in a fight, a word a companion cannot take yet), `AreaGreeting`, `AreaGreeters` (NPCs without a dialog script) | `TerrainViewerConversation`, `AreaConversationPanel` | [dialog-conversation-runtime](../scripting/dialog-conversation-runtime.md) |
| A script runs: which one, when, in what order its effects land; installed scripts corrected by rule mode | `ScrDispatcher`, `ScrInterpreter`, `ScrRepairs`, `ScrSpirits`, `ScrPlacements` | `GameSessionItemScripts` | `AreaUseScriptHost`, `AreaScriptHost` (talk), `AreaScriptHooks` (NPCs), `AreaItemScriptHost`, `AreaUseScriptHostRunPoints`, `AreaUseScriptHostFinish`, `ScrEffectApplier` | `TerrainViewerScriptHooksLive` | [scr-dispatcher-runtime](../scripting/scr-dispatcher-runtime.md) |
| What a script does to an object: destroy, kill, switch off and on (one plan each: refusal or step), the other changes (checked, then applied) | - | `GameSessionDestroyDrop`, `GameSessionItemOff` | `AreaUseScriptHostObjectChanges`, `AreaUseScriptHostPlanning`, `AreaUseScriptHostApplying` | - | [scr-dispatcher-runtime](../scripting/scr-dispatcher-runtime.md) |
| What a script can find out about the world: objects, critters, story | `ScrWorldService` | `GameSessionScriptStats`, `GameSessionScriptItems` | `AreaUseScriptHostVicinityQueries`, `AreaUseScriptHostObjectQueries`, `AreaUseScriptHostCritterQueries`, `AreaUseScriptHostStoryQueries` | - | [scr-dispatcher-runtime](../scripting/scr-dispatcher-runtime.md) |
| What a script remembers and changes on its object: flags, counters, variables | `GlobalFlagOwner` | `GameSessionScriptStores`, `GameSessionItemScripts` | `AreaUseScriptHostSlots`, `AreaUseScriptHostItemRuns` | - | [global-flag-state-runtime](../scripting/global-flag-state-runtime.md) |
| Lines over heads and in the message window | `ScrPrintedLine` | - | `AreaScriptFloatActions`, `AreaScriptMessages`, `AreaFollowerSpeech` | `TextBubbles`, `TerrainViewerAreaFloaters`, `AreaMessageLog`; under the menu's windows `MenuMessageWindow`, `AreaMenuMessages` | [terrain-viewer](../rendering/terrain-viewer.md) |
| Quests, logbook, newspapers, books | - | `Story`, `GameSessionKillLog`, `GameSessionNewspaper`, `GameSessionReading` | `AreaScriptStory`, `AreaReading` | `TerrainViewerAreaLogbook`, `TerrainViewerAreaReading` | [reading-window-runtime](../world/reading-window-runtime.md), [logbook](../rendering/terrain-viewer.md#logbook-arc-ui-008) |

### Screen, sound and controls

| Behaviour | Formula | State | Host | Window | Contract |
| --- | --- | --- | --- | --- | --- |
| What the pointer is on, cursor, open window (interface mode), a window as a class of its own (the Fate Point window); the gamepad interface: layers, focus, prompts, its look and canvas, its HUD (health, clock, messages over the world), what is near the hero, the thing he faces, its plate, the word of A, its menu, the choice of a target for a spell, item, skill, throw or order, the ten slots, the turn of a round | - | - | `AreaHover`, `AreaHoverIndex`, `AreaHoverRing` and `AreaHoverRingDrawn` (the rings, as HD draws them), `AreaPointerPick` (a hidden body, the objects of the pointer's tile), `AreaTileList` (their order), `PadNear`, `PadTarget`, `PadChoice`, `PadChoicePage`, `PadSlots` (the hotkeys on the pad), `PadActiveSpells` with its row and layer (the spells that are kept up), `PadGivenPlate` (a paper just received), `PadTurnPage` and `PadTurnChoice` (the turn), `PadFightPicture` with `PadFightTable`, `PadFightTracks`, `PadFightWays`, `PadFightTargets` and `PadFightSpells` (the marks of a fight), `PadHudRound`, `PadOrderLook`, `PadPointsLook` and `PadFaces` (order of the turns, points, pictures of the fighters), `PadTargetPlate`, `PickHideRules`, `InterfaceModes`, `PadStack`, `PadPages`, `PadPicture` (colours, signs), `PadKit` with `PadDress` (the kit of parts and its themes), `PadWorldPage`, `PadNamesPage` (names of everything near), `PadCompanionsPage` (the companions and their orders), `PadTouch` (a finger), `PadGait` (the sticks in the world), `PadTalkPage` (the talk), `PadMenuPages`, `PadQuestionPage`, `PadTypingPage` and `PadTextFields` (typing), `PadPageFrame` (the tabs), `PadList`, `PadAmountPage`, `PadLogbookPage`, `PadSpellsPage`, `PadBagPage` with `PadWalk` (the bag), `PadBagMovePage` (a thing in hand), `PadExchangePage` (search, contents, a companion's belongings), `PadThingPanel` (the details of a thing), `PadShortListPage` (a small menu), `PadCharacterPage` with `PadCharacterSheet` (the character sheet, levelling), `PadAnswersPage` (a question of the pad), `PadReadingPage`, `PadRestPage`, `PadFatePage`, `PadLandMapPage` (the map of the land), `PadTownMapPage` (the map of a town), `PadMapNotes` (notes on both), `PadSchematicsPage`, `PadHud`, `PadLook` and `PadGrowth` (the size of the text and the margin), `PadTargetWords`, `PadPlate`, `PadTargetMenu`, `PadTargetMenuPage`, `PadChance` (the words of a chance) | `TerrainViewerAreaHover`, `ViewerCursor`, `ViewerHoverRing`, `HoverRingPictures` (its pictures in HD), `TerrainViewerInterfaceModes`, `ViewerWindows` (their shape and list), `FateWindow`, `ViewerPad`, `ViewerPadChoice`, `ViewerPadChoiceAsks`, `ViewerPadSlots`, `ViewerPadActiveSpells`, `ViewerPadPapers` (a paper that is taken and read), `ViewerPadTurn`, `PadFightDrawer` (draws the marks of a fight), `ViewerPadCompanions`, `ViewerPadWorld`, `ViewerPadTargetMenu`, `PadCanvas`, `PadKitPictures` and `PadKitFiles` (the kit at the size of the window, the theme in use), `ViewerPadMenu`, `ViewerPadTalk`, `ViewerPadPages`, `ViewerPadBag`, `ViewerPadCharacter`, `ViewerPadReading`, `ViewerPadSchematics`, `ViewerPadHud` | [interface-modes](interface-modes.md), [a window](code-structure.md#a-window) |
| Bars of the game view: hotkeys, counters, lights, life bars; the panes over the message window from the kit | `HotkeyRules` | `GameSessionHotkeys`, `GameSessionBarLights` | `InterfaceBarVisibility`, `StripPaneParts` | `TerrainViewerAreaGameBar`, `AreaGameBarPanel`, `TerrainViewerHotkeyBar`, `ViewerBarCounters`, `AreaKitPane` | [terrain-viewer](../rendering/terrain-viewer.md) |
| Music, voices and sound effects | `SoundCueRules` | `GameSessionSound`, `SessionSoundCues` | `AreaSoundListener`, `AreaStrikeWeapon`, `SceneryLoopSounds`, `AreaItemMoveSounds` | `ViewerSound`, `ViewerSoundItemMoves`, `ViewerSoundAreaMusic`, `ViewerSoundWorldEvents`, `ViewerSoundDialogVoice` | [sound-cues](../audio/sound-cues.md) |
| HD pictures and the Steamwoven look of windows | - | - | `HdPresentation` | `HdPackSource`, `TerrainViewerHd`, `SteamwovenKit`, `SteamwovenLayout`, `SteamwovenKitStore`; WebP pictures: `HdWebp`, `GodotWebp`; the install from an archive: `HdArchive`, `HdArchiveInstaller`, `HdArchiveLook`, `LauncherHdArchive`; the Steam pictures made from the game: `SteamSeriesD`, `LauncherSteamPictures` | [hd-pack](../formats/hd-pack.md) |
