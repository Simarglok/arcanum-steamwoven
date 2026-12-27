# Fire in a route (ARC-AI-5779)

2026-12-27: read by one Opus reader (F1) in the decompiled C and the listing of the retail 1.0.7.4 executable, nothing run. It continues [DC3, DC4, DC8](combat.md#drop-cell-arc-combat-010) and
[LR4, LR9](world.md#long-and-far-routes-arc-world-060). Source: [#5779](https://github.com/Simarglok/arcanum-steamwoven/issues/5779).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5779-1 | fire on a tile (0x444500, 0x44E830, 0x44D2F0) | Only the sceneries (type 3) of the one tile, the destroyed and the switched-off ones left out. One counts when the bottom goal of its live run is 75 (fire eye candy) or 77 (burning loop); 76 does not count. Art, flags and source are not asked; two fires count once; a burning critter or item is no fire here. | Original; built |
| R5779-2 | starter 0x433580 | A scenery with scenery flag 0x10 gets goal 77 instead of 1. One with the flag and no run is no fire for a route. | Original; built (GT77) |
| R5779-3 | callers of 0x444500 | Two: the straight attempt 0x41F840 and the search 0x41F9F0. | Original |
| R5779-4 | straight attempt 0x41F840 | With request flag 0x400 a burning next tile ends the attempt, as a trap does, and the search follows. The target's tile is tested too unless flag 0x1 is set; flag 0x40 tests nothing. | Original; built |
| R5779-5 | search 0x41F9F0 | 80 more for the tile stepped onto, never a refusal; the side tiles of a diagonal are not asked, leaving a fire costs nothing. It adds to the 10 (90 for a trap) and to the window's 50. Flag 0x1 does not spare the target's tile here. | Original; built |
| R5779-6 | who avoids it: flag builder 0x425BF0 | Flag 0x400 for a PC or an NPC whose fire resistance (0x43D6D0, type 1) is below 45, signed, and whose Strength (0x4B0490, stat 0) is not 0, which it never is. No test of player, follower, AI state, combat, mind or kind. | Original; built |
| R5779-7 | fire resistance 0x43D6D0 | Stored value, worn armour and effects, 0 to 95; a monstrous NPC's is not clamped (RE1, EQ8). | Original; built before |
| R5779-8 | trap knowledge | Asked for every critter without a request flag, so one may go round traps and through fire, and the other way round. | Original; built (DC8) |
| R5779-9 | budget 0x426320, 0x4200C0 | The 80 counts against the walk's `min(4 × distance + 5, 200)`. | Original; built |
| R5779-10 | rows of fire with no way round (arithmetic from R5779-9) | One burning tile is always walked through, two from a distance of 4, three from 7, four from 9. Nearer than that the search finds nothing: an NPC gives up, the PC goes straight through (LR4). | Original; built |
| R5779-11 | walk under way (0x427110, 0x425760) | No fire test on a step: a tile that begins to burn is walked over by the path already stored (at most 8 steps); the next plan goes round. | Original; built |
| R5779-12 | standing in a fire (0x42A720, 0x4B4390, 0x4A84F0) | Nothing makes a critter leave a fire; the burn gives an NPC an ordinary AI pass, which does not ask for fire. | Original |
| R5779-13 | requests through the builder | The walks of goals 3, 4 and 68 (0x426040), 7 and 55 (0x427730), 8, 33 and 56 (0x427990), the attack approach 79 (0x4280D0), the wanders 65 and 66 (0x425930, 0x425D60), the flight 52 (0x426A80), the attack-possible test 0x4294F0, the path cost estimate 0x4B7BA0 and the town map's waypoint check 0x44EB40 (through 0x426560). | Original; built but for the waypoint check |
| R5779-14 | requests without it | The back-off 0x4AC7B0 (its lines stop at a known trap, not at a fire), the drop's cell 0x4F4E40, the spell target test 0x4F2D20, 0x455350 and 0x4B99C0. The PC's straight retry has the flag but tests nothing. | Original; built (back-off, drop, retry) |

**Correction:** LR9 took 0x43D6D0 for the light at the mover; it is the resistance.

**Whom the original does not keep out of fire:** any critter with a fire resistance of 45 or more, the hero's straight retry, a back-off line, and anybody whose path was planned before the fire began. Both rule modes do the same.

**Steamwoven's own way to a blow** ([R6288](ARC-AI-6288.md), not in the original) goes round a fire when a way of at most sixteen steps is left, a fire counted as eight, and through it when nothing else strikes.

**Not settled:** 0x44D2F0 looks at the object's first live run only, so a goal 75 behind an ordinary loop of the same scenery may be missed by the original (an inference); Steamwoven counts any live run.
