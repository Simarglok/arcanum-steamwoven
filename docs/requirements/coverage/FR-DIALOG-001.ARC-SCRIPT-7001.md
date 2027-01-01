# [FR-DIALOG-001](FR-DIALOG-001.md), ARC-SCRIPT-7001

In Steamwoven the master in Tulla who set a test gives its medallion again to a hero who lost it; in Original it stays lost ([R6942-7](../../research/ledger/ARC-SCRIPT-6942.md), [DF14](../../formats/data-fixes.md#fixes), `LostTestMedallionStaysLost`). Tests: `DataFixTests`, `LostItemGivenAgainTests`, `OwnPrototypesTests`; opt-in `DataFixRealDataTests`, `QuestScenarioTullaMasteryRealDataTests`. The status does not change.
