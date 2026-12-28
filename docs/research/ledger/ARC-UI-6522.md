# Where a sold item lies in the barter window (ARC-UI-6522)

2026-12-28, F1: the decompiled C of the release, the sale and the transfer read again for [#6522](https://github.com/Simarglok/arcanum-steamwoven/issues/6522), nothing run. It continues
[R6489-1, R6489-2, R6489-4](ARC-UI-6489.md) and [BT5](items.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6522-1 | release 0x573850, sale 0x575360, transfer 0x461810 and 0x461CA0, fit test 0x466390 | The release is the one of the loot window: the place is the cell under the cursor minus the grab's offset, and one before the grid puts the item back. The sale hands that place on unchanged with the shown object, the merchant or the container that stands for it. The item lies there when it fits, else on the first free place. Coins, ammunition and a right release know no place. | Original, built (`AreaBarter.Sell`, `GameSessionOwner.BarterSell`, `AreaBarterArtLayout.Release`) |
