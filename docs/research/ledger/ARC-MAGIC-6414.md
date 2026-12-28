# The item spells of an item the hero takes from an NPC (ARC-MAGIC-6414)

Source: [#6414](https://github.com/Simarglok/arcanum-steamwoven/issues/6414). It continues [IU9, IT8](spell-runs.md) and [PI2, NT3](items.md). Read on 2026-12-28 in the exports of the retail 1.0.7.4 `Arcanum.exe` (F1).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6414-1 | transfer (0x461CA0), removal (0x466E00, 0x467860), unwield (0x467CB0), run end (0x457450), unwear (0x4CBFC0), drop (0x4CC130) | The transfer tests neither who gives nor who takes. After the transfer script, the remove check and the insert check it removes the item from its holder: the runs the item is the source of end, the item leaves the list, a worn one (locations 1000 to 1008) runs its unwear with the holder and then point 25, then the drop with the holder and point 28; only then is it inserted. A refused transfer reaches none of it. The purchase off the doll (0x578EA0), the theft, the loot and the dialog's `IN` all come here. | Original, both modes |
