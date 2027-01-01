# A companion's walk begins at the centre of its tile (ARC-AI-7009)

Source: [R6965-1](ARC-RES-6965.md) (the walk step 0x4305D0, two readings) and [WO4](world.md) (a start puts the walker on its tile's centre); no new reading. Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R7009-1 | the first step of a walk given in the middle of another step | The host gave the step at once and the body began it only at the end of the step under way ([R7007-2](ARC-AI-7007.md)). A hero who came to its corner in between had the grid refuse it, with the trap of the tile met, a run step counted and the doors opened. | Repaired: the walk is planned at once, and its first tile waits until the body has ended the step under way (`AreaAiHost.FirstStepWait`), as the later tiles do ([R7002-1](ARC-AI-7002.md)). The body begins it at that very time, so its pace stays. Where it slips there, the run ends with nothing of the first tile paid. This replaces the grid's early answer of R7007-2 and the first tile paid early of R7002-2. |
| R7009-2 | the way was planned from the tile the body was just leaving | The body still counts on that tile in the first half of its step. | A way whose first tile is the one the body is on its way to goes on without a wait: that step has begun already. Any other way waits; when its first tile is no neighbour of the tile the body comes to, it is planned again from there. |

The walk of a turn at once (fast turn-based) does not wait: it moves the body from wherever it is.

Tests: `AreaCompanionStepEndTests` (even and uneven frames of 7 to 90 ms).
