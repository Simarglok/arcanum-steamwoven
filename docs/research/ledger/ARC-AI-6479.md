# The goals of the stand-art end node (ARC-AI-6479)

2026-12-28, the task's own reading of the exports only, F1, no oracle run: the pointers of the goal table 0x5B03D0, field +0x1E0 of each descriptor, and the decompiled end nodes. Source: [#6479](https://github.com/Simarglok/arcanum-steamwoven/issues/6479).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6479-1 | goal table 0x5B03D0, end nodes (+0x1E0) | The stand-art node 0x42B090 belongs to goals 0, 2, 3, 4, 7, 8, 18, 19, 20, 26, 33, 34, 51, 52, 55, 56, 63, 67, 68, 79, 82 and 86, as [WO7](world.md) says. Goals 5, 61 and 80 have 0x430F20; goals 6, 9, 10 and 21 have none; goals 1 and 77 have 0x42DED0. The list in VBG19 ([npc-ai](npc-ai.md)) was wrong in goals 3, 5, 6, 7, 8, 9, 10, 18 and 21. | Original |
| R6479-2 | attempt-move end node 0x430F20 | It computes the stand art and drops the result: the object's art is not written, so no crouch comes from it. | Original |

What Steamwoven builds, in both rule modes: `AiExecutorRules.StandsArtAtEnd` is the one list of the 22 goals; the offset rule `CentresAtEnd` adds goals 37 and 57 to it, and `CritterEndNode` crouches a concealed NPC at the end of these goals and of goal 37.

What changes for a concealed NPC, goal by goal:

| Goal | Before | Now |
| --- | --- | --- |
| 8, walk near | a sneaking follower that walked up to the hero stayed upright | it crouches on arrival, and when the walk is cut short |
| 7, walk to a tile | crouched only through the step goal 5 on top of it | crouches also when it ends or is cut short with no step goal on it |
| 5, the step goal | crouched at the end of every planned segment | leaves the pose; the goal under it (4, 7, 52, 55, 56, 68) crouches at its own end. Goal 33 is replaced on arrival by 34, 67 or 86, which crouch at theirs; the end node the original runs for the replaced 33 is modelled for the pixel offset only, and the attempt starts in the same step |
| 6, the pause without a path | crouched | leaves the pose; the goals it is pushed on crouch, so nothing is seen |
| 3, 9, 10, 21 | | no NPC runs them here: 3 and 21 are the hero's, whose pose the viewer owns, and nothing starts 9 and 10. In the list, or out of it, for the table's sake only |
