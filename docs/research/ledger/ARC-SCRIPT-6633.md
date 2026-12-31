# A second transform of a critter that is gone already (ARC-SCRIPT-6633)

2026-12-31. Source: [#6633](https://github.com/Simarglok/arcanum-steamwoven/issues/6633). Read in the exports of the retail 1.0.7.4 executable by one reader, level F1; nothing run. The scripts are read from the installed data. It settles for an NPC what [TZ7](scripts.md) read for an item and [R6517-3](ARC-SCRIPT-6517.md) inferred.

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6633-1 | transform of an NPC that is destroyed already (0x447220 case 0x28) | Nothing stops it: the case takes the attachee of the run as it is, and neither the script call (0x441980, 0x4449B0) nor the field reads (0x406CA0) test the destroyed flag. The destroy (0x43CCA0) frees nothing and leaves the location, damage, fatigue and picture, so the shares (0x4AB400, 0x4AB430) answer as before. | In the original |
| R6633-2 | where the second critter stands (0x4ED8B0, 0x43CBA0) | On exactly the same tile: the creation asks for no free tile. It has the old critter's shares and rotation and the inventory of its own prototype. The first new critter is not touched. | In the original |
| R6633-3 | the destroy after it (0x43CCA0) | It returns at once on the flag: no second destroy script, no drops, no leader links, no spell ends. | In the original |
| R6633-4 | how often one blow asks (0x4B4390) | Once for each damage. The guard 0x5FC26C stops only a damage dealt from inside a taking-damage script, not the next damage of the same blow. | In the original |
| R6633-5 | who reaches it (installed data) | Kerghan's second form (27388) in the last fight at 50 hit points or fewer, struck with a weapon whose hit script damages: the axe Harrow (prototype 6051), which an NPC of the Wheel Clan carries, or by chance the weapon 6150 of Caladon's sewers (30041; not played). Harrow's hit script 1175 damages twice (lines 39 and 40), then the blow does. Each of the three asks his script 3087, so **one blow makes three third forms** (27389), not two. With more than 50 hit points before the blow the later damages make fewer. | Reached |
| R6633-6 | Steamwoven | Original: as above (`AreaUseScriptHostGoneCritters`). Steamwoven: one third form. The switch is the one of R6517-3, `GoneTargetAsksDamageScript`; a gone critter is asked nothing that could transform it again. | Doubtful behaviour (the owner's rule of 2026-12-27) |

Ours removes a created critter from the session, so before this change the second ask found no object at all and the script did not run, whatever the switch said. The host now keeps the row, tile, shares and facing of the last critter a transform destroyed. It is not saved.

**Limits.** Only a transform into a critter is repeated; a gone creature that would become an item is refused, and no installed script reaches it. The spells that end with the first destroy (0x459740) could move the maximums and so the shares of the second in the original; ours gives both the same shares.
