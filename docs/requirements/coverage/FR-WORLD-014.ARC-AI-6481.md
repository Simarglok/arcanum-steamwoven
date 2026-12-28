# [FR-WORLD-014](FR-WORLD-014.md), ARC-AI-6481

A created follower that the session destroyed does not come back as an NPC of the kept AI host, in the game and in the quest kit (`AreaAiHost.Regroup`, `AreaCreatedCrittersTests`).

Verification: in the headless quest kit a critter made by a script that joins the party outside a dialog has its body in the companion group in that frame, as in the viewer, so it runs its AI pass and follows the hero (`QuestScenarioCreatedCompanionRealDataTests`).

## Documents

[Quest scenarios](../../workflow/quest-scenarios.md)
