# Sectors without a file on every map, and the light of a door (ARC-RENDER-3179, ARC-RENDER-3180)

Read on 2026-12-27 by these tasks (one reader for R3179-1 to R3179-3, a second look at R3179-4; F1, no oracle run) in the decompiled C of the retail 1.0.7.4
executable, over [SS5 and OLS1 to OLS3](world.md) and the
[generated wilderness evidence](../generated-wilderness-evidence.md). R3179-4 is confirmed against pictures the original's makers rendered: the town-map tiles of Dernholm.

| ID | Function | What it does | Verdict |
| --- | --- | --- | --- |
| R3179-1 | sector load 0x4D1A30, sector lock 0x4D0540, template path 0x4E84C0, terrain word 0x4E87F0 | A sector without a file is made from the template its map's terrain grid names. Neither function looks at the map's number, kind or size: an interior gets its surroundings the same way as the main map. The generated sector keeps the template's tiles, roofs, blocks, script, sound, objects and lights; its light scheme word is 0 (the map default). | In the original, both rule modes |
| R3179-2 | sector lock 0x4D0540, map open 0x40F4E0, tile draw 0x4D6950, object draw 0x43B390 | The bound is the map's size in tiles divided by 64, not the terrain grid. Outside it the lock is refused, nothing is generated and both draws pass the sector by. | In the original |
| R3179-3 | scheme default 0x4A7DA0, map info 0x4115D0, scheme apply 0x4A7DD0 and 0x4A7EB0, sector entry 0x4F2330 | One pair of ambient colours holds for the whole screen: the scheme of the sector the PC stands in, or the map default for 0. No light of the PC's own, no minimum and no night sight is added to it. Only a worn light and spells add light. | In the original |
| R3179-4 | object colour 0x4DC210, branch of object type 1 (portal); neighbour tile 0x4B8FF0; sampler 0x4D89E0 | A door or window does not take its own pixel offsets. Its rotation is made odd (an even one goes up by one). Rotations 1 and 7 are lit by the portal's own tile, rotation 3 by the neighbour one y further and rotation 5 by the neighbour one x further. The point the lights are sampled at is that tile's centre moved 10 pixels up and 20 pixels right (rotations 1 and 5) or left (3 and 7). | In the original, both rule modes; ours lit a portal like any other object until ARC-RENDER-3180 |

What R3179-4 changes to the eye: a door in the outer wall of a house that stands on the house's indoor floor (rotations 3 and 5) is lit by the street in front of it. With the
tile under it, it took the dark indoor ambient and was drawn nearly black by day (Dernholm).

Installed data (a count over every map with at most 256 sector files, 2026-12-27): of the 80 such maps 55 have a neighbour of an own sector that is generated (water on
51 of them, forest on K'na Tha, T'sen-Ang and Drog's cave, mountains round the Wheel Clan). None of these neighbours is a fill. All 80 load strictly with their
neighbours; the largest (K'na Tha) then holds 166 sectors.
