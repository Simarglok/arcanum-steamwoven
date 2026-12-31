# The party of a spell (ARC-MAGIC-6901)

Source: [R6887-18](ARC-RES-6887.md), [R6896-1](ARC-WORLD-6896.md), [XR6](spell-runs.md), and the exports of the retail 1.0.7.4 executable read again for
0x4413E0, 0x441310, 0x441260, 0x4411C0, 0x4F28A0 and the party branch of 0x4F40B0. Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6901-1 | whom a party spell takes (0x4F40B0, 0x4413E0) | For a source of type 15 (a PC) the list begins with the PC itself (0x441310 in single player), then holds its follower tree 0x441260: all direct followers in array order, then the tree of each. Any other source, an NPC with followers too, is alone in the list. No test of the dead: they and the waiting are absent because they left the array. Ours took every NPC of the map whose chain of leaders reaches the hero, in the map's order, without the hero itself, and nobody for another source. | Project fault, fixed (`AreaSpellCastMap.Party`) |
| R6901-2 | whom the cursor sees through (0x4F28A0) | The bit "non party" (high 0x10000000) marks the tree 0x441260 of the local PC, without the PC. A waiting or dead companion is not marked; a dead one is marked by its own bit (low 0x80000000). Ours used the list of R6901-1. The cursor of a spell, of an item and the gamepad's choice ask one place now. | Project fault, fixed (`SessionSpellCaster.PickSpared`, `PickTarget`, `AreaItemAimHost.PickAt`) |
| R6901-3 | the area test (0x4F2D20) | Reads the chain of leaders 0x45DDA0, which a waiting or dead one keeps. So the cursor stops at a waiting companion and an aggressive spell is then refused for it. | As before, not changed |
| R6901-4 | the glow of these spells | Every eye candy of the records 54, 79 and 128 lands on the caster: by the re-aim to the self (0x453D40) or by the component's own area test. A looping copy is added for each one gathered at BEGIN, and at END each one gathered takes one copy off (0x4243E0 ends the first match), so by reading, companions who left in between leave copies on the caster. Ours takes every copy of the run off at the first Remove (`AreaEyeCandyHost.Remove`), so none is left. | A technical fault of the original by reading (F1), not seen in a run; ours has none in both modes |
| R6901-5 | the followers of one who left while Tempus Fugit runs | Only the leaver loses the flag (0x459EA0); its own followers keep it, and the END, which gathers the tree anew, does not reach them. In the original that is harmless: the speed change asks whether the player holds the spell (0x458A80). Ours asks whether anybody does (TF1, owner decision on XR14 (a)), so one forgotten holder would slow everybody for good. | The END of the last run that gives the flag takes it from every critter that still holds it (`ClearLeftTempusFugit`), in both modes: with it the result is the original's |

**Where it is met.** Of the installed spell records three name the party bit: 54, 79 (Tempus Fugit) and 128, in every action, always with the self bit. So
the hero was in the list already, and what a player sees is that a waiting companion is no longer given the spell. The non-party bit is on for every aggressive spell while Alt is not held.
A companion who is told to wait while Tempus Fugit runs loses its flag at the leave (0x45E040), and so does one who dies.

Record 54 (Regenerate) heals the party at every MAINTAIN: a companion who waits or is dead is no longer healed by it. Record 128 sets a bit of the second critter flags that the leave does not clear; nothing in ours reads it.
