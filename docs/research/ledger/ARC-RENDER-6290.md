# The body of a scaled object (ARC-RENDER-6290)

Source: [#6290](https://github.com/Simarglok/arcanum-steamwoven/issues/6290). It continues [R5832-2](ARC-RENDER-5832.md) and [R6238-1](ARC-RENDER-6238.md). Prose and addresses only. Read on 2026-12-27 in the exports of the 1.0.7.4 executable (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6290-1 | object rectangle 0x43DFD0 (0x43E278) | When the object's scale (field 12) is not 100, the body frame's width, height, hotspot x and y are each multiplied by it (times 0.01, in single precision) and rounded to the nearest whole number, from the middle to the even one: the steps of 0x443620. For a shrunk object each is then shifted right by one. The anchor minus the hotspot follows, and last the wading drop. | Original (kept) |
| R6290-2 | the percent of an eye-candy art's index (table 0x5A548C) and a spell missile | Three places read the table: the object draw 0x43B390 (0x43B8B4) and the object rectangle 0x43DFD0 (0x43E3D3), both only for the overlays of fields 6 and 7, and the part rectangle 0x443620 (0x44366E). The body pass takes the rectangle of the body frame alone and the object's scale. A spell missile's art is its body art (0x4248A0 writes fields 0x18 and 1, no overlay), so its percent has no effect. The issue took 0x43E3D3 for the missile's percent: a misreading. | Original (kept); the viewer still draws the missile at the percent: [#6373](https://github.com/Simarglok/arcanum-steamwoven/issues/6373) |

**What the viewer takes.** `AreaBodyStyleRules.Sized` holds the size and the half; every way `AreaScenePlan` places a body goes through it (`Create`, `PlaceRow`, `Repose`, a portal's and a scenery's other frame, a thrown item on its size arc). Before, the fraction was cut off, so a scaled body was up to one pixel too small.

**Where a player meets it.** 124 of the 497 installed critter prototypes have a scale of their own, from 25 to 125 (`CreatedCritterScaleCensusRealDataTests`). At most one pixel.

**Left.** The size of a spell missile (R6290-2, [#6373](https://github.com/Simarglok/arcanum-steamwoven/issues/6373)): 4 of the 12 installed missiles have a percent, spells 0 and 2 at 50, spells 16 and 122 at 75.
