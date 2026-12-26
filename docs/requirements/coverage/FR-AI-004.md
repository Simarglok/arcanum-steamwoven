# [FR-AI-004](../story-social-ai.md#fr-ai-004) — Creature generators and repopulation

Status: Implemented

## Implemented

The generator branch in the AI event (ARC-RES-054), the generator in the SCR dispatcher port; the AI tick asks the host spawner and sets the next tick at its time, on a refusal it destroys the creature in the way (ARC-WORLD-084, slice I6).

Generators make and count their creatures, their copies carry the generator's items (ARC-WORLD-1157, -1652, -1707), script action 110 and condition 46 are admitted (ARC-SCRIPT-2347, -2378), bodies decay after a game day (ARC-WORLD-1158), and journeys and rest roll encounters (ARC-WORLD-1159).

Evidence: `GeneratorRulesTests`, `GeneratorStateTests`, `BodyDecayStateTests`, smoke stages `encounters` and `created-critter`.

## Left

None that a player notices: a copy takes the prototype's other fields, not the generator object's own (no issue).

## Documents

[Core of the AI loop](../../research/npc-ai-core-loop.md), [dispatcher](../../scripting/scr-dispatcher-runtime.md)
