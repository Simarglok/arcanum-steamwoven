# Walking into water (ARC-WORLD-6282)

Source: [#6282](https://github.com/Simarglok/arcanum-steamwoven/issues/6282). It continues [R6240-3](ARC-RENDER-6240.md). Prose and addresses only. Read on 2026-12-27 in the exports of the 1.0.7.4 executable (F1; R6282-3 to R6282-5 read twice); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6282-1 | location notification 0x444270 and its callers | In modes 1 and 2, before the jump point and the tile script: unless the flags hold 0x4000000, the flag 0x20000 becomes what the tile test answers; it is written only when it changes. No test of the object's type, of dead, off or walking on water. Callers: the move 0x43E770 to another tile (steps, pushes, a teleport on the same map), the creation 0x442260, the placement of an item 0x4415C0, the Teleported event 0x43EAC0 (arrival on a map). The offset change 0x4423E0 (the same tile) passes mode 0 and tests nothing. **The load of a map, a sector or a save tests nothing:** the stored flag stays until the object moves. | Original (kept) |
| R6282-2 | tile test 0x4D71A0 with 0x4EBB30 | The letter `s` after the slash of the tile's name in `tilename.mes`. A blend counts by its first material, a facade by its own base tile; a tile that cannot be read is not sinkable. The letter `b` (blocked) is another one: `s` never blocks a step. | Original (kept) |
| R6282-3 | object rectangle 0x43DFD0 | The rectangle of the **body** lies 15 pixels lower too, neither scaled nor halved, when the flags hold 0x20000 and not 0x40000. The pick 0x43D9F0 takes this rectangle. [R5832-2](ARC-RENDER-5832.md) said it has no such drop: a misreading, corrected there. | Original (kept) |
| R6282-4 | object draw 0x43B390, upright body | The lowest 15 rows **as drawn** at alpha 92, then the rest: at half size 15 rows too, not 7. | Original (kept) |
| R6282-5 | object draw 0x43B390, flat body (flag 0x4) | The source start still has the height less 15 added (0x43BE84) and the blitters clip it, so only the art's lowest 15 rows are drawn, at alpha 92, at the top of the lowered rectangle; the ordinary pass is skipped (0x43BF8F). [BL3](world.md) missed the source start. Static reading, not seen running. | Looks like an original slip; not built, #6355 |
| R6282-6 | readers of 0x20000 and 0x40000 | Drawing and rectangles only: 0x43DFD0, 0x43B390, 0x443620, 0x443880, 0x43C690. No reader for the speed of a walk, action points, path costs, footsteps, combat, AI, poison or armour. The stat getter 0x4B0490 asks the tile, not the flag, for background 67. | Nothing else to build |
| R6282-7 | flag 0x40000, spell component 0x454A10 | Water Walking writes and clears it; R6282-1 does not read it, so the wading is right again the moment the spell ends. At that end the critter dies when it stands on a **blocked** tile (0x4D7110); the spell opens no blocked tile, so nobody stands on one. This answers the open point of [OB2](spell-runs.md). | Original; not reached |

**What the game takes.** `AreaWading` looks each frame where the hero, the companions, the NPCs the AI moved and the created critters stand and, for one whose tile changed (or that was placed here), writes the flag into the session's object flags, which a save already
holds. An NPC on the tile its map data gives it keeps the stored flag. `AreaBodyStyleRules.Sink` lowers the body and its see-through rows for the map data's flag and the flag of the moment alike; the hover ring follows the body's anchor.

**Installed data** (`WadingCensusRealDataTests`): sinkable tiles on 11 maps: the main map (120,147, its shores and rivers), `tarant sewers-01` (2,085) and `-02` (14,169), `caladons sewers` (7,935), `cave of the bangellian scourge`, `elven ruins`, `k'na tha`, `qintarra`,
the Panarii temple of Shrouded Hills, `tulla interior` and its battle map of divination. None is blocked by its name. 298 creatures stand in water with no stored flag and begin to wade with their first step. No map object or prototype holds 0x4000000 or 0x40000.

**Left.** Flat bodies (R6282-5, #6355); items that come to lie in water (#6356).
