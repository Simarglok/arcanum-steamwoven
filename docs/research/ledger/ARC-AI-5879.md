# A follower's run after its leader (ARC-AI-5879)

2026-12-27, one Opus reader: the decompiled exports, the goal node records of 5, 8, 24, 56, 61 and 69 decoded from the file image, two constants looked at in the listing; no oracle run. Source: [#5879](https://github.com/Simarglok/arcanum-steamwoven/issues/5879). Distances are the larger axis difference (0x4B96F0) in tiles. No bug of the original found. Built in `CompanionFollower` and `RouteFollower`; the switches are in [rule modes](../../world/rule-modes.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5879-1 | plan node of goals 8 and 56 (0x427990), the path request (0x41F3C0) | The leader is switched off for the search and the path goes to its own tile. It is cut to its first 8 steps and then loses one more step, a cut path too: a segment is at most 7 steps (corrects GT231's 8; the lost step is for a container, scenery or critter target only, [R6276-1](ARC-AI-6276.md)). When that leaves nothing (the leader's tile blocked, no path) a second plan ignores the block and ends at the range. No path: goal 6 holds 1 s, then the whole run ends. Budget 4 × distance + 5, 5 more at each later plan of the run; an entangled mover gets no path. All NPCs share a limit of about 10 searches or 250 ms of searching a second. F1. | `FollowRunEndsBesideLeader`: Original, the segments; Steamwoven stops at the range. Not built: the second plan, the 1 s, the growing budget, the shared limit |
| R5879-2 | range test (0x425130), first step (0x425840), range value (0x42BF40) | The range is 2, spread out 5. True within the range when the leader's tile is not blocked and nothing blocks the first step toward it (only a wall does, [R6276-4](ARC-AI-6276.md)). Asked at the run's start and between two segments, never at a step. F1. | the same switch |
| R5879-3 | goal 5 (0x425430), goal 61 (0x4254C0) | The runner's segment never looks at the leader; the walker's ends when the leader's tile changed (agrees with GT231). F1. | Both modes: a companion's segment is walked to its end |
| R5879-4 | AI event delay (0x4AD610, 0x4AD5D0, 0x4AD200), far follower (0x4AD4D0) | The next pass comes 250 + 4750 × d / 30 ms after the last one, d the distance to the PC then, at most 30: 883 ms at 4 tiles, 1358 at 7, 5000 at 30. Nothing random but the first event's 0 to 5000 ms. Neither the leader's movement nor a run's end asks for an earlier one. Beyond 30 tiles the pass stands the follower on the leader's tile, on the screen or not. F1. | `FollowWaitsForAiPass`: Original; Steamwoven at once |
| R5879-5 | follow starter (0x4346A0), gait choice (0x425340), run flag (0x42B940) | Starts beyond 4 tiles, spread out 7; walks up to range + 2, which is 4 and 7. So a follower that starts by itself always runs. A walk comes only from the order to spread out (goal 69, no start distance) and from a leader who steps back in the 5 ms before the goal starts. A run under way is left alone by the passes. The run flag is tested again at each segment: a load of 60 % or more walks. Neither the leader's gait nor his sneaking is read. Thresholds F2, the rest F1. | `FollowerAlwaysRuns`: Original; Steamwoven walks after a leader who walks. Not built: goal 69's walk |
| R5879-6 | can act (0x45D790) in the start gate (0x4348E0) | A held follower's run ends at its next step (R5882-1), no pass starts one during the hold, the first pass after it does. F1. | Both modes; an entangled runner ends its segment in Original and its step in Steamwoven (`EntangledPcKeepsMoving`) |

Where a run toward a leader who stands ends, on open ground (from R5879-1 and R5879-2):

| Leader at | 5 to 8 | 9 | 10 to 15 | 16 | 17 to 22 |
| --- | --- | --- | --- | --- | --- |
| stops at | 1 | 2 | 1 | 2 | 1 |

Spread out: from 8 at 1, 9 at 2, 10 at 3, 11 at 4, 12 at 5, 13 at 1. The order to spread out therefore widens only the start distance.

## The long way, before and after

`QuestScenarioCompanionWalkRealDataTests` (opt-in `DAT_ROOT`): the hero goes 96 cells from the Crash Site and back, twice, and turns back three times. Virgil's largest distance in tiles, the group's mean, how often a companion came to a stand, how often it changed between walk and run in motion, and the time from the hero's stop to the last companion's.

| Way | Before, both modes | Original | Steamwoven |
| --- | --- | --- | --- |
| the hero runs | 7, mean 4.5, 5 stands, 130 changes, 2.1 s | 15, mean 6.3, 6 stands, 0 changes, 1.1 s | 7, mean 3.9, 7 stands, 0 changes, 0.6 s |
| the hero walks | 5, mean 3.4, 8 stands, 111 to 115 changes, 0.9 s | 6, mean 3.5, 73 stands, 0 changes, 1.1 s | 6, mean 4.0, 7 stands, 0 changes, 1.7 s |
| the hero runs, Virgil spread out | 12, mean 7.4, 6 stands, 68 changes, 2.1 s | 14, mean 6.9, 8 stands, 0 changes, 2.8 s | 11, mean 6.4, 10 stands, 0 changes, 0.8 s |
| the hero runs with two companions | 7 | 10 | 6 |

Virgil never fell so far behind that he had to be stood beside the hero. The second companion's Speed is 4, so its run is slower than the hero's: it falls back to 32 or 33 tiles and is stood beside him, before and after.
