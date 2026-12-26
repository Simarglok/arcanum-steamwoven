# [FR-RUNTIME-003](../world-travel-runtime.md#fr-runtime-003) — An action frame triggers a game event once

Status: Partial — in the viewer

## Implemented

The attack strike exactly once on the action frame (ARC-COMBAT-004/005).

With MIG13 NPC goal steps go the same way (`ExecutorActionGoals`: attack, throw, spell wait for the action frame, `ActionFrameMs`; NPC arrow release and grenade — ARC-DEV-282, ARC-DEV-258) and the hero's cast (`HeroCastActionFrame`, S12c, ARC-DEV-183).

## Left

A skill, a pickup and a window jump act at a node of their goal, not at the frame of an animation, because the animation is not played (no issue, FR-CHAR-019).

## Documents

[Real time](../../world/real-time-combat-runtime.md), [hero attack](../../world/hero-attack-runtime.md)
