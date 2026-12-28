# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-AI-6476

The hero does not use, loot or work a target with a wall on the first step toward it: an ordinary click leads him round to a cell without one, or the order ends ([R6350](../../research/ledger/ARC-AI-6350.md#the-hero)). A container, door or window on blocked ground is refused in Original and worked in Steamwoven (`HeroRangeTestRefusesBlockedGround`). Tests: `HeroTalkGoalsTests`, `HeroRangeStepTests` and, on the installed game, `QuestScenarioReachThroughWallRealDataTests` and `ReachThroughWallCensusRealDataTests`. The status does not change.
