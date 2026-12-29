# [FR-PRODUCT-002](FR-PRODUCT-002.md), ARC-GPAD-6594

The rules for the gamepad's target exist without a picture: `PadNear` lists what a pointer could name now within 5 steps of the hero, nearest first, and `PadTarget` chooses the thing he faces, keeps it, steps through the list by hand and drops it. Its numbers are in `PadTargetWeights`.

A thing is listed only when the pointer's own pick would find it on one of the pixels tried (a net of 4 x 4 points, then 12 x 12), so a hidden creature, an unspotted trap and what a roof, a wall or another body covers get no name. A thing of which only a few pixels are free may be missing.

## Left

The client does not ask them yet: the name, the mark and the button A are [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595).
