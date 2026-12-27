# What lies in water or flies over it (ARC-WORLD-6356)

Source: [#6356](https://github.com/Simarglok/arcanum-steamwoven/issues/6356). It continues [R6282-1](ARC-WORLD-6282.md). Prose and addresses only. Read on 2026-12-27 in the exports of the 1.0.7.4 executable (F1); no oracle run.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6356-1 | placement 0x4415C0 and its callers | Every item laid on the ground comes here (a drop 0x466E50, the emptying of a container or a body 0x463730, a throw 0x4B3C00, which lays the item off on the thrower's tile) and is asked in mode 2: no test of the type. A thrown item is moved to the tile where it comes down by 0x43E770 and asked there; so are an item a spell pushes (0x42FA50), one pulled to the hero (0x4445A0) and one a script teleports (0x4D39A0). An item of the map's data that never moved keeps its stored flag. | Original (kept) |
| R6356-2 | object flag 0x4 of the item prototypes | All 798 item prototypes (types 5 to 14) are flat, so an item in water takes the flat path of the object draw 0x43B390: 15 pixels lower, all of it at alpha 92. How much of it the original shows is [R6282-5](ARC-WORLD-6282.md). | Original (kept) |
| R6356-3 | junk pile 0x466EF0, creation 0x442260 | The pile is an object of its own, created on the tile and asked there (mode 2). Its prototype is **upright** and the creation adds only 0x2000: its lowest 15 rows are see-through. The game drew it flat before; the piles the interiors' data place carry the flag themselves. | Original (kept) |
| R6356-4 | projectile: creation 0x4B24F0, flight 0x42F6A0 | A projectile (prototype file 5048, flags 0x430: neither flat nor 0x4000000 nor 0x40000) is asked at its creation and at each tile it enters. Over water it flies 15 pixels lower, its lowest 15 rows see-through, and jumps up again behind it; an offset change on the same tile asks nothing. A spell missile is one too. | Doubtful behaviour: switch `ProjectileWades` ([rule modes](../../world/rule-modes.md)) |

**What the game takes.** Nothing but the drawing reads an item's flag (R6282-6), so the session keeps none: `AreaWading.Lying` gives the body of an item that left the tile of its data, of one laid down there again, of a made or
created item and of a junk pile the wading of its tile whenever the ground bodies are built. The pick reads the drawn body. Under the Original rules a projectile and a spell missile get the same; in Steamwoven what flies does not wade.

**Left.** A map item pushed off its data's tile and pushed back onto it keeps the flag of its data, for the session holds no trace of the way. Pools of blood and scenery created in play are created in mode 2 too and stay dry ([#6434](https://github.com/Simarglok/arcanum-steamwoven/issues/6434)).
