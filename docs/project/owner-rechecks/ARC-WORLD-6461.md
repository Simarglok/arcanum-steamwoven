## ARC-WORLD-6461 — things flung onto a body's tile (2026-12-28)

A weapon knocked out of a hand, or dropped by a bad miss, looks for a tile without a creature, dead ones included. Before, it did not see the body of somebody who had walked before dying, so the weapon could land on the body.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Fight next to the bodies of enemies that ran up to you, until somebody's weapon is flung to the ground (a critical miss or a hit on the arm). | The weapon does not lie on a tile with a body, except when it finds no other tile. | open |
| 2 | Cast Spatial Distortion on the tile of such a body, at most eight steps away. | You stand on the body's tile, as before. | open |
