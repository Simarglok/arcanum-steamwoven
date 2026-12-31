# The light of a creature from outside the shown window (ARC-RENDER-6805)

Sources: no new executable reading; [LT10, LT12](world.md#lights-on-all-maps-arc-res-069) and [R5857-4](ARC-RENDER-5857.md) as read before, and [the body of such a creature](ARC-RENDER-6791.md).

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6805-1 | a creature with a light that stands or lies in the shown sectors and was first placed in another one | In the original the light is a part of the object: a move relinks it into the list of the sector the object comes to (0x4DD020, 0x4DD320, LT10), and a kill leaves it on the body (R5857-4). Ours read the lights of the rows of a window's nine sectors alone, so such a creature had a body without its light. Now its light comes from its own row once it has a body here (`AreaOutsideLights`), and stands by the mover's or the group's pose. Both rule modes, no switch, no save schema change. | Reconstruction slip, fixed ([#6805](https://github.com/Simarglok/arcanum-steamwoven/issues/6805)) |
| R6805-2 | one that stays outside | It is not drawn and gives no light in the window. A light the session recalculated from its worn items was given there before; it is left out too. | Project rule |
| R6805-3 | the glow of the wisps | A presentation difference of our own (ARC-RENDER-2064): it follows the same rows, also for a wisp the hero leads. | Project rule |
| R6805-4 | who it is in the installed data | On the main map, the only one shown by windows, 25 wisps (prototypes 28471 to 28474) and one NPC with a saved light (27337 at 75574,93753). A third one (27333 at 75606,93720) is a generator's template that is switched off. No creature there has an overlay light. | Counted 2026-12-31 |
| R6805-5 | limits | The light of a creature of the window's own rows goes on when it is switched off or destroyed ([#6816](https://github.com/Simarglok/arcanum-steamwoven/issues/6816)). | Project limit |

Tests: `AreaOutsideLightsTests`, `QuestScenarioOutsideLightRealDataTests` (opt-in); native stage `outside-light` (red without the change: no light and no glow).
