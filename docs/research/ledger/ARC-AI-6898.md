# The follower tree for its seven readers (ARC-AI-6898)

2026-12-31, F1: the exports of the retail 1.0.7.4 executable, read again by an independent reader; nothing run. Source: [R6887-18](ARC-RES-6887.md),
[#6898](https://github.com/Simarglok/arcanum-steamwoven/issues/6898). Both rule modes, no switch, no save schema change. "The tree" is the list of 0x441260.

| ID | Function (address) | Original 1.0.7.4 | Ours |
| --- | --- | --- | --- |
| R6898-1 | all followers list 0x441260 | The direct followers in array order, then the whole tree of the first, of the second and so on; the root is not in it; no filter. One told to wait has left its leader's array, and who follows it is out of the tree with it. | `FollowerArrays.TreeOf`, `GameSessionOwner.QueryFollowerTree`; `AreaAiHost.FollowerTree` leaves out one its map does not know and keeps who follows that one. |
| R6898-2 | party size and level sum 0x4AE0A0, 0x4AE020 | The root and everyone of its tree. The root of an NPC is its direct leader (0x45DE00), so a companion's follower is measured by the companion and its tree, not by the hero's party. | Fixed: the host gave the direct ones. A follower the host cannot read is not counted. |
| R6898-3 | heal 0x4A8940 | The healer, its leader (the player character at the top, else the direct one), then the leader's tree without the healer; the first who can be helped ends it. | Fixed: the host gave the direct ones. One the host cannot read is passed over. |
| R6898-4 | level step 0x4A69C0, 0x4A6CB0 | Everyone of the hero's tree steps by the hero's old and new level, at any depth; no message. Scheme 0 spends nothing: the level rises and the points stay. The Educator's lesson after it (0x4C2950) takes the direct followers only. | Fixed: the direct ones stepped. One without a readable sheet is skipped, as before. The pass over the waiting ones takes in the original any near NPC that waits and whose chain ends at the hero; ours the hero's own waiting ones only ([#6907](https://github.com/Simarglok/arcanum-steamwoven/issues/6907)). |
| R6898-5 | bad associates 0x45F460 | The tree of the hero, asked for the hero itself or for an NPC whose chain of leaders ends at the hero (0x45DDA0); a chain that ends at an NPC answers false. | Fixed twice: the direct ones were walked, and the direct leader's (0x45DE00) list, so an NPC leader's own followers could answer true. One without a row on the shown map leaves the answer unknown unless another decides, as before. |
| R6898-6 | exit gate 0x4B3D90 | A near, active foe in a fight whose focus is the critter or anybody of its tree. | Fixed: `CanExit` asked for the direct ones. Every follower counts, readable or not. |
| R6898-7 | entry into combat mode 0x4B3F80 → 0x4AA580 | Only the local hero's entry; the mark is lifted from everyone of the tree. | Fixed: `AllowFollowersOnCombatModeEntry` took the direct ones. Every follower counts. |
| R6898-8 | town map 0x566130 | After the hero's marker one marker 204 for everyone of the tree, in its order, where it stands at each redraw; no test for the dead, the hidden or the fog. | Fixed: `AreaTownFollowers.Cells`. A follower on another map, and one neither the companion group nor the AI host holds, has no marker. One outside the picture is left out ([WM81](ui-audio.md)). |

The comment draw 0x4AE9E0 and the summon choice 0x4ABC70 take the direct array; they are left as they were.

**Cost.** The two readers of the AI pass build the tree once per question, with no cache. Measured on the M4 Pro (Release, a hero with one companion who leads one NPC, 20,000 calls): the tree itself takes 0.9 us,
for an NPC that leads nobody 0.3 to 0.7 us; with the look-up of each follower 11.9 us against 11.5 us for the direct list, in a heal pass of about 41 us.
