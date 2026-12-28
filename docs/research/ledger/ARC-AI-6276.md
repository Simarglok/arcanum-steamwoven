# The walk near an object (ARC-AI-6276)

2026-12-27, one Opus reader: the decompiled exports, the listing for the branch order of 0x427990 and 0x425840, the goal node records decoded from the 1.0.7.4 image; no oracle run. It continues [R5879](ARC-AI-5879.md),
[AP6](combat.md) and [GT133](../../architecture/goal-table.md). Source: [#6276](https://github.com/Simarglok/arcanum-steamwoven/issues/6276). D is the distance on the larger axis, N the range in the goal's frame. All F1 unless marked. No bug of the original found.

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6276-1 | first plan (0x427990) | To the target's own tile. A container, scenery, PC or NPC (types 2, 3, 15, 16) is switched off for it and needs a path of two steps or more; the path is cut to 8 steps and then loses exactly one, whatever N is. A wall, a portal or an item stays: with N above 0 and run flag 0x4000 its path ends on the tile before (request flag 0x1, cut to 8), else on its tile, and nothing more is lost. The minus one of R5879-1 therefore holds for the four types only. | Original, built (`NearRoute`). Steamwoven makes the same plan and stops at N (`FollowRunEndsBesideLeader`) |
| R6276-2 | second plan (0x427990) | Only when the first fails and N is 1 or more: a path that ends beside the target whatever is on its tile, cut to 8. With flag 0x4000 it is walked as it is; without it N − 1 steps are dropped, and none left is no path. For the four types without the flag the original first plans once more to their own tile with the target switched on again (cut to 8, nothing lost); that is stricter than the first plan and changes no result, so it is not built. A failure goes to goal 6 (1 s, the run ends; in a round at once, 0x4246D0). | Built for the AI host's NPCs. Not built for a companion's own run |
| R6276-3 | parents of goal 8 and of the same planner | See the table below. No parent ends short of its range: goal 8 pops only when the range test is true, and a segment that ends too far away is followed by a new test and a new plan. | Original, built; a test walks each range from 2 to 29 tiles |
| R6276-4 | range test (0x425130), first step (0x425840) | True when D is at most N, the target's tile is not blocked by terrain, and no wall stands on the first step toward it. A door, an object or a critter on that step does not count, which corrects "nothing blocks the first step" of R5879-2. | Original, built ([R6350](ARC-AI-6350.md)); Steamwoven counts a door the walker cannot open (`RangeTestPassesLockedDoors`) |
| R6276-5 | combat | The attack approach is goal 79 with its own planner 0x4280D0. A spell has no approach: no node leads to the walk of goals 26, 73 and 82. The use of a skill (33) in combat plans with 0x427990. | Original, built before |

| Goal | N | Target | Flag 0x4000 | Walks with | Started for an NPC by |
| --- | --- | --- | --- | --- | --- |
| 15 pickup | 0 | item | yes, without effect | 8 | the idle AI's loot (0x4A8F90) |
| 21 talk | 1 | critter | no | 8 | nobody, the hero's click only |
| 38, 81 use | 1 for a container or a critter, else 2 (0x428930) | object, container, body | yes | 8 | nobody, the hero's click only |
| 39 item use | 1 | any | yes | 8 | an AI action of kind 2 (0x4AC320) |
| 40 item with skill | 1 | any | yes | 8 | script action 0x4F (0x4352C0) |
| 33 skill | 1 | critter, portal | yes | its own node, then 5 | an AI action of kind 3 (0x4AC350), script steal 0x73, the healer's service (0x419CB0) |
| 24 follow, 69 spread out | 2, spread out 5 (0x42BF40) | leader | no | becomes 8 up to N + 2 tiles, else 56 | the follow starter (0x4346A0), the order 0x45F600 |

Where the first segment ends on open ground, in tiles from the target:

| Target, N | D = 1 | 2 | 3 | 5 | 9 |
| --- | --- | --- | --- | --- | --- |
| the four types, 1 | stays | 1 | 1 | 1 | 2, the next at 1 |
| the four types, 2 | stays | stays | 1 | 1 | 2 |
| the four types, 5 | stays | stays | stays | stays | 2 |
| the four types on a tile something else blocks, no flag, 2 | stays | stays | 2 | 2 | 2 |
| the same, 5 | stays | stays | stays | stays | 5 |
| portal or wall with the flag, 1 | stays | 1 | 1 | 1 | 1 |
| item, 0 | 0 | 0 | 0 | 0 | 1, the next at 0 |

## Before and after

The AI host planned every such walk to a tile beside the target and cut it at the first tile within N. Two things differ now:

- **Original**: an NPC near its leader ends 1 or 2 tiles from him, a spread-out one too; segments have at most 7 steps.
- **Both modes**: the last step toward the target is tested. Before, an NPC whose target stood close behind a wall went to the near side of the wall and its run ended there; now it goes round when the walk's budget allows.

Not read: whether spell or eye candy data start goal 20, 21, 23, 38 or 81 for an NPC (0x4514E0, 0x4CCF70).
