# The place of a creature drawn mirrored (ARC-RENDER-6807)

Sources: no new executable reading; the drawing of a mirrored critter (0x502360, 0x5031C0) as read for [R6792-4](ARC-RENDER-6792.md) and AP-006 ([actor placement](../actor-placement-evidence.md)). The counts are of the installed 1.0.7.4 data, 2026-12-31.

| ID | Subject | Finding | Verdict |
|---|---|---|---|
| R6807-1 | a creature that has not moved and faces 1 to 3 | The original mirrors the hot spot with the picture whenever it draws the art (width - x - 1, 0x5031C0), whether the creature has moved or not. Ours placed the body of the map data by the hot spot its file names, and mirrored it only from the first step, turn or fall on: the body then jumped sideways. Now `AreaScenePlan.Hotspot` mirrors it for critter, monster and unique NPC art (classes 2, 12 and 13), so the body of the plan, a created one, one from outside the shown window, one redressed and one on a monster's art stand where they stand after a step; the pointer, the ring and the parts drawn on a body read the same place. Both rule modes, no switch, no save schema change. | Reconstruction slip, fixed ([#6807](https://github.com/Simarglok/arcanum-steamwoven/issues/6807)) |
| R6807-2 | the distance over the stand ARTs | Between the two hot spots of the first frame of the groups 5, 6 and 7 (group 0 of a one-group file): critters 2214 frames, median 15 pixels, largest 54; monsters 381, median 13, largest 55; unique NPCs 325, median 11, largest 53. | Measured |
| R6807-3 | the creatures it moves | Of the 3429 NPCs the installed maps draw at the start, 504 on 39 maps face 1 to 3; 467 of them stood beside their place, by 4 pixels in the median, 12 or less for nine of ten and 33 at most, before the scale of the object (a snake of the Tarant sewers), 348 too far left and 119 too far right. | Measured |

Tests: `AreaMirroredBodyTests`; `AreaMirroredBodyCensusRealDataTests` (opt-in).
