# The wall test of a skill and an item on a target (ARC-AI-6491)

2026-12-31, one Opus reader: the C exports, the goal node tables and the listing of 0x4B8D50; no oracle run. It continues [R6350](ARC-AI-6350.md). Source: [#6491](https://github.com/Simarglok/arcanum-steamwoven/issues/6491). F1 where no other level is named.

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6491-1 | node 2 of goals 33, 39 and 40 (0x425130) | Node 1 writes range 1, node 2 asks the distance and the first step in one answer, so "too far" and "a wall between" lead the same way: goals 39 and 40 push goal 8, goal 33 plans its own walk ([GT142](../../architecture/goal-table.md)). The test is made again on arrival. | Original, built (`AiExecutorRules.NearReached`). Ours plays goal 40 as goal 33 and walks both with goal 8 |
| R6491-2 | no way round (0x427990, 0x4246D0) | The user walks up to the target, the test fails there and no way is left: the run ends through the wait goal 6, in a round at once. No node writes a line or plays a sound. | Original, built |
| R6491-3 | the nodes after it (0x428CD0, 0x428E10, 0x42A440, 0x42A490, 0x42A4E0, 0x42A2A0, 0x462CC0) | None asks the distance or a wall again; the skill check (0x4C7160) has no line of fire for picking pockets, healing, locks and traps. Node 2 is the only thing that keeps them from a wall's other side. A cast of the item has its own line test. | Original, as ours |
| R6491-4 | a door or window as the target (0x425840) | No exception is written for it: a portal on the step is no wall. A locked door is picked from the tile straight across, on either side; from a diagonal tile a solid wall met first refuses. Blocked terrain under the target (0x4D7110) refuses a door too. | Original, built (R6350-1, R6350-2); in Steamwoven blocked ground under the target does not count (`HeroRangeTestRefusesBlockedGround`) |
| R6491-5 | the item cursor (0x571CB0) | It asks no wall itself: a charged item in its spell's range, or a plain item without `OIF_NO_RANGED_USE`, is used at once without goal 39 (IA8, [items](items.md)). | Original, as ours |
| R6491-6 | run flag 0x100 (Shift) | Only the step start (0x42E9B0) reads it. Beside the target with a wall between goal 39 does not use the item. | Not built: ours acts from where the hero stands, [#6302](https://github.com/Simarglok/arcanum-steamwoven/issues/6302) |
| R6491-7 | user and target on one tile (0x4B8D50) | Equal tiles give direction 5, and the step that way is tested, so a wall on that side would refuse (F2, no oracle run). | Not built: on the target's own tile nothing stands between. No installed case is known |

Installed data, played in the kit before the change: from sector 1179, 1464 (75481, 93725) and 1604, 1824 (102701, 116853) the lockpicks and an item worked on a container through the wall. Now the hero goes round through the window in
the first case, where Original ends the order (R6303-4) and a second one does it, and in the second stays outside the locked house with nothing done (`QuestScenarioReachThroughWallRealDataTests`).
