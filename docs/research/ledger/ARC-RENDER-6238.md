# Eye candy of a scaled object (ARC-RENDER-6238)

Source: [#6238](https://github.com/Simarglok/arcanum-steamwoven/issues/6238). It continues [EC12](spell-runs.md) and [R5832-2](ARC-RENDER-5832.md). Prose and addresses only. Read on 2026-12-27 in the exports of the 1.0.7.4 executable (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6238-1 | object draw 0x43B390 (0x43B64F, 0x43B816) with the rectangle builder 0x443620 (0x44366E to 0x44371C) | The object's scale (field 12) is read once per object. For a foreground or background part it is multiplied by the percent of the art id's index and divided by 100, the fraction dropped; an underlay is given 100 in its place (0x43B6A1). When the result is not 100, the frame's width, height, hotspot x and y are each multiplied by it (times 0.01, in single precision) and rounded to the nearest whole number, from the middle to the even one. The shrunk half follows, then the anchor and the wading drop. | Original (kept) |
| R6238-2 | writers of field 12 | Two functions: the creation default (0x409000 writes 100) and the setter 0x43EEB0, whose one caller is the tile crossing of a thrown item (0x4B2870, PF11). Found by a search for the constant field number, so a write through a generic field setter is not excluded. | Original (kept) |

**What the viewer takes.** `AreaOverlayPartRules.PlacePart` takes the object's scale (`AreaScenePlan.ScaleOf`, the row's value) beside the art's percent; `Percent` and `Scaled` hold the two roundings.

**Where a player meets it.** 124 of the 497 installed critter prototypes have a scale of their own, from 25 to 125 (`CreatedCritterScaleCensusRealDataTests`).
