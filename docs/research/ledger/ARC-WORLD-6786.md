# The place of a creature the hero comes back to (ARC-WORLD-6786)

Sources: no new executable reading; the object with its location kept in the map's own files as read for [the persistence of the original](../../architecture/original-persistence.md) and [its residency](../../architecture/residency.md).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6786-1 | a creature of the main map after the hero went to another map and came back | The original has one object, whose location is a field of it: dead or alive it is where it was left, however the hero comes back and whichever sectors are loaded. Ours shows the main map as a window of nine sectors, and a host built for a window stood an NPC on its recorded place (`npc.pos`) only when the window held that cell. The way out of the Crash Site cave opens the window one sector to the west of the start's, so whoever had fallen in the sector at the other edge was put on its first cell, over no blood, and stayed there when the window moved on. The record itself was right all the time. Now a window takes every recorded place; a map shown whole still refuses one it does not hold (a damaged value). Both rule modes, no switch, no save schema change. | Reconstruction slip, fixed ([#6786](https://github.com/Simarglok/arcanum-steamwoven/issues/6786)) |
| R6786-2 | the living | The same rule stood a living creature on its first cell, and its next step overwrote the record. | Fixed with R6786-1 |
| R6786-3 | a save from before | The record of a body was kept, so a save made after the fault shows the body where it fell again. A living creature that acted after the fault has only its later place. A body whose place was never recorded lies on its first cell. | Project limits |
| R6786-4 | limits | A creature whose first cell lies outside the shown window has no body art there and is not drawn ([#6791](https://github.com/Simarglok/arcanum-steamwoven/issues/6791)). A body is drawn in the facing of its map data, not in the one it fell with, which the host keeps ([#6792](https://github.com/Simarglok/arcanum-steamwoven/issues/6792)). A living creature recorded on the very cell the hero arrives on is stood on its first cell. | Project limits |

Tests: `RecordedPlaceOutsideWindow6786Tests`, `QuestScenarioFallenPlaceRealDataTests` (opt-in); native stage `fallen-place`.
