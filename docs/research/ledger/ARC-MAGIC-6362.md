# An NPC's best-items choice and item spells (ARC-MAGIC-6362)

Source: [#6362](https://github.com/Simarglok/arcanum-steamwoven/issues/6362). It continues [R6351-1](ARC-MAGIC-6351.md), [IT8](spell-runs.md), [IE6 and BTO9](scripts.md). 2026-12-27, no new executable reading: the functions
are those of R6351-1 (F1), which take any critter; the reach is an opt-in census and scenario over the installed data (`QuestScenarioNpcSpellWeaponRealDataTests`).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6362-1 | best items (0x4654F0), best item for a slot (0x465170), item wield (0x464AE0) | The choice never looks at the item's spell fields (R6351-1), for an NPC as for the hero, and passes its winner to the one wield 0x464AE0, whose removal runs the unwear executor before point 25 (0x467CB0) and whose insertion runs the wear executor before point 24 (0x4677B0), the item's holder as the parent. An occupant refused by the insert check goes back worn, so both its executors run. | Original, both modes |
| R6362-2 | reach | Critters of the installed maps wear seventeen such items from the start (6132 three times, 6133 twice, 6134 ten times, 8168 and 8215 once), and any follower can be given one. No weapon's spell has a wear or unwear trigger, so only the weapon in the hand is seen; the wear spell 168 of the armour 8168 starts with the NPC as its parent. | Reached by ordinary play |
