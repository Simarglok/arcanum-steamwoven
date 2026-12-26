# [FR-SCENE-016](../scene.md#fr-scene-016) — Window crossing is a separate variant of wall traversal

Status: Partial — in the viewer

## Implemented

Jumping through a window: a step over a window piece is open as `WINDOW_JUMP` if the window's portal allows it; the route pays +50; the jump animation is 1.125 s (ARC-WORLD-021), visible on two interiors.

A walk with the no-walk flag jumps the window as goal 14 on its first step (ARC-COMBAT-5212).

## Left

The hero's jump writes its new cell at the step's commit, not on the action frame (no issue).

An NPC never jumps through a window (no issue).

Reservation: parity is not checked.

## Documents

[Window jump](../../world/gait-runtime.md#window-jump-arc-world-021), [locomotion research](../../research/locomotion-evidence.md)
