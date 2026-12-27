# The place and facing of an encounter's creatures (ARC-WORLD-5778)

2026-12-27: read from the exports of the retail 1.0.7.4 executable (the decompiled C) by one Opus reader for
[#5778](https://github.com/Simarglok/arcanum-steamwoven/issues/5778); F1, nothing run. It continues PO18 ([random encounters](npc-ai.md#random-encounters-built-arc-world-1159)).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R5778-1 | facing of a made creature (0x559260 → 0x4B8D50, 0x502930, 0x43EB30) | A creature that is not destroyed gets its art turned to the rotation from the tile it ended on toward the location the roll was made with (the globals 0x64C760 and 0x64C764, written by 0x558DE0): the hero's tile, or the marker during a journey. | Original, both modes |
| R5778-2 | the blocked tile and its search (0x559260 → 0x4D7110, 0x4F4E40, 0x40DA50) | The spot and the tile found by the search are tested with 0x4D7110 and flag 0. The search always starts at the hero object's tile (0x40DA50). During a journey the hero object still stands where the party left, as the marker's location is computed from the map position (0x566CC0), so a blocked creature is put there, far from the encounter. The search's walk ends on the first tile without a critter, the creatures this roll made included. | Original keeps it; doubtful behaviour, Steamwoven searches round the marker (`EncounterSearchStartsAtHero`) |
| R5778-3 | the tile test off the screen (0x4D7110 → 0x4BB410, 0x4D70B0 → 0x4D0540) | The test locks the sector of whatever tile it is asked for, so there is no window: the block mask, then a facade's walkability bit or the tile name's blocking flag. A sector that cannot be locked answers not blocked. | Original, both modes |

**Built:** `EncounterSpots` (session), `SectorTileBlocks` (data), `AreaStartMapTiles` and `AreaOpenGroundMap` (world).
Before, the creatures kept their prototype's facing, a tile outside the shown window counted as free, and the search did not walk past the creatures of the same roll.

**Where a player meets it:** the facing at every random encounter. The far tiles: a journey's roll with its marker in one of 17 authored sectors, of the 1,569,032 a
journey may cross and a roll may fire in (46 with the town-map sectors, where no roll fires); none of the terrain templates has a blocked ring spot at its middle. A walking hero
meets it only when the window has not followed: it moves long before the ring reaches its edge.

Not built: the test for another critter (0x4407C0) sees the critters of the map's data only inside the shown window ([#6361](https://github.com/Simarglok/arcanum-steamwoven/issues/6361)).
