# [FR-COMBAT-003](../combat-magic-tech.md#fr-combat-003) — Actions are limited by a visible AP budget

Status: Partial — in the viewer

## Implemented

`max(5, Speed)` AP, action costs, PC overexertion, the NPC fatigue threshold; checked against the exe; a cast target charges 4 AP (ARC-MAGIC-014, CG2).

In the viewer, in a round, the hero's step (walk 2, run 1), attack, pickup, body search, door use, cast, heal and pick-lock charge AP at start; a refusal cancels the action and hands the turn over, overexertion skips the action; `E` ends the hero's turn (ARC-COMBAT-020, checked against the exe).

The AP costs of NPC goals in the executor rules: the start gate, the check and charge of a step (walk 2, run 1), the weapon attack cost, 2 AP for a blocked step, the end of fleeing and the follow check, the deferred cost on the end step (switch EX6) (ARC-WORLD-086, slice I7 AI; checked against the exe);

the costs of NPC action goals: cast 4 at goal start, skill attempt 4 (lock picking without a charge, AG9), item use 4 only when a script stops it or for a non-magical item without charges, throw 2 at the end on any path, 2 for an animation that does not start, starter gates 4 (item, skill, pickup) and 0 (throw) (ARC-WORLD-089, slice I8b; checked against the exe);

the viewer's AI host (ARC-WORLD-102, slice I10) executes these NPC goals in the round; since MIG13 S5b (ARC-DEV-136) the participant stall detector (the same points on two calls in a row — forced spending of the remainder, the original's A11) counts the round callback, not a host check on every frame.

The action points are shown by the lamps with the original's art, the approach cost under the pointer included (ARC-UI-1888), and reading from the inventory window charges its 4 points (ARC-UI-025), by the diagnostic view's Read button too; repair with the skill and assembly are free, as in the original ([the cost of each window action](../../research/ledger/ARC-COMBAT-5764.md), ARC-COMBAT-5764).

## Left

Climbing has no host (no issue; no player action needs it).

## Documents

[Turn-based round](../../world/turn-based-round-runtime.md)
