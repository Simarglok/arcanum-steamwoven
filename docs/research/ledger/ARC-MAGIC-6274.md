# A spell run whose own damage kills (ARC-MAGIC-6274)

Source: [#6274](https://github.com/Simarglok/arcanum-steamwoven/issues/6274). It continues [UE1–UE3](spell-runs.md#spell-run-endings-of-a-critter-arc-dev-301), [DS4](spell-runs.md#spell-destroy-component-arc-dev-259) and [R5830-6](ARC-INPUT-5830.md). Prose and addresses only. Read on 2026-12-27 in the exports of the 1.0.7.4 executable (F1).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6274-1 | run processing 0x4510F0 (entry 0x451070) | The guard 0x5B0BA4 takes the run's slot before the BEGIN flag check and the stage, stands over every target and every component, and goes to -1 before the scheduler 0x453FA0 (and on each refusal). A death in any of them, also one a script of the damage causes, meets it. | Original |
| R6274-2 | the runs of a gone object 0x459740 | All three loops (the summoned list, the parent and source, the target) skip the slot in the guard, so the run that killed is neither ended nor loses its source, whichever of its objects died. Outside a run the guard is -1 and nothing is skipped. | Original |
| R6274-3 | the fainted source 0x457450 | Reads no guard: a run whose own damage knocks its source out ends by event with the source's other runs. | Original |
| R6274-4 | the end by event 0x4571E0, the interrupt 0x457110 | What the killing run was spared: the interrupt 1 ms later would turn it to END_CALLBACK, CALLBACK or END at once. | Original |

**Which installed records it reaches** (`SpellOwnKillCensusRealDataTests`, 52 records with a Damage component). A record reaches it when its run still waits after the damage:

| What the run waits for | Records | What follows the death |
| --- | --- | --- |
| the callback of an eye candy on the target | 34 Disintegrate | the CALLBACK hides the body at the action frame, the last of the effect |
| the callback of a summoned effect | 22, 175, 176, 179, 185, 198, 199, 201, 205, 219, 220 | the CALLBACK destroys the summoned effect when its animation is over; an area kills one critter after another |
| maintenance or time | 11, 27, 200 (clouds, which can take their caster), 129, 130 (the MAINTAIN tick hurts), 171 (a poison of 290 with an effect) | the ticks go on and the END comes in its own time |

The other 34 records are over with the action that hurts, or hurt in their CALLBACK or END (36, 58, 59, 99, 109, 194, 195, 207, 221): the scheduler frees the run in the same step, so nothing changes. Record 166 has a CALLBACK too, but its eye candy does not call back, so it never runs. No record sends a missile on to a next target after a kill. A spell from an item and a trap's or a script's cast (no parent) take the same way.
