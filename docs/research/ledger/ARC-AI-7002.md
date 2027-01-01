# A companion pays the next tile at the end of its step (ARC-AI-7002)

Source: [R6965-1](ARC-RES-6965.md) (the walk step 0x4305D0, two readings) and [R6971-1](ARC-WORLD-6971.md); no new reading. Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R7002-1 | the end of a companion's step under the AI host | In the original one update does everything at the centre of a tile: the trap, the slip, the end of the path, then the turn and the points asked for the next tile. Here the host's goal timer and the companion's grid are two clocks: the frame steps the goals first and drives the companions after them, a frame behind. So the timer woke before the body stood at the centre, and the next tile was paid, its door opened or its trap met before the slip was asked. | Repaired: a walk run of a companion (goals 5, 61 and 80 past their first tile) first walks the body to the end of its step (`AreaAiHost.BodyBehind`, `AreaCompanionGroup.EndStep`). There it may slip, which ends the run with nothing paid. The next step begins at that same time (`AreaGridSession.Reopen`), so the pace stays. A body still on its way to the tile, since the step was given while another was under way, is waited for. |
| R7002-2 | a run that begins in the middle of a step | A start interrupts the walk, whose end node puts the walker on its tile's centre ([WO4](world.md)), and the new run begins there. | The same: the first tile of a run does not wait for the step another walk began, so it may be paid before the body ends that step, and slips there. From the second tile on the run waits for the body. |

Tests: `AreaCompanionStepEndTests` (even and uneven frames of 7 to 90 ms), `QuestScenarioIceRealDataTests` on the installed ice.
