# A step through a double door (ARC-AI-6808)

2026-12-31, the exports of the retail 1.0.7.4 executable and its goal descriptor tables, read by one Opus reader (`arc-exe-reader`); no oracle run. It continues [GT39, GT40, GT43, GT46 and GT49](../../architecture/goal-table.md#the-s7-read-of-the-executable)
and [R6350-2](ARC-AI-6350.md). Source: [#6808](https://github.com/Simarglok/arcanum-steamwoven/issues/6808). All F1.

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6808-1 | which door a step names (0x4272E0, 0x440700, 0x43FE00) | The first shut one it meets, and the search stops there. A straight step asks the edge of the tile left, then that of the tile entered; a diagonal one asks its four straight legs in the order of R6350-2. An open or smashed door is passed over, and a shut one behind it is named. | Original, built (`AreaDoorHost.FirstShut`) |
| R6808-2 | what follows the use (0x4284F0, 0x423560, 0x423D10, 0x4246E0) | The 50 ms of the push lie before goal 11. From there goal 11, goal 12 and the walker's next ask run in one event, so the door it has just used still stands at frame 0 with its opening run on. It is named again, node 8 refuses it, and the step goes. **One use, one payment of 2 points a step**, in a round and outside one, for the hero, a companion and an NPC. | Original, built for all three |
| R6808-3 | the other leaf (0x42E9B0, 0x425760, 0x4305D0) | The step opens nothing and does not ask whether a door is shut, only (on the hero's straight line) whether the walker may open it. The other leaf stays shut and the walker goes through it. | Original keeps it; Steamwoven opens it with the first, without a use (`NavigationRuleProfile.OtherLeafStaysShut`) |
| R6808-4 | a leaf the walker cannot open (0x41F840, 0x41F9F0, 0x420E30) | The plan refuses a step with such a leaf, wherever it stands on the step. | Original, built before |

Limits: a walk that asks the same step again after the first leaf has moved uses the other one too (in a round, when the points left did not pay for the step). Ours keeps the walker's own opening run out of that while it lasts.
Under Fast Turn Based the original asks only the first tile of a jump for a door (GT230).
