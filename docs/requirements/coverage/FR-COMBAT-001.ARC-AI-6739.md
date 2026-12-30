# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-AI-6739

A leaderless NPC that hears a foe behind a wall it cannot get round stays calm in Steamwoven, as it does in the original, so Doc Roberts' first talk opens while a beast stands behind his house. Where it has a clear line or a way to the foe it still answers, which the original never does (`UpsetPartyMatchesMissingLeader`, ledger [R6739-1 to R6739-6](../../research/ledger/ARC-AI-6739.md)). Tests: `AreaAiFoeBehindWallTests`, `HostilityRulesTests`, `QuestScenarioShroudedHillsRealDataTests`. The status does not change.
