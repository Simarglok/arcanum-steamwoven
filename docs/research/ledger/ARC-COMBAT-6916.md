# The raise takes the first pool of blood of the tile, the map's own too (ARC-COMBAT-6916)

Source: [BP10](combat.md#pool-of-blood-arc-render-041), read again on 2026-12-31 in the decompiled exports of the 1.0.7.4 executable (0x4B5E90, 0x4407C0, 0x504300, 0x502710, 0x43CCA0) by the session that built it (F1). Both rule modes, no switch, no save schema change.

| ID | Subject | Finding | Verdict |
| --- | --- | --- | --- |
| R6916-1 | which pool | The raise lists the scenery of the target's exact tile (0x4407C0 with the scenery bit; what is off or destroyed is not in the list) and destroys the first whose art is scenery kind 15 number 0. One only, whoever left it; nothing under the raised one means nothing happens. The art is the one it has now, a script's change included; its frame and the prototype are not read. | Original (built) |
| R6916-2 | the order | The tile's list has flat objects in the order they came ([SO2](world.md), [R6271-2](ARC-INPUT-6271.md)). So the map's own pool goes before one the session left, and of those the older one first. | Original (built) |
| R6916-3 | how it goes | By the object destroy 0x43CCA0, whose first step is the pool's destroy script. Ours destroys a pool of the map as a script destroys a scenery (`AreaUseScriptHost.DestroyFirstMapPool`): the object condition of the save, so it stays away after a load. A pool its script keeps still was the one taken. | Original (built) |
| R6916-4 | installed data | Each of the eight bodies of the Black Mountain Clan mines that can be raised lies on exactly one such scenery. | Data |

Before, the raise knew only the pools of the session and by their critter, so the map's blood stayed under the standing NPC, and so did another critter's pool.

`RaisedPools` (session) chooses, `AreaUseScriptHostRaisedPools` finds the tile and the map's pool. `RaisedPools6916Tests` holds the rules, `QuestScenarioRaisedBodyOfTheMapRealDataTests` the mines, the smoke stage `raised-body` the picture.

**Limits.** After a sector was loaded again the original has its flat objects in about the reverse order ([R6244-1](ARC-MAGIC-6244.md)); ours keeps the order of coming, which shows only on a tile with two pools. Without a shown map or a known tile (no play reaches it) the pool of the raised one's latest death goes. A dying goal that ends after the raise still leaves its pool (BP11).
