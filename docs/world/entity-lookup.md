# One lookup for a critter and its things on every map (ARC-WORLD-5877)

The original keeps one object wherever it stands ([PS17, PS20](../architecture/original-persistence.md)). Here an object's data row stays in the listing of its home map, so a companion the hero carried to a map of another number
has no row, no seed holder and no key among the shown map's. A critter the session created (a summoned one, a script's, a generator's copy) has none either. A reader that asks the shown map alone answers "nobody" for both.
The mistake has three forms: the row is looked up in the shown map only, the seed of the shown map only, or a session record is asked with a key made from the shown map's number.

## The query

`IAreaKnownObjects` (`src/Arcanum.World/Objects/AreaKnownObjects.cs`), made by `AreaInventoryHost.Known(session, shownMap)`. It is narrow and keeps nothing, so a small class can be given it alone.

| Question | Ask |
| --- | --- |
| the stored row of a critter, alive or dead | `Critter(entity)` |
| the critter drawn under a key on the shown map | `CritterOf(key)` |
| the stored row of an item: held, worn, taken, lying | `Item(entity)` (over `AreaInventoryHost.KnownRow`) |
| whether the critter stands or lies on the shown map | `StandsHere(entity)` |
| whether it is no object of the shown map any more | `Gone(entity)` |
| the recorded cell and offset of one the map's data does not list | `Place(entity)` |
| combat fields and worn items | `AreaCombatHost.Build`, `Fields`, `Worn`, `WornItems`, `HeldItemFields` without a map number |
| the list a critter holds | `GameSessionOwner.QueryNpcHolder`; inside the session `NpcHolderSeed` |

The resolver keeps a few windows of a map only, so a companion of the party is also known by the record its group holds (`AreaInventoryHost.PartyRows`).

The row's cell is the one of the home map's data. Where the critter stands now is told by the AI host's movers, the companion group or `Place`.

## The census and its guard

`tools/local_dev/entity_lookup_census.py` finds every lookup by one map in `src/` and compares it with [`entity-lookup-census.tsv`](entity-lookup-census.tsv): one line per file, member and kind of lookup, with a verdict and its reason.
`right`: finds a carried companion and a created critter (the lookup is one step of several, or a walk others complete). `never`: asks for something neither can be. `open`: wrong, with the issue that repairs it.
The test `tools.local_dev.test_entity_lookup_census` fails when a reader appears that the census does not hold, and prints which query to use; a repaired reader must leave the census. The scan is textual: a map's rows handed to
another method under a new name, or a list walked by hand, is not found.

`--list` prints the readers, `--summary` counts the verdicts. The files of the lookup itself are named in `OWNERS`.

## What was wrong away from home and is repaired

| Reader | What the player saw |
| --- | --- |
| `TerrainViewerBloodPools` (#5824) | a companion killed on another map, and a created critter, left no pool of blood |
| `ViewerBodiesStyles` | a translucent, shrunk or invisible companion was drawn as a plain one |
| `ParticipantName`, `AiName` | the list of a turn-based round showed the companion's internal id instead of its name |
| `BubbleOwnerGone` | the text over a companion that was destroyed or switched off stayed |
| `AreaCompanionOrders.Target` | an attack order at a companion or created critter under the pointer had no target |
| `AreaRoundScan.Facts` | a companion destroyed or switched off kept its place in the round |
| `AreaAiHost.Exists`, `Gone` | the body of a companion was no object for the AI, so who had it in mind forgot it at once; one that decayed or was switched off still counted as there |
| `AreaScriptHooks` catching thief | a companion's own script did not run when it noticed a theft or saw one as a witness |
| `AreaConversationHost.ListenerFacts` | a line said to a companion used the hero's gender and race |
| `AreaItemScriptHost.IsIdentified`, `AttacheeName` | a script that asks whether an item is identified stopped as "not ready" for a companion's item; the item was named by its type |
| `AreaInventoryHost.Weight` | an item taken from a companion had no weight in the list |
| a refused hand-over in a dialog | the item of a companion had no cell to lie on; at home it lay on the cell of the map's data, not where the companion stood (ARC-WORLD-5887) |
| `AreaRestockHost.Wielder` | an item the companion picked up on another map was judged by its type, not by its own state |
| `AreaRestockHost.Schedule`, `Persistent`, `RestockDomain.Fire`, `GameSessionOwner.RegenerateInventory` (ARC-WORLD-5892) | the goods of a companion dismissed on another map were never restocked there |
| `GameSessionOwner.PlacedDestroyed` | the goals of a destroyed companion ran on |
| `AreaUseScriptHost.Companion`, `WorldAssembly.ScriptNpcBuild`, `ScriptNpcWorn` | a script that named the body of a dead companion found no record, no list and no combat values |
| `AreaCombatHost.Build(runtimeMap, entity)` (ARC-SCRIPT-6309) | right for companions, but a critter the session created on the map had no combat values: no script could read, hurt, heal or transform it, and its dead or knocked-out body was drawn standing |
| `AreaCreatedCritters.SummonOf` | a creature a companion summoned took the companion's stored faction, not the one a script had set |
| `AreaProjectileFlights.CritterRow`, `RowEntity`, `AiFlyShot` (#5823) | an arrow or a throw of a companion, or at it, did not fly but struck at once; the hero's arrow at it was lost at a load |
| `AreaProjectileFlights.PresenceOf` and the target's cell of a flight (#5823) | an arrow at a companion that died while it flew missed the body; one that had left for a third map still counted as there |
| `AreaPickPocket.Pressed`, `RowOf` | right for companions (ARC-WORLD-5730), but a created critter could not be robbed; both are replaced by the query |

Three readers asked the AI scene's own list, which holds no follower of the hero, so they missed a companion at home as well (ARC-RENDER-5886):

| Reader | What was wrong for a companion |
| --- | --- |
| `ViewerSoundWorldEvents.NpcOf` (now `CritterRow`) | its attacking, fidget and alerted barks were silent; the original's sound getter (0x4F0ED0) has no follower test |
| `ViewerBodies.SyncTraitBodies` | under Polymorph it kept its own look; now `RefreshWornCompanions` gives its body the monster's art, alive or dead (0x452B00 tests only for a critter) |
| `ScriptNpcFacing`, `AreaUseScriptHost.ApplyTransform` | a transform gave the new critter its prototype's facing; the group's own facing goes over now (0x447E89 reads the rotation of the art shown, whoever the NPC is) |

Not repaired here: the body of a companion that died on its home map, which the AI host stands on its stored cell ([#6228](https://github.com/Simarglok/arcanum-steamwoven/issues/6228)).

## Tests

`AreaCarriedCompanionEverywhereTests` takes one companion through joining, an order, a changed look, a hit, its death, the map entered again, a load, a loot and its decay, once at home and once on another map, and compares every answer.
`CarriedCompanionFlight5823Tests` flies an arrow and a throw of a companion, and those at it, at home and away, in play and after a load.
`AreaCarriedCompanionRestockTests` dismisses it at home and away and restocks it. `AreaFollowerLineVoiceTests` says a line to a carried companion, `CreatedCritterRound5586Tests` asks for a created critter, `AreaCarriedCompanionPickPocketTests` for the press of the pick pocket. Opt-in: `QuestScenarioFallenCompanionRealDataTests`, `QuestScenarioCompanionCarryRealDataTests`.
Smoke stage `follower-home`: `ARC-WORLD-5877 native-smoke visitor-known PASS`, `ARC-RENDER-5824 native-smoke visitor-pool PASS`, `ARC-RENDER-5886 native-smoke companion-readers-home PASS` and `companion-readers-away PASS`.
