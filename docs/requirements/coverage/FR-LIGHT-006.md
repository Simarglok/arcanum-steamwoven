# [FR-LIGHT-006](../lighting-time.md#fr-light-006) — Indoor/outdoor color on the matching surfaces

Status: Implemented

## Implemented

The channel by ART type and the tile/facade bit, the object color by tile class and light for bodies and the actor (the actor's tile is the step-commit cell, as in the original, ARC-DEV-203), the wall gradient, doors and windows lit from the visible side of their edge (ARC-RENDER-6385), a 40×20 grid for terrain.

Evidence: the smoke stages `critter-light` and `worn-light`.

## Left

Reservation: the object colour rule is a source reading (F0) and the look of lit roofs is not compared with the original's.

## Documents

[Lighting](../../rendering/area-lighting.md), [cave light](../../rendering/area-lighting.md#cave-ambient-and-stationary-sector-lights-arc-render-012)
