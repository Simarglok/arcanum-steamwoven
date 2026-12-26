# The rest of a walk at a tile's centre (ARC-WORLD-5747)

2026-12-27, F1: the decompiled C read, the frame offsets of the installed ARTs counted, nothing run. Source: [#5747](https://github.com/Simarglok/arcanum-steamwoven/issues/5747). It continues [WO1 to WO14](world.md#pixel-offsets-of-a-walking-npc-arc-render-5144).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5747-1 | walk update 0x4305D0 (frame step 0x43F7F0, re-base 0x4B9420, centre test 0x42EF60) into the retarget 0x425430 (goal 5 node 5) and the planner 0x426560 (ARC-WORLD-5747: the decompiled C, the frame offsets of the installed ARTs summed, nothing run) | A walk meets a tile's centre exactly only when its frames happen to: the centre test passes at the first frame on or past it, and what is over stays while the path goes straight on. A path (at most 8 tiles) starts on the ART's frame 0 with 0, 0 and ends with 0, 0, so the first seven centres are the ones a retarget meets; the human's rests there are in the table below. With a rest other than 0, 0 the retargeted plan forces one tile straight on (WO6), and a tile that refuses it loses the click. | Original; Steamwoven turns at the centre (`RetargetWalksOneMoreTile`) |

## The rests

The offset in pixels left at the
first seven centres of a straight path, for the human man without armour out of combat (`WalkRestAtCentreRealDataTests`, opt-in `DAT_ROOT`; it prints all 66 walk and run ARTs of the hero's bodies). By the original's rotation: 0 up, 1 up right, 2 right and so on.

| Gait | Rotation | Offsets of one cycle (10 frames) | Rest at centres 1 to 7 |
| --- | --- | --- | --- |
| walk | 0 (4: y negated) | 0, -30 | 0,-1; **0,0**; **0,0**; 0,-1; **0,0**; **0,0**; 0,-1 |
| walk | 2 (6: x negated) | 60, 0 | 2,0; **0,0**; **0,0**; 2,0; **0,0**; **0,0**; 2,0 |
| walk | 1 (3, 5, 7: mirrored) | 42, -22 | 2,-2; 1,-2; 0,-3; 2,-5; 0,-5; 2,-7; 4,-9 |
| run | 0 (4: y negated) | 0, -85 | 0,-3; 0,-5; 0,-1; 0,-4; 0,-1; 0,-3; **0,0** |
| run | 2 (6: x negated) | 170, 0 | 6,0; 10,0; 2,0; 8,0; 2,0; 6,0; **0,0** |
| run | 1 (3, 7: mirrored) | 119, -60 | 2,-2; 14,-8; 19,-11; 1,-2; 13,-8; 18,-11; 0,-2 |
| run | 5 | -119, 60 | -2,2; 0,1; -19,11; -1,2; -13,8; -18,11; 0,2 |

- The woman's differ in the walk's slanted ways alone (centres 3 and 4: 3,-4 and 1,-4). Armour changes no zero. The dwarf's, the halfling's and the half-ogre's walk meets every centre on the four straight ways, and no body meets one on the slanted ways.
- So a retarget on a slanted way always takes the extra tile, and on a straight way it depends on the tile: a walking human takes it at centres 1, 4 and 7, a running one at 1 to 6.
- Built: `HeroStride` counts the frames of the hero's own walk ART (`StrideFrames`) beside the walk, and `HeroAdapter.PlanOwnWalk` forces the step under Original when a rest is left. Steamwoven turns at the centre: the
  extra tile, and the click lost when a wall, a critter or the clicked tile itself is straight ahead, follow from the frame the ART is on and not from anything the player did (the owner's rule for doubtful behaviour of 2026-12-27).
- Not modelled: the rest is not drawn (ours walks from centre to centre in even time); a step through a window is taken to end on the centre (goal 14 not followed); after a change of gait or a retarget at a turn the count begins with frame 0;
  a walk that begins off the centre (a cut push) counts from 0, 0; a body without readable frame offsets has no rest.

## The action points of a refused step (0x4B7790, read whole)

Outside a round, and for anyone but the current critter, it answers yes and does nothing else. For the current one it stores the asked cost as the pending cost (0x5FC244), shows the points of the
local PC and answers whether they cover the cost (the local PC's overdraw: EX21); it takes no points. A refused first step goes to node 10 (0x433270), which charges 2 to anyone but the local PC, and the end step charges the pending cost to anyone but the
local PC (0x423560). So the hero pays nothing in either rule mode, and there is no original bug to switch; an NPC pays (EX6, EX20).
