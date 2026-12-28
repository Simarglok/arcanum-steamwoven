# The range test near a target (ARC-AI-6350)

2026-12-28, read in the exports: the decompiled 0x425130, 0x425840, 0x43FE00, 0x4257E0, 0x4D7110 and 0x428A10, and the listing of 0x425840; no oracle run. It continues [R6276-4](ARC-AI-6276.md). Source:
[#6350](https://github.com/Simarglok/arcanum-steamwoven/issues/6350). All F1. No bug of the original found.

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6350-1 | first step (0x425840) | Blocked when the target's tile is blocked by terrain (0x4D7110). Else the step's traversal (0x43FE00) runs with the target made no-block and names the first blocker it meets and its object type; blocked only for type 0, a wall. A portal (1), an object or a critter answers clear. The terrain of the tile stepped onto is not asked. This corrects [AP1](combat.md) and [EX11](npc-ai.md), which let any blocker but the target count. | Original, built (`AreaRouteSource.RangeStepClear`) |
| R6350-2 | order of the traversal (0x43FE00) | It stops at the first blocker. A straight step asks the walls and portals of the tile left, then everything on the tile entered. A diagonal step asks four straight ones: the counter-clockwise corner and on to the end, then the clockwise corner and on. So a thing on the first corner hides a wall met later, and the answer is clear. | Original, built in both modes. Not built: the order of walls and things inside one tile (walls come first here) |
| R6350-3 | windows (0x43FE00, 0x4257E0) | A window piece of a wall is a wall to a diagonal step and to a walker that jumps no window, else it does not count. | Original, built |

## Callers

0x425840 has two callers, and both ask it the same way: nothing but terrain under the target and a wall counts.

| Caller | Goals | What follows a wall |
| --- | --- | --- |
| the range test (0x425130) | 8 and 56 near a leader or an object, 24 and 69 follow, 33 skill, 38 and 81 use, 39 and 40 item, 18 and 79 attack, 25 and 52 flight | the walk is planned again; the attack approaches; the flight ends |
| the use itself (0x428A10) | 38 and 81 (the hero's click) and 12, the opening of a door, by an NPC too ([TT18, TT19](technology.md)) | the use is not done and the run ends. Not changed here |

## Rule modes

A door the walker opens itself never stood in the way here. One it cannot open (locked, jammed, held) does not count in the original, so a follower stands before it with its leader behind it. Original keeps that; in Steamwoven the
door counts as a wall (`RangeTestPassesLockedDoors`, [rule modes](../../world/rule-modes.md)), unless it is the target itself, whose lock an NPC or companion picks from outside. A wall or a door whose record cannot be read
counts as standing in the way (a rule of the project). The attack in Steamwoven asks whether the blow reaches instead (`BlockedAttackerStandsStill`), and a companion's own run there asks the
distance only; neither changes.
