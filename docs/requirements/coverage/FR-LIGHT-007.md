# [FR-LIGHT-007](../lighting-time.md#fr-light-007) — Map-default and per-sector scheme selection

Status: Implemented

## Implemented

The map default from mapinfo, the sector's scheme word (0 → map default), the active sector by the actor's cell at the same hour; on a map change the scheme is rebound to the shared clock; windows of the main map are lit in the viewer since ARC-RENDER-024 (window light ARC-DATA-035).

Evidence: `LightingStackRealDataTests` (78 of the 80 interiors; the other two are not in the map list).

## Left

Reservation: the two interiors outside the map list are FR-LIGHT-003's.

## Documents

[Lighting](../../rendering/area-lighting.md), [cave light](../../rendering/area-lighting.md#cave-ambient-and-stationary-sector-lights-arc-render-012)
