# [FR-WORLD-012](../world.md#fr-world-012) — Explicit return to the exit point

Status: Implemented

## Implemented

A return only by its own data record: the Crash Site cave (reverse record 1532), map-mode interiors (for example `crematorium-lev 2` → `lev 1`); with ARC-RENDER-024 also to the main map: the exit from the Crash Site cave leads to the arrival cell (smoke round-trip).

Evidence: the smoke stages `roundtrip` and `take-return`, and `QuestScenarioMapChangeRealDataTests`.

## Left

Reservation: the other returns to the main map run by the same record rule without a stage of their own.

## Documents

[Transitions](../../world/map-transitions.md), [cave](../../rendering/terrain-viewer.md#crash-site-cave-and-return-arc-world-009)
