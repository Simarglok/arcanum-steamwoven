# [FR-LIGHT-010](../lighting-time.md#fr-light-010) — Switching on time-sensitive sources

Status: Partial — in the viewer

## Implemented

The OFF and INDOOR/OUTDOOR flags of stationary sources are read, INDOOR/OUTDOOR follow the hour's color; the grid is rebuilt when the hour changes.

Night scenery is switched on in the viewer since ARC-RENDER-030: by day (6..17) its light on an open tile is not built, at night it is switched on.

Night scenery itself follows the hour since ARC-RENDER-5759 ([R5759-1 to R5759-5](../../research/ledger/ARC-RENDER-5759.md)): on an open tile it is drawn, pointed at, met by shots and in the way only in the hours 18..5, whatever the map data store in its off flag, and it changes on the shown map at 6:00 and 18:00.

In the Original setting a load of its sector by night, or on an indoor tile at any hour, brings a broken night lamp and its light back before its respawn, and a load by day takes it away again; in Steamwoven it stays away until the respawn (ARC-RENDER-6292, [R6292-1 to R6292-4](../../research/ledger/ARC-RENDER-6292.md)).

## Left

The original's errors A1 and A2 are not reproduced (owner decision 2026-10-21). Scenery flag 0x400 means broken: such a scenery has no light at any hour until its respawn, but for the sector load above ([R6293-1](../../research/ledger/ARC-RENDER-6293.md)).

## Documents

[Sector light](../../rendering/area-lighting.md#cave-ambient-and-stationary-sector-lights-arc-render-012), [SS8 ledger](../../research/ledger/world.md#main-map-streaming-arc-data-030), [light on all maps](../../rendering/area-lighting.md)
