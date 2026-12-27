# A kill during a fall (ARC-COMBAT-5781)

2026-12-27: read from the exports of the retail 1.0.7.4 executable (the decompiled C, the goal table, the disassembly of 0x42FFE0) by one Opus reader for
[#5781](https://github.com/Simarglok/arcanum-steamwoven/issues/5781); F1, nothing run. It continues DA1 to DA6 ([dying animation](combat.md#dying-animation-arc-render-040)).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5781-1 | a kill during the fall, the get-up or a push (kill 0x45DA20, starter 0x435080, runner 0x423560, finish 0x42FFE0; ARC-COMBAT-5781, one Opus reading of the exports, F1) | The kill starts goal 31 at level 5, which ends the victim's runs whose top goal has priority 1 to 3 at once and runs their finishes: the fall (62) has none, so art 7 stays at its frame; the get-up (63) and the stun (57) set the standing art. The goal's first step, 5 ms later, tests the art shown then. **Art 7 at any frame** (falling or lying): slots 3, 7 and 9 and the finish run in that one step, for the runner calls slot 15 at the normal end (0x90000000) as well, so the body jumps to the last frame of 7 and the pool comes with it; no dying sound (0x42D570 is skipped). **Any other art** (standing, stunned, getting up, or a fall the killing blow itself started, whose first step has not run): the kill's dying animation plays from frame 0. A slide (goal 64 over 43) advances no frame but the standing art's and is ended by the kill (priority 3), so a death in it plays the kill's animation where the slide was cut, or jumps to the end of a fall the pushed critter shows. Spell, burn, trap, script and instant kills take the same path; only the number differs (0x45D900: 7). The art field holds the last frame, so a saved body lies in it. | Original |

**Where a player meets it:** any enemy knocked down by a critical hit or knocked out by fatigue (a staff, a spell) and killed before it lies: about a second for a human's fall.

**Built** for NPCs in both rule modes: `AiExecutorRules.LeaveLastFrame` (0x42FFE0), the session's fall test at the kill (`GameSessionCritterStates`), the viewer's `ViewerFallenBodies`.
Before, the body stayed at the frame of its fall the kill came at, and a kill in the same moment as the fall's start kept a fall nobody had seen; a view without the AI host played the kept fall a second time.
Not built: the destroy of a critter on a blocking tile (0x4D7110), a kill in the 5 ms between a push's start and its first step (the original refuses the dying goal then).

**Built for the hero** in both rule modes ([#6322](https://github.com/Simarglok/arcanum-steamwoven/issues/6322)): `AreaHeroKnockdownHost.DiedInFall` lays a hero killed in its fall on the last frame at its next step, so the dying goal, the pool of blood and
the death cover's 5 s begin there; the hero's knock-down run marks its fall as started (`AiExecutorRules.StartedFall`), as an NPC's nodes do. Before, the fall played on to its end. A hero knocked down in the middle of a step still ends the step first and then lies
(the original cuts the walk at once).
