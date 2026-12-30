# The body of a creature from outside the shown window (ARC-RENDER-6791)

Sources: no new executable reading; the object draw list (0x43B390) and [the residency of the original](../../architecture/residency.md) as read before, and [the place of a creature the hero comes back to](ARC-WORLD-6786.md).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6791-1 | a creature that stands or lies in the shown sectors and was first placed in another one | The original draws the objects of the tiles in view (0x43B390): a creature is in the list of the tile it stands on, and the sector it was first placed in plays no part. Ours makes a body for each row of a window's nine sectors and took the rows of the sixteen around them without one, so a creature lured or killed across that edge was there for the rules, not on the screen, once the hero came back to a window without its first cell. Now such a creature gets the body of its own row's art as soon as the session has it in the nine sectors (`AreaOutsideBodies`). Both rule modes, no switch, no save schema change. | Reconstruction slip, fixed ([#6791](https://github.com/Simarglok/arcanum-steamwoven/issues/6791)) |
| R6791-2 | its place, size and light | As the plan would have made it on its first cell: the scale, the shrunk flag, the blend, the flat flag and the pixel offset of its map data; the movers and the fallen poses take it from there as they take a body of the plan. A row whose flags leave it without a body in the plan gets none here. | Project rule |
| R6791-3 | limits | A creature whose first cell lies beyond the ring of sectors has no row in the window and is neither held nor drawn after a map change or a load ([#6804](https://github.com/Simarglok/arcanum-steamwoven/issues/6804)). A creature with a light or a glow of its own gives none until the window holds its first cell ([#6805](https://github.com/Simarglok/arcanum-steamwoven/issues/6805)). | Project limits |

Tests: `AreaOutsideBodiesTests`, `QuestScenarioFallenPlaceRealDataTests` (opt-in); native stage `fallen-place`.
