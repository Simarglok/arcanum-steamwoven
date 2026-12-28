# [FR-MAGIC-011](FR-MAGIC-011.md), ARC-RES-5784

An item with item spells that the hero sells, hands over or puts into a container, worn or while it is the source of a running spell, ends its runs and fires its unwear and drop in the order of the original's removal ([R5784-4](../../research/ledger/ARC-RES-5784.md); `HeroGiveSpellTests`, `SessionItemSpellTests`); a thrown one does too.

A crafted item in an NPC's hands and an item of a companion from another map are known to the cast host, with the companion's place on the shown map (`AreaNpcSessionWearTests`, `AreaNpcItemSpellsTests`).

## Documents

[Item spell triggers](../../world/item-spell-triggers.md)
