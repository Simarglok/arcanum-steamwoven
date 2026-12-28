# [FR-MAGIC-011](FR-MAGIC-011.md), ARC-MAGIC-6488

In the session, the hero's item with item spells that an NPC in a dialog asks for and cannot take ends its runs and fires its unwear and drop before it is destroyed or laid at the NPC's feet, in the order of the original's removal ([R6488-1](../../research/ledger/ARC-MAGIC-6488.md); `HeroGiveSpellTests`). The game does not reach it until [#6504](https://github.com/Simarglok/arcanum-steamwoven/issues/6504): its dialogs hand over with a check that accepts every item.

## Documents

[Item spell triggers](../../world/item-spell-triggers.md)
