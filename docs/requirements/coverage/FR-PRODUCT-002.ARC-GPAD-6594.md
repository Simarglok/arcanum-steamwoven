# [FR-PRODUCT-002](FR-PRODUCT-002.md), ARC-GPAD-6594

The rules for the gamepad's target exist without a picture: `PadNear` lists what a pointer could name now within 5 steps of the hero, nearest first, and `PadTarget` chooses the thing he faces, keeps it, steps through the list by hand and drops it. Its numbers are in `PadTargetWeights`.

A thing is listed only when the pointer's own pick would find it on one of the pixels tried (a net of 4 x 4 points, then 12 x 12), so a hidden creature, an unspotted trap and what a roof, a wall or another body covers get no name. A thing of which only a few pixels are free may be missing.

One reading in a release build, alone on the Mac (`--kind solo`), at the 40 most crowded places of a map with every creature counted as moved: median 0.01 to 0.07 ms, 99 % within 0.03 to 0.20 ms, the slowest 0.29 ms, on `crash site cave`, `bates mansion lev 1`, `caladon-castle main floor` and `bmc` (up to 94 bodies within reach); the limit is 0.2 ms (`PadNearOriginalTests`, opt-in). Roofs, followers and the session's flags were not part of it.

The client asks them since [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595), which also measured the time with its own answers behind the port ([there](FR-PRODUCT-002.ARC-GPAD-6595.md)).
