# A new destination for a walk under a kept spell's glow (ARC-COMBAT-6731)

Sources: the readings of the retail 1.0.7.4 executable already in the ledger (GT3, GT14, GS4, VG4, VG6, GS30, GT158 to GT161, [R6708](ARC-COMBAT-6708.md#the-other-readers-of-the-first-run)); nothing was
read again (F1). The rule and its switch are those of [R6709](ARC-COMBAT-6709.md): `CombatAnomalyProfile.OverlayHidesRun`.

| ID | Reader in the original | With the glow of a kept spell in a lower slot, Original | Steamwoven |
|---|---|---|---|
| R6731-1 | a click on the ground while the hero walks (0x433640, 0x433C80 over 0x44E830) | The walk is not found and a fresh one ends it. During the town route the hero goes straight to the click: the other waypoints and the view follow (run flag 0x80000) are lost. | As without a glow: the click changes the last waypoint, the bottom goal of the run, and the view follows on. |
| R6731-2 | the routine's walk and a script's walk or run of an NPC (0x4341C0, 0x434400) | Each order starts a fresh walk, to the same tile too. | The walk under way goes on, with the new destination if it differs. |
| R6731-3 | the back-off of an NPC that already runs (0x433C80) | A fresh run ends the one under way. | The run gets the new destination. |

A script's "run to" also turned the run flag on by looking for the run it had just started, so a glowing NPC walked in both modes. That was a slip of ours: in the original the first node of goal 55
turns the flag on ([SW3](scripts.md)), whatever run stands before it. Now the started run itself is marked, in both modes.

Of the readers of the first run one keeps it in both modes: `HeroStartContext.FidgetMain`, a press in a round over a held fidget, which no known case reaches (R6690-7).

Tests: `KeptSpellGlowTests` (the click, the NPC's walks, the script's run), `AreaAiBackOffTests`; the click during the town route in the client in the smoke stage `worldmap`.
