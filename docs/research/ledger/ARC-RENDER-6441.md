# An effect on what lies in water (ARC-RENDER-6441)

Source: [#6441](https://github.com/Simarglok/arcanum-steamwoven/issues/6441). It continues [R6356-1](ARC-WORLD-6356.md) and [R6434-1](ARC-WORLD-6434.md). Prose and addresses only. It rests on readings of the 1.0.7.4 executable made before; nothing was read anew and no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6441-1 | object draw 0x43B390 | The object's flags are read once per draw pass (0x43B582) and serve the body and all its parts ([R5832-1](ARC-RENDER-5832.md)). The wading flag is written by the tile for every type of object ([R6356-1](ARC-WORLD-6356.md), [R6434-2](ARC-WORLD-6434.md)). So an effect on an item, a junk pile or a summoned scenery in water lies 15 pixels lower with it. The effect gets no see-through rows. | Original (kept) |

**What the game takes.** The session keeps no wading flag for these objects, so the effect asks the drawn body: `AreaWading.OfDrawn` gives the parts the wading of the body `AreaWading.Lying` placed. The hero, the companions and the critters keep their flag, and an object whose body is not drawn keeps the flags of its data. Both rule settings are alike.

**Checked.** The smoke stage `wading` plays an effect on an item on the shore and in the water, pushes the item out while it plays, plays one on a junk pile in the water and casts Fireflash on both tiles; in every frame the parts stand at the anchor of the drawn body.
