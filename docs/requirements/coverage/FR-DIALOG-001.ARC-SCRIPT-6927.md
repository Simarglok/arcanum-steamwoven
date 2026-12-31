# [FR-DIALOG-001](FR-DIALOG-001.md), ARC-SCRIPT-6927

The replies and the player's generated phrases follow the hero's intelligence as it is at each reply list, not as it was when the map opened, and a hero with a dumb background (55, 74, 75) gets those of intelligence 1, in both rule modes ([ledger](../../research/ledger/ARC-SCRIPT-6927.md)). Tests: `DialogPresentPcFactsTests`, `AreaPresentHeroFactsTests`, `HeroStateTests`; opt-in `QuestScenarioPresentIntelligenceRealDataTests`. The status does not change.
