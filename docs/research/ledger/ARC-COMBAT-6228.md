# The body of a companion on its home map (ARC-COMBAT-6228)

Sources: no new executable reading; the kill 0x45DA20 and the dying goal 31 as read for CW11.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6228-1 | a dead follower is led | The kill takes the NPC off its leader's followers ([CW12](scripts.md#dead-companion-body-of-another-window-arc-script-4924)). The session's party order keeps it, so the AI host's roster and the viewer took the body for an NPC the hero leads and the host did not hold it; by reading, its decay then found no cell and was put off each time. A dead follower is led no more (`WorldAssembly.Leads`), so the body on its home map is an NPC of the host. | Reconstruction slip, fixed ([#6228](https://github.com/Simarglok/arcanum-steamwoven/issues/6228)) |
| R6228-2 | the cell of that body | It lies where it died ([CW11](scripts.md#dead-companion-body-of-another-window-arc-script-4924)). Steamwoven drew it, and answered whoever asked, on the cell its map data stores it on: an arrow in flight missed it. The host now takes the companion's recorded cell (CW19 there) when it has no place of its own for the NPC (`AreaCompanionPlacement.StandingPlaces`), at the death and after a load; a body pulled later is recorded there. Tests `FallenCompanionCell6228Tests`, native stage `follow-town` (`fallen-home`). Both rule modes, no switch, no save schema change; an older save with the death cell shows the body right at its load. | Reconstruction slip, fixed ([#6228](https://github.com/Simarglok/arcanum-steamwoven/issues/6228)) |
