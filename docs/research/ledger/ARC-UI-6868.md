# The interrupt as the character sheet opens (ARC-UI-6868)

2026-12-31, F1: the functions read in the decompiled C; nothing run. Source: [#6868](https://github.com/Simarglok/arcanum-steamwoven/issues/6868).
It details [CS2 and CHW28](character.md#character-sheet-original-look-arc-ui-075). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6868-1 | sheet open 0x5597C0, interrupt 0x424070 | The last step of every open that succeeds is one interrupt of the shown critter's runs at level 4, whatever the mode (the hero's own sheet, the read-only sheet of an NPC). A refused open and the close that a second open makes interrupt nothing. | Original, built in both rule modes (`AreaAiHost.InterruptForSheet`) |
| R6868-2 | arrows 0x55B0E0; reply UI 0x567E30 and 0x568280; Identify 0x57CF70; follower panel 0x56A9D0 | An arrow closes the sheet and opens it anew for the other follower, so each switch interrupts the follower it leads to. The reply of a dialog, Read Aura and the follower menu open by the same function. | Original, built: all of them, and the gamepad's page of a companion, pass `OpenNpcSheet` |
| R6868-3 | interrupt rule 0x44E2C0 | At level 4 a run whose current goal has priority 1 to 3 ends (a walk, an approach, an attack already begun); priority 4 (a spell attempt) and 5 refuse; a no-interrupt goal (spread out) goes on. Nothing holds the critter afterwards: its next AI pass may start a run again, so a follower too far from the hero sets out once more. | Original, the table's rule since ARC-DEV-131 |
| R6868-4 | interrupt rule 0x44E2C0 | Priorities 1, 2 and 3 end at level 3 as at level 4, priorities 4 and 5 refuse both. So level 3, at which the hero's own sheet stops him here, ends the same goals by the rule as the original's 4. | The level makes no difference and stays; a test holds it for every goal of the table. One difference beside the level: while the hero is knocked down or gets up (priority 3) the viewer's stop leaves his runs alone (ARC-DEV-189), where the original's open ends them. Open: [#6875](https://github.com/Simarglok/arcanum-steamwoven/issues/6875) |

Project: a companion's walk after its leader or to an ordered tile is no run of the goal table here, so the interrupt ends it beside the table's runs.
