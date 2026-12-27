# [FR-MAGIC-011](FR-MAGIC-011.md), ARC-MAGIC-6351

The hero's automatic weapon choice and the choice of every slot after a monster body ends wield an item with item spells as any other, with its mark and its wear spells, and put a worn one away after its unwear, as the original's 0x465170 through 0x464AE0 ([R6351-1](../../research/ledger/ARC-MAGIC-6351.md); `GameSessionOwner.BestAtLine`; `AreaWorldObjectScriptTests`, `SessionSpellCasterDisarmTests`, the opt-in `QuestScenarioDisarmedHeroRealDataTests`).

## Left

An NPC's or companion's own choice still refuses such an item (#6362).

## Documents

[Item spell triggers](../../world/item-spell-triggers.md)
