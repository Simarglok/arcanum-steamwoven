# ARC-AI-6995: a walker that keeps to the dark

The original was read before ([LR9](world.md#long-and-far-routes-arc-world-060), two readers; [R6964-14, 17, 18](ARC-RES-6964.md)); 0x425BF0, 0x41F3C0, 0x41F9F0 and 0x4D9240 were looked at again in the decompiled C for the details below.
No oracle run. Both rule modes do the same.

| ID | What | Original | Steamwoven |
| --- | --- | --- | --- |
| R6995-1 | who (0x425BF0) | A player character or an NPC that is concealed (0x45EDE0) and whose prowling training is 0 (0x4C60C0, skill 6). Asked at each plan, so a walk under way changes at its next segment. F2 | `StealthRules.KeepsToDark`, asked by `AreaPcOverlay.WayLight` for the hero, a companion on its own walk and every walker of the AI host. Only the hero and his followers can be concealed in a session |
| R6995-2 | the price (0x41F3C0, 0x41F9F0) | No straight attempt. In the search the light of the tile left and of the tile entered is read for each tested step: a difference of more than 20 (not 20 itself) costs 40 more onto the brighter, 6 less onto the darker tile, beside trap, window, fire and turn. F2 | `OriginalPathRequest.LightCost`; each cell's light is read at most once in a plan |
| R6995-3 | the limits | The budget stays `min(4 × distance + 5, 200)`, so a way with too much light in it is no way: an NPC stays, the PC then walks the straight line through the light (LR4). A route of more steps than the budget, possible because a step into the dark costs 4, is refused. F2 | The same. Under Steamwoven the hero's refused way is first tried as a corridor (LR7), which prices the light too |
| R6995-4 | who does not ask | The back-off (flag 0x800, no builder, LR14) and the drop. F1 | The same. Steamwoven's own way to a blow (`RoutePlanner.PlanStrike`) is bounded by its steps and does not price the light; a held stick walks straight. A held mouse button repeats the click, so it asks at each plan |
| R6995-5 | the light (0x4D9240) | The grey of the tile's ambient, the lamps and the carried lights, the walker's own included | The level the sight, hiding and skill checks read (`AreaCellLightLevel`, LL1 to LL3), from one view for all plans of a frame |

**Measured** (`QuestScenarioDarkWay6995RealDataTests`, debug build, the least of three runs): 45 ways of 28 tiles through the centre of Tarant at midnight, 331 lamps, no carried light. Not hidden: 1.72 ms a plan, 14.9 ms the
longest, 126 steps onto a tile more than 20 brighter. Hidden under even light, which shows the price of the missing straight attempt: 2.02 ms and 15.1 ms. Hidden under the town's light: 2.31 ms and 15.8 ms, 21 such steps. All 45 ways are
found each time.
