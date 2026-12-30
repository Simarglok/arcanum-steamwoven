# [FR-WORLD-014](FR-WORLD-014.md), ARC-AI-6675

Change: in the quest kit a companion that dies is out of the companion group in the next frame and lies on the cell it died on, and one that is raised on the shown map is in the group again in the next frame, as in the game; also a companion of another map, and while a dialog is open. The game and the kit ask one function (`AreaCompanionBodies.DeathsChanged`); the game's behaviour is unchanged. The original: [CW11, CW12](../../research/ledger/scripts.md), [R6497-1, R6497-2](../../research/ledger/ARC-COMBAT-6497.md). Verification: `QuestScenarioLedCompanionRealDataTests`, `QuestScenarioFallenCompanionRealDataTests` (kit), `RaisedHomeCompanion6497Tests` (the shared function), native stage `follow-town` (the game).

## Documents

[Quest scenarios](../../workflow/quest-scenarios.md)
