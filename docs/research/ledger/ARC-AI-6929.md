# An NPC with negative hit point points, and whom the AI's square lists (ARC-AI-6929)

2027-01-01, the functions read in the decompiled C; nothing run in the original. Source: [#6929](https://github.com/Simarglok/arcanum-steamwoven/issues/6929). Both rule modes, no switch: a technical
fault of ours. No save schema change. Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Ours |
| --- | --- | --- | --- |
| R6929-1 | maximum hit points 0x43D5A0 (0x43D690, 0x43D4C0, 0x43D630, effects 0x4EAA20), maximum fatigue 0x45D670 | The stored points are read as a signed number, times four, and summed with the adjustment and the stat part; the effects change the sum. There is no fixed lower bound, for the points or for the result, and no step refuses a critter; only an effect with the minimum operator (0x4EA6C0) can lift the result. | Fixed: `LifeRules.IsValid` asked for points of 0 or more, so an NPC with less had no combat values at all. Now the bound is the magnitude (5000). |
| R6929-2 | dead 0x45D8D0 (current 0x43D600), health percent 0x4AB400 | A maximum of 0 or less is a dead critter: its current points are below 1. No step raises it to 1 (but see the effects in R6929-1). The percent divides by the maximum without a test for 0. | As the original (`IsDead`). The percent is 0 for a maximum of 0 or less, as before. |
| R6929-3 | the scan's square 0x4AE4E0, 0x440B40, called by the scan 0x4AB460 | The list skips an object whose flags meet the mask 0x5E2F88 (3 in play: destroyed 0x1, off 0x2) and an inventory object (0x1000). A dead critter is listed, and one that is only not drawn (0x100). For the mask 0x18000 (critters) it walks the index of the whole map by location and tests no loaded sector ([RL4, RL9](../../architecture/original-object-model.md)), so one in a sector that is not loaded is listed too. | Fixed: `AreaAiHost.SquareAt` listed them all. It asks `Listed` now, the test the timed fidget had for the same function; that one also left out the sectors that are not loaded, which is gone. The insert of an auto-animator (0x4F2020, `ObserveInsert`) is into the list of a loaded sector and keeps that test for itself. Every reader of the square follows (the witnesses of a noise and of a theft, the back-off after a kill, a blast, the redirect). |
| R6929-4 | target test 0x4AB990 | The object flags 0x400103 refuse a target: destroyed, off, not drawn, invulnerable. | Fixed: a switched-off critter did not say so (`HostilityCritter.Off` was set for objects only). |

**The guard (ours, not the original's).** An NPC whose combat values do not build is left out of the scan and of the witnesses, and the log names it once with the reason (`ARC-AI-6929 npc=...`). It stays in the square, on its cell, and in the
drawing, the clicks, the scripts and the save. Before this one such NPC threw in the scan of every NPC near it, and the frame ended there: the client does not catch that exception, so nothing after the clock ran in such a frame.

## The installed maps

`CombatValuesCensus6929RealDataTests` builds the combat values of every NPC from its data and the items its own list holds in a wear slot: 81 maps, 3,792 NPCs.

| What | NPCs |
| --- | --- |
| Without combat values | none (before the repair one, 17240: `InvalidLife`) |
| With negative hit point points | one: prototype 17240 on the world map at 62130,65597 (Tarant), points -9, adjustment 4, damage 2, stored switched off. Points and stats alone give -2; with the effects the session lays over it the maximum is 4 and the current 2, so it is alive. |
| With negative fatigue points | none |

`QuestScenarioTarantCentre6929RealDataTests` runs 200 frames at 62120,65600 with it off, sets the global flag 2597, waits until its heartbeat switches it on and runs 200 more.
