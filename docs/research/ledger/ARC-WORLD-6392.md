# The light a check reads at a door or window (ARC-WORLD-6392)

Read on 2026-12-28 by this task (one reader, F1, nothing run) in the exports of the retail 1.0.7.4 executable: the callers of the object light level 0x4DCE10
in the decompiled C and in the whole disassembly listing (three calls, no pointer to it). What the level is: [LL1 to LL4](world.md#light-level-for-checks-arc-world-1149);
where the light of a door or window is taken: [R6385-1](ARC-RENDER-6385.md).

| ID | Function | What it does | Can the object be a door or window? |
| --- | --- | --- | --- |
| R6392-1 | skill difficulty 0x4C8430, call at 0x4C89E8 | The level of the check's target. The skills with the light flag: bow, melee, throwing, firearms, spot trap, pick locks, disarm traps. Without a target the level of the place (0x4D9240). | Yes: pick locks (0x42A4E0), and spotting or disarming a trap on a door. The best-follower choice (0x4C9050) reads the same difficulty. |
| R6392-2 | skill difficulty 0x4C8430, call at 0x4C899B | The level of the source, in a seeing check only (0x4AF260). | No: the source is a critter. |
| R6392-3 | effective stat 0x4B0490, call at 0x4B0670 | Background 68 asks whether the level at the critter is below 128. | No. |
| R6392-4 | attack 0x4B3170, before its call of the skill run 0x4C7160 | A struck object that is no PC and no NPC is hit at once (flag 0x2): neither the skill run nor the difficulty is asked. The combat panel with the hit chance (0x554830, from 0x553F70) belongs to the critter's window. | So a blow, a shot or a throw at a door or window has **no hit chance** and reads no light ([RH5](combat.md), [TT3](combat.md)). |

The call in 0x4C8430 has no case for the type of the target: the level is the grey of the object's own colour, so for a door or window that of the side the view shows.

**Ours.** The lockpick (the hero's and an NPC's), the spot and disarm rolls and the best-follower choice took the level of the portal's own tile, in an outer wall an indoor one. They
now take the level of the light the portal is drawn with. A blow or a shot at a door or window hit without a
roll already and stays so. A throw at one rolled here, as a throw at its tile, where the original hits at once; since
ARC-COMBAT-6465 it hits without a roll too ([ledger](ARC-COMBAT-6465.md)).

Shrouded Hills at 8 o'clock, the door at 90259,84154 and the shutter at 90262,84152: level 79 before, 233 now; the darkness term of an untrained hero without a light of
their own 20 before, 2 now.
