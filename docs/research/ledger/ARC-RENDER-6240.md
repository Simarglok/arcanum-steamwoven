# Overlays of a wading object (ARC-RENDER-6240)

Source: [#6240](https://github.com/Simarglok/arcanum-steamwoven/issues/6240). It continues [R5832-2](ARC-RENDER-5832.md). Prose and addresses only. Read on 2026-12-27 in the exports of the 1.0.7.4 executable (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6240-1 | rectangle builder 0x443620, called by the object draw 0x43B390 for underlays, overlays and shadows with the object's flags | Order: the percent (rounded), the shrunk half of width, height and hotspot, the anchor less the hotspot, and last 15 pixels down when the flags hold 0x20000 (wading) and not 0x40000 (walks on water). The 15 pixels are neither scaled nor halved, and are the same for all three kinds of part. | Original (kept) |
| R6240-2 | hover ring rectangle 0x443880 | The same test and the same 15 pixels, on the ring of the hovered object. | Original (kept) |
| R6240-3 | location notification 0x444270 with the tile test 0x4D71A0 | In the game (the editor writes the old flags back), in every mode but 0, and unless the object has the flag 0x4000000, an object that comes to a sinkable tile gets the flag 0x20000, and one that comes to another tile loses it. | Not built: the flag is the one the map data stores, so the hero and a creature that walks into water do not wade (#6282) |

**What the viewer takes.** `AreaOverlayPartRules.PlacePart` makes the rectangle of one eye-candy part in that order, without Godot; `ViewerEyeCandy` gives it the part at the art's own size, the percent and the object's flags as they are now (`AreaObjectFlags`: the
flags a spell or script wrote over the stored ones). `WadingDrop` is the one place of the 15 pixels, for the hover rings too.

**Where a player meets it.** Stored wading flags of the installed maps read on 2026-12-27: 18 creatures of `caladons sewers`, 82 of `tarant sewers-02`, 9 of `tarant sewers-01`, and some containers, scenery and items there. Every spell effect on one of them stood 15 pixels too high.

**Left.** The percent is truncated, not rounded, and the object's own scale is not read (#6238). The rings ask whether the drawn body wades (the map data's flag), not the flags of the moment (part of #6282).
