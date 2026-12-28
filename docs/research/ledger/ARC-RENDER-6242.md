# The light of an NPC that wore and lost a light item (ARC-RENDER-6242)

Source: [#6242](https://github.com/Simarglok/arcanum-steamwoven/issues/6242). It carries on RM3d ([spell runs](spell-runs.md)) and [R5857-3](ARC-RENDER-5857.md). Read on 2026-12-28 in the decompiled C of the retail 1.0.7.4 executable (F1); no oracle run.

| ID | Function | What it does | Verdict |
| --- | --- | --- | --- |
| R6242-1 | unwield hook 0x467CB0, light recalculation 0x467E80 | The hook calls the recalculation with the item and its holder. An item without light bits returns at once. Otherwise the light bits of what is still worn are collected; with none the holder's four size bits are cleared and the light fields are written with no art and colour 0. Nothing remembers the light the holder had before it put the item on, so an NPC with a light of its own is dark after its first light item. | in the original |

**Reach.** Nine critter prototypes have a light of their own. An NPC of 27337 (Cave of Kriggyrd's Falchion) passes the wear check with the lamps 15090 and 15092; under Dominate Will it follows the hero, who can hand it one and take it back.

**Built in both rule modes.** `SessionInventoryState.NpcWornLight` holds the NPCs the session dressed in an item with light flags; `AreaRestockHost.NpcLight` then answers no light when none is worn. A copy a monster generator makes takes the note with it, as it takes the light fields. Not built: the note for a copy of a generator that wears a light item from its map data ([#6506](https://github.com/Simarglok/arcanum-steamwoven/issues/6506)); none of the 27 installed generators does.

**Older saves.** One of schema 115 or older holds no such note: an NPC that lost its light item before the save, or wears it at the save and loses it after the load, keeps its saved light until the session dresses it in a light item again.
