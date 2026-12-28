## ARC-WORLD-6443 — the tile where a summoned creature appeared (2026-12-28)

The tile a summoned or otherwise created creature first stood on is free once it has walked away, joined you or died. Before, the spell Spatial Distortion, a push and things flung in a fight took that tile for occupied.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Summon a creature, note its tile, walk on until it has followed you a few tiles, then cast Spatial Distortion on the noted tile, at most eight steps away. | You stand on that tile. Before, nothing happened. | open |
| 2 | Cast Spatial Distortion on the tile where the creature stands now. | Nothing happens: the tile is occupied. | open |
| 3 | In the wilderness kill a creature of a random encounter and cast Spatial Distortion on its body. | You stand on the body's tile. | open |
