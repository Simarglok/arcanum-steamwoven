# The resistances of the character sheet (ARC-UI-6865)

2026-12-31. No new reading: the original side is in the rows below, each read in the retail executable and 0x43D6D0 by two readers. Source: [#6865](https://github.com/Simarglok/arcanum-steamwoven/issues/6865), from the function audit V2.
Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6865-1 | sheet 0x55B1B0, resistance 0x43D6D0, identified test 0x464370, monstrous test 0x45F730 ([CS6](character.md), [CHW24](character.md), [EQ8](items.md), [RE1](magic.md), [IW42](ui-audio.md), [VC35](combat.md)) | The sheet prints the display form for the critter it shows, a PC or any NPC: the stored value, the adjustment of every worn armour and its scaled magic adjustment, the latter not for a magickal item that is not identified; the poison bonus of the constitution; the effects; then 0 to 95, but no limit for an NPC with one of the critter flags 0x2000800C. | Original, built in both rule modes: `SessionCritterCombat.DisplayResistances` and `QueryHeroDisplayResistances`, which the sheet and the doll's armour rating both read. Before, the sheet left out an NPC's armour, cut a monstrous NPC's lines to 0 to 95 and showed the magic of the hero's unidentified armour |

Limits: an NPC whose worn items the combat refuses (two in one slot, an item without values) shows its lines without its armour. A monstrous NPC's sum is bounded by 1000 either way (VC35); no installed value reaches it.
