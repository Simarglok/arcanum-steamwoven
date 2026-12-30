# The name of a thing that no map's data holds (ARC-WORLD-6672)

2026-12-30, F1: the decompiled C read, nothing run. Source: [#6672](https://github.com/Simarglok/arcanum-steamwoven/issues/6672). It continues NR2 of the [social ledger](social.md) (the name function) and [JP1 to JP9](items.md#junk-piles-arc-world-063).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6672-1 | name 0x441B60 (hover 0x57CCF0 → 0x57CD60; identified test 0x464370) | It asks the object for its type and reads fields of that object only. Whether a map file or a create call made it plays no part: a made item, one a script created and one of the starting kit read their prototype's fields as every object does. An item is named by its description, one that is magickal or technological and not identified by its unknown description, a key by its key's name. | Original (`AreaGroundRows`, `AreaHoverIndex.Text`) |
| R6672-2 | name 0x441B60, type 2 | A junk pile has no case of its own: it is a container and shows its description, 3023, which its prototype 3043 holds. The creation in 0x466EF0 writes flags only ([R5837-1](ARC-MAGIC-5837.md)). | Original (hover and loot window) |
| R6672-3 | container window 0x556040, lock test 0x441D40 → 0x441CF0 | The window of a pile has the lock line of every container. The lock test answers 0 for prototype 3043, so it says unlocked (`intgame.mes` 10), and the invulnerable flag leaves the hit points out. | Original (`AreaHoverWindow.JunkPile`) |

Where a player meets it: a detonator or another assembled thing dropped on the ground, an item a script lays down, two things dropped on one tile.
