# [FR-PRODUCT-002](FR-PRODUCT-002.md), ARC-GPAD-6594

The rules for the gamepad's target exist without a picture: `PadNear` lists what a pointer could name now within 5 steps of the hero, nearest first, and `PadTarget` chooses the thing he faces, keeps it, steps through the list by hand and drops it. Its numbers are in `PadTargetWeights`.

A thing is listed only when the pointer's own pick would find it on one of the pixels tried (a net of 4 x 4 points, then 12 x 12), so a hidden creature, an unspotted trap and what a roof, a wall or another body covers get no name. A thing of which only a few pixels are free may be missing.

One reading in a release build at the 40 most crowded places of a map, every creature counted as moved: median 0.03 to 0.13 ms on `crash site cave`, `bates mansion lev 1`, `caladon-castle main floor` and `bmc` (up to 94 bodies within reach); the limit is 0.2 ms (`PadNearOriginalTests`, opt-in). The slowest hundredth took 0.11 to 0.79 ms or more, on a Mac shared with other runs, so it is not shown that every single frame keeps the limit. Roofs, followers and the session's flags were not part of it.

## Left

The time with the client's own answers behind the port is measured when it is wired.

The client does not ask them yet: the name, the mark and the button A are [#6595](https://github.com/Simarglok/arcanum-steamwoven/issues/6595).
