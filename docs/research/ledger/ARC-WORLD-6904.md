# A raised NPC that its map's data holds dead is alive (ARC-WORLD-6904)

Source: [LR12](world.md) (the dead test 0x45D8D0: maximum hit points minus damage, nothing else) and [R6500-1](ARC-COMBAT-6500.md) (the raise 0x4B58C0); nothing new was read in the executable. Both rule
modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6904-1 | who is dead | The original keeps no mark of a dead one beside its damage, so a raise is enough. Ours held a body of the map's data for dead while an inventory seed marked it, whatever its life record said: in `QueryNpcDead`, and in the lists of the holders (`QueryMapInventory`, `QueryMapHolder`, `QueryNpcHolder`, the loot). Now the life record tells once there is one, and the seed's mark only before it (`LifeDomain.Dead`). A raise also moves `QueryHolderListVersion`, so a list a host keeps is read again. | Project fault, fixed |
| R6904-2 | the bodies of the installed maps | 72 on ten of the 79 maps (of the world map only the window at the crash site). The flags of 62 allow a raise: 43 in Kerghan's castle, 8 in the Black Mountain Clan mines, 7 at the Wheel Clan, one each in the wolf cave, the Crash Site cave, the sewers of Caladon and the haunted castle of Ashbury. The one in the Crash Site cave has a raise script too, which was not run here. The four at the crash site, one in the wolf cave, four at Tulla and Pelonious Schuyler refuse Resurrect and Reanimate. | Data |
| R6904-3 | a record without a raise | A record made of the stored state keeps the stored damage. 71 of the bodies store the 32,000 of a death; Pelonious Schuyler stores 45, over his maximum. An effect moves the stored damage by the change of the maximum, a body's too: gloves with willpower -1 put on a body in its loot window (effect 215) would leave 31,999. The original's test still has it dead, ours reads the 32,000, so an effect on a dead one never leaves less than that, and the first record of a body (an effect, or the timer of a load put on it) starts from the 32,000 when it stores less (`LoadedLife`). This also holds for one the session killed, which such an effect made count as alive before. | Project fault, fixed |

`BodiesDeadInDataCensusRealDataTests` holds the numbers, `QuestScenarioRaisedBodyOfTheMapRealDataTests` raises the bodies of the mines and the wolf cave.

## Every reader

What changes for an NPC the map's data holds dead, after its raise. Before the raise and after a new death nothing changes. The AI's own life (`Status`) had it alive before.

| Reader | Before | Now |
|---|---|---|
| Click, hover and loot (`AreaCombatTarget.Dead`, `LootItem`) | its inventory opened as a body's, and its things could be taken from the living one | it is a living NPC: no loot, the hover shows it alive, a fight can aim at it |
| Pick pocket | refused, as from a body | allowed |
| Talk: the speaker's dead gate, the crafter's and the schematics' refusal | refused, or only the words for the spoken-with dead | it talks, when it has a dialog |
| The script condition "is dead", the destroy point's test | dead | alive |
| The AI's step test (`MoverDead`) and a drop's and a line of fire's test (`CritterDead`) | others walked and shot through it | it holds its cell where the overlay knows it (see the limits) |
| Restock of its belongings | none, as for a dead one | as for any NPC |
| Wield check (`CheckWield`) and an item built by it | nothing done, refused | done |
| Level steps, missed steps, the step of a waiting follower | never got one | gets them |
| Companion: led by the hero (`Leads`), one that waits beyond the window, its row's cell | counted as a dead one | counted as alive |
| The follower array (`DeathGoneThrough`) | alive since [R6896-1](ARC-WORLD-6896.md) by a test of its own | the same question, and beside it whether a death by the session was gone through with |
| Charges of a creature at its death, the hiding by an eye candy | for a dead one | for a living one |
| Tile scripts of a carried companion (`NpcGoneOrDead`) | ran as for a dead one | run as for a living one |
| The stored cell of a dead companion's first move (`DeadCompanionWithoutCell`), the bodies a drop finds off their row (`MovedBodies`) | counted as a body | not a body any more |
| Body decay | asks the events, not this question | the same: a body of the map's data has no decay event, a new death makes one |
| Conjure Spirit | the dead stays dead, no life record is written | the same |

**Limits.** The picture still goes by the map's data: such an NPC is drawn lying, gets no fall at a second death, and may hold no cell before it moved ([#6909](https://github.com/Simarglok/arcanum-steamwoven/issues/6909)).
