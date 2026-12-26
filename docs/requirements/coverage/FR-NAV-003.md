# [FR-NAV-003](../world-travel-runtime.md#fr-nav-003) — Physically passing through a door or window is not a map transition

Status: Implemented

## Implemented

Passing through a doorway and jumping through a window stay on the same map; a map changes only by a transition record.

Doors open for the hero and for NPCs on their way by the goals 11 and 12 (ARC-WORLD-051, ARC-DEV-176, -209), and a free NPC's and a companion's walk goes through closed doors (ARC-AI-4169).

Evidence: the smoke stage `door-close` and `QuestScenarioNpcDoorRealDataTests`.

## Left

Reservation: parity of the motion is not checked.

## Documents

[Window jump](../../world/gait-runtime.md#window-jump-arc-world-021), [transitions](../../world/map-transitions.md)
