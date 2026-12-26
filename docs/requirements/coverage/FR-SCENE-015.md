# [FR-SCENE-015](../scene.md#fr-scene-015) — Entering a building does not require an implicit map transition

Status: Implemented

## Implemented

In map-mode interiors the actor enters rooms through doorways on the same map, the roof hides on entry; a map change happens only by a transition record; main-map buildings stand in its window and are passable by the common step data (ARC-RENDER-024); doors open since ARC-WORLD-051.

Evidence: the smoke stages `indoor-fade`, `door-close` and `npc-roof`.

## Left

Reservation: the first house at Crash Site has no smoke of its own.

## Documents

[Roofs](../../rendering/roofs.md#viewer-arc-render-022), [first house](../../research/first-building-evidence.md)
