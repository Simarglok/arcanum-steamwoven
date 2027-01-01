# ARC-AI-7005: the budget of an NPC's walk

The budget itself was read before ([LR2](world.md#long-and-far-routes-arc-world-060)). Its callers were read in the decompiled C by one reader. No oracle run.

| ID | What | Original | Steamwoven |
| --- | --- | --- | --- |
| R7005-1 | who asks 0x426320 | The walk and run to a tile (0x426560), the script's walk (0x427730), the walk near or onto an object (0x427990), the wanders (0x425930, 0x425D60), the move away (0x426A80) and the attack's approach (0x4280D0): `min(4 × distance + 5, 200)`, the distance from the walker's own tile. 0x426560 and 0x426A80 take 1 off for a walker off its tile's centre, whose way is stored one place on; the others do not. The walks to a tile (0x426040) never pass the flag 0x1000 that gives 200. A longer way is no way. A wander that failed tries again in the same run without a pop, so its budget is the last one and 5 more, not a fresh one (not built: a wander takes at most its radius in steps, so only a costly tile could tell). F1 | `AreaAiHost.WalkLimits`. Original the same. Steamwoven searches with 200: switch `NpcLongWayRoundIsNoWay`, doubtful behaviour. A follower's walk after its leader (range 1 and more) and the attack's approach kept the budget before this task and do so in both modes |
