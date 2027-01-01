# A companion's refused step touches nothing of the next tile (ARC-AI-7007)

Source: [R6965-1](ARC-RES-6965.md) (the walk step 0x4305D0, two readings) and [R7002-1](ARC-AI-7002.md); no new reading. Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R7007-1 | a companion's step its own grid refuses | In the original the walker meets a trap at the centre of the tile it walked to, so a tile it never entered does nothing. Here the host's step check asks for living critters only on the next tile, and the companion's planner does not see the hero, while its grid does: with the hero on a corner of a diagonal step the grid refused it, but the host had counted it as begun. The trap of that tile was met, a run step counted and the doors of the step opened. | Repaired: a body that stands begins the step as the host gives it (`AreaCompanionGroup.StepTo`) and the answer is whether it began or still waits to plan again. So the first step of a walk begins at the time of the last drive, not at the next one. A refused step ends as before: the run finds the body off its path and is over, and the next walk plans round the hero. |
| R7007-2 | the first step of a walk given in the middle of another step | The body begins it only at the end of the step under way ([R7002-2](ARC-AI-7002.md)). | The grid is asked as the step is given, for each step of the way (two when the tile lies behind the one the body had set out to); one it would refuse is dropped, also when the way would be free by then. Open (A): a hero who comes to the corner after that, within the rest of the step under way, still has the step refused with its trap met ([#7009](https://github.com/Simarglok/arcanum-steamwoven/issues/7009)). |

Tests: `AreaCompanionStepEndTests` (even and uneven frames of 7 to 90 ms).
