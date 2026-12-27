# Another critter on the tile of an encounter's creature (ARC-WORLD-6361)

2026-12-28: read from the exports of the retail 1.0.7.4 executable (the decompiled C) for
[#6361](https://github.com/Simarglok/arcanum-steamwoven/issues/6361); F1, nothing run. It continues [ARC-WORLD-5778](ARC-WORLD-5778.md).

| ID | Subject (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6361-1 | the test for another critter (0x559260 → 0x4407C0 with mask 0x18000) | After the blocked-tile search the objects on the creature's tile are listed, player characters and NPCs only. Any other object in the list destroys the creature; a dead critter is one of them. | Original, both modes |
| R6361-2 | the list for a sector that is not loaded (0x4407C0 → 0x4D04E0, 0x4E3B30, 0x4E3BA0) | The mask holds no wall, portal, scenery or trap, so a sector that is not loaded is not locked: the list walks the object index of that sector, which holds every mobile object of the open map. It takes the objects whose location is the tile and leaves out held ones (flag 0x1000) and destroyed or switched-off ones (the play mask 0x5E2F88). A loaded sector gives its tile list. | Original, both modes |

**Built:** `AreaEncounterSites` asks the session's residency (the project's object index) for a tile the shown window does not hold; `SessionEncounterSite.Critter` carries the answer to `EncounterSpots`.
Before, only the created critters (on the tile they were made on), the hero and the companions were seen there.
Limit: the Steamwoven search round the marker does not go to a tile with a dead critter of the map, where the original's path gate lets a dead one pass; its creature is then lost. It needs a blocked ring spot and a body on the drawn tile.

**Where a player meets it** (`AreaEncounterCrittersTests`, installed data): of the start map's 1,299 NPCs that are not switched off, two stand on a ring spot of a marker in a sector a journey may cross
and a roll may fire in. One is reached: sector (1545, 656), the second creature of a group west of the marker, which rows of the tables there make. The other, in (268, 822), needs a sixth
creature, and no row of that sector's tables makes so many. A critter the session moved onto a ring spot is met the same way. A count of this
task over the 829 sector files and terrain templates of the map (176,900 objects, not kept as a test) found no critter in them, so the mobile objects are all there is.
