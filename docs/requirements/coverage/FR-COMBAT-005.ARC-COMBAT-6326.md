# [FR-COMBAT-005](FR-COMBAT-005.md), ARC-COMBAT-6326

With the `auto switch` setting on, the hero whose own critical miss took its weapon (dropped, broken, destroyed, or fallen from a crippled arm) wields the best weapon it still holds, on a critter, an object or a wall, with the hero itself as the hint of the choice, as at the end of the original's damage step 0x4B4390 ([R6326-1 to R6326-3](../../research/ledger/ARC-COMBAT-6326.md)). A projectile's critical miss asks nothing.

Evidence: `AreaHeroWeaponLossTests`, `AreaHeroWornItemsTests`, the opt-in `QuestScenarioOwnMissSwitchRealDataTests`, smoke stage `map`.
