# Coins on the hero's doll in the loot window (ARC-UI-6514)

2026-12-28, F1: the decompiled C of the wear test and of the release read for [#6514](https://github.com/Simarglok/arcanum-steamwoven/issues/6514), nothing run. It continues
[R6490-3](ARC-UI-6490.md) and [EQ1](items.md). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6514-1 | release 0x574BF7, wear test 0x464D20, own slot 0x4655D0 | The release asks the wear test of whatever is held; no type is turned away before it. Only armour, a weapon and a generic item that uses the shield place have a slot of their own; coins, ammunition, food, scrolls, keys and papers have none, so every slot refuses them with code 3, line 103 of `mes\item.mes`. The tests before it answer first for them too: a polymorphed hero (9), Magick Allergy with a magickal item (18), a broken item (7). Nothing has moved by then. The steal window goes through the same test. | Original, built (`AreaLootMoves.RefusedOnHeroSlot`, `AreaInventoryHost.HolderItemWearTested`; the hero's own things and the barter window: `AreaHeroWear.RefusedWithoutSlot`, ARC-UI-6543), the same in both rule modes |
