# [FR-COMBAT-002](../combat-magic-tech.md#fr-combat-002) — The participant queue and initiative are explainable

Status: Implemented

## Implemented

A scan square around the PC, the original's scan order, the PC's party last, skips, round merging; checked against the exe.

In the viewer the round runs over all NPCs of the map and the companions in scan order; the turn of an NPC without AI ends at once, as in the original for an NPC without an animation (ARC-COMBAT-020).

Round at load (GR19, ARC-DEV-078): Original rebuilds the order and shows round 1 with the saved actor and its AP, Steamwoven continues the saved round together with the approach counter; the original's load failure without a saved actor is fixed in both modes.

An attack event that puts the hero into combat mode hands the turn of the round it starts to the attacker (ARC-COMBAT-3665; Steamwoven not to an own follower).

A hero entering turn-based combat mode holds the turn of the new round (ARC-COMBAT-3833; Original first gives the head of the order its truncated subturn).

Since MIG13 S5b (ARC-DEV-136) the turn is handed over by the original's round callback: when the target table frees a slot and no significant targets remain on the map, the session asks for a turn-based combat event (after 2 ms; no events are requested while a significant animation plays), and its handler does not check animations and hands the turn to a participant without AP (or spends the remainder of a stuck one);

for an NPC whose turn ended a run, the approach goes on the next frame of the round host, as before.

NPCs act on their turn through the AI host (ARC-WORLD-095).

Evidence: smoke stage `ai-turn-based`, `TurnBasedRulesTests`, `QuestScenarioTurnBasedRealDataTests`.

## Left

None: the original shows no queue either (CH6).

Reservation: objects of one sector take the order of the files.

## Documents

[Turn-based round](../../world/turn-based-round-runtime.md)
