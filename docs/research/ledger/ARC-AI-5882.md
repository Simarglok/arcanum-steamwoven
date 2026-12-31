# A held NPC's walk (ARC-AI-5882)

2026-12-27, one Opus reader: the goal node records decoded from the file image, the functions read in the decompiled exports, the pop 0x423D10 and its call in the runner also in the disassembly; no oracle run. Source: [#5882](https://github.com/Simarglok/arcanum-steamwoven/issues/5882). "Held" is paralysed (critter flag 0x40) or stoned (spell flag 0x10000).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5882-1 | goals 5 (0x5A63D0) and 80 (0x5AF5D0), nodes 9 (0x42E9B0) and 10 (0x433270) | A refused step start goes to node 10 with no wait; both answers of node 10 end the whole run with all its end nodes. A non-PC that is the current participant pays 2 action points there and the pending cost at the end step. Second reading of GT213 for this point (F2); goal 80 F1, agrees with EX20. Corrected in [R6267-1](ARC-COMBAT-6267.md): the step start asks for the hold before the first step of a planned path alone, so a walker under way finishes the path first. | The run's end: original, both modes. The stop after the tile under way: a known difference by the owner's decision of 2026-12-31, both modes, no switch ([R6267-1](ARC-COMBAT-6267.md)) |
| R5882-2 | goal 61 (0x5ACFD0) nodes 9 and 10; runner 0x423560, pop 0x423D10 | Node 10 pops to goal 8 or 79, which plans and pushes 61 again. The pop code asks to end the runner call, but the pop clears that request when a parent frame is left, so the cycles (about 12 to 14 nodes each) run in one call until the guard of 100 nodes ends the owner's round turn (0x4B7C90) and frees the run. Corrects the ARC-COMBAT-2863 text of GT148; EX5 and EX21 agree. F1 for the chain, F2 for the pop. | Original, both modes: ours takes the guard's outcome at once, without the repeated plans and the 2 points a cycle, which the turn's end makes void |
| R5882-3 | movement gate 0x4339A0, start gate 0x4348E0, can act 0x45D790; AI gate 0x4A8570 | No starter of a walk, run, follow or attack passes for a held critter. The AI event keeps coming during the hold (a stoned NPC's pass ends at the gate, a paralysed one's goes on but starts nothing), and the run's end asks for none. So the first AI pass after the hold gives the next goal; nothing resumes the old run. F1. | Original, both modes: `StartGatePasses` now asks whether the NPC can act |
| R5882-4 | walk nodes 2 (0x4270B0), 6 to 8 (0x427640, 0x4272E0, 0x4284F0), goals 11, 12, 70 | All come before node 9 and none tests a hold: a held NPC at a closed door opens it, and only the step after is refused; a critter or trap on the step draws the random wait first. F1. | Original, switch `HeldWalkerOpensDoor` (ARC-AI-6262; nodes 2, 7 and 8 read a second time, F2 for them); Steamwoven asks the hold first, so the door stays closed. The wait is drawn at a critter only: a spotted trap ends any walker's step without it (EX20). A held walker at a window does not begin the jump in either mode ([R6352-4](ARC-AI-6352.md)) |
| R5882-5 | flag setter 0x454A10 | Paralysed and entangled interrupt goals 3 and 61 at level 6 when they are set, also in the middle of a tile; stone interrupts nothing. So goal 61 meets the refused step under stone, or under a paralysis that came without the setter. F1. | Original (`HoldInterrupt`, ARC-DEV-302) |
| R5882-6 | round: 0x4B7580, 0x4B7010, 0x4B7080, 0x4B7150 | A held critter is passed over when its turn comes. One held in its own turn loses its run at the next step, its subturn hook starts nothing and the turn passes. F1 for the functions, the composition is inferred. | Original, both modes |

## After the hold

| Walk under | What the NPC does when the hold ends |
| --- | --- |
| 4 (back-off run) | the next AI pass decides again from its danger state: the back-off if its bit is still set, else the attack |
| 7 (routine walk, a wander's walk) | the next heartbeat's waypoint or standpoint step starts the walk or wander again from where it stands |
| 7, 55 (a script's walk or run) | nothing by itself: the script's order is gone, its routine takes over |
| 33 (skill) | the next AI pass chooses its action anew |
| 25 over 52 (flight) | the next AI pass starts a new flight while its state is still FLEE |
| 56, 8 (run or walk near) | the follow starter, when the leader is beyond 4 tiles (7 spread out) |
| 18 over 79 and 61 or 80 (attack) | the next AI pass starts a new attack |
