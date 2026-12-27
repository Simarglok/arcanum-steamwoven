# What the game creates in water (ARC-WORLD-6434)

Source: [#6434](https://github.com/Simarglok/arcanum-steamwoven/issues/6434). It continues [R6356-3](ARC-WORLD-6356.md) and [R6282-1](ARC-WORLD-6282.md). Prose and addresses only. Read on 2026-12-28 in the exports of the 1.0.7.4 executable (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6434-1 | pool of blood 0x432D90 | The pool is created by the common creation 0x43CBA0 on the tile of the dying critter; its tail 0x442130 ends in 0x442260, which asks the tile in mode 2 with no test of the type. So a pool on a sinkable tile gets the flag 0x20000. The critter's pixel offsets are written after that by 0x43EAF0 (0x4423E0, mode 0), which asks nothing. | Original (kept) |
| R6434-2 | summon effect 0x450C40, tile trap 0x4BC480 | A summoned scenery (a wall's piece, the strike of Fireflash) and a trap's marker come from the same creation 0x43CBA0 and are asked in the same way. | Original (kept) |
| R6434-3 | object draw 0x43B390 | The drawing is the one of any wading object: 15 pixels lower, a flat one (the pool) at alpha 92, an upright one with its lowest 15 rows so, an additive one (the wall of fire's piece, the script trap markers 26020 to 26027, blit 0x10) only lower. How much of a flat one the original shows is [R6282-5](ARC-WORLD-6282.md). | Original (kept) |

**What the game takes.** The drawing is the only reader of the flag (R6282-6), so the session keeps none: `AreaWading.Lying` gives the pool and the created scenery or eye-candy object the wading of its tile whenever the ground bodies are built. A save needs nothing new. Both rule settings lower it alike; of the flat pool the Original rules show the lowest 15 rows ([R6355-1](ARC-RENDER-6355.md)).

**Checked.** The smoke stage `wading` leaves a pool and creates an upright scenery, a piece of a wall of fire and a trap's marker on the shore and in the water, and compares the anchor and the see-through rows.

**Left.** An effect that plays on something lying in water stays 15 pixels above it ([#6441](https://github.com/Simarglok/arcanum-steamwoven/issues/6441)).
