# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-AI-6448

A hero whose Shift order ended behind a jumped window acts on a target in reach also when a thing or a critter is between them, or the tile between is blocked terrain, and not when a wall is between, on the neighbouring tile too, or the target's own tile is blocked terrain ([R6350](../../research/ledger/ARC-AI-6350.md#the-hero)). Under Steamwoven a door he cannot open counts as a wall, unless it is the target. Tests: `HeroRangeStepTests` and, on the installed game, `QuestScenarioShiftWindowRealDataTests`. The status does not change.
