# The get-up of a critter felled in a round (ARC-COMBAT-6878)

2026-12-31, F1: a second reader, who did not know the first reading's answer ([R6875-3](ARC-UI-6875.md), GT30, GT37 of the [goal table](../../architecture/goal-table.md)), read the decompiled C and decoded the goal nodes from the executable; nothing run.
Source: [#6878](https://github.com/Simarglok/arcanum-steamwoven/issues/6878). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6878-1 | goal 62 (0x5AD1D0), node 4 0x42E460 | When the fall ends only consciousness is asked for (0x45D800). A conscious critter's knock-down goal gives its place to the get-up goal 63, whose first step comes 200 ms later; neither the starter 0x434DE0 nor its gate 0x4348E0 is asked. | Original |
| R6878-2 | get-up begin 0x42E590, current participant 0x4B6D80, charge 0x4B7CD0 | The begin is refused for a critter that cannot act (0x45D790) and, in a round, for one that is not the current participant: before any charge. The current one pays 5 action points; the hero with 1 to 4 and more than 1 fatigue left pays 2 fatigue; anyone else short of points loses the subturn and is refused. Hero, NPC and follower are treated alike. The question is asked when the get-up begins, not at the blow: who has become the current participant by then pays and gets up. | Original |
| R6878-3 | goal 63 (0x5AD3D0) node 4 0x433270, stepper 0x423560, end node 0x42B090 | A refused begin ends the run in the same step, and the end node writes the standing art over the fall's, whatever the art shows: the critter stands at once, with no animation. Nothing is paid then or later: the subturn's start (0x4B6E70) does not look at the posture. | Original for the hero, built behind the switch (R6878-5); the NPCs' nodes had it (`AiExecutorRules.GetUpNode`) |
| R6878-4 | recovery 0x45E610, heal 0x4B58C0, starter 0x434DE0, gate 0x4348E0 | A critter that fainted has no run left. When it comes round on another's subturn the gate refuses and nothing starts: it lies on, and its next order gets it up for 5 points. | Original; the hero lies until his own subturn in both modes, and gets up there without an order (UC3) |
| R6878-5 | the same | Whether the hero stands up free or pays 5 action points hangs on whose subturn it is 200 ms after his fall. | Doubtful behaviour (owner rule 2026-12-27): `CombatAnomalyProfile.RefusedGetUpStands`, on in Original; in Steamwoven the hero lies until his own subturn and pays |

What reaches it in play: the knock-down result of a critical hit (0x4B5F40), and the spell effect that knocks down (0x4514E0, read in the installed list for Earthquake). The original does not hold the subturn for the victim's fall (0x4B7010, 0x4B7690, 0x56F9B0), so both outcomes occur.

Project: in real time the switch holds too ([R6880-1](ARC-COMBAT-6880.md)). World orders do nothing in the 200 ms, as while he falls and gets up; his sheet stands him up in it ([R6875-2](ARC-UI-6875.md)). NPCs and followers stand up free in both modes.
A knock-down that is not saved in its wait: after a load the hero stands.
