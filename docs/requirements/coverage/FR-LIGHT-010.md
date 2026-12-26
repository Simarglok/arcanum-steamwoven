# [FR-LIGHT-010](../lighting-time.md#fr-light-010) — Switching on time-sensitive sources

Status: Partial — in the viewer

## Implemented

The OFF and INDOOR/OUTDOOR flags of stationary sources are read, INDOOR/OUTDOOR follow the hour's color; the grid is rebuilt when the hour changes.

Night scenery is switched on in the viewer since ARC-RENDER-030: by day (6..17) its light on an open tile is not built, at night it is switched on.

## Left

A night object itself (not its light) is not hidden by day (no issue).

The original's errors A1, A2 and the skip of flag 0x400 are not reproduced (owner decision 2026-10-21).

## Documents

[Sector light](../../rendering/area-lighting.md#cave-ambient-and-stationary-sector-lights-arc-render-012), [SS8 ledger](../../research/ledger/world.md#main-map-streaming-arc-data-030), [light on all maps](../../rendering/area-lighting.md)
