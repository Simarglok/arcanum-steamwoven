# Flat bodies in water (ARC-RENDER-6355)

Source: [#6355](https://github.com/Simarglok/arcanum-steamwoven/issues/6355). It confirms [R6282-5](ARC-WORLD-6282.md). Prose and addresses only. Read on 2026-12-27 in the exports of the 1.0.7.4 executable (F1), a second time by a fresh reader; no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6355-1 | object draw 0x43B390, wading pass | For an upright body the destination becomes the lowest 15 rows; for a flat one (0x4) it stays the whole lowered rectangle (0x43BDAB). The source start gets the height less 15 in both cases (0x43BE84). A flat body has no ordinary pass (0x43BF8F). | Doubtful behaviour: switch `FlatWadingShowsLowestRowsOnly` ([rule modes](../../world/rule-modes.md)) |
| R6355-2 | blitters 0x505EB0 and 0x521000 | They clip the source to the picture and shorten the destination by the same share; they do not stretch and do not refuse. So row d of the rectangle shows the picture's row d + height - 15, and what lies outside the picture is not drawn. A body lower than 15 rows loses as many of its lowest rows as it has fewer (8 rows: one is drawn, 7: none). | Original |
| R6355-3 | the same, scaled and shrunk bodies | The 15 is taken in rows as drawn, before the source is divided by the scale (0x43BEA4) and doubled for a shrunk body (0x43BF2A), each rounded to the nearest. So 15 rows are drawn at every size, from about 15 / scale rows of the picture. | Original; ours takes the picture's rows by the ratio of the two heights: up to one row apart |
| R6355-4 | blend of the pass (0x43BE10) | The alpha modes give way to the constant alpha 92; additive, multiply, the colour modes and the mirror bits stay. An additive or multiply body is cut too, with its own blend. | Original |
| R6355-5 | writers of the flat flag (setter 0x4430B0) | The last step of the dying goal (0x42FF40) and the kill at once (0x45D900) give 0x404 to a critter with no hit points left; healing the dead (0x4B58C0) takes it back; blood pools are made with it; map and prototype data store it. **No writer for a knocked-out, sleeping or falling critter:** those are upright. Flat bodies are sorted under all upright ones. | Original |
| R6355-6 | parts beside the body | The eye candy of a flat body in water is lowered and drawn whole. The hover highlight (0x43C690) has no such cut: it covers the whole body. A flat object has no shadow. | Original |

**What the game draws.** `AreaFlatWading.LowestRows` cuts the drawn command under the Original rules only; highlight, hover ring and pick keep the whole body. A dead NPC or companion lies flat from the end of its dying on (`ViewerFallenBodies`): on dry
ground too everybody upright is drawn over it, and in water all of it is see-through, not only its lowest 15 rows.

**Installed data** (`WadingCensusRealDataTests`): 15 things lie flat in water, 13 on the main map and two in `tarant sewers-01`: weapons, ammunition, armour and one pile of money. No scenery is flat there, in `k'na tha` neither: its 284 wading pieces are upright.

**Left.** The hero's own corpse is drawn upright ([#6430](https://github.com/Simarglok/arcanum-steamwoven/issues/6430)).
