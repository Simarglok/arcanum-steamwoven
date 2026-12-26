# [FR-WORLD-001](../world.md#fr-world-001) — Map catalog and regional attributes

Status: Implemented

## Implemented

A universal catalog of any map of any module through the content stack (ARC-DATA-015): folders, properties, terrain header, start, map info, jump points, sectors; a list of the module's maps with the number and start cell (ARC-DATA-025).

Installed game: all 81 maps are read; map mode opens any map by name, and the main world map as a window around the actor (ARC-RENDER-024; the census ARC-RENDER-027 opened all 81 maps).

Evidence: `AreaMapCensusRealDataTests`.

## Left

The regional attributes of the module (world map, area, town map of a map) are read by the world-map and town-map windows; a second module is not offered (deferred, FR-CONTENT-003).

## Documents

[Map catalog](../../world/map-catalog.md), [map list and transitions](../../world/map-transitions.md), [map mode](../../rendering/area-map-mode.md)
