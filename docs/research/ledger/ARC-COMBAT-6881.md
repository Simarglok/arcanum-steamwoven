# A stun on a hero lying in a conscious knock-down (ARC-COMBAT-6881)

2026-12-31, F1: follows from GT31, GT36 and GT37 e of the [goal table](../../architecture/goal-table.md) and [R6878-2, R6878-3](ARC-COMBAT-6878.md); no new reading, nothing run.
Source: [#6881](https://github.com/Simarglok/arcanum-steamwoven/issues/6881). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6881-1 | stun starter 0x4357B0, fall test 0x426F10, get-up begin 0x42E590, end node 0x42B090 | The stun ends the knock-down's goal, in the fall or in the 200 ms after it. Its first step finds the fall's art and asks for the get-up, whose begin refuses the critter because it is stunned by now. The whole run ends: the art stands and the stunned bit is cleared. The critter has lost its fall and the stun, for nothing, in a round and outside one. | Doubtful behaviour (owner rule 2026-12-27): `CombatAnomalyProfile.RefusedGetUpStands`, on in Original; in Steamwoven the stun lasts its length and the hero lies until it ends |
| R6881-2 | damage path 0x4B4390 | A stun and a knock-down of one blow: the knock-down wins and no stun is tried (GT31). A stun in the get-up's animation or on a standing critter plays: the art is not the fall's. A fainted critter refuses it. | Original in both modes |

What reaches it in play: two critical hits (0x4B5F40) on the hero within his fall and the 200 ms after it, the first a knock-down, the second a stun; a spell's stun counts alike (GT31).

NPCs and followers lose the stun in both modes: their nodes are the original's (`AiExecutorRules.StunNode`). A stun that lands while a spell run holds the goal table is dropped at once in both modes, as before (ARC-DEV-187): the hero then gets up by the ordinary rule.
