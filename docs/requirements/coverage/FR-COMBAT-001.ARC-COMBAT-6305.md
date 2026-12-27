# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-COMBAT-6305

Under Steamwoven a Shift click in a turn-based round stops a far walk (the route follower's: the hero's own, an attack's, a use's) at the centre of the tile under way, as it stops a near one; the turn and the action points left stay ([GT148](../../architecture/goal-table.md), [R6263](../../research/ledger/ARC-COMBAT-6263.md)). Original has no far walks. Tests: `HeroWalkGoalsTests`, `AreaHeroRunsHostTests` and, on the installed game, `QuestScenarioTurnBasedRealDataTests`. The status does not change.
