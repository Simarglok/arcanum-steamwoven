# Walls left out under a faded roof (ARC-RENDER-6486)

Source: [#6486](https://github.com/Simarglok/arcanum-steamwoven/issues/6486). It confirms [R5784-2](ARC-RES-5784.md) and corrects its word on shadows. Prose and addresses only. Read on 2026-12-28 in the exports of the 1.0.7.4 executable by a second reader; no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6486-1 | object draw 0x43B390, test at 0x43B5A2 | An object is left out when it is a wall (type 0), its wall flags hold a fade (left 2, right 4 or both), the rotation of its current art (bits 11 to 13) is 0, 1, 6 or 7, and the roof test 0x439FA0 says yes for its own tile, unshifted. The jump goes to the next object: body, underlays, overlays and shadows are all left out (F2; the list of parts F1). A door or a window has no such test. | Original; ours is the same (`AreaRoofWalls`) |
| R6486-2 | roof test 0x439FA0 | Yes when the roofs are switched on, the 4 × 4 block of the tile has a roof, its fill bit is clear and its fade bit is set. The shape of the piece is not asked. The fade bit is set by the wall check alone, for the block of each wall it holds, so for a faded wall the test means: there is a roof here and the hero is not under it. Inside a house the roof is filled and the walls are see-through (F1). | Original; ours is the same |
| R6486-3 | shadow pass 0x43AEC0 | It has no such test, but no call or reference to it was found: the shadows are drawn by 0x43B390 after the test (F1). | Original |
| R6486-4 | pick 0x43D9F0 | It does not ask for the roof: every wall with a fade flag is clicked through, drawn or not (F1). | Original; ours is the same |

**What the game draws.** `AreaRoofWalls.LeftOut` holds the walls left out now; the canvas draws neither them nor eye candy on them. Both rule modes do the same.

**Installed data** (`WallUnderRoofCensusRealDataTests`; sector files only, a player on every tile the block mask leaves open, reachable or not): 13182 walls have such a rotation, may fade and have a roof over their tile; 11245 of them are left out from at least one tile, and 144178 tiles show it, on 6 maps.

| Map | Walls left out | Tiles |
| --- | --- | --- |
| `arcanum1-024-fixed` | 9805 | 130906 |
| `tulla interior` | 848 | 6799 |
| `tulla interior - battle - earth` | 294 | 2305 |
| `tulla interior - battle - air` | 190 | 2476 |
| `bates mansion lev 2` | 62 | 944 |
| `caladon-mafia underground` | 46 | 748 |

No wall in the sectors with roofs carries an overlay or underlay of its own.
