# Sectors without a file on every map (ARC-RENDER-3179)

Read on 2026-12-27 by these tasks (one reader; F1, no oracle run) in the decompiled C of the retail 1.0.7.4
executable, over [SS5 and OLS1 to OLS3](world.md) and the
[generated wilderness evidence](../generated-wilderness-evidence.md).

| ID | Function | What it does | Verdict |
| --- | --- | --- | --- |
| R3179-1 | sector load 0x4D1A30, sector lock 0x4D0540, template path 0x4E84C0, terrain word 0x4E87F0 | A sector without a file is made from the template its map's terrain grid names. Neither function looks at the map's number, kind or size: an interior gets its surroundings the same way as the main map. The generated sector keeps the template's tiles, roofs, blocks, script, sound, objects and lights; its light scheme word is 0 (the map default). | In the original, both rule modes |
| R3179-2 | sector lock 0x4D0540, map open 0x40F4E0, tile draw 0x4D6950, object draw 0x43B390 | The bound is the map's size in tiles divided by 64, not the terrain grid. Outside it the lock is refused, nothing is generated and both draws pass the sector by. | In the original |
| R3179-3 | scheme default 0x4A7DA0, map info 0x4115D0, scheme apply 0x4A7DD0 and 0x4A7EB0, sector entry 0x4F2330 | One pair of ambient colours holds for the whole screen: the scheme of the sector the PC stands in, or the map default for 0. No light of the PC's own, no minimum and no night sight is added to it. Only a worn light and spells add light. | In the original |

The light of a door (0x4DC210, portal branch) is in [ledger R6385-1](ARC-RENDER-6385.md): this group read it too, with the same result, and the town-map tiles of Dernholm, which the original's makers
rendered, confirm it.

Installed data (a count over every map with at most 256 sector files, 2026-12-27): of the 80 such maps 55 have a neighbour of an own sector that is generated (water on
51 of them, forest on K'na Tha, T'sen-Ang and Drog's cave, mountains round the Wheel Clan). None of these neighbours is a fill. All 80 load strictly with their
neighbours; the largest (K'na Tha) then holds 166 sectors.
