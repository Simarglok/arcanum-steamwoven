# The hero's best-items choice and item spells (ARC-MAGIC-6351)

Source: [#6351](https://github.com/Simarglok/arcanum-steamwoven/issues/6351). It continues [WB1 to WB6](character.md), [IT8](spell-runs.md) and [R5765-1](ARC-MAGIC-5765.md).
2026-12-27, F1: the decompiled C of 0x4B83E0, 0x465170, 0x4654F0, 0x464AE0, 0x464C50 and 0x464C80, read by the implementer; nothing run. The executors inside the wield 0x4677B0 and the unwield 0x467CB0 are taken from IT8.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6351-1 | best item for a slot (0x465170), item wield (0x464AE0) | The choice reads the wear check, the ammunition and the score; it never looks at the item's spell fields. It passes the winner to 0x464AE0, the same wield the player's own wear calls, whose insertion 0x466640 runs the wear executor inside 0x4677B0; what leaves the slot goes through the removal 0x466E00 and the unwear executor inside 0x467CB0. The choice itself charges nothing and refuses nothing for the spells (the goal of a wear or unwear run asks for its own action points in a turn-based round, IT10): a cursed item or one with a wear spell is wielded as any other. | Original, both modes |
| R6351-2 | reach | Seven installed weapons carry item spells and five stand on the maps, on the ground or carried; none has a wear or unwear spell, so what is seen is the weapon in the hand. The installed Disarm at a hero with such a weapon left in the pack reaches the choice (`QuestScenarioDisarmedHeroRealDataTests`). The four installed items with wear spells are armour, which only the choice of every slot takes (after a monster body ends). | Reached by ordinary play |
