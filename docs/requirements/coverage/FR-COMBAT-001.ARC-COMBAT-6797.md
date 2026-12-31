# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-COMBAT-6797

In real time a bow, pistol or rifle of the hero, a companion or an NPC fires on within one swing: every four frame pauses another shot with its own reach test, hit step, ammunition and turn to where the target stands now, until the ammunition ends, the target dies or the attack is not possible ([R6797](../../research/ledger/ARC-COMBAT-6797.md)). In a round one swing is one shot. Tests: `RealTimeCombatRulesTests`, `ExecutorRulesTests`, `AreaAiHostFiresOnTests`, `QuestScenarioHeroShotRealDataTests`; the smoke stage `ranged`.
