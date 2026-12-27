# The art of a raised critter (ARC-COMBAT-6321)

2026-12-27: read from the decompiled C of the retail 1.0.7.4 executable for [#6321](https://github.com/Simarglok/arcanum-steamwoven/issues/6321); F1, one reader, nothing run.
It continues HL4 ([skills](skills.md)) and [R5781-1](ARC-COMBAT-5781.md).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6321-1 | the art at the raise (heal applier 0x4B58C0; animation 0x503E50, frame 0x502C40, art write 0x43EB30, fatigue 0x45D5A0) | For a dead PC or NPC, once the raise flag, the two refusal flags and the raise script let it pass, the first thing the raise does is to write the critter's art (field 1): the same art with animation 0 at frame 0. It does not look at the art shown before, so the animation the critter died in does not matter. It starts no goal: no get-up plays, and the fatigue setter called later with 10 starts the fall only for a critter that faints, and the get-up starter (0x434DE0) at a later fatigue heal needs animation 7 shown, which the raise has already replaced. It ends the flee goals of an NPC in FLEE (0x4AF170, MR12) but no dying goal: one still on the table goes on, and its frame step (0x42D6F0) and its finish (0x42FFE0) work on the art shown then, the standing one. | Original |

**Where a player meets it:** an NPC or companion killed by a death spell, a script or with the violence filter on, or while it was falling or knocked out, and then raised.

**Built** for NPCs in both rule modes in the AI host (`AreaAiHost.ArtOf`, `ShowArt`): the pose a critter died in goes when it lives again; the fall of a living critter (a knock-down, a faint, a script's prone) stays.
A dying goal that outlives the raise runs to its end without a pose. In the original it plays the frames of the standing art once; and a raise in the 5 ms before the goal's first step would still let the living critter play its death. Neither is built.
The hero's half, which still plays its get-up, is [#6345](https://github.com/Simarglok/arcanum-steamwoven/issues/6345).
