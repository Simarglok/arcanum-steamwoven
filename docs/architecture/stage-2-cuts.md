# Stage 2: the cuts that stay inside the limits, and the state to close first

Epic [#5894](https://github.com/Simarglok/arcanum-steamwoven/issues/5894) cuts parts out of `GameSessionOwner` and `TerrainViewerApp`
into classes of their own. A new class may reach back in at most 10 ways (session) or 40 (client). Five of the six parts planned first were
over that ([port report](../workflow/port-report.md)). This page says which cut to make instead, why, and in which order. It is a plan:
no game code has changed for it (ARC-DEV-6001).

**In short.** Every part has a cut inside its limit, except the reaction to a changed load, which stays in the session. The parts were too wide
because whole files were taken: until its step A `GameSessionSpellRuns.cs` also destroyed used items and held 13 hooks that the host sets, and `GameSessionProjectiles.cs` also decided
what the hero throws. The new cuts take the state of a part with the methods that keep it, down to single members.

## The recommended cuts

The rows are in [`ports.tsv`](../../tools/il-compare/ports.tsv) (a cut that is made has a row under its class); `./arcanum port-report` measures them on any commit. *Later* is the number once
the session's state classes are closed (row `view` of the list: reading such a class is no way back then, changing it still is).

| Cut | Limit | Before | Now | Later | What it takes | Moves | Open side |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `session-flights` | 10 | 21 | **2** | 2 | Shots, missiles and projectiles in the air, their saving. Not: what the hero throws, where a thrown item lands | 626 lines | 22 members |
| `session-object-flags` | 10 | (41) | **4** | 3 | Flags and changed looks that spells and scripts wrote on objects | 243 lines | 11 members |
| `session-spell-runs` | 10 | 41 | 11, **9** with the clock and the event queue as views | 8 | The table of running spells, the maintain bar, their events | 275 lines | 10 members |
| `session-item-weight` | 10 | 55 | **6** | 3 | What an item weighs and what the hero carries. Not: what follows from a changed load | 97 lines | 10 members |
| `client-eye-candy` | 40 | 67 | **30** | - | Playing and drawing eye candy, and its light | 499 lines | 26 members |
| `client-bodies` | 40 | 58 | **35** | - | Standing and walking bodies: armed, worn and changed looks | 603 lines | 34 members |
| `client-fallen` | 40 | (58) | **35** | - | The fall and the lying body | 269 lines | 18 members |
| `client-sound` | 40 | 39 | **39** | - | As planned before | 8 files | 95 members |

- **The spell runs fit** (9 since #6075, without any view: a spell event is given the spells' host and no longer asks for the event pass). Before it they fitted once two of the classes they read were handed to them: 11, 9 without the reads of `_clock` and `_events` (measured with a `view` row of only
  these two). Both are closed classes already, so no earlier step is needed. With the inventory closed too it is 8; it is used for one thing, `ReleaseRun`.
- **As a class the spell runs have 34** (`SpellRunDomain`, #6076; accepted by the owner on 2026-12-26 for this class only). Its own port has 3 members: `HeroEffectiveStat`, `EventClocks`, `DrainCritterStarts`.
  The other 31 are the host's interfaces that come with each call, as they did before the cut: `ISpellRunHost` (27) and `ISpellInvocationWorld` (4). The 9 above was measured without them. The
  report shows the two apart since #6136: 3 kept and 31 passed ([the classes after the cut](#the-classes-after-the-cut)). They are real ways: the host that passes itself, `SessionSpellCaster`, holds the session, so through them
  the spells reach the rest of the game.
- **Landing a thrown item stays in the session.** `LandThrownItem` puts an item on the ground, which is a rule of the inventory. With it the flights would have 7 and know the inventory.
  It also takes the shot out of the flights' lists, three writes that step A turns into one method of the flights.
- **Object flags are a cut of their own**, not part of the spell runs: together they have 16 (12 later). They changed with the attack files at least as often as with the spell files.
- **The bodies become two classes.** The living one stands lower. It tells the fallen one that a look changed (`RedrawBody`, `RedrawFallen`, `_fallenStamp`),
  asks it who lies there (`_fallenBodies`, `FallenVisitorsHere`), and these five are in its 35.
- **The sound had no room.** With `TerrainViewerEyeCandySounds.cs` it had 41, until two members that are not sound left it (step A, below). That file belonged to the cut from then on.
- *Open side* is how many of its members the rest of the old class uses. They become the public side of the new class or forwarders.

### What changes together

A cut that parts what always changes together would be worse than none. Counted over the merges into `main` since 2026-10-01, by the member a line belongs to:

| File | Merges | Changed the cut | Changed the rest | Both |
| --- | --- | --- | --- | --- |
| `GameSessionProjectiles.cs` | 26 | 15 | 16 | 5 |
| `GameSessionSpellRuns.cs` | 38 | 9 | 31 | 2 |
| `GameSessionObjectFlags.cs` | 13 | 3 | 12 | 2 |
| `GameSessionCarry.cs` | 9 | 4 | 6 | 1 |

In the client, by files: the light of eye candy changed only with eye candy (4 of 4), the wisp glow never with it (0 of 4) but with the area's light (3 of 4), so it stays
with the lighting. The fall changed with `TerrainViewerAttack.cs` in 5 of 7 merges and with the body files in none.
The weakest line is between eye candy and `TerrainViewerScriptEyeCandy.cs`: 6 of its 12 merges changed both. Together they have 42, two over.
It can join when two ways back are gone.

## Why the first cuts were too wide

Each name behind the first numbers, in four groups. *Moves along*: state or a method that only this part needs, declared elsewhere. *Other state*: belongs to a
domain or host that will be a class of its own. *Core*: every part gets it. *Real*: a true way back.

| Part | Sum | Moves along | Other state | Core | Real |
| --- | --- | --- | --- | --- | --- |
| Flights | 21 | 4 | 9 | 2 | 6 |
| Spell runs | 41 | 0 | 21 | 5 | 15 |
| Carry load | 55 | 3 | 34 | 2 | 16 |
| Eye candy | 67 | 0 | 36 | 19 | 12 |
| Bodies | 58 | 9 | 16 | 17 | 16 |

**Flights**
- Moves along: `_npcArrows` and its `Add`, `Item`, `Remove`. The arrows of NPCs stand in the file of the NPC attack.
- Other state: `_equipment`, `_goals`, `_inventory`, `_inventory.ReplacePlaced`, `Carried`, `HasItemRuns`, `HeldKind`, `HeroHeld`, `QueryItemOff`.
- Core: `NoChange`, `Reject`.
- Real: `HeroCarryFacts`, `HeroSkills`, `LandNpcItem`, `MissileIsSaved`, `PlaceHeroItem`, `QueryHeroAttack`. All but `MissileIsSaved` come from choosing or landing a throw.

**Spell runs**
- Other state: `_clock`, `_events` with `RemoveAll` and `ScheduleAfter`, `EventClocks`, `_danger` with `Put`, `_durability` with `Item`, `_equipment`, `_inventory` with `ReleaseRun`,
  `_maps`, `DroppedItemOf`, `HeldKind`, `IsItemDestroyed`, `ItemInFlight`, `LiesLoose`, `LooseCell`, `NewDurabilityRecord`, `QueryEntityChanges`.
- Core: `_limits`, `Changed`, `NoChange`, `Reject`, `RejectItem`.
- Real, from the runs: `DrainCritterStarts`, `HeroStatContext`, `QueryHeroLife`, `QueryHeroStats`, `SavedCasts`, `_passWorld` with `Fire`. The three of the hero are one question,
  `HeroEffectiveStat`, which belongs to the hero.
- Real, from other work in the same files: `ApplyChanges`, `DestroyAtLine`, `DestroyObject`, `HeroNamedItem`, `Life`, `RemovalAtLine`, `RemovalRefusal`, `WithWrittenEffects`.

**Carry load**
- Moves along: `_encumbranceEffect`, `_passNpcEncumbranceEnds` with `Add`.
- Other state: `_inventory` with eight changes (`Changing`, `Item`, `NpcListChanging`, `Replace`, `ReplaceMade`, `ReplacePlaced`, `SetWeight`, `Writing`), `DroppedCell`, `HeroHeld`,
  `NpcHolderSeed`; `_events` with `Relocate` and `ScheduleAfter`, `_clock`, `EventClocks`, `IsPending`, `OneMapKinds`, `StrayMaps`; `_effects` with `AddRange` and `Item`; `_hero` with
  `HeroFacts` and `Query`; `_life` with `Item`; `_deadByLife` with `Clear`; `_maps` with `DropChanging`; `_advancement`, `_party`.
- Core: `_limits`, `RejectEffect`.
- Real: `HeroStatContext`, `Life`, `NpcSectorAptitude` with `Invoke`, `NpcStats`, `NpcStatsOverSheet`, `PassWorldAs` with `StoredStats`, `Resolve`, `WithHoldFlags`, `WithLevelledLife`,
  `_passFirings` with `Add`, `_passWorld` with `CritterFacts` and `CritterStoredEffects`.

**Eye candy** (core here is what all drawing parts share)
- Other state, sound (13): `_audio` with `Reposition` and `Stop`, `_audioVolumes`, `_positionalVoices` with `Item` and `RemoveAll`, `_soundListener`, `AreaSoundCatalog`, `HeroDeathCovering`,
  `MovieCovering`, `PlayCueAt`, `ViewListener`.
- Other state, hosts of the world and of casting (24): `_aiHost` with `DeadCritter` and `Gone`, `AreaAiHostNow` with `FacingOf`, `_areaCompanions` with `Moved`, `_conversationHost` with
  `TakeEyeCandies`, `_useScriptHost` with `TakeEyeCandies`, `UseScriptHost` with `TrapBaseline`, `_spellCaster`, `_castHostMap`, `ShownCastMapNow`, `SpellCasterNow` with `CastIdOf` and
  `StopScriptEyeCandy`, `_spellCastMap` with `IdOf` and `Row`, `_spellData`, `_spellDataTask`.
- Core: `_areaPortals`, `_canvas` with `SetAreaMovingBodies` and `SetAreaRelitExtra`, `_extraVisuals` with `Item`, `_groundReported` with `Add`, `AreaFrames` with `Add`, `AreaMovingCommands`,
  `CreatedCell`, `CritterPoses`, `ExtraArt` with `Add` and `Load`, `HeroWorldCell`, `LiveCell`, `SpellMapActive`.
- Real: `_spellLogSeen`, `AiSpellTook`, `AreaLineOfFireNow`, `EyeCandyNotPlayed`, `FireBurnerFor`, `FlushSpellLog`, `ObjectTargets`, `PostSpellLog`, `PublishWorldSelection`,
  `RefreshAreaStatus`, `ScriptCarriedHere`, and the client itself given to `ViewerSpellMissileLive`.

**Bodies**
- Moves along: `_livingBeforeRebind` with `Clear`, `_weaponArtOldDrawing`, `FidgetBody`, `FidgetStandClip`, `NoteLivingCompanions`, `NpcT0Body`, `PlaysStand`, `TryBodyVisual` (nine with `Clear`).
- Other state: `_aiHost` with `ArmedBody`, `ArmedWalk`, `ArmedWalkArt`, `ArtOf` and `FidgetBody`, `_areaCompanions` with `Commands`, `_combatHost` with `Build`, `Fields` and
  `HeldItemFields`, `_companionTemplates`, `_gameSettings`, `_inventoryHost` with `Of`.
- Core, the list of all moving bodies of a frame: `_canvas` with two changes, `_extraVisuals` with `Item`, `ExtraArt` with `MappedName`, `_groundBodies`, `_groundOnly`, `_groundStamp`,
  `PreparedFor` with `Add`, and the bodies of eye candy, portals, projectiles, scenery and missiles. `AreaFrames` and `AreaMovingCommands` gather them from every part, so both stay in the client.
- Real: `_attack`, `_attackNotice`, `_dyingBarked` with `Clear`, `_heroKnockdown`, `AiMoverCommands`, `AreaCompanionCommands`, `AttackApproaching`, `AttackMapActive`, `CreatedCritterMaps`,
  `GroupHolds`, `HeroInCombatMode`, `NoteGaitFrame`, `PlayDyingBark`, `RebuildGroupOnCompanionDeath`, `WorldMilliseconds`.

## The other cuts that were measured

Measured with `./arcanum port-report --plan` at `7aec57e70`. The last number of a session row is the one with the state classes closed.

| Part | Cut | Ways back |
| --- | --- | --- |
| Flights | The recommended one with landing a thrown item | 7, later 6 |
| | Only the shots, without projectiles, missiles, saving and the arrows of NPCs | 8, later 7 |
| Spell runs | The table with `HeroEffectiveStat`, the last college and all of the saving | 19, later 16 |
| | The recommended one with the last college, all of the saving, and object flags | 16, later 12 |
| | The recommended one with the last college | 13, later 10 |
| Carry load | All of it, hero and NPCs | 56, later 47 |
| | NPCs only: marks, level, drain | 42, later 34 |
| | The marks on changed item lists and the level they settle | 21, later 14 |
| | Only the marks, without settling them | 10, later 8 |
| | Only the level of an NPC and what it carries | 12, later 7 |
| | The drain of an overloaded NPC | 23, later 20 |
| | The effects on NPCs | 26, later 21 |
| | Item weight with the hero's encumbrance | 24, later 18 |
| Eye candy | Without its sounds | 56 |
| | Eye candy, light and script eye candy | 42 |
| | Eye candy, light and sounds | 42 |
| | Eye candy, light and wisp glow | 35 |
| | Script eye candy alone; spell missiles alone | 25; 28 |
| Bodies | Without the part in `TerrainViewerAttack.cs` | 41 |
| | Only the looks; only the moves | 29; 23 |
| | The fall with the gathering of all bodies of a frame | 53 |

**The reaction to a changed load is not cut out.** As a whole it stays far over the limit, with all state classes closed too (34 for the NPCs, 18 with the hero's side). The names
show why: it watches every change of items, effects and stats and answers with effects, events and life steps. That is the settling at the end of a change, whose order `Revise` keeps
and the epic does not touch (decision 2). Two pieces fit by their number, the marks (8 later) and the level (7 later), but they are halves of one thing: the marks count the item moves
that make a kept level old, and settling a mark reads the level. Apart, a change of the rule would have to be made in both and in the session, which would still settle.
The formulas are already in one place, `CarryRules` in `Arcanum.Simulation`.

Script eye candy and spell missiles fit alone. By the rule of stage 3 they are cut out only when game work goes there.

## The state of the session

Counted on the source of `01f4d434c` by a script that follows types and local names. *Open* is a list, set, dictionary or array of a state class that other code can change;
*settable* a member that other code can assign. *Direct writes* stand outside the class and change such a member: in play, and while a session is created or restored.
*By method* are calls from outside of the class's own changing methods. Classes that a state class holds are counted with it.

| Domain | Open | Settable | Writes in play | At restore | Methods, files | By method | Who writes most |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Inventory | 15 | 11 | 100 | 16 | 57, 26 | 139 | NPC transfer, barter, hero's grid, object lifecycle |
| Combat | 3 | 10 | 50 | 7 | 27, 8 | 0 | Rounds, stealth, combat mode |
| Story | 13 | 3 | 38 | 16 | 21, 8 | 0 | The owner's own file, kill log, town maps |
| Equipment | 1 | 0 | 26 | 1 | 16, 12 | 0 | Equipment, durability |
| Durability | 5 | 0 | 20 | 5 | 13, 10 | 0 | Object lifecycle, generators |
| Effects | 8 | 0 | 17 | 6 | 7, 2 | 0 | Hero's effects, NPC effects |
| Life | 1 | 1 | 15 | 2 | 10, 8 | 0 | NPC effects, blindness, healing |
| Advancement | 2 | 0 | 10 | 2 | 9, 3 | 0 | Advancement |
| Hero, script values | 3 | 0 | 7 | 4 | 4, 2 | 35 | Item scripts |
| Reaction | 1 | 0 | 6 | 1 | 4, 3 | 0 | Loyalty, danger |
| Experience | 1 | 0 | 1 | 1 | 2, 1 | 0 | Experience |
| Map changes | 0 | 1 | 1 | 0 | 1, 1 | 16 | NPC load |
| Danger | 2 | 1 | 0 | 2 | 2, 1 | 16 | - |
| Party | 4 | 0 | 0 | 0 | 0, 0 | 33 | - |
| Generators, sound | 0 | 0 | 0 | 0 | 0, 0 | 20 | - |
| **All** | **59** | **27** | **291** | **63** | **153, 60** | **259** | |

The study of 2026-12-25 had 34 open collections and about 232 direct writes. This count is higher because it also takes arrays, settable members, the parts that a state class holds, and
writes through a local name. Party, generators and sound are closed in all but name: only their members have to
become private. Danger and map changes nearly are: one callback each is set from outside (`Here` at creation and restore, `DropChanging` by the load of NPCs).

Some state has no class yet and stands as fields in the session. What other files write there is work for step A of its cut:

| State | Fields | Written from other files | Where |
| --- | --- | --- | --- |
| Flights | 9 | 18 times in 7 methods | NPC attack, strike on objects, throw at a place, goals, object lifecycle, and `LandThrownItem`, which the cut leaves in the session |
| Spell runs, last college | 7 | 4 times in 2 methods | The event pass, a seam for tests |
| Object flags, changed looks | 3 | once | Object lifecycle |
| Goal runs | 6 | 4 times in 3 methods | The event pass, critter states, saving |
| Sectors and residency | 4 | 8 times in 4 methods | Change of place, the owner's own file |
| Change of place | 2 | once | Those who come along |
| Load marks | 7 | twice | Item weight, NPC effects |
| Hotkeys | 3 | never | - |
| Newspaper, bar lights, encounters | 4 | 4 times in 2 methods | Newspaper event, the owner's own file |
| Lists of one event pass (`_pass...`) | 16 | 34 times | 15 files; they live for one pass and are no domain |

## The order

One step is one PR, a cut is two (decision 5 of the epic). Steps 1 to 4 can go side by side: each has its own state, and no two of them write in more than two common files, named under
*Shared files*. Steps 5 to 7 follow step 4 one after another, because they share up to seven files with it and with each other. Sizes are direct writes to replace by methods of the state
class; the restore of each class moves into it in the same step.

| Step | What | Writes | Methods, files | PRs | Shared files | What it unblocks |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Close combat and its round (done, #6015: `CombatDomain.cs`) | 57 | 27, 8 | 1 | AI and danger (3), object lifecycle (4) | All session cuts, by decision 4 |
| 2 | Close story, the hero's script values (done, #6016: `Story.cs`) | 65 | 25, 9 | 1 | Owner (3, 4), item scripts (6) | All session cuts, by decision 4 |
| 3 | Close life, effects, advancement, experience, reaction; danger and party in name | 63 | 32, 15 | 1 | AI and danger (1), owner (2, 4), healing (4) | All session cuts, by decision 4 |
| 4 | Close equipment and durability (done, #6018: `EquipmentDomain.cs`, `DurabilityDomain.cs`) | 52 | 24, 18 | 1 | Object lifecycle (1), healing (3), owner (2, 3) | Steps 5 to 7 without conflicts; all session cuts, by decision 4 |
| 5 | Inventory: gold, stacks of gold and ammunition, the hero's grid, weights (done, #6019: `InventoryDomain.Stacks.cs`, `.Grid.cs`, `.Weights.cs`) | 49 | 30, 13 | 1 | Seven with step 4 | Step 6 |
| 6 | Inventory: worn by NPCs, slots, identified, item fields, item scripts, generated once (done, #6020: `InventoryDomain.NpcWear.cs`, `.Holders.cs`, `.ItemRecords.cs`) | 49 | 24, 16 | 1 | Six with step 5 | Step 7 |
| 7 | Inventory: seeds, number marks, the callbacks of the load; map changes in name (done, #6021: `InventoryDomain.Seeds.cs`, `.Moves.cs`, `.Objects.cs`) | 19 | 10, 6 | 1 | Object lifecycle, owner, restock | All session cuts, by decision 4 |
| 8 | `session-flights` (done, #6070 and #6071: `FlightDomain.cs`) | 18 | 7, 6 | 2 | NPC attack | - |
| 9 | `session-object-flags` (done, #6073 and #6074: `ObjectFlagDomain.cs`) | 1 | 1, 1 | 2 | - | - |
| 10 | `session-spell-runs` (done, #6075 and #6076: `SpellRunDomain.cs`) | 4 | 2, 2 | 2 | - | - |
| 11 | `session-item-weight` (done, #6077 and #6078: `CarryDomain.cs`) | 1 | 1, 1 | 2 | - | - |
| 12 | `client-eye-candy` (done, #6079 and #6080: `ViewerEyeCandy.cs`), `client-bodies` (done, #6081 and #6082: `ViewerBodies.cs`), `client-fallen` (done, #6083 and #6084: `ViewerFallenBodies.cs`), `client-sound` (done, #6085 and #6086: `ViewerSound.cs`) | - | - | 8 | `TerrainViewerAttack.cs` | - |

- **Step 3 is done** (ARC-DEV-6017): the seven classes hand out read-only views of their own lists and are changed by their methods only. The danger class gets the question for the
  hero's map when it is made. `EffectDomain` has a file of its own.
- **Steps 5 to 7 share one class in parts by topic**, `InventoryDomain*.cs`: a step takes its lists out of `InventoryDomain.cs` into a part with the methods that change them, and
  their piece of the restore out of `InventoryDomain.Restore.cs`, whose order of checks stays. After step 7 no state class of the session is changed from outside or hands out
  a collection others can change: the lists `state-write` and `open-collection` are empty.
- The session cuts have what they waited for: `SessionCore` (#5913) gives a part the version, the hero's place, the random numbers, the rules and the difficulty, `Revise`, and the
  answers `Changed`, `NoChange` and `Reject`. Of what the cuts call core (above), `_limits` is not in it: they are fixed values, none of the four recommended cuts reads them, and a part
  that does is given them by itself. Answers of another type (`RejectItem`, `RejectEffect`) go with their topic.
  With the three answers in the core `session-object-flags` has 1 way back, none later (4 and 3 in the table above); the other three cuts stay as they were.
- The client cuts have what they waited for: `ViewerScene` (#5914) gives a part the game, map, mode, walker, kit lists and rules.
  Of what the cuts call core (above), the canvas and the lists of a frame's bodies are not in it: they are drawing, not the running scene. The client cuts do not wait for the session's state classes.
- **By the numbers no session cut needs a closed domain.** That all four wait for steps 1 to 7 is decision 4 of the epic, not a result of the measurement. What closing brings them is a
  smaller number (column *Later*) and that nobody changes the state they read behind their back.
- The seven closing steps replace 354 writes. They are more work than the four session cuts, and they are what keeps rules from being changed past their owner.
- `session-flights` comes first among the cuts: most state, fewest ways back, and its other half (what the hero throws) is a rule that stays beside the attack.
- `client-bodies` goes before `client-fallen`, which uses it.
- `client-eye-candy` is done (#6079, #6080): the class `ViewerEyeCandy`, [the shape of the client cuts](code-structure.md#a-class-cut-out-of-the-client). It had 34 ways back on `main` before the cut (the 30 above are of `7aec57e70`). As a class it has 23: a field that is read and changed counts once in the port.
- `client-bodies` is done (#6081, #6082): the class `ViewerBodies`. The rest of the client calls `NoteRewielded`, `WasRewielded` and `CloseBodyArchives` and reads art through `ReadFallenPose` and `ReadCritterArt`; the
  bodies tell the fallen ones that a look changed (`RedrawFallen`, `RecheckFallenBodies`, both with the fallen bodies). It had 34 ways back on `main` before the cut; as a class it has 25. `client-fallen` had 32 after step A, 35 before.
- `client-sound` is done (#6085, #6086): the class `ViewerSound`, nine whole files, the sounds of the eye candy among them. It had 38 ways back on `main` of 2026-12-26 before the cut (without the sounds of the eye candy 39 before step A, with them 41). As a class it has 27: 25 in the port and two small ones given in calls.
  Three came off because the palette's view of the sound (`BindAudioPalette`) and the map row of an entity (`EntityRow`) are no sound and went to the panel and to the inventory. The movies, the slides of a death, the end of
  a dialog and the change of place call methods of the sound (`SilenceForMovie`, `PlaySlideSound`, `StopDeathSound`, `VoiceFinalLine`, `ReleaseDialogVoice`, `ForgetSceneTiles`, `ForgetDyingBarks`) instead of changing its state.
- Step A of `client-fallen` is done (#6083): the cut is one whole file, `TerrainViewerDyingAnimation.cs`. Strikes, the AI, projectiles and script writes call `NoteDeath` for the dying animation of a kill, the companions call
  `NoteVisitorsChanged`, and `AreaFrames` and `NpcAnimationClip`, which stay in the client, call `RetireFallenBodies` and `FallenPoseOf`. The companions seen alive are counted anew by their own `NoteLivingCompanionsAfresh`. It had 30 ways back on `main` of 2026-12-26, 31 before the step.
- `client-fallen` is done (#6084): the class `ViewerFallenBodies`. As a class it has 25 ways back: a field of the client that is read and changed through counts once in the port.

### The classes after the cut

The report tells apart what a class keeps and what callers pass to it with a call ([the two numbers](../workflow/port-report.md#the-two-numbers)). The limit is for what is kept. Measured on
`bd3912ff0`, the `main` of 2026-12-26 with all cuts in; what the whole of stage 2 brought is on the page of [the checkpoint](stage-2-checkpoint.md):

| Class | Limit | Kept | Passed with calls | What is passed |
| --- | --- | --- | --- | --- |
| `FlightDomain` | 10 | 2 | 0 | - |
| `CarryDomain` | 10 | 3 | 0 | - |
| `ObjectFlagDomain` | 10 | 0 | 0 | - |
| `SpellRunDomain` | 10 | 3 | 31 | `ISpellRunHost` (27) and `ISpellInvocationWorld` (4); both lead back to `GameSessionOwner` |
| `SessionRestore` | 10 | 0 | 1 | The question for the hero's map (`heroMap` of `Read`). A static class: measured on `97d40c4b4` of 2026-12-31, since when the report counts static methods ([#6153](https://github.com/Simarglok/arcanum-steamwoven/issues/6153)) |
| `ViewerSound` | 40 | 26 | 1 | The question where an object of a script stands (`where` of `PlayScriptSound`) |
| `ViewerEyeCandy` | 40 | 22 | 1 | The question whether a light is near enough (`near` of `AddEyeCandyLights`) |
| `ViewerBodies` | 40 | 25 | 0 | - |
| `ViewerFallenBodies` | 40 | 25 | 0 | - |
| `FateWindow` | 40 | 12 | 0 | - |

## What the numbers do not say

- They are of today's code. The files move into topic folders first (#5909, #5910); the list names files without folders, so its rows stay valid. A renamed member or file stops the report with an error.
- *Later* assumes that a closed class is handed to the new one for reading. A `class` row names such a class and does not count it.
- A cut takes members out of the middle of a file. Step A moves them into a file of their own first.
- The counts of writes come from a script made for this page. It finds a write by the name of the method (`Add`, `Remove`, `Clear` and the like) and by assignment, and follows a local
  name to where it came from; a list given on as an argument counts once. The test of #5912 keeps the count from then on, by its own rule.
