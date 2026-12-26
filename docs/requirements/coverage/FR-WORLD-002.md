# [FR-WORLD-002](../world.md#fr-world-002) — Global coordinates, boundaries and sector address

Status: Implemented

## Implemented

Sector keys with verified pack/unpack, world and local Area coordinates; a map chart built from its core sectors (up to 32 wide); main-map windows are limited by the size of `map.prp` (ARC-DATA-032); the viewer opens the main map as a window around any sector (`./arcanum map NAME --sector X,Y`), and the window follows the actor's sector (ARC-RENDER-024).

The session answers the resident rows of any main-map sector without a window (ARC-DEV-103, ARC-DEV-118).

Evidence: `AreaMapCensusRealDataTests` and the smoke stage `stream`.

## Left

Reservation: cells outside the loaded window are neither drawn nor walked (only a terrain overview shows them), while the session answers the resident rows of every main-map sector.

## Documents

[Area loader](../../world/area-loader.md), [main-map windows](../../world/whole-map-plans.md#window-plans-arc-data-032), [map mode](../../rendering/area-map-mode.md)
