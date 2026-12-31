# The hero's own sheet over his fall (ARC-UI-6875)

2026-12-31, F1: the functions read in the decompiled C and the goal tables in the data listing; nothing run. Source: [#6875](https://github.com/Simarglok/arcanum-steamwoven/issues/6875).
It goes on from [R6868-4](ARC-UI-6868.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6875-1 | sheet open 0x5597C0, goal 62 (0x5AD1D0), lying test 0x426F10 | The sheet opens over a hero who falls, gets up or lies unconscious; only a dead one refuses it, and in a round another's subturn. Goal 62 has no end node, so a fall interrupted under way leaves the hero in the fall's art on the frame of that moment. A conscious hero stays so until his next order: the nodes of a walk, an attack, a talk or a cast find the fall's art and push the get-up, which plays in full, and the order goes on after it. A new knock-down (0x435A90) is refused meanwhile. | Original, built behind the switch (R6875-4) |
| R6875-2 | goal 63 (0x5AD3D0), end node 0x42B090 | An interrupted get-up writes the standing art: he stands at once. So does the 200 ms wait after the fall of a conscious hero, whose current goal is the get-up already. | Original, built behind the switch |
| R6875-3 | get-up begin 0x42E590, charge 0x4B7CD0, recovery 0x45E610 | The 5 action points of a round are paid as the get-up begins and never given back: a get-up under way costs them, the wait costs nothing, a cut fall costs them at the order that gets him up. A fall cut while he is unconscious stays on its frame until the recovery starts the usual get-up; one that had ended has no run left and is not changed. | Original, built behind the switch |
| R6875-4 | the same | A window that lifts the hero from the ground, or holds him in the middle of his fall, is a trick and no rule of the game. | Doubtful behaviour (owner rule 2026-12-27): `InterfaceRuleProfile.SheetEndsHeroFall`, on in Original; Steamwoven lets the fall and the get-up play on behind the sheet |

Project: the order waits at the first step of its run, whatever its goal (`AreaHeroRunsHost`), where the original asks at a node of each goal and lets an order to the hero's own tile end before it. A cut fall is not saved: after a load or a map change the hero stands.
A second reading corrects the row of 0x426F10 in [the triage](census-triage-b.md): the knock-down goal does not hold it.
