# [FR-WORLD-014](FR-WORLD-014.md), ARC-AI-6676

Change: a map NPC without a dialog that left the party and joins again outside a dialog has its companion body again in the next frame, in the game and in the quest kit. Both compare the led NPCs with their standing in the party (`AreaLedMapNpcBodies.Signature`), so a leave builds the group again too: one that leaves on its own cell is the AI host's own NPC in the next frame. Verification: `QuestScenarioLedCompanionRealDataTests` (kit), `AreaLedMapNpcBodiesTests` (the shared signature); the game's own call of it has no run of its own.

## Documents

[Quest scenarios](../../workflow/quest-scenarios.md)
