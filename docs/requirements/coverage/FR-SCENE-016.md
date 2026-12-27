# [FR-SCENE-016](../scene.md#fr-scene-016) — Window crossing is a separate variant of wall traversal

Status: Partial — in the viewer

## Implemented

Jumping through a window: a step over a window piece is open as `WINDOW_JUMP` if the window's portal allows it; the route pays +50; the jump animation is 1.125 s (ARC-WORLD-021), visible on two interiors.

A walk with the no-walk flag jumps the window as goal 14 on its first step (ARC-COMBAT-5212).

Only a body whose art jumps takes a window: people and one monster species, no unique NPC, no animal, for NPCs, companions and a hero in another body. An NPC and a companion jump with their own clip, and every jump changes its tile 125 ms after its start ([R5777](../../research/ledger/ARC-AI-5777.md)).

## Left

What a jump costs in a round, its landing on a trap and the end of the walk behind the window ([#6352](https://github.com/Simarglok/arcanum-steamwoven/issues/6352)).

Reservation: parity is not checked.

## Documents

[Window jump](../../world/gait-runtime.md#window-jump-arc-world-021), [locomotion research](../../research/locomotion-evidence.md)
