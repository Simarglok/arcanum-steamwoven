# The decay of a pulled companion's body in another window (ARC-COMBAT-6696)

Sources: no new executable reading; the event 0x45EB50 and its walk as read for [PO10 and BD9](npc-ai.md#body-decay-built-arc-world-1158).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6696-1 | the body of a companion that died exactly on its stored cell and facing and was pulled away | The original has one object that goes one game day after the death wherever it lies. Such a companion has no companion cell (`npc.cell`), so the AI host recorded the pull as its own place (`npc.pos`) and no stored cell (`npc.home`). A window without its row finds, lists, draws and decays a body only by these two records ([CW6](scripts.md#held-items-of-a-companion-of-another-main-map-window-arc-script-4121), [R6498-1](ARC-COMBAT-6498.md)): the body's list was not attached and its decay did not take it. The host now writes the group's own record (cell and stored cell) at the first move of such a body, so it is as any other companion's. Both rule modes, no switch, no save schema change. | Reconstruction slip, fixed ([#6696](https://github.com/Simarglok/arcanum-steamwoven/issues/6696)) |
| R6696-2 | limits | A body that was never moved from its stored cell, and one pulled in a save from before this rule and not moved since, wait for a window with their row, as the body of any other NPC does. | Project limits |

Tests: `FallenCompanionCell6228Tests` (`One_that_died_on_its_stored_cell_and_was_pulled_decays_in_another_window`).
